using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using System.Xml.Linq;
using ConsoleLib.Console;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using HistoryKit;
using Qud.API;
using XRL;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Core;
using XRL.Liquids;
using XRL.Liquids.Parts;
using XRL.Language;
using XRL.Rules;
using Strings = XRL.Language.Strings;
using XRL.UI;
using XRL.World;
using XRL.World.Anatomy;
using XRL.World.Capabilities;
using XRL.World.Conversations;
using XRL.World.Effects;
using XRL.World.Parts;
using XRL.World.Quests.GolemQuest;
using XRL.World.Text;
using LiquidSoupSpawner = XRL.Liquids.Parts.SoupSludgeSpawner;

internal static partial class QuestPreviewProbe
{
    private static void VerifyNativeLiquidVocabulary(bool chinese, string stock, string catalog, string auditDirectory)
    {
        string stockPath = Path.Combine(stock, "Liquids.xml");
        string overlayPath = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Liquids.xml");
        WithNativeLiquidBlueprints(chinese, stock, overlayPath, () =>
        {
            var baseline = XElement.Load(stockPath).Elements("liquid").ToArray();
            var selected = XElement.Load(chinese ? overlayPath : stockPath).Elements("liquid")
                .ToDictionary(node => (string)node.Attribute("Name"));
            Check(baseline.Length == 27 && selected.Count == 27 && BlueprintFactory<LiquidBlueprint>.Values.Count == 27,
                "The original liquid loader changed the list of available liquids.");
            using var output = new StreamWriter(Path.Combine(auditDirectory, "harmony-liquid-vocabulary-" + (chinese ? "zh" : "en") + ".jsonl"));
            var registeredLiquids = new StringMap<BaseLiquid>();
            foreach (var definition in baseline)
            {
                string id = (string)definition.Attribute("Name");
                var blueprint = LiquidBlueprint.Get(id);
                var liquid = (BaseLiquid)Activator.CreateInstance(blueprint.Type);
                liquid.Initialize(blueprint.Slug);
                registeredLiquids.Add(liquid.ID, liquid);
                string name = liquid.GetName(null);
                string adjective = liquid.GetAdjective(null);
                Check(ReferenceEquals(liquid.Blueprint, blueprint) && name == (string)selected[id].Element("displayName")
                    && adjective == (string)selected[id].Element("adjective"),
                    $"The native liquid getter did not use its indexed definition for {id}: {name}/{adjective}");
                output.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    id, name, adjective, slug = liquid.ID, type = liquid.GetType().FullName,
                    properties = new { blueprint.FlameTemperature, blueprint.VaporTemperature, blueprint.FreezeTemperature,
                        blueprint.ValuePerDram, blueprint.Combustibility, blueprint.ThermalConductivity, blueprint.ConsiderDangerousToContact,
                        blueprint.ConsiderDangerousToDrink, blueprint.Colors, blueprint.PreparedCookingIngredient },
                }));
            }
            VerifySludgeLiquidAdjectives(registeredLiquids);
            VerifyPureWaterNames(chinese, registeredLiquids, auditDirectory);
        });
        Console.WriteLine("Liquid vocabulary: native language index and blueprint merge, 27 liquids, exact names, adjectives and physical fields.");
    }

    private static void VerifySludgeLiquidAdjectives(StringMap<BaseLiquid> liquids)
    {
        var registry = AccessTools.DeclaredField(typeof(LiquidVolume), "_Liquids");
        object previous = registry.GetValue(null);
        var body = CookbookObject("Sludge adjective fixture", "sludge fixture");
        var sludge = new SoupSludge { ParentObject = body, ComponentLiquids = { "acid", "blood", "cider" } };
        try
        {
            registry.SetValue(null, liquids);
            string[] adjectives = sludge.ComponentLiquids.Select(id => liquids[id].GetAdjective(null)).ToArray();
            var all = new GetDisplayNameEvent { Object = body };
            Check(sludge.HandleEvent(all) && adjectives.All(word => all.DB.TryGetValue(word, out _)),
                "The uncapped sludge name did not use all native liquid adjectives.");
            var capped = new GetDisplayNameEvent { Object = body };
            sludge.MaxAdjectives = 1;
            var random = new Random((The.Game?.Turns ?? 0).GetHashCode());
            string expected = adjectives[random.Next(0, adjectives.Length)];
            Check(sludge.HandleEvent(capped) && capped.DB.TryGetValue(expected, out _)
                && adjectives.Count(word => capped.DB.TryGetValue(word, out _)) == 1,
                "The capped sludge name changed the native selection or the indexed adjective.");
        }
        finally
        {
            registry.SetValue(null, previous);
        }
        Console.WriteLine("Sludge liquid adjectives: native capped random choice and uncapped indexed terms.");
    }

    private static bool FixtureKeepEmptyPrimary(LiquidVolume __instance, ref bool __result)
    {
        Check(__instance.Primary == null && __instance.ComponentLiquids.Count == 1 && __instance.ComponentLiquids.ContainsKey("water"),
            "The defensive primary fixture received an unexpected volume.");
        __result = false;
        return false;
    }

    private static void VerifyPureWaterNames(bool chinese, StringMap<BaseLiquid> liquids, string directory)
    {
        var registry = AccessTools.Field(typeof(LiquidVolume), "_Liquids");
        var prior = registry.GetValue(null);
        var fixture = new Harmony("qudzh.verify.liquid-names.primary-guard");
        try
        {
            registry.SetValue(null, liquids);
            using var rows = new StreamWriter(Path.Combine(directory, "harmony-liquid-water-names-" + (chinese ? "zh" : "en") + ".jsonl"));
            string pure = chinese ? "{{B|淡水}}" : "{{B|fresh water}}";
            string regular = chinese ? "{{B|水}}" : "{{B|water}}";
            var water = liquids["water"];
            Check(water.Parts.OfType<AltNameWhenPure>().Single().Alt == pure && water.GetName(null) == regular,
                "The indexed Water blueprint did not load its separate pure and generic names.");
            foreach (bool mixed in new[] { false, true })
            {
                var volume = new LiquidVolume { Volume = 10, ComponentLiquids = { ["water"] = mixed ? 900 : 1000 } };
                if (mixed)
                    volume.ComponentLiquids["salt"] = 100;
                string rendered = "=volume.liquid.name=".StartReplace().SetArgument("volume", volume).ToString();
                string direct = water.GetName(volume);
                Check(direct == (mixed ? regular : pure) && volume.Primary == "water" && volume.IsPureLiquid() != mixed
                    && (mixed ? rendered.Contains(regular) && !rendered.Contains(pure) : rendered == pure),
                    "The stock liquid-name replacer leaked the pure water name to a mixture: " + rendered);
                rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { route = mixed ? "mixed" : "pure", direct, rendered,
                    primary = volume.Primary, components = volume.ComponentLiquids.Count }));
            }
            // The stock recalculation normally guarantees a primary for one component. Force an empty cache to exercise its defensive branch.
            fixture.Patch(AccessTools.DeclaredMethod(typeof(LiquidVolume), nameof(LiquidVolume.RecalculatePrimary)),
                prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(FixtureKeepEmptyPrimary))));
            var guard = new LiquidVolume { Volume = 10, ComponentLiquids = { ["water"] = 1000 } };
            string fallback = "=volume.liquid.name=".StartReplace().SetArgument("volume", guard).ToString();
            Check(guard.Primary == null && fallback == pure,
                "The native defensive naming branch did not use the same registered pure-water name: " + fallback);
            rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { route = "defensive", direct = pure, rendered = fallback,
                primary = guard.Primary, components = guard.ComponentLiquids.Count }));
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            registry.SetValue(null, prior);
        }
        Console.WriteLine("Pure water name: native pure and mixed names, original primary recalculation, and isolated defensive naming branch.");
    }

    private static void WithNativeLiquidBlueprints(bool chinese, string stock, string overlayPath, Action verify)
    {
        const string root = "liquids";
        string stockPath = Path.Combine(stock, "Liquids.xml");
        var roots = (Dictionary<string, List<DataFile>>)AccessTools.Field(typeof(DataManager), "XMLFilesByRoot").GetValue(null);
        var cache = AccessTools.Method(typeof(DataManager), "CacheFile");
        var mod = Blank<ModInfo>();
        mod.ID = "hallelujahjeff_qud_zh_harmony_preview";
        mod.Manifest = new ModManifest();
        bool hadRoot = roots.Remove(root, out var prior);
        bool hadConstants = roots.Remove("textconstants", out var priorConstants);
        var constants = new[] { "_WeirdReverse", "_WeirdSets", "_WordLists", "_Glyphs" }
            .Select(name => AccessTools.Field(typeof(TextConstants), name)).ToArray();
        var constantValues = constants.Select(field => field.GetValue(null)).ToArray();
        var palette = AccessTools.Field(typeof(ColorUtility), "CharToColorStringCache");
        var priorPalette = palette.GetValue(null);
        try
        {
            cache.Invoke(null, new object[] { stockPath, null });
            cache.Invoke(null, new object[] { overlayPath, mod });
            cache.Invoke(null, new object[] { Path.Combine(stock, "TextConstants.xml"), null });
            constants[0].SetValue(null, null);
            TextConstants.LoadTextConstants();
            palette.SetValue(null, XElement.Load(Path.Combine(stock, "Colors.xml")).Descendants("solidcolor")
                .Select(node => (string)node.Attribute("Color")).Where(value => value?.Length == 1)
                .Select(value => value[0]).Concat("kKrRgGbBwWyYcCmMoO").Distinct()
                .ToDictionary(value => value, value => "&" + value));
            var indexed = DataManager.GetXMLFilesWithRoot(root);
            indexed.Sort();
            Check(indexed.Count == (chinese ? 2 : 1)
                && indexed[0].Path == stockPath && (!chinese || indexed[1].Path == overlayPath),
                "The original liquid resource index selected the wrong language or order.");
            var type = typeof(LiquidBlueprint).GetNestedType("InternalFactory", BindingFlags.NonPublic);
            var factory = (Factory)AccessTools.Field(type, "Instance").GetValue(null);
            foreach (string step in new[] { "InvokeReset", "InvokeLoad", "InvokeFinish" })
                AccessTools.DeclaredMethod(typeof(Factory), step).Invoke(factory, null);
            verify();
        }
        finally
        {
            roots.Remove(root);
            if (hadRoot)
                roots.Add(root, prior);
            roots.Remove("textconstants");
            if (hadConstants)
                roots.Add("textconstants", priorConstants);
            for (int i = 0; i < constants.Length; i++)
                constants[i].SetValue(null, constantValues[i]);
            palette.SetValue(null, priorPalette);
        }
    }

    private static void VerifySludgeCatalysisDisplay(bool chinese)
    {
        GameObject Body(string name, out SoupSludge sludge)
        {
            var item = CookbookObject("Fixture Soup Sludge", name);
            item.GenderName = "neuter";
            sludge = new SoupSludge { ParentObject = item, MaxAdjectives = 0 };
            item.AddPart(sludge, DoRegistration: false);
            return item;
        }
        string Name(GameObject item, bool sort = false)
            => GetDisplayNameEvent.GetFor(item, item.Render.DisplayName, AsIfKnown: true, ForSort: sort, WithoutTitles: true);
        var ordinary = Body("uncatalyzed", out var part);
        part.CatalyzeName();
        Check(Name(ordinary) == "uncatalyzed", "An empty catalyst changed the original name.");
        foreach (var (count, display) in new[] {
            (1, "一相软泥"), (2, "二相软泥"), (6, "六相软泥"), (20, "二十相软泥"), (21, "多相软泥"),
        })
        {
            part.ComponentLiquids = Enumerable.Range(0, count).Select(i => "liquid" + i).ToList();
            part.CatalyzeName();
            string raw = SoupSludge.GetPrefix(count) + "sludge";
            Check(ordinary.Render.DisplayName == raw && Name(ordinary, sort: true) == raw
                && Name(ordinary) == (chinese ? display + StatusMark : raw),
                "The common sludge name changed its component count, storage or fallback: " + Name(ordinary));
            string upper = raw.ToUpperInvariant();
            string authored = "SOMETHING ELSE";
            string RenderExplicit(string source, bool sort = false)
                => GetDisplayNameEvent.GetFor(ordinary, source, AsIfKnown: true, ForSort: sort, NoColor: true, WithoutTitles: true);
            Check(RenderExplicit(upper) == (chinese ? display + StatusMark : upper) && RenderExplicit(upper, sort: true) == upper
                && RenderExplicit(authored) == authored && ordinary.Render.DisplayName == raw,
                "The sludge's native explicit base case folding changed an authored or sorting name.");
        }

        var named = Body("{{Y|Monosludge}} Keeper", out var namedSludge);
        named.SetIntProperty("ProperNoun", 1);
        var roles = new SocialRoles { ParentObject = named };
        roles.AddRole("Warden of Monosludge");
        roles.AddRole("Monosludge grows in =pronouns.possessive= pool");
        roles.AddRole("Custom river keeper");
        named.AddPart(roles, DoRegistration: false);
        foreach (var (count, stock, display) in new[] { (2, "Disludge", "二相软泥"), (3, "Trisludge", "三相软泥") })
        {
            namedSludge.ComponentLiquids = Enumerable.Range(0, count).Select(i => "liquid" + i).ToList();
            namedSludge.CatalyzeName();
            string raw = "{{Y|" + stock + "}} Keeper";
            string localized = "{{Y|" + display + "}} Keeper" + StatusMark;
            string roleTemplate = stock + " grows in =pronouns.possessive= pool";
            Check(named.Render.DisplayName == raw && Name(named, sort: true) == raw
                && Name(named) == (chinese ? localized : raw)
                && roles.RoleList.SequenceEqual(new[] { "Custom river keeper", roleTemplate, "Warden of " + stock }),
                "The original catalysis lost the retained proper name, roles or colors: " + Name(named));
            foreach (bool sort in new[] { false, true })
            {
                var show = new GetDisplayNameEvent { Object = named, Visible = true, ForSort = sort, NoColor = sort };
                show.DB.Reset();
                roles.HandleEvent(show);
                bool projected = chinese && !sort;
                string rawRole = GameText.VariableReplace(roleTemplate, named, (GameObject)null, sort);
                string displayRole = GameText.VariableReplace(display + " grows in =pronouns.possessive= pool" + StatusMark,
                    named, (GameObject)null, sort);
                var group = ArchiveNameProjection.CaptureGroup(show.DB);
                Check(show.DB.Titles.SequenceEqual(new[] { "Custom river keeper", rawRole, "Warden of " + stock })
                    && (projected ? group?.Names.SequenceEqual(new[] { "Custom river keeper", displayRole, "Warden of " + display + StatusMark }) == true
                        : group == null),
                    "A catalyzed role used the wrong span, pronoun order or original title value: " + string.Join(" / ", show.DB.Titles));
            }
        }
        var aliases = new SocialRoles { ParentObject = named };
        aliases.AddRole("the village merchant");
        aliases.AddRole("village merchant");
        foreach (bool sort in new[] { false, true })
        {
            var show = new GetDisplayNameEvent { Object = named, Visible = true, ForSort = sort };
            show.DB.Reset();
            show.DB.AddBase("fixture trader");
            aliases.HandleEvent(show);
            Check(show.DB.Titles.SequenceEqual(new[] { "the village merchant", "village merchant" }),
                "Two original roles were merged because they share a translation.");
            AccessTools.DeclaredMethod(typeof(DescriptionBuilder), "ResolveTitles").Invoke(show.DB, null);
            string key = show.DB.Keys.Single(name => name != "fixture trader");
            string rendered = ArchiveNameProjection.Title(show.DB, key);
            string expected = Strings._T("DescriptionBuilder Multiple Titles Clause", ", =titles.andList:noSerial=")
                .SetArgument("titles", chinese && !sort ? new List<string> { "村庄商人" + StatusMark, "村庄商人" + StatusMark }
                    : new List<string> { "the village merchant", "village merchant" }).ToString();
            Check(rendered == expected && show.DB.ToString().Contains(expected, StringComparison.Ordinal),
                "The shared title resolver changed the original order or localized aliases: " + rendered);
        }
        Console.WriteLine("Archived social roles: raw title identities, duplicate translations, name builder, and English fallback.");
        named.Render.DisplayName = "Named by player after catalysis";
        Check(Name(named) == "Named by player after catalysis", "The catalysis display overwrote a subsequent rename.");
        Console.WriteLine("Sludge display-name event: canonical species matching on explicit bases, authored names, no color and sort guards.");
        Console.WriteLine("Catalyzed names: original empty, common and successive proper-name branches, roles, pronouns and sort values.");
    }
    private static void VerifyLiquidSurfaceAdjectives(bool chinese)
    {
        var registry = AccessTools.Field(typeof(LiquidVolume), "_Liquids");
        object before = registry.GetValue(null);
        var liquids = new StringMap<BaseLiquid>();
        void Add(string id, string name, string smear, string modifier, string color)
        {
            var blueprint = Blank<LiquidBlueprint>();
            blueprint.DisplayName = blueprint.StainedName = name;
            blueprint.SmearedName = smear;
            blueprint.SmearedAdjective = modifier;
            blueprint.Colors = color;
            liquids[id] = new BaseLiquid { ID = id, Blueprint = blueprint };
        }
        Add("water", "{{B|water}}", "{{B|wet}}", "{{Y|dilute}}", "B");
        Add("warmstatic", "{{Y|warm static}}", "{{Y|entropic}}", "{{Y|entropic}}", "Y");
        Add("oil", "{{K|oil}}", "{{K|oily}}", "{{K|oily}}", "K");
        Add("acid", chinese ? "{{G|酸}}" : "{{G|acid}}", chinese ? "{{G|覆酸}}" : "{{G|acid-covered}}", "{{G|acidic}}", "G");
        try
        {
            registry.SetValue(null, liquids);
            LiquidVolume Surface(string first, string second = null, string third = null)
            {
                var patch = new LiquidVolume { Volume = 2, Primary = first, Secondary = second };
                foreach (string id in new[] { first, second, third })
                    if (id != null)
                        patch.ComponentLiquids[id] = id == first ? 500 : 250;
                return patch;
            }
            foreach (var (volume, smear, stain) in new[] {
                (Surface(null), "沾着液体的", "带污渍的"),
                (Surface("water"), "{{B|湿漉漉的}}", "沾有{{B|水}}污渍的"),
                (Surface("water", "warmstatic"), "{{Y|熵化的}}、{{B|湿漉漉的}}", "沾有{{B|水}}和{{Y|温暖的静电}}污渍的"),
                (Surface("water", "warmstatic", "oil"), "{{Y|熵化的}}、{{K|油腻的}}、{{B|湿漉漉的}}",
                    "沾有{{B|水}}和{{Y|温暖的静电}}污渍的"),
                (Surface("acid", "oil"), "{{K|油腻的}}、{{G|覆酸}}", "沾有{{G|酸}}和{{K|油}}污渍的"),
                (new LiquidVolume { _SmearedName = "{{R|custom smear}}", _SmearedColor = "R", _StainedName = "custom-stained", _StainedColor = "r" },
                    "{{R|custom smear}}", "custom-stained"),
            })
            {
                string oldSmear = volume.SmearedName;
                string oldStain = volume.StainedName;
                foreach (var (sort, visible, reference) in new[] {
                    (false, true, false), (true, true, false), (false, false, false), (false, true, true),
                })
                {
                    var display = new GetDisplayNameEvent { ForSort = sort, Visible = visible, Reference = reference };
                    display.DB.Reset();
                    display.AddBase("surface fixture");
                    volume.ProcessSmear(display);
                    volume.ProcessStain(display);
                    bool shown = visible && !reference;
                    string smearText = chinese && !sort ? smear : oldSmear;
                    string stainText = chinese && !sort ? stain : oldStain;
                    Check((shown ? display.DB.TryGetValue(smearText, out int smearOrder) && smearOrder == -525
                            && display.DB.TryGetValue(stainText, out int stainOrder) && stainOrder == -520
                            && display.DB.ColorPriority == 22 && display.DB.Color == volume.SmearedColor
                            : display.DB.Count == 1 && display.DB.Color == null)
                        && volume.SmearedName == oldSmear && volume.StainedName == oldStain,
                        "A surface adjective changed its original ordering, visibility, color or cached words: "
                        + string.Join(" / ", display.DB.Keys));
                }
            }
        }
        finally
        {
            registry.SetValue(null, before);
        }
        Console.WriteLine("Liquid surfaces: native zero through three components, mixed-language terms, colors, reference and sort gates.");
    }
    private static GameObject liquidSaveActor;
    private static GameObject liquidPellet;
    private static int liquidSaveAttempts;
    private static bool liquidSaveSuccess = true;
    private static List<string> liquidMotion;
    private static int liquidLogsAtParticle;
    private static int liquidPelletsUsed;
    private static string liquidContainerPrompt;
    private static string containerPickerTitle;
    private static string frozenLiquidReason;
    private static bool acceptDrinkEffect;
    private static List<string> drinkEffects;
    private static List<(int Damage, string Attributes)> dischargeDamage;
    private static List<(string Text, bool Popup)> dischargeText;
    private static (GameObject Equipment, GameObject Owner) arcEquipmentContext;
    private static (GameObject First, GameObject Next, List<GameObject> Hits) arcChain;
    private const string PreserveResult = "FixturePreservedIngredient";
    private static GameObject preserveSample;
    private static (string Blueprint, int Count, bool Silent) preserveTaken;
    private static int preserveDisposals;
    private static GameObject millReplacement;
    private static string millTransform;
    private static GameObject processingStackPiece;
    private static GameObject butcherLoot;
    private static List<string> butcherOperations;
    private static List<(string Text, string Mural, string Gospel)> sludgeChronicles;
    private static JournalMapNote sludgeLandmark;
    private static int sludgeDomainReads;

    private static bool SelectSludgeLandmark(ref JournalMapNote __result)
    {
        __result = sludgeLandmark;
        return false;
    }

    private static bool SelectSludgeDomain(ref string __result)
    {
        sludgeDomainReads++;
        __result = "might";
        return false;
    }

    private static bool CaptureSludgeChronicle(string text, string muralText, string gospelText, string aggregateWith,
        string category, MuralCategory muralCategory, MuralWeight muralWeight, string secretId, long time, bool revealed)
    {
        Check(stepOutput.Count == 0 && aggregateWith == null && category == "general" && secretId == null
            && muralCategory == MuralCategory.HasInspiringExperience && muralWeight == MuralWeight.Medium && time == -1 && revealed,
            "Sludge history changed its original ordering or journal options.");
        sludgeChronicles.Add((text, muralText, gospelText));
        return false;
    }

    private static void VerifySludgeChronicle(bool chinese, SoupSludge sludge, string liquid)
    {
        var harmony = new Harmony("hallelujahjeff.qud.zh.sludge.chronicle.fixture");
        void Prefix(Type type, string method, string adapter) => harmony.Patch(AccessTools.DeclaredMethod(type, method),
            prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), adapter)) { priority = Priority.First });
        try
        {
            Prefix(typeof(JournalAPI), nameof(JournalAPI.GetLandmarkNearestPlayer), nameof(SelectSludgeLandmark));
            Prefix(typeof(GameObject), nameof(GameObject.GetMythicDomain), nameof(SelectSludgeDomain));
            Prefix(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment), nameof(CaptureSludgeChronicle));
            sludgeChronicles = new List<(string, string, string)>();
            sludgeLandmark = new JournalMapNote { Text = "Bethesda Susa", Category = "Historic Sites" };
            string name = The.Player.BaseDisplayNameStripped;
            const string quality = "<spice.elements.might.quality.!random>";
            int lastCount = 1;
            foreach (int count in new[] { 4, 5, 6 })
            {
                for (int i = lastCount; i < count; i++)
                    sludge.ComponentLiquids.Add("fixture" + i);
                lastCount = count;
                if (count == 6)
                    sludgeLandmark.Category = "Named Locations";
                stepOutput.Clear();
                sludgeChronicles.Clear();
                sludgeDomainReads = 0;
                sludge.CatalyzeMessage(liquid, "the {{Y|old sludge}}");
                bool noteworthy = count >= 5;
                Check(stepOutput.Count == 1 && sludgeChronicles.Count == (noteworthy ? 1 : 0)
                    && sludgeDomainReads == (noteworthy ? 1 : 0), "Wrong sludge history threshold, logs or domain draws.");
                if (!noteworthy)
                    continue;
                string place = chinese && count == 5 ? "拜塞斯达·苏萨" : sludgeLandmark.Text;
                string stockPrefix = SoupSludge.GetPrefix(count);
                string stockNoun = Grammar.A(stockPrefix + "sludge");
                var expected = chinese
                    ? ($"你目睹了一只由{count}种液体组成的软泥怪形成，这一幕极为罕见。" + StatusMark,
                        $"=player.name:stripped=有幸目睹了一只由{count}种液体组成的软泥怪形成。" + StatusMark,
                        $"在{place}深处，=player.name:stripped=偶遇一只正在举行秘密仪式的浓汤软泥。软泥见{name}有着{quality}，便向其传授了化作{count}组分形态的秘诀。" + StatusMark)
                    : ("You witnessed the rare formation of " + stockNoun + ".",
                        "=name= was blessed to witness the rare formation of " + stockNoun + ".",
                        $"Deep in {place}, =name= stumbled on a soup sludge performing a secret ritual. Because of "
                        + $"{Grammar.MakePossessive(name)} {quality}, the sludge taught {name} the secret to becoming {Grammar.A(stockPrefix)}.");
                Check(sludgeChronicles.Single() == expected, "Wrong sludge chronicle, mural or gospel: " + sludgeChronicles.Single());
            }
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
            sludgeChronicles = null;
            sludgeLandmark = null;
        }
        Console.WriteLine("Sludge chronicle: original trigger at five components, journal before log, named landmark, deferred player and spice, and English fallback.");
    }

    private static void VerifySludgeGospelVocabulary()
    {
        var patch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.SludgeCatalyzeNoticePatch");
        var gospel = AccessTools.DeclaredMethod(patch, "Gospel");
        var history = new History(0, new Random(71));
        var snapshot = history.GetNewEntity(0).GetCurrentSnapshot();
        snapshot.properties["name"] = "苇旅者";
        snapshot.properties["objectPronoun"] = "him";
        var previous = XRLCore.Core;
        var core = Blank<XRLCore>();
        var player = new GameObject { Render = new Render { DisplayName = "{{Y|苇旅者}}" }, GenderName = "neuter" };
        GC.SuppressFinalize(player);
        player.SetBlueprint(new GameObjectBlueprint { Name = "Fixture traveler" });
        core.Game = Blank<XRLGame>();
        core.Game.Player = new GamePlayer { _Body = player };
        XRLCore.Core = core;
        try
        {
            var sludge = new SoupSludge { ComponentLiquids = { "a", "b", "c", "d", "e" } };
            var witnessed = AccessTools.DeclaredMethod(patch, "Witnessed");
            string mural = (string)witnessed.Invoke(null, new object[] { "=name= was blessed to witness ", "a pentasludge", ".", sludge });
            Check(HistoricStringExpander.ExpandString(mural) == "苇旅者有幸目睹了一只由5种液体组成的软泥怪形成。" + StatusMark,
                "Sludge mural did not render the player name: " + mural);
            foreach (var domain in ((Newtonsoft.Json.Linq.JObject)HistoricSpice.root["elements"]).Properties())
            {
                var parts = new string[11];
                parts[5] = domain.Name;
                parts[7] = "苇旅者";
                string deferred = (string)gospel.Invoke(null, new object[] { parts, sludge,
                    new JournalMapNote { Text = "红岩", Category = "Named Locations" } });
                string query = "<spice.nativeTemplateReview.elements." + domain.Name + ".quality.!random>";
                Check(deferred.Contains(query), "Sludge gospel did not find the reviewed pool for " + domain.Name + ": " + deferred);
                foreach (int seed in new[] { 1, 11, 42 })
                {
                    string rendered = HistoricStringExpander.ExpandString(deferred, snapshot, history, Random: new Random(seed));
                    const string start = "软泥见苇旅者有着";
                    int qualityAt = rendered.IndexOf(start, StringComparison.Ordinal) + start.Length;
                    int end = rendered.IndexOf("，便向其", StringComparison.Ordinal);
                    Check(rendered.StartsWith("在红岩深处，苇旅者偶遇", StringComparison.Ordinal) && qualityAt >= start.Length
                        && end > qualityAt && !rendered.Contains('=') && !rendered.Contains("<undefined")
                        && !rendered[qualityAt..end].Any(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z'),
                        "Sludge gospel did not render the player or a Chinese quality for " + domain.Name + ": " + rendered);
                }
            }
        }
        finally
        {
            XRLCore.Core = previous;
        }
        Console.WriteLine("Sludge history: the mural and gospel rendered the player name, with Chinese quality draws for all stock domains.");
    }

    private static bool DeclineLiquidContainer(string Message, ref DialogResult __result)
    {
        liquidContainerPrompt = Message;
        __result = DialogResult.No;
        return false;
    }

    private static bool CaptureContainerPicker(string Title, PickItem.PickItemDialogStyle Style, ref GameObject __result)
    {
        Check(Style == PickItem.PickItemDialogStyle.GetItemDialog, "The stock container picker style changed.");
        containerPickerTitle = Title;
        __result = null;
        return false;
    }

    private static bool FixtureArcVisibility(GameObject __instance, ref bool __result)
    {
        __result = __instance.Render.Visible;
        return false;
    }

    private static bool FixtureNoCellVisibility(ref bool __result)
    {
        __result = false;
        return false;
    }

    private static bool CaptureArcDamage(GameObject __instance, int Amount, string Attributes, ref bool __result)
    {
        dischargeDamage.Add((Amount, Attributes));
        if (arcChain.Hits != null)
        {
            arcChain.Hits.Add(__instance);
            if (__instance == arcChain.First)
                __instance.Physics = null;
        }
        __result = false;
        return false;
    }

    private static bool FixtureArcConductivity(GameObject __instance, ref GameObject ReductionObject,
        ref string ReductionReason, ref int __result)
    {
        if (__instance != arcChain.Next)
            return true;
        ReductionObject = null;
        ReductionReason = null;
        __result = 10;
        return false;
    }

    private static void CaptureArcDisplay(string __result, bool UsePopup) => dischargeText.Add((__result, UsePopup));

    private static bool FixtureArcEquipmentOwner(GameObject __instance, ref GameObject __result)
    {
        if (__instance != arcEquipmentContext.Equipment)
            return true;
        __result = arcEquipmentContext.Owner;
        return false;
    }

    private static bool FixturePreserveSample(string Blueprint, ref GameObject __result)
    {
        if (Blueprint != PreserveResult)
            return true;
        __result = preserveSample;
        return false;
    }

    private static bool CapturePreserveResult(string Blueprint, int Number, bool Silent, ref int __result)
    {
        preserveTaken = (Blueprint, Number, Silent);
        __result = Number;
        return false;
    }

    private static bool CapturePreserveDisposal()
    {
        preserveDisposals++;
        return false;
    }

    private static bool CaptureMillReplacement(string NewObject, ref GameObject __result)
    {
        millTransform = NewObject;
        __result = millReplacement;
        return false;
    }

    private static bool CaptureProcessingStackSplit(Stacker __instance, ref GameObject __result)
    {
        if (__instance.StackCount <= 1 || processingStackPiece == null)
            return true;
        __instance.StackCount--;
        __result = processingStackPiece;
        return false;
    }

    private static bool CaptureButcherLoot(GameObject Object, bool Silent, ref bool __result)
    {
        if (Object != butcherLoot)
            return true;
        Check(Silent, "Implant recovery changed the original inventory take mode.");
        butcherOperations.Add("take");
        __result = true;
        return false;
    }

    private static bool CaptureButcherEnergy(int Amount, string Type, ref bool __result)
    {
        Check(Amount == 1000 && Type == "Skill", "Implant recovery changed the original energy request.");
        butcherOperations.Add("energy");
        __result = true;
        return false;
    }

    private static bool CaptureButcherBlood(bool SelfSplatter)
    {
        Check(!SelfSplatter, "Implant recovery changed the original blood splatter request.");
        butcherOperations.Add("splatter");
        return false;
    }

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.MakeSave), new[] { typeof(string), typeof(int), typeof(GameObject),
        typeof(string), typeof(string), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(GameObject) })]
    private static class LiquidSaveProbe
    {
        private static bool Prefix(GameObject __instance, ref bool __result)
        {
            if (__instance != liquidSaveActor)
                return true;
            liquidSaveAttempts++;
            __result = liquidSaveSuccess;
            return false;
        }
    }

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.Obliterate))]
    private static class LiquidPelletDisposalProbe
    {
        private static bool Prefix(GameObject __instance, ref bool __result)
        {
            if (__instance != liquidPellet)
                return true;
            liquidPelletsUsed++;
            __result = true;
            return false;
        }
    }

    private static void VerifyLiquidNotices(bool chinese, XRLCore core, string stock, string workshop, string catalog, string auditDirectory)
    {
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        var text = AccessTools.TypeByName(ns + "LiquidNoticeText");
        if (text == null)
            return;
        MethodInfo Method(string owner, string name) => AccessTools.Method(AccessTools.TypeByName(ns + owner), name);
        var lookup = AccessTools.Method(text, "Lookup");
        var fizzle = Method("DesalinationResultNoticePatch", "Fizzle");
        var convert = Method("DesalinationResultNoticePatch", "ConvertResult");
        var drop = Method("DesalinationDropNoticePatch", "Present");
        var glitch = Method("GlitchTransformationNoticePatch", "Present");
        void Bound(MethodBase owner, MethodInfo handler, int count)
        {
            Check(PatchProcessor.GetCurrentInstructions(owner).Count(op => op.Calls(handler)) == count,
                "Liquid display did not bind: " + owner.DeclaringType + "." + owner.Name + " / " + handler.Name);
        }
        var prone = new[] { typeof(BaseLiquidPart.ObjectGoingProneEvent).MakeByRefType() };
        foreach (Type source in new[] { typeof(DiseaseOnGoingProne), typeof(PoisonOnGoingProne), typeof(RustOnGoingProne) })
            Bound(AccessTools.Method(source, "ObjectGoingProne", prone), lookup, 1);
        Bound(AccessTools.Method(typeof(LiquidSoupSpawner), nameof(LiquidSoupSpawner.ProcessTurns)), lookup, 3);
        Bound(AccessTools.Method(typeof(LiquidProximityFrenzies), nameof(LiquidProximityFrenzies.TriggerEffect)), lookup, 1);
        Bound(AccessTools.Method(typeof(TongueOnEat), nameof(TongueOnEat.FireEvent), new[] { typeof(Event) }), lookup, 1);
        Bound(AccessTools.Method(typeof(BrainBrineOnDrink), nameof(BrainBrineOnDrink.Drank)), Method("BrainBrineNoticePatch", "Taste"), 1);
        Bound(AccessTools.Method(typeof(CloningBehaviors), nameof(CloningBehaviors.Drank)), lookup, 1);
        Bound(AccessTools.Method(typeof(WaterHydration), nameof(WaterHydration.Drank)), lookup, 2);
        var purify = AccessTools.Method(typeof(DesalinationPellet), nameof(DesalinationPellet.PurifyLiquid));
        Bound(purify, fizzle, 2);
        Bound(purify, convert, 1);
        Bound(AccessTools.Method(typeof(DesalinationPellet), nameof(DesalinationPellet.HandleEvent), new[] { typeof(InventoryActionEvent) }), drop, 1);
        Bound(AccessTools.Method(typeof(Transmutation), nameof(Transmutation.TransmuteObject)), glitch, 1);
        VerifyGlitchBodyNotices(chinese, core);
        var warmZone = Method("WarmStaticZoneNoticePatch", "Present");
        var warmJournal = Method("WarmStaticZoneNoticePatch", "Accomplishment");
        var pour = AccessTools.Method(typeof(GlitchOnPour), nameof(GlitchOnPour.PourIntoCell));
        var pourOriginal = PatchProcessor.GetOriginalInstructions(pour);
        var glitchObject = AccessTools.Method(typeof(BaseGlitchPart), nameof(BaseGlitchPart.GlitchObject));
        var glitchZone = AccessTools.Method(typeof(BaseGlitchPart), nameof(BaseGlitchPart.GlitchZone));
        var wishTransmute = AccessTools.DeclaredMethod(typeof(BaseGlitchPart), nameof(BaseGlitchPart.WishTransmute));
        var transmuteObject = AccessTools.DeclaredMethod(typeof(Transmutation), nameof(Transmutation.TransmuteObject));
        var glitchVolume = Method("GlitchLiquidNoticePatch", "Present");
        Bound(pour, warmZone, 1);
        Bound(pour, warmJournal, 2);
        var poured = PatchProcessor.GetCurrentInstructions(pour);
        foreach (string configured in new[] { nameof(GlitchOnPour.AccomplishmentObject), nameof(GlitchOnPour.AccomplishmentZone) })
        {
            var source = AccessTools.Field(typeof(GlitchOnPour), configured);
            int site = poured.FindIndex(op => op.LoadsField(source));
            Check(site >= 0 && poured[site + 1].Calls(warmJournal) && poured.Skip(site + 2).Take(12).Any(op =>
                op.operand is MethodInfo call && call.DeclaringType == typeof(JournalAPI) && call.Name == nameof(JournalAPI.AddAccomplishment)),
                "Warm static accomplishment lost the original journal destination.");
        }
        Bound(AccessTools.Method(typeof(BaseGlitchPart), nameof(BaseGlitchPart.GlitchLiquidComponents)), glitchVolume, 2);
        int objectCall = pourOriginal.FindIndex(op => op.Calls(glitchObject));
        Check(objectCall > 0 && pourOriginal[objectCall - 1].LoadsField(AccessTools.Field(typeof(GlitchOnPour), nameof(GlitchOnPour.MessageObject)))
            && PatchProcessor.GetOriginalInstructions(glitchZone).Any(op => op.Calls(glitchObject)),
            "The original pour object and zone routes no longer share transmutation notices.");
        var wishGlitch = PatchProcessor.GetCurrentInstructions(wishTransmute);
        int wishCall = wishGlitch.FindIndex(op => op.Calls(glitchObject));
        Check(wishCall > 0 && wishGlitch[wishCall - 1].LoadsConstant("=subject.T= =verb:glitch= into =object.an=.")
            && PatchProcessor.GetCurrentInstructions(glitchObject).Any(op => op.Calls(transmuteObject)),
            "The original warm-player wish missed the shared localized transmutation path.");

        var registry = AccessTools.Field(typeof(LiquidVolume), "_Liquids");
        var previousRegistry = registry.GetValue(null);
        var priorPlayer = core.Game.Player;
        var priorZone = core.Game.ZoneManager;
        var priorRandom = Stat.Rnd;
        var priorGender = Gender.DefaultNeuter;
        var zone = new Zone(80, 25) { ZoneID = "JoppaWorld.10.10.1.1.10" };
        var liquids = new StringMap<BaseLiquid>();
        BaseLiquid Liquid(string id, string label)
        {
            var blueprint = Blank<LiquidBlueprint>();
            blueprint.DisplayName = label;
            blueprint.Adjective = label;
            blueprint.Colors = id == "blood" ? "rR" : "bB";
            var liquid = new BaseLiquid { ID = id, Blueprint = blueprint };
            liquids[id] = liquid;
            return liquid;
        }
        var water = Liquid("water", chinese ? "{{B|淡水}}" : "{{B|water}}");
        Liquid("salt", chinese ? "盐水" : "salt water");
        var blood = Liquid("blood", chinese ? "{{r|血}}" : "{{r|blood}}");
        var soup = Liquid("soup", chinese ? "原生汤" : "primordial soup");
        var tea = Liquid("tea", chinese ? "茶色咸水" : "brown brine");
        var flux = Liquid("neutronflux", chinese ? "中子流" : "neutron flux");
        tea.Blueprint.ConversionProducts = new StringMap<int> { ["water"] = 1 };
        registry.SetValue(null, liquids);
        core.Game.ZoneManager = new ZoneManager();
        GameObject Fixture(string name, int x = 4, int y = 4)
        {
            var obj = new GameObject { Render = new Render { DisplayName = name, Visible = true }, PronounSetName = "" };
            GC.SuppressFinalize(obj);
            obj.SetBlueprint(new GameObjectBlueprint { Name = name });
            obj.Physics = new Physics { ParentObject = obj, _CurrentCell = zone.GetCell(x, y) };
            return obj;
        }
        var actor = Fixture(chinese ? "旅人" : "traveler");
        var container = Fixture(chinese ? "{{C|水囊}}" : "waterskin", y: 2);
        var target = Fixture(chinese ? "{{G|软泥怪}}" : "sludge");
        core.Game.Player = new GamePlayer { _Body = actor };
        Gender.DefaultNeuter = Gender.Genders["neuter"];
        LiquidVolume Volume(BaseLiquid liquid, int drams, int capacity = 600)
            => new LiquidVolume { ParentObject = container, Volume = drams, MaxVolume = capacity, Primary = liquid.ID,
                ComponentLiquids = { [liquid.ID] = 1000 } };

        try
        {
            VerifyLiquidDrinking(chinese, target, Volume(water, 12), Volume(water, 12));
            VerifyDrinkMessages(chinese, stock, workshop, actor, target, container);
            VerifyLiquidPresentation(chinese, actor, Fixture(chinese ? "水罐" : "jug"), Volume(water, 12));
            VerifyContainerPrompts(chinese, actor, Fixture(chinese ? "{{Y|水罐}}〔本轮〕" : "{{Y|jug}}"),
                Fixture(chinese ? "{{C|薄片}}〔本轮〕" : "{{C|sliver}}"));
            VerifyFluxContainment(chinese, actor, Fixture(chinese ? "{{C|磁约束容器}}〔本轮〕" : "{{C|magnetic containment vessel}}"),
                Fixture(chinese ? "{{Y|水囊}}〔本轮〕" : "{{Y|waterskin}}"), target, Volume(flux, 1));
            VerifyPreservePresentation(chinese, actor, name => Fixture(name));
            VerifyDischargePresentation(chinese, Fixture(chinese ? "{{G|线圈}}〔本轮〕" : "{{G|coil}}", 3, 4),
                Fixture(chinese ? "{{W|卫兵}}〔本轮〕" : "{{W|guard}}", 4, 4),
                Fixture(chinese ? "{{C|旅伴}}〔本轮〕" : "{{C|companion}}", 5, 4),
                Fixture(chinese ? "{{Y|绝缘靴}}〔本轮〕" : "{{Y|insulated boots}}", 5, 4),
                Fixture(chinese ? "{{M|屏障}}〔本轮〕" : "{{M|barrier}}", 5, 4));
            var mixedStain = Volume(blood, 3);
            mixedStain.Secondary = water.ID;
            mixedStain.ComponentLiquids[blood.ID] = 700;
            mixedStain.ComponentLiquids[water.ID] = 300;
            VerifyLiquidEffectPanels(chinese, Fixture(chinese ? "布袍" : "robe"), Volume(water, 1), Volume(blood, 3), mixedStain, auditDirectory);
            VerifyLiquidContact(chinese, actor, Volume(blood, 250, -1), blood);
            VerifyLiquidMovement(chinese, stock, workshop, actor, target, Fixture(chinese ? "浅滩" : "puddle"), liquids);
            VerifyLiquidFreeze(chinese, stock, workshop, Fixture(chinese ? "{{G|液滴}}〔本轮〕" : "{{G|puddle}}"), liquids);
            VerifyLavaSludgeCooling(chinese, Fixture(chinese ? "{{R|熔岩软泥怪}}〔本轮〕" : "{{R|lava sludge}}"));
            VerifySoupNotices(chinese, core, zone, container, target, soup, blood, Volume(soup, 600, -1), lookup);
            VerifySludgeReaction(chinese, target, water, Volume(water, 600, -1));
            VerifyPelletNotices(chinese, actor, Fixture(chinese ? "淡化丸" : "pellet"), container,
                Volume(liquids["salt"], 12), Volume(liquids["salt"], 2), Volume(tea, 12), drop, Path.GetDirectoryName(catalog), auditDirectory);
            VerifyWarmEffectWishes(chinese, actor, target);
            foreach (var (raw, localized) in new[] {
                ("=subject.T= =verb:glitch= into =object.an=.", "一阵闪烁，变成了"),
                ("=subject.T= =verb:故障闪烁= 成了 =object.an=。", "一阵闪烁，变成了"),
                ("=subject.name=一阵闪烁，变成了=object.name=。", "一阵闪烁，变成了"),
                ("=subject.Does:were= transmuted into =object.a.name=.", "变成了"),
                ("=subject.Does:是= 转化为 =object.a.name=。", "变成了"),
            })
            {
                string transformed = (string)glitch.Invoke(null, new object[] { "stock frame", raw, container, target });
                Check(transformed == (chinese ? "{{C|水囊}}" + localized + "{{G|软泥怪}}。" + StatusMark : "stock frame"),
                    "Transmutation lost its color, subject, result, or English fallback: " + transformed);
            }
            foreach (string raw in new[] { "The space around you starts to glitch.", "你周围的空间开始故障。", "custom zone text" })
            {
                string display = (string)warmZone.Invoke(null, new object[] { raw });
                Check(display == (chinese && raw != "custom zone text" ? "你周围的空间开始错乱。" + StatusMark : raw),
                    "Warm static zone text lost its native fallback: " + display);
            }
            foreach (var (raw, expected) in new[] {
                ("You poured the raw entropy of the universe onto things and caused them to glitch into other things.", "你把宇宙的原始熵倒在物件上，使它们异变成了别的东西。"),
                ("你把宇宙的原始熵倒在了物件上，使它们故障成了其他物件。", "你把宇宙的原始熵倒在物件上，使它们异变成了别的东西。"),
                ("You poured the raw entropy of the universe on the ground and caused the space around you to glitch.", "你把宇宙的原始熵倒在地上，使周围的空间开始错乱。"),
                ("你把宇宙的原始熵倒在地上，使你周围的空间开始故障。", "你把宇宙的原始熵倒在地上，使周围的空间开始错乱。"),
            })
                Check((string)warmJournal.Invoke(null, new object[] { raw }) == (chinese ? expected + StatusMark : raw),
                    "Warm static produced the wrong accomplishment: " + raw);
            Check((string)warmJournal.Invoke(null, new object[] { "Custom accomplishment" }) == "Custom accomplishment",
                "An unrelated accomplishment was translated.");
            foreach (bool closed in new[] { false, true })
            {
                string display = (string)glitchVolume.Invoke(null, new object[] { "stock liquid line", container, closed });
                string expected = "{{C|水囊}}" + (closed ? "里的混合液开始异变。" : "开始异变。");
                Check(display == (chinese ? expected + StatusMark : "stock liquid line"),
                    "The glitch lost its open or closed container label and color: " + display);
            }
            Check((string)glitch.Invoke(null, new object[] { "custom frame", "Custom =subject.T=", container, target }) == "custom frame",
                "A custom transmutation was localized as a stock glitch.");
            VerifyLiquidFrenzy(chinese, container, target);
        }
        finally
        {
            liquidSaveActor = null;
            liquidPellet = null;
            core.Game.Player = priorPlayer;
            core.Game.ZoneManager = priorZone;
            Stat.Rnd = priorRandom;
            Gender.DefaultNeuter = priorGender;
            registry.SetValue(null, previousRegistry);
        }
        System.Console.WriteLine("Liquid notices: pure and mixed drinking, stock contact and soup events, pellet volume and conversion, and shared glitch names.");
    }

    private static readonly List<(string Text, bool Popup)> glitchMutationOutput = new();

    private static bool CaptureGlitchMutationOutput(string Message, bool UsePopup)
    {
        glitchMutationOutput.Add((Message, UsePopup));
        return false;
    }

    private static bool NoGlitchMutationEntry(out MutationEntry Entry, ref bool __result)
    {
        Entry = null;
        __result = false;
        return false;
    }

    private static void VerifyGlitchBodyNotices(bool chinese, XRLCore core)
    {
        var patch = typeof(GlitchBodyNoticePatch);
        var skill = AccessTools.DeclaredMethod(typeof(BaseGlitchPart), "GlitchSkills");
        var mutation = AccessTools.DeclaredMethod(typeof(BaseGlitchPart), "GlitchMutations");
        MethodInfo Bind(MethodBase original, string name)
        {
            var method = AccessTools.DeclaredMethod(patch, name);
            Check(PatchProcessor.GetCurrentInstructions(original).Count(op => op.Calls(method)) == 1,
                "Warm static lost a native display anchor: " + original.Name + " / " + name);
            return method;
        }
        var skillRow = Bind(skill, "AppendSkill");
        var mutationRow = Bind(mutation, "AppendMutation");
        var genome = Bind(mutation, "AppendGenome");
        var journal = Bind(skill, "Journal");
        Bind(mutation, "Journal");
        var originalLookup = AccessTools.DeclaredMethod(typeof(XRL.Language.Strings), "_T", new[] { typeof(string), typeof(string) });
        Check(PatchProcessor.GetCurrentInstructions(skill).Count(op => op.Calls(originalLookup))
            == PatchProcessor.GetOriginalInstructions(skill).Count(op => op.Calls(originalLookup)),
            "The stock introductory skill template changed.");

        const string mark = "〔第2轮〕";
        foreach (var (possessive, chinesePossessive) in new[] { ("Your ", "你的"), ("His ", "他的") })
        {
            string oldName = chinese ? "{{G|夜视}}〔本轮〕" : "{{G|Night Vision}}";
            string newName = chinese ? "{{C|心灵感应}}" : "{{C|Telepathy}}";
            string expectedSkill = chinese ? chinesePossessive + "对{{rules|{{G|夜视}}}}的掌握扭曲成了对{{rules|{{C|心灵感应}}}}的掌握。" + mark
                : possessive + GlitchBodyNoticePatch.SkillPrefix + oldName + GlitchBodyNoticePatch.SkillLink + newName + "}}.";
            string expectedMutation = chinese ? chinesePossessive + "变异{{rules|{{G|夜视}}}}转变成了{{rules|{{C|心灵感应}}}}。" + mark
                : possessive + GlitchBodyNoticePatch.MutationPrefix + oldName + GlitchBodyNoticePatch.MutationLink + newName + "}}.";
            using var text = TextBuilder.Get("prior");
            var builder = new StringBuilder("prior");
            Check(ReferenceEquals(skillRow.Invoke(null, new object[] { text, possessive + GlitchBodyNoticePatch.SkillPrefix,
                '\n', oldName, GlitchBodyNoticePatch.SkillLink, newName, "}}." }), text) && text.ToString() == "prior\n" + expectedSkill,
                "The warm static skill sentence lost its names, possessive or separator: " + text);
            Check(ReferenceEquals(mutationRow.Invoke(null, new object[] { builder, possessive + GlitchBodyNoticePatch.MutationPrefix,
                '\n', oldName, GlitchBodyNoticePatch.MutationLink, newName, "}}." }), builder) && builder.ToString() == "prior\n" + expectedMutation,
                "The warm static mutation sentence lost its names, possessive or separator: " + builder);
            builder.Clear().Append("{{W|");
            genome.Invoke(null, new object[] { builder, possessive + GlitchBodyNoticePatch.Genome, "}}" });
            string expectedGenome = chinese ? "{{W|" + chinesePossessive + "基因组发生波动，基因开始随机启停。}}" + mark
                : "{{W|" + possessive + GlitchBodyNoticePatch.Genome + "}}";
            Check(builder.ToString() == expectedGenome, "The original genome notice lost its color or possessive: " + builder);
        }
        foreach (var (raw, localized) in new[] {
            (GlitchBodyNoticePatch.SkillJournal, "你喝下了宇宙的原初熵，心智在清醒与混乱之间摇摆。"),
            (GlitchBodyNoticePatch.MutationJournal, "你喝下了宇宙的原初熵，基因组时而稳定，时而错乱。"),
        })
            Check((string)journal.Invoke(null, new object[] { raw }) == (chinese ? localized + mark : raw), "Wrong warm static journal display.");
        var fixture = new Harmony("hallelujahjeff.qud.zh.glitch-mutation-fixture");
        var oldPlayer = core.Game.Player._Body;
        void Prefix(MethodBase target, string name) => fixture.Patch(target,
            prefix: new HarmonyMethod(typeof(QuestPreviewProbe), name) { priority = Priority.Last });
        try
        {
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.EmitMessage),
                new[] { typeof(string), typeof(GameObject), typeof(string), typeof(bool) }), nameof(CaptureGlitchMutationOutput));
            Prefix(AccessTools.DeclaredMethod(typeof(MutationFactory), nameof(MutationFactory.TryGetMutationEntry),
                new[] { typeof(XRL.World.Parts.Mutation.BaseMutation), typeof(MutationEntry).MakeByRefType() }), nameof(NoGlitchMutationEntry));
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.SyncMutationLevelAndGlimmer)), nameof(SkipConsumedUi));
            Prefix(AccessTools.DeclaredMethod(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment)), nameof(CaptureConsumedJournal));
            var actor = CookbookObject("Warm Static Mutation fixture", "traveler");
            core.Game.Player._Body = actor;
            var mutations = new Mutations { ParentObject = actor };
            actor.AddPart(mutations, DoRegistration: false);
            glitchMutationOutput.Clear();
            consumedJournal = null;
            Check(!(bool)mutation.Invoke(null, new object[] { actor }) && glitchMutationOutput.Count == 0 && consumedJournal == null,
                "The original warm static method lost its no-mutations early return.");
            var known = new XRL.World.Parts.Mutation.NightVision { BaseLevel = 1, ParentObject = actor };
            mutations.MutationList.Add(known);
            string heading = chinese ? "{{W|你的基因组发生波动，基因开始随机启停。}}" + mark
                : "{{W|" + actor.Poss(GlitchBodyNoticePatch.Genome) + "}}";
            Check((bool)mutation.Invoke(null, new object[] { actor })
                && glitchMutationOutput.SequenceEqual(new[] { (heading, true), ("", true) })
                && mutations.MutationList.SequenceEqual(new[] { known })
                && consumedJournal == (chinese ? "你喝下了宇宙的原初熵，基因组时而稳定，时而错乱。" + mark : GlitchBodyNoticePatch.MutationJournal),
                "The original mutation method did not keep its heading, no-change result or journal.");
        }
        finally
        {
            core.Game.Player._Body = oldPlayer;
            fixture.UnpatchAll(fixture.Id);
            glitchMutationOutput.Clear();
            consumedJournal = null;
        }
        Console.WriteLine("Warm static skill and mutation text: five stock anchors and bilingual builder, markup, and journal replays verified.");
    }

    private sealed class WarmFixtureEffect : Effect, ITierInitialized
    {
        public WarmFixtureEffect() => DisplayName = warmFixtureName;
        public void Initialize(int Tier) => warmFixtureTier = Tier;
    }

    private static string warmFixtureName;
    private static int warmFixtureTier;
    private static int warmFixtureAttempts;
    private static GameObject warmFixtureTarget;
    private static Effect warmFixtureRandomEffect;
    private static List<(GameObject Receiver, string Message, GameObject Object, string Color, bool FromDialog)> warmFixtureOutput;

    private static Effect WarmRandomEffect(GameObject target, int tier, bool emit, bool fromDialog)
    {
        Check(target == The.Player && tier == 0 && emit && !fromDialog, "Warm effect changed the original application request.");
        return warmFixtureRandomEffect;
    }

    private static bool WarmApplyEffect(GameObject target, Effect effect, GameObject source)
    {
        Check(source == null && effect is WarmFixtureEffect, "The named warm effect changed its original source.");
        warmFixtureAttempts++;
        return target == warmFixtureTarget;
    }

    private static void CaptureWarmWish(GameObject receiver, string message, GameObject obj, string color, bool fromDialog)
        => warmFixtureOutput.Add((receiver, message, obj, color, fromDialog));

    private static IEnumerable<CodeInstruction> CaptureWarmWishCalls(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var op in instructions)
        {
            if (op.operand is MethodInfo call)
            {
                string adapter = call.Name switch
                {
                    nameof(BaseGlitchPart.ApplyRandomEffectTo) => nameof(WarmRandomEffect),
                    nameof(GameObject.ApplyEffect) => nameof(WarmApplyEffect),
                    nameof(GameObject.EmitMessage) => nameof(CaptureWarmWish),
                    _ => null,
                };
                if (adapter != null)
                {
                    op.opcode = OpCodes.Call;
                    op.operand = EndingFixture(adapter);
                }
            }
            yield return op;
        }
    }

    private static void VerifyWarmEffectWishes(bool chinese, GameObject player, GameObject target)
    {
        var randomEffects = AccessTools.Field(typeof(Effect), "_RandomEffects");
        var oldEffects = randomEffects.GetValue(null);
        var oldInventory = player.Inventory;
        var fixture = new Harmony("hallelujahjeff.qud.zh.warm-effect-wish.fixture");
        try
        {
            foreach (string method in new[] { nameof(BaseGlitchPart.WishWarmEffect), nameof(BaseGlitchPart.WishWarmEffectSpec) })
                fixture.Patch(AccessTools.DeclaredMethod(typeof(BaseGlitchPart), method),
                    transpiler: new HarmonyMethod(EndingFixture(nameof(CaptureWarmWishCalls))) { priority = Priority.Last });
            warmFixtureName = chinese ? "{{R|测试效果}}〔本轮〕" : "{{R|fixture effect}}";
            AccessTools.Field(typeof(Zone), "_NewTier").SetValue(player.CurrentZone, 4);
            player.Inventory = new Inventory { ParentObject = player };
            player.Inventory.Objects.Add(target);
            randomEffects.SetValue(null, new List<Type> { typeof(WarmFixtureEffect) });
            warmFixtureOutput = new();
            warmFixtureRandomEffect = new WarmFixtureEffect();
            BaseGlitchPart.WishWarmEffect();
            warmFixtureRandomEffect = null;
            BaseGlitchPart.WishWarmEffect();
            BaseGlitchPart.WishWarmEffectSpec("UnknownEffect259");
            Check(warmFixtureOutput.Count == 2, "An unknown warm effect added a message.");
            warmFixtureAttempts = 0;
            warmFixtureTarget = target;
            BaseGlitchPart.WishWarmEffectSpec(nameof(WarmFixtureEffect));
            Check(warmFixtureAttempts == 2 && warmFixtureTier == 4, "The named warm effect changed target order or tier initialization.");
            warmFixtureAttempts = 0;
            warmFixtureTarget = null;
            BaseGlitchPart.WishWarmEffectSpec(nameof(WarmFixtureEffect));
            Check(warmFixtureAttempts == 10, "The named warm effect changed its original retry limit.");
            string[] expected = chinese ? new[] { "已对你施加「测试效果」。", "未能对你施加效果。",
                "已对{{G|软泥怪}}施加「测试效果」。", "找不到可以施加「测试效果」的目标。" }
                : new[] { "fixture effect applied to " + player.DisplayNameOnlyDirectAndStripped + ".",
                    " applied to " + player.DisplayNameOnlyDirectAndStripped + ".", "fixture effect applied to " + target.DisplayNameOnlyDirectAndStripped + ".",
                    "No valid targets for fixture effect." };
            Check(warmFixtureOutput.SequenceEqual(expected.Select(text => (player, chinese ? text + StatusMark : text, (GameObject)null, "K", false))),
                "Warm effect wishes changed message order, actors, effect name, color or failure branch: " + string.Join(" | ", warmFixtureOutput));
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            randomEffects.SetValue(null, oldEffects);
            player.Inventory = oldInventory;
        }
        Console.WriteLine("Warm wishes: random success and failure, named retries and original shared player transmutation.");
    }

    private static readonly List<(string Channel, string Text)> fluxText = new();
    private static readonly List<int> fluxChargeChecks = new();
    private static ActivePartStatus fluxPower;
    private static DialogResult fluxAnswer;

    private static bool FluxPower(IActivePart __instance, bool UseCharge, int MultipleCharge, ref ActivePartStatus __result)
    {
        if (__instance is not NeutronFluxContainment)
            return true;
        Check(!UseCharge, "A containment preview consumed power.");
        fluxChargeChecks.Add(MultipleCharge);
        __result = fluxPower;
        return false;
    }

    private static void FluxPopup(string text, string title, string sound, bool copy, bool capitalize, bool dim, bool log,
        Genkit.Location2D location) => fluxText.Add(("popup", text));

    private static DialogResult FluxQuestion(string text, string sound, bool escape, DialogResult defaultResult, Action<DialogResult> callback)
    {
        Check(sound == "Sounds/UI/ui_notification" && escape && defaultResult == DialogResult.Yes && callback == null,
            "The stock neutron flux confirmation options changed.");
        fluxText.Add(("question", text));
        return fluxAnswer;
    }

    private static bool FluxFailure(GameObject actor, string text)
    {
        if (actor.IsPlayer())
            fluxText.Add(("failure", text));
        return false;
    }

    private static void FluxInterrupt(string cause, Cell cell, GameObject obj, bool threat)
        => fluxText.Add(("interrupt", cause));

    private static IEnumerable<CodeInstruction> CaptureFluxOutputs(IEnumerable<CodeInstruction> instructions)
    {
        var sinks = new Dictionary<MethodInfo, MethodInfo> {
            [AccessTools.Method(typeof(Popup), nameof(Popup.Show))] = EndingFixture(nameof(FluxPopup)),
            [AccessTools.Method(typeof(Popup), nameof(Popup.ShowYesNo))] = EndingFixture(nameof(FluxQuestion)),
            [AccessTools.Method(typeof(GameObject), nameof(GameObject.Fail), new[] { typeof(string) })] = EndingFixture(nameof(FluxFailure)),
            [AccessTools.Method(typeof(AutoAct), nameof(AutoAct.Interrupt), new[] { typeof(string), typeof(Cell), typeof(GameObject), typeof(bool) })]
                = EndingFixture(nameof(FluxInterrupt)),
        };
        foreach (var op in instructions)
        {
            if (op.operand is MethodInfo method && sinks.TryGetValue(method, out var replacement))
            {
                op.opcode = OpCodes.Call;
                op.operand = replacement;
            }
            yield return op;
        }
    }

    private static void VerifyFluxContainment(bool chinese, GameObject player, GameObject container, GameObject destination,
        GameObject bystander, LiquidVolume liquid)
    {
        var fixture = new Harmony("qud.zh.probe.flux.containment");
        var containerPart = new NeutronFluxContainment { ParentObject = container };
        try
        {
            fixture.Patch(AccessTools.DeclaredMethod(typeof(IActivePart), nameof(IActivePart.GetActivePartStatus)),
                prefix: new HarmonyMethod(EndingFixture(nameof(FluxPower))));
            foreach (Type type in new[] { typeof(NeutronFluxPourExplodesEvent), typeof(BeginTakeActionEvent) })
                fixture.Patch(AccessTools.DeclaredMethod(typeof(NeutronFluxContainment), nameof(NeutronFluxContainment.HandleEvent), new[] { type }),
                    transpiler: new HarmonyMethod(EndingFixture(nameof(CaptureFluxOutputs))) { priority = Priority.Last });
            void Reset()
            {
                fluxText.Clear();
                fluxChargeChecks.Clear();
            }
            void Text(string channel, string zh, string en)
                => Check(fluxText.Count == 1 && fluxText[0] == (channel, chinese ? zh + StatusMark : en),
                    "Unexpected neutron flux display: " + string.Join(" / ", fluxText));
            NeutronFluxPourExplodesEvent Pour(bool into, GameObject actor, bool prospective = true) =>
                new NeutronFluxPourExplodesEvent { PouredFrom = into ? destination : container, PouredTo = into ? container : destination,
                    PouredBy = actor, Prospective = prospective };
            if (chinese)
            {
                container.AddPart(new VisiblePartNameFixture { ParentObject = container,
                    Display = "{{C|带标磁约束容器〔本轮〕}}" }, DoRegistration: false);
                destination.AddPart(new VisiblePartNameFixture { ParentObject = destination,
                    Display = "{{Y|带标水囊〔本轮〕}}" }, DoRegistration: false);
            }

            foreach (var (power, zhStatus) in new[] { (ActivePartStatus.EMP, "{{W|因电磁脉冲停机}}"),
                (ActivePartStatus.Unpowered, "{{K|未供能}}"), (ActivePartStatus.ProcessInputMissing, "{{K|无燃料}}"),
                (ActivePartStatus.ProcessInputInvalid, "{{g|因燃料受污染停机}}"), (ActivePartStatus.SwitchedOff, "{{K|已关闭}}"),
                (ActivePartStatus.Booting, "{{b|仍在预热}}"), (ActivePartStatus.Broken, "{{r|无法运作}}") })
            foreach (bool into in new[] { true, false })
            {
                Reset();
                fluxPower = power;
                var e = Pour(into, player);
                Check(!containerPart.HandleEvent(e) && e.Interrupt && fluxChargeChecks.SequenceEqual(new[] { 1, 1 }),
                    "An inoperative vessel changed the original pour cancellation or power reads.");
                Text("failure", "{{C|带标磁约束容器}}" + zhStatus + (into ? "，无法向其中倒入液体。" : "，无法从中倒出液体。"),
                    container.Does("are") + " " + containerPart.GetStatusPhrase(power) + (into ? " and cannot be poured into." : " and cannot be poured from."));
            }

            foreach (bool accept in new[] { false, true })
            {
                Reset();
                fluxPower = ActivePartStatus.Operational;
                fluxAnswer = accept ? DialogResult.Yes : DialogResult.No;
                var e = Pour(false, player);
                Check(containerPart.HandleEvent(e) == accept && e.Interrupt != accept && fluxChargeChecks.SequenceEqual(new[] { 1 }),
                    "Pour confirmation changed the original cancel or continue result.");
                Text("question", "{{Y|带标水囊}}内没有磁约束装置。仍要倒入吗？", "There's no magnetic containment inside " + destination.t() + ". Pour anyway?");
            }
            Reset();
            var silentPour = Pour(false, bystander);
            Check(!containerPart.HandleEvent(silentPour) && !silentPour.Interrupt && fluxText.Count == 0,
                "The non-player pour emitted the player's confirmation.");
            Reset();
            Check(!containerPart.HandleEvent(Pour(true, player, false)) && fluxText.Count == 0,
                "A powered destination did not retain its actual pour protection.");

            container.LiquidVolume = liquid;
            liquid.ParentObject = container;
            container.AddPart(container.Physics, DoRegistration: false);
            container.Physics.InInventory = player;
            Check(container.GetObjectContext() == player && liquid.ContainsLiquid("neutronflux"),
                "The warning fixture is not carrying a vessel containing neutron flux.");
            fluxPower = ActivePartStatus.Unpowered;
            containerPart.LastStatus = ActivePartStatus.Operational;
            string enAlarm = container.Does("beep") + " loudly and " + container.GetVerb("flash") + " a warning glyph.";
            const string zhAlarm = "{{C|带标磁约束容器}}发出响亮的警报声，警示符号开始闪烁。";
            Reset();
            Check(containerPart.HandleEvent(new BeginTakeActionEvent { Object = player }) && fluxChargeChecks.SequenceEqual(new[] { 2 })
                && fluxText.Count == 2 && fluxText.Last() == ("interrupt", null),
                "The normal warning changed its original charge margin, popup order or interruption: "
                + string.Join(" / ", fluxChargeChecks) + "; " + string.Join(" / ", fluxText));
            fluxText.RemoveAt(1);
            Text("popup", zhAlarm, enAlarm);
            foreach (bool stop in new[] { true, false })
            {
                Reset();
                fluxAnswer = stop ? DialogResult.Yes : DialogResult.No;
                var travel = new BeginTakeActionEvent { Object = player, Traveling = true };
                Check(containerPart.HandleEvent(travel) != stop && travel.TravelMessagesSuppressed && fluxChargeChecks.SequenceEqual(new[] { 102 }),
                    "Travel confirmation changed the original power margin or travel flags.");
                Text("question", zhAlarm + "你要停止旅行吗？", enAlarm + " Do you want to stop travelling?");
                Reset();
                Check(containerPart.HandleEvent(travel) && fluxText.Count == 0, "A suppressed travel warning repeated.");
            }
            Reset();
            containerPart.LastStatus = ActivePartStatus.Unpowered;
            Check(containerPart.HandleEvent(new BeginTakeActionEvent { Object = player }) && fluxText.Count == 0 && fluxChargeChecks.Count == 0,
                "A vessel that was already unpowered generated a new warning.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            fluxText.Clear();
            fluxChargeChecks.Clear();
        }
        Console.WriteLine("Neutron flux: stock pour refusals, power labels, unsuitable containers, walk interrupter and world travel confirmation passed.");
    }

    private static void VerifyLiquidPresentation(bool chinese, GameObject actor, GameObject container, LiquidVolume volume)
    {
        volume.ParentObject = container;
        container.AddPart(volume, DoRegistration: false);
        volume.NamePreposition = volume.UnknownNamePreposition = "of";
        string Display(int cutoff = int.MaxValue, bool noColor = false, bool reference = false)
            => GetDisplayNameEvent.GetFor(container, (chinese ? "水罐" : "jug"), cutoff, AsIfKnown: true,
                NoColor: noColor, Reference: reference);
        foreach (var (sealed_, visible, seal, amount) in new[] {
            (false, false, false, false), (false, true, false, true),
            (true, true, false, false), (true, true, true, false),
            (true, true, false, true), (true, true, true, true),
            (true, false, true, false), (true, false, false, false),
        })
        {
            volume.Sealed = sealed_;
            volume.ShowSeal = seal;
            volume.LiquidVisibleWhenSealed = visible;
            string display = Display(amount ? int.MaxValue : 1040);
            bool show = !sealed_ || visible;
            Check(display.Contains(chinese ? "淡水" : "water") == show
                && display.Contains(chinese ? "装有" : "of ") == show
                && display.Contains(chinese ? "特拉姆" : "dram") == amount
                && display.Contains(chinese ? "{{c|已密封}}" : "{{c|sealed}}") == seal
                && display.Contains(StatusMark) == (chinese && (seal || show))
                && volume.Volume == 12 && volume.Sealed == sealed_, "Wrong liquid, amount or seal display: " + display);
        }
        volume.NamePreposition = volume.UnknownNamePreposition = null;
        volume.Sealed = volume.ShowSeal = volume.LiquidVisibleWhenSealed = true;
        string tag = Display();
        Check(tag.Contains(chinese ? "淡水" : "water") && tag.Contains(chinese ? "{{c|已密封}}" : "{{c|sealed}}")
            && tag.Contains("{{y|[") && (!chinese || !tag.Contains("装有")) && tag.Contains(StatusMark) == chinese,
            "The original liquid tag was replaced with a phrase: " + tag);
        string plain = Display(noColor: true);
        Check(!plain.Contains("{{") && plain.Contains(chinese ? "已密封" : "sealed")
            && !Display(reference: true).Contains(chinese ? "淡水" : "water"),
            "The original reference or no-color option was lost: " + plain);
        volume.Volume = 0;
        foreach (bool noColor in new[] { false, true })
        {
            foreach (var (sealed_, visible, seal, expectedEmpty) in new[] {
                (true, true, true, true), (true, true, false, true),
                (true, false, true, false), (false, false, false, true),
            })
            {
                volume.Sealed = sealed_;
                volume.LiquidVisibleWhenSealed = visible;
                volume.ShowSeal = seal;
                string empty = Display(noColor: noColor);
                Check(empty.Contains(chinese ? "空" : "empty") == expectedEmpty
                    && empty.Contains(chinese ? "已密封" : "sealed") == seal
                    && empty.Contains(StatusMark) == chinese && empty.Contains("{{") != noColor,
                    "Wrong original empty or sealed tag: " + empty);
            }
        }
        volume.Volume = 12;
        volume.Sealed = false;
        foreach (bool noColor in new[] { false, true })
        {
            foreach (var (collect, matches) in new[] { ("water", true), ("blood", false) })
            {
                volume.AutoCollectLiquidType = collect;
                string display = Display(noColor: noColor);
                string action = chinese ? "自动收集" : "auto-collecting";
                int actionIndex = display.IndexOf(action, StringComparison.Ordinal);
                Check(actionIndex >= 0 && (matches == !display[actionIndex..].Contains(chinese ? "淡水" : "water")),
                    "Wrong original auto-collecting tag branch: " + display);
            }
        }
        volume.AutoCollectLiquidType = null;
        var harmony = new Harmony("hallelujahjeff.qud.zh.liquid-store.fixture");
        var confirm = AccessTools.Method(typeof(Popup), nameof(Popup.ShowYesNo));
        var capture = AccessTools.Method(typeof(QuestPreviewProbe), nameof(DeclineLiquidContainer));
        harmony.Patch(confirm, prefix: new HarmonyMethod(capture));
        try
        {
            var part = new Container { ParentObject = container };
            foreach (var (preposition, location) in new[] { ("in", "里面"), ("on", "上面") })
            {
                liquidContainerPrompt = null;
                part.Preposition = preposition;
                part.AttemptOpen(actor);
                Check(liquidContainerPrompt == (chinese ? location + "没有物品。要放点东西吗？" + StatusMark
                    : "There's nothing " + preposition + " that. Would you like to store an item?"),
                    "The original empty-container prompt lost its location: " + liquidContainerPrompt);
            }
        }
        finally
        {
            harmony.Unpatch(confirm, capture);
        }
        System.Console.WriteLine($"Liquid presentation: {(chinese ? "zh" : "en")} 24 stock naming, seal, auto-collection and storage scenarios.");
    }

    private static void VerifyContainerPrompts(bool chinese, GameObject actor, GameObject container, GameObject item)
    {
        var harmony = new Harmony("hallelujahjeff.qud.zh.container-prompts.fixture");
        void Prefix(MethodBase method, string name)
            => harmony.Patch(method, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), name)));
        var part = container.AddPart(new Container { ParentObject = container, OpenSound = "", CloseSound = "" }, DoRegistration: false);
        var storage = container.AddPart(new Inventory { ParentObject = container }, DoRegistration: false);
        bool addedInventory = actor.Inventory == null;
        var carried = actor.Inventory ?? actor.AddPart(new Inventory { ParentObject = actor }, DoRegistration: false);
        try
        {
            Prefix(AccessTools.Method(typeof(Popup), nameof(Popup.ShowYesNo)), nameof(DeclineLiquidContainer));
            Prefix(AccessTools.Method(typeof(Popup), nameof(Popup.ShowYesNoCancel)), nameof(DeclineLiquidContainer));
            Prefix(typeof(PickItem).GetMethods().Single(method => method.Name == nameof(PickItem.ShowPicker)
                && method.GetParameters()[1].ParameterType == typeof(bool).MakeByRefType()), nameof(CaptureContainerPicker));
            storage.Objects.Add(item);
            item.Physics._CurrentCell = null;
            item.Physics.InInventory = container;
            container.Physics.Owner = "Fixture owner";
            liquidContainerPrompt = containerPickerTitle = null;
            part.AttemptOpen(actor);
            Check(containerPickerTitle == null && liquidContainerPrompt == (chinese ? "这个容器不属于你。确定要打开吗？" + StatusMark
                : "That is not owned by you. Are you sure you want to open it?"), "Declining to open changed the ownership prompt or opened the picker.");

            container.Physics.Owner = null;
            foreach (var (position, zh, en) in new[] { ("in", "正在打开", "Opening"), ("on", "正在查看", "Examining") })
            {
                part.Preposition = position;
                liquidContainerPrompt = containerPickerTitle = null;
                part.AttemptOpen(actor);
                Check(liquidContainerPrompt == null && containerPickerTitle == "{{W|" + (chinese ? zh + "水罐" + StatusMark : en + " a jug") + "}}",
                    "Wrong title, article or color at the stock picker: " + containerPickerTitle);
            }

            container.Physics.Owner = "Fixture owner";
            container.SetIntProperty("DontWarnOnOpen", 1);
            liquidContainerPrompt = null;
            Check(!carried.FireEvent(Event.New("CommandTakeObject", "Object", item, "EnergyCost", 0))
                && item.InInventory == container && storage.Objects.Contains(item)
                && liquidContainerPrompt == (chinese ? "{{Y|水罐}}不属于你。确定要拿走{{C|薄片}}吗？" + StatusMark
                    : "You don't own " + container.t(DefaultDefiniteArticle: container.indicativeProximal)
                        + ". Are you sure you want to take " + item.t() + "?"),
                "Declining to take changed the original transfer, names or ownership prompt: " + liquidContainerPrompt);

            storage.Objects.Clear();
            item.Physics.InInventory = null;
            item.Physics.Owner = "Fixture owner";
            liquidContainerPrompt = null;
            Check(!carried.FireEvent(Event.New("PerformTake", "Object", item)) && item.InInventory == null
                && liquidContainerPrompt == (chinese ? "这件东西不属于你。确定要拿走吗？" + StatusMark
                    : "That is not owned by you. Are you sure you want to take it?"),
                "Declining to take a directly owned item changed the stock prompt or transfer.");
        }
        finally
        {
            if (addedInventory)
                actor.RemovePart(carried);
            harmony.UnpatchAll(harmony.Id);
            liquidContainerPrompt = containerPickerTitle = null;
        }
        Console.WriteLine("Container prompts: stock opening, examining, ownership denials, and unchanged inventory on decline.");
    }

    private static void VerifyDischargePresentation(bool chinese, GameObject source, GameObject target,
        GameObject alternate, GameObject equipment, GameObject obstacle)
    {
        var harmony = new Harmony("hallelujahjeff.qud.zh.discharge.fixture");
        var take = typeof(GameObject).GetMethods().Single(method => method.Name == nameof(GameObject.TakeDamage)
            && method.GetParameters().Length == 23 && method.GetParameters()[0].ParameterType == typeof(int)
            && method.GetParameters()[1].ParameterType == typeof(string));
        var emit = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.EmitMessage),
            new[] { typeof(char), typeof(bool), typeof(bool), typeof(bool), typeof(GameObject), typeof(GameObject), typeof(string) });
        var collect = AccessTools.Method(typeof(QuestPreviewProbe), nameof(CaptureArcDisplay));
        var hooks = new[] {
            (AccessTools.Method(typeof(GameObject), nameof(GameObject.IsVisible)), nameof(FixtureArcVisibility)),
            (AccessTools.Method(typeof(Cell), "IsVisible", Type.EmptyTypes), nameof(FixtureNoCellVisibility)),
            (AccessTools.Method(typeof(GameObject), nameof(GameObject.GetObjectContext), Type.EmptyTypes), nameof(FixtureArcEquipmentOwner)),
            (AccessTools.Method(typeof(GameObject), nameof(GameObject.GetElectricalConductivity), new[] { typeof(GameObject).MakeByRefType(),
                typeof(string).MakeByRefType(), typeof(GameObject), typeof(int) }), nameof(FixtureArcConductivity)),
            (take, nameof(CaptureArcDamage)),
        };
        foreach (var (method, probe) in hooks)
            harmony.Patch(method, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), probe)));
        harmony.Patch(emit, postfix: new HarmonyMethod(collect));
        bool prior = Options.DrawArcs;
        try
        {
            Options.DrawArcs = false;
            foreach (var (live, fromVisible, toVisible, snapshot, initial, outputCount) in new[] {
                (true, true, true, false, 0, 1), (true, false, true, false, 0, 1),
                (true, true, false, false, 0, 1), (true, false, false, false, 0, 0),
                (false, true, true, true, 0, 1), (false, false, true, true, 0, 1),
                (false, true, false, true, 0, 1), (false, true, false, true, 1, 1),
                (false, false, true, true, 1, 1), (false, false, true, false, 0, 1),
                (false, false, true, false, 1, 1), (false, false, false, true, 0, 0),
            })
            {
                source.Render.Visible = fromVisible;
                target.Render.Visible = toVisible;
                dischargeDamage = new List<(int, string)>();
                dischargeText = new List<(string, bool)>();
                int shown = initial;
                int result = source.Physics.ApplyDischarge(source.CurrentCell, target.CurrentCell, 1, ref shown, 5,
                    Target: target, Source: live ? source : null, SourceVisible: fromVisible,
                    SourceDesc: snapshot ? (chinese ? "a {{G|线圈}}〔本轮〕" : "a {{G|coil}}") : null,
                    SourceDirectionTowardTarget: snapshot ? "to the east" : null, Phase: target.GetPhase());
                Check(shown == initial + outputCount && result == shown
                    && dischargeDamage.SequenceEqual(new[] { (5, "Electric Shock") }) && dischargeText.Count == outputCount,
                    $"Arc {(live, fromVisible, toVisible, snapshot, initial)} shown={shown}, returned={result}, "
                    + $"expected outputs={outputCount}, damage={string.Join(",", dischargeDamage)}. " + string.Join(" / ", dischargeText));
                if (outputCount == 0)
                    continue;
                var (line, popup) = dischargeText.Single();
                Check(!popup, "An ordinary arc changed its receiver to a popup.");
                Check(chinese ? line.Contains("{{electrical|电弧}}") && line.EndsWith(StatusMark)
                    && !line.Contains("〔本轮〕") && !line.Contains("to the")
                    && (snapshot ? line.Contains("（朝东边）") : !line.Contains("（朝东边）"))
                    && line.Contains("卫兵") == toVisible && line.Contains("线圈") == fromVisible
                    : line.Contains("{{electrical|electrical arc}}") && !line.Contains(StatusMark),
                    "Wrong original arc message text, visibility, or snapshot direction: " + line);
            }
            System.Console.WriteLine($"Electrical arcs: {(chinese ? "zh" : "en")} 12 stock visibility, direction and damage request scenarios.");

            equipment.Physics._CurrentCell = null;
            equipment.Physics.InInventory = alternate;
            arcEquipmentContext = (equipment, alternate);
            foreach (bool live in new[] { true, false })
            foreach (var (reasonObject, reason, visible, usePopup) in new[] {
                (equipment, (string)null, true, true), (obstacle, (string)null, true, false),
                ((GameObject)null, chinese ? "{{R|自定义阻隔}}" : "{{R|custom obstruction}}", true, false),
                ((GameObject)null, (string)null, true, true), (equipment, (string)null, false, false),
            })
            {
                source.Render.Visible = live;
                target.Render.Visible = true;
                alternate.Render.Visible = visible;
                dischargeText.Clear();
                dischargeDamage.Clear();
                var used = new List<Cell>();
                int shown = 0;
                int result = source.Physics.ApplyDischarge(source.CurrentCell, target.CurrentCell, 1, ref shown, 5,
                    Target: target, UsedCells: used, Source: source, Phase: target.GetPhase(), Alternate: alternate,
                    AlternateAvoidedBecauseObject: reasonObject, AlternateAvoidedBecauseReason: reason ?? "", UsePopups: usePopup);
                Check(shown == 1 && result == shown && used.SequenceEqual(new[] { source.CurrentCell, target.CurrentCell })
                    && dischargeDamage.SequenceEqual(new[] { (5, "Electric Shock") }) && dischargeText.Count == (visible ? 2 : 1)
                    && dischargeText.All(row => row.Popup == usePopup)
                    && dischargeText[0].Text.Contains(chinese ? "{{electrical|电弧}}" : "{{electrical|electrical arc}}"),
                    "The avoided arc changed the stock path, damage, order, visibility or popup flag: " + string.Join(" / ", dischargeText));
                if (!visible)
                    continue;
                string avoided = dischargeText[1].Text;
                if (chinese)
                {
                    string who = (live ? "东边的" : "") + "{{C|旅伴}}";
                    string expected = reasonObject == equipment ? who + "携带的{{Y|绝缘靴}}使电弧绕开了。"
                        : (reasonObject == obstacle ? "由于{{M|屏障}}，" : reason != null ? "由于" + reason + "，" : "")
                            + "电弧绕过了" + who + "。";
                    Check(avoided == expected + StatusMark,
                        "An avoided arc lost a Chinese direction, colored name, item owner or optional reason: " + avoided);
                }
                else
                {
                    string plain = ColorUtility.StripFormatting(avoided);
                    Check(plain.StartsWith("The arc avoided ", StringComparison.Ordinal) && plain.Contains("companion")
                        && plain.Contains("east") == live && plain.Contains(" because of ") == (reasonObject != null || reason != null)
                        && (reasonObject != equipment || plain.Contains("insulated boots"))
                        && (reasonObject != obstacle || plain.Contains("barrier"))
                        && (reason == null || plain.Contains("custom obstruction")) && !avoided.Contains(StatusMark),
                        "An avoided arc's original English display changed: " + avoided);
                }
            }
            Console.WriteLine("Electrical arc avoidance: original eight reason and direction branches, hidden alternatives, order, color and popup flags.");

            var firstCell = target.CurrentCell;
            var secondCell = alternate.CurrentCell;
            var firstPhysics = target.Physics;
            var secondPhysics = alternate.Physics;
            alternate.PartsList.Add(secondPhysics);
            secondCell.Objects.Add(alternate);
            try
            {
                foreach (bool visible in new[] { true, false })
                {
                    target.Physics = firstPhysics;
                    source.Render.Visible = target.Render.Visible = true;
                    alternate.Render.Visible = visible;
                    dischargeText.Clear();
                    dischargeDamage.Clear();
                    arcChain = (target, alternate, new List<GameObject>());
                    string originalDirection = target.DescribeRelativeDirectionToward(alternate);
                    var used = new List<Cell>();
                    int shown = 0;
                    int result = source.Physics.ApplyDischarge(source.CurrentCell, firstCell, 2, ref shown, 5,
                        Target: target, UsedCells: used, Source: source, Phase: target.GetPhase());
                    Check(target.Physics == null && shown == 2 && result == shown
                        && used.SequenceEqual(new[] { source.CurrentCell, firstCell, secondCell })
                        && arcChain.Hits.SequenceEqual(new[] { target, alternate })
                        && dischargeDamage.SequenceEqual(new[] { (5, "Electric Shock"), (4, "Electric Shock") })
                        && dischargeText.Count == 2 && !dischargeText.Any(row => row.Popup),
                        "The original arc did not recurse with the same path, displayed order and reduced damage: " + string.Join(" / ", dischargeText));
                    string next = dischargeText[1].Text;
                    if (chinese)
                    {
                        string expected = visible ? "那道{{electrical|电弧}}跃向{{C|旅伴}}（朝东边）！"
                            : "那道{{electrical|电弧}}从{{W|卫兵}}跃向某个东西（朝东边）！";
                        Check(next == expected + StatusMark, "An actual chained arc lost its pre-hit name or direction: " + next);
                    }
                    else
                    {
                        string plain = ColorUtility.StripFormatting(next);
                        Check(plain.StartsWith(visible ? "The electrical arc leaps toward " : "The electrical arc leaps from ", StringComparison.Ordinal)
                            && plain.Contains(visible ? "companion" : "guard") && plain.EndsWith(" " + originalDirection + "!", StringComparison.Ordinal)
                            && !next.Contains(StatusMark), "The original English chained arc lost its snapshot: " + next);
                    }
                }
            }
            finally
            {
                arcChain = default;
                target.Physics = firstPhysics;
                secondCell.Objects.Remove(alternate);
                alternate.PartsList.Remove(secondPhysics);
            }
            Console.WriteLine("Chained electrical arcs: two native next hops after invalidation, name, direction, path and damage falloff.");
        }
        finally
        {
            Options.DrawArcs = prior;
            arcEquipmentContext = default;
            dischargeText = null;
            dischargeDamage = null;
            foreach (var (method, probe) in hooks)
                harmony.Unpatch(method, AccessTools.Method(typeof(QuestPreviewProbe), probe));
            harmony.Unpatch(emit, collect);
        }
    }

    private static void VerifyPreservePresentation(bool chinese, GameObject actor, Func<string, GameObject> create)
    {
        var harmony = new Harmony("hallelujahjeff.qud.zh.preserve.fixture");
        var sample = AccessTools.Method(typeof(GameObject), nameof(GameObject.CreateSample), new[] { typeof(string) });
        var take = typeof(GameObject).GetMethods().Single(method => method.Name == nameof(GameObject.TakeObject)
            && method.ReturnType == typeof(int) && method.GetParameters()[0].ParameterType == typeof(string));
        var hooks = new[] {
            (sample, nameof(FixturePreserveSample)),
            (take, nameof(CapturePreserveResult)),
            (AccessTools.Method(typeof(GameObject), nameof(GameObject.Destroy)), nameof(CapturePreserveDisposal)),
            (AccessTools.Method(typeof(GameObject), nameof(GameObject.Obliterate)), nameof(CapturePreserveDisposal)),
            (AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.IsVisible), Type.EmptyTypes), nameof(FixtureArcVisibility)),
            (AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.ReplaceWith), new[] { typeof(string) }), nameof(CaptureMillReplacement)),
            (AccessTools.DeclaredMethod(typeof(Stacker), nameof(Stacker.RemoveOne)), nameof(CaptureProcessingStackSplit)),
        };
        foreach (var (method, probe) in hooks)
            harmony.Patch(method, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), probe)));
        try
        {
            foreach (var (count, caps, measure) in new[] { (1, false, "serving"), (1, true, "drop"),
                (3, false, "serving"), (3, true, "drop") })
            {
                var ingredient = create(chinese ? "{{G|果实}}〔本轮〕" : "{{G|berry}}");
                ingredient.AddPart(new PreservableItem { ParentObject = ingredient, Result = PreserveResult, Number = 2 }, DoRegistration: false);
                if (count > 1)
                    ingredient.AddPart(new Stacker { ParentObject = ingredient, StackCount = count }, DoRegistration: false);
                preserveSample = create(chinese ? "果浆" : "fruit mash");
                preserveSample.SetStringProperty("ServingType", measure);
                preserveSample.SetStringProperty("ServingName", chinese ? "{{Y|果浆}}〔本轮〕" : "{{Y|fruit mash}}");
                preserveDisposals = 0;
                preserveTaken = default;
                string text = Campfire.PreserveItems(ingredient, actor, caps);
                string output = (count == 1 ? "" : count + " 份") + "{{G|果实}}制成了 " + (count * 2)
                    + (measure == "drop" ? "滴" : "份") + "{{Y|果浆}}" + StatusMark;
                Check(preserveDisposals == 2 && preserveTaken == (PreserveResult, count * 2, true)
                    && (chinese ? text == output : text.Contains((count * 2) + (measure == "drop" ? " drops" : " servings"))
                        && text.EndsWith("{{Y|fruit mash}}")),
                    "Wrong stock preservation quantity, disposal or meal name: " + text);
            }
            System.Console.WriteLine($"Preserving: {(chinese ? "zh" : "en")} four stock quantities and serving labels.");
            VerifyProcessingEquipment(chinese, actor, create);
        }
        finally
        {
            preserveSample = null;
            foreach (var (method, probe) in hooks)
                harmony.Unpatch(method, AccessTools.Method(typeof(QuestPreviewProbe), probe));
        }
    }

    private static void VerifyProcessingEquipment(bool chinese, GameObject player, Func<string, GameObject> create)
    {
        var patch = typeof(HallelujahJeff.QudZhWorkshopProbe.ProcessingEquipmentNoticePatch);
        var preserve = AccessTools.DeclaredMethod(typeof(Campfire), "PerformPreserve");
        var processor = AccessTools.DeclaredMethod(typeof(FoodProcessor), "ProcessFoodItem");
        var millMethod = AccessTools.DeclaredMethod(typeof(Mill), "ProcessItem");
        var reclaim = AccessTools.DeclaredMethod(typeof(ReclamationCist), "PerformReclamationOf");
        foreach (var (method, hook) in new[] { (preserve, "PreserveText"), (processor, "Preserve"),
            (millMethod, "Preserve"), (processor, "FinishPreservation"), (millMethod, "FinishPreservation"),
            (millMethod, "MillText"), (reclaim, "Reclaim") })
            Check(PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(AccessTools.DeclaredMethod(patch, hook))) == 1,
                "The original " + method.Name + " did not attach to " + hook);

        var factoryField = AccessTools.DeclaredField(typeof(GameObjectFactory), "_Factory");
        var previousFactory = factoryField.GetValue(null);
        var previousRandom = Stat.Rnd;
        var machine = create(chinese ? "{{C|机器}}〔本轮〕" : "{{C|machine}}");
        var food = new FoodProcessor { ParentObject = machine };
        var mill = new Mill { ParentObject = machine };
        var cist = new ReclamationCist { ParentObject = machine };
        string Plain(string text) => ColorUtility.StripFormatting(text);
        bool Run(MethodInfo method, IPart part, GameObject item) => (bool)method.Invoke(part, new object[] { item });
        GameObject Ingredient(int count)
        {
            var obj = create(chinese ? "{{G|果实}}〔本轮〕" : "{{G|berry}}");
            obj.AddPart(new PreservableItem { ParentObject = obj, Result = PreserveResult, Number = 2 }, DoRegistration: false);
            if (count > 1)
                obj.AddPart(new Stacker { ParentObject = obj, StackCount = count }, DoRegistration: false);
            return obj;
        }
        void Reset(bool visible)
        {
            stepOutput.Clear();
            machine.Render.Visible = visible;
            preserveDisposals = 0;
            preserveTaken = default;
            millTransform = null;
        }
        void Log(string expected)
        {
            Check(stepOutput.Count == 1 && stepOutput[0].Channel == "log" && stepOutput[0].Flag
                && Plain(stepOutput[0].Message).Equals(expected, chinese ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase),
                "Unexpected processing log or channel: " + string.Join(", ", stepOutput) + " / " + expected);
        }

        try
        {
            var factory = new GameObjectFactory();
            factoryField.SetValue(null, factory);
            factory.Blueprints["Corpse"] = new GameObjectBlueprint { Name = "Corpse" };
            factory.Blueprints["BaseLimb"] = new GameObjectBlueprint { Name = "BaseLimb", Inherits = "Corpse" };
            preserveSample = create(chinese ? "果浆" : "fruit mash");
            preserveSample.SetStringProperty("ServingType", "drop");
            preserveSample.SetStringProperty("ServingName", chinese ? "{{Y|果浆}}〔本轮〕" : "{{Y|fruit mash}}");
            foreach (bool useMill in new[] { false, true })
            foreach (bool visible in new[] { true, false })
            foreach (int count in new[] { 1, 3 })
            {
                Reset(visible);
                var item = Ingredient(count);
                processingStackPiece = Ingredient(1);
                mill.Transformations = item.Blueprint;
                bool result = useMill ? Run(millMethod, mill, item) : Run(processor, food, item);
                int used = useMill ? 1 : count;
                Check(!result && preserveDisposals == 1 && preserveTaken == (PreserveResult, 2 * used, true)
                    && (!useMill || count == 1 || item.Count == count - 1),
                    "Processing changed stack extraction, disposal order/count or registered product quantity.");
                if (visible)
                {
                    string zh = "机器" + (useMill ? "研磨" : "腌制") + "了" + (used == 1 ? "" : used + " 份")
                        + "果实，制成 " + (2 * used) + " 滴果浆。" + StatusMark;
                    string en = "The machine " + (useMill ? "mills " : "preserves ")
                        + (used == 1 ? "a berry" : used + " berries") + " into " + (2 * used) + " drops of fruit mash.";
                    Log(chinese ? zh : en);
                    if (chinese)
                        Check(stepOutput[0].Message.Contains("{{C|机器}}") && stepOutput[0].Message.Contains("{{G|果实}}")
                            && stepOutput[0].Message.Contains("{{Y|果浆}}"), "Preservation dropped stock colors.");
                }
                else
                    Check(stepOutput.Count == 0, "An unseen device exposed preservation feedback.");
            }

            foreach (bool transform in new[] { true, false })
            foreach (bool visible in new[] { true, false })
            {
                Reset(visible);
                var item = create(chinese ? "{{G|晶块}}〔本轮〕" : "{{G|crystal}}");
                mill.Transformations = item.Blueprint + ":FixturePowder";
                millReplacement = transform ? create(chinese ? "{{Y|晶粉}}〔本轮〕" : "{{Y|powder}}") : null;
                Check(Run(millMethod, mill, item) && millTransform == "FixturePowder",
                    "The original configured mill transformation changed.");
                if (transform && visible)
                    Log(chinese ? "机器把晶块磨成了晶粉。" + StatusMark : "The machine mills a crystal intoa powder.");
                else
                    Check(stepOutput.Count == 0, "A hidden or failed mill transformation emitted a line.");
            }
            Reset(true);
            var other = create("a noningredient");
            Check(Run(millMethod, mill, other) && Run(processor, food, other) && millTransform == null && stepOutput.Count == 0,
                "An ineligible ingredient produced a processing message.");

            foreach (bool limb in new[] { false, true })
            foreach (bool visible in new[] { false, true })
            {
                Reset(visible);
                Stat.Rnd = new Random(51);
                var body = create(chinese ? "{{Y|遗骸}}〔本轮〕" : "{{Y|corpse}}");
                body.SetBlueprint(new GameObjectBlueprint { Name = "FixtureBody", Inherits = limb ? "BaseLimb" : "Corpse" });
                body.SetStringProperty("FromGenotype", "True Kin");
                int expected = Stat.Random(limb ? 2 : 6, limb ? 4 : 12);
                int next = Stat.Rnd.Next();
                Stat.Rnd = new Random(51);
                Check(!Run(reclaim, cist, body) && preserveDisposals == 1 && preserveTaken == ("Food Cube", expected, true)
                    && Stat.Rnd.Next() == next, "Reclamation changed disposal, the actual food cube award or RNG.");
                if (visible)
                    Log(chinese ? "机器回收了遗骸。" + StatusMark : "The machine reclaims a corpse.");
                else
                    Check(stepOutput.Count == 0, "An unseen cist exposed reclamation feedback.");
                Reset(true);
                body.SetStringProperty("FromGenotype", "Mutated Human");
                Check(Run(reclaim, cist, body) && preserveDisposals == 0 && preserveTaken == default && stepOutput.Count == 0,
                    "Reclamation discarded or logged a mismatched genotype.");
            }
            System.Console.WriteLine("Processing: food processor, both mill paths and reclamation; quantities, visibility, colors and original RNG passed.");
            VerifyCyberneticButchery(chinese, player, create);
        }
        finally
        {
            millReplacement = null;
            processingStackPiece = null;
            Stat.Rnd = previousRandom;
            factoryField.SetValue(null, previousFactory);
            stepOutput.Clear();
        }
    }

    private static void VerifyCyberneticButchery(bool chinese, GameObject player, Func<string, GameObject> create)
    {
        var method = AccessTools.DeclaredMethod(typeof(CyberneticsButcherableCybernetic), nameof(CyberneticsButcherableCybernetic.AttemptButcher));
        var render = AccessTools.DeclaredMethod(typeof(HallelujahJeff.QudZhWorkshopProbe.ProcessingEquipmentNoticePatch), "ButcherText");
        Check(PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(render)) == 4, "Implant extraction did not attach all four original outputs.");
        var fixture = new Harmony("hallelujahjeff.qud.zh.butcher.fixture");
        void Prefix(Type type, string target, string probe, Type[] args = null)
            => fixture.Patch(AccessTools.Method(type, target, args), prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), probe)));
        try
        {
            Prefix(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.PlayWorldSound), nameof(SkipConsumedUi));
            Prefix(typeof(GameObject), nameof(GameObject.TakeObject), nameof(CaptureButcherLoot),
                new[] { typeof(GameObject), typeof(bool), typeof(bool), typeof(int?), typeof(string), typeof(List<GameObject>) });
            Prefix(typeof(GameObject), nameof(GameObject.UseEnergy), nameof(CaptureButcherEnergy),
                new[] { typeof(int), typeof(string), typeof(string), typeof(int?), typeof(bool) });
            Prefix(typeof(GameObject), nameof(GameObject.Bloodsplatter), nameof(CaptureButcherBlood), new[] { typeof(bool) });
            var witness = create(chinese ? "{{G|工匠}}" : "{{G|Technician}}");
            witness.SetIntProperty("ProperNoun", 1);
            var cell = player.CurrentCell;
            foreach (bool isPlayer in new[] { true, false })
            foreach (bool success in new[] { true, false })
            foreach (bool adjacent in new[] { false, true })
            foreach (bool visible in isPlayer ? new[] { true } : new[] { true, false })
            {
                var actor = isPlayer ? player : witness;
                actor.Render.Visible = visible;
                var body = create(chinese ? "{{Y|遗骸}}〔本轮〕" : "{{Y|corpse}}");
                body.Physics._CurrentCell = adjacent ? cell.ParentZone.GetCell(cell.X + 1, cell.Y) : cell;
                body.SetIntProperty("StoredByPlayer", 1);
                butcherLoot = create(chinese ? "{{C|植入体}}〔本轮〕" : "{{C|implant}}");
                butcherLoot.SetStringProperty("CannotEquip", "fixture");
                var part = new CyberneticsButcherableCybernetic(butcherLoot) { ParentObject = body, BaseSuccessChance = success ? 100 : 0 };
                butcherOperations = new List<string>();
                stepOutput.Clear();
                lastPopup = null;
                preserveDisposals = 0;

                Check(part.AttemptButcher(actor, SkipSkill: true, IntoInventory: true, FromCell: cell), "An eligible stock implant extraction failed to run.");
                Check(part.Cybernetics.Count == 0 && preserveDisposals == 1
                    && butcherOperations.SequenceEqual(success ? new[] { "take", "splatter", "energy" } : new[] { "splatter", "energy" })
                    && (butcherLoot.GetIntProperty("FromStoredByPlayer") != 0) == success
                    && (butcherLoot.GetStringProperty("CannotEquip") == null) == success,
                    "Implant recovery changed loot, disposal, the original operation order or stored-by-player behavior.");
                if (!visible)
                {
                    Check(stepOutput.Count == 0 && lastPopup == null, "An invisible extractor leaked a message.");
                    continue;
                }
                string text = isPlayer ? lastPopup : stepOutput.Single().Message;
                Check(isPlayer ? stepOutput.Count == 0 && lastPopupLogged : lastPopup == null,
                    "Implant extraction changed the original popup or right-panel destination.");
                string trimmed = ColorUtility.StripFormatting(text);
                if (chinese)
                {
                    string location = adjacent ? "（在东边）" : "";
                    string expected = (isPlayer ? "你" : "工匠") + "从遗骸" + location + (success
                        ? "上取出了植入体。" : "上扯出了植入体，却在过程中弄坏了植入体。") + StatusMark;
                    Check(trimmed == expected && text.Contains("{{Y|遗骸}}") && text.Contains("{{C|植入体}}")
                        && (!isPlayer || text.StartsWith(success ? "{{g|" : "{{r|", StringComparison.Ordinal)),
                        "Implant extraction left a pronoun, lost a direction or changed its color: " + text + " / " + expected);
                }
                else
                {
                    string direction = adjacent ? " " + Directions.GetDirectionDescription(actor, cell.GetDirectionFromCell(body.CurrentCell)) : "";
                    string expected = (isPlayer ? "You" : "Technician") + (success
                        ? (isPlayer ? " butcher" : " butchers") + " an implant from the corpse" + direction + "."
                        : (isPlayer ? " rip" : " rips") + " an implant out of the corpse" + direction
                            + (isPlayer ? ", but destroy " : ", but destroys ") + butcherLoot.them + " in the process.");
                    Check(trimmed == expected, "The original implant extraction English changed: " + text + " / " + expected);
                }
            }
            System.Console.WriteLine("Implant extraction: twelve original outcome, actor, direction and visibility cases with correct loot and energy.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            butcherLoot = null;
            butcherOperations = null;
        }
    }

    private static readonly List<(string Text, bool Dialog)> waterAndCleaningOutput = new();
    private static (string Liquid, int Drams) vomitCover;
    private static int cleaningDrams;
    private static bool cleaningUsesNativeEmit;
    private static int lastCleaningFlow;

    private static bool CaptureCleaningFlow(int Amount, ref bool __result)
    {
        lastCleaningFlow = Amount;
        if (Amount > 0)
            cleaningDrams += Amount;
        __result = true;
        return false;
    }

    private static bool CaptureWaterAndCleaning(string Msg, bool FromDialog)
    {
        if (cleaningUsesNativeEmit)
            return true;
        waterAndCleaningOutput.Add((Msg, FromDialog));
        return false;
    }

    private static bool CaptureWaterLoss(string Message)
    {
        waterAndCleaningOutput.Add((Message, false));
        return false;
    }

    private static bool CaptureVomitCover(Effect E, ref bool __result)
    {
        if (E is not LiquidCovered covering)
            return true;
        vomitCover = (covering.Liquid.Primary, covering.Liquid.Volume);
        __result = true;
        return false;
    }

    private static void VerifyConversationTakeLiquid(bool chinese, string directory)
    {
        var blueprints = (Dictionary<string, ConversationXMLBlueprint>)AccessTools.Field(typeof(Conversation), "_Blueprints").GetValue(null);
        var klanq = blueprints["PaxKlanq2"];
        var node = klanq.Children.Single(child => child.ID == "BuildGolem").Children
            .Single(child => child.ID == "GolemThreeDaysChoice").Children.Single(child => child.ID == "TakeLiquid");
        const string source = "You don't have enough primordial soup.";
        Check(node.Text == (chinese ? "你的原生汤不够。" : source),
            "The original take-liquid node did not load its bundled text: " + node.Text);
        var take = new XRL.World.Conversations.Parts.TakeLiquid();
        Check(take.Load(node) && take.Liquids == "proteangunk" && take.Amount == "20" && take.Destroy && take.Require
            && take.Priority == 10 && take.WantEvent(EnterElementEvent.ID, 0) && take.WantEvent(EnteredElementEvent.ID, 0),
            "The original Klanq requirement or event registration changed.");
        var priorCore = XRLCore.Core;
        var registry = AccessTools.Field(typeof(LiquidVolume), "_Liquids");
        var priorLiquids = registry.GetValue(null);
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.RegisteredEvents = EventRegistry.Get();
        GameObject Object(string name)
        {
            var item = CookbookObject(name, name);
            item.Physics = new Physics { ParentObject = item };
            return item;
        }
        var player = Object("liquid donor");
        player.AddPart(new Inventory { ParentObject = player }, DoRegistration: false);
        var container = Object("sealed flask fixture");
        var volume = new LiquidVolume { ParentObject = container, Primary = take.Liquids, Volume = 19, MaxVolume = 40,
            ComponentLiquids = { [take.Liquids] = 1000 } };
        container.AddPart(volume, DoRegistration: false);
        player.Inventory.Objects.Add(container);
        container.Physics.InInventory = player;
        core.Game.Player = new GamePlayer { _Body = player };
        var blueprint = Blank<LiquidBlueprint>();
        blueprint.DisplayName = chinese ? "原生汤" : "primordial soup";
        blueprint.Colors = "gG";
        try
        {
            XRLCore.Core = core;
            registry.SetValue(null, new StringMap<BaseLiquid> { [take.Liquids] = new BaseLiquid { ID = take.Liquids, Blueprint = blueprint } });
            using var rows = new StreamWriter(Path.Combine(directory, "harmony-take-liquid-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (int before in new[] { 19, 21 })
            {
                volume.Volume = before;
                lastPopup = null;
                bool enter = take.HandleEvent(new EnterElementEvent());
                string text = lastPopup;
                Check(volume.Volume == before && player.GetFreeDrams(take.Liquids) == before && enter == (before >= 20)
                    && text == (enter ? null : chinese ? "你的原生汤不够。" : source),
                    "The original take-liquid check changed its amount or text: " + before + " / " + text);
                if (enter)
                    Check(take.HandleEvent(new EnteredElementEvent()), "The original confirmed Klanq action stopped entering the node.");
                int after = volume.Volume;
                Check(after == (enter ? before - 20 : before), "Primordial soup was consumed at the wrong point or in the wrong amount.");
                rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { route = enter ? "enough" : "short", text, enter, before, after }));
            }
        }
        finally
        {
            registry.SetValue(null, priorLiquids);
            XRLCore.Core = priorCore;
            lastPopup = null;
        }
        Console.WriteLine("Take liquid: original Klanq conversation XML, refusal popup and confirmed twenty-dram consumption.");
    }

    private static (GolemQuestMound Mound, GameObject Actor, int Ticks) golemBuildRequest;

    private static bool CaptureGolemBuild(GolemQuestMound __instance, GameObject Actor, int DurationTicks)
    {
        golemBuildRequest = (__instance, Actor, DurationTicks);
        return false;
    }

    private static void VerifyConversationBuildGolem(bool chinese, string directory)
    {
        var blueprints = (Dictionary<string, ConversationXMLBlueprint>)AccessTools.Field(typeof(Conversation), "_Blueprints").GetValue(null);
        var node = blueprints["PaxKlanq2"].Children.Single(child => child.ID == "BuildGolem").Children
            .Single(child => child.ID == "GolemThreeDaysChoice").Children.Single(child => child.ID == "BuildGolem");
        var part = new XRL.World.Conversations.Parts.BuildGolem();
        string expected = chinese ? "你还没把这土丘所需的材料备齐。"
            : "You haven't provided the mound with all the necessary materials.";
        Check(part.Load(node) && part.Message == expected && part.TimeDays == 3
            && part.WantEvent(EnterElementEvent.ID, 0) && part.WantEvent(EnteredElementEvent.ID, 0),
            "The native Klanq part did not load the localized material refusal or the original wait: " + part.Message);
        var priorCore = XRLCore.Core;
        var priorSpeaker = ConversationUI.Speaker;
        string priorPopup = lastPopup;
        var core = Blank<XRLCore>();
        core.Game = new XRLGame { TimeTicks = 12000, RegisteredEvents = EventRegistry.Get() };
        var zone = new Zone(10, 10) { ZoneID = "JoppaWorld.0.0.1.1.10" };
        var cell = zone.GetCell(3, 3);
        var speaker = CookbookObject("PaxKlanq2", "Klanq");
        speaker.Physics = new Physics { ParentObject = speaker, _CurrentCell = cell };
        var moundObject = CookbookObject("GolemQuestMound", "mound");
        moundObject.Physics = new Physics { ParentObject = moundObject, _CurrentCell = cell };
        var mound = new GolemQuestMound { ParentObject = moundObject };
        moundObject.AddPart(mound, DoRegistration: false);
        cell.Objects.Add(moundObject);
        var player = CookbookObject("Golem builder fixture", "Golem builder");
        core.Game.Player = new GamePlayer { _Body = player };
        var system = new GolemQuestSystem();
        var fixture = new Harmony("hallelujahjeff.qud.zh.build-golem.fixture");
        fixture.Patch(AccessTools.DeclaredMethod(typeof(GolemQuestMound), nameof(GolemQuestMound.Build)),
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(CaptureGolemBuild))));
        try
        {
            XRLCore.Core = core;
            ConversationUI.Speaker = speaker;
            using var rows = new StreamWriter(Path.Combine(directory, "harmony-golem-materials-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (string route in new[] { "no-system", "materials-missing", "ready" })
            {
                bool ready = route == "ready";
                if (route == "materials-missing")
                    core.Game.Systems.Add(system);
                if (ready)
                    system.Selections.Clear();
                golemBuildRequest = default;
                lastPopup = null;
                part.Awake();
                Check(ReferenceEquals(system.Mound, route == "no-system" ? null : mound),
                    "The dialogue did not find the original mound through the speaker's zone.");
                bool enter = part.HandleEvent(new EnterElementEvent());
                Check(enter == ready && lastPopup == (ready ? null : expected) && golemBuildRequest == default,
                    "The native material check changed its action or popup: " + route + " / " + lastPopup);
                if (enter)
                    Check(part.HandleEvent(new EnteredElementEvent()) && golemBuildRequest == (mound, player, 3600),
                        "The original three-day build did not start after confirmation.");
                part.Dispose();
                Check(system.Mound == null && core.Game.TimeTicks == 12000, "The prompt changed the original clock or mound cleanup.");
                rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    route, text = lastPopup, enter, requestedTicks = golemBuildRequest.Ticks, clock = core.Game.TimeTicks,
                }));
            }
        }
        finally
        {
            part.Dispose();
            fixture.UnpatchAll(fixture.Id);
            XRLCore.Core = priorCore;
            ConversationUI.Speaker = priorSpeaker;
            lastPopup = priorPopup;
            golemBuildRequest = default;
        }
        Console.WriteLine("Golem materials: standalone Klanq dialogue refusal, original mound lookup and three-day build dispatch.");
    }

    private static void ReadNativeStatistics(string path)
    {
        var factory = (Factory)AccessTools.Field(AccessTools.Inner(typeof(StatisticBlueprint), "InternalFactory"), "Instance").GetValue(null);
        using var stream = File.OpenRead(path);
        using var reader = new BlueprintReader(stream, factory);
        reader.MoveToContent();
        reader.ReadBlueprint(factory);
        factory.Finish();
    }

    private static void VerifyWarmStaticDrinkPoints(bool chinese, string stock, string bundle, string directory)
    {
        var stats = (StringMap<StatisticBlueprint>)AccessTools.Field(typeof(IFactory<StatisticBlueprint>), "Valid").GetValue(null);
        var priorStats = stats.ToArray();
        var old = (XRLCore.Core, GameManager.Instance, Stat.Rnd, Options.Sound, Gender.Genders, PronounSet.DefaultPlayer);
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.RegisteredEvents = EventRegistry.Get();
        core.Game.Player = new GamePlayer();
        var effecting = AccessTools.Field(typeof(GameManager), "_StaticEffecting");
        try
        {
            ReadNativeStatistics(Path.Combine(stock, "Statistics.xml"));
            if (chinese)
                ReadNativeStatistics(Path.Combine(bundle, "QudZhBase.Statistics.xml"));
            XRLCore.Core = core;
            Options.Sound = false;
            Gender.Genders = new StringMap<Gender> { ["neuter"] = new Gender("neuter") };
            PronounSet.DefaultPlayer = new PronounSet(_Subjective: "you", _Objective: "you", _PossessiveAdjective: "your");
            using var rows = new StreamWriter(Path.Combine(directory, "harmony-warm-static-points-" + (chinese ? "zh" : "en") + ".jsonl"));
            var liquid = new LiquidVolume { Primary = "warmstatic", Volume = 3, ComponentLiquids = { ["warmstatic"] = 1000 } };
            var part = new GlitchOnDrink();
            foreach (var (route, isPlayer, isMutant, seed) in new[] {
                ("mutation-points", true, true, 1), ("mutant-skill-points", true, true, 0),
                ("skill-points", true, false, 1), ("npc-silent", false, false, 1),
            })
            {
                var actor = CookbookObject("warm-static " + route, "warm-static drinker");
                actor.GenderName = "neuter";
                if (isMutant)
                    actor.SetIntProperty("Creature", 1);
                actor.Statistics = new Dictionary<string, Statistic> {
                    ["MP"] = new Statistic(StatisticBlueprint.Get("MP")), ["SP"] = new Statistic(StatisticBlueprint.Get("SP")),
                };
                actor.Statistics["MP"].BaseValue = 2;
                actor.Statistics["SP"].BaseValue = 7;
                core.Game.Player._Body = isPlayer ? actor : null;
                GameManager.Instance = Blank<GameManager>();
                Check(actor.IsMutant() == isMutant, "Unexpected original mutant eligibility.");
                var expectedRandom = new Random(seed);
                bool mp = isMutant && expectedRandom.Next(1, 101) <= 50;
                Check(mp == (route == "mutation-points"), "The fixture did not select the intended reward branch.");
                int amount = mp ? expectedRandom.Next(4, 13) : expectedRandom.Next(400, 1201);
                int next = expectedRandom.Next();
                Stat.Rnd = new Random(seed);
                lastPopup = null;
                lastPopupLogged = false;
                stepOutput.Clear();
                using var holder = TextBuilder.Get();
                var drink = new BaseLiquidPart.DrankEvent { Target = actor, Volume = liquid, Amount = 1, Message = holder };
                bool result = part.Drank(ref drink);
                string stat = mp ? "MP" : "SP";
                string label = chinese ? (mp ? "变异点" : "技能点") : (mp ? "mutation points" : "skill points");
                string expected = chinese ? $"你的{label}增加了 {{{{rules|{amount}}}}} 点！" : $"You gain {{{{rules|{amount}}}}} {label}!";
                int mutationPoints = actor.Statistics["MP"].BaseValue, skillPoints = actor.Statistics["SP"].BaseValue;
                int visual = (int)effecting.GetValue(GameManager.Instance);
                Check(result && actor.Statistics[stat].Blueprint.DisplayName == label
                    && mutationPoints == 2 + (mp ? amount : 0) && skillPoints == 7 + (mp ? 0 : amount)
                    && Stat.Rnd.Next() == next && holder.Length == 0 && !drink.ExitInterface && stepOutput.Count == 0
                    && visual == (isPlayer ? 2 : 0) && lastPopupLogged == isPlayer && lastPopup == (isPlayer ? expected : null),
                    "The original warm static drink changed the points, popup or silent branch: " + route + " / " + lastPopup + " / " + expected);
                rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { route, stat, label, amount, next, mutationPoints, skillPoints,
                    visual, logged = lastPopupLogged, text = lastPopup }));
            }
        }
        finally
        {
            stats.Clear();
            foreach (var row in priorStats)
                stats.Add(row.Key, row.Value);
            (XRLCore.Core, GameManager.Instance, Stat.Rnd, Options.Sound, Gender.Genders, PronounSet.DefaultPlayer) = old;
            lastPopup = null;
            stepOutput.Clear();
        }
        Console.WriteLine("Warm static drink: native MP and SP tables reach the original success popup, with paired random, player visual and NPC silence.");
    }

    private static void VerifyWaterAndCleaning(bool chinese, string stock, string preview, string directory)
    {
        var old = XRLCore.Core;
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.Player = new GamePlayer();
        core.Game.Turns = 125;
        core.Game.TimeTicks = 125;
        core.Game.RegisteredEvents = EventRegistry.Get();
        core.Game.StringGameState = new Dictionary<string, string>();
        var fixture = new Harmony("hallelujahjeff.qud.zh.water-cleaning.fixture");
        var registry = AccessTools.Field(typeof(LiquidVolume), "_Liquids");
        var priorLiquids = registry.GetValue(null);
        var priorRandom = Stat.Rnd;
        var priorGenders = Gender.Genders;
        var priorNeuter = Gender.DefaultNeuter;
        var priorPlayerPronouns = PronounSet.DefaultPlayer;
        var originalWaterEvent = AccessTools.DeclaredMethod(typeof(Stomach), nameof(Stomach.FireEvent), new[] { typeof(Event) });
        var originalVomit = AccessTools.DeclaredMethod(typeof(Stomach), nameof(Stomach.HandleEvent), new[] { typeof(InduceVomitingEvent) });
        MethodInfo Call(MethodBase original, string name) => PatchProcessor.GetOriginalInstructions(original)
            .Select(op => op.operand).OfType<MethodInfo>().Distinct().Single(method => method.Name == name);
        void Hook(MethodBase original, string prefix) => fixture.Patch(original,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), prefix)));
        GameObject Make(string label)
        {
            var obj = CookbookObject(label, label);
            AccessTools.Field(typeof(GameObjectBlueprint), "_Proper").SetValue(obj.GetBlueprint(), false);
            obj.Physics = new Physics { ParentObject = obj };
            obj.GenderName = "neuter";
            return obj;
        }
        try
        {
            XRLCore.Core = core;
            Gender.Genders = new StringMap<Gender> { ["neuter"] = Gender.DefaultNeuter = new Gender("neuter") };
            PronounSet.DefaultPlayer = new PronounSet(_Subjective: "you", _Objective: "you", _PossessiveAdjective: "your", _Reflexive: "yourself");
            var player = Make(chinese ? "旅人" : "traveler");
            core.Game.Player._Body = player;
            var robe = Make(chinese ? "{{C|布袍}}" : "{{C|robe}}");
            var liquids = new StringMap<BaseLiquid>();
            foreach (var (id, zh, en) in new[] {
                ("blood", "{{r|血}}", "{{r|blood}}"), ("oil", "{{w|油}}", "{{w|oil}}"),
                ("slime", "{{G|黏液}}", "{{G|slime}}"), ("putrid", "腐液", "putrid liquid"),
                ("water", "{{B|淡水}}", "{{B|water}}"),
            })
            {
                var blueprint = Blank<LiquidBlueprint>();
                blueprint.DisplayName = chinese ? zh : en;
                blueprint.Adjective = blueprint.DisplayName;
                blueprint.Colors = "rR";
                liquids[id] = new BaseLiquid { ID = id, Blueprint = blueprint };
            }
            registry.SetValue(null, liquids);
            Hook(AccessTools.DeclaredMethod(typeof(Messaging), nameof(Messaging.EmitMessage),
                new[] { typeof(GameObject), typeof(string), typeof(char), typeof(bool), typeof(bool), typeof(bool),
                    typeof(GameObject), typeof(GameObject), typeof(string), typeof(string) }), nameof(CaptureWaterAndCleaning));
            Hook(Call(originalWaterEvent, "AddPlayerMessage"), nameof(CaptureWaterLoss));
            Hook(Call(originalVomit, nameof(GameObject.ApplyEffect)), nameof(CaptureVomitCover));
            Hook(Call(originalVomit, nameof(GameObject.UseEnergy)), nameof(SkipConsumedUi));
            Hook(AccessTools.DeclaredMethod(typeof(LiquidVolume), nameof(LiquidVolume.FlowIntoCell)), nameof(CaptureCleaningFlow));

            using var rows = new StreamWriter(Path.Combine(directory, "harmony-water-cleaning-" + (chinese ? "zh" : "en") + ".jsonl"));
            void Record(string route, string text, int water = 0, bool gate = false, string[] types = null)
                => rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { route, text, water, gate, types }));
            foreach (bool known in new[] { false, true })
            {
                var liquid = known ? new LiquidVolume { Primary = "blood", Secondary = "oil", Volume = 6,
                    ComponentLiquids = { ["blood"] = 600, ["oil"] = 300, ["slime"] = 100 } } : null;
                if (liquid != null)
                    liquid.MaxVolume = 10;
                var cover = new LiquidCovered { Object = robe, Liquid = liquid };
                robe.Effects.Add(cover);
                Check(CleanItemsEvent.PerformFor(player, robe, null, out var objects, out var types) && objects.SequenceEqual(new[] { robe })
                    && !robe.HasEffect<LiquidCovered>(), "The original cleaning event did not register and remove the covering.");
                string[] expected = known ? new[] { "blood", "oil", "slime" }.Select(id => liquids[id].GetName(liquid)).ToArray()
                    : new[] { chinese ? "液体" : "liquids" };
                Check(types.SequenceEqual(expected), "The original cleaning types changed order: " + string.Join(" / ", types));
                waterAndCleaningOutput.Clear();
                var source = Make(chinese ? "水囊" : "waterskin");
                var water = new LiquidVolume { ParentObject = source, Primary = "water", Volume = 4, MaxVolume = 10,
                    ComponentLiquids = { ["water"] = 1000 } };
                source.LiquidVolume = water;
                stepOutput.Clear();
                cleaningDrams = 0;
                cleaningUsesNativeEmit = true;
                LiquidVolume.CleaningMessage(player, objects, types, source, water, UseDram: true);
                cleaningUsesNativeEmit = false;
                string notice = stepOutput.Single().Message;
                Check(cleaningDrams == 1, "The original cleaning did not request exactly one dram.");
                Check(expected.All(term => notice.Contains(Markup.Strip(term))) && notice.Contains(chinese ? "布袍" : "robe"),
                    "The registered types did not reach the original cleaning notice: " + notice);
                Record(known ? "clean-mixture" : "clean-unknown", notice, cleaningDrams, gate: robe.HasEffect<LiquidCovered>(), types: types.ToArray());
            }
            var stain = new LiquidStained { Object = robe, Liquid = new LiquidVolume { Primary = "blood", Volume = 6,
                ComponentLiquids = { ["blood"] = 1000 } } };
            robe.Effects.Add(stain);
            cleaningDrams = 0;
            lastCleaningFlow = 0;
            Check(CleanItemsEvent.PerformFor(player, robe, null, out var stainedObjects, out var stains)
                && stainedObjects.SequenceEqual(new[] { robe }) && !robe.HasEffect<LiquidStained>()
                && stains.SequenceEqual(new[] { chinese ? "污渍" : "stains" }) && stain.Liquid.Volume == 1 && cleaningDrams == 0 && lastCleaningFlow == -1,
                "The stain cleaning action did not use its native label, register the item or remove its stain.");
            var rag = Make(chinese ? "抹布" : "rag");
            var cleaningName = AccessTools.DeclaredMethod(typeof(LiquidVolume), "GetNameForCleaningMessage");
            string NameFor(GameObject item) => (string)cleaningName.Invoke(null, new object[] { player, item });
            string StockNameFor(GameObject item) => XRL.Language.Strings._T("Liquid Volume - Cleaning message, cleaned item",
                "=object.a.name:asPossessed:secondPerson=").SetSubject(player).SetObject(item).ToString();
            Check(NameFor(player) == (chinese ? "自己" : StockNameFor(player)) && NameFor(robe) == StockNameFor(robe),
                "The original cleaning helper did not distinguish cleaning oneself from cleaning an item.");
            stepOutput.Clear();
            cleaningUsesNativeEmit = true;
            LiquidVolume.CleaningMessage(player, new List<GameObject> { player, robe }, stains, rag);
            cleaningUsesNativeEmit = false;
            Check(stepOutput.Single().Message.Contains(NameFor(player), StringComparison.Ordinal)
                && stepOutput.Single().Message.Contains(NameFor(robe), StringComparison.Ordinal),
                "The native cleaning log dropped the actor or equipment name.");
            Console.WriteLine("Cleaning oneself: original object list, reflexive subject and English fallback.");
            stepOutput.Clear();
            cleaningUsesNativeEmit = true;
            LiquidVolume.CleaningMessage(player, stainedObjects, stains, rag);
            cleaningUsesNativeEmit = false;
            string stainNotice = stepOutput.Single().Message;
            Check(stainNotice.Contains(stains[0]) && stainNotice.Contains(Markup.Strip(robe.Render.DisplayName)) && stainNotice.Contains(rag.Render.DisplayName),
                "The original cleaning log did not use the stain, item and source names: " + stainNotice);
            Record("clean-stain", stainNotice, cleaningDrams, gate: robe.HasEffect<LiquidStained>(), types: stains.ToArray());
            foreach (string route in new[] { "mess-volume", "mess-object", "mess-no-source" })
            {
                var source = route == "mess-no-source" ? null : Make(route == "mess-volume"
                    ? (chinese ? "水囊" : "waterskin") : (chinese ? "抹布" : "rag"));
                if (route == "mess-volume")
                    source.LiquidVolume = new LiquidVolume { ParentObject = source, Primary = "water", Volume = 4, MaxVolume = 10,
                        ComponentLiquids = { ["water"] = 1000 } };
                var types = new List<string>();
                stepOutput.Clear();
                cleaningDrams = 0;
                cleaningUsesNativeEmit = true;
                expectStockCleaningNullSource = source == null;
                LiquidVolume.CleaningMessage(player, new List<GameObject> { robe }, types, source, UseDram: route == "mess-volume");
                expectStockCleaningNullSource = false;
                cleaningUsesNativeEmit = false;
                string notice = stepOutput.Single().Message;
                string word = chinese ? "污物" : "mess";
                Check(types.SequenceEqual(new[] { word }) && notice.Contains(word) && notice.Contains(chinese ? "布袍" : "robe")
                    && (route != "mess-volume" || notice.Contains(chinese ? "一特拉姆" : "a dram"))
                    && (route != "mess-object" || notice.Contains(chinese ? "抹布" : "rag"))
                    && cleaningDrams == (route == "mess-volume" ? 1 : 0),
                    "The stock empty mess list did not enter its original source branch: " + route + " / " + notice);
                Record(route, notice, cleaningDrams, types: types.ToArray());
            }
            var stomach = player.AddPart(new Stomach { ParentObject = player }, DoRegistration: false);
            player.RegisterEvent(stomach, PooledEvent<InduceVomitingEvent>.ID);
            foreach (bool amphibious in new[] { false, true })
            {
                var trait = amphibious ? player.AddPart(new XRL.World.Parts.Mutation.Amphibious { ParentObject = player },
                    DoRegistration: false) : null;
                waterAndCleaningOutput.Clear();
                stomach.Water = 5000;
                Check(stomach.FireEvent(Event.New("AddWater", "Amount", -100))
                    && stomach.Water == (amphibious ? 4990 : 4900) && waterAndCleaningOutput.Count == 1,
                    "The original water loss changed its amount or notice.");
                Record(amphibious ? "loss-body" : "loss-throat", waterAndCleaningOutput[0].Text, stomach.Water);
                if (trait != null)
                    player.RemovePart(trait);
            }
            foreach (bool provided in new[] { false, true })
            {
                stomach.Water = RuleSettings.WATER_MAXIMUM;
                player.SetLongProperty("VomitedOnTurn", 0);
                waterAndCleaningOutput.Clear();
                vomitCover = default;
                Stat.Rnd = new Random(4251);
                int expected = new Random(4251).Next(RuleSettings.WATER_MAXIMUM * 2 / 5, RuleSettings.WATER_MAXIMUM * 3 / 5 + 1);
                using var holder = TextBuilder.Get();
                var add = Event.New("AddWater", "Amount", 1000);
                add.SetFlag("Forced", true);
                if (provided)
                    add.SetParameter("MessageHolder", holder);
                bool result = stomach.FireEvent(add);
                string text = provided ? holder.ToString() : waterAndCleaningOutput.Single().Text;
                Check(!result && stomach.Water == expected && player.GetLongProperty("VomitedOnTurn") == core.Game.Turns
                    && vomitCover == ("putrid", 2) && (provided ? waterAndCleaningOutput.Count == 0 : waterAndCleaningOutput.Single().Dialog)
                    && text.IndexOf(chinese ? "太多" : "way too much", StringComparison.Ordinal) >= 0
                    && text.EndsWith(chinese ? "你呕吐了！" : "You vomit!", StringComparison.Ordinal),
                    "The original forced drink changed its spill, cooldown, water or combined text: " + text);
                Record(provided ? "vomit-holder" : "vomit-notice", text, stomach.Water, gate: result);
            }
            WithNativeLiquidBlueprints(chinese, stock, Path.Combine(preview, "QudZhBase.Liquids.xml"),
                () => VerifyHitVomitVolume(chinese, player, Make("hit-vomit attacker"), directory));
            VerifyThirstNotices(chinese, core.Game, player, stomach, Make, Hook, directory);
            VerifyStockLiquidActions(chinese, player, stomach, Make, liquids, directory);
            VerifyTongueOnEat(chinese, player, Make, directory);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            registry.SetValue(null, priorLiquids);
            Stat.Rnd = priorRandom;
            Gender.Genders = priorGenders;
            Gender.DefaultNeuter = priorNeuter;
            PronounSet.DefaultPlayer = priorPlayerPronouns;
            XRLCore.Core = old;
            stepOutput.Clear();
            waterAndCleaningOutput.Clear();
            vomitCover = default;
            cleaningUsesNativeEmit = false;
            expectStockCleaningNullSource = false;
        }
        Console.WriteLine("Water and cleaning: ten original routes with registered liquids, stains, empty-type fallback, hydration, vomit and channel receipts.");
    }

    private static void VerifyHitVomitVolume(bool chinese, GameObject defender, GameObject attacker, string directory)
    {
        var blueprint = LiquidBlueprint.Get("Putrescence");
        var putrescence = (BaseLiquid)Activator.CreateInstance(blueprint.Type);
        putrescence.Initialize(blueprint.Slug);
        var drink = putrescence.Parts.OfType<VomitOnDrink>().Single();
        Check(ReferenceEquals(putrescence.Blueprint, blueprint) && putrescence.ID == "putrid"
            && drink.Message == (chinese ? "太难吃了！" : "It's disgusting!"), "The native putrid drink component or its message changed.");
        var liquids = LiquidVolume.Liquids;
        var prior = liquids["putrid"];
        try
        {
            liquids["putrid"] = putrescence;
            var producer = new VomitOnHit { ParentObject = attacker, Hurls = 1 };
            using var receipt = new StreamWriter(Path.Combine(directory, "harmony-hit-vomit-volume-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (var id in new[] { "WeaponHit", "AttackerAfterDamage", "DealingMissileDamage", "WeaponMissileWeaponHit" })
            foreach (int chance in new[] { 0, 100 })
            {
                producer.Chance = chance;
                stepOutput.Clear();
                waterAndCleaningOutput.Clear();
                string error = null;
                try
                {
                    var hit = Event.New(id).SetParameter("Attacker", attacker).SetParameter("Defender", defender).SetParameter("Weapon", attacker);
                    Check(producer.FireEvent(hit),
                        "The stock hit producer interrupted the gameplay event.");
                }
                catch (NullReferenceException ex) when (ex.StackTrace?.Contains("MessageOnDrink.BuildMessage") == true)
                {
                    error = nameof(NullReferenceException);
                }
                Check(error == (chance == 100 ? nameof(NullReferenceException) : null)
                    && stepOutput.Count == 0 && waterAndCleaningOutput.Count == 0,
                    "The stock no-volume drink producer changed its original exception or emitted a message: " + id);
                receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { route = id, chance, error, logs = stepOutput.Count,
                    blueprint = blueprint.Name, slug = putrescence.ID, component = drink.GetType().FullName, message = drink.Message }));
            }
        }
        finally
        {
            liquids["putrid"] = prior;
        }
        Console.WriteLine("Hit-induced vomit volume: stock putrid XML and native drink components reached the no-volume builder before logging.");
    }

    private static bool AcceptThirstTravelStop(string Message, ref DialogResult __result)
    {
        lastPopup = Message;
        __result = DialogResult.Yes;
        return false;
    }

    private sealed class StockDrinkFixturePart : BaseLiquidPart
    {
        internal bool Reject;
        internal int Calls;

        public override bool Drank(ref DrankEvent E)
        {
            Check(E.Amount == 1 && E.Volume != null && E.Target != null, "The original drink changed its component arguments.");
            Calls++;
            if (Reject)
            {
                E.ExitInterface = true;
                return false;
            }
            E.Target.GetPart<Stomach>().HungerLevel = 0;
            return true;
        }
    }

    private static void VerifyTongueOnEat(bool chinese, GameObject player, Func<string, GameObject> make, string directory)
    {
        const string source = "A trio of tongues vegetate from =subject.t's= =bodypart:Face=!";
        var fixture = new Harmony("qudzh.verify.tongue-on-eat");
        var witness = make(chinese ? "{{Y|旅者}}" : "{{Y|Guide}}");
        witness.SetIntProperty("ProperNoun", 1);
        var food = new TongueOnEat();
        var priorRandom = (Stat.Rnd, Genkit.Calc.R);
        try
        {
            fixture.Patch(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.IsVisible)),
                prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(FixtureArcVisibility))));
            using var rows = new StreamWriter(Path.Combine(directory, "harmony-tongue-on-eat-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (var (route, actor, faces, visible, eat) in new[] {
                ("player", player, 1, true, true), ("witness-no-face", witness, 0, true, true),
                ("witness-two-faces", witness, 2, true, true), ("witness-hidden", witness, 2, false, true),
                ("unrelated", player, 2, true, false),
            })
            {
                actor.Render.Visible = visible;
                var body = actor.AddPart(new Body { ParentObject = actor }, DoRegistration: false);
                body._Body = new BodyPart(body) { Name = "body", Type = "Body", IgnorePosition = true,
                    Parts = Enumerable.Range(0, faces).Select(index => new BodyPart(body) {
                        Name = faces == 1 ? "face" : index == 0 ? "left face" : "right face", Type = "Face", VariantType = "Face",
                    }).ToList() };
                int runs = route == "witness-two-faces" ? 16 : 1;
                var parts = new HashSet<string>();
                for (int seed = 0; seed < runs; seed++)
                {
                    const string slot = "=bodypart:Face=";
                    (Stat.Rnd, Genkit.Calc.R) = (new Random(seed), new Random(seed));
                    string stock = visible && eat ? GameText.VariableReplace(source, actor) : null;
                    int expectedNext = Stat.Rnd.Next(), partNext = Genkit.Calc.R.Next();
                    (Stat.Rnd, Genkit.Calc.R) = (new Random(seed), new Random(seed));
                    string part = visible && eat ? GameText.VariableReplace(slot, actor) : null;
                    Check(Stat.Rnd.Next() == expectedNext && Genkit.Calc.R.Next() == partNext,
                        "The original body-part replacer and complete stock line used different random streams.");
                    string expected = stock;
                    if (chinese && stock != null)
                    {
                        string localizedPart = Markup.Strip(part) switch
                        {
                            "body" => "躯干", "face" => "面部", "left face" => "左侧面部", "right face" => "右侧面部",
                            _ => throw new InvalidOperationException("Unexpected original body slot: " + part),
                        };
                        expected = (actor == player ? "你" : witness.Render.DisplayName) + "的"
                            + part.Replace(Markup.Strip(part), localizedPart) + "长出了三条舌头！" + StatusMark;
                        parts.Add(localizedPart);
                    }
                    else if (part != null)
                        parts.Add(Markup.Strip(part));
                    (Stat.Rnd, Genkit.Calc.R) = (new Random(seed), new Random(seed));
                    stepOutput.Clear();
                    food.Message = "prior";
                    var action = Event.New(eat ? "OnEat" : "Other", "Eater", actor);
                    Check(food.FireEvent(action) && food.Message == (eat ? source : "prior")
                        && action.InterfaceExitRequested() == (eat && actor == player)
                        && stepOutput.Count == (expected == null ? 0 : 1) && stepOutput.SingleOrDefault().Message == expected
                        && Stat.Rnd.Next() == expectedNext && Genkit.Calc.R.Next() == partNext,
                        "The original eating log changed its body slot, visibility, exit or random stream: " + route + " / "
                            + stepOutput.SingleOrDefault().Message + " / expected " + expected);
                    rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { route, seed, part, text = expected, visible, eat,
                        exit = action.InterfaceExitRequested(), stored = food.Message, next = expectedNext, partNext }));
                }
                if (runs > 1)
                    Check(parts.Count == 2, "Both faces must occur in the original tongue output.");
                actor.RemovePart(body);
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            (Stat.Rnd, Genkit.Calc.R) = priorRandom;
            stepOutput.Clear();
        }
        Console.WriteLine("Tongue on eat: original stored template, native colored body slot and random selection, visibility and exit.");
    }

    private static int liquidActionContact;

    private static bool CaptureStockPourContact(GameObject obj, bool Initial, bool Prone, bool Poured, GameObject PouredBy,
        bool FromCell, int ContactVolume, ref int __result)
    {
        Check(Initial && !Prone && Poured && obj == PouredBy && !FromCell && ContactVolume > 0,
            "The original douse changed its contact source or amount.");
        liquidActionContact = ContactVolume;
        __result = ContactVolume;
        return false;
    }

    private static void VerifyStockLiquidActions(bool chinese, GameObject player, Stomach stomach, Func<string, GameObject> make,
        StringMap<BaseLiquid> liquids, string directory)
    {
        string name = chinese ? "{{Y|旅者}}" : "{{Y|Guide}}";
        var npc = make(name);
        npc.SetIntProperty("ProperNoun", 1);
        var npcStomach = npc.AddPart(new Stomach { ParentObject = npc }, DoRegistration: false);
        foreach (var (actor, part) in new[] { (player, stomach), (npc, npcStomach) })
        {
            actor.RegisterEvent(part, PooledEvent<CanDrinkEvent>.ID);
            actor.RegisterPartEvent(part, "AddWater");
        }
        var water = liquids["water"];
        var hydration = new WaterHydration { Liquid = water };
        water.Parts.Add(hydration);
        var flavor = new MessageOnDrink { Liquid = liquids["blood"], Message = "It has a metallic taste." };
        liquids["blood"].Parts.Add(flavor);
        var stop = new StockDrinkFixturePart { Liquid = liquids["oil"], Reject = true };
        liquids["oil"].Parts.Add(stop);
        var meal = new StockDrinkFixturePart { Liquid = liquids["slime"] };
        liquids["slime"].Parts.Add(meal);
        string taste = chinese ? "尝起来有一股金属味。" + StatusMark : flavor.Message;
        string fresh = chinese ? "啊，清爽！" + StatusMark : hydration.FreshMessage;
        var fixture = new Harmony("hallelujahjeff.qud.zh.stock-liquid-actions.fixture");
        void Prefix(MethodBase method, string patch) => fixture.Patch(method,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), patch)));
        LiquidVolume Vessel(params string[] contents)
        {
            var obj = make(chinese ? "水囊" : "waterskin");
            var volume = new LiquidVolume { ParentObject = obj, Primary = contents[0], MaxVolume = 15, Volume = 4 };
            foreach (string id in contents)
                volume.ComponentLiquids[id] = 1000 / contents.Length;
            obj.LiquidVolume = volume;
            return volume;
        }
        try
        {
            Prefix(AccessTools.DeclaredMethod(typeof(LiquidVolume), nameof(LiquidVolume.ProcessContact)), nameof(CaptureStockPourContact));
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.IsVisible)), nameof(FixtureArcVisibility));
            using var rows = new StreamWriter(Path.Combine(directory, "harmony-stock-liquid-actions-" + (chinese ? "zh" : "en") + ".jsonl"));
            void Record(string route, string text, string channel, bool result, bool exit, int amount, int water = 0, int hunger = 0, int calls = 0)
                => rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { route, text, channel, result, exit, amount, water, hunger, calls }));
            (bool Ok, bool Exit, string Text, string Channel) Drink(GameObject actor, LiquidVolume volume)
            {
                stepOutput.Clear();
                waterAndCleaningOutput.Clear();
                var action = new InventoryActionEvent { Actor = actor, Item = volume.ParentObject, Command = "Drink" };
                bool result = volume.HandleEvent(action);
                Check(stepOutput.Count + waterAndCleaningOutput.Count <= 1 && stepOutput.All(row => row.Channel != "popup" || row.Flag),
                    "The drink produced extra notices or lost its block log flag.");
                if (waterAndCleaningOutput.Count == 1)
                    return (result, action.InterfaceExitRequested(), waterAndCleaningOutput.Single().Text, "log");
                return (result, action.InterfaceExitRequested(), stepOutput.SingleOrDefault().Message, stepOutput.SingleOrDefault().Channel);
            }
            foreach (bool showTaste in new[] { false, true })
            {
                var volume = showTaste ? Vessel("blood", "oil", "slime") : Vessel("oil", "slime");
                stomach.Water = 5000;
                stomach.HungerLevel = 1;
                int priorStops = stop.Calls;
                var (ok, exit, text, channel) = Drink(player, volume);
                Check(!ok && exit && text == (showTaste ? taste : null) && channel == (showTaste ? "popup" : null)
                    && volume.Volume == 4 && stomach.Water == 5000 && stomach.HungerLevel == 1 && stop.Calls == priorStops + 1 && meal.Calls == 0,
                    "The first rejected component changed order, accumulated output, interface or volume: " + text);
                Record(showTaste ? "early-text" : "early-empty", text, channel, ok, exit, volume.Volume, stomach.Water, stomach.HungerLevel, stop.Calls);
            }
            foreach (var (route, actor, belly, types) in new[] {
                ("water", player, stomach, new[] { "water" }), ("hunger", player, stomach, new[] { "slime" }),
                ("both", player, stomach, new[] { "water", "slime" }), ("npc", npc, npcStomach, new[] { "water", "slime" }),
                ("unchanged", player, stomach, new[] { "blood" }),
            })
            {
                var volume = Vessel(types);
                belly.Water = 5000;
                belly.HungerLevel = 1;
                int priorMeals = meal.Calls;
                var (ok, exit, text, channel) = Drink(actor, volume);
                var updates = new List<string>();
                if (route is "water" or "both" or "npc")
                    updates.Add(belly.WaterStatus());
                if (route is "hunger" or "both" or "npc")
                    updates.Add(belly.FoodStatus());
                string status = chinese ? "你现在的状态：" + string.Join("、", updates) + "。"
                    : "You are now " + string.Join(" and ", updates) + ".";
                string expected = route switch { "water" => fresh + " " + status, "unchanged" => taste, "npc" => null, _ => status };
                Check(ok && exit && volume.Volume == 3 && text == expected && channel == (expected == null ? null : "popup")
                    && belly.Water == (types.Contains("water") ? 5000 + 10000 / types.Length : 5000)
                    && belly.HungerLevel == (types.Contains("slime") ? 0 : 1) && meal.Calls - priorMeals == (types.Contains("slime") ? 1 : 0),
                    "The original drinking result changed its status order, state or popup: " + route + " / " + text + " expected " + expected);
                Record(route, text, channel, ok, exit, volume.Volume, belly.Water, belly.HungerLevel, meal.Calls);
            }
            var bubbly = Vessel("water");
            bubbly.ParentObject.Flags |= 8;
            var fizz = Drink(player, bubbly);
            Check(!fizz.Ok && !fizz.Exit && bubbly.Volume == 0 && fizz.Channel == "log"
                && (chinese ? !string.IsNullOrEmpty(fizz.Text) && !fizz.Text.Contains("fizzy") : fizz.Text == "It's fizzy."),
                "The original temporary liquid lost its short notice or emptying route: " + fizz.Text);
            Record("fizz", fizz.Text, fizz.Channel, fizz.Ok, fizz.Exit, bubbly.Volume);

            var amphibious = player.AddPart(new XRL.World.Parts.Mutation.Amphibious { ParentObject = player }, DoRegistration: false);
            try
            {
                stomach.Water = 5000;
                var volume = Vessel("water");
                var drinking = Drink(player, volume);
                string action = chinese ? "你把水浇在自己身上！" + StatusMark : GameText.VariableReplace(hydration.AmphibiousMessage, player);
                Check(drinking.Ok && drinking.Exit && volume.Volume == 3 && stomach.Water == 6000
                    && drinking.Text.StartsWith(action + " " + fresh + " ", StringComparison.Ordinal)
                    && drinking.Text.Contains(stomach.WaterStatus()), "Constructor water notices lost the original order, hydration or reflexive: " + drinking.Text);
                Record("amphibious", drinking.Text, drinking.Channel, drinking.Ok, drinking.Exit, volume.Volume, stomach.Water);
            }
            finally { player.RemovePart(amphibious); }

            foreach (int amount in new[] { 1, 3 })
            foreach (var (kind, actor, visible) in new[] { ("self", player, true), ("seen", npc, true), ("hidden", npc, false) })
            {
                actor.Render.Visible = visible;
                var volume = Vessel("water");
                lastPopup = null;
                stepOutput.Clear();
                waterAndCleaningOutput.Clear();
                liquidActionContact = 0;
                bool exit = false;
                bool result = volume.Pour(ref exit, actor, Forced: true, Douse: true, PourAmount: amount);
                int logs = stepOutput.Count + waterAndCleaningOutput.Count;
                string text = kind == "self" ? lastPopup : waterAndCleaningOutput.SingleOrDefault().Text ?? stepOutput.SingleOrDefault().Message;
                Check(result && !exit && liquidActionContact == amount
                    && (kind == "self" ? logs == 0 && lastPopupLogged : lastPopup == null && logs == (visible ? 1 : 0))
                    && (visible ? !string.IsNullOrEmpty(text) && text.Contains(chinese ? "{{B|淡水}}" : "{{B|water}}") : text == null),
                    "The original self or observer douse changed visibility, amount, color or channel: " + kind + " / " + text);
                if (visible)
                {
                    string expected = chinese ? amount + " 特拉姆{{B|淡水}}" + (kind == "self" ? "泼了你一身！" : "全泼在了" + name + "身上！")
                        : amount + (amount == 1 ? " dram" : " drams") + " of {{B|water}} pours out all over " + (kind == "self" ? "you" : actor.t()) + "!";
                    Check(text == expected, "Native douse produced the wrong name, number or pronoun: " + text + " expected " + expected);
                }
                Record("pour-" + kind + "-" + amount, text, kind == "self" ? "popup" : logs == 1 ? "log" : null, result, exit, amount);
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            liquidActionContact = 0;
            stepOutput.Clear();
        }
        Console.WriteLine("Stock liquid actions: original block outputs, stopping and temporary liquids, both constructor phrases, and visible or silent dousing.");
    }

    private static void VerifyThirstNotices(bool chinese, XRLGame game, GameObject player, Stomach stomach,
        Func<string, GameObject> make, Action<MethodBase, string> hook, string directory)
    {
        var previous = Options.AutoSip;
        using var output = new StreamWriter(Path.Combine(directory, "harmony-thirst-notices-" + (chinese ? "zh" : "en") + ".jsonl"));
        var action = AccessTools.DeclaredMethod(typeof(Stomach), nameof(Stomach.HandleEvent), new[] { typeof(BeginTakeActionEvent) });
        var question = PatchProcessor.GetOriginalInstructions(action).Select(op => op.operand).OfType<MethodInfo>()
            .Distinct().Single(method => method.DeclaringType == typeof(Popup) && method.Name == nameof(Popup.ShowYesNo));
        hook(question, nameof(AcceptThirstTravelStop));
        hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.IsVisible), Type.EmptyTypes), nameof(FixtureArcVisibility));

        Statistic StatValue(GameObject owner, string name, int points) =>
            new Statistic(new StatisticBlueprint { Name = name, Minimum = 0 }) { Owner = owner, _Value = points };
        player.Statistics["Hitpoints"] = StatValue(player, "Hitpoints", 100);
        player.Statistics["Toughness"] = StatValue(player, "Toughness", 1);
        player.Statistics["Willpower"] = StatValue(player, "Willpower", 16);
        try
        {
            Options.AutoSip = false;
            foreach (bool amphibious in new[] { false, true })
            {
                var trait = amphibious ? player.AddPart(new XRL.World.Parts.Mutation.Amphibious { ParentObject = player },
                    DoRegistration: false) : null;
                foreach (string mode in new[] { "local", "travel", "suppressed", "hydrated" })
                {
                    lastPopup = null;
                    stomach.Water = mode == "hydrated" ? 38000 : 0;
                    stomach.RegenCounter = mode == "hydrated" ? 0 : 150;
                    stomach.HitCounter = 0;
                    var hp = player.GetStat("Hitpoints");
                    hp.Penalty = 0;
                    player.Physics.LastDeathReason = null;
                    player.Physics.LastDamagedByType = null;
                    game.DeathReason = game.DeathCategory = null;
                    var input = new BeginTakeActionEvent { Object = player, Traveling = mode is "travel" or "suppressed",
                        TravelMessagesSuppressed = mode == "suppressed" };
                    bool result = stomach.HandleEvent(input);
                    bool harm = mode is "local" or "suppressed";
                    string warning = amphibious ? (chinese ? "你正在脱水！" : "You are drying out!")
                        : (chinese ? "你快要渴死了！" : "You are dying of thirst!");
                    string expected = mode == "local" ? warning : mode == "travel"
                        ? warning + (chinese ? "你想停止旅行吗？" : " Do you want to stop travelling?") : null;
                    Check(lastPopup == expected && result == (mode != "travel") && hp.Penalty == (harm ? 2 : 0)
                        && input.TravelMessagesSuppressed == (mode is "travel" or "suppressed")
                        && game.DeathCategory == (harm ? "thirst" : null) && player.Physics.LastDamagedByType == (harm ? "Dessicated" : null)
                        && player.Physics.LastDeathReason == (harm ? chinese ? "你渴死了。" : "You died of thirst." : null)
                        && game.DeathReason == player.Physics.LastDeathReason,
                        $"The original thirst warning changed its cancellation, health or cause: {mode}/{amphibious}/{lastPopup}");
                    output.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { route = mode, amphibious, message = lastPopup, result,
                        penalty = hp.Penalty, category = game.DeathCategory, reason = game.DeathReason, water = stomach.Water,
                        suppressed = input.TravelMessagesSuppressed, notified = 0L }));
                }
                if (trait != null)
                    player.RemovePart(trait);
            }

            foreach (bool amphibious in new[] { false, true })
            {
                var companion = make(chinese ? "{{Y|绒尾}}" : "{{Y|Fuzz Tail}}");
                companion.Brain = new Brain { ParentObject = companion };
                ((GameObjectReference)AccessTools.Field(typeof(Brain), "LeaderReference").GetValue(companion.Brain)).Object = player;
                var thirsty = companion.AddPart(new Stomach { ParentObject = companion, Water = 0 }, DoRegistration: false);
                if (amphibious)
                    companion.AddPart(new XRL.World.Parts.Mutation.Amphibious { ParentObject = companion }, DoRegistration: false);
                foreach (bool popup in new[] { false, true })
                {
                    waterAndCleaningOutput.Clear();
                    lastPopup = null;
                    game.Turns += 100;
                    companion.Render.Visible = false;
                    thirsty.CheckCompanionThirstNotify(popup);
                    Check(lastPopup == null && waterAndCleaningOutput.Count == 0
                        && companion.GetLongProperty("LastCompanionThirstNotify") < game.Turns,
                        "An unseen companion emitted or recorded the thirst warning.");
                    companion.Render.Visible = true;
                    thirsty.CheckCompanionThirstNotify(popup);
                    string message = popup ? lastPopup : waterAndCleaningOutput.Single().Text;
                    long notified = companion.GetLongProperty("LastCompanionThirstNotify");
                    Check(notified == game.Turns && message.StartsWith("{{R|") && message.EndsWith("}}")
                        && message.Contains(chinese ? "绒尾" : "Fuzz Tail")
                        && message.Contains(amphibious ? chinese ? "浇水" : "douse" : chinese ? "喝水" : "to drink")
                        && (popup ? waterAndCleaningOutput.Count == 0 : lastPopup == null),
                        "The original companion warning changed its name, care action, red color, channel or timing: " + message);
                    lastPopup = null;
                    waterAndCleaningOutput.Clear();
                    thirsty.CheckCompanionThirstNotify(popup);
                    Check(lastPopup == null && waterAndCleaningOutput.Count == 0, "The same companion warning repeated on the same turn.");
                    output.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { route = popup ? "companion-popup" : "companion-log",
                        amphibious, message, result = true, penalty = 0, category = (string)null, reason = (string)null,
                        water = thirsty.Water, suppressed = false, notified }));
                }
            }
        }
        finally
        {
            Options.AutoSip = previous;
        }
        Console.WriteLine("Thirst: actual local and travel warnings, original health and death state, and red companion notices.");
    }

    private static void VerifyLiquidEffectPanels(bool chinese, GameObject owner, LiquidVolume water, LiquidVolume blood, LiquidVolume mixed, string directory)
    {
        const string mark = "〔第2轮〕";
        string Text(string zh, string en) => chinese ? zh + mark : en;
        void Use(params Effect[] effects)
        {
            owner.Effects.Clear();
            foreach (var effect in effects)
            {
                effect.Object = owner;
                owner.Effects.Add(effect);
            }
        }
        var threeLiquids = new LiquidVolume(new Dictionary<string, int> { ["blood"] = 7, ["water"] = 3, ["salt"] = 2 });
        string ExpectedMixture(LiquidVolume liquid)
        {
            if (liquid == null || liquid.ComponentLiquids.Count == 0)
                return "";
            if (liquid.ComponentLiquids.Count == 1)
                return NativeParameterReplacers.StripRoundMarks(liquid.GetLiquidName());
            var keys = liquid.GetSortedComponentLiquidKeys();
            string adjectives = string.Join("、", keys.Skip(1).Select(id => LiquidVolume.Liquids[id].GetAdjective(liquid))
                .Where(word => !string.IsNullOrEmpty(word)));
            return NativeParameterReplacers.StripRoundMarks(adjectives + LiquidVolume.Liquids[keys[0]].GetName(liquid));
        }
        foreach (var liquid in new[] { null, new LiquidVolume(), water, mixed, threeLiquids })
        {
            var effect = new LiquidCovered { Liquid = liquid };
            Use(effect);
            string expectedName = Text("浑身沾有液体", "covered in liquid");
            string local = liquid == null || liquid.ComponentLiquids.Count == 0 ? "浑身沾有液体。"
                : "浑身沾有" + liquid.Volume + "特拉姆" + ExpectedMixture(liquid) + "。";
            var panel = ReadStockEffectPanel(owner, effect);
            Check(panel.Name == expectedName && panel.Details == Text(local, effect.GetDetails()) && panel.Book.Contains(panel.Details),
                "Wrong original liquid covering amount or name: " + panel);
            Check(panel.Book.Contains(liquid == null ? expectedName : effect.GetDescription()),
                "The liquid covering status book changed its original name route.");
            Check(effect.Liquid == liquid, "Liquid effect presentation changed its identity.");
        }
        Console.WriteLine("Liquid covering details: unknown, single and three-liquid displays preserve the original volume and name order.");

        using var receipt = new StreamWriter(Path.Combine(directory, "harmony-stain-headline-" + (chinese ? "zh" : "en") + ".jsonl"));
        foreach (var liquid in new[] { null, new LiquidVolume(), blood, mixed, threeLiquids })
        {
            var effect = new LiquidStained { Liquid = liquid };
            Use(effect);
            string original = effect.GetDescription();
            string rawDetails = effect.GetDetails();
            string details = liquid == null || liquid.ComponentLiquids.Count == 0 ? "被液体染污。"
                : "沾染了" + ExpectedMixture(liquid) + "。";
            string title;
            if (liquid == null)
                title = chinese ? "沾有液渍" : original;
            else if (liquid.ComponentLiquids.Count == 0)
                title = Text("污渍".Color(liquid.StainedColor), original);
            else
            {
                string name = liquid.RequirePrimaryLiquid().GetStainedName(liquid);
                if (liquid.Secondary != null)
                    name += "和" + liquid.RequireSecondaryLiquid().GetStainedName(liquid);
                title = Text(("沾有" + name + "污渍").Color(liquid.StainedColor), original);
            }
            var panel = ReadStockEffectPanel(owner, effect);
            Check(panel.Details == Text(details, rawDetails) && panel.Book.Contains(title) && panel.Book.Contains(panel.Details)
                && effect.GetDescription() == original && effect.GetDetails() == rawDetails && effect.Liquid == liquid,
                "Wrong liquid stain, color, sorted mixture or native residue: " + panel);
            if (liquid == null)
                receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { original, title, book = panel.Book }));
        }
        var stained = new LiquidStained { Liquid = blood };
        var covered = new LiquidCovered { Liquid = mixed };
        Use(stained, covered);
        var hidden = ReadStockEffectPanel(owner, stained);
        Check(stained.GetDescription() == null && hidden.Details == null
            && !hidden.Book.Contains(chinese ? "沾染了" : "Stained by"), "A covered liquid stain leaked through the original status visibility.");
        owner.Effects.Clear();
        System.Console.WriteLine("Liquid effect panels: unknown, single and mixed volumes, original stain color and concealment passed.");
        System.Console.WriteLine("Liquid stain details: unknown, single and three-liquid forms, native color, source and covering visibility.");
    }

    private static void VerifyLiquidDrinking(bool chinese, GameObject drinker, LiquidVolume pure, LiquidVolume mixed)
    {
        mixed.ComponentLiquids["blood"] = 200;
        using var message = TextBuilder.Get();
        var drink = new BaseLiquidPart.DrankEvent { Volume = mixed, Amount = 1, Message = message };
        var brine = new BrainBrineOnDrink();
        Stat.Rnd = new Random(314159);
        Check(brine.Drank(ref drink) && message.Length == 0 && Stat.Rnd.Next() == new Random(314159).Next(),
            "Mixed brain brine entered its pure-only message or duration draw.");
        drink.Volume = pure;
        var expectedRandom = new Random(314159);
        expectedRandom.Next(20, 31);
        Stat.Rnd = new Random(314159);
        Check(brine.Drank(ref drink) && message.ToString() == (chinese ? "尝起来很咸。你的脑子开始发晕。" + StatusMark
            : "It tastes salty. Your mind starts to swim.") && Stat.Rnd.Next() == expectedRandom.Next(),
            "Pure brain brine changed its message or duration draw: " + message);

        var slag = new SunSlagOnDrink();
        drink.Target = drinker;
        message.Clear();
        Check(slag.Drank(ref drink) && message.ToString() == (chinese ? "强光灼得你满口生疼。" + StatusMark : slag.NoStatMessage),
            "Sun slag without a speed statistic emitted the wrong notice.");
        var speed = new Statistic(new StatisticBlueprint { Name = "Speed", Minimum = 0 }) { _Value = 100, Owner = drinker };
        drinker.Statistics["Speed"] = speed;
        foreach (int boost in new[] { 1, 12 })
        {
            if (chinese && boost > 1)
                slag.BoostedMessage = "耀眼的光灼烧着你的嘴，也让你精神振奋。\n\n你的迅捷永久提高 {{rules|=boost=}}。";
            int before = speed.BaseValue;
            slag.Boost = boost;
            message.Clear();
            Check(slag.Drank(ref drink) && speed.BaseValue == before + boost && message.ToString() == (chinese
                ? $"强光灼得你满口生疼，也让你精神振奋。\n\n你的迅捷永久提高了 {{{{rules|{boost}}}}} 点。{StatusMark}"
                : slag.BoostedMessage.Replace("=boost=", boost.ToString())), "Sun slag changed the speed bonus or displayed amount.");
        }
        drinker.SetIntProperty(slag.DramsDrankCounterProperty, slag.MaxDramsDrink);
        int capped = speed.BaseValue;
        message.Clear();
        Check(slag.Drank(ref drink) && speed.BaseValue == capped && message.ToString() == (chinese
            ? "强光灼得你满口生疼，却没法让你再振奋半分。" + StatusMark : slag.TooMuchMessage), "Capped Sun Slag changed speed or output.");

        string accomplishment = slag.BuildMessage(slag.AccomplishmentText, ref drink).ToString();
        Check(accomplishment == (chinese ? "你饮下了钯礁的明亮乳脂，变得迅捷。" + StatusMark : slag.AccomplishmentText),
            "Drinking changed the accomplishment display.");
        var target = AccessTools.Field(typeof(ReplaceBuilder), "Target");
        var mural = slag.BuildMessage(slag.MuralText, ref drink).ForceThirdPerson();
        var gospel = slag.BuildMessage(slag.GospelText, ref drink).ForceThirdPerson();
        try
        {
            string muralTemplate = target.GetValue(mural).ToString();
            string gospelTemplate = target.GetValue(gospel).ToString();
            Check(chinese ? muralTemplate.StartsWith("看哪，=player.name=剖开列邦的骨骼") && muralTemplate.EndsWith(StatusMark)
                && gospelTemplate.Contains("=terrain.t|reviewZhReference=") && gospelTemplate.Contains("=landmark.nearest=")
                && gospelTemplate.Contains("=player.name=") && gospelTemplate.EndsWith("无人能追上。" + StatusMark)
                : muralTemplate == slag.MuralText && gospelTemplate == slag.GospelText,
                "The stock mural or gospel builder lost its later substitutions: " + gospelTemplate);
        }
        finally
        {
            ReplaceBuilder.Return(mural);
            ReplaceBuilder.Return(gospel);
        }
        Console.WriteLine("Sun slag chronicle archive: actual drink argument builder retains deferred terrain, player and landmark.");
    }

    private static bool FixtureDrinkEffect(Effect E, ref bool __result)
    {
        drinkEffects.Add(E.GetType().Name);
        __result = acceptDrinkEffect;
        return false;
    }

    private static bool FixtureDrinkClone(ref bool __result)
    {
        __result = acceptDrinkEffect;
        return false;
    }

    private static bool VerifyDrinkHydration(Event E, ref bool __result)
    {
        if (E.ID is not ("AddWater" or "AddFood"))
            return true;
        drinkEffects.Add(E.ID + (E.ID == "AddWater" ? ":" + E.GetIntParameter("Amount") : ""));
        __result = true;
        return false;
    }

    private static void VerifyDrinkMessages(bool chinese, string stock, string workshop, GameObject actor, GameObject npc, GameObject container)
    {
        var harmony = new Harmony("hallelujahjeff.qud.zh.drink-text.fixture");
        void Hook(Type owner, string method, string patch, params Type[] parameterTypes)
            => harmony.Patch(AccessTools.Method(owner, method, parameterTypes),
                prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), patch)));
        XElement Read(string path) => XElement.Load(Path.Combine(path, "Liquids.xml"));
        var original = Read(stock);
        var overlay = Read(workshop);
        XElement Find(XElement root, string name, string part) => root.Elements()
            .Single(node => (string)node.Attribute("Name") == name).Elements("part")
            .Single(node => (string)node.Attribute("Name") == part);
        string Field(XElement part, string name) => (string)part.Attribute(name)
            ?? part.Elements().FirstOrDefault(node => node.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value;
        (BaseLiquid Liquid, LiquidVolume Volume) Setup(string name, BaseLiquidPart part, string liquidId = null)
        {
            string slug = liquidId ?? (string)original.Elements().Single(node => (string)node.Attribute("Name") == name).Element("slug")
                ?? name.ToLowerInvariant();
            var blueprint = Blank<LiquidBlueprint>();
            blueprint.Temperature = 100;
            var liquid = new BaseLiquid { ID = slug, Blueprint = blueprint };
            part.Liquid = liquid;
            liquid.Parts.Add(part);
            return (liquid, new LiquidVolume { Primary = slug, Volume = 12, ParentObject = container,
                ComponentLiquids = { [slug] = 1000 } });
        }
        var stomach = actor.AddPart(new Stomach { ParentObject = actor }, DoRegistration: false);
        var npcStomach = npc.AddPart(new Stomach { ParentObject = npc }, DoRegistration: false);
        using var message = TextBuilder.Get();
        try
        {
            Hook(typeof(GameObject), nameof(GameObject.ApplyEffect), nameof(FixtureDrinkEffect), typeof(Effect), typeof(GameObject));
            Hook(typeof(Cloning), nameof(Cloning.CanBeCloned), nameof(FixtureDrinkClone), typeof(GameObject), typeof(GameObject), typeof(string), typeof(bool));
            Hook(typeof(GameObject), nameof(GameObject.FireEvent), nameof(VerifyDrinkHydration), typeof(Event));
            drinkEffects = new List<string>();
            acceptDrinkEffect = true;
            foreach (var (name, type, translated) in new[] {
                ("Acid", "MessageOnDrink", "{{G|烧得好疼！}}"), ("Asphalt", "MessageOnDrink", "{{K|烧得好疼！}}"),
                ("Lava", "MessageOnDrink", "{{lava|烧得好疼！}}"), ("Algae", "SnackOnDrink", "盐水刺得你满口生疼，呼吸里满是湖面的气息。"),
                ("Blood", "MessageOnDrink", "尝起来有一股金属味。"), ("Cider", "DrankWine", "喝起来辛香可口。"),
                ("Convalessence", "MessageOnDrink", "喝起来直冒泡！"), ("Gel", "MessageOnDrink", "非常油腻。"),
                ("GreenGoo", "MessageOnDrink", "真难喝！"), ("GreenGoo", "PoisonOnDrink", "你感到毒素在血管中奔流！"),
                ("Honey", "SnackOnDrink", "美味！"), ("Ink", "MessageOnDrink", "墨水味很重。"),
                ("Oil", "MessageOnDrink", "{{K|恶心！}}"), ("Ooze", "MessageOnDrink", "恶心透顶！"),
                ("Ooze", "DiseaseOnDrink", "你觉得不适！"), ("PrimordialSoup", "HydrateOnDrink", "你感觉汤在胃里晃荡。"),
                ("Putrescence", "VomitOnDrink", "一股令人作呕的味道！"), ("Salt", "SaltOnDrink", "呸，好咸！"),
                ("Sap", "SnackOnDrink", "尝起来甜甜的。"), ("Slime", "ConfuseOnDrink", "滑腻得恶心！"),
                ("Sludge", "MessageOnDrink", "太可怕了！"), ("Sludge", "PoisonOnDrink", "你觉得不适！"),
                ("Wax", "TemperatureChangeOnDrink", "又烫又恶心。"), ("Wine", "HydrateOnDrink", "酒一下肚，你就浑身发热！"),
            })
            {
                string originalText = Field(Find(original, name, type), "Message");
                foreach (bool workshopText in chinese ? new[] { false, true } : new[] { false })
                {
                    string raw = workshopText ? Field(Find(overlay, name, type), "Message") : originalText;
                    var part = (MessageOnDrink)Activator.CreateInstance(typeof(MessageOnDrink).Assembly.GetType("XRL.Liquids.Parts." + type, true));
                    part.Message = raw;
                    var (liquid, volume) = Setup(name, part);
                    var target = type == nameof(DrankWine) ? npc : actor;
                    target.RemoveIntProperty("ConfuseOnEatAmountWine");
                    drinkEffects.Clear();
                    message.Clear();
                    bool exit = false;
                    string expected = workshopText && name == "Putrescence" ? "真难喝！" : translated;
                    Check(liquid.Drank(volume, 1, target, message, ref exit) && part.Message == raw
                        && message.ToString() == (chinese ? expected + StatusMark : originalText)
                        && exit == (type is nameof(PoisonOnDrink) or nameof(ConfuseOnDrink)),
                        "Wrong drink output, condition or field for " + name + "/" + type + ": " + message);
                }
            }

            var blood = Setup("Blood", new MessageOnDrink { Message = "It has a metallic taste." });
            var ooze = Setup("Ooze", new MessageOnDrink { Message = "You feel sick!" });
            var sludge = Setup("Sludge", new MessageOnDrink { Message = "You feel sick!" });
            blood.Volume.ComponentLiquids[ooze.Liquid.ID] = 200;
            blood.Volume.ComponentLiquids[sludge.Liquid.ID] = 200;
            message.Clear();
            foreach (var liquid in new[] { blood.Liquid, ooze.Liquid, sludge.Liquid })
                Check(liquid.Drank(blood.Volume, 1, actor, message), "Mixed drink unexpectedly stopped.");
            string first = chinese ? "尝起来有一股金属味。" + StatusMark : "It has a metallic taste.";
            string second = chinese ? "你觉得不适！" + StatusMark : "You feel sick!";
            Check(message.ToString() == first + " " + second, "Mixture changed message order or duplicate suppression: " + message);

            var custom = Setup("Water", new MessageOnDrink { Message = "Custom taste: =amount=." });
            message.Clear();
            Check(custom.Liquid.Drank(custom.Volume, 2, actor, message) && message.ToString() == "Custom taste: 2.",
                "A custom liquid lost its template or fallback.");

            var clone = Setup("CloningDraught", new CloningBehaviors());
            string cloneText = chinese ? "你心里涌起一股矛盾又不安的感觉。" + StatusMark : "You feel unsettlingly ambivalent.";
            foreach (bool pure in new[] { false, true })
            {
                clone.Volume.ComponentLiquids.Clear();
                clone.Volume.ComponentLiquids[clone.Liquid.ID] = 1000;
                if (!pure)
                    clone.Volume.ComponentLiquids["blood"] = 200;
                foreach (bool accepted in new[] { false, true })
                {
                    acceptDrinkEffect = accepted;
                    drinkEffects.Clear();
                    message.Clear();
                    Check(clone.Liquid.Drank(clone.Volume, 1, actor, message)
                        && message.ToString() == (accepted ? cloneText : "") && drinkEffects.Count == (accepted && pure ? 1 : 0),
                        "Cloning draught changed the original permission or pure-only effect: " + message);
                }
            }

            var hydration = new WaterHydration();
            var water = Setup("Water", hydration, "water");
            var stockSalt = Find(original, "Salt", nameof(AltAdjectiveWhenPurityBelow));
            var adjective = new AltAdjectiveWhenPurityBelow
            {
                Alt = Field(stockSalt, nameof(AltAdjectiveWhenPurityBelow.Alt)),
                Purity = int.Parse(Field(stockSalt, nameof(AltAdjectiveWhenPurityBelow.Purity))),
            };
            var salt = Setup("Salt", adjective, "salt");
            salt.Liquid.Blueprint.Adjective = "{{y|salty}}";
            string stockAlt = adjective.Alt;
            foreach (int purity in new[] { adjective.Purity - 1, adjective.Purity, adjective.Purity + 1 })
            {
                salt.Volume.ComponentLiquids["salt"] = purity;
                string expected = purity >= adjective.Purity ? "{{y|salty}}" : chinese ? "{{w|微咸的}}" : stockAlt;
                Check(salt.Liquid.GetAdjective(salt.Volume) == expected && adjective.Alt == stockAlt,
                    "Wrong stock salt adjective at purity " + purity + ": " + salt.Liquid.GetAdjective(salt.Volume));
            }
            salt.Volume.ComponentLiquids["salt"] = 10;
            adjective.Alt = "custom briny";
            Check(salt.Liquid.GetAdjective(salt.Volume) == "custom briny" && salt.Liquid.GetAdjective(null) == "{{y|salty}}",
                "A custom or absent salt adjective lost its original fallback.");
            water.Volume.ComponentLiquids["salt"] = 200;
            message.Clear();
            drinkEffects.Clear();
            Check(water.Liquid.Drank(water.Volume, 1, actor, message) && message.Length == 0
                && drinkEffects.SequenceEqual(new[] { "AddWater:10000" }), "Mixed water changed the hydration request or emitted the fresh-water line.");
            water.Volume.ComponentLiquids.Remove("salt");
            var amphibious = actor.AddPart(new XRL.World.Parts.Mutation.Amphibious { ParentObject = actor }, DoRegistration: false);
            try
            {
                message.Clear();
                string fallback = GameText.VariableReplace(hydration.AmphibiousMessage, actor) + " " + hydration.FreshMessage;
                Check(water.Liquid.Drank(water.Volume, 1, actor, message) && message.ToString() == (chinese
                    ? "你把水浇在自己身上！" + StatusMark + " 啊，清爽！" + StatusMark : fallback),
                    "Amphibious drinking lost its subject, reflexive, order or fresh-water message: " + message);
            }
            finally
            {
                actor.RemovePart(amphibious);
            }
            string npcName = npc.Render.DisplayName;
            var npcAmphibious = npc.AddPart(new XRL.World.Parts.Mutation.Amphibious { ParentObject = npc }, DoRegistration: false);
            try
            {
                npc.Render.DisplayName = chinese ? "{{G|两栖旅者}}〔本轮〕" : "traveler";
                npc.ResetNameCache();
                message.Clear();
                string fallback = GameText.VariableReplace(hydration.AmphibiousMessage, npc) + " " + hydration.FreshMessage;
                Check(water.Liquid.Drank(water.Volume, 1, npc, message) && message.ToString() == (chinese
                    ? "{{G|两栖旅者}}把水浇在自己身上！" + StatusMark + " 啊，清爽！" + StatusMark : fallback),
                    "Amphibious third-person drinking lost its color, name or reflexive: " + message);
            }
            finally
            {
                npc.Render.DisplayName = npcName;
                npc.ResetNameCache();
                npc.RemovePart(npcAmphibious);
            }
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
            drinkEffects = null;
            npc.RemovePart(npcStomach);
            actor.RemovePart(stomach);
        }
        Console.WriteLine("Drink messages: 24 original XML outputs, Workshop aliases, mixed order and deduplication, cloning and amphibious drinking.");
    }

    private static void VerifyLiquidContact(bool chinese, GameObject actor, LiquidVolume pool, BaseLiquid liquid)
    {
        var disease = new DiseaseOnGoingProne { Liquid = liquid };
        var poison = new PoisonOnGoingProne { Liquid = liquid };
        var rust = new RustOnGoingProne { Liquid = liquid };
        var contact = new BaseLiquidPart.ObjectGoingProneEvent { Actor = actor, Volume = pool, UsePopups = true };
        liquidSaveActor = actor;
        liquidSaveAttempts = 0;
        foreach (var (part, raw, translated) in new (BaseLiquidPart, string, string)[]
        {
            (disease, disease.Message, "一口腐臭的黑浆溅进你嘴里，你恶心得直干呕。"),
            (poison, poison.Message, "有毒的黏液刺得你双眼火辣辣地疼。"),
            (rust, rust.Message, "褐色淤泥溅进你嘴里，你被那股金属味呛得皱起了眉。"),
        })
        {
            lastThreat = null;
            pool.Volume = 100;
            Check(part.ObjectGoingProne(ref contact) && lastThreat == null, "Shallow liquid triggered a contact notice.");
            pool.Volume = 250;
            Check(part.ObjectGoingProne(ref contact) && lastThreat == (chinese ? translated + StatusMark : raw)
                && lastThreatOptions.UsePopup, "A stock liquid contact missed its text or popup flag: " + lastThreat);
        }
        Check(liquidSaveAttempts == 2 && !actor.HasEffect<Poisoned>(), "The liquid contact changed the saving throw count or status state.");
        liquidSaveActor = null;
    }

    private static bool CaptureFrozenLiquidRemoval(string Reason, ref bool __result)
    {
        frozenLiquidReason = Reason;
        __result = true;
        return false;
    }

    private static (string Reason, string ThirdPerson, bool Accidental) coolingDeath;

    private static bool CaptureCoolingDeath(string Reason, string ThirdPersonReason, bool Accidental, ref bool __result)
    {
        coolingDeath = (Reason, ThirdPersonReason, Accidental);
        __result = true;
        return false;
    }

    private static bool FixtureSolidFloor(ref bool __result)
    {
        __result = true;
        return false;
    }

    private static void VerifyLavaSludgeCooling(bool chinese, GameObject sludge)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.lava-sludge.cooling.fixture");
        void Prefix(MethodBase target, string method)
            => fixture.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), method)));
        Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.Die)), nameof(CaptureCoolingDeath));
        Prefix(AccessTools.Method(typeof(Cell), nameof(Cell.IsSolid), Type.EmptyTypes), nameof(FixtureSolidFloor));
        Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.IsVisible), Type.EmptyTypes), nameof(FixtureArcVisibility));
        var part = new LavaSludge { ParentObject = sludge };
        try
        {
            stepOutput.Clear();
            coolingDeath = default;
            sludge.Physics.Temperature = sludge.Physics.FlameTemperature;
            part.TurnTick(1, 1);
            Check(part.HandleEvent(new BeforeDieEvent { Reason = LavaSludge.DEATH_REASON })
                && coolingDeath.Reason == null && stepOutput.Count == 0, "The original hot or recursive cooling guard changed.");
            sludge.Physics.Temperature--;
            foreach (bool dying in new[] { false, true })
            foreach (bool visible in new[] { true, false })
            {
                sludge.Render.Visible = visible;
                stepOutput.Clear();
                coolingDeath = default;
                if (dying)
                    Check(!part.HandleEvent(new BeforeDieEvent { Reason = "Original reason." }), "The stock cooling override did not run.");
                else
                    part.TurnTick(1, 1);
                Check(coolingDeath == (LavaSludge.DEATH_REASON, sludge.It + LavaSludge.THIRD_PERSON_DEATH_REASON_SUFFIX, true)
                    && stepOutput.Count == (visible ? 1 : 0), "Cooling changed the original death request or visibility.");
                if (!visible)
                    continue;
                string message = stepOutput.Single().Message;
                Check(chinese ? message == "{{R|熔岩软泥怪}}冷却成了一块页岩。" + StatusMark
                    : ColorUtility.StripFormatting(message) == "The lava sludge cools into a block of shale.",
                    "Wrong stock lava sludge cooling notice: " + message);
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            stepOutput.Clear();
        }
        Console.WriteLine("Lava sludge: original turn and BeforeDie paths, visible log and raw death reason.");
    }

    private static void VerifyLiquidFreeze(bool chinese, string stock, string workshop, GameObject pool, StringMap<BaseLiquid> liquids)
    {
        XElement Read(string path) => XElement.Load(Path.Combine(path, "Liquids.xml"));
        var original = Read(stock);
        var overlay = Read(workshop);
        XElement Model(XElement root, string name) => root.Elements("liquid").Single(node => (string)node.Attribute("Name") == name);
        var harmony = new Harmony("hallelujahjeff.qud.zh.liquid-freeze.fixture");
        void Hook(MethodBase method, string name) => harmony.Patch(method,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), name)));
        pool.Physics._CurrentCell = null;
        try
        {
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Destroy)), nameof(CaptureFrozenLiquidRemoval));
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.IsVisible), Type.EmptyTypes), nameof(FixtureArcVisibility));
            foreach (var (liquidName, results) in new[] {
                ("Convalessence", new[] { ("CryoGas", 1, "sublimate", "sublimates", "升华") }),
                ("Lava", new[] { ("SmallBoulder", 1, "solidify", "solidifies", "凝固"),
                    ("MediumBoulder", 100, "solidify", "solidifies", "凝固"), ("Shale", 400, "solidify", "solidifies", "凝固") }),
                ("Salt", new[] { ("Halite", 500, "solidify", "solidifies", "凝固") }),
                ("Wax", new[] { ("Wax Nodule", 1, "congeal", "congeals", "凝结"), ("Wax Block", 500, "solidify", "solidifies", "凝固") }),
            })
            {
                var model = Model(original, liquidName);
                string slug = (string)model.Element("slug") ?? liquidName.ToLowerInvariant();
                bool known = liquids.TryGetValue(slug, out var previous);
                var blueprint = Blank<LiquidBlueprint>();
                try
                {
                    liquids[slug] = new BaseLiquid { ID = slug, Blueprint = blueprint };
                    foreach (bool workshopText in chinese ? new[] { false, true } : new[] { false })
                    {
                        blueprint.FreezeObjects = new StringMap<LiquidBlueprint.FreezeObjectBlueprint>();
                        foreach (XElement node in model.Elements("freezeObject"))
                        {
                            string product = (string)node.Attribute("Name");
                            string verb = workshopText ? (string)Model(overlay, liquidName).Elements("freezeObject")
                                .Single(row => (string)row.Attribute("Name") == product).Element("verb") : (string)node.Attribute("Verb");
                            blueprint.FreezeObjects[product] = new LiquidBlueprint.FreezeObjectBlueprint {
                                Name = product, Threshold = (int)node.Attribute("Threshold"), Verb = verb,
                            };
                        }
                        foreach (var (product, threshold, verb, english, localized) in results)
                        {
                            var volume = new LiquidVolume { ParentObject = pool, MaxVolume = -1, Volume = threshold,
                                Primary = slug, ComponentLiquids = { [slug] = 1000 } };
                            Check(volume.GetLiquidFreezeObject(out string action) == product && action == (workshopText ? localized : verb),
                                "The original freeze threshold or product changed for " + product + ": " + action);
                            foreach (bool visible in new[] { true, false })
                            {
                                pool.Render.Visible = visible;
                                frozenLiquidReason = null;
                                stepOutput.Clear();
                                Check(!volume.HandleEvent(new FrozeEvent()) && frozenLiquidReason == "You froze."
                                    && pool.Physics.LastDamagedByType == "Frozen" && pool.Physics.LastDamageAccidental
                                    && stepOutput.Count == (visible ? 1 : 0), "The original freeze path changed its death result or visibility for " + product
                                    + ": " + frozenLiquidReason + " / " + string.Join(", ", stepOutput));
                                if (visible)
                                {
                                    string log = stepOutput.Single().Message;
                                    Check(chinese ? log == "{{G|液滴}}" + localized + "了！" + StatusMark : log.Contains(english + "!") && !log.Contains(StatusMark),
                                        "Wrong localized freeze verb, color or markup: " + log);
                                }
                            }
                        }
                    }
                }
                finally
                {
                    if (known)
                        liquids[slug] = previous;
                    else
                        liquids.Remove(slug);
                }
            }
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
            frozenLiquidReason = null;
            stepOutput.Clear();
        }
        Console.WriteLine("Liquid freeze: seven original products and thresholds, original Die display, colors, visibility and death metadata.");
    }

    private static bool CaptureLiquidSlipMove(string Direction, bool Forced, ref bool __result)
    {
        Check(Forced && !string.IsNullOrEmpty(Direction), "The original slip did not request a forced move.");
        liquidMotion.Add("move");
        __result = true;
        return false;
    }

    private static bool CaptureLiquidSlipParticle(string Text)
    {
        liquidLogsAtParticle = stepOutput.Count;
        liquidMotion.Add("particle:" + Text);
        return false;
    }

    private static bool CaptureLiquidMovementContact(bool Initial, bool FromCell, ref int __result)
    {
        Check(Initial && FromCell, "The stock cell entry changed the liquid contact request.");
        liquidMotion.Add("contact");
        __result = 0;
        return false;
    }

    private static void VerifyLiquidFrenzy(bool chinese, GameObject source, GameObject pool)
    {
        var harmony = new Harmony("hallelujahjeff.qud.zh.liquid-frenzy.fixture");
        var apply = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.ApplyEffect), new[] { typeof(Effect), typeof(GameObject) });
        var visible = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.IsVisible), Type.EmptyTypes);
        var previous = source.Render.Visible;
        try
        {
            harmony.Patch(apply, prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(FixtureDrinkEffect))));
            harmony.Patch(visible, prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(FixtureArcVisibility))));
            var frenzy = new LiquidProximityFrenzies { ParentObject = source };
            string fallback = GameText.VariableReplace(frenzy.Message.Replace("=liquid=", chinese ? "血" : "blood"), source, pool);
            drinkEffects = new List<string>();
            foreach (var (accept, isVisible) in new[] { (false, true), (true, false), (true, true) })
            {
                acceptDrinkEffect = accept;
                source.Render.Visible = isVisible;
                stepOutput.Clear();
                drinkEffects.Clear();
                Check(frenzy.TriggerEffect(pool) == accept && drinkEffects.SequenceEqual(new[] { "Frenzied" })
                    && stepOutput.Count == (accept && isVisible ? 1 : 0), "The original proximity frenzy changed its effect or visibility.");
                if (accept && isVisible)
                    Check(stepOutput.Single().Message == (chinese ? "{{C|水囊}}在北边闻到血的气味，陷入了狂暴！" + StatusMark : fallback),
                        "The original frenzy display dropped its name, direction or liquid: " + stepOutput.Single().Message);
            }
            stepOutput.Clear();
            frenzy.Message = "Custom scent: =liquid=.";
            Check(frenzy.TriggerEffect(pool) && stepOutput.Single().Message == (chinese ? "Custom scent: 血." : "Custom scent: blood."),
                "A custom liquid frenzy lost its source output.");
        }
        finally
        {
            source.Render.Visible = previous;
            harmony.UnpatchAll(harmony.Id);
            drinkEffects = null;
            stepOutput.Clear();
        }
        Console.WriteLine("Liquid frenzy: original effect acceptance, visibility, direction, liquid name and custom fallback.");
    }

    private static void VerifyLiquidMovement(bool chinese, string stock, string workshop, GameObject player, GameObject npc,
        GameObject ground, StringMap<BaseLiquid> liquids)
    {
        var original = XElement.Load(Path.Combine(stock, "Liquids.xml"));
        var overlay = XElement.Load(Path.Combine(workshop, "Liquids.xml"));
        XElement Source(XElement root, string name) => root.Elements("liquid").Single(node => (string)node.Attribute("Name") == name);
        var harmony = new Harmony("hallelujahjeff.qud.zh.liquid-movement.fixture");
        var method = AccessTools.DeclaredMethod(typeof(BaseLiquid), nameof(BaseLiquid.ObjectEnteredCell),
            new[] { typeof(LiquidVolume), typeof(IObjectCellInteractionEvent) });
        var patch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.LiquidSlipNoticePatch");
        Check(PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(AccessTools.DeclaredMethod(patch, "SlipMessage"))) == 2,
            "The original slippery and sticky rendering sites did not bind.");
        void Hook(MethodBase target, string name) => harmony.Patch(target,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), name)));
        var playerBody = player.AddPart(new Body { ParentObject = player }, DoRegistration: false);
        var npcBody = npc.AddPart(new Body { ParentObject = npc }, DoRegistration: false);
        var priorName = npc.Render.DisplayName;
        var priorLayers = (player.Render.RenderLayer, npc.Render.RenderLayer);
        var priorVisible = (player.Render.Visible, npc.Render.Visible);
        var priorReal = (player.Physics.IsReal, npc.Physics.IsReal);
        var priorSlimewalking = (player.GetIntProperty("Slimewalking"), npc.GetIntProperty("Slimewalking"));
        var priorWater = liquids["water"];
        var added = new List<string>();
        try
        {
            Hook(typeof(GameObject).GetMethods().Single(m => m.Name == nameof(GameObject.Move)
                && m.GetParameters().Length > 1 && m.GetParameters()[0].ParameterType == typeof(string)
                && m.GetParameters()[1].ParameterType == typeof(bool)), nameof(CaptureLiquidSlipMove));
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.ParticleText), new[] { typeof(string), typeof(bool) }),
                nameof(CaptureLiquidSlipParticle));
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.IsVisible), Type.EmptyTypes), nameof(FixtureArcVisibility));
            Hook(AccessTools.DeclaredMethod(typeof(LiquidVolume), nameof(LiquidVolume.ProcessContact)), nameof(CaptureLiquidMovementContact));
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.ApplyEffect), new[] { typeof(Effect), typeof(GameObject) }),
                nameof(FixtureDrinkEffect));
            player.Render.RenderLayer = npc.Render.RenderLayer = 10;
            player.Physics.IsReal = npc.Physics.IsReal = true;
            npc.Render.DisplayName = chinese ? "{{G|旅人}}〔本轮〕" : "{{G|traveler}}";
            npc.ResetNameCache();
            liquidMotion = new List<string>();
            drinkEffects = new List<string>();
            acceptDrinkEffect = true;
            foreach (var (name, color, line) in new[] {
                ("Gel", "Y", "踩到凝胶，滑了一跤！"), ("Ink", "K", "踩到墨水，滑了一跤！"),
                ("Oil", "C", "踩到油，滑了一跤！"), ("Slime", "slimy", "踩到黏液，滑了一跤！"), ("Water", "C", "在冰上滑了一跤！"),
                ("Asphalt", "", ""), ("Honey", "", ""), ("Sap", "", ""), ("Wax", "", ""),
            })
            {
                XElement model = Source(original, name);
                string raw = (string)model.Element("slipperyMessage");
                var config = Blank<LiquidBlueprint>();
                config.SlipperyWhenFrozen = (bool?)model.Element("slipperyWhenFrozen") == true;
                config.SlipperyWhenWet = (bool?)model.Element("slipperyWhenWet") == true;
                config.StickyWhenWet = (bool?)model.Element("stickyWhenWet") == true;
                config.SlipperyMessage = raw;
                config.SlipperyParticle = (string)model.Element("slipperyParticle");
                config.StickyDuration = (int?)model.Element("stickyDuration") ?? 0;
                string slug = (string)model.Element("slug") ?? name.ToLowerInvariant();
                var liquid = new BaseLiquid { Blueprint = config, ID = slug };
                if (!liquids.ContainsKey(slug))
                    added.Add(slug);
                liquids[slug] = liquid;
                var pool = new LiquidVolume { ParentObject = ground, MaxVolume = -1, Volume = 20, Primary = slug,
                    ComponentLiquids = { [slug] = 1000 } };
                string[] contact = { "contact" };
                void Enter(GameObject actor, bool visible = true, bool frozen = false, int depth = 20, bool ignoreGravity = false,
                    bool save = false, bool slimewalking = false)
                {
                    ground.Physics.Temperature = frozen ? -200 : 25;
                    actor.Render.Visible = visible;
                    actor.Slimewalking = slimewalking;
                    liquidSaveActor = actor;
                    liquidSaveSuccess = save;
                    liquidSaveAttempts = 0;
                    stepOutput.Clear();
                    liquidMotion.Clear();
                    drinkEffects.Clear();
                    pool.Volume = depth;
                    Check(pool.HandleEvent(new ObjectEnteredCellEvent { Object = actor, Cell = ground.CurrentCell, IgnoreGravity = ignoreGravity }),
                        "The original volume handler changed its cell-event return value.");
                }
                void CheckSlip(GameObject actor, bool visible, string expected, bool frozen)
                {
                    Enter(actor, visible, frozen);
                    Check(liquidSaveAttempts == 1 && drinkEffects.Count == 0
                        && liquidMotion.SequenceEqual(new[] { "particle:" + config.SlipperyParticle, "move", "contact" })
                        && stepOutput.Count == (visible ? 1 : 0) && liquidLogsAtParticle == stepOutput.Count,
                        "The stock slip changed its save, visibility, particle or movement order for "
                        + name + ": " + (liquidSaveAttempts, stepOutput.Count, string.Join(", ", liquidMotion)));
                    if (visible)
                        Check(stepOutput.Single().Message == expected, "Wrong stock slip text or colors for " + name + ": " + stepOutput.Single().Message);
                }
                if (raw != null)
                {
                    string localized(string subject) => "{{" + color + "|" + subject + line + "}}" + StatusMark;
                    foreach (bool workshopText in chinese ? new[] { false, true } : new[] { false })
                    {
                        config.SlipperyMessage = workshopText ? (string)Source(overlay, name).Element("slipperyMessage") : raw;
                        CheckSlip(player, true, chinese ? localized("你") : GameText.VariableReplace(raw, player, ground), frozen: !config.SlipperyWhenWet);
                        CheckSlip(npc, true, chinese ? localized("{{G|旅人}}") : GameText.VariableReplace(raw, npc, ground), frozen: true);
                    }
                    CheckSlip(npc, false, null, frozen: true);
                    Enter(player, frozen: !config.SlipperyWhenWet, save: true);
                    Check(liquidSaveAttempts == 1 && stepOutput.Count == 0 && liquidMotion.SequenceEqual(contact), "A successful save triggered a slip.");
                    Enter(player, depth: 250);
                    Check(liquidSaveAttempts == 0 && stepOutput.Count == 0 && liquidMotion.SequenceEqual(contact), "Deep liquid triggered a wet slip.");
                    Enter(player, slimewalking: true);
                    Check(liquidSaveAttempts == 0 && stepOutput.Count == 0 && liquidMotion.SequenceEqual(contact), "Slimewalking triggered a wet slip.");
                    Enter(player, frozen: true, ignoreGravity: true);
                    Check(liquidSaveAttempts == 0 && stepOutput.Count == 0 && liquidMotion.Count == 0, "Ignoring gravity touched the liquid.");
                }
                else
                {
                    Enter(player);
                    Check(liquidSaveAttempts == 1 && stepOutput.Count == 0 && drinkEffects.SequenceEqual(new[] { "Stuck" })
                        && liquidMotion.SequenceEqual(contact), "The original sticky liquid gained a slip log or lost the stuck effect: " + name);
                    if (name == "Sap")
                    {
                        config.SlipperyMessage = chinese ? "{{Y|=subject.Does:滑过= 在凝胶上！}}" : "{{Y|=subject.Does:slip= on the gel!}}";
                        Enter(player);
                        string displayed = chinese ? "{{Y|你踩到凝胶，滑了一跤！}}" + StatusMark
                            : GameText.VariableReplace(config.SlipperyMessage, player, ground);
                        Check(stepOutput.Single().Message == displayed && drinkEffects.SequenceEqual(new[] { "Stuck" })
                            && liquidMotion.SequenceEqual(contact), "A configured sticky message bypassed localization or applied a slip.");
                        config.SlipperyMessage = "Custom sticky message.";
                        Enter(player);
                        Check(stepOutput.Single().Message == config.SlipperyMessage && drinkEffects.SequenceEqual(new[] { "Stuck" }),
                            "An unknown sticky message lost its original display.");
                    }
                }
            }
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
            foreach (string slug in added)
                liquids.Remove(slug);
            liquids["water"] = priorWater;
            npc.Render.DisplayName = priorName;
            npc.ResetNameCache();
            (player.Render.RenderLayer, npc.Render.RenderLayer) = priorLayers;
            (player.Render.Visible, npc.Render.Visible) = priorVisible;
            (player.Physics.IsReal, npc.Physics.IsReal) = priorReal;
            player.SetIntProperty("Slimewalking", priorSlimewalking.Item1);
            npc.SetIntProperty("Slimewalking", priorSlimewalking.Item2);
            player.RemovePart(playerBody);
            npc.RemovePart(npcBody);
            liquidSaveActor = null;
            liquidSaveSuccess = true;
            liquidMotion = null;
            drinkEffects = null;
            stepOutput.Clear();
        }
        Console.WriteLine("Liquid movement: five stock slip surfaces and four sticky liquids, original event, saves, visibility and force requests.");
    }

    private static void VerifySoupNotices(bool chinese, XRLCore core, Zone zone, GameObject container, GameObject target,
        BaseLiquid soup, BaseLiquid blood, LiquidVolume pool, MethodInfo lookup)
    {
        const string scope = "QudL10n.RightPanelLog.SoupSludgeSpawner.";
        var part = new LiquidSoupSpawner { Liquid = soup };
        var process = AccessTools.DeclaredMethod(typeof(LiquidSoupSpawner), nameof(LiquidSoupSpawner.ProcessTurns));
        var code = PatchProcessor.GetCurrentInstructions(process);
        foreach (var (fieldName, fallback) in new[] {
            (nameof(part.StartMessage), part.StartMessage), (nameof(part.SpawnMessage), part.SpawnMessage),
            (nameof(part.StopMessage), part.StopMessage),
        })
        {
            var field = AccessTools.DeclaredField(typeof(LiquidSoupSpawner), fieldName);
            Check(Enumerable.Range(0, code.Count - 2).Count(i => code[i].LoadsField(field)
                && code[i + 1].LoadsConstant(scope + fieldName) && code[i + 2].Calls(lookup)) == 1,
                "The original soup recipe did not route its configured " + fieldName + " to the language catalog.");
            string selected = (string)lookup.Invoke(null, new object[] { fallback, scope + fieldName });
            Check(chinese ? selected != fallback && selected.EndsWith(StatusMark) : selected == fallback,
                "The default soup recipe message did not resolve in the selected language: " + selected);
        }
        if (chinese)
        {
            part.StartMessage = "原生汤开始与=liquid.name=发生反应=subject.to.the.direction|wrap:（:）=。";
            part.SpawnMessage = "发生反应的液体凝聚成了=object.name:withTitles=。";
        }
        pool.ComponentLiquids["soup"] = 750;
        pool.ComponentLiquids["blood"] = 250;
        pool.Secondary = blood.ID;
        var oldLast = LiquidSoupSpawner.LastZone;
        var oldCheck = LiquidSoupSpawner.LastZoneCheck;
        var oldResult = LiquidSoupSpawner.LastZoneResult;
        var oldActive = core.Game.ZoneManager.ActiveZone;
        core.Game.ZoneManager.ActiveZone = zone;
        LiquidSoupSpawner.LastZone = zone;
        LiquidSoupSpawner.LastZoneCheck = core.Game.Turns;
        LiquidSoupSpawner.LastZoneResult = 0;
        try
        {
            container.SetIntProperty("SoupCounter", -5);
            lastThreat = null;
            Check(part.ProcessTurns(pool, container, 1) && container.GetStringProperty("ReactingSecondary") == "blood"
                && container.GetIntProperty("SoupCounter") > 0 && lastThreat != null
                && (chinese ? lastThreat == "北边的原生汤开始和{{r|血}}发生反应。" + StatusMark : lastThreat.Contains("starts reacting with the")),
                "The original soup reaction did not start with its direction and liquid: " + lastThreat);
            pool.Volume = 490;
            lastThreat = null;
            Check(part.ProcessTurns(pool, container, 1) && container.GetIntProperty("SoupCounter") == -5
                && lastThreat == (chinese ? "液体的反应停止了。" + StatusMark : part.StopMessage), "A depleted soup reaction emitted the wrong stop notice.");
            string pattern = (string)lookup.Invoke(null, new object[] { part.SpawnMessage, scope + nameof(part.SpawnMessage) });
            string spawned = pattern.StartReplace().SetSubject(container).SetObject(target).ToString();
            Check(chinese ? spawned == "正在反应的液体凝成了{{G|软泥怪}}。" + StatusMark : spawned.Contains("congeal into"),
                "The soup spawn template lost its creature or markup: " + spawned);
        }
        finally
        {
            core.Game.ZoneManager.ActiveZone = oldActive;
            LiquidSoupSpawner.LastZone = oldLast;
            LiquidSoupSpawner.LastZoneCheck = oldCheck;
            LiquidSoupSpawner.LastZoneResult = oldResult;
        }
    }

    private static void VerifySludgeReaction(bool chinese, GameObject creature, BaseLiquid liquid, LiquidVolume volume)
    {
        liquid.Blueprint.SoupSludgeProperties = new LiquidBlueprint.SoupSludgePropertiesBlueprint();
        var sludge = new SoupSludge { ParentObject = creature };
        string name = NativeParameterName(creature);
        string noun = liquid.GetName(volume);
        var oldVisible = visibleNarrationFixture;
        visibleNarrationFixture = creature;
        try
        {
            stepOutput.Clear();
            Check(sludge.ReactWith(liquid.ID, volume) && volume.Volume == 100 && sludge.LiquidID == liquid.ID
                && stepOutput.Count == 1 && (chinese ? stepOutput[0].Message == "{{G|" + name + "}}开始与" + noun + "发生反应。" + StatusMark
                    : stepOutput[0].Message.Contains("starts reacting with the " + noun)), "Wrong stock sludge reaction: " + string.Join(", ", stepOutput));
            sludge.ComponentLiquids.Add(liquid.ID);
            stepOutput.Clear();
            Check(!sludge.ReactWith(liquid.ID, volume) && volume.Volume == 100 && stepOutput.Count == 0,
                "Existing sludge liquid should keep its original refusal.");
            foreach (bool named in new[] { false, true })
            {
                stepOutput.Clear();
                creature.SetIntProperty("ProperNoun", named ? 1 : 0);
                string previous = chinese ? "the {{Y|旧软泥}}〔本轮〕" : "the {{Y|old sludge}}";
                sludge.CatalyzeMessage(liquid.ID, previous);
                Check(stepOutput.Count == 1 && (chinese
                    ? stepOutput[0].Message == liquid.GetName() + "催化了{{Y|旧软泥}}，"
                        + (named ? "使它变成由1种液体组成的软泥怪。" : "使其变成{{G|软泥怪}}。") + StatusMark
                    : stepOutput[0].Message.Contains(" catalyzes " + previous + " into ")), "Wrong sludge catalysis: " + string.Join(", ", stepOutput));
            }
            VerifySludgeChronicle(chinese, sludge, liquid.ID);
        }
        finally
        {
            creature.RemoveIntProperty("ProperNoun");
            visibleNarrationFixture = oldVisible;
            liquid.Blueprint.SoupSludgeProperties = null;
        }
    }

    private static GameObject liquidPelletTarget;
    private static string liquidPelletPlacement;

    private static bool FixturePelletPicker(IList<GameObject> Items, ref GameObject __result)
    {
        Check(Items.Contains(liquidPelletTarget), "Desalination changed its original inventory choices.");
        __result = liquidPelletTarget;
        return false;
    }

    private static readonly List<string> pelletMessages = new();

    private static bool CapturePelletPlacement(string Msg, bool FromDialog)
    {
        Check(FromDialog, "Desalination changed its original dialog message flag.");
        liquidPelletPlacement = Msg;
        pelletMessages.Add(Msg);
        return false;
    }

    private static void VerifyPelletNotices(bool chinese, GameObject actor, GameObject pellet, GameObject vessel, LiquidVolume retained,
        LiquidVolume removed, LiquidVolume converted, MethodInfo drop, string bundle, string auditDirectory)
    {
        liquidPellet = pellet;
        liquidPelletsUsed = 0;
        var part = new DesalinationPellet { ParentObject = pellet, RemoveLiquidAmount = "4" };
        string originalConvert = part.ConvertMessage, originalFizzle = part.Message, originalDestroy = part.DestroyMessage;
        var originalVolume = new LiquidVolume { Primary = converted.Primary, Volume = converted.Volume, MaxVolume = converted.MaxVolume };
        foreach (var constituent in converted.ComponentLiquids)
            originalVolume.ComponentLiquids[constituent.Key] = constituent.Value;
        if (chinese)
        {
            var configured = XElement.Load(Path.Combine(bundle, "QudZhBase.Objects.xml")).Elements("object")
                .Single(obj => (string)obj.Attribute("Name") == "Desalination Pellet").Elements("part")
                .Single(row => (string)row.Attribute("Name") == "DesalinationPellet");
            part.Message = (string)configured.Attribute(nameof(part.Message));
            part.DestroyMessage = (string)configured.Attribute(nameof(part.DestroyMessage));
            part.ConvertMessage = (string)configured.Attribute(nameof(part.ConvertMessage));
        }
        LiquidVolume Restore(LiquidVolume liquid, int volume) => new LiquidVolume {
            Primary = "salt", Volume = volume, MaxVolume = liquid.MaxVolume, ComponentLiquids = { ["salt"] = 1000 },
        };
        string Purify(LiquidVolume liquid)
        {
            vessel.LiquidVolume = liquid;
            liquid.ParentObject = null;
            return part.PurifyLiquid(vessel);
        }
        string hiss = Purify(retained);
        string evaporated = Purify(removed);
        if (chinese)
            pellet.AddPart(new VisiblePartNameFixture { ParentObject = pellet, Display = "{{C|备用淡化丸〔本轮〕}}" }, DoRegistration: false);
        string reaction = Purify(converted);
        Check(retained.Volume == 8 && removed.Volume == 0 && converted.Volume == 12 && converted.ContainsLiquid("water")
            && !converted.ContainsLiquid("tea") && converted.MaxVolume == 600 && liquidPelletsUsed == 3,
            "Purification changed volume, conversion product, capacity or pellet use.");
        Check(chinese ? hiss == "盐水嘶嘶响了几秒。" + StatusMark && evaporated == "盐水嘶嘶响了几秒，随后蒸发了。" + StatusMark
            && reaction == "备用淡化丸与茶色咸水发生了奇异的反应，生成了12特拉姆淡水。" + StatusMark
            : hiss.EndsWith("for several seconds.") && evaporated.Contains("evaporates") && reaction.Contains("strangely"),
            "Unexpected preserved, evaporated or converted result: " + hiss + " / " + evaporated + " / " + reaction);
        string[] parts = { "You drop ", "{{C|淡化丸}}", " into ", "{{W|水囊}}", ".\n\n", reaction };
        string combined = (string)drop.Invoke(null, new object[] { parts });
        Check(chinese ? combined == "你把{{C|淡化丸}}投入{{W|水囊}}。\n\n" + reaction : combined == string.Concat(parts),
            "The placement frame changed the result, color or marker count: " + combined);

        string fizzleFrame = part.Message, destroyFrame = part.DestroyMessage;
        part.Message = originalFizzle;
        part.DestroyMessage = originalDestroy;
        string defaultFizzle = Purify(Restore(retained, 12));
        string defaultDestroy = Purify(Restore(removed, 2));
        Check(hiss == defaultFizzle && evaporated == defaultDestroy && liquidPelletsUsed == 5,
            "An authored desalination template differs from the original constructor route.");

        var priorInventory = actor.Inventory;
        actor.Inventory = new Inventory { ParentObject = actor, Objects = { pellet, vessel } };
        liquidPelletTarget = vessel;
        liquidPelletPlacement = null;
        vessel.LiquidVolume = originalVolume;
        part.ConvertMessage = originalConvert;
        var fixture = new Harmony("hallelujahjeff.qud.zh.pellet.apply.fixture");
        void Prefix(MethodBase method, string name)
            => fixture.Patch(method, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), name)) { priority = Priority.First });
        try
        {
            Prefix(typeof(PickItem).GetMethods().Single(method => method.Name == nameof(PickItem.ShowPicker)
                && method.GetParameters()[1].ParameterType == typeof(string)), nameof(FixturePelletPicker));
            Prefix(AccessTools.Method(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.EmitMessage), new[] {
                typeof(GameObject), typeof(string), typeof(char), typeof(bool), typeof(bool), typeof(bool), typeof(GameObject),
                typeof(GameObject), typeof(string),
            }), nameof(CapturePelletPlacement));
            string pelletName = NativeParameterReplacers.StripRoundMarks(pellet.GetDisplayName(Single: true, Short: true));
            string vesselName = NativeParameterReplacers.StripRoundMarks(vessel.GetDisplayName(Single: true, Short: true, WithoutTitles: true));
            string expectedPlacement = "你把" + pelletName + "投入" + vesselName + "。";
            Check(part.HandleEvent(new InventoryActionEvent { Actor = actor, Item = pellet, Command = "Apply" })
                && originalVolume.Volume == 12 && originalVolume.ContainsLiquid("water") && !originalVolume.ContainsLiquid("tea")
                && liquidPelletsUsed == 6, "Applying a default desalination pellet changed the original conversion.");
            Check(liquidPelletPlacement != null && (chinese ? liquidPelletPlacement.StartsWith(expectedPlacement, StringComparison.Ordinal)
                    && liquidPelletPlacement.EndsWith(reaction, StringComparison.Ordinal)
                    && liquidPelletPlacement.Split(StatusMark, StringSplitOptions.None).Length == 2
                : liquidPelletPlacement.StartsWith("You drop ", StringComparison.Ordinal) && liquidPelletPlacement.Contains("strangely")),
                "The original applied pellet changed its placement or default conversion text: " + liquidPelletPlacement);
            var game = The.Game;
            var oldKnowledge = Examiner.UnderstandingTable;
            var oldSeen = game.BlueprintsSeen;
            var examination = pellet.AddPart(new Examiner {
                ParentObject = pellet, Complexity = 2, EpistemicStatus = 0, KeepTile = true,
            }, DoRegistration: false);
            try
            {
                Examiner.ResetGlobals();
                game.BlueprintsSeen = new HashSet<string>();
                vessel.LiquidVolume = Restore(retained, 12);
                pelletMessages.Clear();
                string text = part.PurifyLiquid(vessel, actor, ShowMessage: true, MakeUnderstood: true);
                Check(text == defaultFizzle && pelletMessages.Count == 2 && pelletMessages[0] == text
                    && pelletMessages[1].Contains(chinese ? "淡化丸" : "pellet")
                    && examination.Understanding == examination.Complexity && vessel.LiquidVolume.Volume == 8
                    && liquidPelletsUsed == 7,
                    "The original purification did not emit its identification after the result: " + string.Join(" / ", pelletMessages));
                File.WriteAllText(Path.Combine(auditDirectory, "harmony-pellet-templates-" + (chinese ? "zh" : "en") + ".json"),
                    Newtonsoft.Json.JsonConvert.SerializeObject(new {
                        fizzleFrame, destroyFrame, defaultFizzle, defaultDestroy, hiss, evaporated, reaction,
                        output = pelletMessages.ToArray(), understanding = examination.Understanding, volume = vessel.LiquidVolume.Volume,
                        consumed = liquidPelletsUsed,
                    }));
            }
            finally
            {
                Examiner.UnderstandingTable = oldKnowledge;
                game.BlueprintsSeen = oldSeen;
                pellet.RemovePart(examination);
            }
            Console.WriteLine("Desalination: authored and constructor templates, actual identification and application, and original liquid quantities passed.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            actor.Inventory = priorInventory;
            liquidPelletTarget = null;
            liquidPelletPlacement = null;
            pelletMessages.Clear();
            liquidPellet = null;
        }
    }
}
