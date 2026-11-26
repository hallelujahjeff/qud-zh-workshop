using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using HarmonyLib;
using HistoryKit;
using XRL;
using XRL.Annals;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Core;
using XRL.Liquids;
using XRL.Rules;
using XRL.Templates;
using XRL.UI;
using XRL.World;
using XRL.World.AI.GoalHandlers;
using XRL.World.Anatomy;
using XRL.World.Capabilities;
using XRL.World.Effects;
using XRL.World.Parts;
using XRL.World.Parts.Skill;
using XRL.World.Skills;
using XRL.World.Text;
using XRL.World.Tinkering;

internal static partial class QuestPreviewProbe
{
    private static List<string> trainingBookPopups;

    private static void CaptureTrainingBookPopup(string message, string title, string sound, bool copyScrap, bool capitalize,
        bool dimBackground, bool logMessage, Genkit.Location2D location) => trainingBookPopups.Add(message);

    private static IEnumerable<CodeInstruction> CaptureTrainingBookRead(IEnumerable<CodeInstruction> instructions)
        => instructions.MethodReplacer(AccessTools.Method(typeof(Popup), nameof(Popup.Show)),
            AccessTools.Method(typeof(QuestPreviewProbe), nameof(CaptureTrainingBookPopup)));

    private static void VerifyEquipmentDisplayRoutes(bool chinese, XRLGame game)
    {
        VerifyPitInspection(chinese);
        VerifyHolographicVisage(chinese, game);
        GameObject Item(string name)
        {
            var item = new GameObject { Render = new Render { DisplayName = name }, GenderName = "neuter", PronounSetName = "" };
            GC.SuppressFinalize(item);
            item.SetBlueprint(new GameObjectBlueprint { Name = name });
            return item;
        }

        string Inspect(IPart part)
        {
            var e = new GetShortDescriptionEvent { Object = part.ParentObject };
            part.HandleEvent(e);
            return e.Postfix.ToString();
        }

        void Rule(IPart part, string zh, string en)
        {
            string actual = Inspect(part);
            Check(actual.Contains("{{rules|") && actual.Contains(chinese ? zh + StatusMark : en),
                part.GetType().Name + " emitted an unexpected rule: " + actual);
        }

        var book = new TrainingBook { ParentObject = Item("fixture book"), Attribute = "Strength" };
        string them = book.ParentObject.them;
        Rule(book, "阅读后可提高力量。", "Increases the Strength of anyone who reads " + them + ".");
        var factoryField = AccessTools.Field(typeof(SkillFactory), "_Factory");
        var savedFactory = factoryField.GetValue(null);
        try
        {
            var skill = new SkillEntry { Class = "Cudgel", Name = "Cudgel", BaseDisplayName = "短棍" };
            var power = new PowerEntry { Class = "Cudgel_Bludgeon", Name = "Bludgeon", BaseDisplayName = "钝击" };
            var factory = (SkillFactory)Activator.CreateInstance(typeof(SkillFactory), nonPublic: true);
            factory.SkillByClass.Add(skill.Class, skill);
            factory.PowersByClass.Add(power.Class, power);
            factoryField.SetValue(null, factory);
            book.Attribute = null;
            book.Skill = skill.Class;
            Rule(book, "阅读后可学会短棍。", "Teaches Cudgel to anyone who reads " + them + ".");
            book.Skill = power.Class;
            Rule(book, "阅读后可学会钝击。", "Teaches Bludgeon to anyone who reads " + them + ".");
            book.Skill = "missing-fixture-skill";
            Check(Inspect(book) == "", "An unresolved training skill produced a rule.");
        }
        finally { factoryField.SetValue(null, savedFactory); }

        var reader = Item("fixture reader");
        reader.Statistics["Strength"] = new Statistic(new StatisticBlueprint { Name = "Strength", Minimum = 1 }) { Owner = reader, _Value = 10 };
        book.Attribute = "Strength";
        book.Skill = null;
        book.ParentObject.SetStringProperty("BookID", "workshop-training-fixture");
        var previousBody = game.Player._Body;
        var notice = new Harmony("qud.zh.probe.training-book");
        var read = AccessTools.Method(typeof(TrainingBook), nameof(TrainingBook.HandleEvent), new[] { typeof(InventoryActionEvent) });
        trainingBookPopups = new List<string>();
        try
        {
            notice.Patch(read, transpiler: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), nameof(CaptureTrainingBookRead))));
            game.Player._Body = reader;
            var action = new InventoryActionEvent { Command = "Read", Actor = reader, Item = book.ParentObject };
            read.Invoke(book, new[] { action });
            read.Invoke(book, new[] { action });
            Check(reader.Statistics["Strength"].BaseValue == 11 && book.HasRead(reader) && trainingBookPopups.SequenceEqual(new[] {
                chinese ? "你的力量提高了 {{G|1}} 点！" + StatusMark : "Your Strength is increased by {{G|1}}!",
            }), $"The training-book read produced stat {reader.Statistics["Strength"].BaseValue}, read flag {book.HasRead(reader)}, "
                + $"player {reader.IsPlayer()} and popups [{string.Join(" / ", trainingBookPopups)}].");
        }
        finally
        {
            notice.Unpatch(read, HarmonyPatchType.Transpiler, notice.Id);
            game.Player._Body = previousBody;
            trainingBookPopups = null;
        }

        var transmutation = new ModTransmuteOnHit { ParentObject = Item("fixture weapon"), DescriptionTerm = "a gemstone" };
        transmutation.ChancePerThousand = 9;
        Rule(transmutation, "命中时有小概率将敌人变成一块宝石。", "Small chance to transmute an enemy into a gemstone on hit.");
        foreach (var (chance, percent) in new[] { (10, 1), (27, 2) })
        {
            transmutation.ChancePerThousand = chance;
            Rule(transmutation, $"命中时有 {percent}% 的概率将敌人变成一块宝石。", $"{percent}% chance to transmute an enemy into a gemstone on hit.");
            Check(transmutation.DescriptionTerm == "a gemstone" && transmutation.ChancePerThousand == chance,
                "Inspection changed a transmutation setting.");
        }
        transmutation.DescriptionTerm = "{{C|opal fixture}}";
        Rule(transmutation, "命中时有 2% 的概率将敌人变成{{C|opal fixture}}。", "2% chance to transmute an enemy into {{C|opal fixture}} on hit.");
        var creature = Item("fixture creature");
        creature.GetBlueprint().Tags = new Dictionary<string, string> { ["Creature"] = "" };
        Check(Inspect(new ModTransmuteOnHit { ParentObject = creature }) == "",
            "The creature transmutation part produced an item-only rule.");

        var mutation = new ModImprovedClairvoyance { ParentObject = transmutation.ParentObject, Tier = 3 };
        foreach (var (raw, expected) in new[] { ("Clairvoyance", "千里眼"), ("Confusion", "混乱"),
            ("Electrical Generation", "发电"), ("Light Manipulation", "光之操控"), ("Teleportation", "传送"),
            ("Temporal Fugue", "时间错位"), ("{{C|custom fixture}}", "{{C|custom fixture}}") })
        {
            mutation.MutationDisplayName = raw;
            Rule(mutation, $"获得 3 级的{expected}。若已拥有此变异，其等级提高 3 级。",
                $"Grants you {raw} at level 3. If you already have {raw}, its level is increased by 3.");
            Check(mutation.MutationDisplayName == raw && mutation.Tier == 3, "Inspection changed the mutation snapshot or tier.");
        }

        var graft = new GraftekGraft { ParentObject = Item("fixture grafted") };
        foreach (var (type, raw, adjective, color, en, zh) in new[] {
            (1, "grafted", "经嫁接改造的", "c", "Twining metallic musculature has been grotesquely merged with =pronouns.possessive= body.", "盘绕的金属肌束以怪诞的方式融进了身躯。"),
            (2, "cyberized", "经机械改造的", "c", "Shining metallic veins pulse beneath =pronouns.possessive= skin.", "发亮的金属脉管在皮下搏动。"),
            (3, "chromed", "镀铬的", "C", "=pronouns.Possessive= skin is tesselated in tiny chrome scales.", "皮肤上镶满了细小的铬鳞。"),
        })
        {
            graft.GraftType = type;
            foreach (var (sort, reference) in new[] { (false, false), (true, false), (false, true) })
            {
                var name = new GetDisplayNameEvent { Object = graft.ParentObject, ForSort = sort, Reference = reference };
                graft.HandleEvent(name);
                Check(reference ? !name.DB.ContainsKey(raw) && !name.DB.ContainsKey(adjective) && name.DB.ColorPriority != 20
                    : name.DB.ContainsKey(chinese && !sort ? adjective : raw) && name.DB.Color == color && name.DB.ColorPriority == 20,
                    "The graft adjective changed its sort, color or reference behavior.");
            }
            var unknown = new GetUnknownShortDescriptionEvent { Object = graft.ParentObject };
            graft.HandleEvent(unknown);
            string details = "\n" + (chinese ? zh + StatusMark : en);
            Check(Inspect(graft) == details && unknown.Postfix.ToString() == details,
                "Both known and unknown graft descriptions must emit the same complete clause.");
        }

        var module = new CyberneticsMedassistModule { ParentObject = Item("fixture medassist") };
        var stats = new StatCollector();
        string Loadout()
        {
            module.CollectStats(stats);
            return stats.Get("Loadout");
        }
        Check(Loadout() == "", "Missing module inventory produced a loadout.");
        module.ParentObject.Inventory = new Inventory { ParentObject = module.ParentObject };
        string header = chinese ? "\n{{c|当前装载：}}" : "\n{{c|Current loadout:}}";
        Check(Loadout() == header + (chinese ? " {{y|无注射器}}" + StatusMark : " {{y|no injectors}}"), "The empty module loadout changed format.");
        var injectors = new[] { Item("{{C|first fixture}}"), Item("{{R|second fixture}}") };
        module.ParentObject.Inventory.Objects.AddRange(injectors);
        Check(Loadout() == header + string.Concat(injectors.Select(item => "\n · " + item.DisplayName))
            && module.ParentObject.Inventory.Objects.SequenceEqual(injectors), "The full loadout changed injector order, color or identity.");
        Console.WriteLine("Equipment displays: training descriptions and read guard, transmutation thresholds, mutation snapshots, graft descriptions and injector loadout passed.");
    }

    private static bool NoPitBelow(string Direction, ref Cell __result)
    {
        if (Direction != "D")
            return true;
        __result = null;
        return false;
    }

    private static string shaftPrompt;

    private static bool ShaftDistance(out int Distance, ref Cell __result)
    {
        Distance = 2;
        __result = null;
        return false;
    }

    private static bool CanFallInFixture(ref bool __result)
    {
        __result = true;
        return false;
    }

    private static bool RejectShaftPrompt(string Message, ref DialogResult __result)
    {
        shaftPrompt = Message;
        __result = DialogResult.Cancel;
        return false;
    }

    private static void VerifyShaftDisplay(bool chinese, StairsDown stairs, GameObject traveler, Cell cell, Harmony fixture)
    {
        void Hook(MethodBase target, string name) => fixture.Patch(target,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), name)));
        Hook(AccessTools.DeclaredMethod(typeof(StairsDown), nameof(StairsDown.GetPullDownCell),
            new[] { typeof(Cell), typeof(int).MakeByRefType(), typeof(int) }), nameof(ShaftDistance));
        Hook(AccessTools.PropertyGetter(typeof(GameObject), nameof(GameObject.CanFall)), nameof(CanFallInFixture));
        Hook(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.WarnYesNoCancel)), nameof(RejectShaftPrompt));
        var oldPlayer = The.Game.Player._Body;
        The.Game.Player._Body = traveler;
        try
        {
            foreach (var (source, expected) in new[] {
                ("It looks like an awfully long fall. Are you sure you want to jump into the shaft?", "竖井看起来深不见底。你确定要跳下去吗？" + StatusMark),
                ("It looks like an awfully long fall. Are you sure you want to jump?", "这摔下去可不轻。你确定要跳吗？" + StatusMark),
                ("Fixture shaft prompt", "Fixture shaft prompt"),
            })
            {
                stairs.JumpPrompt = source;
                shaftPrompt = null;
                Check(!stairs.HandleEvent(new ObjectEnteringCellEvent { Object = traveler, Cell = cell })
                    && shaftPrompt == (chinese ? expected : source) && stairs.JumpPrompt == source,
                    "The original voluntary shaft prompt lost its text, choice or configured value: " + shaftPrompt);
                shaftPrompt = null;
                Check(stairs.HandleEvent(new ObjectEnteringCellEvent { Object = traveler, Cell = cell, Forced = true }) && shaftPrompt == null,
                    "A forced move displayed the voluntary shaft prompt.");
            }
        }
        finally
        {
            The.Game.Player._Body = oldPlayer;
            shaftPrompt = null;
        }

        var pull = AccessTools.DeclaredMethod(typeof(StairsDown), nameof(StairsDown.CheckPullDown));
        var fallText = AccessTools.DeclaredMethod(typeof(HallelujahJeff.QudZhWorkshopProbe.ShaftDisplayPatch), "FallText");
        var field = AccessTools.DeclaredField(typeof(StairsDown), nameof(StairsDown.PullMessage));
        var code = PatchProcessor.GetCurrentInstructions(pull);
        Check(Enumerable.Range(0, code.Count - 5).Count(i => code[i].LoadsField(field) && code[i + 1].Calls(fallText)
            && code[i + 4].operand is MethodInfo sink && sink.Name == "AddPlayerMessage") == 1
            && code.Count(op => op.LoadsConstant("StairsDown You fall downward")) == 1,
            "The configured fall text is missing from its stock short fall branch or altered the long fall branch.");
        Check(new StairsDown().PullMessage == (chinese ? "你跌下了一口深竖井！" : "You fall down a deep shaft!")
            && XRL.Language.Strings._S("StairsDown You fall downward", "You fall downward!")
                == (chinese ? "你向下坠落！" : "You fall downward!"),
            "The original long fall or shaft default did not resolve through the language pack.");
        foreach (var (source, expected) in new[] {
            ("You fall down the slimy shaft!", "你掉进了黏滑的竖井！" + StatusMark),
            ("You fall down!", "你掉了下去！" + StatusMark),
            ("You scramble down a craggy ledge.", "你手脚并用，爬下了嶙峋的崖沿。" + StatusMark),
            ("Fixture shaft notice", "Fixture shaft notice"), (null, null),
        })
        {
            string actual = (string)fallText.Invoke(null, new object[] { source });
            Check(actual == (chinese ? expected : source), "Wrong configured fall notice or fallback: " + actual);
        }
        System.Console.WriteLine("Shaft: original voluntary prompt and forced bypass, direct short fall binding and three configured output samples.");
    }

    private static (string Title, string[] Options) visageMenu;
    private static (GameObject Source, string Text, char Color, bool FromDialog, bool UsePopup) visageNotice;
    private static int visageAnswer;
    private static bool visageVisible;

    private static bool CaptureVisageMenu(string Title, IReadOnlyList<string> Options, ref int __result)
    {
        visageMenu = (Title, Options.ToArray());
        __result = visageAnswer;
        return false;
    }

    private static bool CaptureVisageNotice(GameObject Source, string Msg, char Color, bool FromDialog, bool UsePopup)
    {
        visageNotice = (Source, Msg, Color, FromDialog, UsePopup);
        return false;
    }

    private static bool VisageVisibility(ref bool __result)
    {
        __result = visageVisible;
        return false;
    }

    private static void VerifyHolographicVisage(bool chinese, XRLGame game)
    {
        var select = AccessTools.DeclaredMethod(typeof(CyberneticsHolographicVisage), "SelectVisage");
        var table = AccessTools.DeclaredField(typeof(Factions), "FactionTable");
        var list = AccessTools.DeclaredField(typeof(Factions), "FactionList");
        object oldTable = table.GetValue(null), oldList = list.GetValue(null);
        var oldPlayer = game.Player._Body;
        var oldRandom = Stat.Rnd;
        var oldHistory = game.sultanHistory;
        var oldStrings = game.StringGameState;
        var fixture = new Harmony("hallelujahjeff.qud.zh.visage.fixture");
        void Hook(MethodBase method, string hook)
            => fixture.Patch(method, prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), hook)));
        GameObject Subject(string name)
        {
            var obj = new GameObject { Render = new Render { DisplayName = name }, GenderName = "neuter", PronounSetName = "" };
            obj.SetBlueprint(new GameObjectBlueprint { Name = "Visage fixture " + name });
            obj.Physics = new Physics { ParentObject = obj };
            obj.SetIntProperty("ProperNoun", 1);
            GC.SuppressFinalize(obj);
            return obj;
        }

        try
        {
            var player = Subject("Traveler");
            var actor = Subject(chinese ? "{{Y|绒尾}}" : "{{Y|Fuzz Tail}}");
            game.Player._Body = player;
            var first = new Faction("VisageA", DisplayName: chinese ? "{{C|甲派}}" : "{{C|Alpha}}") { FormatWithArticle = true };
            var second = new Faction("VisageB", DisplayName: chinese ? "朱砂派" : "Zulu") { FormatWithArticle = true };
            var hidden = new Faction("VisageHidden", Visibility: false, DisplayName: "Hidden");
            var cult = new Faction("SultanCult1");
            const string rawCult = "Cult of 伊沙尔";
            game.StringGameState = new Dictionary<string, string> { ["CultDisplayName_SultanCult1"] = rawCult };
            game.sultanHistory = new History(7);
            game.sultanHistory.CreateEntity("visage-cult", 0).ApplyEvent(new SetEntityProperties(new Dictionary<string, string> {
                ["isCandidate"] = "true", ["period"] = "1", ["name"] = "伊沙尔", ["nameRoot"] = "伊沙尔", ["cultName"] = rawCult,
            }, new Dictionary<string, string>()));
            string Name(Faction faction) => chinese && faction == cult ? "伊沙尔教团" : faction.DisplayName;
            var factions = new List<Faction> { second, cult, hidden, first };
            var ordered = factions.Where(faction => faction.Visible).OrderBy(faction => faction.DisplayName).ToArray();
            table.SetValue(null, factions.ToDictionary(faction => faction.Name));
            list.SetValue(null, factions);
            Hook(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.PickOption)), nameof(CaptureVisageMenu));
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.IsVisible), Type.EmptyTypes), nameof(VisageVisibility));
            Hook(AccessTools.DeclaredMethod(typeof(Messaging), "HandleMessage", new[] {
                typeof(GameObject), typeof(string), typeof(char), typeof(bool), typeof(bool), typeof(GameObject), typeof(GameObject), typeof(string), typeof(string),
            }), nameof(CaptureVisageNotice));
            var device = new CyberneticsHolographicVisage { ParentObject = Subject("holographic visage") };
            string Notice(GameObject subject, Faction faction) => chinese
                ? "流光掠过，" + (subject == player ? "你" : "{{Y|绒尾}}") + "的面容化成了" + Name(faction) + "所喜爱的模样。" + StatusMark
                : "In a glissade of light, " + subject.poss("visage") + " morphs into an image pleasing to " + faction.GetFormattedName() + ".";

            foreach (int answer in new[] { 1, 2, 3, 0, -1 })
            {
                const int seed = 29;
                Stat.Rnd = new Random(seed);
                var reference = new Random(seed);
                visageAnswer = answer;
                visageMenu = default;
                visageNotice = default;
                var selection = answer == 0 ? null : ordered[(answer < 0 ? reference.Next(1, ordered.Length + 1) : answer) - 1];
                select.Invoke(device, new object[] { player });
                Check(visageMenu.Title == (chinese ? "选择全息伪装要模拟的派系。" + StatusMark : "Choose a model faction for your holographic glamour.")
                    && visageMenu.Options.SequenceEqual(new[] { chinese ? "无" + StatusMark : "none" }.Concat(ordered.Select(Name)))
                    && cult.DisplayName == rawCult
                    && device.Faction == selection?.Name && Stat.Rnd.Next() == reference.Next(),
                    "The original visage picker lost order, faction identity, or random selection: " + visageMenu.Title);
                Check(selection == null ? visageNotice == default : visageNotice == (player, Notice(player, selection), ' ', true, false),
                    "The original visage notice changed its actor, faction or dialog routing: " + visageNotice);
                var description = new GetShortDescriptionEvent { Object = device.ParentObject };
                device.HandleEvent(description);
                string shown = description.Postfix.ToString();
                Check(selection == null ? shown == "" : shown.Contains("{{rules|") && shown.Contains(chinese
                    ? "与" + Name(selection) + "的声望+200" + StatusMark : "+200 reputation with " + selection.GetFormattedName()),
                    "The visage inspection lost the reputation and faction: " + shown);
            }
            foreach (bool visible in new[] { true, false })
            {
                visageVisible = visible;
                visageNotice = default;
                visageMenu = default;
                select.Invoke(device, new object[] { actor });
                var selection = ordered.Single(faction => faction.Name == device.Faction);
                Check(visageMenu == default && (visible ? visageNotice == (actor, Notice(actor, selection), ' ', true, false) : visageNotice == default),
                    "The original NPC visibility or random choice path changed: " + visageNotice);
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            table.SetValue(null, oldTable);
            list.SetValue(null, oldList);
            game.Player._Body = oldPlayer;
            Stat.Rnd = oldRandom;
            game.sultanHistory = oldHistory;
            game.StringGameState = oldStrings;
            visageNotice = default;
            visageMenu = default;
        }
        System.Console.WriteLine("Holographic visage: original option order, none, cancel RNG, visible and hidden NPCs, colored names and inspection reputation.");
    }

    private static void VerifyPitInspection(bool chinese)
    {
        const string description = "Ground material splinters and opens onto a void.";
        var zone = new Zone(10, 10) { ZoneID = "JoppaWorld.1.1.1.1.10" };
        var cell = zone.GetCell(4, 4);
        GameObject Terrain(string blueprint, Cell location = null)
        {
            var obj = new GameObject { Render = new Render { DisplayName = blueprint }, GenderName = "neuter" };
            obj.SetBlueprint(new GameObjectBlueprint { Name = blueprint, Tags = new Dictionary<string, string>() });
            obj.Physics = new Physics { ParentObject = obj, _CurrentCell = location ?? cell, Takeable = false };
            GC.SuppressFinalize(obj);
            return obj;
        }

        var pit = Terrain("Pit");
        var material = pit.AddPart(new PitMaterial { ParentObject = pit }, DoRegistration: false);
        var detail = pit.AddPart(new Description { ParentObject = pit }, DoRegistration: false);
        var stairs = pit.AddPart(new StairsDown { ParentObject = pit }, DoRegistration: false);
        var down = AccessTools.DeclaredMethod(typeof(Cell), nameof(Cell.GetCellFromDirection), new[] { typeof(string), typeof(bool) });
        var fixture = new Harmony("hallelujahjeff.qud.zh.pit.inspection.fixture");
        var oldManager = The.Game.ZoneManager;
        fixture.Patch(down, prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(NoPitBelow))));
        try
        {
            The.Game.ZoneManager = new ZoneManager { ActiveZone = zone };
            foreach (bool center in new[] { false, true })
            {
                if (center)
                    foreach (string direction in Directions.DirectionList)
                    {
                        Cell adjacent = cell.GetCellFromDirection(direction);
                        adjacent.Objects.Add(Terrain("Pit", adjacent));
                    }
                string raw = center ? "open air" : "craggy ledge";
                string expected = chinese ? (center ? "空中" : "嶙峋的崖沿") + StatusMark : raw;
                foreach (string command in new[] { "FirmPitEdges", "PaintPitEdges" })
                {
                    Check(material.FireEvent(Event.New(command)) && stairs.PullDown == center && pit.Render.DisplayName == raw,
                        "Pit painting changed its stored name, event result or descent flag.");
                    string visible = GetDisplayNameEvent.GetFor(pit, raw, NoColor: true, BaseOnly: true);
                    Check(visible == expected && GetDisplayNameEvent.GetFor(pit, raw, NoColor: true, BaseOnly: true, ForSort: true) == raw,
                        "The original pit name display or sort name changed: " + visible);
                    if (!center)
                    {
                        string shown = detail.GetShortDescription(AsIfKnown: true, NoConfusion: true);
                        Check(detail._Short == description && shown == (chinese ? "地面断裂，露出下方的深渊。" + StatusMark : description),
                            "The pit inspection did not preserve the stored base text: " + shown);
                    }
                }
            }
            var other = Terrain("OtherTerrain");
            other.Render.DisplayName = "craggy ledge";
            Check(GetDisplayNameEvent.GetFor(other, "craggy ledge", NoColor: true, BaseOnly: true) == "craggy ledge",
                "The pit display scope matched an unrelated object with an identical name.");
            VerifyShaftDisplay(chinese, stairs, Terrain("Shaft fixture traveler"), cell, fixture);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            The.Game.ZoneManager = oldManager;
        }
        System.Console.WriteLine("Pit inspection: both stock repaint routes preserve internal values and descent while localizing visible names and the ledge description.");
    }

    private static void VerifyReviewedDescriptions(bool chinese, string catalog, string stock)
    {
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        const string scope = "QudNativeReview Description Short";
        var patch = AccessTools.TypeByName(ns + "DescriptionDisplayPatch");
        if (patch == null)
            return;
        var call = AccessTools.Method(patch, "Project");
        Check(PatchProcessor.GetCurrentInstructions(AccessTools.Method(typeof(Description), nameof(Description.GetShortDescription)))
            .Count(op => op.Calls(call)) == 3, "Both unknown description branches and the known branch must bind.");
        var rows = XDocument.Load(catalog).Descendants("string").Where(node => (string)node.Attribute("Context") == scope)
            .ToDictionary(node => (string)node.Attribute("ID"), node => (string)node.Attribute("Value"));
        Check(rows.Count == 322, "The verified descriptions did not all enter the preview.");
        var prior = Gender.Genders;
        GameObject Actor(string name, string gender)
        {
            var result = new GameObject { Render = new Render { DisplayName = name }, GenderName = gender, PronounSetName = "" };
            GC.SuppressFinalize(result);
            result.SetBlueprint(new GameObjectBlueprint { Name = name });
            result.SetIntProperty("ProperNoun", 1);
            return result;
        }
        try
        {
            Gender.Genders = new StringMap<Gender> { ["neuter"] = prior["neuter"] };
            foreach (var (key, subject, obj, possessive, term, multiple, expected) in new[] {
                ("man", "he", "him", "his", "man", false, "他/他/他的/男子/这位"),
                ("woman", "she", "her", "her", "woman", false, "她/她/她的/女子/这位"),
                ("animal", "it", "it", "its", "person", false, "它/它/它的/人/这位"),
                ("they", "they", "them", "their", "person", false, "其人/其人/其/人/这位"),
                ("plural", "they", "them", "their", "people", true, "他们/他们/他们的/人/这些"),
            })
            {
                Gender.Genders[key] = new Gender(key, _Plural: multiple, _Subjective: subject, _Objective: obj,
                    _PossessiveAdjective: possessive, _PersonTerm: term);
                var actor = Actor("Fixture", key);
                const string raw = "=pronouns.Subjective=/=pronouns.objective=/=pronouns.Possessive=/=pronouns.personTerm=/=pronouns.This=";
                string tagged = raw.Replace("=/", ":reviewZhDescription=/").Replace("This=", "This:reviewZhDescription=");
                string original = GameText.VariableReplace(raw, actor);
                Check(original.StartsWith(char.ToUpperInvariant(subject[0]) + subject.Substring(1) + "/" + obj + "/" + char.ToUpperInvariant(possessive[0])
                        + possessive.Substring(1) + "/", StringComparison.Ordinal)
                    && GameText.VariableReplace(tagged, actor) == (chinese ? expected : original),
                    "A description pronoun failed its marked or original form: " + GameText.VariableReplace(tagged, actor));
            }

            var subjectActor = Actor("{{G|巡守}}", "woman");
            var description = new Description { ParentObject = subjectActor };
            foreach (var (raw, reviewed) in rows)
            {
                description._Short = raw;
                string preview = description.GetShortDescription(AsIfKnown: true, NoConfusion: true, Context: "Tinkering");
                string expected = GameText.VariableReplace(chinese ? reviewed : raw, subjectActor);
                Check(preview == expected && description._Short == raw, "The original craft preview or stored description changed.");
                if (chinese)
                {
                    Check(preview.EndsWith(StatusMark, StringComparison.Ordinal) && !preview.Contains("reviewZhDescription")
                        && !Regex.IsMatch(preview, @"\b(?:she|her|him|his|it|its|herself|himself|itself|yourself)\b",
                            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
                        "A reviewed description retained an English pronoun or an unresolved placeholder: " + preview);
                }
                Check(description.GetLongDescription() == expected
                    && description.GetShortDescription() == GameText.VariableReplace(raw, subjectActor),
                    "Inspect did not follow its display scope or changed an unscoped read.");
            }
            description._Short = "A player-authored description.";
            Check(description.GetLongDescription() == description._Short, "An unrelated description was changed.");
            foreach (var (raw, localized) in new[] {
                ("It's evil you.", "那是邪恶的你。"), ("It's shadow you.", "那是你的影子分身。"),
                ("It's negative you.", "那是反相的你。"), ("It's miniature you.", "那是缩小版的你。"),
                ("It's refracted you.", "那是你的折射分身。"),
                ("A custom description of her twin.", null),
            })
            {
                description._Short = raw;
                subjectActor.RemoveStringProperty("EvilTwin");
                string baseline = chinese && XRL.Language.Strings.TryGetString("QudNativeReview Description Short", raw, out string found)
                    ? found : raw;
                Check(description.GetLongDescription() == baseline && description.GetShortDescription(AsIfKnown: true, NoConfusion: true) == raw,
                    "A non-replica reused the new replica translation: " + description.GetLongDescription());
                subjectActor.SetStringProperty("EvilTwin", "true");
                string expected = chinese && localized != null ? localized + StatusMark : raw;
                Check(description.GetShortDescription(AsIfKnown: true, NoConfusion: true) == expected
                    && description.GetLongDescription() == (localized == null ? baseline : expected) && description._Short == raw,
                    "The replica inspection lost the original description or its localized display: " + description.GetLongDescription());
            }
            subjectActor.RemoveStringProperty("EvilTwin");
            var construction = new XRL.World.Units.GameObjectCloneUnit();
            string constructionRule = chinese ? "生成时会在附近格子里出现一个复制体。" + StatusMark
                : "Spawns with a copy in a nearby cell";
            Check(construction.GetDescription() == constructionRule && construction.GetDescription(Inscription: true) == constructionRule,
                "The original construction copy unit lost its rule.");

            string Replace(string frame, string value) => frame.StartReplace().SetArgument("text", value).ToString();
            foreach (var (raw, expected) in new[] {
                ("Your {{y|罗盘}}", "你的{{y|罗盘}}"), ("his {{y|罗盘}}", "他的{{y|罗盘}}"),
                ("her {{y|罗盘}}", "她的{{y|罗盘}}"), ("its {{y|罗盘}}", "它的{{y|罗盘}}"),
                ("their {{y|罗盘}}", "其{{y|罗盘}}"), ("our {{y|罗盘}}", "我们的{{y|罗盘}}"),
                ("the {{G|守卫's}} {{y|罗盘}}", "{{G|守卫的}}{{y|罗盘}}"),
                ("{{G|狱卒s’}} {{y|罗盘}}", "{{G|狱卒s的}}{{y|罗盘}}"),
            })
            {
                if (chinese)
                    Check(Replace("=text|reviewZhOwnedReference=", raw) == expected, "An ownership name lost its color or noun: " + raw);
            }
            if (chinese)
            {
                Check(Replace("=text|reviewZhPossessive=", "{{G|守卫's}}") == "{{G|守卫的}}"
                    && Replace("=text|reviewZhPossessive=", "His") == "他的"
                    && Replace("=text|reviewZhPossessive=", "the") == "",
                    "The article-like owner fragment leaked an English form.");
                var held = Actor("{{Y|石筹}}", "animal");
                held.Physics = new Physics { ParentObject = held, InInventory = subjectActor };
                string owner = "=subject.reviewZhMessageSubject=".StartReplace().SetSubject(held).ToString();
                Check(owner == "{{G|巡守}}的{{Y|石筹}}", "An owned message subject lost its owner or colored item name: " + owner);
            }
            VerifyInspectionEntries(chinese, catalog, stock, Actor);
            VerifyEquipmentInspection(chinese, Actor("fixture gear", "neuter"));
            VerifyDeviceDetails(chinese, Actor);
            System.Console.WriteLine($"Reviewed descriptions: {rows.Count} original craft previews and inspections, five pronoun sets and ownership forms.");
        }
        finally
        {
            Gender.Genders = prior;
        }
    }

    private static void VerifyDeviceDetails(bool chinese, Func<string, string, GameObject> actor)
    {
        GameObject Item(string blueprint, string name = "fixture item")
        {
            var item = actor(blueprint, "neuter");
            item.RemoveIntProperty("ProperNoun");
            item.Render.ParentObject = item;
            item.Render.DisplayName = name;
            return item;
        }

        string Name(GameObject item, string basis = null)
        {
            var builder = DescriptionBuilder.Create();
            builder.Object = item;
            builder.AddBase(basis ?? item.Render.DisplayName);
            return builder.ToString();
        }

        foreach (var (blueprint, maker, form) in new (string, IPart, Action<IPart, string>)[] {
            ("Humor_Pseudopod", new Panhumor { Level = 2 }, (part, value) => ((Panhumor)part).Form = value),
            ("Gyrohumor_Pseudopod", new ElementalJelly { Level = 2 }, (part, value) => ((ElementalJelly)part).Form = value),
        })
        {
            var setup = AccessTools.DeclaredMethod(maker.GetType(), "SetupPod");
            var item = Item(blueprint);
            var damage = new ElementalDamage();
            item.AddPart(damage);
            foreach (var (state, key, raw, localized, thermal, shock) in new[] {
                ("Fire", "Fire", "{{R|flaming pseudopod}}", "{{R|烈焰伪足}}", true, false),
                ("Ice", "Cold", "{{C|hoary pseudopod}}", "{{C|霜白伪足}}", true, false),
                ("Acid", "Acid", "{{G|acidic pseudopod}}", "{{G|酸蚀伪足}}", false, false),
                ("Shocking", "Shock", "{{W|sparking pseudopod}}", "{{W|迸电伪足}}", false, true),
            })
            {
                form(maker, state);
                setup.Invoke(maker, new object[] { item });
                Check(Name(item) == (chinese ? localized + StatusMark : raw) && item.Render.DisplayName == raw
                    && damage.Attributes == key && item.HasPart<TemperatureOnHit>() == thermal && item.HasPart<DischargeOnHit>() == shock,
                    "Pseudopod display changed its form or hit behavior: " + Name(item));
            }
            item.SetIntProperty("Renamed", 1);
            Check(Name(item) == item.Render.DisplayName, "A manual pseudopod name was localized.");
        }

        const string heat = "{{R|di-thermo}} beam";
        const string cold = "{{C|di-thermo}} beam";
        var weapon = Item("Di-Thermo Beam", heat);
        weapon.Render.ColorString = "&R";
        var beam = new DiThermoBeam { ParentObject = weapon, HeatName = heat, ColdName = cold };
        foreach (bool flipped in new[] { true, false })
        {
            beam.FlipBeam(weapon);
            string color = flipped ? "C" : "R";
            Check(beam.Flipped == flipped && weapon.Render.DisplayName == (flipped ? cold : heat)
                && weapon.Render.ColorString == "&" + color && Name(weapon) == (chinese ? "{{" + color + "|双温}}光束" + StatusMark : weapon.Render.DisplayName),
                "The beam's original name and color change were not preserved: " + Name(weapon));
        }

        var prism = Item("Cyclopean Prism");
        var armor = new Armor();
        prism.AddPart(armor);
        new CyclopeanPrism { ParentObject = prism }.ResetPrism();
        Check(armor.Ego == 1 && armor.Willpower == -1 && prism.GetStringProperty("EquipmentFrameColors") == "KKKK"
            && Name(prism) == (chinese ? "{{K|紫红色}}棱镜" + StatusMark : "{{K|amaranthine}} prism"),
            "Resetting the prism lost its name or original properties.");

        foreach (var (blueprint, model, label, installed) in new[] {
            ("Gaslight Chisel", "chisel", "凿刀", "凿子"), ("Gaslight Dagger", "kris", "克里斯弯匕", "克里斯匕首"),
            ("Gaslight Sword", "flyssa", "弗利萨弯刀", "弗利萨刀"),
        })
        foreach (bool workshop in chinese ? new[] { false, true } : new[] { false })
        {
            string raw = workshop ? "气灯" + label : "gaslight " + model;
            string powered = workshop ? "{{gaslight|煤气灯}} " + installed : "{{gaslight|gaslight}} " + model;
            var item = Item(blueprint, raw);
            var light = new Gaslight { ParentObject = item, ChargedName = powered, UnchargedName = raw };
            item.AddPart(light);
            var nameEvent = new GetDisplayNameEvent { AsIfKnown = true };
            nameEvent.DB.Object = item;
            nameEvent.DB.AddBase(raw);
            light.HandleEvent(nameEvent);
            Check(Name(item) == (chinese ? "气灯" + label + StatusMark : raw)
                && nameEvent.DB.ToString() == (chinese ? "{{gaslight|气灯}}" + label + StatusMark : powered)
                && item.Render.DisplayName == raw && light.ChargedName == powered && light.UnchargedName == raw,
                "Gaslight name lost its original states or charging color: " + nameEvent.DB.ToString());
        }

        var basilisk = Item("Molting Basilisk");
        var hide = new Description();
        basilisk.AddPart(hide);
        basilisk.Brain = new Brain { ParentObject = basilisk };
        var molt = new MoltingBasilisk { ParentObject = basilisk };
        foreach (bool living in new[] { false, true })
        {
            basilisk.Brain.Kill = living ? new Kill { Target = prism } : null;
            molt.SyncState();
            string text = hide.GetShortDescription(AsIfKnown: true, NoConfusion: true);
            string expectedName = chinese ? (living ? "蜕皮的蛇怪" : "蜕皮的蛇怪躯壳") + StatusMark
                : living ? "molting basilisk" : "molting basilisk husk";
            Check(Name(basilisk) == expectedName && basilisk.GetIntProperty("HideCon") == (living ? 0 : 1)
                && text.Contains(chinese ? (living ? "石英鳞片" : "蜕下的皮") : living ? "quartz scales" : "sloughed off skin")
                && text.Contains(StatusMark) == chinese && !text.Contains("=pronouns"),
                "The basilisk changed its state or leaked an unrendered description: " + Name(basilisk) + " / "
                + basilisk.Render.DisplayName + " / " + basilisk.GetIntProperty("HideCon") + " / " + text);
        }

        var liquidField = AccessTools.Field(typeof(LiquidVolume), "_Liquids");
        var oldLiquids = liquidField.GetValue(null);
        var factionField = AccessTools.Field(typeof(Factions), "FactionTable");
        var oldFactions = factionField.GetValue(null);
        try
        {
            var cloning = new BaseLiquid { ID = "cloning", Blueprint = Blank<LiquidBlueprint>() };
            cloning.Blueprint.DisplayName = "{{C|cloning draught}}";
            liquidField.SetValue(null, new StringMap<BaseLiquid> { ["cloning"] = cloning });
            var item = Item("Regen Tank");
            var tank = new RegenTank { ParentObject = item, ChargeUse = 0, MustBeUnderstood = false };
            string rules = tank.RulesDescription;
            foreach (var (volume, concentration, clone, first, second, label1, label2) in new[] {
                (50, 1000, 0, 2, 2, "{{K|液罐未满}}", "{{K|液罐未满}}"),
                (100, 500, 0, 3, 3, "{{R|混合物不合要求}}", "{{R|混合物不合要求}}"),
                (100, 1000, 0, 1, 4, "{{G|就绪}}", "{{K|克隆药剂不足}}"),
                (100, 990, 10, 1, 1, "{{G|就绪}}", "{{G|就绪}}"),
            })
            {
                item.LiquidVolume = new LiquidVolume { ParentObject = item, Volume = volume };
                item.LiquidVolume.ComponentLiquids.Add("convalessence", concentration);
                if (clone > 0)
                    item.LiquidVolume.ComponentLiquids.Add("cloning", clone);
                string raw1 = tank.GetRejuvenationStatusString();
                string raw2 = tank.GetLimbRegenerationStatusString();
                var look = new GetShortDescriptionEvent();
                tank.HandleEvent(look);
                string expected = chinese ? "\n\n{{C|恢复状态：}}" + label1 + StatusMark + "\n{{C|肢体再生状态：}}" + label2 + StatusMark
                    : "\n\n" + tank.RejuvenationStatusLine + raw1 + "\n" + tank.LimbRegenerationStatusLine + raw2;
                Check(tank.GetRejuvenationStatus() == first && tank.GetLimbRegenerationStatus() == second
                    && look.Base.ToString() == expected && look.Postfix.ToString().Contains(chinese ? "100 特拉姆" : rules)
                    && tank.RulesDescription == rules && item.LiquidVolume.Volume == volume,
                    "The tank changed its original status or contents: " + look.Base);
            }
            tank.RejuvenationStatusLine = "";
            tank.LimbRegenerationStatusLine = "Fixture status: ";
            tank.RulesDescription = "custom rule";
            var custom = new GetShortDescriptionEvent();
            tank.HandleEvent(custom);
            Check(custom.Base.ToString() == "\n\nFixture status: " + tank.GetLimbRegenerationStatusString()
                && custom.Postfix.ToString().Contains("custom rule"), "A custom or disabled tank label was changed.");

            factionField.SetValue(null, new Dictionary<string, Faction> { ["Templar"] = new Faction { Name = "Templar", DisplayName = "Putus Templar", FormatWithArticle = true } });
            var banner = new Banner { ParentObject = Item("Banner of the Holy Rhombus"), Effect = "WarTrance", Faction = "Templar" };
            var description = new GetShortDescriptionEvent();
            banner.HandleEvent(description);
            string shown = description.Postfix.ToString();
            Check(chinese ? shown.Contains("普图斯圣殿骑士团") && shown.Contains("{{r|战斗狂热}}") && shown.Contains(StatusMark) && !shown.Contains("the ")
                    : shown.Contains("the Putus Templar") && shown.Contains("{{r|war trance}}") && !shown.Contains(StatusMark),
                "Banner lost effect or faction markup: " + shown);
            var name = new GetDisplayNameEvent();
            banner.HandleEvent(name);
            Check(name.DB.ContainsKey(chinese ? "{{y|[{{K|已收起}}]}}" + StatusMark : "{{y|[{{K|furled}}]}}"), "The furled banner lost its color indicator.");
            banner.ParentObject.Physics = new Physics { ParentObject = banner.ParentObject, _Equipped = prism };
            name = new GetDisplayNameEvent();
            banner.HandleEvent(name);
            Check(name.DB.ContainsKey(chinese ? "{{y|[{{g|已升起}}]}}" + StatusMark : "{{y|[{{g|raised}}]}}"), "The raised banner lost its color indicator.");
            if (chinese)
            {
                Factions.Get("Templar").DisplayName = "普图斯圣殿骑士团";
                var fresh = new Banner { ParentObject = banner.ParentObject, Effect = "WarTrance", Faction = "Templar" };
                description = new GetShortDescriptionEvent();
                fresh.HandleEvent(description);
                Check(description.Postfix.ToString() == shown, "The installed faction name retained an English article: " + description.Postfix);
            }
        }
        finally
        {
            liquidField.SetValue(null, oldLiquids);
            factionField.SetValue(null, oldFactions);
        }
        Console.WriteLine("Device inspection: regeneration status and mixture, banner effect, and stock generated equipment and creature names.");
    }

    private sealed class InspectionFixtureEffect : Effect
    {
        internal string Text;
        internal bool Hidden;
        internal int Reads;
        public override bool SuppressInLookDisplay() => Hidden;
        public override string GetDescription() { Reads++; return Text; }
    }

    private sealed class ImplantDescriptionFixture : IPart
    {
        internal string Replacement;
        internal string AdditionalText = "{{C|Additional implant feature.}}";
        internal int Calls;

        public override bool HandleEvent(GetCyberneticsBehaviorDescriptionEvent e)
        {
            Calls++;
            if (Replacement != null)
                e.Description = Replacement;
            e.Add(AdditionalText);
            return true;
        }
    }

    private sealed class ImplantComputeFixture : IPart
    {
        internal int Amount;
        internal int Calls;
        public override int Priority => int.MinValue;

        public override bool HandleEvent(GetAvailableComputePowerEvent e)
        {
            Calls++;
            e.Amount += Amount;
            return true;
        }
    }

    private static void VerifyEquipmentInspection(bool chinese, GameObject gear)
    {
        string Describe(IPart part)
        {
            var e = new GetShortDescriptionEvent { Object = gear };
            e.Postfix.Append("prior");
            part.HandleEvent(e);
            return e.Postfix.ToString();
        }
        string Rule(string zh, string en) => "\n{{rules|" + (chinese ? zh + StatusMark : en) + "}}";
        var armor = new Armor { ParentObject = gear };
        foreach (var (avAverage, dvAverage, av, dv, zh, en) in new[] {
            (true, true, 1, 2, "护甲值和闪避值加成", "AV and DV bonuses are"),
            (true, true, -1, -2, "护甲值和闪避值减益", "AV and DV penalties are"),
            (true, true, 1, -2, "对护甲值和闪避值的修正", "AV and DV modifiers are"),
            (true, false, 1, 0, "护甲值加成", "AV bonus is"), (true, false, -1, 0, "护甲值减益", "AV penalty is"),
            (false, true, 0, 1, "闪避值加成", "DV bonus is"), (false, true, 0, -1, "闪避值减益", "DV penalty is"),
        })
        {
            (armor.AVAveraged, armor.DVAveraged, armor._AV, armor._DV) = (avAverage, dvAverage, av, dv);
            string item = zh.StartsWith("对", StringComparison.Ordinal) ? "这件物品" : "这件物品的";
            string expected = "prior" + Rule(item + zh + "正在同类部位之间平均分摊。",
                "This item's " + en + " being averaged across all body parts of the same type.");
            Check(Describe(armor) == expected, "Armor lost an averaging rule or its color: " + Describe(armor));
        }
        armor.Describe = false;
        Check(Describe(armor) == "prior", "Disabled armor acquired a description.");
        armor.Describe = true;
        armor.AVAveraged = armor.DVAveraged = false;
        armor.Heat = 4;
        armor.Cold = -3;
        armor.Elec = 4;
        armor.Acid = -3;
        armor.MA = 4;
        armor.Strength = armor.Agility = armor.Toughness = armor.Intelligence = armor.Willpower = armor.Ego = 1;
        armor.SpeedBonus = 2;
        armor.CarryBonus = -17;
        armor.ToHit = 1;
        string armorText = "prior" + string.Concat(new[] {
            ("R", "+4", "高温抗性", "Heat Resistance"), ("c", "-3", "寒冷抗性", "Cold Resistance"),
            ("W", "+4", "电击抗性", "Electrical Resistance"), ("g", "-3", "酸蚀抗性", "Acid Resistance"),
            ("C", "+4", "精神护甲", "MA"), ("C", "+1", "力量", "Strength"), ("C", "+1", "敏捷", "Agility"),
            ("C", "+1", "体质", "Toughness"), ("C", "+1", "智力", "Intelligence"),
            ("C", "+1", "意志", "Willpower"), ("C", "+1", "自我", "Ego"), ("C", "+2", "行动速度", "Quickness"),
            ("R", "-17%", "负重上限", "carry capacity"), ("C", "+1", "近战命中", "to hit in melee"),
        }.Select(entry => "\n{{" + entry.Item1 + "|" + entry.Item2 + " "
            + (chinese ? entry.Item3 + StatusMark : entry.Item4) + "}}"));
        Check(Describe(armor) == armorText, "Armor bonuses lost a signed value, percentage, label, color or order: " + Describe(armor));
        var shield = new XRL.World.Parts.Shield { ParentObject = gear };
        Check(Describe(shield) == "prior\n{{rules|" + (chinese ? "盾牌只在你成功格挡攻击时提供护甲值。"
                : "Shields only grant their AV when you successfully block an attack.") + "}}",
            "The shield rule is not supplied by the original localized lookup: " + Describe(shield));

        var gearName = chinese ? "{{C|奇塔}}" : "{{C|Gita}}";
        var smart = new SmartItem { ParentObject = gear, Name = gearName };
        var factionTable = AccessTools.Field(typeof(Factions), "FactionTable");
        object originalFactions = factionTable.GetValue(null);
        var registry = AccessTools.Field(typeof(LiquidVolume), "_Liquids");
        object originalLiquids = registry.GetValue(null);
        const string factionId = "FixtureGuild";
        var faction = new Faction(factionId) { DisplayName = chinese ? "{{G|铸炉工会}}" : "{{G|foundry guild}}", FormatWithArticle = true };
        string liquid = chinese ? "{{B|淡水}}" : "{{B|water}}";
        var water = new BaseLiquid { ID = "water", Blueprint = Blank<LiquidBlueprint>() };
        water.Blueprint.DisplayName = liquid;
        try
        {
            factionTable.SetValue(null, new Dictionary<string, Faction> { [factionId] = faction });
            registry.SetValue(null, new StringMap<BaseLiquid> { ["water"] = water });
            smart.Likes.AddRange(new[] { "faction:" + factionId, "drink:water", "violence:null" });
            smart.Dislikes.AddRange(new[] { "drink:custom-liquid", "authored preference" });
            string names = faction.GetFormattedName();
            string both = chinese ? "\n{{R|" + gearName + "喜欢" + names + "、使用者饮用" + liquid
                    + "、暴力行为，厌恶使用者饮用custom-liquid、authored preference。}}" + StatusMark
                : "\n&R" + gearName + " likes " + names + ", when its wielder drinks water and violence; and hates "
                    + "when its wielder drinks custom-liquid and authored preference.";
            foreach (var (score, feeling, translated) in new[] {
                (-200, "hates you", "憎恨你"), (-100, "dislikes you", "不喜欢你"),
                (0, "feels neutral towards you", "对你态度中立"), (100, "likes you", "喜欢你"), (200, "loves you", "爱戴你"),
            })
            {
                smart.FeelingTowardsPlayer = score;
                string first = chinese ? "\n{{R|" + gearName + "具有自我意识，" + translated + "。}}" + StatusMark
                    : "\n{{R|" + gearName + gear.Is + " sentient and " + gear.it + " " + feeling + ".}}";
                Check(Describe(smart) == "prior" + first + both,
                    "Sentient gear changed the original attitude, names, colors or order: " + Describe(smart));
            }
            foreach (var (like, dislike) in new[] { (true, false), (false, true), (false, false) })
            {
                smart.Likes.Clear();
                smart.Dislikes.Clear();
                if (like) smart.Likes.Add("violence:null");
                if (dislike) smart.Dislikes.Add("violence:null");
                using var builder = TextBuilder.Get();
                string shown = smart.AppendLikesAndDislikes(builder);
                string text = like ? "喜欢暴力行为。" : dislike ? "厌恶暴力行为。" : "暂无明确的喜恶。";
                string en = "\n&R" + gearName + " likes " + (like ? "violence" : "")
                    + "; and hates " + (dislike ? "violence" : "") + ".";
                Check(shown == (chinese ? "\n{{R|" + gearName + text + "}}" + StatusMark : en) && builder.ToString() == shown,
                    "Sentient gear lost an optional list or append result: " + shown);
            }
            foreach (bool sort in new[] { false, true })
            {
                var e = new GetDisplayNameEvent { Object = gear, AsIfKnown = true, ForSort = sort };
                e.DB.AddBase("fixture");
                smart.HandleEvent(e);
                Check(e.DB.ToString().Contains("{{R|" + gearName + "}}" + (chinese && !sort ? "·" : " the")),
                    "Sentient gear changed the name color or the stock sort adjective: " + e.DB);
            }
        }
        finally
        {
            factionTable.SetValue(null, originalFactions);
            registry.SetValue(null, originalLiquids);
        }
        System.Console.WriteLine("Equipment inspection: seven armor rules, fourteen signed bonus lines, shield rule, five sentient attitudes, optional preferences and sort names.");
    }

    private static void VerifyInspectionEntries(bool chinese, string catalog, string stock, Func<string, string, GameObject> Actor)
    {
        const string scope = "QudL10n.ItemEquipment.CyberneticBehavior.";
        var entries = XDocument.Load(catalog).Descendants("string").Where(node =>
            ((string)node.Attribute("Context"))?.StartsWith(scope, StringComparison.Ordinal) == true).ToArray();
        if (entries.Length == 0)
            return;
        Check(entries.Length == 77, "Expected all 77 verified implant behavior bases.");
        var target = AccessTools.Method(typeof(CyberneticsBaseItem), nameof(CyberneticsBaseItem.HandleEvent), new[] { typeof(GetShortDescriptionEvent) });
        var patch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.ImplantBehaviorDescriptionPatch");
        Check(PatchProcessor.GetCurrentInstructions(target).Count(op => op.Calls(AccessTools.Method(patch, "Project"))) == 1,
            "Implant display did not bind to the original behavior event result.");

        var creature = Actor(chinese ? "巡守" : "guard", "male");
        var gender = new Gender("male");
        Gender.Genders[gender.Name] = gender;
        var body = new Body { ParentObject = creature };
        var feature = Actor(chinese ? "{{G|角}}" : "{{G|horn}}", "neuter");
        feature.SetIntProperty("ShowAsPhysicalFeature", 1);
        var item = Actor(chinese ? "{{y|披肩}}" : "{{y|shawl}}", "neuter");
        body._Body = new BodyPart { Type = "Body", ParentBody = body, _Equipped = feature, Parts = new List<BodyPart> {
            new BodyPart { Type = "Back", ParentBody = body, _Equipped = item },
        } };
        creature.Body = body;
        var known = new Trance { Object = creature };
        var hidden = new InspectionFixtureEffect { Text = "Hidden effect text", Hidden = true };
        var empty = new InspectionFixtureEffect { Text = "" };
        var foreign = new InspectionFixtureEffect { Text = "{{C|Custom effect text}}" };
        creature.Effects.Add(known);
        creature.Effects.Add(hidden);
        creature.Effects.Add(empty);
        creature.Effects.Add(foreign);
        var description = new Description { ParentObject = creature, _Short = "Fixture description." };
        bool oldDisplay = Gender.EnableDisplay;
        try
        {
            Gender.EnableDisplay = true;
            string result = description.GetLongDescription();
            string genderText = chinese ? "性别：男性" + StatusMark : "Gender: male";
            string features = chinese ? "体貌特征：" : "Physical Features: ";
            string equipped = chinese ? "已装备：" : "Equipped: ";
            string effect = chinese ? "神游恍惚" + StatusMark : "entranced";
            int[] offsets = new[] { genderText, features, equipped, effect, foreign.Text }
                .Select(text => result.IndexOf(text, StringComparison.Ordinal)).ToArray();
            Check(offsets.All(i => i >= 0) && offsets.SequenceEqual(offsets.OrderBy(i => i))
                && result.Contains(feature.Render.DisplayName) && result.Contains(item.Render.DisplayName)
                && !result.Contains(hidden.Text) && hidden.Reads == 0 && empty.Reads == 1 && foreign.Reads == 1,
                "Inspect changed the order, visibility, markup or original call count: " + result);
            gender.Generated = true;
            Check(description.GetLongDescription().Contains(chinese ? "性别：male" + StatusMark : genderText),
                "Inspect renamed a generated gender label.");
            Gender.EnableDisplay = false;
            Check(!description.GetLongDescription().Contains(chinese ? "性别：" : "Gender:"), "Inspect showed a disabled gender line.");
            Gender.EnableDisplay = true;
            creature.SetIntProperty("HideCon", 1);
            result = description.GetLongDescription();
            Check(!result.Contains(features) && !result.Contains(equipped) && !result.Contains(chinese ? "性别：" : "Gender:") && result.Contains(effect),
                "Inspect violated the original body visibility gate.");
        }
        finally
        {
            Gender.EnableDisplay = oldDisplay;
        }

        string RenderImplant(CyberneticsBaseItem implant)
        {
            var e = new GetShortDescriptionEvent { Object = implant.ParentObject };
            Check(implant.HandleEvent(e), "The original implant description event changed its result.");
            return e.Postfix.ToString();
        }
        foreach (var row in entries)
        {
            string blueprint = ((string)row.Attribute("Context"))[scope.Length..];
            string raw = (string)row.Attribute("ID");
            string display = (string)row.Attribute("Value");
            var implant = new CyberneticsBaseItem { ParentObject = Actor(blueprint, "neuter"), BehaviorDescription = raw, Cost = 3 };
            Check(RenderImplant(implant).StartsWith("\n{{rules|" + (chinese ? display + raw[raw.TrimEnd('\r', '\n').Length..] : raw) + "}}", StringComparison.Ordinal)
                && implant.BehaviorDescription == raw, "Original implant behavior did not match its reviewed blueprint and text: " + blueprint);
        }

        var different = Actor("CherubicVisage", "neuter");
        different.SetIntProperty("ProperNoun", 0);
        different.Physics = new Physics { ParentObject = different };
        different.GetBlueprint().Tags.Add("CyberneticsDestroyOnRemoval", "true");
        var part = new CyberneticsBaseItem { ParentObject = different, BehaviorDescription = "+1 Ego", Cost = 3 };
        var extension = new ImplantDescriptionFixture { ParentObject = different };
        different.AddPart(extension, DoRegistration: false);
        different.RegisterEvent(extension, PooledEvent<GetCyberneticsBehaviorDescriptionEvent>.ID);
        part.Slots = "Body,Head,Back,Face,Feet,Hands,Arm";
        string text = RenderImplant(part);
        Check(text.Contains(chinese ? "可植入部位：躯干、头部、背部、面部、双脚、双手、手臂" + StatusMark
                    : "Target body parts: Body, Head, Back, Face, Feet, Hands, Arm")
            && text.Contains(chinese ? "所需许可点数：3" + StatusMark : "License points: 3")
            && text.Contains(chinese ? "卸除即毁。" + StatusMark : "Destroyed when uninstalled.")
            && text.Contains(chinese ? "仅兼容真裔基因型" + StatusMark : "Only compatible with True Kin genotypes")
            && text.Contains((chinese ? "+1 自我" + StatusMark : "+1 Ego") + "\n{{C|Additional implant feature.}}")
            && extension.Calls == 1 && part.Slots == "Body,Head,Back,Face,Feet,Hands,Arm",
            "Implant rules lost a slot, cost, suffix, markup or original event count: " + text);
        extension.Replacement = "Replacement implant text";
        part.Slots = "Face";
        text = RenderImplant(part);
        Check(text.Contains("Replacement implant text\n{{C|Additional implant feature.}}") && !text.Contains("+1")
            && text.Contains(chinese ? "可植入部位：面部" + StatusMark : "Target body parts: Face"),
            "The original event replaced the description, but inspect changed it or lost the single slot: " + text);
        part.Slots = "";
        Check(!RenderImplant(part).Contains(chinese ? "可植入部位：" : "Target body parts:"), "An implant with no slot acquired a slot line.");
        var name = new GetDisplayNameEvent { Object = different, AsIfKnown = true };
        name.DB.AddBase("fixture");
        name.AddAdjective("before", 20);
        part.HandleEvent(name);
        name.AddAdjective("after", 60);
        Check(name.DB.ToString().Contains(chinese ? "before [{{W|义体" + StatusMark + "}}] - after" : "before [{{W|Implant}}] - after"),
            "The implant prefix lost its label, color or original order: " + name.DB);
        VerifyDynamicImplants(chinese, catalog, stock, Actor, RenderImplant);
        VerifySoftwareNames(chinese, catalog, Actor);
        VerifyDeploymentNames(chinese, catalog, Actor);

        var game = XRLCore.Core.Game;
        var oldState = game.StringGameState;
        try
        {
            game.StringGameState = new Dictionary<string, string>();
            foreach (bool painted in new[] { false, true })
            foreach (bool unknown in new[] { false, true })
            foreach (bool marred in new[] { false, true })
            {
                game.StringGameState["SultanTerm"] = unknown ? "freeholder" : "sultan";
                string story = marred ? null : chinese ? "{{Y|他修好了一座桥。}}〔本轮〕" : "{{Y|He repaired a bridge.}}";
                IPart decoration = painted ? new ModPainted { ParentObject = different, Sultan = "Resheph", Painting = story }
                    : new ModEngraved { ParentObject = different, Sultan = "Resheph", Engraving = story };
                IShortDescriptionEvent e;
                if (unknown)
                {
                    var evt = new GetUnknownShortDescriptionEvent { Object = different };
                    decoration.HandleEvent(evt);
                    e = evt;
                }
                else
                {
                    var evt = new GetShortDescriptionEvent { Object = different };
                    decoration.HandleEvent(evt);
                    e = evt;
                }
                string heading = chinese ? painted ? "彩绘：" : "镌刻：" : painted ? "Painted:" : "Engraved:";
                string owner = chinese ? (unknown ? "自由民" : "苏丹") + "{{magenta|雷谢夫}}" : (unknown ? "freeholder" : "sultan") + " {{magenta|Resheph}}";
                string scene = marred ? chinese ? "〈因磨损已无法辨认〉" : "<marred and unreadable>"
                    : chinese ? "{{Y|他修好了一座桥。}}" : story;
                text = e.Postfix.ToString();
                Check(text.StartsWith("\n{{rules|" + heading, StringComparison.Ordinal) && text.Contains(owner)
                    && text.Contains("\n\n" + scene + (chinese ? StatusMark : "") + "}}") && !text.Contains("〔本轮〕"),
                    "A known or unknown decoration lost its historic term, credited name, story or color: " + text);
            }
        }
        finally
        {
            game.StringGameState = oldState;
        }
        System.Console.WriteLine("Inspect additions: 77 implant behavior descriptions, seven body slots, effect ordering, gender and eight historic decorations.");
    }

    private static void VerifyDynamicImplants(bool chinese, string catalog, string stock, Func<string, string, GameObject> Actor,
        Func<CyberneticsBaseItem, string> render)
    {
        const string scope = "QudL10n.ItemEquipment.CyberneticRules";
        if (!XDocument.Load(catalog).Descendants("string").Any(node => (string)node.Attribute("Context") == scope))
            return;
        var wearer = Actor("Fixture wearer", "neuter");
        wearer.Physics = new Physics { ParentObject = wearer };
        var power = new ImplantComputeFixture { ParentObject = wearer };
        wearer.AddPart(power, DoRegistration: false);
        wearer.RegisterEvent(power, SingletonEvent<GetAvailableComputePowerEvent>.ID);
        int id = PooledEvent<GetCyberneticsBehaviorDescriptionEvent>.ID;
        var cascade = AccessTools.Field(typeof(GameObject), "PartsCascade");
        var part = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.ImplantStasisDescriptionPatch");
        foreach (var (method, adapter) in new[] {
            (AccessTools.Method(typeof(CyberneticsStasisArena), nameof(CyberneticsStasisArena.HandleEvent), new[] { typeof(GetCyberneticsBehaviorDescriptionEvent) }), "Arena"),
            (AccessTools.Method(typeof(CyberneticsStasisEntangler), nameof(CyberneticsStasisEntangler.GetBehaviorDescription)), "Entangler"),
        })
            Check(PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(AccessTools.Method(part, adapter))) == 1,
                "The original stasis display did not bind: " + method);

        CyberneticsBaseItem Build(IPart producer, bool installed = false)
        {
            var item = Actor(producer.GetType().Name, "neuter");
            item.Physics = new Physics { ParentObject = item };
            var implant = new CyberneticsBaseItem { ParentObject = item, ImplantedOn = installed ? wearer : null, BehaviorDescription = "Fixture base." };
            item.AddPart(implant, DoRegistration: false);
            producer.ParentObject = item;
            item.AddPart(producer, DoRegistration: false);
            item.RegisterEvent(producer, id);
            cascade.SetValue(item, 0);
            return implant;
        }

        void VerifyLine(CyberneticsBaseItem implant, string expected, bool append)
        {
            string result = render(implant);
            Check(result.StartsWith("\n{{rules|" + (append ? "Fixture base.\n" : "") + expected + "}}", StringComparison.Ordinal)
                && implant.BehaviorDescription == "Fixture base.", "The original implant event produced a wrong description: " + result);
        }

        foreach (var (category, label) in new[] { ("ammo and energy cells", "弹药与电池"), ("pistols", "手枪"), ("rifles", "步枪"),
            ("melee weapons", "近战武器"), ("grenades", "手榴弹"), ("tonics", "药剂"), ("utility", "实用道具"),
            ("armor", "护甲"), ("heavy weapons", "重型武器") })
        foreach (var (max, tier, localized) in new[] { (3, "low tier", "低阶"), (5, "mid tier", "中阶"), (7, "high tier", "高阶") })
        foreach (bool append in new[] { false, true })
        {
            var producer = new CyberneticsSchemasoft { Category = category, MaxTier = max, AddOn = append };
            VerifyLine(Build(producer), chinese ? $"你将获得{label}类别的全部图纸，最高可到{localized}。" + StatusMark
                : $"You gain access to every schematic of {tier} {category}.", append);
        }
        VerifyLine(Build(new CyberneticsSchemasoft { Category = "custom fixture", MaxTier = 5 }),
            "You gain access to every schematic of mid tier custom fixture.", false);

        var factoryField = AccessTools.Field(typeof(SkillFactory), "_Factory");
        var originalFactory = factoryField.GetValue(null);
        try
        {
            var factory = (SkillFactory)Activator.CreateInstance(typeof(SkillFactory), nonPublic: true);
            factory.SkillByClass.Add("FixtureTree", new SkillEntry { Name = "Rifles", BaseDisplayName = chinese ? "步枪" : null });
            factory.PowersByClass.Add("FixtureSingle", new PowerEntry { Name = "Tinker I" });
            factoryField.SetValue(null, factory);
            foreach (bool append in new[] { false, true })
            {
                foreach (bool tree in new[] { false, true })
                {
                    IPart producer = tree ? new CyberneticsTreeSkillsoft { Skill = "FixtureTree", AddOn = append }
                        : new CyberneticsSingleSkillsoft { Skill = "FixtureSingle", AddOn = append };
                    string raw = tree ? "You gain access to the Rifles skill tree." : "You gain the skill Tinker I.";
                    var implant = Build(producer);
                    if (append)
                    {
                        var duplicate = new ImplantDescriptionFixture { ParentObject = implant.ParentObject, AdditionalText = raw };
                        implant.ParentObject.AddPart(duplicate, DoRegistration: false);
                        implant.ParentObject.RegisterEvent(duplicate, id);
                    }
                    VerifyLine(implant, !chinese ? raw : tree ? "你获得「步枪」技能树的全部技能。" + StatusMark
                        : "你获得一项技能：工匠 I。" + StatusMark, append);
                }
            }
            VerifyLine(Build(new CyberneticsSingleSkillsoft { Skill = "UnknownFixtureSkill" }),
                "You gain the skill UnknownFixtureSkill.", false);
        }
        finally
        {
            factoryField.SetValue(null, originalFactory);
        }

        var statMap = (StringMap<StatisticBlueprint>)AccessTools.Field(typeof(IFactory<StatisticBlueprint>), "Valid").GetValue(null);
        var statTerms = new[] { ("Agility", "敏捷"), ("MoveSpeed", "移动速度"), ("Strength", "力量"), ("Toughness", "体质"),
            ("Willpower", "意志"), ("Ego", "自我"), ("AV", "护甲值"), ("DV", "闪避值"), ("Hitpoints", "生命值"),
            ("AcidResistance", "酸蚀抗性"), ("ColdResistance", "寒冷抗性"), ("ElectricResistance", "电击抗性"), ("HeatResistance", "高温抗性") };
        var priorStats = statTerms.Select(term => statMap.TryGetValue(term.Item1, out var stat) ? stat : null).ToArray();
        var statsXml = XElement.Load(Path.Combine(stock, "Statistics.xml")).Elements("statistic")
            .ToDictionary(node => (string)node.Attribute("Name"));
        try
        {
            foreach (var (key, _) in statTerms)
            {
                var node = statsXml[key];
                statMap[key] = new StatisticBlueprint { Name = key, DisplayTitle = (string)node.Element("displayTitle") ?? key,
                    Inverse = (bool?)node.Element("inverse") ?? false };
            }
            string settings = string.Join(";", statTerms.Select(term => term.Item1 + (term.Item1 == "MoveSpeed" ? ":-10" : ":2"))) + ";malformed";
            foreach (bool append in new[] { false, true })
            {
                var modifier = Build(new CyberneticsStatModifier { Stats = settings, AddOn = append }, installed: !append);
                string result = render(modifier);
                int[] order = statTerms.Select(term => result.IndexOf(chinese ? term.Item2 : statMap[term.Item1].DisplayTitle,
                    StringComparison.Ordinal)).ToArray();
                int error = result.IndexOf(chinese ? "【属性配置有误：malformed】" + StatusMark : "[error in malformed]", StringComparison.Ordinal);
                Check(order[0] >= 0 && order.Zip(order.Skip(1), (a, b) => a < b).All(inOrder => inOrder)
                    && error > order[^1] && result.Contains("+2") && result.Contains("+10")
                    && result.Contains("Fixture base.") == append, "Attribute adjustment lost its label, inverse sign or original order: " + result);
            }
        }
        finally
        {
            for (int i = 0; i < statTerms.Length; i++)
                if (priorStats[i] == null)
                    statMap.Remove(statTerms[i].Item1);
                else
                    statMap[statTerms[i].Item1] = priorStats[i];
        }

        VerifyLine(Build(new CyberneticsSocialCoprocessor()), "Fixture base.", false);
        var social = Build(new CyberneticsSocialCoprocessor(), installed: true);
        foreach (int amount in new[] { 0, 100 })
        {
            power.Amount = amount;
            power.Calls = 0;
            string result = render(social);
            int reputation = CyberneticsSocialCoprocessor.BASE_WATER_RITUAL_REPUTATION_BONUS * (100 + amount) / 100;
            int reduction = 20 * (100 + amount) / 100;
            int proselytize = (100 + amount) / 100;
            Check(result.Contains(chinese ? $"额外获得 {reputation} 点声望" : $"extra {reputation} reputation")
                && result.Contains(reduction + "%") && result.Contains(chinese ? $"多向 {proselytize} 个生物布道。"
                    : $"{proselytize} additional creature" + (proselytize == 1 ? "" : "s"))
                && !result.Contains("Fixture base.") && power.Calls == 4, "Social coprocessor changed its computed arguments: " + result + " / " + power.Calls);
        }

        foreach (bool arena in new[] { false, true })
        foreach (var (dice, amount) in new[] { ("1", 0), ("1d3", 30) })
        {
            power.Amount = amount;
            power.Calls = 0;
            IPart producer = arena ? new CyberneticsStasisArena { BaseCooldown = 60, BaseDuration = dice, BaseExclusionSize = 5 }
                : new CyberneticsStasisEntangler { BaseCooldown = 60, BaseDuration = dice };
            var implant = Build(producer, installed: true);
            int cooldown = 60 * (100 - amount / 2) / 100;
            int min = arena && amount != 0 ? 9 : 1;
            int max = amount == 0 ? 1 : arena ? 15 : 3;
            int exclusion = 5 + amount / 5;
            string result = render(implant);
            string duration = chinese ? (min == max ? $"{min} 回合。" : $"{min} 至 {max} 回合。")
                : min == max ? "1 turn." : $"{min}-{max} turns.";
            Check(result.Contains(chinese ? $"主动能力。冷却 {cooldown} 回合。" : $"Activated. Cooldown {cooldown}.")
                && result.Contains(duration) && !result.Contains("Fixture base.") && power.Calls == 1
                && (!arena || result.Contains(chinese ? $"最多 {exclusion} 格" : $"up to {exclusion} squares")),
                "A stasis description lost its original computed values: " + result + " / " + power.Calls);
        }
        System.Console.WriteLine("Dynamic implants: 54 schematic cases, skill software, 13 native attributes in two modes, social power, four stasis branches and original event order.");
    }

    private static void VerifyDeploymentNames(bool chinese, string catalog, Func<string, string, GameObject> Actor)
    {
        const string prefix = "HallelujahJeff.QudZh.DeploymentSource.";
        const string overrides = "QudL10n.ItemEquipment.GeneratedName.Turret.Override.";
        var resources = XDocument.Load(catalog).Descendants("string").ToArray();
        var rows = resources.Where(node => ((string)node.Attribute("Context") ?? "").StartsWith(prefix, StringComparison.Ordinal)).ToArray();
        if (rows.Length == 0)
            return;
        Check(rows.Any(row => (string)row.Attribute("Context") == prefix + "HEGrenade1")
            && rows.Any(row => (string)row.Attribute("Context") == prefix + "Laser Rifle"), "The stock deployment index is incomplete.");
        var patch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.DeploymentNamePatch");
        object Call(string method, params object[] args) => AccessTools.DeclaredMethod(patch, method).Invoke(null, args);
        var generation = AccessTools.DeclaredMethod(typeof(IntegratedWeaponHosts), nameof(IntegratedWeaponHosts.GenerateTurret));
        var detonation = AccessTools.DeclaredMethod(typeof(Tinkering_Mine), nameof(Tinkering_Mine.Boom));
        var shortDescription = AccessTools.DeclaredMethod(typeof(Tinkering_Mine), nameof(Tinkering_Mine.HandleEvent),
            new[] { typeof(GetShortDescriptionEvent) });
        var nameState = AccessTools.DeclaredMethod(typeof(Tinkering_Mine), nameof(Tinkering_Mine.HandleEvent),
            new[] { typeof(GetDisplayNameEvent) });
        var creation = AccessTools.DeclaredMethod(typeof(Tinkering_LayMine), nameof(Tinkering_LayMine.CreateBomb),
            new[] { typeof(GameObject), typeof(GameObject), typeof(int) });
        foreach (var (method, hooks) in new[] {
            (generation, new[] { "SetTurretName", "AmmoNotice" }), (detonation, new[] { "Snapshot", "Transfer" }),
            (shortDescription, new[] { "Disarmed" }), (nameState, new[] { "TimerLabel" }),
            (creation, new[] { "SetMineName" }),
        })
        {
            var instructions = PatchProcessor.GetCurrentInstructions(method);
            foreach (string hook in hooks)
                Check(instructions.Count(op => op.Calls(AccessTools.DeclaredMethod(patch, hook))) == 1,
                    "A stock deployment outlet did not bind: " + method.Name + "/" + hook);
        }

        GameObject Item(string blueprint, string raw)
        {
            var item = Actor(blueprint, "neuter");
            item.SetIntProperty("ProperNoun", 0);
            item.Render.ParentObject = item;
            item.Render.DisplayName = raw;
            item.Physics = new Physics { ParentObject = item };
            return item;
        }

        string Display(GameObject item, string text, bool combined = false)
        {
            var builder = DescriptionBuilder.Create();
            builder.Object = item;
            builder.AddBase(text);
            if (combined)
            {
                builder.AddColor("g");
                builder.AddAdjective("before");
                builder.AddClause("after");
            }
            return builder.ToString();
        }

        int variants = 0;
        foreach (var (blueprint, source, stem) in new[] {
            ("HEGrenade1", "high explosive grenade mk I", "{{W|高爆}}"),
            ("AcidGasGrenade2", "{{G|acid}} gas grenade mk II", "{{G|酸液}}气体"),
            ("ColdGrenade3", "freeze grenade mk III", "{{C|冷冻}}"),
        })
        foreach (var (kind, label, timer) in new[] { ("mine", "地雷", -1), ("bomb", "炸弹", 3) })
        {
            string grade = source[(source.LastIndexOf(' ') + 1)..];
            string raw = source.Replace("grenade", kind);
            var payload = Item(blueprint, source);
            var shell = Item("MineShell", raw);
            var part = new Tinkering_Mine { ParentObject = shell, Timer = timer, Explosive = payload };
            shell.AddPart(part, DoRegistration: false, Creation: true);
            Call("SetMineName", shell.Render, raw, payload);
            string expected = chinese ? stem + label + " " + grade + " 型" + StatusMark : raw;
            Check(Display(shell, raw) == expected && Display(shell, raw, combined: true) == "{{g|before " + expected + " after}}",
                "The deployed explosive lost its original order, grade or color: " + Display(shell, raw));
            string eventName = GetDisplayNameEvent.GetFor(shell, raw, AsIfKnown: true, NoConfusion: true);
            string timed = timer > 0 ? chinese ? " {{y|[{{R|3 秒}}]}}" + StatusMark : " {{y|[{{R|3 sec}}]}}" : "";
            Check(eventName == expected + timed
                && shell.DisplayNameBase == raw && payload.DisplayNameBase == source && part.Timer == timer,
                "The stock explosive display event changed state or timer order: " + eventName + " / " + expected + timed);
            part.Armed = false;
            eventName = GetDisplayNameEvent.GetFor(shell, raw, AsIfKnown: true, NoConfusion: true);
            Check(eventName == (chinese ? "已解除" + StatusMark : "disarmed") + " " + expected, "Wrong disarmed name: " + eventName);
            var shortEvent = new GetShortDescriptionEvent { Object = shell };
            shortEvent.Base.Append("base.");
            part.HandleEvent(shortEvent);
            Check(chinese ? shortEvent.Base.ToString() == "base. 已解除引信。" + StatusMark
                : shortEvent.Base.ToString().EndsWith(" been disarmed.", StringComparison.Ordinal),
                "The original short description did not render the disarmed suffix: " + shortEvent.Base);
            part.Armed = true;
            part.Timer = 0;
            var snapshot = Call("Snapshot", part);
            part.Explosive = null;
            eventName = GetDisplayNameEvent.GetFor(shell, raw, AsIfKnown: true, NoConfusion: true);
            Check(eventName == (chinese ? "空" + StatusMark : "empty") + " " + expected, "Wrong empty shell output: " + eventName);
            Call("Transfer", payload.Render, raw, payload, snapshot);
            Check(Display(payload, raw) == expected && shell.DisplayNameBase == raw && payload.DisplayNameBase == raw,
                "Detonation lost the shell name or changed the stock name transfer.");
            payload.Render.DisplayName = "Player Authored";
            Check(Display(payload, payload.DisplayNameBase) == "Player Authored", "A stale explosive snapshot overrode a renamed object.");
            variants++;
        }

        var weapon = Item("Laser Rifle", "laser rifle");
        var turret = Item("TinkerTurret", "unconfigured turret");
        string turretRaw = IntegratedWeaponHosts.GetTurretNameFromWeapon(weapon);
        Call("SetTurretName", turret, turretRaw, weapon);
        string turretExpected = chinese ? "{{C|激光}}炮塔" + StatusMark : turretRaw;
        Check(GetDisplayNameEvent.GetFor(turret, turretRaw, AsIfKnown: true, NoConfusion: true) == turretExpected
            && turret.DisplayNameBase == "laser turret" && weapon.DisplayNameBase == "laser rifle",
            "The original turret weapon or display colour changed: " + Display(turret, turretRaw));
        string ammo = "You have no ammunition to supply the " + turretExpected + " with. It may be ineffective unless stocked.";
        Check((string)Call("AmmoNotice", ammo) == (chinese ? "你没有弹药可补给{{C|激光}}炮塔。缺少弹药时，炮塔可能无法发挥作用。" + StatusMark : ammo),
            "The original turret warning kept an article, pronoun or nested round marker.");
        weapon.SetStringProperty("TurretName", "{{R|Emplacement XI}}");
        turret = Item("TinkerTurret", "");
        turretRaw = IntegratedWeaponHosts.GetTurretNameFromWeapon(weapon);
        Call("SetTurretName", turret, turretRaw, weapon);
        Check(Display(turret, turretRaw) == "{{R|Emplacement XI}}", "A configured turret name was rewritten.");
        var configured = resources.Where(node => ((string)node.Attribute("Context") ?? "").StartsWith(overrides, StringComparison.Ordinal)).ToArray();
        Check(configured.Length == 9, "The complete stock configured turret name table was not staged.");
        foreach (var row in configured)
        {
            var hardware = Item(((string)row.Attribute("Context"))[overrides.Length..], "original weapon");
            hardware.SetStringProperty("TurretName", (string)row.Attribute("ID"));
            var platform = Item("TinkerTurret", "");
            string raw = IntegratedWeaponHosts.GetTurretNameFromWeapon(hardware);
            Call("SetTurretName", platform, raw, hardware);
            Check(Display(platform, raw) == (chinese ? (string)row.Attribute("Value") + StatusMark : raw)
                && platform.DisplayNameBase == raw, "Configured turret display altered the native name: " + raw);
        }

        // The two native adjunct callers share the same frames after the original name or active sample is chosen.
        foreach (var (noun, plural, after, zh, en) in new[] {
            ("pair", false, false, "一对{{Y|护手}}", "pair of {{Y|gauntlets}}"),
            ("pair", true, false, "对{{Y|护手}}", "pairs of {{Y|gauntlets}}"),
            ("implant", false, true, "{{Y|护手}}植入体", "{{Y|gauntlets}} implant"),
            ("implant", true, true, "{{Y|护手}}植入体", "{{Y|gauntlets}} implants"),
            ("set", false, false, "一套{{Y|护手}}", "set of {{Y|gauntlets}}"),
        })
        {
            string raw = chinese ? "{{Y|护手}}" : "{{Y|gauntlets}}";
            var item = Item("Fixture Adjunct", raw);
            item.GetBlueprint().xTags = new Dictionary<string, Dictionary<string, string>> {
                ["Grammar"] = new Dictionary<string, string> { ["adjunctNoun"] = noun, ["adjunctNounPost"] = after ? "true" : "false" },
            };
            string display = (plural ? "=item.countable.name:onlyDirect:plural=" : "=item.countable.name:onlyDirect=")
                .StartReplace().SetArgument("item", item).ToString();
            Check(display == (chinese ? zh + StatusMark : en), "An original countable name had the wrong order or number: " + display);
            if (!plural)
            {
                string name = item.GetDisplayName(SecondPerson: false, IncludeAdjunctNoun: true, WithIndefiniteArticle: true);
                Check(chinese ? name == zh + StatusMark : name.EndsWith(en, StringComparison.Ordinal),
                    "An original adjunct name kept an article or changed its placement: " + name);
            }
        }
        System.Console.WriteLine($"Deployment names: {rows.Length} scoped source names, {variants} mine and bomb variants, 9 configured turrets, ammo warning, and five native adjunct cases.");
    }

    private static void VerifySoftwareNames(bool chinese, string catalog, Func<string, string, GameObject> Actor)
    {
        if (!XDocument.Load(catalog).Descendants("string").Any(node => (string)node.Attribute("Context") == "QudL10n.LOC-011575"))
            return;
        var type = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.ImplantSoftwareNamePatch");
        var project = AccessTools.Method(type, "Project");
        foreach (var (method, count) in new[] { ("ToStringCount1", 2), ("ToStringCountMany", 1) })
            Check(PatchProcessor.GetCurrentInstructions(AccessTools.Method(typeof(DescriptionBuilder), method))
                .Count(op => op.Calls(project)) == count, "Generated software names did not bind to " + method);

        GameObject Item(string blueprint, string raw, IPart producer)
        {
            var item = Actor(blueprint, "neuter");
            item.SetIntProperty("ProperNoun", 0);
            item.Render.ParentObject = item;
            item.Render.DisplayName = raw;
            item.Physics = new Physics { ParentObject = item };
            item.AddPart(new CyberneticsBaseItem { ParentObject = item, Cost = 4 }, DoRegistration: false, Creation: true);
            producer.ParentObject = item;
            item.AddPart(producer, DoRegistration: false, Creation: true);
            return item;
        }

        string Display(GameObject item, string raw, bool combined)
        {
            var builder = DescriptionBuilder.Create();
            builder.Object = item;
            builder.AddBase(raw);
            if (combined)
            {
                builder.AddColor("g");
                builder.AddAdjective("before");
                builder.AddClause("after");
            }
            return builder.ToString();
        }

        void CheckName(GameObject item, string raw, string expected)
        {
            Check(Display(item, raw, false) == expected && item.DisplayNameBase == raw,
                "The software base or stored name changed: " + Display(item, raw, false) + " / " + item.DisplayNameBase);
            Check(Display(item, raw, true) == "{{g|before " + expected + " after}}", "Software lost its original modifier order or nested color.");
            string inGame = GetDisplayNameEvent.GetFor(item, raw, AsIfKnown: true, NoConfusion: true);
            Check(inGame == expected, "The stock display name event did not use the rendered software name: " + inGame);
        }

        const string schemaBase = "{{Y|Schemasoft}}";
        const string skillBase = "{{Y|skillsoft}}";
        string Marked(string stock, string translated) => chinese ? translated + StatusMark : stock;
        var categories = new Dictionary<string, string> { ["ammo and energy cells"] = "弹药与电池", ["pistols"] = "手枪",
            ["rifles"] = "步枪", ["melee weapons"] = "近战武器", ["grenades"] = "手榴弹", ["tonics"] = "药剂",
            ["utility"] = "实用道具", ["armor"] = "护甲", ["heavy weapons"] = "重型武器" };
        var oldRecipes = TinkerData._TinkerRecipes;
        var oldRandom = (Stat.Rand, Stat.Rnd, Stat.Rnd2, Stat.Rnd4, Stat.Rnd5, Genkit.Calc.R);
        var caches = new[] { "_Factory", "Skills", "Powers" }.Select(name => AccessTools.Field(typeof(SkillFactory), name)).ToArray();
        var oldCaches = caches.Select(field => field.GetValue(null)).ToArray();
        var randomSamples = AccessTools.Field(typeof(Examiner), "RandomSamples");
        var oldSamples = randomSamples.GetValue(null);
        try
        {
            TinkerData._TinkerRecipes = categories.Keys.Select(category => new TinkerData { Category = category, Type = "Build", Tier = 1 }).ToList();
            foreach (var (blueprint, max, tier, label) in new[] { ("Schemasoft2", 3, "Low Tier", "低阶"),
                ("Schemasoft3", 5, "Mid Tier", "中阶"), ("Schemasoft4", 7, "High Tier", "高阶") })
            {
                var seen = new HashSet<string>();
                for (int seed = 0; seed < 100 && seen.Count < categories.Count; seed++)
                {
                    Stat.ReseedFrom(seed);
                    Stat.Rand = new Random(seed);
                    var untouched = new CyberneticsSchemasoft { MaxTier = max };
                    Item("Third-party software", schemaBase, untouched);
                    untouched.InitChip();
                    var next = (Stat.Rand.Next(), Stat.Rnd.Next(), Genkit.Calc.R.Next());

                    Stat.ReseedFrom(seed);
                    Stat.Rand = new Random(seed);
                    var generated = new CyberneticsSchemasoft { MaxTier = max };
                    var item = Item(blueprint, schemaBase, generated);
                    generated.InitChip();
                    if (seen.Add(generated.Category))
                    {
                        string raw = "{{Y|Schemasoft [{{C|" + XRL.Language.Grammar.MakeTitleCase(generated.Category) + ", " + tier + "}}]}}";
                        CheckName(item, raw, Marked(raw, "{{Y|图纸软件 [{{C|" + categories[generated.Category] + "，" + label + "}}]}}"));
                        item.SetIntProperty("Renamed", 1);
                        Check(Display(item, raw, false) == raw && Display(untouched.ParentObject, raw, false) == raw,
                            "A renamed or third-party item was localized as stock software.");
                    }
                    Check(generated.Category == untouched.Category && (Stat.Rand.Next(), Stat.Rnd.Next(), Genkit.Calc.R.Next()) == next,
                        "Rendering software changed its original category or random draw.");
                }
                Check(seen.SetEquals(categories.Keys), "The original schematic generator did not reach all nine categories.");
                var noRename = new CyberneticsSchemasoft { MaxTier = max };
                var generic = Item(blueprint, schemaBase, noRename);
                noRename.InitChip(ChangeName: false);
                CheckName(generic, schemaBase, Marked(schemaBase, "{{Y|图纸软件}}"));
                generic.Render.DisplayName = "{{Y|图纸软体}}";
                CheckName(generic, "{{Y|图纸软体}}", Marked("{{Y|图纸软体}}", "{{Y|图纸软件}}"));
            }

            var power = new PowerEntry { Class = "FixtureImplantPower", Name = "Tinker I", Cost = 100 };
            var treeSkill = new SkillEntry { Class = "FixtureImplantSkill", Name = "Bow and Rifle", BaseDisplayName = chinese ? "弓与步枪" : null, Cost = 150 };
            treeSkill.PowerList.Add(power);
            var factory = (SkillFactory)Activator.CreateInstance(typeof(SkillFactory), nonPublic: true);
            factory.SkillByClass.Add(treeSkill.Class, treeSkill);
            factory.PowersByClass.Add(power.Class, power);
            caches[0].SetValue(null, factory);
            caches[1].SetValue(null, new List<SkillEntry> { treeSkill });
            caches[2].SetValue(null, new List<PowerEntry> { power });

            foreach (string blueprint in new[] { "SingleSkillsoft1", "SingleSkillsoft2", "SingleSkillsoft3" })
            foreach (bool rename in new[] { false, true })
            {
                var chip = new CyberneticsSingleSkillsoft { MinCost = 100, MaxCost = 100 };
                var item = Item(blueprint, skillBase, chip);
                chip.InitChip(ChangeName: rename);
                string raw = rename ? "{{Y|Skillsoft [{{W|Tinker I}}]}}" : skillBase;
                CheckName(item, raw, Marked(raw, rename ? "{{Y|技能软件 [{{W|工匠 I}}]}}" : "{{Y|技能软件}}"));
                Check(chip.Skill == power.Class && item.GetPart<CyberneticsBaseItem>().Cost == 4, "Single skill selection or cost changed.");
                if (!rename)
                {
                    item.Render.DisplayName = "{{Y|技能软体}}";
                    CheckName(item, "{{Y|技能软体}}", Marked("{{Y|技能软体}}", "{{Y|技能软件}}"));
                }
                if (blueprint == "SingleSkillsoft1" && rename)
                {
                    var unknown = Actor("unidentified chip", "neuter");
                    randomSamples.SetValue(null, new Dictionary<string, GameObject> { [blueprint] = unknown });
                    var examiner = new Examiner { ParentObject = item, Complexity = 4, EpistemicStatus = 0, KeepTile = true,
                        Unknown = "FixtureUnknownChip", Alternate = "FixtureUnknownChip" };
                    item.AddPart(examiner, DoRegistration: false, Creation: true);
                    item.RegisterEvent(examiner, PooledEvent<GetDisplayNameEvent>.ID);
                    string hidden = GetDisplayNameEvent.GetFor(item, raw, AsIfKnown: false, NoConfusion: true);
                    string known = GetDisplayNameEvent.GetFor(item, raw, AsIfKnown: true, NoConfusion: true);
                    Check(hidden == "unidentified chip" && known == Marked(raw, "{{Y|技能软件 [{{W|工匠 I}}]}}"),
                        "The projected name bypassed an examiner's unknown sample: " + hidden + " / " + known + " / " + examiner.EpistemicStatus);
                }
            }
            foreach (bool add in new[] { false, true })
            foreach (bool rename in new[] { false, true })
            {
                var chip = new CyberneticsTreeSkillsoft();
                var item = Item("TreeSkillsoft", skillBase, chip);
                chip.InitChip(ChangeName: rename, AddCost: add, CostFactor: 1.5);
                string raw = rename ? "{{Y|Skillsoft Plus [{{W|Bow and Rifle}}]}}" : skillBase;
                CheckName(item, raw, Marked(raw, rename ? "{{Y|强化技能软件 [{{W|弓与步枪}}]}}" : "{{Y|强化技能软件}}"));
                Check(chip.Skill == treeSkill.Class && item.GetPart<CyberneticsBaseItem>().Cost == (add ? 7 : 3),
                    "Tree selection or original license cost changed.");
                item.SetIntProperty("ProperNoun", 1);
                Check(Display(item, raw, false) == raw && Display(item, "{{Y|A named chip}}", false) == "{{Y|A named chip}}",
                    "A proper or alternate name was overwritten.");
                if (!rename)
                {
                    item.SetIntProperty("ProperNoun", 0);
                    item.Render.DisplayName = "{{Y|技能软体}}";
                    CheckName(item, "{{Y|技能软体}}", Marked("{{Y|技能软体}}", "{{Y|强化技能软件}}"));
                }
            }
        }
        finally
        {
            TinkerData._TinkerRecipes = oldRecipes;
            (Stat.Rand, Stat.Rnd, Stat.Rnd2, Stat.Rnd4, Stat.Rnd5, Genkit.Calc.R) = oldRandom;
            randomSamples.SetValue(null, oldSamples);
            for (int i = 0; i < caches.Length; i++)
                caches[i].SetValue(null, oldCaches[i]);
        }
        System.Console.WriteLine("Generated software names: 27 original category/tier combinations, all seven blueprints, costs, colors, name guards and random state.");
    }
}
