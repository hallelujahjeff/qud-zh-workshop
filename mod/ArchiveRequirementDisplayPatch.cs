namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection.Emit;
    using System.Text;
    using HarmonyLib;
    using XRL;
    using XRL.Language;
    using XRL.World.Skills;
    using XRL.World.Text;

    [HarmonyPatch(typeof(PowerEntryRequirement), nameof(PowerEntryRequirement.Render))]
    internal static class ArchiveRequirementDisplayPatch
    {
        private static string Separator(string source) => QuestText.IsChinese ? "" : source;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var append = AccessTools.DeclaredMethod(typeof(StringBuilder), nameof(StringBuilder.Append), new[] { typeof(string) });
            var separators = Enumerable.Range(0, code.Count - 1)
                .Where(i => code[i].LoadsConstant(", ") && code[i + 1].Calls(append)).ToArray();
            if (separators.Length == 1)
                code.Insert(separators[0] + 1, CodeInstruction.Call(typeof(ArchiveRequirementDisplayPatch), nameof(Separator)));
            return code;
        }
    }

    [HarmonyPatch(typeof(PowerEntry), nameof(PowerEntry.MeetsRequirements))]
    internal static class PowerPrerequisiteNameArchivePatch
    {
        internal const string Scope = "Skill UI PowerEntry Skill Requirement Popup";
        internal const string Key = "You may not learn this skill until you have =skillname=.";

        private static ReplaceBuilder Bind(ReplaceBuilder frame, string alias, object value, bool silent)
        {
            frame.SetArgument(alias, value, silent);
            if (QuestText.IsChinese && value is IPartEntry skill)
                frame.SetArgument("skillname", skill.GetDisplayName(), Silent: true);
            return frame;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var template = AccessTools.DeclaredMethod(typeof(Strings), nameof(Strings._T), new[] { typeof(string), typeof(string) });
            var bind = AccessTools.DeclaredMethod(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument),
                new[] { typeof(string), typeof(object), typeof(bool) });
            var sites = Enumerable.Range(0, code.Count - 6).Where(i => code[i].LoadsConstant(Scope)
                && code[i + 1].LoadsConstant(Key) && code[i + 2].Calls(template)
                && code[i + 3].LoadsConstant("skill") && code[i + 4].IsLdloc() && code[i + 5].LoadsConstant(0)
                && code[i + 6].Calls(bind)).ToArray();
            if (sites.Length == 1)
            {
                var site = code[sites[0] + 6];
                site.opcode = OpCodes.Call;
                site.operand = AccessTools.DeclaredMethod(typeof(PowerPrerequisiteNameArchivePatch), nameof(Bind));
            }
            return code;
        }
    }
}
