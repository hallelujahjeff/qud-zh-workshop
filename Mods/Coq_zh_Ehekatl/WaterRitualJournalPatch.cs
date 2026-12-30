using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Qud.API;

namespace HallelujahJeff.QudZhWorkshopProbe
{
    // WaterRitualBuySecret and WaterRitualSellSecret append already formatted lines to
    // History. Translate only those lines on display, including histories from old saves.
    [HarmonyPatch]
    internal static class WaterRitualJournalPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (var type in new[] { typeof(IBaseJournalEntry), typeof(JournalVillageNote), typeof(JournalMapNote) })
                if (AccessTools.DeclaredMethod(type, nameof(IBaseJournalEntry.GetDisplayText)) is MethodInfo method)
                    yield return method;
        }

        private static string Line(string line)
        {
            const string open = " {{K|-";
            const string learned = "learned from";
            const string shared = "shared with";
            if (!line.EndsWith("}}", StringComparison.Ordinal))
                return line;
            string key = line.StartsWith(open + learned + " ", StringComparison.Ordinal) ? learned
                : line.StartsWith(open + shared + " ", StringComparison.Ordinal) ? shared : null;
            if (key == null || ClassicInterfaceText.Find("QudL10n.Journal.WaterRitual", key) is not string frame)
                return line;
            int start = open.Length + key.Length + 1;
            if (start >= line.Length - 2)
                return line;
            // The formatted faction may contain nested colors. Keep its entire span.
            return " {{K|" + frame.Replace("=faction=", line[start..^2]) + "}}";
        }

        private static void Postfix(IBaseJournalEntry __instance, ref string __result)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(__result))
                return;
            string history = __instance.History;
            if (string.IsNullOrEmpty(history) || !history.Contains(" {{K|-", StringComparison.Ordinal))
                return;
            // Map notes cache their rendered text inside one additional color wrapper.
            int end = __result.Length - (__instance is JournalMapNote ? 2 : 0);
            int start = end - history.Length;
            if (start < 0 || string.CompareOrdinal(__result, start, history, 0, history.Length) != 0)
                return;
            var lines = history.Split('\n');
            for (int i = 0; i < lines.Length; i++)
                lines[i] = Line(lines[i]);
            __result = __result[..start] + string.Join("\n", lines) + __result[end..];
        }
    }
}
