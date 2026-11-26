using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;
using HarmonyLib;
using HistoryKit;
using Qud.API;
using XRL;
using XRL.Collections;
using XRL.Core;
using XRL.Language;
using XRL.Rules;
using XRL.UI;
using XRL.World;
using XRL.World.Conversations;
using XRL.World.Parts;
using XRL.World.ZoneBuilders;
using Strings = XRL.Language.Strings;

internal static partial class QuestPreviewProbe
{
    private static void VerifyVillageSpeech(bool chinese, string catalog)
    {
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        var route = AccessTools.TypeByName(ns + "VillageStoryDisplayPatch");
        var body = AccessTools.Method(route, "StoryOptionBody");
        var snippet = AccessTools.Method(route, "StorySnippet");
        foreach (Type village in new[] { typeof(VillageBase), typeof(VillageCodaBase) })
        {
            var code = PatchProcessor.GetCurrentInstructions(AccessTools.DeclaredMethod(village, "placeStories"));
            Check(code.Count(op => op.Calls(body)) == 2 && code.Count(op => op.Calls(snippet)) == 2
                && code.Count(op => op.Calls(AccessTools.DeclaredMethod(typeof(ConversationsAPI), nameof(ConversationsAPI.addSimpleRootInformationOption)))) == 2,
                "Both stock story speakers must use the journal projection: " + village.Name);
        }

        var previousSpeaker = ConversationUI.Speaker;
        var previousRandom = Stat.Rand;
        var speaker = new GameObject { Render = new Render { DisplayName = "village speaker" }, GenderName = "neuter", PronounSetName = "" };
        GC.SuppressFinalize(speaker);
        string Prepare(IConversationElement element, string raw, int seed = 0)
        {
            var blueprint = new ConversationXMLBlueprint { ID = "VillageSpeechProbe", Name = element is Choice ? "Choice" : "Node" };
            ConversationsAPI.AddText(blueprint, Text: raw);
            element.Load(blueprint);
            Stat.Rand = new Random(seed);
            element.Prepare();
            Check(element.Texts.Single().Text == raw && element.ID == blueprint.CardinalID, "Presentation changed the stored conversation source.");
            return element.GetDisplayText();
        }

        try
        {
            ConversationUI.Speaker = speaker;
            speaker.SetBlueprint(new GameObjectBlueprint { Name = "fixture apothecary" });
            var fields = XElement.Load(catalog).Elements("string").ToLookup(node => (string)node.Attribute("Context"));
            const string dialogue = "QudL10n.DialogueFaction.Generated";
            var generated = fields[dialogue].ToDictionary(node => (string)node.Attribute("ID"), node => (string)node.Attribute("Value"));
            foreach (var (scope, count) in new[] { ("Village apothecary conversation intro low tier", 4), ("Village apothecary conversation intro", 8) })
            {
                string stock = (string)fields[scope].Single().Attribute("ID");
                string loaded = Strings._S(scope, stock);
                var seen = new HashSet<string>();
                for (int seed = 0; seed < 256 && seen.Count < count; seed++)
                {
                    Stat.Rand = new Random(seed);
                    string draw = stock.GetRandomSubstring('~', Trim: true);
                    int expectedRandom = Stat.Rand.Next();
                    string expected = chinese ? generated[draw] : GameText.VariableReplace(draw, speaker);
                    foreach (string source in new[] { stock, loaded })
                    {
                        string display = Prepare(new Node(), source, seed);
                        Check(display == expected && Stat.Rand.Next() == expectedRandom,
                            "The original apothecary draw or formal address changed: " + display + " / " + expected);
                    }
                    seen.Add(draw);
                }
                Check(seen.Count == count && loaded.Split('~').Length == count, "Not all original apothecary variants were reached.");
            }
            foreach (var (raw, choice) in new[] { ("Live and drink.", true), ("Live and drink, tinker.", true),
                ("*does not react*", false), ("I know a lot about the town!", false) })
            {
                string actual = Prepare(choice ? new Choice() : new Node(), raw);
                Check(actual == (chinese ? generated[raw] : raw), "The generated village greeting or reply lost its original text: " + actual);
            }
            string pet = Strings._S("Village pet conversation intro", "*does not react*");
            Check(Prepare(new Node(), pet) == (chinese ? "*毫无反应*" : "*does not react*"),
                "The regular village pet no longer uses its existing XML reply.");
            string tinker = (string)fields["Village tinker conversation intro"].Single().Attribute("ID");
            foreach (string source in new[] { tinker, Strings._S("Village tinker conversation intro", tinker) })
                Check(Prepare(new Node(), source) == (chinese ? generated[tinker] : GameText.VariableReplace(tinker, speaker)),
                    "The generated tinker offer lost the shared template.");
            foreach (var (scope, raw) in new[] { ("Village apothecary conversation prompt", "Live and drink."),
                ("Village tinker conversation prompt", "Live and drink, tinker.") })
                Check(Prepare(new Choice(), Strings._S(scope, raw)) == (chinese ? generated[raw] : raw),
                    "The existing village farewell source lost its prepared display.");
            speaker.SetIntProperty("VillageWarden", 1);
            foreach (var entry in fields[dialogue + ".Warden"])
            {
                string raw = (string)entry.Attribute("ID");
                string shown = Prepare(new Node(), raw);
                string expected = chinese ? (string)entry.Attribute("Value") : raw;
                Check(shown == expected, "A warden address or greeting failed after stock preparation: " + raw + " / " + shown + " / " + expected);
            }
            speaker.SetIntProperty("VillageWarden", 0);
            Check(Prepare(new Node(), "Watch yourself, nomad.") == "Watch yourself, nomad.", "A custom non-warden line was localized as a warden.");

            const string rawStory = "{{G|先民建起了茅屋。}}村民在屋旁种下了树。|123";
            const string preserved = "{{G|先民建起了茅屋。}}村民在屋旁种下了树。";
            var note = new JournalVillageNote { ID = "FixtureNote", Text = rawStory, History = "" };
            foreach (string blueprint in new[] { "Village Crier", "Village Robot" })
            {
                speaker.SetBlueprint(new GameObjectBlueprint { Name = blueprint });
                var options = new[] { "C", "Y" };
                foreach (string color in options)
                {
                    string summary = (string)snippet.Invoke(null, new object[] { note, 4, 10 });
                    string detail = (string)body.Invoke(null, new[] { note });
                    string stockPrompt = "Tell me about {{" + color + "|" + summary + "}}...";
                    string shown = Prepare(new Choice(), stockPrompt);
                    var nativeScope = "VillageBase placeStories " + (blueprint == "Village Crier" ? "crier" : "robot") + " conversation prompt";
                    string native = Strings._T(nativeScope, "Tell me about {{=mainColor=|=snippet=}}...")
                        .SetArgument("mainColor", color).SetArgument("snippet", summary).ToString();
                    Check(detail == (chinese ? preserved : rawStory.Split('|')[0]) && note.Text == rawStory
                        && shown == (chinese ? "跟我说说{{" + color + "|先民建起了茅屋}}……" + StatusMark : GameText.VariableReplace(stockPrompt, speaker))
                        && native == (chinese ? shown : stockPrompt),
                        "The village story changed its source, suffix, snippet or color: " + shown + " / " + detail + " / " + native);
                }
            }
            Check(note.GetShortText() == preserved, "The original journal body was truncated at an embedded color separator.");
            speaker.SetBlueprint(new GameObjectBlueprint { Name = "fixture third-party" });
            Check(Prepare(new Choice(), "Tell me about {{G|authored lore}}...") == "Tell me about {{G|authored lore}}...",
                "The village story prompt localized a third-party conversation.");
            foreach (var (scope, ids) in new[] { ("Joppa", new[] { "JoppaSecret1", "JoppaSecret2" }),
                ("Kyakukya", new[] { "KyakukyaSecret2", "KyakukyaSecret1" }), ("Yd", new[] { "YdFreeholdSecret1", "YdFreeholdSecret2" }) })
            {
                var entries = fields["Journal - Village Notes, " + scope].ToArray();
                Check(entries.Length == 2, "Missing fixed village history text: " + scope);
                foreach (var (entry, id) in entries.Zip(ids, (entry, id) => (entry, id)))
                {
                    string raw = (string)entry.Attribute("ID");
                    note.ID = id;
                    note.Text = raw + "|456";
                    string expected = chinese ? (string)entry.Attribute("Value") : raw;
                    Check(note.GetShortText() == expected && (string)body.Invoke(null, new[] { note }) == expected && note.Text == raw + "|456",
                        "The original journal and village story did not share the same localized fixed body.");
                }
            }
        }
        finally
        {
            ConversationUI.Speaker = previousSpeaker;
            Stat.Rand = previousRandom;
        }
        Console.WriteLine("Village speech: all apothecary draws, warden and tinker greetings, crier and robot colors, six fixed journal stories and raw identity passed.");
    }

