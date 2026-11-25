using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using HarmonyLib;
using XRL;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Core;
using XRL.World;
using XRL.World.Anatomy;
using XRL.World.Effects;
using XRL.World.Parts;
using XRL.World.Skills;
using XRL.World.Text;

internal static partial class QuestPreviewProbe
{
    private static void VerifyReviewedDescriptions(bool chinese, string catalog, string stock)
    {
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        const string scope = "QudNativeReview Description Short";
        var patch = AccessTools.TypeByName(ns + "DescriptionDisplayPatch");
        if (patch == null)
            return;
        var call = AccessTools.Method(patch, "Project");
        Check(PatchProcessor.GetCurrentInstructions(AccessTools.Method(typeof(Description), nameof(Description.GetShortDescription)))
            .Count(op => op.Calls(call)) == 3, "Both unknown description branches and the known branch must bind.");
        var rows = XDocument.Load(catalog).Descendants("string").Where(node => (string)node.Attribute("Context") == scope)
            .ToDictionary(node => (string)node.Attribute("ID"), node => (string)node.Attribute("Value"));
        Check(rows.Count == 322, "The verified descriptions did not all enter the preview.");
        var prior = Gender.Genders;
        GameObject Actor(string name, string gender)
        {
            var result = new GameObject { Render = new Render { DisplayName = name }, GenderName = gender, PronounSetName = "" };
            GC.SuppressFinalize(result);
            result.SetBlueprint(new GameObjectBlueprint { Name = name });
            result.SetIntProperty("ProperNoun", 1);
            return result;
        }
        try
        {
            Gender.Genders = new StringMap<Gender> { ["neuter"] = prior["neuter"] };
            foreach (var (key, subject, obj, possessive, term, multiple, expected) in new[] {
                ("man", "he", "him", "his", "man", false, "他/他/他的/男子/这位"),
                ("woman", "she", "her", "her", "woman", false, "她/她/她的/女子/这位"),
                ("animal", "it", "it", "its", "person", false, "它/它/它的/人/这位"),
                ("they", "they", "them", "their", "person", false, "其人/其人/其/人/这位"),
                ("plural", "they", "them", "their", "people", true, "他们/他们/他们的/人/这些"),
            })
            {
                Gender.Genders[key] = new Gender(key, _Plural: multiple, _Subjective: subject, _Objective: obj,
                    _PossessiveAdjective: possessive, _PersonTerm: term);
                var actor = Actor("Fixture", key);
                const string raw = "=pronouns.Subjective=/=pronouns.objective=/=pronouns.Possessive=/=pronouns.personTerm=/=pronouns.This=";
                string tagged = raw.Replace("=/", ":reviewZhDescription=/").Replace("This=", "This:reviewZhDescription=");
                string original = GameText.VariableReplace(raw, actor);
                Check(original.StartsWith(char.ToUpperInvariant(subject[0]) + subject.Substring(1) + "/" + obj + "/" + char.ToUpperInvariant(possessive[0])
                        + possessive.Substring(1) + "/", StringComparison.Ordinal)
                    && GameText.VariableReplace(tagged, actor) == (chinese ? expected : original),
                    "A description pronoun failed its marked or original form: " + GameText.VariableReplace(tagged, actor));
            }

            var subjectActor = Actor("{{G|巡守}}", "woman");
            var description = new Description { ParentObject = subjectActor };
            foreach (var (raw, reviewed) in rows)
            {
                description._Short = raw;
                string preview = description.GetShortDescription(AsIfKnown: true, NoConfusion: true, Context: "Tinkering");
                string expected = GameText.VariableReplace(chinese ? reviewed : raw, subjectActor);
                Check(preview == expected && description._Short == raw, "The original craft preview or stored description changed.");
                if (chinese)
                {
                    Check(preview.EndsWith(StatusMark, StringComparison.Ordinal) && !preview.Contains("reviewZhDescription")
                        && !Regex.IsMatch(preview, @"\b(?:she|her|him|his|it|its|herself|himself|itself|yourself)\b",
                            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant),
                        "A reviewed description retained an English pronoun or an unresolved placeholder: " + preview);
                }
                Check(description.GetLongDescription() == expected
                    && description.GetShortDescription() == GameText.VariableReplace(raw, subjectActor),
                    "Inspect did not follow its display scope or changed an unscoped read.");
            }
            description._Short = "A player-authored description.";
            Check(description.GetLongDescription() == description._Short, "An unrelated description was changed.");

            string Replace(string frame, string value) => frame.StartReplace().SetArgument("text", value).ToString();
            foreach (var (raw, expected) in new[] {
                ("Your {{y|罗盘}}", "你的{{y|罗盘}}"), ("his {{y|罗盘}}", "他的{{y|罗盘}}"),
                ("her {{y|罗盘}}", "她的{{y|罗盘}}"), ("its {{y|罗盘}}", "它的{{y|罗盘}}"),
                ("their {{y|罗盘}}", "其{{y|罗盘}}"), ("our {{y|罗盘}}", "我们的{{y|罗盘}}"),
                ("the {{G|守卫's}} {{y|罗盘}}", "{{G|守卫的}}{{y|罗盘}}"),
                ("{{G|狱卒s’}} {{y|罗盘}}", "{{G|狱卒s的}}{{y|罗盘}}"),
            })
            {
                if (chinese)
                    Check(Replace("=text|reviewZhOwnedReference=", raw) == expected, "An ownership name lost its color or noun: " + raw);
            }
            if (chinese)
            {
                Check(Replace("=text|reviewZhPossessive=", "{{G|守卫's}}") == "{{G|守卫的}}"
                    && Replace("=text|reviewZhPossessive=", "His") == "他的"
                    && Replace("=text|reviewZhPossessive=", "the") == "",
                    "The article-like owner fragment leaked an English form.");
                var held = Actor("{{Y|石筹}}", "animal");
                held.Physics = new Physics { ParentObject = held, InInventory = subjectActor };
                string owner = "=subject.reviewZhMessageSubject=".StartReplace().SetSubject(held).ToString();
                Check(owner == "{{G|巡守}}的{{Y|石筹}}", "An owned message subject lost its owner or colored item name: " + owner);
            }
            VerifyInspectionEntries(chinese, catalog, stock, Actor);
            System.Console.WriteLine($"Reviewed descriptions: {rows.Count} original craft previews and inspections, five pronoun sets and ownership forms.");
        }
        finally
        {
            Gender.Genders = prior;
        }
    }

