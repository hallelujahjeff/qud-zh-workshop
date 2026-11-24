using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using HarmonyLib;
using HistoryKit;
using Newtonsoft.Json.Linq;
using XRL;
using XRL.Annals;
using XRL.Collections;
using XRL.Core;
using XRL.Language;
using XRL.Rules;
using XRL.World;
using XRL.World.Text;
using Strings = XRL.Language.Strings;

internal static partial class QuestPreviewProbe
{
    private static void VerifyChronicleSpice(bool chinese, string catalog, string directory)
    {
        const string mealQuery = "spice.cooking.ate.!random";
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        var patch = AccessTools.TypeByName(ns + "ChronicleSpicePatch");
        if (patch == null)
            return;
        var annal = AccessTools.Method(patch, "Annal");
        var meal = AccessTools.Method(patch, "Meal");
        var rules = (Array)AccessTools.Field(AccessTools.TypeByName(ns + "SpiceDisplayRules"), "Entries").GetValue(null);
        var bindings = rules.Cast<object>().Select(row =>
        {
            T Value<T>(string key) => (T)AccessTools.Field(row.GetType(), key).GetValue(row);
            return (Method: Value<int>("Method"), Destination: Value<int>("Destination"), Offset: Value<int>("Offset"),
                Site: Value<string>("Site"), Loc: Value<string>("Location"), Query: Value<string>("Query"), Meal: Value<bool>("Meal"));
        }).ToArray();
        Check(bindings.Count(item => item.Meal) == 9 && bindings.Count(item => !item.Meal) == 8,
            "Wrong number of bindings for annal and meal paths.");
        var stockOffsets = AccessTools.Method(AccessTools.TypeByName(ns + "FixedNoticePatch"), "StockOffsets");
        foreach (var group in bindings.GroupBy(row => row.Method))
        {
            var original = typeof(HistoricEvent).Module.ResolveMethod(group.Key);
            var before = PatchProcessor.GetOriginalInstructions(original);
            var offsets = (int[])stockOffsets.Invoke(null, new object[] { before });
            foreach (var rule in group)
            {
                int index = Array.IndexOf(offsets, rule.Offset);
                Check(index >= 0 && before[index].operand is MethodInfo bound && bound.MetadataToken == rule.Destination,
                    "Original spice expansion no longer matches its audit site: " + rule.Site);
            }
            var after = PatchProcessor.GetCurrentInstructions(original);
            Check(after.Count(code => code.Calls(group.First().Meal ? meal : annal)) == group.Count()
                && group.Where(rule => !rule.Meal).All(rule => after.Any(code => code.LoadsConstant(rule.Loc))),
                "Spice expansions did not remain bound at the original call sites: " + original);
        }
        var regionalize = AccessTools.Method(typeof(Regionalize), nameof(Regionalize.Generate));
        var regionalCode = PatchProcessor.GetCurrentInstructions(regionalize);
        var expand = AccessTools.Method(typeof(HistoricEvent), nameof(HistoricEvent.Expand), new[] { typeof(string[]) });
        foreach (string query in new[] { "spice.@siteModifiers1.!random", "spice.@siteModifiers2.!random" })
        {
            Check(regionalCode.Where((instruction, index) => index > 1 && instruction.Calls(expand)
                    && regionalCode[index - 2].LoadsConstant(query)).Count() == 1,
                "A regionalization identity no longer uses its original pool: " + query);
        }

        var oldCore = XRLCore.Core;
        var oldWorld = Stat.Rnd;
        var oldChoice = Stat.Rand;
        var oldHistory = Stat.Rnd4;
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.StringGameState = new Dictionary<string, string>();
        XRLCore.Core = core;
        var history = new History(0);
        core.Game.sultanHistory = history;
        var samples = new List<string> { "LOC,Seed,Original,Displayed" };
        string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";

        (string Text, int World, int Choice, int History) Run(int seed, Func<string> action)
        {
            Stat.Rnd = new Random(seed + 500);
            Stat.Rand = new Random(seed + 1000);
            Stat.Rnd4 = new Random(seed);
            string text = action();
            return (text, Stat.Rnd.Next(), Stat.Rand.Next(), Stat.Rnd4.Next());
        }

        HistoricEntity NewEntity(string id, string element, string profession, bool isSultan = true)
        {
            var entity = history.CreateEntity(id, 0);
            entity.ApplyEvent(new SetEntityProperties(new Dictionary<string, string>
            {
                ["type"] = "sultan", ["name"] = "霜叶", ["isSultan"] = isSultan ? "true" : "false", ["@profession"] = profession,
                ["subjectPronoun"] = "he", ["objectPronoun"] = "him", ["possessivePronoun"] = "his",
                ["@era"] = "EarlySultanate", ["period"] = "1",
            }, new Dictionary<string, string> { ["@elements"] = element }));
            return entity;
        }

        try
        {
            var entries = new[]
            {
                NewEntity("glass-spice", "[glass,jewels]", "glassblower"),
                NewEntity("jewels-spice", "jewels", "scribe"),
                NewEntity("travel-spice", "travel", "nomad"),
            }.Select(entity =>
            {
                var entry = new HistoricEvent { year = 0, duration = 0 };
                entry.SetEntityHistory(entity, history);
                return entry;
            }).ToArray();

            for (int seed = 0; seed < 48; seed++)
            {
                var originalMeal = Run(seed, () => HistoricStringExpander.Expand(mealQuery));
                var translatedMeal = Run(seed, () => (string)meal.Invoke(null, new object[] { new[] { mealQuery } }));
                Check(translatedMeal.Text == (chinese ? "你把这顿饭吃完了。" : "You eat the meal.")
                    && translatedMeal.History == originalMeal.History && translatedMeal.Choice == originalMeal.Choice,
                    "The meal popup changed its original draw or fallback.");

                int fixture = seed % entries.Length;
                var entry = entries[fixture];
                foreach (var rule in bindings.Where(rule => !rule.Meal))
                {
                    string[] parts = rule.Query.Contains("$element")
                        ? new[] { "spice.elements", new[] { "glass", "jewels", "travel" }[fixture], "weddingConditions.!random" }
                        : new[] { rule.Query };
                    var original = Run(seed, () => entry.Expand(parts));
                    var translated = Run(seed, () => (string)annal.Invoke(null, new object[] { entry, parts, rule.Loc }));
                    Check((translated.World, translated.Choice, translated.History) == (original.World, original.Choice, original.History),
                        "An annal expansion changed a shared random sequence: " + rule.Loc + "/" + seed);
                    Check(chinese ? translated.Text.Any(c => c >= '\u3400' && c <= '\u9fff')
                            && !translated.Text.Contains("=spice:") && !translated.Text.Contains("<undefined")
                            && !translated.Text.Split(' ').Any(word => word is "his" or "him" or "he")
                        : translated.Text == original.Text,
                        "An annal expansion has a wrong language or unresolved substitution: " + rule.Loc + "/" + seed
                        + " " + translated.Text);
                    samples.Add(rule.Loc + "," + seed + "," + Csv(original.Text) + "," + Csv(translated.Text));
                }
            }
            var fallback = Run(15, () => (string)annal.Invoke(null, new object[] { entries[0], new[] { mealQuery }, "LOC-017076" }));
            Check(fallback.Text == "You eat the meal.", "An unrelated spice query was replaced.");

            foreach (bool reigning in new[] { false, true })
            {
                var snapshot = NewEntity("abdicate-spice-" + reigning, "glass", "glassblower", reigning);
                var abdication = new Abdicate { year = 0, duration = 0 };
                abdication.SetEntityHistory(snapshot, history);
                Run(17, () => { abdication.Generate(); return ""; });
                string gospel = abdication.GetEventProperty("gospel");
                string inscription = abdication.GetEventProperty("tombInscription");
                Check((chinese ? HasChinese(gospel) && HasChinese(inscription)
                        : reigning ? gospel.Contains("counselors") && inscription.Contains("advisors")
                            : gospel.Contains("was chosen as the successor") && inscription.Contains("Kesil Face"))
                    && !gospel.Contains("=countered=") && !inscription.Contains("=countered=")
                    && abdication.GetEventProperty("tombInscriptionCategory") == (reigning ? "MeetsWithCounselors" : "CrownedSultan"),
                    "Actual abdication did not bind the reviewed phrase or changed its event branch.");
            }
            VerifyAnnalWordDisplays(chinese, catalog, entries[0]);
            File.WriteAllLines(Path.Combine(directory, "harmony-chronicle-spice-" + (chinese ? "zh" : "en") + ".csv"), samples);
            System.Console.WriteLine("Annal and meal spice: 17 original call sites, 384 annal samples, 48 meals and both abdication branches.");
        }
        finally
        {
            Stat.Rnd = oldWorld;
            Stat.Rand = oldChoice;
            Stat.Rnd4 = oldHistory;
            XRLCore.Core = oldCore;
        }
    }

