using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Xml;
using System.Xml.Linq;
using ConsoleLib.Console;
using HarmonyLib;
using HistoryKit;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Qud.API;
using XRL;
using XRL.Collections;
using XRL.Core;
using XRL.Language;
using XRL.Rules;
using XRL.UI;
using XRL.World;
using XRL.World.Anatomy;
using XRL.World.Effects;
using XRL.World.Parts;
using XRL.World.Parts.Mutation;
using XRL.World.Skills.Cooking;

internal static partial class QuestPreviewProbe
{
    private static Dictionary<string, GameObject> campfireObjects;
    private static readonly List<string> campfireDraws = new List<string>();
    private static int campfireDestroyed;
    private static readonly List<(string Path, string Raw)> campfireSpicePicks = new();
    private static List<(string Path, string Raw)> annalSpiceProjection;
    private static Dictionary<string, int> campfireDirectedDraws;

    private static JToken TraceCampfireSpicePick(IList<JToken> pool, int index)
    {
        if (campfireDirectedDraws != null && pool is JToken token)
        {
            string path = token.Path;
            const string translated = "spice.nativeTemplateReview.";
            const string stock = "spice.";
            path = path.StartsWith(translated, StringComparison.Ordinal) ? path[translated.Length..]
                : path.StartsWith(stock, StringComparison.Ordinal) ? path[stock.Length..] : path;
            if (campfireDirectedDraws.TryGetValue(path, out int directed))
            {
                Check(directed >= 0 && directed < pool.Count, "Directed campfire selection was outside the original pool: " + path);
                index = directed;
            }
        }
        var value = pool[index];
        if (value is JValue)
        {
            var trace = annalSpiceProjection != null && HallelujahJeff.QudZhWorkshopProbe.ScopedSpiceDrawPatch.Annal?.Replaying == true
                ? annalSpiceProjection : campfireSpicePicks;
            trace.Add((value.Path, value.ToString()));
        }
        return value;
    }

