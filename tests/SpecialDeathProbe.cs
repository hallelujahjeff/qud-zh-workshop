using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using HarmonyLib;
using HistoryKit;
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
    private const string PsycheSound = "Sounds/UI/ui_notification";
    private static GameObject configuredDeathDestroyed;

    private static bool CaptureConfiguredDeathDestroy(GameObject __instance, ref bool __result)
    {
        configuredDeathDestroyed = __instance;
        __result = true;
        return false;
    }

    private static void VerifyConfiguredDeathMessage(bool chinese, XRLCore core, string stock, string catalog, string directory)
    {
        const string source = "{{W|=subject.T= =verb:dissipate= into a cloud of reproductive spores.}}";
        const string unknown = "{{W|=subject.name:withTitles= left an unregistered notice.}}";
        const string explicitMessage = "An explicit death notice.";
        var render = AccessTools.DeclaredMethod(typeof(HallelujahJeff.QudZhWorkshopProbe.ConfiguredDeathMessagePatch), "Render");
        var die = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Die));
        var dying = AccessTools.DeclaredField(typeof(GameObject), "Dying");
        Check(PatchProcessor.GetCurrentInstructions(die).Count(op => op.Calls(render)) == 1,
            "The configured death lookup did not bind exactly once to the original render site.");
        string overlay = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Objects.xml");
        var ids = new[] { "BasePaxKlanq", "PaxKlanq", "PaxKlanq2" };
        var loaded = LoadConfiguredNotices(chinese, stock, overlay, ids.ToHashSet());
        var previous = core.Game;
        var priorSteps = stepOutput.ToArray();
        var genders = Gender.Genders;
        bool hadNonspecific = genders.TryGetValue("nonspecific", out var priorNonspecific);
        var gender = XElement.Load(Path.Combine(stock, "Genders.xml")).Elements("gender")
            .Single(row => (string)row.Attribute("Name") == "nonspecific");
        var player = CookbookObject("Pax viewer fixture", "Traveler");
        core.Game = new XRLGame { Player = new GamePlayer { _Body = player }, RegisteredEvents = EventRegistry.Get() };
        var zone = new Zone(10, 10) { ZoneID = "JoppaWorld" };
        var cell = zone.GetCell(3, 3);
        var fixture = new Harmony("hallelujahjeff.qud.zh.configured-death.fixture");
        fixture.Patch(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Destroy)),
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(CaptureConfiguredDeathDestroy))));
        try
        {
            genders["nonspecific"] = new Gender("nonspecific", _PseudoPlural: (bool)gender.Attribute("PseudoPlural"),
                _Subjective: (string)gender.Attribute("Subjective"), _Objective: (string)gender.Attribute("Objective"),
                _PossessiveAdjective: (string)gender.Attribute("PossessiveAdjective"));
            using var rows = new StreamWriter(Path.Combine(directory, "harmony-configured-death-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (string id in ids)
                foreach (string route in new[] { "visible", "hidden", "explicit", "unregistered", "empty", "suppressed" })
                {
                    var blueprint = loaded[id];
                    var tags = blueprint.NamedNodes("tag").ToDictionary(row => row.Key, row => row.Value.GetAttribute("Value") ?? "");
                    Check(tags["CustomDeathMessage"] == source, "The original raw Klanq tag changed in " + id);
                    var subject = CookbookObject(id, "fixture");
                    subject.SetBlueprint(new GameObjectBlueprint { Name = id, Tags = tags });
                    subject.SetIntProperty("ProperNoun", 1);
                    subject.Physics = new Physics { ParentObject = subject, _CurrentCell = cell };
                    subject.Render = InitializeConfiguredPart(blueprint, new Render { ParentObject = subject });
                    subject.Render.Visible = route != "hidden";
                    string name = chinese ? "帕克斯·克兰克" : "Pax Klanq";
                    Check(subject.Render.DisplayName == name, "The bundled blueprint loaded the wrong Klanq name: " + subject.Render.DisplayName);
                    if (route is "unregistered" or "empty")
                        subject.SetStringProperty("CustomDeathMessage", route == "empty" ? "" : unknown);
                    if (route == "suppressed")
                        subject.SetIntProperty("NoDeathVerb", 1);
                    string expected = route switch
                    {
                        "hidden" or "empty" or "suppressed" => null,
                        "explicit" => explicitMessage,
                        "unregistered" => "{{W|" + name + " left an unregistered notice.}}",
                        _ => chinese ? "{{W|" + name + "散作一团繁殖孢子。}}〔第2轮〕"
                            : "{{W|" + name + " dissipates into a cloud of reproductive spores.}}",
                    };
                    configuredDeathDestroyed = null;
                    stepOutput.Clear();
                    Check(subject.Die(Message: route == "explicit" ? explicitMessage : null)
                        && configuredDeathDestroyed == subject && !(bool)dying.GetValue(subject), "The original NPC death did not complete: " + id + " / " + route);
                    string text = stepOutput.Count == 0 ? null : stepOutput.Single().Message;
                    Check(text == expected && (stepOutput.Count == 0 || stepOutput[0].Channel == "log"),
                        "The original Klanq death used the wrong text or outlet: " + id + " / " + route + " / " + text);
                    rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                    {
                        id, route, name, source = tags["CustomDeathMessage"], text, outlet = stepOutput.Count == 0 ? null : stepOutput[0].Channel,
                        destroyed = configuredDeathDestroyed == subject,
                    }));
                }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            core.Game = previous;
            if (hadNonspecific)
                genders["nonspecific"] = priorNonspecific;
            else
                genders.Remove("nonspecific");
            stepOutput.Clear();
            stepOutput.AddRange(priorSteps);
            configuredDeathDestroyed = null;
        }
        System.Console.WriteLine("Configured death: native Klanq blueprint inheritance, visible NPC death log, precedence and stock silence.");
    }
    private static (GameObject Player, DialogResult Answer, string Faction, List<(string Kind, string Text, int Ego)> Trace) psycheReward;

    private static void TracePsyche(string kind, string text)
        => psycheReward.Trace.Add((kind, text, psycheReward.Player.GetStat("Ego").BaseValue));

    private static bool PsycheAnswer(string Message, string Sound, bool AllowEscape, DialogResult defaultResult,
        Action<DialogResult> callback, ref DialogResult __result)
    {
        Check(Sound == PsycheSound && AllowEscape && defaultResult == DialogResult.Yes && callback == null,
            "The original psyche offer controls or sound changed.");
        TracePsyche("offer", Message);
        __result = psycheReward.Answer;
        return false;
    }

    private static bool PsychePopup(string Message, string Title, string Sound, bool CopyScrap,
        bool Capitalize, bool DimBackground, bool LogMessage, Genkit.Location2D PopupLocation)
    {
        Check(Title == null && Sound == PsycheSound && CopyScrap && Capitalize && DimBackground && LogMessage && PopupLocation == null,
            "The psyche result changed its popup or right-side log options.");
        TracePsyche("popup", Message);
        return false;
    }

    private static bool PsycheFaction(bool VisibleOnly, ref string __result)
    {
        Check(VisibleOnly, "A hidden faction entered the original psyche story.");
        TracePsyche("faction", null);
        __result = psycheReward.Faction;
        return false;
    }

    private static void PsycheJournal(string text) => TracePsyche("journal", text);

    private static bool PsycheAchievement(AchievementInfo __instance)
    {
        Check(__instance == Achievement.ABSORB_PSYCHE, "A different achievement was unlocked.");
        TracePsyche("achievement", null);
        return false;
    }

    private sealed class PsycheHistoryRandom : Random
    {
        internal readonly List<int> Bounds = new List<int>();
        internal PsycheHistoryRandom(int seed) : base(seed) { }
        public override int Next(int min, int max)
        {
            Check(min == 0, "Unexpected lower bound in the psyche history draw.");
            Bounds.Add(max);
            return base.Next(min, max);
        }
    }

    private static void VerifyPsycheRewards(bool chinese)
    {
        const string mark = "〔第2轮〕";
        var patch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.PsycheRewardPatch");
        if (patch == null)
            return;
        var original = AccessTools.Method(typeof(AbsorbablePsyche), nameof(AbsorbablePsyche.HandleEvent),
            new[] { typeof(BeforeDeathRemovalEvent) });
        var instructions = PatchProcessor.GetCurrentInstructions(original);
        foreach (string name in new[] { "Display", "Record" })
            Check(instructions.Count(op => op.Calls(AccessTools.Method(patch, name))) == 3,
                "Psyche reward hook missing from a stock call site: " + name);

        var fixture = new Harmony("hallelujahjeff.qud.zh.psyche.reward.fixture");
        void Prefix(MethodBase method, string handler, int priority = Priority.Last)
            => fixture.Patch(method, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), handler)) { priority = priority });
        var oldCore = XRLCore.Core;
        var oldGenders = Gender.Genders;
        var oldPronouns = PronounSet.DefaultPlayer;
        var oldWorld = Stat.Rnd;
        var oldHistory = Stat.Rnd4;
        var oldJournal = JournalAPI.Accomplishments;

        GameObject Person(string name, bool proper)
        {
            var person = new GameObject { Render = new Render { DisplayName = name }, GenderName = "neuter", PronounSetName = "" };
            GC.SuppressFinalize(person);
            var blueprint = new GameObjectBlueprint { Name = name };
            AccessTools.Field(typeof(GameObjectBlueprint), "_Proper").SetValue(blueprint, (bool?)proper);
            person.SetBlueprint(blueprint);
            if (proper)
                person.SetIntProperty("ProperNoun", 1);
            return person;
        }
        try
        {
            Prefix(AccessTools.Method(typeof(Popup), nameof(Popup.ShowYesNo),
                new[] { typeof(string), typeof(string), typeof(bool), typeof(DialogResult), typeof(Action<DialogResult>) }), nameof(PsycheAnswer));
            Prefix(AccessTools.Method(typeof(Popup), nameof(Popup.Show)), nameof(PsychePopup), Priority.First);
            Prefix(AccessTools.Method(typeof(Factions), nameof(Factions.GetMostLikedFormattedName)), nameof(PsycheFaction));
            Prefix(AccessTools.Method(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment)), nameof(PsycheJournal));
            Prefix(AccessTools.Method(typeof(AchievementInfo), nameof(AchievementInfo.Unlock)), nameof(PsycheAchievement));
            Gender.Genders = new StringMap<Gender> { ["neuter"] = new Gender("neuter") };
            PronounSet.DefaultPlayer = new PronounSet(_Subjective: "you", _Objective: "you", _PossessiveAdjective: "your");
            var core = Blank<XRLCore>();
            XRLCore.Core = core;
            int Seed(bool hit) => Enumerable.Range(0, 1000).First(guess =>
                (new Random(guess).Next(1, 101) <= AbsorbablePsyche.ABSORB_CHANCE) == hit);
            var scenarios = new[] {
                (Branch: "accept", Bonus: 3, Roll: true, Result: DialogResult.Yes),
                (Branch: "decline", Bonus: 2, Roll: true, Result: DialogResult.No),
                (Branch: "cancel", Bonus: 4, Roll: true, Result: DialogResult.Cancel),
                (Branch: "ordinary", Bonus: 2, Roll: false, Result: DialogResult.Yes),
                (Branch: "other killer", Bonus: 5, Roll: true, Result: DialogResult.Yes),
                (Branch: "no reward", Bonus: 0, Roll: true, Result: DialogResult.Yes),
            };
            foreach (var scenario in scenarios)
            {
                string branch = scenario.Branch;
                bool active = branch != "other killer" && branch != "no reward";
                bool accepted = branch == "accept";
                bool offered = active && scenario.Roll;
                for (int seed = 0; seed < 6; seed++)
                {
                    var hero = Person(chinese ? "旅人" : "Traveler", true);
                    hero.Statistics["Ego"] = new Statistic(new StatisticBlueprint { Name = "Ego", Minimum = 0 }) { _Value = 10, Owner = hero };
                    bool proper = seed % 2 == 0;
                    var name = chinese ? proper ? "{{R|红鳍}}" : "{{R|灵能猎手}}" : proper ? "{{R|Redfin}}" : "{{R|psychic hunter}}";
                    var victim = Person(name, proper);
                    string coalition = chinese ? "绿洲同盟" : "the Oasis League";
                    string faction = "{{G|" + coalition + "}}";
                    var historyRandom = new PsycheHistoryRandom(seed);
                    core.Game = Blank<XRLGame>();
                    core.Game.Player = new GamePlayer { _Body = hero };
                    core.Game.PlayerName = hero.Render.DisplayName;
                    core.Game.StringGameState = new Dictionary<string, string>();
                    core.Game.IntGameState = new Dictionary<string, int>();
                    core.Game.RegisteredEvents = EventRegistry.Get();
                    core.Game.TimeTicks = Calendar.TurnsPerDay * 16L;
                    core.Game.sultanHistory = new History(0, historyRandom);
                    JournalAPI.Accomplishments = new List<JournalAccomplishment>();
                    psycheReward = (hero, scenario.Result, faction, new List<(string, string, int)>());
                    var psyche = new AbsorbablePsyche { EgoBonus = scenario.Bonus, ParentObject = victim };
                    var death = new BeforeDeathRemovalEvent { Killer = branch == "other killer" ? Person("other killer", false) : hero, Dying = victim };
                    var worldBaseline = new Random(Seed(scenario.Roll));
                    Stat.Rnd = new Random(Seed(scenario.Roll));
                    Stat.Rnd4 = historyRandom;
                    if (active)
                        worldBaseline.Next(1, 101);

                    Check(psyche.HandleEvent(death) && psyche.HandleEvent(death), "Psyche handling changed event completion or consumed its repeat dispatch.");
                    Check(psyche.EgoBonus == (active ? 0 : scenario.Bonus) && Stat.Rnd.Next() == worldBaseline.Next(),
                        "Psyche repeat dispatch, roll, or original bonus handling changed: " + branch);
                    var trace = psycheReward.Trace;
                    string stages = !active ? "" : accepted ? "offer,popup,faction,journal,achievement"
                        : offered ? "offer,popup,faction,journal" : "faction,journal";
                    Check(string.Join(",", trace.Select(row => row.Kind)) == stages
                        && trace.All(row => row.Ego == (accepted && row.Kind != "offer" ? 10 + scenario.Bonus : 10)),
                        "Original psyche event order or applied bonus changed: " + branch + " / " + string.Join(",", trace.Select(row => row.Kind + "=" + row.Ego)));
                    Check(hero.GetStat("Ego").BaseValue == (accepted ? 10 + scenario.Bonus : 10)
                        && JournalAPI.Accomplishments.Count == (active ? 1 : 0), "The reward or journal entry was duplicated.");
                    int[] expectedBounds = !active ? Array.Empty<int>() : offered ? new[] { 3 } : new[] { 3, 2 };
                    Check(historyRandom.Bounds.SequenceEqual(expectedBounds),
                        "The original history draw order changed: " + string.Join(",", historyRandom.Bounds));
                    var historyBaseline = new Random(seed);
                    int pretender = active ? historyBaseline.Next(0, 3) : -1;
                    if (active && !offered)
                        historyBaseline.Next(0, 2);
                    Check(historyRandom.Next() == historyBaseline.Next(), "Psyche history no longer agrees with the original random stream.");
                    if (!active)
                        continue;

                    var journal = JournalAPI.Accomplishments.Single();
                    Check(journal.Revealed && journal.Category == "general" && journal.MuralCategory == MuralCategory.Slays
                        && journal.MuralWeight == (accepted ? MuralWeight.High : MuralWeight.Medium)
                        && journal.Time == core.Game.TimeTicks && journal.ID == null && journal.AggregateWith == null && !journal.Tradable,
                        "Original psyche journal metadata changed.");
                    string fullReference = victim.GetReferenceDisplayName(WithDefiniteArticle: true);
                    if (offered)
                    {
                        string prompt = trace[0].Text;
                        string popup = trace[1].Text;
                        Check(prompt.Contains(chinese ? name : fullReference)
                            && prompt.EndsWith(chinese ? $"（永久增加{scenario.Bonus}点自我）{mark}" : "(+1 Ego permanently)", StringComparison.Ordinal),
                            "Psyche offer did not preserve the name and actual Chinese reward: " + prompt);
                        string expected = chinese
                            ? accepted ? $"你编码了{name}的心灵，获得 +{{{{C|{scenario.Bonus}}}}} {{{{Y|自我}}}}！{mark}"
                                : $"你停下脚步，看着{name}的心灵消散无踪。{mark}"
                            : accepted ? "You encode the psyche of " + victim.BaseDisplayName + " and gain +{{C|1}} {{Y|Ego}}!"
                                : "You pause as the psyche of " + victim.BaseDisplayName + " radiates into nothingness.";
                        Check(popup == expected, "Incorrect psyche popup or English fallback: " + popup + " expected " + expected);
                    }
                    if (chinese)
                    {
                        string[] terms = { "觊觎者", "宣称者", "有志者" };
                        Check(journal.Text.StartsWith("你杀死了" + name, StringComparison.Ordinal)
                            && journal.MuralText.Contains("旅人杀死了" + name)
                            && journal.GospelText.StartsWith($"{Calendar.GetYear()}年{Calendar.GetMonth()}月，一名{terms[pretender]}向旅人", StringComparison.Ordinal)
                            && journal.GospelText.Contains(faction), "Psyche journal name, date, colored faction or random title was wrong: "
                                + journal.Text + " / " + journal.MuralText + " / " + journal.GospelText);
                        Check(journal.Text.EndsWith(mark, StringComparison.Ordinal)
                            && !journal.MuralText.Contains(mark) && !journal.GospelText.Contains(mark),
                            "The psyche entry lost its visible mark or stored it in one of the archived unmarked narrative fields.");
                        foreach (string text in new[] { journal.Text, journal.MuralText, journal.GospelText })
                            Check(!System.Text.RegularExpressions.Regex.IsMatch(text, @"<|=|\b(?:the|a|an|it|his|her|either|own)\b",
                                    System.Text.RegularExpressions.RegexOptions.IgnoreCase), "Psyche journal contains an unrendered placeholder or English grammar: " + text);
                        Check(journal.GospelText.Contains(accepted ? "吸收进自己的心灵" : offered ? "任其消散于虚无" : "没有将对方的心灵打散"),
                            "Psyche journal used the wrong outcome sentence.");
                    }
                    else
                    {
                        string[] terms = { "a pretender", "a claimant", "an aspirant" };
                        string reference = offered && !accepted ? victim.GetReferenceDisplayName() : fullReference;
                        Check(journal.Text.StartsWith("You slew " + reference, StringComparison.Ordinal)
                            && journal.MuralText.StartsWith("After a climactic battle of wills, Traveler slew " + fullReference, StringComparison.Ordinal)
                            && journal.GospelText.StartsWith($"In the month of {Calendar.GetMonth()} of {Calendar.GetYear()}, Traveler was challenged by {terms[pretender]}",
                                StringComparison.Ordinal) && journal.GospelText.Contains(faction) && !journal.GospelText.Contains(mark),
                            "The stock English journal changed: " + journal.Text + " / " + journal.MuralText + " / " + journal.GospelText);
                    }
                }
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            psycheReward = default;
            JournalAPI.Accomplishments = oldJournal;
            Stat.Rnd = oldWorld;
            Stat.Rnd4 = oldHistory;
            Gender.Genders = oldGenders;
            PronounSet.DefaultPlayer = oldPronouns;
            XRLCore.Core = oldCore;
        }
        Console.WriteLine("Psyche rewards: 36 stock events with repeat dispatch, three history outlets, original random choices, and unmodified reward order.");
    }

    private static readonly List<AchievementInfo> specialAchievements = new List<AchievementInfo>();
    private static readonly List<string> debugDeathPrompts = new();
    private static DialogResult debugDeathAnswer;

    private static bool CaptureDebugDeathConfirmation(string Message, string Sound, bool AllowEscape, DialogResult defaultResult,
        Action<DialogResult> callback, ref DialogResult __result)
    {
        Check(Sound == PsycheSound && AllowEscape && defaultResult == DialogResult.No && callback == null,
            "Debug death confirmation changed its sound or response controls.");
        debugDeathPrompts.Add(Message);
        __result = debugDeathAnswer;
        return false;
    }

    private static bool CaptureSpecialAchievement(AchievementInfo __instance)
    {
        specialAchievements.Add(__instance);
        return false;
    }

    private static void VerifySpecialDeaths(bool chinese, XRLCore core, string catalog, string directory)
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
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.FireEvent), new[] { typeof(Event) }), nameof(RouteLiquidDamage));
            Prefix(AccessTools.Method(typeof(Damage), nameof(Damage.PlaySound)), nameof(SkipConsumedUi));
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

            var confirmation = AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowYesNo),
                new[] { typeof(string), typeof(string), typeof(bool), typeof(DialogResult), typeof(Action<DialogResult>) });
            bool oldConfirm = Options.AllowReallydie;
            Prefix(confirmation, nameof(CaptureDebugDeathConfirmation));
            try
            {
                Options.AllowReallydie = true;
                debugDeathPrompts.Clear();
                debugDeathAnswer = DialogResult.No;
                Check(!Start().Destroy() && core.Game.Running && core.Game.DeathReason == null, "Declined destroy stopped the game.");
                Check(!Start().Die(Reason: custom) && core.Game.Running && consumedJournal == null, "Declined death stopped the game or recorded a journal.");
                var dominated = Start();
                dominated.Effects.Add(new Dominated { Duration = 1 });
                debugDeathAnswer = DialogResult.Yes;
                Check(dominated.Destroy() && !core.Game.Running && core.Game.DeathReason == destroyReasons[2], "Accepted dominated death changed the original result.");
                string prompt = chinese ? "调试：你真的想死吗？〔第2轮〕" : "DEBUG: Do you really want to die?";
                Check(debugDeathPrompts.SequenceEqual(Enumerable.Repeat(prompt, 3)), "One of the three debug death confirmations missed its translation.");
            }
            finally
            {
                Options.AllowReallydie = oldConfirm;
                fixture.Unpatch(confirmation, HarmonyPatchType.Prefix, fixture.Id);
            }
            System.Console.WriteLine("Debug death confirmation: original normal destruction, domination and regular death responses.");

            Prefix(AccessTools.DeclaredMethod(typeof(IActivePart), nameof(IActivePart.GetActivePartStatus)), nameof(PoweredFixtureStatus));
            foreach (var (create, name) in new (Func<IActivePart>, string)[] {
                (() => new Capacitor { CatastrophicDisable = true, MinimumChargeToExplode = 1, Charge = 10 }, "capacitor"),
                (() => new Clockwork { CatastrophicDisable = true, MinimumChargeToExplode = 1, Charge = 10 }, "clockwork"),
                (() => new Flywheel { CatastrophicDisable = true, MinimumChargeToExplode = 1, Charge = 10 }, "flywheel"),
                (() => new FusionReactor { CatastrophicDisable = true, ExplodeChance = 100, Description = "fusion reactor" }, "fusion reactor"),
                (() => new FusionReactor { CatastrophicDisable = true, ExplodeChance = 100, Description = "micro-fusion reactor" }, "micro-fusion reactor"),
            })
            {
                var part = create();
                var patient = Start();
                part.ParentObject = patient;
                poweredFixture = part;
                poweredStatus = ActivePartStatus.Operational;
                part.HandleEvent(new EffectAppliedEvent());
                Check(core.Game.Running, "An operating device reported catastrophic failure.");
                poweredStatus = ActivePartStatus.EMP;
                part.HandleEvent(new EffectAppliedEvent());
                string raw = "Your " + name + " failed catastrophically.";
                Finished(raw, chinese ? Render(raw) : raw, dated: true);
                if (part is FusionReactor reactor)
                    Check((bool)AccessTools.DeclaredField(typeof(FusionReactor), "ForceExplode").GetValue(reactor) && reactor.PartWasDisabled,
                        "A reactor failure lost its original explosion state.");
                var player = Start();
                string companionName = chinese ? "{{Y|绒尾}}" : "{{Y|Fuzz Tail}}";
                var companion = Person(companionName);
                companion.Brain = new Brain { ParentObject = companion };
                ((GameObjectReference)AccessTools.Field(typeof(Brain), "LeaderReference").GetValue(companion.Brain)).Object = player;
                companion.SetIntProperty("NoFollowerDeathPopup", 1);
                string thirdPerson = companion.Its + " " + name + " failed catastrophically.";
                lastPopup = null;
                stepOutput.Clear();
                var companionPart = create();
                companionPart.ParentObject = companion;
                poweredFixture = companionPart;
                companionPart.HandleEvent(new EffectAppliedEvent());
                string notice = stepOutput.Single().Message;
                Check(core.Game.Running && lastPopup == null && notice == (chinese ? "你的同伴" + Render(raw, person: companionName)
                    : "Your companion, " + companionName + ", died. " + thirdPerson),
                    "A catastrophic device failure changed the companion death log: " + notice);
            }
            poweredFixture = null;
            System.Console.WriteLine("Device failures: stock capacitor, clockwork, flywheel and both reactor descriptions reach the existing death display.");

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
            var phaseReturn = PatchProcessor.GetOriginalInstructions(AccessTools.DeclaredMethod(typeof(Phased), nameof(Phased.Remove)));
            Check(phaseReturn.Count(op => op.LoadsConstant("Phasing Into Walls Die Reason")) == 1
                && phaseReturn.Count(op => op.LoadsConstant("Phasing Into Walls Die ThirdPersonReason")) == 1
                && phaseReturn.Count(op => op.Calls(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Die)))) == 1,
                "The blocked phase-return route no longer passes the already localized cause through the native death call.");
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

            const string collapse = "You fell apart.";
            var collapsingPlayer = Start();
            new FallsApart { ParentObject = collapsingPlayer, TurnsLeft = 1, Duration = "1" }.TurnTick(0, 1);
            Finished(collapse, chinese ? Render(collapse) : collapse, dated: true);
            foreach (bool logOnly in new[] { false, true })
            {
                var leader = Start();
                string name = chinese ? "{{Y|绒尾}}" : "{{Y|Fuzz Tail}}";
                var follower = Person(name);
                follower.Brain = new Brain { ParentObject = follower };
                ((GameObjectReference)AccessTools.Field(typeof(Brain), "LeaderReference").GetValue(follower.Brain)).Object = leader;
                if (logOnly)
                    follower.SetIntProperty("NoFollowerDeathPopup", 1);
                string english = "Your companion, " + name + ", died. " + follower.It + " fell apart.";
                lastPopup = null;
                stepOutput.Clear();
                new FallsApart { ParentObject = follower, TurnsLeft = 1, Duration = "1", Message = "" }.TurnTick(0, 1);
                string output = logOnly ? stepOutput.Single().Message : lastPopup;
                Check(output == (chinese ? "你的同伴" + Render(collapse, person: name) : english)
                    && core.Game.Running && (logOnly ? lastPopup == null : stepOutput.Count == 0),
                    "Fall-apart death changed the companion notice or its channel: " + output);
            }
            System.Console.WriteLine("Fall-apart deaths: original player and companion expiry, including the optional log-only notification.");

            const string dissipated = "You dissipated.";
            var dissipating = Start();
            new Gas { ParentObject = dissipating }.Dissipate();
            Finished(dissipated, chinese ? Render(dissipated) : dissipated, dated: true);
            Console.WriteLine("Gas dissipation archive: original player producer, stored cause, popup and dated death record.");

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

            var explode = AccessTools.DeclaredMethod(typeof(Physics), "ExplosionDamage");
            var blastZone = new Zone(80, 25);
            var blastCell = blastZone.GetCell(4, 4);
            var impactCell = blastZone.GetCell(5, 4);
            var bomb = Person(chinese ? "{{C|爆炸物}}〔本轮〕" : "{{C|charge}}");
            var saboteur = Person(chinese ? "{{R|破坏者}}〔本轮〕" : "{{R|saboteur}}");
            var copy = Person("echo");
            string copyName = chinese ? "{{m|旅人的幽影}}" : "{{m|an echo of the traveler}}";
            copy.SetStringProperty("PlayerCopy", "true");
            copy.SetStringProperty("PlayerCopyDescription", copyName);

            (string Reason, string ThirdPerson) Blast(GameObject victim, GameObject owner, GameObject origin, bool neutron)
            {
                victim.Physics._CurrentCell = impactCell;
                liquidDamageTarget = victim;
                liquidDamageRequest = null;
                try
                {
                    explode.Invoke(null, new object[] { victim, owner, blastCell, impactCell, 1250, victim.GetPhase(), null, 1f,
                        neutron, true, origin, true });
                    string reason = liquidDamageRequest?.GetStringParameter("DeathReason");
                    string thirdPerson = liquidDamageRequest?.GetStringParameter("ThirdPersonDeathReason");
                    Check(victim.hitpoints == 95 && !string.IsNullOrEmpty(reason) && !string.IsNullOrEmpty(thirdPerson)
                        && ReferenceEquals(victim.Physics.LastDeathReason, reason)
                        && ReferenceEquals(victim.Physics.LastThirdPersonDeathReason, thirdPerson),
                        "The explosion context changed the raw cause, HP or damage dispatch.");
                    return (reason, thirdPerson);
                }
                finally
                {
                    liquidDamageTarget = null;
                    liquidDamageRequest = null;
                }
            }

            foreach (var (origin, owner, neutron, translated) in new[] {
                ("none", "none", false, "你在爆炸中身亡。"),
                ("none", "foe", false, "你死于{{R|破坏者}}引发的爆炸。"),
                ("none", "self", false, "你死于自己引发的爆炸。"),
                ("bomb", "none", false, "你死于{{C|爆炸物}}的爆炸。"),
                ("bomb", "origin", false, "你死于{{C|爆炸物}}的爆炸。"),
                ("bomb", "foe", false, "你被{{R|破坏者}}引爆的{{C|爆炸物}}炸死了。"),
                ("bomb", "self", false, "你引爆了{{C|爆炸物}}，在爆炸中身亡。"),
                ("bomb", "copy", false, "你被{{m|旅人的幽影}}引爆的{{C|爆炸物}}炸死了。"),
                ("self", "foe", false, "你被{{R|破坏者}}引爆了。"),
                ("self", "self", false, "你爆炸了。"),
                ("bomb", "foe", true, "你被千颗太阳的重量压垮了。"),
            })
            {
                var victim = Start();
                var device = origin == "self" ? victim : origin == "bomb" ? bomb : null;
                var responsible = owner switch { "self" => victim, "foe" => saboteur, "copy" => copy, "origin" => device, _ => null };
                var (raw, _) = Blast(victim, responsible, device, neutron);
                Check(victim.Physics.CheckHP(0), "The stock blast did not reach the death handler.");
                Finished(raw, chinese ? translated + StatusMark : raw, dated: true);
            }

            foreach (bool legacy in new[] { true, false })
            {
                var victim = Start();
                string stored = legacy ? "one of your Temporal Fugue clones"
                    : Strings._T("TemporalFugue Player Copy Description", "one of =player.possessiveAdjective= =context= clones")
                        .SetSubject(victim).SetArgument("context", XRL.World.Parts.Mutation.TemporalFugue.FugueCopyDefaultContext).ToString();
                copy.SetStringProperty("PlayerCopyDescription", stored);
                var (raw, _) = Blast(victim, copy, bomb, false);
                Check(victim.Physics.CheckHP(0) && raw.Contains(stored) && copy.GetStringProperty("PlayerCopyDescription") == stored,
                    "The death handler changed the stored clone description or raw cause.");
                Finished(raw, chinese ? "你被你的一个时间错位分身引爆的{{C|爆炸物}}炸死了。" + StatusMark : raw, dated: true);
            }
            Console.WriteLine("Temporal Fugue blast: legacy and current clone descriptions in popup, journal, and score.");

            foreach (bool logOnly in new[] { false, true })
            {
                var player = Start();
                string name = chinese ? "{{Y|绒尾}}〔本轮〕" : "{{Y|Fuzz Tail}}";
                var follower = Person(name);
                follower.Brain = new Brain { ParentObject = follower };
                ((GameObjectReference)AccessTools.Field(typeof(Brain), "LeaderReference").GetValue(follower.Brain)).Object = player;
                if (logOnly)
                    follower.SetIntProperty("NoFollowerDeathPopup", 1);
                var (reason, thirdPerson) = Blast(follower, player, bomb, false);
                lastPopup = null;
                stepOutput.Clear();
                Check(follower.Destroy(reason, ThirdPersonReason: thirdPerson), "The stock companion blast destroy failed.");
                string output = logOnly ? stepOutput.Single().Message : lastPopup;
                Check(chinese ? output == "你的同伴{{Y|绒尾}}被你引爆的{{C|爆炸物}}炸死了。" + StatusMark
                    : output.StartsWith("Your companion, {{Y|Fuzz Tail}}, died. ") && output.Contains("explosion of"),
                    "Companion blast notice used the wrong source, victim, or channel: " + output);
                Check(core.Game.Running && consumedPopup == default && (logOnly ? lastPopup == null : stepOutput.Count == 0),
                    "Companion blast changed the original output channel or game state.");
            }
            System.Console.WriteLine("Explosion deaths: 11 stock player paths, two companion channels and unchanged stored causes.");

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

            var locale = Blank<ModInfo>();
            locale.ID = HallelujahJeff.QudZhWorkshopProbe.ScopedStringLoadPatch.ModId;
            WithProbeStringLayer(chinese, () => new[] { Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml") }, () =>
            {
                var abandon = AccessTools.DeclaredMethod(typeof(XRLCore), "AbandonHope");
                using (var exitReceipt = new StreamWriter(Path.Combine(directory, "harmony-abandon-hope-" + (chinese ? "zh" : "en") + ".jsonl")))
                foreach (int day in new[] { 1, 15, 16 })
                {
                    Start();
                    core.Game.TimeTicks = Calendar.TurnsPerDay * (long)day;
                    abandon.Invoke(core, null);
                    string reason = chinese ? "你放弃了所有希望。" : "You abandoned all hope.";
                    string date = day == 15 ? "的" + Strings._S("Calendar Day 15", "Ides") : day + "日";
                    string journal = chinese ? Calendar.GetMonth() + "月" + date + "，" + reason + StatusMark : EnglishDate(reason);
                    using var end = TextBuilder.Get();
                    core.ConstructScore(null, end, out string cause);
                    Check(core.Game.Running && core.Game.DeathCategory == "exit" && core.Game.DeathReason == reason
                        && cause == reason && end.ToString() == reason + "\n" && consumedPopup == default && consumedJournal == journal,
                        "The original abandonment changed its stored exit cause, score or dated journal: " + consumedJournal);
                    exitReceipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                    {
                        day, reason = cause, category = core.Game.DeathCategory, running = core.Game.Running,
                        journal = consumedJournal, score = end.ToString(),
                    }));
                }
                Console.WriteLine("Abandon hope: original exit reason, final score text, native dated journal and unchanged running state.");
                string brokeApart = DoubleContainer.BrokeApartMessage();
                Check(brokeApart == (chinese ? "你四分五裂了。" : "You broke apart."), "The configured cause did not use its exact language key: " + brokeApart);
                using var receipt = new StreamWriter(Path.Combine(directory, "harmony-paired-container-cause-" + (chinese ? "zh" : "en") + ".jsonl"));
                foreach (bool directDeath in new[] { false, true })
                {
                    var container = Start();
                    if (directDeath)
                        container.Die(Reason: brokeApart);
                    else
                        container.Destroy(brokeApart);
                    string expected = chinese ? Render("You broke apart.") : brokeApart;
                    Finished(brokeApart, expected, dated: directDeath,
                        popupMessage: chinese || directDeath ? expected : "You die! (good job)");
                    receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                    {
                        route = directDeath ? "die" : "destroy", raw = core.Game.DeathReason,
                        popup = consumedPopup.Message, journal = consumedJournal, running = core.Game.Running,
                    }));
                }
            }, locale, standaloneOnly: true);
            var breakReason = AccessTools.DeclaredMethod(typeof(DoubleContainer), nameof(DoubleContainer.BrokeApartMessage));
            var entered = AccessTools.DeclaredMethod(typeof(DoubleContainer), nameof(DoubleContainer.HandleEvent),
                new[] { typeof(EnteredCellEvent) });
            var cleanup = AccessTools.DeclaredMethod(typeof(DoubleContainer), nameof(DoubleContainer.HandleEvent),
                new[] { typeof(BeforeDeathRemovalEvent) });
            var die = AccessTools.Method(typeof(GameObject), nameof(GameObject.Die));
            var enteredOps = PatchProcessor.GetOriginalInstructions(entered);
            var cleanupOps = PatchProcessor.GetOriginalInstructions(cleanup);
            Check(enteredOps.Count(op => op.Calls(breakReason)) == 2 && enteredOps.Count(op => op.Calls(die)) == 1
                && enteredOps.Count(op => op.Calls(destroy)) == 1 && cleanupOps.Count(op => op.Calls(breakReason)) == 1
                && cleanupOps.Count(op => op.Calls(destroy)) == 1, "A paired container stopped using its common cause at a stock output.");
            System.Console.WriteLine("Paired containers: all three stock reason arguments use the shared cause, with Die and Destroy displays verified.");

            const string trampled = "You were stepped on.";
            var steppedPlayer = Start();
            new LootOnStep { ParentObject = steppedPlayer }.SteppedOn(Person("Walker"), Accidental: true);
            Finished(trampled, chinese ? Render(trampled) : trampled, dated: true);
            foreach (bool logOnly in new[] { false, true })
            {
                var walker = Start();
                string name = chinese ? "{{Y|绒尾}}" : "{{Y|Fuzz Tail}}";
                var follower = Person(name);
                follower.Brain = new Brain { ParentObject = follower };
                ((GameObjectReference)AccessTools.Field(typeof(Brain), "LeaderReference").GetValue(follower.Brain)).Object = walker;
                if (logOnly)
                    follower.SetIntProperty("NoFollowerDeathPopup", 1);
                string english = "Your companion, " + name + ", died. " + follower.Does("were", Pronoun: true) + " stepped on.";
                lastPopup = null;
                stepOutput.Clear();
                new LootOnStep { ParentObject = follower }.SteppedOn(walker, Accidental: true);
                string notice = logOnly ? stepOutput.Single().Message : lastPopup;
                Check(notice == (chinese ? "你的同伴" + Render(trampled, person: name) : english)
                    && core.Game.Running && (logOnly ? lastPopup == null : stepOutput.Count == 0),
                    "Stepped-on companion lost the cause or notification preference: " + notice);
            }
            System.Console.WriteLine("Stepped-on death: executed the original cause for player and companion, journal, popup and log verified.");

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
