using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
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
using XRL.UI;
using XRL.World;
using XRL.World.Conversations;
using XRL.World.Conversations.Parts;
using XRL.World.Effects;
using XRL.World.Parts;
using XRL.World.Parts.Mutation;
using XRL.World.Text;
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
    private static GameObject speechSource;
    private static bool speechAudible;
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

    private static void VerifyRewardAndSpeech(bool chinese, GameObject player, GameObject zealotObject, string workshop)
    {
        if (AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.KithAndKinRewardPatch") == null)
            return;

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
}
