namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using HarmonyLib;
    using XRL.Language;
    using XRL.World;
    using XRL.World.Parts;
    using XRL.World.Skills;
    using XRL.World.Text;
    using XRL.World.Text.Attributes;

    [HarmonyPatch(typeof(Description), nameof(Description.GetShortDescription))]
    internal static class DescriptionDisplayPatch
    {
        internal const string Scope = "QudNativeReview Description Short";

        [ThreadStatic]
        internal static Description Inspecting;

        private static string Project(string raw, Description description, string context)
            => QuestText.IsChinese && (Inspecting == description || context == "Tinkering")
                && !string.IsNullOrEmpty(raw) && Strings.TryGetString(Scope, raw, out string text) ? text : raw;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var parameters = new[] { typeof(GameObject), typeof(string), typeof(string), typeof(bool) };
            var known = AccessTools.Method(typeof(GetShortDescriptionEvent), nameof(GetShortDescriptionEvent.FromPool), parameters);
            var unknown = AccessTools.Method(typeof(GetUnknownShortDescriptionEvent), nameof(GetUnknownShortDescriptionEvent.FromPool), parameters);
            int[] sites = Enumerable.Range(2, code.Count - 2)
                .Where(i => code[i].Calls(known) || code[i].Calls(unknown)).ToArray();
            if (sites.Length != 3 || sites.Count(i => code[i].Calls(known)) != 1
                || sites.Any(i => !code[i - 2].IsLdarg(3) || !code[i - 1].IsLdarg(1)
                    || code[i - 2].blocks.Count != 0))
                return code;
            foreach (int i in sites.Reverse())
            {
                var loadDescription = new CodeInstruction(OpCodes.Ldarg_0);
                loadDescription.labels.AddRange(code[i - 2].labels);
                code[i - 2].labels.Clear();
                code.InsertRange(i - 2, new[] {
                    loadDescription, new CodeInstruction(OpCodes.Ldarg_3),
                    CodeInstruction.Call(typeof(DescriptionDisplayPatch), nameof(Project)),
                });
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(Description), nameof(Description.GetLongDescription), new[] { typeof(TextBuilder) })]
    internal static class InspectDescriptionPatch
    {
        private static void Prefix(Description __instance, out Description __state)
        {
            __state = DescriptionDisplayPatch.Inspecting;
            if (QuestText.IsChinese)
                DescriptionDisplayPatch.Inspecting = __instance;
        }

        private static Exception Finalizer(Description __state, Exception __exception)
        {
            DescriptionDisplayPatch.Inspecting = __state;
            return __exception;
        }
    }

    [HasVariableReplacer(Lang = "zh")]
    public static class InspectionReplacers
    {
        [VariableReplacer(new[] { "reviewZhInspectEffect" })]
        public static string EffectDescription(VariableContext context, Effect effect)
        {
            string original = effect.GetDescription();
            if (string.IsNullOrEmpty(original))
                return original;
            string display = AbilityStatusText.ProjectEffectDescription(effect, original);
            return display == original ? original : NativeParameterReplacers.StripRoundMarks(display) + "〔第2轮〕";
        }

        [VariableReplacer(new[] { "reviewZhInspectGender" })]
        public static string GenderName(VariableContext context, Gender gender)
            => ChargenDisplayText.Choice(gender, gender.Name);

        [VariableReplacer(new[] { "reviewZhImplantSlots" })]
        public static string ImplantSlots(VariableContext context, IReadOnlyList<string> slots)
            => string.Join("、", slots.Select(slot => NativeParameterReplacers.DescribePart(slot.Trim(), concise: true, out string text) ? text : slot));
    }

    [HarmonyPatch(typeof(CyberneticsBaseItem), nameof(CyberneticsBaseItem.HandleEvent), new[] { typeof(GetShortDescriptionEvent) })]
    internal static class ImplantBehaviorDescriptionPatch
    {
        private const string Scope = "QudL10n.ItemEquipment.CyberneticBehavior.";
        internal const string RuleScope = "QudL10n.ItemEquipment.CyberneticRules";

        private static string Project(string rendered, CyberneticsBaseItem implant)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(rendered) || implant.ParentObject is not GameObject item)
                return rendered;
            string source = implant.BehaviorDescription;
            if (!string.IsNullOrEmpty(source) && Strings.TryGetString(Scope + item.Blueprint, source, out string display)
                && !string.IsNullOrEmpty(display))
            {
                int end = source.TrimEnd('\r', '\n').Length;
                string prefix = source.EndsWith("\n", StringComparison.Ordinal) ? source : source + "\n";
                if (rendered == source || rendered.StartsWith(prefix, StringComparison.Ordinal))
                    rendered = display + rendered[end..];
            }
            return ProjectEventLines(rendered, item);
        }

        private static string ProjectEventLines(string rendered, GameObject item)
        {
            var schema = item.GetPart<CyberneticsSchemasoft>();
            string single = item.GetPart<CyberneticsSingleSkillsoft>()?.Skill;
            string tree = item.GetPart<CyberneticsTreeSkillsoft>()?.Skill;
            bool stat = item.GetPart<CyberneticsStatModifier>() != null;
            if (schema == null && string.IsNullOrEmpty(single) && string.IsNullOrEmpty(tree) && !stat)
                return rendered;

            // The event has already applied its replacement, deduplication, and append order.
            string[] lines = rendered.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (schema != null && line.StartsWith("You gain access to every schematic of ", StringComparison.Ordinal))
                    lines[i] = Schema(line, schema);
                else if (!string.IsNullOrEmpty(single) && line.StartsWith("You gain the skill ", StringComparison.Ordinal))
                    lines[i] = Skill(line, single, tree: false);
                else if (!string.IsNullOrEmpty(tree) && line.StartsWith("You gain access to the ", StringComparison.Ordinal))
                    lines[i] = Skill(line, tree, tree: true);
                else if (stat && line.StartsWith("[error in ", StringComparison.Ordinal) && line.EndsWith("]", StringComparison.Ordinal)
                    && Strings.TryGetString(RuleScope, "StatError", out string error))
                    lines[i] = error.StartReplace().SetArgument("entry", line[10..^1], Silent: true).ToString();
            }
            return string.Join("\n", lines);
        }

        private static string Schema(string line, CyberneticsSchemasoft schema)
        {
            string tier = schema.GetTierDisplay();
            string category = schema.Category;
            if (string.IsNullOrEmpty(category) || line != "You gain access to every schematic of " + tier + " " + category + "."
                || !Strings.TryGetString("QudL10n Schemasoft Category Title", category.ToLowerInvariant(), out string categoryText)
                || !Strings.TryGetString("QudL10n Schemasoft Tier Title", tier, out string tierText)
                || !Strings.TryGetString(RuleScope, "Schema", out string frame))
                return line;
            return frame.StartReplace().SetArgument("category", categoryText, Silent: true)
                .SetArgument("tier", tierText, Silent: true).ToString();
        }

        private static string Skill(string line, string skill, bool tree)
        {
            var factory = SkillFactory.Factory;
            var entry = factory.SkillByClass.TryGetValue(skill, out var skillEntry) ? (XRL.IBaseSkillEntry)skillEntry
                : factory.PowersByClass.TryGetValue(skill, out var power) ? power : null;
            string name = entry?.Name;
            if (string.IsNullOrEmpty(name) || line != (tree ? "You gain access to the " + name + " skill tree." : "You gain the skill " + name + ".")
                || !Strings.TryGetString(RuleScope, tree ? "Tree" : "Single", out string frame))
                return line;
            string display = entry.GetDisplayName();
            if (string.IsNullOrEmpty(display) || display == name)
                display = Strings._S("QudL10n DataDisk Skill Fallback", name);
            return frame.StartReplace().SetArgument("skill", NativeParameterReplacers.StripRoundMarks(display), Silent: true).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var get = AccessTools.Method(typeof(GetCyberneticsBehaviorDescriptionEvent), nameof(GetCyberneticsBehaviorDescriptionEvent.GetFor));
            int[] sites = Enumerable.Range(0, code.Count - 1).Where(i => code[i].Calls(get)).ToArray();
            if (sites.Length == 1 && PlaceNameGenerationPatch.Unlabelled(code[sites[0] + 1]))
                code.InsertRange(sites[0] + 1, new[] {
                    new CodeInstruction(OpCodes.Ldarg_0), CodeInstruction.Call(typeof(ImplantBehaviorDescriptionPatch), nameof(Project)),
                });
            return code;
        }
    }

    [HarmonyPatch]
    internal static class ImplantStasisDescriptionPatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.Method(typeof(CyberneticsStasisArena), nameof(CyberneticsStasisArena.HandleEvent),
                new[] { typeof(GetCyberneticsBehaviorDescriptionEvent) }),
            AccessTools.Method(typeof(CyberneticsStasisEntangler), nameof(CyberneticsStasisEntangler.GetBehaviorDescription)),
        };

        private static string Arena(string source, int cooldown, int exclusion, int min, int max)
            => Project(source, min == max ? "ArenaFixed" : "ArenaRange", cooldown, min, max, exclusion);

        private static string Entangler(string source, int cooldown, int min, int max)
            => Project(source, min == max ? "StasisFixed" : "StasisRange", cooldown, min, max, null);

        private static string Project(string source, string key, int cooldown, int min, int max, int? exclusion)
        {
            if (!QuestText.IsChinese || !Strings.TryGetString(ImplantBehaviorDescriptionPatch.RuleScope, key, out string frame))
                return source;
            var builder = frame.StartReplace().SetArgument("cooldown", cooldown, Silent: true)
                .SetArgument("min", min, Silent: true).SetArgument("max", max, Silent: true);
            if (exclusion.HasValue)
                builder.SetArgument("exclusion", exclusion.Value, Silent: true);
            return builder.ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            bool arena = original.DeclaringType == typeof(CyberneticsStasisArena);
            string[] arguments = arena ? new[] { "GetCooldown", "GetExclusionSize", "GetMinDuration", "GetMaxDuration" }
                : new[] { "GetCooldown", "GetMinDuration", "GetMaxDuration" };
            var description = AccessTools.Field(typeof(GetCyberneticsBehaviorDescriptionEvent), nameof(GetCyberneticsBehaviorDescriptionEvent.Description));
            int[] exits = Enumerable.Range(0, code.Count).Where(i => arena ? code[i].StoresField(description) : code[i].opcode == OpCodes.Ret).ToArray();
            if (exits.Length != 1 || code[exits[0]].blocks.Count != 0)
                return code;
            int exit = exits[0];
            var loads = new List<CodeInstruction>();
            foreach (string argument in arguments)
            {
                var accessor = AccessTools.Method(original.DeclaringType, argument, new[] { typeof(int) });
                int[] stores = Enumerable.Range(1, exit - 1).Where(i => code[i - 1].Calls(accessor) && code[i].IsStloc()).ToArray();
                if (stores.Length != 1)
                    return code;
                loads.Add(CodeInstruction.LoadLocal(code[stores[0]].LocalIndex()));
            }
            loads[0].labels.AddRange(code[exit].labels);
            code[exit].labels.Clear();
            loads.Add(CodeInstruction.Call(typeof(ImplantStasisDescriptionPatch), arena ? nameof(Arena) : nameof(Entangler)));
            code.InsertRange(exit, loads);
            return code;
        }
    }
}
