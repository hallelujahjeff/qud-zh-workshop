using System;
using HarmonyLib;
using XRL.World.Parts;
using XRL.World.Text.Delegates;
using Strings = XRL.Language.Strings;

namespace HallelujahJeff.QudZhWorkshopProbe
{
    // 2.0.213 有些静态字段在字段初始化时调用 _S 取一次译文就固定下来。如果这些类在模组的中文字符串存入之前就被初始化，
    // 就会永久留着英文（例如状态栏的饱食阶段显示 "Sated"）。字符串加载完成后（ScopedStringLoadPatch 的 Finalizer）按原 Context
    // 和英文重新取一遍；切回英文时取到的也是英文，所以不分语言都执行。
    // 名单：扫描 213.19 反编译代码中静态字段初始化里的 _S/_T 调用（81 处），在游戏里逐个读值，卡在英文的就是下面这些（2026-12-09）。
    internal static class StaticStringRefresh
    {
        private static readonly (Type Type, string Field, string Context, string English)[] Fields =
        {
            (typeof(GameObjectReplacers), "DefaultPoeticFeatures", "default fragment PoeticFeatures", "shiny teeth,coarse hair,sunken eyes"),
            (typeof(GameObjectReplacers), "DefaultActivities", "default fragment Activity", "roaming around idly"),
            (typeof(GameObjectReplacers), "DefaultVillageActivities", "default fragment VillageActivity", "sleeping in our homes"),
            (typeof(GameObjectReplacers), "DefaultSacredThings", "default fragment SacredThing", "the act of procreating"),
            (typeof(GameObjectReplacers), "DefaultArableLands", "default fragment ArableLand", "arable land"),
            (typeof(GameObjectReplacers), "DefaultValuedOres", "default fragment ValuedOre", "precious metals"),
        };

        internal static void Apply()
        {
            foreach (var (type, name, context, english) in Fields)
                AccessTools.Field(type, name)?.SetValue(null, Strings._S(context, english));
            // 阶段名是否卡在英文取决于各类的初始化时机，每次启动可能不同（曾见过 Tumescent 卡住），所以全部重取。
            Relabel(Nutrition.Sated, "NutritionStage Sated", "Sated");
            Relabel(Nutrition.Hungry, "NutritionStage Hungry", "Hungry");
            Relabel(Nutrition.Famished, "NutritionStage Famished", "Famished");
            Relabel(XRL.World.Parts.Mutation.PhotosyntheticSkin.Wilted, "NutritionStage Wilted", "Wilted");
            Relabel(Hydration.Tumescent, "HydrationStage Tumescent", "Tumescent");
            Relabel(Hydration.Quenched, "HydrationStage Quenched", "Quenched");
            Relabel(Hydration.Thirsty, "HydrationStage Thirsty", "Thirsty");
            Relabel(Hydration.Parched, "HydrationStage Parched", "Parched");
            Relabel(Hydration.Dehydrated, "HydrationStage Dehydrated", "Dehydrated");
            Relabel(XRL.World.Parts.Mutation.Amphibious.Soaked, "HydrationStage Amphibious Soaked", "Soaked");
            Relabel(XRL.World.Parts.Mutation.Amphibious.Wet, "HydrationStage Amphibious Wet", "Wet");
            Relabel(XRL.World.Parts.Mutation.Amphibious.Moist, "HydrationStage Amphibious Moist", "Moist");
            Relabel(XRL.World.Parts.Mutation.Amphibious.Dry, "HydrationStage Amphibious Dry", "Dry");
            Relabel(XRL.World.Parts.Mutation.Amphibious.Desiccated, "HydrationStage Amphibious Desiccated", "Desiccated");
        }

        // SustenanceStage 的构造函数用 Label.WithColor(Color) 生成 ColoredLabel，两个都要换。
        private static void Relabel(SustenanceStage stage, string context, string english)
        {
            if (stage == null)
                return;
            string label = Strings._S(context, english);
            AccessTools.Field(typeof(SustenanceStage), nameof(SustenanceStage.Label)).SetValue(stage, label);
            AccessTools.Field(typeof(SustenanceStage), nameof(SustenanceStage.ColoredLabel)).SetValue(stage, label.WithColor(stage.Color));
        }
    }
}
