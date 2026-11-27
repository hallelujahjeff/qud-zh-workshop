using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using ConsoleLib.Console;
using Genkit;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using HistoryKit;
using Qud.API;
using Qud.UI;
using XRL;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Core;
using XRL.Language;
using XRL.Liquids;
using XRL.Rules;
using XRL.UI;
using XRL.World;
using XRL.World.Effects;
using XRL.World.Parts;
using XRL.World.Quests.GolemQuest;
using XRL.World.Skills;
using XRL.World.Units;

internal static partial class QuestPreviewProbe
{
    private static readonly string[] MarkovDialoguePaths = {
        "Birds.Start.Text", "WaterBirds.Start.Text", "Euclid.Start.Text", "TextPax.Start.Text",
    };
    private static bool expectStockLovesickWarning;
    private static GameObjectBlueprint golemCreatureFallback;
    private static GameObjectBlueprint golemHamsaFallback;
    private static int golemFallbackDraws;

    private static bool PickGolemCreature(ref GameObjectBlueprint __result)
    {
        __result = golemCreatureFallback;
        golemFallbackDraws++;
        return false;
    }

    private static bool PickGolemHamsa(ref GameObjectBlueprint __result)
    {
        __result = golemHamsaFallback;
        golemFallbackDraws++;
        return false;
    }

