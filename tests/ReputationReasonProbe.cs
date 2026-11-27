using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using HarmonyLib;
using HistoryKit;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Qud.API;
using XRL;
using XRL.Core;
using XRL.Language;
using XRL.Rules;
using XRL.UI;
using XRL.World;
using XRL.World.AI;
using XRL.World.Encounters;
using XRL.World.Parts;
using XRL.World.Text;
using HallelujahJeff.QudZhWorkshopProbe;
using Strings = XRL.Language.Strings;

internal static partial class QuestPreviewProbe
{
    private sealed class LovedReputationFixture
    {
        internal GameObject Actor;
        internal Zone Zone;
        internal string Place;
        internal string Quality;
        internal string QualityQuery;
        internal int QualityDraws;
        internal int Achievements;
        internal readonly List<(string Text, string Mural, string Gospel)> Records = new();
    }

    private static LovedReputationFixture lovedReputation;

    private static bool FixtureLovedPlace(Zone Z, ref string __result)
    {
        Check(Z == lovedReputation.Zone, "The reputation chronicle used a different zone.");
        __result = lovedReputation.Place;
        return false;
    }

    private static bool FixtureLovedDomain(GameObject __instance, ref string __result)
    {
        if (__instance != lovedReputation.Actor)
            return true;
        __result = "might";
        return false;
    }

    private static void CaptureLovedQuality(string input, string __result)
    {
        if (input.EndsWith(".quality.!random>", StringComparison.Ordinal))
        {
            lovedReputation.QualityDraws++;
            lovedReputation.Quality = __result;
            lovedReputation.QualityQuery = input;
        }
    }

    private static bool CaptureLovedReputation(string text, string muralText, string gospelText, MuralCategory muralCategory, MuralWeight muralWeight)
    {
        Check(muralCategory == MuralCategory.BecomesLoved && muralWeight == MuralWeight.Medium, "The chronicle changed its original type or weight.");
        lovedReputation.Records.Add((text, muralText, gospelText));
        return false;
    }

    private static bool CaptureLovedAchievement()
    {
        lovedReputation.Achievements++;
        return false;
    }

    private static bool FixtureLovedEvent(GameObject __instance, string Event, ref bool __result)
    {
        if (__instance != lovedReputation.Actor || Event != "ReputationChanged")
            return true;
        __result = true;
        return false;
    }

    private static bool CaptureLovedEvent(GameObject __instance, Event E, ref bool __result)
    {
        if (__instance != lovedReputation.Actor || E.ID != "ReputationChanged")
            return true;
        ((TextBuilder)E.GetParameter("Message")).Append("{{Y|Authored reputation event text.}}");
        __result = true;
        return false;
    }

