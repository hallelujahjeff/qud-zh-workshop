namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using HarmonyLib;
    using Qud.API;
    using XRL;
    using XRL.World;
    using XRL.World.Quests.GolemQuest;
    using XRL.World.Text;
    using XRL.World.Units;

    [HarmonyPatch]
    internal static class GolemRuleLineArchivePatch
    {
        private const string Scope = "QudL10n.TMP-G300-026-GOLEM-OR";
        private const string Lead = " {{rules|";

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(GolemMaterialSelection<string, string>), "AppendEffectsOf");
            yield return AccessTools.DeclaredMethod(typeof(GolemMaterialSelection<GameObject, string>), "AppendEffectsOf");
            yield return AccessTools.DeclaredMethod(typeof(GolemMaterialSelection<JournalAccomplishment, MuralCategory>), "AppendEffectsOf");
        }

        private static TextBuilder Start(TextBuilder output, string label, out int start, out string originalLabel)
        {
            start = output.Length;
            originalLabel = label;
            return output.Append(label);
        }

        private static TextBuilder Finish(TextBuilder output, string end, int start, string label, GameObjectUnit unit, object material)
        {
            if (ClassicInterfaceText.Find(Scope, label + Lead + "=effectText=}}") is not string frame)
                return output.Append(end);
            int body = start + label.Length + Lead.Length;
            string effect = output.AsReadOnlySpan(body, output.Length - body).ToString();
            string rendered = frame.StartReplace().SetArgument("effectText", effect, Silent: true)
                .SetArgument("unit", unit, Silent: true).SetArgument("material", material, Silent: true).ToString();
            output.Length = start;
            return output.Append(rendered);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            var append = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(string) });
            var describe = AccessTools.DeclaredMethod(typeof(GameObjectUnit), nameof(GameObjectUnit.GetDescription));
            var current = AccessTools.PropertyGetter(typeof(IEnumerator<GameObjectUnit>), nameof(IEnumerator<GameObjectUnit>.Current));
            int body = code.FindIndex(op => op.Calls(describe));
            int lead = code.FindIndex(op => op.LoadsConstant(Lead));
            int close = code.FindIndex(op => op.LoadsConstant("}}"));
            if (body < 2 || lead <= body + 4 || close <= lead || close + 1 >= code.Count
                || !code[body - 2].Calls(current) || code[body - 1].opcode != OpCodes.Ldc_I4_0
                || !code[lead - 1].Calls(append) || !code[lead + 1].Calls(append) || !code[close + 1].Calls(append)
                || !code[lead - 2].LoadsConstant("{{rules|--}}") || !code[lead - 4].LoadsConstant("{{rules|OR}}"))
                return code;

            var start = generator.DeclareLocal(typeof(int));
            var label = generator.DeclareLocal(typeof(string));
            var unit = generator.DeclareLocal(typeof(GameObjectUnit));
            var host = typeof(GolemRuleLineArchivePatch);
            var finish = code[close + 1];
            finish.opcode = OpCodes.Call;
            finish.operand = AccessTools.DeclaredMethod(host, nameof(Finish));
            code.InsertRange(close + 1, new[] { new CodeInstruction(OpCodes.Ldloc, start).MoveLabelsFrom(finish),
                new CodeInstruction(OpCodes.Ldloc, label), new CodeInstruction(OpCodes.Ldloc, unit),
                CodeInstruction.LoadArgument(1) });

            var begin = code[lead - 1];
            begin.opcode = OpCodes.Call;
            begin.operand = AccessTools.DeclaredMethod(host, nameof(Start));
            code.InsertRange(lead - 1, new[] { new CodeInstruction(OpCodes.Ldloca, start).MoveLabelsFrom(begin),
                new CodeInstruction(OpCodes.Ldloca, label) });
            code.InsertRange(body - 1, new[] { new CodeInstruction(OpCodes.Dup).MoveLabelsFrom(code[body - 1]),
                new CodeInstruction(OpCodes.Stloc, unit) });
            return code;
        }
    }
}