    private static bool HasChinese(string text) => text?.Any(c => c >= '\u3400' && c <= '\u9fff') == true;

    private static void VerifyAnnalWordDisplays(bool chinese, string catalog, HistoricEvent entry)
    {
        var rows = XElement.Load(catalog).Elements("string").ToArray();
        IEnumerable<string> Keys(string context) => rows.Where(row => (string)row.Attribute("Context") == context)
            .Select(row => (string)row.Attribute("ID"));
        ReplaceBuilder Template(string scope, string id) => Strings._T(scope, id).AddSpiceEntity(entry.GetSnapshot());
        const string forge = "HistoricEvent ForgeItem gospel";
        foreach (string key in Keys(forge))
        {
            string gospel = Template(forge, key).SetArgument("prefix", "A site").AddSpiceVariable("$profession", "glassblower")
                .SetArgument("item", "sword").SetArgument("itemDescriptionAdjective", "glazed").SetArgument("itemDescriptionNoun", "prism")
                .ToString();
            Check(chinese ? gospel.Contains("剑") && gospel.Contains("上釉的棱镜")
                : gospel.Contains("sword") && gospel.Contains("glazed") && gospel.Contains("prism"),
                "The forge chronicle did not render its original item fields: " + gospel);
        }

        const string tavern = "HistoricEvent LoseItemAtTavern gospel";
        string buy = Keys(tavern).Single(key => key.Contains("=itemType="));
        string lost = Template(tavern, buy).SetArgument("region", "盐丘").SetArgument("location", "乔帕")
            .SetArgument("itemDescription", "glazed").SetArgument("itemType", "helm").SetArgument("itemName", "兰石")
            .ToString();
        Check(lost.Contains(chinese ? "上釉的头盔" : "glazed helm"), "The tavern chronicle used the wrong adjective or item type: " + lost);

        var spice = HistoricSpice.root;
        int ranks = 0;
        foreach (var profession in ((JObject)spice["professions"]).Properties())
        {
            if (profession.Value["training"] == null)
                continue;
            string raw = entry.Expand("spice.professions", profession.Name, "training");
            Check(raw == (string)profession.Value["training"], "The original profession rank changed: " + raw);
            if (chinese)
                Check(HasChinese("=rank|reviewZhChronicleWord=".StartReplace().SetArgument("rank", raw).ToString()),
                    "Missing profession rank translation: " + raw);
            for (int draw = 0; draw < 16; draw++)
            {
                string item = entry.Expand("spice.professions", profession.Name, "items.!random");
                if (chinese)
                    Check(HasChinese("=item|reviewZhChronicleWord=".StartReplace().SetArgument("item", item).ToString()),
                        "Missing forge item type translation: " + item);
            }
            ranks++;
        }
        const string chariot = "HistoricEvent ChariotDrivesOffCliff Gospel";
        string apprentice = Template(chariot, Keys(chariot).Single(key => key.Contains("=professionRank=")))
            .AddSpiceVariable("$profession", "glassblower").SetArgument("region", "盐丘")
            .SetArgument("drivenReason", "车轮脱落").SetArgument("professionRank", "apprentice").ToString();
        Check(apprentice.Contains(chinese ? "学徒" : "apprentice"), "Profession rank did not reach the chariot chronicle.");

        int itemTypes = 0;
        foreach (var pool in new[] { "weapons", "armor", "misc" })
        {
            foreach (string raw in spice["items"][pool].Values<string>())
            {
                if (chinese)
                    Check(HasChinese("=item|reviewZhChronicleWord=".StartReplace().SetArgument("item", raw).ToString()),
                        "Missing tavern item type translation: " + raw);
                itemTypes++;
            }
        }
        int colors = 0;
        const string sky = "HistoricEvent UnderWeirdSky cognomen";
        var noun = new GenderedNoun("iron gauntlet", new Gender("neuter"));
        foreach (string color in spice["colors"].Values<string>())
        {
            foreach (string key in Keys(sky))
            {
                string label = Template(sky, key).SetArgument("color", color).SetArgument("elementNoun", noun).ToString();
                Check(chinese ? label.Contains("护手") && !label.Any(c => c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z')
                    : label.Contains(color, StringComparison.OrdinalIgnoreCase),
                    "Cognomen lost the translated color or physical noun: " + label);
            }
            colors++;
        }
        Check(ranks == 21 && itemTypes == 14 && colors == 34, "Incomplete original chronicle vocabulary checks.");
        System.Console.WriteLine("Historical vocabulary: forge and tavern terms, 21 professions, 14 item types and 34 colors.");
    }
}
