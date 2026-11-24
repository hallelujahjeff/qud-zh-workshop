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
            VerifyTwoHeadedReasons(chinese, actor, other, workshop);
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

    private static void VerifyTwoHeadedReasons(bool chinese, GameObject actor, GameObject other, string workshop)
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
            if (before != null)
                roots["strings"] = before;
            foreach (string path in workshopPaths)
                DataManager.contents.Remove(path);
            visibleNarrationFixture = null;
            narrativeNames = null;
            for (int index = 0; index < cache.Length; index++)
                cache[index].SetValue(null, saved[index]);
        }
    }

    private sealed class FixtureEmptyEffect : Effect
    {
        public override string GetStateDescription() => null;
    }
}
