using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Qud.API;
using XRL;
using XRL.Collections;
using XRL.Language;
using XRL.UI;
using XRL.World;
using XRL.World.Effects;
using XRL.World.Parts;

internal static partial class QuestPreviewProbe
{
    private const string CaravanSource = "A {{w|dromad}} caravan";
    private const string CaravanDisplay = "一支{{w|卓玛德}}商队";
    private const string MaqqomSource = "The Palladium Reef was once called Maqqom Yd, the Place outside Itself.";
    private const string MaqqomDisplay = "钯礁旧称马克库姆·伊德，意为「自身之外的所在」。";

    private static void VerifyJournalNoteDisplays(bool chinese, string workshop, XRLGame game)
    {
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        var render = AccessTools.TypeByName(ns + "JournalRecordText");
        if (render == null)
            return;
        void Bindings(Type owner, string name, string patch, string boundary, int count)
        {
            var target = AccessTools.Method(owner, name);
            var adapter = AccessTools.Method(AccessTools.TypeByName(ns + patch), boundary);
            Check(PatchProcessor.GetCurrentInstructions(target).Count(site => site.Calls(adapter)) == count,
                "Journal boundary did not bind: " + owner.Name + "." + name);
        }
        Bindings(typeof(DromadCaravan), nameof(DromadCaravan.Render), "CaravanDiscoveryPatch", "Notice", 2);
        Bindings(typeof(JournalObservation), nameof(JournalObservation.Reveal), "ObservationRevealPatch", "Render", 1);
        Bindings(typeof(ChavvahSystem), nameof(ChavvahSystem.Reveal), "ChavvahDiscoveryPatch", "Render", 1);

        var notesByZone = AccessTools.Field(typeof(JournalAPI), "_mapNotesByZone");
        var oldZones = notesByZone.GetValue(null);
        var oldIndex = JournalAPI.NotesByID;
        var oldMapList = JournalAPI.MapNotes;
        var oldObservationList = JournalAPI.Observations;
        var oldManager = game.ZoneManager;
        try
        {
            JournalAPI.MapNotes = new List<JournalMapNote>();
            JournalAPI.Observations = new List<JournalObservation>();
            JournalAPI.NotesByID = new StringMap<IBaseJournalEntry>();
            notesByZone.SetValue(null, null);
            game.ZoneManager = new ZoneManager();
            WithWorkshopStatusStrings(chinese, workshop, () =>
            {
                VerifyStockJournalTabs(chinese, game);
                VerifyStockObservations(chinese, game.TimeTicks);
                VerifyStockCaravan(chinese);
                VerifyStockChavvah(chinese);
            });
        }
        finally
        {
            notesByZone.SetValue(null, oldZones);
            JournalAPI.NotesByID = oldIndex;
            JournalAPI.MapNotes = oldMapList;
            JournalAPI.Observations = oldObservationList;
            game.ZoneManager = oldManager;
        }
        System.Console.WriteLine("Journal notes: seven tab identities, stock observations, caravan create and reveal, Chavvah flags and notices.");
    }

    private static void VerifyStockJournalTabs(bool chinese, XRLGame game)
    {
        const string state = "SultanTerm";
        bool hadTerm = game.StringGameState.TryGetValue(state, out string previous);
        try
        {
            game.RemoveStringGameState(state);
            var tabs = new[]
            {
                (JournalScreen.STR_LOCATIONS, "Locations", "地点"),
                (JournalScreen.STR_OBSERVATIONS, "Gossip and Lore", "传闻与见闻"),
                (JournalScreen.STR_SULTANS, "Sultan Histories", "苏丹史"),
                (JournalScreen.STR_VILLAGES, "Village Histories", "村庄史"),
                (JournalScreen.STR_CHRONOLOGY, "Chronology", "时间线"),
                (JournalScreen.STR_GENERAL, "General Notes", "一般笔记"),
                (JournalScreen.STR_RECIPES, "Recipes", "食谱"),
            };
            foreach (var (identity, english, display) in tabs)
                Check(identity == english && JournalScreen.GetTabDisplayName(identity) == (chinese ? display : english),
                    "Journal tab changed its identity or display: " + english);
            var terms = new[]
            {
                ("freeholder", "Freeholder Histories", "自由民史"),
                ("Resheph", "Resheph Histories", "瑞舍夫史"),
                ("mod fixture", "Mod fixture Histories", "Mod fixture Histories"),
                ("sultan", "Sultan Histories", "苏丹史"),
            };
            foreach (var (term, english, display) in terms)
            {
                game.SetStringGameState(state, term);
                Check(JournalScreen.GetTabDisplayName(JournalScreen.STR_SULTANS) == (chinese ? display : english)
                    && JournalScreen.GetSultansDisplayName() == english && HistoryAPI.GetSultanTerm() == term,
                    "Journal tab changed the stored history term or its display: " + term);
            }
            Check(JournalScreen.GetTabDisplayName("Other tab") == "Other tab", "An unrelated tab was translated.");
        }
        finally
        {
            if (hadTerm)
                game.SetStringGameState(state, previous);
            else
                game.RemoveStringGameState(state);
        }
    }

