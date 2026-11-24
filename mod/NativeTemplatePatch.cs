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
            => item.IsPlayer() && Grammar.AllowSecondPerson
                ? item.GetPronounProvider().Plural ? "你们" : "你"
                : GameObjectReplacers.TargetName(context, item);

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
