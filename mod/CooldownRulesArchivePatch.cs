namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection.Emit;
    using HarmonyLib;
    using XRL.World;
    using XRL.World.Parts;
    using XRL.World.Text;

    [HarmonyPatch(typeof(ReduceCooldowns), nameof(ReduceCooldowns.HandleEvent), new[] { typeof(GetShortDescriptionEvent) })]
    internal static class CooldownRulesArchivePatch
    {
        private static IReadOnlyList<string> DisplayAbilities(IReadOnlyList<string> abilities)
            => QuestText.IsChinese && abilities?.Count > 0 ? abilities.Select(DisplayAbility).ToArray() : abilities;

        private static string DisplayAbility(string ability)
            => (ability switch
            {
                "Shield Slam" => ClassicInterfaceText.Find("Saving Throw Vs ShieldSlam", ability),
                "Shield Wall" => ClassicInterfaceText.Find("ShieldWall Ability Name", ability),
                _ => null,
            }) is string translated ? NativeParameterReplacers.StripRoundMarks(translated) : ability;

        private static int DisplayPenalty(int amount) => QuestText.IsChinese ? -amount : amount;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var offsets = FixedNoticePatch.StockOffsets(code);
            var argument = AccessTools.DeclaredMethod(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument),
                new[] { typeof(string), typeof(object), typeof(bool) });
            int min = Array.IndexOf(offsets, 0x0643);
            int max = Array.IndexOf(offsets, 0x0655);
            if (PenaltySlot(min, "min") && PenaltySlot(max, "max"))
            {
                code.Insert(max + 1, CodeInstruction.Call(typeof(CooldownRulesArchivePatch), nameof(DisplayPenalty)));
                code.Insert(min + 1, CodeInstruction.Call(typeof(CooldownRulesArchivePatch), nameof(DisplayPenalty)));
            }

            var expand = AccessTools.DeclaredMethod(typeof(global::Extensions), nameof(global::Extensions.CachedCommaExpansion),
                new[] { typeof(string) });
            int list = Array.IndexOf(offsets, 0x00AC);
            if (list > 0 && code[list].IsStloc() && code[list - 1].Calls(expand))
            {
                var display = CodeInstruction.Call(typeof(CooldownRulesArchivePatch), nameof(DisplayAbilities));
                code.Insert(list, display.MoveLabelsFrom(code[list]));
            }
            return code;

            bool PenaltySlot(int site, string name)
                => site > 0 && site + 3 < code.Count && code[site - 1].LoadsConstant(name) && code[site].IsLdloc()
                    && code[site + 1].opcode == OpCodes.Box && Equals(code[site + 1].operand, typeof(int))
                    && code[site + 2].LoadsConstant(0) && code[site + 3].Calls(argument);
        }
    }
}