    private sealed class InspectionFixtureEffect : Effect
    {
        internal string Text;
        internal bool Hidden;
        internal int Reads;
        public override bool SuppressInLookDisplay() => Hidden;
        public override string GetDescription() { Reads++; return Text; }
    }

    private sealed class ImplantDescriptionFixture : IPart
    {
        internal string Replacement;
        internal string AdditionalText = "{{C|Additional implant feature.}}";
        internal int Calls;

        public override bool HandleEvent(GetCyberneticsBehaviorDescriptionEvent e)
        {
            Calls++;
            if (Replacement != null)
                e.Description = Replacement;
            e.Add(AdditionalText);
            return true;
        }
    }

    private sealed class ImplantComputeFixture : IPart
    {
        internal int Amount;
        internal int Calls;
        public override int Priority => int.MinValue;

        public override bool HandleEvent(GetAvailableComputePowerEvent e)
        {
            Calls++;
            e.Amount += Amount;
            return true;
        }
    }

    private static void VerifyInspectionEntries(bool chinese, string catalog, string stock, Func<string, string, GameObject> Actor)
    {
        const string scope = "QudL10n.ItemEquipment.CyberneticBehavior.";
        var entries = XDocument.Load(catalog).Descendants("string").Where(node =>
            ((string)node.Attribute("Context"))?.StartsWith(scope, StringComparison.Ordinal) == true).ToArray();
        if (entries.Length == 0)
            return;
        Check(entries.Length == 77, "Expected all 77 verified implant behavior bases.");
        var target = AccessTools.Method(typeof(CyberneticsBaseItem), nameof(CyberneticsBaseItem.HandleEvent), new[] { typeof(GetShortDescriptionEvent) });
        var patch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.ImplantBehaviorDescriptionPatch");
        Check(PatchProcessor.GetCurrentInstructions(target).Count(op => op.Calls(AccessTools.Method(patch, "Project"))) == 1,
            "Implant display did not bind to the original behavior event result.");

        var creature = Actor(chinese ? "巡守" : "guard", "male");
        var gender = new Gender("male");
        Gender.Genders[gender.Name] = gender;
        var body = new Body { ParentObject = creature };
        var feature = Actor(chinese ? "{{G|角}}" : "{{G|horn}}", "neuter");
        feature.SetIntProperty("ShowAsPhysicalFeature", 1);
        var item = Actor(chinese ? "{{y|披肩}}" : "{{y|shawl}}", "neuter");
        body._Body = new BodyPart { Type = "Body", ParentBody = body, _Equipped = feature, Parts = new List<BodyPart> {
            new BodyPart { Type = "Back", ParentBody = body, _Equipped = item },
        } };
        creature.Body = body;
        var known = new Trance { Object = creature };
        var hidden = new InspectionFixtureEffect { Text = "Hidden effect text", Hidden = true };
        var empty = new InspectionFixtureEffect { Text = "" };
        var foreign = new InspectionFixtureEffect { Text = "{{C|Custom effect text}}" };
        creature.Effects.Add(known);
        creature.Effects.Add(hidden);
        creature.Effects.Add(empty);
        creature.Effects.Add(foreign);
        var description = new Description { ParentObject = creature, _Short = "Fixture description." };
        bool oldDisplay = Gender.EnableDisplay;
        try
        {
            Gender.EnableDisplay = true;
            string result = description.GetLongDescription();
            string genderText = chinese ? "性别：男性" + StatusMark : "Gender: male";
            string features = chinese ? "体貌特征：" : "Physical Features: ";
            string equipped = chinese ? "已装备：" : "Equipped: ";
            string effect = chinese ? "神游恍惚" + StatusMark : "entranced";
            int[] offsets = new[] { genderText, features, equipped, effect, foreign.Text }
                .Select(text => result.IndexOf(text, StringComparison.Ordinal)).ToArray();
            Check(offsets.All(i => i >= 0) && offsets.SequenceEqual(offsets.OrderBy(i => i))
                && result.Contains(feature.Render.DisplayName) && result.Contains(item.Render.DisplayName)
                && !result.Contains(hidden.Text) && hidden.Reads == 0 && empty.Reads == 1 && foreign.Reads == 1,
                "Inspect changed the order, visibility, markup or original call count: " + result);
            gender.Generated = true;
            Check(description.GetLongDescription().Contains(chinese ? "性别：male" + StatusMark : genderText),
                "Inspect renamed a generated gender label.");
            Gender.EnableDisplay = false;
            Check(!description.GetLongDescription().Contains(chinese ? "性别：" : "Gender:"), "Inspect showed a disabled gender line.");
            Gender.EnableDisplay = true;
            creature.SetIntProperty("HideCon", 1);
            result = description.GetLongDescription();
            Check(!result.Contains(features) && !result.Contains(equipped) && !result.Contains(chinese ? "性别：" : "Gender:") && result.Contains(effect),
                "Inspect violated the original body visibility gate.");
        }
        finally
        {
            Gender.EnableDisplay = oldDisplay;
        }

        string RenderImplant(CyberneticsBaseItem implant)
        {
            var e = new GetShortDescriptionEvent { Object = implant.ParentObject };
            Check(implant.HandleEvent(e), "The original implant description event changed its result.");
            return e.Postfix.ToString();
        }
        foreach (var row in entries)
        {
            string blueprint = ((string)row.Attribute("Context"))[scope.Length..];
            string raw = (string)row.Attribute("ID");
            string display = (string)row.Attribute("Value");
            var implant = new CyberneticsBaseItem { ParentObject = Actor(blueprint, "neuter"), BehaviorDescription = raw, Cost = 3 };
            Check(RenderImplant(implant).StartsWith("\n{{rules|" + (chinese ? display + raw[raw.TrimEnd('\r', '\n').Length..] : raw) + "}}", StringComparison.Ordinal)
                && implant.BehaviorDescription == raw, "Original implant behavior did not match its reviewed blueprint and text: " + blueprint);
        }

        var different = Actor("CherubicVisage", "neuter");
        different.SetIntProperty("ProperNoun", 0);
        different.Physics = new Physics { ParentObject = different };
        different.GetBlueprint().Tags.Add("CyberneticsDestroyOnRemoval", "true");
        var part = new CyberneticsBaseItem { ParentObject = different, BehaviorDescription = "+1 Ego", Cost = 3 };
        var extension = new ImplantDescriptionFixture { ParentObject = different };
        different.AddPart(extension, DoRegistration: false);
        different.RegisterEvent(extension, PooledEvent<GetCyberneticsBehaviorDescriptionEvent>.ID);
        part.Slots = "Body,Head,Back,Face,Feet,Hands,Arm";
        string text = RenderImplant(part);
        Check(text.Contains(chinese ? "可植入部位：躯干、头部、背部、面部、双脚、双手、手臂" + StatusMark
                    : "Target body parts: Body, Head, Back, Face, Feet, Hands, Arm")
            && text.Contains(chinese ? "所需许可点数：3" + StatusMark : "License points: 3")
            && text.Contains(chinese ? "卸除即毁。" + StatusMark : "Destroyed when uninstalled.")
            && text.Contains(chinese ? "仅兼容真裔基因型" + StatusMark : "Only compatible with True Kin genotypes")
            && text.Contains((chinese ? "+1 自我" + StatusMark : "+1 Ego") + "\n{{C|Additional implant feature.}}")
            && extension.Calls == 1 && part.Slots == "Body,Head,Back,Face,Feet,Hands,Arm",
            "Implant rules lost a slot, cost, suffix, markup or original event count: " + text);
        extension.Replacement = "Replacement implant text";
        part.Slots = "Face";
        text = RenderImplant(part);
        Check(text.Contains("Replacement implant text\n{{C|Additional implant feature.}}") && !text.Contains("+1")
            && text.Contains(chinese ? "可植入部位：面部" + StatusMark : "Target body parts: Face"),
            "The original event replaced the description, but inspect changed it or lost the single slot: " + text);
        part.Slots = "";
        Check(!RenderImplant(part).Contains(chinese ? "可植入部位：" : "Target body parts:"), "An implant with no slot acquired a slot line.");
        var name = new GetDisplayNameEvent { Object = different, AsIfKnown = true };
        name.DB.AddBase("fixture");
        name.AddAdjective("before", 20);
        part.HandleEvent(name);
        name.AddAdjective("after", 60);
        Check(name.DB.ToString().Contains(chinese ? "before [{{W|义体" + StatusMark + "}}] - after" : "before [{{W|Implant}}] - after"),
            "The implant prefix lost its label, color or original order: " + name.DB);
        VerifyDynamicImplants(chinese, catalog, stock, Actor, RenderImplant);

        var game = XRLCore.Core.Game;
        var oldState = game.StringGameState;
        try
        {
            game.StringGameState = new Dictionary<string, string>();
            foreach (bool painted in new[] { false, true })
            foreach (bool unknown in new[] { false, true })
            foreach (bool marred in new[] { false, true })
            {
                game.StringGameState["SultanTerm"] = unknown ? "freeholder" : "sultan";
                string story = marred ? null : chinese ? "{{Y|他修好了一座桥。}}〔本轮〕" : "{{Y|He repaired a bridge.}}";
                IPart decoration = painted ? new ModPainted { ParentObject = different, Sultan = "Resheph", Painting = story }
                    : new ModEngraved { ParentObject = different, Sultan = "Resheph", Engraving = story };
                IShortDescriptionEvent e;
                if (unknown)
                {
                    var evt = new GetUnknownShortDescriptionEvent { Object = different };
                    decoration.HandleEvent(evt);
                    e = evt;
                }
                else
                {
                    var evt = new GetShortDescriptionEvent { Object = different };
                    decoration.HandleEvent(evt);
                    e = evt;
                }
                string heading = chinese ? painted ? "彩绘：" : "镌刻：" : painted ? "Painted:" : "Engraved:";
                string owner = chinese ? (unknown ? "自由民" : "苏丹") + "{{magenta|雷谢夫}}" : (unknown ? "freeholder" : "sultan") + " {{magenta|Resheph}}";
                string scene = marred ? chinese ? "〈因磨损已无法辨认〉" : "<marred and unreadable>"
                    : chinese ? "{{Y|他修好了一座桥。}}" : story;
                text = e.Postfix.ToString();
                Check(text.StartsWith("\n{{rules|" + heading, StringComparison.Ordinal) && text.Contains(owner)
                    && text.Contains("\n\n" + scene + (chinese ? StatusMark : "") + "}}") && !text.Contains("〔本轮〕"),
                    "A known or unknown decoration lost its historic term, credited name, story or color: " + text);
            }
        }
        finally
        {
            game.StringGameState = oldState;
        }
        System.Console.WriteLine("Inspect additions: 77 implant behavior descriptions, seven body slots, effect ordering, gender and eight historic decorations.");
    }

