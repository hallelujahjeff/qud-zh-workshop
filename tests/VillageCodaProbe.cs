using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using HistoryKit;
using Qud.API;
using XRL;
using XRL.Annals;
using XRL.Collections;
using XRL.Core;
using XRL.Language;
using XRL.Rules;
using XRL.UI;
using XRL.World;
using XRL.World.Anatomy;
using XRL.World.Conversations;
using XRL.World.Parts;
using XRL.World.ZoneBuilders;
using EndGame = XRL.World.Conversations.Parts.EndGame;
using Strings = XRL.Language.Strings;

internal static partial class QuestPreviewProbe
{
    private static readonly List<string> codaWorshipSpice = new();

    private static bool DrawCodaWorshipSpice(HistoricEvent __instance, string s, ref string __result)
    {
        if (__instance is not CodaWorships)
            return true;
        codaWorshipSpice.Add(s);
        __result = s == "<spice.commonPhrases.profanity.!random> toward " ? "profanity toward " : "wisdom";
        return false;
    }

    private static void VerifyCodaWorshipsArchive(bool chinese, string catalog)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        var locale = Blank<ModInfo>();
        locale.ID = ScopedStringLoadPatch.ModId;
        var fixture = new Harmony("qudzh.verify.coda-worship-spice");
        var prior = (Stat.Rnd, Stat.Rnd4);
        try
        {
            fixture.Patch(AccessTools.DeclaredMethod(typeof(HistoricEvent), nameof(HistoricEvent.ExpandString), new[] { typeof(string) }),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(DrawCodaWorshipSpice)));
            WithProbeStringLayer(chinese, () => new[] { standalone, catalog }, () =>
            {
                Stat.Rnd = new Random(21);
                Stat.Rnd4 = new Random(34);
                var history = new History(0, new Random(55));
                string sultanName = chinese ? "{{R|苏丹}}" : "{{R|Sultan}}";
                string villageName = chinese ? "{{C|麦田村}}" : "{{C|Wheat Village}}";
                string objectName = chinese ? "{{Y|太阳}}" : "{{Y|Sun}}";
                var sultan = history.CreateEntity("CodaSultan", 0);
                sultan.ApplyEvent(new SetEntityProperties(new Dictionary<string, string> { ["name"] = sultanName },
                    new Dictionary<string, string>()));
                var village = history.CreateEntity("fixture-coda-worship", 0);
                village.ApplyEvent(new SetEntityProperties(new Dictionary<string, string> { ["name"] = villageName,
                    ["defaultSacredThing"] = objectName }, new Dictionary<string, string>()));
                var record = new CodaWorships();
                codaWorshipSpice.Clear();
                village.ApplyEvent(record, 0);
                string expected = chinese
                    ? villageName + "的居民透过" + objectName + "，体会到" + sultanName + "的智慧。" + StatusMark
                    : "The wisdom of " + sultanName + " was revealed to the people of " + villageName + " through " + objectName + ".";
                string raw = "profanity toward " + sultanName;
                var consumer = AccessTools.DeclaredMethod(typeof(VillageCoda), nameof(VillageCoda.GenerateVillageEntity));
                var resolver = AccessTools.DeclaredMethod(typeof(CodaProverbArchivePatch), nameof(CodaProverbArchivePatch.Profane));
                Check(codaWorshipSpice.SequenceEqual(new[] { "<spice.commonPhrases.profanity.!random> toward ",
                    "<spice.instancesOf.divineFeeling.!random>" }) && record.GetListProperties("sacredThings").Single() == sultanName
                    && record.GetListProperties("profaneThings").Single() == raw
                    && record.GetListProperties("Gospels").Single() == expected + "|" + record.id
                    && CodaProverbArchivePatch.Profane(raw, record) == (chinese ? "对" + sultanName + "的亵渎" + StatusMark : raw)
                    && CodaProverbArchivePatch.Profane("different custom entry", record) == "different custom entry"
                    && PatchProcessor.GetCurrentInstructions(consumer).Count(op => op.Calls(resolver)) == 1,
                    "The Coda worship event lost the original draws, history ID, raw sacred/profane values or their display.");
            }, locale, standaloneOnly: true);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            (Stat.Rnd, Stat.Rnd4) = prior;
            codaWorshipSpice.Clear();
        }
        Console.WriteLine("Coda worship archive: original gospel and proverb slots, random draws, event ID, markup and fallback.");
    }

    private static void VerifyCodaMechanicalGolemArchive(bool chinese, string catalog)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        var locale = Blank<ModInfo>();
        locale.ID = ScopedStringLoadPatch.ModId;
        var generator = AccessTools.DeclaredMethod(typeof(VillageCoda), nameof(VillageCoda.GenerateMechanicalGolem));
        var remember = AccessTools.DeclaredMethod(typeof(CodaMechanicalGolemArchivePatch), nameof(CodaMechanicalGolemArchivePatch.Remember));
        Check(PatchProcessor.GetCurrentInstructions(generator).Count(op => op.Calls(remember)) == 1,
            "The original mechanical golem generator did not preserve its selected body blueprint.");
        var factoryField = AccessTools.Field(typeof(GameObjectFactory), "_Factory");
        object previous = factoryField.GetValue(null);
        var factory = Blank<GameObjectFactory>();
        var body = new GameObjectBlueprint { Name = "Baboon Hero 1" };
        factory.Blueprints = new Dictionary<string, GameObjectBlueprint> { [body.Name] = body };
        try
        {
            factoryField.SetValue(null, factory);
            WithProbeStringLayer(chinese, () => new[] { standalone, catalog }, () =>
            {
                var create = AccessTools.DeclaredMethod(typeof(EndGame), nameof(EndGame.CreatePlayer));
                var show = AccessTools.DeclaredMethod(typeof(CodaPlayerShortDescriptionArchivePatch), nameof(CodaPlayerShortDescriptionArchivePatch.Present));
                Check(PatchProcessor.GetCurrentInstructions(create).Count(op => op.Calls(show)) == 1,
                    "The original non-ruined Coda player did not bind its native short description.");
                const string playerRaw = "It's you.";
                string shortDescription = CodaPlayerShortDescriptionArchivePatch.Present(playerRaw);
                Check((chinese ? shortDescription == Strings._S("Chargen GameBoot Player Short Description", playerRaw)
                        && shortDescription.Contains("你") : shortDescription == playerRaw)
                    && CodaPlayerShortDescriptionArchivePatch.Present("An authored description.") == "An authored description.",
                    "The Coda player description lost its native translation or authored fallback.");
                Console.WriteLine("Coda player archive: original non-ruined description, native translation and English fallback.");
                const string raw = "mechanical baboon hero";
                var golem = CookbookObject("Mechanical Golem", raw);
                golem.Render.Tile = "native tile";
                CodaMechanicalGolemArchivePatch.Remember(golem, body);
                var display = new GetDisplayNameEvent { Object = golem, Visible = true, AsIfKnown = true };
                var builder = display.DB;
                builder.Object = golem;
                builder.AddBase(raw);
                string shown = display.ProcessFor(golem);
                Check((chinese ? NativeParameterReplacers.StripRoundMarks(shown) == "机械狒狒英雄" : shown == raw)
                    && golem.Render.DisplayName == raw && golem.Render.Tile == "native tile"
                    && golem.GetStringProperty("QudL10nCodaGolemBlueprint") == body.Name,
                    "The golem display lost the selected body, raw name, or native tile.");
                display.ForSort = true;
                Check(display.ProcessFor(golem) == raw && builder.ToString() == raw,
                    "The localized golem display changed the original sort name or undecorated builder output.");
                display.ForSort = false;
                factory.Blueprints.Remove(body.Name);
                Check(display.ProcessFor(golem) == raw, "A missing golem body blueprint acquired a translated name.");
                factory.Blueprints.Add(body.Name, body);

                const string custom = "{{C|custom golem name}}";
                golem.Render.DisplayName = custom;
                builder.Clear();
                builder.AddBase(custom);
                Check(display.ProcessFor(golem) == custom, "A custom golem name was replaced.");
            }, locale, standaloneOnly: true);
        }
        finally
        {
            factoryField.SetValue(null, previous);
        }
        Console.WriteLine("Coda mechanical golem archive: original producer, selected blueprint, raw name, tile and authored fallback.");
    }

    private static (string Title, string Text, bool PreviouslyRevealed) villageBookView;
    private static (string Text, string Color, string Detail) villageTattooView;
    private static readonly List<string> villageNoticeViews = new();

    private static bool VillageBookFixture(ref GameObject __result)
    {
        __result = new GameObject { Render = new Render { DisplayName = "book fixture" } };
        GC.SuppressFinalize(__result);
        __result.SetBlueprint(new GameObjectBlueprint { Name = "Book" });
        return false;
    }

    private static bool PreacherBookFixture(string Blueprint, ref GameObject __result)
        => Blueprint != "Book" || VillageBookFixture(ref __result);

    private static void RecordVillageBook(string text, string title, string sound, Action<int> onShow, Action<int> afterShow)
    {
        Check(sound == "Sounds/Interact/sfx_interact_book_read" && onShow == null && afterShow == null,
            "Opening the village book changed the original viewer options.");
        villageBookView = (title, text, JournalAPI.VillageNotes.Any(note => note.Revealed));
    }

    private static Tattoos.ApplyResult RecordVillageTattoo(GameObject subject, bool tattoo, bool engrave, string text, string color, string detail)
    {
        Check(tattoo && engrave, "The original village tattoo options changed.");
        villageTattooView = (text, color, detail);
        return Tattoos.ApplyResult.Tattooable;
    }

    private static IEnumerable<CodeInstruction> CaptureVillageBookView(IEnumerable<CodeInstruction> instructions)
        => instructions.MethodReplacer(AccessTools.DeclaredMethod(typeof(BookUI), nameof(BookUI.ShowBook),
                new[] { typeof(string), typeof(string), typeof(string), typeof(Action<int>), typeof(Action<int>) }),
            EndingFixture(nameof(RecordVillageBook)));

    private static IEnumerable<CodeInstruction> CaptureVillageTattoo(IEnumerable<CodeInstruction> instructions)
        => instructions.MethodReplacer(AccessTools.DeclaredMethod(typeof(Tattoos), nameof(Tattoos.ApplyTattoo),
                new[] { typeof(GameObject), typeof(bool), typeof(bool), typeof(string), typeof(string), typeof(string) }),
            EndingFixture(nameof(RecordVillageTattoo)));

    private static void RecordVillageNotice(string message, string sound) => villageNoticeViews.Add(message);

    private static IEnumerable<CodeInstruction> CaptureVillageNotice(IEnumerable<CodeInstruction> instructions)
        => instructions.MethodReplacer(AccessTools.DeclaredMethod(typeof(IBaseJournalEntry), nameof(IBaseJournalEntry.DisplayMessage)),
            EndingFixture(nameof(RecordVillageNotice)));

    private static void VerifyVillageBooksAndInscriptions(bool chinese, XRLGame game)
    {
        var priorHistory = game.sultanHistory;
        var priorState = game.StringGameState;
        var priorNotes = JournalAPI.VillageNotes;
        var fixture = new Harmony("qud.zh.probe.village.books");
        void Prefix(MethodInfo original, string handler) => fixture.Patch(original, prefix: new HarmonyMethod(EndingFixture(handler)));
        void Capture(MethodBase original, string handler)
            => fixture.Patch(original, transpiler: new HarmonyMethod(EndingFixture(handler)) { priority = Priority.Last });
        try
        {
            var history = game.sultanHistory = new History(0, new Random(41));
            const string villageName = "Old Branch";
            var entity = history.CreateEntity("village-book-probe", 0);
            entity.ApplyEvent(new XRL.Annals.SetEntityProperties(new Dictionary<string, string> { ["name"] = villageName }, new Dictionary<string, string>()));
            var historic = history.events.Last();
            var perspective = new HistoricPerspective { mainColor = "G", supportColor = "Y" };
            historic.perspectives = new Dictionary<string, HistoricPerspective> { [entity.id] = perspective };
            var snapshot = entity.GetCurrentSnapshot();
            game.StringGameState = new Dictionary<string, string> { ["QudL10n.RightPanel.PresentedPlace." + villageName] = "故枝" + StatusMark };
            string first = chinese ? "{{C|先民建起了茅屋。}}村民在屋旁种下了树。" : "The settlers planted a tree beside the hut.";
            string second = chinese ? "第二年，村民在树下相聚。" : "They gathered under the tree the following year.";
            var firstNote = new JournalVillageNote { ID = "BookFirst", VillageID = entity.id, Text = first + "|751", EventID = historic.id, History = "" };
            var secondNote = new JournalVillageNote { ID = "BookSecond", VillageID = entity.id, Text = second + "|752", EventID = historic.id, History = "" };
            JournalAPI.VillageNotes = new List<JournalVillageNote> { firstNote, secondNote };
            var village = new VillageBase { villageName = villageName, villageEntity = entity, villageSnapshot = snapshot };
            var coda = new VillageCodaBase { villageName = villageName, villageEntity = entity, villageSnapshot = snapshot };
            Prefix(AccessTools.DeclaredMethod(typeof(VillageBase), nameof(VillageBase.getAVillageBook)), nameof(VillageBookFixture));
            Prefix(AccessTools.DeclaredMethod(typeof(VillageCodaBase), nameof(VillageCodaBase.getAVillageBook)), nameof(VillageBookFixture));
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Create), new[] { typeof(string) }), nameof(PreacherBookFixture));
            Capture(AccessTools.DeclaredMethod(typeof(VillageHistoryBook), nameof(VillageHistoryBook.HandleEvent), new[] { typeof(InventoryActionEvent) }),
                nameof(CaptureVillageBookView));
            Capture(AccessTools.DeclaredMethod(typeof(JournalVillageNote), nameof(JournalVillageNote.Reveal)), nameof(CaptureVillageNotice));

            var founder = CookbookObject("Founder fixture", chinese ? "乌兰" : "Ulan");
            foreach (string title in new[] { "King", "Queen" })
            {
                string source = title + " =founder.name= I";
                string shown = Strings._T("HistoricEvent NewGovernment founderName", source).SetArgument("founder", founder).ToString();
                Check(shown == (chinese ? "乌兰一世" + (title == "King" ? "国王" : "女王") : title + " Ulan I"),
                    "Wrong founder from the original title template: " + shown);
            }
            string historicItem = chinese ? "古老的石匣" : "the ancient stone chest";
            entity.ApplyEvent(new XRL.Annals.SetEntityProperties(new Dictionary<string, string>
            {
                ["signatureHistoricObjectType"] = "Book", ["signatureHistoricObjectName"] = historicItem,
            }, null));
            village.villageSnapshot = coda.villageSnapshot = entity.GetCurrentSnapshot();
            village.generateSignatureItems();
            coda.generateSignatureItems();
            Check(village.signatureHistoricObjectInstance.Render.DisplayName == historicItem
                && coda.signatureHistoricObjectInstance.Render.DisplayName == historicItem
                && village.villageSnapshot.GetProperty("signatureHistoricObjectType") == "Book",
                "The two original village builders did not preserve the snapshot item name and blueprint.");

            foreach (var (books, collection, ending) in new[] { (village.generateHistoryBooks(), village.generatePreacherBook(), false),
                (coda.generateHistoryBooks(), coda.generatePreacherBook(), true) })
            {
                Check(books.Count == 2, "The original village note count no longer matches the number of volumes.");
                for (int i = 0; i < books.Count; i++)
                {
                    var item = books[i];
                    var value = item.GetPart<VillageHistoryBook>();
                    var journal = JournalAPI.VillageNotes[i];
                    string roman = i == 0 ? "I" : "II";
                    string title = chinese ? "《故枝村史》卷 " + roman + StatusMark : "History of Old Branch, Vol. " + roman;
                    Check(value.Title == title && item.Render.DisplayName == title && item.Render.ColorString == "&G"
                        && item.Render.DetailColor == "Y" && value.Events == journal.ID && value.Text.Contains(journal.GetShortText()),
                        "A generated village volume changed title, color, story or identity: " + value.Title + " / " + value.Text);
                    Check(chinese ? value.Text.Contains("{{w|书里记着故枝村的一桩往事。}}") && !value.Text.Contains("Old Branch")
                        : value.Text == "{{w|This book recounts a tale from the history of the village Old Branch.}}\n\n" + journal.GetShortText(),
                        "The generated volume used the wrong preface or English fallback: " + value.Text);
                }
                var combined = collection.GetPart<VillageHistoryBook>();
                string heading = chinese ? "《故枝村史》" + StatusMark : "History of Old Branch";
                Check(combined.Title == heading && collection.Render.DisplayName == heading && combined.Events == "BookFirst,BookSecond"
                    && combined.Text.Contains(first) && combined.Text.IndexOf(second, StringComparison.Ordinal) > combined.Text.IndexOf(first, StringComparison.Ordinal)
                    && (chinese ? combined.Text.Contains("{{w|这里记着故枝村的往事。}}") && !combined.Text.Contains("|751") && !combined.Text.Contains("|752")
                        : combined.Text.Contains(firstNote.Text) && combined.Text.Contains(secondNote.Text)),
                    "The preacher collection changed the original order, IDs or embedded text: " + combined.Text);
                if (ending)
                    Check(combined.Text.Contains("\n\n" + Environment.NewLine), "The Coda preacher book lost its original paragraph break.");

                firstNote.Revealed = secondNote.Revealed = false;
                Check(!combined.GetHasBeenRead(), "The original unread flag was set by generating the book.");
                combined.HandleEvent(new InventoryActionEvent { Actor = game.Player.Body, Item = collection, Command = "Read" });
                Check(villageBookView == (combined.Title, combined.Text, false) && firstNote.Revealed && secondNote.Revealed && combined.GetHasBeenRead(),
                    "Original reading did not open the same title and body before revealing both note IDs.");
            }
            foreach (var (title, translated) in new[] { ("History of Old Branch, Vol. XII", "《故枝村史》卷 XII" + StatusMark),
                ("History of Old Branch", "《故枝村史》" + StatusMark), ("Personal journal", "Personal journal") })
            {
                bool originalPreface = title != "Personal journal";
                var bookItem = CookbookObject("Book", title);
                const string story = "An earlier chronicle.";
                string body = originalPreface
                    ? "{{w|This book recounts a tale from the history of the village Old Branch.}}\n\n" + story
                    : "{{w|My own account.}}\n\n" + story;
                var book = bookItem.AddPart(new VillageHistoryBook(title, body, firstNote.ID) { ParentObject = bookItem }, DoRegistration: false);
                firstNote.Revealed = secondNote.Revealed = false;
                book.HandleEvent(new InventoryActionEvent { Actor = game.Player.Body, Item = bookItem, Command = "Read" });
                string shown = chinese ? translated : title;
                string shownBody = chinese && originalPreface
                    ? "{{w|书里记着故枝村的一桩往事。}}\n\n" + story + StatusMark : body;
                Check(villageBookView == (shown, shownBody, false) && firstNote.Revealed && !secondNote.Revealed
                    && book.Title == title && book.Text == body && bookItem.GetDisplayName(AsIfKnown: true, BaseOnly: true) == shown,
                    "A cached original book changed its title identity, body, or read order: " + title + " / " + villageBookView);
            }
            const string oldNoteText = "In the mystic air of Jeweled Dusk, a circle of farmers clasped hands and sheathed a vinereaper in the moistened soil. From then on, the villagers of Joppa were known as the people of the vine.";
            var joppaNote = new JournalVillageNote { ID = "JoppaSecret1", VillageID = entity.id,
                Text = oldNoteText + "|987", EventID = historic.id, History = "" };
            JournalAPI.VillageNotes.Add(joppaNote);
            firstNote.Revealed = secondNote.Revealed = false;
            var cachedItem = CookbookObject("Book", "History of Old Branch");
            string cachedBody = "{{w|This book recounts a tale from the history of the village Old Branch.}}\n\n" + oldNoteText;
            var cached = cachedItem.AddPart(new VillageHistoryBook(cachedItem.Render.DisplayName, cachedBody, joppaNote.ID)
                { ParentObject = cachedItem }, DoRegistration: false);
            cached.HandleEvent(new InventoryActionEvent { Actor = game.Player.Body, Item = cachedItem, Command = "Read" });
            string shownNote = NativeParameterReplacers.StripRoundMarks(joppaNote.GetShortText());
            Check(cached.Text == cachedBody && joppaNote.Text == oldNoteText + "|987"
                && joppaNote.Revealed && !firstNote.Revealed && !secondNote.Revealed
                && !villageBookView.PreviouslyRevealed
                && villageBookView.Text == (chinese ? "{{w|书里记着故枝村的一桩往事。}}\n\n" + shownNote + StatusMark : cachedBody)
                && (!chinese || shownNote.Contains("藤蔓之民", StringComparison.Ordinal)),
                "The archived book body lost its linked note, stored text, or reveal order.");
            JournalAPI.VillageNotes.Remove(joppaNote);
            Console.WriteLine("Archived village book bodies: linked notes, native preface, authored text, read order and stored English.");

            var route = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.VillageStoryDisplayPatch");
            var findClosure = AccessTools.DeclaredMethod(route, "StoryDecorator");
            foreach (var builder in new object[] { village, coda })
            {
                var callback = (MethodInfo)findClosure.Invoke(null, new[] { builder.GetType() });
                Capture(callback, nameof(CaptureVillageTattoo));
                var closure = Activator.CreateInstance(callback.DeclaringType, nonPublic: true);
                foreach (var (field, value) in new (string, object)[] { ("<>4__this", builder), ("objectMarkingStyle", "tattoo"),
                    ("perspective", perspective), ("story", firstNote) })
                    AccessTools.DeclaredField(callback.DeclaringType, field).SetValue(closure, value);
                GameObject subject = null;
                VillageBookFixture(ref subject);
                villageTattooView = default;
                callback.Invoke(closure, new[] { subject });
                var reveal = subject.GetPart<VillageStoryReveal>();
                string rawTattoo = CodaTattooArchivePatch.Raw(villageName, firstNote.Text.Split('|')[0]);
                string expectedTattoo = chinese && builder is VillageBase
                    ? "{{M|故枝}}村往事中的一幕{{C|：" + first + "}}" + StatusMark : rawTattoo;
                Check(villageTattooView == (expectedTattoo, "&G", "Y")
                    && reveal.secretId == firstNote.ID && reveal.eventText == first && reveal.style == "tattoo", "The tattoo lost its body, colors or reveal ID: " + villageTattooView);
                if (builder is VillageCodaBase)
                    VerifyCodaTattooDescription(chinese, subject, rawTattoo, villageName, first, firstNote);
                villageTattooView = default;
                callback.Invoke(closure, new[] { subject });
                Check(villageTattooView == default && subject.GetPart<VillageStoryReveal>() == reveal, "Existing tattoos received a duplicate story.");
            }

            foreach (var (style, zh, en) in new[] { ("painting", "彩绘：", "Painted:"), ("engraving", "镌刻：", "Engraved:"),
                ("monument", "这座纪念物", "This object is a monument"), ("light-pattern", "全息：", "Holographic:"), ("tattoo", "", "") })
            {
                var reveal = new VillageStoryReveal(firstNote, style);
                var standard = new GetShortDescriptionEvent();
                var unknown = new GetUnknownShortDescriptionEvent();
                reveal.HandleEvent(standard);
                reveal.HandleEvent(unknown);
                string display = standard.Postfix.ToString();
                Check(display == unknown.Postfix.ToString() && (style == "tattoo" ? display == "" :
                    display.Contains(chinese ? zh : en) && display.Contains(chinese ? "{{M|故枝}}" : "{{M|Old Branch}}") && display.Contains(first)
                    && display.Contains(StatusMark) == chinese), "The original look paths lost a village inscription style: " + display);
                if (style is "painting" or "engraving")
                {
                    var name = new GetDisplayNameEvent();
                    reveal.HandleEvent(name);
                    string adjective = style == "painting" ? (chinese ? "{{painted|彩绘的}}" : "{{painted|painted}}")
                        : chinese ? "{{engraved|镌刻过的}}" : "{{engraved|engraved}}";
                    Check(name.DB.ContainsKey(adjective), "The original display name did not use its existing style XML: " + adjective);
                }
            }
            var discovery = new VillageStoryReveal(firstNote, "engraving");
            firstNote.Revealed = false;
            villageNoticeViews.Clear();
            discovery.FireEvent(Event.New("AfterLookedAt"));
            Check(discovery.bLookedAt && firstNote.Revealed && firstNote.Text == first + "|751", "The inscription changed note discovery or its stored source.");
            Check(villageNoticeViews.Count == 1 && villageNoticeViews[0].Contains(chinese ? "你把这条信息记在日志" : "You note this piece of information")
                && villageNoticeViews[0].Contains(chinese ? "故枝" : "Old Branch"),
                "Unexpected village discovery notice: " + string.Join(" / ", villageNoticeViews));
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            game.sultanHistory = priorHistory;
            game.StringGameState = priorState;
            JournalAPI.VillageNotes = priorNotes;
            villageNoticeViews.Clear();
        }
        Console.WriteLine("Village books and inscriptions: stock volumes and collections, read order, both tattoo closures and all look styles passed.");
    }

    private static void VerifyCodaTattooDescription(bool chinese, GameObject subject, string raw, string villageName,
        string story, JournalVillageNote note)
    {
        Check(subject.GetStringProperty(CodaTattooArchivePatch.VillageKey + raw) == villageName
            && subject.GetStringProperty(CodaTattooArchivePatch.StoryKey + raw) == note.Text.Split('|')[0]
            && subject.GetStringProperty(CodaTattooArchivePatch.VillageIdKey + raw) == note.VillageID,
            "Coda's successful tattoo did not retain its native village, story, and provenance.");
        subject.GenderName = "neuter";
        subject.PronounSetName = "";
        subject.Render.ParentObject = subject;
        var body = subject.AddPart(new Body { ParentObject = subject }, DoRegistration: false);
        var limb = body._Body = new BodyPart("Arm", "arm", "arm", body) { _ID = 118 };
        var tattoos = subject.AddPart(new Tattoos { ParentObject = subject }, DoRegistration: false);
        const string custom = "{{R|authored ivy}}";
        Check(tattoos.AddTattoo(limb, raw) && tattoos.AddTattoo(limb, custom), "The native tattoo fixture could not save both descriptions.");
        var stored = tattoos.Descriptions[limb.ID];
        List<string> presented = CodaTattooArchivePatch.Present(stored, tattoos);
        string projected = chinese ? "村庄{{M|故枝}}的一段历史{{C|：" + story + "}}" : raw;
        string shown = tattoos.GetTattoosDescription();
        Check(presented.SequenceEqual(new[] { projected, custom }) && stored.SequenceEqual(new[] { raw, custom })
            && shown.Contains(chinese ? "村庄{{M|故枝}}的一段历史" : raw)
            && shown.Contains(custom) && note.Text == story + "|751",
            "The native tattoo display lost its story, color, stored text or authored neighbour: " + shown);
        string language = LanguageLoader.ActiveLanguage;
        try
        {
            Options.Bag.SetValue("Language", "en", false);
            Check(ReferenceEquals(stored, CodaTattooArchivePatch.Present(stored, tattoos)),
                "Switching to English used the Chinese tattoo projection.");
        }
        finally
        {
            Options.Bag.SetValue("Language", language, false);
        }
        Console.WriteLine("Coda village tattoos: raw saved story and village identity, native localized display, markup and English fallback.");
    }

    private static void VerifyEskhindSonnet(bool chinese, XRLGame game, string catalog)
    {
        const string scope = "QudL10n.HistoricalText.EskhindSonnet.Pair.";
        const string seed = "RandomSeed:EskhindSonnetBook";
        var priorState = game.ObjectGameState;
        var priorSeeds = game.IntGameState;
        try
        {
            game.ObjectGameState = new Dictionary<string, object>();
            game.IntGameState = new Dictionary<string, int> { [seed] = 1729 };
            var sonnet = new EskhindSonnetBook();
            var first = sonnet.GetContents().Single();
            var stored = sonnet.pages.Single();
            int advancedSeed = game.IntGameState[seed];
            Check(advancedSeed == new Random(1729).Next() && first.Title == sonnet.GetTitle()
                && first.Format == "Auto" && first.Margins == "1,2,2,2" && stored.Text.Count(ch => ch == '\n') == 17,
                "The sonnet changed its source seed, title, line breaks or margins.");
            Check(chinese ? HasChinese(first.Text) && !Regex.IsMatch(first.Text, @"[A-Za-z]{2,}|=")
                && first.Text.EndsWith(StatusMark + "\n") && !ReferenceEquals(first, stored)
                : first.Text.Contains("When ") && ReferenceEquals(first, stored), "The stock sonnet did not render in the active language: " + first.Text);
            Check(sonnet.GetContents().Single().Text == first.Text && game.IntGameState[seed] == advancedSeed,
                "Reading the same sonnet drew another poem.");
            if (!chinese)
            {
                stored.Text = "A custom poem.";
                Check(ReferenceEquals(sonnet.GetContents().Single(), stored), "An English custom poem was rewritten.");
                Console.WriteLine("Eskhind sonnet [en]: native seeded poem, original cached rhyme pairs, title and custom fallback.");
                return;
            }
            var entries = XElement.Load(catalog).Elements("string").Where(row => ((string)row.Attribute("Context"))?.StartsWith(scope) == true)
                .GroupBy(row => (string)row.Attribute("Context")).ToDictionary(g => g.Key, g => g.ToList());
            var slots = new[] { (0, 2), (1, 3), (5, 7), (6, 8), (10, 12), (11, 13), (15, 16) };
            string[] raw = Enumerable.Repeat("", 18).ToArray();
            string[] expected = Enumerable.Repeat("", 18).ToArray();
            for (int i = 0; i < slots.Length; i++)
            {
                var row = entries[scope + i].Where(node => !HasChinese((string)node.Attribute("ID"))).ElementAt(i == 1 ? 1 : 0);
                var original = ((string)row.Attribute("ID")).Split('\n');
                var reviewed = ((string)row.Attribute("Value")).Split('\n');
                var (a, b) = slots[i];
                (raw[a], raw[b]) = (original[0], original[1]);
                (expected[a], expected[b]) = (reviewed[1], reviewed[2]);
            }
            stored.Text = string.Join("\n", raw);
            stored.Title = "{{W|a crumpled sheet of paper}}";
            var replayed = sonnet.GetContents().Single();
            Check(replayed.Text == string.Join("\n", expected, 0, 17) + StatusMark + "\n" && replayed.Title == first.Title
                && stored.Text == string.Join("\n", raw) && game.IntGameState[seed] == advancedSeed,
                "The saved poem chose different rhymes or changed game state.");
            stored.Text = "A custom poem.";
            Check(ReferenceEquals(sonnet.GetContents().Single(), stored), "A custom poem was rewritten.");
            Console.WriteLine("Eskhind sonnet [zh]: native seeded poem, same cached rhyme pairs, independent title and custom fallback.");
        }
        finally { (game.ObjectGameState, game.IntGameState) = (priorState, priorSeeds); }
    }

    private static void VerifyHistoricItemSource(bool chinese)
    {
        string item = chinese ? "石匣" : "the stone chest";
        string historicItem = Strings._T("HistoricEntity BecomesKnownFor historic item name", "=spice:villages.SignatureHistoricObject.!random=")
            .AddSpiceHistory(new History(0, new Random(32))).SetArgument("var", item).ToString();
        Check(historicItem.Contains(item) && (!chinese || HasChinese(historicItem)) && !historicItem.Contains("=")
            && !historicItem.Contains("<undefined"), "The historic item template lost its stock item slot: " + historicItem);
    }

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
        VerifyVillageStoryReturnChoice(chinese, catalog);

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
            string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
            if (File.Exists(standalone))
            {
                const string pool = "{{emote|*beep boop*}}~{{emote|*boop beep*}}~{{emote|*beep boop beep*}}~{{emote|*boop beep boop*}}";
                const string context = "QudL10n.DialogueFaction.SavedSimpleGreeting";
                var locale = Blank<ModInfo>();
                locale.ID = ScopedStringLoadPatch.ModId;
                WithProbeStringLayer(chinese, () => new[] { standalone, catalog }, () =>
                {
                    var seen = new HashSet<string>();
                    for (int seed = 0; seed < 256 && seen.Count < 4; seed++)
                    {
                        Stat.Rand = new Random(seed);
                        string selected = pool.GetRandomSubstring('~', Trim: true);
                        int next = Stat.Rand.Next();
                        string expected = selected;
                        if (chinese)
                        {
                            Check(ScopedStringLoadPatch.TryGet(context, pool + "\n" + selected, out string translated),
                                "A stock robot greeting was absent from the standalone source.");
                            expected = NativeParameterReplacers.StripRoundMarks(translated);
                        }
                        Check(Prepare(new Node(), pool, seed) == expected && Stat.Rand.Next() == next,
                            "The stored greeting changed its chosen slot, color or original random draw.");
                        seen.Add(selected);
                    }
                    const string fragment = "{{emote|*beep boop*}}";
                    const string authored = "{{emote|*fixture cadence*}}";
                    Check(seen.Count == 4 && GeneratedVillageSpeechPatch.SavedGreeting(fragment, fragment) == fragment
                        && Prepare(new Node(), authored) == authored,
                        "An unknown greeting pool used a known fragment's translation.");
                }, locale, standaloneOnly: true);
                Console.WriteLine("Archived prepared greetings: full native pool identity, four selected robot emotes and unchanged draw order.");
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

    private static void VerifyVillageStoryReturnChoice(bool chinese, string catalog)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        const string raw = "I have more to ask.";
        const string question = "Fixture {{W|question}}";
        const string answer = "Fixture {{C|answer}}";
        var mod = Blank<ModInfo>();
        mod.ID = ScopedStringLoadPatch.ModId;
        WithProbeStringLayer(chinese, () => new[] { standalone }, () =>
        {
            var speaker = CookbookObject("Fixture village story speaker", "storyteller");
            var conversation = new ConversationXMLBlueprint { Name = "Conversation", ID = "FixtureVillageStory" };
            var start = ConversationsAPI.AddStart(conversation, "Fixture greeting");
            speaker.AddPart(new ConversationScript { ParentObject = speaker, Blueprint = conversation }, DoRegistration: false);
            var result = ConversationsAPI.addSimpleRootInformationOption(speaker, question, answer);
            var inquiry = start.Children.Single(node => node.Name == "Choice");
            var reply = conversation.Children.Single(node => node.Name == "Node");
            var back = reply.Children.Single(node => node.Name == "Choice");
            string TextOf(ConversationXMLBlueprint node) => node.Children.Single(child => child.Name == "Text").Text;
            string expected = raw;
            if (chinese)
                Check(ScopedStringLoadPatch.TryGet("QudL10n.DialogueFaction.Actions", raw, out expected)
                    && NativeParameterReplacers.StripRoundMarks(expected) == "我还有问题想请教。",
                    "The standalone resource did not contain the reviewed question choice.");
            Check(ReferenceEquals(result, conversation) && TextOf(inquiry) == question && inquiry["Target"] == reply.CardinalID
                && TextOf(reply) == answer && back["Target"] == "Start" && TextOf(back) == expected,
                "The village information option changed the original question, answer, return target or label: " + TextOf(back));
        }, mod, standaloneOnly: true);
        Console.WriteLine("Village information choice: original question and reply graph, Start return target, and bilingual choice label.");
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
