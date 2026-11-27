using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using ConsoleLib.Console;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using XRL;
using XRL.Language;
using XRL.UI;
using XRL.World.Parts;

internal static partial class QuestPreviewProbe
{
    private static bool SkipArchiveBookNavigation() => false;

    private static bool UseArchiveBookBaseColor(string action, ref IMarkupShader __result)
    {
        __result = action switch
        {
            "Y" or "C" => new SolidColor(action, action[0], 'k'),
            "&y^k" => new SolidColor(action, 'y', 'k'),
            _ => null,
        };
        return __result == null;
    }

    private static void VerifyMarkovPageRendering(bool chinese, string gameData)
    {
        var render = AccessTools.DeclaredMethod(typeof(BookUI), nameof(BookUI.RenderPage),
            new[] { typeof(MarkovBook), typeof(int) });
        var readLine = AccessTools.DeclaredMethod(typeof(MarkovPageRenderArchivePatch),
            nameof(MarkovPageRenderArchivePatch.RenderLine));
        Check(PatchProcessor.GetCurrentInstructions(render).Count(op => op.Calls(readLine)) == 1,
            "The original Markov canvas missed its exact resolved-text read.");

        const string name = "FavHeart";
        var stock = XDocument.Load(Path.Combine(gameData, "TextConstants.xml")).Descendants("glyph")
            .Single(node => (string)node.Attribute("Name") == name);
        var glyph = new TextConstants.GlyphData { Name = name, Glyph = (string)stock.Attribute("Glyph"), Color = (string)stock.Attribute("Color") };
        var nav = AccessTools.DeclaredMethod(typeof(BookUI), nameof(BookUI.RenderNavShortcuts));
        var colors = AccessTools.DeclaredMethod(typeof(MarkupShaders), nameof(MarkupShaders.Find));
        var fixture = new Harmony("qudzh.fixture.markov-lines");
        var previous = BookUI.Buffer;
        bool previousMarkup = Markup.Enabled;
        var glyphs = TextConstants.Glyphs;
        bool addedGlyph = glyphs.TryAdd(name, glyph);
        try
        {
            const string literal = "Literal {{Y|=glyph.strip:FavHeart=}}.";
            const string edited = "Edited {{Y|=glyph.strip:FavHeart=}}.";
            string nativeLiteral = GameText.VariableReplace(literal);
            string nativeEdited = GameText.VariableReplace(edited);
            Check(!string.IsNullOrEmpty(glyph.Glyph) && nativeLiteral == "Literal {{Y|" + glyph.Glyph + "}}."
                && nativeEdited == "Edited {{Y|" + glyph.Glyph + "}}.", "The original book variable did not render the stock favorite glyph.");
            var reviewed = new BookPage("fixture viewed book", "")
            {
                Lines = new List<string> { literal, literal },
                LeftMargin = 4,
                TopMargin = 1,
            };
            var original = new BookPage("fixture raw book", "")
            {
                Lines = new List<string> { literal },
                LeftMargin = 8,
                TopMargin = 2,
            };
            MarkovPageRenderArchivePatch.Remember(reviewed);
            reviewed.Lines[1] = edited;
            fixture.Patch(nav, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(SkipArchiveBookNavigation)));
            fixture.Patch(colors, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(UseArchiveBookBaseColor)));
            Markup.Enabled = true;
            var book = new MarkovBook { Pages = new List<BookPage> { reviewed, original } };
            void CheckRow(BookPage page, int index, string expected)
            {
                string plain = ColorUtility.StripFormatting(expected);
                int top = page.TopMargin + index + 1;
                string shown = new string(Enumerable.Range(page.LeftMargin, plain.Length)
                    .Select(x => BookUI.Buffer[x, top].Char).ToArray());
                Check(shown == plain, "The original Markov renderer wrote the wrong text, page or margin: " + shown);
            }
            BookUI.Buffer = ScreenBuffer.create(80, 25);
            BookUI.RenderPage(book, 0);
            CheckRow(reviewed, 0, chinese ? literal : nativeLiteral);
            CheckRow(reviewed, 1, nativeEdited);
            BookUI.Buffer = ScreenBuffer.create(80, 25);
            BookUI.RenderPage(book, 1);
            CheckRow(original, 0, nativeLiteral);
            Check(reviewed.Lines.SequenceEqual(new[] { literal, edited }) && original.Lines[0] == literal,
                "Book rendering rewrote a page or an authored line.");
            Console.WriteLine("Archived Markov page renderer: resolved text, edited and native lines, original margins and English fallback.");
        }
        finally
        {
            BookUI.Buffer = previous;
            Markup.Enabled = previousMarkup;
            fixture.Unpatch(nav, HarmonyPatchType.Prefix, fixture.Id);
            fixture.Unpatch(colors, HarmonyPatchType.Prefix, fixture.Id);
            if (addedGlyph)
                glyphs.Remove(name);
        }
    }
}
