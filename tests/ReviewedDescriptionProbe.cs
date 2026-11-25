using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using HarmonyLib;
using XRL;
using XRL.Collections;
using XRL.Core;
using XRL.World;
using XRL.World.Anatomy;
using XRL.World.Effects;
using XRL.World.Parts;
using XRL.World.Text;

internal static partial class QuestPreviewProbe
{
    private static void VerifyReviewedDescriptions(bool chinese, string catalog)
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
            VerifyInspectionEntries(chinese, catalog, Actor);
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
        internal int Calls;

        public override bool HandleEvent(GetCyberneticsBehaviorDescriptionEvent e)
        {
            Calls++;
            if (Replacement != null)
                e.Description = Replacement;
            e.Add("{{C|Additional implant feature.}}");
            return true;
        }
    }

    private static void VerifyInspectionEntries(bool chinese, string catalog, Func<string, string, GameObject> Actor)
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
}
