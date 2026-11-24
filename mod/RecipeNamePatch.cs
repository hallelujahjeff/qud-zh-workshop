namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using ConsoleLib.Console;
    using HistoryKit;
    using HarmonyLib;
    using XRL;
    using XRL.Language;
    using XRL.World;
    using XRL.World.Effects;
    using XRL.World.Parts;
    using XRL.World.Skills.Cooking;
    using XRL.World.Text;

    internal static class RecipeNames
    {
        internal const string Scope = "HallelujahJeff.QudZh.Recipes";
        internal const string Original = "=spice:cooking.recipeNames.$ingredientCount.!random|title=";
        internal const string CategoryPool = "spice.cooking.recipeNames.categorizedFoods";
        private const string Review = "nativeTemplateReview.cooking.recipeNames.";
        private const string StatePrefix = "QudL10n.Recipe.Display.";

        [ThreadStatic] internal static NameDraws Active;
        [ThreadStatic] internal static bool TileName;

        internal sealed class NameDraws
        {
            private readonly Dictionary<string, Queue<(int Max, int Index)>> pools = new Dictionary<string, Queue<(int, int)>>();
            private int replaySeed = 17;
            private Random replay;
            internal readonly string Template;
            internal string Category;
            internal string Raw;
            internal string Display;
            internal bool Reading;

            internal NameDraws(string template) => Template = template;

            internal int Next(string pool, Random original, int min, int max)
            {
                if (replay != null)
                {
                    if (pools.TryGetValue(pool, out var recorded) && recorded.Count > 0)
                    {
                        var draw = recorded.Dequeue();
                        if (min == 0 && draw.Max == max)
                            return draw.Index;
                    }
                    return replay.Next(min, max);
                }
                int index = original.Next(min, max);
                replaySeed = unchecked(replaySeed * 31 + index);
                if (!pools.TryGetValue(pool, out var choices))
                    pools[pool] = choices = new Queue<(int, int)>();
                choices.Enqueue((max, index));
                return index;
            }

            internal void Render(string raw, IReadOnlyList<(string Aggregate, string Label)> parts, IReadOnlyList<string> liquids)
            {
                if (!Reading || pools.Count == 0)
                    return;
                Reading = false;
                var words = HistoricSpice.root["nativeTemplateReview"]?["cooking"]?["recipeNames"];
                if (parts.Count < 1 || parts.Count > 3 || words?["categorizedFoods"]?[Category] == null
                    || parts.Any(part => part.Aggregate == null || words["ingredients"]?[part.Aggregate] == null))
                    return;

                replay = new Random(replaySeed);
                Reading = true;
                try
                {
                    var history = new History(0, replay);
                    string dish = ("=spice:" + Review + "categorizedFoods." + Category + ".!random=").StartReplace()
                        .AddSpiceHistory(history).ToString();
                    var recipe = Template.StartReplace().AddSpiceHistory(history).SetArgument("dishName", dish)
                        .AddSpiceVariable("$ingredientCount", parts.Count switch
                        {
                            3 => "threeIngredientMeal",
                            2 => "twoIngredientMeal",
                            _ => "oneIngredientMeal",
                        });
                    for (int i = 0; i < parts.Count; i++)
                    {
                        var (aggregate, label) = parts[i];
                        if (label == aggregate && liquids.Contains(aggregate)
                            && LiquidVolume.GetLiquid(aggregate)?.Blueprint?.DisplayName is string liquidName)
                            label = ColorUtility.StripFormatting(liquidName);
                        recipe.AddSpiceVariable("$ingredient" + (i + 1), aggregate)
                            .AddSpiceVariable("$" + aggregate + "DisplayName", label)
                            .SetArgument("ingredientDisplay" + (i + 1), label, Silent: true);
                    }
                    string display = recipe.ToString().Replace("- ", "-");
                    if (!string.IsNullOrWhiteSpace(display) && !display.Contains("=") && !display.Contains("<"))
                    {
                        Raw = raw;
                        Display = display;
                    }
                }
                finally
                {
                    Reading = false;
                }
            }
        }

        internal sealed class PoolRandom : Random
        {
            private readonly NameDraws meal;
            private readonly Random source;
            private readonly string pool;

            internal PoolRandom(NameDraws meal, Random source, string pool) : base(0)
            {
                this.meal = meal;
                this.source = source;
                this.pool = pool;
            }

            public override int Next(int minValue, int maxValue) => meal.Next(pool, source, minValue, maxValue);
        }

        internal static NameDraws Begin()
            => QuestText.IsChinese && The.Game?.StringGameState != null
                && Strings.TryGetString(Scope, Original, out string template) && !string.IsNullOrEmpty(template)
                ? new NameDraws(template) : null;

        private static string Key(CookingRecipe recipe, string raw)
            => StatePrefix + QuestText.Part(raw) + string.Concat(recipe.Components.Select(component =>
                QuestText.Part(component.getIngredientId() ?? "")));

        internal static void Remember(CookingRecipe recipe, NameDraws meal)
        {
            if (meal?.Display != null && recipe?.OriginalName == meal.Raw)
                The.Game?.StringGameState?.TryAdd(Key(recipe, meal.Raw), meal.Display);
        }

        internal static string Present(CookingRecipe recipe, string output)
        {
            string raw = recipe.OriginalName;
            if (TileName || !QuestText.IsChinese || string.IsNullOrEmpty(raw) || recipe.DisplayName != raw
                || string.IsNullOrEmpty(output) || The.Game?.StringGameState is not Dictionary<string, string> state
                || !state.TryGetValue(Key(recipe, raw), out string display))
                return output;
            int index = output.LastIndexOf(raw, StringComparison.Ordinal);
            return index < 0 ? output : output.Substring(0, index) + display + output.Substring(index + raw.Length);
        }
    }

    [HarmonyPatch(typeof(CookingRecipe), nameof(CookingRecipe.FromIngredients),
        new[] { typeof(ReadOnlySpan<GameObject>), typeof(ProceduralCookingEffect), typeof(string), typeof(string) })]
    internal static class RecipeCreationPatch
    {
        private static void Prefix(out RecipeNames.NameDraws __state)
        {
            __state = RecipeNames.Active;
            RecipeNames.Active = RecipeNames.Begin();
        }

        private static void Postfix(CookingRecipe __result) => RecipeNames.Remember(__result, RecipeNames.Active);

        private static void Finalizer(RecipeNames.NameDraws __state) => RecipeNames.Active = __state;
    }

    [HarmonyPatch(typeof(CookingRecipe), nameof(CookingRecipe.GenerateRecipeName))]
    internal static class RecipeGenerationPatch
    {
        private static readonly FieldInfo Parts = AccessTools.Field(typeof(CookingRecipe), "_recipieNameParts");

        private static string ExpandCategory(string[] query)
        {
            if (RecipeNames.Active is RecipeNames.NameDraws meal
                && query.Length == 3 && query[0] == RecipeNames.CategoryPool && query[2] == "!random")
            {
                meal.Category = query[1];
                meal.Reading = true;
            }
            return HistoricStringExpander.Expand(query);
        }

        private static void Postfix(string __result, List<string> liquids)
        {
            if (RecipeNames.Active is RecipeNames.NameDraws meal && meal.Reading)
                meal.Render(__result, (List<(string, string)>)Parts.GetValue(null), liquids);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var expand = AccessTools.Method(typeof(HistoricStringExpander), nameof(HistoricStringExpander.Expand), new[] { typeof(string[]) });
            var calls = code.Where((instruction, i) => i >= 3 && instruction.Calls(expand)
                && code[i - 1].opcode == OpCodes.Stelem_Ref && code[i - 2].LoadsConstant("!random")).ToArray();
            if (calls.Length == 1)
                calls[0].operand = AccessTools.Method(typeof(RecipeGenerationPatch), nameof(ExpandCategory));
            return code;
        }
    }

    [HarmonyPatch(typeof(HistoricStringExpander), "InternalExpandQuery")]
    internal static class RecipeSpiceDrawPatch
    {
        private static void Prefix(string[] parts, IDictionary<string, string> vars, ref Random R)
        {
            if (R == null || RecipeNames.Active is not RecipeNames.NameDraws meal || !meal.Reading
                || parts.Length < 5 || parts[0] != "spice" || parts[^1] != "!random")
                return;
            int root = parts[1] == "nativeTemplateReview" ? 2 : 1;
            if (parts[root] != "cooking" || parts[root + 1] != "recipeNames")
                return;
            string pool = string.Join(".", parts.Skip(root).Take(parts.Length - root - 1)
                .Select(piece => vars != null && vars.TryGetValue(piece, out string bound) ? bound : piece));
            R = new RecipeNames.PoolRandom(meal, R, pool);
        }
    }

    [HarmonyPatch(typeof(CookingRecipe), nameof(CookingRecipe.GetDisplayName))]
    internal static class RecipeDisplayPatch
    {
        private static void Postfix(CookingRecipe __instance, ref string __result)
            => __result = RecipeNames.Present(__instance, __result);
    }

    [HarmonyPatch(typeof(CookingRecipe), nameof(CookingRecipe.GenerateRecipeTile))]
    internal static class RecipeTilePatch
    {
        private static void Prefix(out bool __state)
        {
            __state = RecipeNames.TileName;
            RecipeNames.TileName = true;
        }

        private static void Finalizer(bool __state) => RecipeNames.TileName = __state;
    }
}
