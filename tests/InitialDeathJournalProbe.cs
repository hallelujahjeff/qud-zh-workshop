using System;
using System.IO;
using System.Linq;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using XRL;
using XRL.Core;
using XRL.Language;
using XRL.World;
using Stat = XRL.Rules.Stat;

internal static partial class QuestPreviewProbe
{
    private static void VerifyInitialDeathJournal(bool chinese, string catalog)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        var mod = Blank<ModInfo>();
        mod.ID = ScopedStringLoadPatch.ModId;
        WithProbeStringLayer(chinese, () => new[] { standalone }, () => VerifyInitialDeathJournalInputs(chinese), mod, standaloneOnly: true);
        Console.WriteLine("Archived initial death journal: native new-game identity, numeric and Ides dates, and original fallback.");
    }

    private static bool SkipInitialDeathMemoryCollection() => false;

    private static void VerifyInitialDeathJournalInputs(bool chinese)
    {
        var prior = (XRLCore.Core, Stat.Rnd);
        var core = Blank<XRLCore>();
        var game = Blank<XRLGame>();
        var fixture = new Harmony("qud.zh.initial-death-journal-fixture");
        try
        {
            core.Game = game;
            XRLCore.Core = core;
            Stat.Rnd = new Random(47);
            fixture.Patch(AccessTools.DeclaredMethod(typeof(MemoryHelper), nameof(MemoryHelper.GCCollectMax)),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(SkipInitialDeathMemoryCollection)));
            game.CreateNewGame();
            var player = game.Player._Body = CookbookObject("Initial death record player", "traveler");
            var other = CookbookObject("Unrelated death record actor", "traveler");
            string initial = game.DeathReason;
            var dated = AccessTools.DeclaredMethod(typeof(PlayerDeathJournalPatch), "Dated");
            var die = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Die));
            var code = PatchProcessor.GetCurrentInstructions(die);
            int[] calls = Enumerable.Range(2, code.Count - 2).Where(i => code[i].Calls(dated)).ToArray();
            Check(calls.Length == 1 && code[calls[0] - 2].IsLdarg(0) && code[calls[0] - 1].IsLdarg(3),
                "The original dated death call did not keep its victim and explicit reason.");

            foreach (int date in new[] { 9, 15 })
            {
                game.TimeTicks = 1200L * (date - 1) + 10;
                string month = Calendar.GetMonth();
                string day = Calendar.GetDay();
                string original = "On the " + day + " of " + month + ", " + initial;
                string expected = chinese
                    ? month + "月" + (date == 15 ? "的" + Strings._S("Calendar Day 15", "Ides") : date + "日") + "，你退出了。" + StatusMark
                    : original;
                string Render(GameObject victim, string reason) => (string)dated.Invoke(null, new object[] { original, victim, reason });
                Check(Render(player, null) == expected && Render(player, initial) == original && Render(other, null) == original,
                    "The new-game default reason changed its date, victim or explicit reason gate.");
                game.DeathReason = new string(initial.ToCharArray());
                Check(Render(player, null) == original, "A separate reason with identical wording inherited the new-game default route.");
                game.DeathReason = initial;
            }
            Check(ReferenceEquals(game.DeathReason, initial), "Displaying the default date changed the stored death reason.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            (XRLCore.Core, Stat.Rnd) = prior;
        }
    }
}
