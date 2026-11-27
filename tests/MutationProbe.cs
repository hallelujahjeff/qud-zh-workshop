using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Xml.Linq;
using HarmonyLib;
using HallelujahJeff.QudZhWorkshopProbe;
using HistoryKit;
using Newtonsoft.Json;
using Qud.API;
using XRL;
using XRL.Core;
using XRL.Blueprints;
using XRL.CharacterBuilds.Qud;
using XRL.Collections;
using XRL.Liquids;
using XRL.Liquids.Parts;
using XRL.Rules;
using XRL.Templates;
using XRL.UI;
using XRL.World;
using XRL.World.Anatomy;
using XRL.World.Capabilities;
using XRL.World.Parts;
using XRL.World.Parts.Mutation;
using XRL.World.Text;
using XRL.World.ZoneBuilders;
using Strings = XRL.Language.Strings;

internal static partial class QuestPreviewProbe
{
    private static BodyPartType selectedGrowthType;
    private static BodyPart growthAttachment;
    private static List<string> growthNotices;

    private static bool SelectGrowthType(bool IncludeVariants, bool? RequireAppendage, bool? RequireAbstract,
        bool RequireLiveCategory, int[] IncludeCategories, int[] ExcludeCategories, bool UseChimeraWeight, ref BodyPartType __result)
    {
        Check(IncludeVariants && RequireAppendage == true && RequireAbstract == false && RequireLiveCategory
            && IncludeCategories == null && ExcludeCategories == null && UseChimeraWeight,
            "The normal chimeric selector arguments changed.");
        __result = selectedGrowthType;
        return false;
    }

    private static bool CaptureChimericGrowth(string Msg, char Color, bool FromDialog, bool UsePopup, bool AlwaysVisible)
    {
        Check(Color == ' ' && FromDialog && !UsePopup && !AlwaysVisible && (growthAttachment.Parts?.Count ?? 0) == 0,
            "The normal chimeric notice channel or order changed.");
        growthNotices.Add(Msg);
        return false;
    }

    private static bool SupplyGrowthChance(string Name, int Default, ref int __result)
    {
        if (Name is not ("ChimericBodyPartStandardChance" or "ChimericBodyPartMirrorChance"))
            return true;
        __result = Default;
        return false;
    }

