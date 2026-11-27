using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using Genkit;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using HistoryKit;
using Newtonsoft.Json.Linq;
using Qud.API;
using XRL;
using XRL.Annals;
using XRL.Collections;
using XRL.Core;
using XRL.Language;
using XRL.Names;
using XRL.Rules;
using XRL.World;
using XRL.World.Parts;
using XRL.World.ZoneBuilders;
using Strings = XRL.Language.Strings;

internal static partial class QuestPreviewProbe
{
    private static HashSet<int> farmFrames;
    private static object wallVillage;
    private static string wallStyle;
    private static string wallConstruction;
    private static Queue<GameObject> wallPlants;
    private static Queue<GameObject> wallAnimals;

    private static bool WallPopulationName(object __instance, string __0, ref string __result)
    {
        if (__instance != wallVillage || __0 is not ("Village_VillageWallStyle" or "Village_ConstructionAdjectives"))
            return true;
        __result = __0 == "Village_VillageWallStyle" ? "QudZhVillageWallFixture" : "QudZhVillageConstructionFixture";
        return false;
    }

    private static bool WallPopulation(string PopulationName, ref PopulationResult __result)
    {
        if (wallVillage == null || PopulationName is not ("QudZhVillageWallFixture" or "QudZhVillageConstructionFixture"))
            return true;
        __result = new PopulationResult(PopulationName == "QudZhVillageWallFixture" ? wallStyle : wallConstruction);
        return false;
    }

    private static bool WallPlant(object __instance, ref GameObject __result)
    {
        if (__instance != wallVillage)
            return true;
        __result = wallPlants.Dequeue();
        return false;
    }

    private static bool WallAnimal(object __instance, ref GameObject __result)
    {
        if (__instance != wallVillage)
            return true;
        __result = wallAnimals.Dequeue();
        return false;
    }

    private static bool WallObject(string ObjectBlueprint, ref GameObject __result)
    {
        if (wallVillage == null || ObjectBlueprint is not ("BaseSedimentaryRock" or "BrinestalkWall" or "Chiliad CanvasWall"))
            return true;
        __result = new GameObject();
        GC.SuppressFinalize(__result);
        __result.SetBlueprint(new GameObjectBlueprint { Name = ObjectBlueprint });
        __result.AddPart(new Render { ParentObject = __result, DisplayName = "fixture", Tile = "Items/fixture.bmp" }, DoRegistration: false);
        __result.AddPart(new Description { ParentObject = __result }, DoRegistration: false);
        return false;
    }

