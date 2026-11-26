using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Xml.Linq;
using HarmonyLib;
using HallelujahJeff.QudZhWorkshopProbe;
using Qud.API;
using XRL;
using XRL.Core;
using XRL.Blueprints;
using XRL.CharacterBuilds.Qud;
using XRL.Templates;
using XRL.UI;
using XRL.World;
using XRL.World.Parts;
using XRL.World.Parts.Mutation;

internal static partial class QuestPreviewProbe
{
    private static string MutationRules(MutationEntry row) => string.Join("\t", new object[]
    {
        row.Class, row.Variant, row.Category?.Name, row.Type, row.Cost, row.Maximum, row.MaxLevel, row.Ranked,
        row.Defect, row.Hidden, row.ExcludeFromPool, row.Prerelease, row.Stat, row.Property, row.ForceProperty,
        row.Exclusions, row.Attribute, row.Foreground, row.Detail, row.Tile, row.BiomeTable
    });

    private static void VerifyMutations(bool chinese, string catalogPath, string gameData, string workshop, string auditPath)
    {
        string overlay = Path.Combine(Path.GetDirectoryName(catalogPath), "Mutations.QudZh.zh.xml");
        if (!File.Exists(overlay))
            return;

        var roots = (Dictionary<string, List<DataFile>>)typeof(DataManager).GetField("XMLFilesByRoot", PrivateStatic)
            .GetValue(null);
        var cacheFile = typeof(DataManager).GetMethod("CacheFile", PrivateStatic);
        var sort = typeof(DataManager).GetMethod("SortXMLRoots", PrivateStatic);
        var init = typeof(MutationFactory).GetMethod("Init", PrivateStatic);
        var mod = (ModInfo)FormatterServices.GetUninitializedObject(typeof(ModInfo));
        mod.ID = "sebastianwei_qudcn";
        mod.LoadOrder = 1;
        mod.Manifest = new ModManifest();
        var preview = (ModInfo)FormatterServices.GetUninitializedObject(typeof(ModInfo));
        preview.ID = "hallelujahjeff_qud_zh_harmony_preview";
        preview.LoadOrder = 2;
        preview.Manifest = new ModManifest();
        var files = new[] { "Mutations.xml", "HiddenMutations.xml" };
        XRLCore.DataPath = gameData;

        void Load(bool includeWorkshop, bool includePreview)
        {
            roots.Remove("mutations");
            foreach (string name in files)
            {
                cacheFile.Invoke(null, new object[] { Path.Combine(gameData, name), null });
                if (includeWorkshop)
                    cacheFile.Invoke(null, new object[] { Path.Combine(workshop, name), mod });
            }
            if (includePreview)
                cacheFile.Invoke(null, new object[] { overlay, preview });
            sort.Invoke(null, null);
            var paths = roots["mutations"];
            Check(paths.Any(file => file.Path == overlay) == (includePreview && chinese),
                "Mutation XML registered for the wrong language.");
            if (includePreview && chinese)
                Check(paths.Last().Mod == preview, "Mutation increment did not load after the language pack.");
            TemplateFactory.Repository.Clear();
            init.Invoke(null, null);
        }

        Load(false, false);
        var stockRules = MutationFactory.AllMutationEntries().ToDictionary(row => row.Name, MutationRules);
        string original = new UnstableGenome().GetDescription();
        Check(original.Contains("33%") && original.Contains("3 random mutations"), "Stock mutation fixture did not render.");
        if (!chinese)
        {
            Load(false, true);
            Check(new UnstableGenome().GetDescription() == original, "English fallback changed with the preview alone.");
            VerifyStingerMutationSummaries(false);
        }

        Load(true, false);
        var inherited = MutationFactory.AllMutationEntries().ToDictionary(row => row.Name, row => row.GetDisplayName(false));
        string inheritedDescription = new UnstableGenome().GetDescription();
        string inheritedCategory = MutationFactory.GetCategories().Single(row => row.Name == "Morphotypes").DisplayName;
        Load(true, true);
        var entries = MutationFactory.AllMutationEntries().ToDictionary(row => row.Name);
        Check(entries.Count == 132 && stockRules.Count == entries.Count
            && inherited.Count == entries.Count && entries.All(pair =>
                stockRules[pair.Key] == MutationRules(pair.Value) && inherited[pair.Key] == pair.Value.GetDisplayName(false)),
            "A mutation identity, display name, or gameplay field changed.");
        var genome = new UnstableGenome();
        string description = genome.GetDescription();
        string morphotype = MutationFactory.GetCategories().Single(row => row.Name == "Morphotypes").DisplayName;
        Check(genome.GetMutationEntry().Cost == 3 && genome.GetMutationEntry().Maximum == 99,
            "Unstable Genome lost its cost or repeat-selection limit.");
        Check(chinese
            ? description == "每次购买这项变异，你都能额外获得一项变异，但它不会立刻显现。\n每次升级，你的基因组都有 33% 的概率失稳，让你从 3 项随机变异中选择一项。"
                && morphotype == "{{W|变异体质}}"
            : description == original && description == inheritedDescription && morphotype == inheritedCategory,
            "Wrong Unstable Genome description or morphotype category: " + description);

        var rays = Template.Get("Mutation", "Freezing Ray", "Description");
        string unnamedRay = rays.Build(stats => stats.Set("BodyPartName", "")).TrimEnd('\r', '\n');
        string face = chinese ? "{{Y|面部}}" : "{{Y|face}}";
        string namedRay = rays.Build(stats => stats.Set("BodyPartName", face)).TrimEnd('\r', '\n');
        Check(chinese ? unnamedRay == "你射出一道冰霜。" && namedRay == "你从{{Y|面部}}射出一道冰霜。"
            : namedRay.Contains(face) && !unnamedRay.Contains(face), "Wrong optional ray text: " + namedRay);
        var quickness = new HeightenedSpeed();
        foreach (int level in new[] { 1, 9 })
        {
            string quicknessLine = quickness.GetLevelText(level);
            Check(quicknessLine.Contains(quickness.GetSpeedBonus(level).ToString())
                && quicknessLine.Contains(chinese ? "迅捷" : "Quickness"), "Wrong level value or language: " + quicknessLine);
        }

        var audit = new List<string> { "Mutation,Field,Active" };
        foreach (var entry in XDocument.Load(overlay).Descendants("mutation"))
        {
            string name = (string)entry.Attribute("Name");
            foreach (var field in entry.Elements())
            {
                string key = field.Name.LocalName == "description" ? "Description" : "LevelText";
                Check(entries.ContainsKey(name), "Mutation increment refers to an unknown ID: " + name);
                if (chinese)
                    Check(Template.TryGet("Mutation", name, key, out var loaded) && loaded.Nodes.Count > 0,
                        "Mutation template was not loaded: " + name + "." + key);
                audit.Add("\"" + name.Replace("\"", "\"\"") + "\"," + key + "," + (chinese ? "zh" : "fallback"));
            }
        }
        VerifyMutationWorkflow(chinese);
        VerifyRapidAdvancement(chinese);
        VerifyMutationSelectionFallback(chinese);
        if (chinese)
            VerifyStingerMutationSummaries(true);
        File.WriteAllLines(auditPath, audit);
        System.Console.WriteLine("Stock mutation XML: 132 stable entries, " + (audit.Count - 1)
            + " audited text templates, native rendering and language filtering passed.");
    }

