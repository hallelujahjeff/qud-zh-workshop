using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using ConsoleLib.Console;
using HarmonyLib;
using XRL;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Core;
using XRL.Liquids;
using XRL.Rules;
using XRL.UI;
using XRL.World;
using XRL.World.Effects;
using XRL.World.Parts;
using XRL.World.Parts.Skill;
using XRL.World.Tinkering;

internal static partial class QuestPreviewProbe
{
    private static (string Gate, string Prompt, DialogResult Choice, int EnergyCalls, int DestroyCalls) repair;

    private static (GameObject Platform, string Text, string[] Choices, int Choice, int Charge, int Moves, int Drams) vehicleDevice;

    private static bool VehicleDeviceReady(ref ActivePartStatus __result)
    {
        __result = ActivePartStatus.Operational;
        return false;
    }

    private static bool VehicleDevicePlatform(ref GameObject __result)
    {
        __result = vehicleDevice.Platform;
        return false;
    }

    private static bool CaptureVehicleDeviceFailure(string __0)
    {
        vehicleDevice.Text = __0;
        return false;
    }

    private static bool CaptureVehicleDevicePicker(string Title, IReadOnlyList<string> Options,
        IReadOnlyList<char> Hotkeys, bool AllowEscape, ref int __result)
    {
        vehicleDevice.Text = Title;
        vehicleDevice.Choices = Options.ToArray();
        Check(AllowEscape && Hotkeys.SequenceEqual(Enumerable.Range('a', Options.Count).Select(i => (char)i)),
            "The native vehicle picker changed its hotkeys or cancellation.");
        __result = vehicleDevice.Choice;
        return false;
    }

    private static bool VehicleDeviceCharge(ref bool __result)
    {
        vehicleDevice.Charge++;
        __result = true;
        return false;
    }

    private static bool VehicleDeviceSunslag(int drams, string liquidType, ref bool __result)
    {
        Check(drams == 1 && liquidType == "sunslag", "The original vehicle restoration cost changed.");
        vehicleDevice.Drams += drams;
        __result = true;
        return false;
    }

    private static bool VehicleDeviceMove(GameObject __instance, Cell targetCell, bool UsePopups, ref bool __result)
    {
        Check(vehicleDevice.Charge == 1 && targetCell == vehicleDevice.Platform.CurrentCell && !UsePopups,
            "The original recall changed its destination, charge order or popup flag.");
        vehicleDevice.Moves++;
        __instance.Physics._CurrentCell = targetCell;
        __result = true;
        return false;
    }

    private static bool VehicleDeviceRender(ref Visual __result)
    {
        __result = default;
        return false;
    }

