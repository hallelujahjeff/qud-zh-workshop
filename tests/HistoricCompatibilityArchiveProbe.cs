using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using HistoryKit;
using Qud.API;

internal static partial class QuestPreviewProbe
{
    private static readonly List<(string Body, string Village, long? EventId, object Attribute)> archivedVillageGospels = new();

    private static bool CaptureArchiveVillageGospel(string Text, string VillageID, long? EventID, object Attributes,
        ref JournalVillageNote __result)
    {
        archivedVillageGospels.Add((Text, VillageID, EventID, Attributes));
        __result = null;
        return false;
    }

    private static void VerifyHistoricCompatibilityArchive(bool chinese)
    {
        const string village = "fixture-gospel-village";
        const string colored = "他们供奉{{Y|日轮}}和{{C|群星}}。〔第2轮〕";
        const string invalid = "{{Y|日轮}}|broken-id";
        const string overflow = "{{Y|日轮}}|9223372036854775808";
        var entity = new HistoricEntity(null) { id = village };
        var snapshot = new HistoricEntitySnapshot { entity = entity };
        var entries = new List<string> { colored + "|+00042", "Plain gospel|43", "Plain gospel", invalid, overflow, null };
        snapshot.listProperties["Gospels"] = entries;
        var expectedBodies = new[] { chinese ? colored : "他们供奉{{Y", "Plain gospel", "Plain gospel", "{{Y", "{{Y", null };
        long?[] expectedIds = { chinese ? (long?)42 : null, 43, null, null, null, null };
        string[] before = entries.ToArray();
        var fixture = new Harmony("qudzh.verify.archived-village-gospel");
        try
        {
            var add = AccessTools.DeclaredMethod(typeof(JournalAPI), nameof(JournalAPI.AddVillageNote),
                new[] { typeof(string), typeof(string), typeof(long?), typeof(object) });
            fixture.Patch(add,
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(CaptureArchiveVillageGospel)));
            archivedVillageGospels.Clear();
            JournalAPI.AddVillageGospels(snapshot);
            Check(archivedVillageGospels.Select(note => note.Body).SequenceEqual(expectedBodies)
                && archivedVillageGospels.Select(note => note.EventId).SequenceEqual(expectedIds)
                && archivedVillageGospels.All(note => note.Village == village && (string)note.Attribute == "village")
                && snapshot.GetList("Gospels").SequenceEqual(before),
                "The stock village gospel importer changed the original order, translated text, formatting or event IDs.");
        }
        finally
        {
            archivedVillageGospels.Clear();
            fixture.UnpatchAll(fixture.Id);
        }
        Console.WriteLine("Archived village gospel importer: colored body, trailing event ID, invalid and missing suffixes, and original English split.");

        var record = new HistoricEvent();
        record.SetEventProperty("gospel", colored);
        record.SetEventProperty("tombInscription", "墓志铭〔本轮〕");
        record.SetEventProperty("other", "旁注〔第3轮〕");
        Check(record.eventProperties["gospel"] == colored
            && record.eventProperties["tombInscription"] == "墓志铭〔本轮〕"
            && record.eventProperties["other"] == "旁注〔第3轮〕",
            "The historic event setter removed a review marker from the stored text.");
        Console.WriteLine("Archived historic event setter: all visible review markers preserved in stored gospel and inscription text.");
    }
}
