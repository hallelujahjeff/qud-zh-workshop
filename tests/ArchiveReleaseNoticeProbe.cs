using System;
using System.IO;
using System.Linq;
using System.Reflection;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using XRL;
using XRL.Language;
using XRL.World;
using XRL.World.Parts;
using XRL.World.Text;

internal static partial class QuestPreviewProbe
{
    private static void VerifyArchivedLatchReleaseTemplates(bool chinese, string catalog)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        var locale = Blank<ModInfo>();
        locale.ID = ScopedStringLoadPatch.ModId;
        WithProbeStringLayer(chinese, () => new[] { standalone, catalog }, () =>
        {
            var release = AccessTools.DeclaredMethod(typeof(LatchesOn), nameof(LatchesOn.HandleEvent), new[] { typeof(UnequippedEvent) });
            var emit = AccessTools.DeclaredMethod(typeof(ReplaceBuilder), nameof(ReplaceBuilder.EmitMessage),
                new[] { typeof(GameObject), typeof(char), typeof(bool), typeof(bool), typeof(bool),
                    typeof(GameObject), typeof(GameObject), typeof(string) });
            var code = PatchProcessor.GetCurrentInstructions(release);
            Check(code.Count(op => op.Calls(emit)) == 4, "The original four latch release messages lost their delivery sites.");

            const string prefix = "LatchesOn ";
            var weapon = CookbookObject("Latch fixture blade", chinese ? "{{Y|倒钩刀}}" : "{{Y|hooked blade}}");
            var holder = CookbookObject("Latch fixture holder", chinese ? "{{G|旅者}}" : "{{G|traveler}}");
            var victim = CookbookObject("Latch fixture victim", chinese ? "{{M|守卫}}" : "{{M|guard}}");
            weapon.GenderName = holder.GenderName = victim.GenderName = "neuter";
            foreach (var (scope, clause, caughtPlayer, dynamicName, expected) in new[]
            {
                ("YouReleasedLatchedThing",
                    "Since =subject.does:are= still latched onto =object.the.name=, releasing =subject.them= leaves =subject.them= in =object.their= possession!",
                    false, false, "=subject.name=仍死死咬住=object.name=。你一松手，它就归对方了！"),
                ("SomeoneReleasesItWhenLatchedOnToYou ItHasProperName",
                    "Since =subject.does:are= still latched onto you, =object.the.name= releasing =subject.them= leaves =subject.them= in your possession!",
                    true, true, "=subject.name=仍死死咬住你。=object.name=一松手，它就归你了！"),
                ("SomeoneReleasesItWhenLatchedOnToYou NotProperName",
                    "Since =subject.does:are= still latched onto you, =object.their= releasing =subject.them= leaves =subject.them= in your possession!",
                    true, false, "=subject.name=仍死死咬住你。=object.name=一松手，它就归你了！"),
                ("Unequipped ThirdParty",
                    "Since =subject.does:are= still latched onto =object.the.name=, =actor.the.name= releasing =subject.them= leaves =subject.them= in =object.the.name's:withTitles= possession!",
                    false, false, "=subject.name=仍死死咬住=object.name=。=actor.name=一松手，它便留在了对方身上！"),
            })
            {
                string context = prefix + scope;
                int index = code.FindIndex(op => op.LoadsConstant(context));
                Check(index >= 0 && code[index + 1].LoadsConstant(clause)
                    && code[index + 2].operand is MethodInfo lookup && lookup.Name == "_T"
                    && code.Skip(index + 3).Take(32).Count(op => op.Calls(emit)) == 1,
                    "A latch release template no longer feeds its original native delivery: " + context);
                weapon.SetIntProperty("ProperNoun", dynamicName ? 1 : 0);
                string Render(ReplaceBuilder builder) => builder.SetSubject(weapon).SetObject(caughtPlayer ? holder : victim)
                    .SetArgument(caughtPlayer ? "latchedonto" : "actor", caughtPlayer ? victim : holder).ToString();
                string text = Render(Strings._T(context, clause));
                Check(text == Render((chinese ? expected : clause).StartReplace())
                    && (!chinese || (!text.Contains("Since", StringComparison.Ordinal) && !text.Contains("=subject", StringComparison.Ordinal))),
                    "A latch release used a stale template, role, color, or pronoun: " + context + " / " + text);
            }
        }, locale, standaloneOnly: true);
        Console.WriteLine("Archived latch releases: four native delivery sites, exact scoped frames, colored roles and English.");
    }
}
