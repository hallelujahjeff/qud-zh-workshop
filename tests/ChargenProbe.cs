using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Text;
using System.Xml.Linq;
using ConsoleLib.Console;
using HarmonyLib;
using Newtonsoft.Json;
using XRL;
using XRL.CharacterBuilds;
using XRL.CharacterBuilds.Qud;
using XRL.CharacterBuilds.Qud.UI;
using XRL.Core;
using XRL.Language;
using XRL.UI.Framework;
using XRL.World;
using XRL.World.Text;

internal static partial class QuestPreviewProbe
{
    private static List<(string Title, string[] Choices)> chargenMenus;
    private static Queue<int> chargenResults;

    private static void VerifyChargen(bool chinese, string catalog, string gameData, string workshop, string auditPath)
    {
        string overlay = Path.Combine(Path.GetDirectoryName(catalog), "EmbarkModules.QudZh.zh.xml");
        if (!File.Exists(overlay))
            return;
        XRLCore.SavePath = Path.GetDirectoryName(auditPath);
        var audit = new List<string> { "Path,Stock ID,Display" };
        void Record(string group, string id, string display) =>
            audit.Add(string.Join(",", new[] { group, id, display }.Select(value => "\"" + value.Replace("\"", "\"\"") + "\"")));
        VerifyEmbarkData(chinese, overlay, gameData, workshop, Record);
        VerifyCustomizationLabels(chinese, workshop, Record);
        VerifyBodyAndImplant(chinese);
        File.WriteAllLines(auditPath, audit);
        System.Console.WriteLine("Character creation: original embark loader, 17 changed options, "
            + "five inherited types, four selector paths, saved identities and summary displays passed.");
    }

    private static void VerifyEmbarkData(bool chinese, string overlay, string stock, string workshop,
        Action<string, string, string> record)
    {
        var roots = (Dictionary<string, List<DataFile>>)AccessTools.Field(typeof(DataManager), "XMLFilesByRoot").GetValue(null);
        var cache = AccessTools.Method(typeof(DataManager), "CacheFile");
        var sort = AccessTools.Method(typeof(DataManager), "SortXMLRoots");
        ModInfo Module(string id, int order)
        {
            var mod = (ModInfo)FormatterServices.GetUninitializedObject(typeof(ModInfo));
            mod.ID = id;
            mod.Manifest = new ModManifest();
            mod.LoadOrder = order;
            return mod;
        }
        var dependency = Module("sebastianwei_qudcn", 1);
        var preview = Module("hallelujahjeff_qud_zh_harmony_preview", 2);
        void Load(bool includeDependency, bool includePreview)
        {
            roots.Remove("embarkmodules");
            cache.Invoke(null, new object[] { Path.Combine(stock, "EmbarkModules.xml"), null });
            if (includeDependency)
                cache.Invoke(null, new object[] { Path.Combine(workshop, "EmbarkModules.xml"), dependency });
            if (includePreview)
                cache.Invoke(null, new object[] { overlay, preview });
            sort.Invoke(null, null);
            Check(roots["embarkmodules"].Any(file => file.Mod == preview) == (chinese && includePreview),
                "Character creation XML was indexed for the wrong language.");
            EmbarkBuilderConfiguration.Init();
        }
        T Get<T>() where T : AbstractEmbarkBuilderModule => EmbarkBuilderConfiguration.activeModules.OfType<T>().Single();
        var fields = XElement.Load(overlay).Descendants().Where(row => row.Attribute("ID") != null)
            .ToDictionary(row => (row.Name.LocalName, (string)row.Attribute("ID")));
        Check(fields.Count == 17, "Unexpected number of changed embark options.");
        Load(chinese, false);
        var baseModes = Get<QudGamemodeModule>().GameModes;
        var baseTypes = Get<QudChartypeModule>().GameTypes;
        var basePresets = Get<QudPregenModule>().pregens;
        var baseLocations = Get<QudChooseStartingLocationModule>().startingLocations;
        Load(chinese, true);
        var modes = Get<QudGamemodeModule>().GameModes;
        var types = Get<QudChartypeModule>().GameTypes;
        var presets = Get<QudPregenModule>().pregens;
        var locations = Get<QudChooseStartingLocationModule>().startingLocations;
        Check(modes.Keys.SequenceEqual(baseModes.Keys) && types.Keys.SequenceEqual(baseTypes.Keys)
            && presets.Keys.SequenceEqual(basePresets.Keys) && locations.Keys.SequenceEqual(baseLocations.Keys),
            "An embark option was added, removed or reordered.");

        void Display(string group, string id, string attribute, string name, string description, string oldName, string oldDescription)
        {
            fields.TryGetValue((group, id), out var row);
            string expectedName = chinese ? (string)row?.Attribute(attribute) ?? oldName : oldName;
            string expectedDesc = oldDescription;
            if (chinese && row?.Element("description") is XElement expectedElement)
            {
                using var text = TextBuilder.Get();
                text.Rebase(expectedElement.Value);
                text.Unindent();
                expectedDesc = text.ToString();
            }
            Check(name == expectedName && description == expectedDesc, "Wrong embark text: " + group + "/" + id);
            record(group, id, name);
        }

        foreach (var pair in modes)
        {
            var row = pair.Value;
            var before = baseModes[pair.Key];
            object Rules(QudGamemodeModule.GameModeDescriptor item) => new { item.Editable, item.IconTile,
                item.IconForeground, item.IconDetail, item.stringGameStates, item.intGameStates, item.int64GameStates,
                item.boolGameStates, item.gameSystems };
            Check(JsonConvert.SerializeObject(Rules(row)) == JsonConvert.SerializeObject(Rules(before)), "Mode rules changed.");
            Display("mode", pair.Key, "Title", row.Title, row.Description, before.Title, before.Description);
        }
        foreach (var pair in types)
            Display("type", pair.Key, "Title", pair.Value.Title, pair.Value.Description,
                baseTypes[pair.Key].Title, baseTypes[pair.Key].Description);
        foreach (var pair in presets)
        {
            var row = pair.Value;
            var before = basePresets[pair.Key];
            Check(row.Id == before.Id && row.Code == before.Code && row.Genotype == before.Genotype
                && row.Tile == before.Tile && row.Foreground == before.Foreground && row.Detail == before.Detail
                && row.Background == before.Background && !string.IsNullOrEmpty(row.Code), "A preset character build changed.");
            Display("pregen", pair.Key, "Name", row.Name, row.Description, before.Name, before.Description);
        }
        foreach (var pair in locations)
        {
            var row = pair.Value;
            var before = baseLocations[pair.Key];
            object Rules(StartingLocationData item) => new { item.Id, item.Location, item.Set, item.ExcludeFromDaily,
                item.skills, item.items, item.reputations, item.grid, item.stringGameStates };
            Check(JsonConvert.SerializeObject(Rules(row)) == JsonConvert.SerializeObject(Rules(before)), "Starting location rules changed.");
            Display("location", pair.Key, "Name", row.Name, row.Description, before.Name, before.Description);
        }
        string daily = GameText.VariableReplace(modes["Daily"].Description);
        DateTime today = DateTime.Now;
        Check(daily.Contains("{{W|" + today.Year + "}}") && daily.Contains("{{W|" + today.DayOfYear + "}}")
            && !daily.Contains("=now."), "Daily mode did not render its date or colors: " + daily);
    }

