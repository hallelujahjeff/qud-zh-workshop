using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using Qud.UI;
using XRL;
using XRL.Core;
using XRL.Language;
using XRL.UI;
using XRL.World;
using XRL.World.Parts;

internal static partial class QuestPreviewProbe
{
    private static void VerifyAbilityLifecycle(bool chinese, string auditDirectory)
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
            lastPopup = null;
            actor.Abilities.AddAbility("Silent fixture", "SilentFixture", "Skills", Silent: true);
            Check(lastPopup == null, "Registering a silent ability showed a popup.");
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
        var rebind = AccessTools.AsyncMoveNext(AccessTools.Method(typeof(AbilityManagerScreen), nameof(AbilityManagerScreen.HandleRebindAsync)));
        var rebindCode = PatchProcessor.GetCurrentInstructions(rebind);
        var conflict = AccessTools.Method(typeof(KeybindsScreen), nameof(KeybindsScreen.ConfirmDynamicConflictBind));
        Check(Enumerable.Range(1, rebindCode.Count - 1).Count(i => rebindCode[i].Calls(conflict)
            && rebindCode[i - 1].Calls(AccessTools.Method(text, "AbilityName"))) == 1, "The conflict dialog did not receive the scoped ability name.");
        var emptyText = AccessTools.Method(text, "HudEmptyAbility");
        var hud = AccessTools.Method(typeof(GameManager), "UpdateSelectedAbility");
        string empty = (string)emptyText.Invoke(null, new object[] { " <none>" });
        Check(PatchProcessor.GetCurrentInstructions(hud).Count(i => i.Calls(emptyText)) == 1
            && empty == (chinese ? " <无>" : " <none>"), "Wrong empty ability on the action bar.");
        Record("empty selected ability", empty);
        File.WriteAllLines(Path.Combine(auditDirectory, "harmony-ability-lifecycle-" + (chinese ? "zh" : "en") + ".csv"), audit);
        System.Console.WriteLine("Ability lifecycle: gained and silent registration, cooldown and disabled branches, modern display, 21 warnings and two self-target prompts passed.");
    }
}
