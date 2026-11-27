using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using ConsoleLib.Console;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using Qud.API;
using Qud.UI;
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

    private static void VerifyJournalNoteDisplays(bool chinese, string workshop, string catalog, XRLGame game, string directory)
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
            var mod = Blank<ModInfo>();
            mod.ID = ScopedStringLoadPatch.ModId;
            WithProbeStringLayer(chinese, () => new[] { Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml") }, () =>
            {
                VerifyStockJournalTabs(chinese, game);
                VerifyStockObservations(chinese, game.TimeTicks, directory);
                VerifyStockCaravan(chinese, directory);
            }, mod, standaloneOnly: true);
            WithWorkshopStatusStrings(chinese, workshop, () =>
            {
                VerifyClassicJournalControls(chinese, game.Player.Body);
            });
            WithProbeStringLayer(chinese, () => new[] { Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml"), catalog }, () =>
            {
                VerifyStockChavvah(chinese);
                VerifyArchivedJournalGrouping(chinese, game, directory);
            }, mod, standaloneOnly: true);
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
        System.Console.WriteLine("Standalone journal tabs: stock filter keys, seven translated captions, dynamic history terms, and observation reveal.");
    }

    private static IEnumerable<CodeInstruction> JournalGroupSlice(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var categories = AccessTools.DeclaredField(typeof(JournalStatusScreen), "categories");
        var lines = AccessTools.DeclaredField(typeof(JournalStatusScreen), "lineData");
        var count = AccessTools.PropertyGetter(typeof(List<JournalLineData>), nameof(List<JournalLineData>.Count));
        int start = code.FindIndex(op => op.LoadsField(categories)) - 1;
        int end = code.FindIndex(start + 1, op => op.Calls(count) && code[code.IndexOf(op) - 1].LoadsField(lines)) - 2;
        Check(start >= 0 && end > start && code[start].IsLdarg(0) && code[end].IsLdarg(0), "The stock journal grouping fixture lost its original block.");
        var ret = new CodeInstruction(OpCodes.Ret).MoveLabelsFrom(code[end]);
        return code.Skip(start).Take(end - start).Append(ret);
    }

    private static void VerifyArchivedJournalGrouping(bool chinese, XRLGame game, string directory)
    {
        var target = AccessTools.DeclaredMethod(typeof(JournalStatusScreen), nameof(JournalStatusScreen.UpdateViewFromData));
        var adapter = AccessTools.DeclaredMethod(typeof(ModernHistoricJournal), nameof(ModernHistoricJournal.Remember));
        Check(PatchProcessor.GetCurrentInstructions(target).Count(op => op.Calls(adapter)) == 1,
            "The original journal section lost the localized heading binding.");
        var fixture = new Harmony("qudzh.verify.journal.group");
        fixture.Patch(target, transpiler: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(JournalGroupSlice)) { priority = Priority.Last });
        var prior = game.sultanHistory;
        using var receipt = new StreamWriter(Path.Combine(directory, "harmony-archived-journal-groups-" + (chinese ? "zh" : "en") + ".jsonl"));
        try
        {
            game.sultanHistory = new HistoryKit.History(0, new Random(120));
            foreach (var (test, tab, key, entry, translated) in new (string, string, string, IBaseJournalEntry, string)[] {
                ("sultan", JournalScreen.STR_SULTANS, "Unknown", new JournalSultanNote { SultanID = "group-fixture-missing-sultan" }, "{{W|未知苏丹的历史}}"),
                ("village", JournalScreen.STR_VILLAGES, "Unknown", new JournalVillageNote { VillageID = "group-fixture-missing-village" }, "未知"),
                ("location", JournalScreen.STR_LOCATIONS, "Unknown", new JournalMapNote(), "未知"),
                ("observation", JournalScreen.STR_OBSERVATIONS, "Unknown", new JournalObservation(), "未知"),
                ("explicit-unknown", JournalScreen.STR_LOCATIONS, "Unknown", new JournalMapNote { Category = "Unknown" }, "未知"),
                ("authored", JournalScreen.STR_LOCATIONS, "Custom heading", new JournalMapNote { Category = "Custom heading" }, "Custom heading"),
                ("dimensions", JournalScreen.STR_LOCATIONS, "Dimensions", new JournalMapNote { Category = "Dimensions" }, "维度"),
            })
            {
                bool sultan = tab == JournalScreen.STR_SULTANS;
                var screen = Blank<JournalStatusScreen>();
                screen.categoryInfos = new List<JournalStatusScreen.CategoryInfo> { new JournalStatusScreen.CategoryInfo { Name = tab, UsesCategories = true, UsesSultans = sultan } };
                screen.sultanStatuePeriod = new List<int> { 1 };
                screen.categoryCollapsed = new Dictionary<string, bool>();
                var source = new JournalLineData { entry = entry, sultanPeriod = 5 };
                var used = new List<string>();
                var rows = new List<JournalLineData>();
                var raw = new List<JournalLineData>();
                void Set(string name, object value) => AccessTools.DeclaredField(typeof(JournalStatusScreen), name).SetValue(screen, value);
                Set("usedCategories", used);
                Set("lineData", rows);
                Set("rawLineData", raw);
                Set("categories", new Dictionary<string, List<JournalLineData>> { [key] = new List<JournalLineData> { source } });
                screen.UpdateViewFromData();
                var heading = raw.Single();
                string displayed = ModernHistoricJournal.Title(heading);
                string expected = chinese ? translated : sultan ? "{{W|HISTORY OF UNKNOWN}}" : key;
                Check(NativeParameterReplacers.StripRoundMarks(displayed) == expected && used.SequenceEqual(new[] { key }) && rows[0] == heading
                    && heading.category && heading.sultanPeriod == source.sultanPeriod && heading.categoryExpanded == !sultan
                    && (sultan ? rows.Count == 1 : rows.Count == 2 && rows[1] == source && source.categoryName == key && source.categoryOffset == 1),
                    "The original journal group changed its visible title, source, or folding: " + test + " / " + displayed);
                receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { test, key, shown = displayed }));
                heading.free();
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            game.sultanHistory = prior;
        }
        Console.WriteLine("Archived journal groups: original section assembly, missing Sultan and village, locations and observations, and authored headings.");
    }

    private sealed class JournalControlsFixture
    {
        internal string View = "Journal";
        internal ControlManager.InputDeviceType Device;
        internal readonly Queue<Keys> Keys = new();
        internal readonly List<string> Writes = new();
        internal readonly List<(string Text, int Limit)> Prompts = new();
        internal readonly List<string> Confirmations = new();
        internal readonly List<(string Text, string Mural, string Gospel)> Records = new();
        internal string Entry;
        internal int Pushes, Pops;
    }

    private static JournalControlsFixture journalControls;

    private static bool JournalControlsPush(string NewView)
    {
        Check(NewView == journalControls.View, "The classic screen view identity changed.");
        journalControls.Pushes++;
        return false;
    }
    private static bool JournalControlsPop() { journalControls.Pops++; return false; }
    private static bool JournalControlsInput(ref Keys __result)
    {
        Check(journalControls.Keys.Count > 0, "The journal did not take its original exit.");
        __result = journalControls.Keys.Dequeue();
        return false;
    }
    private static bool JournalControlsDevice(ref ControlManager.InputDeviceType __result) { __result = journalControls.Device; return false; }
    private static bool JournalControlsBinding(string id, ref string __result)
    {
        __result = id switch {
            "Page Left" => "LB", "Page Right" => "RB", "Cancel" => "ESC", "CmdInsert" => "Ins",
            "CmdDelete" => "Back", "V Positive" => "N", _ => id,
        };
        return false;
    }
    private static bool JournalControlsWrite(ScreenBuffer __instance, string s, ref ScreenBuffer __result)
    {
        journalControls.Writes.Add(s);
        __result = __instance;
        return false;
    }
    private static bool JournalControlsAsk(string Message, int MaxLength, ref string __result)
    {
        journalControls.Prompts.Add((Message, MaxLength));
        __result = journalControls.Entry;
        return false;
    }
    private static bool JournalControlsDecline(string Message, ref DialogResult __result)
    {
        journalControls.Confirmations.Add(Message);
        __result = DialogResult.No;
        return false;
    }
    private static bool JournalNamingDomain(ref string __result) { __result = "glass"; return false; }
    private static bool JournalNamingPronouns(ref IPronounProvider __result)
    {
        __result = new PronounSet(_Subjective: "you", _Objective: "you", _PossessiveAdjective: "your");
        return false;
    }
    private static bool JournalNamingLandmark(ref JournalMapNote __result)
    {
        __result = new JournalMapNote { Category = "Settlements", Text = "Joppa" };
        return false;
    }
    private static bool JournalNamingRecord(string text, string muralText, string gospelText, string category,
        MuralCategory muralCategory, MuralWeight muralWeight, long time, bool revealed)
    {
        Check(category == "general" && muralCategory == MuralCategory.DoesBureaucracy && muralWeight == MuralWeight.Low
            && time == -1 && revealed, "Location naming changed the original record metadata.");
        journalControls.Records.Add((text, muralText, gospelText));
        return false;
    }

    private static void VerifyClassicJournalControls(bool chinese, GameObject player)
    {
        var screen = AccessTools.DeclaredMethod(typeof(JournalScreen), nameof(JournalScreen.Show));
        var insert = AccessTools.DeclaredMethod(typeof(JournalScreen), nameof(JournalScreen.HandleInsert));
        var delete = AccessTools.DeclaredMethod(typeof(JournalScreen), nameof(JournalScreen.HandleDelete));
        int Sites(MethodBase method, Type owner, string member)
            => PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(AccessTools.DeclaredMethod(owner, member)));
        var patch = typeof(ClassicJournalDisplayPatch);
        Check(Sites(screen, patch, "Fixed") == 4 && Sites(screen, patch, "Button") == 3
            && Sites(screen, patch, "Controls") == 2 && Sites(screen, patch, "Naming") == 2 && Sites(screen, patch, "Renamed") == 1,
            "Classic journal bindings are incomplete.");
        Check(Sites(screen, patch, "NamedRecord") == 1 && Sites(screen, patch, "RenamedRecord") == 1
            && Sites(screen, patch, "LocationMural") == 2 && Sites(screen, patch, "LocationGospel") == 2
            && Sites(screen, patch, "Landmark") == 2
            && Sites(screen, typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment)) == 2,
            "Location chronicles did not keep both original record calls.");
        var screenCode = PatchProcessor.GetCurrentInstructions(screen);
        var mapNote = AccessTools.DeclaredMethod(typeof(JournalAPI), nameof(JournalAPI.AddMapNote),
            new[] { typeof(string), typeof(string), typeof(string), typeof(string[]), typeof(string),
                typeof(bool), typeof(bool), typeof(long), typeof(bool) });
        int mapSite = screenCode.FindIndex(op => op.Calls(mapNote));
        Check(mapSite >= 8 && screenCode.Count(op => op.Calls(mapNote)) == 1
            && screenCode[mapSite - 8].LoadsConstant("Named Locations")
            && screenCode[mapSite - 5].opcode == OpCodes.Ldc_I4_1
            && screenCode[mapSite - 4].opcode == OpCodes.Ldc_I4_1
            && screenCode[mapSite - 1].opcode == OpCodes.Ldc_I4_0,
            "Journal naming lost its original revealed, non-silent map note.");
        Console.WriteLine("Named location archive: original journal naming route adds its revealed, non-silent note.");
        Check(Sites(insert, patch, "Fixed") == 1 && Sites(delete, patch, "Fixed") == 3
            && Sites(delete, typeof(RecipeLessonPatch), "Forget") == 1,
            "Journal editing lost a regular or recipe confirmation.");
        string Choose(string zh, string en) => chinese ? zh : en;
        const string name = "{{C|Grey Hill}}";
        const string renamed = "{{Y|River's End}}";
        string[] oldParts = { "You stop calling this location '", name, "' and start calling it '", renamed, "'." };
        Check(ClassicJournalDisplayPatch.Naming(ClassicJournalDisplayPatch.NamedPrefix, renamed, "'.")
                == Choose("你把这处地点命名为「" + renamed + "」。" + StatusMark, "You start calling this location '" + renamed + "'.")
            && ClassicJournalDisplayPatch.Renamed(oldParts)
                == Choose("你把这处地点的名字从「" + name + "」改成了「" + renamed + "」。" + StatusMark, string.Concat(oldParts)),
            "Naming notifications lost the custom name, punctuation or color.");

        var old = (GameManager.Instance, Popup._TextConsole, TextConsole.ScrapBuffer, player.Physics, JournalAPI.GeneralNotes);
        var zone = new Zone(1, 1) { ZoneID = "JoppaWorld.3.3.1.1.10" };
        var fixture = new Harmony("qud.zh.classic-journal-fixture");
        void Bind(MethodBase method, string prefix) => fixture.Patch(method, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), prefix));
        try
        {
            GameManager.Instance = Blank<GameManager>();
            Popup._TextConsole = Blank<TextConsole>();
            TextConsole.ScrapBuffer = ScreenBuffer.create(80, 25);
            player.Physics = new Physics { ParentObject = player, _CurrentCell = zone.GetCell(0, 0) };
            JournalAPI.GeneralNotes = new List<JournalGeneralNote>();
            zone.BaseDisplayName = name;
            Bind(AccessTools.Method(typeof(GameManager), nameof(GameManager.PushGameView)), nameof(JournalControlsPush));
            Bind(AccessTools.Method(typeof(GameManager), nameof(GameManager.PopGameView)), nameof(JournalControlsPop));
            Bind(AccessTools.Method(typeof(Keyboard), nameof(Keyboard.getvk)), nameof(JournalControlsInput));
            Bind(AccessTools.PropertyGetter(typeof(ControlManager), nameof(ControlManager.activeControllerType)), nameof(JournalControlsDevice));
            Bind(AccessTools.Method(typeof(ControlManager), nameof(ControlManager.getCommandInputDescription)), nameof(JournalControlsBinding));
            Bind(AccessTools.Method(typeof(TextConsole), nameof(TextConsole.DrawBuffer)), nameof(SkipConsumedUi));
            Bind(AccessTools.Method(typeof(ScreenBuffer), nameof(ScreenBuffer.Write),
                new[] { typeof(string), typeof(bool), typeof(bool), typeof(bool), typeof(List<string>), typeof(int) }), nameof(JournalControlsWrite));
            Bind(AccessTools.Method(typeof(Popup), nameof(Popup.AskString)), nameof(JournalControlsAsk));
            Bind(AccessTools.Method(typeof(Popup), nameof(Popup.ShowYesNo)), nameof(JournalControlsDecline));
            Bind(AccessTools.Method(typeof(GameObject), nameof(GameObject.GetMythicDomain)), nameof(JournalNamingDomain));
            Bind(AccessTools.Method(typeof(GameObject), nameof(GameObject.GetPronounProvider)), nameof(JournalNamingPronouns));
            Bind(AccessTools.Method(typeof(JournalAPI), nameof(JournalAPI.GetLandmarkNearest)), nameof(JournalNamingLandmark));
            Bind(AccessTools.Method(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment)), nameof(JournalNamingRecord));
            foreach (bool gamepad in new[] { false, true })
            {
                journalControls = new JournalControlsFixture { Device = gamepad ? ControlManager.InputDeviceType.Gamepad : ControlManager.InputDeviceType.Keyboard };
                zone.NamedByPlayer = gamepad;
                journalControls.Keys.Enqueue(Keys.N);
                journalControls.Keys.Enqueue(Keys.NumPad4);
                journalControls.Keys.Enqueue(Keys.NumPad7);
                Check(new JournalScreen().Show(player) == ScreenReturn.Previous && journalControls.Pushes == 1 && journalControls.Pops == 1
                    && journalControls.Keys.Count == 0 && zone.BaseDisplayName == name,
                    "Journal navigation or cancellation changed the original screen result or saved name.");
                string left = gamepad ? "LB" : "7";
                string right = gamepad ? "RB" : "9";
                string deleteKey = gamepad ? "Back" : "del";
                var expected = new[] {
                    Choose("[ {{W|日志}} ]", "[ {{W|Journal}} ]"),
                    Choose($"< {{{{W|{left}}}}} 任务 | 工艺 {{{{W|{right}}}}} >", $"< {{{{W|{left}}}}} Quests | Tinkering {{{{W|{right}}}}} >"),
                    Choose(" {{W|ESC}} 退出 ", " {{W|ESC}} to exit "),
                    Choose(" {{W|Ins}} 添加 {{W|Back}} 删除 ", " {{W|Ins}} Add {{W|Back}} - Delete "),
                    Choose("{{W|N}} 重命名地点", "{{W|N}} - Rename Location"),
                    Choose($" {{{{W|{deleteKey}}}}} 删除 ", $" {{{{W|{deleteKey}}}}} - Delete "),
                };
                Check(expected.All(journalControls.Writes.Contains), "The journal omitted a label or lost a key: "
                    + string.Join(" / ", expected.Except(journalControls.Writes)));
                string prompt = gamepad ? Choose("请输入「" + name + "」的新名称。" + StatusMark, "Enter a new name for " + name + ".")
                    : Choose("请为此地点输入一个名称。" + StatusMark, ClassicJournalDisplayPatch.NewName);
                Check(journalControls.Prompts.SequenceEqual(new[] { (prompt, 40) }), "The original journal naming prompt or field limit changed.");
            }

            const string authored = "{{C|Red Rock}}";
            zone.NamedByPlayer = false;
            zone.NameContext = "Red Rock";
            foreach (bool alreadyNamed in new[] { false, true })
            {
                journalControls = new JournalControlsFixture { Device = ControlManager.InputDeviceType.Keyboard,
                    Entry = alreadyNamed ? renamed : authored };
                journalControls.Keys.Enqueue(Keys.N);
                journalControls.Keys.Enqueue(Keys.NumPad7);
                if (alreadyNamed)
                    zone.DisplayName = authored;
                lastPopup = null;
                var result = new JournalScreen().Show(player);
                string notification = alreadyNamed
                    ? Choose("你把这处地点的名字从「" + authored + "」改成了「" + renamed + "」。" + StatusMark,
                        "You stop calling this location '" + authored + "' and start calling it '" + renamed + "'.")
                    : Choose("你把这处地点命名为「" + authored + "」。" + StatusMark, "You start calling this location '" + authored + "'.");
                Check(result == ScreenReturn.Previous && zone.NamedByPlayer && zone.HasProperName
                    && zone.BaseDisplayName == journalControls.Entry && lastPopupLogged && lastPopup == notification
                    && journalControls.Records.Count == 1, "Naming changed the original result, record or zone update: "
                    + $"{alreadyNamed}, {result}, {zone.NamedByPlayer}, {zone.HasProperName}, {zone.BaseDisplayName}, "
                    + $"{lastPopup}, {journalControls.Records.Count}.");
                var record = journalControls.Records.Single();
                string expected = alreadyNamed
                    ? Choose("你不再称一处地点为「" + authored + "」，改称它为「" + renamed + "」。" + StatusMark,
                        "You stopped calling a location '" + authored + "' and start calling it '" + renamed + "'.")
                    : Choose("你开始称一处地点为「" + authored + "」。" + StatusMark, "You started calling a location '" + authored + "'.");
                string oldPlace = alreadyNamed ? authored : Choose("红岩郊外", "the outskirts of Red Rock");
                Check(record.Text == expected && record.Mural.Contains(oldPlace) && record.Mural.Contains(Calendar.GetMonth())
                    && record.Mural.Contains(Calendar.GetYear().ToString()) && record.Mural.Contains("=name=")
                    && record.Gospel.Contains(oldPlace) && record.Gospel.Contains(Choose("乔帕", "Joppa"))
                    && record.Gospel.Contains("=year=") && record.Gospel.Contains("=name=")
                    && record.Gospel.Contains("<spice.elements.glass.ruinReason>")
                    && record.Mural.Contains(journalControls.Entry) && record.Gospel.Contains(journalControls.Entry),
                    "The location chronicle lost an authored name or the original expansion inputs: " + record);
                if (chinese)
                    Check(!record.Mural.Contains("your ", StringComparison.Ordinal)
                        && record.Mural.EndsWith(StatusMark) && record.Gospel.EndsWith(StatusMark),
                        "The location chronicle retained an English possessive or lost its round markers.");
            }

            journalControls = new JournalControlsFixture { Entry = renamed };
            Check(JournalScreen.HandleInsert(JournalScreen.STR_GENERAL, player) && JournalAPI.GeneralNotes.Single().Text == renamed
                && journalControls.Prompts.SequenceEqual(new[] { (Choose("请输入日志内容" + StatusMark, "Entry text"), int.MaxValue - 1) }),
                "Journal notes changed the original input or insert result.");
            var note = JournalAPI.GeneralNotes.Single();
            Check(!JournalScreen.HandleDelete(JournalScreen.STR_GENERAL, note, player) && JournalAPI.GeneralNotes.Single() == note
                && journalControls.Confirmations.SequenceEqual(new[] { Choose("确定删除这条日志吗？" + StatusMark, ClassicJournalDisplayPatch.DeleteEntry) }),
                "Declining to delete a journal note changed the original entry.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            (GameManager.Instance, Popup._TextConsole, TextConsole.ScrapBuffer, player.Physics, JournalAPI.GeneralNotes) = old;
            journalControls = null;
        }
        System.Console.WriteLine("Classic journal controls, naming and editing verified in " + (chinese ? "zh" : "en") + ".");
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
                ("mod fixture", "Mod fixture Histories", "Mod fixture史" + StatusMark),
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

    private static void VerifyStockObservations(bool chinese, long now, string directory)
    {
        JournalAPI.InitializeObservations();
        JournalAPI.InitializeObservations();
        var salum = JournalAPI.GetObservation("QudSalum");
        var reef = JournalAPI.GetObservation("MaqqomYd");
        var dream = JournalAPI.GetObservation("BrightsheolDream");
        string dreamText = chinese ? "守望者雷恩沃特声称，明暗界是一位住在纺锤顶端的炽天使的梦境。" + StatusMark
            : "The shomer Rainwater claims that Brightsheol is the dream of a seraph who lives atop the Spindle.";
        Check(JournalAPI.Observations.Count == 3 && dream.Text == dreamText && dream.Attributes.SequenceEqual(new[] { "gossip", "old" })
            && salum.Text == (chinese ? "卡德曾被称为萨卢姆。" : "Qud was once called Salum.")
            && salum.Rumor && !salum.Revealed && reef.Text == MaqqomSource && !reef.Revealed
            && reef.Tradable && reef.Time == now && reef.Category == "general" && reef.Attributes.SequenceEqual(new[] { "old" }),
            "The original observation identity, date, resource or deduplication changed.");
        placeOutput.Clear();
        JournalAPI.RevealObservation("QudSalum", onlyIfNotRevealed: true);
        JournalAPI.RevealObservation("QudSalum", onlyIfNotRevealed: true);
        Check(salum.Revealed && JournalAPI.Observations.Count == 3 && placeOutput.Count == 1
            && salum.GetShortText() == salum.Text && placeOutput[0].Text.StartsWith("{{W|" + salum.Text + "}}\n\n"),
            "The native conversation reveal did not consume the seeded Salum observation exactly once.");
        File.WriteAllText(Path.Combine(directory, "harmony-salum-observation-" + (chinese ? "zh" : "en") + ".jsonl"),
            Newtonsoft.Json.JsonConvert.SerializeObject(new
            {
                route = "conversation", text = salum.Text, salum.ID, salum.Revealed, salum.Rumor, count = JournalAPI.Observations.Count,
                shown = placeOutput[0].Text,
            }) + "\n");
        System.Console.WriteLine("Salum observation: three stock entries, the native conversation reveal, untouched identity and one output.");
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

    private static void VerifyStockCaravan(bool chinese, string directory)
    {
        const string id = "JoppaWorld.6.7.1.1.10";
        const string hiddenId = "JoppaWorld.6.8.1.1.10";
        string spotted = chinese ? "你看到了一支{{w|卓玛德}}商队。" + StatusMark : "You spot a {{w|dromad}} caravan.";
        using var receipt = new StreamWriter(Path.Combine(directory, "harmony-caravan-note-" + (chinese ? "zh" : "en") + ".jsonl"));
        void Record(string route, JournalMapNote map)
        {
            receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
            {
                route, raw = map.Text, display = map.GetShortText(), share = map.GetShareText(), map.ZoneID,
                map.ID, map.Category, map.Attributes, map.Revealed, map.Tradable, messages = placeOutput.Select(row => row.Text).ToArray(),
            }));
        }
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
        Record("create", note);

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
        Record("reveal", hidden);
        placeOutput.Clear();
        Create(hiddenId).Render(new RenderEvent());
        Check(placeOutput.Count == 0, "An already revealed caravan emitted a discovery.");
        Record("already", hidden);
        placeOutput.Clear();
        var enslaved = Create("JoppaWorld.6.9.1.1.10");
        enslaved.ParentObject.PartsList.Add(new DomesticatedSlave { ParentObject = enslaved.ParentObject });
        enslaved.Render(new RenderEvent());
        Check(enslaved.Seen && JournalAPI.GetMapNote("DromadMerchant_JoppaWorld.6.9.1.1.10") == null && placeOutput.Count == 0,
            "A non-working caravan exposed a discovery.");
        System.Console.WriteLine("Caravan note: standalone discover and reveal, stock identity, display, share and silent routes.");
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
