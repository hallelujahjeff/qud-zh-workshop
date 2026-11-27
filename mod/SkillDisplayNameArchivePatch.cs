namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System.Collections.Generic;
    using System.Linq;
    using HarmonyLib;
    using XRL;
    using XRL.World.Parts.Skill;

    [HarmonyPatch(typeof(BaseSkill), nameof(BaseSkill.DisplayName), MethodType.Getter)]
    internal static class SkillDisplayNameArchivePatch
    {
        internal static string Raw(BaseSkill skill)
        {
            if (skill.Entry?.Name is string registered)
                return registered;
            string name = skill.Name;
            return name.Substring(name.LastIndexOf('_') + 1);
        }

        private static string Display(IPartEntry entry)
        {
            string raw = entry.Name;
            return raw != null && QuestText.IsChinese ? entry.GetDisplayName() ?? raw : raw;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var name = AccessTools.DeclaredField(typeof(IPartEntry), nameof(IPartEntry.Name));
            var sites = code.Where(op => op.LoadsField(name)).ToArray();
            if (sites.Length == 1)
            {
                sites[0].opcode = System.Reflection.Emit.OpCodes.Call;
                sites[0].operand = AccessTools.DeclaredMethod(typeof(SkillDisplayNameArchivePatch), nameof(Display));
            }
            return code;
        }
    }
}
