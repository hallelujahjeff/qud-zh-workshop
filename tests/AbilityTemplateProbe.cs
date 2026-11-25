using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Xml.Linq;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using XRL;
using XRL.Blueprints;
using XRL.Core;
using XRL.Templates;
using XRL.UI;
using XRL.World;
using XRL.World.Conversations;
using XRL.World.Conversations.Parts;
using XRL.World.Parts;
using XRL.World.Skills;
using XRL.World.Text.Delegates;

internal static partial class QuestPreviewProbe
{
    private static void VerifyNativeAbilityTemplates(bool chinese, string catalog, string stock, string workshop, string auditPath)
    {
        string overlay = Path.Combine(Path.GetDirectoryName(catalog), "ActivatedAbilities.QudZh.zh.xml");
        if (!File.Exists(overlay))
            return;
        var roots = (Dictionary<string, List<DataFile>>)AccessTools.Field(typeof(DataManager), "XMLFilesByRoot").GetValue(null);
        var cache = AccessTools.Method(typeof(DataManager), "CacheFile");
        var sort = AccessTools.Method(typeof(DataManager), "SortXMLRoots");
        ModInfo Mod(string id, int order)
        {
            var mod = (ModInfo)FormatterServices.GetUninitializedObject(typeof(ModInfo));
            mod.ID = id;
            mod.Manifest = new ModManifest();
            mod.LoadOrder = order;
            return mod;
        }
        var languagePack = Mod("sebastianwei_qudcn", 1);
        var preview = Mod("hallelujahjeff_qud_zh_harmony_preview", 2);
        VerifySkillDescriptions(chinese, stock, workshop, Path.GetDirectoryName(overlay), auditPath, languagePack, preview);
        void Load(bool includePreview)
        {
            roots.Remove("activatedabilities");
            cache.Invoke(null, new object[] { Path.Combine(stock, "ActivatedAbilities.xml"), null });
            if (chinese)
                cache.Invoke(null, new object[] { Path.Combine(workshop, "ActivatedAbilities.xml"), languagePack });
            if (includePreview)
                cache.Invoke(null, new object[] { overlay, preview });
            sort.Invoke(null, null);
            var files = roots["activatedabilities"];
            Check(files.Any(file => file.Mod == preview) == (chinese && includePreview), "Native ability XML has the wrong language gate.");
            if (includePreview && chinese)
                Check(files.Last().Mod == preview, "Native ability XML loaded before the language pack.");
            ActivatedAbilities.XmlData.DataByCommand.Clear();
            TemplateFactory.Repository.Clear();
            ActivatedAbilities.XmlData.Init();
        }

        string Metadata(ActivatedAbilities.XmlData.Data data)
        {
            var tags = (data.Tags ?? new Dictionary<string, string>()).OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => pair.Key + "=" + pair.Value);
            var tiles = data.UITiles.OrderBy(pair => pair.Key).Select(pair =>
                $"{pair.Key}:{pair.Value.Tile}:{pair.Value.ColorString}:{pair.Value.DetailColor}");
            return string.Join("\t", tags.Concat(tiles));
        }
        var rows = XElement.Load(overlay).Elements("ability").ToArray();
        var fixedRows = rows.Where(row => row.Element("description").Elements()
            .All(child => (child.Name == "p" || child.Name == "br") && !child.HasElements && !child.HasAttributes)).ToArray();
        Load(false);
        var original = ActivatedAbilities.XmlData.DataByCommand.ToDictionary(pair => pair.Key, pair => Metadata(pair.Value));
        var fixedOriginal = fixedRows.ToDictionary(row => (string)row.Attribute("Command"),
            row => Template.Get("ActivatedAbility", (string)row.Attribute("Command")).Build((StatCollector)null));
        var beforeRunning = Template.Get("ActivatedAbility", "CommandToggleRunning").Build(RunningTemplateValues(), "ability CommandToggleRunning");
        static void StasisValues(StatCollector stats)
        {
            stats.Set("Duration", 11);
            stats.Set("Coverage", 3);
            stats.Set("Cooldown", 7);
        }
        var stasisCommands = new[] { "CommandStasisEntangler", "ProjectStasisField" };
        var beforeStasis = stasisCommands.ToDictionary(command => command,
            command => Template.Get("ActivatedAbility", command).Build(StasisValues, "ability " + command));
        Load(true);
        var commands = ActivatedAbilities.XmlData.DataByCommand;
        Check(rows.Length == 153 && commands.Count == 188 && TemplateFactory.Repository.Count == 186
            && commands.Keys.SequenceEqual(original.Keys) && commands.All(pair => Metadata(pair.Value) == original[pair.Key]),
            "Native ability XML changed a command, tag, tile or load order.");
        var audit = new List<string> { "Path,Command,Display" };
        void Record(string path, string command, string display)
            => audit.Add(string.Join(",", new[] { path, command, display }.Select(value => "\"" + value.Replace("\"", "\"\"") + "\"")));
        foreach (var row in rows)
        {
            string command = (string)row.Attribute("Command");
            Check(Template.TryGet("ActivatedAbility", command, out var loaded) && loaded.Nodes.Count > 0,
                "A reviewed native ability template is absent: " + command);
            if (!fixedOriginal.TryGetValue(command, out string english))
            {
                Record("structure loaded", command, loaded.ID);
                continue;
            }
            string actual = loaded.Build((StatCollector)null);
            string zh = string.Concat(row.Element("description").Elements().Select(node => node.Value + "\n"));
            Check(actual == (chinese ? zh : english), "A fixed native ability did not render exactly: " + command);
            Record("fixed rendered", command, actual);
        }
        foreach (string command in stasisCommands)
        {
            string text = Template.Get("ActivatedAbility", command).Build(StasisValues, "ability " + command);
            Check(chinese ? text.Contains("停滞力场") && !text.Contains("静滞力场") && text.Contains(StatusMark)
                    && text.Contains("11") && text.Contains("7") && (command != "ProjectStasisField" || text.Contains("3"))
                : text == beforeStasis[command], "The stasis ability changed a number, term or fallback: " + text);
            Record("stasis rendered", command, text);
        }
        var actor = Blank<GameObject>();
        GC.SuppressFinalize(actor);
        actor.Abilities = new ActivatedAbilities { _ParentObject = actor };
        Guid telepathy = actor.Abilities.AddAbility("Fixture Telepathy", "FixtureTelepathy", "Skills",
            CommandForDescription: "CommandTelepathy", Silent: true);
        var newAbility = actor.GetActivatedAbility(telepathy);
        Check(newAbility.Description == Template.Get("ActivatedAbility", "CommandTelepathy").Build((StatCollector)null)
            && newAbility.Command == "FixtureTelepathy" && newAbility.CommandForDescription == "CommandTelepathy",
            "New ability registration did not select the independent description command.");
        Guid custom = actor.Abilities.AddAbility("Fixture override", "FixtureOverride", "Skills",
            Description: "author's description", CommandForDescription: "CommandTelepathy", Silent: true);
        Check(actor.GetActivatedAbility(custom).Description == "author's description", "A native template overwrote explicit text at registration.");

