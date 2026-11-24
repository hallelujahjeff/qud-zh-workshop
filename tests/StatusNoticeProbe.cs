using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using XRL;
using XRL.Collections;
using XRL.Core;
using XRL.Language;
using XRL.World;
using XRL.World.Anatomy;
using XRL.World.Capabilities;
using XRL.World.Effects;
using XRL.World.Parts;
using XRL.World.Parts.Mutation;

internal static partial class QuestPreviewProbe
{
    private const string StatusMark = "〔第2轮〕";

    private static void VerifyStatusNotices(bool chinese, string workshop)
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
        Gender.Genders = new StringMap<Gender> { ["neuter"] = new Gender("neuter") };
        PronounSet.DefaultPlayer = new PronounSet(_Subjective: "you", _Objective: "you", _PossessiveAdjective: "your");
        try
        {
            VerifyAutoexploreReasons(chinese, core);
            WithWorkshopStatusStrings(chinese, workshop, () =>
            {
                VerifyHostileSpotNotices(chinese, actor, other, core);
                VerifyTwoHeadedReasons(chinese, actor, other);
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

    private static void VerifyAutoexploreReasons(bool chinese, XRLCore core)
    {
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
                (new ShatterMentalArmor(), "{{psionic|psionically cleaved}}", "{{psionic|灵能撕裂}}"),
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