    private static void VerifyDynamicImplants(bool chinese, string catalog, string stock, Func<string, string, GameObject> Actor,
        Func<CyberneticsBaseItem, string> render)
    {
        const string scope = "QudL10n.ItemEquipment.CyberneticRules";
        if (!XDocument.Load(catalog).Descendants("string").Any(node => (string)node.Attribute("Context") == scope))
            return;
        var wearer = Actor("Fixture wearer", "neuter");
        wearer.Physics = new Physics { ParentObject = wearer };
        var power = new ImplantComputeFixture { ParentObject = wearer };
        wearer.AddPart(power, DoRegistration: false);
        wearer.RegisterEvent(power, SingletonEvent<GetAvailableComputePowerEvent>.ID);
        int id = PooledEvent<GetCyberneticsBehaviorDescriptionEvent>.ID;
        var cascade = AccessTools.Field(typeof(GameObject), "PartsCascade");
        var part = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.ImplantStasisDescriptionPatch");
        foreach (var (method, adapter) in new[] {
            (AccessTools.Method(typeof(CyberneticsStasisArena), nameof(CyberneticsStasisArena.HandleEvent), new[] { typeof(GetCyberneticsBehaviorDescriptionEvent) }), "Arena"),
            (AccessTools.Method(typeof(CyberneticsStasisEntangler), nameof(CyberneticsStasisEntangler.GetBehaviorDescription)), "Entangler"),
        })
            Check(PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(AccessTools.Method(part, adapter))) == 1,
                "The original stasis display did not bind: " + method);

