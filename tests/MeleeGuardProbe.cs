using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ConsoleLib.Console;
using HarmonyLib;
using HallelujahJeff.QudZhWorkshopProbe;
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
using XRL.World.Parts.Mutation;
using XRL.World.Parts.Skill;
using Shield = XRL.World.Parts.Shield;

internal static partial class QuestPreviewProbe
{
    private sealed class GuardFixture
    {
        internal GameObject Attacker, Defender, Shield, Weapon;
        internal GetDefenderHitDiceEvent Dice;
        internal int? OverrideChance;
        internal int OriginalChance;
        internal bool Reject, CanMove = true;
        internal int Duration;
        internal readonly List<(string Stage, string Text, string Color, int AV)> Trace = new();

        internal void Record(string stage, string text = null, string color = null)
            => Trace.Add((stage, text, color, Dice?.AV ?? -1));
    }

    private sealed class ObserveShield : IPart
    {
        public override bool WantEvent(int id, int cascade)
            => id == PooledEvent<BeforeShieldBlockEvent>.ID || id == PooledEvent<AfterShieldBlockEvent>.ID
                || base.WantEvent(id, cascade);

        public override bool HandleEvent(BeforeShieldBlockEvent E)
        {
            var scene = guardFixture;
            bool defender = ParentObject == scene.Defender;
            Check(E.Attacker == scene.Attacker && E.Defender == scene.Defender && E.Weapon == scene.Weapon
                && E.Shield == scene.Shield && E.ShieldPart == scene.Shield.GetPart<Shield>(), "The shield check changed event arguments.");
            scene.Record(defender ? "before defender" : "before attacker");
            if (!defender)
                scene.OriginalChance = E.Chance;
            else if (scene.OverrideChance.HasValue)
                E.Chance = scene.OverrideChance.Value;
            return !defender || !scene.Reject;
        }

        public override bool HandleEvent(AfterShieldBlockEvent E)
        {
            var scene = guardFixture;
            Check(E.Attacker == scene.Attacker && E.Defender == scene.Defender && E.Weapon == scene.Weapon
                && E.Shield == scene.Shield && E.ShieldPart == scene.Shield.GetPart<Shield>(), "The shield result changed event arguments.");
            scene.Record(ParentObject == scene.Defender ? "after defender" : "after attacker");
            return true;
        }
    }

    private static GuardFixture guardFixture;
    private static GameObject guardVisible;
    private static GameObject guardHidden;

    private static void ObserveGuardDice(Combat __instance, GetDefenderHitDiceEvent E)
    {
        if (guardFixture != null && __instance.ParentObject == guardFixture.Defender)
            guardFixture.Dice = E;
    }

    private static bool ObserveGuardMove(GameObject __instance, Event E, ref bool __result)
    {
        if (guardFixture == null || __instance != guardFixture.Defender || guardFixture.CanMove || E.ID != "CanMoveExtremities")
            return true;
        __result = false;
        return false;
    }

    private static bool ObserveGuardParticle(GameObject __instance, string Text, char Color, bool IgnoreVisibility,
        float juiceDuration, float floatLength)
    {
        bool stun = Text == "*stunned*" || Text.StartsWith("*眩晕*", StringComparison.Ordinal);
        Check(__instance == (stun ? guardFixture.Attacker : guardFixture.Defender) && !IgnoreVisibility && juiceDuration == 1.5f && floatLength == -8f,
            "The original shield indicator target, visibility or duration changed.");
        guardFixture.Record(stun ? "stun particle" : "particle", Text, Color.ToString());
        return false;
    }

    private static bool ObserveGuardSound(GameObject __instance, string Clip, bool Combat, float Delay)
    {
        if (string.IsNullOrEmpty(Clip))
            return false;
        if (__instance == guardFixture.Attacker)
        {
            Check(Clip == "sfx_statusEffect_mentalImpairment" && !Combat && Delay == 0f,
                "The stun effect played a different sound or delay.");
            guardFixture.Record("stun sound");
            return false;
        }
        Check(__instance == guardFixture.Defender && Clip == "shield-test" && !Combat && Delay == 0.125f,
            "The shield played a different sound or delay.");
        guardFixture.Record("sound");
        return false;
    }

    private static void ObserveGuardStun(GameObject __instance, Effect E, GameObject Owner)
    {
        if (guardFixture != null && E is Stun stun)
        {
            Check(__instance == guardFixture.Attacker && stun.SaveTarget == 12 && Owner == null,
                "The shield effect moved or changed its save target.");
            guardFixture.Duration = stun.Duration;
            guardFixture.Record("stun");
        }
    }

