namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection.Emit;
    using HarmonyLib;
    using XRL.Language;

    [HarmonyPatch(typeof(XRL.Rules.Strings), nameof(XRL.Rules.Strings.WoundLevel))]
    internal static class InspectionWoundArchivePatch
    {
        private const string Creature = "Rules Strings WoundLevel creature";
        private const string Nonorganic = "Rules Strings WoundLevel nonorganic";
        private const string Scope = "QudL10n.SystemUI.InspectionWounds";
        private static readonly HashSet<string> NonorganicKeys = new() {
            "{{r|Badly Damaged}}", "{{R|Damaged}}", "{{W|Lightly Damaged}}", "{{G|Fine}}", "{{Y|Perfect}}",
        };

        private static string Label(string context, string key)
        {
            string prefix = context == Nonorganic ? "nonorganic " : "creature ";
            return QuestText.IsChinese && ScopedStringLoadPatch.TryGet(Scope, prefix + key, out string text)
                ? NativeParameterReplacers.StripRoundMarks(text) : Strings._S(context, key);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var lookup = AccessTools.DeclaredMethod(typeof(Strings), nameof(Strings._S), new[] { typeof(string), typeof(string) });
            var sites = Enumerable.Range(2, code.Count - 2).Where(i => code[i].Calls(lookup)
                && code[i - 2].opcode == OpCodes.Ldstr && code[i - 1].opcode == OpCodes.Ldstr
                && (code[i - 2].LoadsConstant(Nonorganic) && NonorganicKeys.Contains((string)code[i - 1].operand)
                    || code[i - 2].LoadsConstant(Creature)
                        && code[i - 1].operand is "{{G|Fine}}" or "{{Y|Perfect}}")).ToArray();
            if (sites.Length == 7)
            {
                var label = AccessTools.DeclaredMethod(typeof(InspectionWoundArchivePatch), nameof(Label));
                foreach (int site in sites)
                    code[site].operand = label;
            }
            return code;
        }
    }
}