    private static IEnumerable<CodeInstruction> TraceCampfireSpiceChoices(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var indexer = AccessTools.DeclaredPropertyGetter(typeof(IList<JToken>), "Item");
        var pick = AccessTools.DeclaredMethod(typeof(Random), nameof(Random.Next), new[] { typeof(int), typeof(int) });
        var trace = AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(TraceCampfireSpicePick));
        var matches = Enumerable.Range(1, code.Count - 1)
            .Where(i => code[i].Calls(indexer) && code[i - 1].Calls(pick)).ToArray();
        Check(matches.Length == 2, "The two native spice choice sites could not be traced.");
        foreach (int i in matches)
        {
            code[i].opcode = OpCodes.Call;
            code[i].operand = trace;
        }
        return code;
    }

    private static void ReplayCampfireSpicePools(bool chinese, GameObjectBlueprint terrain, string directory)
    {
        var chooser = AccessTools.DeclaredMethod(typeof(HistoricStringExpander), "InternalExpandQuery");
        var fixture = new Harmony("qud.zh.campfire.spice.probe");
        string priorTerrain = terrain.Tags["Terrain"];
        try
        {
            fixture.Patch(chooser, transpiler: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(TraceCampfireSpiceChoices)));
            var terrains = ((JObject)HistoricSpice.root["cooking"]["terrain"]).Properties()
                .Select(item => item.Name).OrderBy(name => name, StringComparer.Ordinal).ToArray();
            Check(terrains.Length > 15, "The original cooking terrain inventory was not loaded.");
            using var output = new StreamWriter(Path.Combine(directory, "harmony-campfire-spice-" + (chinese ? "zh" : "en") + ".jsonl"));
            void Run(string name, int seed, string target = null)
            {
                terrain.Tags["Terrain"] = name;
                Stat.Rnd = new Random(seed);
                Stat.Rand = new Random(seed + 1000);
                Stat.Rnd4 = new Random(seed + 2000);
                campfireSpicePicks.Clear();
                campfireDraws.Clear();
                campfireDestroyed = 0;
                string display = Campfire.DescribeMeal(Array.Empty<GameObject>());
                Check(campfireDraws.SequenceEqual(new[] { "creature", "Book", "Gas", "Tonic" }) && campfireDestroyed == 4,
                    "A native meal probe changed its original dynamic ingredient origins or cleanup.");
                if (target != null)
                    Check(campfireSpicePicks.Any(pick => pick.Path == "spice." + target
                        || pick.Path == "spice.nativeTemplateReview." + target), "Directed ingredient was not reached: " + target);
                output.WriteLine(JsonConvert.SerializeObject(new
                {
                    terrain = name,
                    seed,
                    target,
                    world = Stat.Rnd.Next(),
                    choice = Stat.Rand.Next(),
                    history = Stat.Rnd4.Next(),
                    display,
                    picks = campfireSpicePicks.Select(pick => new { path = pick.Path, raw = pick.Raw }),
                }));
            }
            foreach (string name in terrains)
                for (int seed = 0; seed < 128; seed++)
                    Run(name, seed);
            int directedSeed = 128;
            void Cover(string name, string leaf, params (string Pool, int Index)[] choices)
            {
                var values = (JArray)HistoricSpice.root.SelectToken(leaf, errorWhenNoMatch: true);
                for (int index = 0; index < values.Count; index++)
                {
                    campfireDirectedDraws = choices.ToDictionary(choice => choice.Pool, choice => choice.Index);
                    campfireDirectedDraws.Add(leaf, index);
                    Run(name, directedSeed++, leaf + "[" + index + "]");
                }
            }
            foreach (var (index, leaf) in new[] {
                (3, "anatomicalLocation"), (14, "commonPhrases.stamped"), (18, "commonPhrases.despicable"),
                (19, "commonPhrases.kind"), (20, "commonPhrases.artful"), (22, "commonPhrases.embraced"),
                (28, "history.gospels.EarlySultanate.adjective"),
            })
                Cover("BaroqueRuins", leaf, ("cooking.ingredient", 1), ("adjectives", index));
            Cover("BaroqueRuins", "cooking.terrain.BaroqueRuins.someIngredients", ("cooking.ingredient", 0));
            Cover("NorthSheva", "commonPhrases.ship", ("cooking.ingredient", 0), ("cooking.terrain.NorthSheva.someIngredients", 3),
                ("history.gospels.EarlySultanate.vehicle", 2));
            const string Brightsheol = "cooking.terrain.Brightsheol.someIngredients";
            foreach (var (index, leaf) in new[] {
                (2, "commonPhrases.hearth"), (4, "commonPhrases.shire"), (6, "instancesOf.tinyBodyPart"),
                (12, "commonPhrases.farm"), (13, "commonPhrases.kin"), (15, "commonPhrases.mug"),
            })
                Cover("Brightsheol", leaf, ("cooking.ingredient", 0), (Brightsheol, 3), ("objectNouns", index));
            var itemTypes = ((JObject)HistoricSpice.root["itemTypes"]).Properties().Select(item => item.Name).ToArray();
            for (int i = 0; i < itemTypes.Length; i++)
                Cover("Brightsheol", "itemTypes." + itemTypes[i], ("cooking.ingredient", 0), (Brightsheol, 3),
                    ("objectNouns", 1), ("itemTypes", i));
            Console.WriteLine("Campfire directed draws: " + (directedSeed - 128) + " original nested options reached in the meal description.");
        }
        finally
        {
            terrain.Tags["Terrain"] = priorTerrain;
            campfireDirectedDraws = null;
            fixture.UnpatchAll(fixture.Id);
            campfireSpicePicks.Clear();
        }
        Console.WriteLine("Campfire spice pool audit: native meal descriptions captured their original terrain, weighted picks and random streams.");
    }

    private static bool SkipExpectedMealError(string Context)
        => Context != "MealIngredient [unknown]" && Context != "Error generating meal description"
            && !Context.StartsWith("HistoricVariables [Terrain: CampfireTerrainFixture,", StringComparison.Ordinal);

    private sealed class PresetMealEffectsProbe : CookingRecipe
    {
        public GameObject AppliedTo;
        public string BeforeEffects;
        public bool Plant;
        public bool Ingredients = true;
        public int IngredientsUsed;

        public override bool HasPlants() => Plant;
        public override bool CheckIngredients(bool displayMessage = false) => Ingredients;
        public override bool UseIngredients(List<GameObject> used)
        {
            IngredientsUsed++;
            return Ingredients;
        }

        public override bool ApplyEffectsTo(GameObject target, bool showMessage = true)
        {
            AppliedTo = target;
            BeforeEffects = lastPopup;
            return true;
        }
    }

    private sealed class CampfireCookingFixture
    {
        public GameObject Player;
        public bool HasSkill;
        public int IllDuration;
        public int TutorialTriggers;
        public readonly Queue<int> Selections = new();
        public readonly List<(string Title, string Intro, string[] Options)> Menus = new();
    }

    private static CampfireCookingFixture cookingFixture;

    private static bool FixtureCookingSkill(GameObject __instance, string Name, ref bool __result)
    {
        if (__instance != cookingFixture.Player || Name != "CookingAndGathering")
            return true;
        __result = cookingFixture.HasSkill;
        return false;
    }

    private static bool FixtureEmptyCookingInventory(ref List<GameObject> __result)
    {
        __result = new List<GameObject>();
        return false;
    }

    private static bool FixtureRecipeChoice(string Title, string Intro, IReadOnlyList<string> Options, ref int __result)
    {
        cookingFixture.Menus.Add((Title, Intro, Options.ToArray()));
        Check(cookingFixture.Selections.Count > 0, "The stock cook opened an unexpected menu: " + Title);
        __result = cookingFixture.Selections.Dequeue();
        return false;
    }

    private static bool FixtureCookingIllness(GameObject __instance, Effect E, ref bool __result)
    {
        if (__instance != cookingFixture.Player || E is not Ill)
            return true;
        cookingFixture.IllDuration = E.Duration;
        __result = true;
        return false;
    }

    private static bool FixtureRandomCookingTutorial(string trigger)
    {
        Check(trigger == "AteRandom", "The stock campfire raised an unexpected tutorial: " + trigger);
        cookingFixture.TutorialTriggers++;
        return false;
    }

    private static void VerifyCampfireCooking(bool chinese, GameObject player, GameObject fire)
    {
        var recipe = new PresetMealEffectsProbe();
        var campfire = new Campfire { ParentObject = fire };
        AccessTools.Field(typeof(Campfire), "_presetMeals").SetValue(campfire, new List<CookingRecipe> { recipe });
        var stomach = new Stomach { ParentObject = player, HungerLevel = 1, CookCount = 3 };
        player.AddPart(stomach, DoRegistration: false);
        var fixture = new Harmony("qud.zh.probe.campfire-cooking");
        var priorRecipes = JournalAPI.RecipeNotes;
        cookingFixture = new CampfireCookingFixture { Player = player };
        void Prefix(MethodBase method, string probe) => fixture.Patch(method,
            prefix: new HarmonyMethod(typeof(QuestPreviewProbe), probe) { priority = Priority.First });
        try
        {
            Prefix(AccessTools.Method(typeof(SoundManager), nameof(SoundManager.PlayUISound)), nameof(SkipConsumedUi));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.HasSkill)), nameof(FixtureCookingSkill));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.ApplyEffect), new[] { typeof(Effect), typeof(GameObject) }), nameof(FixtureCookingIllness));
            Prefix(AccessTools.Method(typeof(Campfire), nameof(Campfire.GetValidCookingIngredients), Type.EmptyTypes), nameof(FixtureEmptyCookingInventory));
            Prefix(AccessTools.Method(typeof(Popup), nameof(Popup.PickOption)), nameof(FixtureRecipeChoice));
            Prefix(AccessTools.Method(typeof(TutorialManager), nameof(TutorialManager.OnTrigger)), nameof(FixtureRandomCookingTutorial));
            lastPopup = null;
            string expected = chinese ? "你把这顿饭吃完了。" : "You eat the meal.";
            const string satiated = "You aren't hungry. Instead, you relax by the warmth of the fire.";
            const string noSkill = "You don't have the Cooking and Gathering skill.";
            string rest = chinese ? "你还不饿，便在火堆旁歇息取暖。" : satiated;
            string unskilled = chinese ? "你没有烹饪与采集技能。" : noSkill;
            bool Notice(string text) => lastPopup == text && lastPopupLogged;
            Check(campfire.CookPresetMeal(0) && lastPopup == expected && lastPopupLogged
                && recipe.AppliedTo == player && recipe.BeforeEffects == expected
                && stomach.HungerLevel == 0 && stomach.CookCount == 4,
                "Native preset cooking lost its completion text, logged popup or state changes: " + lastPopup);
            lastPopup = null;
            recipe.AppliedTo = null;
            Check(!campfire.CookPresetMeal(0) && Notice(rest) && recipe.AppliedTo == null && stomach.CookCount == 4,
                "A satiated cook entered the stock eating branch or did not load its existing translation: " + lastPopup);

            var carnivore = new Carnivorous();
            player.AddPart(carnivore, DoRegistration: false);
            try
            {
                recipe.Plant = true;
                stomach.HungerLevel = 1;
                int seed = Enumerable.Range(0, 100).First(candidate => new Random(candidate).Next(1, 101) <= 50);
                Stat.Rnd = new Random(seed);
                Check(campfire.CookPresetMeal(0) && Notice(chinese ? "呃，你觉得有点恶心。" : "Ugh, you feel sick.")
                    && cookingFixture.IllDuration == 100 && recipe.AppliedTo == null
                    && stomach.HungerLevel == 1 && stomach.CookCount == 5,
                    "A carnivore's plant meal changed its rejection text, duration or hunger: " + lastPopup);
            }
            finally
            {
                player.RemovePart(carnivore);
                recipe.Plant = false;
            }

            stomach.HungerLevel = 0;
            Check(!campfire.CookFromIngredients(random: true) && Notice(rest) && stomach.CookCount == 5,
                "The satiated ingredient cook lost its original native popup: " + lastPopup);
            Check(!campfire.CookFromRecipe() && Notice(unskilled), "The recipe skill guard lost its native popup: " + lastPopup);
            stomach.HungerLevel = 1;
            Check(!campfire.CookFromIngredients(random: false) && Notice(unskilled) && stomach.CookCount == 5,
                "The ingredient cook without a skill lost its native popup: " + lastPopup);
            stomach.HungerLevel = 0;
            stomach.CookCount = 1;
            Check(campfire.CookFromIngredients(random: true) && Notice(expected) && stomach.CookCount == 2
                && stomach.HungerLevel == 0 && cookingFixture.TutorialTriggers == 1,
                "The original random ingredient cook did not show its completion or changed its state: " + lastPopup);

            cookingFixture.HasSkill = true;
            stomach.CookCount = 5;
            Check(!campfire.CookFromRecipe() && Notice(rest), "The satiated recipe cook lost its native popup: " + lastPopup);
            stomach.HungerLevel = 1;
            JournalAPI.RecipeNotes = new List<JournalRecipeNote>();
            Check(!campfire.CookFromRecipe() && Notice(chinese ? "你还没学会任何食谱。" : "You don't know any recipes."),
                "The empty recipe cookbook lost its native popup: " + lastPopup);

            recipe.DisplayName = recipe.OriginalName = chinese ? "试制餐" : "Fixture meal";
            recipe.Components = new List<ICookingRecipeComponent>();
            recipe.Effects = new List<ICookingRecipeResult>();
            JournalAPI.RecipeNotes.Add(new JournalRecipeNote { Recipe = recipe, Revealed = true });
            for (int missing = 1; missing <= 2; missing++)
            {
                var hidden = new PresetMealEffectsProbe { DisplayName = "Missing " + missing, OriginalName = "Missing " + missing,
                    Ingredients = false, Components = new List<ICookingRecipeComponent>(), Effects = new List<ICookingRecipeResult>() };
                JournalAPI.RecipeNotes.Add(new JournalRecipeNote { Recipe = hidden, Revealed = true });
                cookingFixture.Menus.Clear();
                cookingFixture.Selections.Enqueue(1);
                cookingFixture.Selections.Enqueue(-1);
                Check(!campfire.CookFromRecipe() && cookingFixture.Selections.Count == 0 && cookingFixture.Menus.Count == 2,
                    "The recipe list did not show and reopen the filtered entries.");
                var first = cookingFixture.Menus[0];
                var second = cookingFixture.Menus[1];
                Check(first.Title == (chinese ? "选择一份食谱" : "Choose a recipe")
                    && first.Intro == (chinese ? $"{{{{K|< 已隐藏 {missing} 份缺少食材的食谱 >}}}}" : $"{{{{K|< {missing} hidden for missing ingredients >}}}}")
                    && first.Options.Length == 2 && first.Options[1] == (chinese ? $"显示因缺少食材而隐藏的 {missing} 份食谱"
                        : $"Show {missing} hidden recipes missing ingredients") && second.Options.Length == missing + 1 && second.Intro == "",
                    "The stock recipe picker lost its missing count, hint color or reveal order: " + first.Intro + " / " + first.Options.Last());
            }

            JournalAPI.RecipeNotes.RemoveRange(1, 2);
            stomach.HungerLevel = 0;
            stomach.CookCount = 1;
            cookingFixture.Menus.Clear();
            cookingFixture.Selections.Enqueue(0);
            cookingFixture.Selections.Enqueue(0);
            Check(campfire.CookFromRecipe() && Notice(expected) && recipe.NumTimesCooked == 1 && recipe.IngredientsUsed == 1
                && recipe.AppliedTo == player && recipe.BeforeEffects == expected && stomach.CookCount == 2 && stomach.HungerLevel == 0
                && cookingFixture.Menus.Count == 2 && cookingFixture.Menus[1].Options[0] == (chinese ? "烹饪" : "Cook"),
                "The chosen recipe changed its action, consumption, completion or order: " + lastPopup);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            JournalAPI.RecipeNotes = priorRecipes;
            cookingFixture = null;
            player.RemovePart(stomach);
        }
        Console.WriteLine("Campfire cooking routes: original preset, ingredient and recipe guards, missing counts, meal completion and application order.");
    }

    [HarmonyPatch(typeof(ZoneManager), nameof(ZoneManager.GetObjectTypeForZone), new[] { typeof(string) })]
    private static class CampfireTerrainProbe
    {
        private static bool Prefix(ref string __result)
        {
            if (campfireObjects == null)
                return true;
            __result = "CampfireTerrainFixture";
            return false;
        }
    }

    [HarmonyPatch(typeof(PopulationManager), nameof(PopulationManager.RollOneFrom))]
    private static class CampfirePopulationProbe
    {
        private static bool Prefix(string PopulationName, ref PopulationResult __result)
        {
            if (campfireObjects == null || PopulationName != "CampfirePopulationFixture")
                return true;
            campfireDraws.Add("creature");
            __result = new PopulationResult("CampfireCreatureFixture");
            return false;
        }
    }

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.Create), new[] { typeof(string) })]
    private static class CampfireCreatureProbe
    {
        private static bool Prefix(string Blueprint, ref GameObject __result)
        {
            if (Blueprint != "CampfireCreatureFixture" || campfireObjects == null)
                return true;
            __result = campfireObjects["Creature"];
            return false;
        }
    }

    [HarmonyPatch(typeof(EncountersAPI), nameof(EncountersAPI.CreateARandomDescendantOf))]
    private static class CampfireDescendantProbe
    {
        private static bool Prefix(string Parent, ref GameObject __result)
        {
            if (campfireObjects == null || !campfireObjects.TryGetValue(Parent, out var fixture))
                return true;
            campfireDraws.Add(Parent);
            __result = fixture;
            return false;
        }
    }

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.Destroy))]
    private static class CampfireDestroyProbe
    {
        private static bool Prefix(GameObject __instance, ref bool __result)
        {
            if (campfireObjects == null || !campfireObjects.ContainsValue(__instance))
                return true;
            campfireDestroyed++;
            __result = true;
            return false;
        }
    }

    private static void VerifyCampfireIngredients(bool chinese, string gameData, string workshop, string cookbookTitle,
        string auditDirectory, string baseStrings)
    {
        const string context = "Campfire RollIngredients random ingredient";
        const string key = "=spice:cooking.ingredient.!random=";
        var patch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.CampfireIngredientPatch");
        if (patch == null)
            return;
        var roll = AccessTools.Method(typeof(Campfire), nameof(Campfire.RollIngredients));
        var active = PatchProcessor.GetCurrentInstructions(roll);
        foreach (string name in new[] { "Owner", "Part" })
            Check(active.Count(instruction => instruction.Calls(AccessTools.Method(patch, name))) == 1,
                "Campfire did not use the original " + name + " binding.");

        var oldCore = XRLCore.Core;
        var oldWorld = Stat.Rnd;
        var oldChoice = Stat.Rand;
        var oldHistory = Stat.Rnd4;
        var oldGenders = Gender.Genders;
        var factoryField = AccessTools.Field(typeof(GameObjectFactory), "_Factory");
        var oldFactory = factoryField.GetValue(null);
        var variableField = AccessTools.Field(typeof(HistoricStringExpander), "VariableCache");
        var oldVariables = variableField.GetValue(null);
        var contextMap = (StringMap<string>)AccessTools.Method(typeof(StringsLoader), "ContextStrings")
            .Invoke(null, new object[] { context });
        contextMap.TryGetValue(key, out string previousTemplate);

        GameObject Named(string id, string name)
        {
            var fixture = new GameObject { Render = new Render { DisplayName = name } };
            GC.SuppressFinalize(fixture);
            var blueprint = new GameObjectBlueprint { Name = id };
            AccessTools.Field(typeof(GameObjectBlueprint), "_Proper").SetValue(blueprint, false);
            fixture.SetBlueprint(blueprint);
            return fixture;
        }

        string NameFrom(string file, string id)
        {
            string folder = chinese ? workshop : Path.Combine(gameData, "ObjectBlueprints");
            using var reader = XmlReader.Create(Path.Combine(folder, file), new XmlReaderSettings { CheckCharacters = false });
            return (string)XElement.Load(reader).Elements("object").Single(node => (string)node.Attribute("Name") == id)
                .Elements("part").Single(node => (string)node.Attribute("Name") == "Render").Attribute("DisplayName");
        }

        var owner = Named("CampfireCreatureFixture", chinese ? "盐地蜥" : "salt lizard");
        var body = new Body { ParentObject = owner };
        var parts = new[] { "left hand", "right hand" }.Select(name => new BodyPart
        {
            Name = name, Type = "Hand", ParentBody = body, Appendage = true, IgnorePosition = true,
        }).ToList();
        body._Body = new BodyPart { Name = "body", Parts = parts, ParentBody = body };
        owner.Body = body;
        var player = Named("CampfirePlayerFixture", "traveler");
        player.Physics = new Physics { ParentObject = player, _CurrentCell = new Cell(new Zone(2, 2)) };
        var book = Named("Corpus", NameFrom("Items.xml", "Corpus"));
        var gas = Named("PoisonGas", NameFrom("PhysicalPhenomena.xml", "PoisonGas"));
        var tonic = Named("SalveTonic", NameFrom("Items.xml", "SalveTonic"));
        campfireObjects = new Dictionary<string, GameObject> { ["Creature"] = owner, ["Book"] = book,
            ["Gas"] = gas, ["Tonic"] = tonic };

        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.Player = new GamePlayer { _Body = player };
        var factory = new GameObjectFactory();
        factory.Blueprints.Add("CampfireTerrainFixture", new GameObjectBlueprint
        {
            Name = "CampfireTerrainFixture",
            Tags = new Dictionary<string, string> { ["LairOwnerTable"] = "CampfirePopulationFixture", ["Terrain"] = "Hills" },
        });
        XRLCore.Core = core;
        Gender.Genders = new StringMap<Gender> { ["neuter"] = new Gender("neuter") };
        factoryField.SetValue(null, factory);
        var bindings = new Dictionary<string, string>();
        variableField.SetValue(null, bindings);

        (string[] Lines, int World, int Choice, int History) Run(int seed, GameObject supplied = null)
        {
            campfireDraws.Clear();
            campfireDestroyed = 0;
            Stat.Rnd = new Random(seed);
            Stat.Rand = new Random(seed + 1000);
            Stat.Rnd4 = new Random(seed + 2000);
            string[] lines = Campfire.RollIngredients(12, supplied == null ? null : new[] { supplied }, new Random(seed + 1));
            Check(campfireDraws.SequenceEqual(new[] { "creature", "Book", "Gas", "Tonic" })
                && campfireDestroyed == 4 && lines.Length == 12, "Stock ingredient selection order or cleanup changed.");
            Check(bindings["creaturePossessive"] == (chinese ? "盐地蜥的" : "salt lizard's")
                && (chinese ? bindings["creatureBodyPart"].Contains("左手") || bindings["creatureBodyPart"].Contains("右手")
                    : bindings["creatureBodyPart"].Contains("left hand") || bindings["creatureBodyPart"].Contains("right hand")),
                "Wrong body or owner binding: " + bindings["creaturePossessive"] + " " + bindings["creatureBodyPart"]);
            Check(bindings["bookName"] == "{{|" + book.DisplayNameOnlyStripped + "}}"
                && bindings["gasName"] == "{{|" + gas.DisplayNameOnlyStripped + "}}"
                && bindings["tonicName"] == "{{|" + tonic.DisplayNameOnlyDirect + "}}",
                "An original display name or literal markup changed.");
            return (lines, Stat.Rnd.Next(), Stat.Rand.Next(), Stat.Rnd4.Next());
        }

        try
        {
            var seen = new HashSet<string>();
            string[] displayKeys = { "creaturePossessive", "creatureBodyPart", "bookName", "gasName", "tonicName" };
            for (int seed = 0; seed < 192; seed++)
            {
                var localized = Run(seed);
                foreach (string label in displayKeys)
                    if (localized.Lines.Any(text => text.Contains(bindings[label])))
                        seen.Add(label);
                if (chinese)
                {
                    var localizedNames = displayKeys.ToDictionary(label => label, label => bindings[label]);
                    contextMap[key] = key;
                    var stock = Run(seed);
                    contextMap[key] = previousTemplate;
                    Check(localized.World == stock.World && localized.Choice == stock.Choice && localized.History == stock.History,
                        "Translated ingredient pools changed a stock random stream at seed " + seed);
                    Check(localized.Lines.Zip(stock.Lines, (display, original) => displayKeys.All(label =>
                        display.Contains(localizedNames[label]) == original.Contains(bindings[label]))).All(match => match),
                        "Translated ingredient pools chose a different dynamic ingredient at seed " + seed);
                }
            }
            Check(seen.Count == displayKeys.Length, "The stock meal renders missed a name: " + string.Join(",", displayKeys.Except(seen)));
            var explicitIngredient = Run(19, tonic).Lines[0];
            Check(ColorUtility.StripFormatting(explicitIngredient).Contains(ColorUtility.StripFormatting(tonic.DisplayNameOnlyDirect)),
                "The original explicit ingredient was lost: " + explicitIngredient);
            string meal = Campfire.DescribeMeal(Array.Empty<GameObject>());
            Check(chinese ? meal.EndsWith(StatusMark) && HasChinese(meal) : !meal.Contains(StatusMark),
                "The original meal description did not render: " + meal);
            if (AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.CampfireMealDisplayPatch") != null)
            {
                var cook = AccessTools.Method(typeof(Campfire), nameof(Campfire.CookFromIngredients));
                var describe = AccessTools.Method(typeof(Campfire), nameof(Campfire.DescribeMeal));
                var show = AccessTools.Method(typeof(Popup), nameof(Popup.Show));
                var sites = PatchProcessor.GetCurrentInstructions(cook);
                Check(sites.Select((op, i) => (op, i)).Count(site => site.op.Calls(describe)
                    && sites.Skip(site.i + 1).Take(9).Any(op => op.Calls(show))) == 3,
                    "One of the three stock cooking branches stopped displaying the common meal description.");
                var errorHooks = new Harmony("qudzh.verify.campfire.invalid");
                try
                {
                    errorHooks.Patch(AccessTools.Method(typeof(MetricsManager), nameof(MetricsManager.LogException)),
                        prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), nameof(SkipExpectedMealError))));
                    var mod = Blank<ModInfo>();
                    mod.ID = "hallelujahjeff_qud_zh_harmony_preview";
                    WithProbeStringLayer(chinese, () => new[] { baseStrings }, () =>
                    {
                        campfireDraws.Clear();
                        campfireDestroyed = 0;
                        campfireObjects["Gas"] = null;
                        try
                        {
                            string[] fallback = Campfire.RollIngredients(3);
                            Check(fallback.SequenceEqual(new[] { chinese ? "一撮盐" : "a pinch of salt" })
                                && campfireDraws.SequenceEqual(new[] { "creature", "Book", "Gas" }) && campfireDestroyed == 2,
                                "The native ingredient lookup failure did not preserve its fallback or cleanup.");
                        }
                        finally
                        {
                            campfireObjects["Gas"] = gas;
                        }
                    }, mod);
                    System.Console.WriteLine("Campfire stock salt fallback: original failed ingredient selection, cleanup, and bilingual text.");
                    var invalid = new GameObject[] { null };
                    string ingredient = Campfire.RollIngredients(1, invalid)[0];
                    Check(ingredient == (chinese ? "一份无法辨认的食材" + StatusMark : "{invalid ingredient: unknown}"),
                        "The original invalid ingredient branch lost its fallback: " + ingredient);
                    string description = Campfire.DescribeMeal(invalid);
                    Check(description.Contains(chinese ? "一份无法辨认的食材" : "{invalid ingredient: unknown}")
                        && (chinese ? description.EndsWith(StatusMark) && description.IndexOf(StatusMark, StringComparison.Ordinal)
                            == description.Length - StatusMark.Length : !description.Contains(StatusMark)),
                        "The meal description leaked an inner marker or lost the ingredient: " + description);
                    var oldCell = player.Physics._CurrentCell;
                    try
                    {
                        player.Physics._CurrentCell = null;
                        string failure = Campfire.DescribeMeal(null);
                        Check(failure == (chinese ? "这道菜的食材难以辨认（未知）。" + StatusMark : "{invalid meal: unknown}"),
                            "The original failure to describe a meal lost its fallback: " + failure);
                    }
                    finally
                    {
                        player.Physics._CurrentCell = oldCell;
                    }
                }
                finally
                {
                    errorHooks.UnpatchAll(errorHooks.Id);
                }
                System.Console.WriteLine("Cooking meal fallback: three stock popup routes, invalid ingredient, invalid meal, and English fallback verified.");
            }
            if (cookbookTitle != null)
            {
                book.Render.DisplayName = cookbookTitle;
                string name = cookbookTitle.Replace(StatusMark, "");
                var served = Enumerable.Range(0, 192).SelectMany(seed => Run(seed).Lines)
                    .FirstOrDefault(line => line.Contains(name) && line.Contains("撕下来的一页纸"));
                Check(served != null && !served.Contains(StatusMark),
                    "The stock ingredient route lost the generated cookbook title or repeated its marker: "
                    + cookbookTitle + " / " + bindings["bookName"] + " / " + served);
            }
            ReplayCampfireSpicePools(chinese, factory.Blueprints["CampfireTerrainFixture"], auditDirectory);
            var cookingMod = Blank<ModInfo>();
            cookingMod.ID = "hallelujahjeff_qud_zh_harmony_preview";
            WithProbeStringLayer(chinese, () => new[] { baseStrings },
                () => VerifyCampfireCooking(chinese, player, Named("CampfireCompletionFixture", "fixture campfire")), cookingMod);
            // Native finalizers inspect the player while the headless harness swaps games.
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }
        finally
        {
            if (previousTemplate == null)
                contextMap.Remove(key);
            else
                contextMap[key] = previousTemplate;
            variableField.SetValue(null, oldVariables);
            factoryField.SetValue(null, oldFactory);
            XRLCore.Core = oldCore;
            Stat.Rnd = oldWorld;
            Stat.Rand = oldChoice;
            Stat.Rnd4 = oldHistory;
            Gender.Genders = oldGenders;
            campfireObjects = null;
        }
        System.Console.WriteLine("Campfire ingredients: 192 seeds, five names, original draw order, cleanup, and three random streams.");
    }
}