        Guid runId = actor.Abilities.AddAbility("Fixture charge", "FixtureRunOver", "Maneuvers", Description: "initial",
            IsAttack: true, CommandForDescription: "CommandRunOver", Silent: true);
        var run = new RunOver { KnockdownSaveStat = "Strength / Agility", KnockdownSaveTarget = 17, DazeSaveTarget = 28 };
        StatCollector collected = null;
        Check(actor.DescribeActivatedAbility(runId, stats =>
        {
            collected = stats;
            run.CollectStats(stats);
        }), "The original ability update did not write its structured description.");
        var ability = actor.GetActivatedAbility(runId);
        Check(ability.IsAttack && ability.Command == "FixtureRunOver" && ability.CommandCooldown.Command == "FixtureRunOver"
            && collected.Get("Knockdown") == "Strength / Agility 17" && collected.Get("Daze") == "Toughness 28",
            "Native text assembly modified the ability state or original save values.");
        string charge = ability.Description;
        Check(charge.Contains(chinese ? "力量／敏捷 17" : "Strength / Agility 17")
            && charge.Contains(chinese ? "体质 28" : "Toughness 28") && charge.Contains("40-60"),
            "Native charge details changed a save or damage range: " + charge);
        Record("original producer", "CommandRunOver", charge);
        Check(actor.DescribeActivatedAbility(runId, collected) && ability.Description == charge,
            "Refreshing from the collected stats changed the original template and format.");
        string running = Template.Get("ActivatedAbility", "CommandToggleRunning").Build(RunningTemplateValues(), "ability CommandToggleRunning");
        Check(chinese ? running.Contains("150") && !running.Contains("Multiplier") : running == beforeRunning,
            "The movement multiplier lost its non-default branch: " + running);
        Record("movement branch", "CommandToggleRunning", running);
        VerifyAbilityTemplateBindings(chinese, Record);
        File.WriteAllLines(auditPath, audit);
        System.Console.WriteLine($"Native abilities: {rows.Length} changed descriptions, {fixedRows.Length} fixed renders, "
            + "188 stable commands, registered and refreshed descriptions, numeric and optional bindings passed.");
    }

    private static void VerifySkillDescriptions(bool chinese, string stock, string workshop, string previewDirectory,
        string auditPath, ModInfo languagePack, ModInfo preview)
    {
        string overlay = Path.Combine(previewDirectory, "Skills.QudZh.zh.xml");
        if (!File.Exists(overlay))
            return;

        var data = AccessTools.Field(typeof(DataManager), "XMLFilesByRoot");
        var roots = (Dictionary<string, List<DataFile>>)data.GetValue(null);
        roots.TryGetValue("skills", out var previous);
        var cache = AccessTools.Method(typeof(DataManager), "CacheFile");
        var sort = AccessTools.Method(typeof(DataManager), "SortXMLRoots");
        var load = AccessTools.Method(typeof(SkillFactory), "LoadSkills");

        SkillFactory Load(bool applyWorkshop, bool applyPreview)
        {
            roots.Remove("skills");
            cache.Invoke(null, new object[] { Path.Combine(stock, "Skills.xml"), null });
            if (chinese && applyWorkshop)
                cache.Invoke(null, new object[] { Path.Combine(workshop, "Skills.xml"), languagePack });
            if (applyPreview)
                cache.Invoke(null, new object[] { overlay, preview });
            sort.Invoke(null, null);
            var files = roots["skills"];
            Check(files.Any(file => file.Mod == preview) == (chinese && applyPreview)
                && (!chinese || !applyWorkshop || files[1].Mod == languagePack)
                && (!chinese || !applyPreview || files.Last().Mod == preview),
                "The skill descriptions were indexed for the wrong language or loaded out of order.");
            var factory = (SkillFactory)Activator.CreateInstance(typeof(SkillFactory), nonPublic: true);
            load.Invoke(factory, null);
            return factory;
        }

        try
        {
            var original = Load(false, false);
            var inherited = Load(true, false);
            var applied = Load(true, true);
            var rows = XElement.Load(overlay).Elements("skill").SelectMany(skill => skill.Elements("power")
                .Select(power => (Skill: (string)skill.Attribute("Name"), Power: (string)power.Attribute("Name"), Node: power)))
                .ToDictionary(row => (row.Skill, row.Power), row => (string)row.Node.Attribute("Description"));
            Check(rows.Count == 11 && rows.Values.All(value => value.EndsWith(StatusMark, StringComparison.Ordinal)),
                "The reviewed XML did not index all 11 marked descriptions.");
            Check(original.SkillList.Keys.SequenceEqual(applied.SkillList.Keys)
                && original.SkillByClass.Keys.SequenceEqual(applied.SkillByClass.Keys)
                && original.PowersByClass.Keys.SequenceEqual(applied.PowersByClass.Keys),
                "The skill overlay changed the original class indexes or ordering.");

            var audit = new List<string> { "Skill,Power,Class,Inherited,Display" };
            string CSV(params string[] fields) => string.Join(",", fields.Select(field => "\"" + field.Replace("\"", "\"\"") + "\""));
            foreach (var pair in applied.SkillList)
            {
                var initial = original.GetSkill(pair.Key);
                var baseLanguage = inherited.GetSkill(pair.Key);
                var skill = pair.Value;
                Check(skill.Class == initial.Class && skill.Cost == initial.Cost && skill.Attribute == initial.Attribute
                    && skill.Description == baseLanguage.Description && skill.GetDisplayName() == baseLanguage.GetDisplayName()
                    && skill.PowerList.Select(item => item.Name).SequenceEqual(initial.PowerList.Select(item => item.Name)),
                    "The skill overlay changed a group, cost, label or power order: " + skill.Name);
                foreach (var power in skill.PowerList)
                {
                    var first = initial.Powers[power.Name];
                    var before = baseLanguage.Powers[power.Name];
                    Check(power.Class == first.Class && power.Cost == first.Cost && power.Attribute == first.Attribute
                        && power.Minimum == first.Minimum && power.Requires == first.Requires && power.Exclusion == first.Exclusion
                        && power.Hidden == first.Hidden && power.ExcludeFromPool == first.ExcludeFromPool && power.ParentSkill == skill
                        && power.GetDisplayName() == before.GetDisplayName(),
                        "The skill overlay changed a power's class, label or learning requirements: " + power.Name);
                    if (!rows.TryGetValue((skill.Name, power.Name), out string review))
                    {
                        Check(power.Description == before.Description, "The skill overlay changed an unrelated description: " + power.Name);
                        continue;
                    }
                    string actual = power.GetFormattedDescription();
                    Check(chinese ? actual == review && power.Description == review && review != before.Description
                        : actual == first.GetFormattedDescription() && power.Description == first.Description,
                        "The actual formatted description did not use the reviewed text or stock fallback: " + power.Name + " / " + actual);
                    audit.Add(CSV(skill.Name, power.Name, power.Class, before.Description, actual));
                }
            }
            Check(audit.Count == 12, "The original loader did not reach every reviewed skill description.");
            string language = chinese ? "zh" : "en";
            File.WriteAllLines(Path.Combine(Path.GetDirectoryName(auditPath), "harmony-skill-descriptions-" + language + ".csv"), audit);
            System.Console.WriteLine("Native skill descriptions: 11 rendered powers, unchanged cost, prerequisites and ordering in " + language + ".");
            VerifyClassicSkillDisplay(chinese, workshop);
        }
        finally
        {
            if (previous == null)
                roots.Remove("skills");
            else
                roots["skills"] = previous;
        }
    }

    private static string skillPurchaseQuestion;

    private static bool DeclineSkillPurchase(string Message, ref DialogResult __result)
    {
        skillPurchaseQuestion = Message;
        __result = DialogResult.No;
        return false;
    }

    private static void VerifyClassicSkillDisplay(bool chinese, string workshop)
    {
        var host = typeof(ClassicSkillDisplayPatch);
        int Count(System.Reflection.MethodBase method, string adapter) => PatchProcessor.GetCurrentInstructions(method)
            .Count(op => op.Calls(AccessTools.DeclaredMethod(host, adapter)));
        var show = AccessTools.DeclaredMethod(typeof(SkillsAndPowersScreen), nameof(SkillsAndPowersScreen.Show));
        var select = AccessTools.DeclaredMethod(typeof(SkillsAndPowersScreen), nameof(SkillsAndPowersScreen.SelectNode));
        var factory = AccessTools.DeclaredPropertyGetter(typeof(SkillFactory), nameof(SkillFactory.Factory));
        var learn = AccessTools.DeclaredMethod(typeof(WaterRitualLearnSkill), nameof(WaterRitualLearnSkill.HandleEvent),
            new[] { typeof(EnteredElementEvent) });
        Check(Count(show, "Price") == 4 && Count(show, "RequirementName") == 4 && Count(select, "Purchase") == 1
            && Count(factory, "Label") == 1 && Count(learn, "Label") == 1,
            "A skill price, requirement, purchase or label did not bind to the stock display.");
        foreach (string amountColor in new[] { "C", "R" })
        foreach (string nameColor in new[] { "W", "w" })
        {
            var parts = new[] { "[{{" + amountColor + "|", "75", "}}sp] {{" + nameColor + "|", chinese ? "斧" : "Axe", "}}" };
            string expected = chinese ? "[{{" + amountColor + "|75}} 点] {{" + nameColor + "|斧}}" : string.Concat(parts);
            Check(ClassicSkillDisplayPatch.Price(parts) == expected, "The skill row lost its price, skill or original availability colors.");
        }
        var skillEntry = new SkillEntry { Class = "Axe", Name = "Axe", BaseDisplayName = "斧", Cost = 75 };
        var mutation = new MutationEntry { Name = "Wings", BaseDisplayName = "翼" };
        Check(ClassicSkillDisplayPatch.RequirementName(skillEntry) == (chinese ? "斧" : "Axe")
            && ClassicSkillDisplayPatch.RequirementName(mutation) == (chinese ? "翼" : "Wings")
            && skillEntry.Name == "Axe" && mutation.Name == "Wings", "A requirement lost its display name or identity.");
        Check(ClassicSkillDisplayPatch.Label("Loading Skills.xml") == (chinese ? "正在加载技能数据" + StatusMark : "Loading Skills.xml"),
            "The localized loading caption was not scoped.");

        var oldCore = XRLCore.Core;
        var core = Blank<XRLCore>();
        var actor = new GameObject();
        GC.SuppressFinalize(actor);
        var points = new Statistic(new StatisticBlueprint { Name = "SP", Minimum = 0, Maximum = 1000 })
            { Name = "SP", Owner = actor, _Value = 150 };
        actor.Statistics["SP"] = points;
        core.Game = Blank<XRLGame>();
        core.Game.BooleanGameState = new Dictionary<string, bool>();
        core.Game.Player = new GamePlayer { _Body = actor };
        var fixture = new Harmony("qud.zh.skill-purchase-fixture");
        try
        {
            XRLCore.Core = core;
            fixture.Patch(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowYesNo)),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(DeclineSkillPurchase)));
            WithWorkshopStatusStrings(chinese, workshop, () =>
            {
                var node = new SPNode(skillEntry, null, false, null);
                SkillsAndPowersScreen.SelectNode(node, actor);
                Check(skillPurchaseQuestion == (chinese ? "要花费 {{C|75}} 点技能点学习「斧」吗？" + StatusMark
                    : "Are you sure you want to buy Axe for {{C|75}} sp?") && !actor.HasSkill("Axe") && actor.Stat("SP") == 150,
                    "Declining the skill purchase changed the display, identity or charged points: " + skillPurchaseQuestion);
                actor.AddPart(new XRL.World.Parts.Skill.Axe { ParentObject = actor }, DoRegistration: false);
                var power = new PowerEntry { Class = "Axe_Cleave", Name = "Cleave", BaseDisplayName = "劈裂", Cost = 25, ParentSkill = skillEntry };
                SkillsAndPowersScreen.SelectNode(new SPNode(null, power, false, node), actor);
                Check(skillPurchaseQuestion == (chinese ? "要花费 {{C|25}} 点技能点学习「劈裂」吗？" + StatusMark
                    : "Are you sure you want to buy Cleave for {{C|25}} sp?") && !actor.HasSkill("Axe_Cleave") && actor.Stat("SP") == 150,
                    "Declining the power purchase changed the display, identity or charged points: " + skillPurchaseQuestion);
                lastPopup = null;
                var ritual = new WaterRitualLearnSkill { Points = 151 };
                Check(!ritual.HandleEvent((EnteredElementEvent)null) && actor.Stat("SP") == 150
                    && lastPopup == (chinese ? "你的技能点不足。" + StatusMark : "You don't have enough skill points."),
                    "The insufficient-points ritual changed its original refusal: " + lastPopup);
            });
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            XRLCore.Core = oldCore;
            skillPurchaseQuestion = null;
        }
        System.Console.WriteLine("Classic skill display: four prices, prerequisite names, both purchase paths, ritual and loading passed in "
            + (chinese ? "zh" : "en") + ".");
    }

    private static Action<StatCollector> RunningTemplateValues() => stats =>
    {
        stats.Set("PowerSkate", false);
        stats.Set("Multipler", 150);
        stats.Set("Duration", 5);
        stats.Set("DV", 0);
        stats.Set("MissileAccuracy", "Pistol");
        stats.Set("Cooldown", 12);
    };

    private static void VerifyAbilityTemplateBindings(bool chinese, Action<string, string, string> record)
    {
        void Render(string mode, string key, string value, string unit, string expected, int sign = 0)
        {
            var collector = new StatCollector { mode = mode };
            collector.Set(key, value, changedState: sign);
            var context = new VariableContext();
            XMLTemplateReplacers.Value(context, collector, key, unit, false);
            string shown = context.Value.ToString();
            Check(shown == expected && collector.Get(key) == value, "A rendered binding changed its state, color or unit: " + shown);
            record("native value", mode + "/" + key, shown);
        }
        Render("ability CommandTinkerTurret", "TurretName", "random turret", "", chinese ? "随机型号炮塔" : "random turret");
        Render("ability CommandTinkerTurret", "TurretName", "Custom launcher turret", "",
            chinese ? "Custom launcher炮塔" : "Custom launcher turret");
        Render("ability CommandTinkerTurret", "TurretName", "Stored", "", "Stored");
        Render("ability CommandShieldSlam", "Damage", "2d2+shield AV", "",
            chinese ? "{{G|2d2+盾牌护甲值}}" : "{{G|2d2+shield AV}}", 1);
        Render("ability CommandShieldSlam", "KnockdownSave", "Strength 22", "",
            chinese ? "{{R|力量 22}}" : "{{R|Strength 22}}", -1);
        Render("ability CommandRunOver", "Daze", "Custom ability 12", "", "Custom ability 12");
        Render("ability CommandRunOver", "Daze", "Strength / MA 12", "",
            chinese ? "力量／精神护甲 12〔第2轮〕" : "Strength / MA 12");
        Render("other template", "TurretName", "random turret", "", "random turret");
        Render("ability CommandToggleNocturnalApex", "Cooldown", "once per night", "", chinese ? "每晚一次" : "once per night");
        if (chinese)
            Render("ability CommandToggleNocturnalApex", "Cooldown", "once per night", "回合", "每晚一次");
        Render("effect details", "Duration", "7-9 rounds", "", chinese ? "7–9 回合" : "7-9 rounds");
        Render("mutation leveltext", "KnockdownChance", "Strength / Agility vs. character level", "",
            chinese ? "目标用力量或敏捷中较高的一项进行豁免，难度等于你的等级" : "Strength / Agility vs. character level");

        var values = new StatCollector { postfix = "prefix" };
        Check(values.AddChangePostfix("Damage", 1, 2, "high strength") == 1
            && values.AddPercentChangePostfix("Cooldown", -15, "{{C|装置}}") == -1
            && values.AddChangePostfix("Knockdown save", 6, 6, "") == 1
            && values.AddChangePostfix("Damage", 0, "high strength") == 0,
            "An explanation changed a numerical return value.");
        string expected = chinese ? "prefix\n受力量较高影响，伤害提高 1-2。\n受{{C|装置}}影响，冷却时间降低 15%。\n击倒豁免提高 6。"
            : "prefix\nDamage increased by 1-2 due to high strength.\nCooldown reduced by 15% due to {{C|装置}}.\nKnockdown save increased by 6 due to .";
        Check(values.postfix == expected, "A stat explanation changed its reason, range, percentage or order: " + values.postfix);
        record("stat change explanation", "Damage/Cooldown/Knockdown", values.postfix);
    }
}
