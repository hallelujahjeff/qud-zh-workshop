using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Xml.Linq;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using Qud.API;
using XRL;
using XRL.Core;
using XRL.Rules;
using XRL.UI;
using XRL.World;
using XRL.World.AI;
using XRL.World.Anatomy;
using XRL.World.Conversations;
using XRL.World.Conversations.Parts;
using XRL.World.Effects;
using XRL.World.Parts;
using XRL.World.Parts.Mutation;
using XRL.World.Text;

internal static partial class QuestPreviewProbe
{
    private static GameObject creatureNoticeActor;
    private static GameObject temperatureReference;
    private static GameObject creatureNoticeLoot;
    private static Zone creatureNoticeZone;
    private static readonly List<GameObject> creatureDestroyed = new List<GameObject>();
    private static readonly List<GameObject> creaturePlaced = new List<GameObject>();
    private static string expectedNestBlueprint;
    private static LiquidVolume eitherOrLiquid;
    private static int eitherOrBooms;
    private static Queue<GameObject> belchSpawns;
    private static bool belchHostile;
    private static int belchEnergy;
    private static List<Cell> belchSelection;
    private static string belchPickerTitle;
    private static bool latchTargetResists;

    private static bool CaptureInitialLatchSave(string Vs, ref bool __result)
    {
        if (Vs != "LatchOn Initial Grab Restraint")
            return true;
        __result = latchTargetResists;
        return false;
    }

    private sealed class FixtureBelcher : Belcher
    {
        public override int GetRadius() => 2;
        public override int GetNumber(int Level) => belchSpawns.Count;
        public override string GetBelchObject() => "Belch spawn fixture";
    }

    private static bool CreateBelchSpawn(string Blueprint, ref GameObject __result)
    {
        Check(Blueprint == "Belch spawn fixture", "Wrong stock belch blueprint.");
        __result = belchSpawns.Dequeue();
        return false;
    }

    private static bool AllowBelchLineOfSight(ref bool __result) { __result = true; return false; }
    private static bool FixtureBelchLevel(ref int __result) { __result = 1; return false; }
    private static bool FixtureBelchHostility(ref bool __result) { __result = belchHostile; return false; }
    private static bool FixtureBelchPicker(string __4, ref List<Cell> __result)
    {
        belchPickerTitle = __4;
        __result = belchSelection;
        return false;
    }
    private static bool CaptureBelchEnergy(int Amount, string Type, ref bool __result)
    {
        Check(Type == "Physical Mutation Belch Urchin", "Wrong stock belch energy type.");
        belchEnergy += Amount;
        __result = true;
        return false;
    }

