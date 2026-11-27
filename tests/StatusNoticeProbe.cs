using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml;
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
using XRL.World.ZoneParts;
using Stat = XRL.Rules.Stat;
using Stats = XRL.Rules.Stats;

internal static partial class QuestPreviewProbe
{
    private const string StatusMark = "〔第2轮〕";

    private sealed class ArchivePowerFixture
    {
        internal CyberneticsPhaseAdaptiveScope Scope;
        internal GameObject Player;
        internal Cell Cell;
        internal int Region, ChargeCalls;
        internal string Purpose;
        internal readonly List<string> Popups = new();
    }

    private static ArchivePowerFixture archivePower;

    private static bool CaptureArchivePowerPopup(string __0)
    {
        archivePower.Popups.Add(__0);
        return false;
    }

    private static bool GetArchivePhaseOperator(IActivePart __instance, ref GameObject __result)
    {
        if (__instance != archivePower.Scope)
            return true;
        __result = archivePower.Player;
        return false;
    }

    private static bool CaptureArchivePhaseCharge(IActivePart __instance, ref bool __result)
    {
        if (__instance != archivePower.Scope)
            return true;
        archivePower.ChargeCalls++;
        __result = true;
        return false;
    }

    private static bool BlockArchivePhaseEvent(GameObject __instance, Event E, ref bool __result)
    {
        if (__instance != archivePower.Player || E.ID != "InitiateRealityDistortionTransit")
            return true;
        Check(archivePower.ChargeCalls == 1 && archivePower.Purpose == null
            && E.GetGameObjectParameter("Object") == __instance && E.GetGameObjectParameter("Operator") == __instance
            && E.GetGameObjectParameter("Device") == archivePower.Scope.ParentObject && E.GetParameter("Cell") == archivePower.Cell,
            "The adaptive scope changed its original event values or dispatch order.");
        archivePower.Purpose = E.GetStringParameter("Purpose");
        switch (archivePower.Region)
        {
            case 0: RealityStabilized.ShowGenericInterdictMessage(__instance, E); break;
            case 1: RealityStabilized.ShowDistantInterdictMessage(__instance, E); break;
            case 2: RealityStabilized.ShowDualInterdictMessage(__instance, E); break;
        }
        __result = false;
        return false;
    }

