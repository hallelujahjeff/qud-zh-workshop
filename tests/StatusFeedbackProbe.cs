using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ConsoleLib.Console;
using HarmonyLib;
using XRL;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Core;
using XRL.Rules;
using XRL.UI;
using XRL.World;
using XRL.World.Anatomy;
using XRL.World.Capabilities;
using XRL.World.Effects;
using XRL.World.Parts;

internal static partial class QuestPreviewProbe
{
    private sealed class StatusFeedbackFixture
    {
        internal GameObject Actor;
        internal bool Visible;
        internal string RejectEvent;
        internal bool Save;
        internal int Saves;
        internal readonly List<(string Text, char Color)> Particles = new();
        internal readonly List<string> Popups = new();
    }

    private static StatusFeedbackFixture feedback;

    private static bool FeedbackParticle(GameObject __instance, string Text, char Color, bool IgnoreVisibility,
        float juiceDuration, float floatLength)
    {
        Check(__instance == feedback.Actor && !IgnoreVisibility && juiceDuration == 1.5f && floatLength == -8f,
            "A stock status particle changed its actor, visibility or timing.");
        feedback.Particles.Add((Text, Color));
        return false;
    }

    private static bool FeedbackPopup(string Message, bool LogMessage, bool CopyScrap, bool Capitalize, bool DimBackground)
    {
        Check(!LogMessage && CopyScrap && Capitalize && DimBackground, "A status failure changed its popup channel.");
        feedback.Popups.Add(Message);
        return false;
    }

    private static bool FeedbackIsVisible(GameObject __instance, ref bool __result)
    {
        if (feedback?.Actor != __instance)
            return true;
        __result = feedback.Visible;
        return false;
    }

    private static bool FeedbackCancel(GameObject __instance, string ID, ref bool __result)
    {
        if (feedback?.Actor != __instance || ID != feedback.RejectEvent)
            return true;
        __result = false;
        return false;
    }

    private static bool FeedbackMakeSave(GameObject __instance, string Stat, int Difficulty, string Vs, ref bool __result)
    {
        if (__instance != feedback?.Actor)
            return true;
        Check(Stat == "Toughness" && Difficulty == 12 && Vs == "Stun", "The original stun save inputs changed.");
        feedback.Saves++;
        __result = feedback.Save;
        return false;
    }

