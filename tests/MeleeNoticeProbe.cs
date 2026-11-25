using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using ConsoleLib.Console;
using HarmonyLib;
using XRL;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Core;
using XRL.Rules;
using XRL.World;
using XRL.World.Capabilities;
using XRL.World.Effects;
using XRL.World.Parts;
using XRL.World.Parts.Skill;

internal static partial class QuestPreviewProbe
{
    private sealed class MeleeFixture
    {
        internal GameObject Attacker, Defender, Weapon, Led, Indicated;
        internal bool Hidden, SilentMiss, CancelDamage, Zero, Suppress, CheckVisibility;
        internal int Hit, Penetrations;
        internal string RawHit, Override;
        internal (GameObject Actor, string Text, char Color)? Particle;
        internal List<int> ChargeDust;
        internal readonly List<string> Events = new List<string>();
    }

    private static MeleeFixture melee;
    private static List<(string Text, char Color, bool Always)> meleeBuilders;

    private static bool MeleeEvents(GameObject __instance, Event E, ref bool __result)
    {
        if (__instance != melee.Attacker && __instance != melee.Defender && __instance != melee.Weapon)
            return true;
        switch (E.ID)
        {
            case "AttackerGetDefenderDV":
                E.SetParameter("NaturalHitResult", 9).SetParameter("Result", melee.Hit).SetParameter("DV", 6);
                if (melee.SilentMiss)
                    E.SetParameter("NoMissMessage", 1);
                break;
            case "WeaponHit":
                E.SetParameter("Penetrations", melee.Penetrations);
                break;
            case "WeaponDealDamage":
                if (melee.Zero)
                    E.GetParameter<Damage>("Damage").Amount = 0;
                break;
            case "TakeDamage":
                melee.Events.Add("TakeDamage");
                melee.RawHit = E.GetStringParameter("Message");
                Check(E.HasFlag("NoDamageMessage") && E.GetGameObjectParameter("Attacker") == melee.Attacker
                    && E.GetGameObjectParameter("Defender") == melee.Defender && E.GetGameObjectParameter("Weapon") == melee.Weapon,
                    "The melee display hook changed damage event arguments.");
                var damage = E.GetParameter<Damage>("Damage");
                if (melee.CancelDamage)
                {
                    damage.SuppressionMessageDone = melee.Suppress;
                    __result = false;
                    return false;
                }
                if (melee.Override != null)
                    E.SetParameter("Message", melee.Override);
                E.SetFlag("IgnoreVisibility", !melee.CheckVisibility).SetFlag("NoSetTarget", true);
                __result = __instance.Physics.ProcessTakeDamage(E);
                Check(E.GetStringParameter("Message") == (melee.Override ?? melee.RawHit), "Damage processing rewrote the canonical melee text.");
                return false;
            case "AttackerMeleeMiss":
            case "AttackerAfterAttack":
                melee.Events.Add(E.ID);
                break;
        }
        return true;
    }

    private static bool MeleeVisible(GameObject __instance, ref bool __result)
    {
        if (__instance != melee.Attacker && __instance != melee.Defender)
            return true;
        __result = !melee.Hidden || __instance.IsPlayer();
        return false;
    }

    private static bool MeleeLed(GameObject __instance, ref bool __result)
    {
        __result = __instance == melee.Led;
        return false;
    }

    private static bool MeleeHostile(GameObject __instance, GameObject Object, ref bool __result)
    {
        __result = Object != __instance;
        return false;
    }

    private static bool MeleeIndicate(GameObject __instance, bool AsThreat)
    {
        Check(AsThreat && melee.Indicated == null, "The original melee indication changed.");
        melee.Indicated = __instance;
        return false;
    }

    private static bool MeleeParticle(GameObject __instance, string Text, char Color, bool IgnoreVisibility, float juiceDuration, float floatLength)
    {
        if (Text.StartsWith("*", StringComparison.Ordinal))
        {
            Check(!IgnoreVisibility && juiceDuration == 1.5f && floatLength == -8f && melee.Particle == null,
                "The critical particle's original visibility or timing changed.");
            melee.Particle = (__instance, Text, Color);
        }
        return false;
    }

    private static bool CleaveChargeDust(GameObject __instance, string Color, int Intensity)
    {
        Check(__instance == melee.Defender && Color == "&c" && Intensity == 15, "The original cleave charge effect changed.");
        melee.ChargeDust.Add(stepOutput.Count);
        return false;
    }

