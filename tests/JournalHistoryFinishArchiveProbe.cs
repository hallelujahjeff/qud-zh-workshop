using System.Collections.Generic;
using System.Linq;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using Qud.API;
using XRL;
using XRL.Collections;
using XRL.Core;
using XRL.World;

internal static partial class QuestPreviewProbe
{
    private static void VerifyJournalHistoryFinishArchive(bool chinese)
    {
        var add = AccessTools.DeclaredMethod(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment));
        var finish = AccessTools.DeclaredMethod(typeof(JournalHistoryFinishArchivePatch), nameof(JournalHistoryFinishArchivePatch.Finish));
        var code = PatchProcessor.GetCurrentInstructions(add);
        int[] calls = code.Select((op, index) => (op, index)).Where(site => site.op.Calls(finish))
            .Select(site => site.index).ToArray();
        var muralField = AccessTools.DeclaredField(typeof(JournalAccomplishment), nameof(JournalAccomplishment.MuralText));
        var gospelField = AccessTools.DeclaredField(typeof(JournalAccomplishment), nameof(JournalAccomplishment.GospelText));
        Check(calls.Length == 2 && code[calls[0] + 1].StoresField(muralField) && code[calls[1] + 1].StoresField(gospelField),
            "The native history finisher left the original mural and gospel stores.");

        var oldCore = XRLCore.Core;
        var oldEntries = JournalAPI.Accomplishments;
        var oldIds = JournalAPI.NotesByID;
        bool oldSorting = JournalAPI.sorting;
        var core = Blank<XRLCore>();
        var game = core.Game = Blank<XRLGame>();
        game.RegisteredEvents = EventRegistry.Get();
        game.Player = new GamePlayer { _Body = CookbookObject("Fixture Archive Journalist", "fixture reader") };
        try
        {
            XRLCore.Core = core;
            JournalAPI.Accomplishments = new List<JournalAccomplishment>();
            JournalAPI.NotesByID = new StringMap<IBaseJournalEntry>();
            JournalAPI.sorting = false;
            const string entry = "A third-party accomplishment〔第2轮〕";
            const string mural = "{{Y|画家〔本轮〕}}──署名〔第2轮〕";
            const string gospel = "故事由{{C|记录者〔第3轮〕}}写下，原题注〔别册〕。";
            const string id = "fixture-archived-journal-finishing";
            JournalAPI.AddAccomplishment(entry, mural, gospel, "fixture aggregate", "fixture",
                MuralCategory.DoesSomethingRad, MuralWeight.High, id, 123, revealed: false);
            var written = JournalAPI.Accomplishments.Single();
            Check(written.Text == entry && written.MuralText == (chinese ? "{{Y|画家}}──署名" : mural)
                && written.GospelText == (chinese ? "故事由{{C|记录者}}写下，原题注〔别册〕。" : gospel)
                && written.AggregateWith == "fixture aggregate" && written.Time == 123 && !written.Revealed
                && written.MuralCategory == MuralCategory.DoesSomethingRad && written.MuralWeight == MuralWeight.High
                && ReferenceEquals(JournalAPI.NotesByID[id], written),
                "The native journal finisher changed authored text, colors, identity, or the disclosed entry.");
            Check(JournalHistoryFinishArchivePatch.Finish(null) == null,
                "Finishing a missing history string must preserve the original null fallback.");
            System.Console.WriteLine("Archived journal finishing: original mural and gospel writes, colored authorship, primary mark and English fallback.");
        }
        finally
        {
            JournalAPI.sorting = oldSorting;
            JournalAPI.NotesByID = oldIds;
            JournalAPI.Accomplishments = oldEntries;
            XRLCore.Core = oldCore;
        }
    }
}
