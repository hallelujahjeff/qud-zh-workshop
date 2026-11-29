namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Runtime.CompilerServices;
    using System.Text.RegularExpressions;
    using ConsoleLib.Console;
    using HarmonyLib;
    using HistoryKit;
    using Overlay.MapEditor;
    using Qud.UI;
    using RedShadow.CommonDialogs;
    using XRL;
    using XRL.Core;
    using XRL.Help;
    using XRL.Language;
    using XRL.Messages;
    using XRL.UI;
    using XRL.Wish;
    using XRL.World;
    using XRL.World.Anatomy;
    using XRL.World.Biomes;
    using XRL.World.Capabilities;
    using XRL.World.Parts;
    using XRL.World.Quests;
    using XRL.World.Quests.GolemQuest;
    using XRL.World.Text;
    using XRL.World.Text.Delegates;
    using XRL.World.ZoneBuilders;
    using Calendar = XRL.World.Calendar;
    using EndGame = XRL.World.Conversations.Parts.EndGame;

    internal static class ClassicInterfaceText
    {
        internal static string Find(string scope, string key)
            => QuestText.IsChinese && key != null && Strings.TryGetString(scope, key, out string text)
                && !string.IsNullOrEmpty(text) ? text : null;

        // Console fields share columns with the next value or key legend.
        internal static string Compact(string scope, string key)
            => Find(scope, key) is string text ? NativeParameterReplacers.StripRoundMarks(text) : key;
    }

    internal static class WorkshopUploaderText
    {
        internal const string Scope = "QudL10n.DebugTools.WorkshopUploader";

        internal static string Literal(string source)
            => QuestText.IsChinese && source != null && ScopedStringLoadPatch.TryGet(Scope, source, out string translated)
                ? translated : source;

        internal static string Frame(string key, string argument, string value, string fallback)
            => QuestText.IsChinese && ScopedStringLoadPatch.TryGet(Scope, key, out string template)
                ? template.StartReplace().SetArgument(argument, value, Silent: true).ToString() : fallback;
    }

    [HarmonyPatch(typeof(SteamWorkshopUploaderView), nameof(SteamWorkshopUploaderView.SetModInfo))]
    internal static class WorkshopManagingLabelPatch
    {
        internal static string Label(string prefix, string id)
            => WorkshopUploaderText.Frame("Managing", "mod", id ?? "", string.Concat(prefix, id));

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            int label = code.FindIndex(op => op.LoadsConstant("Managing - "));
            if (label >= 0 && label + 3 < code.Count && code[label + 3].Calls(concat))
                code[label + 3].operand = AccessTools.DeclaredMethod(typeof(WorkshopManagingLabelPatch), nameof(Label));
            return code;
        }
    }

    [HarmonyPatch(typeof(SteamWorkshopUploaderView), nameof(SteamWorkshopUploaderView.Popup))]
    internal static class WorkshopUploaderPopupPatch
    {
        private const string Published = "Item creation successful! Published Item ID: ";
        private const string Unknown = "Unknown result: ";

        private static void Prefix(ref string text)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(text))
                return;
            if (text.StartsWith(Published, StringComparison.Ordinal) && text.Length > Published.Length)
                text = WorkshopUploaderText.Frame("Published", "id", text[Published.Length..], text);
            else if (text.StartsWith(Unknown, StringComparison.Ordinal) && text.Length > Unknown.Length)
                text = WorkshopUploaderText.Frame("UnknownResult", "result", text[Unknown.Length..], text);
            else
                text = WorkshopUploaderText.Literal(text);
        }
    }

    [HarmonyPatch]
    internal static class WorkshopUploaderProgressPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(SteamWorkshopUploaderView), nameof(SteamWorkshopUploaderView.ShowProgress));
            yield return AccessTools.DeclaredMethod(typeof(SteamWorkshopUploaderView), nameof(SteamWorkshopUploaderView.SetProgress));
        }

        private static void Prefix(ref string Text) => Text = WorkshopUploaderText.Literal(Text);
    }

    [HarmonyPatch(typeof(SteamWorkshopUploaderView), nameof(SteamWorkshopUploaderView.OnCommand))]
    internal static class WorkshopImagePickerTitlePatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            int title = code.FindIndex(op => op.LoadsConstant("Select Workshop Image"));
            if (title >= 0 && code.Skip(title + 1).Take(14)
                .Any(op => op.operand is MethodInfo method && method.Name == "OpenFilePanelAsync"))
                code.Insert(title + 1, CodeInstruction.Call(typeof(WorkshopUploaderText), nameof(WorkshopUploaderText.Literal)));
            return code;
        }
    }

    [HarmonyPatch(typeof(Wishing), nameof(Wishing.HandleWish))]
    internal static class WishDispatchDisplayPatch
    {
        private const string Scope = "QudL10n.DebugTools.WishDispatch";
        private const string OptionScope = Scope + ".OptionTest";
        private const string Report = "QudL10n.RightPanelLog.Wish.Report";
        private static readonly HashSet<string> Labels = new(StringComparer.Ordinal)
        {
            "<Quest Debug>", "(newline)", "charset", "Test1", "Test2", "Test3", "Not found.",
            "Are you sure you want to RESET ALL YOUR ACHIEVEMENTS?", "You died.",
            "You were immolated by a dawnglider.", "You were lased to death by a crypt sitter.",
        };

        private static bool TryFind(string scope, string key, out string text)
        {
            text = null;
            return QuestText.IsChinese && ScopedStringLoadPatch.TryGet(scope, key, out text);
        }

        private static string Literal(string source) => TryFind(Scope, source, out string text) ? text : source;
        private static string Option(string source) => TryFind(OptionScope, source, out string text) ? text : source;
        private static string QuestName(Quest quest) => QuestText.Title(quest, quest.Name);

        private static string[] Actions(string[] options)
        {
            for (int i = 0; i < options.Length; i++)
                options[i] = Literal(options[i]);
            return options;
        }

        private static string QuestCaption(string prefix, Quest quest)
            => TryFind(Scope, prefix == "Debug: " ? "QuestDebug" : "QuestSteps", out string template)
                ? template.StartReplace().SetArgument("quest", NativeParameterReplacers.StripRoundMarks(QuestName(quest)), Silent: true).ToString()
                : prefix + quest.Name;

        private static string StepCaption(string prefix, string details)
            => TryFind(Scope, "QuestStep", out string template)
                ? template.StartReplace().SetArgument("step", NativeParameterReplacers.StripRoundMarks(details ?? ""), Silent: true).ToString()
                : prefix + details;

        private static string StepDetails(QuestStep step)
            => TryFind(Report, "QuestStep", out string template)
                ? template.StartReplace().SetArgument("id", step.ID ?? "", Silent: true)
                    .SetArgument("name", step.Name ?? "", Silent: true).SetArgument("text", step.Text ?? "", Silent: true)
                    .SetArgument("xp", step.XP, Silent: true).SetArgument("done", step.Finished ? "是" : "否", Silent: true).ToString()
                : step.ToString();

        private static string QuestDetails(Quest quest)
        {
            if (!TryFind(Report, "Quest", out string template))
                return quest.ToString();
            var text = new System.Text.StringBuilder(template.StartReplace()
                .SetArgument("id", quest.ID ?? "", Silent: true).SetArgument("name", quest.Name ?? "", Silent: true)
                .SetArgument("accomplishment", quest.Accomplishment ?? "", Silent: true)
                .SetArgument("achievement", quest.Achievement ?? "", Silent: true)
                .SetArgument("bonus", quest.BonusAtLevel ?? "", Silent: true).SetArgument("hagiograph", quest.Hagiograph ?? "", Silent: true)
                .SetArgument("category", quest.HagiographCategory ?? "", Silent: true).SetArgument("factions", quest.Factions ?? "", Silent: true)
                .SetArgument("reputation", quest.Reputation ?? "", Silent: true).SetArgument("level", quest.Level, Silent: true)
                .SetArgument("done", quest.Finished ? "是" : "否", Silent: true)
                .SetArgument("system", quest.SystemType?.FullName ?? "", Silent: true)
                .SetArgument("giver", quest.QuestGiverName ?? "", Silent: true)
                .SetArgument("location", quest.QuestGiverLocationName ?? "", Silent: true)
                .SetArgument("zone", quest.QuestGiverLocationZoneID ?? "", Silent: true)
                .SetArgument("reward", quest._dynamicReward?.ToString() ?? "无", Silent: true)
                .SetArgument("count", quest.StepsByID.Count, Silent: true).ToString());
            foreach (var step in quest.StepsByID)
                text.AppendLine().AppendLine().Append(step.Key).AppendLine().Append(StepDetails(step.Value));
            return text.ToString();
        }

        private static string FoundParts(string[] parts)
        {
            bool body = parts[3] == " body part ";
            return TryFind(Scope, body ? "FoundBody" : "FoundCell", out string template)
                ? template.StartReplace().SetArgument("object", parts[0], Silent: true)
                    .SetArgument(body ? "owner" : "cell", parts[2], Silent: true)
                    .SetArgument(body ? "part" : "zone", parts[4], Silent: true).ToString()
                : string.Concat(parts);
        }

        private static string FoundOwner(string item, string separator, string owner)
            => TryFind(Scope, "FoundOwner", out string template)
                ? template.StartReplace().SetArgument("object", item, Silent: true).SetArgument("owner", owner, Silent: true).ToString()
                : string.Concat(item, separator, owner);

        private static string FoundWithoutContext(string item, string suffix)
            => TryFind(Scope, "FoundWithoutContext", out string template)
                ? template.StartReplace().SetArgument("object", item, Silent: true).ToString() : item + suffix;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var name = AccessTools.Field(typeof(Quest), nameof(Quest.Name));
            WishDiagnosticFrames.Apply(code, original);
            WishReportDisplayPatch.ApplyWish(code);
            var toString = AccessTools.DeclaredMethod(typeof(object), nameof(ToString));
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var options = AccessTools.DeclaredMethod(typeof(List<string>), nameof(List<string>.ToArray));
            int questMenu = code.FindIndex(op => op.LoadsConstant("<Quest Debug>"));
            int stepMenu = code.FindIndex(op => op.LoadsConstant("Debug step "));
            int endQuest = code.FindIndex(op => op.LoadsConstant("finishallquests"));
            int optionStart = code.FindIndex(op => op.LoadsConstant("Title only - short"));
            int optionEnd = code.FindIndex(op => op.LoadsConstant("checkforpart:"));
            int foundStart = code.FindIndex(op => op.LoadsConstant("Not found."));
            int foundEnd = code.FindIndex(op => op.LoadsConstant(" found with no context"));
            if (questMenu >= 0)
            {
                int rootName = code.FindLastIndex(questMenu - 1, Math.Min(30, questMenu), op => op.LoadsField(name));
                if (rootName >= 0)
                    Replace(code[rootName], nameof(QuestName));
            }

            bool actionMenu = false;
            bool stepCaption = false;
            for (int i = 0; i < code.Count; i++)
            {
                var op = code[i];
                if (i == stepMenu)
                {
                    actionMenu = true;
                    stepCaption = true;
                }
                else if (i > questMenu && i < endQuest && (op.LoadsConstant("Debug: ") || op.LoadsConstant("Pick step from ")))
                {
                    actionMenu = op.LoadsConstant("Debug: ");
                    if (code[i + 4].LoadsField(name) && code[i + 5].Calls(concat))
                    {
                        code[i + 4].opcode = OpCodes.Nop;
                        code[i + 4].operand = null;
                        Replace(code[i + 5], nameof(QuestCaption));
                    }
                }
                else if (questMenu >= 0 && i > questMenu && i < endQuest && op.Calls(toString))
                    Replace(op, i < stepMenu ? nameof(QuestDetails) : nameof(StepDetails));
                else if (stepCaption && op.Calls(concat))
                {
                    Replace(op, nameof(StepCaption));
                    stepCaption = false;
                }
                else if (foundStart >= 0 && i > foundStart && i <= foundEnd + 1
                    && op.operand is MethodInfo method && method.DeclaringType == typeof(string) && method.Name == nameof(string.Concat)
                    && code[i + 4].operand is MethodInfo popup && popup.DeclaringType == typeof(Popup) && popup.Name == nameof(Popup.ShowFail))
                {
                    var parameters = method.GetParameters();
                    if (parameters.Length == 1 && parameters[0].ParameterType == typeof(string[]))
                        Replace(op, nameof(FoundParts));
                    else if (parameters.Length == 3 && parameters.All(p => p.ParameterType == typeof(string)))
                        Replace(op, nameof(FoundOwner));
                    else if (op.Calls(concat) && i == foundEnd + 1)
                        Replace(op, nameof(FoundWithoutContext));
                }

                yield return op;
                if (op.opcode == OpCodes.Ldstr && op.operand is string source)
                {
                    if (Labels.Contains(source))
                        yield return Call(nameof(Literal));
                    else if (optionStart >= 0 && i >= optionStart && i < optionEnd
                        && (source.StartsWith("Title", StringComparison.Ordinal) || source.StartsWith("Option ", StringComparison.Ordinal)
                            || source.StartsWith("This is a multi line intro", StringComparison.Ordinal)))
                        yield return Call(nameof(Option));
                }
                else if (actionMenu && i < endQuest && op.Calls(options))
                {
                    yield return Call(nameof(Actions));
                    actionMenu = false;
                }
            }
        }

        private static CodeInstruction Call(string method) => CodeInstruction.Call(typeof(WishDispatchDisplayPatch), method);

        private static void Replace(CodeInstruction code, string method)
        {
            code.opcode = OpCodes.Call;
            code.operand = AccessTools.DeclaredMethod(typeof(WishDispatchDisplayPatch), method);
        }
    }

    internal static class WishDiagnosticFrames
    {
        private const string Scope = "QudL10n.RightPanelLog.Wish";
        private const string Council = "QudL10n.DialogueFaction.FirstCouncil";
        private const string CouncilIntro = "The First Council of Omonporch has begun. Choose how to appease Asphodel.";

        private sealed class Rule
        {
            internal readonly int Offset;
            internal readonly int Loc;
            internal readonly string Key;
            internal readonly int Arity;
            internal readonly (string Name, int Slot)[] Arguments;

            internal Rule(int offset, int loc, string key, int arity, params (string, int)[] arguments)
                => (Offset, Loc, Key, Arity, Arguments) = (offset, loc, key, arity, arguments);
        }

        // Offsets identify original output calls. Slots identify the native string.Concat operands.
        // Arity 0 is a string array and arity 1 is an already-produced display value.
        private static readonly Rule[] Rules =
        {
            new(0x0BAE, 1298, "Statement", 1, ("value", 0)),
            new(0x0BD0, 1299, "MissingStringProperty", 3, ("key", 1)),
            new(0x0CBC, 1301, "MissingIntegerProperty", 3, ("key", 1)),
            new(0x1B7C, 1302, "Report.GateReport", 1, ("body", 0)),
            new(0x1BFF, 1303, "CellLiquid", 3, ("liquid", 1)),
            new(0x1C29, 1304, "Statement", 1, ("value", 0)),
            new(0x215B, 1314, "Report.GrammarSummary", 1, ("body", 0)),
            new(0x21B0, 1315, "Report.GrammarSummary", 1, ("body", 0)),
            new(0x2231, 1316, "Report.GrammarSummary", 1, ("body", 0)),
            new(0x26B4, 1321, "Report.ZoneName", 0, ("displayName", 1), ("baseDisplayName", 3),
                ("referenceDisplayName", 5), ("context", 7), ("proper", 9), ("definite", 11), ("indefinite", 13),
                ("includeContext", 15), ("includeStratum", 17), ("namedByPlayer", 19)),
            new(0x1FC4, 1310, "BlueprintDisplay", 3, ("blueprint", 0), ("displayName", 2)),
            new(0x20A1, 1312, "BlueprintDisplay", 3, ("blueprint", 0), ("displayName", 2)),
            new(0x2772, 1324, "Report.ZoneParts", 1, ("value", 0)),
            new(0x290C, 1325, "Statement", 1, ("value", 0)),
            new(0x2939, 1326, "Statement", 1, ("value", 0)),
            new(0x296B, 1327, "Statement", 1, ("value", 0)),
            new(0x29B7, 1328, "Statement", 1, ("value", 0)),
            new(0x348B, 1336, "Statement", 1, ("value", 0)),
            new(0x351A, 1337, "ZoneCell", 0, ("x", 0), ("y", 2), ("zone", 4)),
            new(0x3C29, 1339, "FailedBodyRebuild", 2, ("body", 1)),
            new(0x3C6E, 1340, "Report.BodyParts", 1, ("value", 0)),
            new(0x4E6A, 1341, "MarkOfDeath?", 2),
            new(0x50EA, 1342, "MarkOfDeath?", 2),
            new(0x5EBF, 1351, "Calm?", 2),
            new(0x6080, 1354, "GainMutationPoints?", 1),
            new(0x60D7, 1355, "GainMutationPoints?", 1),
            new(0x6A52, 1359, "Statement", 1, ("value", 0)),
            new(0x7321, 1360, "Report.Builders", 1, ("value", 0)),
            new(0x77AB, 1361, "MissingModification", 2, ("spec", 1)),
            new(0x7CA5, 1364, "PlayerBlueprint", 2, ("blueprint", 1)),
            new(0x7CFE, 1365, "Coolmode?", 2),
            new(0x7D93, 1366, "StatBase", 0, ("amount", 1), ("stat", 3)),
            new(0x7E3C, 1367, "StatBonus", 0, ("amount", 1), ("stat", 3)),
            new(0x7EF7, 1368, "StatPenalty", 0, ("amount", 1), ("stat", 3)),
            new(0x8652, 1375, "Report.CP437", 1, ("value", 0)),
            new(0x8771, 1376, "ExcludedBlueprint", 2, ("blueprint", 0)),
            new(0x8804, 1377, "UnflaggedBlueprint", 4, ("blueprint", 0), ("displayName", 2)),
            new(0x88EE, 1378, "InvalidRenderLayer", 2, ("blueprint", 0)),
            new(0x8920, 1379, "RenderLayer", 3, ("blueprint", 0), ("layer", 2)),
            new(0x8A4C, 1380, "Report.FarmerBlueprints", 1, ("value", 0)),
            new(0x8B11, 1381, "MissingBodyPart", 2, ("part", 1)),
            new(0x92B8, 1391, "ListTags", 3, ("object", 1)),
            new(0x9317, 1392, "Statement", 3, ("key", 0), ("value", 2)),
            new(0x94EF, 1393, "RemovedPart", 3, ("part", 1)),
            new(0x9631, 1394, "MarkOfDeath?", 2),
            new(0x9669, 1395, "MarkOfDeathValue", 2, ("value", 1)),
            new(0xA94F, 1415, "IgnorePlayer?", 2),
            new(0xB25C, 1425, "Godmode?", 2),
            new(0xC17B, 1435, "Statement", 3, ("key", 0), ("value", 2)),
            new(0xC6AD, 1442, "PopulationStart", 3, ("population", 1)),
            new(0xC72B, 1443, "Population?", 4, ("blueprint", 0), ("count", 2), ("hint", 3)),
            new(0xCD58, 1446, "Statement", 1, ("value", 0)),
            new(0xD209, 1449, "Statement", 1, ("value", 0)),
            new(0xD8B3, 1500, "Part?", 3, ("part", 1)),
            new(0xDB22, 1501, "BooleanState", 4, ("key", 0), ("state", 2)),
            new(0xDBD4, 1502, "EmptyState", 2, ("key", 0)),
            new(0xDC02, 1503, "StringState", 4, ("key", 0), ("value", 2)),
            new(0xDC77, 1504, "ToggleState", 3, ("key", 0), ("state", 2)),
            new(0xDCAF, 1505, "Statement", 1, ("value", 0)),
            new(0xDCE8, 1506, "Statement", 1, ("value", 0)),
        };

        private static string Render(int site, string[] values)
        {
            var rule = Rules[site];
            string key = rule.Key;
            string scope = Scope;
            if (key == "Statement")
                scope = "QudL10n.RightPanelLog.LOC-" + rule.Loc.ToString("D6");
            else if (key == "Population?")
                key = string.IsNullOrEmpty(values[3]) ? "PopulationWithoutHint" : "PopulationWithHint";
            else if (key == "Part?")
                key = values[0] == "Player has " ? "PartPresent" : "PartMissing";
            else if (key.StartsWith("Report.", StringComparison.Ordinal))
            {
                scope += ".Report";
                key = key[7..];
            }
            else if (key.EndsWith("?", StringComparison.Ordinal))
                key = key[..^1] + (values[rule.Arity - 1] == bool.TrueString ? "Yes" : "No");

            if (!DebugToolText.TryFind(scope, key, out string template))
                return rule.Arity == 1 ? values[0] : string.Concat(values);
            var text = template.StartReplace();
            foreach (var (name, slot) in rule.Arguments)
            {
                string value = values[slot] ?? "";
                if (name == "state" || key == "ZoneName" && name is "proper" or "includeContext" or "includeStratum" or "namedByPlayer")
                    value = value == bool.TrueString || value == "yes" ? "是" : "否";
                else if (name == "hint")
                {
                    if (key == "PopulationWithoutHint")
                        continue;
                    value = value[" hint:".Length..];
                }
                else if (key is "Builders" or "GrammarSummary" or "GateReport")
                    value = value.TrimEnd();
                text.SetArgument(name, value, Silent: true);
            }
            return text.ToString();
        }

        private static string Raw(string value, int site) => QuestText.IsChinese ? Render(site, new[] { value }) : value;
        private static string Pair(string a, string b, int site) => QuestText.IsChinese ? Render(site, new[] { a, b }) : string.Concat(a, b);
        private static string Triple(string a, string b, string c, int site)
            => QuestText.IsChinese ? Render(site, new[] { a, b, c }) : string.Concat(a, b, c);
        private static string Quad(string a, string b, string c, string d, int site)
            => QuestText.IsChinese ? Render(site, new[] { a, b, c, d }) : string.Concat(a, b, c, d);
        private static string ArrayParts(string[] values, int site) => QuestText.IsChinese ? Render(site, values) : string.Concat(values);
        private static string MissingLiquid(string source) => DebugToolText.TryFind(Scope, "CellLiquid", out _) ? "空" : source;

        private static string CouncilLabel(string source)
        {
            if (!QuestText.IsChinese)
                return source;
            string key = Regex.Replace(source, @"&C([0-9]+)&y", "{{C|$1}}")
                .Replace("&Chighly &Centropic &Cbeings&y", "{{C|highly entropic beings}}");
            return DebugToolText.TryFind(Council, key, out string translated) ? translated : source;
        }

        private static bool IsOutput(CodeInstruction op)
            => op.opcode == OpCodes.Call && op.operand is MethodInfo method
                && (method.DeclaringType == typeof(Popup) && method.Name == nameof(Popup.Show)
                    || method.DeclaringType == typeof(MessageQueue) && method.Name == nameof(MessageQueue.AddPlayerMessage));

        internal static void Apply(List<CodeInstruction> code, MethodBase original)
        {
            var stock = PatchProcessor.GetOriginalInstructions(original);
            var offsets = FixedNoticePatch.StockOffsets(stock);
            var oldOutputs = Enumerable.Range(0, stock.Count).Where(i => IsOutput(stock[i])).ToArray();
            var newOutputs = Enumerable.Range(0, code.Count).Where(i => IsOutput(code[i])).ToArray();
            if (!oldOutputs.Select(i => stock[i].operand).SequenceEqual(newOutputs.Select(i => code[i].operand)))
                return;

            var edits = new SortedDictionary<int, CodeInstruction[]>();
            for (int site = 0; site < Rules.Length; site++)
            {
                var rule = Rules[site];
                int ordinal = Array.FindIndex(oldOutputs, i => offsets[i] == rule.Offset);
                if (ordinal < 0)
                    continue;
                int call = newOutputs[ordinal];
                int parameters = ((MethodInfo)code[call].operand).GetParameters().Length;
                int producer = call - parameters;
                if (producer < 0 || !code.Skip(producer + 1).Take(parameters - 1).All(op =>
                    op.opcode == OpCodes.Ldstr || op.opcode == OpCodes.Ldnull ||
                    op.opcode.Value >= OpCodes.Ldc_I4_M1.Value && op.opcode.Value <= OpCodes.Ldc_I4.Value))
                    continue;
                if (rule.Arity == 1)
                {
                    var native = stock[oldOutputs[ordinal] - parameters];
                    if (native.opcode == code[producer].opcode && (native.operand is LocalBuilder oldLocal
                        ? code[producer].operand is LocalBuilder currentLocal && oldLocal.LocalIndex == currentLocal.LocalIndex
                        : Equals(native.operand, code[producer].operand)) && code[producer + 1].blocks.Count == 0)
                        InsertSite(code, edits, producer + 1, site, CodeInstruction.Call(typeof(WishDiagnosticFrames), nameof(Raw)));
                    continue;
                }

                string adapter = rule.Arity switch { 0 => nameof(ArrayParts), 2 => nameof(Pair), 3 => nameof(Triple), _ => nameof(Quad) };
                if (!CanReplaceConcat(code[producer], rule.Arity))
                    continue;
                if (rule.Key == "Part?")
                {
                    int negative = producer - 7;
                    if (negative < 1 || !CanReplaceConcat(code[negative], 3)
                        || !code[negative + 1].Branches(out _) || !code[negative - 1].LoadsConstant(" part on player")
                        || !code[producer - 1].LoadsConstant(" part"))
                        continue;
                    ReplaceConcat(code, edits, negative, site, adapter);
                }
                if (rule.Key == "CellLiquid")
                {
                    if (!code[producer - 2].LoadsConstant("null"))
                        continue;
                    edits.Add(producer - 1, new[] { CodeInstruction.Call(typeof(WishDiagnosticFrames), nameof(MissingLiquid)) });
                }
                ReplaceConcat(code, edits, producer, site, adapter);
            }

            int intro = code.FindIndex(op => op.LoadsConstant(CouncilIntro));
            int demo = intro > 0 ? code.FindLastIndex(intro - 1, op => op.LoadsConstant("testearl")) : -1;
            if (demo >= 0)
            {
                var choices = Enumerable.Range(demo + 1, intro - demo - 1).Where(i => code[i].operand is string source
                    && (source.StartsWith("Share the burden ", StringComparison.Ordinal) || source.StartsWith("Spare one faction ", StringComparison.Ordinal)
                        || source.StartsWith("Invoke the Chaos Spiel.", StringComparison.Ordinal) || source == "Take time to weigh the options.")).ToArray();
                if (choices.Length == 5)
                    foreach (int i in choices.Append(intro))
                        edits.Add(i + 1, new[] { CodeInstruction.Call(typeof(WishDiagnosticFrames), nameof(CouncilLabel)) });
            }
            foreach (var edit in edits.Reverse())
                code.InsertRange(edit.Key, edit.Value);
        }

        private static bool CanReplaceConcat(CodeInstruction call, int arity)
            => call.opcode == OpCodes.Call && call.blocks.Count == 0 && call.operand is MethodInfo method
                && method.DeclaringType == typeof(string) && method.Name == nameof(string.Concat)
                && (arity == 0 ? method.GetParameters().Select(p => p.ParameterType).SequenceEqual(new[] { typeof(string[]) })
                    : method.GetParameters().Select(p => p.ParameterType).SequenceEqual(Enumerable.Repeat(typeof(string), arity)));

        private static void ReplaceConcat(List<CodeInstruction> code, SortedDictionary<int, CodeInstruction[]> edits,
            int index, int site, string adapter)
        {
            code[index].operand = AccessTools.DeclaredMethod(typeof(WishDiagnosticFrames), adapter);
            InsertSite(code, edits, index, site);
        }

        private static void InsertSite(List<CodeInstruction> code, SortedDictionary<int, CodeInstruction[]> edits,
            int index, int site, CodeInstruction after = null)
        {
            var operand = new CodeInstruction(OpCodes.Ldc_I4, site);
            operand.labels.AddRange(code[index].labels);
            code[index].labels.Clear();
            edits.Add(index, after == null ? new[] { operand } : new[] { operand, after });
        }
    }

    [HarmonyPatch]
    internal static class WishReportDisplayPatch
    {
        private const string Scope = "QudL10n.RightPanelLog.Wish";
        private const string Report = Scope + ".Report";
        private const string Worship = Scope + ".Worship";
        private static readonly MethodInfo AppendText = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(string) });
        private static readonly MethodInfo AppendInt = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(int) });
        private static readonly MethodInfo AppendChar = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(char) });
        private static readonly string[] GrammarLabels =
        {
            "Name: ", "Short Name: ", "Generic: ", "Generated: ", "Plural: ", "Pseudo-Plural: ",
            "Subjective Pronoun: ", "Objective Pronoun: ", "Possessive Adjective: ", "Substantive Possessive: ",
            "Reflexive Pronoun: ", "Person Term: ", "Immature Person Term: ", "Formal Address Term: ",
            "Offspring Term: ", "Sibling Term: ", "Parent Term: ", "Indicative Proximal: ", "Indicative Distal: ",
            "Use Bare Indicative: ", "Do Not Replicate As Pronoun Set: ", "From Gender: ",
        };
        private static readonly Dictionary<string, string> GateLabels = new(StringComparer.Ordinal)
        {
            ["2-rings:\n"] = "GateRing2", ["3-rings:\n"] = "GateRing3", ["4-rings:\n"] = "GateRing4",
            ["No 2-rings found!\n"] = "MissingGateRing2", ["No 3-rings found!\n"] = "MissingGateRing3",
            ["No 4-rings found!\n"] = "MissingGateRing4", ["Secants:\n"] = "Secants", ["No secants found!\n"] = "NoSecants",
            ["to "] = "Destination", ["no destination set\n"] = "NoDestination", ["No gate zones found!\n"] = "NoGates",
        };

        private static string GrammarLabel(string source, string key)
            => DebugToolText.TryFind(Report, key, out string value) ? NativeParameterReplacers.StripRoundMarks(value) : source;

        private static string GateLabel(string source)
            => DebugToolText.TryFind(Report, GateLabels[source], out string value)
                ? NativeParameterReplacers.StripRoundMarks(value) + (source.EndsWith("\n", StringComparison.Ordinal) ? "\n" : "") : source;

        private static TextBuilder GateCount(TextBuilder output, int count)
            => DebugToolText.TryFind(Report, "GateCount", out string text)
                ? output.Compound(NativeParameterReplacers.StripRoundMarks(text.StartReplace().SetArgument("count", count, Silent: true).ToString()), "\n")
                    .Append("\n\n")
                : output.Compound(count, "\n").Append(" total gate zones in the above:\n\n");

        private static string YesNo(bool value) => value ? "是" : "否";

        private static TextBuilder ZoneParse(TextBuilder output, string id, bool parsed, string world, int mapX, int mapY,
            int zoneX, int zoneY, int zoneZ, bool matches)
            => DebugToolText.TryFind(Report, "ZoneID", out string text)
                ? output.Append(text.StartReplace().SetArgument("id", id, Silent: true).SetArgument("parsed", YesNo(parsed), Silent: true)
                    .SetArgument("world", world ?? "", Silent: true).SetArgument("mapX", mapX, Silent: true).SetArgument("mapY", mapY, Silent: true)
                    .SetArgument("zoneX", zoneX, Silent: true).SetArgument("zoneY", zoneY, Silent: true).SetArgument("zoneZ", zoneZ, Silent: true)
                    .SetArgument("matches", YesNo(matches), Silent: true).ToString())
                : output.Append("ZoneID: ").Append(id).Append("\nParse result: ").Append(parsed).Append("\nComponents: ").Append(world)
                    .Append(' ').Append(mapX).Append(' ').Append(mapY).Append(' ').Append(zoneX).Append(' ').Append(zoneY).Append(' ').Append(zoneZ)
                    .Append("\nMatch on reassemble: ").Append(matches);

        private static TextBuilder Weather(TextBuilder output, bool weather, string speed, string directions, string duration,
            int currentSpeed, string currentDirection, long change)
            => DebugToolText.TryFind(Report, "Weather", out string text)
                ? output.Append(text.StartReplace().SetArgument("weather", YesNo(weather), Silent: true).SetArgument("speed", speed ?? "", Silent: true)
                    .SetArgument("directions", directions ?? "", Silent: true).SetArgument("duration", duration ?? "", Silent: true)
                    .SetArgument("currentSpeed", currentSpeed, Silent: true).SetArgument("currentDirection", currentDirection ?? "", Silent: true)
                    .SetArgument("change", change, Silent: true).ToString())
                : output.Append("HasWeather: ").Append(weather).Append("\nWindSpeed: ").Append(speed).Append("\nWindDirections: ").Append(directions)
                    .Append("\nWindDuration: ").Append(duration).Append("\nCurrentWindSpeed: ").Append(currentSpeed)
                    .Append("\nCurrentWindDirection: ").Append(currentDirection).Append("\nNextWindChange: +").Append(change).Append('\n');

        private static TextBuilder Recipe(TextBuilder output, string name, string blueprint, string category, string type,
            int tier, string cost, string ingredient, int lines)
            => DebugToolText.TryFind(Report, "Recipe", out string text)
                ? output.Append(text.StartReplace().SetArgument("DisplayName", name, Silent: true).SetArgument("Blueprint", blueprint, Silent: true)
                    .SetArgument("Category", category, Silent: true).SetArgument("Type", type, Silent: true).SetArgument("Tier", tier, Silent: true)
                    .SetArgument("Cost", cost ?? "", Silent: true).SetArgument("Ingredient", ingredient, Silent: true)
                    .SetArgument("DescriptionLineCount", lines, Silent: true).ToString()).Append("\n\n")
                : output.Append("DisplayName: ").Append(name).Append("\nBlueprint: ").Append(blueprint).Append("\nCategory: ").Append(category)
                    .Append("\nType: ").Append(type).Append("\nTier: ").Append(tier).Append("\nCost: ").Append(cost)
                    .Append("\nIngredient: ").Append(ingredient).Append("\nDescriptionLineCount: ").Append(lines).Append("\n\n");

        private static TextBuilder Duplicate(TextBuilder output, string label, int count)
            => DebugToolText.TryFind(Report, "Duplicate", out string text)
                ? output.Append(text.StartReplace().SetArgument("label", label, Silent: true).SetArgument("count", count, Silent: true).ToString()).Append('\n')
                : output.Append(label).Append(" (").Append(count).Append(")\n");

        private static string NoDuplicates(string source)
            => DebugToolText.TryFind(Report, "NoDuplicates", out string text) ? text : source;

        private static TextBuilder NamingChance(TextBuilder output, int chance, string item)
            => DebugToolText.TryFind(Report, "NamingChance", out string text)
                ? output.Append(text.StartReplace().SetArgument("chance", chance, Silent: true)
                    .SetArgument("item", NativeParameterReplacers.StripRoundMarks(item), Silent: true).ToString()).Append('\n')
                : output.Append(chance).Append(": ").Append(item).Append("&y\n");

        private static string ModMetadata(string native, ModInfo mod)
        {
            if (!DebugToolText.TryFind(Report, "ModInfo", out string text))
                return native;
            using var details = TextBuilder.Get();
            details.Append(string.IsNullOrEmpty(mod.ID) ? "无 ID" : "ID：" + mod.ID).Append('\n')
                .Append(mod.WorkshopInfo != null && mod.WorkshopInfo.WorkshopId != 0 ? "创意工坊 ID：" + mod.WorkshopInfo.WorkshopId : "无创意工坊 ID")
                .Append('\n').Append(mod.Path != null ? "路径：" + mod.Path : "无文件路径");
            if (mod.IsScripting)
                details.Append("\n包含脚本");
            return text.StartReplace().SetArgument("details", details.ToString(), Silent: true).ToString();
        }

        private static string Snapshot(HistoricEntitySnapshot snapshot)
        {
            if (!DebugToolText.TryFind(Report, "Snapshot", out string text))
                return snapshot.ToString();
            var body = new System.Text.StringBuilder()
                .AppendLine(GrammarLabel("---snapshot-----", "SnapshotTitle")).AppendLine("|")
                .AppendLine(GrammarLabel("|--properties---", "SnapshotProperties")).AppendLine("|");
            foreach (var property in snapshot.properties)
                body.Append("| ").Append(property.Key).Append(" = ").Append(property.Value);
            if (snapshot.listProperties.Count > 0)
            {
                body.AppendLine("|").AppendLine("|").AppendLine("|").AppendLine(GrammarLabel("|--list properties---", "SnapshotLists"));
                foreach (var property in snapshot.listProperties)
                {
                    body.AppendLine("|").Append("| <").Append(property.Key).Append('>');
                    foreach (string item in property.Value)
                        body.Append("| ").Append(item);
                }
            }
            return text.StartReplace().SetArgument("body", body.ToString().TrimEnd(), Silent: true).ToString();
        }

        private static string CellObjects(string name, string separator, string nativeCell, GameObject item)
        {
            if (!DebugToolText.TryFind("QudL10n.RightPanelLog.LOC-001402", "Statement", out string text))
                return string.Concat(name, separator, nativeCell);
            var cell = item.CurrentCell;
            return text.StartReplace().SetArgument("object", NativeParameterReplacers.StripRoundMarks(name), Silent: true)
                .SetArgument("x", cell.X, Silent: true).SetArgument("y", cell.Y, Silent: true)
                .SetArgument("contents", string.Join("、", cell.Objects.Select(obj => NativeParameterReplacers.StripRoundMarks(obj.DisplayName))), Silent: true)
                .ToString();
        }

        private static string ContainmentMismatch(string[] parts, int loc)
            => DebugToolText.TryFind("QudL10n.RightPanelLog.LOC-" + loc.ToString("D6"), "Mismatch", out string text)
                ? text.StartReplace().SetArgument("actual", parts[1], Silent: true)
                    .SetArgument("expected", parts[3], Silent: true).ToString()
                : string.Concat(parts);

        private static TextBuilder Cooldown(TextBuilder output, int cooldown, int minimum, int percent)
            => DebugToolText.TryFind(Report, "Cooldown", out string text)
                ? output.Append(text.StartReplace().SetArgument("cooldown", cooldown, Silent: true)
                    .SetArgument("minimum", minimum, Silent: true).SetArgument("percent", percent, Silent: true).ToString()).Append('\n')
                : output.Append(cooldown).Append(": ").Append(minimum).Append(" (").Append(percent).Append("%)\n");

        private static TextBuilder Number(TextBuilder output, int number, string result)
            => DebugToolText.TryFind(Report, "GrammarNumber", out string text)
                ? output.Append(text.StartReplace().SetArgument("number", number, Silent: true).SetArgument("result", result, Silent: true).ToString())
                : output.Append(number).Append(": ").Append(result);

        private static TextBuilder MissingObject(TextBuilder output, string blueprint)
            => DebugToolText.TryFind(Report, "MissingObject", out string text)
                ? output.Append(text.StartReplace().SetArgument("blueprint", blueprint, Silent: true).ToString())
                : output.Append("no ").Append(blueprint).Append(" found in zone");

        private static TextBuilder FoundObject(TextBuilder output, int x, int y)
            => DebugToolText.TryFind(Report, "FoundObject", out string text)
                ? output.Append(text.StartReplace().SetArgument("x", x, Silent: true).SetArgument("y", y, Silent: true).ToString())
                : output.Append(x).Append(' ').Append(y);

        private static TextBuilder Pool(TextBuilder output, string name, int count)
            => DebugToolText.TryFind(Report, "EventPool", out string text)
                ? output.Append(text.StartReplace().SetArgument("event", name, Silent: true).SetArgument("count", count, Silent: true).ToString())
                : output.Append(name).Append(": ").Append(count);

        private static string Being(Worshippable being)
            => DebugToolText.TryFind(Worship, "Being", out string text)
                ? text.StartReplace().SetArgument("name", being.Name ?? "", Silent: true)
                    .SetArgument("faction", being.Faction ?? "", Silent: true).SetArgument("sources", being.Sources ?? "", Silent: true)
                    .SetArgument("blueprints", being.Blueprints ?? "", Silent: true).SetArgument("power", being.Power, Silent: true).ToString()
                : being.ToString();

        private static string Record(WorshipTracking record)
            => DebugToolText.TryFind(Worship, "Record", out string text)
                ? text.StartReplace().SetArgument("name", record.Name ?? "", Silent: true).SetArgument("faction", record.Faction ?? "", Silent: true)
                    .SetArgument("devoted", record.Devoted ? "是" : "否", Silent: true).SetArgument("times", record.Times, Silent: true)
                    .SetArgument("first", record.First.ToString(), Silent: true).SetArgument("last", record.Last.ToString(), Silent: true).ToString()
                : record.ToString();

        private static string BodyPartText(string[] native, BodyPart part, string key)
            => DebugToolText.TryFind(Scope, key, out string text)
                ? text.StartReplace().SetArgument("part",
                    NativeParameterReplacers.DescribePart(part.Name, concise: true, out string name) ? name : part.Name, Silent: true).ToString()
                : string.Concat(native);

        private static string Follower(string subject, string tail, GameObject actor)
            => DebugToolText.TryFind(Scope, tail == " now your follower." ? "AddFollower" : "RemoveFollower", out string text)
                ? text.StartReplace().SetArgument("follower", CombatNoticeText.Actor(actor), Silent: true).ToString() : subject + tail;

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(Gender), nameof(Gender.GetSummary), new[] { typeof(TextBuilder) });
            yield return AccessTools.DeclaredMethod(typeof(PronounSet), nameof(PronounSet.GetSummary), new[] { typeof(TextBuilder) });
            yield return AccessTools.DeclaredMethod(typeof(MinEvent), nameof(MinEvent.GetTopPoolCountReport));
            var callbacks = AccessTools.Inner(typeof(Wishing), "<>c");
            foreach (int id in new[] { 19, 20, 29 })
                yield return AccessTools.DeclaredMethod(callbacks, "<HandleWish>b__1_" + id);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            if (original.DeclaringType.DeclaringType == typeof(Wishing))
            {
                bool cell = original.Name.EndsWith("_29", StringComparison.Ordinal);
                var shape = cell ? new[] { typeof(string), typeof(string), typeof(string) } : new[] { typeof(string[]) };
                var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), shape);
                int call = code.FindIndex(op => op.Calls(concat));
                if (call >= 0)
                {
                    bool positive = original.Name.EndsWith("_19", StringComparison.Ordinal);
                    Rewrite(code, call, cell ? nameof(CellObjects) : nameof(ContainmentMismatch));
                    var extra = cell ? new CodeInstruction(OpCodes.Ldarg_1) : new CodeInstruction(OpCodes.Ldc_I4, positive ? 6642 : 6643);
                    extra.labels.AddRange(code[call].labels);
                    code[call].labels.Clear();
                    code.Insert(call, extra);
                }
                return code;
            }
            if (original.DeclaringType == typeof(MinEvent))
            {
                int separator = code.FindIndex(op => op.LoadsConstant(": "));
                int count = separator < 1 ? -1 : code.FindIndex(separator + 1, op => op.Calls(AppendInt));
                if (count >= 0 && code[separator - 1].Calls(AppendText) && code[separator + 1].Calls(AppendText))
                    Rewrite(code, count, nameof(Pool), separator - 1, separator, separator + 1);
                return code;
            }
            for (int i = code.Count - 1; i >= 0; i--)
            {
                if (code[i].opcode != OpCodes.Ldstr || code[i].operand is not string value)
                    continue;
                int label = Array.IndexOf(GrammarLabels, value);
                string key = label >= 0 ? "GrammarField" + label : value == "Yes" ? "GrammarYes" : value == "No" ? "GrammarNo" : null;
                if (key != null)
                    code.InsertRange(i + 1, new[] { new CodeInstruction(OpCodes.Ldstr, key), CodeInstruction.Call(typeof(WishReportDisplayPatch), nameof(GrammarLabel)) });
            }
            return code;
        }

        internal static void ApplyWish(List<CodeInstruction> code)
        {
            ApplyStructuredReports(code);
            int suffix = code.FindIndex(op => op.LoadsConstant("%)\n"));
            if (suffix >= 18 && code[suffix - 1].Calls(AppendInt) && code[suffix + 1].Calls(AppendText)
                && code[suffix - 18].Calls(AppendInt) && code[suffix - 14].Calls(AppendInt))
                Rewrite(code, suffix + 1, nameof(Cooldown), suffix - 18, suffix - 17, suffix - 16,
                    suffix - 14, suffix - 13, suffix - 12, suffix - 1, suffix);

            int notFound = code.FindIndex(op => op.LoadsConstant(" found in zone"));
            if (notFound >= 4 && code[notFound - 4].LoadsConstant("no ") && code[notFound - 3].Calls(AppendText)
                && code[notFound - 1].Calls(AppendText) && code[notFound + 1].Calls(AppendText))
            {
                Rewrite(code, notFound + 1, nameof(MissingObject), notFound - 4, notFound - 3, notFound - 1, notFound);
                int x = code.FindIndex(notFound + 2, op => op.Calls(AppendInt));
                int y = x + 7;
                if (x >= 0 && code[x + 1].LoadsConstant(32) && code[x + 2].Calls(AppendChar) && code[y].Calls(AppendInt))
                    Rewrite(code, y, nameof(FoundObject), x, x + 1, x + 2);
            }

            var cardinal = AccessTools.DeclaredMethod(typeof(Translator), nameof(Translator.Cardinal), new[] { typeof(int) });
            var ordinal = AccessTools.DeclaredMethod(typeof(Translator), nameof(Translator.Ordinal), new[] { typeof(int) });
            foreach (string wish in new[] { "testcardinal", "testordinal" })
            {
                int start = code.FindIndex(op => op.LoadsConstant(wish));
                int number = start < 0 ? -1 : code.FindIndex(start + 1, op => op.Calls(wish == "testcardinal" ? cardinal : ordinal));
                if (number >= 4 && code[number - 4].Calls(AppendInt) && code[number - 3].LoadsConstant(": ")
                    && code[number - 2].Calls(AppendText) && code[number + 1].Calls(AppendText))
                    Rewrite(code, number + 1, nameof(Number), number - 4, number - 3, number - 2);
            }

            var toString = AccessTools.DeclaredMethod(typeof(object), nameof(ToString));
            for (int i = 1; i < code.Count - 1; i++)
            {
                if (!code[i].Calls(toString) || !code[i + 1].LoadsConstant("\n\n") || code[i - 1].operand is not LocalBuilder obj)
                    continue;
                string renderer = obj.LocalType == typeof(Worshippable) ? nameof(Being) : obj.LocalType == typeof(WorshipTracking) ? nameof(Record) : null;
                if (renderer != null)
                    Rewrite(code, i, renderer);
            }

            var concatArray = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var concatPair = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var edits = new List<(int Index, CodeInstruction[] Arguments)>();
            for (int i = 1; i < code.Count; i++)
            {
                if (code[i].Calls(concatArray) && i > 3 && code[i - 2].operand is string end &&
                    (end is " not dismemberable." or " not directly dismemberable, instead being lost when other body parts are dismembered."))
                {
                    var part = code.Skip(Math.Max(0, i - 28)).Take(Math.Min(i, 28))
                        .Select(op => op.operand).OfType<LocalBuilder>().LastOrDefault(local => local.LocalType == typeof(BodyPart));
                    if (part == null)
                        continue;
                    string key = end.StartsWith(" not directly", StringComparison.Ordinal) ? "AttachedBodyPart"
                        : code.Skip(Math.Max(0, i - 32)).Take(Math.Min(i, 32)).Any(op => op.LoadsConstant(" an integral part of your body and ")) ? "IntegralBodyPart" : "FixedBodyPart";
                    Rewrite(code, i, nameof(BodyPartText));
                    edits.Add((i, new[] { new CodeInstruction(OpCodes.Ldloc, part), new CodeInstruction(OpCodes.Ldstr, key) }));
                }
                else if (code[i].Calls(concatPair) && code[i - 1].operand is string tail &&
                    (tail is " now your follower." or " no longer your follower."))
                {
                    var actor = code.Skip(Math.Max(0, i - 32)).Take(Math.Min(i, 32))
                        .Select(op => op.operand).OfType<LocalBuilder>().LastOrDefault(local => local.LocalType == typeof(GameObject));
                    if (actor == null)
                        continue;
                    Rewrite(code, i, nameof(Follower));
                    edits.Add((i, new[] { new CodeInstruction(OpCodes.Ldloc, actor) }));
                }
            }
            foreach (var (i, arguments) in edits.OrderByDescending(edit => edit.Index))
            {
                arguments[0].labels.AddRange(code[i].labels);
                code[i].labels.Clear();
                code.InsertRange(i, arguments);
            }
        }

        private static void ApplyStructuredReports(List<CodeInstruction> code)
        {
            int gateStart = code.FindIndex(op => op.LoadsConstant("2-rings:\n"));
            int gateEnd = code.FindIndex(op => op.LoadsConstant("No gate zones found!\n"));
            if (gateStart >= 0 && gateEnd > gateStart)
            {
                int count = code.FindIndex(gateStart, op => op.LoadsConstant(" total gate zones in the above:\n\n"));
                var compound = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.Compound), new[] { typeof(int), typeof(string), typeof(bool) });
                if (count >= 3 && count < gateEnd && code[count - 3].LoadsConstant("\n") && code[count - 2].LoadsConstant(0)
                    && code[count - 1].Calls(compound) && code[count + 1].Calls(AppendText))
                    Rewrite(code, count + 1, nameof(GateCount), count - 3, count - 2, count - 1, count);
                for (int i = gateEnd; i >= gateStart; i--)
                    if (code[i].opcode == OpCodes.Ldstr && GateLabels.ContainsKey((string)code[i].operand))
                        code.Insert(i + 1, CodeInstruction.Call(typeof(WishReportDisplayPatch), nameof(GateLabel)));
            }

            var appendBool = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(bool) });
            int zoneStart = code.FindIndex(op => op.LoadsConstant("ZoneID: "));
            int zoneLast = zoneStart < 0 ? -1 : code.FindIndex(zoneStart + 1, op => op.LoadsConstant("Match on reassemble: "));
            int zoneEnd = zoneLast < 0 ? -1 : code.FindIndex(zoneLast + 1, op => op.Calls(appendBool));
            CollapseAppends(code, zoneStart, zoneEnd, nameof(ZoneParse), "ZoneID: ", "Parse result: ", "Components: ", "Match on reassemble: ");

            int weatherStart = code.FindIndex(op => op.LoadsConstant("HasWeather: "));
            int weatherLast = weatherStart < 0 ? -1 : code.FindIndex(weatherStart + 1, op => op.LoadsConstant("NextWindChange: +"));
            int weatherEnd = weatherLast < 0 ? -1 : code.FindIndex(weatherLast + 1, op => op.Calls(AppendChar));
            CollapseAppends(code, weatherStart, weatherEnd, nameof(Weather), "HasWeather: ", "WindSpeed: ", "WindDirections: ",
                "WindDuration: ", "CurrentWindSpeed: ", "CurrentWindDirection: ", "NextWindChange: +");

            foreach (string wish in new[] { "showrecipes", "showmodrecipes" })
            {
                int anchor = code.FindIndex(op => op.LoadsConstant(wish));
                int start = anchor < 0 ? -1 : code.FindIndex(anchor + 1, op => op.LoadsConstant("DisplayName: "));
                int last = start < 0 ? -1 : code.FindIndex(start + 1, op => op.LoadsConstant("\n\n"));
                CollapseAppends(code, start, last < 0 ? -1 : last + 1, nameof(Recipe), "DisplayName: ", "\nBlueprint: ",
                    "\nCategory: ", "\nType: ", "\nTier: ", "\nCost: ", "\nIngredient: ", "\nDescriptionLineCount: ", "\n\n");
            }

            int noDuplicates = code.FindIndex(op => op.LoadsConstant("no duplicate recipes found"));
            if (noDuplicates >= 0)
            {
                int end = code.FindLastIndex(noDuplicates - 1, Math.Min(noDuplicates, 23), op => op.LoadsConstant(")\n"));
                int start = end < 0 ? -1 : code.FindLastIndex(end - 1, Math.Min(end, 8), op => op.LoadsConstant(" ("));
                CollapseAppends(code, start < 1 ? -1 : start - 1, end < 0 ? -1 : end + 1, nameof(Duplicate), " (", ")\n");
                code.Insert(noDuplicates + 1, CodeInstruction.Call(typeof(WishReportDisplayPatch), nameof(NoDuplicates)));
            }

            int naming = code.FindIndex(op => op.LoadsConstant("&y\n"));
            int chance = naming < 0 ? -1 : code.FindLastIndex(naming - 1, Math.Min(naming, 10), op => op.Calls(AppendInt));
            CollapseAppends(code, chance, naming < 0 ? -1 : naming + 1, nameof(NamingChance), ": ", "&y\n");

            var extra = new List<(int Index, CodeInstruction[] Instructions)>();
            int modStart = code.FindIndex(op => op.LoadsConstant("Found mod"));
            int modShow = modStart < 0 ? -1 : code.FindIndex(modStart + 1, op => op.operand is MethodInfo m
                && m.DeclaringType == typeof(Popup) && m.Name == nameof(Popup.Show));
            var mod = modStart < 0 || modShow < 8 ? null : code.Skip(modStart).Take(modShow - modStart)
                .Select(op => op.operand).OfType<LocalBuilder>().FirstOrDefault(local => local.LocalType == typeof(ModInfo));
            if (mod != null)
                extra.Add((modShow - 7, new[] { new CodeInstruction(OpCodes.Ldloc, mod),
                    CodeInstruction.Call(typeof(WishReportDisplayPatch), nameof(ModMetadata)) }));

            var objectToString = AccessTools.DeclaredMethod(typeof(object), nameof(ToString));
            var getSnapshot = AccessTools.DeclaredMethod(typeof(HistoricEntity), nameof(HistoricEntity.GetCurrentSnapshot));
            int position = code.FindIndex(op => op.LoadsConstant(" at ") && op.opcode == OpCodes.Ldstr);
            for (int i = 2; i < code.Count - 3; i++)
            {
                if (code[i].Calls(objectToString) && code[i - 1].opcode == OpCodes.Dup && code[i - 2].Calls(getSnapshot)
                    && code[i + 2].LoadsConstant(1) && code[i + 3].operand is MethodInfo log
                    && log.DeclaringType == typeof(MessageQueue) && log.Name == nameof(MessageQueue.AddPlayerMessage))
                    Rewrite(code, i, nameof(Snapshot));
            }

            while (position >= 0)
            {
                int at = position + 6;
                if (at + 3 < code.Count && code[position + 1].IsLdloc()
                    && code[position + 1].operand is LocalBuilder item && item.LocalType == typeof(GameObject)
                    && code[at].operand is MethodInfo concat && concat.DeclaringType == typeof(string) && concat.Name == nameof(string.Concat)
                    && concat.GetParameters().Length == 3 && code[at + 3].operand is MethodInfo queue && queue.DeclaringType == typeof(MessageQueue)
                    && queue.Name == nameof(MessageQueue.AddPlayerMessage) && code[at - 1].Calls(objectToString))
                {
                    Rewrite(code, at, nameof(CellObjects));
                    extra.Add((at, new[] { new CodeInstruction(OpCodes.Ldloc, item) }));
                    break;
                }
                position = code.FindIndex(position + 1, op => op.LoadsConstant(" at "));
            }
            foreach (var (index, insert) in extra.OrderByDescending(e => e.Index))
            {
                insert[0].labels.AddRange(code[index].labels);
                code[index].labels.Clear();
                code.InsertRange(index, insert);
            }
        }

        private static void CollapseAppends(List<CodeInstruction> code, int start, int end, string adapter, params string[] labels)
        {
            if (start < 1 || end < start || code[end].operand is not MethodInfo last || last.DeclaringType != typeof(TextBuilder)
                || last.Name != nameof(TextBuilder.Append))
                return;
            var values = new List<Type>();
            var removed = new List<int>();
            for (int i = start; i <= end; i++)
            {
                if (code[i].operand is not MethodInfo append || append.DeclaringType != typeof(TextBuilder) || append.Name != nameof(TextBuilder.Append)
                    || append.GetParameters() is not { Length: 1 } p)
                    continue;
                if (p[0].ParameterType == typeof(string) && code[i - 1].operand is string text && labels.Contains(text)
                    || p[0].ParameterType == typeof(char) && (code[i - 1].LoadsConstant(10) || code[i - 1].LoadsConstant(32)))
                    removed.Add(i - 1);
                else
                    values.Add(p[0].ParameterType);
                if (i != end)
                    removed.Add(i);
            }
            if (AccessTools.DeclaredMethod(typeof(WishReportDisplayPatch), adapter).GetParameters().Skip(1)
                .Select(p => p.ParameterType).SequenceEqual(values))
                Rewrite(code, end, adapter, removed.ToArray());
        }

        private static void Rewrite(List<CodeInstruction> code, int call, string adapter, params int[] removed)
        {
            foreach (int index in removed)
            {
                code[index].opcode = OpCodes.Nop;
                code[index].operand = null;
            }
            code[call].opcode = OpCodes.Call;
            code[call].operand = AccessTools.DeclaredMethod(typeof(WishReportDisplayPatch), adapter);
        }
    }

    internal static class DebugToolText
    {
        internal const string Deferred = "QudL10n.DebugTools.DeferredDisplay";
        internal const string Touch = "QudL10n.DebugTools.Touch";
        internal const string Geometry = "QudL10n.DebugTools.GeometryExample";

        internal static bool TryFind(string scope, string key, out string text)
        {
            text = null;
            return QuestText.IsChinese && key != null && ScopedStringLoadPatch.TryGet(scope, key, out text);
        }

        internal static string Literal(string scope, string source) => TryFind(scope, source, out string text) ? text : source;
    }

    [HarmonyPatch]
    internal static class TouchDiagnosticsDisplayPatch
    {
        private const string Scope = DebugToolText.Touch;
        private static readonly Dictionary<string, string> Frames = new(StringComparer.Ordinal)
        {
            ["Three finger touch - Count: "] = nameof(TripleTap),
            ["Explore by Touch Single Tap \nFinger Delta: "] = nameof(SingleTap),
            ["Explore by Touch. Ratio: "] = nameof(Ratio),
            ["Swipe found. Direction "] = nameof(Swipe),
        };
        private static readonly HashSet<string> Labels = new(StringComparer.Ordinal)
        {
            "Three finger triple tap detected.", "Explore by Touch - Drag active",
            "No swipe, minimum distance not reached", "No swipe, distance/time ratio to small",
        };

        private static string Literal(string source) => DebugToolText.Literal(Scope, source);

        private static string TripleTap(string prefix, string count)
            => DebugToolText.TryFind(Scope, "TripleTap", out string template)
                ? template.StartReplace().SetArgument("count", count, Silent: true).ToString() : prefix + count;

        private static string SingleTap(string[] values)
            => DebugToolText.TryFind(Scope, "SingleTap", out string template)
                ? template.StartReplace().SetArgument("distance", values[1], Silent: true).SetArgument("dpi", values[3], Silent: true)
                    .SetArgument("start", values[5], Silent: true).SetArgument("end", values[7], Silent: true).ToString()
                : string.Concat(values);

        private static string Ratio(string prefix, string ratio, string separator, string distance)
            => DebugToolText.TryFind(Scope, "ExploreRatio", out string template)
                ? template.StartReplace().SetArgument("ratio", ratio, Silent: true).SetArgument("distance", distance, Silent: true).ToString()
                : string.Concat(prefix, ratio, separator, distance);

        private static string Swipe(string prefix, string direction, string separator, string count)
            => DebugToolText.TryFind(Scope, "Swipe", out string template)
                ? template.StartReplace().SetArgument("direction", direction, Silent: true).SetArgument("count", count, Silent: true).ToString()
                : string.Concat(prefix, direction, separator, count);

        private static IEnumerable<MethodBase> TargetMethods()
        {
            var manager = typeof(UAP_AccessibilityManager);
            yield return AccessTools.DeclaredMethod(manager, "UpdateThreeFingerTapDetection");
            yield return AccessTools.DeclaredMethod(manager, "UpdateExploreByTouch");
            yield return AccessTools.DeclaredMethod(manager, "UpdateSwipeDetection");
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var text = AccessTools.PropertySetter(typeof(UnityEngine.UI.Text), nameof(UnityEngine.UI.Text.text));
            string frame = null;
            for (int i = 0; i < code.Count; i++)
            {
                var op = code[i];
                if (op.opcode == OpCodes.Ldstr && Frames.TryGetValue((string)op.operand, out string method))
                    frame = method;
                else if (frame != null && i + 1 < code.Count && code[i + 1].Calls(text)
                    && op.operand is MethodInfo concat && concat.DeclaringType == typeof(string) && concat.Name == nameof(string.Concat))
                {
                    op.operand = AccessTools.DeclaredMethod(typeof(TouchDiagnosticsDisplayPatch), frame);
                    frame = null;
                }

                yield return op;
                if (op.opcode == OpCodes.Ldstr && Labels.Contains((string)op.operand))
                    yield return CodeInstruction.Call(typeof(TouchDiagnosticsDisplayPatch), nameof(Literal));
            }
        }
    }

    [HarmonyPatch]
    internal static class GeometryExampleDisplayPatch
    {
        private static string Literal(string source) => DebugToolText.Literal(DebugToolText.Geometry, source);

        private static IEnumerable<MethodBase> TargetMethods()
        {
            var sample = typeof(uGUI3DExampleGameLogic);
            foreach (string shape in new[] { "Cylinder", "Sphere", "Cube" })
            {
                yield return AccessTools.DeclaredMethod(sample, "Show" + shape + "Info");
                yield return AccessTools.DeclaredMethod(sample, "Highlight" + shape);
            }
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var op in instructions)
            {
                yield return op;
                if (op.opcode == OpCodes.Ldstr && op.operand is string label && label.Length != 0)
                    yield return CodeInstruction.Call(typeof(GeometryExampleDisplayPatch), nameof(Literal));
            }
        }
    }

    [HarmonyPatch]
    internal static class WishToolDisplayPatch
    {
        private const string Scope = DebugToolText.Deferred;
        private const string MenuOptions = Scope + ".WishOptions";
        private static readonly ConditionalWeakTable<WishMenu.WishCommandXML, XmlOrigin> Origins = new();
        private sealed class XmlOrigin { internal static readonly XmlOrigin Stock = new(); }

        private static string Literal(string source) => DebugToolText.Literal(Scope, source);

        private static void AddMenuItem(List<WishMenu.WishCommandXML> items, WishMenu.WishCommandXML item, XmlDataHelper xml)
        {
            if (xml.modInfo == null)
                Origins.Add(item, XmlOrigin.Stock);
            items.Add(item);
        }

        private static string ItemName(WishMenu.WishCommandXML item)
            => Origins.TryGetValue(item, out _) ? DebugToolText.Literal(MenuOptions, item.DisplayName) : item.DisplayName;

        private static string Turret(string prefix, string id, string separator, string exception)
            => DebugToolText.TryFind(Scope, "Turret", out string template)
                ? template.StartReplace().SetArgument("id", id, Silent: true).SetArgument("exception", exception, Silent: true).ToString()
                : string.Concat(prefix, id, separator, exception);

        private static string Golem(string prefix, string id, string tail)
            => DebugToolText.TryFind(Scope, "GolemBody", out string template)
                ? template.StartReplace().SetArgument("id", id, Silent: true).ToString() : string.Concat(prefix, id, tail);

        private static string Mutation(string prefix, MutationEntry entry, string tail)
            => DebugToolText.TryFind(Scope, "Mutation", out string template)
                ? template.StartReplace().SetArgument("mutation", NativeParameterReplacers.StripRoundMarks(entry.GetDisplayName()), Silent: true).ToString()
                : string.Concat(prefix, entry.Name, tail);

        private static string Unique(string name, string separator, string id, string tail, GameUnique part)
            => DebugToolText.TryFind(Scope, "Unique", out string template)
                ? template.StartReplace().SetArgument("name", CombatNoticeText.Actor(part.ParentObject), Silent: true)
                    .SetArgument("id", id, Silent: true).ToString()
                : string.Concat(name, separator, id, tail);

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(IntegratedWeaponHosts), nameof(IntegratedWeaponHosts.HandleTurretWish));
            yield return AccessTools.DeclaredMethod(typeof(GolemBodySelection), "WishSpec");
            yield return AccessTools.DeclaredMethod(typeof(Mutations), nameof(Mutations.WishMutation));
            yield return AccessTools.DeclaredMethod(typeof(GameUnique), nameof(GameUnique.OnCreated));
            yield return AccessTools.DeclaredMethod(typeof(EndGame), nameof(EndGame.PickState));
            yield return AccessTools.DeclaredMethod(typeof(WishMenu), nameof(WishMenu.OpenWishMenu));
            yield return AccessTools.DeclaredMethod(typeof(WishMenu), nameof(WishMenu.HandleWishNode));
            yield return AccessTools.PropertyGetter(typeof(WishMenu.WishCommandXML), nameof(WishMenu.WishCommandXML.DisplayText));
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            string method = original.Name;
            if (method == nameof(WishMenu.HandleWishNode))
            {
                var add = AccessTools.DeclaredMethod(typeof(List<WishMenu.WishCommandXML>), nameof(List<WishMenu.WishCommandXML>.Add));
                int site = code.FindIndex(op => op.Calls(add));
                if (site >= 0)
                {
                    Replace(code[site], nameof(AddMenuItem));
                    code.Insert(site, new CodeInstruction(OpCodes.Ldarg_0));
                }
            }
            else if (original.DeclaringType == typeof(WishMenu.WishCommandXML))
            {
                var name = AccessTools.Field(typeof(WishMenu.WishCommandXML), nameof(WishMenu.WishCommandXML.DisplayName));
                int site = code.FindIndex(op => op.LoadsField(name));
                if (site >= 0)
                    Replace(code[site], nameof(ItemName));
            }
            else if (method is nameof(WishMenu.OpenWishMenu) or nameof(EndGame.PickState))
            {
                int popup = code.FindIndex(op => op.operand is MethodInfo call && call.DeclaringType == typeof(Popup) && call.Name == nameof(Popup.PickOption));
                for (int i = popup - 1; i >= 0; i--)
                    if (code[i].opcode == OpCodes.Ldstr && code[i].operand is string label && label.Length != 0 && label != "Sounds/UI/ui_notification")
                        code.Insert(i + 1, CodeInstruction.Call(typeof(WishToolDisplayPatch), nameof(Literal)));
            }
            else
            {
                var (anchor, adapter) = method switch
                {
                    nameof(IntegratedWeaponHosts.HandleTurretWish) => ("Could not generate turret from blueprint \"", nameof(Turret)),
                    "WishSpec" => ("No blueprint by ID '", nameof(Golem)),
                    nameof(Mutations.WishMutation) => ("Did you mean ", nameof(Mutation)),
                    _ => (") is considered unique, are you sure you want to create another?", nameof(Unique)),
                };
                int start = code.FindIndex(op => op.LoadsConstant(anchor));
                if (start >= 0)
                {
                    int concat = code.FindIndex(start + 1, op => op.operand is MethodInfo call && call.DeclaringType == typeof(string)
                        && call.Name == nameof(string.Concat));
                    if (concat >= 0)
                    {
                        if (adapter == nameof(Mutation))
                        {
                            code[start + 2].opcode = OpCodes.Nop;
                            code[start + 2].operand = null;
                        }
                        Replace(code[concat], adapter);
                        if (adapter == nameof(Unique))
                            code.Insert(concat, new CodeInstruction(OpCodes.Ldarg_0));
                    }
                }
            }
            return code;
        }

        private static void Replace(CodeInstruction op, string method)
        {
            op.opcode = OpCodes.Call;
            op.operand = AccessTools.DeclaredMethod(typeof(WishToolDisplayPatch), method);
        }
    }

    [HarmonyPatch]
    internal static class RemainingWishDisplayPatch
    {
        private const string Log = "QudL10n.RightPanelLog.";
        private const string Dance = Log + "DanceRitual";
        private const string Corpus = "QudL10n.DebugTools.Corpus";
        private static readonly (string Prefix, string Key)[] CorpusSteps =
        {
            ("Downloading: ", "Download"), ("Processing book: ", "Book"), ("Processing conversation: ", "Conversation"),
            ("Processing manual page: ", "Manual"), ("Processing quest: ", "Quest"), ("Processing skill: ", "Skill"),
            ("Reading: ", "Read"), ("Processing gameobject: ", "Object"), ("Processing sultan: ", "Sultan"),
        };
        private static readonly MethodInfo ConcatTwo = Concat(typeof(string), typeof(string));
        private static readonly MethodInfo ConcatThree = Concat(typeof(string), typeof(string), typeof(string));
        private static readonly MethodInfo ConcatFour = Concat(typeof(string), typeof(string), typeof(string), typeof(string));
        private static readonly MethodInfo ConcatArray = Concat(typeof(string[]));

        private static MethodInfo Concat(params Type[] types) => AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), types);

        private static string Frame(string scope, string key, params (string Name, string Value)[] arguments)
            => QuestText.IsChinese ? CharacterSheetText.Frame(scope, key, arguments) : null;

        private static string Progress(string original)
        {
            if (!QuestText.IsChinese)
                return original;
            foreach (var (prefix, key) in CorpusSteps)
                if (original.StartsWith(prefix, StringComparison.Ordinal))
                    return Frame(Corpus, key, ("value", original.Substring(prefix.Length))) ?? original;
            return DebugToolText.Literal(Corpus, original);
        }

        private static string Item(string prefix, string debugName, string suffix, GameObject item)
            => Frame(Log + "LOC-001243", suffix == " as kill.]\n" ? "Kill" : "Inspiration",
                ("object", QuestText.IsChinese ? CombatNoticeText.Name(item) : debugName)) is string display
                ? display + "\n" : string.Concat(prefix, debugName, suffix);

        private static string Reward(string prefix, string rawItem, string separator, string demand, GameObject item)
            => Frame(Log + "LOC-002767", "Generated", ("demand", demand ?? ""),
                ("item", QuestText.IsChinese ? CombatNoticeText.Name(item) : rawItem)) ?? string.Concat(prefix, rawItem, separator, demand);

        private static string Sample(string original)
        {
            if (!QuestText.IsChinese)
                return original;
            string sentence = MarkovBook.CorpusData.TryGetValue(MarkovTitleText.CorpusFile, out var corpus)
                ? MarkovSentenceText.Present(corpus, original) : original;
            return Frame(Log + "LOC-002800", "Sample", ("sentence", sentence)) ?? original;
        }

        private static string MissingMutation(string prefix, string name, string suffix)
            => Frame(Log + "LOC-004457", "NoMutation", ("name", name ?? "")) ?? string.Concat(prefix, name, suffix);

        private static string MissingVariant(string[] args)
            => Frame(Log + "LOC-004457", "NoVariant", ("name", args[1] ?? ""), ("variant", args[3] ?? "")) ?? string.Concat(args);

        private static string DanceChoice(string prefix, string ritual)
            => Frame(Dance, "RitualChoice", ("ritual", ClassicInterfaceText.Compact(Dance, ritual))) ?? prefix + ritual;

        private const string DancePhasePrefix = "&KDebug: Dance Phase Ends Positive:";

        private static string DancePhase(string prefix, string passed, string separator, string failed)
            => Frame(Log + "LOC-004643", DancePhasePrefix + "=number1= Negative:=number2=",
                ("number1", passed), ("number2", failed)) ?? string.Concat(prefix, passed, separator, failed);

        private static string Achievement(string prefix, string id)
            => Frame(Log + "LOC-006497", "Unlocked", ("achievement", id ?? "")) ?? prefix + id;

        private static string Reset(string prefix, string properties, string separator, string actor)
            => Frame(Log + "LOC-006641", "Reset", ("properties", properties ?? ""), ("object", actor ?? ""))
                ?? string.Concat(prefix, properties, separator, actor);

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.EnumeratorMoveNext(AccessTools.DeclaredMethod(typeof(MarkovCorpusGenerator), "Generate_"));
            yield return AccessTools.DeclaredMethod(typeof(ItemNaming), nameof(ItemNaming.HandleItemNamingWish));
            yield return AccessTools.DeclaredMethod(typeof(RandomAltarBaetyl), "HandleBaetylRewardWish", new[] { typeof(string) });
            yield return AccessTools.DeclaredMethod(typeof(MarkovBook), nameof(MarkovBook.WishSultanMarkov));
            yield return AccessTools.DeclaredMethod(typeof(Mutations), nameof(Mutations.WishMutation));
            yield return AccessTools.DeclaredMethod(typeof(DanceRitualOpponent), nameof(DanceRitualOpponent.HandleEvent), new[] { typeof(BeforeAITakingActionEvent) });
            yield return AccessTools.DeclaredMethod(typeof(AchievementManager.AchievementWishes), nameof(AchievementManager.AchievementWishes.DebugUnlockAnyAchievement));
            yield return FixedNoticePatch.FindCaller(0x0600F2AE, "XRL.World.Capabilities.AutoAct+<>c::<ResetAutoexploreProperties>b__79_0");
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            switch (original.Name)
            {
                case "MoveNext":
                    var progress = AccessTools.DeclaredMethod(typeof(MarkovCorpusGenerator), nameof(MarkovCorpusGenerator.ProgressUpdate));
                    for (int i = code.Count - 1; i >= 0; i--)
                        if (code[i].Calls(progress))
                            code.Insert(i, CodeInstruction.Call(typeof(RemainingWishDisplayPatch), nameof(Progress)).MoveLabelsFrom(code[i]));
                    break;
                case nameof(ItemNaming.HandleItemNamingWish):
                    foreach (string suffix in new[] { " as InfluencedBy.]\n", " as kill.]\n" })
                    {
                        int end = code.FindIndex(op => op.LoadsConstant(suffix));
                        if (end >= 3 && code[end + 1].Calls(ConcatThree) && code[end - 3].LoadsConstant("[Debug: Created "))
                            BindObject(code, end + 1, end - 2, nameof(Item));
                    }
                    break;
                case "HandleBaetylRewardWish":
                    int start = code.FindIndex(op => op.LoadsConstant("Generated "));
                    int reward = start < 0 ? -1 : code.FindIndex(start + 1, op => op.Calls(ConcatFour));
                    if (reward >= 0 && code[reward - 4].LoadsConstant(" as reward for "))
                        BindObject(code, reward, start + 1, nameof(Reward));
                    break;
                case nameof(MarkovBook.WishSultanMarkov):
                    int popup = code.FindIndex(op => op.operand is MethodInfo call && call.DeclaringType == typeof(Popup) && call.Name == nameof(Popup.Show));
                    if (popup >= 8 && code[popup - 8].opcode == OpCodes.Ldfld && code[popup - 8].operand is FieldInfo field && field.Name == "sentence")
                        code.Insert(popup - 7, CodeInstruction.Call(typeof(RemainingWishDisplayPatch), nameof(Sample)));
                    break;
                case nameof(Mutations.WishMutation):
                    int variant = code.FindIndex(op => op.LoadsConstant("' and variant '"));
                    Bind(code, variant, ConcatArray, nameof(MissingVariant));
                    int mutation = code.FindLastIndex(op => op.LoadsConstant("No mutation by the name '"));
                    Bind(code, mutation, ConcatThree, nameof(MissingMutation));
                    break;
                case nameof(DanceRitualOpponent.HandleEvent):
                    Bind(code, code.FindIndex(op => op.LoadsConstant("&KDebug: Angor chooses ")), ConcatTwo, nameof(DanceChoice));
                    var concatPhase = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat),
                        new[] { typeof(string), typeof(string), typeof(string), typeof(string) });
                    Bind(code, code.FindIndex(op => op.LoadsConstant(DancePhasePrefix)), concatPhase, nameof(DancePhase));
                    break;
                case nameof(AchievementManager.AchievementWishes.DebugUnlockAnyAchievement):
                    Bind(code, code.FindIndex(op => op.LoadsConstant("Unlocked Achievement: ")), ConcatTwo, nameof(Achievement));
                    break;
                default:
                    Bind(code, code.FindIndex(op => op.LoadsConstant("Resetting ")), ConcatFour, nameof(Reset));
                    break;
            }
            return code;
        }

        private static void Bind(List<CodeInstruction> code, int anchor, MethodInfo formatter, string adapter)
        {
            int call = anchor < 0 ? -1 : code.FindIndex(anchor + 1, op => op.Calls(formatter));
            if (call >= 0)
                code[call].operand = AccessTools.DeclaredMethod(typeof(RemainingWishDisplayPatch), adapter);
        }

        private static void BindObject(List<CodeInstruction> code, int call, int load, string adapter)
        {
            code[call].operand = AccessTools.DeclaredMethod(typeof(RemainingWishDisplayPatch), adapter);
            code.Insert(call, new CodeInstruction(code[load].opcode, code[load].operand).MoveLabelsFrom(code[call]));
        }
    }

    [HarmonyPatch]
    internal static class BrainDiagnosticsDisplayPatch
    {
        private const string Attitude = "QudL10n.DebugTools.Attitude";
        private static readonly MethodInfo AppendText = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(string) });

        private static string Thinking(string actor, string separator, string thought, string suffix)
            => DebugToolText.TryFind("QudL10n.RightPanelLog.LOC-002495", "Thinking", out string frame)
                ? frame.StartReplace().SetArgument("actor", actor ?? "", Silent: true).SetArgument("thought", thought ?? "", Silent: true).ToString()
                : string.Concat(actor, separator, thought, suffix);

        private static string SamplesSaved(string[] args)
            => DebugToolText.TryFind("QudL10n.RightPanelLog.LOC-002501", "Saved", out string frame)
                ? frame.StartReplace().SetArgument("count", args[0], Silent: true).SetArgument("textFile", args[2], Silent: true)
                    .SetArgument("directory", args[4], Silent: true).ToString()
                : string.Concat(args);

        private static string Heading(string original) => ClassicInterfaceText.Compact(Attitude, original);

        private static TextBuilder Date(TextBuilder builder, long time)
            => DebugToolText.TryFind(Attitude, "Date", out string frame)
                ? builder.Append(NativeParameterReplacers.StripRoundMarks(frame).StartReplace().SetArgument("time", time, Silent: true).ToString())
                : builder.Append("\nOn the ").Append(Calendar.GetDay(time)).Append(" of ").Append(Calendar.GetMonth(time)).Append(' ');

        private static string Report(string original)
            => DebugToolText.TryFind(Attitude, "---- Allegiances ---- ", out _) ? original + CombatNoticeText.Mark : original;

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(Brain), nameof(Brain.Think));
            yield return AccessTools.DeclaredMethod(typeof(Brain), nameof(Brain.BuildChronology));
            yield return AccessTools.DeclaredMethod(typeof(Brain), nameof(Brain.HandleEvent), new[] { typeof(InventoryActionEvent) });
            yield return AccessTools.DeclaredMethod(typeof(Brain), "WriteFeelingSamples");
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            if (original.Name == nameof(Brain.BuildChronology))
            {
                BindChronology(code);
                return code;
            }
            if (original.Name == nameof(Brain.HandleEvent))
            {
                var chronology = AccessTools.DeclaredMethod(typeof(Brain), nameof(Brain.BuildChronology));
                int report = code.FindIndex(op => op.Calls(chronology));
                if (report >= 0)
                    code.Insert(report + 1, CodeInstruction.Call(typeof(BrainDiagnosticsDisplayPatch), nameof(Report)));
                return code;
            }

            bool isThink = original.Name == nameof(Brain.Think);
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), isThink
                ? new[] { typeof(string), typeof(string), typeof(string), typeof(string) } : new[] { typeof(string[]) });
            int anchor = code.FindIndex(op => op.LoadsConstant(isThink ? " thinks: '" : " feelings written to "));
            int site = anchor < 0 ? -1 : code.FindIndex(anchor + 1, op => op.Calls(concat));
            if (site >= 0)
                code[site].operand = AccessTools.DeclaredMethod(typeof(BrainDiagnosticsDisplayPatch), isThink ? nameof(Thinking) : nameof(SamplesSaved));
            return code;
        }

        private static void BindChronology(List<CodeInstruction> code)
        {
            var getDay = AccessTools.DeclaredMethod(typeof(Calendar), nameof(Calendar.GetDay), new[] { typeof(long) });
            var getMonth = AccessTools.DeclaredMethod(typeof(Calendar), nameof(Calendar.GetMonth), new[] { typeof(long) });
            var appendChar = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(char) });
            int date = code.FindIndex(op => op.LoadsConstant("\nOn the "));
            if (date >= 0 && code[date + 1].Calls(AppendText) && code[date + 4].Calls(getDay)
                && code[date + 10].Calls(getMonth) && code[date + 13].Calls(appendChar))
            {
                // Keep the builder and original timestamp load.
                code.RemoveRange(date + 4, 10);
                code.Insert(date + 4, CodeInstruction.Call(typeof(BrainDiagnosticsDisplayPatch), nameof(Date)));
                code.RemoveRange(date, 2);
            }
            for (int i = code.Count - 1; i >= 0; i--)
                if (code[i].operand is string text && text is "Base allegiance " or "---- Leader ---- " or "\n Feeling ("
                    or "---- Allegiances ---- " or "\n\n---- Opinions ---- " or "    Reputation (")
                    code.Insert(i + 1, CodeInstruction.Call(typeof(BrainDiagnosticsDisplayPatch), nameof(Heading)));
        }
    }

    [HarmonyPatch]
    internal static class WorldReportDisplayPatch
    {
        private const string HamsaHeader = "Hamsa without defined effects\n-----";
        private static readonly MethodInfo ConcatThree = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat),
            new[] { typeof(string), typeof(string), typeof(string) });
        private static readonly MethodInfo ConcatArray = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
        private static readonly MethodInfo FormatArray = AccessTools.DeclaredMethod(typeof(string), nameof(string.Format), new[] { typeof(string), typeof(object[]) });
        private static readonly MethodInfo FormatOne = AccessTools.DeclaredMethod(typeof(string), nameof(string.Format), new[] { typeof(string), typeof(object) });

        private static bool TryFrame(string loc, string key, out string frame)
            => DebugToolText.TryFind("QudL10n.RightPanelLog.LOC-" + loc, key, out frame);

        private static TextBuilder DepthRow(TextBuilder output, int depth, List<MutationEntry> mutations)
        {
            if (!TryFrame("001525", "Depth", out string frame))
                return output.Compound('[', '\n').Append(depth).Append("]: ").AppendRange(mutations.Select(mutation => mutation.Name), ", ");
            var names = mutations.Select(mutation => NativeParameterReplacers.StripRoundMarks(mutation.GetDisplayName())).ToList();
            return output.Compound(frame.StartReplace().SetArgument("depth", depth, Silent: true)
                .SetArgument("mutations", names, Silent: true).ToString(), '\n');
        }

        private static string MissingBiome(string prefix, string biome, string suffix)
            => TryFrame("001526", "Missing", out string frame)
                ? frame.StartReplace().SetArgument("biome", biome ?? "", Silent: true).ToString()
                : string.Concat(prefix, biome, suffix);

        private static string Distribution(string format, object[] args)
            => TryFrame("001527", "Distribution", out string frame)
                ? frame.StartReplace().SetArgument("biome", args[0] ?? "", Silent: true).SetArgument("covered", args[1], Silent: true)
                    .SetArgument("total", args[2], Silent: true).SetArgument("percent", args[3], Silent: true).ToString()
                : string.Format(format, args);

        private static string BiomeCount(string[] args)
            => DebugToolText.TryFind("QudL10n.DebugTools.BiomeDistribution", "Count", out string frame)
                ? frame.StartReplace().SetArgument("zone", PlaceText.PresentDecorated(args[1]), Silent: true)
                    .SetArgument("count", args[3], Silent: true).ToString()
                : string.Concat(args);

        private static string QuestLocation(string[] args)
            => TryFrame("001529", "Report", out string frame)
                ? frame.StartReplace().SetArgument("zone", args[1] ?? "", Silent: true)
                    .SetArgument("secret", string.IsNullOrEmpty(args[3]) ? "—" : args[3], Silent: true)
                    .SetArgument("quest", args[5] ?? "", Silent: true).ToString()
                : string.Concat(args);

        private static string MissingFaction(string prefix, string faction, string suffix)
            => TryFrame("001530", "Missing", out string frame)
                ? frame.StartReplace().SetArgument("faction", faction ?? "", Silent: true).ToString()
                : string.Concat(prefix, faction, suffix);

        private static string ReinforcementTimer(string format, object rounds)
            => TryFrame("001554", "Timer", out string frame) ? frame.StartReplace().SetArgument("rounds", rounds, Silent: true).ToString()
                : string.Format(format, rounds);

        private static string HamsaReport(string source)
            => source.StartsWith(HamsaHeader, StringComparison.Ordinal) && TryFrame("001556", "Hierarchy", out string frame)
                ? frame.StartReplace().SetArgument("hierarchy", source.Substring(HamsaHeader.Length), Silent: true).ToString()
                : source;

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(PsychicBiome), nameof(PsychicBiome.WishRootBiomes));
            yield return AccessTools.DeclaredMethod(typeof(BiomeManager), nameof(BiomeManager.DisplaySurfaceDistribution));
            yield return AccessTools.DeclaredMethod(typeof(FindASiteDynamicQuestManager), nameof(FindASiteDynamicQuestManager.DynamicQuestWhere));
            yield return AccessTools.DeclaredMethod(typeof(FactionEncounters), nameof(FactionEncounters.HandleFactionEncounterWish));
            yield return AccessTools.DeclaredMethod(typeof(ReclamationSystem), nameof(ReclamationSystem.WishTimer));
            yield return AccessTools.DeclaredMethod(typeof(GolemHamsaSelection), nameof(GolemHamsaSelection.WishList));
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            switch (original.Name)
            {
                case nameof(PsychicBiome.WishRootBiomes):
                    BindDepthRow(code);
                    break;
                case nameof(BiomeManager.DisplaySurfaceDistribution):
                    BindCall(code, "No biome by name '", ConcatThree, nameof(MissingBiome));
                    BindCall(code, "{0} biome: {1}/{2}, {3}%.", FormatArray, nameof(Distribution));
                    BindCall(code, "{{W|", ConcatArray, nameof(BiomeCount));
                    break;
                case nameof(FindASiteDynamicQuestManager.DynamicQuestWhere):
                    BindCall(code, "quest in ", ConcatArray, nameof(QuestLocation));
                    break;
                case nameof(FactionEncounters.HandleFactionEncounterWish):
                    BindCall(code, "No members found for '", ConcatThree, nameof(MissingFaction));
                    break;
                case nameof(ReclamationSystem.WishTimer):
                    BindCall(code, "Turns until nephal arrives: {0}", FormatOne, nameof(ReinforcementTimer));
                    break;
                case nameof(GolemHamsaSelection.WishList):
                    var clipboard = AccessTools.DeclaredMethod(typeof(ClipboardHelper), nameof(ClipboardHelper.SetClipboardData), new[] { typeof(string) });
                    int copy = code.FindIndex(op => op.Calls(clipboard));
                    if (copy > 0 && code[copy - 1].opcode == OpCodes.Dup)
                        code.Insert(copy + 1, CodeInstruction.Call(typeof(WorldReportDisplayPatch), nameof(HamsaReport)));
                    break;
            }
            return code;
        }

        private static void BindCall(List<CodeInstruction> code, string literal, MethodInfo formatter, string adapter)
        {
            int anchor = code.FindIndex(op => op.LoadsConstant(literal));
            int site = anchor < 0 ? -1 : code.FindIndex(anchor + 1, op => op.Calls(formatter));
            if (site >= 0)
                code[site].operand = AccessTools.DeclaredMethod(typeof(WorldReportDisplayPatch), adapter);
        }

        private static void BindDepthRow(List<CodeInstruction> code)
        {
            var compound = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.Compound), new[] { typeof(char), typeof(char) });
            var getMutations = AccessTools.DeclaredMethod(typeof(PsychicBiome), nameof(PsychicBiome.GetMutationsFor));
            var appendRange = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.AppendRange),
                new[] { typeof(IEnumerable<string>), typeof(string) });
            int sep = code.FindIndex(op => op.LoadsConstant("]: "));
            if (sep < 8 || !code[sep - 5].Calls(compound) || !code[sep + 6].Calls(getMutations)
                || !code[sep + 17].LoadsConstant(", ") || !code[sep + 18].Calls(appendRange))
                return;

            // Keep the original builder, depth and biome lookup. Drop the stock selector with its internal branch.
            code.RemoveRange(sep + 7, 12);
            code.Insert(sep + 7, CodeInstruction.Call(typeof(WorldReportDisplayPatch), nameof(DepthRow)));
            code.RemoveRange(sep - 1, 5);
            code.RemoveRange(sep - 7, 3);
        }
    }

    [HarmonyPatch]
    internal static class FactoryAndStatisticsDisplayPatch
    {
        private static readonly MethodInfo AppendText = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(string) });
        private static readonly MethodInfo AppendInt = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(int) });
        private static readonly MethodInfo AppendChar = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(char) });

        private static bool TryFrame(string loc, string key, out string frame)
            => DebugToolText.TryFind("QudL10n.RightPanelLog.LOC-" + loc, key, out frame);

        private static string MissingBlueprint(string prefix, string blueprint, string suffix)
            => TryFrame("000956", "Statement", out string frame)
                ? frame.StartReplace().SetArgument("blueprint", blueprint ?? "", Silent: true).ToString()
                : string.Concat(prefix, blueprint, suffix);

        private static string BlueprintXml(string xml)
            => TryFrame("000957", "Statement", out string frame) ? frame.StartReplace().SetArgument("xml", xml, Silent: true).ToString() : xml;

        private static TextBuilder PoolRow(TextBuilder output, string part, int count, int capacity)
            => TryFrame("000958", "Row", out string frame)
                ? output.Compound(frame.StartReplace().SetArgument("part", part, Silent: true)
                    .SetArgument("count", count, Silent: true).SetArgument("capacity", capacity, Silent: true).ToString(), '\n')
                : output.Compound(part, '\n').Append(": ").Append(count).Append('/').Append(capacity);

        private static TextBuilder EventRow(TextBuilder output, string name, int frequency)
            => TryFrame("000835", "Event", out string frame)
                ? output.Append(frame.StartReplace().SetArgument("event", name, Silent: true)
                    .SetArgument("frequency", frequency, Silent: true).ToString()).Append('\n')
                : output.Append(name).Append(": ").Append(frequency).Append('\n');

        private static TextBuilder EventTotal(TextBuilder output, int count)
            => TryFrame("000835", "Total", out string frame)
                ? output.Append(frame.StartReplace().SetArgument("count", count, Silent: true).ToString())
                : output.Append("(total tracked: ").Append(count).Append(')');

        private static string StatName(string name)
            => CharacterSheetText.StatName(name) ?? NativeParameterReplacers.SaveStatName(name) ?? "";

        private static TextBuilder StatHeader(TextBuilder output, string name)
            => TryFrame("000993", "Stat", out string frame)
                ? output.Append(frame.StartReplace().SetArgument("stat", StatName(name), Silent: true).ToString())
                : output.Append(name).Append(':');

        private static TextBuilder StatRow(TextBuilder output, Statistic.StatShift shift)
        {
            if (TryFrame("000993", "Shift", out string frame))
                return output.Append(frame.StartReplace().SetArgument("amount", (shift.Amount > 0 ? "+" : "") + shift.Amount, Silent: true)
                    .SetArgument("source", shift.DisplayName ?? "", Silent: true).ToString());
            output.Append("  ");
            if (shift.Amount > 0)
                output.Append('+');
            return output.Append(shift.Amount).Append(" from ").Append(shift.DisplayName);
        }

        private static string StatChange(string format, object[] args)
        {
            bool update = args.Length == 6;
            string loc = update ? "014444" : format.StartsWith("DEBUG: NEW ", StringComparison.Ordinal) ? "014442" : "014443";
            if (!TryFrame(loc, "Statement", out string frame))
                return string.Format(format, args);
            var text = frame.StartReplace().SetArgument("owner", args[0] ?? "", Silent: true)
                .SetArgument("stat", StatName(args[1]?.ToString()), Silent: true).SetArgument("source", args[^1] ?? "", Silent: true);
            if (update)
                text.SetArgument("old", args[2], Silent: true).SetArgument("new", args[3], Silent: true).SetArgument("change", args[4], Silent: true);
            else
                text.SetArgument("amount", args[2], Silent: true);
            return text.ToString();
        }

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(Event), nameof(Event.ShowTopEvents));
            yield return AccessTools.DeclaredMethod(typeof(GameObjectFactory), nameof(GameObjectFactory.HandleBlueprintXML));
            yield return AccessTools.DeclaredMethod(typeof(GameObjectFactory), nameof(GameObjectFactory.PartPoolWish));
            yield return AccessTools.DeclaredMethod(typeof(StatWishHandler), nameof(StatWishHandler.ShowStatShifts));
            yield return AccessTools.DeclaredMethod(typeof(Statistic), nameof(Statistic.AddShift));
            yield return AccessTools.DeclaredMethod(typeof(Statistic), nameof(Statistic.RemoveShift));
            yield return AccessTools.DeclaredMethod(typeof(Statistic), nameof(Statistic.UpdateShift));
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            switch (original.Name)
            {
                case nameof(Event.ShowTopEvents):
                    BindEventReport(code);
                    break;
                case nameof(GameObjectFactory.HandleBlueprintXML):
                    var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
                    var replace = AccessTools.DeclaredMethod(typeof(string), nameof(string.Replace), new[] { typeof(string), typeof(string) });
                    int missing = code.FindIndex(op => op.LoadsConstant("\" found."));
                    if (missing >= 0 && code[missing + 1].Calls(concat))
                        Replace(code, missing + 1, nameof(MissingBlueprint));
                    int escape = code.FindIndex(op => op.LoadsConstant("^^"));
                    if (escape >= 1 && code[escape - 1].LoadsConstant("^") && code[escape + 1].Calls(replace))
                        code.Insert(escape + 2, CodeInstruction.Call(typeof(FactoryAndStatisticsDisplayPatch), nameof(BlueprintXml)));
                    break;
                case nameof(GameObjectFactory.PartPoolWish):
                    BindPoolReport(code);
                    break;
                case nameof(StatWishHandler.ShowStatShifts):
                    BindStatReport(code);
                    break;
                default:
                    var format = AccessTools.DeclaredMethod(typeof(string), nameof(string.Format), new[] { typeof(string), typeof(object[]) });
                    var emit = AccessTools.DeclaredMethod(typeof(MessageQueue), nameof(MessageQueue.Add), new[] { typeof(string) });
                    int heading = code.FindIndex(op => op.operand is string anchor && anchor.StartsWith("DEBUG: ", StringComparison.Ordinal)
                        && anchor.Contains("STAT SHIFT", StringComparison.Ordinal));
                    int site = heading < 0 ? -1 : code.FindIndex(heading + 1, op => op.Calls(format));
                    if (site >= 0 && code[site + 1].Calls(emit))
                        Replace(code, site, nameof(StatChange));
                    break;
            }
            return code;
        }

        private static void BindEventReport(List<CodeInstruction> code)
        {
            int row = code.FindIndex(op => op.LoadsConstant(": "));
            if (row >= 1 && code[row - 1].Calls(AppendText) && code[row + 1].Calls(AppendText) && code[row + 4].Calls(AppendInt)
                && code[row + 5].LoadsConstant("\n") && code[row + 6].Calls(AppendText))
                Replace(code, row + 6, nameof(EventRow), row - 1, row, row + 1, row + 4, row + 5);
            int total = code.FindIndex(op => op.LoadsConstant("(total tracked: "));
            if (total >= 0 && code[total + 1].Calls(AppendText) && code[total + 4].Calls(AppendInt)
                && code[total + 5].LoadsConstant(")") && code[total + 6].Calls(AppendText))
                Replace(code, total + 6, nameof(EventTotal), total, total + 1, total + 4, total + 5);
        }

        private static void BindPoolReport(List<CodeInstruction> code)
        {
            var compound = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.Compound), new[] { typeof(string), typeof(char) });
            int row = code.FindIndex(op => op.Calls(compound));
            if (row >= 1 && code[row - 1].LoadsConstant(10) && code[row + 1].LoadsConstant(": ") && code[row + 2].Calls(AppendText)
                && code[row + 6].Calls(AppendInt) && code[row + 7].LoadsConstant(47) && code[row + 8].Calls(AppendChar)
                && code[row + 12].Calls(AppendInt))
                Replace(code, row + 12, nameof(PoolRow), row - 1, row, row + 1, row + 2, row + 6, row + 7, row + 8);
        }

        private static void BindStatReport(List<CodeInstruction> code)
        {
            int header = code.FindIndex(op => op.LoadsConstant(":"));
            if (header >= 3 && code[header - 3].Calls(AppendText) && code[header - 2].opcode == OpCodes.Pop
                && code[header + 1].Calls(AppendText) && code[header + 2].opcode == OpCodes.Pop)
                Replace(code, header - 3, nameof(StatHeader), header - 1, header, header + 1, header + 2);
            int start = code.FindIndex(op => op.LoadsConstant("  "));
            var display = AccessTools.DeclaredField(typeof(Statistic.StatShift), nameof(Statistic.StatShift.DisplayName));
            int source = start < 0 ? -1 : code.FindIndex(start + 1, op => op.LoadsField(display));
            if (source > start && code[source - 1].IsLdloc()
                && code[source - 1].operand is LocalBuilder local && local.LocalType == typeof(Statistic.StatShift)
                && code[source + 1].Calls(AppendText) && code.Skip(start + 1).Take(source - start).Any(op => op.LoadsConstant(" from ")))
            {
                code[start].opcode = OpCodes.Ldloc;
                code[start].operand = local;
                Replace(code, source + 1, nameof(StatRow), Enumerable.Range(start + 1, source - start).ToArray());
            }
        }

        private static void Replace(List<CodeInstruction> code, int index, string adapter, params int[] remove)
        {
            foreach (int site in remove)
            {
                code[site].opcode = OpCodes.Nop;
                code[site].operand = null;
            }
            code[index].opcode = OpCodes.Call;
            code[index].operand = AccessTools.DeclaredMethod(typeof(FactoryAndStatisticsDisplayPatch), adapter);
        }
    }

    [HarmonyPatch]
    internal static class AudioDiagnosticsDisplayPatch
    {
        internal const string Scope = "QudL10n.RightPanelLog.AudioDiagnostics";

        private static bool TryReport(out string frame)
            => DebugToolText.TryFind(Scope, "Report", out frame) && DebugToolText.TryFind(Scope, "Row", out _);

        private static string Header(string format, object count)
            => TryReport(out _) ? "" : string.Format(format, count);

        private static string Row(SoundRequestLog request)
        {
            if (!DebugToolText.TryFind(Scope, "Report", out _) || !DebugToolText.TryFind(Scope, "Row", out string frame))
                return request.ToString();
            string type = request.Type switch
            {
                SoundRequest.SoundRequestType.Sound => "声音",
                SoundRequest.SoundRequestType.Spatial => "空间音效",
                SoundRequest.SoundRequestType.Music => "音乐",
                SoundRequest.SoundRequestType.Interface => "界面音效",
                _ => request.Type.ToString(),
            };
            return NativeParameterReplacers.StripRoundMarks(frame.StartReplace()
                .SetArgument("time", request.timePlayed.ToString("#.###"), Silent: true)
                .SetArgument("clip", request.Clip ?? "", Silent: true)
                .SetArgument("type", type, Silent: true).SetArgument("channel", request.Channel ?? "", Silent: true)
                .SetArgument("volume", request.Volume.ToString(), Silent: true).SetArgument("lowPass", request.LowPass.ToString(), Silent: true)
                .SetArgument("pitch", request.Pitch.ToString(), Silent: true).SetArgument("variance", request.PitchVariance.ToString(), Silent: true)
                .SetArgument("crossfade", request.Crossfade ? "开" : "关", Silent: true)
                .SetArgument("duration", request.CrossfadeDuration.ToString(), Silent: true)
                .SetArgument("effect", request.Effect.ToString(), Silent: true).SetArgument("position", request.Cell.ToString(), Silent: true).ToString());
        }

        private static string Report(TextBuilder output, int count)
        {
            string native = output.ToString();
            return TryReport(out string frame)
                ? frame.StartReplace().SetArgument("count", count, Silent: true)
                    .SetArgument("rows", native.TrimEnd('\r', '\n'), Silent: true).ToString()
                : native;
        }

        private static string AssetFailure(string asset, string suffix)
            => DebugToolText.TryFind(Scope, suffix == " (missing)" ? "Missing" : "Invalid", out string frame)
                ? frame.StartReplace().SetArgument("asset", asset ?? "", Silent: true).ToString() : asset + suffix;

        private static string AssetPlayed(string asset)
            => DebugToolText.TryFind(Scope, "Played", out string frame)
                ? frame.StartReplace().SetArgument("asset", asset ?? "", Silent: true).ToString() : asset;

        private static string Track(string channel, string delimiter, string track)
            => TrackText("PlayingTrack", channel, track, string.Concat(channel, delimiter, track));

        private static string MissingTrack(string channel, string delimiter, string track, string suffix)
            => TrackText("MissingTrack", channel, track, string.Concat(channel, delimiter, track, suffix));

        private static string TrackText(string key, string channel, string track, string native)
            => DebugToolText.TryFind(Scope, key, out string frame)
                ? frame.StartReplace().SetArgument("channel", channel ?? "", Silent: true).SetArgument("track", track ?? "", Silent: true).ToString()
                : native;

        private static IEnumerable<MethodBase> TargetMethods()
        {
            var sound = typeof(SoundManager);
            yield return AccessTools.DeclaredMethod(sound, nameof(SoundManager.ShowSoundLog), new[] { typeof(string) });
            foreach (string name in new[] { nameof(SoundManager.SetChannelTrack), nameof(SoundManager._PlaySound), nameof(SoundManager._PlayWorldSound) })
                yield return AccessTools.AsyncMoveNext(AccessTools.DeclaredMethod(sound, name));
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            if (original.DeclaringType == typeof(SoundManager))
            {
                var format = AccessTools.DeclaredMethod(typeof(string), nameof(string.Format), new[] { typeof(string), typeof(object) });
                var toString = AccessTools.DeclaredMethod(typeof(object), nameof(ToString));
                int header = code.FindIndex(op => op.LoadsConstant("Log of last {0} sounds:\n\n"));
                int row = code.FindIndex(1, op => op.Calls(toString));
                int popup = code.FindIndex(op => op.operand is MethodInfo method && method.DeclaringType == typeof(Popup) && method.Name == nameof(Popup.Show));
                int report = popup < 0 ? -1 : popup - ((MethodInfo)code[popup].operand).GetParameters().Length;
                if (header >= 0 && code[header + 3].Calls(format) && row > header && report > row && code[report].Calls(toString)
                    && code[row - 1].operand is LocalBuilder local && local.LocalType == typeof(SoundRequestLog))
                {
                    Replace(code[header + 3], nameof(Header));
                    Replace(code[row], nameof(Row));
                    Replace(code[report], nameof(Report));
                    code.Insert(report, new CodeInstruction(OpCodes.Ldloc_0));
                }
                return code;
            }

            bool music = original.DeclaringType.Name.StartsWith("<SetChannelTrack>", StringComparison.Ordinal);
            var concatPair = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var concatTrack = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var concatMissing = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string), typeof(string) });
            for (int i = code.Count - 1; i >= 4; i--)
            {
                if (code[i].operand is not MethodInfo method || method.DeclaringType != typeof(MessageQueue)
                    || method.Name != nameof(MessageQueue.AddPlayerMessage) || method.GetParameters().Length != 3)
                    continue;
                int text = i - 3;
                if (music && code[text].Calls(concatMissing) && code[text - 1].LoadsConstant(" (Wasn't found)"))
                    Replace(code[text], nameof(MissingTrack));
                else if (music && code[text].Calls(concatTrack) && code[text - 3].LoadsConstant(": "))
                    Replace(code[text], nameof(Track));
                else if (!music && code[text].Calls(concatPair) && code[text - 1].operand is " (missing)" or " (invalid)")
                    Replace(code[text], nameof(AssetFailure));
                else if (!music && code[text].operand is FieldInfo field && field.DeclaringType == original.DeclaringType && field.Name == "Name")
                    code.Insert(text + 1, CodeInstruction.Call(typeof(AudioDiagnosticsDisplayPatch), nameof(AssetPlayed)));
            }
            return code;
        }

        private static void Replace(CodeInstruction site, string method)
        {
            site.opcode = OpCodes.Call;
            site.operand = AccessTools.DeclaredMethod(typeof(AudioDiagnosticsDisplayPatch), method);
        }
    }

    [HarmonyPatch]
    internal static class PopulationToolDisplayPatch
    {
        private const string Generation = "QudL10n.DebugTools.Population";
        private const string Finder = "QudL10n.DebugTools.BlueprintFinder";

        private static string Failure(string prefix, string value, string suffix)
        {
            bool input = prefix == "'";
            string scope = input ? "QudL10n.RightPanelLog.LOC-000472" : "QudL10n.RightPanelLog.LOC-000473";
            return DebugToolText.TryFind(scope, "Statement", out string template)
                ? template.StartReplace().SetArgument(input ? "input" : "table", value, Silent: true).ToString()
                : string.Concat(prefix, value, suffix);
        }

        private static string Progress(string table, object percent, string fallback)
            => DebugToolText.TryFind(Generation, "Progress", out string template)
                ? template.StartReplace().SetArgument("table", table, Silent: true).SetArgument("percent", percent, Silent: true).ToString()
                : fallback;

        private static string Partial(string format, object table, object percent)
            => Progress((string)table, percent, string.Format(format, table, percent));

        private static string Finished(string prefix, string table, string suffix)
            => Progress(table, 100, string.Concat(prefix, table, suffix));

        private static string TableStatus(string prefix, string table, string suffix)
            => DebugToolText.TryFind(Finder, prefix == "Analyzing " ? "Analyze" : "Fabricate", out string template)
                ? template.StartReplace().SetArgument("table", table, Silent: true).ToString()
                : string.Concat(prefix, table, suffix);

        private static string LoadingLabel(string value) => DebugToolText.Literal(Finder, value);

        private static string AppendDetails(string heading, string native, int detailLength)
        {
            string details = native[^detailLength..];
            const string mark = CombatNoticeText.Mark;
            return heading.EndsWith(mark, StringComparison.Ordinal) ? heading[..^mark.Length] + details + mark : heading + details;
        }

        private static string GenerateReport(string native, int detailLength, string table, int count)
        {
            if (!DebugToolText.TryFind(Generation, detailLength == 0 ? "NoResults" : "Results", out string text))
                return native;
            var heading = text.StartReplace().SetArgument("table", table, Silent: true);
            return detailLength == 0 ? heading.ToString()
                : AppendDetails(heading.SetArgument("count", count, Silent: true).ToString(), native, detailLength);
        }

        private static string FindReport(string native, int detailLength, string blueprint, bool exists)
        {
            if (!DebugToolText.TryFind(Finder, detailLength == 0 ? "None" : "Found", out string text))
                return native;
            string result = text.StartReplace().SetArgument("blueprint", blueprint, Silent: true).ToString();
            if (detailLength != 0)
                result = AppendDetails(result, native, detailLength);
            if (!exists && DebugToolText.TryFind(Finder, "MissingBlueprint", out string warning))
                result = warning.StartReplace().SetArgument("blueprint", blueprint, Silent: true).ToString() + "\n" + result;
            return result;
        }

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(PopulationManager), "WishGenerate");
            yield return AccessTools.DeclaredMethod(typeof(PopulationManager), "WishFindBlueprint");
            yield return AccessTools.DeclaredMethod(typeof(PopulationManager), "RequireSemanticTables");
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original, ILGenerator generator)
        {
            var code = instructions.ToList();
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            bool generate = original.Name == "WishGenerate", find = original.Name == "WishFindBlueprint";
            for (int i = 1; i < code.Count; i++)
            {
                if (!code[i].Calls(concat))
                    continue;
                if (generate && code[i - 1].operand is "' is not a valid integer." or "' could be resolved.")
                    code[i].operand = AccessTools.DeclaredMethod(typeof(PopulationToolDisplayPatch), nameof(Failure));
                else if (generate && code[i - 1].LoadsConstant(" 100%..."))
                    code[i].operand = AccessTools.DeclaredMethod(typeof(PopulationToolDisplayPatch), nameof(Finished));
                else if (!generate && i >= 3 && code[i - 1].LoadsConstant("...") && code[i - 3].operand is "Analyzing " or "Fabricating ")
                    code[i].operand = AccessTools.DeclaredMethod(typeof(PopulationToolDisplayPatch), nameof(TableStatus));
            }
            if (generate)
            {
                var format = AccessTools.DeclaredMethod(typeof(string), nameof(string.Format), new[] { typeof(string), typeof(object), typeof(object) });
                int progress = code.FindIndex(op => op.LoadsConstant("Generating {0} {1}%..."));
                if (progress >= 0 && code[progress + 4].Calls(format))
                    code[progress + 4].operand = AccessTools.DeclaredMethod(typeof(PopulationToolDisplayPatch), nameof(Partial));
            }
            else if (find && code[0].LoadsConstant("Fabricating semantic tables..."))
                code.Insert(1, CodeInstruction.Call(typeof(PopulationToolDisplayPatch), nameof(LoadingLabel)));

            if (generate || find)
            {
                var length = AccessTools.PropertyGetter(typeof(System.Text.StringBuilder), nameof(System.Text.StringBuilder.Length));
                int heading = code.FindIndex(op => op.LoadsConstant(generate ? "The population '" : "The blueprint '"));
                int size = heading < 4 ? -1 : code.FindLastIndex(heading - 1, 4, op => op.Calls(length));
                int clipboard = code.FindIndex(op => op.operand is MethodInfo method && method.DeclaringType == typeof(ClipboardHelper)
                    && method.Name == nameof(ClipboardHelper.SetClipboardData));
                if (size < 0 || clipboard < size || code[clipboard - 1].opcode != OpCodes.Dup)
                    return code;
                var detail = generator.DeclareLocal(typeof(int));
                var arguments = new List<CodeInstruction> { new CodeInstruction(OpCodes.Ldloc, detail) };
                if (generate)
                {
                    arguments.Add(new CodeInstruction(OpCodes.Ldloc_3));
                    arguments.Add(new CodeInstruction(OpCodes.Ldloc_2));
                }
                else
                {
                    var contains = AccessTools.DeclaredMethod(typeof(Dictionary<string, GameObjectBlueprint>), nameof(Dictionary<string, GameObjectBlueprint>.ContainsKey));
                    int lookup = code.FindIndex(size + 1, op => op.Calls(contains));
                    if (lookup < 0 || lookup >= clipboard)
                        return code;
                    var exists = generator.DeclareLocal(typeof(bool));
                    arguments.Add(new CodeInstruction(OpCodes.Ldarg_0));
                    arguments.Add(new CodeInstruction(OpCodes.Ldloc, exists));
                    code.InsertRange(lookup + 1, new[] { new CodeInstruction(OpCodes.Dup), new CodeInstruction(OpCodes.Stloc, exists) });
                    clipboard += 2;
                }
                arguments.Add(CodeInstruction.Call(typeof(PopulationToolDisplayPatch), generate ? nameof(GenerateReport) : nameof(FindReport)));
                code.InsertRange(clipboard + 1, arguments);
                code.InsertRange(size + 1, new[] { new CodeInstruction(OpCodes.Dup), new CodeInstruction(OpCodes.Stloc, detail) });
            }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class DebugStatusDisplayPatch
    {
        private const string Reports = "QudL10n.DebugTools.Reports";
        private const string Wishes = "QudL10n.DebugTools.WishAndVariables";
        private static readonly HashSet<string> ReportLabels = new(StringComparer.Ordinal)
        {
            "Hotloading game configuration...", "Ok", "Sonnet Test", "Reloading strings, please wait...",
            "Reload complete!", "Testing all replacers... please wait, this will take a second...",
            "Testing lang replacers... please wait, this will take a second...", "Temporarily Disabled",
        };
        private static readonly HashSet<string> WishLabels = new(StringComparer.Ordinal)
        {
            "Your wish is my command!", "Loading wish commands", "Testing replacers...",
        };

        private static string Report(string source) => DebugToolText.Literal(Reports, source);
        private static string Wish(string source) => DebugToolText.Literal(Wishes, source);

        private static string Connection(ZoneConnection connection)
            => connection.GetType() == typeof(ZoneConnection) && connection.Object == null
                && DebugToolText.TryFind(Reports, "NoConnectionObject", out string template)
                ? NativeParameterReplacers.StripRoundMarks(template.StartReplace()
                    .SetArgument("type", connection.Type ?? "", Silent: true).ToString())
                : connection.ToString();

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(MarkovCorpusGeneratorView), nameof(MarkovCorpusGeneratorView.OnCommand));
            yield return AccessTools.AsyncMoveNext(AccessTools.DeclaredMethod(typeof(HistoryTestView), nameof(HistoryTestView.OnCommand)));
            yield return AccessTools.DeclaredMethod(typeof(EskhindSonnetBook), nameof(EskhindSonnetBook.TestSonnet));
            yield return AccessTools.DeclaredMethod(typeof(WishManager), nameof(WishManager.AskWish));
            yield return AccessTools.DeclaredMethod(typeof(WishManager), nameof(WishManager.Rewish));
            yield return AccessTools.DeclaredMethod(typeof(VariableReplacers), nameof(VariableReplacers.WishTest), new[] { typeof(bool) });
            yield return AccessTools.DeclaredMethod(typeof(ZoneManager), nameof(ZoneManager.GenerateZone));
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            if (original.DeclaringType == typeof(ZoneManager))
            {
                var toString = AccessTools.DeclaredMethod(typeof(object), nameof(ToString));
                for (int i = 1; i < code.Count - 6; i++)
                {
                    if (code[i - 1].operand is LocalBuilder local && local.LocalType == typeof(ZoneConnection)
                        && code[i].Calls(toString) && code[i + 6].operand is MethodInfo call
                        && call.DeclaringType == typeof(ScreenBuffer) && call.Name == nameof(ScreenBuffer.Write))
                    {
                        code[i].opcode = OpCodes.Call;
                        code[i].operand = AccessTools.DeclaredMethod(typeof(DebugStatusDisplayPatch), nameof(Connection));
                    }
                }
                return code;
            }

            bool wish = original.DeclaringType == typeof(WishManager) || original.DeclaringType == typeof(VariableReplacers);
            var labels = wish ? WishLabels : ReportLabels;
            for (int i = code.Count - 1; i >= 0; i--)
                if (code[i].opcode == OpCodes.Ldstr && code[i].operand is string label && labels.Contains(label))
                    code.Insert(i + 1, CodeInstruction.Call(typeof(DebugStatusDisplayPatch), wish ? nameof(Wish) : nameof(Report)));
            return code;
        }
    }

    [HarmonyPatch]
    internal static class PerformanceDisplayPatch
    {
        private const string Scope = "QudL10n.DebugTools.Performance";
        private static readonly Dictionary<string, string> Renderers = new(StringComparer.Ordinal)
        {
            ["Frame: "] = nameof(Frame), ["Objects Created: "] = nameof(Counter), ["Rendered Objects: "] = nameof(Counter),
            ["FPS: "] = nameof(Counter), ["Sampling "] = nameof(Sampling),
        };

        private static string Frame(string[] values)
            => DebugToolText.TryFind(Scope, "Frame", out string template)
                ? NativeParameterReplacers.StripRoundMarks(template.StartReplace().SetArgument("frame", values[1], Silent: true)
                    .SetArgument("collections", values[3], Silent: true).SetArgument("bytes", values[5], Silent: true).ToString())
                : string.Concat(values);

        private static string Counter(string prefix, string value)
        {
            string key = prefix == "FPS: " ? "Rate" : prefix == "Objects Created: " ? "Created" : "Rendered";
            return DebugToolText.TryFind(Scope, key, out string template)
                ? NativeParameterReplacers.StripRoundMarks(template.StartReplace()
                    .SetArgument(key == "Rate" ? "fps" : "count", value, Silent: true).ToString())
                : prefix + value;
        }

        private static string Sampling(string prefix, string blueprint, string suffix)
            => DebugToolText.TryFind(Scope, "Sampling", out string template)
                ? template.StartReplace().SetArgument("blueprint", blueprint, Silent: true).ToString()
                : string.Concat(prefix, blueprint, suffix);

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(XRLCore), nameof(XRLCore.RenderBase));
            yield return AccessTools.DeclaredMethod(typeof(Brain), "WriteFeelingSamples");
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            string renderer = null;
            foreach (var op in instructions)
            {
                if (op.opcode == OpCodes.Ldstr && Renderers.TryGetValue((string)op.operand, out string method))
                    renderer = method;
                else if (renderer != null && op.operand is MethodInfo concat && concat.DeclaringType == typeof(string)
                    && concat.Name == nameof(string.Concat))
                {
                    op.operand = AccessTools.DeclaredMethod(typeof(PerformanceDisplayPatch), renderer);
                    renderer = null;
                }
                yield return op;
            }
        }
    }

    [HarmonyPatch]
    internal static class ErrorPopupCaptionPatch
    {
        private const string Scope = "QudL10n.RightPanelLog.LOC-";
        private const string WishScope = "QudL10n.DebugTools.WishAndVariables";
        private const string Error = "{{R|Error}}";

        private static string Caption(string source, string scope, string key)
            => DebugToolText.TryFind(scope, key, out string text) ? text : source;

        private static string ModCaption(string source, ModInfo mod)
            => DebugToolText.TryFind(Scope + "000078", "ModError", out string text)
                ? (mod?.DisplayTitle is string title ? title + " " + text : text) : source;

        private static IEnumerable<MethodBase> TargetMethods()
        {
            var metrics = typeof(MetricsManager);
            yield return AccessTools.DeclaredMethod(metrics, nameof(MetricsManager.LogModError), new[] { typeof(ModInfo), typeof(object) });
            yield return AccessTools.DeclaredMethod(metrics, nameof(MetricsManager.LogError), new[] { typeof(string) });
            yield return AccessTools.DeclaredMethod(metrics, nameof(MetricsManager.LogError), new[] { typeof(string), typeof(string) });
            yield return AccessTools.DeclaredMethod(metrics, nameof(MetricsManager.LogError), new[] { typeof(string), typeof(Exception) });
            yield return AccessTools.DeclaredMethod(metrics, nameof(MetricsManager.LogException), new[] { typeof(string), typeof(Exception), typeof(string) });
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            if (original.Name == nameof(MetricsManager.LogModError))
            {
                int tail = code.FindIndex(op => op.LoadsConstant(" " + Error));
                if (tail >= 0 && code[tail + 1].operand is MethodInfo concat && concat.DeclaringType == typeof(string)
                    && concat.Name == nameof(string.Concat))
                    code.InsertRange(tail + 2, new[] { new CodeInstruction(OpCodes.Ldarg_0),
                        CodeInstruction.Call(typeof(ErrorPopupCaptionPatch), nameof(ModCaption)) });
                return code;
            }

            var parameters = original.GetParameters();
            var (scope, key) = original.Name == nameof(MetricsManager.LogException) ? (Scope + "000087", "LoggedException")
                : parameters.Length == 1 ? (WishScope, Error)
                : parameters[1].ParameterType == typeof(Exception) ? (Scope + "000085", "ExceptionError")
                : (Scope + "000083", "StackError");
            int caption = code.FindIndex(op => op.LoadsConstant(Error));
            if (caption >= 0)
                code.InsertRange(caption + 1, new[] { new CodeInstruction(OpCodes.Ldstr, scope), new CodeInstruction(OpCodes.Ldstr, key),
                    CodeInstruction.Call(typeof(ErrorPopupCaptionPatch), nameof(Caption)) });
            return code;
        }
    }

    internal static class MapEditorText
    {
        internal const string Scope = "QudL10n.DebugTools.MapEditor";
        internal const string Menus = "QudL10n.DebugTools.MapEditorMenus";
        internal const string Buttons = "QudL10n.DebugTools.CommonDialogButton";

        private static string Find(string scope, string source)
            => QuestText.IsChinese && source != null && ScopedStringLoadPatch.TryGet(scope, source, out string translated) ? translated : source;

        internal static string Label(string source) => Find(Scope, source);
        internal static string MenuLabel(string source) => Find(Menus, source);
        internal static string Button(string source) => Find(Buttons, source);
    }

    [HarmonyPatch]
    internal static class MapEditorLabelPatch
    {
        private static readonly string[] Methods = {
            "GetBrushText", "SetBrush", "UpdateHoverXY", "UpdateSelectedXY", "UpdateTitle", "LoadMap",
            "NewButton", "Exit", "Save", "Test", "SaveAs", "SaveCallback", "Load", "LoadCallback", "SetMapID",
            "SetPartForContext", "AddPropertyForContext", "AddIntPropertyForContext", "RemovePropertyForContext", "SetOwnerInRegion",
        };
        private static readonly HashSet<string> Labels = new(StringComparer.Ordinal) {
            " objects", "{0}x{1} brush, {2} objects", "Brush: {0}", "Mouse Position: {0}, {1}",
            "Selected Cell: none", "Selected Cell: {0}, {1}", "Selected Cell: {0}, {1} - {2}, {3}",
            "Map Editor", "File does not exist.", "Create a new map?", "Are you sure you want to go back and lose any unsaved changes?",
            "Map saved!", "Save Map", "No map is loaded for testing.", "Starting test...", "Save Map As", "Load Map", "Map loaded!",
            "Define map ID", "New part:", "Define property name and value", "Invalid property value. Value must be an integer.",
            "No properties defined.", "Choose a property to remove", "New owner:",
            "Reloading ObjectBlueprints.xml\nMay take a few seconds...", "There was an error while loading ObjectBlueprints.xml", "Working...",
        };

        private static IEnumerable<MethodBase> TargetMethods()
        {
            var view = typeof(MapEditorView);
            foreach (string method in Methods)
                yield return AccessTools.DeclaredMethod(view, method);
            yield return AccessTools.EnumeratorMoveNext(AccessTools.DeclaredMethod(view, "_ReloadBlueprints"));
            foreach (var type in view.GetNestedTypes(AccessTools.all).Prepend(view))
                foreach (var method in AccessTools.GetDeclaredMethods(type))
                    if (method.Name.StartsWith("<AddIntPropertyForContext>", StringComparison.Ordinal))
                        yield return method;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var op in instructions)
            {
                yield return op;
                if (op.opcode == OpCodes.Ldstr && op.operand is string source && Labels.Contains(source))
                    yield return CodeInstruction.Call(typeof(MapEditorText), nameof(MapEditorText.Label));
            }
        }
    }

    [HarmonyPatch]
    internal static class MapEditorMenuPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(MapEditorView), nameof(MapEditorView.OnEnter));
            yield return AccessTools.DeclaredMethod(typeof(MapEditorView), nameof(MapEditorView.UpdateRecent));
        }

        private static MenuItem ItemCaption(MenuItem item)
        {
            string caption = MapEditorText.MenuLabel(item.Text);
            if (caption != item.Text)
                item.transform.Find("Text").GetComponent<TMPro.TextMeshProUGUI>().text = caption;
            return item;
        }

        private static MenuBarButton BarCaption(MenuBarButton button)
        {
            string caption = MapEditorText.MenuLabel(button.Text);
            if (caption != button.Text)
                button.transform.Find("Text").GetComponent<TMPro.TextMeshProUGUI>().text = caption;
            return button;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var addItem = AccessTools.DeclaredMethod(typeof(Menu), nameof(Menu.addItem));
            var addMenu = AccessTools.DeclaredMethod(typeof(MenuBar), nameof(MenuBar.addMenu));
            var setText = AccessTools.DeclaredMethod(typeof(MenuItem), nameof(MenuItem.setText));
            bool recent = original.Name == nameof(MapEditorView.UpdateRecent);
            for (int i = 0; i < code.Count; i++)
            {
                var op = code[i];
                yield return op;
                if (recent)
                {
                    if (i > 0 && code[i - 1].LoadsConstant("No history") && (op.Calls(addItem) || op.Calls(setText)))
                        yield return CodeInstruction.Call(typeof(MapEditorMenuPatch), nameof(ItemCaption));
                }
                else if (op.Calls(addItem))
                    yield return CodeInstruction.Call(typeof(MapEditorMenuPatch), nameof(ItemCaption));
                else if (op.Calls(addMenu))
                    yield return CodeInstruction.Call(typeof(MapEditorMenuPatch), nameof(BarCaption));
            }
        }
    }

    [HarmonyPatch(typeof(MessageDialog), nameof(MessageDialog.show))]
    internal static class CommonDialogDefaultButtonPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var add = AccessTools.DeclaredMethod(typeof(MessageDialog), nameof(MessageDialog.addButton));
            for (int i = 0; i < code.Count; i++)
            {
                yield return code[i];
                if (i + 2 < code.Count && code[i].opcode == OpCodes.Ldstr && code[i + 2].Calls(add))
                    yield return CodeInstruction.Call(typeof(MapEditorText), nameof(MapEditorText.Button));
            }
        }
    }

    [HarmonyPatch]
    internal static class ClassicManualDisplayPatch
    {
        private const string Scope = "QudL10n.SystemUI.Manual";
        private static readonly HashSet<string> Labels = new(StringComparer.Ordinal)
        {
            "[ &WHelp Index&y ]", " [&W5&y or &WEnter&y] Back to Index ",
            " [&W>&y or &WEnter&y] Select Topic ", " [&W5&y] Exit Help ",
        };

        private static IEnumerable<MethodBase> TargetMethods() => new[]
        {
            AccessTools.DeclaredMethod(typeof(XRLManual), "RenderPage"),
            AccessTools.DeclaredMethod(typeof(XRLManual), "RenderIndex"),
        };

        private static string Label(string raw) => ClassicInterfaceText.Compact(Scope, raw);
        private static string Topic(string raw) => ClassicInterfaceText.Compact(Scope + ".Topic", raw);

        private static string Control(string prefix, string button, string suffix)
        {
            string key = suffix == "&y] Select Topic " ? "ChooseTopic" : "ExitHelp";
            string display = QuestText.IsChinese ? CharacterSheetText.Frame(Scope, key, ("button", button)) : null;
            return display == null ? string.Concat(prefix, button, suffix) : NativeParameterReplacers.StripRoundMarks(display);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var indexItem = AccessTools.PropertyGetter(typeof(List<string>), "Item");
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var patch = typeof(ClassicManualDisplayPatch);
            bool index = original.Name == "RenderIndex";
            for (int i = 0; i < code.Count; i++)
            {
                var op = code[i];
                if (index && i > 0 && op.Calls(concat)
                    && (code[i - 1].LoadsConstant("&y] Select Topic ") || code[i - 1].LoadsConstant("&y] Exit Help ")))
                    op.operand = AccessTools.DeclaredMethod(patch, nameof(Control));
                yield return op;
                if (op.opcode == OpCodes.Ldstr && op.operand is string raw && Labels.Contains(raw))
                    yield return CodeInstruction.Call(patch, nameof(Label));
                if (index ? op.Calls(indexItem) : i > 0 && op.IsLdarg(1) && code[i - 1].LoadsConstant("[ &W"))
                    yield return CodeInstruction.Call(patch, nameof(Topic));
            }
        }
    }

    [HarmonyPatch(typeof(XRLManual), "HandleTopicNode")]
    internal static class ManualTopicTitlePatch
    {
        private static void Prefix(XmlDataHelper xml, out (string Id, string Title) __state)
            => __state = QuestText.IsChinese ? (xml.GetAttribute("name"), xml.GetAttribute("DisplayName")) : default;

        private static void Postfix(XRLManual __instance, (string Id, string Title) __state)
        {
            // The stock reader has left the topic element when it tries to get DisplayName.
            if (!string.IsNullOrEmpty(__state.Id) && !string.IsNullOrEmpty(__state.Title)
                && __instance.Pages.TryGetValue(__state.Id, out var page))
                page.DisplayTopic = __state.Title;
        }
    }

    [HarmonyPatch]
    internal static class RestoreKeymapDisplayPatch
    {
        private static MethodBase TargetMethod()
            => AccessTools.AsyncMoveNext(AccessTools.DeclaredMethod(typeof(CommandBindingManager), nameof(CommandBindingManager.RestoreDefaults)));

        private static string Label(string raw) => ClassicInterfaceText.Compact("QudL10n.SystemUI.RestoreKeymap", raw);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var op in instructions)
            {
                yield return op;
                if (op.opcode == OpCodes.Ldstr && op.operand is "Selected Bind Set" or "Normal" or "HJKL")
                    yield return CodeInstruction.Call(typeof(RestoreKeymapDisplayPatch), nameof(Label));
            }
        }
    }

    [HarmonyPatch(typeof(FactionsScreen), nameof(FactionsScreen.Show))]
    internal static class ClassicFactionPagePatch
    {
        internal const string Scope = "QudL10n.DialogueFaction.LegacyReputation";
        private static readonly HashSet<string> Labels = new(StringComparer.Ordinal) {
            "< {{W|7}} Equipment | Quests {{W|9}} >", "[ {{W|Reputation}} ]", "{{W|Faction}}", "{{W|Reputation}}",
        };

        private static string Label(string raw) => ClassicInterfaceText.Compact(Scope, raw);

        private static string Page(string[] parts)
            => parts.Length == 5 && parts[0] == "< {{W|" && parts[2] == "}} Equipment | Quests {{W|" && parts[4] == "}} >"
                && ClassicInterfaceText.Find(Scope, "Page") is string frame
                ? NativeParameterReplacers.StripRoundMarks(frame.StartReplace()
                    .SetArgument("left", parts[1], Silent: true).SetArgument("right", parts[3], Silent: true).ToString())
                : string.Concat(parts);

        private static string Exit(string prefix, string key, string suffix)
            => ClassicInterfaceText.Find(Scope, "Exit") is string frame
                ? NativeParameterReplacers.StripRoundMarks(frame.StartReplace().SetArgument("cancel", key, Silent: true).ToString())
                : string.Concat(prefix, key, suffix);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var pack = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var triple = AccessTools.Method(typeof(string), nameof(string.Concat),
                new[] { typeof(string), typeof(string), typeof(string) });
            for (int i = 0; i < code.Count; i++)
            {
                var op = code[i];
                if (i >= 3 && op.Calls(pack) && code[i - 1].opcode == OpCodes.Stelem_Ref && code[i - 2].LoadsConstant("}} >"))
                    op.operand = AccessTools.Method(typeof(ClassicFactionPagePatch), nameof(Page));
                else if (i > 0 && op.Calls(triple) && code[i - 1].LoadsConstant("}} to exit "))
                    op.operand = AccessTools.Method(typeof(ClassicFactionPagePatch), nameof(Exit));
                yield return op;
                if (op.opcode == OpCodes.Ldstr && Labels.Contains((string)op.operand))
                    yield return CodeInstruction.Call(typeof(ClassicFactionPagePatch), nameof(Label));
            }
        }
    }

    [HarmonyPatch(typeof(FactionsScreen), nameof(FactionsScreen.GetHeaderMessage))]
    internal static class ClassicFactionHeaderPatch
    {
        private static void Postfix(ref string __result)
            => __result = ClassicInterfaceText.Find(ClassicFactionPagePatch.Scope, __result) ?? __result;
    }

    [HarmonyPatch]
    internal static class ClassicSidebarPatch
    {
        private const string Scope = "QudL10n.SystemUI.Sidebar";
        private const string DateScope = "QudL10n.LOC-010409";
        private const string DateKey = "{day} of {month}";
        private static readonly HashSet<string> Labels = new()
        {
            "HP: ", "unknown", "Dom: ", "&YST&y: &C", "&WAG&y: &C", "QN: ", "MS: ", "&RTO&y: &C",
            "&GWI&y: &C", "T: ", "&BIN&y: &C", "&MEG&y: &C", "AV: ", "DV: ", "MA: ", "XP: ", "<more...>",
        };

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.Method(typeof(Sidebar), nameof(Sidebar.Render)),
            AccessTools.DeclaredMethod(typeof(Sidebar), "RenderCurrentCellPopup"),
        };

        internal static string Label(string raw) => ClassicInterfaceText.Compact(Scope, raw);

        internal static void WriteDate(ScreenBuffer buffer)
        {
            string day = Calendar.GetDay();
            string frame = ClassicInterfaceText.Find(DateScope, DateKey);
            if (frame == null)
            {
                buffer.Write(day);
                buffer.Write(" of ");
                buffer.Write(Calendar.GetMonth());
                return;
            }
            string month = Calendar.GetMonth();
            buffer.Write(frame.Replace("{month}", month).Replace("{day}", day));
        }

        [HarmonyPriority(Priority.Last)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            if (original.Name == nameof(Sidebar.Render))
            {
                var day = AccessTools.Method(typeof(Calendar), nameof(Calendar.GetDay), Type.EmptyTypes);
                var month = AccessTools.Method(typeof(Calendar), nameof(Calendar.GetMonth), Type.EmptyTypes);
                var write = AccessTools.Method(typeof(ScreenBuffer), nameof(ScreenBuffer.Write),
                    new[] { typeof(string), typeof(bool), typeof(bool), typeof(bool), typeof(List<string>), typeof(int) });
                int start = code.FindIndex(op => op.Calls(day)) - 1;
                // Three stock Write(string) calls with the same receiver and default arguments.
                if (start >= 0 && start + 26 < code.Count && code[start].opcode == OpCodes.Ldarg_0
                    && code[start + 10].LoadsConstant(" of ") && code[start + 19].Calls(month)
                    && new[] { 7, 16, 25 }.All(offset => code[start + offset].Calls(write) && code[start + offset + 1].opcode == OpCodes.Pop)
                    && code.Skip(start + 1).Take(26).All(PlaceNameGenerationPatch.Unlabelled))
                {
                    code.RemoveRange(start + 1, 26);
                    code.Insert(start + 1, CodeInstruction.Call(typeof(ClassicSidebarPatch), nameof(WriteDate)));
                }
            }

            foreach (var op in code)
            {
                yield return op;
                if (op.opcode == OpCodes.Ldstr && op.operand is string key && Labels.Contains(key))
                    yield return CodeInstruction.Call(typeof(ClassicSidebarPatch), nameof(Label));
            }
        }
    }

    [HarmonyPatch(typeof(KeyMappingUI), nameof(KeyMappingUI.Show))]
    internal static class ClassicKeyMappingPatch
    {
        private const string Scope = "QudL10n.SystemUI.KeyMapping";
        private const string Confirm = "QudL10n.SystemUI.Confirm";
        private const string CategoryScope = "QudL10n.SystemUI.CommandCategory";
        private const string CommandScope = "QudL10n.RightPanelLog.KeyBinding";
        private const string FinalScope = "QudL10n.RightPanelLog.LOC-006322";
        private const string BindScope = "QudL10n.RightPanelLog.LOC-006325";
        private const string Remove = "Can not remove the last binding for ";
        private const string Clear = "Are you sure you want to clear this binding for {{C|";
        private const string Assign = "Press control to bind to {{C|";
        private const string Hint = " [{{W|";
        private const string Delete = "}}-Delete binding] ";
        private const string Defaults = "}}-Load defaults] ";

        private static readonly HashSet<string> Fixed = new()
        {
            "[ {{w|Control Mapping}} ]", "Loading...", " {{W|ESC}} - Exit ", "{{y|<none>}}", "{{K|<none>}}",
            " [{{W|Space}}-Assign] ", "{{W|<More...>}}", "Are you sure you want to override your bindings with the default?",
            "Would you like to save your changes?",
        };

        internal static string Label(string raw)
            => ClassicInterfaceText.Find(Confirm, raw) ?? ClassicInterfaceText.Compact(Scope, raw);

        internal static string Category(string raw) => ClassicInterfaceText.Compact(CategoryScope, raw);

        internal static string Command(string raw) => ClassicInterfaceText.Compact(CommandScope, raw);

        internal static string Compose(string prefix, string value, string suffix)
        {
            if (!QuestText.IsChinese)
                return string.Concat(prefix, value, suffix);
            var (scope, key, parameter) = prefix switch
            {
                Remove when suffix == "." => (FinalScope, "Final", "command"),
                Clear when suffix == "}}?" => (Scope, "ClearBinding", "command"),
                Assign when suffix == "}}" => (BindScope, "Binding", "command"),
                Hint when suffix == Delete => (Scope, "DeleteHint", "button"),
                Hint when suffix == Defaults => (Scope, "DefaultsHint", "button"),
                _ => (null, null, null),
            };
            if (scope == null || ClassicInterfaceText.Find(scope, key) is not string frame)
                return string.Concat(prefix, value, suffix);
            if (parameter == "command")
            {
                string command = prefix == Remove && value?.StartsWith("{{C|", StringComparison.Ordinal) == true
                    && value.EndsWith("}}", StringComparison.Ordinal) ? value[4..^2] : value;
                value = Command(command);
            }
            else
            {
                frame = NativeParameterReplacers.StripRoundMarks(frame);
            }
            return frame.StartReplace().SetArgument(parameter, value, Silent: true).ToString();
        }

        [HarmonyPriority(Priority.Last)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var combine = AccessTools.Method(typeof(ClassicKeyMappingPatch), nameof(Compose));
            var command = AccessTools.Field(typeof(GameCommand), nameof(GameCommand.DisplayText));
            var dynamicSites = new HashSet<int>();
            int beforePopups = code.FindIndex(op => op.LoadsConstant(Remove));
            for (int index = 0; index < code.Count; index++)
            {
                var op = code[index];
                if (op.LoadsConstant(Delete) || op.LoadsConstant(Defaults))
                    dynamicSites.Add(index + 1);
                else if (op.LoadsConstant(Remove) || op.LoadsConstant(Clear) || op.LoadsConstant(Assign))
                {
                    int call = code.FindIndex(index + 1, Math.Min(12, code.Count - index - 1), item => item.Calls(concat));
                    if (call > index)
                        dynamicSites.Add(call);
                }
                if (dynamicSites.Contains(index) && op.Calls(concat))
                    op.operand = combine;
                yield return op;
                if (op.opcode == OpCodes.Ldstr && op.operand is string key && Fixed.Contains(key))
                    yield return CodeInstruction.Call(typeof(ClassicKeyMappingPatch), nameof(Label));
                if (index < beforePopups && op.LoadsField(command))
                    yield return CodeInstruction.Call(typeof(ClassicKeyMappingPatch), nameof(Command));
                if (op.opcode == OpCodes.Ldfld && op.operand is FieldInfo category && category.Name == "Category"
                    && category.DeclaringType?.IsGenericType == true && category.DeclaringType.GetGenericTypeDefinition() == typeof(ConsoleTreeNode<>)
                    && index + 2 < code.Count && code[index + 1].LoadsConstant("}}") && code[index + 2].Calls(concat))
                    yield return CodeInstruction.Call(typeof(ClassicKeyMappingPatch), nameof(Category));
            }
        }
    }

    [HarmonyPatch]
    internal static class ClassicConfirmationLabelsPatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowYesNo)),
            AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowYesNoCancel)),
        };

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var lookup = AccessTools.DeclaredMethod(typeof(Strings), nameof(Strings._S), new[] { typeof(string), typeof(string) });
            var compact = AccessTools.DeclaredMethod(typeof(NativeParameterReplacers), nameof(NativeParameterReplacers.StripRoundMarks));
            for (int i = 0; i < code.Count; ++i)
            {
                yield return code[i];
                if (i >= 2 && code[i].Calls(lookup) && code[i - 2].operand is string context
                    && context.StartsWith("Popup ConsoleUI ShowYesNo", StringComparison.Ordinal)
                    && (context.EndsWith(" NoFormatting", StringComparison.Ordinal) || context.EndsWith(" WithFormatting", StringComparison.Ordinal)))
                    yield return new CodeInstruction(OpCodes.Call, compact);
            }
        }
    }

    [HarmonyPatch(typeof(PopupMessage), nameof(PopupMessage.CancelHoldButton), MethodType.Getter)]
    internal static class HoldConfirmationLabelsPatch
    {
        private const string Scope = "QudL10n.SystemUI.PopupControls";

        private static string Button(string prefix, string binding, string suffix)
        {
            string key = suffix == "}} {{y|Cancel}}" ? "Cancel" : "HoldtoAccept";
            return ClassicInterfaceText.Find(Scope, key) is string frame
                ? frame.StartReplace().SetArgument("button", binding).ToString()
                : string.Concat(prefix, binding, suffix);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var button = AccessTools.DeclaredMethod(typeof(HoldConfirmationLabelsPatch), nameof(Button));
            for (int i = 1; i < code.Count; ++i)
                if (code[i].Calls(concat) && code[i - 1].operand is "}} {{y|Cancel}}" or "}} {{y|Hold to Accept}}")
                    code[i].operand = button;
            return code;
        }
    }

    [HarmonyPatch(typeof(ModManagerUI), nameof(ModManagerUI.SetBackButtonText))]
    internal static class ModBackButtonDisplayPatch
    {
        private static void Prefix(ref string text)
            => text = ClassicInterfaceText.Compact("QudL10n.SystemUI.ModMenu", text);
    }

    [HarmonyPatch(typeof(LeftSideCategory), nameof(LeftSideCategory.setData))]
    internal static class SideCategoryNamesPatch
    {
        private static string Keybind(KeybindCategoryRow row)
            => row.CategoryDescription == row.CategoryId
                ? ClassicInterfaceText.Find("QudL10n Keybind Category Display", row.CategoryId) ?? row.CategoryDescription
                : row.CategoryDescription;

        private static string Help(HelpDataRow row)
            => QuestText.IsChinese && !string.IsNullOrEmpty(row.Description) ? row.Description : row.CategoryId;

        private static string Options(OptionsCategoryRow row)
            => QuestText.IsChinese && !string.IsNullOrEmpty(row.Title) ? row.Title : row.CategoryId;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var help = AccessTools.DeclaredField(typeof(HelpDataRow), nameof(HelpDataRow.CategoryId));
            var category = AccessTools.DeclaredField(typeof(OptionsDataRow), nameof(OptionsDataRow.CategoryId));
            var keybind = AccessTools.DeclaredField(typeof(KeybindCategoryRow), nameof(KeybindCategoryRow.CategoryDescription));
            foreach (var instruction in instructions)
            {
                string adapter = instruction.LoadsField(help) ? nameof(Help)
                    : instruction.LoadsField(category) ? nameof(Options)
                    : instruction.LoadsField(keybind) ? nameof(Keybind) : null;
                if (adapter != null)
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.DeclaredMethod(typeof(SideCategoryNamesPatch), adapter);
                }
                yield return instruction;
            }
        }
    }

    [HarmonyPatch]
    internal static class UnboundShortcutDisplayPatch
    {
        private const string Scope = "QudL10n.SystemUI.Tutorial";

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(TutorialManager), nameof(TutorialManager.hotkeyReplace)),
            AccessTools.DeclaredMethod(typeof(HelpRow), nameof(HelpRow.setData)),
        };

        private static string Format(string prefix, string command, string suffix)
            => ClassicInterfaceText.Find(Scope, "Unbound") is string frame
                ? NativeParameterReplacers.StripRoundMarks(frame).StartReplace().SetArgument("command", command).ToString()
                : string.Concat(prefix, command, suffix);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var desc = AccessTools.DeclaredField(typeof(GameCommand), nameof(GameCommand.DisplayText));
            var format = AccessTools.DeclaredMethod(typeof(UnboundShortcutDisplayPatch), nameof(Format));
            for (int i = 0; i < code.Count; ++i)
            {
                if (i >= 1 && code[i].Calls(concat) && code[i - 1].LoadsConstant(" [Unbound]}}"))
                    code[i].operand = format;
                yield return code[i];
                if (i + 2 < code.Count && code[i].LoadsField(desc) && code[i + 1].LoadsConstant(" [Unbound]}}") && code[i + 2].Calls(concat))
                    yield return CodeInstruction.Call(typeof(ClassicKeyMappingPatch), nameof(ClassicKeyMappingPatch.Command));
            }
        }
    }

    [HarmonyPatch(typeof(Look), nameof(Look.ShowLooker))]
    internal static class LookControlLabelsPatch
    {
        private static string Label(string context, string key)
            => QuestText.IsChinese ? NativeParameterReplacers.StripRoundMarks(Strings._S(context, key)) : Strings._S(context, key);

        private static ReplaceBuilder Frame(string context, string key)
            => QuestText.IsChinese && !Strings.DebugEnabled ? Label(context, key).StartReplace() : Strings._T(context, key);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var parameters = new[] { typeof(string), typeof(string) };
            var label = AccessTools.DeclaredMethod(typeof(Strings), nameof(Strings._S), parameters);
            var frame = AccessTools.DeclaredMethod(typeof(Strings), nameof(Strings._T), parameters);
            for (int i = 2; i < code.Count; ++i)
            {
                if (code[i - 2].operand is not string context || !context.StartsWith("Look ShowLooker ", StringComparison.Ordinal))
                    continue;
                var op = code[i];
                if (op.Calls(label) || op.Calls(frame))
                    op.operand = AccessTools.DeclaredMethod(typeof(LookControlLabelsPatch), op.Calls(frame) ? nameof(Frame) : nameof(Label));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(ModInfo), nameof(ModInfo.AppendDependencyConfirmation))]
    internal static class ModDependencyStatusPatch
    {
        private static string Status(string reviewed)
            => QuestText.IsChinese && reviewed is not ("Missing" or "Version mismatch")
                ? NativeParameterReplacers.StripRoundMarks(reviewed) : "";

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var lookup = AccessTools.DeclaredMethod(typeof(Strings), nameof(Strings._S), new[] { typeof(string), typeof(string) });
            if (!code[0].LoadsConstant("") || !code[1].IsStloc())
                return code;
            int[] sites = Enumerable.Range(2, code.Count - 3).Where(i => code[i].Calls(lookup)
                && code[i - 2].operand is "ModDependencies DependencyMissing" or "ModDependencies DependencyVersionMismatch"
                && code[i + 1].opcode == OpCodes.Pop).ToArray();
            if (sites.Length != 2)
                return code;
            foreach (int site in sites.Reverse())
            {
                code[site + 1].opcode = code[1].opcode;
                code[site + 1].operand = code[1].operand;
                code.Insert(site + 1, CodeInstruction.Call(typeof(ModDependencyStatusPatch), nameof(Status)));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(ModInfo), nameof(ModInfo.ModNewVersion))]
    internal static class ModUpdateQuestionPatch
    {
        private const string Download = "Do you want to download it?";

        private static string Question(string raw) => ClassicInterfaceText.Find("QudL10n.SystemUI.ModMenu", raw) ?? raw;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var instruction in instructions)
            {
                yield return instruction;
                if (instruction.LoadsConstant(Download))
                    yield return CodeInstruction.Call(typeof(ModUpdateQuestionPatch), nameof(Question));
            }
        }
    }

    [HarmonyPatch(typeof(InfoChip), "Update")]
    internal static class ModInfoChipHeadingPatch
    {
        private static string Heading(string title, string suffix, InfoChip chip)
        {
            string raw = string.Concat(title, suffix);
            string localized = ClassicInterfaceText.Find("QudL10n.SystemUI.ModInfoHeading", raw);
            return localized != null && OwnsHeading(chip.GetComponentInParent<ModMenuLine>(), chip) ? localized : raw;
        }

        internal static bool OwnsHeading(ModMenuLine owner, InfoChip chip)
            => owner is not null && (ReferenceEquals(owner.version, chip) || ReferenceEquals(owner.size, chip)
                || ReferenceEquals(owner.tags, chip) || ReferenceEquals(owner.location, chip));

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var text = AccessTools.DeclaredField(typeof(InfoChip), nameof(InfoChip.title));
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            int site = code.FindIndex(op => op.Calls(concat));
            if (site >= 2 && code[site - 1].LoadsConstant(":") && code[site - 2].LoadsField(text)
                && PlaceNameGenerationPatch.Unlabelled(code[site]))
            {
                code[site].operand = AccessTools.DeclaredMethod(typeof(ModInfoChipHeadingPatch), nameof(Heading));
                code.Insert(site, new CodeInstruction(OpCodes.Ldarg_0));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(KeybindsScreen), nameof(KeybindsScreen.QueryKeybinds))]
    internal static class ModernKeybindLabelsPatch
    {
        private static string Search(string category, string separator, string command)
        {
            string raw = string.Concat(category, separator, command);
            string localized = string.Concat(ClassicKeyMappingPatch.Category(category), separator, ClassicKeyMappingPatch.Command(command));
            return localized == raw ? raw : raw + " " + localized;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var category = AccessTools.DeclaredField(typeof(KeybindCategoryRow), nameof(KeybindCategoryRow.CategoryDescription));
            var command = AccessTools.DeclaredField(typeof(KeybindDataRow), nameof(KeybindDataRow.KeyDescription));
            var search = AccessTools.DeclaredField(typeof(KeybindDataRow), nameof(KeybindDataRow.SearchWords));
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            for (int i = 0; i < code.Count; i++)
            {
                var op = code[i];
                if (i + 1 < code.Count && op.Calls(concat) && code[i + 1].StoresField(search))
                    op.operand = AccessTools.DeclaredMethod(typeof(ModernKeybindLabelsPatch), nameof(Search));
                if (op.StoresField(category) || op.StoresField(command))
                    yield return CodeInstruction.Call(typeof(ClassicKeyMappingPatch),
                        Equals(op.operand, category) ? nameof(ClassicKeyMappingPatch.Category) : nameof(ClassicKeyMappingPatch.Command)).MoveLabelsFrom(op);
                yield return op;
            }
        }
    }

    [HarmonyPatch]
    internal static class ModernKeybindPromptPatch
    {
        private static readonly MethodBase Remove = AccessTools.AsyncMoveNext(
            AccessTools.DeclaredMethod(typeof(KeybindsScreen), nameof(KeybindsScreen.HandleMenuOption)));
        private static readonly MethodBase Conflict = AccessTools.AsyncMoveNext(
            AccessTools.DeclaredMethod(typeof(KeybindsScreen), nameof(KeybindsScreen.ConfirmDynamicConflictBind)));
        private static readonly MethodBase StaticConflict = AccessTools.AsyncMoveNext(
            AccessTools.DeclaredMethod(typeof(KeybindsScreen), nameof(KeybindsScreen.ConfirmConflictBind)));
        private static readonly MethodBase Rebind = AccessTools.AsyncMoveNext(
            AccessTools.DeclaredMethod(typeof(KeybindsScreen), nameof(KeybindsScreen.HandleRebindAsync),
                new[] { typeof(GameCommand), typeof(int), typeof(ControlManager.InputDeviceType) }));

        private static IEnumerable<MethodBase> TargetMethods() => new[] { Remove, Conflict, StaticConflict, Rebind };

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var display = AccessTools.DeclaredField(typeof(GameCommand), nameof(GameCommand.DisplayText));
            var bind = AccessTools.DeclaredMethod(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument),
                new[] { typeof(string), typeof(object), typeof(bool) });
            var color = AccessTools.DeclaredMethod(typeof(global::Extensions), "Color", new[] { typeof(string), typeof(string) });
            var add = AccessTools.DeclaredMethod(typeof(XRL.Collections.Rack<string>), "Add", new[] { typeof(string) });
            var required = AccessTools.DeclaredMethod(typeof(KeybindsScreen), "RequiredConflictBind", new[] { typeof(string), typeof(string) });
            var confirm = AccessTools.DeclaredMethod(typeof(KeybindsScreen), "ConfirmConflictBind",
                new[] { typeof(string), typeof(List<GameCommand>), typeof(string) });
            bool MatchesTail(int i)
            {
                if (original == Rebind)
                    return code[i + 1].Calls(required) || code[i + 1].Calls(confirm);
                if (original == Remove)
                    return code[i - 2].LoadsConstant("commandText") && code[i + 1].LoadsConstant(0) && code[i + 2].Calls(bind);
                return code[i + 1].LoadsConstant("C") && code[i + 2].Calls(color) && code[i + 3].Calls(add);
            }
            var sites = Enumerable.Range(2, code.Count - 5).Where(i => code[i].LoadsField(display)
                && PlaceNameGenerationPatch.Unlabelled(code[i + 1]) && MatchesTail(i)).ToArray();
            if (sites.Length == (original == Rebind ? 2 : 1))
                foreach (int site in sites.Reverse())
                    code.Insert(site + 1, CodeInstruction.Call(typeof(ClassicKeyMappingPatch), nameof(ClassicKeyMappingPatch.Command)));
            return code;
        }
    }
}