    private static void VerifyMeleeNotices(bool chinese, XRLCore core)
    {
        const string mark = "〔第2轮〕";
        var renderer = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.MeleeNoticeText");
        if (renderer == null)
            return;
        var method = AccessTools.Method(typeof(Combat), "MeleeAttackWithWeaponInternal");
        var code = PatchProcessor.GetCurrentInstructions(method);
        foreach (var (handler, count) in new[] { ("Interrupt", 3), ("Outcome", 9), ("RememberHit", 1), ("CriticalParticle", 1) })
            Check(code.Count(i => i.Calls(AccessTools.Method(renderer, handler))) == count, "Incomplete stock melee binding: " + handler);
        var fixture = new Harmony("hallelujahjeff.qud.zh.melee.fixture");
        void Prefix(MethodBase target, string name, int priority = Priority.Last)
            => fixture.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), name)) { priority = priority });
        var previous = core.Game;
        var previousRandom = Stat.Rnd;
        var previousChoiceRandom = Stat.Rand;
        var previousPronouns = PronounSet.DefaultPlayer;
        var previousWalk = core.PlayerWalking;
        var previousCause = GameObject.AutomoveInterruptBecause;
        var previousTurn = GameObject.AutomoveInterruptTurn;
        var statMap = (StringMap<StatisticBlueprint>)AccessTools.Field(typeof(IFactory<StatisticBlueprint>), "Valid").GetValue(null);
        var previousStats = new[] { "Strength", "Ego" }.ToDictionary(name => name,
            name => statMap.TryGetValue(name, out var stat) ? stat : null);
        var zone = new Zone(10, 10) { ZoneID = "JoppaWorld.1.1.1.1.10" };
        string foeName = chinese ? "{{R|夜猎手}}" : "{{R|Night Hunter}}";
        string weaponName = chinese ? "{{C|长剑}}" : "{{C|long sword}}";
        GameObject Person(string name, int y, bool proper)
        {
            var obj = new GameObject { Render = new Render { DisplayName = name, Visible = true }, GenderName = "neuter", PronounSetName = "" };
            GC.SuppressFinalize(obj);
            var blueprint = new GameObjectBlueprint { Name = name, Tags = new Dictionary<string, string>() };
            AccessTools.Field(typeof(GameObjectBlueprint), "_Proper").SetValue(blueprint, (bool?)proper);
            obj.SetBlueprint(blueprint);
            obj.Physics = new Physics { ParentObject = obj, _CurrentCell = zone.GetCell(4, y) };
            obj.Flags |= 2;
            foreach (var (stat, amount) in new[] { ("Hitpoints", 100), ("DV", 6), ("AV", 2), ("MA", 3), ("Strength", 16), ("Agility", 16), ("Ego", 16) })
                obj.Statistics[stat] = new Statistic(new StatisticBlueprint { Name = stat, Minimum = 0 }) { _Value = amount, Owner = obj };
            return obj;
        }

        try
        {
            statMap["Strength"] = new StatisticBlueprint { Name = "Strength" };
            statMap["Ego"] = new StatisticBlueprint { Name = "Ego", Mental = true };
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.FireEvent), new[] { typeof(Event) }), nameof(MeleeEvents));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.IsVisible), Type.EmptyTypes), nameof(MeleeVisible), Priority.First);
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.IsPlayerLedAndPerceptible), Type.EmptyTypes), nameof(MeleeLed));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.IsRelevantHostile)), nameof(MeleeHostile), Priority.First);
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.PlayWorldSound)), nameof(SkipConsumedUi));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.Indicate)), nameof(MeleeIndicate));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.ParticleBlip)), nameof(SkipConsumedUi));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.ParticleText),
                new[] { typeof(string), typeof(char), typeof(bool), typeof(float), typeof(float) }), nameof(MeleeParticle));

            var player = Person(chinese ? "旅人" : "Traveler", 4, true);
            var foe = Person(foeName, 3, true);
            var companion = Person(chinese ? "{{Y|翼}}" : "{{Y|Wing}}", 2, true);
            var weapon = Person(weaponName, 1, false);
            var meleePart = new MeleeWeapon { ParentObject = weapon, BaseDamage = "3", MaxStrengthBonus = 4, PenBonus = 4, Attributes = "IgnoreResist" };
            weapon.AddPart(meleePart, DoRegistration: false);
            var game = Blank<XRLGame>();
            game.Player = new GamePlayer { _Body = player };
            game.RegisteredEvents = EventRegistry.Get();
            game.StringGameState = new Dictionary<string, string>();
            game.IntGameState = new Dictionary<string, int>();
            game.Turns = 42;
            game.Running = true;
            core.Game = game;
            PronounSet.DefaultPlayer = new PronounSet(_Subjective: "you", _Objective: "you", _PossessiveAdjective: "your");
            meleeBuilders = new List<(string, char, bool)>();
            int samples = 0;
            long randomSignature = 17;

            (MeleeAttackResult Result, int Before, int After) Run(bool youAttack, bool terse, bool critical = false,
                int hit = 17, int pen = 2, bool active = false, GameObject led = null,
                bool hidden = false, bool silence = false, bool cancel = false, bool suppress = false,
                bool zero = false, bool mental = false, string replace = null, bool omitWeapon = false)
            {
                melee = new MeleeFixture {
                    Attacker = led != null ? led : youAttack ? player : foe, Defender = led != null ? foe : youAttack ? foe : player,
                    Weapon = weapon, Led = led, Hit = hit, Penetrations = pen, Hidden = hidden,
                    SilentMiss = silence, CancelDamage = cancel, Suppress = suppress, Zero = zero,
                    Override = replace, CheckVisibility = hidden && led == null,
                };
                if (led != null && !youAttack)
                    (melee.Attacker, melee.Defender) = (melee.Defender, melee.Attacker);
                meleePart.Stat = mental ? "Ego" : "Strength";
                foe.Physics._CurrentCell = zone.GetCell(4, hidden && led == null ? 1 : 3);
                game.Player.Messages.Terse = terse;
                core.PlayerWalking = active ? "?" : "";
                melee.Defender.Statistics["Hitpoints"].Penalty = 0;
                Stat.Rnd = new Random(7);
                Stat.Rand = new Random(31);
                GameObject.AutomoveInterruptBecause = null;
                stepOutput.Clear();
                meleeBuilders.Clear();
                int before = melee.Defender.hitpoints;
                var result = (MeleeAttackResult)method.Invoke(null, new object[] {
                    melee.Attacker, melee.Defender, omitWeapon ? null : weapon, null, critical ? "Critical" : "", 0, 0, 0, 0, 0, false, true,
                });
                samples++;
                randomSignature = unchecked((randomSignature * 31 + Stat.Rnd.Next()) * 31 + Stat.Rand.Next());
                return (result, before, melee.Defender.hitpoints);
            }

            string Strip(string value) => ColorUtility.StripFormatting(value).Trim();
            void Display(string actual, string zh, string en)
            {
                Check(Strip(actual) == (chinese ? Strip(zh) : Strip(en)), "Wrong melee output: " + actual + " / " + (chinese ? zh : en));
                if (chinese)
                    Check(!Regex.IsMatch(Strip(actual), @"%[A-Za-z]|\b(?:It|its|his|her|either|in his|a|the)\b"),
                        "Unresolved melee placeholder or English article: " + actual);
            }

            foreach (bool attack in new[] { true, false })
            foreach (bool terse in new[] { true, false })
            {
                var miss = Run(attack, terse, hit: 5);
                Check(miss.Result.Attacks == 1 && miss.Result.Hits == 0 && miss.After == miss.Before
                    && melee.Events.SequenceEqual(new[] { "AttackerMeleeMiss" }) && meleeBuilders.Count == 1,
                    "Original miss condition, damage or event order changed.");
                string local = attack ? terse ? "你没有命中！" : "你用长剑攻击，打空了！［命中检定 5，闪避值 6］"
                    : terse ? "夜猎手没击中你！" : "夜猎手用长剑攻击你，打空了！［命中检定 5，闪避值 6］";
                string english = attack ? terse ? "You miss!" : "You miss with " + player.its_(weapon) + "! [5 vs. 6]"
                    : terse ? foe.Does("miss") + " you!" : foe.Does("miss") + " you with " + foe.its_(weapon) + "! [5 vs. 6]";
                Display(meleeBuilders[0].Text, local, english);
                Check(meleeBuilders[0].Color == (attack && terse ? 'r' : ' ') && meleeBuilders[0].Always,
                    "The stock miss message lost its color or visibility options.");
            }
            Run(true, false, hit: 5, silence: true);
            Check(meleeBuilders.Count == 0 && stepOutput.Count == 0, "The original silent miss gained a message.");
            var nullWeapon = Run(true, false, omitWeapon: true);
            Check(nullWeapon.Result.Attacks == 0 && meleeBuilders.Count == 0 && stepOutput.Count == 0,
                "Missing stock melee weapon no longer returns before display.");

            foreach (bool attack in new[] { true, false })
            foreach (bool terse in new[] { true, false })
            foreach (bool critical in new[] { false, true })
            foreach (bool zero in new[] { false, true })
            {
                var hit = Run(attack, terse, critical, zero: zero);
                Check(hit.Result.Attacks == 1 && hit.Result.Hits == 1 && hit.Result.Penetrations == 4
                    && hit.Result.Criticals == (critical ? 1 : 0) && hit.Result.Damage == (zero ? 0 : 6)
                    && hit.Before - hit.After == hit.Result.Damage
                    && melee.Events.SequenceEqual(new[] { "TakeDamage", "AttackerAfterAttack" }) && stepOutput.Count == 1,
                    $"Stock melee outcomes changed: attacks {hit.Result.Attacks}, hits {hit.Result.Hits}, criticals {hit.Result.Criticals}, "
                    + $"penetrations {hit.Result.Penetrations}, damage {hit.Result.Damage}, HP {hit.Before}/{hit.After}, "
                    + string.Join(",", melee.Events) + " / " + melee.RawHit + " / " + string.Join(",", stepOutput));
                Check(melee.RawHit.StartsWith(attack ? "{{g|You" : "%T", StringComparison.Ordinal)
                    && !melee.RawHit.Contains(mark), "The canonical hit message changed.");
                Check(critical ? melee.Particle == (melee.Attacker, chinese ? "*暴击*" + mark : "*critical hit*",
                    ColorCoding.ConsequentialColorChar(melee.Attacker)) : melee.Particle == null,
                    "The original critical particle changed its sender, text or color.");
                string line = stepOutput[0].Message;
                string action = critical ? "暴击命中" : "命中";
                string detail = terse ? "" : "（×2）";
                string damage = zero ? "未造成伤害" : "造成6点伤害";
                string expected = attack ? "你" + (terse ? "" : "用长剑") + action + detail + "，" + damage + "！"
                    : "夜猎手" + (terse ? "" : "用长剑") + action + "你" + detail + "，" + damage + "。";
                if (!terse)
                    expected += "［命中检定 17］";
                Display(line, expected + mark, melee.RawHit.Replace("%T", foe.T(WithoutTitles: true, Short: true)));
                if (chinese && !terse)
                    Check(line.Contains("{{" + Stat.GetResultColor(2) + "|（×2）}}")
                        && line.Contains(weaponName), "The original melee penetration or weapon color was lost: " + line);
            }

            foreach (bool attack in new[] { true, false })
            foreach (bool terse in new[] { true, false })
            {
                var block = Run(attack, terse, pen: 0);
                Check(block.Result.Hits == 1 && block.Result.Penetrations == 0 && block.Before == block.After && stepOutput.Count == 1
                    && melee.RawHit == null, "The original blocked hit emitted a damage event.");
                string local = attack ? terse ? "你没能穿透夜猎手的护甲。" : "你用长剑没能穿透夜猎手的护甲。［命中检定 17］"
                    : terse ? "夜猎手没能穿透你的护甲。" : "夜猎手用长剑没能穿透你的护甲！［命中检定 17］";
                string english = attack ? terse ? "You don't penetrate " + foe.poss("armor") + "."
                    : "You don't penetrate " + foe.poss("armor") + " with " + player.its_(weapon) + ". [17]"
                    : terse ? foe.Does("don't") + " penetrate your armor." : foe.Does("don't") + " penetrate your armor with " + foe.its_(weapon) + "! [17]";
                Display(stepOutput[0].Message, local + mark, english);
                Check(lastStepLogColor == (attack ? "r" : null), "The original armor block color changed.");
            }

            foreach (bool attack in new[] { true, false })
            {
                var canceled = Run(attack, false, cancel: true);
                Check(canceled.Before == canceled.After && stepOutput.Count == 1 && melee.RawHit != null,
                    "A rejected damage event changed HP or emitted extra logs.");
                Display(stepOutput[0].Message, (attack ? "你的攻击" : "夜猎手的攻击") + "没能造成伤害！［命中检定 17］" + mark,
                    attack ? "You fail to deal damage with your attack! [17]" : foe.Does("fail") + " to deal damage with " + foe.its + " attack! [17]");
            }
            Run(true, false, cancel: true, suppress: true);
            Check(stepOutput.Count == 0, "The original suppressed no-damage notice was emitted.");
            Run(true, false, mental: true);
            Check(stepOutput.FirstOrDefault().Message != null, "The original mental-inapplicable notice did not fire.");
            Display(stepOutput[0].Message, "你的精神攻击对夜猎手不起作用。" + mark, "Your mental attack does not affect " + foe.t() + ".");
            const string custom = "{{W|Other mod text.}}";
            Run(false, false, replace: custom);
            Check(stepOutput.Count == 1 && stepOutput[0].Message == custom, "A rewritten damage message received the old melee translation.");

            Run(false, true, hit: 5, active: true);
            string cause = "you are under attack by " + foe.an();
            Check(meleeBuilders.Count == 2 && melee.Indicated == foe && !AutoAct.IsActive() && GameObject.AutomoveInterruptBecause == cause
                && GameObject.AutomoveInterruptTurn == game.Turns, "The direct melee interrupt did not preserve state or order.");
            Display(meleeBuilders[0].Text, "因为夜猎手正在攻击你，你停止了探索。" + mark, "You stop exploring because " + cause + ".");
            foreach (bool ledAttacker in new[] { true, false })
            foreach (bool heard in new[] { false, true })
            {
                Run(ledAttacker, false, hit: 5, active: true, led: companion, hidden: heard);
                Check(meleeBuilders.Count == 1 && melee.Indicated == companion && !AutoAct.IsActive() && GameObject.AutomoveInterruptBecause.Contains(" fighting"),
                    "The companion melee interrupt did not preserve the original gate or cause.");
                Display(meleeBuilders[0].Text, heard ? "因为你听见翼在北边战斗，你停止了探索。" + mark
                    : "因为你看见翼正在战斗，你停止了探索。" + mark, "You stop exploring because " + GameObject.AutomoveInterruptBecause + ".");
            }
            Run(true, false, hidden: true);
            Check(stepOutput.Count == 0 && melee.RawHit != null, "A hidden stock hit became visible.");
            if (chinese)
            {
                var remember = AccessTools.Method(renderer, "RememberHit");
                var display = AccessTools.Method(renderer, "DisplayHit");
                game.Player.Messages.Terse = false;
                foreach (bool attack in new[] { true, false })
                foreach (bool critical in new[] { false, true })
                foreach (int damage in new[] { 0, 6 })
                {
                    string raw = new string("Unarmed message fixture".ToCharArray());
                    var attacker = attack ? player : foe;
                    var target = attack ? foe : player;
                    Check(ReferenceEquals(raw, remember.Invoke(null, new object[] {
                        raw, attacker, target, null, critical, 2, new Damage(damage), "y", 17,
                    })), "The optional unarmed form changed its input.");
                    string actual = (string)display.Invoke(null, new object[] { raw, attacker, target });
                    string expected = (attack ? "你" : "夜猎手") + "徒手" + (critical ? "暴击命中" : "命中")
                        + (attack ? "" : "你") + "（×2），" + (damage > 0 ? "造成6点伤害" : "未造成伤害") + (attack ? "！" : "。")
                        + "［命中检定 17］" + mark;
                    Display(actual, expected, "");
                }
                var outcome = AccessTools.Method(renderer, "Outcome");
                foreach (var (id, expected) in new[] {
                    ("LOC-002864", "你没能穿透夜猎手的护甲。{{y|［命中检定 17］}}"),
                    ("LOC-002867", "夜猎手没能穿透你的护甲！［命中检定 17］"),
                })
                {
                    bool attack = id == "LOC-002864";
                    string actual = (string)outcome.Invoke(null,
                        new object[] { "Unarmed fallback", id, attack ? player : foe, attack ? foe : player, null, 17 });
                    Check(actual.Contains(foeName) && actual.EndsWith(mark, StringComparison.Ordinal),
                        "The optional armor form lost its colored opponent or end marker.");
                    Display(actual, expected + mark, "");
                }
                var translateCause = AccessTools.Method(renderer, "InterruptText");
                foreach (var (raw, zh) in new[] {
                    ("you hear the " + companion.Render.DisplayName + " fighting", "你听见翼正在战斗"),
                    ("you see the " + companion.Render.DisplayName + " fighting above", "你看见翼在上方战斗"),
                })
                    Display((string)translateCause.Invoke(null, new object[] { raw }), zh + mark, "");
            }
            System.Console.WriteLine($"Melee notices: {samples} stock attacks with unchanged damage events, original visibility, rolls, colors and interruptions.");
            System.Console.WriteLine($"Melee random signature: {randomSignature}");

            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.DustPuff)), nameof(CleaveChargeDust));
            player.AddPart(new Cudgel_ChargingStrike { ParentObject = player }, DoRegistration: false);
            foe.AddPart(new Brain { ParentObject = foe }, DoRegistration: false);
            foe.Statistics["Energy"] = new Statistic(new StatisticBlueprint { Name = "Energy", Minimum = 0 })
                { Owner = foe, _Value = 1000 };
            foe.Energy = foe.GetStat("Energy");
            foe.Physics._CurrentCell = zone.GetCell(4, 3);
            foreach (bool mental in new[] { false, true })
            foreach (bool charge in new[] { false, true })
            {
                melee = new MeleeFixture { Attacker = player, Defender = foe, Weapon = weapon, ChargeDust = new List<int>() };
                meleePart.Stat = mental ? "Ego" : "Strength";
                string armor = mental ? "MA" : "AV";
                string properties = charge ? "Charging" : null;
                int original = foe.Stat(armor);
                int penalty = charge ? 2 : 1;
                stepOutput.Clear();
                Axe_Cleave.PerformCleave(player, foe, weapon, Properties: properties, Chance: 0, MaxAVPenalty: 3);
                Check(foe.Stat(armor) == original && stepOutput.Count == 0 && melee.Particle == null && melee.ChargeDust.Count == 0,
                    "Failed cleave emitted text or a changed penalty.");
                Axe_Cleave.PerformCleave(player, foe, weapon, Properties: properties, Chance: 100, MaxAVPenalty: 3);
                var effect = foe.Effects.OfType<IShatterEffect>().SingleOrDefault();
                Check(effect != null && foe.Stat(armor) == original - penalty && effect.GetPenalty() == penalty
                    && effect.GetOwner() == player && effect.Duration == 300 && melee.Particle?.Actor == foe,
                    $"Cleave did not apply the original armor effect or particle: {armor}, charge {charge}, stat {original}/{foe.Stat(armor)}, "
                    + $"effect {effect?.GetPenalty()}, particle {melee.Particle}, log {string.Join(",", stepOutput)}.");
                Check(stepOutput.Count == (charge ? 2 : 1) && melee.ChargeDust.SequenceEqual(charge ? new[] { 1 } : Array.Empty<int>()),
                    "Wrong original cleave log and charge order: " + string.Join(",", stepOutput));
                string target = mental ? "精神护甲" : "护甲";
                string english = mental ? "mental armor" : "armor";
                string attack = stepOutput.Last().Message;
                string coloredFoe = foeName[..^2];
                Display(attack, "你劈开了夜猎手的" + target + "。", player.Does("cleave") + " through " + foe.poss(english) + ".");
                Check(attack.Contains(coloredFoe) && lastStepLogColor == null, "Wrong ordinary cleave name or log color: " + attack);
                if (charge)
                {
                    string bonus = stepOutput[0].Message;
                    Display(bonus, "借冲锋之势，你的长剑更加深入地劈开了夜猎手的" + target + "。",
                        "The momentum from your charge causes your " + weapon.ShortDisplayNameSingle + " to cleave deeper through " + foe.poss(english) + ".");
                    Check(bonus.Contains(coloredFoe) && bonus.Contains(weaponName), "Wrong charging cleave name colors: " + bonus);
                }
                Check(foe.RemoveEffect(effect) && foe.Stat(armor) == original, "Cleave failed to restore the original armor value.");
            }
            System.Console.WriteLine("Cleave logs: normal and charging cleave in both armor types, native terms, color and original order passed.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            melee = null;
            meleeBuilders = null;
            stepOutput.Clear();
            core.PlayerWalking = previousWalk;
            core.Game = previous;
            GameObject.AutomoveInterruptBecause = previousCause;
            GameObject.AutomoveInterruptTurn = previousTurn;
            Stat.Rnd = previousRandom;
            Stat.Rand = previousChoiceRandom;
            PronounSet.DefaultPlayer = previousPronouns;
            foreach (var entry in previousStats)
                if (entry.Value == null)
                    statMap.Remove(entry.Key);
                else
                    statMap[entry.Key] = entry.Value;
        }
    }
}
