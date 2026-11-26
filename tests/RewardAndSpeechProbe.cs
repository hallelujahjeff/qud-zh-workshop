using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using HistoryKit;
using Newtonsoft.Json.Linq;
using Qud.API;
using XRL;
using XRL.Annals;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Core;
using XRL.Language;
using XRL.Liquids;
using XRL.Rules;
using XRL.UI;
using XRL.World;
using XRL.World.Conversations;
using XRL.World.Conversations.Parts;
using XRL.World.Effects;
using XRL.World.Parts;
using XRL.World.Parts.Mutation;
using XRL.World.Text;
using XRL.World.Tinkering;
using XRL.World.ZoneParts;
using Strings = XRL.Language.Strings;

internal static partial class QuestPreviewProbe
{
    private static GameObject rewardRecipient;
    private static GameObject rewardItem;
    private static GameObjectFactory rewardFactory;
    private static readonly List<string> rewardGrants = new List<string>();
    private static string rewardMenuTitle;
    private static bool rewardMenuAllowEscape;
    private static int rewardMenuSelection;
    private static Dictionary<string, GameObject> receiptObjects;
    private static GameObject selectedReceipt;
    private static readonly List<GameObject> receiptDiscards = new List<GameObject>();
    private static GameObject transferItem;
    private static GameObject transferRecipient;
    private static bool acceptsTransfer;
    private static readonly List<GameObject> transferReceivers = new();
    private static GameObject speechSource;
    private static bool speechAudible;
    private static bool joppaSpeechActive;
    private static readonly List<(string Expectation, string Text, bool Dialog)> joppaSpeech = new();
    private static int curseAchievement, curseJournal;

    private static bool CaptureWaterCurseAchievement(AchievementInfo __instance)
    {
        Check(__instance == Achievement.VIOLATE_WATER_RITUAL, "The curse unlocked a different achievement.");
        curseAchievement++;
        return false;
    }

    private static bool CaptureWaterCurseJournal(MuralCategory muralCategory, MuralWeight muralWeight)
    {
        Check(muralCategory == MuralCategory.Slays && muralWeight == MuralWeight.High, "The water curse changed the original journal record.");
        curseJournal++;
        return false;
    }

