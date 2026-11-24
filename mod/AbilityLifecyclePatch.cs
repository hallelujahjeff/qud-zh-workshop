namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using HarmonyLib;
    using Qud.UI;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Parts;
    using XRL.World.Text;

    [HarmonyPatch(typeof(ActivatedAbilities), nameof(ActivatedAbilities.AddAbility))]
    internal static class AbilityGainedPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var bind = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument),
                new[] { typeof(string), typeof(object), typeof(bool) });
            int[] sites = Enumerable.Range(1, code.Count - 3).Where(i => code[i - 1].opcode == OpCodes.Ldstr
                && code[i - 1].operand as string == "abilityName" && code[i].opcode == OpCodes.Ldarg_1
                && code[i + 1].opcode == OpCodes.Ldc_I4_0 && code[i + 2].Calls(bind)).ToArray();
            var locals = original.GetMethodBody().LocalVariables;
            if (sites.Length != 1 || locals.Count < 2 || locals[1].LocalType != typeof(ActivatedAbilityEntry))
                return code;
            int site = sites[0];
            code[site].opcode = OpCodes.Ldloc_1;
            code[site].operand = null;
            code.Insert(site + 1, CodeInstruction.Call(typeof(AbilityStatusText), nameof(AbilityStatusText.AbilityName)));
            return code;
        }
    }

    [HarmonyPatch(typeof(ActivatedAbilityEntry), nameof(ActivatedAbilityEntry.NotUsableDescription), MethodType.Getter)]
    internal static class AbilityDisabledReasonPatch
    {
        private static void Postfix(ActivatedAbilityEntry __instance, ref string __result)
        {
            if (!QuestText.IsChinese || __instance.Enabled || string.IsNullOrEmpty(__result) || __result != __instance.DisabledMessage)
                return;
            string command = __instance._DescriptionCommand ?? __instance.Command;
            if (command == "CommandToggleNocturnalApex")
                __result = AbilityStatusText.Text("Disabled:" + __result) ?? __result;
        }
    }

    [HarmonyPatch]
    internal static class AbilityCategoryPatch
    {
        private static readonly MethodInfo Line = AccessTools.Method(typeof(AbilityManagerLine), nameof(AbilityManagerLine.setData));
        private static readonly MethodInfo Panel = AccessTools.Method(typeof(AbilityManagerScreen), nameof(AbilityManagerScreen.HandleHighlightLeft));

        private static IEnumerable<MethodBase> TargetMethods() => new[] { Line, Panel };

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var category = AccessTools.Field(typeof(AbilityManagerLineData), nameof(AbilityManagerLineData.category));
            var assignText = AccessTools.Method(typeof(UITextSkin), nameof(UITextSkin.SetText));
            int[] matches = Enumerable.Range(2, code.Count - 3).Where(i => code[i].LoadsField(category)
                && (original == Line ? code[i - 2].opcode == OpCodes.Ldstr && code[i - 2].operand as string == "category"
                    : code[i + 1].Calls(assignText))).ToArray();
            if (matches.Length == 1)
                code.Insert(matches[0] + 1, CodeInstruction.Call(typeof(AbilityStatusText), nameof(AbilityStatusText.AbilityCategory)));
            return code;
        }
    }

    [HarmonyPatch]
    internal static class AbilityBindingConflictPatch
    {
        private static MethodBase TargetMethod() => AccessTools.AsyncMoveNext(AccessTools.Method(
            typeof(AbilityManagerScreen), nameof(AbilityManagerScreen.HandleRebindAsync)));

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var conflict = AccessTools.Method(typeof(KeybindsScreen), nameof(KeybindsScreen.ConfirmDynamicConflictBind));
            var name = AccessTools.Field(typeof(ActivatedAbilityEntry), nameof(ActivatedAbilityEntry.DisplayName));
            var matches = Enumerable.Range(0, code.Count - 1).Where(i => code[i].LoadsField(name)
                && code[i + 1].Calls(conflict)).Select(i => code[i]).ToArray();
            if (matches.Length == 1)
                AbilityDisplayPatch.ReplaceWith(matches, nameof(AbilityStatusText.AbilityName));
            return code;
        }
    }

    [HarmonyPatch]
    internal static partial class AbilityWarningPatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => Archive.Select(rule => rule.Token)
            .Concat(SelfTargetTokens).Distinct().Select(token => typeof(GameObject).Module.ResolveMethod(token));

        private static string Warning(string original, string loc) => AbilityStatusText.Text("Warning:" + loc) ?? original;
        private static string Confirm(string original) => AbilityStatusText.Text("ConfirmSelfTarget") ?? original;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            if (SelfTargetTokens.Contains(original.MetadataToken))
            {
                var concat = AccessTools.Method(typeof(string), nameof(string.Concat),
                    new[] { typeof(string), typeof(string), typeof(string) });
                var reflexive = AccessTools.PropertyGetter(typeof(GameObject), "itself");
                int[] sites = Enumerable.Range(5, code.Count - 5).Where(i => code[i].Calls(concat)
                    && code[i - 1].opcode == OpCodes.Ldstr && code[i - 1].operand as string == "?" && code[i - 2].Calls(reflexive)
                    && code[i - 5].opcode == OpCodes.Ldstr && code[i - 5].operand as string == "Are you sure you want to target ").ToArray();
                if (sites.Length == 1)
                    code.Insert(sites[0] + 1, CodeInstruction.Call(typeof(AbilityWarningPatch), nameof(Confirm)));
                return code;
            }
            var insertions = new List<(int Index, string Loc)>();
            foreach (var rule in Archive.Where(row => row.Token == original.MetadataToken))
            {
                int[] sites = Enumerable.Range(0, code.Count).Where(i => code[i].opcode == OpCodes.Ldstr
                    && code[i].operand as string == rule.Source).ToArray();
                if (sites.Length == 1)
                    insertions.Add((sites[0], rule.Loc));
            }
            foreach (var site in insertions.OrderByDescending(item => item.Index))
                code.InsertRange(site.Index + 1, new[] { new CodeInstruction(OpCodes.Ldstr, site.Loc),
                    CodeInstruction.Call(typeof(AbilityWarningPatch), nameof(Warning)) });
            return code;
        }
    }
}