    private static void VerifyStockObservations(bool chinese, long now)
    {
        JournalAPI.InitializeObservations();
        JournalAPI.InitializeObservations();
        var salum = JournalAPI.GetObservation("QudSalum");
        var reef = JournalAPI.GetObservation("MaqqomYd");
        Check(JournalAPI.Observations.Count == 3 && JournalAPI.GetObservation("BrightsheolDream") != null
            && salum.Text == (chinese ? "卡德曾被称为萨卢姆。" : "Qud was once called Salum.")
            && salum.Rumor && !salum.Revealed && reef.Text == MaqqomSource && !reef.Revealed
            && reef.Tradable && reef.Time == now && reef.Category == "general" && reef.Attributes.SequenceEqual(new[] { "old" }),
            "The original observation identity, date, resource or deduplication changed.");
        string translated = chinese ? MaqqomDisplay : MaqqomSource;
        reef.AppendHistory("fixture source");
        Check(reef.GetShortText() == translated && reef.GetShareText() == translated
            && reef.GetDisplayText() == translated + (chinese ? StatusMark : "") + "\nfixture source",
            "The observation list or trade description lost its identity or history.");

        placeOutput.Clear();
        reef.Reveal("fixture");
        reef.Reveal("again");
        Check(reef.Revealed && reef.LearnedFrom == "fixture" && placeOutput.Count == 1
            && placeOutput[0].Text.StartsWith("{{W|" + translated + "}}\n\n")
            && (chinese ? placeOutput[0].Text.Contains("{{W|传闻与见闻}}") && placeOutput[0].Text.EndsWith(StatusMark)
                : placeOutput[0].Text.Contains("You note this piece of information")),
            "Wrong observation reveal state, text or repeat behavior.");
        var other = new JournalObservation { Text = MaqqomSource, ID = "mod-fixture", RevealText = "fixture override" };
        placeOutput.Clear();
        other.Reveal();
        Check(other.GetShortText() == MaqqomSource && placeOutput.Single().Text.StartsWith("{{W|fixture override}}"),
            "An unrelated observation or custom reveal text was translated as Maqqom.");
    }

