using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text;
using System.Xml.Linq;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using XRL;
using XRL.Blueprints;
using XRL.Formatting;
using XRL.Language;
using XRL.Serialization;
using XRL.Templates;
using XRL.UI;
using XRL.World;
using XRL.World.Capabilities;
using XRL.World.Effects;
using XRL.World.Parts;
using XRL.World.Parts.Mutation;

internal static partial class QuestPreviewProbe
{
    private static void VerifyComplexStatus(bool chinese, string catalog, string stock, string workshop, string auditPath)
    {
        string overlay = Path.Combine(Path.GetDirectoryName(catalog), "EffectsDetails.QudZh.zh.xml");
        if (!File.Exists(overlay))
            return;
        var audit = new List<string> { "Route,Source,Display" };
        void Record(string route, string source, string display) =>
            audit.Add(string.Join(",", new[] { route, source, display }.Select(value => "\"" + value.Replace("\"", "\"\"") + "\"")));
        VerifyClassicAbilities(chinese, catalog, Record);
        VerifyNativeEffects(chinese, stock, workshop, overlay, Record);
        VerifyComplexEffectValues(chinese, Record);
        File.WriteAllLines(auditPath, audit);
        System.Console.WriteLine("Classic ability controls and status badges, 65 native effect templates, branch values and formatting passed.");
    }

    private static void VerifyClassicAbilities(bool chinese, string catalog, Action<string, string, string> record)
    {
        var helper = Assembly.GetExecutingAssembly().GetType("HallelujahJeff.QudZhWorkshopProbe.ClassicAbilityDisplayPatch");
        var text = helper.GetMethod("Text", PrivateStatic);
        var category = helper.GetMethod("Category", PrivateStatic);
        var reason = helper.GetMethod("Reason", PrivateStatic);
        string Invoke(MethodInfo method, string value) => (string)method.Invoke(null, new object[] { value });
        var target = AccessTools.Method(typeof(AbilityManager), nameof(AbilityManager.Show));
        var instructions = PatchProcessor.GetCurrentInstructions(target);
        Check(instructions.Count(instruction => instruction.Calls(text)) == 19
            && instructions.Count(instruction => instruction.Calls(category)) == 1
            && instructions.Count(instruction => instruction.Calls(reason)) == 1, "Wrong classic ability display sites.");
        const string prefix = "HallelujahJeff.QudZh.AbilityStatus:Classic:";
        var rows = XElement.Load(catalog).Elements("string")
            .Where(row => ((string)row.Attribute("ID")).StartsWith(prefix, StringComparison.Ordinal)).ToArray();
        Check(rows.Length == 16, "Wrong set of classic ability literals.");
        var literalSites = instructions.Select((instruction, index) => (instruction, index))
            .Where(site => site.instruction.Calls(text)).Select(site => instructions[site.index - 1].operand as string).ToHashSet();
        foreach (var row in rows)
        {
            string raw = ((string)row.Attribute("ID")).Substring(prefix.Length);
            string shown = Invoke(text, raw);
            Check(literalSites.Contains(raw) && shown == (chinese ? (string)row.Attribute("Value") : raw),
                "Classic text was not translated at its original display site: " + raw);
            record("classic literal", raw, shown);
        }
        string Category(string value) => Invoke(category, value);
        string physical = chinese ? "肉体变异" : "Physical Mutations";
        Check(Category("Physical Mutations") == physical && ActivatedAbilities.Classes.GetDisplayName("Physical Mutations") == physical
            && Category("Player-defined ability group") == "Player-defined ability group", "Classic category did not preserve its ID or fallback.");
        string input = chinese ? "还要等 {{C|4 回合}}，才能使用{{C|冲刺〔本轮〕}}。" : "The ability is unavailable.";
        string wrapped = "You must wait {{C|" + input + "}} to use that ability again.";
        Check(Invoke(reason, wrapped) == (chinese ? "{{C|还要等 {{C|4 回合}}，才能使用{{C|冲刺}}。}}" : wrapped),
            "The classic warning changed the underlying reason, color, or nested mark.");
        Console.WriteLine("Archived classic ability reason: the stock full-reason site keeps color and strips the nested review mark.");
        foreach (int number in new[] { 1, 7 })
        {
            string start = Invoke(text, " [{{C|");
            string cooldown = start + number + Invoke(text, "}} turn cooldown]");
            string tethered = start + number + Invoke(text, "}} turn cooldown, astrally tethered]");
            Check(cooldown == (chinese ? " [还需冷却 {{C|" + number + "}} 回合]" : " [{{C|" + number + "}} turn cooldown]")
                && tethered == (chinese ? " [还需冷却 {{C|" + number + "}} 回合，星界系缚]" :
                    " [{{C|" + number + "}} turn cooldown, astrally tethered]"), "Classic cooldown number or markup changed.");
            record("classic cooldown", number.ToString(), tethered);
        }
    }

