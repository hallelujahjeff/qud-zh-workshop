using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Emit;
using System.Xml.Linq;
using ConsoleLib.Console;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using Qud.UI;
using XRL;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Core;
using XRL.Language;
using XRL.Templates;
using XRL.UI;
using XRL.World;
using XRL.World.Anatomy;
using XRL.World.Parts;
using XRL.World.Parts.Mutation;
using XRL.World.Parts.Skill;

internal static partial class QuestPreviewProbe
{
    private static string acquiredAbilityKey;
    private static int acquiredAbilityKeyLookups;

    private static (Cell Cell, string Picker, string Failure, int Energy) turretTextFixture;

    private static bool CaptureTurretPicker(string Label, ref Cell __result)
    {
        turretTextFixture.Picker = Label;
        __result = turretTextFixture.Cell;
        return false;
    }

    private static bool CaptureTurretFailure(string Message, ref bool __result)
    {
        turretTextFixture.Failure = Message;
        __result = false;
        return false;
    }

    private static bool CaptureTurretEnergy(int Amount, string Type, ref bool __result)
    {
        Check(Type == "Tinker Deploy Turret" && Amount == 1000, "The original turret deployment changed its energy cost.");
        turretTextFixture.Energy += Amount;
        __result = true;
        return false;
    }

    private static IEnumerable<CodeInstruction> OmitTurretSpawnInProbe(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var count = AccessTools.DeclaredField(typeof(TurretTinker), nameof(TurretTinker.MaxTurretsPlaced));
        int afterCount = code.FindIndex(op => op.StoresField(count)) + 1;
        int energy = code.FindIndex(op => op.LoadsConstant("Tinker Deploy Turret"));
        int beforeEnergy = energy - 3;
        Check(afterCount > 0 && beforeEnergy > afterCount && code[beforeEnergy].IsLdarg(0) && code[energy - 1].LoadsConstant(1000)
            && code.Skip(afterCount).Take(beforeEnergy - afterCount)
            .All(op => !op.labels.Any() && !op.blocks.Any()), "The turret fixture cannot isolate object creation from the native state changes.");
        for (int i = afterCount; i < beforeEnergy; i++)
            code[i] = new CodeInstruction(OpCodes.Nop);
        return code;
    }

