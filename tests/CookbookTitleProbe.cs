using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using ConsoleLib.Console;
using Genkit;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using HistoryKit;
using Newtonsoft.Json;
using XRL;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Core;
using XRL.Language;
using XRL.Liquids;
using XRL.Rules;
using XRL.World;
using XRL.World.Parts;
using XRL.World.Text;

internal static partial class QuestPreviewProbe
{
    private const string FixtureCorpus = "LibraryCorpus.json";
    private const string FixtureIngredient = "QudZhCookbookIngredientFixture";
    private static GameObject cookbookFocus;
    private static int cookbookSeed;
    private static string cookbookRawTitle;
    private static int cookbookGenerated;

    private sealed class CookbookTitleRandom : Random
    {
        internal int Branch = -1;

        internal CookbookTitleRandom(int seed) : base(seed) { }

        public override int Next(int minValue, int maxValue)
        {
            int result = base.Next(minValue, maxValue);
            if (Branch == -1 && minValue == 0 && maxValue == 8)
                Branch = result;
            return result;
        }
    }

    [HarmonyPatch(typeof(GameObjectFactory), nameof(GameObjectFactory.CreateObject), new[] { typeof(string) })]
    private static class CookbookFactoryProbe
    {
        private static bool Prefix(string ObjectBlueprint, ref GameObject __result)
        {
            if (cookbookFocus == null)
                return true;
            if (ObjectBlueprint == FixtureIngredient)
            {
                __result = cookbookFocus;
                return false;
            }
            if (ObjectBlueprint != "StandaloneMarkovBook")
                return true;
            __result = CookbookObject(ObjectBlueprint, "");
            var book = new MarkovBook { ParentObject = __result };
            book.SetContents(cookbookSeed, FixtureCorpus);
            cookbookRawTitle = book.Title;
            cookbookGenerated++;
            return false;
        }
    }

