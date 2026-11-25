namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection.Emit;
    using HarmonyLib;
    using XRL.Language;
    using XRL.UI;
    using XRL.World.Parts;
    using XRL.World.Text;
    using XRL.World.Text.Attributes;
    using XRL.World.ZoneBuilders;

    [HarmonyPatch(typeof(VillageCoda), nameof(VillageCoda.GenerateEndEvent))]
    internal static class CodaEndingPatch
    {
        private static string Translate(string source)
            => QuestText.IsChinese && Strings.TryGetString("QudL10n.LOC-007969", source, out string frame)
                && !string.IsNullOrEmpty(frame) ? frame : source;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var start = AccessTools.Method(typeof(XRL.GameText), nameof(XRL.GameText.StartReplace), new[] { typeof(string) });
            var subject = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetSubject), new[] { typeof(object), typeof(bool) });
            int[] sites = Enumerable.Range(0, code.Count - 6)
                .Where(i => code[i].opcode == OpCodes.Ldloc_2 && code[i + 1].Calls(start)
                    && code[i + 6].Calls(subject) && PlaceNameGenerationPatch.Unlabelled(code[i + 1])).ToArray();
            if (sites.Length == 1)
                code.Insert(sites[0] + 1, CodeInstruction.Call(typeof(CodaEndingPatch), nameof(Translate)));
            return code;
        }
    }

    [HasVariableReplacer(Lang = "zh")]
    public static class CodaEndingReplacers
    {
        [VariablePostProcessor(new[] { "reviewZhCodaWord" })]
        public static string Word(VariableContext context)
        {
            string original = context.Value.ToString();
            if (context.Parameters.Count == 0)
                return original;
            string group = context.Parameters[0];
            if (group == "title")
                return NativeParameterReplacers.FactionTerm(context);
            string scope = group == "species" ? "QudNativeReview Apparent Species"
                : "HallelujahJeff.QudZh.CodaWord." + group;
            string key = group == "species" ? original : original.ToLowerInvariant();
            return Strings.TryGetString(scope, key, out string translated) ? translated : Term(context);
        }

        [VariablePostProcessor(new[] { "reviewZhCodaTerm" })]
        public static string Term(VariableContext context)
        {
            string original = context.Value.ToString();
            return Strings.TryGetString("QudNativeReview Annal coda", original, out string display) ? display : original;
        }

        [VariablePostProcessor(new[] { "reviewZhCodaYear" })]
        public static string Year(VariableContext context)
        {
            string original = context.Value.ToString();
            return original.EndsWith(" AR", StringComparison.Ordinal) ? original[..^3] : original;
        }

        [VariablePostProcessor(new[] { "reviewZhCodaPlace" })]
        public static string Place(VariableContext context)
            => NativeParameterReplacers.StripRoundMarks(PlaceText.Present(context.Value.ToString()));
    }

    [HarmonyPatch(typeof(VillageCoda), nameof(VillageCoda.SetStatueDescription))]
    internal static class CodaShrineDescriptionPatch
    {
        private const string Scope = "QudL10n.LOC-011668";
        private const string Original = "This shrine depicts a significant event from the life of the ancient =sultan.term= =subject.name=:\n\n";

        private static string TranslatePrefix(string text)
            => QuestText.IsChinese && Strings.TryGetString(Scope, text, out string localized) ? localized : text;

        private static string Description(string prefix, string eventText)
            => QuestText.IsChinese && Strings.TryGetString(Scope, Original, out _)
                ? prefix + NativeParameterReplacers.StripRoundMarks(eventText) + "〔第2轮〕"
                : prefix + eventText;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var setter = AccessTools.PropertySetter(typeof(XRL.World.Parts.Description), nameof(XRL.World.Parts.Description.Short));
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var start = AccessTools.Method(typeof(XRL.GameText), nameof(XRL.GameText.StartReplace), new[] { typeof(string) });
            var prefixes = Enumerable.Range(0, code.Count - 1).Where(i => code[i].LoadsConstant(Original) && code[i + 1].Calls(start)).ToArray();
            var sink = Enumerable.Range(0, code.Count - 1).Where(i => code[i].Calls(concat) && code[i + 1].Calls(setter)).ToArray();
            if (prefixes.Length == 1 && sink.Length == 1)
            {
                code[sink[0]].operand = AccessTools.Method(typeof(CodaShrineDescriptionPatch), nameof(Description));
                code.Insert(prefixes[0] + 1, CodeInstruction.Call(typeof(CodaShrineDescriptionPatch), nameof(TranslatePrefix)));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(VillageSurface), nameof(VillageSurface.CheckReveal))]
    internal static class VillageDiscoveryPatch
    {
        private const string Scope = "QudL10n.RightPanelLog.VillageDiscovery";

        private static string Translate(string source, VillageSurface surface)
        {
            string name = surface.VillageName;
            if (!QuestText.IsChinese || string.IsNullOrEmpty(name))
                return source;

            string variant = source == "You discover the abandoned village of " + name + "."
                || source == "你发现了被遗弃的 " + name + " 村。" || source == "你发现了已经废弃的" + name + "村。" ? "Abandoned"
                : source == "You discover the village of " + name + "." || source == "你发现了 " + name + " 村。"
                    || source == "你发现了" + name + "村。" ? "Inhabited" : null;
            if (variant == null || !Strings.TryGetString(Scope, variant, out string frame) || string.IsNullOrEmpty(frame))
                return source;
            string place = NativeParameterReplacers.StripRoundMarks(PlaceText.Present(name));
            return frame.StartReplace().SetArgument("village", place, Silent: true).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var source = AccessTools.Field(typeof(VillageSurface), nameof(VillageSurface.RevealString));
            var popup = AccessTools.Method(typeof(Popup), nameof(Popup.Show));
            int[] sites = Enumerable.Range(0, code.Count - 8)
                .Where(i => code[i].LoadsField(source) && code[i + 2].LoadsConstant("sfx_newLocation_discovered")
                    && code[i + 8].Calls(popup) && PlaceNameGenerationPatch.Unlabelled(code[i + 1])).ToArray();
            if (sites.Length == 1)
                code.InsertRange(sites[0] + 1, new[] { new CodeInstruction(OpCodes.Ldarg_0),
                    CodeInstruction.Call(typeof(VillageDiscoveryPatch), nameof(Translate)) });
            return code;
        }
    }
}