    private static void VerifyStatusFeedback(bool chinese, XRLCore core)
    {
        const string mark = "〔第2轮〕";
        var patch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.StatusFeedbackPatch");
        if (patch == null)
            return;
        var stockApply = new[] { typeof(GameObject) };
        var translate = AccessTools.Method(patch, "Translate");
        foreach (var (type, method, args, sites) in new[] {
            (typeof(Cripple), nameof(Cripple.Apply), stockApply, 2),
            (typeof(MobilityImpaired), nameof(MobilityImpaired.Apply), stockApply, 1),
            (typeof(Overburdened), nameof(Overburdened.Apply), stockApply, 1),
            (typeof(Paralyzed), nameof(Paralyzed.Apply), stockApply, 1),
            (typeof(Paralyzed), nameof(Paralyzed.FireEvent), new[] { typeof(Event) }, 1),
            (typeof(Prone), nameof(Prone.Apply), stockApply, 1),
            (typeof(Scintillating), nameof(Scintillating.Apply), stockApply, 1),
            (typeof(Stun), nameof(Stun.Apply), stockApply, 1),
            (typeof(Stun), nameof(Stun.HandleEvent), new[] { typeof(BeginTakeActionEvent) }, 2),
            (typeof(StunGasStun), nameof(StunGasStun.FireEvent), new[] { typeof(Event) }, 1),
            (typeof(Suppressed), nameof(Suppressed.Apply), stockApply, 1),
            (typeof(SynapseSnap), nameof(SynapseSnap.Apply), stockApply, 1),
            (typeof(SynapseSnap), nameof(SynapseSnap.Remove), stockApply, 1),
        })
            Check(PatchProcessor.GetCurrentInstructions(AccessTools.Method(type, method, args)).Count(op => op.Calls(translate)) == sites,
                "A stock status route was not attached: " + type.Name + "." + method);
        var cripple = PatchProcessor.GetCurrentInstructions(AccessTools.Method(typeof(Cripple), nameof(Cripple.Apply), stockApply));
        Check(cripple.Count(op => op.Calls(AccessTools.Method(patch, "CrippleDuration"))) == 1
            && (string)translate.Invoke(null, new object[] { "*custom status*" }) == "*custom status*",
            "The original cripple counter or unmatched text fallback was not preserved.");

        var fixture = new Harmony("hallelujahjeff.qud.zh.status.feedback.fixture");
        void Prefix(MethodBase target, string name, int priority = Priority.Last)
        {
            Check(target != null, "Missing status fixture target for " + name);
            fixture.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), name)) { priority = priority });
        }
        var previous = core.Game;
        var oldPronouns = PronounSet.DefaultPlayer;
        var zone = new Zone(10, 10) { ZoneID = "JoppaWorld.3.3.1.1.10" };
        string Text(string zh, string en, bool tagged = true) => chinese ? zh + (tagged ? mark : "") : en;

        GameObject Person(bool player, bool mobile, bool feet)
        {
            string name = player ? chinese ? "旅人" : "Traveler" : chinese ? "{{Y|旅伴}}" : "{{Y|Companion}}";
            var actor = new GameObject { Render = new Render { DisplayName = name, Visible = true }, GenderName = "neuter", PronounSetName = "" };
            GC.SuppressFinalize(actor);
            actor.SetBlueprint(new GameObjectBlueprint { Name = name, Tags = new Dictionary<string, string>() });
            actor.SetIntProperty("ProperNoun", 1);
            actor.Physics = new Physics { ParentObject = actor, _CurrentCell = zone.GetCell(player ? 4 : 5, 4) };
            actor.AddPart(new Brain { ParentObject = actor, Mobile = mobile }, DoRegistration: false);
            actor.AddPart(new Stomach { ParentObject = actor }, DoRegistration: false);
            if (feet)
            {
                var body = new Body { ParentObject = actor };
                body._Body = new BodyPart(body) { Type = "Feet", Mobility = 1 };
                actor.AddPart(body, DoRegistration: false);
            }
            foreach (var (key, amount) in new[] { ("Energy", 1000), ("Speed", 100), ("MoveSpeed", 100),
                ("DV", 6), ("Agility", 18), ("Intelligence", 17), ("Toughness", 16) })
                actor.Statistics[key] = new Statistic(new StatisticBlueprint { Name = key, Minimum = -1000 }) { Owner = actor, _Value = amount };
            actor.Energy = actor.GetStat("Energy");
            return actor;
        }

        try
        {
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.ParticleText),
                new[] { typeof(string), typeof(char), typeof(bool), typeof(float), typeof(float) }), nameof(FeedbackParticle));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.PlayWorldSound)), nameof(SkipConsumedUi));
            Prefix(AccessTools.Method(typeof(Popup), nameof(Popup.Show)), nameof(FeedbackPopup), Priority.First);
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.IsVisible), Type.EmptyTypes), nameof(FeedbackIsVisible), Priority.First);
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.FireEvent), new[] { typeof(string) }), nameof(FeedbackCancel));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.MakeSave), new[] { typeof(string), typeof(int),
                typeof(GameObject), typeof(string), typeof(string), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(GameObject) }),
                nameof(FeedbackMakeSave));

            var game = Blank<XRLGame>();
            var observer = Person(true, mobile: true, feet: true);
            game.Player = new GamePlayer { _Body = observer };
            game.RegisteredEvents = EventRegistry.Get();
            game.ActionManager = new ActionManager();
            game.StringGameState = new Dictionary<string, string>();
            game.IntGameState = new Dictionary<string, int>();
            core.Game = game;
            PronounSet.DefaultPlayer = new PronounSet(_Subjective: "you", _Objective: "you", _PossessiveAdjective: "your");
            int samples = 0;

            GameObject Start(bool player = true, bool visible = true, bool mobile = true, bool feet = true)
            {
                var actor = Person(player, mobile, feet);
                game.Player._Body = player ? actor : observer;
                game.ActionManager.SkipPlayerTurn = false;
                stepOutput.Clear();
                feedback = new StatusFeedbackFixture { Actor = actor, Visible = visible };
                samples++;
                return actor;
            }

            void One(string zh, string en, char color)
                => Check(feedback.Particles.SequenceEqual(new[] { (Text(zh, en), color) }),
                    "Wrong status particle or color: " + string.Join(",", feedback.Particles) + " expected " + Text(zh, en));
            void Statement(string zh, string en)
            {
                string expected = Text(zh, en, tagged: false);
                Check(stepOutput.Any(row => row.Channel == "log" && ColorUtility.StripFormatting(row.Message).Contains(expected)),
                    "The existing status statement was not used: " + expected + " / " + string.Join(",", stepOutput));
            }

            foreach (var (player, rounds, legal) in new[] { (true, 1, true), (true, 4, true), (false, 3, true), (true, 2, false) })
            {
                var actor = Start(player);
                if (!legal)
                    feedback.RejectEvent = "ApplyCripple";
                var effect = new Cripple(rounds);
                bool applied = actor.ApplyEffect(effect);
                Check(applied == legal && actor.Stat("Speed") == (legal ? 50 : 100)
                    && actor.Energy.BaseValue == (legal ? 0 : 1000),
                    $"Cripple changed the original effect or cost: player {player}, expected apply {legal}, applied {applied}, "
                    + $"speed {actor.Stat("Speed")}, energy {actor.Energy.BaseValue}.");
                if (legal)
                    One("*肢体受创*", "*crippled*", player ? 'R' : 'C');
                else
                    Check(feedback.Particles.Count == 0, "An aborted injury showed a particle.");
                string en = $"You are crippled for {rounds} " + (rounds == 1 ? "turn" : "turns") + "!";
                Check(player && legal ? stepOutput.SequenceEqual(new[] { ("log", Text($"你行动受损，持续{rounds}回合！", en), true) })
                    && lastStepLogColor == "R" : stepOutput.Count == 0, "Cripple duration or original log channel changed.");
                if (legal)
                    Check(actor.RemoveEffect(effect) && actor.Stat("Speed") == 100, "Cripple removal did not restore speed.");
            }

            foreach (var (player, visible, mobile) in new[] { (true, false, true), (false, true, true), (false, false, true), (false, true, false) })
            {
                var actor = Start(player, visible, mobile);
                var impaired = new MobilityImpaired(10);
                Check(actor.ApplyEffect(impaired) == mobile, "Mobility impairment changed its eligibility.");
                if (mobile && (player || visible))
                    One("*行动受限*", "*mobility impaired*", ColorCoding.ConsequentialColorChar(null, actor));
                else
                    Check(feedback.Particles.Count == 0, "A hidden or ineligible target showed a mobility particle.");
                if (mobile)
                    actor.RemoveEffect(impaired);
                feedback.Particles.Clear();
                Check(actor.ApplyEffect(new Overburdened()), "The original burden effect did not apply.");
                if (player || visible)
                    One("*超载*", "*overburdened*", 'K');
                else
                    Check(feedback.Particles.Count == 0, "A hidden target showed a burden particle.");
            }

            foreach (var (voluntary, feet) in new[] { (false, true), (true, true), (false, false) })
            {
                var actor = Start(feet: feet);
                var effect = new Prone(Voluntary: voluntary);
                bool applied = actor.ApplyEffect(effect);
                bool movementShift = actor.GetStat("MoveSpeed").Shifts?.Any(shift => shift.Amount == 80) == true;
                Check(applied == feet && actor.Stat("Agility") == (feet ? 12 : 18)
                    && actor.Stat("DV") == (feet ? 1 : 6) && movementShift == feet
                    && actor.Energy.BaseValue == 1000, $"Prone changed stats or turn energy: feet {feet}, voluntary {voluntary}, "
                    + $"applied {applied}, agility {actor.Stat("Agility")}, DV {actor.Stat("DV")}, speed {actor.Stat("MoveSpeed")}, energy {actor.Energy.BaseValue}.");
                if (!voluntary && feet)
                    One("*被击倒*", "*knocked prone*", ColorCoding.ConsequentialColorChar(null, actor));
                else
                    Check(feedback.Particles.Count == 0, "Voluntary or failed prone emitted a knockdown particle.");
                if (feet)
                    Statement(voluntary ? "你躺了下来" : "你被击倒了", voluntary ? "You lie down" : "You are knocked prone");
            }

            var hero = Start();
            var paralysis = new Paralyzed { Duration = 3 };
            int priorDV = Stats.GetCombatDV(hero);
            bool paralyzed = hero.ApplyEffect(paralysis);
            Check(paralyzed && hero.HasEffect<Paralyzed>() && hero.Stat("DV") == 6 - Math.Max(priorDV, 0),
                $"Paralysis lost the original modifier: previous DV {priorDV}, applied {paralyzed}, apparent DV {hero.Stat("DV")}, penalty {paralysis.DVPenalty}.");
            One("*麻痹*", "*paralyzed*", ColorCoding.ConsequentialColorChar(null, hero));
            Statement("你麻痹了！", "You are paralyzed!");
            stepOutput.Clear();
            var turn = new BeginTakeActionEvent { Object = hero };
            paralysis.HandleEvent(turn);
            Check(turn.PreventAction && stepOutput.Count == 1
                && stepOutput[0].Message == Text("你{{C|麻痹}}了。", "You are {{C|paralyzed}}.", tagged: false),
                "The existing paralysis turn notice or original action gate changed.");
            foreach (string permission in new[] { "CanChangeBodyPosition", "CanMoveExtremities" })
            foreach (bool show in new[] { false, true })
            {
                feedback.Popups.Clear();
                Check(!paralysis.FireEvent(Event.New(permission).SetFlag("ShowMessage", show))
                    && feedback.Popups.SequenceEqual(show ? new[] { Text("你{{C|麻痹}}了！", "You are {{C|paralyzed}}!") } : Array.Empty<string>()),
                    "The original paralysis movement popup or quiet failure changed.");
            }
            Check(hero.RemoveEffect(paralysis) && hero.Stat("DV") == 6, "Paralysis did not restore DV.");

            foreach (var (save, permanent) in new[] { (false, false), (true, false), (false, true) })
            {
                var actor = Start(player: false);
                var effect = new Stun(permanent ? 9999 : 3, 12) { Object = actor };
                feedback.Save = save;
                bool allowed = effect.HandleEvent(new BeginTakeActionEvent { Object = actor });
                Check(allowed == save && effect.Duration == (save ? 0 : permanent ? 9999 : 2)
                    && feedback.Saves == 1 && actor.Energy.BaseValue == (save ? 1000 : 0), "The stun save or parent turn behavior changed.");
                if (save)
                    One("*通过眩晕豁免*", "*made save vs. stun*", ColorCoding.ConsequentialColorChar(actor));
                else
                {
                    One("*仍在眩晕*", "*remains stunned*", ColorCoding.ConsequentialColorChar(null, actor));
                    Statement("旅伴依然眩晕！", "Companion remains stunned!");
                }
            }
            foreach (var (density, canceled) in new[] { (61, false), (60, false), (40, false), (61, true) })
            {
                var actor = Start();
                var effect = new StunGasStun(density);
                Check(actor.ApplyEffect(effect), "Stun gas effect did not register.");
                feedback.RejectEvent = canceled ? "ApplyStun" : null;
                bool stops = density > 60 && !canceled;
                Check(effect.FireEvent(Event.New("CommandTakeAction")) != stops && effect.Duration == 0
                    && actor.Energy.BaseValue == (stops ? 0 : 1000) && actor.Stat("Speed") == (stops || canceled ? 100 : density > 40 ? 40 : 70),
                    "The original stun gas density or immunity behavior changed.");
                if (stops)
                {
                    One("*眩晕*", "*stunned*", ColorCoding.ConsequentialColorChar(null, actor));
                    Statement("你被震得眩晕了！", "You are stunned!");
                }
                else
                    Check(feedback.Particles.Count == 0, "Low density or immunity emitted a stun particle.");
            }

            hero = Start();
            Check(hero.ApplyEffect(new Scintillating()) && hero.Energy.BaseValue == 0 && game.ActionManager.SkipPlayerTurn,
                "Scintillation changed its original turn cost.");
            One("*闪耀*", "*scintillating*", ColorCoding.ConsequentialColorChar(hero));
            Statement("你开始闪耀出虹彩！", "You start scintillating in prismatic hues!");
            foreach (bool mobile in new[] { false, true })
            {
                var actor = Start(mobile: mobile);
                Check(actor.ApplyEffect(new Suppressed(2)) == mobile && actor.Energy.BaseValue == 1000,
                    "Suppression changed its original application or turn cost.");
                if (mobile)
                {
                    One("*受到压制*", "*suppressed*", ColorCoding.ConsequentialColorChar(null, actor));
                    Statement("你被压制了！", "You are suppressed!");
                }
                else
                    Check(feedback.Particles.Count == 0, "An immobile target gained a suppression particle.");
            }
            hero = Start();
            var synapse = new SynapseSnap(5);
            Check(hero.ApplyEffect(synapse) && hero.Stat("Agility") == 22 && hero.Stat("Intelligence") == 21,
                "Synapse snap changed the two applied stat bonuses.");
            One("*突触断裂*", "*synapse snap*", 'W');
            feedback.Particles.Clear();
            Check(hero.RemoveEffect(synapse) && hero.Stat("Agility") == 18 && hero.Stat("Intelligence") == 17,
                "Synapse snap changed how the two stat bonuses are removed.");
            One("*突触断裂消退*", "*synapse snap wore off*", 'r');
            System.Console.WriteLine($"Status feedback: {samples} stock scenarios, 14 particle bindings, saves, immunity, durations and reversal passed.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            feedback = null;
            stepOutput.Clear();
            PronounSet.DefaultPlayer = oldPronouns;
            core.Game = previous;
        }
    }
}
