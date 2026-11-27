namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using HarmonyLib;
    using XRL;
    using XRL.Templates;
    using XRL.World;
    using XRL.World.Parts;
    using XRL.World.Text;

    [HarmonyPatch(typeof(Miner), nameof(Miner.CollectStats))]
    internal static class MineDetailArchivePatch
    {
        private static void Postfix(Miner __instance, StatCollector stats)
        {
            if (!QuestText.IsChinese)
                return;
            string payload = __instance.MineName;
            string mark = stats.Get("MineMark");
            if (stats.Get("MineDisplayName") == payload + " mk " + mark
                && GeneratedObjectText.MinerLabel("Detail", payload, mark) is string display)
                stats.Set("MineDisplayName", NativeParameterReplacers.StripRoundMarks(display));
        }
    }

    [HarmonyPatch(typeof(RermadonChord), nameof(RermadonChord.AppendRules))]
    internal static class RermadonResistsArchivePatch
    {
        private const string Lead = "\n• +";
        private const string End = " all resists";

        private static void Prefix(TextBuilder Postfix, out int __state)
            => __state = QuestText.IsChinese ? Postfix.Length : -1;

        private static void Postfix(TextBuilder Postfix, int __state)
        {
            if (__state < 0 || Postfix.Length - __state <= Lead.Length + End.Length
                || ClassicInterfaceText.Find("QudL10n.LOC-008522", Lead + "=bonusText=" + End) is not string frame)
                return;
            string line = Postfix.AsReadOnlySpan(__state, Postfix.Length - __state).ToString();
            if (!line.StartsWith(Lead, StringComparison.Ordinal) || !line.EndsWith(End, StringComparison.Ordinal))
                return;
            string amount = line[Lead.Length..^End.Length];
            if (!int.TryParse(amount, out int bonus))
                return;
            string display = frame.StartReplace().SetArgument("bonusText", amount, Silent: true)
                .SetArgument("bonus", bonus, Silent: true).ToString();
            Postfix.Length = __state;
            Postfix.Append(display);
        }
    }

    [HarmonyPatch(typeof(RunOver), nameof(RunOver.PickChargeTarget))]
    internal static class RunOverPickerArchivePatch
    {
        private const string Label = "Run Over";

        internal static string Display(string raw)
            => ClassicInterfaceText.Find("QudL10n.Character.AbilityName.CommandRunOver", raw) is string text
                ? NativeParameterReplacers.StripRoundMarks(text) : raw;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var picker = AccessTools.DeclaredMethod(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.PickLine));
            int site = code.FindIndex(op => op.LoadsConstant(Label));
            if (site >= 0 && site + 3 < code.Count && code.FindLastIndex(op => op.LoadsConstant(Label)) == site
                && code[site + 1].LoadsConstant(0) && code[site + 2].LoadsConstant(1) && code[site + 3].Calls(picker))
                code.Insert(site + 1, CodeInstruction.Call(typeof(RunOverPickerArchivePatch), nameof(Display)));
            return code;
        }
    }

    [HarmonyPatch(typeof(SoupSludge), nameof(SoupSludge.DeepCopy), new[] { typeof(GameObject) })]
    internal static class SludgeArchiveCopyPatch
    {
        private static void Postfix(SoupSludge __instance, IPart __result)
        {
            if (__result is SoupSludge copy)
                SludgeDisplayText.CopyCaptures(__instance, copy);
        }
    }
}