    private static void VerifyArchivedLovedReputation(bool chinese, string directory, XRLGame game)
    {
        if (chinese)
        {
            var stockPools = (JObject)HistoricSpice.root["elements"];
            var reviewedPools = (JObject)HistoricSpice.root["nativeTemplateReview"]["elements"];
            foreach (var pool in stockPools.Properties().Where(pool => pool.Value["quality"] is JArray))
                Check(reviewedPools[pool.Name]?["quality"] is JArray labels && labels.Count == ((JArray)pool.Value["quality"]).Count
                    && labels.All(label => HasChinese((string)label)), "The reviewed reputation quality pool changed the selectable positions: " + pool.Name);
        }
        var fixture = new Harmony("qudzh.verify.loved.reputation");
        void Hook(MethodBase method, string name) => fixture.Patch(method,
            prefix: new HarmonyMethod(typeof(QuestPreviewProbe), name) { priority = Priority.First });
        var zone = new Zone(8, 8) { ZoneID = "JoppaWorld.2.3.1.1.10" };
        var actor = CookbookObject("Reputation chronicler", chinese ? "行者" : "wanderer");
        actor.Physics = new Physics { ParentObject = actor, _CurrentCell = zone.GetCell(3, 3) };
        actor.GenderName = "neuter";
        actor.PronounSetName = "";
        var faction = new Faction("Reputation chronicle fixture", DisplayName: chinese ? "{{Y|谷地行会}}" : "{{Y|Vale Guild}}") { FormatWithArticle = !chinese };
        var rep = new Reputation();
        var factions = AccessTools.DeclaredField(typeof(Factions), "FactionTable");
        var oldFactions = factions.GetValue(null);
        bool hadDomain = game.StringGameState.TryGetValue("ThePlayerMythDomain", out string domain);
        var prior = (game.Player._Body, game.PlayerReputation, Gender.Genders, PronounSet.DefaultPlayer, lastPopup);
        lovedReputation = new LovedReputationFixture { Actor = actor, Zone = zone, Place = chinese ? "{{W|谷地}}" : "the {{W|vale}}" };
        using var output = new StreamWriter(Path.Combine(directory, "harmony-archived-loved-reputation-" + (chinese ? "zh" : "en") + ".jsonl"));
        try
        {
            game.Player._Body = actor;
            game.PlayerReputation = rep;
            game.StringGameState["ThePlayerMythDomain"] = "might";
            factions.SetValue(null, new Dictionary<string, Faction> { [faction.Name] = faction });
            Gender.Genders = new XRL.Collections.StringMap<Gender> { ["neuter"] = new Gender("neuter") };
            PronounSet.DefaultPlayer = new PronounSet(_Subjective: "you", _Objective: "you", _PossessiveAdjective: "your");
            Hook(AccessTools.DeclaredMethod(typeof(Grammar), nameof(Grammar.GetProsaicZoneName)), nameof(FixtureLovedPlace));
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.GetMythicDomain)), nameof(FixtureLovedDomain));
            fixture.Patch(AccessTools.DeclaredMethod(typeof(HistoricStringExpander), nameof(HistoricStringExpander.ExpandString), new[] { typeof(string), typeof(Random) }),
                postfix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(CaptureLovedQuality)));
            Hook(AccessTools.DeclaredMethod(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment)), nameof(CaptureLovedReputation));
            Hook(AccessTools.DeclaredMethod(typeof(AchievementInfo), nameof(AchievementInfo.Unlock)), nameof(CaptureLovedAchievement));
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.HasRegisteredEvent), new[] { typeof(string) }), nameof(FixtureLovedEvent));
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.FireEvent), new[] { typeof(Event) }), nameof(CaptureLovedEvent));
            var change = AccessTools.DeclaredMethod(typeof(Reputation), nameof(Reputation.Modify), new[] {
                typeof(Faction), typeof(int), typeof(string), typeof(TextBuilder), typeof(string), typeof(bool), typeof(bool), typeof(bool), typeof(bool),
            });
            var code = PatchProcessor.GetCurrentInstructions(change);
            Check(code.Count(op => op.Calls(AccessTools.DeclaredMethod(typeof(ReputationNoticePatch), "LovedNotice"))) == 1
                && code.Count(op => op.Calls(AccessTools.DeclaredMethod(typeof(ReputationNoticePatch), "LovedHistory"))) == 2,
                "The original reputation accomplishment lost an archived display site.");

            using var notices = TextBuilder.Get();
            const string authored = "{{Y|Authored reputation event text.}}";
            rep.ReputationValues[faction.Name] = RuleSettings.REPUTATION_LOVED - 5;
            rep.Modify(faction, 10, PutMessage: notices);
            string factionName = faction.GetFormattedName();
            string place = Grammar.InitLowerIfArticle(lovedReputation.Place);
            string query = chinese ? "<spice.nativeTemplateReview.elements.might.quality.!random>" : "<spice.elements.might.quality.!random>";
            string middle = ", =name= stumbled upon a clan of " + factionName + " performing a secret ritual. Because of ";
            string obj = actor.GetPronounProvider().Objective;
            string end = ", they accepted " + obj + " into their fold and taught " + obj + " their secrets.";
            string story = "，=name=偶遇一群" + factionName + "在举行秘密仪式。因为";
            const string ending = "，他们接纳了=name=，并把族中的秘传传授给这位新成员。";
            var expected = chinese ? ("你在 " + factionName + " 中深受爱戴，他们把你当成自己人。",
                    "在" + place + "一带漫游时" + story + lovedReputation.Quality + ending,
                    "在" + place + "的荒野深处" + story + query + ending)
                : ("You became loved among " + factionName + " and were treated as one of their own.",
                    "While wandering around " + place + middle + actor.GetPronounProvider().PossessiveAdjective + " " + lovedReputation.Quality + end,
                    "Deep in the wilds of " + place + middle + Grammar.MakePossessive(actor.BaseDisplayNameStripped) + " " + query + end);
            var seen = lovedReputation.Records.Single();
            Check(seen == expected && lovedReputation.QualityDraws == 1 && lovedReputation.QualityQuery == query
                && !string.IsNullOrEmpty(lovedReputation.Quality) && (!chinese || HasChinese(lovedReputation.Quality))
                && lovedReputation.Achievements == 1 && faction.HasProperty("BecameLoved")
                && notices.ToString().EndsWith(authored, StringComparison.Ordinal) && rep.Get(faction) == RuleSettings.REPUTATION_LOVED + 5,
                "The original chronicle changed its text, single quality draw, added event, or standing: " + seen + " / " + lovedReputation.QualityQuery);
            output.WriteLine(JsonConvert.SerializeObject(new { test = "beloved", seen.Text, seen.Mural, seen.Gospel, quality = lovedReputation.Quality }));

            rep.ReputationValues[faction.Name] = RuleSettings.REPUTATION_LOVED - 5;
            lastPopup = null;
            placeOutput.Clear();
            rep.Modify(faction, 10);
            Check(lovedReputation.Records.Count == 1 && lovedReputation.QualityDraws == 1 && placeOutput.Count == 2
                && lastPopup == authored && placeOutput[1] == ("popup", authored), "The original authored event popup was altered or the accomplishment repeated.");
            output.WriteLine(JsonConvert.SerializeObject(new { test = "event-popup", shown = lastPopup }));
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            factions.SetValue(null, oldFactions);
            if (hadDomain) game.StringGameState["ThePlayerMythDomain"] = domain;
            else game.StringGameState.Remove("ThePlayerMythDomain");
            (game.Player._Body, game.PlayerReputation, Gender.Genders, PronounSet.DefaultPlayer, lastPopup) = prior;
            lovedReputation = null;
            placeOutput.Clear();
        }
        Console.WriteLine("Archived beloved reputation: actual transition, three chronicle frames, one draw and unchanged event popup.");
    }

    private const string DeedReasonTemplate =
        "You add the following entry into the {{K|Annals of Qud}}.\n\n\"On the =date.day= of =date.month=, "
        + "{{Y|=subject.basename|strip=}} became =positive.if:admired:despised= by =faction.formattedName= for =reason=.\"";

    private static void VerifyNativeReputationReasons(bool chinese, string nativeBase, string directory)
    {
        var table = AccessTools.Field(typeof(Factions), "FactionTable");
        var prior = (XRLCore.Core, HistoricStringExpander.nullHistory, Stat.Rnd, Stat.Rand, Stat.Rnd4, table.GetValue(null),
            Options.GivesRepShowsCurrentRep);
        var fixture = new Harmony("qud.zh.reputation-reason.probe");
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.Player = new GamePlayer();
        core.Game.PlayerReputation = new Reputation();
        var dimensions = new DimensionManager();
        dimensions.ExtraDimensions.Add(new ExtraDimension { Name = "The Realm of Viridian" });
        core.Game.ObjectGameState = new Dictionary<string, object> { ["DimensionManager"] = dimensions };
        var names = chinese
            ? XElement.Load(Path.Combine(nativeBase, "QudZhBase.Factions.xml")).Elements("faction")
                .Where(row => (string)row.Attribute("Name") is "Barathrumites" or "Entropic")
                .ToDictionary(row => (string)row.Attribute("Name"), row => (string)row.Attribute("DisplayName"))
            : new Dictionary<string, string> { ["Barathrumites"] = "Barathrumites", ["Entropic"] = "Entropic" };
        var faction = new Faction("Barathrumites", DisplayName: names["Barathrumites"]) { FormatWithArticle = true };
        var entropic = new Faction("Entropic", DisplayName: names["Entropic"]);
        var member = new GameObject { Render = new Render { DisplayName = chinese ? "旅人" : "traveler" } };
        GC.SuppressFinalize(member);
        member.SetBlueprint(new GameObjectBlueprint { Name = "ReasonFixture", Tags = new Dictionary<string, string>() });
        member.Brain = new Brain { ParentObject = member };
        var rep = new GivesRep { ParentObject = member };
        var deed = PatchProcessor.GetOriginalInstructions(AccessTools.DeclaredMethod(typeof(FactionDeed), nameof(FactionDeed.HandleEvent),
            new[] { typeof(InventoryActionEvent) }));
        var council = PatchProcessor.GetCurrentInstructions(AccessTools.DeclaredMethod(typeof(SpindleNegotiation), nameof(SpindleNegotiation.FireEvent),
            new[] { typeof(Event) }));
        var hate = AccessTools.DeclaredMethod(typeof(GenerateFriendOrFoe), nameof(GenerateFriendOrFoe.getHateReason));
        Check(deed.Any(op => op.LoadsConstant(DeedReasonTemplate)) && deed.Any(op => op.Calls(hate))
            && deed.Any(op => op.Calls(AccessTools.DeclaredMethod(typeof(GenerateFriendOrFoe), nameof(GenerateFriendOrFoe.getLikeReason))))
            && council.Any(op => op.Calls(hate))
            && council.Any(op => op.Calls(AccessTools.DeclaredMethod(typeof(GenerateFriendOrFoe_HEB), nameof(GenerateFriendOrFoe_HEB.getHateReason))))
            && council.Any(op => op.Calls(AccessTools.DeclaredMethod(typeof(SpindleCouncilDisplayPatch), nameof(SpindleCouncilDisplayPatch.Join)))),
            "A reputation reason did not reach the original deed or council text path.");
        try
        {
            XRLCore.Core = core;
            table.SetValue(null, new Dictionary<string, Faction> { [faction.Name] = faction, [entropic.Name] = entropic });
            Options.GivesRepShowsCurrentRep = false;
            fixture.Patch(AccessTools.DeclaredMethod(typeof(HistoricStringExpander), "InternalExpandQuery"),
                transpiler: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(TraceCampfireSpiceChoices)));
            using var output = new StreamWriter(Path.Combine(directory, "harmony-reputation-reasons-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (string group in new[] { "default", "HEB" })
            {
                bool isEntropic = group == "HEB";
                if (isEntropic)
                    member.Brain.SetFactionMembership(entropic.Name, 100);
                Check(member.BelongsToFaction(entropic.Name) == isEntropic, "Wrong reputation reason family in the creature fixture.");
                foreach (string status in new[] { "friend", "dislike", "hate" })
                {
                    bool positive = status == "friend";
                    string family = positive ? "likeReasons" : "hateReasons";
                    string pool = $"friendOrFoe.{group}.{family}";
                    var stock = (JArray)HistoricSpice.root["friendOrFoe"][group][family];
                    for (int index = 0; index < stock.Count; index++)
                    for (int seed = 0; seed < 8; seed++)
                    {
                        Stat.Rnd = new Random(seed);
                        Stat.Rand = new Random(seed + 17);
                        Stat.Rnd4 = new Random(seed + 31);
                        var history = new History(0, new Random(seed + 41));
                        core.Game.sultanHistory = HistoricStringExpander.nullHistory = history;
                        campfireDirectedDraws = new Dictionary<string, int> { [pool] = index };
                        campfireSpicePicks.Clear();
                        member.Brain.FactionFeelings.Clear();
                        rep.relatedFactions.Clear();
                        rep.relatedFactions.Add(new FriendorFoe(faction.Name, status, null));
                        Check(rep.FillInRelatedFactions(1, Initial: true) == 1, "The stock creature reason count changed.");
                        var relation = rep.relatedFactions.Single();
                        int feeling = member.Brain.FactionFeelings[faction.Name];
                        Check(relation.faction == faction.Name && relation.status == status
                            && feeling == (positive ? 100 : status == "dislike" ? -50 : -100),
                            "The stock reason generation changed faction, status or feeling.");
                        using var description = TextBuilder.Get();
                        rep.AppendReputationDescription(description);
                        string look = description.ToString();
                        Check(look.Contains(relation.reason) && look.Contains("{{C|"), "The selected reason was lost from the creature description: " + look);
                        string popup = isEntropic ? "" : Strings._T("FactionDeed Popup Message", DeedReasonTemplate)
                            .SetSubject(member).SetObject(member).SetArgument("date", 930).SetArgument("positive", positive)
                            .SetArgument("faction", faction).SetArgument("reason", relation.reason).ToString();
                        string accusation = positive ? "" : SpindleCouncilDisplayPatch.Join(new[] {
                            "You yell, 'I cannot believe {{C|", faction.GetFormattedName(), "}} don't despise {{C|",
                            "{{Y|" + (chinese ? "邻人" : "neighbors") + "}}", "}} for ", relation.reason, ".'",
                        }, "Accuse");
                        output.WriteLine(JsonConvert.SerializeObject(new
                        {
                            pool, index, seed, status, feeling, look, popup, accusation, reason = relation.reason,
                            world = Stat.Rnd.Next(), choice = Stat.Rand.Next(), history = Stat.Rnd4.Next(), text = history.r.Next(),
                            picks = campfireSpicePicks.Select(pick => new { path = pick.Path, raw = pick.Raw }),
                        }));
                    }
                }
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            campfireDirectedDraws = null;
            campfireSpicePicks.Clear();
            (XRLCore.Core, HistoricStringExpander.nullHistory, Stat.Rnd, Stat.Rand, Stat.Rnd4) =
                (prior.Item1, prior.Item2, prior.Item3, prior.Item4, prior.Item5);
            table.SetValue(null, prior.Item6);
            Options.GivesRepShowsCurrentRep = prior.Item7;
        }
        Console.WriteLine("Reputation reasons: stock creature generation and description, native deed and council frames, and paired spice draws.");
    }
}
