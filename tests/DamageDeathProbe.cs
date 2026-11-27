using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using ConsoleLib.Console;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using XRL;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Core;
using XRL.Formatting;
using XRL.Language;
using XRL.Liquids;
using XRL.Rules;
using XRL.Serialization;
using XRL.UI;
using XRL.World;
using XRL.World.Capabilities;
using XRL.World.Effects;
using XRL.World.Parts;
using XRL.World.Parts.Mutation;
using XRL.World.Parts.Skill;
using XRL.World.Text;

internal static partial class QuestPreviewProbe
{
    private static void VerifyPhysicsReadDeathProjection(GameObject basis)
    {
        TypeFormat.InitializeRepository();
        var cache = new FastSerialization.Cache(32);
        using var writer = new SerializationWriter(cache);
        writer.Start(XRLGame.SaveVersion);
        var saved = new Physics {
            Owner = "fixture native owner", LastDeathReason = "fixture native death", LastDeathCategory = "fixture category",
        };
        saved.Write(basis, writer);
        writer.FinalizeWrite();
        cache.MemoryStream.Position = 0;
        using var reader = new SerializationReader(cache);
        reader.Start();

        var existing = new Physics();
        var unrelated = new Physics();
        var entries = AccessTools.DeclaredField(typeof(DamageDeathText), "Causes").GetValue(null);
        var type = entries.GetType();
        var add = AccessTools.DeclaredMethod(type, "Add");
        var remove = AccessTools.DeclaredMethod(type, "Remove");
        var cause = AccessTools.Inner(typeof(DamageDeathText), "Cause");
        add.Invoke(entries, new[] { existing, Activator.CreateInstance(cause, nonPublic: true) });
        add.Invoke(entries, new[] { unrelated, Activator.CreateInstance(cause, nonPublic: true) });
        existing.Read(basis, reader);
        Check(!(bool)remove.Invoke(entries, new object[] { existing }) && (bool)remove.Invoke(entries, new object[] { unrelated })
            && existing.Owner == saved.Owner && existing.LastDeathReason == saved.LastDeathReason
            && existing.LastDeathCategory == saved.LastDeathCategory,
            "Reading the physical part kept a stale death projection, changed the original fields or cleared another object.");
        Console.WriteLine("Damage cause read: original physical serialization, expired display cause and unrelated object retained.");
    }

    private static void VerifyPhysicsResetDeathProjection(bool chinese, GameObject player, GameObject attacker)
    {
        var previous = player.Physics;
        var physics = new Physics { ParentObject = player, LastDamagedBy = attacker };
        string raw = new string("Stored death cause lifecycle fixture".ToCharArray());
        try
        {
            player.Physics = physics;
            physics.LastDeathReason = raw;
            DamageDeathText.RememberFallback(raw, physics, self: false);
            Check((DamageDeathText.Popup(player, raw) != null) == chinese
                && (DamageDeathText.Dated(player, raw) != null) == chinese,
                "The original death cause did not reach both stored display outlets.");
            physics.Reset();
            Check(physics.LastDeathReason == "" && physics.LastDamagedBy == null,
                "Physics reset changed its native cause or actor clear.");
            physics.ParentObject = player;
            physics.LastDeathReason = raw;
            Check(DamageDeathText.Popup(player, raw) == null && DamageDeathText.Dated(player, raw) == null,
                "Reusing Physics exposed the previous occupant's localized death cause.");
        }
        finally
        {
            DamageDeathText.Forget(physics);
            player.Physics = previous;
        }
        Console.WriteLine("Physics reset death projection: both original display outlets clear on reuse and keep the raw cause.");
    }

    private static void VerifyDamageDeaths(bool chinese, XRLCore core, string stock, string catalog, string auditDirectory)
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

        VerifyGasDamageNotices(chinese, core, stock, catalog, Creature, auditDirectory);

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
            VerifyPhysicsReadDeathProjection(player);
            VerifyPhysicsResetDeathProjection(chinese, player, attacker);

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

