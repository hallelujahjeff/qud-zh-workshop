using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using System.Xml.Linq;
using System.Linq;
using System.Reflection;
using ConsoleLib.Console;
using HarmonyLib;
using RecipeLessonPatch = HallelujahJeff.QudZhWorkshopProbe.RecipeLessonPatch;
using HistoryKit;
using Newtonsoft.Json.Linq;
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
using XRL.World.Parts.Skill;
using XRL.World.Skills;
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

    private static bool expectMissingStockRecipeIngredient;
    private static int missingStockRecipeIngredient;

    private sealed class SelectedRecipeWord : Random
    {
        private readonly int index;
        private readonly int size;
        internal bool Chosen { get; private set; }

        internal SelectedRecipeWord(int index, int size) : base(137)
        {
            this.index = index;
            this.size = size;
        }

        public override int Next(int min, int max)
        {
            if (Chosen)
                return base.Next(min, max);
            Check(min == 0 && max == size, "The native recipe lookup drew a different pool first.");
            Chosen = true;
            return index;
        }
    }

    private static void VerifyRecipeVocabulary(string directory)
    {
        var stock = (JObject)HistoricSpice.root["cooking"]["recipeNames"];
        var review = (JObject)HistoricSpice.root["nativeTemplateReview"]["cooking"]["recipeNames"];
        var report = new List<string> { "Pool,Index,Rendered" };
        string Csv(string text) => "\"" + text.Replace("\"", "\"\"") + "\"";
        void Replay(JObject node, string path)
        {
            foreach (var property in node.Properties())
            {
                string pool = path + property.Name;
                if (property.Value is JObject child)
                {
                    Replay(child, pool + ".");
                    continue;
                }
                var originals = (JArray)property.Value;
                JToken translation = review;
                foreach (string part in pool.Split('.'))
                    translation = translation[part];
                Check(translation is JArray words && words.Count == originals.Count,
                    "The stock recipe pool and staged pool have a different number of entries: " + pool);
                for (int i = 0; i < originals.Count; i++)
                {
                    var rng = new SelectedRecipeWord(i, originals.Count);
                    var builder = ("=spice:nativeTemplateReview.cooking.recipeNames." + pool + ".!random=").StartReplace()
                        .AddSpiceHistory(new History(0, rng)).SetArgument("dishName", "炖菜");
                    for (int ingredient = 1; ingredient <= 3; ingredient++)
                    {
                        builder.AddSpiceVariable("$ingredient" + ingredient, "cider");
                        builder.SetArgument("ingredientDisplay" + ingredient, "苹果酒");
                    }
                    builder.AddSpiceVariable("$LimbDisplayName", "蜥尾").AddSpiceVariable("$FaceDisplayName", "蜥脸")
                        .AddSpiceVariable("$HeadDisplayName", "蜥头").AddSpiceVariable("$JerkyDisplayName", "熊肉干");
                    string rendered = builder.ToString();
                    string plain = ColorUtility.StripFormatting(rendered);
                    Check(rng.Chosen && HasChinese(plain) && plain.IndexOfAny(new[] { '=', '<', '>', '$' }) < 0
                        && !plain.Any(ch => ch is >= 'a' and <= 'z' or >= 'A' and <= 'Z'),
                        $"An indexed recipe word did not expand in Chinese: {pool}:{i} -> {rendered}");
                    report.Add(Csv(pool) + "," + i + "," + Csv(rendered));
                }
            }
        }
        Replay(stock, "");
        Check(report.Count == 1219, "An original recipe word was not rendered.");
        File.WriteAllLines(Path.Combine(directory, "harmony-recipe-spice-zh.csv"), report);
        Console.WriteLine("Recipe vocabulary: 1218 indexed stock phrases rendered through the native spice resolver.");
    }

    private static void VerifyCookingFearSkillDisplay(bool chinese)
    {
        var factorySlot = AccessTools.Field(typeof(SkillFactory), "_Factory");
        object original = factorySlot.GetValue(null);
        const string skill = "Persuasion_Intimidate";
        const string raw = "Intimidate";
        const string translated = "{{W|威吓}}";
        var factory = Blank<SkillFactory>();
        factory.PowersByClass = new Dictionary<string, PowerEntry> {
            [skill] = new PowerEntry { Class = skill, Name = raw, BaseDisplayName = translated },
        };
        try
        {
            factorySlot.SetValue(null, factory);
            var effect = new CookingDomainFear_UnitIntimidate { skillWasAdded = true, Tier = 2 };
            string expected = chinese ? translated : raw;
            Check(effect.GetDescription().Contains(expected) && effect._SkillDisplayName == raw,
                "The cooking fear effect lost the inherited skill name or cached a localized identity.");
            foreach (string bonus in new[] { "0", "2" })
            {
                effect.BonusTier = bonus;
                string template = effect.GetTemplatedDescription();
                Check(template.Contains(expected) && effect._SkillDisplayName == raw
                    && (bonus == "0" || template.Contains("+4")),
                    "The original cooking preview lost its skill, stored name or numerical bonus: " + template);
            }
            const string authored = "{{G|Authored ability}}";
            effect.SkillDisplayName = authored;
            Check(effect.GetDescription().Contains(authored) && effect.GetTemplatedDescription().Contains(authored)
                && effect._SkillDisplayName == authored,
                "A custom cooking effect skill name was replaced.");
            effect.skillWasAdded = false;
            Check(effect.GetDescription().Contains("+4"), "The original improved-skill branch changed its bonus.");
            VerifyCookingFearInitialization(expected, raw);
        }
        finally { factorySlot.SetValue(null, original); }
        Console.WriteLine("Cooking fear skill: both original descriptions, preview branches, custom names and stable cached identity.");
    }

    private static void VerifyCookingFearInitialization(string expected, string raw)
    {
        foreach (bool hasSkill in new[] { false, true })
        {
            var actor = CookbookObject("FixtureFearInit", "fixture fear effect target");
            if (hasSkill)
                actor.AddPart(new Persuasion_Intimidate(), DoRegistration: false);
            var effect = new CookingDomainFear_UnitIntimidate { AddedTier = "2", BonusTier = "3", wasApplied = true };
            effect.Init(actor);
            string description = effect.GetDescription();
            Check(effect.TrackingProperty == "EquippedPersuasion_Intimidate" && effect._SkillDisplayName == raw
                && effect.Tier == (hasSkill ? 3 : 2) && !effect.wasApplied && effect.skillWasAdded == !hasSkill
                && effect.GetTemplatedDescription().Contains(expected) && (hasSkill ? description.Contains("+6") : description.Contains(expected)),
                "The original cooking skill initialization changed its native cached identity, skill branch or tier.");
        }
        Console.WriteLine("Cooking fear initialization: native skill cache, both original tiers, tracking property and displayed skill.");
    }

    private static void VerifyRecipeNames(bool chinese, string gameData, string workshop, string standalone)
    {
        const string scope = "HallelujahJeff.QudZh.Recipes";
        const string id = "=spice:cooking.recipeNames.$ingredientCount.!random|title=";
        var generation = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.RecipeGenerationPatch");
        if (generation == null)
            return;
        VerifyCookingFearSkillDisplay(chinese);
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
        core.Game.Player = new GamePlayer();
        XRLCore.Core = core;
        var oldRandom = Stat.Rnd;
        var oldChoiceRandom = Stat.Rand;
        var oldHistoryRandom = Stat.Rnd4;
        var liquidTable = AccessTools.Field(typeof(LiquidVolume), "_Liquids");
        var oldLiquids = liquidTable.GetValue(null);
        var factoryField = AccessTools.Field(typeof(GameObjectFactory), "_Factory");
        var oldFactory = factoryField.GetValue(null);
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
            (CookingRecipe Recipe, int Game, int Choice, int History) Create(int count, int seed, GameObject[] food = null)
            {
                Stat.Rnd = new Random(seed + 1000);
                Stat.Rand = new Random(seed + 1500);
                Stat.Rnd4 = new TrackedRecipeRandom(seed + 2000);
                core.Game.sultanHistory = new History(0);
                var result = CookingRecipe.FromIngredients((food ?? objects).AsSpan(0, count), new ProceduralCookingEffect(),
                    "FixtureChef", "generic,sweet");
                return (result, Stat.Rnd.Next(), Stat.Rand.Next(), Stat.Rnd4.Next());
            }

            bool sawLiquidLabel = false;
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
                    if (chinese && count == 1 && seed == 0)
                        Check(recipe.OriginalName == "Roast with Cider" && dish == "烤肉佐以苹果酒"
                            && originalDisplay == "{{W|FixtureChef的Roast with Cider}}",
                            "The independent recipe template leaked into the stored name or the original fallback: "
                            + recipe.OriginalName + " / " + originalDisplay + " / " + display);
                    sawLiquidLabel |= dish.Contains("苹果酒（") || dish.Contains("蜂蜜（") || dish.Contains("黏液（");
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
            Check(!chinese || sawLiquidLabel, "A real liquid label did not appear in any of the generated noun phrases.");
            Check(ObservedRecipePattern.Patterns.Count == 16, "Some stock recipe patterns were missing: "
                + string.Join(", ", ObservedRecipePattern.Patterns.OrderBy(pair => pair)));
            if (chinese)
            {
                var native = (StringMap<string>)lookup.Invoke(null, new object[] { "CookingRecipe Name Generator" });
                bool hadNative = native.TryGetValue(id, out string previousNative);
                const string authored = "Author's recipe template";
                try
                {
                    native[id] = authored;
                    core.Game.StringGameState.Clear();
                    var recipe = Create(1, 0).Recipe;
                    Check(recipe.OriginalName == authored && recipe.DisplayName == authored
                        && ColorUtility.StripFormatting(recipe.GetDisplayName()) == "FixtureChef的" + authored,
                        "A third-party recipe template was replayed as a stock recipe.");
                }
                finally
                {
                    if (hadNative)
                        native[id] = previousNative;
                    else
                        native.Remove(id);
                }
            }
            System.Console.WriteLine("Recipes verified: 16 patterns, original names, tiles and colors, three random streams, and manual names.");

            if (File.Exists(standalone))
            {
                var mod = Blank<ModInfo>();
                mod.ID = HallelujahJeff.QudZhWorkshopProbe.ScopedStringLoadPatch.ModId;
                WithProbeStringLayer(chinese, () => new[] { standalone }, () => VerifyArchivedRecipeLiquidName(chinese), mod);
            }

            var factory = new GameObjectFactory();
            factoryField.SetValue(null, factory);
            static XElement RecipeIngredient(string file, string identity)
            {
                using var reader = XmlReader.Create(file, new XmlReaderSettings { CheckCharacters = false });
                return XElement.Load(reader).Elements("object").Single(node => (string)node.Attribute("Name") == identity);
            }
            foreach (string domain in new[] { "thirst", "ego" })
            {
                string domainId = "ProceduralCookingIngredient_" + domain;
                var node = RecipeIngredient(Path.Combine(gameData, "ObjectBlueprints", "Data.xml"), domainId);
                factory.Blueprints[domainId] = new GameObjectBlueprint { Name = domainId, Tags = node.Elements("tag")
                    .ToDictionary(tag => (string)tag.Attribute("Name"), tag => (string)tag.Attribute("Value")) };
            }
            GameObject StockIngredient(string file, string identity)
            {
                XElement stock = RecipeIngredient(Path.Combine(gameData, "ObjectBlueprints", file), identity);
                XElement local = chinese ? RecipeIngredient(Path.Combine(workshop, file), identity) : stock;
                XElement part = local.Elements("part").Single(node => (string)node.Attribute("Name") == "Render");
                XElement cooking = stock.Elements("part").Single(node => (string)node.Attribute("Name") == "PreparedCookingIngredient");
                var blueprint = new GameObjectBlueprint { Name = identity };
                blueprint.Parts["Render"] = new GamePartBlueprint("Render")
                {
                    Parameters = new Dictionary<string, string> { ["DisplayName"] = (string)part.Attribute("DisplayName") },
                };
                blueprint.Parts["PreparedCookingIngredient"] = new GamePartBlueprint("PreparedCookingIngredient")
                {
                    Parameters = new Dictionary<string, string> {
                        ["type"] = (string)cooking.Attribute("type"), ["charges"] = (string)cooking.Attribute("charges"),
                    },
                };
                factory.Blueprints[identity] = blueprint;
                return factory.CreateObject(identity);
            }
            using var sheaf = StockIngredient("Foods.xml", "Vinewafer Sheaf");
            using var dust = StockIngredient("HiddenObjects.xml", "Amaranthine Dust");
            bool sawSheaf = false;
            missingStockRecipeIngredient = 0;
            foreach (var food in new[] { new[] { sheaf, objects[0], objects[1] }, new[] { dust }, new[] { dust, sheaf } })
            {
                expectMissingStockRecipeIngredient = food[0] == dust;
                for (int seed = 0; seed < 24; seed++)
                {
                    core.Game.StringGameState.Clear();
                    strings.Remove(id);
                    var stock = Create(food.Length, seed, food);
                    if (chinese)
                        strings[id] = template;
                    var translated = Create(food.Length, seed, food);
                    Check((stock.Game, stock.Choice, stock.History) == (translated.Game, translated.Choice, translated.History)
                        && stock.Recipe.OriginalName == translated.Recipe.OriginalName
                        && stock.Recipe.Tile.Tile == translated.Recipe.Tile.Tile,
                        "Solid or mixed recipe naming altered generation data.");
                    string display = translated.Recipe.GetDisplayName();
                    if (chinese)
                    {
                        string dish = ColorUtility.StripFormatting(display).Replace("FixtureChef的", "");
                        Check(HasChinese(dish) && !dish.Any(ch => ch is >= 'a' and <= 'z' or >= 'A' and <= 'Z')
                            && !dish.Contains('<') && !dish.Contains('='),
                            "Stock solid or mixed recipe fell back to English: " + display);
                        if (dish.Contains("一叠藤皮薄饼"))
                        {
                            sawSheaf = true;
                            Check(dish.EndsWith(StatusMark, StringComparison.Ordinal), "The revised ingredient label lost its round mark.");
                        }
                        if (food[0] == dust)
                            Check(dish.EndsWith(StatusMark, StringComparison.Ordinal), "The newly covered ingredient lost its round mark.");
                    }
                    else
                        Check(display == stock.Recipe.GetDisplayName(), "An English solid recipe changed its display.");
                }
            }
            Check(missingStockRecipeIngredient > 0 && (!chinese || sawSheaf),
                "The stock missing pool or the real workshop ingredient label never reached its naming variant.");
            Console.WriteLine("Stock solid recipes: 72 mixed and solid cases confirmed display, ingredient label, original name and random streams.");
        }
        finally
        {
            expectMissingStockRecipeIngredient = false;
            ObservedRecipePattern.Patterns = null;
            liquidTable.SetValue(null, oldLiquids);
            factoryField.SetValue(null, oldFactory);
            Stat.Rnd = oldRandom;
            Stat.Rand = oldChoiceRandom;
            Stat.Rnd4 = oldHistoryRandom;
            XRLCore.Core = oldCore;
        }
    }

    private static void VerifyArchivedRecipeLiquidName(bool chinese)
    {
        const string archived = "cider（苹果酒）、honey（糖渍）、xcider（苹果酒）、unknown（未知）";
        const string repaired = "苹果酒、蜂蜜（糖渍）、xcider（苹果酒）、unknown（未知）";
        var savedMeal = new CookingRecipe {
            OriginalName = archived, DisplayName = archived, ChefName = "FixtureChef",
            Components = new List<ICookingRecipeComponent> {
                new PreparedCookingRecipieComponentLiquid { liquid = "cider" },
                new PreparedCookingRecipieComponentLiquid { liquid = "honey" },
                new PreparedCookingRecipieComponentLiquid { liquid = "unknown" },
            },
        };
        string Named(CookingRecipe recipe) => "=recipe.name=".StartReplace().SetArgument("recipe", recipe).ToString();
        string Recolored(CookingRecipe recipe) => "=recipe.name.recolor:C=".StartReplace().SetArgument("recipe", recipe).ToString();
        string StockColor(CookingRecipe recipe) => recipe.GetDisplayName().Replace("{{W|", "{{C|").Replace("&W", "&C");
        string Expected(string raw) => chinese ? raw.Replace(archived, repaired) : raw;
        string originalColor = StockColor(savedMeal);
        Check(originalColor.Contains(archived) && Recolored(savedMeal) == Expected(originalColor)
            && Named(savedMeal) == Expected(savedMeal.GetDisplayName())
            && savedMeal.DisplayName == archived && savedMeal.OriginalName == archived,
            "The archived recipe name lost its original color, safe liquid boundaries, or saved identity: " + Recolored(savedMeal));
        var note = new JournalRecipeNote { Recipe = savedMeal };
        var reveal = AccessTools.DeclaredMethod(typeof(JournalRecipeNote), nameof(JournalRecipeNote.Reveal));
        var learned = AccessTools.DeclaredMethod(typeof(RecipeLessonPatch), "Learned");
        string rawTitle = savedMeal.GetDisplayName();
        string lessonText = (string)learned.Invoke(null, new object[] { "You learn to cook ", rawTitle, "!", note });
        Check(PatchProcessor.GetCurrentInstructions(reveal).Count(op => op.Calls(learned)) == 1
            && lessonText == (chinese ? "你学会了做" + Expected(rawTitle) + "！" + StatusMark : "You learn to cook " + rawTitle + "!"),
            "The native learned recipe notice did not use the archived liquid name: " + lessonText);
        var oldSpeaker = ConversationUI.Speaker;
        try
        {
            var chef = new GameObject { Render = new Render { DisplayName = "{{G|厨师}}" } };
            GC.SuppressFinalize(chef);
            chef.SetBlueprint(new GameObjectBlueprint { Name = "Ritual recipe liquid chef fixture" });
            ConversationUI.Speaker = chef;
            var ritual = new RecipeOfferFixture { Recipe = savedMeal };
            var shareRoute = AccessTools.DeclaredMethod(typeof(RecipeLessonPatch), "Shared");
            string shared = (string)shareRoute.Invoke(null,
                new object[] { "The chef shares", " the recipe for {{W|", rawTitle, "}}!", ritual });
            string expectedShare = chinese ? chef.ShortDisplayName + "把" + Expected(rawTitle) + "的食谱教给了你！" + StatusMark
                : "The chef shares the recipe for {{W|" + rawTitle + "}}!";
            var offerRoute = AccessTools.DeclaredMethod(typeof(RecipeLessonPatch), "Offer");
            string[] offerParts = { "{{", "g", "|[learn to cook {{W|", rawTitle, "}}: {{", "C", "|", "-11", "}} reputation]}}" };
            string offer = (string)offerRoute.Invoke(null, new object[] { offerParts, ritual });
            Check(shared == expectedShare && (chinese ? offer.Contains(Expected(rawTitle)) && offer.EndsWith(StatusMark)
                    : offer == string.Concat(offerParts))
                && savedMeal.DisplayName == archived && savedMeal.OriginalName == archived,
                "The ritual recipe offer or lesson skipped the archived liquid name or rewrote its identity: " + shared);
        }
        finally
        {
            ConversationUI.Speaker = oldSpeaker;
        }
        Console.WriteLine("Learned liquid recipes: original journal output, repaired ingredient names, colors and English fallback.");
        var unnamedSource = new CookingRecipe { DisplayName = archived, Components = savedMeal.Components };
        Check(Recolored(unnamedSource) == Expected(StockColor(unnamedSource)) && unnamedSource.OriginalName == null,
            "The original unrecorded recipe name was skipped or acquired a saved identity.");
        savedMeal.SetNewName("我调的 cider（苹果酒）");
        Check(Recolored(savedMeal) == StockColor(savedMeal) && savedMeal.OriginalName == archived,
            "The archived recipe fallback changed a name chosen by the player.");
        Console.WriteLine("Archived liquid recipe names: native recolor, duplicated label, raw ID boundaries, missing liquid and authored fallback.");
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

    private static void VerifyPreparedCookingIngredients(bool chinese, string gameData)
    {
        const string prefix = "ProceduralCookingIngredient_";
        const string terms = "QudL10n.ItemEquipment.Crafting.SavedIngredient.Term";
        var factoryField = AccessTools.Field(typeof(GameObjectFactory), "_Factory");
        var previous = factoryField.GetValue(null);
        var factory = new GameObjectFactory();
        var domains = XElement.Load(Path.Combine(gameData, "ObjectBlueprints", "Data.xml"))
            .Elements("object").Select(node => ((string)node.Attribute("Name"),
                (string)node.Elements("tag").FirstOrDefault(tag => (string)tag.Attribute("Name") == "Description")?.Attribute("Value")))
            .Where(entry => entry.Item1.StartsWith(prefix, StringComparison.Ordinal) && entry.Item2 != null).ToArray();
        foreach (var (name, description) in domains)
            factory.Blueprints[name] = new GameObjectBlueprint { Name = name, Tags = new Dictionary<string, string> { ["Description"] = description } };
        factoryField.SetValue(null, factory);
        var item = new GameObject { Stacker = new Stacker { StackCount = 1 } };
        GC.SuppressFinalize(item);
        item.SetBlueprint(new GameObjectBlueprint { Name = "Meal ingredient fixture",
            Tags = new Dictionary<string, string> { ["SpecialCookingIngredient"] = "true" } });
        string Look(string domains, string authored = null)
        {
            var ingredient = new PreparedCookingIngredient { ParentObject = item, type = domains };
            ingredient.HandleEvent(new ObjectCreatedEvent());
            if (authored != null)
                ingredient.descriptionPostfix = authored;
            string cached = ingredient.descriptionPostfix;
            var examine = new GetShortDescriptionEvent();
            ingredient.HandleEvent(examine);
            Check(ingredient.descriptionPostfix == cached && ingredient.type == domains, "Inspecting an ingredient changed the stored part.");
            return examine.Postfix.ToString();
        }
        try
        {
            Check(domains.Length == 65, "The stock cooking domain inventory changed.");
            foreach (var (name, description) in domains)
            {
                string id = name[prefix.Length..];
                string expected = chinese ? "用于烹饪时，可赋予食物" + XRL.Language.Strings._S(terms, id) + "效果。" + StatusMark
                    : "Adds " + description + " effects to cooked meals.";
                string actual = Look(id);
                Check(actual.Contains(expected) && (!chinese || HasChinese(expected)),
                    "A stock cooking ingredient lost its effect: " + id + " / " + actual + " expected " + expected);
            }
            string display = Look("heat,cold,randomHighTier,cold");
            string effects = "基于热与火的、基于寒冷的或随机，通常强力";
            Check(display.Contains(chinese ? effects + "效果。" + StatusMark
                : "heat and fire-based; cold-based; or random, usually powerful"), "Combined cooking ingredient effects changed order: " + display);
            if (chinese)
            {
                foreach (var (name, _) in domains)
                    factory.Blueprints[name].Tags["Description"] = XRL.Language.Strings._S(terms, name[prefix.Length..]);
                Check(Look("heat,cold,randomHighTier,cold").Contains(effects + "效果。" + StatusMark),
                    "The installed Chinese domain tags did not produce a Chinese sentence.");
            }
            Check(Look("heat", "Adds a mod-authored effect to cooked meals.").Contains("Adds a mod-authored effect to cooked meals."),
                "A customized ingredient rule was overwritten.");

            var servings = new PreparedCookingIngredient { ParentObject = item };
            foreach (int count in new[] { 0, 1, 3 })
            {
                servings.charges = count;
                var nameEvent = new GetDisplayNameEvent();
                servings.HandleEvent(nameEvent);
                string colored = "{{C|" + count + "}}";
                string singular = count == 1 ? "serving" : "servings";
                string tag = chinese ? "{{y|[" + colored + " 份烹饪用料]" + StatusMark + "}}"
                    : "{{y|[" + colored + " cooking " + singular + "]}}";
                Check(count == 0 ? nameEvent.DB.Count == 0 : nameEvent.DB.ContainsKey(tag), "The serving count or its original visibility changed: " + tag);
                foreach (int stackCount in new[] { 1, 4 })
                {
                    item.Stacker.StackCount = stackCount;
                    var stack = Event.New("SelfRenderStackerDisplay");
                    servings.FireEvent(stack);
                    string multiplier = stackCount == 1 ? "" : " x" + stackCount;
                    string expected = "[" + colored + (chinese ? " 份]" + multiplier + StatusMark : " " + singular + "]" + multiplier);
                    Check(stack.GetStringParameter("Display").TrimEnd() == expected, "Wrong stack/serving count: " + stack.GetStringParameter("Display"));
                }
            }
        }
        finally
        {
            factoryField.SetValue(null, previous);
        }
        Console.WriteLine("Prepared ingredients: 65 stock effects, duplicate suppression, localized tags, servings and stack counts.");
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
            Check(chinese ? stock.Contains(effect) : stock.Contains(originalDescription),
                "The original campfire description did not consume the archived effect lookup.");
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
        var savedSpeaker = ConversationUI.Speaker;
        try
        {
            faction.SetValue(null, Blank<Faction>());
            var ritual = new RecipeOfferFixture { Recipe = learned.Recipe, Reputation = 11 };
            var chef = new GameObject { Render = new Render { DisplayName = "{{G|厨师}}" } };
            GC.SuppressFinalize(chef);
            chef.SetBlueprint(new GameObjectBlueprint { Name = "Ritual recipe chef fixture" });
            ConversationUI.Speaker = chef;
            const string recipeName = "{{W|Apple Matz}}";
            string lessonText = (string)AccessTools.DeclaredMethod(lesson, "Shared").Invoke(null,
                new object[] { "The chef shares", " the recipe for {{W|", recipeName, "}}!", ritual });
            Check(lessonText == (chinese ? chef.ShortDisplayName + "把{{W|苹果马茨薄饼}}的食谱教给了你！" + StatusMark
                : "The chef shares the recipe for {{W|" + recipeName + "}}!"), "The existing ritual recipe lesson failed its colored display: " + lessonText);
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
            ConversationUI.Speaker = savedSpeaker;
        }
        System.Console.WriteLine("Fixed recipes: ten stock names, eight descriptions, menu order, colored and silent lessons, and unmodified identities.");
        System.Console.WriteLine("Campfire recipe archive: native details consume the original effect description and keep the stored source.");
    }
}
