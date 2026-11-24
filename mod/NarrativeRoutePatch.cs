namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Text.RegularExpressions;
    using HarmonyLib;
    using XRL;
    using XRL.Language;
    using XRL.World;
    using XRL.World.Capabilities;
    using XRL.World.Text;

    [HarmonyPatch]
    internal static class NarrativeRoutePatch
    {
        private const string Scope = "HallelujahJeff.QudZh.Narrative";
        private const string Marker = Scope + ":";
        private static readonly MethodInfo Consumer = AccessTools.Method(typeof(Messaging), "XDidYToZ");
        private static readonly HashSet<int> Destinations = NarrativeRouteRules.Rules.Select(row => row.Destination).ToHashSet();

        private static IEnumerable<MethodBase> TargetMethods() => NarrativeRouteRules.Rules.GroupBy(row => row.Caller)
            .Select(group => FixedNoticePatch.FindCaller(group.Key, group.First().Name)).Where(method => method != null);

        private static bool IsDestination(CodeInstruction code) => (code.opcode == OpCodes.Call || code.opcode == OpCodes.Callvirt)
            && code.operand is MethodInfo method && method.Module == Consumer.Module && Destinations.Contains(method.MetadataToken)
            && method.Name == "DidXToY";

        private static string Encode(string loc) => QuestText.IsChinese ? Marker + loc : null;
        private static string EncodeCount(string loc, int amount) => QuestText.IsChinese
            ? Marker + loc + "\n" + amount.ToString(CultureInfo.InvariantCulture) : null;
        private static string EncodeName(string loc, string name) => QuestText.IsChinese && !string.IsNullOrEmpty(name)
            ? Marker + loc + "\n" + name : null;

        internal static string Decode(ref string expectation)
        {
            if (expectation == null || !expectation.StartsWith(Marker, StringComparison.Ordinal))
                return null;
            string route = expectation.Substring(Marker.Length);
            expectation = null;
            return route;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original,
            ILGenerator generator)
        {
            var code = instructions.ToList();
            var stock = PatchProcessor.GetOriginalInstructions(original);
            int[] offsets = FixedNoticePatch.StockOffsets(stock);
            var stockCalls = Enumerable.Range(0, stock.Count).Where(i => IsDestination(stock[i])).ToArray();
            var calls = Enumerable.Range(0, code.Count).Where(i => IsDestination(code[i])).ToArray();
            if (stockCalls.Length != calls.Length)
                return code;
            var insertions = new List<(int Index, CodeInstruction[] Code)>();
            foreach (var rule in NarrativeRouteRules.Rules.Where(row => row.Caller == original.MetadataToken))
            {
                int ordinal = Array.FindIndex(stockCalls, index => offsets[index] == rule.Offset
                    && ((MethodInfo)stock[index].operand).MetadataToken == rule.Destination);
                if (ordinal < 0)
                    continue;
                int index = calls[ordinal];
                if (index == 0 || code[index - 1].opcode != OpCodes.Ldnull
                    || ((MethodInfo)code[index].operand).MetadataToken != rule.Destination)
                    continue;
                var use = new List<CodeInstruction>();
                string encoder = nameof(Encode);
                if (rule.Loc == "LOC-003055" || rule.Loc == "LOC-005477")
                {
                    bool count = rule.Loc == "LOC-003055";
                    var producer = Enumerable.Range(Math.Max(0, index - 58), Math.Min(index, 58))
                        .Where(i => code[i].operand is MethodInfo method && (count
                            ? method.DeclaringType == typeof(Grammar) && method.Name == "Cardinal"
                                && method.GetParameters()[0].ParameterType == typeof(int)
                            : method.DeclaringType == typeof(GameObject) && method.Name == "its_")).ToArray();
                    if (producer.Length != 1)
                        continue;
                    var payload = generator.DeclareLocal(count ? typeof(int) : typeof(string));
                    insertions.Add((producer[0] + (count ? 0 : 1), new[] { new CodeInstruction(OpCodes.Dup),
                        new CodeInstruction(OpCodes.Stloc, payload) }));
                    use.Add(new CodeInstruction(OpCodes.Ldloc, payload));
                    encoder = count ? nameof(EncodeCount) : nameof(EncodeName);
                }
                else if (rule.Loc == "LOC-003452")
                {
                    int[] producers = Enumerable.Range(Math.Max(0, index - 32), Math.Min(index, 32))
                        .Where(i => code[i].Calls(NarrativeProductListPatch.Stock)).ToArray();
                    if (producers.Length != 1)
                        continue;
                    int producer = producers[0];
                    var products = generator.DeclareLocal(typeof(string));
                    insertions.Add((producer, new[] { new CodeInstruction(OpCodes.Ldloca, products) }));
                    code[producer].operand = AccessTools.Method(typeof(NarrativeProductListPatch), nameof(NarrativeProductListPatch.MakeProducts));
                    use.Add(new CodeInstruction(OpCodes.Ldloc, products));
                    encoder = nameof(EncodeName);
                }
                code[index - 1].opcode = OpCodes.Ldstr;
                code[index - 1].operand = rule.Loc;
                use.Add(CodeInstruction.Call(typeof(NarrativeRoutePatch), encoder));
                insertions.Add((index, use.ToArray()));
            }
            foreach (var site in insertions.OrderByDescending(item => item.Index))
                code.InsertRange(site.Index, site.Code);
            return code;
        }
    }

    [HarmonyPatch(typeof(Messaging), "XDidYToZ")]
    internal static class NarrativeDisplayPatch
    {
        private const string Scope = "HallelujahJeff.QudZh.Narrative";
        private static readonly Regex Article = new Regex(@"\A((?:(?:\{\{[a-zA-Z-]+\|)|(?:[&^][a-zA-Z]))*)(?:the|some|a|an) ",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Owner = new Regex(@"\A((?:(?:\{\{[a-zA-Z-]+\|)|(?:[&^][a-zA-Z]))*)(your|his|her|its|their) ",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Dictionary<string, string> Directions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["to the north"] = "北边", ["to the south"] = "南边", ["to the east"] = "东边", ["to the west"] = "西边",
            ["to the northeast"] = "东北边", ["to the northwest"] = "西北边",
            ["to the southeast"] = "东南边", ["to the southwest"] = "西南边",
            ["above"] = "上方", ["below"] = "下方", ["here"] = "这里", ["somewhere"] = "某处",
        };
        private static readonly Dictionary<string, string> HeadPositions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["left"] = "左侧", ["right"] = "右侧", ["upper"] = "上侧", ["lower"] = "下侧",
            ["front"] = "前侧", ["rear"] = "后侧", ["middle"] = "中部", ["central"] = "中央",
        };

        internal static string Reference(string source)
        {
            if (string.IsNullOrEmpty(source))
                return "";
            source = Article.Replace(source, "$1").Trim();
            return Owner.Replace(source, match => match.Groups[1].Value
                + (match.Groups[2].Value.Equals("your", StringComparison.OrdinalIgnoreCase) ? "你的" : "自己的"));
        }

        private static void Display(string site, TextBuilder message, int actorEnd, int targetStart, int targetEnd,
            string direction, GameObject actor, GameObject target, string verb, string preposition, string extra)
        {
            if (site == null || targetStart < 0 || targetEnd < targetStart || targetEnd > message.Length
                || actorEnd > targetStart || !QuestText.IsChinese)
                return;
            string payload = "";
            int separator = site.IndexOf('\n');
            if (separator >= 0)
            {
                payload = site.Substring(separator + 1);
                site = site.Substring(0, separator);
            }
            string key = site;
            string amount = "";
            string head = "";
            if (site == "LOC-002996")
            {
                if (verb == "slough")
                    key += ":slough";
                else if (verb != "lay")
                    return;
            }
            else if (site == "LOC-002417")
            {
                if (target == actor)
                    key += ":self";
                else if (target.IsPlayer())
                    key += ":player";
            }
            else if (site == "LOC-003120" && (verb != "vibrate" || target != actor))
                return;
            else if (site == "LOC-003467" && verb != "repair")
                return;
            else if (site == "LOC-003055" && (!int.TryParse(payload, NumberStyles.None, CultureInfo.InvariantCulture, out int count) || count <= 0))
                return;
            else if (site == "LOC-005477" && string.IsNullOrEmpty(payload))
                return;
            else if (site == "LOC-003452")
            {
                if (string.IsNullOrEmpty(payload) || (verb != "tumble" && verb != "strip" && verb != "spin"))
                    return;
                if (verb != "tumble")
                    key += ":" + verb;
            }
            else if (site == "LOC-005320")
            {
                head = Head(target, extra, out bool single);
                if (head == null)
                    return;
                if (single)
                    key += ":single";
            }
            else if (site == "LOC-005562")
            {
                const string end = ", moving";
                if (preposition == null || !preposition.EndsWith(end, StringComparison.Ordinal))
                    return;
                direction = preposition.Substring(0, preposition.Length - end.Length);
            }
            else if (site == "LOC-005922")
            {
                const string end = " damage from";
                if (preposition == null || !preposition.EndsWith(end, StringComparison.Ordinal)
                    || !int.TryParse(preposition.Substring(0, preposition.Length - end.Length), NumberStyles.Integer,
                        CultureInfo.CurrentCulture, out int damage))
                    return;
                amount = damage.ToString(CultureInfo.CurrentCulture);
            }

            if (!Strings.TryGetString(Scope, Scope + ":" + key, out string template) || string.IsNullOrEmpty(template))
                return;
            // The stock builder already selected the name form and attached its color.
            string subject = actorEnd < 0 ? "你" : Reference(message.ToString(0, actorEnd));
            string name = actor == target ? "自己" : target.IsPlayer() ? "你" : Reference(message.ToString(targetStart, targetEnd - targetStart));
            if (!string.IsNullOrEmpty(direction))
            {
                if (Directions.TryGetValue(direction, out string translated))
                    direction = site == "LOC-005562" && translated.EndsWith("边", StringComparison.Ordinal)
                        ? "向" + translated.Substring(0, translated.Length - 1) : "在" + translated;
                else if (direction.Any(ch => ch >= '\u3400' && ch <= '\u9fff'))
                    direction = direction.StartsWith("在", StringComparison.Ordinal) || direction.StartsWith("向", StringComparison.Ordinal)
                        || direction.StartsWith("往", StringComparison.Ordinal) ? direction : "在" + direction;
                else if (template.Contains("=direction="))
                    return;
            }
            string localized = template.StartReplace().SetArgument("actor", subject, Silent: true)
                .SetArgument("target", name, Silent: true).SetArgument("direction", direction ?? "", Silent: true)
                .SetArgument("recipe", extra ?? "", Silent: true).SetArgument("amount", amount, Silent: true)
                .SetArgument("count", payload, Silent: true).SetArgument("shieldName", Reference(payload), Silent: true)
                .SetArgument("products", payload, Silent: true).SetArgument("head", head, Silent: true).ToString();
            message.Clear().Append(localized);
        }

        private static string HeadName(string name)
            => !string.IsNullOrEmpty(name) && Strings.TryGetString(Scope, Scope + ":Head:" + name.ToLowerInvariant(), out string value)
                ? value : null;

        private static string Head(GameObject target, string extra, out bool single)
        {
            single = extra != null && extra.StartsWith("on the ", StringComparison.Ordinal);
            if (single)
            {
                string name = extra.Substring("on the ".Length);
                string translated = HeadName(name);
                int space = name.IndexOf(' ');
                if (translated == null && space > 0 && HeadPositions.TryGetValue(name.Substring(0, space), out string position)
                    && HeadName(name.Substring(space + 1)) is string partName)
                    return position + partName;
                return translated;
            }
            if (extra == null || !extra.StartsWith("on one of ", StringComparison.Ordinal) || target.Body == null)
                return null;
            var parts = target.Body.GetPart("Head");
            if (parts.Count < 2)
                return null;
            string[] names = parts.Select(part => HeadName(part.VariantType ?? part.Type)).Distinct().ToArray();
            if (names.Contains(null))
                return null;
            if (names.Length == 1)
                return names[0] == HeadName("Head") ? "一颗头" : "一处" + names[0];
            return "一处头部（" + string.Join("或", names) + "）";
        }

        private static int Capture(string site, TextBuilder message) => site == null ? 0 : message.Length;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator,
            MethodBase original)
        {
            var code = instructions.ToList();
            var route = generator.DeclareLocal(typeof(string));
            int expectation = Array.FindIndex(original.GetParameters(), parameter => parameter.Name == "ExpectMessage");
            if (expectation < 0)
                return code;
            // These boundaries are indexes in the 2.0.212.32 instruction sequence, before any insertion.
            // Require matching instructions and local types at every boundary before rewriting the builder.
            var locals = original.GetMethodBody().LocalVariables;
            var stock = PatchProcessor.GetOriginalInstructions(original);
            int[] anchors = { 74, 175, 207, 437, 522, 643, 688 };
            var insertions = new List<(int Index, CodeInstruction[] Code)>();
            if (stock.Count == 704 && code.Count == stock.Count && locals.Count == 18
                && locals[1].LocalType == typeof(TextBuilder) && locals[9].LocalType == typeof(TextBuilder)
                && locals[10].LocalType == typeof(string) && anchors.All(i => SameWindow(code, stock, i)))
            {
                var actorEnd = generator.DeclareLocal(typeof(int));
                var targetStart = generator.DeclareLocal(typeof(int));
                var targetEnd = generator.DeclareLocal(typeof(int));
                void At(int index, CodeInstruction builder, LocalBuilder output)
                    => insertions.Add((index, new[] { new CodeInstruction(OpCodes.Ldloc, route), builder,
                        CodeInstruction.Call(typeof(NarrativeDisplayPatch), nameof(Capture)), new CodeInstruction(OpCodes.Stloc, output) }));
                void Render(int index, CodeInstruction builder, CodeInstruction subject, CodeInstruction direction)
                    => insertions.Add((index, new[] { new CodeInstruction(OpCodes.Ldloc, route), builder, subject,
                        new CodeInstruction(OpCodes.Ldloc, targetStart), new CodeInstruction(OpCodes.Ldloc, targetEnd), direction,
                        new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldarg_3), new CodeInstruction(OpCodes.Ldarg_1),
                        new CodeInstruction(OpCodes.Ldarg_2), new CodeInstruction(OpCodes.Ldarg_S, (byte)4),
                        CodeInstruction.Call(typeof(NarrativeDisplayPatch), nameof(Display)) }));

                At(74, new CodeInstruction(OpCodes.Ldloc_1), targetStart);
                At(175, new CodeInstruction(OpCodes.Ldloc_1), targetEnd);
                Render(207, new CodeInstruction(OpCodes.Ldloc_1), new CodeInstruction(OpCodes.Ldc_I4_M1), new CodeInstruction(OpCodes.Ldnull));
                At(437, new CodeInstruction(OpCodes.Ldloc_S, (byte)9), actorEnd);
                At(522, new CodeInstruction(OpCodes.Ldloc_S, (byte)9), targetStart);
                At(643, new CodeInstruction(OpCodes.Ldloc_S, (byte)9), targetEnd);
                Render(688, new CodeInstruction(OpCodes.Ldloc_S, (byte)9), new CodeInstruction(OpCodes.Ldloc, actorEnd),
                    new CodeInstruction(OpCodes.Ldloc_S, (byte)10));
            }
            // Even when another mod changes the builder layout, the original call receives its original null expectation.
            insertions.Add((0, new[] { new CodeInstruction(OpCodes.Ldarga_S, (byte)expectation),
                CodeInstruction.Call(typeof(NarrativeRoutePatch), nameof(NarrativeRoutePatch.Decode)),
                new CodeInstruction(OpCodes.Stloc, route) }));
            foreach (var insertion in insertions.OrderByDescending(item => item.Index))
            {
                insertion.Code[0].labels.AddRange(code[insertion.Index].labels);
                code[insertion.Index].labels.Clear();
                code.InsertRange(insertion.Index, insertion.Code);
            }
            return code;
        }

        private static bool SameWindow(List<CodeInstruction> left, List<CodeInstruction> right, int center)
            => Enumerable.Range(center - 2, 5).All(i => left[i].opcode == right[i].opcode
                && (!(right[i].operand is MemberInfo || right[i].operand is string) || Equals(left[i].operand, right[i].operand)));
    }

    [HarmonyPatch]
    internal static class NarrativeProductListPatch
    {
        internal static readonly MethodInfo Stock = AccessTools.Method(typeof(Grammar), nameof(Grammar.MakeAndList),
            new[] { typeof(IReadOnlyList<GameObject>), typeof(bool), typeof(bool), typeof(bool), typeof(bool),
                typeof(bool), typeof(GameObject), typeof(bool) });

        private sealed class Capture
        {
            internal string Products;
        }

        [ThreadStatic]
        private static Capture current;

        private static MethodBase TargetMethod() => Stock;

        internal static string MakeProducts(IReadOnlyList<GameObject> objects, bool definite, bool serial, bool reflexive,
            bool secondPerson, bool possessed, GameObject owner, bool withoutTitles, out string localized)
        {
            localized = null;
            if (!QuestText.IsChinese)
                return Grammar.MakeAndList(objects, definite, serial, reflexive, secondPerson, possessed, owner, withoutTitles);
            var previous = current;
            current = new Capture();
            try
            {
                return Grammar.MakeAndList(objects, definite, serial, reflexive, secondPerson, possessed, owner, withoutTitles);
            }
            finally
            {
                localized = current.Products;
                current = previous;
            }
        }

        private static string OriginalAndCapture(IReadOnlyList<string> names, bool serial)
        {
            string original = Translator.MakeAndList(names, serial);
            if (current != null)
                current.Products = string.Join("、", names.Select(NarrativeDisplayPatch.Reference));
            return original;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var original = AccessTools.Method(typeof(Translator), nameof(Translator.MakeAndList));
            var calls = code.Where(instruction => instruction.Calls(original)).ToArray();
            if (calls.Length == 1)
                calls[0].operand = AccessTools.Method(typeof(NarrativeProductListPatch), nameof(OriginalAndCapture));
            return code;
        }
    }
}
