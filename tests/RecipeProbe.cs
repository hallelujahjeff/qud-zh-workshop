using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ConsoleLib.Console;
using HarmonyLib;
using HistoryKit;
using XRL;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Core;
using XRL.Language;
using XRL.Liquids;
using XRL.Rules;
using XRL.World;
using XRL.World.Effects;
using XRL.World.Parts;
using XRL.World.Skills.Cooking;

internal static partial class QuestPreviewProbe
{
    private sealed class TrackedRecipeRandom : Random
    {
        internal readonly List<int> Choices = new List<int>();

        internal TrackedRecipeRandom(int seed) : base(seed) { }

        public override int Next(int min, int max)
        {
            int choice = base.Next(min, max);
            Choices.Add(choice);
            return choice;
        }
    }

    [HarmonyPatch(typeof(HistoricStringExpander), "InternalExpandQuery")]
    private static class ObservedRecipePattern
    {
        internal static HashSet<(int Count, int Variant)> Patterns;

        [HarmonyPriority(Priority.First)]
        private static void Prefix(string[] parts, IDictionary<string, string> vars, Random R,
            out (TrackedRecipeRandom Random, int Count, int Offset) __state)
        {
            __state = default;
            if (Patterns == null || R is not TrackedRecipeRandom rng || parts.Length != 5 || parts[0] != "spice"
                || parts[1] != "cooking" || parts[2] != "recipeNames" || parts[3] != "$ingredientCount")
                return;
            int count = vars["$ingredientCount"] switch { "threeIngredientMeal" => 3, "twoIngredientMeal" => 2, _ => 1 };
            __state = (rng, count, rng.Choices.Count);
        }

        private static void Postfix((TrackedRecipeRandom Random, int Count, int Offset) __state)
        {
            if (__state.Random != null && __state.Offset < __state.Random.Choices.Count)
                Patterns.Add((__state.Count, __state.Random.Choices[__state.Offset]));
        }
    }

