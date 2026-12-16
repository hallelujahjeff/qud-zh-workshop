// Test-only. Copy into the isolated test mod alongside QuestDisplayPatch.cs.
// Start CoQ with -qudZhCombatTest -savepath <empty-test-profile> -logFile <log>.
// Use Chinese, enable C# mods and keep the game active in the background.
// Require "QudZhCombat PASS" in the new log. Never package this file with the mod.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using XRL.World;
using XRL.World.Capabilities;
using Debug = UnityEngine.Debug;

namespace HallelujahJeff.QudZhWorkshopProbe
{
    [HarmonyPatch]
    internal static class CombatSmokeTest
    {
        private static readonly List<string> Output = new List<string>();
        internal static bool Running;
        private static bool started;

        internal static bool Enabled => Environment.GetCommandLineArgs().Contains("-qudZhCombatTest");

        private static IEnumerable<MethodBase> TargetMethods() =>
            AccessTools.GetDeclaredMethods(typeof(Messaging)).Where(m =>
                m.Name == "HandleMessage" && m.GetParameters()[1].ParameterType == typeof(string));

        private static bool Prefix(string Msg, string ExpectMessage)
        {
            if (!Running)
                return true;
            Output.Add(ExpectMessage == null ? Msg : "Unexpected marker " + ExpectMessage);
            return false;
        }

        private static void CheckBuilder(string name, int captures)
        {
            var code = PatchProcessor.GetCurrentInstructions(AccessTools.Method(typeof(Messaging), name));
            var helpers = code.Select(i => i.operand).OfType<MethodInfo>()
                .Where(m => m.DeclaringType.Assembly == typeof(CombatSmokeTest).Assembly).ToArray();
            if (helpers.Count(m => m.Name == "Decode") != 1 ||
                helpers.Count(m => m.Name == "Capture") != captures ||
                helpers.Count(m => m.Name == "Display") != 2)
                throw new Exception(name + " incomplete: " + string.Join(",", helpers.Select(m => m.Name)));
        }

        private static void CheckRoutes()
        {
            foreach (var group in NarrativeRouteRules.Rules.GroupBy(r => r.Caller))
            {
                var method = GameMethods.Resolve(group.Key);
                var code = PatchProcessor.GetCurrentInstructions(method);
                foreach (var rule in group)
                {
                    // Other patches can add extra encoders to the same caller. Match the
                    // key, encoder and destination together, including payload arguments.
                    int index = code.FindIndex(i => i.LoadsConstant(rule.Loc));
                    int call = index < 0 ? -1 : code.FindIndex(index + 1, i => i.operand is MethodInfo m
                        && m.DeclaringType == typeof(NarrativeRoutePatch)
                        && m.Name.StartsWith("Encode", StringComparison.Ordinal));
                    if (call < 0 || call - index > 8 || call + 1 >= code.Count ||
                        !(code[call + 1].operand is MethodInfo target) || target.QudId() != rule.Destination)
                        throw new Exception("Missing narrative route " + rule.Loc + " in " + rule.Name);
                }
            }
            Debug.Log("QudZhCombat routes " + NarrativeRouteRules.Rules.Length);
        }

        private static void CheckOutput(string expected, Action action)
        {
            Output.Clear();
            action();
            if (Output.Count != 1 || Output[0] != expected)
                throw new Exception("Expected " + expected + ", got " + string.Join(" / ", Output));
            Debug.Log("QudZhCombat output " + expected);
        }

        private static void CheckMessages()
        {
            var bear = GameObject.Create("Bear");
            var insect = GameObject.Create("Giant Centipede");
            var dagger = GameObject.Create("Dagger");
            var player = XRL.Core.XRLCore.Core.Game.Player;
            CheckOutput("{{G|熊死了！}}", () => bear.Brain.DidX("die", null, "!", Color: "G",
                AlwaysVisible: true, ExpectMessage: NarrativeRoutePatch.Encode("LOC-000926")));
            for (int i = 0; i < 2; i++)
            {
                string actor = i == 0 ? "熊" : "你";
                if (i == 1)
                    player._Body = bear;
                CheckOutput(actor + "过热了！", () => Messaging.XDidY(bear, "overheat", EndMark: "!",
                    AlwaysVisible: true, ExpectMessage: NarrativeRoutePatch.Encode("LOC-000814")));
                CheckOutput(actor + "与巨型蜈蚣建立了联系。", () => Messaging.XDidYToZ(bear, "link", "with", insect,
                    AlwaysVisible: true, ExpectMessage: NarrativeRoutePatch.Encode("LOC-002107")));
                CheckOutput(actor + "对巨型蜈蚣使用了{{w|青铜}}匕首。", () => Messaging.WDidXToYWithZ(
                    bear, "use", null, dagger, "on", insect, AlwaysVisible: true,
                    ExpectMessage: NarrativeRoutePatch.Encode("LOC-003652")));
            }
            player._Body = GameObject.Create("Snapjaw");
            var slam = XRL.Language.Strings._T("Cudgel Slam Success", "=subject.Does:slam= through =object.the.name=.")
                .SetSubject(bear).SetObject(insect).ToString();
            if (slam != "熊一记猛击，砸穿了巨型蜈蚣。")
                throw new Exception("Cudgel Slam Success: " + slam);
            // Exercise the original callers without supplying any translation key.
            CheckOutput("熊死了！", () => bear.Die(Force: true));
            CheckOutput("巨型蜈蚣死了！", () => insect.Die(Force: true));
        }

        internal static void Run()
        {
            if (!Enabled || started)
                return;
            started = true;
            var core = XRL.Core.XRLCore.Core;
            var previous = core.Game;
            try
            {
                CheckBuilder("XDidY", 1);
                CheckBuilder("XDidYToZ", 5);
                CheckBuilder("WDidXToYWithZ", 9);
                CheckRoutes();
                core.Game = new XRL.XRLGame { Player = new GamePlayer() };
                Running = true;
                CheckMessages();
                Debug.Log("QudZhCombat PASS");
            }
            catch (Exception error)
            {
                Debug.LogError("QudZhCombat FAIL " + error);
            }
            finally
            {
                Running = false;
                core.Game = previous;
                UnityEngine.Application.Quit();
            }
        }
    }

    [HarmonyPatch(typeof(XRL.UI.Options), "UpdateFlags")]
    internal static class CombatTestBackground
    {
        private static void Postfix()
        {
            if (CombatSmokeTest.Enabled)
            {
                UnityEngine.Application.runInBackground = true;
                XRL.Core.XRLCore.bThreadFocus = true;
            }
        }
    }

    // Objects created at the main menu have no map cell.
    [HarmonyPatch(typeof(GameObject), "IsVisible")]
    internal static class CombatTestVisibility
    {
        private static void Postfix(ref bool __result)
        {
            if (CombatSmokeTest.Running)
                __result = true;
        }
    }

    [HarmonyPatch(typeof(Qud.UI.MainMenu), nameof(Qud.UI.MainMenu.Show))]
    internal static class CombatTestMenu
    {
        private static void Postfix() => CombatSmokeTest.Run();
    }
}
