namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System.Collections.Generic;
    using System.Linq;
    using HarmonyLib;
    using HistoryKit;
    using Qud.API;

    [HarmonyPatch(typeof(JournalAPI), nameof(JournalAPI.AddVillageGospels), typeof(HistoricEntitySnapshot))]
    internal static class VillageGospelArchivePatch
    {
        private static void SplitGospel(string text, char separator, out string body, out string eventId)
        {
            global::Extensions.Split(text, separator, out body, out eventId);
            if (!QuestText.IsChinese || text == null)
                return;

            // A color tag can supply an earlier pipe inside the gospel's text.
            int last = text.LastIndexOf(separator);
            if (last > text.IndexOf(separator))
            {
                string suffix = text.Substring(last + 1);
                if (long.TryParse(suffix, out _))
                {
                    body = text.Substring(0, last);
                    eventId = suffix;
                }
            }
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var output = typeof(string).MakeByRefType();
            var split = AccessTools.DeclaredMethod(typeof(global::Extensions), "Split",
                new[] { typeof(string), typeof(char), output, output });
            var calls = code.Where(op => op.Calls(split)).ToArray();
            if (calls.Length == 1)
                calls[0].operand = AccessTools.DeclaredMethod(typeof(VillageGospelArchivePatch), nameof(SplitGospel));
            return code;
        }
    }
}
