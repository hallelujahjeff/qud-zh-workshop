namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using ConsoleLib.Console;
    using HarmonyLib;
    using XRL;
    using XRL.Language;
    using XRL.UI;

    internal static class ChineseBookLayout
    {
        // Leave room for the reader's text inset and the page controls.
        private const int MaximumWidth = 64;
        private const int MaximumRows = 19;
        private const string Opening = "（［【《〈「『〔｛“‘([{";
        private const string Closing = "，。！？、：；）］】》〉」』〕｝”’…,.!?;:)]}";

        internal static bool Applies(string text) => QuestText.IsChinese && text != null && text.Any(IsHan);

        private static bool IsHan(char c) => c is >= '\u3400' and <= '\u9fff' or >= '\uf900' and <= '\ufaff';

        private static bool IsWide(char c)
            => IsHan(c) || c is >= '\u3000' and <= '\u30ff' or >= '\uff01' and <= '\uff60';

        private static bool CanBreak(char previous, char next)
            => Opening.IndexOf(previous) < 0 && Closing.IndexOf(next) < 0
                && (char.IsWhiteSpace(previous) || IsWide(previous) || IsWide(next));

        private static bool IsColorCode(ReadOnlySpan<char> text, int index)
            => index + 1 < text.Length && text[index] is '&' or '^' && text[index] != text[index + 1];

        private static int FindLineEnd(ReadOnlySpan<char> text, int start, int maxWidth)
        {
            int offset = start;
            int breakAt = start;
            float width = 0;
            char previous = '\0';
            while (offset < text.Length)
            {
                if (IsColorCode(text, offset))
                {
                    offset += 2;
                    continue;
                }

                char current = text[offset];
                bool escaped = offset + 1 < text.Length && current is '&' or '^' && text[offset + 1] == current;
                int length = escaped ? 2 : GraphemeSplitter.GetNextLength(text, offset);
                float glyphWidth = escaped ? 1f : Translator.GetStringWidth(text.Slice(offset, length));
                if (IsWide(current))
                    glyphWidth = Math.Max(1.5f, glyphWidth);
                if (width > 0 && CanBreak(previous, current))
                    breakAt = offset;
                if (width > 0 && width + glyphWidth > maxWidth)
                    return breakAt > start ? breakAt : offset;
                offset += length;
                width += glyphWidth;
                previous = current;
            }
            return offset;
        }

        private static string CarryColors(ReadOnlySpan<char> line, ref string foreground, ref string background)
        {
            string inherited = foreground + background;
            for (int i = 0; i + 1 < line.Length; i++)
            {
                if (line[i] != '&' && line[i] != '^')
                    continue;
                if (IsColorCode(line, i))
                {
                    if (line[i] == '&')
                        foreground = line.Slice(i, 2).ToString();
                    else
                        background = line.Slice(i, 2).ToString();
                }
                i++;
            }
            return inherited + line.ToString();
        }

        internal static List<BookPage> Paginate(string title, string text, string format,
            int left, int right, int top, int bottom)
        {
            int width = Math.Max(4, Math.Min(MaximumWidth, 80 - left - right));
            int availableRows = Math.Min(24 - top - bottom, 23 - top);
            int rowsPerPage = Math.Max(1, Math.Min(MaximumRows, availableRows));
            var lines = new List<string>();
            string foreground = "", background = "";
            string[] paragraphs = Markup.Transform(text).Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = 0; i < paragraphs.Length; i++)
            {
                ReadOnlySpan<char> paragraph = paragraphs[i].AsSpan();
                if (paragraph.IsEmpty && i < paragraphs.Length - 1)
                    lines.Add("");
                for (int start = 0; start < paragraph.Length;)
                {
                    int end = FindLineEnd(paragraph, start, width);
                    lines.Add(CarryColors(paragraph.Slice(start, end - start), ref foreground, ref background));
                    start = end;
                }
            }

            var pages = new List<BookPage>();
            for (int start = 0; start < lines.Count; start += rowsPerPage)
            {
                var page = new BookPage(title, "") { Format = format, LeftMargin = left, RightMargin = right,
                    TopMargin = top, BottomMargin = bottom };
                page.Lines.Clear();
                for (int i = start; i < Math.Min(start + rowsPerPage, lines.Count); i++)
                    page.Lines.Add(lines[i] + "\n");
                pages.Add(page);
            }
            return pages;
        }
    }

    [HarmonyPatch(typeof(BookUI), nameof(BookUI.AutoformatPages), new[] { typeof(string), typeof(string),
        typeof(string), typeof(int), typeof(int), typeof(int), typeof(int) })]
    internal static class ChineseBookAutoformatPatch
    {
        private static bool Prefix(string Title, string Text, string Format, int LeftMargin, int RightMargin,
            int TopMargin, int BottomMargin, ref List<BookPage> __result)
        {
            if (!ChineseBookLayout.Applies(Text))
                return true;
            __result = ChineseBookLayout.Paginate(Title, GameText.VariableReplace(Text), Format,
                LeftMargin, RightMargin, TopMargin, BottomMargin);
            return false;
        }
    }

    [HarmonyPatch]
    internal static class ChineseBookManualPagePatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.PropertyGetter(typeof(BookInfo), nameof(BookInfo.Pages));
            yield return AccessTools.DeclaredMethod(typeof(BookUI), nameof(BookUI.RenderDynamicBook));
        }

        private static void AddPage(List<BookPage> pages, string title, string text)
        {
            if (ChineseBookLayout.Applies(text))
                pages.AddRange(ChineseBookLayout.Paginate(title, text, "Manual", 2, 2, 0, 2));
            else
                pages.Add(new BookPage(title, text));
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var constructor = AccessTools.Constructor(typeof(BookPage), new[] { typeof(string), typeof(string) });
            var add = AccessTools.DeclaredMethod(typeof(List<BookPage>), nameof(List<BookPage>.Add));
            int index = code.FindIndex(op => op.opcode == OpCodes.Newobj && Equals(op.operand, constructor));
            if (index >= 0 && index + 1 < code.Count && code[index + 1].Calls(add))
            {
                // The list, title and body are already on the evaluation stack.
                code[index].opcode = OpCodes.Nop;
                code[index].operand = null;
                code[index + 1].opcode = OpCodes.Call;
                code[index + 1].operand = AccessTools.DeclaredMethod(typeof(ChineseBookManualPagePatch), nameof(AddPage));
            }
            return code;
        }
    }
}
