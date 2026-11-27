namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection.Emit;
    using HarmonyLib;
    using XRL.World;
    using XRL.World.Parts.Mutation;
    using XRL.World.Text.Delegates;

    [HarmonyPatch(typeof(Domination), "ProcessTarget")]
    internal static class DominationInfluenceArchivePatch
    {
        private const string ReviewScope = "QudNativeReview CannotBeInfluenced Messages";
        private static readonly string[] RefusalKeys =
        {
            "=subject.T's= commitment to =pronouns.possessive= cause is unwavering.",
            "=subject.T= =verb:are= insensible to your blandishments.",
            "The place where a mind should be is blank and smooth in =subject.t=.",
            "The tonic has no effect on =subject.t=.",
        };

        internal static bool CheckInfluence(GameObject target, ref string failure, string type, GameObject by, bool silent)
        {
            bool allowed = target.CheckInfluence(ref failure, type, by, silent);
            string source = failure;
            if (!allowed && !string.IsNullOrEmpty(source) && QuestText.IsChinese
                && (ClassicInterfaceText.Find("QudL10n.ItemEquipment.Interaction.Influence", source) != null
                    || RefusalKeys.Any(key => ClassicInterfaceText.Find(ReviewScope, key) == source)))
                failure = InfluenceFailureDisplayPatch.Display(source, target, null, stripColors: true);
            return allowed;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var original = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.CheckInfluence),
                new[] { typeof(string).MakeByRefType(), typeof(string), typeof(GameObject), typeof(bool) });
            var sites = code.Where(op => op.Calls(original)).ToArray();
            if (sites.Length == 1)
            {
                sites[0].opcode = OpCodes.Call;
                sites[0].operand = AccessTools.DeclaredMethod(typeof(DominationInfluenceArchivePatch), nameof(CheckInfluence));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(SlogGlands), nameof(SlogGlands.GetLevelText))]
    internal static class SlogLevelTextArchivePatch
    {
        private static void Postfix(ref string __result)
            => __result = ClassicInterfaceText.Find("QudL10n.LOC-007380", __result) ?? __result;
    }

    [HarmonyPatch(typeof(CalendarReplacers), nameof(CalendarReplacers.DisplayDate))]
    internal static class ReviewedCalendarDateArchivePatch
    {
        private static bool Prefix(VariableContext Context, int DayNumber)
        {
            if (!QuestText.IsChinese)
                return true;
            if (DayNumber != 15 && Context.HasParameter("reviewZh"))
            {
                Context.Value.Append(DayNumber).Append('日');
                return false;
            }
            if (DayNumber == 15 && Context.HasParameter("afterMonth"))
                Context.Value.Append('的');
            return true;
        }
    }
}
