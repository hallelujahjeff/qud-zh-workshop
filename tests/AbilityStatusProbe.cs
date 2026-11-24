using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Xml.Linq;
using ConsoleLib.Console;
using HarmonyLib;
using Qud.UI;
using XRL;
using XRL.UI;
using XRL.World;
using XRL.World.Effects;
using XRL.World.Parts;
using XRL.World.Text.Delegates;

internal static partial class QuestPreviewProbe
{
    private static List<(UITextSkin Target, string Text)> capturedSkins;
    private static List<(string Title, string Page)> capturedBooks;
    private static GameObject statusBookActor;
    private static string statusBookActorName;

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.DisplayName), MethodType.Getter)]
    private static class StatusBookActorProbe
    {
        private static bool Prefix(GameObject __instance, ref string __result)
        {
            if (statusBookActor == null || !ReferenceEquals(__instance, statusBookActor))
                return true;
            __result = statusBookActorName;
            return false;
        }
    }

    [HarmonyPatch(typeof(UITextSkin), nameof(UITextSkin.SetText))]
    private static class SkinTextProbe
    {
        private static bool Prefix(UITextSkin __instance, string text, ref bool __result)
        {
            if (capturedSkins == null)
                return true;
            capturedSkins.Add((__instance, text));
            __result = true;
            return false;
        }
    }

    [HarmonyPatch(typeof(UIThreeColorProperties), nameof(UIThreeColorProperties.FromRenderable))]
    private static class StatusIconProbe
    {
        private static bool Prefix() => capturedSkins == null;
    }

    [HarmonyPatch(typeof(ActivatedAbilityEntry), nameof(ActivatedAbilityEntry.GetUITile))]
    private static class AbilityTileProbe
    {
        private static bool Prefix(ref Renderable __result)
        {
            if (capturedSkins == null)
                return true;
            __result = null;
            return false;
        }
    }

    [HarmonyPatch(typeof(BookUI), nameof(BookUI.ShowBook),
        new[] { typeof(string), typeof(string), typeof(string), typeof(Action<int>), typeof(Action<int>) })]
    private static class StatusBookProbe
    {
        private static bool Prefix(string PageText, string BookTitle)
        {
            if (capturedBooks == null)
                return true;
            capturedBooks.Add((BookTitle, PageText));
            return false;
        }
    }

    [HarmonyPatch(typeof(ScreenBuffer), nameof(ScreenBuffer.GetScrapBuffer1))]
    private static class StatusBookBufferProbe
    {
        private static bool Prefix(ref ScreenBuffer __result)
        {
            if (capturedBooks == null)
                return true;
            __result = ScreenBuffer.create(1, 1);
            return false;
        }
    }

    [HarmonyPatch(typeof(ScreenBuffer), nameof(ScreenBuffer.Draw))]
    private static class StatusBookDrawProbe
    {
        private static bool Prefix(ScreenBuffer __instance, ref ScreenBuffer __result)
        {
            if (capturedBooks == null)
                return true;
            __result = __instance;
            return false;
        }
    }

    private static T Blank<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));

    private static void VerifyAbilityAndStatus(bool chinese, string catalog, string auditPath)
    {
        const string scope = "HallelujahJeff.QudZh.AbilityStatus";
        var rows = XElement.Load(catalog).Elements("string").Where(row => (string)row.Attribute("Context") == scope).ToArray();
        if (rows.Length == 0)
            return;
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        var rendering = Assembly.GetExecutingAssembly().GetType(ns + "AbilityStatusText");
        var methods = rendering.GetMethods(PrivateStatic).ToDictionary(method => method.Name);
        string Invoke(string method, object fixture) => (string)methods[method].Invoke(null, new[] { fixture });
        void Bindings(MethodBase target, string helper, int count)
        {
            Check(PatchProcessor.GetCurrentInstructions(target).Count(instruction => instruction.Calls(methods[helper])) == count,
                "Wrong ability/status display operands at " + target + " for " + helper);
        }
        var classic = AccessTools.Method(typeof(AbilityManager), nameof(AbilityManager.Show));
        Bindings(classic, "AbilityName", 5);
        Bindings(classic, "AbilityDescription", 1);
        Bindings(AccessTools.Method(typeof(GameManager), nameof(GameManager.UpdateSelectedAbility)), "AbilityName", 1);
        Bindings(AccessTools.Method(typeof(Sidebar), nameof(Sidebar.Render)), "AbilityName", 2);
        var book = AccessTools.Method(typeof(GameObject), nameof(GameObject.ShowActiveEffects));
        Bindings(book, "BookTitle", 3);
        Bindings(book, "BookEmpty", 2);
        Bindings(book, "EffectDescription", 1);
        Bindings(book, "EffectDetails", 1);

        var audit = new List<string> { "Path,Identity,Display" };
        void Record(string path, string id, string display) => audit.Add(string.Join(",", new[] { path, id, display ?? "" }
            .Select(value => "\"" + value.Replace("\"", "\"\"") + "\"")));
        string NativeName(ActivatedAbilityEntry ability) =>
            "=ability.name=".StartReplace().SetArgument("ability", ability, Silent: true).ToString();
        var detailsByMethod = new Dictionary<MethodBase, HashSet<string>>();
        foreach (XElement row in rows)
        {
            string id = ((string)row.Attribute("ID")).Substring(scope.Length + 1);
            int delimiter = id.IndexOf(':');
            if (delimiter < 0)
                continue;
            string group = id.Substring(0, delimiter);
            if (group != "AbilityName" && group != "AbilityDescription" && group != "EffectName" && group != "EffectDetails")
                continue;
            string identityAndSource = id.Substring(group.Length + 1);
            int colon = identityAndSource.IndexOf(':');
            int length = int.Parse(identityAndSource.Substring(0, colon));
            string identity = identityAndSource.Substring(colon + 1, length);
            string source = identityAndSource.Substring(colon + 1 + length);
            string expected = chinese ? (string)row.Attribute("Value") : source;
            string shown;
            if (group == "EffectDetails")
            {
                var effect = typeof(Effect).Assembly.GetType(identity, true);
                var target = AccessTools.DeclaredMethod(effect, nameof(Effect.GetDetails));
                Check(target != null, "Unknown original effect description producer: " + identity);
                if (!detailsByMethod.TryGetValue(target, out var strings))
                {
                    strings = PatchProcessor.GetOriginalInstructions(target).Select(instruction => instruction.operand)
                        .OfType<string>().ToHashSet(StringComparer.Ordinal);
                    detailsByMethod.Add(target, strings);
                }
                Check(source == "StressedQuickness" && effect == typeof(Stressed) || strings.Contains(source),
                    "The archived detail no longer matches its original effect: " + identity + "/" + source);
                Record("effect detail binding", identity, source);
                continue;
            }
            if (group == "EffectName")
            {
                if (source == "WithSupport" || source.Contains("=percent="))
                    continue;
                var effect = (Effect)FormatterServices.GetUninitializedObject(typeof(Effect).Assembly.GetType(identity, true));
                effect.DisplayName = source;
                shown = Invoke(group, effect);
                Check(effect.DisplayName == source, "Effect lookup rewrote a saved name.");
            }
            else
            {
                var ability = new ActivatedAbilityEntry { Command = "FixtureInstance", _DescriptionCommand = identity,
                    DisplayName = source, Description = source };
                var originalId = Guid.NewGuid();
                ability.ID = originalId;
                int originalFlags = ability.Flags;
                shown = group == "AbilityName" ? NativeName(ability) : Invoke(group, ability);
                Check(ability.DisplayName == source && ability.Description == source && ability.Command == "FixtureInstance"
                    && ability._DescriptionCommand == identity && ability.ID == originalId && ability.Flags == originalFlags,
                    "Ability lookup rewrote a saved field or command.");
            }
            Check(shown == expected, "Wrong " + group + "/" + identity + " display: " + shown);
            Record(group, identity, shown);
        }

        void DynamicName(string command, string source, string translated)
        {
            string shown = NativeName(new ActivatedAbilityEntry { Command = command, DisplayName = source });
            Check(shown == (chinese ? translated : source), "Wrong dynamic ability name: " + shown);
            Record("dynamic name", command, shown);
        }
        DynamicName("CommandQuillFling", "Quill Fling [1 quill left]", "飞羽弹射［剩余 1 根棘刺］");
        DynamicName("CommandQuillFling", "Quill Fling [27 quills left]", "飞羽弹射［剩余 27 根棘刺］");
        DynamicName("CommandClone", "Clone [0 left]", "克隆［剩余 0 次］");
        DynamicName("CommandActivateTetheredRecoilerTeleporter", "Recoil to {{Y|乔帕}}", "反冲至{{Y|乔帕}}");
        DynamicName("ActivateFabricateFromSelf", "Fabricate {{C|lead slugs}}", "制造{{C|铅弹}}");
        DynamicName("ModCommand", "Conk", "Conk");
        DynamicName("ActivateFabricateFromSelf", "Fabricate user samples", "Fabricate user samples");

        var flame = new ActivatedAbilityEntry
        {
            Command = "CommandFlamingRay",
            DisplayName = "Fixture title",
            CommandCooldown = new CommandCooldown("CommandFlamingRay"),
            Description = "Emits a 9-square ray of flame in the direction of your choice.\nDamage: {{rules|10d3+2}}\n"
                + "Cooldown: 5 rounds\nMelee attacks heat opponents by {{rules|85}} degrees.",
        };
        var axons = new ActivatedAbilityEntry
        {
            Command = "InstanceAxons", _DescriptionCommand = "CommandInflateAxons",
            Description = "You gain +65 quickness for 17 rounds, then you become sluggish for 10 rounds (-10 quickness).",
        };
        string axonText = Invoke("AbilityDescription", axons);
        Check(axonText == (chinese ? "行动速度提高 65 点，持续 17 回合。随后陷入迟缓，行动速度降低 10 点，持续 10 回合。"
            : axons.Description), "Wrong axon variables.");
        Record("dynamic details", axons._DescriptionCommand, axonText);
        const string originalOverclock = "&Coverclocked 30%";
        var adjusted = new Adjusted
        {
            Spec = originalOverclock + "|Stat:Speed:30|Animate:ColorString:&W|Animate:FirstFrame:20|Animate:LastFrame:27",
            DisplayName = originalOverclock,
            StatAdjusts = new Dictionary<string, int> { ["Speed"] = 30 },
        };
        Check(Invoke("EffectName", adjusted) == (chinese ? "&C超频 30%" : originalOverclock)
            && adjusted.DisplayName == originalOverclock && adjusted.StatAdjusts["Speed"] == 30, "Wrong dynamic effect name.");
        var foreign = new Cripple { DisplayName = "{{B|stressed}}" };
        Check(Invoke("EffectName", foreign) == foreign.DisplayName, "An effect name leaked across unrelated types.");
        var chair = Blank<GameObject>();
        GC.SuppressFinalize(chair);
        var sitting = new Sitting { SittingOn = chair, DisplayName = "{{C|sitting on a chair}}" };
        missileNames = new Dictionary<GameObject, string> { [chair] = "{{G|木椅}}" };
        try
        {
            string display = Invoke("EffectName", sitting);
            Check(display == (chinese ? "{{C|坐在{{G|木椅}}上}}" : "{{C|sitting on a chair}}"),
                "Wrong dynamic status support name or color: " + display);
            Record("dynamic effect name", "Sitting", display);
        }
        finally
        {
            missileNames = null;
        }
        VerifyStatusPanels(chinese, flame, Record);
        File.WriteAllLines(auditPath, audit);
        System.Console.WriteLine("Ability and status: original name replacer, all exact ability resources, field guards, "
            + "dynamic bindings, modern panels and legacy effects book passed.");
    }

    private static void VerifyStatusPanels(bool chinese, ActivatedAbilityEntry flame, Action<string, string, string> record)
    {
        capturedSkins = new List<(UITextSkin, string)>();
        capturedBooks = new List<(string, string)>();
        var actor = Blank<GameObject>();
        GC.SuppressFinalize(actor);
        statusBookActor = actor;
        statusBookActorName = chinese ? "{{G|旅人}}" : "{{G|traveler}}";
        try
        {
            var screen = Blank<AbilityManagerScreen>();
            screen.rightSideIcon = Blank<UIThreeColorProperties>();
            screen.rightSideHeaderText = Blank<UITextSkin>();
            screen.rightSideDescriptionArea = Blank<UITextSkin>();
            screen.HandleHighlightLeft(new AbilityManagerLineData { ability = flame });
            string display = capturedSkins.Last().Text.TrimEnd();
            Check(display == (chinese ? "朝选定方向发射一道长 9 格的火焰射线。\n伤害：{{rules|10d3+2}}\n冷却：5 回合\n近战攻击使对手升温 {{rules|85}} 度。"
                : flame.Description), "The ability detail panel changed numbers, color or fallback: " + display);
            record("modern ability details", flame.Command, display);
            var cripple = new Cripple(4);
            var line = Blank<CharacterEffectLine>();
            line.text = Blank<UITextSkin>();
            AccessTools.Field(typeof(CharacterEffectLine), "context").SetValue(line, new CharacterEffectLine.Context());
            line.setData(new CharacterEffectLineData { effect = cripple });
            Check(capturedSkins.Last().Text == (chinese ? "{{R|行动受损}}" : "{{R|crippled}}")
                && cripple.DisplayName == "{{R|crippled}}" && cripple.Duration == 4, "The effect row changed color or state.");
            var status = Blank<CharacterStatusScreen>();
            status.mutationsDetails = Blank<UITextSkin>();
            status.HandleHighlightEffect(new CharacterEffectLineData { effect = cripple });
            Check(capturedSkins.Last().Text.TrimEnd() == (chinese ? "迅捷 -50" : "-50 Quickness"), "Wrong effect panel details.");
            foreach (int bonus in new[] { 3, -5 })
            {
                var stressed = new Stressed { Bonus = bonus };
                status.HandleHighlightEffect(new CharacterEffectLineData { effect = stressed });
                string expected = chinese ? "迅捷 " + bonus.Signed() : bonus.Signed() + " Quickness";
                Check(capturedSkins.Last().Text.TrimEnd() == expected && stressed.Bonus == bonus, "Signed effect value changed.");
                record("modern effect details", "Stressed", expected);
            }
            actor.Effects.Add(new Cripple { DisplayName = "<invisible-effect>" });
            actor.ShowActiveEffects();
            actor.Effects.Add(cripple);
            actor.ShowActiveEffects();
            string title = chinese ? "&W生效中的状态&Y - {{G|旅人}}" : "&WActive Effects&Y - {{G|traveler}}";
            Check(capturedBooks.Count == 2 && capturedBooks.All(book => book.Title == title)
                && capturedBooks[0].Page == (chinese ? "没有生效中的状态。" : "No active effects.")
                && capturedBooks[1].Page.Contains(chinese ? "{{R|行动受损}}" : "{{R|crippled}}")
                && capturedBooks[1].Page.Contains(chinese ? "迅捷 -50" : "-50 Quickness")
                && !capturedBooks[1].Page.Contains("invisible-effect"), "Legacy status book changed title, visibility, or details.");
            record("effect book", "Title", title);

            const string mark = "〔第2轮〕";
            string PanelText(string zh, string en) => chinese ? zh + mark : en;
            foreach (int amount in new[] { 0, 12 })
            {
                var armorPanels = new (IShatterEffect Effect, string Name, string Description, string Detail, string RawName,
                    string RawDescription, string RawDetail)[] {
                    (new ShatterArmor(5) { AVPenalty = amount }, "{{r|破甲}}",
                        "{{r|破甲（{{C|护甲值-" + amount + "}}）}}", "护甲值-" + amount, "{{r|cleaved}}",
                        "{{r|cleaved ({{C|-" + amount + " AV}})}}", "-" + amount + " AV"),
                    (new ShatterMentalArmor(5, MAPenalty: amount), "{{psionic|灵能破甲}}",
                        "{{psionic|灵能破甲（精神护甲-" + amount + "）}}", "精神护甲-" + amount,
                        "{{psionic|psionically cleaved}}", "{{psionic|psionically cleaved (-" + amount + " MA)}}", "-" + amount + " MA"),
                    (new ShatteredArmor(amount, 5), "开裂", "{{r|开裂}}", "护甲值-" + amount,
                        "cracked", "{{r|cracked}}", "-" + amount + " AV"),
                };
                foreach (var (effect, name, description, detail, rawName, rawDescription, rawDetail) in armorPanels)
                {
                    string identity = effect.GetType().Name;
                    var data = new CharacterEffectLineData { effect = effect };
                    line.setData(data);
                    Check(capturedSkins.Last().Text == PanelText(name, rawName), "Wrong armor effect row for " + identity);
                    status.HandleHighlightEffect(data);
                    string details = PanelText(detail, rawDetail);
                    Check(capturedSkins.Last().Text.TrimEnd() == details, "Wrong armor effect details for " + identity);
                    actor.Effects.Clear();
                    actor.Effects.Add(effect);
                    actor.ShowActiveEffects();
                    string page = capturedBooks.Last().Page.Replace("\r\n", "\n");
                    string expected = "{{Y|\n" + PanelText(description, rawDescription) + "\n}}  " + details + "\n";
                    Check(page == expected, "Wrong armor status book for " + identity + ": " + page);
                    Check(effect.DisplayName == rawName && effect.GetDescription() == rawDescription && effect.GetDetails() == rawDetail
                        && effect.GetPenalty() == amount && effect.Duration == 5, "Rendering changed the original armor state for " + identity);
                    record("armor effect row", identity, capturedSkins[capturedSkins.Count - 2].Text);
                    record("armor effect details", identity, details);
                    record("armor effects book", identity, page);
                }
            }
            var renamed = new ShatterArmor { DisplayName = "{{Y|custom cleave}}" };
            line.setData(new CharacterEffectLineData { effect = renamed });
            Check(capturedSkins.Last().Text == renamed.DisplayName, "The armor panel overwrote a custom display name.");
            System.Console.WriteLine("Armor status panels: three stock effects, zero and stacked values, modern row and detail, and legacy book passed.");
        }
        finally
        {
            statusBookActor = null;
            statusBookActorName = null;
            capturedSkins = null;
            capturedBooks = null;
        }
    }
}
