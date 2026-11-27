using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text.RegularExpressions;
using HarmonyLib;
using Qud.API;
using Qud.UI;
using XRL;
using XRL.Language;
using XRL.Messages;
using XRL.UI;
using XRL.World;
using XRL.World.Anatomy;
using XRL.World.Parts;
using XRL.World.Quests;
using XRL.World.QuestManagers;
using XRL.World.Text;
using XRL.World.Text.Attributes;
using XRL.World.Text.Delegates;
using PaxInfectLimb = XRL.World.Conversations.Parts.PaxInfectLimb;

namespace HallelujahJeff.QudZhWorkshopProbe
{
    [HarmonyPatch(typeof(LandingPadsSystem), nameof(LandingPadsSystem.updateQuestStatus))]
    internal static class LandingPadsCandidateDisplayPatch
    {
        private const string Scope = "QudL10n.LOC-012357";
        private const string Heading = "The following factions have agreed to provide sanctuary for the slynth.\n";
        private const string TooLow = " [reputation too low]}}";

        private static string Header(string original) => ClassicInterfaceText.Find(Scope, original) ?? original;

        private static string Candidate(string glyph, string open, string factionName, string close)
        {
            string template = ClassicInterfaceText.Find(Scope, "=glyph=" + open + "=factionName=" + close);
            return template == null ? string.Concat(glyph, open, factionName, close)
                : template.StartReplace().SetArgument("glyph", glyph ?? "").SetArgument("factionName", factionName ?? "").ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var append = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(string) });
            var compound = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.Compound), new[] { typeof(string), typeof(char) });
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string), typeof(string) });
            var factionName = AccessTools.DeclaredMethod(typeof(Faction), nameof(Faction.GetFormattedName), new[] { typeof(string) });
            int heading = code.FindIndex(op => op.LoadsConstant(Heading));
            int[] rows = Enumerable.Range(3, code.Count - 5).Where(i => code[i].Calls(concat) && code[i + 2].Calls(compound)
                && code[i - 2].Calls(factionName) && (code[i - 1].LoadsConstant("}}") || code[i - 1].LoadsConstant(TooLow))).ToArray();
            if (heading >= 0 && code[heading + 1].Calls(append) && rows.Length == 2 && code[rows[1] - 1].LoadsConstant(TooLow))
            {
                foreach (int row in rows)
                    code[row].operand = AccessTools.DeclaredMethod(typeof(LandingPadsCandidateDisplayPatch), nameof(Candidate));
                code.Insert(heading + 1, CodeInstruction.Call(typeof(LandingPadsCandidateDisplayPatch), nameof(Header)));
            }
            return code;
        }
    }

    internal static class QuestText
    {
        internal const string Scope = "HallelujahJeff.QudZh.Quests";
        internal const string QuestAlias = "hallelujahjeffQudZhQuest";
        internal const string ReclamationScope = "QudL10n.QuestJournal.Reclamation";
        private const string RetryPrefix = "Reclamation, attempt #";
        private const string LocalizedRetryPrefix = "Reclamation（第 ";
        private const string LocalizedRetrySuffix = " 次尝试）";
        private const string DefeatPrefix = "Defeat ";

        internal static bool IsChinese => LanguageLoader.ActiveLanguage == "zh";

        internal static string Part(string value) => value.Length.ToString(CultureInfo.InvariantCulture) + ":" + value;

        internal static bool TryText(string key, out string value)
        {
            value = null;
            return Strings.TryGetString(Scope, Scope + ":" + key, out value) && !string.IsNullOrEmpty(value);
        }

        internal static string Title(Quest quest, string source)
        {
            if (!IsChinese || quest.ID == null || source == null)
                return source;
            if (quest.SystemType == typeof(SpreadPax))
                return SpreadPaxText.Title(source);
            if (TryText("title:" + Part(quest.ID) + source, out string title))
                return title;
            if (quest.ID == "Reclamation" && TryRetryAttempt(source, out int attempt)
                && attempt > 0 && TryText("title:" + Part(quest.ID) + quest.ID, out title)
                && TryText("RetryTitle", out string template))
                return template.StartReplace().SetArgument("title", title, Silent: true)
                    .SetArgument("attempt", attempt, Silent: true).ToString();
            return source;
        }

        private static bool TryRetryAttempt(string source, out int attempt)
        {
            attempt = 0;
            if (source.StartsWith(RetryPrefix, StringComparison.Ordinal))
                return int.TryParse(source.AsSpan(RetryPrefix.Length), NumberStyles.None, CultureInfo.InvariantCulture, out attempt);
            return source.Length > LocalizedRetryPrefix.Length + LocalizedRetrySuffix.Length
                && source.StartsWith(LocalizedRetryPrefix, StringComparison.Ordinal)
                && source.EndsWith(LocalizedRetrySuffix, StringComparison.Ordinal)
                && int.TryParse(source.AsSpan(LocalizedRetryPrefix.Length, source.Length - LocalizedRetryPrefix.Length - LocalizedRetrySuffix.Length),
                    NumberStyles.None, CultureInfo.InvariantCulture, out attempt);
        }

        internal static string StepName(Quest quest, QuestStep step, string source)
        {
            if (!IsChinese || quest.ID == null || step.ID == null || source == null)
                return source;
            if (quest.SystemType == typeof(SpreadPax))
                return SpreadPaxText.Step(quest, step.ID, source, title: true);
            if (TryText("step:" + Part(quest.ID) + Part(step.ID) + source, out string name))
                return name;
            if (quest.ID == "Reclamation" && (step.ID == "Warleader1" || step.ID == "Warleader2"
                || step.ID == "Warleader3" || step.ID == "Warleader4")
                && source.StartsWith(DefeatPrefix, StringComparison.Ordinal) && source.Length > DefeatPrefix.Length
                && source != "Defeat =name=" && TryText("Warleader", out string template))
                return template.StartReplace().SetArgument("name", source.Substring(DefeatPrefix.Length), Silent: true).ToString();
            return source;
        }

        internal static string StepBody(string source, Quest quest, QuestStep step)
        {
            if (!IsChinese || source == null || quest.ID == null || step.ID == null)
                return source;
            if (quest.SystemType == typeof(SpreadPax))
                return SpreadPaxText.Step(quest, step.ID, source, title: false);
            if (TryText("body:" + Part(quest.ID) + Part(step.ID) + source, out string body))
                return body;
            if (quest.ID != "Reclamation" || step.ID != "Nephal" || string.IsNullOrEmpty(step.Value)
                || !ScopedStringLoadPatch.TryGet(ReclamationScope, "Nephal", out string template))
                return source;
            const string stock = "Remove the threat of ";
            string prefix = source.StartsWith(stock, StringComparison.Ordinal) ? stock : "消除 ";
            string suffix = prefix == stock ? "." : " 的威胁。";
            if (!source.StartsWith(prefix, StringComparison.Ordinal) || !source.EndsWith(suffix, StringComparison.Ordinal)
                || source.Length <= prefix.Length + suffix.Length)
                return source;
            string name = source[prefix.Length..^suffix.Length];
            return template.StartReplace().SetArgument("target", BlueprintName(step.Value, name), Silent: true).ToString();
        }

        internal static string BlueprintName(string blueprint, string source)
            => IsChinese && blueprint != null && source != null
                && ScopedStringLoadPatch.TryGet("QudL10n.ItemEquipment.GeneratedName.Blueprint." + blueprint, source, out string translated)
                ? NativeParameterReplacers.StripRoundMarks(translated) : source;

        internal static string Notice(string original, Quest quest, QuestStep step, string key)
        {
            if (!IsChinese || !TryText("notice:" + key, out string template))
                return original;
            var builder = template.StartReplace().SetArgument("quest", quest.DisplayName, Silent: true);
            if (step != null)
                builder.SetArgument("step", StepName(quest, step, step.Name), Silent: true);
            return builder.ToString();
        }

        internal static string Reward(string original, string notice, QuestStep step)
        {
            if (!IsChinese || !TryText("notice:StepXp", out string template))
                return original;
            return notice + template.StartReplace().SetArgument("xp", step.XP, Silent: true).ToString();
        }

        internal static ReplaceBuilder CarryQuest(ReplaceBuilder builder, Quest quest)
            => IsChinese ? builder.SetArgument(QuestAlias, quest, Silent: true) : builder;
    }

    internal static class SpreadPaxText
    {
        private const string Notice = "QudL10n.RightPanelLog.SpreadKlanq";
        private const string Steps = "QudL10n.LOC-012325";
        private const string Story = "QudL10n.QuestJournal.SpreadKlanq";
        private const string QuestTitle = "Spread Klanq around Qud in 4 Ways of Your Choosing";
        private const string MuralStart = "Bless the ";
        private const string MuralEnd = ", when =name= cemented a historic alliance with the godhead Klanq and the two became one!"
            + " Together the being known as Klanq-=name= puffed the Royal Vapor into every nook and crevice of Qud.";
        private static readonly Regex Day = new Regex(@"^(?:第)?([0-9]{1,2})(?:st|nd|rd|th|日)?$", RegexOptions.CultureInvariant);

        internal static string Title(string source) => source == QuestTitle ? ClassicInterfaceText.Find(Notice, source) ?? source : source;

        private static string ItemName(string blueprint, string original)
        {
            if (original.Any(c => c >= '\u3400' && c <= '\u9fff'))
                return original;
            if (GameObjectFactory.Factory.Blueprints.TryGetValue(blueprint, out var item)
                && item.GetPartParameter<string>("Render", "DisplayName") is string name && !name.Contains('=')
                && name.Any(c => c >= '\u3400' && c <= '\u9fff'))
                return name;
            return original;
        }

        internal static string Step(Quest quest, string id, string source, bool title)
        {
            if (source == null || id == null || quest.System is not SpreadPax system || system.MyQuestID != quest.ID
                || system.Steps?.FirstOrDefault(candidate => candidate.Name == id)?.Target is not string target)
                return source;
            if (target == "Underground:20" && !title && source == "Puff Klanq spores at a depth of at least 20 levels.")
                return CharacterSheetText.Frame(Steps, "Puff Klanq spores at a depth of at least =depth= levels.", ("depth", "20")) ?? source;
            if (target == "Underground:20" || target.StartsWith("Place:", StringComparison.Ordinal))
                return ClassicInterfaceText.Find(Steps, source) ?? source;

            bool faction = target.StartsWith("Faction:", StringComparison.Ordinal);
            if (!faction && !target.StartsWith("Item:", StringComparison.Ordinal))
                return source;
            string prefix = faction ? (title ? "Spread Klanq to " : "Puff Klanq spores on a sentient member of the ")
                : (title ? "Spread Klanq onto " : "Puff Klanq spores onto ");
            string suffix = faction && !title ? " faction." : "";
            if (source.Length <= prefix.Length + suffix.Length || !source.StartsWith(prefix, StringComparison.Ordinal)
                || !source.EndsWith(suffix, StringComparison.Ordinal))
                return source;
            string name = source.Substring(prefix.Length, source.Length - prefix.Length - suffix.Length);
            if (faction && Factions.TryGet(target["Faction:".Length..], out var team) && team != null)
                name = team.DisplayName;
            if (!faction)
                name = ItemName(target["Item:".Length..], name);
            return CharacterSheetText.Frame(Notice, (faction ? "Faction" : "Item") + (title ? "Title" : "Body"), ("target", name)) ?? source;
        }

        internal static string Narrative(string original, string field)
        {
            if (field == nameof(Quest.Accomplishment))
                return ClassicInterfaceText.Find(Story, original) ?? original;
            if (field != nameof(Quest.Hagiograph) || original == null || !original.StartsWith(MuralStart, StringComparison.Ordinal)
                || !original.EndsWith(MuralEnd, StringComparison.Ordinal) || ClassicInterfaceText.Find(Story, "Mural") is not string frame)
                return original;
            string date = original[MuralStart.Length..^MuralEnd.Length];
            int split = date.IndexOf(" of ", StringComparison.Ordinal);
            if (split < 0)
                return original;
            string day = DayNumber(date[..split]);
            if (day == null)
                return original;
            string month = date[(split + " of ".Length)..];
            return frame.Replace("=day=", day).Replace("=month=", ClassicInterfaceText.Compact("Calendar Month", month));
        }

        internal static string DayNumber(string day)
        {
            if (day is "Ides" or "月中节" or "望日")
                return "15";
            var digits = Day.Match(day);
            return digits.Success ? digits.Groups[1].Value : null;
        }
    }

    [HarmonyPatch]
    internal static class PaxLimbStoryPatch
    {
        private const string Cure = "QudL10n.LOC-001129";
        private const string Infection = "QudL10n.LOC-001676";
        private const string Terrain = "While traveling around ";
        private const string CurePopup = "The infected crust of skin on your ";
        private const string CureJournal = "To the dismay of fungi everywhere, you cured the Pax Klanq infection on your ";
        private const string InfectionPopup = "You've contracted ";
        private const string InfectionJournal = "You contracted ";
        private const string InfectionMural = "In a show of unprecedented solidarity with fungi, =name= deigned to contract ";

        private static string FinishLine(string prefix, string limbName, string suffix, BodyPart limb)
            => (ClassicInterfaceText.Find(Cure, prefix == CurePopup ? "Popup" : "Text") is string frame
                ? frame.StartReplace().SetArgument("limb", limb, Silent: true).ToString() : null)
                ?? string.Concat(prefix, limbName, suffix);

        private static string Story(string[] parts, BodyPart limb, string scope, string output)
        {
            if (ClassicInterfaceText.Find(scope, output) is not string frame)
                return string.Concat(parts);
            var text = frame.StartReplace().SetArgument("limb", limb, Silent: true)
                .SetArgument("historyName", "=name=", Silent: true);
            switch (scope, output, parts.Length)
            {
                case (Cure, "Mural", 9) when parts[0] == "Bless the ":
                    text.SetArgument("day", SpreadPaxText.DayNumber(parts[1]) ?? parts[1], Silent: true)
                        .SetArgument("month", ClassicInterfaceText.Compact("Calendar Month", parts[3]), Silent: true);
                    break;
                case (Cure, "Gospel", 13) when parts[0] == Terrain && parts[4] == " <spice.elements.":
                    text.SetArgument("terrain", CombatNoticeText.Reference(parts[1]), Silent: true)
                        .SetArgument("domain", parts[5], Silent: true);
                    break;
                case (Infection, "Popup", 5) when parts[0] == InfectionPopup:
                case (Infection, "Text", 7) when parts[0] == InfectionJournal:
                case (Infection, "Mural", 7) when parts[0] == InfectionMural:
                    text.SetArgument("infectionName", NativeParameterReplacers.StripRoundMarks(parts[1]), Silent: true);
                    break;
                case (Infection, "Gospel", 13) when parts[0] == Terrain && parts[2] == ", =name= discovered ":
                    text.SetArgument("terrain", CombatNoticeText.Reference(parts[1]), Silent: true)
                        .SetArgument("landmark", NativeParameterReplacers.StripRoundMarks(parts[3]), Silent: true)
                        .SetArgument("infectionName", NativeParameterReplacers.StripRoundMarks(parts[7]), Silent: true);
                    break;
                default:
                    return string.Concat(parts);
            }
            return text.ToString();
        }

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(SpreadPax), nameof(SpreadPax.Finish));
            yield return AccessTools.DeclaredMethod(typeof(PaxInfectLimb), nameof(PaxInfectLimb.InfectLimb),
                new[] { typeof(GameObject), typeof(BodyPart), typeof(string), typeof(List<BodyPart>) });
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            bool cure = original.DeclaringType == typeof(SpreadPax);
            var strings = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var triple = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat),
                new[] { typeof(string), typeof(string), typeof(string) });
            var popup = AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.Show));
            var journal = AccessTools.DeclaredMethod(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment));
            int dialog = code.FindIndex(op => op.Calls(popup));
            int record = code.FindIndex(op => op.Calls(journal));
            if (dialog < 0 || record < 0 || (dialog < record) != cure)
                return code;

            int limbLocal = -1;
            if (cure)
            {
                var ordinal = AccessTools.DeclaredMethod(typeof(BodyPart), nameof(BodyPart.GetOrdinalName));
                int read = code.FindIndex(op => op.Calls(ordinal));
                if (read <= 0 || !code[read - 1].IsLdloc())
                    return code;
                limbLocal = code[read - 1].LocalIndex();
                if (original.GetMethodBody().LocalVariables[limbLocal].LocalType != typeof(BodyPart))
                    return code;
            }
            var sites = cure
                ? new[] { (CurePopup, "Popup", triple), (CureJournal, "Text", triple), ("Bless the ", "Mural", strings), (Terrain, "Gospel", strings) }
                : new[] { (InfectionJournal, "Text", strings), (InfectionMural, "Mural", strings), (Terrain, "Gospel", strings), (InfectionPopup, "Popup", strings) };
            var edits = new List<(int Join, string Output, bool IsTriple)>();
            foreach (var (anchor, output, concat) in sites)
            {
                int start = code.FindIndex(op => op.LoadsConstant(anchor));
                int exit = output == "Popup" ? dialog : record;
                int index = start < 0 || start >= exit ? -1 : code.FindIndex(start + 1, exit - start - 1, op => op.Calls(concat));
                if (index < 0 || !PlaceNameGenerationPatch.Unlabelled(code[index]))
                    return code;
                edits.Add((index, output, concat == triple));
            }
            foreach (var (index, output, isTriple) in edits.OrderByDescending(item => item.Join))
            {
                code[index].operand = AccessTools.DeclaredMethod(typeof(PaxLimbStoryPatch), isTriple ? nameof(FinishLine) : nameof(Story));
                code.Insert(index, cure ? CodeInstruction.LoadLocal(limbLocal) : CodeInstruction.LoadArgument(1));
                if (!isTriple)
                    code.InsertRange(index + 1, new[] { new CodeInstruction(OpCodes.Ldstr, cure ? Cure : Infection), new CodeInstruction(OpCodes.Ldstr, output) });
            }
            return code;
        }
    }

    [HasVariableReplacer(Lang = "zh")]
    public static class QuestNarrativeReplacers
    {
        [VariableReplacer(new[] { "reviewZhQuestElement" })]
        public static string Element(VariableContext context, SpiceContext spice)
        {
            string pool = context.GetParameter(0);
            // A new player history exposes "elements" but may not have the legacy "@elements" list.
            if (spice.Entity?.GetList("@elements").Count > 0)
                return SpiceContextDelegates.ToString(context, spice, "nativeTemplateReview.elements.entity@elements[random]." + pool + ".!random");
            return Strings._S("QudL10n.QuestJournal.Narrative Element Fallback", pool);
        }
    }

    [HarmonyPatch(typeof(XRLGame), nameof(XRLGame.FinishQuest), new[] { typeof(Quest) })]
    internal static class QuestNarrativePatch
    {
        private static string Narrative(string original, Quest quest, string field)
            => !QuestText.IsChinese || quest.ID == null ? original : quest.SystemType == typeof(SpreadPax)
                ? SpreadPaxText.Narrative(original, field)
                : ClassicInterfaceText.Find("QudNativeReview Quest " + field + " " + quest.ID, original) ?? original;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var fields = new[] { AccessTools.Field(typeof(Quest), nameof(Quest.Accomplishment)),
                AccessTools.Field(typeof(Quest), nameof(Quest.Hagiograph)), AccessTools.Field(typeof(Quest), nameof(Quest.Gospel)) };
            var journal = AccessTools.Method(typeof(Qud.API.JournalAPI), nameof(Qud.API.JournalAPI.AddAccomplishment));
            int first = code.FindIndex(op => op.LoadsField(fields[0]));
            int last = code.FindLastIndex(op => op.Calls(journal));
            if (first < 0 || last <= first)
                return code;
            var reads = Enumerable.Range(first, last - first).Where(i => fields.Any(field => code[i].LoadsField(field))
                && !(code[i + 1].operand is MethodInfo method && method.Name == "IsNullOrEmpty")).ToArray();
            if (reads.Length != 6)
                return code;
            foreach (int i in reads.Reverse())
                code.InsertRange(i + 1, new[] {
                    new CodeInstruction(OpCodes.Ldarg_1), new CodeInstruction(OpCodes.Ldstr, ((FieldInfo)code[i].operand).Name),
                    CodeInstruction.Call(typeof(QuestNarrativePatch), nameof(Narrative)),
                });
            return code;
        }
    }

    [HarmonyPatch(typeof(XRLGame), nameof(XRLGame.FinishQuestStep),
        new[] { typeof(Quest), typeof(string), typeof(int), typeof(bool), typeof(string) })]
    internal static class QuestStepErrorDisplayPatch
    {
        private static string Present(string[] pieces)
            => QuestText.IsChinese && Strings.TryGetString("QudL10n.RightPanelLog.LOC-000416", "Failed", out string template)
                ? template.StartReplace().SetArgument("quest", pieces[1]).SetArgument("step", pieces[3])
                    .SetArgument("exception", pieces[5]).ToString()
                : string.Concat(pieces);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var log = AccessTools.Method(typeof(MessageQueue), nameof(MessageQueue.AddPlayerMessage),
                new[] { typeof(string), typeof(char), typeof(bool) });
            int start = code.FindIndex(op => op.LoadsConstant("GameMain quest step error"));
            if (start >= 4 && code[start - 4].LoadsConstant(6) && code[start - 3].opcode == OpCodes.Newarr)
            {
                int end = code.FindIndex(start + 1, op => op.Calls(concat));
                if (end > start && end + 3 < code.Count && code[end + 3].Calls(log)
                    && code[start + 1].LoadsConstant("Error finishing quest step "))
                    code[end].operand = AccessTools.DeclaredMethod(typeof(QuestStepErrorDisplayPatch), nameof(Present));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(Popup), nameof(Popup.DisplayLoadError))]
    internal static class LoadErrorDialogPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            int question = code.FindIndex(op => op.LoadsConstant("Popup DisplayLoadError DoYouWantToExamineErrors"));
            int prompt = question < 0 ? -1 : code.FindIndex(question + 1, op => op.operand is MethodInfo method
                && method.DeclaringType == typeof(Popup) && method.Name == nameof(Popup.ShowYesNoCancel));
            int text = prompt < 0 ? -1 : code.FindLastIndex(prompt - 1,
                op => op.Calls(AccessTools.Method(typeof(object), nameof(object.ToString))));
            if (text > question && PlaceNameGenerationPatch.Unlabelled(code[text + 1]))
                code.Insert(text + 1, CodeInstruction.Call(typeof(NativeParameterReplacers), nameof(NativeParameterReplacers.MarkCombinedNotice)));
            return code;
        }
    }

    [HarmonyPatch]
    internal static class AscensionDisplayPatch
    {
        private const string Story = "QudL10n.QuestJournal.Ascension";
        private const string Wait = "Do you want to wait until the ascent is done?";
        private const string QuietWait = "The control pit dissolves to silence.\n\n" + Wait;
        private const string CableConfirmation = "QudL10n.RightPanelLog.AscensionCableConfirmation";
        private const string Ascend = "Are you sure you want to ascend the Spindle? You know of no means to descend again.\n\nType 'ASCEND' to confirm.";
        private const string Descend = "Are you sure you want to return to Qud? \n\nType 'RETURN' to confirm.";
        private const string LeftParty = " left your party.";

        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (var eventType in new[] { typeof(AfterConversationEvent), typeof(GenericQueryEvent), typeof(EndTurnEvent),
                typeof(EnteringZoneEvent), typeof(BeforePilotChangeEvent) })
                yield return AccessTools.DeclaredMethod(typeof(AscensionSystem), nameof(AscensionSystem.HandleEvent), new[] { eventType });
            yield return AccessTools.DeclaredMethod(typeof(AscensionSystem), nameof(AscensionSystem.BarathrumStartConversation));
            yield return AccessTools.DeclaredMethod(typeof(AscensionCable), nameof(AscensionCable.TryAscend));
            yield return AccessTools.DeclaredMethod(typeof(AscensionCable), nameof(AscensionCable.TryDescend));
        }

        private static string Prompt(string original)
        {
            if (!QuestText.IsChinese)
                return original;
            if (original == QuietWait)
            {
                string question = ClassicInterfaceText.Find(Story, Wait);
                return question == null ? original : CharacterSheetText.Frame(Story, original, ("wait", question)) ?? original;
            }
            return original switch {
                Ascend => ClassicInterfaceText.Find(CableConfirmation, "ASCEND") ?? original,
                Descend => ClassicInterfaceText.Find(CableConfirmation, "RETURN") ?? original,
                _ => ClassicInterfaceText.Find(Story, original) ?? original,
            };
        }

        private static string PartyNotice(string original, GameObject actor)
            => QuestText.IsChinese ? CharacterSheetText.Frame("QudL10n.RightPanelLog.LOC-001543", "Left",
                ("actor", CombatNoticeText.Actor(actor))) ?? original : original;

        private static string CableFailure(string prefix, string name, string suffix, AscensionCable cable)
        {
            if (!QuestText.IsChinese)
                return string.Concat(prefix, name, suffix);
            string scope = prefix switch {
                "You don't have the capacity to ascend " => "QudL10n.RightPanelLog.LOC-003400",
                "You can't safely ascend " => "QudL10n.RightPanelLog.LOC-003401",
                "You don't have the capacity to descend " => "QudL10n.RightPanelLog.LOC-003407",
                "You can't safely descend " => "QudL10n.RightPanelLog.LOC-003408",
                _ => null,
            };
            if (scope != null)
            {
                string cableName = NativeParameterReplacers.StripRoundMarks(cable.ParentObject.GetDisplayName(
                    Stripped: true, Visible: true, WithoutTitles: true, Short: true, IncludeImplantPrefix: true));
                string display = CharacterSheetText.Frame(scope, prefix + "=objectName1=" + suffix, ("cable", cableName));
                if (display != null)
                    return display;
            }
            return string.Concat(prefix, name, suffix);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = new List<CodeInstruction>(instructions);
            var host = typeof(AscensionDisplayPatch);
            bool cable = original.DeclaringType == typeof(AscensionCable);
            bool party = original.Name == nameof(AscensionSystem.BarathrumStartConversation);
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), cable
                ? new[] { typeof(string), typeof(string), typeof(string) } : new[] { typeof(string), typeof(string) });
            for (int i = 0; i < code.Count; i++)
            {
                var op = code[i];
                if (cable && i > 0 && op.Calls(concat) && (code[i - 1].LoadsConstant(".") || code[i - 1].LoadsConstant(" right now.")))
                {
                    var instance = new CodeInstruction(OpCodes.Ldarg_0);
                    instance.labels.AddRange(op.labels);
                    op.labels.Clear();
                    yield return instance;
                    op.operand = AccessTools.Method(host, nameof(CableFailure));
                }
                yield return op;
                if (party && i > 0 && op.Calls(concat) && code[i - 1].LoadsConstant(LeftParty))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_1);
                    yield return CodeInstruction.Call(host, nameof(PartyNotice));
                }
                else if (op.opcode == OpCodes.Ldstr && op.operand is string value && value is Wait or QuietWait or Ascend or Descend
                    or "Barathrum is not in the golem. Ascend anyway?" or "You can't leave the golem while it is ascending."
                    or "You can't pilot the golem while it is ascending.")
                    yield return CodeInstruction.Call(host, nameof(Prompt));
            }
        }
    }

    [HarmonyPatch(typeof(Quest), nameof(Quest.DisplayName), MethodType.Getter)]
    internal static class QuestTitlePatch
    {
        private static void Postfix(Quest __instance, ref string __result)
        {
            if (!QuestText.IsChinese || __instance.Name == null || __result != "{{W|" + __instance.Name + "}}")
                return;
            string name = QuestText.Title(__instance, __instance.Name);
            if (name != __instance.Name)
                __result = "{{W|" + name + "}}";
        }
    }

    [HarmonyPatch(typeof(QuestReplacers), nameof(QuestReplacers.StepName),
        new Type[] { typeof(VariableContext), typeof(QuestStep) })]
    internal static class QuestStepNamePatch
    {
        private static void Postfix(VariableContext Context, QuestStep Step, ref string __result)
        {
            var aliases = Context.Invocation.Aliases;
            if (QuestText.IsChinese && aliases != null && aliases.TryGetValue(QuestText.QuestAlias, out int index)
                && Context.Invocation.Arguments[index] is Quest quest)
                __result = QuestText.StepName(quest, Step, __result);
        }
    }

    [HarmonyPatch]
    internal static class QuestNoticePatch
    {
        private static readonly Dictionary<string, (string Anchor, string Key, bool HasStep)> Rules =
            new Dictionary<string, (string, string, bool)>
            {
                [nameof(Quest.ShowStartPopup)] = ("You have received a new quest, ", "Start", false),
                [nameof(Quest.ShowFailPopup)] = ("You have failed the quest ", "Fail", false),
                [nameof(Quest.ShowFailStepPopup)] = ("You have failed the step, {{R|", "FailStep", true),
                [nameof(Quest.ShowFinishPopup)] = ("You have completed the quest ", "Finish", false),
                [nameof(Quest.ShowFinishStepPopup)] = ("You have finished the step, {{G|", "FinishStep", true),
            };

        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (var rule in Rules)
                yield return AccessTools.Method(typeof(Quest), rule.Key,
                    rule.Value.HasStep ? new[] { typeof(QuestStep) } : Type.EmptyTypes);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var rule = Rules[original.Name];
            var code = new List<CodeInstruction>(instructions);
            int anchor = Unique(code, 0, code.Count, i => Literal(i, rule.Anchor), original);
            bool stepCompleted = original.Name == nameof(Quest.ShowFinishStepPopup);
            int popup = stepCompleted ? PatchReward(code, original)
                : Unique(code, anchor + 1, code.Count, i => Calls(i, typeof(Popup), nameof(Popup.Show)), original);
            int text = Unique(code, anchor + 1, popup, i => Calls(i, typeof(string), nameof(string.Concat)), original);
            code.InsertRange(text + 1, new[]
            {
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(rule.HasStep ? OpCodes.Ldarg_1 : OpCodes.Ldnull),
                new CodeInstruction(OpCodes.Ldstr, rule.Key),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(QuestText), nameof(QuestText.Notice)))
            });
            return code;
        }

        private static int PatchReward(List<CodeInstruction> code, MethodBase original)
        {
            int xpAnchor = Unique(code, 0, code.Count, i => Literal(i, "\nYou gain {{C|"), original);
            int log = Unique(code, xpAnchor + 1, code.Count,
                i => Calls(i, typeof(MessageQueue), nameof(MessageQueue.AddPlayerMessage)), original);
            int rewardPopup = Unique(code, xpAnchor + 1, log,
                i => Calls(i, typeof(Popup), nameof(Popup.ShowBlock)), original);
            Unique(code, log + 1, code.Count, i => Calls(i, typeof(Popup), nameof(Popup.ShowBlock)), original);
            int combined = Unique(code, xpAnchor + 1, rewardPopup, i => Calls(i, typeof(string), nameof(string.Concat)), original);
            if (xpAnchor == 0 || !code[xpAnchor - 1].IsLdloc())
                throw new InvalidOperationException("QudZh: quest reward no longer uses the shared notice local.");

            // Rewrite the reward popup argument before the original call. The log still receives only the notice.
            var notice = code[xpAnchor - 1];
            code.InsertRange(combined + 1, new[]
            {
                new CodeInstruction(notice.opcode, notice.operand),
                new CodeInstruction(OpCodes.Ldarg_1),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(QuestText), nameof(QuestText.Reward)))
            });
            return xpAnchor;
        }

        private static bool Literal(CodeInstruction instruction, string value)
            => instruction.opcode == OpCodes.Ldstr && Equals(instruction.operand, value);

        private static bool Calls(CodeInstruction instruction, Type owner, string name)
            => instruction.opcode == OpCodes.Call && instruction.operand is MethodInfo call
                && call.DeclaringType == owner && call.Name == name;

        private static int Unique(List<CodeInstruction> code, int start, int end,
            Func<CodeInstruction, bool> predicate, MethodBase original)
        {
            int found = -1;
            for (int i = start; i < end; i++)
            {
                if (!predicate(code[i]))
                    continue;
                if (found != -1)
                    throw new InvalidOperationException("QudZh: ambiguous quest notice display path: " + original.Name);
                found = i;
            }
            if (found == -1)
                throw new InvalidOperationException("QudZh: unrecognized quest notice display path: " + original.Name);
            return found;
        }
    }

    [HarmonyPatch(typeof(QuestLog), nameof(QuestLog.GetLinesForQuest))]
    internal static class QuestLogPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            var set = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument),
                new Type[] { typeof(string), typeof(object), typeof(bool) });
            var text = AccessTools.Field(typeof(QuestStep), nameof(QuestStep.Text));
            int argument = -1;
            int body = -1;
            for (int i = 1; i < code.Count; i++)
            {
                if (i >= 3 && code[i].Calls(set) && code[i - 3].opcode == OpCodes.Ldstr
                    && Equals(code[i - 3].operand, "step") && code[i - 2].IsLdloc()
                    && code[i - 1].opcode == OpCodes.Ldc_I4_0)
                {
                    if (argument != -1)
                        throw new InvalidOperationException("QudZh: ambiguous QuestLog step argument.");
                    argument = i;
                }
                if (code[i].LoadsField(text) && code[i - 1].IsLdloc())
                {
                    if (body != -1)
                        throw new InvalidOperationException("QudZh: ambiguous QuestLog step body.");
                    body = i;
                }
            }
            if (argument == -1 || body <= argument)
                throw new InvalidOperationException("QudZh: QuestLog display sites do not match the supported game version.");

            // Insert after established calls/loads, preserving the original instructions and their labels.
            code.InsertRange(body + 1, new[]
            {
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(code[body - 1].opcode, code[body - 1].operand),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(QuestText), nameof(QuestText.StepBody)))
            });
            code.InsertRange(argument + 1, new[]
            {
                new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(QuestText), nameof(QuestText.CarryQuest)))
            });
            return code;
        }
    }

    [HarmonyPatch]
    internal static class QuestGiverLocationDisplayPatch
    {
        private static readonly MethodInfo Pins = AccessTools.DeclaredMethod(typeof(QuestsStatusScreen), nameof(QuestsStatusScreen.UpdateViewFromData));

        private static IEnumerable<MethodBase> TargetMethods() => new[]
        {
            Pins, AccessTools.DeclaredMethod(typeof(QuestsLine), nameof(QuestsLine.setData)),
        };

        internal static string Location(Quest quest)
        {
            string name = quest.QuestGiverLocationName;
            if (!QuestText.IsChinese || string.IsNullOrEmpty(name))
                return name;
            var custom = The.Game?.BooleanGameState;
            if (quest.QuestGiverLocationZoneID is string zone && custom != null
                && custom.TryGetValue("ZoneNamedByPlayer_" + zone, out bool named) && named)
                return name;
            string display = PlaceText.PresentDecorated(name);
            return NativeParameterReplacers.StripRoundMarks(display == "Bey Lah"
                ? Strings._S("BeyLah RegionName", display) : display);
        }

        internal static string Giver(Quest quest)
        {
            string original = quest.QuestGiverName;
            if (!QuestText.IsChinese || string.IsNullOrEmpty(original))
                return original;
            int delimiter = original.StartsWith("{{", StringComparison.Ordinal) && original.EndsWith("}}", StringComparison.Ordinal)
                ? original.IndexOf('|') : -1;
            string name = delimiter >= 3 ? original[(delimiter + 1)..^2] : original;
            string blueprint = (quest.ID, name) switch
            {
                ("A Call to Arms" or "Decoding the Signal" or "Grave Thoughts" or "The Assessment" or "The Earl of Omonporch", "Otho") => "Otho",
                ("A Canticle for Barathrum" or "Fetch Argyve Another Knickknack" or "Fetch Argyve a Knickknack" or "Weirdwire Conduit... Eureka!", "Argyve") => "Argyve",
                ("Pax Klanq, I Presume?" or "The Golem" or "Tomb of the Eaters" or "We Are Starfreight", "Barathrum") => "Barathrum",
                ("Landing Pads" or "Return to the Hydropon", "Thah") => "Thah",
                ("A Call to Arms", "communications panel") => "GritGateMainframeRoomCommPanel",
                ("More Than a Willing Spirit", "communications panel") => "GritGateCommPanel",
                ("Find Eskhind", "Hindriarch Keh") => "Keh",
                ("Fraying Favorites", "Agyra") => "Agyra",
                ("If, Then, Else", "Dyvvrach") => "Dyvvrach",
                ("Kith and Kin", "Eskhind") => "Eskhind",
                ("O Glorious Shekhinah!", "watervine farmer and Mechanimist convert") => "VillageZeroConvert",
                ("Petals on the Wind", "Lulihart") => "Lulihart",
                ("Raising Indrix", "Indrix") => "Warden Indrix",
                ("The Buried Watchers", "Zothom") => "Zothom",
                ("What's Eating the Watervine?", "Mehmet") => "Mehmet",
                _ => quest.SystemType == typeof(SpreadPax) && name == "Pax Klanq" ? "BasePaxKlanq" : null,
            };
            if (blueprint == null)
                return original;
            string display = QuestText.BlueprintName(blueprint, name);
            if (display == name)
                return original;
            return delimiter < 3 ? display : original[..(delimiter + 1)] + display + "}}";
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var field = AccessTools.DeclaredField(typeof(Quest), nameof(Quest.QuestGiverLocationName));
            var title = AccessTools.DeclaredField(typeof(MapScrollerController.MapPinData), nameof(MapScrollerController.MapPinData.title));
            var sites = Enumerable.Range(0, Math.Max(0, code.Count - 3)).Where(i => code[i].LoadsField(field) && (original == Pins
                ? code[i + 1].LoadsConstant("}}") && code[i + 3].StoresField(title)
                : code[i + 1].opcode == OpCodes.Dup)).ToArray();
            if (sites.Length == 1)
            {
                code[sites[0]].opcode = OpCodes.Call;
                code[sites[0]].operand = AccessTools.DeclaredMethod(typeof(QuestGiverLocationDisplayPatch), nameof(Location));
            }
            if (original != Pins)
            {
                var giver = AccessTools.DeclaredField(typeof(Quest), nameof(Quest.QuestGiverName));
                int site = code.FindIndex(op => op.LoadsField(giver));
                if (site >= 0 && code[site + 1].opcode == OpCodes.Dup)
                {
                    code[site].opcode = OpCodes.Call;
                    code[site].operand = AccessTools.DeclaredMethod(typeof(QuestGiverLocationDisplayPatch), nameof(Giver));
                }
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(ReclamationSystem), nameof(ReclamationSystem.HandleEvent), new[] { typeof(EnteringZoneEvent) })]
    internal static class ReclamationLeavingPatch
    {
        internal static DialogResult Prompt(string source, string sound, bool escape, DialogResult result, Action<DialogResult> callback)
        {
            if (QuestText.IsChinese && !string.IsNullOrEmpty(source))
            {
                string key = string.Join("\n", source.Trim().Split('\n').Select(line => line.Trim()));
                if (ScopedStringLoadPatch.TryGet(QuestText.ReclamationScope, key, out string translated))
                    source = translated;
            }
            return Popup.ShowYesNo(source, sound, escape, result, callback);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var popup = AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowYesNo));
            int key = code.FindIndex(op => op.LoadsConstant("MessageLeaving"));
            int sink = code.FindIndex(op => op.Calls(popup));
            if (key >= 0 && sink > key && code.Count(op => op.Calls(popup)) == 1)
                code[sink].operand = AccessTools.DeclaredMethod(typeof(ReclamationLeavingPatch), nameof(Prompt));
            return code;
        }
    }

    [HarmonyPatch(typeof(FindASpecificItemDynamicQuestTemplate), nameof(FindASpecificItemDynamicQuestTemplate.init))]
    internal static class QuestDeliveryItemNamePatch
    {
        internal static string BaseName(Render render) => QuestText.BlueprintName(render.ParentObject?.Blueprint, render.DisplayName);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var display = AccessTools.DeclaredField(typeof(Render), nameof(Render.DisplayName));
            var mutation = AccessTools.DeclaredMethod(typeof(DynamicQuestContext), nameof(DynamicQuestContext.getQuestItemNameMutation));
            int index = code.FindIndex(op => op.Calls(mutation));
            if (index > 0 && code[index - 1].LoadsField(display))
            {
                code[index - 1].opcode = OpCodes.Call;
                code[index - 1].operand = AccessTools.DeclaredMethod(typeof(QuestDeliveryItemNamePatch), nameof(BaseName));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(DynamicQuestRewardElement_ChoiceFromPopulation), nameof(DynamicQuestRewardElement_ChoiceFromPopulation.award))]
    internal static class QuestRewardDisplayPatch
    {
        internal static string ItemName(GameObject item) => QuestText.BlueprintName(item.Blueprint, item.DisplayNameOnlyDirect);

        internal static ReplaceBuilder Group(string context, string source)
            => QuestText.IsChinese && ScopedStringLoadPatch.TryGet("QudL10n.QuestJournal.RewardChoice", "Group", out string template)
                ? template.StartReplace() : Strings._T(context, source);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var name = AccessTools.PropertyGetter(typeof(GameObject), nameof(GameObject.DisplayNameOnlyDirect));
            var frame = AccessTools.DeclaredMethod(typeof(Strings), nameof(Strings._T), new[] { typeof(string), typeof(string) });
            int item = code.FindIndex(op => op.Calls(name));
            int group = code.FindIndex(op => op.LoadsConstant("DynamicQuest entry list"));
            if (item >= 0 && group > item && group + 2 < code.Count
                && code[group + 1].LoadsConstant("=entries.commaList=") && code[group + 2].Calls(frame))
            {
                code[item].opcode = OpCodes.Call;
                code[item].operand = AccessTools.DeclaredMethod(typeof(QuestRewardDisplayPatch), nameof(ItemName));
                code[group + 2].operand = AccessTools.DeclaredMethod(typeof(QuestRewardDisplayPatch), nameof(Group));
            }
            return code;
        }
    }
}