        CyberneticsBaseItem Build(IPart producer, bool installed = false)
        {
            var item = Actor(producer.GetType().Name, "neuter");
            item.Physics = new Physics { ParentObject = item };
            var implant = new CyberneticsBaseItem { ParentObject = item, ImplantedOn = installed ? wearer : null, BehaviorDescription = "Fixture base." };
            item.AddPart(implant, DoRegistration: false);
            producer.ParentObject = item;
            item.AddPart(producer, DoRegistration: false);
            item.RegisterEvent(producer, id);
            cascade.SetValue(item, 0);
            return implant;
        }

        void VerifyLine(CyberneticsBaseItem implant, string expected, bool append)
        {
            string result = render(implant);
            Check(result.StartsWith("\n{{rules|" + (append ? "Fixture base.\n" : "") + expected + "}}", StringComparison.Ordinal)
                && implant.BehaviorDescription == "Fixture base.", "The original implant event produced a wrong description: " + result);
        }

        foreach (var (category, label) in new[] { ("ammo and energy cells", "弹药与电池"), ("pistols", "手枪"), ("rifles", "步枪"),
            ("melee weapons", "近战武器"), ("grenades", "手榴弹"), ("tonics", "药剂"), ("utility", "实用道具"),
            ("armor", "护甲"), ("heavy weapons", "重型武器") })
        foreach (var (max, tier, localized) in new[] { (3, "low tier", "低阶"), (5, "mid tier", "中阶"), (7, "high tier", "高阶") })
        foreach (bool append in new[] { false, true })
        {
            var producer = new CyberneticsSchemasoft { Category = category, MaxTier = max, AddOn = append };
            VerifyLine(Build(producer), chinese ? $"你将获得{label}类别的全部图纸，最高可到{localized}。" + StatusMark
                : $"You gain access to every schematic of {tier} {category}.", append);
        }
        VerifyLine(Build(new CyberneticsSchemasoft { Category = "custom fixture", MaxTier = 5 }),
            "You gain access to every schematic of mid tier custom fixture.", false);

