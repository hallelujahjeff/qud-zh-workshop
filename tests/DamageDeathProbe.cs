using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ConsoleLib.Console;
using HarmonyLib;
using XRL;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Core;
using XRL.UI;
using XRL.World;
using XRL.World.Parts;
using XRL.World.Text;

internal static partial class QuestPreviewProbe
{
    private static void VerifyDamageDeaths(bool chinese, XRLCore core, string stock)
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
        using (var stream = File.OpenRead(Path.Combine(stock, "DamageTypes.xml")))
        using (var reader = new BlueprintReader(stream, factory))
        {
            reader.MoveToContent();
            reader.ReadBlueprint(factory);
        }
        factory.Finish();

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
                GameObject origin = null, string explicitReason = null)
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
                    request.SetParameter("DeathReason", explicitReason).SetParameter("ThirdPersonDeathReason", "Other cause.");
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
}
