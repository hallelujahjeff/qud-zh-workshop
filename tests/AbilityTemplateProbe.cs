using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Xml.Linq;
using HarmonyLib;
using XRL;
using XRL.Templates;
using XRL.World;
using XRL.World.Parts;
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
        string running = Template.Get("ActivatedAbility", "CommandToggleRunning").Build(RunningTemplateValues(), "ability CommandToggleRunning");
        Check(chinese ? running.Contains("150") && !running.Contains("Multiplier") : running == beforeRunning,
            "The movement multiplier lost its non-default branch: " + running);
        Record("movement branch", "CommandToggleRunning", running);
        VerifyAbilityTemplateBindings(chinese, Record);
        File.WriteAllLines(auditPath, audit);
        System.Console.WriteLine($"Native abilities: {rows.Length} changed descriptions, {fixedRows.Length} fixed renders, "
            + "188 stable commands, registered and refreshed descriptions, numeric and optional bindings passed.");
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
