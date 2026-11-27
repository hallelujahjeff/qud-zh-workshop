namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection.Emit;
    using HarmonyLib;
    using Qud.UI;
    using XRL;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Parts.Skill;

    [HarmonyPatch(typeof(SkillsAndPowersStatusScreen), nameof(SkillsAndPowersStatusScreen.ShowScreen))]
    internal static class ModernSkillStatsArchivePatch
    {
        internal static string DisplayName(string stat)
            => QuestText.IsChinese ? Statistic.GetStatDisplayName(stat) : Statistic.GetStatShortName(stat);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var attributes = new[] { "Strength", "Agility", "Toughness", "Intelligence", "Willpower", "Ego" };
            var name = AccessTools.DeclaredMethod(typeof(Statistic), nameof(Statistic.GetStatShortName));
            var sites = Enumerable.Range(1, code.Count - 1).Where(i => code[i].Calls(name)).ToArray();
            if (sites.Length == attributes.Length && sites.Select(i => code[i - 1].operand as string).SequenceEqual(attributes))
            {
                var display = AccessTools.DeclaredMethod(typeof(ModernSkillStatsArchivePatch), nameof(DisplayName));
                foreach (int site in sites)
                    code[site].operand = display;
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(BaseSkill), nameof(BaseSkill.DisplayName), MethodType.Setter)]
    internal static class SkillNameSetterArchivePatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var getter = AccessTools.DeclaredPropertyGetter(typeof(BaseSkill), nameof(BaseSkill.DisplayName));
            var sites = code.Where(op => op.Calls(getter)).ToArray();
            if (sites.Length != 3)
                return code;

            var raw = AccessTools.DeclaredMethod(typeof(SkillDisplayNameArchivePatch), nameof(SkillDisplayNameArchivePatch.Raw));
            foreach (var site in sites)
            {
                site.opcode = OpCodes.Call;
                site.operand = raw;
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(SPNode), nameof(SPNode.ModernUIText))]
    internal static class ModernSkillPrerequisiteArchivePatch
    {
        private static string Display(IPartEntry entry) => QuestText.IsChinese ? entry.GetDisplayName() ?? entry.Name : entry.Name;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var name = AccessTools.DeclaredField(typeof(IPartEntry), nameof(IPartEntry.Name));
            var sites = code.Where(op => op.LoadsField(name)).ToArray();
            if (sites.Length == 1)
            {
                sites[0].opcode = OpCodes.Call;
                sites[0].operand = AccessTools.DeclaredMethod(typeof(ModernSkillPrerequisiteArchivePatch), nameof(Display));
            }
            return code;
        }
    }
}