    private static void VerifyCodaEndings(bool chinese)
    {
        if (AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.CodaEndingPatch") == null)
            return;
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.StringGameState = new Dictionary<string, string>();
        core.Game.Player = new GamePlayer();
        var oldCore = XRLCore.Core;
        var oldGenders = Gender.Genders;
        var oldDefault = PronounSet.DefaultPlayer;
        var oldSeeds = (Stat.Rnd, Stat.Rand, Stat.Rnd4);
        var oldNotes = JournalAPI.SultanNotes;
        var oldIndex = JournalAPI.NotesByID;
        var sultan = Blank<GameObject>();
        GC.SuppressFinalize(sultan);
        sultan.SetBlueprint(new GameObjectBlueprint { Name = "Coda Sultan fixture" });
        sultan.PartsList = new PartRack(4);
        sultan.Render = new Render { DisplayName = "{{Y|季岚}}" };
        sultan.IntProperty = new Dictionary<string, int>();
        sultan.Property = new Dictionary<string, string>();
        var codaSystem = new CodaSystem { Sultan = sultan, EndTime = Calendar.TurnsPerYear * 22 };
        var coda = new VillageCoda { villageName = "Coda Fixture Village" };
        AccessTools.Field(typeof(VillageCoda), "_System").SetValue(coda, codaSystem);
        var catalog = (StringMap<string>)AccessTools.Method(typeof(StringsLoader), "ContextStrings")
            .Invoke(null, new object[] { "QudL10n.LOC-007969" });
        var frames = catalog.ToDictionary(pair => pair.Key, pair => pair.Value);
        XRLCore.Core = core;
        Gender.Genders = new StringMap<Gender> {
            ["female"] = new Gender("female", _Subjective: "she", _Objective: "her", _PossessiveAdjective: "her", _PersonTerm: "woman"),
            ["plural"] = new Gender("plural", _Plural: true, _Subjective: "they", _Objective: "them", _PossessiveAdjective: "their", _PersonTerm: "people"),
            ["hartind"] = new Gender("hartind", _PseudoPlural: true, _Subjective: "they", _Objective: "them", _PossessiveAdjective: "their", _PersonTerm: "hartind"),
        };
        PronounSet.DefaultPlayer = new PronounSet(_Subjective: "you", _Objective: "you", _PossessiveAdjective: "your");
        core.Game.StringGameState["QudL10n.RightPanel.PresentedPlace." + coda.villageName] = "{{C|纪事村}}" + StatusMark;

        (string Gospel, int World, int Names, int History) Run()
        {
            Stat.Rnd = new Random(3);
            Stat.Rand = new Random(13);
            Stat.Rnd4 = new Random(23);
            var history = new History(0, new Random(31));
            core.Game.sultanHistory = history;
            history.CreateEntity("CodaSultan", 0);
            var resheph = history.CreateEntity("resheph-fixture", 0);
            resheph.ApplyEvent(new XRL.Annals.SetEntityProperties(new Dictionary<string, string> {
                ["Resheph"] = "true", ["flipYear"] = "100",
            }, new Dictionary<string, string>()));
            JournalAPI.SultanNotes = new List<JournalSultanNote>();
            JournalAPI.NotesByID = new StringMap<IBaseJournalEntry>();
            var gospel = coda.GenerateEndEvent();
            string text = gospel.GetEventProperty("gospel");
            var note = JournalAPI.SultanNotes.Single();
            Check(gospel.GetEventProperty("PlayerStatue") == "1" && gospel.GetEventProperty("NoteID") == "CodaSultanEndEvent"
                && note.ID == "CodaSultanEndEvent" && note.SultanID == "CodaSultan"
                && note.Text == text && note.EventID == gospel.id && gospel.year == 1123,
                "Coda history or journal writes changed.");
            return (text, Stat.Rnd.Next(), Stat.Rand.Next(), Stat.Rnd4.Next());
        }

        try
        {
            foreach (var (ending, region, stock, translated) in new[] {
                ("Marooned", "Saltmarsh", "voiced a prayer", "向至上者"),
                ("Covenant", "Saltmarsh", "marshlands", "带来的疫病"),
                ("Covenant", "DesertCanyon", "desert canyons", "荒漠峡谷"),
                ("Covenant", "Hills", "hills", "丘陵"),
                ("Accede", "Saltmarsh", "216 years old", "216 岁"),
                ("Return", "Saltmarsh", "healed the sick", "治愈了病患"),
                ("Launch", "Saltmarsh", "Woman-in-Starfire", "星火中的女子"),
                ("Launch", "Hills", "People-in-Starfire", "星火中的一群人"),
                ("Launch", "Hills", "Hartind-in-Starfire", "星火中的哈廷德"),
            })
            {
                core.Game.StringGameState["EndType"] = ending;
                coda.region = region;
                sultan.GenderName = stock switch { "People-in-Starfire" => "plural", "Hartind-in-Starfire" => "hartind", _ => "female" };
                foreach (string key in frames.Keys)
                    catalog.Remove(key);
                var original = Run();
                foreach (var frame in frames)
                    catalog[frame.Key] = frame.Value;
                var result = Run();
                Check(original.Gospel.Contains(stock)
                    && (result.World, result.Names, result.History) == (original.World, original.Names, original.History),
                    "Coda branch or RNG changed: " + original.Gospel);
                if (!chinese)
                {
                    Check(result.Gospel == original.Gospel, "Coda English fallback changed.");
                    continue;
                }
                Check(result.Gospel.Contains(translated) && result.Gospel.Contains("季岚") && result.Gospel.EndsWith(StatusMark, StringComparison.Ordinal)
                    && !result.Gospel.Contains("<undefined") && !result.Gospel.Contains("=subject.") && !result.Gospel.Contains("=village.")
                    && !result.Gospel.Contains("=event.") && !result.Gospel.Contains("=mayor."),
                    "Incomplete Coda chronicle: " + result.Gospel);
                Check(ending == "Launch" ? result.Gospel.Contains("{{C|纪事村}}") && !result.Gospel.Contains("Coda Fixture Village")
                    : result.Gospel.StartsWith("归一纪元 1023 年", StringComparison.Ordinal), "Missing village name or year: " + result.Gospel);
                if (ending == "Covenant")
                    Check(result.Gospel.Contains(region == "Saltmarsh" ? "沼泽" : translated)
                        && result.Gospel.Contains(region == "Saltmarsh" ? "水藤" : "星苹果树")
                        && !result.Gospel.Strip().Any(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z'),
                        "Missing region, crop or localized generated name: " + result.Gospel);
            }
            if (AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.CodaShrineDescriptionPatch") is Type shrinePatch)
            {
                var code = PatchProcessor.GetCurrentInstructions(AccessTools.Method(typeof(VillageCoda), nameof(VillageCoda.SetStatueDescription)));
                Check(code.Count(op => op.Calls(AccessTools.Method(shrinePatch, "TranslatePrefix"))) == 1
                    && code.Count(op => op.Calls(AccessTools.Method(shrinePatch, "Description"))) == 1,
                    "The original Coda shrine prefix and description sink must bind.");
                foreach (var (term, label) in new[] { ("sultan", "苏丹"), ("freeholder", "自由民"), ("authored term", "authored term") })
                {
                    core.Game.StringGameState["SultanTerm"] = term;
                    JournalAPI.SultanNotes = new List<JournalSultanNote>();
                    JournalAPI.NotesByID = new StringMap<IBaseJournalEntry>();
                    var shrine = new GameObject();
                    GC.SuppressFinalize(shrine);
                    var part = new Description { ParentObject = shrine };
                    shrine.AddPart(part, DoRegistration: false);
                    coda.SetStatueDescription(shrine);
                    var note = JournalAPI.SultanNotes.Single();
                    string output = part.Short;
                    Check(shrine.GetPart<RevealNoteOnLook>()?.NoteID == note.ID
                        && output.StartsWith(chinese ? "这座神龛描绘了古代" + label + "{{Y|季岚}}生平中的一件大事：\n\n"
                           : "This shrine depicts a significant event from the life of the ancient " + term + " {{Y|季岚}}:\n\n",
                           StringComparison.Ordinal)
                        && output.EndsWith(note.Text, StringComparison.Ordinal)
                        && (!chinese || output.Split(new[] { StatusMark }, StringSplitOptions.None).Length == 2),
                        "The shrine lost its reveal note, title, or original story: " + output);
                }
                System.Console.WriteLine($"Coda shrine: {(chinese ? "zh" : "en")} 3 original description and reveal paths.");
            }
        }
        finally
        {
            foreach (var frame in frames)
                catalog[frame.Key] = frame.Value;
            JournalAPI.SultanNotes = oldNotes;
            JournalAPI.NotesByID = oldIndex;
            (Stat.Rnd, Stat.Rand, Stat.Rnd4) = oldSeeds;
            Gender.Genders = oldGenders;
            PronounSet.DefaultPlayer = oldDefault;
            XRLCore.Core = oldCore;
        }
    }

    private sealed class RevealFixtureZone : Zone
    {
        internal GameObject Terrain;
        internal RevealFixtureZone() : base(2, 2) { }
        public override GameObject GetWorldTerrainObject() => Terrain;
    }

    private static Zone revealWorld;
    private static GameObject revealMarker;
    private static bool cancelVillageReveal;
    private static int villageRevealEvents;
    private static int villageMarkerRemovals;

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.Obliterate))]
    private static class VillageMarkerRemovalProbe
    {
        private static bool Prefix(GameObject __instance, ref bool __result)
        {
            if (__instance != revealMarker)
                return true;
            villageMarkerRemovals++;
            __result = true;
            return false;
        }
    }

