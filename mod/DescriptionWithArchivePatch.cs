namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System.Collections.Generic;
    using System.Linq;
    using HarmonyLib;
    using XRL.Language;
    using XRL.World;
    using XRL.World.Text;

    [HarmonyPatch(typeof(DescriptionBuilder), "ResolveWithClauses")]
    internal static class DescriptionWithArchivePatch
    {
        private const string Gearbox = "gearbox";

        private static List<string> Display(List<string> clauses)
        {
            if (!QuestText.IsChinese || !clauses.Contains(Gearbox))
                return clauses;
            string name = Strings._S("QudL10n With Clause Gearbox", Gearbox);
            return name == Gearbox ? clauses : clauses.Select(clause => clause == Gearbox ? name : clause).ToList();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var list = AccessTools.DeclaredField(typeof(DescriptionBuilder), nameof(DescriptionBuilder.WithClauses));
            var argument = AccessTools.DeclaredMethod(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument),
                new[] { typeof(string), typeof(object), typeof(bool) });
            int[] loads = Enumerable.Range(2, code.Count - 4).Where(index => code[index].LoadsField(list)
                && code[index - 2].LoadsConstant("withClauses") && code[index + 1].LoadsConstant(0)
                && code[index + 2].Calls(argument)).ToArray();
            if (loads.Length == 1)
                code.Insert(loads[0] + 1, CodeInstruction.Call(typeof(DescriptionWithArchivePatch), nameof(Display)));
            return code;
        }
    }
}
