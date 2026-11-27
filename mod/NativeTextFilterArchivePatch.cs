namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using HarmonyLib;
    using HistoryKit;
    using XRL;
    using XRL.Language;
    using XRL.World.Text.Delegates;

    [HarmonyPatch(typeof(NumberReplacers), nameof(NumberReplacers.Range))]
    internal static class AscendingRangeArchivePatch
    {
        private static void Prefix(VariableContext Context, ref int Number, ref int Number2)
        {
            if (QuestText.IsChinese && Number > Number2 && Context.HasParameter("ascending"))
                (Number, Number2) = (Number2, Number);
        }
    }

    [HarmonyPatch(typeof(PostProcessors), nameof(PostProcessors.SecondToThirdPerson))]
    internal static class MuralPersonArchivePatch
    {
        private static bool Prefix(VariableContext Context)
        {
            if (!QuestText.IsChinese || !Context.HasParameter("reviewZh")
                || The.Game?.PlayerName is not string name)
                return true;
            string raw = Context.Value.ToString();
            if (!raw.StartsWith("你", StringComparison.Ordinal))
                return true;
            int length = raw.StartsWith("你们", StringComparison.Ordinal) ? 2 : 1;
            Context.Value.Rebase(name + raw[length..]);
            return false;
        }
    }

    internal static class ReviewedTextFilterArchive
    {
        internal static bool HasPool(string filter)
            => QuestText.IsChinese && HistoricSpice.root?["nativeTemplateReview"]?["textFilters"]?[filter] != null;

        internal static string Pool(string filter) => "spice.nativeTemplateReview.textFilters." + filter + ".!random";
    }

    [HarmonyPatch(typeof(PostProcessors), nameof(PostProcessors.Angry))]
    internal static class AngryTextFilterArchivePatch
    {
        private const string StockQuery = "spice.textFilters.angry.!random";

        private static string Query(string raw) => ReviewedTextFilterArchive.HasPool("angry")
            ? ReviewedTextFilterArchive.Pool("angry") : raw;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var queries = Enumerable.Range(0, code.Count).Where(index => code[index].LoadsConstant(StockQuery)).ToArray();
            if (queries.Length == 1)
                code.Insert(queries[0] + 1, CodeInstruction.Call(typeof(AngryTextFilterArchivePatch), nameof(Query)));
            return code;
        }
    }

    [HarmonyPatch(typeof(PostProcessors), nameof(PostProcessors.Lallated))]
    internal static class LallatedTextFilterArchivePatch
    {
        private const string Stock = "=spice:textFilters.lallated.!random=";
        private const string Review = "=spice:nativeTemplateReview.textFilters.lallated.!random=";

        private static string Frame(string raw)
        {
            if (!QuestText.IsChinese)
                return raw;
            HistoricSpice.CheckInit();
            return ReviewedTextFilterArchive.HasPool("lallated") ? Review : raw;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            int at = code.FindIndex(op => op.LoadsConstant(Stock));
            if (at >= 0 && code.FindLastIndex(op => op.LoadsConstant(Stock)) == at)
                code.Insert(at + 1, CodeInstruction.Call(typeof(LallatedTextFilterArchivePatch), nameof(Frame)));
            return code;
        }
    }

    [HarmonyPatch(typeof(PostProcessors), nameof(PostProcessors.Fish))]
    internal static class FishTextFilterArchivePatch
    {
        private static bool Prefix(VariableContext Context)
        {
            if (!ReviewedTextFilterArchive.HasPool("fish"))
                return true;
            PostProcessors.RNGWordInsert(Context, () => HistoricStringExpander.Expand(ReviewedTextFilterArchive.Pool("fish")));
            return false;
        }
    }

    [HarmonyPatch(typeof(StringReplacers), nameof(StringReplacers.Adjectify))]
    internal static class VillageAdjectiveArchivePatch
    {
        private static bool Prefix(VariableContext Context, string Root, ref string __result)
        {
            if (!QuestText.IsChinese || !Context.HasParameter("reviewZh"))
                return true;
            // Keep the suffix draw made by the game's original grammar routine.
            Grammar.Adjectify(string.IsNullOrEmpty(Root) ? " " : Root);
            __result = Root;
            return false;
        }
    }

    [HarmonyPatch(typeof(PostProcessors), nameof(PostProcessors.Frog))]
    internal static class FrogTextFilterArchivePatch
    {
        private static bool Prefix(VariableContext Context)
        {
            if (!ReviewedTextFilterArchive.HasPool("frog"))
                return true;
            PostProcessors.RNGWordInsert(Context, () => HistoricStringExpander.Expand(ReviewedTextFilterArchive.Pool("frog")), 9);
            return false;
        }
    }
}
