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

    // 213.22 的移动方式页已使用原生译文和 =glyph:ChargenBullet=。
    // 仅为 213.20 的硬编码英文和项目符号 ù 保留回退。
    [HarmonyPatch(typeof(QudLocomotionModule), nameof(QudLocomotionModule.GetChargenInfo))]
    internal static class ChargenLocomotionSpeedPatch
    {
        private const string StockBullet = "{{c|ù}} ";
        private const string Bullet = "{{c|∙}} ";

        private static bool Prepare(System.Reflection.MethodBase original)
            => original == null || PatchProcessor.GetOriginalInstructions(original)
                .Exists(op => op.LoadsConstant(StockBullet + "Base move speed "));

        private static void Postfix(Locomotion Locomotion, List<string> __result)
        {
            if (LanguageLoader.ActiveLanguage != "zh" || __result == null || __result.Count == 0 || Locomotion == null)
                return;
            if (__result[0] == StockBullet + "Base move speed " + Locomotion.MoveSpeed)
                __result[0] = StockBullet + "基础移动速度 " + Locomotion.MoveSpeed;
            for (int i = 0; i < __result.Count; i++)
                if (__result[i] != null && __result[i].StartsWith(StockBullet, System.StringComparison.Ordinal))
                    __result[i] = Bullet + __result[i].Substring(StockBullet.Length);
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

    // DLC 基因型的 <subtypes><subtype Name=.../></subtypes> 覆盖项（天职选择项、面包屑、开局都先取覆盖项的显示名）：
    // - 只换图标的覆盖项，显示名默认是英文 Name，会顶掉子类本身已汉化的显示名，换回子类本身的显示名；
    // - 带物种专属别名的覆盖项（如变异猿的 Apostle 叫 Priest），按“基因型/子类”查字符串表 QudZh.Chargen.CallingAlias（QudZhDLC.Strings.xml）。
    //   不能用 zh 基因型 XML 合并：游戏按名字找 <subtypes> 时读的是基类 NamedBlueprint.Name，而 SubtypeSelection 用 new 字段遮蔽了 Name，
    //   永远找不到，会另建一个平铺显示的同名天职组。
    [HarmonyPatch(typeof(QudSubtypeModule), nameof(QudSubtypeModule.PopulateOverrides))]
    internal static class ChargenSubtypeOverrideNamePatch
    {
        private static void Postfix(QudSubtypeModule __instance)
        {
            if (LanguageLoader.ActiveLanguage != "zh")
                return;
            string genotype = __instance.builder?.GetModule<QudGenotypeModule>()?.data?.Entry?.Name;
            foreach (var pair in __instance.Overrides)
            {
                var subtype = pair.Key;
                var over = pair.Value;
                if (over == null)
                    continue;
                if (genotype != null
                    && Strings.TryGetString("QudZh.Chargen.CallingAlias", genotype + "/" + over.Name, out string alias))
                    over.BaseDisplayName = alias;
                else if (subtype?.BaseDisplayName != null
                    && (over.BaseDisplayName == null || over.BaseDisplayName == over.Name))
                    over.BaseDisplayName = subtype.BaseDisplayName;
            }
        }
    }
}
