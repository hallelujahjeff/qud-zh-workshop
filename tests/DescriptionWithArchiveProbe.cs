using System;
using System.IO;
using System.Linq;
using HallelujahJeff.QudZhWorkshopProbe;
using XRL;
using XRL.World;

internal static partial class QuestPreviewProbe
{
    private sealed class ArchiveWithBuilder : DescriptionBuilder
    {
        internal string Display;
        internal string[] OriginalClauses;

        protected override void ResolvedWithClauses(string WithClauseJoined)
        {
            Display = WithClauseJoined;
            OriginalClauses = WithClauses.ToArray();
            base.ResolvedWithClauses(WithClauseJoined);
        }

        internal void Join() => ResolveWithClauses();
    }

    private static void VerifyDescriptionWithArchive(bool chinese, string catalog)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        var locale = Blank<ModInfo>();
        locale.ID = ScopedStringLoadPatch.ModId;
        WithProbeStringLayer(chinese, () => new[] { standalone, catalog }, () =>
        {
            var builder = new ArchiveWithBuilder();
            builder.AddWithClause("gearbox");
            builder.Join();
            Check(builder.Display == (chinese ? "带有齿轮箱" + StatusMark : "with gearbox")
                && builder.OriginalClauses.SequenceEqual(new[] { "gearbox" }) && builder.WithClauses.Count == 0,
                "The single with-clause lost its native gearbox translation or original source.");

            builder.Clear();
            builder.AddWithClause("{{Y|custom wheel}}", 10);
            builder.AddWithClause("gearbox", -10);
            builder.Join();
            Check(builder.Display == (chinese ? "带有齿轮箱与{{Y|custom wheel}}" + StatusMark : "with gearbox and {{Y|custom wheel}}")
                && builder.OriginalClauses.SequenceEqual(new[] { "gearbox", "{{Y|custom wheel}}" })
                && builder.WithClauseOrder["gearbox"] == -10 && builder.WithClauseOrder["{{Y|custom wheel}}"] == 10
                && builder.WithClauses.Count == 0,
                "The compound with-clause lost the original sort, markup, or cleanup.");

            var interest = new FactionInterest { Tags = "cybernetics" };
            var faction = new Faction("FixtureCyberneticsInterest", DisplayName: "fixture");
            string text = interest.GetDescription(faction);
            Check(text == (chinese ? "成形龛的位置" : "the locations of becoming nooks")
                && interest.GetDescription(faction) == text && interest.Tags == "cybernetics",
                "The original faction interest lookup lost its scoped name or identity.");
        }, locale, standaloneOnly: true);
        Console.WriteLine("Archived description clauses: single and ordered multiple gearboxes, source preservation, and original cybernetics interest.");
    }
}
