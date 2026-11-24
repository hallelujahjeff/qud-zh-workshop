namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using HarmonyLib;
    using Qud.API;
    using XRL;
    using XRL.Language;
    using XRL.UI;
    using XRL.World.Parts;
    using XRL.World.Text;
    using XRL.World.Text.Attributes;
    using XRL.World.Text.Delegates;

    internal static class JournalRecordText
    {
        internal const string Mark = "〔第2轮〕";
        internal const string TabScope = "QudL10n Journal Tab";
        private const string Caravan = "A {{w|dromad}} caravan";
        private const string Maqqom = "The Palladium Reef was once called Maqqom Yd, the Place outside Itself.";

        internal static string ObservationTab()
            => Strings._S(TabScope, JournalScreen.STR_OBSERVATIONS);

        internal static string Present(IBaseJournalEntry entry)
        {
            string source = entry.Text;
            if (!QuestText.IsChinese)
                return source;
            if (entry is JournalMapNote map && map.Category == "Merchants" && source == Caravan
                && map.ID == "DromadMerchant_" + map.ZoneID)
                return Strings._S("QudL10n.TMP-G300-030-DROMAD-NOTE", source);
            if (entry is JournalObservation && entry.ID == "MaqqomYd" && source == Maqqom)
                return Strings._S("QudL10n.RightPanelLog.LOC-000184", source);
            return source;
        }
    }

    [HarmonyPatch(typeof(JournalScreen), nameof(JournalScreen.GetTabDisplayName))]
    internal static class JournalTabDisplayPatch
    {
        private static void Postfix(string Tab, ref string __result)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(__result))
                return;
            if (Tab == JournalScreen.STR_SULTANS || (__result == Tab && (Tab == JournalScreen.STR_LOCATIONS
                || Tab == JournalScreen.STR_OBSERVATIONS || Tab == JournalScreen.STR_VILLAGES
                || Tab == JournalScreen.STR_CHRONOLOGY || Tab == JournalScreen.STR_GENERAL || Tab == JournalScreen.STR_RECIPES)))
                __result = Strings._S(JournalRecordText.TabScope, __result);
        }
    }

    [HarmonyPatch(typeof(IBaseJournalEntry), nameof(IBaseJournalEntry.GetShortText))]
    internal static class JournalShortTextPatch
    {
        private static void Postfix(IBaseJournalEntry __instance, ref string __result)
        {
            if (__result == __instance.Text)
                __result = JournalRecordText.Present(__instance);
        }
    }

    [HarmonyPatch(typeof(IBaseJournalEntry), nameof(IBaseJournalEntry.GetDisplayText))]
    internal static class ObservationEntryPatch
    {
        private static void Postfix(IBaseJournalEntry __instance, ref string __result)
        {
            if (__instance is not JournalObservation observation)
                return;
            string display = JournalRecordText.Present(observation);
            string source = observation.Text;
            if (display != source && __result?.StartsWith(source, StringComparison.Ordinal) == true)
                __result = display + JournalRecordText.Mark + __result[source.Length..];
        }
    }

    [HasVariableReplacer(Lang = "zh")]
    public static class JournalRecordReplacers
    {
        [VariableReplacer(new[] { "text" }, Capitalization = true, Override = true)]
        public static string Text(VariableContext context, IBaseJournalEntry entry)
        {
            string display = JournalRecordText.Present(entry);
            return display != entry.Text ? display : JournalReplacers.Text(context, entry);
        }

        [VariableReplacer(new[] { "text.plain" }, Capitalization = true, Override = true)]
        public static string PlainText(VariableContext context, IBaseJournalEntry entry)
        {
            string display = JournalRecordText.Present(entry);
            return display != entry.Text ? display : JournalReplacers.PlainText(context, entry);
        }
    }

    [HarmonyPatch(typeof(JournalObservation), nameof(JournalObservation.Reveal))]
    internal static class ObservationRevealPatch
    {
        private static string Render(string original, JournalObservation note)
        {
            if (!QuestText.IsChinese || !Strings.TryGetString("QudL10n.RightPanelLog.LOC-011414", "Observation", out string frame))
                return original;
            string text = string.IsNullOrEmpty(note.RevealText) ? JournalRecordText.Present(note) : note.RevealText;
            return frame.StartReplace().SetArgument("note", text).SetArgument("tab", JournalRecordText.ObservationTab()).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var message = AccessTools.Method(typeof(IBaseJournalEntry), nameof(IBaseJournalEntry.DisplayMessage));
            var toString = AccessTools.Method(typeof(object), nameof(object.ToString), Type.EmptyTypes);
            var at = code.FindIndex(instruction => instruction.Calls(message));
            if (at >= 2 && code[at - 2].Calls(toString) && code[at - 1].opcode == OpCodes.Ldnull
                && code.Count(instruction => instruction.Calls(message)) == 1
                && PlaceNameGenerationPatch.Unlabelled(code[at - 1]))
                code.InsertRange(at - 1, new[] { new CodeInstruction(OpCodes.Ldarg_0),
                    CodeInstruction.Call(typeof(ObservationRevealPatch), nameof(Render)) });
            return code;
        }
    }

    [HarmonyPatch(typeof(DromadCaravan), nameof(DromadCaravan.Render))]
    internal static class CaravanDiscoveryPatch
    {
        private const string Source = "You spot a {{w|dromad}} caravan.";

        private static string Notice(string original) => QuestText.IsChinese
            ? Strings._S("QudL10n.TMP-G300-030-DROMAD-SPOTTED", original) : original;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var display = AccessTools.Method(typeof(IBaseJournalEntry), nameof(IBaseJournalEntry.DisplayMessage));
            var sites = Enumerable.Range(0, Math.Max(0, code.Count - 2)).Where(i => code[i].LoadsConstant(Source)
                && code[i + 1].opcode == OpCodes.Ldnull && code[i + 2].Calls(display)
                && PlaceNameGenerationPatch.Unlabelled(code[i + 1])).ToArray();
            if (sites.Length == 2)
                for (int i = sites.Length - 1; i >= 0; i--)
                    code.Insert(sites[i] + 1, CodeInstruction.Call(typeof(CaravanDiscoveryPatch), nameof(Notice)));
            return code;
        }
    }

    [HarmonyPatch(typeof(ChavvahSystem), nameof(ChavvahSystem.Reveal))]
    internal static class ChavvahDiscoveryPatch
    {
        private static string Render(ReplaceBuilder builder, JournalMapNote note, bool attune)
            => (QuestText.IsChinese && !attune && note != null ? builder.SetArgument("note", note) : builder).ToString();

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var render = AccessTools.Method(typeof(object), nameof(object.ToString), Type.EmptyTypes);
            var sites = Enumerable.Range(1, Math.Max(0, code.Count - 1)).Where(i => code[i].Calls(render)
                && code[i - 1].opcode == OpCodes.Ldloc_1).ToArray();
            if (sites.Length != 1 || original.GetMethodBody()?.LocalVariables.FirstOrDefault()?.LocalType != typeof(JournalMapNote))
                return code;
            int at = sites[0];
            if (!PlaceNameGenerationPatch.Unlabelled(code[at]))
                return code;
            code[at] = CodeInstruction.Call(typeof(ChavvahDiscoveryPatch), nameof(Render));
            code.InsertRange(at, new[] { new CodeInstruction(OpCodes.Ldloc_0), new CodeInstruction(OpCodes.Ldarg_1) });
            return code;
        }
    }
}
