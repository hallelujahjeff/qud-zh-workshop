namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using HarmonyLib;
    using HistoryKit;
    using Qud.API;
    using XRL.World.Effects;

    [HarmonyPatch(typeof(Rebuked), nameof(Rebuked.Apply))]
    internal static class RebukeJournalDisplayPatch
    {
        private const string Scope = "QudL10n.LOC-002282";
        private const string SummaryTail = " into submission.";
        private const string MuralTail = " presumed to speak the sacred tongue!";
        private const string Marriage = " by marrying ";

        private static string Summary(string prefix, string target, string suffix)
            => (QuestText.IsChinese ? CharacterSheetText.Frame(Scope, prefix + "=targetName=" + suffix, ("targetName", target)) : null)
                ?? string.Concat(prefix, target, suffix);

        private static string Mural(string[] parts, Random random)
        {
            string original = string.Concat(parts);
            if (!QuestText.IsChinese || parts.Length != 5)
                return HistoricStringExpander.ExpandString(original, random);
            string key = parts[0].Replace("=name=", "=historyName=") + "=targetName=" + parts[2] + "=targetPronoun=" + parts[4];
            string frame = ArchiveJournalDisplayPatch.History(Scope, key, ("targetName", parts[1]), ("targetPronoun", parts[3]));
            if (frame == null)
                return HistoricStringExpander.ExpandString(original, random);

            // Consume the stock two historical draws before projecting their Chinese phrases.
            var previous = ScopedSpiceDrawPatch.Annal;
            var draws = new SpiceDraws();
            ScopedSpiceDrawPatch.Annal = draws;
            try
            {
                string stock = HistoricStringExpander.ExpandString(original, random);
                if (!draws.Recorded)
                    return stock;
                var replay = draws.BeginReplay();
                string localized = HistoricStringExpander.ExpandString(frame, null, new History(0, replay), null, replay);
                return draws.ReplayedExactly && !string.IsNullOrEmpty(localized) && !localized.Contains("<undefined")
                    && !localized.Contains("=spice:") ? localized : stock;
            }
            finally
            {
                ScopedSpiceDrawPatch.Annal = previous;
            }
        }

        private static string Gospel(string[] parts)
        {
            const string stockConditionTail = ".weddingConditions.!random.capitalize>";
            if (!QuestText.IsChinese || parts.Length != 9 || !parts[2].StartsWith(stockConditionTail, StringComparison.Ordinal))
                return string.Concat(parts);
            string condition = parts[0] + parts[1] + stockConditionTail;
            string key = "=weddingCondition=" + parts[2][stockConditionTail.Length..].Replace("=name=", "=historyName=")
                + "=playerPossessive=" + parts[4] + "=factionName=" + parts[6] + "=targetName=" + parts[8];
            return ArchiveJournalDisplayPatch.History(Scope, key, ("weddingCondition", condition),
                ("playerPossessive", parts[3]), ("factionName", parts[5]), ("targetName", parts[7])) ?? string.Concat(parts);
        }

        [HarmonyPriority(Priority.Last)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var triple = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var array = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var expand = AccessTools.DeclaredMethod(typeof(HistoricStringExpander), nameof(HistoricStringExpander.ExpandString),
                new[] { typeof(string), typeof(Random) });
            var journal = AccessTools.DeclaredMethod(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment));
            int write = code.FindIndex(op => op.Calls(journal));
            int summary = code.FindIndex(op => op.LoadsConstant(SummaryTail));
            int mural = code.FindIndex(op => op.LoadsConstant(MuralTail));
            int marriage = code.FindIndex(op => op.LoadsConstant(Marriage));
            if (summary < 0 || mural <= summary || marriage <= mural || write <= marriage || mural + 4 >= write
                || !code[summary + 1].Calls(triple) || code[mural + 1].opcode != OpCodes.Stelem_Ref
                || !code[mural + 2].Calls(array) || code[mural + 3].opcode != OpCodes.Ldnull || !code[mural + 4].Calls(expand))
                return code;
            int gospel = code.FindIndex(marriage + 1, write - marriage - 1, op => op.Calls(array));
            if (gospel < 0 || !code[gospel - 2].LoadsConstant(".") || code[gospel - 1].opcode != OpCodes.Stelem_Ref
                || code.Count(op => op.Calls(journal)) != 1)
                return code;

            code[summary + 1].operand = AccessTools.DeclaredMethod(typeof(RebukeJournalDisplayPatch), nameof(Summary));
            code[mural + 2].opcode = OpCodes.Nop;
            code[mural + 2].operand = null;
            code[mural + 4].operand = AccessTools.DeclaredMethod(typeof(RebukeJournalDisplayPatch), nameof(Mural));
            code[gospel].operand = AccessTools.DeclaredMethod(typeof(RebukeJournalDisplayPatch), nameof(Gospel));
            return code;
        }
    }
}