    private static void VerifyCustomizationLabels(bool chinese, string workshop, Action<string, string, string> record)
    {
        if (chinese)
        {
            var native = XElement.Load(Path.Combine(workshop, "Strings.xml")).Elements("string")
                .Where(row => ((string)row.Attribute("Context") ?? "").StartsWith("Chargen CustomizeCharacter", StringComparison.Ordinal));
            using var xml = new XmlDataHelper(new MemoryStream(Encoding.UTF8.GetBytes(
                new XElement("strings", new XAttribute("Encoding", "utf-8"), native).ToString())));
            StringsLoader.HandleStringsNode(xml);
        }
        var genderCache = AccessTools.Field(typeof(Gender), "GenericPersonals");
        var pronounCache = AccessTools.Field(typeof(PronounSet), "GenericPersonals");
        var oldGender = genderCache.GetValue(null);
        var oldPronoun = pronounCache.GetValue(null);
        var male = new Gender("male", _Subjective: "he", _Objective: "him", _PossessiveAdjective: "his",
            _SubstantivePossessive: "his", _Reflexive: "himself", _PersonTerm: "man",
            _OffspringTerm: "son", _SiblingTerm: "brother", _ParentTerm: "father") { ImmaturePersonTerm = "boy" };
        var generated = new Gender("female", _Generated: true);
        var custom = new Gender("player-supplied gender");
        var pronoun = new PronounSet(male);
        var authored = new PronounSet(male) { Generated = true };
        var defaultSet = new PronounSet();
        string shownMale = chinese ? "男性" : "male";
        string shownPronoun = chinese ? "男性代词（他）" : pronoun.Name;
        try
        {
            genderCache.SetValue(null, new List<Gender> { male, generated, custom });
            pronounCache.SetValue(null, new List<PronounSet> { pronoun, authored });
            var window = (QudCustomizeCharacterModuleWindow)FormatterServices.GetUninitializedObject(typeof(QudCustomizeCharacterModuleWindow));
            AccessTools.Field(typeof(QudCustomizeCharacterModuleWindow), "fromGenderPlaceholder").SetValue(window, defaultSet);
            chargenMenus = new List<(string, string[])>();
            chargenResults = new Queue<int>(new[] { 0, 3, -1, 1, 0, 3, -1 });
            Check(ReferenceEquals(window.OnChooseGenderAsync().GetAwaiter().GetResult(), male)
                && window.OnChooseGenderAsync().GetAwaiter().GetResult() == null, "Gender selection changed identity or cancel behavior.");
            Check(ReferenceEquals(window.OnChoosePronounSetAsync().GetAwaiter().GetResult(), pronoun)
                && ReferenceEquals(window.OnChoosePronounSetAsync().GetAwaiter().GetResult(), defaultSet)
                && window.OnChoosePronounSetAsync().GetAwaiter().GetResult() == null, "Pronoun selection changed identity or cancel behavior.");
            var genderLabels = new[] { shownMale, generated.Name, custom.Name };
            var pronounLabels = new[] { shownPronoun, authored.Name };
            string create = QudCustomizeCharacterModule.ChargenCustomizeOption_createnew;
            string fromGender = QudCustomizeCharacterModule.ChargenCustomizeOptionPronounSet_fromgender;
            Check(chargenMenus.Count == 7 && chargenMenus[0].Choices.SequenceEqual(genderLabels.Append(create))
                && chargenMenus[2].Choices.SequenceEqual(genderLabels) && chargenMenus[6].Choices.SequenceEqual(pronounLabels)
                && chargenMenus[3].Choices.SequenceEqual(new[] { fromGender }.Concat(pronounLabels).Append(create)),
                "Wrong customization choices: " + string.Join(" | ", chargenMenus.Select(menu =>
                    menu.Title + " [" + string.Join(", ", menu.Choices) + "]")));
            Check(chargenMenus[6].Title == (chinese ? "选择基础代词集" : "Select Base Set"), "Native customization title changed.");
            var data = new QudCustomizeCharacterModuleData { gender = male, pronounSet = pronoun };
            var module = new QudCustomizeCharacterModule();
            module.setDataDirect(data);
            Check(module.genderName == shownMale && module.pronounSetName == shownPronoun, "Current customization labels are wrong.");
            data.gender = generated;
            data.pronounSet = authored;
            Check(module.genderName == generated.Name && module.pronounSetName == authored.Name, "A generated label changed.");
            data.gender = null;
            data.pronounSet = null;
            Check(module.genderName == QudCustomizeCharacterModule.ChargenCustomizeOptionGender_nonspecific
                && module.pronounSetName == fromGender, "A native default choice changed.");
            record("gender", male.Name, shownMale);
            record("pronoun", pronoun.Name, shownPronoun);
        }
        finally
        {
            chargenMenus = null;
            chargenResults = null;
            genderCache.SetValue(null, oldGender);
            pronounCache.SetValue(null, oldPronoun);
        }
    }

