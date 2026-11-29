using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using ConsoleLib.Console;
using Genkit;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using HistoryKit;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Qud.API;
using XRL;
using XRL.Annals;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Core;
using XRL.Language;
using XRL.Names;
using XRL.Rules;
using XRL.UI;
using XRL.World;
using XRL.World.Anatomy;
using XRL.World.Capabilities;
using XRL.World.Conversations;
using XRL.World.Conversations.Parts;
using XRL.World.ObjectBuilders;
using XRL.World.Parts;
using XRL.World.QuestManagers;
using XRL.World.Skills.Cooking;
using XRL.World.Text;
using XRL.World.Text.Delegates;
using XRL.World.WorldBuilders;
using XRL.World.ZoneBuilders;
using SpiceContext = XRL.World.Text.Delegates.SpiceContext;
using Strings = XRL.Language.Strings;

internal static partial class QuestPreviewProbe
{
    private static Quest capturedSpreadQuest;

    private static bool CaptureSpreadQuest(Quest Quest, string QuestGiverName, ref Quest __result)
    {
        Check(QuestGiverName == "Pax Klanq", "The original quest giver changed.");
        capturedSpreadQuest = __result = Quest;
        return false;
    }

    private static bool SpreadPaxFactionMembers(string Faction, ref bool __result)
    {
        __result = Faction == "fixture";
        return false;
    }

    private static bool SpreadPaxItemSample(string Blueprint, ref GameObject __result)
    {
        Check(Blueprint == "quest-spread-widget", "The native item draw selected the wrong fixture blueprint.");
        __result = CookbookObject(Blueprint, "horn");
        __result.GenderName = "neuter";
        return false;
    }

