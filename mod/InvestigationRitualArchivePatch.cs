namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection.Emit;
    using HarmonyLib;
    using Qud.API;
    using XRL;
    using XRL.World;
    using XRL.World.Conversations;
    using XRL.World.Conversations.Parts;
    using XRL.World.Text;

    internal static class InvestigationInfluenceText
    {
        internal static string Display(string key)
            => key is "trade" or "craft" or "illness" or "violence"
                ? ClassicInterfaceText.Find("Kith and Kin Influence Display", key) ?? key : key;

        internal static string Pair(string first, string second)
        {
            if (first == second)
                return Display(first);
            string frame = ClassicInterfaceText.Find("Kith and Kin Influence Pair", "=first= and =second=");
            return frame == null ? string.Concat(first, " and ", second)
                : frame.StartReplace().SetArgument("first", Display(first) ?? "", Silent: true)
                    .SetArgument("second", Display(second) ?? "", Silent: true)
                    .SetArgument("firstKey", first ?? "", Silent: true).SetArgument("secondKey", second ?? "", Silent: true).ToString();
        }
    }

    [HarmonyPatch(typeof(KithAndKinAccusation), nameof(KithAndKinAccusation.HandleEvent), typeof(PrepareTextEvent))]
    internal static class InvestigationAccusationArchivePatch
    {
        private static string Pair(string source, string first, string second)
            => QuestText.IsChinese ? InvestigationInfluenceText.Pair(first, second) : source;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var setter = AccessTools.DeclaredMethod(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument),
                new[] { typeof(string), typeof(object), typeof(bool) });
            var circumstances = AccessTools.DeclaredPropertyGetter(typeof(IKithAndKinPart), "CircumstanceInfluence");
            var motive = AccessTools.DeclaredPropertyGetter(typeof(IKithAndKinPart), "MotiveInfluence");
            int first = code.FindIndex(op => op.Calls(circumstances));
            int second = code.FindIndex(op => op.Calls(motive));
            int all = code.FindIndex(op => op.LoadsConstant("all.influence"));
            int one = code.FindIndex(op => op.LoadsConstant("motive.influence"));
            bool ArgumentAt(int i) => i >= 0 && i + 3 < code.Count && code[i + 1].IsLdloc()
                && code[i + 2].LoadsConstant(0) && code[i + 3].Calls(setter);
            if (first < 0 || first + 1 >= second || second + 1 >= all || all >= one
                || !ArgumentAt(all) || !ArgumentAt(one)
                || code[first + 1].opcode != OpCodes.Stloc_0 || code[second + 1].opcode != OpCodes.Stloc_1)
                return code;

            code.Insert(one + 2, CodeInstruction.Call(typeof(InvestigationInfluenceText), nameof(InvestigationInfluenceText.Display)));
            code.InsertRange(all + 2, new[] { CodeInstruction.LoadLocal(0), CodeInstruction.LoadLocal(1),
                CodeInstruction.Call(typeof(InvestigationAccusationArchivePatch), nameof(Pair)) });
            return code;
        }
    }

    [HarmonyPatch(typeof(KithAndKinMotive), nameof(KithAndKinMotive.Awake))]
    internal static class InvestigationMotiveArchivePatch
    {
        private static string MotiveText(JournalObservation observation) => QuestText.IsChinese
            ? KithAndKinCircumstanceDisplayPatch.PresentText(observation.GetShortText()) : observation.Text;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var text = AccessTools.DeclaredField(typeof(IBaseJournalEntry), nameof(IBaseJournalEntry.Text));
            var replace = AccessTools.DeclaredMethod(typeof(ConversationXMLBlueprint), nameof(ConversationXMLBlueprint.ReplaceText));
            var slots = Enumerable.Range(0, code.Count - 1).Where(i => code[i].LoadsField(text) && code[i + 1].Calls(replace)).ToArray();
            if (slots.Length == 1)
            {
                code[slots[0]].opcode = OpCodes.Call;
                code[slots[0]].operand = AccessTools.DeclaredMethod(typeof(InvestigationMotiveArchivePatch), nameof(MotiveText));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(WaterRitualHermitOath), nameof(WaterRitualHermitOath.HandleEvent), typeof(PrepareTextEvent))]
    internal static class HermitOathAddressArchivePatch
    {
        private static string DefaultAddress(string source) => ClassicInterfaceText.Find("QudL10n Hermit Oath Default Address", source) ?? source;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var property = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.GetPropertyOrTag),
                new[] { typeof(string), typeof(string) });
            int site = code.FindIndex(op => op.LoadsConstant("HermitOathAddressAs"));
            if (site >= 0 && site + 2 < code.Count && code[site + 1].LoadsConstant("hermit") && code[site + 2].Calls(property))
                code.Insert(site + 2, CodeInstruction.Call(typeof(HermitOathAddressArchivePatch), nameof(DefaultAddress)));
            return code;
        }
    }
}
