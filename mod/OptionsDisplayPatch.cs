namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Text.RegularExpressions;
    using HarmonyLib;
    using Qud.UI;
    using XRL;
    using XRL.UI;
    using XRL.World.Text;

    internal static class OptionDisplayText
    {
        private const string ValuePrefix = "QudL10n.SystemUI.OptionValue.";
        private const string HelpScope = "QudL10n.SystemUI.OptionHelp";
        private const string UnknownScope = "QudL10n.SystemUI.ControlLabels";
        internal const string UnknownPrefix = "Unhandled ";
        private static readonly Regex HelpWhitespace = new(@"\s+");

        internal static string Category(string raw) => ClassicInterfaceText.Compact("QudL10n.SystemUI.OptionCategory", raw);

        internal static string Title(string raw) => ClassicInterfaceText.Compact("QudL10n.SystemUI.OptionTitle", raw);

        internal static string Help(string raw)
        {
            if (!QuestText.IsChinese || string.IsNullOrWhiteSpace(raw))
                return raw;
            return ClassicInterfaceText.Find(HelpScope, HelpWhitespace.Replace(raw.Trim(), " ")) ?? raw;
        }

        internal static string Value(GameOption option, int index)
            => ClassicInterfaceText.Compact(ValuePrefix + option.ID, option.DisplayValues[index]);

        internal static string SelectedValue(GameOption option, int index)
            => QuestText.IsChinese && index < option.DisplayValues.Length
                ? Value(option, index) : option.Values[index];

        internal static string Unknown(string raw)
        {
            if (!QuestText.IsChinese || !raw.StartsWith(UnknownPrefix, StringComparison.Ordinal))
                return raw;
            int separator = raw.IndexOf(':', UnknownPrefix.Length);
            if (separator < 0 || ClassicInterfaceText.Find(UnknownScope, "UnknownOption") is not string frame)
                return raw;
            return NativeParameterReplacers.StripRoundMarks(frame).StartReplace()
                .SetArgument("type", raw[UnknownPrefix.Length..separator], Silent: true)
                .SetArgument("id", raw[(separator + 1)..], Silent: true).ToString();
        }
    }

    [HarmonyPatch(typeof(OptionsUI), nameof(OptionsUI.Show))]
    internal static class ClassicOptionsDisplayPatch
    {
        private const string Scope = "QudL10n.SystemUI.Options";
        private const string Restart = "QudL10n.SystemUI.OptionsRestart";
        private static readonly HashSet<string> Labels = new()
        {
            "[ &wGame Options&y ]", " &WESC&y - Exit ", "&W<< &K[more]  ",
            "  &K[more] &W>>", " [&WSpace&y-change option] ", "&W<More...>",
        };
        private const string Save = "Would you like to save your changes?";
        private const string RestartStart = "These options require a game restart to take effect:\n";
        private const string RestartEnd = "\n\nDo you want to do so now?";

        internal static string Label(string raw) => raw switch
        {
            Save => ClassicKeyMappingPatch.Label(raw),
            RestartStart => ClassicInterfaceText.Compact(Restart, raw),
            RestartEnd => ClassicInterfaceText.Find(Restart, raw) ?? raw,
            _ => ClassicInterfaceText.Compact(Scope, raw),
        };

        [HarmonyPriority(Priority.Last)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var title = AccessTools.Field(typeof(GameOption), nameof(GameOption.DisplayText));
            var values = AccessTools.Field(typeof(GameOption), nameof(GameOption.Values));
            var display = AccessTools.Field(typeof(GameOption), nameof(GameOption.DisplayValues));
            for (int index = 0; index < code.Count; index++)
            {
                var op = code[index];
                bool selected = index >= 5 && op.LoadsField(values) && code[index - 5].LoadsConstant("  &W");
                if (selected || op.LoadsField(display))
                {
                    int read = code.FindIndex(index + 1, Math.Min(4, code.Count - index - 1), item => item.opcode == OpCodes.Ldelem_Ref);
                    if (read > index && code.Skip(index + 1).Take(read - index).All(PlaceNameGenerationPatch.Unlabelled))
                    {
                        op.opcode = OpCodes.Nop;
                        op.operand = null;
                        code[read].opcode = OpCodes.Call;
                        code[read].operand = AccessTools.Method(typeof(OptionDisplayText),
                            selected ? nameof(OptionDisplayText.SelectedValue) : nameof(OptionDisplayText.Value));
                    }
                }

                yield return op;
                if (op.opcode == OpCodes.Ldstr && op.operand is string label && (Labels.Contains(label) || label is Save or RestartStart or RestartEnd))
                    yield return CodeInstruction.Call(typeof(ClassicOptionsDisplayPatch), nameof(Label));
                if (op.LoadsField(title))
                    yield return CodeInstruction.Call(typeof(OptionDisplayText), nameof(OptionDisplayText.Title));
                if (op.opcode == OpCodes.Ldfld && op.operand is FieldInfo category && category.Name == "Category"
                    && category.DeclaringType?.IsGenericType == true && category.DeclaringType.GetGenericTypeDefinition() == typeof(ConsoleTreeNode<>)
                    && index + 1 < code.Count && code[index + 1].LoadsConstant("&y"))
                    yield return CodeInstruction.Call(typeof(OptionDisplayText), nameof(OptionDisplayText.Category));
            }
        }
    }

    [HarmonyPatch]
    internal static class ModernOptionRowDisplayPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
            => new[] { typeof(OptionsCheckboxRow), typeof(OptionsComboBoxRow), typeof(OptionsSliderRow),
                typeof(OptionsMenuButtonRow), typeof(OptionsUnknownTypeRow) }
                .Select(type => AccessTools.Constructor(type, new[] { typeof(GameOption) }));

        private static void Postfix(OptionsDataRow __instance)
        {
            string title = OptionDisplayText.Title(__instance.Title);
            if (title != __instance.Title)
            {
                __instance.Title = title;
                __instance.SearchWords += " " + title;
            }
            __instance.HelpText = OptionDisplayText.Help(__instance.HelpText);
        }
    }

    [HarmonyPatch(typeof(OptionsComboBoxRow), nameof(OptionsComboBoxRow.DisplayOptions), MethodType.Getter)]
    internal static class ModernOptionValuesDisplayPatch
    {
        private static void Postfix(OptionsComboBoxRow __instance, ref string[] __result)
        {
            if (!QuestText.IsChinese)
                return;
            GameOption option = __instance.Option;
            __result = Enumerable.Range(0, __result.Length).Select(index => OptionDisplayText.Value(option, index)).ToArray();
        }
    }

    [HarmonyPatch(typeof(OptionsScreen), "<OptionsMenu>b__22_0")]
    internal static class ModernOptionCategoryDisplayPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var title = AccessTools.Field(typeof(OptionsDataRow), nameof(OptionsDataRow.Title));
            var key = AccessTools.PropertyGetter(typeof(KeyValuePair<string, List<GameOption>>), "Key");
            for (int index = 0; index < code.Count; index++)
            {
                var op = code[index];
                if (index > 0 && op.StoresField(title) && code[index - 1].Calls(key))
                {
                    var display = CodeInstruction.Call(typeof(OptionDisplayText), nameof(OptionDisplayText.Category));
                    display.MoveLabelsFrom(op);
                    yield return display;
                }
                yield return op;
            }
        }
    }

    [HarmonyPatch(typeof(OptionsRow), nameof(OptionsRow.setData))]
    internal static class UnknownOptionDisplayPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat),
                new[] { typeof(string), typeof(string), typeof(string), typeof(string) });
            int start = code.FindIndex(op => op.LoadsConstant(OptionDisplayText.UnknownPrefix));
            int end = start < 0 ? -1 : code.FindIndex(start + 1, op => op.Calls(concat));
            for (int index = 0; index < code.Count; index++)
            {
                yield return code[index];
                if (index == end)
                    yield return CodeInstruction.Call(typeof(OptionDisplayText), nameof(OptionDisplayText.Unknown));
            }
        }
    }
}