    private static void VerifyStockCaravan(bool chinese)
    {
        const string id = "JoppaWorld.6.7.1.1.10";
        const string hiddenId = "JoppaWorld.6.8.1.1.10";
        string spotted = chinese ? "你看到了一支{{w|卓玛德}}商队。" + StatusMark : "You spot a {{w|dromad}} caravan.";
        DromadCaravan Create(string zone)
        {
            var owner = new GameObject();
            GC.SuppressFinalize(owner);
            owner.SetBlueprint(new GameObjectBlueprint { Name = "Caravan fixture" });
            var location = new Zone(2, 2) { ZoneID = zone };
            owner.Physics = new Physics { ParentObject = owner, _CurrentCell = location.GetCell(0, 0) };
            return new DromadCaravan { ParentObject = owner };
        }

        placeOutput.Clear();
        var caravan = Create(id);
        caravan.Render(new RenderEvent());
        caravan.Render(new RenderEvent());
        var note = JournalAPI.GetMapNote("DromadMerchant_" + id);
        Check(note?.Text == CaravanSource && note.ZoneID == id && note.Revealed && note.Tradable
            && note.Category == "Merchants" && note.Attributes.SequenceEqual(new[] { "dromad", "merchant" })
            && placeOutput.Count == 2 && placeOutput[0].Text == spotted
            && placeOutput[1].Text.IndexOf(chinese ? CaravanDisplay : CaravanSource, StringComparison.OrdinalIgnoreCase) >= 0,
            "The original caravan notice order, category, mark or reveal changed: " + string.Join(" / ", placeOutput.Select(row => row.Text)));
        Check(JournalAPI.GetMapNotesForZone(id).Count == 1, "Caravan was added twice or outside the stock map index.");

        var displayCache = AccessTools.Field(typeof(JournalMapNote), "_displayText");
        string cache = CaravanSource + "\n{{Y|Direction fixture}}";
        displayCache.SetValue(note, cache);
        Check(note.GetDisplayText() == (chinese ? CaravanDisplay + StatusMark : CaravanSource) + "\n{{Y|Direction fixture}}"
            && note.GetShortText() == (chinese ? CaravanDisplay : CaravanSource)
            && note.GetShareText() == (chinese ? CaravanDisplay + "的位置" + StatusMark : "The location of a {{w|dromad}} caravan")
            && (string)displayCache.GetValue(note) == cache, "The caravan view or share text mutated the stock display cache.");
        var named = new JournalMapNote { Text = CaravanSource, ZoneID = id, ID = note.ID, Category = "Named Locations" };
        displayCache.SetValue(named, named.Text);
        Check(named.GetDisplayText() == CaravanSource && named.GetShortText() == CaravanSource,
            "A user-written location name was translated.");

        string secret = "DromadMerchant_" + hiddenId;
        JournalAPI.AddMapNote(hiddenId, CaravanSource, "Merchants", new[] { "dromad", "merchant" }, secret);
        var hidden = JournalAPI.GetMapNote(secret);
        placeOutput.Clear();
        Create(hiddenId).Render(new RenderEvent());
        Check(hidden.Revealed && ReferenceEquals(JournalAPI.GetMapNote(secret), hidden) && placeOutput.Count == 2
            && placeOutput[0].Text == spotted, "An existing hidden caravan was recreated or emitted the wrong messages.");
    }

    private static void VerifyStockChavvah(bool chinese)
    {
        const string trunk = "JoppaWorld.8.9.1.1.10";
        const string source = "The roaming keter of Chavvah, Tree of Life";
        const string display = "漫游的生命之树查瓦的凯特";
        var system = new ChavvahSystem { TrunkID = trunk };
        placeOutput.Clear();
        lastPopup = null;
        var logger = UnityEngine.Debug.unityLogger;
        var originalHandler = logger.logHandler;
        var expectedEnglishError = new ChavvahFallbackLogHandler(originalHandler);
        try
        {
            if (!chinese)
                logger.logHandler = expectedEnglishError;
            Check(system.Reveal(Attune: false), "The stock discovery failed to reveal a new tree.");
        }
        finally
        {
            logger.logHandler = originalHandler;
        }
        var mark = JournalAPI.GetMapNote("$chavvahcrown");
        Check(mark?.ZoneID == trunk && mark.Text == (chinese ? display : source) && mark.Revealed && !mark.Tracked
            && mark.Category == "Oddities" && !mark.Tradable && placeOutput.Count == 2 && placeOutput[0].Channel == "popup"
            && placeOutput[1].Channel == "journal" && (chinese ? lastPopup == "你发现了" + display + "！" + StatusMark
                : expectedEnglishError.MissingNoteCount == 1 && lastPopup == "You discover =note.text|initLowerIfArticle=!"),
            "The original discovery lost its title, order or flags: " + lastPopup);
        placeOutput.Clear();
        Check(system.Reveal(Attune: true) && system.Attuned && mark.Tracked && placeOutput.Count == 1
            && placeOutput[0].Channel == "popup" && (chinese ? lastPopup.Contains("鸣响之石") : lastPopup.Contains("chiming rock"))
            && !system.Reveal() && placeOutput.Count == 1, "Chavvah attunement changed its stored note or replayed a notice.");
    }

    private sealed class ChavvahFallbackLogHandler(UnityEngine.ILogHandler original) : UnityEngine.ILogHandler
    {
        internal int MissingNoteCount { get; private set; }

        public void LogFormat(UnityEngine.LogType level, UnityEngine.Object context, string format, params object[] args)
        {
            if (level == UnityEngine.LogType.Error && string.Format(format, args) == "ERROR  - No variable replacer by key 'note.text' found.")
                MissingNoteCount++;
            else
                original.LogFormat(level, context, format, args);
        }

        public void LogException(Exception exception, UnityEngine.Object context) => original.LogException(exception, context);
    }
}
