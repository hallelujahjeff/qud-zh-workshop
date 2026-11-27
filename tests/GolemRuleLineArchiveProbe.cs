using System.Collections.Generic;
using System.IO;
using Console = System.Console;
using HallelujahJeff.QudZhWorkshopProbe;
using Qud.API;
using XRL;
using XRL.Language;
using XRL.World;
using XRL.World.Quests.GolemQuest;
using XRL.World.Text;
using XRL.World.Units;

internal static partial class QuestPreviewProbe
{
    private static IEnumerable<GameObjectUnit> FixtureGolemRuleUnits()
    {
        yield return new GameObjectUnitAggregate("First {{Y|sample}}〔第2轮〕\ncontinuation");
        yield return new GameObjectUnitAggregate("Second {{rules|OR}}");
    }

    private sealed class ArchiveGolemCatalystFixture : GolemCatalystSelection
    {
        public override IEnumerable<GameObjectUnit> YieldEffectsOf(string material) => FixtureGolemRuleUnits();
    }

    private sealed class ArchiveGolemObjectFixture : GolemArmamentSelection
    {
        public override IEnumerable<GameObjectUnit> YieldEffectsOf(GameObject material) => FixtureGolemRuleUnits();
    }

    private sealed class ArchiveGolemIncantationFixture : GolemIncantationSelection
    {
        public override IEnumerable<GameObjectUnit> YieldEffectsOf(JournalAccomplishment material) => FixtureGolemRuleUnits();
    }

    private static void VerifyGolemRuleLineArchive(bool chinese, string catalog)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        var locale = Blank<ModInfo>();
        locale.ID = ScopedStringLoadPatch.ModId;
        WithProbeStringLayer(chinese, () => new[] { standalone, catalog }, () =>
        {
            const int indent = 2;
            char blank = TextConstants.NBSP[0];
            string first = (chinese ? "{{rules|—}}" : "{{rules|--}}") + " {{rules|First {{Y|sample}}"
                + (chinese ? "" : StatusMark) + "\n" + new string(blank, indent + 3) + "continuation}}";
            string second = (chinese ? "{{rules|或}}" : "{{rules|OR}}") + " {{rules|Second {{rules|OR}}}}";
            string expected = "before\n" + new string(blank, indent) + first + "\n" + new string(blank, indent) + second;
            void Verify<M, S>(GolemMaterialSelection<M, S> selection, M material)
            {
                using var text = TextBuilder.Get("before");
                selection.AppendEffectsOf(material, text, indent);
                Check(text.ToString() == expected, "The golem alternative list lost a line, indentation, color or raw effect text: " + text);
            }
            Verify(new ArchiveGolemCatalystFixture(), "fixture catalyst");
            Verify(new ArchiveGolemObjectFixture(), Blank<GameObject>());
            Verify(new ArchiveGolemIncantationFixture(), new JournalAccomplishment());
        }, locale, standaloneOnly: true);
        Console.WriteLine("Archived golem material rules: all three stock generic forms, alternatives, indentation, nested markup and English parity.");
    }
}