        var factoryField = AccessTools.Field(typeof(SkillFactory), "_Factory");
        var originalFactory = factoryField.GetValue(null);
        try
        {
            var factory = (SkillFactory)Activator.CreateInstance(typeof(SkillFactory), nonPublic: true);
            factory.SkillByClass.Add("FixtureTree", new SkillEntry { Name = "Rifles", BaseDisplayName = chinese ? "步枪" : null });
            factory.PowersByClass.Add("FixtureSingle", new PowerEntry { Name = "Tinker I" });
            factoryField.SetValue(null, factory);
            foreach (bool append in new[] { false, true })
            {
                foreach (bool tree in new[] { false, true })
                {
                    IPart producer = tree ? new CyberneticsTreeSkillsoft { Skill = "FixtureTree", AddOn = append }
                        : new CyberneticsSingleSkillsoft { Skill = "FixtureSingle", AddOn = append };
                    string raw = tree ? "You gain access to the Rifles skill tree." : "You gain the skill Tinker I.";
                    var implant = Build(producer);
                    if (append)
                    {
                        var duplicate = new ImplantDescriptionFixture { ParentObject = implant.ParentObject, AdditionalText = raw };
                        implant.ParentObject.AddPart(duplicate, DoRegistration: false);
                        implant.ParentObject.RegisterEvent(duplicate, id);
                    }
                    VerifyLine(implant, !chinese ? raw : tree ? "你获得「步枪」技能树的全部技能。" + StatusMark
                        : "你获得一项技能：工匠 I。" + StatusMark, append);
                }
            }
            VerifyLine(Build(new CyberneticsSingleSkillsoft { Skill = "UnknownFixtureSkill" }),
                "You gain the skill UnknownFixtureSkill.", false);
        }
        finally
        {
            factoryField.SetValue(null, originalFactory);
        }