    private static void VerifyRecipeNames(bool chinese)
    {
        const string scope = "HallelujahJeff.QudZh.Recipes";
        const string id = "=spice:cooking.recipeNames.$ingredientCount.!random|title=";
        var generation = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.RecipeGenerationPatch");
        if (generation == null)
            return;
        var generate = AccessTools.Method(typeof(CookingRecipe), nameof(CookingRecipe.GenerateRecipeName));
        var binding = AccessTools.Method(generation, "ExpandCategory");
        Check(PatchProcessor.GetCurrentInstructions(generate).Count(instruction => instruction.Calls(binding)) == 1,
            "The stock category draw was not attached to the recipe display.");
        var lookup = AccessTools.Method(typeof(StringsLoader), "ContextStrings");
        var strings = (StringMap<string>)lookup.Invoke(null, new object[] { scope });
        Check(strings.TryGetValue(id, out string template) == chinese, "The reviewed recipe template loaded for the wrong language.");

        var oldCore = XRLCore.Core;
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.StringGameState = new Dictionary<string, string>();
        XRLCore.Core = core;
        var oldRandom = Stat.Rnd;
        var oldChoiceRandom = Stat.Rand;
        var oldHistoryRandom = Stat.Rnd4;
        var liquidTable = AccessTools.Field(typeof(LiquidVolume), "_Liquids");
        var oldLiquids = liquidTable.GetValue(null);
        var ingredients = new[] { ("cider", "苹果酒"), ("honey", "蜂蜜"), ("slime", "黏液") };
        var liquids = new StringMap<BaseLiquid>();
        GameObject Ingredient(string type, string label)
        {
            var liquid = Blank<BaseLiquid>();
            liquid.ID = type;
            liquid.Blueprint = Blank<LiquidBlueprint>();
            liquid.Blueprint.DisplayName = label;
            liquid.Blueprint.PreparedCookingIngredient = "sweet";
            liquids[type] = liquid;
            var obj = new GameObject();
            GC.SuppressFinalize(obj);
            var volume = new LiquidVolume { Primary = type, Volume = 3 };
            volume.ComponentLiquids.Add(type, 1000);
            obj.LiquidVolume = volume;
            obj.PartsList.Add(volume);
            return obj;
        }

        var objects = ingredients.Select(ingredient => Ingredient(ingredient.Item1, ingredient.Item2)).ToArray();
        liquidTable.SetValue(null, liquids);
        ObservedRecipePattern.Patterns = new HashSet<(int, int)>();
        try
        {
            (CookingRecipe Recipe, int Game, int Choice, int History) Create(int count, int seed)
            {
                Stat.Rnd = new Random(seed + 1000);
                Stat.Rand = new Random(seed + 1500);
                Stat.Rnd4 = new TrackedRecipeRandom(seed + 2000);
                core.Game.sultanHistory = new History(0);
                var result = CookingRecipe.FromIngredients(objects.AsSpan(0, count), new ProceduralCookingEffect(),
                    "FixtureChef", "generic,sweet");
                return (result, Stat.Rnd.Next(), Stat.Rand.Next(), Stat.Rnd4.Next());
            }

            for (int count = 1; count <= 3; count++)
            {
                for (int seed = 0; seed <= 40; seed++)
                {
                    core.Game.StringGameState.Clear();
                    strings.Remove(id);
                    var stock = Create(count, seed);
                    string originalDisplay = stock.Recipe.GetDisplayName();
                    if (chinese)
                        strings[id] = template;
                    var patched = Create(count, seed);
                    var recipe = patched.Recipe;
                    Check((stock.Game, stock.Choice, stock.History) == (patched.Game, patched.Choice, patched.History)
                        && stock.Recipe.OriginalName == recipe.OriginalName && recipe.OriginalName == recipe.DisplayName
                        && stock.Recipe.Tile.Tile == recipe.Tile.Tile && stock.Recipe.Tile.DetailColor == recipe.Tile.DetailColor
                        && stock.Recipe.Tile.ColorString == recipe.Tile.ColorString,
                        $"Recipe {count}/{seed} changed an original draw, name, tile or color. "
                        + $"stock=({stock.Game}, {stock.Choice}, {stock.History}, {stock.Recipe.OriginalName}, "
                        + $"{stock.Recipe.Tile.Tile}, {stock.Recipe.Tile.DetailColor}, {stock.Recipe.Tile.ColorString}) "
                        + $"patched=({patched.Game}, {patched.Choice}, {patched.History}, {recipe.OriginalName}, "
                        + $"{recipe.Tile.Tile}, {recipe.Tile.DetailColor}, {recipe.Tile.ColorString})");
                    string display = recipe.GetDisplayName();
                    string dish = ColorUtility.StripFormatting(display).Replace("FixtureChef的", "");
                    Check(chinese ? display != originalDisplay && display.Contains("FixtureChef的") && !dish.Contains("=")
                        && dish.Any(c => c >= '\u3400' && c <= '\u9fff') && !dish.Any(c => c >= 'A' && c <= 'Z' || c >= 'a' && c <= 'z')
                        : display == originalDisplay,
                        $"Unexpected display for recipe {count}/{seed}: {display} / {originalDisplay}");
                    var restored = new CookingRecipe { OriginalName = recipe.OriginalName, DisplayName = recipe.DisplayName,
                        ChefName = recipe.ChefName, Components = recipe.Components };
                    Check(restored.GetDisplayName() == display && restored.GetOriginalName() == recipe.OriginalName,
                        "Recipe display could not be reconstructed from the saved identity.");
                    recipe.SetNewName("Fixture custom name");
                    Check(ColorUtility.StripFormatting(recipe.GetDisplayName()) == "Fixture custom name",
                        "A recipe display overrode a player-authored name.");
                    recipe.SetNewName(null);
                    Check(recipe.GetDisplayName() == display, "Resetting a recipe name did not restore its generated display.");
                }
            }
            Check(ObservedRecipePattern.Patterns.Count == 16, "Some stock recipe patterns were missing: "
                + string.Join(", ", ObservedRecipePattern.Patterns.OrderBy(pair => pair)));
            System.Console.WriteLine("Recipes verified: 16 patterns, original names, tiles and colors, three random streams, and manual names.");
        }
        finally
        {
            ObservedRecipePattern.Patterns = null;
            liquidTable.SetValue(null, oldLiquids);
            Stat.Rnd = oldRandom;
            Stat.Rand = oldChoiceRandom;
            Stat.Rnd4 = oldHistoryRandom;
            XRLCore.Core = oldCore;
        }
    }
}
