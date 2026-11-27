using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Serialization;
using System.Xml.Linq;
using ConsoleLib.Console;
using HarmonyLib;
using Qud.UI;
using XRL;
using XRL.Blueprints;
using XRL.Core;
using XRL.UI;
using XRL.World;
using XRL.World.Effects;
using XRL.World.Parts;
using XRL.World.Text.Delegates;
using BaseMutation = XRL.World.Parts.Mutation.BaseMutation;
using Teleportation = XRL.World.Parts.Mutation.Teleportation;

internal static partial class QuestPreviewProbe
{
    private static List<(UITextSkin Target, string Text)> capturedSkins;
    private static List<(string Title, string Page)> capturedBooks;
    private static GameObject statusBookActor;
    private static string statusBookActorName;
    private static bool? statusFixtureTrueKin;

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.IsTrueKin))]
    private static class StatusGenotypeProbe
    {
        private static bool Prefix(GameObject __instance, ref bool __result)
        {
            if (__instance != statusBookActor || !statusFixtureTrueKin.HasValue)
                return true;
            __result = statusFixtureTrueKin.Value;
            return false;
        }
    }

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

    private sealed class HighlightFixtureMutation : BaseMutation
    {
        public bool ShowRank = true;

        public override bool ShouldShowLevel() => ShowRank;
        public override int GetMaxLevel() => 10;
        public override string GetMutationType() => "Physical";
        public override IRenderable GetIcon() => null;
        public override string GetDescription() => "{{W|Fixture description.}}";
        public override string GetLevelText(int level) => "{{C|Fixture rank " + level + ".}}";
    }

    private static readonly List<bool> mutationDetailVisibility = new List<bool>();

    private static void CaptureMutationDetailVisibility(UnityEngine.GameObject target, bool value)
        => mutationDetailVisibility.Add(value);

    private static IEnumerable<CodeInstruction> MutationHighlightHeadless(IEnumerable<CodeInstruction> instructions)
    {
        var setActive = AccessTools.DeclaredMethod(typeof(UnityEngine.GameObject), nameof(UnityEngine.GameObject.SetActive));
        var capture = AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(CaptureMutationDetailVisibility));
        return instructions.Select(op => op.Calls(setActive) ? new CodeInstruction(OpCodes.Call, capture)
            .MoveLabelsFrom(op).MoveBlocksFrom(op) : op);
    }

    private static void VerifyArchivedMutationHighlight(bool chinese, string directory, string preview)
    {
        var screen = Blank<CharacterStatusScreen>();
        screen.mutationIcon = Blank<UIThreeColorProperties>();
        screen.mutationNameText = Blank<UITextSkin>();
        screen.mutationRankText = Blank<UITextSkin>();
        screen.mutationTypeText = Blank<UITextSkin>();
        screen.mutationsDetails = Blank<UITextSkin>();
        var actor = new GameObject();
        GC.SuppressFinalize(actor);
        actor.SetBlueprint(new GameObjectBlueprint { Name = "Mutation highlight fixture" });
        actor.Statistics["MP"] = new Statistic(new StatisticBlueprint { Name = "MP", Minimum = 0 }) { Owner = actor, _Value = 3 };
        AccessTools.DeclaredField(typeof(CharacterStatusScreen), "GO").SetValue(screen, actor);
        var mutation = new HighlightFixtureMutation { BaseLevel = 4 };
        string quills = chinese ? (string)XDocument.Load(Path.Combine(preview, "QudZhBase.Mutations.xml"))
            .Descendants("mutation").Single(node => (string)node.Attribute("Name") == "Quills").Attribute("DisplayName") : "Quills";
        var entry = new MutationEntry { Name = "Quills", BaseDisplayName = quills };
        AccessTools.DeclaredField(typeof(MutationEntry), "_Mutation").SetValue(entry, mutation);
        AccessTools.DeclaredField(typeof(BaseMutation), "_Entry").SetValue(mutation, entry);
        var row = new CharacterMutationLineData { mutation = mutation };
        var fixture = new Harmony("qudzh.verify.mutation.highlight");
        var target = AccessTools.DeclaredMethod(typeof(CharacterStatusScreen), nameof(CharacterStatusScreen.HandleHighlightMutation));
        fixture.Patch(target, transpiler: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(MutationHighlightHeadless)))
            { priority = Priority.Last });
        string Read(UITextSkin skin) => capturedSkins.Last(text => ReferenceEquals(text.Target, skin)).Text;
        using var output = new StreamWriter(Path.Combine(directory, "harmony-archived-mutation-highlight-" + (chinese ? "zh" : "en") + ".jsonl"));
        try
        {
            capturedSkins = new List<(UITextSkin, string)>();
            mutationDetailVisibility.Clear();
            screen.HandleHighlightMutation(row);
            string name = Read(screen.mutationNameText), rank = Read(screen.mutationRankText), details = Read(screen.mutationsDetails);
            string current = chinese ? "{{w|当前等级}}：\n" : "{{w|This rank}}:\n";
            string next = chinese ? "{{w|下一级}}：\n" : "{{w|Next rank}}:\n";
            Check(name == "{{B|" + quills + "}}" && rank == (chinese ? "{{G|等级 4/10}}" : "{{G|RANK 4/10}}") && details ==
                "{{W|Fixture description.}}\n\n" + current + "{{C|Fixture rank 4.}}\n\n" + next + "{{C|Fixture rank 5.}}",
                "The final mutation rank or detail headings are incorrect: " + rank + " / " + details);
            output.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { test = "levelable", name, rank, details }));
            mutation.BaseLevel = 10;
            screen.HandleHighlightMutation(row);
            rank = Read(screen.mutationRankText);
            details = Read(screen.mutationsDetails);
            Check(rank == (chinese ? "{{G|等级 10/10}}" : "{{G|RANK 10/10}}") && details.Contains("{{C|Fixture rank 10.}}")
                && !details.Contains(current) && !details.Contains(next), "A capped mutation displayed rank comparisons: " + details);
            output.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { test = "capped", rank, details }));
            mutation.ShowRank = false;
            screen.HandleHighlightMutation(row);
            Check(Read(screen.mutationRankText) == "", "A hidden rank was shown.");
            output.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { test = "hidden-rank", rank = "" }));
            screen.HandleHighlightMutation(null);
            Check(Read(screen.mutationsDetails) == "" && mutationDetailVisibility.SequenceEqual(new[] { true, true, true, false }),
                "The original mutation card visibility changed.");
            output.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { test = "cleared", details = "" }));
        }
        finally
        {
            capturedSkins = null;
            mutationDetailVisibility.Clear();
            fixture.UnpatchAll(fixture.Id);
        }
        Console.WriteLine("Archived mutation highlight: final rank and both native detail headings, capped and hidden states, and cleared selection.");
    }

    private static (string Name, string Details, string Book) ReadStockEffectPanel(GameObject owner, Effect effect)
    {
        var previousSkins = capturedSkins;
        var previousBooks = capturedBooks;
        capturedSkins = new List<(UITextSkin, string)>();
        capturedBooks = new List<(string, string)>();
        try
        {
            var line = Blank<CharacterEffectLine>();
            line.text = Blank<UITextSkin>();
            AccessTools.Field(typeof(CharacterEffectLine), "context").SetValue(line, new CharacterEffectLine.Context());
            var status = Blank<CharacterStatusScreen>();
            status.mutationsDetails = Blank<UITextSkin>();
            var data = new CharacterEffectLineData { effect = effect };
            line.setData(data);
            status.HandleHighlightEffect(data);
            owner.ShowActiveEffects();
            string details = capturedSkins.LastOrDefault(skin => ReferenceEquals(skin.Target, status.mutationsDetails)).Text;
            return (capturedSkins[0].Text, details?.Replace("\r\n", "\n").TrimEnd(), capturedBooks[0].Page.Replace("\r\n", "\n"));
        }
        finally
        {
            capturedSkins = previousSkins;
            capturedBooks = previousBooks;
        }
    }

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
        var fixedDetails = new Dictionary<Type, Dictionary<string, string>>();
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
                if (source != "StressedQuickness")
                {
                    if (!fixedDetails.TryGetValue(effect, out var phrases))
                        fixedDetails.Add(effect, phrases = new Dictionary<string, string>());
                    phrases.Add(source, (string)row.Attribute("Value"));
                }
                Record("effect detail binding", identity, source);
                continue;
            }
            if (group == "EffectName")
            {
                if (source == "WithSupport" || source.Contains("=percent="))
                    continue;
                var effect = (Effect)FormatterServices.GetUninitializedObject(typeof(Effect).Assembly.GetType(identity, true));
                effect.DisplayName = source;
                if (effect is EnergyCellChargeLevelEffect charge)
                {
                    charge.Level = 1;
                    charge.Details = "Nearly drained of core power.";
                }
                shown = Invoke(group, effect);
                Check(effect.DisplayName == source, "Effect lookup rewrote a saved name.");
                var constructor = AccessTools.DeclaredConstructor(effect.GetType(), Type.EmptyTypes);
                if (constructor != null && PatchProcessor.GetOriginalInstructions(constructor).Any(op => op.LoadsConstant(source)))
                {
                    var original = (Effect)constructor.Invoke(Array.Empty<object>());
                    if (original.DisplayName == source || original.DisplayName == expected)
                    {
                        string stored = original.DisplayName;
                        var prior = capturedSkins;
                        capturedSkins = new List<(UITextSkin, string)>();
                        try
                        {
                            var line = Blank<CharacterEffectLine>();
                            line.text = Blank<UITextSkin>();
                            AccessTools.Field(typeof(CharacterEffectLine), "context").SetValue(line, new CharacterEffectLine.Context());
                            line.setData(new CharacterEffectLineData { effect = original });
                            Check(capturedSkins.Last().Text == expected && original.DisplayName == stored,
                                "The stock effect constructor did not reach the localized status row: " + identity);
                            Record("constructed stock effect", identity + ":" + source, capturedSkins.Last().Text);
                        }
                        finally { capturedSkins = prior; }
                    }
                }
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
        DynamicName("CommandActivateTetheredRecoilerTeleporter", "Recoil", "回溯" + StatusMark);
        DynamicName("CommandActivateTetheredRecoilerTeleporter", "Recoil to {{Y|乔帕}}", "回溯至{{Y|乔帕}}" + StatusMark);
        DynamicName("CommandRecoil", "Recoil", "回溯");
        DynamicName("CommandToggleRunning", "Sprint", "冲刺");
        DynamicName("CommandToggleRunning", "Power Skate", "动力滑行");
        DynamicName("CommandPersuasionMenacingStare", "Menacing Stare", "威慑凝视");
        DynamicName("CommandFreezeBreath", "Freezing Ultraray", "极寒射线");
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
        VerifyStatusPanels(chinese, flame, fixedDetails, Record);
        VerifyModernAttributes(chinese);
        File.WriteAllLines(auditPath, audit);
        System.Console.WriteLine("Ability and status: original name replacer, all exact ability resources, field guards, "
            + "dynamic bindings, modern panels and legacy effects book passed.");
    }

    private static Media.SizeClass modernSize;
    private static int modernGlimmer;

    private static bool FixtureAttributeSize(ref Media.SizeClass __result)
    {
        __result = modernSize;
        return false;
    }

    private static bool FixtureAttributeGlimmer(ref int __result)
    {
        __result = modernGlimmer;
        return false;
    }

    private static bool DifferentAttributeSkins(UnityEngine.Object left, UnityEngine.Object right) => !ReferenceEquals(left, right);

    private static IEnumerable<CodeInstruction> AttributeSkinComparisons(IEnumerable<CodeInstruction> instructions)
    {
        var compare = AccessTools.DeclaredMethod(typeof(UnityEngine.Object), "op_Inequality");
        var fixture = AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(DifferentAttributeSkins));
        foreach (var op in instructions)
        {
            if (op.Calls(compare))
            {
                op.opcode = OpCodes.Call;
                op.operand = fixture;
            }
            yield return op;
        }
    }

    private static void VerifyModernAttributes(bool chinese)
    {
        var actor = new GameObject();
        GC.SuppressFinalize(actor);
        actor.SetBlueprint(new GameObjectBlueprint { Name = "Attribute fixture" });
        var previousActor = StatusScreensScreen.GO;
        var previousCompute = CharacterStatusScreen.CP;
        var fixture = new Harmony("hallelujahjeff.qud.zh.modern.attributes.fixture");
        void Prefix(MethodBase method, string name) => fixture.Patch(method,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), name)) { priority = Priority.First });
        var line = Blank<CharacterAttributeLine>();
        line.attributeText = Blank<UITextSkin>();
        line.valueText = Blank<UITextSkin>();
        line.modifierText = Blank<UITextSkin>();
        AccessTools.DeclaredField(typeof(CharacterAttributeLine), "context").SetValue(line, new CharacterAttributeLine.Context());
        var screen = Blank<CharacterStatusScreen>();
        screen.primaryAttributesDetails = Blank<UITextSkin>();
        screen.secondaryAttributesDetails = Blank<UITextSkin>();
        screen.resistanceAttributesDetails = Blank<UITextSkin>();
        var attributeCases = new[] {
            ("Strength", "STR", "力量"), ("Agility", "AGI", "敏捷"), ("Toughness", "TOU", "体质"),
            ("Intelligence", "INT", "智力"), ("Willpower", "WIL", "意志"), ("Ego", "EGO", "自我"),
            ("Speed", "QN", "迅捷"), ("MoveSpeed", "MS", "移速"), ("AV", "AV", "护甲"),
            ("DV", "DV", "闪避"), ("MA", "MA", "精神护甲"), ("CP", "CP", "算力"),
            ("AcidResistance", "AR", "酸抗"), ("ElectricResistance", "ER", "电抗"), ("ColdResistance", "CR", "寒抗"),
            ("HeatResistance", "HR", "热抗"), ("ModStat", "MOD", "MOD"),
        };
        foreach (var (id, shortName, _) in attributeCases.Where(row => row.Item1 != "CP"))
        {
            var blueprint = new StatisticBlueprint { Name = id, ShortName = shortName, DisplayName = id, HelpText = "{{W|Fixture help.}}", Minimum = -1000 };
            actor.Statistics[id] = new Statistic(blueprint) { Owner = actor, _Value = id == "MoveSpeed" ? 100 : 16, _Bonus = id == "MoveSpeed" ? -5 : 2 };
        }
        string Captured(UITextSkin skin) => capturedSkins.Last(text => ReferenceEquals(text.Target, skin)).Text;
        try
        {
            capturedSkins = new List<(UITextSkin, string)>();
            CharacterStatusScreen.CP = 7;
            foreach (var (id, source, localized) in attributeCases)
            {
                capturedSkins.Clear();
                actor.Statistics.TryGetValue(id, out var stat);
                var row = new CharacterAttributeLineData { data = stat, go = actor, stat = id };
                line.setData(row);
                string expected = chinese && source != localized ? localized + StatusMark : source;
                int expectedValue = id switch {
                    "CP" => 7, "MoveSpeed" => 105, "AV" => XRL.Rules.Stats.GetCombatAV(actor),
                    "DV" => XRL.Rules.Stats.GetCombatDV(actor), "MA" => XRL.Rules.Stats.GetCombatMA(actor), _ => 18,
                };
                Check(Captured(line.attributeText) == expected && Captured(line.valueText) == "{{" + (id == "CP" ? "C" : "G") + "|" + expectedValue + "}}"
                    && (stat == null || stat.GetShortDisplayName() == source), "Modern attribute row changed its rule, value or title: " + id);
            }
            Prefix(AccessTools.PropertyGetter(typeof(Media), nameof(Media.sizeClass)), nameof(FixtureAttributeSize));
            fixture.Patch(AccessTools.DeclaredMethod(typeof(CharacterStatusScreen), nameof(CharacterStatusScreen.HandleHighlightAttribute)),
                transpiler: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(AttributeSkinComparisons))) { priority = Priority.Last });
            foreach (var size in new[] { Media.SizeClass.Small, Media.SizeClass.Medium })
            {
                modernSize = size;
                var target = size == Media.SizeClass.Small ? screen.resistanceAttributesDetails : screen.secondaryAttributesDetails;
                foreach (var (id, localized) in new[] { ("AV", "护甲值"), ("DV", "闪避值"), ("MA", "精神护甲") })
                {
                    capturedSkins.Clear();
                    screen.HandleHighlightAttribute(new CharacterAttributeLineData { category = CharacterAttributeLineData.Category.secondary, stat = id, data = actor.Statistics[id] });
                    string expected = chinese ? "你的基础" + localized + "为 16。" + StatusMark : "Your base " + id + " is 16.";
                    string actual = Captured(target);
                    Check(actual.Contains("{{W|Fixture help.}}") && actual.EndsWith(expected, StringComparison.Ordinal),
                        "The modern attribute help lost its base value, text, or target pane: " + actual);
                }
                screen.HandleHighlightAttribute(new CharacterAttributeLineData { category = CharacterAttributeLineData.Category.secondary, stat = "CP" });
                Check(Captured(target).Contains(chinese ? "{{W|算力（CP）}}" : "{{W|Compute Power (CP)}}")
                    && Captured(target).EndsWith(chinese ? StatusMark : "Your base compute power is 0.", StringComparison.Ordinal),
                    "The native compute help failed to use the staged language.");
            }

            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.GetPsychicGlimmer)), nameof(FixtureAttributeGlimmer));
            StatusScreensScreen.GO = actor;
            AccessTools.Field(typeof(CharacterStatusScreen), "GO").SetValue(screen, actor);
            var proxyField = AccessTools.DeclaredField(typeof(CharacterStatusScreen), "glimmerProxy");
            var proxy = (BaseMutation)Activator.CreateInstance(proxyField.FieldType, nonPublic: true);
            proxyField.SetValue(screen, proxy);
            var mutations = (List<BaseMutation>)AccessTools.DeclaredField(typeof(CharacterStatusScreen), "mutations").GetValue(null);
            modernGlimmer = 0;
            screen.UpdateData();
            Check(mutations.Count == 0, "The panel exposed imperceptible psychic glimmer.");
            modernGlimmer = 33;
            screen.UpdateData();
            Check(mutations.Single() == proxy && proxy.Name == "Psychic Glimmer" && proxy.GetUIDisplayLevel() == 33
                && proxy.GetDisplayName() == (chinese ? "灵光" + StatusMark : "Psychic Glimmer"), "The glimmer label rewrote the original rank or identity.");
        }
        finally
        {
            capturedSkins = null;
            StatusScreensScreen.GO = previousActor;
            CharacterStatusScreen.CP = previousCompute;
            fixture.UnpatchAll(fixture.Id);
        }
        Console.WriteLine("Modern attributes: sixteen stock row labels, special values, two pane sizes, base help and psychic glimmer.");
    }

    private static ItemEffectBonusMutation<Teleportation> capturedTeleportEffect;

    private static bool CaptureFollowerTeleportEffect(Effect E, ref bool __result)
    {
        if (E is not ItemEffectBonusMutation<Teleportation> teleport)
            return true;
        capturedTeleportEffect = teleport;
        __result = true;
        return false;
    }

    private static void VerifyDynamicEffectLabels(bool chinese, CharacterEffectLine line, GameObject actor)
    {
        string Row(Effect effect)
        {
            line.setData(new CharacterEffectLineData { effect = effect });
            return capturedSkins.Last().Text;
        }
        var mount = new GameObject { Render = new Render { DisplayName = chinese ? "{{C|雷霆穹顶}}" : "{{C|thunder dome}}" },
            GenderName = "neuter", PronounSetName = "" };
        GC.SuppressFinalize(mount);
        mount.SetBlueprint(new GameObjectBlueprint { Name = "Piloting fixture" });
        var previousGenders = Gender.Genders;
        try
        {
            Gender.Genders = new XRL.Collections.StringMap<Gender> { ["neuter"] = new Gender("neuter") };
            var piloting = new Piloting(mount);
            string raw = piloting.DisplayName;
            Check(Row(piloting) == (chinese ? "{{C|正在驾驶{{C|雷霆穹顶}}}}" : raw) && piloting.DisplayName == raw
                && piloting.Vehicle == mount && piloting.Duration == 1, "The stock piloting constructor lost the vehicle or its color.");
            piloting.DisplayName = "Custom flight";
            Check(Row(piloting) == "Custom flight", "A custom vehicle effect name was overwritten.");
        }
        finally { Gender.Genders = previousGenders; }
        var sprint = new Running(8, "sprinting", "sprinting");
        Check(Row(sprint) == (chinese ? "疾跑" : "sprinting") && sprint.Duration == 8
            && sprint.DisplayName == "sprinting" && sprint.MessageName == "sprinting", "The running label rewrote the original movement state.");
        Check(Row(new Running(8, "moon sprint", "moon sprint")) == "moon sprint", "Custom running text was overwritten.");

        var fixture = new Harmony("hallelujahjeff.qud.zh.follower.teleport.fixture");
        var apply = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.ApplyEffect), new[] { typeof(Effect), typeof(GameObject) });
        fixture.Patch(apply, prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(CaptureFollowerTeleportEffect))) {
            priority = Priority.First,
        });
        try
        {
            var granting = new IsAFollowerGettingTeleport();
            granting.Apply(actor);
            Check(capturedTeleportEffect != null && capturedTeleportEffect.ID == granting.effectGuid
                && Row(capturedTeleportEffect) == (chinese ? "{{C|有传送冲动}}" + StatusMark : "{{C|spurred to teleport}}"),
                "The native follower teleport effect lost its linked display name or color.");
        }
        finally
        {
            capturedTeleportEffect = null;
            fixture.UnpatchAll(fixture.Id);
        }
        Console.WriteLine("Dynamic effect labels: stock piloting and running constructors and the follower teleport grant.");
    }

    private static void VerifyStatusPanels(bool chinese, ActivatedAbilityEntry flame,
        Dictionary<Type, Dictionary<string, string>> fixedDetails, Action<string, string, string> record)
    {
        capturedSkins = new List<(UITextSkin, string)>();
        capturedBooks = new List<(string, string)>();
        var actor = new GameObject();
        GC.SuppressFinalize(actor);
        actor.SetBlueprint(new GameObjectBlueprint { Name = "Status panel fixture", Tags = new Dictionary<string, string>() });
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
            VerifyDynamicEffectLabels(chinese, line, actor);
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
            var oldCore = XRLCore.Core;
            var fixtureCore = Blank<XRLCore>();
            fixtureCore.Game = Blank<XRLGame>();
            fixtureCore.Game.Player = new GamePlayer { _Body = actor };
            try
            {
                XRLCore.Core = fixtureCore;
                actor.ShowActiveEffects();
            }
            finally { XRLCore.Core = oldCore; }
            actor.Effects.Add(cripple);
            actor.ShowActiveEffects();
            string title = chinese ? "&W生效中的状态&Y - {{G|旅人}}" : "&WActive Effects&Y - {{G|traveler}}";
            Check(capturedBooks.Count == 3 && capturedBooks.All(book => book.Title == title)
                && capturedBooks.Take(2).All(book => book.Page == (chinese ? "没有生效中的状态。" : "No active effects."))
                && capturedBooks[2].Page.Contains(chinese ? "{{R|行动受损}}" : "{{R|crippled}}")
                && capturedBooks[2].Page.Contains(chinese ? "迅捷 -50" : "-50 Quickness")
                && !capturedBooks[2].Page.Contains("invisible-effect"), "Legacy status book changed title, visibility, or details.");
            record("effect book", "Title", title);
            Console.WriteLine("Legacy effect book: both empty branches and a visible colored effect reached the original title and page.");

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

            var longBladePanels = new (Effect Effect, string Raw, string Zh)[] {
                (new LongbladeEffect_EnGarde(), "{{G|En garde!}}", "{{G|备战姿态}}"),
                (new LongbladeStance_Aggressive(), "{{R|aggressive stance}}", "{{R|进攻架势}}"),
                (new LongbladeStance_Defensive(), "{{G|defensive stance}}", "{{G|防御架势}}"),
                (new LongbladeStance_Dueling(), "{{W|dueling stance}}", "{{W|决斗架势}}"),
            };
            foreach (var (effect, raw, zh) in longBladePanels)
            {
                effect.Object = actor;
                actor.Effects.Clear();
                actor.Effects.Add(effect);
                string label = PanelText(zh, raw);
                line.setData(new CharacterEffectLineData { effect = effect });
                Check(capturedSkins.Last().Text == label, "Wrong long blade status row for " + raw);
                actor.ShowActiveEffects();
                string page = capturedBooks.Last().Page.Replace("\r\n", "\n");
                Check(page.StartsWith("{{Y|\n" + label + "\n}}", StringComparison.Ordinal)
                    && effect.DisplayName == raw && effect.GetDescription() == raw && effect.Duration == 9999,
                    "Long blade status book changed its label, state, or color for " + raw + ": " + page);
                if (effect is not LongbladeEffect_EnGarde)
                {
                    actor.Effects.Add(new Asleep { Object = actor, DisplayName = "<sleep-visibility-fixture>" });
                    Check(effect.GetDescription() == null, "A sleeping actor exposed the long blade stance.");
                    actor.ShowActiveEffects();
                    string hidden = capturedBooks.Last().Page;
                    Check(!hidden.Contains(label) && !hidden.Contains(raw), "Long blade stance was visible in the sleeping actor's status book.");
                }
                record("long blade status row and book", effect.GetType().Name, label);
            }
            var enGarde = longBladePanels[0].Effect;
            status.HandleHighlightEffect(new CharacterEffectLineData { effect = enGarde });
            string guardDetail = PanelText("突刺和挥击无需冷却。", "Lunge and Swipe have no cooldown.");
            Check(capturedSkins.Last().Text.TrimEnd() == guardDetail, "En garde details use the wrong skill names.");
            System.Console.WriteLine("Long blade status: four stock names, original sleep visibility, color, and En garde details passed.");

            void CheckDetails(Effect effect, string raw, string expected, string direct = null)
            {
                effect.Object = actor;
                Check(effect.GetDetails() == (direct ?? raw), "Unexpected direct status detail for " + effect.GetType().Name);
                actor.Effects.Clear();
                actor.Effects.Add(effect);
                Check(effect.GetDescription() != null, "Fixture could not show stock status " + effect.GetType().Name);
                status.HandleHighlightEffect(new CharacterEffectLineData { effect = effect });
                string shown = expected.Replace("\n", "\n  ");
                Check(capturedSkins.Last().Text.Replace("\r\n", "\n").TrimEnd() == shown, "Wrong modern status detail for " + effect.GetType().Name
                    + ": " + capturedSkins.Last().Text);
                actor.ShowActiveEffects();
                string page = capturedBooks.Last().Page.Replace("\r\n", "\n");
                Check(page.EndsWith("}}  " + shown + "\n", StringComparison.Ordinal),
                    "Wrong status book detail for " + effect.GetType().Name + ": " + page);
                record("stock status detail panel", effect.GetType().Name + "/" + raw, expected);
            }

            int fixedVariants = 0;
            foreach (var entry in fixedDetails)
            {
                var type = entry.Key;
                var effect = (Effect)FormatterServices.GetUninitializedObject(type);
                effect.Object = actor;
                effect.DisplayName = "Visible status fixture";
                var seen = new HashSet<string>();
                int[] variants = effect is Sitting ? new[] { 5, 1, -2, -5, -10 }
                    : effect is StunGasStun ? new[] { 61, 60, 40 }
                    : entry.Value.Count > 1 ? new[] { 0, 1 } : new[] { 0 };
                foreach (int variant in variants)
                {
                    statusFixtureTrueKin = variant == 1;
                    var tags = actor.GetBlueprint().Tags;
                    if (effect is Wakeful && variant == 1)
                        tags["Robot"] = "";
                    else
                        tags.Remove("Robot");
                    if (effect is Sitting sittingEffect)
                        sittingEffect.Level = variant;
                    if (effect is StunGasStun gas)
                        gas.Density = variant;
                    if (variant == 1 && effect is LongbladeStance_Aggressive)
                        actor.AddPart(new XRL.World.Parts.Skill.LongBladesImprovedAggressiveStance(), DoRegistration: false);
                    if (variant == 1 && effect is LongbladeStance_Defensive)
                        actor.AddPart(new XRL.World.Parts.Skill.LongBladesImprovedDefensiveStance(), DoRegistration: false);
                    if (variant == 1 && effect is LongbladeStance_Dueling)
                        actor.AddPart(new XRL.World.Parts.Skill.LongBladesImprovedDuelistStance(), DoRegistration: false);
                    string raw = effect.GetDetails();
                    Check(entry.Value.ContainsKey(raw) && seen.Add(raw), "Missing or duplicate fixed status branch for " + type.Name);
                    CheckDetails(effect, raw, chinese ? entry.Value[raw] : raw);
                    fixedVariants++;
                }
                Check(seen.Count == entry.Value.Count, "Unverified fixed status variants for " + type.Name);
            }
            statusFixtureTrueKin = null;
            Check(fixedDetails.Count == 45 && fixedVariants == 61, "The fixed status audit unexpectedly changed scope.");
            System.Console.WriteLine($"Fixed effect panels: {fixedVariants} stock return variants from {fixedDetails.Count} effects.");

            const string poisonTail = "\n无法恢复生命值。\n治疗效果减半。\n毒性消退后会生病。";
            var examples = new List<(Effect Effect, string Text)>
            {
                (new EnergyCellChargeLevelEffect { Level = 1, DisplayName = "{{r|low power}}", Details = "Nearly drained of core power." }, "核心电量即将耗尽。"),
                (new LifeDrain { Damage = "1d4+2" }, "每回合被汲取1d4+2点生命。"),
                (new LifeDrain { Damage = "15-20" }, "每回合被汲取15-20点生命。"),
                (new HolographicBleeding { Damage = "3" }, "每回合受到3点伤害。"),
                (new Nosebleed { Damage = "1" }, "每回合受到1点伤害。内出血。"),
                (new Meditating(), "以平时三倍的速度恢复生命。\n负面状态的消退速度为平时的三倍。\n执行其他动作或在同一轮内受到12点伤害时，冥想结束。"),
                (new MobilityImpaired { Amount = 15 }, "因肢体缺失或折断，移动速度 -15"),
                (new MobilityImpaired { Amount = 0 }, "肢体缺失或折断，行动受限。"),
                (new Paralyzed { DVPenalty = -7 }, "无法移动或攻击。\n闪避值 -7"),
                (new Paralyzed { DVPenalty = 0 }, "无法移动或攻击。\n闪避值设为 0。"),
                (new PhasePoisoned { DamageIncrement = "2d4" }, "处于相位状态。\n每回合受到（2d4）÷2点伤害。" + poisonTail),
                (new PhasePoisoned { DamageIncrement = "(1d2+2)d2" }, "处于相位状态。\n每回合受到（(1d2+2)d2）÷2点伤害。" + poisonTail),
                (new Poisoned { DamageIncrement = "1d6-1" }, "每回合受到（1d6-1）÷2点伤害。" + poisonTail),
                (new Poisoned { DamageIncrement = "(1d2+2)d2" }, "每回合受到（(1d2+2)d2）÷2点伤害。" + poisonTail),
                (new StingerPoisoned { DamageIncrement = "1d3" }, "每回合受到（1d3）÷2点伤害。" + poisonTail),
                (new PoisonGasPoison { Damage = 7 }, "每回合受到7点伤害。"),
                (new Shaken { Level = 5 }, "闪避值 -5"),
                (new SporeCloudPoison { Damage = 13 }, "每回合受到13点伤害。"),
                (new Stun { DVPenalty = -3 }, "无法行动。\n闪避值 -3"),
                (new Stun { DVPenalty = 0 }, "无法行动。\n闪避值设为 0。"),
                (new Submerged(), "正在水下潜伏。"),
                (new TimeDilatedIndependent { SpeedPenalty = 20 }, "迅捷 -20"),
                (new TimeDilated { SpeedPenalty = 0 }, "迅捷 0"),
            };
            actor.Statistics["Willpower"] = new Statistic(new StatisticBlueprint { Name = "Willpower", Minimum = 1 })
                { Owner = actor, _Value = 24 };
            foreach (bool internalBleeding in new[] { false, true })
            foreach (bool bandaged in new[] { false, true })
            {
                string state = internalBleeding ? bandaged ? "内出血，已包扎。" : "内出血。" : bandaged ? "已包扎。" : "";
                examples.Add((new Bleeding { Damage = "2d3+1", Internal = internalBleeding, Bandaged = bandaged }, "每回合受到2d3+1点伤害。" + state));
            }
            var strengthened = new ToughnessBoosted();
            AccessTools.Field(typeof(ToughnessBoosted), "Bonus").SetValue(strengthened, 4);
            examples.Add((strengthened, "体质 +4"));
            var weakened = new ToughnessDrained();
            AccessTools.Field(typeof(ToughnessDrained), "Penalty").SetValue(weakened, 3);
            examples.Add((weakened, "体质 -3"));
            foreach (var (effect, text) in examples)
            {
                effect.Object = actor;
                string raw = effect.GetDetails();
                CheckDetails(effect, raw, PanelText(text, raw));
            }
            Console.WriteLine("Archived effect dice formulas: native life drain range and nested poison dice in modern and classic panels.");
            foreach (bool creature in new[] { false, true })
            {
                var tags = actor.GetBlueprint().Tags;
                if (creature)
                    tags["Creature"] = "";
                else
                    tags.Remove("Creature");
                var rusted = new Rusted { Object = actor };
                string raw = rusted.GetDetails();
                string local = creature ? "迅捷 -70\n运作异常。" : "运作异常，无法装备。\n再次锈蚀时会化为尘土。";
                CheckDetails(rusted, raw, PanelText(local, raw));
            }
            foreach (var (effect, localized, tagged) in new (Effect, string, bool)[] {
                (new TimeDilatedIndependent { SpeedPenalty = 20 }, "时间膨胀（迅捷 {{C|-20}}）", true),
                (new ShadeOil_Tonic(), "{{shade|影油}}药剂", true),
                (new Trance(), "神游恍惚", false),
            })
            {
                effect.Object = actor;
                string raw = effect.GetDescription();
                actor.Effects.Clear();
                actor.Effects.Add(effect);
                actor.ShowActiveEffects();
                string expected = chinese ? localized + (tagged ? mark : "") : raw;
                Check(capturedBooks.Last().Page.Contains(expected), "Wrong status book headline: " + capturedBooks.Last().Page);
                record("stock status book headline", effect.GetType().Name, expected);
            }
            var power = new EnergyCellChargeLevelEffect { Level = 0, DisplayName = "Custom cell", Details = "Nearly drained of core power." };
            CheckDetails(power, power.Details, power.Details);
            const string rawReflection = "Reflects incoming projectiles and thrown objects at a 45% chance.";
            var reflection = new ProjectileReflectionShield { Chance = 45, Details = rawReflection };
            string shownReflection = chinese ? "有 45% 的概率反弹飞来的投射物和投掷物。" : rawReflection;
            CheckDetails(reflection, rawReflection, shownReflection, direct: shownReflection);
            Check(reflection.Details == rawReflection && reflection.Chance == 45, "Reflection changed its stored description or chance.");
            var customBleeding = new Bleeding { Damage = "Custom damage" };
            string custom = customBleeding.GetDetails();
            CheckDetails(customBleeding, custom, PanelText("每回合受到 Custom damage 点伤害。", custom));
            Check(customBleeding.Damage == "Custom damage", "Bleeding rewrote the authored damage operand.");
            actor.Statistics["MA"] = new Statistic(new StatisticBlueprint { Name = "MA", Minimum = 0 }) { Owner = actor, _Value = 8 };
            var food = new CookingDomainFear_UnitBonusMA();
            food.Init(actor);
            food.Apply(actor, null);
            Check(actor.Stat("MA") == 10 && food.GetDescription() == PanelText("精神护甲 +2", "+2 MA"),
                "The native meal effect changed its value or failed to use the reviewed term.");
            food.Remove(actor, null);
            Check(actor.Stat("MA") == 8, "The native meal effect no longer restores mental armor.");
            System.Console.WriteLine("Reviewed effect panels: dice, optional bleeding clauses, victim and equipment rust, status headings and untouched custom data passed.");
        }
        finally
        {
            statusFixtureTrueKin = null;
            statusBookActor = null;
            statusBookActorName = null;
            capturedSkins = null;
            capturedBooks = null;
        }
    }
}
