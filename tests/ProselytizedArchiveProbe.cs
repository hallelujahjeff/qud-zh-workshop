using System;
using System.IO;
using System.Linq;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using Qud.API;
using XRL;
using XRL.World.Effects;

internal static partial class QuestPreviewProbe
{
    private static void VerifyProselytizedArchive(bool chinese, string catalog, string gameData, string directory)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        bool checkedInputs = false;
        WithStandaloneHistorySpice(chinese, catalog, gameData, directory, (_, mod) =>
            WithProbeStringLayer(chinese, () => new[] { standalone }, () =>
            {
                VerifyProselytizedJournalInputs(chinese);
                checkedInputs = true;
            }, mod, standaloneOnly: true));
        Check(checkedInputs, "Proselytized journal requires the standalone history vocabulary.");
        Console.WriteLine("Archived proselytized journal: original accomplishment bindings, Chinese date and names, and deferred wedding history.");
    }

    private static void VerifyProselytizedJournalInputs(bool chinese)
    {
        var apply = AccessTools.DeclaredMethod(typeof(Proselytized), nameof(Proselytized.Apply));
        var code = PatchProcessor.GetCurrentInstructions(apply);
        var journal = AccessTools.DeclaredMethod(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment));
        var patch = typeof(ProselytizedArchivePatch);
        var calls = new[]
        {
            AccessTools.DeclaredMethod(patch, nameof(ProselytizedArchivePatch.Record)),
            AccessTools.DeclaredMethod(patch, nameof(ProselytizedArchivePatch.Mural)),
            AccessTools.DeclaredMethod(patch, nameof(ProselytizedArchivePatch.Gospel)),
            journal,
        };
        int[] indices = calls.Select(call => code.FindIndex(op => op.Calls(call))).ToArray();
        Check(indices.All(i => i >= 0) && indices.SequenceEqual(indices.OrderBy(i => i))
            && calls.All(call => code.Count(op => op.Calls(call)) == 1),
            "The original proselytize branch does not emit all three localized fields in order.");

        string target = chinese ? "a {{C|芦苇人}}〔本轮〕" : "a {{C|reed person}}";
        string strippedTarget = chinese ? "a 芦苇人" : "a reed person";
        string faction = chinese ? "{{Y|芦苇族}}〔本轮〕" : "{{Y|reed folk}}";
        string possessive = chinese ? "his" : "their";
        string day = chinese ? "9" : "9th";
        string month = chinese ? "晶裂" : "Crackle";
        var mural = new[]
        {
            "Few were possessed of such potent charm as =name=, who -- on the ", day, " of ", month, " -- bent the will of ",
            strippedTarget, " with mere words.",
        };
        var gospel = new[]
        {
            "<spice.elements.", "glass", ".weddingConditions.!random.capitalize>, =name= cemented ", possessive, " friendship with ",
            faction, " by marrying ", target, ".",
        };
        string shown = ProselytizedArchivePatch.Record("You convinced ", target, " to join your cause.");
        string shownMural = ProselytizedArchivePatch.Mural(mural);
        string shownGospel = ProselytizedArchivePatch.Gospel(gospel);
        Check(chinese
            ? shown == "你说服了{{C|芦苇人}}加入你的事业。" + StatusMark
                && shownMural == "鲜有人有=name=那样的魅力。就在晶裂月9日，寥寥几句话便说服了芦苇人。" + StatusMark
                && shownGospel == "<spice.nativeTemplateReview.elements.glass.weddingConditions.!random.capitalize>，=name=与{{C|芦苇人}}成婚，由此加深了与{{Y|芦苇族}}的友谊。" + StatusMark
            : shown == "You convinced " + target + " to join your cause." && shownMural == string.Concat(mural)
                && shownGospel == string.Concat(gospel),
            "Proselytize changed the original date, deferred player name or wedding condition: " + shown + " / " + shownMural + " / " + shownGospel);
    }
}
