namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System.Collections.Generic;
    using System.Linq;
    using HarmonyLib;
    using Qud.API;

    [HarmonyPatch(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment))]
    internal static class JournalHistoryFinishArchivePatch
    {
        internal static string Finish(string raw)
            => QuestText.IsChinese && raw != null ? NativeParameterReplacers.StripRoundMarks(raw) : raw;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var mural = AccessTools.DeclaredField(typeof(JournalAccomplishment), nameof(JournalAccomplishment.MuralText));
            var gospel = AccessTools.DeclaredField(typeof(JournalAccomplishment), nameof(JournalAccomplishment.GospelText));
            var sites = Enumerable.Range(2, code.Count - 5).Where(i => code[i].StoresField(mural)
                && code[i - 2].IsLdloc() && code[i - 1].IsLdarg(1) && code[i + 1].IsLdloc()
                && code[i - 2].LocalIndex() == code[i + 1].LocalIndex()
                && code[i + 2].IsLdarg(2) && code[i + 3].StoresField(gospel)).ToArray();
            if (sites.Length == 1)
            {
                foreach (int index in new[] { sites[0] + 3, sites[0] })
                {
                    var finish = CodeInstruction.Call(typeof(JournalHistoryFinishArchivePatch), nameof(Finish));
                    code.Insert(index, finish.MoveLabelsFrom(code[index]));
                }
            }
            return code;
        }
    }
}
