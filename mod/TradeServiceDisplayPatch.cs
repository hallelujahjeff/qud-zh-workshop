namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection.Emit;
    using HarmonyLib;
    using XRL.Language;
    using XRL.UI;
    using XRL.UI.Framework;
    using XRL.UI.ObjectFinderClassifiers;
    using XRL.World.Parts;
    using XRL.World.Text;
    using XRL.World.Text.Attributes;

    [HarmonyPatch(typeof(TradeUI), nameof(TradeUI.ShowVendorActions))]
    internal static class VendorActionDisplayPatch
    {
        private const string Title = "select an action";

        private static string Translate(string scope, string source)
            => Strings.TryGetString(scope, source, out string translated) && !string.IsNullOrEmpty(translated)
                ? translated : source;

        private static string MenuTitle(string source) => QuestText.IsChinese ? Translate("QudL10n.LOC-013783", source) : source;

        private static string[] MenuOptions(string[] choices)
        {
            if (QuestText.IsChinese)
                for (int index = 0; index < choices.Length; index++)
                    choices[index] = Translate("QudL10n Vendor Action", choices[index]);
            return choices;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var toOptions = AccessTools.Method(typeof(List<string>), nameof(List<string>.ToArray));
            var toHotkeys = AccessTools.Method(typeof(List<char>), nameof(List<char>.ToArray));
            var pick = AccessTools.Method(typeof(Popup), nameof(Popup.PickOption));
            int title = code.FindIndex(instruction => instruction.LoadsConstant(Title));
            if (title < 0 || title + 1 >= code.Count || code[title + 1].opcode != OpCodes.Ldnull)
                return code;
            int popup = code.FindIndex(title + 1, instruction => instruction.Calls(pick));
            if (popup <= title)
                return code;
            var call = Enumerable.Range(title + 1, popup - title - 1).Where(i => code[i].Calls(toOptions)).ToArray();
            if (call.Length != 1 || !code.Skip(call[0] + 1).Take(popup - call[0] - 1).Any(instruction => instruction.Calls(toHotkeys))
                || !PlaceNameGenerationPatch.Unlabelled(code[title + 1]) || !PlaceNameGenerationPatch.Unlabelled(code[call[0] + 1]))
                return code;
            // The original List<string> is also used for dispatch and the return value. Only its popup copy is translated.
            code.Insert(call[0] + 1, CodeInstruction.Call(typeof(VendorActionDisplayPatch), nameof(MenuOptions)));
            code.Insert(title + 1, CodeInstruction.Call(typeof(VendorActionDisplayPatch), nameof(MenuTitle)));
            return code;
        }
    }

    [HasVariableReplacer(Lang = "zh")]
    [HarmonyPatch(typeof(Qud.UI.TradeScreen), nameof(Qud.UI.TradeScreen.UpdateViewFromData))]
    public static class TradeCategoryDisplayPatch
    {
        private static string Category(string raw)
        {
            if (string.IsNullOrEmpty(raw))
                return raw;
            if (raw == "*All" && Strings.TryGetString("QudL10n.Trade.Filter", raw, out string all) && !string.IsNullOrEmpty(all))
                return all;
            return Physics.Categories.GetDisplayName(raw);
        }

        [VariablePostProcessor(new[] { "reviewZhTradeCategory" })]
        public static string CategoryText(VariableContext context)
        {
            string raw = context.Value.ToString();
            return QuestText.IsChinese ? Category(raw) : raw;
        }

        private static Func<string, string> FilterTooltip() => QuestText.IsChinese ? Category : null;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var setCategories = AccessTools.Method(typeof(FilterBar), nameof(FilterBar.SetCategories));
            var sites = Enumerable.Range(1, code.Count - 1)
                .Where(index => code[index].Calls(setCategories) && code[index - 1].opcode == OpCodes.Ldnull)
                .ToArray();
            if (sites.Length == 1)
            {
                var provider = code[sites[0] - 1];
                provider.opcode = OpCodes.Call;
                provider.operand = AccessTools.Method(typeof(TradeCategoryDisplayPatch), nameof(FilterTooltip));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(Qud.UI.FilterBarCategoryButton), nameof(Qud.UI.FilterBarCategoryButton.SetCategory))]
    internal static class TradeFilterButtonDisplayPatch
    {
        private static string Read(string context, string key, string fallback)
            => Strings.TryGetString(context, key, out string label) && !string.IsNullOrEmpty(label) ? label : fallback;

        private static string Label(string raw, string category)
        {
            if (!QuestText.IsChinese)
                return raw;
            if (category == "*All" && raw == "ALL")
                return Read("QudL10n.SystemUI.Filters", raw, raw);
            return raw == category ? Read("QudL10n.ItemEquipment.ModFilter", raw, raw) : raw;
        }

        private static string FallbackTooltip(string raw, string category)
        {
            if (!QuestText.IsChinese || raw != category)
                return raw;
            return category == "*All" ? Read("QudL10n.SystemUI.Filters", "ALL", raw)
                : Read("QudL10n.ItemEquipment.ModFilter", raw, raw);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var text = AccessTools.Field(typeof(Qud.UI.FilterBarCategoryButton), nameof(Qud.UI.FilterBarCategoryButton.text));
            var tooltip = AccessTools.Field(typeof(Qud.UI.FilterBarCategoryButton), nameof(Qud.UI.FilterBarCategoryButton.Tooltip));
            var setText = AccessTools.Method(typeof(UITextSkin), nameof(UITextSkin.SetText), new[] { typeof(string) });
            var sites = Enumerable.Range(2, code.Count - 2).Where(index => code[index].Calls(setText)
                && code[index - 2].LoadsField(text) && code[index - 1].IsLdloc()).ToArray();
            int store = code.FindIndex(instruction => instruction.StoresField(tooltip));
            if (sites.Length != 1 || store < 0 || store >= sites[0] || code[store].blocks.Count != 0
                || !PlaceNameGenerationPatch.Unlabelled(code[sites[0]]))
                return code;
            code.InsertRange(sites[0], new[] { new CodeInstruction(OpCodes.Ldarg_1),
                CodeInstruction.Call(typeof(TradeFilterButtonDisplayPatch), nameof(Label)) });
            var category = new CodeInstruction(OpCodes.Ldarg_1);
            category.labels.AddRange(code[store].labels);
            code[store].labels.Clear();
            code.InsertRange(store, new[] { category, CodeInstruction.Call(typeof(TradeFilterButtonDisplayPatch), nameof(FallbackTooltip)) });
            return code;
        }
    }

    [HarmonyPatch(typeof(ObjectFinder), nameof(ObjectFinder.ConfigFilters))]
    internal static class ObjectFinderFilterDisplayPatch
    {
        private const string Scope = "QudL10n.SystemUI.ObjectFinder";
        private const string Title = "Pick a filter to change";

        private static string Text(string raw) => ClassicInterfaceText.Find(Scope, raw) ?? raw;

        private static string Classifier(ObjectFinder.Classifier classifier)
        {
            string raw = classifier.GetDisplayName();
            return classifier.GetType().Assembly == typeof(ObjectFinder).Assembly
                && classifier is Everything or Cosmetic or Pools or NonCombatPlantlife or Walls or NotTakeable or Player
                ? Text(raw) : raw;
        }

        private static string[] Actions(string[] choices)
        {
            if (QuestText.IsChinese)
                for (int i = 0; i < choices.Length; i++)
                    choices[i] = Text(choices[i]);
            return choices;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var classifier = AccessTools.Method(typeof(ObjectFinder.Classifier), nameof(ObjectFinder.Classifier.GetDisplayName));
            var state = AccessTools.PropertyGetter(typeof(ObjectFinder.FilterRule), nameof(ObjectFinder.FilterRule.stateName));
            var list = AccessTools.Method(typeof(List<string>), nameof(List<string>.ToArray));
            foreach (var op in instructions)
            {
                if (op.Calls(classifier))
                {
                    op.opcode = OpCodes.Call;
                    op.operand = AccessTools.Method(typeof(ObjectFinderFilterDisplayPatch), nameof(Classifier));
                }
                yield return op;
                if (op.Calls(state) || op.LoadsConstant(Title))
                    yield return CodeInstruction.Call(typeof(ObjectFinderFilterDisplayPatch), nameof(Text));
                else if (op.Calls(list))
                    yield return CodeInstruction.Call(typeof(ObjectFinderFilterDisplayPatch), nameof(Actions));
            }
        }
    }
}
