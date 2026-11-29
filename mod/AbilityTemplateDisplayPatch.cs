namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using HarmonyLib;
    using XRL;
    using XRL.Templates;
    using XRL.World;
    using XRL.World.Parts;
    using XRL.World.Parts.Mutation;
    using XRL.World.Parts.Skill;
    using XRL.World.Text.Delegates;

    [HarmonyPatch(typeof(Stinger), nameof(Stinger.CollectStats), new[] { typeof(StatCollector), typeof(int) })]
    internal static class StingerVenomStatKeyPatch
    {
        internal const string Scope = "Stinger VenomType";
        internal const string Stat = "VenomType";

        private static string Key(IStingerProperties properties)
        {
            string adjective = properties.GetAdjective();
            if (!QuestText.IsChinese)
                return adjective;
            var type = properties.GetType();
            string key = type == typeof(StingerPoisonProperties) ? "poisonous"
                : type == typeof(StingerParalysisProperties) ? "paralyzing"
                : type == typeof(StingerConfusionProperties) ? "confusing" : null;
            return key != null && adjective == ClassicInterfaceText.Compact(Scope, key) ? key : adjective;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var adjective = AccessTools.DeclaredMethod(typeof(IStingerProperties), nameof(IStingerProperties.GetAdjective));
            int[] routes = Enumerable.Range(3, Math.Max(0, code.Count - 3))
                .Where(i => code[i - 3].LoadsConstant(Stat) && code[i].Calls(adjective)).ToArray();
            if (routes.Length == 1)
            {
                code[routes[0]].opcode = OpCodes.Call;
                code[routes[0]].operand = AccessTools.DeclaredMethod(typeof(StingerVenomStatKeyPatch), nameof(Key));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(XMLTemplateReplacers), nameof(XMLTemplateReplacers.Value))]
    internal static class AbilityTemplateValuePatch
    {
        private static string Format(string source, string rule, string parameter, string value)
            => AbilityStatusText.Text("StatValue:" + rule)?.StartReplace().SetArgument(parameter, value, Silent: true).ToString()
                ?? source;

        private static string Save(string source)
        {
            int space = source.LastIndexOf(' ');
            if (space <= 0 || !int.TryParse(source.Substring(space + 1), out _))
                return source;
            string[] keys = source.Substring(0, space).Split('/').Select(key => key.Trim()).ToArray();
            string[] attributes = keys.Select(key => AbilityStatusText.Text("StatAttribute:" + key)).ToArray();
            string template = attributes.All(attribute => attribute != null) ? AbilityStatusText.Text("StatValue:AttributeSave") : null;
            if (template == null)
                return source;
            string display = template.StartReplace().SetArgument("attribute", string.Join("／", attributes), Silent: true)
                .SetArgument("difficulty", source.Substring(space + 1), Silent: true).ToString();
            return keys.Contains("MA") ? display + CombatNoticeText.Mark : display;
        }

        private static string Display(string source, StatCollector stats, string key, ref string unit)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(source))
                return source;
            if (key == StingerVenomStatKeyPatch.Stat && (source is "poisonous" or "paralyzing" or "confusing"))
                return ClassicInterfaceText.Compact(StingerVenomStatKeyPatch.Scope, source);
            string mode = stats.mode;
            if ((key == "Duration" && source == "7-9 rounds" && (mode == "effect details" || mode == "ability ShadeOilPhase"))
                || (key == "Cooldown" && source == "once per night" && mode == "ability CommandToggleNocturnalApex"))
            {
                if (AbilityStatusText.Text("StatValue:" + source) is string full)
                {
                    unit = "";
                    return full;
                }
            }
            if (mode == "ability CommandTinkerTurret" && key == "TurretName")
            {
                const string suffix = " turret";
                if (source == "turret" || source == "random turret" || source == "dynamic turret")
                    return AbilityStatusText.Text("StatValue:" + source) ?? source;
                if (source.EndsWith(suffix, StringComparison.Ordinal) && source.Length > suffix.Length)
                    return Format(source, "NamedTurret", "weapon", source.Substring(0, source.Length - suffix.Length));
            }
            if (mode == "ability CommandRunOver" && (key == "Knockdown" || key == "Daze"))
                return Save(source);
            if (mode == "ability CommandShieldSlam")
            {
                if (key == "KnockdownSave" && source.StartsWith("Strength ", StringComparison.Ordinal))
                    return Save(source);
                if (key == "Damage" && source.EndsWith("shield AV", StringComparison.Ordinal)
                    && AbilityStatusText.Text("StatValue:shield AV") is string shield)
                    return source.Substring(0, source.Length - "shield AV".Length) + shield;
            }
            if (key == "KnockdownChance" && source == "Strength / Agility vs. character level"
                && (mode == "mutation leveltext" || mode == "ability CommandSlog"))
                return AbilityStatusText.Text("StatValue:" + source) ?? source;
            return source;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var item = AccessTools.Field(typeof(ValueTuple<string, bool, int>), nameof(ValueTuple<string, bool, int>.Item1));
            int[] reads = Enumerable.Range(0, code.Count - 2).Where(i => code[i].LoadsField(item)
                && code[i + 1].opcode == OpCodes.Stloc_2 && code[i + 2].opcode == OpCodes.Ldloc_2).ToArray();
            if (reads.Length == 1)
            {
                code.InsertRange(reads[0] + 1, new[]
                {
                    new CodeInstruction(OpCodes.Ldarg_1),
                    new CodeInstruction(OpCodes.Ldarg_2),
                    new CodeInstruction(OpCodes.Ldarga_S, (byte)3),
                    CodeInstruction.Call(typeof(AbilityTemplateValuePatch), nameof(Display)),
                });
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(Endurance_Longstrider), nameof(Endurance_Longstrider.HandleEvent), new[] { typeof(GetSprintDurationEvent) })]
    internal static class LongstriderSprintSourcePatch
    {
        private static string Format(string name, string suffix)
            => AbilityStatusText.Text("StatChange:SkillSource")?.StartReplace()
                .SetArgument("name", name, Silent: true).ToString() ?? string.Concat(name, suffix);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var name = AccessTools.DeclaredPropertyGetter(typeof(BaseSkill), nameof(BaseSkill.DisplayName));
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var modifier = AccessTools.DeclaredMethod(typeof(StatCollector), nameof(StatCollector.AddLinearBonusModifier));
            int[] sites = Enumerable.Range(2, Math.Max(0, code.Count - 3))
                .Where(i => code[i - 2].Calls(name) && code[i - 1].LoadsConstant(" skill")
                    && code[i].Calls(concat) && code[i + 1].Calls(modifier)).ToArray();
            if (sites.Length == 1)
                code[sites[0]].operand = AccessTools.DeclaredMethod(typeof(LongstriderSprintSourcePatch), nameof(Format));
            return code;
        }
    }

    [HarmonyPatch]
    internal static class AbilityTemplateChangesPatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => new[]
        {
            AccessTools.Method(typeof(StatCollector), nameof(StatCollector.AddChangePostfix),
                new[] { typeof(string), typeof(int), typeof(string) }),
            AccessTools.Method(typeof(StatCollector), nameof(StatCollector.AddPercentChangePostfix)),
            AccessTools.Method(typeof(StatCollector), nameof(StatCollector.AddChangePostfix),
                new[] { typeof(string), typeof(int), typeof(int), typeof(string) }),
        };

        private static void Prefix(StatCollector __instance, out string __state)
            => __state = QuestText.IsChinese ? __instance.postfix : null;

        private static void Postfix(StatCollector __instance, string what, string dueTo, int __result, string __state)
        {
            if (__state == null || __result == 0 || !__instance.postfix.StartsWith(__state, StringComparison.Ordinal))
                return;
            string property = AbilityStatusText.Text("StatChange:" + what) ?? what ?? "";
            string template = AbilityStatusText.Text(__result > 0 ? "StatChange:Increase" : "StatChange:Decrease");
            if (template == null)
                return;
            string line = __instance.postfix.Substring(__state.Length);
            string prefix = "\n" + what + (__result > 0 ? " increased by " : " reduced by ");
            string suffix = " due to " + dueTo + ".";
            if (!line.StartsWith(prefix, StringComparison.Ordinal) || !line.EndsWith(suffix, StringComparison.Ordinal)
                || line.Length <= prefix.Length + suffix.Length)
                return;
            string amount = line.Substring(prefix.Length, line.Length - prefix.Length - suffix.Length);
            string reason = string.IsNullOrEmpty(dueTo) ? "" : (AbilityStatusText.Text("StatChange:" + dueTo) ?? dueTo);
            if (dueTo == "your horrifying presence" &&
                AbilityStatusText.Match("Property", "Horrifying", "horrifying presence") is string trait &&
                AbilityStatusText.Text("StatChange:YourTrait") is string traitTemplate)
                reason = traitTemplate.StartReplace().SetArgument("trait", trait, Silent: true).ToString();
            __instance.postfix = __state + template.StartReplace()
                .SetArgument("property", NativeParameterReplacers.StripRoundMarks(property), Silent: true)
                .SetArgument("amount", amount, Silent: true)
                .SetArgument("reason", NativeParameterReplacers.StripRoundMarks(reason), Silent: true).ToString();
        }
    }
}
