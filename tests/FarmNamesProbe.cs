using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using HarmonyLib;
using HistoryKit;
using Qud.API;
using XRL;
using XRL.Annals;
using XRL.Collections;
using XRL.Core;
using XRL.Language;
using XRL.Names;
using XRL.Rules;
using Strings = XRL.Language.Strings;

internal static partial class QuestPreviewProbe
{
    private static HashSet<int> farmFrames;

    private static void ObserveFarmFrame(int frame) => farmFrames?.Add(frame);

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
                Stat.Rnd4 = new Random(seed + 400);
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
            var samples = new List<string> { "Type,Seed,Stored,Display" };
            string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
            foreach (var (type, generate) in new (string, Func<History, string>)[]
            {
                ("pig", SettlementNames.GeneratePigFarmName), ("starapple", SettlementNames.GenerateStarappleFarmName),
            })
            {
                for (int seed = 0; seed < 120; seed++)
                {
                    The.Game.StringGameState = new Dictionary<string, string>(sultanMemo);
                    Seed(seed);
                    foreach (string key in keys)
                        nameMap.Remove(key);
                    string original = generate(history);
                    var stock = (Stat.Rnd.Next(), Stat.Rand.Next(), Stat.Rnd4.Next());
                    foreach (var pair in stored)
                        if (pair.Value != null)
                            nameMap[pair.Key] = pair.Value;
                    Seed(seed);
                    The.Game.StringGameState = new Dictionary<string, string>(sultanMemo);
                    string raw = generate(history);
                    var patched = (Stat.Rnd.Next(), Stat.Rand.Next(), Stat.Rnd4.Next());
                    string display = Display(raw);
                    Check(raw == original && stock == patched, "The farm identity or its random sequence changed: " + raw + " / " + original);
                    Check(chinese ? HasChinese(display) && !display.Any(c => c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z')
                        : display == raw, "A stock farm name had unfinished localization: " + type + "/" + seed + " " + raw + " / " + display);
                    var map = new JournalMapNote { Category = "Settlements", Text = raw };
                    AccessTools.Field(typeof(JournalMapNote), "_displayText").SetValue(map, raw);
                    Check(map.GetDisplayText() == display && map.Text == raw, "The map label changed the original farm identity.");
                    samples.Add(type + "," + seed + "," + Csv(raw) + "," + Csv(display));
                }
            }
            Check(farmFrames.SetEquals(new[] { 0, 1, 2 }), "The farm probe missed an original composition frame.");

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
            File.WriteAllLines(Path.Combine(directory, "harmony-farm-names-" + (chinese ? "zh" : "en") + ".csv"), samples);
            System.Console.WriteLine("Farm names: 240 stock generated farms, all three frames, raw keys, map display, random streams and related names.");
        }
        finally
        {
            observe.Unpatch(render, HarmonyPatchType.Prefix, observe.Id);
            farmFrames = null;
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
