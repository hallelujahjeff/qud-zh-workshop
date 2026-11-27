namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Reflection.Emit;
    using System.Text;
    using HarmonyLib;
    using XRL;

    [HarmonyPatch(typeof(LoreGenerator), nameof(LoreGenerator.GenerateLandmarkDirectionsTo), new[] { typeof(string), typeof(bool) })]
    internal static class LandmarkDirectionsArchivePatch
    {
        private const string Scope = "QudL10n.WorldExploration.JournalLandmarkDirections";

        private static string Present(StringBuilder buffer, string landmark, int east, int south, int depth)
        {
            if (!QuestText.IsChinese)
                return null;
            string first = east == 0 ? "" : Distance(east < 0 ? "West" : "East", Math.Abs(east));
            string second = south == 0 ? "" : Distance(south < 0 ? "North" : "South", Math.Abs(south));
            string below = depth > 10 ? Distance("Depth", depth - 10) : "";
            if (first == null || second == null || below == null)
                return null;
            string key = east == 0 && south == 0 ? "Near" : east == 0 || south == 0 ? "Single" : "Both";
            landmark = ClassicInterfaceText.Compact("QudL10n Markov Isner landmark", landmark);
            string result = CharacterSheetText.Frame(Scope, key, ("landmark", landmark), ("first", east == 0 ? second : first),
                ("second", second), ("depth", below));
            return result == null ? null : buffer.Append(result).ToString();
        }

        private static string Distance(string key, int distance)
            => CharacterSheetText.Frame(Scope, key, ("distance", distance.ToString(CultureInfo.CurrentCulture)));

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            var buffer = AccessTools.DeclaredField(typeof(LoreGenerator), "SB");
            int near = code.FindIndex(op => op.LoadsConstant("near "));
            int start = near - 5;
            if (start < 1 || near + 6 >= code.Count || code[start - 1].opcode != OpCodes.Endfinally
                || !code[start].IsLdloc() || code[start + 1].opcode != OpCodes.Brtrue_S
                || !code[start + 2].IsLdloc() || code[start + 3].opcode != OpCodes.Brtrue_S
                || !code[near - 1].LoadsField(buffer) || !code[near + 1].IsLdloc()
                || !code[near + 5].IsLdloc() || !code[near + 6].LoadsConstant(10) || code[start].blocks.Count != 0)
                return code;

            var fallback = generator.DefineLabel();
            var entry = new CodeInstruction(OpCodes.Ldsfld, buffer).MoveLabelsFrom(code[start]);
            CodeInstruction Copy(int index) => new CodeInstruction(code[index].opcode, code[index].operand);
            code.InsertRange(start, new[]
            {
                entry, Copy(near + 1), Copy(start), Copy(start + 2), Copy(near + 5),
                CodeInstruction.Call(typeof(LandmarkDirectionsArchivePatch), nameof(Present)),
                new CodeInstruction(OpCodes.Dup), new CodeInstruction(OpCodes.Brfalse_S, fallback),
                new CodeInstruction(OpCodes.Ret), new CodeInstruction(OpCodes.Pop).WithLabels(fallback),
            });
            return code;
        }
    }
}
