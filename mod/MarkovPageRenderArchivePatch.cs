namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Runtime.CompilerServices;
    using HarmonyLib;
    using XRL;
    using XRL.UI;
    using XRL.World.Parts;

    [HarmonyPatch(typeof(BookUI), nameof(BookUI.RenderPage), new[] { typeof(MarkovBook), typeof(int) })]
    internal static class MarkovPageRenderArchivePatch
    {
        private static readonly ConditionalWeakTable<BookPage, string[]> ReviewedLines = new();

        internal static void Remember(BookPage page) => ReviewedLines.Add(page, page.Lines.ToArray());

        internal static string RenderLine(string raw, bool stripColors, BookPage page, int index)
            => QuestText.IsChinese && ReviewedLines.TryGetValue(page, out var lines)
                && (uint)index < (uint)lines.Length && raw == lines[index] ? raw : GameText.VariableReplace(raw, stripColors);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var replace = AccessTools.DeclaredMethod(typeof(GameText), nameof(GameText.VariableReplace),
                new[] { typeof(string), typeof(bool) });
            var lines = AccessTools.DeclaredField(typeof(BookPage), nameof(BookPage.Lines));
            var item = AccessTools.PropertyGetter(typeof(List<string>), "Item");
            int site = code.FindIndex(op => op.Calls(replace));
            if (site >= 5 && code.FindLastIndex(op => op.Calls(replace)) == site
                && code[site - 5].IsLdloc() && code[site - 4].LoadsField(lines) && code[site - 3].IsLdloc()
                && code[site - 2].Calls(item) && code[site - 1].LoadsConstant(0))
            {
                var current = code[site];
                current.operand = AccessTools.DeclaredMethod(typeof(MarkovPageRenderArchivePatch), nameof(RenderLine));
                code.InsertRange(site, new[] {
                    CodeInstruction.LoadLocal(code[site - 5].LocalIndex()).MoveLabelsFrom(current),
                    CodeInstruction.LoadLocal(code[site - 3].LocalIndex()),
                });
            }
            return code;
        }
    }
}
