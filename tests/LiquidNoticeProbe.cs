using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Xml.Linq;
using ConsoleLib.Console;
using HarmonyLib;
using HistoryKit;
using Qud.API;
using XRL;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Core;
using XRL.Liquids;
using XRL.Liquids.Parts;
using XRL.Language;
using XRL.Rules;
using XRL.UI;
using XRL.World;
using XRL.World.Capabilities;
using XRL.World.Effects;
using XRL.World.Parts;
using XRL.World.Text;
using LiquidSoupSpawner = XRL.Liquids.Parts.SoupSludgeSpawner;

internal static partial class QuestPreviewProbe
{
    private static void VerifySludgeCatalysisDisplay(bool chinese)
    {
        GameObject Body(string name, out SoupSludge sludge)
        {
            var item = CookbookObject("Fixture Soup Sludge", name);
            item.GenderName = "neuter";
            sludge = new SoupSludge { ParentObject = item, MaxAdjectives = 0 };
            item.AddPart(sludge, DoRegistration: false);
            return item;
        }
        string Name(GameObject item, bool sort = false)
            => GetDisplayNameEvent.GetFor(item, item.Render.DisplayName, AsIfKnown: true, ForSort: sort, WithoutTitles: true);
        var ordinary = Body("uncatalyzed", out var part);
        part.CatalyzeName();
        Check(Name(ordinary) == "uncatalyzed", "An empty catalyst changed the original name.");
        foreach (var (count, display) in new[] {
            (1, "一相软泥"), (2, "二相软泥"), (6, "六相软泥"), (20, "二十相软泥"), (21, "多相软泥"),
        })
        {
            part.ComponentLiquids = Enumerable.Range(0, count).Select(i => "liquid" + i).ToList();
            part.CatalyzeName();
            string raw = SoupSludge.GetPrefix(count) + "sludge";
            Check(ordinary.Render.DisplayName == raw && Name(ordinary, sort: true) == raw
                && Name(ordinary) == (chinese ? display + StatusMark : raw),
                "The common sludge name changed its component count, storage or fallback: " + Name(ordinary));
        }

        var named = Body("{{Y|Monosludge}} Keeper", out var namedSludge);
        named.SetIntProperty("ProperNoun", 1);
        var roles = new SocialRoles { ParentObject = named };
        roles.AddRole("Warden of Monosludge");
        roles.AddRole("Monosludge grows in =pronouns.possessive= pool");
        roles.AddRole("Custom river keeper");
        named.AddPart(roles, DoRegistration: false);
        foreach (var (count, stock, display) in new[] { (2, "Disludge", "二相软泥"), (3, "Trisludge", "三相软泥") })
        {
            namedSludge.ComponentLiquids = Enumerable.Range(0, count).Select(i => "liquid" + i).ToList();
            namedSludge.CatalyzeName();
            string raw = "{{Y|" + stock + "}} Keeper";
            string localized = "{{Y|" + display + "}} Keeper" + StatusMark;
            string roleTemplate = stock + " grows in =pronouns.possessive= pool";
            Check(named.Render.DisplayName == raw && Name(named, sort: true) == raw
                && Name(named) == (chinese ? localized : raw)
                && roles.RoleList.SequenceEqual(new[] { "Custom river keeper", roleTemplate, "Warden of " + stock }),
                "The original catalysis lost the retained proper name, roles or colors: " + Name(named));
            foreach (bool sort in new[] { false, true })
            {
                var show = new GetDisplayNameEvent { Object = named, Visible = true, ForSort = sort, NoColor = sort };
                show.DB.Reset();
                roles.HandleEvent(show);
                bool projected = chinese && !sort;
                string role1 = "Warden of " + (projected ? display + StatusMark : stock);
                string role2 = GameText.VariableReplace(projected ? display + " grows in =pronouns.possessive= pool" + StatusMark
                    : roleTemplate, named, (GameObject)null, sort);
                Check(show.DB.Titles.SequenceEqual(new[] { "Custom river keeper", role2, role1 }),
                    "A catalyzed role used the wrong span, pronoun order or sort value: " + string.Join(" / ", show.DB.Titles));
            }
        }
        named.Render.DisplayName = "Named by player after catalysis";
        Check(Name(named) == "Named by player after catalysis", "The catalysis display overwrote a subsequent rename.");
        Console.WriteLine("Catalyzed names: original empty, common and successive proper-name branches, roles, pronouns and sort values.");
    }
    private static void VerifyLiquidSurfaceAdjectives(bool chinese)
    {
        var registry = AccessTools.Field(typeof(LiquidVolume), "_Liquids");
        object before = registry.GetValue(null);
        var liquids = new StringMap<BaseLiquid>();
        void Add(string id, string name, string smear, string modifier, string color)
        {
            var blueprint = Blank<LiquidBlueprint>();
            blueprint.DisplayName = blueprint.StainedName = name;
            blueprint.SmearedName = smear;
            blueprint.SmearedAdjective = modifier;
            blueprint.Colors = color;
            liquids[id] = new BaseLiquid { ID = id, Blueprint = blueprint };
        }
        Add("water", "{{B|water}}", "{{B|wet}}", "{{Y|dilute}}", "B");
        Add("warmstatic", "{{Y|warm static}}", "{{Y|entropic}}", "{{Y|entropic}}", "Y");
        Add("oil", "{{K|oil}}", "{{K|oily}}", "{{K|oily}}", "K");
        Add("acid", chinese ? "{{G|酸}}" : "{{G|acid}}", chinese ? "{{G|覆酸}}" : "{{G|acid-covered}}", "{{G|acidic}}", "G");
        try
        {
            registry.SetValue(null, liquids);
            LiquidVolume Surface(string first, string second = null, string third = null)
            {
                var patch = new LiquidVolume { Volume = 2, Primary = first, Secondary = second };
                foreach (string id in new[] { first, second, third })
                    if (id != null)
                        patch.ComponentLiquids[id] = id == first ? 500 : 250;
                return patch;
            }
            foreach (var (volume, smear, stain) in new[] {
                (Surface(null), "沾着液体的", "带污渍的"),
                (Surface("water"), "{{B|湿漉漉的}}", "沾有{{B|水}}污渍的"),
                (Surface("water", "warmstatic"), "{{Y|熵化的}}、{{B|湿漉漉的}}", "沾有{{B|水}}和{{Y|温暖的静电}}污渍的"),
                (Surface("water", "warmstatic", "oil"), "{{Y|熵化的}}、{{K|油腻的}}、{{B|湿漉漉的}}",
                    "沾有{{B|水}}和{{Y|温暖的静电}}污渍的"),
                (Surface("acid", "oil"), "{{K|油腻的}}、{{G|覆酸}}", "沾有{{G|酸}}和{{K|油}}污渍的"),
                (new LiquidVolume { _SmearedName = "{{R|custom smear}}", _SmearedColor = "R", _StainedName = "custom-stained", _StainedColor = "r" },
                    "{{R|custom smear}}", "custom-stained"),
            })
            {
                string oldSmear = volume.SmearedName;
                string oldStain = volume.StainedName;
                foreach (var (sort, visible, reference) in new[] {
                    (false, true, false), (true, true, false), (false, false, false), (false, true, true),
                })
                {
                    var display = new GetDisplayNameEvent { ForSort = sort, Visible = visible, Reference = reference };
                    display.DB.Reset();
                    display.AddBase("surface fixture");
                    volume.ProcessSmear(display);
                    volume.ProcessStain(display);
                    bool shown = visible && !reference;
                    string smearText = chinese && !sort ? smear : oldSmear;
                    string stainText = chinese && !sort ? stain : oldStain;
                    Check((shown ? display.DB.TryGetValue(smearText, out int smearOrder) && smearOrder == -525
                            && display.DB.TryGetValue(stainText, out int stainOrder) && stainOrder == -520
                            && display.DB.ColorPriority == 22 && display.DB.Color == volume.SmearedColor
                            : display.DB.Count == 1 && display.DB.Color == null)
                        && volume.SmearedName == oldSmear && volume.StainedName == oldStain,
                        "A surface adjective changed its original ordering, visibility, color or cached words: "
                        + string.Join(" / ", display.DB.Keys));
                }
            }
        }
        finally
        {
            registry.SetValue(null, before);
        }
        Console.WriteLine("Liquid surfaces: native zero through three components, mixed-language terms, colors, reference and sort gates.");
    }
    private static GameObject liquidSaveActor;
    private static GameObject liquidPellet;
    private static int liquidSaveAttempts;
    private static bool liquidSaveSuccess = true;
    private static List<string> liquidMotion;
    private static int liquidLogsAtParticle;
    private static int liquidPelletsUsed;
    private static string liquidContainerPrompt;
    private static string containerPickerTitle;
    private static string frozenLiquidReason;
    private static bool acceptDrinkEffect;
    private static List<string> drinkEffects;
    private static List<(int Damage, string Attributes)> dischargeDamage;
    private static List<string> dischargeText;
    private const string PreserveResult = "FixturePreservedIngredient";
    private static GameObject preserveSample;
    private static (string Blueprint, int Count, bool Silent) preserveTaken;
    private static int preserveDisposals;
    private static GameObject millReplacement;
    private static string millTransform;
    private static GameObject processingStackPiece;
    private static GameObject butcherLoot;
    private static List<string> butcherOperations;
    private static List<(string Text, string Mural, string Gospel)> sludgeChronicles;
    private static JournalMapNote sludgeLandmark;
    private static int sludgeDomainReads;

    private static bool SelectSludgeLandmark(ref JournalMapNote __result)
    {
        __result = sludgeLandmark;
        return false;
    }

    private static bool SelectSludgeDomain(ref string __result)
    {
        sludgeDomainReads++;
        __result = "might";
        return false;
    }

    private static bool CaptureSludgeChronicle(string text, string muralText, string gospelText, string aggregateWith,
        string category, MuralCategory muralCategory, MuralWeight muralWeight, string secretId, long time, bool revealed)
    {
        Check(stepOutput.Count == 0 && aggregateWith == null && category == "general" && secretId == null
            && muralCategory == MuralCategory.HasInspiringExperience && muralWeight == MuralWeight.Medium && time == -1 && revealed,
            "Sludge history changed its original ordering or journal options.");
        sludgeChronicles.Add((text, muralText, gospelText));
        return false;
    }

