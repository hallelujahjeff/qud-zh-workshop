namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection.Emit;
    using HarmonyLib;
    using XRL.Language;
    using XRL.World.Anatomy;
    using XRL.World.Parts;
    using XRL.World.Text;

    [HarmonyPatch(typeof(Campfire), nameof(Campfire.RollIngredients))]
    internal static class CampfireIngredientPatch
    {
        private const string Scope = "Campfire random ingredient ";

        private static string Owner(string name)
            => QuestText.IsChinese && Strings.TryGetString(Scope + "creaturePossessive", "creaturePossessive", out string template)
                ? template.StartReplace().SetArgument("creature", name).ToString()
                : Grammar.MakePossessive(name);

        private static string Part(BodyPart part)
            => part != null && QuestText.IsChinese
                && Strings.TryGetString(Scope + "creatureBodyPart", "creatureBodyPart", out string template)
                ? template.StartReplace().SetArgument("part", part).ToString()
                : part.GetOrdinalName();

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var possessive = AccessTools.Method(typeof(Grammar), nameof(Grammar.MakePossessive), new[] { typeof(string) });
            var ordinal = AccessTools.Method(typeof(BodyPart), nameof(BodyPart.GetOrdinalName));
            var owners = code.Where(instruction => instruction.Calls(possessive)).ToArray();
            var parts = code.Where(instruction => instruction.Calls(ordinal)).ToArray();
            if (owners.Length != 1 || parts.Length != 1)
                return code;
            owners[0].operand = AccessTools.Method(typeof(CampfireIngredientPatch), nameof(Owner));
            parts[0].opcode = OpCodes.Call;
            parts[0].operand = AccessTools.Method(typeof(CampfireIngredientPatch), nameof(Part));
            return code;
        }
    }
}
