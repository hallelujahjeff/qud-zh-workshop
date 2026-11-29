namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Text;
    using HarmonyLib;
    using XRL;
    using XRL.Language;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Anatomy;
    using XRL.World.Parts;
    using XRL.World.Text;

    [HarmonyPatch]
    internal static class BodyPartDescriptionDisplayPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(BodyPart), nameof(BodyPart.GetCardinalDescription));
            yield return AccessTools.DeclaredMethod(typeof(BodyPart), nameof(BodyPart.GetOrdinalDescription));
        }

        internal static string DisplayDescription(BodyPart part)
        {
            string raw = part.Description;
            if (!QuestText.IsChinese)
                return raw;
            if (raw == "Lower Body"
                && part.Cybernetics?.GetPart<CyberneticsMotorizedTreads>() is { } treads && part.Manager == treads.ChangesManagerID)
                return Strings._S("BodyPart Motorized Treads Lower Body Description", raw);
            if (raw == "Worn around Wings" && part.Type == "Back" && string.IsNullOrEmpty(part.DescriptionPrefix)
                && part.DefaultBehavior?.GetStringProperty("TemporaryDefaultBehavior") == "Wings")
                return Strings._S("Wings body part description default", raw);
            return raw;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var description = AccessTools.DeclaredField(typeof(BodyPart), nameof(BodyPart.Description));
            var append = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(string) });
            int[] sites = Enumerable.Range(0, code.Count - 1)
                .Where(i => code[i].LoadsField(description) && code[i + 1].Calls(append)).ToArray();
            if (sites.Length == 1)
            {
                code[sites[0]].opcode = OpCodes.Call;
                code[sites[0]].operand = AccessTools.DeclaredMethod(typeof(BodyPartDescriptionDisplayPatch), nameof(DisplayDescription));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(Qud.UI.EquipmentLine), nameof(Qud.UI.EquipmentLine.setData))]
    internal static class ModernEquipmentSlotArchivePatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var part = AccessTools.DeclaredField(typeof(Qud.UI.EquipmentLineData), "bodyPart");
            var original = AccessTools.DeclaredMethod(typeof(BodyPart), nameof(BodyPart.GetCardinalDescription));
            var sites = Enumerable.Range(1, code.Count - 1)
                .Where(i => code[i - 1].LoadsField(part) && code[i].Calls(original)).ToArray();
            if (sites.Length == 1)
            {
                code[sites[0]].opcode = OpCodes.Call;
                code[sites[0]].operand = AccessTools.DeclaredMethod(typeof(BelongingsDisplayPatch), nameof(BelongingsDisplayPatch.DetailedSlot));
            }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class InscriptionBodySlotArchivePatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(Engraver), nameof(Engraver.AttemptEngrave)),
            AccessTools.DeclaredMethod(typeof(TattooGun), nameof(TattooGun.AttemptTattoo)),
        };

        private static string Label(BodyPart part) => BelongingsDisplayPatch.CardinalSlot(part, titleCase: false);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var original = AccessTools.DeclaredMethod(typeof(BodyPart), nameof(BodyPart.GetCardinalName), Type.EmptyTypes);
            var sites = code.Where(op => op.Calls(original)).ToArray();
            if (sites.Length == 1)
            {
                sites[0].opcode = OpCodes.Call;
                sites[0].operand = AccessTools.DeclaredMethod(typeof(InscriptionBodySlotArchivePatch), nameof(Label));
            }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class BelongingsDisplayPatch
    {
        internal const string Inventory = "QudL10n.ItemEquipment.Inventory";
        internal const string Equipment = "QudL10n.ItemEquipment.Equipment";
        internal const string Filter = "Enter text to filter inventory by item name.";
        private const string Slots = Equipment + ".Slot";
        private const string Weight = "QudL10n.ItemEquipment.Weight";
        private const string EndOfWeight = " lbs.}}";
        private const string StartOfWeight = "Total weight: {{Y|";
        private const string WeightDivider = " {{y|/}}  ";
        private static readonly HashSet<string> InventoryLabels = new()
        {
            " {{W|ESC}} or {{W|5}} to exit ", "< {{W|7}} Character | Equipment {{W|9}} >", "<...more>",
            "<more...>", "<{{W|2}} to scroll down>", "<{{W|8}} to scroll up>", "[ {{W|Inventory}} ]", "[{{W|?}} view quick keys]", Filter,
        };
        private static readonly HashSet<string> EquipmentLabels = new()
        {
            "< {{W|7}} Inventory | Factions {{W|9}} >", "<more...>", "[ {{W|Cybernetics}} ]", "[ {{W|Equipment}} ]",
            "{{K|Equipment}} {{Y|Cybernetics}}", "{{Y|Equipment}} {{K|Cybernetics}}",
        };

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(InventoryScreen), nameof(InventoryScreen.Show)),
            AccessTools.DeclaredMethod(typeof(EquipmentScreen), nameof(EquipmentScreen.Show)),
        };

        internal static string InventoryLabel(string raw)
            => raw == Filter ? ClassicInterfaceText.Find(Inventory + ".Filter", raw) ?? raw : ClassicInterfaceText.Compact(Inventory, raw);

        internal static string EquipmentLabel(string raw) => ClassicInterfaceText.Compact(Equipment, raw);

        internal static string InventoryTabs(string[] pieces) => Tabs(pieces, Inventory, "InventoryTabs");

        internal static string EquipmentTabs(string[] pieces) => Tabs(pieces, Equipment, "EquipmentTabs");

        private static string Tabs(string[] pieces, string scope, string key)
            => QuestText.IsChinese && pieces.Length == 5
                ? Frame(scope, key, ("left", pieces[1]), ("right", pieces[3])) ?? string.Concat(pieces)
                : string.Concat(pieces);

        internal static string InventoryButton(string before, string button, string after)
            => Frame(Inventory, "InventoryExit", ("button", button)) ?? string.Concat(before, button, after);

        internal static string EquipmentButton(string before, string button, string after)
        {
            string key = after == "}} to exit " ? "EquipmentExit"
                : before == "[{{K|" ? "PrimaryLimbDisabled" : "PrimaryLimbEnabled";
            return Frame(Equipment, key, ("button", button)) ?? string.Concat(before, button, after);
        }

        internal static string Hidden(string count, string suffix)
            => Frame(Inventory, "InventoryHiddenItems", ("count", count)) ?? string.Concat(count, suffix);

        internal static TextBuilder CategoryCount(TextBuilder builder, string suffix)
        {
            if (!QuestText.IsChinese)
                return builder.Append(suffix);
            string text = builder.ToString();
            int comma = text.LastIndexOf(", ", StringComparison.Ordinal);
            if (comma < 0 || Frame(Inventory, "InventoryCategoryCount", ("count", text[(comma + 2)..])) is not string count)
                return builder.Append(suffix);
            builder.Length = comma;
            return builder.Append(count);
        }

        internal static TextBuilder TotalWeight(TextBuilder builder, string suffix)
        {
            if (!QuestText.IsChinese)
                return builder.Append(suffix);
            string weight = WeightLine(builder.ToString());
            return weight == null ? builder.Append(suffix) : builder.Clear().Append(NativeParameterReplacers.StripRoundMarks(weight));
        }

        internal static string WeightLine(string text)
        {
            int at = text.IndexOf(WeightDivider, StringComparison.Ordinal);
            if (!text.StartsWith(StartOfWeight, StringComparison.Ordinal) || at < StartOfWeight.Length)
                return null;
            return CharacterSheetText.Frame(Weight, "TotalWeight", ("carried", text[StartOfWeight.Length..at]),
                ("limit", text[(at + WeightDivider.Length)..]));
        }

        internal static string CategoryName(string raw) => QuestText.IsChinese && raw != null
            ? NativeParameterReplacers.StripRoundMarks(Physics.Categories.GetDisplayName(raw)) : raw;

        internal static string DetailedSlot(BodyPart part)
            => ClassicInterfaceText.Find(Slots, "CardinalDescription") is string frame
                ? NativeParameterReplacers.StripRoundMarks(frame.StartReplace().SetArgument("part", part, Silent: true).ToString())
                : part.GetCardinalDescription();

        internal static string CompactSlot(BodyPart part) => CardinalSlot(part, titleCase: true);

        internal static string CardinalSlot(BodyPart part, bool titleCase)
        {
            if (!QuestText.IsChinese || !NativeParameterReplacers.DescribePart(part.Name, concise: true, out string name))
                return Fallback();
            int position = part.IgnorePosition ? 1 : part.GetNamePosition();
            return Frame(Slots, "CompactName", ("name", name), ("suffix", position == 1 ? "" : $"（{position}）"))
                ?? Fallback();

            string Fallback() => titleCase ? Grammar.MakeTitleCase(part.GetCardinalName()) : part.GetCardinalName();
        }

        private static string Frame(string scope, string key, params (string Name, string Value)[] arguments)
            => QuestText.IsChinese && CharacterSheetText.Frame(scope, key, arguments) is string display
                ? NativeParameterReplacers.StripRoundMarks(display) : null;

        [HarmonyPriority(Priority.Last)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            bool inventory = original.DeclaringType == typeof(InventoryScreen);
            var labels = inventory ? InventoryLabels : EquipmentLabels;
            var label = AccessTools.Method(typeof(BelongingsDisplayPatch), inventory ? nameof(InventoryLabel) : nameof(EquipmentLabel));
            var concat2 = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var concat3 = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var concatArray = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var append = AccessTools.Method(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(string) });
            var category = AccessTools.Field(typeof(InventoryCategory), nameof(InventoryCategory.Name));
            var description = AccessTools.DeclaredMethod(typeof(BodyPart), nameof(BodyPart.GetCardinalDescription));
            var slot = AccessTools.DeclaredMethod(typeof(BodyPart), nameof(BodyPart.GetCardinalName));
            var title = AccessTools.Method(typeof(Grammar), nameof(Grammar.MakeTitleCase), new[] { typeof(string) });
            int tabs = code.FindIndex(op => op.LoadsConstant("< {{W|"));
            if (tabs >= 0)
                tabs = code.FindIndex(tabs + 1, Math.Min(36, code.Count - tabs - 1), op => op.Calls(concatArray));

            for (int index = 0; index < code.Count; index++)
            {
                var op = code[index];
                var prev = index > 0 ? code[index - 1] : null;
                if (index == tabs)
                    Swap(op, inventory ? nameof(InventoryTabs) : nameof(EquipmentTabs));
                else if (op.Calls(concat3) && (prev.LoadsConstant("}} to exit ") || !inventory && prev.LoadsConstant(" - Set primary limb}}]")))
                    Swap(op, inventory ? nameof(InventoryButton) : nameof(EquipmentButton));
                else if (inventory && op.Calls(concat2) && prev.LoadsConstant(" items hidden by filter"))
                    Swap(op, nameof(Hidden));
                else if (inventory && op.Calls(append))
                {
                    if (prev.LoadsConstant(EndOfWeight))
                        Swap(op, nameof(TotalWeight));
                    else if (prev.LoadsConstant(" item") && index >= 3 && code[index - 3].LoadsConstant(" items"))
                        Swap(op, nameof(CategoryCount));
                }
                else if (!inventory && op.Calls(description))
                    Swap(op, nameof(DetailedSlot));
                else if (!inventory && op.Calls(slot) && index + 1 < code.Count && code[index + 1].Calls(title))
                {
                    Swap(op, nameof(CompactSlot));
                    code[index + 1].opcode = OpCodes.Nop;
                    code[index + 1].operand = null;
                }

                yield return op;
                if (op.opcode == OpCodes.Ldstr && op.operand is string raw && labels.Contains(raw))
                    yield return new CodeInstruction(OpCodes.Call, label);
                if (inventory && op.LoadsField(category) && index + 1 < code.Count && code[index + 1].Calls(append))
                    yield return CodeInstruction.Call(typeof(BelongingsDisplayPatch), nameof(CategoryName));
            }
        }

        private static void Swap(CodeInstruction instruction, string method)
        {
            instruction.opcode = OpCodes.Call;
            instruction.operand = AccessTools.Method(typeof(BelongingsDisplayPatch), method);
        }
    }

    [HarmonyPatch(typeof(Inventory), nameof(Inventory.FireEvent), new[] { typeof(Event) })]
    internal static class EquipSlotChoicePatch
    {
        private const string Scope = "QudL10n.ItemEquipment.Equipment.ChooseSlot";

        private static string SlotChoice(BodyPart part)
        {
            string template = ClassicInterfaceText.Find(Scope, "Slot");
            if (template == null)
                return part.ToString();
            GameObject item = part.Equipped ?? part.DefaultBehavior;
            string equipment = item == null ? "{{K|-}}" : "{{" + (part.Equipped == null ? "K" : "C")
                + "|" + NativeParameterReplacers.StripRoundMarks(item.ShortDisplayName) + "}}";
            string primary = part.Primary ? ClassicInterfaceText.Compact(Scope, "Primary") : "";
            return template.StartReplace().SetArgument("part", BelongingsDisplayPatch.DetailedSlot(part))
                .SetArgument("item", equipment).SetArgument("primary", primary).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var describe = AccessTools.Method(typeof(object), nameof(ToString));
            var append = AccessTools.Method(typeof(List<string>), nameof(List<string>.Add));
            int[] sites = Enumerable.Range(1, code.Count - 2)
                .Where(i => code[i].Calls(describe) && code[i - 1].IsLdloc() && code[i + 1].Calls(append)
                    && code[i - 1].operand is LocalBuilder local && local.LocalType == typeof(BodyPart)).ToArray();
            if (sites.Length == 1)
            {
                code[sites[0]].opcode = OpCodes.Call;
                code[sites[0]].operand = AccessTools.Method(typeof(EquipSlotChoicePatch), nameof(SlotChoice));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(PickItem), nameof(PickItem.ShowPickerInternal))]
    internal static class ItemPickerWeightPatch
    {
        private static StringBuilder TotalWeight(StringBuilder builder, string suffix)
        {
            string weight = QuestText.IsChinese ? BelongingsDisplayPatch.WeightLine(builder.ToString()) : null;
            return weight == null ? builder.Append(suffix) : builder.Clear().Append(weight);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var append = AccessTools.Method(typeof(StringBuilder), nameof(StringBuilder.Append), new[] { typeof(string) });
            int[] sites = Enumerable.Range(1, code.Count - 1)
                .Where(i => code[i].Calls(append) && code[i - 1].LoadsConstant(" lbs.}}")).ToArray();
            if (sites.Length == 1 && code.Any(op => op.LoadsConstant("Total weight: {{Y|")))
            {
                code[sites[0]].opcode = OpCodes.Call;
                code[sites[0]].operand = AccessTools.Method(typeof(ItemPickerWeightPatch), nameof(TotalWeight));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.GetListDisplayContext))]
    internal static class ItemPickerContextPatch
    {
        private const string Scope = "QudL10n.ItemEquipment.PickerLocation";
        private static readonly HashSet<string> States = new() { "self", "inventory", "equipped", "held", "elsewhere" };

        private static string Location(string source) => ClassicInterfaceText.Find(Scope, source) ?? source;

        private static string EquippedPart(string source)
            => QuestText.IsChinese && NativeParameterReplacers.DescribePart(source, concise: true, out string display) ? display : source;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var part = AccessTools.Field(typeof(BodyPart), nameof(BodyPart.Name));
            for (int i = code.Count - 2; i >= 0; i--)
            {
                if (code[i + 1].opcode != OpCodes.Ret || !PlaceNameGenerationPatch.Unlabelled(code[i + 1]))
                    continue;
                if (code[i].LoadsField(part))
                    code.Insert(i + 1, CodeInstruction.Call(typeof(ItemPickerContextPatch), nameof(EquippedPart)));
                else if (code[i].opcode == OpCodes.Ldstr && code[i].operand is string state && States.Contains(state))
                    code.Insert(i + 1, CodeInstruction.Call(typeof(ItemPickerContextPatch), nameof(Location)));
            }
            return code;
        }
    }
}
