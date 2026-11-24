using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Qud.API;
using XRL;
using XRL.Rules;
using XRL.UI;
using XRL.World;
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
            Check(Object == rewardItem, "The quest granted a different item.");
            rewardGrants.Add(Object.DisplayName);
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

    private static void VerifyRewardAndSpeech(bool chinese, GameObject player, GameObject zealotObject)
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
    }
}
