namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Text.RegularExpressions;
    using HarmonyLib;
    using ModelShark;
    using Qud.UI;
    using TMPro;
    using UnityEngine.UI;
    using XRL.Language;
    using XRL.UI;
    using XRL.World.Text;

    [HarmonyPatch(typeof(UITextSkin), "SetTheText")]
    internal static class ChineseDescriptionWrapPatch
    {
        private static readonly Regex NumberWithUnit = new Regex(@"(?<![&^0-9])[0-9]+[ \u00a0]*[年岁]");

        private static bool IsDescriptionBody(UITextSkin skin)
        {
            switch (skin.name)
            {
                case "Message":
                    return skin.GetComponentInParent<PopupMessage>(true)?.Message == skin;
                case "LongDescription":
                    return skin.GetComponentInParent<TooltipStyle>(true) != null;
                default:
                    return false;
            }
        }

        private static void Wrap(ReadOnlySpan<char> text, TextBuilder output, int width, int maxLines,
            int adjustFirstLine, UITextSkin skin)
        {
            if (ChineseBookLayout.Applies(skin.text) && IsDescriptionBody(skin))
            {
                var tmp = skin.GetComponent<TextMeshProUGUI>();
                if (tmp.richText && tmp.textWrappingMode is TextWrappingModes.Normal or TextWrappingModes.PreserveWhitespace)
                {
                    // TMP knows the final width and the font advances. Keep only the author's explicit line breaks.
                    output.Rebase(NumberWithUnit.Replace(text.ToString(), "<nobr>$0</nobr>"));
                    return;
                }
            }
            TextBlock.ParseSpan(text, output, width, maxLines, adjustFirstLine);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var wrap = AccessTools.DeclaredMethod(typeof(TextBlock), nameof(TextBlock.ParseSpan),
                new[] { typeof(ReadOnlySpan<char>), typeof(TextBuilder), typeof(int), typeof(int), typeof(int) });
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(wrap))
                {
                    yield return CodeInstruction.LoadArgument(0).MoveLabelsFrom(instruction);
                    yield return CodeInstruction.Call(typeof(ChineseDescriptionWrapPatch), nameof(Wrap));
                }
                else
                    yield return instruction;
            }
        }
    }

    [HarmonyPatch(typeof(TooltipManager), "SetTextAndSize")]
    internal static class ChineseTooltipLayoutPatch
    {
        private static void Postfix(TooltipTrigger trigger)
        {
            if (!QuestText.IsChinese || trigger?.Tooltip?.GameObject == null)
                return;

            var tooltip = trigger.Tooltip;
            var container = tooltip.TooltipStyle.mainTextContainer;
            if (container == null || container.preferredWidth <= 0 || trigger.maxTextWidth <= 0)
                return;

            float width = Math.Min(container.preferredWidth, trigger.maxTextWidth);
            bool changed = false;
            foreach (var skin in tooltip.GameObject.GetComponentsInChildren<UITextSkin>(true))
            {
                if (skin.name != "LongDescription" || !ChineseBookLayout.Applies(skin.text))
                    continue;

                var tmp = skin.GetComponent<TextMeshProUGUI>();
                if (tmp == null || !tmp.richText || tmp.textWrappingMode is not
                    (TextWrappingModes.Normal or TextWrappingModes.PreserveWhitespace))
                    continue;

                // TMP measures the unbroken paragraph when reporting its preferred
                // width. Bound the child as well as the container so the layout
                // gives TMP a finite line width for its existing glyph wrapping.
                var layout = skin.GetComponent<LayoutElement>() ?? skin.gameObject.AddComponent<LayoutElement>();
                layout.layoutPriority = 10;
                layout.minWidth = 0f;
                layout.preferredWidth = width;
                layout.flexibleWidth = 0f;
                changed = true;
            }

            if (changed)
            {
                container.minWidth = 0f;
                container.preferredWidth = width;
                LayoutRebuilder.ForceRebuildLayoutImmediate(tooltip.RectTransform);
            }
        }
    }

    [HarmonyPatch]
    internal static class TextBlockWrapPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(TextBlock), "ParseSpan", new[] { typeof(ReadOnlySpan<char>) });
            yield return AccessTools.DeclaredMethod(typeof(TextBlock), nameof(TextBlock.ParseSpan),
                new[] { typeof(ReadOnlySpan<char>), typeof(TextBuilder), typeof(int), typeof(int), typeof(int) });
        }

        private static bool StartsAfterNewline(ReadOnlySpan<char> text, int start)
            => start > 0 && text[start - 1] == '\n';

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var code = instructions.ToList();
            var findBreak = AccessTools.DeclaredMethod(typeof(Translator), nameof(Translator.NextPossibleLineBreakIndex));
            int textArgument = __originalMethod.IsStatic ? 0 : 1;
            int findBreakAt = code.FindIndex(op => op.Calls(findBreak));
            if (findBreakAt < 4 || !code[findBreakAt - 4].IsLdarg(textArgument) || !code[findBreakAt - 3].IsLdloc())
                return code;

            int fitsAt = code.FindIndex(findBreakAt + 1, op => op.opcode == OpCodes.Ble || op.opcode == OpCodes.Ble_Un);
            if (fitsAt < 0 || fitsAt + 4 >= code.Count || code[fitsAt].operand is not Label appendSegment
                || !code[fitsAt + 1].IsLdloc() || code[fitsAt + 2].opcode != OpCodes.Brfalse_S
                || !code[fitsAt + 3].LoadsConstant(0) || !code[fitsAt + 4].IsStloc()
                || code[fitsAt + 1].LocalIndex() != code[fitsAt + 4].LocalIndex()
                || code[fitsAt + 1].labels.Count != 0 || code[fitsAt + 1].blocks.Count != 0)
                return code;

            // An explicit newline already started a new line. The separator flag still refers to that consumed newline.
            code.InsertRange(fitsAt + 1, new[] {
                CodeInstruction.LoadArgument(textArgument),
                CodeInstruction.LoadLocal(code[findBreakAt - 3].LocalIndex()),
                CodeInstruction.Call(typeof(TextBlockWrapPatch), nameof(StartsAfterNewline)),
                new CodeInstruction(OpCodes.Brtrue, appendSegment),
            });
            return code;
        }
    }
}
