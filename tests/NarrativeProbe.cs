using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using HarmonyLib;
using XRL;
using XRL.Collections;
using XRL.Core;
using XRL.Language;
using XRL.World;
using XRL.World.Anatomy;
using XRL.World.Capabilities;
using XRL.World.Parts;
using XRL.World.Text;

internal static partial class QuestPreviewProbe
{
    private static Dictionary<GameObject, string> narrativeNames;
    private static string narrativeDirection;
    private static List<(GameObject Source, string Text, char Color, bool Dialog, bool Popup,
        GameObject Good, GameObject Bad, string Expectation)> narrativeOutput;

    [HarmonyPatch]
    private static class NarrativeNameProbe
    {
        private static IEnumerable<MethodBase> TargetMethods() => typeof(GameObject).GetMethods()
            .Where(method => (method.Name == "One" || method.Name == "one" || method.Name == "GetDisplayName")
                && method.ReturnType == typeof(string));

        private static bool Prefix(GameObject __instance, ref string __result)
        {
            if (narrativeNames == null || !narrativeNames.TryGetValue(__instance, out string name))
                return true;
            __result = name;
            return false;
        }
    }

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.DescribeDirectionToward),
        new[] { typeof(GameObject), typeof(bool), typeof(bool) })]
    private static class NarrativeDirectionProbe
    {
        private static bool Prefix(ref string __result)
        {
            if (narrativeNames == null)
                return true;
            __result = narrativeDirection;
            return false;
        }
    }

    [HarmonyPatch(typeof(Messaging), "HandleMessage",
        new[] { typeof(GameObject), typeof(TextBuilder), typeof(char), typeof(bool), typeof(bool),
            typeof(GameObject), typeof(GameObject), typeof(string) })]
    private static class NarrativeOutputProbe
    {
        private static bool Prefix(GameObject Source, TextBuilder Msg, char Color, bool FromDialog, bool UsePopup,
            GameObject ColorAsGoodFor, GameObject ColorAsBadFor, string ExpectMessage)
        {
            if (narrativeOutput == null)
                return true;
            narrativeOutput.Add((Source, Msg.ToString(), Color, FromDialog, UsePopup, ColorAsGoodFor, ColorAsBadFor, ExpectMessage));
            return false;
        }
    }

    [HarmonyPatch(typeof(MetricsManager), nameof(MetricsManager.LogException),
        new[] { typeof(string), typeof(Exception), typeof(string) })]
    private static class NarrativeExceptionProbe
    {
        private static void Prefix(string Context, Exception x)
        {
            if (narrativeOutput != null && Context == "XDidYToZ")
                throw new InvalidOperationException("The original narration logged an exception.", x);
        }
    }

    private static void VerifyNarratives(bool chinese, string catalog, string auditDirectory)
    {
        const string Namespace = "HallelujahJeff.QudZhWorkshopProbe.";
        const string Scope = "HallelujahJeff.QudZh.Narrative";
        var rulesType = AccessTools.TypeByName(Namespace + "NarrativeRouteRules");
        if (rulesType == null)
            return;
        var router = AccessTools.TypeByName(Namespace + "NarrativeRoutePatch");
        var display = AccessTools.TypeByName(Namespace + "NarrativeDisplayPatch");
        var encode = AccessTools.Method(router, "Encode");
        var encodeCount = AccessTools.Method(router, "EncodeCount");
        var encodeName = AccessTools.Method(router, "EncodeName");
        var consumer = AccessTools.Method(typeof(Messaging), "XDidYToZ");
        var rules = ((int Caller, int Destination, int Offset, string Name, string Loc)[])AccessTools.Field(rulesType, "Rules").GetValue(null);
        var destinations = rules.Select(row => row.Destination).ToHashSet();
        var byCaller = rules.Select(row => row.Caller).Distinct().ToDictionary(token => token,
            token => PatchProcessor.GetCurrentInstructions(typeof(GameObject).Module.ResolveMethod(token)));
        var consumerCode = PatchProcessor.GetCurrentInstructions(consumer);
        Check(consumerCode.Count(instruction => instruction.Calls(AccessTools.Method(display, "Display"))) == 2
            && consumerCode.Count(instruction => instruction.Calls(AccessTools.Method(display, "Capture"))) == 5,
            "DidXToY did not capture both original display branches.");
        var audit = new List<string> { "LOC,Caller,Status,Display" };
        void Record(string loc, string caller, string status, string value)
            => audit.Add(string.Join(",", new[] { loc, caller, status, value }.Select(s => "\"" + s.Replace("\"", "\"\"") + "\"")));

        var rows = XElement.Load(catalog).Elements("string").Where(row => (string)row.Attribute("Context") == Scope)
            .ToDictionary(row => ((string)row.Attribute("ID")).Substring(Scope.Length + 1), row => (string)row.Attribute("Value"));
        var oldCore = XRLCore.Core;
        var oldGenders = Gender.Genders;
        var oldPlayerPronouns = PronounSet.DefaultPlayer;
        GameObject Object()
        {
            var result = Blank<GameObject>();
            GC.SuppressFinalize(result);
            result.SetBlueprint(new GameObjectBlueprint { Name = "Narrative fixture" });
            result.PartsList = new PartRack(4);
            result.IntProperty = new Dictionary<string, int>();
            result.Property = new Dictionary<string, string>();
            result.Physics = new XRL.World.Parts.Physics { _ParentObject = result };
            return result;
        }
        var player = Object();
        var witness = Object();
        var target = Object();
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.Player = new GamePlayer { _Body = player };
        XRLCore.Core = core;
        Gender.Genders = new StringMap<Gender> { ["neuter"] = new Gender("neuter", _Reflexive: "itself") };
        PronounSet.DefaultPlayer = new PronounSet(_Reflexive: "yourself");
        narrativeNames = new Dictionary<GameObject, string> { [witness] = "The {{G|旅人}}", [target] = "a {{r|裂角}}" };
        narrativeOutput = new List<(GameObject, string, char, bool, bool, GameObject, GameObject, string)>();
        try
        {
            string EncodeSite(string site, object payload) => site switch
            {
                null => null,
                "LOC-003055" => (string)encodeCount.Invoke(null, new[] { site, payload }),
                "LOC-003452" or "LOC-005477" => (string)encodeName.Invoke(null, new[] { site, payload }),
                _ => (string)encode.Invoke(null, new object[] { site }),
            };
            object[] Args(GameObject actor, string verb = "act", string prep = null, string extra = null,
                string site = null, bool visible = false, GameObject objectOverride = null, bool popup = false,
                bool direction = false, string expectation = null, GameObject visibility = null, object payload = null)
                => new object[] { actor, verb, prep, objectOverride ?? target, extra, null, null, "&m", actor, target,
                    false, false, false, false, false, null, null, actor, false, direction, visible, false, popup,
                    visibility, expectation ?? EncodeSite(site, payload) };
            (GameObject Source, string Text, char Color, bool Dialog, bool Popup, GameObject Good, GameObject Bad, string Expectation)
                Render(object[] args)
            {
                narrativeOutput.Clear();
                consumer.Invoke(null, args);
                Check(narrativeOutput.Count == 1, "The original narration did not emit exactly one message.");
                return narrativeOutput[0];
            }

            foreach (var row in rules)
            {
                var code = byCaller[row.Caller];
                var encoder = row.Loc == "LOC-003055" ? encodeCount
                    : row.Loc == "LOC-003452" || row.Loc == "LOC-005477" ? encodeName : encode;
                int distance = encoder == encode ? 1 : 2;
                Check(Enumerable.Range(0, code.Count - distance - 1).Count(i => code[i].LoadsConstant(row.Loc)
                    && code[i + distance].Calls(encoder) && code[i + distance + 1].operand is MethodInfo method
                    && destinations.Contains(method.MetadataToken)
                    && method.MetadataToken == row.Destination) == 1, "Wrong original DidXToY call: " + row.Loc);
                string verb = row.Loc switch
                {
                    "LOC-002996" => "lay",
                    "LOC-003120" => "vibrate",
                    "LOC-003452" => "tumble",
                    "LOC-003467" => "repair",
                    _ => "act",
                };
                string prep = row.Loc == "LOC-005922" ? "27 damage from" : row.Loc == "LOC-005562" ? "to the south, moving" : null;
                var subject = row.Loc == "LOC-003120" ? player : witness;
                var targetOverride = row.Loc == "LOC-003120" ? player : null;
                object payload = row.Loc switch
                {
                    "LOC-003055" => 3,
                    "LOC-005477" => "its {{G|盾牌}}",
                    "LOC-003452" => "{{Y|玻璃}}、{{G|碎片}}",
                    _ => null,
                };
                string extra = row.Loc == "LOC-005320" ? "on the head" : "{{Y|藻类炖菜}}";
                var original = Render(Args(subject, verb, prep, extra, visible: true, objectOverride: targetOverride, popup: true));
                var output = Render(Args(subject, verb, prep, extra, row.Loc, visible: true,
                    objectOverride: targetOverride, popup: true, payload: payload));
                string key = row.Loc == "LOC-005320" ? row.Loc + ":single" : row.Loc;
                string expected = rows[key].Replace("=actor=", subject == player ? "你" : "{{G|旅人}}")
                    .Replace("=target=", subject == targetOverride ? "自己" : "{{r|裂角}}")
                    .Replace("=direction=", row.Loc == "LOC-005562" ? "向南" : "")
                    .Replace("=amount=", "27").Replace("=recipe=", "{{Y|藻类炖菜}}")
                    .Replace("=count=", "3").Replace("=shieldName=", "自己的{{G|盾牌}}")
                    .Replace("=products=", "{{Y|玻璃}}、{{G|碎片}}").Replace("=head=", "头部");
                Check(output.Text == (chinese ? expected : original.Text) && output.Source == original.Source
                    && output.Color == 'm' && output.Popup && !output.Dialog && output.Good == subject
                    && output.Bad == target && output.Expectation == null,
                    "Wrong DidXToY text or output options " + row.Loc + ": " + output.Text);
                Record(row.Loc, row.Name, "verified", output.Text);
            }

            string expectedThorns = chinese ? "你用神经棘刺刺了{{r|裂角}}一下。" : "You prick a {{r|裂角}} with your neuronal thorns.";
            var playerThorns = Render(Args(player, "prick", extra: "with your neuronal thorns", site: "LOC-002875"));
            Check(playerThorns.Text == expectedThorns, "Wrong player thorn message: " + playerThorns.Text);
            var npcThorns = Render(Args(witness, "prick", extra: "with its neuronal thorns", site: "LOC-002875", objectOverride: player, visible: true));
            if (chinese)
                Check(npcThorns.Text == "{{G|旅人}}用神经棘刺刺了你一下。", "Wrong second-person thorn message: " + npcThorns.Text);
            var clone = Render(Args(player, "refract", extra: "into one additional clone", site: "LOC-003055", payload: 1));
            Check(clone.Text == (chinese ? "你折射出了{{r|裂角}}的1个额外克隆体。" : "You refract a {{r|裂角}} into one additional clone."),
                "Wrong singular clone count: " + clone.Text);
            var shield = Render(Args(player, "try", "to shield slam", ", but your {{G|盾牌}} passes through them",
                site: "LOC-005477", payload: "your {{G|盾牌}}"));
            if (chinese)
                Check(shield.Text == "你试图盾击{{r|裂角}}，但你的{{G|盾牌}}直接穿了过去！", "Wrong shield reference: " + shield.Text);
            var body = new Body { _Body = new BodyPart { Type = "Body", Parts = new List<BodyPart> {
                new BodyPart { Type = "Head", VariantType = "Head", Name = "head" },
                new BodyPart { Type = "Head", VariantType = "Cap", Name = "cap" },
            } } };
            target.Body = body;
            var multi = Render(Args(player, "attempt", "to conk", "on one of its heads or caps", "LOC-005320"));
            if (chinese)
                Check(multi.Text == "你试图敲击{{r|裂角}}的一处头部（头部或菌盖）。", "Wrong multi-head reference: " + multi.Text);
            var lateral = Render(Args(player, "attempt", "to conk", "on the left head", "LOC-005320"));
            if (chinese)
                Check(lateral.Text == "你试图敲击{{r|裂角}}的左侧头部。", "Wrong named head side: " + lateral.Text);
            var renamed = Render(Args(player, "attempt", "to conk", "on the Crown of Ash", "LOC-005320"));
            Check(renamed.Text == "You attempt to conk a {{r|裂角}} on the Crown of Ash.", "An unknown form lost its original anatomy name.");

            var other = Object();
            narrativeNames[other] = "an {{Y|玻璃}}";
            var productsPatch = AccessTools.TypeByName(Namespace + "NarrativeProductListPatch");
            var makeProducts = AccessTools.Method(productsPatch, "MakeProducts");
            var names = new[] { target, other };
            object[] listArgs = { names, false, true, false, true, false, null, false, null };
            string originalList = Grammar.MakeAndList(names, false, true, false, true, false, null, false);
            string outputList = (string)makeProducts.Invoke(null, listArgs);
            Check(originalList == outputList && (string)listArgs[8] == (chinese ? "{{r|裂角}}、{{Y|玻璃}}" : null),
                "Manufacturing changed its original names or the local list.");
            var strip = Render(Args(player, "strip", site: "LOC-003452", payload: listArgs[8]));
            if (chinese)
                Check(strip.Text == "你从{{r|裂角}}中加工出了{{r|裂角}}、{{Y|玻璃}}。", "Wrong manufacturing verb variant: " + strip.Text);
            narrativeDirection = "to the northeast";
            var place = Render(Args(witness, "place", site: "LOC-001595", visible: true, direction: true));
            if (chinese)
                Check(place.Text == "{{G|旅人}}在东北边布下了{{r|裂角}}。", "Wrong placement direction: " + place.Text);
            var hidden = Args(witness, "prick", site: "LOC-002875");
            narrativeOutput.Clear();
            consumer.Invoke(null, hidden);
            Check(narrativeOutput.Count == 0, "An invisible actor emitted a localized message.");
            var custom = Render(Args(witness, "prick", visible: true, expectation: "provided by another mod"));
            Check(custom.Expectation == "provided by another mod", "A foreign expectation was changed.");
            var unsupported = Render(Args(witness, "custom spawn", site: "LOC-002996", visible: true));
            Check(unsupported.Text == Render(Args(witness, "custom spawn", visible: true)).Text, "A custom spawn verb lost its fallback.");
            var unknown = Render(Args(player, "test", site: "LOC-unknown"));
            Check(unknown.Text == "You test a {{r|裂角}}.", "Missing key did not return the original builder.");
        }
        finally
        {
            XRLCore.Core = oldCore;
            Gender.Genders = oldGenders;
            PronounSet.DefaultPlayer = oldPlayerPronouns;
            narrativeOutput = null;
            narrativeNames = null;
            narrativeDirection = null;
        }
        File.WriteAllLines(Path.Combine(auditDirectory, "harmony-didxtoy-" + (chinese ? "zh" : "en") + ".csv"), audit);
        Console.WriteLine($"DidXToY: {rules.Length} original call sites and rendered outputs; visibility, color and fallback passed.");
    }
}
