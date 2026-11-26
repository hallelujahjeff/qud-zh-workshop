namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using HarmonyLib;
    using XRL.Blueprints;
    using XRL.Language;
    using XRL.World;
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

    [HarmonyPatch]
    internal static class CampfireMealDisplayPatch
    {
        private const string Scope = "QudL10n.RightPanelLog.CampfireMeal";

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(Campfire), nameof(Campfire.RollIngredients)),
            AccessTools.DeclaredMethod(typeof(Campfire), nameof(Campfire.DescribeMeal)),
        };

        private static string InvalidIngredient(string prefix, string ingredient, string suffix)
            => ClassicInterfaceText.Find(Scope, "InvalidIngredient") ?? string.Concat(prefix, ingredient, suffix);

        private static string InvalidMeal(string prefix, string ingredient, string suffix)
            => QuestText.IsChinese ? CharacterSheetText.Frame(Scope, "InvalidMeal",
                ("ingredient", NativeParameterReplacers.StripRoundMarks(ingredient))) ?? string.Concat(prefix, ingredient, suffix)
                : string.Concat(prefix, ingredient, suffix);

        private static string FinishMeal(ReplaceBuilder builder, string key, object value, bool silent)
        {
            string invalid = ClassicInterfaceText.Find(Scope, "InvalidIngredient");
            if (invalid == null || value is not string[] ingredients || !ingredients.Contains(invalid))
                return builder.SetArgument(key, value, silent).ToString();
            for (int i = 0; i < ingredients.Length; i++)
                if (ingredients[i] == invalid)
                    ingredients[i] = NativeParameterReplacers.StripRoundMarks(invalid);
            return NativeParameterReplacers.StripRoundMarks(builder.SetArgument(key, ingredients, silent).ToString()) + CombatNoticeText.Mark;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            bool rolling = original.Name == nameof(Campfire.RollIngredients);
            string prefix = rolling ? "{invalid ingredient: " : "{invalid meal: ";
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            int[] sites = Enumerable.Range(0, code.Count - 3)
                .Where(i => code[i].LoadsConstant(prefix) && code[i + 2].LoadsConstant("}") && code[i + 3].Calls(concat)).ToArray();
            if (sites.Length == 1)
                code[sites[0] + 3].operand = AccessTools.Method(typeof(CampfireMealDisplayPatch),
                    rolling ? nameof(InvalidIngredient) : nameof(InvalidMeal));
            if (rolling)
                return code;

            var roll = AccessTools.DeclaredMethod(typeof(Campfire), nameof(Campfire.RollIngredients));
            var argument = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument),
                new[] { typeof(string), typeof(object), typeof(bool) });
            var render = AccessTools.Method(typeof(object), nameof(ToString));
            int[] meals = Enumerable.Range(0, code.Count - 3)
                .Where(i => code[i].Calls(roll) && code[i + 2].Calls(argument) && code[i + 3].Calls(render)).ToArray();
            if (meals.Length == 1 && PlaceNameGenerationPatch.Unlabelled(code[meals[0] + 3]))
            {
                int i = meals[0];
                code[i + 2].opcode = OpCodes.Call;
                code[i + 2].operand = AccessTools.Method(typeof(CampfireMealDisplayPatch), nameof(FinishMeal));
                code[i + 3].opcode = OpCodes.Nop;
                code[i + 3].operand = null;
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(InventoryActionBlueprint), nameof(InventoryActionBlueprint.Create))]
    internal static class StockActionLabelPatch
    {
        private static void Postfix(InventoryActionBlueprint __instance, InventoryAction __result)
        {
            if ((__instance.Name, __instance.Display) is
                ("ToggleForceEmitterDeactivate" or "PowerSwitchOff" or "RemotePowerSwitchOff", "deactivate" or "解除") or
                ("CookWhipUp", "Whip up a meal." or "快手做一顿饭。") or
                ("CookPreserve", "Preserve your fresh foods." or "保存你的新鲜食物。") or
                ("CookPreserveExotic", "Preserve your exotic foods." or "保存你的异域食物。") or
                ("DeployInfrastructure", "deploy =deployNoun=" or "部署=deployNoun=") or
                ("RecallVehicle", "recall =vehicleTerm=" or "召回=vehicleTerm=") or
                ("RepairVehicle", "repair =vehicleTerm=" or "修理=vehicleTerm="))
                __result.Display = ClassicInterfaceText.Find("QudL10n.ItemEquipment.StockDeviceAction", __instance.Name)
                    ?? __result.Display;
        }
    }

    [HarmonyPatch(typeof(Interactable), nameof(Interactable.HandleEvent), new[] { typeof(GetInventoryActionsEvent) })]
    internal static class ConfiguredInventoryActionLabelPatch
    {
        private static string Display(string original, Interactable part)
        {
            string key = (part.ParentObject.Blueprint, original) switch
            {
                ("Sheva Bell", "chime" or "钟音") => "chime",
                ("Mechanical Golem", "enter") => "enter",
                _ => null,
            };
            return ClassicInterfaceText.Find("QudL10n.ItemEquipment.StockDeviceAction", key) ?? original;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var display = AccessTools.Field(typeof(InventoryAction), nameof(InventoryAction.Display));
            int store = code.FindIndex(op => op.StoresField(display));
            if (store > 0 && PlaceNameGenerationPatch.Unlabelled(code[store]))
                code.InsertRange(store, new[] { new CodeInstruction(OpCodes.Ldarg_0),
                    CodeInstruction.Call(typeof(ConfiguredInventoryActionLabelPatch), nameof(Display)) });
            return code;
        }
    }
}