            var sunderMod = Blank<ModInfo>();
            sunderMod.ID = ScopedStringLoadPatch.ModId;
            WithProbeStringLayer(chinese, () => new[] { Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml") },
                () => VerifySunderDeathJournals(chinese, core, player, Creature, health), sunderMod, standaloneOnly: true);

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

    private static readonly List<string> sunderFinalPopups = new();
    private static GameObject sunderFinalVictim;
    private static Event sunderFinalDamage;

    private static bool CaptureSunderFinalPopup(string Message)
    {
        sunderFinalPopups.Add(Message);
        return true;
    }

    private static bool RouteSunderFinalDamage(GameObject __instance, Event E, ref bool __result)
    {
        if (__instance != sunderFinalVictim || E.ID != "TakeDamage")
            return true;
        Check(sunderFinalDamage == null, "The original Sunder Mind fired more than one damage request.");
        sunderFinalDamage = E;
        __result = __instance.IsPlayer() && __instance.Physics.ProcessTakeDamage(E);
        return false;
    }

    private static void VerifySunderDeathJournals(bool chinese, XRLCore core, GameObject player, Func<string, GameObject> creature, Statistic health)
    {
        var fixture = new Harmony("qudzh.verify.sunder-final");
        void Prefix(MethodBase method, string probe) => fixture.Patch(method,
            prefix: new HarmonyMethod(typeof(QuestPreviewProbe), probe) { priority = Priority.First });
        var game = core.Game;
        bool shieldWasDisabled = MentalShield.Disabled;
        var zone = new Zone(10, 10) { ZoneID = "JoppaWorld.2.3.1.1.10" };
        var playerCell = player.Physics._CurrentCell;
        var attacker = creature(chinese ? "{{R|心灵猎手}}〔本轮〕" : "{{R|mind hunter}}");
        var observer = creature(chinese ? "{{W|旅伴}}" : "{{W|companion}}");
        attacker.Physics._CurrentCell = zone.GetCell(3, 4);
        observer.Physics._CurrentCell = zone.GetCell(5, 4);
        observer.Statistics["Hitpoints"] = new Statistic(new StatisticBlueprint { Name = "Hitpoints", Minimum = 0 }) { _Value = 100, Owner = observer };
        var dying = AccessTools.Field(typeof(GameObject), "Dying");
        void Reset(GameObject target, int hp)
        {
            sunderFinalVictim = target;
            sunderFinalDamage = null;
            sunderFinalPopups.Clear();
            stepOutput.Clear();
            game.Running = true;
            game.DeathReason = null;
            health.Penalty = 100 - hp;
            dying.SetValue(player, false);
            consumedJournal = null;
            consumedPopup = default;
            consumedRecovered = false;
        }
        void VerifyJournal(string zh)
        {
            string raw = sunderFinalDamage.GetStringParameter("DeathReason");
            if (game.Running && player.hitpoints <= 0)
                Check(player.Physics.CheckHP(player.hitpoints), "The original health check missed a fatal Sunder Mind hit.");
            Check(!game.Running && ReferenceEquals(game.DeathReason, raw) && consumedPopup == (raw, true),
                $"The Sunder Mind death changed the original reason, decision or popup: {raw} / {game.DeathReason} / {consumedPopup} / HP {player.hitpoints}");
            string expected = chinese ? Calendar.GetMonth() + "月16日，" + zh + StatusMark
                : "On the " + Calendar.GetDay() + " of " + Calendar.GetMonth() + ", " + char.ToLower(raw[0]) + raw[1..];
            Check(consumedJournal == expected, "The original Sunder Mind death missed its dated journal: " + consumedJournal + " / " + expected);
        }
        try
        {
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.FireEvent), new[] { typeof(Event) }), nameof(RouteSunderFinalDamage));
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.IsVisible), Type.EmptyTypes), nameof(FixtureArcVisibility));
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.PlayWorldSound)), nameof(SkipConsumedUi));
            Prefix(AccessTools.DeclaredMethod(typeof(Damage), nameof(Damage.PlaySound)), nameof(SkipConsumedUi));
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.CanHaveNosebleed)), nameof(CirculatoryNoseFixture));
            Prefix(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.Show)), nameof(CaptureSunderFinalPopup));
            player.Physics._CurrentCell = zone.GetCell(4, 4);
            player.Render.Visible = attacker.Render.Visible = true;
            MentalShield.Disabled = true;
            var attackerShield = attacker.AddPart(new MentalShield(), DoRegistration: false);
            foreach (var (target, visible) in new[] { (player, true), (observer, true), (observer, false) })
            {
                var shield = target.AddPart(new MentalShield(), DoRegistration: false);
                try
                {
                    Reset(target, 100);
                    target.Render.Visible = visible;
                    var attack = new MemberOfPsychicBattle(target, true) { Object = attacker };
                    var defense = new MemberOfPsychicBattle(attacker, false) { Object = target };
                    attacker.Effects.Add(attack);
                    target.Effects.Add(defense);
                    var sunder = new SunderMind { ParentObject = attacker, activeRounds = 1, accruedDamage = 125, activeTarget = target.Reference() };
                    sunder.Tick();
                    Check(sunder.activeRounds == 0 && sunder.activeTarget == null && !attacker.Effects.Contains(attack)
                        && !target.Effects.Contains(defense) && sunderFinalDamage != null,
                        "The Sunder Mind final tick skipped damage or did not end the original psychic battle.");
                    var damage = sunderFinalDamage.GetParameter<Damage>("Damage");
                    Check(damage.Amount == 125 && damage.HasAttribute("Mental") && damage.HasAttribute("Psionic")
                        && sunderFinalDamage.GetGameObjectParameter("Attacker") == attacker && sunderFinalDamage.GetGameObjectParameter("Owner") == attacker,
                        "The Sunder Mind final tick changed its original damage, flags or attacker.");
                    if (target == player)
                    {
                        Check(sunderFinalPopups.SequenceEqual(chinese ? new[] { "你对自我的感知被拉扯撕裂，仿佛承受了十亿年地质般的重压。", "你的头爆开了！" }
                            : new[] { "Your sense of self is pulled apart by what feels like a billion years of geologic pressure.", "Your head explodes!" }),
                            "The original player did not receive both head-explosion popups in order: " + string.Join(" / ", sunderFinalPopups));
                        VerifyJournal("{{R|心灵猎手}}炸开了你的头。");
                    }
                    else
                    {
                        Check(sunderFinalPopups.Count == 0 && stepOutput.Count == (visible ? 1 : 0)
                            && (!visible || (chinese ? stepOutput[0].Message == "{{W|旅伴}}的头爆开了！"
                                : ColorUtility.StripFormatting(stepOutput[0].Message).Equals("Companion's head explodes!", StringComparison.OrdinalIgnoreCase))),
                            "The original observer head-explosion log lost its name, language or visibility: " + string.Join(" / ", stepOutput));
                    }
                }
                finally { target.RemovePart(shield); }
            }
            attacker.RemovePart(attackerShield);

            foreach (var (nose, robot, reason) in new[] { (true, false, "鼻出血"), (false, true, "处理器泄漏"), (false, false, "脑出血") })
            {
                Reset(player, 1);
                circulatoryNoseAvailable = nose;
                var machine = robot ? player.AddPart(new Robot(), DoRegistration: false) : null;
                try
                {
                    new SunderMind { ParentObject = attacker }.Nosebleed(player, new MemberOfPsychicBattle { turnsRemaining = 4 });
                    Check(sunderFinalDamage?.GetParameter<Damage>("Damage").Amount == 1 && sunderFinalPopups.Count == 0,
                        "The original Sunder Mind circulatory damage changed its amount or emitted head-explosion popups.");
                    VerifyJournal("你死于" + reason + "。");
                }
                finally { if (machine != null) player.RemovePart(machine); }
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            MentalShield.Disabled = shieldWasDisabled;
            player.Physics._CurrentCell = playerCell;
            sunderFinalVictim = null;
            sunderFinalDamage = null;
            sunderFinalPopups.Clear();
            dying.SetValue(player, false);
            game.Running = true;
        }
        Console.WriteLine("Sunder Mind death: original final-tick player and observer channels, three circulatory causes and four dated journal variants.");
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
                "The original XML index did not restrict the damage message overlay to Chinese.");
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

    private static void VerifyBlueprintDamageMessages(bool chinese, string stock, string catalog, GameObject player,
        GameObject origin, GameObject item, GameObject other, Action<bool> reset, string directory)
    {
        var source = XElement.Load(Path.Combine(stock, "DamageTypes.xml"));
        var overlay = XElement.Load(Path.Combine(Path.GetDirectoryName(catalog), "DamageTypes.zh.xml"));
        using var receipt = new StreamWriter(Path.Combine(directory, "harmony-blueprint-damage-sink-" + (chinese ? "zh" : "en") + ".jsonl"));
        var health = new Statistic(new StatisticBlueprint { Name = "Hitpoints", Minimum = 0 }) { _Value = 100, Owner = other };
        other.Statistics["Hitpoints"] = health;
        other.Render.Visible = false;
        int fields = 0;
        foreach (var definition in source.Elements("damage"))
        {
            string name = (string)definition.Attribute("Name");
            var blueprint = DamageBlueprint.Get(name);
            var translated = overlay.Elements("damage").SingleOrDefault(node => (string)node.Attribute("Name") == name);
            if (translated == null)
            {
                var parent = DamageBlueprint.Get((string)definition.Attribute("Inherits"));
                Check(blueprint.Message == parent.Message && blueprint.MessageWithOrigin == parent.MessageWithOrigin,
                    "An inherited damage definition lost its parent messages: " + name);
                continue;
            }
            var messages = new[] { ("message", blueprint.Message), ("messageWithOrigin", blueprint.MessageWithOrigin),
                ("terseMessage", blueprint.TerseMessage), ("terseMessageWithOrigin", blueprint.TerseMessageWithOrigin) };
            bool? lastTerse = null;
            foreach (var (tag, template) in messages)
            {
                string raw = (string)definition.Element(tag);
                string localized = (string)translated.Element(tag);
                string site = name + "." + tag;
                Check((raw == null) == (localized == null) && template == (chinese ? localized : raw),
                    "The native damage loader changed a stock field or fallback: " + site);
                if (raw == null)
                    continue;
                bool withOrigin = tag.EndsWith("WithOrigin", StringComparison.Ordinal);
                bool terse = tag.StartsWith("terse", StringComparison.Ordinal);
                foreach (int amount in new[] { 0, 1, 12 })
                {
                    reset(terse);
                    var damage = new Damage(amount, blueprint);
                    damage.AddAttribute("IgnoreResist");
                    var request = Event.New("TakeDamage").SetParameter("Damage", damage).SetParameter("Penetrations", 2)
                        .SetFlag("NoSetTarget", true);
                    if (withOrigin)
                        request.SetParameter("Owner", origin).SetParameter("Source", item);
                    string direct = damage.BuildMessage(player, request).ToString();
                    string observer = damage.BuildMessage(other, request).ToString();
                    if (chinese)
                    {
                        foreach (var (text, subject) in new[] { (direct, "你"), (observer, "{{g|盐背龟}}") })
                        {
                            string plain = Regex.Replace(Markup.Strip(text), @"\([x×]\d+\)", "");
                            Check(text.StartsWith(subject, StringComparison.Ordinal) && text.EndsWith(StatusMark, StringComparison.Ordinal)
                                && text.IndexOf(StatusMark, StringComparison.Ordinal) == text.Length - StatusMark.Length
                                && (amount == 0 ? plain.Contains("0点") || plain.Contains("没有受到伤害")
                                    : plain.Contains(amount + "点"))
                                && !Regex.IsMatch(plain, @"[A-Za-z]|<undefined|[=%]")
                                && (!template.Contains("reviewZhDamageItem") || text.Contains("{{R|向导}}的{{C|铁剑}}")),
                                "Incomplete damage variables for " + site + ": " + text);
                        }
                    }
                    else
                    {
                        Check(direct == DamageBlueprint.BuildTemplate(raw, null, player, request).ToString()
                            && observer == DamageBlueprint.BuildTemplate(raw, null, other, request).ToString()
                            && !direct.Contains(StatusMark), "English damage no longer renders the original " + site);
                    }
                    // Bare fixture events have no legacy death reason for the stock comparison.
                    request.SetParameter("DeathReason", blueprint.DeathMessageTemplate(player, request).ToString());
                    Check(damage.BuildMessage(player, request).ToString() == direct
                        && player.Physics.ProcessTakeDamage(request) && player.hitpoints == 100 - amount
                        && stepOutput.Single().Message == "{{R|" + direct + "}}",
                        "The native damage log disagrees with the rendered field: " + site + " / " + string.Join(" / ", stepOutput));
                    Record("player", direct, stepOutput[0].Message, player.hitpoints);
                    if (amount == 1)
                    {
                        reset(terse);
                        request.SetFlag("UsePopups", true);
                        lastPopup = null;
                        Check(player.Physics.ProcessTakeDamage(request) && player.hitpoints == 99
                            && lastPopup == "{{R|" + direct + "}}" && stepOutput.Count == 0,
                            "The configured damage popup changed its channel or text: " + site + " / " + lastPopup);
                        Record("popup", direct, lastPopup, player.hitpoints);
                        lastPopup = null;
                        request.SetFlag("UsePopups", false).SetFlag("ShowForInanimate", true).SetFlag("ShowUninvolved", true);
                        request.SetParameter("ThirdPersonDeathReason", blueprint.DeathMessageTemplate(other, request).ToString());
                        foreach (bool visible in new[] { true, false })
                        {
                            reset(terse);
                            health.Penalty = 0;
                            request.SetFlag("IgnoreVisibility", visible);
                            Check(other.Physics.ProcessTakeDamage(request) && other.hitpoints == 99
                                && (visible ? stepOutput.Count == 1 && stepOutput[0].Message == observer : stepOutput.Count == 0),
                                "The configured damage observer changed its visibility or text: " + site + " / " + string.Join(" / ", stepOutput));
                            Record(visible ? "observer" : "hidden", observer, visible ? stepOutput[0].Message : null, other.hitpoints);
                        }
                    }

                    void Record(string route, string rendered, string text, int hp)
                        => receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                        {
                            site, amount, route, rendered, text, hp, terse, withOrigin,
                        }));
                }
                if (lastTerse != terse)
                {
                    reset(terse);
                    var silent = new Damage(0, blueprint);
                    var request = Event.New("TakeDamage").SetParameter("Damage", silent)
                        .SetFlag("NoSetTarget", true).SetFlag("SilentIfNoDamage", true);
                    request.SetParameter("DeathReason", blueprint.DeathMessageTemplate(player, request).ToString());
                    Check(player.Physics.ProcessTakeDamage(request) && player.hitpoints == 100 && stepOutput.Count == 0,
                        "The original zero damage gate was changed: " + site);
                    lastTerse = terse;
                }
                fields++;
            }
        }
        other.Statistics.Remove("Hitpoints");
        Check(fields == 45, $"The original damage message fields changed: {fields}");
        if (chinese)
        {
            reset(false);
            var damage = new Damage(1, DamageBlueprint.Get("AcidWeapon"));
            var request = Event.New("TakeDamage").SetParameter("Damage", damage).SetParameter("DescribeAsFrom", origin);
            string fallback = "你被{{R|向导}}的攻击击中，受到1点酸蚀伤害。" + StatusMark;
            Check(damage.BuildMessage(player, request).ToString() == fallback
                && damage.BuildMessage(player, request.SetParameter("Source", origin)).ToString() == fallback,
                "The origin-only or self-sourced weapon attached an invalid possessive.");
            item.SetIntProperty("ProperNoun", 1);
            try
            {
                Check(damage.BuildMessage(player, request.SetParameter("Source", item)).ToString()
                    == "你被{{C|铁剑}}击中，受到1点酸蚀伤害。" + StatusMark,
                    "A named weapon acquired the attacker's possessive.");
            }
            finally
            {
                item.RemoveIntProperty("ProperNoun");
            }
        }
        Console.WriteLine("Blueprint damage messages: 45 stock fields, native log, player and observer, zero, one, twelve, and English fallback.");
        Console.WriteLine("Blueprint damage sink: all 45 configured fields through native player log, popup, observer and visibility gates.");
    }

    private static void VerifyArchivedDamageCauses(bool chinese, GameObject player, GameObject owner,
        GameObject gasCloud, Action<bool> reset)
    {
        const string poison = "from %t {{g|poison}}!";
        const string honey = "from the {{G|hulk}} {{w|honey}}!";
        const string mist = "from the {{icy|cryogenic mist}}.";
        const string press = "from being crushed by a machine press.";
        const string flame = "from a {{fiery|jet of flames}}!";
        const string shield = "from %t shield slam!";
        const string explosion = "from %t explosion!";
        foreach (var (type, name, parameter, raw) in new[] {
            (typeof(Poisoned), nameof(Poisoned.HandleEvent), typeof(BeforeBeginTakeActionEvent), poison),
            (typeof(PhasePoisoned), nameof(PhasePoisoned.HandleEvent), typeof(BeginTakeActionEvent), poison),
            (typeof(PoisonGasPoison), nameof(PoisonGasPoison.HandleEvent), typeof(BeforeBeginTakeActionEvent), poison),
            (typeof(GasPoison), nameof(GasPoison.ApplyGas), typeof(GameObject), poison),
            (typeof(HulkHoney_Tonic), nameof(HulkHoney_Tonic.HandleEvent), typeof(BeginTakeActionEvent), honey),
            (typeof(GasCryo), nameof(GasCryo.ApplyCryo), typeof(GameObject), mist),
            (typeof(PistonPressController), nameof(PistonPressController.FireEvent), typeof(Event), press),
            (typeof(WalltrapFire), nameof(WalltrapFire.Flame), typeof(Cell), flame),
            (typeof(Shield_Slam), nameof(Shield_Slam.Slam), null, shield),
            (typeof(FeralLahPod), nameof(FeralLahPod.Explode), null, explosion),
        })
        {
            var code = PatchProcessor.GetOriginalInstructions(AccessTools.DeclaredMethod(type, name,
                parameter == null ? null : new[] { parameter }));
            int anchor = code.FindIndex(op => op.LoadsConstant(raw));
            Check(anchor >= 0 && code.Count(op => op.LoadsConstant(raw)) == 1 && code.Skip(anchor + 1).Take(45)
                .Any(op => op.operand is MethodInfo call && call.DeclaringType == typeof(GameObject) && call.Name == nameof(GameObject.TakeDamage)),
                "The archived damage source no longer feeds TakeDamage: " + type.Name);
        }
        var blast = PatchProcessor.GetOriginalInstructions(AccessTools.DeclaredMethod(typeof(Physics), nameof(Physics.LegacyApplyExplosion)));
        int[] blastSites = blast.Select((op, index) => (op, index)).Where(x => x.op.LoadsConstant(explosion))
            .Select(x => x.index).ToArray();
        Check(blastSites.Length == 2 && blastSites.All(index => blast[index - 1].LoadsConstant("Message")
            && blast.Skip(index + 1).Take(16).Any(op => op.operand is MethodInfo call
                && call.DeclaringType == typeof(GameObject) && call.Name == nameof(GameObject.FireEvent))),
            "One of the two original explosion event paths no longer reaches the damage handler.");
        foreach (var (raw, attribute, detail, stop) in new[] {
            (poison, "Poison", "{{g|毒素}}", "！"),
            (honey, "Metabolic", "{{G|巨躯}}{{w|蜂蜜}}", "！"),
            (mist, "Cold", "{{icy|低温寒雾}}", "。"),
            (press, "Bludgeoning", "压机碾压", "。"),
            (flame, "Fire Heat", "{{fiery|一道烈焰}}", "！"),
            (shield, "Bludgeoning", "盾击", "！"),
            (explosion, "Explosion", "爆炸", "！"),
        })
        {
            foreach (var (amount, fragment, silent) in new[] { (1, false, false), (0, false, false), (1, true, false), (0, false, true) })
            {
                reset(false);
                var damage = new Damage(amount);
                damage.AddAttributes(attribute + " Unavoidable IgnoreResist");
                var request = Event.New("TakeDamage").SetParameter("Damage", damage).SetParameter("Message", raw)
                    .SetParameter("Owner", owner).SetFlag("NoSetTarget", true)
                    .SetFlag("NoDamageMessage", fragment).SetFlag("SilentIfNoDamage", silent);
                Check(player.Physics.ProcessTakeDamage(request) && player.hitpoints == 100 - amount
                    && damage.Amount == amount && request.GetStringParameter("Message") == raw,
                    "Native damage conditions changed for " + raw);
                if (silent)
                {
                    Check(stepOutput.Count == 0, "A silent damage route emitted a message.");
                    continue;
                }
                string cause = (raw.Contains("%t") ? "{{R|向导}}的" : "") + detail;
                string localized = (fragment ? "，源于" + cause
                    : amount > 0 ? "你因" + cause + "受到1点伤害"
                        : raw == poison || raw == shield ? cause + "没有伤到你"
                        : (raw == explosion ? "你没有因" : "你未因") + cause + "受到伤害") + stop + StatusMark;
                string english = raw.Replace("%t", Grammar.MakePossessive(owner.t()));
                if (!fragment)
                    english = (amount > 0 ? "You take 1 damage " : "You take no damage ") + english;
                var entry = stepOutput.Single();
                Check(entry.Channel == "log" && (chinese ? entry.Message.Contains(localized, StringComparison.Ordinal)
                    : ColorUtility.StripFormatting(entry.Message) == ColorUtility.StripFormatting(english)),
                    "Incomplete archived damage cause: " + entry.Message + " / " + (chinese ? localized : english));
            }
        }

        var poisonTick = new Poisoned(3, "4", 1, owner) { Object = player };
        var phaseTick = new PhasePoisoned(3, "4", 1, null) { Object = player };
        var gasTick = new PoisonGasPoison(3, owner) { Object = player, Damage = 2 };
        var dose = new HulkHoney_Tonic { Object = player, Duration = 3 };
        void Native(Action apply, string raw, int amount, string cause)
        {
            reset(false);
            apply();
            string actual = stepOutput.Single().Message;
            Check((raw == null || liquidDamageRequest.GetStringParameter("Message") == raw) && player.hitpoints == 100 - amount
                && (chinese ? actual.Contains(cause, StringComparison.Ordinal) && actual.Contains(StatusMark)
                    : !actual.Contains(StatusMark)), "Native damage producer lost its original output: " + actual);
        }
        Native(() => poisonTick.HandleEvent(new BeforeBeginTakeActionEvent()), poison, 2, "{{R|向导}}的{{g|毒素}}");
        Native(() => gasTick.HandleEvent(new BeforeBeginTakeActionEvent()), poison, 2, "{{R|向导}}的{{g|毒素}}");
        var phased = new Phased(5) { Object = player };
        player.Effects.Add(phased);
        try
        {
            Native(() => phaseTick.HandleEvent(new BeginTakeActionEvent { Object = player }), poison, 2, "你因{{g|毒素}}");
            Check(phased.Duration is 6 or 7, "The phase poison did not extend the original phase effect.");
        }
        finally
        {
            player.Effects.Remove(phased);
        }
        Native(() => dose.HandleEvent(new BeginTakeActionEvent { Object = player }), honey, 1, "{{G|巨躯}}{{w|蜂蜜}}");
        Check(poisonTick.Duration == 2 && gasTick.Duration == 2 && phaseTick.Duration == 2,
            "A poison tick changed its original duration.");
        var cryo = new GasCryo { ParentObject = gasCloud };
        int temperature = player.Physics.Temperature;
        try
        {
            player.Physics.Temperature = -20;
            // ApplyCryo resets its event pool before returning.
            Native(() => cryo.ApplyCryo(player), null, 1, "{{icy|低温寒雾}}");
            Check(player.Physics.Temperature == -20, "The cryogenic fixture was cooled below its starting temperature.");
        }
        finally
        {
            player.Physics.Temperature = temperature;
        }
        Console.WriteLine("Archived damage causes: twelve stock sites, five native producers, seven bilingual log families, unchanged HP and silence.");
    }

    private static readonly List<(string Key, string Value)> sunderSourceReads = new();

    private static void CaptureSunderSource(string value, string key) => sunderSourceReads.Add((key, value));

    private static IEnumerable<CodeInstruction> TraceSunderSources(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        int[] sites = Enumerable.Range(2, code.Count - 2).Where(i => code[i].operand is MethodInfo method && method.Name == "_S"
            && code[i - 2].operand is string context
            && context.StartsWith("SunderMind Nosebleed death source", StringComparison.Ordinal)).ToArray();
        Check(sites.Length == 4 && sites.All(i => code[i - 1].opcode == OpCodes.Ldstr), "The original Sunder cause lookup changed.");
        for (int i = 0; i < code.Count; i++)
        {
            yield return code[i];
            if (!sites.Contains(i))
                continue;
            yield return new CodeInstruction(OpCodes.Dup);
            yield return new CodeInstruction(OpCodes.Ldstr, code[i - 1].operand);
            yield return CodeInstruction.Call(typeof(QuestPreviewProbe), nameof(CaptureSunderSource));
        }
    }

    private static void VerifySunderOutputs(bool chinese, GameObject player, GameObject attacker, Action<bool> reset, string directory)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.sunder-sources.fixture");
        var original = AccessTools.DeclaredMethod(typeof(SunderMind), nameof(SunderMind.Nosebleed));
        fixture.Patch(original, transpiler: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(TraceSunderSources)));
        var priorCell = player.Physics._CurrentCell;
        var priorRandom = XRL.Rules.Stat.Rnd;
        try
        {
            using var output = new StreamWriter(Path.Combine(directory, "harmony-sunder-source-" + (chinese ? "zh" : "en") + ".jsonl"));
            var sunder = new SunderMind { ParentObject = attacker };
            foreach (var (route, nose, machine, feedback) in new[] {
                ("nosebleed", true, false, "流鼻血"), ("processor leak", false, true, "处理器泄漏"),
                ("hemorrhage", false, false, "脑出血"),
            })
            {
                reset(false);
                circulatoryNoseAvailable = nose;
                sunderSourceReads.Clear();
                var robot = machine ? player.AddPart(new Robot { ParentObject = player }, DoRegistration: false) : null;
                try
                {
                    sunder.Nosebleed(player, new MemberOfPsychicBattle { turnsRemaining = 6 });
                    Check(liquidDamageRequest == null && sunderSourceReads.Count == 0 && player.hitpoints == 100,
                        "The original pre-bleed turn emitted or applied damage.");
                    sunder.Nosebleed(player, new MemberOfPsychicBattle { turnsRemaining = 4 });
                    var request = liquidDamageRequest;
                    string text = ColorUtility.StripFormatting(stepOutput.Single().Message);
                    Check(sunderSourceReads.Select(read => read.Key).SequenceEqual(new[] { "psychic attack", route })
                        && request.GetGameObjectParameter("Attacker") == attacker
                        && request.GetGameObjectParameter("Owner") == attacker && player.hitpoints == 99
                        && text.Contains(chinese ? feedback : route),
                        "The original bleed producer changed its lookup order, attribution or damage: " + text);
                    output.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { route, text,
                        source = sunderSourceReads.Select(read => new { key = read.Key, text = read.Value }),
                        reason = request.GetStringParameter("DeathReason"), damage = 100 - player.hitpoints, next = 0 }));
                }
                finally
                {
                    if (robot != null)
                        player.RemovePart(robot);
                }
            }

            reset(false);
            player.Physics._CurrentCell = null;
            XRL.Rules.Stat.Rnd = new Random(314159);
            var attack = new MentalAttackEvent { Attacker = attacker, Defender = player, Penetrations = 2, Magnitude = 100 };
            Check(sunder.Blast(attack) && liquidDamageRequest != null, "The original blast skipped the damage outlet.");
            var blast = liquidDamageRequest;
            var damage = blast.GetParameter<Damage>("Damage");
            string message = stepOutput.Single().Message;
            Check(blast.GetGameObjectParameter("Owner") == attacker && blast.GetGameObjectParameter("Perspective") == attacker
                && blast.GetIntParameter("Phase") == 5 && blast.HasFlag("NoDamageMessage") && blast.HasFlag("SilentIfNoDamage")
                && damage.HasAttribute("Mental") && damage.HasAttribute("Psionic")
                && 100 - player.hitpoints == damage.Amount && damage.Amount >= 2
                && message.Contains("x2") && message.Contains(damage.Amount.ToString()) && !message.Contains("%d"),
                "The original mental blast lost the hit count, amount, type or existing formatter: " + message);
            string requestText = blast.GetStringParameter("Message");
            Check(message == requestText.Replace("%d", damage.Amount.ToString()) && stepOutput[0].Channel == "log",
                "The damage consumer changed the completed Sunder Mind text after replacing the amount.");
            output.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { route = "blast", text = message,
                reason = requestText, damage = damage.Amount, next = XRL.Rules.Stat.Rnd.Next() }));
            VerifyCompletedDamageSink(chinese, player, attacker, reset, directory, requestText, message, damage.Amount);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            player.Physics._CurrentCell = priorCell;
            XRL.Rules.Stat.Rnd = priorRandom;
            sunderSourceReads.Clear();
        }
        Console.WriteLine("Sunder Mind: actual three circulatory causes, the initial lookup, damage flags, penetration and bilingual rendering.");
    }

    private static void VerifyCompletedDamageSink(bool chinese, GameObject player, GameObject bystander, Action<bool> reset,
        string directory, string callerMessage, string nativeMessage, int nativeAmount)
    {
        const string assertionKey = "Physics TakeDamage Message - Pre-Completed";
        var next = AccessTools.DeclaredField(typeof(XRL.World.Capabilities.Messaging), "NextMessageTest");
        var originalVisibility = bystander.Render.Visible;
        bystander.Render.Visible = false;
        var health = new Statistic(new StatisticBlueprint { Name = "Hitpoints", Minimum = 0 }) { _Value = 100, Owner = bystander };
        bystander.Statistics["Hitpoints"] = health;
        try
        {
            using var rows = new StreamWriter(Path.Combine(directory, "harmony-completed-damage-sink-" + (chinese ? "zh" : "en") + ".jsonl"));
            rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
            {
                route = "sunder", source = callerMessage, text = nativeMessage, amount = nativeAmount, hp = 100 - nativeAmount,
                outlet = "log", assertion = (string)null, secondary = (string)null,
            }));
            foreach (string route in new[] { "popup", "asserted", "observer", "hidden", "silent-zero", "then-blueprint" })
            {
                reset(false);
                lastPopup = null;
                health.Penalty = 0;
                bool observer = route is "observer" or "hidden";
                bool popup = route is "popup" or "asserted";
                var target = observer ? bystander : player;
                string source = observer ? (chinese ? "{{g|撞击造成 %d 点伤害！}}" : "{{g|The impact inflicts %d damage!}}") : callerMessage;
                int amount = route == "silent-zero" ? 0 : 1;
                var damage = route == "then-blueprint" ? new Damage(amount, DamageBlueprint.Get("AcidWeapon")) : new Damage(amount);
                damage.AddAttribute("IgnoreResist");
                var request = Event.New("TakeDamage").SetParameter("Damage", damage).SetParameter("Message", source)
                    .SetFlag("NoDamageMessage", true).SetFlag("NoSetTarget", true).SetFlag("UsePopups", popup)
                    .SetFlag("ShowForInanimate", observer).SetFlag("ShowUninvolved", observer).SetFlag("IgnoreVisibility", route == "observer")
                    .SetFlag("SilentIfNoDamage", route == "silent-zero");
                string asserted = null;
                if (route == "asserted")
                    request.SetParameter("DamageBlueprint", DamageBlueprint.Get("AcidGas"));
                string expected = source.Replace("%d", amount.ToString());
                string secondary = route == "then-blueprint" ? "{{R|" + damage.BuildMessage(player, request).ToString() + "}}" : null;
                if (secondary != null)
                    request.SetParameter("DeathReason", damage.Blueprint.DeathMessageTemplate(player, request).ToString());
                Check(target.Physics.ProcessTakeDamage(request) && target.hitpoints == 100 - amount
                    && request.GetStringParameter("Message") == source, "The completed damage outlet changed the original input or HP: " + route);
                string outlet = route switch { "popup" => "popup", "observer" or "then-blueprint" => "log", _ => null };
                string text = outlet == "popup" ? lastPopup : outlet == "log" && stepOutput.Count > 0 ? stepOutput[0].Message : null;
                if (route == "asserted")
                {
                    var record = next.GetValue(null);
                    Check(record != null, "The original diagnostic path emitted a live completed message.");
                    var kind = record.GetType();
                    asserted = (string)AccessTools.Field(kind, "ExpectMessage").GetValue(record);
                    Check(asserted == assertionKey && (string)AccessTools.Field(kind, "Msg").GetValue(record) == expected
                        && (bool)AccessTools.Field(kind, "UsePopup").GetValue(record)
                        && (GameObject)AccessTools.Field(kind, "Source").GetValue(record) == target,
                        "The diagnostic mode changed its text, recipient, key or popup flag.");
                }
                else
                    Check(next.GetValue(null) == null, "Live completed damage was incorrectly treated as a diagnostic.");
                var logs = outlet == "log" ? secondary == null ? new[] { expected } : new[] { expected, secondary } : Array.Empty<string>();
                Check(text == (outlet == null ? null : expected) && (outlet == "popup" || lastPopup == null)
                    && stepOutput.Select(row => row.Message).SequenceEqual(logs), "The completed damage outlet changed visibility or output order: " + route);
                rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    route, source, text, amount, hp = target.hitpoints, outlet, assertion = asserted, secondary,
                }));
            }
        }
        finally
        {
            bystander.Render.Visible = originalVisibility;
            bystander.Statistics.Remove("Hitpoints");
            next.SetValue(null, null);
            lastPopup = null;
        }
        Console.WriteLine("Completed damage sink: native Sunder Mind, popup, visibility, diagnostic, silent zero and configured output order.");
    }

    private static GameObject damageFollower;
    private static bool damageFollowerVisible, damageFollowerAudible, damageFollowerIndicated;
    private static bool DamageFollowerVisibility(GameObject __instance, ref bool __result)
    {
        if (__instance != damageFollower)
            return true;
        __result = damageFollowerVisible;
        return false;
    }

    private static bool DamageFollowerAudibility(GameObject __instance, ref bool __result)
    {
        if (__instance != damageFollower)
            return true;
        __result = damageFollowerAudible;
        return false;
    }

    private static bool ObserveDamageFollowerIndicator(GameObject __instance, bool AsThreat)
    {
        if (__instance != damageFollower)
            return true;
        Check(AsThreat && !damageFollowerIndicated, "Follower damage changed its original threat indicator.");
        damageFollowerIndicated = true;
        return false;
    }

    private static void VerifyFollowerDamageInterrupt(bool chinese, GameObject player, GameObject follower, Action<bool> reset, string directory)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.follower-damage.fixture");
        void Hook(string method, string prefix) => fixture.Patch(AccessTools.DeclaredMethod(typeof(GameObject), method),
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), prefix)));
        var prior = (AutoAct.Setting, GameObject.AutomoveInterruptBecause, GameObject.AutomoveInterruptTurn, lastThreat, lastThreatOptions);
        var original = (follower.Brain, follower.Physics._CurrentCell, follower.IsTrifling);
        var health = new Statistic(new StatisticBlueprint { Name = "Hitpoints", Minimum = 0 }) { _Value = 100, Owner = follower };
        follower.Statistics["Hitpoints"] = health;
        follower.Brain = new Brain { ParentObject = follower };
        ((GameObjectReference)AccessTools.DeclaredField(typeof(Brain), "LeaderReference").GetValue(follower.Brain)).Object = player;
        try
        {
            damageFollower = follower;
            damageUsesNativeEmit = false;
            Hook(nameof(GameObject.IsVisible), nameof(DamageFollowerVisibility));
            Hook(nameof(GameObject.IsAudible), nameof(DamageFollowerAudibility));
            Hook(nameof(GameObject.Indicate), nameof(ObserveDamageFollowerIndicator));
            using var output = new StreamWriter(Path.Combine(directory, "harmony-follower-damage-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (string route in new[] { "visible", "audible", "audible-nearby", "hidden", "trifling", "zero", "inactive" })
            {
                reset(false);
                health.Penalty = 0;
                bool nearby = route == "audible-nearby";
                damageFollowerAudible = route == "audible" || nearby;
                damageFollowerVisible = route != "hidden" && !damageFollowerAudible;
                follower.Physics._CurrentCell = nearby ? player.CurrentCell : player.CurrentZone.GetCell(player.CurrentCell.X + 1, player.CurrentCell.Y);
                damageFollowerIndicated = false;
                follower.IsTrifling = route == "trifling";
                AutoAct.Setting = route == "inactive" ? "" : "?";
                lastThreat = null;
                var damage = new Damage(route == "zero" ? 0 : 1);
                damage.AddAttribute("IgnoreResist");
                var request = Event.New("TakeDamage").SetParameter("Damage", damage).SetFlag("NoSetTarget", true);
                Check(follower.Physics.ProcessTakeDamage(request) && follower.hitpoints == 100 - damage.Amount && stepOutput.Count == 0,
                    "The original follow damage changed HP, return or incidental output: " + route);
                bool notified = route == "visible" || damageFollowerAudible;
                Check(damageFollowerIndicated == notified && AutoAct.IsActive() == (!notified && route != "inactive"),
                    "The original follower notice changed the threat indicator or stopping condition: " + route);
                if (notified)
                {
                    string direction = Directions.GetDirectionDescription(nearby ? "." : "E");
                    string name = chinese ? "{{g|盐背龟}}" : "{{g|saltback}}";
                    string reason = chinese
                        ? route == "visible" ? "你看见" + name + "受伤了" : "你听见" + (nearby ? "" : "东边的") + name + "受伤的声响"
                        : "you " + (route == "visible" ? "see" : "hear") + " " + name + " being injured" + (route == "visible" ? "" : " " + direction);
                    string expected = chinese ? "因为" + reason + "，你停止了探索。" + (route == "visible" ? "" : StatusMark)
                        : "You stop exploring because " + reason + ".";
                    Check(lastThreat == expected && lastThreatOptions == ('r', false, false, true),
                        "The original follower notice lost its sense, direction, actor or threat color: " + route + " / " + lastThreat + " / " + expected);
                }
                else
                    Check(lastThreat == null, "An invisible, harmless, trifling or inactive follower interrupted exploration: " + route);
                output.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    route, text = lastThreat, indicated = damageFollowerIndicated, active = AutoAct.IsActive(),
                    amount = damage.Amount, hp = follower.hitpoints, color = notified ? lastThreatOptions.Color.ToString() : null,
                }));
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            (AutoAct.Setting, GameObject.AutomoveInterruptBecause, GameObject.AutomoveInterruptTurn, lastThreat, lastThreatOptions) = prior;
            damageUsesNativeEmit = true;
            damageFollower = null;
            (follower.Brain, follower.Physics._CurrentCell, follower.IsTrifling) = original;
            follower.Statistics.Remove("Hitpoints");
        }
        Console.WriteLine("Follower damage interrupt: actual seen and heard injury routes, direction, threat indicator, silence and HP.");
    }

    private static void VerifyGasDamageNotices(bool chinese, XRLCore core, string stock, string catalog,
        Func<string, GameObject> makeObject, string auditDirectory)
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
            var standalone = Blank<ModInfo>();
            standalone.ID = "hallelujahjeff_qud_zh_harmony_preview";
            WithProbeStringLayer(chinese, () => new[] { Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml") },
                () => VerifySunderOutputs(chinese, player, creator, Start, auditDirectory), standalone);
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
                && !stepOutput[0].Message.Contains("酸雾", StringComparison.Ordinal), "An unknown configured gas was assigned a stock name.");
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.PlayWorldSound)), nameof(SkipConsumedUi));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.ParticleText),
                new[] { typeof(string), typeof(char), typeof(bool), typeof(float), typeof(float) }), nameof(SkipConsumedUi));
            VerifyLifeDrainDamage(chinese, player, creator, Start);
            VerifyForcedPhaseDamage(chinese, player, creator, Start);
            var item = makeObject(chinese ? "{{C|铁剑}}" : "{{C|sword}}");
            item.RemoveIntProperty("ProperNoun");
            item.Physics._CurrentCell = player.CurrentCell;
            var other = makeObject(chinese ? "{{g|盐背龟}}" : "{{g|saltback}}");
            VerifyBlueprintDamageMessages(chinese, stock, catalog, player, creator, item, other, Start, auditDirectory);
            WithProbeStringLayer(chinese, () => new[] { Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml") },
                () => VerifyFollowerDamageInterrupt(chinese, player, other, Start, auditDirectory), standalone, standaloneOnly: true);
            VerifyArchivedDamageCauses(chinese, player, creator, cloud, Start);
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