    private static void VerifyArchivedAdaptiveScopeAndVehicle(bool chinese, string directory, XRLGame game)
    {
        using var output = new StreamWriter(Path.Combine(directory, "harmony-archived-adaptive-scope-and-vehicle-" + (chinese ? "zh" : "en") + ".jsonl"));
        void Record(string loc, string test, string shown) => output.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { loc, test, shown }));
        var fixture = new Harmony("hallelujahjeff.qud.zh.archive.adaptive-scope-vehicle.fixture");
        void Bind(MethodBase method, string name) => fixture.Patch(method, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), name) { priority = Priority.First });
        var owner = game.Player._Body;
        var oldGenders = Gender.Genders;
        var oldPlayerPronouns = PronounSet.DefaultPlayer;
        GameObject Item(string id, string name)
        {
            var item = CookbookObject(id, name);
            item.Physics = new Physics { ParentObject = item };
            item.GenderName = "neuter";
            item.PronounSetName = "";
            return item;
        }
        archivePower = new ArchivePowerFixture { Player = owner };
        try
        {
            Gender.Genders = new StringMap<Gender> { ["neuter"] = new Gender("neuter", _Subjective: "it", _PossessiveAdjective: "its") };
            PronounSet.DefaultPlayer = new PronounSet(_Subjective: "you", _Objective: "you", _PossessiveAdjective: "your");
            Bind(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.Show)), nameof(CaptureArchivePowerPopup));
            Bind(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowFail), new[] { typeof(string), typeof(bool), typeof(bool), typeof(bool) }),
                nameof(CaptureArchivePowerPopup));
            Bind(AccessTools.DeclaredMethod(typeof(IActivePart), nameof(IActivePart.GetActivePartFirstSubject), Type.EmptyTypes), nameof(GetArchivePhaseOperator));
            Bind(AccessTools.DeclaredMethod(typeof(IActivePart), nameof(IActivePart.ConsumeCharge), new[] { typeof(int?), typeof(int?) }), nameof(CaptureArchivePhaseCharge));
            Bind(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.FireEvent), new[] { typeof(Event) }), nameof(BlockArchivePhaseEvent));
            var scope = new CyberneticsPhaseAdaptiveScope { ParentObject = Item("adaptive-scope", "scope") };
            archivePower.Scope = scope;
            archivePower.Cell = new Zone(8, 8).GetCell(2, 4);
            var target = Item("phase-target", "target");
            var bullet = Item("phase-projectile", chinese ? "{{C|子弹}}〔本轮〕" : "{{C|bullet}}");
            foreach (var (sync, sample, targetPhase, bulletPhase, region) in new[] {
                (false, "desync-omni", 1, 3, 0), (false, "desync-add", 1, 1, 1), (false, "desync-remove", 2, 2, 2),
                (true, "sync-remove", 1, 2, 0), (true, "sync-add", 2, 1, 2), (true, "sync-silent", 1, 1, 0),
            })
            {
                target.Effects.Clear();
                bullet.Effects.Clear();
                if (targetPhase == 2) target.Effects.Add(new Phased(1));
                if (bulletPhase == 2) bullet.Effects.Add(new Phased(1));
                if (bulletPhase == 3) bullet.Effects.Add(new Omniphase());
                Check(target.GetPhase() == targetPhase && bullet.GetPhase() == bulletPhase, "Wrong initial projectile or target phase.");
                archivePower.Region = region;
                archivePower.ChargeCalls = 0;
                archivePower.Purpose = null;
                archivePower.Popups.Clear();
                object[] args = sync ? new object[] { bullet, target, archivePower.Cell, true, true, true }
                    : new object[] { bullet, target, archivePower.Cell, false, false, true, true, true };
                AccessTools.DeclaredMethod(typeof(CyberneticsPhaseAdaptiveScope), sync ? "TrySyncPhase" : "TryDesyncPhase").Invoke(scope, args);
                bool silent = sample == "sync-silent";
                Check((bool)args[^1] != silent && !(bool)args[^2] && !(bool)args[^3] && bullet.GetPhase() == bulletPhase
                    && archivePower.ChargeCalls == (silent ? 0 : 1), "The rejected phase change altered charge ordering, projectile state or flags.");
                string english = "You cannot alter spacetime through " + (region == 2 ? "either the normality lattice in your local region or the local region you're trying to interact with"
                    : "the normality lattice in the local region") + ", in order to alter the phase of " + bullet.t() + ".";
                string area = region == 0 ? "当前位置" : region == 1 ? "目标区域" : "当前位置或目标区域";
                string zh = "你无法突破" + area + "的常态晶格来改变时空，因此无法改变{{C|子弹}}的相位。" + StatusMark;
                Check(archivePower.Popups.SequenceEqual(silent ? Array.Empty<string>() : new[] { chinese ? zh : english }),
                    "The real phase purpose did not reach the localized interdict popup: " + sample + " / "
                    + string.Join(" / ", archivePower.Popups) + " expected " + (chinese ? zh : english));
                Record("LOC-002263", sample, archivePower.Popups.SingleOrDefault());
            }

            var vehicle = Item("powered-vehicle", chinese ? "{{Y|履带车}}" : "{{Y|crawler}}");
            var cell = Item("drained-cell", chinese ? "{{C|化学电池}}〔本轮〕" : "{{C|chem cell}}");
            var effect = new VehicleUnpowered { Object = vehicle };
            game.Player._Body = vehicle;
            string vehicleName = vehicle.t(WithoutTitles: true, Short: true, SecondPerson: false);
            var socket = new EnergyCellSocket { ParentObject = vehicle };
            foreach (string test in new[] { "no-socket", "missing-cell", "missing-core", "drained" })
            {
                if (test == "missing-cell") vehicle.AddPart(socket, DoRegistration: false);
                socket.SlotType = test == "missing-core" ? "PowerCore" : "EnergyCell";
                socket.Cell = test == "drained" ? cell : null;
                string en = test == "no-socket" ? vehicle.Does("lack", WithoutTitles: true, Short: true, SecondPerson: false) + " the power to act."
                    : test == "drained" ? cell.Does("are") + " drained or nearly drained.\n\nRecharge or replace " + cell.it + " to power " + vehicleName + "."
                    : "Insert " + Grammar.A(socket.GetSlotTypeName()) + " to power " + vehicleName + ".";
                string zh = test == "no-socket" ? "{{Y|履带车}}缺少行动所需的电力。" : test == "drained"
                    ? "{{C|化学电池}}的电量已耗尽或所剩无几。\n\n请给电池充电或更换电池，为{{Y|履带车}}供电。"
                    : "请装入" + (test == "missing-core" ? "动力核心" : "电池") + "，给{{Y|履带车}}供电。" + StatusMark;
                archivePower.Popups.Clear();
                effect.PreventActionMessage(owner);
                Check(!effect.HandleEvent(new CanChangeMovementModeEvent { Object = vehicle, ShowMessage = false }) && archivePower.Popups.Count == 0,
                    "The power warning reached a bystander or a silent movement check.");
                Check(!effect.HandleEvent(new CanChangeMovementModeEvent { Object = vehicle, ShowMessage = true })
                    && archivePower.Popups.SequenceEqual(new[] { chinese ? zh : en }) && socket.Cell == (test == "drained" ? cell : null),
                    "The vehicle warning changed the movement result, socket, or popup: " + test + " / "
                    + string.Join(" / ", archivePower.Popups) + " expected " + (chinese ? zh : en));
                Record("LOC-002459", test, archivePower.Popups.Single());
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            game.Player._Body = owner;
            Gender.Genders = oldGenders;
            PronounSet.DefaultPlayer = oldPlayerPronouns;
            archivePower = null;
        }
        Console.WriteLine("Archive adaptive scope and vehicle: five phase producers reached the original popups, plus four vehicle power states and silent guards.");
    }

    private static void VerifyStatusNotices(bool chinese, string workshop, string catalog, string stock, string auditDirectory)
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
        core.Game.IntGameState = new Dictionary<string, int>();
        core.Game.StringGameState = new Dictionary<string, string>();
        core.Game.ObjectGameState = new Dictionary<string, object>();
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
            VerifyFoodAndSetup(chinese, catalog, core, stock, auditDirectory);
            VerifyTonicUse(chinese);
            VerifyTonicTargeting(chinese, core);
            VerifyAutoexploreReasons(chinese, core, auditDirectory);
            VerifyBlackMoteNotices(chinese, stock, catalog, auditDirectory);
            VerifyStandaloneStatusPhrases(chinese, catalog, auditDirectory);
            var localeMod = Blank<ModInfo>();
            localeMod.ID = ScopedStringLoadPatch.ModId;
            string bundledStrings = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
            WithWorkshopStatusStrings(chinese, workshop, () =>
            {
                WithProbeStringLayer(chinese, () => new[] { bundledStrings },
                    () =>
                    {
                        VerifyHostileSpotNotices(chinese, actor, other, core, auditDirectory);
                        VerifySeekerHunters(chinese);
                    }, localeMod, standaloneOnly: true);
                VerifyCombatDisplayParts(chinese, actor);
                WithProbeStringLayer(chinese, () => new[] { bundledStrings },
                    () => VerifySeveredLimbNames(chinese, actor), localeMod, standaloneOnly: true);
                WithProbeStringLayer(chinese, () => new[] { bundledStrings },
                    () => VerifyTwoHeadedReasons(chinese, actor, other, auditDirectory), localeMod, standaloneOnly: true);
                WithProbeStringLayer(chinese, () => new[] { bundledStrings },
                    () => VerifyChimericGrowth(chinese, stock, auditDirectory, core), localeMod, standaloneOnly: true);
                WithProbeStringLayer(chinese, () => new[] { bundledStrings },
                    () =>
                    {
                        VerifyBurningAndIllness(chinese, core, auditDirectory);
                        VerifySleepLifecycle(chinese, core, auditDirectory);
                        VerifyExaminerProgress(chinese, core.Game, auditDirectory);
                        VerifyConfiguredCreaturePhases(chinese, core.Game, stock, auditDirectory);
                        VerifyConfiguredDeathMessage(chinese, core, stock, catalog, auditDirectory);
                        VerifyNativeEffectNotices(chinese, core, auditDirectory);
                        VerifyHarvestNotices(chinese, core, auditDirectory);
                        VerifyBuddedCloneNotices(chinese, core, auditDirectory);
                        VerifyPrecognitionRevert(chinese, core, auditDirectory);
                        VerifyAmbientStabilization(chinese, core, auditDirectory);
                        VerifyStasisOptionalAppearance(chinese);
                        VerifySpontaneousCombustion(chinese, core, auditDirectory);
                        VerifyDepartedStarshipAccess(chinese, core, auditDirectory);
                        VerifyNativeCookingTrigger(chinese, core, auditDirectory);
                        VerifyNativeCookingFixedNotices(chinese, core, auditDirectory);
                        VerifyBlinkEscapeLog(chinese, core, auditDirectory);
                        VerifyNativeLevelUp(chinese, core, auditDirectory);
                    }, localeMod, standaloneOnly: true);
                VerifyCombatNotices(chinese, core, stock, workshop, catalog, auditDirectory);
                VerifyArchivedLatchReleaseTemplates(chinese, catalog);
                VerifyIdentificationPopups(chinese, core.Game);
                VerifyMeleeNotices(chinese, core);
                VerifyMeleeGuards(chinese, core);
                VerifyStatusFeedback(chinese, core, catalog, stock, auditDirectory);
                VerifyAmmoText(chinese);
                VerifyExpandedDirections(chinese);
                VerifyRepairDisplays(chinese, core, stock, workshop);
                VerifyLiquidNotices(chinese, core, stock, workshop, catalog, auditDirectory);
                WithStandaloneHistorySpice(chinese, catalog, stock, auditDirectory, (_, historyMod) =>
                {
                    VerifyAnimationTraitSpice(chinese);
                    WithProbeStringLayer(chinese, () => new[] { bundledStrings },
                        () =>
                        {
                            VerifyDismemberNotices(chinese, The.Player);
                            VerifyDecapitationArchive(chinese);
                            VerifyRebukeJournal(chinese);
                        }, historyMod, standaloneOnly: true);
                });
                VerifyRewardAndSpeech(chinese, actor, other, catalog, stock, auditDirectory);
                VerifyVillageDiscovery(chinese, core.Game, actor, other);
                VerifyVillageSpeech(chinese, catalog);
                VerifyVillageBooksAndInscriptions(chinese, core.Game);
                VerifyEskhindSonnet(chinese, core.Game, catalog);
                VerifyEndingDisplays(chinese, core, catalog, auditDirectory);
                VerifyAscensionDisplays(chinese, core);
                VerifyCreatureNotices(chinese, core, actor, other, workshop, catalog, stock, auditDirectory);
                VerifyRemainingNotices(chinese, core, actor, other, catalog);
                WithProbeStringLayer(chinese, () => new[] { bundledStrings },
                    () =>
                    {
                        VerifyArchiveJournalInputs(chinese, core.Game.Player.Body);
                        VerifyWakingDreamBindings(chinese);
                        VerifyMedassistCapacity(chinese, core.Game.Player.Body);
                    }, localeMod);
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
                VerifyDamageDeaths(chinese, core, stock, catalog, auditDirectory);
                VerifySpecialDeaths(chinese, core, catalog, auditDirectory);
                VerifyReviewedDescriptions(chinese, catalog, stock);
                VerifyNativeAddressDateArchive(chinese, catalog);
                VerifyEquipmentDisplayRoutes(chinese, core.Game);
            });
            VerifyNativeBaetylRewards(chinese, stock, catalog, auditDirectory);
        }
        finally
        {
            XRLCore.Core = oldCore;
            Gender.Genders = oldGenders;
            PronounSet.DefaultPlayer = oldPronouns;
        }
        System.Console.WriteLine("Status notices: 3 stock autoexplore exits, 17 effect states and original visibility rules verified.");
    }

    private static void VerifyStasisOptionalAppearance(bool chinese)
    {
        const string scope = "DefensiveStasisGenerator Appear Message";
        const string key = "=subject.A.name= =subject.verb#appearVerb= =appearExtra==endmark=";
        var source = AccessTools.DeclaredMethod(typeof(DefensiveStasisGenerator), nameof(DefensiveStasisGenerator.HandleEvent),
            new[] { typeof(BeforeApplyDamageEvent) });
        Check(StockFrames(source, scope)[scope] == key, "The original stasis event lost its appearance frame.");
        var field = CookbookObject("Stasis appearance fixture", chinese ? "{{C|停滞场}}" : "{{C|stasis field}}");
        foreach (var (extra, end, suffix) in new[] {
            (null, null, "。"), (" 陡然扩散 ", null, "（陡然扩散）。"), (null, "!", "！"), ("一闪", "!", "（一闪）！"),
        })
        {
            if (!chinese && (extra == null || end == null))
                continue;
            string Render(ReplaceBuilder builder)
            {
                builder.SetSubject(field).SetArgument("appearVerb", "appear");
                if (extra != null)
                    builder.SetArgument("appearExtra", extra);
                if (end != null)
                    builder.SetArgument("endmark", end);
                return builder.ToString();
            }
            string displayed = Render(XRL.Language.Strings._T(scope, key));
            Check(displayed == (chinese ? "{{C|停滞场}}出现了" + suffix + StatusMark : Render(key.StartReplace())),
                "The original stasis frame dropped its configured optional values or language fallback: " + displayed);
        }
        Console.WriteLine("Stasis appearance: original frame, absent and supplied optional arguments, color and English fallback.");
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
            var captured = new AfterExamineCriticalFailureEvent { Actor = viewer, Item = item };
            AccessTools.DeclaredMethod(typeof(IExamineEvent), "Setup").Invoke(captured, null);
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

            void DestroyAndIdentify(string id)
            {
                captured.Actor = viewer;
                captured.Item = null;
                captured.TinkeringBlueprint = id;
                captured.Complexity = 4;
                captured.IdentifyIfDestroyed = true;
                captured.PriorDesc = "the stored disguise";
                captured.KnownDesc = "a stored blueprint";
                captured.PriorPastVerbToBe = " was";
                lastPopup = null;
                Check(Identify(captured) && game.BlueprintsSeen.Contains(id)
                    && captured.PriorDesc == "the stored disguise" && captured.KnownDesc == "a stored blueprint",
                    "The destroyed examination altered its saved descriptions or discovery state.");
            }
            const string fallback = "You realize the stored disguise was a stored blueprint!";
            DestroyAndIdentify("Snapshotted identification fixture");
            Check(lastPopup == (chinese ? "你认出刚才的" + disguise + "原来是" + name + "！" + StatusMark : fallback),
                "The names from native Setup were not used after the item disappeared: " + lastPopup);
            captured.Reset();
            DestroyAndIdentify("Reset identification fixture");
            Check(lastPopup == (chinese ? "你认出刚才的stored disguise原来是stored blueprint！" + StatusMark : fallback),
                "The pooled examine event retained the previous item names: " + lastPopup);
            Console.WriteLine("Identification snapshot: original setup, destroyed item names, pooled reset and English fallback.");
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
    private static (GameObject Sample, int Created, int Discarded) examinerVariant;

    private static bool CreateExaminerVariant(string Blueprint, ref GameObject __result)
    {
        Check(Blueprint == examinerVariant.Sample.Blueprint, "Examination changed the blueprint used for the sample.");
        examinerVariant.Created++;
        __result = examinerVariant.Sample;
        return false;
    }

    private static bool DiscardExaminerVariant(GameObject __instance, ref bool __result)
    {
        Check(__instance == examinerVariant.Sample, "Examination discarded the wrong temporary item.");
        examinerVariant.Discarded++;
        __result = true;
        return false;
    }

    private static void VerifyExaminerProgress(bool chinese, XRLGame game, string directory)
    {
        var cache = AccessTools.DeclaredField(typeof(Examiner), "Samples");
        var randomCache = AccessTools.DeclaredField(typeof(Examiner), "RandomSamples");
        var oldCache = cache.GetValue(null);
        var oldRandomCache = randomCache.GetValue(null);
        var oldKnowledge = Examiner.UnderstandingTable;
        var oldSeen = game.BlueprintsSeen;
        var oldPlayer = game.Player;
        var oldGenders = Gender.Genders;
        var fixture = new Harmony("qud.zh.examiner.progress");
        void Prefix(MethodBase method, string name) => fixture.Patch(method, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), name));
        GameObject Object(string id, string name)
        {
            var obj = CookbookObject(id, name);
            obj.GenderName = "neuter";
            obj.Render.Visible = true;
            obj.Physics = new Physics { ParentObject = obj };
            return obj;
        }
        string unknown = chinese ? "{{Y|奇异器物}}" : "{{Y|strange artifact}}";
        string partial = chinese ? "{{M|旧式枪械}}" : "{{M|old firearm}}";
        string known = chinese ? "{{C|光束枪}}" : "{{C|ray gun}}";
        string similar = chinese ? "{{B|光束步枪}}" : "{{B|ray rifle}}";
        const string partialSound = "sfx_artifact_examination_success_partial";
        const string totalSound = "sfx_artifact_examination_success_total";
        var actor = Object("Examiner player", "traveler");
        var other = Object("Examiner NPC", "observer");
        try
        {
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.IsVisible), Type.EmptyTypes), nameof(FixtureArcVisibility));
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.CreateSample), new[] { typeof(string) }), nameof(CreateExaminerVariant));
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Obliterate)), nameof(DiscardExaminerVariant));
            game.Player = new GamePlayer { _Body = actor };
            game.BlueprintsSeen = new HashSet<string>();
            Gender.Genders = new StringMap<Gender>
            {
                ["neuter"] = new Gender("neuter", _Subjective: "it", _Objective: "it", _PossessiveAdjective: "its", _UseBareIndicative: true),
                ["plural"] = new Gender("plural", _Plural: true, _Subjective: "they", _Objective: "them", _PossessiveAdjective: "their", _UseBareIndicative: true),
            };
            Examiner.ResetGlobals();
            var sampleCache = new Dictionary<string, GameObject>
            {
                ["unknown"] = Object("Unknown sample", unknown),
                ["partial"] = Object("Partial sample", partial),
                ["known"] = Object("Known-looking sample", known),
            };
            cache.SetValue(null, sampleCache);
            randomCache.SetValue(null, new Dictionary<string, GameObject>());
            using var receipt = new StreamWriter(Path.Combine(directory, "harmony-examiner-progress-" + (chinese ? "zh" : "en") + ".jsonl"));
            Examiner Setup(string route, string alternate = "partial", string initial = "unknown", bool variant = false)
            {
                var item = Object("Examiner " + route, known);
                item.GetBlueprint().Parts["Examiner"] = new GamePartBlueprint("Examiner") {
                    Parameters = new Dictionary<string, string> { ["Complexity"] = variant ? "2" : "4" },
                };
                var examiner = new Examiner { ParentObject = item, Complexity = 4, EpistemicStatus = 0,
                    KeepTile = true, Unknown = initial, Alternate = alternate };
                item.AddPart(examiner, DoRegistration: false);
                item.RegisterEvent(examiner, PooledEvent<GetDisplayNameEvent>.ID);
                examinerVariant = default;
                if (variant)
                {
                    var sample = Object(item.Blueprint, similar);
                    sample.AddPart(new Examiner { ParentObject = sample, Complexity = 2, EpistemicStatus = 2, KeepTile = true }, DoRegistration: false);
                    examinerVariant.Sample = sample;
                }
                lastPopup = lastPopupSound = null;
                stepOutput.Clear();
                return examiner;
            }
            void Verify(string route, Examiner examiner, int understanding, int status, bool seen, string sound, string expected,
                int samples = 0)
            {
                Check(examiner.Understanding == understanding && examiner.GetEpistemicStatus() == status
                    && game.BlueprintsSeen.Contains(examiner.ParentObject.Blueprint) == seen
                    && examinerVariant.Created == samples && examinerVariant.Discarded == samples
                    && stepOutput.Count == 0 && lastPopup == expected && lastPopupSound == sound,
                    "The original examiner state, temporary item, or popup differed: " + route + " / " + lastPopup + " / " + expected
                    + " / knowledge=" + examiner.Understanding + " / status=" + examiner.GetEpistemicStatus());
                receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    route, understanding, status, seen, popup = lastPopup, sound, samples,
                }));
            }
            string Identify(string from, string to) => chinese ? "你认出" + from + "是" + to + "。"
                : "You identify the " + from + " as " + (to == partial ? "an " : "a ") + to + ".";
            string Memorize(string label) => chinese ? "你记住了辨认" + label + "的特征。"
                : "You commit the distinguishing characteristics of the " + label + " to memory.";
            string Progress(string label) => chinese ? "你对" + label + "多了些了解。"
                : "You make some progress understanding the " + label + ".";
            string LooksLike = chinese ? "它似乎是" + partial + "。" : "It seems to be an " + partial + ".";

            foreach (bool unchanged in new[] { false, true })
            {
                string suffix = unchanged ? "-match" : "-change";
                string route = "make-partial" + suffix;
                var examiner = Setup(route, unchanged ? "unknown" : "partial");
                Check(examiner.ParentObject.MakePartiallyUnderstood(ShowMessage: true), "The original partial identification did not advance.");
                Verify(route, examiner, 3, 1, true, partialSound, unchanged ? Memorize(unknown) : Identify(unknown, partial));

                route = "make-full" + suffix;
                examiner = Setup(route, initial: unchanged ? "known" : "unknown");
                Check(examiner.ParentObject.MakeUnderstood(ShowMessage: true), "The original full identification did not advance.");
                Verify(route, examiner, 4, 2, true, totalSound, unchanged ? Memorize(known) : Identify(unknown, known));

                route = "result-partial" + suffix;
                examiner = Setup(route, unchanged ? "unknown" : "partial");
                examiner.ResultPartialSuccess(actor, 1);
                Verify(route, examiner, 1, 1, false, partialSound, Progress(unknown) + (unchanged ? "" : chinese ? LooksLike : " " + LooksLike));

                route = "result-variant" + suffix;
                examiner = Setup(route, unchanged ? "unknown" : "partial", variant: true);
                examiner.ResultPartialSuccess(actor, 2);
                string variant = chinese ? (unchanged ? "它可能是" : "它似乎是" + partial + "，大概是") + similar + "的一种变体"
                    + (unchanged ? "，你现在应该能认出普通的" : "。你现在应该能认出普通的") + similar + "了。"
                    : (unchanged ? " You think it's" : " It seems to be an " + partial + ", and you think it's")
                    + " probably a variety of " + similar + (unchanged ? ", and you believe" : "; you believe")
                    + " you would be able to recognize an ordinary one of those now.";
                Verify(route, examiner, 2, 1, false, partialSound, Progress(unknown) + variant, samples: 1);
            }
            var completed = Setup("result-complete");
            completed.ResultPartialSuccess(actor, 4);
            Verify("result-complete", completed, 4, 2, false, totalSound, Identify(unknown, known));
            var silent = Setup("make-silent");
            Check(silent.ParentObject.MakePartiallyUnderstood() && silent.ParentObject.MakeUnderstood() && !silent.ParentObject.MakeUnderstood(ShowMessage: true),
                "The original silent or already-known branch changed.");
            Verify("make-silent", silent, 4, 2, true, null, null);
            var npc = Setup("result-npc");
            npc.ResultPartialSuccess(other, 1);
            Verify("result-npc", npc, 1, 0, false, null, null);
            var failed = Setup("result-failure");
            failed.ResultFailure(actor);
            Verify("result-failure", failed, 0, 0, false, "sfx_artifact_examination_noProgress",
                chinese ? "你还是没弄清" + unknown + "是什么。" : "You are puzzled by the " + unknown + ".");
            var confused = Setup("result-confusion");
            confused.ResultFakeConfusionFailure(actor);
            Verify("result-confusion", confused, 0, 0, false, "sfx_artifact_examination_fail",
                chinese ? "你觉得自己可能弄坏了" + unknown + "……" : "You think you broke it...");
            var plural = Setup("result-partial-plural");
            sampleCache["unknown"].GenderName = sampleCache["partial"].GenderName = "plural";
            plural.ParentObject.GenderName = "plural";
            Check(plural.ParentObject.IsPlural, "The original examiner did not use the plural property of its disguised name.");
            plural.ResultPartialSuccess(actor, 1);
            Verify("result-partial-plural", plural, 1, 1, false, partialSound, Progress(unknown)
                + (chinese ? "它们似乎是" + partial + "。"
                    : " They seem to be " + plural.ParentObject.an(int.MaxValue, null, null, AsIfKnown: false, Single: true) + "."));
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            cache.SetValue(null, oldCache);
            randomCache.SetValue(null, oldRandomCache);
            Examiner.UnderstandingTable = oldKnowledge;
            game.BlueprintsSeen = oldSeen;
            game.Player = oldPlayer;
            Gender.Genders = oldGenders;
            examinerVariant = default;
        }
        Console.WriteLine("Examiner progress: original before and after snapshots, variant disposal, knowledge, and popup choices.");
    }

    private static string foodFailure;

    private static (int Phase, string Action, int Logs) configuredPhase;
    private static readonly List<(GameObject Object, int LogCount)> configuredSplitSpawns = new();

    private static XElement ConfiguredCombatFixtureXml(string path)
    {
        using var reader = XmlReader.Create(path, new XmlReaderSettings { CheckCharacters = false });
        return XElement.Load(reader);
    }

    private static bool RecordNephalAction(NephalProperties __instance, string Action)
    {
        configuredPhase = (__instance.Phase, Action, stepOutput.Count);
        return false;
    }

    private static bool CreateConfiguredSplit(string Blueprint, ref GameObject __result)
    {
        __result = CookbookObject(Blueprint, "offspring");
        __result.Physics = new Physics { ParentObject = __result };
        configuredSplitSpawns.Add((__result, stepOutput.Count));
        return false;
    }

    private static void VerifyConfiguredCreaturePhases(bool chinese, XRLGame game, string stock, string directory)
    {
        var input = ConfiguredCombatFixtureXml(Path.Combine(stock, "ObjectBlueprints", "Creatures.xml"));
        XElement Part(string blueprint, string name) => input.Elements("object").Single(obj => (string)obj.Attribute("Name") == blueprint)
            .Elements("part").Single(part => (string)part.Attribute("Name") == name);
        var zone = new Zone(80, 25);
        GameObject Creature(string blueprint, string name)
        {
            var obj = CookbookObject(blueprint, name);
            obj.GenderName = "neuter";
            obj.Render.Visible = true;
            obj.Physics = new Physics { ParentObject = obj, _CurrentCell = zone.GetCell(7, 7) };
            obj.Statistics["Hitpoints"] = new Statistic(new StatisticBlueprint { Name = "Hitpoints", Minimum = 0 }) { _Value = 100, Owner = obj };
            return obj;
        }
        var fixture = new Harmony("qud.zh.configured-creature-phases");
        void Prefix(MethodBase method, string name) => fixture.Patch(method, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), name));
        var preloaded = AccessTools.DeclaredField(typeof(NephalProperties), "Preloaded");
        object priorPreload = preloaded.GetValue(null);
        var priorPlayer = game.Player;
        try
        {
            var replace = AccessTools.DeclaredMethod(typeof(ConfiguredCombatNoticePatch), "Replace");
            foreach (var original in new[] {
                AccessTools.DeclaredMethod(typeof(NephalProperties), nameof(NephalProperties.HandleEvent), new[] { typeof(TookDamageEvent) }),
                AccessTools.DeclaredMethod(typeof(SplitOnDeath), nameof(SplitOnDeath.Split)),
            })
                Check(PatchProcessor.GetCurrentInstructions(original).Count(op => op.Calls(replace)) == 1,
                    "The original configured creature did not bind one guarded message lookup: " + original);
            preloaded.SetValue(null, true);
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.IsVisible), Type.EmptyTypes), nameof(FixtureArcVisibility));
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.PlayWorldSound)), nameof(SkipConsumedUi));
            Prefix(AccessTools.DeclaredMethod(typeof(CombatJuice), nameof(CombatJuice.cameraShake)), nameof(SkipConsumedUi));
            Prefix(AccessTools.DeclaredMethod(typeof(NephalProperties), nameof(NephalProperties.ExecuteAction)), nameof(RecordNephalAction));
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Create), new[] { typeof(string) }), nameof(CreateConfiguredSplit));
            Prefix(AccessTools.Method(typeof(Cell), nameof(Cell.AddObject), new[] { typeof(GameObject), typeof(bool), typeof(bool),
                typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(string), typeof(string), typeof(GameObject),
                typeof(GameObject), typeof(GameObject), typeof(GameObject), typeof(List<GameObject>), typeof(IEvent) }), nameof(PlaceConfiguredGas));
            var attacker = Creature("Phase attacker", chinese ? "{{Y|旅人}}" : "{{Y|wanderer}}");
            game.Player = new GamePlayer { _Body = attacker };
            using var receipt = new StreamWriter(Path.Combine(directory, "harmony-configured-creature-phases-" + (chinese ? "zh" : "en") + ".jsonl"));
            void Reset()
            {
                stepOutput.Clear();
                lastStepLogColor = null;
                lastPopup = null;
                configuredPhase = default;
                configuredSplitSpawns.Clear();
                configuredGasMoves.Clear();
            }
            void Verify(string route, string raw, string expected, int? phase = null, int spawns = 0)
            {
                string message = stepOutput.Count == 1 ? stepOutput[0].Message : null;
                Check(lastPopup == null && stepOutput.Count == (expected == null ? 0 : 1) && message == expected,
                    "An original creature phase message or channel changed: " + route + " / " + message + " / " + expected);
                receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    route, raw, message, phase, action = configuredPhase.Action, colored = lastStepLogColor,
                    spawns, ordered = configuredSplitSpawns.All(spawn => spawn.LogCount == stepOutput.Count),
                }));
            }
            void Phase(string blueprint, string key, int health, bool visible, string localized, string custom = null)
            {
                var stockPart = Part(blueprint, "NephalProperties");
                string raw = custom ?? (string)stockPart.Attribute("PhaseMessage");
                string action = (string)stockPart.Attribute("PhaseAction");
                var target = Creature(blueprint, chinese ? "{{M|晶壳巨兽}}〔本轮〕" : "{{M|crystalline beast}}");
                target.Render.Visible = visible;
                target.GetStat("Hitpoints").Penalty = 100 - health;
                Check(target.GetHPPercent() == health, "The creature fixture did not reach the intended HP gate.");
                var nephal = new NephalProperties { ParentObject = target, PhaseAction = action, PhaseMessage = raw,
                    PhaseHealth = (int?)stockPart.Attribute("PhaseHealth") ?? 50 };
                var attack = new TookDamageEvent { Object = target, Actor = attacker };
                Reset();
                nephal.HandleEvent(attack);
                int phase = health <= nephal.PhaseHealth ? 2 : 1;
                Check(nephal.Phase == phase && nephal.PhaseMessage == raw && nephal.PhaseAction == action
                    && configuredPhase == (phase == 2 ? (2, action, 0) : default),
                    "The original creature transitioned in the wrong order or rewrote its configured action.");
                string expected = phase != 2 || !visible || raw.Length == 0 ? null
                    : chinese && localized != null ? localized : GameText.VariableReplace(raw, target, attacker);
                Verify(key, raw, expected, phase: nephal.Phase);
                Reset();
                nephal.HandleEvent(attack);
                Check(configuredPhase == default, "A later hit repeated the original phase action.");
                Verify(key + "-repeat", raw, null, phase: nephal.Phase);
            }
            Phase("BaseNephal", "phase-beam", 50, true, "{{M|晶壳巨兽}}的晶壳裂成分形纹样！" + StatusMark);
            Phase("Bethsaida", "phase-split", 49, true, "{{M|晶壳巨兽}}从自己的镜面晶壳中挤了出来！" + StatusMark);
            Phase("BaseNephal", "phase-hidden", 50, false, null);
            Phase("BaseNephal", "phase-above", 51, true, null);
            Phase("Bethsaida", "phase-empty", 50, true, null, custom: "");
            Phase("BaseNephal", "phase-custom", 50, true, null, custom: "=subject.name= calls to =object.name=.");

            var splitConfig = Part("Conjoined Girshling", "SplitOnDeath");
            string splitText = (string)splitConfig.Attribute("Message");
            void Split(string route, string raw, string amount, bool visible, string localized)
            {
                Reset();
                var obj = Creature("Conjoined Girshling", chinese ? "{{C|连体吉尔什幼体}}〔本轮〕" : "{{C|conjoined girshling}}");
                obj.Render.Visible = visible;
                obj.Render.RenderLayer = 10;
                var part = new SplitOnDeath { ParentObject = obj, Blueprint = (string)splitConfig.Attribute("Blueprint"), Amount = amount, Message = raw };
                obj.CurrentCell.Objects.Add(obj);
                try
                {
                    part.Split();
                }
                finally
                {
                    obj.CurrentCell.Objects.Remove(obj);
                }
                int count = int.Parse(amount);
                Check(part.Message == raw && part.Amount == amount && configuredSplitSpawns.Count == count
                    && configuredSplitSpawns.All(spawn => spawn.Object.Blueprint == part.Blueprint && spawn.LogCount == stepOutput.Count)
                    && configuredGasMoves.SequenceEqual(configuredSplitSpawns.Select(spawn => spawn.Object))
                    && (count == 0 || configuredGasMoves[0].CurrentCell == obj.CurrentCell)
                    && (count < 2 || configuredGasMoves[1].CurrentCell != null && configuredGasMoves[1].CurrentCell != obj.CurrentCell),
                    "The original split changed offspring, count, placement or emission order.");
                string expected = visible && count > 0 && !string.IsNullOrEmpty(raw)
                    ? chinese && localized != null ? localized : GameText.VariableReplace(raw, obj) : null;
                Verify(route, raw, expected, spawns: count);
            }
            Split("split-configured", splitText, (string)splitConfig.Attribute("Amount"), true, "{{C|连体吉尔什幼体}}裂成了两半！" + StatusMark);
            string native = Strings._S("Bethsaida Lair Maker - SplitOnDeath Message", splitText);
            Split("split-native", native, "2", true, null);
            Split("split-hidden", splitText, "2", false, null);
            Split("split-zero", splitText, "0", true, null);
            Split("split-custom", "=subject.name= duplicates.", "2", true, null);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            preloaded.SetValue(null, priorPreload);
            game.Player = priorPlayer;
            configuredSplitSpawns.Clear();
            configuredGasMoves.Clear();
            configuredPhase = default;
            stepOutput.Clear();
        }
        Console.WriteLine("Configured creature phases: original HP gates, action before log, visible and hidden output, and offspring placement.");
    }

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

    private static void VerifyFoodAndSetup(bool chinese, string catalog, XRLCore core, string stock, string auditDirectory)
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
            void EatFood(Food chosen)
            {
                foodFailure = lastPopup = null;
                foodFlow.Clear();
                var request = new InventoryActionEvent { Actor = actor, Item = chosen.ParentObject, Command = "Eat" };
                chosen.HandleEvent(request);
            }
            void Eat() => EatFood(food);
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
            var wanted = rows.Select(row => ((string)row.Attribute("Context"))[flavorScope.Length..]).ToHashSet(StringComparer.Ordinal);
            var stockFlavors = new Dictionary<string, (string File, string Message)>(StringComparer.Ordinal);
            foreach (string path in Directory.GetFiles(Path.Combine(stock, "ObjectBlueprints"), "*.xml"))
            {
                using var reader = XmlReader.Create(path, new XmlReaderSettings { CheckCharacters = false });
                foreach (var definition in XElement.Load(reader).Elements("object"))
                {
                    string name = (string)definition.Attribute("Name");
                    if (!wanted.Contains(name))
                        continue;
                    var part = definition.Elements("part").FirstOrDefault(node => (string)node.Attribute("Name") == "Food");
                    string message = (string)part?.Attribute("Message");
                    if (!string.IsNullOrEmpty(message))
                        Check(stockFlavors.TryAdd(name, (Path.GetFileName(path), message)), "Ambiguous stock Food.Message for " + name);
                }
            }
            using (var receipt = new StreamWriter(Path.Combine(auditDirectory, "harmony-food-flavor-" + (chinese ? "zh" : "en") + ".jsonl")))
            {
                foreach (var row in rows)
                {
                    string blueprint = ((string)row.Attribute("Context"))[flavorScope.Length..];
                    string raw = (string)row.Attribute("ID");
                    string localized = (string)row.Attribute("Value");
                    var source = stockFlavors[blueprint];
                    Check(source.Message.Split('~')[0] == raw, "Reviewed food no longer matches the stock configured flavor: " + blueprint);
                    var bite = new Food { ParentObject = Item(blueprint, chinese ? "{{Y|试吃样品}}" : "{{Y|sample}}"),
                        Satiation = "None", Message = source.Message };
                    EatFood(bite);
                    Check(lastPopup != null && foodFailure == null && foodFlow.SequenceEqual(new[] { "after with popup", "energy", "destroy" })
                        && bite.Message == source.Message, "Native configured food did not reach its original popup or consume flow: " + blueprint);
                    receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                    {
                        blueprint, file = source.File, raw, localized, popup = lastPopup,
                    }));
                }
            }
            Console.WriteLine("Food flavor vocabulary: 89 stock blueprint messages through the original eating popup and ordered consume flow.");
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

    private static void VerifyCombatNotices(bool chinese, XRLCore core, string stock, string workshop, string catalog, string directory)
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
            var locale = Blank<ModInfo>();
            locale.ID = ScopedStringLoadPatch.ModId;
            WithProbeStringLayer(chinese, () => new[] { Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml") },
                () => VerifyFabricationOutput(chinese, actor, directory), locale, standaloneOnly: true);
            VerifyConfiguredCombatNotices(chinese, actor, zone, stock, catalog, directory);
            VerifyBelchNotice(chinese, actor, zone);
            VerifyNectarNotice(chinese, actor, hazard);
            VerifyNightDeviceNotices(chinese, core, actor, zone);
            VerifyConfiguredTravelNotices(chinese, actor, hazard, zone, catalog);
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

    private static void VerifyConfiguredCombatNotices(bool chinese, GameObject player, Zone zone, string stock, string catalog, string directory)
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
        XElement TraumaPlatePart(string file) => ConfiguredCombatFixtureXml(file).Elements("object")
            .Single(obj => (string)obj.Attribute("Name") == "ReactiveTraumaPlate").Elements("part")
            .Single(part => (string)part.Attribute("Name") == "LifeSaver");
        var stockPlate = TraumaPlatePart(Path.Combine(stock, "ObjectBlueprints", "Items.xml"));
        string severe = (string)stockPlate.Attribute("MaxHitpointsThresholdMessage");
        string lethal = (string)stockPlate.Attribute("LethalMessage");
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
                LethalMessage = lethal, MaxHitpointsThresholdMessage = severe, DestroyWhenUsedUpMessage = usedUp,
                ChanceVsLethal = (int)stockPlate.Attribute("ChanceVsLethal"),
                ChanceVsMaxHitpointsThreshold = (int)stockPlate.Attribute("ChanceVsMaxHitpointsThreshold"),
                MaxHitpointsThreshold = (string)stockPlate.Attribute("MaxHitpointsThreshold"),
                MaxUses = (int)stockPlate.Attribute("MaxUses"), DestroyWhenUsedUp = (bool)stockPlate.Attribute("DestroyWhenUsedUp"),
            };
            using var saverReceipt = new StreamWriter(Path.Combine(directory, "harmony-trauma-plate-" + (chinese ? "zh" : "en") + ".jsonl"));
            void CheckSavingDamage(string route, int damage, string raw, string difference)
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
                saverReceipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    route, damage, raw, used = saver.Used, destroyed = configuredDestroyed == device, flow = configuredEquipmentFlow,
                }));
            }
            stepOutput.Clear();
            var mod = Blank<ModInfo>();
            mod.ID = ScopedStringLoadPatch.ModId;
            string bundle = Path.GetDirectoryName(catalog);
            WithProbeStringLayer(chinese, () => new[] { Path.Combine(bundle, "QudZhBase.Strings.zh.xml") }, () =>
            {
                CheckSavingDamage("stock-severe", 70, severe, "重创");
                CheckSavingDamage("stock-lethal", 100, lethal, "可能致命的伤害");
                var configuredPlate = chinese ? TraumaPlatePart(Path.Combine(bundle, "QudZhBase.Objects.xml")) : stockPlate;
                saver.MaxHitpointsThresholdMessage = (string)configuredPlate.Attribute("MaxHitpointsThresholdMessage");
                saver.LethalMessage = (string)configuredPlate.Attribute("LethalMessage");
                CheckSavingDamage("bundle-severe", 70, saver.MaxHitpointsThresholdMessage, "重创");
                CheckSavingDamage("bundle-lethal", 100, saver.LethalMessage, "可能致命的伤害");
                saver.Used = 0;
                configuredDestroyed = null;
                configuredEquipmentFlow.Clear();
                Check(!saver.CheckLifeSaverActivation(player, new Damage(49)) && saver.Used == 0 && configuredDestroyed == null
                    && configuredEquipmentFlow.Count == 0, "The original nonsevere damage triggered a trauma plate.");
            }, mod, standaloneOnly: true);
            Console.WriteLine("Trauma plate configuration: native stock and bundled lethal and severe damage, threshold and cleanup order.");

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

    private static void VerifyConfiguredTravelNotices(bool chinese, GameObject player, GameObject other, Zone surface, string catalog)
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

            string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
            if (File.Exists(standalone))
            {
                var locale = Blank<ModInfo>();
                locale.ID = ScopedStringLoadPatch.ModId;
                WithProbeStringLayer(chinese, () => new[] { standalone }, () =>
                {
                    var wall = CookbookObject("Forced collision fixture", "");
                    wall.Physics = new Physics { ParentObject = wall, _CurrentCell = terrain.CurrentCell, Solid = true };
                    void Force(GameObject subject)
                    {
                        var attempt = new ObjectEnteringCellEvent { Object = subject, Cell = wall.CurrentCell, Forced = true };
                        Check(!wall.Physics.HandleEvent(attempt) && attempt.Blocking == wall
                            && subject.CurrentCell == worldMap.GetCell(1, 3), "A forced collision changed its original movement result.");
                    }

                    foreach (var (name, proper, expected) in new[]
                    {
                        (chinese ? "页岩墙" : "shale wall", false, chinese ? "哎哟！你撞上了页岩墙。" : "OUCH! You collide with a shale wall."),
                        (chinese ? "月阶" : "Moon Stair", true, chinese ? "哎哟！你撞上了月阶。" : "OUCH! You collide with Moon Stair."),
                    })
                    {
                        wall.Render.DisplayName = "{{Y|" + name + "}}";
                        wall.HasProperName = proper;
                        stepOutput.Clear();
                        Force(other);
                        Check(stepOutput.Count == 0, "An NPC forced collision entered the player log.");
                        Force(player);
                        Check(stepOutput.Count == 1, "A player forced collision did not emit exactly one log line.");
                        var emitted = stepOutput[0];
                        Check(emitted.Channel == "log" && emitted.Flag && emitted.Message != expected
                            && ColorUtility.StripFormatting(emitted.Message) == expected,
                            "Wrong forced collision name, article or color: " + emitted.Message);
                        var log = The.Game.Player.Messages.Messages;
                        log.Add(emitted.Message);
                        try
                        {
                            stepOutput.Clear();
                            Force(player);
                            Check(stepOutput.Count == 0, "The original LastLine check repeated the forced collision.");
                        }
                        finally
                        {
                            log.RemoveAt(log.Count - 1);
                        }
                    }
                }, locale, standaloneOnly: true);
                System.Console.WriteLine("Forced collision archive: native wall and proper name, color, NPC silence, and LastLine suppression.");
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
        VerifyRunSegmentTemplates(chinese, actor, obstacle);
        System.Console.WriteLine("Autowalk named obstacle: both original producer bindings, replacement direction, and stock interruption.");
    }

    private static void VerifyRunSegmentTemplates(bool chinese, GameObject actor, GameObject obstacle)
    {
        const string path = "AutoAct Pathfind Error";
        const string objectError = "You cannot find a path to =object.the.name=.";
        const string directionError = "You cannot find a path toward the =direction.expandedDirection=.";
        const string explore = "AutoAct explore interrupt popup";
        var method = AccessTools.DeclaredMethod(typeof(ActionManager), nameof(ActionManager.RunSegment));
        var original = PatchProcessor.GetOriginalInstructions(method);
        var offsets = FixedNoticePatch.StockOffsets(original);
        foreach (var (offset, shell, scope, key, native, expected) in new[] {
            (0x0190, "Add", "Message Log Turn Separator", "[--turn start--]", "_S", "回合开始"),
            (0x091B, "Show", path, objectError, "_T", "找不到"),
            (0x095A, "Show", path, "You cannot find a path to your destination.", "_T", "目的地"),
            (0x0A45, "Show", path, directionError, "_T", "方向"),
            (0x0D42, "Show", explore, "There doesn't seem to be anywhere else to explore.", "_S", "别处可探索"),
            (0x0D67, "Show", explore, "There is only darkness from an unusual source left to explore.", "_S", "黑暗"),
            (0x0D88, "Show", explore, "There doesn't seem to be anywhere else to explore from here.", "_S", "从这里"),
            (0x0F43, "AddPlayerMessage", "AutoAct climb interrupt message", "You can't figure out how to safely reach the stairs from here.", "_S", "安全"),
            (0x1A90, "AddPlayerMessage", "AutoAct attack interrupt message", "You cannot see your target.", "_S", "看不到目标"),
        })
        {
            int sink = Array.IndexOf(offsets, offset);
            Check(sink >= 0 && original[sink].operand is MethodInfo call && call.Name == shell,
                $"The stock run-segment output moved at 0x{offset:X4}.");
            Check(Enumerable.Range(Math.Max(0, sink - 80), Math.Min(sink, 80)).Any(index =>
                index + 2 < sink && original[index].LoadsConstant(scope) && original[index + 1].LoadsConstant(key)
                && original[index + 2].operand is MethodInfo lookup && lookup.Name == native),
                $"The stock run-segment lookup moved at 0x{offset:X4}.");
            string shown = native == "_S" ? Strings._S(scope, key) : Strings._T(scope, key).SetSubject(actor)
                .SetObject(obstacle).SetArgument("direction", 'E', Silent: true).ToString();
            if (chinese)
            {
                Check(shown.Contains(expected) && !shown.Contains('=') && (key != directionError || shown.Contains("东"))
                    && (key != objectError || shown.Contains("尖刺")), $"Unexpected Chinese run-segment text: {shown}");
            }
            else
            {
                string stock = key == objectError ? "You cannot find a path to " + obstacle.t() + "."
                    : key == directionError ? "You cannot find a path toward the east." : key;
                Check(shown == stock, $"Unexpected English run-segment fallback: {shown}");
            }
        }
        Console.WriteLine("Run segment archive: nine native prompts and logs preserve templates, names, direction, and original outlets.");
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
        var device = CookbookObject("Clockwork notice fixture", chinese ? "{{G|发条傀儡}}〔本轮〕" : "{{G|clockwork automaton}}");
        device.Physics = new Physics { ParentObject = device, _CurrentCell = zone.GetCell(6, 4) };
        device.GenderName = "neuter";
        var clockwork = new Clockwork { ParentObject = device, CatastrophicDisable = true };
        var flywheel = new Flywheel { ParentObject = device, CatastrophicDisable = true };
        var priorVisibility = visibleNarrationFixture;
        try
        {
            fixture.Patch(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Explode)),
                prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(CaptureClockworkExplosion))));
            var evt = Event.New("BeforeDeathRemoval").SetParameter("Killer", player);
            foreach (var (part, hook) in new (IActivePart Part, string Hook)[] { (clockwork, "Present"), (flywheel, "PresentFlywheel") })
            {
                var original = AccessTools.DeclaredMethod(part.GetType(), nameof(Clockwork.FireEvent));
                Check(PatchProcessor.GetCurrentInstructions(original).Count(op => op.Calls(
                    AccessTools.DeclaredMethod(typeof(ClockworkBreakageNoticePatch), hook))) == 1, "Wrong device failure log binding.");
                string configured = part == clockwork ? "clockwork" : "flywheel";
                string customized = part == clockwork ? "{{B|custom gears〔本轮〕}}"
                    : chinese ? "储能转子〔本轮〕" : "custom gears";
                foreach (var (charge, visible, combat, description) in new[] {
                    (999, true, false, configured), (1000, true, false, configured),
                    (1211, false, true, configured), (1020, true, true, customized),
                })
                {
                    if (part == clockwork)
                        (clockwork.Charge, clockwork.Description) = (charge, description);
                    else
                        (flywheel.Charge, flywheel.Description) = (charge, description);
                    visibleNarrationFixture = visible ? device : null;
                    device.Flags = combat ? device.Flags | 2 : device.Flags & ~2;
                    stepOutput.Clear();
                    clockworkExplosion = null;
                    Check(part.FireEvent(evt) && (part == clockwork ? (clockwork.Charge, clockwork.Description)
                        : (flywheel.Charge, flywheel.Description)) == (charge, description), "Device failure changed its event result or configuration.");
                    int logs = charge >= 1000 && visible ? 1 : 0;
                    Check(stepOutput.Count == logs && (charge < 1000 ? clockworkExplosion == null
                        : clockworkExplosion == (device, charge, combat ? device : player, logs)), "Wrong explosion force, owner, trigger or output order.");
                    if (logs == 0)
                        continue;
                    string expected = chinese && part == clockwork ? "{{G|发条傀儡}}的"
                        + (description == configured ? "发条机构" : "{{B|custom gears}}") + "自行崩解了！" + StatusMark
                        : chinese && part == flywheel ? "{{G|发条傀儡}}的" + (description == configured ? "飞轮" : "储能转子")
                            + "自行解体了！" + StatusMark
                        : Grammar.MakePossessive(device.The + device.ShortDisplayName) + " " + description + " tears itself apart!";
                    Check(stepOutput[0].Message == expected && lastStepLogColor == "R", "Wrong device breakage: " + stepOutput[0].Message + " / " + expected);
                }
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            visibleNarrationFixture = priorVisibility;
            stepOutput.Clear();
            clockworkExplosion = null;
        }
        System.Console.WriteLine("Clockwork and flywheel breakage: stock visibility, charge threshold, original explosion owner and force.");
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
                const string inspectedNightDevice = "检修夜视装置";
                if (chinese)
                    device.AddPart(new VisiblePartNameFixture { ParentObject = device,
                        Display = "{{C|" + inspectedNightDevice + "〔本轮〕}}" }, DoRegistration: false);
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
                        string expected = chinese ? "因为你的" + inspectedNightDevice + "停止运作了，你停止了探索。" + StatusMark
                            : "You stop exploring because " + ColorUtility.StripFormatting(raw) + ".";
                        Check(core.PlayerWalking == "" && GameObject.AutomoveInterruptBecause == raw && lastThreat != null
                            && ColorUtility.StripFormatting(lastThreat) == expected && lastThreat.Contains("{{C|" + (chinese ? inspectedNightDevice : name) + "}}")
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
        const string authoredDetail = "（震荡余波）〔本轮〕";
        Hit(authoredDetail, 2, player, null, "damage", false, false, "你受到2点伤害（震荡余波）", "You take 2 damage " + authoredDetail);
        Hit(authoredDetail, 0, player, null, "damage", false, false, "你没有受到伤害（震荡余波）", "You take no damage " + authoredDetail);
        Hit(authoredDetail, 0, player, null, "damage", false, true, null, null);
        string observed = ColorUtility.StripFormatting(CombatNoticeText.Actor(hazard));
        Hit(authoredDetail, 1, hazard, player, "damage", false, false, observed + "受到1点伤害（震荡余波）",
            hazard.T() + " " + hazard.GetVerb("take", PrependSpace: false) + " 1 damage " + authoredDetail);
        Console.WriteLine("Generic damage archive: original player and observer sinks, zero, custom detail, markers and HP.");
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
            try
            {
                foreach (var perform in new Func<GameObject, bool>[] { enclosure.PerformDamage, swallow.PerformDamage })
                {
                    health.Penalty = 0;
                    int beforeEnclosure = player.hitpoints;
                    stepOutput.Clear();
                    impactRequests.Clear();
                    Check(beforeEnclosure > 2 && perform(player) && player.hitpoints == beforeEnclosure - 2,
                        "The native enclosure roll or nonfatal HP change failed.");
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
                health.Penalty = penalty;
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

    private static void VerifyFabricationOutput(bool chinese, GameObject actor, string directory)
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
            var useVerb = AccessTools.PropertyGetter(typeof(FabricateFromSelf), "UseFabricateVerb");
            var initialize = AccessTools.DeclaredMethod(typeof(FabricateFromSelf), nameof(FabricateFromSelf.Initialize));
            Check(PatchProcessor.GetOriginalInstructions(initialize).Any(op => op.Calls(abilityName))
                && original.Contains(useVerb), "The stock fabrication action lost its original ability name or default verb.");
            using var rows = new StreamWriter(Path.Combine(directory, "harmony-fabrication-default-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (var (verb, material, count, cost) in new[] {
                ("excavate", (string)null, 1, 1), ("excavate", (string)null, 2, 1),
                ("fabricate", "debris and scraps", 3, 0),
                ((string)null, (string)null, 1, 0), ("", "debris and scraps", 2, 0),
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
                string stockVerb = part.FabricateVerb;
                Check(stockVerb == (string.IsNullOrEmpty(verb) ? chinese ? "制造" : "fabricate" : verb),
                    "The original fabrication action did not use the configured value or cache its bundled default: " + stockVerb);
                Check(stepOutput.Count == (cost == 0 ? 1 : 2), "Fabrication changed the original log count or order.");
                string first = ColorUtility.StripFormatting(stepOutput[0].Message);
                string zh = verb == "excavate" ? "你从身上挖出" + count + "件石块。"
                    : (material == null ? "你用自身的材料制造出" : "你用残骸与碎屑制造出") + count + "件石块。";
                Check(chinese ? first == zh + StatusMark : first.StartsWith(verb == "excavate" ? "You excavate " : "You fabricate "),
                    "The fabrication log lost the original action, source or product: " + first);
                if (string.IsNullOrEmpty(verb))
                    rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                    {
                        route = verb == null ? "unset" : "empty", stockVerb, material,
                        count, cost, before, after = actor.hitpoints, transfers = fabricationTransfers, logs = stepOutput.Count, text = first,
                    }));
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
        System.Console.WriteLine("Fabrication default: stock getter and action, unset and empty configured verbs, material variants and English fallback.");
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
                var visualName = new VisiblePartNameFixture { ParentObject = device, Display = "{{C|检修护腕〔本轮〕}}" };
                if (chinese)
                    device.AddPart(visualName, DoRegistration: false);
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
                    ? chinese ? "{{C|检修护腕}}突然胡乱摆动，猛击你！" + StatusMark : "Suddenly " + device.does("start") + " flailing around and battering you!"
                    : chinese ? "{{C|检修护腕}}的两段管臂胡乱挥舞，打在了你身上！" + StatusMark : "Two tubular sections of " + device.t() + " flail around and batter you!";
                Check(equipmentExamination.Count == 2 && equipmentExamination[0] == (expected, true) && equipmentExamination[1].Popup
                    && (chinese ? equipmentExamination[1].Message.Contains("你因{{C|动力护腕}}的连续猛击受到" + damage.Amount + "点")
                        && equipmentExamination[1].Message.EndsWith(StatusMark) : equipmentExamination[1].Message.Contains("pummeling!")),
                    "Examine narration and damage order changed: " + string.Join(" / ", equipmentExamination));
                if (chinese)
                    device.RemovePart(visualName);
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
            Check(player.TakeDamage(1, matchingText, Attributes: "Cold", Attacker: player),
                "An unrelated cold damage event was rejected.");
            string unrelatedDamage = stepOutput.Single().Message;
            string unrelatedExpected = chinese ? "你受到1点伤害，" + NativeParameterReplacers.StripRoundMarks(matchingText) + StatusMark
                : "You take 1 damage " + matchingText;
            Check(ColorUtility.StripFormatting(unrelatedDamage) == ColorUtility.StripFormatting(unrelatedExpected),
                "An unrelated damage event with identical text inherited the examined item: " + unrelatedDamage + " / " + unrelatedExpected);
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
        Check(player.TakeDamage(1, "from " + item.t() + "!", Attributes: "Fire", Attacker: player),
            "An unrelated fire damage event was rejected.");
        string unrelatedDamage = stepOutput.Single().Message;
        string unrelatedExpected = chinese ? "你受到1点伤害，" + NativeParameterReplacers.StripRoundMarks(examined) + StatusMark
            : "You take 1 damage " + examined;
        Check(ColorUtility.StripFormatting(unrelatedDamage) == ColorUtility.StripFormatting(unrelatedExpected),
            "Unrelated fire damage used the examined item's template: " + unrelatedDamage + " / " + unrelatedExpected);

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

            if (chinese)
            {
                const string scope = "QudL10n.RightPanelLog.RealityInterdict";
                const string key = "LocalWithPurpose";
                const string frame = "=subject.name=无法=purpose=。";
                const string purpose = "{{Y|改变相位}}";
                var frames = (StringMap<string>)AccessTools.Method(typeof(StringsLoader), "ContextStrings")
                    .Invoke(null, new object[] { scope });
                Check(frames.TryGetValue(key, out string previous), "The scoped interdict frame was not loaded.");
                try
                {
                    frames[key] = frame;
                    Start(player);
                    var action = Event.New("RealityInterdictFixture").SetParameter("Purpose", purpose + "〔本轮〕" + StatusMark);
                    RealityStabilized.ShowGenericInterdictMessage(player, action);
                    string expected = frame.StartReplace().SetSubject(player).SetArgument("purpose", purpose).ToString();
                    Check(realityPopups.SequenceEqual(new[] { expected }),
                        "The interdict lost its subject, purpose color, or nested-marker policy: " + string.Join(" / ", realityPopups));
                }
                finally { frames[key] = previous; }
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
            Check(Plain(stepOutput.Single().Message) == (chinese ? "你受到1点伤害，from the device." + StatusMark
                : "You take 1 damage from the device."),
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

    private static bool nativeStatusLifecycle;

    private static List<GameObject> buddedCloneSplatter;
    private static (string Text, string Mural, string Gospel, string PreviousPopup)? buddedCloneJournal;

    private static bool CaptureBuddedCloneSplatter(GameObject __instance, bool SelfSplatter)
    {
        Check(SelfSplatter, "The original budding action changed its splatter target.");
        buddedCloneSplatter.Add(__instance);
        return false;
    }

    private static bool CaptureBuddedCloneJournal(string text, string muralText, string gospelText, string aggregateWith,
        string category, MuralCategory muralCategory, MuralWeight muralWeight, string secretId, long time, bool revealed)
    {
        Check(buddedCloneJournal == null && aggregateWith == null && category == "general"
            && muralCategory == MuralCategory.WeirdThingHappens && muralWeight == MuralWeight.High
            && secretId == null && time == -1L && revealed, "The original cloning journal parameters changed.");
        buddedCloneJournal = (text, muralText, gospelText, lastPopup);
        return false;
    }

    private static void VerifyBuddedCloneNotices(bool chinese, XRLCore core, string directory)
    {
        var game = core.Game;
        var previous = (game.Player, game.PlayerName, game.TimeTicks, visibleNarrationFixture, paxTerrain);
        var fixture = new Harmony("hallelujahjeff.qud.zh.budded-clone");
        var cloned = AccessTools.DeclaredMethod(typeof(Cloning), "StartBuddedClone");
        var player = CookbookObject("Budding player", chinese ? "旅人" : "traveler");
        var original = CookbookObject("Budding parent", chinese ? "{{G|母体}}" : "{{G|parent}}");
        var clone = CookbookObject("Budding clone", chinese ? "{{C|复制体}}" : "{{C|clone}}");
        foreach (var obj in new[] { player, original, clone })
        {
            obj.GenderName = "neuter";
            obj.Physics = new Physics { ParentObject = obj };
        }
        Check(GameObject.Validate(clone), "The eventual bud must be a valid game object.");
        buddedCloneSplatter = new List<GameObject>();
        void Prefix(MethodInfo method, string patch)
            => fixture.Patch(method, prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), patch)));
        try
        {
            game.Player = new GamePlayer { _Body = player };
            game.PlayerName = chinese ? "旅人" : "Traveler";
            paxTerrain = chinese ? "盐沼" : "the Salt Marsh";
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Bloodsplatter), new[] { typeof(bool) }), nameof(CaptureBuddedCloneSplatter));
            Prefix(AccessTools.DeclaredMethod(typeof(JournalAPI), nameof(JournalAPI.GetLandmarkNearest), new[] { typeof(Zone) }), nameof(PaxLandmarkFixture));
            Prefix(AccessTools.DeclaredMethod(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment)), nameof(CaptureBuddedCloneJournal));
            using var rows = new StreamWriter(Path.Combine(directory, "harmony-budded-clone-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (var (route, parent, copy, visible, day) in new[]
            {
                ("player-first", player, clone, (GameObject)null, 1),
                ("player-ides", player, clone, (GameObject)null, 15),
                ("player-ordinal", player, clone, (GameObject)null, 16),
                ("parent", original, clone, original, 16),
                ("clone", original, clone, clone, 16),
                ("hidden", original, clone, (GameObject)null, 16),
                ("invalid", player, (GameObject)null, (GameObject)null, 16),
            })
            {
                bool playerPopup = parent == player && copy != null;
                game.TimeTicks = Calendar.TurnsPerDay * (long)day;
                visibleNarrationFixture = visible;
                lastPopup = null;
                stepOutput.Clear();
                buddedCloneJournal = null;
                buddedCloneSplatter.Clear();
                var result = (GameObject)cloned.Invoke(null, new object[] { parent, copy });
                Check(result == copy && buddedCloneSplatter.SequenceEqual(copy == null ? Array.Empty<GameObject>() : new[] { parent }),
                    "The original clone result or splatter route changed: " + route + " / " + (result == copy, buddedCloneSplatter.Count));
                Check(stepOutput.Count == (visible == null ? 0 : 1) && (lastPopup != null) == playerPopup
                    && (buddedCloneJournal != null) == playerPopup
                    && (buddedCloneJournal == null || buddedCloneJournal.Value.PreviousPopup == lastPopup),
                    "The original clone notification changed its channel, visibility or journal order: " + route);
                if (playerPopup)
                {
                    var journal = buddedCloneJournal.Value;
                    string dayText = day == 15 ? "的" + Strings._S("Calendar Day 15", "Ides") : day + "日";
                    string date = chinese ? Calendar.GetMonth() + "月" + dayText + "，你分出了一个复制体。" + StatusMark
                        : "On the " + Calendar.GetDay() + " of " + Calendar.GetMonth() + ", you multiplied.";
                    Check(journal.Text == date && (!chinese || journal.Gospel.Contains("{{C|故地}}附近")
                        && journal.Gospel.EndsWith(StatusMark, StringComparison.Ordinal) && !journal.Gospel.Contains("〔本轮〕")),
                        "The original clone accomplishment lost its localized date or landmark binding: " + journal);
                }
                string log = stepOutput.Count == 0 ? null : stepOutput.Single().Message;
                if (chinese && (lastPopup ?? log) is string displayed)
                    Check(displayed == "{{C|复制体}}从" + (parent == player ? "你" : "{{G|母体}}") + "身上脱落了！",
                        "The original clone notice did not bind its localized names: " + displayed);
                rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    route, day, popup = lastPopup, log, returned = result != null, splatter = buddedCloneSplatter.Count,
                    text = buddedCloneJournal?.Text, mural = buddedCloneJournal?.Mural, gospel = buddedCloneJournal?.Gospel,
                }));
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            (game.Player, game.PlayerName, game.TimeTicks, visibleNarrationFixture, paxTerrain) = previous;
            buddedCloneSplatter = null;
            buddedCloneJournal = null;
            lastPopup = null;
            stepOutput.Clear();
        }
        Console.WriteLine("Budded clone notices: original popup and journal order, visible parent and clone logs, hidden and invalid silence.");
    }

    private static (Guid Glimpse, GameObject Actor, string Log)? precogLoad;
    private static DialogResult precogChoice;
    private static string precogPrompt;

    private static bool CapturePrecogLoad(Guid GlimpseID, GameObject obj)
    {
        Check(precogLoad == null && stepOutput.Count == 1 && stepOutput[0].Channel == "log",
            "The original vision did not log once before the load request.");
        precogLoad = (GlimpseID, obj, stepOutput[0].Message);
        return false;
    }

    private static bool CapturePrecogChoice(string Message, ref DialogResult __result)
    {
        Check(precogPrompt == null, "Precognition requested its choice twice.");
        precogPrompt = Message;
        __result = precogChoice;
        return false;
    }

    private static void VerifyPrecognitionRevert(bool chinese, XRLCore core, string directory)
    {
        var previous = (core.Game.Player, core.Game.Segments, lastPopup);
        var fixture = new Harmony("hallelujahjeff.qud.zh.precognition-revert");
        var player = CookbookObject("Precognition fixture", chinese ? "旅人" : "traveler");
        player.Abilities = new ActivatedAbilities { _ParentObject = player };
        var revert = player.Abilities.AddAbility("End vision", "CommandPrecognitionRevert", "Mental Mutations", Silent: true);
        var glimpse = new Guid("961eb285-bb83-48bc-9538-b6d80ac7ea60");
        var glimpseField = AccessTools.DeclaredField(typeof(Precognition), "GlimpseID");
        var segmentField = AccessTools.DeclaredField(typeof(Precognition), "ActivatedSegment");
        var death = AccessTools.DeclaredMethod(typeof(Precognition), nameof(Precognition.OnBeforeDie));
        var calls = PatchProcessor.GetOriginalInstructions(death).Select(op => op.operand).OfType<MethodInfo>().Distinct().ToArray();
        void Hook(MethodInfo target, string handler) => fixture.Patch(target,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), handler)));
        try
        {
            core.Game.Player = new GamePlayer { _Body = player };
            core.Game.Segments = 42;
            Hook(calls.Single(method => method.Name == nameof(Precognition.Load)), nameof(CapturePrecogLoad));
            Hook(calls.Single(method => method.Name == nameof(Popup.ShowYesNo)), nameof(CapturePrecogChoice));
            Hook(calls.Single(method => method.Name == "Interrupt"), nameof(SkipConsumedUi));
            Hook(calls.Single(method => method.Name == "Unlock"), nameof(SkipConsumedUi));
            Hook(calls.Single(method => method.Name == nameof(GameObject.PlayWorldSound)), nameof(SkipConsumedUi));
            string message = chinese ? "你的专注回到了当下。" : "Your focus returns to the present.";
            Check(Precognition.PrecogRevertMessage == message, "The stock shared precognition key did not resolve: " + Precognition.PrecogRevertMessage);
            using var rows = new StreamWriter(Path.Combine(directory, "harmony-precognition-revert-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (var (route, active, fatal, choice) in new[]
            {
                ("command", true, false, DialogResult.Yes), ("command-idle", false, false, DialogResult.Yes),
                ("death-yes", true, true, DialogResult.Yes), ("death-no", true, true, DialogResult.No),
                ("death-idle", false, true, DialogResult.Yes),
            })
            {
                var part = new Precognition { ParentObject = player, TurnsLeft = active ? 4 : 0, WasPlayer = true,
                    RevertActivatedAbilityID = revert };
                glimpseField.SetValue(part, glimpse);
                player.GetActivatedAbility(revert).Enabled = true;
                precogLoad = null;
                precogPrompt = null;
                precogChoice = choice;
                lastPopup = null;
                stepOutput.Clear();
                bool continued = part.FireEvent(Event.New(fatal ? "BeforeDie" : "CommandPrecognitionRevert"));
                bool loaded = active && choice == DialogResult.Yes;
                long segment = (long)segmentField.GetValue(part);
                Check(continued == (route != "death-yes") && part.TurnsLeft == (active ? 4 : 0)
                    && player.GetActivatedAbility(revert).Enabled == (route != "command")
                    && segment == (route == "death-yes" ? 142 : 0)
                    && (precogPrompt != null) == (active && fatal) && lastPopup == null
                    && stepOutput.Count == (loaded ? 1 : 0)
                    && (loaded ? precogLoad.HasValue && precogLoad.Value == (glimpse, player, message) : precogLoad == null),
                    $"The original vision reversion changed its branch, shared message or load request: {route} / {continued}, {precogLoad}, {precogPrompt}");
                rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    route, continued, enabled = player.GetActivatedAbility(revert).Enabled, segment,
                    turns = part.TurnsLeft, prompt = precogPrompt, log = precogLoad?.Log, glimpse = precogLoad?.Glimpse,
                }));
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            (core.Game.Player, core.Game.Segments, lastPopup) = previous;
            precogLoad = null;
            precogPrompt = null;
            stepOutput.Clear();
        }
        Console.WriteLine("Precognition revert: shared stock key, manual and near-death log, original load request and cancellation.");
    }

    private static List<(GameObject Actor, int Strength, string Popup)> ambientApplications;

    private static bool CaptureAmbientApplication(AmbientRealityStabilized __instance, GameObject Object, ref bool __result)
    {
        ambientApplications.Add((Object, __instance.Strength, lastPopup));
        __result = true;
        return false;
    }

    private static void VerifyAmbientStabilization(bool chinese, XRLCore core, string directory)
    {
        var old = (core.Game.Player, lastPopup);
        var fixture = new Harmony("hallelujahjeff.qud.zh.ambient-stabilization");
        var player = CookbookObject("Astral friction fixture", chinese ? "旅人" : "traveler");
        player.Physics = new Physics { ParentObject = player };
        ambientApplications = new();
        try
        {
            fixture.Patch(AccessTools.DeclaredMethod(typeof(AmbientRealityStabilized), nameof(AmbientRealityStabilized.Apply)),
                prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(CaptureAmbientApplication))));
            core.Game.Player = new GamePlayer { _Body = player };
            var zone = new Zone(4, 4) { ZoneID = "JoppaWorld.3.3.1.1.10" };
            var other = new Zone(4, 4) { ZoneID = "JoppaWorld.3.3.1.2.10" };
            var part = new AmbientStabilization { ParentZone = zone, Strength = 57 };
            string message = chinese ? "你感到此处有些弥散的星界摩擦。" : "You feel some ambient astral friction here.";
            using var rows = new StreamWriter(Path.Combine(directory, "harmony-ambient-stabilization-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (var (route, position, refresh, apply, retained) in new[]
            {
                ("outside", other, false, false, false), ("activation", zone, false, true, true),
                ("already-active", zone, true, false, true), ("turn-fresh", zone, true, true, true),
            })
            {
                player.Physics._CurrentCell = position.GetCell(1, 1);
                if (route == "turn-fresh")
                    player.Effects.Clear();
                lastPopup = null;
                ambientApplications.Clear();
                bool continued = refresh ? part.HandleEvent(new EndTurnEvent()) : part.HandleEvent(new ZoneActivatedEvent { Zone = position });
                var effect = player.GetEffect<AmbientRealityStabilized>();
                Check(continued && (effect != null) == retained && (effect?.Strength ?? 0) == (retained ? 57 : 0)
                    && lastPopup == (apply ? message : null) && ambientApplications.Count == (apply ? 1 : 0)
                    && (!apply || ambientApplications[0] == (player, 57, message)),
                    "The original astral friction popup, effect gate or order changed: " + route + " / " + lastPopup);
                rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    route, continued, popup = lastPopup, strength = effect?.Strength, applications = ambientApplications.Count,
                }));
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            (core.Game.Player, lastPopup) = old;
            ambientApplications = null;
        }
        Console.WriteLine("Ambient stabilization: original zone activation and end turn, initial popup, effect request and repeat silence.");
    }

    private static bool combustionHasHostiles;
    private static bool combustionIgnites;
    private static int combustionHostileChecks;
    private static int combustionHeat;
    private static int combustionStops;

    private static bool CheckCombustionHostiles(ref bool __result)
    {
        combustionHostileChecks++;
        __result = combustionHasHostiles;
        return false;
    }

    private static bool HeatCombustion(GameObject __instance, GameObject Actor, int Amount, bool Radiant, ref bool __result)
    {
        Check(__instance == Actor && !Radiant && Amount is >= 401 and <= 700 && combustionHeat == 0,
            "The original combustion temperature request changed.");
        combustionHeat = Amount;
        __instance.Physics.Temperature = combustionIgnites ? 500 : 25;
        __result = combustionIgnites;
        return false;
    }

    private static bool StopCombustionMovement()
    {
        Check(stepOutput.Count == 0 && combustionHeat != 0, "The original combustion did not stop movement before displaying the log.");
        combustionStops++;
        return false;
    }

    private static void VerifySpontaneousCombustion(bool chinese, XRLCore core, string directory)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.spontaneous-combustion");
        var prior = (core.Game.Player, Stat.Rnd, visibleNarrationFixture, nativeStatusLifecycle);
        var original = AccessTools.DeclaredMethod(typeof(SpontaneousCombustion), nameof(SpontaneousCombustion.TurnTick));
        var calls = PatchProcessor.GetOriginalInstructions(original).Select(op => op.operand).OfType<MethodInfo>().Distinct().ToArray();
        void Hook(string name, string handler) => fixture.Patch(calls.Single(method => method.Name == name),
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), handler)));
        var player = CookbookObject("Combustion player", chinese ? "旅人" : "traveler");
        var other = CookbookObject("Combustion witness", chinese ? "{{R|流浪者}}" : "{{R|wanderer}}");
        var local = new Zone(4, 4) { ZoneID = "JoppaWorld.3.3.1.1.10" };
        var world = new Zone(4, 4) { ZoneID = "JoppaWorld" };
        foreach (var obj in new[] { player, other })
        {
            obj.GenderName = "neuter";
            obj.Physics = new Physics { ParentObject = obj, SpecificHeat = 1, FlameTemperature = 300 };
        }
        try
        {
            Hook(nameof(GameObject.AreHostilesNearby), nameof(CheckCombustionHostiles));
            Hook(nameof(GameObject.TemperatureChange), nameof(HeatCombustion));
            Hook(nameof(GameObject.StopMoving), nameof(StopCombustionMovement));
            nativeStatusLifecycle = true;
            core.Game.Player = new GamePlayer { _Body = player };
            int triggerSeed = Enumerable.Range(0, 20000).First(seed => new Random(seed).Next(1, 1001) <= 2);
            int missedSeed = Enumerable.Range(0, 4).First(seed => new Random(seed).Next(1, 1001) > 2);
            using var rows = new StreamWriter(Path.Combine(directory, "harmony-spontaneous-combustion-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (var (route, actor, visible, position, seed, hostiles, ignites) in new[]
            {
                ("player", player, true, local, triggerSeed, true, true),
                ("visible", other, true, local, triggerSeed, true, true),
                ("hidden", other, false, local, triggerSeed, true, true),
                ("no-ignition", player, true, local, triggerSeed, true, false),
                ("safe", player, true, local, triggerSeed, false, true),
                ("missed", player, true, local, missedSeed, true, true),
                ("world", player, true, world, triggerSeed, true, true),
            })
            {
                actor.Physics._CurrentCell = position.GetCell(1, 1);
                actor.Physics.Temperature = 25;
                (combustionHasHostiles, combustionIgnites) = (hostiles, ignites);
                (combustionHostileChecks, combustionHeat, combustionStops) = (0, 0, 0);
                visibleNarrationFixture = visible ? actor : null;
                Stat.Rnd = new Random(seed);
                var expected = new Random(seed);
                bool fired = position == local && expected.Next(1, 1001) <= 2;
                int heat = fired && hostiles ? 400 + expected.Next(1, 301) : 0;
                bool burn = heat != 0 && ignites;
                stepOutput.Clear();
                new SpontaneousCombustion { ParentObject = actor }.TurnTick(core.Game.TimeTicks, 1);
                int next = Stat.Rnd.Next();
                Check((combustionHostileChecks, combustionHeat, combustionStops, next) == (fired ? 1 : 0, heat, burn ? 1 : 0, expected.Next())
                    && actor.IsAflame() == burn && stepOutput.Count == (burn && visible ? 1 : 0),
                    "The native fire event changed its random draws, ignition, movement or visibility: " + route);
                string text = stepOutput.Count == 0 ? null : stepOutput.Single().Message;
                if (text != null)
                    Check(stepOutput[0].Channel == "log" && text == (chinese
                        ? actor == player ? "{{R|你突然起火了！}}" : "{{R|流浪者}}突然起火了！"
                        : actor == player ? "{{R|You erupt into flames!}}" : "The {{R|wanderer}} erupts into flames!"),
                        "The original combustion did not render its full native log: " + text);
                rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    route, text, seed, heat, burn, next, checks = combustionHostileChecks, stops = combustionStops,
                }));
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            (core.Game.Player, Stat.Rnd, visibleNarrationFixture, nativeStatusLifecycle) = prior;
            stepOutput.Clear();
        }
        Console.WriteLine("Spontaneous combustion: original seeded trigger, heat request, movement stop, colored subject and silent branches.");
    }

    private static void VerifyDepartedStarshipAccess(bool chinese, XRLCore core, string directory)
    {
        var game = core.Game;
        var prior = (game.Player, game.ZoneManager, game.Int64GameState, game.RegisteredEvents, lastPopup);
        var player = CookbookObject("Starship access player", "traveler");
        var other = CookbookObject("Starship access NPC", "visitor");
        var ship = CookbookObject("Starship access hatch", "docking bay");
        var controls = CookbookObject("Starship control fixture", "controls");
        var exterior = new Zone(3, 3) { ZoneID = "JoppaWorld.3.3.1.1.10" };
        var inside = new InteriorZone(3, 3);
        AccessTools.Field(typeof(Zone), "_ZoneID").SetValue(inside, "JoppaWorld.starship.access-fixture");
        ship.Physics = new Physics { ParentObject = ship, _CurrentCell = exterior.GetCell(1, 1) };
        controls.Physics = new Physics { ParentObject = controls, _CurrentCell = inside.GetCell(1, 1) };
        AccessTools.Field(typeof(InteriorZone), "_ParentObject").SetValue(inside, ship);
        try
        {
            game.Player = new GamePlayer { _Body = player };
            game.ZoneManager = new ZoneManager(game) { ActiveZone = exterior };
            game.Int64GameState = new Dictionary<string, long>();
            game.RegisteredEvents = EventRegistry.Get();
            var takeoff = new ShevaStarshipControl { ParentObject = controls, Timer = 0 };
            lastPopup = null;
            takeoff.CheckTimer();
            var blocker = ship.GetPart<InteriorBlockEntrance>();
            string expected = chinese ? "停泊舱空空如也，没有飞船可供登乘。" : "There is no starship to enter. The docking bay is empty.";
            Check(blocker?.Message == expected && takeoff.IsFinished && game.Int64GameState["StarshipLaunched"] == game.Turns
                && lastPopup == null, "The original takeoff did not configure its localized downstream blocker.");
            using var rows = new StreamWriter(Path.Combine(directory, "harmony-departed-starship-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (var (route, actor, target, blocked, message) in new[]
            {
                ("player", player, ship, true, expected), ("npc", other, ship, true, (string)null),
                ("elsewhere", player, other, false, (string)null), ("silent", player, ship, true, (string)null),
            })
            {
                if (route == "silent")
                    blocker.Message = null;
                lastPopup = null;
                int status = 0;
                bool action = true;
                bool show = true;
                bool allowed = CanEnterInteriorEvent.Check(actor, target, null, ref status, ref action, ref show);
                Check(allowed != blocked && status == (blocked ? 30 : 0) && action && show != blocked && lastPopup == message,
                    $"The original docking bay gate changed its status or notification: {route}/{status}/{lastPopup}");
                rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    route, allowed, status, action, show, popup = lastPopup, turn = game.Int64GameState["StarshipLaunched"],
                }));
            }
        }
        finally
        {
            (game.Player, game.ZoneManager, game.Int64GameState, game.RegisteredEvents, lastPopup) = prior;
        }
        Console.WriteLine("Departed starship: original takeoff sets the blocker, player popup and unchanged entrance status.");
    }

    private sealed class CookingTriggerContinuation : ProceduralCookingTriggeredAction
    {
        internal string Text;
        internal readonly List<string> Calls = new();

        public override void Apply(GameObject go)
        {
            Check(go.Stat("AV") == 9, "The native trigger did not apply its initial protective effect before continuing.");
            Calls.Add("apply");
        }

        public override string GetNotification()
        {
            Calls.Add("notification");
            return Text;
        }
    }

    private static void VerifyNativeCookingTrigger(bool chinese, XRLCore core, string directory)
    {
        var prior = (core.Game.Player, core.Game.RegisteredEvents, lastPopup);
        var player = CookbookObject("Triggered cooking player", "traveler");
        var companion = CookbookObject("Triggered cooking NPC", chinese ? "{{G|旅伴}}" : "{{G|companion}}");
        foreach (var obj in new[] { player, companion })
        {
            obj.GenderName = "neuter";
            AccessTools.Field(typeof(GameObjectBlueprint), "_Proper").SetValue(obj.GetBlueprint(), false);
            obj.Physics = new Physics { ParentObject = obj };
            obj.AddPart(new Stomach { ParentObject = obj }, DoRegistration: false);
            obj.Statistics["AV"] = new Statistic(new StatisticBlueprint { Name = "AV", Minimum = 0 }) { Owner = obj, _Value = 3 };
        }
        try
        {
            core.Game.Player = new GamePlayer { _Body = player };
            core.Game.RegisteredEvents = EventRegistry.Get();
            using var receipt = new StreamWriter(Path.Combine(directory, "harmony-cooking-trigger-outlet-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (var (route, actor, trailing) in new[]
            {
                ("player-null", player, (string)null), ("player-empty", player, ""), ("npc-null", companion, (string)null),
            })
            {
                var remainder = new CookingTriggerContinuation { Text = trailing };
                var last = new CookingTriggerContinuation { Text = null };
                var meal = new ProceduralCookingEffectWithTrigger { Object = actor };
                meal.triggeredActions.Add(new CookingDomainArmor_LargeAVBuff_ProceduralCookingTriggeredAction());
                meal.triggeredActions.Add(remainder);
                meal.triggeredActions.Add(last);
                lastPopup = null;
                stepOutput.Clear();
                meal.Trigger();
                var effect = actor.GetEffect<CookingDomainArmor_LargeAVBuff_ProceduralCookingTriggeredActionEffect>();
                string[] messages = stepOutput.Select(row => row.Message).ToArray();
                string expected = chinese ? (actor == player ? "你" : "{{G|旅伴}}") + "浑身绷紧。"
                    : actor == player ? "You stiffen." : "The {{G|companion}} stiffens.";
                Check(effect?.Duration == 50 && actor.Stat("AV") == 9 && lastPopup == null
                    && remainder.Calls.SequenceEqual(new[] { "apply", "notification" })
                    && last.Calls.SequenceEqual(trailing == null ? Array.Empty<string>() : new[] { "apply", "notification" })
                    && stepOutput.All(row => row.Channel == "log")
                    && messages.SequenceEqual(trailing == null ? new[] { expected } : new[] { expected, "" }),
                    "The native cooking trigger changed the buff, display or null/empty order: " + route + "/" + string.Join(" | ", messages));
                receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    route, messages, av = actor.Stat("AV"), duration = effect.Duration, first = remainder.Calls.ToArray(), last = last.Calls.ToArray(),
                }));
            }
        }
        finally
        {
            (core.Game.Player, core.Game.RegisteredEvents, lastPopup) = prior;
            stepOutput.Clear();
        }
        Console.WriteLine("Cooking trigger outlet: original protective effect, player and NPC notifications, null stop and empty continuation.");
    }

    private sealed class CookingPopupSequenceComplete : Exception { }

    private static readonly List<string> cookingFixedPopups = new();
    private static bool captureTransformation;

    private static bool CaptureCookingFixedPopup(string Message)
    {
        cookingFixedPopups.Add(Message);
        // Stop at the UI boundary before the unrelated chronicle and body rebuild.
        if (captureTransformation && cookingFixedPopups.Count == 6)
            throw new CookingPopupSequenceComplete();
        return false;
    }

    private static void VerifyNativeCookingFixedNotices(bool chinese, XRLCore core, string directory)
    {
        var prior = (core.Game.Player, Stat.Rnd);
        var actor = CookbookObject("Cooking transformation", "traveler");
        var npc = CookbookObject("Cooking transformation witness", "companion");
        var fixture = new Harmony("hallelujahjeff.qud.zh.cooking.fixed.fixture");
        try
        {
            core.Game.Player = new GamePlayer { _Body = actor };
            fixture.Patch(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.Show)),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(CaptureCookingFixedPopup)) { priority = Priority.First });
            using var receipt = new StreamWriter(Path.Combine(directory, "harmony-cooking-fixed-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (var (route, property, transform) in new (string, string, Action<GameObject>)[]
            {
                ("crystal", "AteCrystalDelight", CookingDomainSpecial_UnitCrystalTransform.ApplyTo),
                ("slog", "AteCloacaSurprise", CookingDomainSpecial_UnitSlogTransform.ApplyTo),
            })
            {
                cookingFixedPopups.Clear();
                captureTransformation = true;
                bool stoppedAtPopup = false;
                try { transform(actor); }
                catch (CookingPopupSequenceComplete) { stoppedAtPopup = true; }
                captureTransformation = false;
                var first = cookingFixedPopups.ToArray();
                Check(stoppedAtPopup && first.Length == 6 && first[0] == (chinese ? "……" : "..."),
                    "The original meal transformation did not reach all six popups: " + route + "/" + string.Join(" | ", first));

                cookingFixedPopups.Clear();
                actor.SetStringProperty(property, "true");
                npc.SetStringProperty(property, "true");
                transform(actor);
                var repeated = cookingFixedPopups.ToArray();
                transform(npc);
                Check(repeated.Length == 1 && cookingFixedPopups.Count == 1,
                    "The original repeat gate changed or an NPC displayed a popup: " + route);
                receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { route, first, repeated }));
            }

            const string freshMeal = "{{C|fixture}} ingredient message";
            var defaults = new BasicCookingEffect();
            var construct = AccessTools.DeclaredMethod(typeof(Campfire), "RandomTastyEffect");
            var expectedTypes = new[] { "Hitpoints", "MA", "MS", "Quickness", "RandomStat", "Regeneration", "ToHit" };
            var families = new SortedSet<string>(StringComparer.Ordinal);
            for (int seed = 0; seed < 64 && families.Count < expectedTypes.Length; seed++)
            {
                Stat.Rnd = new Random(seed);
                var effect = (BasicCookingEffect)construct.Invoke(null, new object[] { freshMeal });
                string family = expectedTypes[new Random(seed).Next(0, expectedTypes.Length)];
                Check(effect.GetType().Name == "BasicCookingEffect_" + family && effect.wellFedMessage == freshMeal,
                    "The original campfire effect changed selection or stopped supplying the recipe message.");
                families.Add(family);
            }
            Check(families.Count == expectedTypes.Length && defaults.wellFedMessage == (chinese
                ? "你吃下了这份饭食。它比平常更美味。" : "You eat the meal. It's tastier than usual."),
                "The base cooking effect did not load its original default message.");
            receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { route = "base", defaults.wellFedMessage, families }));
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            cookingFixedPopups.Clear();
            captureTransformation = false;
            (core.Game.Player, Stat.Rnd) = prior;
        }
        Console.WriteLine("Cooking fixed notices: native transformation popups, repeat gate, base constructor and seven fresh meal effects.");
    }

    private static void VerifyNativeLevelUp(bool chinese, XRLCore core, string directory)
    {
        var game = core.Game;
        var prior = (game.Player, game.RegisteredEvents, lastPopup);
        var genotypeIndex = AccessTools.DeclaredField(typeof(GenotypeFactory), "_GenotypesByName");
        object previousGenotypes = genotypeIndex.GetValue(null);
        var genotype = new GenotypeEntry { Name = "Level-up fixture", IsMutant = true, BaseHPGain = "1", BaseSPGain = "2", BaseMPGain = "1" };
        var fixture = new Harmony("hallelujahjeff.qud.zh.level-up.fixture");
        try
        {
            genotypeIndex.SetValue(null, new Dictionary<string, GenotypeEntry> { [genotype.Name] = genotype });
            game.RegisteredEvents = EventRegistry.Get();
            var naming = AccessTools.DeclaredMethod(typeof(ItemNaming), nameof(ItemNaming.Opportunity));
            var audio = AccessTools.DeclaredMethod(typeof(SoundManager), nameof(SoundManager.PlayUISound));
            var skip = new HarmonyMethod(typeof(QuestPreviewProbe), nameof(SkipConsumedUi));
            fixture.Patch(naming, prefix: skip);
            fixture.Patch(audio, prefix: skip);
            using var receipt = new StreamWriter(Path.Combine(directory, "harmony-native-level-up-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (int level in new[] { 3, 6 })
            {
                var actor = CookbookObject("Level-up player", "traveler");
                game.Player = new GamePlayer { _Body = actor };
                actor.SetStringProperty("Genotype", genotype.Name);
                actor.Physics = new Physics { ParentObject = actor };
                foreach (string attribute in new[] { "Strength", "Intelligence", "Willpower", "Agility", "Toughness", "Ego" })
                    actor.Statistics[attribute] = new Statistic(new StatisticBlueprint { Name = attribute, Minimum = 0 }) { Owner = actor, _Value = attribute == "Toughness" ? 16 : 10 };
                foreach (var (name, value) in new[] { ("Level", level - 1), ("Hitpoints", 20), ("SP", 0), ("MP", 0), ("AP", 0) })
                    actor.Statistics[name] = new Statistic(new StatisticBlueprint { Name = name, Minimum = 0 }) { Owner = actor, _Value = value };
                int hp = Math.Max(1 + actor.StatMod("Toughness"), 1);
                lastPopup = null;
                var leveler = new Leveler { ParentObject = actor };
                bool advanced = leveler.LevelUp();
                Check(advanced && actor.Stat("Level") == level && actor.Stat("Hitpoints") == 20 + hp
                    && actor.Stat("SP") == 2 && actor.Stat("MP") == 1 && actor.Stat("AP") == (level == 3 ? 1 : 0)
                    && actor.Stat("Strength") == (level == 6 ? 11 : 10) && lastPopup?.Contains("{{C|" + level + "}}") == true,
                    "The original level-up changed its stats or did not reach the detailed popup: " + level + "/" + lastPopup);
                receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    level, popup = lastPopup, hp, sp = actor.Stat("SP"), mp = actor.Stat("MP"), ap = actor.Stat("AP"), strength = actor.Stat("Strength"),
                }));
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            genotypeIndex.SetValue(null, previousGenotypes);
            (game.Player, game.RegisteredEvents, lastPopup) = prior;
        }
        Console.WriteLine("Detailed level up: original stat gains, attribute point and all-attribute branches reached the popup.");
    }

    private static Damage blinkDamage;
    private static GameObject blinkTarget;
    private static bool blinkReality;
    private static bool blinkReady;
    private static readonly List<string> blinkCalls = new();

    private static bool BlinkRealityGate(ref bool __result)
    {
        blinkCalls.Add("reality");
        __result = blinkReality;
        return false;
    }

    private static bool BlinkReadiness(bool UseCharge, bool UseChargeIfUnpowered, ref bool __result)
    {
        Check(UseCharge && !UseChargeIfUnpowered, "The original blink escape changed its charge request.");
        blinkCalls.Add("ready");
        __result = blinkReady;
        return false;
    }

    private static bool BlinkTeleport(GameObject __instance, bool Swirl, ref bool __result)
    {
        Check(__instance == blinkTarget && Swirl && blinkDamage.Amount == 0,
            "The original blink escape did not cancel the damage before moving the target.");
        blinkCalls.Add("teleport");
        __result = true;
        return false;
    }

    private static void VerifyBlinkEscapeLog(bool chinese, XRLCore core, string directory)
    {
        var previous = (core.Game.Player, Stat.Rnd, lastPopup);
        var fixture = new Harmony("hallelujahjeff.qud.zh.blink-escape-log");
        var original = AccessTools.DeclaredMethod(typeof(ModBlinkEscape), nameof(ModBlinkEscape.CheckBlinkEscape),
            new[] { typeof(GameObject), typeof(GameObject), typeof(Damage) });
        var calls = PatchProcessor.GetOriginalInstructions(original).Select(op => op.operand).OfType<MethodInfo>().Distinct().ToArray();
        void Hook(string method, string handler) => fixture.Patch(calls.Single(item => item.Name == method),
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), handler)));
        var player = CookbookObject("Blink player fixture", "traveler");
        var enemy = CookbookObject("Blink NPC fixture", "enemy");
        var target = CookbookObject("Blink target fixture", chinese ? "{{C|守卫}}" : "{{C|guard}}");
        var device = CookbookObject("Blink device fixture", "teleporter");
        var zone = new Zone(3, 3) { ZoneID = "JoppaWorld.3.3.1.1.10" };
        var world = new Zone(3, 3) { ZoneID = "JoppaWorld" };
        target.GenderName = "neuter";
        AccessTools.Field(typeof(GameObjectBlueprint), "_Proper").SetValue(target.GetBlueprint(), false);
        target.Physics = new Physics { ParentObject = target };
        var part = new ModBlinkEscape { ParentObject = device, Tier = 5 };
        int trigger = Enumerable.Range(0, 400).First(seed => new Random(seed).Next(1, 101) <= part.GetActivationChance());
        int miss = Enumerable.Range(0, 400).First(seed => new Random(seed).Next(1, 101) > part.GetActivationChance());
        try
        {
            core.Game.Player = new GamePlayer { _Body = player };
            Hook("CheckRealityDistortionUsability", nameof(BlinkRealityGate));
            Hook("IsReady", nameof(BlinkReadiness));
            Hook(nameof(GameObject.RandomTeleport), nameof(BlinkTeleport));
            using var receipt = new StreamWriter(Path.Combine(directory, "harmony-blink-escape-log-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (var (route, source, recipient, position, reality, ready, seed, unavoidable) in new[]
            {
                ("player", player, target, zone, true, true, trigger, false),
                ("npc", enemy, target, zone, true, true, trigger, false),
                ("no-source", (GameObject)null, target, zone, true, true, trigger, false),
                ("reality", player, target, zone, false, true, trigger, false),
                ("discharged", player, target, zone, true, false, trigger, false),
                ("missed", player, target, zone, true, true, miss, false),
                ("unavoidable", player, target, zone, true, true, trigger, true),
                ("world", player, target, world, true, true, trigger, false),
                ("no-target", player, (GameObject)null, zone, true, true, trigger, false),
            })
            {
                target.Physics._CurrentCell = position.GetCell(1, 1);
                (blinkTarget, blinkReality, blinkReady) = (recipient, reality, ready);
                blinkDamage = new Damage(23);
                if (unavoidable)
                    blinkDamage.AddAttribute("Unavoidable");
                blinkCalls.Clear();
                stepOutput.Clear();
                lastPopup = null;
                Stat.Rnd = new Random(seed);
                var expectedRandom = new Random(seed);
                var expectedCalls = new List<string>();
                bool escaped = false;
                if (recipient != null && position == zone && !unavoidable)
                {
                    expectedCalls.Add("reality");
                    if (reality && expectedRandom.Next(1, 101) <= part.GetActivationChance())
                    {
                        expectedCalls.Add("ready");
                        if (ready)
                        {
                            expectedCalls.Add("teleport");
                            escaped = true;
                        }
                    }
                }
                bool success = part.CheckBlinkEscape(recipient, source, blinkDamage);
                int next = Stat.Rnd.Next();
                string expected = route == "player" ? chinese ? "命运从中作梗，你没能对{{C|守卫}}造成伤害。"
                    : "Fate intervenes and you deal no damage to the {{C|guard}}." : null;
                string text = stepOutput.Count == 0 ? null : stepOutput.Single().Message;
                Check(next == expectedRandom.Next() && blinkCalls.SequenceEqual(expectedCalls) && success == escaped
                    && blinkDamage.Amount == (escaped ? 0 : 23) && lastPopup == null && text == expected,
                    $"The native blink escape changed its damage, checks, random stream or notification: {route}/{text}/{string.Join(",", blinkCalls)}");
                receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    route, success, text, seed, next, amount = blinkDamage.Amount, calls = blinkCalls.ToArray(),
                }));
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            (core.Game.Player, Stat.Rnd, lastPopup) = previous;
            blinkCalls.Clear();
            blinkTarget = null;
            blinkDamage = null;
            stepOutput.Clear();
        }
        Console.WriteLine("Blink escape log: original charge and random gates, player-only notice, damage cancellation and teleport request.");
    }

    private static void VerifyNativeEffectNotices(bool chinese, XRLCore core, string directory)
    {
        var game = core.Game;
        var previousPlayer = game.Player;
        var previousState = game.StringGameState;
        var priorOutput = stepOutput.ToArray();
        var previousPopup = lastPopup;
        bool previousLifecycle = nativeStatusLifecycle;
        var fixture = new Harmony("hallelujahjeff.qud.zh.native-effect-notices");
        try
        {
            nativeStatusLifecycle = true;
            fixture.Patch(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.PlayWorldSound)),
                prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(SkipConsumedUi))));
            var player = CookbookObject("Native effect player", chinese ? "旅人" : "traveler");
            var other = CookbookObject("Native effect witness", chinese ? "旅伴" : "witness");
            game.Player = new GamePlayer { _Body = player };
            game.StringGameState = new Dictionary<string, string> { ["GlotrotCure1"] = "honey", ["GlotrotCure2"] = "water",
                ["GlotrotCure3"] = "sap" };
            string expected = chinese ? "它的味道比你想象的还要糟——像一只在痰里煮过似的死乌龟。"
                : "It tastes even worse than you had imagined -- like a dead turtle boiled in phlegm.";
            var cup = CookbookObject("Ick flask fixture", "flask");
            cup.Physics = new Physics { ParentObject = cup, _Temperature = 300, FlameTemperature = 180 };
            var volume = new LiquidVolume { ParentObject = cup, Volume = 10, MaxVolume = 30, Primary = "sap",
                ComponentLiquids = { ["honey"] = 100, ["water"] = 100, ["sap"] = 800 } };
            cup.AddPart(volume, DoRegistration: false);
            using var rows = new StreamWriter(Path.Combine(directory, "harmony-native-effect-notices-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (string route in new[] { "onset-player", "onset-npc", "ill-player", "ill-npc", "onset-cold", "onset-open" })
            {
                bool onset = route.StartsWith("onset", StringComparison.Ordinal);
                bool valid = route is not ("onset-cold" or "onset-open");
                bool isPlayer = !route.EndsWith("-npc", StringComparison.Ordinal);
                cup.Physics._Temperature = route == "onset-cold" ? 25 : 300;
                volume.MaxVolume = route == "onset-open" ? -1 : 30;
                Check(Glotrot.IsFlamingIck(cup) == valid,
                    "The native temperature, mixture or closed volume gate changed: " + route);
                var target = isPlayer ? player : other;
                Effect effect = onset ? new GlotrotOnset { Object = target, Duration = 50 } : new Glotrot { Object = target, Duration = 50 };
                var request = Event.New("DrinkingFrom").SetParameter("Container", cup);
                lastPopup = null;
                stepOutput.Clear();
                Check(effect.FireEvent(request) && volume.Volume == 10,
                    "The original disease event changed its return value or consumed from the container.");
                int duration = effect.Duration;
                int bonus = effect is GlotrotOnset early ? early.Bonus : 0;
                int drank = effect is Glotrot late ? late.DrankIck : 0;
                Check((duration, bonus, drank) == (onset && valid ? 0 : 50, valid ? 0 : 3, onset ? 0 : 100)
                    && lastPopup == (valid && isPlayer ? expected : null) && stepOutput.Count == 0,
                    "The original cure stage, popup or silence changed: " + route + " / " + lastPopup);
                rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    family = "glotrot", route, text = lastPopup, duration, bonus, drank, volume = volume.Volume,
                }));
            }

            foreach (bool isPlayer in new[] { true, false })
            {
                var target = isPlayer ? player : other;
                target.Abilities = new ActivatedAbilities { _ParentObject = target };
                target.Statistics["Speed"] = new Statistic(new StatisticBlueprint { Name = "Speed", Minimum = 1 })
                    { Owner = target, _Value = 100 };
                var adrenal = new AdrenalControl2 { ParentObject = target, BaseLevel = 3 };
                var entry = AccessTools.DeclaredField(typeof(BaseMutation), "_Entry");
                entry.SetValue(adrenal, new MutationEntry { Class = "AdrenalControl2", Name = "Adrenal Control" });
                adrenal.ReleaseAdrenalineAbilityID = target.Abilities.AddAbility("Release Adrenaline", "CommandReleaseAdrenaline",
                    "Physical Mutations", Silent: true);
                string suffix = isPlayer ? "-player" : "-npc";
                stepOutput.Clear();
                lastPopup = null;
                Check(adrenal.FireEvent(Event.New("CommandReleaseAdrenaline")), "The original adrenaline command stopped propagating.");
                Record("start" + suffix, chinese ? "你的肾上腺素开始奔涌。" : "Your adrenaline starts to flow.", 20, 12, 2);
                for (int remaining = 19; remaining > 0; remaining--)
                {
                    stepOutput.Clear();
                    Check(adrenal.FireEvent(Event.New("BeginTakeAction")) && adrenal.Duration == remaining && stepOutput.Count == 0,
                        "Adrenaline ended before the original twenty-turn count.");
                }
                stepOutput.Clear();
                Check(adrenal.FireEvent(Event.New("BeginTakeAction")), "The original adrenaline expiry stopped propagating.");
                Record("end" + suffix, chinese ? "你的肾上腺素逐渐消退。" : "Your adrenaline subsides.", 0, 0, 0);
                stepOutput.Clear();
                Check(adrenal.FireEvent(Event.New("BeginTakeAction")) && stepOutput.Count == 0,
                    "An inactive adrenaline boost replayed its expiry.");

                void Record(string route, string text, int duration, int speed, int ranks)
                {
                    string actual = stepOutput.Count == 0 ? null : ColorUtility.StripFormatting(stepOutput.Single().Message);
                    int? cooldown = target.GetActivatedAbility(adrenal.ReleaseAdrenalineAbilityID)?.Cooldown;
                    Check(actual == (isPlayer ? text : null) && lastPopup == null
                        && (stepOutput.Count == 0 || stepOutput[0].Channel == "log")
                        && adrenal.Duration == duration && target.Stat("Speed") == 100 + speed
                        && target.GetIntProperty("AdrenalLevelModifier") == ranks
                        && cooldown > 0,
                        "The original adrenaline log, modifiers, timer or cooldown changed: " + route + " / " + actual
                        + " / " + (stepOutput.Count == 0 ? null : stepOutput[0].Channel) + " / " + lastPopup
                        + " / " + (adrenal.Duration, target.Stat("Speed"), target.GetIntProperty("AdrenalLevelModifier"), cooldown));
                    rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                    {
                        family = "adrenal", route, text = actual, duration, speed, ranks, cooldown,
                    }));
                }
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            nativeStatusLifecycle = previousLifecycle;
            game.Player = previousPlayer;
            game.StringGameState = previousState;
            lastPopup = previousPopup;
            stepOutput.Clear();
            stepOutput.AddRange(priorOutput);
        }
        Console.WriteLine("Native effect notices: both glotrot cure popups and original adrenaline onset, expiry, modifiers and NPC silence.");
    }
    private static (GameObject Follower, bool Audible, int Indicators) statusFollower;

    private static bool FixtureStatusLeader(GameObject __instance, ref bool __result)
    {
        __result = __instance == statusFollower.Follower;
        return false;
    }

    private static bool FixtureStatusAudible(GameObject __instance, ref bool __result)
    {
        __result = __instance == statusFollower.Follower && statusFollower.Audible;
        return false;
    }

    private static bool RecordStatusIndicator(GameObject __instance, bool AsThreat)
    {
        Check(__instance == statusFollower.Follower && AsThreat, "Burning pointed at the wrong object or dropped the threat indicator.");
        statusFollower.Indicators++;
        return false;
    }

    private static void VerifyBurningAndIllness(bool chinese, XRLCore core, string directory)
    {
        var zone = new Zone(80, 25);
        var player = CookbookObject("Status lifecycle player", chinese ? "旅人" : "traveler");
        var follower = CookbookObject("Status lifecycle follower", chinese ? "{{G|旅伴}}" : "{{G|companion}}");
        foreach (var (obj, y) in new[] { (player, 4), (follower, 2) })
        {
            obj.GenderName = "neuter";
            obj.Render.Visible = true;
            obj.Physics = new Physics { ParentObject = obj, _CurrentCell = zone.GetCell(4, y) };
        }
        var previousPlayer = core.Game.Player;
        var previousMovement = (core.PlayerWalking, GameObject.AutomoveInterruptBecause, GameObject.AutomoveInterruptTurn);
        var fixture = new Harmony("qud.zh.burning.illness.lifecycle");
        void Prefix(MethodBase method, string name) => fixture.Patch(method, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), name));
        try
        {
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.IsVisible), Type.EmptyTypes), nameof(FixtureArcVisibility));
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.IsPlayerLed)), nameof(FixtureStatusLeader));
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.IsAudible), new[] { typeof(GameObject), typeof(int) }),
                nameof(FixtureStatusAudible));
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Indicate)), nameof(RecordStatusIndicator));
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.PlayWorldSound)), nameof(SkipConsumedUi));
            core.Game.Player = new GamePlayer { _Body = player };
            nativeStatusLifecycle = true;
            using var receipt = new StreamWriter(Path.Combine(directory, "harmony-burning-illness-" + (chinese ? "zh" : "en") + ".jsonl"));
            void Clear()
            {
                stepOutput.Clear();
                lastStepLogColor = null;
                lastPopup = null;
            }
            void Verify(string route, string expected, bool popup = false, string color = null, string because = null, int? duration = null)
            {
                string emitted = popup ? lastPopup : stepOutput.Count == 1 ? stepOutput[0].Message : null;
                Check(expected == (emitted == null ? null : ColorUtility.StripFormatting(emitted))
                    && (expected == null || popup ? stepOutput.Count == 0 : stepOutput.Count == 1 && stepOutput[0].Channel == "log")
                    && (popup || lastPopup == null) && (color == null || color == lastStepLogColor),
                    "The original status path lost its message, color or channel: " + route + " / " + emitted + " / " + expected);
                receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    route, emitted, popup, color = lastStepLogColor, because, duration,
                    walking = core.PlayerWalking, indicators = statusFollower.Indicators,
                }));
            }
            const string guard = "fixture reason";
            void Burn(string route, GameObject target, bool active, bool visible, bool audible, bool trifling,
                string zh, string en, string color)
            {
                statusFollower = (follower, audible, 0);
                follower.Render.Visible = visible;
                follower.IsTrifling = trifling;
                core.PlayerWalking = active ? "?" : "";
                GameObject.AutomoveInterruptBecause = guard;
                GameObject.AutomoveInterruptTurn = -1;
                Clear();
                var burning = new Burning(3);
                Check(burning.Apply(target) && burning.Duration == 3, "The original burning application changed its effect duration: " + route);
                string reason = chinese ? zh : en;
                string raw = GameObject.AutomoveInterruptBecause;
                Check(ColorUtility.StripFormatting(raw) == (reason ?? guard)
                    && GameObject.AutomoveInterruptTurn == (reason == null ? -1 : core.Game.Turns)
                    && core.PlayerWalking == (active && reason == null ? "?" : "")
                    && statusFollower.Indicators == (color == "r" ? 1 : 0),
                    "The original burning application changed the activity, reason or indicator: " + route + " / " + raw);
                Verify(route, reason == null ? null : chinese ? "因为" + reason + "，你停止了探索。" : "You stop exploring because " + reason + ".",
                    color: color, because: raw, duration: burning.Duration);
            }
            Burn("burn-player", player, true, true, false, false, "你着火了", "you caught fire", "y");
            Burn("burn-visible", follower, true, true, false, false, "你看见旅伴着火了", "you see the companion catch fire", "r");
            Burn("burn-audible", follower, true, false, true, false, "你听见北边的旅伴着火的动静", "you hear the companion catch fire to the north", "r");
            Burn("burn-unperceived", follower, true, false, false, false, null, null, null);
            Burn("burn-trifling", follower, true, true, true, true, null, null, null);
            Burn("burn-inactive", player, false, true, false, false, null, null, null);
            statusFollower = default;
            const string nausea = "The poison begins to abate, but you still feel nauseous.";
            const string recovered = "You no longer feel ill.";
            var illness = new Ill { Object = player, Duration = 3 };
            Clear();
            Check(illness.Message == (chinese ? "毒性开始消退，但你仍然恶心。" : nausea) && illness.Apply(player),
                "The original illness default did not enter its apply event.");
            Verify("ill-apply", illness.Message, duration: illness.Duration);
            Clear();
            player.Effects.Add(illness);
            Check(!new Ill { Duration = 8 }.Apply(player) && illness.Duration == 8, "The original illness did not extend silently.");
            Verify("ill-extend", null, duration: illness.Duration);
            player.Effects.Remove(illness);
            Clear();
            illness.Remove(player);
            Verify("ill-remove-log", chinese ? "你不再感到不适了。" : recovered);
            Clear();
            illness.StopMessageUsePopup = true;
            illness.Remove(player);
            Verify("ill-remove-popup", chinese ? "你不再感到不适了。" : recovered, popup: true);
            Clear();
            illness.Remove(follower);
            Verify("ill-remove-npc", null);
            Clear();
            illness.FireEvent(Event.New("Recuperating"));
            Check(illness.Duration == 0, "The original recuperation did not clear the illness duration.");
            Verify("ill-recuperate", chinese ? "你病好了。" : "You are no longer ill.", duration: illness.Duration);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            core.Game.Player = previousPlayer;
            (core.PlayerWalking, GameObject.AutomoveInterruptBecause, GameObject.AutomoveInterruptTurn) = previousMovement;
            nativeStatusLifecycle = false;
            statusFollower = default;
            stepOutput.Clear();
        }
        System.Console.WriteLine("Burning and illness lifecycle: native activity interruption, colored logs, popup, recovery, and silent branches.");
    }

    private static bool expectStockRobotWakeDiagnostic;
    private static int stockRobotWakeDiagnostics;

    private static void VerifySleepLifecycle(bool chinese, XRLCore core, string directory)
    {
        var zone = new Zone(80, 25);
        GameObject Person(bool robot, bool player = false)
        {
            string name = player ? "wanderer" : chinese ? "旅伴" : "companion";
            var obj = CookbookObject("Sleep lifecycle fixture", player ? name : "{{G|" + name + "}}");
            obj.SetBlueprint(new GameObjectBlueprint { Name = obj.Blueprint,
                Tags = robot ? new Dictionary<string, string> { ["Robot"] = "" } : new Dictionary<string, string>() });
            obj.GenderName = "neuter";
            obj.Render.Visible = true;
            obj.Physics = new Physics { ParentObject = obj, _CurrentCell = zone.GetCell(player ? 4 : 5, 4) };
            obj.AddPart(new Brain { ParentObject = obj }, DoRegistration: false);
            foreach (var (stat, value) in new[] { ("DV", 14), ("Energy", 2000), ("Intelligence", 20), ("Agility", 20), ("MoveSpeed", 100) })
                obj.Statistics[stat] = new Statistic(new StatisticBlueprint { Name = stat, Minimum = 0 }) { _Value = value, Owner = obj };
            obj.Energy = obj.Statistics["Energy"];
            return obj;
        }
        var game = core.Game;
        var oldPlayer = game.Player;
        var oldActionManager = game.ActionManager;
        var oldEvents = game.RegisteredEvents;
        var oldMovement = (core.PlayerWalking, GameObject.AutomoveInterruptBecause, GameObject.AutomoveInterruptTurn);
        var oldRandom = (Stat.Rand, Stat.Rnd);
        long oldTurn = game.Turns;
        var fixture = new Harmony("qud.zh.sleep.lifecycle");
        var wakeInput = AccessTools.DeclaredMethod(typeof(Asleep), nameof(Asleep.HandleEvent), new[] { typeof(InventoryActionEvent) });
        Check(Harmony.GetPatchInfo(wakeInput)?.Owners.Count is null or 0,
            "The original Asleep wake interaction was patched instead of using its native string lookup.");
        void Prefix(MethodBase method, string name) => fixture.Patch(method, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), name));
        try
        {
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.IsVisible), Type.EmptyTypes), nameof(FixtureArcVisibility));
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.PlayWorldSound)), nameof(SkipConsumedUi));
            Prefix(AccessTools.DeclaredMethod(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.PlayWorldSound)), nameof(SkipConsumedUi));
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.ParticleText),
                new[] { typeof(string), typeof(char), typeof(bool), typeof(float), typeof(float) }), nameof(SkipConsumedUi));
            game.RegisteredEvents = EventRegistry.Get();
            game.ActionManager = new ActionManager();
            nativeStatusLifecycle = true;
            using var receipt = new StreamWriter(Path.Combine(directory, "harmony-sleep-lifecycle-" + (chinese ? "zh" : "en") + ".jsonl"));
            void Clear()
            {
                lastPopup = null;
                stepOutput.Clear();
            }

            foreach (bool robot in new[] { false, true })
            {
                var player = Person(robot, player: true);
                game.Player = new GamePlayer { _Body = player };
                var sleeper = Person(robot);
                string kind = robot ? "robot" : "organic";
                string Enter(bool self) => (chinese
                    ? (self ? "你" : "旅伴") + (robot ? "进入了睡眠模式。" : "睡着了。")
                    : (self ? "You " : "The companion ") + (robot ? (self ? "enter" : "enters") + " sleep mode." : (self ? "fall" : "falls") + " asleep."));
                string Wake(bool self) => chinese
                    ? (self ? "你" : "旅伴") + (robot ? "退出了睡眠模式。" : "醒了。")
                    : (self ? "You " : "The companion ") + (robot ? (self ? "exit" : "exits") + " sleep mode." : (self ? "wake" : "wakes") + " up.");
                void Observe(string route, GameObject target, string expected, int logs, bool popup = false,
                    int spent = 0, bool exit = false, int stockDiagnostics = 0)
                {
                    string actual = popup ? lastPopup : stepOutput.Count == 0 ? null : stepOutput[0].Message;
                    Check(expected == (actual == null ? null : ColorUtility.StripFormatting(actual))
                        && stepOutput.Count == logs && stepOutput.All(row => row.Channel == "log") && (popup || lastPopup == null),
                        "Wrong original sleep message, order or visibility: " + route + " / " + actual + " / " + expected
                        + " / " + string.Join(" | ", stepOutput));
                    receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                    {
                        kind, route, logs = stepOutput.Select(row => row.Message).ToArray(), popup = lastPopup, spent, exit, stockDiagnostics,
                        dv = target.Stat("DV"), sleeping = target.HasEffect<Asleep>(), dazed = target.GetEffect<Dazed>()?.Duration,
                    }));
                }
                Asleep Start(GameObject target, string route, bool self = false, bool visible = true)
                {
                    target.Render.Visible = visible;
                    game.Turns = oldTurn;
                    Stat.Rand = new Random(101);
                    Stat.Rnd = new Random(209);
                    Clear();
                    var sleep = new Asleep(5, Voluntary: true, Prone: false);
                    Check(target.ApplyEffect(sleep) && sleep.Duration == 5 && target.HasEffect<Asleep>() && target.Stat("DV") == 2
                        && target.Energy.BaseValue == 0 && Asleep.UsesSleepMode(target) == robot,
                        "The original sleep effect changed duration, type, energy or DV.");
                    Observe(route, target, visible ? Enter(self) : null, visible ? 1 : 0);
                    return sleep;
                }
                void Natural(GameObject target, Asleep sleep, string route, bool self = false, bool visible = true)
                {
                    Clear();
                    sleep.Duration = 0;
                    Check(target.RemoveEffect(sleep) && !target.HasEffect<Asleep>() && target.Stat("DV") == 14,
                        "The original sleeper did not restore DV on removal.");
                    Observe(route, target, visible ? Wake(self) : null, visible ? 1 : 0);
                }
                Natural(player, Start(player, "player-enter", self: true), "player-wake", self: true);
                Natural(sleeper, Start(sleeper, "hidden-enter", visible: false), "hidden-wake", visible: false);
                Natural(sleeper, Start(sleeper, "visible-enter"), "visible-wake");

                var active = Start(sleeper, "interaction-enter");
                InventoryActionEvent WakeSleeper() => new() { Actor = player, Item = sleeper, Command = "WakeSleeper" };
                if (robot)
                {
                    Clear();
                    var fail = WakeSleeper();
                    active.HandleEvent(fail);
                    Check(!fail.InterfaceExitRequested() && active.Duration == 5 && sleeper.HasEffect<Asleep>(),
                        "A player without the repair skill woke the robot.");
                    Observe("interaction-no-skill", sleeper, chinese ? "你不知道该怎么唤醒旅伴。" : "You can't figure out how to wake the companion.", 0, popup: true);
                    player.AddPart(new XRL.World.Parts.Skill.Tinkering_Repair { ParentObject = player }, DoRegistration: false);
                }
                Clear();
                player.Energy.BaseValue = 2000;
                var interact = WakeSleeper();
                expectStockRobotWakeDiagnostic = robot && !chinese;
                stockRobotWakeDiagnostics = 0;
                try
                {
                    active.HandleEvent(interact);
                }
                finally
                {
                    expectStockRobotWakeDiagnostic = false;
                }
                int spent = 2000 - player.Energy.BaseValue;
                Check(interact.InterfaceExitRequested() && !sleeper.HasEffect<Asleep>() && sleeper.Stat("DV") == 14 && spent is >= 900 and <= 1100,
                    "The original wake interaction changed expenditure, exit or effect state.");
                Check(stockRobotWakeDiagnostics == (robot && !chinese ? 2 : 0), "The stock English robot diagnostic changed.");
                string action = robot ? (chinese ? "你按下了旅伴的启动面板。" : "You press =object.poss:activation panel=.")
                    : chinese ? "你轻轻摇醒了旅伴。" : "You gently shake the companion awake.";
                Observe("interaction-wake", sleeper, action, robot ? 0 : 1, popup: true, spent: spent,
                    exit: interact.InterfaceExitRequested(), stockDiagnostics: stockRobotWakeDiagnostics);
                if (!robot)
                    Check(ColorUtility.StripFormatting(stepOutput[0].Message) == Wake(false), "The normal wake log did not follow the popup.");

                foreach (string cause in new[] { "TakeDamage", "WakeUp" })
                {
                    sleeper = Person(robot);
                    var interrupted = Start(sleeper, cause + "-enter");
                    Clear();
                    interrupted.FireEvent(Event.New(cause));
                    Check(interrupted.Duration == 5 && sleeper.HasEffect<Asleep>() && !sleeper.HasEffect<Dazed>(),
                        "The original same-turn emergency gate was bypassed.");
                    Observe(cause + "-same-turn", sleeper, null, 0);
                    game.Turns += 1;
                    Clear();
                    interrupted.FireEvent(Event.New(cause));
                    Check(!sleeper.HasEffect<Asleep>() && sleeper.Stat("DV") == 14 && sleeper.GetEffect<Dazed>()?.Duration is 3 or 4,
                        "The original emergency route lost the daze or did not restore DV.");
                    string announcement = robot
                        ? (chinese ? "紧急中断触发，旅伴退出了睡眠模式。" : "The companion exits sleep mode by emergency interrupt.")
                        : (chinese ? "旅伴迷迷糊糊地醒了过来。" : "The companion wakes up in a daze.");
                    Observe(cause + "-wake", sleeper, announcement, 2);
                }
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            game.Player = oldPlayer;
            game.ActionManager = oldActionManager;
            game.RegisteredEvents = oldEvents;
            game.Turns = oldTurn;
            (Stat.Rand, Stat.Rnd) = oldRandom;
            (core.PlayerWalking, GameObject.AutomoveInterruptBecause, GameObject.AutomoveInterruptTurn) = oldMovement;
            nativeStatusLifecycle = false;
            stepOutput.Clear();
        }
        System.Console.WriteLine("Sleep lifecycle: stock organic and robot apply, remove, manual and emergency wake, visibility and state.");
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
        var storedDefault = new Ill(10, Message: nausea);
        lastThreat = null;
        Check(storedDefault.Apply(actor) && storedDefault.Message == nausea && lastThreat == illness.Message && !lastThreatOptions.UsePopup,
            "The archived default illness missed its native resource or changed the stored message.");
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

    private static void VerifyAutoexploreReasons(bool chinese, XRLCore core, string directory)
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
        var zoneField = AccessTools.DeclaredField(typeof(FasterDMapAutoexplore), "AutoexploreZone");
        var actField = AccessTools.DeclaredField(typeof(FasterDMapAutoexplore), "AutoexploreLastAct");
        var priorZone = zoneField.GetValue(null);
        var priorAct = actField.GetValue(null);
        var player = core.Game.Player.Body;
        var priorPhysics = player.Physics;
        using var receipt = new StreamWriter(Path.Combine(directory, "harmony-autoexplore-dispatch-" + (chinese ? "zh" : "en") + ".jsonl"));
        void Interrupt(string route, string source, string translated)
        {
            core.PlayerWalking = "?";
            lastThreat = null;
            FasterDMapAutoexplore.FindAutoexploreStep(false, out string step, out bool blackout);
            string expected = chinese ? "因为" + translated + "，你停止了探索。" + StatusMark
                : "You stop exploring because " + source + ".";
            Check(lastThreat == expected && lastThreatOptions == ('y', false, false, true),
                "Incorrect autoexplore notice or channel: " + lastThreat);
            string raw = GameObject.AutomoveInterruptBecause;
            Check(raw == source && GameObject.AutomoveInterruptTurn == 42 && !AutoAct.IsActive() && step == "." && !blackout,
                "Autoexplore changed the stored reason, turn, action state or returned step.");
            receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
            {
                route, raw, text = lastThreat, turn = GameObject.AutomoveInterruptTurn, step, blackout,
                active = AutoAct.IsActive(), color = lastThreatOptions.Color.ToString(),
                lastThreatOptions.FromDialog, lastThreatOptions.UsePopup, lastThreatOptions.AlwaysVisible,
            }));
            lastThreat = null;
            AutoAct.Interrupt(raw);
            Check(lastThreat == null, "Inactive autoexplore logged another notice.");
        }

        try
        {
            zoneField.SetValue(null, zone);
            actField.SetValue(null, AutoAct.Count);
            player.Physics = new Physics { ParentObject = player, _CurrentCell = start };
            AutoexploreGuard.Reset(zone);
            AutoexploreGuard.RecordStepHistory(start, "E");
            for (int i = 0; i < 5; i++)
                Check(AutoexploreGuard.DoSanityCheck(start, zone) == null, "Early blocked autoexplore exit.");
            Check(AutoexploreGuard.IsBlocked(1, 0) && AutoexploreGuard.IsDeadCell(1, 0), "Blocked neighbor bookkeeping changed.");
            Interrupt("blocked", "you can't move", "你动不了");

            AutoexploreGuard.Reset(zone);
            foreach (Cell step in new[] { start, east, start, east })
            {
                Check(AutoexploreGuard.DoSanityCheck(step, zone) == null, "Early autoexplore cycle exit.");
                AutoexploreGuard.RecordStepHistory(step, null);
            }
            Interrupt("cycle", "you are going in circles", "你在原地绕圈");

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
            Interrupt("stalled", "you aren't making progress exploring the area", "探索这片区域一直没有进展");
        }
        finally
        {
            zoneField.SetValue(null, priorZone);
            actField.SetValue(null, priorAct);
            player.Physics = priorPhysics;
            AutoAct.Digging = previousDigging;
        }
        Console.WriteLine("Auto act: nine original description paths and three exploration interrupt reasons.");
        Console.WriteLine("Autoexplore dispatch: original blocked, cyclic and stalled FindAutoexploreStep exits.");
    }

    private static bool moteVisible;
    private static string moteDestination;
    private static List<(GameObject Source, string Text, bool Popup)> moteMessages;
    private static List<string> moteActions;

    private static bool MoteReadiness(ref ActivePartStatus __result) { __result = ActivePartStatus.Operational; return false; }
    private static bool MoteVisibility(ref bool __result) { __result = moteVisible; return false; }
    private static bool MoteDestination(ref string __result) { __result = moteDestination; return false; }
    private static bool MoteDestroy(ref bool __result) { moteActions.Add("destroy"); __result = true; return false; }
    private static bool MoteCharge(ref bool __result) { moteActions.Add("charge"); __result = true; return false; }

    private static bool MoteOutput(GameObject Source, string Msg, char Color, bool FromDialog, bool UsePopup)
    {
        Check(Color == ' ' && !FromDialog, "The original combat notice changed its presentation flags.");
        moteMessages.Add((Source, Msg, UsePopup));
        moteActions.Add("message");
        return false;
    }

    private static bool MoteMove(string Zone, int X, int Y, IEvent FromEvent, GameObject Device, ref bool __result)
    {
        Check(Zone == moteDestination && X == -1 && Y == -1 && FromEvent is TookDamageEvent
            && Device.GetBlueprint().Name == "Black Mote", "The original teleport request changed destination, coordinates, source or item.");
        moteActions.Add("teleport");
        __result = true;
        return false;
    }

    private static void VerifyBlackMoteNotices(bool chinese, string stock, string catalog, string directory)
    {
        var ranged = AccessTools.DeclaredMethod(typeof(CancelRangedAttacks), nameof(CancelRangedAttacks.HandleEvent),
            new[] { typeof(DefenderMissileHitEvent) });
        var move = AccessTools.DeclaredMethod(typeof(RandomLongRangeTeleportOnDamage), "PerformTeleport");
        var adapter = AccessTools.DeclaredMethod(typeof(ConfiguredCombatNoticePatch), nameof(ConfiguredCombatNoticePatch.Translate));
        Check(new[] { ranged, move }.All(method => PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(adapter)) == 1),
            "The two Black Mote paths did not retain exactly one source lookup each.");
        var mod = Blank<ModInfo>();
        AccessTools.Field(typeof(ModInfo), "ID").SetValue(mod, ScopedStringLoadPatch.ModId);
        string bundle = Path.GetDirectoryName(catalog);
        WithProbeStringLayer(chinese, () => new[] { Path.Combine(bundle, "QudZhBase.Strings.zh.xml"), catalog }, () =>
        {
            using var reader = XmlReader.Create(Path.Combine(stock, "ObjectBlueprints", "Items.xml"),
                new XmlReaderSettings { CheckCharacters = false });
            var original = XElement.Load(reader);
            var translated = XElement.Load(Path.Combine(bundle, "QudZhBase.Objects.xml"));
            string Frame(XElement root, Type part) => (string)root.Elements("object")
                .Single(node => (string)node.Attribute("Name") == "Black Mote").Elements("part")
                .Single(node => (string)node.Attribute("Name") == part.Name).Attribute("Message");
            var item = CookbookObject("Black Mote", chinese ? "{{Y|黑微粒}}" : "{{Y|black mote}}");
            var projectile = CookbookObject("Mote arrow fixture", chinese ? "{{C|箭矢}}" : "{{C|arrow}}");
            var actor = CookbookObject("Mote actor fixture", chinese ? "{{G|旅人}}" : "{{G|traveler}}");
            foreach (var obj in new[] { item, projectile, actor })
                obj.GenderName = "neuter";
            var deflector = new CancelRangedAttacks { ParentObject = item, Chance = 100, UseChargeOnAttempt = false, UseChargeOnSuccess = true };
            var teleporter = new RandomLongRangeTeleportOnDamage { ParentObject = item, Chance = 100 };
            var damage = new TookDamageEvent { Object = actor, Damage = new Damage(1) };
            var fixture = new Harmony("hallelujahjeff.qud.zh.black-mote.fixture");
            void Hook(MethodBase method, string name) => fixture.Patch(method,
                prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), name)) { priority = Priority.First });
            MethodInfo Call(MethodBase method, string name) => PatchProcessor.GetOriginalInstructions(method)
                .Select(op => op.operand).OfType<MethodInfo>().Distinct().Single(call => call.Name == name);
            var savedRandom = Stat.Rnd;
            try
            {
                Stat.Rnd = new Random(1826);
                Hook(AccessTools.DeclaredMethod(typeof(IActivePart), nameof(IActivePart.GetActivePartStatus)), nameof(MoteReadiness));
                Hook(Call(ranged, nameof(IActivePart.ConsumeCharge)), nameof(MoteCharge));
                Hook(Call(ranged, nameof(GameObject.Obliterate)), nameof(MoteDestroy));
                Hook(Call(move, nameof(SpaceTimeVortex.GetRandomDestinationZoneID)), nameof(MoteDestination));
                Hook(Call(move, nameof(GameObject.ZoneTeleport)), nameof(MoteMove));
                Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.IsVisible)), nameof(MoteVisibility));
                Hook(AccessTools.DeclaredMethod(typeof(Messaging), "HandleMessage", new[] { typeof(GameObject), typeof(string),
                    typeof(char), typeof(bool), typeof(bool), typeof(GameObject), typeof(GameObject), typeof(string), typeof(string) }), nameof(MoteOutput));
                moteMessages = new List<(GameObject, string, bool)>();
                moteActions = new List<string>();
                using var rows = new StreamWriter(Path.Combine(directory, "harmony-black-mote-" + (chinese ? "zh" : "en") + ".jsonl"));
                void Verify(string route, string expected, bool popup, params string[] actions)
                {
                    Check(moteActions.SequenceEqual(actions) && (expected == null ? moteMessages.Count == 0
                        : moteMessages.SequenceEqual(new[] { (item, expected, popup) })),
                        "Black Mote " + route + " changed output or routing: " + string.Join(", ", moteActions) + " / "
                        + string.Join("; ", moteMessages.Select(row => row.Text)) + " expected " + expected);
                    rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { route, text = moteMessages.Select(row => row.Text).SingleOrDefault(), actions, popup }));
                    moteMessages.Clear();
                    moteActions.Clear();
                }
                void Deflect(bool stopped)
                {
                    var hit = new DefenderMissileHitEvent { Defender = item, Projectile = projectile };
                    Check(deflector.HandleEvent(hit) != stopped && hit.Done == stopped, "Black Mote changed the projectile result.");
                }
                void Teleport(bool popup, bool moved)
                    => Check((bool)move.Invoke(teleporter, new object[] { actor, popup, damage }) == moved, "Black Mote changed the teleport result.");
                string Render(string frame, GameObject subject, GameObject obj, bool strip = false)
                    => frame.StartReplace().SetSubject(subject).SetObject(obj).StripColors(strip).ToString();
                moteVisible = true;
                moteDestination = "JoppaWorld.1.1.1.1.10";
                string deflect = Frame(original, deflector.GetType());
                string teleport = Frame(original, teleporter.GetType());
                foreach (bool configured in new[] { false, true })
                {
                    string suffix = configured ? "-xml" : "-stock";
                    deflector.Message = chinese && configured ? Frame(translated, deflector.GetType()) : deflect;
                    Deflect(true);
                    Verify("deflect" + suffix, chinese ? "{{Y|黑微粒}}吞没了{{C|箭矢}}！" + StatusMark
                        : Render(deflect, item, projectile), false, "charge", "message", "destroy");
                    teleporter.Message = chinese && configured ? Frame(translated, teleporter.GetType()) : teleport;
                    Teleport(true, true);
                    Verify("popup" + suffix, chinese ? "旅人踉跄着撞进了黑微粒！" + StatusMark : Render(teleport, actor, item, true),
                        true, "message", "teleport");
                    Teleport(false, true);
                    Verify("log" + suffix, chinese ? "{{G|旅人}}踉跄着撞进了{{Y|黑微粒}}！" + StatusMark : Render(teleport, actor, item),
                        false, "message", "teleport");
                }
                moteVisible = false;
                Deflect(true);
                Verify("deflect-hidden", null, false, "charge", "destroy");
                Teleport(false, true);
                Verify("teleport-hidden", null, false, "teleport");
                moteVisible = true;
                moteDestination = null;
                Teleport(true, false);
                Verify("no-destination", null, false);
                deflector.Chance = 0;
                Deflect(false);
                Verify("no-deflection", null, false);
                moteDestination = "JoppaWorld.1.1.1.1.10";
                deflector.Chance = 100;
                deflector.Message = teleporter.Message = "";
                Deflect(true);
                Verify("empty-deflect", null, false, "charge", "destroy");
                Teleport(true, true);
                Verify("empty-teleport", null, false, "teleport");
                deflector.Message = teleporter.Message = "Unknown source.";
                Deflect(true);
                Verify("custom-deflect", "Unknown source.", false, "charge", "message", "destroy");
                Teleport(false, true);
                Verify("custom-teleport", "Unknown source.", false, "message", "teleport");
            }
            finally
            {
                Stat.Rnd = savedRandom;
                fixture.UnpatchAll(fixture.Id);
                moteMessages = null;
                moteActions = null;
            }
        }, mod);
        Console.WriteLine("Black Mote: original deflection and teleport, XML and raw sources, visibility, markup and action order verified.");
    }

    private static void VerifyStandaloneStatusPhrases(bool chinese, string catalog, string directory)
    {
        var mod = Blank<ModInfo>();
        AccessTools.Field(typeof(ModInfo), "ID").SetValue(mod, ScopedStringLoadPatch.ModId);
        string bundle = Path.GetDirectoryName(catalog);
        WithProbeStringLayer(chinese, () => new[] { Path.Combine(bundle, "QudZhBase.Strings.zh.xml") }, () =>
        {
            string name = chinese ? "{{Y|测试枪}}" : "{{Y|Test Gun}}";
            var weapon = CookbookObject("Standalone ammo fixture", name);
            weapon.GenderName = "neuter";
            weapon.SetIntProperty("ProperNoun", 1);
            var part = new EnergyAmmoLoader { ParentObject = weapon };
            var discharge = new ElectricalDischargeLoader { ParentObject = weapon };
            using var rows = new StreamWriter(Path.Combine(directory, "harmony-standalone-status-" + (chinese ? "zh" : "en") + ".jsonl"));
            void Verify(string route, ActivePartStatus status, string en, string zh, string color)
            {
                string phrase = "{{" + color + "|" + (chinese ? zh : en) + "}}";
                string actual = part.GetStatusPhrase(status);
                string energy = part.GetStatusMessage(status);
                string electrical = discharge.GetStatusMessage(status);
                Check(actual == phrase, "Standalone status fragment changed: " + route + " / " + actual + " expected " + phrase);
                if (status == ActivePartStatus.Unpowered)
                {
                    Check(energy.Contains(chinese ? "咔嗒" : "clicks") && electrical.Contains(chinese ? "咔哒" : "clicks")
                        && !energy.Contains(phrase) && !electrical.Contains(phrase), "The stock empty-power click was replaced by a status: " + energy + " / " + electrical);
                }
                else
                {
                    Check(chinese ? energy == name + "目前" + phrase + "。" && electrical == name + "当前状态：" + phrase + "。"
                        : energy == weapon.Does("are") + " " + phrase + "." && electrical == energy,
                        "Standalone appended status has the wrong name, color or grammar: " + energy + " / " + electrical);
                }
                rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { route, phrase = actual, energy, electrical }));
            }
            Verify("emp", ActivePartStatus.EMP, "disabled by electromagnetic pulse", "因电磁脉冲停机", "W");
            Verify("unpowered", ActivePartStatus.Unpowered, "unpowered", "未供能", "K");
            Verify("unfueled", ActivePartStatus.ProcessInputMissing, "unfueled", "无燃料", "K");
            Verify("contaminated", ActivePartStatus.ProcessInputInvalid, "disabled by fuel contamination", "因燃料受污染停机", "g");
            Verify("switched-off", ActivePartStatus.SwitchedOff, "switched off", "已关闭", "K");
            Verify("nonfunctional", ActivePartStatus.Rusted, "nonfunctional", "无法运作", "r");
            Verify("no-boot-part", ActivePartStatus.Booting, "still warming up", "仍在预热", "b");
            var boot = new BootSequence { ParentObject = weapon };
            weapon.AddPart(boot, DoRegistration: false);
            Check(!boot.IsObvious(), "The boot fixture was unexpectedly visible.");
            Verify("hidden-boot", ActivePartStatus.Booting, "nonfunctional", "无法运作", "r");
            boot.AlwaysObvious = true;
            Check(boot.IsObvious(), "The explicit boot readout did not become visible.");
            Verify("visible-boot", ActivePartStatus.Booting, "still warming up", "仍在预热", "b");
        }, mod);
        Console.WriteLine("Standalone device status: seven native phrases through energy and discharge notices, and original hidden or visible boot readouts.");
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
        => WithProbeStringLayer(chinese, () => Directory.GetFiles(workshop, "Strings*.xml"), verify);

    private static void WithProbeStringLayer(bool chinese, Func<IEnumerable<string>> paths, Action verify, ModInfo mod = null,
        bool standaloneOnly = false)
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
                foreach (string path in paths())
                {
                    string name = "status-notice-workshop-" + Path.GetFileName(path).ToLowerInvariant();
                    DataManager.contents.Add(name, File.ReadAllText(path));
                    workshopPaths.Add(name);
                    ordered.Add(new DataFile { Path = name, Mod = mod });
                }
                ordered.AddRange(standaloneOnly
                    ? before.Where(source => source.Mod != null || !source.Path.StartsWith("status-notice-workshop-", StringComparison.Ordinal))
                    : before);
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
        internal GameObject VisibleTarget;

        public override bool WantEvent(int id, int cascade)
            => id == PooledEvent<ExtraHostilePerceptionEvent>.ID || base.WantEvent(id, cascade);

        public override bool HandleEvent(ExtraHostilePerceptionEvent e)
        {
            if (VisibleTarget == null)
                return Route?.HandleEvent(e) ?? base.HandleEvent(e);
            e.Hostile = VisibleTarget;
            e.PerceiveVerb = null;
            e.TreatAsVisible = true;
            return true;
        }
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

    private sealed class DefaultOngoingActionFixture : OngoingAction { }

    private static void VerifyHostileSpotNotices(bool chinese, GameObject actor, GameObject hostile, XRLCore core, string directory)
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
            Check(new DefaultOngoingActionFixture().GetDescription() == (chinese ? "行动" : "acting"),
                "The original generic ongoing action did not read its native language resource.");
            Console.WriteLine("Ongoing action archive: native base action label and English fallback.");
            using var rows = new StreamWriter(Path.Combine(directory, "harmony-hostile-spots-" + (chinese ? "zh" : "en") + ".jsonl"));
            void Record(string route, string channel, string message, string verb, bool visible, string color = null)
                => rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { route, channel, message, verb, visible, color,
                    walking = core.PlayerWalking, popupLogged = channel == "popup" && lastPopupLogged }));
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
                    && !lastPopup.Contains("岩卫兵") && !lastPopupLogged, "Incorrect or revealing hostile popup: " + lastPopup);
                Record(route.Raw + "-prior", "popup", lastPopup, actual, visible);

                lastPopup = null;
                stepOutput.Clear();
                Check(AutoAct.CheckHostileInterrupt(logSpot: true) && core.PlayerWalking == ""
                    && lastPopup == null && stepOutput.Count == 1, "Incorrect active interruption channel or state.");
                string message = stepOutput[0].Message;
                Check(message.StartsWith(alert)
                    && message.EndsWith(chinese ? "，于是中止了探索。" + StatusMark : " and stop exploring.")
                    && !message.Contains("岩卫兵"), "Incorrect or revealing hostile log: " + message);
                Record(route.Raw + "-active", "log", message, actual, visible, lastStepLogColor);
                hostile.Effects.Remove(route.Effect);
            }

            core.PlayerWalking = "?";
            stepOutput.Clear();
            Check(!ExtraHostilePerceptionEvent.Check(actor, out var missing, out string fallback, out bool visibleFallback)
                && missing == null && fallback == (chinese ? "感知到" : "perceive") && !visibleFallback,
                "Wrong default perception verb or missing-target result: " + fallback);
            Check(!AutoAct.CheckHostileInterrupt(logSpot: true) && core.PlayerWalking == "?" && stepOutput.Count == 0,
                "Perception interrupted without a matching effect.");
            Record("no-detection", null, null, fallback, visibleFallback);
            router.VisibleTarget = hostile;
            foreach (bool prior in new[] { true, false })
            {
                lastPopup = null;
                stepOutput.Clear();
                core.PlayerWalking = "?";
                Check(actor.ArePerceptibleHostilesNearby(logSpot: !prior, popSpot: prior, setting: "?", CheckingPrior: prior),
                    "A provided visible target did not enter the original hostile notification.");
                string message = prior ? lastPopup : stepOutput.Single().Message;
                Check((prior ? stepOutput.Count == 0 && !lastPopupLogged : lastPopup == null)
                    && core.PlayerWalking == "?" && message.Contains("岩卫兵") && !message.Contains("一阵响动")
                    && (chinese ? message.StartsWith("你看见北边的") && message.EndsWith(
                        (prior ? "，于是没有开始探索。" : "，于是中止了探索。") + StatusMark)
                        : message.StartsWith("You see ") && message.EndsWith(prior ? ", so you refrain from exploring." : " and stop exploring.")),
                    "The original visible target lost its phrase or notification channel: " + message);
                Record(prior ? "sight-prior" : "sight-active", prior ? "popup" : "log", message,
                    chinese ? "看见" : "see", true, prior ? null : lastStepLogColor);
            }
            router.VisibleTarget = null;
            foreach (bool threat in new[] { true, false })
            {
                core.PlayerWalking = "?";
                stepOutput.Clear();
                AutoAct.Interrupt(hostile, ShowIndicator: false, IsThreat: threat);
                Check(core.PlayerWalking == "" && stepOutput.Count == 1 && lastStepLogColor == (threat ? "r" : "y")
                    && stepOutput[0].Message.Contains("岩卫兵") && !stepOutput[0].Message.Contains("一阵响动")
                    && stepOutput[0].Message.EndsWith(chinese ? "，于是中止了行动。" + StatusMark : " and stop acting."),
                    "The visible interruption lost its original name, action or warning color: " + string.Join(" / ", stepOutput));
                Record(threat ? "interrupt-threat" : "interrupt-normal", "log", stepOutput[0].Message, chinese ? "看见" : "see", true, lastStepLogColor);
            }
            stepOutput.Clear();
            AutoAct.Interrupt(hostile, ShowIndicator: false, IsThreat: true);
            Check(core.PlayerWalking == "" && stepOutput.Count == 0, "Inactive interruption produced an unexpected message.");
            Record("interrupt-inactive", null, null, null, false);
        }
        finally
        {
            spotHostility = default;
            router.Route = null;
            router.VisibleTarget = null;
        }
        System.Console.WriteLine("Hostile spots: four stock sensors, both visibility and notification modes, threat colors, and inactive silence.");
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
        Console.WriteLine("Combat display: missing limbs, severed inspection and eight picker labels.");
    }

    private static void VerifySeekerHunters(bool chinese)
    {
        var seeker = AccessTools.DeclaredMethod(typeof(PsychicHunterSystem), nameof(PsychicHunterSystem.CreateSeekerHunters));
        var rank = AccessTools.DeclaredMethod(typeof(SeekerRankDisplayPatch), "Rank");
        var seekerInstructions = PatchProcessor.GetCurrentInstructions(seeker).ToList();
        Check(seekerInstructions.Count(op => op.Calls(rank)) == 1, "The original seeker title did not bind its selected rank.");
        foreach (var (source, translation) in new[] { ("Osprey", "鹗"), ("Harrier", "鹞"), ("Owl", "鸮"),
            ("Condor", "兀鹫"), ("Strix", "夜枭"), ("Eagle", "鹰"), ("Rukh", "大鹏"), ("Custom", "Custom") })
            Check(SeekerRankDisplayPatch.Rank(source) == (chinese ? translation : source), "Wrong psychic hunter rank: " + source);
        var seekerLookup = AccessTools.DeclaredMethod(typeof(Strings), "_S", new[] { typeof(string), typeof(string) });
        var seekerKeys = new[]
        {
            ("PsychicHunterSystem Ambush Multi", "{{c|You sense the animus of a vast mind. They are near.}}",
                "{{c|你感到一股强大心智散发出的敌意。那些人就在附近。}}"),
            ("PsychicHunterSystem Ambush", "{{c|You sense the animus of a vast mind. Someone is near.}}",
                "{{c|你感到一股强大心智散发出的敌意。附近有人。}}"),
        };
        foreach (var (context, source, translation) in seekerKeys)
        {
            int site = seekerInstructions.FindIndex(op => op.LoadsConstant(context));
            Check(seekerLookup != null && site >= 0 && seekerInstructions[site + 1].LoadsConstant(source)
                && seekerInstructions[site + 2].Calls(seekerLookup), "Wrong original psychic hunter ambush lookup: " + context);
            string shown = Strings._S(context, source);
            Check(shown == (chinese ? translation : source), "Wrong psychic hunter ambush text: " + shown);
        }
        Console.WriteLine("Psychic hunter: original rank binding and both native ambush lookups.");
    }

    private static void VerifySeveredLimbNames(bool chinese, GameObject actor)
    {
        var store = AccessTools.DeclaredMethod(typeof(SeveredLimbNamePatch), "Store");
        var dismember = AccessTools.DeclaredMethod(typeof(Body), nameof(Body.Dismember));
        var instructions = PatchProcessor.GetCurrentInstructions(dismember);
        Check(instructions.Count(op => op.Calls(store)) == 1 && instructions.Count(op =>
            op.Calls(AccessTools.DeclaredMethod(typeof(AfterDismemberEvent), nameof(AfterDismemberEvent.Send)))) == 1,
            "The original severed item assignment or event is missing.");
        var part = new BodyPart("Arm", "arm", "arm", new Body { ParentObject = actor });
        string label = MissingLimbsDisplayPatch.PartName(part);
        foreach (string color in new[] { "C", null })
        {
            string owner = chinese ? "岩卫兵〔本轮〕" : "rock guard";
            string Color(string text) => color == null ? text : "{{" + color + "|" + text + "}}";
            string raw = Grammar.MakePossessive(owner) + " " + Color(part.Name);
            var limb = CookbookObject("Severed limb fixture", "untouched object");
            var source = new DismemberedProperties { ParentObject = limb, BodyPart = part, SourceBlueprint = "Severed owner fixture" };
            limb.AddPart(source, DoRegistration: false);
            store.Invoke(null, new object[] { limb.Render, raw, limb, owner, color });
            string Show(bool extra)
            {
                var description = new DescriptionBuilder { Object = limb };
                description.AddBase(limb.Render.DisplayName);
                if (extra)
                    description.AddClause("fixture suffix", 100);
                return description.ToString();
            }
            string expected = chinese ? "岩卫兵的" + Color(label) + StatusMark : raw;
            Check(Show(false) == expected && Show(true).StartsWith(expected, StringComparison.Ordinal)
                && Show(true).EndsWith("fixture suffix", StringComparison.Ordinal) && limb.Render.DisplayName == raw
                && source.BodyPart == part && source.SourceBlueprint == "Severed owner fixture",
                "The severed limb name projection lost its original title, anatomy, palette or suffix: " + Show(true));
            limb.Render.DisplayName = "renamed specimen";
            Check(Show(false) == "renamed specimen", "The original capture overrode a renamed severed specimen.");
        }
        Console.WriteLine("Severed limb names: original assignment, both title builders, palette, stored identity and renaming passed.");
    }

    private static readonly List<(string Text, string Mural, string Gospel, string Popup)> dismemberChronicle = new();

    private static bool FixtureDismemberDomain(ref string __result)
    {
        __result = "glass";
        return false;
    }

    private static bool CaptureDismemberRecord(string text, string muralText, string gospelText, MuralCategory muralCategory,
        MuralWeight muralWeight)
    {
        Check(muralCategory == MuralCategory.BodyExperienceBad && muralWeight == MuralWeight.Medium,
            "The original injury changed its chronicle category or weight.");
        dismemberChronicle.Add((text, muralText, gospelText, lastPopup));
        return false;
    }

    private static void VerifyDismemberNotices(bool chinese, GameObject player)
    {
        var fixture = new Harmony("qudzh.verify.dismember-notices");
        var game = The.Game;
        var events = game.RegisteredEvents;
        var history = game.sultanHistory;
        string priorName = game.PlayerName;
        string playerName = chinese ? "旅人" : "Traveler";
        try
        {
            game.RegisteredEvents = EventRegistry.Get();
            game.sultanHistory ??= new HistoryKit.History(0L);
            game.PlayerName = playerName;
            fixture.Patch(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.GetMythicDomain)),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(FixtureDismemberDomain)));
            fixture.Patch(AccessTools.DeclaredMethod(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment)),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(CaptureDismemberRecord)));
            foreach (var (plural, silent, obliterate) in new[] { (false, false, false), (true, false, false),
                (false, true, false), (false, false, true) })
            {
                var body = new Body { ParentObject = player };
                var root = body._Body = new BodyPart("Body", "body", "body", body);
                string limb = plural ? "hands" : "hand";
                var part = new BodyPart(plural ? "Hands" : "Hand", limb, limb, body) { Extrinsic = true, Plural = plural, IgnorePosition = true };
                root.Parts = new List<BodyPart> { part };
                string name = part.GetOrdinalName();
                string shown = plural ? "双手" : "手";
                lastPopup = null;
                dismemberChronicle.Clear();
                Check(body.Dismember(part, Silent: silent, Obliterate: obliterate) == null
                    && (part.ParentBody == null) == !obliterate,
                    "The original extrinsic part was queued or failed to detach in the correct branch.");
                if (obliterate)
                {
                    Check(lastPopup == null && dismemberChronicle.Count == 0, "Obliterating a limb emitted an injury announcement.");
                    continue;
                }
                Check(dismemberChronicle.Count == 1, "The original injury did not write exactly one chronicle entry.");
                var record = dismemberChronicle[0];
                string popup = silent ? null : chinese ? "你的" + shown + "被截断了！"
                    : "Your " + name + (plural ? " are" : " is") + " dismembered!";
                Check((lastPopup == null ? null : ColorUtility.StripFormatting(lastPopup)) == (popup == null ? null : ColorUtility.StripFormatting(popup))
                    && record.Popup == lastPopup && ColorUtility.StripFormatting(record.Text) == (chinese ? "你的" + shown + "被截断了。"
                        : "Your " + ColorUtility.StripFormatting(name) + (plural ? " were" : " was") + " dismembered.")
                    && record.Mural == record.Gospel && record.Mural.Contains(playerName)
                    && ColorUtility.StripFormatting(record.Mural).Contains(chinese ? shown : ColorUtility.StripFormatting(name)),
                    "Disabling or losing an original limb changed its popup, grammar or chronicle order: " + lastPopup
                    + " / " + record.Text + " / " + record.Mural);
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            game.RegisteredEvents = events;
            game.sultanHistory = history;
            game.PlayerName = priorName;
            dismemberChronicle.Clear();
        }
        Console.WriteLine("Dismember notices: original singular, plural, silent and obliterate branches, popup before chronicle.");
    }

    private static void VerifyTwoHeadedReasons(bool chinese, GameObject actor, GameObject other, string directory)
    {
        try
        {
            other.GetBlueprint().Tags["Robot"] = "";
            using var rows = new StreamWriter(Path.Combine(directory, "harmony-two-headed-causes-" + (chinese ? "zh" : "en") + ".jsonl"));
            var cases = new (Effect Effect, string Raw, string Local)[]
            {
                (new Asleep(), "{{c|asleep}}", "{{c|昏睡}}"),
                (new Asleep { Object = other }, "{{c|sleep mode}}", "{{c|休眠中}}"),
                (new Confused(), "{{R|confused}}", "{{R|困惑}}"),
                (new Dazed(), "{{C|dazed}}", "{{C|晕眩}}"),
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
                (new SynapseSnap(), "synaptically snappy", "神经反应敏锐"),
                (new Stuck(), "stuck", "束缚"),
                (new FixtureEmptyEffect(), null, null),
                (new FixtureEmptyEffect { State = "" }, "", null),
                (new FixtureEmptyEffect { State = "a community state" }, "a community state", "a community state"),
            };
            var errors = new List<string>();
            var mutation = new TwoHeaded { ParentObject = actor };
            var head = new BodyPart { Type = "Head", Name = "head", IgnorePosition = true, Abstract = true };
            foreach (var fixture in cases)
            {
                string state = fixture.Effect.GetStateDescription();
                if (!chinese)
                    Check(state == fixture.Raw, "Wrong English effect state: " + state);
                foreach (bool definite in new[] { false, true })
                {
                    string eno = string.IsNullOrEmpty(fixture.Raw) ? (definite ? "the effect" : "a mental state") : "being " + fixture.Raw;
                    string zho = fixture.Local ?? (definite ? "该效果" : "某种心智状态");
                    stepOutput.Clear();
                    mutation.PrintMessage(head, fixture.Effect, definite);
                    string expected = chinese ? "多亏了头部，你摆脱了" + zho + "！" + StatusMark
                        : "Your head helps you shake off " + eno + "!";
                    Check(stepOutput.Count == 1 && stepOutput[0].Channel == "log" && stepOutput[0].Flag && lastStepLogColor == "g",
                        "Incorrect Two-Headed log destination or color: " + string.Join(", ", stepOutput));
                    if (stepOutput[0].Message != expected)
                        errors.Add(fixture.Effect.GetType().Name + " / " + state + " / " + stepOutput[0].Message + " / expected " + expected);
                    Check(fixture.Effect.GetStateDescription() == state, "Two-Headed changed an original effect description.");
                    rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { raw = fixture.Raw, definite, state,
                        kind = fixture.Effect.GetType().Name, text = stepOutput[0].Message, color = lastStepLogColor }));
                }
            }
            Check(errors.Count == 0, "Incorrect Two-Headed notices: " + string.Join(" | ", errors));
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
            stepOutput.Clear();
        }
        Console.WriteLine("Two-Headed reasons: original singular, plural and companion logs, named effect colors, and both unspecified-state fallbacks.");
    }

    private sealed class FixtureEmptyEffect : Effect
    {
        public string State;
        public override string GetStateDescription() => State;
    }
}