    private static void VerifyChimericGrowth(bool chinese, string stock, string directory, XRLCore core)
    {
        var method = AccessTools.DeclaredMethod(typeof(Mutations), nameof(Mutations.AddChimericBodyPart));
        var display = AccessTools.DeclaredMethod(typeof(ChimericGrowthMessagePatch), "Display");
        Check(PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(display)) == 1,
            "The three chimeric sentence forms did not bind at the common stock display.");
        var roots = (Dictionary<string, List<DataFile>>)AccessTools.Field(typeof(DataManager), "XMLFilesByRoot").GetValue(null);
        bool hadRoot = roots.Remove("bodies", out var priorBodies);
        var caches = new[] { "_BodyPartTypeTable", "_BodyPartTypeList", "_AnatomyTable", "_AnatomyList" }
            .Select(name => AccessTools.DeclaredField(typeof(Anatomies), name)).ToArray();
        var priorCaches = caches.Select(field => field.GetValue(null)).ToArray();
        var priorPlayer = core.Game.Player;
        var priorRnd = Stat.Rnd;
        var priorRand = Stat.Rand;
        var fixture = new Harmony("hallelujahjeff.qud.zh.chimeric-growth.fixture");
        try
        {
            AccessTools.DeclaredMethod(typeof(DataManager), "CacheFile").Invoke(null, new object[] { Path.Combine(stock, "Bodies.xml"), null });
            AccessTools.DeclaredMethod(typeof(Anatomies), "Init").Invoke(null, null);
            var selected = Anatomies.GetBodyPartTypeSelector(UseChimeraWeight: true).Keys.ToArray();
            Check(selected.Length > 20 && selected.Any(type => type.Mass == true) && selected.Any(type => type.Plural == true),
                "The stock chimeric anatomy census omitted a sentence form.");
            void Prefix(System.Reflection.MethodBase target, string name) => fixture.Patch(target,
                prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), name)));
            Prefix(AccessTools.DeclaredMethod(typeof(Anatomies), nameof(Anatomies.GetRandomBodyPartType)), nameof(SelectGrowthType));
            Prefix(AccessTools.DeclaredMethod(typeof(GlobalConfig), nameof(GlobalConfig.GetIntSetting)), nameof(SupplyGrowthChance));
            Prefix(AccessTools.DeclaredMethod(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.EmitMessage), new[] {
                typeof(string), typeof(char), typeof(bool), typeof(bool), typeof(bool), typeof(GameObject), typeof(GameObject), typeof(string),
            }), nameof(CaptureChimericGrowth));
            Stat.Rnd = new Random(327);
            Stat.Rand = new Random(912);
            using var rows = new StreamWriter(Path.Combine(directory, "harmony-chimeric-growth-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (BodyPartType type in selected)
            {
                selectedGrowthType = type;
                foreach (string route in new[] { "player", "npc", "silent" })
                {
                    bool isPlayer = route != "npc";
                    bool silent = route == "silent";
                    var actor = CookbookObject("Chimera fixture", chinese ? "白岩" : "White Stone");
                    actor.SetIntProperty("ProperNoun", 1);
                    core.Game.Player = isPlayer ? new GamePlayer { _Body = actor } : priorPlayer;
                    var mutations = new Mutations { ParentObject = actor };
                    var body = new Body { ParentObject = actor };
                    var attachmentType = Anatomies.GetBodyPartType(string.IsNullOrEmpty(type.UsuallyOn) ? "Body" : type.UsuallyOn);
                    Check(attachmentType != null, "The stock attachment type is unknown: " + type.Type);
                    growthAttachment = body._Body = new BodyPart(attachmentType, body);
                    growthNotices = new List<string>();
                    string form = type.Mass == true ? "mass" : type.Plural == true ? "plural" : "single";
                    string oldReference = form == "mass" ? "Some " + type.Name : form == "plural" ? "A set of " + type.Name
                        : XRL.Language.Grammar.A(type.Name, Capitalize: true);
                    string oldPossessive = isPlayer ? "your" : XRL.Language.Grammar.MakePossessive(actor.the + actor.ShortDisplayName);
                    string expected = oldReference + " grows out of " + oldPossessive + " " + growthAttachment.GetOrdinalName() + "!";
                    BodyPart part = mutations.AddChimericBodyPart(silent, "Chimera", growthAttachment);
                    Check(part != null && part.ParentPart == growthAttachment && growthAttachment.Parts.Single() == part
                        && part.ParentBody == body && part.Type == type.FinalType && part.Manager == "Chimera",
                        "The chimeric notification altered the part or attachment: " + type.Type + " / " + part?.Type);
                    string text = growthNotices.SingleOrDefault();
                    string plain = text == null ? null : ConsoleLib.Console.Markup.Strip(text);
                    if (silent)
                        Check(text == null, "Silent growth emitted a notice.");
                    else if (chinese)
                    {
                        string growth = form == "mass" ? "上长出了一些" : form != "plural" ? "上新长出了"
                            : type.Type is "Feet" or "Legs" ? "上长出了一双" : "上长出了一组";
                        Check(plain != null && plain.StartsWith((isPlayer ? "你的" : "白岩的"), StringComparison.Ordinal)
                            && plain.Contains(growth) && !plain.Contains("一组双")
                            && plain.EndsWith("！" + StatusMark) && !plain.Any(c => c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z'),
                            "The chimeric template left a fragment untranslated: " + type.Type + " / " + route + " / " + text);
                    }
                    else
                        Check(text == expected, "English chimeric growth changed: " + type.Type + " / " + text + " / " + expected);
                    rows.WriteLine(JsonConvert.SerializeObject(new
                    {
                        type = type.Type, actualType = part.Type, attachment = growthAttachment.Type, route, form, text,
                        children = part.Parts?.Select(child => child.Type).ToArray(), part.Manager,
                        random = Stat.Rnd.Next(), option = Stat.Rand.Next(),
                    }));
                }
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            for (int i = 0; i < caches.Length; i++)
                caches[i].SetValue(null, priorCaches[i]);
            roots.Remove("bodies");
            if (hadRoot)
                roots.Add("bodies", priorBodies);
            core.Game.Player = priorPlayer;
            Stat.Rnd = priorRnd;
            Stat.Rand = priorRand;
            selectedGrowthType = null;
            growthAttachment = null;
            growthNotices = null;
        }
        Console.WriteLine("Chimeric growth: stock eligible anatomy, singular/plural/mass, player and NPC text, silent growth and attachment order.");
    }

    private static string MutationRules(MutationEntry row) => string.Join("\t", new object[]
    {
        row.Class, row.Variant, row.Category?.Name, row.Type, row.Cost, row.Maximum, row.MaxLevel, row.Ranked,
        row.Defect, row.Hidden, row.ExcludeFromPool, row.Prerelease, row.Stat, row.Property, row.ForceProperty,
        row.Exclusions, row.Attribute, row.Foreground, row.Detail, row.Tile, row.BiomeTable
    });

    private static void VerifyMutations(bool chinese, string catalogPath, string gameData, string workshop, string auditPath, string archiveFixture)
    {
        string overlay = Path.Combine(Path.GetDirectoryName(catalogPath), "Mutations.QudZh.zh.xml");
        string bundled = Path.Combine(Path.GetDirectoryName(catalogPath), "QudZhBase.Mutations.xml");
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

        void Load(bool includeWorkshop, bool includePreview, bool includeBundled = false)
        {
            roots.Remove("mutations");
            foreach (string name in files)
            {
                cacheFile.Invoke(null, new object[] { Path.Combine(gameData, name), null });
                if (includeWorkshop)
                    cacheFile.Invoke(null, new object[] { Path.Combine(workshop, name), mod });
            }
            if (includeBundled)
                cacheFile.Invoke(null, new object[] { bundled, preview });
            if (includePreview)
                cacheFile.Invoke(null, new object[] { overlay, preview });
            sort.Invoke(null, null);
            var paths = roots["mutations"];
            Check(paths.Any(file => file.Path == overlay) == (includePreview && chinese),
                "Mutation XML registered for the wrong language.");
            Check(paths.Any(file => file.Path == bundled) == (includeBundled && chinese),
                "Bundled mutation XML registered for the wrong language.");
            if (includePreview && chinese)
                Check(paths.Last().Mod == preview, "Mutation increment did not load after the language pack.");
            TemplateFactory.Repository.Clear();
            init.Invoke(null, null);
        }

        Load(false, false);
        var stockRules = MutationFactory.AllMutationEntries().ToDictionary(row => row.Name, MutationRules);
        string original = new UnstableGenome().GetDescription();
        Check(original.Contains("33%") && original.Contains("3 random mutations"), "Stock mutation fixture did not render.");
        if (File.Exists(bundled))
        {
            Load(false, true, includeBundled: true);
            string directory = Path.GetDirectoryName(auditPath);
            WithStandaloneHistorySpice(chinese, catalogPath, gameData, directory,
                (_, mod) => VerifyNativeMutationBearers(chinese, gameData, Path.GetDirectoryName(catalogPath), directory, mod));
            if (archiveFixture != null)
            {
                string baseStrings = Path.Combine(Path.GetDirectoryName(bundled), "QudZhBase.Strings.zh.xml");
                WithProbeStringLayer(chinese, () => new[] { baseStrings },
                    () =>
                    {
                        VerifyMutationNativeArguments(chinese, directory);
                        VerifyArchivedFixedMutationText(chinese, archiveFixture, baseStrings, directory);
                        string levels = Path.Combine(Path.GetDirectoryName(archiveFixture), "archived-mutation-text-fixture.json");
                        if (File.Exists(levels))
                        {
                            RunMutationLevelSamples(chinese, levels, archive: false);
                            RunMutationDescriptionSamples(chinese, levels, archive: false);
                            RunMutationDetailsSamples(chinese, levels, baseStrings, archive: false);
                        }
                    }, preview, standaloneOnly: true);
            }
        }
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
        if (File.Exists(bundled))
            WithStandaloneHistorySpice(chinese, catalogPath, gameData, Path.GetDirectoryName(auditPath),
                (_, _) => VerifyMutationWorkflow(chinese));
        else
            VerifyMutationWorkflow(chinese);
        VerifyRapidAdvancement(chinese);
        VerifyMutationSelectionFallback(chinese);
        if (chinese)
            VerifyStingerMutationSummaries(true);
        File.WriteAllLines(auditPath, audit);
        System.Console.WriteLine("Stock mutation XML: 132 stable entries, " + (audit.Count - 1)
            + " audited text templates, native rendering and language filtering passed.");
    }

    private static void VerifyArchivedFixedMutationText(bool chinese, string archiveFixture, string catalog, string directory)
    {
        var cases = JsonConvert.DeserializeObject<Dictionary<string, string>[]>(File.ReadAllText(
            Path.Combine(Path.GetDirectoryName(archiveFixture), "archived-mutation-fixed-fixture.json")));
        if (cases.Length == 0)
            return;
        var keys = XElement.Load(catalog).Elements("string")
            .Where(node => ((string)node.Attribute("Context"))?.StartsWith("QudNativeReview Mutation ", StringComparison.Ordinal) == true)
            .ToDictionary(node => ((string)node.Attribute("Context"), (string)node.Attribute("ID")),
                node => (string)node.Attribute("Value") ?? node.Value);
        using var output = new StreamWriter(Path.Combine(directory, "harmony-archived-mutation-fixed-" + (chinese ? "zh" : "en") + ".jsonl"));
        var targetTokens = new HashSet<string>();
        foreach (var item in cases)
        {
            string scope = item["mutation_lookup_scope"];
            string raw = System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(item["mutation_lookup_key_base64"]));
            var type = typeof(BaseMutation).Assembly.GetType(item["declaring_type"], throwOnError: true);
            bool level = scope.EndsWith(" LevelText", StringComparison.Ordinal);
            var method = AccessTools.DeclaredMethod(type, level ? nameof(BaseMutation.GetLevelText) : nameof(BaseMutation.GetDescription),
                level ? new[] { typeof(int) } : Type.EmptyTypes);
            string token = method.MetadataToken.ToString("X8");
            Check(token == item["stock_token"] && targetTokens.Add(token)
                && Harmony.GetPatchInfo(method)?.Postfixes.Count(patch => patch.PatchMethod.DeclaringType == typeof(ArchivedMutationFixedTextPatch)) == 1,
                "The verified archived mutation lookup was not attached to one stock method: " + scope);
            var mutation = (BaseMutation)FormatterServices.GetUninitializedObject(type);
            foreach (int argument in level ? new[] { 1, 9 } : new[] { 0 })
            {
                string shown = level ? mutation.GetLevelText(argument) : mutation.GetDescription();
                string expected = chinese ? keys[(scope, raw)] : raw;
                Check(shown == expected && (!chinese || shown != raw), "The original mutation getter did not present its archived text: " + scope + " / " + shown);
                output.WriteLine(JsonConvert.SerializeObject(new { token, scope, raw, level = argument, shown }));
            }
        }
        Console.WriteLine("Fixed mutation text: the original mutation getters reached each binary-matched scoped lookup and preserved English.");
    }

    private static void RunMutationLevelSamples(bool chinese, string fixture, bool archive)
    {
        var bindings = JsonConvert.DeserializeObject<Dictionary<string, string>[]>(File.ReadAllText(fixture));
        var templates = (Dictionary<Type, string>)AccessTools.DeclaredField(typeof(ArchivedMutationLevelTextPatch), "Templates").GetValue(null);
        string name = (archive ? "archive" : "harmony") + "-mutation-level-" + (chinese ? "zh" : "en") + ".jsonl";
        using var output = new StreamWriter(Path.Combine(Path.GetDirectoryName(fixture), name));
        foreach (var (type, key) in templates.OrderBy(pair => pair.Key.Name))
        {
            string scope = "QudNativeReview Mutation " + type.Name + " LevelText";
            var binding = bindings.Single(row => row["first"] == scope && row["second"] == key);
            var target = AccessTools.DeclaredMethod(type, nameof(BaseMutation.GetLevelText), new[] { typeof(int) });
            string token = binding["stock_token"];
            if (!archive)
                Check(token == target.MetadataToken.ToString("X8") && Harmony.GetPatchInfo(target)?.Prefixes.Count(patch =>
                    patch.PatchMethod.DeclaringType == typeof(ArchivedMutationLevelTextPatch)) == 1,
                    "The tested archive tooltip did not bind to one stock method: " + scope);
            foreach (string scenario in new[] { "default", "configured" })
            {
                var mutation = (BaseMutation)Activator.CreateInstance(type);
                int current = scenario == "default" ? 3 : 7;
                mutation.Level = current;
                if (scenario == "configured" && mutation is MagneticPulse pulse)
                    pulse.Cooldown = 1;
                if (scenario == "configured" && mutation is FreezeBreath frost)
                    frost.Range = 12;
                foreach (int level in mutation is MultiHorns ? Enumerable.Range(0, 13) : new[] { 1, 2, 3, 7, 10 })
                {
                    string shown = mutation.GetLevelText(level);
                    Check(mutation.Level == current && !string.IsNullOrEmpty(shown), "The mutation tooltip changed the level or returned no text: " + scope);
                    output.WriteLine(JsonConvert.SerializeObject(new { token, scope, key, scenario, current, level, shown }));
                }
            }
        }
        Console.WriteLine((archive ? "Archive mutation level text" : "Harmony mutation level text")
            + ": original getters rendered current and preview levels, optional text and configured range and cooldown.");
    }

    private static void VerifyMutationNativeArguments(bool chinese, string directory)
    {
        var blueprintField = AccessTools.DeclaredField(typeof(GameObjectFactory), "_Factory");
        var factionField = AccessTools.DeclaredField(typeof(Factions), "FactionTable");
        var prior = (blueprintField.GetValue(null), factionField.GetValue(null), Gender.Genders, Gender.DefaultNonspecific);
        var factory = new GameObjectFactory();
        string bill = chinese ? "扁喙" : "duck bill";
        string prong = chinese ? "琥珀角" : "amber prong";
        foreach (var (id, name, gender) in new[] { ("Beak Bill", bill, "neuter"), ("Horns Spiral", prong, "neuter") })
        {
            var blueprint = new GameObjectBlueprint { Name = id, Tags = new Dictionary<string, string> { ["Gender"] = gender } };
            blueprint.Parts["Render"] = new GamePartBlueprint("Render") { Parameters = new Dictionary<string, string> { ["DisplayName"] = name } };
            factory.Blueprints.Add(id, blueprint);
        }
        try
        {
            blueprintField.SetValue(null, factory);
            factionField.SetValue(null, new Dictionary<string, Faction> {
                ["Birds"] = new Faction("Birds", DisplayName: chinese ? "鸟类" : "birds"),
                ["Antelopes"] = new Faction("Antelopes", DisplayName: chinese ? "羚羊" : "antelopes"),
                ["Goatfolk"] = new Faction("Goatfolk", DisplayName: chinese ? "羊人" : "goatfolk"),
            });
            Gender.Genders = new StringMap<Gender> {
                ["plural"] = new Gender("plural", _Plural: true),
                ["neuter"] = Gender.DefaultNonspecific = new Gender("neuter"),
            };
            using var output = new StreamWriter(Path.Combine(directory, "harmony-native-mutation-arguments-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (bool variant in new[] { false, true })
            {
                var beak = new Beak { Variant = variant ? "Beak Bill" : null };
                var beakStats = new StatCollector { mode = "mutation description" };
                beak.CollectStats(beakStats, 1);
                string beakName = beakStats.Get("BeakName");
                string beakText = beak.GetDescription();
                string shownBeak = variant ? bill : chinese ? "鸟喙" : "beak";
                Check(beakName == (variant ? bill : "beak") && beakText.Contains(shownBeak)
                    && (!chinese || beakText.Contains("鸟类") && !beakText.Contains("beak")),
                    "The beak description lost its native name branch: " + beakText);
                output.WriteLine(JsonConvert.SerializeObject(new { route = "beak", variant, raw = beakName, description = beakText }));

                var horns = new Horns { BaseLevel = 3, Variant = variant ? "Horns Spiral" : null };
                var hornStats = new StatCollector { mode = "mutation leveltext" };
                horns.CollectStats(hornStats, 5);
                var noun = (XRL.World.Text.GenderedNoun)hornStats.GameTextArguments["horns"];
                string hornText = horns.GetDescription();
                string current = horns.GetLevelText(3), next = horns.GetLevelText(5);
                string shownHorns = variant ? prong : chinese ? "犄角" : "Horns";
                Check(chinese ? (new[] { hornText, current, next }).All(text => text.Contains(shownHorns) && !text.Contains("Horns"))
                    : (new[] { hornText, current, next }).All(text => text.IndexOf(shownHorns, StringComparison.OrdinalIgnoreCase) >= 0),
                    "The horn templates lost their description or level name: " + hornText + " / " + next);
                Check(noun.Name == (variant ? prong : "Horns") && noun.Pronouns.Plural != variant
                    && current.Contains(chinese ? "可能使对手流血" : "Goring attacks may cause bleeding")
                    && next.Contains(chinese ? "流血强度提高" : "Increased bleeding save difficulty and intensity")
                    && next.Contains(horns.GetBaseDamage(5)) && hornStats.Get("AV") == horns.GetAV(5).ToString(),
                    "The original horn text changed its plurality, damage or level branch: " + next);
                output.WriteLine(JsonConvert.SerializeObject(new { route = "horns", variant, raw = noun.Name, plural = noun.Pronouns.Plural,
                    description = hornText, current, next, dice = hornStats.Get("Damage"), av = hornStats.Get("AV") }));
            }

            var sunder = new SunderMind { BaseLevel = 3 };
            var sunderStats = new StatCollector { mode = "mutation leveltext" };
            sunder.CollectStats(sunderStats, 3);
            string level = sunder.GetLevelText(3);
            string custom = Template.Get("Mutation", "Sunder Mind", "LevelText").Build(stats =>
            {
                sunder.CollectStats(stats, 3);
                stats.Set("Range", "{{G|fixture range}}");
            }, "mutation leveltext");
            Check(sunderStats.Get("Range") == "sight" && level.Contains(chinese ? "范围：视野内" : "Range: sight")
                && level.Contains(sunderStats.Get("DamageIncrement")) && custom.Contains("{{G|fixture range}}"),
                "The original Sunder Mind mutation range did not reach the active template: " + level);
            output.WriteLine(JsonConvert.SerializeObject(new { route = "sunder", variant = false, raw = sunderStats.Get("Range"),
                level, custom, dice = sunderStats.Get("DamageIncrement"), cooldown = sunderStats.Get("Cooldown") }));
        }
        finally
        {
            blueprintField.SetValue(null, prior.Item1);
            factionField.SetValue(null, prior.Item2);
            Gender.Genders = prior.Item3;
            Gender.DefaultNonspecific = prior.Item4;
        }
        Console.WriteLine("Native mutation arguments: original beak and horns names, plural variants, and Sunder Mind range reached the mutation templates.");
    }

    private static void RunMutationDescriptionSamples(bool chinese, string fixture, bool archive)
    {
        var bindings = JsonConvert.DeserializeObject<Dictionary<string, string>[]>(File.ReadAllText(fixture));
        string name = (archive ? "archive" : "harmony") + "-mutation-description-" + (chinese ? "zh" : "en") + ".jsonl";
        using var output = new StreamWriter(Path.Combine(Path.GetDirectoryName(fixture), name));
        var liquid = AccessTools.DeclaredField(typeof(LiquidSpitter), "_LiquidName");
        void Read(Type type, BaseMutation mutation, string scenario, string input)
        {
            string scope = "QudNativeReview Mutation " + type.Name + " Description";
            var binding = bindings.Single(row => row["first"] == scope);
            var target = AccessTools.DeclaredMethod(type, nameof(BaseMutation.GetDescription), Type.EmptyTypes);
            string token = binding["stock_token"];
            if (!archive)
                Check(token == target.MetadataToken.ToString("X8") && Harmony.GetPatchInfo(target)?.Postfixes.Count(patch =>
                    patch.PatchMethod.DeclaringType == typeof(ArchivedMutationDescriptionPatch)) == 1,
                    "The tested archive description did not bind to one stock method: " + scope);
            string shown = mutation.GetDescription();
            Check((mutation is Belcher belcher ? belcher.Description : mutation is LiquidSpitter ? (string)liquid.GetValue(mutation) : null) == input,
                "Opening the original mutation description changed its configured data: " + scope);
            output.WriteLine(JsonConvert.SerializeObject(new { token, scope, key = binding["second"], scenario, input, shown }));
        }

        var urchins = new UrchinBelcher();
        Read(typeof(Belcher), urchins, "stock", urchins.Description);
        Read(typeof(Belcher), new Belcher { Description = "{{G|A custom description.}}" }, "custom", "{{G|A custom description.}}");
        Read(typeof(Belcher), new Belcher(), "unset", null);
        Read(typeof(LeyShifting), new LeyShifting(), "stock", null);
        foreach (var (scenario, text) in new[] { ("plain", chinese ? "酸液" : "acid"),
            ("colored", chinese ? "&C盐水^k" : "&Csalt water^k"),
            ("nested", chinese ? "{{G|冰水}}与{{Y|油}}" : "{{G|ice water}} and {{Y|oil}}") })
        {
            var mutation = new LiquidSpitter();
            liquid.SetValue(mutation, text);
            Read(typeof(LiquidSpitter), mutation, scenario, text);
        }
        Console.WriteLine((archive ? "Archive mutation descriptions" : "Harmony mutation descriptions")
            + ": original getters preserve custom descriptions, liquid markup and saved fields.");
    }

    private sealed class DetailsFixtureMutation : BaseMutation
    {
        internal string Description;
        internal string Current;
        internal string Next;
        internal bool ReviewFallback;
        internal readonly List<int> Requested = new();

        public override string GetDescription() => ReviewFallback ? MutationWorkflowText.Fallback(Description) : Description;

        public override string GetLevelText(int level)
        {
            Requested.Add(level);
            string value = level == BaseLevel ? Current : Next;
            return ReviewFallback ? MutationWorkflowText.Fallback(value) : value;
        }
    }

    private static void RunMutationDetailsSamples(bool chinese, string fixture, string baseStrings, bool archive)
    {
        if (archive && chinese)
        {
            var headings = XElement.Load(baseStrings).Elements("string").Where(node =>
                (string)node.Attribute("QudL10nScoped") == "true"
                && ((string)node.Attribute("Context"))?.StartsWith("DelegatesMutations ", StringComparison.Ordinal) == true
                && ((string)node.Attribute("Context")).EndsWith(" =mutation.details= replacer", StringComparison.Ordinal)).ToArray();
            Check(headings.Length == 2, "Missing the current and next rank headings used by the archived details delegate.");
            using var xml = new XmlDataHelper(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(
                new XElement("strings", new XAttribute("Encoding", "utf-8"), headings).ToString())));
            XRL.Language.StringsLoader.HandleStringsNode(xml);
        }
        string name = (archive ? "archive" : "harmony") + "-mutation-details-" + (chinese ? "zh" : "en") + ".jsonl";
        using var output = new StreamWriter(Path.Combine(Path.GetDirectoryName(fixture), name));
        const string placeholder = "<description>";
        const string missingCurrent = "<Does level 3 stuff>", missingNext = "<Does level 4 stuff>";
        string current = chinese ? "本级 {{Y|3}}〔第2轮〕 \n" : "Current {{Y|3}}〔第2轮〕 \n";
        string next = chinese ? "下级 {{G|4}}〔本轮〕\n" : "Next {{G|4}}〔本轮〕\n";
        var unlisted = new BaseMutation { BaseLevel = 3 };
        AccessTools.Field(typeof(BaseMutation), "_Entry").SetValue(unlisted, new MutationEntry { Name = "Unlisted detail fixture" });
        foreach (bool shortView in new[] { false, true })
        {
            string key = shortView ? "=mutation.details:short=" : "=mutation.details=";
            string scope = shortView ? "CharacterStatusScreen MutationDetailsShort" : "CharacterStatusScreen MutationDetails";
            string Render(BaseMutation mutation) => Strings._T(scope, key).SetArgument("mutation", mutation).ToString();
            string native = Render(unlisted);
            output.WriteLine(JsonConvert.SerializeObject(new { route = "native fallback", shortView, shown = native }));
            foreach (var (route, description, levelText, previewText) in new[] {
                ("complete", chinese ? "说明〔本轮〕\n" : "Description〔本轮〕\n", current, next),
                ("next only", placeholder, missingCurrent, next),
                ("current only", placeholder, current, missingNext),
                ("null title", (string)null, "", next),
            })
            {
                var mutation = new DetailsFixtureMutation { BaseLevel = 3, Description = description, Current = levelText,
                    Next = previewText, ReviewFallback = chinese && !archive };
                string shown = Render(mutation);
                Check(mutation.Requested.SequenceEqual(new[] { 3, 4 }) && mutation.Description == description && mutation.BaseLevel == 3,
                    "The status details changed the original read order or persistent mutation fields: " + route);
                output.WriteLine(JsonConvert.SerializeObject(new { route, shortView, shown }));
            }
        }
        Console.WriteLine((archive ? "Archive mutation details" : "Harmony mutation details")
            + ": native and test mutation fallbacks reached the original short and full display templates.");
    }

    private static void VerifyNativeMutationBearers(bool chinese, string gameData, string bundle, string directory, ModInfo mod)
    {
        var workflow = AccessTools.DeclaredMethod(typeof(StatusScreen), nameof(StatusScreen.BuyRandomMutation));
        var sharedMutation = AccessTools.DeclaredMethod(typeof(XRL.Annals.SharedMutation), nameof(XRL.Annals.SharedMutation.Generate));
        var getBearer = AccessTools.DeclaredMethod(typeof(BaseMutation), nameof(BaseMutation.GetBearerDescription));
        Check(PatchProcessor.GetCurrentInstructions(workflow).Count(op => op.Calls(getBearer)) == 2
            && PatchProcessor.GetCurrentInstructions(sharedMutation).Count(op => op.Calls(getBearer)) == 1,
            "The original mutation workflows stopped consuming bearer descriptions.");

        var factionTable = AccessTools.DeclaredField(typeof(Factions), "FactionTable");
        var muralInstance = AccessTools.DeclaredField(typeof(PlayerMuralGameState), "_Instance");
        var objectFactory = AccessTools.DeclaredField(typeof(GameObjectFactory), "_Factory");
        var genericMutations = AccessTools.DeclaredField(typeof(Mutations), "GenericMutations");
        var priorFactory = objectFactory.GetValue(null);
        var priorGeneric = genericMutations.GetValue(null);
        var prior = (Core: XRLCore.Core, SultanNotes: JournalAPI.SultanNotes, NotesByID: JournalAPI.NotesByID,
            WorldRandom: Stat.Rnd, ChoiceRandom: Stat.Rand, HistoryRandom: Stat.Rnd4, Accomplishments: JournalAPI.Accomplishments,
            Factions: factionTable.GetValue(null), Murals: muralInstance.GetValue(null), History: HistoricStringExpander.nullHistory,
            Pronouns: PronounSet.DefaultPlayer, Genders: Gender.Genders, Neuter: Gender.DefaultNeuter);
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.StringGameState = new Dictionary<string, string>();
        var player = new GameObject { Render = new Render { DisplayName = chinese ? "旅人" : "traveler", Tile = "player.bmp" },
            GenderName = "neuter", PronounSetName = "" };
        GC.SuppressFinalize(player);
        player.SetBlueprint(new GameObjectBlueprint { Name = "CodaBearerFixture" });
        core.Game.PlayerName = player.Render.DisplayName;
        core.Game.Player = new GamePlayer { _Body = player };
        var cult = new Faction("PlayerCult");
        var muralState = new PlayerMuralGameState();
        try
        {
            XRLCore.Core = core;
            factionTable.SetValue(null, new Dictionary<string, Faction> { [cult.Name] = cult });
            muralInstance.SetValue(null, muralState);
            objectFactory.SetValue(null, CreateGasBlueprintFixture(gameData));
            genericMutations.SetValue(null, new StringMap<BaseMutation>());
            Gender.Genders = new StringMap<Gender> { ["neuter"] = Gender.DefaultNeuter = new Gender("neuter") };
            PronounSet.DefaultPlayer = new PronounSet(
                _Subjective: "they", _Objective: "them", _PossessiveAdjective: "their");
            using var output = new StreamWriter(Path.Combine(directory, "harmony-mutation-bearers-" + (chinese ? "zh" : "en") + ".jsonl"));
            var domains = ((Newtonsoft.Json.Linq.JObject)HistoricSpice.root["elements"]).Properties()
                .Where(property => property.Value["quality"] != null).Select(property => property.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray();
            int index = 0;
            foreach (var entry in MutationFactory.AllMutationEntries().Where(row => !string.IsNullOrEmpty(row.Snippet))
                .OrderBy(row => row.Name, StringComparer.Ordinal))
            {
                var part = entry.CreateInstance();
                if (part == null)
                    continue;
                string snippet = part.GetBearerDescription();
                string domain = domains[index++ % domains.Length];
                string quality = $"<spice.elements.{domain}.quality.!random>";
                const string opening = "<spice.commonPhrases.oneStarryNight.!random.capitalize>";
                string possessive = XRL.Language.Grammar.MakePossessive(player.Render.DisplayName);
                string rawGospel = $"While wandering under the salt sun, =name= stumbled upon a clan of {snippet}. Because of {possessive} {quality}, they accepted them into their fold and taught them their secrets.";
                string rawMural = $"{opening}, =name= manifested a latent power inside them and joined the divine ranks of {snippet}.";
                string gospel = MutationWorkflowText.RenderGospel(rawGospel);
                string mural = MutationWorkflowText.RenderMural(rawMural);
                Check(gospel.Contains(snippet) && mural.Contains(snippet) && (chinese || (gospel == rawGospel && mural == rawMural)),
                    "A mutation bearer description was lost in an accomplishment frame: " + entry.Name);

                Stat.Rnd = new Random(3);
                Stat.Rand = new Random(13);
                Stat.Rnd4 = new Random(23);
                var history = new History(0, new Random(31));
                core.Game.sultanHistory = history;
                HistoricStringExpander.nullHistory = new History(0, new Random(41));
                var resheph = history.CreateEntity("resheph-fixture", 0);
                resheph.ApplyEvent(new XRL.Annals.SetEntityProperties(new Dictionary<string, string> {
                    ["Resheph"] = "true", ["flipYear"] = "100",
                }, new Dictionary<string, string>()));
                JournalAPI.SultanNotes = new List<JournalSultanNote>();
                JournalAPI.NotesByID = new StringMap<IBaseJournalEntry>();
                JournalAPI.Accomplishments = new List<JournalAccomplishment>();
                long time = Calendar.TurnsPerYear * 10;
                JournalAPI.AddAccomplishment(chinese ? "你的基因组失稳。" : "Your genome destabilized.",
                    HistoricStringExpander.ExpandString(mural), gospel, muralCategory: MuralCategory.BodyExperienceGood,
                    time: time, revealed: false);
                var accomplishment = JournalAPI.Accomplishments.Single();
                muralState.SetAccomplishments(JournalAPI.Accomplishments);
                var entity = VillageCoda.GenerateSultanEntity(player);
                var note = JournalAPI.SultanNotes.Single();
                var recorded = entity.events.Single(item => item.id == note.EventID);
                string revealed = recorded.GetEventProperty("gospel");
                Check(note.Text == accomplishment.GospelText && revealed == note.Text && note.SultanID == entity.id
                    && revealed.Contains(snippet) && accomplishment.MuralText.Contains(snippet)
                    && recorded.GetEventProperty("NoteID") == "CodaSultanGospel1"
                    && note.ID == "CodaSultanGospel1" && recorded.year == 100 + Calendar.GetYear(time),
                    $"Coda bearer {entry.Name}: {recorded.year}/{100 + Calendar.GetYear(time)}, "
                    + $"{recorded.GetEventProperty("NoteID")}/{note.ID}, {note.SultanID}/{entity.id}, "
                    + $"event={revealed}, note={note.Text}, expected={gospel}");
                string journal = note.GetDisplayText();
                Check(journal == revealed && revealed.Contains(player.Render.DisplayName)
                    && (!chinese || (!revealed.Contains("<spice") && !revealed.Contains(StatusMark))),
                    "The journal lost the native Coda gospel linkage: " + journal);
                output.WriteLine(JsonConvert.SerializeObject(new
                {
                    entry.Name, bound = part.GetMutationEntry().Name, snippet, domain, gospel, revealed, journal,
                    mural = accomplishment.MuralText, year = recorded.year, note.ID,
                    world = Stat.Rnd.Next(), choice = Stat.Rand.Next(), history = Stat.Rnd4.Next(), text = history.r.Next(),
                    muralRandom = HistoricStringExpander.nullHistory.r.Next(),
                }));
            }
            WithProbeStringLayer(chinese, () => new[] { Path.Combine(bundle, "QudZhBase.Strings.zh.xml") },
                () => VerifyConfiguredCodaItems(chinese, gameData, bundle, directory, core.Game, player, muralState), mod);
        }
        finally
        {
            (XRLCore.Core, JournalAPI.SultanNotes, JournalAPI.NotesByID, Stat.Rnd, Stat.Rand, Stat.Rnd4) =
                (prior.Core, prior.SultanNotes, prior.NotesByID, prior.WorldRandom, prior.ChoiceRandom, prior.HistoryRandom);
            JournalAPI.Accomplishments = prior.Accomplishments;
            HistoricStringExpander.nullHistory = prior.History;
            PronounSet.DefaultPlayer = prior.Pronouns;
            Gender.Genders = prior.Genders;
            Gender.DefaultNeuter = prior.Neuter;
            factionTable.SetValue(null, prior.Factions);
            muralInstance.SetValue(null, prior.Murals);
            objectFactory.SetValue(null, priorFactory);
            genericMutations.SetValue(null, priorGeneric);
        }
        Console.WriteLine("Mutation bearers: standalone native mutation XML, selected snippets and Coda journal registration.");
    }

    private static int codaDeferredQueries;
    private static int codaStiltUnlocks;

    private static bool CaptureCodaAchievement(AchievementInfo __instance)
    {
        if (ReferenceEquals(__instance, Achievement.SIX_DAY_STILT))
            codaStiltUnlocks++;
        return false;
    }

    private static bool AllowCodaDeferredSpiceDiagnostic(string Message)
    {
        if (!Message.StartsWith("System.NullReferenceException:", StringComparison.Ordinal)
            || !Message.Contains("HistoricStringExpander.InternalExpandQuery")
            || !Message.Contains("In Progress index:") || !Message.Contains("entity@elements[random]"))
            return true;
        codaDeferredQueries++;
        return false;
    }

    private static void VerifyConfiguredCodaItems(bool chinese, string gameData, string bundle, string directory, XRLGame game,
        GameObject player, PlayerMuralGameState murals)
    {
        string[] taken = { "Ruin of House Isner", "Stopsvaalinn", "Kindrish", "SkybearJetpack", "Cyclopean Prism", "Otherpearl" };
        string[] eaten = { "GenericFace", "PlantFace", "FungusFace" };
        var blueprints = LoadConfiguredNotices(chinese, gameData, Path.Combine(bundle, "QudZhBase.Objects.xml"),
            taken.Concat(eaten).ToHashSet());
        var zone = new Zone(10, 10) { ZoneID = "JoppaWorld.10.10.1.1.11" };
        game.ZoneManager = new ZoneManager { ActiveZone = zone };
        game.RegisteredEvents = EventRegistry.Get();
        game.PlayerReputation = new Reputation();
        var factions = (Dictionary<string, Faction>)AccessTools.DeclaredField(typeof(Factions), "FactionTable").GetValue(null);
        factions.Add("Barathrumites", new Faction("Barathrumites", DisplayName: chinese ? "巴拉瑟姆人" : "Barathrumites"));
        factions.Add("Entropic", new Faction("Entropic", DisplayName: chinese ? "高熵生命体" : "Entropic"));
        game.PlayerReputation.ReputationValues["Barathrumites"] = -250;
        game.PlayerReputation.ReputationValues["Entropic"] = -125;
        var mapNotes = JournalAPI.MapNotes;
        var fixture = new Harmony("qud.zh.coda-configured-accomplishment.probe");
        try
        {
            fixture.Patch(AccessTools.DeclaredMethod(typeof(MetricsManager), nameof(MetricsManager.LogError), new[] { typeof(string) }),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(AllowCodaDeferredSpiceDiagnostic)));
            JournalAPI.MapNotes = new List<JournalMapNote> { new JournalMapNote {
                ID = "coda-item-landmark", Text = chinese ? "石堤" : "Stone Causeway",
                Revealed = true, Category = "Settlements", ZoneID = zone.ZoneID,
            } };
            using var output = new StreamWriter(Path.Combine(directory, "harmony-coda-items-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (string name in taken.Concat(eaten))
            {
                var blueprint = blueprints[name];
                string objectName = blueprint.NamedNodes("part").Single(pair => pair.Key == "Render").Value.Attributes["DisplayName"];
                if (eaten.Contains(name))
                    objectName = objectName.Replace("[limb]", chinese ? "脸皮" : "face", StringComparison.Ordinal);
                var owner = new GameObject { Render = new Render { DisplayName = objectName }, GenderName = "neuter", PronounSetName = "" };
                GC.SuppressFinalize(owner);
                owner.SetBlueprint(new GameObjectBlueprint { Name = name });
                var history = PrepareCodaAccomplishment(game);
                codaDeferredQueries = 0;
                string template;
                if (taken.Contains(name))
                {
                    var part = InitializeConfiguredPart(blueprint, new TakenAccomplishment { ParentObject = owner });
                    template = part.Gospel;
                    part.Trigger(owner);
                    Check(!part.Triggered && JournalAPI.Accomplishments.Count == 0, "The item granted the player accomplishment to an NPC.");
                    part.Trigger(player);
                    part.Trigger(player);
                    Check(part.Triggered, "The original taken item did not trigger its accomplishment.");
                }
                else
                {
                    var part = InitializeConfiguredPart(blueprint, new EatenAccomplishment { ParentObject = owner });
                    template = part.Gospel;
                    var eat = new AfterInventoryActionEvent { Command = "Eat", Actor = owner };
                    part.HandleEvent(eat);
                    Check(!part.Triggered && JournalAPI.Accomplishments.Count == 0, "The eaten item granted the player accomplishment to an NPC.");
                    eat.Actor = player;
                    part.HandleEvent(eat);
                    part.HandleEvent(eat);
                    Check(part.Triggered, "The original eaten item did not trigger its accomplishment.");
                }
                var accomplishment = JournalAPI.Accomplishments.Single();
                murals.SetAccomplishments(JournalAPI.Accomplishments);
                var entity = VillageCoda.GenerateSultanEntity(player);
                var note = JournalAPI.SultanNotes.Single();
                var story = entity.events.Single(item => item.id == note.EventID);
                string gospel = story.GetEventProperty("gospel");
                Check(note.GetDisplayText() == gospel && gospel == accomplishment.GospelText && note.ID == story.GetEventProperty("NoteID"),
                    "The Coda journal or event no longer uses the item accomplishment: " + name);
                output.WriteLine(JsonConvert.SerializeObject(new {
                    name, template, gospel, accomplishment.Text, accomplishment.MuralText, year = story.year, note.ID, codaDeferredQueries,
                    world = Stat.Rnd.Next(), choice = Stat.Rand.Next(), history = Stat.Rnd4.Next(), text = history.r.Next(),
                }));
            }
            VerifyCodaDrinkAndStilt(chinese, gameData, bundle, directory, game, player, murals, zone, fixture);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            JournalAPI.MapNotes = mapNotes;
            codaDeferredQueries = 0;
        }
        Console.WriteLine("Coda configured items: stock taken and eaten handlers, one-time accomplishments, and native journal events.");
    }

    private static History PrepareCodaAccomplishment(XRLGame game)
    {
        Stat.Rnd = new Random(3);
        Stat.Rand = new Random(13);
        Stat.Rnd4 = new Random(23);
        var history = new History(0, new Random(31));
        game.sultanHistory = history;
        game.TimeTicks = Calendar.TurnsPerYear * 10;
        HistoricStringExpander.nullHistory = new History(0, new Random(41));
        var resheph = history.CreateEntity("resheph-fixture", 0);
        resheph.ApplyEvent(new XRL.Annals.SetEntityProperties(new Dictionary<string, string> {
            ["Resheph"] = "true", ["flipYear"] = "100",
        }, new Dictionary<string, string>()));
        JournalAPI.Accomplishments = new List<JournalAccomplishment>();
        JournalAPI.SultanNotes = new List<JournalSultanNote>();
        JournalAPI.NotesByID = new StringMap<IBaseJournalEntry>();
        return history;
    }

    private static Quest LoadCodaStiltQuest(bool chinese, string stock, string overlay)
    {
        const string id = "O Glorious Shekhinah!";
        var roots = (Dictionary<string, List<DataFile>>)AccessTools.Field(typeof(DataManager), "XMLFilesByRoot").GetValue(null);
        bool hadQuests = roots.Remove("quests", out var previous);
        var loaderField = AccessTools.Field(typeof(QuestLoader), "_Loader");
        object oldLoader = loaderField.GetValue(null);
        var cache = AccessTools.DeclaredMethod(typeof(DataManager), "CacheFile");
        var mod = Blank<ModInfo>();
        mod.ID = "hallelujahjeff_qud_zh_harmony_preview";
        mod.Manifest = new ModManifest();
        try
        {
            cache.Invoke(null, new object[] { Path.Combine(stock, "Quests.xml"), null });
            cache.Invoke(null, new object[] { overlay, mod });
            var files = DataManager.GetXMLFilesWithRoot("quests");
            files.Sort();
            Check(files.Count == (chinese ? 2 : 1) && (!chinese || files[1].Path == overlay),
                "The original quest loader did not select the standalone resource by language.");
            var loader = new QuestLoader();
            loaderField.SetValue(null, loader);
            loader.LoadQuests();
            return loader.QuestsByID[id];
        }
        finally
        {
            roots.Remove("quests");
            if (hadQuests)
                roots.Add("quests", previous);
            loaderField.SetValue(null, oldLoader);
        }
    }

    private static void VerifyCodaDrinkAndStilt(bool chinese, string stock, string bundle, string directory, XRLGame game,
        GameObject player, PlayerMuralGameState murals, Zone zone, Harmony fixture)
    {
        using var output = new StreamWriter(Path.Combine(directory, "harmony-coda-drink-stilt-" + (chinese ? "zh" : "en") + ".jsonl"));
        void Record(string route, string template, History history)
        {
            var accomplishment = JournalAPI.Accomplishments.Single();
            murals.SetAccomplishments(JournalAPI.Accomplishments);
            var sultan = VillageCoda.GenerateSultanEntity(player);
            var note = JournalAPI.SultanNotes.Single();
            var story = sultan.events.Single(item => item.id == note.EventID);
            string gospel = story.GetEventProperty("gospel");
            Check(note.GetDisplayText() == gospel && gospel == accomplishment.GospelText && note.ID == story.GetEventProperty("NoteID"),
                "The Coda display diverged from the source accomplishment: " + route);
            output.WriteLine(JsonConvert.SerializeObject(new {
                route, template, gospel, accomplishment.Text, accomplishment.MuralText, year = story.year, note.ID,
                category = accomplishment.MuralCategory.ToString(), weight = accomplishment.MuralWeight.ToString(),
                world = Stat.Rnd.Next(), choice = Stat.Rand.Next(), history = Stat.Rnd4.Next(), text = history.r.Next(),
            }));
        }
        void Skip(System.Reflection.MethodBase method)
            => fixture.Patch(method, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(SkipConsumedUi)));
        Skip(AccessTools.DeclaredMethod(typeof(JournalAccomplishment), nameof(JournalAccomplishment.UpdateScreenshot)));
        Skip(AccessTools.DeclaredMethod(typeof(SoundManager), nameof(SoundManager.PlayUISound)));
        Skip(AccessTools.DeclaredMethod(typeof(ItemNaming), nameof(ItemNaming.Opportunity)));
        fixture.Patch(AccessTools.DeclaredMethod(typeof(AchievementInfo), nameof(AchievementInfo.Unlock)),
            prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(CaptureCodaAchievement)));

        var oldPhysics = player.Physics;
        try
        {
            zone.DisplayName = chinese ? "雾岬" : "Mist Cape";
            player.Physics = new Physics { ParentObject = player, _CurrentCell = zone.GetCell(4, 4) };
            WithNativeLiquidBlueprints(chinese, stock, Path.Combine(bundle, "QudZhBase.Liquids.xml"), () =>
            {
                var history = PrepareCodaAccomplishment(game);
                var blueprint = LiquidBlueprint.Get("Lava");
                var liquid = (BaseLiquid)Activator.CreateInstance(blueprint.Type);
                liquid.Initialize(blueprint.Slug);
                var part = liquid.Parts.OfType<AccomplishmentOnDrink>().Single();
                var vessel = new GameObject { Render = new Render { DisplayName = chinese ? "坩埚" : "crucible" } };
                GC.SuppressFinalize(vessel);
                vessel.SetBlueprint(new GameObjectBlueprint { Name = "CodaLavaVessel" });
                var volume = new LiquidVolume { ParentObject = vessel, Primary = liquid.ID, Volume = 1 };
                var drink = new BaseLiquidPart.DrankEvent { Volume = volume, Target = player, Amount = 1 };
                Check(part.Drank(ref drink) && drink.Target == player && drink.Volume == volume && volume.ParentObject == vessel
                    && drink.Amount == 1 && volume.Volume == 1, "The accomplishment part changed its original drink arguments.");
                Record("Lava", part.GospelText, history);
            });
        }
        finally { player.Physics = oldPhysics; }

        game.Systems = new List<IGameSystem>();
        game.IntGameState = new Dictionary<string, int>();
        game.Int64GameState = new Dictionary<string, long>();
        var stiltHistory = PrepareCodaAccomplishment(game);
        string previousPopup = lastPopup;
        try
        {
            foreach (int alreadyVisited in new[] { 0, 1 })
            {
                var quest = LoadCodaStiltQuest(chinese, stock, Path.Combine(bundle, "QudZhBase.Quests.xml"));
                game.Quests = new StringMap<Quest> { [quest.ID] = quest };
                game.FinishedQuests = new StringMap<Quest>();
                JournalAPI.Accomplishments = new List<JournalAccomplishment>();
                game.SetIntGameState("VisitedSixDayStilt", alreadyVisited);
                codaStiltUnlocks = 0;
                game.FinishQuest(quest.ID);
                game.FinishQuest(quest.ID);
                Check(quest.Finished && game.FinishedQuests[quest.ID] == quest
                    && game.GetIntGameState("VisitedSixDayStilt") == 1
                    && game.GetInt64GameState("QuestFinishedTime_" + quest.ID) == Calendar.TotalTimeTicks
                    && JournalAPI.Accomplishments.Count == 1 - alreadyVisited && codaStiltUnlocks == 1 - alreadyVisited,
                    "The Six Day Stilt finish changed its first-visit or repeat condition.");
                if (alreadyVisited == 0)
                    Record("SixDayStilt", quest.Gospel, stiltHistory);
            }
        }
        finally
        {
            lastPopup = previousPopup;
            codaStiltUnlocks = 0;
        }
        Console.WriteLine("Coda drink and Stilt: native lava resource, first visit and repeat quest gates, and paired Coda records.");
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
        Console.WriteLine("Mutation summary archive: native fallback label, stable selection, variant and count.");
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

    private static string rapidAdvancementTerm;

    private static bool FixtureRapidAdvancementTerm(ref string __result)
    {
        __result = rapidAdvancementTerm;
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
                && lastPopup == Render("你没有可快速提升的生理变异！", "You have no physical " + XRL.Language.Grammar.Pluralize(term) + " to rapidly advance!"),
                "The rapid advancement no-candidate branch changed its prompt or purchase parameters: " + lastPopup);

            var readTerm = AccessTools.DeclaredMethod(typeof(GetMutationTermEvent), nameof(GetMutationTermEvent.GetFor),
                new[] { typeof(GameObject), typeof(BaseMutation) });
            fixture.Patch(readTerm, prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe),
                nameof(FixtureRapidAdvancementTerm))) { priority = Priority.First });
            sheetAnswer = DialogResult.No;
            rapidAdvancementTerm = term;
            lastPopup = null;
            rapidPurchase = default;
            Leveler.RapidAdvancement(1, player);
            Check(lastPopup == null && rapidPurchase == default,
                "Declining the purchase with no candidates changed the original silent branch.");
            sheetAnswer = DialogResult.Yes;
            foreach (var (source, display) in new[] {
                ("mutation", "生理变异"), ("变异", "生理变异"), ("module", "实体模块"), ("模块", "实体模块"),
                ("{{Y|孢晶}}〔本轮〕", "生理{{Y|孢晶}}"),
            })
            {
                rapidAdvancementTerm = source;
                lastPopup = null;
                rapidPurchase = default;
                Leveler.RapidAdvancement(1, player);
                string english = "You have no physical " + XRL.Language.Grammar.Pluralize(source) + " to rapidly advance!";
                Check(lastPopup == Render("你没有可快速提升的" + display + "！", english) && rapidChoice.Title == null
                    && rapidPurchase == (4, false, source),
                    "The empty rapid advancement lost its term-specific text, reveal conditions or English fallback: " + lastPopup);
            }
            Console.WriteLine("Rapid advancement empty archive: mutation and module aliases, authored term color and English.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            rapidAdvancementTerm = null;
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
            ("G", "+ This mutation's rank is increased by 1 due to {{Y|weather chord}}.", "+ 受{{Y|weather chord}}影响，这项变异的等级调整 1 级。"),
            ("R", "+ This mutation's rank is increased by 2 due to your {{R|创伤}}.", "- 受{{R|创伤}}影响，这项变异的等级调整 -2 级。"),
            ("G", "+ Mutation ranks cannot be reduced below 1.", "+ 变异等级最低为 1。"),
            ("R", "- This mutation's rank is capped at 3 due to your level.", "- 受角色等级限制，这项变异的等级最高为 3。"),
        })
            Expect(raw, expected, value => MutationWorkflowText.Reason(color, value));
        VerifyMutationRankExternalTracker(chinese);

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
                    && actual.Contains("<spice.nativeTemplateReview.elements.glass.quality.!random>")
                    && actual.EndsWith(StatusMark, StringComparison.Ordinal) && !actual.Contains("Yal's")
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

    private static void VerifyMutationRankExternalTracker(bool chinese)
    {
        var actor = CookbookObject("Archive rank fixture", "rank fixture");
        var mutations = actor.AddPart(new Mutations { ParentObject = actor }, DoRegistration: false);
        var chord = new AgolgotChord { ParentObject = actor, MultipleArmsID = new Guid("8d2b7c37-c30d-47dc-ae68-55dc04336229") };
        actor.PartsList.Add(chord);
        var arms = new MultipleArms { ParentObject = actor, BaseLevel = 1 };
        const string storedSource = "archived weather chord";
        foreach (Guid id in new[] { chord.MultipleArmsID, Guid.Empty })
        {
            mutations.MutationMods.Add(new Mutations.MutationModifierTracker
            {
                id = id, mutationName = arms.Name, bonus = 1, sourceName = storedSource,
                sourceType = Mutations.MutationModifierTracker.SourceType.External,
            });
        }
        var field = AccessTools.DeclaredField(typeof(GameObjectFactory), "_Factory");
        object saved = field.GetValue(null);
        var factory = new GameObjectFactory();
        var blueprint = new GameObjectBlueprint { Name = chord.Source };
        blueprint.Parts["Render"] = new GamePartBlueprint("Render")
        {
            Parameters = new Dictionary<string, string> { ["DisplayName"] = chinese ? "阿戈尔戈特" : "Agolgot" },
        };
        factory.Blueprints.Add(blueprint.Name, blueprint);
        try
        {
            field.SetValue(null, factory);
            string[] expected = chinese ? new[] {
                "+ 受阿戈尔戈特的弦音影响，这项变异的等级调整 1 级。" + StatusMark,
                "+ 受" + storedSource + "影响，这项变异的等级调整 1 级。" + StatusMark,
            } : new[] {
                "+ This mutation's rank is increased by 1 due to " + storedSource + ".",
                "+ This mutation's rank is increased by 1 due to " + storedSource + ".",
            };
            int level = arms.CalcLevel();
            var reasons = arms.GetLevelCalculations().Where(row => row.temporary).ToArray();
            Check(reasons.Select(row => row.reason).SequenceEqual(expected)
                && reasons.All(row => row.bonus == 1 && row.sigil == '+')
                && arms.CalcLevel() == level && mutations.MutationMods.All(tracker => tracker.sourceName == storedSource),
                "Native mutation rank reasons lost the tracker identity, bonus or stored source.");
            using var rendered = TextBuilder.Get();
            AccessTools.DeclaredMethod(typeof(StatusScreen), "AppendRankBoost").Invoke(null, new object[] { rendered, actor, arms });
            Check(expected.All(text => rendered.ToString().Contains(text)),
                "The native rank popup did not display the matching and unrelated external sources.");
        }
        finally
        {
            field.SetValue(null, saved);
        }
        Console.WriteLine("Mutation rank archive: native external source identity, live chord name, unchanged tracker and English fallback.");
    }
}
