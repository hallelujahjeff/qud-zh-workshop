using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Xml.Linq;
using ConsoleLib.Console;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using XRL;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Core;
using XRL.Language;
using XRL.Liquids;
using XRL.UI;
using XRL.World;
using XRL.World.Effects;
using XRL.World.Parts;
using XRL.World.Parts.Mutation;
using XRL.World.Text;

internal static partial class QuestPreviewProbe
{
    private static void VerifyDamageDeaths(bool chinese, XRLCore core, string stock, string catalog)
    {
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        var patch = AccessTools.TypeByName(ns + "DamageDeathText");
        if (patch == null)
            return;
        var capture = AccessTools.Method(patch, "RememberBuiltIn");
        var blueprintCapture = AccessTools.Method(patch, "BuildBlueprint");
        var source = AccessTools.Method(typeof(Physics), nameof(Physics.ProcessTakeDamage));
        var code = PatchProcessor.GetCurrentInstructions(source);
        Check(code.Count(op => op.Calls(capture)) == 1 && code.Count(op => op.Calls(blueprintCapture)) == 1,
            "Damage death capture did not bind to both stock routes.");
        var fallbackCapture = AccessTools.Method(patch, "RememberFallback");
        Check(PatchProcessor.GetCurrentInstructions(AccessTools.Method(typeof(Physics), nameof(Physics.CheckHP)))
            .Count(op => op.Calls(fallbackCapture)) == 2, "The stock health check did not bind both fallback reasons.");
        var popup = AccessTools.Method(patch, "Popup");
        var dated = AccessTools.Method(patch, "Dated");
        var score = AccessTools.Method(typeof(XRLCore), nameof(XRLCore.ConstructScore),
            new[] { typeof(string), typeof(TextBuilder), typeof(string).MakeByRefType() });

        var factory = (DamageTypesFactory)AccessTools.Field(typeof(DamageTypesFactory), "Instance").GetValue(null);
        LoadDamageTypes(chinese, factory, stock, catalog);

        var previous = core.Game;
        var fixture = new Harmony("hallelujahjeff.qud.zh.damage.death.fixture");
        void Prefix(MethodBase target, string method)
            => fixture.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), method)) { priority = Priority.Last });
        GameObject Creature(string name)
        {
            var creature = new GameObject { Render = new Render { DisplayName = name }, GenderName = "neuter", PronounSetName = "" };
            GC.SuppressFinalize(creature);
            creature.SetBlueprint(new GameObjectBlueprint { Name = name });
            creature.SetIntProperty("ProperNoun", 1);
            creature.Physics = new Physics { ParentObject = creature };
            return creature;
        }

        VerifyGasDamageNotices(chinese, core, stock, Creature);

        try
        {
            Prefix(AccessTools.Method(typeof(XRLCore), nameof(XRLCore.RenderBase)), nameof(SkipConsumedUi));
            Prefix(AccessTools.Method(typeof(AchievementInfo), nameof(AchievementInfo.Unlock)), nameof(SkipConsumedUi));
            Prefix(AccessTools.Method(typeof(CheckpointingSystem), nameof(CheckpointingSystem.ShowDeathMessage)), nameof(CaptureConsumedPopup));
            Prefix(AccessTools.Method(typeof(Qud.API.JournalAPI), nameof(Qud.API.JournalAPI.AddAccomplishment)), nameof(CaptureConsumedJournal));
            fixture.Patch(score, transpiler: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), nameof(ScoreCauseSlice))) {
                priority = Priority.Last
            });
            var player = Creature("Traveler");
            var attacker = Creature(chinese ? "{{R|赤鳞猎手}}" : "{{R|Redscale Hunter}}");
            var drop = Creature(chinese ? "{{Y|裂隙}}" : "{{Y|Crevasse}}");
            var health = new Statistic(new StatisticBlueprint { Name = "Hitpoints", Minimum = 0 }) { _Value = 100, Owner = player };
            player.Statistics["Hitpoints"] = health;
            core.Game = Blank<XRLGame>();
            core.Game.Player = new GamePlayer { _Body = player };
            core.Game.StringGameState = new Dictionary<string, string>();
            core.Game.IntGameState = new Dictionary<string, int>();
            core.Game.RegisteredEvents = EventRegistry.Get();
            core.Game.Turns = 42;
            core.Game.TimeTicks = Calendar.TurnsPerDay * 16L;
            core.Game.Running = true;
            var physics = player.Physics;

            (string Raw, string Popup, string Dated) Hit(string attributes, GameObject killer, string category = null,
                GameObject origin = null, string explicitReason = null, string message = null, string thirdPerson = "Other cause.")
            {
                health.Penalty = 0;
                var damage = new Damage(1);
                damage.AddAttributes(attributes + " IgnoreResist");
                if (category != null)
                {
                    damage.Blueprint = new DamageBlueprint();
                    damage.DeathCategory = category;
                }
                var request = Event.New("TakeDamage").SetParameter("Damage", damage)
                    .SetParameter("Owner", killer).SetParameter("Attacker", killer).SetParameter("DescribeAsFrom", origin)
                    .SetFlag("NoSetTarget", true);
                if (category == "Falling")
                {
                    // The falling blueprint's sentence differs from the stock generic damage fallback.
                    // Feed the equivalent legacy cause to the game's English localization comparison.
                    explicitReason = DeathCategoryBlueprint.Get(category).DeathMessageTemplate(player, request).ToString();
                }
                if (explicitReason != null)
                    request.SetParameter("DeathReason", explicitReason).SetParameter("ThirdPersonDeathReason", thirdPerson);
                if (message != null)
                    request.SetParameter("Message", message);
                Check(physics.ProcessTakeDamage(request) && player.hitpoints == 99 && damage.Amount == 1,
                    "Damage death display changed damage, event rejection or health.");
                string raw = physics.LastDeathReason;
                Check(ReferenceEquals(core.Game.DeathReason, raw) && request.GetStringParameter("DeathReason") == explicitReason,
                    "Damage death display changed the stock reason or request.");
                return (raw, (string)popup.Invoke(null, new object[] { player, raw }),
                    (string)dated.Invoke(null, new object[] { player, raw }));
            }

            void CheckDisplay((string Raw, string Popup, string Dated) result, string required)
            {
                if (!chinese)
                {
                    Check(result.Popup == null && result.Dated == null, "The English death route rendered Chinese.");
                    return;
                }
                foreach (string text in new[] { result.Popup, result.Dated })
                    Check(text != null && text.EndsWith(StatusMark, StringComparison.Ordinal)
                        && text.IndexOf(StatusMark, StringComparison.Ordinal) == text.Length - StatusMark.Length
                        && !text.Contains('=') && (required == null || text.Contains(required, StringComparison.Ordinal)),
                        "A damage death frame lost an argument or repeated a marker: " + text + " / " + result.Raw);
                Check(result.Dated.StartsWith(Calendar.GetMonth() + "月16日，", StringComparison.Ordinal),
                    "Damage death journal lost its original month or day: " + result.Dated);
            }

            int builtIn = 0;
            foreach (string attributes in new[] { "", "Heat NoBurn", "Heat", "Vaporized", "Cold", "Electric", "Acid",
                "Disintegration", "Plasma", "Laser", "Light", "Poison", "Bleeding", "Asphyxiation", "Metabolic",
                "Drain", "Psionic", "Mental", "Thorns", "Collision", "Bite" })
            {
                for (int flags = 0; flags < 16; flags++)
                {
                    var killer = (flags & 1) != 0 ? attacker : (flags & 4) != 0 ? player : null;
                    var result = Hit(attributes + ((flags & 2) != 0 ? " reflected" : "")
                        + ((flags & 4) != 0 ? " Accidental" : "") + ((flags & 8) != 0 ? " Illusion" : ""), killer);
                    CheckDisplay(result, killer == attacker ? "{{R|赤鳞猎手}}" : null);
                    if (chinese && (flags & 2) != 0)
                        Check(result.Popup.Contains("反弹伤害") && result.Dated.Contains("反弹伤害"), "Reflected damage lost its marker.");
                    builtIn++;
                }
            }
            int blueprints = 0;
            foreach (var (category, attributes) in new[] {
                ("Default", ""), ("Acid", "Acid"), ("Asphyxiation", "Asphyxiation"), ("Cold", "Cold"),
                ("Drain", "Drain"), ("Electric", "Electric"), ("Falling", "Crushing Falling"), ("Heat", "Heat"),
                ("HeatNoBurn", "Heat NoBurn"), ("Laser", "Laser"), ("Plasma", "Plasma"),
            })
            {
                foreach (bool attached in new[] { false, true })
                {
                    var result = Hit(attributes + " reflected Accidental", attached ? attacker : player, category, attached ? drop : null);
                    string name = category == "Falling" ? "{{Y|裂隙}}" : "{{R|赤鳞猎手}}";
                    CheckDisplay(result, attached ? name : null);
                    if (chinese && category != "Falling")
                        Check(result.Popup.Contains("反弹伤害"), "A stock blueprint lost the reflected argument.");
                    blueprints++;
                }
            }

            attacker.SetStringProperty("PlayerCopy", "true");
            attacker.SetStringProperty("PlayerCopyDescription", chinese ? "{{m|旅人的幽影}}" : "{{m|an echo of the traveler}}");
            var copied = Hit("Collision", attacker);
            CheckDisplay(copied, "{{m|旅人的幽影}}");
            Check(copied.Raw.Contains(attacker.GetStringProperty("PlayerCopyDescription"), StringComparison.Ordinal),
                "The player-copy source was rerendered instead of keeping the original description.");
            var custom = Hit("", null, explicitReason: copied.Raw);
            Check(custom.Popup == null && custom.Dated == null && ReferenceEquals(custom.Raw, copied.Raw),
                "An explicit cause reused an unrelated damage frame.");

            var cast = AccessTools.DeclaredMethod(typeof(XRL.World.Parts.Skill.Cudgel_Slam), nameof(XRL.World.Parts.Skill.Cudgel_Slam.Cast));
            var captureSlam = AccessTools.DeclaredMethod(typeof(SlamImpactNoticePatch), nameof(SlamImpactNoticePatch.Bind));
            Check(PatchProcessor.GetCurrentInstructions(cast).Count(op => op.Calls(captureSlam)) == 1,
                "The original slam damage call did not capture its weapon, source and wall count.");
            var slamWeapon = Creature(chinese ? "{{W|钨锤}}" : "{{W|tungsten hammer}}");
            var attackerName = CombatNoticeText.Actor(attacker);
            foreach (var (walls, message, english, cause, weapon) in new[] {
                (0, "from %o slam!", "from " + Grammar.MakePossessive(attacker.GetDisplayName(Short: true)) + " slam!", attackerName + "的猛击", (GameObject)null),
                (1, "from slamming into a wall!", "from slamming into a wall!", "撞上一堵墙", slamWeapon),
                (2, "from slamming into {{W|two}} walls!", "from slamming into {{W|two}} walls!", "撞上{{W|2}}堵墙", (GameObject)null),
                (5, "from slamming into {{r|five}} walls!", "from slamming into {{r|five}} walls!", "撞上{{r|5}}堵墙", slamWeapon),
            })
            {
                string rawReason = walls == 0 ? "You were slammed by the hunter." : "You were slammed into a wall by the hunter.";
                string rawMessage = SlamImpactNoticePatch.Bind(message, player, attacker, weapon, walls, rawReason);
                stepOutput.Clear();
                const string third = "It was @@slammed into a wall by the hunter.";
                var result = Hit("Crushing", attacker, explicitReason: rawReason, message: rawMessage, thirdPerson: third);
                Check(ReferenceEquals(result.Raw, rawReason) && physics.LastThirdPersonDeathReason == third && rawMessage == message,
                    "A slam display changed the stock damage message or death reason.");
                string action = chinese ? "你因" + cause + "受到1点伤害。" + StatusMark : "You take 1 damage " + english;
                Check(ColorUtility.StripFormatting(stepOutput.Single().Message) == ColorUtility.StripFormatting(action),
                    "The reviewed slam did not display its wall damage: " + stepOutput.Single().Message);
                CheckDisplay(result, walls == 0 ? "猛击致死" : "撞上" + walls + "堵墙");
                if (chinese && walls >= 2)
                    Check(stepOutput.Single().Message.Contains(walls == 2 ? "{{W|2}}" : "{{r|5}}"), "A slam wall count lost its original color.");
                if (walls == 5)
                {
                    core.Game.Running = true;
                    consumedJournal = null;
                    consumedPopup = default;
                    consumedRecovered = false;
                    Check(physics.CheckHP(0) && consumedPopup == (chinese ? result.Popup : result.Raw, true),
                        "The fatal slam lost the original popup route.");
                    string journal = chinese ? result.Dated
                        : "On the " + Calendar.GetDay() + " of " + Calendar.GetMonth() + ", " + char.ToLower(result.Raw[0]) + result.Raw[1..];
                    using var details = TextBuilder.Get();
                    core.ConstructScore(null, details, out string scoreReason);
                    Check(consumedJournal == journal && ReferenceEquals(scoreReason, rawReason) &&
                        details.ToString() == (chinese ? result.Popup : result.Raw) + "\n",
                        "The fatal slam's journal or final score lost its original source.");
                    core.Game.Running = true;
                    AccessTools.Field(typeof(GameObject), "Dying").SetValue(player, false);
                }
            }
            System.Console.WriteLine("Slam damage: original capture binding, 0/1/2/5 walls, optional weapon, stock death popup, journal and score.");

            foreach (var (category, recover) in new[] { ((string)null, false), ("Default", false), ("Acid", true) })
            {
                core.Game.Running = true;
                consumedJournal = null;
                consumedPopup = default;
                consumedRecovered = recover;
                var result = Hit(category == "Acid" ? "Acid reflected" : "reflected", attacker, category);
                Check(physics.CheckHP(0), "The stock health check did not enter the death branch.");
                Check(consumedPopup == (chinese ? result.Popup : result.Raw, true)
                    && core.Game.Running == recover && ReferenceEquals(result.Raw, core.Game.DeathReason),
                    "The stock death popup, checkpoint result or canonical cause changed.");
                string expected = chinese ? result.Dated
                    : "On the " + Calendar.GetDay() + " of " + Calendar.GetMonth() + ", " + char.ToLower(result.Raw[0]) + result.Raw.Substring(1);
                Check(consumedJournal == (recover ? null : expected), "The original dated death route changed: " + consumedJournal);
                if (!recover)
                {
                    using var details = TextBuilder.Get();
                    core.ConstructScore(null, details, out string cause);
                    Check(cause == result.Raw && details.ToString() == (chinese ? result.Popup : result.Raw) + "\n",
                        "The damage summary changed the canonical cause or its localized display.");
                }
            }

            attacker.RemoveStringProperty("PlayerCopy");
            foreach (bool self in new[] { false, true })
            {
                core.Game.Running = true;
                AccessTools.Field(typeof(GameObject), "Dying").SetValue(player, false);
                core.Game.DeathReason = null;
                physics.LastDeathReason = physics.LastThirdPersonDeathReason = null;
                physics.LastDamageAccidental = true;
                physics.LastDamagedBy = self ? player : attacker;
                consumedJournal = null;
                consumedPopup = default;
                consumedRecovered = false;
                Check(physics.CheckHP(0) && !core.Game.Running, "The original health check did not commit its fallback death.");
                string raw = core.Game.DeathReason;
                if (chinese)
                    Check(ColorUtility.StripFormatting(raw) == (self ? "你不慎杀死了自己。" : "你意外地被赤鳞猎手杀死了。"),
                        "The original health-check lookup did not use the existing Chinese template: " + raw);
                string zh = self ? "你意外杀死了自己。" + StatusMark : "你意外被{{R|赤鳞猎手}}杀死了。" + StatusMark;
                Check(ReferenceEquals(raw, physics.LastDeathReason)
                    && consumedPopup == (chinese ? zh : raw, true)
                    && consumedJournal == (chinese ? Calendar.GetMonth() + "月16日，" + zh
                        : "On the " + Calendar.GetDay() + " of " + Calendar.GetMonth() + ", " + char.ToLower(raw[0]) + raw.Substring(1)),
                    "The health fallback lost its original source or localized display: " + consumedPopup);
            }

            Prefix(AccessTools.Method(typeof(Physics), nameof(Physics.TeardownForDestroy)), nameof(SkipConsumedUi));
            foreach (var (logOnly, fromBlueprint) in new[] { (false, false), (true, false), (false, true), (true, true) })
            {
                string companionName = chinese ? "{{Y|绒尾}}" : "{{Y|Fuzz Tail}}";
                var companion = Creature(companionName);
                companion.Brain = new Brain { ParentObject = companion };
                var leader = (GameObjectReference)AccessTools.Field(typeof(Brain), "LeaderReference").GetValue(companion.Brain);
                leader.Object = player;
                companion.Statistics["Hitpoints"] = new Statistic(new StatisticBlueprint { Name = "Hitpoints", Minimum = 0 }) {
                    _Value = 100, Owner = companion
                };
                if (logOnly)
                    companion.SetIntProperty("NoFollowerDeathPopup", 1);
                var damage = new Damage(1);
                damage.AddAttributes(fromBlueprint ? "Cold IgnoreResist" : "Bite IgnoreResist");
                if (fromBlueprint)
                {
                    damage.Blueprint = new DamageBlueprint();
                    damage.DeathCategory = "Cold";
                }
                var request = Event.New("TakeDamage").SetParameter("Damage", damage)
                    .SetParameter("Owner", fromBlueprint ? attacker : player).SetFlag("NoSetTarget", true);
                Check(companion.Physics.ProcessTakeDamage(request) && companion.hitpoints == 99,
                    "The stock companion damage did not apply.");
                var companionPhysics = companion.Physics;
                string reason = companionPhysics.LastDeathReason;
                string thirdPerson = companionPhysics.LastThirdPersonDeathReason;
                lastPopup = null;
                stepOutput.Clear();
                Check(companion.Destroy(reason, ThirdPersonReason: thirdPerson), "The stock companion destroy path did not run.");
                string output = logOnly ? stepOutput.Single().Message : lastPopup;
                string zh = fromBlueprint ? "你的同伴{{Y|绒尾}}被{{R|赤鳞猎手}}冻死了。" : "你的同伴{{Y|绒尾}}被你咬死了。";
                Check(chinese ? output == zh + StatusMark
                       : output.StartsWith("Your companion, ") && output.Contains(companionName)
                         && output.Contains(fromBlueprint ? "frozen to death" : "bitten to death"),
                    "The companion notice lost its identity, cause or player-relative source: " + output);
                Check(logOnly ? lastPopup == null : stepOutput.Count == 0, "Companion death changed its original log channel.");
            }
            lastPopup = null;
            var other = Creature(chinese ? "{{Y|绒尾}}" : "{{Y|Fuzz Tail}}");
            other.Brain = new Brain { ParentObject = other };
            ((GameObjectReference)AccessTools.Field(typeof(Brain), "LeaderReference").GetValue(other.Brain)).Object = player;
            Check(other.Destroy(), "The original companion destroy failed without a reason.");
            Check(chinese ? lastPopup == "你的同伴{{Y|绒尾}}死了。" + StatusMark : lastPopup.EndsWith(", died."),
                "The stock default companion death text changed unexpectedly: " + lastPopup);
            System.Console.WriteLine($"Damage deaths: {builtIn} stock built-in inputs, {blueprints} blueprint branches, 2 health fallbacks, copy source, recovery, journal, score and companion channels.");
        }
        finally
        {
            core.Game = previous;
            fixture.UnpatchAll(fixture.Id);
        }
    }

    private static void LoadDamageTypes(bool chinese, DamageTypesFactory factory, string stock, string catalog)
    {
        const string root = "damageTypes";
        var roots = (Dictionary<string, List<DataFile>>)AccessTools.Field(typeof(DataManager), "XMLFilesByRoot").GetValue(null);
        var cache = AccessTools.Method(typeof(DataManager), "CacheFile");
        var mod = (ModInfo)FormatterServices.GetUninitializedObject(typeof(ModInfo));
        mod.ID = "hallelujahjeff_qud_zh_harmony_preview";
        mod.Manifest = new ModManifest();
        bool hadRoot = roots.Remove(root, out var prior);
        try
        {
            string overlay = Path.Combine(Path.GetDirectoryName(catalog), "DamageTypes.zh.xml");
            cache.Invoke(null, new object[] { Path.Combine(stock, "DamageTypes.xml"), null });
            cache.Invoke(null, new object[] { overlay, mod });
            var indexed = DataManager.GetXMLFilesWithRoot(root);
            indexed.Sort();
            Check(indexed.Count == (chinese ? 2 : 1) && (!chinese || indexed[1].Path == overlay),
                "The original XML index did not restrict the gas damage overlay to Chinese.");
            factory.Load();
            factory.Finish();
        }
        finally
        {
            roots.Remove(root);
            if (hadRoot)
                roots.Add(root, prior);
        }
    }

    private static bool damageUsesNativeEmit;
    private static bool expectStockGasDiagnostic;

    private sealed class PersistentBleedProbe : Bleeding
    {
        public override bool RecoveryChance(int ReduceSaveTargetBy = 1, bool ReduceFirst = false) => false;
    }

    private static bool circulatoryNoseAvailable;

    private static bool CirculatoryNoseFixture(ref bool __result)
    {
        __result = circulatoryNoseAvailable;
        return false;
    }

    private static void VerifyLifeDrainDamage(bool chinese, GameObject player, GameObject creator, Action<bool> reset)
    {
        var blueprint = DamageBlueprint.Get("LifeDrain");
        Check(blueprint.GetType() == typeof(DamageBlueprint) && blueprint.DeathCategory == "Drain"
            && blueprint.TerseMessage == null && blueprint.TerseMessageWithOrigin == null,
            "The life drain XML merge changed its category or terse behavior.");
        player.Flags |= 2;
        player.IsOrganic = true;
        creator.Statistics["Hitpoints"] = new Statistic(new StatisticBlueprint { Name = "Hitpoints", Minimum = 0 }) { Owner = creator, _Value = 100, Penalty = 5 };
        reset(false);
        var drain = new XRL.World.Effects.LifeDrain { Object = player, Drainer = creator, Damage = "2", Level = 100, Duration = 3 };
        bool accepted = drain.HandleEvent(EndTurnEvent.Instance);
        Check(accepted && player.hitpoints == 98 && creator.hitpoints == 97 && drain.Duration == 2,
            $"The original life drain tick diverged: accepted={accepted}, victim={player.hitpoints}, drainer={creator.hitpoints}, duration={drain.Duration}.");
        var request = liquidDamageRequest;
        Check(request.GetParameter<Damage>("Damage").Blueprint == blueprint && request.HasFlag("Indirect")
            && request.GetGameObjectParameter("Owner") == creator, "The life drain blueprint changed its original damage request.");
        string main = ColorUtility.StripFormatting(stepOutput.First().Message);
        Check(main == (chinese ? "你因向导的生命汲取受到2点伤害。" + StatusMark
            : "You take 2 damage from " + ColorUtility.StripFormatting(creator.poss("life drain")) + "."), "Wrong positive life-drain log: " + main);
        reset(false);
        expectStockGasDiagnostic = true;
        int damage = 0;
        blueprint.Apply(player, ref damage);
        string zero = ColorUtility.StripFormatting(stepOutput.Single().Message);
        Check(player.hitpoints == 100 && damage == 0 && zero == (chinese ? "你因生命汲取没有受到伤害。" + StatusMark : "You take 0 damage."),
            "Wrong zero or unowned life-drain log: " + zero);
        Console.WriteLine("Life drain damage: stock tick, owner, healing, zero, and native Chinese-only XML merge passed.");
    }

    private static void VerifyForcedPhaseDamage(bool chinese, GameObject player, GameObject stabilizer, Action<bool> reset)
    {
        var game = The.Game;
        var oldZoneManager = game.ZoneManager;
        game.ZoneManager = new ZoneManager { ActiveZone = player.CurrentZone };
        try
        {
            reset(false);
            var phased = new Phased(5) { Object = player };
            player.Effects.Add(phased);
            var check = new RealityStabilizeEvent { Effect = new RealityStabilized(100, stabilizer), Object = player };
            Check(phased.HandleEvent(check) && check.Relevant && check.CanDestroy && !player.HasEffect<Phased>(),
                "Forcible phasing did not follow the original removal step.");
            var damage = liquidDamageRequest.GetParameter<Damage>("Damage");
            string raw = liquidDamageRequest.GetStringParameter("Message");
            string last = ColorUtility.StripFormatting(stepOutput.Last().Message);
            Check(damage.Amount is >= 2 and <= 12 && player.hitpoints == 100 - damage.Amount && player.GetPhase() == 1
                && damage.HasAttribute("Phase") && damage.HasAttribute("Normality")
                && liquidDamageRequest.GetGameObjectParameter("Attacker") == stabilizer
                && last == (chinese ? "你被强行拉回原相位，受到了" + damage.Amount + "点伤害。" + StatusMark
                    : "You take " + damage.Amount + " damage " + raw),
                "Forcible phasing changed its normality damage or localized log: " + raw + " / " + last);
            foreach (bool fragment in new[] { true, false })
            {
                reset(false);
                damage = new Damage(0);
                damage.AddAttributes("Normality Phase Unavoidable IgnoreResist");
                var request = Event.New("TakeDamage").SetParameter("Damage", damage).SetParameter("Message", raw)
                    .SetFlag("NoSetTarget", true).SetFlag("NoDamageMessage", fragment);
                player.Physics.ProcessTakeDamage(request);
                string shown = ColorUtility.StripFormatting(stepOutput.Single().Message);
                Check(player.hitpoints == 100 && shown == (chinese
                    ? (fragment ? "，因被强行拉回原相位。" : "你被强行拉回原相位，未受伤。") + StatusMark
                    : fragment ? raw : "You take no damage " + raw),
                    "Forcible phasing lost its zero-damage or standalone fragment: " + shown);
            }
        }
        finally
        {
            game.ZoneManager = oldZoneManager;
        }
        Console.WriteLine("Forced phase: native stabilization event, phase return, source, randomized damage, zero and standalone fragment passed.");
    }

    private static void VerifyCirculatoryDamage(bool chinese, string stock, GameObject player, GameObject attacker, Action<bool> reset)
    {
        var registry = AccessTools.Field(typeof(LiquidVolume), "_Liquids");
        var previous = registry.GetValue(null);
        var liquids = new StringMap<BaseLiquid>();
        registry.SetValue(null, liquids);
        var source = XElement.Load(Path.Combine(stock, "Liquids.xml"));
        try
        {
            var initial = new Bleeding();
            Check(initial.DisplayName == "{{r|bleeding}}" && initial.GetDescription() ==
                (chinese ? "{{r|流血}}" + StatusMark : initial.DisplayName), "The initial bleeding label changed the original effect state.");
            foreach (var (name, term, noun, localizedTerm, localizedNoun, shown, nasal) in new[] {
                ("Blood", "bleeding", "bleed", "流血", "流血", "流血", "鼻出血"),
                ("GreenGoo", "oozing", "ooze", "正在渗漏", "软泥", "渗液", "鼻部渗液"),
                ("NeutronFlux", "fluxing", "fluxation", "流变", "流变物", "逸流", "鼻部逸流"),
                ("Ooze", "oozing", "ooze", "正在渗漏", "软泥", "渗液", "鼻部渗液"),
                ("Slime", "oozing", "ooze", "正在渗漏", "软泥", "渗液", "鼻部渗液"),
                ("Sludge", "oozing", "ooze", "正在渗漏", "软泥", "渗液", "鼻部渗液"),
            })
            {
                var node = source.Elements("liquid").Single(liquid => (string)liquid.Attribute("Name") == name);
                string slug = (string)node.Element("slug"), color = "g";
                Check((string)node.Element("circulatoryLossTerm") == term && (string)node.Element("circulatoryLossNoun") == noun,
                    "The supported liquid no longer supplies its original wound vocabulary: " + name);
                foreach (bool overlay in chinese ? new[] { false, true } : new[] { false })
                {
                    string loadedTerm = overlay ? localizedTerm : term, loadedNoun = overlay ? localizedNoun : noun;
                    var blueprint = Blank<LiquidBlueprint>();
                    blueprint.Colors = "gG";
                    blueprint.CirculatoryLossTerm = loadedTerm;
                    blueprint.CirculatoryLossNoun = loadedNoun;
                    var liquid = new BaseLiquid { ID = slug, Blueprint = blueprint };
                    liquids[slug] = liquid;
                    player.SetStringProperty("BleedLiquid", slug + "-1000");
                    var bleeding = new PersistentBleedProbe { Object = player, Damage = "2", Owner = attacker, Internal = true };
                    var label = new Bleeding { Object = player };
                    var nose = new Nosebleed { Object = player };
                    bleeding.SyncVersion();
                    label.SyncVersion();
                    nose.SyncVersion();
                    string Colored(string value) => "{{" + color + "|" + value + "}}";
                    Check(label.DisplayName == Colored(loadedTerm) && label.GetDescription() == (chinese ? Colored(shown) + StatusMark : Colored(term))
                        && nose.DisplayName == Colored("nose" + loadedNoun) && nose.GetDescription() == (chinese ? Colored(nasal) + StatusMark : Colored("nose" + noun))
                        && nose.GetStateDescription() == Colored(chinese ? "鼻部" + shown + StatusMark : "nasally " + term),
                        "Circulatory label lost its actual liquid, anatomy or color: " + label.GetDescription() + " / " + nose.GetStateDescription());
                    nose.Hemorrhage = true;
                    Check(nose.GetStateDescription() == Colored(chinese ? "脑部" + shown + StatusMark : "cerebrally " + term),
                        "Cerebral loss reused the nasal state or lost its color.");
                    reset(false);
                    bleeding.ProcessBleeding();
                    var request = liquidDamageRequest;
                    string plain = ColorUtility.StripFormatting(stepOutput.Single().Message);
                    Check(request.GetStringParameter("Message") == "from " + loadedTerm + "." && request.GetGameObjectParameter("Attacker") == attacker
                        && request.HasFlag("Indirect") && request.GetParameter<Damage>("Damage").HasAttribute("Bleeding")
                        && player.hitpoints == 98 && plain == (chinese ? "你因" + shown + "受到2点伤害。" + StatusMark
                            : "You take 2 damage from " + term + "."),
                        "Original bleed tick changed damage, source, raw event, or localized message: " + plain);
                }
            }
            var battle = new MemberOfPsychicBattle { turnsRemaining = 4 };
            var sunder = new SunderMind { ParentObject = attacker };
            foreach (var (hasNose, robot, term, shown) in new[] {
                (true, false, "nosebleed", "流鼻血"),
                (false, false, "hemorrhage", "脑出血"),
                (false, true, "processor leak", "处理器泄漏"),
            })
            {
                reset(false);
                circulatoryNoseAvailable = hasNose;
                var part = robot ? player.AddPart(new Robot { ParentObject = player }, DoRegistration: false) : null;
                try
                {
                    sunder.Nosebleed(player, battle);
                    var request = liquidDamageRequest;
                    string output = ColorUtility.StripFormatting(stepOutput.Single().Message);
                    Check(request.GetGameObjectParameter("Attacker") == attacker && request.GetGameObjectParameter("Owner") == attacker
                        && request.GetParameter<Damage>("Damage").HasAttribute("Circulatory") && player.hitpoints == 99
                        && request.GetStringParameter("DeathReason") == (chinese ? "你死于" + shown + "。" : "You died from a " + term + ".")
                        && (chinese ? output == "你因" + shown + "受到1点伤害。" + StatusMark
                            : output == "You take 1 damage from a " + term + "."),
                        "The original Sunder Mind producer lost cause, owner, damage or display: "
                        + request.GetStringParameter("Message") + " / " + output + " / " + request.GetStringParameter("DeathReason"));
                }
                finally
                {
                    if (part != null)
                        player.RemovePart(part);
                }
            }
            foreach (var (raw, attributes, shown, fragment) in new[] {
                ("from a nosebleed.", "Bleeding", "流鼻血", false),
                ("from a noseleak.", "Bleeding", "鼻部泄漏", false),
                ("from hemorrhaging.", "Bleeding", "大出血", false),
                ("from a hemorrhage.", "Physical Circulatory", "脑出血", false),
                ("from a processor leak.", "Physical Circulatory", "处理器泄漏", true),
                ("from a psychic attack.", "Physical Circulatory", "心灵攻击", false),
            })
            {
                reset(false);
                var damage = new Damage(0);
                damage.AddAttributes(attributes + " Unavoidable IgnoreResist");
                var request = Event.New("TakeDamage").SetParameter("Damage", damage).SetParameter("Message", raw)
                    .SetFlag("NoSetTarget", true).SetFlag("NoDamageMessage", fragment);
                player.Physics.ProcessTakeDamage(request);
                string output = ColorUtility.StripFormatting(stepOutput.Single().Message);
                Check(player.hitpoints == 100 && output == (chinese
                    ? (fragment ? "，源于" + shown + "。" : "你没有因" + shown + "受到伤害。") + StatusMark
                    : fragment ? raw : "You take no damage " + raw), "Zero/fragment damage had the wrong output: " + output);
            }
        }
        finally
        {
            player.RemoveStringProperty("BleedLiquid");
            registry.SetValue(null, previous);
        }
        Console.WriteLine("Circulatory damage: six stock liquids and installed aliases, original bleed ticks, nose and cerebral labels, zero damage and fragment outlets.");
    }

    private static void VerifyChargeDamageNotices(bool chinese, GameObject player, GameObject source, Action<bool> reset)
    {
        var producer = PatchProcessor.GetOriginalInstructions(AccessTools.DeclaredMethod(typeof(MultiHorns), nameof(MultiHorns.PerformCharge)));
        var takeDamage = AccessTools.Method(typeof(GameObject), nameof(GameObject.TakeDamage),
            new[] { typeof(int), typeof(string), typeof(string), typeof(string), typeof(string), typeof(GameObject),
                typeof(GameObject), typeof(GameObject), typeof(GameObject), typeof(GameObject), typeof(bool), typeof(bool),
                typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool),
                typeof(int), typeof(int), typeof(string), typeof(DamageBlueprint) });
        var inputs = new[] {
            ("from %t charge!", "$owner冲锋"),
            ("from being slammed into a wall by %t charge!", "被$owner冲锋撞到一堵墙上"),
            ("from being slammed into {{W|2}} walls by %t charge!", "被$owner冲锋撞到{{W|两}}堵墙上"),
            ("from being slammed into {{W|12}} walls by %t charge!", "被$owner冲锋撞到{{W|12}}堵墙上"),
        };
        Check(producer.Count(op => op.Calls(takeDamage)) == 1 && inputs.Take(3).All(row => producer.Any(op => op.LoadsConstant(row.Item1)))
            && producer.Any(op => op.LoadsConstant("from being slammed into {{W|"))
            && producer.Any(op => op.LoadsConstant("}} walls by %t charge!")), "The four original charge damage forms no longer share one consumer.");
        foreach (var (raw, pattern) in inputs)
        foreach (var (amount, fragment) in new[] { (7, false), (0, false), (7, true) })
            Sample(player, raw, pattern, source, "damage", "伤害", amount, fragment);
        Sample(player, inputs[0].Item1, inputs[0].Item2, player, "{{icy|cold damage}}", "{{icy|寒冷伤害}}", 1, false);
        Sample(player, inputs[1].Item1, inputs[1].Item2, null, "damage", "伤害", 0, false);
        source.Statistics["Hitpoints"] = new Statistic(new StatisticBlueprint { Name = "Hitpoints", Minimum = 0 }) { _Value = 100, Owner = source };
        try
        {
            Sample(source, inputs[0].Item1, inputs[0].Item2, player, "damage", "伤害", 7, false);
            Sample(player, inputs[2].Item1, inputs[2].Item2, source, "damage", "伤害", 0, false, silent: true);
        }
        finally
        {
            source.Statistics.Remove("Hitpoints");
        }
        Console.WriteLine("Wrecking Charge: four stock causes and twelve output forms, preserved damage and original owner references.");

        void Sample(GameObject target, string raw, string pattern, GameObject owner, string damageType, string translatedType,
            int amount, bool fragment, bool silent = false)
        {
            reset(false);
            var damage = new Damage(amount);
            damage.AddAttributes("Unavoidable IgnoreResist");
            var request = Event.New("TakeDamage").SetParameter("Damage", damage).SetParameter("Message", raw)
                .SetParameter("Owner", owner).SetParameter("Attacker", owner).SetParameter("ShowDamageType", damageType)
                .SetFlag("NoSetTarget", true).SetFlag("NoDamageMessage", fragment).SetFlag("SilentIfNoDamage", silent)
                .SetFlag("ShowForInanimate", target != player).SetFlag("IgnoreVisibility", target != player);
            bool result = target.Physics.ProcessTakeDamage(request);
            Check(result && target.hitpoints == 100 - amount && damage.Amount == amount
                && request.GetStringParameter("Message") == raw && request.GetGameObjectParameter("Owner") == owner,
                "Charge damage changed the HP or source.");
            if (silent)
            {
                Check(stepOutput.Count == 0, "The original silent charge request emitted a log.");
                return;
            }
            string possessive = owner == null ? "the" : owner == player ? "your" : "guide's";
            string english = raw.Replace("%t", possessive);
            if (!fragment)
                english = (target == player ? "You take " : "Guide takes ") + (amount > 0 ? amount + " " + damageType : "no damage") + " " + english;
            string cause = pattern.Replace("$owner", owner == null ? "" : owner == target ? "自己的" : owner == player ? "你的" : "{{R|向导}}的");
            string subject = target == player ? "你" : "{{R|向导}}";
            string localized = (fragment ? "，源于" + cause + "！"
                : amount > 0 ? subject + "因" + cause + "受到" + amount + "点" + translatedType + "！"
                    : subject + "没有因" + cause + "受到伤害！") + StatusMark;
            string actual = stepOutput.Count == 1 ? stepOutput[0].Message : string.Join(" / ", stepOutput);
            Check(stepOutput.Count == 1 && stepOutput[0].Channel == "log"
                && (chinese ? actual.Contains(localized, StringComparison.Ordinal)
                    : ColorUtility.StripFormatting(actual).Equals(ColorUtility.StripFormatting(english), StringComparison.OrdinalIgnoreCase)),
                "Charge damage changed the original color or output: " + actual + " / " + (chinese ? localized : english));
        }
    }

    private static void VerifyGasDamageNotices(bool chinese, XRLCore core, string stock, Func<string, GameObject> makeObject)
    {
        var config = XElement.Load(Path.Combine(stock, "ObjectBlueprints/PhysicalPhenomena.xml"));
        var previous = core.Game;
        var expectation = AccessTools.Field(typeof(XRL.World.Capabilities.Messaging), "NextMessageTest");
        object priorExpectation = expectation.GetValue(null);
        var fixture = new Harmony("hallelujahjeff.qud.zh.gas.damage.fixture");
        void Prefix(MethodBase target, string method)
            => fixture.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), method)));
        var player = makeObject(chinese ? "旅人" : "traveler");
        var creator = makeObject(chinese ? "{{R|向导}}" : "{{R|guide}}");
        var health = new Statistic(new StatisticBlueprint { Name = "Hitpoints", Minimum = 0 }) { _Value = 100, Owner = player };
        player.Statistics["Hitpoints"] = health;
        player.AddPart(player.Physics, DoRegistration: false);
        var zone = new Zone(80, 25);
        player.Physics._CurrentCell = zone.GetCell(4, 4);
        creator.Physics._CurrentCell = player.CurrentCell;

        void Start(bool terse)
        {
            core.Game.Player.Messages.Terse = terse;
            health.Penalty = 0;
            stepOutput.Clear();
            liquidDamageRequest = null;
            expectation.SetValue(null, null);
            expectStockGasDiagnostic = terse;
        }

        try
        {
            damageUsesNativeEmit = true;
            core.Game = Blank<XRLGame>();
            core.Game.Player = new GamePlayer { _Body = player };
            core.Game.StringGameState = new Dictionary<string, string>();
            core.Game.RegisteredEvents = EventRegistry.Get();
            liquidDamageTarget = player;
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.FireEvent), new[] { typeof(Event) }), nameof(RouteLiquidDamage));
            Prefix(AccessTools.Method(typeof(Damage), nameof(Damage.PlaySound)), nameof(SkipConsumedUi));
            Prefix(AccessTools.Method(typeof(Cell), nameof(Cell.IsVisible), Type.EmptyTypes), nameof(FixtureNoCellVisibility));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.CanHaveNosebleed)), nameof(CirculatoryNoseFixture));
            VerifyCirculatoryDamage(chinese, stock, player, creator, Start);
            VerifyChargeDamageNotices(chinese, player, creator, Start);
            foreach (var (objectName, blueprintName, cause, label) in new[] {
                ("AcidGas", "AcidGas", "{{G|acid}}", "{{G|酸雾}}"),
                ("DefoliantGas", "DefoliantGas", "{{y|defoliant}}", "{{y|脱叶剂}}"),
                ("FungicideGas", "FungicideGas", "{{y|fungicide}}", "{{y|杀真菌剂}}"),
                ("NormalityGas", "NormalityGas", "{{y|normality gas}}", "{{y|规常气体}}"),
                ("Plasma", "Plasma", "{{W|plasma}}", "{{W|等离子}}"),
            })
            {
                var row = config.Elements("object").Single(node => (string)node.Attribute("Name") == objectName)
                    .Elements("part").Single(node => (string)node.Attribute("Name") == "GasDamaging");
                var source = makeObject(objectName);
                source.Physics._CurrentCell = player.CurrentCell;
                var gas = source.AddPart(new Gas { ParentObject = source, _Density = 12 }, DoRegistration: false);
                var damaging = source.AddPart(new GasDamaging {
                    ParentObject = source, GasType = (string)row.Attribute("GasType"), DamageBlueprint = (string)row.Attribute("DamageBlueprint"),
                    TargetPart = (string)row.Attribute("TargetPart"), TargetTag = (string)row.Attribute("TargetTag"),
                    ExcludeTag = (string)row.Attribute("ExcludeTag"), Respiratory = (bool?)row.Attribute("Respiratory") ?? false,
                    CreatureDamageDivisor = (int?)row.Attribute("CreatureDamageDivisor") ?? 200,
                }, DoRegistration: false);
                if (damaging.TargetTag != null)
                {
                    Check(!damaging.Match(player), "The stock gas target gate did not exclude an unqualified target.");
                    player.SetIntProperty(damaging.TargetTag, 1);
                }
                var blueprint = DamageBlueprint.Get(blueprintName);
                string raw = "from the " + cause + "!";
                Check(damaging.DamageBlueprint == blueprintName && blueprint.Assert.Message == raw
                    && blueprint.TerseMessage == null && blueprint.TerseMessageWithOrigin == null,
                    "The gas overlay changed the stock assertion or terse availability.");
                foreach (bool terse in new[] { false, true })
                {
                    gas.Creator = terse ? null : creator;
                    Start(terse);
                    Check(damaging.ApplyDamagingGasWithResult(player), "Stock gas did not affect its qualified target.");
                    var request = liquidDamageRequest;
                    var damage = request.GetParameter<Damage>("Damage");
                    string text = chinese ? "你因" + label + "受到12点伤害！" + StatusMark : "You take 12 damage " + raw;
                    Check(damage.Blueprint == blueprint && damage.Amount == 12 && player.hitpoints == 88
                        && request.GetStringParameter("Message") == raw && request.GetGameObjectParameter("Source") == source
                        && request.GetGameObjectParameter("Owner") == gas.Creator && request.HasFlag("Indirect"),
                        "The stock gas altered HP, event source, assertion or ownership.");
                    Check(stepOutput.Count == (terse ? 0 : 1) && stepOutput.All(item => item.Message == "{{R|" + text + "}}"),
                        "Wrong gas damage display: " + string.Join(" / ", stepOutput) + " / " + text
                        + " / terse " + terse + " / template " + damage.MessageTemplate);
                    if (!terse)
                    {
                        string observer = damage.BuildMessage(creator, request).ToString();
                        string named = chinese ? "{{R|向导}}因" + label + "受到12点伤害！" + StatusMark
                            : "{{R|Guide}} takes 12 damage " + raw;
                        Check(ColorUtility.StripFormatting(observer) == ColorUtility.StripFormatting(named)
                            && (!chinese || observer == named), "Wrong named target in the gas blueprint: " + observer);
                    }
                }
                Start(false);
                expectStockGasDiagnostic = true;
                int zero = 0;
                blueprint.Apply(player, ref zero, Source: source, Owner: creator);
                string noDamage = chinese ? "你因" + label + "没有受到伤害！" + StatusMark : "You take 0 damage " + raw;
                Check(player.hitpoints == 100 && stepOutput.Count == 1 && stepOutput[0].Message == "{{R|" + noDamage + "}}",
                    "Wrong stock zero damage outlets: " + string.Join(" / ", stepOutput));
                if (damaging.TargetTag != null)
                    player.RemoveIntProperty(damaging.TargetTag);
            }

            var cloud = makeObject(chinese ? "{{C|气云}}〔本轮〕" : "cloud");
            cloud.Physics._CurrentCell = player.CurrentCell;
            cloud.AddPart(new Gas { ParentObject = cloud, Creator = creator, _Density = 4 }, DoRegistration: false);
            var legacy = cloud.AddPart(new GasDamaging {
                ParentObject = cloud, TargetPart = "Physics", DamageAttributes = "Acid Gas",
                Noun = chinese ? "酸" : "acid", MessageColor = "G",
            }, DoRegistration: false);
            Start(false);
            Check(legacy.ApplyDamagingGasWithResult(player) && stepOutput.Count == 1
                && stepOutput[0].Message == "{{R|" + (chinese ? "你因{{C|气云}}的{{G|酸雾}}受到4点伤害！" + StatusMark
                    : "You take 4 damage from " + Grammar.MakePossessive(cloud.t()) + " {{G|acid}}!") + "}}",
                "The gas fallback lost its original possessive branch: " + string.Join(" / ", stepOutput));
            cloud.Render.DisplayName = legacy.Noun;
            Start(false);
            string unowned = chinese ? "你因{{G|酸雾}}受到4点伤害！" + StatusMark : "You take 4 damage from the {{G|acid}}!";
            Check(legacy.ApplyDamagingGasWithResult(player) && stepOutput.Single().Message == "{{R|" + unowned + "}}",
                "The gas fallback added a possessive to the stock unowned message: " + string.Join(" / ", stepOutput));
            legacy.Noun = "custom gas fixture";
            Start(false);
            Check(legacy.ApplyDamagingGasWithResult(player) && stepOutput.Single().Message.Contains("custom gas fixture", StringComparison.Ordinal)
                && !stepOutput[0].Message.Contains(StatusMark), "An unknown configured gas was assigned a stock name.");
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.PlayWorldSound)), nameof(SkipConsumedUi));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.ParticleText),
                new[] { typeof(string), typeof(char), typeof(bool), typeof(float), typeof(float) }), nameof(SkipConsumedUi));
            VerifyLifeDrainDamage(chinese, player, creator, Start);
            VerifyForcedPhaseDamage(chinese, player, creator, Start);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            damageUsesNativeEmit = false;
            expectStockGasDiagnostic = false;
            expectation.SetValue(null, priorExpectation);
            liquidDamageTarget = null;
            liquidDamageRequest = null;
            stepOutput.Clear();
            core.Game = previous;
        }
        Console.WriteLine("Gas damage: five stock blueprints, detailed and terse branches, zero, source and legacy configured gas.");
    }
}
