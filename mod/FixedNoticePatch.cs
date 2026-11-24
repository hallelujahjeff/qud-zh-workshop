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

    internal sealed class FixedNoticeRule
    {
        internal readonly int CallerToken;
        internal readonly int DestinationToken;
        internal readonly int Offset;
        internal readonly int Argument;
        internal readonly bool Uniform;
        internal readonly string Caller;
        internal readonly string Site;
        internal readonly string Text;
        internal int MatchCount;
        internal int MatchOrdinal;

        internal FixedNoticeRule(int callerToken, int destinationToken, int offset, int argument, bool uniform,
            string caller, string site, string text)
        {
            CallerToken = callerToken;
            DestinationToken = destinationToken;
            Offset = offset;
            Argument = argument;
            Uniform = uniform;
            Caller = caller;
            Site = site;
            Text = text;
        }
    }

    [HarmonyPatch]
    internal static class FixedNoticePatch
    {
        private const string Scope = "HallelujahJeff.QudZh.Fixed";
        private static readonly Module GameModule = typeof(GameObject).Module;
        private static readonly Dictionary<int, FixedNoticeRule[]> Groups =
            FixedNoticeRules.Entries.GroupBy(rule => rule.CallerToken).ToDictionary(group => group.Key, group => group.ToArray());
        private static readonly Dictionary<int, FixedNoticeRule[]> Verified = new Dictionary<int, FixedNoticeRule[]>();
        internal static readonly Dictionary<string, string> Rejected = new Dictionary<string, string>();
        internal static IEnumerable<FixedNoticeRule> VerifiedRules => Verified.Values.SelectMany(rules => rules);


        internal static string Translate(string original, string site)
            => LanguageLoader.ActiveLanguage == "zh" && Strings.TryGetString(Scope, Scope + ":" + site, out string translated)
                && !string.IsNullOrEmpty(translated) ? translated : original;

        internal static MethodBase FindCaller(FixedNoticeRule rule) => FindCaller(rule.CallerToken, rule.Caller);

        internal static MethodBase FindCaller(int token, string caller)
        {
            MethodBase method;
            try
            {
                method = GameModule.ResolveMethod(token);
            }
            catch (ArgumentException)
            {
                return null;
            }

            return method != null && !method.ContainsGenericParameters && method.GetMethodBody() != null
                && method.DeclaringType?.FullName + "::" + method.Name == caller.Replace('/', '+') ? method : null;
        }

        private static IEnumerable<MethodBase> TargetMethods()
        {
            Verified.Clear();
            Rejected.Clear();
            foreach (var entry in FixedNoticeRules.Excluded)
                Rejected.Add(entry.Key, entry.Value);
            foreach (var group in Groups.Values)
            {
                var method = FindCaller(group[0]);
                if (method == null)
                {
                    foreach (var rule in group)
                        Rejected[rule.Site] = "caller";
                    continue;
                }

                var code = PatchProcessor.GetOriginalInstructions(method);
                int[] offsets = StockOffsets(code);
                var supported = new List<FixedNoticeRule>();
                foreach (var rule in group)
                {
                    var matches = Matches(code, rule).ToArray();
                    int ordinal = Array.FindIndex(matches, index => offsets[index] == rule.Offset);
                    if (ordinal < 0)
                        Rejected[rule.Site] = matches.Length == 0 ? "stack" : "offset";
                    else if (matches.Length > 1 && !CoversAllMatches(group, rule, matches.Select(index => offsets[index])))
                        Rejected[rule.Site] = "ambiguous";
                    else
                    {
                        rule.MatchCount = matches.Length;
                        rule.MatchOrdinal = ordinal;
                        supported.Add(rule);
                    }
                }
                if (supported.Count == 0)
                    continue;
                Verified.Add(method.MetadataToken, supported.ToArray());
                yield return method;
            }
        }

        private static bool CoversAllMatches(FixedNoticeRule[] group, FixedNoticeRule rule, IEnumerable<int> matchOffsets)
        {
            // Equivalent notices can share a matcher if every competing call has an audited stock offset.
            return rule.Uniform && group.Where(other => other.DestinationToken == rule.DestinationToken
                && other.Argument == rule.Argument && other.Text == rule.Text)
                .Select(other => other.Offset).OrderBy(offset => offset).SequenceEqual(matchOffsets);
        }

        internal static int[] StockOffsets(List<CodeInstruction> code)
        {
            var offsets = new int[code.Count];
            for (int i = 1; i < offsets.Length; i++)
                offsets[i] = offsets[i - 1] + Size(code[i - 1]);
            return offsets;
        }

        private static int Size(CodeInstruction instruction)
        {
            int operand;
            switch (instruction.opcode.OperandType)
            {
                case OperandType.InlineNone:
                    operand = 0;
                    break;
                case OperandType.ShortInlineBrTarget:
                case OperandType.ShortInlineI:
                case OperandType.ShortInlineVar:
                    operand = 1;
                    break;
                case OperandType.InlineVar:
                    operand = 2;
                    break;
                case OperandType.InlineI8:
                case OperandType.InlineR:
                    operand = 8;
                    break;
                case OperandType.InlineSwitch:
                    operand = 4 + ((Array)instruction.operand).Length * 4;
                    break;
                default:
                    operand = 4;
                    break;
            }
            return instruction.opcode.Size + operand;
        }

        internal static bool SimpleArgument(CodeInstruction instruction)
        {
            return instruction.labels.Count == 0 && instruction.blocks.Count == 0 &&
                (instruction.opcode == OpCodes.Ldnull || instruction.opcode == OpCodes.Ldstr || instruction.IsLdloc() ||
                    instruction.IsLdarg() ||
                    (instruction.opcode.Value >= OpCodes.Ldc_I4_M1.Value && instruction.opcode.Value <= OpCodes.Ldc_I4.Value));
        }

        internal static IEnumerable<int> Matches(List<CodeInstruction> code, FixedNoticeRule rule)
        {
            for (int i = 0; i < code.Count; i++)
            {
                var instruction = code[i];
                if (instruction.opcode != OpCodes.Call || !(instruction.operand is MethodBase consumer)
                    || consumer.Module != GameModule || consumer.MetadataToken != rule.DestinationToken
                    || instruction.labels.Count != 0 || instruction.blocks.Count != 0)
                    continue;
                var parameters = consumer.GetParameters();
                if (rule.Argument < 0 || rule.Argument >= parameters.Length
                    || parameters[rule.Argument].ParameterType != typeof(string))
                    continue;
                int literal = i - parameters.Length + rule.Argument;
                if (literal < 0 || code[literal].opcode != OpCodes.Ldstr
                    || !Equals(code[literal].operand, rule.Text) || code[literal].blocks.Count != 0)
                    continue;
                bool simple = true;
                for (int j = literal + 1; j < i && simple; j++)
                    simple = SimpleArgument(code[j]);
                if (simple)
                    yield return i;
            }
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = new List<CodeInstruction>(instructions);
            var matched = new Dictionary<int, FixedNoticeRule>();
            foreach (var rule in Verified[original.MetadataToken])
            {
                var candidates = Matches(code, rule).ToArray();
                if (candidates.Length != rule.MatchCount)
                    continue;
                int call = candidates[rule.MatchOrdinal];
                int literal = call - ((MethodBase)code[call].operand).GetParameters().Length + rule.Argument;
                // The generator permits only one fixed-message rule per call.
                if (matched.ContainsKey(literal))
                    return code;
                matched.Add(literal, rule);
            }

            var lookup = AccessTools.Method(typeof(FixedNoticePatch), nameof(Translate));
            foreach (var entry in matched.OrderByDescending(entry => entry.Key))
            {
                code.InsertRange(entry.Key + 1, new[]
                {
                    new CodeInstruction(OpCodes.Ldstr, entry.Value.Site),
                    new CodeInstruction(OpCodes.Call, lookup),
                });
            }
            return code;
        }
    }
}
