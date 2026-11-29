using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Genkit;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using Qud.API;
using XRL;
using XRL.Collections;
using XRL.Core;
using XRL.Language;
using XRL.UI;
using XRL.World;
using XRL.World.Parts;

internal static partial class QuestPreviewProbe
{
    private static void VerifyMovementArchiveParity(bool chinese, string catalog)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        var mod = Blank<ModInfo>();
        mod.ID = ScopedStringLoadPatch.ModId;
        WithProbeStringLayer(chinese, () => new[] { standalone }, () =>
        {
            var gender = (Gender.Genders, Gender.DefaultNeuter);
            try
            {
                Gender.Genders = new StringMap<Gender> { ["neuter"] = Gender.DefaultNeuter = new Gender("neuter") };
                VerifySwimmingTemplates(chinese);
            }
            finally
            {
                (Gender.Genders, Gender.DefaultNeuter) = gender;
            }
            VerifyTravelPopupBindings(chinese);
            VerifyPullDownMenu(chinese);
        }, mod, standaloneOnly: true);
        Console.WriteLine("Movement and travel parity: four swimming frames, two encounter routes, the lost popup, and the original descent menu.");
    }

    private static void VerifySwimmingTemplates(bool chinese)
    {
        const string floor = "ConfirmMoveInto LiquidPool";
        const string vertical = "ConfirmMoveInto LiquidPool Up or Down";
        const string common = "There =pool.is= =pool.a.name= that way.";
        const string dangerous = "There =pool.is= a dangerous-looking =pool.short= that way.";
        const string floorTail = " Move =direction.expandedDirection= again to enter =pool.them= and start swimming.";
        const string verticalTail = " Do you want to go =direction.toward= and start swimming?";
        var cases = new[]
        {
            (floor, common + floorTail, "N", "那边有{{C|水池}}。再往北走一步，就会进去游泳。"),
            (floor, dangerous + floorTail, "SW", "那边有一处看起来很危险的{{R|熔岩池}}。再往西南走一步，就会进去游泳。"),
            (vertical, common + verticalTail, "U", "那边有{{C|水池}}。要向上走，进去游泳吗？"),
            (vertical, dangerous + verticalTail, "D", "那边有一处看起来很危险的{{R|熔岩池}}。要向下走，进去游泳吗？"),
        };
        var move = FixedNoticePatch.FindCaller(0x06005ED0, "XRL.World.GameObject::Move");
        var code = PatchProcessor.GetCurrentInstructions(move);
        var template = AccessTools.DeclaredMethod(typeof(Strings), nameof(Strings._T), new[] { typeof(string), typeof(string) });
        var popup = AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowYesNo));
        var actor = CookbookObject("Movement archive player", "traveler");
        var normal = CookbookObject("Movement archive pool", chinese ? "{{C|水池}}" : "{{C|pool}}");
        var hazard = CookbookObject("Movement archive hazardous pool", chinese ? "{{R|熔岩池}}" : "{{R|lava pool}}");
        var proper = AccessTools.Field(typeof(GameObjectBlueprint), "_Proper");
        foreach (var item in new[] { normal, hazard })
        {
            item.GetBlueprint().Tags = new Dictionary<string, string>();
            proper.SetValue(item.GetBlueprint(), false);
        }
        foreach (var (scope, key, direction, expectedChinese) in cases)
        {
            int index = code.FindIndex(op => op.LoadsConstant(key));
            Check(index > 0 && code[index - 1].LoadsConstant(scope) && code[index + 1].Calls(template),
                "Move no longer reaches the original swimming template: " + key);
            var pool = key.StartsWith(dangerous, StringComparison.Ordinal) ? hazard : normal;
            string shown = Strings._T(scope, key).SetSubject(actor).SetArgument("pool", pool)
                .SetArgument("direction", direction).ToString();
            string expected = chinese ? expectedChinese : key.StartReplace().SetSubject(actor).SetArgument("pool", pool)
                .SetArgument("direction", direction).ToString();
            Check(shown == expected && !shown.Contains('='), "Wrong stock swimming display: " + shown);
        }
        Check(code.Count(op => op.Calls(popup)) == 1, "Move lost its original vertical swimming confirmation.");
    }

    private static void VerifyTravelPopupBindings(bool chinese)
    {
        var enter = AccessTools.DeclaredMethod(typeof(TerrainTravel), nameof(TerrainTravel.HandleEvent),
            new[] { typeof(ObjectEnteredCellEvent) });
        var code = PatchProcessor.GetCurrentInstructions(enter);
        var prompt = AccessTools.DeclaredMethod(typeof(TravelEncounterDisplayPatch), "Prompt");
        var text = AccessTools.DeclaredField(typeof(EncounterEntry), nameof(EncounterEntry.Text));
        var yesNo = AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowYesNo));
        var show = AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.Show));
        var start = AccessTools.DeclaredMethod(typeof(GameText), nameof(GameText.StartReplace), new[] { typeof(string) });
        int optional = code.FindIndex(op => op.Calls(prompt));
        int required = code.FindIndex(op => op.Calls(start));
        int optionalPopup = code.FindIndex(op => op.Calls(yesNo));
        int requiredPopup = code.FindIndex(op => op.Calls(show));
        Check(optional > 0 && code[optional - 1].LoadsField(text) && optional < optionalPopup
            && optionalPopup < required && code[required - 1].LoadsField(text) && required < requiredPopup
            && code.Count(op => op.Calls(prompt)) == 1, "Travel encounter changed the authored nonoptional route.");

        const string lostScope = "TerrainTravel Lost Popup";
        const string lostKey = "You're lost! Regain your bearings by exploring your surroundings.";
        var leaving = FixedNoticePatch.FindCaller(0x060093A2, "XRL.World.Parts.TerrainTravel::HandleLeavingCell");
        var lost = PatchProcessor.GetCurrentInstructions(leaving);
        var lookup = AccessTools.DeclaredMethod(typeof(IComponent<GameObject>), "_T", new[] { typeof(string), typeof(string) });
        var space = AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowSpace));
        int source = lost.FindIndex(op => op.LoadsConstant(lostScope));
        Check(source >= 0 && lost[source + 1].LoadsConstant(lostKey) && lost[source + 2].Calls(lookup)
            && lost.FindIndex(op => op.Calls(space)) > source, "The original lost popup no longer reads its native context.");
        string rendered = IComponent<GameObject>._T(lostScope, lostKey)
            .SetSubject(CookbookObject("Movement archive lost player", "traveler")).ToString();
        Check(rendered == (chinese ? "你迷路了！探索周围环境，重新辨明方向。" : lostKey),
            "Standalone lost popup has the wrong text: " + rendered);
    }

    private static (string Title, string[] Options, char[] Hotkeys, bool Escape) descentMenu;
    private static Point3D descentLanding;

    private static bool CaptureDescentMenu(string Title, IReadOnlyList<string> Options, IReadOnlyList<char> Hotkeys,
        bool AllowEscape, ref int __result)
    {
        descentMenu = (Title, Options.ToArray(), Hotkeys.ToArray(), AllowEscape);
        __result = -1;
        return false;
    }

    private static bool UseDescentLanding(ref Point3D __result)
    {
        __result = descentLanding;
        return false;
    }

    private static void VerifyPullDownMenu(bool chinese)
    {
        var core = Blank<XRLCore>();
        var game = Blank<XRLGame>();
        var player = CookbookObject("Movement archive descent player", "traveler");
        player.GetBlueprint().Tags = new Dictionary<string, string>();
        game.Player = new GamePlayer { _Body = player };
        game.RegisteredEvents = EventRegistry.Get();
        game.StringGameState = new Dictionary<string, string>();
        core.Game = game;
        var world = new Zone(4, 4) { ZoneID = "JoppaWorld" };
        var cell = world.GetCell(1, 1);
        player.Physics = new Physics { ParentObject = player, _CurrentCell = cell };
        game.ZoneManager = new ZoneManager(game) { ActiveZone = world };
        var last = new Zone(4, 4) { ZoneID = "JoppaWorld.1.1.0.0.10" };
        game.ZoneManager.CachedZones[last.ZoneID] = last;
        game.SetStringGameState("LastLocationOnSurface", last.GetCell(1, 1).GetAddress());
        var terrain = CookbookObject("Movement archive terrain", "terrain");
        terrain.GetBlueprint().Tags = new Dictionary<string, string>();
        terrain.Physics = new Physics { ParentObject = terrain, _CurrentCell = cell };
        var notes = terrain.AddPart(new TerrainNotes { ParentObject = terrain, notes = new List<JournalMapNote>() },
            DoRegistration: false);
        cell.Objects.Add(terrain);
        var directions = new[]
        {
            (0, 0, "NW", "西北"), (1, 0, "N", "北"), (2, 0, "NE", "东北"),
            (0, 1, "W", "西"), (1, 1, "C", "中央"), (2, 1, "E", "东"),
            (0, 2, "SW", "西南"), (1, 2, "S", "南"), (2, 2, "SE", "东南"),
        };
        foreach (var (x, y, direction, localized) in directions)
            notes.notes.Add(new JournalMapNote { ZoneX = x, ZoneY = y, ZoneZ = 10,
                Text = "{{Y|" + (chinese ? localized + "地标" : direction + " landmark") + "}}" });
        const string ruins = "19th Shamish", ruinsZh = "第19号沙米什";
        const string lair = "{{M|Beelyo-d ， legendary 那夫塔里猎手}}的巢穴";
        const string lairZh = "{{M|传奇那夫塔里猎手「岩赞·英」}}的巢穴";
        var places = new Dictionary<string, (string Category, string Raw, string Display)>
        {
            ["N"] = ("Settlements", "Enrsizor", "恩尔西佐尔"),
            ["NE"] = ("Settlements", "Tall Eddy Orchard", "高涡果园"),
            ["W"] = ("Settlements", "Rund, goatfolk village", "伦德（羊民村落）"),
            ["E"] = ("Ruins", ruins, ruinsZh),
            ["SW"] = ("Historic Sites", "Astrolabe of Shamish", "沙米什星盘"),
            ["S"] = ("Named Locations", "Enrsizor", "恩尔西佐尔"),
            ["SE"] = ("Lairs", lair, lairZh),
        };
        for (int i = 0; i < directions.Length; i++)
        {
            string key = directions[i].Item3;
            if (!places.TryGetValue(key, out var place))
                continue;
            var note = notes.notes[i];
            note.Category = place.Category;
            note.ID = "destination-test-" + key;
            note.Text = place.Raw;
        }
        notes.notes.Add(new JournalMapNote { ZoneX = 1, ZoneY = 1, ZoneZ = 12, Text = "Underground fixture" });

        var before = XRLCore.Core;
        var fixture = new Harmony("qud.zh.movement-archive-descent-fixture");
        void Capture(Type host, string target, string prefix)
            => fixture.Patch(AccessTools.DeclaredMethod(host, target), prefix: new HarmonyMethod(typeof(QuestPreviewProbe), prefix));
        try
        {
            XRLCore.Core = core;
            foreach (var (key, place) in places)
                PlaceText.RememberNote("destination-test-" + key, place.Raw, place.Display);
            Capture(typeof(Popup), nameof(Popup.PickOption), nameof(CaptureDescentMenu));
            Capture(typeof(ZoneManager), nameof(ZoneManager.GetLandingLocation), nameof(UseDescentLanding));
            foreach (int x in new[] { 1, 2 })
            {
                descentLanding = new Point3D(x, 1, 10);
                descentMenu = default;
                player.PullDown(AllowAlternate: true);
                string Direction(string english, string localized) => chinese ? "（" + localized + "）" : " (" + english + ")";
                string Note(string english, string localized) => places.TryGetValue(english, out var place)
                    ? chinese && place.Category != "Named Locations" ? place.Display : place.Raw
                    : "{{Y|" + (chinese ? localized + "地标" : english + " landmark") + "}}";
                var landing = directions.Single(row => row.Item1 == x && row.Item2 == 1);
                var expected = new List<string>
                {
                    (chinese ? "当前位置" : "Current location") + Direction("NW", "西北"),
                    (x == 1 ? (chinese ? "中心" : "Center") : (chinese ? "抵达地点" : "Arrival location"))
                        + (chinese ? "，" : ", ") + Note(landing.Item3, landing.Item4) + Direction(landing.Item3, landing.Item4),
                };
                foreach (var (noteX, noteY, direction, localized) in directions)
                    if (noteX != x || noteY != 1)
                        expected.Add(Note(direction, localized) + Direction(direction, localized));
                // Popups keep their diagnostic marker, while compact option labels drop embedded markers.
                Check(descentMenu.Title == (chinese ? "选择目的地" + StatusMark : "Select a destination")
                    && descentMenu.Options != null && descentMenu.Options.Select(NativeParameterReplacers.StripRoundMarks).SequenceEqual(expected)
                    && descentMenu.Hotkeys.SequenceEqual("abcdefghij") && descentMenu.Escape && player.CurrentCell == cell,
                    "The original descent menu lost its option order, colors, hotkeys, or cancel behavior: "
                        + string.Join(" / ", descentMenu.Options ?? Array.Empty<string>()));
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            XRLCore.Core = before;
            descentMenu = default;
        }
    }
}
