using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml;
using System.Xml.Linq;
using HarmonyLib;
using ClassicInterfaceText = HallelujahJeff.QudZhWorkshopProbe.ClassicInterfaceText;
using NarrativeRoutePatch = HallelujahJeff.QudZhWorkshopProbe.NarrativeRoutePatch;
using XRL;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Core;
using XRL.Language;
using Stat = XRL.Rules.Stat;
using XRL.UI;
using XRL.World;
using XRL.World.Anatomy;
using XRL.World.Capabilities;
using XRL.World.Effects;
using XRL.World.Loaders;
using XRL.World.Parts;
using XRL.World.Parts.Skill;
using XRL.World.Text;
using XRL.World.Units;
using Cudgel_Conk = XRL.World.Parts.Skill.Cudgel_Conk;
using Persuasion_MenacingStare = XRL.World.Parts.Skill.Persuasion_MenacingStare;

internal static partial class QuestPreviewProbe
{
    private static Dictionary<GameObject, string> narrativeNames;
    private static string narrativeDirection;
    private static List<(GameObject Source, string Text, char Color, bool Dialog, bool Popup,
        GameObject Good, GameObject Bad, string Expectation)> narrativeOutput;
    private static List<(GameObject Object, string Message, string Verb)> narrativeDeaths;
    private static GameObject visibleNarrationFixture;
    private static List<GameObject> stareAttacks;
    private static Queue<GameObject> conversionProducts;
    private static List<GameObject> conversionDelivered;

    private static bool SkipBaetylDemand() => false;

    private static bool SetBaetylReward(RandomAltarBaetyl __instance)
    {
        __instance.RewardAttributePointsAmount = 1;
        __instance.RewardLicensePointsAmount = 3;
        return false;
    }

    private static bool CountStareAttack(GameObject Defender, string Command, int Type, ref bool __result)
    {
        Check(Command == Persuasion_MenacingStare.COMMAND_ATTACK && Type == 8388612,
            "Menacing Stare changed its attack command or type.");
        Check(narrativeOutput.Count == 1, "Menacing Stare delivered an attack before its narration.");
        stareAttacks.Add(Defender);
        __result = stareAttacks.Count == 1;
        return false;
    }

