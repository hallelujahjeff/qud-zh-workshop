namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Runtime.CompilerServices;
    using ConsoleLib.Console;
    using HarmonyLib;
    using Qud.API;
    using XRL;
    using XRL.Core;
    using XRL.Language;
    using XRL.UI;
    using XRL.World.Encounters;

    [HarmonyPatch]
    internal static class WorldBootDimensionPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(DimensionManager), nameof(DimensionManager.IsValueTaken_PsychicFactions));
            yield return AccessTools.DeclaredMethod(typeof(DimensionManager), nameof(DimensionManager.IsValueTaken_ExtraDimensions));
        }

        private static string ValueText(object value) => value?.ToString();

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var toString = AccessTools.DeclaredMethod(typeof(object), nameof(ToString));
            var calls = code.Where(op => op.Calls(toString)).ToArray();
            if (calls.Length == 2)
            {
                var safeText = AccessTools.DeclaredMethod(typeof(WorldBootDimensionPatch), nameof(ValueText));
                foreach (var op in calls)
                {
                    op.opcode = OpCodes.Call;
                    op.operand = safeText;
                }
            }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class LoadingStatusDisplayPatch
    {
        private static MethodBase TargetMethod()
            => AccessTools.AsyncMoveNext(AccessTools.DeclaredMethod(typeof(Qud.UI.LoadingStatusWindow), nameof(Qud.UI.LoadingStatusWindow.SetLoadingTextAsync)));

        internal static string Text(string raw)
            => raw != null && QuestText.IsChinese && LoadingLabels.Text.TryGetValue(raw, out string localized) ? localized : raw;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var set = AccessTools.DeclaredMethod(typeof(UITextSkin), nameof(UITextSkin.SetText), new[] { typeof(string) });
            var status = AccessTools.DeclaredField(typeof(Qud.UI.LoadingStatusWindow), nameof(Qud.UI.LoadingStatusWindow.StatusText));
            int[] writes = Enumerable.Range(2, code.Count - 2).Where(i => code[i].Calls(set)
                && code.Skip(Math.Max(0, i - 5)).Take(Math.Min(5, i)).Any(op => op.LoadsField(status))).ToArray();
            if (writes.Length == 1)
                code.Insert(writes[0], CodeInstruction.Call(typeof(LoadingStatusDisplayPatch), nameof(Text)).MoveLabelsFrom(code[writes[0]]));
            return code;
        }
    }

    [HarmonyPatch(typeof(Progress), nameof(Progress.draw))]
    internal static class ClassicProgressDisplayPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var text = AccessTools.DeclaredField(typeof(Progress), "currentProgressText");
            int[] reads = Enumerable.Range(0, code.Count).Where(i => code[i].LoadsField(text)).ToArray();
            if (reads.Length == 2)
                code.Insert(reads[1] + 1, CodeInstruction.Call(typeof(LoadingStatusDisplayPatch), nameof(LoadingStatusDisplayPatch.Text)));
            return code;
        }
    }

    [HarmonyPatch]
    internal static class MissingSaveDisplayPatch
    {
        private static MethodBase TargetMethod()
            => AccessTools.AsyncMoveNext(AccessTools.DeclaredMethod(typeof(XRLGame), nameof(XRLGame.LoadGame)));

        private static string Message(string header, string open, string path, string close)
        {
            string frame = ClassicInterfaceText.Find("QudL10n.RightPanelLog.LOC-006574", "Missing");
            return frame == null ? string.Concat(header, open, path, close)
                : frame.StartReplace().SetArgument("path", path, Silent: true).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string), typeof(string) });
            var sanitized = AccessTools.DeclaredMethod(typeof(DataManager), nameof(DataManager.SanitizePathForDisplay));
            var popup = AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.Show));
            int[] sites = Enumerable.Range(8, code.Count - 16).Where(i => code[i].Calls(concat)
                && code[i - 1].LoadsConstant(")") && code[i - 2].Calls(sanitized) && code[i - 5].LoadsConstant(" (")
                && code[i - 8].LoadsConstant("GameMain NoSavedGame") && code[i + 8].Calls(popup)).ToArray();
            if (sites.Length == 1)
                code[sites[0]].operand = AccessTools.DeclaredMethod(typeof(MissingSaveDisplayPatch), nameof(Message));
            return code;
        }
    }

    [HarmonyPatch]
    internal static class LegacyStartDisplayPatch
    {
        internal const string Scope = "QudL10n.SystemUI.LegacyMainMenu";
        private const string First = "{{W|N}}ew game";
        private const string FirstWithoutHotkeys = "New game";
        private const string Redeem = "Redeem a Code";

        internal static string Label(string raw) => ClassicInterfaceText.Compact(Scope, raw);

        internal static string CodePrompt(string raw) => ClassicInterfaceText.Find("QudL10n.SystemUI", raw) ?? raw;

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(XRLCore), nameof(XRLCore._Start));
            yield return AccessTools.AsyncMoveNext(AccessTools.DeclaredMethod(typeof(Qud.UI.MainMenu), "SelectedInfo"));
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            bool drawing = false;
            bool legacy = original.DeclaringType == typeof(XRLCore);
            foreach (var op in instructions)
            {
                if (legacy && (op.LoadsConstant(First) || op.LoadsConstant(FirstWithoutHotkeys)))
                    drawing = true;
                if (op.operand is MethodInfo method && method.DeclaringType == typeof(TextConsole) && method.Name == nameof(TextConsole.DrawBuffer))
                    drawing = false;
                yield return op;
                if (drawing && op.opcode == OpCodes.Ldstr && op.operand is string label
                    && label != "{{Y|>}}" && label != "ModManager"
                    && !label.StartsWith("Pick:", StringComparison.Ordinal) && !label.StartsWith("Select:", StringComparison.Ordinal))
                    yield return CodeInstruction.Call(typeof(LegacyStartDisplayPatch), nameof(Label));
                else if (op.LoadsConstant(Redeem))
                    yield return CodeInstruction.Call(typeof(LegacyStartDisplayPatch), nameof(CodePrompt));
            }
        }
    }

    [HarmonyPatch]
    internal static class SaveModDisplayPatch
    {
        internal const string Scope = "QudL10n.SystemUI.SaveMods";
        private static readonly HashSet<string> Labels = new()
        {
            "One or more mods enabled in this save are {{red|not available}}:{{red|", "}}Do you still wish to try to load this save?",
            "Incomplete Mod Configuration", "These mods are {{red|disabled}} in the save:{{red|",
            "These mods are {{green|enabled}} in the save:{{green|", "Restart using save game's mod configuration",
            "Load keeping current mod configuration", "Mod Configuration Differs",
        };

        private static MethodBase TargetMethod()
            => AccessTools.AsyncMoveNext(AccessTools.DeclaredMethod(typeof(XRLCore), nameof(XRLCore.RestoreModsLoadedAsync)));

        internal static string Label(string raw) => raw.StartsWith("}}", StringComparison.Ordinal)
            ? ClassicInterfaceText.Find(Scope, raw) ?? raw : ClassicInterfaceText.Compact(Scope, raw);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var op in instructions)
            {
                yield return op;
                if (op.opcode == OpCodes.Ldstr && op.operand is string label && Labels.Contains(label))
                    yield return CodeInstruction.Call(typeof(SaveModDisplayPatch), nameof(Label));
            }
        }
    }

    [HarmonyPatch]
    internal static class SaveSummaryDisplayPatch
    {
        internal const string Scope = "QudL10n.SystemUI.Save";
        private const string SavedClass = "QudL10n.SystemUI.SavedClass";
        private const string SavedMode = "QudL10n.RightPanelLog.LOC-000615";

        private static MethodBase TargetMethod()
            => AccessTools.AsyncMoveNext(AccessTools.DeclaredMethod(typeof(SavesAPI), nameof(SavesAPI.ReadSaveJson)));

        internal static SaveGameInfo Present(SaveGameInfo save)
        {
            if (!QuestText.IsChinese || save?.json is not SaveGameJSON data)
                return save;

            string subtitle = string.IsNullOrWhiteSpace(data.GenoSubType) ? "" : " · " + ClassicInterfaceText.Compact(SavedClass, data.GenoSubType);
            string mode = string.IsNullOrWhiteSpace(data.GameMode) ? "" : " · " + (data.GameMode is "Report" or "Controls"
                ? data.GameMode : ClassicInterfaceText.Compact(SavedMode, data.GameMode));
            if (CharacterSheetText.Frame(Scope, "SaveDescription", ("level", data.Level.ToString()), ("subtype", subtitle), ("mode", mode)) is string description)
                save.Description = NativeParameterReplacers.StripRoundMarks(description);

            if (!string.IsNullOrEmpty(data.Location) && PlaceText.TryText("Fixed:" + data.Location, out string location))
                save.Info = Strings._T("QudAPISaves InfoInfo", "=location=, =ingametime= turn =turn=")
                    .SetArgument("location", NativeParameterReplacers.StripRoundMarks(location)).SetArgument("ingametime", data.InGameTime)
                    .SetArgument("turn", data.Turn).ToString();
            return save;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var complete = AccessTools.Method(typeof(AsyncTaskMethodBuilder<SaveGameInfo>),
                nameof(AsyncTaskMethodBuilder<SaveGameInfo>.SetResult), new[] { typeof(SaveGameInfo) });
            foreach (var op in instructions)
            {
                if (op.Calls(complete) && PlaceNameGenerationPatch.Unlabelled(op))
                    yield return CodeInstruction.Call(typeof(SaveSummaryDisplayPatch), nameof(Present));
                yield return op;
            }
        }
    }

    [HarmonyPatch]
    internal static class SaveListDisplayPatch
    {
        internal const string Scope = SaveSummaryDisplayPatch.Scope;
        private const string ControlDivider = "]-Load Game [";
        private const string ControlEnd = "]-Delete Game ";
        private static readonly MethodInfo Legacy
            = AccessTools.AsyncMoveNext(AccessTools.DeclaredMethod(typeof(XRLCore), nameof(XRLCore.SaveManagement)));

        private static IEnumerable<MethodBase> TargetMethods() => new[] { Legacy, AccessTools.DeclaredMethod(typeof(SaveManagementRow), "setData") };

        internal static string Timestamp(string raw)
        {
            if (string.IsNullOrEmpty(raw) || ClassicInterfaceText.Find(Scope, "TimestampFormat") is not string format)
                return raw;
            var current = CultureInfo.CurrentCulture;
            var english = CultureInfo.GetCultureInfo("en-US");
            const DateTimeStyles styles = DateTimeStyles.AllowWhiteSpaces;
            string Pattern(CultureInfo culture) => culture.DateTimeFormat.LongDatePattern + " 'at' " + culture.DateTimeFormat.LongTimePattern;
            if (DateTime.TryParseExact(raw, Pattern(current), current, styles, out var time)
                || DateTime.TryParseExact(raw, Pattern(english), english, styles, out time))
                return time.ToString(NativeParameterReplacers.StripRoundMarks(format), CultureInfo.InvariantCulture);
            return raw;
        }

        internal static string Controls(string[] pieces)
            => QuestText.IsChinese && pieces.Length == 5 && pieces[2] == ControlDivider && pieces[4] == ControlEnd
                && CharacterSheetText.Frame(Scope, "Controls", ("accept", pieces[1]), ("delete", pieces[3])) is string result
                ? NativeParameterReplacers.StripRoundMarks(result) : string.Concat(pieces);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var time = AccessTools.Field(typeof(SaveGameInfo), nameof(SaveGameInfo.SaveTime));
            var pack = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            for (int index = 0; index < code.Count; index++)
            {
                var op = code[index];
                if (original == Legacy && index >= 2 && op.Calls(pack) && code[index - 2].LoadsConstant(ControlEnd))
                    op.operand = AccessTools.Method(typeof(SaveListDisplayPatch), nameof(Controls));
                yield return op;
                if (op.LoadsField(time) && (original != Legacy || index + 1 < code.Count && code[index + 1].LoadsConstant(1)))
                    yield return CodeInstruction.Call(typeof(SaveListDisplayPatch), nameof(Timestamp));
            }
        }
    }
}
