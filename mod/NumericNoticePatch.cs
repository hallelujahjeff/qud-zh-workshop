namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using HarmonyLib;
    using XRL.Language;
    using XRL.World;

    internal sealed class NumericNoticeVariant
    {
        internal readonly string Key;
        internal readonly string[] Parts;
        internal readonly string[] Names;

        internal NumericNoticeVariant(string key, string[] parts, string[] names)
        {
            Key = key;
            Parts = parts;
            Names = names;
        }

        internal bool Matches(string[] parts)
        {
            if (Parts.Length != parts.Length)
                return false;
            for (int i = 0; i < Parts.Length; i++)
                if (Parts[i] != null && Parts[i] != parts[i])
                    return false;
            return true;
        }
    }

    internal sealed class NumericNoticeRule
    {
        internal readonly int CallerToken;
        internal readonly int DestinationToken;
        internal readonly int Offset;
        internal readonly string Caller;
        internal readonly string Site;
        internal readonly bool Packed;
        internal readonly Type[] Formatted;
        internal readonly int[] Offsets;
        internal readonly NumericNoticeVariant[] Variants;
        internal readonly HashSet<string> Anchors;
        internal readonly int Arity;

        internal NumericNoticeRule(int callerToken, int destinationToken, int offset, string caller, string site,
            bool packed, Type[] formatted, int[] offsets, string[] anchors, NumericNoticeVariant[] variants)
        {
            CallerToken = callerToken;
            DestinationToken = destinationToken;
            Offset = offset;
            Caller = caller;
            Site = site;
            Packed = packed;
            Formatted = formatted;
            Offsets = offsets;
            Variants = variants;
            Arity = variants[0].Parts.Length;
            Anchors = new HashSet<string>(anchors);
        }
    }

    [HarmonyPatch]
    internal static class NumericNoticePatch
    {
        internal const string Scope = "HallelujahJeff.QudZh.Number";
        private static readonly Module GameModule = typeof(GameObject).Module;
        private static readonly Dictionary<int, NumericNoticeRule[]> Groups = NumericNoticeRules.Entries
            .GroupBy(rule => rule.CallerToken).ToDictionary(group => group.Key, group => group.ToArray());
        private static readonly Dictionary<string, NumericNoticeRule> BySite = NumericNoticeRules.Entries.ToDictionary(rule => rule.Site);
        private static readonly Dictionary<int, NumericNoticeRule[]> Verified = new Dictionary<int, NumericNoticeRule[]>();
        internal static readonly Dictionary<string, string> Rejected = new Dictionary<string, string>();
        internal static IEnumerable<NumericNoticeRule> VerifiedRules => Verified.Values.SelectMany(rules => rules);

        private static IEnumerable<MethodBase> TargetMethods()
        {
            Verified.Clear();
            Rejected.Clear();
            foreach (var entry in NumericNoticeRules.Excluded)
                Rejected.Add(entry.Key, entry.Value);
            foreach (var group in Groups.Values)
            {
                var method = FixedNoticePatch.FindCaller(group[0].CallerToken, group[0].Caller);
                if (method == null)
                {
                    foreach (var rule in group)
                        Rejected[rule.Site] = "caller";
                    continue;
                }

                var code = PatchProcessor.GetOriginalInstructions(method);
                int[] offsets = FixedNoticePatch.StockOffsets(code);
                var supported = new List<NumericNoticeRule>();
                foreach (var rule in group)
                {
                    var matchedOffsets = Matches(code, rule).Select(match => offsets[match.Consumer]);
                    if (matchedOffsets.SequenceEqual(rule.Offsets))
                        supported.Add(rule);
                    else
                        Rejected[rule.Site] = "shape-or-offset";
                }
                if (supported.Count == 0)
                    continue;
                Verified.Add(method.MetadataToken, supported.ToArray());
                yield return method;
            }
        }

        private static IEnumerable<(int Value, int Consumer)> Matches(List<CodeInstruction> code, NumericNoticeRule rule)
        {
            for (int i = 0; i < code.Count; i++)
            {
                var call = code[i];
                if (call.opcode != OpCodes.Call || !(call.operand is MethodBase target) || target.Module != GameModule
                    || target.MetadataToken != rule.DestinationToken || call.labels.Count != 0 || call.blocks.Count != 0)
                    continue;
                var parameters = target.GetParameters();
                int first = i - parameters.Length;
                if (first < 0 || parameters.Length == 0 || parameters[0].ParameterType != typeof(string))
                    continue;
                if (Enumerable.Range(first + 1, i - first - 1).Any(index => !FixedNoticePatch.SimpleArgument(code[index])))
                    continue;
                if (MatchesValue(code, first, rule))
                    yield return (first, i);
            }
        }

        private static bool MatchesValue(List<CodeInstruction> code, int index, NumericNoticeRule rule)
        {
            var instruction = code[index];
            if (instruction.blocks.Count != 0)
                return false;
            string start = rule.Variants[0].Parts[0];
            if (rule.Arity == 1)
                return instruction.opcode == OpCodes.Ldstr && Equals(instruction.operand, start);
            if (instruction.labels.Count != 0 || !IsConcat(instruction))
                return false;

            var parameters = ((MethodInfo)instruction.operand).GetParameters();
            if (rule.Packed
                ? parameters.Length != 1 || parameters[0].ParameterType != typeof(string[])
                : parameters.Length != rule.Arity || parameters.Any(parameter => parameter.ParameterType != typeof(string)))
                return false;

            var literals = new HashSet<string>();
            var types = new List<Type>();
            int arrayStores = 0;
            // Scan the single argument-producing expression. Its original branch and formatting calls stay intact.
            for (int i = index - 1; i >= Math.Max(0, index - 64); i--)
            {
                var current = code[i];
                if (current.blocks.Count != 0 || IsConcat(current) || current.opcode == OpCodes.Ret)
                    return false;
                if (current.opcode == OpCodes.Ldstr)
                {
                    var text = (string)current.operand;
                    literals.Add(text);
                    if (text == start)
                        return literals.SetEquals(rule.Anchors) && types.AsEnumerable().Reverse().SequenceEqual(rule.Formatted)
                            && arrayStores == (rule.Packed ? rule.Arity : 0);
                    if (!rule.Anchors.Contains(text))
                        return false;
                }
                else if (current.opcode == OpCodes.Call && current.operand is MethodInfo method
                    && method.Name == nameof(ToString) && method.GetParameters().Length == 0
                    && (method.DeclaringType == typeof(int) || method.DeclaringType == typeof(long)))
                    types.Add(method.DeclaringType);
                else if (current.opcode == OpCodes.Stelem_Ref)
                    arrayStores++;
            }
            return false;
        }

        private static bool IsConcat(CodeInstruction code)
            => code.opcode == OpCodes.Call && code.operand is MethodInfo method
                && method.DeclaringType == typeof(string) && method.Name == nameof(string.Concat);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = new List<CodeInstruction>(instructions);
            var replacements = new Dictionary<int, NumericNoticeRule>();
            foreach (var rule in Verified[original.MetadataToken])
            {
                var matches = Matches(code, rule).ToArray();
                if (matches.Length != rule.Offsets.Length)
                    continue;
                int index = matches[Array.IndexOf(rule.Offsets, rule.Offset)].Value;
                if (replacements.ContainsKey(index))
                    return code;
                replacements.Add(index, rule);
            }
            foreach (var entry in replacements.OrderByDescending(entry => entry.Key))
            {
                var rule = entry.Value;
                int index = entry.Key;
                if (rule.Arity == 1)
                    index++;
                else
                    code.RemoveAt(index);
                code.InsertRange(index, new[]
                {
                    new CodeInstruction(OpCodes.Ldstr, rule.Site),
                    new CodeInstruction(OpCodes.Call, Adapter(rule)),
                });
            }
            return code;
        }

        internal static MethodInfo Adapter(NumericNoticeRule rule)
            => AccessTools.Method(typeof(NumericNoticePatch), rule.Packed ? nameof(ConcatArray) : "Concat" + rule.Arity);

        private static string Render(string site, string[] parts)
        {
            if (!BySite.TryGetValue(site, out var rule))
                return null;
            foreach (var variant in rule.Variants)
            {
                if (!variant.Matches(parts))
                    continue;
                if (!Strings.TryGetString(Scope, variant.Key, out string template) || string.IsNullOrEmpty(template))
                    return null;
                if (rule.Formatted.Length == 0)
                    return template;
                var builder = template.StartReplace();
                for (int i = 0; i < parts.Length; i++)
                    if (variant.Names[i] != null)
                        builder.SetArgument(variant.Names[i], parts[i], Silent: true);
                return builder.ToString();
            }
            return null;
        }

        private static bool IsChinese => LanguageLoader.ActiveLanguage == "zh";
        private static string Concat1(string a, string site)
            => (IsChinese ? Render(site, new[] { a }) : null) ?? a;
        private static string Concat2(string a, string b, string site)
            => (IsChinese ? Render(site, new[] { a, b }) : null) ?? string.Concat(a, b);
        private static string Concat3(string a, string b, string c, string site)
            => (IsChinese ? Render(site, new[] { a, b, c }) : null) ?? string.Concat(a, b, c);
        private static string Concat4(string a, string b, string c, string d, string site)
            => (IsChinese ? Render(site, new[] { a, b, c, d }) : null) ?? string.Concat(a, b, c, d);
        private static string ConcatArray(string[] parts, string site)
            => (IsChinese ? Render(site, parts) : null) ?? string.Concat(parts);
    }
}
