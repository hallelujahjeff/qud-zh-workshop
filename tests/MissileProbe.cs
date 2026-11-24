using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Serialization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using HarmonyLib;
using XRL;
using XRL.Collections;
using XRL.Core;
using XRL.Language;
using XRL.World;
using XRL.World.Parts;

internal static partial class QuestPreviewProbe
{
    private static Dictionary<GameObject, string> missileNames;

    [HarmonyPatch]
    private static class MissileNameProbe
    {
        private static MethodBase TargetMethod() => typeof(GameObject).GetMethods().Single(method =>
            method.Name == nameof(GameObject.GetDisplayName) && !method.GetParameters()[0].ParameterType.IsByRef);

        private static bool Prefix(GameObject __instance, ref string __result)
        {
            if (missileNames == null || !missileNames.TryGetValue(__instance, out string name))
                return true;
            __result = name;
            return false;
        }
    }

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.GetDirectionToward), new[] { typeof(GameObject), typeof(bool) })]
    private static class MissileDirectionProbe
    {
        private static bool Prefix(GameObject __instance, GameObject Object, ref string __result)
        {
            if (missileNames == null)
                return true;
            __result = __instance.IsPlayer() ? "U" : Object.IsPlayer() ? "D" : "N";
            return false;
        }
    }

    private static void VerifyMissileNotices(bool chinese, string catalogPath, string auditPath)
    {
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        const string scope = "HallelujahJeff.QudZh.Missile";
        var patch = Assembly.GetExecutingAssembly().GetType(ns + "MissileNoticePatch");
        if (patch == null)
            return;
        var render = patch.GetMethod("Render", PrivateStatic);
        var translateOutcome = patch.GetMethod("TranslateOutcome", PrivateStatic);
        var missileHit = AccessTools.Method(typeof(MissileWeapon), "MissileHit");
        var stock = PatchProcessor.GetOriginalInstructions(missileHit);
        var current = PatchProcessor.GetCurrentInstructions(missileHit);
        var offsets = (int[])Assembly.GetExecutingAssembly().GetType(ns + "FixedNoticePatch")
            .GetMethod("StockOffsets", PrivateStatic).Invoke(null, new[] { stock });
        var rules = (Array)Assembly.GetExecutingAssembly().GetType(ns + "MissileRules")
            .GetField("Entries", PrivateStatic).GetValue(null);
        var injected = current.Select((instruction, index) => (instruction, index))
            .Where(item => item.instruction.Calls(render)).Select(item => item.index).ToArray();
        Check(injected.Length == 61 && injected.Length == rules.Length, "Wrong missile branch count: " + injected.Length);
        var resources = XElement.Load(catalogPath).Elements("string").Where(row => (string)row.Attribute("Context") == scope)
            .ToDictionary(row => (string)row.Attribute("ID"), row => (string)row.Attribute("Value"));
        var originalStockTail = new List<CodeInstruction>();
        var result = new List<string> { "site,status,destination" };
        var oldCore = XRLCore.Core;
        GameObject Fixture()
        {
            var actor = (GameObject)FormatterServices.GetUninitializedObject(typeof(GameObject));
            GC.SuppressFinalize(actor);
            actor.PartsList = new PartRack(8);
            actor.IntProperty = new Dictionary<string, int> { ["ProperNoun"] = 1 };
            return actor;
        }
        var player = Fixture();
        var attacker = Fixture();
        var owner = Fixture();
        var defender = Fixture();
        var projectile = Fixture();
        var origin = Fixture();
        var core = (XRLCore)FormatterServices.GetUninitializedObject(typeof(XRLCore));
        var game = (XRLGame)FormatterServices.GetUninitializedObject(typeof(XRLGame));
        game.Player = new GamePlayer { _Body = player };
        core.Game = game;
        XRLCore.Core = core;
        missileNames = new Dictionary<GameObject, string>
        {
            [player] = "玩家", [attacker] = "开火者", [owner] = "持有者", [defender] = "目标",
            [projectile] = "{{C|弹丸}}", [origin] = "显名来源",
        };
        try
        {
            const string mental = ", but your mental attack has no effect";
            const string grapple = ", but manages to latch on anyway";
            const string modText = "〈模组附加效果〉";
            if (chinese)
            {
                Check((string)translateOutcome.Invoke(null, new object[] { mental + grapple }) == "，但你的精神攻击不起作用，但仍然挂住了",
                    "Stock outcome order or fragments changed.");
                Check((string)translateOutcome.Invoke(null, new object[] { mental + modText }) == "，但你的精神攻击不起作用" + modText,
                    "A mod-supplied outcome fragment was lost.");
                var lookup = typeof(StringsLoader).GetMethod("ContextStrings", PrivateStatic);
                var context = (StringMap<string>)lookup.Invoke(null, new object[] { scope });
                var global = (StringMap<string>)lookup.Invoke(null, new object[] { null });
                const string key = scope + ":PANEL-0600B131-01CF";
                string original = resources[key];
                Check(context.Remove(key) && global.Remove(key), "Could not temporarily remove the missile template.");
                try
                {
                    Check(render.Invoke(null, new object[] { 0, null, null, null, null, null, false, 0, null, null }) == null,
                        "A missing template bypassed the original message expression.");
                }
                finally
                {
                    context[key] = original;
                    global[key] = original;
                }
            }
            for (int i = 0; i < rules.Length; i++)
            {
                var rule = rules.GetValue(i);
                var ruleType = rule.GetType();
                object Field(string name) => ruleType.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(rule);
                string site = (string)Field("Site");
                int originalEnd = Array.IndexOf(offsets, (int)Field("End"));
                int originalCall = Array.IndexOf(offsets, (int)Field("Call"));
                int branch = injected[i] + 2;
                Check(current[branch].opcode == OpCodes.Brtrue && current[branch - 1].opcode == OpCodes.Dup
                    && current[branch + 1].opcode == OpCodes.Pop && (int)current[injected[i] - 10].operand == i,
                    "Missile fallback edge missing: " + site);
                var join = (Label)current[branch].operand;
                int end = current.FindIndex(instruction => instruction.labels.Contains(join));
                originalStockTail.Clear();
                originalStockTail.AddRange(stock.GetRange(originalEnd, originalCall - originalEnd + 1));
                Check(end > branch && originalStockTail.Select(item => item.opcode).SequenceEqual(
                    current.Skip(end).Take(originalStockTail.Count).Select(item => item.opcode)),
                    "Missile message consumer flags changed: " + site);
                var called = current[end + originalStockTail.Count - 1].operand as MethodInfo;
                Check(called != null && called.MetadataToken == (int)Field("Destination"), "Missile message consumer changed: " + site);

                string source = Field("Source").ToString();
                string target = Field("Target").ToString();
                string direction = Field("Direction").ToString();
                foreach (var actualDefender in new[] { defender, owner, origin, player })
                {
                    foreach (bool critical in new[] { false, true })
                    {
                        string answer = (string)render.Invoke(null,
                            new object[] { i, attacker, actualDefender, owner, projectile, origin, critical, 3, new Damage(7), mental + modText });
                        if (!chinese)
                        {
                            Check(answer == null, "Stock English message branch was bypassed: " + site);
                            continue;
                        }
                        var expected = new Dictionary<string, string>
                        {
                            ["source"] = missileNames[source == "Attacker" ? attacker : source == "Owner" ? owner : origin],
                            ["target"] = target == "SelfOwner" && actualDefender == owner || target == "SelfOrigin" && actualDefender == origin
                                ? "自己" : actualDefender == player ? "你" : missileNames[actualDefender],
                            ["location"] = direction == "PlayerTowardOwner" || direction == "DefenderTowardOwner" && actualDefender == player
                                ? "上方" : direction == "OwnerTowardDefender" && actualDefender == player ? "下方" : "北边",
                            ["ammo"] = "{{C|弹丸}}", ["projectile"] = "{{C|弹丸}}", ["ownedAmmo"] = "持有者的{{C|弹丸}}",
                            ["critical"] = critical ? "暴击" : "", ["outcome"] = "，但你的精神攻击不起作用" + modText,
                            ["penetrations"] = "3", ["damage"] = "7",
                        };
                        string text = Regex.Replace(resources[scope + ":" + site], "=([a-zA-Z]+)=",
                            match => expected[match.Groups[1].Value]);
                        Check(answer == text, "Wrong missile text for " + site + ": " + answer + " != " + text);
                    }
                }
                result.Add(site + ",verified," + called.MetadataToken.ToString("X8"));
            }
            File.WriteAllLines(auditPath, result);
            System.Console.WriteLine("Missile notices verified: 61 message spans, consumer arguments, two outcome producers, targeting, directions and fallback.");
        }
        finally
        {
            missileNames = null;
            XRLCore.Core = oldCore;
        }
    }
}
