using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using XRL.Language;
using XRL.UI;
using XRL.World;
using XRL.World.Anatomy;

namespace HallelujahJeff.QudZhWorkshopProbe
{
    [HarmonyPatch(typeof(EquipmentScreen), "ShowBodypartEquipUI",
        new Type[] { typeof(GameObject), typeof(BodyPart), typeof(GameObject) })]
    internal static class EmptySlotPatch
    {
        private const string Source = "You don't have anything to use in that slot.";
        private const string Context = "HallelujahJeff.QudZhWorkshopProbe";
        private const string Key = Context + ".EmptyEquipmentSlot";

        public static string Translate(string source)
        {
            if (LanguageLoader.ActiveLanguage != "zh")
                return source;

            string value = Strings._S(Context, Key);
            return string.IsNullOrEmpty(value) || value == Key ? source : value;
        }

        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var matches = Enumerable.Range(0, code.Count)
                .Where(index => code[index].opcode == OpCodes.Ldstr && code[index].operand as string == Source)
                .ToArray();
            if (matches.Length != 1)
                throw new InvalidOperationException("QudZhWorkshopProbe: original empty-slot message did not match exactly once.");

            int message = matches[0];
            var display = code.Skip(message + 1).FirstOrDefault(instruction =>
                instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt)?.operand as MethodInfo;
            if (display?.DeclaringType != typeof(Popup) || display.Name != "Show")
                throw new InvalidOperationException("QudZhWorkshopProbe: the empty-slot message no longer leads to Popup.Show.");

            // Keep the original load and its labels. The added call consumes and returns one string.
            code.Insert(message + 1, new CodeInstruction(OpCodes.Call,
                AccessTools.Method(typeof(EmptySlotPatch), nameof(Translate))));
            return code;
        }
    }
}
