namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using HarmonyLib;
    using HistoryKit;
    using Newtonsoft.Json.Linq;
    using XRL.Language;
    using XRL.World.Text;
    using XRL.World.Text.Attributes;
    using XRL.World.ZoneBuilders;

    [HasVariableReplacer(Lang = "zh")]
    public static class DeferredHistoryReplacer
    {
        [VariablePostProcessor(new[] { "reviewZhDeferredHistory" })]
        public static string Deferred(VariableContext context)
        {
            const string prefix = "<spice.";
            string source = context.Value.ToString();
            if (!source.StartsWith(prefix, StringComparison.Ordinal) || !source.EndsWith(">", StringComparison.Ordinal))
                return source;
            var reviewed = HistoricSpice.root?["nativeTemplateReview"];
            bool matched = false;
            foreach (string part in source[prefix.Length..^1].Split('.'))
            {
                if (reviewed is JArray && part == "!random")
                    return source.Insert(prefix.Length, "nativeTemplateReview.");
                if (reviewed is JValue)
                    break;
                reviewed = (reviewed as JObject)?[part];
                if (reviewed == null)
                    return source;
                matched = true;
            }
            return matched && reviewed is JValue ? source.Insert(prefix.Length, "nativeTemplateReview.") : source;
        }
    }

    [HarmonyPatch]
    internal static class VillageQuestDisplayPatch
    {
        private const string Scope = "HallelujahJeff.QudZh.VillageQuest";
        private const string Intro = "InteractWithAnObjectDynamicQuestTemplate quest intro";
        private static readonly string[] IntroArguments = { "item", "deliveryTarget", "sacredThing", "verb", "plan" };

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.Method(typeof(InteractWithAnObjectDynamicQuestTemplate_FabricateQuestGiver), "fabricateInteractWithAnObjectQuest"),
            AccessTools.Method(typeof(InteractWithAnObjectDynamicQuestTemplate_FabricateQuestGiver), "addQuestConversationToGiver"),
        };

        private static string Plan(string stock)
            => QuestText.IsChinese && Strings.TryGetString(Scope, stock, out string translated) ? translated : stock;

        private static string RenderIntro(ReplaceBuilder builder, string key)
        {
            if (!QuestText.IsChinese || !Strings.TryGetString(Scope, key, out string frame))
                return builder.ToString();
            var args = IntroArguments.Select(alias => (alias, ((ReplaceBuilder.Core)builder).TryGetArgument(alias, out object value) ? value : null)).ToArray();
            var previous = ScopedSpiceDrawPatch.Annal;
            var trace = new SpiceDraws();
            ScopedSpiceDrawPatch.Annal = trace;
            try
            {
                string original = builder.ToString();
                if (!trace.Recorded)
                    return original;
                trace.BeginReplay();
                var reviewed = frame.StartReplace();
                foreach (var (alias, value) in args)
                    if (value != null)
                        reviewed.SetArgument(alias, value, Silent: true);
                string translated = reviewed.ToString();
                return string.IsNullOrEmpty(translated) || translated.Contains("<undefined") || translated.Contains("=spice:")
                    ? original : translated;
            }
            finally
            {
                ScopedSpiceDrawPatch.Annal = previous;
            }
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            if (original.Name == "fabricateInteractWithAnObjectQuest")
            {
                var expand = AccessTools.Method(typeof(HistoricStringExpander), nameof(HistoricStringExpander.Expand), new[] { typeof(string[]) });
                var sites = Enumerable.Range(3, code.Count - 3).Where(i => code[i].Calls(expand)
                    && code[i - 2].LoadsConstant("spice.commonPhrases.plan.!random")).ToArray();
                if (sites.Length == 1)
                    code.Insert(sites[0] + 1, CodeInstruction.Call(typeof(VillageQuestDisplayPatch), nameof(Plan)));
                return code;
            }
            var render = AccessTools.Method(typeof(object), nameof(ToString), Type.EmptyTypes);
            var argument = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument), new[] { typeof(string), typeof(object), typeof(bool) });
            var frames = Enumerable.Range(0, code.Count - 1).Where(i => code[i].LoadsConstant(Intro)
                && code[i + 1].opcode == OpCodes.Ldstr).Select(i => (Start: i + 1, Key: (string)code[i + 1].operand)).ToArray();
            if (frames.Length != 3)
                return code;
            var sitesToPatch = frames.Select(frame => (End: code.FindIndex(frame.Start + 1,
                instruction => instruction.Calls(render)), frame.Key)).ToArray();
            if (sitesToPatch.Any(site => site.End < 1 || !code[site.End - 1].Calls(argument) || code[site.End].blocks.Count != 0)
                || sitesToPatch.Select(site => site.End).Distinct().Count() != 3)
                return code;
            foreach (var (end, key) in sitesToPatch.OrderByDescending(site => site.End))
            {
                var loadKey = new CodeInstruction(OpCodes.Ldstr, key);
                loadKey.labels.AddRange(code[end].labels);
                code[end].labels.Clear();
                code[end].opcode = OpCodes.Call;
                code[end].operand = AccessTools.Method(typeof(VillageQuestDisplayPatch), nameof(RenderIntro));
                code.Insert(end, loadKey);
            }
            return code;
        }
    }

    internal sealed class SpiceDisplayRule
    {
        internal readonly int Method;
        internal readonly int Destination;
        internal readonly int Offset;
        internal readonly bool Meal;
        internal readonly string Caller;
        internal readonly string Site;
        internal readonly string Location;
        internal readonly string Query;

        internal SpiceDisplayRule(int method, int destination, int offset, bool meal, string caller, string site,
            string location, string query)
        {
            Method = method;
            Destination = destination;
            Offset = offset;
            Meal = meal;
            Caller = caller;
            Site = site;
            Location = location;
            Query = query;
        }
    }

    [HarmonyPatch]
    internal static class ChronicleSpicePatch
    {
        private const string Scope = "HallelujahJeff.QudZh.AnnalSpice";
        private const string MealQuery = "spice.cooking.ate.!random";
        private static readonly Dictionary<string, SpiceDisplayRule> ByLocation
            = SpiceDisplayRules.Entries.ToDictionary(rule => rule.Location, StringComparer.Ordinal);

        internal static string Meal(string[] parts)
        {
            string source = HistoricStringExpander.Expand(parts);
            return QuestText.IsChinese && parts.Length == 1 && parts[0] == MealQuery
                && Strings.TryGetString(Scope, source, out string display) && !string.IsNullOrEmpty(display) ? display : source;
        }

        private static bool HasPool(JToken node, string key)
            => node is JObject group && group[key] is JArray choices && choices.Count > 0;

        private static bool HasReviewedPool(JToken reviewed, string[] path, HistoricEntitySnapshot snapshot, string selectedElement)
        {
            if (reviewed == null)
                return false;
            if (path[1] == "elements")
            {
                var elements = reviewed["elements"];
                if (selectedElement != null)
                    return HasPool(elements?[selectedElement], path[^2]);
                var choices = snapshot.GetList("@elements");
                return choices.Count > 0 && choices.All(element => HasPool(elements?[element], path[^2]));
            }
            if (path[1] == "professions")
            {
                string profession = snapshot.GetProperty("@profession");
                return HasPool(reviewed["professions"]?[profession], path[^2]);
            }
            return HasPool(reviewed[path[1]], path[^2]);
        }

        internal static string Annal(HistoricEvent entry, string[] parts, string location)
        {
            if (!QuestText.IsChinese || !ByLocation.TryGetValue(location, out var rule)
                || !Strings.TryGetString(Scope, location, out string template) || string.IsNullOrEmpty(template))
                return entry.Expand(parts);

            string selectedElement = null;
            if (rule.Query == "spice.elements.$element.weddingConditions.!random")
            {
                if (parts.Length != 3 || parts[0] != "spice.elements" || string.IsNullOrEmpty(parts[1])
                    || parts[2] != "weddingConditions.!random")
                    return entry.Expand(parts);
                selectedElement = parts[1];
            }
            else if (parts.Length != 1 || parts[0] != rule.Query)
                return entry.Expand(parts);

            var snapshot = entry.GetSnapshot();
            if (!HasReviewedPool(HistoricSpice.root["nativeTemplateReview"], rule.Query.Split('.'), snapshot, selectedElement))
                return entry.Expand(parts);

            var previous = ScopedSpiceDrawPatch.Annal;
            var draws = new SpiceDraws();
            ScopedSpiceDrawPatch.Annal = draws;
            try
            {
                string source = entry.Expand(parts);
                if (!draws.Recorded)
                    return source;
                draws.BeginReplay();
                var builder = template.StartReplace().AddSpiceEntity(snapshot);
                if (selectedElement != null)
                    builder.AddSpiceVariable("$element", selectedElement);
                string display = builder.ToString();
                return string.IsNullOrWhiteSpace(display) || display.Contains("=spice:") || display.Contains("<undefined")
                    ? source : display;
            }
            finally
            {
                ScopedSpiceDrawPatch.Annal = previous;
            }
        }

        private static IEnumerable<MethodBase> TargetMethods()
            => SpiceDisplayRules.Entries.GroupBy(rule => rule.Method)
                .Select(group => FixedNoticePatch.FindCaller(group.Key, group.First().Caller)).Where(method => method != null);

        private static bool IsCall(CodeInstruction instruction, int token)
            => (instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt)
                && instruction.operand is MethodInfo method && method.Module == typeof(HistoricEvent).Module
                && method.MetadataToken == token;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var rules = SpiceDisplayRules.Entries.Where(rule => rule.Method == original.MetadataToken).ToArray();
            if (rules.Length == 0)
                return code;
            var stock = PatchProcessor.GetOriginalInstructions(original);
            int[] offsets = FixedNoticePatch.StockOffsets(stock);
            int destination = rules[0].Destination;
            int[] expected = Enumerable.Range(0, stock.Count).Where(i => IsCall(stock[i], destination)).ToArray();
            int[] matches = Enumerable.Range(0, code.Count).Where(i => IsCall(code[i], destination)).ToArray();
            if (expected.Length != matches.Length || rules.Any(rule => rule.Destination != destination))
                return code;
            var edits = new List<(int Index, SpiceDisplayRule Rule)>();
            foreach (var rule in rules)
            {
                int ordinal = Array.FindIndex(expected, index => offsets[index] == rule.Offset);
                if (ordinal < 0)
                    return code;
                edits.Add((matches[ordinal], rule));
            }
            foreach (var (index, rule) in edits.OrderByDescending(edit => edit.Index))
            {
                var call = code[index];
                call.opcode = OpCodes.Call;
                call.operand = AccessTools.Method(typeof(ChronicleSpicePatch), rule.Meal ? nameof(Meal) : nameof(Annal));
                if (!rule.Meal)
                {
                    var loc = new CodeInstruction(OpCodes.Ldstr, rule.Location);
                    loc.labels.AddRange(call.labels);
                    call.labels.Clear();
                    code.Insert(index, loc);
                }
            }
            return code;
        }
    }
}