        var statMap = (StringMap<StatisticBlueprint>)AccessTools.Field(typeof(IFactory<StatisticBlueprint>), "Valid").GetValue(null);
        var statTerms = new[] { ("Agility", "敏捷"), ("MoveSpeed", "移动速度"), ("Strength", "力量"), ("Toughness", "体质"),
            ("Willpower", "意志"), ("Ego", "自我"), ("AV", "护甲值"), ("DV", "闪避值"), ("Hitpoints", "生命值"),
            ("AcidResistance", "酸蚀抗性"), ("ColdResistance", "寒冷抗性"), ("ElectricResistance", "电击抗性"), ("HeatResistance", "高温抗性") };
        var priorStats = statTerms.Select(term => statMap.TryGetValue(term.Item1, out var stat) ? stat : null).ToArray();
        var statsXml = XElement.Load(Path.Combine(stock, "Statistics.xml")).Elements("statistic")
            .ToDictionary(node => (string)node.Attribute("Name"));
        try
        {
            foreach (var (key, _) in statTerms)
            {
                var node = statsXml[key];
                statMap[key] = new StatisticBlueprint { Name = key, DisplayTitle = (string)node.Element("displayTitle") ?? key,
                    Inverse = (bool?)node.Element("inverse") ?? false };
            }
            string settings = string.Join(";", statTerms.Select(term => term.Item1 + (term.Item1 == "MoveSpeed" ? ":-10" : ":2"))) + ";malformed";
            foreach (bool append in new[] { false, true })
            {
                var modifier = Build(new CyberneticsStatModifier { Stats = settings, AddOn = append }, installed: !append);
                string result = render(modifier);
                int[] order = statTerms.Select(term => result.IndexOf(chinese ? term.Item2 : statMap[term.Item1].DisplayTitle,
                    StringComparison.Ordinal)).ToArray();
                int error = result.IndexOf(chinese ? "【属性配置有误：malformed】" + StatusMark : "[error in malformed]", StringComparison.Ordinal);
                Check(order[0] >= 0 && order.Zip(order.Skip(1), (a, b) => a < b).All(inOrder => inOrder)
                    && error > order[^1] && result.Contains("+2") && result.Contains("+10")
                    && result.Contains("Fixture base.") == append, "Attribute adjustment lost its label, inverse sign or original order: " + result);
            }
        }
        finally
        {
            for (int i = 0; i < statTerms.Length; i++)
                if (priorStats[i] == null)
                    statMap.Remove(statTerms[i].Item1);
                else
                    statMap[statTerms[i].Item1] = priorStats[i];
        }

