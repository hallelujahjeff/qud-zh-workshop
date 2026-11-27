using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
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
using XRL.Rules;
using XRL.Templates;
using XRL.UI;
using XRL.World;
using XRL.World.Anatomy;
using XRL.World.Capabilities;
using XRL.World.Effects;
using XRL.World.Parts;
using XRL.World.Parts.Mutation;
using XRL.World.Parts.Skill;
using XRL.World.Text;
using XRL.World.Tinkering;
using Strings = XRL.Language.Strings;
using TurretAttackGoal = XRL.World.AI.GoalHandlers.Kill;

internal static partial class QuestPreviewProbe
{
    private sealed class StatusFeedbackFixture
    {
        internal GameObject Actor;
        internal GameObject OtherVisible;
        internal bool Visible;
        internal string RejectEvent;
        internal bool Save;
        internal int Saves;
        internal (string Stat, int Difficulty, string Vs) SaveInputs = ("Toughness", 12, "Stun");
        internal int LogsAtParticle;
        internal bool PopupLogs;
        internal readonly List<string> Failures = new();
        internal (GameObject Item, string Reason, string ThirdPerson, string Display, int LogCount) RustDeath;
        internal readonly List<(string Text, char Color)> Particles = new();
        internal readonly List<string> Popups = new();
    }

    private static StatusFeedbackFixture feedback;
    private sealed class MeleeAbilityFixture
    {
        internal bool Axe;
        internal bool Mismatched;
        internal string Direction;
        internal string Title;
        internal string Confirmation;
        internal GameObject Shield;
        internal GameObject PrimaryCudgel;
        internal int BackswingChance;
        internal int Backswings;
        internal int Radials;
    }

    private static MeleeAbilityFixture meleeAbility;

    private static bool MeleePrimary(string Type, ref bool __result)
    {
        __result = Type == "LongBlades" || Type == "Axe" && meleeAbility.Axe
            || Type == "Cudgel" && meleeAbility.PrimaryCudgel != null;
        return false;
    }

    private static bool BackswingPrimary(GameObject __instance, ref bool __result)
    {
        __result = __instance == meleeAbility.PrimaryCudgel;
        return false;
    }

    private static bool BackswingChance(string Type, int Chance, ref int __result)
    {
        if (Type != "Skill Backswing")
            return true;
        Check(Chance == 25, "Backswing changed its original base probability.");
        __result = meleeAbility.BackswingChance;
        return false;
    }

    private static bool CaptureBackswing(GameObject Attacker, GameObject Defender, GameObject Weapon, string Properties,
        bool Primary, ref MeleeAttackResult __result)
    {
        Check(Attacker == feedback.OtherVisible && Defender == feedback.Actor && Weapon == meleeAbility.PrimaryCudgel
            && Primary && Properties == null && stepOutput.Count == 1, "Backswing changed the follow-up attack or its order.");
        meleeAbility.Backswings++;
        __result = default;
        return false;
    }

    private static bool MeleePhase(ref bool __result)
    {
        __result = !meleeAbility.Mismatched;
        return false;
    }

    private static bool MeleeShield(ref GameObject __result)
    {
        __result = meleeAbility.Shield;
        return false;
    }

    private static bool MeleeNoPrimaryWeapon(ref GameObject __result)
    {
        __result = null;
        return false;
    }

    private static bool MeleePicker(string Label, ref string __result)
    {
        meleeAbility.Title = Label;
        __result = meleeAbility.Direction;
        return false;
    }

    private static bool MeleeDeclineSelf(string Message, ref DialogResult __result)
    {
        meleeAbility.Confirmation = Message;
        __result = DialogResult.No;
        return false;
    }

    private static bool MeleeStockDazeDiagnostic(string Message)
        => !Message.StartsWith("Message Expect Dazed Effect Apply expected(", StringComparison.Ordinal);

    private static bool MeleeRadials()
    {
        meleeAbility.Radials++;
        return false;
    }

    private static bool BerserkNoticeParticle(string Text)
    {
        feedback.Particles.Add((Text, default));
        feedback.LogsAtParticle = stepOutput.Count;
        return false;
    }

    private sealed class LongBladeFixture
    {
        internal GameObject Blade, Victim;
        internal Cell Pick, TargetCell;
        internal string Title, Direction;
        internal bool OnlyIgnoringFlight, Move;
        internal int Moves, Pushes, Attacks;
    }

    private static LongBladeFixture longBlade;

    private static bool FindLongBlade(ref GameObject __result) { __result = longBlade.Blade; return false; }
    private static bool HasLongBlade(ref bool __result) { __result = longBlade.Blade != null; return false; }
    private static bool LongBladeCanMove(ref bool __result) { __result = true; return false; }
    private static bool LongBladePhase(ref bool __result) { __result = false; return false; }

    private static bool LongBladePickCell(string Label, ref Cell __result)
    {
        longBlade.Title = Label;
        __result = longBlade.Pick;
        return false;
    }

    private static bool LongBladePickDirection(string Label, ref string __result)
    {
        longBlade.Title = Label;
        __result = longBlade.Direction;
        return false;
    }

    private static bool LongBladeTarget(Cell __instance, bool IgnoreFlight, ref GameObject __result)
    {
        __result = __instance == longBlade.TargetCell && (!longBlade.OnlyIgnoringFlight || IgnoreFlight) ? longBlade.Victim : null;
        return false;
    }

    private static bool LongBladeMove(Cell targetCell, ref bool __result)
    {
        Check(targetCell == longBlade.Pick, "Aggressive lunge changed the original middle cell.");
        longBlade.Moves++;
        __result = longBlade.Move;
        return false;
    }

    private static bool LongBladePush(int MaxDistance, bool IgnoreGravity, bool Involuntary, ref bool __result)
    {
        Check(MaxDistance == 1 && IgnoreGravity && !Involuntary, "Defensive lunge changed the original retreat conditions.");
        longBlade.Pushes++;
        __result = false;
        return false;
    }

    private static bool LongBladeAttack(GameObject Defender, GameObject Weapon, string Properties, bool Primary, ref MeleeAttackResult __result)
    {
        Check(Defender == longBlade.Victim && Weapon == longBlade.Blade && Properties == "Autohit,Autopen" && Primary,
            "Dueling swipe changed the original weapon, target, or hit properties.");
        longBlade.Attacks++;
        __result = default;
        return false;
    }

    private enum KickbackOutcome { Through, Saved, Immovable, PushFailed, Pushed }

    private static GameObject kickbackSubject;
    private static GameObject kickbackTarget;
    private static KickbackOutcome kickbackOutcome;
    private static int kickbackPushes;
    private static int kickbackDustPuffs;

    private static bool KickbackPhase(GameObject __instance, ref bool __result)
    {
        if (__instance != kickbackSubject)
            return true;
        __result = kickbackOutcome != KickbackOutcome.Through;
        return false;
    }

    private static bool KickbackCanMove(GameObject __instance, ref bool __result)
    {
        if (__instance != kickbackTarget)
            return true;
        __result = kickbackOutcome != KickbackOutcome.Immovable;
        return false;
    }

    private static bool KickbackPush(GameObject __instance, string Direction, int Force, int MaxDistance,
        bool IgnoreGravity, bool Involuntary, GameObject Actor, ref bool __result)
    {
        if (__instance != kickbackTarget)
            return true;
        Check(Direction == "E" && Force == 950 && MaxDistance == 4 && !IgnoreGravity && Involuntary && Actor == null,
            "Kickback changed the original push arguments.");
        kickbackPushes++;
        __result = kickbackOutcome == KickbackOutcome.Pushed;
        return false;
    }

    private static bool KickbackDust(GameObject __instance)
    {
        if (__instance != kickbackTarget)
            return true;
        Check(kickbackPushes == 1 && stepOutput.Count == 0, "Kickback changed the dust or log order.");
        kickbackDustPuffs++;
        return false;
    }

    private static void VerifyKickback(bool chinese, GameObject player, GameObject actor, GameObject target, GameObject footless)
    {
        var harmony = new Harmony("hallelujahjeff.qud.zh.kickback.fixture");
        void Prefix(string method, string adapter, params Type[] types)
            => harmony.Patch(AccessTools.Method(typeof(GameObject), method, types.Length > 0 ? types : null),
                prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), adapter)));
        var caller = AccessTools.DeclaredMethod(typeof(Tactics_Kickback), nameof(Tactics_Kickback.HandleEvent),
            new[] { typeof(BeforeFireMissileWeaponsEvent) });
        var patch = typeof(HallelujahJeff.QudZhWorkshopProbe.KickbackNoticePatch);
        Check(PatchProcessor.GetCurrentInstructions(caller).Count(op => op.Calls(AccessTools.Method(patch, "Emit"))) == 9,
            "An original Kickback notice was not attached.");

        actor.Render.DisplayName = chinese ? "{{G|斥候}}〔本轮〕" : "{{G|Scout}}";
        target.Render.DisplayName = chinese ? "{{B|裂角}}〔本轮〕" : "{{B|Rifthorn}}";
        player.Render.DisplayName = chinese ? "{{R|旅人}}" : "{{R|Traveler}}";
        foreach (var entity in new[] { player, actor, target })
        {
            entity.Flags |= 2;
            entity.Statistics["Strength"] = new Statistic(new StatisticBlueprint { Name = "Strength" }) { Owner = entity, _Value = 19 };
        }
        int scenarios = 0;

        void Run(KickbackOutcome outcome, GameObject source, GameObject victim, bool visible = true, bool inRange = true)
        {
            kickbackSubject = source;
            kickbackTarget = victim;
            kickbackOutcome = outcome;
            kickbackPushes = kickbackDustPuffs = 0;
            var cell = source.CurrentCell;
            var oldCell = victim.CurrentCell;
            victim.Physics._CurrentCell = cell.GetCellFromDirection("E");
            if (!inRange)
                victim.Physics._CurrentCell = victim.CurrentCell.GetCellFromDirection("E");
            feedback = new StatusFeedbackFixture { Actor = victim, OtherVisible = source, Visible = visible,
                Save = outcome == KickbackOutcome.Saved, SaveInputs = ("Strength", 15, "Kickback Knockback") };
            stepOutput.Clear();
            var skill = new Tactics_Kickback { ParentObject = source };
            bool accepted = skill.HandleEvent(new BeforeFireMissileWeaponsEvent { Actor = source, ApparentTarget = victim });
            victim.Physics._CurrentCell = oldCell;
            bool active = inRange && source != footless;
            bool resisted = outcome is KickbackOutcome.Saved or KickbackOutcome.Immovable or KickbackOutcome.PushFailed;
            bool push = active && (outcome is KickbackOutcome.PushFailed or KickbackOutcome.Pushed);
            Check(accepted && feedback.Saves == (active && outcome != KickbackOutcome.Through && outcome != KickbackOutcome.Immovable ? 1 : 0)
                && kickbackPushes == (push ? 1 : 0) && kickbackDustPuffs == (active && outcome == KickbackOutcome.Pushed ? 1 : 0),
                "Kickback changed its original save, push, or dust branch.");

            bool own = source == player;
            bool received = victim == player;
            string subject = own ? "你" : "{{G|斥候}}";
            if (source.Holder == player && !own)
                subject = "你的" + subject;
            string destination = received ? "你" : "{{B|裂角}}";
            string kick = own ? "You kick" : source.Does("kick");
            string englishTarget = received ? "you" : victim.t();
            string Format(string zh, string en) => chinese ? zh + StatusMark : en;
            var expected = new List<string>();
            if (active && (own || received || visible))
            {
                if (outcome == KickbackOutcome.Through)
                    expected.Add(Format(subject + "一脚踢向" + destination + "，这一脚却穿了过去。",
                        kick + " at " + englishTarget + ", but the kick passes through " + victim.them + "."));
                else if (!resisted)
                    expected.Add(Format(subject + "一脚踢退了" + destination + "。", kick + " " + englishTarget + " backwards."));
                else
                {
                    string held = victim.does("hold", Pronoun: true, WithoutTitles: true, Short: true) + " " + victim.its + " ground.";
                    string playerText = subject + "一脚踢向你，你却站稳了脚跟。";
                    string observerText = subject + "一脚踢向" + destination + "，却没能踢退对方。";
                    if (own || received)
                        expected.Add(received ? Format(playerText, kick + " at you, but you hold your ground.")
                            : Format(observerText, kick + " at " + victim.t() + ", but " + held));
                    if (visible)
                        expected.Add(Format(received ? playerText : observerText,
                            source.Does("kick") + " at " + victim.t() + ", but " + held));
                }
            }
            Check(stepOutput.SequenceEqual(expected.Select(message => ("log", message, true)))
                && (expected.Count == 0 || lastStepLogColor == null),
                "Incorrect Kickback log for " + outcome + ": " + string.Join(" | ", stepOutput)
                + " expected " + string.Join(" | ", expected));
            scenarios++;
        }

        try
        {
            Prefix(nameof(GameObject.PhaseMatches), nameof(KickbackPhase), typeof(GameObject));
            Prefix(nameof(GameObject.CanBeInvoluntarilyMoved), nameof(KickbackCanMove));
            Prefix(nameof(GameObject.Push), nameof(KickbackPush));
            Prefix(nameof(GameObject.DustPuff), nameof(KickbackDust));
            foreach (var outcome in new[] { KickbackOutcome.Through, KickbackOutcome.Saved, KickbackOutcome.Pushed })
            {
                Run(outcome, player, target);
                Run(outcome, actor, player);
                Run(outcome, actor, target, visible: false);
                actor.Physics._Equipped = player;
                Run(outcome, actor, target);
                actor.Physics._Equipped = null;
            }
            Run(KickbackOutcome.Immovable, player, target, visible: false);
            Run(KickbackOutcome.PushFailed, actor, target);
            Run(KickbackOutcome.Saved, actor, player, visible: false);
            Gender.Genders["kickback-plural"] = new Gender("kickback-plural", _Plural: true,
                _Subjective: "they", _Objective: "them", _PossessiveAdjective: "their");
            target.GenderName = "kickback-plural";
            target.SetIntProperty("ProperNoun", 0);
            Run(KickbackOutcome.Through, player, target);
            Run(KickbackOutcome.Saved, player, target);
            Run(KickbackOutcome.Pushed, actor, target, inRange: false);
            Run(KickbackOutcome.Pushed, footless, target);
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
            actor.Physics._Equipped = null;
            Gender.Genders.Remove("kickback-plural");
            kickbackSubject = kickbackTarget = null;
        }
        System.Console.WriteLine($"Kickback: {scenarios} stock phase, resistance, movement, visibility and perspective scenarios passed.");
    }

    private static void VerifyLongBladeCommands(bool chinese, GameObject player, GameObject witness, GameObject target)
    {
        var harmony = new Harmony("hallelujahjeff.qud.zh.long-blade.fixture");
        void Prefix(Type type, string method, string adapter, params Type[] types)
        {
            var original = AccessTools.Method(type, method, types.Length == 0 ? null : types);
            Check(original != null, "Missing long blade boundary " + method);
            harmony.Patch(original, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), adapter)) { priority = Priority.First });
        }
        var command = AccessTools.DeclaredMethod(typeof(LongBladesCore), nameof(LongBladesCore.FireEvent));
        var displayPatch = typeof(HallelujahJeff.QudZhWorkshopProbe.LongBladeNoticePatch);
        Check(PatchProcessor.GetCurrentInstructions(command).Count(op => op.operand is MethodInfo info && info.DeclaringType == displayPatch) == 29,
            "An original long blade display route was not bound.");
        var blade = new GameObject();
        GC.SuppressFinalize(blade);
        target.Render.DisplayName = chinese ? "{{B|裂角}}〔本轮〕" : "{{B|Rifthorn}}";
        string targetName = chinese ? "{{B|裂角}}" : "{{B|Rifthorn}}";
        string Text(string zh, string en, bool tagged = true) => chinese ? zh + (tagged ? StatusMark : "") : en;
        string Plain(string text) => ColorUtility.StripFormatting(text);
        void Reset(GameObject actor, bool visible = true)
        {
            feedback = new StatusFeedbackFixture { Actor = actor, Visible = visible, PopupLogs = true };
            stepOutput.Clear();
            actor.Energy.BaseValue = 1000;
            Cell near = actor.CurrentCell.GetCellFromDirection("E");
            longBlade = new LongBladeFixture { Blade = blade, Victim = target, Direction = "E", Pick = near, Move = true };
        }
        void PopupIs(string expected)
            => Check(feedback.Popups.Count == 1 && Plain(feedback.Popups[0]) == Plain(expected),
                "Wrong long blade popup: " + string.Join(" | ", feedback.Popups) + " / " + expected);
        void LogIs(string expected)
            => Check(stepOutput.Count > 0 && Plain(stepOutput[^1].Message) == Plain(expected),
                "Wrong long blade log: " + string.Join(" | ", stepOutput) + " / " + expected);
        bool Act(LongBladesCore part, string action) => part.FireEvent(Event.New(action));
        try
        {
            Prefix(typeof(GameObject), nameof(GameObject.HasPrimaryWeaponOfType), nameof(HasLongBlade));
            Prefix(typeof(GameObject), nameof(GameObject.GetPrimaryWeaponOfType), nameof(FindLongBlade), typeof(string));
            Prefix(typeof(GameObject), nameof(GameObject.CanMoveExtremities), nameof(LongBladeCanMove));
            Prefix(typeof(GameObject), nameof(GameObject.PhaseMatches), nameof(LongBladePhase), typeof(GameObject));
            Prefix(typeof(GameObject), nameof(GameObject.PhaseAndFlightMatches), nameof(LongBladePhase));
            Prefix(typeof(GameObject), nameof(GameObject.DirectMoveTo), nameof(LongBladeMove),
                typeof(Cell), typeof(int), typeof(bool), typeof(bool), typeof(bool), typeof(GameObject));
            Prefix(typeof(GameObject), nameof(GameObject.Gravitate), nameof(SkipConsumedUi));
            Prefix(typeof(Physics), nameof(Physics.Push), nameof(LongBladePush));
            Prefix(typeof(Cell), nameof(Cell.GetCombatTarget), nameof(LongBladeTarget));
            Prefix(typeof(Popup), nameof(Popup.ShowFail), nameof(ContainmentPopupFail));
            Prefix(AccessTools.TypeByName("Extensions"), "ShowFailure", nameof(ContainmentShowFailure), typeof(GameObject), typeof(string));
            Prefix(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.PickDirection), nameof(LongBladePickCell), typeof(string), typeof(GameObject));
            Prefix(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.PickDirectionS), nameof(LongBladePickDirection), typeof(string), typeof(GameObject));
            Prefix(typeof(Combat), nameof(Combat.MeleeAttackWithWeapon), nameof(LongBladeAttack));
            Prefix(typeof(Disarming), nameof(Disarming.Disarm), nameof(SkipConsumedUi));

            var self = new LongBladesCore { ParentObject = player };
            foreach (string stance in new[] { "Aggressive", "Defensive", "Dueling" })
            {
                Reset(player);
                longBlade.Blade = null;
                Check(!Act(self, "Command" + stance + "Stance") && player.Energy.BaseValue == 1000, "The unarmed stance gate changed.");
                PopupIs(Text("必须装备长刃才能切换架势。", "You must have a long blade equipped to switch stances."));
            }
            foreach (var (action, zh, en) in new[] { ("Lunge", "突刺", "lunge"), ("Swipe", "挥击", "swipe") })
            {
                Reset(player);
                longBlade.Blade = null;
                Check(!Act(self, "Command" + action)
                    && feedback.Failures.SequenceEqual(new[] { Text($"主手必须装备长刃才能{zh}。", $"You must have a long blade equipped in your primary hand to {en}.") }),
                    "The unarmed long blade action gate changed.");
            }
            Reset(player);
            longBlade.Blade = null;
            Check(!Act(self, "CommandDeathblow"), "An unarmed player activated En garde.");
            PopupIs(Text("必须装备长刃才能进入备战姿态。", "You must have a long blade equipped to effectively yell out 'En garde!'"));

            foreach (string mode in new[] { "aggressive", "defensive", "dueling" })
            foreach (bool onlyFlying in mode == "defensive" ? new[] { false } : new[] { false, true })
            {
                Reset(player);
                self.currentStance = mode;
                longBlade.TargetCell = onlyFlying ? mode == "aggressive" ? longBlade.Pick.GetCellFromDirection("E") : longBlade.Pick : null;
                longBlade.OnlyIgnoringFlight = onlyFlying;
                Check(!Act(self, "CommandLunge") && player.Energy.BaseValue == 1000 && longBlade.Title == Text("突刺", "Lunge"),
                    "A missing lunge target changed the original direction, return or energy.");
                PopupIs(mode == "defensive" ? Text("那个方向没有可以借势撤离的目标。", "There's nothing there to lunge away from.")
                    : onlyFlying ? Text("那个方向没有你能够突刺的目标。", "There's nothing there you can lunge at.")
                    : Text("那个方向没有突刺目标。", "There's nothing there to lunge at."));
            }
            Reset(player);
            self.currentStance = "aggressive";
            longBlade.TargetCell = longBlade.Pick;
            Check(!Act(self, "CommandLunge") && longBlade.Moves == 0, "The aggressive lunge ignored its original obstruction.");
            PopupIs(Text("你无法越过" + targetName + "发动突刺。", "You can't aggressively lunge through " + target.the + target.ShortDisplayName + "."));
            Reset(player);
            self.currentStance = "";
            Check(!Act(self, "CommandLunge"), "A player lunged without a stance.");
            LogIs(Text("你必须摆出长刃架势才能使用这项能力。", "You must be in a long blade stance to use that ability.", tagged: false));
            Reset(player);
            Check(!Act(self, "CommandSwipe"), "A player used swipe without a stance.");
            PopupIs(Text("必须摆出长刃架势才能使用这项能力。", "You must be in a long blade stance to use that ability."));

            foreach (bool onlyFlying in new[] { false, true })
            {
                Reset(player);
                self.currentStance = "dueling";
                longBlade.TargetCell = onlyFlying ? longBlade.Pick : null;
                longBlade.OnlyIgnoringFlight = onlyFlying;
                Check(!Act(self, "CommandSwipe") && longBlade.Title == Text("挥击", "Swipe") && player.Energy.BaseValue == 1000,
                    "Dueling swipe unexpectedly fired at a missing target.");
                PopupIs(onlyFlying ? Text("那个方向没有你能够挥击的目标。", "There's nothing there you can swipe at.")
                    : Text("那个方向没有挥击目标。", "There's nothing there to swipe at."));
            }
            Reset(player);
            longBlade.Pick = null;
            Check(!Act(self, "CommandSwipe") && feedback.Popups.Count == 0 && player.Energy.BaseValue == 1000,
                "Canceling the swipe direction changed output or energy.");
            Reset(player);
            longBlade.TargetCell = longBlade.Pick;
            Act(self, "CommandSwipe");
            Check(longBlade.Attacks == 1 && player.Energy.BaseValue < 1000, "Dueling swipe did not issue its original attack.");
            LogIs(Text("你挥刀斩向" + targetName + "。", "You swipe your blade at " + target.the + target.ShortDisplayName + "."));

            foreach (var (actor, visible) in new[] { (player, true), (witness, true), (witness, false) })
            {
                bool own = actor == player;
                var part = new LongBladesCore { ParentObject = actor, currentStance = "aggressive" };
                string subject = NativeParameterName(actor);
                string stockSubject = actor.The + actor.ShortDisplayName;
                void LungeAt()
                {
                    string expected = Text((own ? "你" : subject) + "向" + targetName + "突刺。",
                        (own ? "You lunge" : stockSubject + actor.GetVerb("lunge")) + " at " + target.the + target.ShortDisplayName + ".");
                    Check(stepOutput.Count > 0 && Plain(stepOutput[0].Message) == Plain(expected),
                        "The original lunge did not emit its target announcement first: " + string.Join(" | ", stepOutput));
                }
                foreach (bool interrupted in new[] { true, false })
                {
                    Reset(actor, visible);
                    longBlade.TargetCell = longBlade.Pick.GetCellFromDirection("E");
                    longBlade.Move = !interrupted;
                    var action = Event.New("CommandLunge");
                    Check(part.FireEvent(action) == !interrupted && longBlade.Moves == 1 && action.InterfaceExitRequested()
                        && (actor.Energy.BaseValue < 1000) == !interrupted, "Aggressive lunge changed its original exit, movement or cost.");
                    if (visible)
                        LungeAt();
                    string zh = (own ? "你" : subject) + (interrupted ? "的突刺被打断了。" : "的突刺穿过了" + targetName + "。");
                    string en = (own ? "Your" : Grammar.MakePossessive(stockSubject))
                        + (interrupted ? " lunge is interrupted." : " lunge passes through " + target.the + target.ShortDisplayName + ".");
                    if (own)
                        PopupIs(Text(zh, en, tagged: !interrupted));
                    else if (visible)
                        LogIs(Text(zh, en));
                    else
                        Check(stepOutput.Count == 0 && feedback.Popups.Count == 0, "An unseen aggressive lunge emitted narration.");
                }
                if (visible)
                {
                    Reset(actor);
                    part.currentStance = "dueling";
                    longBlade.TargetCell = longBlade.Pick;
                    Act(part, "CommandLunge");
                    LungeAt();
                    string expected = Text((own ? "你" : subject) + "的突刺穿过了" + targetName + "。",
                        (own ? "Your" : Grammar.MakePossessive(stockSubject)) + " lunge passes through " + target.the + target.ShortDisplayName + ".");
                    if (own)
                        PopupIs(expected);
                    else
                        LogIs(expected);
                }
                Reset(actor, visible);
                part.currentStance = "defensive";
                longBlade.TargetCell = longBlade.Pick;
                Act(part, "CommandLunge");
                Check(longBlade.Pushes == 1 && actor.Energy.BaseValue < 1000, "Defensive lunge lost its original retreat or cost.");
                if (visible)
                    LogIs(Text((own ? "你" : subject) + "从" + targetName + "身旁猛然撤开。",
                        (own ? "You lunge" : stockSubject + actor.GetVerb("lunge")) + " away from " + target.the + target.ShortDisplayName + "."));
                foreach (bool defensive in new[] { false, true })
                {
                    Reset(actor, visible);
                    part.currentStance = defensive ? "defensive" : "aggressive";
                    Act(part, "CommandSwipe");
                    Check(actor.Energy.BaseValue < 1000, "Swipe stopped spending its original action time.");
                    if (!visible)
                        Check(stepOutput.Count == 0, "An unseen swipe emitted narration.");
                    else
                    {
                        string en = own ? defensive ? "You swipe your blade in the air, pushing your enemies backward."
                            : "You aggressively swipe your blade in the air."
                            : stockSubject + (defensive ? "" : " aggressively") + actor.GetVerb("swipe") + " " + actor.its
                                + (defensive ? " blade in the air, pushing " + actor.its + " foes backward." : " blade in the air.");
                        string zh = own ? defensive ? "你朝空中挥剑，将敌人击退。" : "你猛地挥剑劈向空中。"
                            : subject + (defensive ? "朝空中挥刀，逼退了敌人。" : "朝空中猛挥一刀。");
                        LogIs(Text(zh, en, tagged: !own));
                        Check(lastStepLogColor == (own ? "G" : "R"), "Swipe changed its original visibility color.");
                    }
                }
                Reset(actor, visible);
                Act(part, "CommandDeathblow");
                Check(part.Ultmode == 10 && actor.HasEffect<LongbladeEffect_EnGarde>(), "En garde lost its original duration or effect.");
                Check(feedback.Particles.Count == (visible ? 1 : 0), "The En garde particle changed visibility.");
                if (visible)
                    Check(feedback.Particles.Single() == (Text("准备接招！", "En garde!"), 'W'), "The En garde particle changed text or color.");
                if (own)
                    LogIs(Text("准备接招！", "En garde!", tagged: false));
                foreach (int turns in new[] { 4, 1, 0 })
                {
                    stepOutput.Clear();
                    part.Ultmode = turns + 1;
                    Act(part, "BeginTakeAction");
                    Check(part.Ultmode == turns && actor.HasEffect<LongbladeEffect_EnGarde>() == (turns > 0),
                        "The guard countdown did not preserve its original lifetime.");
                    if (turns > 0 && own)
                        LogIs(Text($"备战姿态还会持续{turns}回合。",
                            turns == 1 ? "1 turn remains until your guard is down." : $"{turns} turns remain until your guard is down."));
                    else
                        Check(stepOutput.Count == 0, "A guard countdown outside its original player branch displayed.");
                }
            }
            if (chinese)
            {
                var previousHolder = witness.Physics.InInventory;
                try
                {
                    Reset(witness);
                    witness.Physics.InInventory = target;
                    var heldWeapon = new LongBladesCore { ParentObject = witness, currentStance = "aggressive" };
                    Act(heldWeapon, "CommandSwipe");
                    Check(stepOutput.Count == 0, "An actor held off-map gained a swipe log.");
                    string expected = NarrativeDisplayPatch.ArchiveActionActor(witness) + "朝空中猛挥一刀。" + StatusMark;
                    var observed = AccessTools.DeclaredMethod(displayPatch, "Observed");
                    string display = (string)observed.Invoke(null, new object[] { new[] { "stock swipe" }, heldWeapon, null, "AggressiveSwipe" });
                    Check(display == expected, "A long-blade swipe lost its original colored holder or actor: " + display);
                }
                finally
                {
                    witness.Physics.InInventory = previousHolder;
                }
            }
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
            longBlade = null;
        }
        Console.WriteLine("Long blades: original stance, lunge, three swipes and en garde outputs with equipment, visibility, phase, duration, movement, energy and English fallback.");
    }

    private static void VerifyMeleeAbilityNotices(bool chinese, GameObject player, GameObject witness)
    {
        var harmony = new Harmony("hallelujahjeff.qud.zh.melee.notice.fixture");
        var particles = XRLCore.ParticleManager;
        var patch = typeof(HallelujahJeff.QudZhWorkshopProbe.MeleeAbilityNoticePatch);
        foreach (var (type, method, expected) in new[] {
            (typeof(Shield_Slam), nameof(Shield_Slam.Slam), 3),
            (typeof(Shield_Slam), nameof(Shield_Slam.PerformShieldSlam), 5),
            (typeof(Cudgel_Slam), nameof(Cudgel_Slam.Cast), 9),
        })
        {
            var route = AccessTools.DeclaredMethod(type, method);
            int attached = PatchProcessor.GetCurrentInstructions(route).Count(op => op.operand is MethodInfo target && target.DeclaringType == patch);
            Check(attached == expected, $"The stock melee notice map did not attach to {type.Name}.{method}: {attached} of {expected}.");
        }

        void Prefix(Type type, string method, string hook, params Type[] args)
        {
            var target = AccessTools.Method(type, method, args.Length == 0 ? null : args);
            Check(target != null, "Missing melee fixture boundary for " + hook);
            harmony.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), hook)) { priority = Priority.First });
        }

        void Reset(GameObject target, GameObject other = null, bool visible = true)
        {
            meleeAbility = new MeleeAbilityFixture();
            feedback = new StatusFeedbackFixture { Actor = target, OtherVisible = other, Visible = visible };
            stepOutput.Clear();
            target.Energy.BaseValue = 1000;
            if (other != null)
                other.Energy.BaseValue = 1000;
        }
        string Text(string zh, string en, bool tagged = true) => chinese ? zh + (tagged ? StatusMark : "") : en;
        string LastLog() => stepOutput.Count == 0 ? "" : ColorUtility.StripFormatting(stepOutput[^1].Message);
        void CheckLog(string expected)
            => Check(stepOutput.Count > 0 && stepOutput[^1].Channel == "log"
                && LastLog().Equals(ColorUtility.StripFormatting(expected), StringComparison.OrdinalIgnoreCase),
                "Wrong stock melee notice: " + expected + " / " + string.Join(", ", stepOutput));
        void Abilities(GameObject actor)
        {
            actor.Abilities = new ActivatedAbilities { ParentObject = actor };
            actor.AddPart(actor.Abilities, DoRegistration: false);
        }
        GameObject Weapon(string name, string kind)
        {
            var item = new GameObject { Render = new Render { DisplayName = "{{G|" + name + "}}", Visible = true }, GenderName = "neuter" };
            GC.SuppressFinalize(item);
            item.SetBlueprint(new GameObjectBlueprint { Name = name, Tags = new Dictionary<string, string>() });
            item.Physics = new Physics { ParentObject = item };
            if (kind == "shield")
                item.AddPart(new XRL.World.Parts.Shield { ParentObject = item, AV = 3 }, DoRegistration: false);
            else
                item.AddPart(new MeleeWeapon { ParentObject = item, Skill = "Cudgel" }, DoRegistration: false);
            return item;
        }

        try
        {
            Prefix(typeof(GameObject), nameof(GameObject.HasPrimaryWeaponOfType), nameof(MeleePrimary));
            Prefix(typeof(GameObject), nameof(GameObject.PhaseMatches), nameof(MeleePhase), typeof(GameObject));
            Prefix(typeof(GameObject), nameof(GameObject.GetShieldWithHighestAV), nameof(MeleeShield));
            Prefix(typeof(GameObject), nameof(GameObject.GetPrimaryWeapon), nameof(MeleeNoPrimaryWeapon));
            Prefix(typeof(Brain), nameof(Brain.Attacked), nameof(SkipConsumedUi));
            Prefix(typeof(GameObject), nameof(GameObject.Fail), nameof(ContainmentFail), typeof(string));
            Prefix(AccessTools.TypeByName("Extensions"), "ShowFailure", nameof(ContainmentShowFailure), typeof(GameObject), typeof(string));
            Prefix(typeof(Popup), nameof(Popup.ShowFail), nameof(ContainmentPopupFail));
            Prefix(typeof(Popup), nameof(Popup.ShowYesNo), nameof(MeleeDeclineSelf));
            if (!chinese)
                Prefix(typeof(MetricsManager), nameof(MetricsManager.LogError), nameof(MeleeStockDazeDiagnostic), typeof(string));
            Prefix(typeof(GameObject), nameof(GameObject.ParticleText), nameof(BerserkNoticeParticle), typeof(string), typeof(bool));
            Prefix(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.PickDirectionS), nameof(MeleePicker), typeof(string), typeof(GameObject));
            Prefix(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.PickDirectionS), nameof(MeleePicker), typeof(bool), typeof(GameObject), typeof(string));
            Prefix(typeof(ParticleManager), nameof(ParticleManager.AddRadial), nameof(MeleeRadials),
                typeof(string), typeof(float), typeof(float), typeof(float), typeof(float), typeof(float), typeof(float), typeof(int), typeof(long));
            XRLCore.ParticleManager = new ParticleManager();
            Abilities(player);
            Abilities(witness);

            foreach (var (actor, visible) in new[] { (player, true), (witness, true), (witness, false) })
            {
                var stance = new LongBladesCore { ParentObject = actor };
                foreach (var (mode, label, type) in new[] { ("aggressive", "进攻", typeof(LongbladeStance_Aggressive)),
                    ("defensive", "防御", typeof(LongbladeStance_Defensive)), ("dueling", "决斗", typeof(LongbladeStance_Dueling)) })
                {
                    Reset(actor, visible: visible);
                    stance.ChangeStance(mode);
                    Check(stance.currentStance == mode && actor.HasEffect(type) && actor.Stat("DV") == (mode == "defensive" ? 8 : 6),
                        "Stance changed its original state or defensive bonus.");
                    if (visible)
                        CheckLog(Text((actor == player ? "你" : "旅伴") + "切换到" + label + "架势。",
                            (actor == player ? "You switch" : "Companion switches") + " to " + mode + " stance.", tagged: false));
                    else
                        Check(stepOutput.Count == 0 && meleeAbility.Radials == 0, "An unseen stance change emitted a notice.");
                    stepOutput.Clear();
                    stance.ChangeStance(mode);
                    Check(stepOutput.Count == 0 && meleeAbility.Radials == (visible ? 8 : 0), "Re-selecting the same stance emitted another notice.");
                }
            }

            var berserk = new Axe_Berserk { ParentObject = player,
                ActivatedAbilityID = player.AddActivatedAbility("Berserk!", "CommandAxeBerserk", "Stances", Silent: true) };
            Reset(player);
            Check(!berserk.FireEvent(Event.New("CommandAxeBerserk")) && feedback.Popups.SequenceEqual(new[] {
                Text("主手必须装备斧头才能发动狂暴。", "You must have an axe equipped in your primary hand to go berserk.", tagged: false) }),
                "Berserk no longer uses the existing weapon requirement.");
            Reset(player);
            meleeAbility.Axe = true;
            Check(berserk.FireEvent(Event.New("CommandAxeBerserk")) && player.GetEffect<Berserk>()?.Duration == berserk.GetDuration()
                && player.IsActivatedAbilityCoolingDown(berserk.ActivatedAbilityID), "Berserk changed the original effect or cooldown.");
            CheckLog(Text("你陷入了嗜血的狂怒！", "You work yourself into a blood frenzy!", tagged: false));
            Check(feedback.Particles.Count == 1 && feedback.Particles[0].Text == "&R!!!" && feedback.LogsAtParticle == 1,
                "Berserk changed the order of its original log and particles.");

            var cudgel = Weapon(chinese ? "棍棒" : "club", "cudgel");
            VerifyCudgelFollowup(cudgel);
            foreach (var (attacker, target) in new[] { (player, witness), (witness, player) })
            {
                Reset(target, attacker);
                attacker.SetIntProperty("ImprovedBludgeon", 1);
                target.Flags |= 2;
                var skill = new Cudgel_Bludgeon { ParentObject = attacker };
                Check(skill.FireEvent(Event.New("AttackerAfterAttack").SetParameter("Attacker", attacker)
                        .SetParameter("Defender", target).SetParameter("Weapon", cudgel))
                    && target.GetEffect<Dazed>()?.Duration is 3 or 4 && target.Stat("Agility") == 14,
                    "The original bludgeon daze or stat shift changed.");
                CheckLog(Text(attacker == player ? "旅伴被你的钝击震得踉跄。" : "你被旅伴的钝击震得踉跄。",
                    attacker == player ? "Companion reels from the force of your bludgeoning." : "You reel from the force of Companion's bludgeoning."));
                target.RemoveEffect(target.GetEffect<Dazed>());
            }

            var shieldSkill = new Shield_Slam { ParentObject = player };
            Reset(player);
            Check(!shieldSkill.PerformShieldSlam() && feedback.Failures.SequenceEqual(new[] {
                Text("必须装备盾牌才能使用盾击。", "You must have a shield equipped to perform a shield slam.") }),
                "The original no-shield gate or popup changed.");
            var shield = Weapon(chinese ? "试验盾牌" : "test shield", "shield");
            Reset(player);
            meleeAbility.Shield = shield;
            Check(!shieldSkill.PerformShieldSlam() && meleeAbility.Title == Text("盾击", "Shield Slam") && stepOutput.Count == 0,
                "The shield picker changed its title or cancellation.");
            Reset(player);
            Check(!Cudgel_Slam.Cast(player, requireWeapon: false) && meleeAbility.Title == Text("要猛击哪里？", "Slam what?")
                && meleeAbility.Confirmation == Text("确定要猛击自己吗？", "Are you sure you want to slam yourself?")
                && player.Energy.BaseValue == 1000, "The cudgel picker lost its title, self-target prompt or cancellation.");
            Check(!Cudgel_Slam.Cast(player, target: witness) && feedback.Failures.SequenceEqual(new[] {
                Text("你没有武器！", "You have no weapon!") }) && player.Energy.BaseValue == 1000,
                "The cudgel attack bypassed its original weapon requirement.");
            var slamFailure = AccessTools.DeclaredMethod(typeof(MeleeAbilityNoticePatch), "Triple");
            var slamName = new VisiblePartNameFixture { ParentObject = witness, ReferenceName = true, Display = "{{Y|挡路者〔本轮〕}}" };
            if (chinese)
                witness.AddPart(slamName, DoRegistration: false);
            try
            {
                var stockSlam = AccessTools.DeclaredMethod(typeof(Cudgel_Slam), nameof(Cudgel_Slam.Cast));
                Check(PatchProcessor.GetCurrentInstructions(stockSlam).Count(op => op.Calls(slamFailure)) == 4
                    && (string)slamFailure.Invoke(null, new object[] { "You cannot slam ", "Companion", ".", "CannotSlam", witness })
                        == Text("你无法猛击{{Y|挡路者}}。", "You cannot slam Companion."),
                    "The original cudgel failures lost the actual visible target or English fallback.");
            }
            finally
            {
                if (chinese)
                    witness.RemovePart(slamName);
            }
            Console.WriteLine("Archived cudgel slam: exact failure bindings, visible target, color and English fallback.");

            foreach (var (attacker, target) in new[] { (player, witness), (witness, player) })
            {
                Reset(target, attacker);
                shieldSkill.ParentObject = attacker;
                shield.Physics.Equipped = attacker;
                meleeAbility.Mismatched = true;
                Check(shieldSkill.Slam(target, shield, Free: true) && attacker.Energy.BaseValue == 1000
                    && feedback.Saves == 0 && feedback.Particles.Count == 0,
                    "The mismatched free shield slam spent energy or attempted a save.");
                string shieldLine = LastLog();
                Check(chinese ? shieldLine.Contains(attacker == player ? "你的试验盾牌" : "其试验盾牌")
                        && shieldLine.EndsWith("直接穿了过去！" + StatusMark, StringComparison.Ordinal)
                    : shieldLine.Contains("passes through"), "Wrong shield owner or phase failure text: " + shieldLine);
                Reset(target, attacker);
                meleeAbility.Mismatched = true;
                Check(!Cudgel_Slam.Cast(attacker, target: target, requireWeapon: false) && attacker.Energy.BaseValue < 1000
                    && feedback.Saves == 0, "Phase-mismatched cudgel attack changed its return or energy cost.");
                Check(chinese ? LastLog().Contains("这一击直接穿了过去，没造成伤害。")
                        && LastLog().Contains(attacker == player ? "旅伴" : "你") : LastLog().Contains("harmlessly"),
                    "Cudgel phase miss lost its target or no-damage wording: " + LastLog());

                Reset(target, attacker);
                feedback.Save = true;
                feedback.SaveInputs = ("Strength", Shield_Slam.SlamSave, "ShieldSlam Slam");
                var shieldCaption = new VisiblePartNameFixture { ParentObject = shield, Display = "{{G|执勤盾牌〔本轮〕}}" };
                var shieldActor = new VisiblePartNameFixture { ParentObject = witness, ReferenceName = true, Display = "{{Y|盾阵旅伴〔本轮〕}}" };
                if (chinese)
                {
                    shield.AddPart(shieldCaption, DoRegistration: false);
                    witness.AddPart(shieldActor, DoRegistration: false);
                }
                bool slam = shieldSkill.Slam(target, shield);
                if (chinese)
                {
                    shield.RemovePart(shieldCaption);
                    witness.RemovePart(shieldActor);
                }
                Check(slam && feedback.Saves == 1 && attacker.Energy.BaseValue < 1000
                    && feedback.Particles.Count == 1 && feedback.Particles[0].Text == Text("*抵住了*", "*resisted*")
                    && feedback.LogsAtParticle == 1 && stepOutput.Count == 2 && !target.HasEffect<Prone>(),
                    "Shield resistance changed the original save, particle, log order or prone state.");
                Check(!chinese || stepOutput[0].Message.Contains("{{G|执勤盾牌}}"), "Shield hit lost the original visible shield.");
                CheckLog(attacker == player ? Text("{{Y|盾阵旅伴}}抵住了你的盾击。", "Companion resists your shield slam.")
                    : Text("你抵住了{{Y|盾阵旅伴}}的盾击。", "You resist Companion's shield slam."));
                Check(lastStepLogColor == (attacker == player ? "r" : "g"), "Shield resistance changed its original log color.");
            }
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
            XRLCore.ParticleManager = particles;
            meleeAbility = null;
        }
        System.Console.WriteLine("Melee abilities: original stance, berserk, bludgeon, shield resistance and phase-miss routes verified.");
        Console.WriteLine("Archived shield slam: real original hits and saves, colored visible shield and actors, both perspectives and English fallback.");

        void VerifyCudgelFollowup(GameObject cudgel)
        {
            if (AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.CudgelFollowupDisplayPatch") == null)
                return;
            var demolish = new Cudgel_SmashUp { ParentObject = player };
            player.SetIntProperty("HasAccessAbilities", 3);
            Reset(player);
            feedback.PopupLogs = true;
            Check(demolish.AddSkill(player), "Demolish did not register.");
            var ability = player.GetActivatedAbility(demolish.ActivatedAbilityID);
            Check(ability.DisplayName == "Demolish" && ability.Command == "CommandSmashUp"
                && feedback.Popups.SequenceEqual(new[] { chinese ? "你获得了主动能力{{Y|拆毁}}。" : "You have gained the activated ability {{Y|Demolish}}." }),
                "Demolish lost its shared ability name.");
            Reset(player);
            Check(!demolish.FireEvent(Event.New("CommandSmashUp")) && feedback.Popups.SequenceEqual(new[] {
                Text("主手必须装备棍棒才能发动拆毁。", "You must have a cudgel equipped in your primary hand to demolish things.", tagged: false) }),
                "The no-cudgel condition lost its original warning.");
            Reset(player);
            meleeAbility.PrimaryCudgel = cudgel;
            var slam = new Cudgel_Slam { ParentObject = player, ActivatedAbilityID = player.AddActivatedAbility("Slam", "CommandSlam", "Skills", Silent: true) };
            player.AddPart(slam, DoRegistration: false);
            player.CooldownActivatedAbility(slam.ActivatedAbilityID, 5);
            Check(!demolish.FireEvent(Event.New("CommandSmashUp")) && feedback.Popups.SequenceEqual(new[] {
                Text("猛击冷却结束后才能发动拆毁。", "You can't Demolish until Slam is off cooldown.", tagged: false) }),
                "The Slam cooldown condition lost the original warning.");
            player.RemovePart(slam);
            Reset(player);
            meleeAbility.PrimaryCudgel = cudgel;
            Check(demolish.FireEvent(Event.New("CommandSmashUp")) && player.GetEffect<Cudgel_SmashingUp>()?.Duration == Cudgel_SmashUp.DURATION
                && player.IsActivatedAbilityCoolingDown(demolish.ActivatedAbilityID)
                && feedback.Particles.Count == 1 && feedback.Particles[0].Text == "&R!!!" && feedback.LogsAtParticle == 1
                && stepOutput.Single().Message == Text("{{G|你做好了发动拆毁的准备。}}", "{{G|You prepare " + player.itself + " for demolition.}}"),
                "Demolish changed an effect, cooldown, color, or the order of the message and particle: " + string.Join(" / ", stepOutput));
            var demolition = player.GetEffect<Cudgel_SmashingUp>();
            foreach (int turns in new[] { 3, 1, 0 })
            {
                stepOutput.Clear();
                demolition.Duration = turns + 1;
                Check(demolition.FireEvent(Event.New("BeginTakeAction")) && demolition.Duration == turns,
                    "Demolish changed when it advances the countdown.");
                if (turns == 0)
                    Check(stepOutput.Count == 0, "Expired Demolish emitted another countdown.");
                else
                    Check(stepOutput.Single().Message == Text("拆毁状态还会持续" + turns + "回合。",
                            turns == 1 ? "1 turn remains until you stop demolishing." : turns + " turns remain until you stop demolishing."),
                        "Demolish lost its remaining turn count: " + string.Join(" / ", stepOutput));
            }
            player.RemoveEffect(demolition);

            Prefix(typeof(GameObject), nameof(GameObject.IsEquippedOrDefaultOfPrimary), nameof(BackswingPrimary), typeof(GameObject));
            Prefix(typeof(GetSpecialEffectChanceEvent), nameof(GetSpecialEffectChanceEvent.GetFor), nameof(BackswingChance));
            Prefix(typeof(Combat), nameof(Combat.MeleeAttackWithWeapon), nameof(CaptureBackswing));
            long oldSegment = The.Game.Segments;
            var hitpoints = new[] { player, witness }.ToDictionary(actor => actor, actor => actor.GetStat("Hitpoints"));
            var swingWeapon = new VisiblePartNameFixture { ParentObject = cudgel, Display = "{{G|精雕棍棒〔本轮〕}}" };
            var swingActor = new VisiblePartNameFixture { ParentObject = witness, ReferenceName = true, Display = "{{Y|持杖旅伴〔本轮〕}}" };
            try
            {
                if (chinese)
                {
                    cudgel.AddPart(swingWeapon, DoRegistration: false);
                    witness.AddPart(swingActor, DoRegistration: false);
                }
                foreach (var (attacker, target) in new[] { (player, witness), (witness, player) })
                {
                    Reset(target, attacker);
                    target.Statistics["Hitpoints"] = new Statistic(new StatisticBlueprint { Name = "Hitpoints" }) { Owner = target, _Value = 20 };
                    meleeAbility.PrimaryCudgel = cudgel;
                    var skill = new Cudgel_Backswing { ParentObject = attacker };
                    var action = Event.New(attacker == player ? "AttackerAfterAttack" : "AttackerMeleeMiss")
                        .SetParameter("Attacker", attacker).SetParameter("Defender", target).SetParameter("Weapon", cudgel);
                    skill.FireEvent(action);
                    Check(stepOutput.Count == 0 && meleeAbility.Backswings == 0, "A missed Backswing chance emitted an attack.");
                    The.Game.Segments++;
                    meleeAbility.BackswingChance = 100;
                    skill.FireEvent(action);
                    skill.FireEvent(action);
                    string line = stepOutput.Single().Message;
                    string expected = attacker == player
                        ? Text("你用{{G|精雕棍棒}}回挥追击。", "You backswing with " + attacker.its_(cudgel) + ".")
                        : Text("{{Y|持杖旅伴}}用{{G|精雕棍棒}}回挥追击。", attacker.The + attacker.ShortDisplayName + attacker.GetVerb("backswing") + " with " + attacker.its_(cudgel) + ".");
                    Check(line == expected && lastStepLogColor == (attacker == player ? "g" : "r") && meleeAbility.Backswings == 1,
                        "Backswing lost the original log, source, weapon, color or segment gate: " + line);
                }
            }
            finally
            {
                if (chinese)
                {
                    cudgel.RemovePart(swingWeapon);
                    witness.RemovePart(swingActor);
                }
                The.Game.Segments = oldSegment;
                foreach (var (actor, original) in hitpoints)
                    if (original == null)
                        actor.Statistics.Remove("Hitpoints");
                    else
                        actor.Statistics["Hitpoints"] = original;
                foreach (var target in new[] {
                    AccessTools.Method(typeof(GameObject), nameof(GameObject.IsEquippedOrDefaultOfPrimary)),
                    AccessTools.Method(typeof(GetSpecialEffectChanceEvent), nameof(GetSpecialEffectChanceEvent.GetFor)),
                    AccessTools.Method(typeof(Combat), nameof(Combat.MeleeAttackWithWeapon)),
                })
                    harmony.Unpatch(target, HarmonyPatchType.Prefix, harmony.Id);
            }
            Console.WriteLine("Cudgel follow-up: Demolish warnings and effect, both Backswing logs, chance, color and segment limit verified.");
        }
    }
    private static readonly List<(GameObject Actor, int Adjustment, int Performance)> contestAttempts = new();
    private static string contestPrompt;
    private static DialogResult contestAnswer;

    private static bool CaptureRealityContestPrompt(string Message, string Sound, bool AllowEscape,
        DialogResult defaultResult, Action<DialogResult> callback, ref DialogResult __result)
    {
        Check(Sound == "Sounds/UI/ui_notification" && AllowEscape && defaultResult == DialogResult.Yes && callback == null,
            "The stock contest dialog options changed.");
        Check(contestPrompt == null, "The contest opened more than one confirmation.");
        contestPrompt = Message;
        __result = contestAnswer;
        return false;
    }

    private static bool CaptureRealityContestAttempt(GameObject GO, int Adjust, int Performance, ref RealityStabilized.ContestResult __result)
    {
        contestAttempts.Add((GO, Adjust, Performance));
        __result = RealityStabilized.ContestResult.Failure;
        return false;
    }

    private static void VerifyRealityContest(bool chinese, GameObject player, GameObject remote)
    {
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        var adapter = AccessTools.Method(AccessTools.TypeByName(ns + "StatusFeedbackPatch"), "TranslateRealityContest");
        var original = AccessTools.Method(typeof(RealityStabilized), nameof(RealityStabilized.OptionToContest));
        Check(PatchProcessor.GetCurrentInstructions(original).Count(op => op.Calls(adapter)) == 1,
            "The stock contest confirmation did not attach exactly once.");
        var fixture = new Harmony("hallelujahjeff.qud.zh.reality.fixture");
        var popup = AccessTools.Method(typeof(Popup), nameof(Popup.ShowYesNo));
        var attempt = AccessTools.Method(typeof(RealityStabilized), "TryContest");
        var popupCapture = AccessTools.Method(typeof(QuestPreviewProbe), nameof(CaptureRealityContestPrompt));
        var attemptCapture = AccessTools.Method(typeof(QuestPreviewProbe), nameof(CaptureRealityContestAttempt));
        fixture.Patch(popup, prefix: new HarmonyMethod(popupCapture));
        fixture.Patch(attempt, prefix: new HarmonyMethod(attemptCapture));
        string English(string area, string bound, int chance, string color)
            => "A normality lattice prevents you from altering spacetime in " + area
                + ". You can try to push through at some risk. You estimate " + bound
                + " {{&" + color + "|" + chance + "%}}&" + color + " chance of success. Do you want to try?";
        string Chinese(string area, string bound, int chance, string color)
            => "常态晶格阻止你改变" + area + "的时空。你可以冒险尝试突破。你估计成功率" + bound
                + " {{" + color + "|" + chance + "%}}。要试试吗？" + StatusMark;
        try
        {
            foreach (var (source, dual, stockArea, cnArea) in new[] {
                (player, false, "the local region", "本地区域"),
                (remote, false, "that local region", "目标区域"),
                (remote, true, "both your local region and the local region you're trying to interact with", "当前位置和目标区域"),
            })
            {
                var effect = new RealityStabilized { Object = source };
                foreach (var (strength, adjustment, chance, color) in new[] {
                    (70, 1, 10, "R"), (37, 0, 50, "W"), (11, 0, 70, "G"), (5, -30, 90, "G"),
                })
                foreach (bool accept in new[] { false, true })
                {
                    effect.Strength = strength;
                    contestPrompt = null;
                    contestAttempts.Clear();
                    contestAnswer = accept ? DialogResult.Yes : DialogResult.No;
                    var result = effect.OptionToContest(player, adjustment, dual);
                    string expected = chinese ? Chinese(cnArea, "约为", chance, color) : English(stockArea, "about a", chance, color);
                    Check(result == (accept ? RealityStabilized.ContestResult.Failure : RealityStabilized.ContestResult.Surrender)
                        && contestPrompt == expected && contestAttempts.Count == (accept ? 1 : 0)
                        && (!accept || contestAttempts[0] == (player, adjustment, int.MinValue))
                        && effect.Strength == strength && effect.Object == source,
                        "The original contest dialog, result, or difficulty changed: " + contestPrompt);
                }
                string lowerBound = English(stockArea, "less than a", 20, "R");
                Check((string)adapter.Invoke(null, new object[] { lowerBound }) == (chinese ? Chinese(cnArea, "不到", 20, "R") : lowerBound),
                    "The archived lower-bound sentence lost its percentage or fallback.");
            }
            var blocked = new RealityStabilized { Object = remote, Strength = 100 };
            contestPrompt = null;
            contestAttempts.Clear();
            Check(blocked.OptionToContest(player, 0) == RealityStabilized.ContestResult.Abjection
                && contestPrompt == null && contestAttempts.Count == 0, "A zero-chance player request reached the contest dialog.");
            Check(blocked.OptionToContest(remote, 0) == RealityStabilized.ContestResult.Abjection
                && contestPrompt == null && contestAttempts.Count == 0, "A zero-chance non-player request reached the contest dialog.");
            const string unknown = "An unrelated {{&R|50%}}&R confirmation.";
            Check((string)adapter.Invoke(null, new object[] { unknown }) == unknown,
                "A missing contest frame did not preserve the original prompt.");
        }
        finally
        {
            fixture.Unpatch(popup, popupCapture);
            fixture.Unpatch(attempt, attemptCapture);
            contestPrompt = null;
            contestAttempts.Clear();
        }
        System.Console.WriteLine("Reality contest: " + (chinese ? "zh" : "en")
            + " 26 stock cases and three archived lower-bound frames.");
    }

    private sealed class FeedbackMovement : IPart
    {
        internal int Penalty;

        public override bool WantEvent(int ID, int cascade)
            => ID == PooledEvent<GetSwimmingPerformanceEvent>.ID || ID == PooledEvent<GetWadingPerformanceEvent>.ID
                || base.WantEvent(ID, cascade);

        public override bool HandleEvent(GetSwimmingPerformanceEvent E)
        {
            E.MoveSpeedPenalty = Penalty;
            return base.HandleEvent(E);
        }

        public override bool HandleEvent(GetWadingPerformanceEvent E)
        {
            E.MoveSpeedPenalty = Penalty;
            return base.HandleEvent(E);
        }
    }

    private sealed class CompanionLabels : IPart
    {
        internal (string Label, int Priority)[] Entries;

        public override bool WantEvent(int ID, int cascade)
            => ID == PooledEvent<GetCompanionStatusEvent>.ID || base.WantEvent(ID, cascade);

        public override bool HandleEvent(GetCompanionStatusEvent E)
        {
            foreach (var (label, priority) in Entries)
                E.AddStatus(label, priority);
            return base.HandleEvent(E);
        }
    }

    private static void VerifyCompanionStatuses(bool chinese, GameObject follower, GameObject leader)
    {
        var original = AccessTools.Method(typeof(GetCompanionStatusEvent), nameof(GetCompanionStatusEvent.GetFor));
        var adapter = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.CompanionStatusDisplayPatch");
        var instructions = PatchProcessor.GetCurrentInstructions(original);
        Check(new[] { "Single", "Multiple" }.All(name => instructions.Count(op => op.Calls(AccessTools.Method(adapter, name))) == 1),
            "The stock single and sorted list outputs did not each bind once.");
        Check(XRL.Language.Strings._S("Core Companions Which", "Interact with which companion?")
            == (chinese ? "要与哪位同伴互动？" : "Interact with which companion?"), "The existing companion chooser lookup was not used.");

        Dictionary<string, int> Raw(GameObject forLeader)
        {
            var evt = new GetCompanionStatusEvent { Object = follower, ForLeader = forLeader };
            follower.HandleEvent(evt);
            return evt.Status;
        }
        string CheckStatus(GameObject forLeader, string expected)
        {
            var raw = Raw(forLeader);
            var sorted = raw.Keys.OrderBy(key => raw[key]).ThenBy(key => key).ToArray();
            string english = sorted.Length switch {
                0 => null, 1 => sorted[0], _ => Translator.MakeCommaList(sorted),
            };
            string shown = GetCompanionStatusEvent.GetFor(follower, forLeader);
            Check(shown == (chinese ? expected : english) && raw.SequenceEqual(Raw(forLeader)),
                "The companion status order, text or original keys changed: " + shown + " / " + expected);
            return shown;
        }

        CheckStatus(null, null);
        Check(GetCompanionStatusEvent.GetFor(null, leader) == null, "An invalid companion reached the display adapter.");
        CheckStatus(leader, "相距 1 格" + StatusMark);
        Cell previous = follower.Physics._CurrentCell;
        follower.Physics._CurrentCell = leader.CurrentCell;
        CheckStatus(leader, "相距 0 格" + StatusMark);
        follower.Physics._CurrentCell = leader.CurrentCell.ParentZone.GetCell(8, 4);
        CheckStatus(leader, "相距 4 格" + StatusMark);
        follower.Physics._CurrentCell = previous;
        follower.Brain.Staying = true;
        CheckStatus(null, "留在原地" + StatusMark);
        CheckStatus(leader, "相距 1 格、留在原地" + StatusMark);

        foreach (var (effect, label, priority) in new (Effect, string, int)[] {
            (new Bleeding(), "bleeding", 20), (new CardiacArrest(), "in cardiac arrest", 30),
            (new Poisoned(), "poisoned", 30), (new Stuck(), "stuck", 60),
            (new Paralyzed(), "paralyzed", 90), (new Engulfed(), "engulfed", 100), (new Stasis(), "in stasis", 200),
        })
        {
            effect.Object = follower;
            follower.Effects.Add(effect);
            Check(Raw(leader).TryGetValue(label, out int value) && value == priority,
                "An audited status producer did not retain its original key and priority: " + label);
        }
        string shown = CheckStatus(leader, "相距 1 格、留在原地、流血、心脏骤停、中毒、受困、麻痹、被吞没、处于停滞中" + StatusMark);
        Check(!chinese || shown.IndexOf(StatusMark, StringComparison.Ordinal) == shown.Length - StatusMark.Length,
            "Nested status lists acquired multiple batch marks.");
        follower.Effects.Clear();
        follower.Brain.Staying = false;
        foreach (var (effect, label) in new (Effect, string)[] {
            (new Asleep(), "熟睡"), (new AshPoison(), "被灰呛住"), (new Burning(), "着火"),
            (new Confused(), "困惑"), (new Immobilized(), "无法移动"),
        })
        {
            effect.Object = follower;
            follower.Effects.Add(effect);
            CheckStatus(null, label + StatusMark);
            follower.Effects.Clear();
        }
        var stomach = follower.GetPart<Stomach>();
        int water = stomach.Water;
        stomach.Water = 0;
        CheckStatus(null, "脱水" + StatusMark);
        var amphibious = new Amphibious { ParentObject = follower };
        follower.AddPart(amphibious, DoRegistration: false);
        CheckStatus(null, "严重脱水" + StatusMark);
        follower.RemovePart(amphibious);
        stomach.Water = water;

        var custom = new CompanionLabels { ParentObject = follower };
        follower.AddPart(custom, DoRegistration: false);
        custom.Entries = new[] { ("{{Y|guarding}}", 15), ("stuck", 20), ("bleeding", 10), ("stuck", 5) };
        CheckStatus(null, "受困、流血、{{Y|guarding}}" + StatusMark);
        custom.Entries = new[] { ("asleep", 10), ("熟睡", 10) };
        CheckStatus(null, "熟睡、熟睡" + StatusMark);
        custom.Entries = new[] { ("{{Y|guarding}}", 5) };
        CheckStatus(null, "{{Y|guarding}}");
        custom.Entries = new[] { ("{{Y|guarding}}", 5), ("authored lookout", 15) };
        CheckStatus(null, "{{Y|guarding}}、authored lookout");
        Console.WriteLine("Archived companion list: original authored labels, priority and Chinese separator without an added mark.");
        follower.RemovePart(custom);
        CheckStatus(null, null);
        System.Console.WriteLine("Companion statuses: " + (chinese ? "zh" : "en")
            + " stock distance, fifteen labels, priority ties, duplicate keys, custom text and empty output.");
    }

    private sealed class CompanionAbilityFixture
    {
        internal GameObject Companion;
        internal ActivatedAbilityEntry Toggle;
        internal int Selection;
        internal bool AllowToggle, Audible, Telepathic;
        internal int Commands;
        internal string Intro, Failure;
        internal string[] Options;
    }

    private static CompanionAbilityFixture companionAbility;

    private static bool CaptureCompanionAbilityMenu(string Intro, IReadOnlyList<string> Options,
        IReadOnlyList<char> Hotkeys, bool AllowEscape, ref int __result)
    {
        Check(AllowEscape && Hotkeys.SequenceEqual(Options.Count == 3 ? "cmf" : "abcd"),
            "Companion command menu changed hotkeys or escape.");
        companionAbility.Intro = Intro;
        companionAbility.Options = Options.ToArray();
        __result = companionAbility.Selection;
        return false;
    }

    private static bool CaptureCompanionAbilityCommand(GameObject __instance, Event E, ref bool __result)
    {
        if (__instance != companionAbility.Companion || E.ID != companionAbility.Toggle.Command)
            return true;
        companionAbility.Commands++;
        if (companionAbility.AllowToggle)
            companionAbility.Toggle.ToggleState = !companionAbility.Toggle.ToggleState;
        __result = true;
        return false;
    }

    private static bool CompanionAbilityAudible(ref bool __result)
    {
        __result = companionAbility.Audible;
        return false;
    }

    private static bool CompanionAbilityTelepathic(ref bool __result)
    {
        __result = companionAbility.Telepathic;
        return false;
    }

    private static bool CaptureCompanionAbilityFailure(string Message, bool CopyScrap, bool Capitalize, bool DimBackground)
    {
        Check(CopyScrap && Capitalize && DimBackground, "Companion direction changed the failure popup flags.");
        companionAbility.Failure = Message;
        return false;
    }

    private static void VerifyCompanionAbilities(bool chinese, GameObject player, GameObject companion)
    {
        string command = Tactics_Juke.COMMAND_NAME;
        string Text(string zh, string en) => chinese ? zh + StatusMark : en;
        string Plain(string text) => ColorUtility.StripFormatting(text);
        void Label(string actual, string zh, string en)
            => Check(Plain(actual) == Plain(Text(zh, en)), "Wrong companion ability text: " + actual + " / " + Text(zh, en));

        var followerToggle = new ActivatedAbilityEntry { DisplayName = "Juke", Command = command, Toggleable = true };
        var active = new ActivatedAbilityEntry { DisplayName = "Echo", Command = "CustomEcho", Toggleable = true, ActiveToggle = true };
        var locked = new ActivatedAbilityEntry { DisplayName = "Glint", Command = "CustomGlint", AIDisable = true };
        var enabled = new ActivatedAbilityEntry { DisplayName = "Murmur", Command = "CustomMurmur", Toggleable = true, ToggleState = true };
        // The list is deliberately inserted out of order. Stock ordering uses untranslated names.
        companion.Abilities = new ActivatedAbilities { ParentObject = companion, AbilityByGuid =
            new[] { enabled, followerToggle, locked, active }.ToDictionary(entry => Guid.NewGuid()) };
        companionAbility = new CompanionAbilityFixture { Companion = companion, Toggle = followerToggle, Selection = -1 };
        var leader = (GameObjectReference)AccessTools.Field(typeof(Brain), "LeaderReference").GetValue(companion.Brain);
        var fixture = new Harmony("hallelujahjeff.qud.zh.companion.abilities.fixture");
        void Prefix(MethodBase method, string name)
            => fixture.Patch(method, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), name)) { priority = Priority.First });
        try
        {
            Prefix(AccessTools.Method(typeof(Popup), nameof(Popup.PickOption)), nameof(CaptureCompanionAbilityMenu));
            Prefix(AccessTools.Method(typeof(Popup), nameof(Popup.ShowFail)), nameof(CaptureCompanionAbilityFailure));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.FireEvent), new[] { typeof(Event) }), nameof(CaptureCompanionAbilityCommand));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.IsAudible), new[] { typeof(GameObject), typeof(int) }), nameof(CompanionAbilityAudible));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.CanMakeTelepathicContactWith)), nameof(CompanionAbilityTelepathic));
            feedback = new StatusFeedbackFixture { Actor = player, Visible = true, PopupLogs = true };

            void Direct(int selection, int cost, string actionName = "CompanionAbilityUse")
            {
                int before = player.Energy.BaseValue;
                companionAbility.Selection = selection;
                companionAbility.Intro = companionAbility.Failure = null;
                feedback.Popups.Clear();
                var action = new InventoryActionEvent { Actor = player, Item = companion, Command = actionName };
                bool handled = player.HandleEvent(action);
                int spent = before - player.Energy.BaseValue;
                Check(handled && action.InterfaceExitRequested() == (cost != 0) && spent >= cost * 9 / 10 && spent <= cost * 11 / 10,
                    $"Companion ability command changed the exit or energy cost at selection {selection} / {cost}: {spent}.");
            }

            Direct(-1, 0);
            Check(companionAbility.Intro == null && companionAbility.Failure == null, "An independent creature accepted direction.");
            leader.Set(player);
            Direct(-1, 0);
            Label(companionAbility.Failure, "旅伴听不见你！", companion.Does("can't") + " hear you!");
            Check(companionAbility.Intro == null, "An unreachable companion opened the ability menu.");

            companionAbility.Telepathic = true;
            Direct(-1, 10);
            Label(companionAbility.Intro, "选择要允许或禁止旅伴使用的能力。",
                "Choose one of " + Grammar.MakePossessive(companion.t()) + " abilities to forbid or allow.");
            var englishRows = new[] { "Echo {{Y|[allowed]}}", "Glint {{K|[forbidden]}}", "Juke {{y|[toggled off]}}", "Murmur {{g|[toggled on]}}" };
            var chineseRows = new[] { "Echo {{Y|[允许]}}", "Glint {{K|[禁止]}}", "闪避 {{y|[已关闭]}}", "Murmur {{g|[已开启]}}" };
            Check(companionAbility.Options.SequenceEqual(chinese
                    ? chineseRows.Select(row => row + StatusMark) : englishRows)
                && feedback.Popups.Count == 0 && companionAbility.Commands == 0,
                "Ability row order, localized labels, colors or cancel changed: " + string.Join(" / ", companionAbility.Options));

            companionAbility.Telepathic = false;
            companionAbility.Audible = true;
            string owned = companion.Poss("Juke ability");
            Direct(2, 100);
            Label(feedback.Popups.Single(), "旅伴的能力「闪避」现在无法切换。", owned + " cannot be toggled at this time.");
            Check(!followerToggle.ToggleState && companionAbility.Commands == 1, "A failed toggle changed state.");
            companionAbility.AllowToggle = true;
            foreach (bool on in new[] { true, false })
            {
                Direct(2, 100);
                Label(feedback.Popups.Single(), "旅伴的能力「闪避」已" + (on ? "开启。" : "关闭。"),
                    owned + " is now toggled " + (on ? "on." : "off."));
                Check(followerToggle.ToggleState == on, "Companion ability toggle did not change state.");
            }
            Direct(0, 100);
            Label(feedback.Popups.Single(), "现在已禁止旅伴使用「Echo」。", companion.Poss("Echo ability") + " is now forbidden.");
            Direct(1, 100);
            Label(feedback.Popups.Single(), "现在已允许旅伴使用「Glint」。", companion.Poss("Glint ability") + " is now allowed.");
            Check(active.AIDisable && !locked.AIDisable && companionAbility.Commands == 3 && followerToggle.DisplayName == "Juke",
                "The original AI flags, command count or stored names changed.");

            string FollowIntro = "Instruct " + companion.t() + " to follow at what distance?";
            foreach (var (choice, distance) in new[] { (-1, 0), (0, 1), (1, 5), (2, 9) })
            {
                Direct(choice, choice < 0 ? 0 : 100, "CompanionChangeFollowDistance");
                Label(companionAbility.Intro, "你想让旅伴跟在多远的地方？", FollowIntro);
                Check(companionAbility.Options.SequenceEqual(chinese
                        ? new[] { "近", "中", "远" }.Select(label => label + StatusMark) : new[] { "close", "medium", "far" })
                    && companion.GetIntProperty("PartyLeaderFollowDistance") == distance,
                    "The follow distance options or stored distance changed.");
            }
            System.Console.WriteLine("Companion abilities: ordered status rows, hearing, telepathy, energy, cancel, command branches and follow distance passed.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            companionAbility = null;
            feedback = null;
        }
    }

    private sealed class ItemInteractionFixture
    {
        internal readonly GetReplaceCellInteractionsEvent Cells = new();
        internal readonly List<GameObject> MissileWeapons = new();
        internal GameObject Ammo;
        internal GameObject Receiver;
        internal string CellMenu;
    }

    private static ItemInteractionFixture itemInteractions;

    private static bool FixtureCellInteractions(ref GetReplaceCellInteractionsEvent __result)
    {
        __result = itemInteractions.Cells;
        return false;
    }

    private static bool FixtureCellChoice(string Title, IList<GameObject> Objects, bool AllowEscape, bool ShowContext, ref GameObject __result)
    {
        Check(AllowEscape && ShowContext && Objects == itemInteractions.Cells.Objects, "The cell picker changed its items or flags.");
        itemInteractions.CellMenu = Title;
        __result = null;
        return false;
    }

    private static bool FixtureMissileWeapons(ref List<GameObject> __result)
    {
        __result = itemInteractions.MissileWeapons;
        return false;
    }

    private static bool FixtureAmmoCategory(GameObject __instance, ref string __result)
    {
        if (__instance != itemInteractions.Ammo)
            return true;
        __result = "Ammo";
        return false;
    }

    private static bool FixtureRecoilerReceiver(string Blueprint, ref GameObject __result)
    {
        Check(Blueprint == "Probe Receiver", "The tethered recoiler asked for a different receiver.");
        __result = itemInteractions.Receiver;
        return false;
    }

    private static bool KeepNativeUnequipOutput(string NewMessage, string Location, ref string __result)
    {
        if (Location != "DescribeUnequip")
            return true;
        // Stock English uses NewMessage even when its comparison with the legacy line logs a diagnostic.
        __result = NewMessage;
        return false;
    }

    private static void VerifyItemInteractionNotices(bool chinese, GameObject player, GameObject other)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.item.interactions.fixture");
        void Prefix(MethodBase target, string name)
            => fixture.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), name)) { priority = Priority.First });
        string Text(string zh, string en) => chinese ? zh + StatusMark : en;
        void PopupIs(string zh, string en)
        {
            Check(feedback.Popups.SequenceEqual(new[] { Text(zh, en) }),
                "Wrong interaction popup: " + string.Join(" / ", feedback.Popups) + " expected " + Text(zh, en));
            feedback.Popups.Clear();
        }
        GameObject Item(string name, bool proper = false)
        {
            var item = new GameObject { Render = new Render { DisplayName = name, Visible = true }, GenderName = "neuter" };
            GC.SuppressFinalize(item);
            item.SetBlueprint(new GameObjectBlueprint { Name = name, Tags = new Dictionary<string, string>() });
            item.SetIntProperty("ProperNoun", proper ? 1 : 0);
            item.Physics = new Physics { ParentObject = item, _InInventory = player };
            return item;
        }
        itemInteractions = new ItemInteractionFixture();
        feedback = new StatusFeedbackFixture { Actor = player, Visible = true, PopupLogs = true };
        try
        {
            Prefix(AccessTools.Method(typeof(Popup), nameof(Popup.ShowFail)), nameof(ContainmentPopupFail));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.Fail)), nameof(ContainmentFail));
            Prefix(AccessTools.Method(typeof(GetReplaceCellInteractionsEvent), nameof(GetReplaceCellInteractionsEvent.GetFor)), nameof(FixtureCellInteractions));
            Prefix(AccessTools.Method(typeof(Popup), nameof(Popup.PickGameObject)), nameof(FixtureCellChoice));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.GetInventoryCategory)), nameof(FixtureAmmoCategory));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.GetMissileWeapons)), nameof(FixtureMissileWeapons));
            Prefix(AccessTools.Method(typeof(Strings), nameof(Strings.AssertLocalizationMatch),
                new[] { typeof(string), typeof(string), typeof(string), typeof(bool) }), nameof(KeepNativeUnequipOutput));
            Prefix(AccessTools.Method(AccessTools.TypeByName("Extensions"), "ShowFailure", new[] { typeof(GameObject), typeof(string) }),
                nameof(ContainmentShowFailure));
            Prefix(AccessTools.Method(typeof(GameObjectFactory), nameof(GameObjectFactory.CreateSampleObject),
                new[] { typeof(string), typeof(Action<GameObject>) }), nameof(FixtureRecoilerReceiver));

            var sword = Item(chinese ? "{{C|铜剑}}" : "{{C|bronze sword}}");
            var shield = Item(chinese ? "盾牌" : "shield");
            var boots = Item(chinese ? "黎明之靴" : "Boots of Dawn", proper: true);
            Check(!GameObject.PerformReplaceCell(player) && itemInteractions.CellMenu == null
                && feedback.Failures.SequenceEqual(new[] { Text("你没有使用能量电池的设备。", "You have no devices that use energy cells.") }),
                "The no-cell-device failure or its original condition changed.");
            feedback.Failures.Clear();
            itemInteractions.Cells.Add(sword, 0, "Probe Cell Action");
            Check(!GameObject.PerformReplaceCell(player) && feedback.Failures.Count == 0
                && itemInteractions.CellMenu == Text("选择要装入电池的物品。", "Choose an item to slot a cell into."),
                "The cell picker prompt or cancellation changed: " + itemInteractions.CellMenu);

            sword.SetIntProperty("CannotEquip", 1);
            Check(!player.AutoEquip(sword), "CannotEquip stopped blocking auto-equip.");
            PopupIs("你无法自动装备{{C|铜剑}}。", "You can't auto-equip " + sword.t() + ".");
            Check(!player.AutoEquip(sword, Silent: true) && feedback.Popups.Count == 0, "Silent equipment failure opened a popup.");

            var success = AccessTools.DeclaredMethod(typeof(GameObject), "AutoEquipSucceed");
            var fail = AccessTools.DeclaredMethod(typeof(GameObject), "AutoEquipFail");
            string NativeUnequip(params GameObject[] items)
                => Strings._T("Describe Unequip Message", "=items.AndList:definiteArticles:asPossessed= =items.pluralize:was:were= unequipped.")
                    .SetSubject(player).SetArgument("items", items.ToList()).ToString();
            var namedAndCommon = new List<GameObject> { boots, shield };
            Check((bool)success.Invoke(player, new object[] { false, namedAndCommon }) && namedAndCommon.SequenceEqual(new[] { shield, boots }),
                "Unequipped item ordering or stock return changed.");
            PopupIs("已卸下盾牌与黎明之靴。", NativeUnequip(shield, boots));
            string three = player.DescribeUnequip(new List<GameObject> { shield, sword, boots });
            Check(three == Text("已卸下盾牌、{{C|铜剑}}与黎明之靴。",
                NativeUnequip(shield, sword, boots)),
                "The three-item unequip list changed order or punctuation: " + three);
            Check((bool)success.Invoke(player, new object[] { true, namedAndCommon })
                && (bool)success.Invoke(player, new object[] { false, new List<GameObject>() }) && feedback.Popups.Count == 0,
                "Silent equipment success or an empty unequip list opened a popup.");
            string oneUnequipped = NativeUnequip(sword);
            var failure = Event.New("FixtureEquipFailure", "FailureMessage", "Custom detail.");
            fail.Invoke(player, new object[] { sword, false, null, null, failure, new List<GameObject> { sword } });
            string expectedFailure = "Custom detail. " + Text("你无法自动装备{{C|铜剑}}。", "You can't auto-equip " + sword.t() + ".")
                + "\n\n" + Text("已卸下{{C|铜剑}}。", oneUnequipped);
            Check(feedback.Popups.SequenceEqual(new[] { expectedFailure }), "The equipment prompt lost its earlier detail or trailing notice: "
                + string.Join(" / ", feedback.Popups));
            feedback.Popups.Clear();
            failure.SetFlag("OwnershipViolationDeclined", true);
            fail.Invoke(player, new object[] { sword, false, null, null, failure, null });
            Check(feedback.Popups.SequenceEqual(new[] { "Custom detail." }), "Declining an ownership violation added an equipment sentence.");
            feedback.Popups.Clear();

            var ammo = itemInteractions.Ammo = Item("probe ammo");
            foreach (bool incompatibleWeapon in new[] { false, true })
            {
                if (incompatibleWeapon)
                    itemInteractions.MissileWeapons.Add(sword);
                Check(!player.AutoEquip(ammo), "Ammo without a matching weapon was equipped.");
                PopupIs("你没有装备能使用这种弹药的远程武器。", "You don't have a missile weapon equipped that uses that ammunition.");
                Check(!player.AutoEquip(ammo, Silent: true) && feedback.Popups.Count == 0, "Silent ammunition failure opened a popup.");
            }

            var imprint = new CyberneticsOnboardRecoilerImprinting { ParentObject = sword };
            var onboard = new CyberneticsOnboardRecoilerTeleporter { ParentObject = sword };
            foreach (var (part, actionName, zh, en) in new (IPart, string, string, string)[] {
                (imprint, "ImprintRecoiler", "你现在还无法记录回溯地点。", "You can't imprint yet."),
                (onboard, "ActivateRecoilerTeleporter", "你现在还无法回溯。", "You can't recoil yet."),
            })
            {
                int energy = player.Energy.BaseValue;
                var action = new InventoryActionEvent { Actor = player, Item = sword, Command = actionName };
                Check(part.HandleEvent(action) && !action.InterfaceExitRequested() && player.Energy.BaseValue == energy,
                    "A blocked onboard recoiler charged energy or exited.");
                PopupIs(zh, en);
                action.Actor = other;
                part.HandleEvent(action);
                Check(feedback.Popups.Count == 0 && !action.InterfaceExitRequested(), "A nonplayer recoiler failure opened a player popup.");
            }

            var tethered = new TetheredOnboardRecoilerTeleporter { ParentObject = sword, TetheredBlueprint = "Probe Receiver" };
            var actuate = AccessTools.DeclaredMethod(typeof(TetheredOnboardRecoilerTeleporter), "ActuateTeleport");
            var trigger = new CommandEvent { Command = "CommandActivateTetheredRecoilerTeleporter" };
            int before = player.Energy.BaseValue;
            actuate.Invoke(tethered, new object[] { player, trigger });
            Check(feedback.Failures.SequenceEqual(new[] { Text("你现在还无法回溯。", "You can't recoil yet.") }),
                "Tethered cooldown failure changed.");
            feedback.Failures.Clear();

            tethered.AbilityID = Guid.NewGuid();
            player.Abilities = new ActivatedAbilities { ParentObject = player, AbilityByGuid = new Dictionary<Guid, ActivatedAbilityEntry>
                { [tethered.AbilityID] = new ActivatedAbilityEntry { Enabled = true, CommandCooldown = new CommandCooldown(trigger.Command) } } };
            itemInteractions.Receiver = Item(chinese ? "{{C|回溯信标}}" : "{{C|recoil beacon}}");
            if (chinese)
                itemInteractions.Receiver.AddPart(new VisiblePartNameFixture { ParentObject = itemInteractions.Receiver,
                    Display = "{{C|刻印回溯信标〔本轮〕}}" }, DoRegistration: false);
            string receiver = itemInteractions.Receiver.ShortDisplayNameSingle;
            actuate.Invoke(tethered, new object[] { player, trigger });
            Check(feedback.Failures.SequenceEqual(new[] { Text("目的地没有{{C|刻印回溯信标}}接应你。", "There is no " + receiver + " at the destination to receive you.") })
                && !trigger.InterfaceExitRequested() && player.Energy.BaseValue == before, "The missing receiver message, color or failure branch changed: "
                + string.Join(" / ", feedback.Failures));

            foreach (var (part, range) in new (IPart, bool)[] {
                (new CyberneticsElectromagneticSensor(), true), (new CyberneticsPenetratingRadar(), true),
                (new CyberneticsHighFidelityMatterRecompositer(), false), (new CyberneticsMatterRecompositer(), false), (onboard, false),
            })
            {
                part.ParentObject = sword;
                var description = new GetShortDescriptionEvent { Object = sword };
                part.HandleEvent(description);
                string expected = Text(range ? "本地晶格的算力会扩大这件物品的探测范围。" : "本地晶格的算力会缩短这件物品的冷却时间。",
                    "Compute power on the local lattice " + (range ? "increases this item's range." : "reduces this item's cooldown."));
                Check(description.Postfix.ToString().Contains("{{rules|" + expected + "}}"),
                    "A cybernetic description changed the rules color or text: " + description.Postfix.ToString());
            }
            System.Console.WriteLine("Item interactions: cell menu, equip failure and unequip, both ammunition branches, four recoiler failures and five rules passed.");
        }
        finally
        {
            player.Abilities = null;
            fixture.UnpatchAll(fixture.Id);
            itemInteractions = null;
            feedback = null;
        }
    }

    private sealed class NamingMenuFixture
    {
        internal readonly Queue<int> Choices = new();
        internal readonly List<(string Title, string Intro, string[] Options, char[] Hotkeys)> Menus = new();
        internal string Prompt, DefaultName, EnteredName, Journal, Mural, Gospel;
        internal int MaxLength;
        internal bool EscapeNull;
    }

    private static NamingMenuFixture namingMenu;

    private static bool CaptureNamingMenu(string Title, string Intro, IReadOnlyList<string> Options,
        IReadOnlyList<char> Hotkeys, bool AllowEscape, ref int __result)
    {
        Check(AllowEscape, "A rename or equipment set menu changed escape handling.");
        namingMenu.Menus.Add((Title, Intro, Options.ToArray(), Hotkeys?.ToArray()));
        __result = namingMenu.Choices.Count == 0 ? -1 : namingMenu.Choices.Dequeue();
        return false;
    }

    private static bool CaptureNamingInput(string Message, string Default, int MaxLength, bool ReturnNullForEscape, ref string __result)
    {
        namingMenu.Prompt = Message;
        namingMenu.DefaultName = Default;
        namingMenu.MaxLength = MaxLength;
        namingMenu.EscapeNull = ReturnNullForEscape;
        __result = namingMenu.EnteredName;
        return false;
    }

    private static bool CaptureNamingJournal(string text, string muralText, string gospelText, string category)
    {
        Check(category == "general", "Renaming changed the journal category.");
        namingMenu.Journal = text;
        namingMenu.Mural = muralText;
        namingMenu.Gospel = gospelText;
        return false;
    }

    private static bool FixtureNamingSpice(string __0, ref string __result)
    {
        __result = __0.Replace("<spice.instancesOf.justice.!random.capitalize>", "ProbeJustice").Replace("=spice:instancesOf.justice.!random.capitalize=", "ProbeJustice");
        return false;
    }

    private static bool FixtureNamingDomain(ref string __result)
    {
        __result = "salt";
        return false;
    }

    private static bool FixtureNamingKeyMapped(ref bool __result)
    {
        __result = false;
        return false;
    }

    private static bool FixtureNamingFaction(ref Faction __result)
    {
        __result = null;
        return false;
    }

    private static void VerifyNamingAndLoadout(bool chinese, GameObject player, GameObject companion, GameObject culture)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.naming.menu.fixture");
        void Prefix(MethodBase target, string name)
            => fixture.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), name)) { priority = Priority.First });
        string Text(string zh, string en) => chinese ? zh + StatusMark : en;
        string Plain(string text) => ColorUtility.StripFormatting(text);
        string oldPlayerName = player.Render.DisplayName;
        string oldGameName = The.Game.PlayerName;
        var oldPlayerProper = player.GetIntProperty("ProperNoun");
        var cell = culture.CurrentCell;
        cell.Objects.Add(culture);
        culture.Render.DisplayName = chinese ? "{{W|走商}}" : "{{W|peddler}}";
        culture.SetIntProperty("ProperNoun", 0);
        companion.Render.DisplayName = chinese ? "{{Y|旅伴}}" : "{{Y|Companion}}";
        namingMenu = new NamingMenuFixture();
        feedback = new StatusFeedbackFixture { Actor = player, Visible = true, PopupLogs = true };
        try
        {
            Prefix(AccessTools.Method(typeof(Popup), nameof(Popup.PickOption)), nameof(CaptureNamingMenu));
            Prefix(AccessTools.Method(typeof(Popup), nameof(Popup.AskString)), nameof(CaptureNamingInput));
            Prefix(AccessTools.Method(typeof(Popup), nameof(Popup.ShowFail)), nameof(ContainmentPopupFail));
            Prefix(AccessTools.Method(typeof(Look), nameof(Look.HideTooltips)), nameof(SkipConsumedUi));
            Prefix(AccessTools.Method(typeof(ControlManager), nameof(ControlManager.isKeyMapped),
                new[] { typeof(ConsoleLib.Console.Keys), typeof(List<string>) }), nameof(FixtureNamingKeyMapped));
            Prefix(AccessTools.Method(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment),
                new[] { typeof(string), typeof(string), typeof(string), typeof(string), typeof(string), typeof(MuralCategory),
                    typeof(MuralWeight), typeof(string), typeof(long), typeof(bool) }), nameof(CaptureNamingJournal));
            Prefix(AccessTools.Method(typeof(HistoryKit.HistoricStringExpander), "ExpandString", new[] { typeof(string), typeof(Random) }),
                nameof(FixtureNamingSpice));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.GetMythicDomain), new[] { typeof(int), typeof(Random) }),
                nameof(FixtureNamingDomain));
            Prefix(AccessTools.Method(typeof(Factions), nameof(Factions.GetIfExists), new[] { typeof(string) }), nameof(FixtureNamingFaction));

            InventoryActionEvent Rename(GameObject target, int selection = -1, string entered = null)
            {
                namingMenu.Menus.Clear();
                namingMenu.Prompt = null;
                namingMenu.EnteredName = entered;
                namingMenu.Choices.Enqueue(selection);
                feedback.Popups.Clear();
                var action = new InventoryActionEvent { Actor = player, Item = target, Command = "CompanionRename" };
                Check(player.HandleEvent(action), "Renaming changed the original interaction return.");
                namingMenu.Choices.Clear();
                return action;
            }

            int energy = player.Energy.BaseValue;
            Check(!Rename(companion).InterfaceExitRequested() && namingMenu.Menus.Count == 0 && player.Energy.BaseValue == energy
                && Plain(feedback.Popups.Single()) == Plain(Text("旅伴不想换新名字。", companion.Does("don't") + " want a new name.")),
                "A companion with an original proper name changed its refusal.");

            companion.SetIntProperty("ProperNoun", 0);
            string companionRaw = companion.Render.DisplayName;
            Check(!Rename(companion, 0).InterfaceExitRequested() && player.Energy.BaseValue == energy && feedback.Popups.Count == 0
                && companion.Render.DisplayName == companionRaw && namingMenu.DefaultName == companionRaw
                && namingMenu.MaxLength == 128 && namingMenu.EscapeNull, "Cancelling a companion name changed an original input or state.");
            var menu = namingMenu.Menus.Single();
            Check(menu.Title == Text("为同伴改名", "Rename your companion") && menu.Options.Length == 4
                && (chinese ? menu.Options.Select(Plain).SequenceEqual(new[] {
                    "给旅伴取个名字。" + StatusMark, "从旅伴的文化中随机选取一个名字。" + StatusMark,
                    "从走商的文化中随机选取一个名字。" + StatusMark, "从你自己的文化中随机选取一个名字。" + StatusMark,
                }) : menu.Options[0].StartsWith("Enter a name for ", StringComparison.Ordinal)
                    && menu.Options[1].Contains("Companion") && menu.Options[2].Contains("peddler")
                    && menu.Options[3] == "Choose a random name from your own culture."),
                "The original rename choices changed order, count or culture text: " + string.Join(" / ", menu.Options));
            Check(Plain(namingMenu.Prompt) == Plain(Text("给旅伴取个新名字。", "Enter a new name for " + companion.t() + ".")),
                "The manual rename prompt changed: " + namingMenu.Prompt);

            string newName = "New-Name〔玩家〕";
            Check(Rename(companion, 0, newName).InterfaceExitRequested() && companion.HasProperName
                && companion.Render.DisplayName == newName && companion.GetIntProperty("Renamed") == 1
                && energy - player.Energy.BaseValue is >= 900 and <= 1100, "Naming a companion changed its stored name or energy cost.");
            string done = feedback.Popups.Single();
            Check(chinese ? Plain(done) == "你给旅伴取名为「" + newName + "」。" + StatusMark
                    && Plain(namingMenu.Journal) == "你开始称旅伴为「" + newName + "」。" + StatusMark
                    && namingMenu.Mural.Contains("赐名「" + newName + "」")
                    && namingMenu.Gospel.Contains("彼此的友谊") && namingMenu.Mural.Contains("=name=") && namingMenu.Gospel.Contains("=name=")
                : done.StartsWith("You start calling ", StringComparison.Ordinal) && namingMenu.Journal.Contains("You started calling")
                    && namingMenu.Mural.Contains("brought enlightenment") && namingMenu.Gospel.Contains("cemented"),
                "Naming changed the original confirmation or lost journal bindings: " + done + " / " + namingMenu.Mural + " / " + namingMenu.Gospel);

            player.SetIntProperty("ProperNoun", 0);
            player.SetStringProperty("TitleIfNamed", "Mechanimist paladin");
            Check(Rename(player, 0, "New Player").InterfaceExitRequested() && player.Render.DisplayName == "New Player"
                && namingMenu.Menus.Single().Title == Text("为自己改名", "Rename yourself")
                && (chinese ? namingMenu.Menus.Single().Options[0] == "给自己取个名字。" + StatusMark
                    && feedback.Popups.Single() == "你给自己取名为「New Player」。" + StatusMark
                    : feedback.Popups.Single().Contains("by the name 'New Player'.")),
                "The self-rename branches changed their title, prompt, confirmation or stored value.");

            var titles = player.GetPart<Titles>();
            Check(titles.TitleList == "Mechanimist paladin", "Rename no longer stores the original title.");
            titles.AddTitle("protector of the Stilt", -40);
            titles.AddTitle("player title");
            var titleBuilder = DescriptionBuilder.Create();
            titles.HandleEvent(new GetDisplayNameEvent { Object = player, DB = titleBuilder, AsIfKnown = true });
            var sortBuilder = DescriptionBuilder.Create();
            titles.HandleEvent(new GetDisplayNameEvent { Object = player, DB = sortBuilder, AsIfKnown = true, ForSort = true });
            string[] rawTitles = { "Mechanimist paladin", "protector of the Stilt", "player title" };
            Check(titleBuilder.Titles.SequenceEqual(rawTitles) && sortBuilder.Titles.SequenceEqual(rawTitles),
                "The rename title display changed the original title order, custom text or sorting.");
            var resolveTitles = AccessTools.DeclaredMethod(typeof(DescriptionBuilder), "ResolveTitles");
            string NameWithTitles(DescriptionBuilder builder)
            {
                builder.AddBase("New Player");
                resolveTitles.Invoke(builder, null);
                return builder.ToString();
            }
            string shownTitles = NameWithTitles(titleBuilder);
            string sortedTitles = NameWithTitles(sortBuilder);
            Check(shownTitles.Contains(Text("机械教圣骑士", rawTitles[0]))
                && shownTitles.Contains(Text("高跷守护者", rawTitles[1])) && shownTitles.Contains(rawTitles[2])
                && rawTitles.All(sortedTitles.Contains),
                "The rendered title group lost a translated, authored or sort value: " + shownTitles + " / " + sortedTitles);

            var system = new EquipmentLoadoutSystem();
            var preset = new EquipmentLoadoutSystem.Loadout { Name = "Custom Set" };
            system.Loadouts.Add(preset);
            preset.Parts.Add(new EquipmentLoadoutSystem.LoadoutPart {
                PartName = "Head", partRef = new EquipmentLoadoutSystem.BodyPartRef { PartID = -10, Path = {
                    new EquipmentLoadoutSystem.BodyPartPathElement { Type = "Head", VariantType = "Head" },
                } },
            });
            var missing = new EquipmentLoadoutSystem.LoadoutPart {
                PartName = "Feet", partRef = EquipmentLoadoutSystem.BodyPartRef.FromBodyPart(player.Body._Body),
                EquipID = "missing-relay-id", EquipBlueprint = "GritGateChromeBeacon", EquipDisplayName = "chromeling signal relay",
            };
            preset.Parts.Add(missing);
            namingMenu.Menus.Clear();
            system.PickLoadout();
            menu = namingMenu.Menus.Single();
            Check(menu.Title == Text("切换到哪个装备方案？", "Switch to which equipment set")
                && (chinese ? menu.Options[0].Contains("{{R|缺少装备：铬裔信号中继器}}、{{Y|缺少部位：头部}}")
                    && menu.Options[0].Contains("Custom Set") && menu.Options[0].EndsWith(StatusMark)
                    : menu.Options[0].Contains("{{R|MISSING chromeling signal relay}}, {{Y|NO Head}}"))
                && menu.Hotkeys.SequenceEqual("1abc") && missing.EquipDisplayName == "chromeling signal relay"
                && missing.EquipID == "missing-relay-id" && system.LastLoadout == null,
                "The equipment set preview changed cached data, order or hotkeys: " + string.Join(" / ", menu.Options));
            namingMenu.Menus.Clear();
            namingMenu.Choices.Enqueue(0);
            system.ManageLoadouts();
            Check(namingMenu.Menus.Count == 2
                && namingMenu.Menus[0].Title == Text("{{P|管理装备方案}}", "{{P|Manage Equipment Sets}}")
                && namingMenu.Menus[1].Title == Text("{{P|管理装备方案「Custom Set」}}", "{{P|Manage Custom Set}}")
                && namingMenu.Menus[1].Options.SequenceEqual(new[] { Text("装备", "Equip"), Text("编辑", "Edit"), Text("删除", "Delete") })
                && namingMenu.Menus[1].Hotkeys.SequenceEqual("123"),
                "Equipment set management changed the title, action order or original hotkeys.");
            namingMenu.Menus.Clear();
            system.EditLoadout(preset);
            menu = namingMenu.Menus.Single();
            Check(menu.Hotkeys[0] == 'S' && menu.Options[0] == Text("保存装备方案", "Save Equipment Set")
                && menu.Intro.StartsWith(chinese ? "此方案已记录 2 个装备部位" : "Currently saved 2 parts", StringComparison.Ordinal)
                && preset.Parts.Count == 2 && system.LastLoadout == null, "Cancelling edit changed the equipment set or translated slot list.");
            System.Console.WriteLine("Naming and loadouts: rename menus, refusal, journal, title grants, missing equipment and management passed.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            player.Render.DisplayName = oldPlayerName;
            The.Game.PlayerName = oldGameName;
            player.SetIntProperty("ProperNoun", oldPlayerProper);
            player.RemoveStringProperty("TitleIfNamed");
            player.RemoveIntProperty("Renamed");
            player.RemovePart<Titles>();
            cell.Objects.Remove(culture);
            namingMenu = null;
            feedback = null;
        }
    }

    private sealed class ApplicatorFixture
    {
        internal GameObject Device, Pick, Target, Copy;
        internal Cell Cell;
        internal bool Broken, Unknown, Allow, HasCandidate, Frozen;
        internal int Phase, Selection = -1, Pickers, Repairs, Animations, Copies, Consumed, ModificationCalls;
        internal string AnimateHeading;
        internal string[] AnimateOptions;
        internal (string Text, string Mural, string Gospel)? Record;
        internal int TraitDraws;
        internal LiquidCovered Coating;
        internal List<(int Repaired, int Consumed)> RepairPopupOrder;
    }

    private static ApplicatorFixture applicator;

    private static bool FixtureApplicatorFrozen(ref bool __result) { __result = !applicator.Frozen; return false; }
    private static bool FixtureApplicatorBroken(GameObject __instance, ref bool __result)
    {
        if (__instance != applicator.Device)
            return true;
        __result = applicator.Broken;
        return false;
    }
    private static bool FixtureApplicatorUnderstood(GameObject __instance, ref bool __result)
    {
        if (__instance != applicator.Device)
            return true;
        __result = !applicator.Unknown;
        return false;
    }
    private static bool FixtureApplicatorIdentify(GameObject __instance, ref bool __result)
    {
        if (__instance != applicator.Device)
            return true;
        __result = applicator.Unknown;
        applicator.Unknown = false;
        return false;
    }
    private static bool FixtureApplicatorMatter(ref int __result) { __result = applicator.Phase; return false; }
    private static bool FixtureApplicatorDirection(string Label, ref Cell __result)
    {
        Check(Label == "Animate", "The animator changed its direction prompt binding.");
        __result = applicator.Cell;
        return false;
    }
    private static bool FixtureApplicatorOption(string Intro, IReadOnlyList<string> Options, IReadOnlyList<char> Hotkeys,
        bool AllowEscape, ref int __result)
    {
        Check(AllowEscape && Hotkeys.SequenceEqual("a"), "The animator changed its target hotkey or cancellation.");
        applicator.AnimateHeading = Intro;
        applicator.AnimateOptions = Options.ToArray();
        __result = applicator.Selection;
        return false;
    }
    private static bool FixtureApplicatorPicker(IList<GameObject> Items, ref GameObject __result)
    {
        Check(applicator.Pick == null || Items.Contains(applicator.Pick), "The applicator changed its selected object list.");
        applicator.Pickers++;
        __result = applicator.Pick;
        return false;
    }
    private static bool FixtureApplicatorDestroy(GameObject __instance, ref bool __result)
    {
        Check(__instance == applicator.Device, "The original applicator consumed another object.");
        applicator.Consumed++;
        __result = true;
        return false;
    }
    private static bool FixtureApplicatorRepair(GameObject Subject, GameObject Tool)
    {
        Check(Subject == applicator.Pick && Tool == applicator.Device, "The repair event changed selected item or sprayer.");
        applicator.Repairs++;
        return false;
    }
    private static bool FixtureApplicatorAnimate(GameObject frankenObject, GameObject Using)
    {
        Check(frankenObject == applicator.Target && Using == applicator.Device, "The animation event changed its object or sprayer.");
        applicator.Animations++;
        return false;
    }
    private static bool FixtureApplicatorApplicable(GameObject Object, ref bool __result)
    {
        __result = applicator.HasCandidate && Object == applicator.Target;
        return false;
    }
    private static bool FixtureApplicatorModification(GameObject Object, IModification ModPart, ref bool __result)
    {
        Check(Object == applicator.Target && ModPart is ModMagnetized, "The magnetic applicator changed the selected modification.");
        applicator.ModificationCalls++;
        __result = applicator.Allow;
        return false;
    }
    private static bool FixtureApplicatorReplicatable(GameObject Object, string Context, ref bool __result)
    {
        Check(Object == applicator.Target && Context == "Polygel", "The polygel changed the original replication gate.");
        __result = applicator.Allow;
        return false;
    }
    private static bool FixtureApplicatorCopy(GameObject __instance, bool CopyEffects, ref GameObject __result)
    {
        Check(__instance == applicator.Target && CopyEffects, "The polygel copied the wrong item or dropped its effects.");
        applicator.Copies++;
        __result = applicator.Copy;
        return false;
    }
    private static bool FixtureApplicatorCoating(GameObject __instance, Effect E, ref bool __result)
    {
        Check(__instance == applicator.Target && E is LiquidCovered, "The spray bottle changed the selected coating.");
        applicator.Coating = (LiquidCovered)E;
        __result = true;
        return false;
    }
    private static bool FixtureApplicatorZone(ref string __result)
    {
        __result = QuestText.IsChinese ? "盐沼" : "probe zone";
        return false;
    }

    private static bool FixtureApplicatorTrait(string __0, ref string __result)
    {
        Check(__0 == "<spice.elements.salt.babeTrait.!random>" && applicator.TraitDraws < 2,
            "The original animation trait changed its query or was drawn again.");
        __result = QuestText.IsChinese
            ? (applicator.TraitDraws == 0 ? "两眼闪亮" : "双手各拿一捧盐")
            : (applicator.TraitDraws == 0 ? "bright eyes" : "resilient feet");
        applicator.TraitDraws++;
        return false;
    }

    private static bool CaptureApplicatorHistory(string text, string muralText, string gospelText, string aggregateWith,
        string category, MuralCategory muralCategory, MuralWeight muralWeight, string secretId, long time, bool revealed)
    {
        Check(applicator.Record == null && applicator.TraitDraws == 2 && feedback.Popups.Count == 1
            && applicator.Animations == 0 && applicator.Consumed == 0 && revealed && category == "general"
            && muralCategory == MuralCategory.CommitsFolly && muralWeight == MuralWeight.Medium
            && aggregateWith == null && secretId == null && time == -1L,
            "Animation changed the original journal metadata, trait draws or action order.");
        applicator.Record = (text, muralText, gospelText);
        return false;
    }

    private static void VerifyApplicators(bool chinese, GameObject player, string catalog, string auditDirectory)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.applicators.fixture");
        void Prefix(MethodBase target, string name)
            => fixture.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), name)) { priority = Priority.First });
        void Bind(Type type, string method, string name, params Type[] parameters)
            => Prefix(AccessTools.Method(type, method, parameters.Length == 0 ? null : parameters), name);
        string Text(string zh, string en) => chinese ? zh + StatusMark : en;
        string Plain(string text) => ColorUtility.StripFormatting(text);
        void Output(IEnumerable<string> actual, string zh, string en)
        {
            Check(actual.Select(Plain).SequenceEqual(new[] { Plain(Text(zh, en)) }), "Applicator output changed: " + string.Join(" / ", actual) + " / " + Text(zh, en));
        }
        GameObject Item(string name)
        {
            var obj = new GameObject { Render = new Render { DisplayName = name, Visible = true }, GenderName = "neuter" };
            GC.SuppressFinalize(obj);
            obj.SetBlueprint(new GameObjectBlueprint { Name = name, Tags = new Dictionary<string, string>() });
            obj.Physics = new Physics { ParentObject = obj };
            return obj;
        }
        var previousInventory = player.Inventory;
        player.Inventory = new Inventory { ParentObject = player };
        var liquidRegistry = AccessTools.Field(typeof(LiquidVolume), "_Liquids");
        var priorLiquids = liquidRegistry.GetValue(null);
        var liquids = new StringMap<BaseLiquid>();
        foreach (var (id, label) in new[] { ("water", chinese ? "{{B|淡水}}" : "{{B|water}}"), ("gel", chinese ? "黏胶" : "gel") })
        {
            var blueprint = Blank<LiquidBlueprint>();
            blueprint.DisplayName = blueprint.Adjective = label;
            blueprint.Colors = "bB";
            liquids[id] = new BaseLiquid { ID = id, Blueprint = blueprint };
        }
        liquidRegistry.SetValue(null, liquids);
        var cell = player.CurrentCell.ParentZone.GetCell(5, 4);
        var device = Item(chinese ? "{{C|喷剂}}" : "{{C|applicator}}");
        var target = Item(chinese ? "{{Y|铜箱}}" : "{{Y|bronze box}}");
        var copy = Item(chinese ? "{{Y|铜箱}}" : "{{Y|bronze box}}");
        player.Inventory.Objects.Add(device);
        player.Inventory.Objects.Add(target);
        player.Inventory.Objects.Add(copy);
        device.Physics.InInventory = target.Physics.InInventory = copy.Physics.InInventory = player;
        var animator = new AnimatorSpray { ParentObject = device };
        var repair = new FixitSpray { ParentObject = device };
        var magnet = new MagnetizedApplicator { ParentObject = device };
        var polygel = new Polygel { ParentObject = device };
        var spray = new Spraybottle { ParentObject = device };
        var pellet = new DesalinationPellet { ParentObject = device };
        applicator = new ApplicatorFixture { Device = device, Target = target, Copy = copy };
        feedback = new StatusFeedbackFixture { Actor = player, Visible = true, PopupLogs = true };
        try
        {
            Bind(typeof(GameObject), nameof(GameObject.CheckFrozen), nameof(FixtureApplicatorFrozen));
            Bind(typeof(GameObject), nameof(GameObject.IsBroken), nameof(FixtureApplicatorBroken));
            Bind(typeof(GameObject), nameof(GameObject.Understood), nameof(FixtureApplicatorUnderstood), Type.EmptyTypes);
            Bind(typeof(GameObject), nameof(GameObject.MakeUnderstood), nameof(FixtureApplicatorIdentify), typeof(bool));
            Bind(typeof(GameObject), nameof(GameObject.GetMatterPhase), nameof(FixtureApplicatorMatter));
            Bind(typeof(GameObject), nameof(GameObject.Destroy), nameof(FixtureApplicatorDestroy));
            Bind(typeof(GameObject), nameof(GameObject.Fail), nameof(ContainmentFail));
            Bind(typeof(GameObject), nameof(GameObject.DeepCopy), nameof(FixtureApplicatorCopy));
            Bind(typeof(GameObject), nameof(GameObject.ApplyEffect), nameof(FixtureApplicatorCoating), typeof(Effect), typeof(GameObject));
            Bind(typeof(GameObject), nameof(GameObject.PlayWorldOrUISound), nameof(SkipConsumedUi));
            Bind(typeof(Popup), nameof(Popup.ShowFail), nameof(ContainmentPopupFail));
            Bind(typeof(Popup), nameof(Popup.PickOption), nameof(FixtureApplicatorOption));
            Bind(AccessTools.TypeByName("Extensions"), "ShowFailure", nameof(ContainmentShowFailure), typeof(GameObject), typeof(string));
            Bind(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.PickDirection), nameof(FixtureApplicatorDirection), typeof(string), typeof(GameObject));
            Prefix(typeof(PickItem).GetMethods().Single(method => method.Name == nameof(PickItem.ShowPicker)
                && method.GetParameters()[1].ParameterType == typeof(string)), nameof(FixtureApplicatorPicker));
            Bind(typeof(RepairedEvent), nameof(RepairedEvent.Send), nameof(FixtureApplicatorRepair));
            Bind(typeof(AnimateObject), nameof(AnimateObject.Animate), nameof(FixtureApplicatorAnimate));
            Bind(typeof(CombatJuice), "playPrefabAnimation", nameof(SkipConsumedUi),
                typeof(GameObject), typeof(string), typeof(string), typeof(string), typeof(object), typeof(bool));
            Bind(typeof(Grammar), nameof(Grammar.GetProsaicZoneName), nameof(FixtureApplicatorZone), typeof(Zone));
            Bind(typeof(GameObject), nameof(GameObject.GetMythicDomain), nameof(FixtureNamingDomain), typeof(int), typeof(Random));
            Bind(typeof(HistoryKit.HistoricStringExpander), "ExpandString", nameof(FixtureApplicatorTrait), typeof(string), typeof(Random));
            Bind(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment), nameof(CaptureApplicatorHistory),
                typeof(string), typeof(string), typeof(string), typeof(string), typeof(string), typeof(MuralCategory), typeof(MuralWeight), typeof(string), typeof(long), typeof(bool));
            Bind(typeof(ItemModding), nameof(ItemModding.ModificationApplicable), nameof(FixtureApplicatorApplicable),
                typeof(string), typeof(GameObject), typeof(GameObject), typeof(string));
            Bind(typeof(ItemModding), nameof(ItemModding.ApplyModification), nameof(FixtureApplicatorModification),
                typeof(GameObject), typeof(IModification), typeof(bool), typeof(GameObject), typeof(bool));
            Bind(typeof(CanBeReplicatedEvent), nameof(CanBeReplicatedEvent.Check), nameof(FixtureApplicatorReplicatable));

            bool Apply(IPart part)
            {
                feedback.Popups.Clear();
                feedback.Failures.Clear();
                return part.HandleEvent(new InventoryActionEvent { Actor = player, Item = device, Command = "Apply" });
            }
            void Failure(string zh, string en) => Output(feedback.Failures, zh, en);
            void PopupText(string zh, string en) => Output(feedback.Popups, zh, en);

            applicator.Frozen = true;
            Check(!Apply(animator) && feedback.Popups.Count == 0 && applicator.Consumed == 0, "Frozen actor passed the original spray guard.");
            applicator.Frozen = false;
            applicator.Broken = true;
            foreach (IPart part in new IPart[] { animator, repair, polygel, spray })
            {
                Check(!Apply(part) && applicator.Consumed == 0, "A broken sprayer consumed its item.");
                Output(part == animator ? feedback.Popups : feedback.Failures, "喷头卡住了。", "The sprayer head won't move.");
            }
            Check(!Apply(magnet), "A damaged magnetic applicator passed its gate.");
            string noEffect = device.Does("do", WithoutTitles: true, Short: true, WithIndefiniteArticle: false, Pronoun: true) + " nothing.";
            Failure("喷剂没有任何效果。", noEffect);
            applicator.Broken = false;

            applicator.Unknown = true;
            Check(!Apply(animator) && !applicator.Unknown, "The animator failed to identify before its direction picker.");
            PopupText("你认出这是喷剂！", device.Itis + " " + device.an() + "!");
            applicator.Cell = cell;
            Check(!Apply(animator), "An empty tile passed the animate gate.");
            PopupText("这里没有能赋予生命的物件。", "There's nothing viable to animate here.");
            target.SetIntProperty("Animatable", 1);
            target.Physics.InInventory = null;
            target.Physics._CurrentCell = cell;
            cell.Objects.Add(target);
            Check(!Apply(animator) && applicator.Animations == 0 && applicator.AnimateOptions.Length == 1
                && applicator.AnimateHeading == Text("选择一件家具或其他可赋予生命的物件。", "Choose a piece of furniture or other viable object to animate."),
                "The animate picker changed its target count, prompt or cancel result.");
            applicator.Selection = 0;
            target.AddPart(new Brain { ParentObject = target }, DoRegistration: false);
            Check(!Apply(animator) && applicator.Animations == 0, "An object with a brain passed the original animate gate.");
            PopupText("已经有大脑的物件无法再被赋予生命。", "You can't animate an object that already has a brain.");
            target.RemovePart<Brain>();
            var standalone = Blank<ModInfo>();
            standalone.ID = ScopedStringLoadPatch.ModId;
            string baseStrings = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
            WithProbeStringLayer(chinese, () => new[] { baseStrings },
                () => Check(Apply(animator) && applicator.Animations == 1 && applicator.Consumed == 1,
                    "Animating changed its effect or consumption."), standalone, standaloneOnly: true);
            PopupText("你赋予了铜箱生命。", "You imbue " + target.t() + " with life.");
            Check(applicator.Record.HasValue && applicator.TraitDraws == 2, "The original animation did not write both traits.");
            var history = applicator.Record.Value;
            if (chinese)
            {
                Check(Plain(history.Text) == "你赋予了铜箱生命。为什么？" + StatusMark
                    && Plain(history.Mural) == "游历盐沼时，=name=用铜箱举行了神圣仪式，赋予它生命，又让它两眼闪亮。许多当地人称之为神迹，也有人半信半疑。" + StatusMark
                    && Plain(history.Gospel) == "游历盐沼时，=name=用铜箱举行了神圣仪式，赋予它生命，又让它双手各拿一捧盐。许多当地人称之为神迹。" + StatusMark,
                    "Chinese animator history lost a name, draw or deferred field: " + history);
            }
            else
            {
                string historyPrefix = $"While traveling in probe zone, =name= performed a sacred ritual with {target.an()}, imbuing {target.them} with life and arranging {target.them} ";
                Check(history.Text == $"You imbued {target.an()} with life. Why?"
                    && history.Mural == historyPrefix + "bright eyes. Many of the local denizens declared it a miracle. Some weren't so sure."
                    && history.Gospel == historyPrefix + "resilient feet. Many of the local denizens declared it a miracle.",
                    "English animator history changed: " + history);
            }
            Console.WriteLine("Animator archive: original popup, three journal fields and two ordered trait draws before effect and consumption.");
            cell.Objects.Remove(target);
            target.Physics._CurrentCell = null;
            target.Physics.InInventory = player;
            if (!player.Inventory.Objects.Contains(target))
                player.Inventory.Objects.Add(target);

            applicator.Pick = target;
            target.SetIntProperty("NoRepair", 1);
            Check(!Apply(repair) && applicator.Repairs == 0, "The sprayer repaired an excluded target.");
            Failure("你无法修复它。", "You can't repair that.");
            target.RemoveIntProperty("NoRepair");
            applicator.Phase = 3;
            Check(Apply(repair) && applicator.Repairs == 0 && applicator.Consumed == 2, "Repair changed its intangible branch.");
            PopupText("一些黏稠液体穿过了铜箱。", "Some sticky goop passes through " + target.t() + ".");
            applicator.Phase = 2;
            target.LiquidVolume = new LiquidVolume { ParentObject = target, Volume = 8, MaxVolume = 50, Primary = "water",
                ComponentLiquids = { ["water"] = 1000 } };
            Check(Apply(repair) && applicator.Repairs == 0 && applicator.Consumed == 3 && target.LiquidVolume.Volume == 9
                && target.LiquidVolume.ContainsLiquid("gel"), "Repair changed its original liquid mixing.");
            PopupText("一些黏稠液体混入了铜箱。", "Some sticky goop mixes in with " + target.t() + ".");
            target.LiquidVolume = null;
            applicator.Phase = 1;
            Check(Apply(repair) && applicator.Repairs == 1 && applicator.Consumed == 4, "Repair changed the solid target or sprayer consumption.");
            PopupText("铜箱全身都沾上了黏胶！", target.Does("are") + " covered in sticky goop!");

            Check(!Apply(magnet), "An identified magnetic applicator with no target passed its gate.");
            Failure("喷剂没有任何效果。", noEffect);
            applicator.Unknown = true;
            Check(!Apply(magnet), "An unidentified magnetic applicator with no target passed its gate.");
            Failure("你没有可以磁化的物品。", "You have no items that can be magnetized.");
            applicator.HasCandidate = true;
            Check(!Apply(magnet) && applicator.ModificationCalls == 1 && applicator.Consumed == 4, "A failed magnetic modification consumed the device.");
            Failure("什么也没发生。", "Nothing happens.");
            applicator.Allow = true;
            Check(Apply(magnet) && applicator.ModificationCalls == 2 && applicator.Consumed == 5
                && feedback.Popups.Select(Plain).SequenceEqual(new[] {
                    Plain(Text("铜箱被磁化了！", target.Does("become") + " magnetized!")),
                    Plain(Text("喷剂失去了磁性，碎成了粉末。", device.Does("lose", Single: true) + " its magnetic charge and crumbles to powder.")),
                }), "The magnetic modification changed its original success order: " + string.Join(" / ", feedback.Popups));

            applicator.Allow = false;
            Check(!Apply(polygel) && applicator.Copies == 0 && applicator.Consumed == 5, "Polygel copied an excluded target.");
            PopupText("喷涂器发出一声刺耳的嗡鸣，侧面的未授权符号闪了一下。",
                "A loud buzz is emitted. The unauthorized glyph flashes on the side of the applicator.");
            applicator.Allow = true;
            applicator.Unknown = true;
            Check(Apply(polygel) && applicator.Copies == 1 && applicator.Consumed == 6 && !applicator.Unknown
                && feedback.Popups.Select(Plain).SequenceEqual(new[] {
                    Plain(Text("你认出这是喷剂！", device.Itis + " " + device.an() + "!")),
                    Plain(Text("变形聚合胶变成了另一件铜箱！", "The polygel morphs into another " + copy.GetDisplayName() + "!")),
                }), "The polygel changed copy consumption or notice order: " + string.Join(" / ", feedback.Popups));

            device.LiquidVolume = new LiquidVolume { ParentObject = device, MaxVolume = 50 };
            Check(!Apply(spray), "The empty sprayer bypassed the volume gate.");
            Failure("喷剂是空的。", device.Does("are") + " empty.");
            device.LiquidVolume.Volume = 5;
            device.LiquidVolume.Primary = "water";
            device.LiquidVolume.ComponentLiquids["water"] = 1000;
            string liquidName = device.LiquidVolume.GetLiquidName();
            Check(Apply(spray) && applicator.Coating != null && applicator.Coating.Duration is >= 5 and <= 10
                && applicator.Coating.Liquid.Volume == 1 && applicator.Consumed == 6, "The spray coating altered its volume, duration or consumption.");
            PopupText("铜箱身上沾满了" + liquidName + "！", target.Does("are") + " covered in " + liquidName + "!");

            Check(!Apply(pellet) && applicator.Consumed == 6, "The desalination pellet consumed a dry target or itself.");
            Failure("似乎没有任何效果。", "It doesn't seem to do anything.");
            var previousSeen = The.Game.BlueprintsSeen;
            var previousKnowledge = Examiner.UnderstandingTable;
            WithProbeStringLayer(chinese, () => new[] { Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml") }, () =>
            {
                var exam = new Examiner { ParentObject = device, Complexity = 4, EpistemicStatus = 0 };
                try
                {
                    The.Game.BlueprintsSeen = new HashSet<string>();
                    Examiner.ResetGlobals();
                    device.AddPart(exam, DoRegistration: false);
                    applicator.RepairPopupOrder = new List<(int, int)>();
                    Check(Apply(repair) && exam.Understanding == exam.Complexity && applicator.Repairs == 2 && applicator.Consumed == 7,
                        "Using the unfamiliar repair spray changed repair, consumption or identification.");
                    Check(applicator.RepairPopupOrder.SequenceEqual(new[] { (1, 6), (2, 7) }) && feedback.Popups.Count == 2
                        && Plain(feedback.Popups[0]) == Plain(Text("铜箱全身都沾上了黏胶！", target.Does("are") + " covered in sticky goop!"))
                        && (chinese ? Plain(feedback.Popups[1]) == "你记住了辨认喷剂的特征。"
                            : Plain(feedback.Popups[1]).StartsWith("You commit the distinguishing characteristics of ", StringComparison.Ordinal)
                                && Plain(feedback.Popups[1]).EndsWith("applicator to memory.", StringComparison.Ordinal)),
                        "The repair spray changed its original identification copy or popup order: " + string.Join(" / ", feedback.Popups));
                    string notice = feedback.Popups[1];
                    Check(Apply(repair) && feedback.Popups.Count == 1 && applicator.RepairPopupOrder.Last() == (2, 7),
                        "The original repair spray identified an already known item again.");
                    File.WriteAllText(Path.Combine(auditDirectory, "harmony-fixit-identification-" + (chinese ? "zh" : "en") + ".json"),
                        Newtonsoft.Json.JsonConvert.SerializeObject(new { notice, understood = exam.Understanding,
                            repairs = applicator.Repairs, consumed = applicator.Consumed, repeated = feedback.Popups.Count }));
                }
                finally
                {
                    applicator.RepairPopupOrder = null;
                    device.RemovePart<Examiner>();
                    Examiner.UnderstandingTable = previousKnowledge;
                    The.Game.BlueprintsSeen = previousSeen;
                }
            }, standalone, standaloneOnly: true);
            Console.WriteLine("Repair spray identification: the stock Examiner produces the second popup after repair and consumption only once.");
            System.Console.WriteLine("Applicators: animator targeting, repair phases, magnetic modification, duplication, spray coating and dry pellet passed.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            cell.Objects.Remove(target);
            player.Inventory = previousInventory;
            liquidRegistry.SetValue(null, priorLiquids);
            applicator = null;
            feedback = null;
        }
    }

    private static bool FeedbackParticle(GameObject __instance, string Text, char Color, bool IgnoreVisibility,
        float juiceDuration, float floatLength)
    {
        Check(__instance == feedback.Actor && !IgnoreVisibility && juiceDuration == 1.5f && floatLength == -8f,
            "A stock status particle changed its actor, visibility or timing.");
        feedback.Particles.Add((Text, Color));
        feedback.LogsAtParticle = stepOutput.Count;
        return false;
    }

    private static bool FeedbackPopup(string Message, bool LogMessage, bool CopyScrap, bool Capitalize, bool DimBackground)
    {
        Check(LogMessage == (switchFixture != null || feedback.PopupLogs) && CopyScrap && Capitalize && DimBackground,
            "A status or switch message changed its popup channel.");
        feedback.Popups.Add(Message);
        applicator?.RepairPopupOrder?.Add((applicator.Repairs, applicator.Consumed));
        return false;
    }

    private static bool FeedbackRustDeath(GameObject __instance, string Reason, string ThirdPersonReason)
    {
        if (feedback?.Actor != __instance || Reason != "You were reduced to dust.")
            return true;
        var type = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.SpecialDeathText");
        string display = (string)AccessTools.Method(type, "AtDeath").Invoke(null, new object[] { __instance, Reason });
        feedback.RustDeath = (__instance, Reason, ThirdPersonReason, display, stepOutput.Count);
        return false;
    }

    private static bool ContainmentPopupFail(string Message)
    {
        feedback.Popups.Add(Message);
        return false;
    }

    private static bool ContainmentShowFailure(string __1, ref bool __result)
    {
        feedback.Failures.Add(__1);
        __result = false;
        return false;
    }

    private static bool ContainmentFail(string __0, ref bool __result)
        => ContainmentShowFailure(__0, ref __result);

    private sealed class DeploymentProbe
    {
        internal string Heading;
        internal string Direction;
        internal string DirectionHeading;
        internal string TimerPrompt;
        internal int? Timer;
        internal GameObject Pick;
        internal bool CancelPick;
        internal GameObject Turret;
        internal int Chance;
        internal List<Cell> Cone;
        internal string Confirmation;
        internal DialogResult Consent;
        internal readonly List<(GameObject Target, int Amount, GameObject Actor)> Heat = new();
    }

    private static DeploymentProbe deployment;

    private sealed class BreathProbe : BreatherBase
    {
        internal string Breath;
        internal readonly List<Cell> Cells = new();
        public override string GetBreathName() => Breath;
        public override void BreatheInCell(Cell C, ScreenBuffer Buffer, bool doEffect = true) => Cells.Add(C);
    }

    private static bool DeployPick(string Title, IList<GameObject> Objects, bool AllowEscape, ref GameObject __result)
    {
        Check(AllowEscape && Objects.Contains(deployment.Pick), "The stock deployment list or escape setting changed.");
        deployment.Heading = Title;
        __result = deployment.CancelPick ? null : deployment.Pick;
        return false;
    }

    private static bool DeployDirection(string __0, ref string __result)
    {
        deployment.DirectionHeading = __0;
        __result = deployment.Direction;
        return false;
    }

    private static bool DeployTimer(string Message, int Start, int Min, int Max, ref int? __result)
    {
        Check((Start, Min, Max) == (1, 0, 10), "The original countdown bounds changed.");
        deployment.TimerPrompt = Message;
        __result = deployment.Timer;
        return false;
    }

    private static bool DeployCone(ref List<Cell> __result)
    {
        __result = deployment.Cone?.ToList();
        return false;
    }

    private static bool DeployBuffer(ref ScreenBuffer __result)
    {
        __result = ScreenBuffer.create(1, 1);
        return false;
    }

    private static bool DeployConfirm(string Message, ref DialogResult __result)
    {
        deployment.Confirmation = Message;
        __result = deployment.Consent;
        return false;
    }

    private static bool DeployHeat(GameObject __instance, int Amount, GameObject Actor, ref bool __result)
    {
        deployment.Heat.Add((__instance, Amount, Actor));
        __result = true;
        return false;
    }

    private static bool DeployTurretCreate(GameObject weapon, GameObject owner, bool overrideSupply, ref GameObject __result)
    {
        Check(weapon == deployment.Pick && owner == feedback.Actor && !overrideSupply,
            "The stock deployment changed the weapon, owner or ammunition decision.");
        __result = deployment.Turret;
        return false;
    }

    private static bool DeployEstimate(string Stat, string Vs, ref int __result)
    {
        Check(Stat == "Intelligence" && (Vs is "Tinkering Mine Disarm" or "Tinkering Bomb Disarm"),
            "The stock disarming estimate changed its statistic or action.");
        __result = deployment.Chance;
        return false;
    }

    private static void VerifyBerateFailures(bool chinese, GameObject player, GameObject witness)
    {
        var fixture = new Harmony("qud.zh.berate-failure-fixture");
        void Prefix(MethodBase target, string prefix) => fixture.Patch(target,
            prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), prefix)) { priority = Priority.First });
        var originalConsole = Look._TextConsole;
        var originalBuffer = TextConsole.ScrapBuffer;
        var originalPosition = (player.Physics._CurrentCell, witness.Physics._CurrentCell, player.Physics.Temperature);
        var originalPlayer = The.Game.Player._Body;
        var zone = new Zone(20, 10) { ZoneID = "JoppaWorld.3.3.1.1.10" };
        try
        {
            Look._TextConsole = Blank<TextConsole>();
            TextConsole.ScrapBuffer = ScreenBuffer.create(80, 25);
            Prefix(AccessTools.Method(typeof(XRLCore), nameof(XRLCore.RenderMapToBuffer)), nameof(SkipConsumedUi));
            Prefix(AccessTools.Method(typeof(Cell), nameof(Cell.IsVisible), Type.EmptyTypes), nameof(FixtureNoCellVisibility));
            player.Physics._CurrentCell = zone.GetCell(2, 4);
            string localName = chinese ? "{{Y|旅伴}}" : "{{Y|Companion}}";
            foreach (var (missing, frozen, distance, zh, en) in new[] {
                (true, false, 1, "你没有舌头，无法斥责" + localName + "。", "You cannot berate {0} without a tongue."),
                (false, true, 1, "冻结时，你无法斥责" + localName + "。", "You cannot berate {0} while frozen."),
                (false, false, 12, "你无法与" + localName + "建立心灵联系。", "You cannot make telepathic contact with {0}."),
            })
            {
                player.Physics.Temperature = player.Physics.BrittleTemperature + (frozen ? -1 : 10);
                var dest = zone.GetCell(2 + distance, 4);
                witness.Physics._CurrentCell = dest;
                dest.Objects.Clear();
                dest.Objects.Add(witness);
                feedback.Popups.Clear();
                string expected = "{{r|" + (chinese ? zh : string.Format(en, witness.t())) + "}}" + (chinese ? StatusMark : "");
                Check(Persuasion_Berate.ApplyBerate(player, dest, missing) == 0 && !witness.HasEffect<Shamed>()
                    && feedback.Popups.SequenceEqual(new[] { expected }) && stepOutput.Count == 0,
                    "Berate changed a stock rejection, nested name, popup channel or combat result: " + string.Join(" / ", feedback.Popups));
                feedback.Popups.Clear();
                The.Game.Player._Body = CookbookObject("Uninvolved spectator", "spectator");
                Check(Persuasion_Berate.ApplyBerate(player, dest, missing) == 0 && feedback.Popups.Count == 0,
                    "An NPC berate attempt emitted a player-only failure.");
                The.Game.Player._Body = originalPlayer;
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            Look._TextConsole = originalConsole;
            TextConsole.ScrapBuffer = originalBuffer;
            (player.Physics._CurrentCell, witness.Physics._CurrentCell, player.Physics.Temperature) = originalPosition;
            The.Game.Player._Body = originalPlayer;
        }
        Console.WriteLine("Berate: native tongue, freezing and contact failures retained target color and player-only popups.");
    }

    private static void VerifyDeploymentNotices(bool chinese, GameObject player, GameObject witness)
    {
        var harmony = new Harmony("hallelujahjeff.qud.zh.deployment.verify");
        void Prefix(Type type, string method, string adapter, params Type[] parameters)
        {
            var target = AccessTools.Method(type, method, parameters.Length > 0 ? parameters : null);
            Check(target != null, "Missing stock deployment boundary for " + adapter);
            harmony.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), adapter)) { priority = Priority.First });
        }

        string Text(string zh, string en, bool tagged = true) => chinese ? zh + (tagged ? StatusMark : "") : en;
        void Reset(GameObject visible, bool show = true)
        {
            stepOutput.Clear();
            deployment = new DeploymentProbe { Direction = "E", Timer = 4 };
            feedback = new StatusFeedbackFixture { Actor = visible, Visible = show, PopupLogs = true };
            if (visible.Energy != null)
                visible.Energy.BaseValue = 1000;
        }
        void Log(string expected, string color)
        {
            Check(stepOutput.Count == 1 && stepOutput[0].Channel == "log"
                && ColorUtility.StripFormatting(stepOutput[0].Message).Equals(expected, StringComparison.OrdinalIgnoreCase)
                && stepOutput[0].Message.Contains(color), "Unexpected deployment log: " + expected + " / " + string.Join(", ", stepOutput));
        }
        GameObject Item(string name)
        {
            var item = new GameObject { Render = new Render { DisplayName = "{{Y|" + name + "}}", Visible = true }, GenderName = "neuter" };
            GC.SuppressFinalize(item);
            item.SetBlueprint(new GameObjectBlueprint { Name = name, Tags = new Dictionary<string, string>() });
            item.Physics = new Physics { ParentObject = item, IsReal = true };
            item.AddPart(item.Physics, DoRegistration: false);
            return item;
        }

        try
        {
            Prefix(typeof(Popup), nameof(Popup.PickGameObject), nameof(DeployPick));
            Prefix(typeof(Popup), nameof(Popup.AskNumber), nameof(DeployTimer));
            Prefix(typeof(Popup), nameof(Popup.ShowYesNoCancel), nameof(DeployConfirm));
            Prefix(typeof(Popup), nameof(Popup.ShowYesNo), nameof(DeployConfirm));
            Prefix(typeof(Popup), nameof(Popup.ShowFail), nameof(ContainmentPopupFail));
            Prefix(typeof(GameObject), nameof(GameObject.Fail), nameof(ContainmentFail), typeof(string));
            Prefix(typeof(PickDirection), nameof(PickDirection.ShowPicker), nameof(DeployDirection), typeof(string));
            Prefix(typeof(Cell), nameof(Cell.PlayWorldSound), nameof(SkipConsumedUi));
            Prefix(typeof(ScreenBuffer), nameof(ScreenBuffer.GetScrapBuffer1), nameof(DeployBuffer));
            Prefix(typeof(XRLCore), nameof(XRLCore.RenderMapToBuffer), nameof(SkipConsumedUi));
            Prefix(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.PickCone), nameof(DeployCone));
            Prefix(typeof(GameObject), nameof(GameObject.TemperatureChange), nameof(DeployHeat));
            Prefix(typeof(GameObject), nameof(GameObject.SaveChance), nameof(DeployEstimate));
            Prefix(typeof(IntegratedWeaponHosts), nameof(IntegratedWeaponHosts.GenerateTurret), nameof(DeployTurretCreate));

            var skill = new Tinkering_LayMine { ParentObject = player };
            var inv = new Inventory { ParentObject = player };
            player.AddPart(inv, DoRegistration: false);
            var attempt = AccessTools.Method(typeof(Tinkering_LayMine), "AttemptLayMine");
            var dest = player.CurrentCell.GetCellFromDirection("E");
            bool Lay(bool timed) => (bool)attempt.Invoke(skill, new object[] { timed });
            Reset(player);
            Check(!Lay(false) && feedback.Popups.SequenceEqual(new[] { Text("你没有可布设的爆炸物！", "You have no explosives to deploy!") }),
                "The empty-stock deployment prompt did not use its original path.");
            foreach (bool timed in new[] { false, true })
            {
                Reset(player);
                var payload = Item(chinese ? "试验手雷" : "test grenade");
                payload.AddPart(new Tinkering_Layable { ParentObject = payload }, DoRegistration: false);
                var mine = Item(chinese ? "试验装置" : "test device");
                var part = new Tinkering_Mine { ParentObject = mine, Explosive = payload, Timer = timed ? 5 : -1, Armed = false };
                mine.AddPart(part, DoRegistration: false);
                mine.Physics.InInventory = player;
                inv.Objects.Add(mine);
                deployment.Pick = mine;
                deployment.Direction = null;
                string title = Text(timed ? "选择要设为定时炸弹的爆炸物。" : "选择要布设为地雷的爆炸物。",
                    timed ? "Select an explosive to set as a bomb:" : "Select an explosive to lay as a mine:") + "\n\n";
                Check(!Lay(timed) && stepOutput.Count == 0 && !part.Armed && deployment.Heading == title
                    && deployment.DirectionHeading == Text("选择布设位置", "Lay Mine"),
                    "Canceling deployment changed the original choice or prompts: " + deployment.Heading + " / " + deployment.DirectionHeading);
                deployment.Direction = "E";
                var obstacle = Item(chinese ? "障碍物" : "obstacle");
                obstacle.Render.RenderLayer = 6;
                dest.AddObject(obstacle);
                string obstructed = Text("你无法在那个位置布设！", "You can't deploy there!");
                Check(!Lay(timed) && feedback.Popups.SequenceEqual(new[] { obstructed }) && stepOutput.Count == 0 && !part.Armed,
                    "The original blocked tile did not return its skill failure.");
                dest.RemoveObject(obstacle);
                if (timed)
                {
                    deployment.Timer = null;
                    Check(!Lay(true) && !part.Armed && stepOutput.Count == 0 && player.Energy.BaseValue == 1000
                        && deployment.TimerPrompt == Text("要把引信设为多少回合？最多 10 回合。", "For how many rounds would you like to set the timer? (max=10)"),
                        "The original bomb countdown cancellation changed: " + deployment.TimerPrompt);
                    deployment.Timer = 4;
                }
                Check(Lay(timed) && part.Armed && part.Owner == player && part.Timer == (timed ? 5 : -1)
                    && mine.CurrentCell == dest && player.Energy.BaseValue < 1000, "The stock skill lost its deployment, countdown, or action cost.");
                string name = NativeParameterName(mine);
                Log(Text((timed ? "你设置了" : "你布设了") + name + "。", "You " + (timed ? "set" : "lay") + " a " + name + "."), "{{Y|");
                dest.RemoveObject(mine);

                Reset(player);
                var ready = Item(chinese ? (timed ? "试验炸弹" : "试验地雷") : (timed ? "test bomb" : "test mine"));
                var readyPart = new Tinkering_Mine { ParentObject = ready, Explosive = payload, Timer = timed ? 5 : -1, Armed = false };
                ready.AddPart(readyPart, DoRegistration: false);
                ready.Physics.InInventory = player;
                inv.Objects.Add(ready);
                dest.AddObject(obstacle);
                Check(!readyPart.AttemptLay(player) && feedback.Failures.SequenceEqual(new[] { obstructed }) && !readyPart.Armed,
                    "The ready-item deployment did not preserve the blocked tile and failure channel.");
                dest.RemoveObject(obstacle);
                Check(readyPart.AttemptLay(player) && readyPart.Armed && readyPart.Owner == player && ready.CurrentCell == dest,
                    "Stock ready-item deployment lost its original armed state, holder or destination.");
                name = NativeParameterName(ready);
                Log(Text((timed ? "你设置了" : "你布设了") + name + "。", "You " + (timed ? "set" : "lay") + " the " + name + "."), "{{Y|");
                dest.RemoveObject(ready);
            }

            Reset(player);
            var unknown = Item(chinese ? "试验装置" : "test device");
            var explosive = Item(chinese ? "试验手雷" : "test grenade");
            explosive.AddPart(new Tinkering_Layable { ParentObject = explosive }, DoRegistration: false);
            var unknownMine = new Tinkering_Mine { ParentObject = unknown, Explosive = explosive, Armed = false };
            unknown.AddPart(unknownMine, DoRegistration: false);
            var examiner = new Examiner { ParentObject = unknown, Complexity = 4, KeepTile = true, Unknown = null, Alternate = null };
            unknown.AddPart(examiner, DoRegistration: false);
            examiner.EpistemicStatus = 0;
            unknown.Physics.InInventory = player;
            inv.Objects.Add(unknown);
            deployment.Pick = unknown;
            Check(!unknown.Understood() && Lay(false) && unknownMine.Armed && unknown.CurrentCell == dest,
                "The unexamined explosive did not enter the original unnamed branch.");
            Log(Text("你丢下了某样东西。", "You drop something.", tagged: false), "");
            dest.RemoveObject(unknown);

            var turretSkill = new Tinkering_DeployTurret { ParentObject = player };
            bool DeployTurret() => turretSkill.FireEvent(Event.New("CommandDeployTurret"));
            Reset(player);
            Check(!DeployTurret() && feedback.Failures.SequenceEqual(new[] {
                Text("你没有可用来部署的远程武器。", "You have no missile weapons to deploy.") }),
                "The original empty turret inventory did not reach its failure.");
            var weapon = Item(chinese ? "试验步枪" : "test rifle");
            weapon.AddPart(new MissileWeapon { ParentObject = weapon, FiresManually = true }, DoRegistration: false);
            weapon.Physics.InInventory = player;
            inv.Objects.Add(weapon);
            Reset(player);
            deployment.Pick = weapon;
            deployment.CancelPick = true;
            string chooseWeapon = Text("[选择要装到炮塔上的武器]", "[Select a weapon to deploy on the turret]") + "\n\n";
            Check(!DeployTurret() && deployment.Heading == chooseWeapon && deployment.DirectionHeading == null
                && inv.Objects.Contains(weapon) && player.Energy.BaseValue == 1000,
                "Canceling the weapon picker changed the stock list, heading or time: " + deployment.Heading);
            deployment.CancelPick = false;
            deployment.Direction = null;
            string direction = Text("部署 试验步枪", "Deploy test rifle");
            Check(!DeployTurret() && deployment.DirectionHeading == direction && inv.Objects.Contains(weapon)
                && player.Energy.BaseValue == 1000, "The turret direction title or cancellation changed: " + deployment.DirectionHeading);
            deployment.Direction = "E";
            var terrain = Item("excavation");
            terrain.SetBlueprint(new GameObjectBlueprint { Name = "excavation",
                Tags = new Dictionary<string, string> { ["ExcavatoryTerrainFeature"] = "" } });
            dest.AddObject(terrain);
            Check(!DeployTurret() && feedback.Failures.SequenceEqual(new[] {
                Text("你不能在那里部署！", "You can't deploy there!") }) && inv.Objects.Contains(weapon)
                && player.Energy.BaseValue == 1000, "The original blocked turret target changed its failure or cost.");
            dest.RemoveObject(terrain);
            var turret = Item(chinese ? "试验炮塔〔第2轮〕" : "test turret");
            deployment.Turret = turret;
            Check(DeployTurret() && turret.CurrentCell == dest && player.Energy.BaseValue is >= -1200 and <= -800,
                "The original turret placement or its energy cost changed: " + player.Energy.BaseValue);
            Log(Text("你部署了试验炮塔。", "You deploy a test turret."), "{{Y|");
            dest.RemoveObject(turret);

            foreach (bool timed in new[] { false, true })
            {
                Reset(player);
                var device = Item(chinese ? (timed ? "试验定时炸弹" : "试验地雷") : (timed ? "test bomb" : "test mine"));
                var fuse = new Tinkering_Mine { ParentObject = device, Timer = timed ? 4 : -1, Explosive = explosive, Armed = false };
                device.AddPart(fuse, DoRegistration: false);
                dest.AddObject(device);
                string name = NativeParameterName(device);
                Check(fuse.AttemptArm(player) && fuse.Armed && fuse.Owner == player && player.Energy.BaseValue is >= -100 and <= 100,
                    "Arming changed the original owner, state or time.");
                Log(Text("你启动了" + name + "的引信。", "You arm the " + name + "."), "{{Y|");

                Reset(player);
                deployment.Chance = timed ? 46 : 11;
                deployment.Consent = DialogResult.No;
                bool below = !timed;
                int displayedChance = timed ? 30 : 10;
                string color = Stat.GetChanceColor(timed ? 30 : 0);
                string nameWithColor = device.t(AsIfKnown: false, Single: true);
                var disarmCaption = new VisiblePartNameFixture { ParentObject = device, Display = "{{Y|待拆除装药〔本轮〕}}" };
                if (chinese)
                    device.AddPart(disarmCaption, DoRegistration: false);
                string enChance = $"Failing to disarm {nameWithColor} will detonate {device.it}. You estimate you have"
                    + (below ? " less than a " : " about a ") + color + displayedChance + "%" + color
                    + " chance of success. Do you want to make the attempt?";
                string deviceName = chinese ? CreatureNoticeText.VisibleName(device) : nameWithColor;
                string zhChance = "拆除" + deviceName + "的引信失败会引爆它。你估计成功率"
                    + (below ? "不足" : "约为") + color + displayedChance + "%" + color + "。要尝试拆除吗？";
                string prompt = Text(zhChance, enChance);
                Check(!fuse.AttemptDisarm(player) && fuse.Armed && stepOutput.Count == 0 && feedback.Saves == 0
                    && deployment.Confirmation == prompt && player.Energy.BaseValue == 1000,
                    "The original disarm decline, estimate or color changed: " + deployment.Confirmation + " / " + prompt);
                if (chinese)
                    device.RemovePart(disarmCaption);
                deployment.Consent = DialogResult.Yes;
                feedback.Save = true;
                feedback.SaveInputs = ("Intelligence", 9 + explosive.GetTier() + explosive.GetMark(),
                    timed ? "Tinkering Bomb Disarm" : "Tinkering Mine Disarm");
                Check(fuse.AttemptDisarm(player) && !fuse.Armed && feedback.Saves == 1 && player.Energy.BaseValue is >= -100 and <= 100,
                    "The successful original save did not remove the armed state or use the original action cost.");
                Log(Text("你解除了" + name + "的引信。", "You disarm the " + name + "."), "{{Y|");
                dest.RemoveObject(device);
            }

            foreach (var (actor, visible, custom) in new[] { (player, true, false), (player, true, true), (witness, true, true), (witness, false, true) })
            {
                Reset(actor, visible);
                string name = chinese ? "寒雾" : "frost mist";
                var breath = new BreathProbe { ParentObject = actor, Breath = custom ? "{{C|" + name + "}}" : "" };
                AccessTools.Field(typeof(BaseMutation), "_Entry").SetValue(breath, new FireBreather().GetMutationEntry());
                var target = actor.CurrentCell.GetCellFromDirection("E");
                deployment.Cone = new List<Cell> { target };
                if (actor == player)
                {
                    deployment.Consent = DialogResult.No;
                    Check(!BreatherBase.Cast(breath) && breath.Cells.Count == 0 && stepOutput.Count == 0
                        && actor.Energy.BaseValue == 1000
                        && deployment.Confirmation == Text("确定要以自己为目标吗？", "Are you sure you want to target yourself?", tagged: false),
                        "Canceling a single-cell breath changed the original prompt or action.");
                }
                deployment.Consent = DialogResult.Yes;
                Check(BreatherBase.Cast(breath) && breath.Cells.SequenceEqual(new[] { target }) && actor.Energy.BaseValue < 1000,
                    "The original breath lost its chosen cell or energy cost.");
                string line = stepOutput.Count == 1 ? stepOutput[0].Message : "";
                Check(visible ? line.Contains(Text(custom ? "喷出一片锥形的{{C|寒雾}}！" : "喷出扇形吐息！",
                    custom ? "a cone of {{C|frost mist}}!" : "a cone of !", tagged: custom)) : line == "",
                    "The untyped or configured breath changed its emitted name or gate: " + line);
            }

            foreach (var (holder, visible) in new[] { (null, true), (player, true), (witness, true), (witness, false) })
            {
                var device = Item(chinese ? "过载装置" : "overload device");
                device.SetIntProperty("Breakable", 1);
                device.Physics._CurrentCell = player.CurrentCell;
                device.Physics.InInventory = holder;
                Reset(holder ?? device, visible);
                feedback.OtherVisible = device;
                ChargeUsedEvent.Send(device, holder, 100000, 100000, PowerLoadLevel: 100);
                Check(deployment.Heat.Count == 0 && !device.IsBroken() && stepOutput.Count == 0, "Normal charge use began overheating.");
                ChargeUsedEvent.Send(device, holder, 100000, 100000, PowerLoadLevel: 200);
                Check(device.GetEffect<Broken>()?.FromOverload == true && deployment.Heat.SequenceEqual(holder == null
                    ? new[] { (device, 1001, (GameObject)null) } : new[] { (device, 1001, holder), (holder, 1001, holder) })
                    && feedback.Particles.Count == 1 && feedback.LogsAtParticle == 0,
                    "The original overheating, breakage or particle order changed.");
                if (visible)
                {
                    string owner = holder == null ? "" : holder == player ? "你的" : "旅伴的";
                    string english = holder == null ? "The " : holder == player ? "Your " : "Companion's ";
                    Log(Text(owner + "过载装置过热了！", english + "overload device overheats!"), "{{Y|");
                }
                else
                    Check(stepOutput.Count == 0, "The invisible overheat emitted a log.");
            }
        }
        finally
        {
            deployment = null;
            harmony.UnpatchAll(harmony.Id);
        }
        System.Console.WriteLine("Deployment notices: stock placement, timer and cancellation, named/empty breath, and overload ownership and visibility passed.");
    }

    private static string NativeParameterName(GameObject obj)
        => ColorUtility.StripFormatting(obj.GetDisplayName(Reference: true, BaseOnly: true)).Replace(StatusMark, "");

    private static bool SpitterSelection(int Radius, int Range, bool Locked, AllowVis VisLevel, string Label, ref List<Cell> __result)
    {
        Check(Radius == 1 && Range == 8 && !Locked && VisLevel == AllowVis.OnlyVisible, "The stock spitter picker settings changed.");
        deployment.DirectionHeading = Label;
        __result = deployment.Cone;
        return false;
    }

    private static bool SpitterExpectedDiagnostic(string Message)
        => !Message.StartsWith("No liquids to spit (Creature: ", StringComparison.Ordinal);

    private static void VerifySpitAndCharge(bool chinese, GameObject player, GameObject cell)
    {
        var harmony = new Harmony("hallelujahjeff.qud.zh.spit-charge.verify");
        void Prefix(Type type, string method, string adapter, params Type[] parameters)
        {
            var target = AccessTools.Method(type, method, parameters.Length == 0 ? null : parameters);
            Check(target != null, "Missing spit or charge probe boundary " + method);
            harmony.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), adapter)) { priority = Priority.First });
        }
        string Text(string zh, string en) => chinese ? zh + StatusMark : en;
        void Reset()
        {
            stepOutput.Clear();
            feedback = new StatusFeedbackFixture { Actor = player, Visible = true, PopupLogs = true };
            deployment = new DeploymentProbe();
            player.Energy.BaseValue = 1000;
        }
        bool previousEmit = tinkeringUsesNativeEmit;
        try
        {
            Prefix(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.PickBurst), nameof(SpitterSelection),
                typeof(int), typeof(int), typeof(bool), typeof(AllowVis), typeof(string));
            Prefix(typeof(Popup), nameof(Popup.ShowFail), nameof(ContainmentPopupFail));
            Prefix(typeof(MetricsManager), nameof(MetricsManager.LogError), nameof(SpitterExpectedDiagnostic), typeof(string));
            var spit = new LiquidSpitter { ParentObject = player };
            bool Spit() => spit.HandleEvent(new CommandEvent { Command = "CommandSpitLiquid" });
            Reset();
            Check(!Spit() && feedback.Popups.SequenceEqual(new[] { Text("你没有可喷吐的液体！", "You lack a liquid to spit!") })
                && player.Energy.BaseValue == 1000, "Spitter without a liquid did not reach the original rejection.");
            spit.Liquids.Add("water");
            Reset();
            Check(!Spit() && deployment.DirectionHeading == Text("喷吐", "Spit") && player.Energy.BaseValue == 1000,
                "Spit picker label or cancellation changed: " + deployment.DirectionHeading);
            var farZone = new Zone(20, 20) { ZoneID = player.CurrentZone.ZoneID };
            deployment.Cone = new List<Cell> { farZone.GetCell(17, 4) };
            Check(!Spit() && feedback.Popups.SequenceEqual(new[] { Text("目标超出射程！最多 8 格。", "That is out of range! (8 squares)") })
                && player.Energy.BaseValue == 1000 && stepOutput.Count == 0, "The stock out-of-range spit produced the wrong result.");

            Reset();
            tinkeringUsesNativeEmit = true;
            cell.Render.DisplayName = chinese ? "{{C|测试电池}}〔本轮〕" : "{{C|test cell}}";
            var source = new EnergyCell { ParentObject = cell, Charge = 20, MaxCharge = 40, ConsiderLive = true };
            cell.AddPart(source, DoRegistration: false);
            var generator = new ElectricalGeneration { ParentObject = player };
            generator.Charge = generator.GetMaxCharge();
            int charge = generator.Charge;
            generator.HandleEvent(new InventoryActionEvent { Actor = player, Item = cell, Command = "DrinkCharge" });
            string expected = Text("你从{{C|测试电池}}吸取了电能，却一点也没存住。",
                "You drink the juice from {{C|test cell}} but don't seem to retain any of it.");
            string popupExpected = chinese ? expected.Replace("{{C|测试电池}}", "{{C|测试电池}} {{y|（{{K|电量耗尽}}）}}中") : expected;
            Check(source.Charge == 0 && generator.Charge == charge && player.Energy.BaseValue < 1000
                && feedback.Popups.SequenceEqual(new[] { popupExpected }) && stepOutput.Count == 1 && stepOutput[0].Channel == "log"
                && stepOutput[0].Message == expected,
                "Full electrical storage changed its drain, time or the two original outputs: " + string.Join(", ", feedback.Popups)
                + " / " + string.Join(", ", stepOutput));
        }
        finally
        {
            tinkeringUsesNativeEmit = previousEmit;
            deployment = null;
            harmony.UnpatchAll(harmony.Id);
        }
        System.Console.WriteLine("Spitting and charge: original missing liquid, canceled selection, range, drain, popup and right-panel log.");
    }

    private static void VerifyTravelNotices(bool chinese, GameObject player, GameObject traveler)
    {
        var harmony = new Harmony("hallelujahjeff.qud.zh.travel.verify");
        void Prefix(Type type, string method, string adapter, params Type[] arguments)
        {
            var target = AccessTools.Method(type, method, arguments.Length == 0 ? null : arguments);
            Check(target != null, "Missing original travel boundary: " + method);
            harmony.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), adapter)) { priority = Priority.First });
        }
        void Reset(GameObject actor, bool visible = true)
        {
            stepOutput.Clear();
            feedback = new StatusFeedbackFixture { Actor = actor, Visible = visible, PopupLogs = true };
            deployment = new DeploymentProbe();
        }
        string Text(string zh, string en) => chinese ? zh : en;
        string[] Logs() => stepOutput.Where(row => row.Channel == "log")
            .Select(row => ColorUtility.StripFormatting(row.Message)).ToArray();
        var zone = player.CurrentZone;
        var east = zone.GetCell(6, 4);
        var north = zone.GetCell(4, 2);
        var game = The.Game;
        var previousZones = game.ZoneManager;
        var previousWalk = (The.Core.PlayerWalking, AutoAct._Action, AutoAct.ResumeSetting, AutoAct._ResumeAction);
        bool previousEmit = tinkeringUsesNativeEmit;
        try
        {
            Prefix(typeof(PickDirection), nameof(PickDirection.ShowPicker), nameof(DeployDirection), typeof(string));
            Prefix(typeof(GameObject), nameof(GameObject.InActiveZone), nameof(TongueHiddenCell));
            tinkeringUsesNativeEmit = true;
            game.ZoneManager = new ZoneManager();
            east.AddObject(traveler);
            string name = NativeParameterName(traveler);
            Reset(traveler);
            int oldEnergy = traveler.Energy.BaseValue;
            Check(traveler.TeleportTo(north) && traveler.CurrentCell == north && traveler.Energy.BaseValue == oldEnergy,
                "Default teleport changed its location or energy.");
            var travel = Logs();
            Check(travel.Length == 2 && (chinese
                ? travel.SequenceEqual(new[] { name + "在东边出现了。" + StatusMark, name + "在北边出现了。" + StatusMark })
                : travel[0].Contains("appears") && travel[0].Contains("east") && travel[1].Contains("appears") && travel[1].Contains("north")),
                "The original teleport exits changed language, positions or order: " + string.Join(", ", travel));

            Reset(traveler, visible: false);
            Check(traveler.TeleportTo(east) && traveler.CurrentCell == east && stepOutput.Count == 0,
                "Hidden teleport emitted or changed its position.");
            Reset(traveler);
            Check(traveler.TeleportTo(north, leaveVerb: "fade away", arriveVerb: "arrive"), "Configured teleport failed.");
            travel = Logs();
            Check(travel.Length == 2 && (chinese
                ? travel.SequenceEqual(new[] { name + "在东边消失了。" + StatusMark, name + "在北边抵达了。" + StatusMark })
                : travel[0].Contains("fade aways") && travel[1].Contains("arrives")),
                "The configured movement or original log order changed: " + string.Join(", ", travel));
            north.RemoveObject(traveler);

            Reset(player);
            player.Energy.BaseValue = 1000;
            var wave = new WaveformWorm { ParentObject = player };
            bool Dash() => wave.FireEvent(Event.New("CommandWaveformWorm"));
            var origin = player.CurrentCell;
            Check(!Dash() && player.CurrentCell == origin && player.Energy.BaseValue == 1000 && stepOutput.Count == 0
                && deployment.DirectionHeading == Text("波形突进" + StatusMark, "Waveform Dash"),
                "Original waveform cancellation, cost or heading changed: " + deployment.DirectionHeading);
            deployment.Direction = "E";
            Check(Dash() && player.CurrentCell.X > origin.X && player.Energy.BaseValue < 1000
                && Logs().SequenceEqual(new[] { Text("你冲过了时空隧道。" + StatusMark, "You dash through a tunnel in spacetime.") }),
                "The original waveform action, position or narration changed: " + string.Join(", ", Logs()));
        }
        finally
        {
            game.ZoneManager = previousZones;
            (The.Core.PlayerWalking, AutoAct._Action, AutoAct.ResumeSetting, AutoAct._ResumeAction) = previousWalk;
            tinkeringUsesNativeEmit = previousEmit;
            deployment = null;
            harmony.UnpatchAll(harmony.Id);
        }
        System.Console.WriteLine("Targeted movement: default, configured and hidden teleport, waveform heading, cancellation and original movement.");
    }

    private static (GameObject Actor, GameObject Target, List<Tuple<Cell, char>> Line, int Steps, int Moves, int Falls, GameObject Web) webTongue;

    private static bool TongueCanSee(GameObject __instance, GameObject Object, ref bool __result)
    {
        if (__instance != webTongue.Actor || Object != webTongue.Target)
            return true;
        __result = true;
        return false;
    }

    private static bool TongueLine(ref List<Tuple<Cell, char>> __result)
    {
        __result = webTongue.Line.ToList();
        return false;
    }

    private static bool TongueMove(GameObject __instance, string Direction, bool Forced, bool IgnoreGravity,
        bool AllowDashing, bool DoConfirmations, GameObject Dragging, ref bool __result)
    {
        Check(__instance == webTongue.Target && Forced && IgnoreGravity && AllowDashing && DoConfirmations && Dragging == webTongue.Actor,
            "The stock tongue changed who moves or its forced movement options.");
        __result = webTongue.Moves++ < webTongue.Steps;
        if (__result)
            __instance.Physics._CurrentCell = __instance.CurrentCell.GetCellFromDirection(Direction);
        return false;
    }

    private static bool TongueGravitate(GameObject __instance)
    {
        Check(__instance == webTongue.Target, "The stock tongue did not apply gravity to the original target.");
        webTongue.Falls++;
        return false;
    }

    private static bool TongueHiddenCell(ref bool __result)
    {
        __result = false;
        return false;
    }

    private static bool WebTongueFactory(string Blueprint, ref GameObject __result)
    {
        if (Blueprint != "Web" || webTongue.Web == null)
            return true;
        __result = webTongue.Web;
        return false;
    }

    private static void VerifyWebAndTongue(bool chinese, GameObject player, GameObject witness, GameObject prey)
    {
        var harmony = new Harmony("hallelujahjeff.qud.zh.webtongue.verify");
        void Prefix(Type type, string name, string adapter, params Type[] parameters)
        {
            var method = AccessTools.Method(type, name, parameters.Length == 0 ? null : parameters);
            Check(method != null, "Missing tongue or web fixture boundary " + name);
            harmony.Patch(method, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), adapter)) { priority = Priority.First });
        }
        void Reset(GameObject actor, GameObject other = null, bool visible = true)
        {
            stepOutput.Clear();
            feedback = new StatusFeedbackFixture { Actor = actor, OtherVisible = other, Visible = visible, PopupLogs = true };
        }
        string Text(string zh, string en) => chinese ? zh : en;
        string PlainLog() => stepOutput.Count == 1 && stepOutput[0].Channel == "log"
            ? ColorUtility.StripFormatting(stepOutput[0].Message) : "";
        var zone = player.CurrentZone;
        var origin = zone.GetCell(4, 4);
        var far = zone.GetCell(8, 4);
        var game = The.Game;
        var previousLookup = (game.lastFindId, game.lastFind);
        const int range = 6;
        try
        {
            Prefix(typeof(Popup), nameof(Popup.ShowFail), nameof(ContainmentPopupFail));
            Prefix(typeof(GameObject), nameof(GameObject.HasLOSTo), nameof(TongueCanSee), typeof(GameObject), typeof(bool),
                typeof(bool), typeof(bool), typeof(bool), typeof(Predicate<Cell>));
            Prefix(typeof(GameObject), nameof(GameObject.GetLineTo), nameof(TongueLine), typeof(GameObject), typeof(bool), typeof(bool));
            Prefix(typeof(GameObject), nameof(GameObject.Move), nameof(TongueMove), typeof(string), typeof(bool), typeof(bool),
                typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(GameObject), typeof(GameObject), typeof(bool),
                typeof(int?), typeof(string), typeof(int?), typeof(bool), typeof(bool), typeof(GameObject), typeof(GameObject), typeof(int));
            Prefix(typeof(GameObject), nameof(GameObject.Gravitate), nameof(TongueGravitate));
            Prefix(typeof(GameObject), nameof(GameObject.Create), nameof(WebTongueFactory), typeof(string));
            Prefix(typeof(Cell), nameof(Cell.IsVisible), nameof(TongueHiddenCell));
            Prefix(typeof(ScreenBuffer), nameof(ScreenBuffer.GetScrapBuffer1), nameof(DeployBuffer));
            Prefix(typeof(ScreenBuffer), nameof(ScreenBuffer.RenderBase), nameof(SkipConsumedUi));

            Reset(player);
            var glotrot = new Glotrot { Object = player };
            player.Effects.Add(glotrot);
            var tongue = new StickyTongue { ParentObject = player };
            int energy = player.Energy.BaseValue;
            Check(tongue.HandleEvent(new CommandEvent { Command = "CommandStickyTongue" }) && tongue.TongueCharging == 0
                && player.Energy.BaseValue == energy && feedback.Popups.SequenceEqual(new[] { Text("你没有舌头！", "You don't have a tongue!") }),
                "The no-tongue popup or original activation refusal changed: " + string.Join(", ", feedback.Popups));
            player.Effects.Remove(glotrot);

            Reset(player);
            Check(StickyTongue.HarpoonNearest(player, range) == 0
                && feedback.Popups.SequenceEqual(new[] { Text("范围内没有生物。", "There are no creatures in range.") }),
                "The stock out-of-range popup changed: " + string.Join(", ", feedback.Popups));

            foreach (var (actor, target, scenario, visible) in new[] {
                (player, prey, "failed", true), (player, prey, "near", true),
                (witness, player, "near", true), (witness, prey, "partial", true), (witness, prey, "partial", false),
            })
            {
                Reset(actor, target, visible);
                actor.Physics._CurrentCell = origin;
                target.Physics._CurrentCell = far;
                far.Objects.Add(target);
                target.Flags |= 2;
                var cells = scenario == "failed" ? new[] { origin, far } : Enumerable.Range(4, 5).Select(x => zone.GetCell(x, 4)).ToArray();
                webTongue = (actor, target, cells.Select(cell => Tuple.Create(cell, '-')).ToList(), scenario == "partial" ? 1 : 3, 0, 0, null);
                Check(StickyTongue.HarpoonNearest(actor, range) == 1 && webTongue.Falls == 1
                    && webTongue.Moves == (scenario == "failed" ? 0 : scenario == "partial" ? 2 : 3)
                    && target.CurrentCell.X == (scenario == "failed" ? 8 : scenario == "partial" ? 7 : 5),
                    "Stock tongue branch changed its target, step count, destination or gravity.");
                string actorName = actor == player ? "你" : NativeParameterName(actor);
                string targetName = target == player ? "你" : NativeParameterName(target);
                string localized = scenario == "failed" ? $"{actorName}想把{targetName}拉到身边，却没能拉动！"
                    : scenario == "near" ? $"{actorName}把{targetName}拉到了身边！" : $"{actorName}把{targetName}往自己身边拉！";
                if (visible)
                {
                    string text = PlainLog();
                    Check(chinese ? text == localized + StatusMark : text.Contains(scenario == "failed" ? "but cannot" : scenario == "near" ? " to " : " toward "),
                        "Wrong original tongue narration: " + text);
                }
                else
                    Check(stepOutput.Count == 0, "Hidden tongue movement emitted a log.");
                far.Objects.Remove(target);
            }

            Reset(player);
            player.Physics._CurrentCell = origin;
            var web = new GameObject { Render = new Render { DisplayName = "{{Y|web}}", Visible = true }, GenderName = "neuter" };
            GC.SuppressFinalize(web);
            web.SetBlueprint(new GameObjectBlueprint { Name = "Web", Tags = new Dictionary<string, string>() });
            web.Physics = new Physics { ParentObject = web, IsReal = true };
            web.ID = "status-fixture-web";
            (game.lastFindId, game.lastFind) = (web.ID, web);
            var sticky = new Sticky { ParentObject = web };
            web.AddPart(sticky, DoRegistration: false);
            webTongue.Web = web;
            player.Abilities = new ActivatedAbilities { ParentObject = player };
            player.AddPart(player.Abilities, DoRegistration: false);
            var spin = new SpiderWebs { ParentObject = player, SpinTimer = 2 };
            spin.ActivatedAbilityID = player.AddActivatedAbility("Spin Webs", "CommandSpinSimpleWeb", "Physical Mutations",
                ActiveToggle: true, Silent: true);
            spin.ToggleMyActivatedAbility(spin.ActivatedAbilityID);
            stepOutput.Clear();
            var left = new LeftCellEvent { Object = player, Cell = origin };
            bool spun = spin.HandleEvent(left);
            Check(spun && spin.SpinTimer == 1 && web.CurrentCell == origin
                && sticky.SaveTarget == 15 + spin.Level && PlainLog() == Text("你织出了蛛网。" + StatusMark, "You spin a web.")
                && stepOutput[0].Message.Contains("{{Y|"),
                $"Stock web placement or feedback changed: {spun}, {spin.SpinTimer}, {web.CurrentCell == origin}, {sticky.SaveTarget}; {string.Join(", ", stepOutput)}");

            Reset(player);
            web.Render.DisplayName = Text("{{Y|蛛网}}", "{{Y|web}}");
            sticky.HandleEvent(new ObjectEnteredCellEvent { Object = player, Cell = origin });
            var stuck = player.GetEffect<Stuck>();
            Check(stuck != null && stuck.SaveTarget == sticky.SaveTarget && stuck.Duration == sticky.Duration
                && PlainLog().Contains(Text("蛛网", "web")) && feedback.Particles.Count == 1
                && feedback.LogsAtParticle == 1, "The original web trap lost its source, save, duration or status feedback order.");
            origin.RemoveObject(web);
        }
        finally
        {
            (game.lastFindId, game.lastFind) = previousLookup;
            webTongue = default;
            harmony.UnpatchAll(harmony.Id);
        }
        System.Console.WriteLine("Web and tongue: stock activation refusal, pull outcomes, hidden source, colored web placement and trap feedback.");
    }

    private sealed class ContainmentMovementVeto : IPart
    {
        public override bool WantEvent(int id, int cascade)
            => id == CanChangeMovementModeEvent.ID || base.WantEvent(id, cascade);

        public override bool HandleEvent(CanChangeMovementModeEvent e)
            => e.To != "Engulfed" && base.HandleEvent(e);
    }

    private static void VerifyEnclosureRules(bool chinese, GameObject container)
    {
        var method = AccessTools.DeclaredMethod(typeof(Enclosing), nameof(Enclosing.HandleEvent), new[] { typeof(GetShortDescriptionEvent) });
        var patch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.EnclosureRuleDisplayPatch");
        Check(PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(AccessTools.Method(patch, "Rule"))) == 23,
            "Not all of the original enclosure rule writes were bound.");
        var enclosure = new Enclosing { ParentObject = container, Damage = "1d4", EffectDescriptionPostfix = "Adds 10 levels to mental mutations.", RequiresLiquid = "water" };
        void Read(params (string English, string Chinese)[] ordered)
        {
            var read = new GetShortDescriptionEvent { Object = container };
            read.Postfix.Append("existing text");
            Check(enclosure.HandleEvent(read), "The native enclosure description event changed its result.");
            string expected = "existing text" + string.Concat(ordered.Select(row => "\n{{rules|" +
                (chinese ? row.Chinese + StatusMark : row.English) + "}}"));
            Check(read.Postfix.ToString() == expected, "Wrong enclosure rule order or text: " + read.Postfix.ToString() + " / " + expected);
        }

        string liquid = chinese ? "{{b|淡水}}" : "water";
        var registry = AccessTools.Field(typeof(LiquidVolume), "_Liquids");
        var previous = registry.GetValue(null);
        var blueprint = Blank<LiquidBlueprint>();
        blueprint.DisplayName = liquid;
        try
        {
            registry.SetValue(null, new StringMap<XRL.Liquids.BaseLiquid> {
                ["water"] = new XRL.Liquids.BaseLiquid { ID = "water", Blueprint = blueprint },
            });
            foreach (var (check, failOnly, chance, verb, cn, probability, damage) in new[] {
                (true, true, 100, "Attempting to {0} and failing", "尝试{0}失败时", "inflicts", "会"),
                (true, false, 100, "Attempting to {0}", "尝试{0}时", "inflicts", "会"),
                (false, false, 100, "{1}", "{0}时", "inflicts", "会"),
                (true, true, 35, "Attempting to {0} and failing", "尝试{0}失败时", "may inflict", "可能"),
                (true, false, 35, "Attempting to {0}", "尝试{0}时", "may inflict", "可能"),
                (false, false, 35, "{1}", "{0}时", "may inflict", "可能"),
            })
            {
                enclosure.EnterSaveTarget = enclosure.ExitSaveTarget = check ? 15 : 0;
                enclosure.EnterSaveStat = failOnly ? "Agility" : null;
                enclosure.ExitSaveStat = failOnly ? "Strength" : null;
                enclosure.EnterDamageFailOnly = enclosure.ExitDamageFailOnly = failOnly;
                enclosure.EnterDamageChance = enclosure.ExitDamageChance = enclosure.DamageChance = chance;
                enclosure.AVBonus = failOnly ? -4 : 4;
                enclosure.DVPenalty = failOnly ? -2 : 2;
                string armor = failOnly ? "-4" : "+4", dodge = failOnly ? "+2" : "-2";
                (string, string) Strike(string action, string gerund, string zh) =>
                    (string.Format(verb, action, gerund) + " " + probability + " damage.", string.Format(cn, zh) + damage + "受到伤害。");
                var rows = new List<(string, string)>();
                if (check)
                    rows.Add(failOnly ? ("Entering may not succeed, and is a task dependent on Agility.", "能否进入取决于敏捷。")
                        : ("Entering may not succeed.", "进入不一定成功。"));
                rows.Add(Strike("enter", "Entering", "进入"));
                rows.Add((armor + " AV to occupant.", "身处其中时，护甲值 " + armor + "。"));
                rows.Add((dodge + " DV to occupant.", "身处其中时，闪避值 " + dodge + "。"));
                rows.Add(chance == 100 ? ("Inflicts periodic damage to occupant.", "身处其中时会定期受到伤害。")
                    : ("May inflict periodic damage to occupant.", "身处其中时可能定期受到伤害。"));
                rows.Add(("Must spend a turn exiting before moving.", "移动前必须花费一个回合离开。"));
                if (check)
                    rows.Add(failOnly ? ("Exiting may not succeed, and is a task dependent on Strength.", "能否离开取决于力量。")
                        : ("Exiting may not succeed.", "离开不一定成功。"));
                rows.Add(Strike("exit", "Exiting", "离开"));
                rows.Add(("Must be completely filled with water to be fully functional.", "必须装满" + liquid + "才能正常发挥作用。"));
                rows.Add(("Adds 10 levels to mental mutations.", "心灵变异等级提高 10 级。"));
                Read(rows.ToArray());
            }
            enclosure.ShowGeneralInfoInShortDescription = false;
            Read(("Adds 10 levels to mental mutations.", "心灵变异等级提高 10 级。"));
            enclosure.EffectDescriptionPostfix = null;
            Read();
            var authored = new GetShortDescriptionEvent { Object = container };
            enclosure.EffectDescriptionPostfix = "Custom enclosure description";
            enclosure.HandleEvent(authored);
            Check(authored.Postfix.ToString() == "\n{{rules|Custom enclosure description}}", "The native custom description was replaced.");
        }
        finally
        {
            registry.SetValue(null, previous);
        }
        System.Console.WriteLine($"Enclosure inspection: {(chinese ? "zh" : "en")} 23 rules, ordered branches, original signed values, liquid and custom fallback passed.");
    }

    private static void VerifyContainmentActions(bool chinese, GameObject player, GameObject visitor, GameObject container)
    {
        string place = chinese ? "舱室" : "chamber";
        string npc = chinese ? "旅伴" : "Companion";
        container.Render.DisplayName = "{{Y|" + place + "}}";
        visitor.Physics._CurrentCell = container.Physics._CurrentCell = player.CurrentCell;
        var enclosing = new Enclosing { ParentObject = container, EnterSaveTarget = 15, ExitSaveTarget = 15 };
        var engulfing = new Engulfing { ParentObject = container, EnterSaveTarget = 15, SizeInsensitive = false };
        container.AddPart(enclosing, DoRegistration: false);
        container.AddPart(engulfing, DoRegistration: false);
        var enterEnclosure = AccessTools.DeclaredMethod(typeof(Enclosing), nameof(Enclosing.EnterEnclosure));
        var renderEnclosure = AccessTools.DeclaredMethod(typeof(ContainmentFeedbackPatch), "RenderEnclosure");
        Check(PatchProcessor.GetCurrentInstructions(enterEnclosure).Count(op => op.Calls(renderEnclosure)) == 6,
            "The six original entry messages must bind at their existing display sites.");
        string Text(string zh, string en, bool tagged = true) => chinese ? zh + (tagged ? StatusMark : "") : en;
        string Plain(string value) => ColorUtility.StripFormatting(value);
        void Reset(GameObject actor, bool visible = true)
        {
            feedback = new StatusFeedbackFixture { Actor = actor, OtherVisible = container, Visible = visible, PopupLogs = true };
            stepOutput.Clear();
            actor.Energy.BaseValue = 1000;
            container.Energy.BaseValue = 1000;
        }
        void Output(IEnumerable<string> output, string zh, string en, bool tagged = true)
            => Check(output.Select(Plain).SequenceEqual(new[] { Text(zh, en, tagged) }, StringComparer.OrdinalIgnoreCase),
                "Wrong containment output. Expected " + Text(zh, en, tagged) + ", got: " + string.Join(" / ", output));
        IEnumerable<string> Logs() => stepOutput.Where(row => row.Channel == "log").Select(row => row.Message);
        void Save(string stat, string reason, bool success = false)
        {
            feedback.Save = success;
            feedback.SaveInputs = (stat, 15, reason);
        }

        Reset(player);
        Check(!enclosing.ExitEnclosure(player), "Exit with no enclosure succeeded.");
        Output(feedback.Popups, "你现在没被关在里面。", "You are not enclosed.");
        Reset(player);
        var self = new Enclosing { ParentObject = player };
        var unrelated = new Enclosing { ParentObject = visitor };
        Check(!self.EnterEnclosure(player), "Entering oneself succeeded.");
        Output(feedback.Failures, "你无法进入自己的身体。", "You cannot enter yourself.");
        Reset(player);
        var entryCaption = new VisiblePartNameFixture { ParentObject = container, Display = "{{Y|带标舱室〔本轮〕}}" };
        if (chinese)
            container.AddPart(entryCaption, DoRegistration: false);
        player.IsGiganticCreature = true;
        Check(!enclosing.EnterEnclosure(player), "Entering a smaller enclosure succeeded.");
        Check(chinese ? feedback.Failures.SequenceEqual(new[] { "你的体型太大，进不了{{Y|带标舱室}}。" + StatusMark })
            : feedback.Failures.Select(Plain).SequenceEqual(new[] { "You are too large to enter chamber." }, StringComparer.OrdinalIgnoreCase),
            "Entering a smaller enclosure lost the visible target name or changed its English message.");
        if (chinese)
            container.RemovePart(entryCaption);
        player.IsGiganticCreature = false;
        Reset(player);
        container.SetIntProperty("Sealed", 1);
        Check(!enclosing.EnterEnclosure(player), "Entering a sealed enclosure succeeded.");
        Output(feedback.Failures, "舱室已经封住了。", "Chamber is sealed.");
        container.RemoveIntProperty("Sealed");

        foreach (var (actor, visible) in new[] { (player, true), (visitor, true), (visitor, false) })
        {
            bool isPlayer = actor == player;
            Reset(actor, visible);
            Save("Agility", "Enclosure Entry Access");
            bool entered = enclosing.EnterEnclosure(actor);
            Check(!entered && feedback.Saves == 1 && Math.Abs(actor.Energy.BaseValue) <= 100 && !actor.HasEffect<Enclosed>(),
                $"Entry save changed the result, energy cost or state: entered={entered}, saves={feedback.Saves}, energy={actor.Energy.BaseValue}.");
            if (isPlayer)
                Output(feedback.Popups, "你没能进入舱室。", "You fail to get yourself into chamber.");
            else if (visible)
                Output(Logs(), npc + "试着进入舱室，却没能进去。", "Companion tries to get themself into chamber, but fails.");
            else
                Check(!Logs().Any(), "A hidden failed entry emitted a log.");

            Reset(actor, visible);
            Save("Agility", "Enclosure Entry Access", true);
            Check(enclosing.EnterEnclosure(actor) && feedback.Saves == 1 && actor.HasEffect<Enclosed>(), "Successful entry lost its effect or save.");
            if (isPlayer)
                Output(feedback.Popups, "你进入了舱室。", "You enter chamber.", tagged: false);
            else if (visible)
                Output(Logs(), npc + "进入了舱室。", "Companion enters chamber.", tagged: false);
            else
                Check(!Logs().Any(), "A hidden entry emitted a log.");
            var current = actor.GetEffect<Enclosed>();
            string enclosedTag = Text("[{{B|被关在{{Y|舱室}}里}}]", "[{{B|enclosed in {{Y|chamber}}}}]");
            Check(actor.GetDisplayName().Contains(enclosedTag) && !actor.GetDisplayName(Reference: true).Contains(enclosedTag),
                "Enclosure tag color, name or reference gate changed: " + actor.GetDisplayName());
            if (isPlayer)
            {
                VerifyContainmentTagName(chinese, actor, container, engulfed: false);
                Reset(actor);
                Check(!enclosing.EnterEnclosure(actor), "Duplicate entry succeeded.");
                Output(feedback.Popups, "你已经在舱室里了。", "You are already in chamber.");
                Reset(actor);
                var wrongCaption = new VisiblePartNameFixture { ParentObject = visitor, Display = "{{C|另一座舱室〔本轮〕}}" };
                if (chinese)
                    visitor.AddPart(wrongCaption, DoRegistration: false);
                Check(!unrelated.ExitEnclosure(actor, enc: current), "Exited from an unrelated enclosure.");
                if (chinese)
                    Check(feedback.Popups.SequenceEqual(new[] { "你被关在别处，没被关在{{C|另一座舱室}}里。" + StatusMark }),
                        "The wrong-encounter popup missed the full visible name of the checked enclosure.");
                else
                    Output(feedback.Popups, "", "It is not Companion that you are enclosed by.");
                if (chinese)
                    visitor.RemovePart(wrongCaption);
                Reset(actor);
                Check(enclosing.EnclosureExitImpeded(actor, true, current), "A closed enclosure stopped blocking other movement.");
                Output(feedback.Popups, "你被关在舱室里，无法这么做。", "You cannot do that while enclosed by chamber.");
            }
            var exitCaption = new VisiblePartNameFixture { ParentObject = container, Display = "{{Y|防护舱〔本轮〕}}" };
            if (chinese)
                container.AddPart(exitCaption, DoRegistration: false);
            Reset(actor, visible);
            Save("Strength", "Enclosure Exit Restraint");
            Check(!enclosing.ExitEnclosure(actor) && feedback.Saves == 1 && Math.Abs(actor.Energy.BaseValue) <= 100 && actor.GetEffect<Enclosed>() == current,
                "Exit save changed the result, energy cost or state.");
            if (isPlayer)
                Output(feedback.Popups, "你没能从防护舱脱身！", "You fail to extricate yourself from chamber!");
            else if (visible)
                Output(Logs(), npc + "试着从防护舱脱身，却没能出来！", "Companion tries to extricate themself from chamber, but fails!");
            else
                Check(!Logs().Any(), "A hidden failed exit emitted a log.");
            Reset(actor, visible);
            Check(enclosing.ExitEnclosure(actor, Event.New("BeginMove").SetParameter("Teleporting", 1))
                && feedback.Saves == 0 && !actor.HasEffect<Enclosed>() && Math.Abs(actor.Energy.BaseValue) <= 100,
                "The original teleport bypass, exit or energy cost changed.");
            if (isPlayer)
                Output(feedback.Popups, "你从防护舱出来了。", "You extricate yourself from chamber.");
            else if (visible)
                Output(Logs(), npc + "从防护舱出来了。", "Companion extricates themself from chamber.");
            else
                Check(!Logs().Any(), "A hidden exit emitted a log.");
            if (chinese)
                container.RemovePart(exitCaption);
        }
        Console.WriteLine("Archived enclosure exits: original wrong enclosure, visible names, observer and player outcomes, and English.");

        GameObject observer = The.Game.Player._Body;
        try
        {
            The.Game.Player._Body = container;
            Reset(visitor);
            visitor.IsGiganticCreature = true;
            Check(!engulfing.Engulf(visitor), "Swallowing a much larger actor succeeded.");
            Output(feedback.Failures, "旅伴的体型太大，你吞不下。", "Companion is too large for you to engulf.");
            visitor.IsGiganticCreature = false;
            Reset(visitor);
            var veto = new ContainmentMovementVeto { ParentObject = visitor };
            visitor.AddPart(veto, DoRegistration: false);
            Check(!engulfing.Engulf(visitor), "The swallowed movement veto was bypassed.");
            Output(feedback.Failures, "旅伴目前的状态使你无法将其吞下。", "You cannot do that while companion is in their present situation.");
            visitor.RemovePart(veto);
            Reset(visitor);
            Save("Agility", "Engulfment", true);
            Check(!engulfing.Engulf(visitor) && feedback.Saves == 1, "The target's successful swallow save did not block engulfment.");
            Output(feedback.Failures, "你没能吞下旅伴。", "You fail to engulf Companion.");

            The.Game.Player._Body = player;
            foreach (var (actor, visible) in new[] { (player, true), (visitor, true), (visitor, false) })
            {
                bool isPlayer = actor == player;
                Reset(actor, visible);
                Save("Agility", "Engulfment", true);
                Check(!engulfing.Engulf(actor) && feedback.Saves == 1 && !actor.HasEffect<Engulfed>() && Math.Abs(container.Energy.BaseValue) <= 100,
                    "The swallow save, action cost or original state changed.");
                if (visible)
                    Output(Logs(), "舱室试图吞掉" + (isPlayer ? "你" : npc) + "，但没能得逞。",
                        "Chamber tries to engulf " + (isPlayer ? "you" : "Companion") + ", but fails.");
                else
                    Check(!Logs().Any(), "A hidden engulfing attempt emitted a log.");
            }
            foreach (var (actor, visible) in new[] { (player, true), (visitor, true), (visitor, false) })
            {
                bool isPlayer = actor == player;
                Reset(actor, visible);
                Save("Agility", "Engulfment");
                Check(engulfing.Engulf(actor) && feedback.Saves == 1 && actor.HasEffect<Engulfed>() && engulfing.Engulfed == actor,
                    "A failed save stopped applying the original swallowed effect.");
                if (visible)
                    Output(Logs(), (isPlayer ? "你" : npc) + "被舱室吞了进去。",
                        (isPlayer ? "You are" : "Companion is") + " engulfed by chamber.", tagged: false);
                else
                    Check(!Logs().Any(), "A hidden engulfment emitted a log.");
                string engulfedTag = Text("[{{B|被{{Y|舱室}}吞没}}]", "[{{B|engulfed by {{Y|chamber}}}}]");
                Check(actor.GetDisplayName().Contains(engulfedTag) && !actor.GetDisplayName(Reference: true).Contains(engulfedTag),
                    "Swallowed tag color, name or reference gate changed: " + actor.GetDisplayName());
                if (isPlayer)
                    VerifyContainmentTagName(chinese, actor, container, engulfed: true);
                actor.RemoveEffect(actor.GetEffect<Engulfed>());
            }
        }
        finally
        {
            The.Game.Player._Body = observer;
        }
        System.Console.WriteLine("Containment actions: stock entry, exit, and engulfment exercised player and observer output, saves, energy, visibility and tags.");
    }

    private static (GameObject Source, bool Single, bool Stripped, bool BaseOnly) tagNameArguments;

    private static bool ArchivedTagName(GameObject __instance, bool Single, bool Stripped, bool Short, bool BaseOnly,
        bool SecondPerson, bool WithIndefiniteArticle, ref string __result)
    {
        if (__instance != tagNameArguments.Source)
            return true;
        __result = Short && SecondPerson && !WithIndefiniteArticle
            && (Single, Stripped, BaseOnly) == (tagNameArguments.Single, tagNameArguments.Stripped, tagNameArguments.BaseOnly)
            ? "{{Y|短名}}〔本轮〕" : "an {{Y|object with a long name}}";
        return false;
    }

    private static void WithArchivedTagName(GameObject source, bool single, bool stripped, bool baseOnly, Action verify)
    {
        var fixture = new Harmony("qud.zh.probe.archivedTagName");
        var name = AccessTools.GetDeclaredMethods(typeof(GameObject)).Single(method => method.Name == nameof(GameObject.GetDisplayName)
            && method.GetParameters().Length == 26);
        try
        {
            tagNameArguments = (source, single, stripped, baseOnly);
            fixture.Patch(name, prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(ArchivedTagName))));
            verify();
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            tagNameArguments = default;
        }
    }

    private static void VerifyContainmentTagName(bool chinese, GameObject actor, GameObject container, bool engulfed)
    {
        WithArchivedTagName(container, single: !engulfed, stripped: false, baseOnly: engulfed, verify: () =>
        {
            string expected = chinese
                ? (engulfed ? "[{{B|被{{Y|短名}}吞没}}]" : "[{{B|被关在{{Y|短名}}里}}]") + StatusMark
                : "[{{B|" + (engulfed ? "engulfed by " : "enclosed in ") + "an {{Y|object with a long name}}}}]";
            string display = actor.GetDisplayName();
            Check(display.Contains(expected) && !display.Contains("〔本轮〕") && !actor.GetDisplayName(Reference: true).Contains(expected),
                "The containment tag did not use the language-specific original display-name arguments: " + display);
        });
        Console.WriteLine(engulfed
            ? "Archived engulfed tag: exact short base name, color, nested marker, reference gate and English name."
            : "Archived enclosed tag: exact short single name, color, nested marker, reference gate and English name.");
    }

    private static void VerifyLatchActions(bool chinese, GameObject player, GameObject visitor)
    {
        foreach (var (victim, owner) in new[] { (player, visitor), (visitor, player) })
        {
            string part = chinese ? "尖刺" : "spike";
            var weapon = new GameObject { Render = new Render { DisplayName = "{{W|" + part + "}}", Visible = true }, GenderName = "neuter" };
            GC.SuppressFinalize(weapon);
            weapon.SetBlueprint(new GameObjectBlueprint { Name = part, Tags = new Dictionary<string, string>() });
            weapon.Physics = new Physics { ParentObject = weapon, _Equipped = owner, _CurrentCell = owner.CurrentCell };
            var latch = new LatchedOnto(weapon, 15);
            Check(victim.ApplyEffect(latch), "The stock latch did not apply.");
            victim.Energy.BaseValue = 1000;
            feedback = new StatusFeedbackFixture { Actor = victim, Visible = true,
                SaveInputs = ("Strength", 15, "LatchOn Continue Grab Restraint Escape") };
            stepOutput.Clear();
            string actor = victim == player ? chinese ? "你" : "You" : chinese ? "旅伴" : "Companion";
            string restraint = owner == player ? chinese ? "你的尖刺" : "your spike" : chinese ? "旅伴的尖刺" : "Companion's spike";
            void Log(string expected)
            {
                Check(stepOutput.Count == 1 && stepOutput[0].Channel == "log"
                    && ColorUtility.StripFormatting(stepOutput[0].Message).Equals(expected, StringComparison.OrdinalIgnoreCase)
                    && stepOutput[0].Message.Contains(chinese ? "{{W|尖刺}}" : "{{W|spike}}"),
                    "The latch route lost its owner, color or message: " + string.Join(", ", stepOutput));
            }
            bool moved = latch.FireEvent(Event.New("BeginMove").SetParameter("DestinationCell", player.CurrentCell));
            Check(!moved && victim.HasEffect<LatchedOnto>() && victim.Energy.BaseValue < 1000,
                $"The original latch movement gate or energy changed: moved={moved}, energy={victim.Energy.BaseValue}, duration={latch.Duration}."
                + " / " + string.Join(", ", stepOutput));
            Log(chinese ? actor + "被" + restraint + "牢牢制住了！" : actor + (victim == player ? " are" : " is") + " held in place by " + restraint + "!");
            stepOutput.Clear();
            latch.HandleEvent(new BeginTakeActionEvent { Object = victim });
            Check(feedback.Saves == 1 && victim.HasEffect<LatchedOnto>() && stepOutput.Count == 0, "A failed latch save no longer kept the original effect.");
            feedback.Save = true;
            latch.HandleEvent(new BeginTakeActionEvent { Object = victim });
            Check(feedback.Saves == 2 && !victim.HasEffect<LatchedOnto>() && feedback.Particles.Count == 1
                && feedback.Particles[0].Text == (chinese ? "*挣脱*" + StatusMark : "*broke free*")
                && feedback.LogsAtParticle == 0, "The release changed the latch effect, floating text or log order.");
            Log(chinese ? actor + "挣脱了" + restraint + "！" : actor + (victim == player ? " break" : " breaks") + " free from " + restraint + "!");
            stepOutput.Clear();
            feedback.Particles.Clear();
            var teleported = new LatchedOnto(weapon, 15);
            Check(victim.ApplyEffect(teleported) && teleported.FireEvent(Event.New("BeginMove")
                .SetParameter("DestinationCell", player.CurrentCell).SetParameter("Teleporting", 1))
                && teleported.Duration == 0 && feedback.Saves == 2 && stepOutput.Count == 0
                && feedback.Particles.Count == 1 && feedback.Particles[0].Text == (chinese ? "*挣脱*" + StatusMark : "*broke free*"),
                "Teleporting changed the latch release float, log or original conditions.");
            victim.RemoveEffect(teleported);

            // Keep the original equipped reference until the stock holder lookup notices the destroyed weapon.
            weapon.Flags |= 4;
            foreach (bool escaping in new[] { false, true })
            {
                var lost = new LatchedOnto(weapon, 15);
                Check(victim.ApplyEffect(lost), "The original disappearing-weapon latch did not apply.");
                feedback.Save = true;
                stepOutput.Clear();
                victim.Energy.BaseValue = 1000;
                if (escaping)
                    lost.HandleEvent(new BeginTakeActionEvent { Object = victim });
                else
                    Check(!lost.FireEvent(Event.New("BeginMove").SetParameter("DestinationCell", player.CurrentCell))
                        && victim.Energy.BaseValue < 1000, "A vanished weapon bypassed the stock movement gate or cost.");
                string fallback = escaping
                    ? chinese ? actor + "挣脱了钳制！" : actor + (victim == player ? " break" : " breaks") + " free from being latched onto!"
                    : chinese ? actor + "仍受钳制，动弹不得！" + StatusMark : actor + (victim == player ? " are" : " is") + " held in place by being latched onto!";
                Check(lost.LatchedOnWeapon == null && victim.HasEffect<LatchedOnto>() == !escaping
                    && stepOutput.Count == 1 && stepOutput[0].Channel == "log"
                    && ColorUtility.StripFormatting(stepOutput[0].Message).Equals(fallback, StringComparison.OrdinalIgnoreCase),
                    "The original holder fallback did not reach the right latch output: " + string.Join(", ", stepOutput));
                if (!escaping)
                    victim.RemoveEffect(lost);
            }
        }
        System.Console.WriteLine("Latch actions: blocked movement, release and disappearing-weapon fallback verified for player and visible NPC.");
    }

    private static (EngulfingClones Part, GameObject Victim, bool Blocked, int Attempts, int Copies) refraction;

    private static bool RefractionTransit(GameObject __instance, Event E, ref bool __result)
    {
        if (E.ID != "InitiateRealityDistortionTransit")
            return true;
        Check(__instance == refraction.Victim && E.GetGameObjectParameter("Object") == __instance
            && E.GetParameter("Cell") is Cell && E.GetParameter("Mutation") == refraction.Part
            && E.GetIntParameter("RealityStabilizationPenetration") == refraction.Part.RealityStabilizationPenetration,
            "The original refraction transit arguments changed.");
        refraction.Attempts++;
        __result = !refraction.Blocked;
        return false;
    }

    private static bool RefractionClone(GameObject Original, string Prefix, Cell TargetCell, string Message, string ColorString,
        GameObject Actor, bool MakeExtras, string Description, ref bool __result)
    {
        var part = refraction.Part;
        Check(Original == refraction.Victim && Actor == part.ParentObject && TargetCell != null && Prefix == part.Prefix
            && Message == part.Message && ColorString == part.ColorString && MakeExtras && Description == part.Description,
            "The original refraction clone arguments changed.");
        refraction.Copies++;
        __result = true;
        return false;
    }

    private static void VerifyRefractionNotices(bool chinese, GameObject player, GameObject other)
    {
        var fixture = new Harmony("qud.zh.refraction-fixture");
        void Bind(MethodBase method, string hook) => fixture.Patch(method,
            prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), hook)));
        try
        {
            Bind(AccessTools.Method(typeof(GameObject), nameof(GameObject.FireEvent), new[] { typeof(Event) }), nameof(RefractionTransit));
            Bind(AccessTools.Method(typeof(EvilTwin), nameof(EvilTwin.CreateEvilTwin)), nameof(RefractionClone));
            foreach (var (actor, victim) in new[] { (player, other), (other, player) })
            foreach (var (count, blocked) in new[] { (1, false), (3, false), (2, true) })
            {
                var part = new EngulfingClones { ParentObject = actor, TurnsLeft = 0, Clones = count.ToString(),
                    Cooldown = "4", RealityStabilizationPenetration = 2 };
                refraction = (part, victim, blocked, 0, 0);
                stepOutput.Clear();
                feedback = new StatusFeedbackFixture { Actor = actor, OtherVisible = victim, Visible = true };
                Check(part.FireEvent(Event.New("EndTurnEngulfing").SetParameter("Object", victim))
                    && part.TurnsLeft == 4 && refraction.Attempts == count && refraction.Copies == (blocked ? 0 : count),
                    "Refraction changed its original number of attempts, veto or cooldown.");
                string pronoun = actor == player ? "你" : "旅伴", target = actor == player ? "旅伴" : "你";
                string localized = blocked ? pronoun + "尝试折射" + target + "，却未能穿透此处时空的常态晶格。"
                    : pronoun + "折射出了" + target + "的" + count + "个额外克隆体。";
                string actual = stepOutput.Count == 1 ? ColorUtility.StripFormatting(stepOutput[0].Message) : "";
                string clause = blocked ? "fails to push through the normality lattice" : "into " + Grammar.Cardinal(count)
                    + " additional " + (count == 1 ? "clone." : "clones.");
                Check(stepOutput.Count == 1 && stepOutput[0].Channel == "log"
                    && (chinese ? actual == localized : actual.Contains(clause, StringComparison.OrdinalIgnoreCase)),
                    "Refraction missed its original success or blocked display: " + string.Join(" / ", stepOutput));
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            refraction = default;
            stepOutput.Clear();
        }
        Console.WriteLine("Refraction: original single and multiple clone outcomes and both sides of the transit veto verified.");
    }

    private static (int Count, string Reason) temporaryRemoval;

    private static bool CaptureTemporaryRemoval(GameObject __instance, string Reason, bool Silent, ref bool __result)
    {
        if (__instance != feedback.Actor)
            return true;
        Check(Silent, "Temporary expiry changed the original quiet obliteration argument.");
        temporaryRemoval = (temporaryRemoval.Count + 1, Reason);
        __result = true;
        return false;
    }

    private static void VerifyTemporaryDisplays(bool chinese, GameObject replica)
    {
        var fixture = new Harmony("qud.zh.temporary-display-fixture");
        void Bind(MethodBase target, string prefix) => fixture.Patch(target,
            prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), prefix)));
        var expectation = AccessTools.Field(typeof(XRL.World.Capabilities.Messaging), "NextMessageTest");
        object saved = expectation.GetValue(null);
        var cell = replica.Physics._CurrentCell;
        bool priorNativeEmit = damageUsesNativeEmit;
        try
        {
            damageUsesNativeEmit = true;
            Bind(AccessTools.Method(typeof(GameObject), nameof(GameObject.Obliterate)), nameof(CaptureTemporaryRemoval));
            Bind(AccessTools.Method(typeof(GameObject), nameof(GameObject.ParticleBlip)), nameof(SkipConsumedUi));
            foreach (var (stabilized, silent, visible) in new[] { (false, false, true), (false, false, false), (false, true, true), (true, false, true) })
            {
                replica.Physics._CurrentCell = cell;
                feedback = new StatusFeedbackFixture { Actor = replica, Visible = visible };
                var lifetime = new XRL.World.Parts.Temporary { ParentObject = replica, TurnInto = "*fugue" };
                stepOutput.Clear();
                temporaryRemoval = default;
                expectation.SetValue(null, null);
                if (stabilized)
                {
                    var action = new RealityStabilizeEvent { Effect = new RealityStabilized { Strength = 100 } };
                    Check(!lifetime.HandleEvent(action) && action.CanDestroy && action.Relevant, "Reality stabilization no longer expires a fugue copy.");
                }
                else
                    lifetime.Expire(silent);
                string expectedCause = Strings._S("Temporary - Death Reason", "Faded from existence.");
                Check(temporaryRemoval == (1, expectedCause), "The expire path changed its original death reason.");
                bool message = visible && !silent;
                if (!message)
                    Check(stepOutput.Count == 0, "A hidden or silent temporary copy emitted a disappearance notice.");
                else
                {
                    string line = stepOutput.Count == 1 ? ColorUtility.StripFormatting(stepOutput[0].Message) : "";
                    Check(stepOutput.Count == 1 && stepOutput[0].Channel == "log"
                        && (chinese ? line.Contains("旅伴") && line.EndsWith("消失了。", StringComparison.Ordinal)
                            && (!stabilized || line.Contains("世界线"))
                            : line.Contains(stabilized ? "worldline through spacetime" : "disappears", StringComparison.OrdinalIgnoreCase)),
                        "A temporary copy missed its native disappearance message: " + string.Join(" / ", stepOutput));
                }
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            expectation.SetValue(null, saved);
            damageUsesNativeEmit = priorNativeEmit;
            temporaryRemoval = default;
            stepOutput.Clear();
        }
        Console.WriteLine("Temporary copies: original expiry and stabilization, hidden/silent behavior and oblivion reason verified.");
    }

    private static void VerifyEquipmentStates(bool chinese, GameObject player, GameObject other)
    {
        string Text(string zh, string en) => chinese ? zh + StatusMark : en;
        string Plain(string text) => ColorUtility.StripFormatting(text);
        void RustLog(string itemName, string zh, string en)
        {
            string line = stepOutput.Count == 1 ? Plain(stepOutput[0].Message) : "";
            Check(stepOutput.Count == 1 && stepOutput[0].Channel == "log"
                && line.Contains(itemName) && line.Contains(chinese ? zh : en)
                && (!chinese || !Regex.IsMatch(line, @"\b(it|his|either|your|the)\b", RegexOptions.IgnoreCase)),
                "The existing rust log did not resolve: " + string.Join(",", stepOutput));
        }

        GameObject Item(bool plural = false)
        {
            string name = plural ? chinese ? "铁护腕" : "iron bracers" : chinese ? "铁盾" : "iron shield";
            var item = new GameObject { Render = new Render { DisplayName = "{{Y|" + name + "}}", Visible = true },
                GenderName = plural ? "equipment-plural" : "neuter" };
            GC.SuppressFinalize(item);
            item.SetBlueprint(new GameObjectBlueprint { Name = name, Tags = new Dictionary<string, string>() });
            item.Physics = new Physics { ParentObject = item, _CurrentCell = player.CurrentCell };
            item.Statistics["Speed"] = new Statistic(new StatisticBlueprint { Name = "Speed", Minimum = -1000 }) { Owner = item, _Value = 100 };
            feedback = new StatusFeedbackFixture { Actor = item, Visible = true, PopupLogs = true };
            stepOutput.Clear();
            return item;
        }

        foreach (bool plural in new[] { false, true })
        {
            var item = Item(plural);
            Check(!item.ApplyEffect(new Rusted()) && feedback.Particles.Count == 0, "A nonmetal item rusted.");
            item.AddPart(new Metal { ParentObject = item }, DoRegistration: false);
            feedback.RejectEvent = "ApplyRusted";
            Check(!item.ApplyEffect(new Rusted()) && feedback.Particles.Count == 0, "The rust veto was bypassed.");
            feedback.RejectEvent = null;
            var effect = new Rusted();
            string baseName = item.DisplayNameOnlyStripped;
            if (plural)
            {
                item.Physics.InInventory = player;
                feedback.Actor = player;
            }
            Check(item.ApplyEffect(effect) && item.Stat("Speed") == 30 && feedback.LogsAtParticle == 0,
                "Rust no longer applies its original stat shift before the item can be used again.");
            Check(feedback.Particles.SequenceEqual(new[] { (Text("*" + baseName + "锈蚀*", "*" + baseName + " rusted*"), 'r') }),
                "The first rust particle changed its name or color: " + string.Join(",", feedback.Particles));
            RustLog(baseName, "锈", plural ? " rust." : " rusts.");
            string tag = Text("[{{r|锈蚀}}]", "[{{r|rusted}}]");
            Check(item.GetDisplayName().Contains(tag) && item.GetDisplayName(Reference: true).Contains(tag)
                && effect.DisplayName == "{{r|rusted}}", "Rust changed its tag reference gate or stored effect: " + item.GetDisplayName());

            foreach (bool automatic in new[] { false, true })
            foreach (bool isPlayer in new[] { false, true })
            {
                feedback.Popups.Clear();
                var attempt = Event.New("BeginBeingEquipped").SetParameter("Equipper", isPlayer ? player : other)
                    .SetParameter("AutoEquipTry", automatic ? 1 : 0);
                string english = "You can't equip " + item.t() + ", " + item.itis + " badly rusted!";
                string expected = Text(baseName + "锈蚀严重，无法装备！", english);
                Check(!effect.FireEvent(attempt), "Rust no longer rejects the original equip event.");
                string failure = attempt.GetStringParameter("FailureMessage");
                Check((automatic ? (chinese ? ColorUtility.StripFormatting(failure) : failure) == expected : string.IsNullOrEmpty(failure))
                    && feedback.Popups.Select(text => chinese ? ColorUtility.StripFormatting(text) : text)
                        .SequenceEqual(isPlayer && !automatic ? new[] { expected } : Array.Empty<string>()),
                    "The rust equip refusal changed its channels or name: " + failure + " / " + string.Join(",", feedback.Popups));
                if (chinese && (automatic || isPlayer))
                    Check((automatic ? failure : feedback.Popups[0]).Contains("{{Y|" + baseName + "}}"),
                        "The rust equip refusal lost the item's color.");
            }

            if (plural)
            {
                Check(item.RemoveEffect(effect) && item.Stat("Speed") == 100 && !item.GetDisplayName().Contains(tag),
                    "Repair left the rust tag or speed penalty behind.");
                continue;
            }
            feedback.Particles.Clear();
            stepOutput.Clear();
            string dustName = item.DisplayNameOnlyStripped;
            Check(item.ApplyEffect(new Rusted()) && feedback.RustDeath.Item == item
                && feedback.RustDeath.Reason == "You were reduced to dust."
                && feedback.RustDeath.ThirdPerson.EndsWith(" @@reduced to dust.", StringComparison.Ordinal),
                "Rust no longer calls the stock death path with its original reasons: " + feedback.RustDeath);
            Check(feedback.Particles.SequenceEqual(new[] { (Text("*" + dustName + "锈成尘土*", "*" + dustName + " reduced to dust*"), 'r') })
                && feedback.LogsAtParticle == 0 && feedback.RustDeath.LogCount == 1,
                "The second rust particle changed its name, color or order: " + string.Join(",", feedback.Particles));
            RustLog(baseName, "尘土", " reduced to dust!");
            Check(chinese ? Plain(feedback.RustDeath.Display) == baseName + "锈成了尘土。" + StatusMark
                : feedback.RustDeath.Display == null, "The stock special death display did not resolve: " + feedback.RustDeath);
        }

        var hidden = Item();
        hidden.AddPart(new Metal { ParentObject = hidden }, DoRegistration: false);
        hidden.SetIntProperty("Creature", 1);
        feedback.Visible = false;
        Check(hidden.ApplyEffect(new Rusted()) && !hidden.ApplyEffect(new Rusted()) && feedback.Particles.Count == 0
            && feedback.RustDeath.Item == null, "A hidden creature showed a rust particle or died from repeat rust.");

        foreach (bool held in new[] { false, true })
        {
            var brokenItem = Item();
            brokenItem.SetIntProperty("Breakable", 1);
            if (held)
            {
                brokenItem.Physics.InInventory = player;
                feedback.Actor = player;
            }
            var broken = new Broken();
            Check(brokenItem.ApplyEffect(broken) && !brokenItem.ApplyEffect(new Broken()), "The stock breakage gate changed.");
            string brokenTag = chinese ? "[{{r|损坏}}]" : "[{{r|broken}}]";
            Check(broken.DisplayName == (chinese ? "{{r|损坏}}" : "{{r|broken}}")
                && brokenItem.GetDisplayName().Contains(brokenTag) && !brokenItem.GetDisplayName(Reference: true).Contains(brokenTag),
                "The Workshop's stock breakage labels were not used: " + broken.DisplayName + " / " + brokenItem.GetDisplayName());
            char color = held ? ColorCoding.ConsequentialColorChar(null, player) : 'R';
            Check(feedback.Particles.SequenceEqual(new[] { (Text("*铁盾已损坏*", "*iron shield broken*"), color) }),
                "The stock breakage particle did not resolve: " + string.Join(",", feedback.Particles));
            var brokenAttempt = Event.New("BeginBeingEquipped").SetParameter("Equipper", player).SetParameter("AutoEquipTry", 1);
            Check(!broken.FireEvent(brokenAttempt), "A broken item was allowed to equip.");
            string brokenFailure = brokenAttempt.GetStringParameter("FailureMessage");
            Check(chinese ? Plain(brokenFailure) == "铁盾已损坏，无法装备！" + StatusMark
                : brokenFailure == "You can't equip " + brokenItem.t() + ", " + brokenItem.itis + " broken!",
                "The stock breakage refusal is incomplete: " + brokenFailure);
        }
        System.Console.WriteLine("Equipment states: rust/speed, color and visibility, singular/plural equip refusal, repair, death projection and stock breakage checked.");
    }

    private static bool FeedbackIsVisible(GameObject __instance, ref bool __result)
    {
        if (feedback?.Actor != __instance && feedback?.OtherVisible != __instance)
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
        Check((Stat, Difficulty, Vs) == feedback.SaveInputs,
            $"The original status save inputs changed: expected {feedback.SaveInputs}, got {(Stat, Difficulty, Vs)}.");
        feedback.Saves++;
        __result = feedback.Save;
        return false;
    }

    private static IActivePart poweredFixture;
    private static IActivePart[] chargeSapFixtureParts;
    private static ActivePartStatus poweredStatus;
    private static PowerSwitch switchFixture;
    private static RemotePowerSwitch remoteFixture;
    private static bool switchSucceeds;
    private static string switchEvent;

    private static bool PoweredFixtureStatus(IActivePart __instance, ref ActivePartStatus __result)
    {
        if (__instance != poweredFixture && chargeSapFixtureParts?.Contains(__instance) != true)
            return true;
        __result = poweredStatus;
        return false;
    }

    private static string[] powerSupplyChoices;

    private static bool CapturePowerSupply(string Title, IReadOnlyList<string> Options, IReadOnlyList<char> Hotkeys, ref int __result)
    {
        feedback.Popups.Add(Title);
        powerSupplyChoices = Options.ToArray();
        Check(Hotkeys.SequenceEqual(new[] { '-', 'a' }), "The battery supply menu changed option hotkeys or order.");
        __result = 0;
        return false;
    }

    private sealed class InoperativeEquipmentNameFixture : IPart
    {
        public override bool WantEvent(int id, int cascade)
            => id == GetDisplayNameEvent.ID || base.WantEvent(id, cascade);

        public override bool HandleEvent(GetDisplayNameEvent e)
        {
            if (e.Visible && e.WithoutTitles && !e.Reference)
                e.ReplacePrimaryBase("{{Y|定制动力靴〔本轮〕}}");
            return base.HandleEvent(e);
        }
    }

    private static void VerifyEquipmentPower(bool chinese, GameObject player, GameObject device, GameObject cell)
    {
        string Plain(string text) => ColorUtility.StripFormatting(text);
        string Text(string zh, string en) => chinese ? zh + StatusMark : Plain(en);
        void Output(string actual, string expected, string color = null)
            => Check(Plain(actual) == expected && (color == null || actual.Contains("{{" + color + "|")),
                "Wrong equipment power text or color: " + expected + " / " + actual);
        void PopupText(string expected, string color = null) => Output(feedback.Popups.Single(), expected, color);
        var fixture = new Harmony("hallelujahjeff.qud.zh.equipment.power.fixture");
        void Prefix(MethodBase target, string hook)
            => fixture.Patch(target, prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), hook)) { priority = Priority.First });
        var game = The.Game;
        var zones = game.ZoneManager;
        var priorInventory = player.Inventory;
        var inventory = new Inventory { ParentObject = player };
        var slot = player.Body._Body;
        var priorEquipped = slot._Equipped;
        var liquidRegistry = AccessTools.Field(typeof(LiquidVolume), "_Liquids");
        object priorLiquids = liquidRegistry.GetValue(null);
        try
        {
            Prefix(AccessTools.DeclaredMethod(typeof(IActivePart), nameof(IActivePart.GetActivePartStatus)), nameof(PoweredFixtureStatus));
            Prefix(AccessTools.Method(typeof(Popup), nameof(Popup.ShowYesNo)), nameof(FireRollOfferFixture));
            Prefix(AccessTools.Method(typeof(Popup), nameof(Popup.PickOption)), nameof(CapturePowerSupply));
            var requirement = new RequiresPowerToEquip { ParentObject = device };
            poweredFixture = requirement;
            poweredStatus = ActivePartStatus.Unpowered;
            foreach (bool plural in new[] { false, true })
            {
                device.GenderName = plural ? "equipment-plural" : "neuter";
                device.Render.DisplayName = chinese ? "{{Y|动力靴}}〔本轮〕" : "{{Y|power boots}}";
                var inactiveName = new InoperativeEquipmentNameFixture { ParentObject = device };
                device.AddPart(inactiveName, DoRegistration: false);
                Check(device.GetVerb("do").Trim() == (plural ? "do" : "does"), "The equipment name fixture did not exercise both English numbers.");
                string en = device.The + device.DisplayNameOnly + device.GetVerb("do") + " not seem operational.";
                Check(!en.Contains("定制动力靴"), "The stock fallback unexpectedly requested the title-free display name.");
                foreach (bool auto in new[] { true, false })
                {
                    feedback = new StatusFeedbackFixture { Actor = player, Visible = true, PopupLogs = true };
                    var equip = Event.New("BeginBeingEquipped", "Equipper", player).SetParameter("AutoEquipTry", auto ? 1 : 0);
                    Check(!requirement.FireEvent(equip), "An unpowered item became equippable.");
                    string expect = Text("定制动力靴似乎无法运转。", en);
                    if (!auto)
                        PopupText(expect, "Y");
                    else
                    {
                        Output(equip.GetStringParameter("FailureMessage"), expect, "Y");
                        Check(feedback.Popups.Count == 0, "Automatic equipment failure gained a popup.");
                    }
                }
                device.RemovePart(inactiveName);
            }
            feedback.Popups.Clear();
            string unequip = player.Poss(device) + device.GetVerb("stop") + " operating; you unequip " + device.them + ".";
            player.Inventory = inventory;
            player.RegisterPartEvent(inventory, "CommandForceUnequipObject");
            player.RegisterPartEvent(inventory, "PerformUnequip");
            device.Physics._Equipped = player;
            slot._Equipped = device;
            var equippedCaption = new VisiblePartNameFixture { ParentObject = device, Display = "{{Y|过载动力靴〔本轮〕}}" };
            if (chinese)
                device.AddPart(equippedCaption, DoRegistration: false);
            requirement.CheckEquip();
            Check(device.Equipped == null && slot.Equipped == null, "The unpowered equipment did not come off.");
            PopupText(Text("过载动力靴停止运转，你卸下了这件装备。", unequip), "Y");
            if (chinese)
                device.RemovePart(equippedCaption);

            var battery = new EnergyCell { ParentObject = cell, IsRechargeable = true };
            cell.AddPart(battery, DoRegistration: false);
            cell.Render.DisplayName = chinese ? "{{C|太阳能电池}}〔本轮〕" : "{{C|solar cell}}";
            var socket = new CursedCellSocket { ParentObject = device };
            feedback = new StatusFeedbackFixture { Actor = device, Visible = true };
            var incomingCellCaption = new VisiblePartNameFixture { ParentObject = cell, Display = "{{C|刻印太阳能电池〔本轮〕}}" };
            if (chinese)
                cell.AddPart(incomingCellCaption, DoRegistration: false);
            string lockStock = cell.Does("lock") + " firmly into the socket, preventing removal.";
            Check(socket.HandleEvent(new CellChangedEvent { Actor = player, Item = device, NewCell = cell })
                && !battery.IsRechargeable && !socket.FireEvent(Event.New("BeforeRemoveCell")),
                "The cursed cell no longer locks or blocks recharging and removal.");
            PopupText(Text("刻印太阳能电池牢牢锁进了插槽，无法取出。", lockStock), "C");
            if (chinese)
                cell.RemovePart(incomingCellCaption);

            feedback.Popups.Clear();
            game.ZoneManager = new ZoneManager();
            var receiver = new AmbientPowerReceiver { ParentObject = player, ChargeRate = 20 };
            poweredFixture = receiver;
            poweredStatus = ActivePartStatus.Operational;
            Check(!receiver.HandleEvent(new EnteringZoneEvent { Object = player, Cell = player.CurrentCell }) && receiver.ChargeRate == 20,
                "Declining to leave the broadcast grid changed the original charge rate or exit result.");
            PopupText(Text("你即将离开无线供电范围，切换到备用电源。确定要继续吗？",
                "You are leaving the ambient broadcast power grid and transitioning to backup power. Are you sure?"));

            feedback.Popups.Clear();
            inventory.Objects.Clear();
            inventory.Objects.Add(cell);
            device.Render.DisplayName = chinese ? "{{Y|哨戒炮}}" : "{{Y|turret}}";
            foreach (var (loader, scope, verb) in new (IPart, string, string)[] {
                (new EnergyAmmoLoader { ParentObject = device, ChargeUse = 1 }, "EnergyAmmoLoader SupplyWithCell PickOption", "供能"),
                (new ElectricalDischargeLoader { ParentObject = device, ChargeUse = 1 },
                    "ElectricalDischargeLoader SupplyWithCell PickOption", "供电"),
            })
            {
                feedback.Popups.Clear();
                powerSupplyChoices = null;
                var supply = Event.New("SupplyIntegratedHostWithAmmo", "Host", device).SetParameter("Actor", player).SetFlag("TrackSupply", true);
                loader.FireEvent(supply);
                Check(powerSupplyChoices?.Length == 2 && Plain(powerSupplyChoices[1]).Contains(chinese ? "太阳能电池" : "solar cell")
                    && player.Inventory.Objects.SequenceEqual(new[] { cell }) && supply.HasFlag("AnySupplies"),
                    "Declining ammo supply changed the cell menu, tracking flag or inventory.");
                Output(powerSupplyChoices[0], Text("不提供电池", "none"));
                PopupText(Text("如需给哨戒炮" + verb + "，可以选一块电池。",
                    "Select one of your cells to supply " + device.the + device.ShortDisplayName + " with, if desired."), "Y");
                const string source = "Select =already.sign:one:another= of your cells to supply =object.the.name= with, if desired.";
                string nextTitle = XRL.Language.Strings._T(scope, source).SetSubject(player).SetObject("host", device)
                    .SetArgument("already", 1).ToString();
                Output(nextTitle, Text("如需给哨戒炮" + verb + "，可以再选一块电池。",
                    "Select another of your cells to supply " + device.the + device.ShortDisplayName + " with, if desired."), "Y");
            }

            feedback.Popups.Clear();
            feedback.PopupLogs = true;
            var oil = new BaseLiquid { ID = "oil", Blueprint = Blank<LiquidBlueprint>() };
            oil.Blueprint.DisplayName = chinese ? "{{g|油}}" : "{{g|oil}}";
            liquidRegistry.SetValue(null, new StringMap<BaseLiquid> { ["oil"] = oil });
            var liquid = new LiquidVolume { ParentObject = device, Primary = "oil", Volume = 1, MaxVolume = 10,
                ComponentLiquids = { ["oil"] = 1000 } };
            device.LiquidVolume = liquid;
            device.AddPart(liquid, DoRegistration: false);
            device.Physics._Equipped = player;
            slot._Equipped = device;
            var plant = new LiquidFueledPowerPlant { ParentObject = device, ChancePerRoundToEmptyOneIn = 1 };
            poweredFixture = plant;
            if (chinese)
                device.Render.DisplayName = "{{Y|The 哨戒炮〔本轮〕}}";
            string liquidName = liquid.GetLiquidName();
            string drained = "Your " + device.DisplayNameOnlyDirect + device.GetVerb("have") + " consumed all of "
                + device.GetPronounProvider().PossessiveAdjective + " " + liquidName + ".";
            Check(plant.HandleEvent(new EndTurnEvent()) && liquid.Volume == 0, "The fuel depletion did not empty the original container.");
            PopupText(Text("你的The 哨戒炮耗尽了全部油。", drained), "Y");
            Check(feedback.Popups.Single().Contains("{{g|"), "The fuel popup lost the original liquid color.");
            device.Render.DisplayName = chinese ? "{{Y|哨戒炮}}" : "{{Y|turret}}";

            stepOutput.Clear();
            battery.SlottedIn = device;
            string slagStock = cell.T() + " burns into bright slag.";
            if (chinese)
                cell.AddPart(new VisiblePartNameFixture { ParentObject = cell, Display = "{{C|过载太阳能电池〔本轮〕}}" }, DoRegistration: false);
            Check(!socket.HandleEvent(new CellDepletedEvent { Object = cell, Cell = battery }), "The depleted cursed cell changed its event result.");
            Output(stepOutput.Single(row => row.Channel == "log").Message,
                Text("过载太阳能电池 （电量满）烧成了发亮的熔渣。", slagStock), "C");
            Console.WriteLine("Archived slag notice: actual depleted cell, original destruction path, colored name and English fallback.");
        }
        finally
        {
            slot._Equipped = priorEquipped;
            player.UnregisterPartEvent(inventory, "CommandForceUnequipObject");
            player.UnregisterPartEvent(inventory, "PerformUnequip");
            player.Inventory = priorInventory;
            game.ZoneManager = zones;
            liquidRegistry.SetValue(null, priorLiquids);
            poweredFixture = null;
            powerSupplyChoices = null;
            fixture.UnpatchAll(fixture.Id);
        }
        Console.WriteLine("Equipment power: stock equip rejection/unequip, cell lock and depletion, broadcast decline, supply menu and fuel consumption.");
    }

    private static void VerifyExperienceMeal(bool chinese, GameObject player, GameObject companion)
    {
        feedback = new StatusFeedbackFixture { Actor = player, Visible = true, PopupLogs = true };
        string fed = chinese ? "{{G|你饱餐了一顿。}}" : "{{G|You are well fed.}}";
        var meal = new BasicCookingEffect_XP(fed);
        meal.ApplyEffect(companion);
        Check(feedback.Popups.Count == 0, "The experience meal emitted an unsolicited companion popup.");
        meal.ApplyEffect(player);
        string expected = fed + (chinese ? "\n\n{{W|今天剩余时间获得的经验值提高5%。}}" + StatusMark
            : "\n\n{{W|+5% XP gained for the rest of the day}}");
        var award = new AwardingXPEvent { Amount = 100 };
        meal.HandleEvent(award);
        Check(feedback.Popups.SequenceEqual(new[] { expected }) && award.Amount == 105,
            "The experience meal lost its preface, color or stock XP multiplier: " + string.Join(" / ", feedback.Popups));
        const string defaultPreface = "You eat the meal. It's tastier than usual.";
        var legacy = new BasicCookingEffect_XP(defaultPreface);
        legacy.ApplyEffect(player);
        string expectedLegacy = chinese ? "你吃下了这份饭食。它比平常更美味。"
            + "\n\n{{W|今天剩余时间获得的经验值提高5%。}}" + StatusMark
            : defaultPreface + "\n\n{{W|+5% XP gained for the rest of the day}}";
        Check(legacy.wellFedMessage == defaultPreface && feedback.Popups.SequenceEqual(new[] { expected, expectedLegacy }),
            "The experience meal lost the legacy default preface or rewrote the stored field.");
        Console.WriteLine("Experience meal: stock player popup, companion silence, preface and XP bonus.");
    }

    private static void VerifyReceiverAndChargeSap(bool chinese, GameObject player, GameObject weapon, GameObject victim,
        GameObject firstCell, GameObject secondCell)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.receiver.sap.fixture");
        var game = The.Game;
        var priorBooleans = game.BooleanGameState;
        string priorReason = BroadcastPowerReceiver.SatellitePowerOcclusionReason;
        var priorInventory = victim.Inventory;
        try
        {
            fixture.Patch(AccessTools.DeclaredMethod(typeof(IActivePart), nameof(IActivePart.GetActivePartStatus)),
                prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(PoweredFixtureStatus))) { priority = Priority.First });
            poweredStatus = ActivePartStatus.Operational;
            game.BooleanGameState = new Dictionary<string, bool>();
            var receiver = new BroadcastPowerReceiver { ParentObject = player, Obvious = true, SatellitePowerOcclusionReadout = true,
                SatelliteWorld = "*", MaxSatellitePowerDepth = 100 };
            poweredFixture = receiver;
            const string prefix = "This object has a broadcast power receiver that can pick up electrical charge";
            foreach (bool satellite in new[] { true, false })
            {
                receiver.CanReceiveSatellitePower = satellite;
                foreach (var (reason, zh) in new[] {
                    ("orbital debris", "轨道碎片"), ("a glass storm", "玻璃风暴"), ("a flock of birds", "一群飞鸟"),
                    ("acid rain", "酸雨"), ("drift film", "漂移薄膜"), ("an unidentified anomaly", "不明异常现象"),
                    ("Custom Barrier", "Custom Barrier"), ("", ""),
                })
                {
                    BroadcastPowerReceiver.SatellitePowerOccluded = true;
                    BroadcastPowerReceiver.SatellitePowerOcclusionReason = reason;
                    var description = new GetShortDescriptionEvent { Object = player };
                    receiver.HandleEvent(description);
                    string actual = description.Postfix.ToString();
                    string basic = chinese ? satellite ? "此物配有无线供电接收器。只要在地下的深度不太大，就能从卫星接收电力，也可从附近的无线供电发射器接收电力。"
                        : "此物配有无线供电接收器，可从附近的无线供电发射器接收电力。"
                        : prefix + (satellite ? " either from satellites if not too far underground or" : "") + " from a nearby broadcast power transmitter.";
                    string warning = chinese ? (zh.Length == 0 ? "卫星供电信号受到遮挡。" : "卫星供电信号受到{{R|" + zh + "}}遮挡。")
                        : "Satellite broadcast power is currently occluded by {{R|" + reason + "}}.";
                    int intro = actual.IndexOf(basic, StringComparison.Ordinal);
                    Check(intro >= 0 && actual.IndexOf(warning, StringComparison.Ordinal) > intro
                        && BroadcastPowerReceiver.SatellitePowerOcclusionReason == reason,
                        "The broadcast receiver changed the optional clause, reason or display order: " + actual);
                }
            }
            receiver.IgnoresSatellitePowerOcclusion = true;
            var ignored = new GetShortDescriptionEvent { Object = player };
            receiver.HandleEvent(ignored);
            Check(!ignored.Postfix.ToString().Contains(chinese ? "受到遮挡" : "currently occluded"), "The receiver bypassed the occlusion display guard.");

            foreach (var (part, original, localized) in new (IPart, string, string)[] {
                (new FollowersGetTeleport(), "Companions gain Teleportation 1.", "同伴获得 1 级传送能力。"),
                (new GreaseBoots(), "You may walk freely over webs.", "你可以在蛛网上自由行走。"),
                (new IntPropertyChanger(), "Wearer may take any action while sprinting at no additional penalty.", "穿戴者疾跑时可采取任何行动，而不受额外惩罚。"),
                (new TemperatureAdjuster(), "Provides a small amount of cooling.", "能略微降温。"),
                (new TemperatureAdjuster(), "Heats up the area around the wearer when in operation.", "运转时会加热穿戴者周围的区域。"),
                (new Toolbox(), "This item increases the chance of recovering additional bits when you disassemble an artifact.", "此物品可提高你拆解古物时回收额外配件的几率。"),
                (new LatchesOn(), "Latches onto metal objects for 8-12 rounds.", "吸附金属物体，持续 8-12 回合。"),
                (new SapChargeOnHit(), "On hit, this weapon drains electrical charge from its target and their equipment and transfers it to a slotted energy cell.",
                    "命中时，这件武器会抽取目标及其装备的电荷，并转移到插入武器的能量电池中。"),
            })
            {
                part.ParentObject = weapon;
                poweredFixture = part as IActivePart;
                var field = AccessTools.DeclaredField(part.GetType(), "BehaviorDescription");
                foreach (bool known in new[] { true, false })
                {
                    string stored = known ? original : "Custom device rule.";
                    field.SetValue(part, stored);
                    var description = new GetShortDescriptionEvent { Object = weapon, Context = "Tinkering" };
                    part.HandleEvent(description);
                    Check(description.Postfix.ToString().Contains(chinese && known ? localized + StatusMark : stored)
                        && (string)field.GetValue(part) == stored, "The saved device rule changed its source field or display: " + part.GetType().Name);
                }
            }

            weapon.Render.DisplayName = chinese ? "{{Y|吸能剑}}" : "{{Y|sapping sword}}";
            weapon.RemoveIntProperty("ProperNoun");
            weapon.Physics._Equipped = player;
            victim.Render.DisplayName = chinese ? "{{G|旅伴}}〔本轮〕" : "{{G|Companion}}";
            firstCell.Render.DisplayName = secondCell.Render.DisplayName = chinese ? "{{C|电池}}〔本轮〕" : "{{C|battery}}";
            if (chinese)
            {
                weapon.AddPart(new VisiblePartNameFixture { ParentObject = weapon, Display = "{{Y|铭刻吸能剑〔本轮〕}}" }, DoRegistration: false);
                foreach (var drainedCell in new[] { firstCell, secondCell })
                    drainedCell.AddPart(new VisiblePartNameFixture { ParentObject = drainedCell,
                        Display = "{{C|铭刻电池〔本轮〕}}" }, DoRegistration: false);
            }
            var victimCharge = new EnergyCell { Charge = 0, MaxCharge = 20 };
            var first = new EnergyCell { Charge = 0, MaxCharge = 20 };
            var second = new EnergyCell { Charge = 0, MaxCharge = 20 };
            victim.AddPart(victimCharge, DoRegistration: false);
            firstCell.AddPart(first, DoRegistration: false);
            secondCell.AddPart(second, DoRegistration: false);
            victim.Inventory = new Inventory { ParentObject = victim, Objects = { firstCell, secondCell } };
            var storage = new Circuitry { ParentObject = weapon, MaxCharge = 100, ActiveTurn = XRLCore.CurrentTurn };
            weapon.AddPart(storage, DoRegistration: false);
            var sap = new SapChargeOnHit { ParentObject = weapon, Amount = "5", LiveChargeOnly = false, DrawZapOnMessage = false };
            poweredFixture = sap;
            chargeSapFixtureParts = new IActivePart[] { victimCharge, first, second, storage };
            foreach (var (body, cells, store, silent, custom) in new[] {
                (true, false, true, false, false), (false, true, true, false, false), (true, true, false, false, false),
                (false, false, false, false, false), (true, true, true, true, false), (true, false, true, false, true),
            })
            {
                stepOutput.Clear();
                feedback = new StatusFeedbackFixture { Actor = victim, Visible = true };
                victimCharge.Charge = body ? 10 : 0;
                first.Charge = second.Charge = cells ? 10 : 0;
                storage.Charge = store ? 0 : storage.MaxCharge;
                storage.IncomingCharge = 0;
                sap.ChargeStoredMessage = custom ? "Custom arc reaches %w." : new SapChargeOnHit().ChargeStoredMessage;
                var hit = Event.New("WeaponHit", "Attacker", player).SetParameter("Defender", victim);
                hit.SetSilent(silent);
                bool applied = sap.CheckApply(hit);
                Check(applied && hit.GetIntParameter("DidSpecialEffect") == 1 && victimCharge.Charge == (body ? 5 : 0)
                    && first.Charge == (cells ? 5 : 0) && second.Charge == first.Charge
                    && storage.GetCharge() == (store ? (body ? 5 : 0) + (cells ? 10 : 0) : storage.MaxCharge),
                    $"Charging from a hit changed the original drain, capacity, or event result: {body}/{cells}/{store} "
                    + $"produced {applied}, {victimCharge.Charge}/{first.Charge}/{second.Charge}, storage {storage.GetCharge()}.");
                string[] messages = stepOutput.Where(row => row.Channel == "log").Select(row => row.Message).ToArray();
                if (silent || !body && !cells)
                    Check(messages.Length == 0, "A silent or empty drain gained a log message.");
                else if (custom)
                    Check(messages.Single().StartsWith("Custom arc reaches ", StringComparison.Ordinal), "A custom charge template was overwritten.");
                else if (chinese)
                {
                    const string whom = "{{G|旅伴}}";
                    string origin = (body ? whom : "") + (cells ? (body ? "和" : "") + whom + "身上的2件{{C|铭刻电池}}" : "");
                    string expected = "一道{{W|电流}}从" + origin + (store ? "跃向你的{{Y|铭刻吸能剑}}。" : "跃入空气中。") + StatusMark;
                    Check(messages.Single() == expected, $"Charge discharge for {body}/{cells}/{store}: {expected} / " + string.Join(" / ", messages));
                }
                else
                    Check(messages.Single().StartsWith("A {{W|ribbon of electricity}} leaps from ", StringComparison.Ordinal)
                        && messages.Single().EndsWith(store ? player.poss(weapon) + "." : " into the air.", StringComparison.Ordinal),
                        $"The English charge discharge for {body}/{cells}/{store}: " + string.Join(" / ", messages) + " / " + player.poss(weapon));
            }
        }
        finally
        {
            game.BooleanGameState = priorBooleans;
            BroadcastPowerReceiver.SatellitePowerOcclusionReason = priorReason;
            victim.Inventory = priorInventory;
            poweredFixture = null;
            chargeSapFixtureParts = null;
            fixture.UnpatchAll(fixture.Id);
        }
        Console.WriteLine("Receiver and charge sap: stock satellite causes, device rules, drained charge, grouped names, and log gates.");
    }

    private static void VerifyDeactivatedRobotDescription(bool chinese, GameObject device)
    {
        var robot = new ArtificialIntelligence { ParentObject = device };
        var fixture = new Harmony("hallelujahjeff.qud.zh.robot.description.fixture");
        fixture.Patch(AccessTools.DeclaredMethod(typeof(IActivePart), nameof(IActivePart.GetActivePartStatus)),
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(PoweredFixtureStatus))) { priority = Priority.First });
        var previous = (Part: poweredFixture, Status: poweredStatus);
        poweredFixture = robot;
        try
        {
            foreach (var (status, english, localized) in new[] {
                (ActivePartStatus.Unpowered, "Deactivated: Currently without power.", "已停用：当前未通电。"),
                (ActivePartStatus.SwitchedOff, "Deactivated: Currently switched off.", "已停用：当前已关闭。"),
                (ActivePartStatus.Broken, "Deactivated: Currently non-functional.", "已停用：当前无法运作。"),
            })
            {
                poweredStatus = status;
                foreach (bool visible in new[] { false, true })
                {
                    robot.ShowAsDeactivated = visible;
                    var description = new GetShortDescriptionEvent { Object = device };
                    description.Postfix.Append("prior");
                    robot.HandleEvent(description);
                    string shown = description.Postfix.ToString();
                    string expected = chinese ? localized : english;
                    Check(shown.StartsWith("prior", StringComparison.Ordinal)
                        && (shown.Contains("Deactivated:") || shown.Contains("已停用：")) == visible
                        && shown.Contains(expected) == visible && robot.ShowAsDeactivated == visible,
                        "The stock robot inspection changed its deactivation branch or visibility: " + shown);
                }
            }
        }
        finally
        {
            (poweredFixture, poweredStatus) = previous;
            fixture.UnpatchAll(fixture.Id);
        }
        Console.WriteLine("Robot inspection: stock unpowered, switched-off, non-functional and hidden deactivation rules.");
    }

    private static void VerifyChargeDisplays(bool chinese, GameObject device)
    {
        var styles = new[] { "electrical", "clockwork", "kinetic", "tension", "glow", "dark", "bio" };
        int[] charges = { 0, 8, 20, 40, 65, 90 };
        string Status(string style, string raw, int level)
        {
            if (!chinese)
                return EnergyStorage.ColorByChargeLevel(raw, level);
            Check(XRL.Language.Strings.TryGetString("Energy Charge Status " + style, raw, out string text)
                && text.Any(c => c is >= '\u3400' and <= '\u9fff') && text.EndsWith(StatusMark), "Missing localized charge label: " + style + "/" + raw);
            return EnergyStorage.ColorByChargeLevel(NativeParameterReplacers.StripRoundMarks(text), level) + StatusMark;
        }
        foreach (string style in styles)
        {
            var raw = (string[])AccessTools.DeclaredField(typeof(EnergyStorage), style + "Descriptions").GetValue(null);
            for (int level = 0; level < charges.Length; level++)
            {
                string expected = Status(style, raw[level], level);
                Check(EnergyStorage.GetChargeStatus(charges[level], 100, style) == expected
                    && EnergyStorage.GetChargeStatus(charges[level], 100, style) == expected,
                    "The current or cached charge status lost its wording or color: " + style + "/" + level);
            }
        }
        Check(EnergyStorage.GetChargeStatus(20, 100, "amount") == "{{W|20}}"
            && EnergyStorage.GetChargeStatus(20, 100, "percentage") == "{{R|20%}}"
            && EnergyStorage.GetChargeStatus(20, 100, "roughpercentage") == "{{R|~25%}}",
            "The charge status changed the numeric or percentage display.");

        var fixture = new Harmony("hallelujahjeff.qud.zh.charge.display.fixture");
        fixture.Patch(AccessTools.DeclaredMethod(typeof(IActivePart), nameof(IActivePart.GetActivePartStatus)),
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(PoweredFixtureStatus))) { priority = Priority.First });
        try
        {
            foreach (var (part, zhName, enName, englishLabel, chineseLabel) in new (IActivePart, string, string, string, string)[] {
                (new Capacitor { Charge = 0, MaxCharge = 100, ChargeDisplayStyle = "electrical" }, "电容器", "capacitor", "{{K|Drained}}", "{{K|电量耗尽}}"),
                (new Circuitry { Charge = 0, MaxCharge = 100, ChargeDisplayStyle = "electrical" }, "电路", "circuitry", "{{K|Drained}}", "{{K|电量耗尽}}"),
                (new Clockwork { Charge = 0, MaxCharge = 100, ChargeDisplayStyle = "clockwork" }, "发条机构", "clockwork", "{{K|Run Down}}", "{{K|发条已松尽}}"),
                (new EnergyCell { Charge = 0, MaxCharge = 100, ChargeDisplayStyle = "electrical" }, null, null, "{{K|Drained}}", "{{K|电量耗尽}}"),
                (new Flywheel { Charge = 0, MaxCharge = 100, ChargeDisplayStyle = "kinetic" }, "飞轮", "flywheel", "{{K|Stopped}}", "{{K|已停止}}"),
                (new IntegratedPowerSystems { ChargeDisplayStyle = "electrical", WorksOnSelf = true }, "集成供能系统", "integrated power", "{{G|Full}}", "{{G|电量满}}"),
                (new Capacitor { Charge = 0, MaxCharge = 100, ChargeDisplayStyle = "electrical", Description = "{{C|自定义组件}}" },
                    "{{C|自定义组件}}", "{{C|自定义组件}}", "{{K|Drained}}", "{{K|电量耗尽}}"),
            })
            {
                part.ParentObject = device;
                poweredFixture = part;
                poweredStatus = ActivePartStatus.Operational;
                string stock = "{{y|(" + (enName != null ? enName + ": " : "") + englishLabel + ")}}";
                string zh = "{{y|（" + (zhName != null ? zhName + "：" : "") + chineseLabel + "）}}" + StatusMark;
                var shown = new GetDisplayNameEvent { Object = device, AsIfKnown = true };
                part.HandleEvent(shown);
                var sorting = new GetDisplayNameEvent { Object = device, AsIfKnown = true, ForSort = true };
                part.HandleEvent(sorting);
                var ignored = new GetDisplayNameEvent { Object = device, AsIfKnown = true, Reference = true, Context = "Tinkering" };
                part.HandleEvent(ignored);
                poweredStatus = ActivePartStatus.Unpowered;
                var disabled = new GetDisplayNameEvent { Object = device, AsIfKnown = true };
                part.HandleEvent(disabled);
                string[] Tags(GetDisplayNameEvent display) => display.DB.Where(row => row.Value == 1100).Select(row => row.Key).ToArray();
                Check(Tags(shown).SequenceEqual(new[] { chinese ? zh : stock }) && Tags(sorting).SequenceEqual(new[] { stock })
                    && Tags(ignored).Length == 0 && Tags(disabled).Length == 0 && EnergyChargeDisplayPatch.Sorting == 0,
                    "A charge tag changed its label, sort key or gate: " + part.GetType().Name + ": " + string.Join(" / ", Tags(shown)));
            }
        }
        finally
        {
            poweredFixture = null;
            fixture.UnpatchAll(fixture.Id);
        }

        foreach (var (part, assembly, component, action, medium) in new (IPowerTransmission, string, string, string, string)[] {
            (new ElectricalPowerTransmission(), "电网", "线路", "传导", "电荷"),
            (new MechanicalPowerTransmission(), "机械传动系统", "机械装置", "输送", "机械动力"),
            (new HydraulicPowerTransmission(), "液压传动系统", "管路", "输送", "液压动力"),
            (new BiomechanicalPowerTransmission(), "生物机械传动系统", "生物机械装置", "输送", "生物机械动力"),
        })
        {
            part.ParentObject = device;
            part.Readout = false;
            foreach (var (conduit, producer, consumer, zh, en) in new[] {
                (true, true, true, $"作为{assembly}的一部分，在各处之间{action}{medium}。", "conduit"),
                (false, true, true, $"内含{component}，能作为{assembly}的一部分产生{medium}。", "producing"),
                (false, false, true, $"内含{component}，能作为{assembly}的一部分消耗{medium}。", "consuming"),
                (false, false, false, $"内含{component}，能作为{assembly}的一部分在各处之间{action}{medium}。", "relay"),
            })
            {
                (part.IsConduit, part.IsProducer, part.IsConsumer) = (conduit, producer, consumer);
                string stockMedium = part.GetPowerTransmissionType() + " " + part.Substance;
                string stockAssembly = Grammar.A(part.Assembly);
                string english = conduit ? $"Functions as part of {stockAssembly}, {part.Activity} {stockMedium} between locations."
                    : $"Contains {part.Constituent} enabling {device.them} to function as part of {stockAssembly}, "
                        + (en == "relay" ? $"{part.Activity} {stockMedium} between locations." : $"{en} {stockMedium}.");
                var description = new GetShortDescriptionEvent { Object = device };
                part.HandleEvent(description);
                Check(description.Postfix.ToString().Contains(chinese ? zh + StatusMark : english),
                    "The stock power transmission description lost a template parameter: " + description.Postfix);
            }
        }
        Console.WriteLine("Charge and transmission: 42 cached status labels, six stock tag events and sort keys, and sixteen behavior descriptions.");
        VerifyPowerReadoutArchive(chinese, device);
    }

    private static bool PowerReadoutQuantity(MethodBase __originalMethod, ref int __result)
    {
        __result = __originalMethod.Name switch
        {
            nameof(IPowerTransmission.GetCharge) => 1,
            nameof(IPowerTransmission.GetTotalProduction) => 3,
            nameof(IPowerTransmission.GetTotalAvailability) => 4,
            nameof(IPowerTransmission.GetTotalDraw) => 5,
            _ => 6,
        };
        return false;
    }

    private static void VerifyPowerReadoutArchive(bool chinese, GameObject owner)
    {
        var fixture = new Harmony("qudzh.fixture.transmission-readout");
        var transmission = typeof(IPowerTransmission);
        var description = AccessTools.DeclaredMethod(transmission, nameof(IPowerTransmission.HandleEvent),
            new[] { typeof(GetShortDescriptionEvent) });
        var append = AccessTools.DeclaredMethod(typeof(PowerReadoutArchivePatch), "Append");
        Check(PatchProcessor.GetCurrentInstructions(description).Count(op => op.Calls(append)) == 5,
            "The original transmission readout missed a localization boundary.");
        var prefix = new HarmonyMethod(typeof(QuestPreviewProbe), nameof(PowerReadoutQuantity));
        try
        {
            fixture.Patch(AccessTools.DeclaredMethod(transmission, nameof(IPowerTransmission.GetCharge),
                new[] { typeof(bool), typeof(bool), typeof(long), typeof(bool) }), prefix: prefix);
            fixture.Patch(AccessTools.DeclaredMethod(transmission, nameof(IPowerTransmission.GetTotalAvailability),
                new[] { typeof(long), typeof(bool) }), prefix: prefix);
            foreach (string method in new[] { nameof(IPowerTransmission.GetTotalProduction), nameof(IPowerTransmission.GetTotalDraw),
                nameof(IPowerTransmission.GetEffectiveChargeRate) })
                fixture.Patch(AccessTools.DeclaredMethod(transmission, method, Type.EmptyTypes), prefix: prefix);

            foreach (var (part, assembly, unit) in new (IPowerTransmission, string, string)[] {
                (new ElectricalPowerTransmission(), "电网", "安培"),
                (new MechanicalPowerTransmission(), "机械传动系统", "焦耳"),
                (new HydraulicPowerTransmission(), "液压传动系统", "焦耳"),
                (new BiomechanicalPowerTransmission(), "生物机械传动系统", "焦耳"),
            })
            {
                part.ParentObject = owner;
                part.UnitFactor = 1;
                string Read(bool visible)
                {
                    part.Readout = visible;
                    var look = new GetShortDescriptionEvent { Object = owner };
                    look.Postfix.Append("fixture");
                    part.HandleEvent(look);
                    return look.Postfix.ToString();
                }
                string hidden = Read(false);
                string shown = Read(true);
                string plural = Grammar.Pluralize(part.Unit);
                const string rules = "\n{{rules|";
                string[] lines = chinese
                    ? new[] { "可用功率：1 " + unit, assembly + "总产出：3 " + unit, assembly + "可用总量：4 " + unit,
                        assembly + "总消耗：5 " + unit, "本地" + assembly + "容量：6 " + unit }
                    : new[] { "Power available: 1 " + part.Unit, "Total " + part.Assembly + " production: 3 " + plural,
                        "Total " + part.Assembly + " availability: 4 " + plural, "Total " + part.Assembly + " draw: 5 " + plural,
                        "Local " + part.Assembly + " capacity: 6 " + plural };
                Check(shown == hidden + rules + string.Join(rules, lines) + "}}",
                    "The native power readout changed its order, value, units, or visibility: " + shown);
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
        }
        Console.WriteLine("Power readout archive: original five rows, four transmission families, quantities, units and visibility.");
    }

    private static bool TurretAudibleFixture(ref bool __result)
    {
        __result = feedback.Save;
        return false;
    }

    private static void VerifyTurretNotice(bool chinese, GameObject player, GameObject turret)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.turret.chirp.fixture");
        var priorZones = The.Game.ZoneManager;
        try
        {
            fixture.Patch(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.IsAudible)),
                prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(TurretAudibleFixture))));
            The.Game.ZoneManager = new ZoneManager { ActiveZone = turret.CurrentZone };
            var goal = new TurretAttackGoal { ParentBrain = turret.Brain };
            foreach (bool audible in new[] { true, false })
            {
                stepOutput.Clear();
                feedback = new StatusFeedbackFixture { Actor = turret, Visible = false, Save = audible };
                turret.RemoveEffect<WarmingUp>();
                turret.Energy.BaseValue = 1000;
                turret.SetIntProperty("TurretWarmup", 1);
                Check(goal.TryMissileWeapon(turret, player, turret.CurrentCell, player.CurrentCell)
                    && turret.GetIntProperty("TurretWarmup") == 2 && turret.HasEffect<WarmingUp>() && Math.Abs(turret.Energy.BaseValue) <= 100,
                    "The original turret did not transition from warmup or spend its energy.");
                string[] messages = stepOutput.Where(row => row.Channel == "log").Select(row => ColorUtility.StripFormatting(row.Message)).ToArray();
                string expected = chinese ? "东边传来一声啁啾。" + StatusMark
                    : "Something chirps " + player.DescribeDirectionToward(turret) + ".";
                Check(messages.SequenceEqual(audible ? new[] { expected } : Array.Empty<string>()),
                    "The unseen turret chirp lost its direction or audibility gate: " + string.Join(", ", messages));
            }
        }
        finally
        {
            The.Game.ZoneManager = priorZones;
            fixture.UnpatchAll(fixture.Id);
        }
        Console.WriteLine("Turret warmup: stock hidden actor direction and audibility, effect and energy.");
    }

    private static void VerifyActivePartNames(bool chinese, string directory)
    {
        var fixture = new Harmony("qud.zh.active.part.name.fixture");
        var getStatus = AccessTools.DeclaredMethod(typeof(IActivePart), nameof(IActivePart.GetActivePartStatus));
        using var receipt = new StreamWriter(Path.Combine(directory, "harmony-active-part-names-" + (chinese ? "zh" : "en") + ".jsonl"));
        fixture.Patch(getStatus, prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(PoweredFixtureStatus))) {
            priority = Priority.First,
        });
        void Verify(IActivePart part, string original, string translated, bool recognized = true, bool archived = false)
        {
            poweredFixture = part;
            Check(part.NameForStatus == original, "The original status ID was rewritten: " + part.NameForStatus);
            foreach (var (style, status) in new[] { ("plain", ActivePartStatus.Operational), ("tech", ActivePartStatus.RealityStabilized),
                                                   ("structure", ActivePartStatus.Unpowered) })
            {
                poweredStatus = status;
                part.StatusStyle = style;
                string shown = part.GetStatusDescription();
                string expected = StyledStatus.Format(chinese ? translated : original, IActivePart.GetStatusName(status), style)
                    + (chinese && recognized ? StatusMark : "");
                Check(shown == expected && part.NameForStatus == original,
                    $"Powered part status changed its style, condition or source label: {original}, {style}: {shown}.");
                if (archived)
                    receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                    {
                        token = part.GetType().GetConstructor(Type.EmptyTypes).MetadataToken.ToString("X8"),
                        original, style, status = status.ToString(), name = chinese ? translated : original, shown,
                    }));
            }
        }
        try
        {
            foreach (var (part, key, zh) in new (IActivePart, string, string)[] {
                (new Displacement(), "SpatialTransposer", "空间置换器"),
                (new CyberneticsAutomatedInternalDefibrillator(), "AutomatedInternalDefibrillator", "自动体内除颤器"),
                (new TetheredOnboardRecoilerTeleporter(), "TeleportationSystem", "传送系统"),
                (new ItemConvertor(), "ConversionSystems", "转换系统"),
                (new GroundOnHit(), "FlightInterdiction", "飞行封锁装置"),
                (new RealityStabilizeOnHit(), "NormalityProjection", "常态投射装置"),
                (new IntPropertyChanger { AffectedProperty = "ButcheryToolEquipped" }, "ButcheryToolEquipped", "屠宰工具"),
                (new IntPropertyChanger { AffectedProperty = "ButcheryToolEquipped", NameForStatus = "Edge" }, "Edge", "刀刃"),
            })
                Verify(part, key, zh);
            foreach (var (part, key, zh) in new (IActivePart, string, string)[]
            {
                (new CatacombsExitTeleporter(), "MatterRecompositionSystem", "物质重组系统"),
                (new CyberneticsBiodynamicPowerPlant(), "BiodynamicPowerPlant", "生物能发电装置"),
                (new CyberneticsMedassistModule(), "DeploymentExpertSystem", "部署专家系统"),
                (new CyberneticsMicromanipulatorArray(), "ServoMechanisms", "伺服机构"),
                (new CyberneticsOnboardRecoilerImprinting(), "GeospatialCore", "地理定位核心"),
                (new CyberneticsOnboardRecoilerTeleporter(), "TeleportationSystem", "传送系统"),
                (new CyberneticsPenetratingRadar(), "PhasedRadarArray", "相位雷达阵列"),
                (new CyberneticsPhaseAdaptiveScope(), "PhaseAdaptiveScope", "相位自适应瞄具"),
                (new CyberneticsPrecisionForceLathe(), "PrecisionForceLathe", "精密力场车床"),
                (new CyberneticsStasisEntangler(), "StasisEntangler", "停滞缠结器"),
                (new CyberneticsStasisProjector(), "StasisProjector", "停滞投射器"),
                (new CyberneticsTerminal2(), "BecomingNookInterface", "蜕变舱接口"),
                (new DischargeOnHit(), "DischargeGenerator", "放电发生器"),
                (new FoodProcessor(), "FoodProcessing", "食物加工"),
                (new GritGateMainframeTerminal(), "GritGateMainframeTerminalInterface", "砂砾门主机终端接口"),
                (new SlottedCellCharger(), "ChargingSystem", "充电系统"),
            })
                Verify(part, key, zh, archived: true);
            foreach (var (key, zh) in new[] {
                ("LiftAmplifier", "升力增幅器"), ("StrengthBoost", "力量增幅器"), ("AgilityBoost", "敏捷增幅器"),
                ("ToughnessBoost", "体质增幅器"), ("IntelligenceBoost", "智力增幅器"), ("WillpowerBoost", "意志增幅器"),
                ("EgoBoost", "自我增幅器"), ("HeatResistanceSystem", "高温防护系统"), ("ColdResistanceSystem", "低温防护系统"),
                ("AcidResistanceSystem", "酸蚀防护系统"), ("ElectricResistanceSystem", "电击防护系统"), ("KineticDriver", "动力驱动器"),
                ("ClairvoyanceAmp", "千里眼增幅器"), ("ConfusionAmp", "混乱增幅器"), ("ElectricalGenerationAmp", "发电增幅器"),
                ("LightManipulationAmp", "光之操控增幅器"), ("TeleportationAmp", "传送增幅器"), ("TemporalFugueAmp", "时间错位增幅器"),
            })
                Verify(new RealityStabilizeOnHit { NameForStatus = key }, key, zh);
            Verify(new IntPropertyChanger { AffectedProperty = "OtherProperty", NameForStatus = "Edge" }, "Edge", "Edge", recognized: false);
            var parentBlueprint = new GameObjectBlueprint { Name = "Anti-Gravity Boots" };
            var childBlueprint = new GameObjectBlueprint { Name = "Fixture Variant of Anti-Gravity Boots" };
            AccessTools.DeclaredField(typeof(GameObjectBlueprint), "_ShallowParent").SetValue(childBlueprint, parentBlueprint);
            var boots = CookbookObject(childBlueprint.Name, "fixture boots");
            boots.SetBlueprint(childBlueprint);
            var lift = new MechanicalWings { ParentObject = boots, NameForStatus = "AntiGravitySystem" };
            Verify(lift, "AntiGravitySystem", "反重力系统");
            boots.SetBlueprint(new GameObjectBlueprint { Name = "Fixture Independent Boots" });
            Verify(lift, "AntiGravitySystem", "AntiGravitySystem", recognized: false);
            var solar = new SolarArray { ParentObject = boots, StatusStyle = "plain" };
            poweredFixture = solar;
            poweredStatus = ActivePartStatus.LocallyDefinedFailure;
            string reason = chinese ? "辐射通量不足" : "RadiationFluxInsufficient";
            string solarName = chinese ? "太阳能阵列" : "SolarArray";
            Check(solar.GetStatusDescription() == StyledStatus.Format(solarName, reason, "plain") + (chinese ? StatusMark : "")
                && solar.GetActivePartLocallyDefinedFailureDescription() == "RadiationFluxInsufficient" && solar.NameForStatus == null,
                "Solar status changed its underlying reason, default name or paired display.");
            Console.WriteLine("Active-part status archive: inherited blueprint scope, authored fallback and original solar failure without source changes.");

            const string property = "PowerStatusProbe";
            var observer = The.Player;
            var described = new RealityStabilizeOnHit { ParentObject = observer, DescribeStatusForProperty = property, StatusStyle = "plain" };
            poweredFixture = described;
            poweredStatus = ActivePartStatus.Unpowered;
            var hidden = new GetShortDescriptionEvent { Object = observer };
            described.HandleEvent(hidden);
            observer.SetIntProperty(property, 1);
            try
            {
                var visible = new GetShortDescriptionEvent { Object = observer };
                var tinkering = new GetShortDescriptionEvent { Object = observer, Context = "Tinkering" };
                described.HandleEvent(visible);
                described.HandleEvent(tinkering);
                Check(visible.Infix.ToString() == "\n" + described.GetStatusDescription() && hidden.Infix.Length == 0 && tinkering.Infix.Length == 0,
                    "The original equipment preview did not render the localized status under its existing visibility conditions.");
            }
            finally { observer.RemoveIntProperty(property); }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            poweredFixture = null;
        }
        Console.WriteLine("Active-part status names: original constructors, generated labels, scoped property and three native styles.");
    }

    private static bool PoweredFixturePopup(string Message)
    {
        feedback.Popups.Add(Message);
        return false;
    }

    private static bool PoweredFixtureEvent(GameObject __instance, Event E, ref bool __result)
    {
        if ((__instance != switchFixture?.ParentObject && __instance != remoteFixture?.ParentObject)
            || E.ID is not ("PowerSwitchActivate" or "PowerSwitchDeactivate" or "RemotePowerSwitchActivate" or "RemotePowerSwitchDeactivate"))
            return true;
        switchEvent = E.ID;
        __result = switchSucceeds;
        return false;
    }

    private static bool PoweredFixtureConnected(RemotePowerSwitch __instance, ref PowerSwitch __result)
    {
        if (__instance != remoteFixture)
            return true;
        __result = switchFixture;
        return false;
    }

    private sealed class StasisFixture
    {
        internal bool Chinese;
        internal Cell Selected;
        internal List<Cell> Projection;
        internal string Title;
        internal int Coverage;
        internal int LogsAtDeployment;
        internal readonly List<(GameObject Actor, Cell[] Cells)> Deployed = new();
        internal readonly List<GameObject> Fields = new();
        internal readonly HashSet<Cell> Visible = new();
    }

    private static StasisFixture stasisFixture;

    private static bool StasisPickField(int Cells, string What, ref List<Cell> __result)
    {
        stasisFixture.Coverage = Cells;
        stasisFixture.Title = What;
        __result = stasisFixture.Projection;
        return false;
    }

    private static bool StasisPickTarget(string Label, ref Cell __result)
    {
        stasisFixture.Title = Label;
        __result = stasisFixture.Selected;
        return false;
    }

    private static bool StasisProjectorDeploy(List<Cell> Cells, GameObject Actor, ref GameObject __result)
    {
        stasisFixture.LogsAtDeployment = stepOutput.Count;
        stasisFixture.Deployed.Add((Actor, Cells.ToArray()));
        __result = null;
        return false;
    }

    private static bool StasisCellVisible(Cell __instance, ref bool __result)
    {
        __result = stasisFixture.Visible.Contains(__instance);
        return false;
    }

    private static bool StasisFieldFactory(string Blueprint, ref GameObject __result)
    {
        if (Blueprint != "Stasisfield")
            return true;
        var field = new GameObject { Render = new Render { DisplayName = "{{C|stasis field}}", Visible = true }, GenderName = "neuter" };
        GC.SuppressFinalize(field);
        field.SetBlueprint(new GameObjectBlueprint { Name = Blueprint, Tags = new Dictionary<string, string>() });
        field.Physics = new Physics { ParentObject = field, IsReal = true };
        field.AddPart(field.Physics, DoRegistration: false);
        field.AddPart(new Forcefield { ParentObject = field }, DoRegistration: false);
        stasisFixture.Fields.Add(field);
        feedback.OtherVisible = field;
        if (stasisFixture.Chinese)
            field.Render.DisplayName = "{{C|停滞场}}" + StatusMark;
        __result = field;
        return false;
    }

    private static void VerifyStasisNotices(bool chinese, GameObject player, GameObject witness, GameObject implant)
    {
        var harmony = new Harmony("hallelujahjeff.qud.zh.stasis.fixture");
        void Prefix(Type type, string method, string hook, params Type[] parameters)
        {
            var target = AccessTools.Method(type, method, parameters.Length == 0 ? null : parameters);
            Check(target != null, "Missing stasis fixture boundary for " + hook);
            harmony.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), hook)) { priority = Priority.First });
        }
        void Reset(GameObject actor, bool visible = true)
        {
            stasisFixture = new StasisFixture { Chinese = chinese };
            feedback = new StatusFeedbackFixture { Actor = actor, Visible = visible, PopupLogs = true };
            stepOutput.Clear();
            actor.Energy.BaseValue = 1000;
        }
        string Text(string zh, string en, bool tagged = true) => chinese ? zh + (tagged ? StatusMark : "") : en;
        string Log() => stepOutput.Count == 1 && stepOutput[0].Channel == "log" ? stepOutput[0].Message : "";
        void LogEquals(string zh, string en, string color)
            => Check(ColorUtility.StripFormatting(Log()).Equals(Text(zh, en), StringComparison.OrdinalIgnoreCase)
                && Log().Contains(color), "The stasis notice changed its wording, color or channel: " + string.Join(", ", stepOutput));
        Guid Ability(GameObject actor, string command)
        {
            if (actor.Abilities == null)
            {
                actor.Abilities = new ActivatedAbilities { ParentObject = actor };
                actor.AddPart(actor.Abilities, DoRegistration: false);
            }
            return actor.AddActivatedAbility("Stasis fixture", command, "Cybernetics", IsWorldMapUsable: true, Silent: true);
        }

        try
        {
            VerifyStasisDeflection(chinese, player, witness, implant);
            Prefix(typeof(IActivePart), nameof(IActivePart.GetActivePartStatus), nameof(PoweredFixtureStatus));
            Prefix(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.PickFieldAdjacent), nameof(StasisPickField));
            Prefix(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.PickDestinationCell), nameof(StasisPickTarget));
            Prefix(typeof(CyberneticsStasisProjector), "DeployToCells", nameof(StasisProjectorDeploy));
            Prefix(typeof(XRLCore), nameof(XRLCore.RenderBase), nameof(SkipConsumedUi));
            Prefix(typeof(GameObject), nameof(GameObject.Create), nameof(StasisFieldFactory), typeof(string));
            Prefix(typeof(Cell), nameof(Cell.IsVisible), nameof(StasisCellVisible));
            Prefix(typeof(GameObject), nameof(GameObject.Fail), nameof(ContainmentFail), typeof(string));

            var item = new CyberneticsBaseItem { ParentObject = implant };
            implant.AddPart(item, DoRegistration: false);
            var projector = new CyberneticsStasisProjector { ParentObject = implant, CommandID = "StasisProjectorFixture", BaseCoverage = 1 };
            poweredFixture = projector;
            poweredStatus = ActivePartStatus.Operational;
            var zone = player.CurrentZone;
            var target = new GameObject { Physics = new Physics() };
            GC.SuppressFinalize(target);
            target.Physics.ParentObject = target;
            foreach (var (actor, visible) in new[] { (player, true), (witness, true), (witness, false) })
            {
                Reset(actor, visible);
                bool isPlayer = actor == player;
                item.ImplantedOn = actor;
                projector.ActivatedAbilityID = Ability(actor, projector.CommandID);
                target.Physics._CurrentCell = actor.CurrentCell.GetCellFromDirection("E");
                var request = new CommandEvent { Actor = actor, Command = projector.CommandID, Target = isPlayer ? null : target };
                if (isPlayer)
                {
                    Check(!projector.HandleEvent(request) && stasisFixture.Coverage == 1 && stasisFixture.Title == "Field"
                        && stasisFixture.Deployed.Count == 0 && stepOutput.Count == 0 && actor.Energy.BaseValue == 1000,
                        "A canceled field selection spent energy, started deployment or emitted a log.");
                    stasisFixture.Projection = new List<Cell> { target.CurrentCell };
                }
                bool projected = projector.HandleEvent(request);
                Check(projected && stasisFixture.Deployed.Count == 1 && stasisFixture.Deployed[0].Actor == actor
                    && stasisFixture.Deployed[0].Cells.SequenceEqual(new[] { target.CurrentCell })
                    && stasisFixture.LogsAtDeployment == 0 && actor.Energy.BaseValue < 1000,
                    "Projection changed the original target, cost or order: " + projected + " / " + stasisFixture.Deployed.Count);
                if (isPlayer)
                    LogEquals("你投射出一片停滞力场。", "You project a stasis field.", "{{");
                else if (visible)
                    Check(Log().Contains(chinese ? "{{Y|旅伴}}" : "{{Y|Companion}}")
                        && Log().Contains(Text("投射出一片停滞力场。", "projects a stasis field.")),
                        "The witnessed field lost its original subject or direction: " + Log());
                else
                    Check(stepOutput.Count == 0, "An invisible field projection emitted a log.");
            }

            item.ImplantedOn = player;
            var entangler = new CyberneticsStasisEntangler { ParentObject = implant };
            var glyphs = TextConstants.Glyphs;
            bool addedTheta = glyphs.TryAdd("Theta", new TextConstants.GlyphData { Name = "Theta", Glyph = "Θ", Color = "y" });
            bool silent = player.Abilities.Silent;
            player.Abilities.Silent = true;
            try
            {
                entangler.HandleEvent(new ImplantedEvent { Item = implant, Implantee = player });
            }
            finally
            {
                player.Abilities.Silent = silent;
                if (addedTheta)
                    glyphs.Remove("Theta");
            }
            var entry = player.GetActivatedAbility(entangler.ActivatedAbilityID);
            string title = "=ability.name=".StartReplace().SetArgument("ability", entry, Silent: true).ToString();
            Check(entry != null && entry.Command == entangler.CommandID && entry.CommandForDescription == "CommandStasisEntangler"
                && entry.DisplayName == "Stasis Entangler" && title == Text("停滞缠结器", "Stasis Entangler"),
                "The new implant did not retain its original ability identity and bilingual display: " + title);
            poweredFixture = entangler;
            Reset(player);
            stasisFixture.Selected = zone.GetCell(0, 0);
            Check(!entangler.ActivateStasisEntangler(player) && feedback.Failures.SequenceEqual(new[] {
                    Text("那里没有可用停滞力场困住的目标。", "There is no one there for you to entangle.") })
                && stasisFixture.Title == Text("停滞缠结器", "Stasis Entangler") && player.Energy.BaseValue == 1000,
                "The original empty entanglement target or its picker changed: " + stasisFixture.Title + " / " + string.Join(", ", feedback.Failures));

            var deploy = AccessTools.Method(typeof(CyberneticsStasisEntangler), "DeployToCells");
            var blanks = Enumerable.Range(1, 7).Select(x => zone.GetCell(x, 1)).ToArray();
            var creatures = blanks.Select((cell, i) => {
                var creature = new GameObject();
                GC.SuppressFinalize(creature);
                creature.SetBlueprint(new GameObjectBlueprint { Name = "Stasis creature " + i, Tags = new Dictionary<string, string>() });
                creature.Physics = new Physics { ParentObject = creature, _CurrentCell = cell, IsReal = true };
                creature.AddPart(creature.Physics, DoRegistration: false);
                creature.SetIntProperty("Creature", 1);
                return creature;
            }).ToArray();
            foreach (var (placed, visible) in new[] { (1, 1), (3, 2), (7, 6), (2, 0) })
            {
                Reset(player);
                stasisFixture.Chinese = chinese && visible != 6;
                for (int i = 0; i < placed; i++)
                    blanks[i].Objects.Add(creatures[i]);
                stasisFixture.Visible.UnionWith(blanks.Take(visible));
                try
                {
                    Check(deploy.Invoke(entangler, new object[] { zone, player, target, 0, 0 }) is GameObject
                        && stasisFixture.Fields.Count == placed && stasisFixture.Fields.All(field => field.GetPart<Forcefield>().Creator == player
                            && field.GetPart<XRL.World.Parts.Temporary>() != null && blanks.Contains(field.CurrentCell)),
                        "The stock entangler lost its field count, owner, duration or positions: " + placed + " / " + stasisFixture.Fields.Count);
                    if (visible == 1)
                    {
                        Check(chinese ? ColorUtility.StripFormatting(Log()) == "在西北边出现了停滞力场。" + StatusMark
                            : Log().Contains("stasis field", StringComparison.OrdinalIgnoreCase) && Log().Contains("appears"),
                            "The original single-field notice or its direction was lost: " + Log());
                    }
                    else if (visible >= 6)
                        LogEquals("四周都出现了停滞力场。", "Stasis fields appear all around.", "{{C|");
                    else
                        LogEquals("附近出现了几处停滞力场。", "Several stasis fields appear nearby.", "{{C|");
                }
                finally
                {
                    foreach (var field in stasisFixture.Fields)
                        field.CurrentCell?.RemoveObject(field);
                    for (int i = 0; i < placed; i++)
                        blanks[i].Objects.Remove(creatures[i]);
                }
            }
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
            stasisFixture = null;
            poweredFixture = null;
        }
        System.Console.WriteLine("Stasis: stock projection and cancellation, witness visibility, target refusal, and one/nearby/all-around field counts verified.");
    }

    private static void VerifyStasisDeflection(bool chinese, GameObject player, GameObject witness, GameObject device)
    {
        var reflected = new ProjectileReflectionShield();
        Check(reflected.DisplayName == (chinese ? "{{Y|受反射护盾保护}}" : "{{Y|reflectively shielded}}"),
            "The original reflection shield constructor did not load its display name: " + reflected.DisplayName);
        var damage = new Damage(17);
        foreach (var (actor, target, visible) in new[] {
            (player, witness, false), (witness, player, true), (witness, device, true),
            (witness, device, false), ((GameObject)null, device, true),
        })
        {
            feedback = new StatusFeedbackFixture { Actor = witness, OtherVisible = device, Visible = visible };
            stepOutput.Clear();
            var effect = new Stasis { Object = target };
            var e = new BeforeApplyDamageEvent { Actor = actor, Object = target, Damage = damage };
            bool blocked = !effect.HandleEvent(e);
            Check(blocked && e.Damage == damage && damage.Amount == 17, "Stasis changed the original damage gate.");
            if (actor == null || (actor != player && !visible))
            {
                Check(stepOutput.Count == 0, "A hidden or environmental stasis attack emitted a log.");
                continue;
            }
            string targetName = target == player ? "你" : "{{Y|旅伴}}";
            string expected = chinese ? (actor == player
                    ? "你的攻击被" + targetName + "弹开，毫无效果。"
                    : "{{Y|旅伴}}的攻击被" + targetName + "弹开，未造成伤害。") + StatusMark
                : (actor == player ? "Your attack" : actor.Poss("attack")) + " bounces harmlessly off of " + target.t() + ".";
            Check(stepOutput.SequenceEqual(new[] { ("log", expected, true) })
                && lastStepLogColor == ColorCoding.ConsequentialColor(target),
                "A stasis attack lost its visible names, color or original output: " + string.Join(", ", stepOutput));
        }
        string storedName = device.Render.DisplayName;
        try
        {
            device.Render.DisplayName = "{{C|观星手记}}, {{G|守望者的藏品}}〔本轮〕";
            string full = NativeParameterReplacers.StripRoundMarks(device.GetDisplayName());
            string shortName = NativeParameterReplacers.StripRoundMarks(
                device.GetDisplayName(WithoutTitles: true, Short: true, Reference: true));
            foreach (var attacker in new[] { player, witness })
            {
                feedback = new StatusFeedbackFixture { Actor = witness, OtherVisible = device, Visible = true };
                stepOutput.Clear();
                var effect = new Stasis { Object = device };
                Check(!effect.HandleEvent(new BeforeApplyDamageEvent { Actor = attacker, Object = device, Damage = damage }),
                    "A title-bearing target lost the original stasis damage gate.");
                string expected = chinese ? (attacker == player ? "你的攻击被" + full + "弹开，毫无效果。"
                    : "{{Y|旅伴}}的攻击被" + shortName + "弹开，未造成伤害。") + StatusMark
                    : (attacker == player ? "Your attack" : attacker.Poss("attack")) + " bounces harmlessly off of " + device.t() + ".";
                Check(stepOutput.SequenceEqual(new[] { ("log", expected, true) }),
                    "Stasis did not select the archived full or short target name: " + string.Join(", ", stepOutput));
            }
        }
        finally
        {
            device.Render.DisplayName = storedName;
        }
        Console.WriteLine("Stasis deflection: original player and observer branches, hidden and environmental attacks, colors and damage cancellation passed.");
    }

    private static GameObject latheProduct;
    private static BodyPart latheDestination;
    private static bool latheReceive;
    private static readonly List<string> latheTrace = new();

    private static bool GenerateLatheFixture(ref GameObject __result)
    {
        latheTrace.Add("generate");
        __result = latheProduct;
        return false;
    }

    private static bool ChooseLatheFixtureSlot(ref BodyPart __result)
    {
        __result = latheDestination;
        return false;
    }

    private static bool AllowLatheReality(ref bool __result)
    {
        latheTrace.Add("reality");
        __result = true;
        return false;
    }

    private static bool ReceiveLatheFixture(GameObject __instance, GameObject Object, ref bool __result)
    {
        if (Object != latheProduct)
            return true;
        latheTrace.Add("inventory");
        if (latheReceive)
            Object.Physics._InInventory = __instance;
        __result = latheReceive;
        return false;
    }

    private static bool RefuseLatheEquip(Event E, ref bool __result)
    {
        if (E.ID != "CommandEquipObject" || E.GetGameObjectParameter("Object") != latheProduct)
            return true;
        Check(E.GetParameter("BodyPart") == latheDestination && E.IsSilent(), "The original lathe equip request changed its slot or silence.");
        latheTrace.Add("equip");
        __result = false;
        return false;
    }

    private static bool DiscardLatheFixture(GameObject __instance, ref bool __result)
    {
        if (__instance != latheProduct)
            return true;
        latheTrace.Add("discard");
        __result = true;
        return false;
    }

    private static void VerifyLatheFailures(bool chinese, CyberneticsPrecisionForceLathe lathe, GameObject player, GameObject remote)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.lathe.fixture");
        void Hook(MethodBase method, string name) => fixture.Patch(method,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), name)));
        var stock = typeof(CyberneticsPrecisionForceLathe);
        string sourceName = chinese ? "{{C|力}}刀" : "{{C|force}} knife";
        var product = new GameObject { Render = new Render { DisplayName = sourceName }, GenderName = "neuter" };
        product.SetBlueprint(new GameObjectBlueprint { Name = "ForceKnife" });
        product.Physics = new Physics { ParentObject = product };
        GC.SuppressFinalize(product);
        try
        {
            Hook(AccessTools.DeclaredMethod(stock, "GenerateObject"), nameof(GenerateLatheFixture));
            Hook(AccessTools.DeclaredMethod(stock, nameof(CyberneticsPrecisionForceLathe.GetTargetBodyPart), new[] { typeof(GameObject) }), nameof(ChooseLatheFixtureSlot));
            Hook(AccessTools.DeclaredMethod(stock, "CheckRealityDistortion"), nameof(AllowLatheReality));
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.ReceiveObject), new[] { typeof(GameObject), typeof(bool), typeof(string) }), nameof(ReceiveLatheFixture));
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.FireEvent), new[] { typeof(Event) }), nameof(RefuseLatheEquip));
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Obliterate)), nameof(DiscardLatheFixture));
            poweredFixture = lathe;
            poweredStatus = ActivePartStatus.Operational;
            var body = new Body { ParentObject = player };
            var hand = new BodyPart(body) { Type = "Hand" };
            var productCaption = new VisiblePartNameFixture { ParentObject = product, Display = "{{C|精加工刀坯〔本轮〕}}" };
            if (chinese)
                product.AddPart(productCaption, DoRegistration: false);
            foreach (var (blade, slot, receive, zh, en, trace) in new[] {
                (product, (BodyPart)null, false, "没有空位可放置{{C|精加工刀坯}}。", "You have no place available to hold " + product.an() + ".", "generate,discard"),
                ((GameObject)null, (BodyPart)null, false, "没有空位可放置制成品。", "You have no place available to hold the result.", "generate"),
                (product, hand, false, "操作出了点问题。", "Something went wrong.", "generate,reality,inventory,discard"),
                (product, hand, true, "操作出了点问题。", "Something went wrong.", "generate,reality,inventory,equip,discard"),
            })
            {
                product.Physics._InInventory = null;
                latheProduct = blade;
                latheDestination = slot;
                latheReceive = receive;
                latheTrace.Clear();
                feedback.Popups.Clear();
                Check(!lathe.ActivatePrecisionForceLathe(player) && feedback.Popups.SequenceEqual(new[] { chinese ? zh + StatusMark : en })
                    && string.Join(",", latheTrace) == trace,
                    "The original lathe failure changed its wording or failure sequence: " + string.Join(" / ", feedback.Popups) + " / " + string.Join(",", latheTrace));
            }
            if (chinese)
                product.RemovePart(productCaption);
            Console.WriteLine("Archived force lathe product: original failure site, visible short product, missing product and English fallback.");

            remote.RequireAbilities();
            var registration = new CyberneticsPrecisionForceLathe { ParentObject = lathe.ParentObject };
            registration.HandleEvent(new ImplantedEvent { Implantee = remote });
            var entry = remote.GetActivatedAbility(registration.ActivatedAbilityID);
            Check(entry?.DisplayName == "Fabricate Force Knife" && entry.Command == registration.CommandID
                && AbilityStatusText.AbilityName(entry) == (chinese ? "制造力场刀" : "Fabricate Force Knife"),
                "The original force-knife command or its existing ability name changed.");
            Check(product.Render.DisplayName == sourceName && (!chinese || ColorUtility.StripFormatting(product.GetDisplayName()).Contains("力场刀")),
                "The generated force knife did not keep its stored name and use the reviewed visible term.");
            registration.HandleEvent(new UnimplantedEvent { Implantee = remote });
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            latheProduct = null;
            latheDestination = null;
            latheTrace.Clear();
            feedback.Popups.Clear();
        }
        Console.WriteLine("Force lathe: original no-slot, null product, inventory and equip failures, cleanup order and ability registration.");
    }

    private static void VerifyPoweredDevices(bool chinese, GameObject player, GameObject device, GameObject remote)
    {
        const string mark = "〔第2轮〕";
        string Plain(string value) => ColorUtility.StripFormatting(value);
        var patch = typeof(HallelujahJeff.QudZhWorkshopProbe.PoweredDeviceNoticePatch);
        var switches = typeof(PowerSwitch);
        var remoteType = typeof(RemotePowerSwitch);
        var devices = new (Type Type, string Entry)[] {
            (typeof(CyberneticsPrecisionForceLathe), nameof(CyberneticsPrecisionForceLathe.ActivatePrecisionForceLathe)),
            (typeof(CyberneticsStasisArena), nameof(CyberneticsStasisArena.ActivateStasisArena)),
            (typeof(CyberneticsStasisEntangler), nameof(CyberneticsStasisEntangler.ActivateStasisEntangler)),
            (typeof(CyberneticsTerminal2), nameof(CyberneticsTerminal2.AttemptInterface)),
            (typeof(AutomatedExternalDefibrillator), nameof(AutomatedExternalDefibrillator.AttemptDefibrillate)),
        };
        void Site(MethodBase method, string adapter, int count)
            => Check(PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(AccessTools.Method(patch, adapter))) == count,
                "Power notice did not attach to the original " + method.DeclaringType.Name + "." + method.Name + " / " + adapter);
        foreach (var entry in devices)
            Site(AccessTools.DeclaredMethod(entry.Type, entry.Entry), "Failure", 1);
        Site(AccessTools.DeclaredMethod(switches, nameof(PowerSwitch.TryPowerSwitchOn)), "SwitchMessage", 2);
        Site(AccessTools.DeclaredMethod(switches, nameof(PowerSwitch.TryPowerSwitchOff)), "SwitchMessage", 2);
        Site(AccessTools.DeclaredMethod(switches, nameof(PowerSwitch.AccessCheck)), "SwitchMessageForActor", 3);
        Site(AccessTools.DeclaredMethod(switches, nameof(PowerSwitch.HandleEvent), new[] { typeof(GetShortDescriptionEvent) }), "Description", 2);
        Site(AccessTools.DeclaredMethod(switches, nameof(PowerSwitch.HandleEvent), new[] { typeof(GetDisplayNameEvent) }), "Adjective", 1);
        Site(AccessTools.DeclaredMethod(remoteType, nameof(RemotePowerSwitch.HandleEvent), new[] { typeof(InventoryActionEvent) }), "SwitchMessage", 4);

        var fixture = new Harmony("hallelujahjeff.qud.zh.powered.fixture");
        void Prefix(MethodBase target, string hook)
            => fixture.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), hook)) { priority = Priority.First });
        try
        {
            Prefix(AccessTools.DeclaredMethod(typeof(IActivePart), nameof(IActivePart.GetActivePartStatus)), nameof(PoweredFixtureStatus));
            Prefix(AccessTools.Method(typeof(Popup), nameof(Popup.ShowFail)), nameof(PoweredFixturePopup));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.PlayWorldOrUISound)), nameof(SkipConsumedUi));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.FireEvent), new[] { typeof(Event) }), nameof(PoweredFixtureEvent));
            Prefix(AccessTools.Method(remoteType, nameof(RemotePowerSwitch.Connected)), nameof(PoweredFixtureConnected));

            device.Render.DisplayName = chinese ? "{{Y|终端}}" : "{{Y|Terminal}}";
            poweredFixture = new CyberneticsTerminal2 { ParentObject = device };
            var terminal = (CyberneticsTerminal2)poweredFixture;
            var statuses = new[] {
                (ActivePartStatus.EMP, "因电磁脉冲停机", "disabled by electromagnetic pulse", "W"),
                (ActivePartStatus.Unpowered, "未供能", "unpowered", "K"),
                (ActivePartStatus.ProcessInputMissing, "无燃料", "unfueled", "K"),
                (ActivePartStatus.ProcessInputInvalid, "因燃料受污染停机", "disabled by fuel contamination", "g"),
                (ActivePartStatus.SwitchedOff, "已关闭", "switched off", "K"),
                (ActivePartStatus.Booting, "仍在预热", "still warming up", "b"),
                (ActivePartStatus.Operational + 100, "无法运作", "nonfunctional", "r"),
            };
            void Failure(Func<bool> run, ActivePartStatus status, string zh, string en, string color)
            {
                poweredStatus = status;
                feedback.Popups.Clear();
                Check(!run() && feedback.Popups.Count == 1,
                    "The device did not stay in its failure branch: " + poweredFixture.GetType().Name + " / " + status);
                string actual = feedback.Popups[0];
                Check(Plain(actual) == (chinese ? "终端" + zh + "。" + mark : "Terminal is " + en + ".")
                    && actual.Contains("{{" + color + "|" + (chinese ? zh : en) + "}}"),
                    "Wrong powered device failure text or color: " + actual);
            }
            foreach (var (status, zh, en, color) in statuses)
            {
                Failure(() => terminal.AttemptInterface(player), status, zh, en, color);
                feedback.Popups.Clear();
                Check(!terminal.AttemptInterface(remote) && feedback.Popups.Count == 0,
                    "The terminal exposed a failure popup for another actor.");
            }
            player.Abilities = new ActivatedAbilities { ParentObject = player };
            player.AddPart(player.Abilities, DoRegistration: false);
            Guid ability = player.AddActivatedAbility("Power fixture", "PowerFixture", "Skill", IsWorldMapUsable: true, Silent: true);
            Check(ability != Guid.Empty && player.IsActivatedAbilityUsable(ability), "The powered fixture has no usable ability.");
            var implant = new CyberneticsBaseItem { ParentObject = device, ImplantedOn = player };
            device.AddPart(implant, DoRegistration: false);
            var lathe = new CyberneticsPrecisionForceLathe { ParentObject = device, ActivatedAbilityID = ability };
            var entangler = new CyberneticsStasisEntangler { ParentObject = device, ActivatedAbilityID = ability };
            foreach (var (part, run) in new (IActivePart, Func<bool>)[] {
                (lathe, () => lathe.ActivatePrecisionForceLathe(player)),
                (entangler, () => entangler.ActivateStasisEntangler(player)),
            })
            {
                poweredFixture = part;
                poweredStatus = ActivePartStatus.SwitchedOff;
                Check(part.IsObjectActivePartSubject(player) && !part.IsReady(), "The fixture cannot use " + part.GetType().Name);
                foreach (var (status, zh, en, color) in statuses)
                    Failure(run, status, zh, en, color);
            }
            VerifyLatheFailures(chinese, lathe, player, remote);
            poweredFixture = null;
            implant.ImplantedOn = null;

            device.Render.DisplayName = chinese ? "{{Y|装置}}" : "{{Y|Device}}";
            remote.Render.DisplayName = chinese ? "{{C|遥控器}}" : "{{C|Remote}}";
            switchFixture = new PowerSwitch { ParentObject = device, KeylessActivation = true, KeylessDeactivation = true, EnergyCost = 0 };
            remoteFixture = new RemotePowerSwitch { ParentObject = remote };
            var switchCaption = new VisiblePartNameFixture { ParentObject = device, ReferenceName = true, Display = "{{Y|值守装置〔本轮〕}}" };
            if (chinese)
                device.AddPart(switchCaption, DoRegistration: false);
            foreach (bool isRemote in new[] { false, true })
            foreach (bool activate in new[] { true, false })
            foreach (bool success in new[] { true, false })
            {
                feedback.Popups.Clear();
                switchSucceeds = success;
                switchEvent = null;
                switchFixture.Active = !activate;
                if (isRemote)
                    remoteFixture.HandleEvent(new InventoryActionEvent { Actor = player, Item = remote,
                        Command = activate ? "RemotePowerSwitchOn" : "RemotePowerSwitchOff" });
                else if (activate)
                    switchFixture.TryPowerSwitchOn(player);
                else
                    switchFixture.TryPowerSwitchOff(player);
                string target = isRemote ? "遥控器" : "装置";
                string enTarget = isRemote ? "Remote" : "Device";
                string action = chinese ? $"你按下了{target}的电源按钮。" : $"You press the power button on {enTarget}.";
                string resultDevice = isRemote ? "遥控器" : "值守装置";
                string result = chinese ? (success ? resultDevice + (activate ? "嗡地一声启动了。" : "嗡地一声关机了。") : "没有任何反应。") + mark
                    : success ? enTarget + (activate ? " starts up with a hum." : " shuts down with a whir.") : "Nothing happens.";
                Check(feedback.Popups.Select(Plain).SequenceEqual(new[] { action, result }),
                    "The switch changed the original action/result order or count: " + string.Join(", ", feedback.Popups));
                Check(switchFixture.Active == !activate
                    && switchEvent == (isRemote ? "Remote" : "") + "PowerSwitch" + (activate ? "Activate" : "Deactivate"),
                    "The original switch event was skipped or the renderer changed the switch state.");
            }
            if (chinese)
                device.RemovePart(switchCaption);
            foreach (bool useRemote in new[] { false, true })
            foreach (bool activate in new[] { true, false })
            foreach (var (verb, preposition, extra, zh) in new[] {
                ("press", "the power button on", ", with his key", "你用他的钥匙按下了{0}的电源按钮。"),
                ("flip", "the switch on", (string)null, "你拨动了{0}的开关。"),
                ("pull", "the lever on", chinese ? "，然后松手" : ", then let go", "你拉动了{0}的操纵杆，然后松手。"),
                ("turn", activate ? "on" : "off", null, activate ? "你开启了{0}。" : "你关闭了{0}。"),
                ("inspect", "", "with an unknown tool", (string)null),
            })
            {
                feedback.Popups.Clear();
                switchSucceeds = true;
                switchEvent = null;
                switchFixture.Active = !activate;
                if (activate)
                    (switchFixture.ActivateVerb, switchFixture.ActivatePreposition, switchFixture.ActivateExtra) = (verb, preposition, extra);
                else
                    (switchFixture.DeactivateVerb, switchFixture.DeactivatePreposition, switchFixture.DeactivateExtra) = (verb, preposition, extra);
                if (useRemote)
                    remoteFixture.HandleEvent(new InventoryActionEvent { Actor = player, Item = remote,
                        Command = activate ? "RemotePowerSwitchOn" : "RemotePowerSwitchOff" });
                else if (activate)
                    switchFixture.TryPowerSwitchOn(player);
                else
                    switchFixture.TryPowerSwitchOff(player);
                string name = useRemote ? chinese ? "遥控器" : "Remote" : chinese ? "装置" : "Device";
                string english = "You " + verb + (preposition.Length == 0 ? "" : " " + preposition) + " " + name
                    + (extra == null ? "" : extra.StartsWith(',') ? extra : " " + extra) + ".";
                string expected = chinese && zh != null ? string.Format(zh, name) + mark : english;
                Check(feedback.Popups.Count == 2 && Plain(feedback.Popups[0]).Replace(" ,", ",") == expected
                    && feedback.Popups[0].Contains(useRemote ? "{{C|" : "{{Y|")
                    && switchFixture.Active == !activate && switchEvent == (useRemote ? "Remote" : "") + "PowerSwitch" + (activate ? "Activate" : "Deactivate"),
                    "Configured switch lost its name, optional clause, fallback or action/result order: " + expected + " / " + string.Join(", ", feedback.Popups));
            }
            (switchFixture.ActivateVerb, switchFixture.ActivatePreposition, switchFixture.ActivateExtra) = ("press", "the power button on", null);
            (switchFixture.DeactivateVerb, switchFixture.DeactivatePreposition, switchFixture.DeactivateExtra) = ("press", "the power button on", null);
            feedback.Actor = remote;
            foreach (bool visible in new[] { true, false })
            {
                feedback.Visible = visible;
                stepOutput.Clear();
                feedback.Popups.Clear();
                switchSucceeds = true;
                switchFixture.TryPowerSwitchOn(remote);
                switchFixture.TryPowerSwitchOff(remote);
                var expected = chinese
                    ? new[] { "遥控器按下了装置的电源按钮。", "装置嗡地一声启动了。" + mark,
                        "遥控器按下了装置的电源按钮。", "装置嗡地一声关机了。" + mark }
                    : new[] { "Remote presses the power button on Device.", "Device starts up with a hum.",
                        "Remote presses the power button on Device.", "Device shuts down with a whir." };
                Check(feedback.Popups.Count == 0 && (visible ? stepOutput.Select(row => Plain(row.Message)).SequenceEqual(expected)
                    : stepOutput.Count == 0), "The switch changed another actor's visibility, log order or channel: " + string.Join(", ", stepOutput));
            }
            feedback.Actor = player;
            feedback.Visible = true;
            switchFixture.KeyObject = "Power Test Key";
            feedback.Popups.Clear();
            Check(!switchFixture.AccessCheck(player, Silent: true) && feedback.Popups.Count == 0,
                "The silent switch access check emitted a message.");
            Check(!switchFixture.AccessCheck(player) && feedback.Popups.Count == 1 && Plain(feedback.Popups[0])
                == (chinese ? "一阵响亮的蜂鸣过后，屏幕上闪起了未授权符号。" + mark
                    : "A loud buzz is emitted. The unauthorized glyph flashes on the display."),
                "The switch access rejection changed or was untranslated: " + string.Join(", ", feedback.Popups));
            feedback.Popups.Clear();
            remote.Render.DisplayName = chinese ? "{{C|钥匙}}〔本轮〕" : "{{C|Key}}";
            remote.SetBlueprint(new GameObjectBlueprint { Name = "Power Test Key", Tags = new Dictionary<string, string>() });
            player.Inventory = new Inventory { ParentObject = player };
            player.AddPart(player.Inventory, DoRegistration: false);
            player.Inventory.Objects.Add(remote);
            remote.Physics.InInventory = player;
            var keyCaption = new VisiblePartNameFixture { ParentObject = remote, Display = "{{C|检修钥匙〔本轮〕}}" };
            if (chinese)
                remote.AddPart(keyCaption, DoRegistration: false);
            Check(switchFixture.AccessCheck(player) && feedback.Popups.Count == 1 && Plain(feedback.Popups[0])
                == (chinese ? "装置识别出了你的检修钥匙。" + mark : "Device recognizes your Key."),
                "The switch key success message lost its operator or key: " + string.Join(", ", feedback.Popups));
            if (chinese)
                remote.RemovePart(keyCaption);
            Console.WriteLine("Archived power switch slots: native on/off, local and remote result order, visible device and key, and English fallback.");
            feedback.Popups.Clear();
            switchFixture.KeyObject = "*Psychometry";
            var psychometry = new Psychometry { ParentObject = player, ActivatedAbilityID = ability, RealityDistortionBased = false };
            player.AddPart(psychometry, DoRegistration: false);
            Check(new[] { "*Psychometry" }.SequenceEqual(switchFixture.KeyObject.CachedCommaExpansion())
                && player.GetPart<Psychometry>() == psychometry && psychometry.Activate(device), "The fixture could not use psychometry.");
            Check(switchFixture.AccessCheck(player) && feedback.Popups.Count == 1 && Plain(feedback.Popups[0])
                == (chinese ? "你摸了摸装置，想起了通行码。随后响起一声轻快的提示音。" + mark
                    : Plain(XRL.GameText.VariableReplace(switchFixture.PsychometryAccessMessage, device))),
                "The switch mind-reading result changed or was untranslated: " + string.Join(", ", feedback.Popups));
            switchFixture.Active = false;
            var description = new GetShortDescriptionEvent { Object = device };
            switchFixture.HandleEvent(description);
            Check(Plain(description.Postfix.ToString()).Trim() == (chinese ? "电源已关闭。" + mark
                : Plain(XRL.GameText.VariableReplace(switchFixture.InactiveDescription, device))),
                "The stock powered-off description was not preserved: " + description.Postfix);
            device.RemoveIntProperty("ProperNoun");
            foreach (bool forSort in new[] { false, true })
            {
                var name = new GetDisplayNameEvent { Object = device, AsIfKnown = true, ForSort = forSort };
                name.DB.AddBase("fixture");
                switchFixture.HandleEvent(name);
                Check(name.DB.ToString().Contains(chinese && !forSort ? "{{K|已关闭}}" : "{{K|deactivated}}"),
                    "The switch adjective was missing or changed the sort name: " + name.DB);
            }
            System.Console.WriteLine("Power: five attached device sites, seven status variants, eight default and twenty configured switch cases, observer visibility, four access checks and powered-off display/sort.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            poweredFixture = null;
            switchFixture = null;
            remoteFixture = null;
            feedback.Popups.Clear();
            stepOutput.Clear();
        }
    }

    private static (int Choice, string Title, string[] Options, bool CanCancel, Asleep Applied) sleepDisplay;
    private static void VerifyPreparedMovement(bool chinese, GameObject player, GameObject other)
    {
        const string self = "You widen your mouth in preparation to move =dirward=.";
        const string salt = "=subject.T's= mouth widens!";
        const string star = "=subject.T's= mouth widens and extrudes a mountain of stomach!";
        var zone = player.CurrentZone;
        string Log() => stepOutput.Single(row => row.Channel == "log").Message;
        string Inspect(SlowDangerousMovement part)
        {
            var e = new GetShortDescriptionEvent { Object = part.ParentObject };
            e.Infix.Append("prior");
            part.HandleEvent(e);
            return e.Infix.ToString();
        }

        var prep = new SlowDangerousMovement { ParentObject = player, PrepMessageSelf = self };
        var destination = zone.GetCell(5, 3);
        player.Energy.BaseValue = 3000;
        Check(!prep.TryToMoveTo(destination) && prep.PreparedDirection == "NE"
            && player.Energy.BaseValue < 3000 && Log() == (chinese
                ? "你张大嘴，准备向东北移动。" + StatusMark
                : "You widen your mouth in preparation to move northeastward."),
            "The original player preparation changed direction, energy or text: " + string.Join(", ", stepOutput));
        int energy = player.Energy.BaseValue;
        stepOutput.Clear();
        Check(prep.TryToMoveTo(destination) && player.Energy.BaseValue == energy && stepOutput.Count == 0,
            "Repeat movement charged or redrew the preparation.");
        prep.HandleEvent(new EnteredCellEvent { Object = player, Cell = destination });
        Check(prep.PreparedDirection == null, "Entering the cell did not clear preparation.");

        feedback.OtherVisible = other;
        string name = chinese ? "{{Y|海妖}}" : "{{Y|kraken}}";
        other.Render.DisplayName = name;
        var npc = new SlowDangerousMovement { ParentObject = other };
        foreach (var (raw, zh) in new[] {
            (salt, name + "张大了嘴！"), (star, name + "张大嘴，挤出山一般庞大的胃囊！"),
            ("[=dir= / =dirward=]", "[" + Directions.GetExpandedDirection("E") + " / 向东]"),
        })
        {
            npc.PreparedDirection = null;
            npc.PrepMessageOther = raw;
            stepOutput.Clear();
            string en = GameText.VariableReplace(raw.Replace("=dir=", "east").Replace("=dirward=", "eastward"), other);
            Check(!npc.TryToMoveTo(zone.GetCell(6, 4)) && npc.PreparedDirection == "E" && other.GetIntProperty("AIKeepMoving") == 1
                && Log() == (chinese ? zh + (raw == salt || raw == star ? StatusMark : "") : en),
                "NPC preparation did not preserve its name, color, authored format or AI: " + string.Join(", ", stepOutput));
        }
        stepOutput.Clear();
        feedback.Visible = false;
        npc.PreparedDirection = null;
        npc.PrepMessageOther = star;
        Check(!npc.TryToMoveTo(zone.GetCell(6, 4)) && npc.PreparedDirection == "E" && stepOutput.Count == 0,
            "Invisible NPC preparation became visible.");
        feedback.Visible = true;

        var consumer = new Consumer { ParentObject = other };
        other.AddPart(consumer, DoRegistration: false);
        npc.PreparedDirection = "<";
        npc.LinkedToConsumer = true;
        foreach (var (chance, zh, en) in new[] {
            (0, "。", "."),
            (35, "，可能吞噬沿途的一切。", ", potentially consuming anything in " + other.its + " path."),
            (100, "，将吞噬沿途的一切。", ", consuming anything in " + other.its + " path."),
        })
        {
            consumer.Chance = chance;
            string expected = chinese ? "正准备向上移动" + zh + StatusMark : other.Itis + " preparing to move upward" + en;
            Check(Inspect(npc) == "prior\n" + expected, "Prepared-movement inspection lost its direction or optional warning: " + Inspect(npc));
        }
        npc.LinkedToConsumer = false;
        Check(Inspect(npc) == "prior\n" + (chinese ? "正准备向上移动。" + StatusMark : other.Itis + " preparing to move upward."),
            "The unlinked creature gained the swallowing warning.");
        npc.Active = false;
        Check(Inspect(npc) == "prior", "Inactive preparation gained an inspection line.");
        npc.Active = true;
        npc.PreparedDirection = null;
        Check(Inspect(npc) == "prior", "An unprepared creature gained an inspection line.");
    }

    private sealed class CloningFixture
    {
        internal Cell Pick;
        internal string Title;
        internal GameObject Target;
        internal GameObject Replica;
        internal bool SpendDram;
        internal bool AllowForMachine = true;
        internal bool AllowGenerally = true;
        internal readonly List<(int Amount, string Liquid)> Requested = new();
    }

    private static CloningFixture cloningFixture;

    private static bool ClonePick(string Label, ref Cell __result)
    {
        cloningFixture.Title = Label;
        __result = cloningFixture.Pick;
        return false;
    }

    private static bool CloneTarget(Cell __instance, bool IgnoreFlight, bool IgnoreAttackable, bool IgnorePhase, int Phase,
        ref GameObject __result)
    {
        Check(__instance == cloningFixture.Pick && IgnoreFlight && !IgnoreAttackable && !IgnorePhase && Phase == 5,
            "Cloning changed the original target search settings.");
        __result = cloningFixture.Target;
        return false;
    }

    private static bool ClonePermission(string Context, ref bool __result)
    {
        __result = Context == "Cloneling" ? cloningFixture.AllowForMachine : cloningFixture.AllowGenerally;
        return false;
    }

    private static bool CloneDram(int drams, string liquidType, ref bool __result)
    {
        cloningFixture.Requested.Add((drams, liquidType));
        __result = cloningFixture.SpendDram;
        return false;
    }

    private static bool CloneCopy(GameObject __instance, ref GameObject __result)
    {
        if (__instance != cloningFixture.Target)
            return true;
        __result = cloningFixture.Replica;
        return false;
    }

    private static void VerifyCloneling(bool chinese, GameObject player, GameObject robot, GameObject target)
    {
        cloningFixture = new CloningFixture();
        var harmony = new Harmony("hallelujahjeff.qud.zh.cloneling.fixture");
        void Hook(Type type, string method, string prefix, params Type[] args)
            => harmony.Patch(AccessTools.Method(type, method, args.Length > 0 ? args : null),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), prefix) { priority = Priority.First });
        var registry = AccessTools.Field(typeof(LiquidVolume), "_Liquids");
        var previous = registry.GetValue(null);
        var previousRandom = Stat.Rnd;
        string draught = chinese ? "{{cloning|克隆药剂}}" : "{{cloning|cloning draught}}";
        var liquid = new BaseLiquid { ID = "cloning", Blueprint = Blank<LiquidBlueprint>() };
        liquid.Blueprint.DisplayName = draught;
        var part = new Cloneling { ParentObject = player };
        try
        {
            registry.SetValue(null, new StringMap<BaseLiquid> { ["cloning"] = liquid });
            Stat.Rnd = new Random(911);
            Hook(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.PickDirection), nameof(ClonePick),
                typeof(string), typeof(GameObject));
            Hook(typeof(Cell), nameof(Cell.GetCombatTarget), nameof(CloneTarget));
            Hook(typeof(Cloning), nameof(Cloning.CanBeCloned), nameof(ClonePermission));
            Hook(typeof(GameObject), nameof(GameObject.UseDrams), nameof(CloneDram));
            Hook(typeof(GameObject), nameof(GameObject.DeepCopy), nameof(CloneCopy));
            Hook(typeof(GameObject), nameof(GameObject.Bloodsplatter), nameof(SkipConsumedUi), typeof(bool));
            Hook(typeof(Popup), nameof(Popup.ShowFail), nameof(CaptureConversationFailure));
            string Text(string zh, string en) => chinese ? zh + StatusMark : en;
            void Failure(string zh, string en)
            {
                lastPopup = null;
                Check(!part.AttemptCloning() && lastPopup == Text(zh, en) && stepOutput.Count == 0,
                    "The original clone refusal, target name or channel changed: " + lastPopup);
            }

            Failure("你的机载系统已耗尽" + draught + "。", "Your onboard systems are out of " + draught + ".");
            part.ClonesLeft = 3;
            Failure("你的机载克隆系统已停用。", "Your onboard cloning systems are offline.");
            player.Abilities = new ActivatedAbilities { ParentObject = player };
            player.AddPart(player.Abilities, DoRegistration: false);
            part.ActivatedAbilityID = player.AddActivatedAbility("Clone", "CommandClone", "Onboard Systems", Silent: true);
            var ability = player.GetActivatedAbility(part.ActivatedAbilityID);
            string Caption() => "=ability.name=".StartReplace().SetArgument("ability", ability, Silent: true).ToString();
            Check(ability.DisplayName == "Clone" && Caption() == (chinese ? "克隆" : "Clone"),
                "The existing localized clone ability did not use its stock registration.");
            part.SyncAbility();
            Check(ability.DisplayName == "Clone [3 left]" && Caption() == (chinese ? "克隆［剩余 3 次］" : ability.DisplayName),
                "The existing clone ability display changed the original stored counter: " + Caption());
            lastPopup = null;
            Check(!part.AttemptCloning() && lastPopup == null && cloningFixture.Title == Text("选择克隆对象", "Clone")
                && part.ClonesLeft == 3 && stepOutput.Count == 0,
                "Canceling clone selection changed the heading, counter or output.");

            cloningFixture.Pick = player.CurrentZone.GetCell(5, 4);
            Failure("那里没有可以克隆的目标。", "There is nothing there for you to clone.");
            cloningFixture.Target = target;
            const string namedTarget = "{{Y|裂角}}";
            target.Render.DisplayName = namedTarget;
            var flying = new Flying { Object = target, Duration = 10 };
            target.Effects.Add(flying);
            Failure("你够不到" + namedTarget + "。", "You cannot reach " + target.t() + ".");
            target.Effects.Remove(flying);
            target.Render.DisplayName = namedTarget + ", {{G|冷液守卫}}〔本轮〕";
            var phased = new Phased { Object = target, Duration = 10 };
            target.Effects.Add(phased);
            string presentedTarget = NativeParameterReplacers.StripRoundMarks(target.GetDisplayName(Short: true, WithoutTitles: true));
            Failure("你无法接触" + presentedTarget + "。", "You cannot make contact with " + target.t() + ".");
            target.Effects.Remove(phased);
            target.Render.DisplayName = namedTarget;
            cloningFixture.AllowForMachine = false;
            Failure("你无法克隆" + namedTarget + "。", "You cannot clone " + target.t() + ".");
            cloningFixture.AllowGenerally = false;
            Failure(namedTarget + "无法被克隆。", target.T() + " cannot be cloned.");
            cloningFixture.AllowForMachine = cloningFixture.AllowGenerally = true;
            var origin = player.Physics._CurrentCell;
            player.Physics._CurrentCell = null;
            Failure("你没能克隆" + namedTarget + "。", "You fail to clone " + target.t() + ".");
            player.Physics._CurrentCell = origin;

            var copy = new GameObject { Render = new Render { Visible = true }, GenderName = "neuter", PronounSetName = "" };
            GC.SuppressFinalize(copy);
            copy.SetBlueprint(target.GetBlueprint());
            copy.Physics = new Physics { ParentObject = copy };
            cloningFixture.Replica = copy;
            target.ID = "cloneling-fixture-original";
            target.SetStringProperty("GeneID", "cloneling-fixture-genes");
            player.Energy.BaseValue = 5000;
            lastPopup = null;
            string raw = "clone of " + target.GetReferenceDisplayName(WithIndefiniteArticle: true, WithoutTitles: true);
            Check(part.PerformCloning(target) && lastPopup == null && part.ClonesLeft == 2 && player.Energy.BaseValue < 5000
                && copy.CurrentCell != null && copy.GetStringProperty("CloneOf") == target.ID
                && copy.GetStringProperty("CloneOfGenes") == target.GeneID && copy.GetIntProperty("IsClonelingClone") == 1
                && copy.Render.DisplayName == raw, "The original clone name storage, costs or linkage changed.");
            string narrative = stepOutput.Single(row => row.Channel == "log").Message;
            Check(chinese ? narrative == "{{G|在{{C|铬光闪烁}}和{{cloning|液体喷涌}}中，你造出了" + namedTarget + "的克隆体。}}"
                : narrative.Contains("a clone of") && narrative.Contains("{{C|flashing chrome}} and {{cloning|spurting liquid}}")
                    && narrative.Contains(namedTarget), "The original clone result lost a colored clause or target: " + narrative);
            VerifyClonelingName(chinese, copy, raw, namedTarget + "的克隆体");
            copy.Render.DisplayName = "clone of a {{W|羚羊}}";
            copy.SetBlueprint(new GameObjectBlueprint { Name = "ClonelingAnimal", Tags = new Dictionary<string, string>() });
            copy.GetBlueprint().Parts["Render"] = new GamePartBlueprint("Render")
                { Parameters = new Dictionary<string, string> { ["DisplayName"] = "{{W|羚羊}}" } };
            VerifyClonelingName(chinese, copy, copy.Render.DisplayName, "{{W|羚羊}}的克隆体");
            copy.Render.DisplayName = "clone of Karim-At-Kadesh";
            VerifyClonelingName(chinese, copy, copy.Render.DisplayName, "Karim-At-Kadesh的克隆体");
            copy.SetIntProperty("Renamed", 1);
            VerifyClonelingName(chinese, copy, copy.Render.DisplayName, copy.Render.DisplayName);
            copy.CurrentCell.RemoveObject(copy);

            stepOutput.Clear();
            robot.Render.DisplayName = chinese ? "{{c|克隆机器人}}" : "{{c|cloneling}}";
            var machine = new Cloneling { ParentObject = robot, ClonesLeft = 7 };
            lastPopup = null;
            var action = new InventoryActionEvent { Actor = player, Item = robot, Command = "ResupplyForCloning" };
            machine.HandleEvent(action);
            Check(lastPopup == Text("你的" + draught + "不足 1 特拉姆。", "You do not have 1 dram of " + draught + ".")
                && machine.ClonesLeft == 7 && !action.InterfaceExitRequested() && stepOutput.Count == 0,
                "A failed resupply changed the counter, exit or popup: " + lastPopup);
            cloningFixture.SpendDram = true;
            lastPopup = null;
            int energy = player.Energy.BaseValue;
            action = new InventoryActionEvent { Actor = player, Item = robot, Command = "ResupplyForCloning" };
            machine.HandleEvent(action);
            Check(machine.ClonesLeft == 40 && action.InterfaceExitRequested() && player.Energy.BaseValue < energy
                && cloningFixture.Requested.SequenceEqual(new[] { (1, "cloning"), (1, "cloning") }) && lastPopup == null
                && stepOutput.Count == 1 && stepOutput[0].Channel == "log"
                && stepOutput[0].Message.Contains(chinese ? "你为{{c|克隆机器人}}补充了" + draught + "。" : draught),
                "The original successful resupply changed its output, quantity, energy or exit: " + string.Join(", ", stepOutput));
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
            registry.SetValue(null, previous);
            Stat.Rnd = previousRandom;
            cloningFixture = null;
        }
        Console.WriteLine("Cloneling: original failures, picker, copied identity and colored success, three displayed names, ability counter and both resupply outcomes.");
    }

    private static void VerifyClonelingName(bool chinese, GameObject copy, string raw, string expected)
    {
        var builder = DescriptionBuilder.Create();
        builder.Object = copy;
        builder.AddBase(raw);
        string actual = builder.ToString();
        Check(actual == (chinese ? expected : raw) && copy.Render.DisplayName == raw,
            "Clone name projection changed a stored name, article or color: " + actual);
    }

    private static Chair chairFixture;
    private static ActivePartStatus chairStatus;
    private static List<string> chairEvents;

    private static bool ChairFixtureStatus(IActivePart __instance, ref ActivePartStatus __result)
    {
        if (__instance != chairFixture)
            return true;
        __result = chairStatus;
        return false;
    }

    private static bool ChairFixtureEvent(Event E, ref bool __result)
    {
        if (E.ID == "CommandUnequipObject")
        {
            __result = false;
            return false;
        }
        if (E.ID is "SatIn" or "BeingSatOn")
            chairEvents.Add(E.ID);
        return true;
    }

    private static bool ChairFixtureDrop(string Command, ref bool __result)
    {
        if (Command != "CommandDropObject")
            return true;
        __result = false;
        return false;
    }

    private static bool ChairFixtureMove(ref bool __result)
    {
        __result = false;
        return false;
    }

    private static bool ChairEnergy(int Amount, string Type)
    {
        if (Type == "Position")
            chairEvents.Add("Energy:" + Amount);
        return true;
    }

    private static void VerifyChairInteraction(bool chinese, GameObject player, GameObject furniture, GameObject other)
    {
        chairFixture = new Chair { ParentObject = furniture, Level = 4, DamageAttributes = "Bludgeoning" };
        chairStatus = ActivePartStatus.Operational;
        chairEvents = new List<string>();
        string name = chinese ? "{{C|木椅}}" : "{{C|chair}}";
        furniture.Render.DisplayName = name;
        furniture.Physics._CurrentCell = player.CurrentCell;
        var sit = AccessTools.DeclaredMethod(typeof(Chair), nameof(Chair.SitDown));
        var stand = AccessTools.DeclaredMethod(typeof(Chair), nameof(Chair.StandUp));
        var patch = AccessTools.Method(typeof(ChairInteractionDisplayPatch), "Failure");
        Check(PatchProcessor.GetCurrentInstructions(sit).Count(op => op.Calls(patch)) == 10
            && PatchProcessor.GetCurrentInstructions(stand).Count(op => op.Calls(patch)) == 2,
            "A stock chair failure did not bind.");
        var fixture = new Harmony("hallelujahjeff.qud.zh.chair.fixture");
        void Hook(MethodBase method, string prefix)
            => fixture.Patch(method, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), prefix) { priority = Priority.First });
        try
        {
            Hook(AccessTools.Method(typeof(IActivePart), nameof(IActivePart.GetActivePartStatus)), nameof(ChairFixtureStatus));
            Hook(AccessTools.Method(typeof(Popup), nameof(Popup.ShowFail)), nameof(CaptureConversationFailure));
            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.FireEvent), new[] { typeof(Event) }), nameof(ChairFixtureEvent));
            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.UseEnergy), new[] {
                typeof(int), typeof(string), typeof(string), typeof(int?), typeof(bool),
            }), nameof(ChairEnergy));
            var calls = PatchProcessor.GetOriginalInstructions(sit).Select(op => op.operand).OfType<MethodInfo>().ToArray();
            Hook(calls.Single(method => method.DeclaringType == typeof(InventoryActionEvent) && method.Name == "Check"), nameof(ChairFixtureDrop));
            Hook(calls.Single(method => method.DeclaringType == typeof(GameObject) && method.Name == "Move"), nameof(ChairFixtureMove));
            void ExpectChairPopup(bool result, string zh, string en, bool broken = false)
            {
                string expected = chinese ? zh + StatusMark : en;
                Check(result == broken && lastPopup == expected, "Wrong chair failure, name, or return value: " + lastPopup + " / " + expected);
                lastPopup = null;
            }
            ExpectChairPopup(new Chair { ParentObject = player }.SitDown(player), "你不能坐在自己身上。", "You cannot sit on " + player.itself + ".");
            var seatingCaption = new VisiblePartNameFixture { ParentObject = furniture, Display = "{{C|精工木椅〔本轮〕}}" };
            if (chinese)
                furniture.AddPart(seatingCaption, DoRegistration: false);
            const string visibleSeat = "{{C|精工木椅}}";
            chairStatus = ActivePartStatus.Broken;
            ExpectChairPopup(chairFixture.SitDown(player), visibleSeat + "坏了。", furniture.Itis + " broken.");
            chairStatus = ActivePartStatus.Unpowered;
            ExpectChairPopup(chairFixture.SitDown(player), visibleSeat + "似乎无法使用。", furniture.Does("don't") + " seem to be working.");
            chairStatus = ActivePartStatus.Operational;
            var otherSeat = new Sitting(other) { Object = player };
            player.Effects.Add(otherSeat);
            ExpectChairPopup(chairFixture.SitDown(player), "你已经坐下了。", "You are already sitting down.");
            ExpectChairPopup(chairFixture.StandUp(player), "你现在没坐在" + name + "上。", "It is not " + furniture.t() + " that you are sitting on.");
            player.Effects.Remove(otherSeat);
            ExpectChairPopup(chairFixture.StandUp(player), "你现在没有坐下。", "You are not sitting down.");
            var enclosed = new Enclosed(other) { Object = player };
            player.Effects.Add(enclosed);
            ExpectChairPopup(chairFixture.SitDown(player), "身处容纳物内时无法这样做。", "You cannot do that while enclosed.");
            player.Effects.Remove(enclosed);
            var flying = new Flying { Object = furniture, Duration = 1 };
            furniture.Effects.Add(flying);
            ExpectChairPopup(chairFixture.SitDown(player), "你够不到" + visibleSeat + "。", "You cannot reach " + furniture.t() + ".");
            furniture.Effects.Remove(flying);
            player.SetIntProperty("Nullphase", 1);
            ExpectChairPopup(chairFixture.SitDown(player), "你和" + visibleSeat + "不处于同一相位。", "You are out of phase with " + furniture.t() + ".");
            player.RemoveIntProperty("Nullphase");
            furniture.Physics._CurrentCell = null;
            furniture.Physics._Equipped = player;
            ExpectChairPopup(chairFixture.SitDown(player), "你无法卸下" + visibleSeat + "。", "You cannot unequip " + furniture.t() + ".");
            furniture.Physics._Equipped = null;
            furniture.Physics._InInventory = player;
            ExpectChairPopup(chairFixture.SitDown(player), "你无法把" + visibleSeat + "放下！", "You cannot set " + furniture.t() + " down!");
            if (chinese)
                furniture.RemovePart(seatingCaption);
            Console.WriteLine("Archived chair failures: visible seat names, original unseating reference and English fallback.");
            furniture.Physics._InInventory = null;
            furniture.Physics._CurrentCell = other.CurrentCell;
            var action = new InventoryActionEvent();
            stepOutput.Clear();
            Check(!chairFixture.SitDown(player, action) && action.InterfaceExitRequested() && lastPopup == null
                && !player.HasEffect<Sitting>() && stepOutput.Count == 0, "A blocked move gained a new notice or sitting effect.");
            furniture.Physics._CurrentCell = player.CurrentCell;
            action = new InventoryActionEvent();
            player.Energy.BaseValue = 3000;
            int before = player.Energy.BaseValue;
            Check(chairFixture.SitDown(player, action) && action.InterfaceExitRequested(), "The original successful sit or exit failed.");
            var sitting = player.GetEffect<Sitting>();
            Check(sitting != null && sitting.SittingOn == furniture && sitting.Level == 4 && sitting.DamageAttributes == "Bludgeoning"
                && before - player.Energy.BaseValue is >= 900 and <= 1100
                && chairEvents.SequenceEqual(new[] { "Energy:1000", "SatIn", "BeingSatOn" }),
                "Wrong sitting effect, energy or sequence: " + sitting?.Level + "/" + player.Energy.BaseValue + "/" + string.Join(", ", chairEvents));
            string sitLog = chinese ? "你坐到木椅上。" : "You sit down on";
            Check(stepOutput.Any(row => row.Message.Strip().Contains(sitLog)), "The seated success log lost its existing translation: "
                + string.Join(" / ", stepOutput.Select(row => row.Message)));
            string projected = AbilityStatusText.EffectName(sitting);
            Check(chinese ? projected == "{{C|坐在" + name + "上}}" : projected == sitting.DisplayName, "Wrong existing sitting effect name: " + projected);
            Check(sitting.CheckSittingOn() && AbilityStatusText.EffectName(sitting) == projected, "Refreshing sitting changed the display or support.");
            var display = new GetDisplayNameEvent { Object = player };
            sitting.HandleEvent(display);
            string tag = chinese ? "[{{B|坐在木椅上}}]" + StatusMark : "[{{B|sitting on " + furniture.an(Single: true, Stripped: true) + "}}]";
            Check(display.DB.ContainsKey(tag), "Wrong supported sitting tag: " + string.Join(" / ", display.DB.Keys));
            var byReference = new GetDisplayNameEvent { Object = player, Reference = true };
            sitting.HandleEvent(byReference);
            Check(byReference.DB.Count == 0, "A reference name acquired a sitting tag.");
            WithArchivedTagName(furniture, single: true, stripped: true, baseOnly: false, verify: () =>
            {
                var withName = new GetDisplayNameEvent { Object = player };
                sitting.HandleEvent(withName);
                string expected = chinese ? "[{{B|坐在{{Y|短名}}上}}]" + StatusMark
                    : "[{{B|sitting on an {{Y|object with a long name}}}}]";
                Check(withName.DB.Count == 1 && withName.DB.ContainsKey(expected),
                    "The sitting tag did not use the language-specific original display-name arguments: " + string.Join(" / ", withName.DB.Keys));
            });
            Console.WriteLine("Archived sitting tag: exact short stripped support name, nested marker and English name.");
            action = new InventoryActionEvent();
            Check(chairFixture.StandUp(player, action) && action.InterfaceExitRequested() && !player.HasEffect<Sitting>()
                && before - player.Energy.BaseValue is >= 1800 and <= 2200 && lastPopup == null
                && chairEvents.SequenceEqual(new[] { "Energy:1000", "SatIn", "BeingSatOn", "Energy:1000" }),
                "Standing changed energy, result or effect removal.");
            Check(stepOutput.Any(row => row.Message.Strip().Contains(chinese ? "你站起来了。" : "You stand up.")),
                "The standing success log lost its existing translation.");
            furniture.Physics._CurrentCell = other.CurrentCell;
            display = new GetDisplayNameEvent { Object = player };
            sitting.HandleEvent(display);
            Check(display.DB.ContainsKey(chinese ? "[{{B|坐着}}]" + StatusMark : "[{{B|sitting}}]") && sitting.SittingOn == null,
                "The unsupported sitting tag or original stale-seat cleanup changed.");
            furniture.Physics._CurrentCell = player.CurrentCell;
            furniture.SetIntProperty("Breakable", 1);
            player.IsGiganticCreature = true;
            feedback.Actor = furniture;
            feedback.Particles.Clear();
            ExpectChairPopup(chairFixture.SitDown(player), "你可能把" + name + "坐坏了……",
                "You think you broke " + furniture.them + "...", broken: true);
            Check(furniture.HasEffect<Broken>() && !player.HasEffect<Sitting>()
                && feedback.Particles.Count == 1 && feedback.Particles[0].Color == 'R',
                "A gigantic actor did not break the chair through the original effect.");
            Console.WriteLine("Chair: twelve native failures, original sit and stand state, energy, named and unnamed tags and English fallback passed.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            chairFixture = null;
            chairEvents = null;
            lastPopup = null;
            stepOutput.Clear();
        }
    }

    private static bool SleepMenuFixture(string Title, IReadOnlyList<string> Options, bool AllowEscape, ref int __result)
    {
        sleepDisplay.Title = Title;
        sleepDisplay.Options = Options.ToArray();
        sleepDisplay.CanCancel = AllowEscape;
        __result = sleepDisplay.Choice;
        return false;
    }

    private static bool SleepApplyFixture(Effect E, ref bool __result)
    {
        if (E is not Asleep asleep)
            return true;
        sleepDisplay.Applied = asleep;
        __result = true;
        return false;
    }

    private static bool FireRollOfferFixture(string Message, ref DialogResult __result)
    {
        feedback.Popups.Add(Message);
        __result = DialogResult.No;
        return false;
    }

    private static (GameObject Actor, string Branch, MutationEntry Entry, int Applied) genomeOutcome;
    private static int genomePoints;

    private static bool ChooseGenomeOutcome(string PopulationName, ref PopulationResult __result)
    {
        Check(PopulationName == "MutatingResults", "The original mutation population changed.");
        __result = new PopulationResult(genomeOutcome.Branch);
        return false;
    }

    private static bool ChooseGenomeEntry(GameObject go, Predicate<MutationEntry> filter, bool allowMultipleDefects, ref MutationEntry __result)
    {
        Check(go == genomeOutcome.Actor && filter(genomeOutcome.Entry) && allowMultipleDefects == genomeOutcome.Entry.Defect,
            "Genome change altered the mutation or defect selection rules.");
        __result = genomeOutcome.Entry;
        return false;
    }

    private static bool RecordGenomeEntry(GameObject go, MutationEntry entry, ref bool __result)
    {
        Check(go == genomeOutcome.Actor && entry == genomeOutcome.Entry && feedback.Popups.Count == (go.IsPlayer() ? 1 : 0),
            "Genome change altered the chosen entry or original popup order.");
        genomeOutcome.Applied++;
        __result = true;
        return false;
    }

    private static bool GenomeIsMutant(ref bool __result)
    {
        __result = true;
        return false;
    }

    private static bool RecordGenomePoints(int amount, ref bool __result)
    {
        Check(genomePoints == 0 && feedback.Popups.Count == 0, "Points were granted after the genome popup or twice.");
        genomePoints = amount;
        __result = true;
        return false;
    }

    private static void VerifyGenomeOutcomes(bool chinese, GameObject player, GameObject witness)
    {
        var fixture = new Harmony("qud.zh.genome-outcome-fixture");
        bool previousLogFlag = feedback.PopupLogs;
        var previousPoints = new[] { player, witness }.Select(actor =>
            (Actor: actor, Points: actor.Statistics.TryGetValue("MP", out var points) ? points : null)).ToArray();
        void Bind(Type owner, string method, string prefix) => fixture.Patch(AccessTools.Method(owner, method),
            prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), prefix)) { priority = Priority.First });
        try
        {
            feedback.PopupLogs = true;
            Bind(typeof(PopulationManager), nameof(PopulationManager.RollOneFrom), nameof(ChooseGenomeOutcome));
            Bind(typeof(MutationsAPI), nameof(MutationsAPI.FindRandomMutationFor), nameof(ChooseGenomeEntry));
            Bind(typeof(MutationsAPI), nameof(MutationsAPI.ApplyMutationTo), nameof(RecordGenomeEntry));
            Bind(typeof(AchievementInfo), nameof(AchievementInfo.Unlock), nameof(SkipConsumedUi));
            foreach (var actor in new[] { player, witness })
            foreach (bool defect in new[] { false, true })
            {
                string branch = defect ? "Defect" : "Mutation";
                string mutationName = defect ? chinese ? "光敏" : "Light Sensitivity" : chinese ? "夜视" : "Night Vision";
                string color = defect ? "R" : "C";
                string name = "{{" + color + "|" + mutationName + "}}";
                var entry = new MutationEntry { Name = branch, Defect = defect,
                    BaseDisplayName = name + (chinese ? "〔本轮〕" : "") };
                genomeOutcome = (actor, branch, entry, 0);
                feedback.Popups.Clear();
                var effect = new Mutating(1, 0) { Object = actor };
                var turn = new EndTurnEvent();
                Check(effect.HandleEvent(turn) && effect.HandleEvent(turn) && effect.Triggered && effect.Duration == 0 && genomeOutcome.Applied == 1,
                    "The original genome outcome failed to apply exactly once.");
                if (actor == witness)
                    continue;
                string expected = (chinese
                        ? "你的基因组失稳，" + (defect ? "出现了一项新缺陷。" : "获得了一项新变异。")
                        : "Your genome destabilizes and you gain a new " + branch.ToLowerInvariant() + ":")
                    + "\n\n{{W|" + name + "}}" + (chinese ? StatusMark : "");
                Check(feedback.Popups.SequenceEqual(new[] { expected }) && feedback.PopupLogs,
                    "Genome outcome lost the localized entry, nested color or original log flag: " + string.Join(" / ", feedback.Popups));
            }
            Bind(typeof(GameObject), nameof(GameObject.IsMutant), nameof(GenomeIsMutant));
            Bind(typeof(GameObject), nameof(GameObject.GainMP), nameof(RecordGenomePoints));
            player.Statistics["MP"] = new Statistic(new StatisticBlueprint { Name = "MP" }) { Owner = player };
            witness.Statistics["MP"] = new Statistic(new StatisticBlueprint { Name = "MP" }) { Owner = witness };
            foreach (int count in new[] { 1, 3 })
            {
                feedback.Popups.Clear();
                genomePoints = 0;
                genomeOutcome = (player, "Points:" + count, null, 0);
                var effect = new Mutating(1, 0) { Object = player };
                var turn = new EndTurnEvent();
                Check(effect.HandleEvent(turn) && effect.HandleEvent(turn) && genomePoints == count && effect.Triggered,
                    "The original genome mutation points were not granted once.");
                string expected = chinese ? "你的基因组失稳，获得" + count + "个变异点。" + StatusMark
                    : "Your genome destabilizes and you gain " + Grammar.Cardinal(count) + " mutation " + (count == 1 ? "point." : "points.");
                Check(feedback.Popups.SequenceEqual(new[] { expected }) && feedback.PopupLogs,
                    "Genome points lost the original count, wording or log flag: " + string.Join(" / ", feedback.Popups));
                foreach (var eater in new[] { player, witness })
                {
                    feedback.Popups.Clear();
                    genomePoints = 0;
                    var food = new MutationPointsOnEat { Points = count };
                    Check(food.FireEvent(Event.New("OnEat", "Eater", eater)) && genomePoints == count
                        && feedback.Popups.SequenceEqual(eater == player ? new[] { expected } : Array.Empty<string>()),
                        "Eating mutation-point food changed the point grant or popup: " + string.Join(" / ", feedback.Popups));
                }
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            feedback.PopupLogs = previousLogFlag;
            feedback.Popups.Clear();
            genomeOutcome = default;
            foreach (var (actor, points) in previousPoints)
                if (points == null)
                    actor.Statistics.Remove("MP");
                else
                    actor.Statistics["MP"] = points;
        }
        Console.WriteLine("Genome outcomes: mutation, defect, mutation points and NPC branches verified with original timing, application and colored popups.");
        Console.WriteLine("Mutation-point food: the original OnEat handler granted points before the popup, with singular, plural and silent NPC cases.");
    }

    private static void AppendSleepStatus(string Message) => The.Game.Player.Messages.Add(Message);

    private static void VerifySleepStatusLog(bool chinese, GameObject actor, bool verifyRobot)
    {
        var queue = The.Game.Player.Messages;
        var random = Stat.Rand;
        var tags = actor.GetBlueprint().Tags;
        bool hadRobot = tags.TryGetValue("Robot", out string oldRobot);
        var fixture = new Harmony("qud.zh.sleep-log-fixture");
        fixture.Patch(AccessTools.Method(typeof(XRL.Messages.MessageQueue), nameof(XRL.Messages.MessageQueue.AddPlayerMessage),
            new[] { typeof(string), typeof(string), typeof(bool) }),
            prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), nameof(AppendSleepStatus))) { priority = Priority.First });
        Stat.Rand = new Random(31);
        try
        {
            foreach (bool robot in verifyRobot ? new[] { false, true } : new[] { false })
            {
                if (robot)
                    tags["Robot"] = "";
                else
                    tags.Remove("Robot");
                string expected = !chinese ? "You are asleep." : robot ? "你正处于休眠模式。" : "你正在睡觉。";
                foreach (int duration in new[] { 4, 9999 })
                {
                    var sleep = new Asleep { Object = actor, Duration = duration };
                    var turn = new BeginTakeActionEvent { Object = actor };
                    The.Game.Player.Messages = new XRL.Messages.MessageQueue();
                    stepOutput.Clear();
                    sleep.HandleEvent(turn);
                    Check(turn.PreventAction && sleep.Duration == (duration == 9999 ? 9999 : duration - 1)
                        && stepOutput.Single().Message == expected && sleep.UsesSleepMode() == robot,
                        "A stock sleep state missed its localized log or action gate: " + string.Join(" / ", stepOutput));
                    stepOutput.Clear();
                    sleep.HandleEvent(turn);
                    Check(stepOutput.Count == 0, "A repeated sleep message bypassed the original last-line gate.");
                }
            }
        }
        finally
        {
            if (hadRobot)
                tags["Robot"] = oldRobot;
            else
                tags.Remove("Robot");
            fixture.UnpatchAll(fixture.Id);
            The.Game.Player.Messages = queue;
            Stat.Rand = random;
        }
        Console.WriteLine("Sleep status log: both original duration paths and duplicate suppression verified.");
        if (verifyRobot)
            Console.WriteLine("Robot sleep mode: both stock sleep durations, exact status, original English and duplicate suppression.");
    }

    private static void VerifySleepAndFirefighting(bool chinese, GameObject player, GameObject furniture, GameObject target)
    {
        var bed = new Bed { ParentObject = furniture };
        furniture.AddPart(bed, DoRegistration: false);
        furniture.Render.DisplayName = chinese ? "{{C|吊床〔本轮〕}}" : "{{C|hammock}}";
        target.Render.DisplayName = chinese ? "{{Y|旅伴〔本轮〕}}" : "{{Y|Companion}}";
        var sleep = AccessTools.DeclaredMethod(typeof(Bed), nameof(Bed.AttemptSleep),
            new[] { typeof(GameObject), typeof(bool).MakeByRefType(), typeof(bool).MakeByRefType(), typeof(bool).MakeByRefType() });
        var fire = AccessTools.DeclaredMethod(typeof(Firefighting), "AttemptFirefightingCore");
        var sleepOps = PatchProcessor.GetCurrentInstructions(sleep);
        var fireOps = PatchProcessor.GetCurrentInstructions(fire);
        int Sites(IReadOnlyList<CodeInstruction> code, Type type, string name) => code.Count(op => op.Calls(AccessTools.Method(type, name)));
        Check(Sites(sleepOps, typeof(SleepInteractionDisplayPatch), "Failure") == 11
            && Sites(sleepOps, typeof(SleepInteractionDisplayPatch), "Title") == 1
            && Sites(sleepOps, typeof(SleepInteractionDisplayPatch), "WakeTime") == 3,
            "The sleep interaction must bind eleven failure messages and all four popup elements.");
        Check(Sites(fireOps, typeof(FirefightingAlertDisplayPatch), "Alert") == 4
            && Sites(fireOps, typeof(FirefightingAlertDisplayPatch), "ReachTarget") == 1,
            "The original five firefighting popups did not bind.");

        string Expected(string zh, string en) => chinese ? zh + StatusMark : en;
        foreach (var (key, render) in new[] {
            ("SelfBed", "你不能在自己身上睡觉。"), ("LayOut", "你得先铺好{{C|吊床}}。"),
            ("BrokenBed", "{{C|吊床}}坏了。"), ("InactiveBed", "{{C|吊床}}似乎无法正常使用。"),
            ("Hang", "你得先挂好{{C|吊床}}。"), ("OutOfReachBed", "你够不到{{C|吊床}}。"),
            ("OutOfPhaseBed", "你与{{C|吊床}}不在同一相位。"), ("BrokeBed", "你好像把{{C|吊床}}弄坏了……"),
            ("You cannot do that while sitting.", "坐着时无法这样做。"), ("You cannot do that while flying.", "飞行时无法这样做。"),
            ("You can't go to sleep right now.", "你现在无法入睡。"),
        })
        {
            const string fallback = "Original sleep message";
            Check(SleepInteractionDisplayPatch.Failure(fallback, bed, key) == Expected(render, fallback),
                "The sleep failure template lost its name, color, or fallback: " + key);
        }
        void Popup(string zh, string en)
        {
            string expected = Expected(zh, en);
            Check(feedback.Popups.SequenceEqual(new[] { expected }),
                "Wrong sleep or firefighting popup: " + string.Join(" / ", feedback.Popups) + " / expected " + expected);
            feedback.Popups.Clear();
        }
        var fixture = new Harmony("qud.zh.sleep-fire-fixture");
        void Bind(MethodBase method, string prefix) => fixture.Patch(method,
            prefix: new HarmonyMethod(typeof(QuestPreviewProbe), prefix));
        try
        {
            Bind(AccessTools.Method(typeof(Popup), nameof(XRL.UI.Popup.PickOption)), nameof(SleepMenuFixture));
            Bind(AccessTools.Method(typeof(Popup), nameof(XRL.UI.Popup.ShowYesNo)), nameof(FireRollOfferFixture));
            Bind(AccessTools.Method(typeof(GameObject), nameof(GameObject.ForceApplyEffect)), nameof(SleepApplyFixture));
            feedback.Popups.Clear();
            var self = new Bed { ParentObject = player };
            Check(!self.AttemptSleep(player), "Using the actor as a bed changed the failure result.");
            Popup("你不能在自己身上睡觉。", "You cannot sleep on " + player.itself + ".");
            var packedCaption = new VisiblePartNameFixture { ParentObject = furniture, Display = "{{C|帐篷吊床〔本轮〕}}" };
            if (chinese)
                furniture.AddPart(packedCaption, DoRegistration: false);
            furniture.Physics._CurrentCell = null;
            Check(!bed.AttemptSleep(player), "A packed bed became usable.");
            Popup("你得先铺好{{C|帐篷吊床}}。", furniture.T() + " must be laid out before you can do that.");
            if (chinese)
                furniture.RemovePart(packedCaption);
            furniture.Physics._CurrentCell = player.CurrentCell;
            var hangable = new Hangable { ParentObject = furniture };
            furniture.AddPart(hangable, DoRegistration: false);
            Check(!bed.AttemptSleep(player), "An unhung bed became usable.");
            Popup("你得先挂好{{C|吊床}}。", furniture.T() + " must be hung up before you can do that.");
            furniture.RemovePart(hangable);
            feedback.RejectEvent = "CanApplySleep";
            Check(!bed.AttemptSleep(player), "The stock CanApplySleep gate was bypassed.");
            Popup("你现在无法入睡。", "You can't go to sleep right now.");
            feedback.RejectEvent = null;

            int[] durations = { 150, 375, 600 };
            string[] clocks = durations.Select(turns => Calendar.GetTime((int)(Calendar.TotalTimeTicks + turns) % 1200)).ToArray();
            Check(!chinese || clocks.All(clock => Regex.IsMatch(clock, @"[\u3400-\u9fff]")), "The stock calendar supplied an English sleep time.");
            string[] choices = clocks.Select(clock => Expected("睡到 " + NativeParameterReplacers.StripRoundMarks(clock), "Until " + clock)).ToArray();
            foreach (int choice in new[] { -1, 0, 1, 2 })
            {
                sleepDisplay = (choice, null, null, false, null);
                bed.AttemptSleep(player, out bool slept, out bool moveFailed, out bool broke);
                Check(slept == (choice >= 0) && !moveFailed && !broke && sleepDisplay.CanCancel
                    && sleepDisplay.Title == Expected("你想睡多久？", SleepInteractionDisplayPatch.Heading)
                    && sleepDisplay.Options.SequenceEqual(choices),
                    "The native sleep option or its original result changed: " + sleepDisplay.Title);
                Check(choice < 0 ? sleepDisplay.Applied == null : sleepDisplay.Applied?.Duration == durations[choice]
                    && sleepDisplay.Applied.AsleepOn == furniture && sleepDisplay.Applied.Voluntary,
                    "The original sleep duration or source changed.");
            }

            bool Extinguish(GameObject on) => (bool)fire.Invoke(null, new object[] { player, on, 0, false, false });
            target.Effects.Add(new Flying { Object = target, Duration = 1 });
            Check(!Extinguish(target), "An airborne target became reachable.");
            Popup("你够不到{{Y|旅伴}}！", "You cannot reach " + target.the + target.ShortDisplayName + "!");
            target.Effects.Clear();
            Check(!Extinguish(target), "An actor without hands could pat a target.");
            Popup("你没有手，无法拍灭火焰！", "You have no hands to beat at the flames with!");
            player.Effects.Add(new Flying { Object = player, Duration = 1 });
            Check(!Extinguish(player), "An actor without hands could roll while flying.");
            Popup("你没有手，无法拍灭火焰，而且你正在飞行，无法就地打滚！",
                "You have no hands to beat at the flames with, and cannot roll on the ground because you are flying!");
            player.Effects.Clear();
            player.SetIntProperty("Nullphase", 1);
            Check(!Extinguish(player), "An actor without hands could roll while out of phase.");
            Popup("你没有手，无法拍灭火焰，而且你处于相位之外，无法就地打滚！",
                "You have no hands to beat at the flames with, and cannot roll on the ground because you are phased out!");
            player.RemoveIntProperty("Nullphase");
            Check(!Extinguish(player) && !player.HasEffect<Prone>() && stepOutput.Count == 0,
                "Declining to roll changed the actor or emitted a firefighting log.");
            Popup("你没有手，无法拍灭火焰。要在地上打滚试着灭火吗？", FirefightingAlertDisplayPatch.RollOffer);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            sleepDisplay = default;
        }
        System.Console.WriteLine("Sleep interaction and firefighting warnings: stock branches, menu options, names, and durations passed in " + (chinese ? "zh" : "en"));
    }

    private static void VerifyRecoveryNotices(bool chinese, GameObject player, GameObject companion, GameObject held)
    {
        var patch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.RecoveryNoticePatch");
        if (patch == null)
            return;
        var health = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Heal),
            new[] { typeof(int), typeof(bool), typeof(bool), typeof(bool) });
        var start = AccessTools.DeclaredMethod(typeof(Bleeding), nameof(Bleeding.StartMessage));
        var stop = AccessTools.DeclaredMethod(typeof(Bleeding), nameof(Bleeding.StopMessage));
        var route = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.NarrativeRoutePatch");
        var encode = AccessTools.DeclaredMethod(route, "Encode");
        var render = AccessTools.DeclaredMethod(patch, "Health");
        Check(PatchProcessor.GetCurrentInstructions(health).Count(op => op.Calls(render)) == 2
            && PatchProcessor.GetCurrentInstructions(start).Count(op => op.Calls(encode)) == 2
            && PatchProcessor.GetCurrentInstructions(stop).Count(op => op.Calls(encode)) == 1
            && PatchProcessor.GetCurrentInstructions(stop).Count(op => op.Calls(AccessTools.DeclaredMethod(patch, "OtherWound"))) == 1,
            "A recovery or bleeding clause did not bind to its original sink.");

        string Mark(string localized, string stock) => chinese ? localized + StatusMark : stock;
        held.Render.DisplayName = chinese ? "{{C|水囊〔本轮〕}}" : "{{C|waterskin}}";
        companion.Render.DisplayName = chinese ? "{{Y|旅伴}}" : "{{Y|Companion}}";
        if (chinese)
        {
            foreach (var (alias, cleanup) in new[] { ("actor", ""), ("actor", "|reviewZhWithoutMark"), ("device", ""),
                ("subject", ""), ("subject", "|reviewZhWithoutMark"), ("reclaimer", "") })
            {
                string Subject(GameObject item) => ("=" + alias + ".exactLegacyMessageSubject:reviewZh" + cleanup + "=")
                    .StartReplace().SetArgument(alias, item).ToString();
                Check(Subject(player) == "你" && Subject(companion) == "{{Y|旅伴}}", "Wrong legacy player or witness subject: " + alias);
                held.Physics.InInventory = player;
                Check(Subject(held) == "你的{{C|水囊}}", "Wrong legacy player ownership: " + Subject(held));
                held.Physics.InInventory = companion;
                Check(Subject(held) == "{{Y|旅伴}}的{{C|水囊}}", "Wrong legacy witness ownership: " + Subject(held));
            }
        }

        const string self = "=subject.Does:beat= at the flames with =subject.its= =hands.name=!";
        const string other = "=subject.Does:beat= at the flames on =object.the.name= with =subject.its= =hands.name=!";
        string Fire(string scope, string key) => XRL.Language.Strings._T(scope, key).SetSubject(player).SetObject(companion)
            .AddNoun("hands", "hands").ToString();
        string patSelf = Fire("Firefighting On Self", self);
        string patOther = Fire("Firefighting On Other", other);
        var nativeFire = PatchProcessor.GetCurrentInstructions(AccessTools.DeclaredMethod(typeof(Firefighting), "AttemptFirefightingCore"));
        Check(nativeFire.Count(op => op.LoadsConstant("Firefighting On Self") || op.LoadsConstant("Firefighting On Other")) == 4
            && nativeFire.Count(op => op.operand is MethodInfo method && method.DeclaringType == route
                && method.Name.StartsWith("Encode", StringComparison.Ordinal)) == 4,
            "The previously covered roll, dodge and phase branches or the stock patting templates moved.");
        Check(chinese ? patSelf == "你用双手拍打自己身上的火焰！" + StatusMark
                && patOther == "你用双手拍打{{Y|旅伴}}身上的火焰！" + StatusMark
            : patSelf.Contains("your hands") && patOther.Contains("Companion") && patOther.Contains("your hands"),
            "Native firefighting lost its original hands or target: " + patSelf + " / " + patOther);

        var hitpoints = new Statistic(new StatisticBlueprint { Name = "Hitpoints", Minimum = 0, Maximum = 100 }) {
            Owner = player, Name = "Hitpoints", BaseValue = 20, Penalty = 6,
        };
        player.Statistics["Hitpoints"] = hitpoints;
        foreach (var (amount, message, visible, expected) in new[] { (1, true, true, "You heal for 1 hit point."),
            (2, true, true, "You heal for 2 hit points."), (2, true, false, (string)null), (1, false, true, null) })
        {
            stepOutput.Clear();
            feedback.Visible = visible;
            int before = hitpoints.Value;
            Check(player.Heal(amount, Message: message) == amount && hitpoints.Value == before + amount,
                "Recovery changed the original hitpoint delta.");
            string actual = stepOutput.Count == 0 ? null : stepOutput.Single().Message;
            Check(actual == (expected == null ? null : Mark("你恢复了 " + amount + " 点生命值。", expected)),
                "Original healing visibility or grammar changed: " + actual);
        }
        const string legacyLoss = "You lose-2 hit points.";
        Check((string)render.Invoke(null, new object[] { legacyLoss, "You lose", -2 }) ==
            Mark("你失去了 2 点生命值。", legacyLoss), "The other original health branch changed sign or wording.");

        feedback.Visible = true;
        foreach (bool multiple in new[] { false, true })
        {
            player.Effects.Clear();
            var bleed = new Bleeding { Object = player };
            if (multiple)
                player.Effects.Add(new Bleeding { Object = player });
            stepOutput.Clear();
            bleed.StartMessage(player);
            bleed.StopMessage(player);
            string[] expected = {
                Mark(multiple ? "你又有一处伤口开始流血了！" : "你开始流血了！",
                    multiple ? "You begin bleeding from another wound!" : "You begin bleeding!"),
                Mark(multiple ? "你有一处伤口不再流血了。" : "你不再流血了。",
                    multiple ? "One of your wounds stops bleeding." : "You stop bleeding."),
            };
            string Plain(string text) => ColorUtility.StripFormatting(text);
            Check(stepOutput.Count == 2 && stepOutput.Select(row => Plain(row.Message)).SequenceEqual(expected),
                "Ordinary bleeding changed the original number, wound status or message order: " + string.Join(", ", stepOutput));
        }
        player.Effects.Clear();
        stepOutput.Clear();
        feedback.Actor = companion;
        var leak = new Bleeding { Object = companion, DisplayName = chinese ? "{{G|泄漏}}" : "{{G|leaking}}" };
        feedback.Visible = false;
        leak.StartMessage(companion);
        Check(stepOutput.Count == 0, "The new wound text exposed an invisible actor.");
        feedback.Visible = true;
        leak.StartMessage(companion);
        Check(stepOutput.Count == 1 && ColorUtility.StripFormatting(stepOutput[0].Message)
            == Mark("旅伴开始泄漏了！", "Companion begins leaking!"), "The original other-actor loss display was wrong: " + string.Join(", ", stepOutput));
        stepOutput.Clear();
        System.Console.WriteLine("Recovery: six legacy subject forms, two native firefighting templates, four stock healing cases, signed loss, and six bleeding cases.");
    }

    private static int nasalFaces;

    private static bool BleedingFaceCount(string Type, ref int __result)
    {
        if (Type != "Face")
            return true;
        __result = nasalFaces;
        return false;
    }

    private static void VerifyNosebleedNotices(bool chinese, GameObject player, GameObject witness)
    {
        var fixture = new Harmony("qud.zh.nosebleed.fixture");
        var count = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.GetBodyPartCount), new[] { typeof(string) });
        fixture.Patch(count, prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(BleedingFaceCount))));
        try
        {
            foreach (var actor in new[] { player, witness })
            foreach (bool multiple in new[] { true, false })
            foreach (bool another in new[] { true, false })
            {
                nasalFaces = multiple ? 2 : 1;
                feedback = new StatusFeedbackFixture { Actor = actor, Visible = true, PopupLogs = true };
                stepOutput.Clear();
                actor.Effects.Clear();
                if (another)
                    actor.Effects.Add(new Nosebleed { Object = actor });
                const string loss = "oozing";
                var effect = new Nosebleed { Object = actor, CirculatoryLossTerm = chinese && actor == witness ? "正在渗漏" : loss,
                    StartMessageUsePopup = true, StopMessageUsePopup = true };
                effect.StartMessage(actor);
                effect.StopMessage(actor);
                string natural = (actor == player ? "你" : "旅伴") + "的" + (multiple ? "几个鼻子" : "鼻子");
                string original = ColorUtility.StripFormatting(actor.Poss(multiple ? "noses" : "nose").Capitalize());
                string[] expected = chinese ? new[] {
                    natural + (another ? "渗液加重了。" : "开始渗液了。") + StatusMark,
                    natural + (another ? "渗液减轻了。" : "不再渗液了。") + StatusMark,
                } : new[] {
                    original + (multiple ? " begin " : " begins ") + loss + (another ? " more heavily." : "."),
                    original + (multiple ? " stop " : " stops ") + loss + (another ? " quite so heavily." : "."),
                };
                Check(stepOutput.Select(entry => entry.Channel).SequenceEqual(new[] { "log", "log" })
                    && stepOutput.Select(entry => ColorUtility.StripFormatting(entry.Message)).SequenceEqual(expected)
                    && feedback.Popups.Count == 0, "Nasal feedback changed original order, channel or clause: " + string.Join(" / ", stepOutput));
                if (actor == witness)
                {
                    feedback.Visible = false;
                    stepOutput.Clear();
                    effect.StartMessage(actor);
                    effect.StopMessage(actor);
                    Check(stepOutput.Count == 0, "Nasal feedback exposed an invisible witness.");
                }
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            player.Effects.Clear();
            witness.Effects.Clear();
            stepOutput.Clear();
        }
        System.Console.WriteLine("Nasal feedback: all eight stock callbacks, player and witness, visibility and original log-only behavior.");
    }

    private static string tacticsGate;
    private static int tacticsDistance;
    private static string tacticsPicker;
    private static Cell tacticsOrigin;
    private static GameObject tacticsTarget;
    private static GameObject tacticsBlocker;

    private static bool TacticsGate(MethodBase __originalMethod, ref bool __result)
    {
        __result = tacticsGate == __originalMethod.Name;
        return false;
    }

    private static bool TacticsLine(string Label, ref List<Cell> __result)
    {
        tacticsPicker = Label;
        __result = tacticsGate == "cancel" ? null : Enumerable.Repeat(tacticsOrigin, tacticsDistance + 2).ToList();
        return false;
    }

    private static bool TacticsFlightTarget(bool IgnoreFlight, ref GameObject __result)
    {
        __result = IgnoreFlight && tacticsGate == "flying target" ? tacticsTarget : null;
        return false;
    }

    private static bool TacticsDirection(string Label, ref string __result)
    {
        tacticsPicker = Label;
        __result = "E";
        return false;
    }

    private static bool TacticsSolid(GameObject __instance, ref bool __result)
    {
        __result = tacticsGate == "solid" && __instance == tacticsBlocker;
        return false;
    }

    private static bool TacticsRooted(GameObject Object, ref bool __result)
    {
        __result = tacticsGate == "rooted" && Object == tacticsBlocker;
        return false;
    }

    private static bool RejectUnexpectedJukeMove()
        => throw new InvalidOperationException("A juke refusal reached movement with the " + tacticsGate + " fixture.");

    private static void VerifyTacticsFailures(bool chinese, GameObject player, GameObject blocker, GameObject other)
    {
        var fixture = new Harmony("qud.zh.tactics.failure.fixture");
        void Prefix(MethodBase method, string name) => fixture.Patch(method,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), name)) { priority = Priority.First });
        tacticsOrigin = player.CurrentCell;
        tacticsTarget = other;
        tacticsBlocker = blocker;
        var destination = tacticsOrigin.GetCellFromDirection("E", BuiltOnly: false);
        blocker.Render.DisplayName = chinese ? "{{R|咬颚兽〔本轮〕}}" : "{{R|snapjaw}}";
        other.Render.DisplayName = chinese ? "{{G|盐背龟}}" : "{{G|saltback}}";
        blocker.RemoveIntProperty("ProperNoun");
        other.RemoveIntProperty("ProperNoun");
        int energy = player.Energy.BaseValue;
        try
        {
            Prefix(AccessTools.Method(typeof(Popup), nameof(Popup.ShowFail)), nameof(CaptureConversationFailure));
            Prefix(AccessTools.PropertyGetter(typeof(GameObject), nameof(GameObject.IsFlying)), nameof(TacticsGate));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.IsOverburdened)), nameof(TacticsGate));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.AreViableHostilesAdjacent)), nameof(TacticsGate));
            Prefix(AccessTools.Method(typeof(IComponent<GameObject>), "PickLine"), nameof(TacticsLine));
            Prefix(AccessTools.Method(typeof(Cell), nameof(Cell.GetCombatTarget)), nameof(TacticsFlightTarget));
            var ability = new Tactics_Charge { ParentObject = player };
            foreach (var (gate, distance, modifier, zh, en) in new[] {
                ("get_IsFlying", 3, 0, "飞行时无法冲锋。", "You cannot charge while flying."),
                ("IsOverburdened", 3, 0, "负重过多时无法冲锋。", "You cannot charge while overburdened."),
                ("minimum", 1, 0, "你至少要冲锋2格。", "You must charge at least two spaces."),
                ("maximum", 2, -2, "冲锋距离不能超过1格。", "You can't charge more than one space."),
                ("maximum", 13, 9, "冲锋距离不能超过12格。", "You can't charge more than twelve spaces."),
                ("AreViableHostilesAdjacent", 3, 0, "贴身交战时无法冲锋。", "You cannot charge while in melee combat."),
                ("flying target", 3, 0, "无法向飞行中的目标冲锋。", "You cannot charge a flying target."),
                ("empty", 3, 0, "必须选定目标才能冲锋！", "You must charge at a target!"),
                ("cancel", 0, 0, null, null),
            })
            {
                tacticsGate = gate;
                tacticsDistance = distance;
                player.SetIntProperty("ChargeRangeModifier", modifier);
                lastPopup = null;
                tacticsPicker = null;
                Check(!ability.PerformCharge() && player.CurrentCell == tacticsOrigin && player.Energy.BaseValue == energy
                    && lastPopup == (chinese && zh != null ? zh + StatusMark : en),
                    "A stock charge refusal or cancel changed the result, location or wording: " + gate + " / " + lastPopup);
                Check(tacticsPicker == (gate is "get_IsFlying" or "IsOverburdened" ? null : chinese ? "冲锋" + StatusMark : "Charge"),
                    "The charge title was changed at the wrong producer: " + tacticsPicker);
            }

            Prefix(AccessTools.Method(typeof(IComponent<GameObject>), "PickDirectionS", new[] { typeof(string), typeof(GameObject) }), nameof(TacticsDirection));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.ConsiderSolidFor)), nameof(TacticsSolid));
            Prefix(AccessTools.Method(typeof(IsRootedInPlaceEvent), nameof(IsRootedInPlaceEvent.Check), new[] { typeof(GameObject) }), nameof(TacticsRooted));
            var jukeHandler = AccessTools.DeclaredMethod(typeof(Tactics_Juke), nameof(Tactics_Juke.HandleEvent), new[] { typeof(CommandEvent) });
            var move = PatchProcessor.GetOriginalInstructions(jukeHandler).Select(op => op.operand).OfType<MethodInfo>()
                .Single(method => method.DeclaringType == typeof(GameObject) && method.Name == nameof(GameObject.Move));
            Prefix(move, nameof(RejectUnexpectedJukeMove));
            blocker.AddPart(blocker.Physics, DoRegistration: false);
            other.AddPart(other.Physics, DoRegistration: false);
            blocker.Flags |= 2;
            other.Flags |= 2;
            destination.Objects.Add(blocker);
            destination.Objects.Add(other);
            var juke = new Tactics_Juke { ParentObject = player };
            foreach (var (gate, zh, en) in new[] {
                ("solid", "你无法用变向步闪入{{R|咬颚兽}}所在的位置。", "You cannot juke into " + blocker.t() + "."),
                ("rooted", "你无法用变向步移开{{R|咬颚兽}}。", "You cannot juke " + blocker.t() + " out of your way."),
                ("occupied", "你无法用变向步同时移开{{G|盐背龟}}和{{R|咬颚兽}}。",
                    "You cannot juke both " + other.t() + " and " + blocker.t() + " out of your way."),
            })
            {
                tacticsGate = gate;
                lastPopup = null;
                tacticsPicker = null;
                Check(!juke.HandleEvent(new CommandEvent { Command = Tactics_Juke.COMMAND_NAME })
                    && player.CurrentCell == tacticsOrigin && player.Energy.BaseValue == energy
                    && lastPopup == (chinese ? zh + StatusMark : en)
                    && tacticsPicker == (chinese ? "往哪个方向闪避？" + StatusMark : "Juke where?"),
                    "A juke blocker changed result, entity order, marker or original word choice: " + gate + " / " + lastPopup);
            }
            var entry = new ActivatedAbilityEntry { Command = Tactics_Juke.COMMAND_NAME, DisplayName = "Juke" };
            Check(AbilityStatusText.AbilityName(entry) == (chinese ? "闪避" : "Juke") && entry.DisplayName == "Juke",
                "The existing juke ability label or its underlying name changed.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            destination.Objects.Remove(blocker);
            destination.Objects.Remove(other);
            player.RemoveIntProperty("ChargeRangeModifier");
            tacticsGate = null;
            tacticsPicker = null;
            tacticsOrigin = null;
            tacticsTarget = tacticsBlocker = null;
            lastPopup = null;
        }
        Console.WriteLine("Tactics failures: seven stock charge refusals, range plural forms, cancellation, and the three original juke blocker cases.");
    }

    private static (string Raw, string Display, GameObject Victim, bool Threat) drainAlert;

    private static bool RecordedDrainAlert(string Because, GameObject IndicateObject, bool IsThreat)
    {
        drainAlert = (Because, ThreatNoticeText.DisplayCause(Because), IndicateObject, IsThreat);
        return false;
    }

    private static bool AudibleDrainWitness(ref bool __result)
    {
        __result = true;
        return false;
    }

    private static void VerifyDrainAndSubmersion(bool chinese, GameObject player, GameObject companion, GameObject drainer)
    {
        var fixture = new Harmony("qud.zh.drain.submersion.fixture");
        var oldZoneManager = The.Game.ZoneManager;
        void Capture(MethodBase method, string mine) => fixture.Patch(method,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), mine)) { priority = Priority.First });
        try
        {
            The.Game.ZoneManager = new ZoneManager { ActiveZone = player.CurrentZone };
            Capture(AccessTools.Method(typeof(Popup), nameof(Popup.ShowFail)), nameof(CaptureConversationFailure));
            Capture(AccessTools.Method(typeof(AutoAct), nameof(AutoAct.Interrupt),
                new[] { typeof(string), typeof(Cell), typeof(GameObject), typeof(bool) }), nameof(RecordedDrainAlert));
            Capture(AccessTools.Method(typeof(GameObject), nameof(GameObject.IsAudible)), nameof(AudibleDrainWitness));
            companion.Brain.PartyLeader = player;
            drainer.Render.DisplayName = chinese ? "{{R|镜巫〔本轮〕}}" : "{{R|mirror mage}}";
            foreach (var actor in new[] { player, companion, drainer })
            {
                actor.Flags |= 2;
                actor.IsOrganic = true;
                foreach (var (key, amount) in new[] { ("Hitpoints", 100), ("MA", 50), ("Ego", 16), ("Willpower", 16) })
                    actor.Statistics[key] = new Statistic(new StatisticBlueprint { Name = key, Minimum = 0 }) { Owner = actor, _Value = amount };
            }
            string Tagged(string translated, string original) => chinese ? translated + StatusMark : original;
            var injury = new XRL.World.Effects.LifeDrain { Object = companion, Drainer = drainer, Duration = 5, Level = 1, Damage = "2" };
            Check(AbilityStatusText.EffectName(injury) == Tagged("遭汲取", "syphoned") && injury.DisplayName == "syphoned",
                "The life-drain display overwrote the internal effect name.");
            feedback = new StatusFeedbackFixture { Actor = companion, Visible = false };
            drainAlert = default;
            Check(injury.Apply(companion) && injury.Drainer == drainer && drainAlert.Raw == "you hear a cry of distress from " + companion.t()
                && drainAlert.Display == (chinese ? "你听见{{Y|旅伴}}发出一声惨叫" : drainAlert.Raw)
                && drainAlert.Victim == companion && drainAlert.Threat,
                "Life drain changed its audible companion gate, target or raw interrupter: " + drainAlert);
            feedback.Visible = true;
            drainAlert = default;
            feedback.Particles.Clear();
            Check(injury.Apply(companion) && feedback.Particles.Single().Text == Tagged("*已建立联系*", "*bonded*")
                && drainAlert.Raw == null && drainAlert.Victim == companion && drainAlert.Threat,
                "Life-drain connection caption or visible interruption changed.");

            foreach (var (attacker, target, translated, english, color) in new[] {
                (player, companion, "{{Y|旅伴}}抵抗住了你的生命汲取！", companion.Does("resist") + " your life drain!", "r"),
                (drainer, player, "你抵抗住了{{R|镜巫}}的生命汲取！", "You resist " + drainer.poss("life drain") + "!", "g"),
                (drainer, companion, null, null, null),
            })
            {
                injury.Object = target;
                injury.Drainer = attacker;
                stepOutput.Clear();
                Check(injury.HandleEvent(EndTurnEvent.Instance) && target.hitpoints == 100 && attacker.hitpoints == 100,
                    "A resisted life drain changed hitpoints or duration.");
                Check(translated == null ? stepOutput.Count == 0
                    : stepOutput.Count == 1 && stepOutput[0].Message == Tagged(translated, english) && lastStepLogColor == color,
                    "The life-drain resistance changed actor, color, possessive or visibility: " + string.Join(" / ", stepOutput));
            }

            var submerged = new Submerged { Object = player };
            Check(AbilityStatusText.EffectName(submerged) == Tagged("{{B|潜入水下}}", "{{B|submerged}}")
                && submerged.DisplayName == "{{B|submerged}}", "Submersion lost its original display color or state value.");
            foreach (string key in new[] { "BeginAttack", "CanFireMissileWeapon", "CanChangeBodyPosition", "CanMoveExtremities" })
            {
                lastPopup = null;
                Check(!submerged.FireEvent(Event.New(key).SetFlag("ShowMessage", true))
                    && lastPopup == Tagged("潜水时无法这样做。", "You cannot do that while submerged.") && submerged.Duration == 1,
                    "The original submerged denial was wrong for " + key + ": " + lastPopup);
            }
            foreach (bool show in new[] { true, false })
            {
                lastPopup = null;
                Check(!submerged.HandleEvent(new CanChangeMovementModeEvent { Object = player, To = "Charging", ShowMessage = show })
                    && lastPopup == (show ? Tagged("潜水时无法这样做。", "You cannot do that while submerged.") : null),
                    "A submerged movement-mode check changed its message flag.");
            }
            lastPopup = null;
            Check(submerged.HandleEvent(new CanChangeMovementModeEvent { Object = player, To = "Wading", ShowMessage = true })
                && submerged.HandleEvent(new CanChangeMovementModeEvent { Object = player, To = "Standing", ShowMessage = true, Involuntary = true })
                && lastPopup == null, "The submerged rule started blocking allowed movement.");
            var entry = new ActivatedAbilityEntry { Command = "CommandEndSubmerged", DisplayName = "Surface" };
            Check(AbilityStatusText.AbilityName(entry) == (chinese ? "上浮" : "Surface") && entry.DisplayName == "Surface",
                "The existing submerged ending ability did not render its original command.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            The.Game.ZoneManager = oldZoneManager;
            drainAlert = default;
            stepOutput.Clear();
            lastPopup = null;
        }
        Console.WriteLine("Drain and submersion: stock link captions, audible ally interruption, two resistance perspectives, and submerged denial gates.");
    }

    private static void VerifyWindup(bool chinese, GameObject player, GameObject witness, GameObject device)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.windup.fixture");
        fixture.Patch(AccessTools.DeclaredMethod(typeof(IActivePart), nameof(IActivePart.GetActivePartStatus)),
            prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), nameof(PoweredFixtureStatus))) { priority = Priority.First });
        var wind = new Windup { ParentObject = device };
        device.Render.DisplayName = chinese ? "{{Y|按摩椅}}〔本轮〕" : "{{Y|chair}}";
        var clockwork = new Clockwork { ParentObject = device, MaxCharge = 1, ChargeRate = 1 };
        device.AddPart(clockwork, DoRegistration: false);
        poweredFixture = wind;
        try
        {
            int consumed = device.ChargeAvailable(wind.ChargeRate, 0L);
            int charged = clockwork.Charge;
            Check(charged == 1, "The stock clockwork fixture did not accept charge.");
            foreach (string verb in new[] { null, "push" })
            foreach (bool operational in new[] { false, true })
            foreach (var (actor, visible) in new[] { (player, true), (witness, true), (witness, false) })
            {
                stepOutput.Clear();
                feedback = new StatusFeedbackFixture { Actor = actor, Visible = visible, PopupLogs = true };
                actor.Energy.BaseValue = 1000;
                clockwork.Charge = 0;
                wind.ActionVerb = verb;
                wind.LastWindDidAnything = false;
                poweredStatus = operational ? ActivePartStatus.Operational : ActivePartStatus.SwitchedOff;
                bool own = actor == player;
                string name = own ? device.t() : device.an();
                string stockVerb = verb ?? "wind";
                string stock = operational
                    ? (own ? "You " + stockVerb : actor.Does(stockVerb)) + " " + name + "."
                    : (own ? "You try" : actor.Does("try")) + " to " + stockVerb + " " + name + ", but " + device.itis + " unresponsive.";
                string subject = own ? "你" : NativeParameterName(witness);
                string localized = verb == null
                    ? operational ? "给按摩椅上了发条。" : "试着给按摩椅上发条，但设备毫无反应。"
                    : operational ? "对按摩椅执行了「推动」。" : "试着对按摩椅执行「推动」，但设备毫无反应。";
                var action = new InventoryActionEvent { Actor = actor, Item = device, Command = "WindUp" };
                wind.HandleEvent(action);
                string[] output = (own ? feedback.Popups : stepOutput.Where(row => row.Channel == "log").Select(row => row.Message))
                    .ToArray();
                Check(output.Length == (visible ? 1 : 0) && (own ? stepOutput.Count == 0 : feedback.Popups.Count == 0),
                    "Windup changed speaker visibility or output channel: " + string.Join(", ", output));
                if (visible)
                    Check(ColorUtility.StripFormatting(output[0]) == (chinese ? subject + localized + StatusMark : ColorUtility.StripFormatting(stock))
                        && output[0].Contains("{{Y|"), "Wrong stock windup wording or color: " + output[0]);
                Check(clockwork.Charge == (operational ? charged : 0) && wind.LastWindDidAnything == (operational && consumed > 0)
                    && action.InterfaceExitRequested() == operational
                    && (operational ? actor.Energy.BaseValue < 1000 : actor.Energy.BaseValue == 1000),
                    $"Wrong Windup state for {verb ?? "default"}, operational={operational}, player={own}, visible={visible}: "
                    + $"charge={clockwork.Charge}, wound={wind.LastWindDidAnything}, energy={actor.Energy.BaseValue}.");
            }
            stepOutput.Clear();
            feedback = new StatusFeedbackFixture { Actor = player, Visible = true, PopupLogs = true };
            wind.ActionVerb = "shimmy";
            poweredStatus = ActivePartStatus.Operational;
            clockwork.Charge = clockwork.MaxCharge;
            wind.HandleEvent(new InventoryActionEvent { Actor = player, Item = device, Command = "WindUp" });
            Check(!wind.LastWindDidAnything && clockwork.Charge == clockwork.MaxCharge && feedback.Popups.Single().Contains("shimmy"),
                "The unknown verb lost fallback or a full clockwork was marked as charged.");
        }
        finally
        {
            poweredFixture = null;
            fixture.UnpatchAll(fixture.Id);
        }
        System.Console.WriteLine("Windup: stock default and configured success/failure, popup and witness log, hidden actor, charge, energy, and unknown verb fallback.");
    }

    private static bool holographicUsesNativeEmit;

    private static void VerifyHolographicBleeding(bool chinese, GameObject player, GameObject companion)
    {
        var start = AccessTools.DeclaredMethod(typeof(HolographicBleeding), nameof(HolographicBleeding.StartMessage));
        var stop = AccessTools.DeclaredMethod(typeof(HolographicBleeding), nameof(HolographicBleeding.StopMessage));
        var encode = AccessTools.DeclaredMethod(typeof(HallelujahJeff.QudZhWorkshopProbe.NarrativeRoutePatch), "Encode");
        Check(PatchProcessor.GetCurrentInstructions(start).Count(op => op.Calls(encode)) == 4
            && PatchProcessor.GetCurrentInstructions(stop).Count(op => op.Calls(encode)) == 6, "A stock holographic wound route is unbound.");
        string Plain(string text) => ColorUtility.StripFormatting(text);
        companion.Render.DisplayName = chinese ? "{{Y|旅伴}}" : "{{Y|Companion}}";
        foreach (bool isPlayer in new[] { true, false })
        foreach (bool many in new[] { true, false })
        foreach (bool alternate in new[] { true, false })
        {
            var subject = isPlayer ? player : companion;
            feedback.Actor = subject;
            feedback.Visible = true;
            subject.Effects.Clear();
            if (many)
                subject.Effects.Add(new Bleeding { Object = subject });
            if (isPlayer)
                subject.SetIntProperty("Analgesia", alternate ? 1 : 0);
            else
                feedback.Visible = !alternate;
            var holo = new HolographicBleeding { Object = subject };
            stepOutput.Clear();
            holographicUsesNativeEmit = true;
            try
            {
                holo.StartMessage(subject);
            }
            finally
            {
                holographicUsesNativeEmit = false;
            }
            holo.StopMessage(subject);
            if (!feedback.Visible)
            {
                Check(stepOutput.Count == 0, "An invisible holographic wound emitted a log.");
                continue;
            }
            string[] expected;
            if (chinese && isPlayer)
                expected = new[] {
                    many ? "你又有一处伤口开始流血了！" : "你开始流血了！",
                    many ? "你的另一处伤口也开始流血了！" : "你开始流血了！",
                    "你意识到" + (many ? "有一处" : "") + "伤口只是幻觉"
                        + (alternate ? "。" : many ? "，那里的痛感突然消失了。" : "，痛感突然消失了。"),
                };
            else if (chinese)
                expected = new[] {
                    many ? "旅伴似乎又有一处伤口开始流血了。" : "旅伴似乎开始流血了。",
                    many ? "旅伴的另一处伤口似乎也开始流血了。" : "旅伴看起来开始流血了。",
                    many ? "旅伴似乎没再流血得那么厉害了。" : "旅伴似乎已经不再流血了。",
                };
            else if (isPlayer)
            {
                string begin = many ? "You begin bleeding from another wound!" : "You begin bleeding!";
                expected = new[] { begin, begin, "You realize " + (many ? "one of your wounds is an illusion" : "your wound is an illusion")
                    + (alternate ? "." : many ? ", and the pain from it suddenly stops." : ", and the pain suddenly stops.") };
            }
            else
            {
                string begin = "Companion begins acting like " + companion.itis + " bleeding" + (many ? " from another wound." : ".");
                expected = new[] { begin, begin, "Companion stops acting like " + companion.itis + " bleeding" + (many ? " so much." : ".") };
            }
            Check(stepOutput.Select(row => Plain(row.Message)).SequenceEqual(expected),
                "Holographic wound wording, visibility or emission order changed: " + string.Join(", ", stepOutput)
                + " / " + string.Join(", ", expected));
        }
        player.RemoveIntProperty("Analgesia");
        player.Effects.Clear();
        companion.Effects.Clear();
        feedback.Visible = true;
        stepOutput.Clear();
        System.Console.WriteLine("Holographic wounds: eight original cases with start/stop order, visibility and analgesia.");
    }

    private static bool rejectShieldWallNotice;

    private static bool AcceptShieldWall(GameObject __instance, Event E, ref bool __result)
    {
        if (__instance != feedback?.Actor || E.ID != "ApplyShieldWall")
            return true;
        __result = !rejectShieldWallNotice;
        return false;
    }

    private static void VerifyArchivedShieldWall(bool chinese, GameObject player, GameObject companion)
    {
        var fixture = new Harmony("qudzh.verify.shield-wall");
        var earlier = feedback;
        try
        {
            fixture.Patch(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.FireEvent), new[] { typeof(Event) }),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(AcceptShieldWall)));
            var shield = CookbookObject("Shield wall fixture", chinese ? "{{C|圆盾}}" : "{{C|round shield}}");
            shield.Physics = new Physics { ParentObject = shield };
            foreach (var (owner, withShield, visible, veto, duplicate) in new[] {
                (player, true, true, false, false), (player, false, true, false, false),
                (companion, true, true, false, false), (companion, false, true, false, false),
                (companion, true, false, false, false), (companion, false, false, false, false),
                (player, true, true, true, false), (player, true, true, false, true),
            })
            {
                feedback = new StatusFeedbackFixture { Actor = owner, Visible = visible };
                rejectShieldWallNotice = veto;
                var priorWall = duplicate ? new ShieldWall { Object = owner } : null;
                if (priorWall != null)
                    owner.Effects.Add(priorWall);
                stepOutput.Clear();
                var effect = new ShieldWall(4, withShield ? shield : null) { Object = owner };
                Check(effect.Apply(owner) == (!veto && !duplicate) && effect.Duration == 4, "The shield wall changed the original eligibility or duration.");
                if (!visible || veto || duplicate)
                    Check(stepOutput.Count == 0, "A hidden, blocked or existing formation emitted its announcement.");
                else
                {
                    string subject = owner == player ? "你" : "旅伴";
                    string ownership = owner == player ? "你的" : "其";
                    string localized = subject + (withShield ? "举起了" + ownership + "圆盾，结成盾墙！" : "举盾结成了盾墙！");
                    Check(stepOutput.Count == 1, $"Expected one shield wall announcement for {owner.Render.DisplayName}, named shield {withShield}: "
                        + string.Join(", ", stepOutput));
                    string shown = NativeParameterReplacers.StripRoundMarks(ColorUtility.StripFormatting(stepOutput[0].Message));
                    Check(stepOutput[0].Channel == "log" && (chinese ? shown == localized
                        : shown.Contains(owner == player ? "You raise " : "Companion raises ", StringComparison.OrdinalIgnoreCase)
                            && shown.EndsWith("in wall formation!", StringComparison.Ordinal)), "Wrong shield wall announcement: " + stepOutput[0].Message);
                    Check(!withShield || stepOutput[0].Message.Contains(chinese ? "{{C|圆盾}}" : "{{C|round shield}}"), "The raised shield lost its name color.");
                }
                if (priorWall != null)
                    owner.Effects.Remove(priorWall);
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            feedback = earlier;
            rejectShieldWallNotice = false;
            stepOutput.Clear();
        }
        Console.WriteLine("Archived shield wall: original named and unnamed shields, both subjects, visibility, veto and duplicate gates.");
    }

    private sealed class BeamDisplayProbe : IDelayedLineMutation
    {
        internal GameObject Beam;
        public override GameObject Projectile => Beam;
        public override string Command => "FixtureBeam";
        public override int GetRange(int Level) => 4;
        public override int GetDelay(int Level) => 1;
        public override int GetCooldown(int Level) => 1;
        public override void FireLine(List<Cell> Path) { }
    }

    private static (Cell Mirror, GameObject Actor, GameObject Source, GameObject Beam, string Verb, bool Passed, int Events) beamFixture;

    private static bool HasBeamMirror(Cell __instance, string EventName, ref bool __result)
    {
        if (EventName != "RefractLight")
            return true;
        __result = __instance == beamFixture.Mirror;
        return false;
    }

    private static bool ReboundBeam(Cell __instance, Event E, ref bool __result)
    {
        if (E.ID != "RefractLight" || __instance != beamFixture.Mirror)
            return true;
        Check(E.GetGameObjectParameter("Projectile") == beamFixture.Beam && E.GetGameObjectParameter("Attacker") == beamFixture.Source
            && E.GetParameter("Cell") == beamFixture.Mirror && E.GetStringParameter("Sound") == "sfx_light_refract",
            "Beam reflection changed a stock event parameter.");
        beamFixture.Events++;
        E.SetParameter("By", beamFixture.Actor);
        E.SetParameter("Direction", 90);
        E.SetParameter("Verb", beamFixture.Verb);
        __result = beamFixture.Passed;
        return false;
    }

    private static void VerifyArchivedReboundBeam(bool chinese, GameObject player, GameObject companion)
    {
        var fixture = new Harmony("qudzh.verify.rebound-beam");
        var old = (feedback, Options.Sound, Stat.Rnd);
        try
        {
            fixture.Patch(AccessTools.DeclaredMethod(typeof(Cell), nameof(Cell.HasObjectWithRegisteredEvent), new[] { typeof(string) }),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(HasBeamMirror)));
            fixture.Patch(AccessTools.DeclaredMethod(typeof(Cell), nameof(Cell.FireEvent), new[] { typeof(Event) }),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(ReboundBeam)));
            Options.Sound = false;
            var zone = new Zone(80, 10) { ZoneID = "JoppaWorld.2.3.1.1.10" };
            var origin = zone.GetCell(77, 4);
            var mirror = zone.GetCell(78, 4);
            var oldTarget = zone.GetCell(78, 5);
            var redirect = zone.GetCell(79, 4);
            var beam = CookbookObject("Beam rebound fixture", chinese ? "{{C|光束}}" : "{{C|beam}}");
            beam.Physics = new Physics { ParentObject = beam };
            var mutation = new BeamDisplayProbe { Beam = beam, ParentObject = player };
            foreach (var (reflector, verb, visible, passed) in new[] {
                (player, "reflect", true, false), (player, (string)null, true, false),
                (companion, "reflect", true, false), (companion, (string)null, true, false),
                (companion, "reflect", false, false), (companion, "reflect", true, true),
            })
            {
                feedback = new StatusFeedbackFixture { Actor = reflector, OtherVisible = beam, Visible = visible };
                stepOutput.Clear();
                Stat.Rnd = new Random(203);
                var reference = new Random(203);
                reference.Next(0, 360);
                var path = new List<Cell> { origin, mirror, oldTarget };
                beamFixture = (mirror, reflector, player, beam, verb, passed, 0);
                mutation.Refract(path);
                Check(path.SequenceEqual(passed ? new[] { origin, mirror, oldTarget } : new[] { origin, redirect })
                    && beamFixture.Events == 1 && Stat.Rnd.Next() == reference.Next(), "The original beam rebound changed path, event count or random draw.");
                if (passed || !visible)
                    Check(stepOutput.Count == 0, "An untriggered or hidden beam rebound emitted a notice.");
                else
                {
                    string localized = (reflector == player ? "你" : "旅伴") + (verb == "reflect" ? "反射" : "折射") + "了光束！";
                    Check(stepOutput.Count == 1, $"Expected one rebound notice for {reflector.Render.DisplayName}, action {verb ?? "refract"}: "
                        + string.Join(", ", stepOutput));
                    string shown = NativeParameterReplacers.StripRoundMarks(ColorUtility.StripFormatting(stepOutput[0].Message));
                    Check(stepOutput[0].Channel == "log" && stepOutput[0].Message.Contains(chinese ? "{{C|光束}}" : "{{C|beam}}")
                        && (chinese ? shown == localized : shown.Contains(verb ?? "refract") && shown.Contains("beam")),
                        "The original beam lost its action, color or projectile: " + stepOutput[0].Message);
                }
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            (feedback, Options.Sound, Stat.Rnd) = old;
            beamFixture = default;
            stepOutput.Clear();
        }
        Console.WriteLine("Archived beam rebound: actual reflection and default refraction, both actors, original path, RNG and visibility.");
    }

    private static void VerifyMovementStatusWarnings(bool chinese, GameObject player, GameObject other)
    {
        foreach (var (effect, blocked, allowed, zh, en) in new (Effect, string, string, string, string)[] {
            (new Grounded(), "Flying", "Walking", "你现在无法飞行。", "You can't fly right now."),
            (new Overburdened(), "Flying", "Walking", "超载时无法飞行。", "You can't fly while overburdened."),
            (new Paralyzed(), "Flying", null, "你麻痹了，无法移动！" + StatusMark, "You are paralyzed!"),
            (new Swimming(), "Walking", "Flying", "游泳时无法这么做。", "You cannot do that while swimming."),
            (new Wading(), "Walking", "Swimming", "涉水时无法这么做。", "You cannot do that while wading."),
        })
        {
            effect.Duration = 3;
            effect.Object = player;
            foreach (bool show in new[] { true, false })
            {
                feedback.Popups.Clear();
                var change = new CanChangeMovementModeEvent { Object = player, To = blocked, ShowMessage = show };
                Check(!effect.HandleEvent(change) && feedback.Popups.SequenceEqual(show ? new[] { chinese ? zh : en } : Array.Empty<string>()),
                    "Movement status changed the original refusal or popup: " + string.Join(" / ", feedback.Popups));
            }
            var pass = new CanChangeMovementModeEvent { Object = player, To = allowed ?? blocked, Involuntary = allowed == null, ShowMessage = true };
            Check(effect.HandleEvent(pass) && feedback.Popups.Count == 0 && effect.Duration == 3,
                "A permitted change to movement mode or duration changed: " + effect.ClassName);
            effect.Object = other;
            var npc = new CanChangeMovementModeEvent { Object = other, To = blocked, ShowMessage = true };
            Check(!effect.HandleEvent(npc) && feedback.Popups.Count == 0, "A non-player movement refusal sent a player popup.");
        }

        foreach (var (effect, zh, en) in new (Effect, string, string)[] {
            (new Swimming(), "{{y|[{{B|游泳}}]}}", "{{y|[{{B|swimming}}]}}"),
            (new Wading(), "{{y|[{{B|涉水}}]}}", "{{y|[{{B|wading}}]}}"),
        })
        {
            effect.Object = player;
            effect.Duration = 3;
            foreach (bool reference in new[] { false, true })
            {
                var name = new GetDisplayNameEvent { Object = player, Reference = reference };
                name.DB.AddBase("Traveler");
                effect.HandleEvent(name);
                string shown = name.DB.ToString();
                Check(reference ? shown == "Traveler" : shown.Contains(chinese ? zh + StatusMark : en),
                    "Water movement name tag changed its colors, reference gate or translation: " + shown);
            }
        }
        Console.WriteLine("Movement restrictions: five original event gates, quiet and involuntary branches, and two colored water tags.");
    }

    private static void VerifyArchivedWarnings(bool chinese)
    {
        var translate = AccessTools.DeclaredMethod(typeof(AbilityWarningPatch), "Warning");
        foreach (var (token, loc, sink, raw, zh) in new[] {
            (0x0600C328, "LOC-005246", "ShowFail", "You can't go berserk until Dismember is off cooldown.", "肢解冷却结束后才能发动狂暴。"),
            (0x0600C8D1, "LOC-005712", "ShowFail", "You cannot do that here.", "你在这里无法发动地脉挪移。"),
            (0x0600CA3A, "LOC-005853", "ShowFail", "That is out of range! (8 squares)", "目标超出射程（8 格）！"),
            (0x0600CACC, "LOC-005878", "ShowFail", "You are already burrowed.", "你已经钻入地下了。"),
            (0x0600CD67, "LOC-006133", "ShowFail", "That is out of range! (12 squares)", "目标超出射程（12 格）！"),
            (0x06008ADE, "LOC-011120", "ShowFailure", "You are lost!", "你迷路了！"),
            (0x0600C4AC, "LOC-014745", "Fail", "You cannot berate without a tongue.", "没有舌头，无法发动斥责。"),
        })
        {
            var code = PatchProcessor.GetCurrentInstructions(typeof(GameObject).Module.ResolveMethod(token));
            int bindings = Enumerable.Range(0, code.Count - 2).Count(i => code[i].LoadsConstant(raw) && code[i + 1].LoadsConstant(loc)
                && code[i + 2].Calls(translate) && code.Skip(i + 3).Take(9).Any(op => op.operand is MethodInfo call && call.Name == sink));
            Check(bindings == 1 && (string)translate.Invoke(null, new object[] { raw, loc }) == (chinese ? zh : raw),
                "An archived ability warning did not reach its stock display: " + loc);
        }
        Console.WriteLine("Archived ability warnings: seven exact stock display bindings and both language outputs.");
        var berate = AccessTools.DeclaredMethod(typeof(Persuasion_Berate), nameof(Persuasion_Berate.HandleEvent), new[] { typeof(CommandEvent) });
        var range = AccessTools.DeclaredMethod(typeof(BerateRangeNoticePatch), nameof(BerateRangeNoticePatch.Range));
        var original = PatchProcessor.GetCurrentInstructions(berate);
        int rangeCall = original.FindIndex(op => op.Calls(range));
        Check(rangeCall > 0 && original.Count(op => op.Calls(range)) == 1
            && original[rangeCall + 1].Calls(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Fail), new[] { typeof(string) })),
            "The berate range warning lost its original failure branch.");
        foreach (var number in new[] { "8", "12" })
            Check(BerateRangeNoticePatch.Range("That is out of range! (", number, " squares)") == (chinese
                ? "目标超出斥责范围（最远 " + number + " 格）。" + StatusMark
                : "That is out of range! (" + number + " squares)"),
                "The berate range warning lost its limit or original English wording.");
        Console.WriteLine("Berate range archive: original failure call, distance argument and English fallback.");
    }

    private static bool StatusExpiryTrueKin(ref bool __result)
    {
        __result = true;
        return false;
    }

    private static bool DeclineSphynxExpiry(string Message, ref DialogResult __result)
    {
        feedback.Popups.Add(Message);
        __result = DialogResult.No;
        return false;
    }

    private static Cell implantDestination;
    private static bool implantHasExploredDestination, implantDestinationEmpty, implantDay;

    private static bool PickImplantDestination(ref Cell __result) { __result = implantDestination; return false; }
    private static bool ImplantExplored(ref bool __result) { __result = implantHasExploredDestination; return false; }
    private static bool ImplantEmpty(ref bool __result) { __result = implantDestinationEmpty; return false; }
    private static bool ImplantDay(ref bool __result) { __result = implantDay; return false; }
    private static bool DeclineImplantLanding(string Message, ref DialogResult __result)
    {
        lastPopup = Message;
        __result = DialogResult.No;
        return false;
    }

    private static void VerifyTravelAndImplantFailures(bool chinese, GameObject player, GameObject npc)
    {
        string Text(string zh, string en) => chinese ? zh + StatusMark : en;
        GameObject Item(string id, string zh, string en) => CookbookObject(id, chinese ? zh : en);
        var game = XRL.The.Game;
        var previousQuests = game.Quests;
        var previousFinished = game.FinishedQuests;
        var fixture = new Harmony("hallelujahjeff.qud.zh.travel-and-implant.fixture");
        void Hook(MethodBase target, string prefix) => fixture.Patch(target,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), prefix)));
        MethodInfo Call(MethodBase method, string name) => PatchProcessor.GetOriginalInstructions(method).Select(op => op.operand)
            .OfType<MethodInfo>().Distinct().Single(call => call.Name == name);
        MethodInfo Command(IPart part) => AccessTools.DeclaredMethod(part.GetType(), nameof(IPart.HandleEvent), new[] { typeof(CommandEvent) });
        void Refused(Func<bool> call, string expected)
        {
            lastPopup = null;
            Check(!call() && lastPopup == expected, "The original travel refusal or its channel changed: " + lastPopup);
        }
        try
        {
            Hook(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowFail)), nameof(CaptureConversationFailure));
            var projector = Item("Travel fixture projector", "{{C|力场投射器}}", "{{C|force projector}}");
            var force = new ForceProjector { ParentObject = projector };
            Hook(Call(AccessTools.DeclaredMethod(typeof(ForceProjector), nameof(ForceProjector.ForceProjectorActivate)), "IsReady"), nameof(DefibReady));
            string noResponse = Text(CombatNoticeText.Name(projector) + "没有反应。", projector.Does("are") + " unresponsive.");
            Refused(() => force.ForceProjectorActivate(player), noResponse);
            Refused(() => force.ForceProjectorDeactivate(player), noResponse);
            Refused(() => force.ForceProjectorActivate(npc), null);

            var vehicle = Item("Travel fixture vehicle", "{{Y|雪橇}}", "{{Y|sled}}");
            var wheels = new Vehicle { ParentObject = vehicle, Autonomous = true, OwnerID = "Fixture owner" };
            vehicle.AddPart(wheels, DoRegistration: false);
            var socket = new VehicleSocketSeal { ParentObject = vehicle };
            var supply = Event.New("BeforeReplaceCell").SetParameter("Actor", player);
            vehicle.AddPart(new VisiblePartNameFixture { ParentObject = vehicle, Display = "{{Y|承载雪橇〔本轮〕}}" }, DoRegistration: false);
            Refused(() => socket.FireEvent(supply), Text("{{Y|承载雪橇}}的插槽已封闭。", vehicle.T() + "'s socket is sealed."));
            Refused(() => socket.FireEvent(Event.New("BeforeReplaceCell").SetParameter("Actor", npc)), null);
            lastPopup = null;
            wheels.OwnerID = "Player";
            Check(socket.FireEvent(supply) && lastPopup == null, "The vehicle's owner could no longer access its socket.");
            Console.WriteLine("Archived vehicle socket: exact short visible vehicle, original owner and NPC gates, and English fallback.");
            var run = new RunOver { ParentObject = vehicle };
            Refused(() => run.HandleEvent(new CommandEvent { Command = "CommandRunOver", Actor = player }),
                Text("你在这里无法这样做。", "You can't do that here."));

            const string sealedGate = "The gates are sealed for eternity.";
            var gate = Item("Travel fixture gate", "大门", "gate");
            var life = new LifeGate { ParentObject = gate };
            game.Quests = new StringMap<Quest>();
            game.FinishedQuests = new StringMap<Quest>();
            var unlock = Event.New("AttemptDoorUnlock").SetParameter("Actor", player);
            Refused(() => life.FireEvent(unlock), Text("这些大门已被永久封闭。", sealedGate));
            game.Quests.Add("Reclamation", new Quest());
            Refused(() => life.FireEvent(unlock), Text("大门紧闭，只有解除奥蒙波奇面临的威胁后才会开启。",
                "The gates are secured shut until the threat to Omonporch is eliminated."));
            var death = new DeathGate { ParentObject = gate };
            int deathMark = player.GetIntProperty("HasMarkOfDeath");
            player.SetIntProperty("HasMarkOfDeath", 2);
            try
            {
                Refused(() => death.FireEvent(Event.New("AttemptDoorUnlock").SetParameter("Opener", player)), Text("这些大门已被永久封闭。", sealedGate));
                Refused(() => death.FireEvent(Event.New("AttemptDoorUnlock").SetParameter("Opener", npc)), null);
            }
            finally
            {
                if (deathMark == 0)
                    player.RemoveIntProperty("HasMarkOfDeath");
                else
                    player.SetIntProperty("HasMarkOfDeath", deathMark);
            }

            var implant = Item("Travel fixture implant", "{{Y|义体}}", "{{Y|implant}}");
            implant.AddPart(new CyberneticsBaseItem { ParentObject = implant, ImplantedOn = player }, DoRegistration: false);
            var precise = new CyberneticsHighFidelityMatterRecompositer { ParentObject = implant };
            var emergency = new CyberneticsMatterRecompositer { ParentObject = implant };
            var move = new CommandEvent { Actor = player, Command = "Fixture transit" };
            AccessTools.DeclaredField(precise.GetType(), "commandId").SetValue(precise, move.Command);
            AccessTools.DeclaredField(emergency.GetType(), "commandId").SetValue(emergency, move.Command);
            var method = Command(precise);
            Hook(Call(method, "PickDestinationCell"), nameof(PickImplantDestination));
            Hook(Call(method, nameof(Cell.IsExplored)), nameof(ImplantExplored));
            Hook(Call(method, nameof(Cell.IsEmptyOfSolidFor)), nameof(ImplantEmpty));
            int energy = player.Energy.BaseValue;
            implantDestination = null;
            Refused(() => precise.HandleEvent(move), null);
            implantDestination = player.CurrentCell;
            implantHasExploredDestination = implantDestinationEmpty = false;
            Refused(() => precise.HandleEvent(move), Text("你只能传送到曾经见过的地方！", "You can only teleport to a place you have seen before!"));
            implantHasExploredDestination = true;
            Refused(() => precise.HandleEvent(move), Text("你只能传送到没有障碍的格子！", "You may only teleport into an empty square!"));
            Refused(() => emergency.HandleEvent(move), Text("附近没有可以安全逃往的地方！", "There are no places to escape to safely!"));
            Check(player.Energy.BaseValue == energy && player.CurrentCell == implantDestination
                && implant.GetIntProperty("ActivatedAbilityCommandsProcessed") == 0, "A denied transit consumed energy, moved or processed the command.");

            player.RequireAbilities();
            var chair = new CyberneticsCathedra { ParentObject = implant };
            chair.FlightActivatedAbilityID = player.AddActivatedAbility("Fly (Cathedra)", chair.FlightEvent, "Cybernetics",
                Toggleable: true, DefaultToggleState: true, Silent: true);
            Hook(Call(Command(chair), nameof(StairsDown.IsLongFall)), nameof(DefibReady));
            Hook(Call(Command(chair), nameof(Popup.WarnYesNo)), nameof(DeclineImplantLanding));
            var pit = Item("Travel fixture pit", "{{K|竖井}}", "{{K|shaft}}");
            pit.Physics = new Physics { ParentObject = pit, _CurrentCell = player.CurrentCell };
            pit.AddPart(new StairsDown { ParentObject = pit }, DoRegistration: false);
            player.CurrentCell.Objects.Add(pit);
            try
            {
                Refused(() => chair.HandleEvent(new CommandEvent { Actor = player, Command = chair.FlightEvent }),
                    Text("下方的" + CombatNoticeText.Reference(pit.ShortDisplayName) + "看起来很深。确定要停止飞行吗？",
                    "It looks like a long way down " + pit.the + pit.ShortDisplayName + " you're above. Are you sure you want to stop flying?"));
                Check(player.IsActivatedAbilityToggledOn(chair.FlightActivatedAbilityID), "Declining the warning disabled flight.");
            }
            finally
            {
                player.CurrentCell.Objects.Remove(pit);
                var flight = chair.FlightActivatedAbilityID;
                player.RemoveActivatedAbility(ref flight);
            }

            var prowl = new CyberneticsNocturnalApex { ParentObject = implant };
            const string prowlCommand = "CommandToggleNocturnalApex";
            var nightMove = new CommandEvent { Actor = player, Command = "Fixture prowl" };
            AccessTools.DeclaredField(prowl.GetType(), "commandId").SetValue(prowl, nightMove.Command);
            prowl.ActivatedAbilityID = player.AddActivatedAbility("Prowl", nightMove.Command, "Cybernetics", Silent: true, CommandForDescription: prowlCommand);
            var entry = player.GetActivatedAbility(prowl.ActivatedAbilityID);
            Hook(AccessTools.DeclaredMethod(typeof(XRL.World.Calendar), nameof(XRL.World.Calendar.IsDay), Type.EmptyTypes), nameof(ImplantDay));
            var turn = new BeginTakeActionEvent { Object = player };
            void Reason(string en, string zh) => Check(!entry.Enabled && entry.DisabledMessage == en
                && entry.NotUsableDescription == (chinese ? zh : en), "The original Prowl reason lost its state or display: " + entry.NotUsableDescription);
            implantDay = true;
            prowl.HandleEvent(turn);
            Reason("You can only prowl at night.", "你只能在夜间潜猎。");
            implantDay = false;
            prowl.HandleEvent(turn);
            Check(entry.Enabled, "Nightfall did not enable the original Prowl ability.");
            prowl.HandleEvent(nightMove);
            Reason("You've already prowled tonight.", "你今晚已经潜猎过了。");
            Check(prowl.Used && player.HasEffect<NocturnalApexed>(), "Prowl lost the original effect or nightly use.");
            player.RemoveEffect<NocturnalApexed>();
            implantDay = true;
            prowl.HandleEvent(turn);
            Check(!prowl.Used, "Daybreak did not clear the nightly use.");
            Reason("You can only prowl at night.", "你只能在夜间潜猎。");
            player.RemoveActivatedAbility(ref prowl.ActivatedAbilityID);
        }
        finally
        {
            game.Quests = previousQuests;
            game.FinishedQuests = previousFinished;
            fixture.UnpatchAll(fixture.Id);
            implantDestination = null;
        }
        System.Console.WriteLine("Travel and implants: stock gates, projector and socket ownership, transit refusals, flight cancellation and both Prowl reasons.");
    }

    private static void VerifyArchivedEffectTitleDispatch(bool chinese, string fixture, string directory)
    {
        var fixtures = Newtonsoft.Json.Linq.JArray.Parse(File.ReadAllText(fixture));
        var subject = CookbookObject("Effect title fixture", "traveler");
        using var receipt = new StreamWriter(Path.Combine(directory, "harmony-archived-effect-titles-" + (chinese ? "zh" : "en") + ".jsonl"));
        foreach (var row in fixtures)
        {
            string offset = (string)row["offset"], effectType = (string)row["effect_type"], scope = (string)row["scope"], key = (string)row["key"];
            var type = typeof(Effect).Assembly.GetType(effectType, throwOnError: true);
            if (type.IsAbstract)
                type = typeof(Effect).Assembly.GetTypes().Where(candidate => !candidate.IsAbstract && !candidate.ContainsGenericParameters
                    && type.IsAssignableFrom(candidate)).OrderBy(candidate => candidate.FullName, StringComparer.Ordinal).First();
            var effect = (Effect)FormatterServices.GetUninitializedObject(type);
            effect.DisplayName = key;
            string statusLine = AbilityStatusText.EffectName(effect);
            string projection = AbilityStatusText.ProjectEffectDescription(effect, key);
            string argument = "=effect.name=".StartReplace().SetArgument("effect", effect).ToString();
            string nativeName = null, nativeDescription = null, nativeNameOutput = null, nativeDescriptionOutput = null;
            string fixtureError = null;
            if (type.GetConstructor(Type.EmptyTypes) is ConstructorInfo constructor)
                try
                {
                    var natural = (Effect)constructor.Invoke(null);
                    natural.Object = subject;
                    nativeName = natural.DisplayName;
                    if (nativeName == key)
                        nativeNameOutput = "=effect.name=".StartReplace().SetArgument("effect", natural).ToString();
                    nativeDescription = natural.GetDescription();
                    if (nativeDescription == key)
                        nativeDescriptionOutput = "=effect.description=".StartReplace().SetArgument("effect", natural).ToString();
                }
                catch (Exception error) when (error is TargetInvocationException or InvalidOperationException or NullReferenceException)
                {
                    fixtureError = (error.InnerException ?? error).GetType().Name;
                }
            Check(effect.DisplayName == key && (chinese || (statusLine == key && projection == key && argument == key)),
                "The archived effect title case changed its original field or English output: " + effectType + "/" + key);
            receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
            {
                offset, effectType, runtimeType = type.FullName, scope, key, statusLine, projection, argument,
                nativeName, nativeDescription, nativeNameOutput, nativeDescriptionOutput, fixtureError,
            }));
        }
        Console.WriteLine("Archived effect title dispatch: " + fixtures.Count + " binary branches exercised without changing the stored labels.");
        if (AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.EffectVariableDisplayPatch") != null)
            VerifyEffectTitleHud(chinese, directory);
    }

    private static bool CaptureEffectHudRichText(string s, ref string __result)
    {
        __result = s;
        return false;
    }

    private static void VerifyEffectTitleHud(bool chinese, string directory)
    {
        var host = typeof(Qud.UI.AbilityBar);
        var update = AccessTools.DeclaredMethod(host, "InternalUpdateActiveEffects");
        var last = AccessTools.DeclaredField(host, "lastEffectText");
        var hash = AccessTools.DeclaredField(host, "LastEffectsHash");
        var dirty = AccessTools.DeclaredField(host, "effectTextDirty");
        var previous = (last.GetValue(null), hash.GetValue(null));
        var descriptions = new List<string>();
        var bar = Blank<Qud.UI.AbilityBar>();
        AccessTools.DeclaredField(host, "Descriptions").SetValue(bar, descriptions);
        AccessTools.DeclaredField(host, "effectLock").SetValue(bar, new object());
        var actor = CookbookObject("Archived effect HUD fixture", "traveler");
        Effect[] effects = { new Rubbergum_Tonic { Duration = 5 }, new ShadeOil_Tonic { Duration = 6 }, new Trance { Duration = 3 },
            new Trance { Duration = 0 }, new FixtureEmptyEffect { DisplayName = "<hidden fixture>", Duration = 3 } };
        foreach (var effect in effects)
        {
            effect.Object = actor;
            actor.Effects.Add(effect);
        }
        var fixture = new Harmony("hallelujahjeff.qud.zh.effect-hud.fixture");
        try
        {
            fixture.Patch(AccessTools.DeclaredMethod(typeof(Extensions), nameof(Extensions.ToRTFCached)),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(CaptureEffectHudRichText)));
            last.SetValue(null, null);
            hash.SetValue(null, 0u);
            update.Invoke(bar, new object[] { actor });
            string[] names = chinese ? new[] { "{{rubbergum|胶齿}}药剂", "{{shade|影油}}药剂", "神游恍惚" }
                : effects.Take(3).Select(effect => effect.GetDescription()).ToArray();
            string[] stored = effects.Select(effect => effect.DisplayName).ToArray();
            string[] shown = descriptions.ToArray();
            string line = (string)last.GetValue(null);
            string[] variables = effects.Take(3).Select(effect => "=effect.description=".StartReplace().SetArgument("effect", effect).ToString()).ToArray();
            uint expectedHash = shown.Aggregate(16777619u, (current, title) => Genkit.Hash.FNV1A32(title, current));
            Check(shown.Select(NativeParameterReplacers.StripRoundMarks).SequenceEqual(names)
                && names.SequenceEqual(variables) && (uint)hash.GetValue(null) == expectedHash && (bool)dirty.GetValue(bar)
                && shown.All(line.Contains), "The original active-effect HUD or variable output changed labels, order, eligibility or the cache key: " + line);
            dirty.SetValue(bar, false);
            update.Invoke(bar, new object[] { actor });
            Check(!(bool)dirty.GetValue(bar) && effects.Select(effect => effect.DisplayName).SequenceEqual(stored),
                "Update on the same set of effects changed the original cache behavior or effect fields.");
            File.WriteAllText(Path.Combine(directory, "harmony-effect-title-hud-" + (chinese ? "zh" : "en") + ".json"),
                Newtonsoft.Json.JsonConvert.SerializeObject(new { shown, line, variables, stored, hash = expectedHash }));
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            last.SetValue(null, previous.Item1);
            hash.SetValue(null, previous.Item2);
        }
        Console.WriteLine("Effect titles HUD: actual stage output, description variables, visibility, order and stable cache passed.");
    }

    private static void VerifyArchivedFixedEffectDetails(bool chinese, GameObject subject, string directory)
    {
        var genotypeIndex = AccessTools.DeclaredField(typeof(GenotypeFactory), "_GenotypesByName");
        object previousGenotypes = genotypeIndex.GetValue(null);
        var genotype = new GenotypeEntry { Name = "Effect detail fixture", IsTrueKin = true };
        const string effectNamespace = "XRL.World.Effects.";
        var rows = new List<string>();

        void Read(Effect effect, string variant, GameObject owner)
        {
            var source = effect.GetType().GetMethod(nameof(Effect.GetDetails));
            effect.Object = owner;
            owner.Effects.Clear();
            owner.Effects.Add(effect);
            try
            {
                string raw = effect.GetDetails();
                var panel = ReadStockEffectPanel(owner, effect);
                rows.Add(Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    token = source.MetadataToken.ToString("X8"), variant, raw, detail = panel.Details, book = panel.Book,
                }));
            }
            finally
            {
                owner.Effects.Clear();
            }
        }

        try
        {
            genotypeIndex.SetValue(null, new Dictionary<string, GenotypeEntry> { [genotype.Name] = genotype });
            var kin = CookbookObject("Effect detail True Kin", "traveler");
            kin.SetStringProperty("Genotype", genotype.Name);
            var robot = CookbookObject("Effect detail robot", "robot");
            robot.GetBlueprint().Tags["Robot"] = "";
            var item = CookbookObject("Effect detail item", "item");
            var creature = CookbookObject("Effect detail creature", "companion");
            creature.SetStringProperty("Creature", "true");
            var expert = CookbookObject("Effect detail expert", "expert");
            expert.AddPart(new LongBladesImprovedAggressiveStance(), DoRegistration: false);
            expert.AddPart(new LongBladesImprovedDefensiveStance(), DoRegistration: false);
            expert.AddPart(new LongBladesImprovedDuelistStance(), DoRegistration: false);

            foreach (string name in (
                "BasicCookingEffect_XP Cripple Cudgel_SmashingUp DeepDream Gleaming Grounded Hoarshroom_Tonic HulkHoney_Tonic_Allergy IrisdualMolting " +
                "LongbladeEffect_EnGarde Lost LoveTonic Luminous Mutating NocturnalApexed Nullphased Omniphase Overburdened Piloting Proselytized " +
                "QuantumStabilized Refresh Rubbergum_Tonic_Allergy Scintillating ShieldWall Spectacles Springing Stasis Submerged Suppressed " +
                "Terrified VehicleUnpowered WarTrance WarmingUp").Split(' '))
            {
                var type = typeof(Effect).Assembly.GetType(effectNamespace + name, throwOnError: true);
                Read((Effect)Activator.CreateInstance(type), "default", subject);
            }
            foreach (Type type in new[] { typeof(HulkHoney_Tonic), typeof(Salve_Tonic), typeof(ShadeOil_Tonic), typeof(Skulk_Tonic), typeof(Ubernostrum_Tonic) })
            {
                Read((Effect)Activator.CreateInstance(type), "mutant", subject);
                Read((Effect)Activator.CreateInstance(type), "true-kin", kin);
            }
            foreach (Type type in new[] { typeof(LongbladeStance_Aggressive), typeof(LongbladeStance_Defensive), typeof(LongbladeStance_Dueling) })
            {
                Read((Effect)Activator.CreateInstance(type), "basic", subject);
                Read((Effect)Activator.CreateInstance(type), "improved", expert);
            }
            foreach (int level in new[] { 5, 0, -2, -3, -10 })
                Read(new Sitting { Level = level }, level.ToString(), subject);
            Read(new Rusted(), "creature", creature);
            Read(new Rusted(), "item", item);
            Read(new Wakeful(), "creature", creature);
            Read(new Wakeful(), "robot", robot);
            foreach (Effect effect in new Effect[] { new Trance(), new ShadeOil_Tonic() })
            {
                effect.Object = subject;
                subject.Effects.Add(effect);
                var panel = ReadStockEffectPanel(subject, effect);
                var source = effect.GetType().GetMethod(nameof(Effect.GetDescription));
                rows.Add(Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    token = source.MetadataToken.ToString("X8"), variant = "headline", raw = effect.GetDescription(), book = panel.Book,
                }));
                subject.Effects.Remove(effect);
            }
        }
        finally
        {
            genotypeIndex.SetValue(null, previousGenotypes);
        }
        File.WriteAllLines(Path.Combine(directory, "harmony-archived-effect-details-" + (chinese ? "zh" : "en") + ".jsonl"), rows);
        Console.WriteLine("Archived fixed effect details: original descriptions, current effect screen and active effect book replayed.");
    }

    private static void VerifyArchivedDynamicEffectTitles(bool chinese, GameObject actor, GameObject support, string stock, string directory)
    {
        using var receipt = new StreamWriter(Path.Combine(directory, "harmony-dynamic-effect-titles-" + (chinese ? "zh" : "en") + ".jsonl"));
        string oldSupport = support.Render.DisplayName;
        string Plain(string text) => NativeParameterReplacers.StripRoundMarks(text);
        var statMap = (StringMap<StatisticBlueprint>)AccessTools.DeclaredField(typeof(IFactory<StatisticBlueprint>), "Valid").GetValue(null);
        var stats = new[] { "Speed", "Hitpoints", "Strength", "Agility", "Toughness", "Intelligence", "Willpower", "Ego" };
        var savedStats = stats.ToDictionary(stat => stat, stat => statMap.TryGetValue(stat, out var existing) ? existing : null);
        actor.Statistics.TryGetValue("Hitpoints", out var oldHitpoints);
        var bar = Blank<Qud.UI.AbilityBar>();
        var update = AccessTools.DeclaredMethod(typeof(Qud.UI.AbilityBar), "InternalUpdateActiveEffects");
        var last = AccessTools.DeclaredField(typeof(Qud.UI.AbilityBar), "lastEffectText");
        var hash = AccessTools.DeclaredField(typeof(Qud.UI.AbilityBar), "LastEffectsHash");
        var previous = (last.GetValue(null), hash.GetValue(null));
        var descriptions = new List<string>();
        AccessTools.DeclaredField(typeof(Qud.UI.AbilityBar), "Descriptions").SetValue(bar, descriptions);
        AccessTools.DeclaredField(typeof(Qud.UI.AbilityBar), "effectLock").SetValue(bar, new object());
        var fixture = new Harmony("hallelujahjeff.qud.zh.dynamic-effect-hud.fixture");
        var savedTemplates = TemplateFactory.Repository;

        void CheckRoute(string route, Effect effect, string translated, bool synchronized = false)
        {
            effect.Object = actor;
            actor.Effects.Clear();
            actor.Effects.Add(effect);
            if (effect is Stuck or Engulfed or Enclosed)
                effect.GetDetails();
            string raw = effect.GetDescription();
            string stored = effect.DisplayName;
            var panel = ReadStockEffectPanel(actor, effect);
            string title = panel.Book.Split('\n')[1];
            string name = "=effect.name=".StartReplace().SetArgument("effect", effect).ToString();
            string description = "=effect.description=".StartReplace().SetArgument("effect", effect).ToString();
            string expected = chinese ? translated : raw;
            update.Invoke(bar, new object[] { actor });
            bool visible = effect.Duration > 0 && !effect.SuppressInStageDisplay() && !string.IsNullOrEmpty(raw);
            string hud = descriptions.SingleOrDefault();
            Check(Plain(title) == Plain(expected) && Plain(panel.Name) == Plain(chinese ? expected : stored)
                && Plain(name) == Plain(chinese ? expected : stored) && Plain(description) == Plain(expected)
                && (visible ? Plain(hud) == Plain(expected) : hud == null)
                && (!chinese || !new[] { title, panel.Name, name, description, hud }.Any(text => text?.Contains("〔本轮〕") == true))
                && effect.DisplayName == stored && effect.GetDescription() == raw,
                "Archived dynamic effect title lost its display or changed stored data: " + route + "/" + title + "/" + panel.Name
                + "/" + name + "/" + description + "; expected=" + expected + "; stored=" + stored + "; after=" + effect.DisplayName
                + "; raw after=" + effect.GetDescription() + "; hud=" + hud);
            receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
            {
                route, raw, stored, title, field = panel.Name, name, description, visible, hud, expected, synchronized,
            }));
        }

        try
        {
            fixture.Patch(AccessTools.DeclaredMethod(typeof(Extensions), nameof(Extensions.ToRTFCached)),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(CaptureEffectHudRichText)));
            var source = System.Xml.Linq.XElement.Load(Path.Combine(stock, "Statistics.xml")).Elements("statistic")
                .ToDictionary(node => (string)node.Attribute("Name"));
            foreach (string key in stats)
            {
                var row = source[key];
                statMap[key] = new StatisticBlueprint { Name = key, DisplayName = (string)row.Element("displayName") ?? key,
                    DisplayTitle = (string)row.Element("displayTitle") ?? key, Inverse = (bool?)row.Element("inverse") ?? false };
            }
            if (oldHitpoints == null)
                actor.Statistics["Hitpoints"] = new Statistic(statMap["Hitpoints"]) { Owner = actor, _Value = 100 };
            if (!chinese && !savedTemplates.ContainsKey("Effect.BoostStatistic.Details"))
            {
                TemplateFactory.Repository = new StringMap<Template>();
                using var xml = new XmlDataHelper(File.OpenRead(Path.Combine(stock, "EffectsDetails.xml")));
                TemplateFactory.HandleNodes(xml);
            }
            support.Render.DisplayName = (chinese ? "{{Y|木床}}" : "{{Y|wooden bed}}") + "〔本轮〕";
            CheckRoute("prone", new Prone(Voluntary: true, LyingOn: support), "{{C|躺在木床上}}");
            CheckRoute("sitting", new Sitting(support), "{{C|坐在{{Y|木床}}上}}");
            CheckRoute("piloting", new Piloting(support), "{{C|正在驾驶{{Y|木床}}}}");
            foreach (bool swallowed in new[] { false, true })
            {
                IPart part = swallowed ? new Engulfing() : new Enclosing();
                part.ParentObject = support;
                support.AddPart(part, DoRegistration: false);
                try
                {
                    CheckRoute(swallowed ? "engulfed" : "enclosed", swallowed ? new Engulfed(support) : new Enclosed(support),
                        swallowed ? "{{B|被木床吞没}}" : "{{C|被关在{{Y|木床}}中}}");
                }
                finally
                {
                    support.RemovePart(part);
                }
            }
            CheckRoute("stuck", new Stuck(12, DependsOn: support.ID), "困在{{Y|木床}}中");
            CheckRoute("grabbed", new Stuck(12, Adjective: "grabbed", Preposition: "by", DependsOn: support.ID), "被{{Y|木床}}抓住");

            foreach (var (route, spec, value) in new[]
            {
                ("overclock", "&Coverclocked 30%|Stat:Speed:30|Animate:ColorString:&W|Animate:FirstFrame:20|Animate:LastFrame:27", "&C超频 30%"),
                ("touchkept", "&mtouchkept|suppress|Stat:Willpower:5", "&m圣触庇护"),
                ("golem", "&Cmotivated|Stat:Speed:5|Mult:Hitpoints:20|Stat:Strength:3|Stat:Agility:3|Stat:Toughness:3|Stat:Intelligence:3|Stat:Willpower:3|Stat:Ego:3", "&C干劲十足"),
            })
            {
                var adjusted = new Adjusted(spec, 12) { Object = actor };
                adjusted.ApplySpec();
                var modifiers = adjusted.StatAdjusts.ToArray();
                CheckRoute(route, adjusted, value);
                Check(adjusted.Spec == spec && adjusted.Duration == 12 && adjusted.StatAdjusts.SequenceEqual(modifiers)
                    && adjusted.SuppressInStageDisplay() == (route == "touchkept"), "The title changed its aura or gameplay data: " + route);
            }

            foreach (var (route, level, detail, expected) in new[]
            {
                ("low-power", 1, "Nearly drained of core power.", "{{r|电量低}}"),
                ("wrong-power-level", 2, "Nearly drained of core power.", "{{r|low power}}"),
                ("custom-power-text", 1, "Fixture-measured charge.", "{{r|low power}}"),
            })
                CheckRoute(route, new EnergyCellChargeLevelEffect { Level = level, Details = detail, DisplayName = "{{r|low power}}", Duration = 7 }, expected);

            foreach (var (route, term, color, raw, shown) in new[]
            {
                ("nasal-bleed", "bleed", "r", "nosebleed", "鼻出血"), ("nasal-leak", "leak", "C", "noseleak", "鼻部泄漏"),
                ("nasal-ooze", "ooze", "G", "noseooze", "鼻部渗液"), ("nasal-flux", "fluxation", "Y", "nosefluxation", "鼻部逸流"),
                ("cerebral", "bleed", "R", "hemorrhaging", "大出血"),
                ("nasal-custom", chinese ? "璃液〔本轮〕" : "glass seep", "M", chinese ? "nose璃液〔本轮〕" : "noseglass seep", "鼻部璃液"),
            })
            {
                var nasal = new Nosebleed { Color = color, CirculatoryLossNoun = term, DisplayName = raw.Color(color),
                    Hemorrhage = route == "cerebral", Damage = "1", Duration = 7, Object = actor };
                if (route != "nasal-custom")
                {
                    CheckRoute(route, nasal, shown.Color(color));
                    continue;
                }
                const string liquid = "qud-zh-fixture-nasal-glass";
                string oldLiquid = actor.GetStringProperty("BleedLiquid");
                try
                {
                    var blueprint = Blank<LiquidBlueprint>();
                    blueprint.Colors = color;
                    blueprint.CirculatoryLossTerm = "seeping";
                    blueprint.CirculatoryLossNoun = term;
                    LiquidVolume.Liquids.Add(liquid, new BaseLiquid { Blueprint = blueprint });
                    actor.SetStringProperty("BleedLiquid", liquid + "-1000");
                    nasal.DisplayName = "unsynchronized fixture";
                    nasal.SyncVersion();
                    Check(nasal.DisplayName == raw.Color(color) && nasal.Color == color && nasal.CirculatoryLossNoun == term,
                        "The original liquid synchronization did not produce the custom nasal title.");
                    CheckRoute(route, nasal, shown.Color(color), synchronized: true);
                }
                finally
                {
                    LiquidVolume.Liquids.Remove(liquid);
                    if (oldLiquid == null)
                        actor.RemoveStringProperty("BleedLiquid");
                    else
                        actor.SetStringProperty("BleedLiquid", oldLiquid);
                }
            }

            var boost = Blank<BoostStatistic>();
            boost.Statistic = "Willpower";
            boost.DisplayName = "boosted willpower";
            boost.Bonus = 3;
            boost.Duration = 7;
            CheckRoute("boost", boost, "意志强化");
            Check(boost.Bonus == 3 && boost.Statistic == "Willpower", "A stat boost title changed the underlying attribute.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            last.SetValue(null, previous.Item1);
            hash.SetValue(null, previous.Item2);
            TemplateFactory.Repository = savedTemplates;
            if (oldHitpoints == null)
                actor.Statistics.Remove("Hitpoints");
            foreach (var (key, value) in savedStats)
                if (value == null)
                    statMap.Remove(key);
                else
                    statMap[key] = value;
            support.Render.DisplayName = oldSupport;
            actor.Effects.Clear();
        }
        Console.WriteLine("Dynamic effect titles: original furniture, auras, power guards, nasal states and statistic labels reached the status panel, book, HUD and variables.");
    }

    private sealed class CrackedEquipmentNameFixture : IPart
    {
        public override bool WantEvent(int id, int cascade)
            => id == GetDisplayNameEvent.ID || base.WantEvent(id, cascade);

        public override bool HandleEvent(GetDisplayNameEvent e)
        {
            if (e.Visible && !e.Reference)
                e.AddTag("[{{C|礼仪用〔本轮〕}}]");
            return base.HandleEvent(e);
        }
    }

    private static void VerifyStatusFeedback(bool chinese, XRLCore core, string catalog, string stock, string auditDirectory)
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
            (typeof(Rusted), nameof(Rusted.HandleEvent), new[] { typeof(GetDisplayNameEvent) }, 1),
            (typeof(Scintillating), nameof(Scintillating.Apply), stockApply, 1),
            (typeof(ShatteredArmor), nameof(ShatteredArmor.HandleEvent), new[] { typeof(GetDisplayNameEvent) }, 1),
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
        var statusCaption = AccessTools.Method(patch, "StatusCaption");
        foreach (var (type, sites) in new[] { (typeof(ShatterArmor), 2), (typeof(ShatterMentalArmor), 2), (typeof(ShatteredArmor), 1), (typeof(Rusted), 2) })
        {
            var target = AccessTools.Method(type, "Apply", stockApply);
            int actual = PatchProcessor.GetCurrentInstructions(target).Count(op => op.Calls(statusCaption));
            Check(actual == sites, $"Expected {sites} localized particle sites in {type.Name}, found {actual}.");
        }
        Check(PatchProcessor.GetCurrentInstructions(AccessTools.Method(typeof(ShatteredArmor), nameof(ShatteredArmor.Apply), stockApply))
            .Count(op => op.Calls(AccessTools.Method(patch, "CrackedLog"))) == 1
            && (string)statusCaption.Invoke(null, new object[] { "test (", "3", ")", "Unmatched" }) == "test (3)",
            "The equipment log hook or missing-frame fallback was not preserved.");
        Check(PatchProcessor.GetCurrentInstructions(AccessTools.Method(typeof(Rusted), nameof(Rusted.FireEvent), new[] { typeof(Event) }))
            .Count(op => op.Calls(AccessTools.Method(patch, "RustedEquipMessage"))) == 1,
            "The rust equip failure must translate once before its two stock channels.");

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
                ("AV", 10), ("MA", 8), ("DV", 6), ("Agility", 18), ("Intelligence", 17), ("Toughness", 16) })
                actor.Statistics[key] = new Statistic(new StatisticBlueprint { Name = key, Minimum = -1000 }) { Owner = actor, _Value = amount };
            actor.Energy = actor.GetStat("Energy");
            return actor;
        }

        try
        {
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.ParticleText),
                new[] { typeof(string), typeof(char), typeof(bool), typeof(float), typeof(float) }), nameof(FeedbackParticle));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.PlayWorldSound)), nameof(SkipConsumedUi));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.Die)), nameof(FeedbackRustDeath));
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
            PronounSet.DefaultPlayer = new PronounSet(_Subjective: "you", _Objective: "you", _PossessiveAdjective: "your", _Reflexive: "yourself");
            VerifyRealityContest(chinese, observer, Person(false, mobile: true, feet: true));
            VerifyActivePartNames(chinese, auditDirectory);
            VerifyCompanionStatuses(chinese, Person(false, mobile: true, feet: true), observer);
            VerifyCompanionAbilities(chinese, observer, Person(false, mobile: true, feet: true));
            VerifyItemInteractionNotices(chinese, observer, Person(false, mobile: true, feet: true));
            VerifyTravelAndImplantFailures(chinese, observer, Person(false, mobile: true, feet: true));
            VerifyNamingAndLoadout(chinese, observer, Person(false, mobile: true, feet: true), Person(false, mobile: true, feet: true));
            VerifyApplicators(chinese, observer, catalog, auditDirectory);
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

            VerifyChairInteraction(chinese, Start(), Person(false, mobile: false, feet: false), Person(false, mobile: true, feet: true));
            VerifyPreparedMovement(chinese, Start(), Person(false, mobile: true, feet: true));
            VerifyCloneling(chinese, Start(), Person(false, mobile: true, feet: true), Person(false, mobile: true, feet: true));
            VerifyTacticsFailures(chinese, Start(), Person(false, mobile: true, feet: true), Person(false, mobile: true, feet: true));
            VerifyBerateFailures(chinese, Start(), Person(false, mobile: true, feet: true));
            VerifyDrainAndSubmersion(chinese, Start(), Person(false, mobile: true, feet: true), Person(false, mobile: true, feet: true));
            var recoveryActor = Start();
            string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
            if (File.Exists(standalone))
            {
                var archiveMod = Blank<ModInfo>();
                archiveMod.ID = ScopedStringLoadPatch.ModId;
                WithProbeStringLayer(chinese, () => new[] { standalone }, () =>
                {
                    VerifySleepStatusLog(chinese, recoveryActor, verifyRobot: true);
                    VerifyDeactivatedRobotDescription(chinese, Person(false, mobile: false, feet: false));
                }, archiveMod);
            }
            else
                VerifySleepStatusLog(chinese, recoveryActor, verifyRobot: false);
            VerifyGenomeOutcomes(chinese, recoveryActor, Person(false, mobile: true, feet: true));
            VerifySleepAndFirefighting(chinese, recoveryActor, Person(false, mobile: false, feet: false), Person(false, mobile: true, feet: true));
            VerifyRecoveryNotices(chinese, recoveryActor, Person(false, mobile: true, feet: true), Person(false, mobile: true, feet: true));
            VerifyNosebleedNotices(chinese, recoveryActor, Person(false, mobile: true, feet: true));
            VerifyHolographicBleeding(chinese, recoveryActor, Person(false, mobile: true, feet: true));
            VerifyArchivedShieldWall(chinese, recoveryActor, Person(false, mobile: true, feet: true));
            VerifyArchivedReboundBeam(chinese, recoveryActor, Person(false, mobile: true, feet: true));
            VerifyPoweredDevices(chinese, recoveryActor, Person(false, mobile: true, feet: true), Person(false, mobile: true, feet: true));
            VerifyEquipmentPower(chinese, recoveryActor, Person(false, mobile: true, feet: true), Person(false, mobile: true, feet: false));
            VerifyChargeDisplays(chinese, Person(false, mobile: false, feet: false));
            VerifyExperienceMeal(chinese, recoveryActor, Person(false, mobile: false, feet: false));
            VerifyReceiverAndChargeSap(chinese, recoveryActor, Person(false, mobile: false, feet: false), Person(false, mobile: true, feet: true),
                Person(false, mobile: false, feet: false), Person(false, mobile: false, feet: false));
            VerifyTurretNotice(chinese, recoveryActor, Person(false, mobile: false, feet: true));
            VerifyWindup(chinese, recoveryActor, Person(false, mobile: true, feet: true), Person(false, mobile: false, feet: false));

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
            foreach (var (voluntary, visible) in new[] { (true, true), (false, true), (true, false), (false, false) })
            {
                var companion = Start(player: false, visible: visible);
                var prone = new Prone(Voluntary: voluntary);
                Check(companion.ApplyEffect(prone) && companion.Stat("Agility") == 12 && companion.Stat("DV") == 1,
                    "The companion posture changed a combat penalty.");
                if (visible)
                    Statement(voluntary ? "旅伴躺了下来" : "旅伴被击倒了", voluntary ? "Companion lies down" : "Companion is knocked prone");
                else
                    Check(stepOutput.Count == 0, "A hidden actor produced a posture log.");
            }
            var resting = Start();
            var bed = CookbookObject("Prone support fixture", chinese ? "{{C|木床}}" : "{{C|wooden bed}}");
            bed.Physics = new Physics { ParentObject = bed, _CurrentCell = resting.CurrentCell };
            var rest = new Prone(Voluntary: true, LyingOn: bed);
            Check(resting.ApplyEffect(rest) && rest.LyingOn == bed, "The original player rest lost its support.");
            Statement("木床", "lie down on");
            Check(stepOutput.Single().Message.Contains(chinese ? "{{C|木床}}" : "{{C|wooden bed}}"), "The bed reference lost its original name color.");
            Console.WriteLine("Archived prone messages: player, named support, companion, hidden branches and original knockdown particle.");

            var hero = Start();
            var paralysis = new Paralyzed { Duration = 3 };
            int priorDV = Stats.GetCombatDV(hero);
            bool paralyzed = hero.ApplyEffect(paralysis);
            Check(paralyzed && hero.HasEffect<Paralyzed>() && hero.Stat("DV") == 6 - Math.Max(priorDV, 0),
                $"Paralysis lost the original modifier: previous DV {priorDV}, applied {paralyzed}, apparent DV {hero.Stat("DV")}, penalty {paralysis.DVPenalty}.");
            One("*麻痹*", "*paralyzed*", ColorCoding.ConsequentialColorChar(null, hero));
            Statement("你麻痹了！", "You are paralyzed!");
            Check(AbilityStatusText.EffectName(paralysis) == (chinese ? "{{C|麻痹}}" + StatusMark : "{{C|paralyzed}}")
                && paralysis.DisplayName == "{{C|paralyzed}}", "Paralysis effect label changed its color or saved text.");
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
            VerifyMovementStatusWarnings(chinese, hero, Person(false, mobile: true, feet: true));
            VerifyArchivedWarnings(chinese);

            foreach (var (player, visible) in new[] { (true, true), (false, true), (false, false) })
            {
                var actor = Start(player, visible);
                var glow = new Luminous(1) { Object = actor };
                actor.Effects.Add(glow);
                string expected = chinese
                    ? (player ? "你" : "{{Y|旅伴}}") + "身上的光芒逐渐暗淡，最终熄灭了。" + StatusMark
                    : actor.Poss("glow") + " dims until it's extinguished.";
                Check(actor.RemoveEffect(glow) && !actor.HasEffect<Luminous>() && (visible
                    ? stepOutput.SequenceEqual(new[] { ("log", expected, true) }) : stepOutput.Count == 0),
                    "The light expiry changed its removal, visibility or possessive display: " + string.Join(" / ", stepOutput));
            }

            var expiry = new Harmony("hallelujahjeff.qud.zh.sphynx.expiry.fixture");
            try
            {
                expiry.Patch(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.IsTrueKin)),
                    prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(StatusExpiryTrueKin)));
                expiry.Patch(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowYesNo)),
                    prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(DeclineSphynxExpiry)));
                var traveler = Start();
                var sphynx = new SphynxSalt_Tonic { Object = traveler, WasPlayer = true, Duration = 1 };
                traveler.Effects.Add(sphynx);
                const string saltPrompt = "Your {{sphynx|sphynx}} {{Y|salt}} is about to run out. Would you like to return to the start of your vision?";
                string saltExpected = chinese ? "{{sphynx|斯芬克斯}}{{Y|盐}}的药效即将结束。要回到幻象开始的时刻吗？" + StatusMark : saltPrompt;
                Check(traveler.RemoveEffect(sphynx) && !traveler.HasEffect<SphynxSalt_Tonic>()
                    && feedback.Popups.SequenceEqual(new[] { saltExpected }), "The sphynx expiry prompt changed its colors, choice or removal.");
                var nonPlayer = Start(player: false);
                new SphynxSalt_Tonic { Object = nonPlayer, WasPlayer = true }.Remove(nonPlayer);
                Check(feedback.Popups.Count == 0, "A non-player sphynx effect opened a player prompt.");
            }
            finally
            {
                expiry.UnpatchAll(expiry.Id);
            }
            Console.WriteLine("Effect expiry: visible and hidden glow, original sphynx decline and original non-player silence.");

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

            int armorStart = samples;
            foreach (bool player in new[] { true, false })
            {
                var actor = Start(player, feet: false);
                var physical = new ShatterArmor(5) { AVPenalty = 2 };
                char color = ColorCoding.ConsequentialColorChar(null, actor);
                feedback.RejectEvent = "ApplyShatterArmor";
                Check(!actor.ApplyEffect(new ShatterArmor(2)) && actor.Stat("AV") == 10 && feedback.Particles.Count == 0,
                    "An immune target lost physical armor or gained a particle.");
                feedback.RejectEvent = null;
                Check(actor.ApplyEffect(physical) && actor.Stat("AV") == 8, "Initial physical armor went out of sync.");
                One("*破甲（护甲值-2）*", "*cleave (-2 AV)*", color);
                feedback.Particles.Clear();
                Check(!actor.ApplyEffect(new ShatterArmor(7) { AVPenalty = 3 }) && actor.Stat("AV") == 5
                    && actor.GetEffect<ShatterArmor>() == physical && physical.Duration == 7 && physical.AVPenalty == 5,
                    "Stacked physical armor or duration went out of sync.");
                One("*破甲（护甲值-5）*", "*cleave (-5 AV)*", color);
                Check(actor.RemoveEffect(physical) && actor.Stat("AV") == 10 && stepOutput.Count == 0,
                    "Physical armor recovery or original quiet log changed.");
            }
            foreach (bool player in new[] { true, false })
            {
                var actor = Start(player);
                var mental = new ShatterMentalArmor(8, MAPenalty: 2);
                Check(actor.ApplyEffect(mental) && actor.Stat("MA") == 6, "Initial mental armor went out of sync.");
                One("*灵能破甲（精神护甲-2）*", "*psionic cleave (-2 MA)*", 'b');
                feedback.Particles.Clear();
                Check(!actor.ApplyEffect(new ShatterMentalArmor(3, MAPenalty: 1)) && actor.Stat("MA") == 5
                    && actor.GetEffect<ShatterMentalArmor>() == mental && mental.Duration == 8 && mental.MAPenalty == 3,
                    "Stacked mental armor or duration went out of sync.");
                One("*灵能破甲（精神护甲-3）*", "*psionic cleave (-3 MA)*", 'b');
                Check(actor.RemoveEffect(mental) && actor.Stat("MA") == 8 && stepOutput.Count == 0,
                    "Mental armor recovery or original quiet log changed.");
                actor.Statistics.Remove("MA");
                feedback.Particles.Clear();
                Check(!actor.ApplyEffect(new ShatterMentalArmor(2)) && feedback.Particles.Count == 0,
                    "A target without MA showed psionic cleave.");
            }

            foreach (var (player, equipped, armorValue) in new[] { (true, true, 4), (false, true, 2), (true, false, 4), (true, true, 0) })
            {
                var wearer = Start(player);
                string label = chinese ? "{{Y|铁甲〔本轮〕}}" : "{{Y|iron armor}}";
                var item = new GameObject { Render = new Render { DisplayName = label, Visible = true }, GenderName = "neuter",
                    PronounSetName = "" };
                GC.SuppressFinalize(item);
                item.SetBlueprint(new GameObjectBlueprint { Name = "Fixture armor", Tags = new Dictionary<string, string>() });
                item.Physics = new Physics { ParentObject = item, _Equipped = equipped ? wearer : null };
                var armor = new Armor { ParentObject = item, AV = armorValue };
                item.AddPart(armor, DoRegistration: false);
                if (chinese && player && equipped && armorValue == 4)
                    item.AddPart(new CrackedEquipmentNameFixture { ParentObject = item }, DoRegistration: false);
                string DisplayName() => NativeParameterReplacers.StripRoundMarks(item.GetDisplayName(Visible: true, IncludeImplantPrefix: true));
                bool shouldApply = equipped && armorValue > 0;
                var cracked = new ShatteredArmor(2, 4);
                string particleName = NativeParameterReplacers.StripRoundMarks(item.ShortDisplayNameStripped);
                string logName = DisplayName();
                if (chinese && player && equipped && armorValue == 4)
                    Check(logName.Contains("{{C|礼仪用}}") && !item.GetDisplayName(Reference: true).Contains("礼仪用"),
                        "The armor fixture did not distinguish a visible item name from its short reference.");
                string englishName = chinese ? null : item.ShortDisplayNameStripped;
                string englishLog = chinese ? null : item.Does("were") + " cracked.";
                Check(item.ApplyEffect(cracked) == shouldApply, "The stock equipment fracture gate changed.");
                if (!shouldApply)
                {
                    Check(feedback.Particles.Count == 0 && stepOutput.Count == 0 && armor.AV == armorValue,
                        "Invalid equipment gained a fracture or emitted a notice.");
                    continue;
                }
                Check(armor.AV == armorValue - 2 && feedback.LogsAtParticle == 0, "Equipment penalty or particle/log order changed.");
                One("*" + particleName + "开裂*", "*" + englishName + " cracked*", ColorCoding.ConsequentialColorChar(null, wearer));
                logName = logName.Replace("{{|a}}" + armorValue, "{{|a}}" + armor.AV);
                Check(player ? stepOutput.Count == 1 && stepOutput[0].Message == Text(logName + "开裂了。", englishLog)
                    && lastStepLogColor == "R" && stepOutput[0].Flag : stepOutput.Count == 0,
                    "The equipment log name, color, or player gate changed: " + string.Join(",", stepOutput));
                string withTag = item.GetDisplayName();
                string reference = item.GetDisplayName(Reference: true);
                string tagText = Text("[{{r|开裂}}]", "[{{r|cracked}}]");
                Check(withTag.Contains(tagText) && !reference.Contains(tagText),
                    "The fracture tag or original reference gate changed: " + withTag + " / " + reference);
                if (armor.AV > 0)
                {
                    feedback.Particles.Clear();
                    stepOutput.Clear();
                    particleName = NativeParameterReplacers.StripRoundMarks(item.ShortDisplayNameStripped);
                    logName = DisplayName();
                    englishName = chinese ? null : item.ShortDisplayNameStripped;
                    englishLog = chinese ? null : item.Does("were") + " cracked.";
                    Check(!item.ApplyEffect(new ShatteredArmor(6, 9)) && cracked.Amount == armorValue && cracked.Duration == 9
                        && armor.AV == 0 && feedback.LogsAtParticle == 0, "Repeated fracture failed to cap loss or preserve its notice order.");
                    One("*" + particleName + "开裂*", "*" + englishName + " cracked*", ColorCoding.ConsequentialColorChar(null, wearer));
                    logName = logName.Replace("{{|a}}" + (armorValue - 2), "{{|a}}" + armor.AV);
                    Check(stepOutput.Count == 1 && stepOutput[0].Message == Text(logName + "开裂了。", englishLog) && lastStepLogColor == "R",
                        "Repeated fracture equipment log changed: " + string.Join(",", stepOutput));
                }
                Check(item.RemoveEffect(cracked) && armor.AV == armorValue && !item.GetDisplayName().Contains(tagText),
                    "Equipment repair did not restore armor or clear its display tag.");
            }
            System.Console.WriteLine($"Armor feedback: {samples - armorStart} stock scenarios, five particles, display tag, and ordered player log passed.");
            Console.WriteLine("Archived cracked equipment: full visible item and original short particle, player gate and replay order.");
            Start();
            VerifyEquipmentStates(chinese, feedback.Actor, Person(false, mobile: true, feet: true));

            var containment = new Harmony("hallelujahjeff.qud.zh.containment.fixture");
            void ContainmentPrefix(MethodBase target, string method) => containment.Patch(target,
                prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), method)) { priority = Priority.First });
            try
            {
                ContainmentPrefix(AccessTools.Method(typeof(Popup), nameof(Popup.ShowFail)), nameof(ContainmentPopupFail));
                ContainmentPrefix(AccessTools.Method(AccessTools.TypeByName("Extensions"), "ShowFailure",
                    new[] { typeof(GameObject), typeof(string) }), nameof(ContainmentShowFailure));
                ContainmentPrefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.Fail), new[] { typeof(string) }), nameof(ContainmentFail));
                VerifyRefractionNotices(chinese, Start(), Person(false, mobile: true, feet: true));
                Start();
                VerifyTemporaryDisplays(chinese, Person(false, mobile: true, feet: true));
                VerifyContainmentActions(chinese, Start(), Person(false, mobile: true, feet: true), Person(false, mobile: false, feet: false));
                VerifyEnclosureRules(chinese, Person(false, mobile: false, feet: false));
            }
            finally
            {
                containment.UnpatchAll(containment.Id);
            }
            VerifyLatchActions(chinese, Start(), Person(false, mobile: true, feet: true));
            VerifyDeploymentNotices(chinese, Start(), Person(false, mobile: true, feet: true));
            VerifyWebAndTongue(chinese, Start(), Person(false, mobile: true, feet: true), Person(false, mobile: true, feet: true));
            VerifyTravelNotices(chinese, Start(), Person(false, mobile: true, feet: true));
            VerifySpitAndCharge(chinese, Start(), Person(false, mobile: false, feet: false));
            VerifyStasisNotices(chinese, Start(), Person(false, mobile: true, feet: true), Person(false, mobile: false, feet: false));
            VerifyMeleeAbilityNotices(chinese, Start(), Person(false, mobile: true, feet: true));
            VerifyLongBladeCommands(chinese, Start(), Person(false, mobile: true, feet: true), Person(false, mobile: true, feet: true));
            VerifyKickback(chinese, Start(), Person(false, mobile: true, feet: true),
                Person(false, mobile: true, feet: true), Person(false, mobile: true, feet: false));

            var subject = Start();
            var support = Person(false, mobile: false, feet: false);
            support.Render.DisplayName = chinese ? "{{Y|木床}}" : "{{Y|wooden bed}}";
            support.Physics._CurrentCell = subject.CurrentCell;
            support.ID = "status-panel-support";
            game.lastFindId = support.ID;
            game.lastFind = support;
            game.ZoneManager = new ZoneManager();
            VerifyArchivedFixedEffectDetails(chinese, subject, auditDirectory);
            VerifyArchivedDynamicEffectTitles(chinese, subject, support, stock, auditDirectory);
            void Show(Effect effect)
            {
                subject.Effects.Clear();
                subject.Effects.Add(effect);
                effect.Object = subject;
            }

            void CheckPanel(Effect effect, string detail, string title)
            {
                var panel = ReadStockEffectPanel(subject, effect);
                Check(panel.Details == detail.Replace("\n", "\n  ") && panel.Book.Contains(title)
                    && panel.Book.Contains(detail.Replace("\n", "\n  ")),
                    "Wrong named status panel: " + effect.GetType().Name + " / " + panel);
            }

            var rusty = new Rusted();
            Show(rusty);
            CheckPanel(rusty, Text("运作异常，无法装备。\n再次锈蚀时会化为尘土。", rusty.GetDetails()),
                Text("{{r|锈蚀}}", "{{r|rusted}}"));

            foreach (bool lying in new[] { false, true })
            {
                var prone = lying ? new Prone(LyingOn: support) : new Prone();
                Show(prone);
                string defaultTag = "[{{B|prone}}]";
                string stocked = lying ? "{{C|lying on " + support.an(Single: true, Stripped: true) + "}}" : "{{C|prone}}";
                Check(prone.DisplayName == stocked && prone.CheckLyingOn() == lying && prone.DisplayName == stocked,
                    "Prone initialization or refresh changed its original state label.");
                string zh = (lying ? "{{Y|木床}}：\n" : "") + "敏捷 -6。\n闪避值 -5。\n移动速度 -80。\n必须花费一回合起身。";
                CheckPanel(prone, Text(zh, prone.GetDetails()),
                    Text(lying ? "{{C|躺在木床上}}" : "{{C|倒地}}", prone.GetDescription(), tagged: false));
                var display = new GetDisplayNameEvent { Object = subject };
                var reference = new GetDisplayNameEvent { Object = subject, Reference = true };
                string tag = lying ? stocked.Replace("{{C|", "[{{B|") + "]" : defaultTag;
                Check(prone.HandleEvent(display) && prone.HandleEvent(reference) && reference.DB.Count == 0
                    && display.DB.ContainsKey(Text(lying ? "[{{B|躺在木床上}}]" : "[{{B|倒地}}]", tag))
                    && AbilityStatusText.EffectName(prone) == Text(lying ? "{{C|躺在木床上}}" : "{{C|倒地}}", stocked, tagged: false),
                    "Prone tag, name or reference filtering diverged: " + string.Join(" / ", display.DB.Keys));
                Check(prone.LyingOn == (lying ? support : null), "Status rendering changed the stock prone support.");
                if (lying)
                {
                    var cell = support.CurrentCell;
                    support.Physics._CurrentCell = null;
                    try
                    {
                        display = new GetDisplayNameEvent { Object = subject };
                        prone.HandleEvent(display);
                        Check(prone.LyingOn == null && prone.DisplayName == "{{C|prone}}"
                            && display.DB.ContainsKey(Text("[{{B|倒地}}]", defaultTag)),
                            "Moving the support left a named prone tag behind.");
                    }
                    finally
                    {
                        support.Physics._CurrentCell = cell;
                    }
                }
            }
            Console.WriteLine("Prone tags: two native forms, reference exclusion, constructor/status projection, and stale support cleanup.");
            var marker = Person(false, mobile: true, feet: true);
            marker.Render.DisplayName = chinese ? "{{R|斥候〔本轮〕}}" : "{{R|scout}}";
            feedback.Actor = marker;
            var marked = new RifleMark(marker);
            Show(marked);
            CheckPanel(marked, Text("更容易被{{R|斥候}}使用的弓和步枪命中。", marked.GetDetails()),
                Text("{{R|被{{R|斥候}}标记}}", marked.GetDescription()));
            marker.RemoveIntProperty("ProperNoun");
            var ordinaryMark = ReadStockEffectPanel(subject, marked);
            Check(chinese ? ordinaryMark.Book.Contains("斥候") && !Regex.IsMatch(ordinaryMark.Book, @"\b(?:a|an|the)\s+")
                : ColorUtility.StripFormatting(ordinaryMark.Book).Contains("marked by a scout"),
                "The marksman's original indefinite form was not handled: " + ordinaryMark.Book);
            feedback.Visible = false;
            var hidden = ReadStockEffectPanel(subject, marked);
            Check(hidden.Details == null && hidden.Name == Text("{{R|被标记}}", "{{R|marked}}") && !hidden.Book.Contains("斥候")
                && !hidden.Book.Contains("scout") && marked.Marker == marker, "The status display revealed an invisible marksman.");
            marked.Marker = null;
            hidden = ReadStockEffectPanel(subject, marked);
            var effectDetails = AccessTools.Method(AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.AbilityStatusText"), "EffectDetails");
            Check(hidden.Details == null && (string)effectDetails.Invoke(null, new object[] { marked })
                == Text("更容易被弓和步枪命中。", "Easier to hit with bows and rifles."), "The original anonymous mark or fallback detail changed.");
            feedback.Actor = subject;
            feedback.Visible = true;

            foreach (bool grabbed in new[] { false, true })
            foreach (bool named in new[] { false, true })
            {
                var stuck = new Stuck(12, Adjective: grabbed ? "grabbed" : "stuck", Preposition: grabbed ? "by" : "in",
                    DependsOn: named ? support.ID : null);
                Show(stuck);
                string raw = stuck.GetDetails();
                string save = SavingThrows.GetSaveBonusDescription(stuck.DefendingSaveBonus, stuck.DefendingSaveBonusVs);
                Check(save.Contains(chinese ? "强制移动" : "forced movement"), "The original restraint save description was not localized correctly.");
                string lead = grabbed ? named ? "被{{Y|木床}}抓住。" : "被抓住了，无法移动。"
                    : named ? "被困在{{Y|木床}}中。" : "被困在原地，无法移动。";
                string expected = Text(lead + "\n" + save, raw);
                var panel = ReadStockEffectPanel(subject, stuck);
                string title = grabbed ? Text(named ? "被{{Y|木床}}抓住" : "被抓住", stuck.GetDescription())
                    : named ? Text("困在{{Y|木床}}中", stuck.GetDescription()) : chinese ? "束缚" : stuck.GetDescription();
                Check(panel.Details == expected.Replace("\n","\n  ")
                    && panel.Book.Contains(expected.Replace("\n","\n  ")) && panel.Name == title && panel.Book.Contains(title) && stuck.Duration == 12
                    && stuck.DependsOn == (named ? support.ID : null), "The named or anonymous restraint phase changed: " + panel);
                if (chinese)
                    Check(!Regex.IsMatch(panel.Details, @"\b(?:it|his|her|either|in his|your|where)\b", RegexOptions.IgnoreCase),
                        "English grammar leaked from the restraint: " + panel.Details);
            }

            var restraintPatch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.StuckOutputPatch");
            foreach (var (method, helper, count) in new[] {
                (AccessTools.Method(typeof(Stuck), nameof(Stuck.HandleEvent), new[] { typeof(GetDisplayNameEvent) }), "NameTag", 1),
                (AccessTools.Method(typeof(Stuck), nameof(Stuck.HandleEvent), new[] { typeof(CanChangeMovementModeEvent) }), "FailedMove", 1),
                (AccessTools.Method(typeof(Stuck), nameof(Stuck.FireEvent), new[] { typeof(Event) }), "FailedMove", 2),
                (AccessTools.Method(typeof(Stuck), nameof(Stuck.Apply), new[] { typeof(GameObject) }), "Particle", 1),
                (AccessTools.Method(typeof(Stuck), nameof(Stuck.Apply), new[] { typeof(GameObject) }), "ApplyState", 1),
            })
                Check(PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(AccessTools.Method(restraintPatch, helper))) == count,
                    "A stock restraint output did not bind: " + method + " / " + helper);
            support.Render.DisplayName = chinese ? "{{Y|石板〔本轮〕}}" : "{{Y|slab}}";
            support.RemoveIntProperty("ProperNoun");
            foreach (var (adjective, preposition, state, detail) in new[] {
                ("stuck", "under", "被困（{{Y|石板}}下方）", "被困（{{Y|石板}}下方）"),
                ("stuck", null, "被困（{{Y|石板}}）", "被困（{{Y|石板}}处）"),
                ("被缠住", "on", "被缠住（{{Y|石板}}上）", "被缠住（{{Y|石板}}上）"),
            })
            {
                var stuck = new Stuck(12, Adjective: adjective, Preposition: preposition, DependsOn: support.ID);
                Show(stuck);
                string originalName = stuck.DisplayName;
                string save = SavingThrows.GetSaveBonusDescription(stuck.DefendingSaveBonus, stuck.DefendingSaveBonusVs);
                string expectedDetail = chinese ? detail + "\n" + save + StatusMark
                    : adjective.InitUpper() + " in " + support.an() + "\n" + save;
                string name = subject.GetDisplayName();
                string tag = chinese ? "[{{B|" + state + "}}]" + StatusMark : "[{{B|" + originalName + "}}]";
                Check(stuck.GetDetails() == expectedDetail && ((Effect)stuck).GetStateDescription() == (chinese ? state : originalName)
                    && name.Contains(tag) && !subject.GetDisplayName(Reference: true).Contains(tag)
                    && stuck.DisplayName == originalName && stuck.DependsOn == support.ID && stuck.Duration == 12,
                    "The restraint detail, stored name, or reference tag changed: " + name + " / " + stuck.GetDetails());
                var panel = ReadStockEffectPanel(subject, stuck);
                Check(panel.Name == Text(state, originalName) && panel.Details == expectedDetail.Replace("\n", "\n  "),
                    "The original restraint panel and direct detail disagreed: " + panel);
            }

            var blockedRestraint = new Stuck(12, Adjective: "grabbed", Preposition: "by", DependsOn: support.ID);
            Show(blockedRestraint);
            string oldState = blockedRestraint.DisplayName;
            support.Render.DisplayName = chinese ? "{{Y|新石板〔本轮〕}}" : "{{Y|new slab}}";
            blockedRestraint.GetDetails();
            Check(blockedRestraint.DisplayName != oldState
                && ((Effect)blockedRestraint).GetStateDescription().Contains(chinese ? "新石板" : "new slab")
                && blockedRestraint.Duration == 12 && blockedRestraint.DependsOn == support.ID,
                "A valid source name change did not refresh the stock state.");
            foreach (bool message in new[] { false, true })
            {
                feedback.Popups.Clear();
                feedback.PopupLogs = false;
                Check(!blockedRestraint.HandleEvent(new CanChangeMovementModeEvent { Object = subject, ShowMessage = message })
                    && feedback.Popups.SequenceEqual(message ? new[] { Text("你被抓住了！", "You are grabbed!") } : Array.Empty<string>()),
                    "The original movement restriction or failure popup changed.");
                feedback.Popups.Clear();
                feedback.PopupLogs = true;
                Check(!blockedRestraint.FireEvent(Event.New("CanChangeBodyPosition").SetFlag("ShowMessage", message))
                    && feedback.Popups.SequenceEqual(message ? new[] { Text("你被抓住了！", "You are grabbed!") } : Array.Empty<string>()),
                    "The original posture restriction or failure popup changed.");
            }
            support.Physics._CurrentCell = zone.GetCell(8, 8);
            string expired = blockedRestraint.GetDetails();
            Check(blockedRestraint.Duration == 0 && blockedRestraint.DependsOn == null
                && expired.Contains(chinese ? "石板" : "slab")
                && !blockedRestraint.GetDetails().Contains(chinese ? "石板" : "slab"),
                "Invalidation changed the original transition from a named source to no source: " + expired);
            support.Physics._CurrentCell = subject.CurrentCell;
            var previousFeedback = feedback;
            try
            {
                foreach (var (adjective, particle, failed) in new[] {
                    ("stuck", "*困住*", "你被困住了！"), ("grabbed", "*抓住*", "你被抓住了！"),
                })
                {
                    var actor = Person(true, mobile: true, feet: true);
                    game.Player._Body = actor;
                    feedback = new StatusFeedbackFixture { Actor = actor, Visible = true, SaveInputs = ("Strength", 15, "Stuck Restraint") };
                    var effect = new Stuck(10, Adjective: adjective);
                    stepOutput.Clear();
                    Check(actor.ApplyEffect(effect) && effect.Duration == 10, "The original status application changed.");
                    One(particle, "*" + adjective + "*", ColorCoding.ConsequentialColorChar(null, actor));
                    string apply = chinese ? "你动不了了（" + (adjective == "stuck" ? "困住" : "擒住") + "）！"
                        : "You are " + adjective + "!";
                    Check(stepOutput.Any(output => output.Channel == "log" && output.Message.Contains(apply))
                        && feedback.LogsAtParticle > 0, "The previously localized application log or its order changed: "
                        + string.Join(",", stepOutput));
                    stepOutput.Clear();
                    Check(!effect.FireEvent(Event.New("LeaveCell").SetParameter("Dragging", actor)) && feedback.Saves == 1
                        && stepOutput.Count == 1 && stepOutput[0].Message == Text(failed, "You are " + adjective + "!"),
                        "The original failed escape changed its save or right-side log: " + string.Join(",", stepOutput));
                }
                foreach (var (adjective, preposition, state, particle) in new[] {
                    ("stuck", "under", "被困（{{Y|新石板}}下方）", "*困住*" + StatusMark),
                    (chinese ? "被缠住〔本轮〕" : "entangled〔本轮〕", "on", "被缠住（{{Y|新石板}}上）", "*被缠住*"),
                })
                {
                    var actor = Person(true, mobile: true, feet: true);
                    game.Player._Body = actor;
                    support.Physics._CurrentCell = actor.CurrentCell;
                    feedback = new StatusFeedbackFixture { Actor = actor, Visible = true };
                    var effect = new Stuck(10, Adjective: adjective, Preposition: preposition, DependsOn: support.ID);
                    stepOutput.Clear();
                    Check(actor.ApplyEffect(effect) && effect.Duration == 10 && effect.DependsOn == support.ID
                        && effect.Adjective == adjective && effect.Preposition == preposition,
                        "A named stock restraint changed its recorded source or applied state.");
                    string expected = chinese ? "你动不了了（" + state + "）！" : "You are " + effect.DisplayName + "!";
                    Check(stepOutput.Any(output => output.Channel == "log" && output.Message.Contains(expected))
                        && feedback.LogsAtParticle > 0 && feedback.Particles.SequenceEqual(new[] {
                            (chinese ? particle : "*" + adjective + "*", ColorCoding.ConsequentialColorChar(null, actor)),
                        }), "The native restraint application lost its source, position, particle or output order.");
                }
                Console.WriteLine("Archived restraint application: original named source, generic position, custom particle and English fallback.");
            }
            finally
            {
                game.Player._Body = subject;
                feedback = previousFeedback;
            }
            System.Console.WriteLine("Stuck displays: " + (chinese ? "zh" : "en")
                + " native detail, name tags, invalidation, movement, posture, particles and escape log.");

            var movement = new FeedbackMovement { ParentObject = subject };
            subject.AddPart(movement, DoRegistration: false);
            foreach (bool swimming in new[] { false, true })
            foreach (int penalty in new[] { 0, 20, -10 })
            {
                movement.Penalty = penalty;
                Effect effect = swimming ? new Swimming() : new Wading();
                Show(effect);
                string sign = (-penalty).Signed();
                CheckPanel(effect, Text(penalty == 0 ? "以全速移动。" : "移动速度 " + sign + "。",
                    penalty == 0 ? "Moving at full speed." : sign + " move speed."),
                    Text(swimming ? "{{B|游泳}}" : "{{B|涉水}}", effect.GetDescription()));
                Check(subject.Stat("MoveSpeed") == 100 + penalty, "A status screen changed the original movement penalty.");
                if (effect is Swimming swim)
                    swim.RemoveMoveSpeedPenalty();
                else
                    ((Wading)effect).RemoveMoveSpeedPenalty();
                Check(subject.Stat("MoveSpeed") == 100, "Water movement did not restore the original speed.");
            }
            System.Console.WriteLine("Named effect panels: prone support, visible and anonymous marks, restraint clauses and signed water movement passed.");
            VerifyPsychicBattleDetails(chinese, subject, Show, stock, Path.GetDirectoryName(catalog));
            VerifyCompositeEffectPanels(chinese, subject, support, Show, auditDirectory);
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

    private static bool psychicBattleHasNosebleed;
    private static int psychicBattleNoseChecks;

    private static bool TrackPsychicBattleNosebleed(ref bool __result)
    {
        psychicBattleNoseChecks++;
        __result = psychicBattleHasNosebleed;
        return false;
    }

    private static void VerifyPsychicBattleDetails(bool chinese, GameObject subject, Action<Effect> show, string stock, string bundle)
    {
        const string name = "Effect.MemberOfPsychicBattle.Details";
        var repository = TemplateFactory.Repository;
        var path = chinese ? Path.Combine(bundle, "QudZhBase.Templates.xml") : Path.Combine(stock, "EffectsDetails.xml");
        var source = System.Xml.Linq.XElement.Load(path);
        var node = source.Elements("template").Single(row => (string)row.Attribute("ID") == name);
        var fixture = new Harmony("qudzh.verify.psychic-battle-nosebleed");
        try
        {
            TemplateFactory.Repository = new StringMap<Template>();
            var root = new System.Xml.Linq.XElement(source.Name, source.Attribute("Encoding"), node);
            using var xml = new XmlDataHelper(new MemoryStream(System.Text.Encoding.UTF8.GetBytes(root.ToString())));
            TemplateFactory.HandleNodes(xml);
            fixture.Patch(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.CanHaveNosebleed)),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(TrackPsychicBattleNosebleed)));
            foreach (var (turns, canBleed, shows) in new[] { (6, true, false), (5, true, true), (5, false, false) })
            {
                var effect = new MemberOfPsychicBattle { turnsRemaining = turns };
                show(effect);
                psychicBattleHasNosebleed = canBleed;
                psychicBattleNoseChecks = 0;
                var stats = new StatCollector();
                effect.CollectStats(stats);
                string boolean = shows ? "true" : "false";
                Check(stats.Get("Turns") == turns.ToString() && stats.Get("Nosebleed") == boolean
                    && stats.Get("BloodyNose") == (chinese ? boolean : null) && ReferenceEquals(stats.subject, subject)
                    && psychicBattleNoseChecks == (turns <= 5 ? 1 : 0),
                    "Psychic battle details changed the original trigger or canonical data.");
                string raw = Template.Get(name).Build(effect.CollectStats, "effect details").TrimEnd();
                Check(raw.Contains(turns.ToString()) && raw.Contains("正在流鼻血。") == (chinese && shows),
                    "The native template did not consume the expected psychic nosebleed value: " + raw);
                if (chinese || !shows)
                {
                    var panel = ReadStockEffectPanel(subject, effect);
                    string expected = Campfire.ProcessEffectDescription(raw, subject).TrimEnd().Replace("\n", "\n  ");
                    Check(panel.Details == expected && panel.Book.Contains(expected),
                        "Psychic battle details did not reach both native status panels: " + panel);
                }
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            TemplateFactory.Repository = repository;
            psychicBattleHasNosebleed = false;
            psychicBattleNoseChecks = 0;
        }
        Console.WriteLine("Psychic battle details: native symptom condition, canonical stats, Chinese template and both status panels.");
    }

    private static void VerifyCompositeEffectPanels(bool chinese, GameObject subject, GameObject container, Action<Effect> show, string directory)
    {
        const string mark = "〔第2轮〕";
        string Text(string zh, string en, bool marked = true) => chinese ? zh + (marked ? mark : "") : en;
        (string Details, string Book) CheckPanel(Effect effect, string expected)
        {
            var panel = ReadStockEffectPanel(subject, effect);
            string shown = Campfire.ProcessEffectDescription(expected, subject).TrimEnd().Replace("\n", "\n  ");
            Check(panel.Details == shown && panel.Book.Contains(shown), "Wrong composite status display for " + effect.GetType().Name + ": " + panel);
            return (panel.Details, panel.Book);
        }

        container.Render.DisplayName = chinese ? "{{Y|隔室}}" : "{{Y|chamber}}";
        foreach (bool swallowed in new[] { false, true })
        {
            IPart part = swallowed ? new Engulfing() : new Enclosing();
            part.ParentObject = container;
            container.AddPart(part, DoRegistration: false);
            void Set(string name, object value) => AccessTools.Field(part.GetType(), name).SetValue(part, value);
            foreach (var (periodic, target, stat, chance, failOnly, escape, exit) in new[] {
                (0, 0, "", 0, false, "", ""),
                (100, 0, "", 100, false, "", "\n离开会受到伤害。"),
                (25, 0, "", 35, false, "", "\n离开可能受到伤害。"),
                (100, 12, "Strength", 100, true, "\n能否脱身取决于力量。", "\n尝试离开而失败会受到伤害。"),
                (25, 12, "", 100, false, "\n离开不一定成功。", "\n尝试离开会受到伤害。"),
                (100, 12, "Agility", 31, true, "\n能否脱身取决于敏捷。", "\n尝试离开而失败可能受到伤害。"),
                (100, 12, "Intelligence", 31, false, "\n能否脱身取决于智力。", "\n尝试离开可能受到伤害。"),
            })
            {
                const string prefix = "{{C|告示}}";
                Set("EffectDescriptionPrefix", prefix);
                Set("EffectDescriptionPostfix", "Adds 10 levels to mental mutations.\n");
                Set("AVBonus", 2);
                Set("DVPenalty", 3);
                Set("Damage", "1d3");
                Set("DamageChance", periodic);
                Set("ExitSaveTarget", target);
                Set("ExitSaveStat", stat);
                Set("ExitDamageChance", chance);
                Set("ExitDamageFailOnly", failOnly);
                Effect effect = swallowed ? new Engulfed(container) : new Enclosed(container);
                show(effect);
                string raw = effect.GetDetails();
                string local = prefix + "护甲值 +2。\n闪避值 -3。"
                    + (periodic == 100 ? "\n定期造成伤害。" : periodic > 0 ? "\n可能定期造成伤害。" : "")
                    + (swallowed ? "\n挣脱前无法移动。" : "\n必须先花费一回合离开才能移动。")
                    + escape + exit + "\n精神变异等级提高 10 级。";
                CheckPanel(effect, Text(local, raw));
                string title = ReadStockEffectPanel(subject, effect).Name;
                Check(chinese ? ColorUtility.StripFormatting(title) == (swallowed ? "被隔室吞没" : "被关在隔室中") + mark
                    : title == effect.DisplayName, "The enclosure or engulfment title lost its name or English fallback: " + title);
                Check(effect.Duration > 0 && (swallowed ? ((Engulfed)effect).EngulfedBy : ((Enclosed)effect).EnclosedBy) == container,
                    "Reading a containment effect changed its owner or duration.");
            }
            var unknown = new Examiner { ParentObject = container, Complexity = 4, KeepTile = true, Unknown = null, Alternate = null };
            container.AddPart(unknown, DoRegistration: false);
            unknown.EpistemicStatus = 0;
            Set("MustBeUnderstood", true);
            Effect concealed = swallowed ? new Engulfed(container) : new Enclosed(container);
            show(concealed);
            string obscured = concealed.GetDetails();
            Check(!container.Understood() && obscured == null, "Unidentified containment exposed details: " + obscured
                + " / status " + container.GetEpistemicStatus() + " / player " + subject.IsPlayer());
            unknown.EpistemicStatus = 2;
            Check(container.Understood() && concealed.GetDetails() != null, "Examined containment no longer opens its details.");
            container.RemovePart(unknown);
            if (swallowed)
            {
                var movement = AccessTools.Method(typeof(Engulfed), nameof(Engulfed.HandleEvent), new[] { typeof(CanChangeMovementModeEvent) });
                var formatter = AccessTools.Method(AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.StatusFeedbackPatch"), "EngulfedBlocked");
                var posture = AccessTools.Method(typeof(Engulfed), nameof(Engulfed.FireEvent), new[] { typeof(Event) });
                Check(new[] { movement, posture }.All(method => PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(formatter)) == 1),
                    "Both stock swallowed failure outputs must bind exactly once.");
                var blocked = new Engulfed(container);
                show(blocked);
                var game = The.Game;
                try
                {
                    foreach (bool player in new[] { true, false })
                    foreach (bool message in new[] { true, false })
                    {
                        game.Player._Body = player ? subject : container;
                        feedback.PopupLogs = true;
                        feedback.Popups.Clear();
                        Check(!blocked.FireEvent(Event.New("CanChangeBodyPosition").SetFlag("ShowMessage", message))
                            && feedback.Popups.SequenceEqual(player && message
                                ? new[] { Text("你被{{Y|隔室}}吞在体内，无法这么做。", "You cannot do that while engulfed by "
                                    + container.the + container.ShortDisplayName + ".") } : Array.Empty<string>()),
                            "The stock swallowed posture popup gate or name changed: " + string.Join(",", feedback.Popups));
                        feedback.PopupLogs = false;
                        feedback.Popups.Clear();
                        Check(!blocked.HandleEvent(new CanChangeMovementModeEvent { Object = subject, ShowMessage = message })
                            && feedback.Popups.SequenceEqual(player && message
                                ? new[] { Text("你被{{Y|隔室}}吞在体内，无法这么做。", "You cannot do that while engulfed by "
                                    + container.t() + ".") } : Array.Empty<string>()),
                            "The stock swallowed movement popup gate or name changed: " + string.Join(",", feedback.Popups));
                    }
                }
                finally
                {
                    game.Player._Body = subject;
                    feedback.PopupLogs = false;
                }
            }
            container.RemovePart(part);
        }

        foreach (string amount in new[] { "1d2+1", "1d4+1d2" })
        foreach (bool internalBleeding in new[] { false, true })
        foreach (bool bandaged in new[] { false, true })
        {
            var bleed = new Bleeding { Damage = amount, Internal = internalBleeding, Bandaged = bandaged };
            show(bleed);
            string raw = bleed.GetDetails();
            string displayAmount = amount == "1d4+1d2" ? " " + amount + " " : amount;
            string local = "每回合受到" + displayAmount + "点伤害。" + (internalBleeding
                ? bandaged ? "内出血，已包扎。" : "内出血。" : bandaged ? "已包扎。" : "");
            CheckPanel(bleed, Text(local, raw));
            Check(bleed.Damage == amount && bleed.Bandaged == bandaged && bleed.Internal == internalBleeding,
                "Reading the bleeding details changed the effect's original fields.");
        }
        Console.WriteLine("Bleeding effect details: both stock panels, four clause combinations and compound dice.");

        using var receipt = new StreamWriter(Path.Combine(directory, "harmony-composite-fixed-details-" + (chinese ? "zh" : "en") + ".jsonl"));
        foreach (var (hurdle, pistol, enhanced, duration) in new[] {
            (false, false, false, 1), (false, true, false, 3), (true, false, true, 9999),
        })
        {
            IPart hurdlePart = hurdle ? new Tactics_Hurdle { ParentObject = subject } : null;
            IPart pistolPart = pistol ? new Pistol_SlingAndRun { ParentObject = subject } : null;
            if (hurdlePart != null) subject.AddPart(hurdlePart, DoRegistration: false);
            if (pistolPart != null) subject.AddPart(pistolPart, DoRegistration: false);
            subject.SetIntProperty("EnhancedSprint", enhanced ? 1 : 0);
            var running = new Running { Duration = duration, MovespeedBonus = 40 };
            show(running);
            string raw = running.GetDetails();
            string expected = chinese && !hurdle ? NativeParameterReplacers.StripRoundMarks(raw.Replace("-5 DV", "闪避值 -5")) + mark : raw;
            var panel = CheckPanel(running, expected);
            receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { route = "running", hurdle, pistol, enhanced, duration, raw, detail = panel.Details, book = panel.Book }));
            Check(!hurdle == raw.StartsWith("-5 DV", StringComparison.Ordinal) && running.Duration == duration
                && running.MovespeedBonus == 40 && (chinese ? raw.Contains("移动") : raw.Contains("move speed"))
                && (enhanced ? !raw.Contains("10") : raw.Contains("-10")), "The normal sprint branch changed: " + raw);
            if (chinese)
                Check(!Regex.IsMatch(expected, @"[a-zA-Z]", RegexOptions.IgnoreCase)
                    && (enhanced || expected.EndsWith("还剩 " + duration + " 回合。" + mark)),
                    "An existing sprint template retained an English word.");
            if (hurdlePart != null) subject.RemovePart(hurdlePart);
            if (pistolPart != null) subject.RemovePart(pistolPart);
        }
        subject.RemoveIntProperty("EnhancedSprint");

        var previousActor = statusBookActor;
        string previousName = statusBookActorName;
        statusBookActorName = subject.DisplayName;
        statusBookActor = subject;
        try
        {
            foreach (bool trueKin in new[] { false, true })
            {
                statusFixtureTrueKin = trueKin;
                var tonic = new Rubbergum_Tonic();
                show(tonic);
                string raw = tonic.GetDetails();
                string saving = SavingThrows.GetSaveBonusDescription(5, "Restraint") + "\n" + SavingThrows.GetSaveBonusDescription(-5, "Bleeding");
                int fraction = trueKin ? 25 : 50;
                string expected = "电击抗性 +100\n寒冷抗性 +" + (trueKin ? 50 : 25) + "\n护甲值 -1\n" + saving
                    + $"\n只承受 {fraction}% 的钝击伤害。\n只承受 {fraction}% 的坠落伤害。\n不会被抓住。";
                var panel = CheckPanel(tonic, Text(expected, raw));
                string name = chinese ? "{{rubbergum|胶齿}}药剂" + mark : tonic.GetDescription();
                Check(panel.Book.Contains("{{Y|\n" + name + "\n}}") && tonic.GetDescription() == "{{rubbergum|rubbergum}} tonic",
                    "The original Rubbergum entry lost its localized name or changed the stored text: " + panel.Book);
                receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { route = "rubbergum", trueKin, raw, detail = panel.Details, book = panel.Book }));
            }
        }
        finally
        {
            statusFixtureTrueKin = null;
            statusBookActor = previousActor;
            statusBookActorName = previousName;
        }

        var renderer = AccessTools.Method(AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.AbilityStatusText"), "EffectDetails");
        const string shamedBase = "闪避值 -4\n命中 -4\n意志 -4\n自我 -4";
        foreach (int speed in new[] { 0, 12 })
        {
            var shame = new Shamed { Penalty = 4, SpeedPenalty = speed };
            show(shame);
            CheckPanel(shame, Text(shamedBase + (speed == 0 ? "" : "\n迅捷 -12"), shame.GetDetails()));
        }
        var preview = new Shamed { Penalty = 4, SpeedPenaltyPercent = 15 };
        Check((string)renderer.Invoke(null, new object[] { preview }) == Text(shamedBase + "\n迅捷 -15%", preview.GetDetails()),
            "The detached shame preview changed its percentage.");
        foreach (var (penalty, canAct, expected) in new[] {
            (0, false, "无法行动。"), (100, true, "非移动动作的耗时为平时的 2 倍。"),
            (200, true, "非移动动作的耗时为平时的 3 倍。"),
            (30, true, "非移动动作的行动力消耗 +30%。"), (-20, true, "非移动动作的行动力消耗 -20%。"),
        })
        {
            var unpiloted = new Unpiloted(penalty, canAct);
            show(unpiloted);
            CheckPanel(unpiloted, Text(expected, unpiloted.GetDetails()));
            Check(unpiloted.SpeedPenaltyPercent == penalty && unpiloted.CanTakeAction == canAct, "Vehicle action flags changed during display.");
        }
        foreach (var (added, tier) in new[] { (true, 3), (false, 1), (false, 2) })
        {
            var effect = new ItemEffectBonusMutation<Teleportation> {
                DisplayName = "Teleportation granted", MutationDisplayName = "Teleportation", mutationWasAdded = added, Tier = tier,
            };
            show(effect);
            string expected = added ? "可以使用 3 级的传送。" : "传送的等级 +" + tier + "。";
            CheckPanel(effect, Text(expected, effect.GetDetails()));
            Check(effect.Tier == tier && effect.MutationDisplayName == "Teleportation", "Reading the grant rewrote the mutation identity or tier.");
        }
        string trigger = Text("［触发效果］", "[action takes place]");
        string unit = Text("［烹饪效果］", "[effect]");
        var action = new ProceduralCookingTriggeredAction();
        var ingredient = new ProceduralCookingEffectUnit();
        var meal = new ProceduralCookingEffectWithTrigger();
        meal.AddUnit(ingredient);
        meal.triggeredActions.Add(action);
        Check(action.GetNotification() == trigger && ingredient.GetTemplatedDescription() == unit
            && meal.GetTemplatedProceduralEffectDescription().Contains(trigger) && meal.GetProceduralEffectDescription().Contains(unit),
            "The cooking fallback failed in the original recipe or notification chain.");
        System.Console.WriteLine("Composite status panels: containment branches, sprint skills, both tonic genotypes, shame, vehicle, mutation grants and cooking fallbacks passed.");
    }
}
