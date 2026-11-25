using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;
using ConsoleLib.Console;
using HarmonyLib;
using Newtonsoft.Json;
using XRL;
using XRL.CharacterBuilds;
using XRL.CharacterBuilds.Qud;
using XRL.CharacterBuilds.Qud.UI;
using XRL.Collections;
using XRL.Core;
using XRL.Language;
using XRL.UI;
using XRL.UI.Framework;
using XRL.World;
using XRL.World.Anatomy;
using XRL.World.Parts;
using XRL.World.Text;
using XRL.World.Units;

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
        VerifyLegacyPronouns(chinese, catalog);
        VerifyBodyAndImplant(chinese);
        VerifyPronounPrompts(chinese);
        VerifyNamedBodySlots(chinese);
        VerifyFactionDetails(chinese);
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

    private static void VerifyLegacyPronouns(bool chinese, string catalog)
    {
        const string menus = "QudL10n.Character.LegacyPronouns", genders = "QudL10n.Character.LegacyGenderChoice";
        const string prefixes = "QudL10n.Character.LegacyPronounPrefix", summary = "QudL10n.Character.PronounSummary";
        var values = XElement.Load(catalog).Elements("string").Where(node => (string)node.Attribute("Context") is string scope
            && (scope == menus || scope == genders || scope == prefixes || scope == summary))
            .ToDictionary(node => ((string)node.Attribute("Context"), (string)node.Attribute("ID")), node => (string)node.Attribute("Value"));
        Check(values.Count == 43 && values.Values.All(value => value.TrimEnd().EndsWith(StatusMark, StringComparison.Ordinal)),
            "Legacy pronoun resources are incomplete.");
        string Value(string scope, string key) => chinese ? values[(scope, key)] : key;
        string Clean(string text) => text.Replace(StatusMark, "");
        var text = typeof(HallelujahJeff.QudZhWorkshopProbe.LegacyPronounText);
        var menu = AccessTools.Method(text, "Menu");
        var genderLabel = AccessTools.Method(text, "GenderChoice");
        var pronounLabel = AccessTools.Method(text, "PronounChoice");
        var selected = new HashSet<string>();
        var labels = values.Keys.Where(key => key.Item1 == menus).Select(key => key.Item2).ToHashSet(StringComparer.Ordinal);
        foreach (var (name, genderRows) in new[] { (nameof(PronounAndGenderSets.ShowChangePronounSet), 0),
            (nameof(PronounAndGenderSets.ShowPickGenderAndPronounSet), 2) })
        {
            var method = AccessTools.Method(typeof(PronounAndGenderSets), name);
            var original = PatchProcessor.GetOriginalInstructions(method);
            var current = PatchProcessor.GetCurrentInstructions(method);
            var literals = original.Where(op => op.opcode == System.Reflection.Emit.OpCodes.Ldstr && op.operand is string raw && labels.Contains(raw))
                .Select(op => (string)op.operand).ToArray();
            var patched = current.Select((op, i) => (op, i)).Where(item => item.i > 0 && item.op.Calls(menu))
                .Select(item => (string)current[item.i - 1].operand).ToArray();
            Check(literals.SequenceEqual(patched) && literals.Length >= 11
                && current.Count(op => op.Calls(genderLabel)) == genderRows && current.Count(op => op.Calls(pronounLabel)) == 2,
                $"Wrong legacy menu consumers in {name}: {patched.Length}/{literals.Length} literals, "
                + $"{current.Count(op => op.Calls(genderLabel))}/{genderRows} genders, {current.Count(op => op.Calls(pronounLabel))}/2 pronouns.");
            foreach (string label in literals)
            {
                Check((string)menu.Invoke(null, new object[] { label }) == Value(menus, label), "Wrong legacy menu label: " + label);
                selected.Add(label);
            }
        }
        Check(labels.SetEquals(selected), "A reviewed legacy selection label has no original consumer.");
        var man = new Gender("male", _Subjective: "he", _Objective: "him", _PossessiveAdjective: "his", _SubstantivePossessive: "his",
            _Reflexive: "himself", _PersonTerm: "man", _ImmaturePersonTerm: "boy", _FormalAddressTerm: "friend",
            _OffspringTerm: "son", _SiblingTerm: "brother", _ParentTerm: "father");
        foreach (string name in values.Keys.Where(key => key.Item1 == genders).Select(key => key.Item2))
        {
            var (subjective, objective) = name switch
            {
                "male" => ("he", "him"), "female" => ("she", "her"), "neuter" or "neuterperson" => ("it", "it"), _ => ("they", "them"),
            };
            var stock = new Gender(name, _Subjective: subjective, _Objective: objective);
            Check((string)genderLabel.Invoke(null, new object[] { stock }) == (chinese ? Value(genders, name) : Grammar.MakeTitleCase(name))
                && stock.Name == name && stock.Subjective == subjective && stock.Objective == objective, "Wrong stock gender display: " + name);
        }
        var authored = new Gender("male", _Subjective: "ze", _Objective: "zir");
        var generated = new Gender("female", _Generated: true, _Subjective: "she", _Objective: "her");
        foreach (var unknown in new[] { authored, generated })
            Check((string)genderLabel.Invoke(null, new object[] { unknown }) == Grammar.MakeTitleCase(unknown.Name), "A custom gender acquired a stock label.");
        const string maleIdentity = "he/him/his/his/himself/man/boy/friend/son/brother/father";
        var stockPronouns = PronounSet.ConstructFromName(maleIdentity);
        string modeled = (string)pronounLabel.Invoke(null, new object[] { stockPronouns });
        Check(stockPronouns.Name == maleIdentity && modeled == (chinese ? "男性代词（他）" + StatusMark : stockPronouns.GetShortName()),
            "The stock legacy pronoun choice did not reuse its reviewed label: " + stockPronouns.Name + " / " + modeled);
        var customPronouns = PronounSet.ConstructFromName(maleIdentity.Replace("/friend/", "/sir/"));
        Check((string)pronounLabel.Invoke(null, new object[] { customPronouns }) == customPronouns.GetShortName(),
            "A custom pronoun set acquired a stock label based only on its short name.");
        var preferred = new PronounSet(man) { Plural = true, PseudoPlural = true, UseBareIndicative = true, Generated = true };
        string raw = preferred.GetShortName();
        string identity = preferred.Name;
        string translated = Clean(Value(prefixes, "plural/")) + Clean(Value(prefixes, "nonperson/")) + raw["plural/nonperson/".Length..] + StatusMark;
        Check((string)pronounLabel.Invoke(null, new object[] { preferred }) == (chinese ? translated : raw) && preferred.Name == identity,
            "Legacy pronoun prefix or stored identity changed.");

        void Summary(BasePronounProvider row, Func<string> display, Func<TextBuilder, TextBuilder> append)
        {
            string Expected(string label, string value) => (chinese ? Clean(Value(summary, label)) + value + StatusMark : label + value) + "\n";
            string prefix = (row.Plural ? Value(summary, "Plural\n") : "") + (row.PseudoPlural ? Value(summary, "Pseudo-Plural\n") : "")
                + (row.UseBareIndicative ? Value(summary, "Nonpersonal\n") : "");
            string expected = prefix + string.Concat(new[] {
                Expected("Subjective Pronoun: ", row.Subjective), Expected("Objective Pronoun: ", row.Objective),
                Expected("Possessive Adjective: ", row.PossessiveAdjective), Expected("Substantive Possessive: ", row.SubstantivePossessive),
                Expected("Reflexive Pronoun: ", row.Reflexive), Expected("Person Term: ", row.PersonTerm),
                Expected("Immature Person Term: ", row.ImmaturePersonTerm), Expected("Formal Address Term: ", row.FormalAddressTerm),
                Expected("Offspring Term: ", row.OffspringTerm), Expected("Sibling Term: ", row.SiblingTerm), Expected("Parent Term: ", row.ParentTerm),
            });
            using var buffer = TextBuilder.Get("before summary\n");
            Check(display() == expected && ReferenceEquals(append(buffer), buffer) && buffer.ToString() == "before summary\n" + expected,
                "The summary changed original grammar values, line boundaries or existing builder text: " + display());
        }
        Summary(man, man.GetBasicSummary, man.GetBasicSummary);
        man.Plural = man.PseudoPlural = man.UseBareIndicative = true;
        Summary(man, man.GetBasicSummary, man.GetBasicSummary);
        Summary(preferred, preferred.GetBasicSummary, preferred.GetBasicSummary);
        System.Console.WriteLine("Legacy pronoun and gender displays: both original selectors, 43 strings, stock and custom choices, optional grammar flags and summary builder behavior.");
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

    private static List<(string Message, int Max, int Min, string Allowed)> pronounInputs;
    private static List<string> pronounDialog;
    private static List<string> pronounWarnings;
    private static Queue<DialogResult> pronounDecisions;
    private static Queue<string> pronounAnswers;

    private static bool CapturePronounInput(string Message, int MaxLength, int MinLength, string RestrictChars, ref Task<string> __result)
    {
        pronounInputs.Add((Message, MaxLength, MinLength, RestrictChars));
        __result = Task.FromResult(pronounAnswers.Dequeue());
        return false;
    }

    private static bool CapturePronounQuestion(string Message, ref Task<DialogResult> __result)
    {
        pronounDialog.Add(Message);
        __result = Task.FromResult(pronounDecisions.Dequeue());
        return false;
    }

    private static bool CapturePronounWarning(string Message, ref Task __result)
    {
        pronounWarnings.Add(Message);
        __result = Task.CompletedTask;
        return false;
    }

    private static void VerifyPronounPrompts(bool chinese)
    {
        var patch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.PronounPromptPatch");
        if (patch == null)
            return;
        var customize = AccessTools.Method(typeof(BasePronounProvider), "CustomizeProcess", new[] { typeof(string) });
        var patched = PatchProcessor.GetCurrentInstructions(AccessTools.AsyncMoveNext(customize));
        Check(patched.Count(op => op.Calls(AccessTools.Method(patch, "Render"))) == 14,
            "All fourteen stock pronoun prompt producers must bind.");
        var gender = AccessTools.AsyncMoveNext(AccessTools.DeclaredMethod(typeof(Gender), "CustomizeProcess"));
        var genderIl = PatchProcessor.GetCurrentInstructions(gender);
        Check(genderIl.Count(op => op.Calls(AccessTools.Method(patch, "Render"))) == 1,
            "The original gender name prompt must bind.");
        var fixture = new Harmony("hallelujahjeff.qud.zh.pronoun.fixture");
        var ask = AccessTools.Method(typeof(Popup), nameof(Popup.AskStringAsync));
        var decide = AccessTools.Method(typeof(Popup), nameof(Popup.ShowYesNoCancelAsync));
        var warning = AccessTools.Method(typeof(Popup), nameof(Popup.ShowAsync));
        var probe = typeof(QuestPreviewProbe);
        fixture.Patch(ask, prefix: new HarmonyMethod(AccessTools.Method(probe, nameof(CapturePronounInput))));
        fixture.Patch(decide, prefix: new HarmonyMethod(AccessTools.Method(probe, nameof(CapturePronounQuestion))));
        fixture.Patch(warning, prefix: new HarmonyMethod(AccessTools.Method(probe, nameof(CapturePronounWarning))));
        var previousGenders = Gender.Genders;
        try
        {
            string[] answers = { "she", "her", "her", "hers", "herself", "woman", "girl", "madam", "daughter", "sister", "mother" };
            Gender.Genders = new StringMap<Gender> { ["test"] = new Gender("test") };
            foreach (string kind in new[] { "gender", "pronoun set" })
            {
                bool isGender = kind == "gender";
                var provider = isGender ? (BasePronounProvider)new Gender("test") : new PronounSet();
                pronounInputs = new List<(string, int, int, string)>();
                pronounDialog = new List<string>();
                pronounWarnings = new List<string>();
                pronounDecisions = new Queue<DialogResult>(new[] { DialogResult.No, DialogResult.Yes, DialogResult.Yes });
                pronounAnswers = new Queue<string>(isGender ? new[] { "test", "  custom  form " }.Concat(answers) : answers);
                Check(((Task<bool>)customize.Invoke(provider, new object[] { kind })).GetAwaiter().GetResult(),
                    "The original customization state machine did not finish.");
                if (isGender)
                {
                    string title = chinese ? "你想把这个性别称作什么？（例如 male 或 female）" + StatusMark
                        : "What name should be used for your gender? (Male, female, etc.)";
                    Check(pronounInputs.Take(2).SequenceEqual(Enumerable.Repeat((title, 12, 0, "abcdefghijklmnopqrstuvwxyz "), 2))
                        && pronounWarnings.SequenceEqual(new[] { chinese ? "这个名字已有人使用。" : "That name is already in use." })
                        && ((Gender)provider).Name == "custom form", "The original gender name validation changed.");
                    pronounInputs.RemoveRange(0, 2);
                }
                string label = chinese ? kind == "gender" ? "性别" : "代词组" : kind;
                string[] concepts = chinese
                    ? new[] { "主格代词", "宾格代词", "形容词性物主代词", "名词性物主代词", "反身代词", "成年人", "未成年人", "正式称呼", "子女", "手足", "家长" }
                    : new[] { "subjective pronoun", "objective pronoun", "possessive adjective", "substantive possessive", "reflexive pronoun",
                        "mature person", "immature person", "formally address", "offspring", "sibling", "parent" };
                Check(pronounInputs.Count == 11 && pronounDialog.Count == 3 && pronounDecisions.Count == 0 && pronounAnswers.Count == 0
                    && pronounInputs.Select(x => x.Max).SequenceEqual(new[] { 6, 6, 6, 6, 12, 12, 12, 12, 12, 12, 12 })
                    && pronounInputs.All(x => x.Min == 0 && x.Allowed == "abcdefghijklmnopqrstuvwxyz"),
                    "The stock pronoun fields, order, or input rules changed.");
                for (int i = 0; i < concepts.Length; i++)
                    Check(pronounInputs[i].Message.Contains(concepts[i]) && pronounInputs[i].Message.Contains(label)
                        && pronounInputs[i].Message.EndsWith(chinese ? StatusMark : i < 5 ? "?" : ")", StringComparison.Ordinal),
                        "Unexpected pronoun input: " + pronounInputs[i].Message);
                Check(pronounDialog.All(message => message.Contains(label) && (!chinese || message.EndsWith(StatusMark)))
                    && pronounDialog[2].Contains("look at " + provider.IndicativeDistal + " woman")
                    && pronounDialog[2].Contains("look at her") && provider.Subjective == "she" && provider.Objective == "her"
                    && provider.PersonTerm == "woman" && provider.ParentTerm == "mother" && !provider.Plural && provider.PseudoPlural,
                    "The original final grammar example or customized values changed: " + pronounDialog[2]);
            }

            pronounInputs.Clear();
            pronounDialog.Clear();
            pronounDecisions.Enqueue(DialogResult.Cancel);
            Check(!((Task<bool>)customize.Invoke(new PronounSet(), new object[] { "pronoun set" })).GetAwaiter().GetResult()
                && pronounDialog.Count == 1 && pronounInputs.Count == 0, "Canceling still requested pronoun inputs.");
            System.Console.WriteLine($"Pronoun prompts: {(chinese ? "zh" : "en")} both sets of fourteen stock prompts and cancellation.");
        }
        finally
        {
            Gender.Genders = previousGenders;
            fixture.Unpatch(ask, AccessTools.Method(probe, nameof(CapturePronounInput)));
            fixture.Unpatch(decide, AccessTools.Method(probe, nameof(CapturePronounQuestion)));
            fixture.Unpatch(warning, AccessTools.Method(probe, nameof(CapturePronounWarning)));
        }
    }

    private static void VerifyNamedBodySlots(bool chinese)
    {
        if (AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.PronounPromptPatch") == null)
            return;
        var bodyParts = AccessTools.Field(typeof(Anatomies), "_BodyPartTypeTable");
        var previousParts = bodyParts.GetValue(null);
        var factoryField = AccessTools.Field(typeof(GameObjectFactory), "_Factory");
        var previousFactory = factoryField.GetValue(null);
        try
        {
            var parts = new Dictionary<string, BodyPartType>
            {
                ["Arm"] = new BodyPartType("Arm"),
                ["Hand"] = new BodyPartType("Hand"),
                ["Hands"] = new BodyPartType("Hands"),
                ["Left arm"] = new BodyPartType("Left arm"),
                ["CustomPart"] = new BodyPartType("CustomPart", Name: "opal fin"),
            };
            bodyParts.SetValue(null, parts);
            var factory = new GameObjectFactory();
            var claw = new GameObjectBlueprint { Name = "FixtureClaw" };
            claw.Parts["Render"] = new GamePartBlueprint("Render")
            {
                Parameters = new Dictionary<string, string> { ["DisplayName"] = "spotted claw" },
            };
            factory.Blueprints[claw.Name] = claw;
            factoryField.SetValue(null, factory);
            var arms = new ArmsOnEquip { Pairs = 2 };
            string DescribeArms()
            {
                var description = new GetShortDescriptionEvent();
                arms.HandleEvent(description);
                return description.Postfix.ToString();
            }
            Check(DescribeArms() == (chinese ? "\n{{rules|增加 4 条手臂" + StatusMark + "}}" : "\n{{rules|Grants 4 arms}}"),
                "Added arm description lost a count or original markup: " + DescribeArms());
            arms.DefaultHandBehavior = claw.Name;
            Check(DescribeArms() == (chinese ? "\n{{rules|增加 4 条手臂（末端带斑纹爪）" + StatusMark + "}}"
                    : "\n{{rules|Grants 4 arms with spotted claws}}"),
                "Added arm description lost its hand type or original markup: " + DescribeArms());
            var slot = new GameObjectBodyPartUnit { Type = "Left arm" };
            Check(slot.GetDescription() == (chinese ? "额外的左侧手臂装备部位" + StatusMark : "Extra left arm slot"),
                "The original added-slot description lost its side or fallback: " + slot.GetDescription());
            slot.Type = "CustomPart";
            Check(slot.GetDescription().Contains("opal fin") && slot.Type == "CustomPart", "An authored body slot was replaced.");
            string marked = (chinese ? "=slot|reviewZhBodySlot=" : "=slot=").StartReplace()
                .SetArgument("slot", "{{Y|right hand}}").ToString();
            Check(marked == (chinese ? "{{Y|右侧手部}}" : "{{Y|right hand}}"), "Body slot lost its side or color: " + marked);
            System.Console.WriteLine($"Body displays: {(chinese ? "zh" : "en")} five equipment and body slot scenarios.");
        }
        finally
        {
            factoryField.SetValue(null, previousFactory);
            bodyParts.SetValue(null, previousParts);
        }
    }

    private static bool fixtureFactionRankEnabled;

    private static bool FixtureFactionRankSetting(string Name, ref bool __result)
    {
        if (Name != "ShowFacitonRank")
            return true;
        __result = fixtureFactionRankEnabled;
        return false;
    }

    private static void VerifyFactionDetails(bool chinese)
    {
        var patch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.FactionRankTextPatch");
        if (patch == null)
            return;
        Check(PatchProcessor.GetCurrentInstructions(AccessTools.Method(typeof(Faction), nameof(Faction.GetRankText)))
            .Count(op => op.Calls(AccessTools.Method(patch, "DisplayRank"))) == 1, "The stock faction rank binding is absent.");
        var fixture = new Harmony("hallelujahjeff.qud.zh.faction.fixture");
        var setting = AccessTools.Method(typeof(GlobalConfig), nameof(GlobalConfig.GetBoolSetting));
        var prefix = AccessTools.Method(typeof(QuestPreviewProbe), nameof(FixtureFactionRankSetting));
        fixture.Patch(setting, prefix: new HarmonyMethod(prefix));
        var table = AccessTools.Field(typeof(Factions), "FactionTable");
        var previousTable = table.GetValue(null);
        var previousCore = XRLCore.Core;
        var core = Blank<XRLCore>();
        var game = Blank<XRLGame>();
        game.StringGameState = new Dictionary<string, string>();
        game.BooleanGameState = new Dictionary<string, bool>();
        var player = new GameObject { Render = new Render { DisplayName = "Player" } };
        GC.SuppressFinalize(player);
        game.Player = new GamePlayer { _Body = player };
        game.PlayerReputation = new Reputation();
        var bears = new Faction { Name = "Barathrumites", _DisplayName = chinese ? "大熊族" : "Barathrumites" };
        var cult = new Faction { Name = "PlayerCultFixture", _DisplayName = chinese ? "证人会" : "Witnesses" };
        try
        {
            core.Game = game;
            XRLCore.Core = core;
            table.SetValue(null, new Dictionary<string, Faction> { [bears.Name] = bears, [cult.Name] = cult });
            fixtureFactionRankEnabled = true;
            Check(bears.GetRankText() == "", "An absent rank was displayed.");
            foreach (var (key, translation) in new[] { ("apprentice", "学徒"), ("disciple", "门徒"), ("journeyfriend", "旅伴"), ("meyvn", "梅文") })
            {
                game.PlayerReputation.FactionRanks[bears.Name] = key;
                Check(bears.GetRankText() == (chinese ? "你在大熊族的阶位是「" + translation + "」。" + StatusMark
                        : "You hold the rank of " + key + " among them.")
                    && game.PlayerReputation.GetFactionRank(bears.Name) == key, "Wrong faction rank label or rank ID: " + bears.GetRankText());
            }
            fixtureFactionRankEnabled = false;
            Check(bears.GetRankText() == "", "The original show-rank option was ignored.");
            foreach (var (term, translation) in new[] { ("sultan", "苏丹"), ("freeholder", "自由民"), ("authored term", "authored term") })
            {
                game.StringGameState["SultanTerm"] = term;
                string text = Faction.GetPreferredSecretDescription(cult.Name);
                Check(chinese ? text.Contains("想交换有关他们崇拜的" + translation + "的秘密")
                    && text.EndsWith(StatusMark, StringComparison.Ordinal) && text.Split(new[] { StatusMark }, StringSplitOptions.None).Length == 2
                    : text.Contains("interested in trading secrets about the " + term + " they worship"),
                    "The original secret branches lost their term, group order, or final marker: " + text);
            }
            System.Console.WriteLine($"Faction screens: {(chinese ? "zh" : "en")} nine native rank and secret scenarios.");
        }
        finally
        {
            table.SetValue(null, previousTable);
            XRLCore.Core = previousCore;
            fixture.Unpatch(setting, prefix);
        }
    }
}
