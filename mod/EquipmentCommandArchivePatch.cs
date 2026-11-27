namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using HarmonyLib;
    using XRL;
    using XRL.World;
    using XRL.World.Parts;
    using XRL.World.Text;

    [HarmonyPatch(typeof(Teleprojector), "ActivateTeleprojector")]
    internal static class TeleprojectorFailureObjectArchivePatch
    {
        internal static GameObject PresentObject(GameObject original, GameObject target)
            => QuestText.IsChinese ? target : original;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var brain = AccessTools.DeclaredField(typeof(GameObject), nameof(GameObject.Brain));
            var parent = AccessTools.PropertyGetter(typeof(IPart), nameof(IPart.ParentObject));
            var bind = AccessTools.DeclaredMethod(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetObject),
                new[] { typeof(object), typeof(bool) });
            int scope = code.FindIndex(op => op.LoadsConstant("Teleprojector Activate NoBrain"));
            int slot = scope >= 3 ? code.FindIndex(scope + 1, op => op.Calls(bind)) : -1;
            if (slot > scope + 3 && slot + 1 < code.Count && code[slot - 3].IsLdarg(0) && code[slot - 2].Calls(parent)
                && code[slot - 1].LoadsConstant(0) && code[slot + 1].operand is MethodInfo method && method.Name == "EmitFail"
                && code[scope - 3].IsLdloc() && code[scope - 2].LoadsField(brain))
            {
                code.InsertRange(slot - 1, new[] {
                    CodeInstruction.LoadLocal(code[scope - 3].LocalIndex()).MoveLabelsFrom(code[slot - 1]),
                    CodeInstruction.Call(typeof(TeleprojectorFailureObjectArchivePatch), nameof(PresentObject)),
                });
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(PowerSwitch), nameof(PowerSwitch.GetActivatedAbilityName))]
    internal static class PowerSwitchAbilityArchivePatch
    {
        private static void Postfix(PowerSwitch __instance, ref string __result)
        {
            string prefix = __instance.Active ? "Deactivate " : "Activate ";
            if (__result?.StartsWith(prefix, StringComparison.Ordinal) == true
                && ClassicInterfaceText.Find("QudL10n.LOC-008940", prefix + "=itemName=") is string frame)
                __result = frame.StartReplace().SetArgument("itemName", __result[prefix.Length..], Silent: true)
                    .SetArgument("item", __instance.ParentObject, Silent: true).ToString();
        }
    }

    [HarmonyPatch(typeof(ConcealedHologramMaterial), nameof(ConcealedHologramMaterial.HandleEvent),
        new[] { typeof(GetShortDescriptionEvent) })]
    internal static class ConcealedHologramFlickerArchivePatch
    {
        internal static string Present(string raw, ConcealedHologramMaterial part)
            => ClassicInterfaceText.Find("QudL10n.LOC-008140", "=item.exactCapitalIt==item.exactSpacedVerb:flicker= subtly.") is string frame
                ? frame.StartReplace().SetArgument("item", part.ParentObject, Silent: true).ToString() : raw;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat),
                new[] { typeof(string), typeof(string), typeof(string) });
            var compound = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.Compound),
                new[] { typeof(string), typeof(char) });
            int site = code.FindIndex(op => op.LoadsConstant(" subtly."));
            if (site >= 0 && site + 3 < code.Count && code[site + 1].Calls(concat)
                && code[site + 2].LoadsConstant(32) && code[site + 3].Calls(compound))
            {
                code.InsertRange(site + 2, new[] { new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code[site + 2]),
                    CodeInstruction.Call(typeof(ConcealedHologramFlickerArchivePatch), nameof(Present)) });
            }
            return code;
        }
    }
}
