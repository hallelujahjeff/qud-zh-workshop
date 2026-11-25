using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using ConsoleLib.Console;
using HarmonyLib;
using HistoryKit;
using Qud.API;
using XRL;
using XRL.Collections;
using XRL.Core;
using XRL.Language;
using XRL.Rules;
using XRL.UI;
using XRL.World;
using XRL.World.Anatomy;
using XRL.World.Parts;

internal static partial class QuestPreviewProbe
{
    private static Dictionary<string, GameObject> campfireObjects;
    private static readonly List<string> campfireDraws = new List<string>();
    private static int campfireDestroyed;

    private static bool SkipExpectedMealError(string Context)
        => Context != "MealIngredient [unknown]" && Context != "Error generating meal description";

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

    private static void VerifyCampfireIngredients(bool chinese, string gameData, string workshop, string cookbookTitle)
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
                    .FirstOrDefault(line => line.Contains(name));
                Check(served != null && !served.Contains(StatusMark),
                    "The stock ingredient route lost the generated cookbook title or repeated its marker.");
            }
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
