namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Runtime.CompilerServices;
    using System.Text.RegularExpressions;
    using ConsoleLib.Console;
    using HarmonyLib;
    using JoppaTutorial;
    using XRL;
    using XRL.Core;
    using XRL.Language;
    using XRL.UI;
    using XRL.World;

    [HarmonyPatch(typeof(XRLCore), nameof(XRLCore.PlayerTurn))]
    internal static class PlayerTurnDisplayPatch
    {
        private const string Movement = "QudL10n.WorldExploration.MovementMenu";
        private const string Seed = "QudL10n.RightPanelLog.LOC-000615";
        private const string Mark = "〔第2轮〕";
        private const string SeedControls = " {{W|C}} - Copy seed  {{W|ESC}} - Exit ";
        private static readonly Regex SeedReport = new(@"\A\n\n           (?<mode>.*?) mode\.\n\n           Turn (?<turn>[^\n]+)\n\n          World seed: (?<seed>.*?)     \n\n\n   \z");
        private static readonly string[] MovementSuffixes = {
            " [attack]", " {{W|[attack]}}", " [toggled off]", " [toggled on]", " {{g|[toggled on]}}",
        };

        private static string Text(string scope, string key)
            => Strings.TryGetString(scope, key, out string value) && !string.IsNullOrEmpty(value) ? value : null;

        internal static string Label(string raw)
            => QuestText.IsChinese && PlayerTurnLabels.Scopes.TryGetValue(raw, out string scope) ? Text(scope, raw) ?? raw : raw;

        internal static string FormatSeedReport(string raw)
        {
            if (!QuestText.IsChinese || Text(Seed, "Report") is not string frame)
                return raw;
            var match = SeedReport.Match(raw);
            if (!match.Success)
                return raw;
            string mode = match.Groups["mode"].Value;
            if (mode.Length != 0 && mode != "Report" && mode != "Controls")
                mode = Text(Seed, mode) ?? mode;
            return frame.StartReplace().SetArgument("mode", NativeParameterReplacers.StripRoundMarks(mode), Silent: true)
                .SetArgument("turn", match.Groups["turn"].Value, Silent: true)
                .SetArgument("seed", match.Groups["seed"].Value, Silent: true).ToString();
        }

        internal static string FormatSeedControls(string raw)
            => QuestText.IsChinese && raw == SeedControls ? Text(Seed, "Controls") ?? raw : raw;

        private static Keys ShowSeed(string message, string prompt, string title, string payload, bool log, string copyMessage)
            => Popup.ShowBlockWithCopy(FormatSeedReport(message), FormatSeedControls(prompt), title, payload, log, copyMessage);

        internal static string[] MovementRows(GetMovementCapabilitiesEvent movement)
        {
            var labels = movement.Descriptions.ToArray();
            if (!QuestText.IsChinese || labels.Length != movement.Abilities.Count)
                return labels;
            for (int index = 0; index < labels.Length; index++)
            {
                string raw = labels[index];
                var ability = movement.Abilities[index];
                bool grey = ability != null && !ability.IsUsable && raw.StartsWith("{{K|", StringComparison.Ordinal) && raw.EndsWith("}}", StringComparison.Ordinal);
                string original = grey ? raw[4..^2] : raw;
                string label = original;
                string suffix = "";
                bool translatedSuffix = false;
                // The original appends the attack label before the toggle label.
                for (int suffixIndex = MovementSuffixes.Length - 1; suffixIndex >= 0; suffixIndex--)
                {
                    string key = MovementSuffixes[suffixIndex];
                    if (!label.EndsWith(key, StringComparison.Ordinal))
                        continue;
                    label = label[..^key.Length];
                    string text = Text(Movement, key);
                    suffix = (text == null ? key : NativeParameterReplacers.StripRoundMarks(text)) + suffix;
                    translatedSuffix |= text != null;
                }
                string localized = Text(Movement, label) ?? (ability != null && ability.DisplayName == label
                    ? AbilityStatusText.AbilityName(ability) : label);
                if (label == localized && !translatedSuffix)
                    continue;
                string rendered = NativeParameterReplacers.StripRoundMarks(localized) + suffix + Mark;
                labels[index] = grey ? rendered.Color("K") : rendered;
            }
            return labels;
        }

        [HarmonyPriority(Priority.Last)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var label = AccessTools.Method(typeof(PlayerTurnDisplayPatch), nameof(Label));
            var seed = AccessTools.Method(typeof(Popup), nameof(Popup.ShowBlockWithCopy));
            var descriptions = AccessTools.Field(typeof(GetMovementCapabilitiesEvent), nameof(GetMovementCapabilitiesEvent.Descriptions));
            var toArray = AccessTools.Method(typeof(List<string>), nameof(List<string>.ToArray));
            var openLabels = new HashSet<int>();
            var getPoints = AccessTools.Method(typeof(GetPointsOfInterestEvent), nameof(GetPointsOfInterestEvent.GetFor));
            int collect = code.FindIndex(op => op.Calls(getPoints));
            int poiTitle = code.FindIndex(op => op.LoadsConstant("Go to which point of interest?"));
            var points = collect >= 0 && collect + 1 < code.Count && code[collect + 1].IsStloc() ? code[collect + 1].operand as LocalBuilder : null;
            var options = poiTitle >= 0 && poiTitle + 21 < code.Count && code[poiTitle + 4].IsLdloc() ? code[poiTitle + 4].operand as LocalBuilder : null;
            var hotkeys = poiTitle >= 0 && poiTitle + 21 < code.Count && code[poiTitle + 5].IsLdloc() ? code[poiTitle + 5].operand as LocalBuilder : null;
            bool bindPoi = points?.LocalType == typeof(List<PointOfInterest>) && options?.LocalType == typeof(string[])
                && hotkeys?.LocalType == typeof(char[]) && PlaceNameGenerationPatch.Unlabelled(code[poiTitle])
                && code[poiTitle + 21].LoadsConstant("CmdMoveToPointOfInterestMenu");
            for (int i = 0; i < code.Count; i++)
            {
                var op = code[i];
                if (op.operand is not MethodInfo method)
                    continue;
                if ((method.DeclaringType == typeof(PickDirection) && method.Name == nameof(PickDirection.ShowPicker))
                    || (method.DeclaringType == typeof(Popup) && method.Name == nameof(Popup.PickGameObject)))
                {
                    int precedingOpen = code.FindLastIndex(i - 1, Math.Min(i, 22), item => item.LoadsConstant("Open"));
                    if (precedingOpen >= 0)
                        openLabels.Add(precedingOpen);
                }
                if (op.Calls(seed))
                    op.operand = AccessTools.Method(typeof(PlayerTurnDisplayPatch), nameof(ShowSeed));
                if (i > 0 && op.Calls(toArray) && code[i - 1].LoadsField(descriptions))
                {
                    code[i - 1].opcode = OpCodes.Nop;
                    code[i - 1].operand = null;
                    op.opcode = OpCodes.Call;
                    op.operand = AccessTools.Method(typeof(PlayerTurnDisplayPatch), nameof(MovementRows));
                }
            }
            for (int i = 0; i < code.Count; i++)
            {
                if (bindPoi && i == poiTitle)
                {
                    yield return new CodeInstruction(OpCodes.Ldloc, points);
                    yield return new CodeInstruction(OpCodes.Ldloc, options);
                    yield return new CodeInstruction(OpCodes.Ldloc, hotkeys);
                    yield return CodeInstruction.Call(typeof(TutorialPoiDisplayPatch), nameof(TutorialPoiDisplayPatch.Bind));
                }
                var op = code[i];
                yield return op;
                if (op.opcode == OpCodes.Ldstr && op.operand is string raw &&
                    (raw == "Open" ? openLabels.Contains(i) : PlayerTurnLabels.Scopes.ContainsKey(raw)))
                    yield return new CodeInstruction(OpCodes.Call, label);
            }
        }
    }

    [HarmonyPatch(typeof(ExploreJoppa), nameof(ExploreJoppa.LateUpdate))]
    internal static class TutorialPoiDisplayPatch
    {
        private sealed class Selection
        {
            internal string ControlId;
        }

        private static readonly ConditionalWeakTable<ExploreJoppa, Selection> Selections = new();

        internal static void Bind(List<PointOfInterest> points, string[] options, char[] hotkeys)
        {
            if (QuestText.IsChinese && TutorialManager.currentStep is ExploreJoppa tutorial)
                BindOption(tutorial, points, options, hotkeys);
        }

        internal static void BindOption(ExploreJoppa tutorial, List<PointOfInterest> points, string[] options, char[] hotkeys)
        {
            int index = tutorial.mehmet == null ? -1 : points.FindIndex(point => point.Object == tutorial.mehmet);
            Selections.GetValue(tutorial, _ => new Selection()).ControlId = index < 0 ? null
                : "QudTextMenuItem:" + Popup.GetPopupOption(index, options, hotkeys).simpleText;
        }

        internal static string Highlight(string raw, ExploreJoppa tutorial)
            => QuestText.IsChinese && Selections.TryGetValue(tutorial, out var selection) ? selection.ControlId ?? raw : raw;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var op in instructions)
            {
                yield return op;
                if (op.LoadsConstant("QudTextMenuItem:mehmet [ne]"))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return CodeInstruction.Call(typeof(TutorialPoiDisplayPatch), nameof(Highlight));
                }
            }
        }
    }
}