    private static void VerifyFinishedGolemAndDisguises(bool chinese, string catalog)
    {
        const string scope = "QudL10n.QuestJournal.GolemDescription";
        var templates = XElement.Load(catalog).Elements("string").Where(n => (string)n.Attribute("Context") == scope)
            .Select(n => (string)n.Attribute("ID")).ToArray();
        Check(templates.Length == 2, "Missing a stock golem body description.");

        var factoryField = AccessTools.Field(typeof(GameObjectFactory), "_Factory");
        var skillField = AccessTools.Field(typeof(SkillFactory), "_Factory");
        var liquidField = AccessTools.Field(typeof(LiquidVolume), "_Liquids");
        var disguiseField = AccessTools.Field(typeof(ModDisguise), "DisguiseBlueprints");
        var before = new[] { factoryField.GetValue(null), skillField.GetValue(null), liquidField.GetValue(null), disguiseField.GetValue(null) };
        var game = The.Game;
        var oldPlayer = game.Player;
        var fixture = new Harmony("qud.zh.golem-disguise-fixture");
        var golem = CookbookObject("FixtureGolem", "fixture golem");
        var source = CookbookObject("FixtureSource", "fixture source");
        var description = golem.AddPart(new Description(), DoRegistration: false);
        var armor = CookbookObject("FixtureArmor", "vest");
        var disguise = new ModDisguise(1) { ParentObject = armor };
        var snapjaw = new GameObjectBlueprint { Name = "Snapjaw" };
        var glowfish = new GameObjectBlueprint { Name = "Glowfish" };
        var custom = new GameObjectBlueprint { Name = "FixtureCreature" };
        void Render(GameObjectBlueprint blueprint, string name)
        {
            blueprint.Parts["Render"] = new GamePartBlueprint("Render") {
                Parameters = new Dictionary<string, string> { ["DisplayName"] = name },
            };
            AccessTools.Field(typeof(GameObjectBlueprint), "_Seen").SetValue(blueprint, true);
        }
        Render(snapjaw, "snapjaw");
        Render(glowfish, "glowfish");
        Render(custom, "{{W|opal cat}}");
        string Local(string zh, string en) => chinese ? zh + StatusMark : en;

        try
        {
            var factory = Blank<GameObjectFactory>();
            factory.Blueprints = new Dictionary<string, GameObjectBlueprint> {
                [snapjaw.Name] = snapjaw, [glowfish.Name] = glowfish, [custom.Name] = custom,
            };
            factoryField.SetValue(null, factory);
            var skills = (SkillFactory)Activator.CreateInstance(typeof(SkillFactory), nonPublic: true);
            skills.SkillByClass.Add("Cudgel", new SkillEntry { Class = "Cudgel", Name = "Cudgel", Snippet = "the cudgel" });
            skillField.SetValue(null, skills);
            var gel = Blank<LiquidBlueprint>();
            gel.Name = "Gel";
            gel.DisplayName = "{{Y|gel}}";
            liquidField.SetValue(null, new StringMap<BaseLiquid> { ["gel"] = new BaseLiquid { ID = "gel", Blueprint = gel } });
            source.SetStringProperty("AtzmusSourceBlueprint", snapjaw.Name);
            source.SetStringProperty("AtzmusSourceDisplayName", "snapjaw");
            source.SetStringProperty("AtzmusSourceIndefiniteArticle", "a ");
            source.SetStringProperty("HamsaBlueprint", glowfish.Name);
            source.SetStringProperty("HamsaDisplayName", "glowfish");
            source.SetStringProperty("HamsaIndefiniteArticle", "a ");
            source.SetStringProperty("CatalystLiquid", "gel");
            foreach (string template in templates)
            {
                description._Short = template;
                GolemQuestSelection.ProcessDescription(golem, source);
                string text = description._Short;
                Check(chinese
                    ? text.Contains("灵巧的神态、恬静的姿态与孩童般的好奇") && text.Contains("{{Y|凝胶}}")
                        && text.Contains("咬颚兽") && text.Contains("短棍") && text.Contains("光鱼")
                        && !Regex.IsMatch(text, @"[a-zA-Z]{2,}|=") && text.EndsWith(StatusMark, StringComparison.Ordinal)
                    : text.Contains("artfulness") && text.Contains("{{Y|gel}}") && text.Contains("snapjaw")
                        && text.Contains("the cudgel") && text.Contains("a glowfish")
                        && !text.Contains("=body.features=") && !text.Contains(StatusMark),
                    "Stock finished golem failed saved names, grammar, colors or material substitution: " + text);
            }
            Check(source.GetStringProperty("HamsaDisplayName") == "glowfish"
                && source.GetStringProperty("AtzmusSourceIndefiniteArticle") == "a ",
                "Golem display changed the persisted part information.");

            golemCreatureFallback = custom;
            golemHamsaFallback = glowfish;
            fixture.Patch(AccessTools.Method(typeof(EncountersAPI), nameof(EncountersAPI.GetACreatureBlueprintModel)),
                prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), nameof(PickGolemCreature))));
            fixture.Patch(AccessTools.Method(typeof(EncountersAPI), nameof(EncountersAPI.GetAnItemBlueprintModel)),
                prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), nameof(PickGolemHamsa))));
            golemFallbackDraws = 0;
            golem.SetStringProperty("CatalystLiquid", "gel");
            description._Short = templates.Single(text => text.StartsWith("Scrap metals", StringComparison.Ordinal));
            GolemQuestSelection.ProcessDescription(golem);
            Check(golemFallbackDraws == 2 && description._Short.Contains("{{W|opal cat}}")
                && description._Short.Contains(chinese ? "光鱼" : "a glowfish"),
                "An unconfigured golem lost the original two selection calls, custom name, or color.");

            GameObject player = oldPlayer?.Body ?? golem;
            game.Player = new GamePlayer { _Body = player };
            fixture.Patch(AccessTools.Method(typeof(Popup), nameof(Popup.PickOption)),
                prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), nameof(PickMakerMark))));
            disguiseField.SetValue(null, new List<GameObjectBlueprint> { snapjaw, custom });
            makersMark = default;
            Check(disguise.BeingAppliedBy(armor, player) && disguise.DisguiseBlueprint == custom.Name
                && makersMark.Options.SequenceEqual(new[] { "{{W|opal cat}}", chinese ? "咬颚兽" : "snapjaw" })
                && makersMark.Keys.SequenceEqual(new[] { 'a', 'b' })
                && makersMark.Title == Local("选择要制作的伪装。", "Choose a disguise to make."),
                "Stock disguise picker lost display names, raw sort or selected blueprint: " + string.Join(", ", makersMark.Options));
            makersMark.Choice = -1;
            Check(!disguise.BeingAppliedBy(armor, player) && disguise.DisguiseBlueprint == custom.Name,
                "Cancelling a disguise selection changed the blueprint.");

            disguise.DisguiseBlueprint = snapjaw.Name;
            Check(disguise.GetModificationDisplayName() == Local("伪装成咬颚兽", "a disguise of a snapjaw")
                && disguise.GetInstanceDescription() == Local("伪装：穿戴后，外表看起来像咬颚兽。", "Disguise: This item makes its wearer appear to be a snapjaw."),
                "The stock disguise description or optional appearance did not localize: " + disguise.GetModificationDisplayName()
                    + " / " + disguise.GetInstanceDescription());
            var display = new GetDisplayNameEvent { Object = armor, AsIfKnown = true };
            display.DB.Object = armor;
            disguise.HandleEvent(display);
            string clause = Local("、咬颚兽伪装", "and snapjaw disguise");
            Check(display.DB.TryGetValue(clause, out int order) && order == 580,
                "Disguise name clause or order changed: " + string.Join(", ", display.DB.Keys));
            display.DB = DescriptionBuilder.Create();
            display.ForSort = true;
            disguise.HandleEvent(display);
            Check(display.DB.ContainsKey("and snapjaw disguise"), "Disguise sort used a translated clause.");
            disguise.DisguiseBlueprint = custom.Name;
            if (chinese)
                ScopedStringLoadPatch.Add("QudNativeReview Item Name " + custom.Name, "{{W|opal cat}}", "{{W|蛋白石猫〔本轮〕}}", null);
            display.DB = DescriptionBuilder.Create();
            display.DB.Object = armor;
            display.ForSort = false;
            disguise.HandleEvent(display);
            Check(display.DB.TryGetValue(Local("、{{W|蛋白石猫}}伪装", "and {{W|opal cat}} disguise"), out order) && order == 580,
                "The native review fallback lost the disguise clause order, English or its unmarked color.");
            Console.WriteLine("Archived disguise clause: native reviewed blueprint fallback, unmarked color, raw sort and English.");
            disguise.DisguiseBlueprint = null;
            Check(disguise.GetModificationDisplayName() == Local("伪装", "a disguise")
                && disguise.GetInstanceDescription() == Local("伪装：此物品会改变穿戴者的外观，并提升其与被模仿生物所属派系的声望。",
                    "Disguise: This item changes its wearer's appearance and improves their reputation with the faction of the mimicked creature."),
                "A missing disguise blueprint retained an optional appearance or lost the default rules.");
            display.DB = DescriptionBuilder.Create();
            display.ForSort = false;
            disguise.HandleEvent(display);
            Check(display.DB.TryGetValue(Local("以及伪装", "and disguise"), out order) && order == 580,
                "The disguise clause lost its unnamed variant or original position.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            factoryField.SetValue(null, before[0]);
            skillField.SetValue(null, before[1]);
            liquidField.SetValue(null, before[2]);
            disguiseField.SetValue(null, before[3]);
            game.Player = oldPlayer;
            makersMark = default;
            golemCreatureFallback = golemHamsaFallback = null;
        }
        Console.WriteLine("Finished golem and disguise: stock material names, mark and colors; picker ordering, stored IDs, clauses and English fallback verified.");
    }

    private static void VerifyGolemConstruction(bool chinese, string catalog)
    {
        const string chassisRaw = "antelope chassis";
        const string completion = "With the help of Pax Klanq and the Barathrumites, you constructed =golem.a.name= to climb the Spindle.";
        var body = new GameObject { Render = new Render { DisplayName = chassisRaw }, GenderName = "neuter", PronounSetName = "" };
        GC.SuppressFinalize(body);
        body.SetBlueprint(new GameObjectBlueprint { Name = "Fixture Chassis" });
        Check(body.GetDisplayName(BaseOnly: true) == chassisRaw, "A normal object picked up the golem chassis name.");
        body.SetIntProperty("GolemChassis", 1);
        Check(body.GetDisplayName(BaseOnly: true) == (chinese ? "羚羊魔像躯壳" + StatusMark : chassisRaw)
            && body.GetDisplayName(BaseOnly: true, ForSort: true) == chassisRaw && body.Render.DisplayName == chassisRaw,
            "Golem chassis changed sort identity, persisted name, or display.");
        body.Render.DisplayName = "Custom chassis";
        Check(body.GetDisplayName(BaseOnly: true) == "Custom chassis", "A custom chassis name did not fall back.");

        var catalyst = new GolemCatalystSelection();
        var combined = (GameObjectUnitAggregate)catalyst.YieldEffectsOf("gel").Single();
        var unit = combined.Units.OfType<GameObjectUnitAggregate>().Single();
        const string raw = "+50 to all resists";
        string gel = chinese ? "所有抗性 +50" + StatusMark : raw;
        using var description = XRL.World.Text.TextBuilder.Get();
        catalyst.AppendEffectsOf("gel", description);
        Check(unit.Description == raw && unit.GetDescription(Inscription: true) == gel
            && NativeParameterReplacers.StripRoundMarks(description.ToString()).Contains(NativeParameterReplacers.StripRoundMarks(gel))
            && unit.Units.Count == 4 && unit.Units.OfType<GameObjectAttributeUnit>().Count(attribute => attribute.Value == 50) == 4
            && combined.Units.OfType<GameObjectAttributeUnit>().Single().Value == 3,
            "The actual gel choice or inscription changed its rules or numeric effect.");
        Check(new GameObjectUnitAggregate("Custom effect").GetDescription() == "Custom effect", "An unrelated aggregate was translated.");
        const string cloningRaw = "Two golems, each with one-third HP";
        string cloningDisplay = chinese ? "两个魔像，各有三分之一的生命值" + StatusMark : cloningRaw;
        var cloning = (GameObjectUnitAggregate)catalyst.YieldEffectsOf("cloning").Single();
        var cloningHp = (GameObjectAttributeUnit)cloning.Units[0];
        using var cloningDescription = XRL.World.Text.TextBuilder.Get();
        catalyst.AppendEffectsOf("cloning", cloningDescription);
        Check(cloning.GetDescription() == cloningDisplay && cloning.GetDescription(Inscription: true) == cloningDisplay
            && NativeParameterReplacers.StripRoundMarks(cloningDescription.ToString()).Contains(NativeParameterReplacers.StripRoundMarks(cloningDisplay))
            && cloning.Description == cloningRaw && cloning.Units.Count == 2
            && cloningHp.Attribute == "Hitpoints" && cloningHp.Value == -66 && cloningHp.Percent
            && cloning.Units[1].GetType() == typeof(GameObjectCloneUnit),
            "The original cloning choice or inscription changed its shown result or effect.");
        Check(new GameObjectUnitAggregate(cloningRaw, new GameObjectCloneUnit()).GetDescription() == cloningRaw,
            "An authored aggregate with a different effect was mistaken for the original cloning choice.");
        Console.WriteLine("Golem cloning aggregate archive: original effect choices and inscriptions, exact HP reduction, duplicate and authored fallback.");

        var factoryRecord = AccessTools.Field(typeof(GameObjectFactory), "_Factory");
        var oldFactory = factoryRecord.GetValue(null);
        var factory = Blank<GameObjectFactory>();
        factory.Blueprints = new Dictionary<string, GameObjectBlueprint>();
        factoryRecord.SetValue(null, factory);
        try
        {
            foreach (string skill in new[] { "LongBlades", "mod.weapon_42" })
            {
                var armament = new GameObjectMetachromeUnit { Skill = skill };
                string key = "Metachrome " + skill;
                string expected = chinese ? "[武装生成失败：找不到蓝图「" + key + "」]" + StatusMark
                    : "[GameObjectMetachromeUnit Error: Unknown blueprint '" + key + "']";
                Check(armament.GetDescription() == expected && armament.Skill == skill, "The armament diagnostic lost the original blueprint ID.");
            }
            string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
            if (File.Exists(standalone))
            {
                var mod = Blank<ModInfo>();
                mod.ID = ScopedStringLoadPatch.ModId;
                WithProbeStringLayer(chinese, () => new[] { standalone }, () =>
                {
                    foreach (var (skill, rawName, shownName) in new[] {
                        ("LongBlades", "{{metachrome|metachrome}} long blade", "{{metachrome|幻彩金属}}长刃"),
                        ("mod.weapon_42", "{{W|clockwork cutter}}", "{{W|clockwork cutter}}"),
                    })
                    {
                        string key = "Metachrome " + skill;
                        var blueprint = new GameObjectBlueprint { Name = key };
                        blueprint.Parts["Render"] = new GamePartBlueprint("Render") {
                            Parameters = new Dictionary<string, string> { ["DisplayName"] = rawName },
                        };
                        factory.Blueprints[key] = blueprint;
                        var armament = new GameObjectMetachromeUnit { Skill = skill };
                        string expected = chinese ? "装备了" + shownName : "Equipped with " + Grammar.Pluralize(rawName);
                        Check(armament.GetDescription() == expected && armament.GetDescription(Inscription: true) == expected
                            && armament.Skill == skill && ReferenceEquals(factory.Blueprints[key], blueprint) && blueprint.DisplayName() == rawName,
                            "The armament text changed its equipped blueprint, original name or native color: " + armament.GetDescription());
                    }
                }, mod, standaloneOnly: true);
                Console.WriteLine("Golem armament equipped: original blueprint, native display name and colors, authored item, and English plural.");
            }
        }
        finally
        {
            factoryRecord.SetValue(null, oldFactory);
        }

        body.RemoveIntProperty("GolemChassis");
        body.Render.DisplayName = chinese ? "{{M|暮星}}" + "〔本轮〕" : "{{M|Evenstar}}";
        var playerBefore = The.Game.Player;
        var gendersBefore = Gender.Genders;
        string message;
        try
        {
            The.Game.Player ??= new GamePlayer();
            Gender.Genders ??= new StringMap<Gender> { ["neuter"] = new Gender("neuter", _Subjective: "it") };
            message = XRL.Language.Strings._T(completion).SetArgument("golem", body).ToString();
        }
        finally
        {
            The.Game.Player = playerBefore;
            Gender.Genders = gendersBefore;
        }
        var place = PatchProcessor.GetOriginalInstructions(AccessTools.DeclaredMethod(typeof(GolemQuestMound), nameof(GolemQuestMound.Place)));
        Check(place.Any(op => op.LoadsConstant(completion)) && place.Any(op => op.Calls(
                AccessTools.Method(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment))))
            && (chinese ? message == "在帕克斯·克兰克和巴拉瑟姆人的帮助下，你造出了{{M|暮星}}，准备用它攀登纺锤。" + StatusMark
                : message.StartsWith("With the help of Pax Klanq and the Barathrumites", StringComparison.Ordinal) && message.Contains("Evenstar")),
            "The original golem completion journal missed its actor, color or fallback: " + message);

        const string mound = "Wet clay sticks to a wheel and soldering board. It's flowered with diodes, circuits, vane pumps, and magnets.";
        var adapter = AccessTools.Method(AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.GolemMoundTextPatch"), "Translate");
        var menu = AccessTools.DeclaredMethod(typeof(GolemQuestMound), nameof(GolemQuestMound.DisplayOptions));
        Check(PatchProcessor.GetCurrentInstructions(menu).Count(op => op.Calls(adapter)) == 1
            && (string)adapter.Invoke(null, new object[] { mound }) == (chinese ? "湿黏土沾在转盘和焊接板上，二极管、电路、叶片泵和磁铁密布其间。" + StatusMark : mound)
            && (string)adapter.Invoke(null, new object[] { "Modded golem introduction." }) == "Modded golem introduction.",
            "The mound menu lost its stock introduction or custom fallback.");
        Console.WriteLine("Golem construction: original chassis display, gel rule and inscription, armament ID, completion and mound intro verified.");
    }

    private static void VerifyGolemIncantations(bool chinese, XRLGame game)
    {
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        var create = AccessTools.Method(typeof(GolemIncantationSelection), nameof(GolemIncantationSelection.CreateAccomplishments));
        var record = AccessTools.Method(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment));
        var patch = AccessTools.TypeByName(ns + "MarkovIncantationText");
        var recordPatch = AccessTools.TypeByName(ns + "IncantationRecordPatch");
        Check(PatchProcessor.GetCurrentInstructions(create).Count(op => op.Calls(AccessTools.Method(patch, "Add"))) == 1
            && PatchProcessor.GetCurrentInstructions(record).Count(op => op.Calls(AccessTools.Method(recordPatch, "Added"))) == 1
            && PatchProcessor.GetCurrentInstructions(record).Count(op => op.Calls(AccessTools.Method(patch, "RenderLovesick"))) == 1,
            "The original generated accomplishment, insertion or lovesickness route did not bind.");

        var oldEntries = JournalAPI.Accomplishments;
        var oldIndex = JournalAPI.NotesByID;
        bool oldSort = JournalAPI.sorting;
        var oldPlayer = game.Player;
        var oldEvents = game.RegisteredEvents;
        var oldStringState = game.StringGameState;
        var oldHistory = HistoricStringExpander.nullHistory;
        var oldStat = (Stat.Rand, Stat.Rnd, Stat.Rnd2, Stat.Rnd4, Stat.Rnd5, Calc.R);
        var player = CookbookObject("IncantationPlayer", "旅人");
        player.Physics = new Physics { ParentObject = player, FlameTemperature = 100, BrittleTemperature = 0 };
        var lover = CookbookObject("IncantationLover", "{{G|苔影}}");
        lover.SetIntProperty("ProperNoun", 1);
        var lovesick = new Lovesick(100, lover) { Object = player };
        var menu = new GolemIncantationSelection();
        var categories = GolemMaterialSelection<JournalAccomplishment, MuralCategory>.Units.Keys
            .Where(category => category != MuralCategory.IsBorn).ToArray();
        int cases = 0;
        try
        {
            game.Player = new GamePlayer { _Body = player };
            game.RegisteredEvents = EventRegistry.Get();
            JournalAPI.NotesByID = new StringMap<IBaseJournalEntry>();
            JournalAPI.sorting = false;
            foreach (var (temperature, condition, prefix) in new[] {
                (25, false, ""), (150, false, "浑身着火时，"), (-25, false, "全身被冻成冰时，"), (25, true, ""),
            })
            {
                player.Physics.Temperature = temperature;
                if (condition)
                    player.Effects.Add(lovesick);
                expectStockLovesickWarning = condition;
                var ordinary = new JournalAccomplishment {
                    Text = "An unrelated authored accomplishment.",
                    MuralCategory = MuralCategory.IsBorn, Category = "general", MuralWeight = MuralWeight.Nil, Revealed = true,
                };
                (JournalAccomplishment[] Notes, int[] State) Run(bool useQuest)
                {
                    game.StringGameState = new Dictionary<string, string>(oldStringState);
                    JournalAPI.Accomplishments = new List<JournalAccomplishment> { ordinary };
                    Stat.ReseedFrom(918 + temperature);
                    HistoricStringExpander.nullHistory = new History(0L, new Random(712));
                    if (useQuest)
                        GolemIncantationSelection.CreateAccomplishments();
                    else
                        foreach (MuralCategory category in categories)
                            JournalAPI.AddAccomplishment(GameText.GenerateMarkovMessageSentence(), "", null, null,
                                "general", category, MuralWeight.Nil);
                    return (JournalAPI.Accomplishments.Skip(1).ToArray(), new[] {
                        Stat.Rand.Next(), Stat.Rnd.Next(), Stat.Rnd2.Next(), Stat.Rnd4.Next(), Stat.Rnd5.Next(),
                        Calc.R.Next(), HistoricStringExpander.nullHistory.r.Next(),
                    });
                }
                var baseline = Run(false);
                var actual = Run(true);
                Check(actual.State.SequenceEqual(baseline.State) && actual.Notes.Length == categories.Length
                    && actual.Notes.Select(entry => entry.MuralCategory).SequenceEqual(categories),
                    "The original incantation draws or eligible category order changed.");
                var usable = menu.GetValidMaterials();
                Check(usable.Count == 1 + categories.Length && usable[0] == ordinary
                    && ordinary.GetDisplayText() == ordinary.Text && menu.GetNameFor(ordinary) == ordinary.Text,
                    "The incantation projection captured unrelated accomplishments.");
                for (int i = 0; i < categories.Length; i++)
                {
                    var note = actual.Notes[i];
                    var original = baseline.Notes[i];
                    Check(note.Text == original.Text && note.Time == original.Time && note.Category == original.Category
                        && note.MuralWeight == original.MuralWeight && note.Revealed && !note.Tradable
                        && note.ID == original.ID && note.MuralText == original.MuralText && note.GospelText == original.GospelText,
                        "Incantation localization altered the stored chronicle or game fields.");
                    menu.Material = note;
                    string name = menu.GetNameFor(note);
                    note.History = "{{Y|History fixture.}}";
                    Check(menu.GetOptionChoice() == name && note.GetShortText() == name
                        && note.GetDisplayText() == name + "\n" + note.History && note.GetShareText() == name,
                        "The chronology and material menu disagree on the same incantation.");
                    var originalIcon = (Renderable)menu.GetIconFor(original);
                    var icon = (Renderable)menu.GetIconFor(note);
                    Check(icon.Tile == originalIcon.Tile && icon.TileColor == originalIcon.TileColor
                        && icon.DetailColor == originalIcon.DetailColor, "The roll used a localized incantation as its icon seed.");
                    if (chinese)
                        Check(HasChinese(name) && name.EndsWith(StatusMark, StringComparison.Ordinal)
                            && name.StartsWith(prefix, StringComparison.Ordinal) && !name.Contains("While ")
                            && !name.Contains("what was the point") && !name.Contains("didn't love you")
                            && !name.Contains("You did it for") && !name.Contains("*sob*"),
                            "An incantation or stock condition leaked English: " + name);
                    else
                        Check(name == note.Text && !name.Contains(StatusMark), "The English incantation changed.");
                    cases++;
                }
                int count = JournalAPI.Accomplishments.Count;
                GolemIncantationSelection.CreateAccomplishments();
                Check(JournalAPI.Accomplishments.Count == count, "Generating incantations again added duplicate categories.");
                if (condition)
                    player.Effects.Remove(lovesick);
            }
        }
        finally
        {
            expectStockLovesickWarning = false;
            JournalAPI.Accomplishments = oldEntries;
            JournalAPI.NotesByID = oldIndex;
            JournalAPI.sorting = oldSort;
            game.Player = oldPlayer;
            game.RegisteredEvents = oldEvents;
            game.StringGameState = oldStringState;
            HistoricStringExpander.nullHistory = oldHistory;
            (Stat.Rand, Stat.Rnd, Stat.Rnd2, Stat.Rnd4, Stat.Rnd5, Calc.R) = oldStat;
        }
        System.Console.WriteLine("Golem incantations: " + (chinese ? "zh" : "en") + $" {cases} stock entries across four conditions.");
    }

    private static void VerifyMarkovSpeech(bool chinese, IReadOnlyDictionary<string, (string Source, string Text)> markovDialogueFrames,
        string gameData)
    {
        if (markovDialogueFrames.Count == 0)
            return;
        const string voiceScope = "HallelujahJeff.QudZh.MarkovVoice";
        var oldHistory = HistoricStringExpander.nullHistory;
        var oldStat = (Stat.Rand, Stat.Rnd, Stat.Rnd2, Stat.Rnd4, Stat.Rnd5, Calc.R);
        var cries = new Regex(@"\{\{emote\|\*[^*]+\*\}\}");
        string[] Sounds(string text) => cries.Matches(text).Cast<Match>().Select(match => match.Value).ToArray();
        (string Text, int[] State) Render(string template, int seed)
        {
            Stat.ReseedFrom(seed);
            HistoricStringExpander.nullHistory = new History(0L, new Random(seed));
            string text = new XRL.World.Conversations.ConversationText { Text = template }.GetDisplayText();
            return (text, new[] { Stat.Rand.Next(), Stat.Rnd.Next(), Stat.Rnd2.Next(), Stat.Rnd4.Next(),
                Stat.Rnd5.Next(), Calc.R.Next(), HistoricStringExpander.nullHistory.r.Next() });
        }

        try
        {
            var covered = new HashSet<string>();
            foreach (string path in MarkovDialoguePaths)
            {
                var frame = markovDialogueFrames[path];
                for (int seed = 0; seed < 16; seed++)
                {
                    var original = Render(frame.Source, seed);
                    var result = Render(frame.Text, seed);
                    Check(original.State.SequenceEqual(result.State), "A Markov dialogue changed the next random draw: " + path);
                    if (!chinese)
                    {
                        Check(result.Text == original.Text && !result.Text.Contains(StatusMark), "English dialogue changed: " + path);
                        continue;
                    }
                    Check(HasChinese(cries.Replace(result.Text, "")) && result.Text.EndsWith(StatusMark, StringComparison.Ordinal)
                        && !result.Text.Contains("=reviewZhMarkov") && !result.Text.Contains('\u0001')
                        && !cries.Replace(result.Text, "").Contains("Klanq puff"),
                        "A projected Markov dialogue retained an unresolved variable or English description: " + result.Text);
                    string[] source = Sounds(original.Text), projected = Sounds(result.Text);
                    Check(source.Length == projected.Length, "A Markov dialogue changed the count of its stock emotes: " + path);
                    if (path == "Euclid.Start.Text")
                        Check(projected.All(cry => cry == "{{emote|*嗒、嗒、嗒、嗒*}}") && result.Text.Contains("\n\n"),
                            "Euclid's generated paragraph lost its sound or spacing.");
                    else if (path == "TextPax.Start.Text")
                        Check(result.Text.StartsWith("克兰克朝你喷出一团气雾。", StringComparison.Ordinal),
                            "Pax's stock lead-in or glossary name was lost.");
                    else
                    {
                        string[] expected = source.Select(cry => XRL.Language.Strings._S(voiceScope, cry)).ToArray();
                        Check(projected.SequenceEqual(expected) && expected.All(HasChinese),
                            "Bird voice variants changed in number, order or markup: " + result.Text);
                        if (projected.Length > 2)
                            covered.Add(path);
                    }
                }
            }
            Check(!chinese || covered.SetEquals(new[] { "Birds.Start.Text", "WaterBirds.Start.Text" }),
                "The dialogue probe missed a voice insertion route.");
            VerifyNativeMarkovParameters(chinese);
            VerifyNativeGraffitiObfuscation(chinese, gameData);
            VerifyNativeFrogVoiceArchive(chinese);
            if (chinese)
            {
                var scope = (StringMap<string>)AccessTools.Method(typeof(StringsLoader), "ContextStrings")
                    .Invoke(null, new object[] { "HallelujahJeff.QudZh.MarkovTitle" });
                const string key = "HallelujahJeff.QudZh.MarkovTitle:SourceDigest";
                string digest = scope[key];
                try
                {
                    scope[key] = "unsupported";
                    foreach (var (original, translated) in new[] { ("=MARKOVSENTENCE=", "=reviewZhMarkov="),
                        ("=MARKOVPARAGRAPH=", "=reviewZhMarkov:paragraph="), ("=MARKOVSENTENCE|corvid=", "=reviewZhMarkov:corvid="),
                        ("=MARKOVSENTENCE|waterbird=", "=reviewZhMarkov:waterbird=") })
                    {
                        var baseline = Render(original, 17);
                        var display = Render(translated, 17);
                        Check(baseline.Text == display.Text && baseline.State.SequenceEqual(display.State),
                            "An unsupported corpus changed stock dialogue or its random state.");
                    }
                }
                finally
                {
                    scope[key] = digest;
                }
            }
        }
        finally
        {
            HistoricStringExpander.nullHistory = oldHistory;
            (Stat.Rand, Stat.Rnd, Stat.Rnd2, Stat.Rnd4, Stat.Rnd5, Calc.R) = oldStat;
        }
        System.Console.WriteLine("Markov dialogue: " + (chinese ? "zh" : "en")
            + " four stock dialogue renderers and 64 seeded dialogue samples.");
    }

    private static MarkovBook openMarkovBook;
    private static MarkovBook shownMarkovBook;
    private static List<(string Text, string Mural, string Gospel)> markovReading;

    [HarmonyPatch(typeof(JournalAPI), nameof(JournalAPI.GetLandmarkNearest))]
    private static class MarkovReadingLandmarkProbe
    {
        private static bool Prefix(ref JournalMapNote __result)
        {
            if (markovReading == null)
                return true;
            __result = new JournalMapNote { Text = "红岩" };
            return false;
        }
    }

    [HarmonyPatch(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment))]
    private static class MarkovReadingJournalProbe
    {
        private static bool Prefix(string text, string muralText, string gospelText)
        {
            if (markovReading == null)
                return true;
            markovReading.Add((text, muralText, gospelText));
            return false;
        }
    }

    [HarmonyPatch(typeof(BookUI), nameof(BookUI.ShowBook),
        new[] { typeof(MarkovBook), typeof(string), typeof(Action<int>), typeof(Action<int>) })]
    private static class MarkovPageProbe
    {
        private static bool Prefix(MarkovBook Book)
        {
            if (Book != openMarkovBook)
                return true;
            shownMarkovBook = Book;
            return false;
        }
    }

    private static void VerifyReadableMarkovBooks(bool chinese, XRLCore core, MarkovChainData corpus)
    {
        const string module = "HallelujahJeff.QudZhWorkshopProbe.";
        var reader = AccessTools.TypeByName(module + "MarkovReadDisplayPatch");
        if (reader == null)
            return;
        var read = AccessTools.Method(typeof(MarkovBook), nameof(MarkovBook.HandleEvent), new[] { typeof(InventoryActionEvent) });
        var instructions = PatchProcessor.GetCurrentInstructions(read);
        var sentence = AccessTools.TypeByName(module + "MarkovSentenceText");
        Check(instructions.Count(instruction => instruction.Calls(AccessTools.Method(reader, "Citation"))) == 4
            && instructions.Count(instruction => instruction.Calls(AccessTools.Method(sentence, "Excerpt"))) == 1,
            "The original Markov popup and journal title or sentence boundaries changed.");
        var modern = AccessTools.AsyncMoveNext(AccessTools.Method(typeof(BookScreen), "showScreen",
            new[] { typeof(MarkovBook), typeof(string), typeof(Action<int>), typeof(Action<int>) }));
        Check(PatchProcessor.GetCurrentInstructions(modern).Count(instruction => instruction.Calls(AccessTools.Method(reader, "Title"))) == 1,
            "The modern book screen lost its original title binding.");

        var stockPage = AccessTools.Method(typeof(MarkovBook), nameof(MarkovBook.GenerateFormattedPage));
        instructions = PatchProcessor.GetCurrentInstructions(stockPage);
        var pages = AccessTools.TypeByName(module + "MarkovPageDisplayPatch");
        Check(instructions.Count(instruction => instruction.Calls(AccessTools.Method(pages, "Paragraph"))) == 2
            && instructions.Count(instruction => instruction.Calls(AccessTools.Method(pages, "Note"))) == 1
            && instructions.Count(instruction => instruction.Calls(AccessTools.Method(pages, "Format"))) == 1,
            "The original short or long Markov book paragraphs were not attached.");

        var player = CookbookObject("MarkovPlayerFixture", "旅人");
        core.Game.Player = new GamePlayer { _Body = player };
        core.Game.IntGameState = new Dictionary<string, int>
        {
            ["WorldSeed"] = 123,
            ["RuinofHouseIsner_xCoordinate"] = 32,
            ["RuinofHouseIsner_yCoordinate"] = 8,
        };
        for (int index = 1; index <= 5; index++)
            core.Game.StringGameState["*Sultan" + index + "Name*"] = "苏丹" + index;
        MarkovBook.PostprocessLoadedCorpus(corpus);
        int world = core.Game.GetWorldSeed("FullBookChance");
        var scope = (StringMap<string>)AccessTools.Method(typeof(StringsLoader), "ContextStrings")
            .Invoke(null, new object[] { "HallelujahJeff.QudZh.MarkovTitle" });
        const string digest = "HallelujahJeff.QudZh.MarkovTitle:SourceDigest";
        scope.TryGetValue(digest, out string originalDigest);

        MarkovBook Create(int seed)
        {
            var owner = CookbookObject("MarkovBookFixture", "");
            var book = new MarkovBook { ParentObject = owner };
            book.SetContents(seed, FixtureCorpus);
            book.SetHasBeenRead(true);
            return book;
        }

        (int, int, int, int, int, int) Rng() => (Stat.Rand.Next(), Stat.Rnd.Next(), Stat.Rnd2.Next(),
            Stat.Rnd4.Next(), Stat.Rnd5.Next(), Calc.R.Next());

        try
        {
            var book = Create(Enumerable.Range(0, 1024).First(seed => new Random(seed ^ world).Next(100) >= 1));
            string original = book.Title;
            var description = new DescriptionBuilder { Object = book.ParentObject, Color = "Y" };
            description.AddBase(original);
            description.AddClause("fixture suffix", 100);
            string name = description.ToString();
            Check(name.Contains("fixture suffix") && name.StartsWith("{{Y|")
                && (chinese ? name.Contains(StatusMark) && HasChinese(name) : name.Contains(original) && !name.Contains(StatusMark)),
                "The stock inventory builder lost title, markup or other clauses: " + name);
            book.ParentObject.Render.DisplayName = "renamed fixture";
            description.ReplacePrimaryBase("renamed fixture");
            Check(description.ToString().Contains("renamed fixture") && !description.ToString().Contains(StatusMark),
                "A newly named book used the title from its previous identity.");
            book.ParentObject.Render.DisplayName = original;

            var e = new InventoryActionEvent { Actor = player, Command = "Read" };
            book.SetHasBeenRead(false);
            markovReading = new List<(string, string, string)>();
            lastPopup = null;
            book.HandleEvent(e);
            string rawSentence = book.Sentence;
            string excerpt = lastPopup;
            Check(!string.IsNullOrEmpty(rawSentence) && excerpt != null && book.Title == original
                && book.ParentObject.Render.DisplayName == original && book.GetHasBeenRead()
                && (chinese ? excerpt.EndsWith(StatusMark) && !excerpt.Contains(rawSentence)
                    : excerpt.Contains(rawSentence) && excerpt.Contains(original) && !excerpt.Contains(StatusMark)),
                "The stock read event lost the original or displayed the wrong excerpt: " + excerpt);
            string title = (string)AccessTools.Method(reader, "Citation").Invoke(null, new object[] { book });
            Check(markovReading.Count == 1 && new[] { markovReading[0].Text, markovReading[0].Mural, markovReading[0].Gospel }
                .All(line => line.Contains(title) && line.EndsWith(chinese ? StatusMark : ".")),
                "The stock read event lost the title of its first accomplishment or historical texts.");
            Check(markovReading[0].Text.StartsWith(chinese ? "你读了《" : "You read ", StringComparison.Ordinal)
                && markovReading[0].Mural.Contains(chinese ? "影响深远的著作" : "penned the influential book", StringComparison.Ordinal)
                && markovReading[0].Gospel.Contains(chinese ? "失明的抄写员" : "blind scribes", StringComparison.Ordinal),
                "An original Markov book record missed its native text, mural or gospel frame.");
            lastPopup = null;
            book.HandleEvent(e);
            Check(book.Sentence == rawSentence && lastPopup == excerpt && markovReading.Count == 1,
                "Reading from the original excerpt cache changed its text or duplicated the journal entry.");
            if (chinese)
            {
                var decorated = Enumerable.Range(0, 128).Select(Create).First(candidate => MarkovTitleDecoration(candidate.Title) == "volume");
                string label = (string)AccessTools.Method(reader, "Citation").Invoke(null, new object[] { decorated });
                Check(label.Contains("卷）") && !label.Contains("《") && HasChinese(label),
                    "A volume number lost its name or nested the same title punctuation.");
            }

            int longSeed = Enumerable.Range(0, 4096).First(seed => new Random(seed ^ world).Next(100) < 1);
            openMarkovBook = book = Create(longSeed);
            shownMarkovBook = null;
            lastPopup = null;
            book.HandleEvent(e);
            Check(shownMarkovBook == book && lastPopup == null && book.Pages.Count > 0,
                "The stock long book branch was lost or used the short popup.");
            var projectedRng = Rng();
            string body = string.Concat(book.Pages.Select(page => page.FullText));
            Check(chinese ? body.Contains(StatusMark) && HasChinese(body) && book.Pages.All(page => HasChinese(page.Title))
                : !body.Contains(StatusMark) && book.Pages.All(page => page.Title == book.Title),
                "Incorrect long book name, body or page marker.");
            if (chinese)
            {
                scope[digest] = "unsupported fixture";
                book.GenerateFormattedPage();
                Check(Rng() == projectedRng && book.Pages.All(page => page.Title == book.Title)
                    && !string.Concat(book.Pages.Select(page => page.FullText)).Contains(StatusMark),
                    "The localized long book changed random state or the unsupported corpus fallback.");
                scope[digest] = originalDigest;
            }
            var notes = new HashSet<bool>();
            for (int seed = 0; seed < 256 && notes.Count < 2; seed++)
            {
                Stat.ReseedFrom(seed + Hash.String("Pages"));
                if (!10.in100())
                    continue;
                string rawNote = MarkovChain.GenerateSentence(corpus).TrimEnd(' ');
                bool editor = 50.in100();
                if (!notes.Add(editor))
                    continue;
                book = Create(seed);
                book.GenerateFormattedPage();
                string firstPage = book.Pages[0].FullText;
                Check(firstPage.Contains(chinese ? editor ? "编者注：" : "作者注：" : editor ? "Editor's note:" : "Author's note:"),
                    "The stock note header used the wrong branch or language.");
                if (chinese)
                    Check(!firstPage.Contains(rawNote), "A raw sentence remained in the localized book note.");
            }
            Check(notes.Count == 2, "The original page generation missed an author or editor note.");

            book = Create(281);
            string manualTitle = book.Title;
            book.GeneratePages();
            int pageCount = book.Pages.Count;
            var manualRng = Rng();
            string manualBody = string.Concat(book.Pages.Select(page => page.FullText));
            Check(pageCount is >= 6 and <= 9 && book.BookSeed == 281 && book.Title == manualTitle
                && book.Pages.All(page => page.Format == "Manual" && page.TopMargin == 2 && page.LeftMargin == 2 && page.RightMargin == 2)
                && (chinese ? HasChinese(manualBody) && manualBody.Contains(StatusMark) && book.Pages.All(page => HasChinese(page.Title))
                    : !manualBody.Contains(StatusMark) && book.Pages.All(page => page.Title == manualTitle)),
                "The stock manual page generator changed size, margins, identity or the selected language.");
            if (chinese)
            {
                scope[digest] = "unsupported fixture";
                book.GeneratePages();
                Check(book.Pages.Count == pageCount && Rng() == manualRng && book.Pages.All(page => page.Title == manualTitle)
                    && !string.Concat(book.Pages.Select(page => page.FullText)).Contains(StatusMark),
                    "The manual page generator changed the original acceptance loop or random state.");
                scope[digest] = originalDigest;
            }
            System.Console.WriteLine("Markov manual pages: original paragraph acceptance, page margins, title and English fallback.");

            const string originalName = "Ember Fold";
            const string place = "QudL10n.RightPanel.PresentedPlace." + originalName;
            var factionTable = AccessTools.Field(typeof(Factions), "FactionTable");
            object oldFactions = factionTable.GetValue(null);
            var oldHistory = HistoricStringExpander.nullHistory;
            try
            {
                factionTable.SetValue(null, new Dictionary<string, Faction> { ["Eater"] = new Faction { Name = "Eater" } });
                core.Game.StringGameState[place] = "火褶";
                (string Raw, string Display, int Rng, int SpiceRng) ReadUrn()
                {
                    Stat.ReseedFrom(9673);
                    HistoricStringExpander.nullHistory = new History(17);
                    var urn = new EaterUrn { ParentObject = CookbookObject("FixtureEaterUrn", "urn"), MemorializedName = originalName };
                    var look = new GetShortDescriptionEvent { Object = urn.ParentObject };
                    urn.HandleEvent(look);
                    Check(urn.MemorializedName == originalName && !urn.NeedsGeneration && urn.Inscription.Contains(originalName),
                        "Generating a new urn changed memorial identity or failed to store the original engraving.");
                    return (urn.Inscription, look.Base.ToString(), Stat.Rnd.Next(), HistoricStringExpander.nullHistory.r.Next());
                }

                var engraved = ReadUrn();
                if (chinese)
                {
                    scope[digest] = "unsupported fixture";
                    core.Game.StringGameState.Remove(place);
                    var raw = ReadUrn();
                    Check(engraved.Raw == raw.Raw && raw.Raw == raw.Display && engraved.Rng == raw.Rng && engraved.SpiceRng == raw.SpiceRng
                        && engraved.Display.Contains("火褶") && engraved.Display.Contains(StatusMark)
                        && !engraved.Display.Contains(originalName),
                        "The original urn did not project its caption or changed the native random draws: " + engraved.Display);
                    scope[digest] = originalDigest;
                }
                else
                    Check(engraved.Raw == engraved.Display && !engraved.Display.Contains(StatusMark),
                        "The English urn did not display its original inscription.");
            }
            finally
            {
                core.Game.StringGameState.Remove(place);
                factionTable.SetValue(null, oldFactions);
                HistoricStringExpander.nullHistory = oldHistory;
            }
            System.Console.WriteLine("Eater urn generation: original short sentence, memorial name, formatted display and unchanged random draws.");

            const string clue = "I heard of the Ruin of House Isner, said to be stored somewhere 7 parasangs north of Red Rock. ";
            string projectedClue = (string)AccessTools.Method(sentence, "Present").Invoke(null, new object[] { corpus, clue });
            Check(chinese ? projectedClue.Contains("红岩以北约7帕拉桑") : projectedClue == clue,
                "Reading changed the location, distance or original language of an Isner clue.");
        }
        finally
        {
            if (originalDigest == null) scope.Remove(digest);
            else scope[digest] = originalDigest;
            openMarkovBook = shownMarkovBook = null;
            markovReading = null;
            core.Game.Player = null;
        }
        System.Console.WriteLine("Markov books: stock item name, excerpt popup and full pages; cache, special clues, RNG and fallback.");
    }
}