    [HarmonyPatch(typeof(ZoneManager), nameof(ZoneManager.GetZone), new[] { typeof(string) })]
    private static class RevealWorldProbe
    {
        private static bool Prefix(string ZoneID, ref Zone __result)
        {
            if (revealWorld == null || ZoneID != "JoppaWorld")
                return true;
            __result = revealWorld;
            return false;
        }
    }

    [HarmonyPatch(typeof(Cell), nameof(Cell.FireEvent), new[] { typeof(string) })]
    private static class WorldRevealEventProbe
    {
        private static bool Prefix(Cell __instance, string ID, ref bool __result)
        {
            if (revealWorld == null || __instance.ParentZone != revealWorld || ID != "VillageReveal")
                return true;
            villageRevealEvents++;
            __result = !cancelVillageReveal;
            return false;
        }
    }

    private static void VerifyVillageDiscovery(bool chinese, XRLGame game, GameObject player, GameObject surfaceObject)
    {
        if (AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.VillageDiscoveryPatch") == null)
            return;
        var oldState = (game.StringGameState, game.IntGameState, game.ZoneManager, game.Quests, game.FinishedQuests);
        var oldPhysics = (player.Physics, surfaceObject.Physics);
        var local = new RevealFixtureZone { Terrain = surfaceObject };
        revealWorld = new Zone(2, 2);
        revealMarker = surfaceObject;
        foreach (var obj in new[] { player, surfaceObject })
            obj.Physics = new Physics { ParentObject = obj, _CurrentCell = local.GetCell(0, 0) };
        game.ZoneManager = Blank<ZoneManager>();
        game.StringGameState = new Dictionary<string, string>();
        game.IntGameState = new Dictionary<string, int>();
        game.Quests = new StringMap<Quest>();
        game.FinishedQuests = new StringMap<Quest>();
        const string village = "Fixture Town";
        game.StringGameState["QudL10n.RightPanel.PresentedPlace." + village] = "{{W|探针村}}" + StatusMark;
        game.IntGameState["Visited_" + village] = 1;
        var surface = new VillageSurface { ParentObject = surfaceObject, VillageName = village,
            RevealSecret = "village-probe-missing-secret", RevealLocation = new Vector2i(0, 0) };
        try
        {
            string StockVillageFrame(string frame) => Strings._T("Village reveal string", frame).SetArgument("villageName", village).ToString();
            string region = Strings._T("You discover =regionName=.").SetArgument("regionName", "古迹区").ToString();
            Check(region == (chinese ? "你发现了古迹区！" : "You discover 古迹区."), "The existing regional lookup changed.");
            foreach (var (raw, expected) in new[] {
                ("You discover the abandoned village of " + village + ".", "你发现了废弃的村庄「{{W|探针村}}」。"),
                ("You discover the village of " + village + ".", "你发现了村庄「{{W|探针村}}」。"),
                ("你发现了被遗弃的 " + village + " 村。", "你发现了废弃的村庄「{{W|探针村}}」。"),
                ("你发现了 " + village + " 村。", "你发现了村庄「{{W|探针村}}」。"),
                (StockVillageFrame("You discover the abandoned village of =villageName=."), "你发现了废弃的村庄「{{W|探针村}}」。"),
                (StockVillageFrame("You discover the village of =villageName=."), "你发现了村庄「{{W|探针村}}」。"),
                (region, null),
                ("A different village notice.", null),
            })
            {
                surface.RevealString = raw;
                surface.RevealKey = "village-probe-" + game.IntGameState.Count;
                villageRevealEvents = 0;
                villageMarkerRemovals = 0;
                lastPopup = null;
                surface.CheckReveal();
                Check(lastPopup == (chinese && expected != null ? expected + StatusMark : raw)
                    && game.GetIntGameState(surface.RevealKey) == 1 && surface.RevealString == raw && villageMarkerRemovals == 1,
                    "Wrong village reveal, or changed its persistent field: " + lastPopup);
                lastPopup = null;
                surface.CheckReveal();
                Check(lastPopup == null && villageRevealEvents == 1, "Village discovery popup repeated.");
            }
            surface.RevealKey = "village-probe-cancel";
            cancelVillageReveal = true;
            surface.CheckReveal();
            Check(lastPopup == null && game.GetIntGameState(surface.RevealKey) == 1, "The original village reveal veto changed.");
        }
        finally
        {
            cancelVillageReveal = false;
            revealWorld = null;
            revealMarker = null;
            (game.StringGameState, game.IntGameState, game.ZoneManager, game.Quests, game.FinishedQuests) = oldState;
            (player.Physics, surfaceObject.Physics) = oldPhysics;
        }
        System.Console.WriteLine("Village Coda: 5 stock endings, 3 covenant regions, gender and year, journal linkage, discovery and repeat suppression verified.");
    }
}
