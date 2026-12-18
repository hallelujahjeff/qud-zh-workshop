using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using XRL.World;
using XRL.World.Parts;

namespace HallelujahJeff.QudZhWorkshopProbe
{
    [HarmonyPatch]
    internal static class CyclopeanPrismNamePatch
    {
        private const string ContextPrefix = "CyclopeanPrism AmaranthinePrism DisplayName Ego ";
        private static readonly Dictionary<string, string> NameContexts = new Dictionary<string, string>
        {
            ["{{K|amaranthine}} prism"] = "0-15 (BaseState, frame=KKKK)",
            ["{{K|amara{{y|n}}thine}} prism"] = "16-19 (State1, frame=yKKy)",
            ["{{K|amar{{y|a{{Y|n}}t}}hine}} prism"] = "17-23 (State2, frame=yKyY)",
            ["{{K|am{{y|ar{{Y|a{{R|n}}t}}hi}}ne}} prism"] = "24-27 (State3, frame=ryYK)",
            ["{{y|am{{Y|a{{y|r{{r|a{{R|n}}t}}h}}i}}ne}} prism"] = "28-31 (State4, frame=yYrR)",
            ["{{r|a{{R|m{{Y|a{{y|r{{r|a{{R|n}}t}}h}}i}}n}}e}} prism"] = "32+ (State5, frame=yRYr)"
        };

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(CyclopeanPrism), nameof(CyclopeanPrism.ResetPrism));
            yield return AccessTools.DeclaredMethod(typeof(CyclopeanPrism), nameof(CyclopeanPrism.HandleEvent),
                new[] { typeof(BeginTakeActionEvent) });
        }

        private static string Localize(string context, string source)
            => QuestText.IsChinese && ScopedStringLoadPatch.TryGet(context, source, out string translated)
                ? translated : source;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            var displayName = AccessTools.DeclaredField(typeof(Render), nameof(Render.DisplayName));
            for (int index = 0; index < code.Count; index++)
            {
                var instruction = code[index];
                // Builds that already call the native lookup have no literal adjacent to the store.
                if (instruction.opcode == OpCodes.Ldstr && instruction.operand is string source
                    && index + 1 < code.Count && code[index + 1].StoresField(displayName)
                    && NameContexts.TryGetValue(source, out string context))
                {
                    instruction.operand = ContextPrefix + context;
                    yield return instruction;
                    yield return new CodeInstruction(OpCodes.Ldstr, source);
                    yield return CodeInstruction.Call(typeof(CyclopeanPrismNamePatch), nameof(Localize));
                }
                else
                {
                    yield return instruction;
                }
            }
        }
    }
}