    private static void ReplayGeneratedSpreadPax(bool chinese, string directory, XRLGame game, Harmony fixture,
        List<(string Target, string Title, string Body, string ZhTitle, string ZhBody)> targets)
    {
        var members = AccessTools.DeclaredMethod(typeof(GameObjectFactory), nameof(GameObjectFactory.AnyFactionMembers));
        var sample = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.CreateSample), new[] { typeof(string) });
        var oldStats = (Stat.Rand, Stat.Rnd, Stat.Rnd2, Stat.Rnd4, Stat.Rnd5, Calc.R);
        var oldGenders = (Gender.Genders, Gender.DefaultNeuter);
        try
        {
            Gender.Genders = new StringMap<Gender> { ["neuter"] = Gender.DefaultNeuter = new Gender("neuter") };
            fixture.Patch(members, prefix: new HarmonyMethod(EndingFixture(nameof(SpreadPaxFactionMembers))));
            fixture.Patch(sample, prefix: new HarmonyMethod(EndingFixture(nameof(SpreadPaxItemSample))));
            var expected = targets.Where(step => step.Target.StartsWith("Underground:") || step.Target.StartsWith("Place:"))
                .ToDictionary(step => step.Target);
            using var receipt = new StreamWriter(Path.Combine(directory, "harmony-spread-pax-generated-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (string embark in new[] { "Joppa", "Nomad" })
            {
                var covered = new HashSet<string>(StringComparer.Ordinal);
                for (int seed = 0; seed < 64; seed++)
                {
                    game.IntGameState["WorldSeed"] = seed;
                    game.StringGameState["embark"] = embark;
                    var system = new SpreadPax();
                    game.Systems = new List<IGameSystem> { system };
                    system.Init();
                    var generated = system.Steps.Select(step => (step.Target, step.Name, step.Text)).ToArray();
                    var next = new[] { Stat.Rand.Next(), Stat.Rnd.Next(), Stat.Rnd2.Next(), Stat.Rnd4.Next(), Stat.Rnd5.Next(), Calc.R.Next() };
                    Check(generated.Length == 6 && generated.Select(step => step.Name).Distinct().Count() == 6
                        && (embark == "Joppa" || generated.All(step => step.Target != "Place:Joppa")),
                        "Original SpreadPax did not generate six unique steps or honor the starting village.");
                    capturedSpreadQuest = null;
                    Check(SpreadPax.StartQuest() && capturedSpreadQuest is Quest, "The original SpreadPax start lost generated steps.");
                    var quest = capturedSpreadQuest;
                    system.Quest = quest;
                    Check(quest.StepsByID.Count == 6 && quest.ID == system.MyQuestID && Guid.TryParse(quest.ID, out _),
                        "The original SpreadPax start changed the generated quest identity.");
                    var log = string.Join("\n", QuestLog.GetLinesForQuest(quest, Clip: false));
                    var displayed = new List<object>();
                    for (int i = 0; i < generated.Length; i++)
                    {
                        var (target, name, text) = generated[i];
                        string id = system.Steps[i].Name;
                        var step = quest.StepsByID[id];
                        Check(Guid.TryParse(id, out _) && id == step.ID && step.Name == name && step.Text == text
                            && system.Steps[i].Target == target && step.XP == 1500 && !step.Finished && !system.Steps[i].Finished,
                            "A generated objective lost its original data or GUID: " + target);
                        if (!expected.TryGetValue(target, out var label))
                            continue;
                        covered.Add(target);
                        string shownTitle = chinese ? label.ZhTitle + StatusMark : label.Title;
                        string shownBody = chinese ? label.ZhBody + StatusMark : label.Body;
                        Check(name == label.Title && text == label.Body && log.Contains(shownTitle) && log.Contains(shownBody),
                            "A stock-generated objective missed its quest log translation: " + target + " / " + log);
                        bool known = step.Finished;
                        stepOutput.Clear();
                        game.PopupFinishQuestStep(quest, step);
                        string message = chinese ? "你完成了任务「" + quest.DisplayName + "」的步骤「{{G|" + shownTitle + "}}」。"
                            : "You have finished the step, {{G|" + shownTitle + "}}, of the quest " + quest.DisplayName + "!";
                        string xp = chinese ? "\n你获得了 {{C|1500}} 点经验！" : "\nYou gain {{C|1500}} XP!";
                        Check(stepOutput.SequenceEqual(new[] { ("popup", message + xp, false), ("log", message, true) })
                            && step.Finished == known && step.XP == 1500,
                            "The stock generated-step completion popup or log lost its title, order or XP: " + target + " / " + string.Join(" / ", stepOutput));
                        displayed.Add(new { target, name, text, title = shownTitle, body = shownBody, completion = message });
                    }
                    receipt.WriteLine(JsonConvert.SerializeObject(new
                    {
                        embark, seed, targets = generated.Select(step => step.Target), next, displayed,
                    }));
                }
                Check(covered.SetEquals(expected.Keys.Where(target => embark == "Joppa" || target != "Place:Joppa")),
                    "The native SpreadPax seeds did not reach every available depth and place objective: " + embark);
            }
        }
        finally
        {
            fixture.Unpatch(members, HarmonyPatchType.Prefix, fixture.Id);
            fixture.Unpatch(sample, HarmonyPatchType.Prefix, fixture.Id);
            (Stat.Rand, Stat.Rnd, Stat.Rnd2, Stat.Rnd4, Stat.Rnd5, Calc.R) = oldStats;
            (Gender.Genders, Gender.DefaultNeuter) = oldGenders;
            stepOutput.Clear();
        }
        Console.WriteLine("Spread Klanq generation: 128 stock seeds, both starts, every depth and place title in the log and completion.");
    }

    private static void VerifySpreadPaxDisplays(bool chinese, string directory, string bundle)
    {
        var former = XRLCore.Core;
        var factoryField = AccessTools.Field(typeof(GameObjectFactory), "_Factory");
        var formerFactory = factoryField.GetValue(null);
        var factions = AccessTools.Field(typeof(Factions), "FactionTable");
        var formerFactions = factions.GetValue(null);
        var game = Blank<XRLGame>();
        game.IntGameState = new Dictionary<string, int>();
        game.StringGameState = new Dictionary<string, string>();
        game.Player = new GamePlayer();
        var core = Blank<XRLCore>();
        core.Game = game;
        XRLCore.Core = core;
        var fixture = new Harmony("qud.zh.probe.spread.pax");
        var start = AccessTools.DeclaredMethod(typeof(XRLGame), nameof(XRLGame.StartQuest),
            new[] { typeof(Quest), typeof(string), typeof(string), typeof(string) });
        fixture.Patch(start, prefix: new HarmonyMethod(EndingFixture(nameof(CaptureSpreadQuest))));
        try
        {
            var targets = new List<(string Target, string Title, string Body, string ZhTitle, string ZhBody)> {
                ("Underground:20", "Spread Klanq Deep in the Earth", "Puff Klanq spores at a depth of at least 20 levels.", "在地底深处传播克兰克", "在地下至少 20 层的位置喷洒克兰克孢子。"),
                ("Faction:fixture", "Spread Klanq to The Frog Council", "Puff Klanq spores on a sentient member of the Frog Council faction.", "向{{G|青蛙议会}}传播克兰克", "向{{G|青蛙议会}}的一位智慧成员喷洒克兰克孢子。"),
                ("Item:quest-spread-widget", "Spread Klanq onto A Horn", "Puff Klanq spores onto a horn", "在{{C|号角}}上传播克兰克", "向{{C|号角}}喷洒克兰克孢子。"),
            };
            var places = new[] { "乔帕", "基亚库基亚", "沥青矿", "锈蚀拱门", "锈井", "红岩", "砂砾门", "六日高跷", "戈尔戈萨", "拜塞斯达·苏萨", "奥蒙波奇" };
            for (int i = 0; i < SpreadPax.paxPlaces.Length; ++i)
            {
                string place = SpreadPax.paxPlaces[i];
                string raw = SpreadPax.paxPlacesDisplay.TryGetValue(place, out string display) ? display : place;
                string at = SpreadPax.paxPlacesPreposition.TryGetValue(place, out string preposition) ? preposition : "in";
                targets.Add(("Place:" + place, "Spread Klanq " + at + " " + raw, "Puff Klanq spores in the vicinity of " + raw + ".",
                    "在" + places[i] + "传播克兰克", "在" + places[i] + "附近喷洒克兰克孢子。"));
            }
            var system = new SpreadPax { Steps = targets.Select(x => new PaxQuestStep { Name = x.Title, Text = x.Body, Target = x.Target }).ToList() };
            game.Systems = new List<IGameSystem> { system };
            factions.SetValue(null, new Dictionary<string, Faction> {
                ["fixture"] = new Faction { Name = "fixture", DisplayName = "{{G|青蛙议会}}", Visible = true },
            });
            var factory = new GameObjectFactory();
            var blueprint = new GameObjectBlueprint { Name = "quest-spread-widget" };
            blueprint.Parts["Render"] = new GamePartBlueprint("Render") { Parameters = new Dictionary<string, string> { ["DisplayName"] = "{{C|号角}}" } };
            factory.Blueprints[blueprint.Name] = blueprint;
            factory.BlueprintList.Add(blueprint);
            factoryField.SetValue(null, factory);
            Check(SpreadPax.StartQuest() && capturedSpreadQuest is Quest, "The original SpreadPax start did not create a quest.");
            var quest = capturedSpreadQuest;
            string title = chinese ? "任选四种方式，把克兰克传遍卡德" + StatusMark : SpreadPax.questName;
            Check(quest.System == system && quest.ID == system.MyQuestID && quest.Name == SpreadPax.questName
                && quest.DisplayName == "{{W|" + title + "}}" && quest.StepsByID.Count == targets.Count,
                "The generated quest changed its title, source ID or steps.");
            string log = string.Join("\n", QuestLog.GetLinesForQuest(quest, Clip: false));
            for (int i = 0; i < targets.Count; ++i)
            {
                var expected = targets[i];
                var step = quest.StepsByID[system.Steps[i].Name];
                Check(step.Name == expected.Title && step.Text == expected.Body && step.XP == 1500 && system.Steps[i].Target == expected.Target
                    && log.Contains(chinese ? expected.ZhTitle + StatusMark : expected.Title)
                    && log.Contains(chinese ? expected.ZhBody + StatusMark : expected.Body), "A real quest log lost its generated target: " + expected.Target + " / " + log);
            }
            var unrecognized = quest.StepsByID[system.Steps[0].Name];
            unrecognized.Text = "Custom objective.";
            Check(string.Join("\n", QuestLog.GetLinesForQuest(quest, Clip: false)).Contains(unrecognized.Text), "A custom step lost its text.");

            var narrative = AccessTools.DeclaredMethod(typeof(HallelujahJeff.QudZhWorkshopProbe.QuestNarrativePatch), "Narrative");
            string Result(string text, string field) => (string)narrative.Invoke(null, new object[] { text, quest, field });
            Check(Result(quest.Accomplishment, nameof(Quest.Accomplishment)) == (chinese
                ? "你和同名的蘑菇科学家联手，把克兰克传遍了卡德。" + StatusMark : quest.Accomplishment), "The accomplishment did not use the original quest's narrative outlet.");
            foreach (var (day, number) in new[] { ("21st", "21"), ("Ides", "15"), ("第4日", "4") })
            {
                string raw = "Bless the " + day + " of Ubu Ut, when =name= cemented a historic alliance with the godhead Klanq and the two became one!"
                    + " Together the being known as Klanq-=name= puffed the Royal Vapor into every nook and crevice of Qud.";
                string mural = Result(raw, nameof(Quest.Hagiograph));
                Check(chinese ? mural.Contains("月" + number + "日") && Regex.Matches(mural, "=name=").Count == 2
                    && mural.EndsWith(StatusMark) && !mural.Contains("Ubu Ut") : mural == raw, "Wrong quest mural date or history placeholder: " + mural);
            }
            VerifyPaxLimbOutcomes(chinese, game, system);
            var mod = Blank<ModInfo>();
            mod.ID = "hallelujahjeff_qud_zh_harmony_preview";
            WithProbeStringLayer(chinese, () => new[] { Path.Combine(bundle, "QudZhBase.Strings.zh.xml") },
                () => ReplayGeneratedSpreadPax(chinese, directory, game, fixture, targets), mod, standaloneOnly: true);
        }
        finally
        {
            capturedSpreadQuest = null;
            fixture.UnpatchAll(fixture.Id);
            factoryField.SetValue(null, formerFactory);
            factions.SetValue(null, formerFactions);
            XRLCore.Core = former;
        }
        Console.WriteLine("Spread Klanq: stock start, 14 log objectives, original targets and IDs, plus three mural date formats.");
    }

    private static BodyPart paxLimb;
    private static GameObject paxInfection;
    private static bool paxAllowEquip;
    private static string paxTerrain;
    private static int paxDomainReads;
    private static readonly List<(string Text, string Mural, string Gospel, string BeforePopup)> paxJournal = new();

    private static bool MakePaxInfection(string ObjectBlueprint, ref GameObject __result)
    {
        Check(ObjectBlueprint == "PaxInfection", "The stock infection changed its blueprint.");
        __result = paxInfection;
        return false;
    }

    private static bool EquipPaxInfection(BodyPart __instance, GameObject Item, int? EnergyCost, bool Silent, bool ForDeepCopy,
        bool Forced, bool SemiForced, ref bool __result)
    {
        Check(__instance == paxLimb && Item == paxInfection && EnergyCost == 0 && Silent && SemiForced && !ForDeepCopy && !Forced,
            "The stock infection changed the equipment request.");
        if (paxAllowEquip)
            __instance._Equipped = Item;
        __result = paxAllowEquip;
        return false;
    }

    private static bool DestroyPaxInfection(GameObject __instance, bool Silent, ref bool __result)
    {
        Check(__instance == paxInfection && Silent == (paxLimb.Equipped == paxInfection),
            "The stock cure or failed infection changed its destruction request.");
        paxLimb._Equipped = null;
        __result = true;
        return false;
    }

    private static bool PaxTerrainFixture(ref string __result)
    {
        __result = paxTerrain;
        return false;
    }

    private static bool PaxLandmarkFixture(ref JournalMapNote __result)
    {
        __result = new JournalMapNote { Text = paxTerrain == "盐沼" ? "{{C|故地}}〔本轮〕" : "{{C|Old Place}}" };
        return false;
    }

    private static bool PaxDomainFixture(int Range, Random Random, ref string __result)
    {
        Check(Range == 5 && Random == null, "The original Pax gospel changed its mythic-domain request.");
        paxDomainReads++;
        __result = "glass";
        return false;
    }

    private static bool CapturePaxJournal(string text, string muralText, string gospelText, string aggregateWith, string category,
        MuralCategory muralCategory, MuralWeight muralWeight, string secretId, long time, bool revealed)
    {
        Check(aggregateWith == null && category == "general" && muralCategory == MuralCategory.BodyExperienceNeutral
            && muralWeight == MuralWeight.Medium && secretId == null && time == -1L && revealed,
            "Pax limb text changed the original journal parameters.");
        paxJournal.Add((text, muralText, gospelText, lastPopup));
        return false;
    }

    private static void VerifyPaxLimbOutcomes(bool chinese, XRLGame game, SpreadPax system)
    {
        var fixture = new Harmony("qud.zh.probe.pax-limb");
        var priorPlayer = game.Player;
        string priorPlayerName = game.PlayerName;
        var priorGender = Gender.Genders;
        var priorPronouns = PronounSet.DefaultPlayer;
        long priorTime = game.TimeTicks;
        void Prefix(MethodBase method, string handler) =>
            fixture.Patch(method, prefix: new HarmonyMethod(EndingFixture(handler)));
        try
        {
            Prefix(AccessTools.DeclaredMethod(typeof(GameObjectFactory), nameof(GameObjectFactory.CreateObject), new[] { typeof(string) }),
                nameof(MakePaxInfection));
            Prefix(AccessTools.DeclaredMethod(typeof(BodyPart), nameof(BodyPart.Equip)), nameof(EquipPaxInfection));
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Destroy)), nameof(DestroyPaxInfection));
            Prefix(AccessTools.DeclaredMethod(typeof(Zone), nameof(Zone.GetTerrainDisplayName), Type.EmptyTypes), nameof(PaxTerrainFixture));
            Prefix(AccessTools.DeclaredMethod(typeof(JournalAPI), nameof(JournalAPI.GetLandmarkNearestPlayer)), nameof(PaxLandmarkFixture));
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.GetMythicDomain)), nameof(PaxDomainFixture));
            Prefix(AccessTools.DeclaredMethod(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment)), nameof(CapturePaxJournal));
            Gender.Genders = new StringMap<Gender> { ["neuter"] = new Gender("neuter") };
            PronounSet.DefaultPlayer = new PronounSet(_Subjective: "you", _Objective: "you", _PossessiveAdjective: "your", _Reflexive: "yourself");
            game.TimeTicks = Calendar.TurnsPerDay * 16L;
            var actor = CookbookObject("Pax limb fixture", "traveler");
            actor.GenderName = "neuter";
            game.Player = new GamePlayer { _Body = actor };
            game.PlayerName = chinese ? "旅人" : "Traveler";
            var zone = new Zone(4, 4) { ZoneID = "JoppaWorld.3.3.1.1.10" };
            actor.Physics = new Physics { ParentObject = actor, _CurrentCell = zone.GetCell(1, 1) };
            actor.Body = new Body { ParentObject = actor };
            paxLimb = new BodyPart(actor.Body) { Type = "Face", Name = "Face", IgnorePosition = true, Abstract = true };
            actor.Body._Body = paxLimb;
            string infectionName = chinese ? "{{G|克兰克菌斑}}〔本轮〕" : "{{G|Klanq infection}}";
            paxInfection = CookbookObject("PaxInfection", infectionName);
            paxInfection.AddPart(new Armor { ParentObject = paxInfection }, DoRegistration: false);
            paxTerrain = chinese ? "盐沼" : "the Salt Marsh";
            paxDomainReads = 0;
            lastPopup = null;
            paxJournal.Clear();

            paxAllowEquip = false;
            Check(!PaxInfectLimb.InfectLimb(actor, paxLimb, "Face") && paxLimb.Equipped == null
                && paxJournal.Count == 0 && lastPopup == null, "The failed infection acquired a new output.");
            paxAllowEquip = true;
            Check(PaxInfectLimb.InfectLimb(actor, paxLimb, "Face") && paxLimb.Equipped == paxInfection
                && paxInfection.GetPart<Armor>().AV == 1 && paxJournal.Count == 1, "The successful infection changed its original branch.");
            var infection = paxJournal.Single();
            string term = paxInfection.DisplayNameOnly;
            Check(lastPopup == (chinese ? "你的面部感染了{{G|克兰克菌斑}}。" + StatusMark : "You've contracted " + term + " on your Face.")
                && lastPopupLogged && infection.BeforePopup == null
                && (chinese ? infection.Text.StartsWith("你的面部感染了{{G|克兰克菌斑}}") && infection.Text.EndsWith(StatusMark)
                    && infection.Mural.Contains("=name=") && infection.Mural.Contains("面部")
                    && infection.Gospel.Contains("盐沼") && infection.Gospel.Contains("{{C|故地}}") && infection.Gospel.Contains("=name=")
                    : infection.Text == "You contracted " + term + " on your Face, endearing " + actor.itself + " to fungi across Qud."
                    && infection.Mural.Contains("on your Face.") && infection.Gospel.Contains("the Salt Marsh, =name= discovered {{C|Old Place}}")),
                "Pax infection lost a name, landmark, history placeholder or journal-before-popup order: " + infection + " / " + lastPopup);

            lastPopup = null;
            paxJournal.Clear();
            system.Finish();
            var cured = paxJournal.Single();
            Check(paxLimb.Equipped == null && paxDomainReads == 1
                && lastPopup == (chinese ? "你面部上受感染的硬皮松动脱落。" + StatusMark : "The infected crust of skin on your Face loosens and breaks away.")
                && cured.BeforePopup == lastPopup && lastPopupLogged
                && (chinese ? cured.Text.Contains("治好了面部上的帕克斯·克兰克感染") && cured.Mural.Contains("=name=")
                    && cured.Mural.Contains("月16日") && cured.Gospel.Contains("<spice.nativeTemplateReview.elements.glass.quality.!random>")
                    && cured.Gospel.Contains("=name=") && cured.Gospel.EndsWith(StatusMark)
                    : cured.Text == "To the dismay of fungi everywhere, you cured the Pax Klanq infection on your Face."
                    && cured.Mural.StartsWith("Bless the " + Calendar.GetDay() + " of " + Calendar.GetMonth())
                    && cured.Gospel.Contains("<spice.elements.glass.quality.!random>")),
                "Pax cure lost its target, original domain, date or popup-before-journal order: " + cured + " / " + lastPopup);
            var history = new History(0, new Random(93));
            var snapshot = history.GetNewEntity(0).GetCurrentSnapshot();
            snapshot.properties["name"] = game.PlayerName;
            for (int seed = 0; seed < 12; seed++)
            {
                string gospel = HistoricStringExpander.ExpandString(cured.Gospel, snapshot, history, Random: new Random(seed))
                    .StartReplace().ForceThirdPerson().ToString();
                Check(gospel.Contains(game.PlayerName) && !gospel.Contains("<spice") && !gospel.Contains("<undefined")
                    && (!chinese || gospel.Contains("面部") && !Regex.IsMatch(Markup.Strip(gospel), "[A-Za-z]")),
                    "The archived Pax gospel lost the native domain expansion or entity name: " + gospel);
            }
            lastPopup = null;
            system.Finish();
            Check(lastPopup == null && paxJournal.Count == 1 && paxDomainReads == 1, "The original cure repeated with no equipped infection.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            game.Player = priorPlayer;
            game.PlayerName = priorPlayerName;
            game.TimeTicks = priorTime;
            Gender.Genders = priorGender;
            PronounSet.DefaultPlayer = priorPronouns;
            paxJournal.Clear();
            paxInfection = null;
            paxLimb = null;
            lastPopup = null;
        }
        Console.WriteLine("Pax limb infection: original infection, failed equip, cure and repeated cure with eight bilingual outputs and stock journal ordering.");
    }

    private static void VerifyInvestigationClues(bool chinese, string catalog)
    {
        var rows = XElement.Load(catalog).Elements("string")
            .Where(node => ((string)node.Attribute("Context") ?? "").StartsWith("KithAndKinGameState", StringComparison.Ordinal))
            .ToDictionary(node => ((string)node.Attribute("Context"), (string)node.Attribute("ID")), node => (string)node.Attribute("Value"));
        var stock = typeof(KithAndKinGameState).GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic)
            .SelectMany(type => AccessTools.GetDeclaredMethods(type)).SelectMany(method => {
                var code = PatchProcessor.GetOriginalInstructions(method);
                return Enumerable.Range(1, Math.Max(0, code.Count - 1)).Where(i => code[i - 1].operand is string context
                    && context.StartsWith("KithAndKinGameState", StringComparison.Ordinal) && code[i].operand is string)
                    .Select(i => ((string)code[i - 1].operand, (string)code[i].operand));
            }).ToHashSet();
        Check(stock.Count == 72 && stock.SetEquals(rows.Keys), "The clue XML differs from the original investigation choices.");
        foreach (var key in stock)
            Check(Strings._S(key.Item1, key.Item2) == (chinese ? rows[key] : key.Item2), "A native clue resource was not bound: " + key.Item1);

        var former = XRLCore.Core;
        var formerNotes = JournalAPI.Observations;
        var formerIndex = JournalAPI.NotesByID;
        var random = (Stat.Rand, Stat.Rnd, Stat.Rnd4);
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        XRLCore.Core = core;
        try
        {
            var covered = new HashSet<string>();
            for (int seed = 0; seed < 64; ++seed)
            {
                (Stat.Rand, Stat.Rnd, Stat.Rnd4) = (new Random(seed), new Random(seed + 400), new Random(seed + 900));
                JournalAPI.Observations = new List<JournalObservation>();
                JournalAPI.NotesByID = new StringMap<IBaseJournalEntry>();
                var state = new KithAndKinGameState();
                state.Initialize();
                Check(JournalAPI.Observations.Count == 8 && state.clueItems.Count + state.lookClues.Count + state.rumors.Count == 8
                    && JournalAPI.Observations.All(note => note.Attributes.Contains("hindrenclue") && !note.Revealed && !note.Tradable),
                    "Investigation clue generation changed its original variants or constraints.");
                var texts = JournalAPI.Observations.SelectMany(note => new[] { note.Text, note.RevealText }).Where(text => !string.IsNullOrEmpty(text))
                    .Concat(state.rumors.Select(rumor => rumor.text)).Concat(state.lookClues.Select(clue => clue.text));
                foreach (string text in texts)
                {
                    Check((chinese ? rows.Values.Contains(text) : rows.Keys.Any(key => key.Item2 == text)), "An original clue generated outside its verified text resource: " + text);
                    covered.Add(text);
                }
                var look = state.lookClues.FirstOrDefault(clue => clue.target == "Eskhind");
                if (look != null && seed < 8)
                {
                    var eskhind = new GameObject();
                    GC.SuppressFinalize(eskhind);
                    eskhind.SetBlueprint(new GameObjectBlueprint { Name = "Eskhind" });
                    var info = new Description { _Short = "fixture body" };
                    eskhind.AddPart(info);
                    look.apply(eskhind);
                    Check(info._Short == "fixture body " + look.text && eskhind.HasPart<HindrenClueItem>(), "Applying a look clue changed the original description path.");
                }
            }
            Check(covered.Count >= 70, "The sampled investigation missed some authored clues.");
            VerifyInvestigationLookDescriptions(chinese);
            VerifyInvestigationCircumstanceChoices(chinese, core.Game, rows);
            VerifyNativeRumorDisplay(core.Game, rows, chinese);
        }
        finally
        {
            JournalAPI.NotesByID = formerIndex;
            JournalAPI.Observations = formerNotes;
            (Stat.Rand, Stat.Rnd, Stat.Rnd4) = random;
            XRLCore.Core = former;
        }
        Console.WriteLine("Bey Lah clues: 72 original XML keys, 64 seeded investigations, physical inspection and hidden journal identities.");
    }

    private static void VerifyInvestigationLookDescriptions(bool chinese)
    {
        if (AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.DescriptionDisplayPatch") == null)
            return;
        const string body = "Here lies a waydroid in unknowing slumber. Might a willing tinker give it life again?";
        string shownBody = Strings._S("QudNativeReview Description Short", body);
        Check(!chinese || shownBody != body, "The investigation look fixture lost its reviewed base description.");

        void CheckLook(string blueprint, string suffix, string translation, bool clue = true)
        {
            var actor = CookbookObject(blueprint, blueprint);
            var description = actor.AddPart(new Description { _Short = body + " " + suffix });
            if (clue)
                actor.AddPart(new HindrenClueItem());
            string raw = description._Short;
            string expected = chinese && translation != null ? shownBody + " " + translation : raw;
            string actual = description.GetShortDescription(AsIfKnown: true, NoConfusion: true);
            Check(actual == GameText.VariableReplace(expected, actor) && description._Short == raw,
                "An investigation look lost its clue, base description, or raw data: " + actual);
        }

        const string esk = "埃斯欣德在护着一条腿。";
        CheckLook("Eskhind", "Eskhind is favoring a leg.", esk);
        CheckLook("Eskhind", esk, esk);
        const string kese = "凯塞欣德的盔甲上有他没擦掉的血迹。";
        const string bloodstains = "Kesehind's armor has bloodstains that he failed to remove.";
        CheckLook("Kesehind", bloodstains + " ", kese);
        CheckLook("Kesehind", bloodstains, kese);
        CheckLook("Kesehind", "凯塞金德的盔甲上有他没擦掉的血迹。", kese);
        CheckLook("Kesehind", kese + StatusMark, kese);
        CheckLook("Kesehind", bloodstains, null, clue: false);
        CheckLook("Authored actor", bloodstains, null);
        Console.WriteLine("Bey Lah inspection suffixes: native known description, both suspects, alternate clues and unchanged stored text.");
    }

    private static void VerifyInvestigationCircumstanceChoices(bool chinese, XRLGame game,
        Dictionary<(string, string), string> rows)
    {
        var old = (game.ObjectGameState, ConversationUI.CurrentConversation, ConversationUI.LastChoice, JournalAPI.Observations);
        try
        {
            game.ObjectGameState = new Dictionary<string, object> { ["KithAndKinGameState"] = new KithAndKinGameState() };
            var conversation = ConversationUI.CurrentConversation = new Conversation { ID = "Neelahind" };
            var known = rows.Where(row => Regex.IsMatch(row.Key.Item1, @"^KithAndKinGameState (?:ItemClue|RumorClue) \d+$")).ToArray();
            Check(known.Length == 19, "The investigation circumstance fixtures differ from the original free clue types.");

            JournalObservation Record(string id, string text, bool seen = true, string kind = "free")
                => new JournalObservation { ID = id, Text = text, Revealed = seen, Attributes = new List<string> { "hindrenclue", kind } };
            var hidden = Record("unseen-circumstance", known[0].Key.Item2, seen: false);
            var motive = Record("motive-circumstance", known[1].Key.Item2, kind: "motive:esk");
            JournalAPI.Observations = new List<JournalObservation> { hidden, motive };
            var node = new Node { ID = "KithAndKinCircumstance" };
            var blueprint = new ConversationXMLBlueprint { Name = "Choice", ID = "fallback-circumstance", Text = "Original fallback" };
            blueprint["GotoID"] = "KithAndKinMotive";
            var part = new KithAndKinCircumstance { ParentElement = node, Blueprint = blueprint };
            part.Awake();
            Check((node.Elements?.Count ?? 0) == 0 && blueprint.Text == "Original fallback",
                "An unrevealed or motive-only clue opened a circumstance choice.");

            var expected = known.Select((row, index) =>
                (Note: Record("Clue_Fixture_" + index, row.Key.Item2), Raw: row.Key.Item2, Display: chinese ? row.Value : row.Key.Item2)).ToList();
            const string legacy = "贝拉赫的一名斥候在水藤田里听到了打斗，说明近期有暴力事件。";
            const string scout = "One of Bey Lah's scouts heard a fight in the watervine paddies, indicating recent violence.";
            expected.Add((Record("Clue_Fixture_Legacy", legacy), legacy, chinese ? known.Single(row => row.Key.Item2 == scout).Value : legacy));
            const string custom = "{{G|A player-authored clue.}}";
            expected.Add((Record("Clue_Fixture_Custom", custom), custom, custom));
            JournalAPI.Observations.AddRange(expected.Select(row => row.Note));
            part.Awake();
            Check(node.Elements.Select(choice => choice.ID).SequenceEqual(expected.Select(row => row.Note.ID)),
                "The original circumstance choices changed their order or journal IDs.");
            foreach (var row in expected)
                Check(node.GetElementByID(row.Note.ID)?.Text == row.Display && row.Note.Text == row.Raw && row.Note.Revealed,
                    "A circumstance changed the stored clue or lost the reviewed display: " + row.Note.ID);
            ConversationUI.LastChoice = (Choice)node.GetElementByID(expected[1].Note.ID);
            part.HandleEvent(new LeftElementEvent());
            Check(ReferenceEquals(conversation.State["Circumstance"], expected[1].Note),
                "The original circumstance choice selected a different journal observation.");
            VerifyInvestigationMotiveInfluence(chinese, conversation);
        }
        finally
        {
            (game.ObjectGameState, ConversationUI.CurrentConversation, ConversationUI.LastChoice, JournalAPI.Observations) = old;
        }
        Console.WriteLine("Bey Lah circumstances: 19 stock choices, saved and authored text, visibility, order and original journal selection.");
    }

    private static void VerifyInvestigationMotiveInfluence(bool chinese, Conversation conversation)
    {
        var part = new KithAndKinMotive { ParentElement = new Node { ID = "KithAndKinMotive" } };
        foreach (var (key, expectedKey, localized) in new[] {
            ("trade", "trade", "交易"), ("craft", "craft", "工艺"),
            ("illness", "illness", "疾病"), ("violence", "violence", "暴力"),
            ("authored influence", "authored influence", "authored influence"), (null, "trade", "交易"),
        })
        {
            var observation = new JournalObservation { ID = "fixture-influence", Text = "Original evidence" };
            if (key != null)
                observation.Attributes.Add("influence:" + key);
            conversation.State["Circumstance"] = observation;
            using var text = TextBuilder.Get("{{Y|=circumstance.influence=}} =other=");
            part.HandleEvent(new PrepareTextEvent { Text = text });
            Check(text.ToString() == "{{Y|" + (chinese ? localized : expectedKey) + "}} =other="
                && ReferenceEquals(conversation.State["Circumstance"], observation) && observation.Text == "Original evidence"
                && (key == null ? observation.Attributes.Count == 0 : observation.Attributes.SequenceEqual(new[] { "influence:" + key })),
                "The investigation motive lost the native influence, markup, or stored evidence: " + text);
        }
        Console.WriteLine("Bey Lah motive influence: four original words, native default, authored fallback and unchanged journal state.");
    }

    private static void VerifyNativeRumorDisplay(XRLGame game, Dictionary<(string, string), string> rows, bool chinese)
    {
        var old = (game.ObjectGameState, ConversationUI.CurrentConversation);
        try
        {
            var state = new KithAndKinGameState();
            game.ObjectGameState = new Dictionary<string, object> { ["KithAndKinGameState"] = state };
            var pool = rows.Where(row => row.Key.Item1.StartsWith("KithAndKinGameState RumorClueConvo ", StringComparison.Ordinal))
                .OrderBy(row => row.Key.Item1).Take(3).ToArray();
            int index = 0;
            foreach (var (conversation, category) in new[] {
                ("HindrenVillager", "*villager"), ("FaundrenVillager", "*faundren"), ("HindrenScout", "*scout"),
            })
            {
                var authored = pool[index++];
                foreach (var (text, shown) in new[] {
                    (authored.Key.Item2, chinese ? authored.Value : authored.Key.Item2),
                    (authored.Value, authored.Value),
                    ("{{C|An authored rumor.}}", "{{C|An authored rumor.}}"),
                })
                {
                    var rumor = new HindrenClueRumor { villagerCategory = category, text = text, secret = "fixture-undiscovered" };
                    var untouched = new HindrenClueRumor { villagerCategory = "*custom", text = "custom rumor" };
                    state.rumors.Clear();
                    state.rumors.AddRange(new[] { rumor, untouched });
                    ConversationUI.CurrentConversation = new Conversation { ID = conversation };
                    var node = new Node { ID = "AskRumor" };
                    var line = new ConversationXMLBlueprint { Name = "Text", ID = "Rumor", Text = "Original fallback" };
                    var part = new XRL.World.Conversations.Parts.KithAndKinRumor { ParentElement = node, Blueprint = line };
                    part.Awake();
                    Check(ReferenceEquals(part.Rumor, rumor) && rumor.text == text && rumor.secret == "fixture-undiscovered"
                        && state.rumors.SequenceEqual(new[] { untouched }) && line.Text == shown
                        && node.GetElementByID("Rumor")?.Text == shown, "An investigation rumor changed its native choice, identity or delivered text.");
                }
            }
        }
        finally
        {
            (game.ObjectGameState, ConversationUI.CurrentConversation) = old;
        }
        Console.WriteLine("Bey Lah rumor archive: original three speaker routes, raw rumor identity, saved and authored display.");
    }

    private static void VerifyQuestNarrativeOutputs(bool chinese, string catalog, string gameData, string workshop, ModInfo mod)
    {
        const string prefix = "QudNativeReview Quest ";
        var entries = XElement.Load(catalog).Elements("string")
            .Where(node => ((string)node.Attribute("Context") ?? "").StartsWith(prefix, StringComparison.Ordinal))
            .ToDictionary(node => ((string)node.Attribute("Context"), (string)node.Attribute("ID")), node => (string)node.Attribute("Value"));
        if (entries.Count == 0)
            return;
        var bind = AccessTools.DeclaredMethod(typeof(HallelujahJeff.QudZhWorkshopProbe.QuestNarrativePatch), "Narrative");
        var finish = AccessTools.DeclaredMethod(typeof(XRLGame), nameof(XRLGame.FinishQuest), new[] { typeof(Quest) });
        var instructions = PatchProcessor.GetCurrentInstructions(finish);
        Check(instructions.Count(op => op.Calls(bind)) == 6
            && instructions.Count(op => op.Calls(AccessTools.Method(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment)))) == 2,
            "Quest completion did not retain both original journal writes and six narrative arguments.");

        var formerCore = XRLCore.Core;
        var formerGender = Gender.Genders;
        var formerPlayerPronouns = PronounSet.DefaultPlayer;
        var formerNotes = JournalAPI.Accomplishments;
        var formerRandom = (Stat.Rnd, Stat.Rand, Stat.Rnd4);
        var core = Blank<XRLCore>();
        var game = core.Game = Blank<XRLGame>();
        game.sultanHistory = new History(0L);
        game.StringGameState = new Dictionary<string, string>();
        game.IntGameState = new Dictionary<string, int>();
        game.RegisteredEvents = EventRegistry.Get();
        game.PlayerName = "岚";
        var body = new GameObject { Render = new Render { DisplayName = "岚" }, GenderName = "male", PronounSetName = "" };
        GC.SuppressFinalize(body);
        body.SetBlueprint(new GameObjectBlueprint { Name = "quest narrator fixture" });
        game.Player = new GamePlayer { _Body = body };
        Gender.Genders = new StringMap<Gender> { ["male"] = new Gender("male", _Subjective: "he", _Objective: "him", _PossessiveAdjective: "his") };
        PronounSet.DefaultPlayer = new PronounSet(_Subjective: "you", _Objective: "you", _PossessiveAdjective: "your");
        XRLCore.Core = core;
        JournalAPI.Accomplishments = new List<JournalAccomplishment>();

        string Select(Quest quest, string field, string raw) => (string)bind.Invoke(null, new object[] { raw, quest, field });
        (JournalAccomplishment Note, int World, int Choice, int History) Write(string accomplishment, string mural, string gospel,
            MuralWeight weight)
        {
            JournalAPI.Accomplishments.Clear();
            Stat.Rnd = new Random(11);
            Stat.Rand = new Random(13);
            Stat.Rnd4 = new Random(17);
            JournalAPI.AddAccomplishment(accomplishment, mural, gospel, muralWeight: weight, revealed: false);
            return (JournalAPI.Accomplishments.Single(), Stat.Rnd.Next(), Stat.Rand.Next(), Stat.Rnd4.Next());
        }

        try
        {
            var fields = new[] { "Accomplishment", "Hagiograph", "Gospel" };
            int checkedFields = 0;
            foreach (string file in new[] { Path.Combine(gameData, "Quests.xml"), Path.Combine(workshop, "Quests.xml") })
            foreach (var row in XElement.Load(file).Elements("quest"))
            {
                string id = (string)row.Attribute("ID") ?? (string)row.Attribute("Name");
                string[] raw = fields.Select(field => (string)row.Attribute(field)).ToArray();
                if (raw.All(string.IsNullOrEmpty))
                    continue;
                var quest = new Quest { ID = id, Accomplishment = raw[0], Hagiograph = raw[1], Gospel = raw[2] };
                string[] selected = fields.Select((field, index) => Select(quest, field, raw[index])).ToArray();
                for (int i = 0; i < fields.Length; ++i)
                {
                    if (string.IsNullOrEmpty(raw[i]))
                    {
                        Check(selected[i] == raw[i], "Quest narrative added an absent field: " + id + " / " + fields[i]);
                        continue;
                    }
                    Check(entries.TryGetValue((prefix + fields[i] + " " + id, raw[i]), out string reviewed)
                        && selected[i] == (chinese ? reviewed : raw[i]), "The original quest XML field did not match its output: " + id + " / " + fields[i]);
                    checkedFields++;
                }
                if (string.IsNullOrEmpty(raw[0]) || (!chinese && file != Path.Combine(gameData, "Quests.xml")))
                    continue;
                string Mural(string template) => template.StartReplace().SetArgument("them", "him", Silent: true)
                    .SetArgument("their", "his", Silent: true).ToString();
                expectStockQuestGospelDiagnostic = id == "Petals on the Wind";
                var weight = string.IsNullOrEmpty(raw[1]) ? MuralWeight.Nil : MuralWeight.High;
                var baseline = Write(raw[0], Mural(raw[1] ?? raw[0]), raw[2], weight);
                var display = Write(selected[0], Mural(selected[1] ?? selected[0]), selected[2], weight);
                expectStockQuestGospelDiagnostic = false;
                Check((baseline.World, baseline.Choice, baseline.History) == (display.World, display.Choice, display.History)
                    && display.Note.MuralWeight == weight && !display.Note.Revealed
                    && (quest.Accomplishment, quest.Hagiograph, quest.Gospel) == (raw[0], raw[1], raw[2]),
                    "Quest narrative changed the original draw, metadata or stored quest: " + id);
                if (chinese)
                {
                    string[] text = { display.Note.Text, display.Note.MuralText, display.Note.GospelText };
                    Check(string.IsNullOrEmpty(raw[2]) == string.IsNullOrEmpty(display.Note.GospelText)
                        && display.Note.Text.EndsWith(StatusMark, StringComparison.Ordinal)
                        && (display.Note.MuralText == null || NativeParameterReplacers.StripRoundMarks(display.Note.MuralText) == display.Note.MuralText)
                        && (display.Note.GospelText == null || NativeParameterReplacers.StripRoundMarks(display.Note.GospelText) == display.Note.GospelText)
                        && text.Where(value => !string.IsNullOrEmpty(value)).All(value => HasChinese(value)
                        && !value.Contains("=spice:") && !value.Contains("<undefined")
                        && !Regex.IsMatch(value, @"\b(his|hers|him|her|its|either|it)\b", RegexOptions.IgnoreCase)),
                        "A Chinese quest record has unresolved text: " + id + " / " + string.Join(" / ", text));
                }
                else
                    Check((baseline.Note.Text, baseline.Note.MuralText, baseline.Note.GospelText)
                        == (display.Note.Text, display.Note.MuralText, display.Note.GospelText), "English quest narrative changed: " + id);
                if (chinese && selected[2]?.Contains("reviewZhQuestElement") == true)
                {
                    var playerHistory = game.sultanHistory.GetEntity("Player").events[0].addedListProperties;
                    playerHistory["@elements"] = new List<string> { "glass" };
                    var originalHistory = Write(raw[0], Mural(raw[1]), raw[2], weight);
                    var reviewedHistory = Write(selected[0], Mural(selected[1]), selected[2], weight);
                    playerHistory.Remove("@elements");
                    Check(originalHistory.History == reviewedHistory.History
                        && NativeParameterReplacers.StripRoundMarks(reviewedHistory.Note.GospelText) == reviewedHistory.Note.GospelText
                        && !reviewedHistory.Note.GospelText.Contains("<undefined") && !reviewedHistory.Note.GospelText.Contains("reviewZhQuestElement"),
                        "The stock history element draw was not preserved: " + id);
                }
            }
            Check(checkedFields == entries.Count, "Quest narrative coverage differs from the two XML inputs: " + checkedFields);
            var opening = AccessTools.DeclaredMethod(typeof(OpeningStory), nameof(OpeningStory.AddAccomplishment));
            var bindOpening = AccessTools.DeclaredMethod(typeof(HallelujahJeff.QudZhWorkshopProbe.OpeningStoryGospelPatch), "Bind");
            Check(PatchProcessor.GetCurrentInstructions(opening).Count(op => op.Calls(bindOpening)) == 2,
                "Missing opening gospel bindings for the original color and mythic noun.");
            JournalAPI.Accomplishments.Clear();
            Stat.Rnd = new Random(21);
            Stat.Rand = new Random(23);
            Stat.Rnd4 = new Random(25);
            OpeningStory.AddAccomplishment(chinese ? "乔帕" : "Joppa");
            var first = JournalAPI.Accomplishments.Single();
            Check(first.MuralCategory == MuralCategory.IsBorn && first.MuralWeight == MuralWeight.Medium && first.Revealed,
                "Opening gospel changed the original journal entry metadata.");
            string gospel = first.GospelText;
            Check(chinese
                ? gospel.Contains("乔帕") && gospel.Contains("岚") && gospel.Contains("中的")
                    && !Regex.IsMatch(gospel, @"\b[A-Za-z]{2,}\b|=|<undefined")
                : gospel.Contains("Joppa") && gospel.Contains("sky") && gospel.Contains("bathed in"),
                "Wrong opening gospel after the original draws: " + gospel);
            var unknown = new Quest { ID = "Kith and Kin", Gospel = "custom journal text" };
            Check(Select(unknown, "Gospel", unknown.Gospel) == unknown.Gospel, "A custom quest narrative was overwritten.");
            var capitalize = AccessTools.DeclaredMethod(typeof(JournalAPI), "FinalizeEntryText");
            string finalized = (string)capitalize.Invoke(null, new object[] { chinese ? "q型机密见闻" : "a rumor" });
            Check(finalized == (chinese ? "q型机密见闻" : "A rumor"), "The rumor finalization changed its language-specific casing.");
            WithProbeStringLayer(chinese,
                () => new[] { Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml") },
                () => VerifyReadingAndEatingRecords(chinese, body), mod, standaloneOnly: true);
        }
        finally
        {
            expectStockQuestGospelDiagnostic = false;
            JournalAPI.Accomplishments = formerNotes;
            Gender.Genders = formerGender;
            PronounSet.DefaultPlayer = formerPlayerPronouns;
            (Stat.Rnd, Stat.Rand, Stat.Rnd4) = formerRandom;
            XRLCore.Core = formerCore;
        }
        Console.WriteLine("Quest narrative: 114 stock and language-pack fields, three journal outputs, original random draws and rumor finalization.");
    }

    private static readonly List<string> recordProbeOrder = new();
    private static JournalMapNote recordProbeLandmark;

    private static bool RecordProbeBookView(string BookID)
    {
        Check(BookID == "QudZhReadingFixture", "The first reading targeted a different original book ID.");
        recordProbeOrder.Add("view");
        return false;
    }

    private static bool RecordProbeAfterRead(GameObject Actor, GameObject Object, object Source, IEvent ParentEvent)
    {
        Check(Actor == The.Player && Source is Book book && book.ParentObject == Object && ParentEvent is InventoryActionEvent,
            "Reading changed the original AfterReadBook event parameters.");
        recordProbeOrder.Add("event");
        return false;
    }

    private static bool RecordProbeLandmark(ref JournalMapNote __result)
    {
        __result = recordProbeLandmark;
        recordProbeOrder.Add("landmark");
        return false;
    }

    private static void VerifyReadingAndEatingRecords(bool chinese, GameObject player)
    {
        var fixture = new Harmony("qudzh.verify.reading-and-eating");
        void Prefix(Type type, string method, string probe) => fixture.Patch(AccessTools.DeclaredMethod(type, method),
            prefix: new HarmonyMethod(typeof(QuestPreviewProbe), probe));
        string Plain(string value) => ColorUtility.StripFormatting(value);
        string Marked(string value) => value + StatusMark;
        var priorPhysics = player.Physics;
        var priorStats = player.Statistics;
        var zone = new Zone(10, 10) { ZoneID = "JoppaWorld.2.3.1.1.11" };
        var bookObject = CookbookObject("QudZhReadingFixture", chinese ? "{{Y|地层志}}" : "{{Y|Strata}}");
        var bookPart = new Book { ID = "QudZhReadingFixture", ParentObject = bookObject };
        var food = CookbookObject("QudZhEatingFixture", chinese ? "{{Y|甜块}}" : "{{Y|sweet bar}}");
        food.GenderName = "male";
        food.PronounSetName = "";
        try
        {
            Prefix(typeof(BookUI), nameof(BookUI.ShowBookByID), nameof(RecordProbeBookView));
            Prefix(typeof(AfterReadBookEvent), nameof(AfterReadBookEvent.Send), nameof(RecordProbeAfterRead));
            Prefix(typeof(JournalAPI), nameof(JournalAPI.GetLandmarkNearestPlayer), nameof(RecordProbeLandmark));
            var before = JournalAPI.Accomplishments.Count;
            recordProbeOrder.Clear();
            recordProbeLandmark = new JournalMapNote { Text = chinese ? "{{C|故地}}" : "{{C|Old Place}}" };
            var read = new InventoryActionEvent { Actor = player, Command = "Read" };
            bookPart.HandleEvent(read);
            var book = JournalAPI.Accomplishments.Last();
            string month = Calendar.GetMonth();
            int year = Calendar.GetYear();
            string name = The.Game.PlayerName;
            string originalTitle = Plain(bookObject.GetReferenceDisplayName());
            Check(JournalAPI.Accomplishments.Count == before + 1 && bookPart.GetHasBeenRead() && book.Revealed
                && book.MuralCategory == MuralCategory.CreatesSomething && book.MuralWeight == MuralWeight.VeryLow
                && book.Category == "general" && recordProbeOrder.SequenceEqual(new[] { "view", "event", "landmark" }),
                "The book changed its opening, after-read order or journal metadata.");
            Check(Plain(book.Text) == (chinese ? Marked("你读了《地层志》。") : "You read " + originalTitle + ".")
                && Plain(book.MuralText) == (chinese ? $"{year}年{month}月，{name}写下了影响深远的《地层志》。"
                    : $"In the month of {month} of {year}, {name} penned the influential book, {originalTitle}.")
                && Plain(book.GospelText) == (chinese ? $"{name}在故地附近一座偏僻的图书馆遇到一群盲人抄写员，并与他们合著了备受喜爱的典籍《地层志》。"
                    : $"At a remote library near Old Place, {name} met with a group of blind scribes and together they penned the beloved codex {originalTitle}."),
                "The book's journal record, mural or gospel lost a title, date or location: "
                    + string.Join(" / ", book.Text, book.MuralText, book.GospelText));
            recordProbeOrder.Clear();
            bookPart.HandleEvent(read);
            Check(JournalAPI.Accomplishments.Count == before + 1 && recordProbeOrder.SequenceEqual(new[] { "view", "event" }),
                "Rereading wrote another journal record or lost the original read event.");

            player.Physics = new Physics { ParentObject = player, _CurrentCell = zone.GetCell(4, 4) };
            var stat = new Statistic(new StatisticBlueprint { Name = "Strength", Minimum = 1 }) { Owner = player, _Value = 12 };
            player.Statistics = new Dictionary<string, Statistic> { ["Strength"] = stat };
            var mealPart = new StatOnEat { ParentObject = food, Stats = "Strength:2;AbsentStat:1", LogInChronology = true };
            var mealEvent = Event.New("OnEat", "Eater", player);
            recordProbeOrder.Clear();
            mealPart.FireEvent(mealEvent);
            var meal = JournalAPI.Accomplishments.Last();
            string terrain = zone.GetTerrainDisplayName();
            string originalFood = Plain(food.an());
            Check(JournalAPI.Accomplishments.Count == before + 2 && stat.BaseValue == 14 && meal.Category == "general" && meal.Revealed
                && meal.MuralCategory == MuralCategory.BodyExperienceNeutral && meal.MuralWeight == MuralWeight.Medium
                && recordProbeOrder.SequenceEqual(new[] { "landmark" }), "The eating record changed the original stats, order or journal metadata.");
            Check(Plain(meal.Text) == (chinese ? Marked("你吃了甜块。") : "You ate " + originalFood + ".")
                && Plain(meal.MuralText) == (chinese ? name + "吃了甜块。从中可以推断出什么？"
                    : $"{name} ate {originalFood}. What can we infer from this?")
                && Plain(meal.GospelText) == (chinese ? $"穿过{terrain}时，{name}在故地附近的酒馆歇脚。{name}在那里吃了甜块。离开酒馆时，{name}已用全新的眼光看待世界。"
                    : $"While traveling through {terrain}, {name} stopped at a tavern near Old Place. There {name} ate {originalFood} and left the tavern with {player.its} perspective dramatically altered."),
                "The meal's journal record, mural or gospel lost a name, location or possessive: "
                    + string.Join(" / ", meal.Text, meal.MuralText, meal.GospelText));
            Check(book.Text.Contains("{{Y|") && book.GospelText.Contains("{{C|") && meal.GospelText.Contains("{{C|"),
                "The reading or eating record lost the original title or landmark color.");
            mealPart.LogInChronology = false;
            recordProbeOrder.Clear();
            mealPart.FireEvent(mealEvent);
            Check(stat.BaseValue == 16 && JournalAPI.Accomplishments.Count == before + 2 && recordProbeOrder.Count == 0,
                "Chronology suppression affected the meal's stat change or wrote a record.");
        }
        finally
        {
            player.Physics = priorPhysics;
            player.Statistics = priorStats;
            fixture.UnpatchAll(fixture.Id);
            recordProbeOrder.Clear();
            recordProbeLandmark = null;
        }
        Console.WriteLine("Reading and eating records: stock first read, stat gain, journal and mural and gospel, order, color and guards.");
    }

    private static void VerifyEpitaphs(bool chinese)
    {
        const string family = "Epitaph Fixture";
        const string displayedFamily = "霜枝";
        const string deathMark = "{{R|†}}";
        var previousCore = XRLCore.Core;
        var previousRandom = (Stat.Rnd, Stat.Rand, Stat.Rnd4);
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.IntGameState = new Dictionary<string, int>();
        core.Game.StringGameState = new Dictionary<string, string>
        {
            ["QudL10n.RightPanel.PresentedPlace." + family] = displayedFamily + StatusMark,
            ["MarkOfDeath"] = deathMark,
        };
        XRLCore.Core = core;

        string CheckFrame(string text, string label)
        {
            string plain = ColorUtility.StripFormatting(text);
            Check(plain.Contains('\n') && Regex.Matches(plain, StatusMark).Count == (chinese ? 1 : 0)
                && !plain.Contains("=spice:") && !plain.Contains("<undefined")
                && (!chinese || !Regex.IsMatch(plain, @"\b(it|his|either)\b", RegexOptions.IgnoreCase)), label + ": " + text);
            return plain;
        }

        try
        {
            Stat.Rnd = new Random(11);
            Stat.Rand = new Random(13);
            Stat.Rnd4 = new Random(17);
            var rebekah = new RachelsTombstone();
            var look = new GetShortDescriptionEvent();
            rebekah.HandleEvent(look);
            string text = CheckFrame(look.Base.ToString(), "Rebekah's tombstone");
            Check(text.Contains(chinese ? "丽贝卡" : "Rebekah") && text.Contains(chinese ? "死于腐舌症。" : "Succumbed to glotrot.")
                && text.Contains('†') && rebekah.NeedsGeneration, "The tombstone changed the original mark or generation: " + text);

            var recoming = new RecomingPlaque { Prefix = "prefix fixture", Postfix = "postfix fixture" };
            look = new GetShortDescriptionEvent();
            look.Base.Append("replaced fixture");
            recoming.HandleEvent(look);
            string quote = chinese ? "「解下你的殓布，去吧。」" : "Unwrap thyself of thy grave clothes, and go.";
            text = CheckFrame(look.Base.ToString(), "Recoming plaque");
            Check(string.Concat(text.Where(c => !char.IsWhiteSpace(c) && c != '│')).Contains(quote.Replace(" ", ""))
                && recoming.Inscription == look.Base.ToString() && !recoming.NeedsGeneration
                && look.Prefix.ToString() == recoming.Prefix && look.Postfix.ToString() == recoming.Postfix,
                "The plaque did not preserve the native look fields: " + text);

            foreach (var (lower, upper, kind) in new[] { (750, 800, "naturalDeath"), (800, 851, "genericDeath") })
            {
                int seed = Enumerable.Range(0, 256).First(n => new Random(n).Next(0, 851) is int roll && roll >= lower && roll < upper);
                Stat.Rnd = new Random(seed);
                var tombstone = new Tombstone { name = family };
                look = new GetShortDescriptionEvent();
                tombstone.HandleEvent(look);
                text = CheckFrame(look.Prefix.ToString(), kind);
                Check(text.Contains(chinese ? displayedFamily : family) && tombstone.name == family && !tombstone.NeedsGeneration
                    && (chinese ? tombstone.Inscription.Any(c => c >= '\u3400' && c <= '\u9fff')
                        : Regex.IsMatch(tombstone.Inscription, "[A-Za-z]")), "The native tombstone lost its name or random cause: " + text);
            }

            foreach (var (caste, color) in new[] { ("tutor", "&C^c"), ("royal", "&M^m"), ("warrior", "&R^r"), ("priest", "&W^w") })
            {
                var crypt = new EaterCryptPlaque { Caste = caste, FamilyName = family };
                look = new GetShortDescriptionEvent();
                crypt.HandleEvent(look);
                string plaque = look.Base.ToString();
                if (chinese)
                {
                    text = CheckFrame(plaque, "Crypt plaque " + caste);
                    Check(plaque.Contains(color) && text.Contains(displayedFamily) && !text.Contains(family),
                        "The crypt plaque lost its caste color or rendered family: " + plaque);
                }
                else
                    Check(!plaque.Contains(displayedFamily) && !plaque.Contains(StatusMark), "The English crypt received Chinese: " + plaque);
                Check(crypt.FamilyName == family && crypt.Caste == caste && !crypt.NeedsGeneration && plaque == crypt.Inscription,
                    "The crypt changed its stored fields or original generation flag: " + caste);
                var empty = new EaterCryptPlaque { Caste = caste, IsEmpty = true };
                string emptyText = empty.GeneratePlaque();
                Check(empty.EmptyText == (chinese ? "〈匾上没有铭文。〉" + StatusMark : "<The plaque has no inscription.>")
                    && (!chinese || emptyText.Contains(color)) && empty.NeedsGeneration && empty.Inscription == "",
                    "The empty crypt plaque changed its generation state: " + emptyText);
            }

            foreach (int seed in new[] { 17, 257, 727 })
            {
                core.Game.IntGameState["WorldSeed"] = seed;
                Stat.Rnd4 = new Random(seed);
                var owner = new GameObject();
                GC.SuppressFinalize(owner);
                var temple = new TempleDedicationPlaque { ParentObject = owner };
                string inscription = temple.GenerateInscription();
                int next = Stat.Rnd4.Next();
                const string original = "This temple was built in 638,01qy by the Exhaustiers' Guild, who detached from their egregore "
                    + "=spice:egregorePrefix.!random|title= =spice:nouns.!random|title= in the =spice:nouns.!random|title= Era";
                Stat.Rnd4 = new Random(seed);
                var builder = original.StartReplace();
                builder.GetSpiceContext().Random = Stat.GetSeededRandomGenerator("TempleDedicationPlaque");
                string source = builder.ToString();
                Check(Stat.Rnd4.Next() == next && (chinese || inscription == source) && inscription.Contains("638,01qy")
                    && inscription.Contains(chinese ? "排气匠人行会" : "Exhaustiers' Guild")
                    && inscription.Contains(StatusMark) == chinese && !inscription.Contains("=spice:") && !inscription.Contains("<undefined"),
                    "The seeded temple dedication did not render: " + inscription);
                Stat.Rnd4 = new Random(seed);
                look = new GetShortDescriptionEvent();
                temple.HandleEvent(look);
                text = CheckFrame(look.Base.ToString(), "Temple dedication plaque");
                Check(look.Base.ToString().Contains(temple.CornerColor) && text.Contains("638,01qy"), "The temple plaque lost its frame or date: " + text);
            }
        }
        finally
        {
            (Stat.Rnd, Stat.Rand, Stat.Rnd4) = previousRandom;
            XRLCore.Core = previousCore;
        }
        Console.WriteLine("Epitaphs: original inspection paths, death mark, crypt castes and seeded dedication passed.");
    }

    private static void VerifyBundledVillageTerms(bool chinese, string catalog, JToken spice)
    {
        const string scope = "VillageHistory PopulationInflux Immigrant villageActivity (leader)";
        if (!XElement.Load(catalog).Elements("string").Any(row => (string)row.Attribute("Context") == scope))
            return;
        const string leader = "The villagers of =spice.entity:name= asked =immigrant.basename|strip= to =immigrant.makeThirdPerson#villageTask=";
        var person = new GameObject { Render = new Render { DisplayName = chinese ? "石桥客" : "Wayfarer" }, GenderName = "neuter" };
        var blueprint = new GameObjectBlueprint { Name = "Fixture traveler", Tags = new Dictionary<string, string>() };
        person.SetBlueprint(blueprint);
        GC.SuppressFinalize(person);
        var history = new History(0, new Random(71));
        var snapshot = history.GetNewEntity(0).GetCurrentSnapshot();
        snapshot.properties["name"] = chinese ? "青苇村" : "Green Reed";
        var oldGender = Gender.Genders;
        try
        {
            Gender.Genders = new StringMap<Gender> { ["neuter"] = new Gender("neuter", _Subjective: "it", _Objective: "it",
                _PossessiveAdjective: "its", _SubstantivePossessive: "its") };
            foreach (var (task, zh) in new[] {
                ("employ my magisterial skills and lead the village", "施展理政本领，带领村庄"),
                ("employ my martial skills and protect the village", "施展武艺，保护村庄"),
            })
            {
                string displayed = Strings._T(scope, leader).SetArgument("immigrant", person).SetArgument("villageTask", task)
                    .AddSpiceEntity(snapshot).ToString();
                Check(chinese ? displayed == "青苇村的村民请石桥客" + zh : displayed.StartsWith("The villagers of Green Reed asked Wayfarer to employ"),
                    "A village leader's native activity lost its role: " + displayed);
            }
        }
        finally
        {
            Gender.Genders = oldGender;
        }
        if (chinese)
        {
            var words = (JObject)spice["nativeTemplateReview"]["codaTentInspiration"];
            string Motif(string word) => "=inspiration|reviewZhCanvasInspiration=".StartReplace().SetArgument("inspiration", word).ToString();
            Check(Motif("star") == (string)words["star"] && Motif("stars") == (string)(words["stars"] ?? words["star"])
                && Motif("custom fixture") == "custom fixture", "The archived canvas alias lost a known singular, plural, or custom motif.");
        }
    }

    private static void VerifyRelicNames(bool chinese, string catalog)
    {
        const string scope = "HallelujahJeff.QudZh.RelicNames";
        var keys = XElement.Load(catalog).Elements("string").Where(row => (string)row.Attribute("Context") == scope)
            .Select(row => (string)row.Attribute("ID")).ToArray();
        if (keys.Length == 0)
            return;
        Check(keys.Length == 6, "Expected six original relic name frames.");
        var patch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.RelicNameDisplayPatch");
        var render = AccessTools.Method(patch, "Render");
        var display = AccessTools.Method(patch, "Display");
        foreach (var (method, names) in new[] {
            (AccessTools.Method(typeof(Faction), nameof(Faction.GenerateHeirloom), new[] { typeof(string) }), 2),
            (AccessTools.Method(typeof(RandomAltarBaetyl), nameof(RandomAltarBaetyl.GenerateItem), new[] { typeof(string), typeof(int), typeof(int) }), 2),
            (AccessTools.Method(typeof(RelicGenerator), nameof(RelicGenerator.GenerateRelicName)), 1),
            (AccessTools.Method(typeof(RelicGenerator), nameof(RelicGenerator.GenerateRelicNameByRegion)), 1),
        })
        {
            var instructions = PatchProcessor.GetCurrentInstructions(method);
            Check(instructions.Count(op => op.Calls(render)) == names && instructions.Count(op => op.Calls(display)) == 1,
                "Original relic name routes were not bound: " + method);
        }

        var oldStat = (Stat.Rand, Stat.Rnd, Stat.Rnd2, Stat.Rnd4, Stat.Rnd5, Genkit.Calc.R);
        var elements = ((JObject)HistoricSpice.root["elements"]).Properties().Select(property => property.Name).ToArray();
        var types = ((JObject)HistoricSpice.root["itemTypes"]).Properties().Select(property => property.Name).ToArray();
        try
        {
            VerifyRelicElementBestowal(chinese);
            foreach (string key in keys)
            for (int seed = 0; seed < 64; seed++)
            {
                int divider = key.IndexOf('\n');
                string raw = key[(divider + 1)..];
                string land = chinese ? "东塔" : "East Tower";
                string person = chinese ? "守塔人" : "the tower keeper";
                (string Raw, string Localized, int[] Random) Run(bool localized)
                {
                    Stat.ReseedFrom(seed * 137 + 11);
                    var history = new History(0, new Random(seed));
                    var entity = history.GetNewEntity(0).GetCurrentSnapshot();
                    entity.properties["newName"] = land;
                    var builder = raw.StartReplace().AddSpiceEntity(entity).AddSpiceVariable("$element", elements[seed % elements.Length])
                        .AddSpiceVariable("$itemType", types[seed % types.Length]).AddSpiceVariable("$type", types[seed % types.Length])
                        .SetArgument("namedRuin", land).SetArgument("ruins", new JournalMapNote { Text = land })
                        .SetArgument("creature", new GenderedNoun(person, new Gender("neuter"), Proper: true));
                    var args = new object[] { builder, key, null };
                    string output = localized ? (string)render.Invoke(null, args) : builder.ToString();
                    return (output, (string)args[2], new[] { history.r.Next(), Stat.Rand.Next(), Stat.Rnd.Next(), Genkit.Calc.R.Next() });
                }
                var original = Run(false);
                var projected = Run(true);
                Check(original.Raw == projected.Raw && projected.Random.SequenceEqual(original.Random),
                    "Relic localization changed a source name or original random stream: " + key + " / " + seed);
                if (chinese)
                {
                    Check(projected.Localized != null && projected.Localized.Any(ch => ch is >= '\u3400' and <= '\u9fff')
                        && !Regex.IsMatch(projected.Localized, @"\b(?:the|of|either|his|her|its)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
                        && !projected.Localized.Contains("<undefined") && !projected.Localized.Contains('\u001f'),
                        "A stock relic name did not replay its selected Chinese words: " + key + " / " + seed + " / " + projected.Raw + " / " + projected.Localized);
                    string formatted = (string)display.Invoke(null, new object[] { "{{R-Y-g sequence|" + projected.Raw + "}}", projected.Localized });
                    Check(formatted == "{{R-Y-g sequence|" + projected.Localized + "}}" + StatusMark,
                        "The relic name changed its selected color pattern or round marker: " + formatted);
                }
                else
                    Check(projected.Localized == null, "The English relic name acquired a Chinese form.");
            }

            string regional = keys.Single(key => key.StartsWith("RelicGenerator Name By Region\n", StringComparison.Ordinal));
            var table = (StringMap<string>)AccessTools.Method(typeof(StringsLoader), "ContextStrings").Invoke(null, new object[] { scope });
            if (chinese)
                Check(table.ContainsKey(regional), "The scoped regional relic template was not loaded.");
            table.TryGetValue(regional, out string saved);
            var originalColors = MarkupShaders.PickerColors;
            var originalPatterns = MarkupShaders.Patterns;
            // Ansify needs the palette that Unity normally initializes. Keep its real coloring algorithm.
            MarkupShaders.PickerColors = new List<SolidColor> {
                new SolidColor("red", 'r', LightTone: 'R'),
                new SolidColor("blue", 'b', LightTone: 'B'),
                new SolidColor("green", 'g', LightTone: 'G'),
            };
            MarkupShaders.Patterns = new List<IMarkupShader> { new MarkupShaders.SequencePattern() };
            try
            {
                for (int seed = 0; seed < 12; seed++)
                {
                    (string Name, string Article, int[] Random) Run(bool localized)
                    {
                        if (chinese)
                            table[regional] = localized ? saved : "";
                        Stat.ReseedFrom(seed * 73 + 43);
                        var history = new History(0, new Random(seed));
                        var region = history.GetNewEntity(0).GetCurrentSnapshot();
                        region.properties["newName"] = chinese ? "东塔" : "East Tower";
                        string name = RelicGenerator.GenerateRelicNameByRegion("LongBlade", region, "glass", out string article);
                        return (name, article, new[] { history.r.Next(), Stat.Rand.Next(), Stat.Rnd.Next(), Genkit.Calc.R.Next() });
                    }
                    var original = Run(false);
                    var current = Run(true);
                    string ColorPrefix(string name) => name.StartsWith("{{", StringComparison.Ordinal) ? name[..(name.IndexOf('|') + 1)] : "";
                    Check(original.Random.SequenceEqual(current.Random) && current.Article == "the" && current.Article == original.Article
                        && ColorPrefix(current.Name) == ColorPrefix(original.Name)
                        && (chinese ? current.Name.Contains("东塔之") && current.Name.EndsWith(StatusMark, StringComparison.Ordinal)
                            : current.Name == original.Name), "The original regional relic method changed its article or generated color: " + current.Name);
                }
            }
            finally
            {
                if (chinese)
                    table[regional] = saved;
                MarkupShaders.PickerColors = originalColors;
                MarkupShaders.Patterns = originalPatterns;
            }
        }
        finally
        {
            (Stat.Rand, Stat.Rnd, Stat.Rnd2, Stat.Rnd4, Stat.Rnd5, Genkit.Calc.R) = oldStat;
        }
        System.Console.WriteLine("Relic names: six original builders, 384 seeded samples and 12 real regional relics with original articles, colors and RNG.");
    }

    private static void VerifyRelicElementBestowal(bool chinese)
    {
        const string stock = "spice.elements";
        const string reviewed = "spice.nativeTemplateReview.elements";
        const string tail = "nounsPlural.!random";
        var caller = AccessTools.DeclaredMethod(typeof(RelicGenerator), nameof(RelicGenerator.GenerateRelic),
            new[] { typeof(string), typeof(int), typeof(HistoricEntitySnapshot), typeof(List<string>),
                typeof(Dictionary<string, List<string>>), typeof(string), typeof(string), typeof(string) });
        var expand = AccessTools.DeclaredMethod(typeof(RelicElementBestowalArchivePatch), nameof(RelicElementBestowalArchivePatch.Expand));
        Check(PatchProcessor.GetCurrentInstructions(caller).Count(op => op.Calls(expand)) == 1,
            "The original relic generator did not bind the one element description draw.");
        var reviewElements = HistoricSpice.root["nativeTemplateReview"]?["elements"] as JObject;
        var reviewGlass = reviewElements?["glass"] as JObject;
        Check(!chinese || reviewGlass?["nounsPlural"] is JArray { Count: > 0 }, "The reviewed glass element vocabulary is missing.");
        var pool = reviewGlass?["nounsPlural"];
        string[] query = { stock, "glass", tail };
        try
        {
            for (int seed = 0; seed < 8; seed++)
            {
                int value = 73 + seed * 11;
                Stat.ReseedFrom(value);
                string expected = HistoricStringExpander.Expand(chinese ? reviewed : stock, "glass", tail);
                int next = Stat.Rand.Next();
                Stat.ReseedFrom(value);
                string actual = RelicElementBestowalArchivePatch.Expand(query);
                Check(actual == expected && query[0] == stock && Stat.Rand.Next() == next,
                    "The relic element display changed its source argument or draw order.");
            }
            if (reviewGlass != null)
                reviewGlass.Remove("nounsPlural");
            Stat.ReseedFrom(73);
            string fallback = HistoricStringExpander.Expand(query);
            Stat.ReseedFrom(73);
            Check(RelicElementBestowalArchivePatch.Expand(query) == fallback, "Missing Chinese relic vocabulary changed the native fallback.");
        }
        finally
        {
            if (pool != null)
                reviewGlass["nounsPlural"] = pool;
        }
        Console.WriteLine("Relic bestowal archive: original producer, reviewed plural noun draw and missing pool fallback.");
    }

    private static string legacyNamingZone;
    private static bool expectStockLegacyNamingWarning;
    private static int stockLegacyNamingWarnings;
    private static int namingMenuChoice;
    private static string namingMenuIntro;
    private static string[] namingMenuOptions;
    private static string namingColorIntro;
    private static string namingColorPreview;
    private static string namingManualPrompt;
    private static string namingSelectedColor;
    private static GameObject namingCommittedItem;

    private sealed class NamingStored : Exception { }

    private static bool NamingConfirmation() => false;

    private static void NamingStoredStop(GameObject __instance)
    {
        if (__instance == namingCommittedItem)
            throw new NamingStored();
    }

    private static bool LegacyNamingZone(ref string __result)
    {
        __result = legacyNamingZone;
        return false;
    }

    private static bool NamingMenu(string Intro, IReadOnlyList<string> Options, IReadOnlyList<char> Hotkeys,
        int MaxWidth, bool AllowEscape, ref int __result)
    {
        Check(AllowEscape && MaxWidth == 60 && Hotkeys.SequenceEqual(new[] { 'a', 'b', 'c', 'd' }),
            "The original item naming menu changed its controls.");
        namingMenuIntro = Intro;
        namingMenuOptions = Options.ToArray();
        __result = namingMenuChoice;
        return false;
    }

    private static bool NamingInput(string Message, int MaxLength, ref string __result)
    {
        Check(MaxLength == 30, "The original custom-name character limit changed.");
        namingManualPrompt = Message;
        __result = "Farmer's Star";
        return false;
    }

    private static bool NamingColor(string Intro, bool AllowEscape, bool includeNone, bool includePatterns,
        bool allowBackground, string previewContent, ref string __result)
    {
        Check(AllowEscape && includeNone && includePatterns && !allowBackground, "The original naming palette options changed.");
        namingColorIntro = Intro;
        namingColorPreview = previewContent;
        __result = namingSelectedColor;
        return false;
    }

    private static bool NamingFixtureElement(ref string __result)
    {
        __result = "glass";
        return false;
    }

    private static bool NamingFixtureType(ref string __result)
    {
        __result = "LongBlade";
        return false;
    }

    private static void VerifyItemNaming(bool chinese, string catalog)
    {
        const string scope = "QudL10n.ItemEquipment.Naming";
        if (!XElement.Load(catalog).Elements("string").Any(row => (string)row.Attribute("Context") == scope))
            return;
        var patch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.ItemNamingDisplayPatch");
        var generator = AccessTools.DeclaredMethod(typeof(ItemNaming), "GenerateRelicStyleName");
        var selection = AccessTools.GetDeclaredMethods(typeof(ItemNaming))
            .Single(method => method.Name == nameof(ItemNaming.NameItem) && method.ReturnType == typeof(bool?));
        var commit = AccessTools.GetDeclaredMethods(typeof(ItemNaming))
            .Single(method => method.Name == nameof(ItemNaming.NameItem) && method.ReturnType == typeof(bool));
        void Bound(MethodInfo target, string hook, int count)
        {
            var intercepted = AccessTools.DeclaredMethod(patch, hook);
            Check(PatchProcessor.GetCurrentInstructions(target).Count(op => op.Calls(intercepted)) == count,
                "Wrong item naming hook count for " + target.Name + " / " + hook);
        }
        Bound(generator, "ExpandItem", 1);
        Bound(generator, "ExpandLocation", 1);
        Bound(generator, "ExpandHistory", 1);
        Bound(selection, "Generated", 2);
        Bound(selection, "Cultural", 6);
        Bound(selection, "Menu", 7);
        Bound(selection, "ColorPrompt", 1);
        Bound(selection, "Preview", 1);
        Bound(selection, "Commit", 1);
        Bound(commit, "ColoredName", 1);
        Bound(commit, "Named", 1);
        Bound(commit, "Journal", 1);
        Bound(commit, "Mural", 1);
        Bound(commit, "Gospel", 1);
        Bound(AccessTools.DeclaredMethod(typeof(ItemNaming), nameof(ItemNaming.Opportunity)), "Menu", 4);
        Bound(AccessTools.DeclaredMethod(typeof(ItemNaming), "CheckBestowals"), "BestowedQualities", 1);
        var palette = AccessTools.DeclaredMethod(typeof(XRL.UI.Popup), "SetupColorPickers");
        var label = AccessTools.DeclaredMethod(typeof(ItemNamingColorLabelPatch), nameof(ItemNamingColorLabelPatch.Label));
        Check(PatchProcessor.GetCurrentInstructions(palette).Count(op => op.Calls(label)) == 4
            && ItemNamingColorLabelPatch.Label("dark blue") == (chinese ? "深蓝色" : "dark blue")
            && ItemNamingColorLabelPatch.Label("arctic camouflage") == (chinese ? "极地迷彩" : "arctic camouflage"),
            "The palette did not localize both color and shader labels.");

        string Invoke(string method, params object[] arguments) =>
            (string)AccessTools.DeclaredMethod(patch, method).Invoke(null, arguments);
        string item = chinese ? "{{Y|短剑}}〔本轮〕" : "{{Y|short sword}}";
        string source = chinese ? "{{M|冬冠}}'s" : "{{M|Winter Crown}}'s";
        string custom = "Farmer's Star";
        foreach (var (key, stock, translation) in new[] {
            ("Enter a name.", "Enter a name.", "输入名字。"),
            ("NameByQualities", "Name it based on its qualities.", "根据这件物品的特征命名。"),
            ("Choose a random name from your own culture.", "Choose a random name from your own culture.", "从自己的文化中随机选一个名字。"),
            ("NameFromKillCulture", "Choose a random name from " + source + " culture.", "从{{M|冬冠}}的文化中随机选一个名字。"),
            ("NameFromInfluenceCulture", "Choose a random name from " + source + " culture.", "从{{M|冬冠}}的文化中随机选一个名字。"),
            ("RenameTitle", "Rename the " + item + ".", "为{{Y|短剑}}命名。"),
            ("EnterName", "Enter a new name for the " + item + ".", "为{{Y|短剑}}输入一个新名字。"),
            ("You swell with the inspiration to name an item.", "You swell with the inspiration to name an item.", "你忽然很想给一件物品起个名字。"),
            ("What would you like to name?", "What would you like to name?", "你想给哪件物品命名？"),
            ("nothing", "nothing", "暂不命名"),
            ("NameOnlyItem", "You swell with the inspiration to name your " + item + ". Do you wish to?", "你忽然很想给你的{{Y|短剑}}起个名字。要现在命名吗？"),
        })
            Check(Invoke("Menu", stock, key) == (chinese ? translation + StatusMark : stock),
                "Item naming menu rendered incorrectly: " + key + " / " + Invoke("Menu", stock, key));
        string colorPrompt = "You select the name '" + custom + "' for the " + item + ". Choose a color for it.";
        string named = "You name the " + item + " '{{C|" + custom + "}}'.";
        Check(Invoke("ColorPrompt", colorPrompt, custom, null) == (chinese
                ? "你给{{Y|短剑}}起名为「" + custom + "」。请选择名字的颜色。" + StatusMark : colorPrompt)
            && Invoke("Named", named, "{{C|" + custom + "}}") == (chinese
                ? "你把{{Y|短剑}}命名为「{{C|" + custom + "}}」。" + StatusMark : named),
            "The naming preview or confirmation damaged a custom name or item color.");
        string journal = "You named a " + item + " '" + custom + "'.";
        string mural = "Blessed by divine beings, =name= discovered the legendary " + item + " known as '" + custom + "'.";
        string gospel = "At a remote <spice.professions.jeweler.guildhall> near " + (chinese ? "东塔" : "East Tower")
            + ", =name= met with a group of <spice.professions.jeweler.plural> and commissioned a " + item + " named " + custom + ".";
        Check(Invoke("Journal", journal, custom) == (chinese ? "你为{{Y|短剑}}取名「" + custom + "」。" + StatusMark : journal),
            "Item naming journal text left an article or misplaced the name.");
        Check(Invoke("Mural", mural, custom) == (chinese
            ? "蒙神灵赐福，=name=发现了又名「" + custom + "」的传奇{{Y|短剑}}。" + StatusMark : mural),
            "Item naming mural lost the deferred narrator or item name.");
        string currentGospel = Invoke("Gospel", gospel, custom);
        Check(chinese ? currentGospel == "在东塔附近一座偏僻的<spice.nativeTemplateReview.professions.jeweler.guildhall>，=name=会见了一群"
            + "<spice.nativeTemplateReview.professions.jeweler.plural>，委托打造了名为「" + custom + "」的{{Y|短剑}}。" + StatusMark
            : currentGospel == gospel, "Item naming gospel lost its local vocabulary references: " + currentGospel);

        var fixture = new Harmony("hallelujahjeff.qud.zh.item-naming.fixture");
        var findZone = AccessTools.DeclaredMethod(typeof(ItemNaming), "FindZoneName");
        void Prefix(MethodInfo method, string hook) =>
            fixture.Patch(method, prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), hook)));
        Prefix(findZone, nameof(LegacyNamingZone));
        var oldStat = (Stat.Rand, Stat.Rnd, Stat.Rnd2, Stat.Rnd4, Stat.Rnd5, Genkit.Calc.R);
        var oldHistory = HistoricStringExpander.nullHistory;
        var oldGender = Gender.Genders;
        var oldCore = XRLCore.Core;
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.sultanHistory = new History(0L);
        core.Game.Player = new GamePlayer();
        core.Game.BooleanGameState = new Dictionary<string, bool>();
        var owner = new GameObject { Render = new Render { DisplayName = chinese ? "{{M|冬冠}}" : "{{M|Winter Crown}}" }, GenderName = "neuter" };
        GC.SuppressFinalize(owner);
        var blueprint = new GameObjectBlueprint { Name = "Fixture owner", Tags = new Dictionary<string, string>() };
        AccessTools.Field(typeof(GameObjectBlueprint), "_Proper").SetValue(blueprint, true);
        owner.SetBlueprint(blueprint);
        try
        {
            Gender.Genders = new StringMap<Gender> { ["neuter"] = new Gender("neuter", _Subjective: "it", _Objective: "it", _PossessiveAdjective: "its") };
            XRLCore.Core = core;
            expectStockLegacyNamingWarning = true;
            stockLegacyNamingWarnings = 0;
            int locations = 0, histories = 0, locationSeed = -1;
            for (int seed = 0; seed < 96; seed++)
            {
                legacyNamingZone = seed >= 48 ? null : chinese ? "东塔" : "East Tower";
                (string Original, string Translated, int[] Random) Run(bool translated)
                {
                    Stat.ReseedFrom(seed * 73 + 43);
                    HistoricStringExpander.nullHistory = new History(0L, new Random(seed));
                    object[] arguments = translated
                        ? new object[] { null, owner, null, null, null, "glass", "LongBlade", null }
                        : new object[] { null, owner, null, null, null, "glass", "LongBlade" };
                    var method = translated ? AccessTools.DeclaredMethod(patch, "Generated") : generator;
                    string result = (string)method.Invoke(null, arguments);
                    return (result, translated ? (string)arguments[7] : null,
                        new[] { Stat.Rand.Next(), Stat.Rnd.Next(), Stat.Rnd4.Next(), Genkit.Calc.R.Next() });
                }
                var original = Run(false);
                var localized = Run(true);
                Check(original.Original == localized.Original && original.Random.SequenceEqual(localized.Random),
                    "Generating a Chinese item name changed the original result or RNG: " + seed);
                if (legacyNamingZone != null && original.Original.Contains(legacyNamingZone))
                {
                    locations++;
                    locationSeed = seed;
                }
                else
                    histories++;
                if (chinese)
                    Check(localized.Translated != null && localized.Translated.Any(ch => ch is >= '\u3400' and <= '\u9fff')
                        && !localized.Translated.Contains("<undefined", StringComparison.OrdinalIgnoreCase)
                        && !localized.Translated.Contains('\u001f') && (!original.Original.Contains("东塔") || localized.Translated.StartsWith("东塔之")),
                        "A legacy name missed its Chinese replay: " + seed + " / " + original.Original + " / " + localized.Translated);
                else
                    Check(localized.Translated == null, "An English item name got a translated form.");
            }
            Check(locations > 0 && histories > 0 && stockLegacyNamingWarnings > 0,
                "Expected both original naming branches and their known legacy binding diagnostics.");

            Prefix(AccessTools.Method(typeof(XRL.UI.Popup), nameof(XRL.UI.Popup.PickOption)), nameof(NamingMenu));
            Prefix(AccessTools.Method(typeof(XRL.UI.Popup), nameof(XRL.UI.Popup.AskString)), nameof(NamingInput));
            Prefix(AccessTools.Method(typeof(XRL.UI.Popup), nameof(XRL.UI.Popup.ShowColorPicker)), nameof(NamingColor));
            Prefix(AccessTools.Method(typeof(RelicGenerator), nameof(RelicGenerator.SelectElement)), nameof(NamingFixtureElement));
            Prefix(AccessTools.DeclaredMethod(typeof(RelicGenerator), nameof(RelicGenerator.GetType), new[] { typeof(GameObject) }),
                nameof(NamingFixtureType));
            var sword = new GameObject { Render = new Render { DisplayName = item }, GenderName = "neuter" };
            GC.SuppressFinalize(sword);
            sword.Physics = new Physics { ParentObject = sword };
            owner.Physics = new Physics { ParentObject = owner };
            var swordBlueprint = new GameObjectBlueprint { Name = "Fixture sword", Tags = new Dictionary<string, string>() };
            AccessTools.Field(typeof(GameObjectBlueprint), "_Proper").SetValue(swordBlueprint, false);
            sword.SetBlueprint(swordBlueprint);
            core.Game.Player._Body = owner;
            string bestowal = sword.Does("seem") + " to have taken on new qualities.";
            Check(Invoke("BestowedQualities", bestowal, sword) == (chinese ? "{{Y|短剑}}似乎有了新的特性。" + StatusMark : bestowal),
                "The bestowal popup did not render the actual item's marked name.");
            legacyNamingZone = chinese ? "东塔" : "East Tower";
            foreach (int choice in new[] { -1, 0, 1 })
            {
                Stat.ReseedFrom(locationSeed * 73 + 43);
                namingMenuChoice = choice;
                namingMenuIntro = namingColorIntro = namingColorPreview = namingManualPrompt = null;
                bool? result = ItemNaming.NameItem(sword, owner, owner, CanBestow: false);
                Check(!result.HasValue && !sword.HasProperName && namingMenuOptions?.Length == 4
                    && namingMenuIntro.Contains(chinese ? StatusMark : "Rename ")
                    && namingMenuOptions.All(option => option.EndsWith(chinese ? StatusMark : ".", StringComparison.Ordinal)),
                    "Cancellation changed the item or skipped the localized naming menu. Choice " + choice + " / " + namingMenuIntro);
                if (choice == -1)
                    Check(namingColorIntro == null && namingManualPrompt == null, "Cancelling item naming opened another popup.");
                if (choice == 0)
                    Check(namingManualPrompt.Contains(chinese ? "输入一个新名字" : "Enter a new name")
                        && namingColorPreview == custom && namingColorIntro.Contains(custom), "The original custom name did not reach the color picker.");
                if (choice == 1)
                    Check(namingManualPrompt == null && namingColorPreview.Contains(chinese ? "东塔之" : "East Tower")
                        && namingColorIntro.Contains(chinese ? "东塔之" : "East Tower")
                        && namingColorPreview.EndsWith(chinese ? StatusMark : "East Tower", StringComparison.Ordinal),
                        "The generated name did not reach the original color preview: " + namingColorPreview);
            }
            var confirmation = PatchProcessor.GetCurrentInstructions(commit).Select(instruction => instruction.operand)
                .OfType<MethodInfo>().Single(method => method.DeclaringType == typeof(XRL.UI.Popup) && method.Name == "Show");
            Prefix(confirmation, nameof(NamingConfirmation));
            fixture.Patch(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.GiveProperName)),
                postfix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(NamingStoredStop))));
            legacyNamingZone = "Red Rock";
            namingSelectedColor = "R";
            foreach (int choice in new[] { 0, 1 })
            {
                // Each confirmation reaches the native name write, before journal and bestowal handling.
                var hat = new GameObject { Render = new Render { DisplayName = item }, GenderName = "neuter" };
                GC.SuppressFinalize(hat);
                hat.Physics = new Physics { ParentObject = hat, IsReal = true };
                hat.SetBlueprint(swordBlueprint);
                namingCommittedItem = hat;
                namingMenuChoice = choice;
                Stat.ReseedFrom(locationSeed * 73 + 43);
                try
                {
                    ItemNaming.NameItem(hat, owner, owner, CanBestow: false);
                    throw new InvalidOperationException("The naming confirmation did not reach the name write.");
                }
                catch (NamingStored) { }
                string saved = ConsoleLib.Console.ColorUtility.StripFormatting(hat.DisplayNameBase);
                string preview = ConsoleLib.Console.ColorUtility.StripFormatting(namingColorPreview);
                if (!chinese)
                    QudHistoryHelpers.ExtractArticle(ref preview, out _);
                Check(saved == preview && hat.HasProperName && hat.DisplayNameBase.StartsWith("{{R|", StringComparison.Ordinal)
                    && (choice == 0 ? saved == custom : chinese ? saved.StartsWith("红岩之", StringComparison.Ordinal)
                        && !saved.Contains("Red Rock", StringComparison.Ordinal) : saved.EndsWith("Red Rock", StringComparison.Ordinal)),
                    "The chosen name did not survive the native color and write paths: " + saved + " / " + preview);
            }
            System.Console.WriteLine($"Item naming: 17 templates, {locations} location and {histories} history names with original RNG, three stock menu cases and two verified colored name writes.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            (Stat.Rand, Stat.Rnd, Stat.Rnd2, Stat.Rnd4, Stat.Rnd5, Genkit.Calc.R) = oldStat;
            HistoricStringExpander.nullHistory = oldHistory;
            Gender.Genders = oldGender;
            XRLCore.Core = oldCore;
            expectStockLegacyNamingWarning = false;
            legacyNamingZone = null;
            namingSelectedColor = null;
            namingCommittedItem = null;
        }
    }

    private sealed class VillageQuestContextFixture : VillageDynamicQuestContext
    {
        public string OriginZone = "青苇村";
        public override string getQuestOriginZone() => OriginZone;
        public override DynamicQuestReward getQuestReward() => null;
        public List<string> SacredNames;
        public override List<string> getSacredThings() => SacredNames ?? new List<string> { "晨星" };
        public override Func<GameObject, bool> getQuestActorFilter() => _ => true;
    }

    private static GameObject villageQuestFixtureItem;
    private static List<(string Text, string Mural, string Gospel)> villageQuestJournal;

    private static bool VillageQuestFixtureCandidate(Predicate<GameObjectBlueprint> filter, ref GameObject __result)
    {
        var candidate = villageQuestFixtureItem;
        __result = candidate != null && (filter == null || filter(candidate.GetBlueprint())) ? candidate : null;
        return false;
    }

    private static bool VillageQuestFixtureCache(string ID, ref GameObject __result)
    {
        if (ID != "fixture-shrine")
            return true;
        __result = villageQuestFixtureItem;
        return false;
    }

    private static bool VillageQuestFixtureJournal(string text, string muralText, string gospelText,
        MuralCategory muralCategory, MuralWeight muralWeight)
    {
        Check(muralCategory == MuralCategory.FindsObject && muralWeight == MuralWeight.Medium,
            "The original quest journal category or weight changed.");
        villageQuestJournal.Add((text, muralText, gospelText));
        return false;
    }

    private static void VerifyVillageContextText(bool chinese)
    {
        const string raw = "Reedmere fixture";
        const string zh = "青苇村";
        const string rawRevered = "a guardian of the reeds";
        const string zhRevered = "{{Y|苇泽守护者}}";
        const string slug = Worships.SLUG_SACRED;
        var snapshot = new HistoricEntitySnapshot();
        var context = new VillageDynamicQuestContext { villageSnapshot = snapshot };
        snapshot.properties["name"] = raw;
        snapshot.properties["zoneID"] = "JoppaWorld.10.12.1.1.10";
        HallelujahJeff.QudZhWorkshopProbe.PlaceText.Remember(raw, zh);
        HallelujahJeff.QudZhWorkshopProbe.PlaceText.Remember(rawRevered, zhRevered);
        var choices = new List<string> { slug, rawRevered, "晨星〔本轮〕", slug };
        snapshot.listProperties["sacredThings"] = choices;
        snapshot.properties["worships_creature"] = rawRevered;
        string name = context.getQuestOriginZone();
        string returnStep = Strings._T("InteractWithAnObjectDynamicQuestTemplate return step name", "Return to =originZoneName=")
            .SetArgument("originZoneName", name).ToString();
        Check(name == (chinese ? zh : raw) && returnStep.Contains(name) && snapshot.GetProperty("name") == raw
            && context.originZoneId() == "JoppaWorld.10.12.1.1.10", "Wrong village quest place name or raw zone: " + name + " / " + returnStep);
        var before = choices.ToArray();
        var translated = context.getSacredThings();
        Check(!ReferenceEquals(translated, choices)
            && translated.SequenceEqual(chinese ? new[] { zhRevered, zhRevered, "晨星", zhRevered } : before)
            && choices.SequenceEqual(before), "Wrong resolved sacred list or original choices: " + string.Join(" / ", translated));
        snapshot.properties["worships_creature"] = "%Worships.LegendaryCreature";
        Check(context.getSacredThings()[0] == (chinese ? "村中崇拜的生灵" : slug), "The unresolved worship sentinel reached the player.");
        snapshot.listProperties.Remove("sacredThings");
        string originalFallback = snapshot.GetProperty("defaultSacredThing");
        Check(context.getSacredThings().Single() == (chinese ? "村中所崇敬之物" : originalFallback),
            "Wrong missing sacred object default.");
        snapshot.properties["defaultSacredThing"] = "unknown";
        Check(context.getSacredThings().Single() == "unknown", "A literal authored default was replaced.");
        snapshot.properties["defaultSacredThing"] = "晨星〔本轮〕";
        Check(context.getSacredThings().Single() == (chinese ? "晨星" : "晨星〔本轮〕")
            && snapshot.GetProperty("defaultSacredThing") == "晨星〔本轮〕", "The default sacred thing changed its original field or marker handling.");
        string token = "=quest.sacredThing=".StartReplace().SetArgument("quest", context).ToString();
        Check(token == context.getSacredThings().Single(), "The native quest placeholder did not use the original sacred reader: " + token);
        const string query = "spice.commonPhrases.sacred.!random";
        var mutation = AccessTools.DeclaredMethod(typeof(VillageDynamicQuestContext), nameof(VillageDynamicQuestContext.getQuestItemNameMutation));
        var adapter = AccessTools.DeclaredMethod(typeof(VillageQuestSacredAdjectivePatch), nameof(VillageQuestSacredAdjectivePatch.Query));
        var mutationCode = PatchProcessor.GetCurrentInstructions(mutation);
        Check(mutationCode.Count(op => op.Calls(adapter)) == 1
            && VillageQuestSacredAdjectivePatch.Query(query) == (chinese ? "spice.nativeTemplateReview.commonPhrases.sacred.!random" : query),
            "The fallback quest item name no longer uses its original or reviewed spice query.");
        var phrases = chinese ? HistoricSpice.root["nativeTemplateReview"]["commonPhrases"] : HistoricSpice.root["commonPhrases"];
        var sacred = (JArray)phrases["sacred"];
        string renamed = context.getQuestItemNameMutation("{{Y|opal}}");
        Check(renamed.Contains("{{Y|", StringComparison.Ordinal)
            && sacred.Values<string>().Any(term => renamed.Contains(term, StringComparison.OrdinalIgnoreCase)),
            "A native quest item lost its sacred descriptor or color: " + renamed);
        Console.WriteLine("Village quest sacred name archive: original fallback draw, reviewed adjective and item color.");
    }

    private static HistoricEntitySnapshot thahSnapshot;

    private static bool FixtureThahSnapshot(string Faction, ref HistoricEntitySnapshot __result)
    {
        __result = Faction == "FixtureVillage" ? thahSnapshot : null;
        return false;
    }

    private static bool FixtureThahFactionMembers(string Faction, ref List<GameObjectBlueprint> __result)
    {
        if (Faction != "FixtureVillage")
            return true;
        __result = new List<GameObjectBlueprint> {
            new GameObjectBlueprint { Name = "Resident", xTags = new Dictionary<string, Dictionary<string, string>> {
                ["TextFragments"] = new Dictionary<string, string> { ["Activity"] = "roaming around idly" },
            } },
        };
        return false;
    }

    private static void VerifyThahCommentaryAndTitles(bool chinese, XRLGame game)
    {
        var history = new History(0, new Random(621));
        thahSnapshot = history.GetNewEntity(0).GetCurrentSnapshot();
        thahSnapshot.properties["name"] = chinese ? "青苇村" : "Green Reed";
        thahSnapshot.properties["baseFaction"] = "FixtureVillage";
        thahSnapshot.properties["defaultSacredThing"] = chinese ? "{{Y|晨星}}〔本轮〕" : "{{Y|the Morning Star}}";
        thahSnapshot.properties["defaultProfaneThing"] = chinese ? "破坏水井" : "breaking wells";
        const string commentary = "I read a history once that mentioned =village.name=, taking note of their reverence for =village.sacred= and equal loathing of =village.profane=.\n\nWill my kin accept a life of =village.activity=? I will consult with them.";
        const string accepted = "The village of =village.name= has agreed to accept the slynth as their own.";
        var fixture = new Harmony("qud.zh.thah-village-fixture");
        void Bind(MethodBase method, string prefix) => fixture.Patch(method, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), prefix));
        Bind(AccessTools.DeclaredMethod(typeof(HistoryAPI), nameof(HistoryAPI.GetVillageSnapshot)), nameof(FixtureThahSnapshot));
        Bind(AccessTools.DeclaredMethod(typeof(GameObjectFactory), nameof(GameObjectFactory.GetFactionMembers)), nameof(FixtureThahFactionMembers));
        var factory = AccessTools.DeclaredField(typeof(GameObjectFactory), "_Factory");
        var old = (game.Systems, factory.GetValue(null), game.sultanHistory);
        try
        {
            factory.SetValue(null, new GameObjectFactory());
            game.sultanHistory = history;
            var system = new XRL.World.Quests.LandingPadsSystem();
            system.candidateFactions.AddRange(new[] { "FixtureVillage", "UnresolvedVillage" });
            game.Systems = new List<IGameSystem> { system };
            var node = new Node { ID = "LandingPadsCommentary" };
            var text = new ConversationXMLBlueprint { Name = "Text", ID = "Text", Text = commentary };
            text.SetAttribute("IfLastChoice", "Dynamic");
            var choiceText = new ConversationXMLBlueprint { Name = "Text", ID = "Text", Text = accepted };
            var choice = new ConversationXMLBlueprint { Name = "Choice", ID = "Dynamic" };
            choice.AddChild(choiceText);
            var part = new ThahDynamicCommentary {
                ParentElement = node, TextBlueprint = text, ChoiceBlueprint = choice, ChoiceTextBlueprint = choiceText,
            };
            part.Awake();
            part.Awake();
            var newText = node.Texts.Single(element => element.ID == "FixtureVillage").Text;
            var option = node.Elements.Single(element => element.ID == "FixtureVillage").Texts.Single().Text;
            Check(newText.Contains(thahSnapshot.Name) && option.Contains(thahSnapshot.Name)
                && newText.Contains(chinese ? "{{Y|晨星}}" : "{{Y|the Morning Star}}")
                && newText.Contains(chinese ? "随意走动" : "roaming around idly")
                && newText.Contains(chinese ? "破坏水井" : "breaking wells")
                && (!chinese || !newText.Contains("〔本轮〕"))
                && new[] { newText, option }.All(element => element.EndsWith(StatusMark) == chinese && !element.Contains("=village."))
                && !node.Elements.Any(element => element.ID == "UnresolvedVillage") && text.Text == commentary && choiceText.Text == accepted,
                "The original village commentary lost a record, parameter, color or repeat gate: "
                + newText + " / " + option);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            game.Systems = old.Systems;
            factory.SetValue(null, old.Item2);
            game.sultanHistory = old.sultanHistory;
            thahSnapshot = null;
        }
        var owner = CookbookObject("Title fixture", "Display target");
        const string novice = "novice of the Sightless Way";
        const string custom = "Custom title";
        foreach (int order in new[] { 0, -43 })
        {
            var titles = new Titles { ParentObject = owner };
            titles.AddTitle(novice, order);
            titles.AddTitle(custom);
            foreach (bool sort in new[] { false, true })
            {
                var display = new GetDisplayNameEvent { Object = owner, AsIfKnown = true, ForSort = sort };
                display.DB.Reset();
                titles.HandleEvent(display);
                string selected = chinese && !sort ? "无目之道学徒" + StatusMark : novice;
                Check(display.DB.Titles.SequenceEqual(new[] { novice, custom }) && titles.TitleList.Contains(novice)
                    && (order == 0 || display.DB.TitleOrder[novice] == order), "The title display changed its raw authoring or order.");
                display.DB.AddBase(owner.DisplayNameBase);
                display.DB.Resolve();
                string shown = display.DB.ToString();
                Check(shown.Contains(selected, StringComparison.Ordinal) && shown.Contains(custom, StringComparison.Ordinal),
                    "The final title display did not project the stock title or preserve the custom one: " + shown);
            }
        }
        var librarian = new Titles { ParentObject = owner };
        const string librarianTitle = "librarian of the Stilt";
        librarian.AddTitle(librarianTitle);
        var librarianDisplay = new GetDisplayNameEvent { Object = owner, AsIfKnown = true };
        librarianDisplay.DB.Reset();
        librarian.HandleEvent(librarianDisplay);
        Check(librarianDisplay.DB.Titles.Single() == librarianTitle, "The librarian changed the stored title.");
        librarianDisplay.DB.AddBase(owner.DisplayNameBase);
        librarianDisplay.DB.Resolve();
        Check(librarianDisplay.DB.ToString().Contains(chinese ? "六日高跷图书管理员" : librarianTitle, StringComparison.Ordinal),
            "The stored librarian title did not reach the final description.");
        Console.WriteLine("Village commentary: native candidate loop, bindings, repeat gate, and ordered and unordered title rendering.");
    }

    private static void VerifySiteAndItemIntroductions(bool chinese, XRLGame game, Func<string, GameObject> make,
        Func<ConversationXMLBlueprint, IEnumerable<ConversationXMLBlueprint>> nodes)
    {
        const string scope = "QudL10n.DialogueFaction.VillageIntroduction";
        var translate = AccessTools.DeclaredMethod(typeof(HallelujahJeff.QudZhWorkshopProbe.VillageIntroductionDisplayPatch), "Render");
        var siteMethod = AccessTools.DeclaredMethod(typeof(FindASpecificSiteDynamicQuestTemplate_FabricateQuestGiver), "addQuestConversationToGiver");
        var itemMethod = AccessTools.DeclaredMethod(typeof(FindASpecificItemDynamicQuestTemplate_FabricateQuestGiver), "addQuestConversationToGiver");
        var warden = AccessTools.DeclaredMethod(typeof(Village), nameof(Village.generateWarden));
        Check(new[] { siteMethod, itemMethod, warden }.All(method => PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(translate)) == 1),
            "A village quest or warden method missed its original dialogue render.");
        var frames = (StringMap<string>)AccessTools.DeclaredMethod(typeof(StringsLoader), "ContextStrings").Invoke(null, new object[] { scope });
        var reviewed = frames.ToArray();
        Quest Quest() => new Quest { ID = "Fixture:VillageQuest", Name = "Fixture Village Quest", StepsByID = new Dictionary<string, QuestStep>() };
        GameObject Giver(out ConversationXMLBlueprint conversation)
        {
            var giver = make(chinese ? "守村人" : "Keeper");
            giver.GetBlueprint().xTags = new Dictionary<string, Dictionary<string, string>> {
                ["TextFragments"] = new Dictionary<string, string> { ["GuestActivity"] = chinese ? "喝茶,修理水井" : "drinking tea,repairing wells" },
            };
            giver.Brain = new Brain { ParentObject = giver, Wanders = true, WandersRandomly = true };
            conversation = new ConversationXMLBlueprint { Name = "Conversation", ID = "FixtureConvo" };
            ConversationsAPI.AddStart(conversation, "Fixture introduction start.");
            giver.AddPart(new ConversationScript { ParentObject = giver, Blueprint = conversation }, DoRegistration: false);
            return giver;
        }
        (string Display, int NextHistory, int NextWorld, int NextFragment) Run(Action<GameObject, Quest> generate, string gate)
        {
            game.sultanHistory = new History(0, new Random(71));
            HistoricStringExpander.nullHistory = game.sultanHistory;
            Stat.Rand = new Random(72);
            Stat.Rnd = new Random(73);
            Stat.Rnd4 = new Random(74);
            var giver = Giver(out var conversation);
            var quest = Quest();
            generate(giver, quest);
            var result = nodes(conversation).ToArray();
            Check(giver.GetStringProperty("GivesDynamicQuest") == quest.ID && !giver.Brain.Wanders && !giver.Brain.WandersRandomly
                && result.Any(node => node["RevealMapNote"] == gate), "A village introduction changed its native quest or map-note gate.");
            string intro = result.First(node => node.Name == "Node").GetChild("Text").Text;
            return (intro, game.sultanHistory.r.Next(), Stat.Rnd.Next(), Stat.Rand.Next());
        }
        string CheckPaired(Action<GameObject, Quest> generate, string gate)
        {
            var saved = Run(generate, gate);
            if (!chinese)
            {
                Check(!saved.Display.Contains(StatusMark), "English quest introduction used the reviewed resources.");
                return saved.Display;
            }
            try
            {
                frames.Clear();
                var stock = Run(generate, gate);
                Check(saved.Display.EndsWith(StatusMark) && (saved.NextHistory, saved.NextWorld, saved.NextFragment)
                        == (stock.NextHistory, stock.NextWorld, stock.NextFragment)
                    && !saved.Display.Contains("<undefined") && !saved.Display.Contains("=spice:"),
                    "The selected village introduction missed its template or changed random state: " + saved.Display);
            }
            finally
            {
                foreach (var line in reviewed)
                    frames[line.Key] = line.Value;
            }
            return saved.Display;
        }

        var landmark = new JournalMapNote { ID = "fixture-landmark", Text = chinese ? "石堤" : "Stone Causeway" };
        var destination = new JournalMapNote { ID = "fixture-destination", Text = chinese ? "岚湾" : "Mist Bay" };
        void SetSite(FindASpecificSiteDynamicQuestTemplate_FabricateQuestGiver generator, string field, object value)
            => AccessTools.DeclaredField(generator.GetType(), field).SetValue(generator, value);
        foreach (var story in new[] { QuestStoryType_FindASite.Travelers, QuestStoryType_FindASite.Records })
        foreach (var (path, localizedPath) in new[] { ("road", "道路"), ("river", "河流") })
        {
            var generator = new FindASpecificSiteDynamicQuestTemplate_FabricateQuestGiver {
                QST = story, questContext = new VillageQuestContextFixture { SacredNames = new List<string> { "晨星", "河灵" } },
            };
            SetSite(generator, "targetLocation", destination);
            SetSite(generator, "landmarkLocation", landmark);
            SetSite(generator, "typeOfDirections", "path");
            SetSite(generator, "direction", "N");
            SetSite(generator, "path", path);
            string shown = CheckPaired(generator.addQuestConversationToGiver, landmark.ID);
            Check(shown.Contains(landmark.Text) && shown.Contains(destination.Text)
                && shown.Contains(chinese ? localizedPath : path),
                "The site introduction lost its village, landmarks, path or destination: " + shown);
            if (chinese)
            {
                var siteFrames = reviewed.Where(pair => VillageIntroductionDisplayPatch.IsSiteIntro(pair.Key)).ToArray();
                try
                {
                    foreach (var (source, _) in siteFrames)
                        frames[source] = "=path=/=pathId=" + StatusMark;
                    var aliases = Run(generator.addQuestConversationToGiver, landmark.ID);
                    Check(aliases.Display == localizedPath + "/" + path + StatusMark,
                        "The reviewed site introduction changed a path ID or read the raw path as display text: " + aliases.Display);
                }
                finally
                {
                    foreach (var (source, frame) in siteFrames)
                        frames[source] = frame;
                }
            }
        }
        Console.WriteLine("Archived site introduction paths: original road and river IDs, reviewed labels and native quest gates.");
        var zone = new Zone(8, 8);
        var resident = make(chinese ? "花枝" : "Blossom");
        resident.Physics = new Physics { ParentObject = resident, _CurrentCell = zone.GetCell(1, 2) };
        zone.GetCell(1, 2).Objects.Add(resident);
        var sought = make(chinese ? "石筹" : "stone token");
        foreach (var story in new[] { QuestStoryType_FindASpecificItem.SacredItem, QuestStoryType_FindASpecificItem.PersonalFavor })
        {
            var generator = new FindASpecificItemDynamicQuestTemplate_FabricateQuestGiver {
                QST = story, questContext = new VillageQuestContextFixture(), deliveryItemID = "fixture-item",
                deliveryTarget = new DynamicQuestDeliveryTarget { displayName = destination.Text, secretId = destination.ID },
                sanctityOfSacredThing = "wisdom of " + (chinese ? "晨星" : "the Morning Star"),
            };
            AccessTools.Field(typeof(ZoneBuilderSandbox), "zone").SetValue(generator, zone);
            string shown = CheckPaired((giver, quest) => generator.addQuestConversationToGiver(giver, quest, sought), destination.ID);
            Check(shown.Contains(sought.Render.DisplayName) && shown.Contains(destination.Text)
                && (story != QuestStoryType_FindASpecificItem.SacredItem || shown.Contains(chinese ? "晨星的智慧" : "wisdom of the Morning Star")),
                "The item introduction lost its item, destination or sacred reason: " + shown);
        }

        const string wardenQuery = "=spice:villages.warden.introDialog.!random=";
        var snapshot = game.sultanHistory.GetNewEntity(0).GetCurrentSnapshot();
        var historyRandom = Stat.Rnd4;
        try
        {
            Stat.Rnd4 = new Random(583);
            string shown = (string)translate.Invoke(null, new object[] { wardenQuery.StartReplace().AddSpiceEntity(snapshot) });
            int next = Stat.Rnd4.Next();
            Stat.Rnd4 = new Random(583);
            string stock = wardenQuery.StartReplace().AddSpiceEntity(snapshot).ToString();
            Check(next == Stat.Rnd4.Next() && (chinese ? shown.EndsWith(StatusMark) : shown == stock),
                "The normal village warden changed its source draw or fallback: " + shown);
        }
        finally
        {
            Stat.Rnd4 = historyRandom;
        }
        Console.WriteLine("Village introductions: native site and item quest nodes, map conditions, reviewed warden speech and unchanged random state.");
    }

    private static void VerifyHeroTitles(bool chinese, string catalog, string gameData, string workshop)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        var locale = Blank<ModInfo>();
        locale.ID = ScopedStringLoadPatch.ModId;
        WithProbeStringLayer(chinese, () => new[] { standalone },
            () => VerifyLoadedHeroTitles(chinese, catalog, gameData, workshop), locale, standaloneOnly: true);
    }

    private static void VerifyLoadedHeroTitles(bool chinese, string catalog, string gameData, string workshop)
    {
        var fields = new[] { "_NameStyleTable", "_NameStyleList", "_DefaultTemplateVars" }
            .Select(name => AccessTools.DeclaredField(typeof(NameStyles), name)).ToArray();
        var cache = fields.Select(field => field.GetValue(null)).ToArray();
        var roots = (Dictionary<string, List<DataFile>>)AccessTools.DeclaredField(typeof(DataManager), "XMLFilesByRoot").GetValue(null);
        roots.TryGetValue("naming", out var previous);
        var oldCore = XRLCore.Core;
        var core = Blank<XRLCore>();
        var game = Blank<XRLGame>();
        core.Game = game;
        game.StringGameState = new Dictionary<string, string>();
        game.IntGameState = new Dictionary<string, int>();
        game.sultanHistory = new History(0);
        var oldRandom = (Stat.Rand, Stat.Rnd, Stat.Rnd4);
        string[] styles = { "Baboon Hero Title", "Crab Hero Title", "Goatfolk Hero Epithet", "Goatfolk Hero Title",
                            "Snapjaw Hero Title", "Troll Hero Title" };
        var init = AccessTools.DeclaredMethod(typeof(NameStyles), "Init");
        void Seed(int seed) => (Stat.Rand, Stat.Rnd, Stat.Rnd4) = (new Random(seed), new Random(2 * seed), new Random(3 * seed));
        (int, int, int) Next() => (Stat.Rand.Next(), Stat.Rnd.Next(), Stat.Rnd4.Next());
        string[] Pools(NameStyle style) => style.TemplateVars.SelectMany(entry => entry.Value.Select(
            item => $"{entry.Key}/{item.Name}/{item.Weight}")).ToArray();
        GetDisplayNameEvent Display(GameObject owner, bool sort = false) => new GetDisplayNameEvent { Object = owner, ForSort = sort };
        try
        {
            XRLCore.Core = core;
            roots["naming"] = new List<DataFile> { new DataFile { Path = Path.Combine(gameData, "Naming.xml") } };
            init.Invoke(null, null);
            var stock = styles.ToDictionary(name => name, name => Pools(NameStyles.NameStyleTable[name]));
            if (chinese)
            {
                roots["naming"].Add(new DataFile { Path = Path.Combine(workshop, "Naming.xml"), Mod = Blank<ModInfo>() });
                string path = Path.Combine(Path.GetDirectoryName(catalog), "Naming.QudZhHeroTitles.zh.xml");
                roots["naming"].Add(new DataFile { Path = path, Mod = Blank<ModInfo>() });
                init.Invoke(null, null);
                Check(styles.All(name => Pools(NameStyles.NameStyleTable[name]).SequenceEqual(stock[name])),
                    "The preview and Workshop XML changed the original title pools or weights.");
            }
            var hero = CookbookObject("Hero title fixture", "Fixture hero");
            var table = NameStyles.NameStyleTable;
            var sampleCount = 0;
            foreach (string name in styles)
            {
                var style = table[name];
                var args = new Dictionary<string, string> { ["creatureTypeCap"] = "Eyeless King Crab" };
                void VerifyTerms(int index)
                {
                    if (index < style.TemplateVars.Count)
                    {
                        var pool = style.TemplateVars.ElementAt(index);
                        IEnumerable<string> values = pool.Key == "rings" ? Enumerable.Range(3, 10).Select(i => i + "-ringed")
                            : pool.Value.Select(word => word.Name);
                        foreach (string value in values)
                        {
                            args[pool.Key] = value;
                            VerifyTerms(index + 1);
                        }
                        return;
                    }
                    Seed(sampleCount++);
                    string raw = style.Generate(For: hero, Special: "Hero", Type: name.EndsWith("Epithet") ? "Epithet" : "Title", NamingContext: args);
                    var display = Display(hero);
                    if (name.EndsWith("Epithet"))
                    {
                        var part = new Epithets { ParentObject = hero };
                        part.AddEpithet(raw, -40);
                        part.HandleEvent(display);
                        Check(display.DB.EpithetOrder[display.DB.Epithets.Single()] == -40
                            && (chinese ? HasChinese(display.DB.Epithets.Single()) : display.DB.Epithets.Single() == raw),
                            "An original hero epithet was not displayed: " + raw);
                        return;
                    }
                    var titles = new Titles { ParentObject = hero };
                    titles.AddTitle(raw, -40);
                    titles.HandleEvent(display);
                    var sort = Display(hero, sort: true);
                    titles.HandleEvent(sort);
                    Check(titles.TitleList == raw && sort.DB.Titles.Single() == raw && display.DB.Titles.Single() == raw
                        && display.DB.TitleOrder[raw] == -40, "An original hero title changed its raw identity or order: " + raw);
                    display.DB.Resolve();
                    string clause = display.DB.Keys.Single();
                    string shown = ArchiveNameProjection.Title(display.DB, clause);
                    Check(chinese ? shown.StartsWith("，", StringComparison.Ordinal) && HasChinese(shown)
                            && shown.EndsWith(StatusMark, StringComparison.Ordinal) && !Regex.IsMatch(Markup.Strip(shown), "[A-Za-z]")
                            : shown == "and " + raw,
                        "An original hero title or sort identity was lost: " + name + " / " + raw + " / " + shown);
                }
                VerifyTerms(0);
            }

            var trait = AccessTools.DeclaredMethod(typeof(HallelujahJeff.QudZhWorkshopProbe.HeroTraitComparisonPatch), "Trait");
            foreach (var (method, scope, term) in new[] {
                (AccessTools.DeclaredMethod(typeof(BaboonHero1), "Apply"), "Baboon Hero Naming.xml Context", "King"),
                (AccessTools.DeclaredMethod(typeof(EyelessKingCrabHero1), "Apply"), "Eyeless King Crab Naming.xml Context", "many-legged"),
                (AccessTools.DeclaredMethod(typeof(GoatfolkHero1), "Apply"), "Goatfolk Hero Naming.xml Context", "Clan Hotur"),
                (AccessTools.DeclaredMethod(typeof(SnapjawHero), "ApplySnapjawTraits"), "Snapjaw Hero Naming.xml Context", "fleet-footed"),
                (AccessTools.DeclaredMethod(typeof(TrollHero1), "Apply"), "Troll Hero Naming.xml Context", "twisted"),
            })
                Check(PatchProcessor.GetCurrentInstructions(method).Any(op => op.Calls(trait))
                    && (string)trait.Invoke(null, new object[] { scope, term }) == term,
                    "An original hero attribute check changed: " + scope);

            var godhed = new[] { "Title", "Epithet", "Honorific" }.Select(part => table["Godhed Hero " + part]).ToArray();
            var outputs = 0;
            string sampleTitle = null;
            var unread = new List<string>();
            foreach (var style in godhed)
            for (int seed = 0; seed < 32; seed++)
            {
                Seed(seed);
                string raw = style.Generate(For: hero, Special: "Hero", Type: style.Name.Split(' ').Last());
                var after = Next();
                string shown = HallelujahJeff.QudZhWorkshopProbe.HeroTitleText.Find(raw);
                if (chinese && shown != null)
                {
                    outputs++;
                    Check(HasChinese(shown) && shown.EndsWith(StatusMark) && !shown.Contains("<undefined")
                        && !Regex.IsMatch(Markup.Strip(shown), "[A-Za-z]"),
                        "A Godhed title lost the drawn word or marker: " + raw + " / " + shown);
                }
                if (chinese && shown == null)
                    unread.Add(raw);
                if (style == godhed[0] && (!chinese || shown != null))
                    sampleTitle = raw;
                Seed(seed);
                string active = LanguageLoader.ActiveLanguage;
                try
                {
                    Options.Bag.SetValue("Language", "en", false);
                    Check(style.Generate(For: hero, Special: "Hero", Type: style.Name.Split(' ').Last()) == raw && Next() == after,
                        "A Godhed title or its three original random streams changed: " + raw);
                }
                finally { Options.Bag.SetValue("Language", active, false); }
            }
            Check(sampleCount == 200 && (!chinese || outputs == 96), "Hero title fixtures missed a stock word or a dynamic form: "
                + sampleCount + " fixed / " + outputs + " dynamic. " + string.Join(" / ", unread.Take(10)));
            VerifyHeroTraits(chinese, game, sampleTitle);
            const string rank = "Warden";
            const string authored = "Author's own honorific";
            foreach (bool ordered in new[] { false, true })
            foreach (bool sort in new[] { false, true })
            foreach (bool withoutTitles in new[] { false, true })
            {
                var honorific = new Honorifics {
                    ParentObject = hero,
                    HonorificList = rank + ";;" + authored,
                    HonorificOrder = ordered ? rank + "::40" : null,
                };
                var display = new GetDisplayNameEvent { Object = hero, AsIfKnown = true, ForSort = sort, WithoutTitles = withoutTitles };
                honorific.HandleEvent(display);
                string displayed = chinese && !sort ? "守护者" + StatusMark : rank;
                Check(display.DB.ContainsKey(displayed) == (!withoutTitles || ordered)
                    && display.DB.ContainsKey(authored) == !withoutTitles
                    && honorific.HonorificList == rank + ";;" + authored && honorific.HonorificOrder == (ordered ? rank + "::40" : null),
                    "An original honorific branch changed its scope, authored word, sort key or visibility.");
            }
            Console.WriteLine("Archived honorifics: unordered and ordered display, original visibility and sorting, authored fallback.");
            Console.WriteLine($"Hero titles: {sampleCount} original combinations, six stock pools, 96 Godhed draws, {outputs} projected.");
        }
        finally
        {
            for (int i = 0; i < fields.Length; i++)
                fields[i].SetValue(null, cache[i]);
            if (previous == null)
                roots.Remove("naming");
            else
                roots["naming"] = previous;
            (Stat.Rand, Stat.Rnd, Stat.Rnd4) = oldRandom;
            XRLCore.Core = oldCore;
        }
    }

    private static string heroFixtureTitle;

    private static bool FixtureHeroTitle(ref string __result)
    {
        __result = heroFixtureTitle;
        return false;
    }

    private static bool FixtureHeroLoot(ref bool __result)
    {
        __result = true;
        return false;
    }

    private static void VerifyHeroTraits(bool chinese, XRLGame game, string title)
    {
        var fixture = new Harmony("qud.zh.hero-traits-fixture");
        void Bind(MethodBase method, string prefix) => fixture.Patch(method, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), prefix));
        Bind(AccessTools.DeclaredMethod(typeof(NameMaker), nameof(NameMaker.MakeTitle)), nameof(FixtureHeroTitle));
        Bind(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.ReceiveObjectFromPopulation)), nameof(FixtureHeroLoot));
        GameObject Actor(string name)
        {
            var owner = CookbookObject(name, name);
            owner.HasProperName = true;
            foreach (var (key, value) in new[] { ("Hitpoints", 20), ("MoveSpeed", 100), ("DV", 0) })
                owner.Statistics[key] = new Statistic { Name = key, _Value = value,
                    Blueprint = new StatisticBlueprint { Minimum = -10000, Maximum = 10000 } };
            return owner;
        }
        try
        {
            heroFixtureTitle = title;
            var statue = Actor("Chrome idol fixture");
            Stat.Rnd = new Random(709);
            var reference = new Random(709);
            int maximum = Math.Max(reference.Next(1, 21), reference.Next(1, 6));
            int power = reference.Next(1, maximum + 1);
            new ChromeIdolHero1().Apply(statue, "Fixture");
            string worship = title[(title.IndexOf(" of ", StringComparison.Ordinal) + 4)..];
            string key = "NaphtaaliDeityMaxWorshipPower" + worship;
            Check(statue.GetStringProperty("WorshippedAs") == worship && statue.GetIntProperty("WorshipPower") == power
                && statue.HasPart<Shrine>() && game.IntGameState[key] == maximum && Stat.Rnd.Next() == reference.Next()
                && statue.GetStat("Hitpoints").BaseValue == 40 && statue.GetPart<Titles>().TitleList == title,
                "Chrome idol displays altered the original worship key, power, state or title.");
            foreach (IObjectBuilder build in new IObjectBuilder[] { new SnapjawHero0(), new SnapjawHero1() })
            {
                heroFixtureTitle = "the fleet-footed Snapjaw Bear-baiter";
                var snapjaw = Actor("Snapjaw fixture");
                Stat.Rnd = new Random(710);
                reference = new Random(710);
                int speed = 100 - reference.Next(25, 51);
                build.Apply(snapjaw, "Fixture");
                string raw = snapjaw.GetPart<Titles>().TitleList;
                Check(snapjaw.GetStat("MoveSpeed").BaseValue == speed && snapjaw.GetStat("DV").BaseValue == 1
                    && snapjaw.GetStat("Hitpoints").BaseValue == 40 && raw == heroFixtureTitle
                    && (!chinese || HallelujahJeff.QudZhWorkshopProbe.HeroTitleText.Find(raw)?.Contains("咬颚兽") == true),
                    "The original Snapjaw builder lost a trait, title or variant.");
            }
        }
        finally
        {
            heroFixtureTitle = null;
            fixture.UnpatchAll(fixture.Id);
        }
    }

    private static (GameObject Actor, string Intro, string Reply) merchantGreeting;

    private static bool CaptureVillageMerchantGreeting(GameObject obj, string message, string response)
    {
        merchantGreeting = (obj, message, response);
        return false;
    }

    private static bool FixtureVillageMerchantTitle(ref string __result)
    {
        __result = "Fixture title";
        return false;
    }

    private static bool UseCodaMayorFixtureHero(GameObject BaseCreature, ref GameObject __result)
    {
        __result = BaseCreature;
        return false;
    }

    private static bool UseCodaMayorFixtureGreeting(string input, ref string __result)
    {
        if (input != "<spice.villages.mayor.introDialog.!random>")
            return true;
        __result = "*villageName*|*sacredThing*|*profaneThing*";
        return false;
    }

    private static void VerifyCodaMayorGreeting(bool chinese, XRLGame game, Func<string, GameObject> make, Harmony fixture)
    {
        if (AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.CodaMayorProfaneArchivePatch") == null)
            return;
        void Bind(MethodBase method, string prefix) => fixture.Patch(method, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), prefix));
        Bind(AccessTools.DeclaredMethod(typeof(HeroMaker), nameof(HeroMaker.MakeHero),
            new[] { typeof(GameObject), typeof(string), typeof(int), typeof(string) }), nameof(UseCodaMayorFixtureHero));
        Bind(AccessTools.DeclaredMethod(typeof(HistoricStringExpander), nameof(HistoricStringExpander.ExpandString),
            new[] { typeof(string), typeof(Random) }), nameof(UseCodaMayorFixtureGreeting));
        Bind(AccessTools.DeclaredMethod(typeof(XRL.World.Quests.LandingPadsSystem),
            nameof(XRL.World.Quests.LandingPadsSystem.AddDynamicVillageConversation)), nameof(SkipConsumedUi));
        const string name = "Mayor Village Fixture";
        const string nameState = "QudL10n.RightPanel.PresentedPlace." + name;
        const string sultan = "{{R|Fixture Sultan}}";
        const string sacred = "{{Y|Fixture Sun}}";
        const string profane = "profanity toward " + sultan;
        var oldRandom = (Stat.Rand, Stat.Rnd, Stat.Rnd4);
        try
        {
            game.StringGameState[nameState] = "村长测试村";
            (int Choice, int World, int History) Draw(string selected)
            {
                (Stat.Rand, Stat.Rnd, Stat.Rnd4) = (new Random(23), new Random(31), new Random(45));
                var history = new History(0);
                var record = history.CreateEntity("fixture-coda-mayor", 0);
                record.ApplyEvent(new SetEntityProperties(new Dictionary<string, string>
                {
                    ["name"] = name, ["QudL10nCodaProfaneRaw"] = profane,
                    ["QudL10nCodaProfanePrefix"] = "profanity toward ", ["QudL10nCodaProfaneSultan"] = sultan,
                }, new Dictionary<string, string> { ["sacredThings"] = sacred, ["profaneThings"] = selected }));
                var builder = new VillageCoda { villageName = name, villageFaction = "FixtureVillage", villageSnapshot = record.GetCurrentSnapshot() };
                var recipe = new XRL.World.Skills.Cooking.CookingRecipe();
                AccessTools.Field(typeof(VillageCodaBase), "signatureDish").SetValue(builder, recipe);
                AccessTools.Field(typeof(VillageCodaBase), "signatureSkill").SetValue(builder, "FixtureSkill");
                var actor = make("Fixture Coda Mayor");
                merchantGreeting = default;
                Check(builder.generateMayor(actor, GivesRep: false) == actor && merchantGreeting.Actor == actor
                    && actor.GetStringProperty("Mayor") == builder.villageFaction && actor.GetIntProperty("VillageMayor") == 1,
                    "The native mayor lost its generated conversation or role.");
                string displayed = chinese && selected == profane ? "对" + sultan + "的亵渎" + StatusMark : selected;
                Check(merchantGreeting.Intro == name + "|" + sacred + "|" + displayed
                    && builder.villageSnapshot.GetList("profaneThings").Single() == selected,
                    "The original mayor's profane argument lost its paired projection or raw value: " + merchantGreeting.Intro);

                var dish = actor.GetPart<TeachesDish>();
                string offer = "What a savory smell! Teach me to cook the favorite dish of " + name + ".\n";
                using var text = TextBuilder.Get();
                var ritual = new WaterRitualCookingRecipe();
                var recordField = AccessTools.DeclaredField(typeof(WaterRitual), "_Record");
                var previous = (ConversationUI.Speaker, game.Player, JournalAPI.RecipeNotes, Record: recordField.GetValue(null));
                try
                {
                    ConversationUI.Speaker = actor;
                    game.Player = new GamePlayer { _Body = make("Fixture Ritual Player") };
                    JournalAPI.RecipeNotes = new List<JournalRecipeNote>();
                    ritual.Awake();
                    Check(ritual.Visible && ritual.Reputation == 50 && ritual.Recipe == recipe && ritual.Text == offer,
                        "The original ritual lost its selected dish or reputation price.");
                    JournalAPI.RecipeNotes.Add(new JournalRecipeNote { Recipe = recipe, Revealed = true });
                    var known = new WaterRitualCookingRecipe();
                    known.Awake();
                    Check(!known.Visible && known.Recipe == recipe && known.Text == offer,
                        "The original ritual offered a recipe that was already known.");
                    ritual.HandleEvent(new PrepareTextEvent { Text = text });

                    const int seed = 37;
                    var chef = actor.AddPart(new Chef(), DoRegistration: false);
                    chef.signatureDishes.Add(new CookingRecipe { OriginalName = "Fixture first dish" });
                    chef.signatureDishes.Add(new CookingRecipe { OriginalName = "Fixture second dish" });
                    recordField.SetValue(null, new WaterRitualRecord { mySeed = seed });
                    var chefChoice = new WaterRitualCookingRecipe { Chef = true };
                    chefChoice.Awake();
                    Check(chefChoice.Visible && chefChoice.Reputation == 50 && chefChoice.Text == null
                        && chefChoice.Recipe == chef.signatureDishes[new Random(seed).Next(chef.signatureDishes.Count)],
                        "The original chef ritual changed its seeded choice or invented offer text.");
                }
                finally
                {
                    (ConversationUI.Speaker, game.Player, JournalAPI.RecipeNotes) = (previous.Item1, previous.Item2, previous.Item3);
                    recordField.SetValue(null, previous.Record);
                }
                Check(ReferenceEquals(dish.Recipe, recipe) && dish.Text == offer
                    && text.ToString() == (chinese ? "闻着真香！教我做村长测试村最受欢迎的菜吧。" + StatusMark + "\n" : offer),
                    "The generated mayor's signature dish lost its recipe, raw text, or displayed village name: " + text);
                return (Stat.Rand.Next(), Stat.Rnd.Next(), Stat.Rnd4.Next());
            }
            Check(Draw(profane) == Draw("Custom mayor omen"), "The mayor's display consumed an extra random draw.");
            Console.WriteLine("Coda mayor archive: native profane greeting and raw fallback, signature dish and unchanged selections.");
            Console.WriteLine("Coda recipe awake: original discovery, known recipe visibility, reputation price and prepared dish.");
            Console.WriteLine("Chef recipe awake: original seeded choice, reputation price and unchanged offer text.");
        }
        finally
        {
            game.StringGameState.Remove(nameState);
            (Stat.Rand, Stat.Rnd, Stat.Rnd4) = oldRandom;
        }
    }

    private static void VerifyVillageMerchantGreetings(bool chinese, XRLGame game, Func<string, GameObject> make)
    {
        var fixture = new Harmony("qud.zh.village-merchant-fixture");
        void Bind(MethodBase method, string prefix) => fixture.Patch(method, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), prefix));
        Bind(AccessTools.DeclaredMethod(typeof(NameMaker), nameof(NameMaker.MakeTitle)), nameof(FixtureVillageMerchantTitle));
        Bind(AccessTools.DeclaredMethod(typeof(VillageBase), nameof(VillageBase.AddVillagerConversation)), nameof(CaptureVillageMerchantGreeting));
        Bind(AccessTools.DeclaredMethod(typeof(VillageCodaBase), nameof(VillageCodaBase.AddVillagerConversation)), nameof(CaptureVillageMerchantGreeting));
        Bind(AccessTools.DeclaredMethod(typeof(GenericInventoryRestocker), nameof(GenericInventoryRestocker.PerformRestock)), nameof(SkipConsumedUi));
        var factory = AccessTools.DeclaredField(typeof(GameObjectFactory), "_Factory");
        var saved = factory.GetValue(null);
        var playerPronouns = PronounSet.DefaultPlayer;
        try
        {
            PronounSet.DefaultPlayer = new PronounSet(_FormalAddressTerm: chinese ? "旅伴" : "friend");
            var objects = new GameObjectFactory();
            objects.Blueprints["Dromad"] = new GameObjectBlueprint { Name = "Dromad" };
            factory.SetValue(null, objects);
            var snapshot = game.sultanHistory.GetNewEntity(0).GetCurrentSnapshot();
            var normal = new Village { villageSnapshot = snapshot, villageFaction = "FixtureVillage" };
            var coda = new VillageCoda { villageSnapshot = snapshot, villageFaction = "FixtureVillage" };
            foreach (Func<GameObject, GameObject> generate in new Func<GameObject, GameObject>[] { normal.generateMerchant, coda.generateMerchant })
            foreach (bool dromad in new[] { true, false })
            {
                var actor = make(dromad ? "Fixture Dromad merchant" : "Fixture merchant");
                actor.GetBlueprint().Inherits = dromad ? "Dromad" : null;
                actor.GetBlueprint().Tags["Species"] = dromad ? "dromad" : "bird";
                actor.Brain = new Brain { ParentObject = actor };
                actor.HasProperName = true;
                merchantGreeting = default;
                var result = generate(actor);
                string title = actor.GetPart<Titles>()?.TitleList;
                int allegiance = actor.Brain.Allegiance["FixtureVillage"];
                Check(result == actor && merchantGreeting.Actor == actor && actor.GetIntProperty("VillageMerchant") == 1
                    && title == "Fixture title" && allegiance == 100, "The original village merchant lost its speaker, title or role: "
                    + $"dromad={dromad}, sameActor={result == actor && merchantGreeting.Actor == actor}, title={title}, allegiance={allegiance}");
                string intro = dromad ? "Welcome, =player.species=. What do you desire?" : "Come. Browse my wares, =player.formalAddressTerm=.";
                string reply = dromad ? generate.Target == coda ? "Live and drink." : null : "Live and drink, =pronouns.formalAddressTerm=.";
                Check(chinese ? HasChinese(merchantGreeting.Intro) && (reply == null ? merchantGreeting.Reply == null : HasChinese(merchantGreeting.Reply))
                    : merchantGreeting.Intro == intro && merchantGreeting.Reply == reply,
                    "A native merchant branch lost the greeting or the stock farewell: " + merchantGreeting.Intro + " / " + merchantGreeting.Reply);
                string rendered = GameText.VariableReplace(merchantGreeting.Intro, actor);
                Check(!rendered.Contains("=player.") && (chinese ? HasChinese(rendered) : !HasChinese(rendered)),
                    "The actual merchant template did not render its player argument: " + rendered);
            }
            VerifyCodaMayorGreeting(chinese, game, make, fixture);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            factory.SetValue(null, saved);
            PronounSet.DefaultPlayer = playerPronouns;
            merchantGreeting = default;
        }
        Console.WriteLine("Village merchants: ordinary and Coda generators, Dromad and other greetings, farewell, title and merchant role.");
    }

    private static (string Path, string Raw)[] itemQuestPicks;

    private static void CaptureSpecificItemQuestPicks() => itemQuestPicks = campfireSpicePicks.ToArray();

    private static void VerifySpecificItemFabrication(bool chinese, XRLGame game, Func<string, GameObject> make,
        Func<ConversationXMLBlueprint, IEnumerable<ConversationXMLBlueprint>> nodes, string directory)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.specific-item-fixture");
        var expander = AccessTools.DeclaredMethod(typeof(HistoricStringExpander), "InternalExpandQuery");
        var conversation = AccessTools.DeclaredMethod(typeof(FindASpecificItemDynamicQuestTemplate_FabricateQuestGiver),
            nameof(FindASpecificItemDynamicQuestTemplate_FabricateQuestGiver.addQuestConversationToGiver));
        fixture.Patch(expander, transpiler: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(TraceCampfireSpiceChoices)));
        fixture.Patch(conversation, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(CaptureSpecificItemQuestPicks)));
        var previous = villageQuestFixtureItem;
        try
        {
            string itemName = chinese ? "石筹" : "stone token";
            string giverName = chinese ? "守村人" : "keeper";
            string goal = chinese ? "岚湾" : "Mist Bay";
            var item = villageQuestFixtureItem = make("{{Y|" + itemName + "}}");
            var zone = new Zone(8, 8);
            var resident = make(chinese ? "花枝" : "Blossom");
            resident.Physics = new Physics { ParentObject = resident, _CurrentCell = zone.GetCell(1, 2) };
            zone.GetCell(1, 2).Objects.Add(resident);
            using var output = new StreamWriter(Path.Combine(directory, "harmony-specific-item-quests-" + (chinese ? "zh" : "en") + ".jsonl"));
            var stories = Enum.GetValues(typeof(QuestStoryType_FindASpecificItem)).Cast<QuestStoryType_FindASpecificItem>().ToArray();
            Check(stories.SequenceEqual(new[] { QuestStoryType_FindASpecificItem.SacredItem, QuestStoryType_FindASpecificItem.PersonalFavor }),
                "The stock quest now generates a different set of stories.");
            foreach (var story in stories.Append((QuestStoryType_FindASpecificItem)(-1)))
                for (int seed = 0; seed < (Enum.IsDefined(typeof(QuestStoryType_FindASpecificItem), story) ? 64 : 1); seed++)
                {
                    bool fallback = !Enum.IsDefined(typeof(QuestStoryType_FindASpecificItem), story);
                    HistoricStringExpander.nullHistory = new History(0, new Random(seed + 61));
                    game.sultanHistory = HistoricStringExpander.nullHistory;
                    Stat.Rand = new Random(seed + 72);
                    Stat.Rnd = new Random(seed + 73);
                    Stat.Rnd4 = new Random(seed + 74);
                    var giver = make(giverName);
                    giver.GetBlueprint().xTags = new Dictionary<string, Dictionary<string, string>> {
                        ["TextFragments"] = new Dictionary<string, string> { ["GuestActivity"] = chinese ? "喝茶,修理水井" : "drinking tea,repairing wells" },
                    };
                    giver.Brain = new Brain { ParentObject = giver, Wanders = true, WandersRandomly = true };
                    var blueprint = new ConversationXMLBlueprint { Name = "Conversation" };
                    ConversationsAPI.AddStart(blueprint, "Begin.");
                    giver.AddPart(new ConversationScript { ParentObject = giver, Blueprint = blueprint }, DoRegistration: false);
                    var source = new FindASpecificItemDynamicQuestTemplate_FabricateQuestGiver {
                        QST = story, questContext = new VillageQuestContextFixture {
                            SacredNames = chinese ? new List<string> { "晨星", "河灵" } : new List<string> { "the Morning Star", "the River Spirit" },
                        },
                        deliveryTarget = new DynamicQuestDeliveryTarget { displayName = goal, secretId = "fixture-item-map" },
                        deliveryItemID = "fixture-shrine",
                    };
                    AccessTools.Field(typeof(ZoneBuilderSandbox), "zone").SetValue(source, zone);
                    campfireSpicePicks.Clear();
                    itemQuestPicks = null;
                    var result = source.fabricateFindASpecificItemQuest(giver, "fixture-shrine");
                    Check(itemQuestPicks != null && DynamicQuestsGameState.Instance.Quests[result.ID] == result
                        && giver.GetStringProperty("GivesDynamicQuest") == result.ID
                        && result.StepsByID.Keys.SequenceEqual(new[] { "a_locate", "b_return" })
                        && result.StepsByID.Values.All(step => step.XP == 100 && !step.Finished),
                        "The original specific-item quest changed its registration, steps or XP.");
                    var records = nodes(blueprint).ToArray();
                    var intro = records.First(node => node.Name == "Node").GetChild("Text").Text;
                    var locate = result.StepsByID["a_locate"];
                    var bring = result.StepsByID["b_return"];
                    Check(records.Any(node => node["RevealMapNote"] == "fixture-item-map")
                        && records.Any(node => node["IfHaveItemWithID"] == "fixture-shrine")
                        && records.Any(node => node["IfHaveItemWithID"] == "!fixture-shrine")
                        && (fallback ? intro == "ERROR: Unknown quest story type" : intro.Contains(itemName) && intro.Contains(goal))
                        && locate.Text.Contains(goal) && bring.Text.Contains(giverName)
                        && locate.Name.Contains(itemName, StringComparison.OrdinalIgnoreCase),
                        "The original specific-item quest missed its place, item, giver or inventory conditions.");
                    output.WriteLine(JsonConvert.SerializeObject(new {
                        story = fallback ? "default-fallback" : story.ToString(), seed, title = result.Name, sanctity = source.sanctityOfSacredThing,
                        locateName = locate.Name, locateText = locate.Text, returnName = bring.Name, returnText = bring.Text, intro,
                        world = Stat.Rnd.Next(), choice = Stat.Rand.Next(), domain = Stat.Rnd4.Next(),
                        history = HistoricStringExpander.nullHistory.r.Next(),
                        picks = itemQuestPicks.Select(pick => new { path = pick.Path, raw = pick.Raw }),
                    }));
                }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            campfireSpicePicks.Clear();
            itemQuestPicks = null;
            villageQuestFixtureItem = previous;
        }
        Console.WriteLine("Village specific-item quests: 128 original quest builds with native titles, steps, inventory gates and narrative receipts.");
    }

    private static (GameObject Giver, JournalMapNote Target, JournalMapNote Landmark, string Path) siteQuestFixture;

    private static bool SupplySiteTarget(Zone z, int min, int max, Predicate<Location2D> isValid, ref List<JournalMapNote> __result)
    {
        Check(z == siteQuestFixture.Giver.CurrentZone && min == 12 && max == 18 && isValid != null,
            "The original site generator changed its initial map-note search.");
        __result = new List<JournalMapNote> { siteQuestFixture.Target };
        return false;
    }

    private static bool SupplySitePath(Location2D landmarkLocation, out string pathType, out string directionToDestination,
        out string directionFromLandmark, Predicate<Location2D> isValid, ref GeneratedLocationInfo __result)
    {
        Check(landmarkLocation == siteQuestFixture.Target.ResolvedLocation && isValid != null,
            "The original path search changed its location or gate.");
        pathType = siteQuestFixture.Path;
        directionToDestination = "s";
        directionFromLandmark = "n";
        __result = new GeneratedLocationInfo { secretID = siteQuestFixture.Landmark.ID };
        return false;
    }

    private static bool SupplySiteLandmark(string secretId, ref JournalMapNote __result)
    {
        Check(secretId == siteQuestFixture.Landmark.ID, "The original path retrieved a different landmark.");
        __result = siteQuestFixture.Landmark;
        return false;
    }

    private static void VerifySpecificSiteFabrication(bool chinese, XRLGame game, Func<string, GameObject> make,
        Func<ConversationXMLBlueprint, IEnumerable<ConversationXMLBlueprint>> nodes, string directory)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.find-site-fixture");
        void Hook(Type host, string original, string prefix, params Type[] parameters)
            => fixture.Patch(AccessTools.DeclaredMethod(host, original, parameters),
                prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), prefix)));
        var priorLog = stepOutput.ToArray();
        var priorPopup = lastPopup;
        bool hadWorld = game.ObjectGameState.TryGetValue("JoppaWorldInfo", out var priorWorld);
        try
        {
            game.ObjectGameState["JoppaWorldInfo"] = Blank<WorldInfo>();
            Hook(typeof(JournalAPI), nameof(JournalAPI.GetUnrevealedMapNotesWithinZoneRadiusN), nameof(SupplySiteTarget),
                typeof(Zone), typeof(int), typeof(int), typeof(Predicate<Location2D>));
            var byRefString = typeof(string).MakeByRefType();
            Hook(typeof(WorldInfo), nameof(WorldInfo.FindLocationAlongPathFromLandmark), nameof(SupplySitePath),
                typeof(Location2D), byRefString, byRefString, byRefString, typeof(Predicate<Location2D>));
            Hook(typeof(JournalAPI), nameof(JournalAPI.GetMapNote), nameof(SupplySiteLandmark), typeof(string));
            var zone = new Zone(8, 8) { ZoneID = "JoppaWorld.11.12.1.1.10" };
            string targetName = chinese ? "雾湾" : "Mist Bay";
            string landmarkName = chinese ? "石堤" : "Stone Causeway";
            string villageName = chinese ? "青苇村" : "Reedmere";
            using var output = new StreamWriter(Path.Combine(directory, "harmony-find-site-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (var story in new[] { QuestStoryType_FindASite.Travelers, QuestStoryType_FindASite.Records })
                foreach (string path in new[] { "road", "river" })
                {
                    HistoricStringExpander.nullHistory = new History(0, new Random(619));
                    game.sultanHistory = new History(0, new Random(621));
                    Stat.Rnd = new Random(622);
                    Stat.Rand = new Random(623);
                    Stat.Rnd4 = new Random(624);
                    var giver = make(chinese ? "守村人" : "keeper");
                    giver.GetBlueprint().xTags = new Dictionary<string, Dictionary<string, string>> {
                        ["TextFragments"] = new Dictionary<string, string> {
                            ["GuestActivity"] = chinese ? "喝茶,修理水井" : "drinking tea,repairing wells",
                        },
                    };
                    giver.Physics = new Physics { ParentObject = giver, _CurrentCell = zone.GetCell(1, 1) };
                    var conversation = new ConversationXMLBlueprint { Name = "Conversation" };
                    ConversationsAPI.AddStart(conversation, "Begin.");
                    giver.AddPart(new ConversationScript { ParentObject = giver, Blueprint = conversation }, DoRegistration: false);
                    var target = new JournalMapNote { ID = "find-site-target", ZoneID = "JoppaWorld.17.12.1.1.10", Text = "{{Y|" + targetName + "}}" };
                    var landmark = new JournalMapNote { ID = "find-site-landmark", ZoneID = "JoppaWorld.17.16.1.1.10", Text = "{{G|" + landmarkName + "}}" };
                    siteQuestFixture = (giver, target, landmark, path);
                    var source = new FindASpecificSiteDynamicQuestTemplate_FabricateQuestGiver {
                        QST = story, questContext = new VillageQuestContextFixture {
                            OriginZone = villageName,
                            SacredNames = new List<string> { chinese ? "晨星" : "the Morning Star" },
                        },
                    };
                    AccessTools.Field(typeof(ZoneBuilderSandbox), "zone").SetValue(source, zone);
                    var quest = source.fabricateFindASpecificSiteQuest(giver);
                    var locate = quest.StepsByID["a_locate"];
                    var back = quest.StepsByID["b_return"];
                    var records = nodes(conversation).ToArray();
                    Check(quest.Manager is FindASiteDynamicQuestManager && DynamicQuestsGameState.Instance.Quests[quest.ID] == quest
                        && giver.GetStringProperty("GivesDynamicQuest") == quest.ID && records.Any(node => node["RevealMapNote"] == landmark.ID)
                        && records.Any(node => node["IfNotHaveMapNote"] == target.ID) && records.Any(node => node["IfHaveMapNote"] == target.ID)
                        && quest.StepsByID.Keys.SequenceEqual(new[] { "a_locate", "b_return" })
                        && quest.StepsByID.Values.All(step => step.XP == 100 && !step.Finished),
                        "Stock find-site quest identity, notes, state or XP changed.");
                    string route = chinese ? path == "road" ? "道路" : "河流" : path;
                    Check(quest.Name == targetName && locate.Name == (chinese ? "寻找" : "Find ") + targetName
                        && back.Name == (chinese ? "返回" : "Return to ") + villageName
                        && locate.Text.Contains(route) && locate.Text.Contains(targetName) && locate.Text.Contains(landmarkName)
                        && back.Text.Contains(villageName) && back.Text.Contains(giver.Render.DisplayName),
                        "The original site generator lost its title, step labels or route: " + quest.Name + " / " + locate.Text);
                    var notices = new Dictionary<string, string>();
                    void Popup(string key, Action show, string label, bool log = false)
                    {
                        lastPopup = null;
                        stepOutput.Clear();
                        show();
                        string text = log ? stepOutput.Single(row => row.Channel == "log").Message : lastPopup;
                        Check(text != null && text.Contains(quest.Name) && text.Contains(label),
                            "The native quest notification did not consume the generated title and step: " + key);
                        notices.Add(key, text);
                    }
                    Popup("start", () => game.PopupStartQuest(quest), quest.Name);
                    Popup("finish", () => game.PopupFinishQuest(quest), quest.Name);
                    Popup("fail", () => game.PopupFailQuest(quest), quest.Name);
                    foreach (var step in new[] { locate, back })
                    {
                        Popup(step.ID + "-finish", () => game.PopupFinishQuestStep(quest, step), step.Name, log: true);
                        Popup(step.ID + "-fail", () => game.PopupFailQuestStep(quest, step), step.Name);
                    }
                    output.WriteLine(JsonConvert.SerializeObject(new {
                        story = story.ToString(), path, title = quest.Name, locate = locate.Name, back = back.Name,
                        instructions = locate.Text, returnText = back.Text, target = target.ZoneID, landmark = landmark.ZoneID,
                        world = Stat.Rnd.Next(), choice = Stat.Rand.Next(), spice = HistoricStringExpander.nullHistory.r.Next(),
                        notices,
                    }));
                }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            if (hadWorld)
                game.ObjectGameState["JoppaWorldInfo"] = priorWorld;
            else
                game.ObjectGameState.Remove("JoppaWorldInfo");
            siteQuestFixture = default;
            stepOutput.Clear();
            stepOutput.AddRange(priorLog);
            lastPopup = priorPopup;
        }
        Console.WriteLine("Village find-site quests: original generator, both paths, map-note gates, names and seven native quest notices.");
    }

    private static void VerifyVillageQuestDisplays(bool chinese, string gameData, string workshop, string auditDirectory, string bundle)
    {
        const string scope = "HallelujahJeff.QudZh.VillageQuest";
        const string context = "InteractWithAnObjectDynamicQuestTemplate ";
        const string key = "=verb|title= =item.the.basename|strip|titleCaseWithArticle=";
        var patch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.VillageQuestDisplayPatch");
        if (patch == null)
            return;
        var builderType = typeof(InteractWithAnObjectDynamicQuestTemplate_FabricateQuestGiver);
        foreach (var (method, local, count) in new[] { ("fabricateInteractWithAnObjectQuest", "Plan", 1), ("addQuestConversationToGiver", "RenderIntro", 3) })
            Check(PatchProcessor.GetCurrentInstructions(AccessTools.Method(builderType, method))
                .Count(op => op.Calls(AccessTools.Method(patch, local))) == count, "Missing village quest display bindings in " + method);
        var oldCore = XRLCore.Core;
        var seeds = (Stat.Rnd, Stat.Rand, Stat.Rnd4);
        var oldNull = HistoricStringExpander.nullHistory;
        var oldGenders = Gender.Genders;
        var core = Blank<XRLCore>();
        var game = Blank<XRLGame>();
        game.ObjectGameState = new Dictionary<string, object>();
        game.StringGameState = new Dictionary<string, string>();
        game.BooleanGameState = new Dictionary<string, bool>();
        game.Quests = new StringMap<Quest>();
        game.RegisteredEvents = EventRegistry.Get();
        game.ZoneManager = Blank<ZoneManager>();
        game.Player = new GamePlayer();
        core.Game = game;
        var fixture = new Harmony("hallelujahjeff.qud.zh.village-quest.fixture");
        var cache = AccessTools.Method(typeof(ZoneManager), nameof(ZoneManager.peekCachedObject));
        var find = AccessTools.Method(typeof(QuestPreviewProbe), nameof(VillageQuestFixtureCache));
        var journal = AccessTools.Method(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment));
        var capture = AccessTools.Method(typeof(QuestPreviewProbe), nameof(VillageQuestFixtureJournal));
        var sound = AccessTools.Method(typeof(SoundManager), nameof(SoundManager.PlayUISound));
        var skipSound = AccessTools.Method(typeof(QuestPreviewProbe), "SkipConsumedUi");
        var encounter = AccessTools.Method(typeof(EncountersAPI), nameof(EncountersAPI.GetAnObject), new[] { typeof(Predicate<GameObjectBlueprint>) });
        var candidate = AccessTools.Method(typeof(QuestPreviewProbe), nameof(VillageQuestFixtureCandidate));
        fixture.Patch(cache, prefix: new HarmonyMethod(find));
        fixture.Patch(journal, prefix: new HarmonyMethod(capture));
        fixture.Patch(sound, prefix: new HarmonyMethod(skipSound));
        fixture.Patch(encounter, prefix: new HarmonyMethod(candidate));
        var frames = (StringMap<string>)AccessTools.Method(typeof(StringsLoader), "ContextStrings").Invoke(null, new object[] { scope });
        var intros = frames.Where(pair => pair.Key.Contains("=spice:")).ToArray();
        GameObject Object(string name)
        {
            var result = new GameObject { Render = new Render { DisplayName = name }, GenderName = "neuter" };
            var blueprint = new GameObjectBlueprint { Name = name, Tags = new Dictionary<string, string>() };
            AccessTools.Field(typeof(GameObjectBlueprint), "_Proper").SetValue(blueprint, false);
            result.SetBlueprint(blueprint);
            GC.SuppressFinalize(result);
            return result;
        }
        IEnumerable<ConversationXMLBlueprint> Nodes(ConversationXMLBlueprint node)
        {
            yield return node;
            if (node.Children != null)
                foreach (var child in node.Children.SelectMany(Nodes))
                    yield return child;
        }
        try
        {
            XRLCore.Core = core;
            VerifyVillageContextText(chinese);
            Gender.Genders = new StringMap<Gender> { ["neuter"] = new Gender("neuter", _Subjective: "it", _Objective: "it", _PossessiveAdjective: "its") };
            game.Player._Body = Object(chinese ? "旅人" : "Traveler");
            var standalone = Blank<ModInfo>();
            standalone.ID = "hallelujahjeff_qud_zh_harmony_preview";
            WithProbeStringLayer(chinese, () => new[] { Path.Combine(bundle, "QudZhBase.Strings.zh.xml") },
                () =>
                {
                    VerifySiteAndItemIntroductions(chinese, game, Object, Nodes);
                    VerifySpecificItemFabrication(chinese, game, Object, Nodes, auditDirectory);
                    VerifySpecificSiteFabrication(chinese, game, Object, Nodes, auditDirectory);
                    VerifyVillageMerchantGreetings(chinese, game, Object);
                }, standalone, standaloneOnly: true);
            VerifyThahCommentaryAndTitles(chinese, game);
            var item = villageQuestFixtureItem = Object(chinese ? "{{Y|祭坛}}〔本轮〕" : "{{Y|altar}}");
            foreach (var (verb, rendered) in new[] {
                ("pray at", "在祭坛前祈祷"), ("desecrate", "亵渎祭坛"), ("cook at", "在祭坛处做饭"),
                ("drink from", "从祭坛里喝一口"), ("enter", "进入祭坛"), ("open", "打开祭坛"), ("close", "关上祭坛"),
                ("put something in", "往祭坛里放一样东西"), ("put something on", "在祭坛上放一样东西"),
                ("sit on", "坐到祭坛上"), ("sleep in", "在祭坛里睡一觉"), ("sleep on", "在祭坛上睡一觉"),
                ("smoke from", "用祭坛抽一口烟"), ("睡到自然醒", "在祭坛里睡一觉"), ("authored action", "authored action 祭坛"),
            })
            {
                string displayed = Strings._T(context + "locate step name", key).SetArgument("verb", verb).SetArgument("item", item).ToString();
                Check(chinese ? displayed == rendered + StatusMark : displayed.Contains("altar", StringComparison.OrdinalIgnoreCase)
                    && !displayed.Contains(StatusMark), "Wrong original quest verb and object rendering: " + displayed);
            }
            (Quest Quest, string[] Dialog, string Plan, int Random, int World, int History) Fabricate(
                QuestStoryType_InteractWithAnObject story, string verb, int seed = 0, string eventID = null)
            {
                HistoricStringExpander.nullHistory = new History(0, new Random(7));
                game.sultanHistory = new History(0, new Random(11));
                Stat.Rnd = new Random(13 + seed);
                Stat.Rand = new Random(17 + seed);
                Stat.Rnd4 = new Random(19);
                item.SetStringProperty("QuestVerb", verb);
                eventID ??= verb == "desecrate" ? "Desecrated" : "Activated";
                item.SetStringProperty("QuestEvent", eventID);
                var giver = Object(chinese ? "守庙人" : "keeper");
                var conversation = new ConversationXMLBlueprint { Name = "Conversation" };
                ConversationsAPI.AddStart(conversation, "Begin.");
                giver.AddPart(new ConversationScript { Blueprint = conversation }, DoRegistration: false);
                var source = new InteractWithAnObjectDynamicQuestTemplate_FabricateQuestGiver
                {
                    QST = story, questContext = new VillageQuestContextFixture(),
                    deliveryTarget = new DynamicQuestDeliveryTarget { displayName = chinese ? "苇泽" : "Reed Marsh", secretId = "fixture-map" },
                };
                var result = source.fabricateInteractWithAnObjectQuest(giver, "fixture-shrine");
                Check(DynamicQuestsGameState.Instance.Quests[result.ID] == result && giver.GetStringProperty("GivesDynamicQuest") == result.ID
                    && item.GetStringProperty("QuestVerb") == verb && item.GetStringProperty("QuestEvent") == eventID
                    && result.StepsByID.Keys.SequenceEqual(new[] { "a_use", "b_return" })
                    && result.StepsByID.Values.All(step => step.XP == 100 && !step.Finished), "Stock dynamic quest identity, state or XP changed.");
                var all = Nodes(conversation).ToArray();
                Check(all.Any(node => node["RevealMapNote"] == "fixture-map")
                    && all.Any(node => node["IfFinishedQuestStep"] == result.ID + "~a_use")
                    && all.Any(node => node["IfNotFinishedQuestStep"] == result.ID + "~a_use"), "Stock quest dialogue gates changed.");
                return (result, all.Select(node => node.Text).Where(text => !string.IsNullOrEmpty(text)).ToArray(),
                    source.plan, Stat.Rand.Next(), Stat.Rnd.Next(), HistoricStringExpander.nullHistory.r.Next());
            }
            foreach (var (story, verb, pick, completed) in new[] {
                (QuestStoryType_InteractWithAnObject.HolyItem, "pray at", "在祭坛前祈祷", "在祭坛前祈祷过"),
                (QuestStoryType_InteractWithAnObject.HolyItem, "desecrate", "亵渎祭坛", "亵渎了祭坛"),
                (QuestStoryType_InteractWithAnObject.StrangePlan, "drink from", "从祭坛里喝一口", "从祭坛里喝了一口"),
            })
            {
                foreach (var frame in intros)
                    frames.Remove(frame.Key);
                var stock = Fabricate(story, verb);
                foreach (var frame in intros)
                    frames[frame.Key] = frame.Value;
                var localized = Fabricate(story, verb);
                Check((stock.Random, stock.World, stock.History) == (localized.Random, localized.World, localized.History),
                    "Replaying an introduction advanced the stock RNG.");
                Check(chinese ? localized.Quest.StepsByID["a_use"].Name == pick + StatusMark
                    && localized.Quest.StepsByID["a_use"].Text == "前往苇泽，" + pick + "。" + StatusMark
                    && localized.Quest.StepsByID["b_return"].Name == "返回青苇村" + StatusMark
                    && localized.Quest.StepsByID["b_return"].Text == "返回青苇村，向守庙人汇报。" + StatusMark
                    && localized.Dialog.Any(text => text.EndsWith(StatusMark) && text.Length > 50 && text.Contains("苇泽") && !text.Contains("〔本轮〕"))
                    && localized.Dialog.Any(text => text.StartsWith("好，我会", StringComparison.Ordinal) && text.Contains(pick))
                    && localized.Dialog.Contains("我已经" + completed + "。" + StatusMark)
                    && localized.Dialog.Any(text => text.StartsWith("我还没", StringComparison.Ordinal) && text.Contains(pick))
                    && localized.Plan.All(ch => ch > 127)
                    : localized.Quest.StepsByID["a_use"].Name == stock.Quest.StepsByID["a_use"].Name
                    && localized.Dialog.SequenceEqual(stock.Dialog) && localized.Plan == stock.Plan, "Wrong quest dialogue or fallback: " + string.Join(" / ", localized.Dialog));
                game.Quests[localized.Quest.ID] = localized.Quest;
                localized.Quest.StepsByID["a_use"].Awarded = true;
                var entry = new InteractWithAnObjectDynamicQuestManager.QuestEntry
                {
                    itemID = "fixture-shrine", questID = localized.Quest.ID, questStepID = "a_use", verb = verb,
                };
                var manager = new InteractWithAnObjectDynamicQuestManager.System
                {
                    quests = new List<InteractWithAnObjectDynamicQuestManager.QuestEntry> { entry },
                };
                villageQuestJournal = new List<(string, string, string)>();
                manager.FinishEntry(entry, item);
                var record = villageQuestJournal.Single();
                Check(manager.quests.Count == 0 && localized.Quest.StepsByID["a_use"].Finished
                    && !localized.Quest.StepsByID["b_return"].Finished && entry.verb == verb,
                    "The original finish flow did not update the objective and remove its trigger.");
                Check(chinese ? Markup.Strip(record.Text) == "你" + completed + "。" + StatusMark && !record.Text.Contains("〔本轮〕")
                    && record.Text.EndsWith(StatusMark) && record.Mural.Contains("未知之地") && record.Mural.EndsWith(StatusMark)
                    && record.Gospel.Contains("鲜为人知")
                    : record.Text.Contains("altar") && record.Mural.Contains("the fabled contraption")
                    && record.Gospel.Contains("visiting an obscure"),
                    "Wrong accomplishment, mural, or gospel text: " + record);
            }
            var titleForms = new HashSet<string>();
            for (int seed = 0; seed < 16 && titleForms.Count < 3; seed++)
            {
                var result = Fabricate(QuestStoryType_InteractWithAnObject.StrangePlan, "open", seed);
                string title = result.Quest.Name;
                Check(!chinese || title.EndsWith(StatusMark) && !title.Contains("〔本轮〕"), "Wrong quest title markers: " + title);
                titleForms.Add(title.Contains(chinese ? "的古怪" : " Strange ") ? "Plan"
                    : title.Contains(chinese ? "打开" : "Open", StringComparison.OrdinalIgnoreCase) ? "Action" : "Item");
            }
            Check(titleForms.SetEquals(new[] { "Plan", "Action", "Item" }), "Not all three original quest title branches ran.");
            var furniture = XElement.Load(Path.Combine(gameData, "ObjectBlueprints", "Furniture.xml")).Elements("object")
                .ToDictionary(node => (string)node.Attribute("Name"));
            string objectsPath = Path.Combine(bundle, "QudZhBase.Objects.xml");
            var overlay = XElement.Load(objectsPath).Elements("object")
                .ToDictionary(node => (string)node.Attribute("Name"));
            string Tag(Dictionary<string, XElement> source, string name, string key)
            {
                if (!source.TryGetValue(name, out var node))
                    return null;
                string value = (string)node.Elements("tag").SingleOrDefault(tag => (string)tag.Attribute("Name") == key)?.Attribute("Value");
                string parent = (string)node.Attribute("Inherits");
                return value ?? (parent == null ? null : Tag(source, parent, key));
            }
            string Display(Dictionary<string, XElement> source, string name) => (string)source[name].Elements("part")
                .Single(part => (string)part.Attribute("Name") == "Render").Attribute("DisplayName");
            const string actionScope = "QudL10n.RightPanelLog.VillageQuestAction";
            var audit = new List<string> { "Site,RawVerb,LoadedVerb,Event,Step,Completed" };
            string GetAction(string stock, string label, bool completed)
            {
                Check(Strings.TryGetString(completed ? actionScope + ".Completed" : actionScope, stock, out string frame), "Missing native action: " + stock);
                return frame.Replace("=target=", label);
            }
            (string Step, string Completed) VerifyAction(string site, string stock, string verb, string eventID, string label, bool legacy = true)
            {
                var story = site.StartsWith("PANEL-VILLAGE-VERB-", StringComparison.Ordinal)
                    ? QuestStoryType_InteractWithAnObject.StrangePlan : QuestStoryType_InteractWithAnObject.HolyItem;
                var result = Fabricate(story, verb, eventID: eventID);
                var step = result.Quest.StepsByID["a_use"];
                string completed;
                if (chinese)
                {
                    string action = GetAction(stock, label, completed: false);
                    completed = "我已经" + GetAction(stock, label, completed: true) + "。" + StatusMark;
                    Check(step.Name == action + StatusMark && step.Text == "前往苇泽，" + action + "。" + StatusMark
                        && result.Dialog.Contains("好，我会按你的吩咐，" + action + "。" + StatusMark)
                        && result.Dialog.Contains(completed)
                        && result.Dialog.Contains("我还没" + action + "。" + StatusMark), "Wrong sourced Chinese quest rendering: " + site);
                }
                else
                {
                    string expected = key.StartReplace().SetArgument("verb", stock).SetArgument("item", item).ToString();
                    completed = "I've =verb.pastTense= =item.the.basename|strip=.".StartReplace()
                        .SetArgument("verb", stock).SetArgument("item", item).ToString();
                    Check(step.Name == expected && step.Text.Contains(label, StringComparison.OrdinalIgnoreCase)
                        && result.Dialog.Contains(completed), "Wrong stock English quest rendering: " + site);
                }
                string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
                if (legacy)
                    audit.Add(string.Join(",", new[] { site, stock, verb, eventID, step.Name, completed }.Select(Csv)));
                return (step.Name, completed);
            }
            var contextFixture = new VillageQuestContextFixture { villageSnapshot = new HistoricEntitySnapshot() };
            contextFixture.villageSnapshot.setProperty("techTier", "8");
            var furnitureSources = furniture.Where(pair => pair.Value.Elements("tag")
                .Any(tag => (string)tag.Attribute("Name") == "QuestableVerb")).Select(pair => pair.Key).ToHashSet();
            var loaded = LoadConfiguredNotices(chinese, gameData, objectsPath, furnitureSources);
            using var verbReceipts = new StreamWriter(Path.Combine(auditDirectory, "harmony-village-verb-sources-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (string blueprint in furnitureSources)
            {
                var stock = Tag(furniture, blueprint, "QuestableVerb").Split(',');
                var events = Tag(furniture, blueprint, "QuestableEvent").Split(',');
                var tags = loaded[blueprint].NamedNodes("tag").ToDictionary(row => row.Key, row => row.Value.GetAttribute("Value") ?? "");
                var shown = tags["QuestableVerb"].Split(',');
                Check(stock.Length == events.Length && stock.Length == shown.Length && tags["QuestableEvent"] == string.Join(",", events)
                    && tags["QuestableVerb"] == (chinese ? Tag(overlay, blueprint, "QuestableVerb") : string.Join(",", stock)),
                    "Mismatched native furniture verb and event slots: " + blueprint);
                string actual = blueprint switch { "BaseBed" => "Bed", "BaseChair" => "Chair", "Vessel" => "Vase", _ => blueprint };
                string label = Display(chinese ? overlay : furniture, actual);
                foreach (bool generic in new[] { true, false })
                {
                    var seen = new HashSet<int>();
                    for (int seed = 0; seed < 24 && seen.Count < stock.Length; seed++)
                    {
                        item = villageQuestFixtureItem = Object("{{Y|" + label + "}}");
                        item.GetBlueprint().Tags = tags;
                        Stat.Rand = new Random(17 + seed);
                        Stat.Rnd = new Random(13 + seed);
                        var selected = generic ? contextFixture.getQuestGenericRemoteInteractable() : contextFixture.getQuestRemoteInteractable();
                        bool neverStack = item.GetStringProperty("NeverStack") == "1";
                        bool questItem = item.GetIntProperty("QuestItem") == 1;
                        Check(selected == item && item.GetIntProperty("norestock") == 1 && neverStack != generic && questItem == generic,
                            "Original village selection changed its item or flags: " + blueprint);
                        string verb = item.GetStringProperty("QuestVerb");
                        string eventID = item.GetStringProperty("QuestEvent");
                        int index = Array.IndexOf(shown, verb);
                        Check(index >= 0 && eventID == events[index], "The original furniture event pair changed: " + blueprint);
                        int rng = Stat.Rnd.Next();
                        int choice = Stat.Rand.Next();
                        if (seen.Add(index))
                        {
                            var (step, completed) = VerifyAction("PANEL-VILLAGE-VERB-Furniture.xml:" + blueprint + ":" + index,
                                stock[index], verb, eventID, label, legacy: generic);
                            verbReceipts.WriteLine(JsonConvert.SerializeObject(new {
                                generic, blueprint, index, seed, raw = stock[index], verb, eventID, label, step, completed, neverStack, questItem, rng, choice,
                            }));
                        }
                    }
                    Check(seen.Count == stock.Length, "Not every native furniture slot was drawn: " + blueprint);
                }
            }
            Check(audit.Count == 27, "Expected 26 real furniture source slots.");
            const string shrineScope = "VillageDynamicQuestContext QuestVerb";
            var shrineTerms = XElement.Load(Path.Combine(workshop, "Strings.xml")).Elements("string")
                .Where(row => (string)row.Attribute("Context") == shrineScope)
                .ToDictionary(row => (string)row.Attribute("ID"), row => (string)row.Attribute("Value") ?? row.Value);
            var producer = AccessTools.Method(typeof(VillageDynamicQuestContext), nameof(VillageDynamicQuestContext.getQuestRemoteInteractable));
            var originalCode = PatchProcessor.GetOriginalInstructions(producer);
            var offsets = HallelujahJeff.QudZhWorkshopProbe.FixedNoticePatch.StockOffsets(originalCode);
            var writeProperty = AccessTools.Method(typeof(GameObject), nameof(GameObject.SetStringProperty));
            string shrine = Display(chinese ? overlay : furniture, "SultanShrine");
            item = villageQuestFixtureItem = Object("{{Y|" + shrine + "}}");
            for (int i = 0; i < originalCode.Count - 14; i++)
            {
                if (!originalCode[i].LoadsConstant(shrineScope))
                    continue;
                string stock = (string)originalCode[i + 1].operand;
                int write = originalCode.FindIndex(i + 2, 5, op => op.Calls(writeProperty));
                int eventIndex = originalCode.FindIndex(i + 2, 11, op => op.LoadsConstant("QuestEvent"));
                Check(write >= 0 && eventIndex > write, "No stock event paired with " + stock);
                string eventID = (string)originalCode[eventIndex + 1].operand;
                VerifyAction("PANEL-" + producer.MetadataToken.ToString("X8") + "-" + offsets[write].ToString("X4"),
                    stock, chinese ? shrineTerms[stock] : stock, eventID, shrine);
            }
            Check(audit.Count == 36, "Expected 26 furniture slots and 9 shrine action sources.");
            File.WriteAllLines(Path.Combine(auditDirectory, "harmony-village-actions-" + (chinese ? "zh" : "en") + ".csv"), audit);
            System.Console.WriteLine("Village quest sources: 26 furniture slots and 9 shrine action sources rendered with their stock events.");
            System.Console.WriteLine("Village furniture sources: standalone native data, both original selectors and all 26 action slots.");
            var plan = AccessTools.Method(patch, "Plan");
            foreach (var (raw, translated) in new[] {
                ("plan", "方案"), ("scheme", "图谋"), ("idea", "想法"), ("stratagem", "计策"),
                ("ploy", "计谋"), ("ruse", "诡计"), ("authored plan", "authored plan"),
            })
                Check((string)plan.Invoke(null, new object[] { raw }) == (chinese ? translated : raw), "Wrong plan label: " + raw);
            if (chinese)
            {
                string Rewrite(string value) => "=fragment|reviewZhDeferredHistory=".StartReplace().SetArgument("fragment", value).ToString();
                const string original = "<spice.instancesOf.justice.!random.capitalize>";
                string deferred = Rewrite(original);
                Check(deferred == "<spice.nativeTemplateReview.instancesOf.justice.!random.capitalize>"
                    && Rewrite(deferred) == deferred && Rewrite("<spice.community.unreviewed.!random>") == "<spice.community.unreviewed.!random>",
                    "Reviewed deferred history did not preserve its expansion or unknown fallback.");
            }
            System.Console.WriteLine($"Village quest: {(chinese ? "zh" : "en")} 15 verb forms, 7 plan labels, and all original quest and title branches.");
        }
        finally
        {
            foreach (var frame in intros)
                frames[frame.Key] = frame.Value;
            HistoricStringExpander.nullHistory = oldNull;
            Gender.Genders = oldGenders;
            (Stat.Rnd, Stat.Rand, Stat.Rnd4) = seeds;
            XRLCore.Core = oldCore;
            villageQuestFixtureItem = null;
            fixture.Unpatch(cache, find);
            fixture.Unpatch(journal, capture);
            fixture.Unpatch(sound, skipSound);
            fixture.Unpatch(encounter, candidate);
        }
    }

    private const string VillageFounderOriginal = "Founder Name Fixture";
    private const string VillageFounderDisplay = "创村人";

    private static bool UseVillageFounderName(ref string __result)
    {
        __result = VillageFounderOriginal;
        return false;
    }

    private static bool UseVillageFounderItem(ref GameObject __result)
    {
        __result = CookbookObject("Village founder item fixture", "horn");
        __result.GenderName = "neuter";
        return false;
    }

    private static void VerifyEaterUrnNameBinding(bool chinese, XRLGame game)
    {
        const string raw = "Ember Fold";
        string stateKey = "QudL10n.RightPanel.PresentedPlace." + raw;
        bool hadName = game.StringGameState.TryGetValue(stateKey, out string previousName);
        var bind = AccessTools.DeclaredMethod(typeof(EaterUrn), "WithVariables", new[] { typeof(ReplaceBuilder) });
        var factionTable = AccessTools.DeclaredField(typeof(Factions), "FactionTable");
        object previousFactions = factionTable.GetValue(null);
        var faction = new Faction { Name = "UrnFixtureFaction", DisplayName = "{{C|urn makers}}", Visible = true };
        var urn = new EaterUrn { MemorializedName = raw, Faction = faction.Name };
        string Render(string frame) => (string)bind.Invoke(urn, new object[] { frame.StartReplace() });
        try
        {
            game.StringGameState[stateKey] = "{{Y|火褶}}" + StatusMark;
            factionTable.SetValue(null, new Dictionary<string, Faction> { [faction.Name] = faction });
            string rendered = Render("=name= / =faction.FormattedName=");
            Check(rendered == (chinese ? "{{Y|火褶}}" : raw) + " / {{C|Urn makers}}"
                && urn.MemorializedName == raw && urn.Faction == faction.Name,
                "The urn changed its stored name or lost the original faction argument: " + rendered);
            urn.MemorializedName = "An authored memorial";
            urn.Faction = null;
            Check(Render("=name=") == urn.MemorializedName && urn.Faction == null,
                "The urn replaced an authored name or an absent faction.");
        }
        finally
        {
            factionTable.SetValue(null, previousFactions);
            if (hadName)
                game.StringGameState[stateKey] = previousName;
            else
                game.StringGameState.Remove(stateKey);
        }
        Console.WriteLine("Eater urn variables: displayed memorial name, unchanged stored name, faction binding and English fallback.");
    }

    private static void VerifyVillageFounderName(bool chinese, XRLGame game)
    {
        if (AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.VillageFounderNamePatch") == null)
            return;

        const string key = "QudL10n.RightPanel.PresentedPlace." + VillageFounderOriginal;
        const string village = "Founder Village Fixture";
        var fixture = new Harmony("qud.zh.village-founder.fixture");
        var oldState = (game.sultanHistory, HistoricStringExpander.nullHistory, Stat.Rnd4, Stat.Rnd, Stat.Rand);
        var oldDisplayState = (game.Player, Gender.Genders, Gender.DefaultNeuter);
        bool hadMapping = game.StringGameState.TryGetValue(key, out string oldMapping);
        try
        {
            game.Player = new GamePlayer { _Body = CookbookObject("Village founder player fixture", "traveler") };
            Gender.Genders = new StringMap<Gender> { ["neuter"] = Gender.DefaultNeuter = new Gender("neuter") };
            game.StringGameState.Remove(key);
            fixture.Patch(AccessTools.Method(typeof(MutantNameMaker), nameof(MutantNameMaker.MakeMutantName)),
                prefix: new HarmonyMethod(EndingFixture(nameof(UseVillageFounderName))));
            fixture.Patch(AccessTools.Method(typeof(EncountersAPI), nameof(EncountersAPI.GetAnItem)),
                prefix: new HarmonyMethod(EndingFixture(nameof(UseVillageFounderItem))));
            (int History, int World, int Choice) Draw(bool mapped)
            {
                Stat.Rnd4 = new Random(1);
                Stat.Rnd = new Random(73);
                Stat.Rand = new Random(62);
                var history = new History(0);
                game.sultanHistory = HistoricStringExpander.nullHistory = history;
                if (mapped)
                    game.StringGameState[key] = VillageFounderDisplay + StatusMark;
                var subject = history.CreateEntity("fixture-village", 0);
                subject.ApplyEvent(new SetEntityProperties(new Dictionary<string, string>
                {
                    ["type"] = "village", ["name"] = village, ["tier"] = "1",
                }, null));
                var entry = new BecomesKnownFor();
                subject.ApplyEvent(entry);
                var snapshot = subject.GetSnapshotAtYear(subject.lastYear);
                var placeholder = history.entities.Single(entity => entity != subject).GetCurrentSnapshot();
                string expected = mapped && chinese ? VillageFounderDisplay : VillageFounderOriginal;
                string gospel = snapshot.GetList("Gospels").Single();
                Check(gospel.Contains(expected) && placeholder.Name.Contains(expected)
                    && (!mapped || !chinese || !gospel.Contains(VillageFounderOriginal))
                    && !placeholder.Name.Contains(StatusMark) && entry.duration == 1
                    && snapshot.Name == village && snapshot.GetProperty("signatureItem") == "Village founder item fixture",
                    "The native founder arguments, village identity or item changed: " + placeholder.Name + " / " + gospel);
                return (Stat.Rnd4.Next(), Stat.Rnd.Next(), Stat.Rand.Next());
            }

            Check(Draw(false) == Draw(true), "The founder display changed a native random draw.");
            Console.WriteLine("Village founder name: native signature-item gospel and possessive placeholder, raw fallback, village identity and RNG.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            if (hadMapping)
                game.StringGameState[key] = oldMapping;
            else
                game.StringGameState.Remove(key);
            (game.Player, Gender.Genders, Gender.DefaultNeuter) = oldDisplayState;
            (game.sultanHistory, HistoricStringExpander.nullHistory, Stat.Rnd4, Stat.Rnd, Stat.Rand) = oldState;
        }
    }

    private static void VerifyReviewedSpiceFallback(bool chinese)
    {
        const int seed = 8741;
        const string urnIntro = "tombstones.urnIntroByFaction.$faction";
        var snapshot = new HistoricEntitySnapshot();
        snapshot.properties["@siteTopology1"] = "FixtureTopology";
        snapshot.properties["@siteTopology2"] = "FixtureTopology";
        var history = new History(0, new Random(seed));
        var context = new SpiceContext { Entity = snapshot, History = history };
        context.SetVariable("$domain", "FixtureRelic");
        context.SetVariable("$category", "FixtureItem");
        context.SetVariable("$spiceKey", "FixtureReputation");
        context.SetVariable("$caste", "FixtureCaste");
        context.SetVariable("$faction", "FixtureFaction");

        (string Text, int Next) Render(string path, bool review)
        {
            var random = new Random(seed);
            // With an active game, History.r always reads Stat.Rnd4 instead of its instance value.
            history.r = Stat.Rnd4 = random;
            string expression = "=spice:" + (review ? "nativeTemplateReview." : "") + path + "=";
            string value = expression.StartReplace().SetArgument("spice", context, Silent: true).ToString();
            return (value, random.Next());
        }

        var rootField = AccessTools.Field(typeof(HistoricSpice), "_root");
        var savedRoot = HistoricSpice.root;
        var savedRandom = Stat.Rnd4;
        var fixture = JObject.Parse(@"{
            'cooking': { 'ingredient': ['stock ingredient A', 'stock ingredient B'] },
            'elements': { 'FixtureRelic': { 'materials': ['stock relic A', 'stock relic B'] } },
            'itemTypes': { 'FixtureItem': { 'titles': ['stock item A', 'stock item B'] } },
            'friendOrFoe': { 'FixtureReputation': { 'reasons': ['stock reputation A', 'stock reputation B'] } },
            'tombstones': {
                'cryptPlaque': { 'FixtureCaste': { 'familyWords': ['stock plaque A', 'stock plaque B'] } },
                'fixtureUrnIntro': ['stock urn A', 'stock urn B'],
                'urnIntroByFaction': {
                    'FixtureFaction': '=spice:tombstones.fixtureUrnIntro.!random=',
                    'ReviewedFaction': '=spice:tombstones.fixtureUrnIntro.!random='
                }
            },
            'FixtureTopology': ['stock topology A', 'stock topology B'],
            'nativeTemplateReview': {
                'cooking': {
                    'ingredient': ['中文食材甲', '中文食材乙'],
                    'terrain': { 'ReviewedTerrain': {} }
                },
                'tombstones': {
                    'fixtureUrnIntro': ['中文瓮铭甲', '中文瓮铭乙'],
                    'urnIntroByFaction': {
                        'ReviewedFaction': '=spice:nativeTemplateReview.tombstones.fixtureUrnIntro.!random='
                    }
                }
            }
        }");
        try
        {
            rootField.SetValue(null, fixture);
            context.SetVariable("$terrain", "UnknownTerrain");
            var stockRandom = new Random(seed);
            int stockIndex = stockRandom.Next(0, 2);
            int stockNext = stockRandom.Next();
            foreach (var (path, label) in new[] {
                ("cooking.ingredient.!random", "stock ingredient"),
                ("elements.$domain.materials.!random", "stock relic"),
                ("itemTypes.$category.titles.!random", "stock item"),
                ("friendOrFoe.$spiceKey.reasons.!random", "stock reputation"),
                ("tombstones.cryptPlaque.$caste.familyWords.!random", "stock plaque"),
                (urnIntro, "stock urn"),
                ("entity@siteTopology1.!random", "stock topology"),
                ("entity@siteTopology2.!random", "stock topology"),
            })
            {
                var original = Render(path, review: false);
                Check(original == (label + (stockIndex == 0 ? " A" : " B"), stockNext)
                    && Render(path, review: chinese) == original,
                    "A reviewed spice path lost its native fallback value or RNG draw: " + path);
            }
            context.SetVariable("$faction", "ReviewedFaction");
            string urnText = chinese ? (stockIndex == 0 ? "中文瓮铭甲" : "中文瓮铭乙")
                : "stock urn" + (stockIndex == 0 ? " A" : " B");
            Check(Render(urnIntro, review: chinese) == (urnText, stockNext),
                "A reviewed urn faction lost its native indirect pool or original random draw.");
            context.SetVariable("$terrain", "ReviewedTerrain");
            const string ingredient = "cooking.ingredient.!random";
            var random = new Random(seed);
            int index = random.Next(0, 2);
            var expected = (chinese ? new[] { "中文食材甲", "中文食材乙" }[index] : new[] { "stock ingredient A", "stock ingredient B" }[index],
                random.Next());
            Check(Render(ingredient, review: chinese) == expected, "A known terrain did not use the active ingredient pool at the original index.");
            fixture.Remove("nativeTemplateReview");
            Check(Render(ingredient, review: chinese) == Render(ingredient, review: false),
                "A missing reviewed tree lost its original fallback.");
        }
        finally
        {
            rootField.SetValue(null, savedRoot);
            Stat.Rnd4 = savedRandom;
        }
        Console.WriteLine("Reviewed spice fallback: six original scopes, retained terrain translation and unchanged selection draws.");
    }

    private static void VerifySpiceEntityPronouns(bool chinese)
    {
        const int seed = 6813;
        var random = new Random(seed);
        var history = new History(0, random);
        var previousRandom = Stat.Rnd4;
        try
        {
            Stat.Rnd4 = random;
            var snapshot = new HistoricEntitySnapshot();
            var context = new SpiceContext { Entity = snapshot, History = history };
            string Render(string expressions)
                => expressions.StartReplace().SetArgument("spice", context, Silent: true).ToString();
            foreach (var (subject, objective, possessive, reflexive, zh) in new[] {
                ("He", "him", "his", "himself", "他/他/他的/自己"),
                ("she", "her", "her", "herself", "她/她/她的/自己"),
                ("they", "them", "their", "themselves", "此人/此人/其/自己"),
                ("ey", "em", "eir", "emself", "此人/此人/其/自己"),
                ("it", "it", "its", "itself", "它/它/它的/自己"),
                ("xe", "xem", "xyr", "xemself", "xe/xem/xyr/xemself"),
            })
            {
                snapshot.properties["subjectPronoun"] = subject;
                snapshot.properties["objectPronoun"] = objective;
                snapshot.properties["possessivePronoun"] = possessive;
                snapshot.properties["reflexivePronoun"] = reflexive;
                snapshot.properties["name"] = "he";
                string raw = string.Join("/", new[] { subject, objective, possessive, reflexive });
                string display = Render("=spice.entity:subjectPronoun=/=spice.entity:objectPronoun=/=spice.entity:possessivePronoun=/=spice.entity:reflexivePronoun=");
                Check(display == (chinese ? zh : raw) && Render("=spice.entity:name=") == "he"
                    && snapshot.properties["subjectPronoun"] == subject && snapshot.properties["possessivePronoun"] == possessive,
                    "The original entity variable changed an unrelated field, stored pronoun, or authored term: " + display);
            }
            snapshot.properties["subjectPronoun"] = "they";
            snapshot.properties["possessivePronoun"] = "their";
            string frame = chinese
                ? "=spice.entity:subjectPronoun|reviewZhChroniclePronoun=/=spice.entity:possessivePronoun|reviewZhChroniclePronoun:possessive=/=spice.entity:name="
                : "=spice.entity:subjectPronoun=/=spice.entity:possessivePronoun=/=spice.entity:name=";
            Check(Render(frame)
                == (chinese ? "他们/他们的/he" : "they/their/he"), "A reviewed chronicle filter lost its original input or leaked into the next entity property.");
            context.Entity = null;
            Check(Render("=spice.entity:objectPronoun:HER=") == (chinese ? "她" : "HER")
                && random.Next() == new Random(seed).Next(), "The original entity fallback or history RNG changed.");
        }
        finally
        {
            Stat.Rnd4 = previousRandom;
        }
        Console.WriteLine("Historical entity pronouns: native raw and reviewed variables, four grammatical roles, empty entity and unchanged snapshot and RNG.");
    }

    private static void VerifyChronicleSpice(bool chinese, string catalog, string stock, string directory)
    {
        const string mealQuery = "spice.cooking.ate.!random";
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        var patch = AccessTools.TypeByName(ns + "ChronicleSpicePatch");
        if (patch == null)
            return;
        var annal = AccessTools.Method(patch, "Annal");
        var meal = AccessTools.Method(patch, "Meal");
        var rules = (Array)AccessTools.Field(AccessTools.TypeByName(ns + "SpiceDisplayRules"), "Entries").GetValue(null);
        var bindings = rules.Cast<object>().Select(row =>
        {
            T Value<T>(string key) => (T)AccessTools.Field(row.GetType(), key).GetValue(row);
            return (Method: Value<int>("Method"), Destination: Value<int>("Destination"), Offset: Value<int>("Offset"),
                Site: Value<string>("Site"), Loc: Value<string>("Location"), Query: Value<string>("Query"), Meal: Value<bool>("Meal"));
        }).ToArray();
        Check(bindings.Count(item => item.Meal) == 9 && bindings.Count(item => !item.Meal) == 7,
            "Wrong number of bindings for annal and meal paths.");
        var stockOffsets = AccessTools.Method(AccessTools.TypeByName(ns + "FixedNoticePatch"), "StockOffsets");
        var popup = AccessTools.Method(typeof(Popup), nameof(Popup.Show));
        foreach (var group in bindings.GroupBy(row => row.Method))
        {
            var original = typeof(HistoricEvent).Module.ResolveMethod(group.Key);
            var before = PatchProcessor.GetOriginalInstructions(original);
            var offsets = (int[])stockOffsets.Invoke(null, new object[] { before });
            foreach (var rule in group)
            {
                int index = Array.IndexOf(offsets, rule.Offset);
                Check(index >= 0 && before[index].operand is MethodInfo bound && bound.MetadataToken == rule.Destination,
                    "Original spice expansion no longer matches its audit site: " + rule.Site);
            }
            var after = PatchProcessor.GetCurrentInstructions(original);
            Check(after.Count(code => code.Calls(group.First().Meal ? meal : annal)) == group.Count()
                && group.Where(rule => !rule.Meal).All(rule => after.Any(code => code.LoadsConstant(rule.Loc))),
                "Spice expansions did not remain bound at the original call sites: " + original);
            if (group.First().Meal)
            {
                var actual = Enumerable.Range(0, after.Count).Where(i => after[i].Calls(meal)).ToArray();
                foreach (var (rule, ordinal) in group.OrderBy(rule => rule.Offset).Select((rule, i) => (rule, i)))
                {
                    int originalCall = Array.IndexOf(offsets, rule.Offset);
                    int next = originalCall + 8;
                    int current = actual[ordinal];
                    Check(offsets[next] == rule.Offset + 0x10 && before[next].Calls(popup)
                        && before.Skip(originalCall + 1).Take(8).Zip(after.Skip(current + 1).Take(8),
                            (left, right) => left.opcode == right.opcode && Equals(left.operand, right.operand)).Count(same => same) == 8,
                        "A campfire output lost its original Popup.Show or defaults: " + rule.Site);
                }
            }
        }
        var regionalize = AccessTools.Method(typeof(Regionalize), nameof(Regionalize.Generate));
        var regionalCode = PatchProcessor.GetCurrentInstructions(regionalize);
        var expand = AccessTools.Method(typeof(HistoricEvent), nameof(HistoricEvent.Expand), new[] { typeof(string[]) });
        var birthCode = PatchProcessor.GetCurrentInstructions(AccessTools.Method(typeof(BornAsHeir), nameof(BornAsHeir.Generate)));
        Check(birthCode.Count(instruction => instruction.Calls(expand)) == 1 && !birthCode.Any(instruction => instruction.Calls(annal)),
            "The original heir noun was rewritten before its native word selection.");
        foreach (string query in new[] { "spice.@siteModifiers1.!random", "spice.@siteModifiers2.!random" })
        {
            Check(regionalCode.Where((instruction, index) => index > 1 && instruction.Calls(expand)
                    && regionalCode[index - 2].LoadsConstant(query)).Count() == 1,
                "A regionalization identity no longer uses its original pool: " + query);
        }

        var oldCore = XRLCore.Core;
        var oldWorld = Stat.Rnd;
        var oldChoice = Stat.Rand;
        var oldHistory = Stat.Rnd4;
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.StringGameState = new Dictionary<string, string>();
        XRLCore.Core = core;
        var history = new History(0);
        core.Game.sultanHistory = history;
        var samples = new List<string> { "LOC,Seed,Original,Displayed" };
        string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";

        (string Text, int World, int Choice, int History) Run(int seed, Func<string> action)
        {
            Stat.Rnd = new Random(seed + 500);
            Stat.Rand = new Random(seed + 1000);
            Stat.Rnd4 = new Random(seed);
            string text = action();
            return (text, Stat.Rnd.Next(), Stat.Rand.Next(), Stat.Rnd4.Next());
        }

        HistoricEntity NewEntity(string id, string element, string profession, bool isSultan = true)
        {
            var entity = history.CreateEntity(id, 0);
            entity.ApplyEvent(new SetEntityProperties(new Dictionary<string, string>
            {
                ["type"] = "sultan", ["name"] = "霜叶", ["isSultan"] = isSultan ? "true" : "false", ["@profession"] = profession,
                ["subjectPronoun"] = "he", ["objectPronoun"] = "him", ["possessivePronoun"] = "his",
                ["@era"] = "EarlySultanate", ["period"] = "1",
            }, new Dictionary<string, string> { ["@elements"] = element }));
            return entity;
        }

        try
        {
            VerifyReviewedSpiceFallback(chinese);
            VerifySpiceEntityPronouns(chinese);
            var entries = new[]
            {
                NewEntity("glass-spice", "[glass,jewels]", "glassblower"),
                NewEntity("jewels-spice", "jewels", "scribe"),
                NewEntity("travel-spice", "travel", "nomad"),
            }.Select(entity =>
            {
                var entry = new HistoricEvent { year = 0, duration = 0 };
                entry.SetEntityHistory(entity, history);
                return entry;
            }).ToArray();

            for (int seed = 0; seed < 48; seed++)
            {
                var originalMeal = Run(seed, () => HistoricStringExpander.Expand(mealQuery));
                var translatedMeal = Run(seed, () => (string)meal.Invoke(null, new object[] { new[] { mealQuery } }));
                Check(translatedMeal.Text == (chinese ? "你把这顿饭吃完了。" : "You eat the meal.")
                    && translatedMeal.History == originalMeal.History && translatedMeal.Choice == originalMeal.Choice,
                    "The meal popup changed its original draw or fallback.");

                int fixture = seed % entries.Length;
                var entry = entries[fixture];
                foreach (var rule in bindings.Where(rule => !rule.Meal))
                {
                    string[] parts = rule.Query.Contains("$element")
                        ? new[] { "spice.elements", new[] { "glass", "jewels", "travel" }[fixture], "weddingConditions.!random" }
                        : new[] { rule.Query };
                    var original = Run(seed, () => entry.Expand(parts));
                    var translated = Run(seed, () => (string)annal.Invoke(null, new object[] { entry, parts, rule.Loc }));
                    Check((translated.World, translated.Choice, translated.History) == (original.World, original.Choice, original.History),
                        "An annal expansion changed a shared random sequence: " + rule.Loc + "/" + seed);
                    Check(chinese ? translated.Text.Any(c => c >= '\u3400' && c <= '\u9fff')
                            && !translated.Text.Contains("=spice:") && !translated.Text.Contains("<undefined")
                            && !translated.Text.Split(' ').Any(word => word is "his" or "him" or "he")
                        : translated.Text == original.Text,
                        "An annal expansion has a wrong language or unresolved substitution: " + rule.Loc + "/" + seed
                        + " " + translated.Text);
                    samples.Add(rule.Loc + "," + seed + "," + Csv(original.Text) + "," + Csv(translated.Text));
                }
            }
            var fallback = Run(15, () => (string)annal.Invoke(null, new object[] { entries[0], new[] { mealQuery }, "LOC-017076" }));
            Check(fallback.Text == "You eat the meal.", "An unrelated spice query was replaced.");

            foreach (bool reigning in new[] { false, true })
            {
                var snapshot = NewEntity("abdicate-spice-" + reigning, "glass", "glassblower", reigning);
                var abdication = new Abdicate { year = 0, duration = 0 };
                abdication.SetEntityHistory(snapshot, history);
                Run(17, () => { abdication.Generate(); return ""; });
                string gospel = abdication.GetEventProperty("gospel");
                string inscription = abdication.GetEventProperty("tombInscription");
                Check((chinese ? HasChinese(gospel) && HasChinese(inscription) && inscription.EndsWith(StatusMark, StringComparison.Ordinal)
                        && inscription.Count(c => c == '〔') == 1 && !Regex.IsMatch(Markup.Strip(inscription), @"[A-Za-z]|<undefined")
                        : reigning ? gospel.Contains("counselors") && inscription.Contains("advisors")
                            : gospel.Contains("was chosen as the successor") && inscription.Contains("Kesil Face"))
                    && !gospel.Contains("=countered=") && !inscription.Contains("=countered=")
                    && abdication.GetEventProperty("tombInscriptionCategory") == (reigning ? "MeetsWithCounselors" : "CrownedSultan"),
                    "Actual abdication did not bind the reviewed phrase or changed its event branch.");
            }
            var leaf = new HistoricEvent { year = 0, duration = 0 };
            leaf.SetEntityHistory(NewEntity("revised-history-leaves", "glass", "glassblower"), history);
            VerifyRevisedHistoryLeaves(chinese, leaf.GetSnapshot(), directory);
            VerifyMarriageAndProfessionSpice(chinese, catalog, directory, (id, element, profession) =>
            {
                var entry = new HistoricEvent { year = 0, duration = 0 };
                entry.SetEntityHistory(NewEntity(id, element, profession), history);
                return entry;
            });
            VerifyAnnalWordDisplays(chinese, catalog, entries[0], directory);
            var mod = Blank<ModInfo>();
            mod.ID = "hallelujahjeff_qud_zh_harmony_preview";
            WithProbeStringLayer(chinese, () => new[] { Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml") }, () =>
            {
                VerifyEaterUrnNameBinding(chinese, core.Game);
                VerifyVillageFounderName(chinese, core.Game);
                ReplayNativeAnnalSpice(chinese, core.Game, stock, Path.GetDirectoryName(catalog), directory);
            }, mod, standaloneOnly: true);
            File.WriteAllLines(Path.Combine(directory, "harmony-chronicle-spice-" + (chinese ? "zh" : "en") + ".csv"), samples);
            System.Console.WriteLine("Annal and meal spice: 16 original call sites, 336 annal samples, 48 meals and both abdication branches.");
            System.Console.WriteLine("Campfire completion: all nine audited expansion-to-popup pairs preserved their native arguments.");
        }
        finally
        {
            Stat.Rnd = oldWorld;
            Stat.Rand = oldChoice;
            Stat.Rnd4 = oldHistory;
            XRLCore.Core = oldCore;
        }
    }

    private static readonly List<(string Path, string Raw)> annalFixedSpice = new();
    private static readonly List<(string Source, string Display)> forgeItemProjection = new();
    private static string chariotRankProjection;

    private static void TraceAnnalWord(VariableContext context, string __result)
    {
        var invocation = context.Invocation;
        string source = context.Value.ToString();
        if (invocation.Aliases == null)
            return;
        if (invocation.Aliases.TryGetValue("item", out int index) && invocation.Arguments[index] is string item && source == item)
            forgeItemProjection.Add((source, __result));
        if (invocation.Aliases.TryGetValue("professionRank", out index)
            && invocation.Arguments[index] is string rank && source == rank)
            chariotRankProjection = __result;
    }

    private static string ReadAnnalSpiceLeaf(JToken value)
    {
        string text = (string)value;
        if (value is JValue && text != null && value.Path.StartsWith("spice.", StringComparison.Ordinal))
            annalFixedSpice.Add((value.Path, text));
        return text;
    }

    private static IEnumerable<CodeInstruction> TraceAnnalSpiceChoices(IEnumerable<CodeInstruction> instructions)
    {
        var code = TraceCampfireSpiceChoices(instructions).ToList();
        var read = typeof(JToken).GetMethods(BindingFlags.Public | BindingFlags.Static).Single(method =>
            method.Name == "op_Explicit" && method.ReturnType == typeof(string)
            && method.GetParameters().Select(parameter => parameter.ParameterType).SequenceEqual(new[] { typeof(JToken) }));
        var leaves = code.Where(op => op.Calls(read)).ToArray();
        Check(leaves.Length == 2, "The original explicit spice leaf reads changed.");
        foreach (var leaf in leaves)
            leaf.operand = AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(ReadAnnalSpiceLeaf));
        return code;
    }

    private static (string Name, string Article, string Output) annalColorInput;

    private static void TraceAnnalColor(string Name, string Article, string __result) => annalColorInput = (Name, Article, __result);

    private const string WeddingResident = "annal wedding resident fixture";
    private static (string Name, bool FactionMember) weddingSpouse;
    private static bool observeWeddingSpouse;

    private static void TraceWeddingSpouse(GameObject For, string __result)
    {
        if (observeWeddingSpouse)
            weddingSpouse = (__result, For != null);
    }

    private static bool CreateWeddingResident(string Blueprint, ref GameObject __result)
    {
        if (Blueprint != WeddingResident)
            return true;
        __result = new GameObject();
        GC.SuppressFinalize(__result);
        __result.SetBlueprint(GameObjectFactory.Factory.BlueprintList.Single());
        __result.SetStringProperty("Culture", "Qudish");
        __result.SetStringProperty("Species", "human");
        __result.SetStringProperty("Gender", "male");
        return false;
    }

    private static bool DisposeWeddingResident(GameObject __instance) => __instance.Blueprint != WeddingResident;

    private static void ReplayNativeAnnalSpice(bool chinese, XRLGame game, string stock, string bundle, string directory)
    {
        var chooser = AccessTools.DeclaredMethod(typeof(HistoricStringExpander), "InternalExpandQuery");
        var fixture = new Harmony("qud.zh.annals.spice.probe");
        var prior = game.sultanHistory;
        var priorNameState = game.StringGameState;
        var factory = AccessTools.Field(typeof(GameObjectFactory), "_Factory");
        var priorFactory = factory.GetValue(null);
        var weddingFactory = new GameObjectFactory();
        var resident = new GameObjectBlueprint { Name = WeddingResident, Tags = new Dictionary<string, string>() };
        var priorColors = MarkupShaders.PickerColors;
        var priorGender = Gender.Genders;
        var factions = AccessTools.Field(typeof(Factions), "FactionTable");
        var priorFactions = factions.GetValue(null);
        var roots = (Dictionary<string, List<DataFile>>)AccessTools.Field(typeof(DataManager), "XMLFilesByRoot").GetValue(null);
        bool hadNaming = roots.TryGetValue("naming", out var priorNaming);
        var styles = new[] { "_NameStyleTable", "_NameStyleList", "_DefaultTemplateVars" }
            .Select(name => AccessTools.Field(typeof(NameStyles), name)).ToArray();
        var priorStyles = styles.Select(field => field.GetValue(null)).ToArray();
        var elements = ((JObject)HistoricSpice.root["elements"]).Properties().Select(element => element.Name)
            .OrderBy(name => name, StringComparer.Ordinal).ToArray();
        try
        {
            fixture.Patch(chooser, transpiler: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(TraceAnnalSpiceChoices)));
            fixture.Patch(AccessTools.DeclaredMethod(typeof(UpstreamLookupReplacers), nameof(UpstreamLookupReplacers.ChronicleWord)),
                postfix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(TraceAnnalWord)));
            fixture.Patch(AccessTools.DeclaredMethod(typeof(MarkupShaders), nameof(MarkupShaders.CheckInit)),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(SkipConsumedUi)));
            fixture.Patch(AccessTools.DeclaredMethod(typeof(QudHistoryHelpers), nameof(QudHistoryHelpers.Ansify)),
                postfix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(TraceAnnalColor)));
            fixture.Patch(typeof(NameMaker).GetMethods().Single(method => method.Name == nameof(NameMaker.MakeName)
                && method.ReturnType == typeof(string)), postfix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(TraceWeddingSpouse)));
            fixture.Patch(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Create), new[] { typeof(string) }),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(CreateWeddingResident)));
            fixture.Patch(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Dispose)),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(DisposeWeddingResident)));
            MarkupShaders.PickerColors = new List<SolidColor> { new("green", 'g', 'k', 'G', 'g'),
                new("red", 'r', 'k', 'R', 'r'), new("cyan", 'c', 'k', 'C', 'c') };
            using var output = new StreamWriter(Path.Combine(directory, "harmony-annal-spice-" + (chinese ? "zh" : "en") + ".jsonl"));
            var weddingChoices = new Random(114079);
            var weddingChoiceSeeds = Enumerable.Range(0, 640).Select(_ => weddingChoices.Next()).ToArray();
            void Run(string producer, HistoricEvent entry, string domain, string profession, int seed)
            {
                bool marry = entry is Marry;
                int randomSeed = marry || entry is ChallengeSultan && seed >= 128 ? unchecked(seed * 16777619) : seed;
                Stat.Rnd = new Random(randomSeed + 500);
                Stat.Rand = new Random(marry ? weddingChoiceSeeds[seed] : seed + 1000);
                int historySeed = entry is ChariotDrivesOffCliff && seed >= 512 ? unchecked(seed * 16777619 + 2000) : seed;
                Stat.Rnd4 = new Random(historySeed);
                var history = new History(0, new Random(seed + 2000));
                game.sultanHistory = history;
                const string region = "盐丘";
                const string former = "旧石村";
                const string next = "苇村";
                bool birth = entry is BornAsHeir or FoundAsBabe;
                bool roads = entry is ChariotDrivesOffCliff or FoundGuild;
                bool war = entry is BattleItem or RampageRegion;
                bool tavern = entry is LoseItemAtTavern;
                bool abdication = entry is Abdicate;
                bool bloody = entry is BloodyBattle;
                bool challenge = entry is ChallengeSultan;
                bool liberate = entry is LiberateCity;
                bool fakeDeath = entry is FakedDeath;
                bool corrupt = entry is CorruptAdministrator;
                bool inspiration = entry is InspiringExperience;
                bool sky = entry is UnderWeirdSky;
                if (marry)
                {
                    game.StringGameState = new Dictionary<string, string>();
                    weddingFactory.BlueprintList.Clear();
                    if ((seed & 8) != 0)
                        weddingFactory.BlueprintList.Add(resident);
                }
                bool reigning = (abdication || challenge || liberate || corrupt) && (seed & 2) != 0;
                bool female = (birth || roads || war || tavern || abdication || bloody || challenge || liberate || marry
                    || fakeDeath || corrupt || inspiration || sky || entry is SecretRitual or CapturedByBandits)
                    && (seed & 1) != 0;
                HistoricEntity Add(string id, string type, string name, string parentRegion = region)
                {
                    var entity = history.CreateEntity(id, 0);
                    var properties = new Dictionary<string, string>
                    {
                        ["type"] = type, ["name"] = name, ["newName"] = name, ["region"] = parentRegion, ["location"] = former,
                        ["@profession"] = profession,
                        ["@era"] = (roads || war || tavern || abdication || bloody || challenge || liberate || marry || fakeDeath || corrupt || inspiration
                            || entry is ForgeItem or SecretRitual) && (seed & 1) == 1
                            ? "LateSultanate" : "EarlySultanate",
                        ["period"] = birth ? (seed % 6 + 1).ToString()
                            : abdication || liberate ? (seed / 4 % 6 + 1).ToString() : "1",
                        ["subjectPronoun"] = female ? "she" : "he",
                        ["objectPronoun"] = female ? "her" : "him",
                        ["possessivePronoun"] = female ? "her" : "his",
                        ["reflexivePronoun"] = female ? "herself" : "himself",
                    };
                    if (marry)
                        properties["@gender"] = female ? "female" : "male";
                    if (war)
                    {
                        properties["nameRoot"] = name;
                        properties["isSultan"] = (seed & 8) == 0 ? "true" : "false";
                    }
                    if ((abdication || challenge || liberate || corrupt) && type == "sultan")
                        properties["isSultan"] = reigning ? "true" : "false";
                    if (fakeDeath && type == "sultan")
                        properties["isAlive"] = "false";
                    entity.ApplyEvent(new SetEntityProperties(properties,
                        type == "sultan" ? new Dictionary<string, string> { ["@elements"] = domain } : null));
                    return entity;
                }
                var homeRegion = Add("region", "region", region);
                HistoricEntity otherRegion = null;
                if (entry is SecretRitual or RampageRegion || roads || tavern || bloody || corrupt)
                    otherRegion = Add("region-other", "region", "苇原");
                Add("location-before", "location", former);
                var destination = Add("location-after", "location", next);
                var subject = Add("sultan", "sultan", "霜叶");
                const string heirloom = "{{Y|旅人旧徽记}}";
                bool existing = tavern && (seed & 2) != 0;
                if (tavern || bloody)
                {
                    otherRegion.ApplyEvent(new SetEntityProperties(null, new Dictionary<string, string> { ["locations"] = "芦滩" }));
                    Add("tavern-market", "location", "芦滩", "苇原");
                    Add("tavern-next", "location", "苇港", "苇原");
                    if (bloody)
                    {
                        homeRegion.ApplyEvent(new SetEntityProperties(null, new Dictionary<string, string> { ["locations"] = next }));
                        otherRegion.ApplyEvent(new SetEntityProperties(null, new Dictionary<string, string> { ["locations"] = "苇港" }));
                    }
                    if (existing || (bloody && (seed & 2) != 0))
                        subject.ApplyEvent(new SetEntityProperties(null, new Dictionary<string, string> { ["items"] = heirloom }));
                }
                if (entry is BattleItem && domain == "chance" && seed == 1)
                    Add("existing-item-root", "item", "lucky");
                if (entry is BattleItem && (seed & 2) != 0)
                    subject.ApplyEvent(new SetEntityProperties(null, new Dictionary<string, string> {
                        ["likedFactions"] = seed >= 80 ? "Seekers" : "salt",
                        ["hatedFactions"] = seed >= 80 ? "Entropic" : "reed",
                    }));
                if (entry is RampageRegion)
                {
                    if ((seed & 2) != 0)
                        subject.ApplyEvent(new SetEntityProperties(null, new Dictionary<string, string> { ["colors"] = "crimson" }));
                    if ((seed & 4) != 0)
                        subject.ApplyEvent(new SetEntityProperties(null, new Dictionary<string, string> { ["cognomen"] = "绛影" }));
                }
                if (corrupt)
                {
                    homeRegion.ApplyEvent(new SetEntityProperties(null, new Dictionary<string, string> { ["locations"] = next }));
                    otherRegion.ApplyEvent(new SetEntityProperties(null, new Dictionary<string, string> { ["locations"] = "芦滩" }));
                    Add("regional-haven", "location", "芦滩", "苇原");
                    if ((seed & 8) != 0)
                        subject.ApplyEvent(new SetEntityProperties(null, new Dictionary<string, string> { ["likedFactions"] = "Seekers" }));
                }
                if (fakeDeath && (seed & 2) != 0)
                    subject.ApplyEvent(new SetEntityProperties(null, new Dictionary<string, string> { ["colors"] = "crimson" }));
                if (challenge || liberate)
                {
                    if ((seed & 8) != 0)
                        subject.ApplyEvent(new SetEntityProperties(null, new Dictionary<string, string> {
                            ["likedFactions"] = "Seekers", ["hatedFactions"] = "Entropic",
                        }));
                    if (challenge && profession != "unknown")
                        subject.ApplyEvent(new SetEntityProperties(null, new Dictionary<string, string> { ["hatedProfessions"] = profession }));
                    if (liberate)
                    {
                        homeRegion.ApplyEvent(new SetEntityProperties(null, new Dictionary<string, string> { ["locations"] = next }));
                        if ((seed & 16) != 0)
                            subject.ApplyEvent(new SetEntityProperties(null, new Dictionary<string, string> { ["colors"] = "crimson" }));
                    }
                }
                entry.year = entry is ChariotDrivesOffCliff ? seed % 44 + 18 : challenge || corrupt || fakeDeath ? 37 : 0;
                if (challenge)
                    history.currentYear = entry.year;
                entry.SetEntityHistory(subject, history);
                campfireSpicePicks.Clear();
                annalFixedSpice.Clear();
                forgeItemProjection.Clear();
                chariotRankProjection = null;
                annalSpiceProjection = entry is BornAsHeir or BattleItem or ForgeItem or LoseItemAtTavern or Abdicate or ChallengeSultan or Marry
                    or CorruptAdministrator
                    ? new List<(string Path, string Raw)>() : null;
                annalColorInput = default;
                weddingSpouse = default;
                observeWeddingSpouse = marry;
                entry.Generate();
                observeWeddingSpouse = false;
                string display = entry.GetEventProperty("gospel");
                string tomb = entry.GetEventProperty("tombInscription");
                string forgedItem = null;
                string forgedAdjective = null;
                string forgedNoun = null;
                string forgedName = null;
                if (producer == nameof(ForgeItem))
                {
                    var relic = history.GetEntitiesBySnapDelegate(snapshot => snapshot.properties.ContainsKey("itemType"))
                        .Single().GetCurrentSnapshot();
                    forgedItem = relic.GetProperty("itemType");
                    forgedAdjective = relic.GetProperty("descriptionAdj");
                    forgedNoun = relic.GetProperty("descriptionNoun");
                    forgedName = relic.GetProperty("name");
                    string baseName = relic.GetProperty("baseName");
                    Check(display.Contains(baseName) && tomb.Contains(baseName) && forgedName.Contains(baseName)
                        && entry.addedListProperties["items"].SequenceEqual(new[] { forgedName }),
                        "The forged artifact no longer uses its recorded name in both chronicle displays.");
                    Check(chinese
                        ? forgeItemProjection.Count == 2 && forgeItemProjection.All(pick => pick.Source == forgedItem && HasChinese(pick.Display))
                            && forgeItemProjection[0].Display == forgeItemProjection[1].Display
                            && display.Contains(forgeItemProjection[0].Display) && tomb.Contains(forgeItemProjection[1].Display)
                        : forgeItemProjection.Count == 0 && display.Contains(forgedItem) && tomb.Contains(forgedItem),
                        "The original forge narration did not render the stored item: " + forgedItem);
                    foreach (string text in new[] { display, tomb })
                        Check(chinese ? HasChinese(text) && text.EndsWith(StatusMark, StringComparison.Ordinal)
                            && text.Contains("他为它取名「") && !Regex.IsMatch(Markup.Strip(text), @"[A-Za-z]|<undefined|=spice")
                            : text.Contains("He named it ") && !text.Contains(StatusMark),
                            $"ForgeItem {domain}/{profession}/{seed} lost its inscription or item name: {text}");
                }
                if (entry is BornAsHeir)
                {
                    Check(chinese ? display.EndsWith(StatusMark, StringComparison.Ordinal)
                        && tomb.EndsWith(StatusMark, StringComparison.Ordinal)
                        && tomb.Contains(female ? "女继承人降生" : "男继承人降生")
                        && !tomb.Contains("一位著名的") && !Regex.IsMatch(Markup.Strip(display + tomb), @"[A-Za-z]|<undefined|=spice")
                        : tomb.Contains(female ? "the heiress was born" : "the heir was born")
                            && !display.Contains(StatusMark) && !tomb.Contains(StatusMark),
                        $"BornAsHeir {domain}/{seed} lost a noun, name or original birth clause: {display} / {tomb}");
                }
                if (entry is SecretRitual ritual)
                    Check(ritual.duration == 1 && ritual.GetEventProperty("revealsRegion") == (ritual.regionToReveal ?? region)
                        && ritual.GetEventProperty("tombInscriptionCategory") == "LearnsSecret" && !string.IsNullOrEmpty(display)
                        && !string.IsNullOrEmpty(tomb)
                        && (!chinese || tomb.EndsWith(StatusMark, StringComparison.Ordinal)
                            && tomb.Contains(female ? "她" : "他")
                            && !Regex.IsMatch(Markup.Strip(display + tomb), @"[A-Za-z]|<undefined|=spice")),
                        "Original SecretRitual lost a reveal, category, pronoun or narrative: " + tomb);
                string category = entry.GetEventProperty("tombInscriptionCategory");
                string attitude = entry.entityProperties?.GetValueOrDefault("highlyEntropicBeingWorshipAttitude");
                string location = entry.entityProperties?.GetValueOrDefault("location");
                if (sky)
                {
                    string pronoun = chinese ? (female ? "她" : "他") + "曾到过" : female ? "after she came" : "after he came";
                    Check(category == "DoesSomethingRad" && entry.duration == 1 && location == next
                        && destination.GetCurrentSnapshot().GetList("monuments").SequenceEqual(new[] { "霜叶" })
                        && display == tomb && display.Contains(pronoun),
                        "The original sky event changed its monument, destination, tomb or pronoun: " + display);
                }
                string professionRank = entry.entityProperties?.GetValueOrDefault("professionRank");
                string professionKey = entry.entityProperties?.GetValueOrDefault("@profession");
                string guild = null;
                string reveal = null;
                string warItem = null;
                string recordedName = null;
                string warFaction = null;
                string revealedItemLocation = null;
                string crowned = null;
                string renamedLocation = null;
                bool lostInBattle = bloody && (seed & 2) != 0;
                if (entry is BloodyBattle conflict)
                {
                    reveal = entry.GetEventProperty("revealsRegion");
                    recordedName = entry.GetEventProperty("revealsItem");
                    revealedItemLocation = entry.GetEventProperty("revealsItemLocation");
                    renamedLocation = location;
                    var battlefield = history.GetEntitiesWherePropertyEquals("name", renamedLocation).Single().GetCurrentSnapshot();
                    var witness = (conflict.regionToReveal == null ? homeRegion : otherRegion).GetCurrentSnapshot();
                    Check(category == "DoesSomethingDestructive" && entry.duration == 1 && reveal == (conflict.regionToReveal ?? region)
                        && battlefield.GetProperty("region") == reveal && witness.GetList("locations").Contains(renamedLocation)
                        && battlefield.GetList("battles").SequenceEqual(new[] { domain })
                        && witness.GetList("battles").SequenceEqual(new[] { domain })
                        && display.Contains(renamedLocation) && tomb.Contains(renamedLocation),
                        "The bloody battle lost its renamed site, history marker or regional reveal.");
                    Check(lostInBattle
                        ? recordedName == heirloom && revealedItemLocation == renamedLocation
                            && entry.GetEventProperty("revealsItemRegion") == reveal && display.Contains(heirloom)
                            && entry.removedListProperties["items"].SequenceEqual(new[] { heirloom })
                            && battlefield.GetList("items").SequenceEqual(new[] { heirloom })
                        : recordedName == null && revealedItemLocation == null && battlefield.GetList("items").Count == 0,
                        "The bloody battle changed which relic was lost and revealed.");
                    display = QudHistoryHelpers.ConvertGospelToSultanateCalendarEra(display, 100);
                }
                if (abdication)
                {
                    crowned = entry.entityProperties?.GetValueOrDefault("isSultan");
                    display = QudHistoryHelpers.ConvertGospelToSultanateCalendarEra(display, 100);
                    Check(entry.duration == 0 && category == (reigning ? "MeetsWithCounselors" : "CrownedSultan")
                        && crowned == (reigning ? null : "true") && !display.Contains("%"),
                        "The abdication sequence changed accession, the current ruler or stored date.");
                }
                string alive = entry.entityProperties?.GetValueOrDefault("isAlive");
                string weddingName = null;
                string nextRegion = null;
                string inspiredElement = null;
                if (entry is CorruptAdministrator official)
                {
                    reveal = entry.GetEventProperty("revealsRegion");
                    nextRegion = entry.entityProperties?.GetValueOrDefault("region");
                    Check(entry.duration == 1 && reveal == (official.regionToReveal ?? region)
                        && category == (reigning ? "DoesBureaucracy" : "EnduresHardship")
                        && (reigning ? location == null && nextRegion == official.regionToReveal
                            : nextRegion == (official.regionToReveal == null ? "苇原" : region)
                                && location == (official.regionToReveal == null ? "芦滩" : next)),
                        "The original administrator event changed its region, exile or authority state.");
                    display = QudHistoryHelpers.ConvertGospelToSultanateCalendarEra(display, 100);
                }
                if (fakeDeath)
                {
                    recordedName = entry.addedListProperties["cognomen"].Single();
                    Check(alive == "true" && entry.duration == 1 && category == "DoesSomethingRad"
                        && display.Contains(recordedName) && tomb.Contains(recordedName),
                        "The original faked death lost its survival state or recorded title.");
                    display = QudHistoryHelpers.ConvertGospelToSultanateCalendarEra(display, 100);
                }
                if (inspiration)
                {
                    reveal = entry.GetEventProperty("revealsRegion");
                    inspiredElement = entry.addedListProperties["@elements"].Single();
                    Check(entry.duration == 1 && reveal is null or region && display == tomb
                        && category == "HasInspiringExperience" && inspiredElement != domain && elements.Contains(inspiredElement),
                        "The original inspiration event changed its discovery, duplicate gate or shared narrative.");
                }
                if (marry)
                {
                    warFaction = entry.addedListProperties.GetValueOrDefault("likedFactions")?.Single();
                    var gifts = history.GetEntitiesBySnapDelegate(snapshot => snapshot.properties.ContainsKey("itemType"));
                    if (gifts.Count > 0)
                    {
                        var gift = gifts.Single().GetCurrentSnapshot();
                        warItem = gift.GetProperty("itemType");
                        recordedName = gift.GetProperty("name");
                        weddingName = gift.GetProperty("baseName");
                        Check(gift.GetList("lovedFactions").SequenceEqual(new[] { warFaction })
                            && gift.GetList("@elements").SequenceEqual(new[] { "none" })
                            && entry.addedListProperties["items"].SequenceEqual(new[] { recordedName })
                            && display.Contains(recordedName),
                            $"The original wedding gift did not retain its registered faction, name or display: {seed} / {display}");
                    }
                    string spouse = chinese ? PlaceText.Present(weddingSpouse.Name) : weddingSpouse.Name;
                    Check(!string.IsNullOrEmpty(spouse) && display.Contains(spouse) && tomb.Contains(spouse)
                        && entry.addedListProperties["cognomen"].Single().Contains(spouse)
                        && weddingSpouse.FactionMember == (warFaction != null && (seed & 8) != 0),
                        $"The original wedding did not display its generated spouse: {seed} / {spouse} / {display}");
                    Check(category == "Trysts" && entry.duration == 0 && (warFaction != null) == (professionKey == null)
                        && (professionKey == null) == (professionRank == null) && entry.addedListProperties["cognomen"].Count == 1,
                        "The original wedding omitted its faction, profession or title.");
                }
                if (challenge)
                {
                    reveal = entry.GetEventProperty("revealsRegion");
                    crowned = entry.entityProperties?.GetValueOrDefault("isSultan");
                    Check(entry.duration == 0 && reveal is null or region && (reigning ? category is "Slays" or "Dies" : category == "CrownedSultan")
                        && crowned == (reigning ? null : "true") && alive == (category == "Dies" ? "false" : null),
                        "The challenge campaign changed the sultan's reign, survival or regional reveal.");
                    display = QudHistoryHelpers.ConvertGospelToSultanateCalendarEra(display, 100);
                }
                if (liberate)
                {
                    crowned = entry.entityProperties?.GetValueOrDefault("isSultan");
                    renamedLocation = location;
                    var town = history.GetEntity("location-after").GetCurrentSnapshot();
                    Check(entry.duration == 1 && category is "Resists" or "CrownedSultan"
                        && crowned == (category == "CrownedSultan" ? "true" : null)
                        && (!reigning || crowned == null) && town.GetProperty("name") == renamedLocation
                        && town.GetList("monuments").SequenceEqual(new[] { "霜叶" })
                        && homeRegion.GetCurrentSnapshot().GetList("locations").SequenceEqual(new[] { renamedLocation })
                        && display.Contains(renamedLocation) && tomb.Contains(renamedLocation),
                        "The liberation changed its city registration, monument or sultanate.");
                }
                if (tavern)
                {
                    reveal = entry.GetEventProperty("revealsRegion");
                    recordedName = entry.GetEventProperty("revealsItem");
                    revealedItemLocation = entry.GetEventProperty("revealsItemLocation");
                    var relics = history.GetEntitiesBySnapDelegate(snapshot => snapshot.properties.ContainsKey("itemType"));
                    var market = history.GetEntity("tavern-market").GetCurrentSnapshot();
                    Check(category == "CommitsFolly" && location == "苇港" && reveal == "苇原"
                        && revealedItemLocation == "芦滩" && entry.GetEventProperty("revealsItemRegion") == reveal
                        && market.GetList("parameters").SequenceEqual(new[] { "tavern" })
                        && market.GetList("items").SequenceEqual(new[] { recordedName })
                        && otherRegion.GetCurrentSnapshot().GetList("items").SequenceEqual(new[] { recordedName })
                        && display.Contains(recordedName), "The tavern event lost the registered item, reveal or location.");
                    if (existing)
                        Check(relics.Count == 0 && recordedName == heirloom && annalColorInput.Name == null
                            && entry.removedListProperties["items"].SequenceEqual(new[] { heirloom }),
                            "The original owned relic was renamed, recolored or not removed.");
                    else
                    {
                        var relic = relics.Single().GetCurrentSnapshot();
                        warItem = relic.GetProperty("itemType");
                        Check(relic.GetProperty("name") == recordedName && relic.GetProperty("location") == revealedItemLocation,
                            "The newly purchased relic was not saved under its displayed name.");
                    }
                }
                if (entry is BattleItem)
                {
                    var relic = history.GetEntitiesBySnapDelegate(snapshot => snapshot.properties.ContainsKey("itemType"))
                        .Single().GetCurrentSnapshot();
                    warItem = relic.GetProperty("itemType");
                    recordedName = relic.GetProperty("name");
                    warFaction = relic.GetList("likedFactions").Concat(relic.GetList("hatedFactions")).Single();
                    var battlefield = history.GetEntitiesWherePropertyEquals("name", next).Single().GetCurrentSnapshot();
                    string baseName = relic.GetProperty("baseName");
                    Check(category == "WieldsItemInBattle" && location == next && entry.duration == 0
                        && battlefield.GetList("battles").SequenceEqual(new[] { "generic" })
                        && entry.addedListProperties["items"].SequenceEqual(new[] { recordedName })
                        && display.Contains(baseName) && recordedName.Contains(baseName)
                        && (!chinese || (!Regex.IsMatch(Markup.Strip(display + tomb + recordedName), @"[A-Za-z]|<undefined|=spice")
                            && display.EndsWith(StatusMark, StringComparison.Ordinal))),
                        "The battle event lost the item identity, historical location or battle registration.");
                    if (domain == "chance" && seed == 1)
                        Check(!annalColorInput.Name.StartsWith("Lucky 苇民会", StringComparison.Ordinal),
                            "The original battle name collision did not retry.");
                }
                if (entry is RampageRegion)
                {
                    reveal = entry.GetEventProperty("revealsRegion");
                    recordedName = entry.addedListProperties["cognomen"].Single();
                    Check(entry.duration == 1 && category == "DoesSomethingDestructive" && reveal == "苇原"
                        && entry.entityProperties.GetValueOrDefault("region") == "苇原"
                        && entry.addedListProperties["hatedFactions"].Distinct().Count() == 2
                        && display.Contains(recordedName),
                        "The regional rampage changed its reveal, factions or recorded title.");
                    display = QudHistoryHelpers.ConvertGospelToSultanateCalendarEra(display, 100);
                    Check(!display.Contains("%") && (!chinese || (tomb.EndsWith(StatusMark, StringComparison.Ordinal)
                        && !Regex.IsMatch(Markup.Strip(display + tomb), @"[A-Za-z]|<undefined|=spice"))),
                        "The regional rampage left a date, color or remembrance phrase unresolved: " + display + " / " + tomb);
                }
                if (entry is ChariotDrivesOffCliff chariot)
                {
                    Check(category is "BodyExperienceBad" or "DoesSomethingHumble" && entry.duration == 1
                        && entry.GetEventProperty("revealsRegion") == (chariot.regionToReveal ?? region)
                        && entry.entityProperties?.GetValueOrDefault("isAlive") == (category == "BodyExperienceBad" ? "false" : null)
                        && (professionRank == null) == (professionKey == null),
                        "The original chariot event changed its registry, survival or apprenticeship outcome.");
                    if (professionRank != null)
                        Check(chinese ? HasChinese(chariotRankProjection) && display.Contains(chariotRankProjection)
                            : chariotRankProjection == null && display.Contains(professionRank),
                            "The chariot apprenticeship did not show the original stored rank: " + display);
                }
                if (entry is FoundGuild)
                {
                    var hall = history.GetEntitiesBySnapDelegate(snapshot => snapshot.GetProperty("type") == "location"
                        && snapshot.GetProperty("region") == "苇原").Single().GetCurrentSnapshot();
                    var registered = history.GetEntitiesWherePropertyEquals("name", "苇原").Single().GetCurrentSnapshot();
                    guild = hall.GetProperty("name");
                    Check(entry.duration == 1 && entry.entityProperties?.GetValueOrDefault("region") == "苇原"
                        && category == "CreatesSomething" && registered.GetList("locations").SequenceEqual(new[] { guild })
                        && display.Contains(guild) && tomb.Contains(guild)
                        && (!chinese || tomb.EndsWith(StatusMark, StringComparison.Ordinal)
                            && !Regex.IsMatch(Markup.Strip(display + tomb), @"[A-Za-z]|<undefined|=spice")),
                        "The original guild event lost its location, registration or localized narrative: " + display + " / " + tomb);
                }
                if (entry is CapturedByBandits)
                {
                    bool slays = category == "Slays";
                    string expectedAttitude = slays && display.Contains(chinese ? "以「让熵吞噬" : "entropy") ? "-50" : null;
                    Check(entry.duration is >= 2 and <= 8 && (slays && location == null
                        || category == "EnduresHardship" && location == next) && attitude == expectedAttitude,
                        "Original CapturedByBandits changed its result, escape destination or entropy state: " + display);
                    if (chinese)
                        Check(display.EndsWith(StatusMark, StringComparison.Ordinal) && tomb.EndsWith(StatusMark, StringComparison.Ordinal)
                            && !tomb[..^StatusMark.Length].Contains(StatusMark)
                            && !Regex.IsMatch(Markup.Strip(display + tomb), @"[A-Za-z]|<undefined|=spice"),
                            "CapturedByBandits did not produce a complete localized gospel and tomb: " + display + " / " + tomb);
                }
                output.WriteLine(JsonConvert.SerializeObject(new
                {
                    producer,
                    domain,
                    profession,
                    seed,
                    world = Stat.Rnd.Next(),
                    choice = Stat.Rand.Next(),
                    history = Stat.Rnd4.Next(),
                    eventRandom = history.r.Next(),
                    display,
                    tomb,
                    category,
                    skyPronoun = sky ? (female ? "she" : "he") : null,
                    duration = entry.duration,
                    attitude,
                    location,
                    professionRank,
                    professionKey,
                    rankProjection = chariotRankProjection,
                    guild,
                    reveal,
                    warItem,
                    recordedName,
                    warFaction,
                    revealedItemLocation,
                    renamedLocation,
                    lostInBattle,
                    existingTavernItem = existing,
                    reigning,
                    crowned,
                    alive,
                    weddingName,
                    nextRegion,
                    inspiredElement,
                    weddingSpouse = weddingSpouse.Name,
                    weddingFactionMember = weddingSpouse.FactionMember,
                    colorName = war || tavern || marry || entry is ForgeItem ? annalColorInput.Name : null,
                    colorArticle = war || tavern || marry || entry is ForgeItem ? annalColorInput.Article : null,
                    colorOutput = war || tavern || marry || entry is ForgeItem ? annalColorInput.Output : null,
                    relations = entry.addedListProperties,
                    forgedItem,
                    forgedAdjective,
                    forgedNoun,
                    forgedName,
                    itemProjection = forgeItemProjection.FirstOrDefault().Display,
                    picks = campfireSpicePicks.Select(pick => new { path = pick.Path, raw = pick.Raw }),
                    fixedReads = annalFixedSpice.Select(pick => new { path = pick.Path, raw = pick.Raw }),
                    projection = annalSpiceProjection?.Select(pick => new { path = pick.Path, raw = pick.Raw }),
                }));
                annalSpiceProjection = null;
            }
            foreach (string domain in elements)
                for (int seed = 0; seed < 88; seed++)
                    Run(nameof(InspiringExperience), new InspiringExperience(), domain, "glassblower", seed);
            foreach (string domain in elements)
                for (int seed = 0; seed < 128; seed++)
                    Run(nameof(UnderWeirdSky), new UnderWeirdSky(), domain, "glassblower", seed);
            var professions = ((JObject)HistoricSpice.root["professions"]).Properties().Select(profession => profession.Name)
                .Append("unknown").Distinct(StringComparer.Ordinal).OrderBy(name => name, StringComparer.Ordinal).ToArray();
            for (int seed = 0; seed < 1536; seed++)
                Run(nameof(ForgeItem), new ForgeItem(), elements[seed % elements.Length], professions[seed % professions.Length], seed);
            roots["naming"] = new List<DataFile> { new DataFile { Path = Path.Combine(stock, "Naming.xml") } };
            AccessTools.Method(typeof(NameStyles), "Init").Invoke(null, null);
            Gender.Genders = new StringMap<Gender> {
                ["male"] = new Gender("male", _Subjective: "he", _Objective: "him", _PossessiveAdjective: "his"),
                ["female"] = new Gender("female", _Subjective: "she", _Objective: "her", _PossessiveAdjective: "her"),
                ["neuter"] = new Gender("neuter", _Subjective: "it", _Objective: "it", _PossessiveAdjective: "its"),
            };
            factions.SetValue(null, new Dictionary<string, Faction> {
                ["fixture"] = new Faction("fixture") { Visible = true, Old = true, DisplayName = "盐商会" },
            });
            foreach (string domain in elements)
                for (int seed = 0; seed < 72; seed++)
                {
                    Run(nameof(BornAsHeir), new BornAsHeir(), domain, "glassblower", seed);
                    Run(nameof(FoundAsBabe), new FoundAsBabe(), domain, "glassblower", seed);
                    Run(nameof(SecretRitual), new SecretRitual((seed & 2) == 0 ? null : "苇原"), domain, "glassblower", seed);
                    Run(nameof(CapturedByBandits), new CapturedByBandits(), domain, "glassblower", seed);
                }
            Console.WriteLine("Annal births: 1,584 original birth and foundling events, with paired draw and display receipts.");
            Console.WriteLine("Annal ritual: 792 original events and native fixed spice field reads.");
            Console.WriteLine("Annal bandits: 792 original capture events with the native result and entropy-state receipts.");
            Console.WriteLine("Annal forge items: both surfaces consume the same recorded original item.");
            Console.WriteLine("Forge item naming: 1,536 stock forge events with both profession paths and paired color inputs.");
            factions.SetValue(null, new Dictionary<string, Faction> {
                ["salt"] = new Faction("salt") { Visible = true, Old = true, DisplayName = "盐商会" },
                ["reed"] = new Faction("reed") { Visible = true, Old = true, DisplayName = "苇民会" },
            });
            foreach (string domain in elements)
                for (int seed = 0; seed < 96; seed++)
                {
                    Run(nameof(ChariotDrivesOffCliff), new ChariotDrivesOffCliff((seed & 2) == 0 ? null : "苇原"), domain, "glassblower", seed);
                    Run(nameof(FoundGuild), new FoundGuild(), domain, professions[seed % professions.Length], seed);
                }
            for (int seed = 96; seed < 608; seed++)
                Run(nameof(ChariotDrivesOffCliff), new ChariotDrivesOffCliff((seed & 2) == 0 ? null : "苇原"), elements[0], "glassblower", seed);
            Console.WriteLine("Annal chariot and guild: 2,624 original events with fate, profession and location receipts.");
            foreach (string domain in elements)
                for (int seed = 0; seed < 80; seed++)
                {
                    Run(nameof(BattleItem), new BattleItem(), domain, "glassblower", seed);
                    Run(nameof(RampageRegion), new RampageRegion((seed & 8) == 0 ? null : "苇原"), domain, "glassblower", seed);
                }
            Console.WriteLine("Annal battle and rampage: 1,760 original events with item, faction, location and title receipts.");
            string factionPath = chinese ? Path.Combine(bundle, "QudZhBase.Factions.xml") : Path.Combine(stock, "Factions.xml");
            var native = XElement.Load(factionPath).Elements("faction")
                .Where(row => (string)row.Attribute("Name") is "Seekers" or "Entropic" or "Water").ToDictionary(
                    row => (string)row.Attribute("Name"),
                    row => new Faction((string)row.Attribute("Name"), DisplayName: (string)row.Attribute("DisplayName")) {
                        FormatWithArticle = (bool?)row.Attribute("FormatWithArticle") == true,
                    });
            Check(native.Count == 3, "Missing stock faction names for battle item coloring.");
            factions.SetValue(null, native);
            foreach (string domain in elements)
                for (int seed = 80; seed < 92; seed++)
                    Run(nameof(BattleItem), new BattleItem(), domain, "glassblower", seed);
            Console.WriteLine("Battle item naming: 1,012 stock battles with preserved item registration, paired color inputs and faction articles.");
            foreach (string domain in elements)
                for (int seed = 0; seed < 64; seed++)
                    Run(nameof(LoseItemAtTavern), new LoseItemAtTavern((seed & 8) == 0 ? null : "苇原"), domain, "glassblower", seed);
            Console.WriteLine("Tavern relics: 704 original events covering purchased and already owned items.");
            foreach (string domain in elements)
                for (int seed = 0; seed < 80; seed++)
                    Run(nameof(Abdicate), new Abdicate(), domain, "glassblower", seed);
            Console.WriteLine("Annal abdication: 880 original events covering accession and a reigning sultan's refusal.");
            foreach (string domain in elements)
                for (int seed = 0; seed < 80; seed++)
                    Run(nameof(BloodyBattle), new BloodyBattle((seed & 8) == 0 ? null : "苇原"), domain, "glassblower", seed);
            Console.WriteLine("Bloody battle: 880 original events with regional records, renamed locations and lost-item production.");
            foreach (string domain in elements)
                for (int seed = 0; seed < 128; seed++)
                {
                    string profession = (seed & 4) == 0 ? "unknown" : "glassblower";
                    Run(nameof(ChallengeSultan), new ChallengeSultan(), domain, profession, seed);
                    Run(nameof(LiberateCity), new LiberateCity(), domain, profession, seed);
                }
            for (int seed = 128; seed < 640; seed++)
                Run(nameof(ChallengeSultan), new ChallengeSultan(), "chance", (seed & 4) == 0 ? "unknown" : "glassblower", seed);
            Console.WriteLine("Sultan challenges and liberation: 3,328 original events with two narratives, survival and city records.");
            foreach (string domain in elements)
                for (int seed = 0; seed < 88; seed++)
                {
                    Run(nameof(FakedDeath), new FakedDeath(), domain, "glassblower", seed);
                    Run(nameof(CorruptAdministrator), new CorruptAdministrator((seed & 4) == 0 ? null : "苇原"), domain, "glassblower", seed);
                }
            Console.WriteLine("Historical discovery: 2,904 original inspiration, false death and administrator events.");
            factory.SetValue(null, weddingFactory);
            var factionsByName = XElement.Load(factionPath).Elements("faction").ToDictionary(row => (string)row.Attribute("Name"));
            var eligible = XElement.Load(Path.Combine(stock, "Factions.xml")).Elements("faction")
                .Where(row => (bool?)row.Attribute("Old") != false && (bool?)row.Attribute("Visible") != false)
                .Select(row => (string)row.Attribute("Name")).ToArray();
            var weddingFactions = eligible.ToDictionary(name => name, name => new Faction(name,
                DisplayName: (string)factionsByName[name].Attribute("DisplayName")) {
                    FormatWithArticle = (bool?)factionsByName[name].Attribute("FormatWithArticle") == true,
                });
            factions.SetValue(null, weddingFactions);
            resident.Tags["AssociatedFactions"] = string.Join(",", eligible);
            foreach (string domain in elements)
                for (int seed = 0; seed < 128; seed++)
                    Run(nameof(Marry), new Marry(), domain, "glassblower", seed);
            for (int seed = 128; seed < 640; seed++)
                Run(nameof(Marry), new Marry(), elements[seed % elements.Length], "glassblower", seed);
            Console.WriteLine("Marriage alliances: 1,920 original weddings with faction gifts, professions and bilingual display receipts.");
            Console.WriteLine($"Marriage factions available: {weddingFactions.Count}.");
        }
        finally
        {
            game.sultanHistory = prior;
            game.StringGameState = priorNameState;
            factory.SetValue(null, priorFactory);
            observeWeddingSpouse = false;
            weddingSpouse = default;
            MarkupShaders.PickerColors = priorColors;
            Gender.Genders = priorGender;
            factions.SetValue(null, priorFactions);
            if (hadNaming)
                roots["naming"] = priorNaming;
            else
                roots.Remove("naming");
            for (int i = 0; i < styles.Length; i++)
                styles[i].SetValue(null, priorStyles[i]);
            campfireSpicePicks.Clear();
            annalFixedSpice.Clear();
            forgeItemProjection.Clear();
            chariotRankProjection = null;
            annalSpiceProjection = null;
            fixture.UnpatchAll(fixture.Id);
        }
        Console.WriteLine("Annal spice pool audit: actual inspiration, sky and forge generators captured incoming pools, final narratives and random streams.");
    }

    private static bool HasChinese(string text) => text?.Any(c => c >= '\u3400' && c <= '\u9fff') == true;

    private sealed class VisitReachedActivation : Exception { }

    private static string visitLandmark;
    private static List<(string Text, string Mural, string Gospel, MuralWeight Weight)> visitRecords;
    private static ZoneBlueprint visitBlueprint;
    private static int visitDepth;

    private static bool VisitZoneName(ref string __result)
    {
        __result = visitLandmark;
        return false;
    }

    private static bool StopVisitAtActivation() => visitBlueprint != null ? false : throw new VisitReachedActivation();

    private static bool LoadVisitBlueprint(ref int ZPos, ref ZoneBlueprint __result)
    {
        ZPos = visitDepth;
        __result = visitBlueprint;
        return false;
    }

    private static bool CaptureVisit(string text, string muralText, string gospelText, string aggregateWith,
        string category, MuralCategory muralCategory, MuralWeight muralWeight, string secretId, long time, bool revealed)
    {
        Check(aggregateWith == null && category == "general" && muralCategory == MuralCategory.VisitsLocation
            && secretId == null && time == -1 && revealed, "A location chronicle changed the original journal arguments.");
        visitRecords.Add((text, muralText, gospelText, muralWeight));
        return false;
    }

    private static Zone regionDiscoveryWorld;
    private static Quest regionDiscoveryQuest;
    private static List<string> regionDiscoveryActions;
    private static string relicRecoveryQuestId;
    private static JournalMapNote relicRecoveryLandmark;

    private static List<string> openingStoryActions;
    private static string openingStoryPlace;

    private static bool HideOpeningProgress()
    {
        openingStoryActions.Add("hide");
        return false;
    }

    private static void ObserveOpeningPopup(string Message, bool LogMessage)
    {
        Check(!string.IsNullOrEmpty(Message) && LogMessage, "The original opening popup lost its text or logging.");
        openingStoryActions.Add("popup");
    }

    private static bool ObserveOpeningTutorial(string trigger)
    {
        Check(trigger == "OpeningStoryClosed", "The opening story changed its tutorial trigger.");
        openingStoryActions.Add("tutorial");
        return false;
    }

    private static bool ObserveOpeningAccomplishment(string VillageName)
    {
        openingStoryActions.Add("journal");
        openingStoryPlace = VillageName;
        return false;
    }

    private static void VerifyOpeningStoryPopup(bool chinese, string directory)
    {
        const string rawPlace = "Reedmere opening";
        const string localized = "青苇村";
        const string tutorialKey = "On the =day= of =month=, you scuttle down a dark shaft at the edge of a sunken trade path and arrive at a caravanserai. It's powdered in salt and dust from across the ribbon of time.";
        var core = Blank<XRLCore>();
        var game = Blank<XRLGame>();
        core.Game = game;
        game.TimeTicks = Calendar.TurnsPerDay * 15L;
        game.ZoneManager = new ZoneManager();
        game.RegisteredEvents = EventRegistry.Get();
        var prior = (XRLCore.Core, lastPopup);
        var fixture = new Harmony("hallelujahjeff.qud.zh.opening-popup.fixture");
        void Prefix(Type type, string name, string call) => fixture.Patch(AccessTools.DeclaredMethod(type, name),
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), call)) { priority = Priority.First });
        try
        {
            XRLCore.Core = core;
            Prefix(typeof(Qud.UI.WorldGenerationScreen), nameof(Qud.UI.WorldGenerationScreen.HideWorldGenerationScreen), nameof(HideOpeningProgress));
            Prefix(typeof(Popup), nameof(Popup.Show), nameof(ObserveOpeningPopup));
            Prefix(typeof(TutorialManager), nameof(TutorialManager.OnTrigger), nameof(ObserveOpeningTutorial));
            Prefix(typeof(OpeningStory), nameof(OpeningStory.AddAccomplishment), nameof(ObserveOpeningAccomplishment));
            var entry = AccessTools.DeclaredMethod(typeof(OpeningStory), nameof(OpeningStory.HandleEvent), new[] { typeof(BeforeTakeActionEvent) });
            var caption = AccessTools.DeclaredMethod(typeof(OpeningStoryCaptionPatch), "Record");
            Check(PatchProcessor.GetCurrentInstructions(entry).Count(op => op.Calls(caption)) == 1,
                "Opening location did not bind to its single stock journal call.");
            using var receipt = new StreamWriter(Path.Combine(directory, "harmony-opening-popup-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (string route in new[] { "joppa", "alternate", "tutorial", "legacy", "explicit", "custom-name" })
            {
                bool joppa = route == "joppa";
                bool custom = route == "custom-name";
                var zone = new Zone(2, 2) { ZoneID = "JoppaWorld.4.5.1.1.10" };
                string raw = joppa ? "Joppa" : rawPlace;
                AccessTools.DeclaredField(typeof(Zone), "_DisplayName").SetValue(zone, raw);
                game.BooleanGameState = new Dictionary<string, bool> { ["ZoneNamedByPlayer_" + zone.ZoneID] = custom };
                game.StringGameState = new Dictionary<string, string>();
                PlaceText.Remember(rawPlace, localized);
                string text = route switch
                {
                    "tutorial" => Strings._S("IntroTutorial embarkIntroText", tutorialKey),
                    "explicit" => chinese ? "指定正文 =day=。" : "Explicit text =day=.",
                    _ => null,
                };
                if (!joppa)
                    game.SetStringGameState("embark", "Other");
                if (route is "legacy" or "explicit")
                    game.SetStringGameState("embarkIntroTextID", chinese ? "旧正文 $village" : "Legacy text $village");
                if (text != null)
                    game.SetStringGameState("embarkIntroText", text);
                var actor = CookbookObject("Opening fixture traveler", chinese ? "旅人" : "Traveler");
                actor.Physics = new Physics { ParentObject = actor, _CurrentCell = zone.GetCell(0, 0) };
                game.Player = new GamePlayer { _Body = actor };
                var opening = actor.AddPart(new OpeningStory { ParentObject = actor }, DoRegistration: false);
                openingStoryActions = new List<string>();
                openingStoryPlace = null;
                lastPopup = null;
                Check(opening.HandleEvent(new BeforeTakeActionEvent()) && opening.Triggered && !actor.HasPart<OpeningStory>(),
                    "The original one-time opening handler did not remove the part.");
                string shown = lastPopup;
                string place = chinese && !custom ? (joppa ? "乔帕" : localized) : raw;
                Check(openingStoryActions.SequenceEqual(new[] { "hide", "popup", "tutorial", "journal" })
                    && game.GetStringGameState("villageZeroName", null) == (joppa ? null : raw) && openingStoryPlace == place,
                    "The original opening order, stored village name or journal caption changed: " + route + " / " + openingStoryPlace);
                string expected = route switch
                {
                    "joppa" => chinese ? "{{green|乔帕}}" : "{{green|Joppa}}",
                    "alternate" or "custom-name" => "{{g|" + place + "}}",
                    "tutorial" => chinese ? "商队驿站" : "caravanserai",
                    "legacy" => (chinese ? "旧正文 " : "Legacy text ") + raw,
                    _ => chinese ? "指定正文" : "Explicit text",
                };
                Check(shown.Contains(expected) && !shown.Contains('=') && !shown.Contains('$')
                    && (!custom || !shown.Contains("{{g|" + localized + "}}", StringComparison.Ordinal))
                    && (route != "explicit" || !shown.Contains("Legacy", StringComparison.Ordinal)),
                    "The original opening selected the wrong prose, name or date: " + route + " / " + shown);
                lastPopup = null;
                Check(opening.HandleEvent(new BeforeTakeActionEvent()) && lastPopup == null && openingStoryActions.Count == 4,
                    "The original opening popup repeated after removal.");
                receipt.WriteLine(JsonConvert.SerializeObject(new {
                    route, raw, text = shown, place = openingStoryPlace, state = game.GetStringGameState("villageZeroName", null),
                    actions = openingStoryActions, removed = !actor.HasPart<OpeningStory>(), repeated = lastPopup,
                }));
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            (XRLCore.Core, lastPopup) = prior;
            openingStoryPlace = null;
            openingStoryActions = null;
        }
        Console.WriteLine("Opening popup: native Joppa, alternate, tutorial, legacy and explicit text, localized journal caption and one-time order.");
    }

    private sealed class RegionSurfaceZone(GameObject terrain) : Zone(5, 5)
    {
        public override GameObject GetWorldTerrainObject() => terrain;
    }

    private static JournalMapNote surfaceSecret;
    private static bool allowSurfaceReveal;
    private static string surfaceQuest;
    private static int surfaceXp;
    private static bool expectStockSurfaceMural;
    private static int stockSurfaceWarnings;

    private static bool SurfaceRevealEvent(Cell __instance, string ID, ref bool __result)
    {
        Check(__instance == regionDiscoveryWorld.GetCell(2, 3) && ID == "SultanReveal", "The surface triggered a different map event.");
        regionDiscoveryActions.Add("cell");
        __result = allowSurfaceReveal;
        return false;
    }

    private static bool SurfaceMapNote(string secretId, ref JournalMapNote __result)
    {
        Check(secretId == surfaceSecret.ID, "The surface looked up a different secret.");
        __result = surfaceSecret;
        return false;
    }

    private static bool SurfaceRevealSecret(JournalMapNote note, bool silent, string LearnedFrom)
    {
        Check(note == surfaceSecret && !note.Revealed && !silent && LearnedFrom == null, "The surface changed its original secret reveal.");
        regionDiscoveryActions.Add(lastPopup == null ? "secret" : "secret-after-popup");
        note.Revealed = true;
        return false;
    }

    private static bool SurfaceQuestCompletion(string questID)
    {
        surfaceQuest = questID;
        regionDiscoveryActions.Add("quest");
        return false;
    }

    private static bool SurfaceExperience(int Amount, ref int __result)
    {
        surfaceXp = Amount;
        regionDiscoveryActions.Add("xp");
        __result = Amount;
        return false;
    }

    private static bool SurfaceFaction(ref Faction __result)
    {
        __result = new Faction { Name = "Pariahs", DisplayName = QuestText.IsChinese ? "贱民" : "pariahs", Plural = true };
        return false;
    }

    private static void VerifySultanSurface(bool chinese, XRLGame game, string directory)
    {
        const string raw = "{{Y|Salt Hills}}";
        const string regionKey = "sultanRegionReveal_" + raw;
        string view = chinese ? "{{Y|盐丘}}" : raw;
        var fixture = new Harmony("hallelujahjeff.qud.zh.sultan-surface.fixture");
        void Prefix(MethodInfo original, string call) => fixture.Patch(original,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), call)) { priority = Priority.First });
        var priorQuests = (game.Quests, game.FinishedQuests, game.PlayerName);
        var oldInt = game.IntGameState;
        var prior = (regionDiscoveryWorld, regionDiscoveryActions, lastPopup);
        try
        {
            PlaceText.Remember(raw, "{{Y|盐丘}}" + StatusMark);
            regionDiscoveryWorld = new Zone(5, 5) { ZoneID = "JoppaWorld" };
            regionDiscoveryActions = new List<string>();
            game.FinishedQuests = new StringMap<Quest>();
            game.PlayerName = chinese ? "苇旅者" : "Wayfarer";
            Prefix(AccessTools.DeclaredMethod(typeof(ZoneManager), nameof(ZoneManager.GetZone), new[] { typeof(string) }), nameof(DiscoveryWorld));
            Prefix(AccessTools.DeclaredMethod(typeof(Cell), nameof(Cell.FireEvent), new[] { typeof(string) }), nameof(SurfaceRevealEvent));
            Prefix(AccessTools.DeclaredMethod(typeof(JournalAPI), nameof(JournalAPI.GetMapNote)), nameof(SurfaceMapNote));
            Prefix(AccessTools.DeclaredMethod(typeof(JournalAPI), nameof(JournalAPI.RevealMapNote)), nameof(SurfaceRevealSecret));
            Prefix(AccessTools.DeclaredMethod(typeof(XRLGame), nameof(XRLGame.CompleteQuest), new[] { typeof(string) }), nameof(SurfaceQuestCompletion));
            Prefix(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.AwardXP)), nameof(SurfaceExperience));
            Prefix(AccessTools.DeclaredMethod(typeof(Factions), nameof(Factions.GetMostHated)), nameof(SurfaceFaction));
            var surfaceMethod = AccessTools.DeclaredMethod(typeof(SultanRegionSurface), nameof(SultanRegionSurface.FireEvent));
            var bind = AccessTools.DeclaredMethod(typeof(SultanSurfaceMuralPatch), "Bind");
            Check(PatchProcessor.GetCurrentInstructions(surfaceMethod).Count(op => op.Calls(bind)) == 1,
                "The original XP mural did not bind to its missing-place argument adapter.");
            using var rows = new StreamWriter(Path.Combine(directory, "harmony-sultan-surface-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (string route in new[] { "quest", "xp", "veto", "no-text" })
            {
                var terrain = CookbookObject("Surface terrain fixture", "terrain");
                var zone = new RegionSurfaceZone(terrain) { ZoneID = "JoppaWorld.2.3.1.1.10" };
                AccessTools.Field(typeof(Zone), "_NewTier").SetValue(zone, 3);
                var owner = CookbookObject("Sultan surface fixture", "surface");
                owner.Physics = new Physics { ParentObject = owner, _CurrentCell = zone.GetCell(0, 0) };
                surfaceSecret = new JournalMapNote { ID = "sultan-surface-note", Text = raw, ZoneID = zone.ZoneID };
                string reveal = Strings._T("You discover =regionName=.").SetArgument("regionName", view).ToString();
                var surface = new SultanRegionSurface {
                    ParentObject = owner, RegionName = raw, RevealLocation = new Vector2i(2, 3), RevealKey = regionKey,
                    RevealSecret = surfaceSecret.ID, RevealString = route == "no-text" ? null : reveal,
                };
                game.Quests = new StringMap<Quest>();
                bool quest = route == "quest";
                if (quest)
                    game.Quests["Visit " + raw] = new Quest { Name = "Visit " + raw };
                game.IntGameState = new Dictionary<string, int>();
                allowSurfaceReveal = route != "veto";
                surfaceQuest = null;
                surfaceXp = 0;
                lastPopup = null;
                visitRecords.Clear();
                regionDiscoveryActions.Clear();
                Stat.Rnd = new Random(418);
                Stat.Rand = new Random(419);
                Stat.Rnd4 = new Random(420);
                expectStockSurfaceMural = !chinese && !quest;
                stockSurfaceWarnings = 0;
                Check(surface.FireEvent(Event.New("EnteredCell")) && visitRecords.Count == 1, "The original surface did not record its visit.");
                Check(stockSurfaceWarnings == (expectStockSurfaceMural ? 1 : 0), "The original English XP mural diagnostic changed.");
                expectStockSurfaceMural = false;
                var record = visitRecords[0];
                string shown = lastPopup;
                bool popup = route is "quest" or "xp";
                var actions = regionDiscoveryActions.ToArray();
                Check(shown == (popup ? reveal : null) && (!popup || lastPopupLogged) && surfaceSecret.Revealed
                    && terrain.GetStringProperty("MinimapColor") == "g"
                    && actions.SequenceEqual(new[] { quest ? "quest" : "xp", "cell", popup ? "secret-after-popup" : "secret" })
                    && surfaceQuest == (quest ? "Visit " + raw : null) && surfaceXp == (quest ? 0 : 750)
                    && game.GetIntGameState("Visited_" + raw) == 1 && game.GetIntGameState(regionKey) == 1
                    && surface.RegionName == raw && surfaceSecret.Text == raw,
                    "The original surface changed its popup gate, XP, map identity, secret or color: " + route + " / " + shown);
                Check(new[] { record.Text, record.Gospel }.All(text => text.Contains(view)) && (chinese || quest ? record.Mural.Contains(view) : stockSurfaceWarnings == 1)
                    && (!chinese || new[] { record.Text, record.Mural, record.Gospel }.All(text => !text.Contains(raw) && text.EndsWith(StatusMark))),
                    "A Sultan visit kept an unlocalized title or lost the review mark: " + record);
                lastPopup = null;
                regionDiscoveryActions.Clear();
                surface.FireEvent(Event.New("EnteredCell"));
                Check(lastPopup == null && visitRecords.Count == 1 && regionDiscoveryActions.SequenceEqual(quest ? new[] { "quest" } : Array.Empty<string>()),
                    "The original one-time surface finding repeated its journal, popup or reveal event.");
                rows.WriteLine(JsonConvert.SerializeObject(new {
                    route, raw, shown, actions, record.Text, record.Mural, record.Gospel, xp = surfaceXp,
                    quest = surfaceQuest, reveal = surfaceSecret.Revealed, color = terrain.GetStringProperty("MinimapColor"), warnings = stockSurfaceWarnings,
                    world = Stat.Rnd.Next(), choice = Stat.Rand.Next(),
                }));
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            (game.Quests, game.FinishedQuests, game.PlayerName) = priorQuests;
            game.IntGameState = oldInt;
            (regionDiscoveryWorld, regionDiscoveryActions, lastPopup) = prior;
            surfaceSecret = null;
            surfaceQuest = null;
            expectStockSurfaceMural = false;
        }
        Console.WriteLine("Sultan surface: stock enter, quest and XP paths, localized visit labels, conditional popup and secret order.");
    }

    private static bool RecoveryLandmark(ref JournalMapNote __result)
    {
        __result = relicRecoveryLandmark;
        return false;
    }

    private static bool RecoveryQuest(string questID)
    {
        relicRecoveryQuestId = questID;
        return false;
    }

    private static bool DiscoveryWorld(string ZoneID, ref Zone __result)
    {
        Check(ZoneID == "JoppaWorld", "Region discovery changed the original world key.");
        __result = regionDiscoveryWorld;
        return false;
    }

    private static bool DiscoveryTier(string ZoneID, ref int __result)
    {
        Check(ZoneID == "JoppaWorld.2.3.1.1.10", "Region discovery changed the original zone-tier key: " + ZoneID);
        __result = 3;
        return false;
    }

    private static bool DiscoveryCellEvent(Cell __instance, string ID, ref bool __result)
    {
        Check(__instance == regionDiscoveryWorld.GetCell(2, 3) && ID == "SultanReveal", "Region discovery fired a different cell event.");
        regionDiscoveryActions.Add("reveal");
        __result = true;
        return false;
    }

    private static bool DiscoveryQuest(Quest Quest, string QuestGiverName, string QuestGiverLocationName, string QuestGiverLocationZoneID,
        ref Quest __result)
    {
        Check(QuestGiverName == null && QuestGiverLocationName == null && QuestGiverLocationZoneID == null,
            "Region discovery changed the source of the historical site quest.");
        regionDiscoveryQuest = __result = Quest;
        regionDiscoveryActions.Add("quest");
        return false;
    }

    private static void VerifyZoneVisitRecords(bool chinese, string directory, string bundle)
    {
        var harmony = new Harmony("hallelujahjeff.qud.zh.zone-visit.fixture");
        void Prefix(MethodBase target, string adapter) => harmony.Patch(target,
            prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), adapter)) { priority = Priority.First });
        var previous = (XRLCore.Core, XRLCore.ParticleManager, GameManager.Instance, WorldFactory._Factory, Stat.Rnd, Stat.Rand, Stat.Rnd4);
        var previousGender = Gender.Genders;
        var previousPronouns = PronounSet.DefaultPlayer;
        var core = Blank<XRLCore>();
        var game = Blank<XRLGame>();
        var player = new GameObject { Render = new Render { DisplayName = chinese ? "{{Y|苇旅者}}" : "Wayfarer" }, GenderName = "neuter" };
        player.SetBlueprint(new GameObjectBlueprint { Name = "Fixture traveler" });
        GC.SuppressFinalize(player);
        core.Game = game;
        game.Player = new GamePlayer { _Body = player };
        game.IntGameState = new Dictionary<string, int>();
        game.Int64GameState = new Dictionary<string, long>();
        game.StringGameState = new Dictionary<string, string>();
        game.BooleanGameState = new Dictionary<string, bool>();
        game.TimeTicks = 3001;
        game.Turns = 3001;
        game.ZoneManager = new ZoneManager();
        XRLCore.Core = core;
        XRLCore.ParticleManager = new ParticleManager();
        GameManager.Instance = Blank<GameManager>();
        GameManager.Instance.uiQueue = new QupKit.ThreadTaskQueue();
        WorldFactory._Factory = Blank<WorldFactory>();
        Gender.Genders = new StringMap<Gender> { ["neuter"] = new Gender("neuter", _Subjective: "it", _Objective: "it",
            _PossessiveAdjective: "its", _Reflexive: "itself") };
        PronounSet.DefaultPlayer = new PronounSet(_Subjective: "you", _Objective: "you", _PossessiveAdjective: "your", _Reflexive: "yourself");
        var history = new History(0, new Random(71));
        var snapshot = history.GetNewEntity(0).GetCurrentSnapshot();
        var results = new List<string> { "LOC,Landmark,Text,Mural,Gospel" };
        string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
        var notesField = AccessTools.Field(typeof(JournalAPI), "_mapNotesByZone");
        object previousNotes = notesField.GetValue(null);
        var notes = new Dictionary<string, List<JournalMapNote>>();
        int id = 0;
        Zone Enter(string landmark, string world = "", bool custom = false, List<JournalMapNote> entries = null)
        {
            var zone = new Zone(1, 1) { ZoneWorld = world, Z = visitDepth };
            string label = "fixture" + (++id).ToString();
            AccessTools.Field(typeof(Zone), "_ZoneID").SetValue(zone, label);
            AccessTools.Field(typeof(Zone), "_NewTier").SetValue(zone, 1);
            visitLandmark = landmark;
            if (custom)
                game.BooleanGameState["ZoneNamedByPlayer_" + label] = true;
            if (entries != null)
                notes[label] = entries;
            try
            {
                Check(game.ZoneManager.SetActiveZone(zone) == zone && visitBlueprint != null,
                    "The original zone visit did not reach activation.");
            }
            catch (VisitReachedActivation)
            {
                Check(visitBlueprint == null, "The original map log did not reach its native output.");
            }
            catch (Exception error)
            {
                throw new InvalidOperationException("The original zone visit failed for " + landmark + ".", error);
            }
            Check(game.ZoneManager.ActiveZone == zone && game.ZoneManager.VisitedTime[label] == game.TimeTicks,
                "The stock zone visit changed the active zone or visit time.");
            return zone;
        }
        try
        {
            Prefix(AccessTools.Method(typeof(WorldFactory), nameof(WorldFactory.ZoneDisplayName)), nameof(VisitZoneName));
            Prefix(AccessTools.Method(typeof(Zone), nameof(Zone.Activated)), nameof(StopVisitAtActivation));
            Prefix(AccessTools.Method(typeof(Zone), nameof(Zone.Deactivated)), nameof(SkipConsumedUi));
            Prefix(AccessTools.Method(typeof(AchievementInfo), nameof(AchievementInfo.Unlock)), nameof(SkipConsumedUi));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.GetMythicDomain)), nameof(SelectSludgeDomain));
            Prefix(AccessTools.Method(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment)), nameof(CaptureVisit));
            visitRecords = new List<(string, string, string, MuralWeight)>();
            var landmarks = new (string Zone, string English, string Chinese)[]
            {
                ("Kyakukya", "Kyakukya", "基亚库基亚"),
                ("Omonporch", "Omonporch", "奥蒙波奇"),
                ("Stiltgrounds", "the Six Day Stilt", "六日高跷"),
                ("Red Rock", "Red Rock", "红岩"),
                ("rusted archway", "a rusted archway", "一座锈蚀拱门"),
                ("Rustwell", "the rust wells", "锈井"),
                ("Grit Gate", "Grit Gate", "砂砾门"),
                ("Golgotha", "Golgotha", "戈尔戈萨"),
                ("Bethesda Susa", "Bethesda Susa", "拜塞斯达·苏萨"),
                ("Tomb of the Eaters", "the Tomb of the Eaters", "食者之墓"),
                ("Asphalt Mines", "the asphalt mines", "沥青矿坑"),
                ("City of Bones", "the City of Bones", "白骨城"),
                ("Great Sea", "the Great Asphalt Sea", "大沥青海"),
                ("Tunnels of Ur", "the Tunnels of Ur", "乌尔隧道"),
                ("Swilling Vast", "the Swilling Vast", "痛饮荒原"),
            };
            for (int i = 0; i < landmarks.Length; i++)
            {
                var landmark = landmarks[i];
                const int seed = 73;
                Stat.Rnd = new Random(seed);
                Stat.Rand = new Random(seed + 1);
                Stat.Rnd4 = new Random(seed + 2);
                int years = new Random(seed + 1).Next(2, 7);
                visitRecords.Clear();
                Enter(landmark.Zone);
                var record = visitRecords.Single();
                string expected = chinese ? (i < 3 ? "你来到了" : "你到访了") + landmark.Chinese + "。" + StatusMark
                    : "You journeyed to " + landmark.English + ".";
                Check(record.Text == expected && record.Weight == (i >= 10 ? MuralWeight.VeryLow : MuralWeight.Low),
                    "Wrong original location accomplishment or weight: " + record);
                if (i == 0)
                    Check(record.Gospel.Contains(chinese ? years + "年" : years + " years"), "The Kyakukya captivity lost its original roll.");
                if (i is 7 or 9)
                    Check(record.Mural.Contains(Calendar.GetMonth()) && record.Mural.Contains(Calendar.GetYear().ToString()),
                        "The dated location mural lost its original month or year.");
                string mural = chinese ? HistoricStringExpander.ExpandString(record.Mural) : record.Mural;
                string gospel = chinese ? HistoricStringExpander.ExpandString(record.Gospel, snapshot, history, Random: new Random(seed)) : record.Gospel;
                if (chinese)
                    Check(mural.Contains("苇旅者") && gospel.Contains("苇旅者") && !mural.Any(IsEnglish) && !gospel.Any(IsEnglish)
                        && !mural.Contains('=') && !gospel.Contains('=') && !gospel.Contains("<undefined")
                        && mural.EndsWith(StatusMark, StringComparison.Ordinal) && gospel.EndsWith(StatusMark, StringComparison.Ordinal),
                        "A location mural or gospel retained an English fragment or unbound parameter: " + landmark.Zone + " / " + mural + " / " + gospel);
                else
                    Check(mural.Contains("=name=") && gospel.Contains("=name=") && !mural.Contains(StatusMark) && !gospel.Contains(StatusMark),
                        "The English location visit lost its original history templates.");
                results.Add(string.Join(",", new[] { $"LOC-{1031 + i * 6:000000}", landmark.Zone, record.Text, mural, gospel }.Select(Csv)));
                visitRecords.Clear();
                Enter(landmark.Zone);
                Check(visitRecords.Count == 0, "A repeat location visit bypassed its original gate: " + landmark.Zone);
            }
            VerifyEntryLog();
            var locale = Blank<ModInfo>();
            locale.ID = ScopedStringLoadPatch.ModId;
            WithProbeStringLayer(chinese, () => new[] { Path.Combine(bundle, "QudZhBase.Strings.zh.xml") },
                () => VerifySultanSurface(chinese, game, directory), locale, standaloneOnly: true);
            VerifyRegionDiscovery();
            VerifyRelicQuest();
            File.WriteAllLines(Path.Combine(directory, "harmony-zone-visits-" + (chinese ? "zh" : "en") + ".csv"), results);
            Console.WriteLine("Zone visits: 15 original location gates, 45 generated records, repeated visits, dates, and translated history draws.");
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
            (XRLCore.Core, XRLCore.ParticleManager, GameManager.Instance, WorldFactory._Factory, Stat.Rnd, Stat.Rand, Stat.Rnd4) = previous;
            Gender.Genders = previousGender;
            PronounSet.DefaultPlayer = previousPronouns;
            notesField.SetValue(null, previousNotes);
            visitRecords = null;
            visitLandmark = null;
            visitBlueprint = null;
            visitDepth = 0;
            regionDiscoveryWorld = null;
            regionDiscoveryQuest = null;
            regionDiscoveryActions = null;
            relicRecoveryQuestId = null;
            relicRecoveryLandmark = null;
            stepOutput.Clear();
        }
        static bool IsEnglish(char c) => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z';

        void VerifyRegionDiscovery()
        {
            if (AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.HistoricRegionNamePatch") == null)
                return;
            const string raw = "{{Y|Salt Hills}}";
            string display = chinese ? "{{Y|盐丘}}" : raw;
            string mark = chinese ? StatusMark : "";
            HallelujahJeff.QudZhWorkshopProbe.PlaceText.Remember(raw, "{{Y|盐丘}}" + StatusMark);
            regionDiscoveryWorld = new Zone(5, 5) { ZoneID = "JoppaWorld" };
            regionDiscoveryActions = new List<string>();
            game.ObjectGameState = new Dictionary<string, object> { ["sultanRegionPosition_" + raw] = new Vector2i(2, 3) };
            game.sultanHistory = history;
            Gender.Genders["male"] = new Gender("male", _Subjective: "he", _Objective: "him", _PossessiveAdjective: "his");
            Gender.Genders["female"] = new Gender("female", _Subjective: "she", _Objective: "her", _PossessiveAdjective: "her");
            Prefix(AccessTools.Method(typeof(ZoneManager), nameof(ZoneManager.GetZone), new[] { typeof(string) }), nameof(DiscoveryWorld));
            Prefix(AccessTools.Method(typeof(ZoneManager), nameof(ZoneManager.GetZoneTier), new[] { typeof(string) }), nameof(DiscoveryTier));
            Prefix(AccessTools.Method(typeof(Cell), nameof(Cell.FireEvent), new[] { typeof(string) }), nameof(DiscoveryCellEvent));
            Prefix(AccessTools.Method(typeof(XRLGame), nameof(XRLGame.StartQuest),
                new[] { typeof(Quest), typeof(string), typeof(string), typeof(string) }), nameof(DiscoveryQuest));

            const int seed = 73;
            Stat.Rnd = new Random(seed);
            Stat.Rand = new Random(seed + 1);
            Stat.Rnd4 = new Random(seed + 2);
            var historic = new HistoricEvent();
            historic.SetEventProperty("revealsRegion", raw);
            visitRecords.Clear();
            lastPopup = null;
            historic.PerformRegionReveal();
            var work = regionDiscoveryQuest;
            var step = work?.StepsByID.Values.Single();
            string popup = chinese ? "你发现了" + display + "的位置！" + mark : "You discover the location of " + raw + ".";
            Check(lastPopup == popup && lastPopupLogged && regionDiscoveryActions.SequenceEqual(new[] { "reveal", "quest" })
                && work?.ID == "Visit " + raw && ((VisitSultanDungeonQuestManager)work._Manager).Region == raw && step.XP == 750
                && work.Name == (chinese ? "造访" + display + mark : "Visit " + raw)
                && step.Name == (chinese ? "前往" + display + "的古迹" + mark : "Travel to the historical site of " + raw)
                && historic.GetEventProperty("revealsRegion") == raw && game.GetIntGameState("sultanRegionReveal_" + raw) == 1,
                "Region discovery changed the popup, title, XP, event order or raw quest identity: " + lastPopup + " / " + work?.Name);
            var record = visitRecords.Single();
            string text = chinese ? "你找到了" + display + "的位置。" + mark : "You discovered the location of " + raw + ".";
            string mural = chinese ? HistoricStringExpander.ExpandString(record.Mural) : record.Mural;
            string gospel = chinese ? HistoricStringExpander.ExpandString(record.Gospel, snapshot, history, Random: new Random(seed)) : record.Gospel;
            Check(record.Text == text && record.Weight == MuralWeight.Medium
                && mural.Contains(display) && gospel.Contains(display), "The discovery journal lost its original place or record category: " + record);
            if (chinese)
                Check(new[] { mural, gospel }.All(prose => prose.EndsWith(mark, StringComparison.Ordinal)
                    && !Markup.Strip(prose).Any(IsEnglish) && !prose.Contains('=') && !prose.Contains("<undefined")
                    && prose.IndexOf(mark, StringComparison.Ordinal) == prose.Length - mark.Length),
                    "A discovery mural or gospel retained English, a token, or an inner round marker: " + mural + " / " + gospel);
            else
                Check(!mural.Contains(StatusMark) && !gospel.Contains(StatusMark), "English discovery history acquired Chinese markers.");
            lastPopup = null;
            historic.PerformRegionReveal();
            Check(lastPopup == null && regionDiscoveryActions.Count == 2 && visitRecords.Count == 1,
                "A historic region was revealed and rewarded twice.");
            Console.WriteLine("Historic region discovery: original popup, reveal, quest, identity, XP, mural, gospel and one-time gate verified.");
        }

        void VerifyRelicQuest()
        {
            if (AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.HistoricRelicRecoveryDisplayPatch") == null)
                return;
            const string rawRegion = "{{Y|Salt Hills}}";
            const string rawLocation = "{{C|Reed Keep}}";
            game.PlayerName = chinese ? "苇旅者" : "Wayfarer";
            string region = chinese ? "{{Y|盐丘}}" : rawRegion;
            string location = chinese ? "{{C|芦堡}}" : rawLocation;
            string mark = chinese ? StatusMark : "";
            string bareRelic = chinese ? "绯月护符" : "Crimson Pendant";
            string coloredRelic = "{{G|" + bareRelic + "}}";
            string rawRelic = "the " + coloredRelic;
            HallelujahJeff.QudZhWorkshopProbe.PlaceText.Remember(rawLocation, "{{C|芦堡}}" + StatusMark);
            var historic = new HistoricEvent();
            historic.SetEventProperty("revealsItem", rawRelic);
            historic.SetEventProperty("revealsItemLocation", rawLocation);
            historic.SetEventProperty("revealsItemRegion", rawRegion);
            regionDiscoveryActions.Clear();
            historic.PerformRelicQuestReveal();
            var quest = regionDiscoveryQuest;
            var steps = quest.StepsByID.Values.ToArray();
            var manager = (LocateRelicQuestManager)quest._Manager;
            Check(quest.ID == "Recover the " + bareRelic && manager.QuestID == quest.ID && manager.Relic == rawRelic
                && steps.Length == 2 && steps.All(step => step.XP == 1000)
                && quest.Name == (chinese ? "寻回" + bareRelic + mark : "Recover the " + bareRelic)
                && steps[0].Name == (chinese ? "找到" + region + mark : "Locate " + rawRegion)
                && steps[0].Text == (chinese ? "前往历史遗址" + region + "。" + mark : "Travel to the historical site of " + rawRegion + ".")
                && steps[1].Name == quest.Name
                && steps[1].Text == (chinese ? "在" + location + "寻回" + bareRelic + "。" + mark : "Recover the " + bareRelic + " at " + rawLocation + "."),
                "Relic discovery lost the original quest identity or one of its five visible fields: "
                + quest.Name + " / " + string.Join(" / ", steps.Select(step => step.Name + ", " + step.Text)));
            historic.PerformRelicQuestReveal();
            Check(regionDiscoveryActions.SequenceEqual(new[] { "quest" }) && game.GetIntGameState("sultanItemReveal_" + rawRelic) == 1,
                "A relic discovery bypassed its original one-time key.");

            Prefix(AccessTools.Method(typeof(JournalAPI), nameof(JournalAPI.GetLandmarkNearestPlayer)), nameof(RecoveryLandmark));
            Prefix(AccessTools.Method(typeof(XRLGame), nameof(XRLGame.CompleteQuest)), nameof(RecoveryQuest));
            Prefix(AccessTools.Method(typeof(XRLGame), nameof(XRLGame.FlagSystemsForRemoval)), nameof(SkipConsumedUi));
            game.FinishedQuests = new StringMap<Quest>();
            relicRecoveryLandmark = new JournalMapNote { Text = rawLocation };
            var system = new LocateRelicQuestManager.LocateRelicQuestManagerSystem
            {
                quests = new List<LocateRelicQuestManager.LocateRelicQuestManager_QuestEntry>
                    { new LocateRelicQuestManager.LocateRelicQuestManager_QuestEntry { Relic = rawRelic, QuestID = quest.ID } },
            };
            var relic = new GameObject { Render = new Render { DisplayName = coloredRelic + mark } };
            relic.SetBlueprint(new GameObjectBlueprint { Name = "Fixture historic relic" });
            GC.SuppressFinalize(relic);
            visitRecords.Clear();
            relic.SetStringProperty("RelicName", "other relic");
            system.CheckCompleted(relic);
            Check(relicRecoveryQuestId == null && visitRecords.Count == 0 && system.quests.Count == 1,
                "A nonmatching relic finished the quest.");
            relic.SetStringProperty("RelicName", "the " + rawRelic);
            system.CheckCompleted(relic);
            system.CheckCompleted(relic);
            var record = visitRecords.Single();
            Check(relicRecoveryQuestId == quest.ID && system.quests.Count == 0 && record.Weight == MuralWeight.High
                && record.Text == (chinese ? "你找回了历史遗物「" + coloredRelic + "」。" + mark
                    : "You recovered the historic relic, " + rawRelic + "."),
                "Relic recovery lost its original match, quest completion or its colored object name: " + record);
            string mural = HistoricStringExpander.ExpandString(record.Mural).StartReplace().ForceThirdPerson().ToString();
            string gospel = HistoricStringExpander.ExpandString(record.Gospel, snapshot, history).StartReplace().ForceThirdPerson().ToString();
            Check(mural.Contains(coloredRelic) && gospel.Contains(coloredRelic) && gospel.Contains(location)
                && (chinese ? new[] { mural, gospel }.All(prose => prose.Contains("苇旅者")
                    && !Markup.Strip(prose).Any(IsEnglish) && !prose.Contains("<undefined") && !prose.Contains('=')
                    && prose.IndexOf(mark, StringComparison.Ordinal) == prose.Length - mark.Length)
                    : new[] { mural, gospel }.All(prose => prose.Contains("recovered") && !prose.Contains(StatusMark))),
                "Relic mural or gospel did not render the original name, location and player: " + mural + " / " + gospel);
            results.Add(string.Join(",", new[] { "LOC-006669", rawLocation, record.Text, mural, gospel }.Select(Csv)));

            var previousAccomplishments = JournalAPI.Accomplishments;
            try
            {
                JournalAPI.Accomplishments = new List<JournalAccomplishment> { new JournalAccomplishment { Text = record.Text } };
                string missingGospel = chinese ? "{{W|［缺少圣传文本］}}" + mark : "{{W|[MISSING GOSPEL]}}";
                JournalAPI.WishJournalAccomplishments();
                Check(lastPopupTitle == (chinese ? "纪事" + mark : "Journal") && !lastPopupLogged
                    && lastPopup.Contains(record.Text) && lastPopup.Contains(missingGospel)
                    && lastPopup.Contains(chinese ? "{{W|［缺少壁画文本］}}" + mark : "{{W|[MISSING MURAL]}}"),
                    "Journal report lost its title, fallback or log flag: " + lastPopupTitle + " / " + lastPopup);
                JournalAPI.WishGospelAccomplishments();
                Check(lastPopupTitle == (chinese ? "圣传" + mark : "Gospel") && !lastPopupLogged
                    && lastPopup.Contains(missingGospel), "Gospel report lost its title, fallback or log flag: " + lastPopupTitle + " / " + lastPopup);
            }
            finally
            {
                JournalAPI.Accomplishments = previousAccomplishments;
            }
            Console.WriteLine("Historic relic quest: five display fields, original identity and gates, three recovery records and two journal reports verified.");
        }

        void VerifyEntryLog()
        {
            Prefix(AccessTools.Method(typeof(ZoneManager), nameof(ZoneManager.GetZoneBlueprint), new[] { typeof(string), typeof(int).MakeByRefType() }),
                nameof(LoadVisitBlueprint));
            foreach (string method in new[] { nameof(ZoneManager.ActivateObjects), nameof(ZoneManager.CheckCached),
                nameof(ZoneManager.PaintWater), nameof(ZoneManager.ProcessGoToPartyLeader) })
                Prefix(AccessTools.Method(typeof(ZoneManager), method), nameof(SkipConsumedUi));
            Prefix(AccessTools.Method(typeof(ZoneManager), nameof(ZoneManager.PaintWalls),
                new[] { typeof(Zone), typeof(int), typeof(int), typeof(int), typeof(int) }), nameof(SkipConsumedUi));
            Prefix(AccessTools.Method(typeof(AutoAct), nameof(AutoAct.Interrupt), new[] { typeof(string), typeof(Cell), typeof(GameObject), typeof(bool) }),
                nameof(SkipConsumedUi));
            notesField.SetValue(null, notes);
            var log = new List<string> { "LOC,Display" };
            void Scenario(string world, int depth, string name, string context, string expected, bool custom = false, bool withNotes = false)
            {
                visitBlueprint = new ZoneBlueprint(null) { Name = name, NameContext = context, HasBiomes = false };
                visitDepth = depth;
                var entries = new List<JournalMapNote> { new JournalMapNote { Text = "Hidden fixture", Revealed = false } };
                if (withNotes)
                {
                    entries.Add(new JournalMapNote { Text = "Bethesda Susa", Category = "Historic Sites", Revealed = true });
                    entries.Add(new JournalMapNote { Text = "{{Y|Custom note}}", Category = "Named Locations", Revealed = true });
                }
                stepOutput.Clear();
                var zone = Enter(name, world, custom, entries);
                string stockName = game.ZoneManager.GetZoneDisplayName(zone.ZoneID);
                bool withTime = world == "JoppaWorld";
                string title = chinese ? expected + StatusMark : stockName + (withTime ? ", " + Calendar.GetTime() : "");
                Check(stepOutput.Count == (withNotes ? 2 : 1) && stepOutput[0].Message == title
                    && stepOutput.All(row => row.Channel == "log") && zone.Suspended == false
                    && game.ZoneManager.GetZoneBaseDisplayName(zone.ZoneID, visitBlueprint) == name,
                    "Wrong native zone log or mutated zone identity: " + string.Join(" | ", stepOutput) + " / " + title);
                log.Add((withTime ? "LOC-001119" : "LOC-001120") + "," + Csv(stepOutput[0].Message));
                if (withNotes)
                {
                    string expectedNotes = chinese
                        ? "备注：拜塞斯达·苏萨、{{Y|Custom note}}" + StatusMark
                        : "Notes: Bethesda Susa, {{Y|Custom note}}";
                    Check(stepOutput[1].Message == expectedNotes, "Wrong native area notes, visibility or ordering: " + stepOutput[1].Message);
                    log.Add("LOC-001121," + Csv(stepOutput[1].Message));
                }
                else
                    Check(lastStepLogColor == "C", "The area title lost its original cyan.");
            }
            Scenario("JoppaWorld", 11, "{{Y|Red Rock}}", "Grit Gate", "{{Y|红岩}}（砂砾门），地下第1层，盐日中天", withNotes: true);
            Scenario("ThinWorld", 10, "Bethesda Susa", null, "Bethesda Susa，地表", custom: true);
            Scenario("ThinWorld", 10, "Bethesda Susa", null, "拜塞斯达·苏萨，地表");
            game.StringGameState["QudL10n.RightPanel.PresentedPlace.Quiet Ford"] = "静渡";
            Scenario("JoppaWorld", 9, "", "Quiet Ford", "静渡，地上第1层，盐日中天");
            File.WriteAllLines(Path.Combine(directory, "harmony-zone-entry-" + (chinese ? "zh" : "en") + ".csv"), log);
            Console.WriteLine("Zone entry log: typed titles, surface and strata, authored names, and revealed map notes in original order.");
        }
    }

    private static void VerifyRevisedHistoryLeaves(bool chinese, HistoricEntitySnapshot snapshot, string auditDirectory)
    {
        var indexByPath = new (string Path, int[] Indices)[]
        {
            ("commonPhrases.allThroughout", new[] { 1, 2 }), ("commonPhrases.band", new[] { 0, 2 }),
            ("commonPhrases.finesse", new[] { 0, 1, 7 }), ("commonPhrases.fromThenOn", new[] { 2 }),
            ("commonPhrases.inHonorOf", new[] { 0, 1, 3, 4 }), ("commonPhrases.lostInTavern", new[] { 0, 3 }),
            ("commonPhrases.oneStarryNight", new[] { 3 }), ("elements.chance.murdermethods", new[] { 1 }),
            ("instancesOf.abdicate", new[] { 1 }), ("instancesOf.fakedDeath", new[] { 0 }),
            ("instancesOf.illness", new[] { 4, 8 }), ("instancesOf.sultanKnownFor", new[] { 1 }),
            ("myth.mythicPrepPlaces", new[] { 1, 3, 4 }),
        };
        var stock = HistoricSpice.root;
        var resource = chinese ? stock["nativeTemplateReview"] : stock;
        static JArray Pool(JToken root, string path) => (JArray)path.Split('.').Aggregate(root, (node, segment) => node[segment]);
        string Render(string template) => template.StartReplace().AddSpiceEntity(snapshot).ToString();
        static string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
        var rows = new List<string> { "Path,Index,Stock,Loaded,Rendered" };
        var random = Stat.Rnd4;
        try
        {
            foreach (var (path, indices) in indexByPath)
            {
                JArray original = Pool(stock, path);
                JArray active = Pool(resource, path);
                Check(active.Count == original.Count, "Reviewed leaf changed the size of " + path);
                foreach (int index in indices)
                {
                    int seed = Enumerable.Range(0, 4096).First(value => new Random(value).Next(0, active.Count) == index);
                    string leaf = (string)active[index];
                    Stat.Rnd4 = new Random(seed);
                    Stat.Rnd4.Next(0, active.Count);
                    string expected = Render(leaf);
                    int next = Stat.Rnd4.Next();
                    Stat.Rnd4 = new Random(seed);
                    string prefix = chinese ? "=spice:nativeTemplateReview." : "=spice:";
                    string shown = Render(prefix + path + ".!random=");
                    Check(shown == expected && Stat.Rnd4.Next() == next && !shown.Contains("<undefined") && !shown.Contains("=spice"),
                        "Original leaf selection or recursive rendering changed at " + path + "/" + index + ": " + shown);
                    Check(!chinese || HasChinese(shown) && !Regex.IsMatch(Markup.Strip(shown), @"[A-Za-z]"),
                        "Chinese history leaf contains an English fragment: " + shown);
                    rows.Add(string.Join(",", Csv(path), index.ToString(), Csv((string)original[index]), Csv(leaf), Csv(shown)));
                }
            }
        }
        finally
        {
            Stat.Rnd4 = random;
        }
        Check(rows.Count == 25, "Expected all 24 revised history vocabulary positions.");
        File.WriteAllLines(Path.Combine(auditDirectory, "harmony-revised-history-leaves-" + (chinese ? "zh" : "en") + ".csv"), rows);
        System.Console.WriteLine("History vocabulary revisions: 24 stock indices, recursive parameters and original random draws rendered.");
    }

    private static void VerifyMarriageAndProfessionSpice(bool chinese, string catalog, string auditDirectory,
        Func<string, string, string, HistoricEvent> create)
    {
        var resources = XElement.Load(catalog).Elements("string").ToLookup(row => (string)row.Attribute("Context"));
        ReplaceBuilder Frame(string context, HistoricEvent entry)
            => Strings._T(context, (string)resources[context].Single().Attribute("ID")).AddSpiceEntity(entry.GetSnapshot());
        var stock = HistoricSpice.root;
        var review = chinese ? stock["nativeTemplateReview"] : stock;
        var faction = new Faction("Chronicle-Faction-Fixture", Visibility: false, DisplayName: chinese ? "盐裔" : "Salt Folk");
        string spouse = chinese ? "{{Y|苇歌}}" : "{{Y|Reedsong}}";
        string gift = chinese ? "同心佩" : "Unity Pendant";
        var rows = new List<string> { "Pool,Index,Stock,Displayed,FrameA,FrameB,ExtraFrame" };
        static string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
        static bool Complete(string text)
            => HasChinese(text) && text.EndsWith(StatusMark, StringComparison.Ordinal) && text.Count(c => c == '〔') == 1
                && !Regex.IsMatch(Markup.Strip(text), @"[A-Za-z]|<undefined|=spice");
        (string Text, int Next) Draw(int seed, Func<string> action)
        {
            Stat.Rnd4 = new Random(seed);
            string output = action();
            return (output, Stat.Rnd4.Next());
        }
        void Record(string group, int index, string stockText, string shown, string first, string second, string extra)
            => rows.Add(string.Join(",", new[] { group, index.ToString(), stockText, shown, first, second, extra }.Select(Csv)));

        int weddingCount = 0;
        foreach (var element in ((JObject)stock["elements"]).Properties().Where(node => node.Value["weddingConditions"] is JArray))
        {
            var entry = create("reviewed-wedding-" + element.Name, element.Name, "glassblower");
            var pool = (JArray)element.Value["weddingConditions"];
            Check(pool.Count == 4 && ((JArray)review["elements"][element.Name]["weddingConditions"]).Count == pool.Count,
                "The wedding condition slots changed for " + element.Name);
            var query = new[] { "spice.elements", element.Name, "weddingConditions.!random" };
            for (int index = 0; index < pool.Count; index++)
            {
                int seed = Enumerable.Range(0, 1024).First(value => new Random(value).Next(0, pool.Count) == index);
                var original = Draw(seed, () => entry.Expand(query));
                var current = Draw(seed, () => HallelujahJeff.QudZhWorkshopProbe.ChronicleSpicePatch.Annal(entry, query, "LOC-017949"));
                Check(original.Next == current.Next && (chinese ? HasChinese(current.Text) && !Regex.IsMatch(current.Text, @"[A-Za-z]|<undefined")
                    : original.Text == current.Text), "Wedding condition missed an indexed leaf or consumed different RNG: " + element.Name + "/" + index);
                string factionGospel = Frame("HistoricEntity Marry gospel faction friend", entry).SetArgument("weddingConditions", current.Text)
                    .SetArgument("spouseName", spouse).SetArgument("faction", faction).ToString();
                string tradeGospel = Frame("HistoricEntity Marry gospel profession friend", entry).SetArgument("weddingConditions", current.Text)
                    .SetArgument("spouseName", spouse).AddSpiceVariable("$profession", "glassblower").ToString();
                string appendix = Frame("HistoricEntity Marry gospel appendix faction friend", entry).SetArgument("gospel", factionGospel)
                    .SetArgument("itemName", gift).SetArgument("faction", faction).ToString();
                Check(factionGospel.Contains(spouse) && tradeGospel.Contains(spouse) && appendix.Contains(gift)
                    && (chinese ? Complete(factionGospel) && Complete(tradeGospel) && Complete(appendix)
                        && factionGospel.StartsWith(current.Text, StringComparison.Ordinal) && tradeGospel.StartsWith(current.Text, StringComparison.Ordinal)
                        && tradeGospel.Contains("玻璃吹制匠") && (appendix.Contains("这场婚礼") || appendix.Contains("为表达谢意"))
                        : factionGospel.Contains("by marrying") && tradeGospel.Contains("by marrying")
                            && appendix.Contains("wedding gift") && !appendix.Contains(StatusMark)),
                    "Marriage output lost its local condition, spouses, gift or mode: " + element.Name + "/" + index + " " + appendix);
                Record("elements." + element.Name + ".weddingConditions", index, original.Text, current.Text, factionGospel, tradeGospel, appendix);
                weddingCount++;
            }
            if (element.Name == "salt")
            {
                string[] days = { "两", "三", "四", "五", "六", "七", "八", "九", "十" };
                var numbers = (JArray)stock["instancesOf"]["twoToTen"];
                Check(numbers.Count == days.Length, "The original salt wedding day pool changed.");
                for (int index = 0; index < days.Length; index++)
                {
                    int seed = Enumerable.Range(0, 1024).First(value =>
                    {
                        var random = new Random(value);
                        return random.Next(0, pool.Count) == 0 && random.Next(0, days.Length) == index;
                    });
                    var original = Draw(seed, () => entry.Expand(query));
                    var current = Draw(seed, () => HallelujahJeff.QudZhWorkshopProbe.ChronicleSpicePatch.Annal(entry, query, "LOC-017949"));
                    string phrase = chinese ? "一连" + days[index] + "天滴水未沾之后" : original.Text;
                    string gospel = Frame("HistoricEntity Marry gospel faction friend", entry)
                        .SetArgument("weddingConditions", current.Text).SetArgument("spouseName", spouse)
                        .SetArgument("faction", faction).ToString();
                    Check(original.Text.Contains("for " + numbers[index] + " days") && original.Next == current.Next
                        && current.Text == phrase && gospel.IndexOf(phrase, StringComparison.OrdinalIgnoreCase) >= 0 && gospel.Contains(spouse)
                        && (chinese ? Complete(gospel) : !gospel.Contains(StatusMark)),
                        "Salt wedding days changed a random slot or missed the gospel: " + index + " / " + gospel);
                    Record("instancesOf.twoToTen", index, original.Text, current.Text, gospel, "", "");
                }
            }
            if (chinese && element.Name == "might")
            {
                string[] methods = { "杀死一名仇敌后", "亲手扼死一名仇敌后", "杀死一名仇敌，灭其全族后" };
                for (int index = 0; index < methods.Length; index++)
                {
                    int seed = Enumerable.Range(0, 1024).First(value =>
                    {
                        var random = new Random(value);
                        return random.Next(0, pool.Count) == 0 && random.Next(0, methods.Length) == index;
                    });
                    var original = Draw(seed, () => entry.Expand(query));
                    var current = Draw(seed, () => HallelujahJeff.QudZhWorkshopProbe.ChronicleSpicePatch.Annal(entry, query, "LOC-017949"));
                    Check(current.Text.EndsWith(methods[index], StringComparison.Ordinal) && current.Next == original.Next
                        && (index != 0 || current.Text.StartsWith("用", StringComparison.Ordinal)), "Wrong indexed wedding deed: " + current.Text);
                }
            }
        }
        Check(weddingCount == 44, "Expected 44 original wedding condition slots.");
        int actionCount = 0;
        const string professionQuery = "spice.professions.entity@profession.actions.!random";
        const string actionContext = "HistoricEvent MeetFactions professionAction";
        foreach (var profession in ((JObject)stock["professions"]).Properties().Where(node => node.Value["actions"] is JArray))
        {
            var entry = create("reviewed-profession-" + profession.Name, "glass", profession.Name);
            Check(((JArray)profession.Value["actions"]).Count == 1 && ((JArray)review["professions"][profession.Name]["actions"]).Count == 1,
                "The stock action no longer has one indexed leaf: " + profession.Name);
            var original = Draw(43, () => entry.Expand(professionQuery));
            var bySnapshot = Draw(43, () => HallelujahJeff.QudZhWorkshopProbe.ChronicleSpicePatch.Annal(entry, new[] { professionQuery }, "LOC-017950"));
            var byArgument = Draw(43, () => Frame(actionContext, entry).AddSpiceVariable("$profession", profession.Name).ToString());
            Check(bySnapshot.Text == byArgument.Text && bySnapshot.Next == original.Next
                && (chinese ? HasChinese(bySnapshot.Text) && !Regex.IsMatch(bySnapshot.Text, @"[A-Za-z]|<undefined") : bySnapshot.Text == original.Text),
                "The two stock profession action producers disagree: " + profession.Name + " / " + bySnapshot.Text + " / " + byArgument.Text);
            string prefix = chinese ? "在盐境深处" : "deep in Salt Realm";
            string location = chinese ? "{{C|泪湖}}" : "{{C|Lake of Tears}}";
            string Gospel(string context) => Frame(context, entry).SetArgument("prefix", prefix).SetArgument("newLocation", location)
                .SetArgument("faction", faction).SetArgument("professionAction", bySnapshot.Text).ToString();
            string gospel = Gospel("HistoricEvent MeetFaction gospel");
            string inscription = Gospel("HistoricEvent MeetFaction tombInscription");
            Check(gospel.Contains(bySnapshot.Text) && inscription.Contains(bySnapshot.Text) && gospel.Contains(location) && inscription.Contains(location)
                && (chinese ? Complete(gospel) && Complete(inscription) && !inscription.Contains("令其归顺") && !inscription.Contains("野生的")
                    : !gospel.Contains(StatusMark) && !inscription.Contains(StatusMark)),
                "MeetFaction's original gospel or inscription lost the profession action: " + gospel + " / " + inscription);
            Record("professions." + profession.Name + ".actions", 0, original.Text, bySnapshot.Text, gospel, inscription, "");
            actionCount++;
        }
        Check(actionCount == 21, "Expected 21 original profession action slots.");
        File.WriteAllLines(Path.Combine(auditDirectory, "harmony-marriage-profession-" + (chinese ? "zh" : "en") + ".csv"), rows);
        System.Console.WriteLine("Marriage and profession: 44 wedding conditions, all nine salt wedding day counts, 21 profession actions and original draw streams verified.");
    }

    private static void VerifyAnnalWordDisplays(bool chinese, string catalog, HistoricEvent entry, string auditDirectory)
    {
        var rows = XElement.Load(catalog).Elements("string").ToArray();
        IEnumerable<string> Keys(string context) => rows.Where(row => (string)row.Attribute("Context") == context)
            .Select(row => (string)row.Attribute("ID"));
        ReplaceBuilder Template(string scope, string id) => Strings._T(scope, id).AddSpiceEntity(entry.GetSnapshot());
        const string forge = "HistoricEvent ForgeItem gospel";
        foreach (string key in Keys(forge))
        {
            string gospel = Template(forge, key).SetArgument("prefix", "A site").AddSpiceVariable("$profession", "glassblower")
                .SetArgument("item", "sword").SetArgument("itemDescriptionAdjective", "glazed").SetArgument("itemDescriptionNoun", "prism")
                .ToString();
            Check(chinese ? gospel.Contains("剑") && gospel.Contains("上釉的棱镜")
                : gospel.Contains("sword") && gospel.Contains("glazed") && gospel.Contains("prism"),
                "The forge chronicle did not render its original item fields: " + gospel);
        }

        const string tavern = "HistoricEvent LoseItemAtTavern gospel";
        string buy = Keys(tavern).Single(key => key.Contains("=itemType="));
        string lost = Template(tavern, buy).SetArgument("region", "盐丘").SetArgument("location", "乔帕")
            .SetArgument("itemDescription", "glazed").SetArgument("itemType", "helm").SetArgument("itemName", "兰石")
            .ToString();
        Check(lost.Contains(chinese ? "上釉的头盔" : "glazed helm"), "The tavern chronicle used the wrong adjective or item type: " + lost);

        var spice = HistoricSpice.root;
        int ranks = 0;
        foreach (var profession in ((JObject)spice["professions"]).Properties())
        {
            if (profession.Value["training"] == null)
                continue;
            string raw = entry.Expand("spice.professions", profession.Name, "training");
            Check(raw == (string)profession.Value["training"], "The original profession rank changed: " + raw);
            if (chinese)
                Check(HasChinese("=rank|reviewZhChronicleWord=".StartReplace().SetArgument("rank", raw).ToString()),
                    "Missing profession rank translation: " + raw);
            for (int draw = 0; draw < 16; draw++)
            {
                string item = entry.Expand("spice.professions", profession.Name, "items.!random");
                if (chinese)
                    Check(HasChinese("=item|reviewZhChronicleWord=".StartReplace().SetArgument("item", item).ToString()),
                        "Missing forge item type translation: " + item);
            }
            ranks++;
        }
        const string chariot = "HistoricEvent ChariotDrivesOffCliff Gospel";
        string apprentice = Template(chariot, Keys(chariot).Single(key => key.Contains("=professionRank=")))
            .AddSpiceVariable("$profession", "glassblower").SetArgument("region", "盐丘")
            .SetArgument("drivenReason", "车轮脱落").SetArgument("professionRank", "apprentice").ToString();
        Check(apprentice.Contains(chinese ? "学徒" : "apprentice"), "Profession rank did not reach the chariot chronicle.");

        string[] categories = { "weapons", "armor", "misc" };
        var stockTypes = (JArray)spice["items"]["types"];
        Check(stockTypes.Values<string>().SequenceEqual(categories.Select(category => "=spice:items." + category + ".!random=")),
            "The original tavern item type selection no longer routes through the three expected pools.");
        var pools = categories.Select(category => (JArray)spice["items"][category]).ToArray();
        var chosen = new HashSet<(int Pool, int Index)>();
        var byType = new List<string> { "Pool,Index,Raw,Display" };
        static string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
        var currentRandom = Stat.Rnd4;
        try
        {
            for (int seed = 0; seed < 1024 && chosen.Count < 14; seed++)
            {
                var reference = new Random(seed);
                int group = reference.Next(0, pools.Length);
                int index = reference.Next(0, pools[group].Count);
                if (!chosen.Add((group, index)))
                    continue;
                Stat.Rnd4 = new Random(seed);
                string raw = entry.Expand("spice.items.types.!random");
                Check(raw == (string)pools[group][index] && Stat.Rnd4.Next() == reference.Next(),
                    "The original item pool selection changed: " + raw);
                string item = chinese ? "=item|reviewZhChronicleWord=".StartReplace().SetArgument("item", raw).ToString() : raw;
                string display = Template(tavern, buy).SetArgument("region", "盐丘").SetArgument("location", "乔帕")
                    .SetArgument("itemDescription", "glazed").SetArgument("itemType", raw).SetArgument("itemName", "兰石").ToString();
                Check(display.Contains((chinese ? "上釉的" : "glazed ") + item) && (!chinese || HasChinese(item)),
                    "The native tavern gospel did not render the selected item type: " + display);
                byType.Add(string.Join(",", "items." + categories[group], index.ToString(), Csv(raw), Csv(display)));
            }
        }
        finally
        {
            Stat.Rnd4 = currentRandom;
        }
        File.WriteAllLines(Path.Combine(auditDirectory, "harmony-tavern-item-types-" + (chinese ? "zh" : "en") + ".csv"), byType);
        int colors = 0;
        const string sky = "HistoricEvent UnderWeirdSky cognomen";
        var noun = new GenderedNoun("iron gauntlet", new Gender("neuter"));
        foreach (string color in spice["colors"].Values<string>())
        {
            foreach (string key in Keys(sky))
            {
                string label = Template(sky, key).SetArgument("color", color).SetArgument("elementNoun", noun).ToString();
                Check(chinese ? label.Contains("护手") && !label.Any(c => c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z')
                    : label.Contains(color, StringComparison.OrdinalIgnoreCase),
                    "Cognomen lost the translated color or physical noun: " + label);
            }
            colors++;
        }
        Check(ranks == 21 && chosen.Count == 14 && colors == 34, "Incomplete original chronicle vocabulary checks.");
        System.Console.WriteLine("Historical vocabulary: forge and tavern terms, 21 professions, 14 item types and 34 colors.");
        System.Console.WriteLine("Tavern items: 14 stock leaves reached the native gospel template through three original type pools.");
    }
}
