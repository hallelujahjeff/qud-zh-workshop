using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml;
using System.Xml.Linq;
using HarmonyLib;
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
using XRL.World.Parts;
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
            var cell = new Cell();
            cell.Objects.Add(target);
            foreach (bool multi in new[] { false, true })
            {
                if (multi)
                    cell.Objects.Add(other);
                narrativeOutput.Clear();
                stareAttacks = new List<GameObject>();
                int affected = Persuasion_MenacingStare.ApplyStare(player, cell, "1d8", 0);
                var output = narrativeOutput.Single();
                string expected = chinese
                    ? (multi ? "你恶狠狠地盯着{{r|裂角}}、{{Y|玻璃}}。" : "你恶狠狠地盯着{{r|裂角}}。")
                    : "You stare at " + Grammar.MakeAndList(cell.Objects, DefiniteArticles: true, Serial: true, Reflexive: true) + " menacingly.";
                Check(output.Text == expected && affected == 1 && stareAttacks.SequenceEqual(cell.Objects),
                    "Menacing Stare changed the display, target order, or result count: " + output.Text + " / " + expected);
                record(multi ? "LOC-005418" : "LOC-005420", "Persuasion_MenacingStare.ApplyStare", "original target selection", output.Text);
            }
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
                if (site == "LOC-003452" || site == "LOC-004355" || site == "LOC-004360" || site == "LOC-005418" || site == "LOC-005477")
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
                    "LOC-005320" => "on the head", "LOC-006073" => "but don't seem to retain any of it", _ => "{{Y|藻类炖菜}}",
                };
                var original = Render(Args(subject, verb, prep, extra, visible: true, objectOverride: targetOverride, popup: true));
                var output = Render(Args(subject, verb, prep, extra, row.Loc, visible: true,
                    objectOverride: targetOverride, popup: true, payload: payload));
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
                    .Replace("=target=", subject == targetOverride ? "自己" : "{{r|裂角}}")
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
            var away = Render(Args(player, "rocket jump", "at", site: "LOC-005556"));
            var set = Render(Args(player, "lay", site: "LOC-004926"));
            var reflect = Render(Args(player, "reflect", site: "LOC-005900"));
            if (chinese)
                Check(away.Text == "你借助火箭助推跃向{{r|裂角}}！" && set.Text == "你布设了{{r|裂角}}。" + StatusMark
                    && reflect.Text == "你反射了{{r|裂角}}！" + StatusMark, "A dynamic explicit target did not select its stock verb.");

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
                    : row.Loc == "LOC-004355" || row.Loc == "LOC-004360" || row.Loc == "LOC-005418" ? encodeName : encode);
            VerifyActorNarration(chinese, auditDirectory, rows, actorRules, player, witness, target, EncodeSite, router, productsPatch);
            VerifyPeripheralNarration(chinese, target, Record);
            foreach (var row in dualRules)
                VerifyRoute(row, encode);
            var releases = ((int Caller, int Destination, int Offset, string Name, string Loc)[])
                AccessTools.Field(rulesType, "ReleaseRules").GetValue(null);
            VerifyDualNarration(chinese, rows, dualRules, releases, player, witness, target, other, EncodeSite, Record);
            VerifyContainerStorage(chinese, player, target, other, Record);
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
                "LOC-004458" => "the mutation {{C|双头}}",
                "LOC-004477" => "a terrible double entendre about the Spindle",
                "LOC-004916" => "the skill {{W|敲头}}",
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
                "LOC-004360" => listArgs[2], "LOC-005418" => detail, _ => null,
            };
            string template = rows[rule.Loc + suffix];
            var original = Render(Args(witness, verb, extra, "m", true, null, popup: true));
            var actual = Render(Args(witness, verb, extra, "m", true, rule.Loc, payload, popup: true));
            string expected = "{{m|" + template.Replace("=actor=", "{{G|旅人}}").Replace("=detail=", detail)
                .Replace("=detail2=", detail2).Replace("=direction=", rule.Loc == "LOC-005568" ? "向东北" : "") + "}}";
            Check(actual == (original.Source, chinese ? expected : original.Text, original.Color, original.Dialog,
                original.Popup, original.Good, original.Bad, original.Expectation),
                "Wrong DidX output or flags " + rule.Loc + ": " + actual.Text);
            Record(rule.Loc, rule.Name, "verified", actual.Text);
        }
        var attack = Render(Args(player, "switch", "to aggressive stance", null, false, "LOC-004853", popup: true));
        Check(attack.Text == (chinese ? "你切换到进攻架势。" : "You switch to aggressive stance.")
            && attack.Source == player && attack.Popup && attack.Good == player && attack.Bad == effectSource,
            "Wrong stance popup or output options: " + attack.Text);
        var think = Render(Args(player, "enable", "thinking out loud", null, false, "LOC-002499"));
        Check(think.Text == (chinese ? "你开启了自言自语。" : "You enable thinking out loud."),
            "Wrong original thinking-out-loud branch: " + think.Text);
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

    private static void VerifyPeripheralNarration(bool chinese, GameObject target, Action<string, string, string, string> record)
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
            foreach (var sample in new[]
            {
                ("=subject.T= =verb:fall= apart.", "{{r|裂角}}散架了。"),
                ("=subject.T= =verb:dehydrate= and =verb:crumble= apart.", "{{r|裂角}}脱水干枯，碎裂开来。"),
                ("Custom part broke.", "Custom part broke."), ("", ""), (null, null),
            })
            {
                var part = new FallsApart { _ParentObject = target, TurnsLeft = 2, Duration = "1", Message = sample.Item1 };
                narrativeDeaths.Clear();
                part.TurnTick(0, 1);
                Check(narrativeDeaths.Count == 0 && part.TurnsLeft == 1, "The original expiration timing changed.");
                part.TurnTick(0, 1);
                string expected = chinese && sample.Item1 != null && Strings.TryGetString(FallsContext, sample.Item1, out _)
                    ? sample.Item2 : sample.Item1;
                Check(narrativeDeaths.SequenceEqual(new[] { (target, expected, (string)null) }) && part.Message == sample.Item1,
                    "Wrong expiration text, actor, or preserved configuration: " + narrativeDeaths.FirstOrDefault().Message);
                record("LOC-013305", "XRL.World.Parts.FallsApart::TurnTick", "verified", expected ?? "");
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
                var result = Render(Args(actor, sample.Verb, sample.Prep, rule.Loc, extra: sample.Extra));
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