    [HarmonyPatch(typeof(PopulationManager), nameof(PopulationManager.RollOneFrom))]
    private static class CookbookPopulationProbe
    {
        private static bool Prefix(string PopulationName, ref PopulationResult __result)
        {
            if (cookbookFocus == null || PopulationName != "Ingredients0")
                return true;
            __result = new PopulationResult(FixtureIngredient);
            return false;
        }
    }

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.Destroy))]
    private static class CookbookDestroyProbe
    {
        private static bool Prefix(GameObject __instance, ref bool __result)
        {
            if (cookbookFocus == null || (__instance != cookbookFocus && __instance.Blueprint != "StandaloneMarkovBook"))
                return true;
            __result = true;
            return false;
        }
    }

    private static GameObject CookbookObject(string id, string name)
    {
        var obj = new GameObject { Render = new Render { DisplayName = name } };
        GC.SuppressFinalize(obj);
        obj.SetBlueprint(new GameObjectBlueprint { Name = id });
        return obj;
    }

    private static string VerifyCookbookTitles(bool chinese, string gameData, string workshop, string catalog,
        IReadOnlyDictionary<string, (string Source, string Text)> markovDialogueFrames)
    {
        const string module = "HallelujahJeff.QudZhWorkshopProbe.";
        var titleText = AccessTools.TypeByName(module + "MarkovTitleText");
        if (titleText == null)
            return null;

        var capture = AccessTools.TypeByName(module + "MarkovTitleCapturePatch");
        var content = AccessTools.Method(typeof(MarkovBook), nameof(MarkovBook.SetContents));
        var instructions = PatchProcessor.GetCurrentInstructions(content);
        Check(instructions.Count(instruction => instruction.Calls(AccessTools.Method(capture, "Generate"))) == 1
            && instructions.Count(instruction => instruction.Calls(AccessTools.Method(capture, "Bind"))) == 5,
            "The original Markov title or decoration argument was not intercepted.");
        var corpusPatch = AccessTools.TypeByName(module + "MarkovTitleCorpusPatch");
        var loadCorpus = AccessTools.Method(typeof(MarkovChainData), nameof(MarkovChainData.LoadFromFile));
        Check(PatchProcessor.GetCurrentInstructions(loadCorpus).Count(
            instruction => instruction.Calls(AccessTools.Method(corpusPatch, "FromJson"))) == 1,
            "The original corpus loader is not stamping its actual input.");

        string input = File.ReadAllText(Path.Combine(gameData, FixtureCorpus));
        var corpus = JsonConvert.DeserializeObject<MarkovChainData>(input);
        corpus.OnAfterDeserialize();
        AccessTools.Method(titleText, "Stamp").Invoke(null, new object[] { corpus, input });
        var oldCorpus = MarkovBook.CorpusData;
        MarkovBook.CorpusData = new Dictionary<string, MarkovChainData> { [FixtureCorpus] = corpus };

        var oldCore = XRLCore.Core;
        var oldStat = (Stat.Rand, Stat.Rnd, Stat.Rnd2, Stat.Rnd4, Stat.Rnd5, Calc.R);
        var oldHistory = HistoricStringExpander.nullHistory;
        var factoryField = AccessTools.Field(typeof(GameObjectFactory), "_Factory");
        var oldFactory = factoryField.GetValue(null);
        var liquidField = AccessTools.Field(typeof(LiquidVolume), "_Liquids");
        var oldLiquids = liquidField.GetValue(null);
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.StringGameState = new Dictionary<string, string>();
        XRLCore.Core = core;
        factoryField.SetValue(null, new GameObjectFactory());
        var liquid = new BaseLiquid();
        liquid.ID = "salt";
        liquid.Blueprint = Blank<LiquidBlueprint>();
        liquid.Blueprint.DisplayName = "盐";
        liquid.Blueprint.PreparedCookingIngredient = "salt";
        liquidField.SetValue(null, new StringMap<BaseLiquid> { ["salt"] = liquid });
        cookbookFocus = CookbookObject(FixtureIngredient, chinese ? "星苹果" : "starapple");
        string mealTitle = null;
        try
        {
            WithWorkshopStatusStrings(chinese, workshop, () => VerifyEpitaphs(chinese));
            var genericPool = HistoricSpice.root["nativeTemplateReview"]?["cooking"]?["cookbooks"] as Newtonsoft.Json.Linq.JObject;
            var genericBranches = new HashSet<int>();
            for (int seed = 0; seed < 48; seed++)
            {
                var generic = Generate(seed, "Generic");
                genericBranches.Add(generic.Branch);
                Check(generic.Draws == (generic.Branch is >= 2 and <= 5 ? 1 : 0)
                    && (chinese ? HasChinese(generic.Title) && generic.Title.Contains(StatusMark) : !HasChinese(generic.Title)),
                    "Generic cookbooks missed their reviewed title or used another branch: " + generic.Title);
                if (!chinese)
                    continue;
                var reviewed = genericPool["genericName"];
                try
                {
                    genericPool.Remove("genericName");
                    var original = Generate(seed, "Generic");
                    Check(generic.Branch == original.Branch && generic.Draws == original.Draws
                        && generic.Raw == original.Raw && generic.Rng == original.Rng,
                        "Generic cookbook display changed the original choice or random state.");
                }
                finally
                {
                    genericPool["genericName"] = reviewed;
                }
            }
            Check(genericBranches.SetEquals(Enumerable.Range(0, 8)), "The generic cookbook probe missed a branch.");
            var ornaments = new HashSet<string>();
            for (int seed = 0; seed < 192; seed++)
            {
                cookbookSeed = seed;
                string original = "=MARKOVTITLE=".StartReplace().ToString();
                var rng = (Stat.Rand.Next(), Stat.Rnd.Next(), Stat.Rnd2.Next(), Stat.Rnd4.Next(), Stat.Rnd5.Next(), Calc.R.Next());
                string decoration = MarkovTitleDecoration(original);
                ornaments.Add(decoration);
                string display = "=MARKOVTITLE:reviewZh=".StartReplace().ToString();
                Check(cookbookRawTitle == original && rng == (Stat.Rand.Next(), Stat.Rnd.Next(), Stat.Rnd2.Next(),
                    Stat.Rnd4.Next(), Stat.Rnd5.Next(), Calc.R.Next()), "Markov display changed the canonical title or random state.");
                Check(chinese ? HasChinese(display) && MarkovTitleDecoration(display) == decoration && !display.Contains("Unabridged")
                        && !display.Contains(", Vol. ") && !display.EndsWith(" Edition", StringComparison.Ordinal) : display == original,
                    "A reviewed title failed decoration or English fallback: " + original + " / " + display);
            }
            Check(ornaments.SetEquals(new[] { "", "volume", "edition", "complete" }), "Generation did not exercise all four title decorations.");
            VerifyRestoredMarkovTitles(chinese, gameData);

            const string rawPlural = "=spice:cooking.cookbooks.focalName.!random|plural=";
            const string rawNormal = "=spice:cooking.cookbooks.focalName.!random=";
            var lookup = AccessTools.Method(typeof(StringsLoader), "ContextStrings");
            var plain = (StringMap<string>)lookup.Invoke(null, new object[] { "Cookbook Focus Name" });
            var plural = (StringMap<string>)lookup.Invoke(null, new object[] { "Cookbook Focus Name, not preserve or liquid" });
            plain.TryGetValue(rawNormal, out string plainFrame);
            plural.TryGetValue(rawPlural, out string pluralFrame);
            var titleRoutes = new HashSet<int>();
            try
            {
                foreach (string mode in new[] { "solid", "preserve", "liquid" })
                {
                    cookbookFocus = CookbookObject(FixtureIngredient, chinese ? "星苹果" : "starapple");
                    string focus = chinese ? "星苹果" : "starapple";
                    if (mode == "preserve")
                        cookbookFocus.GetBlueprint().Tags["Preservable"] = "";
                    if (mode == "liquid")
                    {
                        var volume = new LiquidVolume { Primary = "salt", Volume = 3 };
                        volume.ComponentLiquids.Add("salt", 1000);
                        cookbookFocus.LiquidVolume = volume;
                        cookbookFocus.PartsList.Add(volume);
                        focus = chinese ? "盐" : "salt";
                    }
                    for (int seed = 0; seed < 48; seed++)
                    {
                        var display = Generate(seed);
                        titleRoutes.Add(display.Branch);
                        Check((display.Draws == 1) == (display.Branch is >= 3 and <= 5),
                            "The selected cookbook branch drew an unexpected standalone book: " + display.Branch + " / " + display.Draws);
                        Check(display.Title.IndexOf(focus, StringComparison.OrdinalIgnoreCase) >= 0 && (chinese
                            ? display.Title.StartsWith("《", StringComparison.Ordinal) && display.Title.EndsWith("》" + StatusMark, StringComparison.Ordinal)
                                && !display.Title.Contains("《《") && display.Title.IndexOf(StatusMark, StringComparison.Ordinal)
                                == display.Title.Length - StatusMark.Length && !display.Title.Contains("MARKOVTITLE")
                            : !display.Title.Contains(StatusMark)), "Generated cookbook missed its original focus or title frame: " + display.Title);
                        if (!chinese)
                            continue;
                        if (display.Draws == 1)
                            mealTitle ??= display.Title;
                        plain[rawNormal] = rawNormal;
                        plural[rawPlural] = rawPlural;
                        var original = Generate(seed);
                        plain[rawNormal] = plainFrame;
                        plural[rawPlural] = pluralFrame;
                        Check(display.Rng == original.Rng && display.Branch == original.Branch
                            && display.Draws == original.Draws && display.Raw == original.Raw,
                            "Cookbook display changed its branch, standalone title or random state.");
                    }
                }
                Check(titleRoutes.SetEquals(Enumerable.Range(0, 8)), "The title probe missed a cookbook branch.");
            }
            finally
            {
                if (plainFrame == null) plain.Remove(rawNormal);
                if (pluralFrame == null) plural.Remove(rawPlural);
            }
            VerifyReadableMarkovBooks(chinese, core, corpus);
            VerifyMarkovPageRendering(chinese, gameData);
            VerifyGolemIncantations(chinese, core.Game);
            VerifyGolemConstruction(chinese, catalog);
            VerifyFinishedGolemAndDisguises(chinese, catalog);
            VerifyMarkovSpeech(chinese, markovDialogueFrames, gameData);
            if (chinese)
            {
                VerifyMarkovClueTitles(catalog, titleText);
                core.Game.StringGameState["*Sultan1Name*"] = "雾叶";
                var project = AccessTools.Method(titleText, "Project");
                string digest = (string)AccessTools.Method(titleText, "Text").Invoke(null, new object[] { "SourceDigest" });
                string named = (string)project.Invoke(null, new object[] { "Resheph and 雾叶", digest });
                Check(named == "瑞舍夫、雾叶·流浪者的回忆", "A generated title lost a corpus row or a world character: " + named);
                var foreign = JsonConvert.DeserializeObject<MarkovChainData>(input);
                foreign.OnAfterDeserialize();
                AccessTools.Method(titleText, "Stamp").Invoke(null, new object[] { foreign, input + "\n" });
                MarkovBook.CorpusData[FixtureCorpus] = foreign;
                cookbookSeed = 13;
                string unsupported = "=MARKOVTITLE:reviewZh=".StartReplace().ToString();
                Check(unsupported == cookbookRawTitle, "An unsupported corpus was matched by the stock title fingerprint.");
            }

            (string Title, string Raw, int Draws, int Branch, (int, int, int, int, int, int) Rng) Generate(int seed, string style = "Focal")
            {
                cookbookSeed = seed + 500;
                cookbookGenerated = 0;
                cookbookRawTitle = null;
                Stat.ReseedFrom(seed);
                var choices = new CookbookTitleRandom(seed);
                Stat.Rnd4 = choices;
                HistoricStringExpander.nullHistory = core.Game.sultanHistory = new History(0, choices);
                var book = new Cookbook { Style = style, Tier = 0, NumberOfIngredients = "0",
                    ParentObject = CookbookObject("FocalCookbook", "") };
                book.GenerateCookbook();
                Check(book.recipes.Count == 0 && book.Tier == 0, "Cookbook title generation changed its recipes or gameplay data.");
                return (ColorUtility.StripFormatting(book.ParentObject.Render.DisplayName), cookbookRawTitle, cookbookGenerated, choices.Branch,
                    (Stat.Rand.Next(), Stat.Rnd.Next(), Stat.Rnd2.Next(), Stat.Rnd4.Next(), Stat.Rnd5.Next(), Calc.R.Next()));
            }
        }
        finally
        {
            cookbookFocus = null;
            MarkovBook.CorpusData = oldCorpus;
            XRLCore.Core = oldCore;
            (Stat.Rand, Stat.Rnd, Stat.Rnd2, Stat.Rnd4, Stat.Rnd5, Calc.R) = oldStat;
            HistoricStringExpander.nullHistory = oldHistory;
            liquidField.SetValue(null, oldLiquids);
            factoryField.SetValue(null, oldFactory);
        }
        System.Console.WriteLine("Cookbook titles: 192 original Markov titles, 144 focal books, all decorations and random streams.");
        return mealTitle;
    }

    private static void VerifyRestoredMarkovTitles(bool chinese, string gameData)
    {
        const string raw = "The Logs and Personal Notes I Authored";
        const string localized = "夜里的盐路";
        var saved = (XRLCore.DataPath, MarkovBook.CorpusData, Stat.Rand, Stat.Rnd, Stat.Rnd2, Stat.Rnd4, Stat.Rnd5, Calc.R);
        var rng = Enumerable.Range(1, 6).Select(seed => new Random(seed)).ToArray();
        try
        {
            XRLCore.DataPath = gameData;
            MarkovBook.CorpusData = new Dictionary<string, MarkovChainData>();
            (Stat.Rand, Stat.Rnd, Stat.Rnd2, Stat.Rnd4, Stat.Rnd5, Calc.R) = (rng[0], rng[1], rng[2], rng[3], rng[4], rng[5]);
            GameObject Restored(string title, string corpus)
            {
                var owner = CookbookObject("restored title fixture", title);
                owner.AddPart(new MarkovBook { ParentObject = owner, Title = title, BookSeed = 871, BookCorpus = corpus },
                    DoRegistration: false);
                return owner;
            }
            foreach (var (title, expected) in new[]
            {
                (raw, localized),
                (raw + ", Vol. IX", "《夜里的盐路》，第 9 卷"),
                ("《" + raw + "》，第 IX 卷", "《夜里的盐路》，第 9 卷"),
                (raw + ", 21st Edition", "《夜里的盐路》，第 21 版"),
                ("《" + raw + "》，第 2nd 版", "《夜里的盐路》，第 2 版"),
                (raw + ": Unabridged: Unabridged", "夜里的盐路（完整版）"),
                ("《" + raw + "》：足本: Unabridged", "夜里的盐路（完整版）"),
            })
            {
                var owner = Restored(title, FixtureCorpus);
                var book = owner.GetPart<MarkovBook>();
                string display = chinese ? expected : title;
                var inventory = new DescriptionBuilder { Object = owner, Color = "Y" };
                inventory.AddBase(title);
                Check(MarkovReadDisplayPatch.Title(book) == display
                    && inventory.ToString().Contains(display, StringComparison.Ordinal)
                    && MarkovTitleText.BookName(owner, "player's title") == "player's title"
                    && book.Title == title && owner.Render.DisplayName == title && book.BookSeed == 871
                    && book.BookCorpus == FixtureCorpus && book.Sentence == null && book.Pages == null,
                    "The restored Markov title, source data or display surfaces changed: " + title + " / " + MarkovReadDisplayPatch.Title(book));
            }
            Check(MarkovBook.CorpusData.Count == 0 && ReferenceEquals(Stat.Rand, rng[0]) && ReferenceEquals(Stat.Rnd, rng[1])
                && ReferenceEquals(Stat.Rnd2, rng[2]) && ReferenceEquals(Stat.Rnd4, rng[3]) && ReferenceEquals(Stat.Rnd5, rng[4])
                && ReferenceEquals(Calc.R, rng[5]) && rng.Select(random => random.Next())
                    .SequenceEqual(Enumerable.Range(1, 6).Select(seed => new Random(seed).Next())),
                "Displaying a restored book loaded its corpus or consumed gameplay randomness.");
            MarkovBook.CorpusData[FixtureCorpus] = new MarkovChainData();
            Check(MarkovTitleText.BookName(Restored(raw, FixtureCorpus), raw) == raw
                && MarkovTitleText.BookName(Restored(raw, "OtherCorpus.json"), raw) == raw,
                "A restored book from an unsupported corpus was translated.");
        }
        finally
        {
            (XRLCore.DataPath, MarkovBook.CorpusData, Stat.Rand, Stat.Rnd, Stat.Rnd2, Stat.Rnd4, Stat.Rnd5, Calc.R) = saved;
        }
        Console.WriteLine("Restored Markov titles: reported save title, both stock decoration forms, original book fields, and untouched RNG.");
    }

    private static string MarkovTitleDecoration(string title)
        => title.Contains(", Vol. ", StringComparison.Ordinal) || title.EndsWith(" 卷", StringComparison.Ordinal) ? "volume"
            : title.EndsWith(" Edition", StringComparison.Ordinal) || title.EndsWith(" 版", StringComparison.Ordinal) ? "edition"
            : title.EndsWith(": Unabridged", StringComparison.Ordinal) || title.EndsWith("（完整版）", StringComparison.Ordinal) ? "complete" : "";

    private static void VerifyMarkovClueTitles(string catalog, Type titleText)
    {
        const string scope = "QudL10n Markov Isner complete clue";
        var present = AccessTools.Method(AccessTools.TypeByName(titleText.Namespace + ".MarkovTitleClues"), "Present");
        var clues = XElement.Load(catalog).Elements("string").Where(node => (string)node.Attribute("Context") == scope).ToArray();
        Check(clues.Length == 84, "Incorrect documented clue title count.");
        foreach (var node in clues)
        {
            string original = ((string)node.Attribute("ID")).Replace(",", "").Replace(".", "")
                .Replace("=landmark=", "Red Rock").Replace("=direction=", "north").Replace("=distance=", "7");
            string expected = ((string)node.Attribute("Value")).Replace("=landmark=", "红岩")
                .Replace("=direction=", "北").Replace("=distance=", "7");
            Check((string)present.Invoke(null, new object[] { "Of the " + original }) == expected,
                "A Markov title clue changed its object, direction, or distance: " + original);
        }
    }
}
