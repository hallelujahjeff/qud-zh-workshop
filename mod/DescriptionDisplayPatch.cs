namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection.Emit;
    using HarmonyLib;
    using XRL.Language;
    using XRL.World;
    using XRL.World.Parts;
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

        private static string Project(string rendered, CyberneticsBaseItem implant)
        {
            string source = implant.BehaviorDescription;
            if (!QuestText.IsChinese || string.IsNullOrEmpty(rendered) || string.IsNullOrEmpty(source)
                || implant.ParentObject?.Blueprint is not string blueprint
                || !Strings.TryGetString(Scope + blueprint, source, out string display) || string.IsNullOrEmpty(display))
                return rendered;
            int end = source.TrimEnd('\r', '\n').Length;
            if (rendered == source)
                return display + source[end..];
            string prefix = source.EndsWith("\n", StringComparison.Ordinal) ? source : source + "\n";
            return rendered.StartsWith(prefix, StringComparison.Ordinal) ? display + rendered[end..] : rendered;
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
}