    private static void VerifyStingerMutationSummaries(bool chinese)
    {
        foreach (var (id, variant) in new[] { ("Stinger (Poisoning Venom)", "Stinger Poison"),
            ("Stinger (Paralyzing Venom)", "Stinger Paralysis"), ("Stinger (Confusing Venom)", "Stinger Confusion") })
        {
            var summary = new QudMutationModuleDataRow { Mutation = id, Variant = variant };
            Check(summary.Entry?.Class == nameof(Stinger) && summary.Entry.Name == id && summary.Entry.Variant == variant
                && (chinese ? HasChinese(summary.DisplayName) && !summary.DisplayName.Contains("Stinger") : summary.DisplayName == id),
                "The chargen summary changed the defined stinger or ignored the active language: " + summary.DisplayName);
        }
    }

    private static bool FixtureMissingMutationImplementation(string Mutation, ref BaseMutation __result)
    {
        if (Mutation != "QudZhFixtureMissingImplementation")
            return true;
        __result = null;
        return false;
    }

    private static void VerifyMutationSelectionFallback(bool chinese)
    {
        var fixture = new Harmony("qud.zh.selection-mutation-fallback");
        var factory = (Dictionary<string, MutationEntry>)AccessTools.DeclaredField(typeof(MutationFactory), "_MutationsByName").GetValue(null);
        const string id = "Fixture stable mutation identity";
        var entry = new MutationEntry { Name = id, Class = "QudZhFixtureMissingImplementation", BaseDisplayName = "测试变异名称" };
        var row = new QudMutationModuleDataRow { Mutation = id, Variant = "saved variant", Count = 2 };
        factory.Add(id, entry);
        fixture.Patch(AccessTools.DeclaredMethod(typeof(Mutations), nameof(Mutations.GetGenericMutation)),
            prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(FixtureMissingMutationImplementation)));
        try
        {
            Check(row.DisplayName == (chinese ? entry.BaseDisplayName : id) && row.Mutation == id && row.Variant == "saved variant"
                && row.Count == 2 && ReferenceEquals(row.Entry, entry), "The mutation selector fallback changed its saved identity or ignored its localized label.");
            if (chinese)
            {
                row.Mutation = "An unavailable mod mutation";
                Check(row.Entry == null && row.DisplayName == row.Mutation, "A missing mutation entry discarded its saved identity.");
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            factory.Remove(id);
        }
    }