    private static void VerifyNativeVehicleDeviceTerms(bool chinese, string stock, string bundle, string directory, XRLGame game)
    {
        const string blueprintId = "Reshaping Nook";
        var blueprint = LoadConfiguredNotices(chinese, stock, Path.Combine(bundle, "QudZhBase.Objects.xml"),
            new HashSet<string> { blueprintId })[blueprintId];
        string noun = blueprint.NamedNodes("property").Single(row => row.Key == "VehicleTerm").Value.Attributes["Value"];
        Check(noun == (chinese ? "魔像" : "golem"), "The native blueprint did not load the language-specific vehicle term.");
        var factory = (Factory)AccessTools.Field(AccessTools.Inner(typeof(InventoryActionBlueprint), "InternalFactory"), "Instance").GetValue(null);
        foreach (string path in new[] { Path.Combine(stock, "InventoryActions.xml"), Path.Combine(bundle, "QudZhBase.InventoryActions.xml") }
                     .Take(chinese ? 2 : 1))
        {
            using var stream = File.OpenRead(path);
            using var reader = new BlueprintReader(stream, factory);
            reader.MoveToContent();
            reader.ReadBlueprint(factory);
        }
        factory.Finish();

        var fixture = new Harmony("qudzh.verify.native.vehicle.terms");
        void Hook(MethodBase method, string name) => fixture.Patch(method,
            prefix: new HarmonyMethod(typeof(QuestPreviewProbe), name) { priority = Priority.First });
        string Text(string zh, string en) => chinese ? zh : en;
        var zone = new Zone(8, 8) { ZoneID = "JoppaWorld.3.3.1.1.10" };
        GameObject Item(string id, string label, Cell cell = null)
        {
            var item = CookbookObject(id, label);
            item.Physics = new Physics { ParentObject = item, _CurrentCell = cell };
            item.GenderName = "neuter";
            item.PronounSetName = "";
            return item;
        }
        var actor = Item("Vehicle fixture pilot", "pilot", zone.GetCell(0, 0));
        var platform = Item("Vehicle fixture platform", Text("{{G|平台}}", "{{G|platform}}"), zone.GetCell(2, 2));
        var destination = new ZoneManager(game);
        var previous = (game.Player._Body, game.ZoneManager, VehicleRecord._All, Gender.Genders, PronounSet.DefaultPlayer);
        var liquidRegistry = AccessTools.DeclaredField(typeof(LiquidVolume), "_Liquids");
        var previousLiquids = liquidRegistry.GetValue(null);
        string liquidFile = chinese ? Path.Combine(bundle, "QudZhBase.Liquids.xml") : Path.Combine(stock, "Liquids.xml");
        var sunslagBlueprint = Blank<LiquidBlueprint>();
        sunslagBlueprint.DisplayName = XElement.Load(liquidFile).Elements("liquid")
            .Single(node => (string)node.Attribute("Name") == "Sunslag").Element("displayName").Value;
        var sunslag = new BaseLiquid { ID = "sunslag", Blueprint = sunslagBlueprint };
        var previousNativeLine = lastThreat;
        var previousNativeOptions = lastThreatOptions;
        using var output = new StreamWriter(Path.Combine(directory, "harmony-native-vehicle-device-" + (chinese ? "zh" : "en") + ".jsonl"));
        void Record(string test, string shown) => output.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { test, shown }));
        try
        {
            game.Player._Body = actor;
            game.ZoneManager = destination;
            liquidRegistry.SetValue(null, new StringMap<BaseLiquid> { [sunslag.ID] = sunslag });
            VehicleRecord._All = new Dictionary<string, VehicleRecord>();
            Gender.Genders = new XRL.Collections.StringMap<Gender> { ["neuter"] = new Gender("neuter") };
            PronounSet.DefaultPlayer = new PronounSet(_Subjective: "you", _Objective: "you", _PossessiveAdjective: "your");
            Hook(AccessTools.DeclaredMethod(typeof(IActivePart), nameof(IActivePart.GetActivePartStatus)), nameof(VehicleDeviceReady));
            Hook(AccessTools.DeclaredMethod(typeof(IActivePart), nameof(IActivePart.GetActivePartFirstSubject), Type.EmptyTypes), nameof(VehicleDevicePlatform));
            Hook(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowFail), new[] { typeof(string), typeof(bool), typeof(bool), typeof(bool) }), nameof(CaptureVehicleDeviceFailure));
            Hook(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.PickOption)), nameof(CaptureVehicleDevicePicker));
            Hook(AccessTools.DeclaredMethod(typeof(IActivePart), nameof(IActivePart.ConsumeCharge), new[] { typeof(int?), typeof(int?) }), nameof(VehicleDeviceCharge));
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.UseDrams)), nameof(VehicleDeviceSunslag));
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.TeleportTo)), nameof(VehicleDeviceMove));
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.RenderForUI)), nameof(VehicleDeviceRender));
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.TeleportSwirl)), nameof(SkipConsumedUi));
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.RestorePristineHealth)), nameof(SkipConsumedUi));
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.DustPuff)), nameof(SkipConsumedUi));
            var legacyRecall = AccessTools.GetDeclaredMethods(typeof(IComponent<GameObject>)).Single(method => method.Name == "DidXToY"
                && method.GetParameters()[1].ParameterType == typeof(string));
            Hook(legacyRecall, nameof(SkipConsumedUi));

            foreach (var (sample, id, term) in new[] { ("stock", blueprintId, noun), ("custom-golem", "Custom depot", "golem"),
                         ("custom-colored", "Custom depot", "{{C|sky skiff}}") })
            {
                var device = Item(id, "depot");
                device.SetStringProperty("VehicleTerm", term);
                var recall = InitializeConfiguredPart(blueprint, new VehicleRecall { ParentObject = device });
                var repairPart = InitializeConfiguredPart(blueprint, new VehicleRepair { ParentObject = device });
                void Menu(IPart part, string command, char key, string zh, string en)
                {
                    var menu = new GetInventoryActionsEvent { Actor = actor, Object = device };
                    part.HandleEvent(menu);
                    var action = menu.Actions[command];
                    Check(action.Command == command && action.Key == key && action.Display == Text(zh + term + StatusMark, en + term),
                        "The native vehicle menu lost its command, key or specific noun: " + action.Display);
                    Record(sample + "-" + command, action.Display);
                }
                Menu(recall, "RecallVehicle", 'c', "召回", "recall ");
                Menu(repairPart, "RepairVehicle", 'r', "修理", "repair ");

                var recallEvent = new InventoryActionEvent { Actor = actor, Item = device, Command = "RecallVehicle" };
                var repairEvent = new InventoryActionEvent { Actor = actor, Item = device, Command = "RepairVehicle" };
                void Failure(string scenario, GameObject anchor, Func<bool> run, string expected)
                {
                    vehicleDevice = (anchor, null, null, -1, 0, 0, 0);
                    Check(!run() && vehicleDevice.Text == expected && vehicleDevice.Charge == 0 && vehicleDevice.Drams == 0,
                        "Wrong native vehicle failure: " + scenario + " / " + vehicleDevice.Text + " expected " + expected);
                    Record(sample + "-" + scenario, vehicleDevice.Text);
                }
                Failure("no-place", null, () => recall.HandleEvent(recallEvent),
                    Text("没有可供" + term + "返回的地点。", "There is nowhere for the " + term + " to be recalled to."));
                Failure("no-record", platform, () => recall.HandleEvent(recallEvent),
                    Text("你没有可召回的" + term + "。", "You have no " + term + " to recall."));
                Failure("no-repair-target", platform, () => repairPart.HandleEvent(repairEvent),
                    Text("{{G|平台}}处没有" + term + "。", "There is no " + term + " on " + platform.the + platform.DisplayName + "."));

                if (sample != "stock")
                    continue;
                var oldVehicle = Item("Vehicle fixture wreck", Text("{{Y|魔像}}", "{{Y|golem}}"));
                var activeVehicle = Item("Vehicle fixture runner", Text("{{C|载具}}", "{{C|crawler}}"), zone.GetCell(5, 5));
                VehicleRecord._All.Add("wreck", new VehicleRecord { ID = "wreck", OwnerID = "Player", Blueprint = recall.RequiredBlueprint, Type = recall.RequiredType });
                VehicleRecord._All.Add("runner", new VehicleRecord { ID = "runner", OwnerID = "Player", Blueprint = recall.RequiredBlueprint, Type = recall.RequiredType });
                void StartPick(int choice)
                {
                    destination.CachedObjects["wreck"] = oldVehicle;
                    destination.CachedObjects["runner"] = activeVehicle;
                    vehicleDevice = (platform, null, null, choice, 0, 0, 0);
                }
                StartPick(-1);
                Check(!recall.HandleEvent(recallEvent) && vehicleDevice.Text == Text("选择要召回的魔像", "Choose a golem to recall")
                    && vehicleDevice.Choices.Length == 2 && vehicleDevice.Choices[0].Contains(Text("已毁", "destroyed"))
                    && vehicleDevice.Choices[0].Contains(sunslag.GetName(), StringComparison.Ordinal)
                    && vehicleDevice.Choices[1].Contains(activeVehicle.DisplayName) && vehicleDevice.Charge == 0 && vehicleDevice.Moves == 0,
                    "The native vehicle picker changed its title, order, or cancel behavior: " + vehicleDevice.Text);
                Record("picker-cancel", vehicleDevice.Text);
                foreach (var (choice, selected, test) in new[] { (1, activeVehicle, "transported"), (0, oldVehicle, "reshaped") })
                {
                    StartPick(choice);
                    lastThreat = null;
                    var action = new InventoryActionEvent { Actor = actor, Item = device, Command = "RecallVehicle" };
                    recall.HandleEvent(action);
                    string en = selected.Does("are") + (choice == 1 ? " transported to " : " reshaped at ") + platform.the + platform.DisplayName + "!";
                    string zh = selected.DisplayName + (choice == 1 ? "被传送到了" : "在") + platform.DisplayName + (choice == 1 ? "处！" : "处重塑了！");
                    Check(lastThreat == Text(zh, en) && selected.CurrentCell == platform.CurrentCell && action.InterfaceExitRequested()
                        && vehicleDevice.Drams == (choice == 0 ? 1 : 0) && vehicleDevice.Moves == 1,
                        "The native recall changed its success log, destination, cost or interface flag: " + lastThreat + " expected " + Text(zh, en));
                    Record(test, lastThreat);
                }
                VehicleRecord._All.Clear();
                destination.CachedObjects.Clear();
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            liquidRegistry.SetValue(null, previousLiquids);
            (game.Player._Body, game.ZoneManager, VehicleRecord._All, Gender.Genders, PronounSet.DefaultPlayer) = previous;
            lastThreat = previousNativeLine;
            lastThreatOptions = previousNativeOptions;
            vehicleDevice = default;
        }
        Console.WriteLine("Native vehicle device: loaded blueprint noun, recall and repair menus, failures, cancel, transport and reshape.");
    }

    private static void VerifyStockEquipmentMenus(bool chinese, GameObject player)
    {
        var wire = CookbookObject("Wire Strand", "wire");
        var nook = CookbookObject("Reshaping Nook", "nook");
        nook.SetStringProperty("VehicleTerm", "golem");
        var custom = CookbookObject("Custom Garage", "garage");
        custom.SetStringProperty("VehicleTerm", "{{C|sky skiff}}");
        foreach (var (part, id, key, en, zh) in new (IPart, string, char, string, string)[] {
            (new DeployableInfrastructure { ParentObject = wire, DeployNoun = "wiring" }, "DeployInfrastructure", 'y',
                "deploy wiring", "布设线路"),
            (new DeployableInfrastructure { ParentObject = custom, DeployNoun = "field net" }, "DeployInfrastructure", 'y',
                "deploy field net", "布设field net"),
            (new VehicleRecall { ParentObject = nook }, "RecallVehicle", 'c', "recall golem", "召回魔像"),
            (new VehicleRepair { ParentObject = nook }, "RepairVehicle", 'r', "repair golem", "修理魔像"),
            (new VehicleRecall { ParentObject = custom }, "RecallVehicle", 'c', "recall {{C|sky skiff}}", "召回{{C|sky skiff}}"),
            (new VehicleRepair { ParentObject = custom }, "RepairVehicle", 'r', "repair {{C|sky skiff}}", "修理{{C|sky skiff}}"),
        })
        {
            var menu = new GetInventoryActionsEvent { Actor = player, Object = part.ParentObject };
            part.HandleEvent(menu);
            var action = menu.Actions[id];
            Check(action.Name == id && action.Command == id && action.Key == key
                && action.Display == (chinese ? zh + StatusMark : en),
                "A stock device menu changed its command, key, noun or color: " + action.Display);
        }
        var authored = new InventoryActionBlueprint { Name = "DeployInfrastructure", Display = "Mod deployment caption", Command = "ModCommand", Key = "z" };
        Check(authored.Create().Display == "Mod deployment caption", "A mod's action template was overwritten.");

        foreach (var (blueprint, raw, zh) in new[] {
            ("Sheva Bell", "chime", "敲钟"), ("Mechanical Golem", "enter", "进入"),
            ("Custom Device", "chime", (string)null), ("Mechanical Golem", "custom entry", (string)null),
        })
        {
            var item = CookbookObject(blueprint, raw);
            var interaction = new Interactable { ParentObject = item, Action = raw };
            var menu = new GetInventoryActionsEvent { Actor = player, Object = item };
            interaction.HandleEvent(menu);
            var action = menu.Actions.Values.Single();
            Check(action.Command == interaction.CommandID && action.Key == raw[0] && interaction.Action == raw
                && action.Display == (chinese && zh != null ? zh + StatusMark : raw),
                "The original interactable action, hotkey or caption changed: " + action.Display);
        }
        Console.WriteLine("Stock equipment menus: actual action XML, original wire and vehicle dispatch, two authored labels and custom fallback.");
    }

    private static bool RepairHasConfusion(ref int __result)
    {
        __result = repair.Gate == "confusion" ? 1 : 0;
        return false;
    }

    private static bool RepairMatchesFlight(ref bool __result)
    {
        __result = repair.Gate != "flight";
        return false;
    }

    private static bool RepairMatchesPhase(ref bool __result)
    {
        __result = repair.Gate != "phase";
        return false;
    }

    private static bool RepairHasHostiles(ref bool __result)
    {
        __result = repair.Gate == "hostiles";
        return false;
    }

    private static bool RepairIsVisible(ref bool __result)
    {
        __result = repair.Gate == "visible";
        return false;
    }

    private static bool RepairAnswer(string Message, string Sound, bool AllowEscape, DialogResult defaultResult, ref DialogResult __result)
    {
        Check(Sound == "Sounds/UI/ui_notification" && AllowEscape && defaultResult == DialogResult.Cancel,
            "The stock repair prompt changed its sound, escape or default option.");
        repair.Prompt = Message;
        __result = repair.Choice;
        return false;
    }

    private static void RepairEnergy(int Amount, string Type)
    {
        if (Type != "Skill Tinkering Repair")
            return;
        Check(Amount == 1000, "Stock repair energy changed.");
        repair.EnergyCalls++;
    }

    private static bool RepairDestroy()
    {
        repair.DestroyCalls++;
        return false;
    }

    private static void VerifyRepairDisplays(bool chinese, XRLCore core, string stock, string workshop)
    {
        var patch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.RepairDisplayPatch");
        if (patch == null)
            return;
        var skillType = typeof(Tinkering_Repair);
        foreach (var (method, args, expected) in new[] {
            ("HandleEvent", new[] { typeof(InventoryActionEvent) }, 8),
            (nameof(Tinkering_Repair.RepairResultSuccess), new[] { typeof(GameObject), typeof(GameObject) }, 1),
            (nameof(Tinkering_Repair.RepairResultExceptionalSuccess), new[] { typeof(GameObject), typeof(GameObject) }, 1),
            (nameof(Tinkering_Repair.RepairResultPartialSuccess), new[] { typeof(GameObject), typeof(GameObject) }, 1),
            (nameof(Tinkering_Repair.RepairResultFailure), new[] { typeof(GameObject), typeof(GameObject) }, 1),
            (nameof(Tinkering_Repair.RepairResultCriticalFailure), new[] { typeof(GameObject), typeof(GameObject) }, 1),
        })
        {
            int actual = PatchProcessor.GetCurrentInstructions(AccessTools.Method(skillType, method, args))
                .Count(op => op.operand is MethodInfo replacement && replacement.DeclaringType == patch);
            Check(actual == expected, $"Repair {method} expected {expected} display sites, found {actual}.");
        }
        var triple = AccessTools.Method(patch, "Triple");
        Check((string)triple.Invoke(null, new object[] { "other ", "a device", ".", "MissingKey" }) == "other a device.",
            "An absent repair resource changed the original sentence.");

        var harmony = new Harmony("hallelujahjeff.qud.zh.repair.fixture");
        var previous = core.Game;
        var previousRandom = Stat.Rnd;
        var previousDice = Stat.Rand;
        var factoryField = AccessTools.Field(typeof(GameObjectFactory), "_Factory");
        var previousFactory = factoryField.GetValue(null);
        var stockBits = XDocument.Load(Path.Combine(stock, "ObjectBlueprints", "Data.xml"));
        var chineseBits = XDocument.Load(Path.Combine(workshop, "Data.xml"));
        var zone = new Zone(10, 10) { ZoneID = "JoppaWorld.3.3.1.1.10" };
        string Text(string zh, string en) => chinese ? zh + StatusMark : en;
        string display = chinese ? "{{Y|电池}}" : "{{Y|battery}}";

        void Prefix(Type type, string method, string probe, Type[] args = null)
        {
            var target = AccessTools.Method(type, method, args);
            Check(target != null, "Missing stock repair fixture target " + method);
            harmony.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), probe)) { priority = Priority.First });
        }

        GameObject Object(string name, bool breakable = false)
        {
            var result = new GameObject { Render = new Render { DisplayName = name, Visible = true }, GenderName = "neuter", PronounSetName = "" };
            GC.SuppressFinalize(result);
            result.SetBlueprint(new GameObjectBlueprint { Name = name, Tags = new Dictionary<string, string>() });
            result.Physics = new Physics { ParentObject = result, _CurrentCell = zone.GetCell(5, breakable ? 4 : 5) };
            if (breakable)
            {
                result.SetIntProperty("Breakable", 1);
                result.SetStringProperty("RepairCost", "RR");
            }
            return result;
        }

        try
        {
            var fixtureFactory = new GameObjectFactory();
            factoryField.SetValue(null, fixtureFactory);
            BitType.Init();
            foreach (var bit in BitType.BitTypes)
            {
                string id = $"BitType_{bit.Level}_{bit.BitID}_Data";
                var tags = new Dictionary<string, string>();
                foreach (var document in chinese ? new[] { stockBits, chineseBits } : new[] { stockBits })
                    foreach (var entry in document.Descendants("object").Where(e => (string)e.Attribute("Name") == id).Elements("tag"))
                        tags[(string)entry.Attribute("Name")] = (string)entry.Attribute("Value");
                Check(tags.Count == 3, "Incomplete native bit blueprint " + id);
                fixtureFactory.Blueprints[id] = new GameObjectBlueprint { Name = id, Tags = tags };
            }
            Prefix(typeof(GameObject), nameof(GameObject.GetTotalConfusion), nameof(RepairHasConfusion), Type.EmptyTypes);
            Prefix(typeof(GameObject), nameof(GameObject.FlightMatches), nameof(RepairMatchesFlight), new[] { typeof(GameObject) });
            Prefix(typeof(GameObject), nameof(GameObject.PhaseMatches), nameof(RepairMatchesPhase), new[] { typeof(GameObject) });
            Prefix(typeof(GameObject), nameof(GameObject.AreHostilesNearby), nameof(RepairHasHostiles), Type.EmptyTypes);
            Prefix(typeof(GameObject), nameof(GameObject.IsVisible), nameof(RepairIsVisible), Type.EmptyTypes);
            Prefix(typeof(GameObject), nameof(GameObject.PlayWorldOrUISound), nameof(SkipConsumedUi));
            Prefix(typeof(GameObject), nameof(GameObject.PlayWorldSound), nameof(SkipConsumedUi));
            Prefix(typeof(GameObject), nameof(GameObject.ParticleText), nameof(SkipConsumedUi),
                new[] { typeof(string), typeof(char), typeof(bool), typeof(float), typeof(float) });
            Prefix(typeof(GameObject), nameof(GameObject.UseEnergy), nameof(RepairEnergy),
                new[] { typeof(int), typeof(string), typeof(string), typeof(int?), typeof(bool) });
            Prefix(typeof(GameObject), nameof(GameObject.Destroy), nameof(RepairDestroy));
            Prefix(typeof(Popup), nameof(Popup.ShowYesNoCancel), nameof(RepairAnswer));

            var player = Object(chinese ? "旅人" : "Traveler");
            var npc = Object(chinese ? "修理工" : "Mechanic");
            var locker = new BitLocker { ParentObject = player };
            player.AddPart(locker, DoRegistration: false);
            var skill = new Tinkering_Repair { ParentObject = player };
            player.AddPart(skill, DoRegistration: false);
            var game = Blank<XRLGame>();
            game.Player = new GamePlayer { _Body = player };
            game.RegisteredEvents = EventRegistry.Get();
            game.ActionManager = new ActionManager();
            game.StringGameState = new Dictionary<string, string>();
            game.IntGameState = new Dictionary<string, int>();
            game.BooleanGameState = new Dictionary<string, bool>();
            core.Game = game;
            Stat.Rnd = new Random(123);
            Stat.Rand = new Random(456);

            var item = Object(display, breakable: true);
            var plural = Object(chinese ? "{{G|格栅}}〔本轮〕" : "{{G|tongs}}", breakable: true);
            plural.SetIntProperty("Plural", 1);
            int samples = 0;
            void Start(string gate = null, DialogResult choice = DialogResult.Cancel)
            {
                repair = (gate, null, choice, 0, 0);
                stepOutput.Clear();
                lastPopup = null;
                samples++;
            }
            bool Run(GameObject target) => skill.HandleEvent(new InventoryActionEvent { Command = "Repair", Actor = player, Item = target });
            void PopupText(string expected)
                => Check(lastPopup == expected && stepOutput.Count == 0 && repair.Prompt == null,
                    $"Wrong repair popup or destination: {lastPopup} / expected {expected}");
            void Failure(string gate, string zh, string en, GameObject target = null)
            {
                Start(gate);
                Check(!Run(target ?? item) && repair.EnergyCalls == 0, $"Repair gate {gate} consumed a turn or let the action through.");
                PopupText(Text(zh, en));
            }

            Failure("confusion", "你太迷糊了，没法修理。", "You're too confused to do that.");
            Failure("flight", $"你够不着{display}，没法修理。", "You cannot reach " + item.t() + " to repair " + item.them + ".");
            Failure("phase", "你与{{G|格栅}}不在同一相位，无法修理。",
                "You are out of phase with " + plural.t() + " and cannot repair " + plural.them + ".", plural);
            Failure("hostiles", "敌对生物就在附近，你没法修理。", "You can't repair with hostile creatures nearby.");
            var examiner = new Examiner { ParentObject = item, Complexity = 4, KeepTile = true, Unknown = null, Alternate = null, EpistemicStatus = 0 };
            item.AddPart(examiner, DoRegistration: false);
            string PrefixName(GameObject target) => target.t(AsIfKnown: false, Single: true);
            Failure("unknown", $"你得先弄懂{display}，才能修理。", "You cannot repair " + PrefixName(item) + " until you understand " + item.them + ".");
            examiner.EpistemicStatus = 2;
            item.SetIntProperty("NoRepair", 1);
            Failure("no-repair", $"你无法修理{display}。", "You cannot repair " + PrefixName(item) + ".");
            item.RemoveIntProperty("NoRepair");

            string cost = new BitCost("RR").ToString();
            string Poor(string have) => Text($"修理{display}需要 <{cost}>，你的工匠元件不够。\n\n现有元件\n{have}",
                $"You don't have <{cost}> to repair {PrefixName(item)}. You have:\n\n{have}");
            Start();
            Check(!Run(item) && repair.EnergyCalls == 0 && locker.GetTotalBitCount() == 0, "Empty repair inventory changed.");
            PopupText(Poor(chinese ? "没有工匠元件" : "no bits"));
            locker.AddBits("G");
            string inventory = locker.GetBitsString();
            Check(inventory.Contains("{{C|1}}") && inventory.Contains(BitType.BitMap['G'].Description)
                && (chinese ? inventory.Any(c => c > 127 && char.IsLetter(c)) : !inventory.Any(c => c > 127 && char.IsLetter(c))),
                "The stock inventory did not read its localized bit blueprint: " + inventory);
            Start();
            Check(!Run(item) && repair.EnergyCalls == 0 && locker.GetTotalBitCount() == 1, "Insufficient repair inventory changed.");
            PopupText(Poor(inventory));

            locker.AddBits("RRR");
            Check(item.ApplyEffect(new Broken()) && item.IsBroken(), "Breakable repair fixture did not become broken.");
            var menuFactory = (Factory)AccessTools.Field(AccessTools.Inner(typeof(InventoryActionBlueprint), "InternalFactory"), "Instance").GetValue(null);
            var menuPaths = chinese ? new[] { stock, workshop } : new[] { stock };
            foreach (string path in menuPaths)
            {
                using var stream = File.OpenRead(Path.Combine(path, "InventoryActions.xml"));
                using var reader = new BlueprintReader(stream, menuFactory);
                reader.MoveToContent();
                reader.ReadBlueprint(menuFactory);
            }
            menuFactory.Finish();
            VerifyStockEquipmentMenus(chinese, player);
            foreach (var (command, en, zh) in new[] {
                ("CookWhipUp", "Whip up a meal.", "随手做一顿饭。"),
                ("CookPreserve", "Preserve your fresh foods.", "把新鲜食物加工成食材。"),
                ("CookPreserveExotic", "Preserve your exotic foods.", "把特殊食物加工成食材。"),
            })
            {
                var cooking = new GetCookingActionsEvent { Actor = player, Object = item };
                var entry = cooking.AddXMLAction(command);
                string caption = chinese ? zh + StatusMark : en;
                Check(entry.Command == command && entry.Display == caption && Campfire.EnabledDisplay(false, entry) == "&K" + caption,
                    "The stock cooking XML action lost its original command or disabled color: " + command);
                var authored = new InventoryActionBlueprint { Name = command, Display = "Mod cooking option", Command = command, Key = "x" };
                Check(authored.Create().Display == authored.Display && authored.Create().Key == 'x',
                    "A custom cooking action was overwritten: " + command);
            }
            foreach (var (id, command) in new[] { ("PowerSwitchOff", "PowerSwitchOff"), ("RemotePowerSwitchOff", "RemotePowerSwitchOff"),
                                                   ("ToggleForceEmitterDeactivate", "ToggleForceEmitter") })
            {
                var switches = new GetInventoryActionsEvent { Actor = player, Object = item };
                var deactivate = switches.AddXMLAction(id);
                Check(deactivate.Command == command && deactivate.Key == 'a' && deactivate.Display == (chinese ? "关闭" + StatusMark : "deactivate"),
                    "The stock power-switch XML action did not preserve its command and localized label: " + command);
            }
            Console.WriteLine("Inventory blueprint action archive: three original cooking and three deactivation rows, commands, color and authored fallback.");
            var menu = new OwnerGetInventoryActionsEvent { Actor = player, Object = item };
            skill.HandleEvent(menu);
            var action = menu.Actions?["RepairOnActor"];
            Check(action != null && action.Display == (chinese ? "修理" : "repair")
                && action.Command == "Repair" && action.FireOnActor && action.Key == 'R' && action.Default == 25,
                "The repair inventory action did not read its existing XML display or preserved behavior.");
            string Success() => Text($"你修好了{display}。", "You repair " + PrefixName(item) + ".");
            foreach (DialogResult choice in new[] { DialogResult.Cancel, DialogResult.No, DialogResult.Yes })
            {
                string have = locker.GetBitsString();
                string prompt = Text($"要花费 <{cost}> 修理{display}吗？\n\n现有元件\n{have}",
                    $"Do you want to spend <{cost}> to repair {PrefixName(item)}? You have:\n\n{have}");
                string success = Success();
                Start(choice: choice);
                Run(item);
                Check(repair.Prompt == prompt && lastPopup == null && repair.EnergyCalls == 1,
                    "Repair prompt, options or time did not match: " + repair.Prompt);
                if (choice == DialogResult.Yes)
                    Check(!item.IsBroken() && locker.GetBitCount('R') == 1
                        && stepOutput.SequenceEqual(new[] { ("popup", success, true) }), "Confirmed repair changed its effects, costs or log flags.");
                else
                    Check(item.IsBroken() && locker.GetBitCount('R') == 3 && stepOutput.Count == 0, "Declined repair changed the item or cost.");
            }

            Start();
            skill.RepairResultPartialSuccess(player, item);
            PopupText(Text($"你在修理{display}时取得了一些进展。", "You make some progress repairing " + PrefixName(item) + "."));
            Check(!item.IsBroken(), "Partial repair changed the item.");
            Start();
            skill.RepairResultFailure(player, item);
            PopupText(Text($"你想不出该怎么修理{display}。", "You can't figure out how to fix " + PrefixName(item) + "."));
            Check(!item.IsBroken(), "Failed repair changed the item.");

            Start();
            string originalBreak = "You think you broke " + item.them + "...";
            skill.RepairResultCriticalFailure(player, item);
            Check(item.IsBroken(), "The original critical failure no longer applies Broken.");
            PopupText(Text($"你觉得自己好像把{display}弄坏了……", originalBreak));

            Start();
            item.SetIntProperty("CantDestroyOnRepair", 1);
            skill.RepairResultCriticalFailure(player, item);
            PopupText(Text($"你想不出该怎么修理{display}。", "You can't figure out how to fix " + PrefixName(item) + "."));
            Check(item.IsBroken() && repair.DestroyCalls == 0, "Protected equipment reached destruction.");
            item.RemoveIntProperty("CantDestroyOnRepair");

            Start();
            skill.RepairResultCriticalFailure(player, item);
            string destruction = stepOutput.Single().Message;
            Check(repair.DestroyCalls == 1 && lastPopup == null && stepOutput[0].Channel == "log"
                && (chinese ? destruction.Contains("毁") && destruction.Contains(display) : destruction.Contains("accidentally destroy")),
                "The existing destruction log or original destruction call was lost: " + destruction);
            foreach (bool visible in new[] { false, true })
            {
                Start(visible ? "visible" : "hidden");
                skill.RepairResultCriticalFailure(npc, item);
                Check(repair.DestroyCalls == 1 && lastPopup == null && stepOutput.Count == (visible ? 1 : 0),
                    "NPC repair destruction changed its original visibility or effect.");
                if (visible)
                {
                    string otherDestruction = stepOutput[0].Message;
                    Check(stepOutput[0].Channel == "log" && otherDestruction.Contains(display)
                        && (chinese ? otherDestruction == $"修理工失手毁坏了{display}！"
                            : otherDestruction.Contains("echanic") && otherDestruction.Contains("destroy")),
                        "The visible NPC destruction log did not use its original actor and item: " + otherDestruction);
                }
            }

            int before = locker.GetTotalBitCount();
            string rewardSuccess = Success();
            Stat.Rnd = new Random(37);
            Stat.Rand = new Random(78);
            string reward = BitType.GetRandomBits("3d6".Roll(), item.GetComplexity());
            Stat.Rnd = new Random(37);
            Stat.Rand = new Random(78);
            Start();
            skill.RepairResultExceptionalSuccess(player, item);
            string glyphs = BitType.GetDisplayString(reward);
            Check(!item.IsBroken() && locker.GetTotalBitCount() == before + reward.Length
                && stepOutput.SequenceEqual(new[] { ("popup", rewardSuccess, true) })
                && lastPopup == Text($"你得到了工匠元件 <{{{{|{glyphs}}}}}>。", $"You receive tinkering bits <{{{{|{glyphs}}}}}>"),
                "Exceptional repair changed the colored reward, its amount or success output: " + lastPopup);
            Start();
            Check(item.ApplyEffect(new Broken()), "NPC repair fixture did not become broken.");
            skill.RepairResultSuccess(npc, item);
            Check(!item.IsBroken() && lastPopup == null && stepOutput.Count == 0, "NPC repair changed player output or repair effects.");

            Console.WriteLine($"Repair displays: {(chinese ? "zh" : "en")} {samples} native branches, original choices, qualifying conditions, effects and color.");
            tinkeringUsesNativeEmit = true;
            var mine = new Tinkering_Mine { ParentObject = item, Explosive = item };
            bool MineResult(bool auto, string text) => auto
                ? lastPopup == null && stepOutput.Count == 1 && stepOutput[0].Channel == "log" && stepOutput[0].Message == text
                : stepOutput.Count == 0 && lastPopup == text && lastPopupLogged;
            foreach (bool auto in new[] { true, false })
            {
                mine.Armed = true;
                Start();
                mine.DisarmingResultPartialSuccess(player, item, auto);
                string partial = Text($"你在拆除{display}的引信时取得了一些进展。",
                    "You make some progress disarming " + PrefixName(item) + ".");
                Check(mine.Armed && MineResult(auto, partial),
                    $"Partial mine disarming changed state or channel ({auto}): {lastPopup} / {string.Join(", ", stepOutput)}");
                Start();
                mine.DisarmingResultSuccess(player, item, auto);
                string disarmed = Text($"你解除了{display}的引信。", "You disarm " + PrefixName(item) + ".");
                Check(!mine.Armed && MineResult(auto, disarmed),
                    $"Successful mine disarming changed state or channel ({auto}): {lastPopup} / {string.Join(", ", stepOutput)}");
            }
            Start();
            mine.Armed = true;
            mine.DisarmingResultSuccess(npc, item, true);
            Check(!mine.Armed && stepOutput.Count == 0, "NPC disarming emitted a player-only result.");

            Stat.Rnd = new Random(37);
            Stat.Rand = new Random(78);
            string disarmReward = BitType.GetRandomBits("1d4".Roll(), item.GetTier());
            Stat.Rnd = new Random(37);
            Stat.Rand = new Random(78);
            int priorBits = locker.GetTotalBitCount();
            string disarmGlyphs = BitType.GetDisplayString(disarmReward);
            string disarmSuccess = Text($"你解除了{display}的引信。", "You disarm " + PrefixName(item) + ".");
            string disarmBits = Text($"你得到了工匠元件 <{{{{|{disarmGlyphs}}}}}>。", $"You receive tinkering bits <{{{{|{disarmGlyphs}}}}}>");
            Start();
            mine.Armed = true;
            mine.DisarmingResultExceptionalSuccess(player, item, true);
            Check(!mine.Armed && !string.IsNullOrEmpty(disarmReward) && locker.GetTotalBitCount() == priorBits + disarmReward.Length
                && stepOutput.Count == 2 && stepOutput.All(row => row.Channel == "log")
                && stepOutput.Select(row => row.Message).SequenceEqual(new[] { disarmSuccess, disarmBits }),
                "Exceptional mine disarming changed reward order, bits or placement: " + string.Join(", ", stepOutput));
            Console.WriteLine("Mine disarming results: native success, partial progress, automatic and manual channels, quiet NPC success and colored exceptional rewards.");
            VerifyTinkeringDisplays(chinese, harmony, player, locker, Object);
        }
        finally
        {
            tinkeringUsesNativeEmit = false;
            harmony.UnpatchAll(harmony.Id);
            core.Game = previous;
            Stat.Rnd = previousRandom;
            Stat.Rand = previousDice;
            factoryField.SetValue(null, previousFactory);
            BitType.Init();
            stepOutput.Clear();
            lastPopup = null;
        }
    }
}