    private static void VerifyWaterRitualCurse(bool chinese, GameObject player, string catalog)
    {
        var original = AccessTools.DeclaredMethod(typeof(GivesRep), nameof(GivesRep.HandleEvent), new[] { typeof(BeforeDeathRemovalEvent) });
        var code = PatchProcessor.GetCurrentInstructions(original);
        foreach (string method in new[] { "Header", "Body" })
            Check(code.Count(op => op.Calls(AccessTools.DeclaredMethod(typeof(WaterRitualCursePopupPatch), method))) == 1,
                "Wrong water ritual curse binding: " + method);
        var fixture = new Harmony("hallelujahjeff.qud.zh.water-curse.fixture");
        void Prefix(MethodBase target, string method) => fixture.Patch(target,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), method)));
        var table = AccessTools.Field(typeof(Factions), "FactionTable");
        var list = AccessTools.Field(typeof(Factions), "FactionList");
        var oldTable = table.GetValue(null);
        var oldList = list.GetValue(null);
        var oldRep = The.Game.PlayerReputation;
        var oldRandom = Stat.Rnd;
        var oldSpice = HistoricSpice.root["nativeTemplateReview"]?.DeepClone();
        var factions = new[] {
            new Faction { Name = "WaterCurseFixtureFirst", DisplayName = chinese ? "青苇守卫" : "the reed guards", Plural = true },
            new Faction { Name = "WaterCurseFixtureSecond", DisplayName = chinese ? "苇泽行商" : "the marsh traders", Plural = true },
            new Faction { Name = "WaterCurseFixtureHidden", DisplayName = "hidden faction", Visible = false },
            new Faction { Name = "WaterCurseFixtureHostile", DisplayName = "hostile faction", HatesPlayer = true },
        };
        var kith = CookbookObject("Curse victim fixture", chinese ? "{{Y|结契的水亲}}" : "{{Y|water-sib}}");
        kith.GenderName = "neuter";
        kith.Brain = new Brain { ParentObject = kith };
        try
        {
            table.SetValue(null, factions.ToDictionary(faction => faction.Name));
            list.SetValue(null, factions.ToList());
            if (chinese)
            {
                var overlay = JObject.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(catalog), "historyspice.qudzh.json")));
                HistoricSpice.root["nativeTemplateReview"] = overlay["spice"]["nativeTemplateReview"].DeepClone();
            }
            The.Game.PlayerReputation = new Reputation();
            foreach (var faction in factions)
                The.Game.PlayerReputation.ReputationValues[faction.Name] = 0;
            Prefix(AccessTools.DeclaredMethod(typeof(AchievementInfo), nameof(AchievementInfo.Unlock)), nameof(CaptureWaterCurseAchievement));
            Prefix(AccessTools.Method(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment)), nameof(CaptureWaterCurseJournal));
            Prefix(AccessTools.Method(typeof(Popup), nameof(Popup.Show)), nameof(CaptureConfiguredPopup));
            var part = new GivesRep { ParentObject = kith, wasParleyed = true };
            Stat.Rnd = new Random(113);
            int[] expectedLosses = { -GivesRep.VaryRep(-100), -GivesRep.VaryRep(-100) };
            Stat.Rnd = new Random(113);
            curseAchievement = curseJournal = 0;
            lastPopup = null;
            var evt = new BeforeDeathRemovalEvent { Killer = player };
            Check(part.HandleEvent(evt) && curseAchievement == 1 && curseJournal == 1 && lastPopup != null,
                "The original curse event did not show one popup, achievement and journal record.");
            string header = chinese ? "你杀死了结契的水亲，背弃了水礼的盟约，就此受到诅咒。"
                : "You violated the covenant of the water ritual and killed your bonded kith. You are cursed.";
            Check(lastPopup.StartsWith(header + "\n\n") && !lastPopup.Contains(factions[2].DisplayName)
                && !lastPopup.Contains(factions[3].DisplayName), "Wrong curse text or hidden faction visibility: " + lastPopup);
            for (int i = 0; i < expectedLosses.Length; i++)
            {
                int loss = expectedLosses[i];
                string faction = "{{C|" + factions[i].GetFormattedName() + "}}";
                string expected = chinese ? "你在" + faction + "的声望下降了{{R|" + loss + "}}点"
                    : "Your reputation with " + faction + " decreased by {{R|" + loss + "}}";
                Check(lastPopup.Contains(expected) && The.Game.PlayerReputation.Get(factions[i]) == -loss,
                    "Wrong curse reputation change: " + lastPopup + " / " + expected);
            }
            Check(lastPopup.IndexOf(factions[0].GetFormattedName(), StringComparison.Ordinal)
                < lastPopup.IndexOf(factions[1].GetFormattedName(), StringComparison.Ordinal)
                && The.Game.PlayerReputation.Get(factions[2]) == 0 && The.Game.PlayerReputation.Get(factions[3]) == 0
                && (chinese ? lastPopup.EndsWith(StatusMark) && lastPopup.IndexOf(StatusMark, StringComparison.Ordinal) == lastPopup.LastIndexOf(StatusMark, StringComparison.Ordinal)
                    : !lastPopup.Contains(StatusMark)), "Wrong curse faction order, standing, or marker.");
            lastPopup = null;
            Check(part.HandleEvent(evt) && lastPopup == null && curseAchievement == 1 && curseJournal == 1,
                "The same death re-emitted a curse.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            table.SetValue(null, oldTable);
            list.SetValue(null, oldList);
            The.Game.PlayerReputation = oldRep;
            if (chinese && oldSpice == null)
                HistoricSpice.root.Remove("nativeTemplateReview");
            else if (chinese)
                HistoricSpice.root["nativeTemplateReview"] = oldSpice;
            Stat.Rnd = oldRandom;
            lastPopup = null;
        }
        System.Console.WriteLine("Water ritual curse: original faction penalties, popup order, achievement, and journal record.");
    }
    private static readonly List<(string Text, bool IgnoreVisibility)> speechParticles = new List<(string, bool)>();
    private static Queue<int> councilSelection;
    private static readonly List<(string Title, string[] Options, char[] Keys)> councilMenus = new();
    private static List<string> councilActions;
    private static GameObject councilHeirloom;
    private static string conversationGate;
    private static List<(int, int)> librarySelection;
    private static List<(GameObject Book, int Count)> librarySplits;
    private static List<GameObject> libraryReceived;
    private static bool libraryAccept;
    private static int? libraryXP;
    private static (string Title, string[] Rows, int[] Stacks) libraryMenu;
    private static List<(string Text, string Mural, string Gospel)> libraryRecords;

    private static bool CaptureConversationFailure(string Message)
    {
        lastPopup = Message;
        return false;
    }

    private static bool ConversationPredicate(MethodBase __originalMethod, ref bool __result)
    {
        __result = __originalMethod.Name switch
        {
            nameof(GameObject.TestCharge) => conversationGate != "charge",
            nameof(GameObject.CanMakeTelepathicContactWith) => conversationGate != "contact",
            _ => __originalMethod.Name == conversationGate,
        };
        return false;
    }

    private static bool ConversationResponsiveness(out string Message, ref bool __result)
    {
        __result = conversationGate != "custom response";
        Message = __result ? null : "Fixture response.";
        return false;
    }

    private static bool ConversationStart(out string FailureMessage, ref bool __result)
    {
        __result = conversationGate is not ("blocked" or "custom start");
        FailureMessage = conversationGate == "custom start" ? "Fixture gate." : null;
        return false;
    }

    private static bool StockMentalContactPunctuation(string OldMessage, string NewMessage, string Location, ref string __result)
    {
        if (Location != "ConversationScript, Cant Mentally Contact" || OldMessage != NewMessage + ".")
            return true;
        __result = NewMessage;
        return false;
    }

    private static bool PickCouncilOption(string Intro, IReadOnlyList<string> Options, IReadOnlyList<char> Hotkeys, ref int __result)
    {
        councilMenus.Add((Intro, Options.ToArray(), Hotkeys?.ToArray()));
        __result = councilSelection.Dequeue();
        return false;
    }

    private static bool CouncilReputation(string Faction, int Amount, string Type, ref float __result)
    {
        councilActions.Add(Faction + ":" + Amount + ":" + Type);
        __result = Amount;
        return false;
    }

    private static bool CouncilHeirloom(ref GameObject __result)
    {
        __result = councilHeirloom;
        return false;
    }

    private static bool CouncilReceive(GameObject Object, ref bool __result)
    {
        Check(Object == councilHeirloom, "The original council transferred a different heirloom.");
        councilActions.Add("received");
        __result = true;
        return false;
    }

    private static bool CouncilFinish(string QuestID, string QuestStepList, ref bool __result)
    {
        councilActions.Add(QuestID + "/" + QuestStepList);
        __result = true;
        return false;
    }

    [HarmonyPatch(typeof(GameObjectFactory), nameof(GameObjectFactory.Factory), MethodType.Getter)]
    private static class RewardFactoryProbe
    {
        private static bool Prefix(ref GameObjectFactory __result)
        {
            if (rewardFactory == null)
                return true;
            __result = rewardFactory;
            return false;
        }
    }

    [HarmonyPatch(typeof(GameObjectFactory), nameof(GameObjectFactory.CreateObject), new[] { typeof(string) })]
    private static class RewardCreationProbe
    {
        private static bool Prefix(GameObjectFactory __instance, string ObjectBlueprint, ref GameObject __result)
        {
            if (__instance != rewardFactory)
                return true;
            Check(ObjectBlueprint == "Dagger3", "The quest selected a different item blueprint.");
            __result = rewardItem;
            return false;
        }
    }

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.ReceiveObject), new[] { typeof(GameObject), typeof(bool), typeof(string) })]
    private static class ReceivedItemProbe
    {
        private static bool Prefix(GameObject __instance, GameObject Object, ref bool __result)
        {
            if (__instance != rewardRecipient)
                return true;
            Check(Object == rewardItem || receiptObjects?.ContainsValue(Object) == true, "The quest granted a different item.");
            rewardGrants.Add(Object.DisplayName);
            __result = true;
            return false;
        }
    }

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.Create), new[] { typeof(string), typeof(int), typeof(int), typeof(string),
        typeof(Action<GameObject>), typeof(Action<GameObject>), typeof(string), typeof(List<GameObject>) })]
    private static class ReceiptItemCreationProbe
    {
        private static bool Prefix(string Blueprint, ref GameObject __result)
        {
            if (receiptObjects == null)
                return true;
            Check(receiptObjects.ContainsKey(Blueprint), "Unexpected conversation grant blueprint: " + Blueprint);
            __result = receiptObjects[Blueprint];
            return false;
        }
    }

    [HarmonyPatch(typeof(Popup), nameof(Popup.PickGameObject))]
    private static class ReceiptItemPickProbe
    {
        private static bool Prefix(string Title, IList<GameObject> Objects, bool AllowEscape, ref GameObject __result)
        {
            if (receiptObjects == null)
                return true;
            Check(Objects.SequenceEqual(receiptObjects.Values) && !AllowEscape, "Conversation reward options were reordered or changed.");
            rewardMenuTitle = Title;
            __result = selectedReceipt;
            return false;
        }
    }

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.Obliterate))]
    private static class ReceiptItemDiscardProbe
    {
        private static bool Prefix(GameObject __instance, ref bool __result)
        {
            if (receiptObjects?.ContainsValue(__instance) != true)
                return true;
            receiptDiscards.Add(__instance);
            __result = true;
            return false;
        }
    }

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.ReceiveObject), new[] { typeof(string), typeof(bool),
        typeof(int), typeof(int), typeof(string), typeof(Action<GameObject>), typeof(Action<GameObject>), typeof(string) })]
    private static class ReceivedScrapProbe
    {
        private static bool Prefix(GameObject __instance, string Blueprint, ref bool __result)
        {
            if (__instance != rewardRecipient)
                return true;
            rewardGrants.Add(Blueprint);
            __result = true;
            return false;
        }
    }

    [HarmonyPatch(typeof(Popup), nameof(Popup.PickOption))]
    private static class RewardMenuProbe
    {
        private static bool Prefix(string Title, IReadOnlyList<string> Options, IReadOnlyList<char> Hotkeys,
            bool AllowEscape, ref int __result)
        {
            if (rewardFactory == null)
                return true;
            Check(Options.SequenceEqual(new[] { rewardItem.DisplayName }) && Hotkeys.SequenceEqual(new[] { 'a' }),
                "The original reward menu options or hotkeys changed.");
            rewardMenuTitle = Title;
            rewardMenuAllowEscape = AllowEscape;
            __result = rewardMenuSelection;
            return false;
        }
    }

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.IsAudible), new[] { typeof(GameObject), typeof(int) })]
    private static class SpeechAudibilityProbe
    {
        private static bool Prefix(GameObject __instance, ref bool __result)
        {
            if (__instance != speechSource)
                return true;
            __result = speechAudible;
            return false;
        }
    }

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.ParticleText), new[] { typeof(string), typeof(bool) })]
    private static class SpeechParticleProbe
    {
        private static bool Prefix(GameObject __instance, string Text, bool IgnoreVisibility)
        {
            if (__instance != speechSource)
                return true;
            speechParticles.Add((Text, IgnoreVisibility));
            return false;
        }
    }

    private static void VerifyRewardAndSpeech(bool chinese, GameObject player, GameObject zealotObject, string workshop, string catalog)
    {
        if (AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.KithAndKinRewardPatch") == null)
            return;
        VerifyWaterRitualCurse(chinese, player, catalog);

        var finale = new KithAndKinFinale();
        const string dagger = "{{C|fixture dagger}}";
        rewardItem = Blank<GameObject>();
        GC.SuppressFinalize(rewardItem);
        rewardItem.PartsList = new PartRack(4);
        rewardItem.Render = new Render { DisplayName = dagger };
        rewardRecipient = player;
        rewardFactory = Blank<GameObjectFactory>();
        var outcome = new HindrenQuestOutcome { thief = "keh", motive = "violence", circumstance = "craft" };
        AccessTools.Field(typeof(KithAndKinFinale), "Outcome").SetValue(finale, outcome);
        try
        {
            string heading = chinese ? "感谢你的帮助，你获得了以下奖励：" : "In return for your service, you receive:";
            string[] rows = chinese
                ? new[] { "失灵的能量继电器 ×1", "烧坏的处理核心 ×1", "破裂的机器人外壳 ×2" + StatusMark }
                : new[] { "failed energy relay x1", "fried processing core x1", "cracked robotics housing x2" };
            foreach (string circumstance in new[] { "craft", "neutral" })
            {
                outcome.circumstance = circumstance;
                rewardGrants.Clear();
                lastPopup = null;
                finale.Reward();
                bool scrap = circumstance == "craft";
                string expected = heading + "\n\n" + dagger + (scrap ? "\n" + string.Join("\n", rows) : chinese ? StatusMark : "") + "\n";
                Check(lastPopup == expected, "Wrong original reward popup: " + lastPopup);
                Check(rewardGrants.SequenceEqual(scrap ? new[] { dagger, "Scrap 1", "Scrap 2", "Scrap 2", "Scrap 2" }
                    : new[] { dagger }), "Quest reward amounts or grant order changed: " + string.Join(", ", rewardGrants));
            }
            foreach (bool allowEscape in new[] { false, true })
            {
                rewardMenuSelection = allowEscape ? -1 : 0;
                rewardMenuTitle = null;
                GameObject selected = ConversationsAPI.chooseOneItem(new List<GameObject> { rewardItem }, "Choose an item", allowEscape);
                Check(rewardMenuTitle == (chinese ? "选择一项奖励" + StatusMark : "Choose a reward")
                    && rewardMenuAllowEscape == allowEscape && selected == (allowEscape ? null : rewardItem),
                    "The shared reward menu changed its title, cancel behavior or result.");
            }
        }
        finally
        {
            rewardRecipient = rewardItem = null;
            rewardFactory = null;
            rewardGrants.Clear();
        }

        string[] original = {
            "Make an offering at the Argent Well! Pay homage to your Fathers!",
            "Cast down your artifacts! You are not worthy of their make!",
            "Piety compels you to deliver your sacred relics to the priests in the cathedral! Cleanse them of your filth!",
            "The Machine commands that you exorcise robots and bring their sacred husks here!",
        };
        string[] translated = {
            "去银井献祭！向你们的先父致敬！",
            "扔下你们的造物！你们不配拥有它们！",
            "虔诚之人当把圣遗物交给大教堂的祭司！洗净你们留在上面的污秽！",
            "机器命令你们为机器人驱魔，将它们神圣的躯壳带到这里来！",
        };
        var zealot = new SixDayZealot { ParentObject = zealotObject };
        var priorRandom = Stat.Rnd;
        var priorPhysics = zealotObject.Physics;
        zealotObject.Physics = new Physics { ParentObject = zealotObject };
        speechSource = visibleNarrationFixture = zealotObject;
        try
        {
            speechAudible = true;
            var choices = new HashSet<int>();
            for (int seed = 0; choices.Count < original.Length && seed < 50; seed++)
            {
                var reference = new Random(seed);
                int index = reference.Next(1, 5) - 1;
                if (!choices.Add(index))
                    continue;
                string expected = chinese ? "狂信徒喊道：{{W|「" + translated[index] + "」}}" + StatusMark
                    : "The zealot yells {{W|'" + original[index] + "'}}";
                string particle = "{{W|" + (chinese ? translated[index] : original[index]) + "}}" + (chinese ? StatusMark : "");
                int next = reference.Next();
                foreach (bool dialog in new[] { false, true })
                {
                    Stat.Rnd = new Random(seed);
                    lastPopup = null;
                    stepOutput.Clear();
                    speechParticles.Clear();
                    zealot.ZealotDeclaim(dialog ? player : null, dialog);
                    Check(dialog ? lastPopup == expected && stepOutput.Count == 0 && speechParticles.Count == 0
                        : lastPopup == null && stepOutput.Count == 1 && stepOutput[0].Message == expected
                            && speechParticles.SequenceEqual(new[] { (particle, true) }),
                        "Wrong zealot output channel or text: " + (lastPopup ?? stepOutput.FirstOrDefault().Message));
                    Check(Stat.Rnd.Next() == next, "The stock speech RNG drew a different number of times.");
                }
            }
            Check(choices.Count == original.Length, "Did not cover every declamation.");

            foreach (bool frozen in new[] { false, true })
            {
                speechAudible = frozen;
                zealotObject.Physics._Temperature = frozen ? zealotObject.Physics.BrittleTemperature : 25;
                Stat.Rnd = new Random(71);
                lastPopup = null;
                stepOutput.Clear();
                speechParticles.Clear();
                zealot.ZealotDeclaim(null, false);
                string muffled = chinese ? "冰封中的狂信徒喃喃自语，声音听不清楚。" : "The zealot mumbles inaudibly, encased in ice.";
                Check((frozen ? stepOutput.Count == 1 && stepOutput[0].Message == muffled : stepOutput.Count == 0)
                    && lastPopup == null && speechParticles.Count == 0 && Stat.Rnd.Next() == new Random(71).Next(),
                    "The inaudible or frozen branch changed: " + stepOutput.FirstOrDefault().Message);
            }
            VerifyPreacherSermons(chinese, player, zealotObject, workshop);
            VerifyJoppaZealot(chinese, zealotObject);
        }
        finally
        {
            speechSource = visibleNarrationFixture = null;
            speechParticles.Clear();
            stepOutput.Clear();
            zealotObject.Physics = priorPhysics;
            Stat.Rnd = priorRandom;
        }
        System.Console.WriteLine("Reward and zealot: stock reward menu, item and scrap grants, 4 declamations, dialogue, log and particle channels, audibility, frozen branch and RNG verified.");
        VerifyConversationItemReceipt(chinese, player);
        VerifyCallToArmsReport(chinese);
        VerifyConversationItemTransfer(chinese);
        VerifyConversationQuestTags(chinese);
        VerifyReshephSecretChoices(chinese);
        VerifySpindleCouncil(chinese);
        VerifyConversationFailures(chinese);
        VerifyLibraryDonation(chinese);
    }

    private static bool LibraryHotkeys(ref HotkeySpread __result)
    {
        __result = new HotkeySpread(new List<UnityEngine.KeyCode> { UnityEngine.KeyCode.A, UnityEngine.KeyCode.B });
        return false;
    }

    private static bool PickLibraryBooks(string Title, IReadOnlyList<string> Options, IReadOnlyList<int> Stacks,
        IReadOnlyList<char> Hotkeys, bool AllowEscape, ref List<(int, int)> __result)
    {
        Check(AllowEscape && Hotkeys.SequenceEqual("ab"), "The original donation selection changed its hotkeys or escape.");
        libraryMenu = (Title, Options.ToArray(), Stacks.ToArray());
        __result = librarySelection;
        return false;
    }

    private static bool LibrarySplit(GameObject __instance, int Count, GameObject OwningObject, ref GameObject __result)
    {
        Check(OwningObject == The.Player, "The original split used a different donor.");
        librarySplits.Add((__instance, Count));
        __result = __instance;
        return false;
    }

    private static bool LibraryReceive(GameObject __instance, GameObject Object, ref bool __result)
    {
        Check(__instance == The.Speaker, "The donation used a different recipient.");
        if (libraryAccept)
            libraryReceived.Add(Object);
        __result = libraryAccept;
        return false;
    }

    private static bool LibraryAward(GameObject __instance, int Amount, GameObject InfluencedBy, ref int __result)
    {
        Check(__instance == The.Player && InfluencedBy == The.Speaker && libraryXP == null,
            "The donation awarded experience more than once or changed its attribution.");
        libraryXP = Amount;
        __result = Amount;
        return false;
    }

    private static bool LibraryRecord(string text, string muralText, string gospelText, string aggregateWith,
        string category, MuralCategory muralCategory, MuralWeight muralWeight, long time, bool revealed)
    {
        Check(aggregateWith == "DonateBook" && category == "general" && muralCategory == MuralCategory.LearnsSecret
            && muralWeight == MuralWeight.Low && time == -1 && revealed,
            "The stock donation changed its chronicle identity.");
        libraryRecords.Add((text, muralText, gospelText));
        return false;
    }

    private static void VerifyLibraryDonation(bool chinese)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.library.fixture");
        var hooks = new List<MethodBase>();
        void Hook(MethodBase target, string probe)
        {
            fixture.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), probe)) { priority = Priority.First });
            hooks.Add(target);
        }
        var priorCore = XRLCore.Core;
        var priorGenders = Gender.Genders;
        var priorPronouns = PronounSet.DefaultPlayer;
        var priorOutputs = placeOutput;
        var priorSpeaker = ConversationUI.Speaker;
        GameObject Item(string name, int count = 1, double value = 0)
        {
            var item = new GameObject { Render = new Render { DisplayName = name }, GenderName = "neuter", PronounSetName = "" };
            GC.SuppressFinalize(item);
            item.SetBlueprint(new GameObjectBlueprint { Name = "Donation fixture " + name });
            item.Physics = new Physics { ParentObject = item };
            item.SetIntProperty("ProperNoun", 1);
            if (value > 0)
            {
                item.SetIntProperty("LibrarianAwardable", 1);
                item.AddPart(new Commerce { Value = value }, DoRegistration: false);
                item.Stacker = new Stacker { ParentObject = item, StackCount = count };
            }
            return item;
        }
        try
        {
            var core = Blank<XRLCore>();
            core.Game = Blank<XRLGame>();
            var player = Item(chinese ? "旅人" : "Traveler");
            core.Game.Player = new GamePlayer { _Body = player };
            XRLCore.Core = core;
            Gender.Genders = new StringMap<Gender> { ["neuter"] = new Gender("neuter") };
            PronounSet.DefaultPlayer = new PronounSet(_PossessiveAdjective: "your");
            ConversationUI.Speaker = Item("Sheba Hagadias");
            The.Speaker.SetStringProperty("CreatureType", chinese ? "鹿角人" : "hindren");
            player.Inventory = new Inventory { ParentObject = player };
            var first = Item(chinese ? "{{Y|旧纪事}}〔本轮〕" : "{{Y|The Chronicle}}", 3, 10);
            var second = Item(chinese ? "{{C|虫谱}}" : "{{C|The Insects}}", 1, 15);
            var important = Item(chinese ? "重要书籍" : "Important book", 1, 20);
            important.SetIntProperty("Important", 2);
            Hook(AccessTools.Method(typeof(HotkeySpread), "get", new[] { typeof(IEnumerable<string>) }), nameof(LibraryHotkeys));
            Hook(AccessTools.Method(typeof(Popup), nameof(Popup.PickSeveral)), nameof(PickLibraryBooks));
            Hook(AccessTools.Method(typeof(Popup), nameof(Popup.ShowFail)), nameof(CaptureConversationFailure));
            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.SplitStack)), nameof(LibrarySplit));
            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.ReceiveObject), new[] { typeof(GameObject), typeof(bool), typeof(string) }), nameof(LibraryReceive));
            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.AwardXP)), nameof(LibraryAward));
            Hook(AccessTools.Method(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment)), nameof(LibraryRecord));
            Hook(AccessTools.Method(typeof(SoundManager), nameof(SoundManager.PlayUISound)), nameof(SkipConsumedUi));
            placeOutput = new();
            librarySplits = new();
            libraryReceived = new();
            libraryRecords = new();
            var donor = new LibrarianGiveBook();
            var label = new GetChoiceTagEvent();
            Check(!donor.HandleEvent(label) && label.Tag == (chinese ? "{{g|[捐赠书籍]}}" + StatusMark : "{{g|[Give Books]}}"),
                "The donation tag did not use its original event: " + label.Tag);
            lastPopup = null;
            Check(!donor.HandleEvent(new EnterElementEvent()) && lastPopup == (chinese
                ? "你没有可捐赠的书籍。" + StatusMark : "You have no books to give."), "Wrong empty donation refusal: " + lastPopup);
            player.Inventory.Objects.Add(important);
            lastPopup = null;
            Check(!donor.HandleEvent(new EnterElementEvent()) && lastPopup == (chinese
                ? "你只有标为重要的书籍。要捐赠哪本，请先取消它的重要标记。" + StatusMark
                : "You only have books you've marked important. Unmark any you wish to donate."), "Wrong important-only refusal: " + lastPopup);
            player.Inventory.Objects.AddRange(new[] { first, second });
            librarySelection = new();
            Check(!donor.HandleEvent(new EnterElementEvent()) && librarySplits.Count == 0 && libraryXP == null,
                "Canceling the display changed the donation.");
            string ChoiceName(GameObject book, int xp) => chinese
                ? NativeParameterReplacers.StripRoundMarks(book.GetDisplayName(1120)) + " [{{C|" + xp + "}} 点经验]" + StatusMark
                : book.GetDisplayName(1120) + " [{{C|" + xp + "}} XP]";
            Check(libraryMenu.Title == (chinese ? "选择要捐赠的书籍。" + StatusMark : "Choose books to give.")
                && libraryMenu.Rows.SequenceEqual(new[] { ChoiceName(first, 4), ChoiceName(second, 9) })
                && libraryMenu.Stacks.SequenceEqual(new[] { 3, 1 }), "Wrong donation list, quantities or projected XP.");
            librarySelection = new() { (0, 2), (1, 1) };
            foreach (bool accepted in new[] { false, true })
            {
                libraryAccept = accepted;
                libraryXP = null;
                librarySplits.Clear();
                libraryReceived.Clear();
                libraryRecords.Clear();
                placeOutput.Clear();
                donor.HandleEvent(new EnterElementEvent());
                Check(librarySplits.SequenceEqual(new[] { (first, 2), (second, 1) })
                    && libraryReceived.SequenceEqual(accepted ? new[] { first, second } : Array.Empty<GameObject>())
                    && libraryXP == (accepted ? 17 : 0) && first.HasIntProperty("LibrarianAwarded") == accepted
                    && second.HasIntProperty("LibrarianAwarded") == accepted, "Donation changed the original transfer order, count, or XP.");
                string[] popups = placeOutput.Select(row => row.Text).ToArray();
                string commentary = accepted
                    ? "希巴·哈加迪亚斯对「{{Y|旧纪事}}」与「{{C|虫谱}}」作了一番颇有见地的点评。"
                    : "希巴·哈加迪亚斯没有收到任何书。";
                Check(popups.Length == 2 && (chinese ? popups[0].EndsWith(commentary + StatusMark)
                        : popups[0].Contains(" some insightful commentary on "))
                    && popups[1] == (chinese ? "你获得了 {{C|" + libraryXP + "}} 点经验。" + StatusMark : "You gain {{C|" + libraryXP + "}} XP.")
                    && !lastPopupLogged, "The original donation feedback or XP display changed: " + string.Join(" / ", popups));
                Check(libraryRecords.Count == (accepted ? 2 : 0), "The original donation recorded nondelivered books.");
                foreach (var entry in libraryRecords)
                {
                    Check(PetEitherOr.ContainsAccomplishmentExclusion(entry.Text),
                        "The translated donation fell out of the original Sheba journal exclusion: " + entry.Text);
                    Check(chinese ? entry.Text.Contains("希巴·哈加迪亚斯为你讲解了《") && entry.Text.EndsWith(StatusMark)
                            && entry.Mural.Contains("=name=的善意") && entry.Gospel.Contains("图书管理员希巴·哈加迪亚斯（鹿角人）")
                            && entry.Gospel.Contains("=name=在六日高跷附近")
                            : entry.Text.Contains(" provided you with insightful commentary on ") && entry.Mural.Contains("Remember the kindness of =name=")
                            && entry.Gospel.Contains("the hindren librarian  Sheba Hagadias"),
                        "The donation left a chronicle untranslated or changed its deferred name: " + entry);
                }
            }
            Check(!PetEitherOr.ContainsAccomplishmentExclusion(chinese ? "希巴·哈加迪亚斯望向远方。" : "An unrelated journal note."),
                "An unrelated note was added to the donation exclusion.");
            var initialize = AccessTools.DeclaredMethod(typeof(MechanimistLibrarian), nameof(MechanimistLibrarian.Initialize));
            var display = AccessTools.Method(typeof(LibraryDonationDisplayPatch), "FixedText");
            var code = PatchProcessor.GetCurrentInstructions(initialize);
            string[] labels = code.Select((op, index) => (op, index)).Where(pair => pair.op.Calls(display))
                .Select(pair => (string)code[pair.index - 1].operand).ToArray();
            Check(labels.Length == 2, "The generated librarian profile was not bound to the stock initializer.");
            string Show(string label) => (string)display.Invoke(null, new[] { label });
            Check(Show(labels[0]) == (chinese ? "六日高跷图书管理员" : labels[0])
                && (chinese ? Show(labels[1]).Contains("希巴·哈加迪亚斯")
                    && Show(labels[1]).EndsWith(StatusMark) && !Show(labels[1]).Contains("=pronouns.")
                    : Show(labels[1]) == labels[1]), "The generated librarian title or description changed incorrectly.");
        }
        finally
        {
            foreach (var hook in hooks)
                fixture.Unpatch(hook, HarmonyPatchType.All, fixture.Id);
            XRLCore.Core = priorCore;
            Gender.Genders = priorGenders;
            PronounSet.DefaultPlayer = priorPronouns;
            placeOutput = priorOutputs;
            ConversationUI.Speaker = priorSpeaker;
            librarySelection = null;
            libraryRecords = null;
            libraryXP = null;
        }
        Console.WriteLine("Library donation: original filters, tags, menu, cancel, stacks, transfer, experience and journal inputs passed.");
    }

    private static void VerifyConversationFailures(bool chinese)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.conversation.failure.fixture");
        var hooks = new List<MethodBase>();
        void Hook(MethodBase target, string probe)
        {
            fixture.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), probe)) { priority = Priority.First });
            hooks.Add(target);
        }
        var priorCore = XRLCore.Core;
        var priorGenders = Gender.Genders;
        var priorPronouns = PronounSet.PronounSets;
        var priorExchange = PronounSet.EnableConversationalExchange;
        var priorNode = ConversationUI.StartNode;
        GameObject Person(string name)
        {
            var person = new GameObject { Render = new Render { DisplayName = name }, GenderName = "neuter", PronounSetName = "" };
            GC.SuppressFinalize(person);
            person.SetBlueprint(new GameObjectBlueprint { Name = "Conversation failure fixture" });
            person.Physics = new Physics { ParentObject = person };
            person.SetIntProperty("ProperNoun", 1);
            return person;
        }
        var player = Person(chinese ? "旅人" : "Traveler");
        string name = chinese ? "{{Y|巡守者}}" : "{{Y|Watcher}}";
        var speaker = Person(name);
        string Frame(string zh) => zh + StatusMark;
        try
        {
            var core = Blank<XRLCore>();
            core.Game = Blank<XRLGame>();
            core.Game.Player = new GamePlayer { _Body = player };
            XRLCore.Core = core;
            Gender.Genders = new StringMap<Gender> { ["neuter"] = new Gender("neuter") };
            Hook(AccessTools.Method(typeof(Popup), nameof(Popup.ShowFail)), nameof(CaptureConversationFailure));
            Hook(AccessTools.Method(typeof(Strings), nameof(Strings.AssertLocalizationMatch), new[] {
                typeof(string), typeof(string), typeof(string), typeof(bool),
            }), nameof(StockMentalContactPunctuation));
            Hook(AccessTools.Method(typeof(IsConversationallyResponsiveEvent), "Check", new[] {
                typeof(GameObject), typeof(GameObject), typeof(string).MakeByRefType(), typeof(bool), typeof(bool),
            }), nameof(ConversationResponsiveness));
            Hook(AccessTools.Method(typeof(CanStartConversationEvent), "Check", new[] {
                typeof(GameObject), typeof(GameObject), typeof(string).MakeByRefType(), typeof(bool), typeof(bool),
            }), nameof(ConversationStart));
            foreach (string predicate in new[] { nameof(GameObject.IsAflame), nameof(GameObject.IsFrozen),
                nameof(GameObject.IsEngagedInMelee), nameof(GameObject.IsHostileTowards),
                nameof(GameObject.TestCharge), nameof(GameObject.CanMakeTelepathicContactWith) })
                Hook(AccessTools.Method(typeof(GameObject), predicate), nameof(ConversationPredicate));

            void Refused(bool accepted, string expected) =>
                Check(!accepted && lastPopup == expected, "Wrong original conversation failure: " + lastPopup + " / " + expected);
            var dancer = new DanceRitualOpponent { ParentObject = speaker };
            lastPopup = null;
            Refused(dancer.FireEvent(Event.New("CanHaveConversation")),
                chinese ? Frame(name + "正忙着跳舞！") : speaker.The + speaker.ShortDisplayName + speaker.Is + " busy dancing!");
            lastPopup = null;
            Refused(dancer.FireEvent(Event.New("CanHaveConversation").SetFlag("IsSilent", true)), null);
            foreach (var (effect, zh, en) in new (Effect, string, string)[] {
                (new Stun(), "你现在的状态没法开始交谈。", "You are in no shape to start a conversation."),
                (new Exhausted(), "你现在的状态没法开始交谈。", "You are in no shape to start a conversation."),
                (new Paralyzed(), "你现在的状态没法开始交谈。", "You are in no shape to start a conversation."),
                (new Asleep(), "你现在的状态没法开始交谈。", "You are in no shape to start a conversation."),
                (new Confused(), Frame("你似乎听不明白" + name + "在说什么。"), "You can't seem to make out what " + speaker.t() + speaker.Is + " saying."),
            })
            {
                player.Effects.Add(effect);
                lastPopup = null;
                Refused(ConversationScript.IsPhysicalConversationPossible(player, speaker), chinese ? zh : en);
                lastPopup = null;
                Refused(ConversationScript.IsPhysicalConversationPossible(player, speaker, ShowPopup: false), null);
                player.Effects.Remove(effect);
            }
            foreach (var (gate, zh, en) in new[] {
                ("charge", name + "毫无反应。", speaker.T() + speaker.Is + " utterly unresponsive."),
                (nameof(GameObject.IsFrozen), "你听见冰块里传来一声闷哼。", "You hear a muffled grunting coming from inside the block of ice."),
                (nameof(GameObject.IsHostileTowards), name + "拒绝和你说话。", speaker.T() + speaker.GetVerb("refuse") + " to speak to you."),
                (nameof(GameObject.IsEngagedInMelee), name + "正在近身搏斗，顾不上跟你交谈。", speaker.Does("are") + " engaged in hand-to-hand combat and" + speaker.Is + " too busy to have a conversation with you."),
                (nameof(GameObject.IsAflame), name + "身上正着火，顾不上和你说话。", speaker.Does("are") + " on fire and" + speaker.Is + " too busy to have a conversation with you."),
                ("blocked", "你似乎没法跟" + name + "攀谈。", "You cannot seem to engage " + speaker.T() + " in conversation."),
            })
            {
                conversationGate = gate;
                lastPopup = null;
                Refused(ConversationScript.IsPhysicalConversationPossible(player, speaker, ChargeUse: gate == "charge" ? 1 : 0), chinese ? Frame(zh) : en);
                if (gate.StartsWith("Is", StringComparison.Ordinal))
                {
                    lastPopup = null;
                    Check(ConversationScript.IsPhysicalConversationPossible(player, speaker, AllowCombat: true, AllowFrozen: true)
                        && lastPopup == null, "The original conversation override failed for " + gate);
                }
            }
            player.AddPart(new Telepathy(), DoRegistration: false);
            foreach (var (gate, zh, en) in new[] {
                ("contact", "你从" + name + "那里感应不到任何信息。", "You can sense nothing from " + speaker.t() + "."),
                (nameof(GameObject.IsHostileTowards), "你从" + name + "那里只感应到敌意。", "You sense only hostility from " + speaker.t() + "."),
                ("blocked", "你似乎无法与" + name + "建立心灵联系。", "You cannot seem to make contact with " + speaker.t()),
            })
            {
                conversationGate = gate;
                lastPopup = null;
                Refused(ConversationScript.IsMentalConversationPossible(player, speaker), chinese ? Frame(zh) : en);
            }
            foreach (var (gate, custom) in new[] { ("custom start", "Fixture gate."), ("custom response", "Fixture response.") })
            {
                conversationGate = gate;
                lastPopup = null;
                Refused(ConversationScript.IsPhysicalConversationPossible(player, speaker), custom);
                lastPopup = null;
                Refused(ConversationScript.IsMentalConversationPossible(player, speaker), custom);
            }
            conversationGate = null;
            lastPopup = null;
            Refused(ConversationScript.AttemptConversation(player, speaker), chinese ? Frame(name + "没什么可说的。")
                : speaker.Does("have") + " nothing to say.");
            lastPopup = null;
            Refused(ConversationScript.AttemptConversation(player, speaker, Silent: true), null);
            VerifyWaterRitualFailures(chinese, player, speaker, name);
            VerifyWaterRitualDisplay(chinese, fixture, speaker, name);

            var pronouns = new PronounSet(_Generated: true, _Plural: true, _Subjective: chinese ? "彼等" : "they",
                _Objective: chinese ? "他们" : "them", _PossessiveAdjective: chinese ? "他们的" : "their", _UseBareIndicative: true);
            PronounSet.PronounSets = new Dictionary<string, PronounSet> { [pronouns.Name] = pronouns };
            PronounSet.EnableConversationalExchange = true;
            player.SetPronounSet(pronouns);
            speaker.SetPronounSet(pronouns);
            speaker.SetIntProperty("KnowsPlayerPronounsAsOfTick", 0);
            speaker.Brain = new Brain { ParentObject = speaker };
            ConversationUI.StartNode = new Node();
            new ConversationScript { ParentObject = speaker }.HandleEvent(new BeginConversationEvent { Actor = player, SpeakingWith = speaker });
            var insert = ConversationUI.StartNode.Parts.OfType<TextInsert>().Single();
            if (chinese)
            {
                Check(insert.Text.StartsWith("［你与" + name + "交换了人称代词。对方使用的是「", StringComparison.Ordinal)
                    && insert.Text.Contains("彼等/他们/他们的") && !insert.Text.Contains("plural/") && !insert.Text.Contains("nonperson/")
                    && insert.Text.EndsWith("」。］" + StatusMark + "\n\n", StringComparison.Ordinal),
                    "The plural/nonperson conversation pronouns or bracket changed: " + insert.Text);
                Check(ConversationScript.PronounExchangeDescription(player, speaker, true, false, false).StartsWith(name + "告诉你")
                    && ConversationScript.PronounExchangeDescription(player, speaker, false, true, false) == "你向" + name + "报上了自己的人称代词。"
                    && ConversationScript.PronounExchangeDescription(player, speaker, false, true, true) == "你向" + name + "报上了自己新选的人称代词。",
                    "The one-sided or updated pronoun exchange produced the wrong line.");
            }
            else
                Check(insert.Text.StartsWith("[You and ") && insert.Text.Contains(pronouns.GetShortName()) && insert.Text.EndsWith("]\n\n"),
                    "The stock English pronoun notice changed: " + insert.Text);
            Check(insert.Prepend && !insert.Spoken && speaker.GetIntProperty("ConversationCount") == 1 && speaker.IsPronounSetKnown()
                && ConversationScript.PronounExchangeDescription(player, speaker, false, false, false) == null,
                "The original exchange state or rendering path changed.");
        }
        finally
        {
            foreach (var hook in hooks)
                fixture.Unpatch(hook, HarmonyPatchType.All, fixture.Id);
            XRLCore.Core = priorCore;
            Gender.Genders = priorGenders;
            PronounSet.PronounSets = priorPronouns;
            PronounSet.EnableConversationalExchange = priorExchange;
            ConversationUI.StartNode = priorNode;
            conversationGate = null;
        }
        Console.WriteLine("Conversation failures: stock physical, mental and no-conversation routes, custom reasons, and single/dual pronoun exchange passed.");
    }

    private static void VerifyWaterRitualFailures(bool chinese, GameObject player, GameObject speaker, string name)
    {
        var liquidField = AccessTools.Field(typeof(WaterRitual), "_Liquid");
        var priorLiquid = liquidField.GetValue(null);
        var priorSpeaker = ConversationUI.Speaker;
        var zone = new Zone(80, 25);
        player.Physics._CurrentCell = zone.GetCell(4, 4);
        speaker.Physics._CurrentCell = zone.GetCell(8, 4);
        ConversationUI.Speaker = speaker;
        try
        {
            var begin = new WaterRitualBegin { Drams = 2 };
            lastPopup = null;
            Check(!begin.HandleEvent(new EnterElementEvent()) && begin.Drams == 2
                && lastPopup == (chinese ? "你离" + name + "太远，无法举行水礼。" + StatusMark
                    : "You are too far from " + speaker.t() + " to perform the water ritual."),
                "The stock water ritual distance refusal changed: " + lastPopup);
            speaker.Physics._CurrentCell = zone.GetCell(5, 4);
            begin.Drams = 0;
            foreach (string liquidName in chinese ? new[] { "{{C|淡水}}", "{{Y|蜂蜜}}" } : new[] { "{{C|water}}", "{{Y|honey}}" })
            {
                var definition = Blank<LiquidBlueprint>();
                definition.DisplayName = liquidName;
                liquidField.SetValue(null, new BaseLiquid { Blueprint = definition });
                lastPopup = null;
                Check(!begin.HandleEvent(new EnterElementEvent()) && begin.Drams == 0
                    && lastPopup == (chinese ? "你的" + liquidName + "不够，无法举行水礼。" + StatusMark
                        : "You don't have enough " + liquidName + " to begin the ritual."),
                    "The stock water ritual liquid refusal changed: " + lastPopup);
            }
            Console.WriteLine("Water ritual: original distant and insufficient-liquid refusals with colored variable liquids passed.");
        }
        finally
        {
            liquidField.SetValue(null, priorLiquid);
            ConversationUI.Speaker = priorSpeaker;
            player.Physics._CurrentCell = speaker.Physics._CurrentCell = null;
        }
    }

    private static (string Text, string Mural, string Gospel) ritualRecordText;

    private sealed class WaterRitualBuyProbe : WaterRitualBuySecret { public override void Awake() { } }
    private sealed class WaterRitualSellProbe : WaterRitualSellSecret { public override void Awake() { } }

    private static bool CaptureWaterRitualJournal(string text, string muralText, string gospelText,
        string aggregateWith, string category, MuralCategory muralCategory, long time, bool revealed)
    {
        Check(aggregateWith == null && category == "general" && muralCategory == MuralCategory.Treats && time == -1 && revealed,
            "Water ritual changed the original journal metadata.");
        ritualRecordText = (text, muralText, gospelText);
        return false;
    }

    private static bool WaterRitualMythicDomain(ref string __result)
    {
        __result = "salt";
        return false;
    }

    private static void VerifyWaterRitualDisplay(bool chinese, Harmony fixture, GameObject speaker, string name)
    {
        var host = typeof(WaterRitualDisplayPatch);
        MethodInfo Method<T, E>() => AccessTools.DeclaredMethod(typeof(T), nameof(IConversationPart.HandleEvent), new[] { typeof(E) });
        void Bind(MethodBase method, string probe) => fixture.Patch(method,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), probe)));
        string Call(string method, params object[] arguments) =>
            (string)AccessTools.DeclaredMethod(host, method).Invoke(null, arguments);
        var routes = new[] {
            (AccessTools.DeclaredMethod(typeof(WaterRitual), nameof(WaterRitual.PerformRitual)), "Opening"),
            (AccessTools.DeclaredMethod(typeof(WaterRitual), nameof(WaterRitual.AddAccomplishment)), "Shared"),
            (AccessTools.DeclaredMethod(typeof(WaterRitual), nameof(WaterRitual.AddAccomplishment)), "Mural"),
            (AccessTools.DeclaredMethod(typeof(WaterRitual), nameof(WaterRitual.AddAccomplishment)), "Gospel"),
            (AccessTools.DeclaredMethod(typeof(WaterRitualNephilimPacify), nameof(WaterRitualNephilimPacify.TryGiveCircle)), "Circle"),
            (Method<WaterRitualBuyItem, EnteredElementEvent>(), "Gift"),
            (Method<WaterRitualJoinParty, EnteredElementEvent>(), "Joined"),
            (Method<WaterRitualGainMutation, EnteredElementEvent>(), "MutationLesson"),
            (Method<WaterRitualRandomMutation, EnteredElementEvent>(), "MentalNarration"),
            (Method<WaterRitualRandomMutation, EnteredElementEvent>(), "MutationName"),
            (Method<WaterRitualSkillPoint, EnteredElementEvent>(), "SkillStory"),
            (Method<WaterRitualTinkeringRecipe, EnteredElementEvent>(), "CraftMod"),
            (Method<WaterRitualTinkeringRecipe, EnteredElementEvent>(), "CraftItem"),
        };
        foreach (var (method, hook) in routes)
            Check(PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(AccessTools.DeclaredMethod(host, hook))) == 1,
                "Water ritual output did not bind once at " + method.DeclaringType.Name + " / " + hook);

        var faction = new Faction("WaterRitualDisplayFixture", DisplayName: chinese ? "水礼派系" : "ritual faction")
            { FormatWithArticle = true };
        var record = new WaterRitualRecord { faction = faction.Name, totalFactionAvailable = 16, secretsRemaining = 0 };
        var fields = new[] { "_Liquid", "_Record", "_RecordFaction", "_Alternative" }
            .Select(field => AccessTools.Field(typeof(WaterRitual), field)).ToArray();
        object[] saved = fields.Select(field => field.GetValue(null)).ToArray();
        var rep = The.Game.PlayerReputation;
        var state = The.Game.StringGameState;
        var events = The.Game.RegisteredEvents;
        var table = AccessTools.Field(typeof(Factions), "FactionTable");
        object originalTable = table.GetValue(null);
        var originalSpeaker = ConversationUI.Speaker;
        string liquid = chinese ? "{{C|淡水}}" : "{{C|water}}";
        try
        {
            ConversationUI.Speaker = speaker;
            var definition = Blank<LiquidBlueprint>();
            definition.DisplayName = liquid;
            fields[0].SetValue(null, new BaseLiquid { Blueprint = definition });
            fields[1].SetValue(null, record);
            fields[2].SetValue(null, faction);
            fields[3].SetValue(null, (bool?)false);
            table.SetValue(null, new Dictionary<string, Faction> { [faction.Name] = faction });
            The.Game.PlayerReputation = new Reputation();
            The.Game.StringGameState = new Dictionary<string, string>();
            The.Game.RegisteredEvents = EventRegistry.Get();
            The.Game.PlayerReputation.ReputationValues[faction.Name] = -36;
            Bind(AccessTools.DeclaredMethod(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment)), nameof(CaptureWaterRitualJournal));
            Bind(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.GetMythicDomain)), nameof(WaterRitualMythicDomain));
            foreach (string method in new[] { nameof(WaterRitual.HandleAchievements), nameof(WaterRitual.ModifyReputation), nameof(WaterRitual.NameItems) })
                Bind(AccessTools.DeclaredMethod(typeof(WaterRitual), method), nameof(SkipConsumedUi));
            var ritual = new WaterRitual();
            ritual.PerformRitual();
            string reference = speaker.GetReferenceDisplayName(Stripped: true, WithIndefiniteArticle: true);
            string bareName = ConsoleLib.Console.ColorUtility.StripFormatting(name);
            Check(speaker.GetIntProperty("WaterRitualed") == 1 && lastPopup == (chinese
                ? "你与" + bareName + "分享" + liquid + "，开始举行水礼。" + StatusMark
                : "You share your " + liquid + " with " + reference + " and begin the water ritual."),
                "The original ritual opening did not mark the speaker and show the correct text: " + lastPopup);
            Check(chinese
                    ? ritualRecordText.Text == "你与" + name + "行了水礼，分享了自己的" + liquid + "。" + StatusMark
                      && ritualRecordText.Mural.Contains("=name=与名士") && ritualRecordText.Mural.Contains("淡水")
                      && ritualRecordText.Gospel.Contains("<spice.nativeTemplateReview.elements.salt.weddingConditions.!random.capitalize>")
                      && ritualRecordText.Gospel.Contains("加深了彼此的情谊")
                    : ritualRecordText.Text.StartsWith("In sacred ritual you shared your ")
                      && ritualRecordText.Mural.StartsWith("In sacred ritual =name= shared ")
                      && ritualRecordText.Gospel.StartsWith("<spice.elements.salt.weddingConditions.!random.capitalize>, =name= cemented "),
                "A water ritual journal field lost its named speaker, domain, future player reference, or English fallback: " + ritualRecordText);

            using var display = XRL.World.Text.TextBuilder.Get();
            foreach (bool visible in new[] { true, false })
            {
                faction.Visible = visible;
                record.totalFactionAvailable = visible ? 16 : 0;
                var text = new DisplayTextEvent { Text = display.Clear().Append("original body") };
                Check(ritual.HandleEvent(text), "Water ritual display did not continue to the base event.");
                string target = visible ? "{{C|" + faction.GetFormattedName() + "}}" : reference;
                if (chinese)
                    target = visible ? "{{C|水礼派系}}" : bareName;
                string actor = visible ? speaker.T(Stripped: true, WithoutTitles: true, Short: true, BaseOnly: true) : speaker.It;
                string expected = "original body\n\n{{C|-----}}\n{{y|" + (chinese
                    ? "你在" + target + "的声望为{{C|-36}}。\n" + (visible ? bareName : "对方")
                        + "还能额外授予{{C|" + record.totalFactionAvailable + "}}点声望。}}" + StatusMark
                    : "Your reputation with " + target + " is {{C|-36}}.\n" + actor
                        + " can award an additional {{C|" + record.totalFactionAvailable + "}} reputation.}}");
                Check(text.Text.ToString() == expected, "Water ritual summary changed actor, visibility, values, or layout: " + text.Text);
            }
            foreach (var option in new IWaterRitualPart[] {
                new WaterRitualBuySecret(), new WaterRitualJoinParty(), new WaterRitualNephilimPacify(), new WaterRitualTinkeringRecipe(),
            })
            {
                option.Reputation = 50;
                var label = new GetChoiceTagEvent();
                string code = option.Lowlight, numeric = option.Numeric, amount = option.GetReputationCost().ToString();
                Check(!option.HandleEvent(label) && label.Tag == "{{" + code + "|[{{" + numeric + "|" + amount
                    + (chinese ? "}} 声望]}}" + StatusMark : "}} reputation]}}"),
                    "Water ritual price did not preserve the native colors/cost: " + option.GetType().Name + " / " + label.Tag);
            }
            new WaterRitualBuyProbe().HandleEvent(new EnteredElementEvent());
            Check(lastPopup == (chinese ? name + "已经没有秘密能与你分享了。" + StatusMark
                : speaker.T(Stripped: true) + " has no more secrets to share."), "Water ritual secret exhaustion: " + lastPopup);
            new WaterRitualSellProbe().HandleEvent(new EnteredElementEvent());
            Check(lastPopup == (chinese ? name + "已经无法再为你提高声望了。" + StatusMark
                : speaker.T(Stripped: true) + " can't grant you any more reputation."), "Water ritual reputation exhaustion: " + lastPopup);
            foreach (var (mutant, category, zh, en) in new[] {
                (false, "Physical", "你无法发生变异。", "You can't be mutated."),
                (true, "Physical", "你无法获得肉体变异。", "You can't gain physical mutations."),
                (true, "Mental", "你无法获得精神变异。", "You can't gain mental mutations."),
            })
            {
                new WaterRitualRandomMutation { Mutant = mutant, Incompatible = true, Category = category }.HandleEvent(new EnteredElementEvent());
                Check(lastPopup == (chinese ? zh + StatusMark : en), "Water ritual mutation refusal: " + lastPopup);
            }

            record.ParentObject = speaker;
            record.hermitChatPenalty = 15;
            var reopened = new BeginConversationEvent { Actor = The.Player, SpeakingWith = speaker };
            record.HandleEvent(reopened);
            Check(lastPopup == (chinese ? "你又打扰了" + name + "。" + StatusMark : "You bothered " + speaker.t() + " again.")
                && record.hermitChatPenalty == 0 && faction.CurrentReputation == -51,
                "Ritual hermit penalty changed text, order or reset: " + lastPopup);
            lastPopup = null;
            record.HandleEvent(reopened);
            Check(lastPopup == null && faction.CurrentReputation == -51, "The one-off hermit penalty repeated.");

            const string dish = "Would you share the favorite dish of Ezra's villagers?";
            var cooking = new WaterRitualCookingRecipe { Text = dish };
            cooking.HandleEvent(new PrepareTextEvent { Text = display.Clear().Append("old prompt") });
            Check(display.ToString() == (chinese ? "能教我做埃兹拉村民最爱吃的菜吗？" + StatusMark : dish) && cooking.Text == dish,
                "Ritual cooking changed stored text or failed to translate the original prompt: " + display);
            cooking.Text = "A custom dish.";
            cooking.HandleEvent(new PrepareTextEvent { Text = display.Clear() });
            Check(display.ToString() == cooking.Text, "Ritual cooking changed a custom dish prompt.");
            cooking.Text = "What a savory smell! Teach me to cook the favorite dish of Mossbrook.\n";
            PlaceText.Remember("Mossbrook", "苔溪");
            cooking.HandleEvent(new PrepareTextEvent { Text = display.Clear() });
            Check(display.ToString() == (chinese ? "闻着真香！教我做苔溪最受欢迎的菜吧。" + StatusMark + "\n" : cooking.Text),
                "Ritual cooking lost the dynamic village name or the trailing newline: " + display);
            var schematic = new WaterRitualTinkeringRecipe { Data = new TinkerData { Type = "Mod", DisplayName = "{{G|强化}}" } };
            schematic.HandleEvent(new PrepareTextEvent { Text = display.Clear().Append("=recipe=") });
            Check(display.ToString() == (chinese ? "[{{W|物品改装}}] - {{C|{{G|强化}}}}" + StatusMark
                : "[{{W|Item mod}}] - {{C|{{G|强化}}}}"), "Ritual crafting choice lost the mod's markup: " + display);

            foreach (var (hook, args, zh, en) in new (string, object[], string, string)[] {
                ("Gift", new object[] { "They gift", " you ", "the {{W|手杖}}", "!" }, name + "送给你{{W|手杖}}！", "They gift you the {{W|手杖}}!"),
                ("Joined", new object[] { "They join", " you!" }, name + "加入了你的队伍！", "They join you!"),
                ("Circle", new object[] { "You receive ", "an {{Y|圣环}}", "!" }, "你收到了{{Y|圣环}}！", "You receive an {{Y|圣环}}!"),
                ("CraftItem", new object[] { "They teach", " you to craft ", "{{W|手杖}}", "." }, name + "教会了你如何制作{{W|手杖}}。", "They teach you to craft {{W|手杖}}."),
                ("CraftMod", new object[] { "They teach", " you to craft the item modification {{W|", "{{G|强化}}", "}}.", schematic }, name + "教会了你如何制作物品改装{{W|{{G|强化}}}}。", "They teach you to craft the item modification {{W|{{G|强化}}}}."),
                ("MutationLesson", new object[] { new[] { "Despite your genetic limitations, ", "they teach", " you to improvise {{M|", "心灵感应", "}}!" } }, "尽管你的基因有所限制，" + name + "还是教会了你如何施展{{M|心灵感应}}！", "Despite your genetic limitations, they teach you to improvise {{M|心灵感应}}!"),
                ("SkillStory", new object[] { "Talking to ", "the Watcher", " rouses in you an inert truth." },
                    "与" + name + "交谈，唤醒了你心底沉睡的真理。你也曾穿着孩童的长衫，让盐从指缝间漏下，看着一个个世界成形。如今，一切还能如此简单吗？",
                    "Talking to the Watcher rouses in you an inert truth."),
            })
                Check(Call(hook, args) == (chinese ? zh + StatusMark : en), "Water ritual reward binding diverged for " + hook + ": " + Call(hook, args));
            const string mental = "=subject.T= =verb:grab= your hand and you close your eyes. You find =player.reflexive= in a darkling thicket. =subject.T= =verb:tug= you over roots of braided nether, until finally you stumble into a glade. Others are here. You take their hands as =subject.t= took yours.\n\nAfter a moment or an eon, you awaken knowing =mutation.name=.";
            string narration = Call("MentalNarration", mental);
            string rendered = narration.StartReplace().SetSubject(speaker).SetArgument("mutation.name", "{{M|心灵感应}}").StripColors().ToString();
            Check(chinese ? rendered.StartsWith(bareName + "握住你的手。") && rendered.Contains("领悟了心灵感应。")
                && rendered.EndsWith(StatusMark) : narration == mental, "Random mental mutation lost the speaker, mutation or native wording: " + rendered);
        }
        finally
        {
            foreach (var method in new MethodBase[] {
                AccessTools.DeclaredMethod(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment)),
                AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.GetMythicDomain)),
            }.Concat(new[] { nameof(WaterRitual.HandleAchievements), nameof(WaterRitual.ModifyReputation), nameof(WaterRitual.NameItems) }
                .Select(nameOfMethod => AccessTools.DeclaredMethod(typeof(WaterRitual), nameOfMethod))))
                fixture.Unpatch(method, HarmonyPatchType.All, fixture.Id);
            for (int i = 0; i < fields.Length; i++)
                fields[i].SetValue(null, saved[i]);
            speaker.RemoveIntProperty("WaterRitualed");
            The.Game.PlayerReputation = rep;
            The.Game.StringGameState = state;
            The.Game.RegisteredEvents = events;
            table.SetValue(null, originalTable);
            ConversationUI.Speaker = originalSpeaker;
            ritualRecordText = default;
        }
        Console.WriteLine("Water ritual: native opening, journal, both faction summaries, four price tags, refusal routes, recipe text, and reward bindings passed.");
    }

    private static void VerifySpindleCouncil(bool chinese)
    {
        var original = AccessTools.Method(typeof(SpindleNegotiation), nameof(SpindleNegotiation.FireEvent), new[] { typeof(Event) });
        var instructions = PatchProcessor.GetCurrentInstructions(original);
        int Calls(string name) => instructions.Count(i => i.Calls(AccessTools.Method(typeof(SpindleCouncilDisplayPatch), name)));
        Check(Calls("Choice") == 10 && Calls("Join") == 4 && Calls("Betrayal") == 1, "A stock Spindle council display site did not bind.");

        var fixture = new Harmony("hallelujahjeff.qud.zh.spindle.fixture");
        var hooks = new List<MethodBase>();
        void Hook(MethodBase target, string probe)
        {
            fixture.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), probe)) { priority = Priority.First });
            hooks.Add(target);
        }
        var priorCore = XRLCore.Core;
        var priorPronouns = PronounSet.DefaultPlayer;
        var priorGenders = Gender.Genders;
        var priorOutputs = placeOutput;
        var factionTable = AccessTools.Field(typeof(Factions), "FactionTable");
        var priorFactions = factionTable.GetValue(null);
        var ids = new[] { "Readers", "Neighbors", "Guards", "Nomads" };
        var names = chinese ? new[] { "{{G|读者}}", "{{Y|邻人}}", "守卫", "游牧者" }
            : new[] { "{{G|readers}}", "{{Y|neighbors}}", "guards", "nomads" };
        var factions = ids.Select((id, i) => new Faction(id) { DisplayName = names[i], FormatWithArticle = true })
            .ToDictionary(faction => faction.Name);

        try
        {
            Hook(AccessTools.Method(typeof(Popup), nameof(Popup.PickOption)), nameof(PickCouncilOption));
            Hook(AccessTools.Method(typeof(Reputation), nameof(Reputation.Modify), new[] {
                typeof(string), typeof(int), typeof(string), typeof(string), typeof(TextBuilder), typeof(bool), typeof(bool),
            }), nameof(CouncilReputation));
            Hook(AccessTools.Method(typeof(Faction), nameof(Faction.GetHeirloom)), nameof(CouncilHeirloom));
            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.ReceiveObject), new[] { typeof(GameObject), typeof(bool), typeof(string) }), nameof(CouncilReceive));
            Hook(AccessTools.Method(typeof(XRLGame), nameof(XRLGame.FinishQuestStep), new[] {
                typeof(string), typeof(string), typeof(int), typeof(bool), typeof(string),
            }), nameof(CouncilFinish));
            factionTable.SetValue(null, factions);
            Gender.Genders = new StringMap<Gender> { ["neuter"] = new Gender("neuter") };
            PronounSet.DefaultPlayer = new PronounSet(_FormalAddressTerm: chinese ? "旅伴" : "friend");
            var player = new GameObject { GenderName = "neuter", PronounSetName = "" };
            GC.SuppressFinalize(player);
            player.SetBlueprint(new GameObjectBlueprint { Name = "Council fixture player" });
            var core = Blank<XRLCore>();
            core.Game = Blank<XRLGame>();
            core.Game.Player = new GamePlayer { _Body = player };
            core.Game.PlayerReputation = new Reputation();
            XRLCore.Core = core;
            var earl = new GameObject();
            GC.SuppressFinalize(earl);
            var dialogue = earl.AddPart(new ConversationScript(), DoRegistration: false);
            councilHeirloom = new GameObject { Render = new Render { DisplayName = chinese ? "{{C|传家宝}}〔本轮〕" : "{{C|heirloom}}" } };
            councilHeirloom.SetBlueprint(new GameObjectBlueprint { Name = "Council fixture heirloom" });
            GC.SuppressFinalize(councilHeirloom);
            placeOutput = new();
            councilActions = new();
            foreach (var (indices, expected) in new[] {
                (new[] { 4 }, Array.Empty<string>()),
                (new[] { 0 }, ids.Select(id => id + ":-50:Quest").ToArray()),
                (new[] { 1, 1, 0 }, new[] { "Neighbors:-100:Quest", "Readers:-100:Quest" }),
                (new[] { 2, 1, 0 }, new[] { "Readers:200:Quest", "received", "Neighbors:-800:Quest" }),
            })
            {
                councilMenus.Clear();
                councilActions.Clear();
                placeOutput.Clear();
                dialogue.ConversationID = "AsphodelArrived";
                var part = new SpindleNegotiation { ParentObject = earl, bArrived = true, DelegateFactions = ids.ToList() };
                councilSelection = new Queue<int>(indices);
                Check(part.FireEvent(Event.New("BeginSpindleNegotiation")) && councilSelection.Count == 0, "The council did not consume the original menu selections.");
                bool settled = indices[0] != 4;
                Check(part.bNegotiated == settled && !part.bChaosed && dialogue.ConversationID == (settled ? "AsphodelDone" : "AsphodelArrived")
                    && councilActions.SequenceEqual(settled ? expected.Append("The Earl of Omonporch/Secure the Spindle") : expected),
                    "The council changed its original outcomes: " + string.Join(", ", councilActions));
                Check(councilMenus[0].Keys.SequenceEqual("abcde") && councilMenus[0].Options.Length == 5
                    && councilMenus[0].Title.StartsWith(chinese ? "奥蒙波奇" : "The First Council")
                    && councilMenus[0].Options[0].Contains("{{C|50}}") && councilMenus[0].Options[1].Contains("{{C|100}}")
                    && councilMenus[0].Options[2].Contains("{{C|800}}") && councilMenus[0].Options[2].Contains("{{C|200}}")
                    && councilMenus[0].Options[3].Contains("{{C|300}}")
                    && councilMenus[0].Options[4] == (chinese ? "再考虑一下。" + StatusMark : "Take time to weigh the options.")
                    && councilMenus[0].Options.All(option => option.EndsWith(StatusMark) == chinese),
                    "The stock council menu changed ordering, hotkeys or values.");
                if (indices.Length > 1)
                {
                    Check(councilMenus[1].Options.SequenceEqual(ids.Select(Faction.GetFormattedName))
                        && councilMenus[2].Options.SequenceEqual(new[] { ids[0], ids[2], ids[3] }.Select(Faction.GetFormattedName)),
                        "The selected faction was not removed from the second list.");
                    Check(councilMenus[1].Title.Contains(indices[0] == 1 ? "{{C|100}}" : "{{C|800}}")
                        && councilMenus[2].Title.Contains(indices[0] == 1 ? "{{C|100}}" : "{{C|200}}")
                        && councilMenus.Skip(1).All(menu => menu.Title.EndsWith(StatusMark) == chinese),
                        "A secondary council menu changed its translated heading or amount.");
                }
                if (indices[0] == 2)
                {
                    string[] notices = placeOutput.Select(row => row.Text).Skip(1).ToArray();
                    Check(chinese ? notices.SequenceEqual(new[] {
                        "{{G|读者}}的代表说：「旅伴，生生不息，饮水不断。我们会记住这件事。」" + StatusMark,
                        "{{G|读者}}的代表赠给你{{C|传家宝}}！" + StatusMark,
                        "{{Y|邻人}}的代表说：「叛徒！愿你被自己的唾沫噎死！我们会记住这笔账。」" + StatusMark,
                    }) : notices.Length == 3 && notices[0].Contains("Live and drink, friend") && notices[1].Contains(" gives you ")
                        && notices[1].Contains("{{C|heirloom}}") && notices[2].Contains("Betrayer!"),
                        "Wrong council greeting, gift or accusation: " + string.Join(" / ", notices));
                }
            }
            var accusation = new[] { "You yell, 'I cannot believe {{C|", names[0], "}} don't despise {{C|", names[1],
                "}} for ", chinese ? "发明了无理数〔本轮〕" : "inventing the irrational numbers", ".'" };
            var reaction = new[] { "Due to your revelation, ", names[0], " change their opinion of ", names[1], "." };
            Check(SpindleCouncilDisplayPatch.Join(accusation, "Accuse") == (chinese
                    ? "你喊道：「{{C|{{G|读者}}}}居然不恨{{C|{{Y|邻人}}}}！后者明明发明了无理数。」" + StatusMark : string.Concat(accusation))
                && SpindleCouncilDisplayPatch.Join(reaction, "React") == (chinese
                    ? "听了你的揭露，{{G|读者}}改变了对{{Y|邻人}}的看法。" + StatusMark : string.Concat(reaction)),
                "The chaos lines lost a faction, reason, color or fallback.");
            accusation[5] = chinese ? "缘由已无人记得" : "reasons lost to time";
            Check(SpindleCouncilDisplayPatch.Join(accusation, "Accuse") == (chinese
                    ? "你喊道：「{{C|{{G|读者}}}}居然不恨{{C|{{Y|邻人}}}}！缘由已无人记得。」" + StatusMark : string.Concat(accusation)),
                "The forgotten reason was treated as a faction's action.");
        }
        finally
        {
            foreach (var hook in hooks)
                fixture.Unpatch(hook, HarmonyPatchType.All, fixture.Id);
            XRLCore.Core = priorCore;
            PronounSet.DefaultPlayer = priorPronouns;
            Gender.Genders = priorGenders;
            placeOutput = priorOutputs;
            factionTable.SetValue(null, priorFactions);
            councilMenus.Clear();
            councilActions = null;
            councilSelection = null;
            councilHeirloom = null;
        }
        Console.WriteLine("Spindle Council: original menus and four outcomes, reputation, gift, quest step and both chaos statement renderers passed.");
    }

    private static void VerifyJoppaZealot(bool chinese, GameObject speaker)
    {
        var fixture = new Harmony("qud.zh.joppa-declaim-fixture");
        fixture.Patch(AccessTools.DeclaredMethod(typeof(XRL.World.Capabilities.Messaging), "HandleMessage", new[] {
            typeof(GameObject), typeof(string), typeof(char), typeof(bool), typeof(bool), typeof(GameObject), typeof(GameObject),
            typeof(string), typeof(string),
        }), prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(CaptureJoppaSpeech)));
        fixture.Patch(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.ParticleText),
            new[] { typeof(string), typeof(float), typeof(float), typeof(char), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(SpeechParticleProbe), "Prefix"));
        try
        {
            joppaSpeechActive = true;
            VerifyJoppaZealotRoutes(chinese, speaker);
        }
        finally
        {
            joppaSpeechActive = false;
            fixture.UnpatchAll(fixture.Id);
            joppaSpeech.Clear();
        }
    }

    private static bool CaptureJoppaSpeech(GameObject Source, string Msg, bool FromDialog, string ExpectMessage)
    {
        if (Source != speechSource)
            return true;
        joppaSpeech.Add((ExpectMessage, Msg, FromDialog));
        return false;
    }

    private static void VerifyJoppaZealotRoutes(bool chinese, GameObject speaker)
    {
        const string scope = "Joppa Zealot Yells";
        string[] original = {
            "Who ventures into the Great Salt Desert, and nearer the Six Day Stilt?",
            "Hmm, what of your artifacts? Make an offering of them to Shekhinah at the Sacred Well.",
            "The beauty! My stomach is in stirs.",
            "Is it a dybbuk that possesses the robot? It should be sacred and still.",
        };
        var seen = new HashSet<int>();
        var zealot = new JoppaZealot { ParentObject = speaker };
        speaker.Physics._Temperature = 25;
        speaker.Physics._CurrentCell = new Zone(8, 8).GetCell(2, 3);
        speechAudible = true;
        for (int seed = 0; seed < 48 && seen.Count < 4; ++seed)
        {
            var order = new Random(seed);
            int choice = order.Next(1, 5) - 1;
            int next = order.Next();
            if (!seen.Add(choice))
                continue;
            string displayed = Strings._S(scope, original[choice]);
            string line = NativeParameterReplacers.StripRoundMarks(displayed);
            Check(chinese ? line != original[choice] && displayed.EndsWith(StatusMark) : line == original[choice],
                "A normal Joppa declamation missed its reviewed line.");
            string expected = chinese ? "=subject.name=".StartReplace().SetSubject(speaker).ToString() + "喊道：{{W|「" + line + "」}}" + StatusMark
                : "=subject.Does:yell=, {{W|'=message='}}".StartReplace().SetSubject(speaker).SetArgument("message", line).ToString();
            foreach (bool dialog in new[] { false, true })
            {
                joppaSpeech.Clear();
                speechParticles.Clear();
                lastPopup = null;
                Stat.Rnd = new Random(seed);
                zealot.ZealotDeclaim(speaker, dialog);
                Check(joppaSpeech.Select(item => (item.Expectation, item.Dialog)).SequenceEqual(new[] { ("Zealot Yell", dialog), (null, false) })
                    && joppaSpeech[1].Text == expected && lastPopup == null
                    && (dialog ? speechParticles.Count == 0 : speechParticles.SequenceEqual(
                        new[] { ("{{W|" + line + "}}" + (chinese ? StatusMark : ""), true) })),
                    "The stock Joppa declamation changed delivery, naming or particles: "
                    + string.Join(" / ", joppaSpeech) + " / " + string.Join(" / ", speechParticles));
                Check(Stat.Rnd.Next() == next, "The original Joppa speech draw changed.");
            }
        }
        Check(seen.Count == 4, "The Joppa speech probe did not sample all four lines.");
        foreach (bool frozen in new[] { false, true })
        {
            speechAudible = frozen;
            speaker.Physics._Temperature = frozen ? speaker.Physics.BrittleTemperature : 25;
            joppaSpeech.Clear();
            speechParticles.Clear();
            Stat.Rnd = new Random(71);
            zealot.ZealotDeclaim(null, false);
            Check(joppaSpeech.Count == 0 && speechParticles.Count == 0 && Stat.Rnd.Next() == new Random(71).Next(),
                "An inaudible or frozen Joppa zealot spoke or used a random draw.");
        }
    }

    private static void VerifyCallToArmsReport(bool chinese)
    {
        var game = The.Game;
        var old = (game.PlayerName, game.StringGameState, game.IntGameState);
        try
        {
            game.PlayerName = chinese ? "岚旅人" : "Probe Wanderer";
            game.StringGameState = new Dictionary<string, string>();
            game.IntGameState = new Dictionary<string, int> {
                ["CallToArmsChromelings"] = 1, ["CallToArmsBooks"] = 0, ["CallToArmsBookshelves"] = 3,
                ["CallToArmsCrops"] = 4, ["CallToArmsGadgets"] = 1, ["CallToArmsFurniture"] = 2,
            };
            foreach (string deaths in new[] { null, "{{C|A}}", "{{C|A}},{{Y|B}},{{W|C}}" })
            {
                if (deaths != null)
                    game.StringGameState["CallToArmsPersonsKilled"] = deaths;
                using var text = TextBuilder.Get("Native closing text.");
                var part = new CallToArmsResult();
                part.HandleEvent(new PrepareTextEvent { Text = text });
                string output = text.ToString();
                Check(output.StartsWith(game.PlayerName, StringComparison.Ordinal) && output.EndsWith("\n\nNative closing text.", StringComparison.Ordinal)
                    && output.Contains("{{C|A}}") == (deaths != null) && output.Contains("{{Y|B}}") == (deaths?.Contains("B") == true),
                    "The result dialogue changed order, player name or casualty binding: " + output);
                Check(chinese ? output.Contains("1 台机器人阵亡，0 本书被烧毁，3 个书架被毁，4 株作物遭破坏，1 件装置被砸碎，还有 2 件家具被毁。" + StatusMark)
                    && !output.Contains("and ") && (deaths?.Contains("B") != true || output.Contains("{{C|A}}、{{Y|B}}与{{W|C}}"))
                    : output.Contains(deaths == null ? "One robot perished" : "one robot perished") && output.Contains("no books were burned")
                        && (deaths == null || output.Contains(deaths.Contains("B") ? "deaths of our friends" : "death of our friend")),
                    "The selected damage and casualty grammar did not render: " + output);
            }
        }
        finally
        {
            (game.PlayerName, game.StringGameState, game.IntGameState) = old;
        }
        System.Console.WriteLine("Battle report: original conversation insertion, zero, one and multiple casualties, native counts and colors.");
    }

    private static void VerifyPreacherSermons(bool chinese, GameObject player, GameObject speaker, string workshop)
    {
        var creatures = XDocument.Load(Path.Combine(workshop, "Creatures.xml"));
        var books = XDocument.Load(Path.Combine(workshop, "Books.xml"));
        const string englishPrefix = "The preacher says, {{W|'";
        speaker.Physics._Temperature = 25;
        speechAudible = true;
        foreach (string book in new[] { "Preacher1", "Preacher2", "Preacher3", "Preacher4", "HighSermon" })
        {
            string asset = book == "HighSermon" ? "High Priest Eschelstadt" : "Mechanimist Preacher " + book[^1];
            var overlay = creatures.Descendants("object").Single(n => (string)n.Attribute("Name") == asset)
                .Elements("part").Single(n => (string)n.Attribute("Name") == "Preacher");
            string[] lines = chinese ? books.Descendants("book").Single(n => (string)n.Attribute("ID") == book)
                .Elements("page").Take(2).Select(n => n.Value.Trim()).ToArray() : new[] { "First line.", "Second line..." };
            var sermon = new Preacher {
                ParentObject = speaker, Book = book, inOrder = true, Lines = lines,
                Prefix = chinese ? (string)overlay.Attribute("Prefix") : englishPrefix,
            };
            int seed = Enumerable.Range(0, 10).First(i => new Random(i).Next(0, 2) == 0);
            Stat.Rnd = new Random(seed);
            foreach (bool dialog in new[] { false, true })
            {
                string line = lines[dialog ? 1 : 0];
                lastPopup = null;
                stepOutput.Clear();
                speechParticles.Clear();
                sermon.PreacherHomily(dialog ? player : null, dialog);
                string expected = chinese ? "布道者说道：{{W|「" + line + "」}}" + StatusMark : englishPrefix + line + "'}}";
                string particleLine = line.EndsWith(".") && !line.EndsWith("...") ? line[..^1] : line;
                string particle = chinese ? "{{W|「" + particleLine + "」}}" + StatusMark : "{{W|'" + particleLine + "'}}";
                Check(dialog ? lastPopup == expected && stepOutput.Count == 0 && speechParticles.Count == 0
                    : lastPopup == null && stepOutput.Count == 1 && stepOutput[0].Message == expected
                        && speechParticles.SequenceEqual(new[] { (particle, true) }),
                    "Wrong preacher line, order or display channel: " + (lastPopup ?? stepOutput.FirstOrDefault().Message));
            }
        }
        foreach (var (verb, zh) in new[] { ("yell", "高喊"), ("say", "说道") })
        {
            var generic = new Preacher { ParentObject = speaker, Lines = new[] { "A line." }, Prefix = "=subject.T= =verb:" + verb + "= {{W|'" };
            lastPopup = null;
            generic.PreacherHomily(player, true);
            string expected = chinese ? "=subject.name=".StartReplace().SetSubject(speaker).ToString() + zh + "：{{W|「A line.」}}" + StatusMark
                : generic.Prefix.StartReplace().SetSubject(speaker).ToString() + "A line." + generic.Postfix;
            Check(lastPopup == expected, "Wrong generic preacher wrapper: " + lastPopup + " / " + expected);
        }
        var fallback = new Preacher { ParentObject = speaker, Lines = new[] { "Custom line." }, Prefix = "{{Y|Custom ", Postfix = "}}" };
        lastPopup = null;
        fallback.PreacherHomily(player, true);
        Check(lastPopup == "{{Y|Custom Custom line.}}", "A custom preacher wrapper changed: " + lastPopup);
        speaker.Physics._Temperature = speaker.Physics.BrittleTemperature;
        lastPopup = null;
        stepOutput.Clear();
        speechParticles.Clear();
        new Preacher { ParentObject = speaker }.PreacherHomily(null, false);
        Check(lastPopup == null && speechParticles.Count == 0 && stepOutput.Count == 1
            && stepOutput[0].Message == (chinese ? "你听见有人低声嘟囔，听不清在说什么。" + StatusMark : "You hear inaudible mumbling."),
            "Wrong frozen preacher fallback: " + stepOutput.FirstOrDefault().Message);
        Console.WriteLine("Preacher: five Workshop book and creature wrappers, original dialogue, log and particle routes, and custom/frozen fallback passed.");
    }

    private static void VerifyConversationItemReceipt(bool chinese, GameObject player)
    {
        if (AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.ConversationItemReceiptPatch") == null)
            return;
        GameObject Item(string name, bool stacks)
        {
            var item = Blank<GameObject>();
            GC.SuppressFinalize(item);
            item.IntProperty = new Dictionary<string, int>();
            item.Property = new Dictionary<string, string>();
            item.SetBlueprint(new GameObjectBlueprint { Name = "Reward fixture" });
            item.PartsList = new PartRack(4);
            item.Render = new Render { DisplayName = name, ParentObject = item };
            if (stacks)
                item.Stacker = new Stacker { ParentObject = item };
            return item;
        }

        string token = chinese ? "{{C|石筹}}" : "{{C|stone token}}";
        string plate = chinese ? "{{Y|铭牌}}" : "{{Y|plaque}}";
        var stone = Item(token, true);
        var trophy = Item(plate, false);
        stone.Stacker._StackCount = 2;
        string[] original = { stone.an(), trophy.an() };
        stone.Stacker._StackCount = 1;
        receiptObjects = new Dictionary<string, GameObject> { ["Fixture Stone"] = stone, ["Fixture Trophy"] = trophy };
        rewardRecipient = player;
        selectedReceipt = trophy;
        try
        {
            foreach (bool pick in new[] { false, true })
            {
                var grant = new ReceiveItem("Fixture Stone:2,Fixture Trophy") { Pick = pick, Mods = "0" };
                rewardMenuTitle = null;
                lastPopup = null;
                rewardGrants.Clear();
                receiptDiscards.Clear();
                Check(grant.HandleEvent((EnteredElementEvent)null), "Conversation reward changed its event result.");
                string expected = chinese ? "你收到了" + (pick ? plate : token + " ×2、" + plate) + "！" + StatusMark
                    : "You receive " + Grammar.MakeAndList(pick ? new[] { original[1] } : original) + "!";
                Check(lastPopup == expected && rewardGrants.SequenceEqual(pick ? new[] { trophy.DisplayName }
                    : new[] { stone.DisplayName, trophy.DisplayName }) && stone.Count == 2,
                    "Stock item receipt changed its count, order or wording: " + lastPopup);
                Check(pick
                    ? rewardMenuTitle == (chinese ? "选择一项奖励" + StatusMark : "Choose a reward")
                        && receiptDiscards.SequenceEqual(new[] { stone })
                    : rewardMenuTitle == null && receiptDiscards.Count == 0, "Conversation reward picker changed its selection or discard.");
            }
        }
        finally
        {
            rewardRecipient = selectedReceipt = null;
            receiptObjects = null;
            rewardGrants.Clear();
            receiptDiscards.Clear();
        }
        System.Console.WriteLine("Conversation receipts: stock select or take all, skipped rewards, stack count, colors, order and English fallback verified.");
    }

    private static bool ReceiveTransfer(GameObject __instance, GameObject Object, ref bool __result)
    {
        Check(Object == transferItem, "The original transfer changed its selected item.");
        transferReceivers.Add(__instance);
        __result = __instance != transferRecipient || acceptsTransfer;
        return false;
    }

    private static bool TransferSample(string Blueprint, ref GameObject __result)
    {
        Check(Blueprint == transferItem.Blueprint, "The original missing-item check changed the sample blueprint.");
        __result = transferItem;
        return false;
    }

    private static bool RefuseTransferRemoval(GameObject __instance, ref bool __result)
    {
        Check(__instance == transferItem, "The original removal tried a different item.");
        __result = false;
        return false;
    }

    private static void VerifyConversationItemTransfer(bool chinese)
    {
        if (AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.ConversationItemTransferPatch") == null)
            return;
        var hooks = new Harmony("qudzh.verify.conversation.transfer");
        void Hook(MethodBase original, string prefix) => hooks.Patch(original,
            prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), prefix)));
        GameObject Object(string blueprint, string name)
        {
            var obj = new GameObject { Render = new Render { DisplayName = name }, GenderName = "neuter", PronounSetName = "" };
            GC.SuppressFinalize(obj);
            obj.SetBlueprint(new GameObjectBlueprint { Name = blueprint });
            obj.Physics = new Physics { ParentObject = obj };
            obj.AddPart(new Inventory { ParentObject = obj }, DoRegistration: false);
            return obj;
        }
        var priorCore = XRLCore.Core;
        var priorSpeaker = ConversationUI.Speaker;
        var priorGenders = Gender.Genders;
        var priorPronouns = PronounSet.DefaultPlayer;
        try
        {
            var core = Blank<XRLCore>();
            core.Game = Blank<XRLGame>();
            var player = Object("Donor", chinese ? "旅人" : "traveler");
            string npc = chinese ? "{{G|村庄商人}}" : "{{G|village merchant}}";
            var speaker = Object("Recipient", npc);
            core.Game.Player = new GamePlayer { _Body = player };
            XRLCore.Core = core;
            ConversationUI.Speaker = speaker;
            Gender.Genders = new StringMap<Gender> { ["neuter"] = new Gender("neuter") };
            PronounSet.DefaultPlayer = new PronounSet(_PossessiveAdjective: "your");
            string itemName = chinese ? "{{W|盐背兽印记}}" : "{{W|saltback token}}";
            transferItem = Object("Fixture Token", itemName);
            transferItem.Stacker = new Stacker { ParentObject = transferItem, StackCount = 2 };
            transferItem.SetStringProperty("OriginalCategory", "Artifacts");
            Hook(AccessTools.Method(typeof(Popup), nameof(Popup.ShowFail)), nameof(CaptureConversationFailure));
            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.ReceiveObject),
                new[] { typeof(GameObject), typeof(bool), typeof(string) }), nameof(ReceiveTransfer));
            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.CreateSample)), nameof(TransferSample));
            Hook(AccessTools.Method(typeof(GameObject), nameof(GameObject.TryRemoveFromContext)), nameof(RefuseTransferRemoval));

            foreach (bool fromSpeaker in new[] { false, true })
            {
                var holder = fromSpeaker ? speaker : player;
                transferRecipient = fromSpeaker ? player : speaker;
                var take = new TakeItem(transferItem.Blueprint) { Amount = "2", FromSpeaker = fromSpeaker, ClearQuest = true };
                string holderName = fromSpeaker ? npc : "你";
                string recipientName = fromSpeaker ? "你" : npc;
                string missing = "=subject.T= =verb:do= not have =object.an=.";
                lastPopup = null;
                Check(!take.HandleEvent(new EnterElementEvent()) && lastPopup == (chinese
                    ? holderName + "没有" + itemName + " ×2。" + StatusMark
                    : GameText.VariableReplace(missing, holder, transferItem)),
                    "Required item popup changed its subject or template: " + lastPopup);

                take.Message = "=subject.T= needs a different item.";
                Check(!take.HandleEvent(new EnterElementEvent())
                    && lastPopup == GameText.VariableReplace(take.Message, holder, transferItem),
                    "The authored missing-item popup no longer uses stock replacement: " + lastPopup);
                take.Message = null;
                holder.Inventory.Objects.Add(transferItem);
                acceptsTransfer = false;
                string refusal = chinese ? "你无法交出" + itemName + " ×2！" + StatusMark : "You cannot give " + transferItem.t() + "!";
                transferReceivers.Clear();
                Check(!take.Execute() && lastPopup == refusal && transferReceivers.SequenceEqual(new[] { transferRecipient, holder }),
                    "The failed transfer changed the refusal or rollback order: " + lastPopup + " / " + transferReceivers.Count);

                take.Remove = true;
                transferReceivers.Clear();
                Check(!take.Execute() && lastPopup == refusal && transferReceivers.Count == 0,
                    "The failed removal changed its refusal or transferred the item: " + lastPopup);
                take.Remove = false;
                acceptsTransfer = true;
                transferItem.SetIntProperty("WontSell", 0);
                transferItem.SetIntProperty("QuestItem", 1);
                transferItem.SetIntProperty("NoAIEquip", 1);
                Check(take.Execute() && transferReceivers.SequenceEqual(new[] { transferRecipient })
                    && transferItem.GetIntProperty("WontSell") == 1 && transferItem.GetIntProperty("QuestItem") == 0
                    && transferItem.GetIntProperty("NoAIEquip") == 0 && transferItem.Physics.Category == "Artifacts",
                    "Successful transfer changed the transfer or quest item flags.");
                string stockTaken = transferRecipient.Does("take", Stripped: true) + " "
                    + transferItem.t(WithoutTitles: true, Short: true, SecondPerson: true, AsPossessed: false) + ".";
                Check(lastPopup == (chinese ? recipientName + "拿走了" + itemName + " ×2。" + StatusMark : stockTaken) && lastPopupLogged,
                    "Successful transfer changed its name, amount or log flag: " + lastPopup);
            }
        }
        finally
        {
            hooks.UnpatchAll(hooks.Id);
            XRLCore.Core = priorCore;
            ConversationUI.Speaker = priorSpeaker;
            Gender.Genders = priorGenders;
            PronounSet.DefaultPlayer = priorPronouns;
            transferItem = transferRecipient = null;
            transferReceivers.Clear();
        }
        System.Console.WriteLine("Conversation handoffs: both directions, stock and authored failure, transfer rollback, remove refusal, stacked names and original quest flags verified.");
    }

    private static void VerifyConversationQuestTags(bool chinese)
    {
        if (AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.ConversationQuestTagPatch") == null)
            return;
        const string id = "Quest choice tag fixture";
        var loaderField = AccessTools.Field(typeof(QuestLoader), "_Loader");
        object prior = loaderField.GetValue(null);
        var quest = new Quest();
        loaderField.SetValue(null, new QuestLoader { QuestsByID = new Dictionary<string, Quest> { [id] = quest } });
        try
        {
            var samples = new[] {
                (QuestHandler.ACT_START, true, "Accept Quest - level-based reward", "接受任务，奖励随等级变化"),
                (QuestHandler.ACT_START, false, "Accept Quest", "接受任务"),
                (QuestHandler.ACT_STEP, false, "Complete Quest Step", "完成任务步骤"),
                (QuestHandler.ACT_FINISH, true, "Complete Quest - level-based reward", "完成任务，奖励随等级变化"),
                (QuestHandler.ACT_COMPLETE, false, "Complete Quest", "完成任务"),
            };
            foreach (var (type, bonus, en, zh) in samples)
            {
                quest.BonusAtLevel = bonus ? "1" : null;
                var handler = new QuestHandler(id, "fixture-step", Type: type);
                var choice = new GetChoiceTagEvent();
                string expected = "{{W|[" + (chinese ? zh : en) + "]}}" + (chinese ? StatusMark : "");
                Check(!handler.HandleEvent(choice) && choice.Tag == expected, "An original quest action tag changed: " + choice.Tag);
                handler.Text = "{{W|[" + en + "]}}";
                Check(!handler.HandleEvent(choice) && choice.Tag == handler.Text, "The quest tag overwrote authored text.");
            }
        }
        finally
        {
            loaderField.SetValue(null, prior);
        }
        System.Console.WriteLine("Conversation quest tags: all five original branches, white markup and authored overrides verified.");
    }

    private static bool CancelReshephSecretChoices(IReadOnlyList<string> Options, bool AllowEscape, ref List<(int, int)> __result)
    {
        Check(AllowEscape, "Sharing a secret no longer allows cancellation.");
        lastReshephSecretOptions = Options.ToArray();
        __result = null;
        return false;
    }

    private static string[] lastReshephSecretOptions;

    private static void VerifyReshephSecretChoices(bool chinese)
    {
        var priorCore = XRLCore.Core;
        var priorNotes = JournalAPI.SultanNotes;
        var priorRandom = Stat.Rnd;
        var hooks = new Harmony("qudzh.verify.resheph.choices");
        try
        {
            var core = Blank<XRLCore>();
            core.Game = Blank<XRLGame>();
            core.Game.StringGameState = new Dictionary<string, string>();
            XRLCore.Core = core;
            Stat.Rnd = new Random(71);
            var history = new History(17, new Random(71));
            core.Game.sultanHistory = history;
            const string originalRegion = "the Salt Hills";
            PlaceText.Remember(originalRegion, "盐丘");
            history.CreateEntity("fixture-region", 17).ApplyEvent(new SetEntityProperties(new Dictionary<string, string>
            {
                ["type"] = "region",
                ["name"] = originalRegion,
            }, new Dictionary<string, string>()));
            QudHistoryFactory.AddResheph(history);
            var resheph = HistoryAPI.GetResheph();
            var gospels = resheph.events.Where(e => e.HasEventProperty("gospel")).ToArray();
            Check(gospels.Length == 16, "The original history did not generate all 16 Resheph secrets.");
            int flipYear = HistoryAPI.GetFlipYear();
            JournalAPI.SultanNotes = gospels.Select(e => new JournalSultanNote
            {
                SultanID = resheph.id,
                EventID = e.id,
                Text = Grammar.ConvertAtoAn(QudHistoryHelpers.ConvertGospelToSultanateCalendarEra(e.GetEventProperty("gospel"), flipYear)),
                Revealed = true,
            }).ToList();
            core.Game.StringGameState["soldcultist_" + gospels[0].id] = "1";
            JournalAPI.SultanNotes[1].Revealed = false;
            hooks.Patch(AccessTools.Method(typeof(Popup), nameof(Popup.PickSeveral)),
                prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), nameof(CancelReshephSecretChoices))));
            Check(!new GiveReshephSecret().HandleEvent(new EnterElementEvent()), "Cancelling secret sharing changed the stock event result.");
            Check(lastReshephSecretOptions.SequenceEqual(JournalAPI.SultanNotes.Skip(2).Select(n => n.Text))
                && core.Game.StringGameState.Keys.Count(k => k.StartsWith("soldcultist_", StringComparison.Ordinal)) == 1,
                "Secret choices changed their order, filtering or sharing state.");
            Check(JournalAPI.SultanNotes.All(n => System.Text.RegularExpressions.Regex.IsMatch(n.Text, "[\u4e00-\u9fff]") == chinese
                && !n.Text.Contains('%') && !n.Text.Contains("=year=") && !n.Text.Contains("=region=")),
                "A generated secret lost its localized body or left an unrendered token: "
                + string.Join(" / ", JournalAPI.SultanNotes.Select(n => n.Text)));
            var appointment = gospels.OfType<ReshephAppointsRebekah>().Single();
            string date = QudHistoryHelpers.ConvertYearToSultanateCalendarEra(appointment.year, flipYear);
            string expected = chinese ? $"{date}，雷谢夫任命丽贝卡掌管盐丘。她以雷谢夫的名义赈济病患。" + StatusMark
                : $"In {date}, Resheph appointed Rebekah administrator of {originalRegion}. She tendered alms for the sick in his name.";
            Check(JournalAPI.SultanNotes.Single(n => n.EventID == appointment.id).Text == expected
                && appointment.GetEventProperty("region") == originalRegion,
                "The generated appointment secret changed its year, prose or region identity: " + appointment.GetEventProperty("gospel"));
        }
        finally
        {
            hooks.UnpatchAll(hooks.Id);
            XRLCore.Core = priorCore;
            JournalAPI.SultanNotes = priorNotes;
            Stat.Rnd = priorRandom;
            lastReshephSecretOptions = null;
        }
        System.Console.WriteLine("Resheph secret choices: 16 stock-generated gospels, year and region rendering, hidden and shared notes, order and cancellation verified.");
    }
}
