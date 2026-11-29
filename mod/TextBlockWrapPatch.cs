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
