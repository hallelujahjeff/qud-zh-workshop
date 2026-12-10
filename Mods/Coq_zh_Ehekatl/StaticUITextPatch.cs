using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using TMPro;
using XRL.Collections;
using XRL.Language;
using XRL.UI;
using LegacyText = UnityEngine.UI.Text;
using UnityObject = UnityEngine.Object;

namespace HallelujahJeff.QudZhWorkshopProbe
{
    // 2.0.213 场景（level0）和预制体里有些界面文字直接写在组件的序列化字段里，代码从不赋值，
    // 例如“属性与能力”页的 SECONDARY ATTRIBUTES / RESISTANCES。表在 Strings.StaticUI.zh.xml（Context QudZh.StaticUI）。
    // 只替换整段与表内英文完全一致的文字：区分大小写，忽略首尾空白并原样保留。
    // 两个入口，都不在每帧或 Apply/SetText 热路径上：
    // 1. 字符串加载完后在 UI 线程扫一遍场景里已有的 UITextSkin、没有 UITextSkin/UIHotkeySkin 的 TextMeshProUGUI，
    //    以及旧版 UI.Text（创意工坊上传器）。这些对象大多在模组加载前已经 Start 过，不会再自己刷新。
    // 2. UITextSkin.Start 前查一次，覆盖之后才实例化的预制体（存档行、历史记录行等）。
    // 表只在中文时建立（条目带 QudL10nScoped，且文件 Lang="zh"）；切换语言会重启游戏，不需要还原。
    internal static class StaticUIText
    {
        internal const string Context = "QudZh.StaticUI";

        private sealed class Table
        {
            internal readonly Dictionary<string, string> Map;
            internal readonly int MinLength;
            internal readonly int MaxLength;

            internal Table(Dictionary<string, string> map, int min, int max)
            {
                Map = map;
                MinLength = min;
                MaxLength = max;
            }
        }

        private static readonly Func<string, StringMap<string>> ContextStrings =
            AccessTools.MethodDelegate<Func<string, StringMap<string>>>(
                AccessTools.Method(typeof(StringsLoader), "ContextStrings"));

        private static volatile Table table;
        private static int sweepQueued;

        // 在 StringsLoader.LoadStrings 的线程上调用，此时模组的 scoped 字符串已经存入。
        internal static void Rebuild()
        {
            if (!QuestText.IsChinese)
            {
                table = null;
                return;
            }
            var map = new Dictionary<string, string>(StringComparer.Ordinal);
            int min = int.MaxValue, max = 0;
            foreach (var entry in ContextStrings(Context))
            {
                if (string.IsNullOrEmpty(entry.Key) || entry.Value == null || entry.Key == entry.Value)
                    continue;
                map[entry.Key] = entry.Value;
                min = Math.Min(min, entry.Key.Length);
                max = Math.Max(max, entry.Key.Length);
            }
            table = map.Count == 0 ? null : new Table(map, min, max);
            if (table == null || Interlocked.Exchange(ref sweepQueued, 1) != 0)
                return;
            var queue = GameManager.Instance?.uiQueue;
            if (queue == null)
                Interlocked.Exchange(ref sweepQueued, 0);
            else
                queue.queueTask(Sweep);
        }

        internal static bool TryTranslate(string source, out string result)
        {
            result = null;
            var current = table;
            if (current == null || source == null || source.Length < current.MinLength)
                return false;
            int start = 0, end = source.Length;
            while (start < end && char.IsWhiteSpace(source[start]))
                start++;
            while (end > start && char.IsWhiteSpace(source[end - 1]))
                end--;
            int length = end - start;
            if (length < current.MinLength || length > current.MaxLength)
                return false;
            string key = length == source.Length ? source : source.Substring(start, length);
            if (!current.Map.TryGetValue(key, out string translated))
                return false;
            result = length == source.Length ? translated
                : string.Concat(source.Substring(0, start), translated, source.Substring(end));
            return true;
        }

        private static void Sweep()
        {
            Interlocked.Exchange(ref sweepQueued, 0);
            var current = table;
            if (current == null)
                return;
            string text;
            int replaced = 0;
            foreach (var skin in UnityObject.FindObjectsByType<UITextSkin>(UnityEngine.FindObjectsInactive.Include, UnityEngine.FindObjectsSortMode.None))
            {
                if (TryTranslate(skin.text, out text))
                {
                    skin.text = text;
                    skin.Apply();
                    replaced++;
                }
            }
            // 由 UITextSkin/UIHotkeySkin 驱动的 TMP 会被它们覆盖，只处理单独的 TMP；中文字形靠 FontManager 注册的全局后备字体。
            foreach (var tmp in UnityObject.FindObjectsByType<TextMeshProUGUI>(UnityEngine.FindObjectsInactive.Include, UnityEngine.FindObjectsSortMode.None))
            {
                if (TryTranslate(tmp.text, out text) && !tmp.TryGetComponent<UITextSkin>(out _) && !tmp.TryGetComponent<UIHotkeySkin>(out _))
                {
                    tmp.text = text;
                    replaced++;
                }
            }
            foreach (var label in UnityObject.FindObjectsByType<LegacyText>(UnityEngine.FindObjectsInactive.Include, UnityEngine.FindObjectsSortMode.None))
            {
                if (TryTranslate(label.text, out text))
                {
                    label.text = text;
                    replaced++;
                }
            }
            MetricsManager.LogInfo($"QudZh StaticUIText: {current.Map.Count} entries, {replaced} scene texts replaced");
        }
    }

    [HarmonyPatch(typeof(StringsLoader), nameof(StringsLoader.LoadStrings))]
    internal static class StaticUITextLoadPatch
    {
        private static readonly FieldInfo Strings = AccessTools.Field(typeof(StringsLoader), "Strings");

        // 只有真正加载的那次调用（进入时表为空）才重建；Priority.Last 让 Finalizer 排在 ScopedStringLoadPatch 存入译文之后。
        [HarmonyPriority(Priority.Last)]
        private static void Prefix(out bool __state) => __state = Strings.GetValue(null) == null;

        [HarmonyPriority(Priority.Last)]
        private static void Finalizer(Exception __exception, bool __state)
        {
            if (!__state || __exception != null)
                return;
            try
            {
                StaticUIText.Rebuild();
            }
            catch (Exception e)
            {
                MetricsManager.LogException("QudZh StaticUIText rebuild", e);
            }
        }
    }

    [HarmonyPatch(typeof(UITextSkin), nameof(UITextSkin.Start))]
    internal static class StaticUITextSkinStartPatch
    {
        private static void Prefix(UITextSkin __instance)
        {
            if (StaticUIText.TryTranslate(__instance.text, out string text))
                __instance.text = text;
        }
    }
}