    private static bool GuardVisibility(GameObject __instance, ref bool __result)
    {
        if (__instance != guardVisible && __instance != guardHidden)
            return true;
        __result = __instance == guardVisible;
        return false;
    }

    private static void VerifyMeleeGuards(bool chinese, XRLCore core)
    {
        const string mark = "〔第2轮〕";
        var renderer = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.MeleeNoticeText");
        if (renderer == null || AccessTools.Method(renderer, "ShieldBlock") == null)
            return;
        var dice = AccessTools.Method(typeof(Combat), nameof(Combat.HandleEvent), new[] { typeof(GetDefenderHitDiceEvent) });
        var reach = AccessTools.Method(typeof(Combat), nameof(Combat.PerformMeleeAttack));
        foreach (var (target, name, count) in new[] {
            (dice, "ShieldBlock", 1), (dice, "ShieldParticle", 1), (dice, "ShieldStagger", 2), (reach, "BlockedReach", 2),
        })
            Check(PatchProcessor.GetCurrentInstructions(target).Count(op => op.Calls(AccessTools.Method(renderer, name))) == count,
                "An original guard route did not bind: " + name);

        var fixture = new Harmony("hallelujahjeff.qud.zh.melee.guard.fixture");
        void Prefix(MethodBase target, string method, int priority = Priority.Last)
            => fixture.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), method)) { priority = priority });
        var previousGame = core.Game;
        var previousRandom = Stat.Rnd;
        int previousBlockCount = Combat.TrackShieldBlock;
        var previousPronouns = PronounSet.DefaultPlayer;
        var zone = new Zone(10, 10) { ZoneID = "JoppaWorld.1.1.1.1.10" };
        string playerName = chinese ? "旅人" : "Traveler";
        string guardName = chinese ? "{{R|沙卫}}" : "{{R|Sand Guard}}";
        string allyName = chinese ? "{{Y|同伴}}" : "{{Y|Companion}}";
        GameObject Person(string name, int x, bool proper = true)
        {
            var obj = new GameObject { Render = new Render { DisplayName = name, Visible = true }, GenderName = "neuter", PronounSetName = "" };
            GC.SuppressFinalize(obj);
            var blueprint = new GameObjectBlueprint { Name = name, Tags = new Dictionary<string, string>() };
            AccessTools.Field(typeof(GameObjectBlueprint), "_Proper").SetValue(blueprint, (bool?)proper);
            obj.SetBlueprint(blueprint);
            obj.Physics = new Physics { ParentObject = obj, _CurrentCell = zone.GetCell(x, 4) };
            return obj;
        }

        int cases = 0;
        try
        {
            Prefix(dice, nameof(ObserveGuardDice));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.FireEvent), new[] { typeof(Event) }), nameof(ObserveGuardMove));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.ParticleText),
                new[] { typeof(string), typeof(char), typeof(bool), typeof(float), typeof(float) }), nameof(ObserveGuardParticle));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.PlayWorldSound)), nameof(ObserveGuardSound));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.ApplyEffect)), nameof(ObserveGuardStun));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.IsVisible), Type.EmptyTypes), nameof(GuardVisibility), Priority.First);
            var game = Blank<XRLGame>();
            var player = Person(playerName, 4);
            game.Player = new GamePlayer { _Body = player };
            game.RegisteredEvents = EventRegistry.Get();
            game.ActionManager = new ActionManager();
            game.StringGameState = new Dictionary<string, string>();
            game.IntGameState = new Dictionary<string, int>();
            core.Game = game;
            PronounSet.DefaultPlayer = new PronounSet(_Subjective: "you", _Objective: "you", _PossessiveAdjective: "your");
            string Read(string zh, string en) => chinese ? zh + mark : en;

            (bool PlayerBlocks, bool PlayerAttacks, bool Named, int AV, int Strength, bool Stagger, bool Wall,
                int? Chance, bool Reject, bool CanMove, bool Spent, bool Lucky) ShieldCase(bool playerBlocks = true,
                bool playerAttacks = false, bool named = false, int armor = 4, int strength = 16, bool stagger = false,
                bool wall = false, int? chance = null, bool reject = false, bool canMove = true, bool spent = false, bool lucky = true)
                => (playerBlocks, playerAttacks, named, armor, strength, stagger, wall, chance, reject, canMove, spent, lucky);

            var scenarios = new[] {
                ShieldCase(),
                ShieldCase(lucky: false),
                ShieldCase(named: true, armor: 6, strength: 80, stagger: true, chance: 100),
                ShieldCase(playerBlocks: false, playerAttacks: true, armor: 5, strength: 80, stagger: true, chance: 100),
                ShieldCase(playerBlocks: false, armor: 3, strength: 80, stagger: true, chance: 100),
                ShieldCase(named: true, armor: 0, wall: true),
                ShieldCase(armor: -2, chance: 100),
                ShieldCase(named: true, armor: 2, strength: 18, stagger: true, chance: 100, lucky: false),
                ShieldCase(chance: 100, reject: true),
                ShieldCase(chance: 100, canMove: false),
                ShieldCase(chance: 100, spent: true),
            };
            foreach (var sample in scenarios)
            {
                var blocker = Person(sample.PlayerBlocks ? playerName : guardName, 4);
                var attacker = Person(sample.PlayerAttacks ? playerName : allyName, 5);
                game.Player._Body = sample.PlayerBlocks ? blocker : sample.PlayerAttacks ? attacker : player;
                game.ActionManager.SkipPlayerTurn = false;
                if (sample.PlayerAttacks)
                {
                    attacker.AddPart(new Brain { ParentObject = attacker }, DoRegistration: false);
                    foreach (var (name, amount) in new[] { ("Energy", 1000), ("DV", 6), ("Agility", 16) })
                        attacker.Statistics[name] = new Statistic(new StatisticBlueprint { Name = name, Minimum = -1000 }) {
                            _Value = amount, Owner = attacker,
                        };
                    attacker.Energy = attacker.GetStat("Energy");
                }
                string shieldName = sample.Named ? chinese ? "{{B|晨壁}}" : "{{B|Morning Wall}}"
                    : chinese ? "{{C|铁盾}}" : "{{C|iron shield}}";
                var shield = Person(shieldName, 6, sample.Named);
                string displayedShield = shieldName;
                if (chinese && sample.Named)
                {
                    shield.AddPart(new VisiblePartNameFixture { ParentObject = shield, Display = "{{B|饰纹晨壁〔本轮〕}}" }, DoRegistration: false);
                    displayedShield = "{{B|饰纹晨壁}}";
                }
                var shieldPart = new Shield { ParentObject = shield, AV = sample.AV, WornOn = "Hand" };
                shield.AddPart(shieldPart, DoRegistration: false);
                shield.SetStringProperty("BlockSound", "shield-test");
                shield.SetIntProperty("BlockSoundDelay", 125);
                var body = new Body { ParentObject = blocker };
                body._Body = new BodyPart(body) { Type = "Hand", _Equipped = shield };
                blocker.AddPart(body, DoRegistration: false);
                var combat = blocker.AddPart(new Combat { ParentObject = blocker }, DoRegistration: false);
                blocker.AddPart(new ObserveShield { ParentObject = blocker }, DoRegistration: false);
                attacker.AddPart(new ObserveShield { ParentObject = attacker }, DoRegistration: false);
                if (sample.Stagger)
                    blocker.AddPart(new Shield_StaggeringBlock { ParentObject = blocker }, DoRegistration: false);
                if (sample.Wall)
                    blocker.Effects.Add(new ShieldWall { Duration = 3 });
                if (sample.Spent)
                    shieldPart.Blocks = Combat.GetShieldBlocksPerTurn(blocker);
                int initialBlocks = shieldPart.Blocks;
                blocker.Statistics["Strength"] = new Statistic(new StatisticBlueprint { Name = "Strength", Minimum = 0 }) {
                    _Value = sample.Strength, Owner = blocker,
                };

                int baseChance = sample.Wall ? 100 : 25;
                int blockChance = sample.Chance ?? baseChance;
                int seed = Enumerable.Range(0, 200).First(n => (new Random(n).Next(1, 101) <= 25) == sample.Lucky);
                var baseline = new Random(seed);
                Stat.Rnd = new Random(seed);
                bool check = sample.CanMove && !sample.Spent;
                bool block = check && !sample.Reject && (blockChance >= 100 || (blockChance > 0 && baseline.Next(1, 101) <= blockChance));
                int stunChance = sample.Strength * 2 - 35;
                bool stagger = block && sample.Stagger && (stunChance >= 100 || (stunChance > 0 && baseline.Next(1, 101) <= stunChance));
                int duration = stagger ? baseline.Next(1, 3) : 0;
                guardFixture = new GuardFixture { Defender = blocker, Attacker = attacker, Shield = shield, Weapon = Person("weapon", 6),
                    Reject = sample.Reject, OverrideChance = sample.Chance, CanMove = sample.CanMove };
                int pen = 7, av = 10;
                bool blocked = false;
                Combat.TrackShieldBlock = 1;
                stepOutput.Clear();

                Check(GetDefenderHitDiceEvent.Process(ref pen, ref av, ref blocked, attacker, blocker, guardFixture.Weapon)
                    && Combat.TrackShieldBlock == (block ? 2 : 1) && shieldPart.Blocks == initialBlocks + (check ? 1 : 0)
                    && blocked == block && av == 10 + (block ? sample.AV : 0) && pen == 7 && guardFixture.Duration == duration
                    && Stat.Rnd.Next() == baseline.Next(), "Shield checks, AV, random sequence or stun duration changed.");
                Check(!check || guardFixture.OriginalChance == baseChance, "The original shield chance changed.");
                if (sample.PlayerAttacks)
                    Check(stagger && attacker.GetEffect<Stun>()?.Duration == duration && attacker.Energy.BaseValue == 0
                        && game.ActionManager.SkipPlayerTurn && Stats.GetCombatDV(attacker) <= 0,
                        "The original successful shield stun did not apply its effect, turn loss or DV penalty.");
                if (sample.Spent)
                {
                    combat.HandleEvent(new BeginTakeActionEvent());
                    Check(shieldPart.Blocks == 0, "The original per-turn block reset changed.");
                }

                var expected = new List<(string, string, string, int)>();
                if (check)
                {
                    expected.Add(("before attacker", null, null, 10));
                    expected.Add(("before defender", null, null, 10));
                }
                if (block)
                {
                    string signed = (sample.AV >= 0 ? "+" : "") + sample.AV;
                    if (sample.PlayerBlocks)
                    {
                        string oldName = sample.Named ? shield.ShortDisplayName : blocker.poss(shield);
                        expected.Add(("log", Read($"你用{displayedShield}格挡了攻击！（护甲值{signed}）",
                            $"You block with {oldName}! (+{sample.AV} AV)"), "g", 10));
                    }
                    expected.Add(("particle", Read($"*格挡（护甲值{signed}）", "*block (" + signed + " AV)"),
                        ColorCoding.ConsequentialColorChar(blocker).ToString(), 10));
                    expected.Add(("sound", null, null, 10));
                    if (stagger)
                    {
                        if (sample.PlayerBlocks)
                            expected.Add(("log", Read($"你用盾牌格挡，使{allyName}失去平衡！",
                                "You stagger " + attacker.t() + " with your shield block!"), "g", av));
                        else if (sample.PlayerAttacks)
                            expected.Add(("log", Read($"{guardName}的格挡使你失去平衡！",
                                "You are staggered by " + blocker.poss("block") + "!"), "r", av));
                        expected.Add(("stun", null, null, av));
                        if (sample.PlayerAttacks)
                        {
                            expected.Add(("stun sound", null, null, av));
                            expected.Add(("log", chinese ? "{{R|你眩晕了！}}" : "{{R|You are stunned!}}", null, av));
                            expected.Add(("stun particle", Read("*眩晕*", "*stunned*"),
                                ColorCoding.ConsequentialColorChar(null, attacker).ToString(), av));
                        }
                    }
                    expected.Add(("after attacker", null, null, av));
                    expected.Add(("after defender", null, null, av));
                }
                Check(guardFixture.Trace.SequenceEqual(expected), "Wrong shield display or event order: " + string.Join(" / ", guardFixture.Trace)
                    + " / expected " + string.Join(" / ", expected));
                cases++;
            }
            guardFixture = null;
            game.Player._Body = player;
            var other = Person(guardName, 5);
            var opponent = Person(allyName, 6);
            foreach (var (attacker, defender, flying, phased, ignoreFlight, visible) in new[] {
                (player, other, true, false, false, true), (player, other, false, true, false, true),
                (player, other, true, true, false, true), (player, other, true, true, true, true),
                (other, player, true, false, false, true), (other, player, false, true, false, true),
                (other, opponent, true, false, false, false), (other, player, false, true, false, false),
                (player, other, true, false, true, true), (player, other, false, false, false, true),
            })
            {
                defender.Effects.Clear();
                if (flying)
                    defender.Effects.Add(new Flying { Object = defender });
                if (phased)
                    defender.Effects.Add(new Phased(5) { Object = defender });
                guardVisible = visible ? attacker : null;
                guardHidden = visible ? null : attacker;
                stepOutput.Clear();
                Check(!Combat.PerformMeleeAttack(attacker, defender, IgnoreFlight: ignoreFlight),
                    "An unreachable or out-of-phase assault continued.");
                bool range = flying && !ignoreFlight;
                bool emits = visible && (range || phased);
                Check(stepOutput.Count == (emits ? 1 : 0), "Blocked melee visibility changed: " + string.Join(" / ", stepOutput));
                if (emits)
                {
                    string actorName = attacker.IsPlayer() ? "你" : guardName;
                    string targetName = defender.IsPlayer() ? "你" : guardName;
                    string expected = range ? Read(actorName + "够不到" + targetName + "。", attacker.T() + " cannot reach " + defender.t() + ".")
                        : Read(actorName + "的攻击穿过了" + targetName + "！", attacker.Poss("attack") + " passes through " + defender.t() + "!");
                    Check(stepOutput[0] == ("log", expected, true) && lastStepLogColor == null,
                        "The blocked melee route changed its name, message channel or color: " + stepOutput[0] + " / " + expected);
                }
                defender.Effects.Clear();
                cases++;
            }
            System.Console.WriteLine($"Melee guards: {cases} stock shield and reach scenarios with original chance, signed AV, stun duration and display order.");

            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.PlayWorldSound)), nameof(SkipConsumedUi), Priority.First);
            var route = typeof(HallelujahJeff.QudZhWorkshopProbe.NarrativeRoutePatch);
            Check(PatchProcessor.GetCurrentInstructions(AccessTools.Method(typeof(Combat), nameof(Combat.SwoopAttack)))
                .Count(op => op.Calls(AccessTools.Method(route, "Encode"))) == 1, "The original swoop notice did not bind.");
            foreach (var (attacker, visible, direction) in new[] {
                (player, true, "E"), (other, true, "E"), (other, false, "E"), (other, true, (string)null),
            })
            {
                guardVisible = visible ? attacker : null;
                guardHidden = visible ? null : attacker;
                attacker.SetIntProperty("SuspendFlight", 2);
                stepOutput.Clear();
                Check(!Combat.SwoopAttack(attacker, direction) && attacker.GetIntProperty("SuspendFlight") == 2
                    && Combat.TrackShieldBlock == 0, "An empty swoop changed the original return or flight state.");
                bool shown = visible && direction != null;
                string expected = Read((attacker == player ? "你" : guardName) + "俯冲出击。",
                    attacker == player ? "You swoop down to attack." : guardName + " swoops down to attack.");
                expected = ColorCoding.ConsequentialColorize(expected, attacker);
                Check(stepOutput.Count == (shown ? 1 : 0) && (!shown || lastStepLogColor == null
                    && stepOutput[0].Message == expected), "The native swoop gate or text changed: " + string.Join(" / ", stepOutput));
            }
            System.Console.WriteLine("Swoop notices: player, visible opponent, hidden opponent and cancel paths verified through the original method.");

            Prefix(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowFail)), nameof(CaptureConversationFailure));
            game.BooleanGameState = new Dictionary<string, bool> { [Flight.SWOOP_ATTACK_COMMAND_NAME] = true };
            VerifyFlightNotices(chinese, zone, player, Person, guardName);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            guardFixture = null;
            guardVisible = guardHidden = null;
            stepOutput.Clear();
            Combat.TrackShieldBlock = previousBlockCount;
            Stat.Rnd = previousRandom;
            PronounSet.DefaultPlayer = previousPronouns;
            core.Game = previousGame;
        }
    }

    private static void VerifyFlightNotices(bool chinese, Zone zone, GameObject player,
        Func<string, int, bool, GameObject> person, string guardName)
    {
        void AddBody(GameObject actor)
        {
            var body = new Body { ParentObject = actor };
            body._Body = new BodyPart(body) { Type = "Body" };
            actor.AddPart(body, DoRegistration: false);
        }
        var flight = new Wings { ParentObject = player };
        player.RequireAbilities();
        AddBody(player);
        zone.Z = 11;
        lastPopup = null;
        try
        {
            Check(!Flight.StartFlying(player, player, flight) && !flight.FlightFlying && !player.HasEffect<Flying>()
                && lastPopup == (chinese ? "你无法在地下飞行！" + StatusMark : "You can't fly underground!"),
                "The original underground flight gate or wording changed: " + lastPopup);
        }
        finally
        {
            zone.Z = 10;
            lastPopup = null;
        }

        stepOutput.Clear();
        Check(Flight.StartFlying(player, player, flight) && flight.FlightFlying && player.HasEffect<Flying>(),
            "The original takeoff did not apply flight to the player.");
        Check(stepOutput.Count == 1 && NativeParameterReplacers.StripRoundMarks(stepOutput[0].Message)
                == (chinese ? "你开始飞行！" : "You begin flying!"),
            "The original player takeoff or fixed message changed: " + string.Join(" / ", stepOutput));
        var swoop = player.GetActivatedAbilityByCommand(Flight.SWOOP_ATTACK_COMMAND_NAME);
        Check(swoop?.DisplayName == "Swoop" && AbilityStatusText.AbilityName(swoop) == (chinese ? "俯冲" : "Swoop"),
            "The original Swoop registration did not reach the existing ability name display.");
        Check(Flight.StopFlying(player, player, flight, Silent: true) && !flight.FlightFlying
            && player.GetActivatedAbilityByCommand(Flight.SWOOP_ATTACK_COMMAND_NAME) == null && stepOutput.Count == 1,
            "A silent landing changed the Swoop lifecycle or emitted a log.");

        var trainee = person(guardName, 5, true);
        trainee.RequireAbilities();
        foreach (var (source, raw, display) in new (IFlightSource Source, string Raw, string Display)[] {
            (new Wings(), "Fly", "飞行"),
            (new CyberneticsCathedra(), "Fly (Cathedra)", "飞行（主教座）"),
            (new MechanicalWings(), chinese ? "Fly (机械翅膀)" : "Fly (Mechanical Wings)", "飞行（机械翅膀）"),
            (new MechanicalWings { _FlightSourceDescription = "{{C|云翼}}", _FlightEvent = "FixtureFlight" }, "Fly ({{C|云翼}})", "飞行（{{C|云翼}}）"),
        })
        {
            Check(Flight.AbilitySetup(trainee, trainee, source), "The original flight source did not register its ability.");
            var entry = trainee.GetActivatedAbilityByCommand(source.FlightEvent);
            Check(entry?.DisplayName == raw && AbilityStatusText.AbilityName(entry) == (chinese ? display + StatusMark : raw)
                && Flight.AbilityTeardown(trainee, trainee, source) && trainee.GetActivatedAbilityByCommand(source.FlightEvent) == null,
                "Flight source name, markup or command changed: " + entry?.DisplayName);
        }

        foreach (bool visible in new[] { true, false })
        {
            foreach (string route in new[] { "Stop", "Land", "Fail" })
            {
                var observer = person(guardName, 5, true);
                AddBody(observer);
                if (route == "Land")
                    observer.GenderName = "equipment-plural";
                var wings = observer.AddPart(new Wings { ParentObject = observer }, DoRegistration: false);
                guardVisible = visible ? observer : null;
                guardHidden = visible ? null : observer;
                string takeoff = chinese ? guardName + "飞了起来。" + StatusMark : observer.Does("begin") + " flying.";
                stepOutput.Clear();
                Check(Flight.StartFlying(observer, observer, wings) && wings.FlightFlying && observer.HasEffect<Flying>()
                    && stepOutput.Count == (visible ? 1 : 0) && (!visible || stepOutput[0].Message == takeoff),
                    "The original observed takeoff or visibility changed: " + string.Join(" / ", stepOutput));
                string landing = chinese ? guardName + (route == "Fail" ? "摔到了地上。" : "落回了地面。") + StatusMark
                    : observer.Does(route == "Fail" ? "fall" : "return") + " to the ground.";
                stepOutput.Clear();
                switch (route)
                {
                    case "Stop": Check(Flight.StopFlying(observer, observer, wings), "Landing refused unexpectedly."); break;
                    case "Land": Flight.Land(observer); break;
                    case "Fail": Check(Flight.FailFlying(observer, observer, wings), "The original failure did not stop flight."); break;
                }
                Check(!wings.FlightFlying && !observer.HasEffect<Flying>() && stepOutput.Count == (visible ? 1 : 0)
                    && (!visible || stepOutput[0].Message == landing),
                    "The original observed " + route + " or visibility changed: " + string.Join(" / ", stepOutput));
            }
        }
        System.Console.WriteLine("Flight notices: underground refusal, Swoop, four flight source labels, visible and hidden takeoff, both landing paths and flight failure.");
    }
}