    private static void VerifyNativeEffects(bool chinese, string stock, string workshop, string overlay,
        Action<string, string, string> record)
    {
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
            roots.Remove("templates");
            cache.Invoke(null, new object[] { Path.Combine(stock, "EffectsDetails.xml"), null });
            if (chinese)
                cache.Invoke(null, new object[] { Path.Combine(workshop, "EffectsDetails.xml"), languagePack });
            if (includePreview)
                cache.Invoke(null, new object[] { overlay, preview });
            sort.Invoke(null, null);
            Check(roots["templates"].Any(file => file.Mod == preview) == (chinese && includePreview),
                "The original template loader indexed the wrong language.");
            if (chinese && includePreview)
                Check(roots["templates"].Last().Mod == preview, "Status templates did not load after the base language pack.");
            TemplateFactory.Init();
        }
        string Render(string id, Action<StatCollector> fill) => Template.Get(id).Build(fill).TrimEnd('\r', '\n');
        var fixedTemplates = XElement.Load(overlay).Elements("template").Where(node =>
            node.Elements().All(child => child.Name == "p" && !child.HasElements && !child.HasAttributes)
            && node.Descendants().All(child => !child.Value.Contains("="))).ToArray();
        Load(false);
        var original = fixedTemplates.ToDictionary(row => (string)row.Attribute("ID"),
            row => Render((string)row.Attribute("ID"), _ => { }));
        Load(true);
        Check(TemplateFactory.Repository.Count == 66 && XElement.Load(overlay).Elements("template").Count() == 65,
            "Missing or duplicated native status templates.");
        VerifyStatisticBoostLabels(chinese, stock, workshop, record);
        foreach (var row in fixedTemplates)
        {
            string id = (string)row.Attribute("ID");
            string shown = Render(id, _ => { });
            Check(shown == (chinese ? string.Join("\n", row.Elements().Select(child => child.Value.Trim())) : original[id]),
                "A fixed effect template rendered unexpected output: " + id + "/" + shown);
            record("native effect detail", id, shown);
        }
        string dream = new WakingDream().GetDetails();
        Check(dream.Contains(chinese ? "安然醒来" : "wake pleasantly")
            && dream.Contains(chinese ? "惊醒" : "wake fitfully"), "The original waking dream effect lost a detail branch: " + dream);
        record("original effect detail", "Effect.WakingDream.Details", dream);
        foreach (var (effect, zh, en) in new (Effect, string, string)[] {
            (new Hobbled(), "移动速度 -50%", "-50% Move Speed"),
            (new Lovesick(), "智力 -6\n意志 -6\n移动速度 -5", "-6 Intelligence\n-6 Willpower\n-5 Move Speed"),
        })
        {
            string shown = AbilityStatusText.EffectDetails(effect);
            Check(shown == (chinese ? zh : en) && shown == effect.GetDetails(),
                "The status display bypassed its native details: " + effect.GetType().Name + " / " + shown);
            record("original effect detail", effect.GetType().Name, shown);
        }
        var metamorphed = new Metamorphed();
        Check(AbilityStatusText.EffectName(metamorphed) == (chinese ? "变形中" : "metamorphed")
            && metamorphed.GetDetails() == (chinese ? "化成了另一种生物的形态。" : "Assuming another creature's form."),
            "The original metamorphosis constructor or status template lost its visible label: " + metamorphed.GetDetails());
        VerifyEffectReload(chinese, metamorphed, record);
        string fallback = AbilityStatusText.EffectDetails(new UnconfiguredEffectFixture());
        Check(fallback == (chinese ? "［暂无状态详情］" : "[effect details]"), "The native missing-detail branch changed: " + fallback);
        record("original effect detail", "Unconfigured", fallback);
        foreach (var (source, shown) in new[] {
            ("a {{c|waydroid}}", "{{c|路径机器人}}"), ("{{c|waydroid}}", "{{c|路径机器人}}"),
            ("an unfamiliar fixture", "an unfamiliar fixture"), ((string)null, "另一种生物"),
        })
        {
            var disguise = new Disguised { BlueprintName = "Waydroid", Appearance = source };
            string details = disguise.GetDetails();
            Check(disguise.Appearance == source && disguise.BlueprintName == "Waydroid" &&
                details == (chinese ? "看起来像" + shown + "。" : "Has the appearance of " + (source ?? "another creature") + "."),
                "Disguise details changed the saved identity or failed an appearance branch: " + details);
            record("original effect detail", "Effect.Disguised.Details", details);
        }
        string sleep = new Asleep().GetDetails();
        string robot = Render("Effect.Asleep.Details", stats => stats.Set("UsesSleepMode", true));
        Check(sleep.Contains(chinese ? "失去意识" : "Unconscious") && robot.Contains(chinese ? "节能模式" : "power conservation")
            && sleep.Contains("-12") && robot.Contains("+4"), "Sleep and robot branch details changed: " + sleep + "/" + robot);
        string zero = Render("Effect.Beguiled.Details", stats => stats.Set("HitpointBonus", 0));
        string positive = Render("Effect.Beguiled.Details", stats => stats.Set("HitpointBonus", 5));
        Check(!zero.Contains("+0") && positive.Contains("+5") && !positive.Contains("=HitpointBonus="),
            "Optional status value appeared or lost its sign.");
        if (chinese)
        {
            var saves = XElement.Load(Path.Combine(workshop, "Strings.xml")).Elements("string")
                .Where(row => ((string)row.Attribute("Context") ?? "").StartsWith("Saving Throw ", StringComparison.Ordinal));
            using var xml = new XmlDataHelper(new MemoryStream(Encoding.UTF8.GetBytes(
                new XElement("strings", new XAttribute("Encoding", "utf-8"), saves).ToString())));
            StringsLoader.HandleStringsNode(xml);
        }
        string immunity = new BoostedImmunity(4).GetDetails();
        Check(immunity.Contains("+4") && (chinese ? !immunity.Contains("disease onset") : immunity.Contains("disease onset")),
            "Immunity did not use the original saving-throw localization: " + immunity);
        record("native saving throw", "Disease Onset", immunity);
        var phased = new Phased(5);
        Check(AbilityStatusText.EffectName(phased) == (chinese ? "{{g|虚化}}" : "{{g|phased}}") && phased.Duration == 5
            && phased.GetDetails() == (chinese ? "只能与同样处于相位偏移中的生物和物体进行实体交互。\n可以穿过固体。"
                : "Can't physically interact with creatures and objects unless they're also phased.\nCan pass through solids."),
            "Phased lost its exact active-effect name, details or original duration.");
        foreach (var (strength, label, detail, enName, enDetails) in new[] {
            (30, "{{y|星界压制}}", "难以扭曲局部区域的时空。", "{{y|astrally burdened}}", "Has trouble distorting spacetime in the local region."),
            (100, "{{Y|星界束缚}}", "无法扭曲局部区域的时空。", "{{Y|astrally tethered}}", "Cannot distort spacetime in the local region."),
        })
        {
            var effect = new RealityStabilized { Strength = strength, Visibility = 1 };
            Check(AbilityStatusText.EffectName(effect) == (chinese ? "{{Y|星界束缚}}" : "{{Y|astrally tethered}}")
                && effect.GetDescription() == (chinese ? label + StatusMark : enName)
                && effect.GetDetails() == (chinese ? detail + StatusMark : enDetails),
                "The native reality stabilization severity, color or details changed.");
            effect.Visibility = 0;
            Check(effect.GetDescription() == null, "A hidden reality stabilization effect became visible.");
        }
        var ambient = new AmbientRealityStabilized();
        Check(AbilityStatusText.EffectName(ambient) == (chinese ? "{{Y|星界摩擦}}" : "{{Y|astral friction}}")
            && ambient.GetStateDescription() == (chinese ? "{{Y|受星界摩擦影响}}" + StatusMark : "{{Y|subject to astral friction}}")
            && ambient.GetDescription() == null, "The native astral friction state or suppressed description changed.");
        foreach (var (key, en, zh) in new[] {
            (CyberneticsPhaseAdaptiveScope.COMMAND_NAME, "Phase-Adaptive Projectiles", "相位自适应弹丸"),
            (CyberneticsPhaseHarmonicModulator.COMMAND_NAME, "Phase Harmonic Modulator", "相位谐波调制器"),
        })
        {
            var entry = new ActivatedAbilityEntry { Command = key, DisplayName = en };
            Check(AbilityStatusText.AbilityName(entry) == (chinese ? zh : en)
                && entry.Command == key && entry.DisplayName == en, "A phase implant activation label changed its command or saved value.");
        }
        Console.WriteLine("Phase and reality status: original details, visibility and strength, ambient name, and two implant commands.");
    }

    private static void VerifyEffectReload(bool chinese, Effect metamorphed, Action<string, string, string> record)
    {
        TypeFormat.InitializeRepository();
        var owner = CookbookObject("Effect serialization fixture", "Fixture creature");
        metamorphed.ID = Guid.NewGuid();
        metamorphed.Duration = 7;
        var authored = new Hobbled { ID = Guid.NewGuid(), DisplayName = "{{C|Fixture injury}}", Duration = 12 };
        var cache = new FastSerialization.Cache(32);
        using var writer = new SerializationWriter(cache);
        writer.Start(XRLGame.SaveVersion);
        Effect.Save(metamorphed, writer);
        Effect.Save(authored, writer);
        writer.FinalizeWrite();
        cache.MemoryStream.Position = 0;
        using var reader = new SerializationReader(cache);
        reader.Start();
        foreach (var original in new[] { metamorphed, authored })
        {
            var loaded = Effect.Load(owner, reader);
            Check(loaded != null && loaded.GetType() == original.GetType() && loaded.ID == original.ID
                && loaded.Duration == original.Duration && loaded.Object == owner && loaded.DisplayName == original.DisplayName,
                "The original effect serializer altered the type, duration, owner, ID or persisted name.");
            string shown = AbilityStatusText.EffectName(loaded);
            string expected = loaded is Metamorphed ? (chinese ? "变形中" : "metamorphed") : authored.DisplayName;
            Check(shown == expected, "The reloaded effect lost its visible name: " + shown);
            record("effect reload", loaded.GetType().Name, shown);
        }
    }

    private sealed class UnconfiguredEffectFixture : Effect { }

    private static bool AcceptStockStatDiagnostics(string OldMessage, string NewMessage, string Location, ref string __result)
    {
        bool boostCapitalization = Location == "BoostStatistic Effect DisplayName"
            && string.Equals(OldMessage, NewMessage, StringComparison.OrdinalIgnoreCase);
        bool signedZero = Location == "AppendStatAdjustDescription v3" && OldMessage.StartsWith("0 ", StringComparison.Ordinal)
            && NewMessage == "+" + OldMessage;
        if (!boostCapitalization && !signedZero)
            return true;
        __result = NewMessage;
        return false;
    }

    private static void VerifyStatisticBoostLabels(bool chinese, string stock, string workshop, Action<string, string, string> record)
    {
        var factory = (Factory)AccessTools.Field(AccessTools.Inner(typeof(StatisticBlueprint), "InternalFactory"), "Instance").GetValue(null);
        var statMap = (XRL.Collections.StringMap<StatisticBlueprint>)AccessTools.Field(typeof(IFactory<StatisticBlueprint>), "Valid").GetValue(null);
        var priorStats = statMap.ToArray();
        void LoadStatistics(string path)
        {
            using var stream = File.OpenRead(Path.Combine(path, "Statistics.xml"));
            using var reader = new BlueprintReader(stream, factory);
            reader.MoveToContent();
            reader.ReadBlueprint(factory);
            factory.Finish();
        }
        LoadStatistics(stock);
        var fixture = new Harmony("hallelujahjeff.qud.zh.stock.boost.fixture");
        var assertion = AccessTools.DeclaredMethod(typeof(Strings), nameof(Strings.AssertLocalizationMatch),
            new[] { typeof(string), typeof(string), typeof(string), typeof(bool) });
        fixture.Patch(assertion, prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(AcceptStockStatDiagnostics))));
        try
        {
            foreach (bool useWorkshop in chinese ? new[] { false, true } : new[] { false })
            {
                if (useWorkshop)
                    LoadStatistics(workshop);
                var defaultBoost = new BoostStatistic();
                Check(AbilityStatusText.EffectName(defaultBoost) == (chinese ? "力量强化" + StatusMark : "boosted strength"),
                    "The default boost constructor did not reach the expected display: " + defaultBoost.DisplayName);
                foreach (var (stat, name) in new[] { ("Strength", "力量"), ("Agility", "敏捷"), ("Toughness", "体质"), ("Intelligence", "智力"),
                    ("Willpower", "意志"), ("Ego", "自我"), ("AV", "护甲值"), ("DV", "闪避值"), ("MA", "精神护甲") })
                foreach (int bonus in new[] { -3, 4 })
                {
                    var boost = new BoostStatistic(5, stat, bonus);
                    string raw = boost.DisplayName;
                    string title = AbilityStatusText.EffectName(boost);
                    string details = boost.GetDetails();
                    string label = chinese ? name : boost.StatBlueprint.DisplayTitle;
                    string expected = chinese ? name + "强化" + StatusMark : "boosted " + boost.StatBlueprint.DisplayName;
                    Check(title == expected && details.Contains(label) && details.Contains(bonus.Signed())
                        && boost.DisplayName == raw && boost.Duration == 5 && boost.Bonus == bonus,
                        "A stock statistic boost changed its title, signed detail or original state: " + raw + " / " + title + " / " + details);
                }
                VerifyEquipmentStatDescriptions(chinese, useWorkshop);
                var callow = new IrisdualCallow { AVShift = -2, DVShift = -3, MAShift = -4 };
                string display = AbilityStatusText.EffectDetails(callow);
                Check(display.Split('\n').Length == 3 && display.Contains("-2") && display.Contains("-3")
                    && display.Contains("-4") && (chinese ? display.Contains("护甲值") && display.Contains("闪避值")
                        && display.Contains("精神护甲") : display.Contains("AV") && display.Contains("DV") && display.Contains("MA")),
                    "Irisdual defenses lost their original signed values, labels or zero-value omission: " + display);
                record("original effect detail", nameof(IrisdualCallow), display);
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            statMap.Clear();
            foreach (var stat in priorStats)
                statMap[stat.Key] = stat.Value;
        }
        Console.WriteLine("Statistic boosts: default and parameterized constructors, original stat template and signed details.");
    }

    private static void VerifyEquipmentStatDescriptions(bool chinese, bool useWorkshop)
    {
        var item = new GameObject { Render = new Render { DisplayName = "fixture bracer" } };
        GC.SuppressFinalize(item);
        item.SetBlueprint(new GameObjectBlueprint { Name = "fixture bracer" });
        item.Physics = new Physics { ParentObject = item };

        foreach (bool switched in new[] { false, true })
        {
            if (switched)
                item.AddPart(new PowerSwitch(), DoRegistration: false);
            foreach (bool percentage in new[] { false, true })
            {
                const string boosts = "Strength:12;MoveSpeed:-5;Ego:0";
                IActivePart part = percentage ? new ActiveStatPercent { Boosts = boosts } : new EquipStatBoost(boosts);
                part.ParentObject = item;
                part.IsPowerSwitchSensitive = switched;
                var display = new GetShortDescriptionEvent { Object = item };
                part.HandleEvent(display);
                var text = display.Postfix.ToString();
                int position = 0;
                foreach (var (stat, translated, amount) in new[] { ("Strength", "力量", 12), ("MoveSpeed", "移动速度", -5), ("Ego", "自我", 0) })
                {
                    var blueprint = Statistic.RequireBlueprint(stat);
                    int adjusted = blueprint.Inverse ? -amount : amount;
                    string expected = chinese ? (switched ? "激活时，" : "") + translated + " " + adjusted.Signed()
                        + (percentage ? "%" : "") + StatusMark : adjusted.Signed() + " " + blueprint.DisplayTitle;
                    int index = text.IndexOf("{{rules|" + expected, position, StringComparison.Ordinal);
                    Check(index >= position, "Equipment stat order, signed value or flag changed: " + text + " / " + expected);
                    position = index + expected.Length;
                }
                Check(!part.ParentObject.HasPart<EquipStatBoost>() && !part.ParentObject.HasPart<ActiveStatPercent>(),
                    "Displaying equipment stats applied a gameplay part.");
            }
        }
        using var direct = XRL.World.Text.TextBuilder.Get();
        using var typed = XRL.World.Text.TextBuilder.Get();
        foreach (var (stat, value) in new[] { ("Strength", 3), ("MoveSpeed", -5), ("Ego", 0) })
        foreach (bool activated in new[] { false, true })
        foreach (bool percent in new[] { false, true })
        {
            direct.Clear();
            typed.Clear();
            var blueprint = Statistic.RequireBlueprint(stat);
            Statistic.AppendStatAdjustDescription(direct, stat, value, activated, percent);
            // The stock string overload discards both flags in English.
            Statistic.AppendStatAdjustDescription(typed, blueprint, value, chinese && activated, chinese && percent);
            Check(direct.ToString() == typed.ToString() && direct.Length > 0,
                "The string attribute helper diverged from the typed description: " + direct + " / " + typed);
        }
        var language = chinese ? "zh" : "en";
        var source = useWorkshop ? "reference" : "standalone";
        Console.WriteLine($"Equipment stats [{language}/{source}]: native direct helper, flat and percent descriptions, activation, inverse signs and zeros passed.");
    }

    private static void VerifyComplexEffectValues(bool chinese, Action<string, string, string> record)
    {
        foreach (var row in new[] {
            (Id: "Analgesia", Value: 1, Raw: "provides analgesia", Zh: "赋予镇痛"),
            (Id: "Analgesia", Value: 0, Raw: "inhibits analgesia", Zh: "抑制镇痛"),
            (Id: "CarryBonus", Value: -3, Raw: "-3 to carrying capacity", Zh: "负重上限 -3"),
            (Id: "CarryBonus", Value: 0, Raw: "0 to carrying capacity", Zh: "负重上限 0"),
            (Id: "CarryBonus", Value: 5, Raw: "+5 to carrying capacity", Zh: "负重上限 +5"),
            (Id: "UnknownProperty", Value: 5, Raw: "+5 to UnknownProperty", Zh: "+5 to UnknownProperty"),
        })
        {
            string shown = PropertyDescription.GetPropertyAdjustDescription(row.Id, row.Value);
            Check(shown == (chinese ? row.Zh : row.Raw), "Wrong property adjustment: " + shown);
            record("property detail", row.Id + "/" + row.Value, shown);
        }
        const string inverseProperty = "CarryBonus";
        bool addedInverse = !PropertyDescription.IsInverseBenefit(inverseProperty);
        if (addedInverse)
            PropertyDescription.InverseBenefitProperties.Add(inverseProperty);
        try
        {
            string inverted = PropertyDescription.GetPropertyAdjustDescription(inverseProperty, 5);
            Check(inverted == (chinese ? "负重上限 -5" : "-5 to carrying capacity"), "The original inverse benefit sign changed.");
            record("property detail", inverseProperty + "/inverse", inverted);
        }
        finally
        {
            if (addedInverse)
                PropertyDescription.InverseBenefitProperties.Remove(inverseProperty);
        }
        var blueprint = new StatisticBlueprint { Name = "DV", DisplayName = "DV", DisplayTitle = "DV" };
        string stat = "=stat.title= =stat.name=".StartReplace().SetArgument("stat", blueprint, Silent: true).ToString();
        Check(stat == (chinese ? "闪避值 闪避值" : "DV DV") && blueprint.DisplayName == "DV" && blueprint.DisplayTitle == "DV",
            "Statistic renderer changed its blueprint or prose: " + stat);
        var propertyEffect = new Adjusted("fixture|Property:Analgesia:1|Property:CarryBonus:-3|Property:BioScannerEquipped:0", 5);
        propertyEffect.ApplySpec();
        string propertyDetails = propertyEffect.GetDetails();
        Check(propertyDetails == (chinese ? "赋予镇痛\n负重上限 -3\n抑制生物扫描" :
            "provides analgesia\n-3 to carrying capacity\ninhibits bioscanning") && propertyEffect.DisplayName == "fixture",
            "The adjusted panel changed the original order, sign or boolean branches: " + propertyDetails);
        record("adjusted effects", "properties", propertyDetails);
        var initial = new Adjusted();
        Check(AbilityStatusText.EffectName(initial) == (chinese ? "{{g|已调整}}" : "{{g|adjusted}}"), "Wrong initial adjusted name.");
        foreach (int percent in new[] { 10, 30, 100 })
        {
            string raw = $"&Coverclocked {percent}%";
            string spec = raw + $"|Stat:Speed:{percent}|Animate:ColorString:&W|Animate:FirstFrame:20|Animate:LastFrame:27";
            var adjusted = new Adjusted(spec, 7, "effect-source");
            adjusted.ApplySpec();
            var copied = new Adjusted(adjusted);
            string expected = chinese ? $"&C超频 {percent}%" : raw;
            Check(AbilityStatusText.EffectName(adjusted) == expected && AbilityStatusText.EffectName(copied) == expected
                && copied.Duration == 7 && copied.SourceID == adjusted.SourceID && copied.StatAdjusts["Speed"] == percent
                && copied.DisplayName == raw && copied.Spec == spec && copied.AnimateFirstFrame == 20 && copied.AnimateLastFrame == 27,
                "Copying an adjusted effect changed its display, amount, duration or animation.");
        }
        var touch = new Adjusted("&mtouchkept|suppress|Stat:Willpower:3", 5);
        touch.ApplySpec();
        Check(AbilityStatusText.EffectName(new Adjusted(touch)) == (chinese ? "&m圣触庇护" : "&mtouchkept")
            && touch.StatAdjusts["Willpower"] == 3 && touch.SuppressInLookDisplay(), "Touchkept lost its suppressed state or name.");
        var creature = new GameObject();
        GC.SuppressFinalize(creature);
        creature.Statistics["Hitpoints"] = new Statistic(new StatisticBlueprint { Name = "Hitpoints", Minimum = 0 }) { _Value = 50 };
        const string golemSpec = "&Cmotivated|Stat:Speed:5|Mult:Hitpoints:20|Stat:Strength:3|Stat:Agility:3|Stat:Toughness:3|Stat:Intelligence:3|Stat:Willpower:3|Stat:Ego:3";
        var golem = new Adjusted(golemSpec, 7) { Object = creature };
        golem.ApplySpec();
        Check(AbilityStatusText.EffectName(golem) == (chinese ? "&C干劲十足" + StatusMark : "&Cmotivated")
            && golem.Spec == golemSpec && golem.DisplayName == "&Cmotivated" && golem.StatAdjusts["Hitpoints"] == 10,
            "Golem motivation did not retain its raw configuration or multiplier.");
        var unknown = new Adjusted("&Cmotivated|Stat:Ego:1", 4);
        unknown.ApplySpec();
        Check(AbilityStatusText.EffectName(unknown) == "&Cmotivated", "A custom motivation was translated using the golem label.");
        Console.WriteLine("Adjusted display: original property order, default, copied overclock, touchkept, and golem motivation.");
        var effectHelper = Assembly.GetExecutingAssembly().GetType("HallelujahJeff.QudZhWorkshopProbe.AbilityStatusText")
            .GetMethod("EffectDetails", PrivateStatic);
        foreach (int chance in new[] { 1, 75, 100 })
        {
            string raw = "Reflects incoming projectiles and thrown objects at a " + chance + "% chance.";
            var shield = new ProjectileReflectionShield { Chance = chance, Details = raw };
            string display = (string)effectHelper.Invoke(null, new object[] { shield });
            Check(display == (chinese ? "有 " + chance + "% 的概率反弹飞来的投射物和投掷物。" : raw)
                && shield.GetDetails() == display
                && XRL.World.Text.Delegates.EffectReplacers.Details(new XRL.World.Text.Delegates.VariableContext(), shield) == display
                && shield.Chance == chance && shield.Details == raw, "Reflection changed strength, direct details or localized text.");
            record("reflection", chance.ToString(), display);
        }
        foreach (string raw in new[] { "Reflects incoming projectiles and thrown objects at a 74% chance.", "{{W|Authored shield}}" })
        {
            var shield = new ProjectileReflectionShield { Chance = 75, Details = raw };
            Check(shield.GetDetails() == raw && shield.Details == raw, "An unrelated shield detail was overwritten.");
        }
        Console.WriteLine("Archived projectile reflection details: native variable and status panel, live chance, stored English and authored fallback.");
    }
}
