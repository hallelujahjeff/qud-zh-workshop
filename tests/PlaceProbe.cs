using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading.Tasks;
using System.Xml.Linq;
using ConsoleLib.Console;
using Genkit;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using JoppaTutorial;
using HistoryKit;
using Newtonsoft.Json.Linq;
using Qud.API;
using Qud.UI;
using XRL;
using XRL.Annals;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Core;
using XRL.Help;
using XRL.Liquids;
using XRL.Names;
using Strings = XRL.Language.Strings;
using XRL.Rules;
using XRL.Serialization;
using XRL.UI;
using XRL.World;
using XRL.World.Anatomy;
using XRL.World.Biomes;
using XRL.World.ObjectBuilders;
using XRL.World.Effects;
using XRL.World.Loaders;
using XRL.World.Parts;
using XRL.World.Text;
using XRL.World.Conversations;
using XRL.World.WorldBuilders;
using XRL.World.ZoneBuilders;

internal static partial class QuestPreviewProbe
{
    private static List<(string Channel, string Text)> placeOutput;

    [HarmonyPatch(typeof(IBaseJournalEntry), nameof(IBaseJournalEntry.DisplayMessage))]
    private static class JournalNoticeProbe
    {
        private static bool Prefix(string Message)
        {
            if (placeOutput == null)
                return true;
            placeOutput.Add(("journal", Message));
            return false;
        }
    }

    private static bool VerifyPlaces(Harmony harmony, bool chinese, string catalogPath, string gameData, string workshop, string auditDirectory)
    {
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        var generation = Assembly.GetExecutingAssembly().GetType(ns + "PlaceNameGenerationPatch");
        if (generation == null)
            return false;
        var generator = AccessTools.Method(typeof(NameStyle), nameof(NameStyle.Generate));
        Check(PatchProcessor.GetCurrentInstructions(generator).Count(instruction => instruction.operand is MethodInfo method
            && method.DeclaringType == generation && method.Name == "Append") == 7, "Wrong number of stock name draw bindings.");

        var oldCore = XRLCore.Core;
        var oldRandom = Stat.Rnd;
        var oldNamingRandom = Stat.Rand;
        var oldTerminal = CyberneticsTerminal.Instance;
        var oldMaps = JournalAPI.MapNotes;
        var oldObservations = JournalAPI.Observations;
        var oldSultans = JournalAPI.SultanNotes;
        var core = (XRLCore)FormatterServices.GetUninitializedObject(typeof(XRLCore));
        var game = (XRLGame)FormatterServices.GetUninitializedObject(typeof(XRLGame));
        var player = (GameObject)FormatterServices.GetUninitializedObject(typeof(GameObject));
        GC.SuppressFinalize(player);
        player.RegisteredEvents = EventRegistry.Get();
        player.PartsList = new PartRack(8);
        player.IntProperty = new Dictionary<string, int>();
        game.StringGameState = new Dictionary<string, string>();
        game.IntGameState = new Dictionary<string, int>();
        game.BooleanGameState = new Dictionary<string, bool>();
        game.ObjectGameState = new Dictionary<string, object>();
        game.Int64GameState = new Dictionary<string, long>();
        game.RegisteredEvents = EventRegistry.Get();
        game.Player = new GamePlayer { _Body = player };
        game.TimeTicks = 43602;
        core.Game = game;
        XRLCore.Core = core;
        CyberneticsTerminal.Instance = (CyberneticsTerminal)FormatterServices.GetUninitializedObject(typeof(CyberneticsTerminal));
        JournalAPI.MapNotes = new List<JournalMapNote>();
        JournalAPI.Observations = new List<JournalObservation>();
        JournalAPI.SultanNotes = new List<JournalSultanNote>();
        placeOutput = new List<(string Channel, string Text)>();
        try
        {
            const string stateKey = "QudL10n.RightPanel.PresentedPlace.";
            var style = new NameStyle
            {
                Name = "Qudish Site",
                Format = "TitleCase",
                PrefixAmount = "1",
                PostfixAmount = "1",
                HyphenationChance = 100,
                Prefixes = new List<NamePrefix> { new NamePrefix { Name = "a" } },
                Postfixes = new List<NamePostfix> { new NamePostfix { Name = "bal" } },
            };
            string raw = style.Generate();
            string translated = chinese ? "阿·巴尔" : raw;
            Check(raw == "A-Bal", "Actual stock name was altered: " + raw);
            Check(chinese ? game.StringGameState[stateKey + raw] == translated : game.StringGameState.Count == 0,
                "Name generation did not remember the expected display.");

            // Use the same stock method and RNG seed with and without the name hook.
            style.Prefixes.Add(new NamePrefix { Name = "ala", Weight = 5 });
            style.Postfixes.Add(new NamePostfix { Name = "kesh", Weight = 3 });
            string[] DrawNames()
            {
                Stat.Rnd = new Random(90521);
                Stat.Rand = new Random(10429);
                return Enumerable.Range(0, 24).Select(_ => style.Generate()).Append(Stat.Rnd.Next().ToString())
                    .Append(Stat.Rand.Next().ToString()).ToArray();
            }
            var patched = DrawNames();
            harmony.Unpatch(generator, HarmonyPatchType.Transpiler, harmony.Id);
            try
            {
                Check(DrawNames().SequenceEqual(patched), "Name hook changed the original choices or random sequence.");
            }
            finally
            {
                harmony.CreateClassProcessor(generation).Patch();
            }

            style.Prefixes = new List<NamePrefix> { new NamePrefix { Name = "FixtureMissingSyllable" } };
            string unknown = style.Generate();
            Check(!game.StringGameState.ContainsKey(stateKey + unknown), "An incomplete name was saved as translated.");

            style.Prefixes = new List<NamePrefix> { new NamePrefix { Name = "a" } };
            style.Postfixes = new List<NamePostfix> { new NamePostfix { Name = "bal" } };
            int terrainCount = VerifyTerrainNames(style, raw, translated, chinese, catalogPath, gameData);
            int settlements = VerifySettlementNames(chinese, catalogPath, gameData);
            VerifyNameStyleTerms(chinese, catalogPath, gameData, auditDirectory);
            int ruins = 0;
            WithWorkshopStatusStrings(chinese, workshop, () =>
            {
                ruins = VerifyRuinsNames(harmony, style, raw, translated, chinese, catalogPath);
                VerifyRuinsDisplay(chinese, catalogPath);
                VerifyGeneratedPlaceRouting(chinese);
            });
            VerifyZoneCaptions(raw, translated, chinese, catalogPath);
            WithWorkshopStatusStrings(chinese, workshop, () =>
            {
                VerifyNamedZoneAndTerrainNotes(chinese, raw, translated);
                VerifyCryptWallDescriptions(chinese, catalogPath);
                VerifyTravelEncounterPrompts(chinese, catalogPath);
                VerifyRingGateNames(chinese, raw, translated);
                VerifyShrineLiquids(chinese, gameData, workshop);
                VerifyCrypticAdjective(chinese);
            });

            var note = new JournalMapNote { Category = "Historic Sites", Text = raw, ID = "harmony-generated-place" };
            var displayCache = AccessTools.Field(typeof(JournalMapNote), "_displayText");
            displayCache.SetValue(note, raw + "\n{{Y|Directions fixture}}");
            Check(note.GetDisplayText() == translated + "\n{{Y|Directions fixture}}" && note.Text == raw
                && (string)displayCache.GetValue(note) == raw + "\n{{Y|Directions fixture}}",
                "Map note changed the raw name, cached text or layout.");
            var custom = new JournalMapNote { Category = "Named Locations", Text = "Bethesda Susa", ID = "harmony-player-place" };
            displayCache.SetValue(custom, custom.Text);
            Check(custom.GetDisplayText() == "Bethesda Susa", "A player-authored name was translated.");

            var forgotten = new JournalMapNote { Category = "Ruins", Text = QudHistoryFactory.GetForgottenRuinsName() };
            forgotten.Reveal("fixture");
            Check(placeOutput.Count == 1 && placeOutput[0].Channel == "journal"
                && (chinese ? placeOutput[0].Text == "你把一处失落遗迹的位置记在日志的「{{W|地点 > 遗迹}}」栏。"
                    : placeOutput[0].Text.Contains("some forgotten ruins")), "Wrong forgotten ruin notice.");
            Check(forgotten.Revealed && forgotten.LearnedFrom == "fixture" && forgotten.Time == game.TimeTicks,
                "Map reveal state or time changed.");
            var silent = new JournalMapNote { Category = "Historic Sites", Text = raw };
            silent.Reveal("fixture", true);
            Check(placeOutput.Count == 1 && silent.Revealed, "A silent map reveal emitted output or skipped the original update.");
            forgotten.Reveal("again");
            Check(placeOutput.Count == 1 && forgotten.LearnedFrom == "fixture", "The same discovery emitted twice.");
            int revealCount = VerifyMapNoticeVariants(raw, translated, chinese, catalogPath);
            VerifyComposedMapSecrets(raw, translated, chinese, catalogPath, displayCache);
            VerifyJournalLandmarkDirections(chinese, catalogPath, game);
            VerifyWorldBuilderSecrets(chinese, catalogPath, gameData, game, displayCache, auditDirectory);
            VerifyMerchantLairSecrets(chinese, catalogPath, gameData, game, displayCache, auditDirectory);
            WithStandaloneHistorySpice(chinese, catalogPath, gameData, auditDirectory,
                (_, _) => VerifyHistoricJournal(raw, translated, chinese));
            WithWorkshopStatusStrings(chinese, workshop, () => VerifyQuestJournalDisplays(chinese, game));
            JournalAPI.MapNotes.Clear();

            string header = chinese ? "埃列什基伽勒带来了来自薄界的见解：\n\n"
                : "Ereshkigal delivers insight from the Thin World:\n\n";
            JournalAPI.MapNotes.Add(note);
            ActivateTerminal(note, header + (chinese ? "地点：" + translated : "The location of " + raw));
            Check(placeOutput[1].Channel == "journal"
                && (chinese ? placeOutput[1].Text == "你把" + translated + "的位置记在日志的「{{W|地点 > 历史遗址}}」栏。"
                    : placeOutput[1].Text.Contains(raw)), "Wrong historic site notice after terminal popup.");

            var observation = new JournalObservation { Text = "Rumor fixture", ID = "harmony-rumor" };
            JournalAPI.Observations.Add(observation);
            ActivateTerminal(observation, header + observation.Text);
            Check(placeOutput[1].Channel == "journal", "Terminal reveal order changed for a regular journal note.");
            VerifyPlayerTurnDisplays(chinese, catalogPath, workshop, game);
            VerifyClassicInterface(chinese, catalogPath, workshop, gameData);
            WithWorkshopStatusStrings(chinese, workshop, () => VerifyFactionScreens(chinese, game));
            VerifyOptionsDisplay(chinese, catalogPath, gameData);
            VerifyBelongingsDisplay(chinese, catalogPath, workshop);
            VerifyStartupDisplay(chinese, catalogPath, workshop);
            VerifyGritGateScreens(chinese, catalogPath, auditDirectory);
            VerifyCyberneticsTerminal(chinese, catalogPath, auditDirectory);
            string nativeStrings = Path.Combine(Path.GetDirectoryName(catalogPath), "QudZhBase.Strings.zh.xml");
            if (File.Exists(nativeStrings))
            {
                var mod = Blank<ModInfo>();
                mod.ID = ScopedStringLoadPatch.ModId;
                WithProbeStringLayer(chinese, () => new[] { nativeStrings }, () =>
                {
                    VerifyInvalidRedemption(chinese, auditDirectory);
                    VerifySaveFailure(chinese, game, auditDirectory);
                    VerifyOldSavePopupText(chinese, auditDirectory);
                    VerifyLoadErrorPopups(chinese, auditDirectory);
                    VerifyArchivedFixedOutlets(chinese, auditDirectory);
                    VerifyArchivedSkillAndItemOutlets(chinese, auditDirectory);
                    VerifyArchivedTonicAndReputation(chinese, auditDirectory, game);
                    VerifyArchivedEquipmentRules(chinese, auditDirectory);
                    VerifyArchivedMutationHighlight(chinese, auditDirectory, Path.GetDirectoryName(nativeStrings));
                    VerifyNativeMissingInventoryAbility(chinese, auditDirectory);
                }, mod, standaloneOnly: true);
                WithProbeStringLayer(chinese, () => new[] { nativeStrings, catalogPath }, () =>
                {
                    VerifyTerminalDimensionInsight(chinese, header);
                    VerifyWingsEquipmentSlot(chinese, gameData);
                    VerifyArchivedAdaptiveScopeAndVehicle(chinese, auditDirectory, game);
                    VerifyArchivedNavigationAndWeaponRules(chinese, auditDirectory);
                    VerifyArchivedEquipChargeRules(chinese, auditDirectory);
                    VerifyNativeMultiNavigationRanges(chinese, auditDirectory);
                    VerifyNativeVehicleDeviceTerms(chinese, gameData, Path.GetDirectoryName(nativeStrings), auditDirectory, game);
                    VerifyArchivedChargenAttributes(chinese, auditDirectory);
                    VerifyArchivedTurretTinker(chinese, auditDirectory, game);
                    VerifyArchivedJumpNames(chinese, auditDirectory, game);
                    VerifyArchivedSideCategoryLabels(chinese, auditDirectory);
                    VerifyNativeScoreGlyph(chinese, auditDirectory);
                    WithStandaloneHistorySpice(chinese, catalogPath, gameData, auditDirectory,
                        (_, _) => VerifyArchivedLovedReputation(chinese, auditDirectory, game));
                }, mod, standaloneOnly: true);
            }
            VerifyJournalNoteDisplays(chinese, workshop, catalogPath, game, auditDirectory);
            VerifyConfiguredMapAndProjectileNotices(chinese, catalogPath, gameData, auditDirectory, game, player);
            VerifyFixedRecipePresentation(chinese, game);
            VerifyPreparedCookingIngredients(chinese, gameData);
            System.Console.WriteLine("Locations verified: original name and RNG, " + terrainCount
                + " terrain styles, " + settlements + " settlement frames, " + ruins
                + " composite ruins branches, 3 HUD routes, " + revealCount + " map notices and both terminal branches.");
            return true;
        }
        finally
        {
            placeOutput = null;
            JournalAPI.MapNotes = oldMaps;
            JournalAPI.Observations = oldObservations;
            JournalAPI.SultanNotes = oldSultans;
            CyberneticsTerminal.Instance = oldTerminal;
            Stat.Rnd = oldRandom;
            Stat.Rand = oldNamingRandom;
            XRLCore.Core = oldCore;
        }
    }

    private static Dictionary<string, ObjectBlueprintLoader.ObjectBlueprintXMLData> LoadConfiguredNotices(
        bool chinese, string stock, string overlay, HashSet<string> names)
    {
        var roots = (Dictionary<string, List<DataFile>>)AccessTools.Field(typeof(DataManager), "XMLFilesByRoot").GetValue(null);
        bool hadRoot = roots.Remove("objects", out var previous);
        var mod = Blank<ModInfo>();
        mod.ID = "hallelujahjeff_qud_zh_harmony_preview";
        mod.Manifest = new ModManifest();
        var cache = AccessTools.Method(typeof(DataManager), "CacheFile");
        var fixture = new Harmony("hallelujahjeff.qud.zh.configured-notices.fixture");
        fixture.Patch(AccessTools.DeclaredMethod(typeof(DataManager), nameof(DataManager.SavePath)),
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(MissingSavePath))));
        try
        {
            foreach (string path in Directory.EnumerateFiles(Path.Combine(stock, "ObjectBlueprints"), "*.xml"))
                cache.Invoke(null, new object[] { path, null });
            cache.Invoke(null, new object[] { overlay, mod });
            Check(DataManager.GetXMLFilesWithRoot("objects").Any(file => file.Path == overlay) == chinese,
                "The stock object loader selected the wrong language for the bundled blueprints.");
            var loader = new ObjectBlueprintLoader();
            loader.LoadAllBlueprints();
            var result = loader.BakedBlueprints().Where(node => names.Contains(node.Name)).ToDictionary(node => node.Name);
            Check(result.Count == names.Count, "Some configured notice blueprints were not loaded by the stock loader.");
            return result;
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            roots.Remove("objects");
            if (hadRoot)
                roots.Add("objects", previous);
        }
    }

    private static T InitializeConfiguredPart<T>(ObjectBlueprintLoader.ObjectBlueprintXMLData blueprint, T instance) where T : IPart
    {
        string name = typeof(T).Name;
        var node = blueprint.NamedNodes("part").Single(part => part.Key == name).Value;
        var parser = new GamePartBlueprint(name);
#pragma warning disable CS0618
        parser.Parameters = node.Attributes;
#pragma warning restore CS0618
        parser.InitializePartInstance(instance);
        return instance;
    }

    private static void VerifyConfiguredMapAndProjectileNotices(bool chinese, string catalog, string stock,
        string auditDirectory, XRLGame game, GameObject player)
    {
        string overlay = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Objects.xml");
        if (!File.Exists(overlay))
            return;
        var selected = XElement.Load(overlay).Elements("object").SelectMany(obj => obj.Elements("part")
            .Where(part => ((string)part.Attribute("Name") is "SecretObject" or "SecretObjectTalk" && part.Attribute("message") != null)
                || ((string)part.Attribute("Name") == "TreatAsSolid" && part.Attribute("Message") != null))
            .Select(part => (Blueprint: (string)obj.Attribute("Name"), Part: (string)part.Attribute("Name")))).ToArray();
        Check(selected.Count(row => row.Part == "SecretObject") == 28 && selected.Count(row => row.Part == "SecretObjectTalk") == 2
            && selected.Count(row => row.Part == "TreatAsSolid") == 20,
            "The discovery or projectile investigation inventory changed.");
        var loaded = LoadConfiguredNotices(chinese, stock, overlay, selected.Select(row => row.Blueprint).ToHashSet());
        var replaceProjectile = AccessTools.DeclaredMethod(typeof(ConfiguredCombatNoticePatch), "Replace");
        Check(AccessTools.GetDeclaredMethods(typeof(TreatAsSolid)).Count(method => method.Name == nameof(TreatAsSolid.Match)
             && PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(replaceProjectile)) == 1) == 3,
            "The three stock obstruction outlets did not bind exactly one scoped message lookup.");
        using var receipt = new StreamWriter(Path.Combine(auditDirectory, "harmony-configured-notices-" + (chinese ? "zh" : "en") + ".jsonl"));
        var priorZoneManager = game.ZoneManager;
        var priorGenders = Gender.Genders;
        var priorPhysics = player.Physics;
        var priorOutput = placeOutput.ToArray();
        var priorSteps = stepOutput.ToArray();
        string priorPopup = lastPopup;
        var zone = new Zone(10, 10) { ZoneID = "JoppaWorld.10.10.1.1.10" };
        game.ZoneManager = new ZoneManager { ActiveZone = zone };
        Gender.Genders = new StringMap<Gender> { ["neuter"] = new Gender("neuter", _PossessiveAdjective: "its") };
        var cell = zone.GetCell(3, 3);
        player.Physics = new Physics { ParentObject = player, _CurrentCell = cell };
        var target = new GameObject { Render = new Render { DisplayName = "fixture target", Visible = true } };
        GC.SuppressFinalize(target);
        target.SetBlueprint(new GameObjectBlueprint { Name = "Configured notice target" });
        target.Physics = new Physics { ParentObject = target, _CurrentCell = cell };
        target.Effects.Add(new RealityStabilized { Object = target, Strength = 100 });
        cell.Objects.Add(target);
        void RemoveMapNote(JournalMapNote note)
        {
            JournalAPI.NotesByID.Remove(note.ID);
            JournalAPI.MapNotes.Remove(note);
            JournalAPI.GetMapNotesForZone(zone.ZoneID).Remove(note);
        }
        var fixture = new Harmony("hallelujahjeff.qud.zh.configured-achievement.fixture");
        fixture.Patch(AccessTools.Method(typeof(AchievementManager), nameof(AchievementManager.SetAchievement)),
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(CaptureDiscoveryAchievement))));
        try
        {
            foreach (var (blueprint, part) in selected)
            {
                var owner = new GameObject { Render = new Render { DisplayName = chinese ? "试验光束" : "test beam" },
                    GenderName = "neuter", PronounSetName = "" };
                GC.SuppressFinalize(owner);
                owner.SetBlueprint(new GameObjectBlueprint { Name = blueprint });
                owner.Physics = new Physics { ParentObject = owner, _CurrentCell = cell };
                if (part == "SecretObject")
                {
                    var secret = InitializeConfiguredPart(loaded[blueprint], new SecretObject { ParentObject = owner });
                    owner.AddPart(secret, DoRegistration: true);
                    placeOutput.Clear();
                    var render = new RenderEvent();
                    player.SetIntProperty("ConfusionLevel", 1);
                    secret.Render(render);
                    Check(placeOutput.Count == 0 && !secret.revealed && JournalAPI.GetMapNote(secret.id) == null,
                        "Confusion prematurely revealed a discovery: " + blueprint);
                    player.RemoveIntProperty("ConfusionLevel");
                    secret.Render(render);
                    var note = JournalAPI.GetMapNote(secret.id);
                    Check(note != null && note.Revealed && secret.revealed && note.Text == secret.text
                        && note.ZoneID == zone.ZoneID && note.Category == secret.category
                        && note.Attributes.SequenceEqual(secret.adjectives.Split(','))
                        && placeOutput.Count > 0 && placeOutput[0] == ("journal", secret.message),
                        "A configured discovery did not announce and register its original note: " + blueprint);
                    var display = placeOutput.Select(row => row.Text).ToArray();
                    secret.Render(render);
                    Check(placeOutput.Select(row => row.Text).SequenceEqual(display), "Repeated render re-announced a discovery: " + blueprint);
                    receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                    {
                        blueprint, part, raw = secret.message, display, text = note.Text, category = secret.category,
                        adjectives = secret.adjectives,
                    }));
                    RemoveMapNote(note);
                    continue;
                }
                if (part == "SecretObjectTalk")
                {
                    var secret = InitializeConfiguredPart(loaded[blueprint], new SecretObjectTalk { ParentObject = owner });
                    owner.AddPart(secret, DoRegistration: true);
                    placeOutput.Clear();
                    lastPopup = null;
                    void Speak(GameObject actor, GameObject speaker)
                        => AfterConversationEvent.Send(actor, speaker, null, null, null, Physical: true);
                    Speak(target, owner);
                    Check(!secret.revealed && placeOutput.Count == 0 && lastPopup == null,
                        "A conversation without the player exposed a discovery: " + blueprint);
                    Speak(player, owner);
                    var note = JournalAPI.GetMapNote(secret.id);
                    Check(secret.revealed && note != null && note.Revealed && note.Text == secret.text
                        && note.ZoneID == zone.ZoneID && note.Category == secret.category
                        && note.Attributes.SequenceEqual(secret.adjectives.Split(',')) && lastPopup == secret.message,
                        "Conversation did not show the configured popup and map note: " + blueprint + " / " + lastPopup);
                    var outputsBeforeRepeat = placeOutput.ToArray();
                    var achievement = outputsBeforeRepeat.Where(row => row.Channel == "achievement").Select(row => row.Text).ToArray();
                    Check(achievement.SequenceEqual(string.IsNullOrEmpty(secret.achieve) ? Array.Empty<string>() : new[] { secret.achieve }),
                        "A conversational discovery changed the original achievement: " + blueprint);
                    lastPopup = null;
                    Speak(player, owner);
                    Check(lastPopup == null && placeOutput.SequenceEqual(outputsBeforeRepeat),
                        "Repeated conversation re-announced a discovery: " + blueprint);
                    receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                    {
                        blueprint, part, raw = secret.message, text = note.Text, id = secret.id, category = secret.category,
                        adjectives = secret.adjectives, achievement,
                        display = outputsBeforeRepeat.Where(row => row.Channel == "journal").Select(row => row.Text).Prepend(secret.message),
                    }));
                    RemoveMapNote(note);
                    continue;
                }
                var stop = InitializeConfiguredPart(loaded[blueprint], new TreatAsSolid { ParentObject = owner });
                string expected = GameText.VariableReplace(stop.Message, owner);
                bool ShouldBlock = stop.GazeBased || stop.LightBased || stop.RealityDistortionBased;
                var outputs = new List<string>();
                foreach (var (prospective, visible) in new[] { (true, true), (false, false), (false, true) })
                {
                    zone.SetLight(3, 3, stop.RealityDistortionBased ? LightLevel.None : LightLevel.Blackout);
                    zone.SetVisibility(3, 3, visible);
                    stepOutput.Clear();
                    bool blocked = stop.Match(cell, player, out var hit, out bool recheck, out bool recheckPhase,
                        PhaseFrom: target, Prospective: prospective);
                    Check(blocked == ShouldBlock && hit == (blocked && stop.Hits && stop.RealityDistortionBased ? target : null)
                        && !recheck && !recheckPhase, "Wrong original projectile obstruction decision: " + blueprint);
                    bool show = blocked && visible && !prospective;
                    Check(show ? stepOutput.Count == 1 && stepOutput[0].Message == expected : stepOutput.Count == 0,
                        "Wrong obstruction notice or visibility: " + blueprint + " / " + string.Join(" / ", stepOutput));
                    if (show)
                        outputs.Add(stepOutput[0].Message);
                }
                var objectOutputs = new List<string>();
                if (stop.RealityDistortionBased)
                {
                    foreach (bool withRecheck in new[] { true, false })
                    foreach (var (prospective, visible, fromCell) in new[] {
                        (true, true, false), (false, false, false), (false, true, true), (false, true, false),
                    })
                    {
                        target.Render.Visible = visible;
                        stepOutput.Clear();
                        bool MatchWithRecheck()
                        {
                            bool hit = stop.Match(target, player, out bool recheck, out bool phase, PhaseFrom: target,
                                Prospective: prospective, FromCell: fromCell ? cell : null);
                            return hit && !recheck && !phase;
                        }
                        Check(withRecheck ? MatchWithRecheck() : stop.Match(target, player, PhaseFrom: target,
                            Prospective: prospective, FromCell: fromCell ? cell : null),
                            "Object match changed the result of reality stabilization: " + blueprint);
                        bool show = visible && !prospective && !fromCell;
                        Check(show ? stepOutput.Count == 1 && stepOutput[0].Message == expected : stepOutput.Count == 0,
                            "Object match emitted a wrong line or a duplicate cell line: " + blueprint);
                        if (show)
                            objectOutputs.Add(stepOutput[0].Message);
                    }
                }
                string configured = stop.Message;
                bool controlledGate = !ShouldBlock && (blueprint is "ProjectileIrisdualBeam" or "ProjectileFromShunter");
                string fallbackRaw = null;
                string fallbackCell = null;
                var fallbackObjects = new List<string>();
                if (ShouldBlock || controlledGate)
                {
                    fallbackRaw = stop.RealityDistortionBased ? "=subject.T= =verb:collapse= under the pressure of normality."
                        : "The darkness consumes =subject.t=!";
                    if (!chinese)
                        Check(fallbackRaw == configured, "The fixture chose the wrong raw blueprint message.");
                    stop.Message = fallbackRaw;
                    if (controlledGate)
                        stop.RealityDistortionBased = true;
                    try
                    {
                        zone.SetLight(3, 3, stop.RealityDistortionBased ? LightLevel.None : LightLevel.Blackout);
                        zone.SetVisibility(3, 3, true);
                        target.Render.Visible = true;
                        stepOutput.Clear();
                        Check(stop.Match(cell, player, out var hit, out bool recheck, out bool recheckPhase, PhaseFrom: target)
                            && hit == (stop.Hits && stop.RealityDistortionBased ? target : null) && !recheck && !recheckPhase
                            && stepOutput.Count == 1 && stepOutput[0].Message == expected,
                            "The raw configuration did not reach the original cell outlet: " + blueprint + " / " + string.Join(" / ", stepOutput));
                        fallbackCell = stepOutput[0].Message;
                        if (stop.RealityDistortionBased)
                        {
                            stepOutput.Clear();
                            Check(stop.Match(target, player, out recheck, out recheckPhase, PhaseFrom: target)
                                && !recheck && !recheckPhase && stepOutput.Count == 1 && stepOutput[0].Message == expected,
                                "The raw configuration did not reach the rechecking object outlet: " + blueprint);
                            fallbackObjects.Add(stepOutput[0].Message);
                            stepOutput.Clear();
                            Check(stop.Match(target, player, PhaseFrom: target) && stepOutput.Count == 1 && stepOutput[0].Message == expected,
                                "The raw configuration did not reach the direct object outlet: " + blueprint);
                            fallbackObjects.Add(stepOutput[0].Message);
                        }
                    }
                    finally
                    {
                        stop.Message = configured;
                        if (controlledGate)
                            stop.RealityDistortionBased = false;
                    }
                }
                receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    blueprint, part, raw = stop.Message, display = outputs, objectOutputs, blocked = ShouldBlock,
                    controlledGate, fallbackRaw, fallbackCell, fallbackObjects,
                    stop.GazeBased, stop.LightBased, stop.RealityDistortionBased, stop.Hits, stop.RequiresPhaseMatch,
                }));
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            lastPopup = priorPopup;
            player.RemoveIntProperty("ConfusionLevel");
            player.Physics = priorPhysics;
            game.ZoneManager = priorZoneManager;
            Gender.Genders = priorGenders;
            placeOutput.Clear();
            placeOutput.AddRange(priorOutput);
            stepOutput.Clear();
            stepOutput.AddRange(priorSteps);
        }
        System.Console.WriteLine("Configured discovery and projectile notices: 28 render discoveries, 2 conversation discoveries and 20 projectile blueprint routes.");
    }

    private static bool CaptureDiscoveryAchievement(string ID)
    {
        placeOutput.Add(("achievement", ID));
        return false;
    }

    private static void VerifyJoppaLandmarks(bool chinese, string gameData, string catalog, ModInfo mod)
    {
        string bundle = Path.GetDirectoryName(catalog);
        WithProbeStringLayer(chinese, () => new[] { Path.Combine(bundle, "QudZhBase.Strings.zh.xml"), catalog },
            () => VerifyLoadedJoppaLandmarks(chinese, gameData, bundle), mod, standaloneOnly: true);
    }

    private static void VerifyLoadedJoppaLandmarks(bool chinese, string gameData, string bundle)
    {
        var previousCore = XRLCore.Core;
        var previousGenders = Gender.Genders;
        var previousPronouns = PronounSet.DefaultPlayer;
        var zone = new Zone(80, 25) { ZoneID = "JoppaWorld.3.3.1.1.10" };
        var core = Blank<XRLCore>();
        var game = Blank<XRLGame>();
        core.Game = game;
        game.ZoneManager = new ZoneManager { ActiveZone = zone };
        game.Player = new GamePlayer();
        game.Quests = new StringMap<Quest>();
        game.FinishedQuests = new StringMap<Quest>();
        game.StringGameState = new Dictionary<string, string>();
        game.IntGameState = new Dictionary<string, int>();
        game.RegisteredEvents = EventRegistry.Get();
        game.sultanHistory = new History(17);
        game.TimeTicks = 1000;
        GameObject Object(string blueprint, string display, int x, int y)
        {
            var obj = new GameObject { Render = new Render { DisplayName = display, Visible = true }, GenderName = "neuter", PronounSetName = "" };
            GC.SuppressFinalize(obj);
            obj.SetBlueprint(new GameObjectBlueprint { Name = blueprint, Tags = new Dictionary<string, string>() });
            obj.SetIntProperty("ProperNoun", 1);
            obj.Physics = new Physics { ParentObject = obj };
            zone.GetCell(x, y).AddObject(obj);
            return obj;
        }
        var harmony = new Harmony("hallelujahjeff.qud.zh.landmark.fixture");
        try
        {
            XRLCore.Core = core;
            Gender.Genders = new StringMap<Gender> { ["neuter"] = new Gender("neuter", _PossessiveAdjective: "its") };
            PronounSet.DefaultPlayer = new PronounSet(_Subjective: "you", _PossessiveAdjective: "your");
            var asker = Object("VillageFixture", chinese ? "领路人" : "guide", 1, 3);
            var player = Object("PlayerFixture", chinese ? "旅人" : "traveler", 2, 3);
            game.Player._Body = player;
            var stock = XElement.Load(Path.Combine(gameData, "ObjectBlueprints", "Widgets.xml"));
            var pack = chinese ? XElement.Load(Path.Combine(bundle, "QudZhBase.Objects.xml")) : null;
            string Location(IZoneLandmark landmark, GameObject observer)
            {
                using var builder = TextBuilder.Get();
                landmark.Append(builder, observer);
                return builder.ToString();
            }
            XElement Part(XElement source, string id) => source.Elements("object").Single(obj => (string)obj.Attribute("Name") == id)
                .Elements("part").Single(element => ((string)element.Attribute("Name")).StartsWith("ZoneLandmark", StringComparison.Ordinal));
            var givers = new List<GameObject>();
            var locations = new List<string>();
            foreach (var (suffix, x, zh, en) in new[] {
                ("IrudadHut", 2, "在自己的小屋里", "in its hut"),
                ("ArgyveWorkshop", 20, "在自己的工坊里", "in its workshop"),
                ("TamTent", 35, "在自己的帐篷里", "in its tent"),
                ("Watervine", 47, "在水藤田旁", "by the watervine patch"),
                ("Mill", 61, "在村里的磨坊旁", "by the village mill"),
            })
            {
                string id = "LandmarkJoppa" + suffix;
                var native = Part(stock, id);
                var display = chinese ? Part(pack, id) : native;
                string name = (string)display.Attribute("DisplayName");
                string owner = (string)native.Attribute("OwnerBlueprint");
                var widget = Object(id, id, x, 3);
                IZoneLandmark landmark;
                if ((string)native.Attribute("Name") == "ZoneLandmarkGroup")
                {
                    var group = new ZoneLandmarkGroup { DisplayName = name, Blueprint = (string)native.Attribute("Blueprint"),
                        Count = (int)native.Attribute("Count"), Padding = (int)native.Attribute("Padding") };
                    for (int column = x; column < x + group.Count; column++)
                        Object(group.Blueprint, group.Blueprint, column, 3);
                    landmark = group;
                }
                else
                {
                    var box = new ZoneLandmarkBox { DisplayName = name, Width = (int)native.Attribute("Width"),
                        Height = (int)native.Attribute("Height"), RequireBlueprint = (string)native.Attribute("RequireBlueprint"),
                        RequireCount = (int)native.Attribute("RequireCount") };
                    for (int column = x; column < x + box.RequireCount; column++)
                        Object(box.RequireBlueprint, box.RequireBlueprint, column, 3);
                    landmark = box;
                }
                landmark.Preposition = (string)display.Attribute("Preposition");
                landmark.OwnerBlueprint = owner;
                landmark.ParentObject = widget;
                widget.AddPart(landmark, DoRegistration: false);
                var giver = Object(owner ?? "Giver" + suffix, chinese ? "向导" + givers.Count : "guide" + givers.Count, x, 3);
                giver.SetStringProperty("GivesDynamicQuest", "landmark-quest-" + givers.Count);
                givers.Add(giver);
                locations.Add(chinese ? zh : en);
                Check(IZoneLandmark.GetBestFor(giver.CurrentCell) == landmark && landmark.GetDisplayName() == name
                    && Location(landmark, giver) == (chinese ? zh : en),
                    "Stock landmark selection, name or relation differs for " + id + ": " + Location(landmark, giver));
                if (owner != null)
                    Check(Location(landmark, asker) == (chinese ? zh.Replace("自己的", giver.Render.DisplayName + "的")
                        : en.Replace("its", giver.Render.DisplayName + "'s")), "The resident's landmark lost its ownership: " + id);
            }

            var boxWidget = CookbookObject("LandmarkJoppaIrudadHut", "landmark fixture");
            var savedBox = new ZoneLandmarkBox { ParentObject = boxWidget, DisplayName = "hut" };
            string shownBox = savedBox.GetDisplayName();
            Check(shownBox == (chinese ? "小屋" : "hut") && savedBox.DisplayName == "hut",
                "A known box landmark did not follow its exact archived resource or changed its raw name: "
                + shownBox + " / " + savedBox.DisplayName);
            savedBox.DisplayName = "{{C|authored hut}}";
            Check(savedBox.GetDisplayName() == savedBox.DisplayName, "A custom box landmark was translated.");
            savedBox.DisplayName = "hut";
            savedBox.ParentObject = CookbookObject("fixture unrelated landmark", "other widget");
            Check(savedBox.GetDisplayName() == "hut", "Another blueprint acquired the stock landmark name.");
            Console.WriteLine("Box landmark archive: original display method, stock blueprint binding, saved and authored names.");

            var furniture = pack ?? XElement.Load(Path.Combine(gameData, "ObjectBlueprints", "Furniture.xml"));
            var shrineXml = furniture.Elements("object").Single(obj => (string)obj.Attribute("Name") == "JoppaReshephShrine");
            string shrineName = (string)shrineXml.Elements("part").Single(part => (string)part.Attribute("Name") == "Render").Attribute("DisplayName");
            var shrine = Object("JoppaReshephShrine", shrineName, 73, 16);
            var shrineLandmark = new ZoneLandmarkObject { ParentObject = shrine, Preposition = "by", Radius = 6, Visual = false };
            shrine.AddPart(shrineLandmark, DoRegistration: false);
            Check(Location(shrineLandmark, asker) == (chinese ? "在雷谢夫神龛旁" : "by the shrine to Resheph"),
                "The shrine did not use its original name and localized relation: " + Location(shrineLandmark, asker));
            var current = IZoneLandmark.GetBestFor(player.CurrentCell);
            string initialOwner = current.OwnerBlueprint;
            string playerLocation = chinese ? "在你的小屋里" : "in your hut";
            current.OwnerBlueprint = player.Blueprint;
            Check(Location(current, player) == playerLocation, "The player-owned landmark did not use the second-person blueprint path.");
            current.OwnerBlueprint = initialOwner;
            current.OwnerID = player.BaseID;
            Check(Location(current, player) == playerLocation,
                "The landmark did not honor the original owner ID.");
            var capture = new HarmonyMethod(typeof(QuestPreviewProbe), nameof(CaptureConversationFailure)) { priority = Priority.First };
            harmony.Patch(AccessTools.Method(typeof(Popup), nameof(Popup.Show)), prefix: capture);
            harmony.Patch(AccessTools.Method(typeof(Popup), nameof(Popup.ShowFail)), prefix: capture);
            VerifyNavigationAndLost(chinese, harmony, zone, player, asker);
            lastPopup = null;
            IZoneLandmark.WishCurrent();
            Check(lastPopup == (chinese ? "你在你的小屋里。" + StatusMark : "You are in your hut."),
                "The landmark wish lost its template, final punctuation or ownership: " + lastPopup);
            Console.WriteLine("Landmark owners: original observer, player second person, NPC reflexive and third-party possessive.");
            player.CurrentCell.Objects.Remove(player);
            player.Physics._CurrentCell = zone.GetCell(0, 20);
            player.CurrentCell.Objects.Add(player);
            IZoneLandmark.WishCurrent();
            Check(lastPopup == (chinese ? "你当前所在的位置没有地标。" + StatusMark : "You are nut currently in a landmark location."),
                "The no-landmark branch changed: " + lastPopup);
            current.OwnerID = 0;

            var dialog = new Conversation();
            var start = dialog.AddNode("Start", "Fixture");
            start.AddChoice(null, "existing choice", "End");
            dialog.Starts = new List<Node> { start };
            var signpost = new DynamicQuestSignpostConversation { ParentObject = asker };
            signpost.HandleEvent(new BeforeConversationEvent { Conversation = dialog });
            const string link = "*DynamicQuestSignpostConversationIntro";
            var question = dialog.Starts[0].Elements.OfType<Choice>().Single(choice => choice.Target == link);
            var directions = dialog.Elements.OfType<Node>().Single(node => node.ID == link);
            Check(givers.Zip(locations, (giver, phrase) =>
                "{{Y|" + giver.Render.DisplayName + "}}" + (chinese ? "，" : ", ") + phrase)
                .All(text => directions.Text.Contains(text))
                && directions.Elements.OfType<Choice>().Select(choice => choice.Text).SequenceEqual(chinese
                    ? new[] { "谢谢。我还有事要问。", "生生不息，饮水不断。" }
                    : new[] { "Thank you. I have more to ask.", "Live and drink." })
                && (chinese ? question.Text.EndsWith(StatusMark) && directions.Text.EndsWith("。" + StatusMark)
                        && !System.Text.RegularExpressions.Regex.IsMatch(directions.Text, @"\b(also|its|east|the|or)\b")
                    : !directions.Text.Contains(StatusMark) && directions.Text.EndsWith(".")),
                "The original quest signpost changed its question, giver names, directions or options: " + directions.Text);
            Console.WriteLine("Joppa landmarks: five configured widgets, shrine, owner ID/blueprint, both wishes and original signpost dialogue.");
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
            XRLCore.Core = previousCore;
            Gender.Genders = previousGenders;
            PronounSet.DefaultPlayer = previousPronouns;
        }
    }

    private static int directionsXP;

    private static bool CaptureDirectionsXP(int Amount, ref int __result)
    {
        directionsXP += Amount;
        __result = Amount;
        return false;
    }

    private static void VerifyNavigationAndLost(bool chinese, Harmony harmony, Zone zone, GameObject player, GameObject speaker)
    {
        const string mark = "〔第2轮〕";
        string site = chinese ? "{{Y|磨坊}}" : "{{Y|mill}}";
        string annotation = chinese ? "{{C|指示牌，旧}}〔本轮〕" : "{{C|sign, old}}";
        var point = new PointOfInterest { DisplayName = site, Location = player.CurrentCell.Location, Radius = 0 };
        Check(point.GetDisplayName(null) == site, "A point with no annotations changed its name.");
        Check(point.GetDisplayName(player) == (chinese ? site + "（此处）" + mark : site + " [here]"), "Wrong current point annotation.");
        point.Explanation = annotation;
        string expected = chinese ? site + "（{{C|指示牌，旧}}，此处）" + mark : site + " [" + annotation + ", here]";
        Check(point.GetDisplayName(player) == expected, "Wrong two point annotations: " + point.GetDisplayName(player));
        Check(point.GetDisplayName(null) == (chinese ? site + "（{{C|指示牌，旧}}）" + mark : site + " [" + annotation + "]"),
            "An optional direction changed the remaining annotation.");
        point.Location = zone.GetCell(player.CurrentCell.X + 3, player.CurrentCell.Y).Location;
        expected = chinese ? site + "（{{C|指示牌，旧}}，东）" + mark : site + " [" + annotation + ", E]";
        Check(point.GetDisplayName(player) == expected, "Point direction did not use the original localized route: " + point.GetDisplayName(player));

        // Use the stock article path with an uncolored name to check all three arrival prepositions.
        point.DisplayName = chinese ? "磨坊" : "mill";
        point.Location = player.CurrentCell.Location;
        foreach (var (relation, zh, en) in new[] {
            ("at", "你已经到了磨坊。" + mark, "You are already at the mill."),
            ("in", "你已经在磨坊里面了。" + mark, "You are already in the mill."),
            ("beside", "You are already beside the 磨坊.", "You are already beside the mill."),
        })
        {
            lastPopup = null;
            point.Preposition = relation;
            Check(!point.NavigateTo(player) && lastPopup == (chinese ? zh : en), "Wrong original arrival branch: " + lastPopup);
        }
        point.Location = null;
        lastPopup = null;
        Check(point.NavigateTo(player) && lastPopup == (chinese ? "找不到磨坊的位置。" + mark : "Somehow there seems to be no location for the mill."),
            "Wrong original missing location branch: " + lastPopup);
        point.Location = speaker.CurrentCell.Location;
        lastPopup = null;
        Check(!point.NavigateTo(speaker) && lastPopup == null, "Arriving as a non-player produced a popup.");

        var popupPrefix = new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(CaptureConversationFailure)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowSpace)), prefix: popupPrefix);
        harmony.Patch(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.AwardXP)),
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(CaptureDirectionsXP))));
        var oldParticipants = (ConversationUI.Listener, ConversationUI.Speaker, ConversationUI.CurrentConversation);
        try
        {
            ConversationUI.Listener = player;
            ConversationUI.Speaker = speaker;
            ConversationUI.CurrentConversation = new Conversation();
            var directions = new Lost { Object = player, World = zone.ZoneWorld };
            Check(!directions.HandleEvent(new CanTravelEvent { Object = player }), "The lost player's original travel restriction was removed.");
            directions.World = "AnotherWorld";
            Check(directions.HandleEvent(new CanTravelEvent { Object = player }), "Travel was blocked in a different world.");
            lastPopup = null;
            directions.Duration = -1;
            directions.Remove(player);
            Check(lastPopup == (chinese ? "你认出了这一带，找回了方向！" : "You recognize the area and stop being lost!"),
                "Recognizing the area missed its existing display route: " + lastPopup);
            directions.Duration = 0;
            directions.Remove(player);
            Check(lastPopup == (chinese ? "你找回了方向。" : "You regain your bearings."),
                "Natural recovery missed its existing display route: " + lastPopup);

            var playerLost = new Lost { Object = player, LostOn = 1 };
            var speakerLost = new Lost { Object = speaker, LostOn = 1 };
            directionsXP = 0;
            player.Effects.Add(playerLost);
            lastPopup = null;
            ConversationUI.CheckLost();
            Check(player.HasEffect<Lost>() && lastPopup == null, "An unqualified speaker gave directions.");
            speaker.SetIntProperty("ClearLost", 1);
            ConversationUI.CheckLost();
            Check(!player.HasEffect<Lost>() && directionsXP == 0 && lastPopup == (chinese
                ? "你问到了自己的位置，找回了方向。" : "You ask about your location and are no longer lost."),
                "Original listener recovery or its fixed text changed: " + lastPopup);

            speaker.Effects.Add(speakerLost);
            var shown = new GetDisplayNameEvent { Object = speaker };
            var byReference = new GetDisplayNameEvent { Object = speaker, Reference = true };
            speakerLost.HandleEvent(shown);
            speakerLost.HandleEvent(byReference);
            string adjective = chinese ? "迷路的" : "lost";
            Check(shown.DB.Any(row => row.Key == adjective) && !byReference.DB.Any(row => row.Key == adjective),
                "The lost NPC adjective changed or leaked into reference names.");
            lastPopup = null;
            if (chinese)
                speaker.Render.DisplayName += "〔本轮〕";
            ConversationUI.CheckLost();
            string name = NativeParameterReplacers.StripRoundMarks(CombatNoticeText.Name(speaker));
            string enPopup = speaker.Does("ask", int.MaxValue, Stripped: true) + " about " + speaker.its + " location and "
                + speaker.GetVerb("are", PrependSpace: false) + " no longer lost.";
            Check(!speaker.HasEffect<Lost>() && directionsXP == 100
                && lastPopup == (chinese ? name + "问清了自己身在何处，找回了方向。" + mark : enPopup),
                "Original NPC recovery, pronoun or 100 XP changed: " + lastPopup);
        }
        finally
        {
            (ConversationUI.Listener, ConversationUI.Speaker, ConversationUI.CurrentConversation) = oldParticipants;
        }
        Console.WriteLine("Navigation and lost: original point labels and failure gates, recovery popups, NPC adjective, and directions XP.");
    }

    private static void VerifyNameStyleTerms(bool chinese, string catalogPath, string gameData, string auditDirectory)
    {
        string namingPath = Path.Combine(gameData, "Naming.xml");
        var xml = XElement.Load(namingPath);
        var roots = (Dictionary<string, List<DataFile>>)AccessTools.Field(typeof(DataManager), "XMLFilesByRoot").GetValue(null);
        bool hadNaming = roots.TryGetValue("naming", out var oldNaming);
        var fields = new[] { "_NameStyleTable", "_NameStyleList", "_DefaultTemplateVars" }
            .Select(name => AccessTools.Field(typeof(NameStyles), name)).ToArray();
        var previous = fields.Select(field => field.GetValue(null)).ToArray();
        var game = The.Game;
        var oldNames = game.StringGameState;
        var oldInt = The.Player.IntProperty;
        var audit = new List<string> { "Style,Pool,Index,Leaf,Identity,Display" };
        string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
        const string prefix = "HallelujahJeff.QudZh.Places:";
        const string state = "QudL10n.RightPanel.PresentedPlace.";
        var strings = XElement.Load(catalogPath).Elements("string")
            .Where(row => ((string)row.Attribute("ID")).StartsWith(prefix, StringComparison.Ordinal))
            .ToDictionary(row => ((string)row.Attribute("ID"))[prefix.Length..], row => (string)row.Attribute("Value"));
        var styles = new[] { "Goatfolk Site", "Qlippoth Site", "Qudish", "Qudish Site", "Chiliad Qudish Site", "Eater" };
        var mapCache = AccessTools.Field(typeof(JournalMapNote), "_displayText");
        static string Part(string key) => key.Length + ":" + key;
        try
        {
            roots["naming"] = new List<DataFile> { new DataFile { Path = namingPath } };
            AccessTools.Method(typeof(NameStyles), "Init").Invoke(null, null);
            VerifyLocalizedLairNames(chinese, fields[1], mapCache);
            game.StringGameState = new Dictionary<string, string>();
            foreach (string name in styles)
            {
                XElement stock = xml.Descendants("namestyle").Single(node => (string)node.Attribute("Name") == name);
                NameStyle loaded = NameStyles.NameStyleTable[name];
                string context = Part(name);
                string Syllable(string pool, string raw) => strings["Syllable:" + context + Part(pool) + raw];
                string Argument(string variable, string raw) => strings["SettlementValue:" + context + "=" + variable + "=" + raw];
                void Run(string pool, int index, string leaf)
                {
                    bool settlement = name is "Goatfolk Site" or "Qlippoth Site";
                    string inf = pool == "infixes" ? leaf : null;
                    var prefixes = pool == "prefixes" ? new[] { leaf } : loaded.Prefixes.Select(term => term.Name);
                    var postfixes = pool == "postfixes" ? new[] { leaf } : loaded.Postfixes.Select(term => term.Name).DefaultIfEmpty();
                    var (pre, post) = (from prefix in prefixes
                        from postfix in postfixes
                        where !XRL.Language.Grammar.ContainsBadWords(prefix + inf + postfix)
                        select (prefix, postfix)).First();
                    var style = new NameStyle { Name = name, Format = loaded.Format,
                        PrefixAmount = "1", Prefixes = new List<NamePrefix> { new NamePrefix { Name = pre } } };
                    if (inf != null)
                    {
                        style.InfixAmount = "1";
                        style.Infixes.Add(new NameInfix { Name = inf });
                    }
                    if (post != null)
                    {
                        style.PostfixAmount = "1";
                        style.Postfixes.Add(new NamePostfix { Name = post });
                    }

                    string expectedRaw = pre + inf + post;
                    string expectedDisplay = Syllable("prefixes", pre)
                        + (inf == null ? "" : Syllable("infixes", inf)) + (post == null ? "" : Syllable("postfixes", post));
                    if (settlement)
                    {
                        string frame = pool == "templates" ? leaf
                            : pool is "prefixes" or "infixes" or "postfixes"
                                ? loaded.Templates.First(x => x.Name.Contains("=name=")).Name
                                : loaded.Templates.First(x => x.Name.Contains("=" + pool + "=")).Name;
                        style.Templates.Add(new NameTemplate { Name = frame });
                        string rawFrame = frame;
                        string displayFrame = strings["Settlement:" + context + frame];
                        foreach (string variable in frame.Split(new[] { '=' }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            string raw = expectedRaw;
                            string shown = expectedDisplay;
                            if (variable != "name")
                            {
                                raw = variable == pool ? leaf : loaded.TemplateVars[variable][0].Name;
                                shown = Argument(variable, raw);
                                style.TemplateVars.Add(variable, new List<NameValue> { new NameValue { Name = raw } });
                            }
                            rawFrame = rawFrame.Replace("=" + variable + "=", raw);
                            displayFrame = displayFrame.Replace("=" + variable + "=", shown);
                        }
                        expectedRaw = rawFrame.Trim();
                        expectedDisplay = displayFrame;
                    }
                    game.StringGameState.Clear();
                    string result = style.Generate();
                    Check(result == style.ApplyFormats(expectedRaw), $"Incorrect raw stock name for {name}/{pool}:{index}: {result}");
                    var note = new JournalMapNote { Category = settlement ? "Settlements" : "Historic Sites", Text = result };
                    mapCache.SetValue(note, result);
                    string display = note.GetDisplayText();
                    Check(chinese ? game.StringGameState.TryGetValue(state + result, out string actual) && actual == expectedDisplay
                        && display == expectedDisplay && HasChinese(display) : game.StringGameState.Count == 0 && display == result,
                        $"Raw or localized name did not reach the map for {name}/{pool}:{index}: {result} / {display} / {expectedDisplay}");
                    Check(note.Text == result && (string)mapCache.GetValue(note) == result, "The map changed its original name or cache.");
                    audit.Add(string.Join(",", new[] { Csv(name), Csv(pool), index.ToString(), Csv(leaf), Csv(result), Csv(display) }));
                }
                void RunPool(string pool, IEnumerable<string> names)
                {
                    int index = 0;
                    foreach (string leaf in names)
                        Run(pool, index++, leaf);
                }
                RunPool("prefixes", loaded.Prefixes.Select(term => term.Name));
                RunPool("infixes", loaded.Infixes.Select(term => term.Name));
                RunPool("postfixes", loaded.Postfixes.Select(term => term.Name));
                RunPool("templates", loaded.Templates.Select(term => term.Name));
                foreach (var variable in stock.Descendants("templatevar"))
                {
                    string key = (string)variable.Attribute("Name");
                    RunPool(key, loaded.TemplateVars[key].Select(term => term.Name));
                }
            }
            Check(audit.Count == 407, "Expected 406 indexed map naming records.");
            File.WriteAllLines(Path.Combine(auditDirectory, "harmony-map-name-terms-" + (chinese ? "zh" : "en") + ".csv"), audit);
            Console.WriteLine("Map naming vocabulary: 406 indexed records from six real XML styles generated and rendered.");
            VerifyConfusedAliases(chinese);
        }
        finally
        {
            if (hadNaming)
                roots["naming"] = oldNaming;
            else
                roots.Remove("naming");
            for (int i = 0; i < fields.Length; i++)
                fields[i].SetValue(null, previous[i]);
            game.StringGameState = oldNames;
            The.Player.IntProperty = oldInt;
        }
    }

    private static void VerifyLocalizedLairNames(bool chinese, FieldInfo styleList, FieldInfo mapCache)
    {
        var finder = AccessTools.DeclaredMethod(typeof(LocationFinder), nameof(LocationFinder.TriggerFind));
        var adapter = AccessTools.DeclaredMethod(typeof(LocationDiscoveryNamePatch), "Present");
        Check(PatchProcessor.GetCurrentInstructions(finder).Count(op => op.Calls(adapter)) == 1,
            "Location discovery did not bind the localized map note to the original argument.");
        const string savedTitle = "{{M|Ja凝胶xiwillowrislaunthewort ， legendary 曲豆}}的巢穴";
        var oldNote = new JournalMapNote { ID = "lair-fixture-legacy", Text = savedTitle, Category = "Lairs" };
        mapCache.SetValue(oldNote, savedTitle + "\nfixture");
        string expected = chinese ? "{{M|传奇曲豆「Ja凝胶xiwillowrislaunthewort」}}的巢穴" : savedTitle;
        Check(oldNote.GetDisplayText() == expected + "\nfixture" && oldNote.Text == savedTitle && !oldNote.Revealed
            && (string)adapter.Invoke(null, new object[] { savedTitle, oldNote }) == expected,
            "The old lair name, cache, or discovery argument was not preserved correctly.");
        Check(LairNamePools.Styles["Naphtaali"].Recover("Beelyo-d") == "岩赞·英",
            "The actual stock hyphenated Naphtaali name was not recovered from its original pieces.");

        var saved = (styleList.GetValue(null), Gender.Genders, Gender.DefaultNeuter, Stat.Rnd, Stat.Rand);
        try
        {
            Gender.Genders = new StringMap<Gender> { ["neuter"] = Gender.DefaultNeuter = new Gender("neuter") };
            foreach (var (name, culture) in new[] { ("Plant", "Plant"), ("Baboon", "Baboon"), ("Snapjaw", "Snapjaw"),
                ("Fungus", "Fungal"), ("Bird", "Bird"), ("Issachari", "Issachari") })
            {
                NameStyle style = NameStyles.NameStyleTable[name];
                styleList.SetValue(null, new List<NameStyle> { style });
                for (int seed = 0; seed < 24; seed++)
                {
                    void Reset()
                    {
                        Stat.Rnd = new Random(seed + 607);
                        Stat.Rand = new Random(seed + 941);
                    }
                    Reset();
                    string raw = style.Generate();
                    var next = (Stat.Rnd.Next(), Stat.Rand.Next());
                    List<NameInfix> stock = style.Infixes;
                    if (chinese && name == "Plant")
                        style.Infixes = stock.Concat(new[] { new NameInfix { Name = "凝胶", Weight = 200 } }).ToList();
                    var overlay = style.Infixes;
                    try
                    {
                        var owner = CookbookObject("lair fixture", "fixture creature");
                        owner.GenderName = "neuter";
                        owner.Physics = new Physics { ParentObject = owner };
                        owner.SetStringProperty("Species", "fixture creature");
                        owner.SetStringProperty("Culture", culture);
                        owner.SetStringProperty("CreatureType", "fixture creature");
                        owner.SetIntProperty("LairOwner", 1);
                        Reset();
                        string returned = owner.GiveProperName(Special: "Lair", SpecialFaildown: true);
                        string display = LairNameRun.Display(owner, returned);
                        Check(returned == raw && owner.DisplayNameBase == raw && (Stat.Rnd.Next(), Stat.Rand.Next()) == next
                            && ReferenceEquals(style.Infixes, overlay),
                            $"Lair generation changed the original name, pool or RNG for {name}/{seed}.");
                        Check(chinese ? HasChinese(display) && !display.Any(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z')
                            : display == null, $"Unexpected lair display for {name}/{seed}: {display}");
                        if (name == "Plant" && seed == 0 && chinese)
                            VerifyGeneratedLairRecord(owner, raw, display, mapCache);
                    }
                    finally
                    {
                        style.Infixes = stock;
                    }
                }
            }
        }
        finally
        {
            (Gender.Genders, Gender.DefaultNeuter, Stat.Rnd, Stat.Rand) = (saved.Item2, saved.Item3, saved.Item4, saved.Item5);
            styleList.SetValue(null, saved.Item1);
        }
        Console.WriteLine("Lair names: 144 original names and next RNG values, canonical pool restoration, and legacy note presentation.");
    }

    private static void VerifyGeneratedLairRecord(GameObject owner, string raw, string display, FieldInfo mapCache)
    {
        const string world = "JoppaWorld";
        var at = Location2D.Get(4, 4);
        string surface = ZoneID.Assemble(world, at, 10);
        string bottom = ZoneID.Assemble(world, at, 11);
        string rawContext = raw + " ， legendary 曲豆的巢穴";
        string rawTitle = "{{M|" + raw + " ， legendary 曲豆}}的巢穴";
        var note = new JournalMapNote { ID = "lair-fixture-current", Category = "Lairs", ZoneID = surface, Text = rawTitle };
        var game = The.Game;
        var saved = (game.ZoneManager, game.StringGameState);
        try
        {
            game.ZoneManager = new ZoneManager(game);
            game.StringGameState = new Dictionary<string, string> { ["ZoneNameContext_" + surface] = rawContext };
            owner.ID = "lair-fixture-owner";
            game.ZoneManager.CachedObjects.Add(owner.ID, owner);
            JournalAPI.MapNotes.Add(note);
            var location = new GeneratedLocationInfo { ownerID = owner.ID, secretID = note.ID, targetZone = bottom, zoneLocation = at };
            LairNameText.Record(location);
            mapCache.SetValue(note, rawTitle);
            Check(note.GetDisplayText() == "{{M|传奇曲豆「" + display + "」}}的巢穴"
                && PlaceText.PresentDecorated(rawContext) == "传奇曲豆「" + display + "」的巢穴"
                && LairNameText.Terrain("Desert canyon") == "沙漠峡谷"
                && game.StringGameState["ZoneNameContext_" + surface] == rawContext && note.Text == rawTitle
                && !note.Revealed, "Generated lair aliases did not reach the note and zone without altering their original state.");
        }
        finally
        {
            JournalAPI.MapNotes.Remove(note);
            (game.ZoneManager, game.StringGameState) = saved;
        }
    }

    private static void VerifyConfusedAliases(bool chinese)
    {
        var player = The.Player;
        player.IntProperty = new Dictionary<string, int> { ["ConfusionLevel"] = 1 };
        var target = new GameObject();
        GC.SuppressFinalize(target);
        var physics = new Physics { ParentObject = target };
        foreach (bool furious in new[] { false, true })
        {
            string type = furious ? "FuriousConfusion" : "Confusion";
            player.SetIntProperty("FuriousConfusionLevel", furious ? 1 : 0);
            Stat.Rnd = new Random(488);
            Stat.Rand = new Random(42);
            string original = NameMaker.MakeName(Type: type);
            var next = (Stat.Rnd.Next(), Stat.Rand.Next());
            Stat.Rnd = new Random(488);
            Stat.Rand = new Random(42);
            var name = new GetDisplayNameEvent { Object = target };
            physics.ConfusedName = null;
            Check(!physics.HandleEvent(name) && physics.ConfusedName == original && (Stat.Rnd.Next(), Stat.Rand.Next()) == next,
                "The original confused alias cache or random sequence changed.");
            string display = name.GetPrimaryBase();
            Check(chinese ? HasChinese(display) && display.EndsWith(StatusMark, StringComparison.Ordinal) : display == original,
                "The object display did not show its temporary alias: " + display);
            Check(name.DB.Color == (furious ? "R" : null), "Confusion changed the original color.");
            Stat.Rnd = new Random(488);
            Stat.Rand = new Random(42);
            string template = "=maybeConfused:fixture=".StartReplace().ToString();
            Check(template == (furious ? "{{R|" + display + "}}" : display) && (Stat.Rnd.Next(), Stat.Rand.Next()) == next,
                "The original variable replacer changed its alias, color or draws: " + template);
            Stat.Rnd = new Random(488);
            Stat.Rand = new Random(42);
            string coral = "=maybeConfused:珊瑚虫:reviewZh=".StartReplace().ToString();
            string unknown = chinese ? "一个认不出的东西" : original;
            Check(coral == (furious ? "{{R|" + unknown + "}}" : unknown) && (Stat.Rnd.Next(), Stat.Rand.Next()) == next,
                "The reviewed coral interaction changed its fallback, color or draws: " + coral);
            string priorAlias = physics.ConfusedName;
            var repeated = new GetDisplayNameEvent { Object = target };
            Check(!physics.HandleEvent(repeated) && ReferenceEquals(physics.ConfusedName, priorAlias)
                && repeated.GetPrimaryBase() == display, "The displayed alias was inconsistent on repeat.");
        }
        player.SetIntProperty("ConfusionLevel", 0);
        player.SetIntProperty("FuriousConfusionLevel", 0);
        Check("=maybeConfused:fixture=".StartReplace().ToString() == "fixture", "A clear player received a random alias.");
        Console.WriteLine("Confusion names: native object and text paths, reviewed coral fallback, both intensities, cached identity, color and RNG verified.");
    }

    private static int VerifySettlementNames(bool chinese, string catalogPath, string gameData)
    {
        const string prefix = "HallelujahJeff.QudZh.Places:";
        var strings = XElement.Load(catalogPath).Elements("string").Where(row => ((string)row.Attribute("ID")).StartsWith(prefix))
            .ToDictionary(row => ((string)row.Attribute("ID")).Substring(prefix.Length), row => (string)row.Attribute("Value"));
        if (!strings.Keys.Any(key => key.StartsWith("Settlement:")))
            return 0;
        const string stateKey = "QudL10n.RightPanel.PresentedPlace.";
        var table = AccessTools.Field(typeof(NameStyles), "_NameStyleTable");
        var defaults = AccessTools.Field(typeof(NameStyles), "_DefaultTemplateVars");
        object oldTable = table.GetValue(null);
        object oldDefaults = defaults.GetValue(null);
        table.SetValue(null, new Dictionary<string, NameStyle>());
        defaults.SetValue(null, new Dictionary<string, List<NameValue>>());
        int checkedCount = 0;
        try
        {
            The.Game.StringGameState[stateKey + "FixtureSultan"] = "旧苏丹";
            var originals = XElement.Load(Path.Combine(gameData, "Naming.xml")).Descendants("namestyle")
                .Where(style => (string)style.Attribute("Name") == "Goatfolk Site" || (string)style.Attribute("Name") == "Qlippoth Site");
            foreach (var original in originals)
            {
                string name = (string)original.Attribute("Name");
                string context = name.Length + ":" + name;
                string syllable = (string)original.Element("prefixes").Element("prefix").Attribute("Name");
                foreach (var template in original.Element("templates").Elements("template"))
                {
                    string frame = (string)template.Attribute("Name");
                    string expected = strings["Settlement:" + context + frame];
                    var style = new NameStyle
                    {
                        Name = name, Format = "TitleCase", PrefixAmount = "1",
                        Templates = new List<NameTemplate> { new NameTemplate { Name = frame } },
                        Prefixes = new List<NamePrefix> { new NamePrefix { Name = syllable } },
                    };
                    foreach (string variable in frame.Split(new[] { '=' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        var pool = original.Element("templatevars").Elements("templatevar")
                            .FirstOrDefault(row => (string)row.Attribute("Name") == variable);
                        string display;
                        if (variable == "name")
                            display = strings["Syllable:" + context + "8:prefixes" + syllable];
                        else if (variable == "sultan")
                            display = "旧苏丹";
                        else
                        {
                            string value = (string)pool.Element("value").Attribute("Name");
                            display = strings["SettlementValue:" + context + "=" + variable + "=" + value];
                            style.TemplateVars[variable] = new List<NameValue> { new NameValue { Name = value } };
                        }
                        expected = expected.Replace("=" + variable + "=", display);
                    }
                    var arguments = new Dictionary<string, string> { ["sultan"] = "FixtureSultan" };
                    string stock = style.Generate(NamingContext: arguments);
                    bool mapped = The.Game.StringGameState.TryGetValue(stateKey + stock, out string actual);
                    Check(chinese ? mapped && actual == expected : !mapped,
                        "Wrong settlement frame " + name + "/" + frame + ": " + actual + " for " + stock);
                    string unmatched = style.Generate(NamingContext: new Dictionary<string, string> { ["name"] = "UnsupportedPlace", ["sultan"] = "UnsupportedPlace" });
                    if (frame.StartsWith("=name=") || frame.StartsWith("=sultan="))
                        Check(!The.Game.StringGameState.ContainsKey(stateKey + unmatched), "Unreviewed settlement argument unexpectedly translated.");
                    checkedCount++;
                }
            }
        }
        finally
        {
            defaults.SetValue(null, oldDefaults);
            table.SetValue(null, oldTable);
        }
        Check(checkedCount == 14, "Missing settlement name fixtures.");
        return checkedCount;
    }

    private static int VerifyRuinsNames(Harmony harmony, NameStyle style, string originalRoot, string localRoot, bool chinese, string catalogPath)
    {
        if (!XElement.Load(catalogPath).Elements("string").Any(row => ((string)row.Attribute("ID")).StartsWith("HallelujahJeff.QudZh.Places:Ruins:")))
            return 0;
        var type = Assembly.GetExecutingAssembly().GetType("HallelujahJeff.QudZhWorkshopProbe.RuinsNamePatch");
        var method = AccessTools.Method(typeof(QudHistoryFactory), nameof(QudHistoryFactory.NameRuinsSite),
            new[] { typeof(History), typeof(bool).MakeByRefType(), typeof(string).MakeByRefType() });
        var adapter = AccessTools.Method(type, "RememberName");
        Check(PatchProcessor.GetCurrentInstructions(method).Count(instruction => instruction.Calls(adapter)) == 1, "Ruins name hook missing.");
        var table = AccessTools.Field(typeof(NameStyles), "_NameStyleTable");
        var styles = AccessTools.Field(typeof(NameStyles), "_NameStyleList");
        var spiceRoot = AccessTools.Field(typeof(HistoricSpice), "_root");
        object oldTable = table.GetValue(null);
        object oldStyles = styles.GetValue(null);
        object oldRoot = spiceRoot.GetValue(null);
        var oldSpice = HistoricSpice._roots;
        var oldHistoryRng = Stat.Rnd4;
        style.Scopes.Add(new NameScope { Culture = "Qudish", Type = "Site", Priority = 100 });
        table.SetValue(null, new Dictionary<string, NameStyle> { [style.Name] = style });
        styles.SetValue(null, new List<NameStyle> { style });
        var spice = new JObject { ["2Dshapes"] = new JArray("circle"), ["ordinal"] = new JArray("1st") };
        spiceRoot.SetValue(null, spice);
        HistoricSpice._roots = spice.Properties().ToDictionary(entry => entry.Name, entry => (JContainer)entry.Value);
        try
        {
            var history = new History(100);
            var region = history.CreateEntity("harmony-region", 100);
            region.SetEntityPropertyAtCurrentYear("name", "regionalizationParameters");
            region.SetEntityPropertyAtCurrentYear("@siteTopology1", "2Dshapes");
            region.SetEntityPropertyAtCurrentYear("@siteTopology2", "ordinal");
            region.SetEntityPropertyAtCurrentYear("siteTopologyTheChance", "100");
            for (int i = 1; i <= 3; i++)
                region.SetEntityPropertyAtCurrentYear("siteName" + i, originalRoot);

            (string Raw, bool Proper, string Root, int MainRng, int WordRng) Run(int seed)
            {
                Stat.Rnd = new Random(seed);
                Stat.Rnd4 = new Random(seed + 15);
                string raw = QudHistoryFactory.NameRuinsSite(history, out bool proper, out string root);
                return (raw, proper, root, Stat.Rnd.Next(), Stat.Rnd4.Next());
            }

            var patched = Enumerable.Range(0, 96).Select(Run).ToArray();
            harmony.Unpatch(method, HarmonyPatchType.Transpiler, harmony.Id);
            try
            {
                Check(Enumerable.Range(0, 96).Select(Run).SequenceEqual(patched), "Ruins patch changed raw names, flags or RNG.");
            }
            finally
            {
                harmony.CreateClassProcessor(type).Patch();
            }
            var branches = new HashSet<string>();
            foreach (var result in patched)
            {
                if (!result.Proper || result.Raw == result.Root)
                    continue;
                string form = result.Raw.ToLowerInvariant();
                bool first = form.Contains("circle"), second = form.Contains("1st");
                string display = result.Root == "" ? "" : localRoot;
                string expected = first && second ? "第1号圆形" + display : first ? display + "圆形" : "第1号" + display;
                bool mapped = The.Game.StringGameState.TryGetValue("QudL10n.RightPanel.PresentedPlace." + result.Raw, out string actual);
                Check((first || second) && (chinese ? mapped && actual == expected : !mapped),
                    "Wrong composite ruin name: " + result.Raw + " → " + actual);
                branches.Add(first && second ? "both" : first ? "suffix" : "prefix");
            }
            Check(branches.Count == 3 && patched.Any(name => !name.Proper) && patched.Any(name => name.Raw == name.Root),
                "Ruins fixtures missed a stock naming branch.");
            Check(patched.Where(name => !name.Proper).All(name => name.Raw == (chinese ? "某处被遗忘的废墟" : "some forgotten ruins"))
                && patched.Any(name => name.Raw.StartsWith(chinese ? "该 " : "The ", StringComparison.Ordinal)),
                "The active language pack lost the original article or the forgotten-ruins fallback.");
            return branches.Count;
        }
        finally
        {
            style.Scopes.Clear();
            styles.SetValue(null, oldStyles);
            table.SetValue(null, oldTable);
            spiceRoot.SetValue(null, oldRoot);
            HistoricSpice._roots = oldSpice;
            Stat.Rnd4 = oldHistoryRng;
        }
    }

    private static void VerifyGeneratedPlaceRouting(bool chinese)
    {
        const string source = "Enrsizor", villageName = "恩尔西佐尔", ruinName = "恩尔西佐尔遗迹";
        const string villageZone = "JoppaWorld.3.1.1.1.10", ruinZone = "JoppaWorld.3.1.2.1.10";
        var game = The.Game;
        var mapIndex = AccessTools.Field(typeof(JournalAPI), "_mapNotesByZone");
        var saved = (game.StringGameState, game.ZoneManager, game.sultanHistory, JournalAPI.MapNotes, mapIndex.GetValue(null));
        var savedBlueprint = (visitDepth, visitBlueprint);
        var fixture = new Harmony("qud.zh.generated-place-routing-fixture");
        var oldGender = Gender.Genders;
        const string lore = "They revere Polyshir.";
        try
        {
            fixture.Patch(AccessTools.DeclaredMethod(typeof(ZoneManager), nameof(ZoneManager.GetZoneBlueprint),
                new[] { typeof(string), typeof(int).MakeByRefType() }),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(LoadVisitBlueprint)));
            visitDepth = 10;
            visitBlueprint = new ZoneBlueprint(null) { HasBiomes = false };
            game.StringGameState = new Dictionary<string, string>();
            game.ZoneManager = new ZoneManager(game);
            game.sultanHistory = new History(100);
            var record = game.sultanHistory.CreateEntity("site-routing-village", 100);
            record.SetEntityPropertyAtCurrentYear("worships_creature_id", "site-routing-lair-owner");
            var village = new JournalMapNote { Category = "Settlements", ZoneID = villageZone, Text = source, ID = record.id };
            var ruin = new JournalMapNote { Category = "Ruins", ZoneID = ruinZone, Text = source, ID = "site-routing-ruin" };
            JournalAPI.MapNotes = new List<JournalMapNote> { village, ruin };
            mapIndex.SetValue(null, new Dictionary<string, List<JournalMapNote>> { [villageZone] = new() { village }, [ruinZone] = new() { ruin } });
            game.StringGameState["ZoneName_" + villageZone] = game.StringGameState["ZoneName_" + ruinZone] = source;
            PlaceText.Remember(source, "公共译名");
            PlaceText.RememberNote(village.ID, source, villageName);
            PlaceText.RememberNote(ruin.ID, source, ruinName);
            Check(PlaceText.MapName(village) == (chinese ? villageName : source)
                && PlaceText.NamedSite(source, villageZone) == (chinese ? villageName : source)
                && PlaceText.ZoneCaption(source, ruinZone).Contains(chinese ? ruinName : source)
                && PlaceText.MapName(ruin) == (chinese ? ruinName : source), "Named sites with equal source names shared the wrong translation.");
            var owner = CookbookObject("site-routing-owner", "Polyshir");
            owner.SetStringProperty("QudZh.LairName.Source", "Polyshir");
            owner.SetStringProperty("QudZh.LairName.Display", "波利希尔");
            game.ZoneManager.CachedObjects["site-routing-lair-owner"] = owner;
            var terrain = CookbookObject("site-routing-village", source);
            Gender.Genders = new StringMap<Gender> { ["neuter"] = new Gender("neuter") };
            terrain.GenderName = "neuter";
            terrain.Physics = new Physics { ParentObject = terrain };
            terrain.AddPart(new VillageTerrain(record), DoRegistration: false);
            var description = new Description { ParentObject = terrain, _Short = lore };
            string expected = chinese ? villageName : source;
            Check(terrain.GetDisplayName(Short: true, IncludeAdjunctNoun: true, IncludeImplantPrefix: false) == expected
                && terrain.GetDisplayName() == expected && terrain.Render.DisplayName == source
                && description.GetLongDescription().Contains(chinese ? "They revere 波利希尔." : lore),
                "Village object name or worship target diverged across the native display paths.");
            var plain = CookbookObject("site-routing-unrelated-object", source);
            Check(PlaceText.MapObjectName(plain, source) == source, "An unrelated object sharing a site name was translated.");
            var ruinsBuilder = AccessTools.DeclaredMethod(typeof(JoppaWorldBuilder), nameof(JoppaWorldBuilder.BuildMutableEncounters));
            var capture = AccessTools.DeclaredMethod(typeof(RuinsNamePatch), nameof(RuinsNamePatch.Generate));
            Check(PatchProcessor.GetCurrentInstructions(ruinsBuilder).Count(op => op.Calls(capture)) == 2,
                "Both of the world builder's named ruin routes need their selected translation captured.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            (visitDepth, visitBlueprint) = savedBlueprint;
            (game.StringGameState, game.ZoneManager, game.sultanHistory, JournalAPI.MapNotes) = (saved.Item1, saved.Item2, saved.Item3, saved.Item4);
            mapIndex.SetValue(null, saved.Item5);
            Gender.Genders = oldGender;
        }
        Console.WriteLine("Generated places: note and zone identity, passage and inspection names, and village worship references.");
    }

    private static bool RuinsFixtureBiome(string Input, ref string __result)
    {
        __result = Input + " (biome fixture)";
        return false;
    }

    private static void VerifyRuinsDisplay(bool chinese, string catalogPath)
    {
        if (!XElement.Load(catalogPath).Elements("string").Any(row => ((string)row.Attribute("ID")).EndsWith("contralateral")))
            return;
        const string root = "Narqawan";
        const string aliasKey = "QudL10n.RightPanel.PresentedPlace.";
        const string zoneId = "JoppaWorld.0.0.0.0.10";
        string article = chinese ? "该" : "the";
        string raw = (chinese ? "该" : "The") + " " + root + " Contralateral";
        string display = chinese ? "纳尔卡万对侧" : raw;
        var history = new History(100);
        var region = history.CreateEntity("fixture-ruin-region", 100);
        region.SetEntityPropertyAtCurrentYear("@siteTopology1", "anatomicalLocation");
        var game = The.Game;
        var saved = (game.ZoneManager, visitDepth, visitBlueprint);
        var fixture = new Harmony("qud.zh.ruins-display-fixture");
        var spiceRoot = AccessTools.Field(typeof(HistoricSpice), "_root");
        object savedSpice = spiceRoot.GetValue(null);
        var savedSpiceIndex = HistoricSpice._roots;
        try
        {
            Check(!game.StringGameState.ContainsKey(aliasKey + root), "The ruin fixture already had a localized root.");
            Check(RuinsNamePatch.RememberName(raw, root, region.GetCurrentSnapshot(), article, 15) == raw
                && PlaceText.Present(raw) == display, "The screenshot name was not projected from its original word pools.");
            var discovery = AccessTools.DeclaredMethod(typeof(LocationDiscoveryNamePatch), "Present");
            var mapCache = AccessTools.Field(typeof(JournalMapNote), "_displayText");
            foreach (string category in new[] { "Ruins", "Ruins with Becoming Nooks" })
            {
                var note = new JournalMapNote { ID = "ruins-display-fixture", Text = raw, Category = category, ZoneID = zoneId };
                mapCache.SetValue(note, raw + "\nfixture");
                Check(note.GetDisplayText() == display + "\nfixture" && note.Text == raw && !note.Revealed,
                    "The location journal changed the ruin's original stored name or layout.");
                Check((string)discovery.Invoke(null, new object[] { raw, note }) == display
                    && MapNoteRevealPatch.Render(raw, note, false).Contains(display, StringComparison.Ordinal),
                    "The discovery and journal reveal did not use the map note's displayed ruin name.");
            }
            var siteSpice = new JObject { ["@siteModifiers1"] = new JArray("ordinal"),
                ["@siteModifiers2"] = new JArray("ordinal", "metals", "basicColors") };
            spiceRoot.SetValue(null, siteSpice);
            HistoricSpice._roots = siteSpice.Properties().ToDictionary(row => row.Name, row => (JContainer)row.Value);
            var archived = new JournalMapNote { ID = "archived-names-fixture", Category = "Ruins", Text = "19th Shamish" };
            game.StringGameState[archived.ID + "_NameRoot"] = "Shamish";
            Check(PlaceText.MapName(archived) == (chinese ? "第19号沙米什" : archived.Text),
                "A stored ruin lacking a translated alias did not recover its original naming components.");
            archived.Text = "Silver Shamish";
            Check(PlaceText.MapName(archived) == archived.Text, "An ambiguous stored modifier was guessed.");
            var stockBlueprint = AccessTools.DeclaredMethod(typeof(ZoneManager), nameof(ZoneManager.GetZoneBlueprint),
                new[] { typeof(string), typeof(int).MakeByRefType() });
            fixture.Patch(stockBlueprint, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(LoadVisitBlueprint)));
            fixture.Patch(AccessTools.DeclaredMethod(typeof(BiomeManager), nameof(BiomeManager.MutateZoneName)),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(RuinsFixtureBiome)));
            visitDepth = 10;
            visitBlueprint = new ZoneBlueprint(null) { HasBiomes = true };
            game.ZoneManager = new ZoneManager(game);
            game.StringGameState["ZoneName_" + zoneId] = raw;
            foreach (bool authored in new[] { false, true })
            {
                game.BooleanGameState["ZoneNamedByPlayer_" + zoneId] = authored;
                string entry = ZoneEntryNamePatch.NamedDisplay(game.ZoneManager, zoneId, false, false, false, true);
                string expected = (authored ? raw : display) + " (biome fixture)";
                Check(entry == expected && game.StringGameState["ZoneName_" + zoneId] == raw,
                    "The ruin entry lost its stored name or biome composition: " + entry + " / " + expected);
            }
            string lairContext = "Beelyo-d ， legendary 那夫塔里猎手的巢穴";
            string lairDisplay = "传奇那夫塔里猎手「岩赞·英」的巢穴";
            string caption = "jungle (" + lairContext + ")，地表";
            var zone = new Zone(1, 1) { ZoneID = zoneId };
            AccessTools.Field(typeof(Zone), "_DisplayName").SetValue(zone, caption);
            game.StringGameState.Remove("ZoneName_" + zoneId);
            game.BooleanGameState["ZoneNamedByPlayer_" + zoneId] = false;
            game.StringGameState["ZoneNameContext_" + zoneId] = lairContext;
            PlaceText.Remember(lairContext, lairDisplay);
            visitBlueprint = new ZoneBlueprint(null) { Name = "jungle", IncludeContextInZoneDisplay = true, IncludeStratumInZoneDisplay = true };
            var status = AccessTools.DeclaredMethod(typeof(ZoneCaptionPatch), "StatusCaption");
            string hud = (string)status.Invoke(null, new object[] { zone });
            Check(chinese ? hud.Contains("丛林") && hud.Contains(lairDisplay) && !hud.Contains("Beelyo-d") && zone.DisplayName == caption
                : hud == caption, "The status and minimap captions did not use the localized lair context: " + hud);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            spiceRoot.SetValue(null, savedSpice);
            HistoricSpice._roots = savedSpiceIndex;
            (game.ZoneManager, visitDepth, visitBlueprint) = saved;
            game.StringGameState.Remove(aliasKey + raw);
            game.StringGameState.Remove("ZoneName_" + zoneId);
            game.StringGameState.Remove("ZoneNameContext_" + zoneId);
            game.StringGameState.Remove(aliasKey + "Beelyo-d ， legendary 那夫塔里猎手的巢穴");
            game.StringGameState.Remove("archived-names-fixture_NameRoot");
            game.BooleanGameState.Remove("ZoneNamedByPlayer_" + zoneId);
        }
        Console.WriteLine("Ruins display: screenshot word pools, discovery, both map note categories and zone biome composition.");
    }

    private static int VerifyMapNoticeVariants(string source, string display, bool chinese, string catalogPath)
    {
        const string prefix = "HallelujahJeff.QudZh.Places:Reveal:";
        const string forgotten = " (forgotten)";
        int tested = 0;
        foreach (var row in XElement.Load(catalogPath).Elements("string"))
        {
            string id = (string)row.Attribute("ID");
            if (!id.StartsWith(prefix, StringComparison.Ordinal))
                continue;
            string key = id.Substring(prefix.Length);
            bool hidden = key.EndsWith(forgotten, StringComparison.Ordinal);
            string category = hidden ? key.Substring(0, key.Length - forgotten.Length) : key;
            string name = hidden ? QudHistoryFactory.GetForgottenRuinsName() : source;
            var note = new JournalMapNote { Category = category, Text = name };
            placeOutput.Clear();
            note.Reveal("fixture");
            string expected = chinese
                ? ((string)row.Attribute("Value")).Replace("=tab=", "地点").Replace("=place=", category == "Named Locations" ? source : display)
                : "You note the location of " + name + " in the {{W|Locations > " + category + "}} section of your journal.";
            Check(placeOutput.Count == 1 && placeOutput[0] == ("journal", expected) && note.Text == name,
                "Wrong map notice or source for " + category + ": " + string.Join(" | ", placeOutput));
            tested++;
        }
        Check(tested == 13, "Some reviewed map notice variants were missing.");
        placeOutput.Clear();
        var fallback = new JournalMapNote { Category = "Uncatalogued", Text = source };
        fallback.Reveal("fixture");
        string diagnostic = chinese ? "未知的地点分类：Uncatalogued。请报告给 support@freeholdgames.com。"
            : "tell support@freeholdgames.com unknown location category: Uncatalogued";
        Check(placeOutput.SequenceEqual(new[] { ("journal", diagnostic) }) && fallback.Revealed && fallback.Category == "Uncatalogued",
            "The map notice fallback changed the original category or bypassed the stock diagnostic.");
        Console.WriteLine("Map reveal fallback verified in " + (chinese ? "zh" : "en") + ".");
        return tested;
    }

    private static void VerifyHistoricJournal(string root, string translatedRoot, bool chinese)
    {
        var historic = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.HistoricJournalText");
        if (historic == null)
            return;
        var notice = AccessTools.Method(historic, "Notice");
        foreach (var type in new[] { typeof(JournalSultanNote), typeof(JournalVillageNote) })
            Check(PatchProcessor.GetCurrentInstructions(AccessTools.Method(type, "Reveal"))
                .Count(instruction => instruction.Calls(notice)) == 1, "Missing history reveal binding: " + type);
        var modern = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.ModernHistoricJournal");
        var remember = AccessTools.Method(modern, "Remember");
        var title = AccessTools.Method(modern, "Title");
        Check(PatchProcessor.GetCurrentInstructions(AccessTools.Method(typeof(JournalStatusScreen), nameof(JournalStatusScreen.UpdateViewFromData)))
            .Count(instruction => instruction.Calls(remember)) == 1, "Missing modern history group binding.");
        Check(PatchProcessor.GetCurrentInstructions(AccessTools.Method(typeof(JournalLine), nameof(JournalLine.setData)))
            .Count(instruction => instruction.Calls(title)) == 2, "Missing modern history title bindings.");
        var statues = AccessTools.DeclaredMethod(typeof(JournalStatusScreen), nameof(JournalStatusScreen.UpdateStatues));
        var statueDisplay = AccessTools.DeclaredMethod(typeof(JournalStatueNameDisplayPatch), "Name");
        Check(PatchProcessor.GetCurrentInstructions(statues).Count(instruction => instruction.Calls(statueDisplay)) == 1,
            "Missing statue label binding.");

        var previous = placeOutput.ToArray();
        var oldHistory = The.Game.sultanHistory;
        var oldVillages = JournalAPI.VillageNotes;
        var oldSultans = JournalAPI.SultanNotes;
        var history = new History(0, new Random(120));
        The.Game.sultanHistory = history;
        JournalAPI.VillageNotes = new List<JournalVillageNote>();
        JournalAPI.SultanNotes = new List<JournalSultanNote>();
        var join = AccessTools.Method(typeof(InitializeSultan), "JoinNumeral");
        var present = AccessTools.Method(historic, "Name");
        var screen = new JournalScreen();
        var titles = (List<string>)AccessTools.Field(typeof(JournalScreen), "displayLines").GetValue(screen);
        var categoryIds = (List<string>)AccessTools.Field(typeof(JournalScreen), "categories").GetValue(screen);
        try
        {
            foreach (var (raw, display, id) in new[]
            {
                ("Joppa", "乔帕", "Joppa"),
                ("Kyakukya", "基亚库基亚", "Kyakukya"),
                ("the Yd Freehold", "伊德自由市", "The Yd Freehold"),
            })
            {
                string name = chinese ? display : raw;
                var village = new JournalVillageNote { VillageID = id, Text = "Village fixture", History = "" };
                JournalAPI.VillageNotes.Add(village);
                placeOutput.Clear();
                village.Reveal("Bookshelf");
                string expected = chinese ? "你把这条信息记在日志的「{{W|村庄史 > " + name + "}}」栏中。"
                    : "You note this piece of information in the {{W|Village Histories > " + name + "}} section of your journal.";
                Check(placeOutput.SequenceEqual(new[] { ("journal", expected) }) && village.Revealed
                    && HistoryAPI.GetEntityName(id) == raw, "Village reveal changed its name or trigger: " + string.Join(" / ", placeOutput));
                VerifyModernHeading(raw, chinese ? name : raw, village);
            }
            screen.UpdateEntries(JournalScreen.STR_VILLAGES, The.Player);
            Check(categoryIds.SequenceEqual(new[] { "Joppa", "Kyakukya", "The Yd Freehold" })
                && titles.SequenceEqual(chinese ? new[] { "乔帕", "基亚库基亚", "伊德自由市" }
                    : new[] { "Joppa", "Kyakukya", "The Yd Freehold" }), "Classic village list changed its category identity.");

            var missing = history.CreateEntity("harmony-test-unnamed", 0);
            string missingName = HistoryAPI.GetEntityName(missing.id);
            Check(missingName == "unknown" && (string)present.Invoke(null, new[] { missingName, missing.id }) == (chinese ? "未知" : "unknown"),
                "The original missing historian name was not handled.");
            foreach (var (ordinal, roman) in new[] { (1, "I"), (4, "IV"), (12, "XII") })
            {
                string raw = (string)join.Invoke(new InitializeSultan(1), new object[] { root, ordinal });
                Check(raw == root + " " + roman, "The stock name constructor changed its Roman suffix.");
                string visible = chinese ? translatedRoot + ordinal + "世" : raw;
                var entity = history.CreateEntity("harmony-sultan-" + ordinal, 0);
                entity.ApplyEvent(new SetEntityProperties(new Dictionary<string, string>
                {
                    ["name"] = raw, ["type"] = "sultan", ["nameRoot"] = root, ["suffix"] = ordinal.ToString(),
                    ["period"] = ordinal.ToString(), ["isCandidate"] = "true",
                }, null));
                var snapshot = entity.GetCurrentSnapshot();
                Check(JournalStatueNameDisplayPatch.Name(raw, snapshot) == visible && snapshot.GetProperty("name") == raw,
                    "Statue label replaced the original historic name: " + raw);
                var learned = new JournalSultanNote { SultanID = entity.id, Text = "Sultan fixture", History = "" };
                JournalAPI.SultanNotes.Add(learned);
                JournalAPI.SultanNotes.Add(new JournalSultanNote { SultanID = entity.id, Text = "Unrevealed fixture", History = "" });
                placeOutput.Clear();
                learned.Reveal("Bookshelf");
                learned.Reveal("Again");
                string expected = chinese ? "你把这条信息记在日志的「{{W|苏丹史 > " + visible + "}}」栏中。"
                    : "You note this piece of information in the {{W|Sultan Histories > " + raw + "}} section of your journal.";
                Check(placeOutput.SequenceEqual(new[] { ("journal", expected) }) && learned.LearnedFrom == "Bookshelf"
                    && HistoryAPI.GetEntityName(entity.id) == raw && learned.SultanID == entity.id && learned.Revealed,
                    "History reveal changed name, cadence, learning source or identity: " + string.Join(" / ", placeOutput));
                screen.selectedCategory = entity.id;
                screen.UpdateEntries(JournalScreen.STR_SULTANS, The.Player);
                Check(titles[0] == (chinese ? "【" + visible + "的历史】" : "[History of " + raw + "]")
                    && titles[1] == "" && screen.selectedCategory == entity.id, "The classic history title used the wrong name or selection.");
                VerifyModernHeading("{{W|HISTORY OF " + raw.ToUpperInvariant() + "}}", chinese ? "{{W|" + visible + "的历史}}" :
                    "{{W|HISTORY OF " + raw.ToUpperInvariant() + "}}", learned);
                if (ordinal == 1)
                {
                    VerifySultanObjectNames(chinese, entity, raw, visible);
                    VerifySultanStoryNames(chinese, entity, raw, visible, root, translatedRoot);
                }
            }
            System.Console.WriteLine("Historic journal: original Roman identity, three ordinals, three fixed villages, missing names and original reveals.");
        }
        finally
        {
            The.Game.sultanHistory = oldHistory;
            JournalAPI.VillageNotes = oldVillages;
            JournalAPI.SultanNotes = oldSultans;
            placeOutput.Clear();
            placeOutput.AddRange(previous);
        }

        void VerifyModernHeading(string key, string expected, IBaseJournalEntry entry)
        {
            var heading = new JournalLineData { category = true, categoryName = key };
            var first = new JournalLineData { entry = entry };
            Check(ReferenceEquals(remember.Invoke(null, new object[] { new[] { first }, heading, key }), first)
                && (string)title.Invoke(null, new object[] { heading }) == expected && heading.categoryName == key,
                "Modern history title changed the category key or selected entry: " + key);
            heading.categoryName = "Reused row";
            Check((string)title.Invoke(null, new object[] { heading }) == "Reused row", "A recycled row retained a history title.");
        }
    }

    private static void VerifySultanObjectNames(bool chinese, HistoricEntity ruler, string name, string visible)
    {
        foreach (var (id, prefix, translation) in new[] {
            ("SultanSarcophagusPeriod1", "imperial sarcophagus of ", visible + "的御用石棺"),
            ("SultanWall_Period1", "carved stone from the sultanate of ", visible + "在位时的雕花石墙"),
            ("HighCapacityWiredSultanWall_Period1", "carved stone from the sultanate of ", visible + "在位时的雕花石墙"),
            ("InnerSultanWall_Period1", "gilded marble from the sultanate of ", visible + "在位时的鎏金大理石墙"),
        })
        {
            var item = CookbookObject(id, prefix + "=sultan:1=");
            new GameTextReplace { ParentObject = item }.Replace();
            string stored = item.Render.DisplayName;
            string shown = item.GetDisplayName(AsIfKnown: true, BaseOnly: true);
            Check(stored == prefix + name && shown == (chinese ? translation + StatusMark : stored),
                "Wrong stock sultan surface or stored name: " + id + " / " + stored + " / " + shown);
            item.Render.DisplayName = prefix + "Another person";
            Check(item.GetDisplayName(AsIfKnown: true, BaseOnly: true) == item.Render.DisplayName, "An edited surface name was translated.");
        }
        var origin = ruler.events.Last();
        origin.addedListProperties ??= new Dictionary<string, List<string>>();
        origin.addedListProperties["cognomen"] = new List<string> { "无壁王" };
        const string prefixName = "shrine to ";
        var shrine = CookbookObject("SultanShrine", prefixName + name);
        shrine.AddPart(new SultanShrine { ParentObject = shrine, RevealedEventID = origin.id }, DoRegistration: false);
        shrine.SetStringProperty("WorshippedAs", name);
        foreach (var (suffix, translation) in new[] { ("", visible + "神龛"), (", 无壁王", visible + "神龛（无壁王）"), (", Custom name", null) })
        {
            string stored = shrine.Render.DisplayName = prefixName + name + suffix;
            Check(shrine.GetDisplayName(AsIfKnown: true, BaseOnly: true)
                == (chinese && translation != null ? translation + StatusMark : stored)
                && shrine.Render.DisplayName == stored && shrine.GetStringProperty("WorshippedAs") == name,
                "Wrong shrine display, original name, or worship identity: " + stored);
        }
        Console.WriteLine("Sultan objects: native name expansion, four surfaces, optional cognomen, and original worship identity.");
    }

    private static void VerifySultanStoryNames(bool chinese, HistoricEntity ruler, string name, string visible,
        string site, string translatedSite)
    {
        var story = ruler.events.Last();
        var location = ruler.history.CreateEntity("sultan-story-location", 0);
        location.ApplyEvent(new SetEntityProperties(new Dictionary<string, string>
        {
            ["type"] = "location", ["name"] = "Old " + site, ["basename"] = site,
        }, null));
        location.ApplyEvent(new SetEntityProperties(new Dictionary<string, string>
        {
            ["name"] = site + "grad",
        }, new Dictionary<string, string> { ["monuments"] = name }));
        const string unknown = "Qzxvorth";
        string raw = $"{{{{Y|{name}}}}}在Old {site}与Rebekah相见，翻过Red Rock前往{site}grad去见{unknown}。";
        string display = chinese
            ? $"{{{{Y|{visible}}}}}在旧{translatedSite}与丽贝卡相见，翻过红岩前往{translatedSite}格勒去见{unknown}。" : raw;
        story.SetEventProperty("gospel", raw);
        var note = new JournalSultanNote { SultanID = ruler.id, EventID = story.id, Text = raw, History = "journal source" };
        Check(note.GetDisplayText() == display + "\njournal source" && note.GetShortText() == display
            && note.Text == raw && story.GetEventProperty("gospel") == raw,
            "Sultan journal did not reuse known names while preserving the stored event: " + note.GetDisplayText());

        var shrine = CookbookObject("SultanShrine", "shrine to " + name);
        shrine.AddPart(new SultanShrine { RevealedEventID = story.id }, DoRegistration: false);
        var mural = CookbookObject("SultanMuralWall", "mural of " + name);
        mural.AddPart(new SultanMural { MuralEventID = story.id }, DoRegistration: false);
        foreach (var owner in new[] { shrine, mural })
        {
            var part = new Description { ParentObject = owner, Short = raw };
            Check(part.GetShortDescription(AsIfKnown: true, NoConfusion: true) == display && part._Short == raw,
                "Sultan inscription did not render the same names or changed the stored description.");
        }
        var render = AccessTools.DeclaredMethod(typeof(SultanHistoryInscribedItemPatch), "PresentInscription");
        foreach (var method in new[] { AccessTools.DeclaredMethod(typeof(ModEngraved), "AddEngraving"),
            AccessTools.DeclaredMethod(typeof(ModPainted), "AddPainting") })
            Check(PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(render)) == 2,
                "The inscribed item missed its original title or story binding: " + method);
        Console.WriteLine("Sultan story names: original generated site, ordinal, fixed names, unknown name, and unchanged stored texts.");
    }

    private static void VerifyQuestJournalDisplays(bool chinese, XRLGame game)
    {
        var location = AccessTools.DeclaredMethod(typeof(QuestGiverLocationDisplayPatch), "Location");
        var row = AccessTools.DeclaredMethod(typeof(QuestsLine), nameof(QuestsLine.setData));
        foreach (var method in new[] { AccessTools.DeclaredMethod(typeof(QuestsStatusScreen), nameof(QuestsStatusScreen.UpdateViewFromData)),
            AccessTools.DeclaredMethod(typeof(QuestsLine), nameof(QuestsLine.setData)) })
            Check(PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(location)) == 1,
                "Missing displayed quest location binding: " + method);
        var quest = new Quest { QuestGiverLocationName = "Bey Lah", QuestGiverLocationZoneID = "fixture.quest-location" };
        const string state = "ZoneNamedByPlayer_fixture.quest-location";
        Check(QuestGiverLocationDisplayPatch.Location(quest) == (chinese ? "贝拉" : "Bey Lah")
            && quest.QuestGiverLocationName == "Bey Lah", "Quest location changed a stored name or rendered incorrectly.");
        game.BooleanGameState[state] = true;
        try { Check(QuestGiverLocationDisplayPatch.Location(quest) == "Bey Lah", "A player-authored quest location was translated."); }
        finally { game.BooleanGameState.Remove(state); }
        Check(PatchProcessor.GetCurrentInstructions(row).Count(op => op.Calls(
            AccessTools.DeclaredMethod(typeof(QuestGiverLocationDisplayPatch), "Giver"))) == 1,
            "The modern quest row missed the giver name adapter.");
        foreach (var (id, native, display) in new[] { ("A Call to Arms", "{{Y|Otho}}", "{{Y|奥索}}"),
            ("Find Eskhind", "Hindriarch Keh", "鹿人女主凯赫"), ("More Than a Willing Spirit", "communications panel", "通讯面板"),
            ("What's Eating the Watervine?", "Mehmet", "梅赫梅特"), ("custom", "{{Y|Otho}}", "{{Y|Otho}}") })
        {
            var giver = new Quest { ID = id, QuestGiverName = native };
            Check(QuestGiverLocationDisplayPatch.Giver(giver) == (chinese ? display : native) && giver.QuestGiverName == native,
                "Quest giver display changed an original name or its color: " + id);
        }
        var spread = new Quest { ID = "fixture", SystemType = typeof(XRL.World.QuestManagers.SpreadPax), QuestGiverName = "Pax Klanq" };
        Check(QuestGiverLocationDisplayPatch.Giver(spread) == (chinese ? "帕克斯·克兰克" : "Pax Klanq"),
            "Dynamic quest giver missed the original system identity.");

        var screen = Blank<JournalStatusScreen>();
        screen.categoryInfos = new List<JournalStatusScreen.CategoryInfo> { new JournalStatusScreen.CategoryInfo() };
        foreach (var (name, translated) in new[] { ("Dimensions", "维度"), ("Named Locations", "已命名地点"),
            ("Ruins with Becoming Nooks", "有成形龛的遗迹") })
        {
            Check(JournalMapNote.Categories.GetDisplayName(name) == (chinese ? translated : name),
                "Wrong map note category label: " + name);
            VerifyHeading(JournalScreen.STR_LOCATIONS, name, name, translated + StatusMark, new JournalMapNote { Category = name });
        }
        VerifyHeading(JournalScreen.STR_LOCATIONS, "Unknown", "Unknown", "未知" + StatusMark, new JournalMapNote());
        VerifyHeading(JournalScreen.STR_LOCATIONS, "Unknown", "Unknown", "Unknown", new JournalMapNote { Category = "Unknown" });
        VerifyHeading(JournalScreen.STR_OBSERVATIONS, "Unknown", "Unknown", "未知" + StatusMark, new JournalObservation());
        VerifyHeading(JournalScreen.STR_OBSERVATIONS, "Unknown", "Unknown", "Unknown", new JournalObservation { LearnedFrom = "Unknown" });
        VerifyHeading(JournalScreen.STR_SULTANS, "Unknown", "{{W|HISTORY OF UNKNOWN}}", "{{W|未知苏丹的历史}}" + StatusMark,
            new JournalSultanNote { SultanID = "harmony-test-no-such-sultan" });
        var classic = Blank<JournalScreen>();
        foreach (string name in new[] { "displayLines", "entries", "entryForDisplayLine", "categories" })
        {
            var field = AccessTools.DeclaredField(typeof(JournalScreen), name);
            field.SetValue(classic, Activator.CreateInstance(field.FieldType));
        }
        var categories = AccessTools.DeclaredField(typeof(JournalScreen), "categories");
        var lines = AccessTools.DeclaredField(typeof(JournalScreen), "displayLines");
        var mapCategoryCache = AccessTools.DeclaredField(typeof(JournalAPI), "_mapNoteCategories");
        var oldCategoryCache = mapCategoryCache.GetValue(null);
        var oldMaps = JournalAPI.MapNotes;
        const string dimensions = "Dimensions";
        const string custom = "Fixture local custom category";
        const string dimensionToggle = dimensions + "_mapnotetoggle";
        bool hadToggle = game.IntGameState.TryGetValue(dimensionToggle, out int oldToggle);
        try
        {
            game.IntGameState[dimensionToggle] = 0;
            JournalAPI.MapNotes = new List<JournalMapNote> {
                new JournalMapNote { Category = custom, Revealed = true },
                new JournalMapNote { Category = dimensions, Revealed = true },
                new JournalMapNote { Category = "Undiscovered fixture" },
            };
            mapCategoryCache.SetValue(null, null);
            classic.UpdateEntries(JournalScreen.STR_LOCATIONS, game.Player.Body);
            Check(((List<string>)categories.GetValue(classic)).SequenceEqual(new[] { dimensions, custom })
                && ((List<string>)lines.GetValue(classic)).SequenceEqual(new[] {
                    "[ ] " + (chinese ? "维度" + StatusMark : dimensions),
                    "[{{G|X}}] " + custom,
                }) && JournalAPI.MapNotes[1].Category == dimensions,
                "The classic location list lost the stock category key, toggle, order, or authored fallback.");
        }
        finally
        {
            JournalAPI.MapNotes = oldMaps;
            mapCategoryCache.SetValue(null, oldCategoryCache);
            if (hadToggle)
                game.IntGameState[dimensionToggle] = oldToggle;
            else
                game.IntGameState.Remove(dimensionToggle);
        }
        Console.WriteLine("Archived classic journal locations: displayed category, original key order, toggle and authored fallback.");
        var observations = JournalAPI.Observations;
        var notices = placeOutput.ToArray();
        var rng = Stat.Rnd;
        bool hadMark = game.StringGameState.TryGetValue("MarkOfDeath", out string priorMark);
        try
        {
            JournalAPI.Observations = new List<JournalObservation>();
            Stat.Rnd = new Random(242);
            XRLCore.Core.CreateMarkOfDeath();
            var note = JournalAPI.GetObservation("MarkOfDeathSecret");
            string mark = game.StringGameState["MarkOfDeath"];
            string notice = chinese ? "你寻回了故去苏丹国的死亡印记。" : "You recover the Mark of Death of the late sultanate.";
            Check(note != null && note.RevealText == notice && !note.Revealed && mark.Length == 6 && mark.SequenceEqual(mark.Reverse()),
                "The original Mark of Death did not create the expected secret or reveal text.");
            string body = chinese ? "苏丹晚期遗失的死亡印记是" + mark + "。" : "The lost Mark of Death from the late sultanate was " + mark + ".";
            string expanded = string.IsNullOrEmpty(note.History) ? body : body + "\n" + note.History;
            Check(note.GetShortText() == body && note.GetDisplayText() == expanded,
                "A fresh Mark of Death observation lost its saved mark or translated body: " + note.GetDisplayText());
            placeOutput.Clear();
            note.Reveal("fixture");
            note.Reveal("later");
            Check(note.Revealed && note.LearnedFrom == "fixture" && placeOutput.Count == 1 && placeOutput[0].Text.Contains(notice),
                "The original Mark of Death notification was untranslated, skipped, or repeated.");
        }
        finally
        {
            JournalAPI.Observations = observations;
            Stat.Rnd = rng;
            if (hadMark)
                game.StringGameState["MarkOfDeath"] = priorMark;
            else
                game.StringGameState.Remove("MarkOfDeath");
            placeOutput.Clear();
            placeOutput.AddRange(notices);
        }
        System.Console.WriteLine("Quest and journal display: pin and row locations, player names, category keys and missing journal sources.");
        System.Console.WriteLine("Journal category row reuse: original set clears the prior display label while retaining group identity.");
        System.Console.WriteLine("Journal category release: original free clears the prior display label and returns the row to its pool.");

        void VerifyHeading(string tab, string key, string raw, string translated, IBaseJournalEntry entry)
        {
            screen.categoryInfos[0].Name = tab;
            var heading = new JournalLineData().set(null, screen, category: true, categoryName: raw);
            var line = new JournalLineData { entry = entry };
            Check(ReferenceEquals(ModernHistoricJournal.Remember(new[] { line }, heading, key), line)
                && heading.categoryName == raw && ModernHistoricJournal.Title(heading) == (chinese ? translated : raw),
                "Incorrect journal category heading for " + tab + "/" + key + ": " + ModernHistoricJournal.Title(heading));
            Check(ReferenceEquals(heading.set(null, screen, category: true, categoryName: raw), heading)
                && heading.categoryName == raw && ModernHistoricJournal.Title(heading) == raw,
                "Reusing the original journal row retained the display label for " + tab + "/" + key + ".");
            ModernHistoricJournal.Remember(new[] { line }, heading, key);
            var pool = AccessTools.DeclaredField(typeof(XRL.UI.Framework.PooledFrameworkDataElement<JournalLineData>), "pool");
            object previousPool = pool.GetValue(null);
            try
            {
                pool.SetValue(null, new Queue<JournalLineData>());
                heading.free();
                Check(ReferenceEquals(XRL.UI.Framework.PooledFrameworkDataElement<JournalLineData>.next(), heading) && heading.categoryName == null,
                    "The original journal pool did not release its row.");
                heading.categoryName = raw;
                Check(ModernHistoricJournal.Title(heading) == raw, "The released journal row retained its prior translated title.");
            }
            finally
            {
                pool.SetValue(null, previousPool);
            }
        }
    }

    private static void VerifyJournalLandmarkDirections(bool chinese, string catalog, XRLGame game)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        var locale = Blank<ModInfo>();
        locale.ID = ScopedStringLoadPatch.ModId;
        WithProbeStringLayer(chinese, () => new[] { standalone }, () =>
        {
            var alternate = AccessTools.DeclaredField(typeof(XRLGame), "_AlternateStart");
            var alternateLandmarks = AccessTools.DeclaredField(typeof(LoreGenerator), "landmarks_altStart");
            var saved = (Alternate: alternate.GetValue(game), Landmarks: alternateLandmarks.GetValue(null), game.ZoneManager);
            void Verify(int x, int y, int z, bool alternateStart, string zh, string en)
            {
                alternate.SetValue(game, alternateStart);
                string zone = $"JoppaWorld.{x}.{y}.1.1.{z}";
                var entry = new JournalMapNote { Text = "Fixture landmark", ZoneID = zone };
                string expected = chinese ? zh + StatusMark : en;
                string shown = XRL.World.Text.Delegates.JournalReplacers.Location(null, entry);
                Check(shown == expected && LoreGenerator.GenerateLandmarkDirectionsTo(zone, alternateStart) == expected
                    && entry.GetDisplayText().Contains(expected, StringComparison.Ordinal)
                    && entry.ZoneID == zone && entry.Text == "Fixture landmark",
                    "The native directions changed the landmark, coordinates or journal identity: " + shown);
            }
            try
            {
                game.ZoneManager = new ZoneManager(game);
                Verify(11, 20, 10, false, "红岩附近", "near Red Rock");
                Verify(10, 19, 13, false, "红岩以西 1 帕拉桑、以北 1 帕拉桑，地下 3 层",
                    "1 parasang west and 1 parasang north of Red Rock, 3 strata deep");
                Verify(24, 15, 10, false, "砂砾门以东 2 帕拉桑、以南 1 帕拉桑", "2 parasangs east and 1 parasang south of Grit Gate");
                Verify(22, 15, 10, false, "砂砾门以南 1 帕拉桑", "1 parasang south of Grit Gate");
                Verify(11, 21, 10, false, "乔帕以北 1 帕拉桑", "1 parasang north of Joppa");
                Verify(11, 22, 12, true, "乔帕遗址附近，地下 2 层", "near the ruins of Joppa, 2 strata deep");
                alternateLandmarks.SetValue(null, new Dictionary<string, int[]>());
                Verify(11, 22, 12, true, "附近，地下 2 层", "near , 2 strata deep");
            }
            finally
            {
                alternate.SetValue(game, saved.Alternate);
                alternateLandmarks.SetValue(null, saved.Landmarks);
                game.ZoneManager = saved.ZoneManager;
            }
        }, locale, standaloneOnly: true);
        Console.WriteLine("Journal landmark directions: native nearest landmark, ties, alternate start, direction, distance and strata.");
    }

    private static void VerifyComposedMapSecrets(string source, string display, bool chinese, string catalogPath, FieldInfo displayCache)
    {
        const string prefix = "HallelujahJeff.QudZh.Places:MapComposition:";
        if (!XElement.Load(catalogPath).Elements("string").Any(row => ((string)row.Attribute("ID")).StartsWith(prefix, StringComparison.Ordinal)))
            return;

        const string zoneId = "fixture.map-secrets";
        const string category = "Settlements";
        const string description = "\n{{Y|Directions fixture}}";
        var builder = new JoppaWorldBuilder();
        var variants = new List<(string Raw, string Suffix)>();
        foreach (var (suffix, translatedSuffix) in new[]
        {
            (", goatfolk village", "（羊民村落）"), (" ，羊民村落", "（羊民村落）"),
            (", goatfolk haunt", "（羊民出没地）"), (" ，羊民出没地", "（羊民出没地）"),
        })
            variants.Add((source + suffix, translatedSuffix));

        var generate = AccessTools.DeclaredMethod(typeof(JoppaWorldBuilder), nameof(JoppaWorldBuilder.BuildMutableEncounters));
        var instructions = PatchProcessor.GetOriginalInstructions(generate);
        var mod = Blank<ModInfo>();
        mod.ID = ScopedStringLoadPatch.ModId;
        string baseStrings = Path.Combine(Path.GetDirectoryName(catalogPath), "QudZhBase.Strings.zh.xml");
        WithProbeStringLayer(chinese, () => new[] { baseStrings }, () =>
        {
            VerifyWorldHistoryNativeLabels(chinese);
            foreach (var (key, generator, englishSuffix, chineseSuffix) in new[]
            {
                ("goatfolkvillagename", nameof(SettlementNames.GenerateGoatfolkVillageName), ", goatfolk village", "（羊民村落）"),
                ("villagename", nameof(SettlementNames.GenerateGoatfolkQlippothVillageName), ", goatfolk haunt", "（羊民出没地）"),
            })
            {
                string template = "=" + key + "=" + englishSuffix;
                int start = instructions.FindIndex(op => op.LoadsConstant(template));
                Check(start >= 0 && instructions.Count(op => op.LoadsConstant(template)) == 1
                    && instructions[start + 1].operand is MethodInfo lookup && lookup.Name == "_T"
                    && instructions.Skip(start + 2).Take(10).Any(op => op.LoadsConstant(key))
                    && instructions.Skip(start + 2).Take(10).Any(op => op.operand is MethodInfo call
                        && call.DeclaringType == typeof(SettlementNames) && call.Name == generator),
                    "The original encounter no longer uses its settlement name template: " + template);
                int render = instructions.FindIndex(start + 2, op => op.operand is MethodInfo call
                    && call.Name == nameof(ToString) && call.ReturnType == typeof(string));
                Check(render > start && instructions[render + 1].IsStloc(),
                    "The original settlement text no longer supplies a stored name: " + template);
                int name = instructions[render + 1].LocalIndex();
                var write = AccessTools.DeclaredMethod(typeof(JoppaWorldBuilder), nameof(JoppaWorldBuilder.AddSecret));
                int registration = instructions.FindIndex(render + 2, op => op.Calls(write));
                Check(registration > render
                    && instructions.Skip(render + 2).Take(registration - render - 2)
                        .Count(op => op.IsLdloc() && op.LocalIndex() == name) == 2,
                    "The native settlement name no longer reaches both zone and map registration: " + template);
                string rawName = Strings._T(template).SetArgument(key, source).ToString();
                Check(rawName == source + (chinese ? chineseSuffix : englishSuffix),
                    "Unexpected standalone settlement format: " + rawName);
                variants.Add((rawName, chineseSuffix));
            }
        }, mod, standaloneOnly: true);

        var index = AccessTools.Field(typeof(JournalAPI), "_mapNotesByZone");
        var oldIndex = index.GetValue(null);
        index.SetValue(null, new Dictionary<string, List<JournalMapNote>>());
        var previous = placeOutput.ToArray();
        try
        {
            for (int i = 0; i < variants.Count; i++)
            {
                var (raw, translatedSuffix) = variants[i];
                string id = "harmony-settlement-secret-" + i;
                string expected = chinese ? display + translatedSuffix : raw;
                placeOutput.Clear();
                try
                {
                    Check(builder.AddSecret(zoneId, raw, new[] { "fixture" }, category, id) == id,
                        "Original map secret registration did not return its ID.");
                    var note = JournalAPI.GetMapNote(id);
                    Check(note != null && note.Text == raw && note.Category == category && note.ZoneID == zoneId
                        && note.Attributes.SequenceEqual(new[] { "fixture" }) && !note.Revealed
                        && JournalAPI.GetMapNotesForZone(zoneId).Contains(note) && placeOutput.Count == 0,
                        "Map secret registration changed the stored name, metadata, or reveal timing.");
                    displayCache.SetValue(note, raw + description);
                    Check(note.GetDisplayText() == expected + description && (string)displayCache.GetValue(note) == raw + description,
                        "Map secret display changed the stored name or lost its description.");
                    note.Reveal("fixture");
                    string message = chinese ? "你把" + expected + "的位置记在日志的「{{W|地点 > 聚居地}}」栏。"
                        : "You note the location of " + expected + " in the {{W|Locations > Settlements}} section of your journal.";
                    Check(placeOutput.SequenceEqual(new[] { ("journal", message) }) && note.Revealed && note.Text == raw,
                        "Map secret reveal did not use the expected name and original reveal state.");
                    note.Category = "Named Locations";
                    Check(note.GetDisplayText() == raw + description, "A player-authored settlement name was translated.");
                }
                finally
                {
                    JournalAPI.NotesByID.Remove(id);
                }
            }
            System.Console.WriteLine("Map secret names verified: 4 original registrations, indexed lookups, entry and reveal displays.");
            System.Console.WriteLine("Mutable settlement archive: both native encounter names reach the original map registration, entry and reveal displays.");
        }
        finally
        {
            index.SetValue(null, oldIndex);
            placeOutput.Clear();
            placeOutput.AddRange(previous);
        }
    }

    private static void VerifyWorldHistoryNativeLabels(bool chinese)
    {
        foreach (var (token, context, key, translation) in new[]
        {
            (0x06004471, "HistoricEvent InitializeRegion orgPrincipleStash", "sultans", "苏丹们"),
            (0x060044BD, "QudHistoryFactory article chance", "the", "该"),
        })
        {
            var method = typeof(GameObject).Module.ResolveMethod(token);
            var code = PatchProcessor.GetOriginalInstructions(method);
            int sites = Enumerable.Range(1, code.Count - 2).Count(i => code[i].LoadsConstant(key) && code[i - 1].LoadsConstant(context)
                && code[i + 1].operand is MethodInfo lookup && lookup.DeclaringType == typeof(Strings) && lookup.Name == "_S");
            Check(sites == 1
                && Strings._S(context, key) == (chinese ? translation : key),
                $"Wrong independent native history lookup at {token:X8}: {context} / {key}.");
        }
        System.Console.WriteLine("Historic name archive: original region idol and ruins article lookup and independent Chinese resource.");
    }

    private sealed class WorldSecretBiome : IBiome
    {
        internal string StrongZone;
        internal int WeepColumn = -1;
        public override int GetBiomeValue(string zone) => zone == StrongZone ? 3 : 0;
        public override int GetBiomeValueIndex(int x, int y, int z) => x == WeepColumn && y == 4 && z == 10 ? 1 : 0;
    }

    private static HashSet<string> worldSecretBiomeZones;
    private static Dictionary<string, GameObject> worldSecretObjects;

    private static bool FixtureBiomeAllowed(string ZoneID, ref bool __result)
    {
        __result = worldSecretBiomeZones.Contains(ZoneID);
        return false;
    }

    private static bool FixtureWorldSecretObject(string ObjectBlueprint, ref GameObject __result)
        => !worldSecretObjects.TryGetValue(ObjectBlueprint, out __result);

    private static void VerifyFixtureMamonRiver(List<Location2D> __result)
        => Check(__result.Count > 18, "The fixture seed produced a short Mamon river: " + __result.Count);

    private static void WithWorldBiomeBlueprints(string stock, string bundle, ModInfo mod, bool chinese, Action verify)
    {
        const string root = "biomes";
        string original = Path.Combine(stock, "Biomes.xml");
        string overlay = Path.Combine(bundle, "QudZhBase.Biomes.xml");
        var rootIndex = (Dictionary<string, List<DataFile>>)AccessTools.Field(typeof(DataManager), "XMLFilesByRoot").GetValue(null);
        var cache = AccessTools.Method(typeof(DataManager), "CacheFile");
        var type = typeof(BiomeBlueprint).GetNestedType("InternalFactory", BindingFlags.NonPublic);
        var factory = (Factory)AccessTools.Field(type, "Instance").GetValue(null);
        var registry = typeof(IFactory<BiomeBlueprint>);
        var maps = new[] { "Valid", "Resolving", "Removed" }.Select(field =>
            (StringMap<BiomeBlueprint>)AccessTools.Field(registry, field).GetValue(null)).ToArray();
        var oldEntries = maps.Select(map => map.ToArray()).ToArray();
        var finished = AccessTools.Field(registry, "Finished");
        var oldFinished = finished.GetValue(null);
        var oldState = factory.State;
        bool hadRoot = rootIndex.Remove(root, out var prior);
        try
        {
            foreach (var map in maps)
                map.Clear();
            finished.SetValue(null, false);
            cache.Invoke(null, new object[] { original, null });
            cache.Invoke(null, new object[] { overlay, mod });
            var files = DataManager.GetXMLFilesWithRoot(root);
            files.Sort();
            Check(files.Count == (chinese ? 2 : 1) && files[0].Path == original && (!chinese || files[1].Path == overlay),
                "The original biome data index used the wrong language or merge order.");
            foreach (string step in new[] { "InvokeReset", "InvokeLoad", "InvokeFinish" })
                AccessTools.DeclaredMethod(typeof(Factory), step).Invoke(factory, null);
            verify();
        }
        finally
        {
            rootIndex.Remove(root);
            if (hadRoot)
                rootIndex.Add(root, prior);
            for (int i = 0; i < maps.Length; i++)
            {
                maps[i].Clear();
                foreach (var pair in oldEntries[i])
                    maps[i].Add(pair.Key, pair.Value);
            }
            finished.SetValue(null, oldFinished);
            factory.State = oldState;
        }
    }

    private static void VerifyWorldBuilderSecrets(bool chinese, string catalog, string stock, XRLGame game, FieldInfo displayCache, string directory)
    {
        const string worldId = "JoppaWorld";
        const string artifactTable = "StaticObjectsTable:GreatMachine_Artifact";
        const string lairPrompt = "You discover a lair. Would you like to investigate?";
        var mod = Blank<ModInfo>();
        AccessTools.Field(typeof(ModInfo), "ID").SetValue(mod, ScopedStringLoadPatch.ModId);
        mod.Manifest = new ModManifest();
        string bundle = Path.GetDirectoryName(catalog);
        WithProbeStringLayer(chinese, () => new[] { Path.Combine(bundle, "QudZhBase.Strings.zh.xml") }, () =>
        {
            var world = new Zone(80, 25) { ZoneID = worldId };
            var builder = new JoppaWorldBuilder { WorldZone = world, worldInfo = new WorldInfo() };
            builder.mutableMap.Init(world.Width * 3, world.Height * 3);
            var oldManager = game.ZoneManager;
            var oldStringState = game.StringGameState;
            var oldIntState = game.IntGameState;
            var oldBooleanState = game.BooleanGameState;
            bool oldEncounterSymbols = Options.ShowOverlandEncounters;
            var indexedMaps = AccessTools.Field(typeof(JournalAPI), "_mapNotesByZone");
            var oldIndex = indexedMaps.GetValue(null);
            var oldNotes = JournalAPI.MapNotes;
            bool oldSorting = JournalAPI.sorting;
            var factoryField = AccessTools.Field(typeof(GameObjectFactory), "_Factory");
            var oldFactory = factoryField.GetValue(null);
            var populationField = AccessTools.Field(typeof(PopulationManager), "_Populations");
            var oldPopulation = populationField.GetValue(null);
            var factionTable = AccessTools.Field(typeof(Factions), "FactionTable");
            var oldFactions = factionTable.GetValue(null);
            var factory = new GameObjectFactory();
            var oldRandom = Stat.Rnd;
            var oldDice = Stat.Rand;
            var oldShuffle = Calc.R;
            var oldGenders = Gender.Genders;
            var oldNeuter = Gender.DefaultNeuter;
            var oldOutput = placeOutput.ToArray();
            var usedIds = new HashSet<string>();
            var worldFixture = new Harmony("hallelujahjeff.qud.zh.world-secret.fixture");
            void Seed(int seed)
            {
                Stat.Rnd = new Random(seed * 17 + 5);
                Stat.Rand = new Random(seed * 53 + 7);
                Calc.Reseed(seed * 91 + 13);
            }
            GameObject Terrain(string blueprint, int x, int y = 1)
            {
                var cell = world.GetCell(x, y);
                var obj = CookbookObject(blueprint, blueprint);
                obj.GetBlueprint().Tags = new Dictionary<string, string>();
                obj.Physics = new Physics { ParentObject = obj, _CurrentCell = cell };
                cell.Objects.Add(obj);
                factory.Blueprints[blueprint] = obj.GetBlueprint();
                return obj;
            }
            void PrepareTile(string terrain, int x)
            {
                builder.worldInfo.terrainLocations[terrain] = new List<Location2D> { Location2D.Get(x, 1) };
                builder.mutableMap.SetMutable(Location2D.Get(3 * x + 1, 4), 1);
            }
            string ZoneAt(int x, int z) => ZoneID.Assemble(worldId, x, 1, 1, 1, z);
            try
            {
                game.ZoneManager = new ZoneManager(game);
                game.ZoneManager.CachedZones[worldId] = world;
                game.StringGameState = new Dictionary<string, string>(oldStringState);
                game.IntGameState = new Dictionary<string, int>(oldIntState);
                game.BooleanGameState = new Dictionary<string, bool>(oldBooleanState);
                Options.ShowOverlandEncounters = false;
                Gender.Genders = new StringMap<Gender> { ["neuter"] = Gender.DefaultNeuter = new Gender("neuter") };
                indexedMaps.SetValue(null, new Dictionary<string, List<JournalMapNote>>());
                JournalAPI.MapNotes = new List<JournalMapNote>();
                factoryField.SetValue(null, factory);
                populationField.SetValue(null, new Dictionary<string, PopulationInfo>());
                using var rows = new StreamWriter(Path.Combine(directory, "harmony-world-builder-secrets-" + (chinese ? "zh" : "en") + ".jsonl"));
                JournalMapNote Note(string route, string id, string zone, string category, string title, string[] attributes,
                    string blueprint = null, string prompt = null, int next = 0, int nextDice = 0, int seed = 0, int nextShuffle = 0,
                    Action reveal = null)
                {
                    usedIds.Add(id);
                    var note = JournalAPI.GetMapNote(id);
                    Check(note != null && note.ZoneID == zone && note.Category == category && !note.Revealed
                        && note.Attributes.SequenceEqual(attributes) && JournalAPI.GetMapNotesForZone(zone).Contains(note)
                        && placeOutput.Count == 0, "The original world secret changed registration, position or discovery category: " + route);
                    Check(note.Text == title, "The original world secret did not register its expected localized name: " + route + " / " + note.Text + " / " + title);
                    displayCache.SetValue(note, note.Text);
                    Check(note.GetDisplayText() == title, "The original journal broke the name in the location title: " + route);
                    if (reveal == null)
                    {
                        note.Reveal("world builder fixture");
                        note.Reveal("later");
                    }
                    else
                    {
                        reveal();
                        reveal();
                    }
                    string log = placeOutput.Single().Text;
                    Check(note.Revealed && note.LearnedFrom == (reveal == null ? "world builder fixture" : null) && log.Contains(title),
                        "The original world discovery omitted its name, skipped reveal, or repeated: " + route + " / " + log);
                    rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { route, id, zone, category, title, attributes, blueprint, prompt, next, nextDice, seed, nextShuffle, log }));
                    placeOutput.Clear();
                    return note;
                }
                placeOutput.Clear();
                Seed(0);
                builder.AddHamilcrabSecret();
                Check(JournalAPI.GetMapNote("$hamilcrab") == null && placeOutput.Count == 0,
                    "The original shop secret registered without its terrain.");
                Terrain("TerrainGolgotha", 1);
                Terrain("TerrainBethesdaSusa", 2);
                Terrain("TerrainAsphaltMines", 3);
                foreach (var (route, add, x, en, zh) in new (string, Action, int, string, string)[] {
                    ("agolgot", builder.AddAgolgotLairSecret, 1, "the cradle of {{M|Girsh Agolgot}}", "{{M|吉什·阿戈尔戈特}}的摇篮"),
                    ("bethsaida", builder.AddBethsaidaLairSecret, 2, "the cradle of {{M|Girsh Bethsaida}}", "{{M|吉什·拜塞斯达}}的摇篮"),
                })
                {
                    add();
                    Note(route, "$" + route + "lair", ZoneAt(x, ZoneBuilderSandbox.GetOracleIntColumn(x, 1, 1, 1, 40, 45) - 2),
                        "Lairs", chinese ? zh : en, new[] { "lair", route, "nephilim" });
                }
                builder.AddHamilcrabSecret();
                Note("hamilcrab", "$hamilcrab", ZoneAt(3, 40), "Merchants", chinese ? "哈米尔蟹的商店" : "Hamilcrab's shop",
                    new[] { "special", "oddity", "merchant" });
                foreach (var (route, terrain, x, add, en, zh, maker) in new (string, string, int, Action, string, string, string)[] {
                    ("qasqon", "MoonStair", 4, builder.AddQasQonLair, "the chuppah of {{M|Girsh Qas and Girsh Qon}}", "{{M|吉什·卡斯与吉什·孔}}的婚篷", "QasQonLair"),
                    ("rermadon", "PalladiumReef", 5, builder.AddRermadonLair, "the cradle of {{M|Girsh Rermadon}}", "{{M|吉什·雷尔玛顿}}的摇篮", "RermadonLair"),
                })
                {
                    var obj = Terrain("Terrain" + terrain, x);
                    var travel = obj.AddPart(new TerrainTravel { ParentObject = obj }, DoRegistration: false);
                    PrepareTile(terrain, x);
                    add();
                    string target = ZoneAt(x, 10);
                    string id = "$" + route + "lair";
                    var encounter = travel.Encounters.Single();
                    Check(encounter.secretID == id && encounter.Zone == target && encounter.Optional && encounter.Enabled
                        && encounter.Text == (chinese ? "你发现一处巢穴。要去探查一番吗？" : lairPrompt)
                        && game.ZoneManager.GetBuilderCollection(ZoneAt(x, 13)).Any(step => step.Class == maker
                            && Equals(step.Parameters["Nephal"], true)), "The original lair changed its overland encounter or final builder: " + route);
                    Note(route, id, target, "Lairs", chinese ? zh : en, new[] { "lair", route, "nephilim", terrain.ToLowerInvariant() }, prompt: encounter.Text);
                }

                var shrineTerrain = Terrain("TerrainJungle", 28, 19);
                var shrineTravel = shrineTerrain.AddPart(new TerrainTravel { ParentObject = shrineTerrain }, DoRegistration: false);
                var ape = CookbookObject("Oboroqoru", chinese ? "奥博罗阔鲁" : "Oboroqoru");
                ape.ID = "fixture-ape-lair-owner";
                worldSecretObjects = new Dictionary<string, GameObject> { ["Oboroqoru"] = ape };
                worldFixture.Patch(AccessTools.DeclaredMethod(typeof(GameObjectFactory), nameof(GameObjectFactory.CreateObject), new[] { typeof(string) }),
                    prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(FixtureWorldSecretObject))));
                var apes = new Faction("Apes");
                factionTable.SetValue(null, new Dictionary<string, Faction> { ["Apes"] = apes });
                var shrine = Location2D.Get(85, 58);
                builder.mutableMap.SetMutable(shrine, 1);
                Seed(299);
                builder.AddOboroqorusLair();
                string ShrineZone(int depth) => Zone.XYToID(worldId, shrine.X, shrine.Y, depth);
                string apeContext = chinese ? "猿神奥博罗阔鲁的巢穴" + StatusMark : "the lair of Oboroqoru, Ape God";
                var shrineEncounter = shrineTravel.Encounters.Single();
                Check(apes.HolyPlaces.SequenceEqual(Enumerable.Range(10, 10).Select(ShrineZone))
                    && apes.HolyPlaces.All(zone => game.StringGameState["ZoneNameContext_" + zone] == apeContext)
                    && shrineEncounter.secretID == "$oboroqorulair" && shrineEncounter.Zone == ShrineZone(10) && shrineEncounter.Optional
                    && HasBuilder(ShrineZone(19), "AddObjectBuilder", "Object", ape.ID)
                    && ape.GetStringProperty("nosecret") == "$oboroqorulair", "The ape god's floors lost their name, holy places or original owner.");
                Note("oboroqoru", "$oboroqorulair", ShrineZone(10), "Lairs",
                    chinese ? "{{M|猿神奥博罗阔鲁}}的巢穴" + StatusMark : "the lair of {{M|Oboroqoru, Ape God}}",
                    new[] { "lair", "oboroqoru", "ape", "jungle" }, prompt: shrineEncounter.Text,
                    next: Stat.Rnd.Next(), nextDice: Stat.Rand.Next(), nextShuffle: Calc.R.Next());

                const int pitColumn = 43;
                var pitTerrain = Terrain("TerrainSaltmarsh", pitColumn);
                var pitTravel = pitTerrain.AddPart(new TerrainTravel { ParentObject = pitTerrain }, DoRegistration: false);
                PrepareTile("Saltmarsh", pitColumn);
                Seed(313);
                builder.AddShugruithLair();
                var pit = pitTravel.Encounters.Single();
                var cradle = JournalAPI.GetMapNote("$shugruithlair");
                Check(pit.Zone == ZoneAt(pitColumn, 10) && pit.secretID == "$shugruithmouth" && pit.Optional
                    && cradle != null && Enumerable.Range(40, 8).Any(depth => cradle.ZoneID == ZoneAt(pitColumn, depth))
                    && HasBuilder(pit.Zone, "AddLocationFinder", "SecretID", "$shugruithmouth")
                    && HasBuilder(cradle.ZoneID, "ShugLair", "l", 0), "The Burrower's original linked entrance and cradle builders changed.");
                Note("shug-mouth", "$shugruithmouth", pit.Zone, "Lairs",
                    chinese ? "{{M|掘地者舒格鲁斯}}之口" + StatusMark : "the mouth of {{M|Shug'ruith the Burrower}}",
                    new[] { "lair", "shugruith", "nephilim", "saltmarsh" }, prompt: pit.Text);
                Note("shug-cradle", "$shugruithlair", cradle.ZoneID, "Lairs",
                    chinese ? "{{M|掘地者舒格鲁斯}}的摇篮" + StatusMark : "the cradle of {{M|Shug'ruith the Burrower}}",
                    new[] { "lair", "shugruith", "nephilim", "saltmarsh" },
                    next: Stat.Rnd.Next(), nextDice: Stat.Rand.Next(), nextShuffle: Calc.R.Next());
                builder.mutableMap.SetMutable(Location2D.Get(3 * pitColumn + 1, 4), 0);

                using var stockReader = System.Xml.XmlReader.Create(Path.Combine(stock, "ObjectBlueprints", "Items.xml"),
                    new System.Xml.XmlReaderSettings { CheckCharacters = false });
                var source = XElement.Load(stockReader);
                var translated = XElement.Load(Path.Combine(bundle, "QudZhBase.Objects.xml"));
                string RenderName(XElement node) => (string)node.Elements("part").Single(part => (string)part.Attribute("Name") == "Render").Attribute("DisplayName");
                var artifacts = source.Elements("object")
                    .Where(node => node.Elements("tag").Any(tag => (string)tag.Attribute("Name") == artifactTable)).ToArray();
                Check(artifacts.Length == 4, "The stock Great Machine population changed its blueprint list.");
                foreach (var original in artifacts)
                {
                    string key = (string)original.Attribute("Name");
                    var blueprint = new GameObjectBlueprint { Name = key,
                        Tags = original.Elements("tag").ToDictionary(tag => (string)tag.Attribute("Name"), tag => (string)tag.Attribute("Value") ?? "") };
                    var visible = chinese ? translated.Elements("object").Single(node => (string)node.Attribute("Name") == key) : original;
                    blueprint.Parts["Render"] = new GamePartBlueprint("Render") { Parameters = new Dictionary<string, string> { ["DisplayName"] = RenderName(visible) } };
                    factory.Blueprints[key] = blueprint;
                    factory.BlueprintList.Add(blueprint);
                }
                builder.worldInfo.tierLocations[1] = new List<Location2D> { Location2D.Get(6, 1) };
                var seen = new HashSet<string>();
                for (int seed = 0; seed < 32; seed++)
                {
                    Seed(seed);
                    builder.mutableMap.SetMutable(Location2D.Get(19, 4), 1);
                    builder.AddGreatMachineArtifact();
                    const string id = "$greatmachineartifact";
                    var note = JournalAPI.GetMapNote(id);
                    Check(note != null && Enumerable.Range(40, 11).Any(z => note.ZoneID == ZoneAt(6, z)),
                        "The original artifact changed its selected terrain or depth.");
                    var placement = game.ZoneManager.GetBuilderCollection(note.ZoneID).Single(step => step.Class == "PlaceRelicBuilder");
                    string blueprint = (string)placement.Parameters["Blueprint"];
                    var expected = factory.Blueprints[blueprint].DisplayName().Strip();
                    Note("great-machine", id, note.ZoneID, "Artifacts", expected, new[] { "artifact" },
                        blueprint, next: Stat.Rnd.Next(), nextDice: Stat.Rand.Next(), seed: seed, nextShuffle: Calc.R.Next());
                    seen.Add(blueprint);
                    JournalAPI.NotesByID.Remove(id);
                    JournalAPI.MapNotes.Remove(note);
                    JournalAPI.GetMapNotesForZone(note.ZoneID).Remove(note);
                    game.ZoneManager.ClearZoneBuilders(note.ZoneID);
                }
                Check(seen.SetEquals(artifacts.Select(node => (string)node.Attribute("Name"))), "The original weighted artifact selection did not sample all four blueprints.");

                worldFixture.Patch(AccessTools.DeclaredMethod(typeof(WorldCreationProgress), nameof(WorldCreationProgress.StepProgress)),
                    prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(SkipConsumedUi))));
                bool HasBuilder(string zone, string kind, string key, object expected)
                    => game.ZoneManager.GetBuilderCollection(zone)?.Any(step => step.Class == kind && Equals(step.Parameters[key], expected)) == true;
                var shieldBearer = CookbookObject("Snapjaw Hero Stopsvaalinn", chinese ? "咬颚兽" : "snapjaw");
                shieldBearer.ID = "fixture-shield-bearer";
                worldSecretObjects.Add(shieldBearer.Blueprint, shieldBearer);
                foreach (int x in new[] { 8, 9 })
                {
                    var canyon = Terrain("TerrainDesertCanyon", x, 2);
                    var travel = canyon.AddPart(new TerrainTravel { ParentObject = canyon }, DoRegistration: false);
                    builder.terrainComponents[Location2D.Get(x, 2)] = travel;
                    builder.mutableMap.AddMutableLocation(Location2D.Get(3 * x + 1, 7), "DesertCanyon");
                }
                Seed(315);
                builder.BuildForts(worldId);
                var shield = JournalAPI.GetMapNote("$stopsvalinn");
                var fort = builder.worldInfo.enemySettlements.Single();
                var fortZones = new[] { ZoneID.Assemble(worldId, 8, 2, 1, 1, 10), ZoneID.Assemble(worldId, 9, 2, 1, 1, 10) };
                Check(shield != null && fortZones.Contains(shield.ZoneID) && fortZones.Contains(fort.targetZone) && shield.ZoneID != fort.targetZone
                    && Guid.TryParse(fort.secretID, out _) && shieldBearer.GetIntProperty("RequireVillagePlacement") == 1
                    && HasBuilder(shield.ZoneID, "AddObjectBuilder", "Object", shieldBearer.ID)
                    && HasBuilder(fort.targetZone, "AddLocationFinder", "SecretID", fort.secretID),
                    "The original fort callbacks lost the place, bearer or linked secret.");
                Note("shield-bearer", "$stopsvalinn", shield.ZoneID, "Artifacts",
                    chinese ? "手持{{R-r-K-y-Y sequence|止煞之盾}}的咬颚兽" + StatusMark : "the snapjaw who wields {{R-r-K-y-Y sequence|Stopsvalinn}}",
                    new[] { "artifact", "tech", "stopsvalinn", "old", "desertcanyon" },
                    next: Stat.Rnd.Next(), nextDice: Stat.Rand.Next(), nextShuffle: Calc.R.Next());
                Note("snapjaw-fort", fort.secretID, fort.targetZone, "Settlements", chinese ? "一座咬颚兽堡垒" : "a snapjaw fort",
                    new[] { "snapjaw", "settlement", "humanoid", "desertcanyon" });

                builder.RiverSystem = new uint[world.Width * 3, world.Height * 3];
                worldFixture.Patch(AccessTools.DeclaredMethod(typeof(JoppaWorldBuilder), nameof(JoppaWorldBuilder.BuildMamonRiver)),
                    postfix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(VerifyFixtureMamonRiver))));
                Seed(321);
                builder.AddMamonVillage();
                var mamon = JournalAPI.GetMapNote("$mamonvillage");
                Check(mamon != null && builder.RiverSystem[81, 62] != 0
                    && game.ZoneManager.GetBuilderCollection(mamon.ZoneID).Any(step => step.Class == "RazedGoatfolkVillage")
                    && HasBuilder(mamon.ZoneID, "AddLocationFinder", "SecretID", "$mamonvillage"),
                    "Mamon's original river and village builders lost their secret linkage.");
                Note("mamon", "$mamonvillage", mamon.ZoneID, "Lairs",
                    chinese ? "{{M|噬魂者马蒙}}的村落巢穴" : "the village lair of {{M|Mamon Souldrinker}}",
                    new[] { "lair", "mammon", "goatfolk", "humanoid" },
                    next: Stat.Rnd.Next(), nextDice: Stat.Rand.Next(), nextShuffle: Calc.R.Next());

                var flowers = Terrain("TerrainFlowerfields", 18, 14);
                flowers.AddPart(new TerrainTravel { ParentObject = flowers }, DoRegistration: false);
                var flowerDescription = flowers.AddPart(new Description { ParentObject = flowers }, DoRegistration: false);
                builder.RoadSystem = new uint[world.Width * 3, world.Height * 3];
                builder.worldInfo.terrainLocations["Flowerfields"] = new List<Location2D> { Location2D.Get(18, 14) };
                for (int y = 35; y <= 51; y++)
                    for (int x = 47; x <= 63; x++)
                        builder.mutableMap.SetMutable(Location2D.Get(x, y), 1);
                Seed(322);
                builder.AddHindrenVillage(worldId);
                string village = ZoneID.Assemble(worldId, 18, 14, 1, 1, 10);
                string tree = game.StringGameState["HollowTreeZoneId"];
                string villageName = chinese ? "贝拉" : "Bey Lah";
                Check(game.StringGameState["BeyLahZoneID"] == village && tree != village && game.StringGameState["ZoneName_" + village] == villageName
                    && builder.worldInfo.villages.Last().name == villageName && builder.RoadSystem[55, 43] != 0
                    && HasBuilder(village, "MapBuilder", "FileName", "BeyLah.rpm") && HasBuilder(tree, "MapBuilder", "FileName", "HollowTree.rpm"),
                    "Bey Lah lost its registered village, original road or Hollow Tree configuration.");
                Note("bey-lah", "$beylah", village, "Settlements", villageName,
                    new[] { "settlement", "hindren", "flowerfields", "nobuy:Hindren" },
                    next: Stat.Rnd.Next(), nextDice: Stat.Rand.Next(), nextShuffle: Calc.R.Next(),
                    reveal: () => flowers.GetPart<BeyLahTerrain>().FireEvent(Event.New("BeyLahReveal")));
                Check(flowers.Render.DisplayName == villageName && !flowerDescription._Short.IsNullOrEmpty(),
                    "The original hidden village marker did not reveal its proper name and description.");
                for (int y = 35; y <= 51; y++)
                    for (int x = 47; x <= 63; x++)
                        builder.mutableMap.SetMutable(Location2D.Get(x, y), 0);

                var reef = Terrain("TerrainPalladiumReef", 46, 10);
                reef.AddPart(new TerrainTravel { ParentObject = reef }, DoRegistration: false);
                var reefDescription = reef.AddPart(new Description { ParentObject = reef }, DoRegistration: false);
                builder.worldInfo.terrainLocations["PalladiumReef"] = new List<Location2D> { Location2D.Get(46, 10) };
                builder.mutableMap.SetMutable(Location2D.Get(139, 31), 1);
                Seed(323);
                builder.AddHydropon(worldId);
                string basin = ZoneID.Assemble(worldId, 46, 10, 1, 1, 10);
                string basinName = chinese ? "水培园" + StatusMark : "Hydropon";
                Check(game.StringGameState["HydroponZoneID"] == basin && game.StringGameState["ZoneName_" + basin] == basinName
                    && builder.worldInfo.villages.Last().name == basinName && HasBuilder(basin, "MapBuilder", "FileName", "Hydropon.rpm")
                    && HasBuilder(basin, "AddLocationFinder", "SecretID", "$hydropon"), "Hydropon's native zone, generated name or builders changed.");
                Note("hydropon", "$hydropon", basin, "Settlements", chinese ? basinName : "the Hydropon",
                    new[] { "settlement", "palladiumreef" }, next: Stat.Rnd.Next(), nextDice: Stat.Rand.Next(), nextShuffle: Calc.R.Next(),
                    reveal: () => reef.GetPart<HydroponTerrain>().FireEvent(Event.New("HydroponReveal")));
                Check(reef.Render.DisplayName == basinName && reefDescription._Short == (chinese ? "这里就是水培园。" + StatusMark : "It's the hydropon."),
                    "Hydropon's original map reveal lost its canonical name or localized description: " + reef.Render.DisplayName + " / " + reefDescription._Short);
                Terrain("TerrainSaltmarsh", 6);
                Terrain("TerrainSaltmarsh", 7);
                Terrain("TerrainDesertCanyon", 8);
                Terrain("TerrainSaltDunes", 0);
                var lake = Terrain("TerrainLakeHinnom", 40);
                var lakeTravel = lake.AddPart(new TerrainTravel { ParentObject = lake }, DoRegistration: false);
                PrepareTile("Saltmarsh", 6);
                builder.worldInfo.terrainLocations["Saltmarsh"].Add(Location2D.Get(7, 1));
                builder.mutableMap.SetMutable(Location2D.Get(22, 4), 1);
                PrepareTile("DesertCanyon", 8);
                PrepareTile("LakeHinnom", 40);
                builder.mutableMap.SetMutable(Location2D.Get(1, 4), 1);
                int beforeEncounters = JournalAPI.MapNotes.Count;
                builder.AddStaticEncounters("OtherWorld");
                Check(JournalAPI.MapNotes.Count == beforeEncounters && placeOutput.Count == 0,
                    "The original static encounters ran on a different world.");
                Seed(838);
                builder.AddStaticEncounters(worldId);
                var corpse = JournalAPI.GetMapNote("$skrefcorpse");
                var merchant = JournalAPI.GetMapNote("$glowpadmerchant");
                var saltmarshZones = new[] { ZoneAt(6, 10), ZoneAt(7, 10) };
                Check(corpse != null && merchant != null && saltmarshZones.Contains(corpse.ZoneID)
                    && saltmarshZones.Contains(merchant.ZoneID) && corpse.ZoneID != merchant.ZoneID,
                    "The static corpse or merchant did not use a distinct saltmarsh location.");
                var lakeZone = ZoneAt(40, 10);
                var lakeEncounter = lakeTravel.Encounters.Single();
                string lakePrompt = chinese ? "你注意到附近有些废墟。要去探查一番吗？" : "You notice some ruins nearby. Would you like to investigate?";
                Check(game.StringGameState["$TrembleEntranceEncounter"] == ZoneAt(8, 10)
                    && game.StringGameState["Recorporealization_ZoneID"] == lakeZone
                    && game.IntGameState["RuinofHouseIsner_xCoordinate"] == 0 && game.IntGameState["RuinofHouseIsner_yCoordinate"] == 1
                    && lakeEncounter.Optional && lakeEncounter.secretID == "$recomingnook" && lakeEncounter.Zone == lakeZone && lakeEncounter.Text == lakePrompt
                    && game.ZoneManager.GetBuilderCollection(lakeZone).Any(step => step.Class == "AddLocationFinder" && Equals(step.Parameters["SecretID"], "$recomingnook")),
                    "Static encounter coordinates, map builder or encounter prompt changed.");
                void Placed(string zone, string blueprint) => Check(game.ZoneManager.GetBuilderCollection(zone)
                    .Any(step => step.Class == "AddBlueprintBuilder" && Equals(step.Parameters["Object"], blueprint)),
                    "The original static encounter placed the wrong blueprint: " + blueprint);
                Placed(corpse.ZoneID, "SkrefCorpse");
                Placed(merchant.ZoneID, "OasisGlowpad");
                Placed(ZoneAt(0, 10), "ChestIsner");
                Note("skref", "$skrefcorpse", corpse.ZoneID, "Oddities", chinese ? "一些被压平的残骸" : "some flattened remains",
                    new[] { "encounter", "special", "oddity" }, next: Stat.Rnd.Next(), nextDice: Stat.Rand.Next(), nextShuffle: Calc.R.Next());
                Note("phyta", "$glowpadmerchant", merchant.ZoneID, "Oddities",
                    chinese ? "一位来自植物联合会的隐居商人" : "a secluded merchant from the Consortium of Phyta",
                    new[] { "encounter", "special", "oddity", "consortium" });
                Note("isner", "$ruinofhouseisner", ZoneAt(0, 10), "Artifacts", chinese ? "伊斯纳家族的废墟" : "the Ruin of House Isner",
                    new[] { "artifact", "special", "tech", "saltmarsh", "saltdunes", "desertcanyons", "flowerfields" });
                Note("gyl", "$recomingnook", lakeZone, "Oddities", chinese ? "吉尔的重临之隅" : "Recoming nook at Gyl",
                    new[] { "oddity", "ruins", "lakehinnom" }, prompt: lakeEncounter.Text);

                var initialized = AccessTools.Field(typeof(BiomeManager), "Initialized");
                var biomes = AccessTools.Field(typeof(BiomeManager), "_Biomes");
                var oldInitialized = initialized.GetValue(null);
                var oldBiomes = biomes.GetValue(null);
                WithWorldBiomeBlueprints(stock, bundle, mod, chinese, () =>
                {
                    var regions = new[] { "Fungal", "Slimy", "Tarry", "Rusty" };
                    var selected = new StringMap<IBiome>();
                    for (int i = 0; i < regions.Length; i++)
                    {
                        string name = regions[i];
                        var definition = BlueprintFactory<BiomeBlueprint>.Get(name);
                        Check(definition.Variants["Weak"].JournalSecret.IsNullOrEmpty()
                            && definition.Variants["Medium"].JournalSecret.IsNullOrEmpty()
                            && !definition.Variants["Strong"].JournalSecret.IsNullOrEmpty(),
                            "Native biome merge changed which intensity may register a secret: " + name);
                        selected[name] = new WorldSecretBiome { Blueprint = definition, StrongZone = ZoneAt(26 + i, 10),
                            WeepColumn = name == "Fungal" ? 49 : -1 };
                    }
                    initialized.SetValue(null, true);
                    biomes.SetValue(null, selected);
                    try
                    {
                        worldSecretBiomeZones = selected.Values.Cast<WorldSecretBiome>().Select(biome => biome.StrongZone).ToHashSet();
                        worldFixture.Patch(AccessTools.DeclaredMethod(typeof(ZoneManager), nameof(ZoneManager.CheckBiomesAllowed), new[] { typeof(string) }),
                            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(FixtureBiomeAllowed))));
                        using var creatureReader = System.Xml.XmlReader.Create(Path.Combine(stock, "ObjectBlueprints", "Creatures.xml"),
                            new System.Xml.XmlReaderSettings { CheckCharacters = false });
                        const string weep = "waterLichen Minor";
                        var originalWeep = XElement.Load(creatureReader).Elements("object").Single(node => (string)node.Attribute("Name") == weep);
                        var shownWeep = chinese ? translated.Elements("object").Single(node => (string)node.Attribute("Name") == weep) : originalWeep;
                        var weepObject = CookbookObject(weep, RenderName(shownWeep));
                        weepObject.GenderName = "neuter";
                        weepObject.ID = "world-secret-weep";
                        weepObject.AddPart(new SecretObject { ParentObject = weepObject, id = "world-secret-weep" }, DoRegistration: false);
                        string liquid = (string)originalWeep.Elements("mutation").Single(node => (string)node.Attribute("Name") == "LiquidFont").Attribute("Liquid");
                        weepObject.AddPart(new XRL.World.Parts.Mutation.LiquidFont { ParentObject = weepObject, Liquid = liquid }, DoRegistration: false);
                        var kindrish = CookbookObject("Kindrish", "Kindrish");
                        kindrish.ID = "world-secret-kindrish";
                        worldSecretObjects.Add(weep, weepObject);
                        worldSecretObjects.Add("Kindrish", kindrish);
                        for (int x = 8; x < 40; x++)
                            builder.mutableMap.SetMutable(Location2D.Get(3 * x + 1, 4), 1);
                        builder.worldInfo.tierLocations[4] = new List<Location2D> { Location2D.Get(41, 1) };
                        builder.worldInfo.tierLocations[1] = new List<Location2D> { Location2D.Get(42, 1) };
                        builder.mutableMap.SetMutable(Location2D.Get(124, 4), 1);
                        builder.mutableMap.SetMutable(Location2D.Get(127, 4), 1);
                        Seed(347);
                        JournalAPI.SuspendSorting();
                        builder.BuildSecrets(worldId);
                        var caravans = JournalAPI.MapNotes.Where(note => note.ID.StartsWith("DromadMerchant_", StringComparison.Ordinal)).ToArray();
                        Check(caravans.Length == 32 && caravans.Select(note => note.ZoneID).Distinct().Count() == 32,
                            "Native secret generation did not register the original 32 caravan placements.");
                        foreach (var caravan in caravans.OrderBy(note => note.ID, StringComparer.Ordinal))
                        {
                            Placed(caravan.ZoneID, "DromadTrader1");
                            Note("caravan", caravan.ID, caravan.ZoneID, "Merchants", chinese ? "一支{{w|卓玛德}}商队" : "a {{w|dromad}} caravan",
                                new[] { "dromad", "merchant" }, seed: Array.IndexOf(caravans, caravan));
                        }
                        var bracelet = JournalAPI.GetMapNote("~kindrish");
                        Check(bracelet != null && Enumerable.Range(10, 10).Any(z => bracelet.ZoneID == ZoneAt(41, z))
                            && game.ZoneManager.GetBuilderCollection(bracelet.ZoneID).Any(step => step.Class == "PlaceRelicBuilder"
                                && Equals(step.Parameters["Relic"], kindrish.ID)), "Native Kindrish placement lost its selected zone or cached object.");
                        Note("kindrish", "~kindrish", bracelet.ZoneID, "Artifacts",
                            chinese ? "金德里什，鹿人的祖传手镯" : "Kindrish, the ancestral bracelet of the hindren", new[] { "artifact", "kindrish" });
                        for (int i = 0; i < regions.Length; i++)
                        {
                            string name = regions[i], zone = ZoneAt(26 + i, 10), id = "Biome_" + zone;
                            Check(game.ZoneManager.GetBuilderCollection(zone).Any(step => step.Class == "AddLocationFinder"
                                && Equals(step.Parameters["SecretID"], id)), "Native biome secret lost its location finder: " + name);
                            Note("biome-" + name, id, zone, "Natural Features", selected[name].Blueprint.Variants["Strong"].JournalSecret,
                                new[] { "biome", name.ToLowerInvariant() });
                        }
                        Check(JournalAPI.MapNotes.Count(note => note.ID.StartsWith("Biome_", StringComparison.Ordinal)) == regions.Length,
                            "The native generator registered a biome outside the four qualifying coordinates.");
                        const string reviewedWeepScope = "QudNativeReview Item Name " + weep;
                        string weepTitle = chinese ? "渗{{B|水}}地衣" : "a {{B|water}} weep";
                        if (chinese)
                            Check(ScopedStringLoadPatch.TryGet(reviewedWeepScope, RenderName(shownWeep), out string depicted)
                                && depicted == weepTitle, "The published name of the surface weep no longer matches its original colored label.");
                        Note("weep", weepObject.ID, ZoneAt(16, 10), "Natural Features", weepTitle, new[] { "weep", "surface", liquid },
                            blueprint: weep, next: Stat.Rnd.Next(), nextDice: Stat.Rand.Next(), nextShuffle: Calc.R.Next());
                        usedIds.Add("$greatmachineartifact");
                    }
                    finally
                    {
                        initialized.SetValue(null, oldInitialized);
                        biomes.SetValue(null, oldBiomes);
                        worldSecretBiomeZones = null;
                        worldSecretObjects = null;
                    }
                });
            }
            finally
            {
                worldFixture.UnpatchAll(worldFixture.Id);
                worldSecretObjects = null;
                factionTable.SetValue(null, oldFactions);
                foreach (string id in usedIds)
                    JournalAPI.NotesByID.Remove(id);
                JournalAPI.MapNotes = oldNotes;
                JournalAPI.sorting = oldSorting;
                indexedMaps.SetValue(null, oldIndex);
                factoryField.SetValue(null, oldFactory);
                populationField.SetValue(null, oldPopulation);
                game.ZoneManager = oldManager;
                game.StringGameState = oldStringState;
                game.IntGameState = oldIntState;
                game.BooleanGameState = oldBooleanState;
                Options.ShowOverlandEncounters = oldEncounterSymbols;
                Stat.Rnd = oldRandom;
                Stat.Rand = oldDice;
                Calc.R = oldShuffle;
                Gender.Genders = oldGenders;
                Gender.DefaultNeuter = oldNeuter;
                placeOutput.Clear();
                placeOutput.AddRange(oldOutput);
            }
        }, mod);
        Console.WriteLine("World builder secrets: original lairs, forts, villages, static encounters, Great Machine draws, caravans, biomes, bracelet and weep.");
    }

    private static GameObject merchantLairOwner;

    private static bool FixtureMerchantLairOwner(string TerrainBlueprint, int ZoneTier, ref GameObject __result)
    {
        Check(TerrainBlueprint == "TerrainSaltmarsh" && ZoneTier == 1 && merchantLairOwner != null,
            "The original lair asked for an owner on the wrong terrain or tier.");
        __result = merchantLairOwner;
        return false;
    }

    private static void VerifyMerchantLairSecrets(bool chinese, string catalog, string stock, XRLGame game, FieldInfo displayCache, string directory)
    {
        string bundle = Path.GetDirectoryName(catalog);
        var cases = new[] { ("AppleMerchant", "BaseMerchant"), ("Scribe", "Scribe"), ("Chef", "Chef"),
            ("IchorMerchant", "IchorMerchant"), ("Gutsmonger", "Gutsmonger") };
        var keys = cases.Select(row => row.Item1).Append("BaseMerchant").Append("TerrainSaltmarsh").ToHashSet();
        var baked = LoadConfiguredNotices(chinese, stock, Path.Combine(bundle, "QudZhBase.Objects.xml"), keys);
        var mod = Blank<ModInfo>();
        mod.ID = ScopedStringLoadPatch.ModId;
        WithProbeStringLayer(chinese, () => new[] { Path.Combine(bundle, "QudZhBase.Strings.zh.xml") }, () =>
        {
            const string worldId = "JoppaWorld";
            var world = new Zone(8, 4) { ZoneID = worldId };
            var builder = new JoppaWorldBuilder { WorldZone = world, worldInfo = new WorldInfo() };
            var manager = new ZoneManager(game);
            manager.CachedZones[worldId] = world;
            var factoryField = AccessTools.Field(typeof(GameObjectFactory), "_Factory");
            var indexed = AccessTools.Field(typeof(JournalAPI), "_mapNotesByZone");
            var saved = (game.ZoneManager, game.StringGameState, game.BooleanGameState, JournalAPI.MapNotes, JournalAPI.sorting,
                indexed.GetValue(null), factoryField.GetValue(null), Gender.Genders, Gender.DefaultNeuter, Stat.Rnd, Stat.Rand);
            var savedOutput = placeOutput.ToArray();
            var fixture = new Harmony("hallelujahjeff.qud.zh.merchant-lair.fixture");
            var registered = new List<string>();
            try
            {
                game.ZoneManager = manager;
                game.StringGameState = new Dictionary<string, string>(saved.StringGameState);
                game.BooleanGameState = new Dictionary<string, bool>(saved.BooleanGameState);
                JournalAPI.MapNotes = new List<JournalMapNote>();
                JournalAPI.SuspendSorting();
                indexed.SetValue(null, new Dictionary<string, List<JournalMapNote>>());
                Gender.Genders = new StringMap<Gender> { ["neuter"] = Gender.DefaultNeuter = new Gender("neuter") };
                placeOutput.Clear();
                var factory = new GameObjectFactory();
                factoryField.SetValue(null, factory);
                foreach (var data in baked.Values)
                    factory.Blueprints[data.Name] = new GameObjectBlueprint { Name = data.Name, Inherits = data.Inherits,
                        Tags = data.NamedNodes("tag").ToDictionary(row => row.Key, row => row.Value.GetAttribute("Value") ?? "") };
                var terrain = factory.Blueprints["TerrainSaltmarsh"];
                fixture.Patch(AccessTools.DeclaredMethod(typeof(JoppaWorldBuilder), nameof(JoppaWorldBuilder.GenerateLairOwner)),
                    prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(FixtureMerchantLairOwner))));
                using var records = new StreamWriter(Path.Combine(directory, "harmony-merchant-lairs-" + (chinese ? "zh" : "en") + ".jsonl"));
                foreach (var (id, source) in cases.Append(("AppleMerchant", "ordinary-fallback")))
                {
                    int x = registered.Count + 1;
                    var cell = world.GetCell(x, 1);
                    var land = CookbookObject(terrain.Name, "salt marsh");
                    land.SetBlueprint(terrain);
                    land.Physics = new Physics { ParentObject = land, _CurrentCell = cell };
                    cell.Objects.Add(land);
                    var travel = land.AddPart(new TerrainTravel { ParentObject = land }, DoRegistration: false);
                    var owner = CookbookObject(id, chinese ? "{{Y|星果农}}" : "{{Y|Starapple Farmer}}");
                    var definition = factory.Blueprints[id];
                    bool fallback = source == "ordinary-fallback";
                    if (fallback)
                        definition.Tags.Remove("LairName");
                    owner.SetBlueprint(definition);
                    owner.GenderName = "neuter";
                    owner.ID = "lair-owner-" + source;
                    owner.SetIntProperty("ProperNoun", 1);
                    owner.Statistics["Level"] = new Statistic(new StatisticBlueprint { Name = "Level", Minimum = 1, Maximum = 50 }) { Owner = owner, _Value = 18 };
                    string noun = definition.GetTag("LairName", chinese ? "巢穴" : "lair");
                    if (id == "AppleMerchant" && !fallback)
                        Check(definition.Inherits == "BaseMerchant" && noun == factory.Blueprints["BaseMerchant"].GetTag("LairName"),
                            "The native XML inheritance did not give the apple merchant its workshop term.");
                    string name = owner.GetReferenceDisplayName(int.MaxValue, null, "LairName");
                    string title = chinese ? name + "的" + noun : "the " + noun + " of " + name;
                    merchantLairOwner = owner;
                    int seed = 597 + x;
                    Stat.Rnd = new Random(seed);
                    Stat.Rand = new Random(seed + 91);
                    var at = Location2D.Get(3 * x + 1, 4);
                    Check(builder.AddLairAt(at, x), "The original lair builder rejected " + source);
                    var location = builder.worldInfo.lairs.Last();
                    var note = JournalAPI.GetMapNote(location.secretID);
                    registered.Add(location.secretID);
                    string zone = ZoneID.Assemble(worldId, x, 1, 1, 1, 10);
                    string deepest = ZoneID.Assemble(worldId, x, 1, 1, 1, 11);
                    var encounter = travel.Encounters.Single();
                    Check(note != null && Guid.TryParse(note.ID, out _) && note.ZoneID == zone && note.Text == title
                        && note.Category == "Merchants" && !note.Revealed && placeOutput.Count == 0
                        && JournalAPI.GetMapNotesForZone(zone).Contains(note) && location.name == title && location.ownerID == owner.ID
                        && location.targetZone == deepest && location.zoneLocation == at && owner.GetStringProperty("nosecret") == note.ID
                        && encounter.Zone == zone && encounter.secretID == note.ID && encounter.Optional && encounter.Text == definition.GetTag("LairPulldownMessage"),
                        "The original lair changed its name, location, depth, owner, journal or encounter: " + source + " / " + note?.Text + " expected " + title);
                    var parts = manager.GetBuilderCollection(deepest);
                    Check(parts.Any(step => step.Class == "AddObjectBuilder" && Equals(step.Parameters["Object"], owner.ID))
                        && parts.Any(step => step.Class == "AddLocationFinder" && Equals(step.Parameters["SecretID"], note.ID)
                            && Equals(step.Parameters["Value"], 1350)), "The lair did not keep the original owner and finder builders: " + source);
                    displayCache.SetValue(note, note.Text);
                    Check(note.GetDisplayText() == title, "The original journal changed the actual lair title: " + source);
                    note.Reveal("merchant lair fixture");
                    note.Reveal("repeat");
                    string log = placeOutput.Single().Text;
                    Check(note.Revealed && log.Contains(title) && note.LearnedFrom == "merchant lair fixture",
                        "The original lair discovery left out the configured title or repeated its output: " + source);
                    records.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { id, source, zone, deepest, noun, title, name,
                        log, prompt = encounter.Text, category = note.Category, attributes = note.Attributes.ToArray(),
                        next = Stat.Rnd.Next(), nextDice = Stat.Rand.Next() }));
                    placeOutput.Clear();
                }
            }
            finally
            {
                fixture.UnpatchAll(fixture.Id);
                merchantLairOwner = null;
                foreach (string id in registered)
                    JournalAPI.NotesByID.Remove(id);
                (game.ZoneManager, game.StringGameState, game.BooleanGameState, JournalAPI.MapNotes, JournalAPI.sorting, _, _,
                    Gender.Genders, Gender.DefaultNeuter, Stat.Rnd, Stat.Rand) = saved;
                indexed.SetValue(null, saved.Item6);
                factoryField.SetValue(null, saved.Item7);
                placeOutput.Clear();
                placeOutput.AddRange(savedOutput);
            }
        }, mod);
        Console.WriteLine("Merchant lairs: original builder used five native merged tags and the ordinary fallback, preserving notes, encounters and placement.");
    }

    private static int VerifyTerrainNames(NameStyle baseStyle, string source, string display, bool chinese, string catalogPath, string gameData)
    {
        const string prefix = "HallelujahJeff.QudZh.Places:Terrain:";
        var templates = XElement.Load(catalogPath).Elements("string")
            .Where(row => ((string)row.Attribute("ID")).StartsWith(prefix, StringComparison.Ordinal))
            .ToDictionary(row => ((string)row.Attribute("ID")).Substring(prefix.Length), row => (string)row.Attribute("Value"));
        if (templates.Count == 0)
            return 0;
        var table = AccessTools.Field(typeof(NameStyles), "_NameStyleTable");
        var defaults = AccessTools.Field(typeof(NameStyles), "_DefaultTemplateVars");
        object oldTable = table.GetValue(null);
        object oldDefaults = defaults.GetValue(null);
        table.SetValue(null, new Dictionary<string, NameStyle> { [baseStyle.Name] = baseStyle });
        defaults.SetValue(null, new Dictionary<string, List<NameValue>>());
        int checkedCount = 0;
        try
        {
            var originals = XElement.Load(Path.Combine(gameData, "Naming.xml")).Descendants("namestyle")
                .Where(style => (string)style.Attribute("Base") == baseStyle.Name);
            foreach (var original in originals)
            {
                string style = (string)original.Attribute("Name");
                string rawFormat = (string)original.Element("templates").Element("template").Attribute("Name");
                string key = style.Length + ":" + style + rawFormat.Substring(0, rawFormat.Length - "=name=".Length);
                if (!templates.TryGetValue(key, out string localized))
                    continue;
                var derived = new NameStyle { Name = style, Base = baseStyle.Name,
                    Templates = new List<NameTemplate> { new NameTemplate { Name = rawFormat } } };
                string raw = derived.Generate();
                Check(raw == rawFormat.Replace("=name=", source), "Original terrain name changed for " + style);
                bool mapped = The.Game.StringGameState.TryGetValue("QudL10n.RightPanel.PresentedPlace." + raw, out string presented);
                Check(chinese ? mapped && presented == localized.Replace("=name=", display) : !mapped,
                    "Wrong terrain presentation for " + style + ": " + presented);
                checkedCount++;
            }
        }
        finally
        {
            defaults.SetValue(null, oldDefaults);
            table.SetValue(null, oldTable);
        }
        Check(checkedCount == templates.Count && checkedCount == 17, "Some terrain templates have no exact stock equivalent.");
        return checkedCount;
    }

    private static bool CaptionFixtureBiome(string Input, ref string __result)
    {
        __result = Strings._T("Translator Base - Mutate Zone Name, Biome nouns", "=base= and =noun=")
            .SetArgument("base", Input).SetArgument("noun", QuestText.IsChinese ? "真菌丛" : "fungus patch").ToString();
        return false;
    }

    private static void VerifyZoneCaptions(string source, string display, bool chinese, string catalogPath)
    {
        var patch = Assembly.GetExecutingAssembly().GetType("HallelujahJeff.QudZhWorkshopProbe.ZoneCaptionPatch");
        var modern = AccessTools.Method(typeof(PlayerStatusBar), "BeginEndTurn");
        var classic = AccessTools.Method(typeof(Sidebar), nameof(Sidebar.Render));
        MethodInfo modernCaption = patch.GetMethod("StatusCaption", PrivateStatic);
        MethodInfo classicCaption = patch.GetMethod("SidebarCaption", PrivateStatic);
        Check(PatchProcessor.GetCurrentInstructions(modern).Count(instruction => instruction.Calls(modernCaption)) == 2,
            "Missing stock modern HUD location bindings.");
        Check(PatchProcessor.GetCurrentInstructions(classic).Count(instruction => instruction.Calls(classicCaption)) == 1,
            "Missing stock classic HUD location binding.");

        var zone = (Zone)FormatterServices.GetUninitializedObject(typeof(Zone));
        GC.SuppressFinalize(zone);
        const string id = "JoppaWorld.0.0.1.1.10";
        const string nameKey = "ZoneName_" + id, playerKey = "ZoneNamedByPlayer_" + id;
        AccessTools.Field(typeof(Zone), "_ZoneID").SetValue(zone, id);
        var cache = AccessTools.Field(typeof(Zone), "_DisplayName");
        foreach (string raw in new[] { source, "{{Y|" + source + "}}", "prefix" + source, "Bethesda Susa" })
        {
            cache.SetValue(zone, raw);
            string expected = raw.StartsWith("prefix", StringComparison.Ordinal) ? raw : raw.Replace(source, display);
            if (chinese && raw == "Bethesda Susa")
                expected = "拜塞斯达·苏萨";
            Check((string)modernCaption.Invoke(null, new object[] { zone }) == expected && zone.DisplayName == raw,
                "HUD location changed the expected display, markup, or original name: " + raw);
        }
        var factory = Blank<WorldFactory>();
        factory.ZoneIDToDisplay = new Dictionary<string, string> { [id] = "Red Rock" };
        Check((string)classicCaption.Invoke(null, new object[] { factory, id }) == (chinese ? "红岩" : "Red Rock")
            && factory.ZoneIDToDisplay[id] == "Red Rock", "The classic sidebar did not project the stock location name.");
        var game = The.Game;
        game.BooleanGameState[playerKey] = true;
        Check((string)modernCaption.Invoke(null, new object[] { zone }) == "Bethesda Susa"
            && (string)classicCaption.Invoke(null, new object[] { factory, id }) == "Red Rock",
            "HUD translated a player-named location.");

        var fixture = new Harmony("qud.zh.biome-caption-fixture");
        var saved = (game.ZoneManager, visitDepth, visitBlueprint);
        var mod = Blank<ModInfo>();
        mod.ID = ScopedStringLoadPatch.ModId;
        string baseStrings = Path.Combine(Path.GetDirectoryName(catalogPath), "QudZhBase.Strings.zh.xml");
        try
        {
            fixture.Patch(AccessTools.DeclaredMethod(typeof(ZoneManager), nameof(ZoneManager.GetZoneBlueprint),
                new[] { typeof(string), typeof(int).MakeByRefType() }),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(LoadVisitBlueprint)));
            fixture.Patch(AccessTools.DeclaredMethod(typeof(BiomeManager), nameof(BiomeManager.MutateZoneName)),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(CaptionFixtureBiome)));
            visitDepth = 10;
            visitBlueprint = new ZoneBlueprint(null) { HasBiomes = true, IncludeStratumInZoneDisplay = true };
            game.ZoneManager = new ZoneManager(game);
            WithProbeStringLayer(chinese, () => new[] { baseStrings }, () =>
            {
                foreach (var (raw, translated) in new[]
                {
                    (source, display),
                    (source + "（羊民村落）", display + "（羊民村落）"),
                    (source + ", goatfolk haunt", display + "（羊民出没地）"),
                    ("Untranslated place fixture", "Untranslated place fixture"),
                })
                {
                    game.StringGameState[nameKey] = raw;
                    game.BooleanGameState[playerKey] = false;
                    string original = game.ZoneManager.GetZoneDisplayName(id, false, false, true, true);
                    string originalPrefix = raw + (chinese ? "与真菌丛" : " and fungus patch");
                    Check(original.StartsWith(originalPrefix, StringComparison.Ordinal) && original.Length > originalPrefix.Length,
                        "The original HUD fixture lost its biome template or stratum: " + original);
                    cache.SetValue(zone, original);
                    factory.ZoneIDToDisplay[id] = original;
                    foreach (bool authored in new[] { false, true })
                    {
                        game.BooleanGameState[playerKey] = authored;
                        string expected = (chinese && !authored ? translated : raw) + original.Substring(raw.Length);
                        string entry = ZoneEntryNamePatch.NamedDisplay(game.ZoneManager, id, false, false, true, true);
                        string hud = (string)modernCaption.Invoke(null, new object[] { zone });
                        string classicHud = (string)classicCaption.Invoke(null, new object[] { factory, id });
                        Check(hud == expected && classicHud == expected && entry == expected,
                            "HUD and entry disagreed about the original biome composition: " + hud + " / " + expected);
                        Check(zone.DisplayName == original && factory.ZoneIDToDisplay[id] == original && game.StringGameState[nameKey] == raw,
                            "HUD localization rewrote the original cached caption or saved name.");
                    }
                }
            }, mod, standaloneOnly: true);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            (game.ZoneManager, visitDepth, visitBlueprint) = saved;
            game.StringGameState.Remove(nameKey);
            game.BooleanGameState.Remove(playerKey);
        }
        Console.WriteLine("HUD location captions: generated settlements, attached biome text, strata, both interfaces and custom names.");
    }

    private static void VerifyNamedZoneAndTerrainNotes(bool chinese, string source, string display)
    {
        var fixture = new Harmony("qud.zh.named-zone-fixture");
        var game = The.Game;
        var previous = (game.ZoneManager, visitDepth, visitBlueprint);
        const string id = "JoppaWorld.0.0.1.1.8";
        string nameKey = "ZoneName_" + id, contextKey = "ZoneNameContext_" + id;
        string playerKey = "ZoneNamedByPlayer_" + id;
        const string originalContext = "Bethesda Susa";
        var zone = new Zone(2, 2) { ZoneID = id };
        var originalName = AccessTools.DeclaredField(typeof(Zone), "_DisplayName");
        originalName.SetValue(zone, source);
        try
        {
            fixture.Patch(AccessTools.DeclaredMethod(typeof(ZoneManager), nameof(ZoneManager.GetZoneBlueprint),
                new[] { typeof(string), typeof(int).MakeByRefType() }),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(LoadVisitBlueprint)));
            visitDepth = 8;
            visitBlueprint = new ZoneBlueprint(null) { HasBiomes = false, IncludeContextInZoneDisplay = true, IncludeStratumInZoneDisplay = true };
            game.ZoneManager = new ZoneManager(game);
            foreach (bool authored in new[] { false, true })
            foreach (bool stratum in new[] { false, true })
            foreach (var (indefinite, definite) in new[] { (false, false), (true, false), (false, true) })
            {
                game.BooleanGameState[playerKey] = authored;
                game.StringGameState[nameKey] = authored ? "Bethesda Susa" : display;
                game.StringGameState[contextKey] = chinese ? "拜塞斯达·苏萨" : originalContext;
                string expected = game.ZoneManager.GetZoneDisplayName(id, indefinite, definite, stratum, Mutate: false);
                game.StringGameState[nameKey] = authored ? "Bethesda Susa" : source;
                game.StringGameState[contextKey] = originalContext;
                string shown = zone.GetDisplayName(indefinite, definite, stratum, Mutate: false);
                Check(shown == expected && zone.DisplayName == source && game.StringGameState[contextKey] == originalContext
                    && game.StringGameState[nameKey] == (authored ? "Bethesda Susa" : source),
                    "A direct zone description changed the native articles, depth, context, original name or cache: " + shown + " / " + expected);
            }

            var terrain = CookbookObject("Terrain note fixture", "terrain");
            terrain.Physics = new Physics { ParentObject = terrain, _CurrentCell = zone.GetCell(0, 0) };
            var generated = new JournalMapNote { Category = "Historic Sites", Text = source, WorldID = zone.GetZoneWorld() };
            var named = new JournalMapNote { Category = "Named Locations", Text = "Bethesda Susa", WorldID = zone.GetZoneWorld() };
            var differentWorld = new JournalMapNote { Category = "Historic Sites", Text = "Other world fixture", WorldID = "ThinWorld" };
            var notes = new TerrainNotes { ParentObject = terrain, notes = new List<JournalMapNote> { generated, named, differentWorld } };
            string Inspect()
            {
                var description = new GetShortDescriptionEvent { Object = terrain };
                notes.HandleEvent(description);
                return ColorUtility.StripFormatting(description.Postfix.ToString()).Replace("\r\n", "\n");
            }
            string first = Inspect();
            string expectedNotes = (chinese ? "备注：" : "Notes:") + "\n" + display + "\nBethesda Susa";
            Check(first.Contains(expectedNotes) && !first.Contains(differentWorld.Text) && generated.Text == source
                && Inspect() == first, "Terrain notes lost their native header, world filter, order, cache or authored name: " + first);
            if (chinese)
            {
                try
                {
                    Options.Bag.SetValue("Language", "en", false);
                    Check(Inspect().Contains("\n" + source + "\nBethesda Susa"), "The terrain cache reused a Chinese name after changing language.");
                }
                finally { Options.Bag.SetValue("Language", "zh", false); }
                Check(Inspect() == first, "Terrain notes did not rebuild after switching back to Chinese.");
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            (game.ZoneManager, visitDepth, visitBlueprint) = previous;
            game.StringGameState.Remove(nameKey);
            game.StringGameState.Remove(contextKey);
            game.BooleanGameState.Remove(playerKey);
        }
        Console.WriteLine("Zone names and terrain notes: original articles, stratum, custom names, ordered notes and language changes.");
    }

    private static void VerifyCryptWallDescriptions(bool chinese, string catalog)
    {
        const string scope = "QudL10n.WorldExploration.CryptWall";
        var resources = XElement.Load(catalog).Elements("string").Where(node => (string)node.Attribute("Context") == scope)
            .ToDictionary(node => (string)node.Attribute("ID"), node => (string)node.Attribute("Value"));
        const string native = "Crypt of Warriors - wall description ";
        var builder = PatchProcessor.GetOriginalInstructions(AccessTools.DeclaredMethod(typeof(CryptOfWarriors), nameof(CryptOfWarriors.BuildZone)));
        var cases = builder.Select((op, i) => (op, i)).Where(item => item.op.operand is string key && key.StartsWith(native, StringComparison.Ordinal))
            .Select(item => ((string)item.op.operand, (string)builder[item.i + 1].operand)).ToArray();
        Check(cases.Length == 4 && resources.Count == 8, "Four original crypt wall variants and their native Chinese aliases are required.");
        const string body = "Whole worlds are threaded in three-dimensional filigree, simulacra of the motley lives of ash-dreaming Eaters. Palm leaves lift pyramids into the star-ribboned sky, and the water of life pours over the lip of an oinochoe.";
        var wall = CookbookObject("CryptWall Period 1", "ornately filigreed marble");
        wall.GetBlueprint().Tags = new Dictionary<string, string> { ["Wall"] = "" };
        wall.Physics = new Physics { ParentObject = wall, Takeable = false };
        var description = wall.AddPart(new Description { ParentObject = wall }, DoRegistration: false);
        string prefix = ClassicInterfaceText.Compact("QudL10n.ItemEquipment.GeneratedName.WallSnapshot.Description.CryptWall Period 1", body);
        foreach (var (context, source) in cases)
        foreach (string suffix in new[] { source, Strings._S(context, source) }.Distinct())
        {
            string stored = body + " " + suffix;
            description._Short = stored;
            string expected = chinese ? resources[source].Replace("=wall=", prefix) : stored;
            string shown = description.GetShortDescription(AsIfKnown: true, NoConfusion: true);
            Check(shown == expected && description._Short == stored,
                "The original wall inspection lost its base description, artwork or persistent text: " + context + " / " + shown + " / " + expected);
        }
        Console.WriteLine("Crypt wall: four original engravings after native assembly of both stock and Workshop text.");
    }

    private static string travelEncounterPrompt;

    private static bool DeclineTravelEncounter(string Message, ref DialogResult __result)
    {
        travelEncounterPrompt = Message;
        __result = DialogResult.No;
        return false;
    }

    private static bool GuaranteedTravelEncounter(ref int __result)
    {
        __result = 900;
        return false;
    }

    private static void VerifyTravelEncounterPrompts(bool chinese, string catalog)
    {
        var resources = XElement.Load(catalog).Elements("string").Where(node => (string)node.Attribute("Context") == TravelEncounterDisplayPatch.Scope)
            .ToDictionary(node => (string)node.Attribute("ID"), node => (string)node.Attribute("Value"));
        Check(resources.Count == 13, "A reviewed optional encounter prompt is missing.");
        var previousPlayer = The.Game.Player._Body;
        var player = CookbookObject("Travel encounter player", "traveler");
        player.GetBlueprint().Tags = new Dictionary<string, string>();
        var terrain = CookbookObject("Travel encounter terrain", "terrain");
        terrain.GetBlueprint().Tags = new Dictionary<string, string>();
        var travel = new TerrainTravel { ParentObject = terrain, Encounters = new List<EncounterEntry>() };
        var fixture = new Harmony("qud.zh.travel-encounter-fixture");
        void Hook(MethodBase target, string prefix) => fixture.Patch(target,
            prefix: new HarmonyMethod(typeof(QuestPreviewProbe), prefix) { priority = Priority.First });
        try
        {
            The.Game.Player._Body = player;
            Hook(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowYesNo)), nameof(DeclineTravelEncounter));
            Hook(AccessTools.DeclaredMethod(typeof(EncounterChanceEvent), nameof(EncounterChanceEvent.GetFor)), nameof(GuaranteedTravelEncounter));
            Hook(AccessTools.DeclaredMethod(typeof(SoundManager), nameof(SoundManager.PlayUISound)), nameof(SkipConsumedUi));
            var stored = resources.Keys.Append("Custom encounter: do you want to go?").Select(
                raw => new EncounterEntry(raw, "JoppaWorld.0.0.1.1.10", null, "", true)).ToArray();
            var cache = new FastSerialization.Cache(32);
            using var writer = new SerializationWriter(cache);
            writer.Start(XRLGame.SaveVersion);
            foreach (var entry in stored)
                entry.Write(writer);
            writer.FinalizeWrite();
            cache.MemoryStream.Position = 0;
            using var reader = new SerializationReader(cache);
            reader.Start();
            foreach (var original in stored)
            {
                var restored = new EncounterEntry();
                restored.Read(reader);
                foreach (var entry in new[] { original, restored })
                {
                    travel.Encounters.Clear();
                    travel.Encounters.Add(entry);
                    travelEncounterPrompt = null;
                    travel.HandleEvent(new ObjectEnteredCellEvent { Object = player });
                    string expected = chinese && resources.TryGetValue(original.Text, out var text) ? text : original.Text;
                    Check(travelEncounterPrompt == expected && ReferenceEquals(travel.Encounters.Single(), entry)
                        && entry.Text == original.Text && entry.Zone == original.Zone && entry.secretID == original.secretID && entry.Optional && entry.Enabled,
                        "An original encounter altered its stored prompt, state, or decline result: " + travelEncounterPrompt);
                }
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            The.Game.Player._Body = previousPlayer;
            travelEncounterPrompt = null;
        }
        Console.WriteLine("Travel encounters: thirteen stock prompts and one authored fallback after original construction and serialization.");
    }

    private static void VerifyRegionalCreatures(bool chinese, string catalog, string stock, JObject spice)
    {
        const string scope = "QudL10n.WorldExploration.RegionalCreature.";
        var rows = XElement.Load(catalog).Elements("string").Where(node => ((string)node.Attribute("Context") ?? "").StartsWith(scope, StringComparison.Ordinal))
            .ToDictionary(node => (((string)node.Attribute("Context"))[scope.Length..], (string)node.Attribute("ID")), node => (string)node.Attribute("Value"));
        Check(rows.Keys.Count(key => key.Item1.StartsWith("Name.", StringComparison.Ordinal)) == 2004, "Missing regional creature labels.");
        var stockObjects = XElement.Load(Path.Combine(stock, "ObjectBlueprints", "HiddenObjects.xml"));
        var samples = new[] { "Antelopes", "Baboons", "Baetyls", "Worms" }.Select(type => "Chiliad Creature " + type).ToArray();
        var regions = ((JObject)spice["history"]["regions"]["terrain"]).Properties().Where(region => region.Value["creatureAlteredLocale"] is JArray array && array.Count > 0).ToArray();
        Check(regions.Length >= 3, "The original regional vocabulary was not loaded.");
        var previous = (XRLCore.Core, ZoneManager.ZoneGenerationContext, Gender.Genders);
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.Player = new GamePlayer();
        core.Game.ZoneManager = new ZoneManager(core.Game);
        core.Game.IntGameState = new Dictionary<string, int> { ["WorldSeed"] = 20219 };
        core.Game.StringGameState = new Dictionary<string, string>();
        core.Game.BooleanGameState = new Dictionary<string, bool>();
        XRLCore.Core = core;
        Gender.Genders = new StringMap<Gender> { ["neuter"] = new Gender("neuter", _Subjective: "it", _Objective: "it", _PossessiveAdjective: "its") };
        var zone = new Zone(2, 2) { ZoneID = "JoppaWorld.0.0.1.1.10" };
        ZoneManager.ZoneGenerationContext = zone;
        try
        {
            foreach (var region in regions)
            foreach (string blueprint in samples)
            {
                zone.SetZoneProperty("Region", region.Name);
                var data = stockObjects.Elements("object").Single(row => (string)row.Attribute("Name") == blueprint);
                XElement Part(string name) => data.Elements("part").Single(row => (string)row.Attribute("Name") == name);
                string nameTemplate = (string)Part("Render").Attribute("DisplayName");
                string seed = (string)Part("Description").Attribute("Short");
                var creature = CookbookObject(blueprint, nameTemplate);
                creature.GenderName = "neuter";
                creature.PronounSetName = "";
                creature.GetBlueprint().Tags = new Dictionary<string, string>();
                string[] features = rows.Keys.Where(key => key.Item1 == "Feature." + blueprint).Select(key => key.Item2).ToArray();
                creature.GetBlueprint().xTags = new Dictionary<string, Dictionary<string, string>> {
                    ["TextFragments"] = new Dictionary<string, string> { ["PoeticFeatures"] = string.Join(",", features) },
                };
                var description = creature.AddPart(new Description { ParentObject = creature, _Short = seed }, DoRegistration: false);
                var random = Stat.GetSeededRandomGenerator(blueprint);
                string Pick(string field)
                {
                    var pool = (JArray)region.Value[field];
                    return (string)pool[random.Next(pool.Count)];
                }
                string adjective = Pick("creatureRegionAdjective"), noun = Pick("creatureRegionNoun");
                string locale = Pick("creatureAlteredLocale"), cast = Pick("creatureAlteredCast");
                string color = "&" + Pick("baseColor");
                string rawName = nameTemplate.Replace("=creatureRegionAdjective=", adjective).Replace("=creatureRegionNoun=", noun);
                new CreatureRegionSpice().Apply(creature, null);
                string stored = description._Short;
                string shown = description.GetShortDescription(AsIfKnown: true, NoConfusion: true);
                string name = creature.GetDisplayName(AsIfKnown: true);
                string Translate(string part, string raw) => NativeParameterReplacers.StripRoundMarks(rows[(part, raw)]);
                Check(creature.Render.DisplayName == rawName && creature.Render.ColorString == color && description._Short == stored,
                    "Regional presentation altered native name selection, appearance or data: " + blueprint);
                Check(chinese ? ColorUtility.StripFormatting(name) == Translate("Name." + blueprint, rawName)
                    && shown.Contains(Translate("Locale", locale)) && shown.Contains(Translate("Cast", cast))
                    && features.All(feature => shown.Contains(Translate("Feature." + blueprint, feature))) && shown.EndsWith(StatusMark)
                    : ColorUtility.StripFormatting(name) == rawName && shown == stored && !creature.HasProperty("QudZh.RegionalCreature.Display"),
                    "Regional name or description did not reach the native inspection: " + blueprint + " / " + name + " / " + shown);
                description._Short = "Authored detail fixture.";
                Check(description.GetShortDescription(AsIfKnown: true, NoConfusion: true) == description._Short,
                    "A regional description overwrote unrelated authored text.");
            }
        }
        finally { (XRLCore.Core, ZoneManager.ZoneGenerationContext, Gender.Genders) = previous; }
        Console.WriteLine("Regional creatures: native seed draws, names, colors and assembled descriptions in all region pools.");
    }

    private static void VerifyRingGateNames(bool chinese, string raw, string localized)
    {
        var game = The.Game;
        var previous = game.ZoneManager;
        game.ZoneManager = new ZoneManager(game);
        var zone = new Zone(2, 2) { ZoneID = "JoppaWorld.0.0.1.1.10" };
        var device = CookbookObject("Gate fixture", "fixture gate");
        device.GetBlueprint().Tags = new Dictionary<string, string>();
        device.Physics = new Physics { ParentObject = device, _CurrentCell = zone.GetCell(0, 0) };
        var gate = new TeleportGate { ParentObject = device };
        try
        {
            foreach (string root in new[] { raw, "Aleph-" + raw, "阿列夫-" + raw, "Private-" + raw })
            foreach (var (order, zh) in new[] { ("moon", "月亮"), ("sun", "太阳"), ("fool", "愚者"), ("milk", "奶"), ("unknown", (string)null) })
            foreach (string suffix in (chinese && zh != null ? new[] { " " + order + " gate", "·" + zh + "门", " " + zh + " 门" } : new[] { " " + order + " gate" }))
            {
                string name = root + suffix;
                zone.SetZoneProperty("TeleportGateNameRoot", root);
                zone.SetZoneProperty("TeleportGateName", name);
                foreach (bool sorting in new[] { false, true })
                {
                    var display = new GetDisplayNameEvent { Object = device, AsIfKnown = true, ForSort = sorting };
                    display.AddBase("fixture gate");
                    gate.HandleEvent(display);
                    string shownRoot = root == raw ? localized : root.StartsWith("Private-") ? root : "阿列夫-" + localized;
                    string expected = chinese && !sorting && zh != null ? shownRoot + "·" + zh + "门" + StatusMark : name;
                    Check(display.DB.PrimaryBase == expected && zone.GetZoneProperty("TeleportGateName") == name
                        && zone.GetZoneProperty("TeleportGateNameRoot") == root,
                        "Ring gate display altered the persistent identity, sorting or title: " + display.DB.PrimaryBase + " / " + expected);
                }
            }
        }
        finally { game.ZoneManager = previous; }
        Console.WriteLine("Ring gates: four order words, generated roots, imported Chinese forms, sorting and authored fallback.");
    }

    private static void VerifyCrypticAdjective(bool chinese)
    {
        var producer = AccessTools.DeclaredMethod(typeof(QasQonLair), nameof(QasQonLair.MutateObject));
        Check(PatchProcessor.GetOriginalInstructions(producer).Any(op => op.LoadsConstant("cryptic")), "Unknown original cryptic descriptor.");
        var creature = CookbookObject("Cultist fixture", "cultist");
        creature.GetBlueprint().Tags = new Dictionary<string, string>();
        var adjectives = creature.AddPart(new DisplayNameAdjectives { ParentObject = creature }, DoRegistration: false);
        adjectives.RequireAdjective("cryptic");
        foreach (bool tagged in new[] { false, true })
        {
            if (tagged)
                creature.AddPart(new NephilimCultistIconColor("&b"), DoRegistration: false);
            foreach (bool sorting in new[] { false, true })
            {
                var display = new GetDisplayNameEvent { AsIfKnown = true, Object = creature, ForSort = sorting };
                adjectives.HandleEvent(display);
                string expected = chinese && !sorting ? tagged ? "诡秘的" : "晦秘的" : "cryptic";
                Check(display.DB.ContainsKey(expected),
                    "The source, visibility or sorting of a cryptic adjective changed.");
            }
        }
        Console.WriteLine("Archived cryptic adjectives: cultist scope, ordinary scope and original sort key.");
    }

    private static (int Choice, string[] Rows, string Used, int Dose, int Performed) shrineLiquid;
    private static bool shrineHasLiquid;

    private static bool PickShrineLiquid(string Title, string[] Options, bool AllowEscape, ref int __result)
    {
        Check(AllowEscape && !string.IsNullOrEmpty(Title), "The original desecration option picker changed.");
        shrineLiquid.Rows = Options;
        __result = shrineLiquid.Choice;
        return false;
    }

    private static bool FixtureShrineStock(string liquidType, ref int __result)
    {
        __result = shrineHasLiquid && (liquidType is "blood" or "putrid") ? 1 : 0;
        return false;
    }

    private static bool FixtureShrineUse(string liquidType, int drams, ref bool __result)
    {
        (shrineLiquid.Used, shrineLiquid.Dose) = (liquidType, drams);
        __result = true;
        return false;
    }

    private static bool FixtureShrinePerform()
    {
        shrineLiquid.Performed++;
        return false;
    }

    private static void VerifyShrineLiquids(bool chinese, string stock, string workshop)
    {
        var fixture = new Harmony("qud.zh.shrine-liquids-fixture");
        void Hook(MethodBase target, string prefix) => fixture.Patch(target,
            prefix: new HarmonyMethod(typeof(QuestPreviewProbe), prefix) { priority = Priority.First });
        var previous = The.Game.Player._Body;
        var registry = AccessTools.DeclaredField(typeof(LiquidVolume), "_Liquids");
        object previousLiquids = registry.GetValue(null);
        var actor = CookbookObject("Shrine player", "traveler");
        actor.Physics = new Physics { ParentObject = actor };
        var shrine = new Shrine { ParentObject = CookbookObject("Shrine fixture", "shrine") };
        try
        {
            The.Game.Player._Body = actor;
            var original = XElement.Load(Path.Combine(stock, "Liquids.xml"));
            var translated = XElement.Load(Path.Combine(workshop, "Liquids.xml"));
            BaseLiquid MakeLiquid(XElement node)
            {
                string id = (string)node.Element("slug");
                var overlay = translated.Elements("liquid").FirstOrDefault(item => (string)item.Attribute("Name") == (string)node.Attribute("Name"));
                var blueprint = Blank<LiquidBlueprint>();
                var stockName = node.Element("displayName");
                blueprint.DisplayName = (string)(chinese ? overlay?.Element("displayName") ?? stockName : stockName);
                blueprint.Colors = (string)node.Element("colors");
                blueprint.Properties = new Properties();
                blueprint.Properties.Set("Desecrates", true);
                return new BaseLiquid { ID = id, Blueprint = blueprint };
            }
            var liquids = new StringMap<BaseLiquid>();
            foreach (var node in original.Elements("liquid").Where(item => item.Elements("tag").Any(tag => (string)tag.Attribute("Name") == "Desecrates")))
            {
                var liquid = MakeLiquid(node);
                liquids[liquid.ID] = liquid;
            }
            registry.SetValue(null, liquids);
            Hook(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.PickOption)), nameof(PickShrineLiquid));
            Hook(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowFail)), nameof(CaptureConversationFailure));
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.GetFreeDrams)), nameof(FixtureShrineStock));
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.UseDrams)), nameof(FixtureShrineUse));
            Hook(AccessTools.DeclaredMethod(typeof(Shrine), nameof(Shrine.PerformDesecration)), nameof(FixtureShrinePerform));
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.UseEnergy),
                new[] { typeof(int), typeof(string), typeof(string), typeof(int?), typeof(bool) }), nameof(SkipConsumedUi));
            var ids = new List<string>();
            LiquidVolume.AddLiquidsWithProperty(ids, "Desecrates");
            var allowed = ids.Where(id => id is "blood" or "putrid").ToArray();
            Check(allowed.ToHashSet().SetEquals(new[] { "blood", "putrid" }), "The two original desecration liquids were absent.");
            var water = MakeLiquid(original.Elements("liquid").Single(node => (string)node.Element("slug") == "water"));
            var samples = allowed.Select(id => liquids[id]).Append(water).ToArray();
            shrineHasLiquid = false;
            for (int count = 1; count <= samples.Length; count++)
            {
                var possible = new StringMap<BaseLiquid>();
                foreach (var sample in samples.Take(count))
                    possible[sample.ID] = sample;
                registry.SetValue(null, possible);
                ids.Clear();
                LiquidVolume.AddLiquidsWithProperty(ids, "Desecrates");
                string[] names = ids.Select(id => "=liquid.name=".StartReplace().SetArgument("liquid", possible[id]).ToString()).ToArray();
                shrineLiquid = (-1, null, null, 0, 0);
                lastPopup = null;
                Check(!shrine.DesecrateShrine(actor), "The shrine accepted a character without any of the required liquids.");
                string choices = chinese && count > 1 ? string.Join("、", names.Take(count - 1)) + "或" + names[count - 1]
                    : (count > 1 ? "either " : "") + XRL.Language.Translator.MakeOrList(names, true);
                string expected = chinese ? "亵渎神龛需要一特拉姆" + choices + "。" + StatusMark
                    : "You need a dram of " + choices + " to desecrate a shrine.";
                Check(lastPopup == expected && shrineLiquid.Rows == null && shrineLiquid.Dose == 0 && shrineLiquid.Performed == 0,
                    "The original shrine failure changed its colored liquid list or performed the action: " + lastPopup + " expected " + expected);
            }
            registry.SetValue(null, liquids);
            shrineHasLiquid = true;
            foreach (int choice in new[] { -1, 0, 1 })
            {
                shrineLiquid = (choice, null, null, 0, 0);
                lastPopup = null;
                bool accepted = shrine.DesecrateShrine(actor);
                var expected = allowed.Select(id => chinese ? NativeParameterReplacers.StripRoundMarks(LiquidVolume.GetLiquid(id).GetName()) + StatusMark
                    : Strings._T("Shrine choose liquid choice", "=liquid.name=").SetArgument("liquid", id).ToString()).ToArray();
                Check(shrineLiquid.Rows != null && shrineLiquid.Rows.SequenceEqual(expected) && accepted == (choice >= 0)
                    && shrineLiquid.Dose == (accepted ? 1 : 0) && shrineLiquid.Used == (accepted ? allowed[choice] : null)
                    && shrineLiquid.Performed == (accepted ? 1 : 0), "The native desecration menu changed its labels or selected liquid ID: "
                    + $"{choice} / {accepted} / {shrineLiquid.Used} / {shrineLiquid.Dose} / {shrineLiquid.Performed} / {lastPopup} / "
                    + string.Join(" | ", shrineLiquid.Rows ?? Array.Empty<string>()) + " expected " + string.Join(" | ", expected));
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            The.Game.Player._Body = previous;
            registry.SetValue(null, previousLiquids);
            shrineLiquid = default;
            shrineHasLiquid = false;
        }
        Console.WriteLine("Shrine liquids: missing-liquid popup with one to three colored names, order, cancel, choice and one-dram consumption.");
    }

    private static void VerifyTerminalDimensionInsight(bool chinese, string header)
    {
        const string raw = "There exists a pocket dimension known as {{O|Tzimtzlum}}.";
        const string zh = "有一个袖珍维度名为{{O|茨姆茨卢姆}}。";
        const string id = "$Tzimtzlum";
        var observations = JournalAPI.Observations;
        var index = JournalAPI.NotesByID;
        try
        {
            JournalAPI.Observations = new List<JournalObservation>();
            JournalAPI.NotesByID = new StringMap<IBaseJournalEntry>();
            JournalAPI.AddObservation(raw, id, "Dimensions", id, new[] { "dimension" }, revealed: false, -1L);
            var entry = JournalAPI.GetObservation(id);
            string expected = chinese ? zh : raw;
            ActivateTerminal(entry, header + expected);
            Check(placeOutput[1].Channel == "journal" && placeOutput[1].Text.Contains(expected)
                && NativeParameterReplacers.StripRoundMarks(entry.GetDisplayText()) == expected && entry.Text == raw,
                "Terminal insight or the journal changed the stored dimension observation or left it untranslated.");

            entry.Text = Strings._S("DimensionManager Journal Observation", raw);
            entry.Forget();
            ActivateTerminal(entry, header + expected);
            Check(entry.Text == expected, "A newly generated dimension observation changed at display.");
        }
        finally
        {
            JournalAPI.Observations = observations;
            JournalAPI.NotesByID = index;
        }
        Console.WriteLine("Terminal dimension insight: stored English and current observation, popup, journal, and English fallback.");
    }

    private static void ActivateTerminal(IBaseJournalEntry entry, string expected)
    {
        The.Game.IntGameState.Remove("EreshkigalSecret");
        var screen = new GritGateTerminalScreenKnowledge();
        CyberneticsTerminal.Instance._CurrentScreen = screen;
        placeOutput.Clear();
        screen.Activate();
        Check(placeOutput.Count == 2 && placeOutput[0].Channel == "popup"
            && placeOutput[0].Text.Replace("\r\n", "\n") == expected, "Wrong terminal popup or journal order: " + lastPopup);
        Check(entry.Revealed && entry.LearnedFrom == "Ereshkigal" && The.Game.IntGameState["EreshkigalSecret"] == 1
            && CyberneticsTerminal.Instance.CurrentScreen == null, "Terminal reveal state changed.");
    }

    private static int terminalDraw;
    private static (string Quest, string Step) terminalQuest;

    private static bool FixtureTerminalDraw(ref int __result)
    {
        __result = terminalDraw;
        return false;
    }

    private static bool FixtureTerminalTransition(CyberneticsTerminal __instance, TerminalScreen value)
    {
        __instance._CurrentScreen = value;
        __instance.Selected = 0;
        value?.Update();
        return false;
    }

    private static bool FixtureTerminalQuest(string QuestID, string QuestStepList, ref bool __result)
    {
        terminalQuest = (QuestID, QuestStepList);
        __result = true;
        return false;
    }

    private static (string Message, string Prompt, string Title, string Payload, bool Log, string CopyMessage) seedPopup;

    private static bool CaptureSeedPopup(string Message, string Prompt, string Title, string CopyInfo, bool LogMessage, string CopyMessage,
        ref ConsoleLib.Console.Keys __result)
    {
        seedPopup = (Message, Prompt, Title, CopyInfo, LogMessage, CopyMessage);
        __result = default;
        return false;
    }

    private static void VerifyPlayerTurnDisplays(bool chinese, string catalog, string workshop, XRLGame game)
    {
        var caller = AccessTools.Method(typeof(XRLCore), nameof(XRLCore.PlayerTurn));
        var instructions = PatchProcessor.GetCurrentInstructions(caller);
        var patch = typeof(PlayerTurnDisplayPatch);
        var scopes = PlayerTurnLabels.Scopes.Values.ToHashSet();
        var texts = XElement.Load(catalog).Elements("string").Where(node => scopes.Contains((string)node.Attribute("Context"))).ToDictionary(
            node => ((string)node.Attribute("Context") ?? "", (string)node.Attribute("ID")),
            node => (string)node.Attribute("Value") ?? node.Value);
        var translate = AccessTools.Method(patch, nameof(PlayerTurnDisplayPatch.Label));
        var translated = instructions.Select((op, index) => (op, index)).Where(item => item.op.Calls(translate))
            .Select(item => instructions[item.index - 1].operand as string).ToArray();
        Check(translated.Length == 42 && translated.Count(label => label == "Open") == 2
            && translated.Count(label => label == "Control Mapping") == 4 && translated.Contains("&KRestore Checkpoint"),
            "One or more stock turn labels bound in the wrong branches: " + string.Join(" / ", translated));
        Check(translated.ToHashSet().SetEquals(PlayerTurnLabels.Scopes.Keys), "One or more staged turn labels have no stock consumer.");
        foreach (var (raw, scope) in PlayerTurnLabels.Scopes)
            Check(PlayerTurnDisplayPatch.Label(raw) == (chinese ? texts[(scope, raw)] : raw), "Wrong player-turn label: " + raw);

        var showSeed = AccessTools.Method(patch, "ShowSeed");
        var moves = AccessTools.Method(patch, nameof(PlayerTurnDisplayPatch.MovementRows));
        var addStock = AccessTools.DeclaredMethod(typeof(StockMovementMenuArchivePatch), nameof(StockMovementMenuArchivePatch.AddStock));
        foreach (var producer in StockMovementMenuArchivePatch.Producers)
        {
            var method = AccessTools.DeclaredMethod(producer, nameof(GameObject.HandleEvent), new[] { typeof(GetMovementCapabilitiesEvent) });
            Check(PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(addStock)) == (producer == typeof(GameObject) ? 6 : 1),
                "The original movement choices did not retain their producer identity: " + producer.Name);
        }
        var tutorial = typeof(TutorialPoiDisplayPatch);
        Check(instructions.Count(op => op.Calls(showSeed)) == 1 && instructions.Count(op => op.Calls(moves)) == 1
            && instructions.Count(op => op.Calls(AccessTools.Method(tutorial, nameof(TutorialPoiDisplayPatch.Bind)))) == 1,
            "The native seed, movement or tutorial option display was not bound.");
        Check(PatchProcessor.GetCurrentInstructions(AccessTools.Method(typeof(ExploreJoppa), nameof(ExploreJoppa.LateUpdate)))
            .Count(op => op.Calls(AccessTools.Method(tutorial, nameof(TutorialPoiDisplayPatch.Highlight)))) == 1,
            "The tutorial highlight did not follow the native menu.");

        var movement = new GetMovementCapabilitiesEvent { IncludeAttacks = true };
        var ready = new ActivatedAbilityEntry { DisplayName = "Charge", Enabled = true, Toggleable = true, ToggleState = true };
        var blocked = new ActivatedAbilityEntry { DisplayName = "Juke", Enabled = false, Toggleable = true };
        var disabledAttack = new ActivatedAbilityEntry { DisplayName = "Death From Above", Enabled = false, Toggleable = true, ToggleState = true };
        void Stock(string name, string command, int priority, ActivatedAbilityEntry ability = null, bool attack = false)
            => StockMovementMenuArchivePatch.AddStock(movement, name, command, priority, ability, attack);
        Stock("Charge", "CmdCharge", 30, ready, attack: true);
        Stock("Juke", "CmdJuke", 25, blocked);
        Stock("Death From Above", "CmdDeathFromAbove", 40, disabledAttack, attack: true);
        Stock("{{K|Move to Point of Interest}}", "CmdMoveToPointOfInterest", 20);
        Stock("Move to Square", "CmdMoveTo", 10);
        Stock("Move to Zone Edge", "CmdMoveToZoneEdge", 11);
        Stock("Move Direction Until Stopped", "CmdWalk", 12);
        Stock("Move Direction One Square", "CmdMoveDirection", 13);
        Stock("Attack Direction", "CmdAttackDirection", 14, attack: true);
        Stock("Move to Point of Interest", "FixtureUncoloredPoi", 15);
        Stock("High-Fidelity Matter Recompositer", "FixtureHighFidelity", 16);
        Stock("Matter Recompositer", "FixtureRecompositer", 17);
        Stock("Ley Shift", "CommandLeyShift", 18);
        Stock("Recoil", "FixtureRecoil", 19);
        movement.Add("A custom move", "CmdCustom", 50);
        movement.Add("Move to Square", "FixtureCustomStockWording", 51);
        movement.Add("An authored move [attack]", "FixtureCustomLiteralDecoration", 52);
        string[] original = movement.Descriptions.ToArray(), commands = movement.Commands.ToArray();
        var order = movement.Order.ToArray();
        string[] shown = PlayerTurnDisplayPatch.MovementRows(movement);
        string[] reviewed = {
            "移动到指定格", "移动到区域边缘", "沿指定方向移动直至停止", "沿指定方向移动一格", "向指定方向攻击 {{W|[攻击]}}",
            "移动到兴趣点", "高保真物质重组器", "物质重组器", "地脉挪移", "回溯", "{{K|移动到兴趣点}}",
            "{{K|闪避 [关闭]" + StatusMark + "}}", "冲锋 {{W|[攻击]}} {{g|[开启]}}",
            "{{K|从天而降 [攻击] [开启]" + StatusMark + "}}", "A custom move", "Move to Square", "An authored move [attack]",
        };
        for (int i = 0; i < reviewed.Length; i++)
        {
            string expected = chinese ? reviewed[i] : original[i];
            if (chinese && i < reviewed.Length - 3 && !expected.Contains(StatusMark))
                expected += StatusMark;
            Check(shown[i] == expected, "Native movement row lost order, labels or colors: " + shown[i] + " / " + expected);
        }
        Check(movement.Descriptions.SequenceEqual(original) && movement.Commands.SequenceEqual(commands) && movement.Order.SequenceEqual(order)
            && movement.Abilities[movement.Commands.IndexOf("CmdCharge")] == ready, "Movement rendering changed native selections.");
        movement.Reset();
        Stock("Attack Direction", "CmdAttackDirection", 14, attack: true);
        movement.Add("Move to Square", "CmdMoveTo", 10);
        Check(PlayerTurnDisplayPatch.MovementRows(movement).SequenceEqual(new[] { "Move to Square" }),
            "A reused event changed the native attack filter or kept a previous display.");
        Console.WriteLine("Movement producer archive: original eight producers, native order, flags, custom collisions and pooled reset.");

        const string prompt = " {{W|C}} - Copy seed  {{W|ESC}} - Exit ";
        const string payload = "7E_59-QUZ";
        string MakeReport(string mode) => "\n\n           " + mode + " mode.\n\n           Turn 180\n\n          World seed: " + payload + "     \n\n\n   ";
        var popup = AccessTools.Method(typeof(Popup), nameof(Popup.ShowBlockWithCopy));
        var capture = AccessTools.Method(typeof(QuestPreviewProbe), nameof(CaptureSeedPopup));
        var fixture = new Harmony("hallelujahjeff.qud.zh.playerturn.fixture");
        fixture.Patch(popup, prefix: new HarmonyMethod(capture) { priority = Priority.First });
        try
        {
            foreach (var (mode, label) in new[] {
                ("Classic", "经典"), ("Daily", "每日挑战"), ("Roleplay", "角色扮演"), ("Wander", "漫游"), ("Tutorial", "教程"),
                ("RoleplayNoCheckpoint", "角色扮演（检查点已关闭）"), ("WanderNoCheckpoint", "漫游（检查点已关闭）"), ("Custom mode", "Custom mode"),
            })
            {
                string raw = MakeReport(mode);
                string copy = Strings._S("Core Popup World Seed Copy Message", "World seed copied to your clipboard.");
                showSeed.Invoke(null, new object[] { raw, prompt, "", payload, true, copy });
                Check(seedPopup.Message == (chinese ? "\n\n           游戏模式：" + label + "\n\n           第 180 回合\n\n          世界种子：" + payload + StatusMark + "     \n\n\n   " : raw)
                    && seedPopup.Prompt == (chinese ? " {{W|C}} - 复制种子  {{W|ESC}} - 退出" + StatusMark + " " : prompt)
                    && seedPopup.Title == "" && seedPopup.Payload == payload && seedPopup.Log && seedPopup.CopyMessage == copy,
                    "Seed popup lost the original value or arguments: " + seedPopup);
            }
        }
        finally
        {
            fixture.Unpatch(popup, capture);
        }

        var me = new GameObject();
        GC.SuppressFinalize(me);
        var step = new ExploreJoppa { mehmet = me };
        const string oldId = "QudTextMenuItem:mehmet [ne]";
        var points = new List<PointOfInterest> { new(), new() { Object = me } };
        string[] options = { "first point", "{{Y|麦赫迈特}} [东北]" };
        char[] hotkeys = { 'a', 'b' };
        string expectedId = "QudTextMenuItem:" + Popup.GetPopupOption(1, options, hotkeys).simpleText;
        TutorialPoiDisplayPatch.BindOption(step, points, options, hotkeys);
        Check(TutorialPoiDisplayPatch.Highlight(oldId, step) == (chinese ? expectedId : oldId)
            && points[1].Object == me, "The tutorial highlight does not match the translated stock row.");
        TutorialPoiDisplayPatch.BindOption(step, new List<PointOfInterest> { new() }, options, hotkeys);
        Check(TutorialPoiDisplayPatch.Highlight(oldId, step) == oldId, "The tutorial retained a stale menu selection.");

        const string pocket = "You're in a pocket dimension with no worldmap.";
        var previous = game.ZoneManager;
        game.ZoneManager = new ZoneManager();
        try
        {
            WithWorkshopStatusStrings(chinese, workshop, () =>
            {
                foreach (var (scope, raw, zh) in new[] {
                    ("Core Move Command Popup Title", "Select Move Style", "选择移动方式"),
                    ("Core Quit Text", "Quit Without Saving", "不存档退出"),
                    ("Core Abandon Text", "Abandon Character", "放弃角色"),
                    ("Core Saved Notify", "Game saved!", "游戏已保存！"),
                })
                {
                    string text = Strings._S(scope, raw);
                    Check(chinese ? NativeParameterReplacers.StripRoundMarks(text) == zh : text == raw,
                        "The native player menu lookup did not load: " + scope + " / " + text);
                }
                var zone = Blank<Zone>();
                zone.ZoneID = "Fixture.0.0.0.0.10";
                Check(string.IsNullOrEmpty(zone.SpecialUpMessage()), "An absent climb message acquired display text.");
                zone.SetZoneProperty("SpecialUpMessage", pocket);
                string notice = zone.SpecialUpMessage();
                Check(chinese ? (notice.Contains("袋状次元") || notice.Contains("口袋维度")) && !notice.Contains("worldmap")
                    : notice == pocket, "The pocket dimension climb message did not reach its original display source: " + notice);
                Check(zone.GetZoneProperty("SpecialUpMessage") == pocket, "Localizing the message changed the native zone property.");
                const string custom = "{{C|A custom climb notice.}}";
                zone.SetZoneProperty("SpecialUpMessage", custom);
                Check(zone.SpecialUpMessage() == custom, "An authored climb notice changed.");
                Console.WriteLine("Pocket dimension archive: original climb lookup, unchanged zone property and authored fallback.");
            });
        }
        finally
        {
            game.ZoneManager = previous;
        }
        System.Console.WriteLine("Player turn: " + (chinese ? "zh" : "en")
            + " 45 stock labels, seed popup arguments, movement order and status, tutorial control ID and pocket dimension lookup passed.");
    }

    private static void VerifyClassicInterface(bool chinese, string catalog, string workshop, string gameData)
    {
        const string sidebarScope = "QudL10n.SystemUI.Sidebar";
        const string mappingScope = "QudL10n.SystemUI.KeyMapping";
        const string categoryScope = "QudL10n.SystemUI.CommandCategory";
        const string commandScope = "QudL10n.RightPanelLog.KeyBinding";
        var xs = XElement.Load(catalog);
        Dictionary<string, string> Resources(string scope) => xs.Elements("string").Where(node => (string)node.Attribute("Context") == scope)
            .ToDictionary(node => (string)node.Attribute("ID"), node => (string)node.Attribute("Value") ?? node.Value);
        var sidebar = AccessTools.Method(typeof(Sidebar), nameof(Sidebar.Render));
        var hover = AccessTools.DeclaredMethod(typeof(Sidebar), "RenderCurrentCellPopup");
        var keyMapping = AccessTools.Method(typeof(KeyMappingUI), nameof(KeyMappingUI.Show));
        var sidebarOps = PatchProcessor.GetCurrentInstructions(sidebar);
        var keyOps = PatchProcessor.GetCurrentInstructions(keyMapping);
        var sidebarLabels = AccessTools.Method(typeof(ClassicSidebarPatch), nameof(ClassicSidebarPatch.Label));
        var mappingLabels = AccessTools.Method(typeof(ClassicKeyMappingPatch), nameof(ClassicKeyMappingPatch.Label));
        string[] Bound(IReadOnlyList<CodeInstruction> code, MethodInfo method)
            => code.Select((op, i) => (op, i)).Where(item => item.op.Calls(method)).Select(item => (string)code[item.i - 1].operand).ToArray();
        var sidebarFixed = Bound(sidebarOps, sidebarLabels);
        var nearbyFixed = Bound(PatchProcessor.GetCurrentInstructions(hover), sidebarLabels);
        Check(sidebarFixed.Length == 20 && sidebarFixed.Count(label => label == "HP: ") == 3 && sidebarFixed.Count(label => label == "Dom: ") == 3
            && nearbyFixed.SequenceEqual(new[] { "<more...>" }) && sidebarFixed.Concat(nearbyFixed).ToHashSet().SetEquals(Resources(sidebarScope).Keys),
            "The classic sidebar literals did not bind to the native draw paths: " + string.Join(" / ", sidebarFixed));
        Check(sidebarOps.Count(op => op.Calls(AccessTools.Method(typeof(ClassicSidebarPatch), nameof(ClassicSidebarPatch.WriteDate)))) == 1,
            "Classic sidebar date did not replace the original three writes.");
        Check(sidebarOps.Count(op => op.Calls(AccessTools.Method(typeof(ZoneCaptionPatch), "SidebarCaption"))) == 1,
            "Classic sidebar lost its existing location caption.");
        foreach (var (raw, text) in Resources(sidebarScope))
            Check(ClassicSidebarPatch.Label(raw) == (chinese ? NativeParameterReplacers.StripRoundMarks(text) : raw),
                "A compact sidebar label has the wrong color, spacing or text: " + raw);

        var labels = Bound(keyOps, mappingLabels);
        Check(labels.Length == 13 && labels.Count(label => label == "[ {{w|Control Mapping}} ]") == 2
            && labels.Count(label => label == "{{K|<none>}}") == 2 && labels.Count(label => label == "{{y|<none>}}") == 2,
            "Classic key mapping did not bind all stock labels: " + string.Join(" / ", labels));
        foreach (var (name, count) in new[] { ("Category", 1), ("Command", 2), ("Compose", 5) })
            Check(keyOps.Count(op => op.Calls(AccessTools.Method(typeof(ClassicKeyMappingPatch), name))) == count,
                "Classic key mapping did not bind the stock displays: " + name);
        foreach (var (scope, translate, count) in new (string, Func<string, string>, int)[] {
            (categoryScope, ClassicKeyMappingPatch.Category, 14), (commandScope, ClassicKeyMappingPatch.Command, 201),
        })
        {
            var records = Resources(scope);
            Check(records.Count == count, "Missing reviewed legacy keyboard entries: " + scope);
            foreach (var (raw, text) in records)
                Check(translate(raw) == (chinese ? NativeParameterReplacers.StripRoundMarks(text) : raw),
                    "The original display lookup did not translate " + raw);
            Check(translate("Custom category or input") == "Custom category or input", "The display changed a custom input label.");
        }
        foreach (var (raw, text) in Resources(mappingScope).Where(pair => labels.Contains(pair.Key)))
            Check(ClassicKeyMappingPatch.Label(raw) == (chinese ? NativeParameterReplacers.StripRoundMarks(text) : raw), "Wrong control label: " + raw);
        foreach (var (raw, zh) in new[] { ("Are you sure you want to override your bindings with the default?", "确定要恢复默认键位吗？"),
                                        ("Would you like to save your changes?", "要保存更改吗？") })
            Check(ClassicKeyMappingPatch.Label(raw) == (chinese ? zh + StatusMark : raw), "Wrong key-mapping confirmation: " + raw);

        foreach (var (prefix, value, suffix, zh) in new[] {
            ("Can not remove the last binding for ", "{{C|Move north}}", ".", "无法移除「{{C|向北移动}}」仅剩的按键绑定。" + StatusMark),
            ("Are you sure you want to clear this binding for {{C|", "Move north", "}}?", "确定要清除「{{C|向北移动}}」的这条绑定吗？" + StatusMark),
            ("Press control to bind to {{C|", "Mod command", "}}", "请按下要绑定到「{{C|Mod command}}」的按键或控制器按钮。" + StatusMark),
            (" [{{W|", "Del", "}}-Delete binding] ", " [{{W|Del}}-解绑] "),
            (" [{{W|", "{{Y|Y}}", "}}-Load defaults] ", " [{{W|{{Y|Y}}}}-恢复默认] "),
        })
        {
            string output = ClassicKeyMappingPatch.Compose(prefix, value, suffix);
            Check(output == (chinese ? zh : prefix + value + suffix), "Wrong bind prompt, command label or live key glyph: " + output);
        }

        WithWorkshopStatusStrings(chinese, workshop, () =>
        {
            VerifyManualAndControlPrompts(chinese, Resources("QudL10n.SystemUI.Manual.Topic"));
            VerifyManualXml(chinese, gameData, Path.GetDirectoryName(catalog));
            VerifyMenuAndPopupControls(chinese);
            VerifyModernKeybindPrompts(chinese, catalog);
            VerifyReviewHintsAndModNotices(chinese);
            var buffer = ConsoleLib.Console.ScreenBuffer.create(80, 25);
            string CellText(int x, int y, int count)
                => new string(Enumerable.Range(x, count).Select(column => buffer[column, y].Char).ToArray());
            buffer.Goto(1, 2).Write(ClassicSidebarPatch.Label("&RTO&y: &C")).Write(17);
            buffer.Goto(9, 2).Write(ClassicSidebarPatch.Label("&GWI&y: &C")).Write(100);
            buffer.Goto(17, 2).Write(ClassicSidebarPatch.Label("MS: ")).Write(100);
            foreach (var (column, display) in new[] { (1, chinese ? "坚韧: 17" : "TO: 17"),
                (9, chinese ? "意志力: 100" : "WI: 100"), (17, chinese ? "移速: 100" : "MS: 100") })
                Check(CellText(column, 2, display.Length) == display, "A sidebar value overlapped the next native column: " + display);
            buffer.Goto(1, 9);
            string day = XRL.World.Calendar.GetDay(), month = XRL.World.Calendar.GetMonth();
            ClassicSidebarPatch.WriteDate(buffer);
            string visible = CellText(1, 9, buffer.X - 1);
            string expected = chinese ? month + "月" + day + StatusMark : day + " of " + month;
            Check(visible == ConsoleLib.Console.ColorUtility.StripFormatting(expected) && buffer.X <= 25,
                "Classic sidebar date lost order or exceeded the original panel: " + visible);
        });
        System.Console.WriteLine("Classic interface: " + (chinese ? "zh" : "en")
            + " native sidebar columns, dates, 14 command categories, 201 command labels, and five dynamic key prompts passed.");
    }

    private static GameCommand keybindPromptCommand;
    private static DialogResult keybindPromptAnswer;
    private static string keybindPrompt;

    private static GameCommand KeybindPromptCommand() => keybindPromptCommand;

    private static bool CaptureKeybindRemovePrompt(string Message, ref Task __result)
    {
        keybindPrompt = Message;
        __result = Task.CompletedTask;
        return false;
    }

    private static bool CaptureKeybindConflictPrompt(string Message, ref Task<DialogResult> __result)
    {
        keybindPrompt = Message;
        __result = Task.FromResult(keybindPromptAnswer);
        return false;
    }

    private static IEnumerable<CodeInstruction> SliceKeybindRemovePrompt(IEnumerable<CodeInstruction> instructions)
    {
        const string context = "KeybindsScreen HandleMenuOption RemoveBind Not Allowed";
        var code = instructions.ToList();
        int begin = code.FindIndex(op => op.LoadsConstant(context));
        var popup = AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowAsync));
        int end = code.FindIndex(begin + 1, op => op.Calls(popup));
        Check(begin >= 0 && end > begin, "The original protected-binding popup moved.");
        var slice = code.Skip(begin).Take(end - begin + 1).Select(op => new CodeInstruction(op.opcode, op.operand)).ToList();
        var text = AccessTools.DeclaredField(typeof(GameCommand), nameof(GameCommand.DisplayText));
        int[] uses = Enumerable.Range(1, slice.Count - 1).Where(i => slice[i].LoadsField(text)).ToArray();
        Check(uses.Length == 2 && uses.All(i => slice[i - 1].IsLdloc()),
            "The stock native template and legacy fallback did not read the same command.");
        foreach (int index in uses)
            slice[index - 1] = CodeInstruction.Call(typeof(QuestPreviewProbe), nameof(KeybindPromptCommand));
        slice.Add(new CodeInstruction(System.Reflection.Emit.OpCodes.Pop));
        slice.Add(new CodeInstruction(System.Reflection.Emit.OpCodes.Ret));
        return slice;
    }

    private static void VerifyModernKeybindPrompts(bool chinese, string catalog)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        var locale = Blank<ModInfo>();
        locale.ID = ScopedStringLoadPatch.ModId;
        WithProbeStringLayer(chinese, () => new[] { standalone }, () =>
        {
            var remove = AccessTools.AsyncMoveNext(AccessTools.DeclaredMethod(typeof(KeybindsScreen), nameof(KeybindsScreen.HandleMenuOption)));
            var conflict = AccessTools.AsyncMoveNext(AccessTools.DeclaredMethod(typeof(KeybindsScreen), nameof(KeybindsScreen.ConfirmDynamicConflictBind)));
            var render = AccessTools.DeclaredMethod(typeof(ClassicKeyMappingPatch), nameof(ClassicKeyMappingPatch.Command));
            foreach (var method in new[] { remove, conflict })
            {
                var code = PatchProcessor.GetCurrentInstructions(method);
                var field = AccessTools.DeclaredField(typeof(GameCommand), nameof(GameCommand.DisplayText));
                Check(code.Count(op => op.Calls(render)) == 1
                    && code[code.FindIndex(op => op.Calls(render)) - 1].LoadsField(field),
                    "An original keybinding dialog did not bind its command label: " + method.DeclaringType);
            }

            var fixture = new Harmony("hallelujahjeff.qud.zh.modern-keybind-prompts.fixture");
            var owner = typeof(QuestPreviewProbe);
            try
            {
                var slice = new HarmonyMethod(AccessTools.DeclaredMethod(owner, nameof(SliceKeybindRemovePrompt))) { priority = Priority.Last };
                fixture.Patch(remove, transpiler: slice);
                fixture.Patch(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowAsync)),
                    prefix: new HarmonyMethod(AccessTools.DeclaredMethod(owner, nameof(CaptureKeybindRemovePrompt))));
                fixture.Patch(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowYesNoAsync)),
                    prefix: new HarmonyMethod(AccessTools.DeclaredMethod(owner, nameof(CaptureKeybindConflictPrompt))));
                foreach (var (raw, translated) in new[] { ("Move north", "向北移动"), ("Custom action", "Custom action") })
                {
                    keybindPromptCommand = new GameCommand { ID = "keep-id", DisplayText = raw };
                    keybindPrompt = null;
                    remove.Invoke(Activator.CreateInstance(remove.DeclaringType), null);
                    Check(keybindPrompt == (chinese ? "{{C|" + translated + "}}必须至少保留一个绑定。"
                            : "Cannot remove the last binding for {{C|" + raw + "}}.")
                        && keybindPromptCommand.DisplayText == raw && keybindPromptCommand.ID == "keep-id",
                        "The protected-binding popup changed a label's color, text or identity: " + keybindPrompt);
                }

                var commands = new List<GameCommand> { new GameCommand { ID = "north", DisplayText = "Move north" }, keybindPromptCommand };
                foreach (var answer in new[] { DialogResult.No, DialogResult.Yes })
                {
                    keybindPromptAnswer = answer;
                    keybindPrompt = null;
                    bool accepted = KeybindsScreen.ConfirmDynamicConflictBind("K", commands, chinese ? "变向步" : "Juke").GetAwaiter().GetResult();
                    string first = chinese ? "{{C|向北移动}}" : "{{C|Move north}}";
                    int firstIndex = keybindPrompt?.IndexOf(first, StringComparison.Ordinal) ?? -1;
                    int secondIndex = keybindPrompt?.IndexOf("{{C|Custom action}}", StringComparison.Ordinal) ?? -1;
                    Check(accepted == (answer == DialogResult.Yes) && firstIndex >= 0 && secondIndex > firstIndex
                        && keybindPrompt.Contains("{{W|K}}") && keybindPrompt.Contains(chinese ? "{{C|变向步}}" : "{{C|Juke}}")
                        && keybindPrompt.Contains(chinese ? "仍要将它绑定到" : "Do you want to bind it to")
                        && commands[0].ID == "north" && commands[0].DisplayText == "Move north",
                        "The original dynamic conflict changed labels, order, color or selection: " + keybindPrompt);
                }
            }
            finally
            {
                fixture.UnpatchAll(fixture.Id);
                keybindPromptCommand = null;
                keybindPrompt = null;
            }
        }, locale, standaloneOnly: true);
        System.Console.WriteLine("Modern keybind prompts: original protected binding and conflict list, color, input identity, and decision.");
    }

    private static readonly List<(string Id, int X, int Y)> confirmationRegions = new();
    private static string menuTextCapture;

    private static bool FixtureConfirmationRegion(int x1, int y1, string LeftCommand)
    {
        confirmationRegions.Add((LeftCommand, x1, y1 + 1));
        return false;
    }

    private static bool FixtureConfirmationColor(string action, ref IMarkupShader __result)
    {
        __result = action switch
        {
            "W" => new SolidColor("W", 'W', 'k'),
            "&y^k" => new SolidColor("&y^k", 'y', 'k'),
            _ => null,
        };
        return false;
    }

    private static bool FixtureMenuText(string text, ref bool __result)
    {
        menuTextCapture = text;
        __result = true;
        return false;
    }

    private static bool FixtureMenuBindings(string id, ref string __result)
    {
        if (id is not ("Cancel" or "CmdOptions"))
            return true;
        __result = id == "Cancel" ? "Pad-B" : "Pad-X";
        return false;
    }

    private static bool FixtureMenuCommandKey(XRL.World.Text.Delegates.VariableContext Context, ref string __result)
    {
        if (Context.Parameters[0] != "Cancel")
            return true;
        __result = ControlManager.getCommandInputDescription("Cancel");
        return false;
    }

    private static bool FixtureDesktopPlatform(ref bool __result)
    {
        __result = false;
        return false;
    }

    private static bool FixtureKeyRowBindings(string cmd, out string bind1, out string bind2, out string bind3, out string bind4)
    {
        bind1 = cmd == "ExistingId" ? "Up" : "Mod-A";
        bind2 = cmd == "ExistingId" ? "Num8" : null;
        bind3 = bind4 = null;
        return false;
    }

    private static void VerifyArchivedSideCategoryLabels(bool chinese, string directory)
    {
        var fixture = new Harmony("qudzh.verify.side-category-labels");
        fixture.Patch(AccessTools.DeclaredMethod(typeof(UITextSkin), nameof(UITextSkin.SetText), new[] { typeof(string) }),
            prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(FixtureMenuText)) { priority = Priority.First });
        var prior = menuTextCapture;
        var row = Blank<LeftSideCategory>();
        row.text = Blank<UITextSkin>();
        using var receipt = new StreamWriter(Path.Combine(directory, "harmony-archived-side-category-" + (chinese ? "zh" : "en") + ".jsonl"));
        try
        {
            void Verify(string test, XRL.UI.Framework.FrameworkDataElement data, string zh, string en)
            {
                menuTextCapture = null;
                row.setData(data);
                Check(menuTextCapture == "{{C|" + (chinese ? zh : en) + "}}", "Wrong category heading: " + test + " / " + menuTextCapture);
                receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { test, shown = menuTextCapture }));
            }
            foreach (var (id, zh) in new[] {
                ("Ability Bar", "能力栏"), ("Advanced Adventuring", "进阶冒险"), ("Adventuring", "冒险"),
                ("Basic Move / Attack", "基本移动／攻击"), ("Character Creation", "创建角色"), ("Character Sheet", "角色面板"),
                ("Debug", "调试"), ("Menus", "菜单"), ("Mouse-specific", "鼠标操作"),
                ("Shortcuts to Character Sheet", "角色面板快捷键"), ("System", "系统"), ("Targeting", "选定目标"),
                ("Trade", "交易"), ("UI", "界面"), ("Custom category", "Custom category"),
            })
            {
                var category = new KeybindCategoryRow { CategoryId = id, CategoryDescription = id, Collapsed = true };
                Verify(id, category, zh, id);
                Check(category.CategoryId == id && category.CategoryDescription == id && category.Collapsed, "The row updated the stored category or state.");
            }
            const string authored = "{{Y|My hand-written label}}";
            Verify("authored", new KeybindCategoryRow { CategoryId = "Debug", CategoryDescription = authored }, authored, authored);
            Verify("help", new HelpDataRow { CategoryId = "Mechanics", Description = "游戏机制" }, "游戏机制", "Mechanics");
            Verify("options", new OptionsCategoryRow { CategoryId = "Accessibility", Title = "无障碍" }, "无障碍", "Accessibility");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            menuTextCapture = prior;
        }
        Console.WriteLine("Archived side categories: fourteen raw keybinding rows, custom and authored labels, help and options.");
    }

    private static void VerifyNativeScoreGlyph(bool chinese, string directory)
    {
        const string scope = "Core Game EndType =decor=";
        const string frame = "{{C|=isAnEnding.if.glyph:PhiUpper:Omega=}}";
        var construct = AccessTools.DeclaredMethod(typeof(XRLCore), nameof(XRLCore.ConstructScore),
            new[] { typeof(string), typeof(TextBuilder), typeof(string).MakeByRefType() });
        var lookup = AccessTools.DeclaredMethod(typeof(Strings), nameof(Strings._T), new[] { typeof(string), typeof(string) });
        var code = PatchProcessor.GetCurrentInstructions(construct);
        Check(Enumerable.Range(0, code.Count - 2).Count(i => code[i].LoadsConstant(scope)
            && code[i + 1].LoadsConstant(frame) && code[i + 2].Calls(lookup)) == 1, "The live score no longer uses its original glyph lookup.");
        var glyphs = XRL.Language.TextConstants.Glyphs;
        bool addPhi = glyphs.TryAdd("PhiUpper", new XRL.Language.TextConstants.GlyphData { Name = "PhiUpper", Glyph = "φ", Color = "c" });
        bool addOmega = glyphs.TryAdd("Omega", new XRL.Language.TextConstants.GlyphData { Name = "Omega", Glyph = "Ω", Color = "c" });
        using var output = new StreamWriter(Path.Combine(directory, "harmony-native-score-glyph-" + (chinese ? "zh" : "en") + ".jsonl"));
        try
        {
            foreach (var (ending, glyph) in new[] { (false, "Ω"), (true, "φ") })
            {
                string shown = Strings._T(scope, frame).SetArgument("isAnEnding", ending).ToString();
                Check(shown == "{{C|{{c|" + glyph + "}}}}", "The native score lost its ending glyph: " + shown);
                output.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { ending, shown }));
            }
        }
        finally
        {
            if (addPhi) glyphs.Remove("PhiUpper");
            if (addOmega) glyphs.Remove("Omega");
        }
        Console.WriteLine("Native score glyph: original score lookup with both ending flags and both stock colored glyphs.");
    }

    private static void VerifyMenuAndPopupControls(bool chinese)
    {
        var fixture = new Harmony("qud.zh.menu-popup-fixture");
        void Bind(MethodBase method, string prefix)
            => fixture.Patch(method, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), prefix));
        var previous = (GameManager.Instance, ControlManager._activeControllerType,
            CommandBindingManager.CategoriesInOrder, CommandBindingManager.CommandsByCategory);
        try
        {
            GameManager.Instance = Blank<GameManager>();
            Bind(AccessTools.DeclaredMethod(typeof(GameManager), nameof(GameManager.AddRegion)), nameof(FixtureConfirmationRegion));
            Bind(AccessTools.DeclaredMethod(typeof(GameManager), nameof(GameManager.ClearRegions)), nameof(SkipConsumedUi));
            Bind(AccessTools.DeclaredMethod(typeof(MarkupShaders), nameof(MarkupShaders.Find)), nameof(FixtureConfirmationColor));
            Bind(AccessTools.DeclaredMethod(typeof(ControlManager), nameof(ControlManager.getCommandInputDescription)), nameof(FixtureMenuBindings));
            Bind(AccessTools.DeclaredMethod(typeof(XRL.World.Text.Delegates.VariableReplacers), "CommandKey"), nameof(FixtureMenuCommandKey));
            Bind(AccessTools.PropertyGetter(typeof(UnityEngine.Application), nameof(UnityEngine.Application.isConsolePlatform)), nameof(FixtureDesktopPlatform));
            Bind(AccessTools.DeclaredMethod(typeof(UITextSkin), nameof(UITextSkin.SetText), new[] { typeof(string) }), nameof(FixtureMenuText));
            Bind(AccessTools.DeclaredMethod(typeof(KeybindsScreen), nameof(KeybindsScreen.FilterItems)), nameof(SkipConsumedUi));
            var byRef = typeof(string).MakeByRefType();
            Bind(AccessTools.DeclaredMethod(typeof(CommandBindingManager), nameof(CommandBindingManager.GetCommandBindings),
                new[] { typeof(string), typeof(ControlManager.InputDeviceType), byRef, byRef, byRef, byRef }), nameof(FixtureKeyRowBindings));

            var strip = AccessTools.DeclaredMethod(typeof(NativeParameterReplacers), nameof(NativeParameterReplacers.StripRoundMarks));
            foreach (var (name, stock, colored, plainZh, coloredZh, count) in new[] {
                (nameof(Popup.ShowYesNo), "[Yes] [No]", "[{{W|Y}}es] [{{W|N}}o]", "[Y-是] [N-否]", "[{{W|Y}}-是] [{{W|N}}-否]", 2),
                (nameof(Popup.ShowYesNoCancel), "[Yes] [No] [ESC-Cancel]", "[{{W|Y}}es] [{{W|N}}o] [{{W|ESC}}-Cancel]",
                    "[Y-是] [N-否] [Esc-取消]", "[{{W|Y}}-是] [{{W|N}}-否] [{{W|Esc}}-取消]", 3),
            })
            {
                var popup = AccessTools.DeclaredMethod(typeof(Popup), name);
                var instructions = PatchProcessor.GetCurrentInstructions(popup);
                var lookups = instructions.Select((op, i) => (op, i)).Where(pair => pair.op.Calls(strip))
                    .Select(pair => ((string)instructions[pair.i - 3].operand, (string)instructions[pair.i - 2].operand)).ToArray();
                string[] sources = { stock, colored };
                Check(lookups.Select(pair => pair.Item2).SequenceEqual(sources)
                    && instructions.Any(op => op.operand is MethodInfo method && method.Name == nameof(Popup.RenderBlock)),
                    "The keyboard popup labels did not bind to both original arguments.");
                string Label(int index) => Strings._S(lookups[index].Item1, sources[index]);
                Check(Label(0) == (chinese ? plainZh + StatusMark : stock) && Label(1) == (chinese ? coloredZh + StatusMark : colored),
                    "The stock confirmation keys, markup or language were changed.");
                string plain = NativeParameterReplacers.StripRoundMarks(Label(0));
                string marked = NativeParameterReplacers.StripRoundMarks(Label(1));
                var buffer = ScreenBuffer.create(80, 25);
                confirmationRegions.Clear();
                bool markup = Markup.Enabled;
                try
                {
                    Markup.Enabled = true;
                    Popup.RenderBlock("Native dialog fixture", plain, marked, buffer, 0, BottomLineRegions: true);
                }
                finally
                {
                    Markup.Enabled = markup;
                }
                Check(confirmationRegions.Select(region => region.Id).SequenceEqual(Enumerable.Range(1, count).Select(i => "LeftOption:" + i)),
                    "The original popup created the wrong number or order of mouse targets.");
                var origin = confirmationRegions[0];
                string visible = new(Enumerable.Range(origin.X, plain.Length).Select(x => buffer[x, origin.Y].Char).ToArray());
                Check(visible == plain, "Formatted popup text did not line up with the native mouse targets: " + visible);
            }

            var buttons = PopupMessage.CancelHoldButton;
            Check(buttons.Select(button => button.command).SequenceEqual(new[] { "Cancel", "CmdOptions" })
                && buttons.Select(button => button.hotkey).SequenceEqual(new[] { "Cancel", "CmdOptions" })
                && buttons.Select(button => button.text).SequenceEqual(chinese
                    ? new[] { "{{W|Pad-B}} {{y|取消}}" + StatusMark, "{{W|Pad-X}} {{y|长按确认}}" + StatusMark }
                    : new[] { "{{W|Pad-B}} {{y|Cancel}}", "{{W|Pad-X}} {{y|Hold to Accept}}" }),
                "Popup cancellation or hold controls lost their real bindings.");

            var menu = Blank<ModManagerUI>();
            menu.ms1 = Blank<ModScrollerOne>();
            menu.ms1.bottomContextOptions = new List<QudMenuItem> { new QudMenuItem { command = "ModBack", hotkey = "Cancel" } };
            foreach (var device in new[] { ControlManager.InputDeviceType.Keyboard, ControlManager.InputDeviceType.Gamepad })
            {
                ControlManager._activeControllerType = device;
                string button = device == ControlManager.InputDeviceType.Keyboard ? "Esc" : "Pad-B";
                foreach (string source in new[] { "Back", "A mod owns this label" })
                {
                    menu.SetBackButtonText(source);
                    var entry = menu.ms1.bottomContextOptions.Single();
                    string label = chinese && source == "Back" ? "返回" : source;
                    Check(entry.text.Contains(label) && entry.text.Contains(button) && entry.command == "ModBack" && entry.hotkey == "Cancel",
                        "The mod menu changed a custom label, action or live return binding: " + entry.text);
                }
            }

            var skin = Blank<UITextSkin>();
            var left = Blank<LeftSideCategory>();
            left.text = skin;
            left.setData(new HelpDataRow { CategoryId = "Mechanics", Description = chinese ? "游戏机制" : "Mechanics" });
            Check(menuTextCapture == (chinese ? "{{C|游戏机制}}" : "{{C|Mechanics}}"), "The modern handbook showed the internal topic ID.");
            left.setData(new OptionsCategoryRow { CategoryId = "Accessibility", Title = chinese ? "无障碍" : "Accessibility" });
            Check(menuTextCapture == (chinese ? "{{C|无障碍}}" : "{{C|Accessibility}}"), "Modern options showed the internal category ID.");
            left.setData(new HelpDataRow { CategoryId = "Custom ID", Description = "" });
            Check(menuTextCapture == "{{C|Custom ID}}", "A missing topic name lost its original fallback.");

            var keys = Blank<KeybindsScreen>();
            keys.inputTypeText = skin;
            keys.categoryExpanded = new Dictionary<string, bool>();
            keys.menuItems = new List<XRL.UI.Framework.FrameworkDataElement>();
            keys.currentControllerType = ControlManager.InputDeviceType.Keyboard;
            var command = new GameCommand { Category = "Basic Move / Attack", ID = "ExistingId", DisplayText = "Move north" };
            var custom = new GameCommand { Category = "Mod category", ID = "ModId", DisplayText = "A mod command" };
            CommandBindingManager.CategoriesInOrder = new List<string> { command.Category, custom.Category };
            CommandBindingManager.CommandsByCategory = new Dictionary<string, List<GameCommand>> {
                [command.Category] = new List<GameCommand> { command }, [custom.Category] = new List<GameCommand> { custom },
            };
            keys.QueryKeybinds();
            var entries = keys.menuItems.OfType<KeybindDataRow>().ToArray();
            Check(keys.menuItems.OfType<KeybindCategoryRow>().Select(row => row.CategoryDescription).SequenceEqual(
                    new[] { chinese ? "基本移动与攻击" : command.Category, custom.Category })
                && entries.Select(row => row.KeyId).SequenceEqual(new[] { command.ID, custom.ID })
                && entries[0].KeyDescription == (chinese ? "向北移动" : command.DisplayText) && entries[1].KeyDescription == custom.DisplayText
                && entries[0].CategoryId == command.Category && entries[0].Bind1 == "Up" && entries[0].Bind2 == "Num8"
                && entries[1].Bind1 == "Mod-A" && entries[1].SearchWords == "Mod category A mod command"
                && entries[0].SearchWords == "Basic Move / Attack Move north" + (chinese ? " 基本移动与攻击 向北移动" : ""),
                "The native modern keybinding query changed IDs, order, bindings or search: " + string.Join(" / ", entries.Select(row => row.SearchWords)));
        }
        finally
        {
            (GameManager.Instance, ControlManager._activeControllerType, CommandBindingManager.CategoriesInOrder,
                CommandBindingManager.CommandsByCategory) = previous;
            fixture.UnpatchAll(fixture.Id);
        }
        System.Console.WriteLine("Menu labels: classic mouse targets, native hold buttons, both mod-menu bindings, side categories, and modern keybinding rows.");
    }

    private static (string Title, string Message, List<QudMenuItem> Buttons, Action<QudMenuItem> Callback) capturedModNotice;

    private static bool FixtureModNotice(string title, string message, List<QudMenuItem> buttons, Action<QudMenuItem> callback)
    {
        capturedModNotice = (title, message, buttons, callback);
        return false;
    }

    private static bool FixtureTutorialFormatted(string id, bool allBinds, ref string __result)
    {
        __result = id == "FixtureBound" ? (allBinds ? "{{hotkey|F4 / F5}}" : "{{hotkey|F4}}") : "";
        return false;
    }

    private static bool FixtureViewCommandKey(XRL.World.Text.Delegates.VariableContext Context, ref string __result)
    {
        __result = Context.Parameters[0] switch
        {
            "Cancel" => "{{keybind|Esc}}", "CmdLockUnlock" => "{{keybind|L}}", "V Positive" => "{{keybind|PgDown}}",
            "V Negative" => "{{keybind|PgUp}}", "Accept" => "{{keybind|Enter}}", "CmdWalk" => "{{keybind|W}}",
            _ => "{{keybind|Mod key}}",
        };
        return false;
    }

    private static void VerifyReviewHintsAndModNotices(bool chinese)
    {
        var fixture = new Harmony("qud.zh.tutorial-look-and-mod-notices");
        void Bind(MethodBase method, string prefix)
            => fixture.Patch(method, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), prefix));
        var oldCommands = CommandBindingManager.CommandsByID;
        var oldModMap = ModManager.ModMap;
        try
        {
            Bind(AccessTools.DeclaredMethod(typeof(ControlManager), nameof(ControlManager.getCommandInputFormatted)), nameof(FixtureTutorialFormatted));
            Bind(AccessTools.DeclaredMethod(typeof(XRL.World.Text.Delegates.VariableReplacers), "CommandKey"), nameof(FixtureViewCommandKey));
            Bind(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.WaitNewPopupMessage)), nameof(FixtureModNotice));
            var tutorial = Blank<TutorialManager>();
            AccessTools.DeclaredField(typeof(TutorialManager), "keysByLength").SetValue(tutorial,
                new List<string> { "FixtureLongUnknown", "FixtureBound", "FixtureMove" });
            CommandBindingManager.CommandsByID = new Dictionary<string, GameCommand> {
                ["FixtureMove"] = new GameCommand { ID = "FixtureMove", DisplayText = "Move north" },
            };
            string missing = chinese ? "{{hotkey|向北移动 ［未绑定］}}" : "{{hotkey|Move north [Unbound]}}";
            string unknown = chinese ? "{{hotkey|FixtureLongUnknown ［未绑定］}}" : "{{hotkey|FixtureLongUnknown [Unbound]}}";
            Check(tutorial.hotkeyReplace("~FixtureMove | ~FixtureLongUnknown | ~FixtureBound")
                    == missing + " | " + unknown + " | {{hotkey|F4}}"
                && tutorial.hotkeyReplace("%FixtureBound") == "{{hotkey|F4 / F5}}"
                && tutorial.hotkeyReplace("custom ~other") == "custom ~other" && tutorial.hotkeyReplace(null) == null,
                "Tutorial shortcuts changed the native binding selection or fallback: " + tutorial.hotkeyReplace("~FixtureMove"));
            var help = PatchProcessor.GetCurrentInstructions(AccessTools.DeclaredMethod(typeof(HelpRow), nameof(HelpRow.setData)));
            var shared = AccessTools.DeclaredMethod(typeof(UnboundShortcutDisplayPatch), "Format");
            Check(help.Count(op => op.Calls(shared)) == 2 && help.Count(op => op.Calls(
                    AccessTools.DeclaredMethod(typeof(ClassicKeyMappingPatch), nameof(ClassicKeyMappingPatch.Command)))) == 1,
                "The handbook missed the shared fallback for known and unknown shortcuts.");

            var look = PatchProcessor.GetCurrentInstructions(AccessTools.DeclaredMethod(typeof(Look), nameof(Look.ShowLooker)));
            var label = AccessTools.DeclaredMethod(typeof(LookControlLabelsPatch), "Label");
            var frame = AccessTools.DeclaredMethod(typeof(LookControlLabelsPatch), "Frame");
            var hints = look.Select((op, i) => (op, i)).Where(pair => pair.op.Calls(label) || pair.op.Calls(frame))
                .ToDictionary(pair => ((string)look[pair.i - 2].operand)["Look ShowLooker ".Length..],
                    pair => (Call: (MethodInfo)pair.op.operand, Context: (string)look[pair.i - 2].operand, Key: (string)look[pair.i - 1].operand));
            var samples = new[] {
                ("LookNum", "Look [{{C|2}}/{{C|7}}] |", "观察 [{{C|2}}／{{C|7}}] |"),
                ("Look1", "Look |", "查看 |"),
                ("Unlock", "{{keybind|Esc}} | ({{keybind|L}}) {{W|U}}nlock", "{{keybind|Esc}} | ({{keybind|L}}) {{W|解除锁定}}"),
                ("Lock", "{{keybind|Esc}} | ({{keybind|L}}) {{W|L}}ock", "{{keybind|Esc}} | ({{keybind|L}}) {{W|锁定}}"),
                ("ChangeSelection", "| {{keybind|PgDown}}/{{keybind|PgUp}} Change Selection",
                    "| {{keybind|PgDown}}／{{keybind|PgUp}} 切换目标"),
                ("Interact", "| {{keybind|Enter}} Interact", "| {{keybind|Enter}} 互动"),
                ("Walk", "| {{keybind|W}} Walk", "| {{keybind|W}} 走过去"),
                ("ShowNavWeight(Debug)", "| {{hotkey|n}} Show NavWeight", "| {{hotkey|n}} 显示寻路权重"),
                ("ConsoleUI MoreScrollUp", "<MORE - use {{W|PgUp}} to scroll up>", "<按 {{W|PgUp}} 向上查看更多>"),
                ("ConsoleUI MoreScrollDown", "<MORE - use {{W|PgDown}} to scroll down>", "<按 {{W|PgDown}} 向下查看更多>"),
            };
            Check(hints.Count == samples.Length, "The original look interface lost a label or template.");
            foreach (var (cue, english, translated) in samples)
            {
                var data = hints[cue];
                object found = data.Call.Invoke(null, new object[] { data.Context, data.Key });
                string shown = found is ReplaceBuilder builder ? (cue == "LookNum" ? builder.SetArgument("num", 2)
                    .SetArgument("count", 7).ToString() : builder.ToString()) : (string)found;
                Check(shown == (chinese ? translated : english), "A look cue lost its key, count or color: " + cue + " / " + shown);
            }

            var owner = Blank<ModMenuLine>();
            owner.version = Blank<InfoChip>();
            owner.location = Blank<InfoChip>();
            owner.size = Blank<InfoChip>();
            owner.tags = Blank<InfoChip>();
            var chip = PatchProcessor.GetCurrentInstructions(AccessTools.DeclaredMethod(typeof(InfoChip), "Update"));
            Check(chip.Count(op => op.Calls(AccessTools.DeclaredMethod(typeof(ModInfoChipHeadingPatch), "Heading"))) == 1
                && new[] { owner.version, owner.location, owner.size, owner.tags }.All(item => ModInfoChipHeadingPatch.OwnsHeading(owner, item))
                && !ModInfoChipHeadingPatch.OwnsHeading(owner, Blank<InfoChip>()), "The projected mod headings were not confined to the four original fields.");
            foreach (var (stock, translated) in new[] { ("Location:", "位置："), ("Size:", "大小："), ("Tags:", "标签："), ("Version:", "版本：") })
                Check((ClassicInterfaceText.Find("QudL10n.SystemUI.ModInfoHeading", stock) ?? stock) == (chinese ? translated + StatusMark : stock),
                    "The mod information heading lost its archived punctuation: " + stock);

            var selected = Blank<ModInfo>();
            selected.ID = "FixtureMod";
            selected.Manifest = new ModManifest {
                Title = "{{Y|Fixture Mod}}", Dependencies = new Dictionary<string, string> { ["MissingFixture"] = "1.0", ["WrongFixture"] = "1.0" },
                Directories = new[] { new ModDirectory { Dependencies = new Dictionary<string, string> { ["WorkingFixture"] = "1.0", ["InactiveFixture"] = "1.0" } } },
            };
            ModMap("WrongFixture", new XRL.Version(2, 0, 0, 0), true);
            ModMap("WorkingFixture", new XRL.Version(1, 0, 0, 0), true);
            ModMap("InactiveFixture", new XRL.Version(1, 0, 0, 0), false);
            selected.ConfirmDependencies();
            var message = capturedModNotice.Message;
            Check(capturedModNotice.Title == (chinese ? "{{W|依赖项}}" : "{{W|Dependencies}}")
                && capturedModNotice.Buttons == null && message.Contains(selected.DisplayTitle)
                && message.IndexOf("MissingFixture", StringComparison.Ordinal) < message.IndexOf("WrongFixture", StringComparison.Ordinal)
                && message.IndexOf("WorkingFixture", StringComparison.Ordinal) < message.IndexOf("InactiveFixture", StringComparison.Ordinal)
                && new[] { ("R", "MissingFixture", "缺失", ""), ("W", "WrongFixture", "版本不匹配", ""),
                    ("g", "WorkingFixture", "正常" + StatusMark, "OK"), ("R", "InactiveFixture", "无效", "Invalid") }
                    .All(row => message.Split('\n').Any(line => line.StartsWith("{{" + row.Item1 + "|" + row.Item2, StringComparison.Ordinal)
                        && line.Contains("1.0") && line.EndsWith((chinese ? row.Item3 : row.Item4) + "}}", StringComparison.Ordinal))),
                "Mod dependencies lost the title, color, versions or branch order: " + message);
            foreach (var source in new[] { ModSource.Unknown, ModSource.Steam })
            {
                capturedModNotice = default;
                selected.RemoteVersion = XRL.Version.Zero;
                selected.Source = source;
                selected.ConfirmUpdate();
                Check(capturedModNotice.Title == null, "A mod without a remote update showed a notice.");
                selected.RemoteVersion = new XRL.Version(2, 0, 7, 0);
                selected.ConfirmUpdate();
                bool store = source == ModSource.Steam;
                string ask = chinese ? "要下载新版本吗？" + StatusMark : "Do you want to download it?";
                Check(capturedModNotice.Title == (chinese ? "{{W|有可用更新}}" : "{{W|Update Available}}")
                    && capturedModNotice.Message.Contains(selected.DisplayTitle) && capturedModNotice.Message.Contains(selected.RemoteVersion.ToString())
                    && capturedModNotice.Message.EndsWith(ask, StringComparison.Ordinal) == store
                    && (capturedModNotice.Buttons?.Count >= 2) == store, "The native mod update lost its original source gate or version: "
                    + capturedModNotice.Message);
            }
        }
        finally
        {
            CommandBindingManager.CommandsByID = oldCommands;
            ModManager.ModMap = oldModMap;
            capturedModNotice = default;
            fixture.UnpatchAll(fixture.Id);
        }
        System.Console.WriteLine("Tutorial, look and mod notices: original shortcut fallbacks, ten look cues, four dependency states and update gates.");

        void ModMap(string id, XRL.Version version, bool active)
        {
            if (ReferenceEquals(ModManager.ModMap, oldModMap))
                ModManager.ModMap = new Dictionary<string, ModInfo>();
            var mod = Blank<ModInfo>();
            mod.ID = id;
            mod.Active = active;
            mod.Manifest = new ModManifest { Version = version };
            ModManager.ModMap.Add(id, mod);
        }
    }

    private static (string Title, string Intro, string Spacing, string[] Options) restoreKeymapChoices;

    private static void VerifyManualXml(bool chinese, string gameData, string staged)
    {
        string original = Path.Combine(gameData, "Manual.xml");
        string overlay = Path.Combine(staged, "Manual.zh.xml");
        var reviewed = XElement.Load(overlay);
        Check((string)reviewed.Attribute("Lang") == "zh" && reviewed.Name == "help", "The staged manual has the wrong language or root.");
        var expected = chinese ? reviewed : XElement.Load(original);
        var topics = expected.Elements("topic").ToArray();
        var roots = (Dictionary<string, List<DataFile>>)AccessTools.Field(typeof(DataManager), "XMLFilesByRoot").GetValue(null);
        bool hadManual = roots.TryGetValue("help", out var previous);
        try
        {
            roots["help"] = new List<DataFile> { new DataFile { Path = original } };
            if (chinese)
                roots["help"].Add(new DataFile { Path = overlay });
            var handbook = new XRLManual(null);
            Check(handbook.Page.Select(page => page.Topic).SequenceEqual(topics.Select(topic => (string)topic.Attribute("name"))),
                "The original handbook loader changed the order or IDs.");
            using var input = TextBuilder.Get();
            using var lines = TextBuilder.Get();
            foreach (var topic in topics)
            {
                string id = (string)topic.Attribute("name");
                var page = handbook.Pages[id];
                input.Clear();
                lines.Clear();
                topic.Value.Replace("\r", "").StartReplace().AppendTo(input);
                TextBlock.ParseSpan(input.AsSpan(), lines, 80, 99999);
                Check(page.DisplayTopic == ((string)topic.Attribute("DisplayName") ?? id) && page.Data == lines.ToString(),
                    "The handbook loader missed a title or body: " + id + " / " + page.DisplayTopic + " / " + (page.Data == lines.ToString()));
            }
        }
        finally
        {
            if (hadManual)
                roots["help"] = previous;
            else
                roots.Remove("help");
        }
        System.Console.WriteLine("Handbook data: the original XML loader selected all 12 titles and rendered bodies in stock topic order.");
    }

    private static bool RestoreKeymapPlatform(ref CapabilityManager.PlatformClassification __result)
    {
        __result = CapabilityManager.PlatformClassification.PC;
        return false;
    }

    private static bool CaptureRestoreKeymap(string Title, string Intro, string SpacingText,
        IReadOnlyList<string> Options, ref Task<int> __result)
    {
        restoreKeymapChoices = (Title, Intro, SpacingText, Options.ToArray());
        __result = Task.FromResult(-1);
        return false;
    }

    private static bool ManualBinding(string id, bool mapGlyphs, ref string __result)
    {
        if (id is not ("Accept" or "Cancel"))
            return true;
        Check(!mapGlyphs, "The original help index changed its binding lookup mode.");
        __result = id == "Accept" ? "Pad-A" : "Pad-B";
        return false;
    }

    private static void VerifyManualAndControlPrompts(bool chinese, Dictionary<string, string> topics)
    {
        var help = Blank<XRLManual>();
        var buffer = ScreenBuffer.create(80, 25);
        var page = AccessTools.DeclaredMethod(typeof(XRLManual), "RenderPage");
        var index = AccessTools.DeclaredMethod(typeof(XRLManual), "RenderIndex");
        AccessTools.DeclaredField(typeof(XRLManual), "Buffer").SetValue(help, buffer);
        help.Pages = topics.Keys.Append("Custom topic").ToDictionary(name => name, name => new XRLManualPage("Fixture body") { Topic = name });
        string At(int x, int y, int count) => new string(Enumerable.Range(x, count).Select(column => buffer[column, y].Char).ToArray());
        void Expect(int x, int y, string expected)
            => Check(At(x, y, expected.Length) == expected, "Wrong manual text at " + x + "," + y + ": " + At(x, y, expected.Length));
        string Title(string name) => chinese && topics.TryGetValue(name, out string text)
            ? NativeParameterReplacers.StripRoundMarks(text) : name;
        var fixture = new Harmony("hallelujahjeff.qud.zh.manual-control.fixture");
        void Hook(MethodBase method, string name) => fixture.Patch(method,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), name)));
        var device = ControlManager._activeControllerType;
        try
        {
            Hook(AccessTools.DeclaredMethod(typeof(ControlManager), nameof(ControlManager.getCommandInputDescription)), nameof(ManualBinding));
            foreach (var topic in help.Pages.Keys)
            {
                buffer.Clear();
                page.Invoke(help, new object[] { topic, 0 });
                Expect(2, 0, "[ " + Title(topic) + " ]");
                Expect(2, 1, "Fixture body");
                Expect(45, 24, chinese ? " [5 或 Enter] 返回目录 " : " [5 or Enter] Back to Index ");
            }
            foreach (var input in new[] { ControlManager.InputDeviceType.Keyboard, ControlManager.InputDeviceType.Gamepad })
            {
                buffer.Clear();
                ControlManager._activeControllerType = input;
                index.Invoke(help, new object[] { 1 });
                Expect(2, 0, chinese ? "[ 帮助目录 ]" : "[ Help Index ]");
                int row = 2;
                foreach (string name in help.Pages.Keys)
                    Expect(2, row++, Title(name));
                bool gamepad = input == ControlManager.InputDeviceType.Gamepad;
                Expect(45, 24, gamepad ? chinese ? " [Pad-A] 选择主题 " : " [Pad-A] Select Topic "
                    : chinese ? " [> 或 Enter] 选择主题 " : " [> or Enter] Select Topic ");
                Expect(15, 24, gamepad ? chinese ? " [Pad-B] 退出帮助 " : " [Pad-B] Exit Help "
                    : chinese ? " [5] 退出帮助 " : " [5] Exit Help ");
            }

            Hook(AccessTools.DeclaredMethod(typeof(CapabilityManager), nameof(CapabilityManager.CurrentPlatformClassification)), nameof(RestoreKeymapPlatform));
            Hook(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.PickOptionAsync)), nameof(CaptureRestoreKeymap));
            var map = CommandBindingManager.CurrentMap;
            CommandBindingManager.RestoreDefaults().GetAwaiter().GetResult();
            Check(restoreKeymapChoices.Title == (chinese ? "选择默认键位方案" : "Selected Bind Set")
                && restoreKeymapChoices.Intro == null && restoreKeymapChoices.Spacing == ""
                && restoreKeymapChoices.Options.SequenceEqual(chinese ? new[] { "标准键位", "HJKL 移动键" } : new[] { "Normal", "HJKL" })
                && ReferenceEquals(map, CommandBindingManager.CurrentMap), "Restoring defaults changed option order, labels or the cancellation branch.");
        }
        finally
        {
            ControlManager._activeControllerType = device;
            fixture.UnpatchAll(fixture.Id);
        }

        var classic = typeof(ClassicConversationControlsPatch);
        var more = AccessTools.DeclaredMethod(classic, "More");
        var trade = AccessTools.DeclaredMethod(classic, "Trade");
        var conversation = typeof(ConversationUI);
        Check(PatchProcessor.GetCurrentInstructions(AccessTools.DeclaredMethod(conversation, nameof(ConversationUI.RenderClassic)))
                .Count(op => op.Calls(more)) == 2
            && PatchProcessor.GetCurrentInstructions(AccessTools.DeclaredMethod(conversation, nameof(ConversationUI.RenderBox)))
                .Count(op => op.Calls(trade)) == 1, "The conversation scroll or trade drawing locations changed.");
        const string moreSource = "{{W|<more...>}}";
        Check((string)more.Invoke(null, new object[] { moreSource }) == (chinese ? "{{W|〈还有内容〉}}" + StatusMark : moreSource),
            "Wrong scroll label or white markup.");
        foreach (string binding in new[] { "Tab", "Ctrl+T" })
            Check((string)trade.Invoke(null, new object[] { " {{keybind|", binding, "}} - Trade " })
                == " {{keybind|" + binding + (chinese ? "}} 交易 " : "}} - Trade "), "Wrong rendered conversation trade binding.");
        System.Console.WriteLine("Help and controls: 12 stock topics, custom title, keyboard/gamepad index, original keymap cancellation, and conversation bindings.");
    }

    private static void VerifyFactionScreens(bool chinese, XRLGame game)
    {
        var table = AccessTools.Field(typeof(Factions), "FactionTable");
        var list = AccessTools.Field(typeof(Factions), "FactionList");
        object oldList = list.GetValue(null);
        var old = (GameManager.Instance, Popup._TextConsole, TextConsole.ScrapBuffer, table.GetValue(null),
            game.PlayerReputation, game.sultanHistory, game.Player._Body, game.GetStringGameState("EndType"));
        var boolSettings = AccessTools.Field(typeof(GlobalConfig), "BoolSettings");
        var stringSettings = AccessTools.Field(typeof(GlobalConfig), "StringSettings");
        var oldSettings = (boolSettings.GetValue(null), stringSettings.GetValue(null));
        var oldGenders = Gender.Genders;
        var fixture = new Harmony("qud.zh.classic-faction-fixture");
        void Bind(MethodBase method, string prefix) => fixture.Patch(method, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), prefix));
        var player = new GameObject { Render = new Render { DisplayName = "Faction fixture player" }, GenderName = "neuter", PronounSetName = "" };
        GC.SuppressFinalize(player);
        player.SetBlueprint(new GameObjectBlueprint { Name = "FactionScreenFixture", Tags = new Dictionary<string, string>() });
        try
        {
            game.Player._Body = player;
            Gender.Genders = new StringMap<Gender> { ["neuter"] = new Gender("neuter", _PossessiveAdjective: "its") };
            boolSettings.SetValue(null, new Dictionary<string, bool>());
            stringSettings.SetValue(null, new Dictionary<string, string>());
            game.PlayerReputation = new Reputation();
            game.sultanHistory = new History(7);
            GameManager.Instance = Blank<GameManager>();
            Popup._TextConsole = Blank<TextConsole>();
            TextConsole.ScrapBuffer = ScreenBuffer.create(80, 25);
            Bind(AccessTools.Method(typeof(GameManager), nameof(GameManager.PushGameView)), nameof(JournalControlsPush));
            Bind(AccessTools.Method(typeof(GameManager), nameof(GameManager.PopGameView)), nameof(JournalControlsPop));
            Bind(AccessTools.Method(typeof(Keyboard), nameof(Keyboard.getvk)), nameof(JournalControlsInput));
            Bind(AccessTools.PropertyGetter(typeof(ControlManager), nameof(ControlManager.activeControllerType)), nameof(JournalControlsDevice));
            Bind(AccessTools.Method(typeof(ControlManager), nameof(ControlManager.getCommandInputDescription)), nameof(JournalControlsBinding));
            Bind(AccessTools.Method(typeof(TextConsole), nameof(TextConsole.DrawBuffer)), nameof(SkipConsumedUi));
            Bind(AccessTools.Method(typeof(ScreenBuffer), nameof(ScreenBuffer.Write),
                new[] { typeof(string), typeof(bool), typeof(bool), typeof(bool), typeof(List<string>), typeof(int) }), nameof(JournalControlsWrite));

            var main = new Faction("Barathrumites", DisplayName: "Tinkers' Guild") { FormatWithArticle = true };
            var hidden = new Faction("FixtureHidden", Visibility: false, DisplayName: "Hidden faction");
            var factions = new Dictionary<string, Faction> { [main.Name] = main, [hidden.Name] = hidden };
            var orderedFactions = new List<Faction> { main, hidden };
            table.SetValue(null, factions);
            list.SetValue(null, orderedFactions);
            var interest = new FactionInterest { Tags = "tech" };
            main.Interests.Add(interest);
            game.PlayerReputation.ReputationValues[main.Name] = 124;
            game.SetStringGameState("EndType", "");
            Check(main.DisplayName == main._DisplayName, "A faction outside the ending gained an alternate name.");
            game.SetStringGameState("EndType", "Launch");
            string mainName = chinese ? "工匠公会" : "Tinkers' Guild";
            Check(main.DisplayName == "Tinkers' Guild" && main._DisplayName == "Tinkers' Guild" && main.Name == "Barathrumites"
                && Factions.GetByDisplayName("Tinkers' Guild") == main,
                "Generated coda name changed identity or saved text.");
            string formatted = main.GetFormattedName();
            Check(formatted == (chinese ? mainName : "the " + mainName), "Faction article persisted in Chinese: " + formatted);
            string point = FactionsScreen.FormatFactionReputation(main.Name);
            Check(point == "{{" + Reputation.GetColor(124) + "|  124}}", "The fixed-width reputation color or value changed.");
            var display = new FactionsLineData().set(main.Name, formatted, null, false);
            Check(display.id == main.Name && display.name == main.DisplayName && display.label == formatted
                && display.rep == 124 && !display.expanded && display.searchText.Contains(interest.GetDescription(main).ToLowerInvariant()),
                "The modern row lost its name, value, search term or collapsed state.");

            var screen = new FactionsScreen();
            Check(screen.GetHeaderMessage() == null && screen.IsRelevant(), "An ordinary player acquired the waking dream warning.");
            var dreaming = new WakingDream { Object = player };
            player.Effects.Add(dreaming);
            Check(screen.GetHeaderMessage() == (chinese
                    ? "{{C|前世的声望已成往事，如今与你无关。}}" + StatusMark
                    : "{{C|The reputations of your former life are a mere memory and no longer relevant.}}")
                && !screen.IsRelevant(), "The waking dream warning or its relevance gate changed.");
            player.Effects.Remove(dreaming);
            foreach (bool gamepad in new[] { false, true })
            {
                journalControls = new JournalControlsFixture { View = "Factions",
                    Device = gamepad ? ControlManager.InputDeviceType.Gamepad : ControlManager.InputDeviceType.Keyboard };
                journalControls.Keys.Enqueue(gamepad ? Keys.NumPad9 : Keys.NumPad7);
                Check(screen.Show(player) == (gamepad ? ScreenReturn.Next : ScreenReturn.Previous)
                    && journalControls.Pushes == 1 && journalControls.Pops == 1 && journalControls.Keys.Count == 0,
                    "Original reputation navigation or view stack changed.");
                string left = gamepad ? "LB" : "7", right = gamepad ? "RB" : "9";
                string footer = "< {{W|" + left + "}} " + (chinese ? "装备 | 任务" : "Equipment | Quests") + " {{W|" + right + "}} >";
                string cancel = chinese ? " {{W|ESC}} 退出 " : " {{W|ESC}} to exit ";
                var labels = chinese ? new[] { "[ {{W|声望}} ]", "{{W|派系}}", "{{W|声望}}" }
                    : new[] { "[ {{W|Reputation}} ]", "{{W|Faction}}", "{{W|Reputation}}" };
                var writes = journalControls.Writes;
                Check(labels.Append(footer).Append(cancel).Append(point).All(writes.Contains)
                    && writes.Any(write => write.Contains(mainName)) && writes.All(write => !write.Contains(hidden.DisplayName)),
                    "The original reputation screen lost a binding, caption, visible faction or color: " + string.Join(" / ", writes));
            }

            var sultan = game.sultanHistory.CreateEntity("faction-fixture-sultan", 0);
            sultan.ApplyEvent(new SetEntityProperties(new Dictionary<string, string> {
                ["isCandidate"] = "true", ["period"] = "1", ["name"] = "伊沙尔", ["nameRoot"] = "伊沙尔",
                ["cultName"] = "Cult of 伊沙尔",
            }, new Dictionary<string, string> { ["cognomen"] = "the 守誓者" }));
            var cult = new Faction("SultanCult1");
            string rawCult = "Cult of 伊沙尔";
            game.SetStringGameState("CultDisplayName_SultanCult1", rawCult);
            Check(cult.GetFormattedName() == (chinese ? "伊沙尔教团" : rawCult) && cult.DisplayName == rawCult,
                "Original sultan cult name did not retain its saved identity.");
            string colorName = "=faction.the.name#color=".StartReplace().SetArgument("faction", cult)
                .SetArgument("color", "C").ToString();
            string colorExpected = Strings._T("Faction Delegate faction.the.name#color", "=withArticle.if:the= =displayName|color#color=")
                .SetArgument("displayName", chinese ? "伊沙尔教团" : rawCult).SetArgument("withArticle", cult.FormatWithArticle)
                .SetArgument("color", "C").ToString();
            Check(colorName == colorExpected && cult.DisplayName == rawCult,
                "The original colored faction variable lost its article, color or stored name: " + colorName + " / " + colorExpected);
            Console.WriteLine("Colored faction names: native variable, article, color and stored identity.");
            factions.Add(cult.Name, cult);
            orderedFactions.Add(cult);
            var reputations = game.PlayerReputation.ReputationValues;
            float initialReputation = reputations[main.Name];
            try
            {
                reputations[hidden.Name] = -900;
                reputations[main.Name] = -800;
                reputations[cult.Name] = -700;
                string displayed = chinese ? "伊沙尔教团" : rawCult;
                Check(Factions.GetSecondMostHated(true) == cult && Factions.GetSecondMostHated(false) == main
                    && XRL.World.Text.Delegates.FactionReplacers.MostSecondHatedFactionName(null) == displayed
                    && "=secondMostHatedFaction.name=".StartReplace().ToString() == displayed
                    && "=secondMostHatedFaction.t=".StartReplace().ToString() == displayed
                    && cult.DisplayName == rawCult,
                    "The second-most-hated faction token changed its ranking, visibility or stored name.");
            }
            finally
            {
                reputations[main.Name] = initialReputation;
                reputations.Remove(hidden.Name);
                reputations.Remove(cult.Name);
            }
            Console.WriteLine("Second hostile faction: original reputation ranking, visibility, both title tokens and stored name.");
            VerifyDialogueFactionRoles(chinese, cult, main, hidden);
            VerifyTombPilgrim(chinese, game, sultan.GetCurrentSnapshot());
            string adherent = XRL.Language.Grammar.GetWordRoot("伊沙尔") + "ian";
            foreach (var (source, suffix, translated) in new[] {
                ("Church of the 守誓者", "0", "尊奉守誓者的教会"),
                ("守誓者 Church", "0", "守誓者之教会"),
                (adherent + " Society", "0", "伊沙尔结社"),
                (new XRL.Language.TranslatorEnglish().Ordinal(2) + " " + adherent + " Clan", "2", "伊沙尔氏族第2支"),
            })
            {
                sultan.ApplyEvent(new SetEntityProperties(new Dictionary<string, string> { ["cultName"] = source, ["suffix"] = suffix },
                    new Dictionary<string, string>()));
                game.SetStringGameState("CultDisplayName_SultanCult1", source);
                Check(cult.GetFormattedName() == (chinese ? translated : source) && cult.DisplayName == source,
                    "A generated cult form changed its canonical name or dropped a name component: " + cult.GetFormattedName());
            }
            game.SetStringGameState("CultDisplayName_SultanCult1", "Cult of Another name");
            Check(cult.GetFormattedName() == "Cult of Another name", "An unverified faction name was translated.");
            var village = game.sultanHistory.CreateEntity("faction-fixture-village", 0);
            village.ApplyEvent(new SetEntityProperties(new Dictionary<string, string> { ["name"] = "雾岬", ["type"] = "village" },
                new Dictionary<string, string>()));
            var community = new Faction("villagers of 雾岬") { EntityID = village.id,
                IntProperties = new Dictionary<string, int> { ["Village"] = 1 } };
            Check(community.GetFormattedName() == (chinese ? "雾岬的村民" : community.Name) && community.DisplayName == community.Name,
                "The generated village faction lost its history-backed display or identity.");

            string language = XRL.Language.LanguageLoader.ActiveLanguage;
            string cached = interest.GetDescription(main);
            interest.Tags = "book";
            Check(interest.GetDescription(main) == cached, "Faction interest was regenerated within the same language.");
            try
            {
                Options.Bag.SetValue("Language", chinese ? "en" : "zh", false);
                string changed = interest.GetDescription(main);
                Check(changed == interest.GenerateDescription(main) && changed != cached, "A language switch reused old faction interest text.");
                interest.Description = "Player-provided faction interest";
                Check(interest.GetDescription(main) == interest.Description, "A supplied faction interest description changed.");
            }
            finally
            {
                Options.Bag.SetValue("Language", language, false);
            }
            foreach (var (scope, stock, zh) in new[] {
                ("Character Status Screen Tab Name (Long)", "Reputation", "声望"),
                ("FactionsStatusScreen sort options", "Sort Options", "排序选项"),
                ("FactionStatusScreen SortMode Title", "Sort by", "排序方式"),
                ("FactionStatusScreen sort mode name highrep", "Highest Reputation", "声望最高"),
                ("FactionStatusScreen sort mode name lowrep", "Lowest Reputation", "声望最低"),
                ("FactionStatusScreen sort mode name alphabetical", "Alphabetical", "按字母"),
            })
                Check(Strings._S(scope, stock) == (chinese ? zh : stock), "A native modern reputation label lost its language resource: " + stock);
            var lineControls = PatchProcessor.GetOriginalInstructions(AccessTools.Method(typeof(FactionsLine), nameof(FactionsLine.SetupContexts)));
            var pageControls = PatchProcessor.GetOriginalInstructions(AccessTools.Method(typeof(FactionsStatusScreen), nameof(FactionsStatusScreen.ShowScreen)));
            foreach (var (property, value, zh, en, code) in new[] {
                (nameof(CommonUIStrings.MenuOptionExpand), CommonUIStrings.MenuOptionExpand, "展开", "Expand", lineControls),
                (nameof(CommonUIStrings.MenuOptionCollapse), CommonUIStrings.MenuOptionCollapse, "折叠", "Collapse", lineControls),
                (nameof(CommonUIStrings.MenuOptionsExpandAll), CommonUIStrings.MenuOptionsExpandAll, "全部展开", "Expand All", pageControls),
                (nameof(CommonUIStrings.MenuOptionCollapseAll), CommonUIStrings.MenuOptionCollapseAll, "全部折叠", "Collapse All", pageControls),
                (nameof(CommonUIStrings.MenuOptionFilter), CommonUIStrings.MenuOptionFilter, "筛选", "Filter", pageControls),
            })
                Check(value == (chinese ? zh : en) && code.Any(op => op.Calls(AccessTools.PropertyGetter(typeof(CommonUIStrings), property))),
                    "A modern faction control lost its original localized binding: " + property);
            VerifyReputationNotices(chinese, game, main, hidden);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            (GameManager.Instance, Popup._TextConsole, TextConsole.ScrapBuffer) = (old.Item1, old.Item2, old.Item3);
            table.SetValue(null, old.Item4);
            list.SetValue(null, oldList);
            Gender.Genders = oldGenders;
            boolSettings.SetValue(null, oldSettings.Item1);
            stringSettings.SetValue(null, oldSettings.Item2);
            (game.PlayerReputation, game.sultanHistory, game.Player._Body) = (old.Item5, old.Item6, old.Item7);
            game.SetStringGameState("EndType", old.Item8);
            journalControls = null;
        }
        Console.WriteLine("Factions: native classic keyboard/controller, modern row and sort labels, dream warning, history-backed names and language cache.");
    }

    private static void VerifyTombPilgrim(bool chinese, XRLGame game, HistoricEntitySnapshot snapshot)
    {
        const string plain = "{{G|青衣守卫}}";
        const string rewrite = "An independently renamed pilgrim";
        const string greetingStart = "\n\nTread in peace at the tomb of ";
        var pilgrim = CookbookObject("Tomb pilgrim fixture", plain);
        var script = pilgrim.RequirePart<ConversationScript>();
        var old = (ConversationUI.CurrentConversation, Stat.Rand, Stat.Rnd, Stat.Rnd4, PronounSet.EnableConversationalExchange);
        try
        {
            snapshot.listProperties["cognomen"] = new List<string> { "{{Y|守誓者}}", "{{Y|护碑者}}" };
            Stat.Rand = new Random(246);
            Stat.Rnd = new Random(357);
            Stat.Rnd4 = new Random(468);
            string chosen = QudHistoryHelpers.GetRandomCognomen(snapshot);
            var next = (Stat.Rand.Next(), Stat.Rnd.Next(), Stat.Rnd4.Next());
            Stat.Rand = new Random(246);
            Stat.Rnd = new Random(357);
            Stat.Rnd4 = new Random(468);
            TombCultistTemplate.Apply(pilgrim, snapshot);
            string raw = plain + " and death pilgrim of the {{Y|Cult of 伊沙尔}}";
            Check(pilgrim.Render.DisplayName == raw && script.Append == greetingStart + chosen + "."
                && next == (Stat.Rand.Next(), Stat.Rnd.Next(), Stat.Rnd4.Next()),
                "The tomb generator changed its template, chosen cognomen or RNG sequence.");
            string alleged = GetDisplayNameEvent.GetFor(pilgrim, raw, AsIfKnown: true, NoConfusion: true);
            string sort = GetDisplayNameEvent.GetFor(pilgrim, raw, AsIfKnown: true, NoConfusion: true, ForSort: true);
            Check(alleged == (chinese ? plain + "，{{Y|伊沙尔教团}}的死亡朝圣者" + StatusMark : raw) && sort == raw,
                "The tomb pilgrim name lost its original identity, color or cult name: " + alleged + " / " + sort);
            pilgrim.DisplayName = rewrite;
            Check(GetDisplayNameEvent.GetFor(pilgrim, rewrite, AsIfKnown: true, NoConfusion: true) == rewrite,
                "A later author-supplied pilgrim name was projected.");
            PronounSet.EnableConversationalExchange = false;
            foreach (string text in new[] { script.Append, "\n\nAuthored greeting." })
            {
                script.Append = text;
                ConversationUI.CurrentConversation = new Conversation();
                script.HandleEvent(new BeginConversationEvent { Actor = game.Player._Body, SpeakingWith = pilgrim });
                string displayed = ConversationUI.CurrentConversation.Parts.OfType<XRL.World.Conversations.Parts.TextInsert>().Single().Text;
                Check(displayed == (chinese && text.StartsWith(greetingStart, StringComparison.Ordinal)
                    ? "\n\n请安然造访" + chosen + "的陵墓。" + StatusMark : text) && script.Append == text,
                    "The tomb greeting lost the chosen name, color, paragraph break or authored fallback: " + displayed);
            }
            Console.WriteLine("Tomb pilgrims: native name and conversation insertion, chosen cognomen, color, sort and RNG.");
        }
        finally
        {
            (ConversationUI.CurrentConversation, Stat.Rand, Stat.Rnd, Stat.Rnd4, PronounSet.EnableConversationalExchange) = old;
        }
    }

    private static void VerifyDialogueFactionRoles(bool chinese, Faction cult, Faction visible, Faction hidden)
    {
        GameObject Creature(string id)
        {
            var actor = CookbookObject(id, chinese ? "乌尔希布" : "urshiib");
            actor.GenderName = "neuter";
            actor.GetBlueprint().Parts = new Dictionary<string, GamePartBlueprint> {
                ["Render"] = new GamePartBlueprint("Render") { Parameters = new Dictionary<string, string> {
                    ["DisplayName"] = actor.Render.DisplayName,
                } },
            };
            actor.GetBlueprint().Tags = new Dictionary<string, string>();
            actor.Brain = new Brain { ParentObject = actor };
            actor.Physics = new Physics { ParentObject = actor };
            return actor;
        }
        var member = Creature("Cult member fixture");
        var args = new SultanDungeonArgs { cultFaction = cult.Name, cultName = cult.DisplayName };
        foreach (Action<GameObject, SultanDungeonArgs> enroll in new Action<GameObject, SultanDungeonArgs>[] {
            new SultanDungeon().EnrollInCult, new AgolgotColumn().EnrollInCult,
        })
        {
            enroll(member, args);
            var roles = member.GetPart<SocialRoles>();
            string raw = "member of the " + cult.DisplayName;
            Check(roles.RoleList.SequenceEqual(new[] { raw }) && member.Brain.Allegiance[cult.Name] == 100,
                "The native cult enrollment changed the stored role or membership.");
            var display = new GetDisplayNameEvent { Object = member };
            roles.HandleEvent(display);
            Check(display.DB.Titles.Single() == raw
                && ArchiveNameProjection.CaptureGroup(display.DB)?.Names.Single() == (chinese ? "伊沙尔教团的成员" + StatusMark : null),
                "The cult member role retained a partial translation: " + display.DB.Titles.Single());
        }
        var originalLeader = AccessTools.DeclaredMethod(typeof(SultanDungeon), "LeaderOfDisplayString");
        var zone = AccessTools.DeclaredMethod(typeof(SultanDungeon), nameof(SultanDungeon.BuildZoneFromArgs));
        Check(PatchProcessor.GetOriginalInstructions(zone).Any(op => op.Calls(originalLeader)),
            "Sultan dungeon no longer uses the tested leader construction.");
        var memberRoles = member.GetPart<SocialRoles>();
        memberRoles.RemoveRole(memberRoles.RoleList.Single());
        memberRoles = member.RequirePart<SocialRoles>();
        string rawLeader = (string)originalLeader.Invoke(null, new object[] { member, cult.DisplayName });
        memberRoles.RequireRole(rawLeader);
        foreach (bool sort in new[] { false, true })
        {
            var display = new GetDisplayNameEvent { Object = member, ForSort = sort };
            memberRoles.HandleEvent(display);
            Check(rawLeader == "{{W|leader of the Cult of 伊沙尔}}" && display.DB.Titles.Single() == rawLeader
                && ArchiveNameProjection.CaptureGroup(display.DB)?.Names.Single() == (chinese && !sort ? "{{W|伊沙尔教团的首领}}" + StatusMark : null),
                "The native leader display lost its color, argument or original sort value: " + display.DB.Titles.Single());
        }
        var adjectives = new DisplayNameFactionAdjective { Faction = cult.Name, FactionAdjective = "Barathrumite",
            NonFactionAdjective = "urshiib", EvenIfProperName = true, OrderAdjust = 117 };
        foreach (bool belonging in new[] { true, false })
        foreach (bool sort in new[] { false, true })
        {
            var actor = belonging ? member : Creature("Nonmember fixture");
            var display = new GetDisplayNameEvent { Object = actor, ForSort = sort };
            adjectives.HandleEvent(display);
            string expected = chinese && !sort ? (belonging ? "巴拉瑟姆人" : "乌尔希布") + StatusMark
                : (belonging ? adjectives.FactionAdjective : adjectives.NonFactionAdjective);
            Check(display.DB.TryGetValue(expected, out int order) && order == DescriptionBuilder.ORDER_ADJECTIVE + adjectives.OrderAdjust,
                "A faction adjective missed its original branch or order: " + string.Join(", ", display.DB.Keys));
        }
        foreach (bool named in new[] { false, true })
        {
            var actor = Creature("Pariah fixture");
            actor.HasProperName = named;
            Pariah.MakePariah(actor);
            var roles = actor.GetPart<SocialRoles>();
            const string unnamed = "pariah to =pronouns.possessive= people";
            string species = actor.GetBlueprint().DisplayName();
            var display = new GetDisplayNameEvent { Object = actor };
            roles.HandleEvent(display);
            string rawTitle = named ? XRL.Language.Grammar.MakeTitleCase(species) + " Pariah" : GameText.VariableReplace(unnamed, actor);
            string expected = !chinese ? null : named ? species + "·离群者" + StatusMark : "遭族人放逐" + StatusMark;
            Check(actor.Brain.Allegiance["Pariahs"] == 100 && display.DB.Titles.Single() == rawTitle
                && ArchiveNameProjection.CaptureGroup(display.DB)?.Names.Single() == expected,
                "A named or unnamed pariah lost its latent role, faction or display: " + display.DB.Titles.Single());
        }
        var companion = new HiredGuard { ParentObject = member, CompanionOf = member, Honorific = "domesticated", Title = "hired guard" };
        foreach (bool sort in new[] { false, true })
        {
            var display = new GetDisplayNameEvent { Object = member, AsIfKnown = true, ForSort = sort };
            companion.HandleEvent(display);
            Check(display.DB.ContainsKey(chinese && !sort ? "被驯役的" + StatusMark : companion.Honorific)
                && display.DB.Titles.Single() == companion.Title
                && companion.Title == "hired guard", "A bonded companion lost its title, honorific or sort value: "
                + string.Join(", ", display.DB.Keys) + " / " + string.Join(", ", display.DB.Titles ?? new List<string>()));
            display.DB.AddBase(member.DisplayNameBase);
            display.DB.Resolve();
            Check(display.DB.ToString().Contains(chinese && !sort ? "受雇护卫" + StatusMark : companion.Title, StringComparison.Ordinal),
                "The final bonded companion name lost its title: " + display.DB);
        }
        var givesRep = new GivesRep { ParentObject = member };
        const string knownReason = "=pronouns.possessive= queer appearance";
        const string confidential = "some reason =pronouns.subjective= won't share";
        string[] dispositions = { "love", "friend", "dislike", "hate" };
        givesRep.relatedFactions.AddRange(dispositions.Select(disposition => new FriendorFoe(visible.Name, disposition, knownReason)));
        givesRep.relatedFactions.Add(new FriendorFoe(hidden.Name, "love", "Hidden fixture reason"));
        givesRep.relatedFactions.Add(new FriendorFoe(visible.Name, "friend", "Custom fixture reason"));
        givesRep.relatedFactions.Add(new FriendorFoe(visible.Name, "friend", confidential));
        bool oldDebug = Options.GivesRepShowsCurrentRep;
        try
        {
            foreach (bool debug in new[] { false, true })
            {
                Options.GivesRepShowsCurrentRep = debug;
                using var description = TextBuilder.Get();
                givesRep.AppendReputationDescription(description);
                string text = description.ToString();
                string[] reasons = text.Split('\n').Where(line => line.Contains(chinese ? "打扮与众不同" : knownReason)).ToArray();
                Check(reasons.Length == 4 && reasons.All(line => line.EndsWith(chinese ? "。" + StatusMark : "."))
                    && reasons.All(line => line.Contains(debug ? "{{K|(124)}}" : "{{C|"))
                    && text.Contains(chinese ? "某个始终不愿透露的缘故" : confidential)
                    && text.Contains("Custom fixture reason") && !text.Contains("Hidden fixture reason")
                    && givesRep.relatedFactions[0].reason == knownReason,
                    "Original reputation lines lost a reason, an optional value, order or hidden-faction filter: " + text);
            }
        }
        finally { Options.GivesRepShowsCurrentRep = oldDebug; }
        var buildAsterisk = AccessTools.DeclaredMethod(typeof(PointedAsteriskBuilder), "BuildAsteriskName");
        Check(PatchProcessor.GetOriginalInstructions(AccessTools.DeclaredMethod(typeof(PointedAsteriskBuilder), nameof(PointedAsteriskBuilder.BuildAsterisk)))
            .Any(op => op.Calls(buildAsterisk)), "The Landing Pads reward no longer uses the tested name builder.");
        foreach (var (name, shown, color, points, article) in new[] {
            ("Joppa", "乔帕", "g", 3, false), (cult.DisplayName, cult.DisplayName, "Y", 10, true),
            ("Named mod village", "Named mod village", "C", 5, false),
        })
        {
            var data = new PointedAsteriskBuilder.FactionData { Name = name, Color = color, Article = article };
            string actual = (string)buildAsterisk.Invoke(null, new object[] { "FixtureFaction", points, data });
            string expected = chinese ? "{{" + color + "|" + shown + "}}的" + points + "角星号" + StatusMark
                : points + "-pointed asterisk of " + (article ? "the " : "") + "{{" + color + "|" + name + "}}";
            Check(actual == expected && data.Name == name && data.Color == color && data.Article == article,
                "The native asterisk name lost the faction name, point count, article or color: " + actual);
        }
        System.Console.WriteLine("Faction roles and reputation: native membership, leader color, companion and pariah titles, adjectives and four relations.");
    }

    private static void VerifyReputationNotices(bool chinese, XRLGame game, Faction faction, Faction hidden)
    {
        var rep = game.PlayerReputation;
        var actor = game.Player._Body;
        var previousRandom = Stat.Rnd;
        const string shrine = "FixtureShrine";
        const string shrineName = "the {{Y|长老}}〔本轮〕";
        const string mark = "〔第2轮〕";
        string name = faction.GetFormattedName();
        try
        {
            game.Player._Body = null;
            lastPopup = null;
            rep.SetFactionRank(faction.Name, "fixture apprentice");
            Check(lastPopup == null && rep.FactionRanks[faction.Name] == "fixture apprentice",
                "Silent faction promotion did not retain its rank without output.");
            rep.SetFactionRank(faction.Name, "fixture apprentice", Message: true, Capitalize: false);
            Check(rep.FactionRanks[faction.Name] == "fixture apprentice" && lastPopup == (chinese
                ? "你在{{C|" + name + "}}的阶位升为fixture apprentice。" + mark
                : "You are promoted to the " + Faction.GetRankTerm(faction.Name) + " of fixture apprentice."),
                "Faction promotion changed rank identity or used the wrong display: " + lastPopup);

            using var output = XRL.World.Text.TextBuilder.Get();
            foreach (var (type, verb, localized) in new[] {
                ("WaterRitualFactionAward", "love", "喜爱"), ("WaterRitualAttitudeAward", "regard", "在意"),
                ("WaterRitualFriendAward", "admire", "敬重"), ("WaterRitualDislikeAward", "dislike", "不喜欢"),
                ("WaterRitualHateAward", "despise", "鄙视"),
            })
            {
                rep.ReputationValues[faction.Name] = 100;
                string because = "because they " + verb + " the {{Y|长老}}〔本轮〕";
                int delta = verb is "dislike" or "despise" ? -25 : 25;
                int score = 100 + delta;
                string scoreTag = "{{" + Reputation.GetColor(score) + "|" + score + "}}";
                string expected = chinese
                    ? "因为这个派系" + localized + "{{Y|长老}}，你在{{C|" + name + "}}的声望"
                        + (delta > 0 ? "上升了{{G|" : "下降了{{R|") + "25}}点，现为" + scoreTag + "。" + mark
                    : because.Capitalize() + ", your reputation with {{C|" + name + "}} "
                        + (delta > 0 ? "increased by {{G|" : "decreased by {{R|") + "25}} to " + scoreTag + ".";
                rep.Modify(faction, delta, because, output.Clear(), type);
                Check(rep.Get(faction) == score && output.ToString() == expected + "\n",
                    "Water-ritual reputation detail diverged for " + type + ": " + output.ToString());
            }
            foreach (var (start, delta, standing, label, singleLine) in new[] {
                (RuleSettings.REPUTATION_LOVED - 5, 10, "loved", "十分爱戴", true),
                (RuleSettings.REPUTATION_LIKED - 5, 10, "favored", "青睐", false),
                (RuleSettings.REPUTATION_DISLIKED - 5, 10, "indifferent", "不冷不热", true),
                (RuleSettings.REPUTATION_DISLIKED + 5, -10, "disliked", "厌恶", false),
                (RuleSettings.REPUTATION_HATED + 5, -10, "despised", "鄙视", true),
            })
            {
                rep.ReputationValues[faction.Name] = start;
                rep.Modify(faction, delta, SingleLine: singleLine);
                string tag = "{{" + Reputation.GetColor(start + delta) + "|" + (chinese ? label : standing) + "}}";
                string separator = singleLine ? " " : "\n\n";
                Check(rep.Get(faction) == start + delta && lastPopup.Contains(separator) && lastPopup.Contains(tag)
                    && (!chinese || (lastPopup.EndsWith(mark, StringComparison.Ordinal)
                        && lastPopup.IndexOf(mark, StringComparison.Ordinal) == lastPopup.LastIndexOf(mark, StringComparison.Ordinal))),
                    "A reputation standing, separator, or translated marker diverged: " + lastPopup);
            }
            lastPopup = null;
            int before = rep.Get(faction);
            rep.Modify(faction, 0);
            rep.Modify(faction, 5, Silent: true);
            Check(lastPopup == null && rep.Get(faction) == before + 5, "Silent and zero reputation changes altered output or state.");

            var shrineCases = new[] {
                (1200, 0, "ManyApprove", " has ennobled you in the eyes of many across Qud"),
                (1200, -100, "ManyApproveMixed", " has ennobled you in the eyes of many across Qud while making you infamous to others"),
                (-1200, 0, "ManyCondemn", " has made you infamous to many across Qud"),
                (-1200, 100, "ManyCondemnMixed", " has made you infamous to many across Qud while meeting with the approval of others"),
                (350, 0, "SomeApprove", " has ennobled you in the eyes of some across Qud"),
                (350, -100, "SomeApproveMixed", " has ennobled you in the eyes of some across Qud while making you infamous to others"),
                (-350, 0, "SomeCondemn", " has made you infamous to some across Qud"),
                (-350, 100, "SomeCondemnMixed", " has made you infamous to some across Qud while meeting with the approval of others"),
                (100, 0, "SomeNoted", " has been noted by some across Qud"),
                (600, -600, "ManyNoted", " has been noted by many across Qud"),
            };
            foreach (bool blasphemy in new[] { false, true })
            {
                var apply = AccessTools.DeclaredMethod(typeof(Reputation),
                    blasphemy ? "ApplyFactionBlasphemyAttitudes" : "ApplyFactionWorshipAttitudes");
                string scope = "QudL10n.RightPanelLog." + (blasphemy ? "LOC-000832" : "LOC-000831");
                foreach (var (visible, unseen, key, clause) in shrineCases)
                {
                    if (!blasphemy && key == "ManyNoted")
                        continue;
                    faction.FactionWorshipAttitudes[shrine] = blasphemy ? -visible : visible;
                    hidden.FactionWorshipAttitudes[shrine] = blasphemy ? -unseen : unseen;
                    rep.ReputationValues[faction.Name] = rep.ReputationValues[hidden.Name] = 0;
                    Stat.Rnd = new Random(32);
                    int expectedVisible = GivesRep.VaryRep(visible);
                    int expectedHidden = unseen != 0 ? GivesRep.VaryRep(unseen) : 0;
                    Stat.Rnd = new Random(32);
                    apply.Invoke(rep, new object[] { shrine, shrineName });
                    string header = chinese ? Strings._S(scope, key).Replace("=being|reviewZhReference|reviewZhWithoutMark=", "{{Y|长老}}")
                        : (blasphemy ? "Your blasphemy against " : "Your worship of ") + shrineName + clause + ".";
                    Check(rep.Get(faction) == expectedVisible && rep.Get(hidden) == expectedHidden
                        && lastPopup.StartsWith(header + "\n\n", StringComparison.Ordinal)
                        && lastPopup.Contains("{{C|" + name + "}}") && !lastPopup.Contains(hidden.DisplayName),
                        "Shrine summary, visible detail order or hidden reputation diverged for " + key + ": " + lastPopup);
                }
                faction.FactionWorshipAttitudes[shrine] = hidden.FactionWorshipAttitudes[shrine] = 0;
                lastPopup = null;
                apply.Invoke(rep, new object[] { shrine, shrineName });
                Check(lastPopup == null, "An unnoticed shrine event produced output.");
            }
        }
        finally
        {
            game.Player._Body = actor;
            Stat.Rnd = previousRandom;
            faction.FactionWorshipAttitudes.Remove(shrine);
            hidden.FactionWorshipAttitudes.Remove(shrine);
        }
        Console.WriteLine("Reputation notices: promotion, five water ritual causes, five standings, and 19 shrine branches passed.");
    }

    private static void VerifyOptionsDisplay(bool chinese, string catalog, string gameData)
    {
        var classic = AccessTools.Method(typeof(OptionsUI), nameof(OptionsUI.Show));
        var patched = PatchProcessor.GetCurrentInstructions(classic);
        var original = PatchProcessor.GetOriginalInstructions(classic);
        var label = AccessTools.Method(typeof(ClassicOptionsDisplayPatch), nameof(ClassicOptionsDisplayPatch.Label));
        var hookedLabels = patched.Select((op, index) => (op, index)).Where(entry => entry.op.Calls(label))
            .Select(entry => (string)patched[entry.index - 1].operand).ToArray();
        Check(hookedLabels.Length == 10 && hookedLabels.Count(raw => raw == "&W<More...>") == 2, "Classic settings did not bind its stock prompts.");
        foreach (var (method, count) in new[] { ("Title", 3), ("Category", 1), ("Value", 3), ("SelectedValue", 1) })
            Check(patched.Count(op => op.Calls(AccessTools.Method(typeof(OptionDisplayText), method))) == count,
                "Classic settings display binding did not match the original arguments: " + method);
        foreach (var name in new[] { "SetOption", "SaveKeymap", "Restart" })
        {
            int Count(IEnumerable<CodeInstruction> code) => code.Count(op => op.operand is MethodInfo method && method.Name == name);
            Check(Count(original) > 0 && Count(patched) == Count(original), "The stock settings operation was changed: " + name);
        }

        var strings = XElement.Load(catalog);
        var stock = XElement.Load(Path.Combine(gameData, "Options.xml"));
        var stockOptions = stock.Elements("option").GroupBy(entry => (string)entry.Attribute("ID"))
            .ToDictionary(group => group.Key, group => group.Last());
        IEnumerable<(string Key, string Zh)> Entries(string context) => strings.Elements("string")
            .Where(row => (string)row.Attribute("Context") == context)
            .Select(row => ((string)row.Attribute("ID"), (string)row.Attribute("Value") ?? row.Value));
        foreach (var (scope, render) in new (string, Func<string, string>)[] {
            ("QudL10n.SystemUI.Options", ClassicOptionsDisplayPatch.Label),
            ("QudL10n.SystemUI.OptionCategory", OptionDisplayText.Category),
            ("QudL10n.SystemUI.OptionTitle", OptionDisplayText.Title),
        })
            foreach (var (key, text) in Entries(scope))
                Check(render(key) == (chinese ? NativeParameterReplacers.StripRoundMarks(text) : key), "Wrong settings label: " + key);

        const string valuePrefix = "QudL10n.SystemUI.OptionValue.";
        var valueEntries = strings.Elements("string").Where(row => ((string)row.Attribute("Context"))?.StartsWith(valuePrefix, StringComparison.Ordinal) == true)
            .GroupBy(row => ((string)row.Attribute("Context"))[valuePrefix.Length..]).ToArray();
        Check(valueEntries.Sum(group => group.Count()) == 37, "Some reviewed option values are missing.");
        var field = AccessTools.Field(typeof(OptionsDataRow<string>), "Option");
        foreach (var group in valueEntries)
        {
            var cells = ((string)stockOptions[group.Key].Attribute("Values")).Split(',').Select(value => value.Split(new[] { '|' }, 2)).ToArray();
            var option = new GameOption { ID = group.Key, Values = cells.Select(parts => parts[0]).ToArray(),
                DisplayValues = cells.Select(parts => parts[^1]).ToArray() };
            var keys = option.Values.ToArray();
            var displays = option.DisplayValues.ToArray();
            var row = Blank<OptionsComboBoxRow>();
            field.SetValue(row, option);
            string[] modern = row.DisplayOptions;
            Check(row.Options == option.Values && modern.Length == option.Values.Length, "Modern settings changed the original option identities.");
            foreach (var entry in group)
            {
                string raw = (string)entry.Attribute("ID"), expected = NativeParameterReplacers.StripRoundMarks((string)entry.Attribute("Value"));
                int index = Array.IndexOf(displays, raw);
                Check(index >= 0, "The reviewed value no longer belongs to its stock option: " + group.Key + "/" + raw);
                Check(OptionDisplayText.Value(option, index) == (chinese ? expected : raw)
                    && OptionDisplayText.SelectedValue(option, index) == (chinese ? expected : keys[index])
                    && modern[index] == (chinese ? expected : raw),
                    "Wrong original/selected/modern value for " + group.Key + ": " + raw);
            }
            Check(keys.SequenceEqual(option.Values) && displays.SequenceEqual(option.DisplayValues), "Rendering changed the saved setting or canonical display data.");
        }
        var authored = new GameOption { ID = "ModOption", Values = new[] { "persisted" }, DisplayValues = new[] { "Custom label" } };
        Check(OptionDisplayText.Value(authored, 0) == "Custom label"
            && OptionDisplayText.SelectedValue(authored, 0) == (chinese ? "Custom label" : "persisted"), "A custom setting lost its authored display or stored value.");

        var modernCategories = AccessTools.DeclaredMethod(typeof(OptionsScreen), "<OptionsMenu>b__22_0");
        Check(PatchProcessor.GetCurrentInstructions(modernCategories).Count(op => op.Calls(AccessTools.Method(typeof(OptionDisplayText), "Category"))) == 1,
            "The modern category title did not bind.");
        var screen = Blank<OptionsScreen>();
        AccessTools.Field(typeof(OptionsScreen), "categoryExpanded").SetValue(screen, new Dictionary<string, bool>());
        var grouping = new KeyValuePair<string, List<GameOption>>("Accessibility", new List<GameOption>());
        var category = ((IEnumerable<OptionsDataRow>)modernCategories.Invoke(screen, new object[] { grouping })).Single();
        Check(category.Title == (chinese ? "无障碍" : "Accessibility") && category.Id == grouping.Key && category.CategoryId == grouping.Key,
            "Modern settings changed the category identity or failed to render its title.");

        foreach (var (key, text) in Entries("QudL10n.SystemUI.OptionHelp"))
        {
            string help = "\n   " + key.Replace(" will ", " will\n ") + "\n";
            var option = new GameOption { ID = "FixtureSetting", DisplayText = "Scope tracing level", Category = "Debug (Translation)",
                SearchKeywords = "fixture", HelpText = help };
            var row = new OptionsMenuButtonRow(option);
            Check(row.Title == (chinese ? "作用域跟踪级别" : option.DisplayText) && row.HelpText == (chinese ? text : help)
                && row.SearchWords.Contains(option.DisplayText) && row.SearchWords.Contains(row.Title) && row.CategoryId == option.Category
                && row.Id == option.ID && option.HelpText == help,
                "Modern settings altered the option identity, search terms or original help text.");
        }

        const string unknown = "Unhandled OptionsUnknownTypeRow:Mod:Option";
        var unknownMethod = AccessTools.Method(typeof(OptionsRow), nameof(OptionsRow.setData));
        Check(PatchProcessor.GetCurrentInstructions(unknownMethod).Count(op => op.Calls(AccessTools.Method(typeof(OptionDisplayText), "Unknown"))) == 1
            && OptionDisplayText.Unknown(unknown) == (chinese ? "无法显示此选项（类型 OptionsUnknownTypeRow，标识 Mod:Option）。" : unknown),
            "The original unknown-option message lost its type or ID.");
        const string start = "These options require a game restart to take effect:\n";
        const string end = "\n\nDo you want to do so now?";
        string restart = ClassicOptionsDisplayPatch.Label(start) + "\n{{g|* " + OptionDisplayText.Title("Autoexplore Mode") + "}}" + ClassicOptionsDisplayPatch.Label(end);
        Check(restart == (chinese ? "以下设置需要重启游戏才能生效：\n\n{{g|* 自动探索模式}}\n\n要现在重启游戏吗？" + StatusMark
            : start + "\n{{g|* Autoexplore Mode}}" + end), "The original restart prompt lost a label or line break: " + restart);
        System.Console.WriteLine($"Settings: {(chinese ? "zh" : "en")} 37 option values, native IDs, restart and save paths, modern categories and help passed.");
    }

    private static void VerifyStartupDisplay(bool chinese, string catalog, string workshop)
    {
        var xml = XElement.Load(catalog);
        Dictionary<string, string> Values(string scope) => xml.Elements("string").Where(n => (string)n.Attribute("Context") == scope)
            .ToDictionary(n => (string)n.Attribute("ID"), n => (string)n.Attribute("Value"));
        IEnumerable<string> Literals(MethodBase method, Type type, string name)
        {
            var ops = PatchProcessor.GetCurrentInstructions(method);
            var translate = AccessTools.Method(type, name);
            return ops.Select((op, index) => (op, index)).Where(item => item.op.Calls(translate))
                .Select(item => (string)ops[item.index - 1].operand);
        }
        var start = AccessTools.DeclaredMethod(typeof(XRLCore), nameof(XRLCore._Start));
        var menu = Values(LegacyStartDisplayPatch.Scope);
        var labels = Literals(start, typeof(LegacyStartDisplayPatch), "Label").Distinct().ToList();
        Check(labels.Count == 31 && labels.ToHashSet().SetEquals(menu.Keys), "Classic main menu labels differ from the archive: "
            + string.Join(", ", menu.Keys.Except(labels)) + " / " + string.Join(", ", labels.Except(menu.Keys)));
        foreach (var row in menu)
            Check(LegacyStartDisplayPatch.Label(row.Key) == (chinese ? NativeParameterReplacers.StripRoundMarks(row.Value) : row.Key),
                "Classic main menu color or label mismatch: " + row.Key);
        const string copyright = " {{Y|Copyright ({{w|c}}) Freehold Games({{w|tm}})}} ";
        Check(LegacyStartDisplayPatch.Label(copyright) == (chinese ? " {{Y|版权所有 {{w|©}} Freehold Games{{w|™}}}} " : copyright)
            && LegacyStartDisplayPatch.Label("{{K|Continue}}") == (chinese ? "{{K|继续}}" : "{{K|Continue}}"),
            "Classic main menu lost the copyright colors or the disabled Continue color.");
        var prompt = Values("QudL10n.SystemUI");
        var modernStart = AccessTools.AsyncMoveNext(AccessTools.DeclaredMethod(typeof(MainMenu), "SelectedInfo"));
        Check(Literals(start, typeof(LegacyStartDisplayPatch), "CodePrompt").SequenceEqual(new[] { "Redeem a Code" })
            && Literals(modernStart, typeof(LegacyStartDisplayPatch), "CodePrompt").SequenceEqual(new[] { "Redeem a Code" })
            && LegacyStartDisplayPatch.CodePrompt("Redeem a Code") == (chinese ? prompt["Redeem a Code"] : "Redeem a Code"),
            "The redemption box lost its title.");
        IEnumerable<string> Commands(IEnumerable<CodeInstruction> instructions)
            => instructions.Select(op => op.operand as string).Where(s => s != null &&
                (s.StartsWith("Pick:", StringComparison.Ordinal) || s.StartsWith("Select:", StringComparison.Ordinal) || s == "ModManager"));
        Check(Commands(PatchProcessor.GetOriginalInstructions(start)).SequenceEqual(Commands(PatchProcessor.GetCurrentInstructions(start))),
            "Classic main menu changed dispatch commands.");

        var mods = AccessTools.AsyncMoveNext(AccessTools.DeclaredMethod(typeof(XRLCore), nameof(XRLCore.RestoreModsLoadedAsync)));
        var modText = Values(SaveModDisplayPatch.Scope);
        var modLiterals = Literals(mods, typeof(SaveModDisplayPatch), "Label").ToList();
        Check(modLiterals.Count == 8 && modLiterals.ToHashSet().SetEquals(modText.Keys), "The save mod prompt bindings are incomplete.");
        VerifyStartupModPrompts(chinese);
        VerifyLoadingAndMissingSaves(chinese);

        var read = AccessTools.AsyncMoveNext(AccessTools.DeclaredMethod(typeof(SavesAPI), nameof(SavesAPI.ReadSaveJson)));
        var classic = AccessTools.AsyncMoveNext(AccessTools.DeclaredMethod(typeof(XRLCore), nameof(XRLCore.SaveManagement)));
        var modern = AccessTools.DeclaredMethod(typeof(SaveManagementRow), "setData");
        int Sites(MethodBase method, Type type, string name)
            => PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(AccessTools.Method(type, name)));
        Check(Sites(read, typeof(SaveSummaryDisplayPatch), "Present") == 1, "The save JSON reader did not bind the display projection.");
        Check(Sites(classic, typeof(SaveListDisplayPatch), "Timestamp") == 1
            && Sites(modern, typeof(SaveListDisplayPatch), "Timestamp") == 1
            && Sites(classic, typeof(SaveListDisplayPatch), "Controls") == 1,
            "A save list lost the timestamp or command labels.");

        var english = CultureInfo.GetCultureInfo("en-US");
        var date = new DateTime(2026, 11, 24, 9, 22, 53);
        string timestamp = date.ToString(english.DateTimeFormat.LongDatePattern + " 'at' " + english.DateTimeFormat.LongTimePattern, english);
        Check(SaveListDisplayPatch.Timestamp(timestamp) == (chinese ? "2026-11-24 09:22:53" : timestamp)
            && SaveListDisplayPatch.Timestamp("custom date") == "custom date" && SaveListDisplayPatch.Timestamp(null) == null,
            "Timestamp rendering changed the original value or custom fallback.");
        var controls = new[] { " [", "{{W|Enter}}", "]-Load Game [", "{{W|Del}}", "]-Delete Game " };
        Check(SaveListDisplayPatch.Controls(controls) == (chinese ? " [{{W|Enter}}]-读取存档 [{{W|Del}}]-删除存档 " : string.Concat(controls)),
            "Save list controls lost the original keys or markup.");

        WithWorkshopStatusStrings(chinese, workshop, () =>
        {
            string folder = Path.Combine(Path.GetTempPath(), "qud-zh-save-probe-" + Guid.NewGuid().ToString("N"));
            string file = Path.Combine(folder, "save.json");
            var fixture = new Harmony("qud.zh.save-probe");
            var isRom = AccessTools.DeclaredMethod(typeof(Platform.IO.Path), "IsROM");
            var localPath = AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(StartupLocalPath));
            Directory.CreateDirectory(folder);
            try
            {
                fixture.Patch(isRom, prefix: new HarmonyMethod(localPath));
                var data = new SaveGameJSON { ID = "original-id", Name = "Warden Test", SaveVersion = 450,
                    Level = 14, GenoSubType = "Artifex", GameMode = "Roleplay", Location = "Red Rock", InGameTime = "Dawn", Turn = 31,
                    SaveTime = timestamp };
                SaveGameInfo Read()
                {
                    File.WriteAllText(file, Newtonsoft.Json.JsonConvert.SerializeObject(data));
                    return SavesAPI.ReadSaveJson(folder, file).GetAwaiter().GetResult();
                }
                var save = Read();
                string Info(string location) => Strings._T("QudAPISaves InfoInfo", "=location=, =ingametime= turn =turn=")
                    .SetArgument("location", location).SetArgument("ingametime", data.InGameTime).SetArgument("turn", data.Turn).ToString();
                Check(save.Description == (chinese ? "14 级 · 巧匠 · 角色扮演" : "Level 14 Artifex Roleplay")
                    && save.Info == Info(chinese ? "红岩" : "Red Rock") && save.Name == data.Name && save.ID == data.ID
                    && save.SaveTime == timestamp && ((SaveGameJSON)save.json).Location == data.Location,
                    "The native save reader did not preserve metadata or localize the display: " + save.Description + " / " + save.Info);
                data.GenoSubType = "";
                data.GameMode = "Controls";
                data.Location = "Custom Refuge";
                save = Read();
                Check((!chinese || save.Description == "14 级 · Controls") && save.Info == Info(data.Location),
                    "Custom save labels were expanded or gained an empty separator: " + save.Description + " / " + save.Info);
            }
            finally
            {
                fixture.Unpatch(isRom, localPath);
                File.Delete(file);
                Directory.Delete(folder);
            }
        });
        Console.WriteLine("Classic startup menu and native save-reader checks passed in " + (chinese ? "zh" : "en"));
    }

    private static readonly List<(string Raw, string Shown)> loadingMessages = new();
    private static readonly List<string> missingSavePaths = new();
    private const string FixtureSaveRoot = "C:/qud-probe/saves";

    private static bool MissingSavePath(ref string __result) { __result = FixtureSaveRoot; return false; }

    private static bool MissingSaveExists(string __0, ref Task<bool> __result)
    {
        missingSavePaths.Add(__0);
        __result = Task.FromResult(false);
        return false;
    }

    private static bool CaptureLoadingMessage(string description)
    {
        loadingMessages.Add((description, LoadingStatusDisplayPatch.Text(description)));
        return false;
    }

    private static void VerifyLoadingAndMissingSaves(bool chinese)
    {
        const string blueprints = "Loading object blueprints";
        const string retry = "File in use, retrying...";
        const string saving = "Saving game";
        const string initializing = "initializing...";
        string Label(string raw) => chinese && LoadingLabels.Text.TryGetValue(raw, out string translated) ? translated : raw;
        var module = typeof(GameObject).Module;
        foreach (var (token, raw, count) in new[] {
            (0x06002132, "Loading HistorySpice.json", 1), (0x06003A00, "Loading Mutations.xml", 1),
            (0x06003AD8, "Loading ZoneTemplates.xml", 1), (0x06006429, blueprints, 1), (0x0600642B, blueprints, 1),
            (0x0600642D, "Dispatch LoadBlueprint", 1), (0x060064BE, "Loading genders", 1),
            (0x0600653A, "Loading PronounSets.xml", 1), (0x060065F2, "Loading Quests.xml", 1),
            (0x060090ED, "Initialize liquids", 1), (0x0600E898, retry, 2),
        })
        {
            var original = PatchProcessor.GetOriginalInstructions(module.ResolveMethod(token));
            string sink = raw == retry ? nameof(Loading.StartTask) : nameof(Loading.LoadTask);
            Check(original.Select((op, i) => (op, i)).Count(item => item.op.LoadsConstant(raw)
                && original.Skip(item.i + 1).Take(14).Any(op => op.operand is MethodInfo call
                    && call.DeclaringType == typeof(Loading) && call.Name == sink)) == count, "Wrong original loading label or destination: " + raw);
        }
        var display = AccessTools.AsyncMoveNext(AccessTools.DeclaredMethod(typeof(LoadingStatusWindow), nameof(LoadingStatusWindow.SetLoadingTextAsync)));
        var adapter = AccessTools.DeclaredMethod(typeof(LoadingStatusDisplayPatch), nameof(LoadingStatusDisplayPatch.Text));
        var instructions = PatchProcessor.GetCurrentInstructions(display);
        Check(instructions.Select((op, i) => (op, i)).Count(item => item.op.Calls(adapter)
            && instructions[item.i + 1].operand is MethodInfo method && method.DeclaringType == typeof(UITextSkin)
            && method.Name == nameof(UITextSkin.SetText)) == 1, "The loading label did not reach the native screen write.");
        var cached = AccessTools.DeclaredField(typeof(XRL.Language.StringsLoader), "Strings");
        object previousStrings = cached.GetValue(null);
        try
        {
            cached.SetValue(null, null);
            Check(LoadingLabels.Text.Count == 13 && LoadingLabels.Text.All(row => LoadingStatusDisplayPatch.Text(row.Key) == Label(row.Key))
                && LoadingStatusDisplayPatch.Text("Custom loading label") == "Custom loading label"
                && LoadingStatusDisplayPatch.Text(null) == null && cached.GetValue(null) == null,
                "Translation of loading labels touched the cold string cache or changed a custom status.");
        }
        finally
        {
            cached.SetValue(null, previousStrings);
        }

        var fixture = new Harmony("hallelujahjeff.qud.zh.loading.fixture");
        var loading = AccessTools.DeclaredMethod(typeof(Loading), nameof(Loading.SetLoadingStatus));
        var saveGame = AccessTools.DeclaredMethod(typeof(XRLGame), nameof(XRLGame.SaveGame));
        Check((string)saveGame.GetParameters()[1].DefaultValue == saving
            && PatchProcessor.GetCurrentInstructions(saveGame).Any(op => op.operand is MethodInfo method
                && method.DeclaringType == typeof(Loading) && method.Name == nameof(Loading.StartTask)),
            "The original save message no longer reaches the loading display.");
        var progressDraw = AccessTools.DeclaredMethod(typeof(Progress), nameof(Progress.draw));
        var progressOps = PatchProcessor.GetCurrentInstructions(progressDraw);
        var progressText = AccessTools.DeclaredField(typeof(Progress), "currentProgressText");
        Check(progressOps.Select((op, index) => (op, index)).Count(pair => pair.op.LoadsField(progressText)
                && progressOps[pair.index + 1].Calls(adapter)) == 1
            && progressOps.Any(op => op.operand is MethodInfo method && method.DeclaringType == typeof(LoadingStatusWindow)
                && method.Name == nameof(LoadingStatusWindow.SetLoadingTextAsync)),
            "The two progress renderers did not route their original text through the loading label lookup.");
        fixture.Patch(loading, prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(CaptureLoadingMessage))));
        fixture.Patch(AccessTools.DeclaredMethod(typeof(ScreenBuffer), nameof(ScreenBuffer.Draw)),
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(SkipConsumedUi))));
        bool oldModern = Options.ModernUI;
        try
        {
            Options.ModernUI = false;
            var progress = new Progress();
            var buffer = ScreenBuffer.create(80, 25);
            AccessTools.DeclaredField(typeof(Progress), "buffer").SetValue(progress, buffer);
            string Displayed(string status) => new(Enumerable.Range(20, status.Length).Select(x => buffer[x, 13].Char).ToArray());
            progress.draw();
            Check(Displayed(Label(initializing)) == Label(initializing) && (string)progressText.GetValue(progress) == initializing,
                "The original console progress buffer missed its initial text or altered state.");
            const string custom = "Fixture progress text";
            progress.setCurrentProgressText(custom);
            progress.setCurrentProgress(37);
            Check(Displayed(custom) == custom && (string)progressText.GetValue(progress) == custom,
                "The original progress update changed its custom label.");
            loadingMessages.Clear();
            bool initialized = false;
            Loading.LoadTask(blueprints, () =>
            {
                using (var status = Loading.StartTask(retry))
                {
                    Check(status.Message == retry && status.Description == retry, "The localized status changed the task stack or metrics text.");
                    using var saveStatus = Loading.StartTask(saving);
                    Check(saveStatus.Message == saving && saveStatus.Description == saving,
                        "The localized save status changed the original save task or its metrics text.");
                }
                initialized = true;
                Loading.LoadTask("Loading genders", () => { }, showToUser: false);
            });
            Check(initialized && loadingMessages.SequenceEqual(new[] {
                (blueprints, Label(blueprints)), (retry, Label(retry)), (saving, Label(saving)), (retry, Label(retry)),
                (blueprints, Label(blueprints)), ((string)null, (string)null),
            }), "Nested loading changed its callbacks, timing or visibility: " + string.Join(" / ", loadingMessages));
        }
        finally
        {
            Options.ModernUI = oldModern;
            loadingMessages.Clear();
            fixture.UnpatchAll(fixture.Id);
        }

        var loadGame = AccessTools.AsyncMoveNext(AccessTools.DeclaredMethod(typeof(XRLGame), nameof(XRLGame.LoadGame)));
        var missing = AccessTools.DeclaredMethod(typeof(MissingSaveDisplayPatch), "Message");
        Check(PatchProcessor.GetCurrentInstructions(loadGame).Count(op => op.Calls(missing)) == 1,
            "The missing-save popup did not bind its original sanitized-path producer.");
        var exists = PatchProcessor.GetOriginalInstructions(loadGame).Select(op => op.operand).OfType<MethodInfo>()
            .First(method => method.Name == "ExistsAsync");
        fixture.Patch(exists, prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(MissingSaveExists))));
        fixture.Patch(AccessTools.DeclaredMethod(typeof(DataManager), nameof(DataManager.SavePath)),
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(MissingSavePath))));
        try
        {
            const string path = FixtureSaveRoot + "/测试 存档";
            const string sanitized = "<...>/CavesOfQud/测试 存档";
            Check(DataManager.SanitizePathForDisplay(path) == sanitized, "The fixture did not run the original path sanitizer.");
            foreach (bool show in new[] { true, false })
            {
                missingSavePaths.Clear();
                lastPopup = null;
                string expected = !show ? null : chinese ? "未找到存档（" + sanitized + "）。" + StatusMark
                    : "No saved game exists. (" + sanitized + ")";
                Check(XRLGame.LoadGame(path, ShowPopup: show).GetAwaiter().GetResult() == null && lastPopup == expected
                    && missingSavePaths.SequenceEqual(new[] { path + ".sav.gz", path + ".sav.gz.bak", path + ".sav" }),
                    "The missing-save display lost the native path, fallback or original file checks: " + lastPopup);
            }
        }
        finally
        {
            missingSavePaths.Clear();
            fixture.UnpatchAll(fixture.Id);
        }

        var left = MainMenu.LeftOptions;
        var right = MainMenu.RightOptions;
        try
        {
            Blank<MainMenu>().InitOptions();
            string code = Options.Language;
            string language = code == "en" ? "英语"
                : XRL.Language.LanguageLoader.Languages.TryGetValue(code, out var data) && !string.IsNullOrEmpty(data.DisplayName)
                    ? data.DisplayName : code == "zh" ? "简体中文" : code;
            var item = MainMenu.RightOptions.Single(option => option.Command == "Pick:Language");
            Check(item.Text == (chinese ? "语言（" + language + "）" + StatusMark : "Language (" + code + ")"),
                "The original menu did not retain the language command and render its selected language: " + item.Text);
        }
        finally
        {
            MainMenu.LeftOptions = left;
            MainMenu.RightOptions = right;
        }
        System.Console.WriteLine("Loading: cache-independent labels, original progress buffer, nested save status, missing save and original language option.");
    }

    private static List<string> startupAvailable;
    private static string[] startupRunning;
    private static int startupChoice;
    private static (string Title, string Body, string[] Options, bool CanCancel) startupPrompt;

    // Use the stock System.IO branch in the headless probe, where Unity storage is absent.
    private static bool StartupLocalPath(ref bool __result) { __result = true; return false; }
    private static bool StartupAvailable(ref List<string> __result) { __result = startupAvailable; return false; }
    private static bool StartupRunning(ref IEnumerable<string> __result) { __result = startupRunning; return false; }
    private static bool StartupModTitle(string ID, ref string __result) { __result = ID; return false; }
    private static bool StartupMissing(string message, List<QudMenuItem> buttons, string title, ref Task<QudMenuItem> __result)
    {
        startupPrompt = (title, message, null, true);
        __result = Task.FromResult(buttons[startupChoice]);
        return false;
    }
    private static bool StartupMismatch(string Title, string Intro, IReadOnlyList<string> Options, bool AllowEscape, ref Task<int> __result)
    {
        startupPrompt = (Title, Intro, Options.ToArray(), AllowEscape);
        __result = Task.FromResult(startupChoice);
        return false;
    }

    private static void VerifyStartupModPrompts(bool chinese)
    {
        var fixture = new Harmony("qud.zh.startup-fixture");
        void Bind(Type type, string original, string prefix) => fixture.Patch(AccessTools.Method(type, original),
            prefix: new HarmonyMethod(typeof(QuestPreviewProbe), prefix));
        try
        {
            Bind(typeof(ModManager), nameof(ModManager.GetAvailableMods), nameof(StartupAvailable));
            Bind(typeof(ModManager), nameof(ModManager.GetRunningMods), nameof(StartupRunning));
            Bind(typeof(ModManager), nameof(ModManager.GetModTitle), nameof(StartupModTitle));
            Bind(typeof(Popup), nameof(Popup.NewPopupMessageAsync), nameof(StartupMissing));
            Bind(typeof(Popup), nameof(Popup.PickOptionAsync), nameof(StartupMismatch));
            var core = Blank<XRLCore>();
            bool Restore(string mod) => core.RestoreModsLoadedAsync(new List<string> { mod }).GetAwaiter().GetResult();
            startupAvailable = new List<string>();
            startupRunning = Array.Empty<string>();
            startupChoice = 1;
            Check(!Restore("missing.mod") && startupPrompt.Title == (chinese ? "存档所需模组不全" : "Incomplete Mod Configuration")
                && startupPrompt.Body.Contains(chinese ? "当前{{red|不可用}}的模组：{{red|missing.mod" : "{{red|not available}}:{{red|missing.mod")
                && startupPrompt.Body.EndsWith(chinese ? "仍要尝试读取这个存档吗？〔第2轮〕" : "Do you still wish to try to load this save?"),
                "Missing-mod confirmation changed its warning, item color or decline result: " + startupPrompt.Body);
            startupChoice = 0;
            Check(Restore("missing.mod"), "Acknowledging a missing mod did not advance to the save.");
            startupAvailable = new List<string> { "active.mod", "saved.mod" };
            startupRunning = new[] { "active.mod" };
            startupChoice = -1;
            Check(!Restore("saved.mod") && startupPrompt.CanCancel
                && startupPrompt.Title == (chinese ? "模组配置与存档不同" : "Mod Configuration Differs")
                && startupPrompt.Options.SequenceEqual(chinese
                    ? new[] { "按存档的模组配置重启游戏", "保留当前模组配置并读取存档" }
                    : new[] { "Restart using save game's mod configuration", "Load keeping current mod configuration" })
                && startupPrompt.Body.Contains(chinese ? "{{red|未启用}}以下模组：{{red|" : "{{red|disabled}} in the save:{{red|")
                && startupPrompt.Body.Contains(chinese ? "{{green|已启用}}以下模组：{{green|" : "{{green|enabled}} in the save:{{green|")
                && startupPrompt.Body.IndexOf("active.mod", StringComparison.Ordinal) < startupPrompt.Body.IndexOf("saved.mod", StringComparison.Ordinal),
                "Configuration mismatch changed its option order, mod colors or escape result: " + startupPrompt.Body);
            startupChoice = 1;
            Check(Restore("saved.mod"), "Keeping current mods did not advance to the save.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
        }
    }

    private static bool BuildWingsSlotEquipment(GameObjectBlueprint Blueprint, ref GameObject __result)
    {
        if (Blueprint.Name != "Wings")
            return true;
        __result = CookbookObject(Blueprint.Name, "wings");
        __result.Physics = new Physics { ParentObject = __result };
        return false;
    }

    private static void VerifyWingsEquipmentSlot(bool chinese, string gameData)
    {
        const string raw = "Worn around Wings";
        const string zh = "穿戴于翅膀部位";
        using var reader = System.Xml.XmlReader.Create(Path.Combine(gameData, "ObjectBlueprints", "Items.xml"),
            new System.Xml.XmlReaderSettings { CheckCharacters = false });
        var source = XElement.Load(reader)
            .Elements("object").Single(node => (string)node.Attribute("Name") == "Wings");
        var blueprint = new GameObjectBlueprint { Name = "Wings", Tags = source.Elements("tag")
            .ToDictionary(tag => (string)tag.Attribute("Name"), tag => (string)tag.Attribute("Value") ?? "") };
        string slotType = (string)source.Elements("part").Single(part => (string)part.Attribute("Name") == "Armor").Attribute("WornOn");
        Check(blueprint.GetTag("PartDescription") == raw && slotType == "Back", "The stock Wings slot settings changed.");
        var actor = CookbookObject("Wings slot fixture", "fixture traveler");
        var body = new Body { ParentObject = actor };
        var back = new BodyPart(slotType, "back", "back", body) { IgnorePosition = true };
        body._Body = new BodyPart("Body", "body", "body", body) { Parts = new List<BodyPart> { back } };
        var mutation = new XRL.World.Parts.Mutation.Wings { ParentObject = actor };
        AccessTools.Field(mutation.GetType(), "_Blueprint").SetValue(mutation, blueprint);
        var fixture = new Harmony("qudzh.verify.wings.slot");
        var allocate = typeof(GameObject).GetMethods().Single(method => method.Name == nameof(GameObject.Create)
            && method.GetParameters().FirstOrDefault()?.ParameterType == typeof(GameObjectBlueprint));
        fixture.Patch(allocate, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(BuildWingsSlotEquipment)));
        try { mutation.OnRegenerateDefaultEquipment(body); }
        finally { fixture.UnpatchAll(fixture.Id); }

        var restored = new BodyPart(back.Type, raw, back.Name, body) { IgnorePosition = true, _DefaultBehavior = back.DefaultBehavior };
        string expected = chinese ? zh : raw;
        foreach (var slot in new[] { back, restored })
            Check(ColorUtility.StripFormatting(slot.GetCardinalDescription()) == expected
                && ColorUtility.StripFormatting(slot.GetOrdinalDescription()) == expected
                && ColorUtility.StripFormatting(BelongingsDisplayPatch.DetailedSlot(slot)) == expected
                && slot.Description == raw && slot.Name == "back" && slot.Type == "Back", "The Wings slot lost its label or stored identity.");
        restored._DefaultBehavior = null;
        Check(ColorUtility.StripFormatting(BelongingsDisplayPatch.DetailedSlot(restored)) == raw,
            "A slot outside the Wings mutation acquired its equipment label.");
        Console.WriteLine("Wings equipment slot: original regeneration and saved slot values, with cardinal, ordinal and equipment display.");
    }

    private static void VerifyBelongingsDisplay(bool chinese, string catalog, string workshop)
    {
        var patch = typeof(BelongingsDisplayPatch);
        var inventory = AccessTools.DeclaredMethod(typeof(InventoryScreen), nameof(InventoryScreen.Show));
        var equipment = AccessTools.DeclaredMethod(typeof(EquipmentScreen), nameof(EquipmentScreen.Show));
        var inventoryOps = PatchProcessor.GetCurrentInstructions(inventory);
        var equipmentOps = PatchProcessor.GetCurrentInstructions(equipment);
        void Sites(IReadOnlyList<CodeInstruction> code, params (string Name, int Count)[] required)
        {
            foreach (var (name, count) in required)
                Check(code.Count(op => op.Calls(AccessTools.Method(patch, name))) == count, "Missing inventory/equipment display binding: " + name);
        }
        Sites(inventoryOps, ("InventoryLabel", 9), ("InventoryTabs", 1), ("InventoryButton", 1), ("TotalWeight", 1),
            ("CategoryCount", 1), ("CategoryName", 4), ("Hidden", 1));
        Sites(equipmentOps, ("EquipmentLabel", 7), ("EquipmentTabs", 1), ("EquipmentButton", 3),
            ("DetailedSlot", 1), ("CompactSlot", 1));
        Check(inventoryOps.Count(op => op.Calls(AccessTools.Method(typeof(FixedNoticePatch), nameof(FixedNoticePatch.Translate)))) > 0,
            "The original shortcut popup lost its existing fixed notice.");
        var xml = XElement.Load(catalog);
        foreach (var (scope, render, bindings) in new (string, Func<string,string>, IReadOnlyList<CodeInstruction>)[] {
            (BelongingsDisplayPatch.Inventory, BelongingsDisplayPatch.InventoryLabel, inventoryOps),
            (BelongingsDisplayPatch.Equipment, BelongingsDisplayPatch.EquipmentLabel, equipmentOps),
        })
        {
            bool isInventory = scope == BelongingsDisplayPatch.Inventory;
            var translate = AccessTools.Method(patch, isInventory ? "InventoryLabel" : "EquipmentLabel");
            var literals = bindings.Select((op, index) => (op, index)).Where(pair => pair.op.Calls(translate))
                .Select(pair => (string)bindings[pair.index - 1].operand).Distinct();
            var values = xml.Elements("string").Where(node => (string)node.Attribute("Context") == scope
                || isInventory && (string)node.Attribute("Context") == scope + ".Filter")
                .ToDictionary(node => (string)node.Attribute("ID"), node => (string)node.Attribute("Value"));
            foreach (string raw in literals)
            {
                string expected = raw == BelongingsDisplayPatch.Filter ? values[raw] : NativeParameterReplacers.StripRoundMarks(values[raw]);
                Check(render(raw) == (chinese ? expected : raw), "An inventory/equipment label lost its color or text: " + raw);
            }
        }

        var invTabs = new[] { "< {{W|", "LB", "}} Character | Equipment {{W|", "RB", "}} >" };
        var eqTabs = new[] { "< {{W|", "LT", "}} Inventory | Factions {{W|", "RT", "}} >" };
        Check(BelongingsDisplayPatch.InventoryTabs(invTabs) == (chinese ? "< {{W|LB}} 角色 | 装备 {{W|RB}} >" : string.Concat(invTabs))
            && BelongingsDisplayPatch.EquipmentTabs(eqTabs) == (chinese ? "< {{W|LT}} 背包 | 派系 {{W|RT}} >" : string.Concat(eqTabs)),
            "An inventory/equipment tab lost the original left or right button.");
        const string exit = "}} to exit ";
        Check(BelongingsDisplayPatch.InventoryButton(" {{W|", "B", exit) == (chinese ? " {{W|B}} 退出 " : " {{W|B}} to exit ")
            && BelongingsDisplayPatch.EquipmentButton(" {{W|", "ESC", exit) == (chinese ? " {{W|ESC}} 退出 " : " {{W|ESC}} to exit "),
            "An exit prompt lost its bound button.");
        foreach (string color in new[] { "W", "K" })
        {
            string before = "[{{" + color + "|";
            string result = BelongingsDisplayPatch.EquipmentButton(before, "Insert", " - Set primary limb}}]");
            Check(result == before + (chinese ? "Insert - 设为主肢体}}]" : "Insert - Set primary limb}}]"),
                "The primary-limb shortcut lost its enablement color: " + result);
        }
        foreach (int count in new[] { 0, 1, 12 })
        {
            const string hidden = " items hidden by filter";
            Check(BelongingsDisplayPatch.Hidden(count.ToString(), hidden) == (chinese ? $"筛选隐藏了 {count} 件物品" : count + hidden),
                "The filter status changed the count.");
            using var builder = XRL.World.Text.TextBuilder.Get("{{K|, " + count);
            string suffix = count == 1 ? " item" : " items";
            Check(BelongingsDisplayPatch.CategoryCount(builder, suffix).Append("}}").ToString()
                == (chinese ? "{{K|，" + count + " 件}}" : "{{K|, " + count + suffix + "}}"),
                "The count lost its stock category color or singular/plural branch.");
        }
        using (var weight = XRL.World.Text.TextBuilder.Get("Total weight: {{Y|145 {{y|/}}  90"))
            Check(BelongingsDisplayPatch.TotalWeight(weight, " lbs.}}").ToString()
                == (chinese ? "总重量：{{Y|145 {{y|/}} 90 磅}}" : "Total weight: {{Y|145 {{y|/}}  90 lbs.}}"),
                "Total weight lost the original order, values or nested colors.");
        WithWorkshopStatusStrings(chinese, workshop, () =>
        {
            string ammo = BelongingsDisplayPatch.CategoryName("Ammo");
            Check(chinese ? ammo != "Ammo" && ammo.Contains("弹") : ammo == "Ammo", "The inventory category did not use the native translation.");
            Check(BelongingsDisplayPatch.CategoryName("Custom category") == "Custom category", "A mod category identity was substituted.");
        });

        var body = new Body();
        var root = new BodyPart("Body", "body", "body", body) { Abstract = true };
        var left = new BodyPart("Arm", "left arm", "left arm", body) { DescriptionPrefix = "Worn on", Category = BodyPartCategory.CYBERNETIC };
        var two = new BodyPart("Arm", "left arm", "left arm", body) { DescriptionPrefix = "Worn on", Category = BodyPartCategory.CYBERNETIC };
        var unknown = new BodyPart("Fixture", "opal fin", "opal fin", body) { Abstract = true, IgnorePosition = true };
        root.Parts = new List<BodyPart> { left, two, unknown };
        body._Body = root;
        string colorName = BodyPartCategory.GetColor(two.Category);
        Check(BelongingsDisplayPatch.CompactSlot(left) == (chinese ? "左手臂" : XRL.Language.Grammar.MakeTitleCase(left.GetCardinalName()))
            && BelongingsDisplayPatch.CompactSlot(two) == (chinese ? "左手臂（2）" : XRL.Language.Grammar.MakeTitleCase(two.GetCardinalName())),
            "The compact slot lost its laterality or duplicate ordinal.");
        Check(BelongingsDisplayPatch.DetailedSlot(two) == (chinese ? "{{" + colorName + "|佩戴于左侧手臂（2）}}" : two.GetCardinalDescription())
            && BelongingsDisplayPatch.DetailedSlot(unknown) == unknown.GetCardinalDescription()
            && BelongingsDisplayPatch.CompactSlot(unknown) == XRL.Language.Grammar.MakeTitleCase(unknown.GetCardinalName())
            && two.Name == "left arm" && two.GetNamePosition() == 2,
            "The detailed slot lost its description color, mod fallback or original identity.");
        var treadsImplant = CookbookObject("FixtureMotorizedTreads", "treads");
        treadsImplant.ID = "fixture-motorized-treads";
        var treads = treadsImplant.AddPart(new CyberneticsMotorizedTreads());
        const string lowerBody = "Lower Body";
        var originalLowerBody = new BodyPart("Body", lowerBody, "lower body", body)
        { DescriptionPrefix = "Mount on", Category = BodyPartCategory.CYBERNETIC };
        var treadSlot = new BodyPart("Body", lowerBody, "lower body", body) {
            DescriptionPrefix = originalLowerBody.DescriptionPrefix, Category = originalLowerBody.Category,
            _Cybernetics = treadsImplant, Manager = treads.ChangesManagerID,
        };
        root.Parts.AddRange(new[] { originalLowerBody, treadSlot });
        string WrappedLowerBody(string slot, string suffix = "") => "{{" + colorName + "|Mount on " + slot + suffix + "}}";
        string expectedLowerBody = chinese ? "下半身" : lowerBody;
        Check(treadSlot.GetCardinalDescription() == WrappedLowerBody(expectedLowerBody, " (2)")
            && originalLowerBody.GetCardinalDescription() == WrappedLowerBody(lowerBody)
            && treadSlot.Name == "lower body" && treadSlot.Description == lowerBody && treadSlot.Manager == treads.ChangesManagerID,
            "The original motorized tread slot lost its part, color, prefix or ordinal.");
        Check(treadSlot.GetOrdinalDescription() == WrappedLowerBody(expectedLowerBody)
            && originalLowerBody.GetOrdinalDescription() == WrappedLowerBody(lowerBody),
            "A single matching description in either subtree received an extra ordinal.");
        treadSlot.Parts = new List<BodyPart> { new BodyPart("Body", lowerBody, "lower body", body) };
        string OrdinalLowerBody(int ordinal, string slot) => "{{" + colorName + "|"
            + ColorUtility.CapitalizeExceptFormatting(XRL.Language.Grammar.Ordinal(ordinal)) + " Mount on " + slot + "}}";
        Check(treadSlot.GetOrdinalDescription() == OrdinalLowerBody(2, expectedLowerBody) && treadSlot.GetDescriptionPosition() == 2,
            "The translated motorized tread label changed the original body part ordering.");
        treadSlot.Manager = "other manager";
        Check(treadSlot.GetCardinalDescription() == WrappedLowerBody(lowerBody, " (2)"),
            "A lower-body slot from another manager acquired the tread display.");
        Console.WriteLine("Motorized tread cardinal description: original slot, matching manager, prefix, color and ordinal.");
        Check(treadSlot.GetOrdinalDescription() == OrdinalLowerBody(2, lowerBody),
            "An unbound manager changed the ordinal slot description.");
        treadSlot.Parts = null;
        Console.WriteLine("Motorized tread ordinal description: exact manager, original position, prefix and color.");
        if (AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.EquipSlotChoicePatch") != null)
        {
            var command = AccessTools.DeclaredMethod(typeof(Inventory), nameof(Inventory.FireEvent), new[] { typeof(Event) });
            var slotChoice = AccessTools.Method(typeof(EquipSlotChoicePatch), "SlotChoice");
            var commandCode = PatchProcessor.GetCurrentInstructions(command);
            Check(commandCode.Count(op => op.Calls(slotChoice)) == 1, "The equip picker lost its original output path.");
            GameObject Object(string name)
            {
                var obj = new GameObject { Render = new Render { DisplayName = name } };
                GC.SuppressFinalize(obj);
                obj.SetBlueprint(new GameObjectBlueprint { Name = "Equipment fixture " + name });
                obj.SetIntProperty("ProperNoun", 1);
                obj.Physics = new Physics { ParentObject = obj };
                return obj;
            }
            string itemName = chinese ? "短剑" : "dagger";
            var item = Object(itemName);
            string slot = BelongingsDisplayPatch.DetailedSlot(two);
            foreach (var (held, standard, primary) in new[] { (false, false, false), (true, false, true), (false, true, true) })
            {
                two._Equipped = held ? item : null;
                two.DefaultBehavior = standard ? item : null;
                two.Primary = primary;
                string actual = (string)slotChoice.Invoke(null, new object[] { two });
                string itemText = held ? "{{C|短剑}}" : standard ? "{{K|短剑}}" : "{{K|-}}";
                Check(actual == (chinese ? slot + "：" + itemText + (primary ? " {{G|*主肢体}}" : "") + StatusMark
                    : two.ToString()), "The equip choice lost its item, default behavior or primary indicator: " + actual);
            }
            const string context = "Inventory CommandEquipObject Error";
            const string key = "=subject.T=] Error dropping object, removing to graveyard zone! (Inventory.cs:CommandEquipObject)";
            Check(commandCode.Count(op => op.LoadsConstant(key)) == 1, "The NPC drop-error template lost its original output path.");
            foreach (string name in chinese ? new[] { "{{G|机械同伴}}", "看守者" } : new[] { "{{G|Mechanical companion}}", "Warden" })
            {
                var actor = Object(name);
                string failure = Strings._T(context, key).SetSubject(actor).SetObject(item).ToString();
                string expected = chinese ? name + "丢放短剑时出错，正在将该物品移至墓地区域（Inventory.cs:CommandEquipObject）。" + StatusMark
                    : key.Replace("=subject.T=", Markup.Strip(actor.DisplayName));
                Check(failure == expected, "An NPC equipment drop error lost its subject or object: " + failure);
            }
            System.Console.WriteLine("Inventory drop error archive: stock lookup with owner, item, color and English fallback.");
        }
        VerifyInventoryOptionsPrompt(chinese, catalog);
        System.Console.WriteLine($"Inventory and equipment: {(chinese ? "zh" : "en")} native labels, tabs, numeric rows, filter, categories and body slots passed.");
    }

    private static (string Title, string[] Options) inventoryOptionsPrompt;

    private static bool CaptureInventoryOptionsPrompt(string Title, IReadOnlyList<string> Options, int MaxWidth, int DefaultSelected,
        bool RespectOptionNewlines, bool AllowEscape, ref Task<int> __result)
    {
        Check(MaxWidth == 60 && DefaultSelected == 0 && !RespectOptionNewlines && AllowEscape,
            "The original inventory options picker changed its layout or cancellation.");
        inventoryOptionsPrompt = (Title, Options.ToArray());
        __result = Task.FromResult(-1);
        return false;
    }

    private static void VerifyInventoryOptionsPrompt(bool chinese, string catalog)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        var locale = Blank<ModInfo>();
        locale.ID = ScopedStringLoadPatch.ModId;
        WithProbeStringLayer(chinese, () => new[] { standalone }, () =>
        {
            var fixture = new Harmony("hallelujahjeff.qud.zh.inventory-options.fixture");
            var type = typeof(InventoryAndEquipmentStatusScreen);
            var fields = new[] { "EquipmentModes", "SortModes", "SearchModes" }
                .Select(name => AccessTools.DeclaredField(type, name)).ToArray();
            var prior = fields.Select(field => field.GetValue(null)).ToArray();
            try
            {
                foreach (var field in fields)
                    field.SetValue(null, new List<string> { field.Name + " A", field.Name + " B" });
                var screen = Blank<InventoryAndEquipmentStatusScreen>();
                screen.EquipmentMode = InventoryAndEquipmentStatusScreen.EQUIPMENT_MODE_PAPERDOLL;
                screen.SearchMode = InventoryAndEquipmentStatusScreen.SEARCH_MODE_STRICT;
                screen.CurrentSortMode = 1;
                string[] items = { screen.GetEquipmentModeString(), screen.GetSortModeString(), screen.GetSearchModeString() };
                fixture.Patch(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.PickOptionAsync)),
                    prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(CaptureInventoryOptionsPrompt))));
                inventoryOptionsPrompt = default;
                screen.HandleShowOptions();
                Check(inventoryOptionsPrompt.Title == (chinese ? "选项" + StatusMark : "Options")
                    && inventoryOptionsPrompt.Options.SequenceEqual(items) && screen.CurrentSortMode == 1
                    && screen.EquipmentMode == InventoryAndEquipmentStatusScreen.EQUIPMENT_MODE_PAPERDOLL
                    && screen.SearchMode == InventoryAndEquipmentStatusScreen.SEARCH_MODE_STRICT,
                    "Opening and canceling original inventory options changed its title, rows or modes: " + inventoryOptionsPrompt.Title);
            }
            finally
            {
                fixture.UnpatchAll(fixture.Id);
                for (int i = 0; i < fields.Length; i++)
                    fields[i].SetValue(null, prior[i]);
                inventoryOptionsPrompt = default;
            }
        }, locale, standaloneOnly: true);
        System.Console.WriteLine("Inventory options: stock popup title, three native choices, unchanged modes after cancel.");
    }

    private static void VerifyGritGateScreens(bool chinese, string catalogPath, string auditDirectory)
    {
        const string scope = "QudL10n.DialogueFaction.Terminal";
        var values = XElement.Load(catalogPath).Elements("string")
            .Where(row => row.Attribute("Context")?.Value is string name && (name == scope || name.StartsWith("ScriptCallToArms Power ")
                || name == "HallelujahJeff.QudZh.Fixed"))
            .ToDictionary(row => ((string)row.Attribute("Context"), (string)row.Attribute("ID")), row => (string)row.Attribute("Value"));
        string Value(string raw, string context = scope) => chinese && values.TryGetValue((context, raw.Replace("\r\n", "\n")), out var display) ? display : raw;
        string Fixed(string site, string raw) => chinese ? values[("HallelujahJeff.QudZh.Fixed", "HallelujahJeff.QudZh.Fixed:" + site)] : raw;
        Check(values[(scope, "[{{R|!!! ERROR: CHROMELING BROADCAST BEACON IS OFFLINE !!!}}]")].Contains("铬裔信号中继器"),
            "The terminal's beacon name must match its blueprint.");
        var terminal = CyberneticsTerminal.Instance;
        var ui = Blank<CyberneticsTerminalScreen>();
        AccessTools.Field(typeof(CyberneticsTerminalScreen), "cyberneticsTerminal").SetValue(ui, terminal);
        var used = new HashSet<string>();
        using var receipt = new StreamWriter(Path.Combine(auditDirectory, "harmony-terminal-grit-gate-" + (chinese ? "zh" : "en") + ".jsonl"));
        void Page(TerminalScreen page, Func<string, string> Option = null)
        {
            Option ??= raw => page is GritGateTerminalScreen ? Value(raw) : raw;
            terminal._CurrentScreen = page;
            terminal.Selected = page.Options.Count > 1 ? 1 : 0;
            string main = page.MainText;
            var options = page.Options.ToArray();
            foreach (string raw in options.Prepend(main))
                used.Add(raw.Replace("\r\n", "\n"));
            string display = page is GritGateTerminalScreen ? Value(main) : main;
            var classicMain = StringFormat.ClipText(display, 67, KeepNewlines: true);
            int previousLines = page.OptionLines.Count;
            page.Update();
            var items = ui.GetMenuItems().Cast<CyberneticsTerminalLineData>().ToArray();
            Check(items.Select(item => item.OptionID).SequenceEqual(Enumerable.Range(-1, options.Length + 1))
                && items.Select(item => item.Text).SequenceEqual(options.Select(Option).Prepend(classicMain))
                && page.RenderedText.StartsWith(classicMain + "\n\n", StringComparison.Ordinal)
                && page.MainText == main && page.Options.SequenceEqual(options) && page.OptionLines.Count == previousLines + options.Length,
                "Wrong modern or classic terminal binding: " + page.GetType().Name + " / " + string.Join(" / ", items.Select(row => row.Text)));
            for (int i = 0; i < options.Length; i++)
            {
                string target = (i == terminal.Selected ? ">" : " ") + (char)('A' + i) + ". "
                    + StringFormat.ClipText("{{|" + Option(options[i]) + "}}", 60, KeepNewlines: true);
                Check(page.RenderedText.Contains(target), "Classic terminal changed selection order or color: " + target);
            }
            var constructor = page.GetType().GetConstructor(Type.EmptyTypes);
            if (page is GritGateTerminalScreen && constructor != null)
                receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    token = constructor.MetadataToken.ToString("X8"), raw = options.Prepend(main), shown = options.Select(Option).Prepend(display),
                }));
        }

        var zone = new Zone(6, 12) { ZoneID = "JoppaWorld.1.1.1.1.10" };
        GameObject Device(string id, int x)
        {
            var obj = new GameObject();
            GC.SuppressFinalize(obj);
            obj.SetBlueprint(new GameObjectBlueprint { Name = id });
            var cell = zone.GetCell(x, 10);
            obj.Physics = new Physics { ParentObject = obj, _CurrentCell = cell };
            cell.Objects.Add(obj);
            return obj;
        }
        var fixture = new Harmony("hallelujahjeff.qud.zh.gritgate.fixture");
        void Hook(MethodBase method, string name) => fixture.Patch(method, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), name)));
        var previous = terminal.Terminal;
        var oldScreen = terminal._CurrentScreen;
        int oldSelected = terminal.Selected;
        string oldOverlay = GritGateAmperageImposter.display;
        var previousState = new Dictionary<string, int>(The.Game.IntGameState);
        try
        {
            terminal.Terminal = Device("fixture terminal", 0);
            Hook(AccessTools.PropertySetter(typeof(CyberneticsTerminal), nameof(CyberneticsTerminal.CurrentScreen)), nameof(FixtureTerminalTransition));
            Hook(AccessTools.Method(typeof(IPowerTransmission), nameof(IPowerTransmission.GetTotalDraw)), nameof(FixtureTerminalDraw));
            Hook(AccessTools.Method(typeof(XRLGame), nameof(XRLGame.FinishQuestStep), new[] { typeof(string), typeof(string), typeof(int), typeof(bool), typeof(string) }), nameof(FixtureTerminalQuest));
            The.Game.IntGameState.Remove("EreshkigalSecret");
            foreach (var page in new GritGateTerminalScreen[] { new GritGateTerminalScreenGoodbye(), new GritGateTerminalScreenBasicAccess(),
                new GritGateTerminalScreenWhoAreYou(), new GritGateTerminalScreenThinWorld(), new GritGateTerminalScreenSapient(), new GritGateTerminalScreenKnowledge() })
                Page(page);
            The.Game.IntGameState["EreshkigalSecret"] = 1;
            Page(new GritGateTerminalScreenKnowledge());
            Page(new TerminalScreen { MainText = "It is done.", Options = { "Exit." } });
            Page(new GritGateTerminalScreenMessage("external terminal report\r\nIt is done.", null));

            The.Game.IntGameState.Remove("GritGateAttackScanned");
            var root = new GritGateTerminalScreenRoot();
            terminal._CurrentScreen = root;
            string footer = null;
            root.BeforeRender(null, ref footer);
            Check(root.available == 0 && footer == Value("[{{R|!!! ERROR: POWER SYSTEMS HAVE FAILED !!!}}]", "ScriptCallToArms Power Fail"), "Wrong power-failure footer: " + footer);
            Page(root);
            terminal.Selected = 0;
            root.Activate();
            Check(root.ActionTaken && The.Game.IntGameState["GritGateAttackScanned"] == 1 && terminal.CurrentScreen is GritGateTerminalScreenMessage,
                "The scan option did not open the report or store the stock game state.");
            var report = terminal.CurrentScreen;
            Page(report);
            terminalQuest = default;
            stepOutput.Clear();
            report.Activate();
            Check(stepOutput.Any(line => line.Message == Fixed("PANEL-0600D493-0007", "Alarms blare across the enclave.")) && terminal.CurrentScreen == null
                && terminalQuest == ("Grave Thoughts", "Investigate the Rumbling"), "Wrong alarm log or stock quest-step request.");

            root.UpdatePowerOptions();
            Page(root);
            var generator = Device("GritGateFusionPowerStation", 1);
            generator.AddPart(new ElectricalPowerTransmission(), DoRegistration: false);
            terminalDraw = 2495;
            root.BeforeRender(null, ref footer);
            string expectedPower = chinese ? Value(" Available power: =available= amps ", "ScriptCallToArms Power Available").Replace("=available=", 150.5f.ToString())
                : " Available power: " + 150.5f + " amps ";
            Check(root.available == 1505 && GritGateAmperageImposter.display == expectedPower && footer == expectedPower, "Wrong power overlay or footer: " + footer);
            terminalDraw = 4020;
            root.BeforeRender(null, ref footer);
            Check(root.available == -20 && footer == Value("[{{W|!!! WARNING: INSUFFICIENT POWER !!!}}]", "ScriptCallToArms Power Insufficient"), "Wrong power warning: " + footer);

            var powerSwitch = Device("GritGateBroadcastPowerStation", 2).AddPart(new PowerSwitch { Active = false }, DoRegistration: false);
            var beacon = Device("GritGateChromeBeacon", 3);
            foreach (int level in new[] { 0, 4, 10 })
            {
                beacon.SetIntProperty("beaconlevel", level);
                powerSwitch.Active = level != 0;
                root.UpdatePowerOptions();
                Page(root, raw => !chinese ? raw : raw.StartsWith("Overclock chromelings", StringComparison.Ordinal)
                    ? Value("Overclock").Replace("=level=", level.ToString()) : raw.StartsWith("Reduce clock on chromelings", StringComparison.Ordinal)
                        ? Value("ReduceClock").Replace("=level=", level.ToString()) : Value(raw));
                Check(root.Options.Any(text => text.StartsWith("Overclock chromelings")) == (level < 10)
                    && root.Options.Any(text => text.StartsWith("Reduce clock on chromelings")) == (level > 0)
                    && beacon.GetIntProperty("beaconlevel") == level && root.Options.Count == root.optionActions.Count,
                    "Translation changed the power menu gates, options, or current level.");
            }
            foreach (var (option, site, error) in new[] {
                ("Activate a chain", "PANEL-0600FEA9-0010", "CHAIN LASER EMPLACEMENTS MUST BE ACTIVATED MANUALLY"),
                ("Activate a force", "PANEL-0600FEAA-0010", "FORCE PROJECTORS MUST BE ACTIVATED MANUALLY"),
            })
            {
                terminal.Selected = root.Options.FindIndex(raw => raw.StartsWith(option, StringComparison.Ordinal));
                root.Activate();
                Check(lastPopup?.Replace("\r\n", "\n") == Fixed(site, "[{{R|!!! ERROR: REMOTE MANAGEMENT OFFLINE !!!}}]\n[{{R|!!! " + error + " !!!}}]"),
                    "Wrong remote-management popup: " + lastPopup);
            }
            Check(values.Keys.Where(key => key.Item1 == scope && key.Item2 is not ("Overclock" or "ReduceClock"))
                .All(key => used.Contains(key.Item2)), "Some stock Grit Gate keys did not reach either UI.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            terminal.Terminal = previous;
            terminal._CurrentScreen = oldScreen;
            terminal.Selected = oldSelected;
            GritGateAmperageImposter.display = oldOverlay;
            The.Game.IntGameState = previousState;
            stepOutput.Clear();
        }
        System.Console.WriteLine("Grit Gate terminals: modern and classic pages, stock option IDs, scan, alarm, three power modes, colored levels and both remote failures.");
    }

    private static bool RefuseFixtureUnequip(ref bool __result)
    {
        __result = false;
        return false;
    }

    private sealed class RedemptionContext : System.Threading.SynchronizationContext
    {
        private readonly Queue<(System.Threading.SendOrPostCallback Callback, object State)> pending = new();

        public override void Post(System.Threading.SendOrPostCallback callback, object state) => pending.Enqueue((callback, state));

        internal void Drain()
        {
            while (pending.Count > 0)
            {
                var (callback, state) = pending.Dequeue();
                callback(state);
            }
        }
    }

    private static readonly List<(string Text, bool Log, bool Push)> redemptionPopups = new();
    private static Task<bool> redemptionProgress;

    private static bool CaptureRedemptionPopup(string Message, bool LogMessage, bool PushView, ref Task __result)
    {
        redemptionPopups.Add((Message, LogMessage, PushView));
        __result = Task.CompletedTask;
        return false;
    }

    private static bool RunRedemptionProgress(Func<XRL.UI.Progress, Task<bool>> a, ref Task<bool> __result)
    {
        __result = redemptionProgress = a(null);
        return false;
    }

    private static void VerifyInvalidRedemption(bool chinese, string directory)
    {
        var previous = System.Threading.SynchronizationContext.Current;
        var context = new RedemptionContext();
        var fixture = new Harmony("hallelujahjeff.qud.zh.invalid-redemption.fixture");
        const string source = "That code is invalid.";
        string expected = chinese ? Strings._S("Redeem Code - Invalid code", source) : source;
        try
        {
            System.Threading.SynchronizationContext.SetSynchronizationContext(context);
            var show = AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowAsync));
            var progress = AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowProgressAsync)).MakeGenericMethod(typeof(bool));
            fixture.Patch(show, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(CaptureRedemptionPopup)));
            fixture.Patch(progress, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(RunRedemptionProgress)));
            Check(CodeRedemptionManager.InvalidCodeMessage == expected && (!chinese || HasChinese(expected)),
                "The original invalid redemption getter did not use its scoped string.");
            using var receipt = new StreamWriter(Path.Combine(directory, "harmony-invalid-redemption-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (bool withProgress in new[] { false, true })
                foreach (var (route, code) in new[] { ("empty", ""), ("escaped", "P invalid"), ("prefix", "x-invalid") })
                {
                    redemptionPopups.Clear();
                    redemptionProgress = null;
                    if (withProgress)
                        CodeRedemptionManager.redeem(code);
                    else
                        CodeRedemptionManager.redeemNoProgress(code);
                    context.Drain();
                    Check(redemptionPopups.SequenceEqual(new[] { (expected, true, withProgress) })
                        && (withProgress ? redemptionProgress?.Status == TaskStatus.RanToCompletion && !redemptionProgress.Result
                            : redemptionProgress == null), "A stock rejection reached a different popup or continued redemption: " + route);
                    receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                    {
                        route, withProgress, message = redemptionPopups[0].Text, log = redemptionPopups[0].Log,
                        push = redemptionPopups[0].Push, result = withProgress ? redemptionProgress.Result : (bool?)null,
                    }));
                }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            System.Threading.SynchronizationContext.SetSynchronizationContext(previous);
            redemptionProgress = null;
            redemptionPopups.Clear();
        }
        Console.WriteLine("Invalid code redemption: both stock async entry points used the native getter and stopped before downloads.");
    }

    private const string SaveFailureFixturePath = "fixture-save-failure.sav";
    private static List<string> saveFailureActions;
    private static bool saveFailureBackup;

    private static bool CaptureSaveFailureDiagnostic(string Context, Exception x)
    {
        Check(Context == "SaveGame" && x.Message == "fixture save error", "The original save failure changed its diagnostic.");
        saveFailureActions.Add("diagnostic");
        return false;
    }

    private static bool SupplySaveFailureBackup(string path, ref bool __result)
    {
        Check(path == SaveFailureFixturePath + ".bak", "The original save failure checked the wrong backup.");
        saveFailureActions.Add("exists");
        __result = saveFailureBackup;
        return false;
    }

    private static bool CaptureSaveFailureRestore(string sourceFileName, string destFileName, bool overwrite)
    {
        Check((sourceFileName, destFileName, overwrite) == (SaveFailureFixturePath + ".bak", SaveFailureFixturePath, true),
            "The original save failure changed its recovery request.");
        saveFailureActions.Add("restore");
        return false;
    }

    private static bool CaptureSaveFailurePopup(string Message, bool LogMessage, bool PushView, ref Task __result)
    {
        saveFailureActions.Add("popup");
        return CaptureRedemptionPopup(Message, LogMessage, PushView, ref __result);
    }

    private static void VerifySaveFailure(bool chinese, XRLGame game, string directory)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.save-failure.fixture");
        void Hook(MethodBase target, string prefix) => fixture.Patch(target,
            prefix: new HarmonyMethod(typeof(QuestPreviewProbe), prefix));
        const string source = "There was a fatal exception attempting to save your game. Caves of Qud attempted to recover your prior save. You probably want to close the game and reload your most recent save. It'd be helpful to send the save and logs to support@freeholdgames.com";
        string expected = chinese ? Strings._S("GameMain fatal exception while saving", source) : source;
        try
        {
            Hook(AccessTools.DeclaredMethod(typeof(MetricsManager), nameof(MetricsManager.LogException), new[] { typeof(string), typeof(Exception), typeof(string) }),
                nameof(CaptureSaveFailureDiagnostic));
            Hook(AccessTools.DeclaredMethod(typeof(Platform.IO.File), nameof(Platform.IO.File.Exists)), nameof(SupplySaveFailureBackup));
            Hook(AccessTools.DeclaredMethod(typeof(Platform.IO.File), nameof(Platform.IO.File.Copy)), nameof(CaptureSaveFailureRestore));
            Hook(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowAsync)), nameof(CaptureSaveFailurePopup));
            using var receipt = new StreamWriter(Path.Combine(directory, "harmony-save-failure-notice-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (var (route, checkBackup, found) in new[] { ("none", false, false), ("missing", true, false), ("restored", true, true) })
            {
                redemptionPopups.Clear();
                saveFailureActions = new List<string>();
                saveFailureBackup = found;
                game.SaveGameError(SaveFailureFixturePath, new IOException("fixture save error"), checkBackup);
                string[] calls = !checkBackup ? new[] { "diagnostic", "popup" } : !found ? new[] { "diagnostic", "exists", "popup" }
                    : new[] { "diagnostic", "exists", "restore", "popup" };
                Check(saveFailureActions.SequenceEqual(calls) && redemptionPopups.SequenceEqual(new[] { (expected, false, false) })
                    && (!chinese || HasChinese(expected)), "The original save failure changed its recovery, popup or output order: " + route);
                receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    route, calls, message = redemptionPopups[0].Text, log = redemptionPopups[0].Log, push = redemptionPopups[0].Push,
                }));
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            saveFailureActions = null;
            saveFailureBackup = false;
            redemptionPopups.Clear();
        }
        Console.WriteLine("Save failure notification: original diagnostic and three backup routes reach the scoped async popup in order.");
    }

    private static void VerifyOldSavePopupText(bool chinese, string directory)
    {
        var helper = AccessTools.DeclaredMethod(typeof(MainMenu), nameof(MainMenu.ContinueMenuOlderSavePopupText));
        var saveVersion = AccessTools.DeclaredField(typeof(SaveGameJSON), nameof(SaveGameJSON.SaveVersion));
        var gameVersion = AccessTools.DeclaredField(typeof(SaveGameJSON), nameof(SaveGameJSON.GameVersion));
        using var receipt = new StreamWriter(Path.Combine(directory, "harmony-older-save-popup-" + (chinese ? "zh" : "en") + ".jsonl"));
        foreach (var (host, name, token, popup) in new[]
        {
            (typeof(XRLCore), nameof(XRLCore.SaveManagement), "0600ED3C", nameof(Popup.Show)),
            (typeof(MainMenu), nameof(MainMenu.ContinueMenu), "0600E612", nameof(Popup.ShowAsync)),
        })
        {
            var state = AccessTools.AsyncMoveNext(AccessTools.DeclaredMethod(host, name));
            var outlet = AccessTools.DeclaredMethod(typeof(Popup), popup);
            var code = PatchProcessor.GetOriginalInstructions(state);
            int index = code.FindIndex(op => op.Calls(helper));
            Check(state.MetadataToken.ToString("X8") == token && index >= 8 && code.Count(op => op.Calls(helper)) == 1
                && code[index - 1].LoadsField(gameVersion) && code.Skip(index - 8).Take(7).Any(op => op.LoadsField(saveVersion))
                && code.Skip(index - 8).Take(7).Any(op => op.LoadsConstant(395L))
                && code.Skip(index + 1).Take(9).Any(op => op.Calls(outlet)),
                "The stock old-save warning no longer uses its shared template before the original popup: " + token);
            foreach (string version in new[] { "2.0.167.0", "{{Y|2.0.180.0}}" })
            {
                string expected = chinese ? "此存档使用的是较旧的存档格式（" + version
                    + "）。\n\n若想继续这一局，可以尝试在游戏客户端切换到较早的版本分支，再载入存档。"
                    : "That save file looks like it's from an older save format revision (" + version
                    + "). Sorry!\n\nYou can probably change to a previous branch in your game client and get it to load if you want to finish it off.";
                string text = MainMenu.ContinueMenuOlderSavePopupText(version);
                Check(text == expected, "The original old-save template lost the version, markup or English fallback: " + text);
                receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { token, popup, version, text }));
            }
        }
        Console.WriteLine("Old-save warning: both original state machines call the shared stock template, and its runtime text preserves the version and markup.");
    }

    private const string LoadErrorPath = FixtureSaveRoot + "/测试 读取";
    private const string LoadErrorModTitle = "Fixture Addon";
    private static readonly List<string> loadErrorCalls = new();
    private static (string Kind, int Format, XRL.Version Version) loadErrorInput;
    private static string loadErrorFrame;
    private static SerializationReader loadErrorReader;

    private sealed class LoadErrorFixtureZip : System.IO.Compression.GZipStream
    {
        private LoadErrorFixtureZip(Stream stream) : base(stream, System.IO.Compression.CompressionMode.Decompress) { }

        public override Task CopyToAsync(Stream destination, int bufferSize, System.Threading.CancellationToken cancellationToken)
        {
            using var writer = new BinaryWriter(destination, System.Text.Encoding.UTF8, leaveOpen: true);
            writer.Write(123457);
            return Task.CompletedTask;
        }

        protected override void Dispose(bool disposing) { }
    }

    private static System.IO.Compression.GZipStream LoadErrorDecompress(Stream stream, System.IO.Compression.CompressionMode mode)
    {
        Check(stream is MemoryStream && mode == System.IO.Compression.CompressionMode.Decompress,
            "The original load error did not request decompression for the fixture.");
        loadErrorCalls.Add("decompress");
        return Blank<LoadErrorFixtureZip>();
    }

    private static IEnumerable<CodeInstruction> FixtureLoadErrorDecompression(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var ctor = AccessTools.DeclaredConstructor(typeof(System.IO.Compression.GZipStream), new[] { typeof(Stream), typeof(System.IO.Compression.CompressionMode) });
        var create = code.Single(op => op.opcode == System.Reflection.Emit.OpCodes.Newobj && Equals(op.operand, ctor));
        create.opcode = System.Reflection.Emit.OpCodes.Call;
        create.operand = AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(LoadErrorDecompress));
        return code;
    }

    private static bool LoadErrorExists(string path, ref Task<bool> __result)
    {
        Check(path == LoadErrorPath + ".sav.gz", "The load error fixture changed the original first file check.");
        loadErrorCalls.Add("exists");
        __result = Task.FromResult(true);
        return false;
    }

    private static bool LoadErrorOpen(string path, ref Stream __result)
    {
        Check(path == LoadErrorPath + ".sav.gz", "The load error fixture changed the original file path.");
        loadErrorCalls.Add("open");
        __result = new MemoryStream();
        return false;
    }

    private static bool LoadErrorReaderLease(ref SerializationReader Reader, ref bool __result)
    {
        Check(loadErrorReader == null, "The prior load error did not release its reader.");
        Reader = loadErrorReader = new SerializationReader(new FastSerialization.Cache(0));
        __result = true;
        return false;
    }

    private static bool LoadErrorReaderStart(SerializationReader __instance, bool SerializePlayer)
    {
        Check(SerializePlayer && __instance.Stream.Length == sizeof(int), "The original loader did not decompress the fixture before starting the reader.");
        __instance.FileVersion = loadErrorInput.Format;
        loadErrorCalls.Add("header");
        return false;
    }

    private static bool LoadErrorReaderVersion(SerializationReader __instance)
    {
        loadErrorCalls.Add("version");
        if (loadErrorInput.Kind is "corrupt" or "mod error")
            throw new InvalidDataException("fixture save body");
        AccessTools.DeclaredField(typeof(SerializationReader.VersionCollection), "_Assembly").SetValue(__instance.Version, loadErrorInput.Version);
        return false;
    }

    private static bool LoadErrorReaderRelease()
    {
        loadErrorCalls.Add("release");
        loadErrorReader.Dispose();
        loadErrorReader = null;
        return false;
    }

    private static bool LoadErrorClassifyMod(Exception Exception, ref ModInfo Mod, ref System.Diagnostics.StackFrame Frame, ref bool __result)
    {
        loadErrorCalls.Add("classify");
        __result = loadErrorInput.Kind == "mod error";
        if (__result)
        {
            Mod = Blank<ModInfo>();
            Mod.Manifest = new ModManifest { Title = "{{C|" + LoadErrorModTitle + "}}" };
            Frame = new System.Diagnostics.StackTrace(Exception).GetFrame(0);
            var method = Frame.GetMethod();
            loadErrorFrame = method.DeclaringType?.FullName + "." + method.Name;
        }
        return false;
    }

    private static bool LoadErrorModDiagnostic(object msg)
    {
        Check(msg.ToString().StartsWith(loadErrorFrame + "::", StringComparison.Ordinal), "The original mod diagnostic lost its method name.");
        loadErrorCalls.Add("mod diagnostic");
        return false;
    }

    private static bool LoadErrorDiagnostic(string Context, Exception x, string category)
    {
        Check(Context == "XRLGame.LoadGame::" && category == "serialization_error", "The original load exception changed its diagnostic category.");
        loadErrorCalls.Add("diagnostic");
        return false;
    }

    private static void VerifyLoadErrorPopups(bool chinese, string directory)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.load-errors.fixture");
        var priorPopup = (lastPopup, lastPopupTitle, lastPopupSound, lastPopupLogged, placeOutput);
        void Hook(MethodBase method, string sink) => fixture.Patch(method, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), sink));
        try
        {
            placeOutput = null;
            var load = AccessTools.AsyncMoveNext(AccessTools.DeclaredMethod(typeof(XRLGame), nameof(XRLGame.LoadGame)));
            fixture.Patch(load, transpiler: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(FixtureLoadErrorDecompression)) { priority = Priority.Last });
            Hook(AccessTools.DeclaredMethod(typeof(Platform.IO.File), nameof(Platform.IO.File.ExistsAsync)), nameof(LoadErrorExists));
            Hook(AccessTools.DeclaredMethod(typeof(Platform.IO.File), nameof(Platform.IO.File.OpenRead)), nameof(LoadErrorOpen));
            Hook(AccessTools.DeclaredMethod(typeof(DataManager), nameof(DataManager.SavePath)), nameof(MissingSavePath));
            Hook(AccessTools.DeclaredMethod(typeof(SerializationReader), nameof(SerializationReader.TryGetShared)), nameof(LoadErrorReaderLease));
            Hook(AccessTools.DeclaredMethod(typeof(SerializationReader), nameof(SerializationReader.Start)), nameof(LoadErrorReaderStart));
            Hook(AccessTools.DeclaredMethod(typeof(SerializationReader), nameof(SerializationReader.ReadAssemblyVersion)), nameof(LoadErrorReaderVersion));
            Hook(AccessTools.DeclaredMethod(typeof(SerializationReader), nameof(SerializationReader.ReleaseShared)), nameof(LoadErrorReaderRelease));
            Hook(AccessTools.DeclaredMethod(typeof(ModManager), nameof(ModManager.TryGetStackMod),
                new[] { typeof(Exception), typeof(ModInfo).MakeByRefType(), typeof(System.Diagnostics.StackFrame).MakeByRefType() }), nameof(LoadErrorClassifyMod));
            Hook(AccessTools.DeclaredMethod(typeof(ModInfo), nameof(ModInfo.Error)), nameof(LoadErrorModDiagnostic));
            Hook(AccessTools.DeclaredMethod(typeof(MetricsManager), nameof(MetricsManager.LogException),
                new[] { typeof(string), typeof(Exception), typeof(string) }), nameof(LoadErrorDiagnostic));
            using var receipt = new StreamWriter(Path.Combine(directory, "harmony-load-error-popup-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (var input in new[] { ("corrupt", 500, new XRL.Version(2, 0, 212, 32)), ("mod error", 500, new XRL.Version(2, 0, 212, 32)),
                ("older format", 390, new XRL.Version(2, 0, 180, 1)), ("newer format", 501, new XRL.Version(2, 0, 213, 0)) })
            foreach (bool show in new[] { true, false })
            {
                loadErrorInput = input;
                loadErrorFrame = null;
                loadErrorCalls.Clear();
                lastPopup = lastPopupTitle = lastPopupSound = null;
                lastPopupLogged = false;
                Exception error = null;
                try { XRLGame.LoadGame(LoadErrorPath, ShowPopup: show).GetAwaiter().GetResult(); }
                catch (Exception ex) { error = ex; }
                bool shortBody = input.Item1 is "corrupt" or "mod error";
                string expectedError = shortBody ? "fixture save body" : "Save file is the incorrect version (" + input.Item3 + ").";
                string diagnostic = input.Item1 == "mod error" ? "mod diagnostic" : "diagnostic";
                Check(error?.Message == expectedError && (!shortBody || error is InvalidDataException)
                    && loadErrorCalls.SequenceEqual(new[] { "exists", "open", "decompress", "header", "version", "release", "classify", diagnostic })
                    && (show ? lastPopup != null && lastPopupLogged && lastPopupTitle == null && lastPopupSound == "Sounds/UI/ui_notification" : lastPopup == null),
                    "The original load failure changed its diagnostic or popup gating: " + input.Item1 + " / " + error);
                receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { route = input.Item1, show, text = lastPopup,
                    calls = loadErrorCalls, error = error.Message, version = input.Item3.ToString(), path = DataManager.SanitizePathForDisplay(LoadErrorPath),
                    method = loadErrorFrame, mod = LoadErrorModTitle }));
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            (lastPopup, lastPopupTitle, lastPopupSound, lastPopupLogged, placeOutput) = priorPopup;
            loadErrorReader?.Dispose();
            loadErrorReader = null;
            loadErrorFrame = null;
            loadErrorCalls.Clear();
        }
        Console.WriteLine("Load error popups: original corrupt, mod, older and newer format branches, with popup and silent variants.");
    }

    private static void VerifyCyberneticsTerminal(bool chinese, string catalogPath, string auditDirectory)
    {
        const string scope = "QudL10n.Character.Cybernetics";
        var texts = XElement.Load(catalogPath).Elements("string").Where(row => (string)row.Attribute("Context") == scope)
            .ToDictionary(row => (string)row.Attribute("ID"), row => (string)row.Attribute("Value"));
        Check(texts.Count == 52 && texts.Values.All(text => text.EndsWith(StatusMark, StringComparison.Ordinal)), "Incomplete cybernetics resource set.");
        string T(string key, params (string Name, string Value)[] args)
        {
            string output = texts[key];
            foreach (var (name, value) in args)
                output = output.Replace("=" + name + "=", value).Replace("=" + name + "|reviewZhBodySlot=", value);
            return output;
        }
        string Unmark(string text) => text.Replace(StatusMark, "");
        var previous = CyberneticsTerminal.Instance;
        var terminal = new CyberneticsTerminal { Licenses = 6 };
        var ui = Blank<CyberneticsTerminalScreen>();
        AccessTools.Field(typeof(CyberneticsTerminalScreen), "cyberneticsTerminal").SetValue(ui, terminal);
        using var receipt = new StreamWriter(Path.Combine(auditDirectory, "harmony-terminal-cybernetics-" + (chinese ? "zh" : "en") + ".jsonl"));
        void Page(CyberneticsScreen page, Func<string, string> body, Func<string, int, string> option = null, MethodBase producer = null)
        {
            terminal._CurrentScreen = page;
            terminal.Selected = 0;
            page.Update();
            string main = page.MainText;
            var raw = page.Options.ToArray();
            string expected = chinese ? body(main) : main;
            string formatted = StringFormat.ClipText(expected, 67, KeepNewlines: true);
            string[] choices = raw.Select((text, i) => !chinese ? text : option?.Invoke(text, i) ?? texts.GetValueOrDefault(text, text)).ToArray();
            var rows = ui.GetMenuItems().Cast<CyberneticsTerminalLineData>().ToArray();
            Check(rows.Select(row => row.OptionID).SequenceEqual(Enumerable.Range(-1, raw.Length + 1))
                && rows.Select(row => row.Text).SequenceEqual(choices.Prepend(formatted))
                && page.RenderedText.StartsWith(formatted + "\n\n", StringComparison.Ordinal)
                && page.MainText == main && page.Options.SequenceEqual(raw), "Wrong cybernetics page: " + page.GetType().Name
                + " / " + string.Join(" / ", rows.Select(row => row.Text)) + " / expected: " + string.Join(" / ", choices.Prepend(formatted)));
            for (int i = 0; i < choices.Length; i++)
                Check(page.RenderedText.Contains((i == terminal.Selected ? ">" : " ") + (char)('A' + i) + ". "
                    + StringFormat.ClipText("{{|" + choices[i] + "}}", 60, KeepNewlines: true)), "Classic cybernetics option changed: " + raw[i]);
            producer ??= page switch
            {
                CyberneticsScreenGoodbye => page.GetType().GetConstructor(new[] { typeof(bool) }),
                CyberneticsScreenLearn => page.GetType().GetConstructor(Type.EmptyTypes),
                CyberneticsScreenLearnHowMany or CyberneticsScreenLearnUninstall => AccessTools.DeclaredMethod(page.GetType(), "OnUpdate"),
                CyberneticsScreenSimpleText => page.GetType().GetConstructor(new[] { typeof(string), typeof(TerminalScreen), typeof(int) }),
                _ => null,
            };
            if (producer != null)
                receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    token = producer.MetadataToken.ToString("X8"), raw = raw.Prepend(main), shown = choices.Prepend(expected),
                }));
        }
        string Exact(string raw) => T(raw);
        GameObject Object(string id, string display, params string[] tags)
        {
            var obj = new GameObject { Render = new Render { DisplayName = display } };
            GC.SuppressFinalize(obj);
            obj.SetBlueprint(new GameObjectBlueprint { Name = id, Tags = tags.ToDictionary(tag => tag, _ => "true") });
            obj.PronounSetName = "";
            return obj;
        }
        GameObject Implant(string id, string display, int cost, params string[] tags)
        {
            var obj = Object(id, display, tags);
            obj.AddPart(new CyberneticsBaseItem { ParentObject = obj, Cost = cost, Slots = "Hand" }, DoRegistration: false);
            return obj;
        }
        var subject = Object("cybernetics fixture subject", "{{C|岚影}}〔本轮〕");
        var hand = new BodyPart { Type = "Hand", Name = "Left Hand" };
        var freeHand = new BodyPart { Type = "Hand", Name = "Right Hand" };
        var core = new BodyPart { Type = "Body", Name = "Body", Parts = new List<BodyPart> { hand, freeHand } };
        var anatomy = subject.AddPart(new Body { ParentObject = subject, _Body = core }, DoRegistration: false);
        core.ParentBody = hand.ParentBody = freeHand.ParentBody = anatomy;
        var law = new Harmony("hallelujahjeff.qud.zh.cybernetics.terminal.fixture");
        void Hook(MethodBase method, string name) => law.Patch(method, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), name)));
        var oldPlayer = The.Game.Player;
        var oldGenders = Gender.Genders;
        var oldNeuter = Gender.DefaultNeuter;
        var oldPronouns = PronounSet.DefaultPlayer;
        try
        {
            CyberneticsTerminal.Instance = terminal;
            terminal.Subject = subject;
            The.Game.Player = new GamePlayer { _Body = subject };
            Gender.Genders = new StringMap<Gender> { ["neuter"] = Gender.DefaultNeuter = new Gender("neuter", _Subjective: "it", _Reflexive: "itself") };
            PronounSet.DefaultPlayer = new PronounSet(_Subjective: "you", _Reflexive: "yourself");
            Hook(AccessTools.PropertySetter(typeof(CyberneticsTerminal), nameof(CyberneticsTerminal.CurrentScreen)), nameof(FixtureTerminalTransition));
            Hook(AccessTools.Method(typeof(BodyPart), nameof(BodyPart.TryUnequip)), nameof(RefuseFixtureUnequip));
            Hook(AccessTools.Method(typeof(SoundManager), nameof(SoundManager.PlayUISound)), nameof(SkipConsumedUi));
            Page(new CyberneticsScreenMainMenu(), _ => T("Welcome", ("subject", "您")));
            The.Game.Player = oldPlayer;
            Page(new CyberneticsScreenMainMenu(), _ => T("Welcome", ("subject", "{{C|岚影}}")));
            foreach (var page in new CyberneticsScreen[] { new CyberneticsScreenGoodbye(), new CyberneticsScreenLearn(),
                new CyberneticsScreenLearnHowMany(), new CyberneticsScreenLearnUninstall() })
                Page(page, Exact);
            Page(new CyberneticsScreenSimpleText("modded service\r\nuser text", null), raw => raw);

            var install = new CyberneticsScreenInstall();
            var remove = new CyberneticsScreenRemove();
            Page(install, raw => Unmark(T(raw[..raw.IndexOf("\n\n", StringComparison.Ordinal)])) + T("\n\n{{R|<No implants available>}}"));
            Page(remove, raw => Unmark(T(raw[..raw.IndexOf("\n\n", StringComparison.Ordinal)])) + T("\n\n{{R|<no implants installed>}}"));
            var fitted = Implant("cybernetics fixture fitted", "{{W|光学阵列}}〔本轮〕", 1, "CyberneticsOneOnly", "CyberneticsDestroyOnRemoval");
            var costly = Implant("cybernetics fixture larger", "{{C|高阶阵列}}", 8);
            var small = Implant("cybernetics fixture small", "{{G|小型义体}}", 1);
            hand._Cybernetics = fitted;
            terminal.Implants.AddRange(new[] { fitted, costly, small });
            Page(install, Exact, (_, i) => i switch
            {
                0 => Unmark(fitted.BaseDisplayName.Replace("〔本轮〕", "")) + T(" {{R|[already installed]}}"),
                1 => costly.BaseDisplayName + " {{R|" + Unmark(T("Capacity", ("cost", "8"))) + "}}" + StatusMark,
                2 => small.BaseDisplayName + " {{C|" + Unmark(T("Capacity", ("cost", "1"))) + "}}" + StatusMark,
                _ => T("Return to main menu"),
            });

            void Reject(int index, string key, string name)
            {
                terminal.Selected = index;
                install.Activate();
                Check(terminal.CurrentScreen is CyberneticsScreenSimpleText, "Original implant gate was bypassed: " + key);
                Page((CyberneticsScreen)terminal.CurrentScreen, _ => T(key, ("implant", name.Replace("〔本轮〕", ""))));
            }
            Reject(0, "AlreadyPresent", fitted.BaseDisplayName);
            Reject(1, "CapacityShort", costly.BaseDisplayName);
            small.Effects.Add(new Broken { Object = small });
            Reject(2, "Condition", small.BaseDisplayName);

            var locations = new CyberneticsScreenInstallLocation(small);
            Page(locations, Exact, (raw, i) => i == 0 ? T("Replace", ("slot", "左侧手部"), ("implant", fitted.BaseKnownDisplayName.Replace("〔本轮〕", "")),
                ("warning", Unmark(T("{{R|[destroyed on uninstall]}}")))) : i == 1 ? T("Slot", ("slot", "右侧手部")) : T(raw));
            terminal.Selected = 1;
            locations.Activate();
            var result = terminal.CurrentScreen as CyberneticsInstallResult;
            Check(result != null && result.Slot == 1 && result.Slots[result.Slot] == freeHand && result.implant == small && !result.installed,
                "Stock implant and slot selection changed.");
            string Report(string raw, bool installing, string name)
            {
                string begin = installing ? "Installing " : "Uninstalling ";
                string dots = installing ? ".............\n" : "...........\n";
                string connection = "Interfacing with nervous system...................\n";
                string complete = ".....Complete!\n\n";
                string head = installing ? "Congratulations! Your cybernetic implant was successfully installed.\n" : "Congratulations! ";
                string end = installing ? "You are becoming." : "Your cybernetic implant was successfully uninstalled.";
                return raw.Replace(begin + name + dots, Unmark(T(installing ? "Installing" : "Uninstalling", ("implant", name.Replace("〔本轮〕", "")))))
                    .Replace(connection, Unmark(T(connection))).Replace(complete, Unmark(T(complete))).Replace(head, Unmark(T(head))).Replace(end, T(end));
            }
            Page(result, raw => Report(raw, true, small.BaseDisplayName));
            Page(new CyberneticsRemoveResult(fitted), raw => Report(raw, false, fitted.BaseKnownDisplayName));
            var forced = Implant("cybernetics fixture equip", "{{Y|专用义体}}", 1, "CyberneticsUsesEqSlot");
            freeHand._Equipped = Object("fixture held item", "fixture held item");
            var blocked = new CyberneticsInstallResult(forced, new List<BodyPart> { freeHand }, 0);
            blocked.TextComplete();
            Check(blocked.installed && freeHand.Cybernetics == null && terminal.CurrentScreen is CyberneticsScreenSimpleText, "The stock unequip failure changed.");
            Page((CyberneticsScreen)terminal.CurrentScreen, Exact);

            var locked = Implant("cybernetics fixture locked", "{{W|固定阵列}}", 2, "CyberneticsNoRemove", "CyberneticsDestroyOnRemoval");
            hand._Cybernetics = locked;
            Page(remove, Exact, (raw, i) => i == 0 ? T("UninstallChoice", ("slot", "左侧手部"), ("implant", locked.BaseKnownDisplayName),
                ("warning", Unmark(T(" {{R|[cannot be uninstalled]}}")) + Unmark(T(" {{R|[destroyed on uninstall]}}")))) : T(raw));
            remove.Activate();
            Check(hand.Cybernetics == locked && terminal.CurrentScreen is CyberneticsScreenSimpleText, "The original non-removal condition changed.");
            Page((CyberneticsScreen)terminal.CurrentScreen, Exact,
                producer: AccessTools.DeclaredMethod(typeof(CyberneticsScreenRemove), nameof(CyberneticsScreenRemove.Activate)));

            var upgrade = new CyberneticsScreenUpgrade();
            foreach (var (license, free, credits, cost) in new[] { (7, 0, 5, 1), (9, 1, 0, 2), (16, 0, 5, 3), (25, 1, 5, 4) })
            {
                (terminal.Licenses, terminal.FreeLicenses, terminal.Credits) = (license, free, credits);
                Page(upgrade, raw => free == 0 ? T(raw) : Unmark(T(raw[..raw.IndexOf("\nRemember,", StringComparison.Ordinal)]))
                    + T("BaseTier", ("tier", (license - free).ToString())), (raw, i) => i != 0 ? T(raw)
                        : Unmark(T("Upgrade", ("cost", cost.ToString()))) + (credits < cost ? Unmark(T(" {{R|insufficent credits}}")) : "") + StatusMark);
                Check(upgrade.GetUpgradeCost() == cost, "The original license threshold changed.");
            }
            terminal.Credits = 0;
            upgrade.Activate();
            Check(terminal.CurrentScreen is CyberneticsScreenSimpleText && subject.GetIntProperty("CyberneticsLicenses") == 0, "Insufficient credits modified the license.");
            Page((CyberneticsScreen)terminal.CurrentScreen, Exact);
            terminal.Credits = 5;
            upgrade.Activate();
            Check(subject.GetIntProperty("CyberneticsLicenses") == 1 && terminal.CurrentScreen is CyberneticsScreenSimpleText, "The stock upgrade state did not advance.");
            Page((CyberneticsScreen)terminal.CurrentScreen, Exact);

            terminal.LicensesUsed = 3;
            string footer = null;
            upgrade.BeforeRender(null, ref footer);
            Check(footer == (chinese ? T("Footer", ("credits", "5"), ("tier", "25"), ("used", "3")) : " Credits: 5  License Tier: 25  Points Used: 3"), "Wrong modern terminal footer: " + footer);
            var footerSource = AccessTools.Method(typeof(CyberneticsScreen), nameof(CyberneticsScreen.BeforeRender));
            var show = AccessTools.Method(typeof(CyberneticsTerminal), "_ShowTerminal");
            var textType = Assembly.GetExecutingAssembly().GetType("HallelujahJeff.QudZhWorkshopProbe.CyberneticsTerminalText");
            var classic = AccessTools.Method(textType, "ClassicFooter");
            var literal = AccessTools.Method(textType, "Literal");
            Check(PatchProcessor.GetCurrentInstructions(footerSource).Count(op => op.Calls(classic)) == 3
                && PatchProcessor.GetCurrentInstructions(show).Count(op => op.Calls(literal)) == 2, "Classic terminal labels are not bound to their stock writes.");
            foreach (var (prefix, number) in new[] { (" Credits: ", "5"), (" License Tier: ", "25"), (" Points Used: ", "3") })
                Check((string)classic.Invoke(null, new object[] { prefix + number + " " }) == (chinese
                    ? Unmark(T(prefix)) + number + (prefix == " Points Used: " ? StatusMark : "") + " " : prefix + number + " "),
                    "A classic terminal field lost its original value.");
            Check((string)literal.Invoke(null, new object[] { "<more...>" }) == (chinese ? T("<more...>") : "<more...>"), "Wrong classic scroll label.");
        }
        finally
        {
            law.UnpatchAll(law.Id);
            The.Game.Player = oldPlayer;
            Gender.Genders = oldGenders;
            Gender.DefaultNeuter = oldNeuter;
            PronounSet.DefaultPlayer = oldPronouns;
            CyberneticsTerminal.Instance = previous;
        }
        System.Console.WriteLine("Cybernetics terminals: both interfaces, service and learning pages, three install rejections, stock slot and upgrade state, status reports, footer and paging.");
    }
}