    private static void VerifyBodyAndImplant(bool chinese)
    {
        var builder = (EmbarkBuilder)FormatterServices.GetUninitializedObject(typeof(EmbarkBuilder));
        AccessTools.Field(typeof(EmbarkBuilder), "modules").SetValue(builder, new List<AbstractEmbarkBuilderModule>());
        var module = new QudBuildSummaryModule { builder = builder };
        var field = AccessTools.Field(typeof(GameObjectFactory), "_Factory");
        var oldFactory = field.GetValue(null);
        var oldColors = ColorUtility.ColorMap;
        try
        {
            var factory = new GameObjectFactory();
            var body = new GameObjectBlueprint { Name = "Humanoid", Tags = new Dictionary<string, string>() };
            factory.Blueprints[body.Name] = body;
            field.SetValue(null, factory);
            ColorUtility.ColorMap = new Dictionary<char, UnityEngine.Color> { ['w'] = UnityEngine.Color.white, ['Y'] = UnityEngine.Color.yellow };
            Check(module.GetSummaryBlock().Description == (chinese ? "类人" : "Humanoid"), "Humanoid display did not use the scoped text.");
            body.Tags["BodyDisplayName"] = "custom form";
            Check(module.GetSummaryBlock().Description == "custom form", "An authored body display name changed.");
            string implant = new QudCyberneticsModule.CyberneticsChoice().GetLongDescription();
            Check(implant == (chinese ? "{{C|执照等级 -2\n坚韧 +1}}" : "{{C|-2 License Tier\n+1 Toughness}}"),
                "The no-implant preview lost its color or stat changes.");
        }
        finally
        {
            field.SetValue(null, oldFactory);
            ColorUtility.ColorMap = oldColors;
        }
    }
}
