using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using Qud.UI;
using XRL;
using XRL.UI;

internal static partial class QuestPreviewProbe
{
    private static (string Title, string[] Options, int Selected) archiveSortPrompt;
    private static int archiveSortAnswer;
    private static int archiveSortRefreshes;

    private static bool CaptureArchiveJournalSort(string Title, IReadOnlyList<string> Options, int DefaultSelected,
        bool AllowEscape, ref Task<int> __result)
    {
        Check(AllowEscape, "The journal sort picker no longer allows cancellation.");
        archiveSortPrompt = (Title, Options.ToArray(), DefaultSelected);
        __result = Task.FromResult(archiveSortAnswer);
        return false;
    }

    private static bool StopArchiveJournalRefresh()
    {
        archiveSortRefreshes++;
        return false;
    }

    private static void VerifyModernMenuArchive(bool chinese, string catalog)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;

        var locale = Blank<ModInfo>();
        locale.ID = ScopedStringLoadPatch.ModId;
        var fixture = new Harmony("qudzh.verify.archive-modern-menu");
        var previousAnswer = keybindPromptAnswer;
        var previousPrompt = keybindPrompt;
        try
        {
            fixture.Patch(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowYesNoAsync)),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(CaptureKeybindConflictPrompt)));
            fixture.Patch(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.PickOptionAsync)),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(CaptureArchiveJournalSort)));
            fixture.Patch(AccessTools.DeclaredMethod(typeof(JournalStatusScreen), nameof(JournalStatusScreen.UpdateViewFromData)),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(StopArchiveJournalRefresh)));
            WithProbeStringLayer(chinese, () => new[] { standalone, catalog }, () =>
            {
                VerifyStaticKeybindConflict(chinese);
                VerifyJournalSortPrompt(chinese);
                VerifyModernOptionSearch(chinese);
            }, locale, standaloneOnly: true);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            keybindPromptAnswer = previousAnswer;
            keybindPrompt = previousPrompt;
            archiveSortPrompt = default;
            archiveSortRefreshes = 0;
        }
    }

    private static void VerifyStaticKeybindConflict(bool chinese)
    {
        var accept = new GameCommand { ID = "archive-accept", DisplayText = "Accept" };
        var custom = new GameCommand { ID = "archive-custom", DisplayText = "Fixture custom command" };
        var conflicts = new List<GameCommand> { accept, custom };
        string acceptText = chinese ? "{{C|确认}}" : "{{C|Accept}}";
        keybindPromptAnswer = DialogResult.No;
        keybindPrompt = null;
        Check(!KeybindsScreen.ConfirmConflictBind("F3", conflicts, "Fixture new command").GetAwaiter().GetResult(),
            "The static key conflict changed the answer returned from the popup.");
        int first = keybindPrompt?.IndexOf(acceptText, StringComparison.Ordinal) ?? -1;
        int second = keybindPrompt?.IndexOf("{{C|Fixture custom command}}", StringComparison.Ordinal) ?? -1;
        Check(first >= 0 && second > first && keybindPrompt.Contains("{{W|F3}}")
            && keybindPrompt.Contains("{{C|Fixture new command}}") && !keybindPrompt.Contains(StatusMark)
            && conflicts.SequenceEqual(new[] { accept, custom }) && accept.DisplayText == "Accept",
            "The static key conflict changed a command identity, order, translation or original color.");
        Console.WriteLine("Archived static key conflict: original async popup, ordered translated conflicts, color and English fallback.");
    }

    private static void VerifyJournalSortPrompt(bool chinese)
    {
        var screen = Blank<JournalStatusScreen>();
        screen.categoryInfos = new List<JournalStatusScreen.CategoryInfo> { new() { CanSort = false } };
        screen.JournalSortMode = 1;
        archiveSortPrompt = default;
        archiveSortRefreshes = 0;
        screen.HandleSort();
        Check(archiveSortPrompt.Title == null && archiveSortRefreshes == 0, "An unsortable journal category opened a picker.");

        screen.categoryInfos[0].CanSort = true;
        archiveSortAnswer = -1;
        screen.HandleSort();
        string[] stock = { "{{y|Most recently learned}}", "{{W|Most frequently cooked}}", "{{y|Alphabetical, favorites first}}", "{{y|Alphabetical}}" };
        Check(archiveSortPrompt.Title == (chinese ? "排序方式" : "Sort by") && archiveSortPrompt.Selected == 1
            && screen.JournalSortMode == 1 && archiveSortRefreshes == 1 && archiveSortPrompt.Options.Length == 4
            && (chinese
                ? archiveSortPrompt.Options.Select((choice, index) => choice.StartsWith(index == 1 ? "{{W|" : "{{y|", StringComparison.Ordinal)
                    && choice != stock[index]).All(match => match)
                : archiveSortPrompt.Options.SequenceEqual(stock)),
            "The journal sort title, first selection, original options or cancellation changed.");

        archiveSortAnswer = 2;
        screen.HandleSort();
        Check(screen.JournalSortMode == 2 && archiveSortPrompt.Selected == 1 && archiveSortRefreshes == 2,
            "The journal sort picker lost the original selected mode or refresh.");
        Console.WriteLine("Archived journal sort popup: scoped title, four stock options, unchanged availability, selection and cancellation.");
    }

    private static void VerifyModernOptionSearch(bool chinese)
    {
        foreach (var (id, raw, translated) in new[]
        {
            ("FixtureScopeSetting", "Scope tracing level", "作用域跟踪级别"),
            ("OptionMasterVolume", "主音量", "主音量"),
            ("FixtureCustomSetting", "Fixture custom setting", "Fixture custom setting"),
        })
        {
            var option = new GameOption { ID = id, DisplayText = raw, Category = "fixture-category", SearchKeywords = "fixture-keys" };
            var row = new OptionsMenuButtonRow(option);
            string stockSearch = "fixture-keys " + raw + " fixture-category";
            Check(row.Title == (chinese ? translated : raw) && row.Id == id && row.CategoryId == option.Category
                && row.SearchWords == (chinese ? stockSearch + " " + translated : stockSearch)
                && option.DisplayText == raw && option.SearchKeywords == "fixture-keys",
                "A modern option did not preserve the original search terms followed by its displayed Chinese title.");
        }
        Console.WriteLine("Archived options search: original keywords and IDs, native and translated titles, custom label and English parity.");
    }
}
