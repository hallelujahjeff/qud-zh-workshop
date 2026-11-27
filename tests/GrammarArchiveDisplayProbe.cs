using System;
using System.IO;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using XRL;
using XRL.Language;
using XRL.World;
using XRL.World.Text;

internal static partial class QuestPreviewProbe
{
    private static bool prosaicProper;
    private static string prosaicName;
    private static string prosaicContext;
    private static int prosaicTerrainReads;

    private static bool FixtureProsaicProper(ref bool __result)
    {
        __result = prosaicProper;
        return false;
    }

    private static bool FixtureProsaicName(ref string __result)
    {
        __result = prosaicName;
        return false;
    }

    private static bool FixtureProsaicContext(ref string __result)
    {
        __result = prosaicContext;
        return false;
    }

    private static bool FixtureProsaicTerrain(ref GameObject __result)
    {
        prosaicTerrainReads++;
        __result = null;
        return false;
    }

    private static void VerifyGrammarArchiveDisplay(bool chinese, string catalog)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        var locale = Blank<ModInfo>();
        locale.ID = ScopedStringLoadPatch.ModId;
        var fixture = new Harmony("qudzh.verify.archive-prosaic-name");
        var probe = typeof(QuestPreviewProbe);
        try
        {
            void Bind(string property, string prefix) => fixture.Patch(AccessTools.DeclaredPropertyGetter(typeof(Zone), property),
                prefix: new HarmonyMethod(probe, prefix));
            Bind(nameof(Zone.HasProperName), nameof(FixtureProsaicProper));
            Bind(nameof(Zone.DisplayName), nameof(FixtureProsaicName));
            Bind(nameof(Zone.NameContext), nameof(FixtureProsaicContext));
            fixture.Patch(AccessTools.DeclaredMethod(typeof(Zone), nameof(Zone.GetTerrainObject)),
                prefix: new HarmonyMethod(probe, nameof(FixtureProsaicTerrain)));
            WithProbeStringLayer(chinese, () => new[] { standalone, catalog }, () =>
            {
                var zone = Blank<Zone>();
                prosaicProper = true;
                prosaicName = "an unnamed place";
                prosaicContext = "{{C|Context}}";
                prosaicTerrainReads = 0;
                Check(Grammar.GetProsaicZoneName(zone) == prosaicName && prosaicTerrainReads == 0,
                    "A player-supplied proper name was changed because it matched the default display text.");

                prosaicProper = false;
                prosaicContext = chinese ? "{{C|边地〔第2轮〕}}" : "{{C|Borderland}}";
                Check(Grammar.GetProsaicZoneName(zone) == (chinese ? "{{C|边地}}郊外" : "the outskirts of {{C|Borderland}}")
                    && prosaicTerrainReads == 0, "The contextual zone name lost its color, description or original branch.");

                prosaicContext = null;
                Check(Grammar.GetProsaicZoneName(zone) == (chinese ? "一处无名之地" : "an unnamed place") && prosaicTerrainReads == 1,
                    "The unnamed zone fallback did not follow the original terrain lookup.");
            }, locale, standaloneOnly: true);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            prosaicProper = false;
            prosaicName = prosaicContext = null;
        }
        Console.WriteLine("Archived prosaic zone names: original proper name, colored outskirts and unnamed terrain fallback.");
        VerifyArchivedArticleDisplay(chinese);
    }

    private static void VerifyArchivedArticleDisplay(bool chinese)
    {
        var provider = AccessTools.DeclaredField(typeof(Translator), "provider");
        object saved = provider.GetValue(null);
        try
        {
            provider.SetValue(null, new TranslatorEnglish());
            foreach (var (article, noun, zh, en) in new[]
            {
                ("a", "sword", "sword", "a sword"),
                ("an", "apple", "apple", "an apple"),
                ("the", "{{Y|Joppa}}", "{{Y|Joppa}}", "the {{Y|Joppa}}"),
                ("some", "{{C|arrows}}", "一些{{C|arrows}}", "some {{C|arrows}}"),
                ("该", "物品", "物品", "该 物品"),
                ("series 2", "{{R|sample}}", "series 2 {{R|sample}}", "series 2 {{R|sample}}"),
                ("", "{{G|Red Rock}}", "{{G|Red Rock}}", "{{G|Red Rock}}"),
            })
            {
                using var text = TextBuilder.Get(noun);
                Check(Translator.AddArticle(text, article).ToString() == (chinese ? zh : en),
                    "The public article inserter changed " + article + " for " + noun + ".");
            }
        }
        finally
        {
            provider.SetValue(null, saved);
        }
        Console.WriteLine("Archived article inserter: original translator dispatch, seven article shapes, proper names, colors and English parity.");
    }
}
