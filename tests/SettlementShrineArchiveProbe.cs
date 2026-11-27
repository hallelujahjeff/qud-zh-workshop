using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using HistoryKit;
using Qud.API;
using XRL;
using XRL.Annals;
using XRL.Core;
using XRL.World;
using XRL.World.Parts;
using XRL.World.Quests;
using Stat = XRL.Rules.Stat;

internal static partial class QuestPreviewProbe
{
    private const string LandingArchiveFaction = "Fixture Sanctuary";
    private const string LandingArchiveZone = "JoppaWorld.2.3.1.1.10";
    private static string landingArchiveZoneName;
    private static (string Text, string Mural, string Gospel) landingArchiveRecord;
    private static readonly List<string> landingArchiveOrder = new();

    private static void VerifySettlementShrineArchive(bool chinese, string catalog)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        var mod = Blank<ModInfo>();
        mod.ID = ScopedStringLoadPatch.ModId;
        WithProbeStringLayer(chinese, () => new[] { standalone }, () =>
        {
            var saved = (XRLCore.Core, Stat.Rnd, Stat.Rand);
            var core = Blank<XRLCore>();
            var game = Blank<XRLGame>();
            core.Game = game;
            game.ZoneManager = new ZoneManager(game);
            game.Player = new GamePlayer();
            game.StringGameState = new Dictionary<string, string>();
            try
            {
                XRLCore.Core = core;
                VerifyLandingArchiveRecord(chinese, game);
                VerifyInitializedShrineName(chinese, game);
            }
            finally
            {
                (XRLCore.Core, Stat.Rnd, Stat.Rand) = saved;
            }
        }, mod, standaloneOnly: true);
        Console.WriteLine("Archived settlement and shrine: three landing record fields, original quest order, and generated and pregenerated shrine names.");
    }

    private static bool CaptureLandingZoneName(string ZoneID, bool WithIndefiniteArticle, bool WithDefiniteArticle, bool WithStratum,
        bool Mutate, ref string __result)
    {
        Check(ZoneID == LandingArchiveZone && !WithIndefiniteArticle && WithDefiniteArticle && !WithStratum && !Mutate,
            "Landing Pads changed the destination or original name flags.");
        landingArchiveOrder.Add("zone");
        __result = landingArchiveZoneName;
        return false;
    }

    private static bool CaptureLandingArchiveRecord(string text, string muralText, string gospelText, string aggregateWith,
        string category, MuralCategory muralCategory, MuralWeight muralWeight, string secretId, long time, bool revealed)
    {
        Check(aggregateWith == null && category == "general" && muralCategory == MuralCategory.BecomesLoved
            && muralWeight == MuralWeight.Medium && secretId == null && time == -1L && revealed,
            "Landing Pads changed the original accomplishment metadata.");
        landingArchiveOrder.Add("journal");
        landingArchiveRecord = (text, muralText, gospelText);
        return false;
    }

    private static bool CaptureLandingArchiveReputation(string Faction, int Amount, string Type, ref float __result)
    {
        Check(Faction == LandingArchiveFaction && Amount == -600 && Type == "Quest",
            "Landing Pads changed the original faction adjustment.");
        landingArchiveOrder.Add("reputation");
        __result = Amount;
        return false;
    }

    private static void VerifyLandingArchiveRecord(bool chinese, XRLGame game)
    {
        var fixture = new Harmony("qud.zh.landing-archive-fixture");
        void Capture(MethodBase method, string prefix)
            => fixture.Patch(method, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), prefix));
        try
        {
            game.PlayerReputation = new Reputation();
            Capture(AccessTools.DeclaredMethod(typeof(ZoneManager), nameof(ZoneManager.GetZoneDisplayName),
                new[] { typeof(string), typeof(bool), typeof(bool), typeof(bool), typeof(bool) }), nameof(CaptureLandingZoneName));
            Capture(AccessTools.DeclaredMethod(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment)), nameof(CaptureLandingArchiveRecord));
            Capture(AccessTools.DeclaredMethod(typeof(Reputation), nameof(Reputation.Modify),
                new[] { typeof(string), typeof(int), typeof(string), typeof(string), typeof(XRL.World.Text.TextBuilder), typeof(bool), typeof(bool) }),
                nameof(CaptureLandingArchiveReputation));
            const int seed = 1751;
            const string englishName = "{{Y|the Reed Haven}}";
            const string chineseName = "{{Y|芦苇村}}";
            foreach (string destination in new[] { chinese ? chineseName + "〔本轮〕" : englishName, null })
            {
                var reference = new Random(seed);
                int arrival = reference.Next(5, 8);
                Stat.Rnd = Stat.Rand = new Random(seed);
                landingArchiveOrder.Clear();
                landingArchiveRecord = default;
                landingArchiveZoneName = destination;
                var system = new LandingPadsSystem
                {
                    settledFaction = LandingArchiveFaction,
                    settledZone = LandingArchiveZone,
                    Quest = new Quest { ID = LandingPadsSystem.QUEST_NAME },
                };
                system.Finish();
                Check(landingArchiveOrder.SequenceEqual(new[] { "zone", "journal", "reputation" })
                    && system.stage == 100 && system.SlynthLeaveDays == 1 && system.SlynthArriveDays == arrival
                    && system.SlynthSettleDays == arrival + 7 && Stat.Rnd.Next() == reference.Next() && system.CandidateCount == 0
                    && system.Quest.GetProperty("Faction") == LandingArchiveFaction && system.Quest.GetProperty("Zone") == LandingArchiveZone
                    && system.Quest.GetProperty("Count", -1) == 0,
                    "Landing Pads changed its original order, state, names or random draws.");
                string name = destination == null ? "" : (chinese ? chineseName : englishName);
                var expected = chinese
                    ? ("你为一个年轻的族群找到了新家。" + StatusMark,
                       "在马克库姆·伊德，=name=以睡莲叶和珊瑚造就了一个崭新的族群，并让他们在广阔的库德各地生活。" + StatusMark,
                       "=name=违抗了限制新生智慧生命权利的劳动法，跋涉至水培园环礁围绕的浮台，带领那里的植物族前往他们的新家园「" + name + "」。"
                       + StatusMark)
                    : ("You found a new home for a young people.",
                       "Inwith Maqqom Yd, =name= created a new people from lilypads and coral-stuff, and sent them to live throughout wider Qud.",
                       "Acting against labor laws restricting the rights of newly sentient beings, =name= trekked to the reef-skirted pad of the Hydropon and led the plant people there to their new home, " + name + ".");
                Check(landingArchiveRecord == expected, "Landing Pads lost a record field, deferred historical name or destination color: " + landingArchiveRecord);
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            landingArchiveOrder.Clear();
            landingArchiveRecord = default;
            landingArchiveZoneName = null;
        }
    }

    private static void VerifyInitializedShrineName(bool chinese, XRLGame game)
    {
        foreach (var (epithet, pregenerated) in new[] { (false, false), (true, false), (true, true) })
        {
            Stat.Rnd = Stat.Rand = new Random(1231);
            var history = game.sultanHistory = new History(0, new Random(121));
            var sultan = history.CreateEntity("settlement-shrine-fixture", 0);
            var source = new SetEntityProperties(new Dictionary<string, string>
            {
                ["name"] = "Resheph",
                ["type"] = "sultan",
                ["period"] = "6",
            }, epithet ? new Dictionary<string, string> { ["cognomen"] = "无壁王" } : null);
            sultan.ApplyEvent(source);
            source.setEventProperty("revealsRegion", "fixture region");
            source.setEventProperty("gospel", "Fixture history.");
            game.SetStringGameState("SultanDungeonPlacementOrder_1", "fixture region");
            var owner = CookbookObject("SultanShrine", "shrine to Resheph");
            owner.GetBlueprint().Tags = new Dictionary<string, string>();
            owner.AddPart(new Description { ParentObject = owner }, DoRegistration: false);
            var shrine = owner.AddPart(new SultanShrine { ParentObject = owner, PresetLocation = 1, Period = 6 }, DoRegistration: false);
            if (pregenerated)
            {
                owner.SetStringProperty("HasPregeneratedName", "yes");
                owner.SetStringProperty("PregeneratedSultanName", "Resheph");
                owner.SetStringProperty("Worshippable", "yes");
                owner.SetStringProperty("WorshippedAs", "Resheph");
                owner.SetStringProperty("WorshipFaction", "Resheph");
                owner.SetIntProperty("WorshipPower", 3);
            }
            shrine.ShrineInitialize();
            bool hasCognomen = epithet && !pregenerated;
            string raw = "shrine to Resheph" + (hasCognomen ? ", 无壁王" : "");
            string shown = chinese ? "瑞舍夫神龛" + (hasCognomen ? "（无壁王）" : "") + StatusMark : raw;
            Check(shrine.Initialized && shrine.RevealedEventID == source.id && owner.Render.DisplayName == raw
                && owner.Render.Tile == "Terrain/sw_resheph_sultanstatue.bmp" && owner.GetStringProperty("WorshippedAs") == "Resheph"
                && owner.GetStringProperty("WorshipFaction") == "Resheph" && owner.GetIntProperty("WorshipPower") == (pregenerated ? 3 : 8)
                && owner.GetDisplayName(AsIfKnown: true, BaseOnly: true) == shown
                && owner.GetDisplayName(AsIfKnown: true, ForSort: true, BaseOnly: true) == raw,
                "Shrine initialization lost its revelation, original name, title, sorting or worship identity: " + owner.Render.DisplayName);
            owner.Render.DisplayName = "shrine to Resheph, authored epithet";
            shrine.ShrineInitialize();
            Check(owner.GetDisplayName(AsIfKnown: true, BaseOnly: true) == owner.Render.DisplayName
                && shrine.RevealedEventID == source.id, "An already initialized shrine overwrote an authored name.");
        }
    }
}
