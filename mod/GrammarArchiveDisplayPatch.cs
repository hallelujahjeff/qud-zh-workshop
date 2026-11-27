namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System.Collections.Generic;
    using System.Linq;
    using HarmonyLib;
    using XRL.Language;

    [HarmonyPatch(typeof(Grammar), nameof(Grammar.GetProsaicZoneName))]
    internal static class ProsaicZoneNameArchivePatch
    {
        private const string Scope = "QudL10n.LOC-006305";

        private static string Outskirts(string prefix, string name)
        {
            if (QuestText.IsChinese)
            {
                string place = NativeParameterReplacers.StripRoundMarks(PlaceText.PresentDecorated(name));
                if (CharacterSheetText.Frame(Scope, "Outskirts", ("place", place)) is string frame)
                    return NativeParameterReplacers.StripRoundMarks(frame);
            }
            return string.Concat(prefix, name);
        }

        private static string Unnamed(string source) => ClassicInterfaceText.Compact(Scope, source);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            int outskirts = code.FindIndex(op => op.LoadsConstant("the outskirts of "));
            int unnamed = code.FindIndex(op => op.LoadsConstant("an unnamed place"));
            var nameContext = AccessTools.DeclaredPropertyGetter(typeof(XRL.World.Zone), nameof(XRL.World.Zone.NameContext));
            if (outskirts >= 0 && outskirts + 3 < unnamed && code[outskirts + 2].Calls(nameContext)
                && code[outskirts + 3].Calls(concat))
            {
                code[outskirts + 3].operand = AccessTools.DeclaredMethod(typeof(ProsaicZoneNameArchivePatch), nameof(Outskirts));
                code.Insert(unnamed + 1, CodeInstruction.Call(typeof(ProsaicZoneNameArchivePatch), nameof(Unnamed)));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(TranslatorBase), nameof(TranslatorBase.AddArticle))]
    internal static class ArticleArchiveDisplayPatch
    {
        private static bool Prefix(Translator.Provider.AddArticleParams Params)
        {
            if (!QuestText.IsChinese)
                return true;
            Params.SB.Insert(0, UpstreamLookupReplacers.ArticlePrefix(Params.Article.ToString()));
            return false;
        }
    }
}
