using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Xml;
using System.Xml.Linq;
using ConsoleLib.Console;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using HistoryKit;
using Newtonsoft.Json.Linq;
using Qud.API;
using XRL;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Core;
using XRL.Liquids;
using XRL.Rules;
using XRL.UI;
using XRL.World;
using XRL.World.Anatomy;
using XRL.World.Capabilities;
using XRL.World.Conversations;
using XRL.World.Conversations.Parts;
using XRL.World.Effects;
using XRL.World.Parts;
using XRL.World.Parts.Mutation;
using XRL.World.Text;
using XRL.World.WorldBuilders;
using Grammar = XRL.Language.Grammar;
using Strings = XRL.Language.Strings;
using TextConstants = XRL.Language.TextConstants;
using RoboticizedBuilder = XRL.World.ObjectBuilders.Roboticized;

internal static partial class QuestPreviewProbe
{
    private static string importantPrompt;
    private static DialogResult importantAnswer;
    private static bool expectStockRevivalWarning;
    private static GameObject generatedObjectSample;
    private static GameObject hexacherubSample;
    private static readonly List<(string Name, int Level)> cherubFixtureMutations = new();
    private static Exception questStepDiagnostic;
    private static string[] savedDiagnosticMods;
    private static List<GameObject> offeringInventory;
    private static int offeringJournalUpdates;
    private static GameObject adjectiveImplantActor;
    private static bool adjectiveHasImplant;
    private static GameObject interactionActor;
    private static GameObject influenceTarget;
    private static string interactionFailure;
    private static string influenceRefusal;
    private static BodyPart interactionHands;
    private static bool fixtureFlightMatches;
    private static bool fixturePhaseMatches;
    private static int observedPhaseChecks;
    private const string DiagnosticBlueprint = "FixtureDiagnostic=unknown=";
    private const string DiagnosticFailure = "The fixture rejected =unknown=.";

    private static bool CaptureImportantPrompt(string Message, ref DialogResult __result)
    {
        importantPrompt = Message;
        __result = importantAnswer;
        return false;
    }

    private static bool FixtureObjectLookup(string Name)
    {
        if (Name == DiagnosticBlueprint)
            throw new InvalidOperationException(DiagnosticFailure);
        return true;
    }

    private static bool FixtureObjectDiagnostic(string Context, Exception x)
        => Context != "Failed creating:" + DiagnosticBlueprint;

    private static bool FixtureProjectionObject(string ObjectBlueprint, ref GameObject __result)
    {
        if (ObjectBlueprint is not ("PhysicalObject" or "Hologram Distraction"))
            return true;
        __result = CookbookObject(ObjectBlueprint, "fixture unchanged");
        __result.GenderName = "neuter";
        __result.AddPart(new Description { ParentObject = __result, _Short = "fixture unchanged" }, DoRegistration: false);
        if (ObjectBlueprint == "Hologram Distraction")
            __result.AddPart(new Distraction { ParentObject = __result }, DoRegistration: false);
        return false;
    }

