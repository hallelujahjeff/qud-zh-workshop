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
