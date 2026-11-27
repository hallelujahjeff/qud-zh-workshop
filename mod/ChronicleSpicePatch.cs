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
    using Qud.API;
    using XRL.Annals;
    using XRL.Language;
    using Stat = XRL.Rules.Stat;
    using XRL.World;
    using XRL.World.Conversations.Parts;
    using XRL.World.Parts;
    using XRL.World.Text;
    using XRL.World.Text.Attributes;
    using XRL.World.Text.Delegates;
    using XRL.World.ZoneBuilders;

    [HarmonyPatch(typeof(SpiceContextDelegates), nameof(SpiceContextDelegates.Entity))]
    internal static class SpiceEntityPronounArchivePatch
    {
        internal const string OriginalPronoun = "QudZh.Spice.OriginalEntityPronoun";

        private static void Postfix(VariableContext Context, ref string __result)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(__result))
                return;
            string property = Context.GetParameter(0);
            if (property is not ("subjectPronoun" or "objectPronoun" or "possessivePronoun" or "reflexivePronoun"))
                return;

            string raw = __result;
            __result = (property, raw.ToLowerInvariant()) switch
            {
                ("subjectPronoun" or "objectPronoun", "he" or "him") => "他",
                ("subjectPronoun" or "objectPronoun", "she" or "her") => "她",
                ("subjectPronoun" or "objectPronoun", "they" or "them" or "ey" or "em") => "此人",
                ("subjectPronoun" or "objectPronoun", "it") => "它",
                ("possessivePronoun", "his") => "他的",
                ("possessivePronoun", "her") => "她的",
                ("possessivePronoun", "their" or "eir") => "其",
                ("possessivePronoun", "its") => "它的",
                ("reflexivePronoun", "himself" or "herself" or "itself" or "themself" or "themselves" or "emself") => "自己",
                _ => raw,
            };
            if (__result != raw)
                Context.SetState(OriginalPronoun, raw);
        }
    }

    [HarmonyPatch(typeof(CapturedByBandits), nameof(CapturedByBandits.Generate))]
    internal static class BanditEntropyPatch
    {
        private static bool ContainsEntropy(string gospel, string keyword)
            => gospel.Contains(keyword) || (QuestText.IsChinese && gospel.Contains("以「让熵吞噬"));

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var contains = AccessTools.Method(typeof(string), nameof(string.Contains), new[] { typeof(string) });
            int match = code.FindIndex(op => op.LoadsConstant("entropy"));
            if (match >= 0 && match + 1 < code.Count && code[match + 1].Calls(contains))
            {
                code[match + 1].opcode = OpCodes.Call;
                code[match + 1].operand = AccessTools.Method(typeof(BanditEntropyPatch), nameof(ContainsEntropy));
            }
            return code;
        }
    }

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

    [HarmonyPatch(typeof(RelicGenerator), nameof(RelicGenerator.GenerateRelic),
        new[] { typeof(string), typeof(int), typeof(HistoricEntitySnapshot), typeof(List<string>),
            typeof(Dictionary<string, List<string>>), typeof(string), typeof(string), typeof(string) })]
    internal static class RelicElementBestowalArchivePatch
    {
        private const string StockRoot = "spice.elements";
        private const string ReviewRoot = "spice.nativeTemplateReview.elements";
        private const string Tail = "nounsPlural.!random";

        internal static string Expand(string[] query)
        {
            if (QuestText.IsChinese)
            {
                HistoricSpice.CheckInit();
                if (HistoricSpice.root?["nativeTemplateReview"]?["elements"]?[query[1]]?["nounsPlural"] is JArray { Count: > 0 })
                    return HistoricStringExpander.Expand(ReviewRoot, query[1], Tail);
            }
            return HistoricStringExpander.Expand(query);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var expand = AccessTools.DeclaredMethod(typeof(HistoricStringExpander), nameof(HistoricStringExpander.Expand),
                new[] { typeof(string[]) });
            int[] sites = Enumerable.Range(0, code.Count - 15).Where(index => code[index].LoadsConstant(StockRoot)
                && code[index + 4].IsLdloc() && code[index + 8].LoadsConstant(Tail)
                && code[index + 9].opcode == OpCodes.Stelem_Ref && code[index + 10].Calls(expand)
                && code[index + 12].IsLdloc() && code[index + 15].LoadsConstant("RelicGenerator Element Bestowal")).ToArray();
            if (sites.Length == 1)
                code[sites[0] + 10].operand = AccessTools.DeclaredMethod(typeof(RelicElementBestowalArchivePatch), nameof(Expand));
            return code;
        }
    }

    [HarmonyPatch(typeof(VillageDynamicQuestContext), nameof(VillageDynamicQuestContext.getQuestOriginZone))]
    internal static class VillageQuestOriginPatch
    {
        private static void Postfix(ref string __result) => __result = PlaceText.PresentDecorated(__result);
    }

    [HarmonyPatch(typeof(VillageDynamicQuestContext), nameof(VillageDynamicQuestContext.getQuestItemNameMutation))]
    internal static class VillageQuestSacredAdjectivePatch
    {
        private const string StockQuery = "spice.commonPhrases.sacred.!random";

        internal static string Query(string source)
            => QuestText.IsChinese && source == StockQuery
                && HistoricSpice.root?["nativeTemplateReview"]?["commonPhrases"]?["sacred"] is JArray { Count: > 0 }
                ? "spice.nativeTemplateReview.commonPhrases.sacred.!random" : source;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var expand = AccessTools.DeclaredMethod(typeof(HistoricStringExpander), nameof(HistoricStringExpander.Expand),
                new[] { typeof(string[]) });
            int[] sites = Enumerable.Range(0, code.Count - 2).Where(i => code[i].LoadsConstant(StockQuery)
                && code[i + 1].opcode == OpCodes.Stelem_Ref && code[i + 2].Calls(expand)
                && PlaceNameGenerationPatch.Unlabelled(code[i + 1])).ToArray();
            if (sites.Length == 1)
                code.Insert(sites[0] + 1, CodeInstruction.Call(typeof(VillageQuestSacredAdjectivePatch), nameof(Query)));
            return code;
        }
    }

    [HarmonyPatch(typeof(VillageDynamicQuestContext), nameof(VillageDynamicQuestContext.getSacredThings))]
    internal static class VillageSacredThingsPatch
    {
        private const string Scope = "VillageSacredThing";
        private const string UncreatedCreature = "%Worships.LegendaryCreature";

        private static void Postfix(VillageDynamicQuestContext __instance, List<string> __result)
        {
            if (!QuestText.IsChinese)
                return;
            var snapshot = __instance.villageSnapshot;
            bool usesDefault = snapshot.GetList("sacredThings").Count == 0;
            for (int i = 0; i < __result.Count; i++)
            {
                string value = __result[i];
                if (value is Worships.SLUG_SACRED or UncreatedCreature)
                {
                    if (snapshot.TryGetProperty("worships_creature", out string name) && !string.IsNullOrEmpty(name)
                        && name is not (UncreatedCreature or Worships.SLUG_SACRED))
                        value = name;
                    else if (CreatureNoticeText.TryText("UnresolvedCreature", Scope, out string creature))
                        value = creature;
                }
                else if (usesDefault && !snapshot.hasProperty("defaultSacredThing")
                    && CreatureNoticeText.TryText("Unknown", Scope, out string unknown))
                    value = unknown;
                __result[i] = value == null ? null : NativeParameterReplacers.StripRoundMarks(PlaceText.PresentDecorated(value));
            }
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

    [HarmonyPatch]
    internal static class VillageIntroductionDisplayPatch
    {
        private const string Scope = "QudL10n.DialogueFaction.VillageIntroduction";
        private const string SiteIntro = "=spice:quests.FindaSite.";
        private const string ReviewedSiteIntro = "=spice:nativeTemplateReview.quests.FindaSite.";
        private const string SitePathScope = "QudL10n.LOC-012340";
        [ThreadStatic] internal static SpiceDraws ArgumentDraws;

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(FindASpecificSiteDynamicQuestTemplate_FabricateQuestGiver), "addQuestConversationToGiver"),
            AccessTools.DeclaredMethod(typeof(FindASpecificItemDynamicQuestTemplate_FabricateQuestGiver), "addQuestConversationToGiver"),
            AccessTools.DeclaredMethod(typeof(Village), nameof(Village.generateWarden)),
        };

        private static string Render(ReplaceBuilder builder)
        {
            if (!QuestText.IsChinese)
                return builder.ToString();
            var core = (ReplaceBuilder.Core)builder;
            string source = core.Target.ToString();
            if (ClassicInterfaceText.Find(Scope, source) is not string frame)
                return builder.ToString();
            var arguments = core.Aliases.Select(pair => (pair.Key, Value: core.GetArgument(pair.Value))).ToArray();
            bool specificSite = IsSiteIntro(source);
            var previous = ScopedSpiceDrawPatch.Annal;
            var previousArguments = ArgumentDraws;
            var draws = new SpiceDraws();
            ScopedSpiceDrawPatch.Annal = ArgumentDraws = draws;
            try
            {
                string raw = builder.ToString();
                draws.BeginReplay();
                var translated = frame.StartReplace();
                foreach (var (key, value) in arguments)
                {
                    if (specificSite && key == "path" && value is string path)
                    {
                        string display = path is "road" or "river"
                            && ScopedStringLoadPatch.TryGet(SitePathScope, path, out string localized) ? localized : path;
                        translated.SetArgument("path", display, Silent: true).SetArgument("pathId", path, Silent: true);
                    }
                    else if (value != null)
                        translated.SetArgument(key, PresentArgument(key, value), Silent: true);
                }
                string text = translated.ToString();
                return string.IsNullOrEmpty(text) || text.Contains("<undefined") || text.Contains("=spice:") ? raw : text;
            }
            finally
            {
                ScopedSpiceDrawPatch.Annal = previous;
                ArgumentDraws = previousArguments;
            }
        }

        internal static bool IsSiteIntro(string source)
            => source.StartsWith(SiteIntro, StringComparison.Ordinal) || source.StartsWith(ReviewedSiteIntro, StringComparison.Ordinal);

        private static object PresentArgument(string key, object value)
        {
            if (value is not string text)
                return value;
            if (key is "deliveryTarget" or "siteName")
                return NativeParameterReplacers.StripRoundMarks(PlaceText.PresentDecorated(text));
            if (key == "sanctityOfSacredThing" && text.IndexOf(" of ", StringComparison.Ordinal) is int split && split > 0
                && ClassicInterfaceText.Find(Scope + ".Sanctity", text[..split]) is string quality)
                return NativeParameterReplacers.StripRoundMarks(PlaceText.PresentDecorated(text[(split + 4)..]))
                    + "的" + NativeParameterReplacers.StripRoundMarks(quality);
            return text;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            string anchor = original.DeclaringType == typeof(Village) ? "Village Warden Conversation dialog"
                : original.DeclaringType == typeof(FindASpecificItemDynamicQuestTemplate_FabricateQuestGiver) ? "sanctityOfSacredThing" : "quest";
            var render = AccessTools.DeclaredMethod(typeof(object), nameof(ToString), Type.EmptyTypes);
            int start = code.FindIndex(op => op.LoadsConstant(anchor));
            int site = start < 0 ? -1 : code.FindIndex(start + 1, op => op.Calls(render));
            if (site > start && site - start < 12)
            {
                code[site].opcode = OpCodes.Call;
                code[site].operand = AccessTools.DeclaredMethod(typeof(VillageIntroductionDisplayPatch), nameof(Render));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(GameObjectReplacers), "GetFragment")]
    internal static class VillageFragmentDrawPatch
    {
        private static string Pick(string text, char separator, bool trim, Random random, string key)
            => text.GetRandomSubstring(separator, trim, VillageIntroductionDisplayPatch.ArgumentDraws is SpiceDraws draws
                ? draws.ForPool(random ?? Stat.Rand, "fragment." + key) : random);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var choose = AccessTools.DeclaredMethod(typeof(global::Extensions), nameof(global::Extensions.GetRandomSubstring),
                new[] { typeof(string), typeof(char), typeof(bool), typeof(Random) });
            foreach (var instruction in instructions)
            {
                if (instruction.Calls(choose))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_1).MoveLabelsFrom(instruction);
                    instruction.operand = AccessTools.DeclaredMethod(typeof(VillageFragmentDrawPatch), nameof(Pick));
                }
                yield return instruction;
            }
        }
    }

    [HarmonyPatch(typeof(QuestReplacers), nameof(QuestReplacers.SacredThing))]
    internal static class VillageSacredThingDrawPatch
    {
        private static bool Prefix(VillageDynamicQuestContext Quest, ref string __result)
        {
            if (VillageIntroductionDisplayPatch.ArgumentDraws is not SpiceDraws draws)
                return true;
            __result = Quest.getSacredThings().GetRandomElement(draws.ForPool(Stat.Rand, "quest.sacredThing"));
            return false;
        }
    }

    [HarmonyPatch(typeof(ThahDynamicCommentary), nameof(ThahDynamicCommentary.Awake))]
    internal static class ThahVillageCommentaryPatch
    {
        private static string Expand(string text, string faction, HistoricEntitySnapshot snapshot)
            => HistoryAPI.ExpandVillageText(ClassicInterfaceText.Find("QudL10n.DialogueFaction.Thah", text) ?? text, faction, snapshot);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            => instructions.MethodReplacer(AccessTools.DeclaredMethod(typeof(HistoryAPI), nameof(HistoryAPI.ExpandVillageText),
                new[] { typeof(string), typeof(string), typeof(HistoricEntitySnapshot) }),
                AccessTools.DeclaredMethod(typeof(ThahVillageCommentaryPatch), nameof(Expand)));
    }

    [HasVariableReplacer(Lang = "zh")]
    public static class VillageCommentaryReplacers
    {
        [VariablePostProcessor(new[] { "reviewZhVillageDetail" })]
        public static string Detail(VariableContext context)
        {
            string raw = NativeParameterReplacers.StripRoundMarks(context.Value.ToString());
            return ClassicInterfaceText.Compact("QudL10n.DialogueFaction.Thah.Detail", PlaceText.PresentDecorated(raw));
        }
    }

    [HarmonyPatch(typeof(VillageCoda), nameof(VillageCoda.generateMerchant))]
    internal static class CodaMerchantDialoguePatch
    {
        private const string Browse = "Come. Browse my wares, =player.formalAddressTerm=.";
        private const string Welcome = "Welcome, =player.species=. What do you desire?";
        private const string Farewell = "Live and drink, =pronouns.formalAddressTerm=.";
        private const string DefaultReply = "Live and drink.";

        private static string Present(string raw)
        {
            string context = raw switch
            {
                Farewell => "Village merchant conversation prompt",
                DefaultReply => "VillageBase AddVillagerConversation default response",
                _ => "Village merchant conversation intro",
            };
            return ClassicInterfaceText.Find(context, raw) ?? raw;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var op in instructions)
            {
                yield return op;
                if (op.operand is string raw && op.opcode == OpCodes.Ldstr && raw is Browse or Welcome or Farewell or DefaultReply)
                    yield return CodeInstruction.Call(typeof(CodaMerchantDialoguePatch), nameof(Present));
            }
        }
    }

    [HasVariableReplacer(Lang = "zh")]
    public static class AsteriskNameReplacer
    {
        [VariablePostProcessor(new[] { "reviewZhAsteriskFaction" })]
        public static string Faction(VariableContext context)
            => NativeParameterReplacers.StripRoundMarks(PlaceText.PresentDecorated(context.Value.ToString()));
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

    [HasVariableReplacer(Lang = "zh")]
    public static class RelicNameReplacers
    {
        [VariablePostProcessor(new[] { "reviewZhRelicName" })]
        public static string Name(VariableContext context)
        {
            string name = context.Value.ToString();
            int split = name.IndexOf('\u001f');
            return split < 0 ? name : name[(split + 1)..] + "之" + name[..split];
        }
    }

    [HarmonyPatch]
    internal static class RelicNameDisplayPatch
    {
        private const string Scope = "HallelujahJeff.QudZh.RelicNames";
        private static readonly HashSet<string> Contexts = new HashSet<string>(StringComparer.Ordinal) {
            "Faction Heirloom Name", "RelicGenerator Name", "RelicGenerator Name By Region",
            "RandomAltarBaetyl Bestowal Item Name (namedRuin)", "RandomAltarBaetyl Bestowal Item Name (creature/person)",
        };
        private static readonly string[] Arguments = { "spice", "person", "personNounPossessive", "creature", "namedRuin", "ruins", "item" };

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.Method(typeof(Faction), nameof(Faction.GenerateHeirloom), new[] { typeof(string) }),
            AccessTools.Method(typeof(RelicGenerator), nameof(RelicGenerator.GenerateRelicName)),
            AccessTools.Method(typeof(RelicGenerator), nameof(RelicGenerator.GenerateRelicNameByRegion)),
            AccessTools.Method(typeof(RandomAltarBaetyl), nameof(RandomAltarBaetyl.GenerateItem), new[] { typeof(string), typeof(int), typeof(int) }),
        };

        private static string Render(ReplaceBuilder source, string key, out string display)
        {
            display = null;
            if (!QuestText.IsChinese || !Strings.TryGetString(Scope, key, out string frame)
                || string.IsNullOrEmpty(frame) || HistoricSpice.root?["nativeTemplateReview"] == null)
                return source.ToString();

            var core = (ReplaceBuilder.Core)source;
            var arguments = Arguments.Select(alias => (alias, core.TryGetArgument(alias, out object value) ? value : null)).ToArray();
            var previous = ScopedSpiceDrawPatch.Annal;
            var draws = new SpiceDraws();
            ScopedSpiceDrawPatch.Annal = draws;
            try
            {
                string original = source.ToString();
                if (!draws.Recorded || string.IsNullOrEmpty(original))
                    return original;
                draws.BeginReplay();
                var translated = frame.StartReplace();
                foreach (var (alias, value) in arguments)
                    if (value != null)
                        translated.SetArgument(alias, value, Silent: true);
                string text = translated.ToString();
                if (draws.ReplayedExactly && !string.IsNullOrWhiteSpace(text) && !text.Contains("<undefined")
                    && !text.Contains("=spice:") && !text.Contains('\u001f'))
                    display = NativeParameterReplacers.StripRoundMarks(text);
                return original;
            }
            finally
            {
                ScopedSpiceDrawPatch.Annal = previous;
            }
        }

        internal static string Display(string original, string translated)
        {
            if (translated == null)
                return original;
            // Ansify chooses its pattern using the original name's length and random stream.
            int separator = original.StartsWith("{{", StringComparison.Ordinal) && original.EndsWith("}}", StringComparison.Ordinal)
                ? original.IndexOf('|') : -1;
            return (separator < 0 ? translated : original[..(separator + 1)] + translated + "}}") + "〔第2轮〕";
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original, ILGenerator generator)
        {
            var code = instructions.ToList();
            var render = AccessTools.Method(typeof(object), nameof(ToString), Type.EmptyTypes);
            var builderRender = AccessTools.Method(typeof(ReplaceBuilder), nameof(ToString), Type.EmptyTypes);
            int[] starts = Enumerable.Range(0, code.Count - 1).Where(i => code[i].operand is string context && Contexts.Contains(context)
                && code[i + 1].opcode == OpCodes.Ldstr).ToArray();
            bool reward = original.DeclaringType == typeof(RandomAltarBaetyl);
            if (starts.Length != (reward || original.DeclaringType == typeof(Faction) ? 2 : 1))
                return code;

            var sites = starts.Select(i => (Index: code.FindIndex(i + 2, op => op.Calls(render) || op.Calls(builderRender)),
                Key: (string)code[i].operand + "\n" + (string)code[i + 1].operand)).ToArray();
            int outlet;
            if (reward)
            {
                int finalizer = code.FindIndex(op => op.LoadsConstant("RandomAltarBaetyl Bestowal Item Name Finalizer"));
                outlet = finalizer < 0 ? -1 : code.FindIndex(finalizer + 1, op => op.Calls(render) || op.Calls(builderRender));
            }
            else
            {
                var ansify = AccessTools.Method(typeof(QudHistoryHelpers), nameof(QudHistoryHelpers.Ansify), new[] { typeof(string), typeof(string) });
                outlet = code.FindIndex(op => op.Calls(ansify));
            }
            if (outlet < 0 || outlet + 1 >= code.Count || sites.Any(site => site.Index < 0 || site.Index >= outlet || code[site.Index].blocks.Count != 0)
                || !PlaceNameGenerationPatch.Unlabelled(code[outlet + 1]) || sites.Select(site => site.Index).Distinct().Count() != sites.Length)
                return code;

            var translated = generator.DeclareLocal(typeof(string));
            code.InsertRange(outlet + 1, new[] { new CodeInstruction(OpCodes.Ldloc, translated), CodeInstruction.Call(typeof(RelicNameDisplayPatch), nameof(Display)) });
            foreach (var (index, key) in sites.OrderByDescending(site => site.Index))
            {
                var load = new CodeInstruction(OpCodes.Ldstr, key);
                load.labels.AddRange(code[index].labels);
                code[index].labels.Clear();
                code[index].opcode = OpCodes.Call;
                code[index].operand = AccessTools.Method(typeof(RelicNameDisplayPatch), nameof(Render));
                code.InsertRange(index, new[] { load, new CodeInstruction(OpCodes.Ldloca, translated) });
            }
            return code;
        }
    }
}