    private static void VerifyArchivedTurretTinker(bool chinese, string directory, XRLGame game)
    {
        var entry = AccessTools.DeclaredMethod(typeof(TurretTinker), nameof(TurretTinker.FireEvent));
        var calls = PatchProcessor.GetCurrentInstructions(entry);
        Check(calls.Count(op => op.Calls(AccessTools.DeclaredMethod(typeof(TurretTinkerDisplayPatch), "DisplayName"))) == 2
            && calls.Count(op => op.Calls(AccessTools.DeclaredMethod(typeof(TurretTinkerDisplayPatch), "Label"))) == 2,
            "Not every original turret output is bound to its archived template.");
        var fixture = new Harmony("qudzh.verify.turret.tinker.display");
        var prior = game.Player._Body;
        var actor = CookbookObject("Turret maker fixture", "turret maker");
        actor.AddPart(new ActivatedAbilities { _ParentObject = actor }, DoRegistration: false);
        actor.SetIntProperty("HasAccessAbilities", 3);
        var part = new TurretTinker { ParentObject = actor, TurretType = "Fixture weapon", Cooldown = "5" };
        using var output = new StreamWriter(Path.Combine(directory, "harmony-archived-turret-tinker-" + (chinese ? "zh" : "en") + ".jsonl"));
        void Record(string test, string shown) => output.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { test, shown }));
        string Name(int count) => chinese ? "工匠炮塔 [剩余 " + count + " 座]" : "Tinker Turret  [" + count + " remaining]";
        try
        {
            game.Player._Body = actor;
            fixture.Patch(AccessTools.DeclaredMethod(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.PickDirection),
                new[] { typeof(string), typeof(GameObject) }), prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(CaptureTurretPicker)));
            fixture.Patch(AccessTools.DeclaredMethod(typeof(global::Extensions), nameof(global::Extensions.ShowFailure), new[] { typeof(GameObject), typeof(string) }),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(CaptureTurretFailure)));
            fixture.Patch(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.UseEnergy),
                new[] { typeof(int), typeof(string), typeof(string), typeof(int?), typeof(bool) }),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(CaptureTurretEnergy)));
            fixture.Patch(entry, transpiler: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(OmitTurretSpawnInProbe)) { priority = Priority.Last });
            bool Trigger(string id) => part.FireEvent(Event.New(id));

            part.MaxTurretsPlaced = 12;
            Trigger("EnteredCell");
            var ability = actor.GetActivatedAbility(part.ActivatedAbilityID);
            Check(ability?.DisplayName == Name(12) && ability.Command == "CommandTinkerTurret", "Wrong original turret registration or command.");
            Record("registered", ability.DisplayName);
            string oldTurretType = part.TurretType;
            foreach (var (turretType, raw, localized) in new[] {
                (null, "turret", "炮塔"), ("*fixture", "random turret", "随机型号炮塔"), ("@fixture", "dynamic turret", "按环境选型的炮塔"),
            })
            {
                part.TurretType = turretType;
                var stats = new StatCollector { mode = "ability CommandTinkerTurret" };
                part.CollectStats(stats);
                var text = new XRL.World.Text.Delegates.VariableContext();
                XRL.World.Text.Delegates.XMLTemplateReplacers.Value(text, stats, "TurretName", "", false);
                Check(stats.Get("TurretName") == raw && text.Value.ToString() == (chinese ? localized : raw),
                    "The original turret producer changed its saved key or skipped the name display: " + text.Value);
            }
            part.TurretType = oldTurretType;
            Console.WriteLine("Turret stats: original collection, three generic names and raw English keys.");

            part.MaxTurretsPlaced = 1;
            turretTextFixture = default;
            Trigger("CommandTinkerTurret");
            string prompt = chinese ? "工匠炮塔" : "Tinker Turret";
            Check(turretTextFixture.Picker == prompt && turretTextFixture.Failure == null && turretTextFixture.Energy == 0 && part.MaxTurretsPlaced == 1
                && actor.GetActivatedAbility(part.ActivatedAbilityID) == ability && ability.DisplayName == Name(12),
                "Canceling placement changed its prompt, charge or ability.");
            Record("picker", turretTextFixture.Picker);

            turretTextFixture.Cell = new Zone(8, 8).GetCell(3, 3);
            Trigger("CommandTinkerTurret");
            Check(part.MaxTurretsPlaced == 0 && actor.GetActivatedAbility(part.ActivatedAbilityID) == ability && ability.DisplayName == Name(0)
                && part.GetMyActivatedAbilityCooldownTurns(part.ActivatedAbilityID) == 5 && turretTextFixture.Energy == 1000,
                "Deploying a turret did not preserve the display name, identity or exact cooldown: " + ability.DisplayName);
            Record("updated", ability.DisplayName);
            Check(turretTextFixture.Failure == (chinese ? "你没有可放置的炮塔了。" : "You are out of turrets to place."),
                "Wrong original turret depletion notice: " + turretTextFixture.Failure);
            Record("empty", turretTextFixture.Failure);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            game.Player._Body = prior;
            turretTextFixture = default;
        }
        Console.WriteLine("Archived turret tinker: ability registration and refresh, original direction picker, cancellation and depletion.");
    }

    private static bool FixtureAbilityMenuCommandKey(XRL.World.Text.Delegates.VariableContext Context, ref string __result)
    {
        Check(Context.Parameters.Count == 1 && Context.Parameters[0] == "CmdAbilities", "The tutorial looked up a different game command.");
        acquiredAbilityKeyLookups++;
        __result = acquiredAbilityKey;
        return false;
    }

    private static void VerifyNativeAbilityAcquisition(bool chinese, string directory)
    {
        var old = XRLCore.Core;
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.Player = new GamePlayer();
        GameObject Actor()
        {
            var actor = Blank<GameObject>();
            GC.SuppressFinalize(actor);
            actor.PartsList = new PartRack(8);
            actor.IntProperty = new Dictionary<string, int>();
            actor.Abilities = new ActivatedAbilities { _ParentObject = actor };
            return actor;
        }
        var player = Actor();
        var npc = Actor();
        core.Game.Player._Body = player;
        var fixture = new Harmony("qudzh.verify.acquired-ability");
        try
        {
            XRLCore.Core = core;
            fixture.Patch(AccessTools.DeclaredMethod(typeof(XRL.World.Text.Delegates.VariableReplacers), "CommandKey"),
                prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(FixtureAbilityMenuCommandKey))));
            using var rows = new StreamWriter(Path.Combine(directory, "harmony-ability-acquisition-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (var (route, subject, accessible, silent, partSilent, binding) in new[] {
                ("rookie-single-key", player, 0, false, false, "{{keybind|F4}}"),
                ("rookie-modifier-key", player, 2, false, false, "{{keybind|Ctrl+K}}"),
                ("rookie-unbound", player, 2, false, false, "{{K|~CmdAbilities}}"),
                ("experienced", player, 3, false, false, "{{keybind|F4}}"),
                ("silent-call", player, 0, true, false, "{{keybind|F4}}"),
                ("silent-part", player, 0, false, true, "{{keybind|F4}}"),
                ("npc", npc, 0, false, false, "{{keybind|F4}}"),
            })
            {
                subject.SetIntProperty("HasAccessAbilities", accessible);
                subject.Abilities.Silent = partSilent;
                acquiredAbilityKey = binding;
                acquiredAbilityKeyLookups = 0;
                lastPopup = null;
                lastPopupLogged = false;
                stepOutput.Clear();
                string command = "FixtureAbilityAcquisition-" + route;
                var id = subject.Abilities.AddAbility("Conk", command, "Skills", Description: "Fixture ability description",
                    Silent: silent, CommandForDescription: "CommandConk");
                var ability = subject.GetActivatedAbility(id);
                bool shown = subject == player && !silent && !partSilent;
                bool tutorial = shown && accessible < 3;
                string expected = shown ? (chinese ? "你获得了主动能力{{Y|敲头}}。" : "You have gained the activated ability {{Y|Conk}}.") : null;
                if (tutorial)
                    expected += "\n" + (chinese ? (route == "rookie-unbound" ? "（主动能力菜单{{K|尚未绑定快捷键}}）"
                        : "（按 " + binding + " 使用主动能力）") : "(press " + binding + " to use activated abilities)");
                Check(ability != null && ability.ID == id && ability.Command == command && ability.Class == "Skills" && ability.DisplayName == "Conk"
                    && ability.Description == "Fixture ability description" && subject.GetIntProperty("HasAccessAbilities") == accessible
                    && acquiredAbilityKeyLookups == (tutorial ? 1 : 0) && lastPopup == expected && lastPopupLogged == shown && stepOutput.Count == 0,
                    "The native acquisition changed its stored identity, tutorial gate, command key or popup: " + route + " / " + lastPopup);
                rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { route, text = lastPopup, logged = lastPopupLogged,
                    keyLookups = acquiredAbilityKeyLookups, binding, command = ability.Command, name = ability.DisplayName, access = accessible }));
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            XRLCore.Core = old;
            acquiredAbilityKey = null;
            acquiredAbilityKeyLookups = 0;
            lastPopup = null;
            lastPopupLogged = false;
            stepOutput.Clear();
            AbilityManager.RefreshPlayerAbilities();
        }
        Console.WriteLine("Native ability acquisition: original popup, first-use tutorial and binding states, unchanged ability identity, and silent branches.");
    }

    private static IEnumerable<CodeInstruction> StopAbilityCategoryAfterText(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var sink = AccessTools.DeclaredMethod(typeof(XRL.World.Text.ReplaceBuilder), "SetUITextSkin", new[] { typeof(UITextSkin) });
        int site = code.FindIndex(op => op.Calls(sink));
        Check(site >= 0 && code[site + 1].opcode == OpCodes.Pop, "The original category text no longer precedes its Unity icon update.");
        code.Insert(site + 2, new CodeInstruction(OpCodes.Ret));
        return code;
    }

    private static void VerifyAbilityCategoryRows(bool chinese)
    {
        const string scope = "AbilityManagerLine Category and Collapse";
        const string template = "=collapsed.collapsed= =category=";
        var nativeRow = Blank<AbilityManagerLine>();
        nativeRow.text = Blank<UITextSkin>();
        var context = new AbilityManagerLine.Context();
        AccessTools.DeclaredField(typeof(AbilityManagerLine), "context").SetValue(nativeRow, context);
        var fixture = new Harmony("qud.zh.probe.ability.category.rows");
        var prior = capturedSkins;
        try
        {
            fixture.Patch(AccessTools.DeclaredMethod(typeof(AbilityManagerLine), nameof(AbilityManagerLine.setData)),
                transpiler: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(StopAbilityCategoryAfterText)) { priority = Priority.Last });
            capturedSkins = new List<(UITextSkin, string)>();
            foreach (var (raw, localized) in new[] {
                ("Abilities", "能力"), ("Cybernetics", "义体"), ("Items", "物品"), ("Maneuvers", "战术动作"),
                ("Mental Mutations", "精神变异"), ("Onboard Systems", "机载系统"), ("Physical Mutations", "肉体变异"),
                ("Skills", "技能"), ("Stances", "姿态"), ("Tinkering", "工匠"), ("Tonics", "药剂"), ("Vehicle", "载具"),
                ("Custom category", "Custom category"),
            })
            foreach (bool collapsed in new[] { false, true })
            {
                string expected = Strings._T(scope, template).SetArgument("collapsed", collapsed)
                    .SetArgument("category", chinese ? localized : raw).ToString();
                var data = new AbilityManagerLineData { category = raw, collapsed = collapsed, Id = "Category " + raw };
                capturedSkins.Clear();
                nativeRow.setData(data);
                Check(ReferenceEquals(context.data, data) && data.category == raw && data.collapsed == collapsed
                    && data.Id == "Category " + raw && capturedSkins.Count == 1
                    && ReferenceEquals(capturedSkins[0].Target, nativeRow.text) && capturedSkins[0].Text == expected,
                    "The original ability row changed its category identity, collapse state or label: " + raw);
            }
        }
        finally
        {
            capturedSkins = prior;
            fixture.UnpatchAll(fixture.Id);
        }
        Console.WriteLine("Ability category rows: twelve stock categories, custom fallback, original collapse state and stable IDs.");
    }

    private static void VerifyAbilityLifecycle(bool chinese, string auditDirectory, string stock, string workshop)
    {
        const string Scope = "HallelujahJeff.QudZh.AbilityStatus";
        const string PatchNamespace = "HallelujahJeff.QudZhWorkshopProbe.";
        var warnings = AccessTools.TypeByName(PatchNamespace + "AbilityWarningPatch");
        if (warnings == null)
            return;
        var audit = new List<string> { "Path,Display" };
        void Record(string path, string value)
            => audit.Add(string.Join(",", new[] { path, value }.Select(text => "\"" + text.Replace("\"", "\"\"") + "\"")));

        var ability = new ActivatedAbilityEntry { Command = "CommandConk", DisplayName = "Conk",
            CommandCooldown = new CommandCooldown("CommandConk", 1) };
        string name = chinese ? "敲头" : "Conk";
        foreach (var sample in new[] { (1, 1, "round"), (33, 4, "rounds") })
        {
            ability.CommandCooldown.Segments = sample.Item1;
            string expected = chinese ? $"还要等 {{{{C|{sample.Item2} 回合}}}}，才能使用{{{{C|{name}}}}}。"
                : $"You must wait {{{{C|{sample.Item2} {sample.Item3}}}}} before using {{{{C|{name}}}}}.";
            string actual = ability.NotUsableDescription;
            Check(actual == expected && ability.CommandCooldown.Segments == sample.Item1, "Wrong cooldown output: " + actual);
            Record("cooldown " + sample.Item2, actual);
        }
        ability.ActiveToggle = ability.Toggleable = ability.ToggleState = true;
        Check(ability.NotUsableDescription == null, "Cooldown prevented turning off an active ability.");
        ability.Enabled = false;
        string generic = ability.NotUsableDescription;
        Check(generic == (chinese ? "暂时无法使用{{C|敲头}}。" : "{{C|Conk}} can't be used at this time."),
            "Wrong generic disabled output: " + generic);
        Record("generic disabled", generic);

        foreach (string raw in new[] { "You can only prowl at night.", "You've already prowled tonight." })
        {
            ability.DisabledMessage = raw;
            Check(ability.NotUsableDescription == raw, "An unrelated disabled reason was replaced.");
            ability._DescriptionCommand = "CommandToggleNocturnalApex";
            string key = Scope + ":Disabled:" + raw;
            string expected = raw;
            if (chinese)
                Check(Strings.TryGetString(Scope, key, out expected), "Missing Prowl reason " + raw);
            Check(ability.NotUsableDescription == expected && ability.DisabledMessage == raw, "Wrong Prowl reason.");
            Record("Prowl disabled", expected);
            ability._DescriptionCommand = null;
        }
        ability._DescriptionCommand = "CommandToggleNocturnalApex";
        ability.DisabledMessage = "Custom reason from another mod";
        Check(ability.NotUsableDescription == ability.DisabledMessage, "An unknown disabled reason lost its fallback.");

        void Render(string context, string source, string key, object value, string expected)
        {
            string actual = Strings._T(context, source).SetArgument(key, value).ToString();
            Check(actual == expected, "Wrong ability template for " + context + ": " + actual);
            Record(context, actual);
        }
        Render("AbilityManagerScreen HandleRebind PressTheKeyToBind", "Press the keyboard key to bind to =ability.name|color:w=",
            "ability", new ActivatedAbilityEntry { Command = "CommandConk", DisplayName = "Conk" },
            chinese ? "按下要设为{{w|敲头}}快捷键的按键。" : "Press the keyboard key to bind to {{w|Conk}}");
        Render("AbilityManagerScreen HandleRebind AlreadySystemMenu", "=bindingKey= is already bound to the system menu.",
            "bindingKey", "{{Y|Ctrl+K}}", chinese ? "{{Y|Ctrl+K}} 已用于打开系统菜单。" : "{{Y|Ctrl+K}} is already bound to the system menu.");
        Render("AbilityManagerScreen Search No Match", "No activated abilities found for '=searchtext='.", "searchtext", "R+2",
            chinese ? "找不到与「R+2」匹配的主动能力。" : "No activated abilities found for 'R+2'.");
        Render("Ability bar, skill cooldown update", " [=turns.things:turn=]", "turns", 7, chinese ? " [7 回合]" : " [7 turns]");
        var gained = AccessTools.TypeByName(PatchNamespace + "AbilityGainedPatch");
        var appendTutorial = AccessTools.Method(gained, "AppendTutorial");
        if (appendTutorial != null)
            Check(PatchProcessor.GetCurrentInstructions(AccessTools.Method(typeof(ActivatedAbilities), nameof(ActivatedAbilities.AddAbility)))
                .Count(instruction => instruction.Calls(appendTutorial)) == 1, "The acquisition tutorial lost its original output binding.");

        var actor = Blank<GameObject>();
        GC.SuppressFinalize(actor);
        actor.Abilities = new ActivatedAbilities { _ParentObject = actor };
        actor.PartsList = new PartRack(8);
        actor.IntProperty = new Dictionary<string, int>();
        actor.SetIntProperty("HasAccessAbilities", 3);
        var oldCore = XRLCore.Core;
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.Player = new GamePlayer { _Body = actor };
        XRLCore.Core = core;
        try
        {
            lastPopup = null;
            var id = actor.Abilities.AddAbility("Conk", "FixtureConk", "Skills", "Custom description",
                CommandForDescription: "CommandConk");
            string expected = chinese ? "你获得了主动能力{{Y|敲头}}。" : "You have gained the activated ability {{Y|Conk}}.";
            var added = actor.GetActivatedAbility(id);
            Check(lastPopup == expected && added.Command == "FixtureConk" && added.ID == id
                && added.DisplayName == "Conk" && added.Class == "Skills", "Wrong acquired ability popup or identity: " + lastPopup);
            Record("acquired popup", lastPopup);
            VerifyArchivedAbilityEntries(chinese, actor, Record);
            VerifyStanceAndMutationAbilities(chinese, actor, Record);
            VerifyDynamicMutationAbilities(chinese, actor, Record);
            VerifyRegisteredMutationAbilities(chinese, actor, stock, Record);
            VerifyOpportunisticRefresh(chinese, Record);
            WithWorkshopStatusStrings(chinese, workshop, () => VerifyQuickenMindRefresh(chinese, Record));
            VerifyAbilityRecoilerNames(chinese, actor, core.Game, Record);
            VerifyRecoilAbilityPrompts(chinese, actor, Record);
            if (AccessTools.TypeByName(PatchNamespace + "InventoryAbilityEditDisplayPatch") != null)
                WithWorkshopStatusStrings(chinese, workshop, () => VerifyInventoryAbilityNames(chinese, core.Game, Record));
            lastPopup = null;
            actor.Abilities.AddAbility("Silent fixture", "SilentFixture", "Skills", Silent: true);
            Check(lastPopup == null, "Registering a silent ability showed a popup.");
            if (AccessTools.TypeByName(PatchNamespace + "AbilityLogPatch") != null)
                VerifyAbilityLog(chinese, actor, added, Record);
        }
        finally
        {
            XRLCore.Core = oldCore;
            AbilityManager.RefreshPlayerAbilities();
        }

        var panel = Blank<AbilityManagerScreen>();
        panel.rightSideIcon = Blank<UIThreeColorProperties>();
        panel.rightSideHeaderText = Blank<UITextSkin>();
        panel.rightSideDescriptionArea = Blank<UITextSkin>();
        var category = new AbilityManagerLineData { category = "Physical Mutations", Id = "Category Physical Mutations", collapsed = true };
        capturedSkins = new List<(UITextSkin, string)>();
        try
        {
            panel.HandleHighlightLeft(category);
            string shown = capturedSkins.Single(item => ReferenceEquals(item.Target, panel.rightSideHeaderText)).Text;
            Check(shown == (chinese ? "肉体变异" : "Physical Mutations") && category.collapsed
                && category.Id == "Category Physical Mutations", "Wrong category display or collapse identity: " + shown);
            Record("category panel", shown);
            foreach (string reason in new[] { null, ability.DisabledMessage })
            {
                ability.DisabledMessage = reason;
                lastPopup = null;
                panel.HandleSelectLeft(new AbilityManagerLineData { ability = ability });
                Check(lastPopup == ability.NotUsableDescription && !string.IsNullOrEmpty(lastPopup),
                    "The modern denial popup lost the stock reason.");
                Record("modern denial popup", lastPopup);
            }
        }
        finally
        {
            capturedSkins = null;
        }

        var module = typeof(GameObject).Module;
        var text = AccessTools.TypeByName(PatchNamespace + "AbilityStatusText");
        var translate = AccessTools.Method(warnings, "Warning");
        var confirm = AccessTools.Method(warnings, "Confirm");
        var rules = ((int Token, string Loc, string Source)[])AccessTools.Field(warnings, "Archive").GetValue(null);
        var selfTargets = (int[])AccessTools.Field(warnings, "SelfTargetTokens").GetValue(null);
        var warningInstructions = rules.Select(rule => rule.Token).Distinct().ToDictionary(token => token,
            token => PatchProcessor.GetCurrentInstructions(module.ResolveMethod(token)));
        var previousSorts = AbilityManagerScreen.SortModes;
        try
        {
            WithWorkshopStatusStrings(chinese, workshop, () =>
            {
                AbilityManagerScreen.SortModes = null;
                for (int mode = 0; mode <= 1; mode++)
                {
                    panel.CurrentSortMode = mode;
                    string sort = panel.GetSortModeDescription();
                    string label = chinese ? mode == 0 ? "自定义" : "按类别" : mode == 0 ? "Custom" : "By Class";
                    Check(sort.Contains("{{w|" + label + "}}") && panel.CurrentSortMode == mode,
                        "The native sort description lost its active mode or color: " + sort);
                    Record("native sort mode " + mode, sort);
                }
            });
        }
        finally
        {
            AbilityManagerScreen.SortModes = previousSorts;
        }
        Check(rules.Length == 21 && selfTargets.Length == 2, "Incomplete warning bootstrap.");
        foreach (var rule in rules)
        {
            var code = warningInstructions[rule.Token];
            Check(Enumerable.Range(2, code.Count - 2).Count(i => code[i].Calls(translate) && code[i - 1].LoadsConstant(rule.Loc)
                && code[i - 2].LoadsConstant(rule.Source)) == 1, "Wrong fixed warning insertion: " + rule.Loc);
            string expected = rule.Source;
            if (chinese)
                Check(Strings.TryGetString(Scope, Scope + ":Warning:" + rule.Loc, out expected), "Missing warning " + rule.Loc);
            string actual = (string)translate.Invoke(null, new object[] { rule.Source, rule.Loc });
            Check(actual == expected, "Wrong fixed warning output: " + rule.Loc);
            Record(rule.Loc, actual);
        }
        foreach (int token in selfTargets)
        {
            var code = PatchProcessor.GetCurrentInstructions(module.ResolveMethod(token));
            Check(code.Count(i => i.Calls(confirm)) == 1 && code.Any(i => i.operand is System.Reflection.MethodInfo target
                && target.Name == nameof(Popup.ShowYesNoCancel)), "Wrong self-target prompt consumer.");
        }
        foreach (string reflexive in new[] { "yourself", "yourselves" })
        {
            string source = "Are you sure you want to target " + reflexive + "?";
            string actual = (string)confirm.Invoke(null, new object[] { source });
            Check(actual == (chinese ? "确定要以自己为目标吗？" : source), "Wrong self-target prompt.");
            Record("self-target " + reflexive, actual);
        }

        var categoryText = AccessTools.Method(text, "AbilityCategory");
        var line = AccessTools.Method(typeof(AbilityManagerLine), nameof(AbilityManagerLine.setData));
        Check(PatchProcessor.GetCurrentInstructions(line).Count(i => i.Calls(categoryText)) == 1
            && (string)categoryText.Invoke(null, new object[] { "Custom category" }) == "Custom category",
            "The modern category row did not preserve custom keys.");
        VerifyAbilityCategoryRows(chinese);
        var rebind = AccessTools.AsyncMoveNext(AccessTools.Method(typeof(AbilityManagerScreen), nameof(AbilityManagerScreen.HandleRebindAsync)));
        var rebindCode = PatchProcessor.GetCurrentInstructions(rebind);
        var conflict = AccessTools.Method(typeof(KeybindsScreen), nameof(KeybindsScreen.ConfirmDynamicConflictBind));
        var inlineName = AccessTools.DeclaredMethod(typeof(AbilityBindingConflictPatch), nameof(AbilityBindingConflictPatch.InlineName));
        Check(Enumerable.Range(1, rebindCode.Count - 1).Count(i => rebindCode[i].Calls(conflict)
            && rebindCode[i - 1].Calls(inlineName)) == 1, "The conflict dialog did not receive the inline ability name.");
        var stasis = new ActivatedAbilityEntry { Command = "CommandStasisEntangler", DisplayName = "Stasis Entangler" };
        var custom = new ActivatedAbilityEntry { Command = "QudZhFixtureBinding", DisplayName = "Custom ability〔第2轮〕" };
        Check(AbilityStatusText.AbilityName(stasis) == (chinese ? "停滞缠结器〔第2轮〕" : stasis.DisplayName)
            && AbilityBindingConflictPatch.InlineName(stasis) == (chinese ? "停滞缠结器" : stasis.DisplayName)
            && AbilityBindingConflictPatch.InlineName(custom) == custom.DisplayName
            && stasis.DisplayName == "Stasis Entangler",
            "The ability binding conflict lost the original display identity or embedded a review marker.");
        Console.WriteLine("Archived ability key conflict: original async consumer, unmarked translated insertion and English raw fallback.");
        var keyRebind = AccessTools.AsyncMoveNext(AccessTools.DeclaredMethod(typeof(KeybindsScreen), nameof(KeybindsScreen.HandleRebindAsync),
            new[] { typeof(GameCommand), typeof(int), typeof(ControlManager.InputDeviceType) }));
        var keyRebindCode = PatchProcessor.GetCurrentInstructions(keyRebind);
        var commandText = AccessTools.DeclaredMethod(typeof(ClassicKeyMappingPatch), nameof(ClassicKeyMappingPatch.Command));
        var rawDisplay = AccessTools.DeclaredField(typeof(GameCommand), nameof(GameCommand.DisplayText));
        var consumers = Enumerable.Range(1, keyRebindCode.Count - 2)
            .Where(i => keyRebindCode[i - 1].LoadsField(rawDisplay) && keyRebindCode[i].Calls(commandText))
            .Select(i => ((System.Reflection.MethodInfo)keyRebindCode[i + 1].operand).Name).ToArray();
        Check(consumers.SequenceEqual(new[] { "RequiredConflictBind", "ConfirmConflictBind" })
            && ClassicKeyMappingPatch.Command("Accept") == (chinese ? "确认" : "Accept")
            && ClassicKeyMappingPatch.Command("Fixture unlisted command") == "Fixture unlisted command",
            "Modern keyboard rebinding lost a conflict label or changed its custom fallback.");
        Console.WriteLine("Modern rebind archive: both original conflict prompt arguments, shared command labels and stock fallback.");
        var emptyText = AccessTools.Method(text, "HudEmptyAbility");
        var hud = AccessTools.Method(typeof(GameManager), "UpdateSelectedAbility");
        string empty = (string)emptyText.Invoke(null, new object[] { " <none>" });
        Check(PatchProcessor.GetCurrentInstructions(hud).Count(i => i.Calls(emptyText)) == 1
            && empty == (chinese ? " <无>" : " <none>"), "Wrong empty ability on the action bar.");
        Record("empty selected ability", empty);
        if (AccessTools.TypeByName(PatchNamespace + "AbilityCooldownPatch") != null)
            VerifyAbilityCooldown(chinese, chinese ? workshop : stock, Record);
        File.WriteAllLines(Path.Combine(auditDirectory, "harmony-ability-lifecycle-" + (chinese ? "zh" : "en") + ".csv"), audit);
        System.Console.WriteLine("Ability lifecycle: gained and silent registration, cooldown and disabled branches, modern display, 21 warnings and two self-target prompts passed.");
    }

    private static void VerifyArchivedAbilityEntries(bool chinese, GameObject actor, Action<string, string> record)
    {
        var samples = new[] {
            ("LOC-008599", 0x06008CD8, "ShadeOilPhase", "Phase", "相位化", false),
            ("LOC-008679", 0x06009A63, "CommandEngulf", "Engulf", "吞覆", false),
            ("LOC-008710", 0x06009CDD, "CommandRunOver", "Run Over", "碾压", false),
            ("LOC-008716", 0x06009DAE, "CommandToggleAnchorSpikes", "Anchor Spikes", "锚定钉", false),
            ("LOC-008729", 0x06009E2F, "CommandActivateCathedra", "Wormhole", "虫洞", false),
            ("LOC-008736", 0x06009E34, "CommandActivateCathedra", "Pyrokinesis Field", "念动力火焰场", false),
            ("LOC-008743", 0x06009E45, "CommandActivateCathedra", "Stunning Force", "震慑力场", false),
            ("LOC-008750", 0x06009E49, "CommandActivateCathedra", "Glitter Bomb", "闪粉炸弹", false),
            ("LOC-008757", 0x06009E82, "CommandToggleFireSuppressionSystem", "Fire Suppression", "灭火系统", false),
            ("LOC-008772", 0x06009F1C, "CommandToggleCyberNightVision", "Night Vision", "夜视", false),
            ("LOC-008780", 0x06009F5F, "CommandTogglePenetratingRadar", "Penetrating Radar", "穿透雷达", false),
            ("LOC-009034", 0x0600C329, "CommandAxeBerserk", "Berserk!", "狂暴！", false),
            ("LOC-009088", 0x0600C3F5, "CommandCudgelSlam", "Slam", "猛击", false),
            ("LOC-009104", 0x0600C45D, "CommandDeathblow", "En Garde!", "准备接招！", false),
            ("LOC-009109", 0x0600C468, "CommandDuelingStance", "Dueling Stance", "决斗架势", false),
            ("LOC-009112", 0x0600C468, "CommandDuelingStance", "+2/3 to hit while wielding a long blade in your primary hand", "主手持长刃时，命中获得 +2/3 加值。", true),
            ("LOC-009114", 0x0600C474, "CommandLunge", "Lunge", "突刺", false),
            ("LOC-009119", 0x0600C482, "CommandSwipe", "Swipe", "挥击", false),
            ("LOC-009130", 0x0600C4AF, "CommandPersuasionBerate", "Berate", "斥责", false),
            ("LOC-009135", 0x0600C4C3, "CommandIntimidate", "Intimidate", "威吓", false),
            ("LOC-009188", 0x0600C59E, "CommandShieldSlam", "Shield Slam", "盾击", false),
            ("LOC-009312", 0x0600C8DD, "CommandLeyShift", "Ley Shift", "地脉挪移", false),
            ("LOC-009370", 0x0600C979, "CommandSerenity", "Serenity", "宁静", false),
            ("LOC-009454", 0x0600CA3C, "CommandSpitAcid", "Spit Acid", "喷吐酸液", false),
            ("LOC-009469", 0x0600CAD4, "CommandBurrow", "Burrow", "钻地", false),
            ("LOC-009474", 0x0600CB12, "CommandDecarbonizer", "Decarbonize", "脱碳", false),
            ("LOC-009479", 0x0600CB1F, "CommandScintillate", "Scintillate", "闪耀", false),
            ("LOC-009484", 0x0600CB35, "CommandFearAura", "Fear Aura", "恐惧光环", false),
            ("LOC-009500", 0x0600CBAF, "CommandIrisdualBeam", "Irisdual Beam", "双虹膜射束", false),
            ("LOC-009521", 0x0600CC1E, "CommandSpinSimpleWeb", "Spin Webs", "织网", false),
            ("LOC-009597", 0x0600CD68, "CommandFrostWebs", "Knit Frosty Webs", "编织霜网", false),
        };
        var module = typeof(GameObject).Module;
        var selected = PatchProcessor.GetCurrentInstructions(AccessTools.DeclaredMethod(typeof(AbilityManagerScreen), nameof(AbilityManagerScreen.HandleHighlightLeft)));
        Check(selected.Count(op => op.Calls(AccessTools.DeclaredMethod(typeof(AbilityStatusText), nameof(AbilityStatusText.AbilityName)))) == 1
            && selected.Count(op => op.Calls(AccessTools.DeclaredMethod(typeof(AbilityStatusText), nameof(AbilityStatusText.AbilityDescription)))) == 1,
            "The ability details panel lost the common name or description lookup.");

        foreach (var (loc, token, command, raw, localized, description) in samples)
        {
            var stock = PatchProcessor.GetOriginalInstructions(module.ResolveMethod(token));
            int offset = description ? -2 : 1;
            bool IsCommand(CodeInstruction op) => op.LoadsConstant(command)
                || op.opcode == OpCodes.Ldsfld && op.operand is System.Reflection.FieldInfo field
                    && field.FieldType == typeof(string) && (string)field.GetValue(null) == command;
            Check(Enumerable.Range(2, stock.Count - 3).Any(index => stock[index].LoadsConstant(raw)
                && IsCommand(stock[index + offset])
                && stock.Skip(index + 1).Take(36).Any(op => op.operand is System.Reflection.MethodInfo call
                    && call.Name is "AddMyActivatedAbility" or "AddActivatedAbility")),
                "The stock ability registration lost its source name or command: " + loc);
            string descriptionCommand = command == "CommandActivateCathedra"
                ? stock.Select(op => op.operand as string).Single(value => value?.StartsWith("CommandCathedra", StringComparison.Ordinal) == true)
                : null;
            const string dueling = "Dueling Stance";
            string name = description ? dueling : raw;
            lastPopup = null;
            Guid id = actor.Abilities.AddAbility(name, command, "Skills", Description: description ? raw : null, Silent: description,
                CommandForDescription: descriptionCommand);
            try
            {
                var entry = actor.GetActivatedAbility(id);
                string actual = description ? AbilityStatusText.AbilityDescription(entry) : AbilityStatusText.AbilityName(entry);
                string expected = chinese ? localized : raw;
                Check(actual == expected && entry.Command == command && entry.DisplayName == name
                    && (!description || entry.Description == raw), "Wrong archived ability display or identity: " + loc + " / " + actual);
                if (!description)
                {
                    Check(lastPopup == (chinese ? "你获得了主动能力{{Y|" + expected + "}}。"
                        : "You have gained the activated ability {{Y|" + raw + "}}."),
                        "Wrong archived ability acquisition popup: " + loc + " / " + lastPopup);
                    string list = Strings._T("AbilityManagerLine Ready NotAttack", "=key=) =ability.name=")
                        .SetArgument("key", "a").SetArgument("ability", entry).ToString();
                    Check(list.Contains(expected, StringComparison.Ordinal), "Wrong stock ability list name: " + loc + " / " + list);
                }
                record(loc, actual);
            }
            finally
            {
                actor.Abilities.RemoveAbility(id);
            }
        }
        System.Console.WriteLine("Archived ability entries: " + samples.Length + " exact stock registrations, bilingual names and descriptions.");
    }

    private static void VerifyDynamicMutationAbilities(bool chinese, GameObject actor, Action<string, string> record)
    {
        foreach (var (mutation, command, raw, localized, kind) in new (BaseMutation, string, string, string, string)[] {
            (new TemporalFugue(), "CommandTemporalFugue", "Temporal Fugue", "时间错位", "Mental"),
            (new QuantumFugue(), "CommandQuantumFugue", "Quantum Fugue", "量子错位", "Mental"),
            (new UrchinBelcher(), "CommandBelchUrchins", "Belch Urchins", "吐出海胆", "Physical"),
            (new RepellingForce(), "CommandRepellingForce", "Repelling Force", "斥力场", "Mental"),
        })
        {
            mutation.ParentObject = actor;
            mutation.SetDisplayName(raw);
            var definition = new MutationEntry { Name = raw, Type = kind };
            AccessTools.Field(typeof(BaseMutation), "_Entry").SetValue(mutation, definition);
            AccessTools.Field(typeof(MutationEntry), "_Mutation").SetValue(definition, mutation);
            lastPopup = null;
            Check(mutation.Mutate(actor, 1), "A stock mutation failed to register: " + command);
            var entry = actor.Abilities.GetAbilityByCommand(command);
            string shown = chinese ? localized : raw;
            string category = mutation is TemporalFugue fugue ? fugue.AbilityClass : kind + " Mutations";
            Check(entry != null && entry.Command == command && entry.DisplayName == raw && entry.Class == category
                && AbilityStatusText.AbilityName(entry) == shown && lastPopup?.Contains("{{Y|" + shown + "}}") == true,
                "The mutation ability used a different command, raw name or localized display: " + lastPopup);
            record(command, lastPopup);
            Check(mutation.Unmutate(actor) && actor.Abilities.GetAbilityByCommand(command) == null,
                "Mutation unregistration left an extra active ability.");
        }
    }

    private static GameObjectFactory CreateGasBlueprintFixture(string stock)
    {
        var factory = new GameObjectFactory();
        var gasIDs = new HashSet<string> { "AcidGas", "ConfusionGas", "DefoliantGas", "FungicideGas", "GlitterGas",
            "NormalityGas", "Plasma", "PoisonGas", "SleepGas" };
        var gasData = XElement.Load(Path.Combine(stock, "ObjectBlueprints", "PhysicalPhenomena.xml"));
        foreach (var item in gasData.Elements("object").Where(item => gasIDs.Contains((string)item.Attribute("Name"))))
        {
            string id = (string)item.Attribute("Name");
            var blueprint = new GameObjectBlueprint { Name = id };
            blueprint.Tags = item.Elements("tag").ToDictionary(tag => (string)tag.Attribute("Name"), tag => (string)tag.Attribute("Value"));
            foreach (var part in item.Elements("part").Where(part => (string)part.Attribute("Name") is "Gas" or "Render"))
            {
                string name = (string)part.Attribute("Name");
                blueprint.Parts[name] = new GamePartBlueprint(name) { Parameters = part.Attributes()
                    .Where(attribute => attribute.Name != "Name").ToDictionary(attribute => attribute.Name.LocalName, attribute => attribute.Value) };
            }
            factory.Blueprints.Add(id, blueprint);
        }
        return factory;
    }

    private static void VerifyRegisteredMutationAbilities(bool chinese, GameObject actor, string stock, Action<string, string> record)
    {
        var breathers = new BreatherBase[] { new FireBreather(), new IceBreather(), new CorrosiveBreather(), new ConfusionBreather(),
            new NormalityBreather(), new PoisonBreather(), new ShameBreather(), new SleepBreather(), new StunBreather() };
        GasGeneration[] gases;
        var factoryField = AccessTools.Field(typeof(GameObjectFactory), "_Factory");
        var previousFactory = factoryField.GetValue(null);
        var factory = CreateGasBlueprintFixture(stock);
        try
        {
            factoryField.SetValue(null, factory);
            gases = new GasGeneration[] { new CorrosiveGasGeneration(), new ConfusionGasGeneration(), new DefoliantGeneration(),
                new FungicideGeneration(), new GlitterDustGeneration(), new NormalityGasGeneration(), new PlasmaGeneration(),
                new PoisonGasGeneration(), new SleepGasGeneration(), new GasGeneration() };
        }
        finally
        {
            factoryField.SetValue(null, previousFactory);
        }
        foreach (var mutation in breathers.Cast<BaseMutation>().Concat(gases).Concat(new BaseMutation[] { new StoneGaze(), new CrungleGaze() }))
        {
            mutation.ParentObject = actor;
            string mutationName = mutation switch { StoneGaze => "Lithifying Gaze", CrungleGaze => "Crungling Gaze", _ => mutation.GetType().Name };
            var definition = new MutationEntry { Name = mutationName, Type = "Physical" };
            AccessTools.Field(typeof(BaseMutation), "_Entry").SetValue(mutation, definition);
            AccessTools.Field(typeof(MutationEntry), "_Mutation").SetValue(definition, mutation);
            string command, raw;
            if (mutation is BreatherBase breather)
            {
                breather.CreateObject = false;
                command = breather.CommandID;
                raw = breather.GetCommandDisplayName();
            }
            else if (mutation is GasGeneration gas)
            {
                command = gas.GetReleaseAbilityCommand();
                raw = gas.GetReleaseAbilityName();
            }
            else
            {
                var gaze = (IDelayedLineMutation)mutation;
                command = gaze.Command;
                raw = gaze.Label;
            }
            Check(mutation.Mutate(actor, 1), "The original mutation registration failed: " + command);
            var entry = actor.Abilities.GetAbilityByCommand(command);
            string displayed = AbilityStatusText.AbilityName(entry);
            string detail = AbilityStatusText.AbilityDescription(entry);
            Check(entry.Command == command && entry.DisplayName == raw && entry.Class == "Physical Mutations"
                && (chinese ? HasChinese(displayed) : displayed == raw)
                && (mutation is not BreatherBase || (chinese ? HasChinese(detail) : detail == entry.Description)),
                "The registered ability did not reach its original display route: " + command + " / " + displayed + " / " + detail);
            record(command, displayed + (string.IsNullOrEmpty(detail) ? "" : "\n" + detail));
            Check(mutation.Unmutate(actor) && actor.Abilities.GetAbilityByCommand(command) == null,
                "An original mutation ability was left registered: " + command);
        }
        VerifyQuillAbility(chinese, actor, record);
        const string rawName = "Prowl", identity = "CommandToggleNocturnalApex";
        const string rawDetails = "You gain +6 agility and +10 movespeed for 100 turns. Can only be activated at night.";
        Guid one = actor.AddDynamicCommand(out string first, identity, rawName, "Physical Mutations", rawDetails, Silent: true);
        Guid two = actor.AddDynamicCommand(out string second, identity, rawName, "Physical Mutations", rawDetails, Silent: true);
        try
        {
            var entries = new[] { actor.GetActivatedAbility(one), actor.GetActivatedAbility(two) };
            Check(one != two && first != second && entries.Select(entry => entry.Command).SequenceEqual(new[] { first, second }),
                "Dynamic registration no longer preserves separate instance commands.");
            foreach (var entry in entries)
            {
                string name = AbilityStatusText.AbilityName(entry);
                string details = AbilityStatusText.AbilityDescription(entry);
                Check(entry._DescriptionCommand == identity && entry.DisplayName == rawName && entry.Description == rawDetails
                    && (chinese ? HasChinese(name) && HasChinese(details) : name == rawName && details == rawDetails),
                    "A generated command lost its source identity or scoped ability presentation: " + entry.Command);
                record(entry.Command, name + "\n" + details);
            }
        }
        finally
        {
            actor.Abilities.RemoveAbility(two);
            actor.Abilities.RemoveAbility(one);
        }
        Console.WriteLine("Native mutation registration: nine breaths, ten gas labels, two gazes, quill counts and repeated dynamic commands.");
    }

    private static void VerifyQuillAbility(bool chinese, GameObject actor, Action<string, string> record)
    {
        var registration = PatchProcessor.GetOriginalInstructions(AccessTools.DeclaredMethod(typeof(Quills), nameof(Quills.Mutate)));
        int nameSite = registration.FindIndex(instruction => instruction.Calls(AccessTools.PropertyGetter(typeof(Quills), nameof(Quills.AbilityName))));
        var commandField = AccessTools.Field(typeof(Quills), nameof(Quills.COMMAND_NAME));
        Check(nameSite >= 0 && registration.Skip(nameSite + 1).Take(4).Any(op => Equals(op.operand, commandField) || op.LoadsConstant(Quills.COMMAND_NAME))
            && registration.Skip(nameSite + 2).Take(32).Any(op => op.operand is System.Reflection.MethodInfo method
                && method.Name == nameof(IPart.AddMyActivatedAbility)), "Quill fling no longer registers its original name and command.");
        var quills = new Quills { ParentObject = actor, nMaxQuills = 2, _nQuills = 2 };
        AccessTools.Field(typeof(Quills), "_Blueprint").SetValue(quills, new GameObjectBlueprint
        {
            Name = "Quills", Tags = new Dictionary<string, string> { ["AbilityName"] = "Quill Fling", ["DisplayNameSingular"] = "quill" },
        });
        AccessTools.Field(typeof(Quills), "_ObjectName").SetValue(quills, "quills");
        quills.QuillFlingActivatedAbilityID = actor.Abilities.AddAbility(quills.AbilityName, Quills.COMMAND_NAME, "Physical Mutations", Silent: true);
        var entry = actor.GetActivatedAbility(quills.QuillFlingActivatedAbilityID);
        try
        {
            foreach (int count in new[] { 1, 2 })
            {
                quills.nQuills = count;
                string raw = "Quill Fling [" + count + (count == 1 ? " quill left]" : " quills left]");
                string expected = chinese ? $"飞羽弹射［剩余 {count} 根棘刺］" : raw;
                string displayed = AbilityStatusText.AbilityName(entry);
                Check(displayed == expected && entry.Command == Quills.COMMAND_NAME && quills.nQuills == count
                    && (chinese || entry.DisplayName == raw), "The stock quill count did not reach the native ability list: " + displayed);
                record(Quills.COMMAND_NAME, displayed);
            }
        }
        finally
        {
            actor.Abilities.RemoveAbility(quills.QuillFlingActivatedAbilityID);
        }
    }

    private static void VerifyOpportunisticRefresh(bool chinese, Action<string, string> record)
    {
        var oldRandom = XRL.Rules.Stat.Rnd;
        var oldPronouns = PronounSet.DefaultPlayer;
        var oldGenders = Gender.Genders;
        var oldPlayer = The.Game.Player._Body;
        bool oldEmit = damageUsesNativeEmit;
        var expectation = AccessTools.DeclaredField(typeof(XRL.World.Capabilities.Messaging), "NextMessageTest");
        object oldExpectation = expectation.GetValue(null);
        var actor = CookbookObject("Refresh actor", chinese ? "{{Y|旅人}}" : "{{Y|Traveler}}");
        actor.GetBlueprint().Tags = new Dictionary<string, string>();
        actor.GenderName = "neuter";
        actor.PronounSetName = "";
        actor.Abilities = new ActivatedAbilities { _ParentObject = actor };
        var skill = new SingleWeaponFighting_OpportuneAttacks { ParentObject = actor };
        var names = new List<string>();
        var abilities = new List<ActivatedAbilityEntry>();
        AccessTools.DeclaredField(typeof(SingleWeaponFighting_OpportuneAttacks), "Skills").SetValue(skill, names);
        AccessTools.DeclaredField(typeof(SingleWeaponFighting_OpportuneAttacks), "Abilities").SetValue(skill, abilities);
        var first = actor.Abilities.AddAbility("Conk", "CommandConk", "Skills", Silent: true);
        var second = actor.Abilities.AddAbility("Berate", "CommandPersuasionBerate", "Skills", Silent: true);
        var duplicate = actor.Abilities.AddAbility("Conk", "FixtureDuplicateConk", "Skills", Silent: true, CommandForDescription: "CommandConk");
        var entries = new[] { actor.GetActivatedAbility(first), actor.GetActivatedAbility(second), actor.GetActivatedAbility(duplicate) };
        try
        {
            The.Game.Player._Body = actor;
            damageUsesNativeEmit = true;
            expectation.SetValue(null, null);
            PronounSet.DefaultPlayer = new PronounSet(_Subjective: "you", _Objective: "you", _PossessiveAdjective: "your", _Reflexive: "yourself");
            Gender.Genders = new StringMap<Gender> { ["neuter"] = new Gender("neuter", _Subjective: "it", _Objective: "it", _PossessiveAdjective: "its") };
            XRL.Rules.Stat.Rnd = new Random(14);
            var enemy = CookbookObject("Refresh opponent", "opponent");
            foreach (int[] indexes in new[] { Array.Empty<int>(), new[] { 0 }, new[] { 0, 1 }, new[] { 0, 2 } })
            {
                foreach (var entry in entries)
                    entry.Cooldown = 20;
                abilities.AddRange(indexes.Select(index => entries[index]));
                stepOutput.Clear();
                skill.Refresh(2, enemy);
                Check(abilities.Count == 0 && entries.Select((entry, index) => entry.Cooldown == (indexes.Contains(index) ? 0 : 20)).All(value => value)
                    && names.Count == indexes.Select(index => entries[index].DisplayName).Distinct().Count(),
                    "The stock refresh changed the selected cooldowns, number of names or removal order.");
                if (names.Count == 0)
                {
                    Check(stepOutput.Count == 0, "An empty refresh emitted a combat log.");
                    continue;
                }
                Check(stepOutput.Count == 1 && stepOutput[0].Channel == "log" && stepOutput[0].Message.StartsWith("{{G|")
                    && stepOutput[0].Message.EndsWith("}}"), "A refresh changed its original log channel, count or color.");
                string message = stepOutput[0].Message[4..^2];
                string[] translated = names.Select(name => name.Replace("Conk", "敲头").Replace("Berate", "斥责")).ToArray();
                Check(chinese
                    ? message.EndsWith("抓住了对手应招时露出的破绽！" + string.Join("、", translated) + "的冷却已重置。" + StatusMark)
                    : message.Contains("opponent's reaction") && names.All(message.Contains)
                        && message.EndsWith(names.Count == 1 ? " is refreshed." : " are refreshed."),
                    "The stock refresh log lost its names, colors, order or language: " + message);
                record("single weapon refresh", message);
            }
        }
        finally
        {
            foreach (Guid id in new[] { first, second, duplicate })
                actor.Abilities.RemoveAbility(id);
            The.Game.Player._Body = oldPlayer;
            damageUsesNativeEmit = oldEmit;
            expectation.SetValue(null, oldExpectation);
            stepOutput.Clear();
            PronounSet.DefaultPlayer = oldPronouns;
            Gender.Genders = oldGenders;
            XRL.Rules.Stat.Rnd = oldRandom;
        }
    }

    private static bool QuickenMindOperational(ref ActivePartStatus __result)
    {
        __result = ActivePartStatus.Operational;
        return false;
    }

    private static void VerifyQuickenMindRefresh(bool chinese, Action<string, string> record)
    {
        var previousPlayer = The.Game.Player._Body;
        var previousRandom = XRL.Rules.Stat.Rnd;
        var actor = CookbookObject("Quicken Mind fixture", "traveler");
        actor.GetBlueprint().Tags = new Dictionary<string, string>();
        actor.Physics = new Physics { ParentObject = actor };
        actor.Abilities = new ActivatedAbilities { _ParentObject = actor };
        var part = new QuickenMind { ParentObject = actor, WorksOnSelf = true, WorksOnEquipper = false };
        var fixture = new Harmony("qud.zh.quicken-mind-fixture");
        try
        {
            The.Game.Player._Body = actor;
            fixture.Patch(AccessTools.DeclaredMethod(typeof(IActivePart), nameof(IActivePart.GetActivePartStatus)),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(QuickenMindOperational)));
            part.AbilityID = actor.Abilities.AddAbility("Quicken Mind", "CommandQuickenMind", "Items", Silent: true);
            var used = actor.GetActivatedAbility(part.AbilityID);
            var first = actor.GetActivatedAbility(actor.Abilities.AddAbility("Conk", "CommandConk", "Skills", Silent: true));
            var second = actor.GetActivatedAbility(actor.Abilities.AddAbility("Berate", "CommandPersuasionBerate", "Skills", Silent: true));
            foreach (var (amount, count) in new[] { ("1", 1), ("2", 2), ("*", 2) })
            {
                part.AbilityAmount = amount;
                first.Cooldown = 20;
                second.Cooldown = 20;
                used.Cooldown = 0;
                XRL.Rules.Stat.Rnd = new Random(189);
                lastPopup = null;
                Check(part.Activate(actor) && used.Cooldown > 0 && new[] { first, second }.Count(entry => entry.Cooldown == 0) == count
                    && lastPopup != null, "The native quickening lost its activation, result or actual refresh count.");
                if (amount != "*")
                {
                    var selected = new[] { first, second }.Where(entry => entry.Cooldown == 0).ToArray();
                    string Term(ActivatedAbilityEntry entry) => entry.Command == "CommandConk" ? "敲头" : "斥责";
                    Check(chinese ? selected.All(entry => lastPopup.Contains("{{W|" + Term(entry) + "}}"))
                        && lastPopup.StartsWith("创造之力唤醒了你的思绪！") && lastPopup.EndsWith("的冷却已重置。" + StatusMark)
                        : selected.All(entry => lastPopup.Contains("{{W|" + entry.DisplayName + "}}"))
                            && lastPopup.EndsWith(count == 1 ? " is refreshed." : " ises refreshed."),
                        "The native quickening popup lost its chosen abilities, count or color: " + lastPopup);
                }
                else
                    Check(lastPopup == Strings._T("QuickenMind AllCooldowns Success", "You are quickened with creative energy! All cooldowns are refreshed.")
                        .SetSubject(actor).ToString(), "The original all-cooldowns branch changed.");
                Check(first.DisplayName == "Conk" && second.DisplayName == "Berate", "Refreshing changed the ability's stored name.");
                record("quicken mind refresh", lastPopup);
            }
            used.Cooldown = 0;
            lastPopup = null;
            Check(!part.Activate(actor) && used.Cooldown == 0 && lastPopup == Strings._T("QuickenMind NothingToDo Fail", "None of your abilities need refreshing.").SetSubject(actor).ToString(),
                "The original no-cooldowns branch changed.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            The.Game.Player._Body = previousPlayer;
            XRL.Rules.Stat.Rnd = previousRandom;
        }
        Console.WriteLine("Quicken Mind: real single, multiple, all and no cooldown branches, with preserved names.");
    }

    private static void VerifyStanceAndMutationAbilities(bool chinese, GameObject actor, Action<string, string> record)
    {
        const string aggressive = "+1/2 to penetration rolls, -2/-3 to hit while wielding a long blade in your primary hand";
        const string defensive = "+2/3 DV while wielding a long blade in your primary hand";
        const string spew = "You slurp up nearby liquids and spew them with your bilge sphincter, occasionally knocking enemies prone.";
        var samples = new (Type Owner, string Producer, string Command, string Raw, string Chinese, string Description, string ChineseDescription)[] {
            (typeof(LongBladesCore), nameof(LongBladesCore.Initialize), "CommandAggressiveStance", "Aggressive Stance", "进攻架势",
                aggressive, "主手持长刃时，穿透判定获得 +1/+2 加值，命中获得 -2/-3 减值。"),
            (typeof(LongBladesCore), nameof(LongBladesCore.Initialize), "CommandDefensiveStance", "Defensive Stance", "防御架势",
                defensive, "主手持长刃时，闪避值提高 2/3 点。"),
            (typeof(WillForce), nameof(WillForce.Mutate), "CommandWillForceStrength", "Boost Strength", "强化力量", null, null),
            (typeof(WillForce), nameof(WillForce.Mutate), "CommandWillForceAgility", "Boost Agility", "强化敏捷", null, null),
            (typeof(WillForce), nameof(WillForce.Mutate), "CommandWillForceToughness", "Boost Toughness", "强化体质", null, null),
            (typeof(MultiHorns), nameof(MultiHorns.Mutate), "CommandMassiveCharge", "Wrecking Charge", "破坏性冲锋", null, null),
            (typeof(SlogGlands), nameof(SlogGlands.Mutate), "CommandSlog", "Spew", "喷吐", spew,
                "用舱底括约肌吸起并喷出附近的液体，有时会击倒敌人。"),
            (typeof(BurrowingClaws), nameof(BurrowingClaws.Mutate), "CommandDigUp", "Excavate up", "向上挖掘", null, null),
            (typeof(BurrowingClaws), nameof(BurrowingClaws.Mutate), "CommandDigDown", "Excavate down", "向下挖掘", null, null),
            (typeof(BurrowingClaws), nameof(BurrowingClaws.Mutate), "CommandToggleBurrowingClaws", "Burrowing Claws", "掘地爪", null, null),
            (typeof(Tinkering_LayMine), nameof(Tinkering_LayMine.AddSkill), "CommandLayMine", "Lay Mine", "布设地雷", null, null),
            (typeof(Tinkering_LayMine), nameof(Tinkering_LayMine.AddSkill), "CommandLayMineTimed", "Set Bomb", "设置定时炸弹", null, null),
            (typeof(LiquidSpitter), nameof(LiquidSpitter.Mutate), "CommandSpitLiquid", "Spit Liquid", "喷吐液体", null, null),
        };
        foreach (var sample in samples)
        {
            var producer = AccessTools.DeclaredMethod(sample.Owner, sample.Producer);
            var body = PatchProcessor.GetOriginalInstructions(producer);
            int origin = body.FindIndex(op => op.LoadsConstant(sample.Command));
            Check(origin > 0 && (body[origin - 1].LoadsConstant(sample.Raw)
                    || sample.Command == "CommandToggleBurrowingClaws" && body[origin - 1].operand is System.Reflection.MethodInfo call
                        && call.Name == nameof(BaseMutation.GetDisplayName))
                && body.Skip(origin + 1).Take(32).Any(op => op.operand is System.Reflection.MethodInfo register
                    && register.Name == nameof(IPart.AddMyActivatedAbility))
                && (sample.Description == null || body.Skip(origin + 1).Take(5).Any(op => op.LoadsConstant(sample.Description))),
                "The original ability name, command or description changed: " + sample.Command);

            lastPopup = null;
            var id = actor.Abilities.AddAbility(sample.Raw, sample.Command, "Fixture", sample.Description);
            var entry = actor.GetActivatedAbility(id);
            string expected = chinese ? sample.Chinese : sample.Raw;
            string expectedDescription = chinese ? sample.ChineseDescription : sample.Description;
            string frame = lastPopup;
            Check(entry.DisplayName == sample.Raw && entry.Command == sample.Command && AbilityStatusText.AbilityName(entry) == expected
                && (sample.Description == null || entry.Description == sample.Description && AbilityStatusText.AbilityDescription(entry) == expectedDescription)
                && frame?.Contains("{{Y|" + expected + "}}") == true, "A registered ability lost its name, description or color: " + sample.Command + " / " + frame);
            record(sample.Command, frame);
        }
    }

    private static (bool Color, bool Keep, string Reply, string Prompt, string Default, string Menu, string[] Choices, int Choice) inventoryNaming;

    private static bool InventoryNamingColor(string ID, ref string __result)
    {
        if (ID != "OptionEnableColorTextInput")
            return true;
        __result = inventoryNaming.Color ? "Yes" : "No";
        return false;
    }

    private static bool CaptureInventoryAbilityName(string Message, string Default, int MaxLength, bool ReturnNullForEscape,
        ref string __result)
    {
        Check(MaxLength == 64 && ReturnNullForEscape, "The original item ability input changed its limits or cancellation.");
        inventoryNaming.Prompt = Message;
        inventoryNaming.Default = Default;
        __result = inventoryNaming.Keep ? Default : inventoryNaming.Reply;
        return false;
    }

    private static bool CaptureInventoryAbilityMenu(string Title, IReadOnlyList<string> Options, bool AllowEscape, ref int __result)
    {
        Check(AllowEscape, "The original item ability actions changed escape handling.");
        inventoryNaming.Menu = Title;
        inventoryNaming.Choices = Options.ToArray();
        __result = inventoryNaming.Choice;
        return false;
    }

    private static void VerifyNativeMissingInventoryAbility(bool chinese, string directory)
    {
        var original = AccessTools.DeclaredMethod(typeof(InventoryAbilitySystem), nameof(InventoryAbilitySystem.HandleEvent),
            new[] { typeof(CommandEvent) });
        var system = new InventoryAbilitySystem();
        Check(PatchProcessor.GetPatchInfo(original)?.Owners.Count is null or 0, "The native item ability failure was patched at its caller.");
        string shown;
        stepOutput.Clear();
        try
        {
            Check(system.HandleEvent(new CommandEvent { Command = "CmdInventoryAbility_missing-fixture" }),
                "A missing inventory ability changed the original command return value.");
            var notice = stepOutput.Single();
            shown = notice.Message;
            Check(notice.Channel == "log" && notice.Flag && shown == (chinese
                ? "{{R|[物品栏技能] 找不到该物品对应的技能！}}"
                : "{{R|[Inventory Abilities] - Can't find ability for item!}}"), "Wrong original item ability failure: " + shown);
            stepOutput.Clear();
            Check(system.HandleEvent(new CommandEvent { Command = "OtherFixtureCommand" }) && stepOutput.Count == 0
                && system.InventoryAbilitiesByObjectKey.Count == 0, "An unrelated command emitted a failure or changed stored abilities.");
        }
        finally { stepOutput.Clear(); }
        File.WriteAllText(Path.Combine(directory, "harmony-native-missing-inventory-ability-" + (chinese ? "zh" : "en") + ".jsonl"),
            Newtonsoft.Json.JsonConvert.SerializeObject(new { test = "missing-command", shown }) + "\n");
        Console.WriteLine("Native inventory ability failure: original command, native XML, log color and unrelated command silence.");
    }

    private static void VerifyInventoryAbilityNames(bool chinese, XRLGame game, Action<string, string> record)
    {
        var prior = game.Player._Body;
        var priorSystems = game.Systems;
        var palette = AccessTools.Field(typeof(ColorUtility), "CharToColorStringCache");
        object priorColors = palette.GetValue(null);
        var hooks = new Harmony("qudzh.verify.inventory.ability");
        var player = new GameObject();
        var item = new GameObject { Render = new Render { DisplayName = chinese ? "{{Y|便携回溯器}}" : "{{Y|portable recoiler}}" } };
        GC.SuppressFinalize(player);
        GC.SuppressFinalize(item);
        item.SetBlueprint(new GameObjectBlueprint { Name = "Inventory Ability Fixture" });
        var body = new Body { ParentObject = player };
        body._Body = new BodyPart("Body", "body", "body", body);
        player.Body = body;
        player.Inventory = new Inventory { ParentObject = player };
        player.Inventory.Objects.Add(item);
        player.AddPart(new ActivatedAbilities { _ParentObject = player }, DoRegistration: false);
        player.SetIntProperty("HasAccessAbilities", 3);
        var system = new InventoryAbilitySystem();
        void Hook(System.Reflection.MethodBase target, string prefix) =>
            hooks.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), prefix)));
        try
        {
            game.Player._Body = player;
            game.Systems = new List<IGameSystem> { system };
            palette.SetValue(null, new Dictionary<char, string> { ['k'] = "&k", ['w'] = "&w", ['Y'] = "&Y" });
            Hook(AccessTools.Method(typeof(Options), nameof(Options.GetOption)), nameof(InventoryNamingColor));
            Hook(AccessTools.Method(typeof(Popup), nameof(Popup.AskString)), nameof(CaptureInventoryAbilityName));
            Hook(AccessTools.Method(typeof(Popup), nameof(Popup.PickOption)), nameof(CaptureInventoryAbilityMenu));
            inventoryNaming.Color = inventoryNaming.Keep = true;
            inventoryNaming.Choice = -1;
            string createdDefault = Strings._T("InventoryAbilitySystem Access your item", "Access your =subject.name:single=")
                .SetSubject(item).ToString();
            system.AddAbility(item);
            var ability = system.FindInventoryAbility(item);
            var shown = player.GetActivatedAbilityByCommand(ability.CommandID);
            string localized = "取用你的" + NativeParameterReplacers.StripRoundMarks(ability.ObjectSimpleName);
            string editable = chinese ? localized : createdDefault;
            string abilityName = chinese ? localized + StatusMark : createdDefault;
            Check(ability.AbilityName == createdDefault && shown.DisplayName == createdDefault && shown.Command == ability.CommandID
                && shown.Class == "Abilities" && inventoryNaming.Default == editable
                && AbilityStatusText.AbilityName(shown) == abilityName,
                "New item ability lost its original name, localized text or command: " + inventoryNaming.Default);
            Check(inventoryNaming.Prompt == (chinese ? "为你的自定义能力命名" : "Name your custom ability")
                && (chinese ? HasChinese(shown.Description) && HasChinese(AbilityStatusText.AbilityCategory(shown.Class))
                    : shown.Description == "Directly access inventory item" && AbilityStatusText.AbilityCategory(shown.Class) == "Abilities"),
                "The item ability did not use its native title, description or category.");
            record("new item ability", abilityName);
            const string coded = "{{M|=备用号=}}";
            var sample = new InventoryAbilitySystem.InventoryAbility { ObjectSimpleName = coded, AbilityName = "Access your " + coded };
            Check(InventoryAbilityText.DefaultName(sample, inline: true) == (chinese ? "取用你的" + coded : null),
                "An equals sign in an item name was parsed as an ability placeholder.");

            ability.AbilityName = "Access your " + ability.ObjectSimpleName;
            system.SyncActivatedAbility(ability, item);
            string legacy = ability.AbilityName;
            inventoryNaming.Color = false;
            system.EditAbilityName(ability);
            Check(inventoryNaming.Default == ColorUtility.StripFormatting(chinese ? localized : legacy)
                && ability.AbilityName == legacy && shown.DisplayName == legacy,
                "Confirming the localized default changed the stored item ability.");
            string originalItemLabel = item.Render.DisplayName;
            string originalMatch = InventoryAbilitySystem.ObjectKey(item);
            const string updated = "{{Y|已校准的回溯器}}";
            item.Render.DisplayName = chinese ? updated : "{{Y|calibrated recoiler}}";
            inventoryNaming.Color = true;
            Check(InventoryAbilitySystem.ObjectKey(item) == originalMatch, "Renaming the fixture changed its backing item identity.");
            system.EditAbilityName(ability);
            Check(inventoryNaming.Default == (chinese ? "取用你的" + updated : legacy)
                && ability.AbilityName == legacy && shown.DisplayName == legacy,
                "The archived rename prompt used a cached item label or overwrote the stored default.");
            player.Inventory.Objects.Clear();
            system.EditAbilityName(ability);
            Check(inventoryNaming.Default == (chinese ? localized : legacy) && ability.AbilityName == legacy,
                "The item rename prompt lost its saved fallback after the original match was absent.");
            player.Inventory.Objects.Add(item);
            item.Render.DisplayName = originalItemLabel;
            Console.WriteLine("Archived item ability name editor: current item, stored fallback, original ability and English.");
            system.EditInventoryAbility(ability);
            Check(inventoryNaming.Menu.Contains(chinese ? localized : legacy) && !inventoryNaming.Menu.Contains(StatusMark)
                && inventoryNaming.Choices.SequenceEqual(chinese ? new[] { "重命名自定义能力", "移除自定义能力" }
                    : new[] { "Rename custom ability", "Remove custom ability" }),
                "The item ability action menu lost the source options: " + inventoryNaming.Menu);

            inventoryNaming.Keep = false;
            inventoryNaming.Reply = null;
            system.EditAbilityName(ability);
            Check(ability.AbilityName == legacy, "Cancelling item ability editing rewrote the saved name.");
            inventoryNaming.Color = true;
            inventoryNaming.Choice = 0;
            inventoryNaming.Reply = "{{R|Quick access}}";
            system.EditInventoryAbility(ability);
            shown = player.GetActivatedAbilityByCommand(ability.CommandID);
            Check(ability.AbilityName == inventoryNaming.Reply && shown.DisplayName == ability.AbilityName
                && AbilityStatusText.AbilityName(shown) == inventoryNaming.Reply, "Renaming failed or changed a user-authored ability.");
            inventoryNaming.Choice = -1;
            system.EditInventoryAbility(ability);
            Check(inventoryNaming.Menu.Contains(inventoryNaming.Reply) && inventoryNaming.Menu.Contains(ability.ObjectSimpleName),
                "The menu for a custom name lost its original item name: " + inventoryNaming.Menu);
            player.Inventory.Objects.Clear();
            system.RefreshAbility(ability, silent: true);
            Check(player.GetActivatedAbilityByCommand(ability.CommandID) == null, "Removing a matching item left its ability available.");
            player.Inventory.Objects.Add(item);
            system.RefreshAbility(ability, silent: true);
            Check(player.GetActivatedAbilityByCommand(ability.CommandID)?.DisplayName == inventoryNaming.Reply,
                "Restoring an item failed to restore its authored ability and original command.");
            ability.AbilityName = legacy;
            system.SyncActivatedAbility(ability, item);
            inventoryNaming.Choice = 1;
            stepOutput.Clear();
            system.EditInventoryAbility(ability);
            string removed = chinese ? "已移除物品栏自定义技能：" + localized : "Removed custom inventory ability: " + legacy;
            Check(stepOutput.Single() == ("log", "{{G|" + removed + "}}", true)
                && system.FindInventoryAbility(item) == null && player.GetActivatedAbilityByCommand(ability.CommandID) == null,
                "Removing a default named ability changed its log, stored entry or command.");
        }
        finally
        {
            hooks.UnpatchAll(hooks.Id);
            game.Player._Body = prior;
            game.Systems = priorSystems;
            palette.SetValue(null, priorColors);
            inventoryNaming = default;
            stepOutput.Clear();
            AbilityManager.RefreshPlayerAbilities();
        }
        Console.WriteLine("Item abilities: create, unchanged default, input colors, rename, cancel, relocation and removal log verified.");
    }

    private static List<GameObject> inventoryRecoilers;
    private static string inventoryRecoilPrompt;

    private static bool RecoilInventoryList(ref List<GameObject> __result)
    {
        __result = inventoryRecoilers;
        return false;
    }

    private static bool RecoilInventoryFailure(string msg, ref bool __result)
    {
        inventoryRecoilPrompt = msg;
        __result = false;
        return false;
    }

    private static bool RecoilInventoryPick(string Title, IList<GameObject> Objects, bool AllowEscape, bool ShowContext,
        bool UseYourself, ref GameObject __result)
    {
        Check(Objects.SequenceEqual(inventoryRecoilers) && AllowEscape && !ShowContext && UseYourself,
            "The original recoiler selector changed its objects or controls.");
        inventoryRecoilPrompt = Title;
        __result = null;
        return false;
    }

    private static void VerifyRecoilAbilityPrompts(bool chinese, GameObject player, Action<string, string> record)
    {
        if (AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.RecoilAbilityEmptyDisplayPatch") == null)
            return;
        var hooks = new Harmony("qudzh.verify.recoil.ability");
        void Hook(Type owner, string method, string prefix) => hooks.Patch(AccessTools.Method(owner, method),
            prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), prefix)));
        var recoil = new RecoilAbility { ParentObject = player };
        var device = Blank<GameObject>();
        GC.SuppressFinalize(device);
        try
        {
            Hook(typeof(GetRecoilersEvent), nameof(GetRecoilersEvent.GetFor), nameof(RecoilInventoryList));
            Hook(typeof(GameObject), nameof(GameObject.Fail), nameof(RecoilInventoryFailure));
            Hook(typeof(Popup), nameof(Popup.PickGameObject), nameof(RecoilInventoryPick));
            var command = new CommandEvent { Actor = player, Command = RecoilAbility.COMMAND_NAME };
            inventoryRecoilers = new List<GameObject>();
            Check(!recoil.HandleEvent(command) && inventoryRecoilPrompt == (chinese ? "你没有回溯器。" + StatusMark : "You do not have any recoilers."),
                "The empty recoiler ability did not return the stock result and message: " + inventoryRecoilPrompt);
            record("recoil empty", inventoryRecoilPrompt);
            inventoryRecoilers.Add(device);
            Check(!recoil.HandleEvent(command) && inventoryRecoilPrompt == (chinese ? "要使用哪台回溯器？" : "Use which recoiler?"),
                "Cancelling the recoiler selector changed its title or result: " + inventoryRecoilPrompt);
            record("recoil selection", inventoryRecoilPrompt);
        }
        finally
        {
            hooks.UnpatchAll(hooks.Id);
            inventoryRecoilers = null;
            inventoryRecoilPrompt = null;
        }
    }

    private static string abilityRecoilerFixtureRaw;
    private static bool abilityRecoilerFixtureTethered;

    private static bool AbilityRecoilerSubject(IActivePart __instance, ref GameObject __result)
    {
        if (__instance is not TetheredOnboardRecoilerTeleporter)
            return true;
        __result = __instance.ParentObject;
        return false;
    }

    private static bool AbilityRecoilerPlace(ref string __result) { __result = abilityRecoilerFixtureRaw; return false; }
    private static bool AbilityRecoilerTether(ref bool __result) { __result = abilityRecoilerFixtureTethered; return false; }

    private static void VerifyAbilityRecoilerNames(bool chinese, GameObject owner, XRLGame game, Action<string, string> record)
    {
        const string destination = "JoppaWorld.3.3.1.1.10";
        var oldManager = game.ZoneManager;
        var oldFlags = game.BooleanGameState;
        var oldNames = game.StringGameState;
        var fixture = new Harmony("qud.zh.ability-recoiler-fixture");
        void Bind(System.Reflection.MethodBase method, string prefix) => fixture.Patch(method,
            prefix: new HarmonyMethod(typeof(QuestPreviewProbe), prefix));
        try
        {
            game.ZoneManager = new ZoneManager();
            game.BooleanGameState = new Dictionary<string, bool>();
            game.StringGameState = new Dictionary<string, string>();
            Bind(AccessTools.Method(typeof(IActivePart), nameof(IActivePart.GetActivePartFirstSubject), Type.EmptyTypes), nameof(AbilityRecoilerSubject));
            Bind(AccessTools.Method(typeof(ZoneManager), nameof(ZoneManager.GetZoneBaseDisplayName), new[] { typeof(string), typeof(bool) }), nameof(AbilityRecoilerPlace));
            Bind(AccessTools.Method(typeof(CyberneticsOnboardRecoilerImprinting), nameof(CyberneticsOnboardRecoilerImprinting.GetName)), nameof(AbilityRecoilerPlace));
            Bind(AccessTools.Method(typeof(CyberneticsOnboardRecoilerTeleporter), nameof(CyberneticsOnboardRecoilerTeleporter.GetName)), nameof(AbilityRecoilerPlace));
            Bind(AccessTools.DeclaredMethod(typeof(TetheredOnboardRecoilerTeleporter), "ValidateTether"), nameof(AbilityRecoilerTether));

            var tethered = new TetheredOnboardRecoilerTeleporter { ParentObject = owner, DestinationZone = destination };
            abilityRecoilerFixtureRaw = "{{Y|Joppa}}";
            tethered.Initialize();
            var tetheredEntry = owner.GetActivatedAbility(tethered.AbilityID);
            string abilityDisplay = AbilityStatusText.AbilityName(tetheredEntry);
            Check(abilityDisplay == (chinese ? "回溯至{{Y|乔帕}}" + StatusMark : "Recoil to {{Y|Joppa}}")
                && tetheredEntry.DisplayName == "Recoil to {{Y|Joppa}}" && AbilityRecoilerNames.Registering == null,
                "Tethered recoiler lost its original name, color or registered place: " + abilityDisplay);
            record("tethered recoiler original destination", abilityDisplay);
            foreach (bool tetherWorks in new[] { true, false })
            {
                abilityRecoilerFixtureTethered = tetherWorks;
                var stats = new StatCollector { mode = "ability CommandActivateTetheredRecoilerTeleporter" };
                tethered.CollectStats(stats);
                string status = chinese ? (tetherWorks ? "已系连" : "已断开") + StatusMark : tetherWorks ? "Tethered" : "Broken";
                Check(stats.Get("Destination") == (chinese ? "{{Y|乔帕}}" : "{{Y|Joppa}}") && stats.Get("TetherStatus") == status,
                    "Tethered details changed the destination, original color or validation result.");
                record("tethered recoiler details", status);
            }

            game.ZoneManager.SetZoneNamedByPlayer(destination, true);
            tethered.Initialize();
            abilityDisplay = AbilityStatusText.AbilityName(tetheredEntry);
            Check(abilityDisplay == (chinese ? "回溯至{{Y|Joppa}}" + StatusMark : "Recoil to {{Y|Joppa}}")
                && owner.GetActivatedAbility(tethered.AbilityID) == tetheredEntry && tethered.DestinationZone == destination,
                "An authored place name or the existing ability identity was replaced.");
            record("tethered recoiler authored destination", abilityDisplay);
            var custom = new StatCollector { mode = "ability CommandActivateTetheredRecoilerTeleporter" };
            tethered.CollectStats(custom);
            Check(custom.Get("Destination") == "{{Y|Joppa}}", "Tethered details rewrote the authored destination.");
            tethered.DestinationZone = "";
            var unset = new StatCollector { mode = "ability CommandActivateTetheredRecoilerTeleporter" };
            tethered.CollectStats(unset);
            Check(unset.Get("Destination") == (chinese ? "{{R|未初始化}}" + StatusMark : "{{R|Uninitialized}}"),
                "The uninitialized tether lost its original warning color.");
            record("tethered recoiler unset destination", unset.Get("Destination"));

            var implant = new GameObject();
            GC.SuppressFinalize(implant);
            implant.AddPart(new CyberneticsBaseItem { ImplantedOn = owner }, DoRegistration: false);
            var teleporter = new CyberneticsOnboardRecoilerTeleporter { ParentObject = implant, DestinationZone = destination };
            implant.AddPart(teleporter, DoRegistration: false);
            teleporter.ActivatedAbilityID = owner.Abilities.AddAbility("Recoil", "QuDTestImplantedRecoiler", "Cybernetics",
                Silent: true, CommandForDescription: "CommandActivateOnboardRecoilerTeleporter");
            var imprinting = new CyberneticsOnboardRecoilerImprinting { ParentObject = implant };
            var onboard = owner.GetActivatedAbility(teleporter.ActivatedAbilityID);
            game.ZoneManager.SetZoneNamedByPlayer(destination, false);
            abilityRecoilerFixtureRaw = "a {{Y|salt desert}}";
            imprinting.UpdateName();
            abilityDisplay = AbilityStatusText.AbilityName(onboard);
            Check(abilityDisplay == (chinese ? "回溯至{{Y|盐漠}}" + StatusMark : "Recoil to a {{Y|salt desert}}")
                && onboard.DisplayName == "Recoil to a {{Y|salt desert}}" && onboard.Command == "QuDTestImplantedRecoiler",
                "The onboard recoiler lost its original command or leaked a stock article: " + abilityDisplay);
            record("onboard recoiler original destination", abilityDisplay);
            var onboardStats = new StatCollector { mode = "ability CommandActivateOnboardRecoilerTeleporter" };
            teleporter.CollectStats(onboardStats);
            Check(onboardStats.Get("Location") == (chinese ? "{{Y|盐漠}}" : "a {{Y|salt desert}}"), "Wrong onboard detail destination.");
            var imprintingStats = new StatCollector { mode = "ability CommandActivateOnboardRecoilerImprinting" };
            imprinting.CollectStats(imprintingStats);
            Check(imprintingStats.Get("Location") == onboardStats.Get("Location"), "The original imprinting detail lost its destination.");
            game.ZoneManager.SetZoneNamedByPlayer(destination, true);
            abilityRecoilerFixtureRaw = "{{Y|My base}}";
            imprintingStats.Clear();
            imprinting.CollectStats(imprintingStats);
            Check(imprintingStats.Get("Location") == "{{Y|My base}}", "The imprinting detail rewrote the player's place name.");
            game.ZoneManager.SetZoneNamedByPlayer(destination, false);
            abilityRecoilerFixtureRaw = null;
            teleporter.DestinationZone = "";
            var emptyOnboard = new StatCollector { mode = "ability CommandActivateOnboardRecoilerTeleporter" };
            teleporter.CollectStats(emptyOnboard);
            Check(emptyOnboard.Get("Location") == (chinese ? "未记录" + StatusMark : "none"), "Wrong onboard empty location.");
            imprintingStats.Clear();
            imprinting.CollectStats(imprintingStats);
            Check(imprintingStats.Get("Location") == emptyOnboard.Get("Location"), "The original imprinting detail lost its empty destination.");
            Console.WriteLine("Onboard recoiler imprinting: original stat collector, configured and empty destinations, and English fallback.");
            record("onboard recoiler unset destination", emptyOnboard.Get("Location"));

            foreach (IPart part in new IPart[] { new ProgrammableRecoiler(), new RandomRuinRecoiler() })
            {
                var item = new GameObject { Render = new Render { DisplayName = "original recoiler" } };
                GC.SuppressFinalize(item);
                item.SetBlueprint(new GameObjectBlueprint { Name = "original recoiler" });
                item.Physics = new Physics { ParentObject = item };
                item.AddPart(new Teleporter { DestinationZone = destination }, DoRegistration: false);
                part.ParentObject = item;
                var cache = AccessTools.Field(part.GetType(), "NameCache");
                string Show(bool sort = false)
                {
                    var builder = DescriptionBuilder.Create();
                    builder.Object = item;
                    builder.AddBase("original recoiler");
                    part.HandleEvent(new GetDisplayNameEvent { Object = item, DB = builder, AsIfKnown = true, ForSort = sort });
                    return builder.PrimaryBase;
                }

                game.BooleanGameState["ZoneProperName_" + destination] = true;
                game.ZoneManager.SetZoneNamedByPlayer(destination, false);
                abilityRecoilerFixtureRaw = "{{Y|Joppa}}";
                string name = Show();
                string cached = (string)cache.GetValue(part);
                string sorted = Show(sort: true);
                Check(name == (chinese ? "{{Y|乔帕}}回溯器" + StatusMark : "{{Y|Joppa}} recoiler") && cached == "{{Y|Joppa}}"
                    && sorted == (chinese ? "{{Y|Joppa}}回溯器" : "{{Y|Joppa}} recoiler"),
                    $"The portable recoiler changed its name cache, color or sort key: {name} / {cached} / {sorted}");
                game.ZoneManager.SetZoneNamedByPlayer(destination, true);
                name = Show();
                Check(name == (chinese ? "{{Y|Joppa}}回溯器" + StatusMark : "{{Y|Joppa}} recoiler"),
                    "The portable recoiler translated a player-assigned destination: " + name);

                game.BooleanGameState["ZoneProperName_" + destination] = false;
                game.ZoneManager.SetZoneNamedByPlayer(destination, false);
                game.StringGameState["ZoneNameContext_" + destination] = "a salt desert";
                string depth = Strings._T("ZoneManager StrataText", "=level.things:stratum= =underground.if:deep:high=")
                    .SetArgument("level", 3).SetArgument("underground", true).ToString();
                string cachedDepth = "salt desert " + depth;
                cache.SetValue(part, cachedDepth);
                name = Show();
                Check(name == (chinese ? "盐漠 地下第3层回溯器" + StatusMark : "salt desert 3 strata deep recoiler")
                    && (string)cache.GetValue(part) == cachedDepth,
                    "The portable name did not preserve the original destination suffix: " + name);
                item.SetIntProperty("ProperNoun", 1);
                Check(Show() == "original recoiler", "A named portable recoiler no longer keeps its original name.");
            }
            System.Console.WriteLine("Portable recoilers: fresh cache, stock place, player naming, suffix, sort key and held name passed.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            abilityRecoilerFixtureRaw = null;
            game.ZoneManager = oldManager;
            game.BooleanGameState = oldFlags;
            game.StringGameState = oldNames;
        }
    }

    private static (GameObject Source, string Message, char Color, bool FromDialog, bool Popup, bool Always)? lastCooldownNotice;

    [HarmonyPatch(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.EmitMessage),
        new[] { typeof(GameObject), typeof(string), typeof(char), typeof(bool), typeof(bool), typeof(bool),
            typeof(GameObject), typeof(GameObject), typeof(string) })]
    private static class CooldownNoticeProbe
    {
        private static bool Prefix(GameObject Source, string Msg, char Color, bool FromDialog, bool UsePopup, bool AlwaysVisible)
        {
            if (lastCooldownNotice == null)
                return true;
            lastCooldownNotice = (Source, Msg, Color, FromDialog, UsePopup, AlwaysVisible);
            return false;
        }
    }

    private static void VerifyAbilityLog(bool chinese, GameObject actor, ActivatedAbilityEntry added, Action<string, string> record)
    {
        bool oldSound = Options.Sound;
        Options.Sound = false;
        stepOutput.Clear();
        try
        {
            foreach (bool enabled in new[] { true, false })
            {
                Check(actor.ToggleActivatedAbility(added.ID, SetState: enabled) && added.ToggleState == enabled,
                    "The ability state did not toggle.");
                string expected = chinese ? (enabled ? "你开启了{{c|敲头}}。" : "你关闭了{{c|敲头}}。")
                    : "You toggle " + ConsoleLib.Console.Markup.Color("c", "Conk") + (enabled ? " on." : " off.");
                Check(stepOutput.SequenceEqual(new[] { ("log", expected, true) }), "Wrong toggle output: "
                    + string.Join(" / ", stepOutput.Select(line => line.Message)));
                record(enabled ? "LOC-000880 on" : "LOC-000880 off", expected);
                stepOutput.Clear();
                Check(actor.ToggleActivatedAbility(added.ID, SetState: enabled) && stepOutput.Count == 0,
                    "An unchanged toggle state produced a message.");
            }
            Check(actor.ToggleActivatedAbility(added.ID, Silent: true, SetState: true) && added.ToggleState
                && stepOutput.Count == 0 && !actor.ToggleActivatedAbility(Guid.Empty), "The original silent or missing ability path changed.");
            var refreshAll = new RefreshAllCooldownsOnEat { ChancePerAbility = 100 };
            var eat = new Event("OnEat").SetParameter("Eater", actor);
            added.Cooldown = 57;
            Check(refreshAll.FireEvent(eat) && added.Cooldown == 0, "The original food refresh failed.");
            string refreshed = chinese ? "你突然觉得又能使用敲头了。" : "You suddenly feel ready to use Conk again.";
            Check(stepOutput.SequenceEqual(new[] { ("log", refreshed, true) }), "Wrong food refresh log: "
                + string.Join(" / ", stepOutput.Select(line => line.Message)));
            record("LOC-003385", refreshed);
            stepOutput.Clear();
            Check(refreshAll.FireEvent(eat) && stepOutput.Count == 0, "An already ready ability produced a refresh message.");

            var mental = actor.GetActivatedAbility(actor.Abilities.AddAbility("Telepathy", "FixtureTelepathy",
                "Mental Mutations", "fixture", Silent: true));
            mental.Cooldown = 67;
            added.Cooldown = 57;
            var refreshMental = new RefreshCooldownsOnEat();
            Check(refreshMental.FireEvent(eat) && mental.Cooldown == 0 && added.Cooldown == 57 && stepOutput.Count == 0,
                "Mental cooldown refresh changed the physical cooldown or log timing.");
            lastCooldownNotice = (null, null, default, false, false, false);
            Check(refreshMental.FireEvent(new Event("AfterEat").SetParameter("Eater", actor)), "AfterEat failed.");
            var fixedDisplay = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.FixedNoticePatch");
            string summary = chinese && fixedDisplay != null ? "{{rules|你的所有心灵能力都结束了冷却。}}"
                : "{{rules|All your mental cooldowns are refreshed.}}";
            Check(lastCooldownNotice.Value == (actor, summary, ' ', false, true, false),
                "Wrong mental refresh message or output flags: " + lastCooldownNotice.Value.Message);
            record("LOC-003386", summary);
            var player = XRLCore.Core.Game.Player;
            lastCooldownNotice = (null, null, default, false, false, false);
            player._Body = null;
            try
            {
                Check(actor.ToggleActivatedAbility(added.ID, SetState: false) && !added.ToggleState
                    && refreshAll.FireEvent(eat) && added.Cooldown == 0
                    && refreshMental.FireEvent(new Event("AfterEat").SetParameter("Eater", actor))
                    && stepOutput.Count == 0 && lastCooldownNotice.Value.Message == null,
                    "A non-player action emitted a player notice.");
            }
            finally
            {
                player._Body = actor;
            }
        }
        finally
        {
            lastCooldownNotice = null;
            stepOutput.Clear();
            Options.Sound = oldSound;
        }
    }

    private static (int Percent, int Linear, string Reason)[] cooldownFixture;

    [HarmonyPatch(typeof(GetCooldownEvent), nameof(GetCooldownEvent.TryCalculateFor))]
    private static class CooldownCalculationProbe
    {
        private static void Postfix(GetCooldownEvent __result)
        {
            if (cooldownFixture == null)
                return;
            foreach (var modifier in cooldownFixture)
            {
                __result.PercentageReduction += modifier.Percent;
                __result.LinearReduction += modifier.Linear;
                __result.AddCalculation(modifier.Reason, modifier.Percent, modifier.Linear);
            }
        }
    }

    private static void VerifyAbilityCooldown(bool chinese, string statisticsDirectory, Action<string, string> record)
    {
        string statName = XElement.Load(Path.Combine(statisticsDirectory, "Statistics.xml")).Elements("statistic")
            .Single(row => (string)row.Attribute("Name") == "Willpower").Element("displayName").Value;
        var stat = new StatisticBlueprint { Name = "Willpower", DisplayName = statName };
        var statMap = (StringMap<StatisticBlueprint>)AccessTools.Field(typeof(IFactory<StatisticBlueprint>), "Valid").GetValue(null);
        bool hadWillpower = statMap.TryGetValue("Willpower", out var oldWillpower);
        statMap["Willpower"] = stat;
        try
        {
            var holder = Blank<GameObject>();
            GC.SuppressFinalize(holder);
            holder.PartsList = new PartRack(8);
            holder.Statistics = new Dictionary<string, Statistic> { ["Willpower"] = new Statistic(stat) };
            var willpowerAbility = new ActivatedAbilityEntry
            {
                Abilities = new ActivatedAbilities { _ParentObject = holder },
                AffectedByWillpower = true,
            };
            foreach (bool high in new[] { true, false })
            {
                holder.Statistics["Willpower"].BaseValue = high ? 20 : 12;
                var details = new StatCollector { mode = "ability fixture" };
                details.CollectCooldownTurns(willpowerAbility, 20);
                string expected = chinese ? (high ? "\n受意志较高影响，冷却时间缩短 4 回合。" : "\n受意志较低影响，冷却时间延长 4 回合。")
                    : (high ? "\nCooldown reduced by 4 due to high Willpower." : "\nCooldown increased by 4 due to low Willpower.");
                Check(details.postfix == expected && details.Get("Cooldown") == (high ? "16" : "24"),
                    "Wrong willpower reason or cooldown: " + details.postfix + " / " + details.Get("Cooldown"));
                record(high ? "willpower high" : "willpower low", details.postfix);
            }
        }
        finally
        {
            if (hadWillpower)
                statMap["Willpower"] = oldWillpower;
            else
                statMap.Remove("Willpower");
        }
        const string Tagged = "{{C|蓝纹长袍}}";
        var ability = new ActivatedAbilityEntry { Command = "FixtureCooldown", Abilities = new ActivatedAbilities() };
        try
        {
            cooldownFixture = new[] { (20, 30, Tagged), (-10, -10, "") };
            var fixedValue = new StatCollector { mode = "ability fixture", postfix = "base" };
            fixedValue.CollectCooldownTurns(ability, 30);
            string expected = chinese ? $"base\n受{Tagged}影响，冷却时间缩短 9 回合。\n冷却时间延长 4 回合。"
                : $"base\nCooldown reduced by 9 due to {Tagged}.\nCooldown increased by 4 due to .";
            Check(fixedValue.postfix == expected && fixedValue.Get("Cooldown") == "25"
                && GetCooldownEvent.GetFor(null, ability, 300) == 250, "Wrong fixed cooldown: " + fixedValue.postfix);
            record("fixed cooldown reason", fixedValue.postfix);

            var range = new StatCollector { mode = "ability fixture", postfix = "base" };
            range.CollectCooldownTurns(ability, "2d10+20");
            expected = chinese ? $"base\n受{Tagged}影响，冷却时间缩短 20%。\n受{Tagged}影响，冷却时间缩短 3 回合。"
                + "\n冷却时间延长 10%。\n冷却时间延长 1 回合。"
                : $"base\nCooldown reduced by 20% due to {Tagged}.\nCooldown reduced by 3 due to {Tagged}."
                + "\nCooldown increased by 10% due to .\nCooldown increased by 1 due to .";
            Check(range.postfix == expected && range.Get("Cooldown") == "18-34", "Wrong ranged cooldown: " + range.postfix);
            record("ranged cooldown reasons", range.postfix);

            cooldownFixture = new[] { (80, 30, string.Empty) };
            var minimum = new StatCollector { mode = "ability fixture", postfix = "base" };
            var rangeMinimum = new StatCollector { mode = "ability fixture", postfix = "base" };
            minimum.CollectCooldownTurns(ability, 30);
            rangeMinimum.CollectCooldownTurns(ability, "2d5+20");
            string limit = chinese ? "\n冷却时间最低为 5 回合。" : "\nCooldown cannot be reduced below 5 rounds.";
            Check(minimum.postfix.EndsWith(limit, StringComparison.Ordinal) && minimum.Get("Cooldown") == "5"
                && rangeMinimum.postfix.EndsWith(limit, StringComparison.Ordinal), "Wrong cooldown minimum: " + minimum.postfix + rangeMinimum.postfix);
            record("fixed cooldown minimum", minimum.postfix);
            record("ranged cooldown minimum", rangeMinimum.postfix);

            const string reviewed = "{{C|蓝纹长袍〔第2轮〕}}";
            cooldownFixture = new[] { (20, 0, reviewed) };
            var reviewedReason = new StatCollector { mode = "ability fixture", postfix = "base" };
            reviewedReason.CollectCooldownTurns(ability, 30);
            Check(reviewedReason.postfix == (chinese ? $"base\n受{Tagged}影响，冷却时间缩短 6 回合。"
                    : $"base\nCooldown reduced by 6 due to {reviewed}.") && reviewedReason.Get("Cooldown") == "24",
                "The original cooldown reason lost its color, kept an embedded mark, or changed the turn count: " + reviewedReason.postfix);
            System.Console.WriteLine("Archived fixed cooldown reason: original calculation and color, embedded mark removed only in Chinese.");
        }
        finally
        {
            cooldownFixture = null;
        }
        System.Console.WriteLine("Ability cooldown: fixed and ranged values, percentage and linear reasons, minimum and native willpower branches passed.");
    }
}
