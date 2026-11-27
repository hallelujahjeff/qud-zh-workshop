using System;
using System.IO;
using System.Linq;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using XRL;
using XRL.Blueprints;
using XRL.Language;
using XRL.World;
using XRL.World.Parts;
using XRL.World.Parts.Mutation;

internal static partial class QuestPreviewProbe
{
    private static void VerifyMutationAndDateArchive(bool chinese, string catalog)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        var locale = Blank<ModInfo>();
        locale.ID = ScopedStringLoadPatch.ModId;
        WithProbeStringLayer(chinese, () => new[] { standalone, catalog }, () => WithArchiveNeuterGender(() =>
        {
            var process = AccessTools.DeclaredMethod(typeof(Domination), "ProcessTarget");
            var checkInfluence = AccessTools.DeclaredMethod(typeof(DominationInfluenceArchivePatch), nameof(DominationInfluenceArchivePatch.CheckInfluence));
            Check(PatchProcessor.GetCurrentInstructions(process).Count(op => op.Calls(checkInfluence)) == 1,
                "Domination did not attach a display adapter to its single influence gate.");
            var actor = CookbookObject("Fixture Domination Operator", "fixture operator");
            var target = CookbookObject("Fixture Domination Subject", "心智试样");
            target.Brain = new Brain { ParentObject = target };
            target.Statistics["Level"] = new Statistic(new StatisticBlueprint { Name = "Level", Minimum = 0, Maximum = 100 })
                { Name = "Level", Owner = target, _Value = 4 };
            const string ordinary = "=subject.T's= commitment to =pronouns.possessive= cause is unwavering.";
            var resistant = new CannotBeInfluenced { ParentObject = target, Messages = "default::" + ordinary };
            target.AddPart(resistant, DoRegistration: false);
            target.RegisterPartEvent(resistant, "CanBeInfluenced");
            var mutation = new Domination { ParentObject = actor, BaseLevel = 1 };
            object[] values = { target, null };
            Check(!(bool)process.Invoke(mutation, values)
                && (string)values[1] == (chinese ? "心智试样始终忠于自己的信念，毫不动摇。" : ordinary),
                "The original domination veto did not render the upstream subject exactly once: " + values[1]);
            resistant.Messages = "default::custom =subject.name= refusal";
            values[1] = null;
            Check(!(bool)process.Invoke(mutation, values) && (string)values[1] == "custom =subject.name= refusal",
                "The original domination veto changed an authored refusal: " + values[1]);

            const string originalSlog = "+6 Strength\n+1 AV\n+100 Acid Resistance\n+300 reputation with mollusks\nBilge sphincter acts as a melee weapon.\n+50 move speed when moving through tiles with 200+ drams of liquid\nYou can spew liquid from your tile into a nearby area.\nSpew range: 10\nSpew area: 3x3\nSpew chance to knock the targets down: Strength/Agility save vs. character level\nSpew cooldown: 10 rounds\n";
            const string localizedSlog = "力量 +6\n护甲值 +1\n酸蚀抗性 +100\n软体动物声望 +300\n舱底括约肌可用作近战武器。\n在含有至少 200 德拉姆液体的地格上移动时，移动速度 +50。\n你可以把脚下的液体喷向附近区域。\n喷吐距离：10 格\n喷吐范围：3×3\n喷吐击倒检定：力量或敏捷对抗角色等级\n喷吐冷却：10 轮\n";
            var glands = new SlogGlands { ParentObject = actor, BaseLevel = 1 };
            string levelText = chinese ? localizedSlog : originalSlog;
            Check(glands.GetLevelText(1) == levelText && glands.GetLevelText(2) == levelText,
                "Slog's mutation details changed one of the original rules or its newline layout.");
            string details = (chinese ? "=mutation.reviewZhDetails:short=" : "=mutation.details:short=")
                .StartReplace().SetArgument("mutation", glands).ToString();
            Check(details.Contains(levelText.TrimEnd()),
                "The active mutation details variable did not consume Slog's level text: " + details);
            Console.WriteLine("Archived mutation displays: original Domination veto and fallback, Slog rules and detail rendering.");

            string ides = Strings._S("Calendar Day 15", "Ides");
            foreach (int day in new[] { 1, 15, 21 })
            {
                string stock = day == 15 ? ides : Translator.OrdinalWithDigits(day);
                string reviewed = chinese && day != 15 ? day + "日" : stock;
                string joined = chinese && day == 15 ? "的" + ides : reviewed;
                int time = Enumerable.Range(0, 31).Select(value => (int)(value * Calendar.TurnsPerDay))
                    .First(value => Calendar.GetDateOfMonth(value) == day);
                foreach (var (format, argument, expected) in new[]
                {
                    ("=value.displayDate=", day, stock),
                    ("=value.displayDate:reviewZh=", day, reviewed),
                    ("=value.displayDate:reviewZh:afterMonth=", day, joined),
                    ("=value.day=", time, stock),
                    ("=value.day:reviewZh:afterMonth=", time, joined),
                })
                {
                    string result = format.StartReplace().SetArgument("value", argument).ToString();
                    Check(result == expected, "The original calendar replacer lost a reviewed parameter or stock fallback: " + format + " / " + result);
                }
            }
            Console.WriteLine("Archived calendar date: native DisplayDate and Day parameters, numeric ordinals, Ides and original fallback.");
        }), locale, standaloneOnly: true);
    }
}