        VerifyLine(Build(new CyberneticsSocialCoprocessor()), "Fixture base.", false);
        var social = Build(new CyberneticsSocialCoprocessor(), installed: true);
        foreach (int amount in new[] { 0, 100 })
        {
            power.Amount = amount;
            power.Calls = 0;
            string result = render(social);
            int reputation = CyberneticsSocialCoprocessor.BASE_WATER_RITUAL_REPUTATION_BONUS * (100 + amount) / 100;
            int reduction = 20 * (100 + amount) / 100;
            int proselytize = (100 + amount) / 100;
            Check(result.Contains(chinese ? $"额外获得 {reputation} 点声望" : $"extra {reputation} reputation")
                && result.Contains(reduction + "%") && result.Contains(chinese ? $"多向 {proselytize} 个生物布道。"
                    : $"{proselytize} additional creature" + (proselytize == 1 ? "" : "s"))
                && !result.Contains("Fixture base.") && power.Calls == 4, "Social coprocessor changed its computed arguments: " + result + " / " + power.Calls);
        }

        foreach (bool arena in new[] { false, true })
        foreach (var (dice, amount) in new[] { ("1", 0), ("1d3", 30) })
        {
            power.Amount = amount;
            power.Calls = 0;
            IPart producer = arena ? new CyberneticsStasisArena { BaseCooldown = 60, BaseDuration = dice, BaseExclusionSize = 5 }
                : new CyberneticsStasisEntangler { BaseCooldown = 60, BaseDuration = dice };
            var implant = Build(producer, installed: true);
            int cooldown = 60 * (100 - amount / 2) / 100;
            int min = arena && amount != 0 ? 9 : 1;
            int max = amount == 0 ? 1 : arena ? 15 : 3;
            int exclusion = 5 + amount / 5;
            string result = render(implant);
            string duration = chinese ? (min == max ? $"{min} 回合。" : $"{min} 至 {max} 回合。")
                : min == max ? "1 turn." : $"{min}-{max} turns.";
            Check(result.Contains(chinese ? $"主动能力。冷却 {cooldown} 回合。" : $"Activated. Cooldown {cooldown}.")
                && result.Contains(duration) && !result.Contains("Fixture base.") && power.Calls == 1
                && (!arena || result.Contains(chinese ? $"最多 {exclusion} 格" : $"up to {exclusion} squares")),
                "A stasis description lost its original computed values: " + result + " / " + power.Calls);
        }
        System.Console.WriteLine("Dynamic implants: 54 schematic cases, skill software, 13 native attributes in two modes, social power, four stasis branches and original event order.");
    }
}
