namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Runtime.CompilerServices;
    using HarmonyLib;
    using HistoryKit;
    using Qud.API;
    using Qud.UI;
    using XRL.Language;
    using XRL.UI;
    using XRL.World.Text;

    internal static class HistoricJournalText
    {
        internal const string NameScope = "QudL10n.RightPanelLog.HistoricEntityName";
        internal const string TabScope = "QudL10n Journal Tab";
        internal const string FrameScope = "HallelujahJeff.QudZh.HistoricJournal";
        internal const string Heading = "[History of ";
        internal const string NoticeStart = "You note this piece of information in the {{W|";
        internal const string NoticeEnd = "}} section of your journal.";
        internal const string NoticeTemplate = NoticeStart + "=categoryName= > =entityName=" + NoticeEnd;

        internal static string Name(string source, string id)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(source))
                return source;
            if (id is "Joppa" or "Kyakukya" or "The Yd Freehold")
            {
                string key = id == "The Yd Freehold" ? "the Yd Freehold" : id;
                return Strings.TryGetString(NameScope, key, out string fixedName) ? fixedName : source;
            }
            string display = PlaceText.Present(source);
            if (display != source || string.IsNullOrEmpty(id))
                return display;
            return NameFromSnapshot(source, HistoryAPI.GetEntityCurrentSnapshot(id));
        }

        internal static string SnapshotName(string source, HistoricEntitySnapshot snapshot)
        {
            string display = PlaceText.Present(source);
            return display != source || string.IsNullOrEmpty(source) ? display : NameFromSnapshot(source, snapshot);
        }

        private static string NameFromSnapshot(string source, HistoricEntitySnapshot snapshot)
        {
            if (source == "unknown" && snapshot != null && !snapshot.TryGetProperty("name", out _))
                return Strings._S(NameScope, source);
            if (snapshot?.GetProperty("type") != "sultan"
                || !int.TryParse(snapshot.GetProperty("suffix"), NumberStyles.None, CultureInfo.InvariantCulture, out int suffix)
                || suffix < 1 || suffix > 3999)
                return source;
            string root = snapshot.GetProperty("nameRoot");
            if (source != root + " " + Grammar.GetRomanNumeral(suffix))
                return source;
            string localized = PlaceText.Present(root);
            if (localized == root || !Strings.TryGetString("QudL10n.RightPanelLog.HistoricSultanName",
                "=basename= =suffix.roman=", out string template) || string.IsNullOrEmpty(template))
                return source;
            return template.StartReplace().SetArgument("basename", localized, Silent: true)
                .SetArgument("suffix", suffix, Silent: true).ToString();
        }

        internal static string Notice(string[] parts, IBaseJournalEntry entry)
        {
            if (!QuestText.IsChinese || parts.Length != 5 || parts[0] != NoticeStart
                || parts[2] != " > " || parts[4] != NoticeEnd)
                return string.Concat(parts);
            string scope;
            string id;
            if (entry is JournalSultanNote sultan)
            {
                scope = "QudL10n.LOC-011417";
                id = sultan.SultanID;
            }
            else if (entry is JournalVillageNote village)
            {
                scope = "QudL10n.LOC-011418";
                id = village.VillageID;
            }
            else
                return string.Concat(parts);
            if (!Strings.TryGetString(scope, NoticeTemplate, out string template) || string.IsNullOrEmpty(template))
                return string.Concat(parts);
            return template.StartReplace().SetArgument("categoryName", Strings._S(TabScope, parts[1]), Silent: true)
                .SetArgument("entityName", Name(parts[3], id) ?? "", Silent: true).ToString();
        }
    }

    [HarmonyPatch]
    internal static class HistoricJournalNoticePatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(JournalSultanNote), nameof(JournalSultanNote.Reveal));
            yield return AccessTools.Method(typeof(JournalVillageNote), nameof(JournalVillageNote.Reveal));
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var name = AccessTools.Method(typeof(HistoryAPI), nameof(HistoryAPI.GetEntityName));
            var display = AccessTools.Method(typeof(IBaseJournalEntry), nameof(IBaseJournalEntry.DisplayMessage));
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var matches = Enumerable.Range(6, Math.Max(0, code.Count - 8)).Where(i => code[i].Calls(concat)
                && code[i - 6].Calls(name) && code[i - 2].LoadsConstant(HistoricJournalText.NoticeEnd)
                && code[i + 1].opcode == OpCodes.Ldnull && code[i + 2].Calls(display)).ToArray();
            if (matches.Length == 1)
            {
                var original = code[matches[0]];
                var note = new CodeInstruction(OpCodes.Ldarg_0);
                note.labels.AddRange(original.labels);
                original.labels.Clear();
                original.operand = AccessTools.Method(typeof(HistoricJournalText), nameof(HistoricJournalText.Notice));
                code.Insert(matches[0], note);
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(JournalScreen), nameof(JournalScreen.UpdateEntries))]
    internal static class ClassicHistoricJournalPatch
    {
        private static void Postfix(JournalScreen __instance, string selectedTab, List<string> ___categories, List<string> ___displayLines)
        {
            if (!QuestText.IsChinese || !Strings.TryGetString(HistoricJournalText.FrameScope, "Heading", out string frame)
                || (selectedTab != JournalScreen.STR_SULTANS && selectedTab != JournalScreen.STR_VILLAGES))
                return;
            string selected = __instance.selectedCategory;
            if (selected == null)
            {
                for (int i = 0; i < ___categories.Count && i < ___displayLines.Count; i++)
                    ___displayLines[i] = HistoricJournalText.Name(___displayLines[i], ___categories[i]);
            }
            else if (___displayLines.Count > 0)
            {
                string title = ___displayLines[0];
                string prefix = HistoricJournalText.Heading;
                if (title.Length <= prefix.Length || !title.StartsWith(prefix, StringComparison.Ordinal)
                    || !title.EndsWith("]", StringComparison.Ordinal))
                    return;
                string name = HistoricJournalText.Name(title.Substring(prefix.Length, title.Length - prefix.Length - 1), selected);
                ___displayLines[0] = frame.StartReplace().SetArgument("entityName", name, Silent: true).ToString();
            }
        }
    }

    internal static class ModernHistoricJournal
    {
        private sealed class Label
        {
            internal readonly string Source;
            internal readonly string Display;

            internal Label(string source, string display)
            {
                Source = source;
                Display = display;
            }
        }

        private static readonly ConditionalWeakTable<JournalLineData, Label> labels
            = new ConditionalWeakTable<JournalLineData, Label>();

        internal static JournalLineData Remember(IEnumerable<JournalLineData> lines, JournalLineData heading)
        {
            var first = lines.FirstOrDefault();
            labels.Remove(heading);
            if (!QuestText.IsChinese || first == null)
                return first;
            bool sultan = first.entry is JournalSultanNote;
            string id = first.entry switch
            {
                JournalSultanNote ruler => ruler.SultanID,
                JournalVillageNote village => village.VillageID,
                _ => null,
            };
            if (string.IsNullOrEmpty(id))
                return first;
            string source = HistoryAPI.GetEntityName(id);
            string display = HistoricJournalText.Name(source, id);
            if (!string.IsNullOrEmpty(display) && display != source)
            {
                if (sultan)
                    display = Strings._T("JournalStatusScreen History Of Sultan Category Label", "{{W|HISTORY OF =sultan|upper=}}")
                        .SetArgument("sultan", display).ToString();
                labels.Add(heading, new Label(heading.categoryName, display));
            }
            return first;
        }

        internal static string Title(JournalLineData heading)
            => QuestText.IsChinese && labels.TryGetValue(heading, out var label)
                && heading.categoryName == label.Source ? label.Display : heading.categoryName;
    }

    [HarmonyPatch(typeof(JournalStatusScreen), nameof(JournalStatusScreen.UpdateViewFromData))]
    internal static class ModernHistoricGroupPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var add = AccessTools.Method(typeof(List<JournalLineData>), nameof(List<JournalLineData>.Add));
            var fields = AccessTools.Field(typeof(JournalStatusScreen), "rawLineData");
            var matches = Enumerable.Range(5, Math.Max(0, code.Count - 5)).Where(i =>
                code[i].operand is MethodInfo method && method.DeclaringType == typeof(Enumerable)
                && method.Name == nameof(Enumerable.FirstOrDefault) && method.ReturnType == typeof(JournalLineData)
                && method.GetParameters().Length == 1 && code[i - 1].IsLdloc() && code[i - 2].Calls(add)
                && code[i - 3].IsLdloc() && code[i - 4].LoadsField(fields)).ToArray();
            if (matches.Length == 1)
            {
                int index = matches[0];
                var original = code[index];
                var heading = new CodeInstruction(code[index - 3].opcode, code[index - 3].operand);
                heading.labels.AddRange(original.labels);
                original.labels.Clear();
                original.operand = AccessTools.Method(typeof(ModernHistoricJournal), nameof(ModernHistoricJournal.Remember));
                code.Insert(index, heading);
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(JournalLine), nameof(JournalLine.setData))]
    internal static class ModernHistoricLabelPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var category = AccessTools.Field(typeof(JournalLineData), nameof(JournalLineData.categoryName));
            var bind = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument),
                new[] { typeof(string), typeof(object), typeof(bool) });
            var reads = Enumerable.Range(2, Math.Max(0, code.Count - 4)).Where(i => code[i].LoadsField(category)
                && code[i - 1].IsLdloc() && code[i - 2].LoadsConstant("category")
                && code[i + 1].LoadsConstant(0) && code[i + 2].Calls(bind)).ToArray();
            if (reads.Length == 2)
            {
                var title = AccessTools.Method(typeof(ModernHistoricJournal), nameof(ModernHistoricJournal.Title));
                foreach (int index in reads)
                {
                    code[index].opcode = OpCodes.Call;
                    code[index].operand = title;
                }
            }
            return code;
        }
    }
}
