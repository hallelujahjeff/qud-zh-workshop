using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ConsoleLib.Console;
using HarmonyLib;
using HistoryKit;
using Qud.API;
using XRL;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Core;
using XRL.Language;
using XRL.Liquids;
using XRL.Rules;
using XRL.UI;
using XRL.World;
using XRL.World.Conversations;
using XRL.World.Conversations.Parts;
using XRL.World.Effects;
using XRL.World.Parts;
using XRL.World.Skills.Cooking;
using XRL.World.Text;
using XRL.World.Text.Delegates;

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

    private sealed class RecipeOfferFixture : WaterRitualCookingRecipe
    {
        internal string OuterColor = "g";
        internal string PriceColor = "C";
        public override string Lowlight => OuterColor;
        public override string Numeric => PriceColor;
    }

    private static bool captureForgetRecipe;

    [HarmonyPatch(typeof(Popup), nameof(Popup.ShowYesNo),
        new[] { typeof(string), typeof(string), typeof(bool), typeof(DialogResult), typeof(Action<DialogResult>) })]
    private static class ForgetRecipeProbe
    {
        private static bool Prefix(string Message, ref DialogResult __result)
        {
            if (!captureForgetRecipe)
                return true;
            lastPopup = Message;
            __result = DialogResult.No;
            return false;
        }
    }

    private static void VerifyFixedRecipePresentation(bool chinese, XRLGame game)
    {
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        var display = AccessTools.TypeByName(ns + "FixedRecipeText");
        if (display == null)
            return;
        var menu = AccessTools.TypeByName(ns + "FixedRecipeDisplayPatch");
        var lesson = AccessTools.TypeByName(ns + "RecipeLessonPatch");
        var recipeTypes = new[]
        {
            (typeof(AppleMatz), "Apple Matz", "苹果马茨薄饼", "自然恢复速率"),
            (typeof(HotandSpiny), "Hot and Spiny", "火辣带刺", "高温抗性"),
            (typeof(MahLahSoup), "Mah Lah Soup", "马拉赫汤", "淡水"),
            (typeof(ThePorridge), "The Porridge", "那锅粥", "疾病豁免"),
            (typeof(MushroomCider), "Mulled Mushroom Cider", "热香料蘑菇苹果酒", "真菌感染"),
            (typeof(GoatAndSweetLeaf), "Goat in Sweet Leaf", "甜叶裹山羊肉", "触物知史"),
            (typeof(BoneBabka), "Bone Babka", "骨香巴布卡", "掘地爪"),
            (typeof(TongueAndCheek), "Tongue and Cheek", "舌颊双拼", "黏舌"),
            (typeof(CloacaSurprise), "Cloaca Surprise", "泄殖腔惊喜", "?????"),
            (typeof(CrystalDelight), "Crystal Delight", "水晶乐事", "?????"),
        };
        void Binding(MethodBase target, Type owner, string method, int count)
        {
            var expected = AccessTools.Method(owner, method);
            Check(PatchProcessor.GetCurrentInstructions(target).Count(code => code.Calls(expected)) == count,
                "A stock recipe display was not connected: " + target + " / " + method);
        }
        var campfire = AccessTools.Method(typeof(Campfire), nameof(Campfire.CookFromRecipe));
        var cookbook = AccessTools.Method(typeof(Cookbook), nameof(Cookbook.HandleEvent), new[] { typeof(InventoryActionEvent) });
        var offer = AccessTools.Method(typeof(WaterRitualCookingRecipe), "HandleEvent", new[] { typeof(GetChoiceTagEvent) });
        var share = AccessTools.Method(typeof(WaterRitualCookingRecipe), "HandleEvent", new[] { typeof(EnteredElementEvent) });
        Binding(campfire, menu, "MenuOptions", 1);
        Binding(campfire, display, "CampfireDetails", 1);
        Binding(campfire, typeof(CookingRecipe), nameof(CookingRecipe.GetCampfireDescription), 1);
        Binding(cookbook, display, "Title", 1);
        Binding(cookbook, display, "Description", 1);
        Binding(AccessTools.Method(typeof(JournalScreen), nameof(JournalScreen.UpdateEntries)), display, "JournalDetails", 1);
        Binding(AccessTools.Method(typeof(JournalScreen), nameof(JournalScreen.HandleDelete)), lesson, "Forget", 1);
        Binding(offer, lesson, "Offer", 1);
        Binding(share, lesson, "Shared", 1);
        var fixedNotice = AccessTools.TypeByName(ns + "FixedNoticePatch");
        Binding(share, fixedNotice, "Translate", 4);
        var restrict = AccessTools.Method(fixedNotice, "Translate");
        foreach (var (offset, original, localized) in new[]
        {
            ("003C", "True kin cannot digest this meal.", "真裔无法消化这道菜。"),
            ("006E", "Only true kin can digest this meal.", "只有真裔能消化这道菜。"),
            ("00A0", "Mutants cannot digest this meal.", "变种人无法消化这道菜。"),
            ("00D2", "Only mutants can digest this meal.", "只有变种人能消化这道菜。"),
        })
            Check((string)restrict.Invoke(null, new object[] { original, "PANEL-06007FC6-" + offset })
                == (chinese ? localized : original), "An existing recipe restriction lost its translation.");

        var ordinary = new CookingRecipe { DisplayName = "Apple Matz", OriginalName = "Apple Matz" };
        Check(CookingReplacers.Name(null, ordinary) == ordinary.GetDisplayName(), "A player-selected recipe name was translated.");
        var descriptions = new List<Tuple<string, JournalRecipeNote>>();
        var body = AccessTools.Method(display, "CampfireDetails");
        var presented = AccessTools.Method(display, "JournalDetails");
        foreach (var (type, english, translated, effect) in recipeTypes)
        {
            var recipe = (CookingRecipe)System.Runtime.Serialization.FormatterServices.GetUninitializedObject(type);
            recipe.Components = new List<ICookingRecipeComponent>();
            recipe.Effects = new List<ICookingRecipeResult>();
            string title = "{{W|" + english + "}}";
            string localizedTitle = "{{W|" + translated + "}}";
            string originalDescription = recipe.GetDescription();
            Check(recipe.GetDisplayName() == title && recipe.GetOriginalName() == type.Name,
                "The real recipe override or its original identity changed: " + type.Name);
            string shown = "=recipe.name=".StartReplace().SetArgument("recipe", recipe).ToString();
            string recolored = "=recipe.name.recolor:C=".StartReplace().SetArgument("recipe", recipe).ToString();
            Check(shown == (chinese ? localizedTitle + StatusMark : title)
                && recolored == (chinese ? "{{C|" + translated + "}}" + StatusMark : "{{C|" + english + "}}"),
                "The native name and recolor placeholders changed: " + shown + " / " + recolored);
            var note = new JournalRecipeNote { ID = type.Name, Recipe = recipe, Text = title + "\nfixture ingredients\n\n" + originalDescription };
            note.AppendHistory("fixture history");
            string stock = recipe.GetCampfireDescription();
            string campfireShown = (string)body.Invoke(null, new object[] { recipe });
            string journalShown = (string)presented.Invoke(null, new object[] { note });
            Check(chinese ? campfireShown.StartsWith("{{W|" + translated + StatusMark + "}}", StringComparison.Ordinal)
                && campfireShown.Contains(effect) && !campfireShown.Contains(english)
                && journalShown.StartsWith("{{W|" + translated + StatusMark + "}}\nfixture ingredients\n\n", StringComparison.Ordinal)
                && journalShown.Contains(effect) && journalShown.EndsWith("\nfixture history", StringComparison.Ordinal)
                : campfireShown == stock && journalShown == note.GetDisplayText(),
                "A fixed menu, journal phrase, ingredient or effect rendered incorrectly: " + campfireShown + " / " + journalShown);
            Check(recipe.GetDisplayName() == title && recipe.GetDescription() == originalDescription && note.Text.StartsWith(title),
                "A Chinese card overwrote a stored name or effect description.");
            descriptions.Add(Tuple.Create(stock + "\n\n", note));
        }

        descriptions.Reverse();
        descriptions.Add(Tuple.Create<string, JournalRecipeNote>("fixture show hidden", null));
        var options = (string[])AccessTools.Method(menu, "MenuOptions").Invoke(null, new object[] { descriptions });
        for (int i = 0; i < descriptions.Count - 1; i++)
            Check(options[i] == (string)body.Invoke(null, new object[] { descriptions[i].Item2.Recipe }) + "\n\n"
                && descriptions[i].Item1.StartsWith(descriptions[i].Item2.Recipe.GetDisplayName()),
                "A campfire menu option moved away from its original recipe or mutated the sort input.");
        Check(options.Last() == "fixture show hidden", "The menu lost the option to show unavailable recipes.");

        var learned = descriptions.First(x => x.Item2?.Recipe is AppleMatz).Item2;
        placeOutput.Clear();
        learned.Reveal("fixture cook");
        learned.Reveal("other cook");
        new JournalRecipeNote { Recipe = learned.Recipe }.Reveal("quiet", Silent: true);
        Check(placeOutput.SequenceEqual(new[] { ("journal", chinese ? "你学会了做{{W|苹果马茨薄饼}}！" + StatusMark
            : "You learn to cook {{W|Apple Matz}}!") }) && learned.Revealed && learned.LearnedFrom == "fixture cook"
            && learned.Recipe.TimeLearned == game.TimeTicks, "Recipe reveal order, trigger, text or time changed.");

        captureForgetRecipe = true;
        try
        {
            Check(!JournalScreen.HandleDelete(JournalScreen.STR_RECIPES, learned, game.Player.Body)
                && lastPopup == (chinese ? "确定忘掉这份食谱吗？\n\n{{y|{{W|苹果马茨薄饼}}}}" + StatusMark
                    : "Are you sure you want to forget this recipe?\n\n{{y|{{W|Apple Matz}}}}") && learned.Revealed,
                "Canceling the forget prompt lost the note or showed the wrong recipe: " + lastPopup);
        }
        finally
        {
            captureForgetRecipe = false;
        }

        var faction = AccessTools.Field(typeof(WaterRitual), "_RecordFaction");
        var savedFaction = faction.GetValue(null);
        try
        {
            faction.SetValue(null, Blank<Faction>());
            var ritual = new RecipeOfferFixture { Recipe = learned.Recipe, Reputation = 11 };
            foreach (var (outer, price) in new[] { ("g", "C"), ("K", "r"), ("K", "") })
            {
                ritual.OuterColor = outer;
                ritual.PriceColor = price;
                var choice = new GetChoiceTagEvent();
                Check(!ritual.HandleEvent(choice), "A recipe choice changed the stock event return value.");
                string expected = chinese ? $"{{{{{outer}|[学会烹制 {{{{W|{{{{W|苹果马茨薄饼}}}}}}}}，消耗 {{{{{price}|-11}}}} 声望]}}}}{StatusMark}"
                    : $"{{{{{outer}|[learn to cook {{{{W|{{{{W|Apple Matz}}}}}}}}: {{{{{price}|-11}}}} reputation]}}}}";
                Check(choice.Tag == expected, "A recipe choice lost its name, colors or price: " + choice.Tag);
            }
        }
        finally
        {
            faction.SetValue(null, savedFaction);
        }
        System.Console.WriteLine("Fixed recipes: ten stock names, eight descriptions, menu order, colored and silent lessons, and unmodified identities.");
    }
}
