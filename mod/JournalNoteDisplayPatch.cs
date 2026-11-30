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
        private const string Tzimtzlum = "There exists a pocket dimension known as {{O|Tzimtzlum}}.";

        internal static string ObservationTab()
            => Strings._S(TabScope, JournalScreen.STR_OBSERVATIONS);

        internal static string Present(IBaseJournalEntry entry)
        {
            string source = entry.Text;
            if (!QuestText.IsChinese)
                return source;
            if (entry is JournalSultanNote sultan)
                return SultanHistoryText.Present(source, HistoryAPI.GetEvent(sultan.EventID));
            if (entry is JournalMapNote map && map.Category == "Merchants" && source == Caravan
                && map.ID == "DromadMerchant_" + map.ZoneID)
                return Strings._S("QudL10n.TMP-G300-030-DROMAD-NOTE", source);
            if (entry is JournalObservation && entry.ID == "MaqqomYd" && source == Maqqom)
                return Strings._S("QudL10n.RightPanelLog.LOC-000184", source);
            if (entry is JournalObservation { ID: "$Tzimtzlum", Category: "Dimensions" } && source == Tzimtzlum)
                return Strings._S("DimensionManager Journal Observation", source);
            return source;
        }
    }

    [HarmonyPatch(typeof(JournalScreen), nameof(JournalScreen.GetTabDisplayName))]
    internal static class JournalTabDisplayPatch
    {
        private const string HistorySuffix = " Histories";

        private static void Postfix(string Tab, ref string __result)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(__result))
                return;
            if (Tab == JournalScreen.STR_SULTANS)
            {
                string translated = ClassicInterfaceText.Find(JournalRecordText.TabScope, __result);
                if (translated == null && __result.Length > HistorySuffix.Length && __result.EndsWith(HistorySuffix, StringComparison.Ordinal))
                    translated = CharacterSheetText.Frame("QudL10n Journal Dynamic Ruler Tab", "=term= Histories",
                        ("term", __result[..^HistorySuffix.Length]));
                __result = translated ?? __result;
            }
            else if (__result == Tab && (Tab == JournalScreen.STR_LOCATIONS
                || Tab == JournalScreen.STR_OBSERVATIONS || Tab == JournalScreen.STR_VILLAGES
                || Tab == JournalScreen.STR_CHRONOLOGY || Tab == JournalScreen.STR_GENERAL || Tab == JournalScreen.STR_RECIPES))
                __result = Strings._S(JournalRecordText.TabScope, __result);
        }
    }

    [HarmonyPatch]
    internal static class ClassicJournalDisplayPatch
    {
        internal const string Scope = "QudL10n.QuestJournal.Journal";
        internal const string NewName = "Enter a name for this location.";
        internal const string DeleteEntry = "Are you sure you want to delete this entry?";
        internal const string KeyboardTabs = "< {{W|7}} Quests | Tinkering {{W|9}} >";
        internal const string RenamePrompt = "Enter a new name for ";
        internal const string NamedPrefix = "You start calling this location '";
        private const string NamedRecordPrefix = "You started calling a location '";
        private const string RecordScope = "QudL10n.LOC-006305";
        private const string RecordNamed = "You started calling a location '=newName='.";
        private const string RecordRenamed = "You stopped calling a location '=oldName=' and start calling it '=newName='.";
        private const string AtlasRecord = "In =month= of =year=, =historyName= commanded =possessive= cartographers to change the name of =oldPlace= in the world atlas to =newName=.";
        private const string GospelStart = "In =historyYear=, =historyName= won a decisive victory against the combined forces of =landmarkText=";
        private const string GospelEnd = ". As a result of the battle, =ruinedPlace= was so =ruinReason= that it was renamed =newName=.";

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(JournalScreen), nameof(JournalScreen.Show));
            yield return AccessTools.DeclaredMethod(typeof(JournalScreen), nameof(JournalScreen.HandleInsert));
            yield return AccessTools.DeclaredMethod(typeof(JournalScreen), nameof(JournalScreen.HandleDelete));
        }

        private static string Compact(string key, params (string Name, string Value)[] arguments)
            => QuestText.IsChinese && CharacterSheetText.Frame(Scope, key, arguments) is string display
                ? NativeParameterReplacers.StripRoundMarks(display) : null;

        internal static string Fixed(string raw) => raw switch
        {
            KeyboardTabs => Compact("Tabs", ("left", "7"), ("right", "9")) ?? raw,
            NewName or DeleteEntry or "Entry text" => ClassicInterfaceText.Find(Scope, raw) ?? raw,
            _ => ClassicInterfaceText.Compact(Scope, raw),
        };

        internal static string Button(string prefix, string button, string suffix)
        {
            string key = suffix == "}} to exit " ? "Exit" : suffix == "}} - Delete " ? "Delete" : "RenameAction";
            return Compact(key, ("button", button)) ?? string.Concat(prefix, button, suffix);
        }

        internal static string Controls(string[] parts)
        {
            if (parts.Length != 5)
                return string.Concat(parts);
            string display = parts[4] == "}} >" ? Compact("Tabs", ("left", parts[1]), ("right", parts[3]))
                : Compact("AddDelete", ("add", parts[1]), ("delete", parts[3]));
            return display ?? string.Concat(parts);
        }

        internal static string Naming(string prefix, string name, string suffix)
        {
            bool rename = prefix == RenamePrompt;
            string template = ClassicInterfaceText.Find(rename ? Scope : "QudL10n.RightPanelLog.LOC-006310",
                rename ? "RenamePlace" : "Named");
            return template == null ? string.Concat(prefix, name, suffix)
                : template.StartReplace().SetArgument(rename ? "place" : "name", name, Silent: true).ToString();
        }

        internal static string Renamed(string[] parts)
            => parts.Length == 5 && ClassicInterfaceText.Find("QudL10n.RightPanelLog.LOC-006303", "Renamed") is string template
                ? template.StartReplace().SetArgument("before", parts[1], Silent: true).SetArgument("after", parts[3], Silent: true).ToString()
                : string.Concat(parts);

        internal static string NamedRecord(string prefix, string name, string suffix)
            => ClassicInterfaceText.Find(RecordScope, RecordNamed) is string frame
                ? frame.StartReplace().SetArgument("newName", name, Silent: true).ToString() : string.Concat(prefix, name, suffix);

        internal static string RenamedRecord(string[] parts)
            => parts.Length == 5 && ClassicInterfaceText.Find(RecordScope, RecordRenamed) is string frame
                ? frame.StartReplace().SetArgument("oldName", parts[1], Silent: true).SetArgument("newName", parts[3], Silent: true).ToString()
                : string.Concat(parts);

        internal static string Landmark(JournalMapNote note) => QuestText.IsChinese ? PlaceText.MapName(note) : note.Text;

        private static string ProsaicPlace(string name, bool namedByPlayer)
        {
            const string outskirts = "the outskirts of ";
            if (namedByPlayer)
                return name;
            if (name == "an unnamed place")
                return ClassicInterfaceText.Compact(RecordScope, name);
            if (name?.StartsWith(outskirts, StringComparison.Ordinal) == true)
            {
                string display = CharacterSheetText.Frame(RecordScope, "Outskirts",
                    ("place", PlaceText.PresentDecorated(name[outskirts.Length..])));
                if (display != null)
                    return NativeParameterReplacers.StripRoundMarks(display);
            }
            return PlaceText.PresentDecorated(name);
        }

        internal static string LocationMural(string[] parts, bool namedByPlayer)
            => parts.Length == 11 && ClassicInterfaceText.Find(RecordScope, AtlasRecord) is string frame
                ? frame.StartReplace().Explicit().Cull(false).SetArgument("historyName", "=name=", Silent: true)
                    .SetArgument("month", parts[1], Silent: true).SetArgument("year", parts[3], Silent: true)
                    .SetArgument("oldPlace", ProsaicPlace(parts[7], namedByPlayer), Silent: true)
                    .SetArgument("newName", parts[9], Silent: true).ToString()
                : string.Concat(parts);

        internal static string LocationGospel(string[] parts)
        {
            if (parts.Length != 11)
                return string.Concat(parts);
            string key = GospelStart + parts[2] + "=battlePlace=" + GospelEnd;
            bool namedByPlayer = parts[2] == " at the bloody Battle of ";
            return ClassicInterfaceText.Find(RecordScope, key) is string frame
                ? frame.StartReplace().Explicit().Cull(false).SetArgument("historyYear", "=year=", Silent: true)
                    .SetArgument("historyName", "=name=", Silent: true)
                    .SetArgument("landmarkText", parts[1], Silent: true)
                    .SetArgument("battlePlace", ProsaicPlace(parts[3], namedByPlayer), Silent: true)
                    .SetArgument("ruinedPlace", ProsaicPlace(parts[5], namedByPlayer), Silent: true)
                    .SetArgument("ruinReason", "<spice.elements." + parts[7] + ".ruinReason>", Silent: true)
                    .SetArgument("newName", parts[9], Silent: true).ToString()
                : string.Concat(parts);
        }

        [HarmonyPriority(Priority.Last)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            bool screen = original.Name == nameof(JournalScreen.Show);
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var array = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var nearest = AccessTools.Method(typeof(JournalAPI), nameof(JournalAPI.GetLandmarkNearest));
            var noteText = AccessTools.Field(typeof(IBaseJournalEntry), nameof(IBaseJournalEntry.Text));
            var code = instructions.ToList();
            for (int index = 0; index < code.Count; index++)
            {
                var op = code[index];
                string adapter = null;
                if (screen && index >= 3 && op.Calls(concat))
                {
                    if (code[index - 1].operand is "}} to exit " or "}} - Delete " or "}} - Rename Location")
                        adapter = nameof(Button);
                    else if (code[index - 3].operand is RenamePrompt or NamedPrefix)
                        adapter = nameof(Naming);
                    else if (code[index - 3].LoadsConstant(NamedRecordPrefix))
                        adapter = nameof(NamedRecord);
                }
                else if (screen && index >= 10 && op.Calls(array))
                {
                    if (code[index - 2].operand is "}} >" or "}} - Delete ")
                        adapter = nameof(Controls);
                    else if (code[index - 2].LoadsConstant("'.") && code[index - 10].LoadsConstant("' and start calling it '") && index + 2 < code.Count)
                    {
                        if (code[index + 1].opcode == OpCodes.Ldnull && code[index + 2].LoadsConstant("Sounds/UI/ui_notification"))
                            adapter = nameof(Renamed);
                        else if (code[index + 1].LoadsConstant(11) && code[index + 2].opcode == OpCodes.Newarr)
                            adapter = nameof(RenamedRecord);
                    }
                    else if (code[index - 2].LoadsConstant("."))
                    {
                        if (code[index - 10].LoadsConstant(" in the world atlas to "))
                            adapter = nameof(LocationMural);
                        else if (code[index - 10].LoadsConstant(".ruinReason> that it was renamed "))
                            adapter = nameof(LocationGospel);
                    }
                }
                if (screen && index > 0 && op.LoadsField(noteText) && code[index - 1].Calls(nearest))
                {
                    op.opcode = OpCodes.Call;
                    adapter = nameof(Landmark);
                }
                if (adapter == nameof(LocationMural))
                    yield return CodeInstruction.LoadLocal(20);
                if (adapter != null)
                    op.operand = AccessTools.Method(typeof(ClassicJournalDisplayPatch), adapter);
                yield return op;
                if (op.opcode == OpCodes.Ldstr && (screen
                        ? op.operand is "[ {{W|Journal}} ]" or KeyboardTabs or " {{W|del}} - Delete " or NewName
                        : op.operand is DeleteEntry or "Entry text"))
                    yield return CodeInstruction.Call(typeof(ClassicJournalDisplayPatch), nameof(Fixed));
            }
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
            if (__instance is not (JournalObservation or JournalSultanNote))
                return;
            string display = JournalRecordText.Present(__instance);
            string source = __instance.Text;
            if (display != source && __result?.StartsWith(source, StringComparison.Ordinal) == true)
                __result = display + (__instance is JournalObservation ? JournalRecordText.Mark : "") + __result[source.Length..];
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