    private static void VerifyVillageWalls(bool chinese, string catalog)
    {
        const string scope = "VillageBase getAVillageWall ";
        const string bone = "Replacer =GameObject.bone.of.name= ";
        const string skin = "Replacer =GameObject.skin.of.name= ";
        const string codaScope = "HallelujahJeff.QudZh.CodaStructure";
        var records = XElement.Load(catalog).Elements("string").Select(node =>
            ((string)node.Attribute("Context"), (string)node.Attribute("ID"), (string)node.Attribute("Value"))).ToArray();
        var frames = records.Where(row => row.Item1?.StartsWith(scope, StringComparison.Ordinal) == true
            || row.Item1?.StartsWith(bone, StringComparison.Ordinal) == true
            || row.Item1?.StartsWith(skin, StringComparison.Ordinal) == true)
            .Select(row => (Context: row.Item1, ID: row.Item2, Display: row.Item3)).ToArray();
        if (frames.Length == 0)
            return;
        Check(frames.Length == 12, "Expected eight wall frames and four material name variants.");
        var codaFrames = records.Where(row => row.Item1 == codaScope)
            .Select(row => (Context: row.Item1, ID: row.Item2, Display: row.Item3)).ToArray();
        bool codaAvailable = codaFrames.Length > 0;
        if (codaAvailable)
        {
            Check(codaFrames.Length == 12, "Expected four coda names, seven distinct descriptions and the optional style.");
            var patch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.CodaStructurePatch");
            foreach (var (method, adapter, nameCalls, detailCalls) in new[] {
                (nameof(VillageCodaBase.getAVillageWall), "WallDescription", 4, 6),
                (nameof(VillageCodaBase.getAVillageCanvas), "CanvasDescription", 1, 2),
            })
            {
                var code = PatchProcessor.GetCurrentInstructions(AccessTools.Method(typeof(VillageCodaBase), method));
                var calls = code.Select(op => op.operand).OfType<MethodInfo>().Where(info => info.DeclaringType == patch).ToArray();
                Check(calls.Count(info => info.Name.EndsWith("Name", StringComparison.Ordinal)) == nameCalls
                    && calls.Count(info => info.Name == adapter) == detailCalls
                    && (nameCalls == 4 || calls.Count(info => info.Name == "CanvasInspiration") == 2),
                    "Original coda structure output sites did not bind: " + method);
            }
        }
        if (chinese)
        {
            var root = HistoricSpice.root;
            var source = (JObject)root["elements"];
            var localized = (JObject)root["nativeTemplateReview"]["elements"];
            Check(source.Properties().Select(item => item.Name).SequenceEqual(localized.Properties().Select(item => item.Name))
                && source.Properties().All(item => item.Value["adjectives"].Count() == localized[item.Name]["adjectives"].Count())
                && root["instancesOf"]["tar"].Count() == root["nativeTemplateReview"]["instancesOf"]["tar"].Count(),
                "Village wall spice pools acquired a different draw count or order.");
        }
        var table = AccessTools.Method(typeof(StringsLoader), "ContextStrings");
        var strings = frames.Select(row => ((StringMap<string>)table.Invoke(null, new object[] { row.Context }), row.ID, row.Display)).ToArray();
        var codaStrings = codaFrames.Select(row => ((StringMap<string>)table.Invoke(null, new object[] { row.Context }), row.ID, row.Display)).ToArray();
        var oldCore = XRLCore.Core;
        var oldGenders = Gender.Genders;
        var oldNeuter = Gender.DefaultNeuter;
        var oldStat = (Stat.Rand, Stat.Rnd, Stat.Rnd2, Stat.Rnd4, Stat.Rnd5, Calc.R);
        var oldHistory = HistoricStringExpander.nullHistory;
        var factoryField = AccessTools.Field(typeof(GameObjectFactory), "_Factory");
        var oldFactory = factoryField.GetValue(null);
        var fixture = new Harmony("hallelujahjeff.qud.zh.wall.fixture");
        var patches = new[] {
            (AccessTools.Method(typeof(VillageBase), nameof(VillageBase.ResolvePopulationTableName)), nameof(WallPopulationName)),
            (AccessTools.Method(typeof(PopulationManager), nameof(PopulationManager.RollOneFrom)), nameof(WallPopulation)),
            (AccessTools.Method(typeof(VillageBase), nameof(VillageBase.getARegionalPlant)), nameof(WallPlant)),
            (AccessTools.Method(typeof(VillageBase), nameof(VillageBase.getARegionalCreature)), nameof(WallAnimal)),
            (AccessTools.Method(typeof(VillageCodaBase), nameof(VillageCodaBase.ResolvePopulationTableName)), nameof(WallPopulationName)),
            (AccessTools.Method(typeof(VillageCodaBase), nameof(VillageCodaBase.getARegionalPlant)), nameof(WallPlant)),
            (AccessTools.Method(typeof(VillageCodaBase), nameof(VillageCodaBase.getARegionalCreature)), nameof(WallAnimal)),
            (AccessTools.Method(typeof(GameObjectFactory), nameof(GameObjectFactory.CreateObject), new[] { typeof(string) }), nameof(WallObject)),
        };
        try
        {
            var core = Blank<XRLCore>();
            core.Game = Blank<XRLGame>();
            core.Game.Player = new GamePlayer();
            core.Game.StringGameState = new Dictionary<string, string>();
            XRLCore.Core = core;
            Gender.DefaultNeuter = new Gender("neuter");
            Gender.Genders = new StringMap<Gender> { ["neuter"] = Gender.DefaultNeuter };
            factoryField.SetValue(null, new GameObjectFactory());
            foreach (var (method, name) in patches)
                fixture.Patch(method, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), name)));
            var poplar = CookbookObject("WallPoplar", chinese ? "{{G|沉水杨〔本轮〕}}" : "{{G|water poplar}}");
            var willow = CookbookObject("WallWillow", chinese ? "盐柳" : "salt willow");
            var animal = CookbookObject("WallCrab", chinese ? "{{C|咬颚兽〔本轮〕}}" : "{{C|snapjaw}}");
            var named = CookbookObject("WallNamed", chinese ? "{{M|裂角〔本轮〕}}" : "{{M|Split Horn}}");
            foreach (var (obj, tile, color) in new[] { (poplar, "G", "y"), (willow, "g", "Y"), (animal, "C", "r"), (named, "M", "b") })
            {
                obj.Render.ColorString = "&" + tile;
                obj.Render.TileColor = "&" + tile;
                obj.Render.DetailColor = color;
            }
            poplar.SetStringProperty("SemanticPlank", "stave");
            willow.SetStringProperty("SemanticFiber", "strip");
            willow.SetStringProperty("SemanticFiberMaterial", "bark");
            animal.SetStringProperty("SemanticHardMaterial", "chitin");
            animal.SetIntProperty("ProperNoun", -1);
            named.SetIntProperty("ProperNoun", 1);
            animal.SetStringProperty("Species", "snapjaw");
            named.SetStringProperty("Species", "snapjaw");
            named.GetBlueprint().xTags = new Dictionary<string, Dictionary<string, string>> {
                ["TextFragments"] = new Dictionary<string, string> { ["Skin"] = "cuticle" },
            };
            int SeedFor(int seed, int draw)
            {
                while (true)
                {
                    Stat.ReseedFrom(seed);
                    if (Stat.Random(1, 2) == draw)
                        return seed;
                    seed++;
                }
            }
            var common = new[] {
                ("planks", 1, new[] { poplar, poplar }, Array.Empty<GameObject>(), "沉水杨篱墙", "绳子"),
                ("planks", 1, new[] { poplar, willow }, Array.Empty<GameObject>(), "沉水杨篱墙", "盐柳的树皮制成的条带"),
                ("planks", 2, new[] { poplar }, new[] { named }, "沉水杨篱墙", "裂角的表皮"),
                ("bone", 1, Array.Empty<GameObject>(), new[] { animal }, "咬颚兽甲壳质压成的墙", "几只被宰杀的咬颚兽"),
                ("bone", 1, Array.Empty<GameObject>(), new[] { named }, "裂角的骨压成的墙", "从裂角身上取下的骨"),
            };
            var codaOnly = new[] {
                ("planks", 2, new[] { poplar }, new[] { animal }, "沉水杨篱墙", "咬颚兽的皮"),
                ("canvas", 1, Array.Empty<GameObject>(), new[] { animal }, "咬颚兽皮帐篷", "取自咬颚兽的皮"),
                ("canvas", 1, Array.Empty<GameObject>(), new[] { named }, "咬颚兽表皮帐篷", "取自裂角的表皮"),
            };
            foreach (bool coda in codaAvailable ? new[] { false, true } : new[] { false })
            foreach (var (style, draw, plants, animals, name, material) in coda ? common.Concat(codaOnly) : common)
            for (int sample = 0; sample < (style == "canvas" ? 64 : 4); sample++)
            {
                int seed = SeedFor(sample * 29, draw);
                (string Name, string Text, string Blueprint, string Color, string Tile, string Detail, int[] Random) Run(bool translate)
                {
                    if (chinese)
                    {
                        foreach (var (group, id, display) in strings)
                            group[id] = translate ? display : id;
                        foreach (var (group, id, display) in codaStrings)
                            group[id] = translate ? display : "";
                    }
                    Stat.ReseedFrom(seed);
                    HistoricStringExpander.nullHistory = new History(0, new Random(seed));
                    var village = coda ? null : new VillageBase();
                    var codaVillage = coda ? new VillageCodaBase() : null;
                    wallVillage = (object)village ?? codaVillage;
                    wallStyle = style;
                    wallConstruction = sample % 2 == 0 ? null : "<spice.elements.glass.adjectives.!random>";
                    wallPlants = new Queue<GameObject>(plants);
                    wallAnimals = new Queue<GameObject>(animals);
                    GameObject Wall() => coda ? codaVillage.getAVillageWall() : village.getAVillageWall();
                    GameObject wall = Wall();
                    GameObject copy = Wall();
                    GC.SuppressFinalize(wall);
                    GC.SuppressFinalize(copy);
                    Check(wall != copy && wall != (coda ? codaVillage.villageWallPrototype : village.villageWallPrototype)
                        && wallPlants.Count + wallAnimals.Count == 0
                        && copy.DisplayName == wall.DisplayName && copy.GetPart<Description>().Short == wall.GetPart<Description>().Short,
                        "The original generated wall cache or copy changed.");
                    return (wall.DisplayName, wall.GetPart<Description>().Short, wall.Blueprint,
                        wall.Render.ColorString, wall.Render.TileColor, wall.Render.DetailColor,
                        new[] { Stat.Rand.Next(), Stat.Rnd.Next(), Stat.Rnd2.Next(), Stat.Rnd4.Next(), Stat.Rnd5.Next(),
                            Calc.R.Next(), HistoricStringExpander.nullHistory.r.Next() });
                }
                var original = Run(false);
                var display = Run(true);
                Check(display.Random.SequenceEqual(original.Random)
                    && (display.Blueprint, display.Color, display.Tile, display.Detail) == (original.Blueprint, original.Color, original.Tile, original.Detail),
                    "The wall text changed the original dice, material type or colours.");
                string expectedMaterial = !coda || style != "bone" ? material : animals[0] == named ? "从裂角身上取下的坚硬骨" : "几只咬颚兽被宰杀后";
                Check(chinese ? display.Name == name + StatusMark && display.Text.EndsWith(StatusMark, StringComparison.Ordinal)
                        && display.Text.Contains(expectedMaterial) && !display.Name.Contains("〔本轮〕") && !display.Text.Contains("〔本轮〕")
                        && (style != "planks" || display.Text.Contains("杆材"))
                    : (display.Name, display.Text) == (original.Name, original.Text) && !display.Text.Contains(StatusMark),
                    "Wrong generated wall name or detail: " + display.Name + " / " + display.Text);
                if (coda && chinese)
                {
                    Check(!display.Text.Any(ch => ch is >= 'a' and <= 'z' or >= 'A' and <= 'Z')
                        && !display.Text[..^StatusMark.Length].Contains(StatusMark)
                        && (style == "canvas" || display.Text.Contains("式样") == (sample % 2 != 0)),
                        "Coda structure retained English, duplicated a marker or lost an original draw: " + display.Text);
                    if (style != "canvas")
                    {
                        var vocabulary = HistoricSpice.root;
                        var parts = new[] { new[] { "instancesOf", "tar" }, new[] { "elements", "glass", "adjectives" } };
                        foreach (string[] path in parts.Take(sample % 2 == 0 ? 1 : 2))
                        {
                            JToken english = vocabulary;
                            JToken reviewed = vocabulary["nativeTemplateReview"];
                            foreach (string key in path)
                            {
                                english = english[key];
                                reviewed = reviewed[key];
                            }
                            var draws = english.Values<string>().Zip(reviewed.Values<string>(), (en, zh) => (en, zh));
                            Check(draws.Any(draw => original.Text.IndexOf(" " + draw.en + " ", StringComparison.OrdinalIgnoreCase) >= 0
                                && display.Text.Contains(draw.zh)), "Coda wall changed the original wall word: " + original.Text + " / " + display.Text);
                        }
                    }
                }
            }
            if (codaAvailable)
            {
                string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
                var locale = Blank<ModInfo>();
                locale.ID = ScopedStringLoadPatch.ModId;
                WithProbeStringLayer(chinese, () => new[] { standalone },
                    () => VerifyStoredCodaWallDescriptions(chinese), locale, standaloneOnly: true);
            }
        }
        finally
        {
            if (chinese)
                foreach (var (group, id, display) in strings.Concat(codaStrings))
                    group[id] = display;
            foreach (var (method, name) in patches)
                fixture.Unpatch(method, AccessTools.Method(typeof(QuestPreviewProbe), name));
            wallVillage = null;
            wallStyle = wallConstruction = null;
            wallPlants = wallAnimals = null;
            XRLCore.Core = oldCore;
            Gender.Genders = oldGenders;
            Gender.DefaultNeuter = oldNeuter;
            factoryField.SetValue(null, oldFactory);
            HistoricStringExpander.nullHistory = oldHistory;
            (Stat.Rand, Stat.Rnd, Stat.Rnd2, Stat.Rnd4, Stat.Rnd5, Calc.R) = oldStat;
        }
        System.Console.WriteLine("Village walls: " + (chinese ? "zh" : "en")
            + " 20 generated walls across five original branches, copied wall fields and RNG.");
        if (codaAvailable)
            System.Console.WriteLine("Coda walls and canvas: " + (chinese ? "zh" : "en")
                + " 152 generated structures across eight original branches, optional style, copied fields and RNG.");
    }

    private static void VerifyStoredCodaWallDescriptions(bool chinese)
    {
        const string wood = "Planks of 霜桦 have been cut in a sturdy style and bound together with tar and ";
        const string bone = "Crack-stuck tar binds together the stiff and sturdy bones of ";
        foreach (var (isBone, raw, noun) in new[] {
            (false, wood + "rope.", "霜桦"),
            (false, wood + "strips of 赤藤 bark.", "赤藤"),
            (false, wood + "the skin of 赤蜥.", "赤蜥"),
            (false, wood + "赤蜥 skin.", "赤蜥"),
            (true, bone + "several slaughtered 赤蜥.", "赤蜥"),
            (true, bone + "赤蜥.", "赤蜥"),
        })
        {
            var wall = CookbookObject(isBone ? "BaseSedimentaryRock" : "BrinestalkWall", isBone ? "compacted bones" : "birch hedge");
            var part = wall.AddPart(new Description { ParentObject = wall, _Short = raw }, DoRegistration: false);
            string shown = part.GetShortDescription(AsIfKnown: true, NoConfusion: true);
            Check((chinese ? shown.Contains(noun) && shown.EndsWith(StatusMark, StringComparison.Ordinal)
                && !shown.Any(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z') : shown == raw)
                && part._Short == raw, "A stored village wall lost its original description or reviewed terms: " + shown);
        }
        const string property = "QudL10nVillageWallDescription";
        const string recorded = "A retained native description with saved terms.";
        var saved = CookbookObject("BrinestalkWall", "custom hedge");
        var description = saved.AddPart(new Description { ParentObject = saved, _Short = recorded }, DoRegistration: false);
        saved.SetStringProperty(property + "Key", "PlanksRope");
        saved.SetStringProperty(property + "Raw", recorded);
        string[] words = { "Planks", "霜桦", "sturdy", "tar" };
        for (int i = 0; i < words.Length; i++)
            saved.SetStringProperty(property + "Word" + i, words[i]);
        string captured = description.GetShortDescription(AsIfKnown: true, NoConfusion: true);
        Check(chinese ? captured.Contains("霜桦") && captured.Contains("绳子") : captured == recorded,
            "A wall with the original captured terms did not use its matching description.");
        description._Short = "The player wrote this wall description.";
        Check(description.GetShortDescription(AsIfKnown: true, NoConfusion: true) == description._Short,
            "A later authored wall description reused stale captured terms.");
        var outsider = CookbookObject("FixtureNonCodaWall", "birch hedge");
        var unrelated = outsider.AddPart(new Description { ParentObject = outsider, _Short = wood + "rope." }, DoRegistration: false);
        Check(unrelated.GetShortDescription(AsIfKnown: true, NoConfusion: true) == unrelated._Short,
            "Identical prose on another blueprint acquired the stored village wall description.");
        Console.WriteLine("Coda wall inspection: six stored native patterns, captured words, English and authored fallbacks.");
    }

    private static (int Frame, string Prefix, string Suffix)? farmFrame;
    private static string farmDiagnostic;
    private static string forcedFarmName;
    private static bool farmArticle;

    private static void ObserveFarmFrame(int frame, string prefix, string suffix)
    {
        farmFrames?.Add(frame);
        farmFrame = (frame, prefix, suffix);
    }

    private static bool ForceFarmName(ref string __result)
    {
        __result = forcedFarmName;
        return false;
    }

    private static bool RecordFarmDiagnostic(string Message)
    {
        if (!Message.EndsWith(" name from MakeMutantName()", StringComparison.Ordinal)
            && !Message.EndsWith(" name root from sultan", StringComparison.Ordinal))
            return true;
        farmDiagnostic = Message;
        return false;
    }

    private static void RecordFarmArticle(string Context, string ID)
    {
        if (Context == "Settlements farm name random article prefix" && ID == "the ")
            farmArticle = true;
    }

    private static void VerifyNativeFarmFallbacks(bool chinese, string directory, History history, HistoricEntity sultan,
        string sultanName, IReadOnlyDictionary<string, string> sultanMemo, Action<int> seedRandom, Func<string, string> displayName)
    {
        var fixture = new Harmony("qud.zh.farm.native.fallbacks");
        var maker = AccessTools.DeclaredMethod(typeof(MutantNameMaker), nameof(MutantNameMaker.MakeMutantName));
        var templateLookup = AccessTools.DeclaredMethod(typeof(Strings), nameof(Strings._T), new[] { typeof(string), typeof(string) });
        var metrics = AccessTools.DeclaredMethod(typeof(MetricsManager), nameof(MetricsManager.LogError), new[] { typeof(string) });
        var cache = AccessTools.Field(typeof(JournalMapNote), "_displayText");
        string fallbackName = chinese ? "乌里斯特" : "Urist";
        var originalMemo = The.Game.StringGameState;
        try
        {
            fixture.Patch(templateLookup, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(RecordFarmArticle)));
            fixture.Patch(metrics, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(RecordFarmDiagnostic)));
            using var receipt = new StreamWriter(Path.Combine(directory, "harmony-farm-fallbacks-" + (chinese ? "zh" : "en") + ".jsonl"));
            void Replay(string route, string error, string requiredPrefix)
            {
                for (int seed = 0; seed < 384; seed++)
                {
                    The.Game.StringGameState = new Dictionary<string, string>(sultanMemo);
                    seedRandom(seed);
                    farmFrame = null;
                    farmDiagnostic = null;
                    farmArticle = false;
                    campfireSpicePicks.Clear();
                    string raw = SettlementNames.GeneratePigFarmName(history);
                    if (farmFrame is not { Frame: 1 } frame || farmDiagnostic != error
                        || (requiredPrefix != null && frame.Prefix != requiredPrefix) || (error == null && !farmArticle))
                        continue;
                    var note = new JournalMapNote { Category = "Settlements", Text = raw };
                    cache.SetValue(note, raw);
                    string display = note.GetDisplayText();
                    string article = farmArticle ? Strings._T("Settlements farm name random article prefix", "the ").ToString() : null;
                    Check(display == displayName(raw) && note.Text == raw && (chinese
                        ? HasChinese(display) && !display.Any(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z')
                            && (!farmArticle || (article == "该" && !raw.StartsWith("该", StringComparison.Ordinal)))
                            && (requiredPrefix == null || display.StartsWith(fallbackName, StringComparison.Ordinal))
                        : display == raw && (!farmArticle || (article == "the " && raw.StartsWith("the ", StringComparison.OrdinalIgnoreCase)))
                            && (requiredPrefix == null || raw.Contains(fallbackName))),
                        "The original farm fallback or article did not reach the map: " + route + " / " + raw + " / " + display);
                    receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                    {
                        route, seed, raw, display, article, diagnostic = farmDiagnostic, prefix = frame.Prefix, suffix = frame.Suffix,
                        next = new { main = Stat.Rnd.Next(), choice = Stat.Rand.Next(), domains = Stat.Rnd4.Next() },
                        picks = campfireSpicePicks.Select(pick => new { path = pick.Path, raw = pick.Raw }),
                    }));
                    return;
                }
                throw new InvalidOperationException("Could not reach the original farm name branch: " + route);
            }

            fixture.Patch(maker, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(ForceFarmName)));
            forcedFarmName = null;
            Replay("mutant-null", "got null name from MakeMutantName()", fallbackName);
            forcedFarmName = "";
            Replay("mutant-empty", "got empty name from MakeMutantName()", fallbackName);
            fixture.Unpatch(maker, HarmonyPatchType.Prefix, fixture.Id);

            void SetSultanRoot(string name) => sultan.ApplyEvent(new SetEntityProperties(
                new Dictionary<string, string> { ["nameRoot"] = name }, null));
            SetSultanRoot("");
            try
            {
                Replay("sultan-empty", "got empty name root from sultan", fallbackName);
            }
            finally
            {
                SetSultanRoot(sultanName);
            }
            Replay("article", null, null);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            The.Game.StringGameState = originalMemo;
            farmFrame = null;
            farmDiagnostic = null;
            forcedFarmName = null;
            farmArticle = false;
        }
        System.Console.WriteLine("Farm fallbacks: stock mutant and sultan names, original article, and rendered map in both languages.");
    }

    private static void ReplayNativeRuinsVocabulary(bool chinese, string directory, Func<string, string> display)
    {
        string[] firstPools = HistoricSpice.root["@siteModifiers1"].Values<string>().ToArray();
        string[] secondPools = HistoricSpice.root["@siteModifiers2"].Values<string>().ToArray();
        Check(firstPools.Length == 6 && secondPools.Length == 6, "The stock ruins modifier domains changed.");
        var chooser = AccessTools.DeclaredMethod(typeof(HistoricStringExpander), "InternalExpandQuery");
        var fixture = new Harmony("qud.zh.ruins.vocabulary.probe");
        var game = The.Game;
        var priorMemo = game.StringGameState;
        var priorHistory = game.sultanHistory;
        var cache = AccessTools.Field(typeof(JournalMapNote), "_displayText");
        try
        {
            fixture.Patch(chooser, transpiler: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(TraceCampfireSpiceChoices)));
            Stat.Rnd = new Random(91);
            Stat.Rand = new Random(92);
            Stat.Rnd4 = new Random(93);
            string namedRoot = NameMaker.MakeName(Culture: "Qudish", Type: "Site");
            var baseMemo = new Dictionary<string, string>(game.StringGameState);
            using var output = new StreamWriter(Path.Combine(directory, "harmony-ruins-vocabulary-" + (chinese ? "zh" : "en") + ".jsonl"));
            for (int pair = 0; pair < firstPools.Length; pair++)
            {
                string first = firstPools[pair];
                string second = secondPools[pair];
                for (int seed = 0; seed < 512; seed++)
                {
                    Stat.Rnd = new Random(seed);
                    Stat.Rand = new Random(seed + 700);
                    Stat.Rnd4 = new Random(seed + 1400);
                    var history = new History(0, new Random(seed + 2100));
                    game.sultanHistory = history;
                    game.StringGameState = new Dictionary<string, string>(baseMemo);
                    var region = history.CreateEntity("world-name-regionalization", 0);
                    region.ApplyEvent(new SetEntityProperties(new Dictionary<string, string>
                    {
                        ["name"] = "regionalizationParameters", ["@siteTopology1"] = first, ["@siteTopology2"] = second,
                        ["siteTopologyTheChance"] = seed % 2 == 0 ? "100" : "0",
                        ["siteName1"] = namedRoot, ["siteName2"] = namedRoot, ["siteName3"] = namedRoot,
                    }, null));
                    campfireSpicePicks.Clear();
                    string raw = QudHistoryFactory.NameRuinsSite(history, out bool proper, out string root);
                    var next = new { main = Stat.Rnd.Next(), choice = Stat.Rand.Next(), domains = Stat.Rnd4.Next(), words = history.r.Next() };
                    string rootDisplay = display(root);
                    string expected = display(raw);
                    var note = new JournalMapNote { Category = "Settlements", Text = raw };
                    cache.SetValue(note, raw);
                    Check(note.Text == raw && note.GetDisplayText() == expected,
                        "The journal map note bypassed the original ruins display: " + raw);
                    output.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                    {
                        pair, seed, first, second, proper, raw, root, rootDisplay, display = expected, next,
                        picks = campfireSpicePicks.Select(pick => new { path = pick.Path, raw = pick.Raw }),
                    }));
                }
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            game.StringGameState = priorMemo;
            game.sultanHistory = priorHistory;
            campfireSpicePicks.Clear();
        }
        Console.WriteLine("Ruins vocabulary: 3,072 original name generations across six stock pool combinations, map note and random traces.");
    }

    private static void ReplayNativeRegionVocabulary(bool chinese, string directory, Func<string, string> display)
    {
        var chooser = AccessTools.DeclaredMethod(typeof(HistoricStringExpander), "InternalExpandQuery");
        var fixture = new Harmony("qud.zh.region.vocabulary.probe");
        var game = The.Game;
        var priorMemo = game.StringGameState;
        var priorHistory = game.sultanHistory;
        var cache = AccessTools.Field(typeof(JournalMapNote), "_displayText");
        try
        {
            fixture.Patch(chooser, transpiler: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(TraceCampfireSpiceChoices)));
            using var output = new StreamWriter(Path.Combine(directory, "harmony-region-vocabulary-" + (chinese ? "zh" : "en") + ".jsonl"));
            var seeds = new Random(41164);
            foreach (string principle in new[] { "function", "wealth", "profession", "religion" })
            {
                for (int seed = 0; seed < 768; seed++)
                {
                    Stat.Rnd = new Random(seeds.Next());
                    Stat.Rand = new Random(seeds.Next());
                    Stat.Rnd4 = new Random(seeds.Next());
                    var history = new History(0);
                    game.sultanHistory = history;
                    game.StringGameState = new Dictionary<string, string>(priorMemo);
                    var parameters = history.CreateEntity("world-region-vocabulary", 0);
                    parameters.ApplyEvent(new SetEntityProperties(new Dictionary<string, string>
                    {
                        ["name"] = "regionalizationParameters", ["@organizingPrinciple"] = principle, ["@government"] = "city-states",
                    }, null));
                    // The sixth period uses the complete region generator without starting its subordinate locations.
                    var region = new InitializeRegion(6);
                    region.SetEntityHistory(history.CreateEntity("world-region-name", 0), history);
                    campfireSpicePicks.Clear();
                    region.Generate();
                    var next = new { main = Stat.Rnd.Next(), choice = Stat.Rand.Next(), words = Stat.Rnd4.Next() };
                    string root = region.entityProperties["nameRoot"];
                    string raw = region.Name;
                    string alternate = region.entityProperties["newName"];
                    string Render(string stored)
                    {
                        string shown = display(stored);
                        var note = new JournalMapNote { Category = "Settlements", Text = stored };
                        cache.SetValue(note, stored);
                        Check(note.Text == stored && note.GetDisplayText() == shown, "The region name did not reach the map: " + stored);
                        return shown;
                    }
                    output.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                    {
                        principle, seed, raw, alternate, root, rootDisplay = display(root),
                        type = region.OrganizingPrincipleType, government = region.GovernmentType,
                        display = Render(raw), alternateDisplay = Render(alternate), next,
                        picks = campfireSpicePicks.Select(pick => new { path = pick.Path, raw = pick.Raw }),
                    }));
                }
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            game.StringGameState = priorMemo;
            game.sultanHistory = priorHistory;
            campfireSpicePicks.Clear();
        }
        Console.WriteLine("Region vocabulary: 3,072 original region generations, four principles, both map names and random traces.");
    }

    private static (string Path, string Raw)[] marriageTitlePicks;

    private static void TraceMarriageTitle(HistoricEvent __instance, string __0)
    {
        if (__instance is Marry && __0 == "cognomen")
            marriageTitlePicks = campfireSpicePicks.ToArray();
    }

    private static void ReplayNativeMarriageTitles(bool chinese, string directory)
    {
        var chooser = AccessTools.DeclaredMethod(typeof(HistoricStringExpander), "InternalExpandQuery");
        var addTitle = AccessTools.DeclaredMethod(typeof(HistoricEvent), nameof(HistoricEvent.AddEntityListItem),
            new[] { typeof(string), typeof(string), typeof(bool) });
        var fixture = new Harmony("qud.zh.marriage.title.probe");
        var game = The.Game;
        var priorHistory = game.sultanHistory;
        var priorMemo = game.StringGameState;
        try
        {
            fixture.Patch(chooser, transpiler: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(TraceCampfireSpiceChoices)));
            fixture.Patch(addTitle, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(TraceMarriageTitle)));
            using var output = new StreamWriter(Path.Combine(directory, "harmony-marriage-titles-" + (chinese ? "zh" : "en") + ".jsonl"));
            var seeds = new Random(41217);
            foreach (string gender in new[] { "male", "female", "default" })
            {
                for (int sample = 0; sample < 128; sample++)
                {
                    int seed;
                    do { seed = seeds.Next(); } while (new Random(seed).Next(1, 101) <= 50);
                    Stat.Rnd = new Random(seed);
                    Stat.Rand = new Random(seeds.Next());
                    Stat.Rnd4 = new Random(seeds.Next());
                    game.StringGameState = new Dictionary<string, string>();
                    var history = new History(0);
                    game.sultanHistory = history;
                    var entity = history.CreateEntity("marriage-vocabulary", 0);
                    entity.ApplyEvent(new SetEntityProperties(new Dictionary<string, string>
                    {
                        ["name"] = chinese ? "霜叶" : "Frostleaf", ["type"] = "sultan", ["@gender"] = gender,
                        ["@era"] = "EarlySultanate", ["period"] = "1", ["subjectPronoun"] = "they",
                        ["objectPronoun"] = "them", ["possessivePronoun"] = "their",
                    }, new Dictionary<string, string> { ["@elements"] = "glass" }));
                    var marriage = new Marry();
                    campfireSpicePicks.Clear();
                    marriageTitlePicks = null;
                    entity.ApplyEvent(marriage);
                    var snapshot = entity.GetCurrentSnapshot();
                    string title = snapshot.GetList("cognomen").Single();
                    string display = QudHistoryHelpers.ListAllCognomen(snapshot);
                    Check(marriageTitlePicks != null && display.Contains(title) && snapshot.GetProperty("@gender") == gender
                        && marriage.GetEventProperty("tombInscriptionCategory") == "Trysts",
                        "The original marriage did not add a title to its Sultan's history.");
                    output.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                    {
                        gender, sample, seed, title, display,
                        picks = marriageTitlePicks.Select(pick => new { path = pick.Path, raw = pick.Raw }),
                    }));
                }
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            game.sultanHistory = priorHistory;
            game.StringGameState = priorMemo;
            marriageTitlePicks = null;
            campfireSpicePicks.Clear();
        }
        Console.WriteLine("Marriage titles: 384 original marriages, male, female and fallback, and the original cognomen display.");
    }

    private static void VerifyFarmNames(bool chinese, string catalog, string gameData, string directory)
    {
        const string scope = "HallelujahJeff.QudZh.Places";
        const string prefix = scope + ":";
        const string stateKey = "QudL10n.RightPanel.PresentedPlace.";
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        var farm = AccessTools.TypeByName(ns + "FarmNamePatch");
        if (farm == null)
            return;
        var render = AccessTools.Method(farm, "Render");
        var rawFarm = AccessTools.Method(typeof(SettlementNames), "GenerateFarmNameInner");
        Check(PatchProcessor.GetCurrentInstructions(rawFarm).Count(code => code.Calls(render)) == 3,
            "The three original farm frames did not bind to their display helper.");

        var oldCore = XRLCore.Core;
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.StringGameState = new Dictionary<string, string>();
        XRLCore.Core = core;
        var history = new History(0);
        core.Game.sultanHistory = history;
        var oldWorld = Stat.Rnd;
        var oldNames = Stat.Rand;
        var oldHistory = Stat.Rnd4;
        var rootField = AccessTools.Field(typeof(DataManager), "XMLFilesByRoot");
        var roots = (Dictionary<string, List<DataFile>>)rootField.GetValue(null);
        bool hadNaming = roots.TryGetValue("naming", out var previousNaming);
        var styles = new[] { "_NameStyleTable", "_NameStyleList", "_DefaultTemplateVars" }
            .Select(name => AccessTools.Field(typeof(NameStyles), name)).ToArray();
        var styleValues = styles.Select(field => field.GetValue(null)).ToArray();
        var nameMap = (StringMap<string>)AccessTools.Method(typeof(StringsLoader), "ContextStrings")
            .Invoke(null, new object[] { scope });
        string[] keys = { prefix + "Farm:Name", prefix + "Farm:Possessive" };
        var stored = keys.ToDictionary(key => key, key => nameMap.TryGetValue(key, out string text) ? text : null);
        var observe = new Harmony("hallelujahjeff.qud.zh.farm.probe");
        var chooser = AccessTools.DeclaredMethod(typeof(HistoricStringExpander), "InternalExpandQuery");
        try
        {
            roots["naming"] = new List<DataFile> { new DataFile { Path = Path.Combine(gameData, "Naming.xml") } };
            AccessTools.Method(typeof(NameStyles), "Init").Invoke(null, null);
            Check(NameStyles.NameStyleList.Count > 20, "The original naming loader did not register the stock styles.");
            var place = AccessTools.TypeByName(ns + "PlaceText");
            var present = AccessTools.Method(place, "Present");
            string Display(string name) => (string)present.Invoke(null, new object[] { name });
            void Seed(int seed)
            {
                Stat.Rnd = new Random(seed);
                Stat.Rand = new Random(seed + 200);
                Stat.Rnd4 = new Random(unchecked(seed * 16777619 + 400));
            }
            Seed(0);
            string sultanName = NameMaker.MakeName(Culture: "Eater");
            string sultanDisplay = Display(sultanName);
            Check(chinese ? sultanDisplay != sultanName && HasChinese(sultanDisplay) : sultanDisplay == sultanName,
                "Original NameMaker Sultan selection bypassed the displayed root.");
            var sultan = history.CreateEntity("farm-sultan", 0);
            sultan.ApplyEvent(new SetEntityProperties(new Dictionary<string, string>
            {
                ["type"] = "sultan", ["name"] = sultanName, ["nameRoot"] = sultanName, ["suffix"] = "0",
                ["subjectPronoun"] = "he", ["possessivePronoun"] = "his", ["@profession"] = "glassblower",
                ["@era"] = "EarlySultanate", ["period"] = "1",
            }, new Dictionary<string, string> { ["cognomen"] = sultanName }));
            var sultanMemo = new Dictionary<string, string>(The.Game.StringGameState);

            farmFrames = new HashSet<int>();
            observe.Patch(render, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), nameof(ObserveFarmFrame))));
            observe.Patch(chooser, transpiler: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(TraceCampfireSpiceChoices)));
            using var vocabulary = new StreamWriter(Path.Combine(directory, "harmony-farm-vocabulary-" + (chinese ? "zh" : "en") + ".jsonl"));
            var samples = new List<string> { "Type,Seed,Stored,Display" };
            string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
            foreach (var (type, generate) in new (string, Func<History, string>)[]
            {
                ("pig", SettlementNames.GeneratePigFarmName), ("starapple", SettlementNames.GenerateStarappleFarmName),
            })
            {
                for (int seed = 0; seed < 384; seed++)
                {
                    The.Game.StringGameState = new Dictionary<string, string>(sultanMemo);
                    Seed(seed);
                    foreach (string key in keys)
                        nameMap.Remove(key);
                    campfireSpicePicks.Clear();
                    string original = generate(history);
                    var stock = (Stat.Rnd.Next(), Stat.Rand.Next(), Stat.Rnd4.Next());
                    var originalPicks = campfireSpicePicks.ToArray();
                    foreach (var pair in stored)
                        if (pair.Value != null)
                            nameMap[pair.Key] = pair.Value;
                    Seed(seed);
                    The.Game.StringGameState = new Dictionary<string, string>(sultanMemo);
                    campfireSpicePicks.Clear();
                    string raw = generate(history);
                    var patched = (Stat.Rnd.Next(), Stat.Rand.Next(), Stat.Rnd4.Next());
                    string display = Display(raw);
                    Check(raw == original && stock == patched && originalPicks.SequenceEqual(campfireSpicePicks),
                        "The farm identity or its random sequence changed: " + raw + " / " + original);
                    Check(chinese ? HasChinese(display) && !display.Any(c => c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z')
                        : display == raw, "A stock farm name had unfinished localization: " + type + "/" + seed + " " + raw + " / " + display);
                    var map = new JournalMapNote { Category = "Settlements", Text = raw };
                    AccessTools.Field(typeof(JournalMapNote), "_displayText").SetValue(map, raw);
                    Check(map.GetDisplayText() == display && map.Text == raw, "The map label changed the original farm identity.");
                    samples.Add(type + "," + seed + "," + Csv(raw) + "," + Csv(display));
                    vocabulary.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                    {
                        type, seed, raw, display, next = new { main = patched.Item1, choice = patched.Item2, domains = patched.Item3 },
                        picks = campfireSpicePicks.Select(pick => new { path = pick.Path, raw = pick.Raw }),
                    }));
                }
            }
            Check(farmFrames.SetEquals(new[] { 0, 1, 2 }), "The farm probe missed an original composition frame.");
            var standalone = Blank<ModInfo>();
            standalone.ID = "hallelujahjeff_qud_zh_harmony_preview";
            WithProbeStringLayer(chinese, () => new[] { Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml") },
                () => VerifyNativeFarmFallbacks(chinese, directory, history, sultan, sultanName, sultanMemo, Seed, Display),
                standalone, standaloneOnly: true);

            Seed(303);
            var forms = new Func<string>[]
            {
                MutantNameMaker.MakeMutantName,
                () => SettlementNames.GenerateGoatfolkVillageName(history),
                () => SettlementNames.GenerateGoatfolkQlippothVillageName(history),
                () => NameMaker.MakeName(Culture: "Qudish", Type: "Site"),
                () => NameMaker.MakeName(Culture: "Chiliad Qudish", Type: "Site"),
            };
            foreach (var make in forms)
            {
                for (int i = 0; i < 12; i++)
                {
                    string source = make();
                    Check(chinese ? HasChinese(Display(source)) && Display(source) != source : Display(source) == source,
                        "The original generated name did not reach the shared name display: " + source);
                }
            }
            var regionalizer = new Regionalize();
            regionalizer.SetEntityHistory(history.CreateEntity("farm-region-keys", 0), history);
            regionalizer.Generate();
            foreach (int number in new[] { 1, 2, 3 })
            {
                string site = regionalizer.entityProperties["siteName" + number];
                Check(chinese ? Display(site) != site && HasChinese(Display(site)) : Display(site) == site,
                    "The regionalization generator did not retain a display name for site " + number);
            }
            var parameters = history.CreateEntity("farm-region-parameters", 0);
            parameters.ApplyEvent(new SetEntityProperties(new Dictionary<string, string>
            {
                ["@organizingPrinciple"] = "function", ["@government"] = "city-states",
            }, null));
            for (int seed = 0; seed < 24; seed++)
            {
                Seed(seed);
                var region = new InitializeRegion(1)
                {
                    SnapRegionParams = parameters.GetCurrentSnapshot(), OrganizingPrincipleType = "gardens", GovernmentType = "邦",
                };
                region.SetEntityHistory(history.CreateEntity("farm-region-" + seed, 0), history);
                region.NameRegion();
                string root = region.entityProperties["nameRoot"];
                Check(region.entityProperties["name"] == region.Name
                    && (chinese ? Display(region.Name).Contains(Display(root)) && Display(root) != root : Display(region.Name) == region.Name),
                    "A compound region failed to keep its source identity and translated root: " + region.Name);
                string alternate = region.entityProperties["newName"];
                Check(chinese ? Display(alternate).Contains(Display(root)) : Display(alternate) == alternate,
                    "An alternate region name lost its translated root: " + alternate);
            }
            VerifyNarratedNames(catalog, chinese, sultan, sultanName, sultanDisplay, forms[3](), Display);
            VerifyCodaEndings(chinese);
            observe.Unpatch(chooser, HarmonyPatchType.Transpiler, observe.Id);
            ReplayNativeRuinsVocabulary(chinese, directory, Display);
            WithProbeStringLayer(chinese, () => new[] { Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml") },
                () =>
                {
                    ReplayNativeRegionVocabulary(chinese, directory, Display);
                    ReplayNativeMarriageTitles(chinese, directory);
                }, standalone);
            File.WriteAllLines(Path.Combine(directory, "harmony-farm-names-" + (chinese ? "zh" : "en") + ".csv"), samples);
            System.Console.WriteLine("Farm vocabulary: 768 stock generated farms, all three frames, map note, and random traces.");
        }
        finally
        {
            observe.UnpatchAll(observe.Id);
            farmFrames = null;
            campfireSpicePicks.Clear();
            foreach (var pair in stored)
                if (pair.Value != null)
                    nameMap[pair.Key] = pair.Value;
            if (hadNaming)
                roots["naming"] = previousNaming;
            else
                roots.Remove("naming");
            for (int i = 0; i < styles.Length; i++)
                styles[i].SetValue(null, styleValues[i]);
            Stat.Rnd = oldWorld;
            Stat.Rand = oldNames;
            Stat.Rnd4 = oldHistory;
            XRLCore.Core = oldCore;
        }
    }

    private static void VerifyNarratedNames(string catalog, bool chinese, HistoricEntity sultan, string raw, string displayed,
        string spouse, Func<string, string> display)
    {
        const string abdicate = "HistoricEvent Abdicate gospel";
        var rows = XElement.Load(catalog).Elements("string");
        string counsel = rows.Where(row => (string)row.Attribute("Context") == abdicate)
            .Select(row => (string)row.Attribute("ID")).Single(key => key.Contains("counselors"));
        sultan.ApplyEvent(new SetEntityProperties(new Dictionary<string, string>
        {
            ["name"] = raw + " II", ["suffix"] = "2",
        }, null));
        var snapshot = sultan.GetCurrentSnapshot();
        string story = Strings._T(abdicate, counsel).AddSpiceEntity(snapshot).SetArgument("year", 100)
            .SetArgument("afterTumultousYears", "乱世之后").SetArgument("countered", "安抚了谋臣").ToString();
        Check(story.Contains(chinese ? displayed + "2世" : raw + " II"), "The narrated Sultan succession name was lost: " + story);

        int marriage = 0;
        foreach (var row in rows.Where(row => ((string)row.Attribute("Context")).StartsWith("HistoricEntity Marry cognomen")
            || ((string)row.Attribute("Context")).StartsWith("HistoricEvent Marry tombInscription")
            || (string)row.Attribute("Context") == "HistoricEntity Marry gospel profession friend"))
        {
            string key = (string)row.Attribute("ID");
            if (!key.Contains("spouseName"))
                continue;
            string text = Strings._T((string)row.Attribute("Context"), key).AddSpiceEntity(snapshot)
                .AddSpiceVariable("$profession", "glassblower").SetArgument("spouseName", spouse)
                .SetArgument("spouse", "伴侣", Silent: true).SetArgument("weddingConditions", "在镜厅", Silent: true)
                .SetArgument("group", "玻璃工匠", Silent: true).SetArgument("hall", "镜厅", Silent: true).ToString();
            Check(text.Contains(chinese ? display(spouse) : spouse), "A generated spouse name did not reach a marriage entry: " + text);
            marriage++;
        }
        Check(marriage >= 6 && snapshot.GetProperty("name") == raw + " II", "Marriage or Sultan source names changed.");
    }
}