    private static void VerifySludgeChronicle(bool chinese, SoupSludge sludge, string liquid)
    {
        var harmony = new Harmony("hallelujahjeff.qud.zh.sludge.chronicle.fixture");
        void Prefix(Type type, string method, string adapter) => harmony.Patch(AccessTools.DeclaredMethod(type, method),
            prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), adapter)) { priority = Priority.First });
        try
        {
            Prefix(typeof(JournalAPI), nameof(JournalAPI.GetLandmarkNearestPlayer), nameof(SelectSludgeLandmark));
            Prefix(typeof(GameObject), nameof(GameObject.GetMythicDomain), nameof(SelectSludgeDomain));
            Prefix(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment), nameof(CaptureSludgeChronicle));
            sludgeChronicles = new List<(string, string, string)>();
            sludgeLandmark = new JournalMapNote { Text = "Bethesda Susa", Category = "Historic Sites" };
            string name = The.Player.BaseDisplayNameStripped;
            const string quality = "<spice.elements.might.quality.!random>";
            int lastCount = 1;
            foreach (int count in new[] { 4, 5, 6 })
            {
                for (int i = lastCount; i < count; i++)
                    sludge.ComponentLiquids.Add("fixture" + i);
                lastCount = count;
                if (count == 6)
                    sludgeLandmark.Category = "Named Locations";
                stepOutput.Clear();
                sludgeChronicles.Clear();
                sludgeDomainReads = 0;
                sludge.CatalyzeMessage(liquid, "the {{Y|old sludge}}");
                bool noteworthy = count >= 5;
                Check(stepOutput.Count == 1 && sludgeChronicles.Count == (noteworthy ? 1 : 0)
                    && sludgeDomainReads == (noteworthy ? 1 : 0), "Wrong sludge history threshold, logs or domain draws.");
                if (!noteworthy)
                    continue;
                string place = chinese && count == 5 ? "拜塞斯达·苏萨" : sludgeLandmark.Text;
                string stockPrefix = SoupSludge.GetPrefix(count);
                string stockNoun = Grammar.A(stockPrefix + "sludge");
                var expected = chinese
                    ? ($"你目睹了一只由{count}种液体组成的软泥怪形成，这一幕极为罕见。" + StatusMark,
                        $"=player.name:stripped=有幸目睹了一只由{count}种液体组成的软泥怪形成。" + StatusMark,
                        $"在{place}深处，=player.name:stripped=偶遇一只正在举行秘密仪式的浓汤软泥。软泥见{name}有着{quality}，便向其传授了化作{count}组分形态的秘诀。" + StatusMark)
                    : ("You witnessed the rare formation of " + stockNoun + ".",
                        "=name= was blessed to witness the rare formation of " + stockNoun + ".",
                        $"Deep in {place}, =name= stumbled on a soup sludge performing a secret ritual. Because of "
                        + $"{Grammar.MakePossessive(name)} {quality}, the sludge taught {name} the secret to becoming {Grammar.A(stockPrefix)}.");
                Check(sludgeChronicles.Single() == expected, "Wrong sludge chronicle, mural or gospel: " + sludgeChronicles.Single());
            }
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
            sludgeChronicles = null;
            sludgeLandmark = null;
        }
        Console.WriteLine("Sludge chronicle: original trigger at five components, journal before log, named landmark, deferred player and spice, and English fallback.");
    }

    private static void VerifySludgeGospelVocabulary()
    {
        var patch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.SludgeCatalyzeNoticePatch");
        var gospel = AccessTools.DeclaredMethod(patch, "Gospel");
        var history = new History(0, new Random(71));
        var snapshot = history.GetNewEntity(0).GetCurrentSnapshot();
        snapshot.properties["name"] = "苇旅者";
        snapshot.properties["objectPronoun"] = "him";
        var previous = XRLCore.Core;
        var core = Blank<XRLCore>();
        var player = new GameObject { Render = new Render { DisplayName = "{{Y|苇旅者}}" }, GenderName = "neuter" };
        GC.SuppressFinalize(player);
        player.SetBlueprint(new GameObjectBlueprint { Name = "Fixture traveler" });
        core.Game = Blank<XRLGame>();
        core.Game.Player = new GamePlayer { _Body = player };
        XRLCore.Core = core;
        try
        {
            var sludge = new SoupSludge { ComponentLiquids = { "a", "b", "c", "d", "e" } };
            var witnessed = AccessTools.DeclaredMethod(patch, "Witnessed");
            string mural = (string)witnessed.Invoke(null, new object[] { "=name= was blessed to witness ", "a pentasludge", ".", sludge });
            Check(HistoricStringExpander.ExpandString(mural) == "苇旅者有幸目睹了一只由5种液体组成的软泥怪形成。" + StatusMark,
                "Sludge mural did not render the player name: " + mural);
            foreach (var domain in ((Newtonsoft.Json.Linq.JObject)HistoricSpice.root["elements"]).Properties())
            {
                var parts = new string[11];
                parts[5] = domain.Name;
                parts[7] = "苇旅者";
                string deferred = (string)gospel.Invoke(null, new object[] { parts, sludge,
                    new JournalMapNote { Text = "红岩", Category = "Named Locations" } });
                string query = "<spice.nativeTemplateReview.elements." + domain.Name + ".quality.!random>";
                Check(deferred.Contains(query), "Sludge gospel did not find the reviewed pool for " + domain.Name + ": " + deferred);
                foreach (int seed in new[] { 1, 11, 42 })
                {
                    string rendered = HistoricStringExpander.ExpandString(deferred, snapshot, history, Random: new Random(seed));
                    const string start = "软泥见苇旅者有着";
                    int qualityAt = rendered.IndexOf(start, StringComparison.Ordinal) + start.Length;
                    int end = rendered.IndexOf("，便向其", StringComparison.Ordinal);
                    Check(rendered.StartsWith("在红岩深处，苇旅者偶遇", StringComparison.Ordinal) && qualityAt >= start.Length
                        && end > qualityAt && !rendered.Contains('=') && !rendered.Contains("<undefined")
                        && !rendered[qualityAt..end].Any(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z'),
                        "Sludge gospel did not render the player or a Chinese quality for " + domain.Name + ": " + rendered);
                }
            }
        }
        finally
        {
            XRLCore.Core = previous;
        }
        Console.WriteLine("Sludge history: the mural and gospel rendered the player name, with Chinese quality draws for all stock domains.");
    }

    private static bool DeclineLiquidContainer(string Message, ref DialogResult __result)
    {
        liquidContainerPrompt = Message;
        __result = DialogResult.No;
        return false;
    }

    private static bool CaptureContainerPicker(string Title, PickItem.PickItemDialogStyle Style, ref GameObject __result)
    {
        Check(Style == PickItem.PickItemDialogStyle.GetItemDialog, "The stock container picker style changed.");
        containerPickerTitle = Title;
        __result = null;
        return false;
    }

    private static bool FixtureArcVisibility(GameObject __instance, ref bool __result)
    {
        __result = __instance.Render.Visible;
        return false;
    }

    private static bool FixtureNoCellVisibility(ref bool __result)
    {
        __result = false;
        return false;
    }

    private static bool CaptureArcDamage(int Amount, string Attributes, ref bool __result)
    {
        dischargeDamage.Add((Amount, Attributes));
        __result = false;
        return false;
    }

    private static void CaptureArcDisplay(string __result) => dischargeText.Add(__result);

    private static bool FixturePreserveSample(string Blueprint, ref GameObject __result)
    {
        if (Blueprint != PreserveResult)
            return true;
        __result = preserveSample;
        return false;
    }

    private static bool CapturePreserveResult(string Blueprint, int Number, bool Silent, ref int __result)
    {
        preserveTaken = (Blueprint, Number, Silent);
        __result = Number;
        return false;
    }

    private static bool CapturePreserveDisposal()
    {
        preserveDisposals++;
        return false;
    }

    private static bool CaptureMillReplacement(string NewObject, ref GameObject __result)
    {
        millTransform = NewObject;
        __result = millReplacement;
        return false;
    }

    private static bool CaptureProcessingStackSplit(Stacker __instance, ref GameObject __result)
    {
        if (__instance.StackCount <= 1 || processingStackPiece == null)
            return true;
        __instance.StackCount--;
        __result = processingStackPiece;
        return false;
    }

    private static bool CaptureButcherLoot(GameObject Object, bool Silent, ref bool __result)
    {
        if (Object != butcherLoot)
            return true;
        Check(Silent, "Implant recovery changed the original inventory take mode.");
        butcherOperations.Add("take");
        __result = true;
        return false;
    }

    private static bool CaptureButcherEnergy(int Amount, string Type, ref bool __result)
    {
        Check(Amount == 1000 && Type == "Skill", "Implant recovery changed the original energy request.");
        butcherOperations.Add("energy");
        __result = true;
        return false;
    }

    private static bool CaptureButcherBlood(bool SelfSplatter)
    {
        Check(!SelfSplatter, "Implant recovery changed the original blood splatter request.");
        butcherOperations.Add("splatter");
        return false;
    }

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.MakeSave), new[] { typeof(string), typeof(int), typeof(GameObject),
        typeof(string), typeof(string), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(GameObject) })]
    private static class LiquidSaveProbe
    {
        private static bool Prefix(GameObject __instance, ref bool __result)
        {
            if (__instance != liquidSaveActor)
                return true;
            liquidSaveAttempts++;
            __result = liquidSaveSuccess;
            return false;
        }
    }

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.Obliterate))]
    private static class LiquidPelletDisposalProbe
    {
        private static bool Prefix(GameObject __instance, ref bool __result)
        {
            if (__instance != liquidPellet)
                return true;
            liquidPelletsUsed++;
            __result = true;
            return false;
        }
    }

    private static void VerifyLiquidNotices(bool chinese, XRLCore core, string stock, string workshop)
    {
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        var text = AccessTools.TypeByName(ns + "LiquidNoticeText");
        if (text == null)
            return;
        MethodInfo Method(string owner, string name) => AccessTools.Method(AccessTools.TypeByName(ns + owner), name);
        var lookup = AccessTools.Method(text, "Lookup");
        var fizzle = Method("DesalinationResultNoticePatch", "Fizzle");
        var convert = Method("DesalinationResultNoticePatch", "ConvertResult");
        var drop = Method("DesalinationDropNoticePatch", "Present");
        var glitch = Method("GlitchTransformationNoticePatch", "Present");
        void Bound(MethodBase owner, MethodInfo handler, int count)
        {
            Check(PatchProcessor.GetCurrentInstructions(owner).Count(op => op.Calls(handler)) == count,
                "Liquid display did not bind: " + owner.DeclaringType + "." + owner.Name + " / " + handler.Name);
        }
        var prone = new[] { typeof(BaseLiquidPart.ObjectGoingProneEvent).MakeByRefType() };
        foreach (Type source in new[] { typeof(DiseaseOnGoingProne), typeof(PoisonOnGoingProne), typeof(RustOnGoingProne) })
            Bound(AccessTools.Method(source, "ObjectGoingProne", prone), lookup, 1);
        Bound(AccessTools.Method(typeof(LiquidSoupSpawner), nameof(LiquidSoupSpawner.ProcessTurns)), lookup, 3);
        Bound(AccessTools.Method(typeof(LiquidProximityFrenzies), nameof(LiquidProximityFrenzies.TriggerEffect)), lookup, 1);
        Bound(AccessTools.Method(typeof(TongueOnEat), nameof(TongueOnEat.FireEvent), new[] { typeof(Event) }), lookup, 1);
        Bound(AccessTools.Method(typeof(BrainBrineOnDrink), nameof(BrainBrineOnDrink.Drank)), Method("BrainBrineNoticePatch", "Taste"), 1);
        Bound(AccessTools.Method(typeof(CloningBehaviors), nameof(CloningBehaviors.Drank)), lookup, 1);
        Bound(AccessTools.Method(typeof(WaterHydration), nameof(WaterHydration.Drank)), lookup, 2);
        var purify = AccessTools.Method(typeof(DesalinationPellet), nameof(DesalinationPellet.PurifyLiquid));
        Bound(purify, fizzle, 2);
        Bound(purify, convert, 1);
        Bound(AccessTools.Method(typeof(DesalinationPellet), nameof(DesalinationPellet.HandleEvent), new[] { typeof(InventoryActionEvent) }), drop, 1);
        Bound(AccessTools.Method(typeof(Transmutation), nameof(Transmutation.TransmuteObject)), glitch, 1);
        var warmZone = Method("WarmStaticZoneNoticePatch", "Present");
        var warmJournal = Method("WarmStaticZoneNoticePatch", "Accomplishment");
        var pour = AccessTools.Method(typeof(GlitchOnPour), nameof(GlitchOnPour.PourIntoCell));
        var pourOriginal = PatchProcessor.GetOriginalInstructions(pour);
        var glitchObject = AccessTools.Method(typeof(BaseGlitchPart), nameof(BaseGlitchPart.GlitchObject));
        var glitchZone = AccessTools.Method(typeof(BaseGlitchPart), nameof(BaseGlitchPart.GlitchZone));
        var wishTransmute = AccessTools.DeclaredMethod(typeof(BaseGlitchPart), nameof(BaseGlitchPart.WishTransmute));
        var transmuteObject = AccessTools.DeclaredMethod(typeof(Transmutation), nameof(Transmutation.TransmuteObject));
        var glitchVolume = Method("GlitchLiquidNoticePatch", "Present");
        Bound(pour, warmZone, 1);
        Bound(pour, warmJournal, 2);
        var poured = PatchProcessor.GetCurrentInstructions(pour);
        foreach (string configured in new[] { nameof(GlitchOnPour.AccomplishmentObject), nameof(GlitchOnPour.AccomplishmentZone) })
        {
            var source = AccessTools.Field(typeof(GlitchOnPour), configured);
            int site = poured.FindIndex(op => op.LoadsField(source));
            Check(site >= 0 && poured[site + 1].Calls(warmJournal) && poured.Skip(site + 2).Take(12).Any(op =>
                op.operand is MethodInfo call && call.DeclaringType == typeof(JournalAPI) && call.Name == nameof(JournalAPI.AddAccomplishment)),
                "Warm static accomplishment lost the original journal destination.");
        }
        Bound(AccessTools.Method(typeof(BaseGlitchPart), nameof(BaseGlitchPart.GlitchLiquidComponents)), glitchVolume, 2);
        int objectCall = pourOriginal.FindIndex(op => op.Calls(glitchObject));
        Check(objectCall > 0 && pourOriginal[objectCall - 1].LoadsField(AccessTools.Field(typeof(GlitchOnPour), nameof(GlitchOnPour.MessageObject)))
            && PatchProcessor.GetOriginalInstructions(glitchZone).Any(op => op.Calls(glitchObject)),
            "The original pour object and zone routes no longer share transmutation notices.");
        var wishGlitch = PatchProcessor.GetCurrentInstructions(wishTransmute);
        int wishCall = wishGlitch.FindIndex(op => op.Calls(glitchObject));
        Check(wishCall > 0 && wishGlitch[wishCall - 1].LoadsConstant("=subject.T= =verb:glitch= into =object.an=.")
            && PatchProcessor.GetCurrentInstructions(glitchObject).Any(op => op.Calls(transmuteObject)),
            "The original warm-player wish missed the shared localized transmutation path.");

        var registry = AccessTools.Field(typeof(LiquidVolume), "_Liquids");
        var previousRegistry = registry.GetValue(null);
        var priorPlayer = core.Game.Player;
        var priorZone = core.Game.ZoneManager;
        var priorRandom = Stat.Rnd;
        var priorGender = Gender.DefaultNeuter;
        var zone = new Zone(80, 25) { ZoneID = "JoppaWorld.10.10.1.1.10" };
        var liquids = new StringMap<BaseLiquid>();
        BaseLiquid Liquid(string id, string label)
        {
            var blueprint = Blank<LiquidBlueprint>();
            blueprint.DisplayName = label;
            blueprint.Adjective = label;
            blueprint.Colors = id == "blood" ? "rR" : "bB";
            var liquid = new BaseLiquid { ID = id, Blueprint = blueprint };
            liquids[id] = liquid;
            return liquid;
        }
        var water = Liquid("water", chinese ? "{{B|淡水}}" : "{{B|water}}");
        Liquid("salt", chinese ? "盐水" : "salt water");
        var blood = Liquid("blood", chinese ? "{{r|血}}" : "{{r|blood}}");
        var soup = Liquid("soup", chinese ? "原生汤" : "primordial soup");
        var tea = Liquid("tea", chinese ? "茶色咸水" : "brown brine");
        var flux = Liquid("neutronflux", chinese ? "中子流" : "neutron flux");
        tea.Blueprint.ConversionProducts = new StringMap<int> { ["water"] = 1 };
        registry.SetValue(null, liquids);
        core.Game.ZoneManager = new ZoneManager();
        GameObject Fixture(string name, int x = 4, int y = 4)
        {
            var obj = new GameObject { Render = new Render { DisplayName = name, Visible = true }, PronounSetName = "" };
            GC.SuppressFinalize(obj);
            obj.SetBlueprint(new GameObjectBlueprint { Name = name });
            obj.Physics = new Physics { ParentObject = obj, _CurrentCell = zone.GetCell(x, y) };
            return obj;
        }
        var actor = Fixture(chinese ? "旅人" : "traveler");
        var container = Fixture(chinese ? "{{C|水囊}}" : "waterskin", y: 2);
        var target = Fixture(chinese ? "{{G|软泥怪}}" : "sludge");
        core.Game.Player = new GamePlayer { _Body = actor };
        Gender.DefaultNeuter = Gender.Genders["neuter"];
        LiquidVolume Volume(BaseLiquid liquid, int drams, int capacity = 600)
            => new LiquidVolume { ParentObject = container, Volume = drams, MaxVolume = capacity, Primary = liquid.ID,
                ComponentLiquids = { [liquid.ID] = 1000 } };

        try
        {
            VerifyLiquidDrinking(chinese, target, Volume(water, 12), Volume(water, 12));
            VerifyDrinkMessages(chinese, stock, workshop, actor, target, container);
            VerifyLiquidPresentation(chinese, actor, Fixture(chinese ? "水罐" : "jug"), Volume(water, 12));
            VerifyContainerPrompts(chinese, actor, Fixture(chinese ? "{{Y|水罐}}〔本轮〕" : "{{Y|jug}}"),
                Fixture(chinese ? "{{C|薄片}}〔本轮〕" : "{{C|sliver}}"));
            VerifyFluxContainment(chinese, actor, Fixture(chinese ? "{{C|磁约束容器}}〔本轮〕" : "{{C|magnetic containment vessel}}"),
                Fixture(chinese ? "{{Y|水囊}}〔本轮〕" : "{{Y|waterskin}}"), target, Volume(flux, 1));
            VerifyPreservePresentation(chinese, actor, name => Fixture(name));
            VerifyDischargePresentation(chinese, Fixture(chinese ? "{{G|线圈}}〔本轮〕" : "{{G|coil}}", 3, 4),
                Fixture(chinese ? "{{W|卫兵}}〔本轮〕" : "{{W|guard}}", 4, 4));
            var mixedStain = Volume(blood, 3);
            mixedStain.Secondary = water.ID;
            mixedStain.ComponentLiquids[blood.ID] = 700;
            mixedStain.ComponentLiquids[water.ID] = 300;
            VerifyLiquidEffectPanels(chinese, Fixture(chinese ? "布袍" : "robe"), Volume(water, 1), Volume(blood, 3), mixedStain);
            VerifyLiquidContact(chinese, actor, Volume(blood, 250, -1), blood);
            VerifyLiquidMovement(chinese, stock, workshop, actor, target, Fixture(chinese ? "浅滩" : "puddle"), liquids);
            VerifyLiquidFreeze(chinese, stock, workshop, Fixture(chinese ? "{{G|液滴}}〔本轮〕" : "{{G|puddle}}"), liquids);
            VerifyLavaSludgeCooling(chinese, Fixture(chinese ? "{{R|熔岩软泥怪}}〔本轮〕" : "{{R|lava sludge}}"));
            VerifySoupNotices(chinese, core, zone, container, target, soup, blood, Volume(soup, 600, -1), lookup);
            VerifySludgeReaction(chinese, target, water, Volume(water, 600, -1));
            VerifyPelletNotices(chinese, actor, Fixture(chinese ? "淡化丸" : "pellet"), container,
                Volume(liquids["salt"], 12), Volume(liquids["salt"], 2), Volume(tea, 12), drop);
            VerifyWarmEffectWishes(chinese, actor, target);
            foreach (var (raw, localized) in new[] {
                ("=subject.T= =verb:glitch= into =object.an=.", "一阵闪烁，变成了"),
                ("=subject.T= =verb:故障闪烁= 成了 =object.an=。", "一阵闪烁，变成了"),
                ("=subject.name=一阵闪烁，变成了=object.name=。", "一阵闪烁，变成了"),
                ("=subject.Does:were= transmuted into =object.a.name=.", "变成了"),
                ("=subject.Does:是= 转化为 =object.a.name=。", "变成了"),
            })
            {
                string transformed = (string)glitch.Invoke(null, new object[] { "stock frame", raw, container, target });
                Check(transformed == (chinese ? "{{C|水囊}}" + localized + "{{G|软泥怪}}。" + StatusMark : "stock frame"),
                    "Transmutation lost its color, subject, result, or English fallback: " + transformed);
            }
            foreach (string raw in new[] { "The space around you starts to glitch.", "你周围的空间开始故障。", "custom zone text" })
            {
                string display = (string)warmZone.Invoke(null, new object[] { raw });
                Check(display == (chinese && raw != "custom zone text" ? "你周围的空间开始错乱。" + StatusMark : raw),
                    "Warm static zone text lost its native fallback: " + display);
            }
            foreach (var (raw, expected) in new[] {
                ("You poured the raw entropy of the universe onto things and caused them to glitch into other things.", "你把宇宙的原始熵倒在物件上，使它们异变成了别的东西。"),
                ("你把宇宙的原始熵倒在了物件上，使它们故障成了其他物件。", "你把宇宙的原始熵倒在物件上，使它们异变成了别的东西。"),
                ("You poured the raw entropy of the universe on the ground and caused the space around you to glitch.", "你把宇宙的原始熵倒在地上，使周围的空间开始错乱。"),
                ("你把宇宙的原始熵倒在地上，使你周围的空间开始故障。", "你把宇宙的原始熵倒在地上，使周围的空间开始错乱。"),
            })
                Check((string)warmJournal.Invoke(null, new object[] { raw }) == (chinese ? expected + StatusMark : raw),
                    "Warm static produced the wrong accomplishment: " + raw);
            Check((string)warmJournal.Invoke(null, new object[] { "Custom accomplishment" }) == "Custom accomplishment",
                "An unrelated accomplishment was translated.");
            foreach (bool closed in new[] { false, true })
            {
                string display = (string)glitchVolume.Invoke(null, new object[] { "stock liquid line", container, closed });
                string expected = "{{C|水囊}}" + (closed ? "里的混合液开始异变。" : "开始异变。");
                Check(display == (chinese ? expected + StatusMark : "stock liquid line"),
                    "The glitch lost its open or closed container label and color: " + display);
            }
            Check((string)glitch.Invoke(null, new object[] { "custom frame", "Custom =subject.T=", container, target }) == "custom frame",
                "A custom transmutation was localized as a stock glitch.");
            VerifyLiquidFrenzy(chinese, container, target);
        }
        finally
        {
            liquidSaveActor = null;
            liquidPellet = null;
            core.Game.Player = priorPlayer;
            core.Game.ZoneManager = priorZone;
            Stat.Rnd = priorRandom;
            Gender.DefaultNeuter = priorGender;
            registry.SetValue(null, previousRegistry);
        }
        System.Console.WriteLine("Liquid notices: pure and mixed drinking, stock contact and soup events, pellet volume and conversion, and shared glitch names.");
    }

    private sealed class WarmFixtureEffect : Effect, ITierInitialized
    {
        public WarmFixtureEffect() => DisplayName = warmFixtureName;
        public void Initialize(int Tier) => warmFixtureTier = Tier;
    }

    private static string warmFixtureName;
    private static int warmFixtureTier;
    private static int warmFixtureAttempts;
    private static GameObject warmFixtureTarget;
    private static Effect warmFixtureRandomEffect;
    private static List<(GameObject Receiver, string Message, GameObject Object, string Color, bool FromDialog)> warmFixtureOutput;

    private static Effect WarmRandomEffect(GameObject target, int tier, bool emit, bool fromDialog)
    {
        Check(target == The.Player && tier == 0 && emit && !fromDialog, "Warm effect changed the original application request.");
        return warmFixtureRandomEffect;
    }

    private static bool WarmApplyEffect(GameObject target, Effect effect, GameObject source)
    {
        Check(source == null && effect is WarmFixtureEffect, "The named warm effect changed its original source.");
        warmFixtureAttempts++;
        return target == warmFixtureTarget;
    }

    private static void CaptureWarmWish(GameObject receiver, string message, GameObject obj, string color, bool fromDialog)
        => warmFixtureOutput.Add((receiver, message, obj, color, fromDialog));

    private static IEnumerable<CodeInstruction> CaptureWarmWishCalls(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var op in instructions)
        {
            if (op.operand is MethodInfo call)
            {
                string adapter = call.Name switch
                {
                    nameof(BaseGlitchPart.ApplyRandomEffectTo) => nameof(WarmRandomEffect),
                    nameof(GameObject.ApplyEffect) => nameof(WarmApplyEffect),
                    nameof(GameObject.EmitMessage) => nameof(CaptureWarmWish),
                    _ => null,
                };
                if (adapter != null)
                {
                    op.opcode = OpCodes.Call;
                    op.operand = EndingFixture(adapter);
                }
            }
            yield return op;
        }
    }

    private static void VerifyWarmEffectWishes(bool chinese, GameObject player, GameObject target)
    {
        var randomEffects = AccessTools.Field(typeof(Effect), "_RandomEffects");
        var oldEffects = randomEffects.GetValue(null);
        var oldInventory = player.Inventory;
        var fixture = new Harmony("hallelujahjeff.qud.zh.warm-effect-wish.fixture");
        try
        {
            foreach (string method in new[] { nameof(BaseGlitchPart.WishWarmEffect), nameof(BaseGlitchPart.WishWarmEffectSpec) })
                fixture.Patch(AccessTools.DeclaredMethod(typeof(BaseGlitchPart), method),
                    transpiler: new HarmonyMethod(EndingFixture(nameof(CaptureWarmWishCalls))) { priority = Priority.Last });
            warmFixtureName = chinese ? "{{R|测试效果}}〔本轮〕" : "{{R|fixture effect}}";
            AccessTools.Field(typeof(Zone), "_NewTier").SetValue(player.CurrentZone, 4);
            player.Inventory = new Inventory { ParentObject = player };
            player.Inventory.Objects.Add(target);
            randomEffects.SetValue(null, new List<Type> { typeof(WarmFixtureEffect) });
            warmFixtureOutput = new();
            warmFixtureRandomEffect = new WarmFixtureEffect();
            BaseGlitchPart.WishWarmEffect();
            warmFixtureRandomEffect = null;
            BaseGlitchPart.WishWarmEffect();
            BaseGlitchPart.WishWarmEffectSpec("UnknownEffect259");
            Check(warmFixtureOutput.Count == 2, "An unknown warm effect added a message.");
            warmFixtureAttempts = 0;
            warmFixtureTarget = target;
            BaseGlitchPart.WishWarmEffectSpec(nameof(WarmFixtureEffect));
            Check(warmFixtureAttempts == 2 && warmFixtureTier == 4, "The named warm effect changed target order or tier initialization.");
            warmFixtureAttempts = 0;
            warmFixtureTarget = null;
            BaseGlitchPart.WishWarmEffectSpec(nameof(WarmFixtureEffect));
            Check(warmFixtureAttempts == 10, "The named warm effect changed its original retry limit.");
            string[] expected = chinese ? new[] { "已对你施加「测试效果」。", "未能对你施加效果。",
                "已对{{G|软泥怪}}施加「测试效果」。", "找不到可以施加「测试效果」的目标。" }
                : new[] { "fixture effect applied to " + player.DisplayNameOnlyDirectAndStripped + ".",
                    " applied to " + player.DisplayNameOnlyDirectAndStripped + ".", "fixture effect applied to " + target.DisplayNameOnlyDirectAndStripped + ".",
                    "No valid targets for fixture effect." };
            Check(warmFixtureOutput.SequenceEqual(expected.Select(text => (player, chinese ? text + StatusMark : text, (GameObject)null, "K", false))),
                "Warm effect wishes changed message order, actors, effect name, color or failure branch: " + string.Join(" | ", warmFixtureOutput));
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            randomEffects.SetValue(null, oldEffects);
            player.Inventory = oldInventory;
        }
        Console.WriteLine("Warm wishes: random success and failure, named retries and original shared player transmutation.");
    }

    private static readonly List<(string Channel, string Text)> fluxText = new();
    private static readonly List<int> fluxChargeChecks = new();
    private static ActivePartStatus fluxPower;
    private static DialogResult fluxAnswer;

    private static bool FluxPower(IActivePart __instance, bool UseCharge, int MultipleCharge, ref ActivePartStatus __result)
    {
        if (__instance is not NeutronFluxContainment)
            return true;
        Check(!UseCharge, "A containment preview consumed power.");
        fluxChargeChecks.Add(MultipleCharge);
        __result = fluxPower;
        return false;
    }

    private static void FluxPopup(string text, string title, string sound, bool copy, bool capitalize, bool dim, bool log,
        Genkit.Location2D location) => fluxText.Add(("popup", text));

    private static DialogResult FluxQuestion(string text, string sound, bool escape, DialogResult defaultResult, Action<DialogResult> callback)
    {
        Check(sound == "Sounds/UI/ui_notification" && escape && defaultResult == DialogResult.Yes && callback == null,
            "The stock neutron flux confirmation options changed.");
        fluxText.Add(("question", text));
        return fluxAnswer;
    }

    private static bool FluxFailure(GameObject actor, string text)
    {
        if (actor.IsPlayer())
            fluxText.Add(("failure", text));
        return false;
    }

    private static void FluxInterrupt(string cause, Cell cell, GameObject obj, bool threat)
        => fluxText.Add(("interrupt", cause));

    private static IEnumerable<CodeInstruction> CaptureFluxOutputs(IEnumerable<CodeInstruction> instructions)
    {
        var sinks = new Dictionary<MethodInfo, MethodInfo> {
            [AccessTools.Method(typeof(Popup), nameof(Popup.Show))] = EndingFixture(nameof(FluxPopup)),
            [AccessTools.Method(typeof(Popup), nameof(Popup.ShowYesNo))] = EndingFixture(nameof(FluxQuestion)),
            [AccessTools.Method(typeof(GameObject), nameof(GameObject.Fail), new[] { typeof(string) })] = EndingFixture(nameof(FluxFailure)),
            [AccessTools.Method(typeof(AutoAct), nameof(AutoAct.Interrupt), new[] { typeof(string), typeof(Cell), typeof(GameObject), typeof(bool) })]
                = EndingFixture(nameof(FluxInterrupt)),
        };
        foreach (var op in instructions)
        {
            if (op.operand is MethodInfo method && sinks.TryGetValue(method, out var replacement))
            {
                op.opcode = OpCodes.Call;
                op.operand = replacement;
            }
            yield return op;
        }
    }

    private static void VerifyFluxContainment(bool chinese, GameObject player, GameObject container, GameObject destination,
        GameObject bystander, LiquidVolume liquid)
    {
        var fixture = new Harmony("qud.zh.probe.flux.containment");
        var containerPart = new NeutronFluxContainment { ParentObject = container };
        try
        {
            fixture.Patch(AccessTools.DeclaredMethod(typeof(IActivePart), nameof(IActivePart.GetActivePartStatus)),
                prefix: new HarmonyMethod(EndingFixture(nameof(FluxPower))));
            foreach (Type type in new[] { typeof(NeutronFluxPourExplodesEvent), typeof(BeginTakeActionEvent) })
                fixture.Patch(AccessTools.DeclaredMethod(typeof(NeutronFluxContainment), nameof(NeutronFluxContainment.HandleEvent), new[] { type }),
                    transpiler: new HarmonyMethod(EndingFixture(nameof(CaptureFluxOutputs))) { priority = Priority.Last });
            void Reset()
            {
                fluxText.Clear();
                fluxChargeChecks.Clear();
            }
            void Text(string channel, string zh, string en)
                => Check(fluxText.Count == 1 && fluxText[0] == (channel, chinese ? zh + StatusMark : en),
                    "Unexpected neutron flux display: " + string.Join(" / ", fluxText));
            NeutronFluxPourExplodesEvent Pour(bool into, GameObject actor, bool prospective = true) =>
                new NeutronFluxPourExplodesEvent { PouredFrom = into ? destination : container, PouredTo = into ? container : destination,
                    PouredBy = actor, Prospective = prospective };

            foreach (var (power, zhStatus) in new[] { (ActivePartStatus.EMP, "{{W|因电磁脉冲停机}}"),
                (ActivePartStatus.Unpowered, "{{K|未供能}}"), (ActivePartStatus.ProcessInputMissing, "{{K|无燃料}}"),
                (ActivePartStatus.ProcessInputInvalid, "{{g|因燃料受污染停机}}"), (ActivePartStatus.SwitchedOff, "{{K|已关闭}}"),
                (ActivePartStatus.Booting, "{{b|仍在预热}}"), (ActivePartStatus.Broken, "{{r|无法运作}}") })
            foreach (bool into in new[] { true, false })
            {
                Reset();
                fluxPower = power;
                var e = Pour(into, player);
                Check(!containerPart.HandleEvent(e) && e.Interrupt && fluxChargeChecks.SequenceEqual(new[] { 1, 1 }),
                    "An inoperative vessel changed the original pour cancellation or power reads.");
                Text("failure", "{{C|磁约束容器}}" + zhStatus + (into ? "，无法向其中倒入液体。" : "，无法从中倒出液体。"),
                    container.Does("are") + " " + containerPart.GetStatusPhrase(power) + (into ? " and cannot be poured into." : " and cannot be poured from."));
            }

            foreach (bool accept in new[] { false, true })
            {
                Reset();
                fluxPower = ActivePartStatus.Operational;
                fluxAnswer = accept ? DialogResult.Yes : DialogResult.No;
                var e = Pour(false, player);
                Check(containerPart.HandleEvent(e) == accept && e.Interrupt != accept && fluxChargeChecks.SequenceEqual(new[] { 1 }),
                    "Pour confirmation changed the original cancel or continue result.");
                Text("question", "{{Y|水囊}}内没有磁约束装置。仍要倒入吗？", "There's no magnetic containment inside " + destination.t() + ". Pour anyway?");
            }
            Reset();
            var silentPour = Pour(false, bystander);
            Check(!containerPart.HandleEvent(silentPour) && !silentPour.Interrupt && fluxText.Count == 0,
                "The non-player pour emitted the player's confirmation.");
            Reset();
            Check(!containerPart.HandleEvent(Pour(true, player, false)) && fluxText.Count == 0,
                "A powered destination did not retain its actual pour protection.");

            container.LiquidVolume = liquid;
            liquid.ParentObject = container;
            container.AddPart(container.Physics, DoRegistration: false);
            container.Physics.InInventory = player;
            Check(container.GetObjectContext() == player && liquid.ContainsLiquid("neutronflux"),
                "The warning fixture is not carrying a vessel containing neutron flux.");
            fluxPower = ActivePartStatus.Unpowered;
            containerPart.LastStatus = ActivePartStatus.Operational;
            string enAlarm = container.Does("beep") + " loudly and " + container.GetVerb("flash") + " a warning glyph.";
            const string zhAlarm = "{{C|磁约束容器}}发出响亮的警报声，警示符号开始闪烁。";
            Reset();
            Check(containerPart.HandleEvent(new BeginTakeActionEvent { Object = player }) && fluxChargeChecks.SequenceEqual(new[] { 2 })
                && fluxText.Count == 2 && fluxText.Last() == ("interrupt", null),
                "The normal warning changed its original charge margin, popup order or interruption: "
                + string.Join(" / ", fluxChargeChecks) + "; " + string.Join(" / ", fluxText));
            fluxText.RemoveAt(1);
            Text("popup", zhAlarm, enAlarm);
            foreach (bool stop in new[] { true, false })
            {
                Reset();
                fluxAnswer = stop ? DialogResult.Yes : DialogResult.No;
                var travel = new BeginTakeActionEvent { Object = player, Traveling = true };
                Check(containerPart.HandleEvent(travel) != stop && travel.TravelMessagesSuppressed && fluxChargeChecks.SequenceEqual(new[] { 102 }),
                    "Travel confirmation changed the original power margin or travel flags.");
                Text("question", zhAlarm + "你要停止旅行吗？", enAlarm + " Do you want to stop travelling?");
                Reset();
                Check(containerPart.HandleEvent(travel) && fluxText.Count == 0, "A suppressed travel warning repeated.");
            }
            Reset();
            containerPart.LastStatus = ActivePartStatus.Unpowered;
            Check(containerPart.HandleEvent(new BeginTakeActionEvent { Object = player }) && fluxText.Count == 0 && fluxChargeChecks.Count == 0,
                "A vessel that was already unpowered generated a new warning.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            fluxText.Clear();
            fluxChargeChecks.Clear();
        }
        Console.WriteLine("Neutron flux: stock pour refusals, power labels, unsuitable containers, walk interrupter and world travel confirmation passed.");
    }

    private static void VerifyLiquidPresentation(bool chinese, GameObject actor, GameObject container, LiquidVolume volume)
    {
        volume.ParentObject = container;
        container.AddPart(volume, DoRegistration: false);
        volume.NamePreposition = volume.UnknownNamePreposition = "of";
        string Display(int cutoff = int.MaxValue, bool noColor = false, bool reference = false)
            => GetDisplayNameEvent.GetFor(container, (chinese ? "水罐" : "jug"), cutoff, AsIfKnown: true,
                NoColor: noColor, Reference: reference);
        foreach (var (sealed_, visible, seal, amount) in new[] {
            (false, false, false, false), (false, true, false, true),
            (true, true, false, false), (true, true, true, false),
            (true, true, false, true), (true, true, true, true),
            (true, false, true, false), (true, false, false, false),
        })
        {
            volume.Sealed = sealed_;
            volume.ShowSeal = seal;
            volume.LiquidVisibleWhenSealed = visible;
            string display = Display(amount ? int.MaxValue : 1040);
            bool show = !sealed_ || visible;
            Check(display.Contains(chinese ? "淡水" : "water") == show
                && display.Contains(chinese ? "装有" : "of ") == show
                && display.Contains(chinese ? "特拉姆" : "dram") == amount
                && display.Contains(chinese ? "{{c|已密封}}" : "{{c|sealed}}") == seal
                && display.Contains(StatusMark) == (chinese && (seal || show))
                && volume.Volume == 12 && volume.Sealed == sealed_, "Wrong liquid, amount or seal display: " + display);
        }
        volume.NamePreposition = volume.UnknownNamePreposition = null;
        volume.Sealed = volume.ShowSeal = volume.LiquidVisibleWhenSealed = true;
        string tag = Display();
        Check(tag.Contains(chinese ? "淡水" : "water") && tag.Contains(chinese ? "{{c|已密封}}" : "{{c|sealed}}")
            && tag.Contains("{{y|[") && (!chinese || !tag.Contains("装有")) && tag.Contains(StatusMark) == chinese,
            "The original liquid tag was replaced with a phrase: " + tag);
        string plain = Display(noColor: true);
        Check(!plain.Contains("{{") && plain.Contains(chinese ? "已密封" : "sealed")
            && !Display(reference: true).Contains(chinese ? "淡水" : "water"),
            "The original reference or no-color option was lost: " + plain);
        volume.Volume = 0;
        foreach (bool noColor in new[] { false, true })
        {
            foreach (var (sealed_, visible, seal, expectedEmpty) in new[] {
                (true, true, true, true), (true, true, false, true),
                (true, false, true, false), (false, false, false, true),
            })
            {
                volume.Sealed = sealed_;
                volume.LiquidVisibleWhenSealed = visible;
                volume.ShowSeal = seal;
                string empty = Display(noColor: noColor);
                Check(empty.Contains(chinese ? "空" : "empty") == expectedEmpty
                    && empty.Contains(chinese ? "已密封" : "sealed") == seal
                    && empty.Contains(StatusMark) == chinese && empty.Contains("{{") != noColor,
                    "Wrong original empty or sealed tag: " + empty);
            }
        }
        volume.Volume = 12;
        volume.Sealed = false;
        foreach (bool noColor in new[] { false, true })
        {
            foreach (var (collect, matches) in new[] { ("water", true), ("blood", false) })
            {
                volume.AutoCollectLiquidType = collect;
                string display = Display(noColor: noColor);
                string action = chinese ? "自动收集" : "auto-collecting";
                int actionIndex = display.IndexOf(action, StringComparison.Ordinal);
                Check(actionIndex >= 0 && (matches == !display[actionIndex..].Contains(chinese ? "淡水" : "water")),
                    "Wrong original auto-collecting tag branch: " + display);
            }
        }
        volume.AutoCollectLiquidType = null;
        var harmony = new Harmony("hallelujahjeff.qud.zh.liquid-store.fixture");
        var confirm = AccessTools.Method(typeof(Popup), nameof(Popup.ShowYesNo));
        var capture = AccessTools.Method(typeof(QuestPreviewProbe), nameof(DeclineLiquidContainer));
        harmony.Patch(confirm, prefix: new HarmonyMethod(capture));
        try
        {
            var part = new Container { ParentObject = container };
            foreach (var (preposition, location) in new[] { ("in", "里面"), ("on", "上面") })
            {
                liquidContainerPrompt = null;
                part.Preposition = preposition;
                part.AttemptOpen(actor);
                Check(liquidContainerPrompt == (chinese ? location + "没有物品。要放点东西吗？" + StatusMark
                    : "There's nothing " + preposition + " that. Would you like to store an item?"),
                    "The original empty-container prompt lost its location: " + liquidContainerPrompt);
            }
        }
        finally
        {
            harmony.Unpatch(confirm, capture);
        }
        System.Console.WriteLine($"Liquid presentation: {(chinese ? "zh" : "en")} 24 stock naming, seal, auto-collection and storage scenarios.");
    }

    private static void VerifyContainerPrompts(bool chinese, GameObject actor, GameObject container, GameObject item)
    {
        var harmony = new Harmony("hallelujahjeff.qud.zh.container-prompts.fixture");
        void Prefix(MethodBase method, string name)
            => harmony.Patch(method, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), name)));
        var part = container.AddPart(new Container { ParentObject = container, OpenSound = "", CloseSound = "" }, DoRegistration: false);
        var storage = container.AddPart(new Inventory { ParentObject = container }, DoRegistration: false);
        bool addedInventory = actor.Inventory == null;
        var carried = actor.Inventory ?? actor.AddPart(new Inventory { ParentObject = actor }, DoRegistration: false);
        try
        {
            Prefix(AccessTools.Method(typeof(Popup), nameof(Popup.ShowYesNo)), nameof(DeclineLiquidContainer));
            Prefix(AccessTools.Method(typeof(Popup), nameof(Popup.ShowYesNoCancel)), nameof(DeclineLiquidContainer));
            Prefix(typeof(PickItem).GetMethods().Single(method => method.Name == nameof(PickItem.ShowPicker)
                && method.GetParameters()[1].ParameterType == typeof(bool).MakeByRefType()), nameof(CaptureContainerPicker));
            storage.Objects.Add(item);
            item.Physics._CurrentCell = null;
            item.Physics.InInventory = container;
            container.Physics.Owner = "Fixture owner";
            liquidContainerPrompt = containerPickerTitle = null;
            part.AttemptOpen(actor);
            Check(containerPickerTitle == null && liquidContainerPrompt == (chinese ? "这个容器不属于你。确定要打开吗？" + StatusMark
                : "That is not owned by you. Are you sure you want to open it?"), "Declining to open changed the ownership prompt or opened the picker.");

            container.Physics.Owner = null;
            foreach (var (position, zh, en) in new[] { ("in", "正在打开", "Opening"), ("on", "正在查看", "Examining") })
            {
                part.Preposition = position;
                liquidContainerPrompt = containerPickerTitle = null;
                part.AttemptOpen(actor);
                Check(liquidContainerPrompt == null && containerPickerTitle == "{{W|" + (chinese ? zh + "水罐" + StatusMark : en + " a jug") + "}}",
                    "Wrong title, article or color at the stock picker: " + containerPickerTitle);
            }

            container.Physics.Owner = "Fixture owner";
            container.SetIntProperty("DontWarnOnOpen", 1);
            liquidContainerPrompt = null;
            Check(!carried.FireEvent(Event.New("CommandTakeObject", "Object", item, "EnergyCost", 0))
                && item.InInventory == container && storage.Objects.Contains(item)
                && liquidContainerPrompt == (chinese ? "{{Y|水罐}}不属于你。确定要拿走{{C|薄片}}吗？" + StatusMark
                    : "You don't own " + container.t(DefaultDefiniteArticle: container.indicativeProximal)
                        + ". Are you sure you want to take " + item.t() + "?"),
                "Declining to take changed the original transfer, names or ownership prompt: " + liquidContainerPrompt);

            storage.Objects.Clear();
            item.Physics.InInventory = null;
            item.Physics.Owner = "Fixture owner";
            liquidContainerPrompt = null;
            Check(!carried.FireEvent(Event.New("PerformTake", "Object", item)) && item.InInventory == null
                && liquidContainerPrompt == (chinese ? "这件东西不属于你。确定要拿走吗？" + StatusMark
                    : "That is not owned by you. Are you sure you want to take it?"),
                "Declining to take a directly owned item changed the stock prompt or transfer.");
        }
        finally
        {
            if (addedInventory)
                actor.RemovePart(carried);
            harmony.UnpatchAll(harmony.Id);
            liquidContainerPrompt = containerPickerTitle = null;
        }
        Console.WriteLine("Container prompts: stock opening, examining, ownership denials, and unchanged inventory on decline.");
    }

    private static void VerifyDischargePresentation(bool chinese, GameObject source, GameObject target)
    {
        var harmony = new Harmony("hallelujahjeff.qud.zh.discharge.fixture");
        var take = typeof(GameObject).GetMethods().Single(method => method.Name == nameof(GameObject.TakeDamage)
            && method.GetParameters().Length == 23 && method.GetParameters()[0].ParameterType == typeof(int)
            && method.GetParameters()[1].ParameterType == typeof(string));
        var emit = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.EmitMessage),
            new[] { typeof(char), typeof(bool), typeof(bool), typeof(bool), typeof(GameObject), typeof(GameObject), typeof(string) });
        var collect = AccessTools.Method(typeof(QuestPreviewProbe), nameof(CaptureArcDisplay));
        var hooks = new[] {
            (AccessTools.Method(typeof(GameObject), nameof(GameObject.IsVisible)), nameof(FixtureArcVisibility)),
            (AccessTools.Method(typeof(Cell), "IsVisible", Type.EmptyTypes), nameof(FixtureNoCellVisibility)),
            (take, nameof(CaptureArcDamage)),
        };
        foreach (var (method, probe) in hooks)
            harmony.Patch(method, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), probe)));
        harmony.Patch(emit, postfix: new HarmonyMethod(collect));
        bool prior = Options.DrawArcs;
        try
        {
            Options.DrawArcs = false;
            foreach (var (live, fromVisible, toVisible, snapshot, initial, outputCount) in new[] {
                (true, true, true, false, 0, 1), (true, false, true, false, 0, 1),
                (true, true, false, false, 0, 1), (true, false, false, false, 0, 0),
                (false, true, true, true, 0, 1), (false, false, true, true, 0, 1),
                (false, true, false, true, 0, 1), (false, true, false, true, 1, 1),
                (false, false, true, true, 1, 1), (false, false, true, false, 0, 1),
                (false, false, true, false, 1, 1), (false, false, false, true, 0, 0),
            })
            {
                source.Render.Visible = fromVisible;
                target.Render.Visible = toVisible;
                dischargeDamage = new List<(int, string)>();
                dischargeText = new List<string>();
                int shown = initial;
                int result = source.Physics.ApplyDischarge(source.CurrentCell, target.CurrentCell, 1, ref shown, 5,
                    Target: target, Source: live ? source : null, SourceVisible: fromVisible,
                    SourceDesc: snapshot ? (chinese ? "a {{G|线圈}}〔本轮〕" : "a {{G|coil}}") : null,
                    SourceDirectionTowardTarget: snapshot ? "to the east" : null, Phase: target.GetPhase());
                Check(shown == initial + outputCount && result == shown
                    && dischargeDamage.SequenceEqual(new[] { (5, "Electric Shock") }) && dischargeText.Count == outputCount,
                    $"Arc {(live, fromVisible, toVisible, snapshot, initial)} shown={shown}, returned={result}, "
                    + $"expected outputs={outputCount}, damage={string.Join(",", dischargeDamage)}. " + string.Join(" / ", dischargeText));
                if (outputCount == 0)
                    continue;
                string line = dischargeText.Single();
                Check(chinese ? line.Contains("{{electrical|电弧}}") && line.EndsWith(StatusMark)
                    && !line.Contains("〔本轮〕") && !line.Contains("to the")
                    && (snapshot ? line.Contains("（朝东边）") : !line.Contains("（朝东边）"))
                    && line.Contains("卫兵") == toVisible && line.Contains("线圈") == fromVisible
                    : line.Contains("{{electrical|electrical arc}}") && !line.Contains(StatusMark),
                    "Wrong original arc message text, visibility, or snapshot direction: " + line);
            }
            System.Console.WriteLine($"Electrical arcs: {(chinese ? "zh" : "en")} 12 stock visibility, direction and damage request scenarios.");
        }
        finally
        {
            Options.DrawArcs = prior;
            dischargeText = null;
            dischargeDamage = null;
            foreach (var (method, probe) in hooks)
                harmony.Unpatch(method, AccessTools.Method(typeof(QuestPreviewProbe), probe));
            harmony.Unpatch(emit, collect);
        }
    }

    private static void VerifyPreservePresentation(bool chinese, GameObject actor, Func<string, GameObject> create)
    {
        var harmony = new Harmony("hallelujahjeff.qud.zh.preserve.fixture");
        var sample = AccessTools.Method(typeof(GameObject), nameof(GameObject.CreateSample), new[] { typeof(string) });
        var take = typeof(GameObject).GetMethods().Single(method => method.Name == nameof(GameObject.TakeObject)
            && method.ReturnType == typeof(int) && method.GetParameters()[0].ParameterType == typeof(string));
        var hooks = new[] {
            (sample, nameof(FixturePreserveSample)),
            (take, nameof(CapturePreserveResult)),
            (AccessTools.Method(typeof(GameObject), nameof(GameObject.Destroy)), nameof(CapturePreserveDisposal)),
            (AccessTools.Method(typeof(GameObject), nameof(GameObject.Obliterate)), nameof(CapturePreserveDisposal)),
            (AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.IsVisible), Type.EmptyTypes), nameof(FixtureArcVisibility)),
            (AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.ReplaceWith), new[] { typeof(string) }), nameof(CaptureMillReplacement)),
            (AccessTools.DeclaredMethod(typeof(Stacker), nameof(Stacker.RemoveOne)), nameof(CaptureProcessingStackSplit)),
        };
        foreach (var (method, probe) in hooks)
            harmony.Patch(method, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), probe)));
        try
        {
            foreach (var (count, caps, measure) in new[] { (1, false, "serving"), (1, true, "drop"),
                (3, false, "serving"), (3, true, "drop") })
            {
                var ingredient = create(chinese ? "{{G|果实}}〔本轮〕" : "{{G|berry}}");
                ingredient.AddPart(new PreservableItem { ParentObject = ingredient, Result = PreserveResult, Number = 2 }, DoRegistration: false);
                if (count > 1)
                    ingredient.AddPart(new Stacker { ParentObject = ingredient, StackCount = count }, DoRegistration: false);
                preserveSample = create(chinese ? "果浆" : "fruit mash");
                preserveSample.SetStringProperty("ServingType", measure);
                preserveSample.SetStringProperty("ServingName", chinese ? "{{Y|果浆}}〔本轮〕" : "{{Y|fruit mash}}");
                preserveDisposals = 0;
                preserveTaken = default;
                string text = Campfire.PreserveItems(ingredient, actor, caps);
                string output = (count == 1 ? "" : count + " 份") + "{{G|果实}}制成了 " + (count * 2)
                    + (measure == "drop" ? "滴" : "份") + "{{Y|果浆}}" + StatusMark;
                Check(preserveDisposals == 2 && preserveTaken == (PreserveResult, count * 2, true)
                    && (chinese ? text == output : text.Contains((count * 2) + (measure == "drop" ? " drops" : " servings"))
                        && text.EndsWith("{{Y|fruit mash}}")),
                    "Wrong stock preservation quantity, disposal or meal name: " + text);
            }
            System.Console.WriteLine($"Preserving: {(chinese ? "zh" : "en")} four stock quantities and serving labels.");
            VerifyProcessingEquipment(chinese, actor, create);
        }
        finally
        {
            preserveSample = null;
            foreach (var (method, probe) in hooks)
                harmony.Unpatch(method, AccessTools.Method(typeof(QuestPreviewProbe), probe));
        }
    }

    private static void VerifyProcessingEquipment(bool chinese, GameObject player, Func<string, GameObject> create)
    {
        var patch = typeof(HallelujahJeff.QudZhWorkshopProbe.ProcessingEquipmentNoticePatch);
        var preserve = AccessTools.DeclaredMethod(typeof(Campfire), "PerformPreserve");
        var processor = AccessTools.DeclaredMethod(typeof(FoodProcessor), "ProcessFoodItem");
        var millMethod = AccessTools.DeclaredMethod(typeof(Mill), "ProcessItem");
        var reclaim = AccessTools.DeclaredMethod(typeof(ReclamationCist), "PerformReclamationOf");
        foreach (var (method, hook) in new[] { (preserve, "PreserveText"), (processor, "Preserve"),
            (millMethod, "Preserve"), (processor, "FinishPreservation"), (millMethod, "FinishPreservation"),
            (millMethod, "MillText"), (reclaim, "Reclaim") })
            Check(PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(AccessTools.DeclaredMethod(patch, hook))) == 1,
                "The original " + method.Name + " did not attach to " + hook);

        var factoryField = AccessTools.DeclaredField(typeof(GameObjectFactory), "_Factory");
        var previousFactory = factoryField.GetValue(null);
        var previousRandom = Stat.Rnd;
        var machine = create(chinese ? "{{C|机器}}〔本轮〕" : "{{C|machine}}");
        var food = new FoodProcessor { ParentObject = machine };
        var mill = new Mill { ParentObject = machine };
        var cist = new ReclamationCist { ParentObject = machine };
        string Plain(string text) => ColorUtility.StripFormatting(text);
        bool Run(MethodInfo method, IPart part, GameObject item) => (bool)method.Invoke(part, new object[] { item });
        GameObject Ingredient(int count)
        {
            var obj = create(chinese ? "{{G|果实}}〔本轮〕" : "{{G|berry}}");
            obj.AddPart(new PreservableItem { ParentObject = obj, Result = PreserveResult, Number = 2 }, DoRegistration: false);
            if (count > 1)
                obj.AddPart(new Stacker { ParentObject = obj, StackCount = count }, DoRegistration: false);
            return obj;
        }
        void Reset(bool visible)
        {
            stepOutput.Clear();
            machine.Render.Visible = visible;
            preserveDisposals = 0;
            preserveTaken = default;
            millTransform = null;
        }
        void Log(string expected)
        {
            Check(stepOutput.Count == 1 && stepOutput[0].Channel == "log" && stepOutput[0].Flag
                && Plain(stepOutput[0].Message).Equals(expected, chinese ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase),
                "Unexpected processing log or channel: " + string.Join(", ", stepOutput) + " / " + expected);
        }

        try
        {
            var factory = new GameObjectFactory();
            factoryField.SetValue(null, factory);
            factory.Blueprints["Corpse"] = new GameObjectBlueprint { Name = "Corpse" };
            factory.Blueprints["BaseLimb"] = new GameObjectBlueprint { Name = "BaseLimb", Inherits = "Corpse" };
            preserveSample = create(chinese ? "果浆" : "fruit mash");
            preserveSample.SetStringProperty("ServingType", "drop");
            preserveSample.SetStringProperty("ServingName", chinese ? "{{Y|果浆}}〔本轮〕" : "{{Y|fruit mash}}");
            foreach (bool useMill in new[] { false, true })
            foreach (bool visible in new[] { true, false })
            foreach (int count in new[] { 1, 3 })
            {
                Reset(visible);
                var item = Ingredient(count);
                processingStackPiece = Ingredient(1);
                mill.Transformations = item.Blueprint;
                bool result = useMill ? Run(millMethod, mill, item) : Run(processor, food, item);
                int used = useMill ? 1 : count;
                Check(!result && preserveDisposals == 1 && preserveTaken == (PreserveResult, 2 * used, true)
                    && (!useMill || count == 1 || item.Count == count - 1),
                    "Processing changed stack extraction, disposal order/count or registered product quantity.");
                if (visible)
                {
                    string zh = "机器" + (useMill ? "研磨" : "腌制") + "了" + (used == 1 ? "" : used + " 份")
                        + "果实，制成 " + (2 * used) + " 滴果浆。" + StatusMark;
                    string en = "The machine " + (useMill ? "mills " : "preserves ")
                        + (used == 1 ? "a berry" : used + " berries") + " into " + (2 * used) + " drops of fruit mash.";
                    Log(chinese ? zh : en);
                    if (chinese)
                        Check(stepOutput[0].Message.Contains("{{C|机器}}") && stepOutput[0].Message.Contains("{{G|果实}}")
                            && stepOutput[0].Message.Contains("{{Y|果浆}}"), "Preservation dropped stock colors.");
                }
                else
                    Check(stepOutput.Count == 0, "An unseen device exposed preservation feedback.");
            }

            foreach (bool transform in new[] { true, false })
            foreach (bool visible in new[] { true, false })
            {
                Reset(visible);
                var item = create(chinese ? "{{G|晶块}}〔本轮〕" : "{{G|crystal}}");
                mill.Transformations = item.Blueprint + ":FixturePowder";
                millReplacement = transform ? create(chinese ? "{{Y|晶粉}}〔本轮〕" : "{{Y|powder}}") : null;
                Check(Run(millMethod, mill, item) && millTransform == "FixturePowder",
                    "The original configured mill transformation changed.");
                if (transform && visible)
                    Log(chinese ? "机器把晶块磨成了晶粉。" + StatusMark : "The machine mills a crystal intoa powder.");
                else
                    Check(stepOutput.Count == 0, "A hidden or failed mill transformation emitted a line.");
            }
            Reset(true);
            var other = create("a noningredient");
            Check(Run(millMethod, mill, other) && Run(processor, food, other) && millTransform == null && stepOutput.Count == 0,
                "An ineligible ingredient produced a processing message.");

            foreach (bool limb in new[] { false, true })
            foreach (bool visible in new[] { false, true })
            {
                Reset(visible);
                Stat.Rnd = new Random(51);
                var body = create(chinese ? "{{Y|遗骸}}〔本轮〕" : "{{Y|corpse}}");
                body.SetBlueprint(new GameObjectBlueprint { Name = "FixtureBody", Inherits = limb ? "BaseLimb" : "Corpse" });
                body.SetStringProperty("FromGenotype", "True Kin");
                int expected = Stat.Random(limb ? 2 : 6, limb ? 4 : 12);
                int next = Stat.Rnd.Next();
                Stat.Rnd = new Random(51);
                Check(!Run(reclaim, cist, body) && preserveDisposals == 1 && preserveTaken == ("Food Cube", expected, true)
                    && Stat.Rnd.Next() == next, "Reclamation changed disposal, the actual food cube award or RNG.");
                if (visible)
                    Log(chinese ? "机器回收了遗骸。" + StatusMark : "The machine reclaims a corpse.");
                else
                    Check(stepOutput.Count == 0, "An unseen cist exposed reclamation feedback.");
                Reset(true);
                body.SetStringProperty("FromGenotype", "Mutated Human");
                Check(Run(reclaim, cist, body) && preserveDisposals == 0 && preserveTaken == default && stepOutput.Count == 0,
                    "Reclamation discarded or logged a mismatched genotype.");
            }
            System.Console.WriteLine("Processing: food processor, both mill paths and reclamation; quantities, visibility, colors and original RNG passed.");
            VerifyCyberneticButchery(chinese, player, create);
        }
        finally
        {
            millReplacement = null;
            processingStackPiece = null;
            Stat.Rnd = previousRandom;
            factoryField.SetValue(null, previousFactory);
            stepOutput.Clear();
        }
    }

    private static void VerifyCyberneticButchery(bool chinese, GameObject player, Func<string, GameObject> create)
    {
        var method = AccessTools.DeclaredMethod(typeof(CyberneticsButcherableCybernetic), nameof(CyberneticsButcherableCybernetic.AttemptButcher));
        var render = AccessTools.DeclaredMethod(typeof(HallelujahJeff.QudZhWorkshopProbe.ProcessingEquipmentNoticePatch), "ButcherText");
        Check(PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(render)) == 4, "Implant extraction did not attach all four original outputs.");
        var fixture = new Harmony("hallelujahjeff.qud.zh.butcher.fixture");
        void Prefix(Type type, string target, string probe, Type[] args = null)
            => fixture.Patch(AccessTools.Method(type, target, args), prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), probe)));
        try
        {
            Prefix(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.PlayWorldSound), nameof(SkipConsumedUi));
            Prefix(typeof(GameObject), nameof(GameObject.TakeObject), nameof(CaptureButcherLoot),
                new[] { typeof(GameObject), typeof(bool), typeof(bool), typeof(int?), typeof(string), typeof(List<GameObject>) });
            Prefix(typeof(GameObject), nameof(GameObject.UseEnergy), nameof(CaptureButcherEnergy),
                new[] { typeof(int), typeof(string), typeof(string), typeof(int?), typeof(bool) });
            Prefix(typeof(GameObject), nameof(GameObject.Bloodsplatter), nameof(CaptureButcherBlood), new[] { typeof(bool) });
            var witness = create(chinese ? "{{G|工匠}}" : "{{G|Technician}}");
            witness.SetIntProperty("ProperNoun", 1);
            var cell = player.CurrentCell;
            foreach (bool isPlayer in new[] { true, false })
            foreach (bool success in new[] { true, false })
            foreach (bool adjacent in new[] { false, true })
            foreach (bool visible in isPlayer ? new[] { true } : new[] { true, false })
            {
                var actor = isPlayer ? player : witness;
                actor.Render.Visible = visible;
                var body = create(chinese ? "{{Y|遗骸}}〔本轮〕" : "{{Y|corpse}}");
                body.Physics._CurrentCell = adjacent ? cell.ParentZone.GetCell(cell.X + 1, cell.Y) : cell;
                body.SetIntProperty("StoredByPlayer", 1);
                butcherLoot = create(chinese ? "{{C|植入体}}〔本轮〕" : "{{C|implant}}");
                butcherLoot.SetStringProperty("CannotEquip", "fixture");
                var part = new CyberneticsButcherableCybernetic(butcherLoot) { ParentObject = body, BaseSuccessChance = success ? 100 : 0 };
                butcherOperations = new List<string>();
                stepOutput.Clear();
                lastPopup = null;
                preserveDisposals = 0;

                Check(part.AttemptButcher(actor, SkipSkill: true, IntoInventory: true, FromCell: cell), "An eligible stock implant extraction failed to run.");
                Check(part.Cybernetics.Count == 0 && preserveDisposals == 1
                    && butcherOperations.SequenceEqual(success ? new[] { "take", "splatter", "energy" } : new[] { "splatter", "energy" })
                    && (butcherLoot.GetIntProperty("FromStoredByPlayer") != 0) == success
                    && (butcherLoot.GetStringProperty("CannotEquip") == null) == success,
                    "Implant recovery changed loot, disposal, the original operation order or stored-by-player behavior.");
                if (!visible)
                {
                    Check(stepOutput.Count == 0 && lastPopup == null, "An invisible extractor leaked a message.");
                    continue;
                }
                string text = isPlayer ? lastPopup : stepOutput.Single().Message;
                Check(isPlayer ? stepOutput.Count == 0 && lastPopupLogged : lastPopup == null,
                    "Implant extraction changed the original popup or right-panel destination.");
                string trimmed = ColorUtility.StripFormatting(text);
                if (chinese)
                {
                    string location = adjacent ? "（在东边）" : "";
                    string expected = (isPlayer ? "你" : "工匠") + "从遗骸" + location + (success
                        ? "上取出了植入体。" : "上扯出了植入体，却在过程中弄坏了植入体。") + StatusMark;
                    Check(trimmed == expected && text.Contains("{{Y|遗骸}}") && text.Contains("{{C|植入体}}")
                        && (!isPlayer || text.StartsWith(success ? "{{g|" : "{{r|", StringComparison.Ordinal)),
                        "Implant extraction left a pronoun, lost a direction or changed its color: " + text + " / " + expected);
                }
                else
                {
                    string direction = adjacent ? " " + Directions.GetDirectionDescription(actor, cell.GetDirectionFromCell(body.CurrentCell)) : "";
                    string expected = (isPlayer ? "You" : "Technician") + (success
                        ? (isPlayer ? " butcher" : " butchers") + " an implant from the corpse" + direction + "."
                        : (isPlayer ? " rip" : " rips") + " an implant out of the corpse" + direction
                            + (isPlayer ? ", but destroy " : ", but destroys ") + butcherLoot.them + " in the process.");
                    Check(trimmed == expected, "The original implant extraction English changed: " + text + " / " + expected);
                }
            }
            System.Console.WriteLine("Implant extraction: twelve original outcome, actor, direction and visibility cases with correct loot and energy.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            butcherLoot = null;
            butcherOperations = null;
        }
    }

    private static void VerifyLiquidEffectPanels(bool chinese, GameObject owner, LiquidVolume water, LiquidVolume blood, LiquidVolume mixed)
    {
        const string mark = "〔第2轮〕";
        string Text(string zh, string en) => chinese ? zh + mark : en;
        void Use(params Effect[] effects)
        {
            owner.Effects.Clear();
            foreach (var effect in effects)
            {
                effect.Object = owner;
                owner.Effects.Add(effect);
            }
        }
        foreach (var liquid in new[] { null, new LiquidVolume(), water, mixed })
        {
            var effect = new LiquidCovered { Liquid = liquid };
            Use(effect);
            string expectedName = Text("浑身沾有液体", "covered in liquid");
            string local = liquid == null || liquid.ComponentLiquids.Count == 0 ? "浑身沾有液体。"
                : "浑身沾有" + liquid.Volume + "特拉姆" + liquid.GetLiquidName() + "。";
            var panel = ReadStockEffectPanel(owner, effect);
            Check(panel.Name == expectedName && panel.Details == Text(local, effect.GetDetails()) && panel.Book.Contains(panel.Details),
                "Wrong original liquid covering amount or name: " + panel);
            Check(panel.Book.Contains(liquid == null ? expectedName : effect.GetDescription()),
                "The liquid covering status book changed its original name route.");
            Check(effect.Liquid == liquid, "Liquid effect presentation changed its identity.");
        }

        foreach (var liquid in new[] { null, new LiquidVolume(), blood, mixed })
        {
            var effect = new LiquidStained { Liquid = liquid };
            Use(effect);
            string original = effect.GetDescription();
            string details = liquid == null || liquid.ComponentLiquids.Count == 0 ? "被液体染污。"
                : "沾染了" + liquid.GetLiquidName() + "。";
            string title;
            if (liquid == null)
                title = chinese ? "沾有液渍" : original;
            else if (liquid.ComponentLiquids.Count == 0)
                title = Text("污渍".Color(liquid.StainedColor), original);
            else
            {
                string name = liquid.RequirePrimaryLiquid().GetStainedName(liquid);
                if (liquid.Secondary != null)
                    name += "和" + liquid.RequireSecondaryLiquid().GetStainedName(liquid);
                title = Text(("沾有" + name + "污渍").Color(liquid.StainedColor), original);
            }
            var panel = ReadStockEffectPanel(owner, effect);
            Check(panel.Details == Text(details, effect.GetDetails()) && panel.Book.Contains(title) && panel.Book.Contains(panel.Details)
                && effect.GetDescription() == original, "Wrong liquid stain, color or native residue: " + panel);
        }
        var stained = new LiquidStained { Liquid = blood };
        var covered = new LiquidCovered { Liquid = mixed };
        Use(stained, covered);
        var hidden = ReadStockEffectPanel(owner, stained);
        Check(stained.GetDescription() == null && hidden.Details == null
            && !hidden.Book.Contains(chinese ? "沾染了" : "Stained by"), "A covered liquid stain leaked through the original status visibility.");
        owner.Effects.Clear();
        System.Console.WriteLine("Liquid effect panels: unknown, single and mixed volumes, original stain color and concealment passed.");
    }

    private static void VerifyLiquidDrinking(bool chinese, GameObject drinker, LiquidVolume pure, LiquidVolume mixed)
    {
        mixed.ComponentLiquids["blood"] = 200;
        using var message = TextBuilder.Get();
        var drink = new BaseLiquidPart.DrankEvent { Volume = mixed, Amount = 1, Message = message };
        var brine = new BrainBrineOnDrink();
        Stat.Rnd = new Random(314159);
        Check(brine.Drank(ref drink) && message.Length == 0 && Stat.Rnd.Next() == new Random(314159).Next(),
            "Mixed brain brine entered its pure-only message or duration draw.");
        drink.Volume = pure;
        var expectedRandom = new Random(314159);
        expectedRandom.Next(20, 31);
        Stat.Rnd = new Random(314159);
        Check(brine.Drank(ref drink) && message.ToString() == (chinese ? "尝起来很咸。你的脑子开始发晕。" + StatusMark
            : "It tastes salty. Your mind starts to swim.") && Stat.Rnd.Next() == expectedRandom.Next(),
            "Pure brain brine changed its message or duration draw: " + message);

        var slag = new SunSlagOnDrink();
        drink.Target = drinker;
        message.Clear();
        Check(slag.Drank(ref drink) && message.ToString() == (chinese ? "强光灼得你满口生疼。" + StatusMark : slag.NoStatMessage),
            "Sun slag without a speed statistic emitted the wrong notice.");
        var speed = new Statistic(new StatisticBlueprint { Name = "Speed", Minimum = 0 }) { _Value = 100, Owner = drinker };
        drinker.Statistics["Speed"] = speed;
        foreach (int boost in new[] { 1, 12 })
        {
            if (chinese && boost > 1)
                slag.BoostedMessage = "耀眼的光灼烧着你的嘴，也让你精神振奋。\n\n你的迅捷永久提高 {{rules|=boost=}}。";
            int before = speed.BaseValue;
            slag.Boost = boost;
            message.Clear();
            Check(slag.Drank(ref drink) && speed.BaseValue == before + boost && message.ToString() == (chinese
                ? $"强光灼得你满口生疼，也让你精神振奋。\n\n你的迅捷永久提高了 {{{{rules|{boost}}}}} 点。{StatusMark}"
                : slag.BoostedMessage.Replace("=boost=", boost.ToString())), "Sun slag changed the speed bonus or displayed amount.");
        }
        drinker.SetIntProperty(slag.DramsDrankCounterProperty, slag.MaxDramsDrink);
        int capped = speed.BaseValue;
        message.Clear();
        Check(slag.Drank(ref drink) && speed.BaseValue == capped && message.ToString() == (chinese
            ? "强光灼得你满口生疼，却没法让你再振奋半分。" + StatusMark : slag.TooMuchMessage), "Capped Sun Slag changed speed or output.");

        string accomplishment = slag.BuildMessage(slag.AccomplishmentText, ref drink).ToString();
        Check(accomplishment == (chinese ? "你饮下了钯礁的明亮乳脂，变得迅捷。" + StatusMark : slag.AccomplishmentText),
            "Drinking changed the accomplishment display.");
        var target = AccessTools.Field(typeof(ReplaceBuilder), "Target");
        var mural = slag.BuildMessage(slag.MuralText, ref drink).ForceThirdPerson();
        var gospel = slag.BuildMessage(slag.GospelText, ref drink).ForceThirdPerson();
        try
        {
            string muralTemplate = target.GetValue(mural).ToString();
            string gospelTemplate = target.GetValue(gospel).ToString();
            Check(chinese ? muralTemplate.StartsWith("看哪，=player.name=剖开列邦的骨骼") && muralTemplate.EndsWith(StatusMark)
                && gospelTemplate.Contains("=terrain.t|reviewZhReference=") && gospelTemplate.Contains("=landmark.nearest=")
                && gospelTemplate.Contains("=player.name=") && gospelTemplate.EndsWith("无人能追上。" + StatusMark)
                : muralTemplate == slag.MuralText && gospelTemplate == slag.GospelText,
                "The stock mural or gospel builder lost its later substitutions: " + gospelTemplate);
        }
        finally
        {
            ReplaceBuilder.Return(mural);
            ReplaceBuilder.Return(gospel);
        }
    }

    private static bool FixtureDrinkEffect(Effect E, ref bool __result)
    {
        drinkEffects.Add(E.GetType().Name);
        __result = acceptDrinkEffect;
        return false;
    }

    private static bool FixtureDrinkClone(ref bool __result)
    {
        __result = acceptDrinkEffect;
        return false;
    }

    private static bool VerifyDrinkHydration(Event E, ref bool __result)
    {
        if (E.ID is not ("AddWater" or "AddFood"))
            return true;
        drinkEffects.Add(E.ID + (E.ID == "AddWater" ? ":" + E.GetIntParameter("Amount") : ""));
        __result = true;
        return false;
    }

    private static void VerifyDrinkMessages(bool chinese, string stock, string workshop, GameObject actor, GameObject npc, GameObject container)
    {
        var harmony = new Harmony("hallelujahjeff.qud.zh.drink-text.fixture");
        void Hook(Type owner, string method, string patch, params Type[] parameterTypes)
            => harmony.Patch(AccessTools.Method(owner, method, parameterTypes),
                prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), patch)));
        XElement Read(string path) => XElement.Load(Path.Combine(path, "Liquids.xml"));
        var original = Read(stock);
        var overlay = Read(workshop);
        XElement Find(XElement root, string name, string part) => root.Elements()
            .Single(node => (string)node.Attribute("Name") == name).Elements("part")
            .Single(node => (string)node.Attribute("Name") == part);
        string Field(XElement part, string name) => (string)part.Attribute(name)
            ?? part.Elements().FirstOrDefault(node => node.Name.LocalName.Equals(name, StringComparison.OrdinalIgnoreCase))?.Value;
        (BaseLiquid Liquid, LiquidVolume Volume) Setup(string name, BaseLiquidPart part, string liquidId = null)
        {
            string slug = liquidId ?? (string)original.Elements().Single(node => (string)node.Attribute("Name") == name).Element("slug")
                ?? name.ToLowerInvariant();
            var blueprint = Blank<LiquidBlueprint>();
            blueprint.Temperature = 100;
            var liquid = new BaseLiquid { ID = slug, Blueprint = blueprint };
            part.Liquid = liquid;
            liquid.Parts.Add(part);
            return (liquid, new LiquidVolume { Primary = slug, Volume = 12, ParentObject = container,
                ComponentLiquids = { [slug] = 1000 } });
        }
        var stomach = actor.AddPart(new Stomach { ParentObject = actor }, DoRegistration: false);
        var npcStomach = npc.AddPart(new Stomach { ParentObject = npc }, DoRegistration: false);
        using var message = TextBuilder.Get();
        try
        {
            Hook(typeof(GameObject), nameof(GameObject.ApplyEffect), nameof(FixtureDrinkEffect), typeof(Effect), typeof(GameObject));
            Hook(typeof(Cloning), nameof(Cloning.CanBeCloned), nameof(FixtureDrinkClone), typeof(GameObject), typeof(GameObject), typeof(string), typeof(bool));
            Hook(typeof(GameObject), nameof(GameObject.FireEvent), nameof(VerifyDrinkHydration), typeof(Event));
            drinkEffects = new List<string>();
            acceptDrinkEffect = true;
            foreach (var (name, type, translated) in new[] {
                ("Acid", "MessageOnDrink", "{{G|烧得好疼！}}"), ("Asphalt", "MessageOnDrink", "{{K|烧得好疼！}}"),
                ("Lava", "MessageOnDrink", "{{lava|烧得好疼！}}"), ("Algae", "SnackOnDrink", "盐水刺得你满口生疼，呼吸里满是湖面的气息。"),
                ("Blood", "MessageOnDrink", "尝起来有一股金属味。"), ("Cider", "DrankWine", "喝起来辛香可口。"),
                ("Convalessence", "MessageOnDrink", "喝起来直冒泡！"), ("Gel", "MessageOnDrink", "非常油腻。"),
                ("GreenGoo", "MessageOnDrink", "真难喝！"), ("GreenGoo", "PoisonOnDrink", "你感到毒素在血管中奔流！"),
                ("Honey", "SnackOnDrink", "美味！"), ("Ink", "MessageOnDrink", "墨水味很重。"),
                ("Oil", "MessageOnDrink", "{{K|恶心！}}"), ("Ooze", "MessageOnDrink", "恶心透顶！"),
                ("Ooze", "DiseaseOnDrink", "你觉得不适！"), ("PrimordialSoup", "HydrateOnDrink", "你感觉汤在胃里晃荡。"),
                ("Putrescence", "VomitOnDrink", "一股令人作呕的味道！"), ("Salt", "SaltOnDrink", "呸，好咸！"),
                ("Sap", "SnackOnDrink", "尝起来甜甜的。"), ("Slime", "ConfuseOnDrink", "滑腻得恶心！"),
                ("Sludge", "MessageOnDrink", "太可怕了！"), ("Sludge", "PoisonOnDrink", "你觉得不适！"),
                ("Wax", "TemperatureChangeOnDrink", "又烫又恶心。"), ("Wine", "HydrateOnDrink", "酒一下肚，你就浑身发热！"),
            })
            {
                string originalText = Field(Find(original, name, type), "Message");
                foreach (bool workshopText in chinese ? new[] { false, true } : new[] { false })
                {
                    string raw = workshopText ? Field(Find(overlay, name, type), "Message") : originalText;
                    var part = (MessageOnDrink)Activator.CreateInstance(typeof(MessageOnDrink).Assembly.GetType("XRL.Liquids.Parts." + type, true));
                    part.Message = raw;
                    var (liquid, volume) = Setup(name, part);
                    var target = type == nameof(DrankWine) ? npc : actor;
                    target.RemoveIntProperty("ConfuseOnEatAmountWine");
                    drinkEffects.Clear();
                    message.Clear();
                    bool exit = false;
                    string expected = workshopText && name == "Putrescence" ? "真难喝！" : translated;
                    Check(liquid.Drank(volume, 1, target, message, ref exit) && part.Message == raw
                        && message.ToString() == (chinese ? expected + StatusMark : originalText)
                        && exit == (type is nameof(PoisonOnDrink) or nameof(ConfuseOnDrink)),
                        "Wrong drink output, condition or field for " + name + "/" + type + ": " + message);
                }
            }

            var blood = Setup("Blood", new MessageOnDrink { Message = "It has a metallic taste." });
            var ooze = Setup("Ooze", new MessageOnDrink { Message = "You feel sick!" });
            var sludge = Setup("Sludge", new MessageOnDrink { Message = "You feel sick!" });
            blood.Volume.ComponentLiquids[ooze.Liquid.ID] = 200;
            blood.Volume.ComponentLiquids[sludge.Liquid.ID] = 200;
            message.Clear();
            foreach (var liquid in new[] { blood.Liquid, ooze.Liquid, sludge.Liquid })
                Check(liquid.Drank(blood.Volume, 1, actor, message), "Mixed drink unexpectedly stopped.");
            string first = chinese ? "尝起来有一股金属味。" + StatusMark : "It has a metallic taste.";
            string second = chinese ? "你觉得不适！" + StatusMark : "You feel sick!";
            Check(message.ToString() == first + " " + second, "Mixture changed message order or duplicate suppression: " + message);

            var custom = Setup("Water", new MessageOnDrink { Message = "Custom taste: =amount=." });
            message.Clear();
            Check(custom.Liquid.Drank(custom.Volume, 2, actor, message) && message.ToString() == "Custom taste: 2.",
                "A custom liquid lost its template or fallback.");

            var clone = Setup("CloningDraught", new CloningBehaviors());
            string cloneText = chinese ? "你心里涌起一股矛盾又不安的感觉。" + StatusMark : "You feel unsettlingly ambivalent.";
            foreach (bool pure in new[] { false, true })
            {
                clone.Volume.ComponentLiquids.Clear();
                clone.Volume.ComponentLiquids[clone.Liquid.ID] = 1000;
                if (!pure)
                    clone.Volume.ComponentLiquids["blood"] = 200;
                foreach (bool accepted in new[] { false, true })
                {
                    acceptDrinkEffect = accepted;
                    drinkEffects.Clear();
                    message.Clear();
                    Check(clone.Liquid.Drank(clone.Volume, 1, actor, message)
                        && message.ToString() == (accepted ? cloneText : "") && drinkEffects.Count == (accepted && pure ? 1 : 0),
                        "Cloning draught changed the original permission or pure-only effect: " + message);
                }
            }

            var hydration = new WaterHydration();
            var water = Setup("Water", hydration, "water");
            var stockSalt = Find(original, "Salt", nameof(AltAdjectiveWhenPurityBelow));
            var adjective = new AltAdjectiveWhenPurityBelow
            {
                Alt = Field(stockSalt, nameof(AltAdjectiveWhenPurityBelow.Alt)),
                Purity = int.Parse(Field(stockSalt, nameof(AltAdjectiveWhenPurityBelow.Purity))),
            };
            var salt = Setup("Salt", adjective, "salt");
            salt.Liquid.Blueprint.Adjective = "{{y|salty}}";
            string stockAlt = adjective.Alt;
            foreach (int purity in new[] { adjective.Purity - 1, adjective.Purity, adjective.Purity + 1 })
            {
                salt.Volume.ComponentLiquids["salt"] = purity;
                string expected = purity >= adjective.Purity ? "{{y|salty}}" : chinese ? "{{w|微咸的}}" : stockAlt;
                Check(salt.Liquid.GetAdjective(salt.Volume) == expected && adjective.Alt == stockAlt,
                    "Wrong stock salt adjective at purity " + purity + ": " + salt.Liquid.GetAdjective(salt.Volume));
            }
            salt.Volume.ComponentLiquids["salt"] = 10;
            adjective.Alt = "custom briny";
            Check(salt.Liquid.GetAdjective(salt.Volume) == "custom briny" && salt.Liquid.GetAdjective(null) == "{{y|salty}}",
                "A custom or absent salt adjective lost its original fallback.");
            water.Volume.ComponentLiquids["salt"] = 200;
            message.Clear();
            drinkEffects.Clear();
            Check(water.Liquid.Drank(water.Volume, 1, actor, message) && message.Length == 0
                && drinkEffects.SequenceEqual(new[] { "AddWater:10000" }), "Mixed water changed the hydration request or emitted the fresh-water line.");
            water.Volume.ComponentLiquids.Remove("salt");
            var amphibious = actor.AddPart(new XRL.World.Parts.Mutation.Amphibious { ParentObject = actor }, DoRegistration: false);
            try
            {
                message.Clear();
                string fallback = GameText.VariableReplace(hydration.AmphibiousMessage, actor) + " " + hydration.FreshMessage;
                Check(water.Liquid.Drank(water.Volume, 1, actor, message) && message.ToString() == (chinese
                    ? "你把水浇在自己身上！" + StatusMark + " 啊，清爽！" + StatusMark : fallback),
                    "Amphibious drinking lost its subject, reflexive, order or fresh-water message: " + message);
            }
            finally
            {
                actor.RemovePart(amphibious);
            }
            string npcName = npc.Render.DisplayName;
            var npcAmphibious = npc.AddPart(new XRL.World.Parts.Mutation.Amphibious { ParentObject = npc }, DoRegistration: false);
            try
            {
                npc.Render.DisplayName = chinese ? "{{G|两栖旅者}}〔本轮〕" : "traveler";
                npc.ResetNameCache();
                message.Clear();
                string fallback = GameText.VariableReplace(hydration.AmphibiousMessage, npc) + " " + hydration.FreshMessage;
                Check(water.Liquid.Drank(water.Volume, 1, npc, message) && message.ToString() == (chinese
                    ? "{{G|两栖旅者}}把水浇在自己身上！" + StatusMark + " 啊，清爽！" + StatusMark : fallback),
                    "Amphibious third-person drinking lost its color, name or reflexive: " + message);
            }
            finally
            {
                npc.Render.DisplayName = npcName;
                npc.ResetNameCache();
                npc.RemovePart(npcAmphibious);
            }
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
            drinkEffects = null;
            npc.RemovePart(npcStomach);
            actor.RemovePart(stomach);
        }
        Console.WriteLine("Drink messages: 24 original XML outputs, Workshop aliases, mixed order and deduplication, cloning and amphibious drinking.");
    }

    private static void VerifyLiquidContact(bool chinese, GameObject actor, LiquidVolume pool, BaseLiquid liquid)
    {
        var disease = new DiseaseOnGoingProne { Liquid = liquid };
        var poison = new PoisonOnGoingProne { Liquid = liquid };
        var rust = new RustOnGoingProne { Liquid = liquid };
        var contact = new BaseLiquidPart.ObjectGoingProneEvent { Actor = actor, Volume = pool, UsePopups = true };
        liquidSaveActor = actor;
        liquidSaveAttempts = 0;
        foreach (var (part, raw, translated) in new (BaseLiquidPart, string, string)[]
        {
            (disease, disease.Message, "一口腐臭的黑浆溅进你嘴里，你恶心得直干呕。"),
            (poison, poison.Message, "有毒的黏液刺得你双眼火辣辣地疼。"),
            (rust, rust.Message, "褐色淤泥溅进你嘴里，你被那股金属味呛得皱起了眉。"),
        })
        {
            lastThreat = null;
            pool.Volume = 100;
            Check(part.ObjectGoingProne(ref contact) && lastThreat == null, "Shallow liquid triggered a contact notice.");
            pool.Volume = 250;
            Check(part.ObjectGoingProne(ref contact) && lastThreat == (chinese ? translated + StatusMark : raw)
                && lastThreatOptions.UsePopup, "A stock liquid contact missed its text or popup flag: " + lastThreat);
        }
        Check(liquidSaveAttempts == 2 && !actor.HasEffect<Poisoned>(), "The liquid contact changed the saving throw count or status state.");
        liquidSaveActor = null;
    }

    private static bool CaptureFrozenLiquidRemoval(string Reason, ref bool __result)
    {
        frozenLiquidReason = Reason;
        __result = true;
        return false;
    }

    private static (string Reason, string ThirdPerson, bool Accidental) coolingDeath;

    private static bool CaptureCoolingDeath(string Reason, string ThirdPersonReason, bool Accidental, ref bool __result)
    {
        coolingDeath = (Reason, ThirdPersonReason, Accidental);
        __result = true;
        return false;
    }

    private static bool FixtureSolidFloor(ref bool __result)
    {
        __result = true;
        return false;
    }

    private static void VerifyLavaSludgeCooling(bool chinese, GameObject sludge)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.lava-sludge.cooling.fixture");
        void Prefix(MethodBase target, string method)
            => fixture.Patch(target, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), method)));
        Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.Die)), nameof(CaptureCoolingDeath));
        Prefix(AccessTools.Method(typeof(Cell), nameof(Cell.IsSolid), Type.EmptyTypes), nameof(FixtureSolidFloor));
        Prefix(AccessTools.Method(typeof(GameObject), nameof(GameObject.IsVisible), Type.EmptyTypes), nameof(FixtureArcVisibility));
        var part = new LavaSludge { ParentObject = sludge };
        try
        {
            stepOutput.Clear();
            coolingDeath = default;
            sludge.Physics.Temperature = sludge.Physics.FlameTemperature;
            part.TurnTick(1, 1);
            Check(part.HandleEvent(new BeforeDieEvent { Reason = LavaSludge.DEATH_REASON })
                && coolingDeath.Reason == null && stepOutput.Count == 0, "The original hot or recursive cooling guard changed.");
            sludge.Physics.Temperature--;
            foreach (bool dying in new[] { false, true })
            foreach (bool visible in new[] { true, false })
            {
                sludge.Render.Visible = visible;
                stepOutput.Clear();
                coolingDeath = default;
                if (dying)
                    Check(!part.HandleEvent(new BeforeDieEvent { Reason = "Original reason." }), "The stock cooling override did not run.");
                else
                    part.TurnTick(1, 1);
                Check(coolingDeath == (LavaSludge.DEATH_REASON, sludge.It + LavaSludge.THIRD_PERSON_DEATH_REASON_SUFFIX, true)
                    && stepOutput.Count == (visible ? 1 : 0), "Cooling changed the original death request or visibility.");
                if (!visible)
                    continue;
                string message = stepOutput.Single().Message;
                Check(chinese ? message == "{{R|熔岩软泥怪}}冷却成了一块页岩。" + StatusMark
                    : ColorUtility.StripFormatting(message) == "The lava sludge cools into a block of shale.",
                    "Wrong stock lava sludge cooling notice: " + message);
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            stepOutput.Clear();
        }
        Console.WriteLine("Lava sludge: original turn and BeforeDie paths, visible log and raw death reason.");
    }

    private static void VerifyLiquidFreeze(bool chinese, string stock, string workshop, GameObject pool, StringMap<BaseLiquid> liquids)
    {
        XElement Read(string path) => XElement.Load(Path.Combine(path, "Liquids.xml"));
        var original = Read(stock);
        var overlay = Read(workshop);
        XElement Model(XElement root, string name) => root.Elements("liquid").Single(node => (string)node.Attribute("Name") == name);
        var harmony = new Harmony("hallelujahjeff.qud.zh.liquid-freeze.fixture");
        void Hook(MethodBase method, string name) => harmony.Patch(method,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), name)));
        pool.Physics._CurrentCell = null;
        try
        {
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Destroy)), nameof(CaptureFrozenLiquidRemoval));
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.IsVisible), Type.EmptyTypes), nameof(FixtureArcVisibility));
            foreach (var (liquidName, results) in new[] {
                ("Convalessence", new[] { ("CryoGas", 1, "sublimate", "sublimates", "升华") }),
                ("Lava", new[] { ("SmallBoulder", 1, "solidify", "solidifies", "凝固"),
                    ("MediumBoulder", 100, "solidify", "solidifies", "凝固"), ("Shale", 400, "solidify", "solidifies", "凝固") }),
                ("Salt", new[] { ("Halite", 500, "solidify", "solidifies", "凝固") }),
                ("Wax", new[] { ("Wax Nodule", 1, "congeal", "congeals", "凝结"), ("Wax Block", 500, "solidify", "solidifies", "凝固") }),
            })
            {
                var model = Model(original, liquidName);
                string slug = (string)model.Element("slug") ?? liquidName.ToLowerInvariant();
                bool known = liquids.TryGetValue(slug, out var previous);
                var blueprint = Blank<LiquidBlueprint>();
                try
                {
                    liquids[slug] = new BaseLiquid { ID = slug, Blueprint = blueprint };
                    foreach (bool workshopText in chinese ? new[] { false, true } : new[] { false })
                    {
                        blueprint.FreezeObjects = new StringMap<LiquidBlueprint.FreezeObjectBlueprint>();
                        foreach (XElement node in model.Elements("freezeObject"))
                        {
                            string product = (string)node.Attribute("Name");
                            string verb = workshopText ? (string)Model(overlay, liquidName).Elements("freezeObject")
                                .Single(row => (string)row.Attribute("Name") == product).Element("verb") : (string)node.Attribute("Verb");
                            blueprint.FreezeObjects[product] = new LiquidBlueprint.FreezeObjectBlueprint {
                                Name = product, Threshold = (int)node.Attribute("Threshold"), Verb = verb,
                            };
                        }
                        foreach (var (product, threshold, verb, english, localized) in results)
                        {
                            var volume = new LiquidVolume { ParentObject = pool, MaxVolume = -1, Volume = threshold,
                                Primary = slug, ComponentLiquids = { [slug] = 1000 } };
                            Check(volume.GetLiquidFreezeObject(out string action) == product && action == (workshopText ? localized : verb),
                                "The original freeze threshold or product changed for " + product + ": " + action);
                            foreach (bool visible in new[] { true, false })
                            {
                                pool.Render.Visible = visible;
                                frozenLiquidReason = null;
                                stepOutput.Clear();
                                Check(!volume.HandleEvent(new FrozeEvent()) && frozenLiquidReason == "You froze."
                                    && pool.Physics.LastDamagedByType == "Frozen" && pool.Physics.LastDamageAccidental
                                    && stepOutput.Count == (visible ? 1 : 0), "The original freeze path changed its death result or visibility for " + product
                                    + ": " + frozenLiquidReason + " / " + string.Join(", ", stepOutput));
                                if (visible)
                                {
                                    string log = stepOutput.Single().Message;
                                    Check(chinese ? log == "{{G|液滴}}" + localized + "了！" + StatusMark : log.Contains(english + "!") && !log.Contains(StatusMark),
                                        "Wrong localized freeze verb, color or markup: " + log);
                                }
                            }
                        }
                    }
                }
                finally
                {
                    if (known)
                        liquids[slug] = previous;
                    else
                        liquids.Remove(slug);
                }
            }
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
            frozenLiquidReason = null;
            stepOutput.Clear();
        }
        Console.WriteLine("Liquid freeze: seven original products and thresholds, original Die display, colors, visibility and death metadata.");
    }

    private static bool CaptureLiquidSlipMove(string Direction, bool Forced, ref bool __result)
    {
        Check(Forced && !string.IsNullOrEmpty(Direction), "The original slip did not request a forced move.");
        liquidMotion.Add("move");
        __result = true;
        return false;
    }

    private static bool CaptureLiquidSlipParticle(string Text)
    {
        liquidLogsAtParticle = stepOutput.Count;
        liquidMotion.Add("particle:" + Text);
        return false;
    }

    private static bool CaptureLiquidMovementContact(bool Initial, bool FromCell, ref int __result)
    {
        Check(Initial && FromCell, "The stock cell entry changed the liquid contact request.");
        liquidMotion.Add("contact");
        __result = 0;
        return false;
    }

    private static void VerifyLiquidFrenzy(bool chinese, GameObject source, GameObject pool)
    {
        var harmony = new Harmony("hallelujahjeff.qud.zh.liquid-frenzy.fixture");
        var apply = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.ApplyEffect), new[] { typeof(Effect), typeof(GameObject) });
        var visible = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.IsVisible), Type.EmptyTypes);
        var previous = source.Render.Visible;
        try
        {
            harmony.Patch(apply, prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(FixtureDrinkEffect))));
            harmony.Patch(visible, prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(FixtureArcVisibility))));
            var frenzy = new LiquidProximityFrenzies { ParentObject = source };
            string fallback = GameText.VariableReplace(frenzy.Message.Replace("=liquid=", chinese ? "血" : "blood"), source, pool);
            drinkEffects = new List<string>();
            foreach (var (accept, isVisible) in new[] { (false, true), (true, false), (true, true) })
            {
                acceptDrinkEffect = accept;
                source.Render.Visible = isVisible;
                stepOutput.Clear();
                drinkEffects.Clear();
                Check(frenzy.TriggerEffect(pool) == accept && drinkEffects.SequenceEqual(new[] { "Frenzied" })
                    && stepOutput.Count == (accept && isVisible ? 1 : 0), "The original proximity frenzy changed its effect or visibility.");
                if (accept && isVisible)
                    Check(stepOutput.Single().Message == (chinese ? "{{C|水囊}}在北边闻到血的气味，陷入了狂暴！" + StatusMark : fallback),
                        "The original frenzy display dropped its name, direction or liquid: " + stepOutput.Single().Message);
            }
            stepOutput.Clear();
            frenzy.Message = "Custom scent: =liquid=.";
            Check(frenzy.TriggerEffect(pool) && stepOutput.Single().Message == (chinese ? "Custom scent: 血." : "Custom scent: blood."),
                "A custom liquid frenzy lost its source output.");
        }
        finally
        {
            source.Render.Visible = previous;
            harmony.UnpatchAll(harmony.Id);
            drinkEffects = null;
            stepOutput.Clear();
        }
        Console.WriteLine("Liquid frenzy: original effect acceptance, visibility, direction, liquid name and custom fallback.");
    }

    private static void VerifyLiquidMovement(bool chinese, string stock, string workshop, GameObject player, GameObject npc,
        GameObject ground, StringMap<BaseLiquid> liquids)
    {
        var original = XElement.Load(Path.Combine(stock, "Liquids.xml"));
        var overlay = XElement.Load(Path.Combine(workshop, "Liquids.xml"));
        XElement Source(XElement root, string name) => root.Elements("liquid").Single(node => (string)node.Attribute("Name") == name);
        var harmony = new Harmony("hallelujahjeff.qud.zh.liquid-movement.fixture");
        var method = AccessTools.DeclaredMethod(typeof(BaseLiquid), nameof(BaseLiquid.ObjectEnteredCell),
            new[] { typeof(LiquidVolume), typeof(IObjectCellInteractionEvent) });
        var patch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.LiquidSlipNoticePatch");
        Check(PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(AccessTools.DeclaredMethod(patch, "SlipMessage"))) == 2,
            "The original slippery and sticky rendering sites did not bind.");
        void Hook(MethodBase target, string name) => harmony.Patch(target,
            prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), name)));
        var playerBody = player.AddPart(new Body { ParentObject = player }, DoRegistration: false);
        var npcBody = npc.AddPart(new Body { ParentObject = npc }, DoRegistration: false);
        var priorName = npc.Render.DisplayName;
        var priorLayers = (player.Render.RenderLayer, npc.Render.RenderLayer);
        var priorVisible = (player.Render.Visible, npc.Render.Visible);
        var priorReal = (player.Physics.IsReal, npc.Physics.IsReal);
        var priorSlimewalking = (player.GetIntProperty("Slimewalking"), npc.GetIntProperty("Slimewalking"));
        var priorWater = liquids["water"];
        var added = new List<string>();
        try
        {
            Hook(typeof(GameObject).GetMethods().Single(m => m.Name == nameof(GameObject.Move)
                && m.GetParameters().Length > 1 && m.GetParameters()[0].ParameterType == typeof(string)
                && m.GetParameters()[1].ParameterType == typeof(bool)), nameof(CaptureLiquidSlipMove));
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.ParticleText), new[] { typeof(string), typeof(bool) }),
                nameof(CaptureLiquidSlipParticle));
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.IsVisible), Type.EmptyTypes), nameof(FixtureArcVisibility));
            Hook(AccessTools.DeclaredMethod(typeof(LiquidVolume), nameof(LiquidVolume.ProcessContact)), nameof(CaptureLiquidMovementContact));
            Hook(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.ApplyEffect), new[] { typeof(Effect), typeof(GameObject) }),
                nameof(FixtureDrinkEffect));
            player.Render.RenderLayer = npc.Render.RenderLayer = 10;
            player.Physics.IsReal = npc.Physics.IsReal = true;
            npc.Render.DisplayName = chinese ? "{{G|旅人}}〔本轮〕" : "{{G|traveler}}";
            npc.ResetNameCache();
            liquidMotion = new List<string>();
            drinkEffects = new List<string>();
            acceptDrinkEffect = true;
            foreach (var (name, color, line) in new[] {
                ("Gel", "Y", "踩到凝胶，滑了一跤！"), ("Ink", "K", "踩到墨水，滑了一跤！"),
                ("Oil", "C", "踩到油，滑了一跤！"), ("Slime", "slimy", "踩到黏液，滑了一跤！"), ("Water", "C", "在冰上滑了一跤！"),
                ("Asphalt", "", ""), ("Honey", "", ""), ("Sap", "", ""), ("Wax", "", ""),
            })
            {
                XElement model = Source(original, name);
                string raw = (string)model.Element("slipperyMessage");
                var config = Blank<LiquidBlueprint>();
                config.SlipperyWhenFrozen = (bool?)model.Element("slipperyWhenFrozen") == true;
                config.SlipperyWhenWet = (bool?)model.Element("slipperyWhenWet") == true;
                config.StickyWhenWet = (bool?)model.Element("stickyWhenWet") == true;
                config.SlipperyMessage = raw;
                config.SlipperyParticle = (string)model.Element("slipperyParticle");
                config.StickyDuration = (int?)model.Element("stickyDuration") ?? 0;
                string slug = (string)model.Element("slug") ?? name.ToLowerInvariant();
                var liquid = new BaseLiquid { Blueprint = config, ID = slug };
                if (!liquids.ContainsKey(slug))
                    added.Add(slug);
                liquids[slug] = liquid;
                var pool = new LiquidVolume { ParentObject = ground, MaxVolume = -1, Volume = 20, Primary = slug,
                    ComponentLiquids = { [slug] = 1000 } };
                string[] contact = { "contact" };
                void Enter(GameObject actor, bool visible = true, bool frozen = false, int depth = 20, bool ignoreGravity = false,
                    bool save = false, bool slimewalking = false)
                {
                    ground.Physics.Temperature = frozen ? -200 : 25;
                    actor.Render.Visible = visible;
                    actor.Slimewalking = slimewalking;
                    liquidSaveActor = actor;
                    liquidSaveSuccess = save;
                    liquidSaveAttempts = 0;
                    stepOutput.Clear();
                    liquidMotion.Clear();
                    drinkEffects.Clear();
                    pool.Volume = depth;
                    Check(pool.HandleEvent(new ObjectEnteredCellEvent { Object = actor, Cell = ground.CurrentCell, IgnoreGravity = ignoreGravity }),
                        "The original volume handler changed its cell-event return value.");
                }
                void CheckSlip(GameObject actor, bool visible, string expected, bool frozen)
                {
                    Enter(actor, visible, frozen);
                    Check(liquidSaveAttempts == 1 && drinkEffects.Count == 0
                        && liquidMotion.SequenceEqual(new[] { "particle:" + config.SlipperyParticle, "move", "contact" })
                        && stepOutput.Count == (visible ? 1 : 0) && liquidLogsAtParticle == stepOutput.Count,
                        "The stock slip changed its save, visibility, particle or movement order for "
                        + name + ": " + (liquidSaveAttempts, stepOutput.Count, string.Join(", ", liquidMotion)));
                    if (visible)
                        Check(stepOutput.Single().Message == expected, "Wrong stock slip text or colors for " + name + ": " + stepOutput.Single().Message);
                }
                if (raw != null)
                {
                    string localized(string subject) => "{{" + color + "|" + subject + line + "}}" + StatusMark;
                    foreach (bool workshopText in chinese ? new[] { false, true } : new[] { false })
                    {
                        config.SlipperyMessage = workshopText ? (string)Source(overlay, name).Element("slipperyMessage") : raw;
                        CheckSlip(player, true, chinese ? localized("你") : GameText.VariableReplace(raw, player, ground), frozen: !config.SlipperyWhenWet);
                        CheckSlip(npc, true, chinese ? localized("{{G|旅人}}") : GameText.VariableReplace(raw, npc, ground), frozen: true);
                    }
                    CheckSlip(npc, false, null, frozen: true);
                    Enter(player, frozen: !config.SlipperyWhenWet, save: true);
                    Check(liquidSaveAttempts == 1 && stepOutput.Count == 0 && liquidMotion.SequenceEqual(contact), "A successful save triggered a slip.");
                    Enter(player, depth: 250);
                    Check(liquidSaveAttempts == 0 && stepOutput.Count == 0 && liquidMotion.SequenceEqual(contact), "Deep liquid triggered a wet slip.");
                    Enter(player, slimewalking: true);
                    Check(liquidSaveAttempts == 0 && stepOutput.Count == 0 && liquidMotion.SequenceEqual(contact), "Slimewalking triggered a wet slip.");
                    Enter(player, frozen: true, ignoreGravity: true);
                    Check(liquidSaveAttempts == 0 && stepOutput.Count == 0 && liquidMotion.Count == 0, "Ignoring gravity touched the liquid.");
                }
                else
                {
                    Enter(player);
                    Check(liquidSaveAttempts == 1 && stepOutput.Count == 0 && drinkEffects.SequenceEqual(new[] { "Stuck" })
                        && liquidMotion.SequenceEqual(contact), "The original sticky liquid gained a slip log or lost the stuck effect: " + name);
                    if (name == "Sap")
                    {
                        config.SlipperyMessage = chinese ? "{{Y|=subject.Does:滑过= 在凝胶上！}}" : "{{Y|=subject.Does:slip= on the gel!}}";
                        Enter(player);
                        string displayed = chinese ? "{{Y|你踩到凝胶，滑了一跤！}}" + StatusMark
                            : GameText.VariableReplace(config.SlipperyMessage, player, ground);
                        Check(stepOutput.Single().Message == displayed && drinkEffects.SequenceEqual(new[] { "Stuck" })
                            && liquidMotion.SequenceEqual(contact), "A configured sticky message bypassed localization or applied a slip.");
                        config.SlipperyMessage = "Custom sticky message.";
                        Enter(player);
                        Check(stepOutput.Single().Message == config.SlipperyMessage && drinkEffects.SequenceEqual(new[] { "Stuck" }),
                            "An unknown sticky message lost its original display.");
                    }
                }
            }
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
            foreach (string slug in added)
                liquids.Remove(slug);
            liquids["water"] = priorWater;
            npc.Render.DisplayName = priorName;
            npc.ResetNameCache();
            (player.Render.RenderLayer, npc.Render.RenderLayer) = priorLayers;
            (player.Render.Visible, npc.Render.Visible) = priorVisible;
            (player.Physics.IsReal, npc.Physics.IsReal) = priorReal;
            player.SetIntProperty("Slimewalking", priorSlimewalking.Item1);
            npc.SetIntProperty("Slimewalking", priorSlimewalking.Item2);
            player.RemovePart(playerBody);
            npc.RemovePart(npcBody);
            liquidSaveActor = null;
            liquidSaveSuccess = true;
            liquidMotion = null;
            drinkEffects = null;
            stepOutput.Clear();
        }
        Console.WriteLine("Liquid movement: five stock slip surfaces and four sticky liquids, original event, saves, visibility and force requests.");
    }

    private static void VerifySoupNotices(bool chinese, XRLCore core, Zone zone, GameObject container, GameObject target,
        BaseLiquid soup, BaseLiquid blood, LiquidVolume pool, MethodInfo lookup)
    {
        const string scope = "QudL10n.RightPanelLog.SoupSludgeSpawner.";
        var part = new LiquidSoupSpawner { Liquid = soup };
        var process = AccessTools.DeclaredMethod(typeof(LiquidSoupSpawner), nameof(LiquidSoupSpawner.ProcessTurns));
        var code = PatchProcessor.GetCurrentInstructions(process);
        foreach (var (fieldName, fallback) in new[] {
            (nameof(part.StartMessage), part.StartMessage), (nameof(part.SpawnMessage), part.SpawnMessage),
            (nameof(part.StopMessage), part.StopMessage),
        })
        {
            var field = AccessTools.DeclaredField(typeof(LiquidSoupSpawner), fieldName);
            Check(Enumerable.Range(0, code.Count - 2).Count(i => code[i].LoadsField(field)
                && code[i + 1].LoadsConstant(scope + fieldName) && code[i + 2].Calls(lookup)) == 1,
                "The original soup recipe did not route its configured " + fieldName + " to the language catalog.");
            string selected = (string)lookup.Invoke(null, new object[] { fallback, scope + fieldName });
            Check(chinese ? selected != fallback && selected.EndsWith(StatusMark) : selected == fallback,
                "The default soup recipe message did not resolve in the selected language: " + selected);
        }
        if (chinese)
        {
            part.StartMessage = "原生汤开始与=liquid.name=发生反应=subject.to.the.direction|wrap:（:）=。";
            part.SpawnMessage = "发生反应的液体凝聚成了=object.name:withTitles=。";
        }
        pool.ComponentLiquids["soup"] = 750;
        pool.ComponentLiquids["blood"] = 250;
        pool.Secondary = blood.ID;
        var oldLast = LiquidSoupSpawner.LastZone;
        var oldCheck = LiquidSoupSpawner.LastZoneCheck;
        var oldResult = LiquidSoupSpawner.LastZoneResult;
        var oldActive = core.Game.ZoneManager.ActiveZone;
        core.Game.ZoneManager.ActiveZone = zone;
        LiquidSoupSpawner.LastZone = zone;
        LiquidSoupSpawner.LastZoneCheck = core.Game.Turns;
        LiquidSoupSpawner.LastZoneResult = 0;
        try
        {
            container.SetIntProperty("SoupCounter", -5);
            lastThreat = null;
            Check(part.ProcessTurns(pool, container, 1) && container.GetStringProperty("ReactingSecondary") == "blood"
                && container.GetIntProperty("SoupCounter") > 0 && lastThreat != null
                && (chinese ? lastThreat == "北边的原生汤开始和{{r|血}}发生反应。" + StatusMark : lastThreat.Contains("starts reacting with the")),
                "The original soup reaction did not start with its direction and liquid: " + lastThreat);
            pool.Volume = 490;
            lastThreat = null;
            Check(part.ProcessTurns(pool, container, 1) && container.GetIntProperty("SoupCounter") == -5
                && lastThreat == (chinese ? "液体的反应停止了。" + StatusMark : part.StopMessage), "A depleted soup reaction emitted the wrong stop notice.");
            string pattern = (string)lookup.Invoke(null, new object[] { part.SpawnMessage, scope + nameof(part.SpawnMessage) });
            string spawned = pattern.StartReplace().SetSubject(container).SetObject(target).ToString();
            Check(chinese ? spawned == "正在反应的液体凝成了{{G|软泥怪}}。" + StatusMark : spawned.Contains("congeal into"),
                "The soup spawn template lost its creature or markup: " + spawned);
        }
        finally
        {
            core.Game.ZoneManager.ActiveZone = oldActive;
            LiquidSoupSpawner.LastZone = oldLast;
            LiquidSoupSpawner.LastZoneCheck = oldCheck;
            LiquidSoupSpawner.LastZoneResult = oldResult;
        }
    }

    private static void VerifySludgeReaction(bool chinese, GameObject creature, BaseLiquid liquid, LiquidVolume volume)
    {
        liquid.Blueprint.SoupSludgeProperties = new LiquidBlueprint.SoupSludgePropertiesBlueprint();
        var sludge = new SoupSludge { ParentObject = creature };
        string name = NativeParameterName(creature);
        string noun = liquid.GetName(volume);
        var oldVisible = visibleNarrationFixture;
        visibleNarrationFixture = creature;
        try
        {
            stepOutput.Clear();
            Check(sludge.ReactWith(liquid.ID, volume) && volume.Volume == 100 && sludge.LiquidID == liquid.ID
                && stepOutput.Count == 1 && (chinese ? stepOutput[0].Message == "{{G|" + name + "}}开始与" + noun + "发生反应。" + StatusMark
                    : stepOutput[0].Message.Contains("starts reacting with the " + noun)), "Wrong stock sludge reaction: " + string.Join(", ", stepOutput));
            sludge.ComponentLiquids.Add(liquid.ID);
            stepOutput.Clear();
            Check(!sludge.ReactWith(liquid.ID, volume) && volume.Volume == 100 && stepOutput.Count == 0,
                "Existing sludge liquid should keep its original refusal.");
            foreach (bool named in new[] { false, true })
            {
                stepOutput.Clear();
                creature.SetIntProperty("ProperNoun", named ? 1 : 0);
                string previous = chinese ? "the {{Y|旧软泥}}〔本轮〕" : "the {{Y|old sludge}}";
                sludge.CatalyzeMessage(liquid.ID, previous);
                Check(stepOutput.Count == 1 && (chinese
                    ? stepOutput[0].Message == liquid.GetName() + "催化了{{Y|旧软泥}}，"
                        + (named ? "使它变成由1种液体组成的软泥怪。" : "使其变成{{G|软泥怪}}。") + StatusMark
                    : stepOutput[0].Message.Contains(" catalyzes " + previous + " into ")), "Wrong sludge catalysis: " + string.Join(", ", stepOutput));
            }
            VerifySludgeChronicle(chinese, sludge, liquid.ID);
        }
        finally
        {
            creature.RemoveIntProperty("ProperNoun");
            visibleNarrationFixture = oldVisible;
            liquid.Blueprint.SoupSludgeProperties = null;
        }
    }

    private static GameObject liquidPelletTarget;
    private static string liquidPelletPlacement;

    private static bool FixturePelletPicker(IList<GameObject> Items, ref GameObject __result)
    {
        Check(Items.Contains(liquidPelletTarget), "Desalination changed its original inventory choices.");
        __result = liquidPelletTarget;
        return false;
    }

    private static bool CapturePelletPlacement(string Msg, bool FromDialog)
    {
        Check(FromDialog, "Desalination changed its original dialog message flag.");
        liquidPelletPlacement = Msg;
        return false;
    }

    private static void VerifyPelletNotices(bool chinese, GameObject actor, GameObject pellet, GameObject vessel, LiquidVolume retained,
        LiquidVolume removed, LiquidVolume converted, MethodInfo drop)
    {
        liquidPellet = pellet;
        liquidPelletsUsed = 0;
        var part = new DesalinationPellet { ParentObject = pellet, RemoveLiquidAmount = "4" };
        string originalConvert = part.ConvertMessage;
        var originalVolume = new LiquidVolume { Primary = converted.Primary, Volume = converted.Volume, MaxVolume = converted.MaxVolume };
        foreach (var constituent in converted.ComponentLiquids)
            originalVolume.ComponentLiquids[constituent.Key] = constituent.Value;
        if (chinese)
        {
            part.DestroyMessage = "=subject.T= =verb:嘶嘶作响= 了数秒，随后 =verb:蒸发=。";
            part.ConvertMessage = "=object.T= 与 =subject.t= 发生了奇怪的 =object.verb:反应=，并将 =pronouns.objective= =object.verb:转化= 为 =volume.drams.of.liquid|strip=。";
        }
        string Purify(LiquidVolume liquid)
        {
            vessel.LiquidVolume = liquid;
            liquid.ParentObject = null;
            return part.PurifyLiquid(vessel);
        }
        string hiss = Purify(retained);
        string evaporated = Purify(removed);
        string reaction = Purify(converted);
        Check(retained.Volume == 8 && removed.Volume == 0 && converted.Volume == 12 && converted.ContainsLiquid("water")
            && !converted.ContainsLiquid("tea") && converted.MaxVolume == 600 && liquidPelletsUsed == 3,
            "Purification changed volume, conversion product, capacity or pellet use.");
        Check(chinese ? hiss == "盐水嘶嘶响了几秒。" + StatusMark && evaporated == "盐水嘶嘶响了几秒，随后蒸发了。" + StatusMark
            && reaction == "淡化丸与茶色咸水发生了奇异的反应，生成了12特拉姆淡水。" + StatusMark
            : hiss.EndsWith("for several seconds.") && evaporated.Contains("evaporates") && reaction.Contains("strangely"),
            "Unexpected preserved, evaporated or converted result: " + hiss + " / " + evaporated + " / " + reaction);
        string[] parts = { "You drop ", "{{C|淡化丸}}", " into ", "{{W|水囊}}", ".\n\n", reaction };
        string combined = (string)drop.Invoke(null, new object[] { parts });
        Check(chinese ? combined == "你把{{C|淡化丸}}投入{{W|水囊}}。\n\n" + reaction : combined == string.Concat(parts),
            "The placement frame changed the result, color or marker count: " + combined);

        var priorInventory = actor.Inventory;
        actor.Inventory = new Inventory { ParentObject = actor, Objects = { pellet, vessel } };
        liquidPelletTarget = vessel;
        liquidPelletPlacement = null;
        vessel.LiquidVolume = originalVolume;
        part.ConvertMessage = originalConvert;
        var fixture = new Harmony("hallelujahjeff.qud.zh.pellet.apply.fixture");
        void Prefix(MethodBase method, string name)
            => fixture.Patch(method, prefix: new HarmonyMethod(AccessTools.Method(typeof(QuestPreviewProbe), name)) { priority = Priority.First });
        try
        {
            Prefix(typeof(PickItem).GetMethods().Single(method => method.Name == nameof(PickItem.ShowPicker)
                && method.GetParameters()[1].ParameterType == typeof(string)), nameof(FixturePelletPicker));
            Prefix(AccessTools.Method(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.EmitMessage), new[] {
                typeof(GameObject), typeof(string), typeof(char), typeof(bool), typeof(bool), typeof(bool), typeof(GameObject),
                typeof(GameObject), typeof(string),
            }), nameof(CapturePelletPlacement));
            Check(part.HandleEvent(new InventoryActionEvent { Actor = actor, Item = pellet, Command = "Apply" })
                && originalVolume.Volume == 12 && originalVolume.ContainsLiquid("water") && !originalVolume.ContainsLiquid("tea")
                && liquidPelletsUsed == 4, "Applying a default desalination pellet changed the original conversion.");
            Check(liquidPelletPlacement != null && (chinese ? liquidPelletPlacement.StartsWith("你把", StringComparison.Ordinal)
                    && liquidPelletPlacement.EndsWith(reaction, StringComparison.Ordinal)
                    && liquidPelletPlacement.Split(StatusMark, StringSplitOptions.None).Length == 2
                : liquidPelletPlacement.StartsWith("You drop ", StringComparison.Ordinal) && liquidPelletPlacement.Contains("strangely")),
                "The original applied pellet changed its placement or default conversion text: " + liquidPelletPlacement);
            Console.WriteLine("Desalination: configured and constructor templates, actual inventory application, all three results and original liquid quantities passed.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            actor.Inventory = priorInventory;
            liquidPelletTarget = null;
            liquidPelletPlacement = null;
            liquidPellet = null;
        }
    }
}
