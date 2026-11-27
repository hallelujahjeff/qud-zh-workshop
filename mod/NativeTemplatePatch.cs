namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using HarmonyLib;
    using XRL;
    using XRL.Collections;
    using XRL.Language;
    using XRL.World;
    using XRL.World.Text;
    using XRL.World.Text.Attributes;
    using XRL.World.Text.Delegates;

    [HarmonyPatch(typeof(StringsLoader), nameof(StringsLoader.LoadStrings))]
    internal static class ScopedStringLoadPatch
    {
        internal const string ModId = "hallelujahjeff_qud_zh_harmony_preview";
        private static readonly Func<string, StringMap<string>> ContextStrings =
            AccessTools.MethodDelegate<Func<string, StringMap<string>>>(
                AccessTools.Method(typeof(StringsLoader), "ContextStrings"));
        private static readonly Func<string, StringMap<int>> ContextOrders =
            AccessTools.MethodDelegate<Func<string, StringMap<int>>>(
                AccessTools.Method(typeof(StringsLoader), "ContextOrders"));

        [ThreadStatic]
        private static Dictionary<(string Context, string Id), (string Text, int? Order)> pending;

        private static void Prefix(StringMap<string> ___Strings, out bool __state)
        {
            __state = ___Strings == null && pending == null;
            if (__state)
                pending = new Dictionary<(string, string), (string, int?)>();
        }

        private static Exception Finalizer(Exception __exception, bool __state)
        {
            if (__state)
            {
                var entries = pending;
                pending = null;
                if (__exception == null)
                    foreach (var entry in entries)
                        Store(entry.Key.Context, entry.Key.Id, entry.Value.Text, entry.Value.Order);
            }
            return __exception;
        }

        internal static void Add(string context, string id, string text, int? order)
        {
            if (pending == null)
                Store(context, id, text, order);
            else
                pending[(context, id)] = (text, order);
        }

        internal static bool TryGet(string context, string id, out string text)
            => ContextStrings(context).TryGetValue(id, out text);

        private static void Store(string context, string id, string text, int? order)
        {
            ContextStrings(context)[id] = text;
            if (order.HasValue)
                ContextOrders(context)[id] = order.Value;
        }
    }

    [HarmonyPatch(typeof(StringsLoader), nameof(StringsLoader.HandleStringNode))]
    internal static class ScopedStringNodePatch
    {
        private static bool Prefix(XmlDataHelper xml)
        {
            if (xml.modInfo?.ID != ScopedStringLoadPatch.ModId || !QuestText.IsChinese
                || xml.GetAttribute("QudL10nScoped") != "true")
                return true;

            string context = xml.ParseAttribute<string>("Context");
            string id = xml.ParseAttribute<string>("ID", null, required: true);
            int? order = xml.TryParseAttribute<int>("OrderAdjust", out int value) ? value : (int?)null;
            bool contextless = xml.GetAttribute("QudNativeContextless") == "true";
            bool identity = xml.GetAttribute("QudL10nBindIdentity") == "true";
            string text = xml.ParseAttribute<string>("Value");
            if (text == null)
            {
                text = xml.GetTextNode();
                if (text == null)
                {
                    xml.ParseWarning("No Value attribute or inner text node present, Please add Value=\"\" if intentional");
                    text = "";
                }
            }
            else
                xml.DoneWithElement();

            if (id != null && (!string.IsNullOrEmpty(context) || contextless)
                && (text != id || order.HasValue || identity))
                ScopedStringLoadPatch.Add(context, id, text, order);
            return false;
        }
    }

    [HasVariableReplacer(Lang = "zh")]
    public static class NativeChineseReplacers
    {
        [VariableReplacer(new[] { "name" }, Default = "thing", Capitalization = true, Override = true)]
        public static string Name(VariableContext context, GameObject item)
            => item == The.Player && Grammar.AllowSecondPerson
                ? item.GetPronounProvider().Plural ? "你们" : "你"
                : GameObjectReplacers.TargetName(context, item);

        [VariablePostProcessor(new[] { "reviewZhHornsName" })]
        public static string HornsName(VariableContext context)
        {
            string raw = context.Value.ToString();
            return (raw == "Horns" || raw == "horns")
                && ScopedStringLoadPatch.TryGet("QudNativeReview Mutation Horns Name", "Horns", out string name) ? name : raw;
        }

        [VariableReplacer(new[] { "reviewZhDamageItem" })]
        public static string DamageItem(VariableContext context, GameObject origin)
        {
            var invocation = context.Invocation;
            string originName = NativeParameterReplacers.StripRoundMarks(Name(context, origin));
            if (invocation.Aliases == null || !invocation.Aliases.TryGetValue("source", out int index)
                || invocation.Arguments[index] is not GameObject source || source == origin)
                return originName + "的攻击";
            string item = NativeParameterReplacers.StripRoundMarks(source.GetDisplayName(WithoutTitles: true, Short: true));
            return source.HasProperName ? item : originName + "的" + item;
        }

        [VariableReplacer(new[] { "reviewZhMessageSubject" })]
        public static string MessageSubject(VariableContext context, GameObject item)
        {
            if (item == The.Player && Grammar.AllowSecondPerson)
                return Name(context, item);
            string name = item.GetDisplayName(WithoutTitles: true, Short: true, IndicateHidden: true, SecondPerson: true);
            var holder = item.Holder;
            return holder == null || holder == item ? name : (holder == The.Player && Grammar.AllowSecondPerson
                ? Name(context, holder)
                : holder.GetDisplayName(WithoutTitles: true, Short: true, IndicateHidden: true)) + "的" + name;
        }

        [VariableReplacer(new[] { "exactLegacyMessageSubject" })]
        public static string LegacyMessageSubject(VariableContext context, GameObject item)
        {
            if (context.HasParameter("reviewZh"))
                return NativeParameterReplacers.StripRoundMarks(MessageSubject(context, item));
            var holder = item.Holder;
            string possessive = holder == null || holder == item ? null : holder.IsPlayer() ? "your"
                : Grammar.MakePossessive(holder.One(IndicateHidden: false, SecondPerson: false));
            return item.One(DefaultDefiniteArticle: possessive);
        }

        private static string DescriptionPronoun(VariableContext context, GameObject item)
        {
            if (!context.HasParameter("reviewZhDescription") || item == null)
                return null;
            var pronouns = item.GetPronounProvider();
            return pronouns?.Subjective?.ToLowerInvariant() switch
            {
                "he" => "他", "she" => "她", "it" => "它", "you" => pronouns.Plural ? "你们" : "你",
                "they" or "ey" => pronouns.Plural ? "他们" : "其人",
                _ => null,
            };
        }

        [VariableReplacer(new[] { "subjective", "they" }, Capitalization = true, Override = true)]
        public static string Subjective(VariableContext context, GameObject item)
            => DescriptionPronoun(context, item) ?? GameObjectReplacers.Subjective(context, item);

        [VariableReplacer(new[] { "objective", "them" }, Capitalization = true, Override = true)]
        public static string Objective(VariableContext context, GameObject item)
            => DescriptionPronoun(context, item) ?? GameObjectReplacers.Objective(context, item);

        [VariableReplacer(new[] { "reflexive", "itself" }, Capitalization = true, Override = true)]
        public static string Reflexive(VariableContext context, GameObject item)
            => DescriptionPronoun(context, item) != null ? "自己" : GameObjectReplacers.Reflexive(context, item);

        [VariableReplacer(new[] { "possessive", "their", "its", "possessiveAdjective" }, Capitalization = true, Override = true)]
        public static string Possessive(VariableContext context, GameObject item)
            => DescriptionPronoun(context, item) switch {
                "其人" => "其",
                string pronoun => pronoun + "的",
                null => GameObjectReplacers.Possessive(context, item),
            };

        [VariableReplacer(new[] { "personTerm" }, Capitalization = true, Override = true)]
        public static string PersonTerm(VariableContext context, GameObject item)
        {
            string term = GameObjectReplacers.PersonTerm(context, item);
            return !context.HasParameter("reviewZhDescription") ? term : term?.ToLowerInvariant() switch {
                "man" or "men" => "男子", "woman" or "women" => "女子",
                "person" or "people" => "人", "human" or "humans" => "人类",
                _ => term,
            };
        }

        [VariableReplacer(new[] { "this", "indicativeProximal" }, Capitalization = true, Override = true)]
        public static string IndicativeProximal(VariableContext context, GameObject item)
            => context.HasParameter("reviewZhDescription") ? item.GetPronounProvider().Plural ? "这些" : "这位"
                : GameObjectReplacers.IndicativeProximal(context, item);

        [VariableReplacer(new[] { "reviewZhConversion" })]
        public static string ConvertItem(VariableContext context, string verb, string preposition)
        {
            string action = string.IsNullOrEmpty(preposition) ? verb : verb + " " + preposition;
            return NarrativeDualDisplayPatch.Conversion(verb, preposition) ?? "按「" + action + "」加工成了";
        }

        [VariableReplacer(new[] { "reviewZhProducts" })]
        public static string Products(VariableContext context, IReadOnlyList<GameObject> objects)
        {
            if (objects == null || objects.Count == 0)
                return "";
            using var names = TextBuilder.Get();
            for (int i = 0; i < objects.Count; ++i)
            {
                if (i > 0)
                    names.Append(i == objects.Count - 1 ? '与' : '、');
                names.Append(Name(context, objects[i]));
            }
            return names.ToString();
        }
    }
}
