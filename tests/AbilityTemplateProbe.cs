using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Xml.Linq;
using ConsoleLib.Console;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using XRL;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Core;
using XRL.World.Text;
using XRL.Templates;
using XRL.UI;
using XRL.World;
using XRL.World.Conversations;
using XRL.World.Conversations.Parts;
using XRL.World.Effects;
using XRL.World.Parts;
using XRL.World.Parts.Mutation;
using XRL.World.Parts.Skill;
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
        var stingerProperties = AccessTools.DeclaredField(typeof(Stinger), "_StingerProperties");
        foreach (var (properties, key, adjective, abilityZh, abilityEn) in new (IStingerProperties, string, string, string, string)[]
        {
            (new StingerPoisonProperties(), "poisonous", "有毒", "毒液使对手中毒", "Venom poisons opponents"),
            (new StingerParalysisProperties(), "paralyzing", "麻痹", "毒液使对手麻痹", "Venom paralyzes opponents"),
            (new StingerConfusionProperties(), "confusing", "致幻", "毒液使对手陷入混乱", "Venom confuses opponents"),
        })
        {
            var stinger = new Stinger { ParentObject = actor };
            stingerProperties.SetValue(stinger, properties);
            var stats = new StatCollector { mode = "ability CommandSting" };
            stinger.CollectStats(stats, 3);
            string description = Template.Get("ActivatedAbility", "CommandSting").Build(stats);
            var display = new VariableContext();
            XMLTemplateReplacers.Value(display, stats, "VenomType", "", false);
            Check(stats.Get("VenomType") == key && display.Value.ToString() == (chinese ? adjective : key)
                && description.Contains(chinese ? abilityZh : abilityEn, StringComparison.Ordinal)
                && (!chinese || description.Contains("回合", StringComparison.Ordinal)
                    && !description.Contains("回合s", StringComparison.Ordinal)),
                "The archived stinger description lost the stock branch key, display word, or matching effect: " + description);
            Record("stinger archived stat", key, description);
        }
        Console.WriteLine("Archived stinger venom values: original three case keys, separate Chinese presentation and native effect text.");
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
        System.Console.WriteLine("Run Over stats: original ability creation and refresh, both translated saves and native damage range.");
        string running = Template.Get("ActivatedAbility", "CommandToggleRunning").Build(RunningTemplateValues(), "ability CommandToggleRunning");
        Check(chinese ? running.Contains("150") && !running.Contains("Multiplier") : running == beforeRunning,
            "The movement multiplier lost its non-default branch: " + running);
        Record("movement branch", "CommandToggleRunning", running);
        VerifyMovementAbilityModifiers(chinese, Record);
        VerifyAbilityTemplateBindings(chinese, Record);
        string bundled = Path.Combine(Path.GetDirectoryName(overlay), "QudZhBase.Strings.zh.xml");
        if (File.Exists(bundled))
            WithProbeStringLayer(chinese, () => new[] { bundled },
                () => VerifySunderAbilityRange(chinese, actor, Path.GetDirectoryName(auditPath)), preview, standaloneOnly: true);
        File.WriteAllLines(auditPath, audit);
        System.Console.WriteLine($"Native abilities: {rows.Length} changed descriptions, {fixedRows.Length} fixed renders, "
            + "188 stable commands, registered and refreshed descriptions, numeric and optional bindings passed.");
    }

    private static void VerifyMovementAbilityModifiers(bool chinese, Action<string, string, string> record)
    {
        var actor = new GameObject();
        GC.SuppressFinalize(actor);
        actor.AddPart(new ActivatedAbilities { _ParentObject = actor }, DoRegistration: false);
        var flight = actor.Abilities.AddAbility("Flight", "FixtureFly", "Skills", Silent: true);
        var wings = new Wings { ParentObject = actor, FlightActivatedAbilityID = flight, appliedJumpBonus = 1, appliedChargeBonus = 2 };
        actor.AddPart(wings, DoRegistration: false);
        actor.SetIntProperty("ChargeRangeModifier", 2);

        void VerifyRange(string command, Action<StatCollector> collect, string range, int bonus)
        {
            var stats = new StatCollector { mode = "ability " + command };
            collect(stats);
            string display = Template.Get("ActivatedAbility", command).Build(stats);
            string expected = chinese ? $"受双翼影响，范围提高 {bonus}。" : $"Range increased by {bonus} due to wings.";
            Check(stats.Get("Range") == range && display.Contains(expected), "A wings range bonus changed: " + display);
            record("wings range modifier", command, display);
        }
        VerifyRange("CommandAcrobaticsJump", new Acrobatics_Jump { ParentObject = actor }.CollectStats, "3", 1);
        VerifyRange("CommandMeleeCharge", new Tactics_Charge { ParentObject = actor }.CollectStats, "2-5", 2);

        const string sprint = "CommandToggleRunning";
        var sprintStats = new StatCollector { mode = "ability " + sprint };
        RunningTemplateValues()(sprintStats);
        float multiplier = Running.GetMovespeedMultiplier(actor, stats: sprintStats);
        string sprintText = Template.Get("ActivatedAbility", sprint).Build(sprintStats);
        string wingSource = wings.GetDisplayName() + " " + wings.GetMutationTerm();
        string sprintChange = chinese ? "移动速度倍率提高 20%" : "Move speed multiplier increased by 20% due to " + wingSource;
        Check(Math.Abs(multiplier - 2.4f) < 0.001f && sprintStats.Get("Multipler") == "140"
            && sprintText.Contains(sprintChange) && (!chinese || sprintText.Contains("双翼") && !sprintText.Contains("Move speed multiplier")),
            "The sprint description changed the wings bonus or left its label untranslated: " + sprintText);
        record("wings sprint modifier", sprint, sprintText);

        foreach (var (skill, name, translated) in new (BaseSkill, string, string)[]
        {
            (new Endurance_Longstrider(), "Longstrider", "长足行者"),
            (new Discipline_Conatus(), "Conatus", "奋生力"),
        })
        {
            var runner = new GameObject();
            GC.SuppressFinalize(runner);
            skill.ParentObject = runner;
            AccessTools.Field(typeof(BaseSkill), "_Entry").SetValue(skill, new PowerEntry { Name = name, BaseDisplayName = translated });
            runner.AddPart(skill, DoRegistration: false);
            var stats = new StatCollector { mode = "ability CommandToggleRunning" };
            int duration = GetSprintDurationEvent.GetFor(runner, 10, Stats: stats);
            Check(duration == 20 && stats.Get("Duration") == "20" && stats.postfix.Contains(chinese ? translated + "技能" : name + " skill"),
                "A sprint skill bonus changed: " + stats.postfix);
            record("sprint duration modifier", name, stats.postfix);
        }
    }

    private static void VerifySunderAbilityRange(bool chinese, GameObject actor, string directory)
    {
        var mutation = new SunderMind { ParentObject = actor, BaseLevel = 3 };
        const string command = "CommandSunderMind";
        var template = Template.Get("ActivatedAbility", command);
        var collector = new StatCollector { mode = "ability " + command };
        mutation.CollectStats(collector, 3);
        string raw = collector.Get("Range");
        string shown = template.Build(collector);
        collector.Set("Range", "{{G|fixture range}}");
        string custom = template.Build(collector);
        Check(raw == "sight" && shown.Contains(chinese ? "范围：视野内" : "Range: sight")
            && shown.Contains(collector.Get("DamageIncrement")) && custom.Contains("{{G|fixture range}}"),
            "The original Sunder Mind ability producer did not reach its native range text: " + shown);
        File.WriteAllText(Path.Combine(directory, "harmony-sunder-ability-range-" + (chinese ? "zh" : "en") + ".jsonl"),
            Newtonsoft.Json.JsonConvert.SerializeObject(new { raw, shown, custom, dice = collector.Get("DamageIncrement"),
                cooldown = collector.Get("Cooldown") }) + Environment.NewLine);
        Console.WriteLine("Sunder Mind ability: native collected range reached the original ability template, preserving the custom fallback.");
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

        SkillFactory Load(bool applyWorkshop, bool applyPreview, bool applyBundle = false)
        {
            roots.Remove("skills");
            cache.Invoke(null, new object[] { Path.Combine(stock, "Skills.xml"), null });
            if (chinese && applyWorkshop)
                cache.Invoke(null, new object[] { Path.Combine(workshop, "Skills.xml"), languagePack });
            if (applyBundle)
                cache.Invoke(null, new object[] { Path.Combine(previewDirectory, "QudZhBase.Skills.xml"), preview });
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
            var standalone = Load(applyWorkshop: false, applyPreview: true, applyBundle: true);
            VerifyArchiveSkillInstanceNames(chinese, standalone);
            WithProbeStringLayer(chinese, () => new[] { Path.Combine(previewDirectory, "QudZhBase.Strings.zh.xml") },
                () => VerifyClassicSkillMenu(chinese, standalone, original, rows[("Axe", "Cleave")], stock, previewDirectory,
                    Path.GetDirectoryName(auditPath)), preview);
        }
        finally
        {
            if (previous == null)
                roots.Remove("skills");
            else
                roots["skills"] = previous;
        }
    }

    private sealed class ArchiveSkill_WithoutEntry : BaseSkill { }

    private static void VerifyArchiveSkillInstanceNames(bool chinese, SkillFactory selected)
    {
        var factory = AccessTools.DeclaredField(typeof(SkillFactory), "_Factory");
        object previous = factory.GetValue(null);
        var entry = AccessTools.DeclaredField(typeof(BaseSkill), "_Entry");
        try
        {
            factory.SetValue(null, selected);
            foreach (BaseSkill instance in new BaseSkill[] { new Axe(), new Axe_Cleave() })
            {
                IBaseSkillEntry registered = selected.GetFirstEntry(instance.Name);
                Check(registered != null, "The native factory did not index the fixture skill " + instance.Name);
                string display = ChineseName(registered);
                Check((!chinese || display != registered.Name)
                    && instance.DisplayName == display && SkillReplacers.SkillName(null, instance) == display
                    && SkillDisplayNameArchivePatch.Raw(instance) == registered.Name && ReferenceEquals(instance.Entry, registered),
                    "The native skill instance or replacement changed its canonical entry.");
            }
            var custom = new ArchiveSkill_WithoutEntry();
            Check(custom.Entry == null && custom.DisplayName == "WithoutEntry" && SkillDisplayNameArchivePatch.Raw(custom) == "WithoutEntry",
                "The unregistered skill lost its original suffix fallback.");
            var optional = new PowerEntry { Name = "Raw authored skill", BaseDisplayName = "{{Y|Custom visible label}}" };
            entry.SetValue(custom, optional);
            Check(custom.DisplayName == ChineseName(optional) && SkillDisplayNameArchivePatch.Raw(custom) == optional.Name,
                "The skill did not preserve the authored label and canonical key.");
            optional.Name = null;
            Check(custom.DisplayName == "WithoutEntry", "A display label masked the missing canonical entry name.");
            var actor = new GameObject();
            GC.SuppressFinalize(actor);
            var requirement = selected.GetFirstEntry("Axe");
            var power = new PowerEntry { Class = "Axe_Cleave", Name = "Requirement fixture",
                ParentSkill = selected.SkillByClass["Axe"], Requires = "Axe", Cost = 25 };
            var node = new SPNode(null, power, false, null);
            string label = ChineseName(requirement);
            string needs = node.ModernUIText(actor);
            Check(needs.Contains("{{R|" + label + "}}") && power.Requires == "Axe" && power.Cost == 25
                && requirement.Name == "Axe" && !actor.HasSkill("Axe"),
                "The modern skill row did not display the original unmet requirement in its active locale: " + needs);
            actor.AddPart(new Axe { ParentObject = actor }, DoRegistration: false);
            string ready = node.ModernUIText(actor);
            Check(ready.Contains("{{G|" + label + "}}") && power.Requires == "Axe" && actor.HasSkill("Axe"),
                "The modern skill row changed how it recognizes the owned requirement: " + ready);
            Console.WriteLine("Modern skill requirements archive: native prerequisite ID, both availability colors, reviewed name and English.");
        }
        finally
        {
            factory.SetValue(null, previous);
        }

        string ChineseName(IBaseSkillEntry value) => chinese ? value.GetDisplayName() ?? value.Name : value.Name;
        Console.WriteLine("Skill instance display name: standalone original entries, typed replacements, canonical name and underscore fallback.");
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

    private static readonly List<(string Text, bool Logged)> classicSkillPopups = new();
    private static readonly List<string> classicSkillPurchases = new();
    private static string classicSkillOffer;

    private static bool CaptureClassicSkillPopup(string Message, string Title, string Sound, bool CopyScrap, bool Capitalize,
        bool DimBackground, bool LogMessage, Genkit.Location2D PopupLocation)
    {
        Check(Title == null && Sound == "Sounds/UI/ui_notification" && CopyScrap && Capitalize && DimBackground && PopupLocation == null,
            "The stock skill popup changed its original options.");
        classicSkillPopups.Add((Message, LogMessage));
        return false;
    }

    private static bool AcceptClassicSkillOffer(string Message, ref DialogResult __result)
    {
        Check(classicSkillOffer == null, "The original skill purchase prompted more than once.");
        classicSkillOffer = Message;
        __result = DialogResult.Yes;
        return false;
    }

    private static bool CaptureClassicSkillMetric(string EventName)
    {
        classicSkillPurchases.Add(EventName);
        return false;
    }

    private static void VerifyClassicSkillMenu(bool chinese, SkillFactory factory, SkillFactory stock, string translatedPower,
        string gameData, string bundle, string directory)
    {
        var factoryField = AccessTools.Field(typeof(SkillFactory), "_Factory");
        var priorFactory = factoryField.GetValue(null);
        var stats = (StringMap<StatisticBlueprint>)AccessTools.Field(typeof(IFactory<StatisticBlueprint>), "Valid").GetValue(null);
        var priorStats = stats.ToArray();
        var old = (XRLCore.Core, GameManager.Instance, Popup._TextConsole, TextConsole.ScrapBuffer, SkillsAndPowersScreen.Nodes, modernSize);
        var fixture = new Harmony("qudzh.verify.classic-skill-menu");
        void Bind(MethodBase method, string prefix) => fixture.Patch(method,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), prefix)) { priority = Priority.First });
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.BooleanGameState = new Dictionary<string, bool>();
        core.Game.RegisteredEvents = EventRegistry.Get();
        var actor = new GameObject();
        GC.SuppressFinalize(actor);
        foreach (string key in new[] { "SP", "Strength", "Agility", "Toughness", "Intelligence", "Willpower", "Ego" })
            actor.Statistics[key] = new Statistic(new StatisticBlueprint { Name = key, Minimum = 0, Maximum = 1000 })
                { Name = key, Owner = actor, _Value = key == "SP" ? 300 : 35 };
        var points = actor.GetStat("SP");
        var skills = actor.AddPart(new Skills { ParentObject = actor }, DoRegistration: false);
        core.Game.Player = new GamePlayer { _Body = actor };
        try
        {
            XRLCore.Core = core;
            factoryField.SetValue(null, factory);
            ReadNativeStatistics(Path.Combine(gameData, "Statistics.xml"));
            if (chinese)
                ReadNativeStatistics(Path.Combine(bundle, "QudZhBase.Statistics.xml"));
            GameManager.Instance = Blank<GameManager>();
            Popup._TextConsole = Blank<TextConsole>();
            TextConsole.ScrapBuffer = ScreenBuffer.create(80, 25);
            Bind(AccessTools.DeclaredMethod(typeof(GameManager), nameof(GameManager.PushGameView)), nameof(JournalControlsPush));
            Bind(AccessTools.DeclaredMethod(typeof(GameManager), nameof(GameManager.PopGameView)), nameof(JournalControlsPop));
            Bind(AccessTools.DeclaredMethod(typeof(Keyboard), nameof(Keyboard.getvk)), nameof(JournalControlsInput));
            Bind(AccessTools.PropertyGetter(typeof(ControlManager), nameof(ControlManager.activeControllerType)), nameof(JournalControlsDevice));
            Bind(AccessTools.DeclaredMethod(typeof(ControlManager), nameof(ControlManager.getCommandInputDescription)), nameof(JournalControlsBinding));
            Bind(AccessTools.DeclaredMethod(typeof(VariableReplacers), nameof(VariableReplacers.CommandKey)), nameof(FixtureViewCommandKey));
            Bind(AccessTools.DeclaredMethod(typeof(VariableReplacers), nameof(VariableReplacers.CommandKeyShort)), nameof(FixtureViewCommandKey));
            modernSize = Media.SizeClass.Small;
            Bind(AccessTools.PropertyGetter(typeof(Media), nameof(Media.sizeClass)), nameof(FixtureAttributeSize));
            Bind(AccessTools.DeclaredMethod(typeof(TextConsole), nameof(TextConsole.DrawBuffer)), nameof(SkipConsumedUi));
            Bind(AccessTools.DeclaredMethod(typeof(ScreenBuffer), nameof(ScreenBuffer.Write),
                new[] { typeof(string), typeof(bool), typeof(bool), typeof(bool), typeof(List<string>), typeof(int) }), nameof(JournalControlsWrite));
            Bind(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.Show)), nameof(CaptureClassicSkillPopup));
            Bind(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowYesNo)), nameof(AcceptClassicSkillOffer));
            Bind(AccessTools.DeclaredMethod(typeof(MetricsManager), nameof(MetricsManager.LogEvent), new[] { typeof(string) }), nameof(CaptureClassicSkillMetric));
            var axe = factory.GetSkill("Axe");
            var cleave = axe.Powers["Cleave"];
            var groupNode = new SPNode(axe, null, false, null);
            var powerNode = new SPNode(null, cleave, false, groupNode);
            using var output = new StreamWriter(Path.Combine(directory, "harmony-classic-skill-menu-" + (chinese ? "zh" : "en") + ".jsonl"));
            void Record(string route, string text, int prior, bool logged, bool expanded)
                => output.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { route, text, prior, remaining = actor.Stat("SP"), logged,
                    expanded, axe = actor.HasSkill(axe.Class), power = actor.HasSkill(cleave.Class), skillClass = axe.Class, powerClass = cleave.Class }));
            void Purchase(SPNode node, string id, string english, string zh, int cost)
            {
                int prior = actor.Stat("SP");
                classicSkillOffer = null;
                classicSkillPopups.Clear();
                classicSkillPurchases.Clear();
                SkillsAndPowersScreen.SelectNode(node, actor);
                Check(classicSkillOffer == (chinese ? $"要花费 {{{{C|{cost}}}}} 点技能点学习「{zh}」吗？" + StatusMark
                        : $"Are you sure you want to buy {english} for {{{{C|{cost}}}}} sp?") && actor.Stat("SP") == prior - cost
                    && actor.HasSkill(id) && classicSkillPopups.Count == 0
                    && classicSkillPurchases.SequenceEqual(new[] { "Gameplay:Skill:Purchase:" + english }),
                    "Original skill confirmation changed its cost, name, acquisition or event: " + classicSkillOffer);
                Record("purchase-" + id, classicSkillOffer, prior, false, groupNode.Expand);
            }
            Purchase(groupNode, axe.Class, "Axe", "斧", axe.Cost);
            Check(groupNode.Expand && skills.SkillList.Any(skill => skill.Name == axe.Class), "Original skill purchase did not expand the skill group.");
            Purchase(powerNode, cleave.Class, "Cleave", "劈裂", cleave.Cost);
            Check(skills.SkillList.Any(skill => skill.Name == cleave.Class), "Original power purchase did not register its actual skill.");

            SkillsAndPowersScreen.BuildNodes(actor, Rebuild: true);
            var visible = SkillsAndPowersScreen.Nodes.Where(node => node.Visible).ToList();
            int axis = visible.FindIndex(node => node.Skill == axe), target = visible.FindIndex(node => node.Power == cleave);
            Check(axis == 0 && target > axis, "The original skill screen changed its active parent and power order.");
            journalControls = new JournalControlsFixture { View = "SkillsAndPowers", Device = ControlManager.InputDeviceType.Keyboard };
            journalControls.Keys.Enqueue(Keys.OemQuestion);
            for (int i = axis; i < target; i++)
                journalControls.Keys.Enqueue(Keys.NumPad2);
            journalControls.Keys.Enqueue(Keys.OemQuestion);
            journalControls.Keys.Enqueue(Keys.Escape);
            classicSkillPopups.Clear();
            int balance = actor.Stat("SP");
            Check(new SkillsAndPowersScreen().Show(actor) == ScreenReturn.Exit && journalControls.Keys.Count == 0
                && journalControls.Pushes == 1 && journalControls.Pops == 1 && actor.Stat("SP") == balance,
                "The original skill descriptions changed navigation, the view stack or skill points.");
            var requirements = journalControls.Writes.Where(line => line.Contains(chinese ? "至少 {{C|" : "}} {{G|Str}}")).ToArray();
            Check(requirements.Length > 0 && (!chinese || (requirements.Any(line => line.Contains("{{G|力量}}至少"))
                && requirements.All(line => !line.Contains("|Str}}") && !line.Contains("|Agi}}")))),
                "The compact skill rows lost the translated attribute title or its requirement color: " + string.Join(" / ", requirements));
            VerifySkillAttributeTitles(chinese, actor, requirements, directory);
            var baseAxe = stock.GetSkill("Axe");
            string skillText = classicSkillPopups.ElementAtOrDefault(0).Text;
            Check(classicSkillPopups.Count == 2 && actor.HasSkill(axe.Class) && actor.HasSkill(cleave.Class)
                && skillText == axe.GetFormattedDescription() && classicSkillPopups.All(row => row.Logged)
                && (chinese ? skillText.Contains("你擅长使用斧。") : skillText == baseAxe.GetFormattedDescription())
                && classicSkillPopups[1].Text == (chinese ? translatedPower : baseAxe.Powers["Cleave"].GetFormattedDescription()),
                "The original skill and power info keys did not show the native descriptions: " + string.Join(" / ", classicSkillPopups));
            Record("skill-description", skillText, balance, true, groupNode.Expand);
            Record("power-description", classicSkillPopups[1].Text, balance, true, groupNode.Expand);

            classicSkillPopups.Clear();
            classicSkillOffer = null;
            SkillsAndPowersScreen.SelectNode(groupNode, actor);
            Check(classicSkillPopups.Count == 1 && classicSkillPopups[0].Text == (chinese ? "你已经习得这项技能了。" : "You already have that skill.")
                && classicSkillPopups[0].Logged && actor.Stat("SP") == balance && classicSkillOffer == null,
                "The duplicate acquisition changed the original refusal or charged points.");
            Record("already-owned", classicSkillPopups[0].Text, balance, classicSkillPopups[0].Logged, groupNode.Expand);

            classicSkillPopups.Clear();
            SkillsAndPowersScreen.SelectNode(new SPNode(null, axe.Powers["Berserk!"], false, groupNode), actor);
            Check(classicSkillPopups.Count == 1 && classicSkillPopups[0].Text == (chinese ? "你的技能点不够，无法学习这项能力。" : "You don't have enough skill points to buy that power!")
                && classicSkillPopups[0].Logged && actor.Stat("SP") == balance && classicSkillOffer == null && !actor.HasSkill("Axe_Berserk"),
                "The insufficient-points branch learned a power, charged points or reached confirmation.");
            Record("insufficient", classicSkillPopups[0].Text, balance, classicSkillPopups[0].Logged, groupNode.Expand);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            factoryField.SetValue(null, priorFactory);
            stats.Clear();
            foreach (var item in priorStats)
                stats.Add(item.Key, item.Value);
            (XRLCore.Core, GameManager.Instance, Popup._TextConsole, TextConsole.ScrapBuffer, SkillsAndPowersScreen.Nodes, modernSize) = old;
            journalControls = null;
            classicSkillPopups.Clear();
            classicSkillPurchases.Clear();
            classicSkillOffer = null;
        }
        System.Console.WriteLine("Native classic skill menu: original skill and power detail popups, accepted purchases and exact point deductions, and both refusals.");
    }

    private static void VerifySkillAttributeTitles(bool chinese, GameObject actor, string[] requirements, string directory)
    {
        using var rows = new StreamWriter(Path.Combine(directory, "harmony-skill-attribute-title-" + (chinese ? "zh" : "en") + ".jsonl"));
        foreach (var (id, label) in new[] {
            ("Strength", "力量"), ("Agility", "敏捷"), ("Toughness", "坚韧"), ("Intelligence", "智力"), ("Willpower", "意志力"), ("Ego", "自我"),
        })
        {
            var blueprint = StatisticBlueprint.Get(id);
            string normal = "=stat.statCapDisplayName=".StartReplace().SetArgument("stat", id).ToString();
            Check(normal == (chinese ? label : blueprint.DisplayTitle) && normal == blueprint.DisplayTitle,
                "The skill title fix changed plain stat formatting: " + id + " / " + normal);
            string reviewed = null;
            if (chinese)
            {
                foreach (string input in new[] { id, blueprint.ShortTitle, blueprint.ShortName })
                {
                    reviewed = "=stat.statCapDisplayName:reviewZh=".StartReplace().SetArgument("stat", input).ToString();
                    Check(reviewed == normal, "A reviewed compact attribute title did not reach its active blueprint: " + input + " / " + reviewed);
                }
            }
            var renderer = new PowerEntryRequirement(null) { Attributes = { id }, Minimums = { 20 } };
            var attribute = actor.GetStat(id);
            int old = attribute._Value;
            var requirementText = new List<string>();
            foreach (int value in new[] { 35, 10 })
            {
                attribute._Value = value;
                var buffer = new System.Text.StringBuilder();
                renderer.Render(actor, buffer);
                string color = value >= 20 ? "G" : "R";
                string expected = chinese ? "{{" + color + "|" + label + "}}至少 {{C|20}}" : "{{C|20}} {{" + color + "|" + blueprint.ShortTitle + "}}";
                Check(buffer.ToString() == expected, "The native compact skill requirement lost its wording, amount or eligibility color: " + buffer);
                requirementText.Add(buffer.ToString());
            }
            attribute._Value = old;
            rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { id, normal, reviewed, title = blueprint.ShortTitle,
                shortName = blueprint.ShortName, requirement = id == "Strength" ? requirements[0] : null, requirementText }));
        }
        if (chinese)
        {
            const string unknown = "Community Stat";
            Check("=stat.statCapDisplayName:reviewZh=".StartReplace().SetArgument("stat", unknown).ToString() == unknown,
                "The reviewed stat title must preserve an unknown mod name.");
        }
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
        var shadeOil = new StatCollector { mode = "effect details" };
        new XRL.World.Effects.ShadeOil_Tonic().GetStats(shadeOil);
        var shadeOilDuration = new VariableContext();
        XMLTemplateReplacers.Value(shadeOilDuration, shadeOil, "Duration", "", false);
        Check(shadeOil.Get("Duration") == "7-9 rounds" && shadeOilDuration.Value.ToString() == (chinese ? "7–9 回合" : "7-9 rounds"),
            "The original shade oil effect lost its duration or display template.");
        Console.WriteLine("Shade oil stat archive: original effect collection, unchanged duration, and native rendered value.");
        Render("mutation leveltext", "KnockdownChance", "Strength / Agility vs. character level", "",
            chinese ? "目标用力量或敏捷中较高的一项进行豁免，难度等于你的等级" : "Strength / Agility vs. character level");

        var reused = new StatCollector { mode = "ability CommandTinkerTurret" };
        const string key = "TurretName";
        string Current()
        {
            var context = new VariableContext();
            XMLTemplateReplacers.Value(context, reused, key, "", false);
            return context.Value.ToString();
        }
        reused.Set(key, "random turret");
        Check(Current() == (chinese ? "随机型号炮塔" : "random turret") && reused.Get(key) == "random turret",
            "A displayed stat changed its underlying value.");
        reused.Set(key, true);
        Check(reused.Get(key) == "true" && Current() == "true", "A boolean overwrite kept the previous localized stat.");
        reused.Set(key, "random turret");
        Check(ReferenceEquals(reused.Clear(), reused) && reused.Get(key) == null,
            "Clearing the original collector did not reset its source value.");
        reused.Set(key, 17);
        Check(reused.Get(key) == "17" && Current() == "17", "A reused collector kept the previous localized stat.");
        Console.WriteLine("Ability collector archive: raw value, boolean and numeric overwrites, and clear keep the current display.");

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

        var percentages = new StatCollector { postfix = "prefix" };
        const string percentageReason = "{{C|装置〔第2轮〕}}";
        percentages.AddPercentageBonusModifier("Duration", -25, "");
        percentages.AddPercentageBonusModifier("Duration", 20, percentageReason);
        Check(percentages.CollectBonusModifiers("Duration", 100) == 90 && percentages.Get("Duration") == "90"
            && percentages.AddPercentChangePostfix("Duration", 0, "zero effect") == 0
            && percentages.postfix == (chinese
                ? "prefix\n受{{C|装置}}影响，持续时间提高 20%。\n持续时间降低 25%。"
                : $"prefix\nDuration increased by 20% due to {percentageReason}.\nDuration reduced by 25% due to ."),
            "The native stat collector changed a percent, its numeric value, order, or reason markup: " + percentages.postfix);
        Console.WriteLine("Ability percent changes: native modifier order and value, both signs, optional reason and zero.");

        var range = new StatCollector { postfix = "prefix" };
        int lower = range.AddChangePostfix("Damage", -9, -4, "high strength");
        int custom = range.AddChangePostfix("{{Y|自定属性}}", 3, 7, "{{C|装置}}");
        Check(lower == -1 && custom == 1 && range.postfix == (chinese
                ? "prefix\n受力量较高影响，伤害降低 4-9。\n受{{C|装置}}影响，{{Y|自定属性}}提高 3-7。"
                : "prefix\nDamage reduced by 4-9 due to high strength.\n{{Y|自定属性}} increased by 3-7 due to {{C|装置}}."),
            "A ranged stat explanation lost its original range or the authored colored terms: " + range.postfix);
        Console.WriteLine("Ranged ability stat archive: increase, decrease, equal and custom named stat using original values.");

        var tagged = new StatCollector { postfix = "prefix" };
        const string namedStat = "{{Y|自定属性〔本轮〕}}";
        const string namedReason = "{{C|装置〔第2轮〕}}";
        Check(tagged.AddChangePostfix(namedStat, 3, namedReason) == 1
            && tagged.AddChangePostfix(namedStat, -2, namedReason) == -1
            && tagged.postfix == (chinese
                ? "prefix\n受{{C|装置}}影响，{{Y|自定属性}}提高 3。\n受{{C|装置}}影响，{{Y|自定属性}}降低 2。"
                : $"prefix\n{namedStat} increased by 3 due to {namedReason}.\n{namedStat} reduced by 2 due to {namedReason}."),
            "A single-value stat change did not preserve its return values, authored terms or Chinese markup: " + tagged.postfix);
        Console.WriteLine("Archived single stat change: positive and negative values, original color and English, and cleaned bindings.");
        const string rawTrait = "your horrifying presence";
        var trait = new StatCollector { postfix = "" };
        Check(trait.AddChangePostfix("Cooldown", -10, rawTrait) == -1
            && trait.postfix == (chinese ? "\n受你的恐惧威压影响，冷却时间降低 10。"
                : "\nCooldown reduced by 10 due to " + rawTrait + "."),
            "The native intimidation cooldown lost the reviewed trait or original modifier.");
        Console.WriteLine("Berate cooldown archive: original modifier, authored trait binding and English fallback.");
    }
}
