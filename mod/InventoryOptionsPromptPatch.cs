namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using HarmonyLib;
    using Qud.UI;
    using XRL.UI;

    [HarmonyPatch]
    internal static class InventoryOptionsPromptPatch
    {
        private static MethodBase TargetMethod() => AccessTools.AsyncMoveNext(AccessTools.DeclaredMethod(
            typeof(InventoryAndEquipmentStatusScreen), nameof(InventoryAndEquipmentStatusScreen.HandleShowOptions)));

        private static string Title(string source) => ClassicInterfaceText.Find("QudL10n.LOC-013851", source) ?? source;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var pick = AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.PickOptionAsync));
            int title = code.FindIndex(op => op.LoadsConstant("Options"));
            if (title >= 0 && title + 1 < code.Count && code[title + 1].opcode == OpCodes.Ldnull
                && code.Count(op => op.LoadsConstant("Options")) == 1 && PlaceNameGenerationPatch.Unlabelled(code[title + 1])
                && code.Skip(title + 1).Take(48).Count(op => op.Calls(pick)) == 1)
                code.Insert(title + 1, CodeInstruction.Call(typeof(InventoryOptionsPromptPatch), nameof(Title)));
            return code;
        }
    }
}
