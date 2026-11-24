using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using HarmonyLib;
using Qud.API;
using XRL;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Core;
using XRL.Rules;
using XRL.UI;
using XRL.World;
using XRL.World.Effects;
using XRL.World.Parts;
using XRL.World.Text;
using Strings = XRL.Language.Strings;
using TemporaryPart = XRL.World.Parts.Temporary;

internal static partial class QuestPreviewProbe
{
    private static readonly List<AchievementInfo> specialAchievements = new List<AchievementInfo>();

    private static bool CaptureSpecialAchievement(AchievementInfo __instance)
    {
        specialAchievements.Add(__instance);
        return false;
    }

    private static void VerifySpecialDeaths(bool chinese, XRLCore core, string catalog)
    {
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        const string scope = "QudL10n.RightPanelLog.DeathReason.Special";
        var special = AccessTools.TypeByName(ns + "SpecialDeathText");
        if (special == null)
            return;
        var display = AccessTools.Method(special, "DestroyPopup");
        var destroy = AccessTools.Method(typeof(GameObject), nameof(GameObject.Destroy));
        Check(PatchProcessor.GetCurrentInstructions(destroy).Count(op => op.Calls(display)) == 2,
            "The special destroy notices did not bind at both stock popups.");

        var score = AccessTools.Method(typeof(XRLCore), nameof(XRLCore.ConstructScore),
            new[] { typeof(string), typeof(TextBuilder), typeof(string).MakeByRefType() });
        var rows = XDocument.Load(catalog).Descendants("string").Where(row => (string)row.Attribute("Context") == scope)
            .ToDictionary(row => (string)row.Attribute("ID"), row => (string)row.Attribute("Value"));
        var previous = core.Game;
        var fixture = new Harmony("hallelujahjeff.qud.zh.special.death.fixture");
        void Prefix(MethodBase target, string method)
            => fixture.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), method)) { priority = Priority.Last });

        GameObject Person(string title)
        {
            var person = new GameObject { Render = new Render { DisplayName = title }, GenderName = "neuter", PronounSetName = "" };
            GC.SuppressFinalize(person);
            person.SetBlueprint(new GameObjectBlueprint { Name = title });
            person.SetIntProperty("ProperNoun", 1);
            person.Physics = new Physics { ParentObject = person };
            person.Statistics["Hitpoints"] = new Statistic(new StatisticBlueprint { Name = "Hitpoints", Minimum = 0 }) {
                _Value = 100, Owner = person
            };
            return person;
        }

        GameObject Start(bool recover = false)
        {
            var player = Person("Traveler");
            core.Game = Blank<XRLGame>();
            core.Game.Player = new GamePlayer { _Body = player };
            core.Game.StringGameState = new Dictionary<string, string>();
            core.Game.IntGameState = new Dictionary<string, int>();
            core.Game.RegisteredEvents = EventRegistry.Get();
            core.Game.TimeTicks = Calendar.TurnsPerDay * 16L;
            core.Game.Running = true;
            consumedRecovered = recover;
            consumedPopup = default;
            consumedJournal = null;
            specialAchievements.Clear();
            return player;
        }

        string Render(string key, string person = "你", string killer = null)
            => rows[key].Replace("=victim=", person).Replace("=source=", killer);
        string EnglishDate(string cause)
            => "On the " + Calendar.GetDay() + " of " + Calendar.GetMonth() + ", " + char.ToLower(cause[0]) + cause.Substring(1);
        void Finished(string raw, string selected, bool dated, string popupMessage = null)
        {
            Check(!core.Game.Running && core.Game.DeathReason == raw
                && consumedPopup == (popupMessage ?? selected, dated), "The original final result or death popup changed: " + consumedPopup);
            Check(consumedJournal == (dated ? chinese ? Calendar.GetMonth() + "月16日，" + selected : EnglishDate(raw) : null),
                "Special death journal has the wrong date, cause or original trigger: " + consumedJournal);
            using var details = TextBuilder.Get();
            core.ConstructScore(null, details, out string cause);
            Check(cause == raw && details.ToString() == selected + "\n",
                "Special death changed the saved cause or returned the wrong score display: " + details);
        }

        try
        {
            Prefix(AccessTools.Method(typeof(XRLCore), nameof(XRLCore.RenderBase)), nameof(SkipConsumedUi));
            Prefix(AccessTools.Method(typeof(AchievementInfo), nameof(AchievementInfo.Unlock)), nameof(CaptureSpecialAchievement));
            Prefix(AccessTools.Method(typeof(CheckpointingSystem), nameof(CheckpointingSystem.ShowDeathMessage)), nameof(CaptureConsumedPopup));
            Prefix(AccessTools.Method(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment)), nameof(CaptureConsumedJournal));
            Prefix(AccessTools.Method(typeof(Physics), nameof(Physics.TeardownForDestroy)), nameof(SkipConsumedUi));
            fixture.Patch(score, transpiler: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), nameof(ScoreCauseSlice))) {
                priority = Priority.Last,
            });

            var destroyReasons = new[] { "You were destroyed", "You were obliterated", "Your mind winked out of existence." };
            foreach (bool recover in new[] { false, true })
            {
                foreach (string raw in destroyReasons)
                {
                    var player = Start(recover);
                    bool dominated = raw == destroyReasons[2];
                    if (dominated)
                        player.Effects.Add(new Dominated { Duration = 1 });
                    if (raw == destroyReasons[1])
                        player.Obliterate();
                    else
                        player.Destroy();
                    string original = dominated ? "Your mind winks out of existence." : "You die! (good job)";
                    string chosen = chinese ? Render(raw) : original;
                    if (recover)
                        Check(core.Game.Running && core.Game.DeathReason == null && consumedJournal == null
                            && consumedPopup == (chosen, false), "Special destruction changed checkpoint recovery.");
                    else
                        Finished(raw, chinese ? Render(raw) : raw, dated: false, popupMessage: chosen);
                    Check(specialAchievements.Contains(Achievement.WINKED_OUT) == dominated,
                        "The original domination achievement changed.");
                }
            }
            var customPlayer = Start();
            const string custom = "Your custom device failed catastrophically.";
            customPlayer.Obliterate(custom);
            Finished(custom, custom, dated: false, popupMessage: chinese ? "你死了！（干得好）" : "You die! (good job)");

            int fixedCount = 0;
            foreach (string raw in rows.Keys.Where(key => !key.StartsWith('@') && !destroyReasons.Contains(key)
                        && (chinese || key[0] < 128)))
            {
                Start().Die(Reason: raw);
                Finished(raw, chinese ? Render(raw) : raw, dated: true);
                fixedCount++;
            }
            foreach (var (context, fallback, nativeTemplate) in new[] {
                ("Phasing Into Walls Die Reason", "You violated the Pauli exclusion principle.", false),
                ("WakingDream death by collapse (second person)", "Your dream collapsed.", true),
            })
            {
                var player = Start();
                string raw = nativeTemplate ? Strings._T(context, fallback).SetSubject(player).ToString() : Strings._S(context, fallback);
                Check(chinese ? raw != fallback && rows.ContainsKey(raw) : raw == fallback,
                    "The verified native special-death lookup did not retain its existing wording: " + raw);
                player.Die(Reason: raw);
                Finished(raw, chinese ? Render(fallback) : raw, dated: true);
            }
            foreach (var (prefix, key) in new[] {
                ("You were decapitated by ", "@Head"), ("You were relieved of your vital anatomy by ", "@VitalAnatomy"),
                ("You were turned to stone by the gaze of ", "@Stone"),
            })
            {
                var player = Start();
                var killer = Person(chinese ? "{{R|裂颚}}" : "{{R|Splitjaw}}");
                string raw = prefix + killer.an() + ".";
                player.Die(Killer: killer, Reason: raw);
                Finished(raw, chinese ? Render(key, killer: "{{R|裂颚}}") : raw, dated: true);
            }

            var hit = Start();
            var physics = hit.Physics;
            var damage = new Damage(1);
            damage.AddAttributes("Accidental IgnoreResist");
            string reality = "You dashed " + hit.itself + " against the crags of spacetime.";
            var request = Event.New("TakeDamage").SetParameter("Damage", damage).SetParameter("Attacker", hit)
                .SetParameter("DeathReason", reality).SetParameter("ThirdPersonDeathReason", hit.It + " @@dashed " + hit.itself + " against the crags of spacetime.");
            Check(physics.ProcessTakeDamage(request) && hit.hitpoints == 99 && ReferenceEquals(physics.LastDeathReason, reality),
                "The original reality-failure damage or death reason changed.");
            Check(physics.CheckHP(0) && specialAchievements.Contains(Achievement.DIE_NORMALITY),
                "The normality achievement did not recognise the stock crags-of-spacetime reason.");
            Finished(reality, chinese ? Render("@RealityFailure") : reality, dated: true);

            var crushed = Start();
            const string rock = "You were crushed by falling rocks.";
            var rocks = new Damage(1);
            rocks.AddAttributes("Crushing Cudgel IgnoreResist");
            var rockRequest = Event.New("TakeDamage").SetParameter("Damage", rocks).SetParameter("DeathReason", rock)
                .SetParameter("ThirdPersonDeathReason", crushed.It + " @@crushed by falling rocks.");
            Check(crushed.Physics.ProcessTakeDamage(rockRequest) && crushed.hitpoints == 99 && crushed.Physics.CheckHP(0),
                "The original falling-rock damage and death route did not execute.");
            Finished(rock, chinese ? Render(rock) : rock, dated: true);

            var thirsty = Start();
            string thirst = Strings._S("Stomach died of thirst", "You died of thirst.");
            thirsty.Physics.LastDamagedByType = "Dessicated";
            thirsty.Physics.LastDeathReason = core.Game.DeathReason = thirst;
            core.Game.DeathCategory = "thirst";
            Check(thirsty.Physics.CheckHP(0) && specialAchievements.Contains(Achievement.DIE_THIRST),
                "The original thirst achievement or health check changed.");
            Finished(thirst, chinese ? Render("You died of thirst.") : thirst, dated: true);

            const string faded = "Faded from existence.";
            var temporaryPlayer = Start();
            string fadedRaw = Strings._S("Temporary - Death Reason", faded);
            new TemporaryPart { ParentObject = temporaryPlayer }.Expire(Silent: true);
            Finished(fadedRaw, chinese ? Render(faded) : fadedRaw, dated: false,
                popupMessage: chinese ? Render(faded) : "You die! (good job)");

            var container = Start();
            string brokeApart = DoubleContainer.BrokeApartMessage();
            container.Destroy(brokeApart);
            Finished(brokeApart, chinese ? Render("You broke apart.") : brokeApart, dated: false,
                popupMessage: chinese ? Render("You broke apart.") : "You die! (good job)");

            foreach (bool logOnly in new[] { false, true })
            {
                var player = Start();
                var follower = Person(chinese ? "{{Y|绒尾}}" : "{{Y|Fuzz Tail}}");
                follower.Brain = new Brain { ParentObject = follower };
                ((GameObjectReference)AccessTools.Field(typeof(Brain), "LeaderReference").GetValue(follower.Brain)).Object = player;
                if (logOnly)
                    follower.SetIntProperty("NoFollowerDeathPopup", 1);
                string originalCause = GameText.RoughConvertSecondPersonToThirdPerson(fadedRaw, follower);
                lastPopup = null;
                stepOutput.Clear();
                new TemporaryPart { ParentObject = follower }.Expire(Silent: true);
                string notice = logOnly ? stepOutput.Single().Message : lastPopup;
                Check(chinese ? notice == "你的同伴" + Render(faded, person: "{{Y|绒尾}}")
                        : notice == "Your companion, {{Y|Fuzz Tail}}, died. " + originalCause,
                    "Fading companion lost its name, cause or channel: " + notice);
                Check(core.Game.Running && consumedPopup == default && (logOnly ? lastPopup == null : stepOutput.Count == 0),
                    "Fading companion changed the original notice destination or game state.");
            }
            var randomBefore = Stat.Rnd;
            try
            {
                int win = Enumerable.Range(0, 1000).First(seed => new Random(seed).Next(1, 101) <= AbsorbablePsyche.ABSORB_CHANCE);
                int loss = Enumerable.Range(0, 1000).First(seed => new Random(seed).Next(1, 101) > AbsorbablePsyche.ABSORB_CHANCE);
                foreach (bool log in new[] { false, true })
                foreach (var (group, insight, seed, expected) in new[] {
                    ("Seekers", 100, loss, "@MassMind"), ("Beasts", 100, win, "@EncodedPsyche"),
                    ("Beasts", 100, loss, (string)null), ("Seekers", 0, win, (string)null),
                })
                {
                    var player = Start();
                    string followerName = chinese ? "{{Y|绒尾}}" : "{{Y|Fuzz Tail}}";
                    string killerName = chinese ? "{{M|织梦者}}" : "{{M|Dreamer}}";
                    var follower = Person(followerName);
                    var killer = Person(killerName);
                    killer.Brain = new Brain { ParentObject = killer };
                    killer.Brain.SetFactionMembership(group, 100);
                    follower.Brain = new Brain { ParentObject = follower };
                    ((GameObjectReference)AccessTools.Field(typeof(Brain), "LeaderReference").GetValue(follower.Brain)).Object = player;
                    follower.SetIntProperty("GlimmerModifier", insight);
                    if (log)
                        follower.SetIntProperty("NoFollowerDeathPopup", 1);
                    var psyche = new AbsorbablePsyche { ParentObject = killer };
                    const string ordinary = "An ordinary fixture death.";
                    var killed = new KilledEvent { Killer = killer, Dying = follower, Reason = ordinary, ThirdPersonReason = ordinary };
                    var baseline = new Random(seed);
                    if (group != "Seekers" && insight > 0)
                        baseline.Next(1, 101);
                    Stat.Rnd = new Random(seed);
                    psyche.HandleEvent(killed);
                    Check(baseline.Next() == Stat.Rnd.Next() && (expected == null) == (killed.Reason == ordinary),
                        "The stock psyche roll or raw cause changed.");
                    if (expected == "@MassMind")
                        Check(killed.Reason == "You were resorbed into the Mass Mind.", "The canon Mass Mind reason changed.");
                    if (expected == "@EncodedPsyche")
                        Check(killed.Reason.Contains(killerName, StringComparison.Ordinal), "The canon psyche source changed.");
                    lastPopup = null;
                    stepOutput.Clear();
                    follower.Destroy(killed.Reason, ThirdPersonReason: killed.ThirdPersonReason);
                    string actual = log ? stepOutput.Single().Message : lastPopup;
                    string stockNotice = killed.ThirdPersonReason.Replace("@@", "");
                    Check(chinese && expected != null ? actual == "你的同伴" + Render(expected, followerName, killerName)
                            : actual.EndsWith(stockNotice, StringComparison.Ordinal),
                        "The psyche death lost its rendered victim, typed killer or original fallback: " + actual);
                    Check(core.Game.Running && (log ? lastPopup == null : stepOutput.Count == 0),
                        "The psyche death changed the original notification channel.");
                }
            }
            finally
            {
                Stat.Rnd = randomBefore;
            }
            System.Console.WriteLine($"Special deaths: {fixedCount} fixed inputs, three typed sources, destruction, fading, reality, falling rocks, thirst, achievements and psyche branches with original RNG.");
        }
        finally
        {
            core.Game = previous;
            fixture.UnpatchAll(fixture.Id);
        }
    }
}
