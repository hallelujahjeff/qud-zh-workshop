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
    using Directions = XRL.Rules.Directions;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Anatomy;
    using XRL.World.Capabilities;
    using XRL.World.Effects;
    using XRL.World.Parts;
    using XRL.World.Parts.Mutation;
    using XRL.World.Parts.Skill;
    using XRL.World.Quests;
    using XRL.World.Text;

    [HarmonyPatch(typeof(ReclamationSystem), nameof(ReclamationSystem.SpawnNephilim))]
    internal static class ReclamationArrivalPatch
    {
        internal static string DescribeDirection(GameObject source, GameObject target, bool general, bool useShort, out string direction)
        {
            direction = source.GetDirectionToward(target, general);
            return useShort ? Directions.GetDirectionShortDescription(direction) : Directions.GetDirectionDescription(direction);
        }

        internal static ReplaceBuilder Begin(string source, out bool localized)
        {
            localized = false;
            if (QuestText.IsChinese && source != null && QuestText.TryText("arrival:" + source, out string template))
            {
                localized = true;
                return template.StartReplace();
            }
            return source.StartReplace();
        }

        internal static string Name(string name, bool localized)
            => localized ? NativeParameterReplacers.StripRoundMarks(name) : name;

        internal static string Direction(string original, string direction, bool localized)
            => localized ? ThreatNoticeText.Place(direction) ?? (direction == "." ? "近处" : "某处") : original;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            var describe = AccessTools.Method(typeof(GameObject), nameof(GameObject.DescribeDirectionToward),
                new[] { typeof(GameObject), typeof(bool), typeof(bool) });
            var start = AccessTools.Method(typeof(GameText), nameof(GameText.StartReplace), new[] { typeof(string) });
            var shortName = AccessTools.PropertyGetter(typeof(GameObject), nameof(GameObject.ShortDisplayName));
            var set = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument),
                new[] { typeof(string), typeof(object), typeof(bool) });
            var descriptions = Enumerable.Range(0, code.Count).Where(i => code[i].Calls(describe)).ToArray();
            var frames = Enumerable.Range(0, code.Count).Where(i => code[i].Calls(start)).ToArray();
            var names = Enumerable.Range(0, code.Count).Where(i => code[i].Calls(shortName)).ToArray();
            var arguments = Enumerable.Range(2, code.Count - 4).Where(i => code[i - 2].LoadsConstant("direction")
                && code[i - 1].IsLdloc() && code[i].opcode == OpCodes.Ldc_I4_0 && code[i + 1].Calls(set)).ToArray();
            if (descriptions.Length != 1 || frames.Length != 1 || names.Length != 1 || arguments.Length != 1
                || !(descriptions[0] < frames[0] && frames[0] < names[0] && names[0] < arguments[0])
                || !new[] { descriptions[0], frames[0], arguments[0] }.All(i => PlaceNameGenerationPatch.Unlabelled(code[i])))
                return code;

            var direction = generator.DeclareLocal(typeof(string));
            var localized = generator.DeclareLocal(typeof(bool));
            void Replace(int index, string method, LocalBuilder output)
            {
                code[index].opcode = OpCodes.Call;
                code[index].operand = AccessTools.Method(typeof(ReclamationArrivalPatch), method);
                code.Insert(index, new CodeInstruction(OpCodes.Ldloca, output));
            }
            code.InsertRange(arguments[0], new[] { new CodeInstruction(OpCodes.Ldloc, direction),
                new CodeInstruction(OpCodes.Ldloc, localized), CodeInstruction.Call(typeof(ReclamationArrivalPatch), nameof(Direction)) });
            code.InsertRange(names[0] + 1, new[] { new CodeInstruction(OpCodes.Ldloc, localized),
                CodeInstruction.Call(typeof(ReclamationArrivalPatch), nameof(Name)) });
            Replace(frames[0], nameof(Begin), localized);
            Replace(descriptions[0], nameof(DescribeDirection), direction);
            return code;
        }
    }

    [HarmonyPatch]
    internal static class NarrativeRoutePatch
    {
        internal const string Scope = "HallelujahJeff.QudZh.Narrative";
        private const string Marker = Scope + ":";
        private static readonly HashSet<int> Destinations = NarrativeRouteRules.Rules.Select(row => row.Destination).ToHashSet();

        private static IEnumerable<MethodBase> TargetMethods() => NarrativeRouteRules.Rules.GroupBy(row => row.Caller)
            .Select(group => FixedNoticePatch.FindCaller(group.Key, group.First().Name)).Where(method => method != null);

        private static bool IsDestination(CodeInstruction code) => (code.opcode == OpCodes.Call || code.opcode == OpCodes.Callvirt)
            && code.operand is MethodInfo method && method.Module == typeof(GameObject).Module
            && Destinations.Contains(method.MetadataToken)
            && (method.Name is "DidX" or "DidXToY" or "XDidY" or "XDidYToZ" or "DidXToYWithZ" or "WDidXToYWithZ");

        internal static string Encode(string loc) => QuestText.IsChinese ? Marker + loc : null;
        private static string EncodeCount(string loc, int amount) => QuestText.IsChinese
            ? Marker + loc + "\n" + amount.ToString(CultureInfo.InvariantCulture) : null;
        private static string EncodeName(string loc, string name) => QuestText.IsChinese && !string.IsNullOrEmpty(name)
            ? Marker + loc + "\n" + name : null;
        private static string EncodeRank(string loc, Faction faction, string rank)
        {
            if (!QuestText.IsChinese || faction == null || string.IsNullOrEmpty(rank))
                return null;
            return EncodeName(loc, NarrativeDisplayPatch.Reference(faction.GetFormattedName()) + "\0" + faction.GetDisplayRank(rank));
        }

        private static string EncodeTaunt(string loc, string style, string kind, string topic, int roll, GameObject sampled)
        {
            if (!QuestText.IsChinese)
                return null;
            if (roll <= 50 && sampled != null)
                topic = CreatureNoticeText.VisibleName(sampled, shortName: true);
            else if (roll > 90)
                topic = ClassicInterfaceText.Find("QudL10n.RightPanelLog.LOC-004477", "Topic." + topic) ?? topic;
            return EncodeName(loc, style + "\0" + kind + "\0" + NativeParameterReplacers.StripRoundMarks(topic));
        }

        private static string EncodePricked(string loc, Tonic tonic, ExamineCriticalFailureEvent e)
            => QuestText.IsChinese ? EncodeName(loc, e.Actor == tonic.ParentObject ? "自己"
                : CreatureNoticeText.VisibleActor(tonic.ParentObject)) : null;

        private static string EncodeBludgeon(string loc, Cudgel_Bludgeon skill, GameObject target)
            => QuestText.IsChinese ? EncodeName(loc, target == skill.ParentObject ? "自己"
                : CreatureNoticeText.VisibleActor(skill.ParentObject)) : null;

        private static string EncodeChargeShove(string loc, MultiHorns part)
            => QuestText.IsChinese ? EncodeName(loc, CreatureNoticeText.VisibleActor(part.ParentObject)) : null;

        private static string EncodeStare(string loc, GameObject actor, List<GameObject> targets)
            => QuestText.IsChinese ? EncodeName(loc, string.Join("、", targets.Select(target => target == actor
                ? "自己" : CreatureNoticeText.VisibleActor(target)))) : null;

        private static string ProjectileCount(int count, string name, string plural, out string localized)
        {
            localized = QuestText.IsChinese ? count.ToString(CultureInfo.InvariantCulture) + "\0" + name : null;
#pragma warning disable CS0618 // Preserve the original producer for English and diagnostic output.
            return XRL.Extensions.Things(count, name, plural);
#pragma warning restore CS0618
        }

        internal static string Decode(ref string expectation)
        {
            if (expectation == null || !expectation.StartsWith(Marker, StringComparison.Ordinal))
                return null;
            string route = expectation.Substring(Marker.Length);
            expectation = null;
            return route;
        }

        internal static string Split(ref string site)
        {
            int separator = site.IndexOf('\n');
            if (separator < 0)
                return "";
            string payload = site.Substring(separator + 1);
            site = site.Substring(0, separator);
            return payload;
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
                else if (rule.Loc == "LOC-003093")
                {
                    var getRankTerm = AccessTools.Method(typeof(Faction), nameof(Faction.GetRankTerm), Type.EmptyTypes);
                    int[] producers = Enumerable.Range(Math.Max(0, index - 46), Math.Min(index, 46))
                        .Where(i => code[i].Calls(getRankTerm)).ToArray();
                    int rank = Array.FindIndex(original.GetParameters(), parameter => parameter.Name == "Rank"
                        && parameter.ParameterType == typeof(string));
                    if (producers.Length != 1 || rank < 0)
                        continue;
                    var faction = generator.DeclareLocal(typeof(Faction));
                    insertions.Add((producers[0], new[] { new CodeInstruction(OpCodes.Dup), new CodeInstruction(OpCodes.Stloc, faction) }));
                    use.Add(new CodeInstruction(OpCodes.Ldloc, faction));
                    use.Add(new CodeInstruction(OpCodes.Ldarg_S, (byte)(rank + (original.IsStatic ? 0 : 1))));
                    encoder = nameof(EncodeRank);
                }
                else if (rule.Loc == "LOC-004477")
                {
                    int sample = code.FindIndex(op => op.operand is MethodInfo call && call.Name == "GetAnObject"
                        && call.DeclaringType == typeof(Qud.API.EncountersAPI) && call.ReturnType == typeof(GameObject));
                    var locals = original.GetMethodBody().LocalVariables;
                    if (!code[index].Calls((MethodInfo)stock[stockCalls[ordinal]].operand) || sample < 0 || sample >= index
                        || locals.Count < 4 || locals[0].LocalType != typeof(string) || locals[1].LocalType != typeof(string)
                        || locals[2].LocalType != typeof(string) || locals[3].LocalType != typeof(int))
                        continue;
                    var sampled = generator.DeclareLocal(typeof(GameObject));
                    insertions.Add((sample + 1, new[] { new CodeInstruction(OpCodes.Dup), new CodeInstruction(OpCodes.Stloc, sampled) }));
                    use.AddRange(new[] { CodeInstruction.LoadLocal(0), CodeInstruction.LoadLocal(1), CodeInstruction.LoadLocal(2),
                        CodeInstruction.LoadLocal(3), new CodeInstruction(OpCodes.Ldloc, sampled) });
                    encoder = nameof(EncodeTaunt);
                }
                else if (rule.Loc == "LOC-004125")
                {
                    if (original.DeclaringType != typeof(Tonic) || original.GetParameters()[0].ParameterType != typeof(ExamineCriticalFailureEvent))
                        continue;
                    use.Add(CodeInstruction.LoadArgument(0));
                    use.Add(CodeInstruction.LoadArgument(1));
                    encoder = nameof(EncodePricked);
                }
                else if (rule.Loc == "LOC-005313")
                {
                    var locals = original.GetMethodBody().LocalVariables;
                    if (original.DeclaringType != typeof(Cudgel_Bludgeon) || locals.Count < 2 || locals[1].LocalType != typeof(GameObject))
                        continue;
                    use.Add(CodeInstruction.LoadArgument(0));
                    use.Add(CodeInstruction.LoadLocal(1));
                    encoder = nameof(EncodeBludgeon);
                }
                else if (rule.Loc == "LOC-005974")
                {
                    if (original.DeclaringType != typeof(MultiHorns))
                        continue;
                    use.Add(CodeInstruction.LoadArgument(0));
                    encoder = nameof(EncodeChargeShove);
                }
                else if (rule.Loc == "LOC-005418")
                {
                    if (!original.IsStatic || original.GetParameters()[0].ParameterType != typeof(GameObject)
                        || original.GetMethodBody().LocalVariables.Count <= 3
                        || original.GetMethodBody().LocalVariables[3].LocalType != typeof(List<GameObject>))
                        continue;
                    use.Add(CodeInstruction.LoadArgument(0));
                    use.Add(CodeInstruction.LoadLocal(3));
                    encoder = nameof(EncodeStare);
                }
                else if (rule.Loc == "LOC-003452" || rule.Loc == "LOC-004355" || rule.Loc == "LOC-004360")
                {
                    bool count = rule.Loc == "LOC-004355";
                    bool names = rule.Loc == "LOC-004360";
                    var stockProducer = count ? AccessTools.Method(typeof(XRL.Extensions), "Things",
                        new[] { typeof(int), typeof(string), typeof(string) }) : names
                        ? NarrativeProductListPatch.StockNames : NarrativeProductListPatch.Stock;
                    int[] producers = Enumerable.Range(Math.Max(0, index - 32), Math.Min(index, 32))
                        .Where(i => code[i].Calls(stockProducer)).ToArray();
                    if (producers.Length != 1)
                        continue;
                    int producer = producers[0];
                    var products = generator.DeclareLocal(typeof(string));
                    insertions.Add((producer, new[] { new CodeInstruction(OpCodes.Ldloca, products) }));
                    code[producer].operand = count ? AccessTools.Method(typeof(NarrativeRoutePatch), nameof(ProjectileCount))
                        : AccessTools.Method(typeof(NarrativeProductListPatch), names ? nameof(NarrativeProductListPatch.MakeNames)
                            : nameof(NarrativeProductListPatch.MakeProducts));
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
        private const string Scope = NarrativeRoutePatch.Scope;
        private const string PowerActionScope = "QudL10n.RightPanelLog.PowerAction";
        private static readonly Regex Article = new Regex(@"\A((?:(?:\{\{[a-zA-Z-]+\|)|(?:[&^][a-zA-Z]))*)(?:the|some|a|an) ",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Owner = new Regex(@"\A((?:(?:\{\{[a-zA-Z-]+\|)|(?:[&^][a-zA-Z]))*)(your|his|her|its|their) ",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex Ownership = new Regex(@"\A((?:(?:\{\{[^{}|]+\|)|(?:[&^][a-zA-Z]))*)(your|his|her|its|their|our)(\s+|(?=(?:\}\})*\z))",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        private static readonly Regex PossessiveSuffix = new Regex(@"(?<=\S)(?:['’]s|(?<=s)['’])((?:\}\})*)(?:\s+|\z)",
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

        internal static string OwnedReference(string text)
        {
            if (string.IsNullOrEmpty(text))
                return "";
            text = Article.Replace(text, "$1").Trim();
            string pronouns = Ownership.Replace(text, match => match.Groups[1].Value + (match.Groups[2].Value.ToLowerInvariant() switch
            {
                "your" => "你的", "his" => "他的", "her" => "她的", "its" => "它的",
                "their" => "其", "our" => "我们的",
                _ => match.Groups[2].Value,
            }), 1);
            return pronouns != text ? pronouns : PossessiveSuffix.Replace(text, "的$1", 1);
        }

        internal static string ArchiveActionActor(GameObject actor)
        {
            string subject = CreatureNoticeText.VisibleActor(actor);
            return !actor.IsPlayer() && actor.Holder is GameObject holder
                ? CreatureNoticeText.VisibleActor(holder) + "的" + subject : subject;
        }

        internal static string ArchiveActionLocation(GameObject actor, string originalDescription)
        {
            if (string.IsNullOrEmpty(originalDescription))
                return "";
            string direction = The.Player?.GetDirectionToward(actor, false);
            if (direction == ".")
                return "在这里";
            if (direction == "?")
                return "在某处";
            return ThreatNoticeText.Place(direction) is string place ? "在" + place : "";
        }

        internal static string Tail(string raw, string prefix)
            => raw != null && raw.StartsWith(prefix, StringComparison.Ordinal) && raw.Length > prefix.Length
                ? raw.Substring(prefix.Length) : null;

        internal static string Direction(string source, bool moving)
        {
            if (string.IsNullOrEmpty(source))
                return "";
            if (Directions.TryGetValue(source, out string translated))
                return moving && translated.EndsWith("边", StringComparison.Ordinal)
                    ? "向" + translated.Substring(0, translated.Length - 1) : "在" + translated;
            if (source.Any(ch => ch >= '\u3400' && ch <= '\u9fff'))
                return source.StartsWith("在", StringComparison.Ordinal) || source.StartsWith("向", StringComparison.Ordinal)
                    || source.StartsWith("往", StringComparison.Ordinal) ? source : "在" + source;
            return null;
        }

        internal static string StationaryDirection(string source)
        {
            string compass = Tail(source, "往 ")?.Trim();
            if (source != null && source.StartsWith("朝", StringComparison.Ordinal) && source.EndsWith("边", StringComparison.Ordinal))
                compass = source.Substring(1, source.Length - 2).Trim();
            if (compass is "北" or "南" or "东" or "西" or "东北" or "西北" or "东南" or "西南")
                return "在" + compass + "边";
            return Direction(source, moving: false);
        }

        private static string TrajectoryAction(string verb) => verb switch
        {
            "reflect" or "reflects" or "反射" => "reflect",
            "refract" or "refracts" or "折射" => "refract",
            "deflect" or "deflects" or "偏转" => "deflect",
            _ => null,
        };

        internal static string ProjectileReference(GameObject projectile, string name)
        {
            string original = ConsoleLib.Console.Markup.Strip(NativeParameterReplacers.StripRoundMarks(projectile.Render?.DisplayName ?? name));
            return original.Length > 0 && Strings.TryGetString("QudL10n.ItemEquipment.GeneratedName.Blueprint." + projectile.Blueprint,
                original, out string translated) && !string.IsNullOrEmpty(translated)
                ? name.Replace(original, ConsoleLib.Console.Markup.Strip(translated)) : name;
        }

        private static string PowerExtra(string original, out string toolPrefix)
        {
            toolPrefix = "";
            string extra = NativeParameterReplacers.StripRoundMarks(original).Trim();
            if (extra.Length == 0)
                return "";
            if (extra[0] is ',' or '，' or ';' or '；')
                extra = extra[1..].TrimStart();
            string tool = Tail(extra, "with ");
            if (tool != null)
            {
                if (tool.EndsWith(" key", StringComparison.Ordinal) && Strings.TryGetString(PowerActionScope, "key", out string key))
                    tool = tool[..^3] + key;
                if (!ConsoleLib.Console.Markup.Strip(tool).Any(ch => ch is >= '\u3400' and <= '\u9fff'))
                    return null;
                toolPrefix = "用" + CombatNoticeText.Reference(tool);
                return "";
            }
            else if (!ConsoleLib.Console.Markup.Strip(extra).Any(ch => ch is >= '\u3400' and <= '\u9fff'))
                return null;
            return "，" + extra.TrimEnd('。', '.');
        }

        private static bool PowerAction(string verb, string preposition, out string frame, out string action, out string control)
        {
            frame = action = control = "";
            if (string.IsNullOrEmpty(verb))
                return false;
            if (preposition is "on" or "off" or "up")
                verb += " " + preposition;
            else if (!string.IsNullOrEmpty(preposition) && !Strings.TryGetString(PowerActionScope, "Control:" + preposition, out control))
                return false;
            if (!Strings.TryGetString(PowerActionScope, "Verb:" + verb, out action) || string.IsNullOrEmpty(action))
                return false;
            return Strings.TryGetString(PowerActionScope, verb is "wind" or "wind up" ? "Wind"
                : string.IsNullOrEmpty(control) ? "Device" : "Control", out frame);
        }

        private static void Display(string site, TextBuilder message, int actorEnd, int targetStart, int targetEnd,
            string direction, GameObject actor, GameObject target, string verb, string preposition, string extra)
        {
            if (site == null || targetStart < 0 || targetEnd < targetStart || targetEnd > message.Length
                || actorEnd > targetStart || !QuestText.IsChinese)
                return;
            if (site.StartsWith(ProjectileFlightText.Route, StringComparison.Ordinal))
            {
                string flight = ProjectileFlightText.Narrative(site[ProjectileFlightText.Route.Length..],
                    actor, target, verb, preposition, extra);
                if (flight != null)
                    message.Clear().Append(flight);
                return;
            }
            string payload = NarrativeRoutePatch.Split(ref site);
            string key = site;
            string amount = "";
            string head = "";
            string detail = "";
            string action = "";
            bool itemConversion = site == "LOC-003452";
            string control = "";
            string toolPrefix = "";
            string powerFrame = null;
            bool power = site is "LOC-004560" or "LOC-004568" or "LOC-004576" or "LOC-004584";
            if (site == "LOC-002996")
            {
                if (verb is "slough" or "蜕下" or "脱落")
                    key += ":slough";
                else if (verb is not ("lay" or "产下"))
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
            else if (itemConversion)
            {
                if (string.IsNullOrEmpty(payload) || !NarrativeDualDisplayPatch.StockItemConversion(verb, extra))
                    return;
                if (verb != "tumble")
                    key += ":" + verb;
            }
            else if (site == "LOC-005320")
            {
                head = ConkHead(target, Tail(extra, "on "), out bool single);
                if (head == null)
                    return;
                if (single)
                    key += ":single";
            }
            else if (site == "LOC-001172")
            {
                const string verbJoin = " pass through ";
                string fragment = Tail(extra, ", but ");
                int end = fragment?.IndexOf(verbJoin, StringComparison.Ordinal) ?? -1;
                int start = fragment?.IndexOf(' ') ?? -1;
                if (start < 0 || start >= end)
                    return;
                detail = BodyPartName(fragment.Substring(start + 1, end - start - 1));
            }
            else if (site == "LOC-002884")
                detail = NativeParameterReplacers.StripRoundMarks(Reference(Tail(extra, "with ")));
            else if (site == "LOC-003304")
                detail = BodyPartName(extra);
            else if (site is "LOC-004280" or "LOC-005900")
            {
                string trajectory = TrajectoryAction(verb);
                if (trajectory == null)
                    return;
                key += ":" + trajectory;
            }
            else if (power)
            {
                detail = PowerExtra(extra, out toolPrefix);
                if (detail == null)
                    return;
                if (verb == "press" && preposition == "the power button on")
                {
                    if (detail.Length > 0 || toolPrefix.Length > 0)
                        key += ":extra";
                }
                else if (!PowerAction(verb, preposition, out powerFrame, out action, out control))
                    return;
            }
            else if (site is "LOC-004926" or "LOC-005594")
                key += verb == "set" ? ":1" : verb == "lay" ? ":2" : ":unknown";
            else if (site == "LOC-005556")
                key += verb switch { "dive" => ":Dive", "rocket jump" or "火箭跳" or "火箭跳跃" => ":RocketJump", "leap" => ":Leap", _ => ":unknown" };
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

            string template = powerFrame;
            if ((template == null && !Strings.TryGetString(Scope, Scope + ":" + key, out template)) || string.IsNullOrEmpty(template)
                || (!power && template.Contains("=detail=") && string.IsNullOrEmpty(detail)))
                return;
            // The stock builder already selected the name form and attached its color.
            string subject = actorEnd < 0 ? "你" : Reference(message.ToString(0, actorEnd));
            string name = actor == target ? "自己" : target.IsPlayer() ? "你" : Reference(message.ToString(targetStart, targetEnd - targetStart));
            if (site is "LOC-003467" or "LOC-004471" or "LOC-005331" or "LOC-005343" or "LOC-005354"
                or "LOC-005523" or "LOC-005534" or "LOC-005540" or "LOC-005546" or "LOC-005556"
                or "LOC-005950" or "LOC-005956" or "LOC-005962" or "LOC-005968")
            {
                subject = ArchiveActionActor(actor);
                if (actor != target)
                    name = CreatureNoticeText.VisibleActor(target);
            }
            if (itemConversion)
            {
                subject = NativeParameterReplacers.StripRoundMarks(subject);
                name = NativeParameterReplacers.StripRoundMarks(name);
                payload = NativeParameterReplacers.StripRoundMarks(payload);
            }
            if (site == "LOC-000937")
            {
                if (actorEnd >= 0)
                    subject = CombatNoticeText.Reference(message.ToString(0, actorEnd));
                name = NativeParameterReplacers.StripRoundMarks(name);
            }
            if (site == "LOC-005320")
            {
                subject = NativeParameterReplacers.StripRoundMarks(subject);
                name = NativeParameterReplacers.StripRoundMarks(name);
            }
            bool projectile = site is "LOC-004280" or "LOC-005900" or "LOC-005905" or "LOC-005922";
            if (power || projectile || site is "LOC-002417" or "LOC-002884" or "LOC-002996" or "LOC-004865" or "LOC-004876" or "LOC-004885" or "LOC-004900"
                or "LOC-003049" or "LOC-003152" or "LOC-003171" or "LOC-004921" or "LOC-004926" or "LOC-004932" or "LOC-005477"
                or "LOC-005583" or "LOC-005594" or "LOC-006001" or "LOC-006007" or "LOC-006012" or "LOC-006073")
            {
                if (actorEnd >= 0)
                    subject = CombatNoticeText.Reference(message.ToString(0, actorEnd));
                if (actor != target && !target.IsPlayer())
                {
                    name = CombatNoticeText.Reference(message.ToString(targetStart, targetEnd - targetStart));
                    if (projectile)
                        name = ProjectileReference(target, name);
                }
            }
            if (site == "LOC-006073")
                name = actor == target ? "自己身上" : target.IsPlayer() ? "你身上" : CreatureNoticeText.VisibleName(target) + "中";
            direction = site == "LOC-005905" ? StationaryDirection(direction) : Direction(direction, site == "LOC-005562");
            if (direction == null && template.Contains("=direction="))
                return;
            string localized = template.StartReplace().SetArgument("actor", subject, Silent: true)
                .SetArgument("target", name, Silent: true).SetArgument("direction", direction ?? "", Silent: true)
                .SetArgument("recipe", (site == "LOC-004471" ? NativeParameterReplacers.StripRoundMarks(extra) : extra) ?? "", Silent: true)
                .SetArgument("amount", amount, Silent: true)
                .SetArgument("count", payload, Silent: true).SetArgument("shieldName", CombatNoticeText.Reference(Reference(payload)), Silent: true)
                .SetArgument("products", payload, Silent: true).SetArgument("head", head, Silent: true)
                .SetArgument("detail", detail ?? "", Silent: true).SetArgument("action", action, Silent: true)
                .SetArgument("control", control ?? "", Silent: true).SetArgument("tool", toolPrefix, Silent: true).ToString();
            message.Clear().Append(localized);
        }

        private static string HeadName(string name)
            => !string.IsNullOrEmpty(name) && Strings.TryGetString(Scope, Scope + ":Head:" + name.ToLowerInvariant(), out string value)
                ? value : null;

        private static string BodyPartName(string name)
        {
            if (string.IsNullOrEmpty(name))
                return null;
            string bare = ConsoleLib.Console.Markup.Strip(name);
            string translated = HeadName(bare);
            int space = bare.IndexOf(' ');
            if (translated == null && space > 0 && HeadPositions.TryGetValue(bare.Substring(0, space), out string position)
                && HeadName(bare.Substring(space + 1)) is string partName)
                translated = position + partName;
            return translated == null ? null : name.Replace(bare, translated);
        }

        internal static string ConkPart(string ordinal)
        {
            string name = NativeParameterReplacers.StripRoundMarks(ordinal);
            string plain = ConsoleLib.Console.Markup.Strip(name);
            if (BodyPartName(name) is string reviewed)
                return reviewed;
            if (!string.IsNullOrEmpty(plain) && NativeParameterReplacers.DescribePart(plain, concise: false, out string translated))
                return name.Replace(plain, translated);
            return plain != null && plain.Any(ch => ch is >= '\u3400' and <= '\u9fff') ? name : null;
        }

        internal static string ConkParts(IEnumerable<BodyPart> parts)
        {
            string[] names = parts.Select(part => HeadName(part.VariantType ?? part.Type)).Distinct().ToArray();
            if (names.Length == 0 || names.Contains(null))
                return null;
            if (names.Length == 1)
                return names[0] == HeadName("Head") ? "一颗头" : "一处" + names[0];
            return "一处头部（" + string.Join("或", names) + "）";
        }

        internal static string ConkHead(GameObject target, string location, out bool single)
        {
            single = location != null && location.StartsWith("the ", StringComparison.Ordinal);
            if (single)
                return ConkPart(location[4..]);
            if (location == null || !location.StartsWith("one of ", StringComparison.Ordinal) || target.Body == null)
                return null;
            var parts = target.Body.GetPart("Head");
            return parts.Count < 2 ? null : ConkParts(parts);
        }

        internal static int Capture(string site, TextBuilder message) => site == null ? 0 : message.Length;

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

        internal static bool SameWindow(List<CodeInstruction> left, List<CodeInstruction> right, int center)
            => Enumerable.Range(center - 2, 5).All(i => left[i].opcode == right[i].opcode
                && (!(right[i].operand is MemberInfo || right[i].operand is string) || Equals(left[i].operand, right[i].operand)));
    }

    [HarmonyPatch(typeof(Messaging), "WDidXToYWithZ")]
    internal static class NarrativeDualDisplayPatch
    {
        private const string Scope = NarrativeRoutePatch.Scope;

        private static string Location(string source)
        {
            if (source != null)
            {
                foreach (string pronoun in new[] { "its", "his", "her", "their", "your" })
                {
                    string prefix = "to " + pronoun + " ";
                    if (source.StartsWith(prefix, StringComparison.Ordinal))
                        return NarrativeDisplayPatch.Direction("to the " + source.Substring(prefix.Length), moving: false);
                }
            }
            return NarrativeDisplayPatch.Direction(source, moving: false);
        }

        internal static bool StockItemConversion(string verb, string preposition)
            => (verb, preposition) is ("tumble" or "strip", "into") or ("spin", null or "" or "into");

        internal static string Conversion(string verb, string preposition)
        {
            if (!string.IsNullOrEmpty(preposition) && preposition is not ("into" or "成" or "变成"))
                return null;
            string action = verb switch
            {
                "convert" or "转换" => "转换", "grind" or "研磨" => "磨", "crush" or "碾碎" => "碾",
                "press" or "压制" => "压", "break down" or "拆解" => "拆解", "melt" or "熔化" => "熔",
                "process" or "加工" => "加工", _ => null,
            };
            return action == null ? null : action + "成了";
        }

        private static string ObjectText(TextBuilder message, int start, int end, GameObject actor, GameObject value, bool self)
        {
            if (self && value == actor)
                return "自己";
            if (value.IsPlayer())
                return "你";
            return NarrativeDisplayPatch.Reference(message.ToString(start, end - start));
        }

        private static void Display(string site, TextBuilder message, int actorEnd, int directStart, int directEnd,
            int indirectStart, int indirectEnd, GameObject actor, GameObject direct, GameObject indirect,
            string verb, string preposition, string extra, string subjectOverride)
        {
            if (site == null || !QuestText.IsChinese || actorEnd > directStart || directStart < 0 || directEnd < directStart
                || indirectStart < directEnd || indirectEnd < indirectStart || indirectEnd > message.Length)
                return;
            string key = site;
            string direction = "";
            string conversion = "";
            bool itemConversion = site == "LOC-003457";
            if (itemConversion)
            {
                if (!StockItemConversion(verb, preposition))
                    return;
                key += ":" + verb;
            }
            else if (site == "LOC-003566")
            {
                key += preposition switch { "里" => ":in", "上" => ":on", _ => ":" + preposition };
                direction = Location(extra);
                if (direction == null)
                    return;
                if (direction.Length > 0)
                    direction = "（" + direction + "）";
            }
            else if (site == "LOC-003876")
            {
                conversion = Conversion(verb, preposition);
                if (conversion == null)
                    return;
            }
            else if (site == "LOC-004119")
                key += verb == "apply" ? ":applyto" : ":" + verb;

            if (!Strings.TryGetString(Scope, Scope + ":" + key, out string template) || string.IsNullOrEmpty(template))
                return;
            bool self = subjectOverride == null;
            string subject = actorEnd < 0 ? "你" : NarrativeDisplayPatch.Reference(message.ToString(0, actorEnd));
            string directName = ObjectText(message, directStart, directEnd, actor, direct, self);
            string indirectName = indirect == direct && (!self || indirect != actor) && !indirect.IsPlayer()
                ? "它" : ObjectText(message, indirectStart, indirectEnd, actor, indirect, self);
            if (site == "LOC-003876")
            {
                subject = NarrativeDisplayPatch.ArchiveActionActor(actor);
                directName = NativeParameterReplacers.StripRoundMarks(CombatNoticeText.Actor(direct));
                indirectName = NativeParameterReplacers.StripRoundMarks(CombatNoticeText.Actor(indirect));
            }
            if (site is "LOC-005483" or "LOC-005493")
            {
                subject = NarrativeDisplayPatch.ArchiveActionActor(actor);
                directName = direct == actor ? "自己" : CreatureNoticeText.VisibleActor(direct);
                indirectName = CreatureNoticeText.VisibleName(indirect, shortName: true);
            }
            if (itemConversion || site is "LOC-003645" or "LOC-003652")
            {
                subject = NativeParameterReplacers.StripRoundMarks(subject);
                directName = NativeParameterReplacers.StripRoundMarks(directName);
                indirectName = NativeParameterReplacers.StripRoundMarks(indirectName);
            }
            string localized = template.StartReplace().SetArgument("actor", subject, Silent: true)
                .SetArgument("direct", directName, Silent: true).SetArgument("indirect", indirectName, Silent: true)
                .SetArgument("direction", direction, Silent: true).SetArgument("conversion", conversion, Silent: true).ToString();
            message.Clear().Append(localized);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator,
            MethodBase original)
        {
            var code = instructions.ToList();
            var stock = PatchProcessor.GetOriginalInstructions(original);
            var locals = original.GetMethodBody().LocalVariables;
            var route = generator.DeclareLocal(typeof(string));
            int expectation = Array.FindIndex(original.GetParameters(), parameter => parameter.Name == "ExpectMessage");
            if (expectation < 0)
                return code;
            void InsertAt(int index, params CodeInstruction[] inserted)
            {
                inserted[0].labels.AddRange(code[index].labels);
                code[index].labels.Clear();
                code.InsertRange(index, inserted);
            }

            int[] anchors = { 68, 133, 140, 233, 276, 508, 593, 679, 686, 783, 839 };
            if (stock.Count == 848 && code.Count == stock.Count && locals.Count == 24
                && locals[0].LocalType == typeof(TextBuilder) && locals[13].LocalType == typeof(TextBuilder)
                && anchors.All(i => NarrativeDisplayPatch.SameWindow(code, stock, i)))
            {
                var actorEnd = generator.DeclareLocal(typeof(int));
                var directStart = generator.DeclareLocal(typeof(int));
                var directEnd = generator.DeclareLocal(typeof(int));
                var indirectStart = generator.DeclareLocal(typeof(int));
                var indirectEnd = generator.DeclareLocal(typeof(int));
                var capture = AccessTools.Method(typeof(NarrativeDisplayPatch), nameof(NarrativeDisplayPatch.Capture));
                CodeInstruction Builder(bool player) => player
                    ? new CodeInstruction(OpCodes.Ldloc_0) : new CodeInstruction(OpCodes.Ldloc_S, (byte)13);
                void At(int index, bool player, LocalBuilder local)
                    => InsertAt(index, new CodeInstruction(OpCodes.Ldloc, route), Builder(player),
                        new CodeInstruction(OpCodes.Call, capture), new CodeInstruction(OpCodes.Stloc, local));
                void Render(int index, bool player)
                    => InsertAt(index, new CodeInstruction(OpCodes.Ldloc, route), Builder(player),
                        player ? new CodeInstruction(OpCodes.Ldc_I4_M1) : new CodeInstruction(OpCodes.Ldloc, actorEnd),
                        new CodeInstruction(OpCodes.Ldloc, directStart), new CodeInstruction(OpCodes.Ldloc, directEnd),
                        new CodeInstruction(OpCodes.Ldloc, indirectStart), new CodeInstruction(OpCodes.Ldloc, indirectEnd),
                        new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldarg_3), new CodeInstruction(OpCodes.Ldarg_S, (byte)5),
                        new CodeInstruction(OpCodes.Ldarg_1), new CodeInstruction(OpCodes.Ldarg_S, (byte)4),
                        new CodeInstruction(OpCodes.Ldarg_S, (byte)6), new CodeInstruction(OpCodes.Ldarg_S, (byte)8),
                        CodeInstruction.Call(typeof(NarrativeDualDisplayPatch), nameof(Display)));

                Render(839, false);
                At(783, false, indirectEnd);
                At(686, false, indirectStart);
                At(679, false, directEnd);
                At(593, false, directStart);
                At(508, false, actorEnd);
                Render(276, true);
                At(233, true, indirectEnd);
                At(140, true, indirectStart);
                At(133, true, directEnd);
                At(68, true, directStart);
            }
            InsertAt(0, new CodeInstruction(OpCodes.Ldarga_S, (byte)expectation),
                CodeInstruction.Call(typeof(NarrativeRoutePatch), nameof(NarrativeRoutePatch.Decode)), new CodeInstruction(OpCodes.Stloc, route));
            return code;
        }
    }

    [HarmonyPatch(typeof(LatchedOnto), nameof(LatchedOnto.Expired))]
    internal static class NarrativeLatchReleasePatch
    {
        private const string Scope = NarrativeRoutePatch.Scope;

        private static string Release(string[] parts)
        {
            if (!QuestText.IsChinese || (parts.Length != 5 && parts.Length != 9) || parts[0] != parts[2])
                return string.Concat(parts);
            bool player = parts.Length == 5;
            if ((player && parts[4] != " you.") || (!player && (parts[7] != parts[0] || parts[8] != ".")))
                return string.Concat(parts);
            string target = player ? "你" : NarrativeDisplayPatch.Reference(parts[5] + parts[6]);
            string key = Scope + (player ? ":Release:Player" : ":Release:Other");
            if (!Strings.TryGetString(Scope, key, out string template) || string.IsNullOrEmpty(template))
                return string.Concat(parts);
            string source = NarrativeDisplayPatch.OwnedReference(parts[1]);
            return template.StartReplace().SetArgument("source", source, Silent: true)
                .SetArgument("subject", target, Silent: true).SetArgument("color", parts[0] ?? "", Silent: true).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var stock = PatchProcessor.GetOriginalInstructions(original);
            if (code.Count != stock.Count)
                return code;
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var release = AccessTools.Method(typeof(NarrativeLatchReleasePatch), nameof(Release));
            int[] offsets = FixedNoticePatch.StockOffsets(stock);
            foreach (var rule in NarrativeRouteRules.ReleaseRules.Where(row => row.Caller == original.MetadataToken))
            {
                int index = Array.IndexOf(offsets, rule.Offset);
                if (index >= 3 && code[index].operand is MethodInfo call && call.MetadataToken == rule.Destination
                    && code[index - 3].Calls(concat) && NarrativeDisplayPatch.SameWindow(code, stock, index - 1))
                    code[index - 3].operand = release;
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(Messaging), "XDidY")]
    internal static class NarrativeActorDisplayPatch
    {
        private const string Scope = NarrativeRoutePatch.Scope;
        private static readonly HashSet<string> LossSites = new HashSet<string>
            { "LOC-001774", "LOC-001779", "LOC-001785", "LOC-002012", "LOC-002017", "LOC-002022", "LOC-002027", "LOC-002052", "LOC-002057" };

        private static string Text(string key) => Strings.TryGetString(Scope, Scope + ":" + key, out string value) ? value : null;

        private static string Loss(string extra)
        {
            if (string.IsNullOrEmpty(extra))
                return null;
            const string wound = " from another wound";
            const string amount = " so much";
            if (extra.EndsWith(wound, StringComparison.Ordinal))
                extra = extra.Substring(0, extra.Length - wound.Length);
            else if (extra.EndsWith(amount, StringComparison.Ordinal))
                extra = extra.Substring(0, extra.Length - amount.Length);
            var kind = extra.Substring(extra.LastIndexOf(' ') + 1);
            return LossName(kind);
        }

        internal static string LossName(string kind)
        {
            string name = NativeParameterReplacers.StripRoundMarks(kind).Trim();
            if (CirculatoryNoticeText.Word(name) is string word)
                return word;
            string reviewed = Text("Loss:" + name);
            if (reviewed != null)
                return reviewed;
            return name.Any(ch => ch is >= '\u3400' and <= '\u9fff') && !name.Any(ch => ch is >= 'a' and <= 'z' or >= 'A' and <= 'Z')
                ? name : null;
        }

        private static string Restraint(string extra)
        {
            if (NarrativeDisplayPatch.Tail(extra, "stuck in ") is string obstacle)
                return Text("State:stuck in")?.StartReplace()
                    .SetArgument("target", NarrativeDisplayPatch.Reference(obstacle), Silent: true).ToString();
            if (NarrativeDisplayPatch.Tail(extra, "grabbed by ") is string holder)
                return Text("State:grabbed by")?.StartReplace()
                    .SetArgument("target", NarrativeDisplayPatch.Reference(holder), Silent: true).ToString();
            return Text("State:" + extra) ?? NarrativeDisplayPatch.Reference(extra);
        }

        private static void Display(string site, TextBuilder message, int actorEnd, string direction,
            string verb, string extra, string color, GameObject subject)
        {
            if (site == null || !QuestText.IsChinese)
                return;
            string payload = NarrativeRoutePatch.Split(ref site);
            string playerLine = actorEnd >= 0 ? null : site switch
            {
                "LOC-003274" => "You teleport.", "LOC-004610" => "You are revealed!", _ => null,
            };
            if (playerLine != null && ClassicInterfaceText.Find("QudL10n." + site, playerLine) is string playerMessage)
            {
                message.Clear().Append(playerMessage);
                return;
            }
            string key = site;
            string detail = "";
            string detail2 = "";
            switch (site)
            {
                case "LOC-000814":
                    if (actorEnd < 0)
                        key += ":player";
                    break;
                case "LOC-003310":
                    if (!string.IsNullOrEmpty(direction))
                        key += ":located";
                    break;
                case "LOC-004125":
                    detail = payload;
                    break;
                case "LOC-004458":
                    detail = NativeParameterReplacers.StripRoundMarks(NarrativeDisplayPatch.Tail(extra, "the mutation "));
                    break;
                case "LOC-004916":
                    detail = NativeParameterReplacers.StripRoundMarks(NarrativeDisplayPatch.Tail(extra, "the skill "));
                    break;
                case "LOC-004477":
                    string[] taunt = payload.Split('\0');
                    if (taunt.Length != 3)
                        return;
                    string style = Text(site + ":Style." + taunt[0]);
                    string kind = Text(site + ":Kind." + taunt[1]);
                    if (style == null || kind == null)
                        return;
                    detail = NativeParameterReplacers.StripRoundMarks(kind).StartReplace()
                        .SetArgument("style", NativeParameterReplacers.StripRoundMarks(style), Silent: true).ToString();
                    detail2 = taunt[2];
                    break;
                case "LOC-005313":
                    if (!string.IsNullOrEmpty(payload)
                        && CharacterSheetText.Frame("QudL10n.RightPanelLog.CudgelBludgeon", "Reel",
                            ("target", CreatureNoticeText.VisibleActor(subject)), ("source", payload)) is string bludgeon)
                    {
                        message.Clear().Append(bludgeon);
                        return;
                    }
                    const string bludgeoning = " bludgeoning";
                    string owner = NarrativeDisplayPatch.Tail(extra, "from the force of ");
                    if (owner == null || !owner.EndsWith(bludgeoning, StringComparison.Ordinal))
                        return;
                    detail = CombatNoticeText.Reference(owner[..^bludgeoning.Length]);
                    break;
                case "LOC-005974":
                    if (!string.IsNullOrEmpty(payload))
                    {
                        detail = payload;
                        break;
                    }
                    const string effect = " charge!";
                    string possessive = NarrativeDisplayPatch.Tail(extra, "shoved by ");
                    if (possessive == null || !possessive.EndsWith(effect, StringComparison.Ordinal))
                        return;
                    string name = possessive.Substring(0, possessive.Length - effect.Length);
                    detail = name is "your" or "Your" ? "你" : NarrativeDisplayPatch.Reference(name.TrimEnd('\'').EndsWith("'s", StringComparison.Ordinal)
                        ? name.Substring(0, name.Length - 2) : name.TrimEnd('\''));
                    break;
                case "LOC-005862":
                case "LOC-005867":
                    string breath = extra is "a cone of" or "a cone of " ? "" : NarrativeDisplayPatch.Tail(extra, "a cone of ");
                    if (breath == null)
                        return;
                    detail = NativeParameterReplacers.StripRoundMarks(breath).Trim();
                    if (detail.Length > 0)
                        key += Text(site + ":" + detail) != null ? ":" + detail : ":custom";
                    break;
                case "LOC-000916":
                case "LOC-002499":
                    key += ":" + verb;
                    break;
                case "LOC-003500":
                    key += verb switch
                    {
                        "detonate" or "explode" or "引爆" or "爆炸" => ":detonate",
                        "deploy" or "展开" or "部署" or "布设" => ":deploy",
                        "activate" or "启动" or "激活" => ":activate",
                        _ => ":unknown",
                    };
                    break;
                case "LOC-000921":
                    if (verb != "die")
                        return;
                    break;
                case "LOC-002625":
                    detail = NativeParameterReplacers.TravelAction(verb);
                    if (detail == null)
                        return;
                    key += detail switch { "消失了" => ":disappear", "出现了" => ":appear", _ => ":custom" };
                    break;
                case "LOC-003002":
                    if (verb != "hatch")
                        return;
                    break;
                case "LOC-003256":
                    key += extra switch
                    {
                        "a cloud of steam to cool off" => ":steam",
                        "a cloud of cryogenic mist to heat up" => ":mist",
                        _ => ":unknown",
                    };
                    break;
                case "LOC-004853":
                    if (extra == null || !extra.StartsWith("to ", StringComparison.Ordinal)
                        || !extra.EndsWith(" stance", StringComparison.Ordinal))
                        return;
                    key += ":" + extra.Substring(3, extra.Length - 10);
                    break;
                case "LOC-002380":
                    if (string.IsNullOrEmpty(extra))
                        key += ":empty";
                    else
                        detail = Restraint(extra);
                    break;
                case "LOC-002094":
                case "LOC-002100":
                    detail = NarrativeDisplayPatch.Tail(extra, site == "LOC-002094" ? "free from " : "held in place by ");
                    if (detail == "being latched onto")
                    {
                        detail = Text("Constraint");
                        if (site == "LOC-002100")
                            key += ":unknown";
                    }
                    else
                        detail = NarrativeDisplayPatch.Reference(detail);
                    break;
                case "LOC-002993":
                    detail = CombatNoticeText.Reference(NarrativeDisplayPatch.Tail(extra, "reacting with the "));
                    break;
                case "LOC-001125":
                    detail = extra;
                    break;
                case "LOC-003093":
                case "LOC-004355":
                    int separator = payload.IndexOf('\0');
                    if (separator <= 0)
                        return;
                    detail = payload.Substring(separator + 1);
                    detail2 = payload.Substring(0, separator);
                    break;
                case "LOC-006148":
                    detail = CombatNoticeText.Reference(NarrativeDisplayPatch.Tail(extra, "a puddle of "));
                    break;
                case "LOC-005997":
                    detail = CombatNoticeText.Reference(extra);
                    string web = ConsoleLib.Console.Markup.Strip(detail);
                    if (Text("Web:" + web) is string webName)
                        detail = detail.Replace(web, webName);
                    break;
                case "LOC-005418":
                case "LOC-004360":
                    detail = payload;
                    break;
                case "LOC-005568":
                    direction = extra;
                    break;
                default:
                    if (LossSites.Contains(site))
                        detail = Loss(extra);
                    break;
            }
            string template = Text(key);
            if (template == null || (template.Contains("=detail=") && string.IsNullOrEmpty(detail))
                || (template.Contains("=detail2=") && string.IsNullOrEmpty(detail2)))
                return;
            direction = site switch
            {
                "LOC-003274" or "LOC-004610" or "LOC-004615" => NarrativeDisplayPatch.ArchiveActionLocation(subject, direction),
                "LOC-002625" or "LOC-003310" or "LOC-003317" or "LOC-003322" or "LOC-006017"
                    => NarrativeDisplayPatch.StationaryDirection(direction),
                _ => NarrativeDisplayPatch.Direction(direction, site == "LOC-005568"),
            };
            if (direction == null && template.Contains("=direction="))
                return;
            string frame = string.IsNullOrEmpty(color) ? "" : "{{" + color + "|";
            if (actorEnd >= 0 && (actorEnd < frame.Length || actorEnd > message.Length))
                return;
            string actor = actorEnd < 0 ? "你" : NarrativeDisplayPatch.Reference(message.ToString(frame.Length, actorEnd - frame.Length));
            if (site is "LOC-001774" or "LOC-001779" or "LOC-001785" or "LOC-002412")
                actor = NativeParameterReplacers.StripRoundMarks(NarrativeDisplayPatch.OwnedReference(actor));
            if ((site is "LOC-000814" or "LOC-000916" or "LOC-001811" or "LOC-001816" or "LOC-001823"
                or "LOC-002625" or "LOC-002944" or "LOC-002949" or "LOC-002993" or "LOC-003093" or "LOC-003317" or "LOC-003322"
                or "LOC-003002" or "LOC-003500" or "LOC-005997"
                or "LOC-006017" or "LOC-006148") && actorEnd >= 0)
                actor = CombatNoticeText.Reference(message.ToString(frame.Length, actorEnd - frame.Length));
            if (site == "LOC-003310" && actorEnd >= 0)
                actor = StasisEntanglerNoticePatch.FieldName(actor);
            if ((site is "LOC-003274" or "LOC-004125" or "LOC-004469" or "LOC-004477" or "LOC-004482" or "LOC-004491" or "LOC-004492"
                    or "LOC-004506" or "LOC-004513" or "LOC-004610" or "LOC-004615" or "LOC-005418" or "LOC-005551")
                && actorEnd >= 0)
                actor = NarrativeDisplayPatch.ArchiveActionActor(subject);
            if (site == "LOC-005974" && !string.IsNullOrEmpty(payload))
                actor = NarrativeDisplayPatch.ArchiveActionActor(subject);
            if (site == "LOC-005247" && actorEnd >= 0)
                actor = CreatureNoticeText.VisibleActor(subject);
            string localized = template.StartReplace().SetArgument("actor", actor, Silent: true)
                .SetArgument("detail", detail ?? "", Silent: true).SetArgument("detail2", detail2, Silent: true)
                .SetArgument("direction", direction ?? "", Silent: true).ToString();
            if (frame.Length > 0 && !(localized.StartsWith(frame, StringComparison.Ordinal) && localized.EndsWith("}}", StringComparison.Ordinal)))
                localized = frame + localized + "}}";
            message.Clear().Append(localized);
        }

        private static int Capture(string site, TextBuilder message) => site == null ? 0 : message.Length;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator,
            MethodBase original)
        {
            var code = instructions.ToList();
            var stock = PatchProcessor.GetOriginalInstructions(original);
            var locals = original.GetMethodBody().LocalVariables;
            var route = generator.DeclareLocal(typeof(string));
            int expectation = Array.FindIndex(original.GetParameters(), parameter => parameter.Name == "ExpectMessage");
            if (expectation < 0)
                return code;

            void InsertAt(int index, params CodeInstruction[] inserted)
            {
                inserted[0].labels.AddRange(code[index].labels);
                code[index].labels.Clear();
                code.InsertRange(index, inserted);
            }
            if (stock.Count == 476 && code.Count == stock.Count && locals.Count == 9
                && locals[0].LocalType == typeof(TextBuilder) && locals[2].LocalType == typeof(TextBuilder)
                && locals[3].LocalType == typeof(string)
                && new[] { 88, 331, 467 }.All(i => NarrativeDisplayPatch.SameWindow(code, stock, i)))
            {
                var actorEnd = generator.DeclareLocal(typeof(int));
                void Render(int index, CodeInstruction builder, CodeInstruction subject, CodeInstruction direction)
                    => InsertAt(index, new CodeInstruction(OpCodes.Ldloc, route), builder, subject, direction,
                        new CodeInstruction(OpCodes.Ldarg_1), new CodeInstruction(OpCodes.Ldarg_2),
                        new CodeInstruction(OpCodes.Ldarg_S, (byte)5), new CodeInstruction(OpCodes.Ldarg_0),
                        CodeInstruction.Call(typeof(NarrativeActorDisplayPatch), nameof(Display)));

                Render(467, new CodeInstruction(OpCodes.Ldloc_2), new CodeInstruction(OpCodes.Ldloc, actorEnd), new CodeInstruction(OpCodes.Ldloc_3));
                InsertAt(331, new CodeInstruction(OpCodes.Ldloc, route), new CodeInstruction(OpCodes.Ldloc_2),
                    CodeInstruction.Call(typeof(NarrativeActorDisplayPatch), nameof(Capture)), new CodeInstruction(OpCodes.Stloc, actorEnd));
                Render(88, new CodeInstruction(OpCodes.Ldloc_0), new CodeInstruction(OpCodes.Ldc_I4_M1), new CodeInstruction(OpCodes.Ldnull));
            }
            InsertAt(0, new CodeInstruction(OpCodes.Ldarga_S, (byte)expectation),
                CodeInstruction.Call(typeof(NarrativeRoutePatch), nameof(NarrativeRoutePatch.Decode)), new CodeInstruction(OpCodes.Stloc, route));
            return code;
        }
    }

    [HarmonyPatch]
    internal static class NarrativePeripheralPatch
    {
        private static readonly MethodInfo Falls = AccessTools.Method(typeof(FallsApart), nameof(FallsApart.TurnTick));
        private static readonly MethodInfo Travel = AccessTools.Method(typeof(Physics), nameof(Physics.ProcessTargetedMove));
        private static readonly MethodInfo Entering = AccessTools.DeclaredMethod(typeof(Physics), nameof(Physics.HandleEvent),
            new[] { typeof(ObjectEnteringCellEvent) });
        private static readonly MethodInfo Waveform = AccessTools.Method(typeof(XRL.World.Parts.Mutation.WaveformWorm), nameof(IPart.FireEvent),
            new[] { typeof(Event) });
        private static readonly MethodInfo Spitter = AccessTools.Method(typeof(XRL.World.Parts.Mutation.LiquidSpitter), nameof(IPart.HandleEvent),
            new[] { typeof(CommandEvent) });

        private static IEnumerable<MethodBase> TargetMethods() => new[] { Falls, Travel, Entering, Waveform, Spitter };

        private static string WaveformTitle(string original)
            => AbilityStatusText.Match("AbilityName", "CommandWaveformWorm", original) is string text ? text + CombatNoticeText.Mark : original;

        private static string SpitterText(string original) => CreatureNoticeText.Lookup(original, "LiquidSpitter");

        private static string FallsApartMessage(string original, FallsApart part)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(original)
                || !Strings.TryGetString("QudNativeReview FallsApart Message", original, out string template)
                || string.IsNullOrEmpty(template))
                return original;
            return GameText.VariableReplace(template, part.ParentObject);
        }

        private static string NoTeleport(string original)
            => CreatureNoticeText.Lookup(original, "NoTeleport");

        private static string OverlandBlock(string original) => CreatureNoticeText.Lookup(original, "OverlandBlockMessage");

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            if (original == Falls)
            {
                var message = AccessTools.Field(typeof(FallsApart), nameof(FallsApart.Message));
                int[] sites = Enumerable.Range(0, code.Count - 3).Where(i => code[i].LoadsField(message)
                    && code[i + 1].opcode == OpCodes.Ldnull && code[i + 2].opcode == OpCodes.Ldnull
                    && code[i + 3].operand is MethodInfo method && method.DeclaringType == typeof(GameObject)
                    && method.Name == nameof(GameObject.Die)).ToArray();
                if (sites.Length == 1)
                    code.InsertRange(sites[0] + 1, new[] { new CodeInstruction(OpCodes.Ldarg_0),
                        CodeInstruction.Call(typeof(NarrativePeripheralPatch), nameof(FallsApartMessage)) });
            }
            else if (original == Travel)
            {
                int[] sites = Enumerable.Range(2, code.Count - 2).Where(i => code[i - 2].LoadsConstant("NoTeleport")
                    && code[i].operand is MethodInfo method && method.DeclaringType == typeof(GameObject)
                    && method.Name == nameof(GameObject.GetPropertyOrTag)
                    && code.Skip(i + 1).Take(8).Any(instruction => instruction.operand is MethodInfo consumer
                        && consumer.DeclaringType == typeof(Popup) && consumer.Name == nameof(Popup.Show))).ToArray();
                if (sites.Length == 1)
                    code.Insert(sites[0] + 1, CodeInstruction.Call(typeof(NarrativePeripheralPatch), nameof(NoTeleport)));
            }
            else if (original == Entering)
            {
                var tag = AccessTools.Method(typeof(GameObject), nameof(GameObject.GetTag), new[] { typeof(string), typeof(string) });
                var log = AccessTools.Method(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.AddPlayerMessage),
                    new[] { typeof(string), typeof(string), typeof(bool) });
                var sites = Enumerable.Range(2, code.Count - 5).Where(i => code[i].Calls(tag)
                    && code[i - 2].LoadsConstant("OverlandBlockMessage") && code[i + 3].Calls(log)
                    && PlaceNameGenerationPatch.Unlabelled(code[i + 1])).ToArray();
                if (sites.Length == 1)
                    code.Insert(sites[0] + 1, CodeInstruction.Call(typeof(NarrativePeripheralPatch), nameof(OverlandBlock)));
            }
            else if (original == Waveform)
            {
                int title = code.FindIndex(op => op.LoadsConstant("Waveform Dash"));
                if (title >= 0 && code.Skip(title + 1).Take(3).Any(op => op.operand is MethodInfo picker && picker.Name == "PickDirection"))
                    code.Insert(title + 1, CodeInstruction.Call(typeof(NarrativePeripheralPatch), nameof(WaveformTitle)));
            }
            else if (original == Spitter)
            {
                foreach (int index in Enumerable.Range(0, code.Count - 1).Reverse())
                    if (code[index].operand is string text && code[index].LoadsConstant(text)
                        && text is "Spit" or "You lack a liquid to spit!" or "That is out of range! (8 squares)"
                        && code[index + 1].operand is MethodInfo sink && sink.Name is "PickBurst" or "ShowFailure")
                        code.Insert(index + 1, CodeInstruction.Call(typeof(NarrativePeripheralPatch), nameof(SpitterText)));
            }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class NarrativeProductListPatch
    {
        internal static readonly MethodInfo Stock = AccessTools.Method(typeof(Grammar), nameof(Grammar.MakeAndList),
            new[] { typeof(IReadOnlyList<GameObject>), typeof(bool), typeof(bool), typeof(bool), typeof(bool),
                typeof(bool), typeof(GameObject), typeof(bool) });
        internal static readonly MethodInfo StockNames = AccessTools.Method(typeof(Grammar), nameof(Grammar.MakeAndList),
            new[] { typeof(IReadOnlyList<string>), typeof(bool) });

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

        internal static string MakeNames(IReadOnlyList<string> names, bool serial, out string localized)
        {
            string original = Translator.MakeAndList(names, serial);
            localized = QuestText.IsChinese ? string.Join("、", names.Select(NarrativeDisplayPatch.Reference)) : null;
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