    private static void VerifyBelchNotice(bool chinese, GameObject player, Zone zone)
    {
        var cast = AccessTools.DeclaredMethod(typeof(Belcher), nameof(Belcher.Cast));
        var calls = PatchProcessor.GetCurrentInstructions(cast);
        foreach (string adapter in new[] { "Present", "Picker" })
            Check(calls.Count(op => op.Calls(AccessTools.DeclaredMethod(typeof(BelchNoticePatch), adapter))) == 1,
                "Wrong stock belch display binding: " + adapter);
        const string rangeSite = "PANEL-0600CA58-010B";
        var numericRange = NumericNoticePatch.VerifiedRules.Single(rule => rule.Site == rangeSite);
        Check(calls.Where((op, index) => op.LoadsConstant(rangeSite) && index + 1 < calls.Count
            && calls[index + 1].Calls(NumericNoticePatch.Adapter(numericRange))).Count() == 1,
            "The stock belch range message lost its verified numeric binding.");
        var fixture = new Harmony("hallelujahjeff.qud.zh.belch.fixture");
        void Prefix(MethodBase method, string name) => fixture.Patch(method, prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), name)));
        GameObject Create(string id, string name, Cell cell = null)
        {
            var obj = CookbookObject(id, name);
            obj.GenderName = "neuter";
            obj.Physics = new Physics { ParentObject = obj, _CurrentCell = cell };
            return obj;
        }
        var caster = Create("Hostile belcher fixture", chinese ? "{{Y|吐猬鱼}}" : "{{Y|belcher}}", zone.GetCell(8, 8));
        var urchin = Create("Urchin fixture", chinese ? "{{G|海胆}}〔本轮〕" : "{{G|urchin}}");
        var otherUrchin = Create("Other urchin fixture", urchin.Render.DisplayName);
        var horned = Create("Horned urchin fixture", chinese ? "{{R|角海胆}}" : "{{R|horned urchin}}");
        var priorRnd = Stat.Rnd;
        var priorVisibility = visibleNarrationFixture;
        try
        {
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.Create), new[] { typeof(string) }), nameof(CreateBelchSpawn));
            Prefix(AccessTools.PropertyGetter(typeof(BaseMutation), nameof(BaseMutation.Level)), nameof(FixtureBelchLevel));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.HasLOSTo), new[] { typeof(Cell), typeof(bool),
                typeof(bool), typeof(bool), typeof(bool), typeof(Predicate<Cell>) }), nameof(AllowBelchLineOfSight));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.IsHostileTowards)), nameof(FixtureBelchHostility));
            Prefix(AccessTools.DeclaredMethod(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.PickBurst),
                new[] { typeof(int), typeof(int), typeof(bool), typeof(AllowVis), typeof(string) }), nameof(FixtureBelchPicker));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.UseEnergy),
                new[] { typeof(int), typeof(string), typeof(string), typeof(int?), typeof(bool) }), nameof(CaptureBelchEnergy));
            Prefix(AccessTools.Method(typeof(Cell), nameof(Cell.AddObject), new[] { typeof(GameObject), typeof(bool), typeof(bool),
                typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(string), typeof(string),
                typeof(GameObject), typeof(GameObject), typeof(GameObject), typeof(GameObject), typeof(List<GameObject>), typeof(IEvent) }),
                nameof(PlaceConfiguredGas));
            Stat.Rnd = new Random(17);
            var castFixture = new FixtureBelcher { Level = 1, SpawnEvent = null };
            void Run(GameObject actor, bool hostile, string adverb, params GameObject[] spawns)
            {
                belchHostile = hostile;
                castFixture.ParentObject = visibleNarrationFixture = actor;
                castFixture.BelchAdverb = adverb;
                belchSpawns = new Queue<GameObject>(spawns);
                configuredGasMoves.Clear();
                stepOutput.Clear();
                belchEnergy = 0;
                Check(Belcher.Cast(castFixture, doEffect: false, self: true) && belchSpawns.Count == 0
                    && configuredGasMoves.SequenceEqual(spawns) && belchEnergy == 1000 && stepOutput.Count == 1,
                    "Stock belch changed energy, spawn count, spawn order or log count: " + string.Join(" / ", stepOutput));
            }
            Run(player, false, null, urchin);
            string friendly = stepOutput[0].Message;
            Check(friendly == (chinese ? "你喷出了1只{{G|海胆}}。" + StatusMark : "You  belch forth an {{G|urchin}}."),
                "Wrong singular belch notice: " + friendly);
            Run(caster, true, null, urchin, otherUrchin, horned);
            string hostile = stepOutput[0].Message;
            Check(chinese ? hostile == "{{Y|吐猬鱼}}喷出了2只{{G|海胆}}、1只{{R|角海胆}}！" + StatusMark
                : hostile.Contains("belches forth") && hostile.Contains("two") && hostile.Contains("{{R|horned urchin}}") && hostile.EndsWith("!"),
                "Wrong hostile grouped belch notice: " + hostile);
            Run(player, false, "noisily", urchin);
            Check(stepOutput[0].Message.Contains("noisily") && !stepOutput[0].Message.Contains(StatusMark),
                "A custom adverb no longer falls back to the original sentence.");
            Check(castFixture.BelchVerb == "belch" && castFixture.BelchPreposition == "forth",
                "The original belch configuration changed.");
            castFixture.EventKey = "CommandBelchUrchins";
            castFixture.CommandName = "Belch Urchins";
            belchEnergy = 0;
            belchSelection = new List<Cell> { zone.GetCell(79, 24) };
            lastPopup = null;
            int range = castFixture.GetRange(castFixture.Level);
            Check(!Belcher.Cast(castFixture, doEffect: false) && belchEnergy == 0
                && belchPickerTitle == (chinese ? "吐出海胆" : "Belch Urchins")
                && lastPopup == (chinese ? $"目标太远了！（最远可达{range}格）" : $"That is out of range! ({range} squares)"),
                "The stock belch picker or range rejection lost its localized text or consumed energy.");
            Console.WriteLine("Archived belch targeting: original picker caption and range failure with English fallback.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            Stat.Rnd = priorRnd;
            visibleNarrationFixture = priorVisibility;
            belchSpawns = null;
            belchSelection = null;
            belchPickerTitle = null;
            stepOutput.Clear();
            configuredGasMoves.Clear();
        }
        System.Console.WriteLine("Belch notices: original mixed spawn list, quantity, colored names, hostility, energy and English fallback.");
    }

    private static bool EitherOrFixtureLiquid(LiquidVolume __instance, ref string __result)
    {
        if (__instance != eitherOrLiquid)
            return true;
        __result = "{{C|盐水}}〔本轮〕";
        return false;
    }

    private static bool CaptureEitherOrBoom(PetEitherOr __instance)
    {
        if (__instance.ParentObject != creatureNoticeActor)
            return true;
        eitherOrBooms++;
        return false;
    }

    private static IEnumerable<CodeInstruction> EitherOrTriggerLog(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var instruction in instructions)
        {
            yield return instruction;
            if (instruction.operand is MethodInfo method && method.Name == nameof(IComponent<GameObject>.AddPlayerMessage))
            {
                yield return new CodeInstruction(OpCodes.Ret);
                yield break;
            }
        }
    }

    private static bool CaptureCreatureSound(GameObject __instance) => __instance != creatureNoticeActor;

    private static bool RememberCreatureDestroy(GameObject __instance, ref bool __result)
    {
        if (__instance != creatureNoticeActor)
            return true;
        creatureDestroyed.Add(__instance);
        __result = true;
        return false;
    }

    private static bool TemperatureReference(ref GameObject __result)
    {
        __result = temperatureReference;
        return false;
    }

    private static bool SelectFetchFixture(Zone __instance, ref List<GameObject> __result)
    {
        if (__instance != creatureNoticeZone)
            return true;
        __result = creatureNoticeLoot == null ? new List<GameObject>() : new List<GameObject> { creatureNoticeLoot };
        return false;
    }

    private static bool SelectStepLoot(ref GameObject __result)
    {
        __result = creatureNoticeLoot;
        return false;
    }

    private static bool CaptureFirstSightPopup(string Message)
    {
        lastPopup = Message;
        return false;
    }

    private static bool CreateNestCreature(string Blueprint, ref GameObject __result)
    {
        if (expectedNestBlueprint == null)
            return true;
        Check(Blueprint == expectedNestBlueprint, "Nest chose a different blueprint.");
        __result = creatureNoticeLoot;
        return false;
    }

    private static bool PlaceCreatureFixture(Cell __instance, GameObject Object, ref GameObject __result)
    {
        if (__instance.ParentZone != creatureNoticeZone || Object != creatureNoticeLoot)
            return true;
        creaturePlaced.Add(Object);
        __result = Object;
        return false;
    }

    private static IEnumerable<CodeInstruction> PetResponseSlice(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        int first = code.FindIndex(op => op.LoadsConstant("PetResponse")) - 2;
        int after = code.FindIndex(op => op.LoadsConstant("Petting")) - 2;
        var result = new CodeInstruction(OpCodes.Ldc_I4_1);
        result.labels.AddRange(code[after].labels);
        return code.Skip(first).Take(after - first).Append(result).Append(new CodeInstruction(OpCodes.Ret));
    }

    private static bool fixtureHasPetLimbs;
    private static bool FixturePetMovement(ref bool __result) { __result = true; return false; }
    private static bool FixturePetLimbs(out XRL.World.Anatomy.BodyPart ActorLimb, out XRL.World.Anatomy.BodyPart ObjectLimb, ref bool __result)
    {
        ActorLimb = ObjectLimb = null;
        __result = fixtureHasPetLimbs;
        return false;
    }

    private static void VerifyPetFailures(bool chinese, GameObject player, GameObject creature, string directory)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.pet.failure.fixture");
        void Prefix(MethodBase target, string name)
            => fixture.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), name)) { priority = Priority.First });
        var priorBrain = player.Brain;
        var priorCreatureBrain = creature.Brain;
        var pet = new Pettable { ParentObject = creature };
        feedback = new StatusFeedbackFixture { Actor = player, Visible = true, PopupLogs = true };
        try
        {
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.CanMoveExtremities)), nameof(FixturePetMovement));
            Prefix(AccessTools.Method(typeof(Pettable), nameof(Pettable.TryGetLimbs)), nameof(FixturePetLimbs));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.Fail)), nameof(ContainmentFail));
            Prefix(AccessTools.Method(AccessTools.TypeByName("Extensions"), "ShowFailure", new[] { typeof(GameObject), typeof(string) }), nameof(ContainmentShowFailure));
            player.Brain = new Brain { ParentObject = player };
            using var receipt = new StreamWriter(Path.Combine(directory, "harmony-petting-failures-" + (chinese ? "zh" : "en") + ".jsonl"));
            void Failure(string route, string zh, string en)
            {
                feedback.Failures.Clear();
                int logs = stepOutput.Count;
                Check(!pet.Pet(player) && stepOutput.Count == logs, "A rejected petting action continued to the success path.");
                Check(feedback.Failures.SequenceEqual(new[] { chinese ? zh + StatusMark : en }),
                    "Wrong pet restriction message: " + string.Join(" / ", feedback.Failures));
                receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { route, message = feedback.Failures.Single() }));
            }
            Check(Pettable.CanPet(player, out string reason) && reason == null, "The unblocked stock petting gate changed.");
            player.SetIntProperty("NoPetting", 1);
            Failure("forbidden", "你现在无法抚摸它。", "You cannot do that.");
            player.RemoveIntProperty("NoPetting");
            var brain = player.Brain;
            player.Brain = null;
            Failure("no-brain", "你现在无法抚摸它。", "You cannot do that.");
            player.Brain = brain;
            fixtureHasPetLimbs = false;
            Failure("no-limb", "你没法抚摸对方。", "You lack the means to do that.");
            fixtureHasPetLimbs = true;
            pet.OnlyAllowIfLiked = true;
            creature.Brain = null;
            Failure("unwilling", "{{G|软泥怪}}躲开了你。", creature.Does("shy") + " away from you.");
            Console.WriteLine("Pet restrictions: original prohibition, missing limb and unwilling creature passed.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            player.Brain = priorBrain;
            creature.Brain = priorCreatureBrain;
            player.RemoveIntProperty("NoPetting");
            feedback = null;
        }
    }

    private sealed class GloamingObservation : IBaseJournalEntry
    {
        public override void Reveal(string LearnedFrom = null, bool Silent = false) { this.LearnedFrom = LearnedFrom; Revealed = true; }
    }
    private sealed class GloamingMapNote : JournalMapNote
    {
        public override void Reveal(string LearnedFrom = null, bool Silent = false) { this.LearnedFrom = LearnedFrom; Revealed = true; }
    }
    private static IBaseJournalEntry gloamingFixtureNote;
    private static GameObject gloamingFixtureEmbodied;
    private static int gloamingFixtureActive, gloamingFixtureResummon;

    private static bool FixtureGloamNote(ref IBaseJournalEntry __result) { __result = gloamingFixtureNote; return false; }
    private static bool FixtureGloamCreature(ref GameObject __result) { __result = gloamingFixtureEmbodied; return false; }
    private static bool FixtureGloamMaterialize(string Blueprint, ref GameObject __result)
    {
        Check(Blueprint == gloamingFixtureEmbodied.Blueprint, "Gloaming materialized a different blueprint.");
        __result = gloamingFixtureEmbodied;
        return false;
    }
    private static bool FixtureGloamActive(GameObject __instance)
    {
        if (__instance != gloamingFixtureEmbodied)
            return true;
        gloamingFixtureActive++;
        return false;
    }
    private static bool FixtureGloamResummon(Effect E, ref bool __result)
    {
        if (E is not ResummonGloaming)
            return true;
        gloamingFixtureResummon++;
        __result = true;
        return false;
    }

    private static bool FixtureAskName(GameObject __instance, ref string __result)
    {
        __result = "Probe Name";
        __instance.Render.DisplayName = __result;
        __instance.HasProperName = true;
        return false;
    }

    private static void VerifyCreatureCompanionDisplays(bool chinese, GameObject player, GameObject creature, GameObject embodiment)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.creature.companion.fixture");
        void Prefix(MethodBase target, string name)
            => fixture.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), name)) { priority = Priority.First });
        string Text(string zh, string en) => chinese ? zh + StatusMark : en;
        var priorBrain = creature.Brain;
        var priorCell = creature.Physics._CurrentCell;
        var priorSpeaker = ConversationUI.Speaker;
        var priorRandom = (Stat.Rnd, Stat.Rand, Stat.Rnd4);
        int priorDestroyed = creatureDestroyed.Count;
        string priorName = creature.Render.DisplayName;
        int priorProper = creature.GetIntProperty("ProperNoun");
        gloamingFixtureEmbodied = embodiment;
        gloamingFixtureActive = gloamingFixtureResummon = 0;
        var brain = new Brain { ParentObject = creature };
        creature.Brain = brain;
        try
        {
            Stat.Rnd = new Random(32);
            Stat.Rand = new Random(33);
            Stat.Rnd4 = new Random(34);
            Prefix(AccessTools.Method(typeof(JournalAPI), nameof(JournalAPI.GetRandomUnrevealedNote)), nameof(FixtureGloamNote));
            Prefix(AccessTools.Method(typeof(EncountersAPI), nameof(EncountersAPI.GetACreature)), nameof(FixtureGloamCreature));
            Prefix(AccessTools.Method(typeof(Cell), nameof(Cell.AddObject), new[] {
                typeof(string), typeof(string), typeof(List<GameObject>), typeof(Action<GameObject>), typeof(Action<GameObject>),
            }), nameof(FixtureGloamMaterialize));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.SetActive)), nameof(FixtureGloamActive));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.ApplyEffect), new[] { typeof(Effect), typeof(GameObject) }), nameof(FixtureGloamResummon));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.GiveProperName)), nameof(FixtureAskName));
            string Details()
            {
                var details = new GetShortDescriptionEvent { Object = creature };
                brain.HandleEvent(details);
                return details.Postfix.ToString();
            }
            brain.Hostile = true;
            brain.Passive = true;
            Check(Details() == Text("\n性情：{{r|好斗}}", "\nBase demeanor: {{r|aggressive}}")
                    + Text("\n交战方式：{{g|防御}}", "\nEngagement style: {{g|defensive}}"),
                "The hostile companion description changed its order or colors: " + Details());
            brain.Hostile = false;
            brain.Passive = false;
            brain.Calm = true;
            ((GameObjectReference)AccessTools.Field(typeof(Brain), "LeaderReference").GetValue(brain)).Set(player);
            brain.Kill = new XRL.World.AI.GoalHandlers.Kill { Target = embodiment };
            Check(Details() == Text("\n性情：{{g|温顺}}", "\nBase demeanor: {{g|docile}}")
                    + Text("\n交战方式：{{r|主动进攻}}", "\nEngagement style: {{r|aggressive}}")
                    + Text("\n正在与{{r|{{Y|石筹}}}}交战。", "\nFighting {{r|" + embodiment.an(Stripped: true) + "}}"),
                "The docile attacker description changed its order or target: " + Details());
            brain.Kill = null;
            ((GameObjectReference)AccessTools.Field(typeof(Brain), "LeaderReference").GetValue(brain)).Set((GameObject)null);
            Check(Details() == Text("\n性情：{{g|温顺}}", "\nBase demeanor: {{g|docile}}"),
                "An independent nondefensive creature displayed an engagement style.");

            var gloaming = new PetGloaming { ParentObject = creature, GloamingChance = 100, StopGloamingChance = 100, SecretChance = 0 };
            var entered = Event.New("EnteredCell");
            stepOutput.Clear();
            Check(gloaming.FireEvent(entered) && gloaming.Gloaming == 1 && gloaming.gloamingTarget == embodiment
                && creature.HasEffect<Gleaming>(), "Gloaming did not enter the original effect.");
            Check(stepOutput.Single().Message == Text("{{G|软泥怪}}身上泛起{{K|异界的辉光}}。", creature.Does("start") + " to gleam with an {{K|unearthly light}}."),
                "Wrong Gloaming start line: " + stepOutput.Single().Message);
            stepOutput.Clear();
            Check(gloaming.FireEvent(entered) && stepOutput.Count == 0 && gloaming.visitedZones.Count == 1, "A visited zone triggered Gloaming twice.");
            void NewZone(int position)
                => creature.Physics._CurrentCell = new Zone(6, 6) { ZoneID = "JoppaWorld.10.10." + position + ".1.10" }.GetCell(1, 1);
            NewZone(2);
            Check(gloaming.FireEvent(entered) && gloaming.Gloaming == 0 && !creature.HasEffect<Gleaming>(), "Gloaming did not stop through the original effect.");
            Check(stepOutput.Single().Message == Text("{{G|软泥怪}}不再发光了。", creature.Does("stop") + " gleaming."),
                "Wrong Gloaming stop line: " + stepOutput.Single().Message);
            gloaming.GloamingChance = 0;
            gloaming.SecretChance = 100;
            foreach (bool map in new[] { true, false })
            {
                NewZone(map ? 3 : 4);
                gloamingFixtureNote = map ? new GloamingMapNote() : new GloamingObservation();
                string noteText = chinese ? "一座旧门〔本轮〕" : "A broken gate";
                gloamingFixtureNote.Text = noteText;
                lastPopup = null;
                Check(gloaming.FireEvent(entered) && gloamingFixtureNote.Revealed && gloamingFixtureNote.LearnedFrom == creature.DisplayName,
                    "A Gloaming secret no longer recorded its original source or reveal.");
                string expected = chinese
                    ? "{{G|软泥怪}}拍动双翼，来自万亿个世界的破碎声音乘风汇成一声，揭开了这桩秘闻。\n\n"
                        + (map ? "地点：" : "") + "一座旧门" + StatusMark
                    : creature.Does("beat") + " " + creature.its
                        + " wings, and the shattered voices of a trillion worlds ride the current of air and harmonize into one, revealing the following wisdom:\n\n"
                        + (map ? "The location of " + XRL.Language.Grammar.InitLowerIfArticle(gloamingFixtureNote.Text) : gloamingFixtureNote.Text);
                Check(lastPopup == expected && gloamingFixtureNote.Text == noteText,
                    "The Gloaming note changed its branch, visible text or stored content: " + lastPopup);
            }
            gloaming.Gloaming = 1;
            gloaming.gloamingBlueprint = embodiment.Blueprint;
            int previouslyDestroyed = creatureDestroyed.Count;
            stepOutput.Clear();
            string enTether = creature.Poss("astral tether") + " snaps and " + creature.its + " binal specter substantiates as " + embodiment.an() + ".";
            Check(gloaming.FireEvent(Event.New("ApplyRealityStabilized")) && gloaming.Gloaming == 0
                && creatureDestroyed.Count == previouslyDestroyed + 1 && gloamingFixtureActive == 1 && gloamingFixtureResummon == 1,
                "Gloaming changed the original destruction, materialization or resummon flow.");
            Check(stepOutput.Single().Message == Text("{{G|软泥怪}}的星界系绳断了，与之相伴的幽影化作了{{Y|石筹}}。", enTether),
                "Wrong Gloaming tether line: " + stepOutput.Single().Message);

            ConversationUI.Speaker = creature;
            creature.SetIntProperty("ProperNoun", 0);
            creature.SetStringProperty("TitleIfNamed", "protector of the Stilt");
            Check(new AskName().HandleEvent(new EnteredElementEvent()) && creature.HasProperName && creature.Render.DisplayName == "Probe Name",
                "The original dialogue no longer grants a creature its name.");
            var titles = creature.GetPart<Titles>();
            var builder = DescriptionBuilder.Create();
            titles.HandleEvent(new GetDisplayNameEvent { Object = creature, DB = builder, AsIfKnown = true });
            Check(titles.TitleList == "protector of the Stilt" && builder.Titles.SequenceEqual(new[] { titles.TitleList }),
                "The dialogue title lost its stored identity.");
            builder.AddBase("Probe Name");
            AccessTools.DeclaredMethod(typeof(DescriptionBuilder), "ResolveTitles").Invoke(builder, null);
            Check(builder.ToString().Contains(Text("高跷守护者", "protector of the Stilt")),
                "The dialogue title did not reach the shared display with its original identity.");
            Console.WriteLine("Companion displays: demeanor, target, Gloaming effects, two secret types, materialization and AskName title passed.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            ConversationUI.Speaker = priorSpeaker;
            creature.RemovePart<Titles>();
            creature.RemoveStringProperty("TitleIfNamed");
            creature.Render.DisplayName = priorName;
            creature.SetIntProperty("ProperNoun", priorProper);
            creature.Brain = priorBrain;
            creature.Physics._CurrentCell = priorCell;
            (Stat.Rnd, Stat.Rand, Stat.Rnd4) = priorRandom;
            creatureDestroyed.RemoveRange(priorDestroyed, creatureDestroyed.Count - priorDestroyed);
            gloamingFixtureNote = null;
            gloamingFixtureEmbodied = null;
            stepOutput.Clear();
        }
    }

    private static void VerifyCreatureNotices(bool chinese, XRLCore core, GameObject player, GameObject creature,
        string workshop, string catalog, string stock, string auditDirectory)
    {
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        var text = AccessTools.TypeByName(ns + "CreatureNoticeText");
        if (text == null)
            return;
        var lookup = AccessTools.DeclaredMethod(typeof(LiquidNoticeText), nameof(LiquidNoticeText.Lookup));
        var petPatch = AccessTools.TypeByName(ns + "PetResponseNoticePatch");
        var eitherOrRender = AccessTools.Method(AccessTools.TypeByName(ns + "EitherOrPetNoticePatch"), "Render");
        var eitherOrTrigger = AccessTools.Method(typeof(PetEitherOr), nameof(PetEitherOr.trigger));
        var chatPatch = AccessTools.TypeByName(ns + "ChatSpeechNoticePatch");
        var fetchPatch = AccessTools.TypeByName(ns + "FetchItemNoticePatch");
        var petMethod = AccessTools.Method(typeof(Pettable), nameof(Pettable.Pet));
        var fetchMethod = AccessTools.Method(typeof(Fetches), nameof(Fetches.HandleEvent), new[] { typeof(AIBoredEvent) });
        void Binding(MethodBase method, MethodInfo processor, int count)
            => Check(PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(processor)) == count,
                "Unbound creature notice: " + method + "/" + processor.Name);

        Binding(AccessTools.Method(typeof(Consumer), nameof(Consumer.Consume)), lookup, 1);
        Binding(AccessTools.Method(typeof(LootOnStep), nameof(LootOnStep.HandleEvent), new[] { typeof(ObjectEnteredCellEvent) }), lookup, 2);
        if (AccessTools.TypeByName(ns + "ExtradimensionalLootDisplayPatch") != null)
            Binding(AccessTools.Method(typeof(MessageWhenFirstSeen), nameof(MessageWhenFirstSeen.Render)), lookup, 1);
        Binding(AccessTools.Method(typeof(Nest), nameof(Nest.TurnTick)), lookup, 2);
        Binding(AccessTools.Method(typeof(SpawnVessel), nameof(SpawnVessel.Spawn)), lookup, 1);
        Binding(AccessTools.Method(typeof(Explores), nameof(Explores.Explore)), lookup, 1);
        foreach (var (type, raw) in new (Type, string)[] {
            (typeof(HealMedication), "The tube hisses against your skin, and a warm feeling washes over your body."),
            (typeof(RegenMedication), "The tube hisses against your skin, and a hot tingling infuses your whole body."),
            (typeof(StatBoostMedication), "The tube hisses against your skin, and your blood burns!"),
        })
        {
            var apply = AccessTools.DeclaredMethod(type, nameof(IPart.HandleEvent), new[] { typeof(InventoryActionEvent) });
            Binding(apply, lookup, 1);
            string localized = LiquidNoticeText.Lookup(raw, type.Name + " Default Message");
            Check(chinese ? localized != raw && localized.Any(ch => ch is >= '\u3400' and <= '\u9fff') : localized == raw,
                "The original medication field lost its default translation or English fallback: " + type.Name);
        }
        Console.WriteLine("Medication fields: three original inventory uses, stock Chinese defaults and English fallback.");
        Binding(fetchMethod, lookup, 1);
        Binding(fetchMethod, AccessTools.Method(fetchPatch, "Render"), 1);
        Binding(petMethod, AccessTools.Method(petPatch, "Response"), 1);
        Binding(eitherOrTrigger, eitherOrRender, 1);
        Binding(AccessTools.Method(typeof(PetEitherOr), nameof(PetEitherOr.explode)), eitherOrRender, 12);
        var chatMethod = AccessTools.Method(typeof(Chat), nameof(Chat.PerformChat), new[] { typeof(GameObject), typeof(bool) });
        Binding(chatMethod, AccessTools.Method(chatPatch, "Source"), 1);
        Binding(chatMethod, AccessTools.Method(chatPatch, "Speech"), 2);

        var fixture = new Harmony("hallelujahjeff.qud.zh.creature.fixture");
        var targets = new List<MethodBase>();
        void Prefix(MethodBase target, string probe)
        {
            fixture.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), probe)));
            targets.Add(target);
        }
        var priorPhysics = (player.Physics, creature.Physics);
        var priorBrain = creature.Brain;
        var priorZone = core.Game.ZoneManager;
        var priorRandom = (Stat.Rnd, Stat.Rand, Stat.Rnd4);
        var zone = new Zone(80, 25) { ZoneID = "JoppaWorld.10.10.1.1.10" };
        core.Game.ZoneManager = new ZoneManager();
        var loot = new GameObject { Render = new Render { DisplayName = "{{Y|石筹}}" }, PronounSetName = "" };
        GC.SuppressFinalize(loot);
        loot.SetBlueprint(new GameObjectBlueprint { Name = "Creature notice loot fixture" });
        loot.GenderName = "neuter";
        foreach (var (obj, x) in new[] { (player, 4), (creature, 4), (loot, 7) })
            obj.Physics = new Physics { ParentObject = obj, _CurrentCell = zone.GetCell(x, 4) };
        creatureNoticeActor = visibleNarrationFixture = creature;
        creatureNoticeZone = zone;
        narrativeNames = new Dictionary<GameObject, string> {
            [player] = "旅人", [creature] = "{{G|软泥怪}}", [loot] = "{{Y|石筹}}",
        };
        try
        {
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.PlayWorldSoundTag)), nameof(CaptureCreatureSound));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.Destroy)), nameof(RememberCreatureDestroy));
            Prefix(AccessTools.Method(typeof(Zone), nameof(Zone.GetObjectsReadonly), new[] { typeof(Predicate<GameObject>) }), nameof(SelectFetchFixture));
            Prefix(AccessTools.Method(typeof(EncountersAPI), nameof(EncountersAPI.GetAnItem)), nameof(SelectStepLoot));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.Create), new[] { typeof(string) }), nameof(CreateNestCreature));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.Slimesplatter)), nameof(CaptureCreatureSound));
            Prefix(AccessTools.Method(typeof(Popup), nameof(Popup.ShowSpace)), nameof(CaptureFirstSightPopup));
            Prefix(AccessTools.Method(typeof(Cell), nameof(Cell.AddObject), new[] { typeof(GameObject), typeof(bool), typeof(bool),
                typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(string), typeof(string),
                typeof(GameObject), typeof(GameObject), typeof(GameObject), typeof(GameObject), typeof(List<GameObject>), typeof(IEvent) }), nameof(PlaceCreatureFixture));
            foreach (Type part in new[] { typeof(CryoZone), typeof(PyroZone) })
                Prefix(AccessTools.Method(part, "GetDescriptionReference"), nameof(TemperatureReference));
            VerifyPetFailures(chinese, player, creature, auditDirectory);
            VerifyCreatureCompanionDisplays(chinese, player, creature, loot);
            VerifyCreatureReactions(chinese, core, player, creature, loot, zone);
            VerifyInitialWeaponLatch(chinese, player, creature);
            fixture.Patch(petMethod, transpiler: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), nameof(PetResponseSlice))) {
                priority = Priority.Last
            });
            targets.Add(petMethod);

            string RawFrame(string raw, string scope, GameObject subject, GameObject obj = null)
                => GameText.VariableReplace((string)lookup.Invoke(null, new object[] { raw, CreatureNoticeText.Prefix + scope }), subject, obj);
            void Log(string expected) => Check(stepOutput.Count == 1 && stepOutput[0].Message == expected,
                "Wrong creature log: " + stepOutput.FirstOrDefault().Message + " / " + expected);
            void Reset()
            {
                lastPopup = lastThreat = null;
                stepOutput.Clear();
            }

            var puddle = new GameObject();
            GC.SuppressFinalize(puddle);
            eitherOrLiquid = puddle.LiquidVolume = new LiquidVolume { ParentObject = puddle };
            Prefix(AccessTools.Method(typeof(LiquidVolume), "GetLiquidName"), nameof(EitherOrFixtureLiquid));
            Prefix(AccessTools.Method(typeof(PetEitherOr), nameof(PetEitherOr.boom)), nameof(CaptureEitherOrBoom));
            fixture.Patch(eitherOrTrigger, transpiler: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), nameof(EitherOrTriggerLog))) {
                priority = Priority.Last,
            });
            targets.Add(eitherOrTrigger);

            var eitherOr = new PetEitherOr { ParentObject = creature };
            var namesWithMarks = (narrativeNames[creature], narrativeNames[loot]);
            narrativeNames[creature] = namesWithMarks.Item1 + "〔本轮〕";
            narrativeNames[loot] = namesWithMarks.Item2 + "〔第2轮〕";
            var eitherOrCases = new (string Tail, object Detail)[] {
                ("开始闪烁。", null), ("向内塌缩。", null), ("被时间的锉刀磨进了石头里。", null),
                ("崩散成了一群甲虫。", null),
                ("被吸入了另一处时空。你在某条平行人生中的三件重要物品填补了留下的空洞。", null),
                ("分解成微粒，又重新聚合成了{{Y|石筹}}。", loot), ("的意识消散了。", null),
                ("的意识散入了{{Y|石筹}}、木门与石墙之中。", new List<string> { narrativeNames[loot], "木门", "石墙" }),
                ("化成了几滩{{C|盐水}}&y。", puddle), ("在幽冥的重压下折叠了一万亿次，周围的时空因此断裂。", null),
                ("化为一条力线。", null), ("化为一条常态之线。", null), ("化为一列植物。", null),
            };
            for (int i = 0; i < eitherOrCases.Length; i++)
            {
                var (tail, detail) = eitherOrCases[i];
                string output = (string)eitherOrRender.Invoke(null, new[] { "stock log", eitherOr, $"LOC-{4493 + i:000000}", detail });
                Check(output == (chinese ? "{{G|软泥怪}}" + tail + StatusMark : "stock log"), "Wrong Either/Or branch: " + output);
            }
            narrativeNames[creature] = namesWithMarks.Item1;
            narrativeNames[loot] = namesWithMarks.Item2;
            Reset();
            eitherOr.trigger();
            Log(chinese ? "{{G|软泥怪}}开始闪烁。" + StatusMark : "{{G|软泥怪}} starts to flicker.");
            Reset();
            creature.Brain = new Brain { ParentObject = creature };
            creature.Brain.Goals = new GoalStack(creature.Brain);
            AccessTools.Field(typeof(PetEitherOr), "type").SetValue(eitherOr, 9);
            eitherOrBooms = 0;
            eitherOr.explode();
            Log(chinese ? "{{G|软泥怪}}化为一条力线。" + StatusMark : "{{G|软泥怪}} is vectorized into a line of force.");
            Check(eitherOrBooms == 1, "Either/Or changed the original cleanup count.");
            creature.Brain = priorBrain;
            Console.WriteLine("Either/Or pet: thirteen original log sites, all templates, original trigger log and explode cleanup passed.");
            VerifyScavengingNotices(chinese, player, creature, loot, zone);

            var consumer = new Consumer { ParentObject = creature, SuppressCorpseDrops = false };
            narrativeDeaths = new List<(GameObject, string, string)>();
            foreach (var (x, place) in new[] { (7, "在东边"), (4, "") })
            {
                loot.Physics._CurrentCell = zone.GetCell(x, 4);
                Reset();
                consumer.Consume(loot);
                Log(chinese ? "{{R|{{G|软泥怪}}" + place + "吞掉了{{Y|石筹}}！}}" + StatusMark
                    : GameText.VariableReplace(consumer.Message, creature, loot));
            }
            Check(narrativeDeaths.Count == 2 && narrativeDeaths.All(death => death.Object == loot)
                && consumer.Message.Contains("verb:consume"), "Consumption changed its victim or stored configuration.");
            narrativeDeaths = null;

            var stepped = new LootOnStep { ParentObject = creature, RequiresAllied = false, NotIfHostile = false };
            narrativeDeaths = new List<(GameObject, string, string)>();
            creatureNoticeLoot = loot;
            foreach (bool reveals in new[] { true, false })
            {
                string raw = reveals ? stepped.SuccessMessage : stepped.FailMessage;
                string display = RawFrame(raw, "LootOnStep", creature, reveals ? loot : player);
                Check(display == (chinese ? "{{G|软泥怪}}弯折崩裂" + (reveals ? "，露出了{{Y|石筹}}。" : "了。") + StatusMark
                    : GameText.VariableReplace(raw, creature, loot)), "Wrong stepped-on message and item: " + display);
                stepped.Chance = reveals ? 100 : 0;
                Reset();
                creaturePlaced.Clear();
                stepped.HandleEvent(new ObjectEnteredCellEvent { Object = player, Cell = zone.GetCell(4, 4) });
                Check((reveals ? lastPopup : stepOutput.FirstOrDefault().Message) == (reveals ? display.Strip() : display)
                    && creaturePlaced.Count == (reveals ? 1 : 0) && narrativeDeaths.Last().Object == creature,
                    "Wrong native step result, destination or number of dropped items: " + lastPopup + "/" + stepOutput.FirstOrDefault().Message);
            }
            if (AccessTools.TypeByName(ns + "ExtradimensionalLootDisplayPatch") != null)
            {
                stepped.Chance = 100;
                creatureNoticeLoot = null;
                Reset();
                creaturePlaced.Clear();
                int previousDeaths = narrativeDeaths.Count;
                stepped.HandleEvent(new ObjectEnteredCellEvent { Object = player, Cell = zone.GetCell(4, 4) });
                Check(lastPopup == null && stepOutput.Count == 0 && creaturePlaced.Count == 0 && narrativeDeaths.Count == previousDeaths,
                    "A successful roll with no available loot produced a death or notice.");
                creatureNoticeLoot = loot;
                stepped.HandleEvent(new ObjectEnteredCellEvent { Object = loot, Cell = zone.GetCell(4, 4) });
                Check(lastPopup == null && stepOutput.Count == 0 && narrativeDeaths.Count == previousDeaths,
                    "A non-player stepping over a loot creature triggered the notice.");
                if (chinese)
                {
                    narrativeNames[creature] += "〔本轮〕";
                    narrativeNames[loot] += StatusMark;
                    string display = RawFrame(stepped.SuccessMessage, "LootOnStep", creature, loot);
                    Check(display == "{{G|软泥怪}}弯折崩裂，露出了{{Y|石筹}}。" + StatusMark,
                        "Stepped-on loot included item or creature round markers inside the message: " + display);
                    narrativeNames[creature] = namesWithMarks.Item1;
                    narrativeNames[loot] = namesWithMarks.Item2;
                }
                VerifyGroundItemNotices(chinese, creature, loot);
            }
            narrativeDeaths = null;
            var nest = new Nest { ParentObject = creature, NumberToSpawn = 0 };
            foreach (var (raw, display) in new[] {
                ("The nest collapses.", "巢穴坍塌了。"), ("The mirror shatters.", "镜面碎裂了。"), ("Custom nest breaks.", null),
            })
            {
                Reset();
                nest.CollapseMessage = raw;
                nest.TurnTick(0, 1);
                Log(chinese && display != null ? display + StatusMark : raw);
                Check(nest.CollapseMessage == raw && creatureDestroyed.Last() == creature, "Nest collapse changed the original field or action.");
            }
            Check(creatureDestroyed.Count == 3, "Nest collapse count changed.");
            foreach (var (blueprint, raw, display) in new[] {
                ("Giant Centipede", nest.SpawnMessage, "一条巨型蜈蚣从巢里爬了出来。"),
                ("Giant Beetle", "A giant beetle crawls out of the nest.", "一只巨甲虫从巢里爬了出来。"),
                ("Mirror Bug", "A mirror bug crawls out of the mirror.", "一只镜虫从镜面里爬了出来。"),
            })
            {
                Reset();
                creaturePlaced.Clear();
                expectedNestBlueprint = nest.BlueprintSpawned = blueprint;
                nest.SpawnMessage = raw;
                nest.SpawnCooldown = 1;
                nest.NumberToSpawn = 1;
                nest.TurnsPerSpawn = "3";
                nest.TurnTick(0, 1);
                Log(chinese ? display + StatusMark : raw);
                Check(nest.NumberToSpawn == 0 && nest.SpawnCooldown == 3 && creaturePlaced.SequenceEqual(new[] { loot }),
                    "Nest spawn amount, cooldown or generated blueprint changed.");
            }
            expectedNestBlueprint = null;

            creatureNoticeLoot = loot;
            expectedNestBlueprint = "Creature notice loot fixture";
            var spawner = new Spawner { ParentObject = creature, SpawnBlueprint = expectedNestBlueprint,
                SpawnChance = 100, SpawnCooldown = "3", SpawnAdjacent = false, PassAttitudes = false };
            foreach (var (verb, localized, english) in new[] { ("lay", "产下了", "lays"), ("slough", "身上脱落了", "sloughs") })
            {
                Reset();
                creaturePlaced.Clear();
                spawner.CurrentCooldown = 0;
                spawner.SpawnVerb = verb;
                spawner.Spawn(creature.CurrentCell);
                Check(spawner.CurrentCooldown == 3 && creaturePlaced.SequenceEqual(new[] { loot }) && stepOutput.Count == 1
                    && (chinese ? stepOutput[0].Message == "{{g|{{G|软泥怪}}" + localized + "{{Y|石筹}}。" + StatusMark + "}}"
                        : stepOutput[0].Message.Contains(english) && stepOutput[0].Message.Contains("{{Y|石筹}}")),
                    "Wrong stock spawn, cooldown, name or color: " + string.Join(", ", stepOutput));
            }
            expectedNestBlueprint = null;

            const string crystalline = "The crystalline eggs of =subject.t= swell and pop!";
            var vessel = new SpawnVessel { ParentObject = creature, SpawnTurns = 2, SpawnMessage = crystalline,
                SpawnAmount = "1", SpawnChance = 0, SpawnSound = null };
            Reset();
            int destroyed = creatureDestroyed.Count;
            vessel.Spawn(creature.CurrentCell);
            Check(stepOutput.Count == 0 && vessel.SpawnTurns == 1 && creatureDestroyed.Count == destroyed,
                "The vessel emitted before its stock timer was due.");
            string stockVessel = GameText.VariableReplace(crystalline, creature, null);
            vessel.Spawn(creature.CurrentCell);
            Log(chinese ? "{{G|软泥怪}}的晶卵膨胀并爆裂！" + StatusMark : stockVessel);
            Check(vessel.SpawnMessage == crystalline && creatureDestroyed.Count == destroyed + 1,
                "The vessel changed configuration or destruction.");
            Reset();
            vessel.SpawnMessage = null;
            vessel.SpawnVerb = "hatch";
            vessel.SpawnTurns = 1;
            vessel.Spawn(creature.CurrentCell);
            Log(chinese ? "{{G|软泥怪}}孵化了。" + StatusMark : "{{G|软泥怪}} hatches.");

            var detonate = AccessTools.Method(typeof(DeploymentGrenade), "DoDetonate");
            var stockDeployment = XDocument.Load(Path.Combine(workshop, "Items.xml"))
                .Descendants("object")
                .SelectMany(obj => obj.Elements("part").Where(part => (string)part.Attribute("Name") == "DeploymentGrenade")
                    .Select(part => ((string)obj.Attribute("Name"), (string)part.Attribute("ActivationVerb"))))
                .ToDictionary(row => row.Item1, row => row.Item2);
            foreach (var (kind, verb, translated) in new[] {
                ("StasisGrenade", "detonate", "爆炸了"), ("FireSupportGrenade", "deploy", "展开部署了"),
            })
            for (int mark = 1; mark <= 3; mark++)
            {
                string name = kind + mark;
                Check(stockDeployment.ContainsKey(name), "The Chinese blueprint is missing: " + name);
                CheckDeployment(chinese ? stockDeployment[name] : verb, translated);
            }
            CheckDeployment(new DeploymentGrenade().ActivationVerb, "爆炸了");
            CheckDeployment("activate", "启动了");
            CheckDeployment("unfurl", null);
            Console.WriteLine("Grenade activation: installed Chinese blueprint values for six variants, native defaults and configured fallback.");

            void CheckDeployment(string verb, string translated)
            {
                Reset();
                var device = new DeploymentGrenade { ParentObject = creature, ActivationVerb = verb, Count = "0", DustPuff = false };
                Check((bool)detonate.Invoke(device, new object[] { creature.CurrentCell, player, null, false })
                    && device.ActivationVerb == verb && stepOutput.Count == 1 && (chinese && translated != null
                        ? stepOutput[0].Message == "{{G|软泥怪}}" + translated + "！" + StatusMark
                        : stepOutput[0].Message.Contains(verb + "s")),
                    "Wrong configured deployment output: " + string.Join(", ", stepOutput));
            }

            var projectile = new Projectile { ParentObject = loot };
            string passing = ProjectileFlightText.Passing("a projectile whizzes", " past ",
                "from nearby", ".", loot, projectile);
            Check(projectile.PassByVerb == (chinese ? "嗖" : "whiz")
                && passing == (chinese ? "{{Y|石筹}}从附近嗖地掠过。" + StatusMark : "a projectile whizzes past from nearby."),
                "The native projectile default did not reach the existing pass-by output: " + passing);

            var explores = new Explores { ParentObject = creature };
            Reset();
            Check(!explores.Explore() && stepOutput.Count == 0, "An explorer without a leader emitted a message.");
            core.Game.ZoneManager.ActiveZone = zone;
            creature.Brain = new Brain { ParentObject = creature };
            ((GameObjectReference)AccessTools.Field(typeof(Brain), "LeaderReference").GetValue(creature.Brain)).Set(player);
            Check(explores.Explore() && creature.Brain.HasGoal<XRL.World.AI.GoalHandlers.MoveTo>()
                && creature.Brain.HasGoal<XRL.World.AI.GoalHandlers.DelegateGoal>(), "Exploration lost its two original goals.");
            Log(chinese ? "{{G|软泥怪}}飘走了。" + StatusMark : GameText.VariableReplace(explores.ExploreMessage, creature));
            creature.Brain = new Brain { ParentObject = creature };
            var fetches = new Fetches { ParentObject = creature, SniffMessageChance = 100 };
            int seed = Enumerable.Range(0, 1000).First(index => new Random(index).Next(1, 101) <= 7);
            foreach (bool found in new[] { false, true })
            {
                Reset();
                Stat.Rnd = new Random(seed);
                creatureNoticeLoot = found ? loot : null;
                fetches.HandleEvent(new AIBoredEvent());
                string sniff = chinese ? "{{G|软泥怪}}&y嗅了嗅空气。" + StatusMark : GameText.VariableReplace(fetches.SniffMessage, creature);
                string fetch = chinese ? "{{G|软泥怪}}&y跑去取{{Y|石筹}}！" + StatusMark
                    : GameText.VariableReplace(fetches.FetchMessage, creature) + loot.GetDisplayName(Short: true, WithIndefiniteArticle: true, SecondPerson: true) + "!";
                Check(stepOutput.Select(entry => entry.Message).SequenceEqual(found ? new[] { sniff, fetch } : new[] { sniff })
                    && (creature.Brain.HasGoal<XRL.World.AI.GoalHandlers.GoFetch>() == found),
                    "Wrong fetch log, inferred item, or goal: " + string.Join(" / ", stepOutput));
            }
            creature.Brain = null;

            var pet = new Pettable { ParentObject = creature };
            foreach (var (raw, actor, expected) in new[] {
                ((string)null, player, "软泥怪呆呆地望着你。"),
                ((string)null, creature, "软泥怪呆呆地望着自己。"),
                ("{{emote|*xxxff*}}", player, "软泥怪发出一声「克嘶夫」。"),
                ("=subject.T= =verb:growl= softly.", player, "软泥怪低低地咆哮了一声。"),
                ("=subject.T= =verb:beep= and =verb:boop=.", player, "软泥怪发出一阵哔哔嘟嘟声。"),
            }.Concat(chinese ? new[] { ("=subject.name=呆呆地望着=object.name=。", creature, "软泥怪呆呆地望着自己。") }
                : Array.Empty<(string, GameObject, string)>()))
            {
                creature.SetStringProperty("PetResponse", raw, RemoveIfNull: true);
                Reset();
                Check(pet.Pet(actor), "Pet response branch did not finish.");
                string display = lastPopup ?? stepOutput.FirstOrDefault().Message;
                Check(chinese ? display == expected + StatusMark : display == GameText.VariableReplace(
                    raw == "{{emote|*xxxff*}}" ? "=subject.T= {{emote|*xxxff*}}." : raw ?? "=subject.T= =verb:stare= at =object.t= blankly.",
                    creature, actor, StripColors: true),
                    "Wrong pet response, speaker, or reflexive: " + display);
            }
            if (chinese)
            {
                var configured = new[] { "Creatures.xml", "HiddenObjects.xml" }
                    .SelectMany(path => XDocument.Load(Path.Combine(workshop, path)).Descendants("tag"))
                    .Where(tag => (string)tag.Attribute("Name") == "PetResponse")
                    .Select(tag => (string)tag.Attribute("Value")).Distinct().ToArray();
                Check(configured.Length == 19, "The Workshop pet-response inventory changed.");
                foreach (string raw in configured)
                {
                    creature.SetStringProperty("PetResponse", raw);
                    Reset();
                    pet.Pet(player);
                    string display = lastPopup ?? stepOutput.FirstOrDefault().Message;
                    Check(display?.Contains("软泥怪") == true && !display.Any(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z'),
                        "Workshop pet response did not reach the stock display: " + raw + " / " + display);
                }
            }
            creature.SetStringProperty("PetResponse", null, RemoveIfNull: true);
            string overlay = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Objects.xml");
            if (File.Exists(overlay))
            {
                var names = XElement.Load(overlay).Elements("object")
                    .Where(obj => obj.Elements("tag").Any(tag => (string)tag.Attribute("Name") == "PetResponse"))
                    .Select(obj => (string)obj.Attribute("Name")).ToHashSet();
                Check(names.Count == 23, "The archived pet-response configuration changed.");
                var responses = LoadConfiguredNotices(chinese, stock, overlay, names);
                var tags = creature.GetBlueprint().Tags;
                bool hadPetTag = tags.TryGetValue("PetResponse", out string priorPetTag);
                try
                {
                    using var receipt = new StreamWriter(Path.Combine(auditDirectory,
                        "harmony-configured-pet-" + (chinese ? "zh" : "en") + ".jsonl"));
                    foreach (string blueprint in names.OrderBy(name => name, StringComparer.Ordinal))
                    {
                        string raw = responses[blueprint].NamedNodes("tag").Single(tag => tag.Key == "PetResponse").Value.GetAttribute("Value");
                        tags["PetResponse"] = raw;
                        Reset();
                        Check(pet.Pet(player), "Native pet response did not finish for " + blueprint);
                        string display = lastPopup ?? stepOutput.Single().Message;
                        Check(chinese
                            ? display.Contains("软泥怪") && !display.Any(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z')
                            : display == GameText.VariableReplace(raw.StartsWith("{{emote|", StringComparison.Ordinal)
                                ? "=subject.T= " + raw + "." : raw, creature, player, StripColors: true),
                            "Wrong native blueprint pet response for " + blueprint + ": " + display);
                        receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { blueprint, raw, display }));
                    }
                    Console.WriteLine("Pet blueprint responses: 23 native tags entered Pettable.Pet and emitted language-specific text.");
                }
                finally
                {
                    if (hadPetTag)
                        tags["PetResponse"] = priorPetTag;
                    else
                        tags.Remove("PetResponse");
                }
            }

            VerifyCreatureChat(chinese, player, creature, catalog, stock, auditDirectory);
            var fuss = new MakeFussOnTaken { ParentObject = loot };
            Check(fuss.Action == (chinese ? "已发现" : "found"), "Existing discovery verb was not loaded.");
            Reset();
            fuss.MakeFuss(player);
            string fussText = lastThreat;
            Check(chinese ? fussText == "你发现了{{Y|石筹}}！" : fussText?.StartsWith("You have found ", StringComparison.Ordinal) == true,
                "Existing pickup scope was not used: " + fussText);

            var cold = new CryoZone { ParentObject = creature };
            var hot = new PyroZone { ParentObject = creature };
            foreach (var (initial, ending, start, stop, positive, negative) in new (string, string, Action, Action, string, string)[] {
                (cold.StartMessage, cold.StopMessage, cold.Started, cold.Stopped, "骤然腾起一片寒雾！", "的寒雾散去了。"),
                (hot.StartMessage, hot.StopMessage, hot.Started, hot.Stopped, "的空气被热浪扭曲了！", "的热浪平息了。"),
            })
            {
                temperatureReference = null;
                Reset();
                start();
                stop();
                Check(lastThreat == null, "An unseen temperature change emitted a log.");
                temperatureReference = creature;
                foreach (var (x, place) in new[] { (4, "此处"), (7, "东边") })
                {
                    creature.Physics._CurrentCell = zone.GetCell(x, 4);
                    Reset();
                    start();
                    Check(lastThreat == (chinese ? place + positive + StatusMark : GameText.VariableReplace(initial, creature))
                        && lastThreatOptions.AlwaysVisible, "Wrong temperature start or display flags: " + lastThreat);
                    Reset();
                    stop();
                    Check(lastThreat == (chinese ? place + negative + StatusMark : GameText.VariableReplace(ending, creature))
                        && lastThreatOptions.AlwaysVisible, "Wrong temperature end or display flags: " + lastThreat);
                }
            }
        }
        finally
        {
            foreach (var method in targets)
                fixture.Unpatch(method, HarmonyPatchType.All, fixture.Id);
            (player.Physics, creature.Physics) = priorPhysics;
            creature.Brain = priorBrain;
            core.Game.ZoneManager = priorZone;
            (Stat.Rnd, Stat.Rand, Stat.Rnd4) = priorRandom;
            creatureNoticeActor = temperatureReference = creatureNoticeLoot = visibleNarrationFixture = null;
            creatureNoticeZone = null;
            expectedNestBlueprint = null;
            eitherOrLiquid = null;
            creatureDestroyed.Clear();
            creaturePlaced.Clear();
            narrativeNames = null;
            narrativeDeaths = null;
            stepOutput.Clear();
        }
        System.Console.WriteLine("Creature notices: consume, both step results, nest spawn and collapse, explores and fetch, pet, chat, pickup and four temperatures verified.");
    }

    private static void VerifyInitialWeaponLatch(bool chinese, GameObject attacker, GameObject defender)
    {
        const string raw = "=subject.Does:latch= onto =object.the.name=!";
        var fixture = new Harmony("qud.zh.initial.weapon.latch.fixture");
        var weapon = CookbookObject("Fixture latching hook", "{{R|抓钩}}");
        weapon.Physics = new Physics { ParentObject = weapon, _Equipped = attacker, _CurrentCell = attacker.CurrentCell };
        var latch = new LatchesOn { ParentObject = weapon, Duration = "4", BloodSpatterOnLatch = false };
        var saved = (Part: poweredFixture, Status: poweredStatus, Flags: defender.Flags, Output: lastThreat, Options: lastThreatOptions);
        narrativeNames[weapon] = "{{R|抓钩}}";
        try
        {
            fixture.Patch(AccessTools.DeclaredMethod(typeof(IActivePart), nameof(IActivePart.GetActivePartStatus)),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(PoweredFixtureStatus)) { priority = Priority.First });
            fixture.Patch(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.MakeSave), new[] {
                typeof(string), typeof(int), typeof(GameObject), typeof(string), typeof(string), typeof(bool),
                typeof(bool), typeof(bool), typeof(bool), typeof(GameObject),
            }), prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(CaptureInitialLatchSave)));
            fixture.Patch(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.PlayWorldSound), new[] {
                typeof(string), typeof(float), typeof(int), typeof(bool), typeof(float), typeof(float), typeof(float), typeof(int),
            }),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(SkipConsumedUi)));
            poweredFixture = latch;
            poweredStatus = ActivePartStatus.Operational;
            defender.Flags |= 2;
            foreach (bool resisted in new[] { true, false })
            {
                latchTargetResists = resisted;
                lastThreat = null;
                var hit = Event.New("WeaponHit", "Attacker", attacker).SetParameter("Defender", defender);
                Check(latch.FireEvent(hit), "The original weapon latch interrupted the hit.");
                string expected = chinese ? "{{R|抓钩}}牢牢扣住了{{G|软泥怪}}！" + StatusMark
                    : GameText.VariableReplace(raw, weapon, defender);
                Check(resisted ? lastThreat == null && latch.LatchedOnto == null
                    : lastThreat == expected && lastThreatOptions == (' ', false, false, false)
                        && latch.LatchedOnto == defender && latch.FirstTurn
                        && defender.GetEffect<LatchedOnto>()?.LatchedOnWeapon == weapon,
                    "The original weapon grab changed its saved state, log, colors or resisted silence: " + lastThreat);
            }
        }
        finally
        {
            if (defender.GetEffect<LatchedOnto>() is LatchedOnto effect && effect.LatchedOnWeapon == weapon)
                defender.RemoveEffect(effect);
            fixture.UnpatchAll(fixture.Id);
            narrativeNames.Remove(weapon);
            (poweredFixture, poweredStatus, defender.Flags, lastThreat, lastThreatOptions) = saved;
        }
        Console.WriteLine("Initial weapon latch: native contact event, resisted silence, named weapon and target, and original log flags.");
    }

    private static void VerifyCreatureReactions(bool chinese, XRLCore core, GameObject player, GameObject creature, GameObject item, Zone zone)
    {
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        MethodInfo Helper(string patch, string name) => AccessTools.Method(AccessTools.TypeByName(ns + patch), name);
        void Bound(MethodBase method, MethodInfo helper, int count) =>
            Check(PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(helper)) == count,
                "Missing reaction output: " + method + " / " + helper.Name);
        string Name(GameObject obj) => obj.GetDisplayName(WithoutTitles: true, Short: true, Reference: true);
        string Text(string zh, string en) => chinese ? zh + StatusMark : en;
        void AssertLog(string expected)
        {
            Check(stepOutput.Count == 1 && stepOutput[0].Message == expected,
                "Wrong reaction log: " + string.Join(", ", stepOutput) + " / " + expected);
            stepOutput.Clear();
        }
        string creatureName = Name(creature);
        string itemName = Name(item);
        var shield = Helper("MentalShieldNoticePatch", "Present");
        Bound(AccessTools.Method(typeof(MentalShield), nameof(MentalShield.HandleEvent), new[] { typeof(BeforeApplyDamageEvent) }), shield, 1);
        Bound(AccessTools.Method(typeof(MentalShield), nameof(MentalShield.HandleEvent), new[] { typeof(BeginMentalDefendEvent) }), shield, 1);
        var oldDisabled = MentalShield.Disabled;
        var defense = new MentalShield { ParentObject = creature };
        try
        {
            MentalShield.Disabled = false;
            string expected = Text("你的精神攻击对" + creatureName + "不起作用。", "Your mental attack does not affect " + creature.t() + ".");
            var begin = new BeginMentalDefendEvent { Psionic = true, Defender = creature, Attacker = player };
            stepOutput.Clear();
            Check(!defense.HandleEvent(begin), "Mental shield accepted the original psionic attack.");
            AssertLog(expected);
            foreach (bool indirect in new[] { false, true })
            {
                foreach (bool useFragment in new[] { false, true })
                {
                    var damage = new Damage(7);
                    damage.AddAttribute("Mental");
                    var hit = new BeforeApplyDamageEvent { Object = creature, Actor = player, Damage = damage,
                        Indirect = indirect, WillUseOutcomeMessageFragment = useFragment };
                    Check(!defense.HandleEvent(hit) && damage.Amount == 0, "Mental defense changed damage or allowed the hit.");
                    if (!indirect && !useFragment)
                        AssertLog(expected);
                    else
                        Check(stepOutput.Count == 0 && hit.OutcomeMessageFragment == (!indirect
                            ? ", but your mental attack has no effect" : null), "Mental defense changed direct log or outcome routing.");
                }
            }
            MentalShield.Disabled = true;
            Check(defense.HandleEvent(begin) && stepOutput.Count == 0, "Disabled mental shield blocked or emitted a warning.");
        }
        finally
        {
            MentalShield.Disabled = oldDisabled;
        }

        var budding = Helper("TrollBuddingNoticePatch", "Present");
        Bound(AccessTools.Method(typeof(TrollKing), nameof(TrollKing.CheckSpawn)), budding, 4);
        Bound(AccessTools.Method(typeof(TrollKing), nameof(TrollKing.StopBudding)), budding, 2);
        var oldZone = core.Game.ZoneManager.ActiveZone;
        var oldBody = creature.Body;
        int oldTemperature = creature.Physics.Temperature;
        try
        {
            core.Game.ZoneManager.ActiveZone = zone;
            foreach (bool back in new[] { false, true })
            {
                creature.Body = back ? new Body { ParentObject = creature } : null;
                if (back)
                    creature.Body._Body = new BodyPart { Type = "Back", ParentBody = creature.Body };
                var troll = new TrollKing { ParentObject = creature };
                string part = back ? "背上" : "身上";
                string name = back ? creature.poss("back") : creature.t();
                string start = Text(creatureName + "开始出芽繁殖，" + part + "鼓起了一个瘤包！",
                    "A grotesque protuberance swells from " + name + " as " + creature.does("begin", Pronoun: true) + " to bud!");
                string stop = Text(creatureName + part + "的瘤包缩了下去。", "The protuberance on " + name + " shrinks.");
                creature.Physics.Temperature = 25;
                troll.CheckSpawn();
                AssertLog(start);
                creature.Physics.Temperature = 0;
                troll.CheckSpawn();
                AssertLog(stop);
                creature.Physics.Temperature = 25;
                troll.CheckSpawn();
                AssertLog(start);
                troll.StopBudding();
                AssertLog(stop);
                troll.StopBudding();
                Check(stepOutput.Count == 0, "An idle troll emitted a stop notice.");
            }
        }
        finally
        {
            creature.Body = oldBody;
            creature.Physics.Temperature = oldTemperature;
            core.Game.ZoneManager.ActiveZone = oldZone;
        }

        var attempt = Helper("ThiefBotNoticePatch", "Attempt");
        var stolen = Helper("ThiefBotNoticePatch", "Stolen");
        var thiefEvent = AccessTools.Method(typeof(ThiefBot), nameof(ThiefBot.FireEvent), new[] { typeof(Event) });
        Bound(thiefEvent, attempt, 2);
        Bound(thiefEvent, stolen, 1);
        var thief = new ThiefBot { ParentObject = creature };
        foreach (bool phased in new[] { false, true })
            Check((string)attempt.Invoke(null, new object[] { "stock attempt", thief, phased }) == Text(
                phased ? creatureName + "的钳子穿过了你，没伤到你。" : "你避开了" + creatureName + "的钳子。", "stock attempt"),
                "The stock thief attempt lost its actor or distinct outcome.");
        string originalItemName = item.Render.DisplayName;
        try
        {
            item.Render.DisplayName = "{{Y|怀表}}, {{G|旅人的遗物}}〔本轮〕";
            string stolenName = NativeParameterReplacers.StripRoundMarks(item.GetDisplayName());
            Check((string)stolen.Invoke(null, new object[] { "stock stolen", thief, player, item }) == Text(
                creatureName + "抢走了你的" + stolenName + "！", "stock stolen"), "Thief lost the full item name or second-person owner.");
            thief.ParentObject = player;
            Check((string)stolen.Invoke(null, new object[] { "stock stolen", thief, creature, item }) == Text(
                "你抢走了" + creatureName + "的" + stolenName + "！", "stock stolen"), "Player thief lost the owner reference.");
        }
        finally
        {
            item.Render.DisplayName = originalItemName;
        }

        var load = Helper("MedassistNoticePatch", "Load");
        var eject = Helper("MedassistNoticePatch", "Eject");
        var inject = Helper("MedassistNoticePatch", "Inject");
        var inventory = AccessTools.Method(typeof(CyberneticsMedassistModule), nameof(CyberneticsMedassistModule.HandleEvent), new[] { typeof(InventoryActionEvent) });
        Bound(inventory, load, 2);
        Bound(inventory, eject, 1);
        Bound(AccessTools.Method(typeof(CyberneticsMedassistModule), nameof(CyberneticsMedassistModule.AttemptMedicalAssistance)), inject, 1);
        var module = new CyberneticsMedassistModule { ParentObject = creature };
        foreach (var (helper, args, expected) in new[] {
            (load, new object[] { "stock log", module, item }, "你把" + itemName + "装入了" + creatureName + "。"),
            (eject, new object[] { "stock log", module, item, 1 }, "你从" + creatureName + "取出了" + itemName + "。"),
            (eject, new object[] { "stock log", module, null, 3 }, "你从" + creatureName + "取出了多支注射器。"),
        })
            Check((string)helper.Invoke(null, args) == Text(expected, "stock log"), "Medassist output lost the module, injector, or plural variant.");
        var injectionModule = new CyberneticsMedassistModule
        {
            ParentObject = CookbookObject("Fixture medical module", "{{C|检修模块〔本轮〕}}"),
        };
        var injector = CookbookObject("Fixture medical injector", "{{G|医用注射器〔本轮〕}}");
        string injectorName = NativeParameterReplacers.StripRoundMarks(injector.DisplayNameSingle);
        string injection = (string)inject.Invoke(null, new object[] { "stock log", injectionModule, injector });
        Check(injection == Text("{{C|检修模块}}给你注射了" + injectorName + "。", "stock log"),
            "Medassist injection lost the original full module or single injector name: " + injection);
        var implanted = AccessTools.Method(typeof(CyberneticsMedassistModule), nameof(CyberneticsMedassistModule.HandleEvent), new[] { typeof(ImplantedEvent) });
        var producer = PatchProcessor.GetOriginalInstructions(implanted);
        int nameSite = producer.FindIndex(op => op.LoadsConstant("Medassist Module"));
        Check(nameSite >= 0 && producer[nameSite + 1].LoadsField(AccessTools.Field(typeof(CyberneticsMedassistModule), "COMMAND_NAME"))
            && producer.Skip(nameSite + 1).Take(24).Any(op => op.operand is MethodInfo call && call.Name == nameof(GameObject.AddActivatedAbility))
            && AbilityStatusText.AbilityName(new ActivatedAbilityEntry {
                DisplayName = "Medassist Module", Command = CyberneticsMedassistModule.COMMAND_NAME,
            }) == (chinese ? "医疗辅助模块" : "Medassist Module"),
            "The original medassist activation command did not match its existing localized display.");
        Console.WriteLine("Equipment reactions: original mental protection and troll state branches; theft and medassist call sites and bilingual templates verified.");
    }

    private static readonly List<string> medassistFailures = new();

    private static bool CaptureMedassistFailure(string msg, ref bool __result)
    {
        medassistFailures.Add(msg);
        __result = false;
        return false;
    }

    private static void VerifyMedassistCapacity(bool chinese, GameObject actor)
    {
        var fixture = new Harmony("qud.zh.medassist-capacity");
        var previous = actor.Inventory;
        var implant = CookbookObject("Medassist capacity fixture", chinese ? "{{C|医疗模块}}〔本轮〕" : "{{C|medassist module}}");
        var tonic = CookbookObject("Medassist load fixture", chinese ? "药剂" : "injector");
        implant.GetBlueprint().Tags = new Dictionary<string, string>();
        implant.GenderName = "neuter";
        implant.Inventory = new Inventory { ParentObject = implant };
        tonic.AddPart(new Tonic { ParentObject = tonic }, DoRegistration: false);
        actor.Inventory = new Inventory { ParentObject = actor };
        var module = new CyberneticsMedassistModule { ParentObject = implant, TonicCapacity = 0 };
        try
        {
            fixture.Patch(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Fail), new[] { typeof(string) }),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(CaptureMedassistFailure)) { priority = Priority.First });
            medassistFailures.Clear();
            module.HandleEvent(new InventoryActionEvent { Actor = actor, Item = tonic, Command = "LoadTonic" });
            module.HandleEvent(new InventoryActionEvent { Actor = actor, Item = implant, Command = "LoadTonics" });
            module.HandleEvent(new InventoryActionEvent { Actor = actor, Item = implant, Command = "EjectTonics" });
            module.TonicCapacity = 8;
            module.HandleEvent(new InventoryActionEvent { Actor = actor, Item = implant, Command = "LoadTonics" });
            string originalCapacity = actor.Poss(implant) + implant.Is;
            string expectedFull = chinese ? "你的{{C|医疗模块}}已装满。" + StatusMark : originalCapacity + " full.";
            string expectedEmpty = chinese ? "你的{{C|医疗模块}}里没有注射器。" + StatusMark : originalCapacity + " empty.";
            string noTonics = chinese ? "你没有可装填的药剂。" + StatusMark : "You have no tonics to load.";
            Check(medassistFailures.SequenceEqual(new[] { expectedFull, expectedFull, expectedEmpty, noTonics })
                && implant.Inventory.Objects.Count == 0 && actor.Inventory.Objects.Count == 0,
                "Medassist capacity messages or item counts changed: " + string.Join(" / ", medassistFailures));
            Console.WriteLine("Medassist archive: original full loading, empty ejection, and no eligible tonics reach the bilingual failure output.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            actor.Inventory = previous;
            medassistFailures.Clear();
        }
    }

    private static void VerifyGroundItemNotices(bool chinese, GameObject creature, GameObject item)
    {
        foreach (var (mode, raw) in new[] { ("Popup", "[unset]"), ("Log", "[unset]"), ("Log", "Custom =subject.name= text.") })
        {
            var first = new MessageWhenFirstSeen { ParentObject = creature, Message = raw, Mode = mode };
            string expected = chinese && raw == "[unset]" ? "[未设置]" + StatusMark
                : GameText.VariableReplace(raw, creature, (GameObject)null, StripColors: true);
            stepOutput.Clear();
            lastPopup = null;
            first.Render(new RenderEvent());
            first.Render(new RenderEvent());
            Check(first.Seen && first.Message == raw && first.Mode == mode && (mode == "Popup"
                ? lastPopup == expected && stepOutput.Count == 0 : lastPopup == null && stepOutput.Single().Message == expected),
                "First-sight notices changed their one-time output, existing text or channel.");
        }

        var extradimensional = new ExtradimensionalLoot { ParentObject = creature };
        var priorInventory = creature.Inventory;
        var priorFlags = item.Physics.Flags;
        var priorVisible = visibleNarrationFixture;
        var priorRng = Stat.Rnd;
        var priorRender = creature.Render;
        var names = (narrativeNames[creature], narrativeNames[item]);
        var mod = Blank<ModExtradimensional>();
        mod.ParentObject = item;
        try
        {
            creature.Inventory = new Inventory { ParentObject = creature };
            creature.Inventory.Objects.Add(item);
            item.Physics.IsReal = true;
            item.PartsList.Add(mod);
            if (chinese)
            {
                narrativeNames[creature] += "〔本轮〕";
                narrativeNames[item] += StatusMark;
            }
            int hit = Enumerable.Range(0, 500).First(seed => new Random(seed).Next(1, 101) <= 5);
            int miss = Enumerable.Range(0, 500).First(seed => new Random(seed).Next(1, 101) > 5);
            foreach (var (roll, visible, drops) in new[] { (miss, true, false), (hit, true, true), (hit, false, true) })
            {
                visibleNarrationFixture = visible ? creature : null;
                creature.Render = visible ? priorRender : null;
                Stat.Rnd = new Random(roll);
                stepOutput.Clear();
                creaturePlaced.Clear();
                Check(extradimensional.FireEvent(Event.New("BeforeDeathRemoval")), "The original dimensional drop changed its event result.");
                Check(creaturePlaced.SequenceEqual(drops ? new[] { item } : Array.Empty<GameObject>()),
                    "The original dimensional drop changed its probability or selected item.");
                if (visible && drops)
                {
                    string expected = chinese ? "{{G|软泥怪}}掉落了{{Y|石筹}}。这件物品碰巧穿过量子隧道，在这个维度完全实体化了。" + StatusMark
                        : creature.Does("drop") + " " + item.an() + ", and by sheer chance "
                            + item.does("quantum tunnel", Pronoun: true) + " and fully" + item.GetVerb("materialize") + " in this dimension.";
                    Check(stepOutput.Single() == ("log", expected, true),
                        "Dimensional loot lost its item, actor, markup or English wording: " + stepOutput.FirstOrDefault().Message);
                }
                else
                    Check(stepOutput.Count == 0, "An invisible or failed dimensional drop was announced.");
            }
        }
        finally
        {
            creature.Inventory = priorInventory;
            creature.Render = priorRender;
            item.Physics.Flags = priorFlags;
            item.PartsList.Remove(mod);
            (narrativeNames[creature], narrativeNames[item]) = names;
            visibleNarrationFixture = priorVisible;
            Stat.Rnd = priorRng;
            stepOutput.Clear();
            creaturePlaced.Clear();
        }
        Console.WriteLine("Ground notices: first-sight popup and log, configured text, dimensional drop probability, visibility, loot and English fallback verified.");
    }

    private static void VerifyScavengingNotices(bool chinese, GameObject player, GameObject npc, GameObject loot, Zone zone)
    {
        var render = AccessTools.Method(typeof(ScavengingNoticePatch), "Render");
        var original = AccessTools.Method(typeof(Garbage), nameof(Garbage.AttemptRifle));
        var instructions = PatchProcessor.GetCurrentInstructions(original);
        var keys = instructions.Select((op, i) => (op, i)).Where(pair => pair.op.Calls(render))
            .Select(pair => (string)instructions[pair.i - 1].operand);
        Check(keys.SequenceEqual(new[] { "Note", "Found", "Found", "Empty", "Seen", "Unseen" }),
            "A scavenging renderer was not bound to its stock branch.");
        var location = zone.GetCell(7, 4);
        var from = zone.GetCell(6, 5);
        var map = new JournalMapNote { Text = "{{W|地点}}〔本轮〕" };
        var clue = new JournalObservation { Text = "{{W|线索}}〔第2轮〕" };
        string Message(GameObject actor, Cell origin, GameObject item, IBaseJournalEntry note, string key) =>
            ScavengingNoticePatch.Render("stock scavenging", actor, loot, location, origin, item, note, key);
        foreach (var (rendered, expected) in new[] {
            (Message(player, from, npc, null, "Found"), "你翻找了东北边的{{Y|石筹}}，找到了{{G|软泥怪}}。" + StatusMark),
            (Message(player, location, npc, null, "Found"), "你翻找了{{Y|石筹}}，找到了{{G|软泥怪}}。" + StatusMark),
            (Message(player, location, null, null, "Empty"), "{{K|你翻找了{{Y|石筹}}，什么也没找到。}}" + StatusMark),
            (Message(npc, from, null, null, "Seen"), "{{G|软泥怪}}翻找了自己东北边的{{Y|石筹}}。" + StatusMark),
            (Message(npc, from, null, null, "Unseen"), "有人翻找了自己东北边的{{Y|石筹}}。" + StatusMark),
            (Message(player, location, null, map, "Note"), "你翻找了{{Y|石筹}}，从零碎的线索中找到了这处地点。" + StatusMark + "\n\n{{W|地点}}"),
            (Message(npc, from, null, clue, "Note"), "{{G|软泥怪}}翻找了自己东北边的{{Y|石筹}}，从零碎的线索中得出了以下结论。" + StatusMark + "\n\n{{W|线索}}"),
        })
            Check(rendered == (chinese ? expected : "stock scavenging"), "Wrong scavenging result: " + rendered + " / " + expected);
        Console.WriteLine("Scavenging: six native display sites and found, empty, visible, hidden, directional and journal note rendering passed.");
    }

    private static void VerifyCreatureChat(bool chinese, GameObject player, GameObject creature,
        string catalog, string stock, string auditDirectory)
    {
        var chat = new Chat { ParentObject = creature };
        string NameLine(string line) => chinese ? "{{G|软泥怪}}说道：{{|「" + line + "」}}" + StatusMark
            : creature.Does("say") + ", '{{|" + line + "}}'.";
        void Speak(string raw, params string[] expected)
        {
            chat.Says = raw;
            stepOutput.Clear();
            chat.PerformChat(creature, false);
            Check(stepOutput.Select(entry => entry.Message).SequenceEqual(expected) && chat.Says == raw, "Wrong dialogue order or formatting: " + string.Join(" / ", stepOutput));
        }

        Speak("Hi!", NameLine(chinese ? "你好！" : "Hi!"));
        Speak("@first~[stage direction]~last", NameLine("first"), "stage direction", NameLine("last"));
        const string stageDirection = "[Shekhinah turns toward you, His arms wide.]";
        Speak(stageDirection, chinese ? "舍金纳转向你，双臂张开。" + StatusMark : stageDirection[1..^1]);
        if (chinese)
            Speak("［舍金纳转向你，双臂张开。］", "舍金纳转向你，双臂张开。" + StatusMark);
        const string clone = "*You make small talk with =player.reflexive=.";
        var createCopy = AccessTools.DeclaredMethod(typeof(TemporalFugue), nameof(TemporalFugue.CreateFugueCopyOf));
        var copyCode = PatchProcessor.GetOriginalInstructions(createCopy);
        Check(Enumerable.Range(1, copyCode.Count - 1).Any(i => copyCode[i - 1].LoadsConstant(clone)
            && copyCode[i].operand is System.Reflection.ConstructorInfo ctor && ctor.DeclaringType == typeof(Chat)),
            "Temporal Fugue no longer sends its original copy dialogue to the stock Chat constructor.");
        Speak(clone, chinese ? "你和自己闲聊了几句。" + StatusMark : GameText.VariableReplace(clone[1..], creature));
        chat.ShowInShortDescription = true;
        Speak("招牌内容", chinese ? "{{G|软泥怪}}上写着：{{|「招牌内容」}}" + StatusMark : NameLine("招牌内容"));
        foreach (int seed in new[] { 1, 2, 3, 4 })
        {
            Stat.Rand = new Random(seed);
            Stat.Rnd = new Random(seed);
            string line = new[] { "first", "last" }.GetRandomElement();
            var next = (Stat.Rand.Next(), Stat.Rnd.Next());
            Stat.Rand = new Random(seed);
            Stat.Rnd = new Random(seed);
            var description = new GetShortDescriptionEvent();
            chat.Says = "first~last";
            chat.HandleEvent(description);
            string displayed = description.Infix.ToString();
            Check(chinese ? displayed == "\n上面写着「" + line + "」" + StatusMark + "\n" : displayed.Contains("'" + line + "'"),
                "Chat description picked or rendered a different line: " + displayed);
            Check(next == (Stat.Rand.Next(), Stat.Rnd.Next()), "Chat description changed the original random draw.");
        }
        foreach (string raw in new[] { "［{{Y|点了点头}}］", "@［{{Y|点了点头}}］" })
        {
            var description = new GetShortDescriptionEvent();
            chat.Says = raw;
            chat.HandleEvent(description);
            string shown = description.Infix.ToString();
            Check(chat.Says == raw && (chinese
                ? shown == "\n{{Y|点了点头}}" + (raw[0] == '@' ? "" : "\n")
                : shown.Contains("'［{{Y|点了点头}}］'", StringComparison.Ordinal)),
                "Full-width inspection direction was treated as a Chinese inscription or lost its brackets in English: " + shown);
        }
        Console.WriteLine("Chat inspection directions: original sequence and single line, full-width brackets, color and English parity.");
        chat.ShowInShortDescription = false;
        lastPopup = null;
        chat.Says = "Hi!";
        chat.PerformChat(player, true);
        Check(lastPopup == NameLine(chinese ? "你好！" : "Hi!"), "Chat popup did not reuse the log translation: " + lastPopup);
        var overlay = XDocument.Load(Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Objects.xml"));
        var localized = overlay.Descendants("object")
            .SelectMany(obj => obj.Elements("part").Where(part => (string)part.Attribute("Name") == "Chat"
                && part.Attribute("Says") != null).Select(part => ((string)obj.Attribute("Name"), part)))
            .ToDictionary(entry => entry.Item1, entry => entry.part, StringComparer.Ordinal);
        Check((string)overlay.Root.Attribute("Lang") == "zh" && localized.Count == 85,
            "The staged Chinese object chat inventory changed.");
        var rows = new List<string> { "Blueprint,Says,Log,Inspection" };
        static string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
        foreach (string file in new[] { "Furniture.xml", "HiddenObjects.xml", "Walls.xml" })
        {
            foreach (var obj in XDocument.Load(Path.Combine(stock, "ObjectBlueprints", file)).Descendants("object"))
            {
                string blueprint = (string)obj.Attribute("Name");
                if (!localized.TryGetValue(blueprint, out var translated))
                    continue;
                var original = obj.Elements("part").Single(part => (string)part.Attribute("Name") == "Chat");
                var asset = chinese ? translated : original;
                chat.Says = (string)asset.Attribute("Says");
                chat.ShowInShortDescription = (bool?)(translated.Attribute("ShowInShortDescription") is XAttribute option && chinese
                    ? option : original.Attribute("ShowInShortDescription")) == true;
                stepOutput.Clear();
                chat.PerformChat(creature, false);
                Check(stepOutput.Count > 0 && (!chinese || stepOutput.All(line => !line.Message.Contains(" says, ") && !line.Message.Contains(" reads, "))),
                    "Staged object chat failed to display: " + blueprint);
                string inspection = "";
                if (chat.ShowInShortDescription)
                {
                    var description = new GetShortDescriptionEvent();
                    chat.HandleEvent(description);
                    inspection = description.Infix.ToString();
                    Check(inspection.Length > 0 && (!chinese || !inspection.Contains("It reads") && !inspection.Contains("It bears")),
                        "Staged object inspection failed to display: " + blueprint);
                }
                rows.Add(string.Join(",", Csv(blueprint), Csv(chat.Says),
                    Csv(string.Join("\n", stepOutput.Select(line => line.Message))), Csv(inspection)));
            }
        }
        Check(rows.Count == localized.Count + 1, "Some staged object chats have no matching original blueprint.");
        File.WriteAllLines(Path.Combine(auditDirectory, "harmony-object-chat-" + (chinese ? "zh" : "en") + ".csv"), rows);
    }
}