    private static (string Title, string[] Options) rapidChoice;
    private static (int Cost, bool Confirm, string Term) rapidPurchase;

    private static bool CaptureRapidChoice(string Title, IReadOnlyList<string> Options, ref int __result)
    {
        rapidChoice = (Title, Options.ToArray());
        __result = 0;
        return false;
    }

    private static bool AcceptRapidPurchase(int Cost, bool Confirm, string MutationTerm, ref bool __result)
    {
        rapidPurchase = (Cost, Confirm, MutationTerm);
        __result = true;
        return false;
    }

    private static void VerifyRapidAdvancement(bool chinese)
    {
        var priorCore = XRLCore.Core;
        var core = Blank<XRLCore>();
        var game = Blank<XRLGame>();
        var player = new GameObject();
        GC.SuppressFinalize(player);
        player.SetBlueprint(new GameObjectBlueprint { Name = "Rapid advancement fixture" });
        player.Physics = new Physics { ParentObject = player };
        core.Game = game;
        game.Player = new GamePlayer { _Body = player };
        var points = new Statistic(new StatisticBlueprint { Name = "MP", Minimum = 0, Maximum = 20 }) { Owner = player, _Value = 4 };
        player.Statistics["MP"] = points;
        player.Statistics["Level"] = new Statistic(new StatisticBlueprint { Name = "Level", Minimum = 1, Maximum = 50 }) { Owner = player, _Value = 12 };
        player.Statistics["Speed"] = new Statistic(new StatisticBlueprint { Name = "Speed", Minimum = 1, Maximum = 500 }) { Owner = player, _Value = 100 };
        var mutation = new HeightenedSpeed { ParentObject = player, BaseLevel = 1 };
        var mutations = new Mutations { ParentObject = player, MutationList = { mutation } };
        player.AddPart(mutations, DoRegistration: false);
        var fixture = new Harmony("hallelujahjeff.qud.zh.rapid.advancement.fixture");
        void Prefix(Type type, string method, string hook)
            => fixture.Patch(AccessTools.DeclaredMethod(type, method), prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), hook)) {
                priority = Priority.First,
            });
        string Render(string zh, string original) => chinese ? zh + StatusMark : original;
        try
        {
            XRLCore.Core = core;
            Prefix(typeof(Popup), nameof(Popup.ShowYesNo), nameof(CaptureSheetQuestion));
            Prefix(typeof(Popup), nameof(Popup.PickOption), nameof(CaptureRapidChoice));
            Prefix(typeof(MutationsAPI), nameof(MutationsAPI.BuyRandomMutation), nameof(AcceptRapidPurchase));
            string term = GetMutationTermEvent.GetFor(player);
            string name = mutation.GetDisplayName();
            string clean = NativeParameterReplacers.StripRoundMarks(name);
            foreach (int advance in new[] { 1, 3 })
            {
                mutation.BaseLevel = 1;
                player.RemoveIntProperty("RapidLevel_" + mutation.Name);
                int before = mutation.Level;
                sheetAnswer = DialogResult.No;
                sheetQuestion = null;
                rapidChoice = default;
                rapidPurchase = default;
                Leveler.RapidAdvancement(advance, player);
                Check(sheetQuestion == Render("你的基因组活跃起来了！要在快速提升前花费 {{rules|4}} 点变异点数，购入一项变异吗？",
                    "Your genome enters an excited state! Would you like to spend {{rules|4}} mutation points to buy " + XRL.Language.Grammar.A(term) + " before rapidly mutating?"),
                    "The rapid advancement offer lost its cost or noun: " + sheetQuestion);
                Check(rapidChoice.Title == Render("选择一项要快速提升的身体变异。", "Choose a physical " + term + " to rapidly advance.")
                    && rapidChoice.Options.SequenceEqual(new[] { name + " ({{C|" + before + "}})" }), "The rapid picker changed original options: " + rapidChoice.Title);
                Check(lastPopup == Render("「" + clean + "」快速提升了 " + advance + " 级，达到 {{C|" + (before + advance) + "}} 级！",
                        "You have rapidly advanced " + name + " by " + XRL.Language.Grammar.Cardinal(advance) + " ranks to rank {{C|" + (before + advance) + "}}!")
                    && mutation.Level == before + advance && player.Stat("MP") == 4 && rapidPurchase.Cost == 0,
                    "The rapid advancement result lost levels, color or purchase cancellation: " + lastPopup);
            }
            mutations.MutationList.Clear();
            sheetAnswer = DialogResult.Yes;
            rapidChoice = default;
            Leveler.RapidAdvancement(1, player);
            Check(rapidPurchase == (4, false, term) && rapidChoice.Title == null
                && lastPopup == Render("你没有可以快速提升的身体变异！", "You have no physical " + XRL.Language.Grammar.Pluralize(term) + " to rapidly advance!"),
                "The rapid advancement no-candidate branch changed its prompt or purchase parameters: " + lastPopup);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            XRLCore.Core = priorCore;
        }
        Console.WriteLine("Rapid advancement: stock offer, picker and rank application, confirmed purchase arguments and no physical candidates.");
    }

    private static bool EmptyMutationPool(ref List<MutationEntry> __result)
    {
        __result = new List<MutationEntry>();
        return false;
    }

    private static bool FixtureMutationCount(string Name, int Default, ref int __result)
    {
        if (Name != "RandomBuyMutationCount")
            return true;
        __result = Default;
        return false;
    }

    private static void VerifyMutationWorkflow(bool chinese)
    {
        var method = AccessTools.Method(typeof(StatusScreen), nameof(StatusScreen.BuyRandomMutation));
        var ops = PatchProcessor.GetCurrentInstructions(method);
        foreach (var (type, target, count) in new[] {
            (typeof(MutationWorkflowPatch), "ShowResult", 2), (typeof(MutationWorkflowPatch), "Expand", 1),
            (typeof(MutationWorkflowPatch), "Record", 1), (typeof(MutationWorkflowText), "Choice", 1),
            (typeof(MutationWorkflowText), "Literal", 1),
        })
            Check(ops.Count(op => op.Calls(AccessTools.Method(type, target))) == count, "Missing native mutation purchase binding: " + target);

        void Expect(string raw, string zh, Func<string, string> display)
        {
            string actual = display(raw);
            Check(actual == (chinese ? zh + StatusMark : raw), "Wrong mutation display: " + actual + " for " + raw);
        }

        Expect("Choose a mutation.", "请选择一项变异。", MutationWorkflowText.Choice);
        Expect("Choose an echo.", "请选择一项echo。", MutationWorkflowText.Choice);
        Expect("{{G| + grow a new body part}}", "{{G| + 生长新的身体部位}}", MutationWorkflowText.Literal);
        Expect("You gain {{Y|尖刺}}!", "你获得了{{Y|尖刺}}！", MutationWorkflowText.Result);
        Expect("You have all available mutations.", "你已获得所有可选的变异。", MutationWorkflowText.Result);
        Expect("You have all available 变异s.", "你已获得所有可选的变异。", MutationWorkflowText.Result);
        Expect("<description>", "〈暂无变异简介〉", MutationWorkflowText.Fallback);
        Expect("<Does level 7 stuff>", "〈暂无 7 级的变异说明〉", MutationWorkflowText.Fallback);
        Expect("You have increased {{Y|尖刺's}} base rank to {{C|4}}!", "「{{Y|尖刺}}」的基础等级已提升至 {{C|4}}！", MutationWorkflowText.Detail);
        Expect("{{C|You do not have enough mutation points to increase that mutation's rank.}}",
            "{{C|变异点不足，无法提升这项变异的等级。}}", MutationWorkflowText.Detail);
        Expect("{{C|You may not advance this {{C|星纹's}} rank yet.}}",
            "{{C|目前还无法提升这项{{C|星纹}}的等级。}}", MutationWorkflowText.Detail);
        foreach (var (color, raw, expected) in new[] {
            ("C", "* This mutation's base rank is 1.", "* 这项变异的基础等级为 1。"),
            ("C", "* You do not possess this mutation inherently, and so you cannot advance its rank.", "* 这项变异并非天生拥有，无法主动提升等级。"),
            ("G", "+ This mutation's rank is increased by 2 due to your high Ego.", "+ 你的自我较高，这项变异的等级提高 2 级。"),
            ("R", "- This mutation's rank is decreased by 2 due to your low Ego.", "- 你的自我较低，这项变异的等级降低 2 级。"),
            ("G", "+ All your mutations' ranks are increased by 2.", "+ 你的所有变异等级提高 2 级。"),
            ("R", "- All your mutations' ranks are decreased by 2.", "- 你的所有变异等级降低 2 级。"),
            ("G", "+ All your {{M|心灵变异}} mutations' ranks are increased by 3.", "+ 你的所有{{M|心灵变异}}的等级提高 3 级。"),
            ("R", "- All your {{M|心灵变异}} mutations' ranks are decreased by 3.", "- 你的所有{{M|心灵变异}}的等级降低 3 级。"),
            ("G", "+ This mutation's rank is increased by 1 due to your high adrenaline.", "+ 你的肾上腺素水平较高，这项变异的等级提高 1 级。"),
            ("G", "+ This mutation's rank is increased by 3 due to being rapidly advanced 1 time.", "+ 这项变异经过 1 次快速提升，等级提高 3 级。"),
            ("G", "+ This mutation's rank is increased by 6 due to being rapidly advanced 2 times.", "+ 这项变异经过 2 次快速提升，等级提高 6 级。"),
            ("G", "+ This mutation's rank is increased by 1 due to a metabolizing effect.", "+ 受消化效果影响，这项变异的等级调整 1 级。"),
            ("G", "+ This mutation's rank is increased by 2 due to a tonic effect.", "+ 受药剂效果影响，这项变异的等级调整 2 级。"),
            ("G", "+ This mutation's rank is increased by 5 due to your equipped item, {{Y|黄铜手镯}}.", "+ 受装备{{Y|黄铜手镯}}影响，这项变异的等级调整 5 级。"),
            ("G", "+ This mutation's rank is increased by 1 due to {{Y|阿戈尔戈特's}} chord.", "+ 受{{Y|阿戈尔戈特}}的弦音影响，这项变异的等级调整 1 级。"),
            ("R", "+ This mutation's rank is increased by 2 due to your {{R|创伤}}.", "- 受{{R|创伤}}影响，这项变异的等级调整 -2 级。"),
            ("G", "+ Mutation ranks cannot be reduced below 1.", "+ 变异等级最低为 1。"),
            ("R", "- This mutation's rank is capped at 3 due to your level.", "- 受角色等级限制，这项变异的等级最高为 3。"),
        })
            Expect(raw, expected, value => MutationWorkflowText.Reason(color, value));

        Expect("Your genome destabilized and you gained the {{Y|尖刺}} mutation.",
            "你的基因组失稳，获得了「{{Y|尖刺}}」这项变异。", value => MutationWorkflowText.RenderAccomplishment(value, "mutation"));
        const string mural = "<spice.commonPhrases.oneStarryNight.!random.capitalize>, =name= manifested a latent power inside them and joined the divine ranks of {{Y|猫人}}.";
        Expect(mural, "<spice.nativeTemplateReview.commonPhrases.oneStarryNight.!random.capitalize>，=name=激发了潜藏在自己体内的力量，跻身{{Y|猫人}}的神圣行列。", MutationWorkflowText.RenderMural);
        foreach (var (place, direction) in new[] { ("under the salt sun", "在盐日下漫游"), ("around {{Y|盐沙漠}}", "在{{Y|盐沙漠}}一带漫游") })
        {
            const string quality = "<spice.elements.glass.quality.!random>";
            string raw = $"While wandering {place}, =name= stumbled upon a clan of {{{{Y|猫人}}}}. Because of Yal's {quality}, they accepted them into their fold and taught them their secrets.";
            string actual = MutationWorkflowText.RenderGospel(raw);
            Check(chinese ? actual.StartsWith(direction + "时，=name=撞见一个由{{Y|猫人}}组成的部族。", StringComparison.Ordinal)
                    && actual.Contains("quality.!random>") && actual.EndsWith(StatusMark, StringComparison.Ordinal)
                    && !actual.Contains("Yal") && !actual.Contains("=quality")
                : actual == raw, "Mutation gospel lost the original history substitutions: " + actual);
        }

        var player = new GameObject();
        GC.SuppressFinalize(player);
        player.SetStringProperty("Genotype", "Mutated Human");
        player.Statistics["MP"] = new Statistic(new StatisticBlueprint { Name = "MP", Minimum = 0, Maximum = 20 }) { Owner = player, _Value = 2 };
        player.Statistics["Level"] = new Statistic(new StatisticBlueprint { Name = "Level", Minimum = 1, Maximum = 50 }) { Owner = player, _Value = 12 };
        player.Statistics["Speed"] = new Statistic(new StatisticBlueprint { Name = "Speed", Minimum = 1, Maximum = 500 }) { Owner = player, _Value = 100 };
        var mutation = new HeightenedSpeed { ParentObject = player, BaseLevel = 1 };
        player.AddPart(new Mutations());
        var unlisted = new BaseMutation { ParentObject = player };
        AccessTools.Field(typeof(BaseMutation), "_Entry").SetValue(unlisted, new MutationEntry { Name = "Nonexistent fixture mutation" });
        Check(unlisted.GetDescription() == (chinese ? "〈暂无变异简介〉" + StatusMark : "<description>") &&
            unlisted.GetLevelText(7) == (chinese ? "〈暂无 7 级的变异说明〉" + StatusMark : "<Does level 7 stuff>"),
            "The stock fallback methods did not return their localized descriptions.");
        var harmony = new Harmony("hallelujahjeff.qud.zh.mutation.workflow.fixture");
        var popup = AccessTools.Method(typeof(Popup), nameof(Popup.ShowYesNo));
        var hook = AccessTools.Method(typeof(QuestPreviewProbe), nameof(CaptureSheetQuestion));
        harmony.Patch(popup, prefix: new HarmonyMethod(hook) { priority = Priority.First });
        var getPool = AccessTools.Method(typeof(Mutations), nameof(Mutations.GetMutatePool), new[] { typeof(Predicate<MutationEntry>), typeof(bool) });
        var exhausted = AccessTools.Method(typeof(QuestPreviewProbe), nameof(EmptyMutationPool));
        harmony.Patch(getPool, prefix: new HarmonyMethod(exhausted));
        var getCount = AccessTools.Method(typeof(GlobalConfig), nameof(GlobalConfig.GetIntSetting));
        var countFixture = AccessTools.Method(typeof(QuestPreviewProbe), nameof(FixtureMutationCount));
        harmony.Patch(getCount, prefix: new HarmonyMethod(countFixture));
        var genotypes = GenotypeFactory.GenotypesByName;
        bool insertedGenotype = genotypes.TryAdd("Mutated Human", new GenotypeEntry { Name = "Mutated Human", IsMutant = true });
        try
        {
            sheetQuestion = null;
            sheetAnswer = DialogResult.No;
            StatusScreen.ShowMutationPopup(player, mutation);
            Check(sheetQuestion != null && mutation.BaseLevel == 1 && player.Stat("MP") == 2, "Preview or cancel modified mutation rank or MP.");
            string name = mutation.GetDisplayName();
            Check(chinese ? sheetQuestion.Contains("{{w|当前等级}}：") && sheetQuestion.Contains("{{w|下一级}}：")
                    && sheetQuestion.Contains("这项变异的基础等级为 1。") && sheetQuestion.Contains("「" + name + "」")
                    && sheetQuestion.EndsWith("要提升这项变异吗？" + StatusMark, StringComparison.Ordinal)
                : sheetQuestion.Contains("{{w|This rank}}:") && sheetQuestion.Contains("{{w|Next rank}}:")
                    && sheetQuestion.Contains("This mutation's base rank is 1.") && sheetQuestion.Contains(name + "'s rank by 1."),
                "Original mutation popup lost labels, rank, prompt, or color: " + sheetQuestion);
            sheetAnswer = DialogResult.Yes;
            StatusScreen.ShowMutationPopup(player, mutation);
            Check(mutation.BaseLevel == 2 && player.Stat("MP") == 1
                && lastPopup.StartsWith(chinese ? "「" + name + "」的基础等级已提升至 {{C|2}}！" + StatusMark
                    : "You have increased " + XRL.Language.Grammar.MakePossessive(name) + " base rank to {{C|2}}!", StringComparison.Ordinal),
                "Raising a rank did not use exactly one MP or show the correct result: " + lastPopup);
            player.Statistics["MP"]._Value = 0;
            StatusScreen.ShowMutationPopup(player, mutation);
            Check(lastPopup.EndsWith(chinese ? "{{C|变异点不足，无法提升这项变异的等级。}}" + StatusMark
                : "{{C|You do not have enough mutation points to increase that mutation's rank.}}", StringComparison.Ordinal),
                "The stock mutation popup lost the insufficient-points branch: " + lastPopup);
            mutation.BaseLevel = mutation.GetMaxLevel();
            StatusScreen.ShowMutationPopup(player, mutation);
            Check(lastPopup.EndsWith(chinese ? "{{C|目前还无法提升这项变异的等级。}}" + StatusMark
                : "{{C|You may not advance this mutation's rank yet.}}", StringComparison.Ordinal),
                "The stock mutation popup lost the cap branch: " + lastPopup);
            const int seed = 386733;
            const string channel = "RandomSeed:RandomMutationBuy";
            player.SetIntProperty(channel, seed);
            Check(!StatusScreen.BuyRandomMutation(player) && player.GetIntProperty(channel) == new Random(seed).Next()
                && lastPopup == (chinese ? "你已获得所有可选的变异。" + StatusMark : "You have all available mutations."),
                "The exhausted mutation pool changed the stock return, seed, or popup: " + lastPopup);
        }
        finally
        {
            harmony.Unpatch(popup, hook);
            harmony.Unpatch(getPool, exhausted);
            harmony.Unpatch(getCount, countFixture);
            if (insertedGenotype)
                genotypes.Remove("Mutated Human");
        }
        System.Console.WriteLine("Mutation workflow: " + (chinese ? "zh" : "en") + " stock popup branches and point consumption, picker and record bindings, rank sources and history substitutions passed.");
    }
}
