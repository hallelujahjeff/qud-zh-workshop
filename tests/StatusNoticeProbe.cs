using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using ConsoleLib.Console;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using Qud.API;
using XRL;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Core;
using XRL.Language;
using XRL.Liquids;
using XRL.Liquids.Parts;
using XRL.UI;
using XRL.World;
using XRL.World.Anatomy;
using XRL.World.Capabilities;
using XRL.World.Effects;
using XRL.World.Parts;
using XRL.World.Parts.Mutation;
using XRL.World.Text;
using Stat = XRL.Rules.Stat;
using Stats = XRL.Rules.Stats;

internal static partial class QuestPreviewProbe
{
    private const string StatusMark = "〔第2轮〕";

    private static void VerifyStatusNotices(bool chinese, string workshop, string catalog, string stock)
    {
        if (AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.StatusNoticeReplacers") == null)
            return;

        var oldCore = XRLCore.Core;
        var oldGenders = Gender.Genders;
        var oldPronouns = PronounSet.DefaultPlayer;
        var actor = Blank<GameObject>();
        var other = Blank<GameObject>();
        foreach (GameObject subject in new[] { actor, other })
        {
            GC.SuppressFinalize(subject);
            subject.SetBlueprint(new GameObjectBlueprint { Name = "Status notice fixture" });
            subject.PartsList = new PartRack(4);
            subject.IntProperty = new Dictionary<string, int>();
            subject.Property = new Dictionary<string, string>();
            subject.GenderName = "neuter";
        }
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.Player = new GamePlayer { _Body = actor };
        core.Game.Turns = 42;
        var avoid = typeof(XRLCore).GetField("PlayerAvoid");
        avoid.SetValue(core, Activator.CreateInstance(avoid.FieldType));
        XRLCore.Core = core;
        Gender.Genders = new StringMap<Gender> { ["neuter"] = new Gender("neuter"),
            ["equipment-plural"] = new Gender("equipment-plural", _Plural: true, _Subjective: "they") };
        PronounSet.DefaultPlayer = new PronounSet(_Subjective: "you", _Objective: "you", _PossessiveAdjective: "your");
        try
        {
            VerifyFoodAndSetup(chinese, catalog, core);
            VerifyTonicUse(chinese);
            VerifyTonicTargeting(chinese, core);
            VerifyAutoexploreReasons(chinese, core);
            WithWorkshopStatusStrings(chinese, workshop, () =>
            {
                VerifyHostileSpotNotices(chinese, actor, other, core);
                VerifyCombatDisplayParts(chinese, actor);
                VerifyTwoHeadedReasons(chinese, actor, other);
                VerifyCombatNotices(chinese, core, stock, workshop);
                VerifyIdentificationPopups(chinese, core.Game);
                VerifyMeleeNotices(chinese, core);
                VerifyMeleeGuards(chinese, core);
                VerifyStatusFeedback(chinese, core);
                VerifyAmmoText(chinese);
                VerifyExpandedDirections(chinese);
                VerifyRepairDisplays(chinese, core, stock, workshop);
                VerifyLiquidNotices(chinese, core, stock, workshop);
                VerifyRewardAndSpeech(chinese, actor, other, workshop, catalog);
                VerifyVillageDiscovery(chinese, core.Game, actor, other);
                VerifyVillageSpeech(chinese, catalog);
                VerifyVillageBooksAndInscriptions(chinese, core.Game);
                VerifyEskhindSonnet(chinese, core.Game, catalog);
                VerifyEndingDisplays(chinese, core, catalog);
                VerifyAscensionDisplays(chinese, core);
                VerifyCreatureNotices(chinese, core, actor, other, workshop);
                VerifyRemainingNotices(chinese, core, actor, other);
                VerifyGeneratedObjectDisplays(chinese, actor, stock, workshop);
                VerifyProjectionAndInvalidObjects(chinese);
                VerifyCherubAndMechanicalDisplay(chinese);
                VerifyStrideMasonDisplay(chinese);
                VerifyLiquidSurfaceAdjectives(chinese);
                VerifySludgeCatalysisDisplay(chinese);
                VerifyEquipmentNameSuffixes(chinese);
                VerifyInteractionGuards(chinese, actor);
                VerifyItemRules(chinese, actor, other);
                VerifyFieldAndDeployment(chinese, actor);
                VerifyRecoilers(chinese, core, catalog);
                VerifyConsumedDeaths(chinese, core);
                VerifyLiquidDeathDisplays(chinese, core);
                VerifyDamageDeaths(chinese, core, stock, catalog);
                VerifySpecialDeaths(chinese, core, catalog);
                VerifyReviewedDescriptions(chinese, catalog, stock);
                VerifyEquipmentDisplayRoutes(chinese, core.Game);
            });
        }
        finally
        {
            XRLCore.Core = oldCore;
            Gender.Genders = oldGenders;
            PronounSet.DefaultPlayer = oldPronouns;
        }
        System.Console.WriteLine("Status notices: 3 stock autoexplore exits, 17 effect states and original visibility rules verified.");
    }

    private static readonly List<string> foodFlow = new();

    private static void VerifyIdentificationPopups(bool chinese, XRLGame game)
    {
        const string blueprint = "Artifact identification fixture";
        string name = chinese ? "{{C|光束枪}}" : "{{C|ray gun}}";
        string disguise = chinese ? "{{Y|奇异器物}}" : "{{Y|strange artifact}}";
        var item = CookbookObject(blueprint, name);
        var viewer = CookbookObject("Identification observer", chinese ? "旅人" : "traveler");
        var sample = CookbookObject("Unidentified artifact sample", disguise);
        foreach (var obj in new[] { item, viewer, sample })
        {
            obj.GenderName = "neuter";
            obj.Physics = new Physics { ParentObject = obj };
        }
        var examine = new Examiner { ParentObject = item, Complexity = 4, EpistemicStatus = 0, KeepTile = true,
            Unknown = "FixtureUnknownArtifact", Alternate = "FixtureUnknownArtifact" };
        var samples = AccessTools.DeclaredField(typeof(Examiner), "RandomSamples");
        object previousSamples = samples.GetValue(null);
        var previousKnowledge = Examiner.UnderstandingTable;
        var previousSeen = game.BlueprintsSeen;
        var process = AccessTools.DeclaredMethod(typeof(IExamineEvent), "ProcessIdentify");
        var fixture = new Harmony("hallelujahjeff.qud.zh.identification.fixture");
        try
        {
            fixture.Patch(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.IsVisible), Type.EmptyTypes),
                prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(FixtureArcVisibility))));
            game.BlueprintsSeen = new HashSet<string>();
            Examiner.ResetGlobals();
            samples.SetValue(null, new Dictionary<string, GameObject> { [blueprint] = sample });
            item.AddPart(examine, DoRegistration: false);
            item.RegisterEvent(examine, PooledEvent<GetDisplayNameEvent>.ID);
            var live = new ExamineFailureEvent { Actor = viewer, Item = item, Identify = true };
            bool Identify(IExamineEvent evt) => (bool)process.Invoke(evt, null);
            lastPopup = null;
            viewer.Render.Visible = false;
            Check(!Identify(live) && live.Identify && !item.Understood() && lastPopup == null, "An invisible identifier changed item knowledge.");
            viewer.Render.Visible = true;
            string english = chinese ? null : "You realize " + item.does("are", int.MaxValue, null, null, null, AsIfKnown: false, Single: true)
                + " " + item.an(int.MaxValue, null, null, AsIfKnown: true, Single: true) + "!";
            Check(Identify(live) && !live.Identify && item.Understood()
                && lastPopup == (chinese ? "你认出" + disguise + "原来是" + name + "！" + StatusMark : english),
                "The live item lost its color, old and new names, or identification state: " + lastPopup);

            string prior = "the " + disguise;
            string known = "a " + name;
            const string destroyedBlueprint = "Destroyed identification fixture";
            var destroyed = new AfterExamineCriticalFailureEvent {
                Actor = viewer, Item = null, IdentifyIfDestroyed = true, Complexity = 4, TinkeringBlueprint = destroyedBlueprint,
                PriorDesc = prior, KnownDesc = known, PriorPastVerbToBe = " was",
            };
            lastPopup = null;
            Check(Identify(destroyed) && !destroyed.IdentifyIfDestroyed && game.BlueprintsSeen.Contains(destroyedBlueprint)
                && lastPopup == (chinese ? "你认出刚才的" + disguise + "原来是" + name + "！" + StatusMark
                    : "You realize " + prior + " was " + known + "!"),
                "The destroyed item lost its names, blueprint discovery or English fallback: " + lastPopup);
            lastPopup = null;
            Check(!Identify(destroyed) && lastPopup == null, "The destroyed description was shown twice.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            game.BlueprintsSeen = previousSeen;
            Examiner.UnderstandingTable = previousKnowledge;
            samples.SetValue(null, previousSamples);
        }
        System.Console.WriteLine("Identification: live and destroyed items, both names and colors, visibility, and original knowledge flags.");
    }
    private static string foodFailure;

    private static bool FoodFailure(string msg, ref bool __result)
    {
        foodFailure = msg;
        __result = false;
        return false;
    }

    private static void FoodAfterConsume(bool Eat)
    {
        Check(Eat, "The food handler changed the original consumption type.");
        foodFlow.Add(lastPopup == null ? "after without popup" : "after with popup");
    }

    private static bool FoodEnergy(int Amount, string Type, ref bool __result)
    {
        Check(Amount == 1000 && Type == "Item Eat", "A food action changed the original energy request.");
        foodFlow.Add("energy");
        __result = true;
        return false;
    }

    private static bool FoodDestroy(ref bool __result)
    {
        foodFlow.Add("destroy");
        __result = true;
        return false;
    }

    private static void VerifyFoodAndSetup(bool chinese, string catalog, XRLCore core)
    {
        const string flavorScope = "HallelujahJeff.QudZh.FoodFlavor.";
        var patch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.FoodAndMenuDisplayPatch");
        if (patch == null)
            return;
        var action = AccessTools.DeclaredMethod(typeof(Food), nameof(Food.HandleEvent), new[] { typeof(InventoryActionEvent) });
        var show = AccessTools.DeclaredMethod(typeof(Qud.UI.MainMenu), nameof(Qud.UI.MainMenu.Show));
        void Bound(MethodBase method, string hook) => Check(PatchProcessor.GetCurrentInstructions(method)
            .Count(op => op.Calls(AccessTools.DeclaredMethod(patch, hook))) == 1, "Missing stock food or menu display binding: " + hook);
        foreach (string hook in new[] { "Meal", "RawFlavor", "NoStomach", "NotHungry" })
            Bound(action, hook);
        Bound(show, "VersionLabel");
        string Call(string hook, params object[] args) => (string)AccessTools.DeclaredMethod(patch, hook).Invoke(null, args);
        var rows = XDocument.Load(catalog).Descendants("string").Where(node =>
            ((string)node.Attribute("Context") ?? "").StartsWith(flavorScope, StringComparison.Ordinal)).ToArray();
        Check(rows.Length == 89, "Expected all matching reviewed food flavor rows.");
        GameObject Item(string blueprint, string raw, bool takeable = true)
        {
            var item = new GameObject { Render = new Render { DisplayName = raw }, GenderName = "neuter" };
            item.SetBlueprint(new GameObjectBlueprint { Name = blueprint, Tags = new Dictionary<string, string>() });
            item.SetIntProperty("ProperNoun", 0);
            item.Physics = new Physics { ParentObject = item, Takeable = takeable };
            item.Render.ParentObject = item;
            GC.SuppressFinalize(item);
            return item;
        }
        foreach (var row in rows)
        {
            var item = Item(((string)row.Attribute("Context"))[flavorScope.Length..], "fixture");
            var food = new Food { ParentObject = item };
            string raw = (string)row.Attribute("ID");
            string localized = (string)row.Attribute("Value");
            Check(Call("RawFlavor", raw + "~discarded", food) == (chinese ? localized : raw) + "~discarded"
                && Call("RawFlavor", "Custom text.", food) == "Custom text.", "An audited food flavor bypassed its exact blueprint or variant marker.");
        }

        string build = $"{XRLGame.MarketingVersion} Lang Beta\n{{{{K|build {XRLGame.CoreVersion}}}}}";
        Check(Call("VersionLabel", build) == (chinese ? $"{XRLGame.MarketingVersion} 语言测试版\n{{{{K|构建号 {XRLGame.CoreVersion}}}}}" + StatusMark : build),
            "The main menu changed a stock version number or left a build label untranslated.");
        foreach (var (code, label) in new[] { ("en", "英语"), ("zh", "简体中文"), ("other-fixture", "other-fixture") })
        {
            string display = Strings._T("MainMenu Language", "Language (=currentLanguage=)").SetArgument("currentLanguage", code).ToString();
            Check(display == (chinese ? "语言（" + (code == "zh" && LanguageLoader.Languages.TryGetValue(code, out var language)
                && !string.IsNullOrEmpty(language.DisplayName) ? language.DisplayName : label) + "）" + StatusMark : "Language (" + code + ")"),
                "A native main-menu language code was wrong: " + display);
        }

        const string directions = "Locate =targetLocation.text=, located =direction.expandedDirection= along the =path= that runs through =landmarkLocation.text|initLowerIfArticle=.";
        foreach (var (raw, expected) in new[] { ("road", "道路"), ("river", "河流") })
        {
            string quest = Strings._T("FindASiteDynamicQuestTemplate locate step text", directions)
                .SetArgument("targetLocation", new JournalMapNote { Text = chinese ? "西门" : "West Gate" })
                .SetArgument("landmarkLocation", new JournalMapNote { Text = chinese ? "东塔" : "East Tower" })
                .SetArgument("direction", "north").SetArgument("path", raw).ToString();
            Check(quest.Contains(chinese ? expected : raw) && quest.Contains(chinese ? "西门" : "West Gate")
                && quest.Contains(chinese ? "东塔" : "East Tower") && (!chinese || quest.EndsWith(StatusMark)),
                "A native site objective discarded its route or location: " + quest);
        }

        var actor = Item("Fixture eater", "traveler");
        var previous = core.Game.Player._Body;
        var oldPronouns = PronounSet.DefaultPlayer;
        var fixture = new Harmony("hallelujahjeff.qud.zh.food.fixture");
        void Prefix(MethodInfo method, string hook) => fixture.Patch(method,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), hook)));
        try
        {
            var objectType = typeof(GameObject);
            Prefix(AccessTools.Method(objectType, nameof(GameObject.Fail)), nameof(FoodFailure));
            Prefix(AccessTools.Method(typeof(AfterConsumeEvent), nameof(AfterConsumeEvent.Send)), nameof(FoodAfterConsume));
            Prefix(AccessTools.Method(objectType, nameof(GameObject.UseEnergy),
                new[] { typeof(int), typeof(string), typeof(string), typeof(int?), typeof(bool) }), nameof(FoodEnergy));
            Prefix(AccessTools.Method(objectType, nameof(GameObject.Destroy)), nameof(FoodDestroy));
            core.Game.Player._Body = actor;
            PronounSet.DefaultPlayer = new PronounSet(_Subjective: "you", _Objective: "you", _Reflexive: "yourself");
            var food = new Food { ParentObject = Item("Mopango Corpse", chinese ? "{{Y|兽肉}}" : "{{Y|meat}}"), Satiation = "None" };
            void Eat()
            {
                foodFailure = lastPopup = null;
                foodFlow.Clear();
                var request = new InventoryActionEvent { Actor = actor, Item = food.ParentObject, Command = "Eat" };
                food.HandleEvent(request);
            }
            Eat();
            Check(foodFailure == (chinese ? "你现在无法进食。" + StatusMark : "You are unable to consume food.")
                && foodFlow.Count == 0, "No-stomach food gate changed: " + foodFailure);
            var stomach = new Stomach { ParentObject = actor, Water = 0, HungerLevel = 1 };
            actor.AddPart(stomach, DoRegistration: false);
            food.Gross = true;
            Eat();
            Check(foodFailure == (chinese ? "你还没饿到肯吃这个。" + StatusMark : "You're not hungry enough to bring yourself to eat that.")
                && foodFlow.Count == 0, "Food reluctance changed the condition or pronoun: " + foodFailure);
            food.Gross = false;
            foreach (string flavor in new[] { "", "That hits the spot!~later option", "The meat is mildly gamey." })
            {
                food.Message = flavor;
                Eat();
                Check(foodFailure == null && lastPopup != null && foodFlow.SequenceEqual(new[] { "after with popup", "energy", "destroy" })
                    && lastPopup.Contains(chinese ? "你吃下了{{Y|兽肉}}。" : "You eat ")
                    && lastPopup.Contains(chinese ? "{{R|脱水}}" : "{{R|Dehydrated!}}") && !lastPopup.Contains("later option")
                    && (!chinese || lastPopup.EndsWith(StatusMark))
                    && (flavor.Length == 0 || lastPopup.Contains(chinese ? (flavor.Contains('~') ? "正合胃口！" : "这肉略带野味。")
                        : flavor.Split('~')[0])), "Stock meal output lost a branch, marked food, or ordered effect: " + lastPopup + " / " + string.Join(",", foodFlow));
            }
            core.Game.Player._Body = previous;
            Eat();
            Check(lastPopup == null && foodFlow.SequenceEqual(new[] { "after without popup", "energy", "destroy" }),
                "NPC eating no longer follows the silent path.");
            core.Game.Player._Body = actor;

            var snail = new Food { ParentObject = Item("Enigma Snail Corpse", chinese ? "谜蜗尸体" : "enigma snail corpse"),
                Satiation = "None", Message = "????" };
            lastPopup = null;
            foodFlow.Clear();
            snail.HandleEvent(new InventoryActionEvent { Actor = actor, Item = snail.ParentObject, Command = "Eat" });
            Check(lastPopup != null && (chinese ? lastPopup.Contains("？？？？") && !lastPopup.Contains("????") : lastPopup.Contains("????"))
                && foodFlow.SequenceEqual(new[] { "after with popup", "energy", "destroy" }),
                "The stock enigma snail corpse lost its scoped flavor or original eating order: " + lastPopup);
            System.Console.WriteLine("Enigma snail food flavor: stock corpse and eating order passed.");

            if (chinese)
            {
                const string archived = "You eat =food.exactDefiniteName:single=.\n=message=You are now {{|=stomach.foodStatus=}} and {{|=stomach.waterStatus=}}.";
                string rendered = Strings._T("QudL10n Food Eat Result", archived).SetArgument("food", food.ParentObject)
                    .SetArgument("message", "{{G|正合胃口！}}〔本轮〕.\n").SetArgument("stomach", stomach).ToString();
                Check(rendered.Contains("{{G|正合胃口！}}\n") && rendered.Contains("{{R|脱水}}")
                    && rendered.EndsWith(StatusMark) && !rendered.Contains("reviewZh"),
                    "The archived food template lost its native stomach bindings or markup: " + rendered);
            }

            string Category(GameObject item) => "=item.this.category=".StartReplace().SetArgument("item", item).ToString();
            var objectFixture = Item("Fixture object", "fixture", takeable: false);
            var armor = Item("Fixture shield", "fixture");
            armor.AddPart(new Shield { ParentObject = armor }, DoRegistration: false);
            var implant = Item("Fixture implant", "fixture");
            implant.AddPart(new CyberneticsBaseItem { ParentObject = implant }, DoRegistration: false);
            var many = Item("Fixture plural", "fixture");
            Gender.Genders["food-plural"] = new Gender("food-plural", _Plural: true);
            many.GenderName = "food-plural";
            foreach (var (item, zh, en) in new[] { (objectFixture, "这个物体", "this object"), (armor, "这面盾牌", "this shield"),
                (implant, "这枚植入体", "this implant"), (many, "这些物品", "these items"), (actor, "你", "you") })
                Check(Category(item) == (chinese ? zh : en), "A native category lost its classifier, plurality, or player reference: " + Category(item));
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            core.Game.Player._Body = previous;
            PronounSet.DefaultPlayer = oldPronouns;
            Gender.Genders.Remove("food-plural");
        }
        System.Console.WriteLine("Food and setup: 89 blueprint flavors, three stock meals, two food failures, five category cases, menu language/build labels, and both quest route terms.");
    }

    private static void VerifyCombatNotices(bool chinese, XRLCore core, string stock, string workshop)
    {
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        var damagePatch = AccessTools.TypeByName(ns + "CommonDamageNoticePatch");
        if (damagePatch == null)
            return;
        var trapPatch = AccessTools.TypeByName(ns + "ImpalerStrikeNoticePatch");
        var latchPatch = AccessTools.TypeByName(ns + "LatchEscapeNoticePatch");
        var illPatch = AccessTools.TypeByName(ns + "IllnessNoticePatch");
        void Binding(MethodBase method, Type type, string name, int count)
        {
            var target = AccessTools.Method(type, name);
            Check(PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(target)) == count,
                "Stock combat display did not bind: " + method.DeclaringType + "." + method.Name + " / " + name);
        }
        Binding(AccessTools.Method(typeof(Physics), nameof(Physics.ProcessTakeDamage)), damagePatch, "Present", 3);
        Binding(AccessTools.Method(typeof(Ill), nameof(Ill.Apply)), illPatch, "Present", 1);
        Binding(AccessTools.Method(typeof(Impaler), nameof(Impaler.HandleEvent), new[] { typeof(ObjectEnteredCellEvent) }), trapPatch, "Present", 2);
        foreach (var method in new[] {
            AccessTools.Method(typeof(LatchedOnto), nameof(LatchedOnto.HandleEvent), new[] { typeof(BeginTakeActionEvent) }),
            AccessTools.Method(typeof(LatchedOnto), nameof(LatchedOnto.FireEvent), new[] { typeof(Event) }),
        })
        {
            Binding(method, latchPatch, "Holder", 1);
            Binding(method, latchPatch, "Particle", 1);
        }

        var zone = new Zone(80, 25);
        GameObject Fixture(string name, int x)
        {
            var obj = new GameObject { Render = new Render { DisplayName = name, Visible = true } };
            GC.SuppressFinalize(obj);
            obj.SetBlueprint(new GameObjectBlueprint { Name = name });
            obj.Physics = new Physics { ParentObject = obj, _CurrentCell = zone.GetCell(x, 4) };
            obj.Statistics["Hitpoints"] = new Statistic(new StatisticBlueprint { Name = "Hitpoints", Minimum = 0 })
                { _Value = 100, Owner = obj };
            obj.PronounSetName = "";
            return obj;
        }
        var actor = Fixture(chinese ? "{{G|旅人}}" : "traveler", 4);
        var hazard = Fixture(chinese ? "{{R|尖刺}}" : "spike trap", 5);
        var prior = core.Game.Player;
        var previousVisible = visibleNarrationFixture;
        core.Game.Player = new GamePlayer { _Body = actor };
        core.Game.RegisteredEvents = EventRegistry.Get();
        actor.Flags |= 2;
        visibleNarrationFixture = actor;
        try
        {
            VerifyDamageBranches(chinese, actor, hazard);
            VerifyRegenerationNotices(chinese, actor, hazard, zone);
            VerifyFabricationOutput(chinese, actor);
            VerifyConfiguredCombatNotices(chinese, actor, zone);
            VerifyBelchNotice(chinese, actor, zone);
            VerifyNectarNotice(chinese, actor, hazard);
            VerifyNightDeviceNotices(chinese, core, actor, zone);
            VerifyConfiguredTravelNotices(chinese, actor, hazard, zone);
            VerifyNamedAutowalkCause(chinese, core, actor, hazard);
            VerifyClockworkBreakage(chinese, actor, zone);
            VerifyLiquidDamageProducers(chinese, stock, workshop, actor, hazard);
            VerifyColdDamageProducers(chinese, core, actor, hazard,
                Fixture(chinese ? "{{Y|冰冻匕首}}〔本轮〕" : "{{Y|freezing dagger}}", 5),
                Fixture(chinese ? "{{R|燃烧匕首}}〔本轮〕" : "{{R|flaming dagger}}", 5));
            VerifyEquipmentExamination(chinese, core, actor,
                Fixture(chinese ? "{{C|动力护腕}}" : "{{C|powered bracer}}", 5));
            VerifyTemperatureReached(chinese, core, actor,
                Fixture(chinese ? "{{transkinetic|转能}}腕箍〔本轮〕" : "{{transkinetic|transkinetic}} cuffs", 4));
            VerifyRealityDamageNotices(chinese, actor, Fixture(chinese ? "{{Y|相位仪}}〔本轮〕" : "{{Y|phase device}}", 5),
                Fixture(chinese ? "{{W|守卫}}〔本轮〕" : "{{W|guard}}", 5));
            VerifyDefibrillatorNotices(chinese, actor, Fixture(chinese ? "{{Y|除颤器}}〔本轮〕" : "{{Y|defibrillator}}", 4),
                Fixture(chinese ? "{{W|护甲}}〔本轮〕" : "{{W|armor}}", 4),
                Fixture(chinese ? "{{C|旅伴}}〔本轮〕" : "{{C|companion}}", 5));
            VerifyLightNotices(chinese, actor, Fixture(chinese ? "{{M|裂颚}}〔本轮〕" : "{{M|Splitjaw}}", 5));
            VerifyImpactDamage(chinese, actor, Fixture(chinese ? "{{W|岩块}}〔本轮〕" : "{{W|boulder}}", 5),
                Fixture(chinese ? "{{C|爆炸物}}〔本轮〕" : "{{C|charge}}", 6), hazard);
            VerifyThornDamage(chinese, actor, hazard, Fixture(chinese ? "{{C|带刺旅人}}〔本轮〕" : "{{C|quilled wanderer}}", 5));
            VerifyThrowNotices(chinese, actor, hazard, Fixture(chinese ? "{{W|飞刀}}〔本轮〕" : "{{W|knife}}", 4));
            VerifyTrapBranches(chinese, core, actor, hazard, trapPatch);
            VerifyIllnessAndRestraint(chinese, actor, hazard, latchPatch);
        }
        finally
        {
            visibleNarrationFixture = previousVisible;
            core.Game.Player = prior;
        }
        System.Console.WriteLine("Combat notices: stock damage amounts and visibility, trap cause/collision text, latch ownership and illness routes.");
    }

    private static readonly List<GameObject> configuredGasMoves = new();
    private static readonly List<string> configuredEquipmentFlow = new();
    private static GameObject configuredDestroyed;

    private static bool PlaceConfiguredGas(Cell __instance, GameObject Object, ref GameObject __result)
    {
        configuredGasMoves.Add(Object);
        Object.Physics._CurrentCell = __instance;
        __result = Object;
        return false;
    }

    private static bool RecordConfiguredDestroy(GameObject __instance, ref bool __result)
    {
        configuredDestroyed = __instance;
        configuredEquipmentFlow.Add("destroy");
        __result = true;
        return false;
    }

    private static bool CaptureConfiguredEquipmentLog(string Msg, char Color, bool FromDialog)
    {
        Check(Color == ' ' && FromDialog, "Trauma plate changed its original log channel.");
        configuredEquipmentFlow.Add(Msg);
        return false;
    }

    private static bool CaptureConfiguredPopup(string Message)
    {
        lastPopup = Message;
        return false;
    }

    private static void VerifyConfiguredCombatNotices(bool chinese, GameObject player, Zone zone)
    {
        var patch = typeof(ConfiguredCombatNoticePatch);
        var gasPatch = typeof(ConfiguredCombatNoticePatch.GasDisplay);
        var gasCaller = AccessTools.DeclaredMethod(typeof(BlowAwayGas), nameof(BlowAwayGas.BlowAway));
        var cocoonCaller = AccessTools.DeclaredMethod(typeof(TimeCubeProtection), nameof(TimeCubeProtection.IncrementHarm));
        var portableCaller = AccessTools.DeclaredMethod(typeof(PortableWall), nameof(PortableWall.HandleEvent), new[] { typeof(InventoryActionEvent) });
        var examineCaller = AccessTools.DeclaredMethod(typeof(PortableWall), "ExamineFailure");
        var saverCaller = AccessTools.DeclaredMethod(typeof(LifeSaver), nameof(LifeSaver.CheckLifeSaverActivation));
        var moteCaller = AccessTools.DeclaredMethod(typeof(DestroyOnUnequip), nameof(DestroyOnUnequip.HandleEvent), new[] { typeof(UnequippedEvent) });
        void CheckBinding(MethodBase caller, Type owner, string hook, int count = 1)
            => Check(PatchProcessor.GetCurrentInstructions(caller).Count(op => op.Calls(AccessTools.DeclaredMethod(owner, hook))) == count,
                "Wrong configured combat notice binding: " + caller + " / " + hook);
        foreach (string hook in new[] { "Record", "Begin", "Name" })
            CheckBinding(gasCaller, gasPatch, hook);
        CheckBinding(cocoonCaller, patch, "Translate");
        CheckBinding(portableCaller, patch, "Replace");
        CheckBinding(examineCaller, patch, "Replace");
        CheckBinding(moteCaller, patch, "Replace");
        CheckBinding(saverCaller, patch, "Replace", 2);

        var fixture = new Harmony("hallelujahjeff.qud.zh.configured-combat.fixture");
        void Prefix(MethodBase original, string method) => fixture.Patch(original,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), method)));
        var priorRnd = Stat.Rnd;
        var priorVisible = visibleNarrationFixture;
        var priorHP = player.GetStat("Hitpoints");
        GameObject Create(string blueprint, string name, int x, int y)
        {
            var obj = CookbookObject(blueprint, name);
            obj.GenderName = "neuter";
            obj.Physics = new Physics { ParentObject = obj, _CurrentCell = zone.GetCell(x, y) };
            return obj;
        }
        const string gasFrame = "=subject.T= =verb:bat= =subject.possessive= banded wings and blows the =gas= away!";
        const string cocoonFrame = "=subject.T= =verb:enter= a spacetime cocoon!";
        const string severe = "=subject.Name's= =object.name= =object.verb:burst= outward, destroying =objpronouns.reflexive= to prevent catastrophic damage.";
        const string lethal = "=subject.Name's= =object.name= =object.verb:burst= outward, destroying =objpronouns.reflexive= to prevent potentially lethal damage.";
        const string usedUp = "The charge is spent.";
        const string opened = "You open the box and expose the compressed foamcrete to air. It starts to expand.";
        const string erupts = "=subject.T= suddenly =verb:erupt= in =object.name=!";
        var owner = Create("Boss notice fixture", chinese ? "{{M|环翼巨兽}}" : "{{M|bandwing}}", 12, 12);
        var device = Create("Trauma plate fixture", chinese ? "{{Y|创伤护板}}" : "{{Y|trauma plate}}", 4, 4);
        var box = Create("Portable wall fixture", chinese ? "{{G|泡沫凝土盒}}" : "{{G|foamcrete box}}", 4, 4);
        var wall = Create("Foamcrete wall fixture", chinese ? "{{W|泡沫凝土}}" : "{{W|foamcrete}}", 4, 4);
        var gases = new[] {
            Create("Cloud fixture 1", chinese ? "{{C|毒气}}〔本轮〕" : "{{C|poison gas}}", 13, 12),
            Create("Cloud fixture 2", chinese ? "{{C|毒气}}〔本轮〕" : "{{C|poison gas}}", 14, 12),
            Create("Cloud fixture 3", chinese ? "{{B|烟雾}}" : "{{B|smoke}}", 15, 12),
            Create("Cloud fixture 4", chinese ? "自身气体" : "own gas", 12, 13),
        };
        var originalCells = gases.Select(gas => gas.CurrentCell).ToArray();
        bool addPlayerToCell = !player.CurrentCell.Objects.Contains(player);
        try
        {
            Stat.Rnd = new Random(49);
            visibleNarrationFixture = owner;
            Prefix(AccessTools.Method(typeof(Cell), nameof(Cell.AddObject), new[] { typeof(GameObject), typeof(bool), typeof(bool),
                typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(string), typeof(string),
                typeof(GameObject), typeof(GameObject), typeof(GameObject), typeof(GameObject), typeof(List<GameObject>), typeof(IEvent) }),
                nameof(PlaceConfiguredGas));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.Destroy)), nameof(RecordConfiguredDestroy));
            Prefix(AccessTools.Method(typeof(Popup), nameof(Popup.Show)), nameof(CaptureConfiguredPopup));
            foreach (var gas in gases)
            {
                gas.AddPart(new Gas { ParentObject = gas, Creator = gas == gases[3] ? owner : null }, DoRegistration: false);
                gas.CurrentCell.Objects.Add(gas);
            }
            var blowAway = new BlowAwayGas { ParentObject = owner, Radius = 4, Message = gasFrame };
            configuredGasMoves.Clear();
            stepOutput.Clear();
            blowAway.BlowAway();
            var expectedGases = gases.Take(3).Select(gas => gas.Render.DisplayName).Distinct().ToArray();
            Check(configuredGasMoves.SequenceEqual(gases.Take(3)) && gases[3].CurrentCell == originalCells[3]
                && blowAway.Message == gasFrame && stepOutput.Count == 2, "Gas motion, source exclusion, deduplication or order changed.");
            for (int i = 0; i < expectedGases.Length; i++)
            {
                string expected = chinese ? "{{M|环翼巨兽}}扇动环纹双翼，吹散了"
                    + NativeParameterReplacers.StripRoundMarks(expectedGases[i]) + "！" + StatusMark
                    : gasFrame.StartReplace().SetSubject(owner).SetArgument("gas", expectedGases[i]).ToString();
                Check(stepOutput[i].Message == expected, "Wrong gas notice: " + stepOutput[i].Message + " / " + expected);
            }
            stepOutput.Clear();
            var cocoon = new TimeCubeProtection { ParentObject = owner, Message = cocoonFrame };
            cocoon.IncrementHarm();
            cocoon.IncrementHarm();
            Check(cocoon.HarmCount == 2 && !owner.HasEffect<Nullphased>() && stepOutput.Count == 0, "Cocoon predamage threshold changed.");
            cocoon.IncrementHarm();
            cocoon.IncrementHarm();
            string cocoonExpected = chinese ? "{{M|环翼巨兽}}钻进了时空茧！" + StatusMark : GameText.VariableReplace(cocoonFrame, owner);
            Check(cocoon.HarmCount == 0 && owner.GetEffect<Nullphased>()?.Duration == 1 && cocoon.Message == cocoonFrame
                && stepOutput.Count == 1 && stepOutput[0].Message == cocoonExpected,
                "Cocoon counter, original effect, display or repeat suppression changed: " + string.Join(" / ", stepOutput));

            visibleNarrationFixture = player;
            player.Statistics["Hitpoints"] = new Statistic(new StatisticBlueprint { Name = "Hitpoints", Minimum = 0 })
                { _Value = 100, Owner = player };
            device.Physics._CurrentCell = player.CurrentCell;
            if (addPlayerToCell)
                player.CurrentCell.Objects.Add(player);
            var emit = AccessTools.Method(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.EmitMessage),
                new[] { typeof(GameObject), typeof(string), typeof(char), typeof(bool), typeof(bool), typeof(bool),
                    typeof(GameObject), typeof(GameObject), typeof(string) });
            Prefix(emit, nameof(CaptureConfiguredEquipmentLog));
            var saver = new LifeSaver { ParentObject = device, WorksOnCellContents = true, WorksOnEquipper = false,
                LethalMessage = lethal, MaxHitpointsThresholdMessage = severe, DestroyWhenUsedUpMessage = usedUp };
            void CheckSavingDamage(int damage, string raw, string difference)
            {
                saver.Used = 0;
                configuredDestroyed = null;
                configuredEquipmentFlow.Clear();
                string expected = chinese ? "你的创伤护板向外炸开，牺牲自身，替你挡下了" + difference + "。" + StatusMark
                    : GameText.VariableReplace(raw, player, device, StripColors: true);
                Check(saver.CheckLifeSaverActivation(player, new Damage(damage))
                    && saver.Used == 1 && configuredDestroyed == device
                    && configuredEquipmentFlow.SequenceEqual(new[] { expected, usedUp, "destroy" }),
                    "Trauma plate changed use, destruction, display, or fallback ordering: "
                    + string.Join(" / ", configuredEquipmentFlow) + " / " + expected);
            }
            stepOutput.Clear();
            CheckSavingDamage(70, severe, "重创");
            CheckSavingDamage(100, lethal, "可能致命的伤害");

            const string moteFrame = "The mote of light is extinguished.";
            var mote = new DestroyOnUnequip { ParentObject = device, Message = moteFrame };
            configuredDestroyed = null;
            lastPopup = null;
            mote.HandleEvent(new UnequippedEvent { Actor = player });
            Check(configuredDestroyed == device && mote.Message == moteFrame
                && lastPopup == (chinese ? "微光之尘熄灭了。" + StatusMark : moteFrame), "Wrong light mote cleanup popup: " + lastPopup);
            const string confirm = "=subject.The.name= will be destroyed if =subject.itis= unequipped. Do you want to continue?";
            string unequip = Strings._T("DestroyOnUnEquipMessage Popup Message", confirm).SetSubject(device).SetObject(player).ToString();
            Check(ColorUtility.StripFormatting(unequip) == (chinese ? "卸下创伤护板会使它损毁。要继续吗？" + StatusMark
                : ColorUtility.StripFormatting(confirm.StartReplace().SetSubject(device).SetObject(player).ToString())),
                "Wrong original destroy-on-unequip confirmation: " + unequip);
            string Portable(string raw, string scope, GameObject subject, GameObject obj)
                => GameText.VariableReplace(ConfiguredCombatNoticePatch.Translate(raw, scope), subject, obj, StripColors: true);
            Check(Portable(opened, "PortableWall default Message", player, box) == (chinese
                    ? "你打开盒子，让压缩泡沫凝土接触空气。它开始膨胀。" + StatusMark : opened)
                && Portable(erupts, "QudL10n.RightPanelLog.LOC-003937", box, wall) == (chinese
                    ? "泡沫凝土盒突然涌出了大片泡沫凝土！" + StatusMark : GameText.VariableReplace(erupts, box, wall, true))
                && new PortableWall().DeployingWhat == (chinese ? "墙壁" + StatusMark : "Wall"),
                "Wrong portable wall templates or original target picker label.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            visibleNarrationFixture = priorVisible;
            Stat.Rnd = priorRnd;
            player.Statistics["Hitpoints"] = priorHP;
            if (addPlayerToCell)
                player.CurrentCell.Objects.Remove(player);
            for (int i = 0; i < gases.Length; i++)
                originalCells[i].Objects.Remove(gases[i]);
            configuredGasMoves.Clear();
            configuredEquipmentFlow.Clear();
            configuredDestroyed = null;
            stepOutput.Clear();
            lastPopup = null;
        }
        System.Console.WriteLine("Configured combat notices: stock gas deduplication, cocoon threshold, trauma plate branches and equipment popups.");
    }

    private static string throwPrompt;

    private sealed class RegenerationFixtureMalady : Effect
    {
        internal int MessagesOnRemove = -1;
        public override int GetEffectType() => 117440516;
        public override void Remove(GameObject Object) => MessagesOnRemove = stepOutput.Count;
    }

    private static void VerifyRegenerationNotices(bool chinese, GameObject player, GameObject npc, Zone zone)
    {
        var caller = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.FireEvent), new[] { typeof(Event) });
        Check(PatchProcessor.GetCurrentInstructions(caller)
            .Count(op => op.Calls(AccessTools.DeclaredMethod(typeof(RegenerationNoticePatch), "Present"))) == 1, "Missing original Regenera display binding.");
        var doctor = CookbookObject("Regeneration source fixture", chinese ? "{{C|医师}}〔本轮〕" : "{{C|healer}}");
        doctor.Physics = new Physics { ParentObject = doctor, _CurrentCell = zone.GetCell(5, 4) };
        doctor.GenderName = "neuter";
        const string tonic = "The {{ubernostrum|ubernostrum}} tonic cures you of";
        const string metabolism = "Your regenerative metabolism cures you of";
        var oldRandom = Stat.Rnd;
        try
        {
            Stat.Rnd = new Random(41);
            var fear = new Terrified();
            Check(fear.GetDescription() == "{{W|terrified}}" && AbilityStatusText.EffectDescription(fear) == (chinese ? "{{W|惊恐}}" : fear.GetDescription())
                && fear.GetDetails() == "Fleeing in panic." && AbilityStatusText.EffectDetails(fear) == (chinese ? "正惊慌逃窜。" : fear.GetDetails())
                && fear.DisplayName == "{{W|terrified}}", "Wrong fear detail, description, or original state.");
            foreach (var (target, source, description, named, translation) in new[] {
                (player, (GameObject)null, (string)null, true, "你的再生代谢治好了你身上的{{r|流血}}。"),
                (player, (GameObject)null, (string)null, false, "你的再生代谢治好了你身上的一种病症。"),
                (player, doctor, (string)null, false, "{{C|医师}}治好了你身上的一种病症。"),
                (player, (GameObject)null, tonic, true, "{{ubernostrum|万能灵药}}药剂治好了你的{{r|流血}}。"),
                (player, (GameObject)null, tonic, false, "{{ubernostrum|万能灵药}}药剂治好了你的一种病症。"),
                (player, (GameObject)null, "A custom remedy cures you of", false, (string)null),
                (npc, (GameObject)null, (string)null, false, (string)null),
            })
            {
                Effect effect = named ? new Bleeding() : new RegenerationFixtureMalady();
                if (!named)
                    effect.DisplayName = effect.ClassName;
                effect.Object = target;
                target.Effects.Add(effect);
                var evt = Event.New("Regenera").SetParameter("Level", 1);
                if (source != null)
                    evt.SetParameter("Source", source);
                if (description != null)
                    evt.SetParameter("SourceDescription", description);
                stepOutput.Clear();
                Check(target.FireEvent(evt) && !target.Effects.Contains(effect), "The original Regenera event failed to remove its selected effect.");
                if (effect is RegenerationFixtureMalady sample)
                    Check(sample.MessagesOnRemove == (target == player ? 1 : 0), "Regenera changed its original log and removal order.");
                string raw = (source == null ? description ?? metabolism : source.Does("cure") + " you of")
                    + (named ? " " + effect.DisplayName + "." : " a malady.");
                string expected = chinese && translation != null ? translation + StatusMark : raw;
                string stop = chinese ? "{{G|你不再流血了。" + StatusMark + "}}" : "{{G|You stop bleeding.}}";
                bool matches = target != player ? stepOutput.Count == 0 : named
                    ? stepOutput.Select(line => line.Message).SequenceEqual(new[] { expected, stop })
                    : stepOutput.Count == 1 && stepOutput[0].Message == expected;
                Check(matches,
                    "Wrong regeneration source or condition: " + string.Join(" / ", stepOutput) + " / " + expected);
            }
            stepOutput.Clear();
            Check(player.FireEvent(Event.New("Regenera").SetParameter("Level", 1)) && stepOutput.Count == 0,
                "Regenera emitted without an eligible effect.");
        }
        finally
        {
            Stat.Rnd = oldRandom;
            stepOutput.Clear();
        }
        System.Console.WriteLine("Regeneration and fear: original cure branches, effect removal order, visible names, and state details.");
    }

    private static bool AllowConfiguredTeleport(ref bool __result) { __result = true; return false; }

    private static void VerifyConfiguredTravelNotices(bool chinese, GameObject player, GameObject other, Zone surface)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.configured-travel.fixture");
        void Prefix(MethodBase original, string hook) => fixture.Patch(original,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), hook)));
        var handler = AccessTools.DeclaredMethod(typeof(Physics), nameof(Physics.HandleEvent), new[] { typeof(ObjectEnteringCellEvent) });
        Check(PatchProcessor.GetCurrentInstructions(handler).Count(op => op.Calls(
            AccessTools.DeclaredMethod(typeof(NarrativePeripheralPatch), "OverlandBlock"))) == 1, "Wrong OverlandBlockMessage binding.");
        var worldMap = new Zone(6, 6) { ZoneID = "JoppaWorld" };
        var playerCell = player.CurrentCell;
        var otherCell = other.CurrentCell;
        var terrain = CookbookObject("TerrainMoonStair", chinese ? "月阶" : "the Moon Stair");
        var blueprint = terrain.GetBlueprint();
        terrain.Physics = new Physics { ParentObject = terrain, _CurrentCell = worldMap.GetCell(2, 3), Solid = true };
        const string block = "The Moon Stair's geometry is too disorienting to traverse via the world map. You'll have to find your way on the surface.";
        try
        {
            Prefix(AccessTools.DeclaredMethod(typeof(TutorialManager), nameof(TutorialManager.BeforePlayerEnterCell)), nameof(AllowConfiguredTeleport));
            Prefix(AccessTools.Method(typeof(Popup), nameof(Popup.Show)), nameof(CaptureConfiguredPopup));
            var target = surface.GetCell(6, 6);
            foreach (var (key, original, translation) in new[] {
                ("MotedAir", "You cannot teleport into the vacuum of space.", "你无法传送到太空真空中。"),
                ("VoidTeleportBlockerHothouse", "You cannot teleport into the vacuum-protected hothouse.", "你无法传送进隔绝真空的温室。"),
                ("CustomTeleportBlocker", "Custom destination denied.", "Custom destination denied."),
            })
            {
                var blocker = CookbookObject(key, key);
                blocker.GetBlueprint().Tags["NoTeleport"] = original;
                blocker.Physics = new Physics { ParentObject = blocker, _CurrentCell = target };
                target.Objects.Add(blocker);
                try
                {
                    lastPopup = null;
                    Check(!player.Physics.ProcessTargetedMove(target, "Teleporting", "BeforeTeleport", "AfterTeleport")
                        && lastPopup == (chinese ? translation : original) && player.CurrentCell == playerCell
                        && blocker.GetPropertyOrTag("NoTeleport") == original, "Wrong player teleport veto: " + lastPopup);
                    lastPopup = null;
                    Check(!other.Physics.ProcessTargetedMove(target, "Teleporting", "BeforeTeleport", "AfterTeleport")
                        && lastPopup == null && other.CurrentCell == otherCell, "Wrong NPC teleport veto or popup.");
                }
                finally
                {
                    target.Objects.Remove(blocker);
                }
            }
            player.Physics._CurrentCell = worldMap.GetCell(1, 3);
            other.Physics._CurrentCell = worldMap.GetCell(1, 3);
            foreach (var (raw, display) in new[] { (block, "月阶的地形让人难辨方向，无法通过世界地图穿越。你得在地表找路。" + StatusMark),
                ("Custom terrain is impassable.", "Custom terrain is impassable.") })
            {
                blueprint.Tags["OverlandBlockMessage"] = raw;
                foreach (var subject in new[] { player, other })
                {
                    stepOutput.Clear();
                    var attempt = new ObjectEnteringCellEvent { Object = subject, Cell = terrain.CurrentCell };
                    Check(!terrain.Physics.HandleEvent(attempt) && attempt.Blocking == terrain && terrain.GetTag("OverlandBlockMessage") == raw,
                        "The original terrain did not block the move.");
                    string actual = stepOutput.Count == 1 ? stepOutput[0].Message : string.Join(" / ", stepOutput);
                    Check(subject == player ? stepOutput.Count == 1 && actual == (chinese ? display : raw) : stepOutput.Count == 0,
                        "Wrong overland block string or visibility: " + actual);
                }
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            player.Physics._CurrentCell = playerCell;
            other.Physics._CurrentCell = otherCell;
            stepOutput.Clear();
            lastPopup = null;
        }
        System.Console.WriteLine("Configured travel: three teleport vetoes, Moon Stair and custom terrain, original branch and state.");
    }

    private static void VerifyNamedAutowalkCause(bool chinese, XRLCore core, GameObject actor, GameObject obstacle)
    {
        const string scope = "AutoAct interrupt 'because' (clause)";
        const string source = "of =object.the.name= =subject.to.its.direction#object=";
        var stop = AccessTools.Method(typeof(AutoAct), nameof(AutoAct.Interrupt),
            new[] { typeof(string), typeof(Cell), typeof(GameObject), typeof(bool) });
        foreach (var method in new[] { AccessTools.Method(typeof(GameObject), nameof(GameObject.AutoMove)),
            AccessTools.Method(typeof(ActionManager), nameof(ActionManager.RunSegment)) })
        {
            var code = PatchProcessor.GetCurrentInstructions(method);
            Check(code.Count(op => op.LoadsConstant(scope)) >= 1 && code.Count(op => op.LoadsConstant(source)) == 1
                && code.Skip(code.FindIndex(op => op.LoadsConstant(source)) + 1).Take(30).Any(op => op.Calls(stop)),
                "Named autowalk cause lost the original display route: " + method);
        }

        var saved = (core.PlayerWalking, AutoAct.Action, AutoAct.ResumeSetting, AutoAct.ResumeAction, AutoAct.Attacking,
            GameObject.AutomoveInterruptBecause, GameObject.AutomoveInterruptTurn);
        try
        {
            core.PlayerWalking = "?";
            AutoAct.Action = AutoAct.ResumeAction = null;
            lastThreat = null;
            string because = Strings._T(scope, source).SetSubject(actor).SetObject(obstacle).ToString();
            AutoAct.Interrupt(because);
            string expected = chinese ? "因为东边的尖刺，你停止了探索。" : "You stop exploring because " + because + ".";
            Check(core.PlayerWalking == "" && ReferenceEquals(GameObject.AutomoveInterruptBecause, because)
                && lastThreat != null && ColorUtility.StripFormatting(lastThreat) == ColorUtility.StripFormatting(expected)
                && lastThreatOptions == ('y', false, false, true), "Wrong named autowalk cause: " + lastThreat + " / " + expected);
        }
        finally
        {
            (core.PlayerWalking, AutoAct.Action, AutoAct.ResumeSetting, AutoAct.ResumeAction, AutoAct.Attacking,
                GameObject.AutomoveInterruptBecause, GameObject.AutomoveInterruptTurn) = saved;
            lastThreat = null;
        }
        System.Console.WriteLine("Autowalk named obstacle: both original producer bindings, replacement direction, and stock interruption.");
    }

    private static (GameObject Object, int Force, GameObject Owner, int PreviousLogs)? clockworkExplosion;
    private static bool CaptureClockworkExplosion(GameObject __instance, int Force, GameObject Owner, string BonusDamage, float DamageModifier,
        bool Neutron, bool SuppressDestroy, bool Indirect, int Phase, List<GameObject> Hit, ref bool __result)
    {
        Check(BonusDamage == null && DamageModifier == 1f && !Neutron && SuppressDestroy && !Indirect && Phase == 0 && Hit == null,
            "Clockwork changed the original explosion request.");
        clockworkExplosion = (__instance, Force, Owner, stepOutput.Count);
        __result = true;
        return false;
    }

    private static void VerifyClockworkBreakage(bool chinese, GameObject player, Zone zone)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.clockwork-breakage.fixture");
        var original = AccessTools.DeclaredMethod(typeof(Clockwork), nameof(Clockwork.FireEvent));
        Check(PatchProcessor.GetCurrentInstructions(original).Count(op => op.Calls(
            AccessTools.DeclaredMethod(typeof(ClockworkBreakageNoticePatch), "Present"))) == 1, "Wrong clockwork log binding.");
        var device = CookbookObject("Clockwork notice fixture", chinese ? "{{G|发条傀儡}}〔本轮〕" : "{{G|clockwork automaton}}");
        device.Physics = new Physics { ParentObject = device, _CurrentCell = zone.GetCell(6, 4) };
        device.GenderName = "neuter";
        var clockwork = new Clockwork { ParentObject = device, CatastrophicDisable = true };
        var priorVisibility = visibleNarrationFixture;
        try
        {
            fixture.Patch(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Explode)),
                prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(CaptureClockworkExplosion))));
            var evt = Event.New("BeforeDeathRemoval").SetParameter("Killer", player);
            foreach (var (charge, visible, combat, description) in new[] {
                (999, true, false, "clockwork"), (1000, true, false, "clockwork"),
                (1211, false, true, "clockwork"), (1020, true, true, "custom gears"),
            })
            {
                clockwork.Charge = charge;
                clockwork.Description = description;
                visibleNarrationFixture = visible ? device : null;
                device.Flags = combat ? device.Flags | 2 : device.Flags & ~2;
                stepOutput.Clear();
                clockworkExplosion = null;
                Check(clockwork.FireEvent(evt) && clockwork.Charge == charge && clockwork.Description == description, "Clockwork changed its event result or configuration.");
                int logs = charge >= 1000 && visible ? 1 : 0;
                Check(stepOutput.Count == logs && (charge < 1000 ? clockworkExplosion == null
                    : clockworkExplosion == (device, charge, combat ? device : player, logs)), "Wrong explosion force, owner, trigger or output order.");
                if (logs == 0)
                    continue;
                string expected = chinese && description == "clockwork" ? "{{G|发条傀儡}}的发条机构自行崩解了！" + StatusMark
                    : Grammar.MakePossessive(device.The + device.ShortDisplayName) + " " + description + " tears itself apart!";
                Check(stepOutput[0].Message == expected && lastStepLogColor == "R", "Wrong clockwork breakage: " + stepOutput[0].Message + " / " + expected);
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            visibleNarrationFixture = priorVisibility;
            stepOutput.Clear();
            clockworkExplosion = null;
        }
        System.Console.WriteLine("Clockwork breakage: stock visibility, charge threshold, original explosion owner and force.");
    }

    private static bool nectarTrueKin;
    private static int nectarPermutations;
    private static bool NectarFixtureGenotype(ref bool __result) { __result = nectarTrueKin; return false; }
    private static bool CaptureNectarPermutation() { nectarPermutations++; return false; }

    private static void VerifyNectarNotice(bool chinese, GameObject player, GameObject other)
    {
        var method = AccessTools.DeclaredMethod(typeof(Nectar_Tonic_Applicator), nameof(Nectar_Tonic_Applicator.FireEvent));
        var code = PatchProcessor.GetCurrentInstructions(method);
        var patch = typeof(NectarNoticePatch);
        Check(code.Count(op => op.Calls(AccessTools.DeclaredMethod(patch, "Gain"))) == 3
            && code.Count(op => op.Calls(AccessTools.DeclaredMethod(patch, "PopupBody"))) == 1, "Wrong nectar binding.");
        var fixture = new Harmony("hallelujahjeff.qud.zh.nectar.fixture");
        void Prefix(MethodBase method, string hook) => fixture.Patch(method,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), hook)) { priority = Priority.First });
        var playerStats = player.Statistics;
        var otherStats = other.Statistics;
        var priorRnd = Stat.Rnd;
        var names = new[] { ("Strength", "力量"), ("Intelligence", "智力"), ("Ego", "自我"),
            ("Agility", "敏捷"), ("Willpower", "意志"), ("Toughness", "坚韧") };
        const string original = "You taste life as it was distilled by the Eaters, Qud's primordial masons.";
        const string translated = "你尝到了食者萃取的生命精华。他们是卡德最早的建造者。";
        var stock = new Nectar_Tonic_Applicator();
        void Activate(GameObject recipient, int dose, bool kin, int seed = 1)
        {
            lastPopup = null;
            nectarTrueKin = kin;
            nectarPermutations = 0;
            Stat.Rnd = new Random(seed);
            Check(stock.FireEvent(Event.New("ApplyTonic", "Subject", recipient, "Dosage", dose)),
                "The stock nectar event did not complete.");
            Check(nectarPermutations == (dose > 0 ? 1 : 0), "Nectar changed its original mutation seed advancement condition.");
        }
        void CheckPopup(string zh, string en)
        {
            string expected = chinese ? translated + (zh == null ? "" : "\n\n{{C|" + zh + "}}") + StatusMark
                : original + (en == null ? "" : "\n\n{{C|" + en + "}}");
            Check(lastPopup == expected, "Wrong nectar result: " + lastPopup + " / " + expected);
        }
        try
        {
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.IsTrueKin)), nameof(NectarFixtureGenotype));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.PermuteRandomMutationBuys)), nameof(CaptureNectarPermutation));
            Prefix(AccessTools.Method(typeof(Popup), nameof(Popup.Show)), nameof(CaptureConfiguredPopup));
            player.Statistics = new Dictionary<string, Statistic>();
            other.Statistics = new Dictionary<string, Statistic>();
            foreach (var who in new[] { player, other })
                foreach (string name in names.Select(pair => pair.Item1).Concat(new[] { "AP", "MP" }))
                    who.Statistics[name] = new Statistic(new StatisticBlueprint { Name = name, Minimum = 0 }) { _Value = 10, Owner = who };
            Activate(player, 1, true);
            Check(player.GetStat("AP").BaseValue == 11, "Nectar changed true kin AP.");
            CheckPopup("你获得了1点属性点！", "You gain 1 attribute point!");
            int increase = Enumerable.Range(0, 100).First(seed => new Random(seed).Next(1, 101) <= 50);
            Activate(player, 2, false, increase);
            var changed = names.Single(pair => player.GetStat(pair.Item1).BaseValue == 12);
            CheckPopup("你的" + changed.Item2 + "增加了2点！", "You gain 2 points of " + changed.Item1 + "!");
            int mutation = Enumerable.Range(0, 100).First(seed => new Random(seed).Next(1, 101) > 50);
            Activate(player, 2, false, mutation);
            Check(player.GetStat("MP").BaseValue == 12, "Nectar changed mutant MP.");
            CheckPopup("你获得了2点变异点！", "You gain 2 mutation points!");
            player.Statistics.Remove("AP");
            Activate(player, 1, true);
            CheckPopup(null, null);
            Activate(other, 1, true);
            Check(other.GetStat("AP").BaseValue == 11 && lastPopup == null, "Nectar changed NPC growth or original popup visibility.");
            Activate(player, 0, true);
            Check(lastPopup == null, "A zero dose emitted a popup.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            player.Statistics = playerStats;
            other.Statistics = otherStats;
            Stat.Rnd = priorRnd;
            lastPopup = null;
        }
        System.Console.WriteLine("Nectar: stock AP, stat, MP, experience-only popup and original silent conditions.");
    }

    private static bool nightDeviceConsumes;
    private static bool FixtureNightDeviceConsume(ref bool __result) { __result = nightDeviceConsumes; return false; }
    private static bool FixtureNightDeviceNotReady(ref bool __result) { __result = false; return false; }

    private static void VerifyNightDeviceNotices(bool chinese, XRLCore core, GameObject player, Zone zone)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.night-devices.fixture");
        void Prefix(string method, string hook) => fixture.Patch(AccessTools.DeclaredMethod(typeof(IActivePart), method),
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), hook)));
        var previous = (core.PlayerWalking, AutoAct.Action, AutoAct.ResumeSetting, AutoAct.ResumeAction, AutoAct.Attacking,
            GameObject.AutomoveInterruptBecause, GameObject.AutomoveInterruptTurn);
        try
        {
            Prefix(nameof(IActivePart.ConsumeChargeIfOperational), nameof(FixtureNightDeviceConsume));
            Prefix(nameof(IActivePart.IsReady), nameof(FixtureNightDeviceNotReady));
            foreach (IPart part in new IPart[] { new XRL.World.Parts.NightVision(), new NightSightInterpolators() })
            {
                var original = AccessTools.DeclaredMethod(part.GetType(), "HandleEvent", new[] { typeof(EarlyBeforeBeginTakeActionEvent) });
                Check(PatchProcessor.GetCurrentInstructions(original)
                    .Count(op => op.Calls(AccessTools.DeclaredMethod(typeof(NightVisionNoticePatch), "Interrupt"))) == 1,
                    "Wrong night vision stock binding: " + part.GetType());
                bool interpolators = part is NightSightInterpolators;
                string name = interpolators ? (chinese ? "夜视插补仪" : "night-sight interpolators") : (chinese ? "夜视镜" : "night-vision goggles");
                var device = CookbookObject("Night device fixture", "{{C|" + name + "}}");
                device.Physics = new Physics { ParentObject = device, _CurrentCell = zone.GetCell(4, 4), _Equipped = player };
                device.GenderName = "neuter";
                part.ParentObject = device;
                string raw = player.poss(device) + device.GetVerb("have") + " stopped working";
                foreach (bool consume in new[] { false, true })
                {
                    nightDeviceConsumes = consume;
                    core.PlayerWalking = "?";
                    AutoAct.Action = AutoAct.ResumeAction = null;
                    lastThreat = null;
                    part.HandleEvent(new EarlyBeforeBeginTakeActionEvent());
                    if (!consume)
                        Check(core.PlayerWalking == "?" && lastThreat == null, "Night device interrupted outside the stock charge branch.");
                    else
                    {
                        string expected = chinese ? "因为你的" + name + "停止运作了，你停止了探索。" + StatusMark
                            : "You stop exploring because " + ColorUtility.StripFormatting(raw) + ".";
                        Check(core.PlayerWalking == "" && GameObject.AutomoveInterruptBecause == raw && lastThreat != null
                            && ColorUtility.StripFormatting(lastThreat) == expected && lastThreat.Contains("{{C|" + name + "}}")
                            && lastThreatOptions == ('y', false, false, true),
                            "Night device changed the original interruption or display: " + lastThreat + " / " + expected);
                    }
                }
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            (core.PlayerWalking, AutoAct.Action, AutoAct.ResumeSetting, AutoAct.ResumeAction, AutoAct.Attacking,
                GameObject.AutomoveInterruptBecause, GameObject.AutomoveInterruptTurn) = previous;
            lastThreat = null;
        }
        System.Console.WriteLine("Night devices: two original equipment interruptions, raw cause, charge gate and colored names.");
    }

    private static GameObject lightTarget;

    private static bool LightCombatTarget(ref GameObject __result)
    {
        __result = lightTarget;
        return false;
    }

    private static bool LightMissPenetration(ref int __result)
    {
        __result = 0;
        return false;
    }

    private static bool LightGlyph(ref string __result)
    {
        __result = "*";
        return false;
    }

    private static void VerifyLightNotices(bool chinese, GameObject player, GameObject opponent)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.light.fixture");
        void Hook(MethodBase method, string name) => fixture.Patch(method,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), name)));
        var oldOptions = Options.AbilityCooldownWarningAsMessage;
        var oldBuffer = TextConsole.ScrapBuffer;
        var projectile = AccessTools.DeclaredField(typeof(LightManipulation), "_Projectile");
        object oldProjectile = projectile.GetValue(null);
        var oldRandom = Stat.Rnd;
        try
        {
            Hook(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowFail)), nameof(CaptureConversationFailure));
            Hook(AccessTools.DeclaredMethod(typeof(Cell), nameof(Cell.GetCombatTarget)), nameof(LightCombatTarget));
            Hook(AccessTools.DeclaredMethod(typeof(Stat), nameof(Stat.RollDamagePenetrations), new[] { typeof(int), typeof(int), typeof(int) }), nameof(LightMissPenetration));
            Hook(AccessTools.DeclaredMethod(typeof(XRLCore), nameof(XRLCore.RenderMapToBuffer)), nameof(SkipConsumedUi));
            Hook(AccessTools.DeclaredMethod(typeof(ScreenBuffer), nameof(ScreenBuffer.Draw)), nameof(SkipConsumedUi));
            Hook(AccessTools.PropertyGetter(typeof(XRL.Language.TextConstants), "SOLAR"), nameof(LightGlyph));
            TextConsole.ScrapBuffer = ScreenBuffer.create(80, 25);
            projectile.SetValue(null, opponent);
            player.RequireAbilities();
            var light = new LightManipulation { ParentObject = player };
            const string blackout = "The darkness absorbs the laser beam.";
            var command = AccessTools.DeclaredMethod(typeof(LightManipulation), nameof(LightManipulation.HandleEvent), new[] { typeof(CommandEvent) });
            Check(PatchProcessor.GetOriginalInstructions(command).Count(op => op.LoadsConstant("LightManip Lase Fail blackout")) == 1
                && XRL.Language.Strings._S("LightManip Lase Fail blackout", blackout) == (chinese ? "黑暗吸收了激光束。" : blackout),
                "The original blackout notice did not resolve through the language pack.");
            light.LaseActivatedAbilityID = player.AddActivatedAbility("Lase", "CommandLase", "Mutation", Silent: true);
            light.LightActivatedAbilityID = player.AddActivatedAbility("Ambient Light", "CommandAmbientLight", "Mutation", Toggleable: true, Silent: true);
            var attack = player.GetActivatedAbilityByCommand("CommandLase");
            foreach (int count in new[] { 1, 12 })
            foreach (bool asMessage in new[] { true, false })
            {
                attack.Cooldown = count * 10;
                Options.AbilityCooldownWarningAsMessage = asMessage;
                stepOutput.Clear();
                lastPopup = null;
                string expected = chinese ? "你还需等{{C|" + count + "}}回合，才能开启照明。" + StatusMark
                    : "You must wait {{C|" + player.GetActivatedAbilityCooldownDescription(light.LaseActivatedAbilityID) + "}} before you can enable ambient light.";
                Check(!light.HandleEvent(new CommandEvent { Command = "CommandAmbientLight", Actor = player })
                    && attack.Cooldown == count * 10 && !player.GetActivatedAbilityByCommand("CommandAmbientLight").ToggleState
                    && (asMessage ? lastPopup == null && stepOutput.SequenceEqual(new[] { ("log", expected, true) })
                        : lastPopup == expected && stepOutput.Count == 0),
                    "The ambient-light cooldown changed its semantics or channel: " + lastPopup + " / " + string.Join(", ", stepOutput));
            }

            Stat.Rnd = new Random(13);
            opponent.SetIntProperty("ProperNoun", 1);
            int playerHp = player.hitpoints, opponentHp = opponent.hitpoints;
            foreach (var (source, target, color) in new[] { (player, opponent, "r"), (opponent, player, "g"), (opponent, opponent, (string)null) })
            {
                light.ParentObject = source;
                lightTarget = target;
                stepOutput.Clear();
                string expected = color == "r" ? (chinese ? "你的激光没能穿透{{M|裂颚}}的护甲。" + StatusMark
                    : "Your laser beam doesn't penetrate " + target.poss("armor") + ".")
                    : (chinese ? "{{M|裂颚}}的激光没能穿透你的护甲。" + StatusMark : source.Poss("laser beam") + " doesn't penetrate your armor.");
                Check(light.Lase(target.CurrentCell, 100) && player.hitpoints == playerHp && opponent.hitpoints == opponentHp
                    && (color == null ? stepOutput.Count == 0 : stepOutput.SequenceEqual(new[] { ("log", expected, true) }) && lastStepLogColor == color),
                    "Laser miss changed original colors, visibility or damage: " + string.Join(", ", stepOutput) + " / " + lastStepLogColor);
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            player.Abilities?.RemoveAbilityByCommand("CommandAmbientLight");
            player.Abilities?.RemoveAbilityByCommand("CommandLase");
            projectile.SetValue(null, oldProjectile);
            TextConsole.ScrapBuffer = oldBuffer;
            Options.AbilityCooldownWarningAsMessage = oldOptions;
            Stat.Rnd = oldRandom;
            lightTarget = null;
            lastPopup = null;
            stepOutput.Clear();
        }
        System.Console.WriteLine("Light manipulation: original cooldown channels, singular and plural rounds, red and green misses, and no non-player miss log.");
    }
    private static bool CancelThrowTarget(string Message, ref DialogResult __result)
    {
        throwPrompt = Message;
        __result = DialogResult.Cancel;
        return false;
    }

    private static void VerifyThrowNotices(bool chinese, GameObject player, GameObject target, GameObject weapon)
    {
        var caller = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.PerformThrow));
        var patch = typeof(HallelujahJeff.QudZhWorkshopProbe.ThrowNoticePatch);
        var hit = AccessTools.DeclaredMethod(patch, "Hit");
        var actual = PatchProcessor.GetCurrentInstructions(caller);
        Check(actual.Count(op => op.Calls(hit)) == 3
            && actual.Count(op => op.Calls(AccessTools.DeclaredMethod(patch, "ConfirmSelf"))) == 1
            && actual.Count(op => op.LoadsConstant("LOC-000937")) == 1,
            "The original throw is missing a hit, impact or confirmation binding.");
        var test = new[] {
            (new[] { "You hit ", "the {{R|目标}}〔本轮〕", " with ", "your {{W|飞刀}}", " (x", "2", ") for ", "11", " damage!" },
                "你用你的{{W|飞刀}}击中了{{R|目标}}（×2），造成 11 点伤害！"),
            (new[] { "The {{M|守卫}} hits", " with ", "his {{W|飞刀}}", " (x", "1", ") for ", "0", " damage!" },
                "{{M|守卫}}用他的{{W|飞刀}}击中了你（×1），造成 0 点伤害！"),
            (new[] { "A {{M|守卫}} hits", " ", "the {{R|目标}}", " with ", "an {{W|飞刀}}", " (x", "0", ") for ", "0", " damage!" },
                "{{M|守卫}}用{{W|飞刀}}击中了{{R|目标}}（×0），造成 0 点伤害！"),
            (new[] { "You hit ", "yourself", " with ", "a {{W|飞刀}}", " (x", "3", ") for ", "6", " damage!" },
                "你用{{W|飞刀}}击中了自己（×3），造成 6 点伤害！"),
        };
        foreach (var (parts, expected) in test)
            Check((string)hit.Invoke(null, new object[] { parts }) == (chinese ? expected + StatusMark : string.Concat(parts)),
                "Throw rendering lost a role, color or original damage number.");

        var fixture = new Harmony("hallelujahjeff.qud.zh.throw.fixture");
        var originalBody = player.Body;
        var oldPronouns = PronounSet.DefaultPlayer;
        var body = new Body { ParentObject = player };
        body._Body = new BodyPart(body) { Type = "Thrown Weapon", _Equipped = weapon };
        try
        {
            fixture.Patch(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowYesNoCancel)),
                prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(CancelThrowTarget))));
            fixture.Patch(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowFail)),
                prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(CaptureConversationFailure))));
            fixture.Patch(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.IsVisible), Type.EmptyTypes),
                prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(FixtureArcVisibility))));
            player.Body = body;
            weapon.Physics._Equipped = player;
            lastPopup = null;
            Check(!Combat.ThrowWeapon(player, Weapons: Array.Empty<GameObject>()) && body._Body._Equipped == weapon
                && lastPopup == (chinese ? "你没有装备投掷武器。" + StatusMark : "You do not have a thrown weapon equipped."),
                "The original missing throwable branch changed its refusal or equipment: " + lastPopup);
            lastPopup = null;
            Check(!Combat.ThrowWeapon(target, Weapons: Array.Empty<GameObject>()) && lastPopup == null,
                "A non-player throwable refusal generated a player popup.");
            PronounSet.DefaultPlayer = new PronounSet(_Reflexive: "yourself");
            throwPrompt = null;
            Check(!player.PerformThrow(weapon, player.CurrentCell, player, Phase: 1) && weapon.EquippedOn() == body._Body
                && throwPrompt == (chinese ? "确定要瞄准自己吗？" + StatusMark : "Are you sure you want to target yourself?"),
                "Canceling the original self-throw changed equipment or its prompt: " + throwPrompt);
            stepOutput.Clear();
            weapon.Physics.DidXToY("hit", target, EndMark: "!", SubjectPossessedBy: player, UseVisibilityOf: target,
                ExpectMessage: HallelujahJeff.QudZhWorkshopProbe.NarrativeRoutePatch.Encode("LOC-000937"));
            Check(stepOutput.Count == 1 && (chinese ? ColorUtility.StripFormatting(stepOutput[0].Message)
                == "你的飞刀击中了尖刺！" + StatusMark : ColorUtility.StripFormatting(stepOutput[0].Message)
                .Equals("Your knife hits the spike trap!", StringComparison.OrdinalIgnoreCase)),
                "The original projectile impact lost its owner or target: " + string.Join(", ", stepOutput));
            target.Render.Visible = false;
            stepOutput.Clear();
            weapon.Physics.DidXToY("hit", target, EndMark: "!", SubjectPossessedBy: player, UseVisibilityOf: target,
                ExpectMessage: HallelujahJeff.QudZhWorkshopProbe.NarrativeRoutePatch.Encode("LOC-000937"));
            Check(stepOutput.Count == 0, "An invisible throw impact emitted a log line.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            player.Body = originalBody;
            weapon.Physics._Equipped = null;
            target.Render.Visible = true;
            PronounSet.DefaultPlayer = oldPronouns;
            lastPopup = null;
            stepOutput.Clear();
        }
        System.Console.WriteLine("Throw: original empty-equipment refusal, impact visibility, and canceled self-target passed; three hit bindings and four fragment samples.");
    }

    private static bool tonicAllows;
    private static bool TonicFixtureEvent(Event E, ref bool __result)
    {
        if (E.ID is not ("ApplyingTonic" or "ApplyTonic" or "Eating"))
            return true;
        foodFlow.Add(E.ID);
        __result = E.ID != "ApplyTonic" || tonicAllows;
        return false;
    }

    private static void VerifyTonicUse(bool chinese)
    {
        var caller = AccessTools.DeclaredMethod(typeof(Tonic), nameof(Tonic.HandleEvent), new[] { typeof(InventoryActionEvent) });
        var adapter = AccessTools.DeclaredMethod(typeof(HallelujahJeff.QudZhWorkshopProbe.TonicUseNoticePatch), "Use");
        var staged = PatchProcessor.GetCurrentInstructions(caller);
        Check(staged.Count(op => op.Calls(adapter)) == 1 && staged.Count(op => op.LoadsConstant("LOC-004119")) == 1,
            "The original tonic-use log or established directed tonic route is unbound.");
        var fixture = new Harmony("hallelujahjeff.qud.zh.tonic.fixture");
        var witness = new GameObject { Render = new Render { DisplayName = chinese ? "{{Y|旅伴}}〔本轮〕" : "{{Y|companion}}" }, GenderName = "neuter" };
        witness.Physics = new Physics { ParentObject = witness };
        witness.SetBlueprint(new GameObjectBlueprint { Name = "Tonic fixture companion", Tags = new Dictionary<string, string>() });
        witness.AddPart(new Stomach { ParentObject = witness }, DoRegistration: false);
        GC.SuppressFinalize(witness);
        var oldPlayer = XRL.The.Game.Player._Body;
        var oldSeen = XRL.The.Game.BlueprintsSeen;
        var oldUnderstanding = Examiner.UnderstandingTable;
        void Prefix(MethodInfo method, string hook) => fixture.Patch(method,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), hook)));
        try
        {
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.FireEvent), new[] { typeof(Event) }), nameof(TonicFixtureEvent));
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.IsVisible), Type.EmptyTypes), nameof(FixtureArcVisibility));
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.PlayWorldOrUISound)), nameof(SkipConsumedUi));
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Destroy)), nameof(FoodDestroy));
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.UseEnergy),
                new[] { typeof(int), typeof(string), typeof(string), typeof(int?), typeof(bool) }), nameof(FoodEnergy));
            XRL.The.Game.BlueprintsSeen = new HashSet<string>();
            Examiner.ResetGlobals();
            foreach (var (eat, visible, accepted, command, identify, isPlayer) in new[] {
                (true, true, true, "Apply", false, false), (false, true, true, "Apply", false, false), (false, false, true, "Apply", false, false),
                (false, true, false, "Apply", false, false), (false, true, true, "ApplyExternally", false, false),
                (false, true, true, "Apply", true, false), (false, true, true, "Apply", false, true),
            })
            {
                XRL.The.Game.Player._Body = isPlayer ? witness : oldPlayer;
                witness.Render.Visible = visible;
                tonicAllows = accepted;
                foodFlow.Clear();
                stepOutput.Clear();
                lastPopup = null;
                string name = chinese ? "{{C|补剂}}" + (identify ? "" : "〔本轮〕") : "{{C|tonic}}";
                var item = new GameObject { Render = new Render { DisplayName = name }, GenderName = "neuter" };
                item.Physics = new Physics { ParentObject = item };
                item.SetBlueprint(new GameObjectBlueprint { Name = "Fixture tonic", Tags = new Dictionary<string, string>() });
                GC.SuppressFinalize(item);
                var examiner = new Examiner { ParentObject = item, Complexity = 1, EpistemicStatus = 0, KeepTile = true };
                if (identify)
                    item.AddPart(examiner, DoRegistration: false);
                if (eat)
                    item.AddPart(new Stacker { ParentObject = item, StackCount = 3 }, DoRegistration: false);
                var tonic = new Tonic { ParentObject = item, Eat = eat, CausesOverdose = false };
                tonic.HandleEvent(new InventoryActionEvent { Actor = witness, Item = item, ObjectTarget = witness, Command = command });
                var expected = accepted ? eat ? new[] { "ApplyingTonic", "ApplyTonic", "Eating", "energy", "destroy" }
                    : new[] { "ApplyingTonic", "ApplyTonic", "destroy" } : new[] { "ApplyingTonic", "ApplyTonic" };
                Check(foodFlow.SequenceEqual(expected), "Tonic use changed consume order, item destruction or energy: " + string.Join(",", foodFlow));
                bool emitted = visible && accepted && !isPlayer && command == "Apply";
                Check(stepOutput.Count == (emitted ? 1 : 0), "Tonic use changed its original success/visibility conditions.");
                if (emitted)
                {
                    string expectedText = chinese ? "旅伴" + (eat ? "吃下了" : "施用了") + "补剂。" + StatusMark
                        : "The companion " + (eat ? "eats" : "applies") + " a tonic.";
                    Check(ColorUtility.StripFormatting(stepOutput[0].Message).Equals(expectedText, StringComparison.OrdinalIgnoreCase)
                        && stepOutput[0].Message.Contains(chinese ? "{{C|补剂}}" : "{{C|tonic}}"),
                        "The original tonic log lost its actor, item or color: " + stepOutput[0].Message);
                }
                if (identify)
                    Check(item.Understood() && item.BlueprintSeen() && lastPopup != null
                        && ColorUtility.StripFormatting(lastPopup) == (chinese ? "你记住了辨认补剂的特征。"
                            : "You commit the distinguishing characteristics of the tonic to memory."),
                        "The original tonic identification lost knowledge state or its native Chinese template: " + lastPopup);
                else
                    Check(lastPopup == null, "An already known tonic unexpectedly opened an identification popup.");
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            XRL.The.Game.Player._Body = oldPlayer;
            XRL.The.Game.BlueprintsSeen = oldSeen;
            Examiner.UnderstandingTable = oldUnderstanding;
            stepOutput.Clear();
        }
        System.Console.WriteLine("Tonic: seven original apply/eat, single stack name, player/observer, hidden, rejected, external use and native identification cases.");
    }

    private static Cell tonicChoice;
    private static Queue<GameObject> tonicTargets;
    private static readonly List<(bool IgnoreFlight, int IgnorePhase)> tonicQueries = new();
    private static string tonicLabel;
    private static bool tonicPermitted;

    private static bool TonicPick(string Label, ref Cell __result)
    {
        tonicLabel = Label;
        __result = tonicChoice;
        return false;
    }

    private static bool TonicTarget(bool IgnoreFlight, int Phase, ref GameObject __result)
    {
        tonicQueries.Add((IgnoreFlight, Phase));
        Check(tonicTargets.Count > 0, "Tonic targeting made an unexpected lookup.");
        __result = tonicTargets.Dequeue();
        return false;
    }

    private static bool TonicPermission(Event E, ref bool __result)
    {
        if (E.ID != "CanApplyTonic")
            return true;
        __result = tonicPermitted;
        return false;
    }

    private static void VerifyTonicTargeting(bool chinese, XRLCore core)
    {
        var caller = AccessTools.DeclaredMethod(typeof(Tonic), nameof(Tonic.HandleEvent), new[] { typeof(InventoryActionEvent) });
        var patch = typeof(HallelujahJeff.QudZhWorkshopProbe.TonicUseNoticePatch);
        var code = PatchProcessor.GetCurrentInstructions(caller);
        foreach (var (name, count) in new[] { ("Condition", 6), ("Reach", 2), ("Selection", 4), ("RefuseFood", 1) })
        {
            int actual = code.Count(op => op.Calls(AccessTools.DeclaredMethod(patch, name)));
            Check(actual == count, $"Tonic-target display binding {name} has {actual} of {count} outlets.");
        }
        var robotCaller = AccessTools.DeclaredMethod(typeof(Robot), nameof(Robot.FireEvent), new[] { typeof(Event) });
        Check(PatchProcessor.GetCurrentInstructions(robotCaller).Count(op => op.Calls(AccessTools.DeclaredMethod(patch, "Immune"))) == 1,
            "The robot's original tonic immunity output is unbound.");
        var fixture = new Harmony("hallelujahjeff.qud.zh.tonic-target.fixture");
        var previous = core.Game.Player._Body;
        var zone = new Zone(10, 10) { ZoneID = "JoppaWorld.1.1.1.1.10" };
        GameObject Object(string blueprint, string name, int x)
        {
            var obj = new GameObject { Render = new Render { DisplayName = name, Visible = true }, GenderName = "neuter" };
            obj.SetBlueprint(new GameObjectBlueprint { Name = blueprint, Tags = new Dictionary<string, string>() });
            obj.Physics = new Physics { ParentObject = obj, _CurrentCell = zone.GetCell(x, 4) };
            GC.SuppressFinalize(obj);
            return obj;
        }
        var actor = Object("Fixture tonic user", chinese ? "旅人" : "traveler", 4);
        var recipient = Object("Fixture tonic recipient", chinese ? "{{Y|靶子}}〔本轮〕" : "{{Y|Target}}", 5);
        recipient.SetIntProperty("ProperNoun", 1);
        void Prefix(MethodInfo method, string hook) => fixture.Patch(method,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), hook)));
        try
        {
            core.Game.Player._Body = actor;
            Prefix(AccessTools.DeclaredMethod(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.PickDirection),
                new[] { typeof(bool), typeof(string), typeof(GameObject) }), nameof(TonicPick));
            Prefix(AccessTools.DeclaredMethod(typeof(Cell), nameof(Cell.GetCombatTarget), new[] {
                typeof(GameObject), typeof(bool), typeof(bool), typeof(bool), typeof(int), typeof(GameObject), typeof(GameObject),
                typeof(GameObject), typeof(GameObject), typeof(List<GameObject>), typeof(bool), typeof(bool), typeof(Predicate<GameObject>),
            }), nameof(TonicTarget));
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.FireEvent), new[] { typeof(Event) }), nameof(TonicPermission));
            string Plain(string text) => ColorUtility.StripFormatting(text);
            void Run(bool eat, string expectedZh, string expectedEn, GameObject[] targets = null, string command = "ApplyTo",
                string condition = "", bool select = true, bool permitted = true)
            {
                lastPopup = tonicLabel = null;
                stepOutput.Clear();
                tonicQueries.Clear();
                tonicTargets = new Queue<GameObject>(targets ?? Array.Empty<GameObject>());
                tonicChoice = select ? zone.GetCell(5, 4) : null;
                tonicPermitted = permitted;
                var item = Object("Tonic target fixture", chinese ? "{{C|药剂}}〔本轮〕" : "{{C|tonic}}", 4);
                item.AddPart(new Stacker { ParentObject = item, StackCount = 3 }, DoRegistration: false);
                if (condition == "broken") item.Effects.Add(new Broken { Object = item });
                if (condition == "rusted") item.Effects.Add(new Rusted { Object = item });
                if (!chinese && condition.Length != 0) expectedEn = Plain(item.Itis) + " " + condition + "...";
                var tonic = new Tonic { ParentObject = item, Eat = eat, CausesOverdose = false };
                bool ran = tonic.HandleEvent(new InventoryActionEvent { Command = command, Actor = actor, Item = item });
                string expected = chinese && expectedZh != null ? expectedZh + StatusMark : expectedEn;
                Check(!ran && stepOutput.Count == 0 && item.Count == 3 && tonicTargets.Count == 0
                    && (lastPopup == null ? null : Plain(lastPopup)) == expected && (lastPopup == null || !lastPopupLogged),
                    "Tonic targeting changed its failure, channel, stack or recipient: " + lastPopup + " / " + expected);
                bool picked = command == "ApplyTo" && condition.Length == 0;
                Check((tonicLabel == null ? null : Plain(tonicLabel)) == (picked
                    ? chinese ? "请选择药剂的使用对象" + StatusMark : "Apply tonic" : null), "Wrong original tonic targeting label: " + tonicLabel);
                var order = new[] { (false, 0), (true, 5), (true, 0) };
                Check(tonicQueries.SequenceEqual(order.Take(targets?.Length ?? 0)), "Tonic targeting changed the original phase/flight lookup order.");
            }
            Run(true, "你无法服食药剂。", "You are unable to consume tonics.", command: "Apply");
            foreach (string command in new[] { "Apply", "ApplyTo" })
            {
                Run(false, "药剂已损坏……", null, command: command, condition: "broken");
                Run(false, "药剂已锈蚀……", null, command: command, condition: "rusted");
            }
            Run(false, null, null, select: false);
            Run(false, "那里没有可施用药剂的目标。", "There is no one there you can apply the tonic to.", new GameObject[] { null, null });
            Run(true, "那里没有人能服用药剂。", "There is no one there you can feed the tonic to.", new GameObject[] { null, null });
            Run(false, "你和靶子不处于同一相位。", "You are out of phase with Target.", new[] { null, recipient, null });
            Run(false, "你够不到靶子。", "You cannot reach Target.", new[] { null, recipient, recipient });
            Run(true, "要自己服用药剂，请选择「进食」。", "If you want to eat the tonic " + actor.itself
                + ", you can do so through the eat action.", new[] { actor });
            Run(false, "要给自己使用药剂，请选择「施加」。", "If you want to apply the tonic to " + actor.itself
                + ", you can do so through the apply action.", new[] { actor });
            Run(true, "靶子不愿服用药剂。", "Target does not want to consume the tonic.", new[] { recipient });
            Run(false, "靶子拒绝接受药剂。你得把药剂当作武器装备，再用它发动攻击。",
                "Target does not want the tonic applied to " + recipient.them + ". You'll need to equip them as a weapon and attack with them.", new[] { recipient });
            Run(false, null, null, new[] { recipient }, permitted: false);
            var robot = new Robot { ParentObject = recipient };
            var dose = Object("Fixture robot dose", chinese ? "{{C|药剂}}〔本轮〕" : "{{C|tonic}}", 4);
            foreach (string id in new[] { "ApplyingTonic", "CanApplyTonic" })
            foreach (bool show in new[] { false, true })
            {
                lastPopup = null;
                var request = Event.New(id).SetParameter("Actor", actor).SetParameter("Subject", recipient).SetParameter("Tonic", dose)
                    .SetFlag("ShowMessage", show);
                Check(!robot.FireEvent(request) && (lastPopup == null ? null : Plain(lastPopup)) == (show ? chinese
                    ? "靶子是机器人，不受药剂影响。" + StatusMark : "Target is robotic and cannot be affected by the tonic." : null)
                    && (lastPopup == null || !lastPopupLogged), "Robot tonic immunity changed its rejection or popup: " + lastPopup);
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            core.Game.Player._Body = previous;
            tonicChoice = null;
            tonicTargets = null;
            stepOutput.Clear();
        }
        System.Console.WriteLine("Tonic targeting: fifteen original picker/failure cases and four robot immunity cases, preserving phase, flight, inventory and popup behavior.");
    }

    private static GameObject defaultDamageFixtureTarget;

    private static bool DefaultDamageFixtureEvent(GameObject __instance, Event E, ref bool __result)
    {
        if (__instance != defaultDamageFixtureTarget || E.ID != "TakeDamage")
            return true;
        Check(E.GetStringParameter("Message") == "from %t attack.", "The default damage producer changed its raw event message.");
        __result = __instance.Physics.ProcessTakeDamage(E);
        return false;
    }

    private static void VerifyDamageBranches(bool chinese, GameObject player, GameObject hazard)
    {
        const string attack = "from %t attack.";
        const string stab = "from %t impalement.";
        void Hit(string raw, int amount, GameObject victim, GameObject source, string damageType,
            bool fragment, bool silent, string zh, string english, bool ignoreVisibility = true, string attributes = "Bludgeoning",
            GameObject objectSource = null, GameObject perspective = null)
        {
            var damage = new Damage(amount);
            damage.AddAttributes(attributes + " IgnoreResist");
            string reason = "Original death reason fixture.";
            var request = Event.New("TakeDamage").SetParameter("Damage", damage).SetParameter("Message", raw)
                .SetParameter("DeathReason", reason).SetParameter("ThirdPersonDeathReason", "The fixture died.")
                .SetParameter("Owner", source).SetParameter("Attacker", source).SetParameter("ShowDamageType", damageType)
                .SetParameter("Source", objectSource).SetParameter("Perspective", perspective)
                .SetFlag("IgnoreVisibility", ignoreVisibility).SetFlag("NoSetTarget", true).SetFlag("NoDamageMessage", fragment)
                .SetFlag("ShowForInanimate", !victim.IsPlayer()).SetFlag("SilentIfNoDamage", silent);
            int before = victim.hitpoints;
            stepOutput.Clear();
            Check(victim.Physics.ProcessTakeDamage(request), "The stock damage event was rejected.");
            string actual = stepOutput.Count == 1 ? stepOutput[0].Message : null;
            string expected = chinese ? zh == null ? null : zh + StatusMark : english;
            Check(stepOutput.Count == (expected == null ? 0 : 1)
                && (actual == null || ColorUtility.StripFormatting(actual) == ColorUtility.StripFormatting(expected)),
                "Unexpected damage channel or text: " + actual + " / " + expected);
            if (actual != null && expected.Contains("{{icy|", StringComparison.Ordinal))
                Check(actual.Contains(chinese ? "{{icy|寒冷伤害}}" : "{{icy|cold damage}}"), "Damage type color was lost: " + actual);
            if (actual != null && expected.Contains("{{Y|(", StringComparison.Ordinal))
                Check(actual.Contains(chinese ? "{{Y|(×12)}}" : "{{Y|(x12)}}"), "The falling-rock penetration color was lost: " + actual);
            Check(victim.hitpoints == before - amount && request.GetStringParameter("Message") == raw
                && (amount == 0 || victim.Physics.LastDeathReason == reason), "The notice changed raw damage, HP or the stored death reason.");
        }
        Hit(attack, 1, player, null, "damage", false, false, "你因攻击受到1点伤害。", "You take 1 damage from the attack.");
        Hit(attack, 0, player, hazard, "damage", false, false, "你因尖刺的攻击没有受到伤害。", "You take no damage from the spike trap's attack.");
        Hit(attack, 0, player, player, "damage", true, false, "受到了自己的攻击。", "from your attack.");
        Hit(attack, 0, player, hazard, "damage", false, true, null, null);
        Hit(attack, 2, player, hazard, "{{icy|cold damage}}", false, false,
            "你因尖刺的攻击受到2点{{icy|寒冷伤害}}。", "You take 2 {{icy|cold damage}} from the spike trap's attack.");
        Hit(stab, 3, hazard, player, "damage", false, false, "尖刺因你的穿刺受到3点伤害。", "The spike trap takes 3 damage from your impalement.");
        int playerPenalty = player.GetStat("Hitpoints").Penalty;
        int hazardPenalty = hazard.GetStat("Hitpoints").Penalty;
        Hit("from %t spores!", 1, player, hazard, "damage", false, false, "你因尖刺的孢子受到1点伤害。",
            "You take 1 damage from the spike trap's spores!", attributes: "Poison Gas Fungal Spores Unavoidable");
        Hit("from %t adrenal stress!", 1, player, player, "damage", false, false, "你因肾上腺压力受到1点伤害。",
            "You take 1 damage from your adrenal stress!", attributes: "Metabolic Unavoidable");
        Hit("being run over by %O.", 0, hazard, player, "damage", false, false, "尖刺因遭你碾压没有受到伤害。",
            "The spike trap takes no damage being run over by you.");
        Hit("from %t projectile.", 0, player, null, "damage", false, false, "你没有因投射物受到伤害。",
            "You take no damage from the projectile.");
        Hit(chinese ? "来自 %t 的崩解！" : "from %t disintegration!", 0, player, hazard, "damage", true, false,
            "，源于尖刺的崩解。", "from the spike trap's disintegration!", attributes: "Disintegration");
        Hit("from %t stunning force!", 0, player, player, "damage", false, false, "你没有因自己的震慑冲击受到伤害。",
            "You take no damage from your stunning force!", attributes: "Concussion");
        Hit("from the cumulative trauma of %t mental assault!", 1, hazard, player, "damage", false, false,
            "尖刺因你的精神攻击累积的创伤受到1点伤害。", "The spike trap takes 1 damage from the cumulative trauma of your mental assault!",
            attributes: "Mental Psionic Unavoidable");
        var equipment = CookbookObject("DamageSourceFixture", chinese ? "{{G|齿轮}}" : "{{G|gear}}");
        var contents = equipment.AddPart(new DamageContents(), DoRegistration: false);
        string contentsCause = "from " + equipment.t() + ".";
        Hit(contentsCause, 0, player, null, "damage", false, false, "你没有因{{G|齿轮}}受到伤害。", "You take no damage " + contentsCause,
            objectSource: equipment, perspective: equipment);
        equipment.RemovePart(contents);
        equipment.AddPart(new ElementalDamage(), DoRegistration: false);
        string elementalCause = "from " + hazard.poss(equipment) + ".";
        Hit(elementalCause, 1, player, hazard, "{{icy|cold damage}}", false, false,
            "你因尖刺的{{G|齿轮}}受到1点{{icy|寒冷伤害}}。", "You take 1 {{icy|cold damage}} " + elementalCause,
            attributes: "Cold", objectSource: equipment);
        var engulfing = AccessTools.DeclaredMethod(typeof(Engulfing), nameof(Engulfing.PerformDamage));
        var engulfingSource = AccessTools.DeclaredMethod(typeof(EnclosureDamageSourcePatch), "Source");
        Check(PatchProcessor.GetCurrentInstructions(engulfing).Count(op => op.Calls(engulfingSource)) == 1,
            "Swallowing damage did not join the stock enclosure text route.");
        player.GetStat("Hitpoints").Penalty = playerPenalty;
        hazard.GetStat("Hitpoints").Penalty = hazardPenalty;
        Hit("from %t shrapnel.", 2, player, hazard, "damage", false, false,
            "你因尖刺的破片受到2点伤害。", "You take 2 damage from the spike trap's shrapnel.");
        const string rocks = "from falling rocks! {{Y|(x12)}}";
        Hit(rocks, 3, player, null, "damage", false, false, "你因落石受到3点伤害！ {{Y|(×12)}}", "You take 3 damage " + rocks);
        Hit(rocks, 0, player, null, "damage", false, false, "你没有因落石受到伤害！ {{Y|(×12)}}", "You take no damage " + rocks);
        Hit(rocks, 3, player, null, "damage", true, false, "，源于落石！ {{Y|(×12)}}", rocks);
        Hit(rocks, 0, player, null, "damage", false, true, null, null);
        const string passage = "from %t passage!";
        Hit(passage, 3, player, hazard, "crushing damage", false, false,
            "你因尖刺的穿行冲撞受到3点碾压伤害！", "You take 3 crushing damage from the spike trap's passage!");
        Hit(passage, 0, player, hazard, "damage", false, false,
            "你没有因尖刺的穿行冲撞受到伤害！", "You take no damage from the spike trap's passage!");
        Hit(passage, 3, hazard, player, "damage", true, false, "，源于你的穿行冲撞！", "from your passage!");
        Hit(passage, 0, player, hazard, "damage", false, true, null, null);
        foreach (var (kind, label, attributes) in new[] { ("cryokinesis", "控冰术", "Ice Cold"), ("pyrokinesis", "控火术", "Heat Fire") })
        {
            string raw = "from %t " + kind + "!";
            Hit(raw, 1, player, null, "damage", false, false, "你因" + label + "受到1点伤害！",
                "You take 1 damage from the " + kind + "!", attributes: attributes);
            Hit(raw, 0, player, hazard, "damage", false, false, "你没有因尖刺的" + label + "受到伤害！",
                "You take no damage from the spike trap's " + kind + "!", attributes: attributes);
            Hit(raw, 1, hazard, player, "damage", true, false, "，源于你的" + label + "！",
                "from your " + kind + "!", attributes: attributes);
            Hit(raw, 0, player, hazard, "damage", false, true, null, null, attributes: attributes);
        }
        foreach (var (raw, label) in new[] {
            ("from {{G|acid}}!", "接触{{G|酸液}}"), ("from {{G|drinking acid}}!", "饮下{{G|酸液}}"),
            ("from {{K|drinking asphalt}}!", "饮下{{K|沥青}}"), ("from {{lava|drinking lava}}!", "饮下{{lava|熔岩}}"),
        })
        {
            Hit(raw, 12, player, hazard, "damage", false, false, "你因" + label + "受到12点伤害！", "You take 12 damage " + raw);
            Hit(raw, 0, hazard, player, "damage", false, false, "尖刺没有因" + label + "受到伤害！", "The spike trap takes no damage " + raw);
            Hit(raw, 3, player, hazard, "damage", true, false, "，源于" + label + "！", raw);
            Hit(raw, 0, player, hazard, "damage", false, true, null, null);
        }
        foreach (var (raw, label) in new[] {
            ("freezing weapon", "冰冻武器"), ("freezing effect", "冰冻效果"), ("freeze", "冰冻吐息"),
        })
        {
            string stock = "from %t " + raw + "!";
            Hit(stock, 1, player, null, "damage", false, false, "你因" + label + "受到1点{{icy|寒冷伤害}}！",
                "You take 1 damage from the " + raw + "!", attributes: "Cold");
            Hit(stock, 0, player, hazard, "damage", false, false, "你没有因尖刺的" + label + "受到伤害！",
                "You take no damage from the spike trap's " + raw + "!", attributes: "Cold");
            Hit(stock, 1, player, player, "damage", true, false, "源于自己的" + label + "！",
                "from your " + raw + "!", attributes: "Cold");
        }
        const string enclosureRaw = "from %O!";
        string enclosureSource = chinese ? HallelujahJeff.QudZhWorkshopProbe.EnclosureDamageSourcePatch.Message : enclosureRaw;
        Hit(enclosureSource, 2, player, hazard, "{{icy|cold damage}}", false, false, "你因尖刺受到2点{{icy|寒冷伤害}}。",
            "You take 2 {{icy|cold damage}} from the spike trap!");
        Hit(enclosureSource, 0, player, hazard, "damage", false, false, "你因尖刺没有受到伤害。",
            "You take no damage from the spike trap!");
        Hit(enclosureSource, 2, player, null, "damage", false, false, "你受到2点伤害。", "You take 2 damage from %O!");
        Hit(enclosureSource, 0, player, null, "damage", false, false, "你没有受到伤害。", "You take no damage from %O!");
        Hit(enclosureSource, 2, hazard, player, "damage", true, false, "，源于你！", "from you!");
        Hit(enclosureSource, 1, player, null, "damage", true, false, "，伤害来源不明！", "from %O!");
        Hit(enclosureSource, 2, player, player, "damage", false, false, "你因自己受到2点伤害。",
            "You take 2 damage from you!");
        Hit(enclosureSource, 0, player, hazard, "damage", false, true, null, null);
        var sittingEvent = AccessTools.DeclaredMethod(typeof(Sitting), nameof(Sitting.HandleEvent), new[] { typeof(EndTurnEvent) });
        var sittingSource = AccessTools.Method(typeof(HallelujahJeff.QudZhWorkshopProbe.SittingDamageSourcePatch), "Source");
        Check(PatchProcessor.GetCurrentInstructions(sittingEvent).Count(op => op.Calls(sittingSource)) == 1,
            "The sitting damage source did not bind to the original tick.");
        string sittingDamage = (string)sittingSource.Invoke(null, null);
        Hit(sittingDamage, 2, player, hazard, "{{icy|cold damage}}", false, false, "你因坐在原地受到2点{{icy|寒冷伤害}}。",
            "You take 2 {{icy|cold damage}} from the spike trap!");
        Hit(sittingDamage, 0, player, hazard, "damage", false, false, "你因坐在原地没有受到伤害。",
            "You take no damage from the spike trap!");
        Hit(sittingDamage, 1, player, hazard, "damage", true, false, "，源于坐姿！", "from the spike trap!");
        Hit("from sitting!", 2, player, null, "damage", false, false, "你因坐在原地受到2点伤害。", "You take 2 damage from sitting!");
        Hit("from sitting!", 0, player, null, "damage", false, false, "你因坐在原地没有受到伤害。", "You take no damage from sitting!");
        Hit("from sitting!", 1, player, null, "damage", true, false, "，源于坐姿！", "from sitting!");
        hazard.Render.Visible = false;
        Hit(enclosureSource, 1, hazard, null, "damage", false, false, null, null, ignoreVisibility: false);
        Hit(attack, 1, hazard, null, "damage", false, false, null, null, ignoreVisibility: false);
        hazard.Render.Visible = true;

        var fixture = new Harmony("hallelujahjeff.qud.zh.default-damage.fixture");
        fixture.Patch(AccessTools.Method(typeof(GameObject), nameof(GameObject.FireEvent), new[] { typeof(Event) }),
            prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), nameof(DefaultDamageFixtureEvent))));
        fixture.Patch(AccessTools.Method(typeof(Damage), nameof(Damage.PlaySound)),
            prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), nameof(SkipConsumedUi))));
        try
        {
            foreach (var (victim, source, amount, zh, fallback) in new[] {
                (player, hazard, 1, "你因尖刺的攻击受到1点伤害。", "You take 1 damage from the spike trap's attack."),
                (hazard, player, 0, "尖刺因你的攻击没有受到伤害。", "The spike trap takes no damage from your attack."),
            })
            {
                defaultDamageFixtureTarget = victim;
                int before = victim.hitpoints;
                stepOutput.Clear();
                Check(victim.TakeDamage(amount, (System.Text.StringBuilder)null, Attributes: "Bludgeoning IgnoreResist", Owner: source,
                    Attacker: source, IgnoreVisibility: true, ShowForInanimate: true) && victim.hitpoints == before - amount,
                    "The original default damage overload changed the damage result.");
                string expected = chinese ? zh + StatusMark : fallback;
                Check(stepOutput.Count == 1 && ColorUtility.StripFormatting(stepOutput[0].Message) == expected,
                    "The default attack did not reach the correct player or observer log: " + string.Join(" / ", stepOutput));
            }
            defaultDamageFixtureTarget = null;
            fixture.Patch(AccessTools.Method(typeof(GameObject), nameof(GameObject.FireEvent), new[] { typeof(Event) }),
                prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), nameof(CaptureImpactDamage))));
            var enclosure = new Enclosing { ParentObject = hazard, Damage = "2", DamageAttributes = "Bludgeoning IgnoreResist",
                DamageBloodSplatterChance = 0 };
            var swallow = new Engulfing { ParentObject = hazard, Damage = enclosure.Damage, DamageAttributes = enclosure.DamageAttributes,
                DamageBloodSplatterChance = 0 };
            var health = player.GetStat("Hitpoints");
            int penalty = health.Penalty;
            foreach (var perform in new Func<GameObject, bool>[] { enclosure.PerformDamage, swallow.PerformDamage })
            {
                health.Penalty = penalty;
                int beforeEnclosure = player.hitpoints;
                stepOutput.Clear();
                impactRequests.Clear();
                Check(perform(player) && player.hitpoints == beforeEnclosure - 2, "The native enclosure roll or HP change failed.");
                var e = impactRequests.Single().Event;
                Check(e.GetParameter<Damage>("Damage").Amount == 2 && e.GetGameObjectParameter("Owner") == hazard
                    && e.GetStringParameter("Message") == enclosureRaw
                    && (!chinese || ReferenceEquals(e.GetStringParameter("Message"), enclosureSource)),
                    "The native enclosure damage message or owner was changed.");
                Check(ColorUtility.StripFormatting(stepOutput.Single().Message)
                    == (chinese ? "你因尖刺受到2点伤害。" + StatusMark : "You take 2 damage from the spike trap!"),
                    "The native enclosure or swallowing event missed the original display sink.");
            }
        }
        finally
        {
            defaultDamageFixtureTarget = null;
            impactRequests.Clear();
            fixture.UnpatchAll(fixture.Id);
        }
        System.Console.WriteLine("Default damage: original StringBuilder overload, raw event and both player and observer display sites verified.");
        System.Console.WriteLine("Enclosure damage: native source, all six frames, self/source names, visibility, raw event and HP passed.");
        System.Console.WriteLine("Reviewed damage causes: nine legacy producers, three message shapes, source names, and native swallowing damage passed.");
    }

    private static GameObject liquidDamageTarget;
    private static Event liquidDamageRequest;
    private static List<string> coldDamageCalls;
    private static bool coldDamagePowered;
    private static bool RouteLiquidDamage(GameObject __instance, Event E, ref bool __result)
    {
        if (__instance != liquidDamageTarget || E.ID != "TakeDamage")
            return true;
        liquidDamageRequest = E;
        coldDamageCalls?.Add("damage");
        __result = __instance.Physics.ProcessTakeDamage(E);
        return false;
    }

    private static GameObject fabricationFixtureProduct;
    private static int fabricationTransfers;

    private static bool CreateFabricationFixture(ref GameObject __result)
    {
        __result = fabricationFixtureProduct;
        return false;
    }

    private static bool RecordFabricationTransfer(GameObject Object, ref bool __result)
    {
        Check(Object == fabricationFixtureProduct && stepOutput.Count == 0, "The original product transfer moved past the fabrication log.");
        fabricationTransfers++;
        __result = true;
        return false;
    }

    private static void VerifyFabricationOutput(bool chinese, GameObject actor)
    {
        var activate = AccessTools.DeclaredMethod(typeof(FabricateFromSelf), "Activate");
        var code = PatchProcessor.GetCurrentInstructions(activate);
        foreach (string name in new[] { nameof(FabricationNoticePatch.Present), nameof(FabricationNoticePatch.BindDamage) })
            Check(code.Count(op => op.Calls(AccessTools.DeclaredMethod(typeof(FabricationNoticePatch), name))) == 1,
                "Missing original fabrication binding: " + name);

        var fixture = new Harmony("hallelujahjeff.qud.zh.fabrication.fixture");
        void Hook(MethodBase method, string name)
            => fixture.Patch(method, prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), name)));
        var original = PatchProcessor.GetOriginalInstructions(activate).Select(op => op.operand).OfType<MethodInfo>().Distinct().ToArray();
        var health = actor.GetStat("Hitpoints");
        int penalty = health.Penalty;
        try
        {
            Hook(original.Single(method => method.Name == nameof(GameObject.CreateUnmodified)), nameof(CreateFabricationFixture));
            Hook(original.Single(method => method.Name == nameof(GameObject.ReceiveObject)), nameof(RecordFabricationTransfer));
            Hook(original.Single(method => method.Name == "Visible"), nameof(DefibReady));
            Hook(original.Single(method => method.Name == "IsDisabled"), nameof(DefibReady));
            Hook(original.Single(method => method.Name == nameof(GameObject.PlayWorldSound)), nameof(SkipConsumedUi));
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.FireEvent), new[] { typeof(Event) }), nameof(RouteLiquidDamage));
            Hook(AccessTools.DeclaredMethod(typeof(Damage), nameof(Damage.PlaySound)), nameof(SkipConsumedUi));
            var sample = AccessTools.Field(typeof(FabricateFromSelf), "_Sample");
            var abilityName = AccessTools.PropertyGetter(typeof(FabricateFromSelf), "AbilityDisplayName");
            var initialize = AccessTools.DeclaredMethod(typeof(FabricateFromSelf), nameof(FabricateFromSelf.Initialize));
            Check(PatchProcessor.GetOriginalInstructions(initialize).Any(op => op.Calls(abilityName)),
                "The stock ability does not read the fabrication display name.");
            foreach (var (verb, material, count, cost) in new[] {
                ("excavate", (string)null, 1, 1), ("excavate", (string)null, 2, 1),
                ("fabricate", "debris and scraps", 3, 0),
            })
            {
                health.Penalty = 0;
                fabricationFixtureProduct = CookbookObject("FabricationFixture", chinese ? "{{G|石块}}" : "{{G|stone}}");
                fabricationFixtureProduct.GenderName = "neuter";
                fabricationTransfers = 0;
                liquidDamageTarget = actor;
                liquidDamageRequest = null;
                stepOutput.Clear();
                var part = new FabricateFromSelf { ParentObject = actor, FabricateBlueprint = "FabricationFixture",
                    FabricateVerb = verb, FabricateAlternateSource = material, ChargeUse = 0, EnergyCost = 0, Cooldown = "",
                    BatchSize = count.ToString(), HitpointsPer = cost.ToString() };
                sample.SetValue(part, fabricationFixtureProduct);
                string title = ColorUtility.StripFormatting((string)abilityName.Invoke(part, null));
                Check(chinese ? title == "制造石块" + StatusMark : title == "Fabricate stones",
                    "The native fabrication ability name lost its localized product or English plural: " + title);
                int before = actor.hitpoints;
                Check((bool)activate.Invoke(part, new object[] { true }) && fabricationTransfers == count
                    && actor.hitpoints == before - count * cost, "Fabrication changed original output quantity or HP cost.");
                Check(stepOutput.Count == (cost == 0 ? 1 : 2), "Fabrication changed the original log count or order.");
                string first = ColorUtility.StripFormatting(stepOutput[0].Message);
                string zh = verb == "excavate" ? "你从身上挖出" + count + "件石块。" : "你用残骸与碎屑制造出" + count + "件石块。";
                Check(chinese ? first == zh + StatusMark : first.StartsWith(verb == "excavate" ? "You excavate " : "You fabricate "),
                    "The fabrication log lost the original action, source or product: " + first);
                if (cost > 0)
                {
                    Check(liquidDamageRequest.GetGameObjectParameter("Owner") == actor
                        && liquidDamageRequest.GetParameter<Damage>("Damage").HasAttribute("Fabrication"),
                        "Fabrication changed its original damage owner or category.");
                    string damage = ColorUtility.StripFormatting(stepOutput[1].Message);
                    Check(chinese ? damage == "你因将自身用作原料受到" + count + "点伤害。" + StatusMark
                        : damage == "You take " + count + " damage from using " + actor.GetPronounProvider().PossessiveAdjective + " body as raw materials.",
                        "Fabrication damage lost its stock display: " + damage);
                }
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            health.Penalty = penalty;
            fabricationFixtureProduct = null;
            liquidDamageTarget = null;
            liquidDamageRequest = null;
            stepOutput.Clear();
        }
        System.Console.WriteLine("Fabrication: stock transfer order, one and multiple items, both material routes, HP damage and English fallback.");
    }

    private static bool FixtureLiquidDamageExposure(ref int __result)
    {
        __result = 24000;
        return false;
    }

    private static void VerifyLiquidDamageProducers(bool chinese, string stock, string workshop, GameObject player, GameObject source)
    {
        var original = XElement.Load(Path.Combine(stock, "Liquids.xml"));
        var overlay = XElement.Load(Path.Combine(workshop, "Liquids.xml"));
        XElement Part(XElement root, string liquid, string kind) => root.Elements("liquid")
            .Single(node => (string)node.Attribute("Name") == liquid).Elements("part")
            .Single(node => (string)node.Attribute("Name") == kind);
        var harmony = new Harmony("hallelujahjeff.qud.zh.liquid-damage.fixture");
        void Hook(MethodBase originalMethod, string name) => harmony.Patch(originalMethod,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), name)));
        var previousRandom = Stat.Rnd;
        var health = player.GetStat("Hitpoints");
        int previousHealth = health._Value, previousPenalty = health.Penalty;
        void Reset()
        {
            health._Value = 2000;
            health.Penalty = 0;
            liquidDamageRequest = null;
            stepOutput.Clear();
            Stat.Rnd = new Random(813);
        }
        void CheckResult(string raw, string label, bool contact)
        {
            Check(liquidDamageRequest?.GetStringParameter("Message") == raw
                && liquidDamageRequest.GetGameObjectParameter("Attacker") == source
                && liquidDamageRequest.HasFlag("SilentIfNoDamage") == contact,
                "The original liquid producer changed its source, message, or silent-on-zero flag.");
            var damage = liquidDamageRequest.GetParameter<Damage>("Damage");
            Check(damage.Amount > 0 && player.hitpoints == 2000 - damage.Amount && stepOutput.Count == 1,
                "Liquid damage missed the real damage application or log: " + damage.Amount + " / " + player.hitpoints);
            string expected = chinese ? "你因" + label + "受到" + damage.Amount + "点伤害！" + StatusMark
                : "You take " + damage.Amount + " damage " + raw;
            string actual = stepOutput.Single().Message;
            Check(ColorUtility.StripFormatting(actual) == ColorUtility.StripFormatting(expected)
                && actual.Contains(label[label.IndexOf("{{", StringComparison.Ordinal)..], StringComparison.Ordinal) == chinese,
                "Wrong liquid damage text, amount or source color: " + actual + " / " + expected);
        }
        try
        {
            liquidDamageTarget = player;
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.FireEvent), new[] { typeof(Event) }), nameof(RouteLiquidDamage));
            Hook(AccessTools.DeclaredMethod(typeof(Damage), nameof(Damage.PlaySound)), nameof(SkipConsumedUi));
            Hook(AccessTools.DeclaredMethod(typeof(LiquidVolume), nameof(LiquidVolume.GetLiquidExposureMillidrams)), nameof(FixtureLiquidDamageExposure));
            foreach (var (name, color, label) in new[] {
                ("Acid", "G", "酸液"), ("Asphalt", "K", "沥青"), ("Lava", "lava", "熔岩"),
            })
            {
                string id = name.ToLowerInvariant();
                var config = Part(original, name, "DamageOnDrink");
                string raw = (string)config.Element("message");
                var liquid = new BaseLiquid { ID = id, Blueprint = Blank<LiquidBlueprint>() };
                var volume = new LiquidVolume { ParentObject = source, Primary = id, Volume = 12, ComponentLiquids = { [id] = 1000 } };
                var part = new DamageOnDrink { Liquid = liquid, Attributes = (string)config.Element("attributes"),
                    DamageRoll = (string)config.Element("damageRoll") };
                liquid.Parts.Add(part);
                foreach (bool workshopText in chinese ? new[] { false, true } : new[] { false })
                {
                    part.Message = workshopText ? (string)Part(overlay, name, "DamageOnDrink").Attribute("Message") : raw;
                    foreach (bool pure in new[] { true, false })
                    {
                        volume.ComponentLiquids[id] = pure ? 1000 : 300;
                        if (pure)
                            volume.ComponentLiquids.Remove("water");
                        else
                            volume.ComponentLiquids["water"] = 700;
                        Reset();
                        bool exit = false;
                        using var message = TextBuilder.Get();
                        Check(liquid.Drank(volume, 1, player, message, ref exit) && exit && message.Length == 0,
                            "Liquid damage changed the original exit request or appended a taste notice.");
                        CheckResult(part.Message, "饮下{{" + color + "|" + label + "}}", contact: false);
                    }
                }
                if (name == "Acid")
                {
                    var contact = new AcidEating { Liquid = liquid, DamageMessage = (string)Part(original, name, "AcidEating").Element("damageMessage") };
                    var exposure = new BaseLiquidPart.SmearOnEvent { Target = player, Volume = volume, FromCell = true };
                    Reset();
                    Check(contact.SmearOn(ref exposure), "The original acid contact did not continue.");
                    CheckResult(contact.DamageMessage, "接触{{G|酸液}}", contact: true);
                    if (chinese)
                        contact.DamageMessage = (string)Part(overlay, name, "AcidEating").Attribute("DamageMessage");
                    Reset();
                    Check(contact.SmearOnTick(ref exposure), "The original acid contact tick did not continue.");
                    CheckResult(contact.DamageMessage, "接触{{G|酸液}}", contact: true);
                }
            }
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
            Stat.Rnd = previousRandom;
            health._Value = previousHealth;
            health.Penalty = previousPenalty;
            liquidDamageRequest = null;
            liquidDamageTarget = null;
            stepOutput.Clear();
        }
        Console.WriteLine("Liquid damage: original acid contact and three drink producers, raw messages, damage, and colored log output.");
    }

    private static bool FixtureColdPower(bool UseCharge, ref bool __result)
    {
        Check(UseCharge, "The stock temperature modification did not request power.");
        __result = coldDamagePowered;
        return false;
    }

    private static bool FixtureColdExamineSetting(string Name, ref bool __result)
    {
        if (Name != "ContextualExamineFailures")
            return true;
        __result = true;
        return false;
    }

    private static bool CaptureColdTemperature(int Amount, ref bool __result)
    {
        coldDamageCalls.Add(Amount < 0 ? "cool" : "heat");
        __result = false;
        return false;
    }

    private static List<(string Message, bool Popup)> equipmentExamination;

    private static bool CaptureEquipmentExamination(string Msg, char Color, bool FromDialog, bool UsePopup)
    {
        Check(Color == ' ' && !FromDialog, "Examining powered equipment changed its message channel.");
        equipmentExamination.Add((Msg, UsePopup));
        return false;
    }

    private static void VerifyEquipmentExamination(bool chinese, XRLCore core, GameObject player, GameObject device)
    {
        var harmony = new Harmony("hallelujahjeff.qud.zh.equipment.examine.fixture");
        void Hook(MethodBase method, string prefix) => harmony.Patch(method,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), prefix)) { priority = Priority.First });
        var previousRandom = Stat.Rnd;
        var previousManager = core.Game.ZoneManager;
        var health = player.GetStat("Hitpoints");
        int previousHP = health._Value, previousPenalty = health.Penalty;
        var cell = player.CurrentCell;
        bool addPlayer = !cell.Objects.Contains(player);
        if (addPlayer)
            cell.Objects.Add(player);
        try
        {
            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.FireEvent), new[] { typeof(Event) }), nameof(RouteLiquidDamage));
            Hook(AccessTools.Method(typeof(Damage), nameof(Damage.PlaySound)), nameof(SkipConsumedUi));
            Hook(AccessTools.Method(typeof(IActivePart), nameof(IActivePart.IsReady)), nameof(FixtureColdPower));
            Hook(AccessTools.Method(typeof(GlobalConfig), nameof(GlobalConfig.GetBoolSetting)), nameof(FixtureColdExamineSetting));
            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.ParticleText), new[] { typeof(string), typeof(float), typeof(int) }),
                nameof(SkipConsumedUi));
            Hook(AccessTools.Method(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.EmitMessage), new[] {
                typeof(GameObject), typeof(string), typeof(char), typeof(bool), typeof(bool), typeof(bool), typeof(GameObject),
                typeof(GameObject), typeof(string),
            }), nameof(CaptureEquipmentExamination));
            core.Game.ZoneManager = new ZoneManager();
            liquidDamageTarget = player;
            coldDamagePowered = true;
            equipmentExamination = new List<(string Message, bool Popup)>();
            foreach (IPart part in new IPart[] {
                new EquipStatBoost("Strength:4") { ParentObject = device }, new HelpingHands { ParentObject = device },
            })
            {
                health._Value = 1000;
                health.Penalty = 0;
                Stat.Rnd = new Random(14);
                equipmentExamination.Clear();
                liquidDamageRequest = null;
                var failure = AccessTools.DeclaredMethod(part.GetType(), "ExamineFailure");
                var check = new ExamineCriticalFailureEvent { Actor = player, Item = device, Pass = 0 };
                Check(!(bool)failure.Invoke(part, new object[] { check, 100 }) && equipmentExamination.Count == 0,
                    "Initial equipment examination changed its message or damage guard.");
                check.Pass = 1;
                Check((bool)failure.Invoke(part, new object[] { check, 100 }) && check.Identify, "The original examination did not fail and identify.");
                var damage = liquidDamageRequest?.GetParameter<Damage>("Damage");
                Check(damage != null && damage.Amount > 0 && player.hitpoints == 1000 - damage.Amount
                    && liquidDamageRequest.GetGameObjectParameter("Owner") == player
                    && liquidDamageRequest.GetGameObjectParameter("Source") == device
                    && liquidDamageRequest.GetStringParameter("Message") == "from %t pummeling!"
                    && liquidDamageRequest.HasFlag("UsePopups") && liquidDamageRequest.HasFlag("Indirect"),
                    "Examine damage changed the original roll, cause, owner, source or popup flag.");
                string expected = part is EquipStatBoost
                    ? chinese ? "{{C|动力护腕}}突然胡乱摆动，猛击你！" + StatusMark : "Suddenly " + device.does("start") + " flailing around and battering you!"
                    : chinese ? "{{C|动力护腕}}的两段管状部件到处乱甩，猛击你！" + StatusMark : "Two tubular sections of " + device.t() + " flail around and batter you!";
                Check(equipmentExamination.Count == 2 && equipmentExamination[0] == (expected, true) && equipmentExamination[1].Popup
                    && (chinese ? equipmentExamination[1].Message.Contains("你因{{C|动力护腕}}的连续猛击受到" + damage.Amount + "点")
                        && equipmentExamination[1].Message.EndsWith(StatusMark) : equipmentExamination[1].Message.Contains("pummeling!")),
                    "Examine narration and damage order changed: " + string.Join(" / ", equipmentExamination));
            }
            Console.WriteLine("Equipment examination: both malfunction producers, original damage and popup order passed.");
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
            equipmentExamination = null;
            coldDamagePowered = false;
            liquidDamageTarget = null;
            liquidDamageRequest = null;
            Stat.Rnd = previousRandom;
            core.Game.ZoneManager = previousManager;
            health._Value = previousHP;
            health.Penalty = previousPenalty;
            if (addPlayer)
                cell.Objects.Remove(player);
        }
    }

    private static void VerifyColdDamageProducers(bool chinese, XRLCore core, GameObject player, GameObject source,
        GameObject item, GameObject flamingItem)
    {
        var harmony = new Harmony("hallelujahjeff.qud.zh.cold-damage.fixture");
        void Hook(MethodBase method, string prefix) => harmony.Patch(method,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), prefix)));
        var remember = AccessTools.DeclaredMethod(typeof(HallelujahJeff.QudZhWorkshopProbe.DamageExamineSourcePatch), "Remember");
        var originalRandom = Stat.Rnd;
        var oldZoneManager = core.Game.ZoneManager;
        var health = player.GetStat("Hitpoints");
        int oldHP = health._Value, oldPenalty = health.Penalty;
        var cell = player.CurrentCell;
        var oldFlags = player.Flags;
        var combat = player.AddPart(new Combat { ParentObject = player }, DoRegistration: false);
        var sourceBody = source.AddPart(new Body { ParentObject = source, _Body = new BodyPart { Type = "Body",
            Parts = new List<BodyPart> { new BodyPart { Type = "Head" }, new BodyPart { Type = "Hand" } } } }, DoRegistration: false);
        void Start()
        {
            health._Value = 1000;
            health.Penalty = 0;
            coldDamageCalls.Clear();
            stepOutput.Clear();
            lastPopup = null;
            liquidDamageRequest = null;
            int seed = Enumerable.Range(0, 100).First(n => new Random(n).Next(1, 101) <= 25);
            Stat.Rnd = new Random(seed);
        }
        void CheckResult(string raw, string text, GameObject attacker, bool examine)
        {
            Check(liquidDamageRequest?.GetStringParameter("Message") == raw
                && liquidDamageRequest.GetGameObjectParameter("Attacker") == attacker
                && liquidDamageRequest.HasFlag("UsePopups") == examine && liquidDamageRequest.HasFlag("SilentIfNoDamage") == examine,
                "Cold damage changed the raw event or its flags: " + (liquidDamageRequest?.GetStringParameter("Message") ?? "missing"));
            var damage = liquidDamageRequest.GetParameter<Damage>("Damage");
            Check(damage.IsColdDamage() && damage.Amount > 0 && player.hitpoints == 1000 - damage.Amount
                && player.Physics.LastDamagedByType == "Cold", "Cold damage changed its request or hitpoint result.");
            string english = raw.Replace("%t", Grammar.MakePossessive(source.t()));
            string expected = chinese ? text.Replace("{amount}", damage.Amount.ToString()) + StatusMark
                : "You take " + damage.Amount + " " + (examine ? "cold damage" : "damage") + " " + english;
            string display = examine ? lastPopup : stepOutput.Single().Message;
            Check(ColorUtility.StripFormatting(display) == ColorUtility.StripFormatting(expected) && (examine ? lastPopup != null : lastPopup == null),
                "Cold damage changed its source, text or original display channel: " + display + " / " + expected);
            if (chinese)
                Check(display.Contains("{{icy|寒冷伤害}}") && display.Contains(examine ? "{{Y|冰冻匕首}}" : "{{R|尖刺}}")
                    && !display.Contains("〔本轮〕"), "The cold notice dropped colors or retained a nested mark: " + display);
            Check(coldDamageCalls.SequenceEqual(examine ? new[] { "damage", "cool" } : new[] { "cool", "damage" }),
                "Cold damage reordered cooling and damage.");
        }
        try
        {
            coldDamageCalls = new List<string>();
            liquidDamageTarget = player;
            core.Game.ZoneManager = new ZoneManager();
            cell.Objects.Add(player);
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.FireEvent), new[] { typeof(Event) }), nameof(RouteLiquidDamage));
            Hook(AccessTools.DeclaredMethod(typeof(Damage), nameof(Damage.PlaySound)), nameof(SkipConsumedUi));
            Hook(AccessTools.DeclaredMethod(typeof(IActivePart), nameof(IActivePart.IsReady)), nameof(FixtureColdPower));
            Hook(AccessTools.DeclaredMethod(typeof(GlobalConfig), nameof(GlobalConfig.GetBoolSetting)), nameof(FixtureColdExamineSetting));
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.TemperatureChange)), nameof(CaptureColdTemperature));
            Hook(AccessTools.DeclaredMethod(typeof(Cell), nameof(Cell.IsVisible), Type.EmptyTypes), nameof(FixtureNoCellVisibility));
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.ParticleText), new[] { typeof(string), typeof(float), typeof(int) }),
                nameof(SkipConsumedUi));
            Hook(AccessTools.DeclaredMethod(typeof(BreatherBase), nameof(BreatherBase.DrawBreathInCell)), nameof(SkipConsumedUi));
            var buffer = ScreenBuffer.create(80, 25);
            foreach (IPart part in new IPart[] { new ModFreezing { ParentObject = item, Tier = 3 },
                new ModRelicFreezing { ParentObject = item, Tier = 3 } })
            {
                var examine = AccessTools.DeclaredMethod(part.GetType(), "ExamineFailure");
                Check(PatchProcessor.GetCurrentInstructions(examine).Count(op => op.Calls(remember)) == 1,
                    "The actual examination call site lost the item identity.");
                var hit = Event.New("WeaponHit", "Attacker", source, "Defender", player);
                coldDamagePowered = false;
                Start();
                part.FireEvent(hit);
                Check(coldDamageCalls.Count == 0 && stepOutput.Count == 0, "An unpowered weapon produced cold damage.");
                coldDamagePowered = true;
                Start();
                part.FireEvent(hit);
                CheckResult("from %t freezing weapon!", "你因尖刺的冰冻武器受到{amount}点寒冷伤害！", source, examine: false);
                Start();
                string raw = "from " + item.t() + "!";
                Check(!part.HandleEvent(new ExamineFailureEvent { Actor = player, Item = item, Pass = 1 }),
                    "The original failed examination did not handle the event.");
                CheckResult(raw, "你检视冰冻匕首时遭到冰冻，受到{amount}点寒冷伤害！", player, examine: true);
            }
            Start();
            string matchingText = "from " + item.t() + "!";
            Check(player.TakeDamage(1, matchingText, Attributes: "Cold", Attacker: player)
                && ColorUtility.StripFormatting(stepOutput.Single().Message) == ColorUtility.StripFormatting("You take 1 damage " + matchingText),
                "An unrelated damage event with identical text inherited the examined item.");
            var ice = new IceBreather { ParentObject = source };
            var breath = new FreezeBreath { ParentObject = source };
            var ray = new FreezingRay { ParentObject = source };
            foreach (var (action, raw, kind) in new (Action, string, string)[] {
                (() => ice.BreatheInCell(cell, buffer), "from %t freezing effect!", "冰冻效果"),
                (() => breath.Freeze(cell, buffer), "from %t freeze!", "冰冻吐息"),
                (() => ray.Freeze(cell, ref buffer), "from %t freezing effect!", "冰冻效果"),
            })
            {
                Start();
                action();
                CheckResult(raw, "你因尖刺的" + kind + "受到{amount}点寒冷伤害！", source, examine: false);
            }

            VerifyHeatDamageProducers(chinese, player, source, flamingItem, buffer, Start, remember, Hook);

            var cryo = new CryoZone { ParentObject = item, Owner = source };
            var pyro = new PyroZone { ParentObject = item, Owner = source };
            var itemCell = item.Physics._CurrentCell;
            var physics = player.Physics;
            try
            {
                item.Physics._CurrentCell = cell;
                player.AddPart(physics, DoRegistration: false);
                Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.PlayWorldSound)), nameof(SkipConsumedUi));
                foreach (var (part, kind, label, change) in new (IPart, string, string, string)[] {
                    (cryo, "cryokinesis", "控冰术", "cool"), (pyro, "pyrokinesis", "控火术", "heat"),
                })
                {
                    Start();
                    Check(part.HandleEvent(new EndTurnEvent()) && (part == cryo ? cryo.Duration : pyro.Duration) == 2,
                        "The stock temperature zone did not advance normally.");
                    var request = liquidDamageRequest;
                    var damage = request?.GetParameter<Damage>("Damage");
                    Check(damage != null && (part == cryo ? damage.IsColdDamage() : damage.IsHeatDamage())
                        && damage.Amount > 0 && player.hitpoints == 1000 - damage.Amount
                        && request.GetGameObjectParameter("Owner") == source && request.GetStringParameter("Message") == "from %t " + kind + "!"
                        && coldDamageCalls.SequenceEqual(new[] { "damage", change, change }),
                        "The zone changed source, HP or damage and temperature order: " + string.Join(", ", coldDamageCalls));
                    string output = stepOutput.Single().Message;
                    string expected = chinese ? "你因尖刺的" + label + "受到" + damage.Amount + "点伤害！" + StatusMark
                        : "You take " + damage.Amount + " damage from the spike trap's " + kind + "!";
                    Check(ColorUtility.StripFormatting(output) == expected && (!chinese || output.Contains("{{R|尖刺}}")),
                        "Wrong stock temperature zone notice: " + output + " / " + expected);
                }
            }
            finally
            {
                player.RemovePart(physics);
                player.Physics = physics;
                physics.ParentObject = player;
                item.Physics._CurrentCell = itemCell;
            }
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
            core.Game.ZoneManager = oldZoneManager;
            Stat.Rnd = originalRandom;
            health._Value = oldHP;
            health.Penalty = oldPenalty;
            cell.Objects.Remove(player);
            player.RemovePart(combat);
            player.Flags = oldFlags;
            source.RemovePart(sourceBody);
            liquidDamageTarget = null;
            liquidDamageRequest = null;
            coldDamageCalls = null;
            stepOutput.Clear();
        }
        Console.WriteLine("Cold damage: seven stock producers, item identity, original order, amount, visibility channel and power guard.");
        Console.WriteLine("Temperature zone damage: original CryoZone and PyroZone events, damage attribution and order.");
    }

    private static GameObject acidPoolFixture;

    private static bool CreateAcidPoolFixture(string Blueprint, ref GameObject __result)
    {
        if (Blueprint != "AcidPool")
            return true;
        __result = acidPoolFixture;
        return false;
    }

    private static bool PlaceAcidPoolFixture(GameObject Object, ref GameObject __result)
    {
        if (Object != acidPoolFixture)
            return true;
        Check(Object.HasPart<XRL.World.Parts.Temporary>(), "The original acid spray did not give its pool a duration.");
        __result = Object;
        return false;
    }

    private static void VerifyHeatDamageProducers(bool chinese, GameObject player, GameObject source, GameObject item,
        ScreenBuffer buffer, Action start, MethodInfo remember, Action<MethodBase, string> hook)
    {
        var cell = player.CurrentCell;
        void Result(string raw, string cause, GameObject owner, GameObject attacker, string[] sequence,
            bool examine = false, bool steam = false, bool acid = false)
        {
            var request = liquidDamageRequest;
            var damage = request?.GetParameter<Damage>("Damage");
            Check(damage != null && (acid ? damage.IsAcidDamage() : damage.IsHeatDamage())
                && damage.HasAttribute("Steam") == steam && damage.Amount > 0 && player.hitpoints == 1000 - damage.Amount
                && request.GetStringParameter("Message") == raw && request.GetGameObjectParameter("Owner") == owner
                && request.GetGameObjectParameter("Attacker") == attacker && request.HasFlag("UsePopups") == examine
                && request.HasFlag("SilentIfNoDamage") == examine && coldDamageCalls.SequenceEqual(sequence),
                "Stock fire, steam or acid changed its source, flags, result or order: " + raw + " / " + string.Join(", ", coldDamageCalls)
                + " / " + damage?.Amount + " / " + request?.GetGameObjectParameter("Attacker")?.DebugName);
            var englishSource = (owner ?? attacker) == null ? "the" : Grammar.MakePossessive((owner ?? attacker).t());
            string display = examine ? lastPopup : stepOutput.Single().Message;
            string expected = chinese ? "你因" + cause + "受到" + damage.Amount + (examine ? "点高温伤害！" : "点伤害！") + StatusMark
                : "You take " + damage.Amount + (examine ? " heat damage " : " damage ") + raw.Replace("%t", englishSource);
            Check(ColorUtility.StripFormatting(display) == ColorUtility.StripFormatting(expected),
                "Wrong stock fire, steam or acid notice: " + display + " / " + expected);
            if (chinese)
                Check(!display.Contains("〔本轮〕") && (!examine || display.Contains("{{R|燃烧匕首}}") && display.Contains("{{fiery|高温伤害}}"))
                    && (!cause.StartsWith("尖刺的") || display.Contains("{{R|尖刺}}")), "The notice lost color or repeated a mark: " + display);
        }

        var mod = new ModFlaming { ParentObject = item, Tier = 3 };
        Check(PatchProcessor.GetCurrentInstructions(AccessTools.DeclaredMethod(typeof(ModFlaming), "ExamineFailure"))
            .Count(op => op.Calls(remember)) == 1, "The stock flaming examination did not capture the item.");
        var hit = Event.New("WeaponHit", "Attacker", source, "Defender", player);
        coldDamagePowered = false;
        start();
        mod.FireEvent(hit);
        Check(coldDamageCalls.Count == 0 && stepOutput.Count == 0, "An unpowered weapon produced flame damage.");
        coldDamagePowered = true;
        start();
        mod.FireEvent(hit);
        Result("from %t flaming weapon!", "尖刺的燃烧武器", source, source, new[] { "heat", "damage" });
        start();
        string examined = "from " + item.t() + "!";
        Check(!mod.HandleEvent(new ExamineFailureEvent { Actor = player, Item = item, Pass = 1 }),
            "The stock flaming examination failure did not take effect.");
        Result(examined, "检视燃烧匕首引发的灼烧", player, player, new[] { "damage", "heat" }, examine: true);
        start();
        Check(player.TakeDamage(1, "from " + item.t() + "!", Attributes: "Fire", Attacker: player)
            && ColorUtility.StripFormatting(stepOutput.Single().Message) == ColorUtility.StripFormatting("You take 1 damage " + examined),
            "Unrelated fire damage used the examined item's template.");

        var ray = new FlamingRay { ParentObject = source };
        var breath = new FireBreather { ParentObject = source };
        var cross = new CrossFlameOnStep { ParentObject = source, Length = "1" };
        var originalBuffer = CrossFlameOnStep.Buffer;
        var organic = player.IsOrganic;
        var gas = item.AddPart(new Gas { ParentObject = item, GasType = "SteamGas", _Density = 12, Creator = source }, DoRegistration: false);
        try
        {
            CrossFlameOnStep.Buffer = buffer;
            foreach (var (action, attacker) in new (Action, GameObject)[] {
                (() => ray.Flame(cell, buffer, DoEffect: false), null),
                (() => breath.BreatheInCell(cell, buffer, doEffect: false), source),
                (cross.Discharge, source),
            })
            {
                start();
                action();
                Result("from %t flames!", "尖刺的火焰", source, attacker, new[] { "heat", "damage" });
            }
            start();
            cross.Discharge();
            Check(cross.CooldownLeft > 0 && coldDamageCalls.Count == 0, "The flame trap ignored its stock cooldown.");

            var steam = new GasSteam { ParentObject = item };
            player.SetIntProperty("Creature", 1);
            player.IsOrganic = false;
            start();
            steam.ApplySteam(player);
            Check(coldDamageCalls.Count == 0, "Steam damaged a non-organic target.");
            player.IsOrganic = true;
            foreach (var (creator, cause) in new[] { (source, "尖刺的灼热蒸汽"), (null, "灼热蒸汽") })
            {
                gas.Creator = creator;
                start();
                steam.ApplySteam(player);
                Result("from %t scalding steam!", cause, creator, creator, new[] { "damage" }, steam: true);
                Check(liquidDamageRequest.GetParameter<Damage>("Damage").Amount == 3, "Steam changed the stock density-to-damage calculation.");
            }

            acidPoolFixture = new GameObject();
            GC.SuppressFinalize(acidPoolFixture);
            acidPoolFixture.SetBlueprint(new GameObjectBlueprint { Name = "AcidPool" });
            hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.Create), new[] { typeof(string) }), nameof(CreateAcidPoolFixture));
            hook(typeof(Cell).GetMethods().Single(method => method.Name == nameof(Cell.AddObject)
                && method.GetParameters()[0].ParameterType == typeof(GameObject)), nameof(PlaceAcidPoolFixture));
            start();
            new WalltrapAcid { ParentObject = source }.Flame(cell);
            Result("from a plume of acid!", "一股喷出的酸液", source, source, new[] { "damage" }, acid: true);
            Check(acidPoolFixture.HasPart<XRL.World.Parts.Temporary>(), "The stock acid trap did not create a temporary pool.");
        }
        finally
        {
            acidPoolFixture = null;
            item.RemovePart(gas);
            CrossFlameOnStep.Buffer = originalBuffer;
            player.RemoveIntProperty("Creature");
            player.IsOrganic = organic;
        }
        Console.WriteLine("Heat sources: stock flame weapon and examination, ray, breath, cross flame, steam and acid spray.");
    }

    private static void VerifyTemperatureReached(bool chinese, XRLCore core, GameObject player, GameObject cuffs)
    {
        long turn = core.Game.TimeTicks;
        long last = TemperatureController.LastTargetReachedMessage;
        var controller = new TemperatureController { ParentObject = cuffs, TemperatureTarget = player.Physics.Temperature };
        try
        {
            cuffs.Physics._Equipped = player;
            core.Game.TimeTicks = TemperatureController.MIN_TARGET_REACHED_MESSAGE_TURNS + 20;
            TemperatureController.LastTargetReachedMessage = 0;
            stepOutput.Clear();
            Check(!controller.AdjustTemperature(player) && controller.TargetReached
                && TemperatureController.LastTargetReachedMessage == core.Game.TimeTicks, "The stock temperature-reached event did not run.");
            string output = stepOutput.Single().Message;
            string expected = chinese ? "{{transkinetic|转能}}腕箍已达到目标温度。" + StatusMark
                : "The transkinetic cuffs has reached the target temperature.";
            Check(chinese ? output == expected : ColorUtility.StripFormatting(output) == expected,
                "Wrong stock temperature-reached notice: " + output + " / " + expected);

            long reached = core.Game.TimeTicks;
            stepOutput.Clear();
            controller.AdjustTemperature(player);
            Check(stepOutput.Count == 0, "The stock controller repeated the same target notice.");
            controller.TargetReached = false;
            core.Game.TimeTicks += TemperatureController.MIN_TARGET_REACHED_MESSAGE_TURNS - 1;
            controller.AdjustTemperature(player);
            Check(stepOutput.Count == 0 && TemperatureController.LastTargetReachedMessage == reached,
                "The temperature notice bypassed its original cooldown.");
            controller.TargetReached = false;
            cuffs.Physics._Equipped = null;
            core.Game.TimeTicks++;
            controller.AdjustTemperature(player);
            Check(stepOutput.Count == 0 && TemperatureController.LastTargetReachedMessage == reached,
                "The temperature notice ran for unequipped gear.");
        }
        finally
        {
            cuffs.Physics._Equipped = null;
            core.Game.TimeTicks = turn;
            TemperatureController.LastTargetReachedMessage = last;
            stepOutput.Clear();
        }
        Console.WriteLine("Stock wrist temperature controller: Chinese and English default template, equipment, cooldown and duplicate guard.");
    }

    private static List<string> realityPopups;
    private static SensePsychicEffect realityWitness;
    private static bool expectStockRealityDiagnostic;

    private static bool CaptureRealityPopup(string Message)
    {
        realityPopups.Add(Message);
        coldDamageCalls.Add("popup");
        return false;
    }

    private static bool CaptureRealityEnergy(int Amount, string Type, ref bool __result)
    {
        Check(Amount == 1000 && (Type == "Effect" || Type == "Item Use Failure"), "The failed operation changed its energy request.");
        coldDamageCalls.Add("energy");
        __result = true;
        return false;
    }

    private static bool CaptureRealityCharge(int Charge, bool LiveOnly, ref bool __result)
    {
        Check(Charge >= 10 && Charge <= 1000 && !LiveOnly, "The original short circuit changed how it spends charge.");
        coldDamageCalls.Add("charge");
        __result = true;
        return false;
    }

    private static bool CaptureRealitySave(string Stat, int Difficulty, string Vs, ref bool __result)
    {
        Check(Stat == "Willpower" && Difficulty == 20 && Vs == "RealityStabilization Daze", "The stock failure's daze save changed.");
        coldDamageCalls.Add("save");
        __result = true;
        return false;
    }

    private static bool FixtureRealityWitness(ref SensePsychicEffect __result)
    {
        __result = realityWitness;
        return false;
    }

    private static void VerifyRealityDamageNotices(bool chinese, GameObject player, GameObject device, GameObject witness)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.reality.damage.fixture");
        MethodInfo Method(Type type, string name, params Type[] parameters)
            => AccessTools.Method(type, name, parameters.Length == 0 ? null : parameters);
        void Prefix(MethodBase target, string method)
            => fixture.Patch(target, prefix: new HarmonyMethod(Method(typeof(QuestPreviewProbe), method)) { priority = Priority.First });
        var failed = Method(typeof(RealityStabilized), "FailedToContest");
        var circuit = Method(typeof(RealityStabilized), "ShortCircuitDevice", typeof(GameObject), typeof(GameObject), typeof(Event));
        var state = new RealityStabilized();
        var energy = Method(typeof(GameObject), nameof(GameObject.UseEnergy), typeof(int), typeof(string), typeof(string), typeof(int?), typeof(bool));
        var health = player.GetStat("Hitpoints");
        int priorHP = health._Value, priorPenalty = health.Penalty;
        bool drawArcs = Options.DrawArcs;
        var face = new BodyPart { Type = "Face", VariantType = "Face" };
        var body = player.AddPart(new Body { ParentObject = player, _Body = new BodyPart {
            Type = "Body", Parts = new List<BodyPart> { face },
        } }, DoRegistration: false);
        void Start(GameObject target)
        {
            liquidDamageTarget = target;
            liquidDamageRequest = null;
            health._Value = 100;
            health.Penalty = 0;
            witness.GetStat("Hitpoints").Penalty = 0;
            realityPopups.Clear();
            stepOutput.Clear();
            coldDamageCalls.Clear();
        }
        string Plain(string text) => ColorUtility.StripFormatting(text);
        try
        {
            damageUsesNativeEmit = true;
            realityPopups = new List<string>();
            coldDamageCalls = new List<string>();
            Prefix(Method(typeof(Popup), nameof(Popup.Show)), nameof(CaptureRealityPopup));
            Prefix(Method(typeof(Popup), nameof(Popup.ShowBlock)), nameof(CaptureRealityPopup));
            Prefix(Method(typeof(GameObject), nameof(GameObject.FireEvent), typeof(Event)), nameof(RouteLiquidDamage));
            Prefix(Method(typeof(Damage), nameof(Damage.PlaySound)), nameof(SkipConsumedUi));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.IsVisible), Type.EmptyTypes), nameof(FixtureArcVisibility));
            Prefix(AccessTools.Method(typeof(Cell), nameof(Cell.IsVisible), Type.EmptyTypes), nameof(FixtureNoCellVisibility));
            Prefix(Method(typeof(GameObject), nameof(GameObject.ParticleText), typeof(string), typeof(bool)), nameof(SkipConsumedUi));
            Prefix(Method(typeof(GameObject), nameof(GameObject.PlayWorldSound)), nameof(SkipConsumedUi));
            Prefix(Method(typeof(GameObject), nameof(GameObject.UseCharge)), nameof(CaptureRealityCharge));
            Prefix(energy, nameof(CaptureRealityEnergy));
            Prefix(Method(typeof(GameObject), nameof(GameObject.MakeSave), typeof(string), typeof(int), typeof(GameObject), typeof(string),
                typeof(string), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(GameObject)), nameof(CaptureRealitySave));
            Prefix(Method(typeof(SensePsychic), nameof(SensePsychic.SensePsychicFromPlayer)), nameof(FixtureRealityWitness));

            const string attempt = "from %t failed assault on the structure of spacetime.";
            foreach (bool pain in new[] { false, true })
            {
                if (!pain)
                    player.SetIntProperty("Analgesia", 1);
                else
                    player.RemoveIntProperty("Analgesia");
                Start(player);
                failed.Invoke(state, new object[] { player });
                string popup = chinese ? "你试图冲破常态晶格，它却猛地弹回了原位。" + (pain ? "你疼得直咧嘴。" : "") + StatusMark
                    : "You try to push through the normality lattice, but it snaps back into place." + (pain ? " You wince in pain." : "");
                var damage = liquidDamageRequest.GetParameter<Damage>("Damage");
                string line = chinese ? "你因冲击时空结构失败引起的反噬受到" + damage.Amount + "点伤害。" + StatusMark
                    : "You take " + damage.Amount + " damage from your failed assault on the structure of spacetime.";
                Check(realityPopups.Count == 1 && realityPopups[0] == popup && stepOutput.Count == 1 && Plain(stepOutput[0].Message) == line
                    && liquidDamageRequest.GetStringParameter("Message") == attempt
                    && liquidDamageRequest.GetGameObjectParameter("Attacker") == player && player.hitpoints == 100 - damage.Amount
                    && coldDamageCalls.SequenceEqual(new[] { "popup", "damage", "save", "energy" }), "Wrong stock contest failure: "
                    + string.Join(" / ", realityPopups) + " / " + string.Join(" / ", stepOutput) + " / " + string.Join(", ", coldDamageCalls));
            }
            foreach (bool identified in new[] { false, true })
            {
                Start(witness);
                realityWitness = new SensePsychicEffect { Identified = identified };
                expectStockRealityDiagnostic = identified;
                failed.Invoke(state, new object[] { witness });
                expectStockRealityDiagnostic = false;
                string line = chinese ? "你感觉到一次沉闷的灵能震荡。" + (identified ? "{{W|守卫}}" : "有人")
                    + "试图冲破时空结构，却失败了。" + StatusMark
                    : "You feel a psychic thud as " + (identified ? witness.does("push") : "someone pushes")
                    + " against the structure of spacetime and " + (identified ? witness.GetVerb("fail").TrimStart() : "fails") + " to break through.";
                Check(stepOutput.Count == 1 && stepOutput[0].Message == line && realityPopups.Count == 0
                    && coldDamageCalls.SequenceEqual(new[] { "damage", "save", "energy" }), "Wrong sensory failure notice: " + string.Join(" / ", stepOutput));
            }
            Start(witness);
            realityWitness = null;
            witness.AddPart(new Body { ParentObject = witness, _Body = new BodyPart {
                Type = "Body", Parts = new List<BodyPart> { new BodyPart { Type = "Face", VariantType = "Face" } },
            } }, DoRegistration: false);
            failed.Invoke(state, new object[] { witness });
            string wince = chinese ? "{{W|守卫}}疼得一缩。" + StatusMark : witness.Does("wince") + ".";
            Check(stepOutput.Count == 1 && stepOutput[0].Message == wince, "Wrong witness pain notice: " + string.Join(" / ", stepOutput));
            string rawReason = liquidDamageRequest.GetStringParameter("DeathReason");
            string thirdPerson = liquidDamageRequest.GetStringParameter("ThirdPersonDeathReason");
            Check(rawReason == "You dashed " + witness.itself + " against the crags of spacetime."
                && thirdPerson == witness.It + " @@dashed " + witness.itself + " against the crags of spacetime."
                && ReferenceEquals(witness.Physics.LastDeathReason, rawReason) && ReferenceEquals(witness.Physics.LastThirdPersonDeathReason, thirdPerson),
                "The original failed-contest producer changed the raw death causes.");
            var priorCause = SpecialDeathText.Begin(witness, witness, rawReason, thirdPerson);
            try
            {
                string companionDeath = SpecialDeathText.Companion(witness, rawReason, thirdPerson);
                Check(companionDeath == (chinese ? "{{W|守卫}}撞上了时空的峭壁。" + StatusMark : null),
                    "Wrong existing failed-contest companion death display: " + companionDeath
                    + " / " + rawReason + " / self-attributed=" + (witness.Physics.LastDamagedBy == witness));
            }
            finally
            {
                SpecialDeathText.End(priorCause, null);
            }

            var ambient = new AmbientRealityStabilized { Object = player };
            player.Effects.Add(ambient);
            Start(player);
            Check(!ambient.HandleEvent(EndTurnEvent.Instance) && !player.HasEffect<AmbientRealityStabilized>()
                && realityPopups.SequenceEqual(new[] { chinese ? "星界摩擦消散了。" + StatusMark : "The astral friction diffuses." }),
                "Leaving astral friction changed the original removal and popup.");

            const string shock = "from %t electrical discharge!";
            foreach (var (user, visible) in new[] { ((GameObject)null, true), (player, true), (witness, true), (witness, false) })
            {
                Start(user);
                witness.Render.Visible = visible;
                var operation = Event.New("RealityCircuitFixture");
                expectStockRealityDiagnostic = !chinese && user == witness && visible;
                circuit.Invoke(null, new object[] { device, user, operation });
                expectStockRealityDiagnostic = false;
                Check(operation.InterfaceExitRequested(), "The stock short circuit stopped requesting an interface exit.");
                if (user == null)
                {
                    string sparks = stepOutput.Single().Message;
                    Check(coldDamageCalls.Count == 0 && (chinese ? sparks == "{{Y|相位仪}}突然火花四溅。" + StatusMark
                        : Plain(sparks) == "The phase device showers sparks everywhere."), "Wrong unheld short-circuit notice: " + sparks);
                    continue;
                }
                var damage = liquidDamageRequest.GetParameter<Damage>("Damage");
                Check(liquidDamageRequest.GetStringParameter("Message") == shock
                    && liquidDamageRequest.GetGameObjectParameter("Owner") == user
                    && liquidDamageRequest.GetGameObjectParameter("DescribeAsFrom") == device
                    && damage.IsElectricDamage(), "The short circuit changed the raw request or its device attribution.");
                if (user == player)
                {
                    var expected = chinese ? new[] { "你的相位仪迸出一阵火花！" + StatusMark,
                        "你因相位仪的放电受到" + damage.Amount + "点伤害！" + StatusMark }
                        : new[] { "Your phase device emits a shower of sparks!", "You take " + damage.Amount + " damage from the phase device's electrical discharge!" };
                    Check(realityPopups.Select(Plain).SequenceEqual(expected) && (!chinese || realityPopups.All(line => line.Contains("{{Y|相位仪}}")))
                        && coldDamageCalls.SequenceEqual(new[] { "popup", "damage", "popup", "charge", "energy" })
                        && player.hitpoints == 100 - damage.Amount, "Wrong player short circuit sequence: " + string.Join(" / ", realityPopups));
                }
                else
                {
                    Check(stepOutput.Count == (visible ? 1 : 0) && realityPopups.Count == 0
                        && coldDamageCalls.SequenceEqual(new[] { "damage", "charge", "energy" }), "Wrong observer or hidden short circuit.");
                    if (visible)
                        Check(chinese ? stepOutput[0].Message == "{{W|守卫}}的{{Y|相位仪}}突然火花四溅。" + StatusMark
                            : Plain(stepOutput[0].Message).EndsWith(" sparks everywhere.", StringComparison.Ordinal)
                                && !stepOutput[0].Message.Contains(StatusMark),
                            "Wrong visible owner in the short-circuit notice: " + stepOutput[0].Message);
                }
            }

            Start(player);
            Options.DrawArcs = false;
            int shown = 0;
            device.Physics.ApplyDischarge(device.CurrentCell, player.CurrentCell, 1, ref shown, 5,
                Target: player, Source: device, DescribeAsFrom: device, SourceVisible: true, Phase: player.GetPhase());
            Check(player.hitpoints == 95 && shown == 2 && stepOutput.Count == 2
                && stepOutput[0].Message.Contains(chinese ? "{{electrical|电弧}}" : "{{electrical|electrical arc}}")
                && Plain(stepOutput[1].Message) == (chinese ? "你因相位仪的放电受到5点伤害！" + StatusMark
                    : "You take 5 damage from the phase device's electrical discharge!")
                && liquidDamageRequest.GetGameObjectParameter("DescribeAsFrom") == device,
                "Wrong arc or damage notice order: " + string.Join(" / ", stepOutput));

            foreach (var (show, area, dual) in new (Action<GameObject, Event>, string, bool)[] {
                (RealityStabilized.ShowGenericInterdictMessage, "当前位置", false),
                (RealityStabilized.ShowDistantInterdictMessage, "目标区域", false),
                (RealityStabilized.ShowDualInterdictMessage, "当前位置或目标区域", true),
            })
            foreach (string purpose in new[] { null, "alter the phase of " + (chinese ? "the {{C|子弹}}〔本轮〕" : "the {{C|bullet}}") })
            {
                Start(player);
                var action = Event.New("RealityInterdictFixture").SetParameter("Purpose", purpose);
                show(witness, action);
                Check(realityPopups.Count == 0, "The interdict emitted a new popup to a bystander.");
                show(player, action);
                string english = "You cannot alter spacetime through " + (dual
                    ? "either the normality lattice in your local region or the local region you're trying to interact with"
                    : "the normality lattice in the local region") + (purpose == null ? "" : ", in order to " + purpose) + ".";
                string translated = "你无法突破" + area + "的常态晶格来改变时空" + (purpose == null ? "" : "，因此无法改变{{C|子弹}}的相位") + "。" + StatusMark;
                Check(realityPopups.Count == 1 && realityPopups[0] == (chinese ? translated : english),
                    "Wrong original interdict branch: " + string.Join(" / ", realityPopups));
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            player.RemovePart(body);
            player.RemoveIntProperty("Analgesia");
            health._Value = priorHP;
            health.Penalty = priorPenalty;
            Options.DrawArcs = drawArcs;
            damageUsesNativeEmit = false;
            expectStockRealityDiagnostic = false;
            realityWitness = null;
            realityPopups = null;
            coldDamageCalls = null;
            liquidDamageTarget = null;
            liquidDamageRequest = null;
            stepOutput.Clear();
        }
        Console.WriteLine("Reality stabilization: stock interdict popups, failure, witness, short circuit and actual discharge.");
    }

    private static Cell defibCell;
    private static GameObject defibTarget;
    private static bool defibHostile;
    private static string defibDeathReason;

    private static bool DefibPick(ref Cell __result) { __result = defibCell; return false; }
    private static bool DefibReady(ref bool __result) { __result = true; return false; }
    private static bool DefibAlternate(ref GameObject __result) { __result = defibTarget; return false; }
    private static bool DefibHostility(ref bool __result) { __result = defibHostile; return false; }
    private static bool DefibDefense(ref int __result) { __result = 100; return false; }
    private static bool DefibConfirm(ref DialogResult __result) { __result = DialogResult.Yes; return false; }

    private static bool DefibCharge(ref bool __result)
    {
        coldDamageCalls.Add("charge");
        __result = true;
        return false;
    }

    private static bool DefibEnergy(int Amount, string Type, ref bool __result)
    {
        Check(Amount == 1000 && Type == "Item Medical Defibrillator", "The external defibrillator changed its original action cost.");
        coldDamageCalls.Add("energy");
        __result = true;
        return false;
    }

    private static bool DefibDeath(string Reason, ref bool __result)
    {
        defibDeathReason = Reason;
        __result = true;
        return false;
    }

    private static void VerifyDefibrillatorNotices(bool chinese, GameObject player, GameObject device, GameObject armor, GameObject ally)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.defibrillator.fixture");
        void Hook(MethodBase method, string prefix) => fixture.Patch(method,
            prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), prefix)) { priority = Priority.First });
        var stock = new AutomatedExternalDefibrillator { ParentObject = device, RequireSkill = null, Chance = 100, Damage = "4" };
        var modification = armor.AddPart(new ModDefib { ParentObject = armor, Tier = 20 }, DoRegistration: false);
        armor.GetPart<Examiner>().EpistemicStatus = 2;
        var health = player.GetStat("Hitpoints");
        int priorHP = health._Value, priorPenalty = health.Penalty;
        int priorBleeds = player.GetIntProperty("Bleeds");
        Random originalRandom = Stat.Rnd;
        var priorAttributes = Statistic.Attributes;
        void Start(GameObject victim)
        {
            health._Value = 100;
            health.Penalty = 0;
            liquidDamageTarget = victim;
            liquidDamageRequest = null;
            stepOutput.Clear();
            realityPopups.Clear();
            coldDamageCalls.Clear();
            Stat.Rnd = new Random(4);
        }
        string Plain(string text) => ColorUtility.StripFormatting(text);
        void Status(string actual, string translated, string english, bool marked = true)
            => Check(Plain(actual) == (chinese ? translated + (marked ? StatusMark : "") : english), "Wrong defibrillation or cardiac notice: " + actual);
        try
        {
            defibCell = player.CurrentCell;
            defibCell.Objects.Add(player);
            player.SetIntProperty("Bleeds", 1);
            ally.SetIntProperty("Bleeds", 1);
            realityPopups = new List<string>();
            coldDamageCalls = new List<string>();
            Hook(AccessTools.Method(typeof(Popup), nameof(Popup.Show)), nameof(CaptureRealityPopup));
            Hook(AccessTools.Method(typeof(Popup), nameof(Popup.ShowBlock)), nameof(CaptureRealityPopup));
            Hook(AccessTools.Method(typeof(Popup), nameof(Popup.ShowYesNo)), nameof(DefibConfirm));
            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.FireEvent), new[] { typeof(Event) }), nameof(RouteLiquidDamage));
            Hook(AccessTools.Method(typeof(Damage), nameof(Damage.PlaySound)), nameof(SkipConsumedUi));
            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.PickDirection)), nameof(DefibPick));
            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.CanMoveExtremities)), nameof(DefibReady));
            Hook(AccessTools.Method(typeof(IActivePart), nameof(IActivePart.IsReady)), nameof(DefibReady));
            Hook(AccessTools.Method(typeof(IActivePart), nameof(IActivePart.ConsumeCharge), new[] { typeof(int?), typeof(int?) }), nameof(DefibCharge));
            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.UseEnergy),
                new[] { typeof(int), typeof(string), typeof(string), typeof(int?), typeof(bool) }), nameof(DefibEnergy));
            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.IsVisible), Type.EmptyTypes), nameof(FixtureArcVisibility));
            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.IsMobile)), nameof(DefibReady));
            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.IsHostileTowards)), nameof(DefibHostility));
            Hook(AccessTools.Method(typeof(Stats), nameof(Stats.GetCombatDV)), nameof(DefibDefense));
            Hook(AccessTools.Method(typeof(AutomatedExternalDefibrillator), "FindAlternateTarget"), nameof(DefibAlternate));
            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.Die)), nameof(DefibDeath));

            Start(player);
            Check(player.ApplyEffect(new CardiacArrest()), "The stock cardiac arrest did not start.");
            Status(realityPopups.Single(), "你的心脏骤停！", "You go into cardiac arrest!");
            Start(player);
            var use = Event.New("DefibrillatorFixture");
            Check(stock.AttemptDefibrillate(player, use) && use.InterfaceExitRequested() && !player.HasEffect<CardiacArrest>(),
                "The original external defibrillator did not spend the action or restore a heart.");
            Check(liquidDamageRequest.GetStringParameter("Message") == "from the device."
                && liquidDamageRequest.GetGameObjectParameter("Attacker") == player && player.hitpoints == 96
                && coldDamageCalls.SequenceEqual(new[] { "charge", "energy", "popup", "damage", "popup" }),
                "Defibrillator changed the original damage, channel or order: " + string.Join(", ", coldDamageCalls));
            Status(realityPopups[0], "你对自己使用了除颤器。", "You use the defibrillator on " + player.itself + ".");
            Status(realityPopups[1], "你的心脏恢复了跳动！", "Your heart restarts!", marked: false);
            Status(stepOutput.Single().Message, "你因除颤装置放电受到4点伤害。", "You take 4 damage from the device.");
            Check(realityPopups[1].Contains("{{G|"), "The recovery popup lost its stock green color.");

            var recovering = new CardiacArrest();
            Check(player.ApplyEffect(recovering), "The cardiac illness fixture did not start.");
            recovering.Progress = 3;
            Start(player);
            lastThreat = null;
            var stomach = player.AddPart(new Stomach { ParentObject = player }, DoRegistration: false);
            try
            {
                bool removed = player.RemoveEffect(recovering);
                var illness = player.GetEffect<Ill>();
                Check(removed && illness?.Duration == 3 * recovering.IllFactor && illness.Message == "You feel shaken and infirm."
                    && illness.StartMessageUsePopup && realityPopups.Count == 1 && lastThreatOptions.UsePopup && !lastThreatOptions.AlwaysVisible,
                    $"Stock cardiac recovery changed the illness duration ({illness?.Duration}), stored message ({illness?.Message}) or popup ({lastThreat}).");
                Status(realityPopups[0], "你的心脏恢复了跳动！", "Your heart restarts!", marked: false);
                Status(lastThreat, "你感到浑身发抖，虚弱无力。", "You feel shaken and infirm.");
                player.RemoveEffect<Ill>();
            }
            finally { player.RemovePart(stomach); }

            Start(ally);
            use = Event.New("DefibrillatorFixture");
            defibTarget = ally;
            defibHostile = true;
            Check(!stock.AttemptDefibrillate(player, use) && use.InterfaceExitRequested() && liquidDamageRequest == null
                && coldDamageCalls.SequenceEqual(new[] { "charge", "energy", "popup" }), "Dodging changed charge, energy or victim damage.");
            string dodge = realityPopups.Single();
            Check(chinese ? Plain(dodge) == "你想对旅伴使用除颤器，却被躲开了！" + StatusMark
                    && dodge.Contains("{{C|旅伴}}") && dodge.Contains("{{Y|除颤器}}")
                : Plain(dodge).Contains(" dodges!"), "Wrong stock dodge notice: " + dodge);
            defibHostile = false;

            player.SetIntProperty("ExtraHearts", 1);
            Check(player.ApplyEffect(new CardiacArrest(2)), "The two-heart fixture did not enter cardiac arrest.");
            Start(player);
            Check(modification.CheckDefib(player) == true && !player.HasEffect<CardiacArrest>(), "Powered armor did not finish its stock recovery.");
            var damage = liquidDamageRequest.GetParameter<Damage>("Damage");
            Check(liquidDamageRequest.GetGameObjectParameter("Owner") == armor && damage.IsElectricDamage()
                && player.hitpoints == 100 - damage.Amount && coldDamageCalls.SequenceEqual(new[] { "damage", "popup" }),
                "The armor shock changed its original order, owner or damage.");
            string hit = stepOutput.Single().Message;
            Status(hit, "你因你的除颤型 护甲释放的电击受到" + damage.Amount + "点伤害！",
                "You take " + damage.Amount + " damage from an electrical shock delivered by your defib armor.");
            if (chinese)
                Check(hit.Contains("{{love|除颤型}}") && hit.Contains("{{W|护甲}}") && hit.Contains("{{electrical|电击}}")
                    && !hit.Contains("〔本轮〕"), "Armor shock lost a color or repeated a marker.");
            Status(realityPopups.Single(), "你的几颗心脏恢复了跳动！", "Your hearts restart!", marked: false);
            Start(player);
            Check(modification.CheckDefib(player) == false && liquidDamageRequest == null && stepOutput.Count == 0,
                "The armor emitted a shock without cardiac arrest.");
            player.TakeDamage(1, "from the device.", "Electric");
            Check(Plain(stepOutput.Single().Message) == "You take 1 damage from the device.",
                "An unrelated damage event received the defibrillator translation.");

            ally.SetIntProperty("ExtraHearts", 1);
            Start(ally);
            Check(ally.ApplyEffect(new CardiacArrest()) && !ally.ApplyEffect(new CardiacArrest())
                && ally.GetEffect<CardiacArrest>().HeartsStopped == 2, "Recurrent cardiac arrest changed how it counts hearts.");
            Check(stepOutput.Count == 2, "Cardiac start or recurrence lost its visibility.");
            Status(stepOutput[0].Message, "旅伴的心脏骤停！", "The companion goes into cardiac arrest!");
            Status(stepOutput[1].Message, "旅伴的心脏再次骤停！", "The companion goes into another cardiac arrest!");
            var condition = ally.GetEffect<CardiacArrest>();
            ally.Statistics["Strength"] = new Statistic(new StatisticBlueprint { Name = "Strength", Minimum = 0 }) {
                _Value = 1, Owner = ally,
            };
            Statistic.Attributes = new List<string> { "Strength" };
            condition.IllFactor = 0;
            foreach (bool multiple in new[] { true, false })
            {
                ally.SetIntProperty("ExtraHearts", multiple ? 1 : 0, RemoveIfZero: true);
                condition.HeartsStopped = multiple ? 2 : 1;
                defibDeathReason = null;
                condition.CardiacArrestProgress();
                Check(defibDeathReason == (multiple ? "Your hearts stopped." : "Your heart stopped."),
                    "Wrong original cardiac death reason: " + defibDeathReason);
            }
            Start(ally);
            Check(ally.RemoveEffect(condition), "The stock companion did not recover.");
            Status(stepOutput.Single().Message, "旅伴看起来好些了。", "The companion looks less stricken.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            defibCell?.Objects.Remove(player);
            defibCell = null;
            defibTarget = null;
            defibHostile = false;
            defibDeathReason = null;
            player.RemoveIntProperty("ExtraHearts");
            player.SetIntProperty("Bleeds", priorBleeds, RemoveIfZero: true);
            health._Value = priorHP;
            health.Penalty = priorPenalty;
            Stat.Rnd = originalRandom;
            Statistic.Attributes = priorAttributes;
            realityPopups = null;
            coldDamageCalls = null;
            liquidDamageTarget = null;
            liquidDamageRequest = null;
            stepOutput.Clear();
        }
        Console.WriteLine("Defibrillators: original use and dodge, armor, cardiac recurrence, visible recovery and death reason.");
    }

    private static readonly List<(GameObject Victim, Event Event)> impactRequests = new();

    private static bool CaptureImpactDamage(GameObject __instance, Event E, ref bool __result)
    {
        if (E.ID != "TakeDamage")
            return true;
        impactRequests.Add((__instance, E));
        __result = __instance.Physics.ProcessTakeDamage(E);
        return false;
    }

    private static bool ImpactResistance(ref int __result) { __result = 10; return false; }
    private static bool ImpactPenetrations(ref int __result) { __result = 2; return false; }
    private static bool StopImpactMotion(ref bool __result) { __result = false; return false; }

    private static void VerifyImpactDamage(bool chinese, GameObject player, GameObject obstacle, GameObject charge, GameObject owner)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.impact.damage.fixture");
        void Hook(MethodBase method, string prefix) => fixture.Patch(method,
            prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), prefix)) { priority = Priority.First });
        var health = player.GetStat("Hitpoints");
        int priorHP = health._Value, priorPenalty = health.Penalty;
        bool priorSolid = player.Physics.Solid;
        bool priorReal = player.Physics.IsReal;
        int priorLayer = player.Render.RenderLayer;
        int priorCreature = player.GetIntProperty("Creature");
        var cell = player.CurrentCell;
        var destination = obstacle.CurrentCell;
        var shake = new TrembleEarthquakes();
        void Start()
        {
            health._Value = 1000;
            health.Penalty = 0;
            obstacle.GetStat("Hitpoints")._Value = 1000;
            obstacle.GetStat("Hitpoints").Penalty = 0;
            impactRequests.Clear();
            stepOutput.Clear();
        }
        string Plain(string value) => ColorUtility.StripFormatting(value);
        try
        {
            damageUsesNativeEmit = true;
            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.FireEvent), new[] { typeof(Event) }), nameof(CaptureImpactDamage));
            Hook(AccessTools.Method(typeof(Damage), nameof(Damage.PlaySound)), nameof(SkipConsumedUi));
            Hook(AccessTools.Method(typeof(AchievementInfo), nameof(AchievementInfo.Unlock)), nameof(SkipConsumedUi));
            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.GetKineticResistance)), nameof(ImpactResistance));
            Hook(AccessTools.Method(typeof(Stat), nameof(Stat.RollDamagePenetrations), new[] { typeof(int), typeof(int), typeof(int) }), nameof(ImpactPenetrations));
            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.IsVisible), Type.EmptyTypes), nameof(FixtureArcVisibility));
            Hook(AccessTools.Method(typeof(Cell), nameof(Cell.IsVisible), Type.EmptyTypes), nameof(FixtureNoCellVisibility));
            Hook(typeof(GameObject).GetMethods().Single(method => method.Name == nameof(GameObject.Move)
                && method.GetParameters().Length == 18 && method.GetParameters()[1].ParameterType == typeof(bool)), nameof(StopImpactMotion));

            var accelerate = AccessTools.DeclaredMethod(typeof(Physics), "AccelerateInternal");
            destination.Objects.Add(obstacle);
            player.Render.RenderLayer = obstacle.Render.RenderLayer = 10;
            player.Physics.IsReal = obstacle.Physics.IsReal = true;
            player.Physics.Solid = true;
            obstacle.Physics.Solid = false;
            Start();
            int moved = (int)accelerate.Invoke(player.Physics, new object[] {
                2000, "E", null, null, null, player, false, null, null, 1d, false, false, false, false, true, false, true,
            });
            Check(moved == 0 && impactRequests.Count == 2 && impactRequests[0].Victim == player && impactRequests[1].Victim == obstacle,
                "The original collision did not submit its two ordered damage events: " + moved + " / "
                + string.Join(", ", impactRequests.Select(x => x.Victim.DebugName)) + " / " + string.Join(" / ", stepOutput));
            var first = impactRequests[0].Event;
            var second = impactRequests[1].Event;
            var firstDamage = first.GetParameter<Damage>("Damage");
            var secondDamage = second.GetParameter<Damage>("Damage");
            Check(firstDamage.HasAttribute("Collision") && secondDamage.HasAttribute("Collision")
                && first.GetGameObjectParameter("Source") == obstacle && second.GetGameObjectParameter("Attacker") == player
                && second.GetGameObjectParameter("Source") == player
                && player.hitpoints == 1000 - firstDamage.Amount && obstacle.hitpoints == 1000 - secondDamage.Amount,
                "Collision changed the original HP or damage attribution.");
            string firstRaw = first.GetStringParameter("Message"), secondRaw = second.GetStringParameter("Message");
            var lines = stepOutput.Select(x => x.Message).ToArray();
            Check(lines.Length == 4 && (chinese ? lines[0].EndsWith(StatusMark) && lines[0].Contains("被击飞")
                && lines[1].Contains("你撞上了{{W|岩块}}。") && lines[1].EndsWith(StatusMark)
                && Plain(lines[2]) == "你受到" + firstDamage.Amount + "点伤害，因撞上岩块所致。 (×2)" + StatusMark
                && Plain(lines[3]) == "岩块受到" + secondDamage.Amount + "点伤害，因你撞上岩块所致。" + StatusMark
                && lines[2].Contains("{{W|(×2)}}") && !lines.Any(x => x.Contains("〔本轮〕"))
                : Plain(lines[2]) == "You take " + firstDamage.Amount + " damage " + Plain(firstRaw)
                && Plain(lines[3]).EndsWith(" damage " + Plain(secondRaw), StringComparison.Ordinal)),
                "Wrong stock collision display: " + string.Join(" / ", lines));
            destination.Objects.Remove(obstacle);

            var explode = AccessTools.DeclaredMethod(typeof(Physics), "ExplosionDamage");
            foreach (var (actor, origin, indirect, neutron, label, possessive) in new[] {
                ((GameObject)null, (GameObject)null, false, false, "爆炸", "the"),
                (owner, charge, false, false, "尖刺的爆炸", Grammar.MakePossessive(owner.t())),
                (owner, charge, true, false, "爆炸物的爆炸", Grammar.MakePossessive(charge.t())),
                ((GameObject)null, charge, false, true, "千日之重的碾压", ""),
            })
            {
                Start();
                explode.Invoke(null, new object[] { player, actor, cell, destination, 1250, player.GetPhase(), null, 1f, neutron, indirect, origin, true });
                var hit = impactRequests.Single().Event;
                Check(player.hitpoints == 995 && hit.GetGameObjectParameter("Owner") == actor && hit.GetGameObjectParameter("Source") == origin
                    && hit.GetParameter<Damage>("Damage").HasAttribute("Explosion") && hit.HasFlag("Indirect") == indirect
                    && hit.GetStringParameter("DeathReason") == player.Physics.LastDeathReason,
                    "Explosion changed the original event, HP, or death reason.");
                string message = stepOutput.Single().Message;
                string wanted = chinese ? "你因" + label + "受到5点伤害" + (neutron ? "。" : "！") + StatusMark
                    : "You take 5 damage " + hit.GetStringParameter("Message").Replace("%t", possessive);
                Check(Plain(message) == Plain(wanted) && (!chinese || !message.Contains("〔本轮〕")),
                    "Wrong stock explosion damage source: " + message + " / " + wanted);
            }

            Start();
            player.SetIntProperty("Creature", 1);
            cell.Objects.Add(player);
            shake.RocksFall(cell.ParentZone);
            var falling = impactRequests.Single().Event;
            int amount = falling.GetParameter<Damage>("Damage").Amount;
            string expected = chinese ? "你因落石受到" + amount + "点伤害！ (×2)" + StatusMark
                : "You take " + amount + " damage " + Plain(falling.GetStringParameter("Message"));
            Check(amount is >= 2 and <= 6 && player.hitpoints == 1000 - amount
                && falling.GetStringParameter("DeathReason") == "You were crushed by falling rocks."
                && Plain(stepOutput.Single().Message) == expected, "Wrong stock earthquake damage or display.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            damageUsesNativeEmit = false;
            cell.Objects.Remove(player);
            destination.Objects.Remove(obstacle);
            player.Physics.Solid = priorSolid;
            player.Physics.IsReal = priorReal;
            player.Render.RenderLayer = priorLayer;
            player.SetIntProperty("Creature", priorCreature, RemoveIfZero: true);
            health._Value = priorHP;
            health.Penalty = priorPenalty;
            impactRequests.Clear();
            stepOutput.Clear();
        }
        Console.WriteLine("Impact damage: original knockback, both collision victims, explosion ownership, neutron and falling rocks.");
    }

    private static Type thornEffect;
    private static bool thornsPowered;
    private static readonly List<(string Text, char Color)> thornParticles = new();
    private const string JunkDollarStrike = "{{R|You hear a crunch, and then =subject.t= =subject.directionIfAny= =verb:explode=!}}";

    private static bool CaptureThornParticle(string Text, char Color)
    {
        thornParticles.Add((Text, Color));
        return false;
    }

    private static bool CaptureThornEffect(Effect E, ref bool __result)
    {
        thornEffect = E.GetType();
        __result = true;
        return false;
    }

    private static bool NeutralSucculents(ref int __result) { __result = 0; return false; }
    private static bool HostileThorns(ref bool __result) { __result = true; return false; }
    private static bool ThornPower(ref bool __result) { __result = thornsPowered; return false; }

    private static void VerifyThornDamage(bool chinese, GameObject player, GameObject hazard, GameObject quilled)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.thorn.damage.fixture");
        void Hook(MethodBase method, string prefix) => fixture.Patch(method,
            prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), prefix)) { priority = Priority.First });
        var health = player.GetStat("Hitpoints");
        int priorHP = health._Value, priorPenalty = health.Penalty;
        Random priorRandom = Stat.Rnd;
        const string impale = "from %t impalement.";
        void Start()
        {
            health._Value = 100;
            health.Penalty = 0;
            liquidDamageRequest = null;
            thornEffect = null;
            thornParticles.Clear();
            stepOutput.Clear();
            Stat.Rnd = new Random(40);
        }
        string Plain(string message) => ColorUtility.StripFormatting(message);
        void DamageLine(string raw, GameObject owner, Func<int, string> translated)
        {
            var hit = liquidDamageRequest;
            Check(hit != null && hit.GetStringParameter("Message") == raw && hit.GetGameObjectParameter("Owner") == owner,
                "The original thorn source or damage request changed: " + hit?.GetStringParameter("Message"));
            int amount = hit.GetParameter<Damage>("Damage").Amount;
            Check(player.hitpoints == 100 - amount && stepOutput.Count > 0, "The stock thorn event did not emit its damage or apply HP.");
            string expected = chinese ? translated(amount) + StatusMark
                : "You take " + (amount == 0 ? "no damage " : amount + " damage ") + raw.Replace("%t", Grammar.MakePossessive(owner.t()));
            Check(Plain(stepOutput.Last().Message) == Plain(expected)
                && (!chinese || !stepOutput.Last().Message.Contains("〔本轮〕")),
                "Wrong stock thorn damage output: " + string.Join(" / ", stepOutput) + " / " + expected);
        }
        var hidden = hazard.AddPart(new Hidden { ParentObject = hazard }, DoRegistration: false);
        try
        {
            damageUsesNativeEmit = true;
            liquidDamageTarget = player;
            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.FireEvent), new[] { typeof(Event) }), nameof(RouteLiquidDamage));
            Hook(AccessTools.Method(typeof(Damage), nameof(Damage.PlaySound)), nameof(SkipConsumedUi));
            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.ApplyEffect)), nameof(CaptureThornEffect));
            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.Bloodsplatter), Type.EmptyTypes), nameof(SkipConsumedUi));
            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.ParticleText),
                new[] { typeof(string), typeof(char), typeof(bool), typeof(float), typeof(float) }), nameof(CaptureThornParticle));
            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.IsVisible), Type.EmptyTypes), nameof(FixtureArcVisibility));
            Hook(AccessTools.Method(typeof(Cell), nameof(Cell.IsVisible), Type.EmptyTypes), nameof(FixtureNoCellVisibility));
            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.IsHostileTowards)), nameof(HostileThorns));
            Hook(AccessTools.Method(typeof(Factions), nameof(Factions.GetFeelingFactionToObject)), nameof(NeutralSucculents));
            Hook(AccessTools.Method(typeof(IActivePart), nameof(IActivePart.IsReady)), nameof(ThornPower));
            Hook(AccessTools.Method(typeof(Stat), nameof(Stat.RollDamagePenetrations), new[] { typeof(int), typeof(int), typeof(int) }), nameof(ImpactPenetrations));

            const string thorn = "from %t thorns.";
            var fracti = new Fracti { ParentObject = hazard };
            Start();
            fracti.Damage(player);
            DamageLine(thorn, hazard, amount => "你因尖刺的棘刺受到" + amount + "点伤害。");
            Check(player.hitpoints == 99 && liquidDamageRequest.GetParameter<Damage>("Damage").HasAttribute("Thorns"), "Fracti lost its stock damage type or amount.");
            Start();
            fracti.Damage(hazard);
            Check(liquidDamageRequest == null && stepOutput.Count == 0, "Fracti struck itself.");

            var entered = Event.New("ObjectEnteredCell", "Object", player);
            var entry = new ObjectEnteredCellEvent { Object = player };
            var ivory = new HolographicIvory { ParentObject = hazard, Damage = "2" };
            var iron = new Ironshroom { ParentObject = hazard };
            var yempuris = new Yempuris { ParentObject = hazard, Damage = "2" };
            var impaler = new Impaler { ParentObject = hazard, Damage = "2", NeedsToBeHidden = false };
            foreach (var (trigger, effect) in new (Action, Type)[] {
                (() => ivory.HandleEvent(entry), typeof(HolographicBleeding)),
                (() => iron.FireEvent(entered), typeof(Bleeding)),
                (() => yempuris.FireEvent(entered), null),
                (() => impaler.HandleEvent(entry), typeof(Bleeding)),
            })
            {
                Start();
                trigger();
                DamageLine(impale, hazard, amount => "你因尖刺的穿刺受到" + amount + "点伤害。");
                Check(thornEffect == effect, "The original trap changed its bleeding effect.");
            }
            Check(hidden.Found, "The original holographic trap failed to reveal.");
            Start();
            ivory.HandleEvent(entry);
            Check(liquidDamageRequest == null && stepOutput.Count == 0, "Revealed holographic ivory struck twice.");

            foreach (string message in new[] { impaler.Message, JunkDollarStrike })
            {
                Start();
                impaler.Message = message;
                impaler.DamageMessage = message == JunkDollarStrike ? "from %t shrapnel." : impale;
                impaler.HandleEvent(entry);
                string strike = stepOutput.First().Message;
                Check(stepOutput.Count == 2 && (chinese ? strike.StartsWith("{{R|") && strike.EndsWith(StatusMark)
                    && strike.Contains(message == JunkDollarStrike ? "炸开了" : "刺中了目标")
                    : Plain(strike) == Plain(GameText.VariableReplace(message, hazard, player)))
                    && thornParticles.SequenceEqual(new[] { (chinese ? "*刺穿*" + StatusMark : "*impaled*",
                        ColorCoding.ConsequentialColorChar(null, player)) })
                    && liquidDamageRequest.GetStringParameter("Message") == impaler.DamageMessage && thornEffect == typeof(Bleeding),
                    "The real impaler strike lost its original emitters, damage or bleed request: " + string.Join(" / ", stepOutput));
            }
            Start();
            bool visible = player.Render.Visible;
            try
            {
                player.Render.Visible = false;
                impaler.HandleEvent(entry);
                Check(stepOutput.Count == 1 && thornParticles.Count == 0 && liquidDamageRequest != null,
                    "An invisible victim emitted the trap strike or lost damage.");
            }
            finally { player.Render.Visible = visible; }

            var reflector = new ReflectDamage { ParentObject = quilled, WorksOnSelf = true, ReflectPercentage = 25 };
            var beforeHit = new BeforeApplyDamageEvent { Object = quilled, Actor = player, Damage = new Damage(8) };
            beforeHit.Damage.AddAttribute("Electric");
            Start();
            thornsPowered = false;
            reflector.HandleEvent(beforeHit);
            Check(liquidDamageRequest == null && stepOutput.Count == 0, "An unpowered reflector emitted damage.");
            thornsPowered = true;
            reflector.HandleEvent(beforeHit);
            DamageLine("from %t damage reflection!", quilled, amount => "你因带刺旅人的伤害反弹受到" + amount + "点伤害！");
            Check(beforeHit.Damage.Amount == 8 && liquidDamageRequest.GetParameter<Damage>("Damage").HasAttribute("reflected")
                && player.hitpoints == 98 && stepOutput.Count == 2
                && (!chinese || stepOutput[0].Message.Contains("{{C|带刺旅人}}将2点伤害反弹给了你。" + StatusMark)),
                "Reflector lost the original damage, ordering or preamble: " + string.Join(" / ", stepOutput));

            var quills = new Quills { ParentObject = quilled, nMaxQuills = 150, _nQuills = 100, QuillsObject = hazard };
            AccessTools.Field(typeof(Quills), "_Blueprint").SetValue(quills, new GameObjectBlueprint
            {
                Name = "Quills",
                Tags = new Dictionary<string, string> { ["AbilityName"] = "Quill Fling", ["DisplayNameSingular"] = "quill" }
            });
            AccessTools.Field(typeof(Quills), "_ObjectName").SetValue(quills, "quills");
            Start();
            quills.QuillFling(player.CurrentCell, 1, Target: player);
            DamageLine("from %t quills!", quilled, amount => "你受到" + amount + "点伤害，被带刺旅人的棘刺刺伤！");
            Check(quills.nQuills == 99 && liquidDamageRequest.GetParameter<Damage>("Damage").HasAttribute("Quills"), "Quill fling changed its stock consumption or injury type.");
            Start();
            var unarmed = new Damage(10);
            unarmed.AddAttribute("Unarmed");
            quills._nQuills = 100;
            quills.HandleEvent(new TookDamageEvent { Actor = player, Object = quilled, Damage = unarmed });
            Check(quills.nQuills < 100 && liquidDamageRequest.GetStringParameter("Message") == null
                && liquidDamageRequest.GetParameter<Damage>("Damage").HasAttribute("reflected") && stepOutput.Count == 1
                && (!chinese || stepOutput[0].Message.Contains("你被{{C|带刺旅人}}的棘刺扎伤") && stepOutput[0].Message.Contains(StatusMark)),
                "Quill retaliation changed the stock damage or native display: " + string.Join(" / ", stepOutput));
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            hazard.RemovePart(hidden);
            Stat.Rnd = priorRandom;
            health._Value = priorHP;
            health.Penalty = priorPenalty;
            liquidDamageTarget = null;
            liquidDamageRequest = null;
            thornEffect = null;
            thornsPowered = false;
            thornParticles.Clear();
            damageUsesNativeEmit = false;
            stepOutput.Clear();
        }
        Console.WriteLine("Thorn sources: stock cactus, four impalers, powered reflection, and both quill routes.");
    }

    private static void VerifyTrapBranches(bool chinese, XRLCore core, GameObject actor, GameObject hazard, Type patch)
    {
        var impaler = new Impaler { ParentObject = hazard, NeedsToBeHidden = false, RequiresHostility = false, NotIfAllied = false };
        var walk = new InterruptAutowalkEvent { Actor = actor, Cell = hazard.CurrentCell };
        Check(!impaler.HandleEvent(walk) && walk.Because.StartsWith("you don't want to step on ")
            && walk.IndicateObject == hazard && !walk.AsThreat, "The original trap avoidance trigger or indication changed.");
        core.PlayerWalking = "?";
        lastThreat = null;
        AutoAct.Interrupt(walk.Because);
        string expected = chinese ? "因为你不想踩到东边的尖刺，你停止了探索。" + StatusMark
            : "You stop exploring because " + walk.Because + ".";
        Check(lastThreat != null && ColorUtility.StripFormatting(lastThreat) == expected
            && ReferenceEquals(GameObject.AutomoveInterruptBecause, walk.Because) && !AutoAct.IsActive()
            && lastThreatOptions == ('y', false, false, true), "Wrong trap interrupt text or original state: " + lastThreat);
        impaler.NeedsToBeHidden = true;
        hazard.AddPart(new Hidden { ParentObject = hazard }, DoRegistration: false);
        var hidden = new InterruptAutowalkEvent { Actor = actor, Cell = hazard.CurrentCell };
        Check(impaler.HandleEvent(hidden) && hidden.Because == null && hidden.IndicateObject == null, "A hidden trap was revealed by autowalk.");

        var present = AccessTools.Method(patch, "Present");
        string Render(string raw, bool strip = false) => (string)present.Invoke(null, new object[] { raw, hazard, actor, strip });
        string strike = Render(impaler.Message);
        string particle = Render(impaler.FloatMessage, true);
        string exploded = Render(JunkDollarStrike);
        Check(chinese ? strike.StartsWith("{{R|") && strike.Contains("刺中了目标！") && strike.EndsWith(StatusMark)
            && exploded.StartsWith("{{R|你听到一声脆响，随即") && exploded.Contains("炸开了！") && exploded.EndsWith(StatusMark)
            && particle == "*刺穿*" + StatusMark : strike == GameText.VariableReplace(impaler.Message, hazard, actor)
            && exploded == GameText.VariableReplace(JunkDollarStrike, hazard, actor) && particle == "*impaled*",
            "Trap strike or its particle changed: " + strike + " / " + exploded + " / " + particle);
        const string custom = "{{Y|Caught: =object.name=}}";
        Check(Render(custom, true) == GameText.VariableReplace(custom, hazard, actor, true), "Custom trap text was translated as a stock frame.");
    }

    private static void VerifyIllnessAndRestraint(bool chinese, GameObject actor, GameObject weapon, Type latchPatch)
    {
        const string hooked = "You are hooked!";
        const string nausea = "The poison begins to abate, but you still feel nauseous.";
        var illness = new Ill();
        Check(new Hooked().HookedMessage == (chinese ? "你被钩住了！" : hooked)
            && illness.Message == (chinese ? "毒性开始消退，但你仍然恶心。" : nausea), "A stock effect constructor missed its native XML.");
        var hookField = AccessTools.DeclaredField(typeof(Hooked), nameof(Hooked.HookedMessage));
        var fire = AccessTools.DeclaredMethod(typeof(Hooked), nameof(Hooked.FireEvent), new[] { typeof(Event) });
        var hookCode = PatchProcessor.GetCurrentInstructions(fire);
        Check(Enumerable.Range(0, hookCode.Count).Count(i => hookCode[i].LoadsField(hookField) && hookCode.Skip(i + 1).Take(10)
            .Any(op => op.operand is MethodInfo sink && sink.Name == "EmitPlayerMessage")) == 1,
            "The native Hooked message did not reach its original movement-failure log.");
        lastThreat = null;
        Check(illness.Apply(actor) && lastThreat == illness.Message && !lastThreatOptions.UsePopup,
            "The default illness was not emitted in its original log channel.");
        const string shakes = "You feel shaken and infirm.";
        var cardiac = new Ill(10, Message: shakes, StartMessageUsePopup: true);
        lastThreat = null;
        Check(cardiac.Apply(actor) && cardiac.Message == shakes && lastThreatOptions.UsePopup
            && lastThreat == (chinese ? "你感到浑身发抖，虚弱无力。" + StatusMark : shakes), "The illness popup or its stored message changed.");
        const string breakFree = "=subject.Does:break= free from =object.the.name=!";
        const string noWeapon = "=subject.Does:break= free from the hook maneuver!";
        string Free(string key, string raw) => Strings._T(key, raw).SetSubject(actor).SetObject(weapon).ToString();
        string with = Free("Hooked Effect Break Free Message", breakFree);
        string bare = Free("Hooked Effect Break Free Message No Weapon", noWeapon);
        Check(chinese ? ColorUtility.StripFormatting(with) == "你挣脱了尖刺的钩拽！" + StatusMark
            && bare == "你摆脱了钩拽！" + StatusMark : ColorUtility.StripFormatting(with) == "You break free from the spike trap!"
            && bare == "You break free from the hook maneuver!", "Wrong hook weapon/fallback messages: " + with + " / " + bare);

        var holder = AccessTools.Method(latchPatch, "Holder");
        var latch = new LatchedOnto { Object = actor, LatchedOnWeapon = weapon };
        string RenderHolder(bool secondPerson) => ColorUtility.StripFormatting((string)holder.Invoke(null,
            new object[] { latch, false, false, secondPerson }));
        Check(RenderHolder(false) == (chinese ? "尖刺" : "the spike trap"), "The unowned restraint name changed.");
        if (chinese)
            Check(ColorUtility.StripFormatting(latch.GetDetails()) == "被尖刺咬住了。\n挣脱前无法移动。" + StatusMark,
                "The details card lost the restraint source.");
        weapon.AddPart(weapon.Physics, DoRegistration: false);
        weapon.Physics.Equipped = actor;
        string possessive = RenderHolder(true);
        Check(possessive == (chinese ? "你的尖刺" : "your spike trap") && latch.LatchedOnWeapon == weapon,
            "The possessive restraint leaked an English pronoun or lost its weapon reference: " + possessive
            + ", equipped=" + (weapon.Equipped == actor) + ", proper=" + weapon.HasProperName + ", nowhere=" + weapon.IsNowhere());
        if (chinese)
            Check(ColorUtility.StripFormatting(latch.GetDetails()) == "被你的尖刺咬住了。\n挣脱前无法移动。" + StatusMark,
                "The details card lost the equipped restraint owner.");
        weapon.Physics.Equipped = null;
        Check(RenderHolder(false) == "being latched onto" && latch.LatchedOnWeapon == null,
            "The shared narration did not preserve the original removal and unknown-weapon key.");
        Check(latch.GetDetails() == (chinese ? "被咬住了。\n挣脱前无法移动。" + StatusMark
            : "Has been latched onto.\nCan't move without breaking free first."), "An unknown restraint changed the details card.");
    }

    private static void VerifyAutoexploreReasons(bool chinese, XRLCore core)
    {
        int previousDigging = AutoAct.Digging;
        try
        {
            foreach (var (action, digging, en, zh) in new[] {
                ("", 0, "acting", "行动"), ("?", 0, "exploring", "探索"), (".", 0, "waiting", "等待"),
                ("d", 1, "digging", "挖掘"), ("g", 0, "gathering", "采集"), ("o", 0, "acting", "行动"),
                ("r", 0, "resting", "休息"), ("z", 0, "resting", "休息"),
                ("a", 0, "attacking", "攻击"), ("d", 0, "moving", "移动"), ("N", 0, "moving", "移动"),
            })
            {
                AutoAct.Digging = digging;
                string actual = AutoAct.GetDescription(action, null);
                Check(actual == (chinese ? zh : en), "Wrong description from the original auto-action branch " + action + ": " + actual);
            }
        }
        finally
        {
            AutoAct.Digging = previousDigging;
        }
        var zone = Blank<Zone>();
        zone.Width = 2;
        zone.Height = 1;
        zone.ExploredMap = new bool[2];
        var start = new Cell(zone) { X = 0, Y = 0 };
        var east = new Cell(zone) { X = 1, Y = 0 };
        zone.Map = new[] { new[] { start }, new[] { east } };
        void Interrupt(string raw, string source, string translated)
        {
            Check(raw == source, "Autoexplore returned the wrong original reason: " + raw);
            core.PlayerWalking = "?";
            lastThreat = null;
            AutoAct.Interrupt(raw);
            string expected = chinese ? "因为" + translated + "，你停止了探索。" + StatusMark
                : "You stop exploring because " + source + ".";
            Check(lastThreat == expected && lastThreatOptions == ('y', false, false, true),
                "Incorrect autoexplore notice or channel: " + lastThreat);
            Check(GameObject.AutomoveInterruptBecause == raw && GameObject.AutomoveInterruptTurn == 42 && !AutoAct.IsActive(),
                "Autoexplore changed the stored reason, turn or active state.");
            lastThreat = null;
            AutoAct.Interrupt(raw);
            Check(lastThreat == null, "Inactive autoexplore logged another notice.");
        }

        AutoexploreGuard.Reset(zone);
        AutoexploreGuard.RecordStepHistory(start, "E");
        for (int i = 0; i < 5; i++)
            Check(AutoexploreGuard.DoSanityCheck(start, zone) == null, "Early blocked autoexplore exit.");
        Check(AutoexploreGuard.IsBlocked(1, 0) && AutoexploreGuard.IsDeadCell(1, 0), "Blocked neighbor bookkeeping changed.");
        Interrupt(AutoexploreGuard.DoSanityCheck(start, zone), "you can't move", "你动不了");

        AutoexploreGuard.Reset(zone);
        foreach (Cell step in new[] { start, east, start, east })
        {
            Check(AutoexploreGuard.DoSanityCheck(step, zone) == null, "Early autoexplore cycle exit.");
            AutoexploreGuard.RecordStepHistory(step, null);
        }
        Interrupt(AutoexploreGuard.DoSanityCheck(start, zone), "you are going in circles", "你在原地绕圈");

        AutoexploreGuard.Reset(zone);
        AutoexploreGuard.RecordStepHistory(start, null);
        for (int i = 0; i < 160; i++)
            Check(AutoexploreGuard.DoSanityCheck(start, zone) == null, "Early no-progress exit.");
        AutoAct.Digging = 1;
        Check(AutoexploreGuard.DoSanityCheck(start, zone) == null, "Digging incorrectly ended autoexplore.");
        AutoAct.Digging = 0;
        zone.ExploredMap[0] = true;
        Check(AutoexploreGuard.DoSanityCheck(start, zone) == null, "Exploration progress did not reset the counter.");
        for (int i = 0; i < 160; i++)
            Check(AutoexploreGuard.DoSanityCheck(start, zone) == null, "Early no-progress exit after reset.");
        Interrupt(AutoexploreGuard.DoSanityCheck(start, zone), "you aren't making progress exploring the area", "探索这片区域一直没有进展");
        Console.WriteLine("Auto act: nine original description paths and three exploration interrupt reasons.");
    }

    private static void VerifyAmmoText(bool chinese)
    {
        const string color = "{{Y|";
        string name = color + (chinese ? "测试枪" : "Test Gun") + "}}";
        var weapon = new GameObject { Render = new Render { DisplayName = name }, GenderName = "neuter", PronounSetName = "" };
        GC.SuppressFinalize(weapon);
        weapon.SetBlueprint(new GameObjectBlueprint { Name = "Ammo fixture", Tags = new Dictionary<string, string>() });
        weapon.SetIntProperty("ProperNoun", 1);
        var magazine = new MagazineAmmoLoader { ParentObject = weapon };
        var bio = new BioAmmoLoader { ParentObject = weapon, Available = 0 };
        var cooldown = new CooldownAmmoLoader { ParentObject = weapon, LastFireTimeTick = The.Game.TimeTicks - 1, Readout = true };
        AccessTools.Field(typeof(CooldownAmmoLoader), "CurrentCooldown").SetValue(cooldown, 3);
        void Text(string value, string zh, string en)
        {
            Check(value.Contains(name) && value.Contains(chinese ? zh : en),
                "Ammo failure lost its name, color or language: " + value + " / " + (chinese ? zh : en));
        }
        foreach (var (part, zh, en) in new (IPart Part, string Zh, string En)[] {
            (magazine, "的弹药已耗尽", "no more ammo"),
            (bio, "的弹药已耗尽", "exhausted"),
            (cooldown, "冷却 2 回合", "2 more rounds"),
        })
        {
            var check = new CheckLoadAmmoEvent();
            var load = new LoadAmmoEvent();
            Check(!part.HandleEvent(check) && !part.HandleEvent(load), "A rejected ammo event unexpectedly succeeded.");
            Text(check.Message, zh, en);
            Text(load.Message, zh, en);
            check.Message = load.Message = "custom ammo refusal";
            Check(!part.HandleEvent(check) && !part.HandleEvent(load) && check.Message == load.Message
                && load.Message == "custom ammo refusal", "An existing ammo refusal was overwritten.");
        }
        var electricity = new ElectricalDischargeLoader { ParentObject = weapon };
        var energy = new EnergyAmmoLoader { ParentObject = weapon };
        var liquid = new LiquidAmmoLoader { ParentObject = weapon };
        var cooled = new ModLiquidCooled { ParentObject = weapon };
        Text(electricity.GetStatusMessage(ActivePartStatus.Unpowered), "咔哒", "click");
        Text(energy.GetStatusMessage(ActivePartStatus.Unpowered), "咔嗒", "click");
        Text(liquid.GetStatusMessage(ActivePartStatus.ProcessInputMissing), "没有装液体", "empty");
        Text(liquid.GetStatusMessage(ActivePartStatus.ProcessInputInvalid), "液体不对", "correct liquid");
        Text(cooled.GetStatusMessage(ActivePartStatus.ProcessInputMissing), "摩擦声", "grinding noise");
        foreach (var (status, zh, en) in new[] {
            (ActivePartStatus.EMP, "电磁脉冲", "electromagnetic pulse"),
            (ActivePartStatus.ProcessInputMissing, "无燃料", "unfueled"),
            (ActivePartStatus.SwitchedOff, "已关闭", "switched off"),
            (ActivePartStatus.Booting, "仍在预热", "still warming up"),
            (ActivePartStatus.Operational, "无法运作", "nonfunctional"),
        })
            Text(energy.GetStatusMessage(status), zh, en);
        Console.WriteLine("Missile ammo: seven stock producers under the Workshop strings, preflight and load refusal messages, status phrases and English fallbacks passed.");

        var projectile = new Projectile { ParentObject = weapon };
        foreach (var (direction, zh) in new[] { ("N", "北边"), ("SE", "东南边"), ("U", "上方"), (".", "附近"), ("?", "某处") })
        {
            string raw = XRL.Rules.Directions.GetIncomingDirectionDescription(direction);
            string sentence = HallelujahJeff.QudZhWorkshopProbe.ProjectileFlightText.Passing("a bullet whizzes", " past ",
                raw, ".", weapon, projectile);
            Check(sentence == (chinese ? name + "从" + zh + "嗖地掠过。" + StatusMark : "a bullet whizzes past " + raw + "."),
                "Projectile direction from Workshop XML did not render: " + raw + " => " + sentence);
        }
        Console.WriteLine("Projectile direction: actual Workshop direction strings and default motion passed.");
    }

    private static void VerifyExpandedDirections(bool chinese)
    {
        foreach (var (keys, en, zh) in new[] {
            ("N n", "north", "北"), ("S s", "south", "南"), ("E e", "east", "东"), ("W w", "west", "西"),
            ("NW nw", "northwest", "西北"), ("NE ne", "northeast", "东北"),
            ("SW sw", "southwest", "西南"), ("SE se", "southeast", "东南"),
            ("U u <", "up", "向上"), ("D d >", "down", "向下"), (".", "here", "此处"), ("?", "somewhere", "某处"),
        })
        {
            foreach (string key in keys.Split(' '))
            {
                string rendered = XRL.Rules.Directions.GetExpandedDirection(key);
                Check(rendered == (chinese ? zh : en), "Expanded direction changed: " + key + " => " + rendered);
            }
        }
        foreach (string key in new[] { "Ne", "other", "", null })
            Check(XRL.Rules.Directions.GetExpandedDirection(key) == key, "Unknown expanded direction changed: " + key);
        Console.WriteLine("Expanded directions: stock receiver, all twelve outputs, aliases and unknown inputs passed.");
    }

    private static void WithWorkshopStatusStrings(bool chinese, string workshop, Action verify)
    {
        // Reload the strings in the dependency's actual order, then restore the probe's isolated catalogue.
        var roots = (Dictionary<string, List<DataFile>>)AccessTools.Field(typeof(DataManager), "XMLFilesByRoot").GetValue(null);
        roots.TryGetValue("strings", out var before);
        var cache = Array.ConvertAll(new[] { "Strings", "CStrings", "OrderAdjust", "COrders" },
            name => AccessTools.Field(typeof(StringsLoader), name));
        var saved = Array.ConvertAll(cache, field => field.GetValue(null));
        var workshopPaths = new List<string>();
        try
        {
            if (chinese)
            {
                var ordered = new List<DataFile>();
                foreach (string path in Directory.GetFiles(workshop, "Strings*.xml"))
                {
                    string name = "status-notice-workshop-" + Path.GetFileName(path).ToLowerInvariant();
                    DataManager.contents.Add(name, File.ReadAllText(path));
                    workshopPaths.Add(name);
                    ordered.Add(new DataFile { Path = name });
                }
                ordered.AddRange(before);
                roots["strings"] = ordered;
                cache[0].SetValue(null, null);
                StringsLoader.LoadStrings();
            }
            verify();
        }
        finally
        {
            if (before != null)
                roots["strings"] = before;
            foreach (string path in workshopPaths)
                DataManager.contents.Remove(path);
            for (int index = 0; index < cache.Length; index++)
                cache[index].SetValue(null, saved[index]);
        }
    }

    private static (GameObject Actor, GameObject Hostile) spotHostility;

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.IsRelevantHostile))]
    private static class SpotHostilityProbe
    {
        private static bool Prefix(GameObject __instance, GameObject Object, ref bool __result)
        {
            if (__instance != spotHostility.Actor)
                return true;
            __result = Object == spotHostility.Hostile;
            return false;
        }
    }

    private sealed class SpotPerceptionProbe : IPart
    {
        public IPart Route;

        public override bool WantEvent(int id, int cascade)
            => id == PooledEvent<ExtraHostilePerceptionEvent>.ID || base.WantEvent(id, cascade);

        public override bool HandleEvent(ExtraHostilePerceptionEvent e)
            => Route?.HandleEvent(e) ?? base.HandleEvent(e);
    }

    private sealed class SpotNameProbe : IPart
    {
        public override bool WantEvent(int id, int cascade)
            => id == GetDisplayNameEvent.ID || base.WantEvent(id, cascade);

        public override bool HandleEvent(GetDisplayNameEvent e)
        {
            e.ReplacePrimaryBase(e.Visible ? "岩卫兵" : "{{Y|一阵响动}}");
            return base.HandleEvent(e);
        }
    }

    private static void VerifyHostileSpotNotices(bool chinese, GameObject actor, GameObject hostile, XRLCore core)
    {
        var zone = new Zone(80, 25);
        actor.Physics = new Physics { ParentObject = actor, _CurrentCell = zone.GetCell(4, 4) };
        hostile.Physics = new Physics { ParentObject = hostile, _CurrentCell = zone.GetCell(4, 2) };
        hostile.Render = new Render { DisplayName = "岩卫兵", Visible = false };
        hostile.AddPart(new Combat { ParentObject = hostile }, DoRegistration: false);
        hostile.AddPart(new SpotNameProbe { ParentObject = hostile }, DoRegistration: false);
        hostile.CurrentCell.Objects.Add(hostile);

        core.Game.ZoneManager = Blank<ZoneManager>();
        core.Game.ActionManager = new ActionManager();
        core.Game.ActionManager.ActionQueue.Enqueue(hostile);
        var router = actor.AddPart(new SpotPerceptionProbe { ParentObject = actor }, DoRegistration: false);
        var device = new GameObject();
        GC.SuppressFinalize(device);
        device.SetBlueprint(new GameObjectBlueprint { Name = "Sensor fixture" });
        device.AddPart(new CyberneticsBaseItem { ParentObject = device, ImplantedOn = actor }, DoRegistration: false);
        var routes = new (IPart Part, Effect Effect, string Raw, string Local)[]
        {
            (new CyberneticsElectromagneticSensor { ParentObject = device },
                new SenseRobotEffect { Listener = actor, Device = device, Identified = true }, "detect", "探测到"),
            (new SensePsychic { ParentObject = actor },
                new SensePsychicEffect { Listener = actor, Identified = true }, "sense", "感知到"),
            (new HeightenedHearing { ParentObject = actor },
                new HeightenedHearingEffect { Listener = actor, Identified = true }, "hear", "听到"),
            (new HeightenedSmell { ParentObject = actor },
                new HeightenedSmellEffect { Smeller = actor, Identified = true }, "smell", "闻到"),
        };
        spotHostility = (actor, hostile);
        try
        {
            string standard = actor.GenerateSpotMessage(hostile, Description: chinese ? "探索" : "exploring", treatAsVisible: true);
            Check(standard.Contains("岩卫兵") && (chinese ? standard.StartsWith("你看见北边的") && standard.EndsWith("，于是中止了探索。" + StatusMark)
                : standard.StartsWith("You see ") && standard.EndsWith(" and stop exploring.")), "Wrong visible hostile notice: " + standard);
            foreach (var route in routes)
            {
                router.Route = route.Part;
                route.Effect.Object = hostile;
                hostile.Effects.Add(route.Effect);
                string verb = chinese ? route.Local : route.Raw;
                Check(ExtraHostilePerceptionEvent.Check(actor, out var target, out string actual, out bool visible)
                    && actual == verb && target == hostile && !visible, "Wrong original perception event result: " + actual);

                core.PlayerWalking = "?";
                lastPopup = null;
                stepOutput.Clear();
                Check(AutoAct.ShouldHostilesInterrupt("?", logSpot: false, popSpot: true, CheckingPrior: true)
                    && core.PlayerWalking == "?" && stepOutput.Count == 0, "Incorrect before-start perception channel or state.");
                string alert = chinese ? "你" + verb + "北边的{{Y|一阵响动}}" : "You " + verb;
                Check(lastPopup != null && lastPopup.StartsWith(alert)
                    && lastPopup.EndsWith(chinese ? "，于是没有开始探索。" + StatusMark : ", so you refrain from exploring.")
                    && !lastPopup.Contains("岩卫兵"), "Incorrect or revealing hostile popup: " + lastPopup);

                lastPopup = null;
                stepOutput.Clear();
                Check(AutoAct.CheckHostileInterrupt(logSpot: true) && core.PlayerWalking == ""
                    && lastPopup == null && stepOutput.Count == 1, "Incorrect active interruption channel or state.");
                string message = stepOutput[0].Message;
                Check(message.StartsWith(alert)
                    && message.EndsWith(chinese ? "，于是中止了探索。" + StatusMark : " and stop exploring.")
                    && !message.Contains("岩卫兵"), "Incorrect or revealing hostile log: " + message);
                hostile.Effects.Remove(route.Effect);
            }

            core.PlayerWalking = "?";
            stepOutput.Clear();
            Check(!ExtraHostilePerceptionEvent.Check(actor, out var missing, out string fallback, out bool visibleFallback)
                && missing == null && fallback == (chinese ? "感知到" : "perceive") && !visibleFallback,
                "Wrong default perception verb or missing-target result: " + fallback);
            Check(!AutoAct.CheckHostileInterrupt(logSpot: true) && core.PlayerWalking == "?" && stepOutput.Count == 0,
                "Perception interrupted without a matching effect.");
            AutoAct.Interrupt(hostile, ShowIndicator: false, IsThreat: true);
            Check(core.PlayerWalking == "" && stepOutput.Count == 1 && lastStepLogColor == "r"
                && stepOutput[0].Message.Contains("岩卫兵") && !stepOutput[0].Message.Contains("一阵响动"),
                "The visible interruption lost its original name or red output.");
        }
        finally
        {
            spotHostility = default;
            router.Route = null;
        }
        System.Console.WriteLine("Hostile spots: 4 stock sensors, pre-action popup, live interruption, hidden name and red visible route.");
    }

    private static void VerifyCombatDisplayParts(bool chinese, GameObject actor)
    {
        var body = new Body { ParentObject = actor };
        var root = body._Body = new BodyPart("Body", "body", "body", body);
        var arm = new BodyPart("Arm", "arm", "arm", body);
        var hand = new BodyPart("Hand", "hand", "hand", body) { Abstract = true };
        body.DismemberedParts = new List<Body.DismemberedPart>();
        Check(body.GetMissingLimbsDescription(PrependNewlineIfContent: true) == null, "An empty injury summary added text.");
        body.DismemberedParts.Add(new Body.DismemberedPart { Part = arm });
        string uncounted = body.GetMissingLimbsDescription();
        string armName = MissingLimbsDisplayPatch.PartName(arm);
        Check(chinese ? HasChinese(armName) && uncounted == "你缺少" + armName + "。" + StatusMark
            : uncounted.Contains("missing") && uncounted.Contains("arm"), "Missing a single unique limb: " + uncounted);
        body.DismemberedParts.Add(new Body.DismemberedPart { Part = arm });
        string counted = body.GetMissingLimbsDescription(PrependNewlineIfContent: true);
        Check(chinese ? counted == "\n你缺少2条" + armName + "。" + StatusMark : counted.StartsWith("\n") && counted.Contains("two arms"),
            "Missing two limbs or original newline: " + counted);
        body.DismemberedParts.Add(new Body.DismemberedPart { Part = hand });
        string disabled = body.GetMissingLimbsDescription();
        Check(chinese ? disabled == "你缺少2条" + armName + "，因此无法使用" + MissingLimbsDisplayPatch.PartName(hand) + "。" + StatusMark
            : disabled.Contains("two arms") && disabled.Contains("not have the use of") && disabled.Contains("hand"), "Wrong disability clause: " + disabled);
        Check(ReferenceEquals(body._Body, root) && body.DismemberedParts.Select(part => part.Part).SequenceEqual(new[] { arm, arm, hand }),
            "A display changed the actual missing limbs.");

        var picker = AccessTools.DeclaredMethod(typeof(PickTarget), nameof(PickTarget.ShowPicker));
        Check(Harmony.GetPatchInfo(picker)?.Prefixes.Any(patch => patch.PatchMethod.DeclaringType == typeof(CombatTargetPickerPatch)) == true,
            "The picker does not invoke its label projection.");
        foreach (var (source, translation) in new (string, string)[] { ("Move where?", "移到哪里？"), ("Attack where?", "攻击哪里？"),
            ("Pick Target", "选择目标"), ("Companion Attack Target", "指定同伴攻击目标"), ("Companion Move To", "指定同伴移动地点"),
            ("Telekinesis", "念力"), ("Conveyor Start", "传送带起点"), ("Conveyor End", "传送带终点"), (null, null), ("Custom", "Custom") })
        {
            string label = source;
            CombatTargetPickerPatch.Prefix(ref label);
            Check(label == (chinese && source != translation ? translation + StatusMark : source), "Wrong picker label: " + label);
        }
        var seeker = AccessTools.DeclaredMethod(typeof(PsychicHunterSystem), nameof(PsychicHunterSystem.CreateSeekerHunters));
        var rank = AccessTools.DeclaredMethod(typeof(SeekerRankDisplayPatch), "Rank");
        Check(PatchProcessor.GetCurrentInstructions(seeker).Count(op => op.Calls(rank)) == 1,
            "The original seeker title did not bind its selected rank.");
        foreach (var (source, translation) in new[] { ("Osprey", "鹗"), ("Harrier", "鹞"), ("Owl", "鸮"),
            ("Condor", "兀鹫"), ("Strix", "夜枭"), ("Eagle", "鹰"), ("Rukh", "大鹏"), ("Custom", "Custom") })
            Check(SeekerRankDisplayPatch.Rank(source) == (chinese ? translation : source), "Wrong psychic hunter rank: " + source);

        var limb = new GameObject();
        GC.SuppressFinalize(limb);
        limb.SetBlueprint(new GameObjectBlueprint { Name = "Fixture severed limb" });
        limb.AddPart(new DismemberedProperties { ParentObject = limb, BodyPart = arm, SourceBlood = "blood-1000" }, DoRegistration: false);
        var description = limb.AddPart(new Description { ParentObject = limb }, DoRegistration: false);
        var liquidTable = AccessTools.DeclaredField(typeof(LiquidVolume), "_Liquids");
        object savedLiquids = liquidTable.GetValue(null);
        var blood = new BaseLiquid { ID = "blood", Blueprint = Blank<LiquidBlueprint>() };
        blood.Blueprint.DisplayName = chinese ? "{{r|血液}}" : "{{r|blood}}";
        liquidTable.SetValue(null, new StringMap<BaseLiquid> { ["blood"] = blood });
        try
        {
            foreach (string source in new[] { "Dried blood crusts on the severed arm of a {{M|岩卫兵}}.", "干涸的 blood 在 {{M|岩卫兵}} 断落的 arm 上结成了硬壳。", "Custom scar." })
            {
                description._Short = source;
                string shown = description.GetShortDescription(AsIfKnown: true, NoConfusion: true);
                string expected = chinese && source != "Custom scar."
                    ? "干涸的" + blood.GetName() + "在{{M|岩卫兵}}断落的" + armName + "上结成了硬壳。" + StatusMark : source;
                Check(shown == expected && description._Short == source, "Wrong severed limb inspection: " + shown);
            }
        }
        finally { liquidTable.SetValue(null, savedLiquids); }
        Console.WriteLine("Combat display: missing limbs, severed inspection, eight picker labels and seven seeker ranks.");
    }

    private static void VerifyTwoHeadedReasons(bool chinese, GameObject actor, GameObject other)
    {
        try
        {
            other.GetBlueprint().Tags["Robot"] = "";
            var cases = new (Effect Effect, string Raw, string Local)[]
            {
                (new Asleep(), "{{c|asleep}}", "{{c|昏睡}}"),
                (new Asleep { Object = other }, "{{c|sleep mode}}", "{{c|休眠中}}"),
                (new Confused(), "{{R|confused}}", "{{R|困惑}}"),
                (new Dazed(), "{{C|dazed}}", "{{C|眩晕}}"),
                (new Disoriented(), "{{r|disoriented}}", "{{r|迷失方向}}"),
                (new Distracted(), "distracted by a decoy", "诱饵造成的分心"),
                (new FuriouslyConfused(), "{{R|FURIOUS}}", "{{R|狂怒}}"),
                (new Lovesick(), "{{lovesickness|lovesick}}", "{{lovesickness|相思}}"),
                (new Shaken(), "shaken", "惊惶"),
                (new Shamed(), "{{r|shamed}}", "{{r|羞愧}}"),
                (new WarmingUp(), "{{C|warming up}}", "{{C|蓄势状态}}"),
                (new Exhausted(), "{{K|exhausted}}", "{{K|疲惫不堪}}"),
                (new Terrified(), "{{W|terrified}}", "{{W|惊恐}}"),
                (new Stun(), "{{C|stunned}}", "{{C|震慑}}"),
                (new ShatterMentalArmor(), "{{psionic|psionically cleaved}}", "{{psionic|灵能破甲}}"),
                (new Stuck(), "stuck", "束缚"),
                (new FixtureEmptyEffect(), null, null),
            };
            var mutation = new TwoHeaded { ParentObject = actor };
            var head = new BodyPart { Type = "Head", Name = "head", IgnorePosition = true, Abstract = true };
            foreach (var fixture in cases)
            {
                string state = fixture.Effect.GetStateDescription();
                if (!chinese)
                    Check(state == fixture.Raw, "Wrong English effect state: " + state);
                foreach (bool definite in new[] { false, true })
                {
                    string eno = fixture.Raw == null ? (definite ? "the effect" : "a mental state") : "being " + fixture.Raw;
                    string zho = fixture.Local ?? (definite ? "该效果" : "某种心智状态");
                    stepOutput.Clear();
                    mutation.PrintMessage(head, fixture.Effect, definite);
                    string expected = chinese ? "多亏了头部，你摆脱了" + zho + "！" + StatusMark
                        : "Your head helps you shake off " + eno + "!";
                    Check(stepOutput.Count == 1 && stepOutput[0] == ("log", expected, true) && lastStepLogColor == "g",
                        "Incorrect Two-Headed notice: " + string.Join(", ", stepOutput));
                    Check(fixture.Effect.GetStateDescription() == state, "Two-Headed changed an original effect description.");
                }
            }
            head.Plural = true;
            stepOutput.Clear();
            mutation.PrintMessage(head, new Confused());
            Check(stepOutput.Count == 1 && stepOutput[0].Message.Contains(chinese ? "你摆脱了" : "help you shake off"),
                "Incorrect plural head agreement.");
            mutation.ParentObject = other;
            stepOutput.Clear();
            mutation.PrintMessage(head, new Confused());
            Check(stepOutput.Count == 0, "An uncontrolled actor emitted a Two-Headed notice.");
            other.Brain = new Brain { ParentObject = other };
            ((GameObjectReference)AccessTools.Field(typeof(Brain), "LeaderReference").GetValue(other.Brain)).Set(actor);
            mutation.PrintMessage(head, new Confused());
            Check(stepOutput.Count == 0, "An invisible controlled companion emitted a Two-Headed notice.");
            visibleNarrationFixture = other;
            narrativeNames = new Dictionary<GameObject, string> { [other] = "{{G|霜叶}}" };
            mutation.PrintMessage(head, new Confused());
            Check(stepOutput.Count == 1 && lastStepLogColor == "g"
                && (chinese ? stepOutput[0].Message.Contains("{{G|霜叶}}摆脱了{{R|困惑}}！")
                    : stepOutput[0].Message.Contains("霜叶") && stepOutput[0].Message.EndsWith("shake off being {{R|confused}}!")),
                "A visible companion lost its name or log output: " + string.Join(", ", stepOutput));
        }
        finally
        {
            visibleNarrationFixture = null;
            narrativeNames = null;
        }
    }

    private sealed class FixtureEmptyEffect : Effect
    {
        public override string GetStateDescription() => null;
    }
}
