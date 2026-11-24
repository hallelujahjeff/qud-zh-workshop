using System;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using HarmonyLib;
using XRL;
using XRL.Collections;
using XRL.World;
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
            System.Console.WriteLine($"Reviewed descriptions: {rows.Count} original craft previews and inspections, five pronoun sets and ownership forms.");
        }
        finally
        {
            Gender.Genders = prior;
        }
    }
}
