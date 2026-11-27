namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using HarmonyLib;
    using Qud.UI;
    using XRL.Language;
    using XRL.UI;

    [HarmonyPatch]
    internal static class JournalSortArchivePatch
    {
        private static MethodBase TargetMethod() => AccessTools.AsyncMoveNext(
            AccessTools.DeclaredMethod(typeof(JournalStatusScreen), nameof(JournalStatusScreen.HandleSort)));

        private static string Title(string source)
        {
            if (!QuestText.IsChinese)
                return source;
            string fallback = ScopedStringLoadPatch.TryGet("QudL10n.QuestJournal.Journal", source, out string text) ? text : source;
            return Strings._S("JournalStatusScreen Sort Popup Title", fallback);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var titles = Enumerable.Range(0, code.Count).Where(index => code[index].LoadsConstant("Sort by")).ToArray();
            var picker = AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.PickOptionAsync));
            if (titles.Length == 1 && code.Skip(titles[0] + 1).Count(op => op.Calls(picker)) == 1)
                code.Insert(titles[0] + 1, CodeInstruction.Call(typeof(JournalSortArchivePatch), nameof(Title)));
            return code;
        }
    }
}