    private static void VerifyRewardAndStareRoutes(bool chinese, GameObject player, GameObject target, GameObject other,
        Action<string, string, string, string> record)
    {
        var harmony = new Harmony("hallelujahjeff.qud.zh.reward-stare.fixture");
        void Prefix(Type type, string method, string adapter) => harmony.Patch(AccessTools.DeclaredMethod(type, method),
            prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), adapter)) { priority = Priority.First });
        player.Statistics = new Dictionary<string, Statistic>();
        foreach (var (name, value) in new[] { ("AP", 0), ("Ego", 16) })
            player.Statistics[name] = new Statistic(new StatisticBlueprint { Name = name, Minimum = 0, Maximum = 100 })
                { Owner = player, _Value = value };
        var oldTargetBrain = target.Brain;
        var oldOtherBrain = other.Brain;
        try
        {
            Prefix(typeof(RandomAltarBaetyl), nameof(RandomAltarBaetyl.GenerateDemand), nameof(SkipBaetylDemand));
            Prefix(typeof(RandomAltarBaetyl), nameof(RandomAltarBaetyl.GenerateReward), nameof(SetBaetylReward));
            narrativeOutput.Clear();
            GameObjectBaetylUnit.GiveRewards(player, 1, 1);
            string reward = narrativeOutput.Single().Text;
            Check(reward == (chinese ? "你获得了1 个属性点、3 个义体许可点。" : "You gain 1 attribute point and 3 cybernetics license points.")
                && player.GetStat("AP").BaseValue == 1 && player.GetIntProperty("CyberneticsLicenses") == 3,
                "Baetyl reward changed the original grant, punctuation, or reward order: " + reward);
            record("LOC-001125", "GameObjectBaetylUnit.GiveRewards", "original reward grant", reward);

            Prefix(typeof(XRLCore), nameof(XRLCore.RenderMapToBuffer), nameof(SkipConsumedUi));
            Prefix(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.PerformMentalAttack), nameof(CountStareAttack));
            target.Brain = new Brain { ParentObject = target };
            other.Brain = new Brain { ParentObject = other };
            string targetName = narrativeNames[target];
            string otherName = narrativeNames[other];
            var cell = new Cell();
            cell.Objects.Add(target);
            foreach (bool multi in new[] { false, true })
            {
                if (multi)
                {
                    cell.Objects.Add(other);
                    if (chinese)
                    {
                        narrativeNames[target] = "{{r|裂角首领〔本轮〕}}";
                        narrativeNames[other] = "{{Y|玻璃人〔第3轮〕}}";
                    }
                }
                narrativeOutput.Clear();
                stareAttacks = new List<GameObject>();
                int affected = Persuasion_MenacingStare.ApplyStare(player, cell, "1d8", 0);
                var output = narrativeOutput.Single();
                string expected = chinese
                    ? (multi ? "你恶狠狠地盯着{{r|裂角首领}}、{{Y|玻璃人}}。" : "你恶狠狠地盯着{{r|裂角}}。")
                    : "You stare at " + Grammar.MakeAndList(cell.Objects, DefiniteArticles: true, Serial: true, Reflexive: true) + " menacingly.";
                Check(output.Text == expected && affected == 1 && stareAttacks.SequenceEqual(cell.Objects),
                    "Menacing Stare changed the display, target order, or result count: " + output.Text + " / " + expected);
                record(multi ? "LOC-005418" : "LOC-005420", "Persuasion_MenacingStare.ApplyStare", "original target selection", output.Text);
            }
            narrativeNames[target] = targetName;
            narrativeNames[other] = otherName;
            narrativeOutput.Clear();
            stareAttacks.Clear();
            Check(Persuasion_MenacingStare.ApplyStare(player, new Cell(), "1d8", 0) == 0
                && narrativeOutput.Count == 0 && stareAttacks.Count == 0, "Menacing Stare emitted text or attacked an empty cell.");
        }
        finally
        {
            stareAttacks = null;
            target.Brain = oldTargetBrain;
            other.Brain = oldOtherBrain;
            harmony.UnpatchAll(harmony.Id);
        }
        Console.WriteLine("Legacy subject routes: original Baetyl reward grant and Menacing Stare with zero, one, and two targets.");
    }

    private sealed class ConkFixture
    {
        internal Cell Cell;
        internal GameObject Target, Weapon;
        internal bool Equipped = true, CancelDirection;
        internal DialogResult Answer;
        internal string Direction, Popup, Failure;
        internal readonly List<string> Operations = new();
    }

    private static ConkFixture conk;

    private static bool ConkEquipped(ref bool __result) { __result = conk.Equipped; return false; }
    private static bool ConkWeapon(ref GameObject __result) { __result = conk.Weapon; return false; }
    private static bool ConkPick(string Label, ref Cell __result)
    {
        conk.Direction = Label;
        __result = conk.CancelDirection ? null : conk.Cell;
        return false;
    }
    private static bool ConkTarget(ref GameObject __result) { __result = conk.Target; return false; }
    private static bool ConkFail(string msg, ref bool __result) { conk.Failure = msg; __result = false; return false; }
    private static bool ConkHeadFailure(string Message) { conk.Popup = Message; return false; }
    private static bool ConkQuestion(string Message, string Sound, bool AllowEscape, ref DialogResult __result)
    {
        Check(Sound == "Sounds/UI/ui_notification" && AllowEscape, "Conk changed its original confirmation options.");
        conk.Popup = Message;
        __result = conk.Answer;
        return false;
    }
    private static bool ConkAttack(GameObject Defender, GameObject Weapon, string Properties, bool Primary, ref MeleeAttackResult __result)
    {
        Check(Defender == conk.Target && Weapon == conk.Weapon && Properties == "Conking" && Primary,
            "Conk changed its original attack parameters.");
        conk.Operations.Add("attack:" + narrativeOutput.Count);
        __result = default;
        return false;
    }
    private static bool ConkEnergy(int Amount, string Type, ref bool __result)
    {
        Check(Amount == 1000 && Type == "Skill Cudgel Conk", "Conk changed the original energy request.");
        conk.Operations.Add("energy");
        __result = true;
        return false;
    }
    private static bool ConkCooldown(int Turns, ref bool __result)
    {
        Check(Turns == Cudgel_Conk.COOLDOWN, "Conk changed the original cooldown request.");
        conk.Operations.Add("cooldown");
        __result = true;
        return false;
    }

    private static void VerifyConk(bool chinese, GameObject player, GameObject witness, GameObject target, GameObject weapon)
    {
        var patch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.ConkNoticePatch");
        if (patch == null)
            return;
        var production = PatchProcessor.GetCurrentInstructions(AccessTools.Method(typeof(Cudgel_Conk), nameof(Cudgel_Conk.PerformConk)));
        foreach (var (hook, count) in new[] { ("Failure", 2), ("DirectionTitle", 1), ("Headless", 1), ("Confirm", 1) })
            Check(production.Count(op => op.Calls(AccessTools.Method(patch, hook))) == count, "Original Conk display hook did not bind: " + hook);

        var fixture = new Harmony("hallelujahjeff.qud.zh.conk.fixture");
        void Hook(Type type, string name, string prefix, Type[] signature = null)
            => fixture.Patch(AccessTools.Method(type, name, signature), prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), prefix)));
        var model = AccessTools.Field(typeof(Anatomies), "_BodyPartTypeTable");
        var oldModels = model.GetValue(null);
        var saved = (player.Body, witness.Body, target.Body, visibleNarrationFixture, PronounSet.DefaultPlayer);
        var cell = new Zone(6, 6) { ZoneID = "JoppaWorld.1.1.1.1.10" }.GetCell(2, 2);
        Body Heads(params string[] kinds)
        {
            var body = new Body();
            body._Body = new BodyPart { Type = "Body", ParentBody = body, Parts = kinds.Select(kind =>
                new BodyPart { Type = "Head", VariantType = kind, Name = kind.ToLowerInvariant(), ParentBody = body }).ToList() };
            return body;
        }
        bool Run(GameObject actor, GameObject foe, bool equip = true, bool cancelPick = false, DialogResult answer = DialogResult.Yes)
        {
            narrativeOutput.Clear();
            conk = new ConkFixture { Target = foe, Equipped = equip, CancelDirection = cancelPick, Answer = answer, Weapon = weapon, Cell = cell };
            return new Cudgel_Conk { ParentObject = actor }.PerformConk();
        }
        void NoAttack() => Check(conk.Operations.Count == 0 && narrativeOutput.Count == 0, "A rejected Conk emitted an attack or log.");
        void Attack(int logs)
        {
            Check(narrativeOutput.Count == logs && conk.Operations.SequenceEqual(new[] { "attack:" + logs, "energy", "cooldown" }),
                "Conk changed its original log, attack, energy or cooldown order.");
        }
        string Mark(string zh, string en) => chinese ? zh + StatusMark : en;
        try
        {
            model.SetValue(null, new Dictionary<string, BodyPartType> { ["Head"] = new BodyPartType("Head"), ["Cap"] = new BodyPartType("Cap") });
            PronounSet.DefaultPlayer = new PronounSet(_Subjective: "you", _Objective: "you", _PossessiveAdjective: "your", _Reflexive: "yourself");
            Hook(typeof(Cudgel_Conk), nameof(Cudgel_Conk.IsPrimaryCudgelEquipped), nameof(ConkEquipped));
            Hook(typeof(Cudgel_Conk), nameof(Cudgel_Conk.GetPrimaryCudgel), nameof(ConkWeapon));
            Hook(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.PickDirection), nameof(ConkPick), new[] { typeof(string), typeof(GameObject) });
            Hook(typeof(Cell), nameof(Cell.GetCombatTarget), nameof(ConkTarget));
            Hook(typeof(GameObject), nameof(GameObject.Fail), nameof(ConkFail));
            Hook(typeof(Popup), nameof(Popup.ShowFail), nameof(ConkHeadFailure));
            Hook(typeof(Popup), nameof(Popup.ShowYesNo), nameof(ConkQuestion));
            Hook(typeof(Combat), nameof(Combat.MeleeAttackWithWeapon), nameof(ConkAttack));
            Hook(typeof(GameObject), nameof(GameObject.UseEnergy), nameof(ConkEnergy), new[] { typeof(int), typeof(string), typeof(string), typeof(int?), typeof(bool) });
            Hook(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.CooldownMyActivatedAbility), nameof(ConkCooldown));

            Check(!Run(player, target, equip: false) && conk.Failure == Mark("你的主手必须装备钝器才能敲头。",
                "You must have a cudgel equipped in your primary hand to conk.") && conk.Direction == null, "Missing main-hand weapon: " + conk.Failure);
            NoAttack();
            Check(!Run(player, target, cancelPick: true) && conk.Direction == Mark("敲头", "Conk") && conk.Failure == null,
                "Cancelling Conk's direction changed the selection or failure behavior: " + conk.Direction);
            NoAttack();
            Check(!Run(player, null) && conk.Failure == Mark("那个方向没有可以敲头的目标。", "There's nothing there you can conk."),
                "Empty direction: " + conk.Failure);
            NoAttack();
            target.Body = null;
            Check(!Run(player, target) && (chinese ? conk.Popup == "{{r|裂角}}没有可以敲击的头部。" + StatusMark
                : conk.Popup.EndsWith(" have anything like a head to conk.", StringComparison.Ordinal)), "Headless target: " + conk.Popup);
            NoAttack();
            player.Body = Heads("Head");
            if (chinese)
            {
                string Part(string key, Body body) => key.StartReplace().SetArgument("headParts", body.GetPart("Head")).ToString();
                Check(Part("=headParts.reviewZhSinglePart=", player.Body) == "头部"
                    && Part("=headParts.reviewZhPartTypeList=", Heads("Head", "Head")) == "一颗头"
                    && Part("=headParts.reviewZhPartTypeList=", Heads("Cap", "Head", "Head")) == "一处头部（菌盖或头部）",
                    "Archived head-part templates did not reuse the stock Conk localization and ordering.");
            }
            Check(!Run(player, player, answer: DialogResult.No) && conk.Popup == Mark("确定要敲自己的头部吗？",
                "Are you sure you want to conk yourself on the head?"), "Single-head self confirmation: " + conk.Popup);
            NoAttack();
            player.Body = Heads("Head", "Cap", "Head");
            Check(Run(player, player) && conk.Popup == Mark("确定要敲自己的一处头部（头部或菌盖）吗？",
                "Are you sure you want to conk yourself on one of your heads or caps?"), "Multiple-head self confirmation: " + conk.Popup);
            Attack(1);
            Check(chinese ? narrativeOutput[0].Text == "你试图敲击自己的一处头部（头部或菌盖）。" + StatusMark
                : narrativeOutput[0].Text.Contains("on one of your heads or caps."), "Multiple-head self log: " + narrativeOutput[0].Text);
            witness.Body = Heads("Head");
            target.Body = Heads("Head");
            visibleNarrationFixture = witness;
            Check(Run(witness, target) && conk.Popup == null, "Conk asked for a non-self confirmation.");
            Attack(1);
            Check(narrativeOutput[0].Source == witness && (chinese
                ? narrativeOutput[0].Text.Contains("试图敲击{{r|裂角}}的头部。" + StatusMark)
                : narrativeOutput[0].Text.EndsWith("on the head.", StringComparison.Ordinal)), "Visible NPC log: " + narrativeOutput[0].Text);
            player.Body = Heads("Head");
            Check(Run(witness, player) && conk.Popup == null, "Conk asked for confirmation when another actor targeted the player.");
            Attack(1);
            Check(chinese ? narrativeOutput[0].Text.EndsWith("试图敲击你的头部。" + StatusMark, StringComparison.Ordinal)
                : narrativeOutput[0].Text.Contains("you on the head."), "NPC targeting the player leaked the wrong pronoun: " + narrativeOutput[0].Text);
            Check(Run(witness, witness) && conk.Popup == null, "Conk asked for NPC self confirmation.");
            Attack(1);
            Check(chinese ? narrativeOutput[0].Text.EndsWith("试图敲击自己的头部。" + StatusMark, StringComparison.Ordinal)
                : narrativeOutput[0].Text.Contains("itself on the head."), "NPC self log lost the reflexive target: " + narrativeOutput[0].Text);
            visibleNarrationFixture = null;
            Check(Run(witness, target) && conk.Popup == null, "An unseen Conk actor changed eligibility.");
            Attack(0);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            (player.Body, witness.Body, target.Body, visibleNarrationFixture, PronounSet.DefaultPlayer) = saved;
            model.SetValue(null, oldModels);
            narrativeOutput.Clear();
            conk = null;
        }
        Console.WriteLine("Conk: original direction, two failures, headless target, single and multiple heads, confirmation, visibility and combat order.");
    }

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.IsVisible), new Type[0])]
    private static class NarrativeVisibilityProbe
    {
        private static bool Prefix(GameObject __instance, ref bool __result)
        {
            if (__instance != visibleNarrationFixture)
                return true;
            __result = true;
            return false;
        }
    }

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.Die))]
    private static class NarrativeDeathProbe
    {
        private static bool Prefix(GameObject __instance, string Message, string DeathVerb)
        {
            if (narrativeDeaths == null)
                return true;
            narrativeDeaths.Add((__instance, Message, DeathVerb));
            return false;
        }
    }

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
            if (narrativeOutput != null && Context is "XDidYToZ" or "Conk")
                throw new InvalidOperationException("The original narration logged an exception.", x);
        }
    }

    private static void VerifyNarratives(bool chinese, string catalog, string gameData, string auditDirectory)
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
        var encodeRank = AccessTools.Method(router, "EncodeRank");
        var consumer = AccessTools.Method(typeof(Messaging), "XDidYToZ");
        var rules = ((int Caller, int Destination, int Offset, string Name, string Loc)[])AccessTools.Field(rulesType, "Rules").GetValue(null);
        var destinations = rules.Select(row => row.Destination).ToHashSet();
        var actorDestinations = destinations.Where(token => typeof(GameObject).Module.ResolveMethod(token).Name is "DidX" or "XDidY").ToHashSet();
        var dualDestinations = destinations.Where(token => typeof(GameObject).Module.ResolveMethod(token).Name
            is "DidXToYWithZ" or "WDidXToYWithZ").ToHashSet();
        var actorRules = rules.Where(row => actorDestinations.Contains(row.Destination)).ToArray();
        var dualRules = rules.Where(row => dualDestinations.Contains(row.Destination)).ToArray();
        var byCaller = rules.Select(row => row.Caller).Distinct().ToDictionary(token => token,
            token => PatchProcessor.GetCurrentInstructions(typeof(GameObject).Module.ResolveMethod(token)));
        var consumerCode = PatchProcessor.GetCurrentInstructions(consumer);
        Check(consumerCode.Count(instruction => instruction.Calls(AccessTools.Method(display, "Display"))) == 2
            && consumerCode.Count(instruction => instruction.Calls(AccessTools.Method(display, "Capture"))) == 5,
            "DidXToY did not capture both original display branches.");
        var audit = new List<string> { "LOC,Caller,Status,Display" };
        void Record(string loc, string caller, string status, string value)
            => audit.Add(string.Join(",", new[] { loc, caller, status, value }.Select(s => "\"" + s.Replace("\"", "\"\"") + "\"")));
        void VerifyRoute((int Caller, int Destination, int Offset, string Name, string Loc) row, MethodInfo encoder)
        {
            var code = byCaller[row.Caller];
            int distance = encoder.GetParameters().Length;
            Check(Enumerable.Range(0, code.Count - distance - 1).Count(i => code[i].LoadsConstant(row.Loc)
                && code[i + distance].Calls(encoder) && code[i + distance + 1].operand is MethodInfo method
                && method.MetadataToken == row.Destination) == 1, "Wrong original narrative call: " + row.Loc);
        }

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
            string EncodeSite(string site, object payload)
            {
                if (site == null)
                    return null;
                if (site == "LOC-003093")
                {
                    var rank = ((Faction Faction, string Rank))payload;
                    return (string)encodeRank.Invoke(null, new object[] { site, rank.Faction, rank.Rank });
                }
                if (site == "LOC-003055")
                    return (string)encodeCount.Invoke(null, new[] { site, payload });
                if (site is "LOC-003452" or "LOC-004125" or "LOC-004355" or "LOC-004360" or "LOC-004477" or "LOC-005418" or "LOC-005477")
                    return (string)encodeName.Invoke(null, new[] { site, payload });
                return (string)encode.Invoke(null, new object[] { site });
            }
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

            foreach (var row in rules.Where(row => !actorDestinations.Contains(row.Destination) && !dualDestinations.Contains(row.Destination)))
            {
                var encoder = row.Loc == "LOC-003055" ? encodeCount
                    : row.Loc == "LOC-003452" || row.Loc == "LOC-005477" ? encodeName : encode;
                VerifyRoute(row, encoder);
                string verb = row.Loc switch
                {
                    "LOC-002996" => "lay",
                    "LOC-003120" => "vibrate",
                    "LOC-003452" => "tumble",
                    "LOC-003467" => "repair",
                    "LOC-004280" => "reflect",
                    "LOC-004560" or "LOC-004568" or "LOC-004576" or "LOC-004584" => "press",
                    "LOC-004921" => "arm",
                    "LOC-004926" or "LOC-005594" => "set",
                    "LOC-004932" => "disarm",
                    "LOC-005556" => "dive",
                    "LOC-005583" => "deploy",
                    "LOC-005900" => "refract",
                    "LOC-005905" => "focus",
                    "LOC-005922" => "take",
                    "LOC-006073" => "drink",
                    _ => "act",
                };
                string prep = row.Loc switch
                {
                    "LOC-005922" => "27 damage from", "LOC-005562" => "to the south, moving",
                    "LOC-006073" => "the juice from",
                    "LOC-004560" or "LOC-004568" or "LOC-004576" or "LOC-004584" => "the power button on", _ => null,
                };
                var subject = row.Loc == "LOC-003120" ? player : witness;
                var targetOverride = row.Loc == "LOC-003120" ? player : null;
                object payload = row.Loc switch
                {
                    "LOC-003055" => 3,
                    "LOC-005477" => "its {{G|盾牌}}",
                    "LOC-003452" => "{{Y|玻璃}}、{{G|碎片}}",
                    _ => null,
                };
                string extra = row.Loc switch
                {
                    "LOC-001172" => ", but your left hand pass through them",
                    "LOC-002884" => "with {{B|克隆液}}",
                    "LOC-003304" => "left hand",
                    "LOC-003452" => "into",
                    "LOC-004560" or "LOC-004568" or "LOC-004576" or "LOC-004584" => null,
                    "LOC-004471" => "{{Y|藻类炖菜}}〔本轮〕", "LOC-005320" => "on the head",
                    "LOC-006073" => "but don't seem to retain any of it", _ => "{{Y|藻类炖菜}}",
                };
                var original = Render(Args(subject, verb, prep, extra, visible: true, objectOverride: targetOverride, popup: true));
                var namesBeforeRepair = (narrativeNames[witness], narrativeNames[target]);
                if (chinese && row.Loc is ("LOC-003467" or "LOC-004471" or "LOC-005331" or "LOC-005343" or "LOC-005354"
                    or "LOC-005523" or "LOC-005534" or "LOC-005540" or "LOC-005546" or "LOC-005556"
                    or "LOC-005950" or "LOC-005956" or "LOC-005962" or "LOC-005968" or "LOC-006073"))
                    (narrativeNames[witness], narrativeNames[target]) = ("{{G|旅人}}", "{{r|裂角}}");
                var output = Render(Args(subject, verb, prep, extra, row.Loc, visible: true,
                    objectOverride: targetOverride, popup: true, payload: payload));
                (narrativeNames[witness], narrativeNames[target]) = namesBeforeRepair;
                string key = row.Loc + (row.Loc switch
                {
                    "LOC-005320" => ":single", "LOC-004280" => ":reflect", "LOC-005556" => ":Dive",
                    "LOC-005900" => ":refract", "LOC-004926" or "LOC-005594" => ":1", _ => "",
                });
                string detail = row.Loc switch
                {
                    "LOC-001172" or "LOC-003304" => "左手", "LOC-002884" => "{{B|克隆液}}", _ => "",
                };
                string expected = rows[key].Replace("=actor=", subject == player ? "你" : "{{G|旅人}}")
                    .Replace("=target=", row.Loc == "LOC-006073" ? subject == targetOverride ? "自己身上" : "{{r|裂角}}中"
                        : subject == targetOverride ? "自己" : "{{r|裂角}}")
                    .Replace("=direction=", row.Loc == "LOC-005562" ? "向南" : "")
                    .Replace("=amount=", "27").Replace("=recipe=", "{{Y|藻类炖菜}}")
                    .Replace("=count=", "3").Replace("=shieldName=", "自己的{{G|盾牌}}")
                    .Replace("=products=", "{{Y|玻璃}}、{{G|碎片}}").Replace("=head=", "头部").Replace("=detail=", detail);
                Check(output.Text == (chinese ? expected : original.Text) && output.Source == original.Source
                    && output.Color == 'm' && output.Popup && !output.Dialog && output.Good == subject
                    && output.Bad == target && output.Expectation == null,
                    "Wrong DidXToY text or output options " + row.Loc + ": " + output.Text);
                Record(row.Loc, row.Name, "verified", output.Text);
            }

            var (previousWitness, previousWater) = (narrativeNames[witness], narrativeNames[target]);
            const string unretainedCharge = "LOC-006073";
            const string chargeTail = "but don't seem to retain any of it";
            narrativeNames[witness] = "{{G|旅人}}";
            narrativeNames[target] = "{{r|充电瓶〔本轮〕}}";
            foreach (var (origin, source) in new[] { (witness, "自己身上"), (player, "你身上"), (target, "{{r|充电瓶}}中") })
            {
                var rawCharge = Render(Args(witness, "drink", "the juice from", chargeTail, visible: true, objectOverride: origin));
                var shownCharge = Render(Args(witness, "drink", "the juice from", chargeTail, unretainedCharge, visible: true, objectOverride: origin));
                string expectedCharge = rows[unretainedCharge].Replace("=actor=", "{{G|旅人}}").Replace("=target=", source);
                Check(shownCharge.Text == (chinese ? expectedCharge : rawCharge.Text),
                    "Electrical charge lost the original source category, color or fallback: " + shownCharge.Text);
            }
            (narrativeNames[witness], narrativeNames[target]) = (previousWitness, previousWater);
            Console.WriteLine("Archived unretained charge: self, player and actual item slots, color and English fallback.");

            narrativeNames[witness] = "{{G|旅人}}'s {{C|旅伴〔本轮〕}}";
            narrativeNames[target] = "the {{b|水池〔本轮〕}}";
            var carriedEmerge = Render(Args(witness, "emerge", "from", visible: true));
            var projectedEmerge = Render(Args(witness, "emerge", "from", site: "LOC-002417", visible: true));
            (narrativeNames[witness], narrativeNames[target]) = (previousWitness, previousWater);
            Check(carriedEmerge.Text.Contains("'s")
                && projectedEmerge.Text == (chinese ? "{{G|旅人}}的{{C|旅伴}}从{{b|水池}}中浮了出来。" + StatusMark : carriedEmerge.Text),
                "The archived submersion outlet lost its colored owner, named water or English fallback: " + projectedEmerge.Text);
            Console.WriteLine("Archived submersion emergence: original narration outlet, colored possessive actor, named water and English fallback.");

            narrativeNames[witness] = "{{G|旅人}}'s {{C|旅伴〔本轮〕}}";
            const string refill = "with {{B|克隆液〔本轮〕}}";
            var originalRefill = Render(Args(witness, "resupply", extra: refill, visible: true));
            var translatedRefill = Render(Args(witness, "resupply", extra: refill, site: "LOC-002884", visible: true));
            narrativeNames[witness] = previousWitness;
            string expectedRefill = rows["LOC-002884"].Replace("=actor=", "{{G|旅人}}的{{C|旅伴}}")
                .Replace("=target=", "{{r|裂角}}").Replace("=detail=", "{{B|克隆液}}");
            Check(translatedRefill.Text == (chinese ? expectedRefill : originalRefill.Text),
                "The archived cloneling refill lost its colored possessive or retained an embedded review mark: " + translatedRefill.Text);
            Console.WriteLine("Archived cloneling resupply: original narration outlet, colored holder and liquid, trimmed review marks and English.");

            narrativeNames[target] = "the {{G|主人}}'s {{r|吞没者〔本轮〕}}";
            var originalEngulf = Render(Args(witness, "are", "engulfed by", visible: true));
            var translatedEngulf = Render(Args(witness, "are", "engulfed by", site: "LOC-003049", visible: true));
            narrativeNames[target] = previousWater;
            string expectedEngulf = rows["LOC-003049"].Replace("=actor=", "{{G|旅人}}")
                .Replace("=target=", "{{G|主人}}的{{r|吞没者}}").Replace("=direction=", "");
            Check(translatedEngulf.Text == (chinese ? expectedEngulf : originalEngulf.Text),
                "The original engulfment outcome retained an English possessive or lost its target colors: " + translatedEngulf.Text);
            Console.WriteLine("Archived engulfment success: native two-object narration, colored owned engulfer and English fallback.");

            narrativeNames[witness] = "{{G|林客}}'s {{C|伙伴〔本轮〕}}";
            foreach (var (site, verb, preposition) in new[] { ("LOC-003152", "absorb", "a chord of"), ("LOC-003171", "pet", (string)null) })
            {
                var stockAction = Render(Args(witness, verb, preposition, visible: true));
                var localizedAction = Render(Args(witness, verb, preposition, site: site, visible: true));
                string expectedAction = rows[site].Replace("=actor=", "{{G|林客}}的{{C|伙伴}}")
                    .Replace("=target=", "{{r|裂角}}").Replace("=direction=", "");
                Check(localizedAction.Text == (chinese ? expectedAction : stockAction.Text),
                    "The original action omitted its colored holder or left an English possessive: " + site + " / " + localizedAction.Text);
            }
            narrativeNames[witness] = previousWitness;
            Console.WriteLine("Archived pet and Nephal chord actions: original narration outlets, colored holders and English fallback.");

            foreach (var (who, wearer, expected) in new[] {
                (witness, player, "{{G|旅人}}闪着微光，在你的手中成形。"),
                (player, witness, "你闪着微光，在{{G|旅人}}的手中成形。"),
            })
            {
                var src = Render(Args(who, "shimmer", "into existence in", "grasp", visible: true, objectOverride: wearer));
                var localized = Render(Args(who, "shimmer", "into existence in", "grasp", "LOC-003304", visible: true, objectOverride: wearer));
                Check(localized.Text == (chinese ? expected : src.Text) && localized.Source == src.Source,
                    "The thrown-weapon slot lost its owner, hand phrase or English fallback: " + localized.Text);
            }

            VerifySelfWarming(chinese, auditDirectory, Object(), Object(), Object());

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
                Check(shield.Text == "你试图盾击{{r|裂角}}，但你的{{G|盾牌}}直接穿了过去！" + StatusMark, "Wrong shield reference: " + shield.Text);
            var body = new Body { _Body = new BodyPart { Type = "Body", Parts = new List<BodyPart> {
                new BodyPart { Type = "Head", VariantType = "Head", Name = "head" },
                new BodyPart { Type = "Head", VariantType = "Cap", Name = "cap" },
            } } };
            target.Body = body;
            var multi = Render(Args(player, "attempt", "to conk", "on one of its heads or caps", "LOC-005320"));
            if (chinese)
                Check(multi.Text == "你试图敲击{{r|裂角}}的一处头部（头部或菌盖）。" + StatusMark, "Wrong multi-head reference: " + multi.Text);
            var lateral = Render(Args(player, "attempt", "to conk", "on the left head", "LOC-005320"));
            if (chinese)
                Check(lateral.Text == "你试图敲击{{r|裂角}}的左侧头部。" + StatusMark, "Wrong named head side: " + lateral.Text);
            var renamed = Render(Args(player, "attempt", "to conk", "on the Crown of Ash", "LOC-005320"));
            Check(renamed.Text == "You attempt to conk a {{r|裂角}} on the Crown of Ash.", "An unknown form lost its original anatomy name.");
            VerifyConk(chinese, player, witness, target, Object());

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
            var strip = Render(Args(player, "strip", extra: "into", site: "LOC-003452", payload: listArgs[8]));
            if (chinese)
                Check(strip.Text == "你把{{r|裂角}}拉成了{{r|裂角}}、{{Y|玻璃}}。" + StatusMark, "Wrong manufacturing verb variant: " + strip.Text);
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
            string jumpTargetName = narrativeNames[target];
            if (chinese)
                narrativeNames[target] = "{{r|裂角〔本轮〕}}";
            var away = Render(Args(player, "rocket jump", "at", site: "LOC-005556"));
            var archivedJump = Render(Args(player, "火箭跳", "at", site: "LOC-005556"));
            narrativeNames[target] = jumpTargetName;
            var set = Render(Args(player, "lay", site: "LOC-004926"));
            var reflect = Render(Args(player, "reflect", site: "LOC-005900"));
            if (chinese)
                Check(away.Text == "你借助火箭助推跃向{{r|裂角}}！" && archivedJump == away && set.Text == "你布设了{{r|裂角}}。" + StatusMark
                    && reflect.Text == "你反射了{{r|裂角}}！" + StatusMark, "A dynamic explicit target did not select its stock verb.");
            Console.WriteLine("Archived jump action: both rocket jump inputs and unmarked visible target.");

            var beforeChargeNames = (narrativeNames[witness], narrativeNames[target]);
            var beforeChargeHolder = witness.Physics.InInventory;
            try
            {
                (narrativeNames[witness], narrativeNames[target]) = ("{{G|大角〔本轮〕}}", "{{r|拦路者〔第2轮〕}}");
                witness.Physics.InInventory = player;
                foreach (string site in new[] { "LOC-005950", "LOC-005956", "LOC-005962", "LOC-005968" })
                {
                    var stock = Render(Args(witness, "be", "blocked by", visible: true));
                    var blocked = Render(Args(witness, "be", "blocked by", site: site, visible: true));
                    string expected = rows[site].Replace("=actor=", "你的{{G|大角}}").Replace("=target=", "{{r|拦路者}}");
                    Check(blocked.Text == (chinese ? expected : stock.Text) && blocked.Good == stock.Good && blocked.Bad == stock.Bad,
                        "The archived blocked charge changed its actual owner, target, or call options.");
                }
            }
            finally
            {
                (narrativeNames[witness], narrativeNames[target]) = beforeChargeNames;
                witness.Physics.InInventory = beforeChargeHolder;
            }
            Console.WriteLine("Archived blocked charge: four original routes, actual holder and blocker names, and English fallback.");

            string targetBlueprint = target.Blueprint;
            var targetRender = target.Render;
            string targetName = narrativeNames[target];
            foreach (var (site, verb, prep, blueprint, raw, name, direction, expected) in new[]
            {
                ("LOC-004280", "反射", (string)null, "ProjectileIrisdualBeam", "{{rainbow|flash of neon}}", "a {{rainbow|flash of neon}}", (string)null,
                    "{{G|旅人}}反射了{{rainbow|霓虹一闪}}！"),
                ("LOC-004280", "deflect", null, "CustomProjectile", "{{C|自定义弹体}}", "the {{C|自定义弹体}}", null,
                    "{{G|旅人}}偏转了{{C|自定义弹体}}！"),
                ("LOC-005900", "折射", null, "ProjectileStoneGaze", "{{K|baleful gaze}}", "the {{K|baleful gaze}}", null,
                    "{{G|旅人}}折射了{{K|凶煞凝视}}！"),
                ("LOC-005905", "focus", null, "ProjectileCrungleGaze", "{{B|crungling gaze}}", "its {{B|crungling gaze}}〔本轮〕", "往 西北",
                    "{{G|旅人}}在西北边蓄势，准备施放它的{{B|蠕梦凝视}}。"),
                ("LOC-005905", "focus", null, "ProjectileStoneGaze", "{{K|baleful gaze}}", "the {{K|baleful gaze}}", "朝东北边",
                    "{{G|旅人}}在东北边蓄势，准备施放{{K|凶煞凝视}}。"),
                ("LOC-005922", "take", "73 damage from", "ProjectileIrisdualBeam", "{{rainbow|flash of neon}}", "a {{rainbow|flash of neon}}", null,
                    "{{G|旅人}}受到{{rainbow|霓虹一闪}}造成的 73 点伤害。"),
            })
            {
                target.Blueprint = blueprint;
                target.Render = new Render { DisplayName = raw };
                narrativeNames[target] = name;
                narrativeDirection = direction;
                var stock = Render(Args(witness, verb, prep, visible: true, direction: direction != null));
                var actual = Render(Args(witness, verb, prep, site: site, visible: true, direction: direction != null));
                Check(actual.Text == (chinese ? expected + StatusMark : stock.Text) && actual.Source == stock.Source
                    && actual.Color == stock.Color && actual.Good == stock.Good && actual.Bad == stock.Bad,
                    "Wrong projectile narration or display arguments for " + site + ": " + actual.Text);
                Record(site, blueprint, "verified projectile variant", actual.Text);
            }
            target.Blueprint = targetBlueprint;
            target.Render = targetRender;
            narrativeNames[target] = targetName;
            var customReflection = Render(Args(witness, "ricochet", site: "LOC-004280", visible: true));
            Check(customReflection.Text == Render(Args(witness, "ricochet", visible: true)).Text,
                "A custom projectile verb lost its fallback.");

            var flight = typeof(HallelujahJeff.QudZhWorkshopProbe.ProjectileFlightText);
            var fire = AccessTools.DeclaredMethod(typeof(MissileWeapon), nameof(MissileWeapon.FireEvent));
            var fireCode = PatchProcessor.GetCurrentInstructions(fire);
            var projectile = Object();
            projectile.Blueprint = "Narrative missile fixture";
            projectile.Render = new Render { DisplayName = "{{C|弹丸}}" };
            narrativeNames[projectile] = "a {{C|弹丸}}〔本轮〕";
            var part = new Projectile { ParentObject = projectile, PassByVerb = "whiz" };
            projectile.AddPart(part, DoRegistration: false);
            const string flightRoute = "MissileFlight:";
            foreach (var (site, actor, victim, verb, prep, extra, expected) in new[] {
                ("LOC-004367", player, projectile, "attempt", "to flinch away, but", "is too wide", "你想闪开，可{{C|弹丸}}太宽了！"),
                ("LOC-004373", witness, projectile, "attempt", "to flinch out of the way of", ", but it's too wide",
                    "{{G|旅人}}想闪开，却躲不掉太宽的{{C|弹丸}}！"),
                ("LOC-004379", player, projectile, "flinch", "away as", "whizzes past from the north",
                    "你闪身躲开，{{C|弹丸}}从北边嗖地掠过！"),
                ("LOC-004385", projectile, player, "whiz", "past from above", (string)null,
                    "{{C|弹丸}}从上方贴着你嗖地掠过！"),
                ("LOC-004391", witness, projectile, "flinch", "out of the way of", "from the northeast",
                    "{{G|旅人}}闪开了从东北边飞来的{{C|弹丸}}！"),
                ("LOC-004397", projectile, witness, "whiz", "past", null, "{{C|弹丸}}贴着{{G|旅人}}嗖地掠过！"),
            })
            {
                Check(Enumerable.Range(0, fireCode.Count - 2).Count(i => fireCode[i].LoadsConstant(flightRoute + site)
                    && fireCode[i + 1].Calls(encode) && fireCode[i + 2].operand is MethodInfo method
                    && method.MetadataToken == 0x060049B3) == 1, "Missile flight did not retain the original consumer for " + site);
                var stock = Render(Args(actor, verb, prep, extra, visible: true, objectOverride: victim));
                var actual = Render(Args(actor, verb, prep, extra, site: flightRoute + site, visible: true, objectOverride: victim));
                Check(actual.Text == (chinese ? expected + StatusMark : stock.Text) && actual.Source == stock.Source
                    && actual.Color == stock.Color && actual.Good == stock.Good && actual.Bad == stock.Bad && actual.Popup == stock.Popup,
                    "Wrong projectile fly-by output for " + site + ": " + actual.Text);
                Record(site, "MissileWeapon.FireEvent", "verified trajectory", actual.Text);
            }
            narrativeOutput.Clear();
            consumer.Invoke(null, Args(projectile, "whiz", "past", site: flightRoute + "LOC-004397", objectOverride: witness));
            Check(narrativeOutput.Count == 0, "An invisible projectile bypassed the original message guard.");
            string passing = HallelujahJeff.QudZhWorkshopProbe.ProjectileFlightText.Passing("a projectile whizzes", " past ",
                "from nearby", ".", projectile, part);
            Check(passing == (chinese ? "{{C|弹丸}}从附近嗖地掠过。" + StatusMark : "a projectile whizzes past from nearby.")
                && fireCode.Count(op => op.Calls(AccessTools.Method(flight, "Passing"))) == 1,
                "An unopposed pass-by lost its stock call or rendered direction: " + passing);
            part.PassByVerb = "custom-passage";
            Check(HallelujahJeff.QudZhWorkshopProbe.ProjectileFlightText.Passing("a projectile skirrs", " past ",
                "from below", ".", projectile, part) == "a projectile skirrs past from below.", "An unknown projectile motion lost its fallback.");
            projectile.SetBlueprint(new GameObjectBlueprint { Name = "BaseRocketProjectile" });
            Check(HallelujahJeff.QudZhWorkshopProbe.ProjectileFlightText.MotionKey(projectile, "嗖") == "whoosh", "A rocket used the slug motion.");
            projectile.SetBlueprint(new GameObjectBlueprint { Name = "BaseLeadSlugProjectile" });
            Check(HallelujahJeff.QudZhWorkshopProbe.ProjectileFlightText.MotionKey(projectile, "嗖") == "whiz", "A slug used the rocket motion.");
            string ownShot = HallelujahJeff.QudZhWorkshopProbe.ProjectileFlightText.WildPlayer("Your shot goes wild!");
            string otherShot = HallelujahJeff.QudZhWorkshopProbe.ProjectileFlightText.WildObserver("The guard's shot", " goes wild!", witness);
            Check(fireCode.Count(op => op.Calls(AccessTools.Method(flight, "WildPlayer"))) == 1
                && fireCode.Count(op => op.Calls(AccessTools.Method(flight, "WildObserver"))) == 1
                && ownShot == (chinese ? "你打偏了！" + StatusMark : "Your shot goes wild!")
                && otherShot == (chinese ? "{{G|旅人}}这一击打偏了！" + StatusMark : "The guard's shot goes wild!"),
                "A wild shot changed its source or fallback: " + ownShot + " / " + otherShot);
            Console.WriteLine("Projectile flight: six stock narration branches, opening and unseen passes, directional clauses and wild-shot fallbacks passed.");

            foreach (var row in actorRules)
                VerifyRoute(row, row.Loc == "LOC-003093" ? encodeRank
                    : row.Loc == "LOC-004125" ? AccessTools.DeclaredMethod(router, "EncodePricked")
                    : row.Loc == "LOC-004477" ? AccessTools.DeclaredMethod(router, "EncodeTaunt")
                    : row.Loc == "LOC-005418" ? AccessTools.DeclaredMethod(router, "EncodeStare")
                    : row.Loc == "LOC-005313" ? AccessTools.DeclaredMethod(router, "EncodeBludgeon")
                    : row.Loc == "LOC-005974" ? AccessTools.DeclaredMethod(router, "EncodeChargeShove")
                    : row.Loc == "LOC-004355" || row.Loc == "LOC-004360" ? encodeName : encode);
            VerifyActorNarration(chinese, auditDirectory, rows, actorRules, player, witness, target, EncodeSite, router, productsPatch);
            var configuredBlueprints = LoadConfiguredNotices(chinese, gameData,
                Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Objects.xml"),
                new HashSet<string> { "Gorged Growth", "Mirrorshades" });
            VerifyPeripheralNarration(chinese, target, configuredBlueprints["Gorged Growth"], Record);
            var reflectFixture = new Harmony("qud.zh.mirrorshades.reflection");
            var priorRandom = (Stat.Rand, Stat.Rnd);
            var mirror = Object();
            mirror.SetBlueprint(new GameObjectBlueprint { Name = "Mirrorshades" });
            string mirrorName = chinese ? "{{mirrorshades|镜面墨镜}}" : "{{mirrorshades|mirrorshades}}";
            mirror.Render = new Render { DisplayName = mirrorName };
            narrativeNames[mirror] = "the " + mirrorName;
            try
            {
                reflectFixture.Patch(AccessTools.DeclaredMethod(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.PlayWorldSound)),
                    prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(SkipConsumedUi)));
                var reflection = InitializeConfiguredPart(configuredBlueprints["Mirrorshades"], new RefractLight { ParentObject = mirror });
                Check(reflection.Chance == 1 && reflection.RetroVariance == "1d121-61"
                    && reflection.Verb == (chinese ? "反射" : "reflect"), "The mirror blueprint changed its optical settings.");
                Event hit = null;
                int seed = 0;
                for (; seed < 1024; seed++)
                {
                    Stat.Rand = new Random(seed);
                    Stat.Rnd = new Random(seed);
                    var attempt = Event.New("RefractLight", "Angle", 20f);
                    if (!reflection.FireEvent(attempt))
                    {
                        hit = attempt;
                        break;
                    }
                    Check(attempt.GetGameObjectParameter("By") == null && attempt.GetStringParameter("Verb") == null,
                        "A failed stock reflection modified the projectile event.");
                }
                Check(hit != null && hit.GetGameObjectParameter("By") == mirror && hit.GetStringParameter("Verb") == reflection.Verb
                    && hit.GetIntParameter("Direction") is >= 140 and <= 260,
                    "The stock reflection did not keep its source, direction or configured verb.");
                string verb = hit.GetStringParameter("Verb");
                var normal = Render(Args(mirror, verb, visible: true));
                var localized = Render(Args(mirror, verb, site: "LOC-004280", visible: true));
                Check(localized.Text == (chinese ? mirrorName + "反射了{{r|裂角}}！" + StatusMark : normal.Text)
                    && (localized.Source, localized.Color, localized.Popup) == (normal.Source, normal.Color, normal.Popup),
                    "The loaded reflection verb did not reach the original missile display: " + localized.Text);
                Record("LOC-015530", "Mirrorshades.RefractLight", "verified configured", localized.Text);
                File.WriteAllText(Path.Combine(auditDirectory, "harmony-mirrorshades-" + (chinese ? "zh" : "en") + ".jsonl"),
                    Newtonsoft.Json.JsonConvert.SerializeObject(new { seed, angle = hit.GetIntParameter("Direction"), verb, display = localized.Text }) + "\n");
            }
            finally
            {
                reflectFixture.UnpatchAll(reflectFixture.Id);
                (Stat.Rand, Stat.Rnd) = priorRandom;
                narrativeNames.Remove(mirror);
            }
            Console.WriteLine("Configured growth and mirrorshades: baked blueprint fields, original expiration and seeded reflection.");
            foreach (var row in dualRules)
                VerifyRoute(row, encode);
            var releases = ((int Caller, int Destination, int Offset, string Name, string Loc)[])
                AccessTools.Field(rulesType, "ReleaseRules").GetValue(null);
            VerifyDualNarration(chinese, rows, dualRules, releases, player, witness, target, other, EncodeSite, Record);
            VerifyContainerStorage(chinese, player, target, other, Record);
            VerifyRepairBayNotice(chinese, Object, Record);
            VerifyItemConversions(chinese, gameData, Object, Record);
            VerifyRewardAndStareRoutes(chinese, player, target, other, Record);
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
        Console.WriteLine($"DidXToY: {rules.Length - actorRules.Length - dualRules.Length} original call sites and rendered outputs; visibility, color and fallback passed.");
    }

    private static void VerifySelfWarming(bool chinese, string directory, GameObject player, GameObject witness, GameObject hidden)
    {
        var oldVisibility = visibleNarrationFixture;
        var oldPlayer = The.Game.Player._Body;
        using var receipt = new StreamWriter(Path.Combine(directory, "harmony-self-warming-" + (chinese ? "zh" : "en") + ".jsonl"));
        try
        {
            The.Game.Player._Body = player;
            visibleNarrationFixture = witness;
            narrativeNames[witness] = chinese ? "The {{G|旅人}}" : "The {{G|traveler}}";
            foreach (var (route, actor, initial, cooldown, percent, expectedHeat, expectedCooldown, display) in new[]
            {
                ("player", player, -150, 0, true, -120, 1, chinese ? "你振动身体给自己取暖！" : "You vibrate to warm yourself!"),
                ("witness", witness, -150, 0, false, -90, 1, chinese ? "{{G|旅人}}振动身体给自己取暖！" : "The {{G|traveler}} vibrates to warm itself!"),
                ("hidden", hidden, -150, 1, true, -120, 1, (string)null),
                ("cooldown", player, -150, 2, true, -150, 1, (string)null),
                ("already-warm", player, -70, 0, true, -70, 0, (string)null),
                ("configured", player, -150, 0, true, -120, 1, "You hum to warm yourself!"),
            })
            {
                var part = new HeatSelfOnFreeze { ParentObject = actor, HeatCooldown = cooldown, AmountIsPercentage = percent };
                if (route == "configured")
                    part.HeatVerb = "hum";
                var physics = actor.Physics;
                actor.GenderName = "neuter";
                physics.IsReal = true;
                physics.SpecificHeat = 1;
                physics.BrittleTemperature = -100;
                physics.FreezeTemperature = -1000;
                physics.FlameTemperature = 200;
                physics.VaporTemperature = 400;
                physics.Temperature = initial;
                physics.WasFrozen = initial <= physics.BrittleTemperature;
                narrativeOutput.Clear();
                bool continued = part.FireEvent(Event.New("BeginTakeAction"));
                Check(continued && part.HeatVerb == (route == "configured" ? "hum" : "vibrate")
                    && part.HeatCooldown == expectedCooldown && physics.Temperature == expectedHeat,
                    $"The original self-warming event changed temperature or cooldown: {route} / {continued}, {part.HeatCooldown}, {physics.Temperature}");
                string message = null;
                if (display == null)
                    Check(narrativeOutput.Count == 0, "A silent self-warming route emitted a message: " + route);
                else
                {
                    var notice = narrativeOutput.Single();
                    message = notice.Text;
                    Check((notice.Source, notice.Good, notice.Bad, notice.Color, notice.Popup, notice.Dialog, notice.Expectation)
                        == (actor, actor, null, ' ', false, false, null) && message == display,
                        "The original self-warming use lost its subject, reflexive or log options: " + route + " / " + message);
                }
                receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    route, initial, cooldown, percent, continued, verb = part.HeatVerb,
                    heat = physics.Temperature, next = part.HeatCooldown, message,
                }));
            }
        }
        finally
        {
            The.Game.Player._Body = oldPlayer;
            visibleNarrationFixture = oldVisibility;
            narrativeNames.Remove(witness);
            narrativeOutput.Clear();
        }
        Console.WriteLine("Self-warming: original default verb, player and witness logs, visibility, thawing and cooldown.");
    }

    private const string HarvestProduct = "Probe Harvest Product";
    private static string harvestProductName;
    private static int harvestEnergy;
    private static List<(GameObject Source, string Text, char Color, bool Dialog, bool Popup, GameObject Good, string Legacy)> harvestMessages;

    private static bool PickHarvestProduct(string PopulationName, ref PopulationResult __result)
    {
        if (PopulationName != "ProbeHarvestTable")
            return true;
        __result = new PopulationResult(HarvestProduct);
        return false;
    }

    private static bool CreateHarvestProduct(string Blueprint, Action<GameObject> BeforeObjectCreated,
        Action<GameObject> AfterObjectCreated, ref GameObject __result)
    {
        if (Blueprint != HarvestProduct)
            return true;
        __result = CookbookObject(HarvestProduct, harvestProductName);
        __result.GenderName = "neuter";
        BeforeObjectCreated?.Invoke(__result);
        AfterObjectCreated?.Invoke(__result);
        return false;
    }

    private static bool CaptureHarvestMessage(GameObject Source, string Msg, char Color, bool FromDialog, bool UsePopup,
        GameObject ColorAsGoodFor, string ExpectMessage)
    {
        harvestMessages.Add((Source, Msg, Color, FromDialog, UsePopup, ColorAsGoodFor, ExpectMessage));
        return false;
    }

    private static bool CaptureHarvestEnergy(int Amount, string Type, ref bool __result)
    {
        Check(Type == "Skill" && Amount == 1000, "The native harvest requested different energy parameters.");
        harvestEnergy += Amount;
        __result = true;
        return false;
    }

    private static void VerifyHarvestNotices(bool chinese, XRLCore core, string directory)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.harvest-native");
        var previousPlayer = core.Game.Player;
        var previousRegistry = core.Game.RegisteredEvents;
        var previousLifecycle = nativeStatusLifecycle;
        var producer = AccessTools.DeclaredMethod(typeof(Harvestable), nameof(Harvestable.AttemptHarvest));
        var code = PatchProcessor.GetOriginalInstructions(producer);
        var calls = code.Select(op => op.operand).OfType<MethodInfo>().Distinct().ToArray();
        Check(code.Count(op => op.LoadsConstant("verb")) == 4 && code.Count(op => op.LoadsConstant("Harvestable Player NothingLeft")) == 1,
            "The stock harvest no longer has its four action bindings and empty return template.");
        void Hook(MethodInfo target, string handler)
            => fixture.Patch(target, prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), handler)));
        try
        {
            nativeStatusLifecycle = true;
            core.Game.RegisteredEvents = EventRegistry.Get();
            harvestProductName = chinese ? "{{Y|果实}}" : "{{Y|fruit}}";
            harvestMessages = new();
            Hook(calls.Single(method => method.Name == nameof(GameObject.Create)), nameof(CreateHarvestProduct));
            Hook(calls.Single(method => method.Name == nameof(GameObject.PlayWorldSound)), nameof(SkipConsumedUi));
            Hook(calls.Single(method => method.Name == nameof(PopulationManager.RollOneFrom)), nameof(PickHarvestProduct));
            Hook(calls.Single(method => method.Name == nameof(GameObject.UseEnergy)), nameof(CaptureHarvestEnergy));
            Hook(AccessTools.DeclaredMethod(typeof(Messaging), "HandleMessage", new[] { typeof(GameObject), typeof(string),
                typeof(char), typeof(bool), typeof(bool), typeof(GameObject), typeof(GameObject), typeof(string), typeof(string) }),
                nameof(CaptureHarvestMessage));
            var zone = new Zone(6, 6) { ZoneID = "JoppaWorld.3.3.1.1.10" };
            var actor = CookbookObject("Harvest actor fixture", chinese ? "旅人" : "traveler");
            var source = CookbookObject("Harvest source fixture", chinese ? "{{G|枝条}}" : "{{G|branch}}");
            source.Render.Visible = true;
            var origin = zone.GetCell(2, 2);
            actor.Physics = new Physics { ParentObject = actor, _CurrentCell = origin };
            actor.GenderName = source.GenderName = "neuter";
            actor.AddPart(new Inventory { ParentObject = actor }, DoRegistration: false);
            actor.AddPart(new CookingAndGathering_Harvestry { ParentObject = actor }, DoRegistration: false);
            source.Physics = new Physics { ParentObject = source, _CurrentCell = origin };
            source.SetIntProperty("StoredByPlayer", 1);
            core.Game.Player = new GamePlayer { _Body = actor };
            using var rows = new StreamWriter(Path.Combine(directory, "harmony-native-harvest-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (var (route, table, show, count, fromEast, action, verb) in new[]
            {
                ("table", true, false, 1, false, (string)null, (string)null),
                ("table-source", true, true, 1, true, (string)null, (string)null),
                ("direct", false, false, 2, true, (string)null, (string)null),
                ("direct-source", false, true, 1, false, chinese ? "故障" : "break down", (string)null),
                ("direct-source-many", false, true, 2, true, chinese ? "故障" : "break down", (string)null),
                ("caller-override", false, true, 1, false, chinese ? "故障" : "break down", "harvest"),
                ("empty", false, false, 0, false, (string)null, (string)null),
            })
            {
                var part = new Harvestable { ParentObject = source, Ripe = true, ShowSource = show, HarvestVerb = action,
                    OnSuccess = table ? "@ProbeHarvestTable" : HarvestProduct, OnSuccessAmount = count.ToString() };
                source.Physics._CurrentCell = fromEast ? zone.GetCell(3, 2) : origin;
                var tracking = new List<GameObject>();
                harvestMessages.Clear();
                harvestEnergy = 0;
                bool success = part.AttemptHarvest(actor, Verb: verb, FromCell: origin, Tracking: tracking);
                int energy = harvestEnergy;
                Check(success == (count > 0) && tracking.Count == count && part.Ripe == !success
                    && energy == (success ? 1000 : 0)
                    && tracking.All(item => item.Blueprint == HarvestProduct && item.GetIntProperty("FromStoredByPlayer") == 1),
                    $"The original harvest changed success or its transferred products: {route} / {success} / {tracking.Count} / {energy}");
                var displayed = harvestMessages.Single(row => row.Legacy == null);
                var comparison = harvestMessages.Where(row => row.Legacy != null).ToArray();
                Check(comparison.Length == (route is "direct" or "direct-source-many" ? 1 : 0) && harvestMessages.Last() == displayed
                    && (displayed.Source, displayed.Color, displayed.Dialog, displayed.Popup)
                        == (actor, ' ', route is not ("table" or "direct-source-many"), false),
                    "The harvest output was duplicated or changed its original channel: " + route + " / "
                    + string.Join(" / ", harvestMessages.Select(row => (row.Source == actor, row.Text, row.Color, row.Dialog, row.Popup, row.Legacy))));
                rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    route, success, part.Ripe, count = tracking.Count, energy,
                    displayed.Dialog, displayed.Popup, comparison = comparison.SingleOrDefault().Legacy, text = displayed.Text,
                }));
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            (core.Game.Player, core.Game.RegisteredEvents, nativeStatusLifecycle) = (previousPlayer, previousRegistry, previousLifecycle);
            harvestMessages = null;
            harvestProductName = null;
            harvestEnergy = 0;
        }
        Console.WriteLine("Native harvest notices: four original templates, default and configured actions, override, quantity and empty return.");
    }

    private static void VerifyActorNarration(bool chinese, string auditDirectory, Dictionary<string, string> rows,
        (int Caller, int Destination, int Offset, string Name, string Loc)[] rules,
        GameObject player, GameObject witness, GameObject effectSource, Func<string, object, string> encode, Type router, Type lists)
    {
        var consumer = AccessTools.Method(typeof(Messaging), "XDidY");
        var output = AccessTools.Method(AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.NarrativeActorDisplayPatch"), "Display");
        Check(PatchProcessor.GetCurrentInstructions(consumer).Count(instruction => instruction.Calls(output)) == 2,
            "DidX display boundaries were not both patched.");
        var audit = new List<string> { "LOC,Caller,Status,Display" };
        var faction = new Faction("FixtureGuild", DisplayName: "{{G|铸炉工会}}");
        faction.RankDisplayName["apprentice"] = "学徒";
        const string rewardContext = "RandomAltarBaetyl Reward List";
        string attribute = Strings._T(rewardContext, "=points= attribute =points.pluralize:point=").SetArgument("points", 1).ToString();
        string license = Strings._T(rewardContext, "=points= cybernetics license =points.pluralize:point=").SetArgument("points", 3).ToString();
        string reward = Strings._T(rewardContext, "=list.andList=").SetArgument("list", new List<string> { attribute, license }).ToString();
        if (chinese && Strings.TryGetString(rewardContext, "=points= attribute =points.pluralize:point=", out _))
            Check(reward == "1 个属性点、3 个义体许可点", "Wrong Baetyl rewards or order: " + reward);
        object[] projectileArgs = { 17, "{{W|飞镖}}", null, null };
        string originalProjectiles = (string)AccessTools.Method(router, "ProjectileCount").Invoke(null, projectileArgs);
        Check(originalProjectiles.StartsWith("17 ", StringComparison.Ordinal) && (string)projectileArgs[3] == (chinese ? "17\0{{W|飞镖}}" : null),
            "The original projectile count was not preserved.");
        IReadOnlyList<string> names = new[] { "a {{r|飞镖}}", "a {{Y|铅弹}}" };
        object[] listArgs = { names, true, null };
        string mixed = (string)AccessTools.Method(lists, "MakeNames").Invoke(null, listArgs);
        Check(mixed == Translator.MakeAndList(names, true) && (string)listArgs[2] == (chinese ? "{{r|飞镖}}、{{Y|铅弹}}" : null),
            "The mixed projectile list changed its original value or order.");
        void Record(string loc, string caller, string status, string value)
            => audit.Add(string.Join(",", new[] { loc, caller, status, value }.Select(s => "\"" + s.Replace("\"", "\"\"") + "\"")));
        object[] Args(GameObject actor, string verb, string extra, string frame, bool visible, string site,
            object payload = null, bool direction = false, bool dialog = false, bool popup = false, string expectation = null)
            => new object[] { actor, verb, extra, null, null, frame, actor, effectSource, false, false, null, actor,
                false, direction, visible, dialog, popup, null, expectation ?? encode(site, payload) };
        (GameObject Source, string Text, char Color, bool Dialog, bool Popup, GameObject Good, GameObject Bad, string Expectation) Render(object[] args)
        {
            narrativeOutput.Clear();
            consumer.Invoke(null, args);
            Check(narrativeOutput.Count == 1, "Wrong original DidX log count.");
            return narrativeOutput[0];
        }
        foreach (var rule in rules)
        {
            string verb = rule.Loc switch
            {
                "LOC-000916" => "solidify", "LOC-000921" => "die", "LOC-002499" => "disable",
                "LOC-002625" => "disappear", "LOC-002993" => "start", "LOC-003002" => "hatch", "LOC-003500" => "deploy",
                "LOC-005997" => "spin", "LOC-006148" => "spit", _ => "act",
            };
            string extra = rule.Loc switch
            {
                "LOC-001125" => reward, "LOC-003093" => "promoted to the rank of apprentice",
                "LOC-004355" => originalProjectiles, "LOC-004360" => mixed,
                "LOC-004125" => "yourself with a {{G|药剂}}",
                "LOC-004458" => "the mutation {{C|双头〔本轮〕}}",
                "LOC-004477" => "a terrible double entendre about the Spindle",
                "LOC-004916" => "the skill {{W|敲头〔本轮〕}}",
                "LOC-005313" => "from the force of the {{G|旅人}}'s bludgeoning",
                "LOC-005862" or "LOC-005867" => "a cone of ice",
                "LOC-005974" => "shoved by your charge!",
                "LOC-002012" or "LOC-002017" or "LOC-002022" or "LOC-002027" or "LOC-002052" or "LOC-002057"
                    => "acting like it is bleeding from another wound",
                "LOC-002094" => "free from being latched onto",
                "LOC-002100" => "held in place by {{Y|黏胶}}",
                "LOC-002380" => "grabbed", "LOC-002993" => "reacting with the {{B|水}}",
                "LOC-003256" => "a cloud of steam to cool off", "LOC-004853" => "to dueling stance",
                "LOC-005568" => "to the northeast", "LOC-005997" => "a {{W|蛛网}}",
                "LOC-006017" => "through a tunnel in spacetime", "LOC-006148" => "a puddle of {{B|水}}〔本轮〕", _ => null,
            };
            string suffix = rule.Loc switch
            {
                "LOC-000916" or "LOC-002499" or "LOC-002625" or "LOC-003500" => ":" + verb,
                "LOC-003256" => ":steam", "LOC-004853" => ":dueling", _ => "",
            };
            if (rule.Loc is "LOC-005862" or "LOC-005867")
                suffix = ":ice";
            string detail = rule.Loc switch
            {
                "LOC-001125" => reward, "LOC-003093" => "学徒",
                "LOC-004355" => "{{W|飞镖}}", "LOC-004360" => "{{r|飞镖}}、{{Y|铅弹}}",
                "LOC-004125" => "{{G|药剂}}", "LOC-004458" => "{{C|双头}}",
                "LOC-004477" => "甩了句糟糕的一语双关", "LOC-004916" => "{{W|敲头}}",
                "LOC-005313" => "{{G|旅人}}的", "LOC-005974" => "你",
                "LOC-002012" or "LOC-002017" or "LOC-002022" or "LOC-002027" or "LOC-002052" or "LOC-002057" => "流血",
                "LOC-002094" => "钳制", "LOC-002100" => "{{Y|黏胶}}", "LOC-002380" => "擒住",
                "LOC-002993" or "LOC-006148" => "{{B|水}}", "LOC-005418" => "{{r|裂角}}、{{Y|玻璃}}",
                "LOC-005997" => "{{W|蛛网}}", _ => "",
            };
            string detail2 = rule.Loc switch
            {
                "LOC-003093" => "{{G|铸炉工会}}", "LOC-004355" => "17", "LOC-004477" => "纺锤", _ => "",
            };
            object payload = rule.Loc switch
            {
                "LOC-003093" => (faction, "apprentice"), "LOC-004355" => projectileArgs[3],
                "LOC-004360" => listArgs[2], "LOC-005418" => detail,
                "LOC-004125" => "{{G|药剂}}", "LOC-004477" => "terrible\0double entendre\0纺锤", _ => null,
            };
            string template = rows[rule.Loc + suffix];
            var original = Render(Args(witness, verb, extra, "m", true, null, popup: true));
            string previousActorName = narrativeNames[witness];
            if (chinese && rule.Loc is ("LOC-003274" or "LOC-004125" or "LOC-004469" or "LOC-004477" or "LOC-004482" or "LOC-004491"
                    or "LOC-004492" or "LOC-004506" or "LOC-004513" or "LOC-004610" or "LOC-004615"
                    or "LOC-005247" or "LOC-005418" or "LOC-005551"))
                narrativeNames[witness] = "{{G|旅人}}";
            var actual = Render(Args(witness, verb, extra, "m", true, rule.Loc, payload, popup: true));
            narrativeNames[witness] = previousActorName;
            string expected = "{{m|" + template.Replace("=actor=", "{{G|旅人}}").Replace("=detail=", detail)
                .Replace("=detail2=", detail2).Replace("=direction=", rule.Loc == "LOC-005568" ? "向东北" : "") + "}}";
            Check(actual == (original.Source, chinese ? expected : original.Text, original.Color, original.Dialog,
                original.Popup, original.Good, original.Bad, original.Expectation),
                "Wrong DidX output or flags " + rule.Loc + ": " + actual.Text);
            Record(rule.Loc, rule.Name, "verified", actual.Text);
        }
        string previousPromotionName = narrativeNames[witness];
        narrativeNames[witness] = "{{G|旅人}}'s {{C|同伴〔本轮〕}}";
        var originalPromotion = Render(Args(witness, "are", "promoted to the rank of apprentice", "m", true, null));
        var localizedPromotion = Render(Args(witness, "are", "promoted to the rank of apprentice", "m", true, "LOC-003093", (faction, "apprentice")));
        narrativeNames[witness] = previousPromotionName;
        string promotion = rows["LOC-003093"].Replace("=actor=", "{{G|旅人}}的{{C|同伴}}")
            .Replace("=detail=", "学徒").Replace("=detail2=", "{{G|铸炉工会}}");
        Check(localizedPromotion.Text == (chinese ? "{{m|" + promotion + "}}" : originalPromotion.Text),
            "Promotion narration clipped its colored rank, faction or actor's holder: " + localizedPromotion.Text);
        Console.WriteLine("Archived faction promotion: original narration outlet, colored holder and faction, rank, and English fallback.");
        string previousProjector = narrativeNames[witness];
        narrativeNames[witness] = "{{G|旅人}}'s {{C|同伴〔本轮〕}}";
        foreach (string site in new[] { "LOC-003317", "LOC-003322" })
        {
            var originalProjection = Render(Args(witness, "project", "a stasis field", "m", true, null));
            var localizedProjection = Render(Args(witness, "project", "a stasis field", "m", true, site));
            string projection = rows[site].Replace("=actor=", "{{G|旅人}}的{{C|同伴}}").Replace("=direction=", "").Replace("=location=", "");
            Check(localizedProjection.Text == (chinese ? "{{m|" + projection + "}}" : originalProjection.Text),
                "Stasis projection lost its colored holder or retained an embedded review mark: " + localizedProjection.Text);
        }
        narrativeNames[witness] = previousProjector;
        Console.WriteLine("Archived stasis projection narration: both stock sites, colored holder, unmarked names and English.");
        const string bludgeonSite = "LOC-005313";
        var bludgeon = new XRL.World.Parts.Skill.Cudgel_Bludgeon { ParentObject = witness };
        var encodeBludgeon = AccessTools.DeclaredMethod(typeof(NarrativeRoutePatch), "EncodeBludgeon");
        string originalBludgeonName = narrativeNames[witness];
        try
        {
            narrativeNames[witness] = "{{G|锤手〔本轮〕}}";
            const string extraBludgeon = "from the force of the attacker’s bludgeoning";
            foreach (var (target, expected) in new[] { (player, "你被{{G|锤手}}的钝击震得踉跄。"), (witness, "{{G|锤手}}被自己的钝击震得踉跄。") })
            {
                var stock = Render(Args(target, "reel", extraBludgeon, null, true, null));
                string route = (string)encodeBludgeon.Invoke(null, new object[] { bludgeonSite, bludgeon, target });
                var localized = Render(Args(target, "reel", extraBludgeon, null, true, null, expectation: route));
                Check(localized == (stock.Source, chinese ? expected + StatusMark : stock.Text, stock.Color,
                    stock.Dialog, stock.Popup, stock.Good, stock.Bad, stock.Expectation), "Wrong bludgeoning source, target, or original output options.");
            }
        }
        finally
        {
            narrativeNames[witness] = originalBludgeonName;
        }
        Console.WriteLine("Archived bludgeoning: actual colored attacker and target, reflexive name, and original fallback.");
        const string shoveSite = "LOC-005974";
        var horns = new XRL.World.Parts.Mutation.MultiHorns { ParentObject = effectSource };
        var encodeShove = AccessTools.DeclaredMethod(typeof(NarrativeRoutePatch), "EncodeChargeShove");
        var beforeShoveNames = (narrativeNames[witness], narrativeNames[effectSource]);
        try
        {
            (narrativeNames[witness], narrativeNames[effectSource]) = ("{{G|旅伴〔本轮〕}}", "{{R|兽角〔第2轮〕}}");
            const string stockShove = "shoved by the horned adversary's charge!";
            var stock = Render(Args(witness, "be", stockShove, null, true, null, popup: true));
            string route = (string)encodeShove.Invoke(null, new object[] { shoveSite, horns });
            var shoved = Render(Args(witness, "be", stockShove, null, true, null, popup: true, expectation: route));
            string expected = rows[shoveSite].Replace("=actor=", "{{G|旅伴}}").Replace("=detail=", "{{R|兽角}}");
            Check(shoved == (stock.Source, chinese ? expected : stock.Text, stock.Color, stock.Dialog, stock.Popup, stock.Good, stock.Bad, stock.Expectation),
                "A charge shove lost the real charger, color, or output options.");
        }
        finally
        {
            (narrativeNames[witness], narrativeNames[effectSource]) = beforeShoveNames;
        }
        Console.WriteLine("Archived charge shove: actual colored charger, original receiver and unchanged options.");
        const string teleporter = "LOC-003274";
        string previousTeleporter = narrativeNames[witness];
        string previousTeleportOwner = narrativeNames[effectSource];
        string previousDirection = narrativeDirection;
        var previousHolder = witness.Physics.InInventory;
        var previousPositions = (player.Physics._CurrentCell, witness.Physics._CurrentCell, effectSource.Physics._CurrentCell);
        var directionZone = new Zone(9, 9) { ZoneID = "JoppaWorld.10.10.1.1.10" };
        try
        {
            narrativeNames[witness] = "{{C|传送装置〔本轮〕}}";
            narrativeNames[effectSource] = "{{G|传送技师〔本轮〕}}";
            witness.Physics.InInventory = effectSource;
            narrativeDirection = "to the east";
            player.Physics._CurrentCell = directionZone.GetCell(4, 4);
            witness.Physics._CurrentCell = effectSource.Physics._CurrentCell = directionZone.GetCell(5, 4);
            var originalTeleport = Render(Args(witness, "teleport", null, null, true, null, direction: true));
            var localizedTeleport = Render(Args(witness, "teleport", null, null, true, teleporter, direction: true));
            string teleport = rows[teleporter].Replace("=actor=", "{{G|传送技师}}的{{C|传送装置}}")
                .Replace("=direction=", "在东边");
            Check(localizedTeleport == (originalTeleport.Source, chinese ? teleport : originalTeleport.Text, originalTeleport.Color,
                originalTeleport.Dialog, originalTeleport.Popup, originalTeleport.Good, originalTeleport.Bad, originalTeleport.Expectation),
                "Precise teleport lost its actual holder, stationary direction, or original output flags: " + localizedTeleport.Text);
            var personalTeleport = Render(Args(player, "teleport", null, null, false, teleporter));
            Check(personalTeleport.Text == (chinese ? ClassicInterfaceText.Find("QudL10n.LOC-003274", "You teleport.") : "You teleport."),
                "The player's teleport line did not use the original separate player text: " + personalTeleport.Text);
        }
        finally
        {
            (player.Physics._CurrentCell, witness.Physics._CurrentCell, effectSource.Physics._CurrentCell) = previousPositions;
            witness.Physics.InInventory = previousHolder;
            narrativeNames[witness] = previousTeleporter;
            narrativeNames[effectSource] = previousTeleportOwner;
            narrativeDirection = previousDirection;
        }
        Console.WriteLine("Archived precise teleport: original narration, actual holder and direction, separate player receipt and English fallback.");
        const string hiding = "LOC-004615";
        try
        {
            player.Physics._CurrentCell = directionZone.GetCell(4, 4);
            witness.Physics.InInventory = effectSource;
            narrativeNames[witness] = "{{C|隐蔽装置〔本轮〕}}";
            narrativeNames[effectSource] = "{{G|持有者〔本轮〕}}";
            narrativeDirection = "somewhere nearby";
            foreach (var (where, expected) in new[] { (directionZone.GetCell(4, 4), "在这里"), (directionZone.GetCell(5, 4), "在东边") })
            {
                witness.Physics._CurrentCell = effectSource.Physics._CurrentCell = where;
                var originalHide = Render(Args(witness, "disappear", null, null, true, null, direction: true));
                var localizedHide = Render(Args(witness, "disappear", null, null, true, hiding, direction: true));
                Check(localizedHide.Text == (chinese ? "{{G|持有者}}的{{C|隐蔽装置}}" + expected + "消失了。" : originalHide.Text)
                    && localizedHide.Source == originalHide.Source && localizedHide.Color == originalHide.Color
                    && localizedHide.Popup == originalHide.Popup,
                    "Hidden narration changed the original perspective, position, color or recipient: " + localizedHide.Text);
            }
        }
        finally
        {
            (player.Physics._CurrentCell, witness.Physics._CurrentCell, effectSource.Physics._CurrentCell) = previousPositions;
            witness.Physics.InInventory = previousHolder;
            narrativeNames[witness] = previousTeleporter;
            narrativeNames[effectSource] = previousTeleportOwner;
            narrativeDirection = previousDirection;
        }
        Console.WriteLine("Archived hiding narration: actual holder, same cell and east location, color and English fallback.");
        var encodeTaunt = AccessTools.DeclaredMethod(router, "EncodeTaunt");
        const string tauntSite = "LOC-004477";
        const string revealSite = "LOC-004610";
        string beforeRevealed = narrativeNames[witness];
        string beforeTauntTopic = narrativeNames[effectSource];
        try
        {
            narrativeNames[witness] = "{{C|小丑〔本轮〕}}";
            narrativeNames[effectSource] = "{{Y|木偶〔本轮〕}}";
            witness.Physics.InInventory = effectSource;
            narrativeDirection = "to the east";
            player.Physics._CurrentCell = directionZone.GetCell(4, 4);
            witness.Physics._CurrentCell = effectSource.Physics._CurrentCell = directionZone.GetCell(5, 4);
            foreach (var (roll, rawTopic, localizedTopic) in new[] {
                (45, "a puppet", "{{Y|木偶}}"), (70, "{{G|工匠会〔本轮〕}}", "{{G|工匠会}}"), (95, "the Spindle", "纺锤"),
            })
            {
                string route = (string)encodeTaunt.Invoke(null,
                    new object[] { tauntSite, "terrible", "double entendre", rawTopic, roll, effectSource });
                string extra = "a terrible double entendre about " + rawTopic;
                var stockTaunt = Render(Args(witness, "yell", extra, null, true, null));
                var translated = Render(Args(witness, "yell", extra, null, true, null, expectation: route));
                string expected = rows[tauntSite].Replace("=actor=", "{{Y|木偶}}的{{C|小丑}}")
                    .Replace("=detail=", "甩了句糟糕的一语双关").Replace("=detail2=", localizedTopic);
                Check(translated.Text == (chinese ? expected : stockTaunt.Text),
                    "Taunt lost its exact sampled object, authored topic, or owner: " + translated.Text);
            }
            var stockReveal = Render(Args(witness, "are", "revealed", null, true, null, direction: true));
            var revealed = Render(Args(witness, "are", "revealed", null, true, revealSite, direction: true));
            string expectedReveal = rows[revealSite].Replace("=actor=", "{{Y|木偶}}的{{C|小丑}}")
                .Replace("=direction=", "在东边");
            Check(revealed.Text == (chinese ? expectedReveal : stockReveal.Text),
                "Revealing a hidden object lost its holder or direction: " + revealed.Text);
            var selfReveal = Render(Args(player, "are", "revealed", null, false, revealSite));
            Check(selfReveal.Text == (chinese ? ClassicInterfaceText.Find("QudL10n.LOC-004610", "You are revealed!") : "You are revealed."),
                "The reveal lost its separate player receipt: " + selfReveal.Text);
        }
        finally
        {
            (player.Physics._CurrentCell, witness.Physics._CurrentCell, effectSource.Physics._CurrentCell) = previousPositions;
            witness.Physics.InInventory = previousHolder;
            narrativeNames[witness] = beforeRevealed;
            narrativeNames[effectSource] = beforeTauntTopic;
            narrativeDirection = previousDirection;
        }
        Console.WriteLine("Archived taunt and reveal: sampled topic, authored topic, colored holders, stationary direction, and English fallback.");
        var powerNames = (narrativeNames[witness], narrativeNames[effectSource]);
        var powerHolder = witness.Physics.InInventory;
        try
        {
            narrativeNames[witness] = "{{C|动力设备〔本轮〕}}";
            narrativeNames[effectSource] = "{{G|机师〔第3轮〕}}";
            witness.Physics.InInventory = effectSource;
            foreach (var (site, action, ending) in new[] {
                ("LOC-004469", "crackle", "开始噼啪作响。"), ("LOC-004491", "dim", "变暗了。"),
                ("LOC-004492", "brighten", "变亮了。"), ("LOC-004506", "reconnect", "重新接入了环境无线供电网。"),
                ("LOC-004513", "disconnect", "已断开环境无线供电网，正切换到备用电源。"),
            })
            {
                var baseline = Render(Args(witness, action, null, "m", true, null));
                var actual = Render(Args(witness, action, null, "m", true, site));
                string expected = "{{m|{{G|机师}}的{{C|动力设备}}" + ending + "}}";
                Check(actual == (baseline.Source, chinese ? expected : baseline.Text, baseline.Color, baseline.Dialog, baseline.Popup,
                    baseline.Good, baseline.Bad, baseline.Expectation), "The native device narration lost its holder or output flags: " + actual.Text);
            }
        }
        finally
        {
            witness.Physics.InInventory = powerHolder;
            (narrativeNames[witness], narrativeNames[effectSource]) = powerNames;
        }
        Console.WriteLine("Archived device statements: actual holder, unmarked colored names and five original outlets.");
        var attack = Render(Args(player, "switch", "to aggressive stance", null, false, "LOC-004853", popup: true));
        Check(attack.Text == (chinese ? "你切换到进攻架势。" : "You switch to aggressive stance.")
            && attack.Source == player && attack.Popup && attack.Good == player && attack.Bad == effectSource,
            "Wrong stance popup or output options: " + attack.Text);
        var think = Render(Args(player, "enable", "thinking out loud", null, false, "LOC-002499"));
        Check(think.Text == (chinese ? "你开启了自言自语。" : "You enable thinking out loud."),
            "Wrong original thinking-out-loud branch: " + think.Text);
        string originalDiver = narrativeNames[witness];
        try
        {
            narrativeNames[witness] = "the {{G|旅人}}'s {{B|潜水装置}}〔本轮〕";
            narrativeDirection = "to the east";
            var originalDive = Render(Args(witness, "submerge", null, null, true, null, direction: true));
            var observedDive = Render(Args(witness, "submerge", null, null, true, "LOC-002412", direction: true));
            Check(observedDive.Text == (chinese ? "{{G|旅人}}的{{B|潜水装置}}在东边潜入水下。" + StatusMark : originalDive.Text)
                && observedDive.Source == originalDive.Source && observedDive.Popup == originalDive.Popup,
                "The original submersion output lost ownership, direction, color or English fallback: " + observedDive.Text);
        }
        finally
        {
            narrativeNames[witness] = originalDiver;
            narrativeDirection = null;
        }
        var stuck = Render(Args(player, "are", "stuck in a {{w|蛛网}}", null, false, "LOC-002380"));
        if (chinese)
            Check(stuck.Text == "你动不了了（困在{{w|蛛网}}里）！", "Wrong named restraint: " + stuck.Text);
        foreach (var (name, expected) in new[] { ("phase web", "相位蛛网"), ("模组蛛网", "模组蛛网") })
        {
            string extra = "a {{y|" + name + "}}";
            var original = Render(Args(witness, "spin", extra, null, true, null));
            var web = Render(Args(witness, "spin", extra, null, true, "LOC-005997"));
            Check(web.Text == (chinese ? "{{G|旅人}}织出了{{y|" + expected + "}}。" + StatusMark : original.Text)
                && web.Source == original.Source && web.Color == original.Color && web.Popup == original.Popup,
                "Named web lost its color, source, name, or fallback: " + web.Text);
        }
        narrativeDirection = "to the east";
        var vanish = Render(Args(witness, "disappear", null, null, true, "LOC-002625", direction: true));
        if (chinese)
            Check(vanish.Text == "{{G|旅人}}在东边消失了。" + StatusMark, "Wrong teleport direction: " + vanish.Text);
        narrativeDirection = "往 西北";
        foreach (var (verb, expected) in new[] { ("appear", "出现了"), ("fade away", "消失了"), ("depart", "离开了"), ("teleport", "传送了") })
        {
            var before = Render(Args(witness, verb, null, null, true, null, direction: true));
            var after = Render(Args(witness, verb, null, null, true, "LOC-002625", direction: true));
            Check(after.Text == (chinese ? "{{G|旅人}}在西北边" + expected + "。" + StatusMark : before.Text),
                "Wrong configured travel direction or action: " + after.Text);
        }
        var customTravel = Render(Args(witness, "shimmer", null, null, true, "LOC-002625"));
        Check(customTravel.Text == Render(Args(witness, "shimmer", null, null, true, null)).Text,
            "An unknown movement verb lost its original fallback.");
        narrativeDirection = "to the east";
        var white = Render(Args(player, "feel", "a bit glitchy", "W", false, "LOC-000507"));
        Check(white.Text == (chinese ? "{{W|你感觉有点不对劲。}}" : "{{W|You feel a bit glitchy.}}"),
            "The actor narration changed the original color wrapper: " + white.Text);
        var overheat = Render(Args(player, "overheat", null, null, false, "LOC-000814"));
        var field = Render(Args(witness, "appear", null, null, true, "LOC-003310", direction: true));
        var cone = Render(Args(player, "breath", "a cone of acid gas", null, false, "LOC-005862"));
        if (chinese)
            Check(overheat.Text == "你过热了！" + StatusMark && field.Text == "在东边出现了{{G|旅人}}。" + StatusMark
                && cone.Text == "你喷吐出一片锥形的酸雾！", "Wrong overheat, stasis field, or actor breath variant.");
        foreach (var (raw, term) in new[] {
            ("fire", "火焰"), ("ice", "寒气"), ("confusion gas", "致乱气体"), ("acid gas", "酸雾"),
            ("normality gas", "常态气体"), ("poison gas", "毒气"), ("shame gas", "羞惭气体"),
            ("sleep gas", "催眠气体"), ("stun gas", "致晕气体"),
        })
        {
            var direct = Render(Args(player, "breath", "a cone of " + raw, null, false, "LOC-005862"));
            var observed = Render(Args(witness, "breath", "a cone of " + raw, null, true, "LOC-005867"));
            Check(direct.Text.Contains(chinese ? term : raw) && observed.Text.Contains(chinese ? term : raw),
                "The original direct or observed breath lost its concrete type: " + raw);
        }
        var custom = Render(Args(player, "petrify", null, null, false, "LOC-000916"));
        Check(custom.Text == "You petrify.", "A custom death verb lost the original fallback.");
        var expectation = Render(Args(player, "say", null, null, false, null, expectation: "other mod"));
        Check(expectation.Expectation == "other mod", "An unrelated expectation was consumed.");
        narrativeOutput.Clear();
        consumer.Invoke(null, Args(witness, "disappear", null, null, false, "LOC-002625"));
        Check(narrativeOutput.Count == 0, "An invisible subject emitted a localized DidX message.");
        var freezeEvent = typeof(GameObject).Module.ResolveMethod(0x0600916F);
        var freezeCode = PatchProcessor.GetOriginalInstructions(freezeEvent);
        Check(freezeCode.Any(i => i.Calls(AccessTools.Method(typeof(GameObject), nameof(GameObject.Die))))
            && freezeCode.Any(i => i.operand is MethodInfo m && m.DeclaringType == typeof(LiquidVolume)
                && m.Name == nameof(LiquidVolume.GetLiquidFreezeObject)), "Liquid freeze no longer hands the verb to Die.");
        foreach (var sample in new[] { ("sublimate", "sublimates", "升华"), ("solidify", "solidifies", "凝固"),
                                       ("congeal", "congeals", "凝结") })
        {
            var frozen = Render(Args(witness, sample.Item1, null, null, true, "LOC-000916"));
            string text = chinese ? "{{G|旅人}}" + sample.Item3 + "了！" + StatusMark : "The {{G|旅人}} " + sample.Item2 + ".";
            Check(frozen.Text == text, "Wrong downstream liquid death verb: " + frozen.Text);
            Record("LOC-013230", "XRL.World.Parts.LiquidVolume::HandleEvent", "existing downstream", frozen.Text);
        }
        File.WriteAllLines(Path.Combine(auditDirectory, "harmony-didx-" + (chinese ? "zh" : "en") + ".csv"), audit);
        Console.WriteLine($"DidX: {rules.Length} stock sites and rendered outputs.");
    }

    private static void VerifyPeripheralNarration(bool chinese, GameObject target,
        ObjectBlueprintLoader.ObjectBlueprintXMLData growth, Action<string, string, string, string> record)
    {
        const string FallsContext = "QudNativeReview FallsApart Message";
        var type = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.NarrativePeripheralPatch");
        var falls = AccessTools.Method(typeof(FallsApart), nameof(FallsApart.TurnTick));
        var teleport = AccessTools.Method(typeof(Physics), nameof(Physics.ProcessTargetedMove));
        var translateFalls = AccessTools.Method(type, "FallsApartMessage");
        var translateTravel = AccessTools.Method(type, "NoTeleport");
        var death = AccessTools.Method(typeof(GameObject), nameof(GameObject.Die));
        int messageArgument = Array.FindIndex(death.GetParameters(), parameter => parameter.Name == "Message") + 1;
        var deathCode = PatchProcessor.GetOriginalInstructions(death);
        Check(messageArgument > 0 && Enumerable.Range(0, deathCode.Count - 1).Any(i => deathCode[i].IsLdarg(messageArgument)
            && deathCode.Skip(i + 1).Take(9).Any(code => code.operand is MethodInfo f
                && f.DeclaringType == typeof(GameObject) && f.Name == nameof(GameObject.EmitMessage))),
            "The stock death path no longer emits its supplied message.");
        var fallsCode = PatchProcessor.GetCurrentInstructions(falls);
        Check(Enumerable.Range(0, fallsCode.Count - 3).Count(i => fallsCode[i].Calls(translateFalls) && fallsCode[i + 3].Calls(death)) == 1,
            "The FallsApart output did not reach the original death argument.");
        var travelCode = PatchProcessor.GetCurrentInstructions(teleport);
        Check(Enumerable.Range(0, travelCode.Count - 8).Count(i => travelCode[i].Calls(translateTravel)
            && travelCode.Skip(i + 1).Take(8).Any(code => code.operand is MethodInfo f && f.DeclaringType == typeof(XRL.UI.Popup)
                && f.Name == nameof(XRL.UI.Popup.Show))) == 1, "The NoTeleport text did not reach the original popup.");
        foreach (var sample in new[] { ("You cannot teleport into the vacuum of space.", "你无法传送到太空真空中。"),
                                       ("You cannot teleport into the vacuum-protected hothouse.", "你无法传送进隔绝真空的温室。"),
                                       ("Custom destination denied.", "Custom destination denied.") })
        {
            string text = (string)translateTravel.Invoke(null, new object[] { sample.Item1 });
            Check(text == (chinese ? sample.Item2 : sample.Item1), "Wrong teleport denial: " + text);
            record("LOC-002623", "XRL.World.Parts.Physics::ProcessTargetedMove", "verified", text);
        }

        string name = narrativeNames[target];
        narrativeNames[target] = "{{r|裂角}}";
        narrativeDeaths = new List<(GameObject, string, string)>();
        try
        {
            var growthPart = InitializeConfiguredPart(growth, new FallsApart { ParentObject = target });
            const string growthMessage = "=subject.T= =verb:dehydrate= and =verb:crumble= apart.";
            Check(growthPart.Message == growthMessage && growthPart.Duration == "160-200",
                "The native growth blueprint changed its lifespan or source message.");
            foreach (var sample in new[]
            {
                ("=subject.T= =verb:fall= apart.", "{{r|裂角}}散架了。"),
                (growthPart.Message, "{{r|裂角}}脱水干枯，碎裂开来。"),
                ("Custom part broke.", "Custom part broke."), ("", ""), (null, null),
            })
            {
                bool configured = sample.Item1 == growthPart.Message;
                var part = configured ? growthPart : new FallsApart { _ParentObject = target, Duration = "1", Message = sample.Item1 };
                part.TurnsLeft = 2;
                narrativeDeaths.Clear();
                part.TurnTick(0, 1);
                Check(narrativeDeaths.Count == 0 && part.TurnsLeft == 1, "The original expiration timing changed.");
                part.TurnTick(0, 1);
                string expected = chinese && sample.Item1 != null && Strings.TryGetString(FallsContext, sample.Item1, out _)
                    ? sample.Item2 : sample.Item1;
                Check(narrativeDeaths.SequenceEqual(new[] { (target, expected, (string)null) }) && part.Message == sample.Item1,
                    "Wrong expiration text, actor, or preserved configuration: " + narrativeDeaths.FirstOrDefault().Message);
                record("LOC-013305", "XRL.World.Parts.FallsApart::TurnTick", "verified", expected ?? "");
                if (configured)
                    record("LOC-015578", "Gorged Growth.FallsApart", "verified configured", expected);
                if (sample.Item1 != null && sample.Item1.StartsWith("=subject.", StringComparison.Ordinal))
                    record("LOC-014435", "XRL.World.GameObject::Die", "existing downstream", expected);
            }
        }
        finally
        {
            narrativeDeaths = null;
            narrativeNames[target] = name;
        }
    }

    private static void VerifyContainerStorage(bool chinese, GameObject player, GameObject item, GameObject furniture,
        Action<string, string, string, string> record)
    {
        var container = furniture.AddPart(new Container { ParentObject = furniture }, DoRegistration: false);
        var inventory = furniture.AddPart(new Inventory { ParentObject = furniture }, DoRegistration: false);
        string defaultPosition = container.Preposition;
        var originalNames = (narrativeNames[item], narrativeNames[furniture]);
        if (!chinese)
            (narrativeNames[item], narrativeNames[furniture]) = ("{{r|horn}}", "an {{Y|urn}}");
        try
        {
            Check(defaultPosition == "in", "The stock default container preposition changed: " + defaultPosition);
            foreach (var (position, verb, end) in new[] { (defaultPosition, "放进了", "。"), ("on", "放在了", "上。") })
            {
                container.Preposition = position;
                foreach (bool silent in new[] { false, true })
                {
                    narrativeOutput.Clear();
                    var transfer = Event.New("PerformTake", "Object", item, "PutBy", player);
                    transfer.SetSilent(silent);
                    transfer.SetFlag("NoStack", true);
                    Check(inventory.FireEvent(transfer) && item.InInventory == furniture
                        && inventory.Objects.SequenceEqual(new[] { item }), "The stock transfer did not put the item in inventory.");
                    Check(narrativeOutput.Count == (silent ? 0 : 1), "Storage changed the stock silent or message count.");
                    if (!silent)
                    {
                        string expected = chinese ? "你把{{r|裂角}}" + verb + "{{Y|玻璃}}" + end
                            : "You put {{r|horn}} " + position + " an {{Y|urn}}.";
                        string actual = narrativeOutput.Single().Text;
                        Check(actual == expected, "Wrong storage log from the original inventory event: " + actual);
                        record("LOC-003566", "Inventory.FireEvent:PerformTake", position, actual);
                    }
                    inventory.Objects.Clear();
                    item.Physics.InInventory = null;
                }
            }
        }
        finally
        {
            (narrativeNames[item], narrativeNames[furniture]) = originalNames;
            item.Physics.InInventory = null;
            furniture.RemovePart(inventory);
            furniture.RemovePart(container);
        }
    }

    private static (GameObject Machine, GameObject Target, bool Repairable, List<string> Order) repairBayNoticeFixture;

    private static bool RepairBayCanRepair(GameObject Actor, GameObject Subject, GameObject Tool, ref bool __result)
    {
        Check(Actor == repairBayNoticeFixture.Machine && Subject == repairBayNoticeFixture.Target && Tool == Actor,
            "The repair bay changed the original actor, tool or item before checking repairability.");
        repairBayNoticeFixture.Order.Add("repairability");
        __result = repairBayNoticeFixture.Repairable;
        return false;
    }

    private static bool RepairBayCanRepairBy(GameObject obj, GameObject actor, ref bool __result)
    {
        Check(actor == repairBayNoticeFixture.Machine && obj == repairBayNoticeFixture.Target,
            "The repair bay changed the original item or skill subject.");
        repairBayNoticeFixture.Order.Add("skill");
        __result = true;
        return false;
    }

    private static bool RepairBaySplit(GameObject __instance, ref GameObject __result)
    {
        Check(__instance == repairBayNoticeFixture.Target, "The repair bay split a different object.");
        repairBayNoticeFixture.Order.Add("split");
        __result = __instance;
        return false;
    }

    private static bool RepairBaySound(GameObject __instance)
    {
        Check(__instance == repairBayNoticeFixture.Target, "The repair sound used a different object.");
        repairBayNoticeFixture.Order.Add("sound:" + narrativeOutput.Count);
        return false;
    }

    private static bool RepairBayRepaired(GameObject Actor, GameObject Subject)
    {
        Check(Actor == repairBayNoticeFixture.Machine && Subject == repairBayNoticeFixture.Target,
            "The repaired event changed the original machine or item.");
        repairBayNoticeFixture.Order.Add("repair");
        return false;
    }

    private static bool RepairBayStack(GameObject __instance, ref bool __result)
    {
        Check(__instance == repairBayNoticeFixture.Target, "The repair bay restacked a different object.");
        repairBayNoticeFixture.Order.Add("stack");
        __result = false;
        return false;
    }

    private static void VerifyRepairBayNotice(bool chinese, Func<GameObject> create, Action<string, string, string, string> record)
    {
        var fixture = new Harmony("qud.zh.probe.repairBay");
        var process = typeof(GameObject).Module.ResolveMethod(0x0600A38D);
        var machine = create();
        var holder = create();
        var item = create();
        var part = new RepairBay { ParentObject = machine };
        var priorVisible = visibleNarrationFixture;
        void Bind(Type type, string method, string hook, params Type[] signature)
        {
            var original = AccessTools.DeclaredMethod(type, method, signature);
            fixture.Patch(original, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), hook));
        }
        string bay = chinese ? "{{C|修理湾}}" : "{{C|repair bay}}";
        string owner = chinese ? "{{G|旅人}}" : "{{G|traveler}}";
        string target = chinese ? "{{Y|铜箱}}" : "{{Y|copper box}}";
        narrativeNames[machine] = bay + (chinese ? "〔本轮〕" : "");
        narrativeNames[holder] = owner + (chinese ? StatusMark : "");
        narrativeNames[item] = target + (chinese ? "〔第3轮〕" : "");
        try
        {
            Bind(typeof(IsRepairableEvent), nameof(IsRepairableEvent.Check), nameof(RepairBayCanRepair),
                typeof(GameObject), typeof(GameObject), typeof(GameObject), typeof(BaseSkill), typeof(int?));
            Bind(typeof(Tinkering_Repair), nameof(Tinkering_Repair.IsRepairableBy), nameof(RepairBayCanRepairBy),
                typeof(GameObject), typeof(GameObject), typeof(XRL.World.Tinkering.BitCost), typeof(Tinkering_Repair), typeof(int?));
            Bind(typeof(GameObject), nameof(GameObject.SplitFromStack), nameof(RepairBaySplit));
            Bind(typeof(GameObject), nameof(GameObject.PlayWorldOrUISound), nameof(RepairBaySound), typeof(string), typeof(float?));
            Bind(typeof(RepairedEvent), nameof(RepairedEvent.Send), nameof(RepairBayRepaired),
                typeof(GameObject), typeof(GameObject), typeof(GameObject), typeof(BaseSkill), typeof(int));
            Bind(typeof(GameObject), nameof(GameObject.CheckStack), nameof(RepairBayStack));
            foreach (var (held, visible, self, allowed, verb) in new[] {
                (false, true, false, true, "repair"), (true, true, false, true, "repair"),
                (false, true, true, true, "repair"), (false, false, false, true, "repair"),
                (false, true, false, false, "repair"), (false, true, false, true, ""),
                (false, true, false, true, "service"),
            })
            {
                part.Verb = verb;
                machine.Physics._InInventory = held ? holder : null;
                Check(machine.Holder == (held ? holder : null), "The repair bay holder fixture did not use the original inventory field.");
                visibleNarrationFixture = visible ? machine : null;
                var repaired = self ? machine : item;
                var order = new List<string>();
                repairBayNoticeFixture = (machine, repaired, allowed, order);
                narrativeOutput.Clear();
                bool logged = allowed && visible && verb.Length != 0;
                Check((bool)process.Invoke(part, new object[] { repaired }) == !allowed
                    && order.SequenceEqual(!allowed ? new[] { "repairability" }
                        : new[] { "repairability", "skill", "split", "sound:" + (logged ? 1 : 0), "repair", "stack" })
                    && narrativeOutput.Count == (logged ? 1 : 0),
                    "The repair bay changed the original return, silence or event order: " + string.Join(", ", order));
                if (!logged)
                    continue;
                var output = narrativeOutput.Single();
                string expected = (held ? owner + "的" : "") + bay + "修好了" + (self ? "自己" : target) + "。";
                Check(output.Source == machine && !output.Popup && !output.Dialog && output.Color == ' '
                    && (chinese && verb == "repair" ? output.Text == expected
                        : output.Text.Contains(bay, StringComparison.Ordinal)
                            && output.Text.Contains(verb + "s", StringComparison.Ordinal)
                            && (self || output.Text.Contains(target, StringComparison.Ordinal))),
                    "Wrong repair bay subject, target, channel, color or fallback: " + output.Text);
                record("LOC-003467", "RepairBay.ProcessItem", held ? "original held machine" : self ? "original self repair" : "original repair", output.Text);
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            visibleNarrationFixture = priorVisible;
            repairBayNoticeFixture = default;
            narrativeNames.Remove(machine);
            narrativeNames.Remove(holder);
            narrativeNames.Remove(item);
            narrativeOutput.Clear();
        }
        Console.WriteLine("Archived repair bay: original repair events, holder, reflexive target, visibility and English fallback.");
    }

    private static bool CreateConversionProduct(string Blueprint, ref GameObject __result)
    {
        __result = conversionProducts.Dequeue();
        Check(__result.Blueprint == Blueprint, "The stock converter requested an unexpected output blueprint.");
        return false;
    }

    private static bool ReplaceConversionInput(GameObject NewObject, ref GameObject __result)
    {
        conversionDelivered.Add(NewObject);
        __result = NewObject;
        return false;
    }

    private static bool ReceiveConversionProduct(GameObject Object, ref bool __result)
    {
        conversionDelivered.Add(Object);
        __result = true;
        return false;
    }

    private static bool GetConversionContext(GameObject __instance, ref GameObject ObjectContext, ref Cell CellContext)
    {
        ObjectContext = __instance.Physics?.InInventory;
        CellContext = null;
        return false;
    }

    private static void VerifyItemConversions(bool chinese, string stock, Func<GameObject> create,
        Action<string, string, string, string> record)
    {
        XElement Read(string name)
        {
            using var reader = XmlReader.Create(Path.Combine(stock, "ObjectBlueprints", name + ".xml"),
                new XmlReaderSettings { CheckCharacters = false });
            return XElement.Load(reader);
        }
        XElement Blueprint(XElement root, string name) => root.Elements("object").Single(row => (string)row.Attribute("Name") == name);
        XElement Part(XElement blueprint) => blueprint.Elements("part").Single(row => (string)row.Attribute("Name") == "ItemConvertor");
        var furniture = Read("Furniture");
        var hidden = Read("HiddenObjects");
        var items = Read("Items");
        var harmony = new Harmony("hallelujahjeff.qud.zh.conversion.fixture");
        var process = AccessTools.DeclaredMethod(typeof(ItemConvertor), "ProcessItem");
        var previousRandom = Stat.Rnd;
        var previousVisible = visibleNarrationFixture;
        void Prefix(MethodBase method, string fixture)
            => harmony.Patch(method, prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), fixture)));
        GameObject Item(string id, string name)
        {
            var item = create();
            item.SetBlueprint(new GameObjectBlueprint { Name = id });
            narrativeNames[item] = name;
            return item;
        }
        try
        {
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.CreateUnmodified), new[] { typeof(string) }), nameof(CreateConversionProduct));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.ReplaceWith), new[] { typeof(GameObject) }), nameof(ReplaceConversionInput));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.ReceiveObject), new[] { typeof(GameObject), typeof(bool), typeof(string) }),
                nameof(ReceiveConversionProduct));
            Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.GetContext),
                new[] { typeof(GameObject).MakeByRefType(), typeof(Cell).MakeByRefType() }), nameof(GetConversionContext));
            foreach (var (root, id, zhMachine, inputId, inputName, enVerb) in new[] {
                (furniture, "Rock Tumbler", "滚石机", "Rough Agate", "粗玛瑙", "tumbles"),
                (furniture, "Wire Extruder", "拉线机", "Bronze Ingot", "青铜锭", "strips"),
                (hidden, "Nacham's Loom", "纳查姆的织机", "Bronze Ingot", "青铜锭", "spins"),
            })
            {
                var blueprint = Blueprint(root, id);
                var config = Part(blueprint);
                var conversion = new ItemConvertor { Verb = (string)config.Attribute("Verb") };
                var parentConfig = root == hidden ? Part(Blueprint(furniture, (string)blueprint.Attribute("Inherits"))) : config;
                conversion.Preposition = (string)(config.Attribute("Preposition") ?? parentConfig.Attribute("Preposition"));
                conversion.ConversionTag = (string)(config.Attribute("ConversionTag") ?? parentConfig.Attribute("ConversionTag"));
                conversion.Chance = (int?)config.Attribute("Chance") ?? (int?)parentConfig.Attribute("Chance") ?? 100;
                string result = (string)Blueprint(items, inputId).Elements("tag")
                    .Single(tag => (string)tag.Attribute("Name") == conversion.ConversionTag).Attribute("Value");
                string productId = result.Split(':')[0];
                int quantity = result.Contains(':') ? int.Parse(result.Split(':')[1]) : 1;
                int successSeed = Enumerable.Range(0, 100).First(seed => new Random(seed).Next(1, 101) <= conversion.Chance);
                string machineName = chinese ? "{{C|" + zhMachine + "}}〔本轮〕" : "The {{C|machine}}";
                string rawName = chinese ? "{{r|" + inputName + "}}〔第2轮〕" : "a {{r|raw material}}";
                var machine = Item(id, machineName);
                conversion.ParentObject = machine;
                string originalPreposition = conversion.Preposition;
                foreach (var (count, stack, visible, custom) in new[] {
                    (1, false, true, false), (2, false, true, false), (quantity, true, true, false),
                    (1, false, false, false), (2, false, false, false), (1, false, true, true), (2, false, true, true),
                })
                {
                    var input = Item(inputId, rawName);
                    input.Physics.InInventory = machine;
                    conversion.Preposition = custom ? "toward" : originalPreposition;
                    input.SetStringProperty(conversion.ConversionTag, count == quantity ? result : productId + ":" + count);
                    string outputName = productId == "Wire Strand" ? "金属丝" : "抛光玛瑙";
                    var first = Item(productId, chinese ? "{{G|" + outputName + "}}〔本轮〕" : "a {{G|product}}");
                    var products = stack || count == 1 ? new[] { first }
                        : new[] { first, Item(productId, chinese ? "{{Y|" + outputName + "}}〔第2轮〕" : "a {{Y|product}}") };
                    if (stack)
                    {
                        first.Render = new Render { ParentObject = first, DisplayName = chinese ? narrativeNames[first] : "{{G|product}}" };
                        first.AddPart(new Stacker { ParentObject = first });
                        narrativeNames.Remove(first);
                    }
                    else
                        first.SetIntProperty("NeverStack", 1);
                    conversionProducts = new Queue<GameObject>(products);
                    conversionDelivered = new List<GameObject>();
                    visibleNarrationFixture = visible ? machine : null;
                    narrativeOutput.Clear();
                    Stat.Rnd = new Random(successSeed);
                    Check(!(bool)process.Invoke(conversion, new object[] { input }) && conversionProducts.Count == 0
                        && conversionDelivered.SequenceEqual(products) && first.Count == (stack ? count : 1),
                        "The stock converter changed quantity, output order or conversion result: " + id);
                    Check(narrativeOutput.Count == (visible ? 1 : 0), "The stock converter changed visibility: " + id);
                    if (!visible)
                        continue;
                    string output = narrativeOutput.Single().Text;
                    string material = "{{r|" + inputName + "}}";
                    string productsText = stack
                        ? HallelujahJeff.QudZhWorkshopProbe.NativeParameterReplacers.StripRoundMarks(
                            HallelujahJeff.QudZhWorkshopProbe.NarrativeDisplayPatch.Reference(first.one(WithIndefiniteArticle: true)))
                        : "{{G|" + outputName + "}}" + (products.Length == 1 ? "" : "、{{Y|" + outputName + "}}");
                    string sentence = conversion.Verb switch {
                        "tumble" => "把" + material + "滚磨成了", "strip" => "把" + material + "拉成了", _ => "用" + material + "纺出了",
                    };
                    Check(chinese && !custom ? output == "{{C|" + zhMachine + "}}" + sentence + productsText + "。" + StatusMark
                        : output.Contains(enVerb + " ") && output.Contains(" " + conversion.Preposition + (products.Length == 1 ? " " : chinese ? "{{G|" : "a {{G|")),
                        "Wrong stock converter wording, marks or color: " + id + " / " + output);
                    if (stack && count > 1)
                        Check(output.Contains(count.ToString()), "The converted stack count was missing from the log: " + output);
                    record(products.Length == 1 ? "LOC-003457" : "LOC-003452", id, custom ? "custom preposition fallback" : "original ProcessItem", output);
                }
            }
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
            Stat.Rnd = previousRandom;
            visibleNarrationFixture = previousVisible;
            conversionProducts = null;
            conversionDelivered = null;
        }
        Console.WriteLine("Item converters: original single, stacked, split, invisible and custom-preposition outputs for all three stock machines.");
    }

    private static void VerifyDualNarration(bool chinese, Dictionary<string, string> rows,
        (int Caller, int Destination, int Offset, string Name, string Loc)[] rules,
        (int Caller, int Destination, int Offset, string Name, string Loc)[] releaseRules,
        GameObject player, GameObject witness, GameObject first, GameObject second, Func<string, object, string> encode,
        Action<string, string, string, string> record)
    {
        const string Namespace = "HallelujahJeff.QudZhWorkshopProbe.";
        var consumer = AccessTools.Method(typeof(Messaging), "WDidXToYWithZ");
        var display = AccessTools.Method(AccessTools.TypeByName(Namespace + "NarrativeDualDisplayPatch"), "Display");
        var capture = AccessTools.Method(AccessTools.TypeByName(Namespace + "NarrativeDisplayPatch"), "Capture");
        var code = PatchProcessor.GetCurrentInstructions(consumer);
        Check(code.Count(i => i.Calls(display)) == 2 && code.Count(i => i.Calls(capture)) == 9,
            "Both original two-object branches must keep their object boundaries.");
        object[] Args(GameObject actor, string verb, string preposition, string site = null, GameObject direct = null,
            GameObject indirect = null, string extra = null, bool visible = true, bool dialog = false, string expectation = null)
            => new object[] { actor, verb, null, direct ?? first, preposition, indirect ?? second, extra, null, null,
                "m", actor, second, false, false, false, false, false, false, false, false, null, null, null, actor,
                false, false, visible, dialog, false, null, expectation ?? encode(site, null) };
        (GameObject Source, string Text, char Color, bool Dialog, bool Popup, GameObject Good, GameObject Bad, string Expectation)
            Render(object[] args)
        {
            narrativeOutput.Clear();
            consumer.Invoke(null, args);
            Check(narrativeOutput.Count == 1, "Wrong original two-object message count.");
            return narrativeOutput[0];
        }
        foreach (var rule in rules)
        {
            (string Verb, string Prep, string Suffix, string Extra) sample = rule.Loc switch
            {
                "LOC-003457" => ("tumble", "into", ":tumble", null),
                "LOC-003566" => ("put", "on", ":on", "to its west"),
                "LOC-003876" => ("grind", "into", "", null),
                "LOC-004119" => ("feed", "to", ":feed", null),
                _ => ("use", "on", "", null),
            };
            foreach (var actor in new[] { player, witness })
            {
                string name = actor == player ? "你" : "{{G|旅人}}";
                var baseline = Render(Args(actor, sample.Verb, sample.Prep, extra: sample.Extra));
                var namesBeforeConversion = (narrativeNames[witness], narrativeNames[first], narrativeNames[second]);
                if (chinese && rule.Loc is ("LOC-003876" or "LOC-005483" or "LOC-005493"))
                    (narrativeNames[witness], narrativeNames[first], narrativeNames[second]) = ("{{G|旅人}}", "{{r|裂角}}", "{{Y|玻璃}}");
                var result = Render(Args(actor, sample.Verb, sample.Prep, rule.Loc, extra: sample.Extra));
                (narrativeNames[witness], narrativeNames[first], narrativeNames[second]) = namesBeforeConversion;
                string expected = rows[rule.Loc + sample.Suffix].Replace("=actor=", name).Replace("=direct=", "{{r|裂角}}")
                    .Replace("=indirect=", "{{Y|玻璃}}").Replace("=direction=", sample.Extra == null ? "" : "（在西边）")
                    .Replace("=conversion=", "磨成了");
                Check(result == (baseline.Source, chinese ? expected : baseline.Text, 'm', baseline.Dialog, baseline.Popup,
                    baseline.Good, baseline.Bad, baseline.Expectation), "Wrong two-object output or flags " + rule.Loc + ": " + result.Text);
                record(rule.Loc, rule.Name, "verified", result.Text);
            }
        }
        var feedSelf = Render(Args(player, "feed", "to", "LOC-004119", indirect: player));
        var apply = Render(Args(witness, "apply", "to", "LOC-004119", indirect: player, dialog: true));
        var stored = Render(Args(player, "put", "in", "LOC-003566"));
        if (chinese)
        {
            Check(feedSelf.Text == "你把{{r|裂角}}喂给了自己。" && apply.Text == "{{G|旅人}}给你用上了{{r|裂角}}。"
                && stored.Text == "你把{{r|裂角}}放进了{{Y|玻璃}}。", "Wrong self, player-target, or container variant.");
            var strip = Render(Args(player, "strip", "into", "LOC-003457"));
            var spin = Render(Args(player, "spin", "into", "LOC-003457"));
            Check(strip.Text == "你把{{r|裂角}}拉成了{{Y|玻璃}}。" + StatusMark && spin.Text == "你用{{r|裂角}}纺出了{{Y|玻璃}}。" + StatusMark,
                "The other original manufacturing verbs did not select the right strings.");
            var relative = Render(Args(witness, "put", "上", "LOC-003566", extra: "to their west"));
            Check(relative.Text == "{{G|旅人}}把{{r|裂角}}放在了{{Y|玻璃}}上（在西边）。",
                "Wrong relative container direction or localized preposition: " + relative.Text);
        }
        Check(apply.Dialog && apply.Popup, "Original dialog-to-popup behavior changed.");
        var unknown = Render(Args(player, "vitrify", "into", "LOC-003876"));
        Check(unknown.Text == Render(Args(player, "vitrify", "into")).Text, "A custom conversion lost its original fallback.");
        var conversionNames = (narrativeNames[witness], narrativeNames[first], narrativeNames[second]);
        var conversionHolder = witness.Physics.InInventory;
        try
        {
            narrativeNames[witness] = "{{C|研磨机〔本轮〕}}";
            narrativeNames[first] = "{{r|矿石〔第2轮〕}}";
            narrativeNames[second] = "{{G|机师〔第3轮〕}}";
            witness.Physics.InInventory = second;
            foreach (bool same in new[] { false, true })
            {
                var output = same ? first : second;
                var baseline = Render(Args(witness, "grind", "into", indirect: output));
                var actual = Render(Args(witness, "grind", "into", "LOC-003876", indirect: output));
                string expected = "{{G|机师}}的{{C|研磨机}}把{{r|矿石}}磨成了" + (same ? "{{r|矿石}}" : "{{G|机师}}") + "。";
                Check(actual == (baseline.Source, chinese ? expected : baseline.Text, baseline.Color, baseline.Dialog, baseline.Popup,
                    baseline.Good, baseline.Bad, baseline.Expectation), "The inventory converter lost a holder, object name or original output flags: " + actual.Text);
            }
        }
        finally
        {
            witness.Physics.InInventory = conversionHolder;
            (narrativeNames[witness], narrativeNames[first], narrativeNames[second]) = conversionNames;
        }
        Console.WriteLine("Archived inventory conversion: actual holder, both item names, their identity and English fallback.");
        Check(Render(Args(player, "use", "on", expectation: "external test")).Expectation == "external test",
            "An unrelated original expectation was consumed.");
        narrativeOutput.Clear();
        consumer.Invoke(null, Args(witness, "put", "in", "LOC-003566", visible: false));
        Check(narrativeOutput.Count == 0, "An invisible container action emitted a message.");
        var invalid = Blank<GameObject>();
        GC.SuppressFinalize(invalid);
        consumer.Invoke(null, Args(witness, "put", "in", "LOC-003566", direct: invalid));
        Check(narrativeOutput.Count == 0, "An invalid target emitted a localized message.");

        var expiry = AccessTools.Method(typeof(LatchedOnto), nameof(LatchedOnto.Expired));
        var release = AccessTools.Method(AccessTools.TypeByName(Namespace + "NarrativeLatchReleasePatch"), "Release");
        var offsetCalculator = AccessTools.Method(AccessTools.TypeByName(Namespace + "FixedNoticePatch"), "StockOffsets");
        var stock = PatchProcessor.GetOriginalInstructions(expiry);
        var routed = PatchProcessor.GetCurrentInstructions(expiry);
        var offsets = (int[])offsetCalculator.Invoke(null, new object[] { stock });
        var ownership = new[] { "&G", "The {{G|驯兽人}}'s {{R|机械爪}}", "&G", " releases", " you." };
        string owned = (string)release.Invoke(null, new object[] { ownership });
        Check(owned == (chinese ? "&G{{G|驯兽人}}的{{R|机械爪}}&G松开了你。" : string.Concat(ownership)),
            "The latch release lost the original weapon owner or color.");
        foreach (var row in releaseRules)
        {
            int index = Array.IndexOf(offsets, row.Offset);
            Check(expiry.MetadataToken == row.Caller && index >= 3 && routed[index - 3].Calls(release)
                && routed[index].operand is MethodInfo output && output.MetadataToken == row.Destination,
                "Wrong latch release output site: " + row.Loc);
        }
        string original = narrativeNames[second];
        narrativeNames[second] = "{{R|机械爪}}";
        narrativeNames[first] = "{{r|裂角}}";
        second.Physics._CurrentCell = new Cell();
        try
        {
            stepOutput.Clear();
            foreach (var row in releaseRules)
            {
                bool self = row.Loc == "LOC-002105";
                var held = self ? player : first;
                var effect = new LatchedOnto { Object = held, LatchedOnWeapon = second };
                if (!self)
                {
                    effect.Expired();
                    Check(stepOutput.Count == 0, "An unseen release emitted a message.");
                    visibleNarrationFixture = first;
                }
                effect.Expired();
                Check(stepOutput.Count == 1 && stepOutput[0].Channel == "log" && stepOutput[0].Flag,
                    "The original release branch changed channel, count, or capitalization.");
                string color = ColorCoding.ConsequentialColor(held, null);
                string text = stepOutput[0].Message;
                if (chinese)
                    Check(text == color + "{{R|机械爪}}" + color + "松开了" + (self ? "你" : "{{r|裂角}}" + color) + "。",
                        "Wrong released target or color markers: " + text);
                else
                    Check(text.Contains(" releases ") && text.EndsWith(self ? " you." : color + ".", StringComparison.Ordinal),
                        "The original English release string changed: " + text);
                Check(effect.LatchedOnWeapon == second, "The display patch changed the held weapon.");
                record(row.Loc, row.Name, "verified", text);
                stepOutput.Clear();
                visibleNarrationFixture = null;
            }
            second.Physics._CurrentCell = null;
            new LatchedOnto { Object = player, LatchedOnWeapon = second }.Expired();
            Check(stepOutput.Count == 0, "A missing release source emitted a message.");
        }
        finally
        {
            visibleNarrationFixture = null;
            second.Physics._CurrentCell = null;
            narrativeNames[second] = original;
            stepOutput.Clear();
        }
        Console.WriteLine($"Two-object narration: {rules.Length} original call sites, and {releaseRules.Length} latch releases.");
    }
}
