namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using HarmonyLib;
    using XRL;
    using XRL.Blueprints;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Anatomy;
    using XRL.World.Capabilities;
    using XRL.World.Effects;
    using XRL.World.Parts.Mutation;
    using XRL.World.Text;
    using XRL.World.Text.Delegates;

    [HarmonyPatch(typeof(Disguised), nameof(Disguised.CollectStats))]
    internal static class DisguiseAppearancePatch
    {
        private static void Postfix(Disguised __instance, XRL.Templates.StatCollector stats)
        {
            string raw = __instance.Appearance;
            if (!QuestText.IsChinese || string.IsNullOrEmpty(raw) || string.IsNullOrEmpty(__instance.BlueprintName))
                return;
            string display = GeneratedBlueprintText.Name(__instance.BlueprintName, raw);
            if (display == raw && (raw.StartsWith("a ", System.StringComparison.Ordinal) || raw.StartsWith("an ", System.StringComparison.Ordinal)))
            {
                string name = raw.Substring(raw.IndexOf(' ') + 1);
                string localized = GeneratedBlueprintText.Name(__instance.BlueprintName, name);
                if (localized != name)
                    display = localized;
            }
            if (display != raw)
                stats.Set("Appearance", display);
        }
    }

    [HarmonyPatch(typeof(Effect), nameof(Effect.GetDetails))]
    internal static class EmptyEffectDetailsPatch
    {
        private static void Postfix(ref string __result)
        {
            if (__result == "[effect details]")
                __result = AbilityStatusText.Text("EffectDetailsFallback") ?? __result;
        }
    }

    [HarmonyPatch]
    internal static class FungalLimbDisplayPatch
    {
        private static MethodBase TargetMethod() => AccessTools.DeclaredMethod(typeof(FungalSporeInfection),
            nameof(FungalSporeInfection.ChooseLimbForInfection), new[] {
                typeof(GameObject), typeof(string), typeof(BodyPart).MakeByRefType(), typeof(string).MakeByRefType(),
                typeof(bool), typeof(List<BodyPart>),
            });

        private static string[] Options(string[] original, List<BodyPart> parts)
        {
            if (ClassicInterfaceText.Find("QudL10n.Character.FungalInfection", "Limb") is not string template)
                return original;
            return parts.Select(part => NativeParameterReplacers.StripRoundMarks(
                template.StartReplace().SetArgument("limb", part, Silent: true).ToString())).ToArray();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var toList = AccessTools.Method(typeof(Enumerable), nameof(Enumerable.ToList), generics: new[] { typeof(BodyPart) });
            var toArray = AccessTools.Method(typeof(Enumerable), nameof(Enumerable.ToArray), generics: new[] { typeof(string) });
            int list = code.FindIndex(op => op.Calls(toList));
            int array = code.FindIndex(op => op.Calls(toArray));
            int sound = code.FindIndex(op => op.LoadsConstant("Sounds/UI/ui_notification"));
            if (list >= 0 && array > list + 3 && sound > array && sound + 2 < code.Count
                && code[list + 1].opcode == OpCodes.Stfld && code[list + 1].operand is FieldInfo field
                && field.FieldType == typeof(List<BodyPart>) && code[list + 2].IsLdloc() && code[list + 3].LoadsField(field)
                && code[array + 1].IsStloc() && code[sound + 1].IsLdloc()
                && code[sound + 1].LocalIndex() == code[array + 1].LocalIndex())
                code.InsertRange(sound + 2, new[] { CodeInstruction.LoadLocal(code[list + 2].LocalIndex()),
                    new CodeInstruction(OpCodes.Ldfld, field),
                    CodeInstruction.Call(typeof(FungalLimbDisplayPatch), nameof(Options)) });
            return code;
        }
    }

    [HarmonyPatch(typeof(Gigantism), nameof(Gigantism.HandleEvent), new[] { typeof(GetDisplayNameEvent) })]
    internal static class GigantismAdjectivePatch
    {
        private static string Present(string raw, GetDisplayNameEvent display)
            => display.ForSort ? raw : ClassicInterfaceText.Compact("QudL10n.Character.Gigantism", raw);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var op in instructions)
            {
                yield return op;
                if (op.LoadsConstant("gigantic"))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_1);
                    yield return CodeInstruction.Call(typeof(GigantismAdjectivePatch), nameof(Present));
                }
            }
        }
    }

    [HarmonyPatch(typeof(PropertyDescription), nameof(PropertyDescription.GetPropertyAdjustDescription),
        new[] { typeof(TextBuilder), typeof(string), typeof(int) })]
    internal static class PropertyAdjustmentDisplayPatch
    {
        private static bool Prefix(TextBuilder SB, string Property, int Adjust)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(Property))
                return true;
            string label = AbilityStatusText.Match("Property", Property, PropertyDescription.GetPropertyDisplayName(Property));
            if (label == null)
                return true;
            if (PropertyDescription.IsInverseBenefit(Property))
                Adjust = -Adjust;
            string key = PropertyDescription.IsBoolean(Property) ? (Adjust > 0 ? "Provide" : "Inhibit") : "Numeric";
            string template = AbilityStatusText.Text("PropertyAdjust:" + key);
            if (template == null)
                return true;
            var builder = template.StartReplace().SetArgument("property", label, Silent: true);
            if (key == "Numeric")
                builder.SetArgument("adjust", Adjust > 0 ? "+" + Adjust : Adjust.ToString(), Silent: true);
            builder.AppendTo(SB);
            return false;
        }
    }

    [HarmonyPatch]
    internal static class StatisticTemplateDisplayPatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => new[]
        {
            AccessTools.Method(typeof(StatisticReplacers), nameof(StatisticReplacers.Name),
                new[] { typeof(VariableContext), typeof(StatisticBlueprint) }),
            AccessTools.Method(typeof(StatisticReplacers), nameof(StatisticReplacers.Title),
                new[] { typeof(VariableContext), typeof(StatisticBlueprint) }),
        };

        private static string DisplayName(StatisticBlueprint blueprint)
            => AbilityStatusText.Match("Statistic", blueprint.Name, blueprint.DisplayName) ?? blueprint.DisplayName;

        private static string DisplayTitle(StatisticBlueprint blueprint)
            => AbilityStatusText.Match("Statistic", blueprint.Name, blueprint.DisplayTitle) ?? blueprint.DisplayTitle;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            bool name = original.Name == nameof(StatisticReplacers.Name);
            var field = AccessTools.Field(typeof(StatisticBlueprint),
                name ? nameof(StatisticBlueprint.DisplayName) : nameof(StatisticBlueprint.DisplayTitle));
            var reads = code.Where(instruction => instruction.LoadsField(field)).ToArray();
            if (reads.Length == 1)
            {
                reads[0].opcode = System.Reflection.Emit.OpCodes.Call;
                reads[0].operand = AccessTools.Method(typeof(StatisticTemplateDisplayPatch), name ? nameof(DisplayName) : nameof(DisplayTitle));
            }
            return code;
        }
    }
}