    private static void VerifyProjectionAndInvalidObjects(bool chinese)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.object.projection.fixture");
        void Prefix(MethodBase target, string name)
            => fixture.Patch(target, prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), name)));
        string Shown(GameObject item, bool sort = false) => GetDisplayNameEvent.GetFor(item, item.Render.DisplayName,
            ForSort: sort, AsIfKnown: true, NoConfusion: true);
        var factoryField = AccessTools.Field(typeof(GameObjectFactory), "_Factory");
        object oldFactory = factoryField.GetValue(null);
        try
        {
            var factory = new GameObjectFactory();
            factoryField.SetValue(null, factory);
            Prefix(AccessTools.DeclaredMethod(typeof(GameObjectFactory), nameof(GameObjectFactory.GetBlueprint),
                new[] { typeof(string) }), nameof(FixtureObjectLookup));
            Prefix(AccessTools.DeclaredMethod(typeof(GameObjectFactory), nameof(GameObjectFactory.CreateObject),
                new[] { typeof(string) }), nameof(FixtureProjectionObject));
            Prefix(AccessTools.DeclaredMethod(typeof(MetricsManager), nameof(MetricsManager.LogException),
                new[] { typeof(string), typeof(Exception), typeof(string) }), nameof(FixtureObjectDiagnostic));

            foreach (var failed in new[] {
                factory.CreateObject(DiagnosticBlueprint, 0), factory.CreateObject(DiagnosticBlueprint, (Action<GameObject>)null),
            })
            {
                string label = chinese ? "［无效蓝图：" + DiagnosticBlueprint + "］" + StatusMark : "[invalid blueprint:" + DiagnosticBlueprint + "]";
                string detail = failed.GetPart<Description>()._Short;
                Check(failed.Blueprint == "PhysicalObject" && failed.Render.DisplayName == label
                    && detail.StartsWith((chinese ? "构建失败：" : "Failed building: ") + DiagnosticBlueprint + "\n\n", StringComparison.Ordinal)
                    && detail.Contains("InvalidOperationException: " + DiagnosticFailure)
                    && detail.EndsWith(StatusMark, StringComparison.Ordinal) == chinese,
                    "The invalid-object fallback altered identity, title, exception or newlines: " + label + " / " + detail);
            }
            var zoneManager = new ZoneManager();
            foreach (string id in new[] { "fixture-cache", null })
            {
                var missed = zoneManager.GetCachedObjects(id);
                Check(missed.Render.DisplayName == (chinese ? "无效的缓存物件：" + id + StatusMark : "INVALID CACHE OBJECT: " + id)
                    && missed.Render.ColorString == "&M^W" && missed.Render.DetailColor == "W",
                    "The invalid cache object altered the ID or original colors: " + missed.Render.DisplayName);
            }

            const string canonical = "stone crack";
            var source = CookbookObject("PondDown", canonical);
            source.GenderName = "neuter";
            source.Render.Tile = "test-tile";
            source.Render.RenderString = ">";
            source.AddPart(new HiddenRender { ParentObject = source, Found = true, DisplayName = canonical }, DoRegistration: false);
            source.AddPart(new Description { ParentObject = source, _Short = "fixture surface" }, DoRegistration: false);
            var projected = DecoyHologramEmitter.CreateHologramOf(source);
            string labelAtCreation = chinese ? "岩石裂隙" + StatusMark : canonical;
            Check(projected.Render.DisplayName == canonical && projected.Render.Tile == source.Render.Tile
                && projected.Render.RenderString == ">" && Shown(projected) == labelAtCreation && Shown(projected, sort: true) == canonical,
                "The generic hologram lost its saved source name, sort name or original graphics: " + Shown(projected));
            source.Render.DisplayName = "A different source name";
            Check(Shown(projected) == labelAtCreation, "The previously created hologram followed a later source rename.");
            projected.SetIntProperty("Renamed", 1);
            Check(Shown(projected) == canonical, "An explicitly named hologram was translated.");
            var custom = DecoyHologramEmitter.CreateHologramOf(source);
            source.SetIntProperty("ProperNoun", 1);
            var proper = DecoyHologramEmitter.CreateHologramOf(source);
            Check(Shown(custom) == source.Render.DisplayName && Shown(proper) == source.Render.DisplayName
                && proper.GetIntProperty("ProperNoun") == 1, "The stock hologram copy lost a custom or proper name.");
            source.SetIntProperty("ProperNoun", 0);
            source.Render.DisplayName = canonical;
            var placed = CookbookObject("Hologram Distraction", canonical);
            placed.AddPart(new Distraction { ParentObject = placed, Original = source }, DoRegistration: false);
            Check(Shown(placed) == labelAtCreation, "A placed projection lost its serialized source reference.");

            const string reefLabel = "palladium strut with coral growth";
            using var reader = new SerializationReader(new XRL.Serialization.FastSerialization.Cache(0));
            var polyp = new PluckablePolyp { ParentObject = CookbookObject("Palladium fixture", reefLabel) };
            polyp.ParentObject.Render.Tile = "reef_both_2";
            polyp.FinalizeRead(reader);
            Check(polyp.ParentObject.Render.DisplayName == (chinese ? "钯支柱" : "palladium strut")
                && polyp.ParentObject.Render.Tile == "reef_metal_2" && polyp.ParentObject.Render.ColorString == "&C",
                "The old polyp migration changed its original graphic or name rule.");
            polyp.ParentObject.Render.DisplayName = "An unusual brace with coral growth";
            polyp.FinalizeRead(reader);
            Check(polyp.ParentObject.Render.DisplayName == "An unusual brace", "The old polyp migration changed an unknown name.");
            var versions = (Dictionary<Branch, XRL.Version>)AccessTools.Field(
                typeof(SerializationReader.VersionCollection), "FormatVersions").GetValue(reader.Version);
            versions[Branch.Sheva] = new XRL.Version(1, (int)Branch.Sheva, 0, 409);
            polyp.ParentObject.Render.DisplayName = reefLabel;
            polyp.ParentObject.Render.Tile = "reefs_both_2";
            polyp.FinalizeRead(reader);
            Check(polyp.ParentObject.Render.DisplayName == reefLabel && polyp.ParentObject.Render.Tile == "reefs_both_2",
                "The polyp migration ran on a current format.");
            var display = new GetDisplayNameEvent { Object = polyp.ParentObject };
            display.DB.Reset();
            polyp.HandleEvent(display);
            Check(display.DB.WithClauses?.SingleOrDefault() == (chinese ? "珊瑚赘生物" : "coral growth"),
                "The normal polyp display bypassed its original clause: " + display.DB.WithClauses?.SingleOrDefault());
            display.DB.Resolve();
            string one = chinese ? "带有珊瑚赘生物" + StatusMark : "with coral growth";
            Check(display.DB.Keys.Contains(one), "The name builder changed the one-clause suffix: " + string.Join(" / ", display.DB.Keys));
            string two = Strings._T("DescriptionBuilder Multiple With Clause", "with =withClauses.andList=").SetArgument("withClauses",
                chinese ? new List<string> { "珊瑚赘生物", "测试附着物" + StatusMark } : new List<string> { "coral growth", "fixture growth" }).ToString();
            Check(two == (chinese ? "带有珊瑚赘生物与测试附着物" + StatusMark : "with coral growth and fixture growth"),
                "The name builder left an English conjunction or an inner marker: " + two);
        }
        finally
        {
            factoryField.SetValue(null, oldFactory);
            fixture.UnpatchAll(fixture.Id);
        }
        System.Console.WriteLine("Object projection and diagnostics: generic source snapshots, custom names, invalid blueprints and cache, and polyp format gates.");
    }

    private static bool FaultQuestStepPopup() => throw new InvalidOperationException("Fixture quest-step failure");

    private static bool CaptureQuestStepDiagnostic(string Context, Exception x)
    {
        if (Context != "FinishQuestStep")
            return true;
        questStepDiagnostic = x;
        return false;
    }

    private static bool SavedDiagnosticMods(ref IEnumerable<string> __result)
    {
        __result = savedDiagnosticMods;
        return false;
    }

    private static bool RunningDiagnosticMods(ref IEnumerable<string> __result)
    {
        __result = new[] { "Present mod" };
        return false;
    }

    private static bool OfferingInventory(ref List<GameObject> __result)
    {
        __result = offeringInventory;
        return false;
    }

    private static bool OfferingJournal()
    {
        offeringJournalUpdates++;
        return false;
    }

    private static void VerifyFinalDiagnostics(bool chinese, XRLGame game)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.diagnostic.fixture");
        void Prefix(MethodBase target, string name)
            => fixture.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), name)));

        var oldQuests = game.Quests;
        bool oldDisplayedError = Popup.DisplayedLoadError;
        try
        {
            Prefix(AccessTools.Method(typeof(SoundManager), nameof(SoundManager.PlayUISound)), nameof(SkipConsumedUi));
            Prefix(AccessTools.Method(typeof(XRLGame), nameof(XRLGame.PopupFinishQuestStep)), nameof(FaultQuestStepPopup));
            Prefix(AccessTools.Method(typeof(MetricsManager), nameof(MetricsManager.LogError), new[] { typeof(string), typeof(Exception) }),
                nameof(CaptureQuestStepDiagnostic));
            const string questID = "fixtureQuest";
            const string stepIDs = "fixtureStep~unused";
            var step = new QuestStep { ID = "fixtureStep", Name = "Fixture Step" };
            var quest = new Quest {
                ID = questID, Name = "Fixture Quest", StepsByID = new Dictionary<string, QuestStep> { [step.ID] = step },
            };
            game.Quests = new StringMap<Quest> { [quest.ID] = quest };
            questStepDiagnostic = null;
            stepOutput.Clear();
            Check(game.FinishQuestStep(quest, stepIDs, CanFinishQuest: false) && step.Finished && !step.Awarded
                && questStepDiagnostic is InvalidOperationException, "The original quest step exception path changed.");
            string error = questStepDiagnostic.ToString();
            string questLog = chinese ? $"完成任务步骤失败。\n任务 {questID} @ {stepIDs}\n{error}{StatusMark}"
                : $"Error finishing quest step {questID} @ {stepIDs} : {error}";
            Check(stepOutput.Count == 1 && stepOutput[0] == ("log", questLog, true) && lastStepLogColor == "R",
                "The quest step lost its identifiers, original exception or red log: " + string.Join(" / ", stepOutput));

            Prefix(AccessTools.Method(typeof(SerializationReader), nameof(SerializationReader.GetSavedMods)), nameof(SavedDiagnosticMods));
            Prefix(AccessTools.Method(typeof(ModManager), nameof(ModManager.GetRunningMods)), nameof(RunningDiagnosticMods));
            Prefix(AccessTools.Method(typeof(ModManager), nameof(ModManager.GetModTitle)), nameof(StartupModTitle));
            Prefix(AccessTools.Method(typeof(Popup), nameof(Popup.ShowYesNoCancel)), nameof(CaptureImportantPrompt));
            var reader = Blank<SerializationReader>();
            GC.SuppressFinalize(reader);
            Popup.DisplayedLoadError = false;
            foreach (var (loadable, errors, saved, answer) in new[] {
                ("save", 1, new[] { "Present mod" }, DialogResult.Cancel),
                ("zone", 3, new[] { "Missing A", "Present mod", "Missing B" }, DialogResult.No),
            })
            {
                bool repeated = Popup.DisplayedLoadError;
                savedDiagnosticMods = saved;
                importantAnswer = answer;
                importantPrompt = null;
                stepOutput.Clear();
                Popup.DisplayLoadError(reader, loadable, errors);
                string summary = chinese ? $"载入{(loadable == "save" ? "存档" : "区域")}时遇到{errors}个错误。"
                    : $"There {(errors == 1 ? "was" : "were")} {errors} error{(errors == 1 ? "" : "s")} while loading this {loadable}.";
                string missing = repeated ? (chinese ? "\n\n缺失的模组：" : "\n\nMissing mods: ") + "Missing A, Missing B." : "";
                string question = chinese ? "要检查 Player.log 中的这些错误吗？" + StatusMark
                    : "Do you want to examine these errors in the Player.log?";
                Check(importantPrompt == summary + missing + "\n\n" + question && Popup.DisplayedLoadError
                    && (repeated ? stepOutput.Count == 1 && stepOutput[0].Message == summary + (chinese ? StatusMark : "") : stepOutput.Count == 0),
                    "The original load error lost its summary, missing mods, prompt or repeat log: " + importantPrompt + " / " + string.Join(" / ", stepOutput));
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            game.Quests = oldQuests;
            Popup.DisplayedLoadError = oldDisplayedError;
            questStepDiagnostic = null;
            savedDiagnosticMods = null;
            stepOutput.Clear();
        }
        System.Console.WriteLine("Final diagnostics: " + (chinese ? "zh" : "en") + " quest exception, save error, repeated zone error and missing mod titles.");
    }

    private static void VerifyNativeBaetylRewards(bool chinese, string stock, string catalog, string directory)
    {
        const string root = "sparkingbaetyls";
        const string filename = "SparkingBaetyls.xml";
        string stockPath = Path.Combine(stock, filename);
        string overlayPath = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase." + filename);
        var cache = AccessTools.Method(typeof(DataManager), "CacheFile");
        var roots = (Dictionary<string, List<DataFile>>)AccessTools.Field(typeof(DataManager), "XMLFilesByRoot").GetValue(null);
        bool hadRoot = roots.Remove(root, out var prior);
        var rewards = RandomAltarBaetylRewardManager.ByName;
        var handlers = (Dictionary<string, Action<XmlDataHelper>>)AccessTools.Field(typeof(RandomAltarBaetylRewardManager), "_outerNodes").GetValue(null);
        var gameplayFields = typeof(RandomAltarBaetylReward).GetFields().Where(field => field.Name != nameof(RandomAltarBaetylReward.Description))
            .OrderBy(field => field.Name, StringComparer.Ordinal).ToArray();
        var mod = Blank<ModInfo>();
        mod.ID = "hallelujahjeff_qud_zh_harmony_preview";
        mod.Manifest = new ModManifest();
        try
        {
            cache.Invoke(null, new object[] { stockPath, null });
            cache.Invoke(null, new object[] { overlayPath, mod });
            var indexed = DataManager.GetXMLFilesWithRoot(root);
            indexed.Sort();
            Check(indexed.Count == (chinese ? 2 : 1) && indexed[0].Path == stockPath && (!chinese || indexed[1].Path == overlayPath),
                "The original Baetyl file index selected the wrong language or order.");
            RandomAltarBaetylRewardManager.ByName = new Dictionary<string, RandomAltarBaetylReward>();
            void Read(DataFile file)
            {
                using var xml = DataManager.GetXMLStream(file);
                xml.HandleNodes(handlers);
            }
            Read(indexed[0]);
            var original = RandomAltarBaetylRewardManager.ByName.ToDictionary(row => row.Key,
                row => gameplayFields.Select(field => field.GetValue(row.Value)).ToArray());
            if (chinese)
                Read(indexed[1]);
            var loaded = RandomAltarBaetylRewardManager.ByName;
            Check(original.Keys.ToHashSet().SetEquals(loaded.Keys) && original.All(row =>
                row.Value.SequenceEqual(gameplayFields.Select(field => field.GetValue(loaded[row.Key])))),
                "The Chinese Baetyl descriptions changed the actual generated reward rules.");
            var configured = XElement.Load(chinese ? overlayPath : stockPath).Descendants("reward")
                .ToDictionary(node => (string)node.Attribute("Name"), node => (string)node.Attribute("Description"));
            var relevant = new[] { "MeleeWeapon", "Armor", "MissileWeapon", "Artifact", "SkillPoints", "Reputation" };
            var descriptions = relevant.ToDictionary(id => id, id => configured[id]);
            var popups = new Dictionary<string, string>();
            VerifyBaetylOffering(chinese, descriptions, popups);
            using var rows = new StreamWriter(Path.Combine(directory, "harmony-baetyl-rewards-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (var row in loaded)
            {
                rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { id = row.Key, description = row.Value.Description,
                    gameplay = gameplayFields.ToDictionary(field => field.Name, field => field.GetValue(row.Value)),
                    popup = popups.GetValueOrDefault(row.Key) }));
            }
        }
        finally
        {
            RandomAltarBaetylRewardManager.ByName = rewards;
            roots.Remove(root);
            if (hadRoot)
                roots.Add(root, prior);
        }
        Console.WriteLine("Native Baetyl rewards: original language index and merge preserve all reward fields, and six configured descriptions reach the actual demand popup.");
    }

    private static void VerifyBaetylOffering(bool chinese, IReadOnlyDictionary<string, string> rewards = null,
        IDictionary<string, string> descriptions = null)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.offering.fixture");
        void Prefix(MethodBase target, string name)
            => fixture.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), name)));
        const string id = "FixtureOfferingToken";
        GameObject Token(int count)
        {
            var item = CookbookObject(id, chinese ? "{{Y|石筹}}" : "{{Y|token}}");
            item.Physics = new Physics { ParentObject = item };
            item.Stacker = new Stacker { ParentObject = item, _StackCount = count };
            return item;
        }
        try
        {
            Prefix(AccessTools.Method(typeof(Popup), nameof(Popup.Show)), nameof(CaptureConfiguredPopup));
            Prefix(AccessTools.Method(typeof(Popup), nameof(Popup.ShowYesNo)), nameof(CaptureImportantPrompt));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.GetInventoryAndEquipment), Type.EmptyTypes), nameof(OfferingInventory));
            Prefix(AccessTools.Method(typeof(RandomAltarBaetyl), nameof(RandomAltarBaetyl.UpdateJournalNote)), nameof(OfferingJournal));
            var zone = new Zone(5, 5);
            var owner = CookbookObject("FixtureOfferingBaetyl", chinese ? "{{C|拜提尔}}" : "{{C|baetyl}}");
            owner.Physics = new Physics { ParentObject = owner, _CurrentCell = zone.GetCell(2, 2) };
            var cell = zone.GetCell(3, 2);
            var altar = new RandomAltarBaetyl { ParentObject = owner, DemandBlueprint = id, DemandObject = Token(1),
                RewardType = "AttributePoints", DemandCount = 3 };
            importantAnswer = DialogResult.No;
            offeringJournalUpdates = 0;
            if (rewards != null)
            {
                offeringInventory = new List<GameObject>();
                foreach (var row in rewards)
                {
                    altar.RewardType = row.Key;
                    lastPopup = importantPrompt = null;
                    int before = offeringJournalUpdates;
                    string description = altar.GetRewardDescription();
                    altar.BaetylWantsSacrifice();
                    Check(description == row.Value && lastPopup != null && importantPrompt == null && lastPopup.Contains(description)
                        && lastPopup.Contains(chinese ? "3 件石筹" : "THREE TOKENS")
                        && lastPopup.EndsWith(chinese ? StatusMark : ".", StringComparison.Ordinal)
                        && offeringJournalUpdates == before + 1 && !altar.Fulfilled,
                        "The original Baetyl popup did not use the native configured reward: " + row.Key + " / " + lastPopup);
                    descriptions.Add(row.Key, lastPopup);
                }
                return;
            }
            foreach (var (nearby, inventory) in new[] { (0, 0), (3, 0), (4, 0), (0, 3), (0, 4), (1, 2), (1, 3) })
            {
                var ground = nearby == 0 ? null : Token(nearby);
                var carried = inventory == 0 ? null : Token(inventory);
                cell.Objects.Clear();
                if (ground != null)
                {
                    ground.Physics._CurrentCell = cell;
                    cell.Objects.Add(ground);
                }
                if (carried != null)
                    carried.Physics._InInventory = The.Player;
                offeringInventory = carried == null ? new List<GameObject>() : new List<GameObject> { carried };
                importantPrompt = lastPopup = null;
                int before = offeringJournalUpdates;
                altar.BaetylWantsSacrifice();
                bool enough = nearby + inventory >= 3;
                string shown = enough ? importantPrompt : lastPopup;
                Check(shown != null && (enough ? lastPopup == null : importantPrompt == null) && !altar.Fulfilled
                    && (ground?.Count ?? 0) == nearby && (carried?.Count ?? 0) == inventory && offeringJournalUpdates == before + 1,
                    "The baetyl changed its decision channel, original inventory or journal update: " + shown);
                if (chinese)
                {
                    Check(shown.Contains("3 件石筹") && shown.Contains("额外的属性点")
                        && shown.EndsWith(StatusMark, StringComparison.Ordinal)
                        && shown.IndexOf(StatusMark, StringComparison.Ordinal) == shown.Length - StatusMark.Length,
                        "The baetyl demand lost its item, count, reward or final marker: " + shown);
                    if (enough)
                        Check(shown.Contains("{{Y|石筹}}") && shown.Contains("献给") && shown.Contains("拜提尔")
                            && shown.Contains("附近的") == (nearby > 0) && shown.Contains("身上的") == (inventory > 0)
                            && shown.Contains("中取出3件") == (nearby + inventory > 3),
                            "The baetyl offer lost its location, count, item color or recipient: " + shown);
                }
                else
                {
                    Check(shown.StartsWith("PETTY MORTAL! BRING ME THREE TOKENS, AND I SHALL REWARD YOU WITH ENHANCED PROWESS.")
                        && shown.Contains("\n\nOffer ") == enough && !shown.Contains(StatusMark)
                        && (!enough || shown.Contains(" nearby") == (nearby > 0)
                            && shown.Contains("{{Y|token}}") && shown.Contains("3 out of ") == (nearby + inventory > 3)),
                        "The English baetyl prompt changed: " + shown);
                }
            }
            altar.Fulfilled = true;
            lastPopup = null;
            int beforeSated = offeringJournalUpdates;
            altar.BaetylWantsSacrifice();
            Check(lastPopup != null && offeringJournalUpdates == beforeSated
                && (chinese ? lastPopup.Contains(StatusMark) : lastPopup == "I AM SATED, MORTAL. BEGONE."),
                "The fulfilled baetyl changed its original early popup: " + lastPopup);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            offeringInventory = null;
        }
        System.Console.WriteLine("Baetyl offering: " + (chinese ? "zh" : "en") + " demand-only, six offering prompts, refusal and fulfilled popup.");
    }

    private static Dictionary<string, string> StockFrames(MethodBase method, string prefix)
    {
        var code = PatchProcessor.GetOriginalInstructions(method);
        var frames = new Dictionary<string, string>();
        for (int i = 0; i + 1 < code.Count; i++)
        {
            if (code[i].opcode == OpCodes.Ldstr && code[i].operand is string context
                && context.StartsWith(prefix, StringComparison.Ordinal) && code[i + 1].opcode == OpCodes.Ldstr
                && code[i + 1].operand is string raw)
                frames.Add(context, raw);
        }
        return frames;
    }

    private static bool ReturnGeneratedObjectSample(string Blueprint, ref GameObject __result)
    {
        if (generatedObjectSample?.Blueprint != Blueprint)
            return true;
        __result = generatedObjectSample;
        return false;
    }

    private static bool KeepGeneratedObjectSample(GameObject __instance, ref bool __result)
    {
        if (__instance != generatedObjectSample)
            return true;
        __result = true;
        return false;
    }

    private static bool PickGeneratedObjectSample(string PopulationName, ref PopulationResult __result)
    {
        if (generatedObjectSample == null || !PopulationName.StartsWith("Explosives ", StringComparison.Ordinal))
            return true;
        __result = new PopulationResult(generatedObjectSample.Blueprint);
        return false;
    }

    private static bool ScanGeneratedObjectSample(GameObject obj, ref Scanning.Scan __result)
    {
        if (obj != generatedObjectSample)
            return true;
        __result = Scanning.Scan.Tech;
        return false;
    }

    private static bool CaptureCherubMutation(BaseMutation NewMutation, int Level, ref int __result)
    {
        cherubFixtureMutations.Add((NewMutation.GetType().Name, Level));
        __result = Level;
        return false;
    }

    private static bool ReturnHexacherubFixture(string Blueprint, ref GameObject __result)
    {
        if (hexacherubSample == null || !Blueprint.EndsWith(" Cherub", StringComparison.Ordinal))
            return true;
        __result = hexacherubSample;
        return false;
    }

    private static bool SeedHexacherubFixture(string Seed, ref Random __result)
    {
        if (Seed != "SheshCherubim")
            return true;
        __result = new Random(43);
        return false;
    }

    private static void VerifyCherubAndMechanicalDisplay(bool chinese)
    {
        const string robotHum = "There is a low, persistent hum emanating outward.";
        const string robotTicking = "There is sharp, persistent ticking emanating outward.";
        GameObject Fixture(string blueprint, string name)
        {
            var item = CookbookObject(blueprint, name);
            item.GenderName = "neuter";
            item.Property = new Dictionary<string, string>();
            foreach (string stat in new[] { "Ego", "Willpower", "Intelligence", "Strength", "Speed", "Hitpoints", "Level",
                "ColdResistance", "HeatResistance", "ElectricResistance" })
                item.Statistics[stat] = new Statistic(new StatisticBlueprint { Name = stat, Minimum = -1000, Maximum = 3000 }) {
                    _Value = 10, Owner = item,
                };
            item.AddPart(new Description { ParentObject = item, _Short = chinese ? "身覆毛皮。" : "It has fur." }, DoRegistration: false);
            return item;
        }
        string Name(GameObject item, bool sort = false) => GetDisplayNameEvent.GetFor(item, item.Render.DisplayName,
            ForSort: sort, AsIfKnown: true);
        var builder = new RoboticizedBuilder();
        builder.Initialize();
        Check(builder.NamePrefix == (chinese ? "{{c|机械}}" : "{{c|mechanical}}")
            && builder.DescriptionPostfix == (chinese ? "一阵低沉而持续不断的嗡鸣向外扩散。" : robotHum),
            "The existing robotics configuration no longer reads its original localized defaults.");
        foreach (var (footer, translation, verse) in new[] {
            (robotHum, "低沉的嗡鸣持续向外传出。", false), (robotHum, "低沉的嗡鸣持续向外传出。", true),
            (robotTicking, "不断传出清脆的滴答声。", false), ("A custom motor note.", "A custom motor note.", true),
        })
        {
            var item = Fixture("Fixture Mechanical Creature", chinese ? "毛兽" : "animal");
            if (verse)
                item.GetBlueprint().Tags["VerseDescription"] = "";
            item.AddPart(new DarkVision { ParentObject = item }, DoRegistration: false);
            item.AddPart(new Stomach { ParentObject = item }, DoRegistration: false);
            var description = item.GetPart<Description>();
            string body = description._Short;
            RoboticizedBuilder.Roboticize(item, "{{c|mechanical}}", footer);
            string separator = verse ? "\n\n" : " ";
            string stored = body + separator + footer;
            string actual = description.GetShortDescription(AsIfKnown: true);
            Check(item.HasPart<Robot>() && !item.HasPart<Stomach>() && item.GetStat("ElectricResistance").BaseValue == -50
                && item.GetStat("HeatResistance").BaseValue == 25 && item.GetStringProperty("BleedLiquid") == "oil-1000"
                && description._Short == stored && actual.Contains(chinese && footer != translation ? body + separator + translation + StatusMark : stored)
                && Name(item).Contains(chinese ? "{{c|机械}}" : "{{c|mechanical}}")
                && Name(item, sort: true).Contains("mechanical"),
                "The original mechanical conversion lost its gameplay, adjective, body or footer: " + Name(item) + " / " + actual);
        }

        var named = Fixture("Fixture Adjective", chinese ? "器物" : "object");
        var adjectives = named.AddPart(new DisplayNameAdjectives { ParentObject = named }, DoRegistration: false);
        adjectives.AddAdjective("burrowing", -10);
        adjectives.AddAdjective("fixture-owned", 5);
        var size = named.AddPart(new SizeAdjective { ParentObject = named, Adjective = "gigantic", DescriptionPriority = 21, OrderAdjust = -20 },
            DoRegistration: false);
        string display = Name(named);
        Check(display.Contains(chinese ? "穴居" : "burrowing") && display.Contains(chinese ? "巨型" : "gigantic")
            && display.Contains("fixture-owned") && Name(named, sort: true).Contains("burrowing") && Name(named, sort: true).Contains("gigantic")
            && adjectives.AdjectiveDict["burrowing"] == -10 && size.Adjective == "gigantic" && size.DescriptionPriority == 21,
            "Stored or size adjectives changed their original identity, order or name display: " + display);

        var harmony = new Harmony("hallelujahjeff.qud.zh.cherub.fixture");
        void Prefix(MethodBase original, string name)
            => harmony.Patch(original, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), name)));
        GameObject Cherub(string blueprint, string raw, bool nativeChinese)
        {
            var item = Fixture(blueprint, raw);
            item.Brain = new Brain { ParentObject = item, Wanders = true, WandersRandomly = true };
            item.GetBlueprint().xTags = new Dictionary<string, Dictionary<string, string>> {
                ["TextFragments"] = new Dictionary<string, string> {
                    ["Skin"] = nativeChinese ? "毛皮" : "fur",
                    ["PoeticFeatures"] = nativeChinese ? "宽阔的肩膀,温和的面容,沉思的双眼" : "vast shoulders,gentle countenance,musing eyes",
                }
            };
            return item;
        }
        try
        {
            Prefix(AccessTools.DeclaredMethod(typeof(Mutations), nameof(Mutations.AddMutation),
                new[] { typeof(BaseMutation), typeof(int), typeof(bool) }), nameof(CaptureCherubMutation));
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Create), new[] { typeof(string) }), nameof(ReturnHexacherubFixture));
            Prefix(AccessTools.DeclaredMethod(typeof(Stat), nameof(Stat.GetSeededRandomGenerator), new[] { typeof(string) }), nameof(SeedHexacherubFixture));
            foreach (bool mechanical in new[] { false, true })
            {
                string nativeName = mechanical ? "机械猿猴小天使" : "猿猴小天使";
                var item = Cherub(mechanical ? "Mechanical Apes Cherub" : "Apes Cherub", chinese ? nativeName : "ape cherub", chinese);
                string[] traits = item.GetxTag("TextFragments", "PoeticFeatures").Split(',');
                string features = mechanical ? Grammar.InitCap(Grammar.MakeAndList(traits.ToList())) : "the " + string.Join(", the ", traits);
                string template = mechanical ? CherubimSpawner.BaseMechanicalDescription : CherubimSpawner.BaseDescription;
                CherubimSpawner.ReplaceDescription(item, template, features);
                var description = item.GetPart<Description>();
                string raw = description._Short;
                string seen = description.GetShortDescription(AsIfKnown: true);
                Check(raw.Contains(features) && raw.Contains(chinese ? nativeName : "ape")
                    && seen.StartsWith(chinese ? mechanical ? "表盘" : "镓质" : mechanical ? "Dials" : "Gallium", StringComparison.Ordinal)
                    && (chinese ? seen.Contains("猿猴") && seen.Contains("沉思的双眼") && seen.Contains(StatusMark) && !seen.Contains("=pronouns.")
                        : seen.Contains("the") && !seen.Contains(StatusMark)),
                    "The actual cherub generator lost feature or pronoun substitutions: " + seen + " / " + raw);
                description._Short = "Custom cherub description.";
                Check(description.GetShortDescription(AsIfKnown: true) == "Custom cherub description.", "An authored cherub description was replaced.");
                if (mechanical)
                {
                    string rawElement = "mechanical salt " + (chinese ? nativeName : "ape cherub");
                    item.Render.DisplayName = rawElement;
                    Check(Name(item) == (chinese ? "机械盐晶猿猴智天使" + StatusMark : rawElement) && Name(item, sort: true) == rawElement,
                        "The originally assembled mechanical caste name did not retain its type or order.");
                }
            }

            foreach (var (element, prefix, label, color) in new[] {
                ("glass", "glass", "玻璃", "&K"), ("jewels", "jeweled", "镶宝石的", "&M"), ("stars", "star", "星辰", "&Y"),
                ("time", "time", "时光", "&b"), ("salt", "salt", "盐晶", "&y"), ("ice", "ice", "寒冰", "&C"),
                ("scholarship", "learned", "博学的", "&B"), ("might", "mighty", "强悍的", "&r"),
                ("chance", "chaotic", "混沌", "&m"), ("circuitry", "electric", "电能", "&W"), ("travel", "quickened", "迅捷的", "&g"),
            })
            {
                string nativeBase = chinese ? "猿猴小天使" : "ape cherub";
                var item = Cherub("Apes Cherub", nativeBase, nativeChinese: chinese);
                cherubFixtureMutations.Clear();
                CherubimSpawner.BestowElement(item, element);
                var rules = item.GetPart<RulesDescription>();
                var look = new GetShortDescriptionEvent();
                rules.HandleEvent(look);
                string raw = prefix + " " + nativeBase;
                string shown = Name(item);
                string prose = look.Postfix.ToString();
                Check(item.Render.DisplayName == raw && item.Render.ColorString == color
                    && Name(item, sort: true).StartsWith(raw, StringComparison.Ordinal)
                    && shown.StartsWith(chinese ? label + "猿猴智天使" + StatusMark : raw, StringComparison.Ordinal)
                    && (element != "scholarship" || shown.Contains(chinese ? "无电池" : "no cell"))
                    && rules.Text.Contains("caste of " + prefix + " cherubim")
                    && (chinese ? prose.Contains("智天使") && prose.Contains("•") && prose.Contains(StatusMark) && !prose.Contains("caste")
                        : prose.Contains(rules.Text) && !prose.Contains(StatusMark))
                    && cherubFixtureMutations.All(entry => entry.Level == 10),
                    "Element generation lost a stock rule, display, color or mutation level: " + shown + " / " + prose);
                item.SetIntProperty("Renamed", 1);
                Check(Name(item).StartsWith(raw, StringComparison.Ordinal), "An authored cherub name was overridden.");
            }

            hexacherubSample = Cherub("Apes Cherub", chinese ? "猿猴小天使" : "ape cherub", nativeChinese: chinese);
            var ambient = new BeforeObjectCreatedEvent();
            new HexacherubimSpawner().HandleEvent(ambient);
            string hexRaw = chinese ? "猿猴小天使" : "ape hexacherub";
            Check(ambient.ReplacementObject == hexacherubSample && hexacherubSample.GetStat("Level").BaseValue == 50
                && hexacherubSample.Statistics["Hitpoints"].BaseValue >= 2000 && hexacherubSample.GetIntProperty("CherubimLock") == 1
                && hexacherubSample.Brain.Allegiance["Cherubim"] == 100 && !hexacherubSample.Brain.Wanders
                && hexacherubSample.Render.DisplayName == hexRaw
                && Name(hexacherubSample, sort: true).StartsWith(hexRaw, StringComparison.Ordinal)
                && Name(hexacherubSample).StartsWith(chinese ? "猿猴六相智天使" + StatusMark : hexRaw, StringComparison.Ordinal)
                && hexacherubSample.GetPartsDescendedFrom<RulesDescription>().Count == 6,
                "Sixfold cherub generation changed its name, six rules, faction or UI projection: " + Name(hexacherubSample));
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
            hexacherubSample = null;
            cherubFixtureMutations.Clear();
        }
        VerifyGolemRuleInspection(chinese, Fixture("archived golem fixture", "fixture"));
        System.Console.WriteLine("Cherub and mechanical displays: eleven castes, sixfold generation, two description generators, robotics, and ordered adjectives.");
    }

    private static void VerifyGolemRuleInspection(bool chinese, GameObject owner)
    {
        var samples = new[]
        {
            ("QudL10n.QuestJournal.GolemRules", "+50 to all resists"),
            ("QudL10n.TMP-G300-007-CLONING-AGGREGATE", "Two golems, each with one-third HP"),
            ("QudL10n.TMP-F300-160-WINE", "Immune to confusion"),
            ("QudL10n.TMP-F300-160-SLUDGE", "Melee attacks cause 2-4 equipped enemy items to rust, starting with held items"),
            ("QudL10n.TMP-G300-023-POISON", "Immune to poison"),
            ("QudL10n.TMP-G300-023-TOUGHNESS", "Melee attacks drain 1 Toughness"),
            ("QudL10n.LOC-008160", "Melee attacks cause enemies to get stuck"),
            ("Golem Incantation Unit Body Parts", "3 random body parts"),
            ("Golem Incantation Unit Resist", "+75 to all resists"),
            ("Golem Incantation Unit Motivating Aura", "+5 quickness, +20% HP, and +3 to all attributes for nearby followers"),
            ("Golem Incantation Unit Sultan", "Share effects of worn sultan mask"),
        };
        const string authored = "{{C|An authored rule.}}";
        string raw = string.Join("\r\n", samples.Select(sample => sample.Item2).Append(authored));
        var rules = new RulesDescription(raw) { ParentObject = owner };
        foreach (bool golem in new[] { false, true })
        {
            if (golem)
                owner.GetBlueprint().Tags["Golem"] = "";
            string[] expected = samples.Select(sample => chinese && golem
                ? XRL.Language.Strings._S(sample.Item1, sample.Item2) : sample.Item2).ToArray();
            var display = new GetShortDescriptionEvent();
            rules.HandleEvent(display);
            Check(rules.Text == raw
                && display.Postfix.ToString() == "\n{{rules|" + string.Join("\r\n", expected.Append(authored)) + "}}"
                && (!chinese || !golem || !samples.Select(sample => sample.Item2).Intersect(expected).Any()),
                "The original golem inspection lost a rule, carriage return, author line or unchanged storage: " + display.Postfix);
        }
        Console.WriteLine("Golem rule inspection: eleven archived lines, original rule wrapper, authored line, and English parity.");
    }

    private static void VerifyGeneratedObjectDisplays(bool chinese, GameObject player, string stock, string workshop)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.generated.objects.fixture");
        void Prefix(MethodBase target, string name)
            => fixture.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), name)));
        var factory = AccessTools.Field(typeof(GameObjectFactory), "_Factory");
        object oldFactory = factory.GetValue(null);
        var oldPhysics = player.Physics;
        bool addedGlyph = TextConstants.Glyphs.TryAdd("UpDown", new TextConstants.GlyphData { Name = "UpDown", Glyph = "↕", Color = "y" });
        string Shown(GameObject item, bool sort = false) => GetDisplayNameEvent.GetFor(item, item.Render.DisplayName,
            ForSort: sort, AsIfKnown: true, NoConfusion: true);
        try
        {
            factory.SetValue(null, new GameObjectFactory());
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.CreateSample), new[] { typeof(string) }), nameof(ReturnGeneratedObjectSample));
            Prefix(AccessTools.Method(typeof(GameObjectFactory), nameof(GameObjectFactory.CreateSampleObject),
                new[] { typeof(string), typeof(Action<GameObject>) }), nameof(ReturnGeneratedObjectSample));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.Destroy)), nameof(KeepGeneratedObjectSample));
            Prefix(AccessTools.Method(typeof(PopulationManager), nameof(PopulationManager.RollOneFrom)), nameof(PickGeneratedObjectSample));
            Prefix(AccessTools.Method(typeof(Scanning), nameof(Scanning.GetScanTypeFor)), nameof(ScanGeneratedObjectSample));
            foreach (var (mark, rank) in new[] { (1, "I"), (2, "II"), (3, "III") })
            {
                foreach (bool bomber in new[] { false, true })
                {
                    generatedObjectSample = CookbookObject("ColdGrenade" + mark, "{{C|freeze}} grenade mk " + rank);
                    generatedObjectSample.GetBlueprint().Tags["Mark"] = mark.ToString();
                    generatedObjectSample.AddPart(new Tinkering_Layable { ParentObject = generatedObjectSample }, DoRegistration: false);
                    var obj = CookbookObject("Miner Mk " + rank, "unconfigured");
                    obj.Abilities = new ActivatedAbilities { ParentObject = obj, Silent = true };
                    var miner = new Miner { ParentObject = obj, Mark = mark, MineTimer = bomber ? "5" : "-1" };
                    obj.AddPart(miner, DoRegistration: false);
                    miner.SetupMinerConfiguration();
                    string raw = "{{C|freeze}} " + (bomber ? "bomber" : "miner") + " mk " + rank;
                    string expected = rank + " 型" + (bomber ? "投弹机" : "布雷机") + "（{{C|冷冻}}）" + StatusMark;
                    var ability = obj.GetActivatedAbility(miner.ActivatedAbilityID);
                    string originalAbility = "Lay Mine [{{C|freeze}} mk " + rank + "]";
                    Check(obj.Render.DisplayName == raw && Shown(obj) == (chinese ? expected : raw) && Shown(obj, sort: true) == raw
                        && miner.MineType == generatedObjectSample.Blueprint && miner.MineName == "{{C|freeze}} "
                        && ability.DisplayName == originalAbility && ability.Command == "CommandPlaceMine"
                        && AbilityStatusText.AbilityName(ability) == (chinese ? "布设地雷［" + rank + " 型{{C|冷冻}}］" + StatusMark : originalAbility),
                        "The original miner lost its payload, rank, ability, colors or saved/sort name: "
                        + Shown(obj) + " / sort " + Shown(obj, sort: true) + " / ability " + AbilityStatusText.AbilityName(ability));
                    obj.Render.DisplayName = "custom miner name";
                    Check(Shown(obj) == "custom miner name", "A custom miner name was overwritten.");
                }
            }

            const string horse = "Horse hair carpets his beautiful brawn like white rain on the Pale Sea, and then it's battered by streamers of magenta mane. That and his tail are pennants of a Lost and Never kingdom. Ofer the head a dream is promised: bone races itself to a nothing-point and is sheathed by Time's breath in the keratin of glitter.";
            var creature = CookbookObject("Unimax", "unimax");
            creature.Render.Tile = "fixture-unimax";
            creature.Render.RenderString = "U";
            var body = new Description { ParentObject = creature, _Short = horse };
            creature.AddPart(body, DoRegistration: false);
            foreach (var (material, type, shape, prose) in new[] {
                ("stone", (string)null, "石雕", ""),
                ("marble", (string)null, "大理石雕像", "独马身披白色的鬃毛。"),
                ("wood", "carving", "木雕", horse),
                ("fixture resin", "cast", (string)null, "A custom subject detail."),
            })
            {
                body._Short = prose;
                var item = CookbookObject("Fixture Statue", "unconfigured");
                var statue = new RandomStatue { ParentObject = item, Material = material, StatueType = type };
                var description = new Description { ParentObject = item };
                item.AddPart(statue, DoRegistration: false);
                item.AddPart(description, DoRegistration: false);
                statue.SetCreature(creature);
                string raw = item.Render.DisplayName;
                string saved = description._Short;
                string shown = Shown(item);
                string text = description.GetShortDescription(AsIfKnown: true);
                bool localized = chinese && shape != null;
                string heading = "这件" + shape + "细致地刻画了独马";
                Check(statue.BaseBlueprint == creature.Blueprint && item.Render.Tile == creature.Render.Tile
                    && item.Render.RenderString == creature.Render.RenderString && Shown(item, sort: true) == raw
                    && shown == (localized ? "独马的" + shape + StatusMark : raw) && description._Short == saved
                    && (localized ? text.StartsWith(heading, StringComparison.Ordinal) && text.TrimEnd().EndsWith(StatusMark, StringComparison.Ordinal)
                        && (prose.Length == 0 ? !text.Contains("\n\n") : text.Contains(prose == horse ? "白雨般的马鬃" : prose))
                        && !text.Contains(" his ") && !text.Contains("=detail=") : text.Contains(saved.TrimEnd())),
                    "A generated statue lost its name, shape, source prose, stored data or tiles: " + shown + " / " + text);
                item.SetIntProperty("Renamed", 1);
                Check(Shown(item) == raw, "The statue projection overrode a marked custom name.");
            }

            var zone = new Zone(8, 8);
            player.Physics = new Physics { ParentObject = player, _CurrentCell = zone.GetCell(4, 4) };
            var crack = CookbookObject("PondDown", chinese ? "小裂隙" : "small crack");
            crack.Physics = new Physics { ParentObject = crack, _CurrentCell = zone.GetCell(5, 4) };
            var hidden = new HiddenRender { ParentObject = crack, DisplayName = "stone crack", RenderString = ">", ColorString = "&Y",
                Tile = "terrain/sw_crack.bmp", RenderLayer = 3, Visible = true };
            crack.AddPart(hidden, DoRegistration: false);
            Check(Shown(crack) == crack.Render.DisplayName, "The hidden crack exposed its revealed name too early.");
            hidden.Reveal();
            hidden.RenderString = "unused second reveal";
            hidden.Reveal();
            string revealMessage = Strings._T("HiddenRender RevealedSomewhere",
                "=subject.A.name= =subject.verb:are= revealed =subject.to.the.direction=!").SetSubject(crack).ToString();
            Check(hidden.Found && crack.Render.DisplayName == "stone crack" && crack.Render.RenderString == ">"
                && crack.Render.ColorString == "&Y" && crack.Render.Visible && Shown(crack, sort: true) == "stone crack"
                && Shown(crack) == (chinese ? "岩石裂隙" + StatusMark : "stone crack")
                && revealMessage.Contains(chinese ? "岩石裂隙" : "stone crack"),
                "The initial or repeat reveal changed its flags or name: " + Shown(crack) + " / " + revealMessage);

            VerifyNativeFigurines(chinese, stock, workshop);
        }
        finally
        {
            factory.SetValue(null, oldFactory);
            generatedObjectSample = null;
            player.Physics = oldPhysics;
            stepOutput.Clear();
            fixture.UnpatchAll(fixture.Id);
            if (addedGlyph)
                TextConstants.Glyphs.Remove("UpDown");
        }
        System.Console.WriteLine("Generated objects: six stock miner variants, four statue forms, one terrain reveal and eleven native figurines.");
    }

    private static void VerifyNativeFigurines(bool chinese, string stock, string workshop)
    {
        XElement Load(string path)
        {
            using var reader = XmlReader.Create(path, new XmlReaderSettings { CheckCharacters = false });
            return XElement.Load(reader);
        }
        var original = Load(Path.Combine(stock, "ObjectBlueprints", "Items.xml"));
        var localized = chinese ? Load(Directory.GetFiles(workshop, "Items.xml", SearchOption.AllDirectories).Single()) : original;
        XElement Part(XElement item, string name) => item.Elements("part").Single(part => (string)part.Attribute("Name") == name);
        XElement Definition(XElement source, string name) => source.Elements("object").Single(item => (string)item.Attribute("Name") == name);
        string description = (string)Part(Definition(localized, "Random Figurine"), "Description").Attribute("Short");
        var rows = original.Elements("object").Where(item => item.Elements("part").Any(part => (string)part.Attribute("Name") == "RandomFigurine"));
        foreach (var row in rows)
        {
            string id = (string)row.Attribute("Name");
            string material = (string)Part(row, "RandomFigurine").Attribute("Material");
            string template = (string)Part(Definition(localized, id), "Render").Attribute("DisplayName");
            var item = CookbookObject(id, template);
            item.GenderName = "neuter";
            var look = new Description { ParentObject = item, _Short = description };
            item.AddPart(look, DoRegistration: false);
            generatedObjectSample = CookbookObject("Rhinox", chinese ? "犀牛" : "rhinox");
            generatedObjectSample.GenderName = "neuter";
            generatedObjectSample.AddPart(new Description { ParentObject = generatedObjectSample,
                _Short = chinese ? "它有三个头。" : "It has three heads." }, DoRegistration: false);
            generatedObjectSample.Brain = new Brain { ParentObject = generatedObjectSample };
            generatedObjectSample.Brain.Allegiance["Beasts"] = 100;
            var figurine = new RandomFigurine { ParentObject = item, Creature = "Rhinox", Material = material };
            var reputation = new AddsRep { ParentObject = item, Faction = "", Value = figurine.GetFigurineRepValue(material) };
            item.AddPart(reputation, DoRegistration: false);
            figurine.HandleEvent(new ObjectCreatedEvent());
            string name = item.Render.DisplayName;
            Check(figurine.Creature == "Rhinox" && figurine.Material == material && reputation.Faction == "Beasts"
                && reputation.Value == figurine.GetFigurineRepValue(material) && name.Contains("{{") && !name.Contains("=creature")
                && name.Contains(chinese ? "犀牛" : "rhinox") && name.EndsWith(chinese ? "小像" : " figurine", StringComparison.Ordinal)
                && look._Short.Contains(chinese ? "它有三个头。" : "It has three heads.")
                && !look._Short.Contains("=material") && !look._Short.Contains("=creature"),
                "A native figurine lost its material color, creature or original description: " + name + " / " + look._Short);
        }
    }

    private static void VerifyStrideMasonDisplay(bool chinese)
    {
        const string original = "Rock is eroded to sand, sand is blown into lakes, lakes are buried in mud, and mud crushes sand to rock. Earth is rearranged.";
        const string translated = "岩石被侵蚀成沙，沙被吹聚成湖，湖被埋在泥下，泥又把沙压回岩石。大地就这样被重新排布。";
        GameObject Wall(string id, string raw, string text)
        {
            var item = CookbookObject(id, raw);
            item.GenderName = "neuter";
            item.GetBlueprint().Tags["Wall"] = "";
            item.Physics = new Physics { ParentObject = item, IsReal = true };
            item.AddPart(new Description { ParentObject = item, _Short = text }, DoRegistration: false);
            return item;
        }
        var fixture = new Harmony("hallelujahjeff.qud.zh.stride.fixture");
        var part = new StrideMason { ParentObject = CookbookObject("Stride fixture", chinese ? "步匠" : "step sower"),
            Source = "Look", Imitate = true, Blueprint = "PlantWall", DynamicCharge = false, BlueprintChargeUse = 8 };
        part.ParentObject.GenderName = "neuter";
        var source = Wall("Sandstone", "sandstone", original);
        source.Render.Tile = "wall.bmp";
        source.Render.RenderString = "#";
        source.Render.ColorString = "&y";
        source.Render.TileColor = "&W";
        source.Render.DetailColor = "R";
        Event Look(GameObject wall) => Event.New("LookedAt", "Object", wall);
        try
        {
            fixture.Patch(AccessTools.DeclaredMethod(typeof(IActivePart), nameof(IActivePart.GetActivePartStatus)),
                prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(PoweredFixtureStatus))));
            poweredFixture = part;
            poweredStatus = ActivePartStatus.Unpowered;
            part.FireEvent(Look(source));
            Check(part.Blueprint == "PlantWall" && part.Renderable == null && part.BlueprintChargeUse == 8,
                "An unpowered step sower copied its target.");
            poweredStatus = ActivePartStatus.Operational;
            part.FireEvent(Look(part.ParentObject));
            Check(part.Blueprint == "PlantWall" && part.DisplayName == null, "A non-wall entered the original snapshot path.");
            part.FireEvent(Look(source));
            Check(part.Blueprint == "Sandstone" && part.DisplayName == "sandstone"
                && part.Description == original && part.BlueprintChargeUse == -1,
                "The original inspected wall snapshot or charge reset changed.");

            var product = Wall("Sandstone", "fallback name", "Fallback description.");
            product.GetBlueprint().Tags["Immutable"] = "";
            part.ApplyRenderable(product);
            var description = product.GetPart<Description>();
            string actual = GetDisplayNameEvent.GetFor(product, product.Render.DisplayName, AsIfKnown: true);
            string seen = description.GetShortDescription(AsIfKnown: true);
            string sorted = GetDisplayNameEvent.GetFor(product, "sandstone", ForSort: true);
            Check(product.Render.DisplayName == "sandstone" && description._Short == original
                && product.Render.Tile == "wall.bmp" && product.Render.RenderString == "#" && product.Render.ColorString == "&y"
                && product.Render.TileColor == "&W" && product.Render.DetailColor == "R" && product.GetIntProperty("ForceMutableSave") == 1
                && sorted == "sandstone"
                && actual == (chinese ? "砂岩" + StatusMark : "sandstone")
                && seen.StartsWith((chinese ? translated + StatusMark : original) + "\n", StringComparison.Ordinal)
                && seen.Contains(chinese ? "重量" : "Weight"),
                "The copied wall lost raw fields, visuals, localized name or description: " + actual + " / " + seen
                + " / " + sorted + " / " + product.Render.Tile + " / " + product.Render.RenderString
                + " / " + product.Render.ColorString + " / " + product.Render.TileColor + " / " + product.Render.DetailColor
                + " / mutable " + product.GetIntProperty("ForceMutableSave") + " / stored short " + (description._Short == original));
            string extrusion = Strings._T("StrideMason (Step Sowers) Extrude", "=subject.Does:extrude= =object.a.name=!")
                .SetSubject(part.ParentObject).SetObject(product).ToString();
            Check(chinese ? extrusion == "步匠挤出了砂岩！" + StatusMark : extrusion.Contains("extrud") && extrusion.Contains("sandstone")
                && !extrusion.Contains(StatusMark), "The original extrusion template lost its wall name: " + extrusion);

            var custom = Wall("Sandstone", "authored rampart", "A custom description.");
            custom.Render.Tile = "custom.bmp";
            part.FireEvent(Look(custom));
            part.ApplyRenderable(product);
            Check(product.Render.Tile == "custom.bmp" && GetDisplayNameEvent.GetFor(product, product.Render.DisplayName) == "authored rampart"
                && description.GetShortDescription(AsIfKnown: true).StartsWith("A custom description.\n", StringComparison.Ordinal),
                "A custom wall snapshot was overwritten.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            poweredFixture = null;
        }
        System.Console.WriteLine("Step sower: native acquisition and copied wall fields, name, description, original look template and custom fallback.");
    }

    private static bool NameFixtureHasImplant(GameObject __instance, ref bool __result)
    {
        if (__instance != adjectiveImplantActor)
            return true;
        __result = adjectiveHasImplant;
        return false;
    }

    private static void VerifyEquipmentNameSuffixes(bool chinese)
    {
        var item = CookbookObject("Adjective source fixture", chinese ? "饰品" : "ornament");
        item.GenderName = "neuter";
        var fixture = new Harmony("hallelujahjeff.qud.zh.equipment.adjective.fixture");
        GetDisplayNameEvent Render(IPart part, bool sort = false)
        {
            var display = new GetDisplayNameEvent { Object = item, Visible = true, ForSort = sort, AsIfKnown = true };
            display.DB.Reset();
            part.HandleEvent(display);
            return display;
        }
        try
        {
            fixture.Patch(AccessTools.Method(typeof(GameObject), nameof(GameObject.AnyInstalledCybernetics), Type.EmptyTypes),
                prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(NameFixtureHasImplant))));
            adjectiveImplantActor = item;
            const string rawImplant = "{{implanted|implanted}}";
            const string zhImplant = "{{implanted|已植入}}";
            var implants = new CyberneticsHasRandomImplants { ParentObject = item };
            Check(implants.Adjective == (chinese ? zhImplant : rawImplant), "The existing default implant string was not loaded.");
            implants.AdjectiveOrder = 76;
            foreach (bool installed in new[] { false, true })
            {
                adjectiveHasImplant = installed;
                foreach (string key in new[] { rawImplant, "Custom implant label" })
                {
                    implants.Adjective = key;
                    string expected = chinese && key == rawImplant ? zhImplant : key;
                    var shown = Render(implants);
                    var sorted = Render(implants, sort: true);
                    Check(installed ? shown.DB[expected] == -424 && sorted.DB[key] == -424 && implants.Adjective == key
                        : shown.DB.Count == 0 && sorted.DB.Count == 0, "The implant display changed the original gate, value or order.");
                }
            }
            const string pattern = "{{r-b-W-y sequence|";
            var jewel = new ModJewelEncrusted { ParentObject = item, bNamed = true };
            foreach (string adjective in new[] { "jewel-encrusted", "Authored sparkle" })
            {
                string key = pattern + adjective + "}}";
                jewel.adjColored = key;
                string expected = chinese && adjective == "jewel-encrusted" ? pattern + "镶宝石的}}" : key;
                Check(Render(jewel).DB[expected] == -520 && Render(jewel, sort: true).DB[key] == -520 && jewel.adjColored == key,
                    "The jeweled modifier changed its cached label, color sequence or original order.");
            }
            jewel.bNamed = false;
            string colored = Render(jewel).DB.Keys.Single();
            Check(jewel.bNamed && jewel.adjColored == colored && colored.EndsWith(chinese ? " sequence|镶宝石的}}" : " sequence|jewel-encrusted}}")
                && Render(jewel).DB.Keys.Single() == colored, "The original jewel sequence did not stay stable after display.");
        }
        finally
        {
            adjectiveImplantActor = null;
            fixture.UnpatchAll(fixture.Id);
        }

        var description = new Description { _Short = "Previous pooled text." };
        description.Reset();
        description.ParentObject = item;
        Check(description._Short == "A really ugly specimen." && description.GetShortDescription(AsIfKnown: true)
            == (chinese ? "一个相当难看的标本。" : "A really ugly specimen."), "The reset short description bypassed its native translation.");
        System.Console.WriteLine("Equipment names: original default and cached cybernetics and jewel text, colors, order, and description reset.");
    }

    private static bool CaptureInteractionFailure(GameObject __instance, string msg, ref bool __result)
    {
        if (__instance != interactionActor)
            return true;
        interactionFailure = msg;
        __result = false;
        return false;
    }

    private static bool FixtureFlightMatches(GameObject __instance, ref bool __result)
    {
        if (__instance != interactionActor)
            return true;
        __result = fixtureFlightMatches;
        return false;
    }

    private static bool FixturePhaseMatches(GameObject __instance, ref bool __result)
    {
        if (__instance != interactionActor)
            return true;
        observedPhaseChecks++;
        __result = fixturePhaseMatches;
        return false;
    }

    private static bool FixtureInteractionHands(GameObject __instance, string Type, ref BodyPart __result)
    {
        if (__instance != interactionActor || Type != "Hands")
            return true;
        __result = interactionHands;
        return false;
    }

    private static bool FixtureInfluenceRefusal(GameObject __instance, ref string FailureMessage, ref bool __result)
    {
        if (__instance != influenceTarget)
            return true;
        FailureMessage = influenceRefusal;
        __result = false;
        return false;
    }

    private static void VerifyInteractionGuards(bool chinese, GameObject player)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.interaction.guards.fixture");
        void Prefix(MethodBase target, string name)
            => fixture.Patch(target, prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), name)));
        try
        {
            interactionActor = player;
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.Fail), new[] { typeof(string) }), nameof(CaptureInteractionFailure));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.FlightMatches), new[] { typeof(GameObject) }), nameof(FixtureFlightMatches));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.PhaseMatches), new[] { typeof(GameObject) }), nameof(FixturePhaseMatches));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.GetFirstBodyPart), new[] { typeof(string) }), nameof(FixtureInteractionHands));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.CheckInfluence),
                new[] { typeof(string).MakeByRefType(), typeof(string), typeof(GameObject), typeof(bool) }), nameof(FixtureInfluenceRefusal));
            var item = CookbookObject("Armed mine fixture", chinese ? "{{R|地雷}}" : "{{R|mine}}");
            item.GenderName = "neuter";
            item.Physics = new Physics { ParentObject = item };
            var mine = new Tinkering_Mine { ParentObject = item };
            var guard = AccessTools.DeclaredMethod(typeof(Tinkering_Mine), "CheckInteraction");
            bool Interact() => (bool)guard.Invoke(mine, new object[] { player });
            interactionFailure = null;
            observedPhaseChecks = 0;
            fixtureFlightMatches = fixturePhaseMatches = false;
            string mineName = item.t();
            Check(!Interact() && observedPhaseChecks == 0 && interactionFailure == (chinese ? "你够不到{{R|地雷}}。" + StatusMark
                : "You cannot reach " + mineName + "."), "Flight refusal lost its original priority or target: " + interactionFailure);
            fixtureFlightMatches = true;
            foreach (var (hand, raw, text) in new[] {
                ((BodyPart)null, "appendages", "肢体"), (new BodyPart { Name = "left hand", IgnorePosition = true, Abstract = true }, "left hand", "左侧手部"),
            })
            {
                interactionHands = hand;
                interactionFailure = null;
                Check(!Interact() && interactionFailure == (chinese ? "你的" + text + "径直穿过了{{R|地雷}}。" + StatusMark
                    : "Your " + raw + " pass through " + mineName + "."), "Phase refusal lost the original body part or target: " + interactionFailure);
            }
            interactionFailure = null;
            item.Physics._InInventory = player;
            Check(Interact() && interactionFailure == null && observedPhaseChecks == 2, "Carrying a mine changed the stock bypass.");

            influenceTarget = CookbookObject("Influence fixture", chinese ? "{{C|岗哨}}" : "{{C|watchman}}");
            influenceTarget.GenderName = "neuter";
            foreach (var (source, translated) in new[] {
                ("=subject.T's= commitment to =pronouns.possessive= cause is unwavering.", "岗哨对自己所信奉的事业毫不动摇。"),
                ("=subject.T= =verb:are= insensible to your blandishments.", "岗哨对你的甜言蜜语无动于衷。"),
                ("The place where a mind should be is blank and smooth in =subject.t=.", "岗哨本该有心智的地方光滑空白，什么也没有。"),
                ("The tonic has no effect on =subject.t=.", "药剂对岗哨不起作用。"),
                ("Custom refusal.", "Custom refusal."),
            })
            {
                influenceRefusal = source;
                interactionFailure = null;
                string expected = chinese && translated != source ? translated + StatusMark
                    : GameText.VariableReplace(source, influenceTarget, (GameObject)null, StripColors: true);
                Check(!influenceTarget.CheckInfluence("Fixture", player) && interactionFailure == expected,
                    "The original influence failure lost its text or fallback: " + interactionFailure);
            }
            interactionFailure = null;
            Check(!influenceTarget.CheckInfluence("Fixture", item) && interactionFailure == null, "A non-player influence attempt displayed a failure.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            interactionActor = null;
            interactionHands = null;
            influenceTarget = null;
        }
        System.Console.WriteLine("Interaction guards: original flight, phase, holder and four influence templates with custom and NPC fallback.");
    }

    private static void VerifyEquipmentCaptions(bool chinese)
    {
        foreach (var (method, scope, source, translation) in new[] {
            (AccessTools.Method(typeof(Engraver), nameof(Engraver.AttemptEngrave)), "Engraver Part Picker Title",
                "Choose a body part to engrave.", "选择要镌刻的身体部位。"),
            (AccessTools.Method(typeof(TattooGun), nameof(TattooGun.AttemptTattoo)), "TattooGun Part Picker Title",
                "Choose a body part to tattoo.", "选择要纹身的身体部位。"),
        })
        {
            var code = PatchProcessor.GetCurrentInstructions(method);
            int index = code.FindIndex(op => op.LoadsConstant(scope));
            Check(index >= 0 && code[index + 1].LoadsConstant(source)
                && code.Skip(index + 2).Take(5).Any(op => op.operand is MethodInfo lookup && lookup.Name == "_S")
                && code.Any(op => op.operand is MethodInfo popup && popup.DeclaringType == typeof(Popup) && popup.Name == nameof(Popup.PickOption))
                && Strings._S(scope, source) == (chinese ? translation + StatusMark : source),
                "The original inscription selector did not read its body part title: " + scope);
            var slot = AccessTools.DeclaredMethod(typeof(InscriptionBodySlotArchivePatch), "Label");
            Check(code.Count(op => op.Calls(slot)) == 1, "The original inscription options bypassed the slot display: " + scope);
        }
        const string glyph = "EquipmentLine primary hand glyph";
        var equipment = AccessTools.Method(typeof(Qud.UI.EquipmentLine), nameof(Qud.UI.EquipmentLine.setData));
        Check(StockFrames(equipment, glyph)[glyph] == "{{G|*}}" && Strings._S(glyph, "{{G|*}}") == "{{G|*}}",
            "The native primary-hand indicator lost its color or glyph.");
        var equipmentCode = PatchProcessor.GetCurrentInstructions(equipment);
        var detailed = AccessTools.DeclaredMethod(typeof(BelongingsDisplayPatch), nameof(BelongingsDisplayPatch.DetailedSlot));
        var partField = AccessTools.DeclaredField(typeof(Qud.UI.EquipmentLineData), "bodyPart");
        int[] detailedSites = Enumerable.Range(1, equipmentCode.Count - 1)
            .Where(i => equipmentCode[i - 1].LoadsField(partField) && equipmentCode[i].Calls(detailed)).ToArray();
        Check(detailedSites.Length == 1 && equipmentCode[detailedSites[0] + 1].IsStloc(),
            "The modern equipment text does not consume the shared localized slot description.");
        var anatomy = new Body();
        anatomy._Body = new BodyPart("Body", "body", "body", anatomy);
        var arm = new BodyPart("Arm", "left arm", "left arm", anatomy) { DescriptionPrefix = "Worn on" };
        var unknown = new BodyPart("fixture port", "custom slot", "custom slot", anatomy);
        anatomy._Body.Parts = new List<BodyPart> { arm, unknown };
        Check(BelongingsDisplayPatch.CardinalSlot(arm, titleCase: false) == (chinese ? "左手臂" : arm.GetCardinalName())
            && BelongingsDisplayPatch.CardinalSlot(unknown, titleCase: false) == unknown.GetCardinalName(),
            "The inscription slot changed a native part label or its original fallback.");
        Console.WriteLine("Inscription slots: both original picker routes, compact limb names and authored and English fallback.");
        string armText = BelongingsDisplayPatch.DetailedSlot(arm);
        Check((chinese ? armText.Contains("左侧手臂", StringComparison.Ordinal) && !armText.Contains("Worn on", StringComparison.Ordinal)
                : armText == arm.GetCardinalDescription())
            && BelongingsDisplayPatch.DetailedSlot(unknown) == unknown.GetCardinalDescription(),
            "An equipment slot lost its original limb, authored fallback or English presentation: " + armText);
        Console.WriteLine("Archived modern equipment slots: shared body description, source limb, authored fallback and English.");

        var item = CookbookObject("Expanded Slot Relic", chinese ? "古遗物" : "relic");
        var part = new NoteExpandedSlots { ParentObject = item };
        foreach (var (slots, expected) in new[] {
            ("", ""), ("Hand", "手部"), ("Arm,Face,Tail", "手臂、面部或尾部"), ("Face,auxiliary port", "面部或auxiliary port"),
        })
        {
            part.Slots = slots;
            var look = new GetShortDescriptionEvent();
            using var expectedText = TextBuilder.Get();
            look.Postfix.Append("Fixture before.");
            expectedText.Append("Fixture before.");
            if (slots.Length > 0)
            {
                string category = item.GetDescriptiveCategory();
                string original = item.IndicativeProximal + " " + (item.IsPlural ? Grammar.Pluralize(category) : category)
                    + item.GetVerb("are") + ", unusually, able to function in "
                    + Grammar.A(Grammar.MakeOrList(slots.CachedCommaExpansion())).ToLower() + ".";
                expectedText.AppendRules(chinese ? "这件装备也可以装在" + expected + "。" + StatusMark : original);
            }
            part.HandleEvent(look);
            Check(look.Postfix.ToString() == expectedText.ToString() && part.Slots == slots,
                "The expanded relic slots lost original list order, optional output or custom name: " + look.Postfix);
        }
        System.Console.WriteLine("Equipment captions: two native inscription selectors, primary hand glyph, and four relic rule cases.");
    }

    private static void VerifyFieldAndDeployment(bool chinese, GameObject player)
    {
        const string prefix = "PickTarget Pick Line Top Bar ";
        var picker = AccessTools.Method(typeof(PickTarget), nameof(PickTarget.ShowFieldPicker));
        var fields = StockFrames(picker, prefix);
        Check(fields.Count == 3, "Expected three stock line picker frames shared by both display paths.");
        foreach (var (state, active, started) in new[] { ("Can Start", true, false), ("Cant Start", false, false), ("Started", true, true) })
        {
            string context = prefix + state;
            foreach (var (label, name, number) in new[] {
                ("Wall", "墙体", 1), ("Field", "力场", 2), ("Exclusion", "隔离区", 6),
                ("Wiring", "线路", 10), ("{{G|Wiring}}〔本轮〕", "{{G|线路}}", 9), ("Custom Sector", "Custom Sector", 0),
            })
            {
                string display = Strings._T(context, fields[context]).SetArgument("what", label).SetArgument("number", number).ToString();
                string keyColor = active ? "W" : "K";
                string count = active ? "{{C|" + number + "}}" : number.ToString();
                string expected = chinese
                    ? "{{" + keyColor + "|[空格]/[5]}} 设定" + name + (started ? "终点" : "起点") + " · 余 " + count
                        + " 格 · {{W|Esc}} " + (started ? "清除" : "取消") + StatusMark
                    : "{{" + keyColor + "|[Space]/[5]}} " + (started ? "End " : "Start ") + label + " - " + count
                        + (number == 1 ? " square" : " squares") + " left - {{W|Escape}}-" + (started ? "Clear" : "Cancel");
                Check(display == expected, "The native field heading lost the label, count, action or colors: " + display);
            }
        }

        const string deployment = "DeployableInfrastructure ";
        var deploy = AccessTools.Method(typeof(DeployableInfrastructure), nameof(DeployableInfrastructure.AttemptDeploy));
        var frames = StockFrames(deploy, deployment);
        string Read(string suffix, string verb, string noun)
        {
            string context = deployment + suffix;
            return Strings._T(context, frames[context]).SetArgument("deployVerb", verb).SetArgument("deployNoun", noun).ToString();
        }
        Check(Read("TargetPicker Multi (with Noun)", "deploy", "wiring") == (chinese ? "线路" : "Wiring")
            && Read("TargetPicker Label (with Noun)", "deploy", "wiring") == (chinese ? "布设线路" + StatusMark : "Deploy Wiring")
            && Read("TargetPicker Label (with Noun)", "deploy", "tech") == (chinese ? "布设装置" + StatusMark : "Deploy Tech")
            && Read("TargetPicker Label (no Noun)", "deploy", "") == (chinese ? "布设" + StatusMark : "Deploy"),
            "The native deployment picker lost the single-cell action or multi-cell label.");
        string countContext = deployment + "Deploy Message With MessageByCountSuffix";
        foreach (var (amount, rawSuffix, name) in new[] {
            (1, "' of wire", " 英尺金属丝"), (10, "' of wire", " 英尺金属丝"),
            (6, chinese ? "的金属丝" : "' of wire", " 英尺金属丝"), (2, " custom units", " custom units"),
        })
        {
            string display = Strings._T(countContext, frames[countContext]).SetSubject(player)
                .SetArgument("verb", "deploy").SetArgument("count", amount).SetArgument("byCountSuffix", rawSuffix).ToString();
            string expected = chinese ? "你布设了 " + amount + name + "。" + StatusMark : "You deploy " + amount + rawSuffix + ".";
            Check(display == expected, "The native deployment message lost the count or unit: " + display);
        }
        System.Console.WriteLine("Field and deployment: " + (chinese ? "zh" : "en")
            + " 18 stock picker frames, four label samples and four placement counts.");
    }

    private static void VerifyItemRules(bool chinese, GameObject player, GameObject item)
    {
        using var text = TextBuilder.Get();
        foreach (var (element, amount, name) in new[] { ("Heat", 60, "高温"), ("Acid", 75, "酸蚀"), ("Poison", 100, "毒素"), ("ModDamage", -25, "ModDamage") })
        {
            var rule = new AttackerElementalAmplifier(element, amount);
            text.Clear();
            rule.AppendAmplification(text);
            string signed = amount > 0 ? "+" + amount : amount.ToString();
            string expected = chinese ? $"造成的{name}伤害 {signed}%{StatusMark}" : $"{signed}% {element.ToLowerInvariant()} damage dealt";
            Check(text.ToString() == expected && rule.Attribute == element && rule.Amplification == amount,
                "The elemental rules lost their signed percentage or changed the original part: " + text);
        }
        foreach (int amount in new[] { -1, 0, 1, 2, 3 })
        {
            var rule = new RestoreOnDeath { Amount = amount, Health = 25, CurrentCooldown = 3 };
            text.Clear();
            // The legacy string in the stock assertion omits all nonpositive counts.
            expectStockRevivalWarning = !chinese && amount <= 0;
            try
            {
                rule.AppendEffect(text);
            }
            finally
            {
                expectStockRevivalWarning = false;
            }
            string times = amount > 0 ? "（剩余" + amount + "次）" : "";
            const string raw = "Respawns =amount.multiplicative:zeroEmpty= at =health=% health";
            string expected = chinese ? "死亡后以 25% 的生命值复活" + times + StatusMark
                : raw.StartReplace().SetArgument("amount", amount).SetArgument("health", 25).ToString();
            Check(text.ToString() == expected && rule.Amount == amount && rule.Health == 25 && rule.CurrentCooldown == 3,
                "The revival rules lost health, limited charges or original state: " + text);
        }

        const string rawConfirm = "=subject.Does:are:single= important. Are you sure you want to =verb= them =extra=?";
        var fixture = new Harmony("hallelujahjeff.qud.zh.important.fixture");
        var method = AccessTools.Method(typeof(Popup), nameof(Popup.ShowYesNo));
        var capture = AccessTools.Method(typeof(QuestPreviewProbe), nameof(CaptureImportantPrompt));
        fixture.Patch(method, prefix: new HarmonyMethod(capture));
        try
        {
            item.SetImportant(false, force: true);
            importantPrompt = null;
            Check(item.ConfirmUseImportant(player) && !item.ConfirmUseImportantAsync(player).GetAwaiter().GetResult()
                && importantPrompt == null, "An unmarked item reached the original confirmation popup.");
            item.SetImportant(true, force: true, player: true);
            Check(item.ConfirmUseImportant(item) && !item.ConfirmUseImportantAsync(item).GetAwaiter().GetResult()
                && importantPrompt == null, "A non-player reached the original important-item popup.");
            foreach (var (verb, extra, action) in new[] {
                ((string)null, (string)null, "使用它"), ("use", "up", "用完它"), ("disassemble", null, "拆解它"),
                ("transfer", null, "转移它"), ("preserve", null, "加工保存它"), ("harvest", null, "采集它"),
                ("butcher", null, "屠宰它"), ("donate", null, "捐赠它"), ("load", null, "装填它"), ("trade", null, "交易它"),
                (Strings._S("StiltWell Verb ConfirmUseImportant", "throw"), Strings._S("StiltWell Particle ConfirmUseImportant", "down"), "把它扔进井里"),
            })
            {
                foreach (bool accept in new[] { false, true })
                {
                    importantAnswer = accept ? DialogResult.Yes : DialogResult.No;
                    string expected = chinese ? "这是标为重要的物品。确定要" + action + "吗？" + StatusMark
                        : rawConfirm.StartReplace().SetSubject(item).SetArgument("verb", verb ?? "use").SetArgument("extra", extra ?? "").ToString();
                    importantPrompt = null;
                    Check(item.ConfirmUseImportant(player, verb, extra, 1) == accept && importantPrompt == expected,
                        "The synchronous item confirmation changed the action or decision: " + importantPrompt);
                    importantPrompt = null;
                    Check(item.ConfirmUseImportantAsync(player, verb, extra, 2).GetAwaiter().GetResult() == accept
                        && importantPrompt == expected && item.IsMarkedImportantByPlayer(),
                        "The asynchronous item confirmation changed the action, decision or item flag: " + importantPrompt);
                }
            }
        }
        finally
        {
            item.RemoveIntProperty("Important");
            fixture.Unpatch(method, capture);
        }
        System.Console.WriteLine("Item rules: " + (chinese ? "zh" : "en") + " four elemental, five revival and 46 confirmation cases.");
    }

    private static IEnumerable<CodeInstruction> ReplicaNoticeSlice(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var empty = AccessTools.Method(typeof(Extensions), nameof(Extensions.IsNullOrEmpty), new[] { typeof(string) });
        int start = code.FindLastIndex(op => op.IsLdarg(3) && op != code.Last());
        while (start >= 0 && !code[start + 1].Calls(empty))
            start = code.FindLastIndex(start - 1, op => op.IsLdarg(3));
        Check(start >= 0, "Missing stock replica condition.");
        return code.Skip(start);
    }

    private static void VerifyRemainingNotices(bool chinese, XRLCore core, GameObject player, GameObject other, string catalog)
    {
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        var patch = AccessTools.TypeByName(ns + "ReplicaPresencePatch");
        if (patch == null)
            return;
        var fixture = new Harmony("hallelujahjeff.qud.zh.remaining.fixture");
        var replica = AccessTools.Method(typeof(EvilTwin), nameof(EvilTwin.CreateEvilTwin));
        var registration = AccessTools.Method(AccessTools.TypeByName(ns + "PlaceText"), "RememberMissing");
        var mapName = AccessTools.Method(AccessTools.TypeByName(ns + "PlaceText"), "MapName");
        var regionName = AccessTools.Method(AccessTools.TypeByName(ns + "HistoricMissingLocationPatch"), "RegionName");
        var village = AccessTools.Method(typeof(JoppaWorldBuilder), nameof(JoppaWorldBuilder.AddVillages));
        var region = AccessTools.Method(typeof(JoppaWorldBuilder), nameof(JoppaWorldBuilder.AddSultanHistoryLocations));
        var popupAdapter = AccessTools.Method(patch, "Message");
        Check(PatchProcessor.GetCurrentInstructions(village).Count(op => op.Calls(registration)) == 1
            && PatchProcessor.GetCurrentInstructions(region).Count(op => op.Calls(registration)) == 1
            && PatchProcessor.GetCurrentInstructions(region).Count(op => op.Calls(regionName)) == 1
            && PatchProcessor.GetCurrentInstructions(replica).Count(op => op.Calls(popupAdapter)) == 1,
            "Missing historic location or replica integration.");

        var originalState = core.Game.StringGameState;
        var rewards = RandomAltarBaetylRewardManager.ByName;
        core.Game.StringGameState = new Dictionary<string, string>();
        try
        {
            VerifySummoningCurio(chinese);
            VerifyPilgrimSpeech(chinese);
            VerifyPartInteractions(chinese, player);
            VerifyPartNotices(chinese, player);
            VerifyJourneyInteractions(chinese, player);
            VerifyCryptConfirmation(chinese, catalog);
            VerifyEquipmentNoticeRoutes(chinese, player);
            VerifyEquipmentCaptions(chinese);
            VerifyFinalDiagnostics(chinese, core.Game);
            var missing = new HistoricEntitySnapshot();
            var literal = new HistoricEntitySnapshot();
            literal.setProperty("name", "unknown");
            literal.setProperty("newName", "unknown");
            foreach (var (type, property, category) in new[] { ("Village", "name", "Settlements"), ("Region", "newName", "Historic Sites") })
            {
                foreach (bool missingProperty in new[] { false, true })
                {
                    string id = type + missingProperty;
                    var note = new JournalMapNote { ID = id, Text = "unknown", Category = category };
                    var snapshot = missingProperty ? missing : literal;
                    Check((string)registration.Invoke(null, new object[] { id, snapshot, property, type }) == id, "The map secret ID changed.");
                    Check((string)mapName.Invoke(null, new object[] { note }) == (chinese && missingProperty ? "未知地名" : "unknown")
                        && note.Text == "unknown", "Map name localization changed a canonical name or a literal unknown.");
                }
            }
            string regionLabel = (string)regionName.Invoke(null, new object[] { "unknown", missing });
            string reveal = Strings._T("You discover =regionName=.").SetArgument("regionName", regionLabel).ToString();
            Check(reveal == (chinese ? "你发现了未知地名！" : "You discover unknown."), "The region reveal lost its missing name.");

            fixture.Patch(replica, transpiler: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), nameof(ReplicaNoticeSlice))) {
                priority = Priority.Last
            });
            string defect = EvilTwin.DEFECT_MESSAGE;
            Check(defect == (chinese ? "{{c|你察觉到附近有一股邪恶的气息。}}" : "{{c|You sense a sinister presence nearby.}}")
                && EvilTwin.CreateEvilTwin(player, EvilTwin.DEFECT_PREFIX, Message: defect, Actor: player) && lastPopup == defect,
                "The original defect warning missed the native localization or its popup.");
            foreach (var (raw, expected) in new[] {
                ("{{c|You sense a diminutive presence nearby.}}", "{{c|你察觉到附近有个小小的身影。}}"),
                ("{{c|You sense a shadowy presence nearby.}}", "{{c|你感觉到附近有一道幽影。}}"),
                ("A custom presence.", null), ((string)null, null),
            })
            {
                lastPopup = null;
                Check(EvilTwin.CreateEvilTwin(player, "fixture", Message: raw, Actor: player), "The stock twin popup return changed.");
                Check(lastPopup == (chinese && expected != null ? expected + StatusMark : raw), "Wrong twin presence popup: " + lastPopup);
                lastPopup = null;
                EvilTwin.CreateEvilTwin(other, "fixture", Message: raw, Actor: other);
                Check(lastPopup == null, "An NPC-only copy emitted a player popup.");
            }
            RandomAltarBaetylRewardManager.ByName = new Dictionary<string, RandomAltarBaetylReward> {
                ["AttributePoints"] = new RandomAltarBaetylReward { Description = "ENHANCED PROWESS" },
                ["MutationPoints"] = new RandomAltarBaetylReward { Description = "ENHANCED PROWESS" },
                ["Custom"] = new RandomAltarBaetylReward { Description = "Custom reward" },
            };
            VerifyBaetylOffering(chinese);
            foreach (var (kind, original, translation) in new[] {
                ((string)null, "STUFF", "一些东西"), ("missing", "STUFF", "一些东西"),
                ("AttributePoints", "ENHANCED PROWESS", "额外的属性点"),
                ("MutationPoints", "ENHANCED PROWESS", "额外的变异点"), ("Custom", "Custom reward", "Custom reward"),
            })
            {
                var altar = new RandomAltarBaetyl { RewardType = kind };
                string description = altar.GetRewardDescription();
                Check(description == (chinese ? translation : original) && altar.RewardType == kind, "Wrong baetyl reward description or type.");
            }
            string promised = Strings._T("RandomAltarBaetyl Journal Entry", "A baetyl demanding \"=demand=\" and promising \"=reward=\".")
                .SetArgument("demand", "{{Y|石筹}}").SetArgument("reward", new RandomAltarBaetyl().GetRewardDescription()).ToString();
            Check(promised.Contains(chinese ? "一些东西" : "STUFF") && promised.Contains("{{Y|石筹}}")
                && promised.EndsWith(chinese ? StatusMark : ".", StringComparison.Ordinal), "Baetyl journal lost a display argument.");
            string demand = Strings._T("RandomAltarBaetyl", "PETTY MORTAL! BRING ME =demand|upper=, AND I SHALL REWARD YOU WITH =reward|upper=.")
                .SetArgument("demand", "石筹").SetArgument("reward", new RandomAltarBaetyl().GetRewardDescription()).ToString();
            Check(demand.Contains(chinese ? "一些东西" : "STUFF") && demand.Contains("石筹")
                && demand.EndsWith(chinese ? StatusMark : ".", StringComparison.Ordinal), "Baetyl speech lost its reward or demand.");
        }
        finally
        {
            RandomAltarBaetylRewardManager.ByName = rewards;
            core.Game.StringGameState = originalState;
            fixture.Unpatch(replica, HarmonyPatchType.Transpiler, fixture.Id);
        }
        System.Console.WriteLine("Remaining notices: stock missing location labels, 2 replica popups, baetyl reward types and compound promises verified.");
    }

    private static void VerifyPilgrimSpeech(bool chinese)
    {
        const string scope = "QudL10n.DialogueFaction.Pilgrim";
        var conversions = new[] { nameof(ConvertSpawner.CreateMechanimistConvert), nameof(ConvertSpawner.CreateKyakukyanConvert) };
        var groups = conversions.SelectMany(name => PatchProcessor.GetOriginalInstructions(AccessTools.DeclaredMethod(typeof(ConvertSpawner), name)))
            .Select(op => op.operand as string).Where(text => text?.StartsWith("\n\n", StringComparison.Ordinal) == true && text.Contains('~')).ToArray();
        Check(groups.Select(group => group.Split('~').Length).SequenceEqual(new[] { 4, 3, 6 }), "Missing original pilgrim dialogue pools.");
        var previous = Stat.Rand;
        var phrases = new HashSet<string>();
        using var output = TextBuilder.Get();
        try
        {
            foreach (string group in groups)
            foreach (bool prepend in new[] { false, true })
            for (int seed = 0; seed < 40; seed++)
            {
                Stat.Rand = new Random(seed);
                string raw = group.GetRandomSubstring('~');
                int next = Stat.Rand.Next();
                string display = chinese ? ClassicInterfaceText.Find(scope, raw) : raw;
                Check(!string.IsNullOrEmpty(display) && (!chinese || display.StartsWith("\n\n", StringComparison.Ordinal)
                    && display.EndsWith(StatusMark, StringComparison.Ordinal)), "An original pilgrim line is missing: " + raw);
                Stat.Rand = new Random(seed);
                var part = new TextInsert { Text = group, Prepend = prepend };
                output.Clear().Append("base\n");
                part.Insert(output);
                Check(output.ToString() == (prepend ? display + "\nbase\n" : "base\n" + display)
                    && part.Text == raw && Stat.Rand.Next() == next,
                    "Pilgrim dialogue changed the random choice or line breaks, prepend=" + prepend + ", seed=" + seed + ": " + output);
                phrases.Add(raw);
            }
            Check(phrases.Count == 12, "The seeded pilgrim runs did not cover all 12 lines.");
            var custom = new TextInsert { Text = "Custom prayer", NewLines = 1 };
            output.Clear().Append("base\n");
            custom.Insert(output);
            Check(output.ToString() == "base\nCustom prayer", "A custom speech insertion lost its fallback.");
        }
        finally
        {
            Stat.Rand = previous;
        }
        System.Console.WriteLine("Pilgrim dialogue: three stock pools, 12 lines, original random draws, and both insertion paths.");
    }

    private static int partSupplyMode;
    private static bool partFugueSucceeds, partVisible;
    private static GameObject partDisarmed;
    private static int partTransfers, partExplosions;

    private static bool SetPartSupplyFlags(Event E, ref bool __result)
    {
        if (E.ID != "SupplyIntegratedHostWithAmmo")
            return true;
        Check(E.HasFlag("TrackSupply") && E.GetGameObjectParameter("Host") != null
            && E.GetGameObjectParameter("Owner").IsPlayer(), "The original supply event changed.");
        E.SetFlag("AnySupplyHandler", partSupplyMode > 0);
        E.SetFlag("AnySupplies", partSupplyMode == 2);
        __result = partSupplyMode >= 0;
        return false;
    }

    private static bool PartDisarm(ref GameObject __result)
    {
        __result = partDisarmed;
        return false;
    }

    private static bool PartReceive(GameObject Object, ref bool __result)
    {
        Check(Object == partDisarmed && stepOutput.Count == 0, "The stock transfer changed or moved after its log.");
        partTransfers++;
        __result = true;
        return false;
    }

    private static bool PartFugue(ref bool __result) { __result = partFugueSucceeds; return false; }
    private static bool PartVisible(ref bool __result) { __result = partVisible; return false; }
    private static bool PartNormality(ref bool __result) { __result = true; return false; }

    private sealed class VisiblePartNameFixture : IPart
    {
        internal string Display;
        internal bool ReferenceName;

        public override bool WantEvent(int id, int cascade)
            => id == GetDisplayNameEvent.ID || base.WantEvent(id, cascade);

        public override bool HandleEvent(GetDisplayNameEvent e)
        {
            if (e.Visible && e.Reference == ReferenceName)
                e.ReplacePrimaryBase(Display);
            return base.HandleEvent(e);
        }
    }

    private static bool PartExplode(object[] __args)
    {
        Check(__args.Contains(20000) && __args.Contains("12d10+300") && stepOutput.Count == (partVisible ? 1 : 0),
            "The original implosion changed its force, damage or log order.");
        partExplosions++;
        return false;
    }

    private static void VerifyPartInteractions(bool chinese, GameObject player)
    {
        var assembly = typeof(GameObject).Module;
        MethodInfo Call(int token, string name) => PatchProcessor.GetOriginalInstructions(assembly.ResolveMethod(token))
            .Select(op => op.operand).OfType<MethodInfo>().Distinct().Single(method => method.Name == name);
        var adapter = AccessTools.DeclaredMethod(typeof(PartInteractionDisplayPatch), "Present");
        foreach (var (token, count) in new[] { (0x060093F3, 1), (0x06009916, 1), (0x06009A80, 2),
            (0x06009ADE, 2), (0x06009D52, 2), (0x0600A357, 1) })
        {
            var code = PatchProcessor.GetCurrentInstructions(assembly.ResolveMethod(token));
            Check(code.Count(op => op.Calls(adapter)) == count, "An original part interaction missed its message adapter: " + token.ToString("X8"));
        }

        GameObject Named(string id, string zh, string en)
        {
            var obj = CookbookObject(id, chinese ? zh : en);
            obj.GenderName = "neuter";
            return obj;
        }

        string Pick(string zh, string en) => chinese ? zh + StatusMark : en;
        void Log(string expected) => Check(stepOutput.SequenceEqual(new[] { ("log", expected, true) }),
            "The original part logged a different message or flags: " + string.Join(" / ", stepOutput));

        var npc = Named("InteractionNPC", "{{M|守卫}}", "{{M|guard}}");
        var item = Named("InteractionItem", "{{G|短剑}}", "{{G|short sword}}");
        var host = Named("InteractionHost", "{{Y|装置}}", "{{Y|device}}");
        string hostName = CombatNoticeText.Name(host);
        string npcName = CombatNoticeText.Name(npc);
        var fixture = new Harmony("hallelujahjeff.qud.zh.part-interactions.fixture");
        void Hook(MethodBase method, string prefix) => fixture.Patch(method,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), prefix)));
        try
        {
            var supply = new SupplyableIntegratedHost { ParentObject = host };
            Hook(Call(0x06009D52, nameof(GameObject.FireEventOnBodyparts)), nameof(SetPartSupplyFlags));
            var supplyCaption = new VisiblePartNameFixture { ParentObject = host, Display = "{{Y|补给装置〔本轮〕}}" };
            if (chinese)
                host.AddPart(supplyCaption, DoRegistration: false);
            foreach (int mode in new[] { -1, 0, 1, 2 })
            {
                partSupplyMode = mode;
                lastPopup = null;
                string expected = mode switch {
                    0 => Pick("{{Y|补给装置}}无需补给。", host.The + host.ShortDisplayName + host.GetVerb("need") + " no supplies."),
                    1 => Pick("你没有{{Y|补给装置}}需要的补给。", "You have no supplies that " + host.the + host.ShortDisplayName + host.GetVerb("need") + "."),
                    _ => null,
                };
                Check(supply.AttemptSupply(player) && lastPopup == expected, "Wrong supply branch: " + lastPopup);
            }
            if (chinese)
                host.RemovePart(supplyCaption);

            var tonic = new LoveTonicApplicator { ParentObject = item };
            stepOutput.Clear();
            Check(tonic.FireEvent(Event.New("ApplyTonic").SetParameter("Actor", player).SetParameter("Attacker", player)
                .SetParameter("Subject", npc).SetParameter("Dosage", 0)), "The original love tonic no-effect path changed.");
            Log(Pick(npcName + "上下打量了你一番，体内的{{love|爱露}}已被代谢，毫无效果。",
                npc.Does("look") + " you over and" + npc.GetVerb("metabolize") + " the love tonic with no effect."));

            Hook(Call(0x06009916, nameof(Disarming.Disarm)), nameof(PartDisarm));
            Hook(Call(0x06009916, nameof(GameObject.ReceiveObject)), nameof(PartReceive));
            var palm = new GelatenousPalmProperties { ParentObject = host };
            if (chinese)
                item.AddPart(new VisiblePartNameFixture { ParentObject = item, Display = "{{G|仪式短剑〔本轮〕}}" }, DoRegistration: false);
            partTransfers = 0;
            foreach (var attacker in new[] { player, npc })
            {
                stepOutput.Clear();
                partDisarmed = item;
                Check(palm.FireEvent(Event.New("DefendMeleeHit").SetParameter("Attacker", attacker)),
                    "The gelatinous palm changed its original event result.");
                if (attacker == player)
                    Log(Pick("{{G|仪式短剑}}陷进黏浆里，不见了！", item.Does("are") + " lost in the goop!"));
                else
                    Check(stepOutput.Count == 0, "The gelatinous palm logged a private NPC interaction.");
            }
            Check(partTransfers == 2, "The original jelly disarm lost a transfer.");

            Hook(Call(0x06009ADE, nameof(TemporalFugue.PerformTemporalFugue)), nameof(PartFugue));
            Hook(Call(0x06009ADE, nameof(IComponent<GameObject>.Visible)), nameof(PartVisible));
            var trap = new FugueOnStep { ParentObject = host, Duration = "1", Copies = "1" };
            var trapCaption = new VisiblePartNameFixture { ParentObject = host, Display = "{{Y|印花踏板〔本轮〕}}" };
            if (chinese)
                host.AddPart(trapCaption, DoRegistration: false);
            foreach (var subject in new[] { player, npc })
            foreach (bool visible in new[] { false, true })
            foreach (bool success in new[] { false, true })
            {
                partVisible = visible;
                partFugueSucceeds = success;
                stepOutput.Clear();
                Check(trap.Activate(subject) == success, "The step trigger changed the original temporal fugue result.");
                if (visible && success)
                    Log(subject.IsPlayer() ? Pick("你踩上{{Y|印花踏板}}，随即在时空中震荡穿行。",
                        "You step on " + host.t() + " and vibrate through spacetime.")
                        : Pick(npcName + "踏上{{Y|印花踏板}}，身形在时空中震颤。",
                            npc.Does("step") + " on " + host.t() + " and" + npc.GetVerb("vibrate") + " through spacetime."));
                else
                    Check(stepOutput.Count == 0, "A hidden or failed step trigger reached the original log.");
            }
            if (chinese)
                host.RemovePart(trapCaption);
            Console.WriteLine("Archived item interactions: disarmed full item name and both colored fugue plate roles, original visibility and transfer.");

            var rippler = new QuantumRippler { ParentObject = host };
            var stabilize = new RealityStabilizeEvent { Effect = new RealityStabilized(), Object = host };
            Hook(Call(0x0600A357, "Explode"), nameof(PartExplode));
            Hook(Call(0x0600A357, nameof(GameObject.ParticleBlip)), nameof(SkipConsumedUi));
            Hook(AccessTools.DeclaredMethod(typeof(RealityStabilized), nameof(RealityStabilized.RandomlyTakeEffect), Type.EmptyTypes), nameof(PartNormality));
            partExplosions = 0;
            foreach (bool visible in new[] { false, true })
            {
                stepOutput.Clear();
                partVisible = visible;
                Check(!rippler.HandleEvent(stabilize), "The original rippler stopped imploding.");
                if (visible)
                    Log(Pick(hostName + "在常态压力下塌缩，随即内爆。",
                        host.Does("collapse") + " under the pressure of normality and" + host.GetVerb("implode") + "."));
                else
                    Check(stepOutput.Count == 0, "A hidden rippler reached the log.");
            }
            Check(partExplosions == 2, "The original rippler explosion was not called twice.");

            const string fall = "&y engulfing you melts through the floor! You fall to the level below.";
            var descends = new EngulfingDescends { ParentObject = npc };
            string original = npc.The + npc.ShortDisplayName + fall;
            string swallowed = (string)adapter.Invoke(null, new object[] { original, descends, null, 3067 });
            Check(swallowed == Pick("吞没你的" + npcName + "&y熔穿了地板！你掉到了下一层。", original),
                "The swallowed-player popup lost its name, color reset or English fallback.");
            const string self = "You melt through the floor and descend with your meal.";
            Check((string)adapter.Invoke(null, new object[] { self, descends, null, 3066 }) == Pick("你熔穿地板，带着猎物下到下一层。", self),
                "The original player-engulfer popup has no localized text.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            partDisarmed = null;
            stepOutput.Clear();
        }
        System.Console.WriteLine("Part interactions: nine stock bindings, both supply, step and descent notices, disarm transfer, and visible or hidden implosion.");
    }

    private static int partNoticeDestroyCount;

    private static bool CapturePartNoticeDestroy(bool Silent, ref bool __result)
    {
        Check(Silent && stepOutput.Count == (partVisible ? 1 : 0), "The tonic's original destruction lost its silence or output order.");
        partNoticeDestroyCount++;
        __result = true;
        return false;
    }

    private static bool PartNoticeWeight(ref int __result) { __result = 100; return false; }

    private static void VerifyDanceTurnLog(bool chinese, GameObject owner, GameObject opponent)
    {
        var signature = AccessTools.DeclaredMethod(typeof(PlayerDanceRitual), nameof(PlayerDanceRitual.FireEvent), new[] { typeof(Event) });
        const string site = "PANEL-0600BBF8-00FF";
        var numeric = NumericNoticePatch.VerifiedRules.Single(rule => rule.Site == site);
        var code = PatchProcessor.GetCurrentInstructions(signature);
        Check(code.Where((op, index) => op.LoadsConstant(site) && index + 1 < code.Count
            && code[index + 1].Calls(NumericNoticePatch.Adapter(numeric))).Count() == 1,
            "Missing the original dance turn message binding.");
        var counter = AccessTools.Field(typeof(PlayerDanceRitual), "n");
        var approval = AccessTools.Field(typeof(PlayerDanceRitual), "Approval");
        var dance = new PlayerDanceRitual { ParentObject = owner };
        AccessTools.Field(typeof(PlayerDanceRitual), "_Opponent").SetValue(dance, opponent);
        counter.SetValue(dance, 12);
        approval.SetValue(dance, -3);
        var cell = owner.Physics._CurrentCell;
        try
        {
            owner.Physics._CurrentCell = new Zone(8, 8).GetCell(2, 2);
            stepOutput.Clear();
            Check(dance.FireEvent(Event.New("EndTurn")) && (int)counter.GetValue(dance) == 13
                && (int)approval.GetValue(dance) == -3, "The original dance turn state changed.");
            string expected = chinese ? "&K调试：舞会回合计数：12，当前认可度：-3"
                : "&KDebug: Dance party turn tick 12 Current Approval:-3";
            Check(stepOutput.Single() == ("log", expected, true) && lastStepLogColor == null,
                "The native dance turn lost its pre-increment count, approval or log flags.");
        }
        finally
        {
            owner.Physics._CurrentCell = cell;
            stepOutput.Clear();
        }
        Console.WriteLine("Archived dance turn: original end-turn event, pre-increment counter, approval, tone and English fallback.");
    }

    private static void VerifyPartNotices(bool chinese, GameObject player)
    {
        var module = typeof(GameObject).Module;
        var patch = typeof(PartNoticeDisplayPatch);
        foreach (var (token, adapter, count) in new[]
        {
            (0x06008F43, "Join", 2), (0x060099D3, "Present", 1), (0x060099D4, "Join", 1),
            (0x06009B68, "Present", 1), (0x06009C28, "Join", 1), (0x06009C2D, "Present", 1),
            (0x0600A1CB, "Join", 1), (0x0600AEC9, "Present", 1), (0x0600BBF0, "DanceMove", 1),
            (0x0600BBF3, "Join", 1), (0x0600BBF4, "Join", 1), (0x0600BBF5, "Join", 1),
            (0x0600BBF6, "Join", 1), (0x0600C3F3, "Present", 1), (0x0600C7A8, "Present", 1),
            (0x0600CAF4, "Present", 1),
        })
        {
            var method = module.ResolveMethod(token);
            var call = AccessTools.DeclaredMethod(patch, adapter);
            Check(PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(call)) == count,
                "A stock part notice missed its output adapter: " + method.DeclaringType + "::" + method.Name);
        }

        string Pick(string zh, string en) => chinese ? zh + StatusMark : en;
        void Log(string expected)
        {
            Check(stepOutput.SequenceEqual(new[] { ("log", expected, true) }),
                "Wrong original part log: " + string.Join(" / ", stepOutput) + " expected " + expected);
            stepOutput.Clear();
        }

        var other = CookbookObject("PartNoticeOther", chinese ? "{{M|全息影像}}" : "{{M|hologram}}");
        other.GenderName = "neuter";
        other.Physics = new Physics { ParentObject = other };
        var dance = new PlayerDanceRitual { ParentObject = player };
        AccessTools.Field(typeof(PlayerDanceRitual), "_Opponent").SetValue(dance, other);
        stepOutput.Clear();
        dance.ExecuteMove("Player", "NE");
        Log(Pick("&K你向东北迈了一步。", "&KPlayer steps NE"));
        dance.ExecuteMove("Opponent", "SW");
        Log(Pick("&K对手向西南迈了一步。", "&KOpponent steps SW"));
        Check(dance.PlayerMovementLog.SequenceEqual(new[] { "NE" }) && dance.OpponentMovementLog.SequenceEqual(new[] { "SW" }),
            "Localized direction leaked into the original move records.");
        if (chinese)
            ScopedStringLoadPatch.Add("QudL10n.RightPanelLog.DanceRitual", "Probe success reason", "{{C|节律核对通过〔本轮〕}}", null);
        dance.PassStep("Probe success reason");
        Log(Pick("&G这一步跳对了！［{{C|节律核对通过}}］", "&GYou executed that step correctly! [Probe success reason]"));
        Console.WriteLine("Archived dance step: native success counter, colored reason, nested mark and English fallback.");
        dance.FailStep("Movement log didn't match");
        Log(Pick("&R这一步跳错了！［舞步不吻合］", "&RYou executed that step incorrectly! [Movement log didn't match]"));
        dance.SuccessDance();
        Check(lastPopup == Pick("舞蹈顺利结束！", "The dance ended in success! []"), "Wrong dance success popup: " + lastPopup);
        dance.FailDance("You left the dance early!");
        Check(lastPopup == Pick("舞蹈以失败告终！［你提前离场了］", "The dance ended in failure! [You left the dance early!]"),
            "Wrong dance failure popup: " + lastPopup);
        Check(dance.StepsPassed == 1 && dance.StepsFailed == 1, "Localized dance results changed the original counters.");
        var danceOpponent = new DanceRitualOpponent { ParentObject = other };
        var opponentTurns = AccessTools.DeclaredField(typeof(DanceRitualOpponent), "n");
        opponentTurns.SetValue(danceOpponent, 12);
        player.PartsList.Add(dance);
        try
        {
            Check(danceOpponent.FireEvent(Event.New("EndTurn")) && (int)opponentTurns.GetValue(danceOpponent) == 13,
                "The opponent dance tick changed the original current-turn counter.");
            Log(chinese ? "&K调试：舞会对手回合计数：12" : "&KDebug: Dance party opponent turn tick 12");
            Console.WriteLine("Archived dance opponent turn: original log, numeric slot, increment and English fallback.");
        }
        finally { player.PartsList.Remove(dance); }
        VerifyDanceTurnLog(chinese, other, player);

        var fixture = new Harmony("hallelujahjeff.qud.zh.part-notices.fixture");
        var visible = PatchProcessor.GetOriginalInstructions(module.ResolveMethod(0x06009B68))
            .Select(op => op.operand).OfType<MethodInfo>().Distinct().Single(method => method.Name == "Visible");
        void Hook(MethodBase method, string prefix) => fixture.Patch(method,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), prefix)));

        try
        {
            Hook(visible, nameof(PartVisible));
            var immunity = new TabulaRasae { ParentObject = other };
            var immuneCaption = new VisiblePartNameFixture { ParentObject = other, Display = "{{M|有印记的无相者〔本轮〕}}" };
            if (chinese)
                other.AddPart(immuneCaption, DoRegistration: false);
            var originalState = The.Game.ObjectGameState;
            try
            {
                The.Game.ObjectGameState = originalState == null ? new Dictionary<string, object>() : new Dictionary<string, object>(originalState);
                The.Game.ObjectGameState["TabulaRasaeDamageImmunities"] = new List<string> { "Fire" };
                foreach (var attacker in new[] { player, other })
                {
                    var hit = new Damage(5);
                    hit.AddAttribute("Fire");
                    var damageEvent = new BeforeApplyDamageEvent { Actor = attacker, Object = other, Damage = hit };
                    Check(!immunity.HandleEvent(damageEvent) && hit.Amount == 0, "Tabula Rasae immunity changed its original damage outcome.");
                    if (attacker == player)
                        Log(Pick("你的攻击对{{M|有印记的无相者}}无效。", "Your attack does not affect " + other.t() + "."));
                    else
                        Check(stepOutput.Count == 0, "A non-player Tabula Rasae immunity triggered a player notice.");
                }
            }
            finally
            {
                The.Game.ObjectGameState = originalState;
                if (chinese)
                    other.RemovePart(immuneCaption);
            }
            Console.WriteLine("Archived Tabula Rasae immunity: full visible defender, original damage cancellation and player-only notice.");
            var hologram = new HologramInvulnerability { ParentObject = other };
            foreach (var (actor, target) in new[] { (player, other), (other, player) })
            foreach (bool shown in new[] { true, false })
            {
                partVisible = shown;
                var damage = new Damage(10);
                var notice = new BeforeApplyDamageEvent { Actor = actor, Object = target, Damage = damage };
                Check(!hologram.HandleEvent(notice) && notice.DidSpecialEffect == shown && damage.Amount == 10,
                    "The hologram's original damage or visibility decision changed.");
                if (shown)
                    Log(Pick(CombatNoticeText.Actor(actor) + "的攻击穿过了" + CombatNoticeText.Actor(target) + "，未造成伤害。",
                        actor.Poss("attack") + " passes harmlessly through " + target.t() + "."));
                else
                    Check(stepOutput.Count == 0, "A hidden hologram emitted an attack log.");
            }

            var tonicItem = CookbookObject("PartNoticeTonic", chinese ? "{{G|药剂}}" : "{{G|tonic}}");
            tonicItem.GenderName = "neuter";
            tonicItem.AddPart(new VisiblePartNameFixture { ParentObject = tonicItem, Display = "{{G|加压药剂〔本轮〕}}" }, DoRegistration: false);
            var tonicTargetName = new VisiblePartNameFixture { ParentObject = other, Display = "{{M|披甲目标〔本轮〕}}", ReferenceName = true };
            other.AddPart(tonicTargetName, DoRegistration: false);
            var tonic = new Tonic { ParentObject = tonicItem };
            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.Destroy)), nameof(CapturePartNoticeDestroy));
            partNoticeDestroyCount = 0;
            foreach (var defender in new[] { player, other })
            foreach (bool shown in new[] { true, false })
            {
                partVisible = shown;
                Check(tonic.FireEvent(Event.New("ThrownProjectileHit").SetParameter("Defender", defender)),
                    "The failed tonic changed the original event result.");
                if (shown)
                    Log(Pick("{{G|加压药剂}}没能穿透" + (defender == player ? "你" : "{{M|披甲目标}}") + "的护甲，损毁了。",
                        tonicItem.Does("fail") + " to penetrate " + defender.poss("armor") + " and" + tonicItem.Is + " destroyed."));
                else
                    Check(stepOutput.Count == 0, "An unseen tonic emitted a log.");
            }
            Check(partNoticeDestroyCount == 4, "A failed tonic lost its original destruction.");
            other.RemovePart(tonicTargetName);
            Console.WriteLine("Archived tonic impact: original player and NPC target, visible item, hidden cases and damage-result order.");

            var cannon = new Decarbonizer { ParentObject = other };
            var cannonCaption = new VisiblePartNameFixture { ParentObject = other, ReferenceName = true, Display = "{{M|观测分子炮〔本轮〕}}" };
            if (chinese)
                other.AddPart(cannonCaption, DoRegistration: false);
            foreach (bool shown in new[] { true, false })
            {
                partVisible = shown;
                cannon.Aiming = 1;
                Check(cannon.ShutDownTargeting() && cannon.Aiming == 0, "The original cannon shutdown did not clear its aim.");
                if (shown)
                    Log(Pick("{{M|观测分子炮}}的分子炮停止运转了。", other.Poss("molecular cannon") + " goes offline."));
                Check(!cannon.ShutDownTargeting() && stepOutput.Count == 0, "An inactive or hidden cannon emitted a log.");
            }
            if (chinese)
                other.RemovePart(cannonCaption);
            Console.WriteLine("Archived cannon shutdown: visible owner, hidden case, reset aiming and English fallback.");

            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.GetCarriedWeight)), nameof(PartNoticeWeight));
            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.GetMaxCarriedWeight)), nameof(PartNoticeWeight));
            var pack = new PackRat { ParentObject = player };
            foreach (int turns in new[] { 1, 10 })
            {
                pack.DropCooldown = turns;
                lastPopup = null;
                var drop = Event.New("BeginDrop").SetParameter("Object", tonicItem);
                Check(!pack.FireEvent(drop) && pack.DropCooldown == turns
                    && lastPopup == Pick("你还要等" + turns + "回合，才能下定决心丢掉东西！",
                        "You must wait " + turns.Things("more turn", "more turns") + " to work up the willpower to drop something!"),
                    "The original pack-rat drop gate or cooldown text changed: " + lastPopup);
                lastPopup = null;
                Check(pack.FireEvent(drop.SetFlag("Forced", true)) && lastPopup == null, "A forced drop hit the cooldown popup.");
            }

            Hook(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowFail)), nameof(CaptureConversationFailure));
            var slam = new XRL.World.Parts.Skill.Cudgel_Slam { ParentObject = other };
            lastPopup = null;
            Check(!slam.FireEvent(Event.New("CommandCudgelSlam")) && lastPopup == null,
                "An unequipped NPC emitted a player-only combat prompt.");
            var body = player.Body;
            try
            {
                player.Body = null;
                slam.ParentObject = player;
                Check(!slam.FireEvent(Event.New("CommandCudgelSlam"))
                    && lastPopup == Pick("你需要装备钝器才能使用猛击。", "You must have a cudgel equipped in order to use slam."),
                    "The original cudgel requirement did not emit its bilingual player prompt: " + lastPopup);
            }
            finally
            {
                player.Body = body;
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            stepOutput.Clear();
        }
        System.Console.WriteLine("Part notices: 17 stock bindings, bilingual dance, hologram, tonic, cannon and drop cooldown; original state and visibility.");
    }

    private static void VerifyJourneyInteractions(bool chinese, GameObject player)
    {
        var module = typeof(GameObject).Module;
        var literal = typeof(InteractionDisplayLiteralPatch);
        var render = AccessTools.DeclaredMethod(literal, "Text");
        var compact = AccessTools.DeclaredMethod(literal, "CompactText");
        foreach (var (token, count) in new[]
        {
            (0x06000D3D, 1), (0x06000D3E, 1), (0x06002725, 1), (0x06002967, 1), (0x06006025, 4),
            (0x06007F30, 1), (0x06007F5B, 1), (0x06009925, 1), (0x06009C51, 1), (0x06009E53, 1),
            (0x0600B7CD, 1), (0x0600B7CE, 3),
        })
        {
            var method = module.ResolveMethod(token);
            Check(PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(render) || op.Calls(compact)) == count,
                "A reviewed interaction missed its stock literal: " + method.DeclaringType + "::" + method.Name);
        }
        var journey = typeof(JourneyConfirmationDisplayPatch);
        foreach (var (token, adapter) in new[]
        {
            (0x06003A5C, "PopulationFailure"), (0x06006025, "Note"), (0x06006025, "Direction"),
            (0x06006025, "Center"), (0x06006CC1, "ZoneFailure"), (0x060087BF, "Dream"), (0x0600A392, "Entomb"),
        })
        {
            var method = module.ResolveMethod(token);
            Check(PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(AccessTools.DeclaredMethod(journey, adapter))) == 1,
                "Missing the original journey format for " + adapter);
        }

        string Pick(string zh, string en) => chinese ? zh + StatusMark : en;
        var tag = new GetChoiceTagEvent();
        Check(!new StartFight().HandleEvent(tag) && tag.Tag == Pick("{{R|[开战]}}", "{{R|[Fight]}}"),
            "The original combat choice lost its tag or result: " + tag.Tag);
        Check(!new PaxInfectLimb().HandleEvent(tag)
            && tag.Tag == Pick("{{g|[选择要感染的部位]}}", "{{g|[Select limb to infect]}}"),
            "The original infection choice lost its tag or result: " + tag.Tag);
        Check(LoadingStatusDisplayPatch.Text("Loading medication names") == Pick("正在加载药物名称……", "Loading medication names"),
            "The original medication label missed the common loading window.");

        const string title = "Hindriarch Esk";
        var esk = CookbookObject("Eskhind", title);
        Check(GetDisplayNameEvent.GetFor(esk, title) == Pick("鹿人女主埃斯", title)
            && GetDisplayNameEvent.GetFor(esk, title, ForSort: true) == title && esk.Render.DisplayName == title,
            "The promoted Eskhind's displayed name changed the stored name or sort name.");

        const string source = "Lay Mine [{{C|freeze}} mk II]";
        var ability = new ActivatedAbilityEntry { DisplayName = source, Command = Miner.COMMAND_NAME };
        Check(AbilityStatusText.AbilityName(ability) == Pick("布设地雷［II 型{{C|冷冻}}］", source)
            && ability.DisplayName == source && ability.Command == "CommandPlaceMine", "Wrong miner ability name, state or rank.");
        ability.DisplayName = "Lay Mine [mod payload mk V]";
        Check(AbilityStatusText.AbilityName(ability) == ability.DisplayName, "An unknown payload lost its registered name.");

        const string wake = "You woke from a long, convincing dream and returned to your life as the ";
        var spider = CookbookObject("Cave Spider", "cave spider");
        var dream = new DeepDream { Target = spider };
        var wakeText = AccessTools.DeclaredMethod(journey, "Dream");
        string DreamLine(string name) => (string)wakeText.Invoke(null, new object[] { new[] { wake, "cave spider", " ", name, "." }, dream });
        Check(DreamLine("cave spider") == Pick("你从漫长而逼真的梦中醒来，又过起了洞穴蜘蛛的生活。", wake + "cave spider cave spider.")
            && DreamLine("{{Y|梦旅者}}") == Pick("你从漫长而逼真的梦中醒来，又过起了洞穴蜘蛛「{{Y|梦旅者}}」的生活。",
                wake + "cave spider {{Y|梦旅者}}."), "The original dream journal lost a named or unnamed subject.");

        var originalTerminal = module.ResolveMethod(0x060093B7);
        var site = AccessTools.DeclaredMethod(typeof(PartNoticeDisplayPatch), "Present");
        Check(PatchProcessor.GetCurrentInstructions(originalTerminal).Count(op => op.Calls(site)) == 1,
            "Missing the original terminal popup adapter.");
        var isReady = PatchProcessor.GetOriginalInstructions(originalTerminal).Select(op => op.operand).OfType<MethodInfo>()
            .Distinct().Single(method => method.Name == "IsReady");
        var fixture = new Harmony("hallelujahjeff.qud.zh.journey-interactions.fixture");
        try
        {
            partVisible = false;
            fixture.Patch(isReady, prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(PartVisible))));
            var terminalName = CookbookObject("JourneyTestTerminal", chinese ? "{{G|主机终端}}" : "{{G|mainframe terminal}}");
            terminalName.GenderName = "neuter";
            if (chinese)
                terminalName.AddPart(new VisiblePartNameFixture { ParentObject = terminalName, Display = "{{G|主机检修终端〔本轮〕}}" }, DoRegistration: false);
            var terminal = new GritGateMainframeTerminal { ParentObject = terminalName };
            var action = new InventoryActionEvent { Actor = player, Item = terminalName, Command = "OtherAction" };
            lastPopup = null;
            terminal.HandleEvent(action);
            Check(lastPopup == null, "An unrelated inventory command emitted the terminal popup.");
            action.Command = "InterfaceWithGritGateMainframe";
            terminal.HandleEvent(action);
            var expected = Pick("{{G|主机检修终端}}没有反应。",
                terminalName.The + terminalName.ShortDisplayName + terminalName.Is + " unresponsive.");
            Check(lastPopup == expected, "Wrong unpowered terminal popup: " + lastPopup);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
        }
        System.Console.WriteLine("Journey interactions: stock literals and template bindings, original choice tags, inactive terminal and display-only names.");
    }

    private static string entombResponse;
    private static string entombPrompt;

    private static bool CaptureEntombInput(string Message, string Default, string Sound, string RestrictChars,
        string WantsSpecificPrompt, int MaxLength, int MinLength, bool ReturnNullForEscape, bool EscapeNonMarkupFormatting,
        bool? AllowColorize, ref string __result)
    {
        Check(Default == "" && Sound == "Sounds/UI/ui_notification" && RestrictChars == null && WantsSpecificPrompt == "ENTOMB"
            && MaxLength == 6 && MinLength == 0 && !ReturnNullForEscape && EscapeNonMarkupFormatting && AllowColorize == false,
            "The stock stone coffin changed its exact confirmation keyword or input options.");
        Check(entombPrompt == null, "Closing the stone coffin asked for confirmation twice.");
        entombPrompt = Message;
        __result = entombResponse;
        return false;
    }

    private static void VerifyCryptConfirmation(bool chinese, string catalog)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        var locale = Blank<ModInfo>();
        locale.ID = ScopedStringLoadPatch.ModId;
        WithProbeStringLayer(chinese, () => new[] { standalone }, () =>
        {
            var fixture = new Harmony("hallelujahjeff.qud.zh.entomb-archive.fixture");
            var prior = (Gender.Genders, PronounSet.DefaultPlayer, PronounSet.DefaultPlayerPlural, Grammar.AllowSecondPerson, The.Game.Player._Body);
            string inactive = chinese ? "石棺毫无反应。" : "The sarcophagus is inert.";
            try
            {
                fixture.Patch(AccessTools.Method(typeof(Popup), nameof(Popup.AskString)),
                    prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(CaptureEntombInput))) { priority = Priority.First });
                Gender.Genders = new StringMap<Gender>
                {
                    ["entomb singular"] = new Gender("entomb singular"),
                    ["entomb plural"] = new Gender("entomb plural", _Plural: true),
                };
                PronounSet.DefaultPlayer = new PronounSet(_Reflexive: "yourself");
                PronounSet.DefaultPlayerPlural = new PronounSet(_Plural: true, _Reflexive: "yourselves");
                Grammar.AllowSecondPerson = true;
                var coffin = CookbookObject("Resheph archive coffin fixture", "sarcophagus");
                var crypt = new ReshephsCrypt { ParentObject = coffin };
                var closing = Event.New("BeforeClosing");

                void Reset(string response)
                {
                    entombResponse = response;
                    entombPrompt = null;
                    lastPopup = null;
                    crypt.transitallowed = true;
                }

                string Expected(string pronoun) => chinese
                    ? "如果把自己封在石棺里，棺内的密封机构必定会让你丧命。确定要进入石棺？\n\n输入「ENTOMB」以确认。" + StatusMark
                    : "The sealing mechanisms inside this sarcophagus will certainly kill you if you close "
                        + pronoun + " inside. Are you sure you want to enter the sarcophagus?\n\nType 'ENTOMB' to confirm.";

                foreach (var (gender, reflexive) in new[] { ("entomb singular", "yourself"), ("entomb plural", "yourselves") })
                {
                    var actor = CookbookObject("Resheph archive player fixture", "traveler");
                    actor.GenderName = gender;
                    actor.PronounSetName = "";
                    actor.SetStringProperty("OriginalPlayerBody", "1");
                    actor.SetHasMarkOfDeath(false);
                    The.Game.Player._Body = actor;
                    Reset("");
                    Check(!crypt.FireEvent(closing) && !crypt.transitallowed && lastPopup == null && entombPrompt == Expected(reflexive),
                        "Canceling the original entombment prompt changed its reflexive, output or state: " + entombPrompt);
                }

                Reset("entomb");
                Check(!crypt.FireEvent(closing) && !crypt.transitallowed && entombPrompt == Expected("yourselves")
                    && lastPopup == (chinese ? "石棺内涌出一股斥力，阻止你进入。\n\n你身上没有死亡印记。"
                        : "A force of repulsion from inside the sarcophagus prevents your entry.\n\nYou do not bear the Mark of Death."),
                    "The original accepted keyword no longer reached the missing Mark of Death check: " + lastPopup);

                The.Player.Effects.Add(new WakingDream());
                Reset("ENTOMB");
                Check(!crypt.FireEvent(closing) && !crypt.transitallowed && entombPrompt == Expected("yourselves")
                    && lastPopup == (chinese ? "你的意识突兀地转了方向。石棺内涌出一股斥力，阻止你进入。"
                        : "You mind swerves from afar, and a force of repulsion from inside the sarcophagus prevents your entry."),
                    "Waking Dream no longer takes precedence over the missing Mark of Death: " + lastPopup);

                coffin.SetStringProperty("EntombTriggered", "1");
                Reset("ENTOMB");
                Check(crypt.FireEvent(closing) && !crypt.transitallowed && entombPrompt == null && lastPopup == inactive,
                    "An inert stone coffin opened the input prompt or allowed transit.");
            }
            finally
            {
                fixture.UnpatchAll(fixture.Id);
                (Gender.Genders, PronounSet.DefaultPlayer, PronounSet.DefaultPlayerPlural, Grammar.AllowSecondPerson, The.Game.Player._Body) = prior;
                lastPopup = entombResponse = entombPrompt = null;
            }
        }, locale, standaloneOnly: true);
        System.Console.WriteLine("Crypt confirmation archive: stock keyword, singular and plural reflexives, cancel and blocked entry.");
    }

    private static readonly List<(string Text, string Mural, string Gospel)> archiveJournalRows = new();

    private static bool CaptureArchiveJournal(string text, string muralText, string gospelText, string aggregateWith,
        string category, MuralCategory muralCategory, MuralWeight muralWeight, string secretId, long time, bool revealed)
    {
        Check(aggregateWith == null && category == "general" && muralWeight == MuralWeight.High
            && (muralCategory == MuralCategory.WeirdThingHappens || muralCategory == MuralCategory.VisitsLocation)
            && secretId == null && time == -1L && revealed, "The original dream or clam accomplishment changed its metadata.");
        archiveJournalRows.Add((text, muralText, gospelText));
        return false;
    }

    private static IEnumerable<CodeInstruction> SliceArchiveJournal(IEnumerable<CodeInstruction> instructions, MethodBase original)
    {
        var code = instructions.ToList();
        bool dream = original.DeclaringType == typeof(DeepDream);
        string first = dream ? "You woke from a long, convincing dream and returned to your life as the "
            : "While dimensionally lost, you discovered a passageway to the pocket dimension Tzimtzlum and traveled there.";
        int start = code.FindIndex(op => op.LoadsConstant(first));
        var journal = AccessTools.DeclaredMethod(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment));
        int end = code.FindIndex(op => op.Calls(journal));
        Check(start >= (dream ? 4 : 0) && end > start, "The original dream or clam journal producer moved.");
        if (dream)
        {
            Check(code[start - 3].opcode == OpCodes.Newarr && code[start - 3].operand as Type == typeof(string),
                "The original dream summary changed its concatenation.");
            start -= 4;
        }
        var slice = code.Skip(start).Take(end - start + 1).Select(op => new CodeInstruction(op.opcode, op.operand)).ToList();
        Check(slice.Count(op => op.operand is MethodInfo method && method.DeclaringType == typeof(ArchiveJournalDisplayPatch))
            == (dream ? 2 : 3), "The original dream or clam journal has missing formatter bindings.");
        if (dream)
            slice.Add(new CodeInstruction(OpCodes.Ldc_I4_1));
        slice.Add(new CodeInstruction(OpCodes.Ret));
        return slice;
    }

    private static void VerifyArchiveJournalInputs(bool chinese, GameObject player)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.archive-journal-fixture");
        var dreamMethod = AccessTools.DeclaredMethod(typeof(DeepDream), nameof(DeepDream.Crungle));
        var clamMethod = AccessTools.DeclaredMethod(typeof(GiantClamProperties), "TeleportToClamWorld");
        var prior = (PronounSet.DefaultPlayer, Gender.Genders, Gender.DefaultNeuter, player.GenderName);
        try
        {
            var slice = new HarmonyMethod(EndingFixture(nameof(SliceArchiveJournal))) {
                priority = Priority.Last, after = new[] { "hallelujahjeff.qud.zh.quest.test" },
            };
            fixture.Patch(dreamMethod, transpiler: slice);
            fixture.Patch(clamMethod, transpiler: slice);
            fixture.Patch(AccessTools.DeclaredMethod(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment)),
                prefix: new HarmonyMethod(EndingFixture(nameof(CaptureArchiveJournal))));
            Gender.Genders = new StringMap<Gender> { ["neuter"] = Gender.DefaultNeuter = new Gender("neuter") };
            PronounSet.DefaultPlayer = new PronounSet(_Subjective: "you", _Objective: "you", _PossessiveAdjective: "your");
            player.GenderName = "neuter";
            var spider = CookbookObject("Cave Spider", chinese ? "{{Y|梦旅者}}" : "{{Y|Dreamwalker}}");
            AccessTools.Field(typeof(GameObjectBlueprint), "_DisplayNameStripped").SetValue(spider.GetBlueprint(), "cave spider");
            archiveJournalRows.Clear();
            Check(new DeepDream { Target = spider }.Crungle(), "The original dream journal slice did not return.");
            clamMethod.Invoke(new GiantClamProperties(), new object[] { player });
            Check(archiveJournalRows.Count == 2, "A dream or clam journal producer did not run.");
            var dream = archiveJournalRows[0];
            var clam = archiveJournalRows[1];
            if (chinese)
            {
                Check(dream.Text.Contains("洞穴蜘蛛「{{Y|梦旅者}}」") && dream.Text.EndsWith(StatusMark)
                    && dream.Mural.StartsWith("<spice.nativeTemplateReview.commonPhrases.blessed.!random.capitalize>的=name=")
                    && dream.Mural.Contains("作为洞穴蜘蛛的前世") && dream.Mural.EndsWith(StatusMark)
                    && dream.Gospel.Contains("{{Y|梦旅者}}") && dream.Gospel.Contains("月王=name=")
                    && dream.Gospel.Contains("<spice.nativeTemplateReview.commonPhrases.fromThenOn.!random.capitalize>")
                    && dream.Gospel.EndsWith(StatusMark) && !dream.Mural.Contains("your") && !dream.Gospel.Contains("Pronoun"),
                    "Chinese dream journal lost its identity, deferred history or flags: " + dream);
                Check(clam.Text == "你在维度之间迷失时，发现了通往口袋维度茨姆茨卢姆的通道，并走了进去。" + StatusMark
                    && clam.Mural == "=name=以能想象宇宙尺度的心智创造了口袋维度茨姆茨卢姆，并亲自进入，使所有星界旅人都能抵达那里。" + StatusMark
                    && clam.Gospel == "在时空的重重迷宫中迷途时，=name=发现了口袋维度茨姆茨卢姆。在那里，=name=坐在地脉交汇处，与三百只蛤蜊结为朋友。" + StatusMark,
                    "Chinese clam journal changed its deferred name or record: " + clam);
            }
            else
            {
                string name = spider.DisplayNameOnlyDirect;
                string possessive = player.GetPronounProvider().PossessiveAdjective;
                string subjective = player.GetPronounProvider().Subjective;
                Check(dream.Text == $"You woke from a long, convincing dream and returned to your life as the cave spider {name}."
                    && dream.Mural == $"<spice.commonPhrases.blessed.!random.capitalize> =name= revealed the details of {possessive} former life as a cave spider, and announced {possessive} plans to return to it!"
                    && dream.Gospel == $"One auspicious evening, {name} had a dream that <entity.subjectPronoun> was not the cave spider {name} but was instead the Moon King =name=. <spice.commonPhrases.fromThenOn.!random.capitalize>, <entity.subjectPronoun> always kept some moondust on <entity.possessivePronoun> person.",
                    "English dream journal changed its original wording: " + dream);
                Check(clam.Text == "While dimensionally lost, you discovered a passageway to the pocket dimension Tzimtzlum and traveled there."
                    && clam.Mural == "Via the power of an imaginative mind at cosmological scales, =name= created the pocket dimension Tzimtzlum and traveled there, immanentizing it for all astral wanderers."
                    && clam.Gospel == $"While lost in the warrens of space and time, =name= discovered the pocket dimension Tzimtzlum. There {subjective} sat at the conjunction of leylines and befriended three hundred clams.",
                    "English clam journal changed its original wording: " + clam);
            }
            Console.WriteLine("Dream and clam archive: original journal expression slices preserved all three fields and deferred history expansion.");
        }
        finally
        {
            (PronounSet.DefaultPlayer, Gender.Genders, Gender.DefaultNeuter, player.GenderName) = prior;
            fixture.UnpatchAll(fixture.Id);
            archiveJournalRows.Clear();
        }
    }

    private static void VerifyWakingDreamBindings(bool chinese)
    {
        const string wake = "{{G|You wake up peacefully.}}";
        const string wakeScope = "WakingDream Peaceful wake popup";
        const string penalty = "You lose {{rules|1}} point of Willpower permanently.";
        const string penaltyScope = "WakingDream award - penalty";
        var remove = AccessTools.DeclaredMethod(typeof(WakingDream), nameof(WakingDream.Remove));
        var award = AccessTools.DeclaredMethod(typeof(WakingDream), nameof(WakingDream.Award));
        var removeCode = PatchProcessor.GetCurrentInstructions(remove);
        var awardCode = PatchProcessor.GetCurrentInstructions(award);
        Check(removeCode.Count(op => op.LoadsConstant(wakeScope)) == 1 && removeCode.Count(op => op.LoadsConstant(wake)) == 1
            && awardCode.Count(op => op.LoadsConstant(penaltyScope)) == 1 && awardCode.Count(op => op.LoadsConstant(penalty)) == 1
            && awardCode.Count(op => op.LoadsConstant("WakingDream death by collapse (second person)")) == 1
            && awardCode.Count(op => op.LoadsConstant("WakingDream death by collapse (third person)")) == 1
            && awardCode.Count(op => op.Calls(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Die)))) == 1,
            "The original dream penalty or already localized death route changed.");
        string peaceful = Strings._S(wakeScope, wake);
        Check(chinese ? peaceful.StartsWith("{{G|你") && peaceful.EndsWith("醒来。}}") : peaceful == wake,
            "Unexpected original peaceful wake template: " + peaceful);
        var current = The.Game.Player;
        var previous = current._Body;
        var waker = CookbookObject("Waking dream fixture", "dreamer");
        waker.Physics = new Physics { ParentObject = waker };
        var willpower = new Statistic(new StatisticBlueprint { Name = "Willpower", Minimum = -1000 }) { Owner = waker, _Value = 17 };
        waker.Statistics["Willpower"] = willpower;
        try
        {
            current._Body = waker;
            lastPopup = null;
            new WakingDream { Object = waker }.Award(waker);
            string expected = Strings._T(penaltyScope, penalty).SetSubject(waker).ToString();
            Check(willpower.BaseValue == 16 && lastPopup == expected
                && (chinese ? expected.Contains("{{rules|1}}") && expected.Contains("意志") : expected == penalty),
                "The original dream penalty changed its decrement or popup: " + lastPopup);
        }
        finally
        {
            current._Body = previous;
        }
        Console.WriteLine("Waking dream archive: original peaceful wake and fitful penalty lookups, decrement, and native death arguments.");
    }

    private static (string Text, string Mural, string Gospel)? rebukeRecord;

    private static bool CaptureRebukeRecord(string text, string muralText, string gospelText, string aggregateWith,
        string category, MuralCategory muralCategory, MuralWeight muralWeight, string secretId, long time, bool revealed)
    {
        Check(rebukeRecord == null && aggregateWith == null && category == "general" && muralCategory == MuralCategory.Trysts
            && muralWeight == MuralWeight.Low && secretId == null && time == -1L && revealed,
            "The original rebuke branch changed its journal metadata.");
        rebukeRecord = (text, muralText, gospelText);
        return false;
    }

    private static IEnumerable<CodeInstruction> SliceRebukeRecord(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        int start = code.FindIndex(op => op.LoadsConstant("You rebuked "));
        var journal = AccessTools.DeclaredMethod(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment));
        int end = code.FindIndex(op => op.Calls(journal));
        Check(start >= 0 && start < end, "The original rebuke journal moved.");
        var slice = code.Skip(start).Take(end - start + 1).Select(op => new CodeInstruction(op.opcode, op.operand)).ToList();
        Check(slice.Count(op => op.operand is MethodInfo method && method.DeclaringType == typeof(RebukeJournalDisplayPatch)) == 3,
            "The original rebuke journal did not bind all three display paths.");
        slice.Add(new CodeInstruction(OpCodes.Ldc_I4_1));
        slice.Add(new CodeInstruction(OpCodes.Ret));
        return slice;
    }

    private static bool FixtureRebukeFaction(bool VisibleOnly, bool Formatted, bool Base, ref string __result)
    {
        Check(VisibleOnly && Formatted && Base, "The original journal changed which faction display it reads.");
        __result = QuestText.IsChinese ? "{{G|工匠同盟}}" : "{{G|the Tinkers' Guild}}";
        return false;
    }

    private static void VerifyRebukeJournal(bool chinese)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.rebuke-journal-fixture");
        var previous = (The.Game.sultanHistory, Stat.Rnd4, Gender.Genders, Gender.DefaultNeuter, PronounSet.DefaultPlayer);
        try
        {
            var method = AccessTools.DeclaredMethod(typeof(Rebuked), nameof(Rebuked.Apply));
            fixture.Patch(method, transpiler: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(SliceRebukeRecord)) {
                priority = Priority.Last, after = new[] { "hallelujahjeff.qud.zh.quest.test" },
            });
            void Prefix(MethodBase caller, string name) => fixture.Patch(caller,
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), name));
            Prefix(AccessTools.DeclaredMethod(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment)), nameof(CaptureRebukeRecord));
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.GetMythicDomain),
                new[] { typeof(int), typeof(Random) }), nameof(FixtureNamingDomain));
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.GetPrimaryFactionName)), nameof(FixtureRebukeFaction));
            Gender.Genders = new StringMap<Gender> { ["neuter"] = Gender.DefaultNeuter = new Gender("neuter") };
            PronounSet.DefaultPlayer = new PronounSet(_Subjective: "you", _Objective: "you", _PossessiveAdjective: "your");
            var target = CookbookObject("Rebuke journal fixture", chinese ? "{{C|铜傀儡}}" : "{{C|copper automaton}}");
            target.GetBlueprint().Tags = new Dictionary<string, string>();
            target.GenderName = "neuter";
            var effect = new Rebuked(The.Player);
            for (int seed = 0; seed < 6; seed++)
            {
                The.Game.sultanHistory = new History(0);
                Stat.Rnd4 = new Random(seed);
                string stockMural = HistoricStringExpander.ExpandString("<spice.commonPhrases.onlooker.!random.capitalize>! "
                    + "<spice.commonPhrases.remember.!random.capitalize> the admonishment =name= gave "
                    + target.an(Stripped: true, WithoutTitles: true) + " when " + target.it + " presumed to speak the sacred tongue!");
                int stockNext = Stat.Rnd4.Next();
                The.Game.sultanHistory = new History(0);
                Stat.Rnd4 = new Random(seed);
                rebukeRecord = null;
                Check(effect.Apply(target) && rebukeRecord.HasValue && Stat.Rnd4.Next() == stockNext,
                    "The original rebuke journal changed its two pre-journal history draws.");
                var row = rebukeRecord.Value;
                if (chinese)
                {
                    Check(row.Text == "你斥责{{C|铜傀儡}}，令其屈服。" + StatusMark
                        && row.Mural.Contains("训斥") && row.Mural.Contains("铜傀儡") && row.Mural.EndsWith(StatusMark)
                        && !row.Mural.Contains("presumed") && !row.Mural.Contains("<spice")
                        && row.Gospel.StartsWith("<spice.nativeTemplateReview.elements.salt.weddingConditions.!random.capitalize>，=name=")
                        && row.Gospel.EndsWith("与{{C|铜傀儡}}成婚，由此加深了与{{G|工匠同盟}}的友谊。" + StatusMark),
                        "The Chinese rebuke journal lost its history, name, faction or deferred wedding conditions: " + row);
                }
                else
                {
                    string possessive = The.Player.GetPronounProvider().PossessiveAdjective;
                    Check(row.Text == $"You rebuked {target.an()} into submission." && row.Mural == stockMural
                        && row.Gospel == $"<spice.elements.salt.weddingConditions.!random.capitalize>, =name= cemented {possessive} friendship with {{{{G|the Tinkers' Guild}}}} by marrying {target.an()}.",
                        "The English rebuke journal changed: " + row);
                }
            }
            Console.WriteLine("Rebuke archive: original three journal fields with preserved pre-journal randomness and deferred historical names.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            (The.Game.sultanHistory, Stat.Rnd4, Gender.Genders, Gender.DefaultNeuter, PronounSet.DefaultPlayer) = previous;
            rebukeRecord = null;
        }
    }

    private static void VerifyDecapitationArchive(bool chinese)
    {
        var stock = typeof(GameObject).Module.ResolveMethod(0x0600C339);
        var code = PatchProcessor.GetOriginalInstructions(stock);
        var offsets = FixedNoticePatch.StockOffsets(code);
        var die = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Die));
        Check(code.Count(op => op.Calls(die)) == 1 && code.Count(op => op.LoadsConstant("decapitated")) == 2
            && code.Count(op => op.LoadsConstant("relieved of your vital anatomy")) == 1,
            "The two original targeted death reasons no longer reach the shared death pipeline.");
        var attacker = CookbookObject("Decapitation archive attacker", chinese ? "{{C|狩猎者}}" : "{{C|hunter}}");
        var defender = CookbookObject("Decapitation archive defender", chinese ? "{{G|狩猎蟹}}" : "{{G|cave crab}}");
        var weapon = CookbookObject("Decapitation archive weapon", chinese ? "{{Y|青铜斧}}" : "{{Y|bronze axe}}");
        var priorGender = (Gender.Genders, Gender.DefaultNeuter);
        Gender.Genders = new StringMap<Gender> { ["neuter"] = Gender.DefaultNeuter = new Gender("neuter") };
        var limb = new BodyPart { Name = "head", Type = "Head", IgnorePosition = true };
        try
        {
            foreach (var item in new[] { attacker, defender, weapon })
            {
                item.GetBlueprint().Tags = new Dictionary<string, string>();
                item.GenderName = "neuter";
            }
            foreach (var (offset, scope, key, chineseWords) in new[] {
                (0x0145, "Decapitate By Weapon", "=subject.The.name's.item#weapon= =weapon.verb:lop= off =object.the.name's= =limb.ordinalName=!",
                    new[] { "狩猎者", "青铜斧", "狩猎蟹", "头" }),
                (0x0183, "Decapitate By Self", "=subject.Does:lop= off =subject.their= own =limb.ordinalName=!",
                    new[] { "狩猎者", "自己", "头" }),
                (0x01FA, "Decapitate By Attacker", "=subject.Does:lop= off =object.the.name's= =limb.ordinalName=!",
                    new[] { "狩猎者", "狩猎蟹", "头" }),
            })
            {
                int sink = Array.IndexOf(offsets, offset);
                int start = code.FindIndex(op => op.LoadsConstant(key));
                Check(sink > start && start > 0 && code[start - 1].LoadsConstant(scope)
                    && code[start + 1].operand is MethodInfo lookup && lookup.Name == "_T"
                    && code[sink].operand is MethodInfo output && output.Name == "EmitMessage",
                    $"The original decapitation template lost its output at 0x{offset:X4}.");
                var builder = Strings._T(scope, key).SetSubject(attacker).SetArgument("limb", limb);
                if (scope != "Decapitate By Self")
                    builder.SetObject("defender", defender);
                if (scope == "Decapitate By Weapon")
                    builder.SetArgument("weapon", weapon);
                string shown = builder.ToString();
                Check(!shown.Contains('=') && (chinese ? chineseWords.All(word => shown.Contains(word))
                    && !System.Text.RegularExpressions.Regex.IsMatch(shown, @"\b(?:it|its|the|his|her|either|own)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)
                    : shown.Contains("head") && (shown.Contains("lop") || shown.Contains("lops"))),
                    "The decapitation text lost its native name, possessive form or body part: " + shown);
            }
            Console.WriteLine("Decapitation archive: original weapon, self and attacker logs and both targeted death inputs.");
        }
        finally
        {
            (Gender.Genders, Gender.DefaultNeuter) = priorGender;
        }
    }

    private static void VerifyAnimationTraitSpice(bool chinese)
    {
        var originalHistory = The.Game.sultanHistory;
        var originalRandom = Stat.Rnd4;
        try
        {
            foreach (string domain in new[] { "glass", "jewels", "stars", "time", "salt", "ice", "scholarship", "might", "chance", "circuitry", "travel" })
            {
                string query = "<spice.elements." + domain + ".babeTrait.!random>";
                for (int seed = 0; seed < 15; seed++)
                {
                    The.Game.sultanHistory = new History(0);
                    Stat.Rnd4 = new Random(seed);
                    string stock = HistoricStringExpander.ExpandString(query);
                    int stockNext = Stat.Rnd4.Next();
                    The.Game.sultanHistory = new History(0);
                    Stat.Rnd4 = new Random(seed);
                    string rendered = ArchiveJournalDisplayPatch.AnimationTrait(query, null);
                    Check(stockNext == Stat.Rnd4.Next(), "Animation trait changed the original history random stream: " + query);
                    Check(chinese ? System.Text.RegularExpressions.Regex.IsMatch(rendered, @"\p{IsCJKUnifiedIdeographs}")
                        && !rendered.Contains("=spice:") && !rendered.Contains("<undefined") : rendered == stock,
                        "Wrong animation trait for " + query + " with seed " + seed + ": " + rendered + " / " + stock);
                }
            }
        }
        finally
        {
            The.Game.sultanHistory = originalHistory;
            Stat.Rnd4 = originalRandom;
        }
        Console.WriteLine("Animator archive spice: 165 real trait draws reused the stock random stream and the standalone Chinese vocabulary.");
    }

    private static readonly List<(GameObject Object, int Volume)> sprayEffects = new();
    private static string equipmentMessage;
    private static bool equipmentFromDialog;

    private static bool CaptureEquipmentMessage(string Msg, bool FromDialog)
    {
        equipmentMessage = Msg;
        equipmentFromDialog = FromDialog;
        return false;
    }

    private static bool CaptureEquipmentEffect(GameObject __instance, Effect E, ref bool __result)
    {
        if (E is not LiquidCovered liquid)
            return true;
        sprayEffects.Add((__instance, liquid.Liquid.Volume));
        __result = true;
        return false;
    }

    private static bool SkipEquipmentSplash() => false;

    private static readonly List<(GameObject Source, string Text, char Color, bool FromDialog, bool Popup)> doorOutput = new();

    private static bool CaptureDoorOutput(GameObject Source, string Msg, char Color, bool FromDialog, bool UsePopup)
    {
        doorOutput.Add((Source, Msg, Color, FromDialog, UsePopup));
        return false;
    }

    private static bool DoorPsychometryFixture(ref bool __result)
    {
        __result = true;
        return false;
    }

    private static void VerifyDoorNotices(bool chinese, string directory)
    {
        var priorCore = XRLCore.Core;
        var priorGenders = Gender.Genders;
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.Player = new GamePlayer();
        core.Game.RegisteredEvents = EventRegistry.Get();
        core.Game.StringGameState = new Dictionary<string, string>();
        core.Game.ZoneManager = Blank<ZoneManager>();
        var fixture = new Harmony("hallelujahjeff.qud.zh.doors.fixture");
        var originalOpen = AccessTools.DeclaredMethod(typeof(Door), nameof(Door.AttemptOpen));
        MethodInfo Destination(string name) => PatchProcessor.GetOriginalInstructions(originalOpen)
            .Select(op => op.operand).OfType<MethodInfo>().Distinct().Single(method => method.Name == name);
        void Hook(string destination, string prefix) => fixture.Patch(Destination(destination),
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), prefix)));
        GameObject Make(string id, string label)
        {
            var obj = CookbookObject(id, label);
            AccessTools.Field(typeof(GameObjectBlueprint), "_Proper").SetValue(obj.GetBlueprint(), false);
            obj.Physics = new Physics { ParentObject = obj };
            obj.GenderName = "neuter";
            return obj;
        }
        try
        {
            XRLCore.Core = core;
            Gender.Genders = new StringMap<Gender> { ["neuter"] = new Gender("neuter", _Subjective: "it", _Objective: "it",
                _PossessiveAdjective: "its") };
            var player = Make("DoorPlayer", chinese ? "旅人" : "traveler");
            core.Game.Player._Body = player;
            var door = Make("DoorHatch", chinese ? "{{C|舱门}}" : "{{C|hatch}}");
            var blocker = Make("DoorBlocker", chinese ? "{{Y|路障}}" : "{{Y|barricade}}");
            blocker.SetIntProperty("BlocksDoors", 1);
            var part = door.AddPart(new Door { ParentObject = door, Locked = true, KeyObject = "TestKey" }, DoRegistration: false);
            Hook("EmitMessage", nameof(CaptureDoorOutput));
            Hook("PlayWorldSound", nameof(SkipConsumedUi));
            var zone = new Zone(8, 8);
            void Place(GameObject obj, int x, int y)
            {
                obj.Physics._CurrentCell?.Objects.Remove(obj);
                obj.Physics._CurrentCell = zone.GetCell(x, y);
                obj.Physics._CurrentCell.Objects.Add(obj);
            }
            Place(door, 3, 3);
            Place(player, 3, 4);
            using var rows = new StreamWriter(Path.Combine(directory, "harmony-door-notices-" + (chinese ? "zh" : "en") + ".jsonl"));
            void Scenario(string route, bool opening, string zh, string en, bool obstruction = false)
            {
                bool state = part.Open;
                bool locked = part.Locked;
                foreach (bool popup in new[] { false, true })
                    foreach (bool silent in new[] { false, true })
                    {
                        doorOutput.Clear();
                        bool success = opening ? part.AttemptOpen(player, UsePopupsForFailures: popup, IgnoreMobility: true, Silent: silent)
                            : part.AttemptClose(player, UsePopupsForFailures: popup, IgnoreMobility: true, Silent: silent);
                        Check(!success && part.Open == state && part.Locked == locked, "A failed door interaction changed its stock state: " + route);
                        string message = null;
                        if (silent)
                            Check(doorOutput.Count == 0, "A silent door interaction emitted text: " + route);
                        else
                        {
                            var emitted = doorOutput.Single();
                            message = emitted.Text;
                            Check(emitted.Source == player && emitted.Popup == popup && emitted.Color == ' ' && !emitted.FromDialog
                                && message.Contains(chinese ? zh : en, StringComparison.OrdinalIgnoreCase)
                                && message.Contains(chinese ? "{{C|舱门}}" : "hatch", StringComparison.OrdinalIgnoreCase)
                                && (!obstruction || message.Contains(chinese ? "{{Y|路障}}" : "barricade")),
                                $"The original door did not consume its native name or frame: {route}: {message}");
                        }
                        rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { route, popup, silent, message, state, locked, success }));
                    }
            }

            player.SetIntProperty("CantOpenDoors", 1);
            Scenario("open-rule", true, "打不开", "cannot open");
            player.RemoveIntProperty("CantOpenDoors");
            door.SetIntProperty("Nullphase", 1);
            Scenario("open-phase", true, "不同相位", "out of phase");
            door.RemoveIntProperty("Nullphase");
            door.Effects.Add(new Flying { Object = door });
            Scenario("open-flight", true, "够不到", "cannot reach");
            door.Effects.Clear();
            Place(player, 1, 1);
            Scenario("unlock-distance", true, "离得太远", "from a distance");
            Place(player, 3, 4);
            Scenario("unlock-key", true, "的锁", "can't unlock");
            part.Open = true;
            part.Locked = false;
            door.SetIntProperty("NoClose", 1);
            Scenario("close-rule", false, "关不上", "cannot be closed");
            door.RemoveIntProperty("NoClose");
            player.SetIntProperty("CantCloseDoors", 1);
            Scenario("close-actor", false, "无法关上", "cannot close");
            player.RemoveIntProperty("CantCloseDoors");
            Place(blocker, 3, 3);
            Scenario("close-obstruction", false, "挡住", "in the way", obstruction: true);

            blocker.Physics._CurrentCell.Objects.Remove(blocker);
            player.AddPart(new Inventory { ParentObject = player }, DoRegistration: false);
            var key = Make("TestKey", "key");
            using var successRows = new StreamWriter(Path.Combine(directory, "harmony-door-unlock-callbacks-" + (chinese ? "zh" : "en") + ".jsonl"));
            Hook("UsePsychometry", nameof(DoorPsychometryFixture));
            var emit = Destination("EmitMessage");
            foreach (var (route, token, expected) in new[]
            {
                ("key", 0x0600FB6B, chinese ? "你打开了{{C|舱门}}的锁。" : "You unlock the hatch."),
                ("interface", 0x0600FB6D, chinese ? "你接入{{C|舱门}}的接口，解开了它的锁。" : "You interface with the hatch and unlock it."),
                ("psychometry", 0x0600FB6F, chinese ? "你把手放在{{C|舱门}}上，读出了密码。输完密码，锁就打开了。"
                    : "You lay your hand upon the hatch and draw forth its passcode. You enter the code and the {{C|hatch}} unlocks."),
            })
            {
                var callback = typeof(Door).Module.ResolveMethod(token);
                Check(PatchProcessor.GetOriginalInstructions(originalOpen).Count(op => Equals(op.operand, callback)) == 1
                    && PatchProcessor.GetOriginalInstructions(callback).Count(op => op.Calls(emit)) == 1,
                    "The stock door callback no longer dispatches the formatted unlock notice: " + route);
                player.Inventory.Objects.Clear();
                if (route == "key")
                    player.Inventory.Objects.Add(key);
                player.SetIntProperty("DoorUnlocker", route == "interface" ? 1 : 0);
                part.KeyObject = route == "psychometry" ? "*Psychometry" : "TestKey";
                foreach (bool popup in new[] { false, true })
                    foreach (bool silent in new[] { false, true })
                    {
                        part.Open = false;
                        part.Locked = true;
                        part.WasLocked = false;
                        door.Physics.Solid = true;
                        doorOutput.Clear();
                        bool success = part.AttemptOpen(player, UsePopups: popup, IgnoreMobility: true, Silent: silent);
                        Check(success && part.Open && part.WasLocked && !part.Locked && !door.Physics.Solid,
                            "A successful unlock did not change the native door state: " + route + " / "
                            + (success, part.Open, part.WasLocked, part.Locked, door.Physics.Solid) + " / "
                            + string.Join(" / ", doorOutput.Select(notice => notice.Text)));
                        string message = null;
                        if (!silent)
                        {
                            var notice = doorOutput.Single();
                            message = notice.Text;
                            Check(notice.Source == player && notice.Popup == popup && notice.Color == ' ' && !notice.FromDialog
                                && message == expected, "The stock open callback did not render its exact notice: " + route + " / " + message);
                        }
                        else
                            Check(doorOutput.Count == 0, "A silent unlock emitted a notice: " + route);
                        successRows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                        {
                            route, token = token.ToString("X8"), popup, silent, success, message, part.Open, part.Locked, part.WasLocked,
                        }));
                    }
            }
            Console.WriteLine("Door unlock callbacks: all three original notices, localized pronouns, open state, popup and silent routes.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            doorOutput.Clear();
            Gender.Genders = priorGenders;
            XRLCore.Core = priorCore;
        }
        Console.WriteLine("Door notices: eight original failure branches with localization, colored names, popup and silent routes.");
    }

    private static void VerifyEquipmentNoticeRoutes(bool chinese, GameObject player)
    {
        var module = typeof(GameObject).Module;
        MethodInfo Calls(int token, string name) => PatchProcessor.GetOriginalInstructions(module.ResolveMethod(token))
            .Select(op => op.operand).OfType<MethodInfo>().Distinct().Single(method => method.Name == name);
        void Binding(int token, Type patch, string adapter, int expected)
            => Check(PatchProcessor.GetCurrentInstructions(module.ResolveMethod(token))
                .Count(op => op.Calls(AccessTools.DeclaredMethod(patch, adapter))) == expected,
                "An equipment output missed its original binding " + token.ToString("X8") + "/" + adapter);

        foreach (int token in new[] { 0x0600AEAB, 0x0600AEB4, 0x0600AEB8, 0x0600AA44 })
            Binding(token, typeof(LiquidNoticeText), nameof(LiquidNoticeText.Lookup), 1);
        Binding(0x0600A301, typeof(LiquidNoticeText), nameof(LiquidNoticeText.Lookup), 2);
        Binding(0x06009415, typeof(TonicUseNoticePatch), "Use", 1);
        Binding(0x06009ACB, typeof(FireSuppressionDisplayPatch), "Spray", 2);
        Binding(0x06009E7F, typeof(FireSuppressionDisplayPatch), "Spray", 2);
        Binding(0x0600CB4E, typeof(LineThreatDisplayPatch), "Interrupt", 1);
        Binding(0x0600CBB4, typeof(LineThreatDisplayPatch), "Interrupt", 1);

        string Pick(string zh, string en) => chinese ? zh + StatusMark : en;
        var item = CookbookObject("EquipmentNoticeDevice", chinese ? "{{G|投射器}}" : "{{G|projector}}");
        item.GenderName = "neuter";
        var npc = CookbookObject("EquipmentNoticeActor", chinese ? "{{Y|旅伴}}" : "{{Y|companion}}");
        npc.GenderName = "neuter";
        npc.Physics = new Physics { ParentObject = npc };
        string npcName = CombatNoticeText.Actor(npc);
        string itemName = CombatNoticeText.Name(item);
        var beamOwnerCaption = new VisiblePartNameFixture { ParentObject = npc, Display = "{{Y|蓄力装置〔本轮〕}}" };
        if (chinese)
            npc.AddPart(beamOwnerCaption, DoRegistration: false);
        Check(LineThreatDisplayPatch.Cause(new StoneGaze { ParentObject = npc }, "石化光束〔本轮〕")
            == (chinese ? "你正挡在{{Y|蓄力装置}}发出的石化光束前方" + StatusMark : null)
            && LineThreatDisplayPatch.Cause(new IrisdualBeam { ParentObject = npc }, "irisdual beam")
            == (chinese ? "你正挡在{{Y|蓄力装置}}发出的双虹膜射束前方" + StatusMark : null), "Wrong typed beam interrupt clause.");
        if (chinese)
            npc.RemovePart(beamOwnerCaption);

        var fixture = new Harmony("hallelujahjeff.qud.zh.equipment-notices.fixture");
        void Hook(MethodBase method, string prefix) => fixture.Patch(method,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), prefix)));
        var liquidRegistry = AccessTools.Field(typeof(LiquidVolume), "_Liquids");
        object priorLiquids = liquidRegistry.GetValue(null);
        int playerTemperature = player.Physics.Temperature;
        try
        {
            Hook(Calls(0x0600A301, "EmitMessage"), nameof(CaptureEquipmentMessage));
            var projector = new ForceProjector { ParentObject = item, KeyObject = "EquipmentTestKey" };
            var access = module.ResolveMethod(0x0600A301);
            equipmentMessage = null;
            Check(!(bool)access.Invoke(projector, new object[] { npc, true }) && equipmentMessage == null,
                "The force projector's silent denial emitted a message.");
            Check(!(bool)access.Invoke(projector, new object[] { npc, false }) && equipmentFromDialog
                && equipmentMessage == Pick("设备发出刺耳的嗡鸣，屏幕上闪起未获授权的符号。", projector.AccessFailureMessage),
                "The force projector's original failed-access notice missed its translation: " + equipmentMessage);

            string psychometry = LiquidNoticeText.Lookup(projector.PsychometryAccessMessage, "QudL10n.RightPanelLog.LOC-003450");
            string displayed = GameText.VariableReplace(psychometry, item, null, StripColors: true);
            string bare = ConsoleLib.Console.ColorUtility.StripFormatting(itemName);
            Check(displayed == (chinese ? Pick("你触碰" + bare + "，想起了它的通行密码。" + bare + "发出一声轻柔的提示音。", "")
                : GameText.VariableReplace(projector.PsychometryAccessMessage, item, null, StripColors: true)),
                "The psychometry template introduced a pronoun, article or formatting mismatch: " + displayed);

            const string rusted = "=object.Does:are= much too old and rusted to enter.";
            var interact = new Interactable { ParentObject = item, Message = rusted, UsePopup = true, Sound = null };
            interact.DoInteract(player);
            string interaction = Pick(itemName + "已锈蚀得太厉害，无法进入。",
                rusted.StartReplace().SetSubject(player).SetObject(item).ToString());
            Check(lastPopup == interaction && interact.Message == rusted, "The original interaction's popup or stored text changed: " + lastPopup);
            Hook(Calls(0x0600AA44, "EmitMessage"), nameof(CaptureEquipmentMessage));
            interact.UsePopup = false;
            equipmentMessage = null;
            interact.DoInteract(player);
            Check(equipmentMessage == interaction && !equipmentFromDialog, "The same interaction lost its non-popup route.");
            interact.Message = "Custom device notice.";
            interact.DoInteract(player);
            Check(equipmentMessage == interact.Message, "A custom interaction lost its original text.");

            var gelData = Blank<LiquidBlueprint>();
            gelData.DisplayName = gelData.Adjective = chinese ? "{{G|黏胶}}" : "{{G|gel}}";
            gelData.Colors = "gG";
            var gel = new BaseLiquid { ID = "gel", Blueprint = gelData };
            liquidRegistry.SetValue(null, new StringMap<BaseLiquid> { ["gel"] = gel });
            Hook(Calls(0x06009ACB, "IsReady"), nameof(DefibReady));
            Hook(Calls(0x06009ACB, "Visible"), nameof(PartVisible));
            Hook(Calls(0x06009ACB, "ApplyEffect"), nameof(CaptureEquipmentEffect));
            Hook(Calls(0x06009ACB, "LiquidSplash"), nameof(SkipEquipmentSplash));
            var device = new FireSuppressionSystem { ParentObject = item };
            player.Physics.Temperature = player.Physics.FlameTemperature;
            npc.Physics.Temperature = npc.Physics.FlameTemperature;
            sprayEffects.Clear();
            foreach (var (subject, visible, amount) in new[] { (player, true, 1), (npc, true, 3), (npc, false, 4) })
            {
                stepOutput.Clear();
                partVisible = visible;
                device.Amount = amount.ToString();
                bool success = device.CheckFireSuppression(subject);
                Check(success && sprayEffects.LastOrDefault() == (subject, amount),
                    "The original sprayer lost its liquid effect: " + subject.Blueprint + "/" + amount + "/" + success + "/" + sprayEffects.Count);
                string liquid = gel.GetName(null);
                string suffix = subject.IsPlayer() ? "you" : subject.the + subject.ShortDisplayName;
                string expected = Pick(amount + " 特拉姆" + liquid + "喷了" + (subject.IsPlayer() ? "你" : npcName) + "一身。",
                    amount + (amount == 1 ? " dram of " : " drams of ") + liquid + " discharges all over " + suffix + ".");
                Check(visible ? stepOutput.SequenceEqual(new[] { ("log", expected, true) }) : stepOutput.Count == 0,
                    "The sprayer changed its observed output or visibility: " + string.Join(" / ", stepOutput));
            }
            stepOutput.Clear();
            device.Amount = "0";
            Check(!device.CheckFireSuppression(player) && sprayEffects.Count == 3 && stepOutput.Count == 0,
                "Zero liquid triggered the original device.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            liquidRegistry.SetValue(null, priorLiquids);
            player.Physics.Temperature = playerTemperature;
            stepOutput.Clear();
            sprayEffects.Clear();
        }
        System.Console.WriteLine("Equipment notices: stock display sites, original projector access and interaction channels, suppression amounts and visibility.");
    }

    private static GameObject curioSample;
    private static int curioSamples, curioRetired;

    private static bool MakeCurioSample(string Blueprint, ref GameObject __result)
    {
        Check(Blueprint == "Fixture Summon", "Curio changed its original creature blueprint.");
        curioSamples++;
        __result = curioSample;
        return false;
    }

    private static bool RetireCurioSample(GameObject __instance, ref bool __result)
    {
        if (__instance != curioSample)
            return true;
        curioRetired++;
        __result = true;
        return false;
    }

    private static void VerifySummoningCurio(bool chinese)
    {
        const string popupContext = "SummoningCurio ActivateCurio Popup";
        const string popup = "You activate the curio and toss it on the ground. It erupts into a throng of tiny polygons, which amalgamate into a fully formed =creature.displayNameOnlyDirect|strip=.";
        var fixture = new Harmony("qud.zh.curio-fixture");
        var factory = AccessTools.Field(typeof(GameObjectFactory), "_Factory");
        object previous = factory.GetValue(null);
        void Bind(MethodBase method, string prefix) => fixture.Patch(method,
            prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), prefix)));
        try
        {
            factory.SetValue(null, Blank<GameObjectFactory>());
            Bind(AccessTools.Method(typeof(GameObjectFactory), nameof(GameObjectFactory.CreateSampleObject),
                new[] { typeof(string), typeof(Action<GameObject>) }), nameof(MakeCurioSample));
            Bind(AccessTools.Method(typeof(GameObject), nameof(GameObject.Obliterate)), nameof(RetireCurioSample));
            var producer = AccessTools.DeclaredMethod(typeof(SummoningCurio), nameof(SummoningCurio.HandleEvent), new[] { typeof(InventoryActionEvent) });
            var selection = AccessTools.Field(typeof(SummoningCurio), nameof(SummoningCurio.TargetLabelCache));
            var code = PatchProcessor.GetOriginalInstructions(producer);
            Check(code.Any(op => op.LoadsField(selection)) && code.Any(op => op.LoadsConstant(popupContext))
                && code.Any(op => op.LoadsConstant(popup)) && code.Any(op => op.Calls(AccessTools.Method(typeof(Popup), nameof(Popup.Show)))),
                "The original summoning picker or activation popup stopped using its stock fields.");
            foreach (var (name, known) in new[] { (chinese ? "咬颚兽" : "snapjaw", true), ("Custom creature", false) })
            {
                string raw = "{{G|" + name + "}}" + (known && chinese ? "〔本轮〕" : "");
                curioSample = new GameObject { Render = new Render { DisplayName = raw } };
                GC.SuppressFinalize(curioSample);
                curioSample.SetBlueprint(new GameObjectBlueprint { Name = "Fixture Summon", Tags = new Dictionary<string, string>() });
                curioRetired = curioSamples = 0;
                var curio = new SummoningCurio { Creature = "Fixture Summon" };
                curio.ResolveNames();
                curio.ResolveNames();
                string rules = chinese ? "制造出" + name + "，并改造其认知，使其对你抱有好感。" + StatusMark
                    : "Fabricates one " + name + ", cognitively altered to like you.";
                string title = chinese ? "制造" + name + StatusMark : "Fabricate " + name;
                var description = new GetShortDescriptionEvent();
                curio.HandleEvent(description);
                Check(curioSamples == 1 && curioRetired == 1 && curio.TargetLabelCache == title && curio.RulesPostfixCache == rules
                    && description.Postfix.ToString().Contains(rules) && curio.Creature == "Fixture Summon"
                    && curioSample.Render.DisplayName == raw, "Curio lost its creature display, inspection rule or cached target title.");
                string announcement = Strings._T(popupContext, popup).SetArgument("creature", curioSample).ToString();
                string expected = chinese ? "你启动奇物，把它扔到地上。它迸散成无数细小的多边形，聚合成" + name + "的完整形体。" + StatusMark
                    : popup.Replace("=creature.displayNameOnlyDirect|strip=", name);
                Check(announcement == expected, "The original summoning popup template lost its name: " + announcement);
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            factory.SetValue(null, previous);
            curioSample = null;
        }
        Console.WriteLine("Summoning curio: original preview cache, inspection rule, target caption and completion template verified.");
    }

    private sealed class SharedObservationFixture : JournalObservation
    {
        public override void Reveal(string learnedFrom = null, bool silent = false)
        {
            Revealed = true;
            LearnedFrom = learnedFrom;
        }
    }

    private static (string Message, bool SayYouDied) consumedPopup;
    private static string consumedJournal;
    private static bool consumedRecovered;

    private static bool SkipConsumedUi() => false;

    private static bool CaptureConsumedPopup(string message, bool SayYouDied, ref bool __result)
    {
        consumedPopup = (message, SayYouDied);
        __result = consumedRecovered;
        return false;
    }

    private static bool CaptureConsumedJournal(string text)
    {
        Check(consumedJournal == null, "Consumption added an extra accomplishment.");
        consumedJournal = text;
        return false;
    }

    private static void VerifyLiquidDeathDisplays(bool chinese, XRLCore core)
    {
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        var special = AccessTools.TypeByName(ns + "SpecialDeathText");
        var die = AccessTools.Method(special, "DieWithDisplay");
        var transmutation = AccessTools.Method(AccessTools.TypeByName(ns + "GlitchTransformationNoticePatch"), "Render");
        var originalDie = AccessTools.Method(typeof(GameObject), nameof(GameObject.Die));
        var transmuteMethod = AccessTools.Method(typeof(Transmutation), nameof(Transmutation.TransmuteObject));
        var body = PatchProcessor.GetCurrentInstructions(transmuteMethod);
        int site = body.FindIndex(op => op.Calls(die));
        Check(body.Count(op => op.Calls(die)) == 1 && site > 0 && body[site - 1].Calls(transmutation),
            "Typed display did not bind to the original transmutation death call.");
        var freeze = PatchProcessor.GetCurrentInstructions(
            AccessTools.Method(typeof(LiquidVolume), nameof(LiquidVolume.HandleEvent), new[] { typeof(FrozeEvent) }));
        int freezeReason = freeze.FindIndex(op => op.LoadsConstant("You froze."));
        Check(freezeReason >= 0 && freeze.Skip(freezeReason + 1).Take(25).Any(op => op.Calls(originalDie)),
            "The original freeze event no longer submits the existing scoped death reason.");
        var previous = core.Game;
        var score = AccessTools.Method(typeof(XRLCore), nameof(XRLCore.ConstructScore),
            new[] { typeof(string), typeof(TextBuilder), typeof(string).MakeByRefType() });
        var fixture = new Harmony("hallelujahjeff.qud.zh.liquid.deaths.fixture");
        void Prefix(MethodBase target, string method)
            => fixture.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), method)) { priority = Priority.Last });
        GameObject Creature(string name)
        {
            var result = new GameObject { Render = new Render { DisplayName = name }, GenderName = "neuter", PronounSetName = "" };
            GC.SuppressFinalize(result);
            result.SetBlueprint(new GameObjectBlueprint { Name = name });
            result.SetIntProperty("ProperNoun", 1);
            return result;
        }
        const string original = "=subject.T= =verb:glitch= into =object.an=.";
        const string localized = "=subject.name=一阵闪烁，变成了=object.name=。";
        const string weapon = "=subject.Does:were= transmuted into =object.a.name=.";
        try
        {
            Prefix(AccessTools.Method(typeof(XRLCore), nameof(XRLCore.RenderBase)), nameof(SkipConsumedUi));
            Prefix(AccessTools.Method(typeof(AchievementInfo), nameof(AchievementInfo.Unlock)), nameof(SkipConsumedUi));
            Prefix(AccessTools.Method(typeof(CheckpointingSystem), nameof(CheckpointingSystem.ShowDeathMessage)), nameof(CaptureConsumedPopup));
            Prefix(AccessTools.Method(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment)), nameof(CaptureConsumedJournal));
            fixture.Patch(score, transpiler: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), nameof(ScoreCauseSlice))) {
                priority = Priority.Last
            });
            foreach (var (template, recover, day) in new[] {
                (original, false, 16), (localized, false, 15), (weapon, false, 16),
                (original, true, 16), (null, false, 16), (null, true, 15), ("Unrelated fixture cause.", false, 16),
            })
            {
                var player = Creature("Traveler");
                var replacement = Creature(chinese ? "{{C|铁箱}}〔本轮〕" : "{{C|iron chest}}");
                core.Game = Blank<XRLGame>();
                core.Game.Player = new GamePlayer { _Body = player };
                core.Game.StringGameState = new Dictionary<string, string>();
                core.Game.IntGameState = new Dictionary<string, int>();
                core.Game.RegisteredEvents = EventRegistry.Get();
                core.Game.Turns = 42;
                core.Game.TimeTicks = Calendar.TurnsPerDay * (long)day;
                core.Game.Running = true;
                core.Game.DeathReason = "Unchanged initial reason.";
                consumedPopup = default;
                consumedJournal = null;
                consumedRecovered = recover;
                bool freezing = template == null;
                bool translated = chinese && (template == null || template.StartsWith("=subject.", StringComparison.Ordinal));
                string raw = freezing ? "You froze." : GameText.VariableReplace(template, player, replacement);
                string display = freezing ? null : (string)transmutation.Invoke(null, new object[] { template, player, replacement });
                string expected = !translated ? raw : freezing ? "你冻死了。" + StatusMark
                    : "你" + (template == weapon ? "变成了" : "一阵闪烁，变成了") + "{{C|铁箱}}。" + StatusMark;
                object[] arguments = { null, null, raw, freezing ? "It @@froze." : null, freezing, null, null, false, false, null, null, null };
                bool died = freezing ? (bool)originalDie.Invoke(player, arguments)
                    : (bool)die.Invoke(null, new object[] { player }.Concat(arguments).Append(display).ToArray());
                Check(died && consumedPopup == (expected, true) && core.Game.Running == recover,
                    "Liquid death changed the checkpoint branch, popup, or arguments: " + consumedPopup);
                Check(recover ? core.Game.DeathReason == "Unchanged initial reason." : ReferenceEquals(raw, core.Game.DeathReason),
                    "Liquid death replaced the original saved cause.");
                string date = Calendar.GetMonth() + "月" + (day == 15 ? "的" + Strings._S("Calendar Day 15", "Ides") : day + "日");
                string legacy = "On the " + Calendar.GetDay() + " of " + Calendar.GetMonth() + ", "
                    + char.ToLower(raw[0]) + raw[1..].Replace("!", ".");
                Check(recover ? consumedJournal == null : consumedJournal == (translated ? date + "，" + expected : legacy),
                    "Liquid death lost the original date or retained an inner marker: " + consumedJournal);
                if (!recover)
                {
                    using var details = TextBuilder.Get();
                    core.ConstructScore(null, details, out string cause);
                    Check(cause == raw && details.ToString() == expected + "\n",
                        "Liquid death changed the canonical summary cause or missed its displayed cause: " + details);
                    if (!freezing)
                    {
                        core.Game.DeathReason = new string(raw.ToCharArray());
                        Check(AccessTools.Method(special, "Summary").Invoke(null, new object[] { raw }) == null,
                            "A separate cause with the same text inherited the transmutation display.");
                    }
                }
                Check(AccessTools.Field(special, "pending").GetValue(null) == null,
                    "A liquid death retained its pending display after returning.");
            }
            core.Game.Player = new GamePlayer { _Body = Creature("Traveler") };
            core.Game.Running = true;
            foreach (bool logOnly in new[] { false, true })
            {
                string tag = chinese ? "{{Y|绒尾}}" : "{{Y|Fuzz Tail}}";
                var follower = Creature(tag);
                var replacement = Creature(chinese ? "{{C|铁箱}}" : "{{C|iron chest}}");
                follower.Brain = new Brain { ParentObject = follower };
                ((GameObjectReference)AccessTools.Field(typeof(Brain), "LeaderReference").GetValue(follower.Brain)).Object = core.Game.Player._Body;
                if (logOnly)
                    follower.SetIntProperty("NoFollowerDeathPopup", 1);
                string raw = GameText.VariableReplace(original, follower, replacement);
                string display = (string)transmutation.Invoke(null, new object[] { original, follower, replacement });
                stepOutput.Clear();
                lastPopup = null;
                bool died = (bool)die.Invoke(null, new object[] {
                    follower, null, null, raw, null, false, null, null, false, false, "", null, null, display,
                });
                string output = logOnly ? stepOutput.Single().Message : lastPopup;
                Check(died && core.Game.Running && (logOnly ? lastPopup == null : stepOutput.Count == 0)
                    && (chinese ? output == "你的同伴" + tag + "一阵闪烁，变成了{{C|铁箱}}。" + StatusMark
                        : output.StartsWith("Your companion, ", StringComparison.Ordinal) && output.Contains("iron chest")),
                    "A liquid companion death changed its channel, name, or transformed result: " + output);
            }
        }
        finally
        {
            core.Game = previous;
            fixture.UnpatchAll(fixture.Id);
            consumedPopup = default;
            consumedJournal = null;
            consumedRecovered = false;
            lastPopup = null;
            stepOutput.Clear();
        }
        Console.WriteLine("Liquid deaths: transmutation and freezing preserve the stock popup, dated cause, summary, recovery and English fallback.");
    }

    private static void VerifyConsumedDeaths(bool chinese, XRLCore core)
    {
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        var context = AccessTools.TypeByName(ns + "ConsumedDeathContext");
        if (context == null)
            return;
        var die = AccessTools.Method(typeof(GameObject), nameof(GameObject.Die));
        var destroy = AccessTools.Method(typeof(GameObject), nameof(GameObject.Destroy));
        var dated = AccessTools.Method(AccessTools.TypeByName(ns + "PlayerDeathJournalPatch"), "Dated");
        var notice = AccessTools.Method(AccessTools.TypeByName(ns + "CompanionDeathNoticePatch"), "Notice");
        Check(PatchProcessor.GetCurrentInstructions(die).Count(op => op.Calls(dated)) == 1
            && PatchProcessor.GetCurrentInstructions(destroy).Count(op => op.Calls(notice)) == 2,
            "The stock dated or companion death displays are not bound.");

        var previous = core.Game;
        var score = AccessTools.Method(typeof(XRLCore), nameof(XRLCore.ConstructScore),
            new[] { typeof(string), typeof(TextBuilder), typeof(string).MakeByRefType() });
        var fixture = new Harmony("hallelujahjeff.qud.zh.consumed.fixture");
        void Prefix(MethodBase target, string method)
            => fixture.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), method)) { priority = Priority.Last });
        GameObject Creature(string name, int count = 1)
        {
            var obj = new GameObject { Render = new Render { DisplayName = name }, GenderName = "neuter", PronounSetName = "" };
            GC.SuppressFinalize(obj);
            obj.SetBlueprint(new GameObjectBlueprint { Name = name });
            obj.SetIntProperty("ProperNoun", 1);
            if (count > 1)
                obj.Stacker = new Stacker { ParentObject = obj, _StackCount = count };
            return obj;
        }

        try
        {
            Prefix(AccessTools.Method(typeof(XRLCore), nameof(XRLCore.RenderBase)), nameof(SkipConsumedUi));
            Prefix(AccessTools.Method(typeof(AchievementInfo), nameof(AchievementInfo.Unlock)), nameof(SkipConsumedUi));
            Prefix(AccessTools.Method(typeof(CheckpointingSystem), nameof(CheckpointingSystem.ShowDeathMessage)), nameof(CaptureConsumedPopup));
            Prefix(AccessTools.Method(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment)), nameof(CaptureConsumedJournal));
            fixture.Patch(score, transpiler: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), nameof(ScoreCauseSlice))) {
                priority = Priority.Last
            });
            foreach (var (count, recover, day) in new[] { (1, false, 15), (1, false, 16), (2, false, 16), (1, true, 16), (2, true, 16) })
            {
                var player = Creature("Traveler", count);
                var eater = Creature(chinese ? "{{G|巨口蛞蝓}}" : "{{G|Giant Slug}}");
                core.Game = Blank<XRLGame>();
                core.Game.Player = new GamePlayer { _Body = player };
                core.Game.StringGameState = new Dictionary<string, string>();
                core.Game.IntGameState = new Dictionary<string, int>();
                core.Game.RegisteredEvents = EventRegistry.Get();
                core.Game.Turns = 42;
                core.Game.TimeTicks = Calendar.TurnsPerDay * (long)day;
                core.Game.Running = true;
                core.Game.DeathReason = "Unchanged initial reason.";
                consumedPopup = default;
                consumedJournal = null;
                consumedRecovered = recover;
                string raw = "You were consumed whole by " + eater.an() + ".";
                const string zh = "你被{{G|巨口蛞蝓}}整个吞下了。" + StatusMark;
                new Consumer { ParentObject = eater, SuppressCorpseDrops = false, Message = "" }.Consume(player);
                string display = chinese ? zh : raw;
                string expectedPopup = chinese || count == 1 ? display : "You die! (good job)";
                Check(consumedPopup.Message == expectedPopup
                    && consumedPopup.SayYouDied == (count == 1),
                    "Wrong consumed death popup or original death header: " + consumedPopup);
                Check(core.Game.Running == recover && core.Game.DeathReason == (recover ? "Unchanged initial reason." : raw),
                    "Consumption altered the canonical death reason or checkpoint outcome.");
                string date = Calendar.GetMonth() + (day == 15 ? "的" + Strings._S("Calendar Day 15", "Ides") : day + "日");
                if (chinese && count == 1 && !recover)
                {
                    string rawDay = day == 15 ? Strings._S("Calendar Day 15", "Ides") : day.ToString();
                    string reviewed = "=month==day|reviewZhDateSuffix=".StartReplace()
                        .SetArgument("month", Calendar.GetMonth()).SetArgument("day", rawDay).ToString();
                    Check(reviewed == date, "The bundled date extension changed the original day: " + reviewed);
                }
                Check(count == 2 || recover ? consumedJournal == null
                    : chinese ? consumedJournal == date + "，" + zh
                    : consumedJournal == "On the " + Calendar.GetDay() + " of " + Calendar.GetMonth() + ", y" + raw.Substring(1),
                    "Wrong consumed death date or journal branch: " + consumedJournal);
                if (!recover)
                {
                    using var details = TextBuilder.Get();
                    core.ConstructScore(null, details, out string cause);
                    Check(cause == raw && ColorUtility.StripFormatting(details.ToString()) == ColorUtility.StripFormatting(display) + "\n",
                        "End summary changed its canonical cause or lost the consumption display: " + details);
                }
                Check(AccessTools.Field(context, "Current").GetValue(null) == null, "Consumption leaked into a later death.");
            }

            core.Game.Player = new GamePlayer { _Body = Creature("Traveler") };
            core.Game.Running = true;
            var consumer = new Consumer {
                ParentObject = Creature(chinese ? "{{G|巨口蛞蝓}}" : "{{G|Giant Slug}}"),
                SuppressCorpseDrops = false, Message = ""
            };
            foreach (bool logOnly in new[] { false, true })
            {
                var follower = Creature(chinese ? "{{Y|绒尾}}" : "{{Y|Fuzz Tail}}", 2);
                follower.Brain = new Brain { ParentObject = follower };
                var leader = (GameObjectReference)AccessTools.Field(typeof(Brain), "LeaderReference").GetValue(follower.Brain);
                leader.Object = core.Game.Player._Body;
                if (logOnly)
                    follower.SetIntProperty("NoFollowerDeathPopup", 1);
                stepOutput.Clear();
                lastPopup = null;
                consumer.Consume(follower);
                string message = logOnly ? stepOutput.Single().Message : lastPopup;
                Check(chinese ? message == "你的同伴{{Y|绒尾}}被{{G|巨口蛞蝓}}整个吞下了。" + StatusMark
                        : message.StartsWith("Your companion, ") && message.Contains("consumed whole by "),
                    "Companion consumption lost its name, cause or original channel: " + message);
                Check(core.Game.Running && (logOnly ? lastPopup == null : stepOutput.Count == 0),
                    "Companion consumption changed the channel or stopped the game.");
            }
            consumedPopup = default;
            CheckpointingSystem.ShowDeathMessage("Unrelated death fixture.");
            Check(consumedPopup.Message == "Unrelated death fixture.", "The consumed frame leaked into an unrelated death.");
        }
        finally
        {
            core.Game = previous;
            fixture.UnpatchAll(fixture.Id);
        }
        System.Console.WriteLine("Consumed deaths: player normal/stacked routes, checkpoint recovery, canonical cause, journal, score and companion channels.");
    }

    private static HistoricEvent sharedSultanEvent;

    private static bool CaptureSultanReveal(HistoricEvent __instance)
    {
        sharedSultanEvent = __instance;
        return false;
    }

    private static GameObject gossipFixtureItem;
    private static int gossipFixtureDisposals;

    private static bool GossipFixtureFactions(ref List<string> __result)
    {
        __result = new List<string>();
        return false;
    }

    private static bool GossipFixturePick(string Parent, ref string __result)
    {
        Check(Parent == "Item", "Gossip selected from a different item population.");
        __result = "Gossip fixture";
        return false;
    }

    private static bool GossipFixtureCreate(string Blueprint, ref GameObject __result)
    {
        if (Blueprint != "Gossip fixture")
            return true;
        __result = gossipFixtureItem;
        return false;
    }

    private static bool GossipFixtureDestroy(GameObject __instance, ref bool __result)
    {
        if (__instance != gossipFixtureItem)
            return true;
        gossipFixtureDisposals++;
        __result = true;
        return false;
    }

    private static void VerifyGeneratedGossip(bool chinese, string auditDirectory)
    {
        var oldCore = XRLCore.Core;
        var oldRng = (Stat.Rnd, Stat.Rand, Stat.Rnd4);
        var oldGenders = Gender.Genders;
        var oldNeuter = Gender.DefaultNeuter;
        var core = Blank<XRLCore>();
        var game = core.Game = Blank<XRLGame>();
        game.Player = new GamePlayer();
        var fixture = new Harmony("hallelujahjeff.qud.zh.gossip.fixture");
        var source = HistoricSpice.root;
        var active = chinese ? source["nativeTemplateReview"] : source;
        var stories = (JArray)active["gossip"]["twoFaction"];
        var group = (JArray)active["commonPhrases"]["group"];
        var people = (JArray)active["commonPhrases"]["someone"];
        Check((stories.Count, group.Count, people.Count) == (27, 7, 19), "The original gossip pool sizes changed.");
        string first = chinese ? "{{C|苇族}}" : "{{C|Reed Folk}}";
        string second = chinese ? "{{M|盐族}}" : "{{M|Salt Folk}}";
        var audit = new List<string> { "Pool,Index,Display" };
        static string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
        string Expected(int index, string actor, string other)
            => ((string)stories[index]).StartReplace().SetArgument("item", gossipFixtureItem, true)
                .SetArgument("f1", actor).SetArgument("f2", other).ToString() + (chinese ? StatusMark : "");
        void Patch(MethodBase target, string prefix)
            => fixture.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), prefix)));
        void Reset(int seed)
        {
            Stat.Rnd = new Random(seed * 53 + 42);
            Stat.Rand = new Random(seed * 79 + 911);
            Stat.Rnd4 = new Random(seed + 19);
            game.sultanHistory = new History(0, new Random(seed));
        }
        (int, int, int, int) Next() => (Stat.Rnd.Next(), Stat.Rand.Next(), Stat.Rnd4.Next(), game.sultanHistory.r.Next());
        void Record(string pool, int index, string display)
            => audit.Add(string.Join(",", pool, index.ToString(), Csv(display)));
        try
        {
            XRLCore.Core = core;
            Gender.Genders = new StringMap<Gender> { ["neuter"] = Gender.DefaultNeuter = new Gender("neuter") };
            gossipFixtureItem = new GameObject { GenderName = "neuter",
                Render = new Render { DisplayName = chinese ? "{{Y|石匣}}〔本轮〕" : "{{Y|stone chest}}" } };
            GC.SuppressFinalize(gossipFixtureItem);
            gossipFixtureItem.SetBlueprint(new GameObjectBlueprint { Name = "Gossip fixture", Tags = new Dictionary<string, string>() });
            Patch(AccessTools.Method(typeof(Factions), nameof(Factions.GetFactionNames)), nameof(GossipFixtureFactions));
            Patch(AccessTools.Method(typeof(EncountersAPI), nameof(EncountersAPI.GetARandomDescendantOf)), nameof(GossipFixturePick));
            Patch(AccessTools.Method(typeof(GameObject), nameof(GameObject.Create), new[] { typeof(string) }), nameof(GossipFixtureCreate));
            Patch(AccessTools.Method(typeof(GameObject), nameof(GameObject.Destroy)), nameof(GossipFixtureDestroy));
            var seen = new HashSet<int>();
            for (int seed = 0; seed < 1024 && seen.Count < stories.Count; seed++)
            {
                Reset(seed);
                int index = game.sultanHistory.r.Next(0, stories.Count);
                if (!seen.Add(index))
                    continue;
                var next = Next();
                Reset(seed);
                gossipFixtureDisposals = 0;
                string actual = Gossip.GenerateGossip_TwoFactions(first, second);
                Check(actual == Expected(index, first, second) && Next() == next && gossipFixtureDisposals == 2,
                    "Wrong native two-faction gossip or RNG at " + index + ": " + actual);
                if (chinese && index is 0 or 1)
                    Check(actual.Contains("石匣") && !actual.Contains("〔本轮〕") && !actual.Contains("{{Y|"), "A rumor leaked an item marker or color: " + actual);
                if (chinese && index == 23)
                    Check(actual.Contains("代表" + second + "一位首领的塑像"), "The reviewed effigy phrase was skipped.");
                Record("gossip.twoFaction", index, actual);
            }
            Check(seen.Count == stories.Count, "Some two-faction stories never ran.");
            var fragments = new HashSet<(bool Group, int Index)>();
            for (int seed = 0; seed < 1024 && fragments.Count < group.Count + people.Count; seed++)
            {
                Reset(seed);
                bool chooseGroup = 50.in100();
                var pool = chooseGroup ? group : people;
                int index = game.sultanHistory.r.Next(0, pool.Count);
                if (!fragments.Add((chooseGroup, index)))
                    continue;
                int story = game.sultanHistory.r.Next(0, stories.Count);
                var next = Next();
                string fragment = (chooseGroup ? chinese ? "某个" : "some " : "") + (string)pool[index];
                string expected = chooseGroup ? Expected(story, first, fragment) : Expected(story, fragment, first);
                Reset(seed);
                string actual = Gossip.GenerateGossip_OneFaction(first);
                Check(actual == expected && Next() == next, "Wrong native anonymous faction or RNG: " + actual);
                if (chinese && !chooseGroup && index is 1 or 9 or 11 or 18)
                    Check(actual.StartsWith("某个人", StringComparison.Ordinal), "A reviewed anonymous actor was skipped: " + actual);
                Record(chooseGroup ? "commonPhrases.group" : "commonPhrases.someone", index, actual);
            }
            Check(fragments.Count == group.Count + people.Count, "Some one-faction fragments never ran.");
            File.WriteAllLines(Path.Combine(auditDirectory, "harmony-gossip-pools-" + (chinese ? "zh" : "en") + ".csv"), audit);
            System.Console.WriteLine("Faction gossip: 27 stories and 26 anonymous actors rendered through the original generators and matched RNG draws.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            gossipFixtureItem = null;
            Gender.Genders = oldGenders;
            Gender.DefaultNeuter = oldNeuter;
            (Stat.Rnd, Stat.Rand, Stat.Rnd4) = oldRng;
            XRLCore.Core = oldCore;
        }
    }

    private static void VerifyGossipSharing(bool chinese, string auditDirectory)
    {
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        var patch = AccessTools.TypeByName(ns + "SecretSharingDisplayPatch");
        if (patch == null)
            return;
        var reveal = AccessTools.Method(typeof(WaterRitualBuySecret), nameof(WaterRitualBuySecret.RevealEntry));
        Check(PatchProcessor.GetCurrentInstructions(reveal).Count(op => op.Calls(AccessTools.Method(patch, "Render"))) == 4,
            "The original water ritual popups did not bind.");
        var priorCore = XRLCore.Core;
        var priorSpeaker = ConversationUI.Speaker;
        var priorGender = Gender.Genders;
        var oldDefault = Gender.DefaultNeuter;
        var oldRandom = Stat.Rnd4;
        var ritualRecord = AccessTools.Field(typeof(WaterRitual), "_Record");
        var ritualFaction = AccessTools.Field(typeof(WaterRitual), "_RecordFaction");
        var oldRecord = ritualRecord.GetValue(null);
        var oldFaction = ritualFaction.GetValue(null);
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.Player = new GamePlayer();
        core.Game.StringGameState = new Dictionary<string, string>();
        core.Game.IntGameState = new Dictionary<string, int>();
        var speaker = new GameObject { Render = new Render { DisplayName = "{{G|旅人}}" }, GenderName = "neuter", PronounSetName = "" };
        GC.SuppressFinalize(speaker);
        speaker.SetBlueprint(new GameObjectBlueprint { Name = "Ritual speaker fixture" });
        speaker.SetIntProperty("ProperNoun", 1);
        Gender.Genders = new StringMap<Gender> { ["neuter"] = Gender.DefaultNeuter = new Gender("neuter") };
        ConversationUI.Speaker = speaker;
        XRLCore.Core = core;
        var record = new WaterRitualRecord { secretsRemaining = 1 };
        ritualRecord.SetValue(null, record);
        var faction = new Faction("RitualProbe", Visibility: false, DisplayName: "旅族");
        ritualFaction.SetValue(null, faction);
        var fixture = new Harmony("hallelujahjeff.qud.zh.ritual.fixture");
        const string query = "<spice.gossip.leadIns.!random>";
        const string raw = "Qud was once called Salum.";
        string content = Strings._S("Journal - Observations", raw);
        Check(content == (chinese ? "卡德曾被称为萨卢姆。" : raw), "Missing existing stock observation.");
        var all = new HashSet<string>();
        var openings = new List<string> { "Pool,Index,Display" };
        var leadIns = ((JArray)HistoricSpice.root["gossip"]["leadIns"]).Select(token => (string)token).ToList();
        try
        {
            for (int seed = 0; all.Count < 5 && seed < 200; seed++)
            {
                var baseline = new History(0, new Random(seed));
                Stat.Rnd4 = new Random(seed);
                string lead = HistoricStringExpander.ExpandString(query, null, baseline);
                int next = Stat.Rnd4.Next();
                if (!all.Add(lead))
                    continue;
                core.Game.sultanHistory = new History(0, new Random(seed));
                Stat.Rnd4 = new Random(seed);
                var note = new SharedObservationFixture { Text = content, RevealText = content };
                note.Attributes.Add("gossip");
                record.secretsRemaining = 1;
                lastPopup = null;
                new WaterRitualBuySecret().RevealEntry(note);
                string quote = !lead.EndsWith('?') && !lead.EndsWith('.') ? XRL.Language.Grammar.InitLower(content) : content;
                string zh = Strings._S("QudL10n.RightPanelLog.GossipLeadIn", lead);
                Check(chinese ? lastPopup == "{{G|旅人}}向你分享了一些传闻。\n\n「" + zh + content + "」" + StatusMark
                        : lastPopup.EndsWith(" some gossip with you.\n\n\"" + lead + " " + quote + "\"", StringComparison.Ordinal),
                    "The water ritual lost its opening, speaker or exact quote: " + lastPopup);
                Check(note.Revealed && note.Attributes.Contains(faction.NoBuySecretString) && record.secretsRemaining == 0
                    && Stat.Rnd4.Next() == next && note.Text == content,
                    "Sharing changed the rumor, reveal flags, price count or original random draw.");
                openings.Add("gossip.leadIns," + leadIns.IndexOf(lead) + ",\"" + lastPopup.Replace("\"", "\"\"") + "\"");
            }
            Check(all.Count == 5, "Only some actual gossip openings were covered.");
            var remark = new SharedObservationFixture { Text = "A neutral remark." };
            lastPopup = null;
            record.secretsRemaining = 1;
            new WaterRitualBuySecret().RevealEntry(remark);
            Check(chinese ? lastPopup == "{{G|旅人}}向你分享了一些传闻。" + StatusMark
                : lastPopup.EndsWith(" some gossip with you.", StringComparison.Ordinal), "Unquoted gossip lost its display.");

            var historyEvent = new HistoricEvent { id = 1000 };
            string gospel = chinese ? "{{W|苏丹带回了石筹。}}" + StatusMark : "{{W|The sultan brought back the stone.}}";
            historyEvent.SetEventProperty("gospel", gospel);
            core.Game.sultanHistory.AddEvent(historyEvent);
            fixture.Patch(AccessTools.Method(typeof(HistoricEvent), nameof(HistoricEvent.Reveal)),
                prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), nameof(CaptureSultanReveal))));
            var map = new JournalMapNote { ID = "original-map-id", Text = "unknown", Category = "Settlements", Revealed = true };
            var place = AccessTools.Method(AccessTools.TypeByName(ns + "PlaceText"), "RememberMissing");
            place.Invoke(null, new object[] { map.ID, new HistoricEntitySnapshot(), "name", "Village" });
            foreach (var (note, zh, en) in new (IBaseJournalEntry, string, string)[] {
                (new JournalRecipeNote { Revealed = true }, "向你分享了一份食谱。", " a recipe with you."),
                (map, "告诉了你未知地名的位置。", " the location of unknown."),
                (new JournalSultanNote { EventID = historyEvent.id, Revealed = true },
                    "向你讲述了一位苏丹的生平轶事。\n\n「{{W|苏丹带回了石筹。}}」",
                    " an event from the life of a sultan with you.\n\n\"" + gospel + "\""),
            })
            {
                lastPopup = null;
                record.secretsRemaining = 1;
                new WaterRitualBuySecret().RevealEntry(note);
                Check(chinese ? lastPopup == "{{G|旅人}}" + zh + StatusMark : lastPopup.EndsWith(en, StringComparison.Ordinal),
                    "A stock ritual branch lost its original detail or localized frame: " + lastPopup);
                Check(note.Revealed && note.Attributes.Contains(faction.NoBuySecretString) && record.secretsRemaining == 0,
                    "Sharing a known recipe, map or event changed its flags or cost.");
            }
            Check(sharedSultanEvent == historyEvent && map.Text == "unknown" && map.ID == "original-map-id",
                "The original ritual changed the event reveal or the map identity.");
        }
        finally
        {
            sharedSultanEvent = null;
            fixture.UnpatchAll(fixture.Id);
            ritualRecord.SetValue(null, oldRecord);
            ritualFaction.SetValue(null, oldFaction);
            Gender.Genders = priorGender;
            Gender.DefaultNeuter = oldDefault;
            Stat.Rnd4 = oldRandom;
            ConversationUI.Speaker = priorSpeaker;
            XRLCore.Core = priorCore;
        }
        File.WriteAllLines(Path.Combine(auditDirectory, "harmony-gossip-openings-" + (chinese ? "zh" : "en") + ".csv"), openings);
        System.Console.WriteLine("Remaining notices: stock water ritual popups, five gossip lead-ins, reveal flags, and original RNG verified.");
    }
}
