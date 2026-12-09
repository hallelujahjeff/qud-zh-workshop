using System;
using System.Collections.Generic;
using HarmonyLib;
using XRL;
using XRL.Blueprints;
using XRL.CharacterBuilds.Qud;
using XRL.Language;
using XRL.UI.Framework;

namespace HallelujahJeff.QudZhWorkshopProbe
{
    // Diaspora DLC 的汉化数据（文件名以 QudZhDLC. 开头）只在 DLC 启用时加载：这些文件合并时会按名字新建不存在的蓝图，
    // 没有 DLC 时会凭空建出 DLC 的基因型、出身、技能等（例如没有类名的“长矛”技能让 SkillFactory 初始化崩溃）。
    // 模组的 Harmony 补丁在 DataManager 缓存模组 XML 之前就已应用（ModManager.BuildMods 早于 Initialized）。
    [HarmonyPatch(typeof(DataManager), "CacheFile")]
    internal static class DiasporaDataGatePatch
    {
        private const string Prefix_ = "QudZhDLC.";

        private static bool Prefix(string Path, ModInfo Mod)
        {
            if (Mod == null || !System.IO.Path.GetFileName(Path ?? "").StartsWith(Prefix_, StringComparison.OrdinalIgnoreCase))
                return true;
            foreach (ModInfo active in ModManager.ActiveMods)
                if (active.ID == "Diaspora")
                    return true;
            return false;
        }
    }

    // 2.0.213 角色创建里写死在代码里、不走字符串表的英文。

    // 移动方式页第一行 "Base move speed N"（QudLocomotionModule.GetChargenInfo）
    [HarmonyPatch(typeof(QudLocomotionModule), nameof(QudLocomotionModule.GetChargenInfo))]
    internal static class ChargenLocomotionSpeedPatch
    {
        private static void Postfix(Locomotion Locomotion, List<string> __result)
        {
            if (LanguageLoader.ActiveLanguage != "zh" || __result == null || __result.Count == 0 || Locomotion == null)
                return;
            if (__result[0] == "{{c|ù}} Base move speed " + Locomotion.MoveSpeed)
                __result[0] = "{{c|ù}} 基础移动速度 " + Locomotion.MoveSpeed;
        }
    }

    // 天职页里子类选择组（如 Humanoid Callings）：标题来自基因型 XML 的 <subtypes Title>，说明 "Choose from <标题小写>." 写死在
    // QudSubtypeModule.ChoiceFromSelection。标题按字符串表 QudZh.Chargen.SubtypeSelectionTitle 查（QudZhDLC.Strings.xml）。
    [HarmonyPatch(typeof(QudSubtypeModule), nameof(QudSubtypeModule.ChoiceFromSelection))]
    internal static class ChargenSubtypeSelectionPatch
    {
        private static void Postfix(ChoiceWithColorIcon __result)
        {
            if (LanguageLoader.ActiveLanguage != "zh" || __result?.Title == null)
                return;
            string title = __result.Title;
            bool defaultDescription = __result.Description == "Choose from " + title.ToLower() + ".";
            if (Strings.TryGetString("QudZh.Chargen.SubtypeSelectionTitle", title, out string translated))
                __result.Title = title = translated;
            if (defaultDescription)
                __result.Description = "从" + title + "中选择。";
        }
    }

    // DLC 基因型的 <subtypes><subtype Name=.../></subtypes> 覆盖项只换图标，但它的显示名默认是英文 Name，会顶掉子类本身已汉化的显示名
    // （天职选择项、面包屑都先取覆盖项）。覆盖项显示名仍等于英文 Name 时，换成子类本身的显示名。
    [HarmonyPatch(typeof(QudSubtypeModule), nameof(QudSubtypeModule.PopulateOverrides))]
    internal static class ChargenSubtypeOverrideNamePatch
    {
        private static void Postfix(QudSubtypeModule __instance)
        {
            if (LanguageLoader.ActiveLanguage != "zh")
                return;
            foreach (var pair in __instance.Overrides)
            {
                var subtype = pair.Key;
                var over = pair.Value;
                if (over != null && subtype?.BaseDisplayName != null
                    && (over.BaseDisplayName == null || over.BaseDisplayName == over.Name))
                    over.BaseDisplayName = subtype.BaseDisplayName;
            }
        }
    }
}
