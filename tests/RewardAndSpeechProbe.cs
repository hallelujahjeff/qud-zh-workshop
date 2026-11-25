using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using HarmonyLib;
using Qud.API;
using XRL;
using XRL.Blueprints;
using XRL.Language;
using XRL.Rules;
using XRL.UI;
using XRL.World;
using XRL.World.Conversations;
using XRL.World.Conversations.Parts;
using XRL.World.Parts;
using XRL.World.ZoneParts;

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
