namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Text;
    using HarmonyLib;
    using Qud.API;
    using Qud.UI;
    using XRL;
    using XRL.Annals;
    using XRL.Language;
    using XRL.Names;
    using XRL.UI;
    using XRL.World;

    internal static class PlaceText
    {
        internal const string Scope = "HallelujahJeff.QudZh.Places";
        private const string StatePrefix = "QudL10n.RightPanel.PresentedPlace.";
        private const string MissingPrefix = "QudL10n.RightPanel.MissingHistoricName.";

        internal static bool TryText(string key, out string value)
            => Strings.TryGetString(Scope, Scope + ":" + key, out value) && !string.IsNullOrEmpty(value);

        internal static void Remember(string source, string display)
        {
            if (!string.IsNullOrWhiteSpace(source) && !string.IsNullOrWhiteSpace(display) && source != display)
                The.Game?.StringGameState?.TryAdd(StatePrefix + source, display);
        }

        internal static string Present(string source)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(source))
                return source;
            var state = The.Game?.StringGameState;
            if (state != null && state.TryGetValue(StatePrefix + source, out string display))
                return display;
            return TryText("Fixed:" + source, out display) ? display : source;
        }

        internal static string MapName(JournalMapNote note)
        {
            string source = note.Text;
            if (!QuestText.IsChinese || note.Category == "Named Locations")
                return source;
            var state = The.Game?.StringGameState;
            if (source == "unknown" && state != null && state.TryGetValue(MissingPrefix + note.ID, out string kind)
                && TryText("Unknown:" + kind, out string unknown))
                return unknown;
            return Present(source);
        }

        private static string PresentDecorated(string label)
        {
            string projected = Present(label);
            if (projected != label || string.IsNullOrEmpty(label) || !label.StartsWith("{{", StringComparison.Ordinal)
                || !label.EndsWith("}}", StringComparison.Ordinal))
                return projected;
            int start = label.IndexOf('|') + 1;
            if (start < 4 || start >= label.Length - 2)
                return label;
            string raw = label.Substring(start, label.Length - start - 2);
            string translated = Present(raw);
            return translated != raw ? label.Substring(0, start) + translated + "}}" : label;
        }

        internal static string ZoneCaption(string label, string zoneId)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(label) || string.IsNullOrEmpty(zoneId))
                return label;
            var playerNames = The.Game?.BooleanGameState;
            if (playerNames != null && playerNames.TryGetValue("ZoneNamedByPlayer_" + zoneId, out bool playerNamed) && playerNamed)
                return label;
            if (!TryText("Caption", out string template))
                return label;
            string projected = PresentDecorated(label);
            var state = The.Game?.StringGameState;
            if (projected == label && state != null && state.TryGetValue("ZoneName_" + zoneId, out string root))
            {
                string display = PresentDecorated(root);
                if (display != root && !string.IsNullOrEmpty(root))
                {
                    int at = label.IndexOf(root, StringComparison.Ordinal);
                    int end = at + root.Length;
                    bool colorPrefix = at >= 2 && (label[at - 2] == '&' || label[at - 2] == '^');
                    if (at >= 0 && (at == 0 || !char.IsLetterOrDigit(label[at - 1]) || colorPrefix)
                        && (end == label.Length || !char.IsLetterOrDigit(label[end])))
                        projected = label.Substring(0, at) + display + label.Substring(end);
                }
            }
            return projected == label ? label : template.StartReplace().SetArgument("label", projected, Silent: true).ToString();
        }
    }

    [HarmonyPatch(typeof(NameStyle), nameof(NameStyle.Generate))]
    internal static class PlaceNameGenerationPatch
    {
        private sealed class Draw
        {
            internal readonly string Style;
            internal readonly StringBuilder Raw = new StringBuilder();
            internal readonly StringBuilder Text = new StringBuilder();
            internal bool Valid = true;

            internal Draw(string style) => Style = style;
        }

        private static readonly string[] Pools = { "prefixes", "infixes", "postfixes" };
        private static readonly MethodInfo Clear = AccessTools.Method(typeof(StringBuilder), nameof(StringBuilder.Clear));
        private static readonly MethodInfo AppendString = AccessTools.Method(typeof(StringBuilder), nameof(StringBuilder.Append), new[] { typeof(string) });
        private static readonly MethodInfo ApplyFormats = AccessTools.Method(typeof(NameStyle), nameof(NameStyle.ApplyFormats), new[] { typeof(string) });

        private static Draw Begin(NameStyle style, GameObject entity)
            => entity == null && style.Format == "TitleCase"
                && (style.Name == "Chiliad Qudish Site" || style.Name == "Eater" || style.Name == "Qudish" || style.Name == "Qudish Site")
                && QuestText.IsChinese && The.Game?.StringGameState != null ? new Draw(style.Name) : null;

        private static StringBuilder Append(StringBuilder buffer, string piece, Draw draw, int pool)
        {
            if (draw != null && draw.Valid && !string.IsNullOrEmpty(piece))
            {
                draw.Raw.Append(piece);
                if (pool < 0)
                    draw.Text.Append('·');
                else if (PlaceText.TryText("Syllable:" + QuestText.Part(draw.Style) + QuestText.Part(Pools[pool]) + piece, out string value))
                    draw.Text.Append(value);
                else
                    draw.Valid = false;
            }
            return buffer.Append(piece);
        }

        private static string Finish(NameStyle style, string name, Draw draw, string root, GameObject entity)
        {
            string original = style.ApplyFormats(name);
            if (draw != null && draw.Valid && string.Equals(draw.Raw.ToString().Trim(), name, StringComparison.Ordinal))
                PlaceText.Remember(original, draw.Text.ToString());
            else if (entity == null && style.Base == "Qudish Site" && style.Format == "AsIs" && QuestText.IsChinese
                && !string.IsNullOrEmpty(style.Name) && !string.IsNullOrEmpty(root) && name.EndsWith(root, StringComparison.Ordinal))
            {
                string displayedRoot = PlaceText.Present(root);
                string prefix = name.Substring(0, name.Length - root.Length);
                if (displayedRoot != root && PlaceText.TryText("Terrain:" + QuestText.Part(style.Name) + prefix, out string template))
                    PlaceText.Remember(original, template.StartReplace().SetArgument("name", displayedRoot, Silent: true).ToString());
            }
            return original;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            int clear = code.FindIndex(instruction => instruction.Calls(Clear));
            int finish = code.FindIndex(instruction => instruction.Calls(ApplyFormats));
            if (clear <= 0 || clear + 1 >= code.Count || finish <= clear || code[clear + 1].opcode != OpCodes.Pop
                || !(code[clear - 1].operand is FieldInfo field) || field.DeclaringType != typeof(NameStyle) || field.Name != "SB"
                || code.Count(instruction => instruction.Calls(Clear)) != 1 || code.Count(instruction => instruction.Calls(ApplyFormats)) != 1)
                return code;

            var stores = new List<(int Index, int Pool)>();
            for (int i = clear + 2; i < finish; i++)
            {
                if (!code[i].Calls(AppendString))
                    continue;
                var before = code[i - 1].operand;
                if (before is FieldInfo separator && separator.DeclaringType == typeof(NameStyle)
                    && (separator.Name == nameof(NameStyle.HyphenSeparator) || separator.Name == nameof(NameStyle.NameSeparator)))
                    stores.Add((i, -1));
                else if (before is MethodInfo draw && draw.DeclaringType == typeof(NameElementExtensions)
                    && draw.Name == nameof(NameElementExtensions.GetRandomNameElement) && draw.IsGenericMethod)
                {
                    int pool = Array.IndexOf(new[] { typeof(NamePrefix), typeof(NameInfix), typeof(NamePostfix) }, draw.GetGenericArguments()[0]);
                    if (pool >= 0)
                        stores.Add((i, pool));
                }
            }
            int templates = code.FindIndex(instruction => instruction.operand is FieldInfo value
                && value.DeclaringType == typeof(NameStyle) && value.Name == nameof(NameStyle.Templates));
            if (!stores.Select(store => store.Pool).SequenceEqual(new[] { 0, -1, 1, -1, 2, -1, -1 })
                || stores.Any(store => !Unlabelled(code[store.Index])) || !Unlabelled(code[finish])
                || templates <= stores.Last().Index + 2 || templates >= finish
                || code[templates - 1].opcode != OpCodes.Ldarg_0 || code[templates - 1].blocks.Count != 0
                || code[templates - 2].opcode != OpCodes.Stloc_1 || code[finish - 1].opcode != OpCodes.Ldloc_1)
                return code;

            var local = generator.DeclareLocal(typeof(Draw));
            var baseName = generator.DeclareLocal(typeof(string));
            code[finish] = CodeInstruction.Call(typeof(PlaceNameGenerationPatch), nameof(Finish));
            code.InsertRange(finish, new[]
            {
                new CodeInstruction(OpCodes.Ldloc, local),
                new CodeInstruction(OpCodes.Ldloc, baseName),
                new CodeInstruction(OpCodes.Ldarg_1),
            });
            // Both the raw-roll and the recursive base branch reach the original template selection here.
            var captureBase = new CodeInstruction(OpCodes.Ldloc_1);
            captureBase.labels.AddRange(code[templates - 1].labels);
            code[templates - 1].labels.Clear();
            code.InsertRange(templates - 1, new[] { captureBase, new CodeInstruction(OpCodes.Stloc, baseName) });
            foreach (var store in stores.AsEnumerable().Reverse())
            {
                code[store.Index] = CodeInstruction.Call(typeof(PlaceNameGenerationPatch), nameof(Append));
                code.InsertRange(store.Index, new[]
                {
                    new CodeInstruction(OpCodes.Ldloc, local),
                    new CodeInstruction(OpCodes.Ldc_I4, store.Pool),
                });
            }
            code.InsertRange(clear + 2, new[]
            {
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldarg_1),
                CodeInstruction.Call(typeof(PlaceNameGenerationPatch), nameof(Begin)),
                new CodeInstruction(OpCodes.Stloc, local),
            });
            return code;
        }

        internal static bool Unlabelled(CodeInstruction instruction) => instruction.labels.Count == 0 && instruction.blocks.Count == 0;
    }

    [HarmonyPatch]
    internal static class ZoneCaptionPatch
    {
        private static readonly MethodInfo Status = AccessTools.Method(typeof(PlayerStatusBar), "BeginEndTurn");
        private static readonly MethodInfo SidebarRender = AccessTools.Method(typeof(Sidebar), nameof(Sidebar.Render));

        private static IEnumerable<MethodBase> TargetMethods() => new[] { Status, SidebarRender }.Where(method => method != null);

        private static string StatusCaption(Zone zone) => PlaceText.ZoneCaption(zone.DisplayName, zone.ZoneID);

        private static string SidebarCaption(WorldFactory factory, string zoneId)
            => PlaceText.ZoneCaption(factory.ZoneDisplayName(zoneId), zoneId);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            bool modern = original == Status;
            var getter = modern ? AccessTools.PropertyGetter(typeof(Zone), nameof(Zone.DisplayName))
                : AccessTools.Method(typeof(WorldFactory), nameof(WorldFactory.ZoneDisplayName));
            var matches = Enumerable.Range(0, code.Count).Where(i => code[i].Calls(getter)).ToArray();
            if (matches.Length != (modern ? 2 : 1) || matches.Any(i => !PlaceNameGenerationPatch.Unlabelled(code[i])))
                return code;
            foreach (int i in matches)
                code[i] = CodeInstruction.Call(typeof(ZoneCaptionPatch), modern ? nameof(StatusCaption) : nameof(SidebarCaption));
            return code;
        }
    }

    [HarmonyPatch(typeof(JournalMapNote), nameof(JournalMapNote.GetDisplayText))]
    internal static class MapNoteDisplayPatch
    {
        private static void Postfix(JournalMapNote __instance, ref string __result)
        {
            string source = __instance.Text;
            string display = PlaceText.MapName(__instance);
            if (display != source && !string.IsNullOrEmpty(source) && __result != null
                && __result.StartsWith(source, StringComparison.Ordinal))
                __result = display + __result.Substring(source.Length);
        }
    }

    [HarmonyPatch(typeof(JournalMapNote), nameof(JournalMapNote.Reveal))]
    internal static class MapNoteRevealPatch
    {
        internal static string Render(string original, JournalMapNote note, bool forgotten)
        {
            if (!QuestText.IsChinese)
                return original;
            bool ruins = forgotten && (note.Category == "Ruins" || note.Category == "Ruins with Becoming Nooks");
            string key = "Reveal:" + note.Category + (ruins ? " (forgotten)" : "");
            if (!PlaceText.TryText(key, out string template) || !PlaceText.TryText("Tab:Locations", out string tab))
                return original;
            var builder = template.StartReplace().SetArgument("tab", tab, Silent: true);
            if (!ruins)
                builder.SetArgument("place", PlaceText.MapName(note) ?? "", Silent: true);
            return builder.ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var message = AccessTools.Method(typeof(IBaseJournalEntry), nameof(IBaseJournalEntry.DisplayMessage));
            var forgotten = AccessTools.Method(typeof(QudHistoryFactory), nameof(QudHistoryFactory.GetForgottenRuinsName));
            int flag = code.FindIndex(instruction => instruction.Calls(forgotten));
            int i = code.FindIndex(instruction => instruction.Calls(message));
            if (flag < 0 || flag + 2 >= code.Count || code[flag + 2].opcode != OpCodes.Stloc_1
                || i < 2 || code[i - 2].opcode != OpCodes.Ldloc_2 || code[i - 1].opcode != OpCodes.Ldnull
                || code.Count(instruction => instruction.Calls(message)) != 1 || !PlaceNameGenerationPatch.Unlabelled(code[i - 1]))
                return code;
            code.InsertRange(i - 1, new[]
            {
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldloc_1),
                CodeInstruction.Call(typeof(MapNoteRevealPatch), nameof(Render)),
            });
            return code;
        }
    }

    [HarmonyPatch]
    internal static class TerminalInsightPatch
    {
        private const string Header = "Ereshkigal delivers insight from the Thin World:\n\n";

        private static IEnumerable<MethodBase> TargetMethods()
        {
            var callback = FixedNoticePatch.FindCaller(0x0600D487, "XRL.UI.GritGateTerminalScreenKnowledge::<.ctor>b__3_0");
            if (callback != null)
                yield return callback;
        }

        internal static string Render(string header, string detail, IBaseJournalEntry note)
        {
            if (!QuestText.IsChinese || !PlaceText.TryText("Insight:Header", out string title)
                || !PlaceText.TryText(note is JournalMapNote ? "Insight:Map" : "Insight:Entry", out string template))
                return string.Concat(header, detail);
            string text = note is JournalMapNote map ? PlaceText.MapName(map) : note.GetShortText();
            return template.StartReplace().SetArgument("header", title, Silent: true)
                .SetArgument("detail", text ?? "", Silent: true).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var pick = AccessTools.Method(typeof(JournalAPI), nameof(JournalAPI.GetRandomUnrevealedNote));
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var popup = AccessTools.Method(typeof(Popup), nameof(Popup.Show));
            int note = code.FindIndex(instruction => instruction.Calls(pick));
            if (note < 0 || note + 1 >= code.Count || code[note + 1].opcode != OpCodes.Stloc_0)
                return code;
            var match = Enumerable.Range(2, code.Count - 2).Where(i => code[i].Calls(concat)
                && code[i - 1].opcode == OpCodes.Ldloc_1 && code[i - 2].opcode == OpCodes.Ldstr
                && (code[i - 2].operand as string)?.Replace("\r\n", "\n") == Header
                && i + 8 < code.Count && code[i + 8].Calls(popup)
                && Enumerable.Range(i + 1, 7).All(k => FixedNoticePatch.SimpleArgument(code[k])))
                .ToArray();
            if (match.Length != 1 || !PlaceNameGenerationPatch.Unlabelled(code[match[0]]))
                return code;
            int index = match[0];
            code[index] = CodeInstruction.Call(typeof(TerminalInsightPatch), nameof(Render));
            code.Insert(index, new CodeInstruction(OpCodes.Ldloc_0));
            return code;
        }
    }
}
