namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System.Collections.Generic;
    using System.Linq;
    using HarmonyLib;
    using XRL.Blueprints;
    using XRL.Language;
    using XRL.World;
    using XRL.World.Effects;
    using XRL.World.Parts;
    using XRL.World.Text.Delegates;

    [HarmonyPatch(typeof(GameObjectReplacers), nameof(GameObjectReplacers.GeneralDirection),
        new[] { typeof(VariableContext), typeof(GameObject), typeof(GameObject) })]
    internal static class ReviewedGeneralDirectionArchivePatch
    {
        private static bool Prefix(VariableContext Context, GameObject Object, GameObject Target, ref string __result)
        {
            if (!QuestText.IsChinese || !Context.HasParameter("reviewZhLocation"))
                return true;
            string direction = Object.GetDirectionToward(Target, General: true);
            __result = string.IsNullOrEmpty(direction) ? "" : NativeParameterReplacers.AttributedPlace(direction);
            return false;
        }
    }

    [HarmonyPatch(typeof(GameObjectReplacers), nameof(GameObjectReplacers.GetVeryShortDescription))]
    internal static class VeryShortDescriptionArchivePatch
    {
        private static string Present(string raw)
            => ClassicInterfaceText.Find(DescriptionDisplayPatch.Scope, raw) ?? raw;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var raw = AccessTools.DeclaredField(typeof(Description), nameof(Description._Short));
            var sites = code.Select((op, index) => (op, index)).Where(site => site.op.LoadsField(raw)).ToArray();
            if (sites.Length == 1)
                code.Insert(sites[0].index + 1, CodeInstruction.Call(typeof(VeryShortDescriptionArchivePatch), nameof(Present)));
            return code;
        }
    }

    [HarmonyPatch(typeof(GameObjectBlueprintReplacers), nameof(GameObjectBlueprintReplacers.DisguiseName),
        new[] { typeof(VariableContext), typeof(GameObjectBlueprint), typeof(GameObject) })]
    internal static class ReviewedDisguiseNameArchivePatch
    {
        private static bool Prefix(VariableContext Context, GameObjectBlueprint BP)
        {
            if (!QuestText.IsChinese || !Context.HasParameter("reviewZh"))
                return true;
            Context.Value.Append(BP.GetPartParameter("Render", "DisplayName", Disguised.DefaultDisguiseName));
            return false;
        }
    }

    [HarmonyPatch(typeof(VariableReplacers), nameof(VariableReplacers.MarkovSentence))]
    internal static class ReviewedMarkovSpeechArchivePatch
    {
        private static void Postfix(VariableContext Context)
        {
            if (QuestText.IsChinese && Context.HasParameter("reviewZh"))
                Context.SetState(MarkovConversationText.ReviewedDream, true);
        }
    }

    [HarmonyPatch(typeof(PostProcessors), nameof(PostProcessors.Dreamspeak))]
    internal static class ReviewedDreamspeakArchivePatch
    {
        private static bool Prefix(VariableContext Context, GameObject Object)
            => !MarkovConversationText.TryPresentDreamspeak(Context, Object);
    }

    [HarmonyPatch(typeof(VariableReplacers), nameof(VariableReplacers.MarkovSeed))]
    internal static class ReviewedMarkovSeedArchivePatch
    {
        private static void Postfix(VariableContext Context)
        {
            if (QuestText.IsChinese && Context.HasParameter("reviewZh") && Context.Parameters.Count > 0)
                Context.SetState(MarkovConversationText.ReviewedSeedLimit,
                    int.TryParse(Context.GetParameter(1), out int limit) ? limit : 12);
        }
    }

    [HarmonyPatch(typeof(VariableReplacers), nameof(VariableReplacers.MarkovParagraph))]
    internal static class ReviewedMarkovParagraphArchivePatch
    {
        private static bool Prefix(VariableContext Context, ref string __result)
        {
            if (!QuestText.IsChinese || !Context.HasParameter("reviewZh"))
                return true;
            MarkovBook.EnsureCorpusLoaded(MarkovTitleText.CorpusFile);
            if (!MarkovBook.CorpusData.TryGetValue(MarkovTitleText.CorpusFile, out var corpus) || !MarkovTitleText.Reviewed(corpus, out _))
                return true;

            string display = MarkovSentenceText.Paragraph(corpus, out string raw);
            __result = raw;
            if (display != raw)
            {
                Context.SetState(MarkovConversationText.ReviewedDream, true);
                Context.SetState(MarkovConversationText.ReviewedDreamParagraph, display.Trim());
            }
            return false;
        }
    }

    [HarmonyPatch(typeof(VariableReplacers), nameof(VariableReplacers.MarkovTattoo))]
    internal static class ReviewedMarkovTattooArchivePatch
    {
        private static string CleanFragment(string fragment, VariableContext context)
        {
            if (fragment == null && QuestText.IsChinese && context.HasParameter("reviewZh")
                && MarkovBook.CorpusData.TryGetValue(MarkovTitleText.CorpusFile, out var corpus)
                && MarkovTitleText.Reviewed(corpus, out _))
                return "";
            return Grammar.RemoveBadTitleEndingWords(fragment);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var clean = AccessTools.DeclaredMethod(typeof(Grammar), nameof(Grammar.RemoveBadTitleEndingWords));
            int site = code.FindIndex(op => op.Calls(clean));
            if (site >= 0 && code.FindLastIndex(op => op.Calls(clean)) == site)
            {
                code[site].operand = AccessTools.DeclaredMethod(typeof(ReviewedMarkovTattooArchivePatch), nameof(CleanFragment));
                code.Insert(site, CodeInstruction.LoadArgument(0).MoveLabelsFrom(code[site]));
            }
            return code;
        }

        private static void Postfix(VariableContext Context, ref string __result)
        {
            if (!QuestText.IsChinese || !Context.HasParameter("reviewZh") || string.IsNullOrWhiteSpace(__result)
                || !MarkovBook.CorpusData.TryGetValue(MarkovTitleText.CorpusFile, out var corpus)
                || !MarkovTitleText.Reviewed(corpus, out string digest))
                return;

            string source = __result.TrimEnd(' ');
            string display = MarkovTitleText.Project(source, digest);
            if (!string.IsNullOrEmpty(display) && display != source)
                __result = display;
        }
    }
}
