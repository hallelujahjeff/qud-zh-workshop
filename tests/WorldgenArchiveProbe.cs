using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ConsoleLib.Console;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using XRL;
using XRL.Core;
using XRL.Rules;
using XRL.World;
using XRL.World.Biomes;
using XRL.World.Effects;
using XRL.World.Parts;
using XRL.World.ZoneBuilders;

internal static partial class QuestPreviewProbe
{
    private static void VerifyWorldgenArchive(bool chinese, string catalog)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        var mod = Blank<ModInfo>();
        mod.ID = ScopedStringLoadPatch.ModId;
        WithProbeStringLayer(chinese, () => new[] { standalone }, () =>
        {
            VerifyWorldgenProducers(chinese);
            VerifyMultipleItemNameFragments(chinese);
        }, mod, standaloneOnly: true);
        Console.WriteLine("Archived world generation: five stock producers, seven adjective variants, raw identity, RNG, and final display order.");
    }

    private static List<string> worldgenInfections;

    private static bool RecordWorldgenInfection(string InfectionBlueprint, ref bool __result)
    {
        worldgenInfections.Add(InfectionBlueprint);
        __result = true;
        return false;
    }

    private static GameObject WorldgenCreature()
    {
        var item = CookbookObject("Worldgen archive fixture", "fixture");
        item.GetBlueprint().Tags = new Dictionary<string, string>();
        AccessTools.Field(typeof(GameObjectBlueprint), "_Proper").SetValue(item.GetBlueprint(), false);
        return item;
    }

    private static string WorldgenName(GameObject item, bool sorting = false, int cutoff = int.MaxValue, bool baseOnly = false)
        => ColorUtility.StripFormatting(GetDisplayNameEvent.GetFor(item, item.Render.DisplayName, Cutoff: cutoff,
            AsIfKnown: true, NoConfusion: true, BaseOnly: baseOnly, ForSort: sorting));

    private static void VerifyWorldgenProducers(bool chinese)
    {
        const string source = "QudL10nLairAdjective:";
        const string infection = "QudL10nFungusInfectionBlueprint";
        const string blueprint = "FixtureFungusBlueprint";
        var saved = (XRLCore.Core, Stat.Rnd, Stat.Rand);
        var core = Blank<XRLCore>();
        var game = Blank<XRLGame>();
        core.Game = game;
        game.Player = new GamePlayer();
        game.ZoneManager = new ZoneManager(game);
        var zone = new Zone(2, 2) { ZoneID = "JoppaWorld.1.1.1.1.10" };
        worldgenInfections = new List<string>();
        var fixture = new Harmony("qud.zh.worldgen-archive-fixture");

        void Verify(GameObject item, string key, string owner, string projected)
        {
            var part = item.GetPart<DisplayNameAdjectives>();
            Check(part.AdjectiveDict.Count == 1 && part.AdjectiveDict[key] == 0 && item.GetStringProperty(source + key) == owner
                && item.Blueprint == "Worldgen archive fixture" && item.Render.DisplayName == "fixture",
                "A stock generator altered its stored adjective, source or blueprint: " + owner + "/" + key);
            string visible = WorldgenName(item);
            string sorting = WorldgenName(item, sorting: true);
            string cutoff = WorldgenName(item, cutoff: -500);
            string baseOnly = WorldgenName(item, baseOnly: true);
            Check(visible == (chinese ? projected : key) + " fixture"
                && sorting == key + " fixture" && cutoff == "fixture" && baseOnly == "fixture",
                "Unexpected visible, sort, cutoff or base-only output: " + string.Join(" / ", visible, sorting, cutoff, baseOnly));
            string stripped = item.GetDisplayName(AsIfKnown: true, NoConfusion: true, Stripped: true, Short: true);
            Check(stripped == (chinese ? projected : key) + " fixture", "Short/stripped display changed: " + stripped);
        }

        try
        {
            XRLCore.Core = core;
            zone.SetZoneProperty("relaxedbiomes", "true");
            fixture.Patch(AccessTools.DeclaredMethod(typeof(FungalSporeInfection), nameof(FungalSporeInfection.ApplyFungalInfection)),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(RecordWorldgenInfection)));

            var fungus = WorldgenCreature();
            FungusColonizedTemplate.Apply(fungus, blueprint, zone);
            Check(fungus.GetStringProperty(source + "fungus-ridden") == null && worldgenInfections.Count == 0,
                "The stock missing-body guard no longer prevents fungus generation.");
            fungus.AddPart(new Body { ParentObject = fungus }, DoRegistration: false);
            const int fungusSeed = 21232;
            Stat.Rand = Stat.Rnd = new Random(fungusSeed);
            var fungusRandom = new Random(fungusSeed);
            int calls = 2 + fungusRandom.Next(1, 5);
            FungusColonizedTemplate.Apply(fungus, blueprint, zone);
            Verify(fungus, "fungus-ridden", "FungusColonizedTemplate", "长满真菌");
            Check(fungus.GetStringProperty(infection) == blueprint && fungus.HasPart<FungusRiddenIconColor>()
                && worldgenInfections.SequenceEqual(Enumerable.Repeat(blueprint, calls))
                && Stat.Rnd.Next() == fungusRandom.Next(), "Fungus generation changed the infection blueprint or random draw.");

            var rank = WorldgenCreature();
            new AgolgotColumn().MutateObject(rank);
            Verify(rank, "rank", "AgolgotColumn", "腐臭");
            Check(rank.GetPart<Corpse>().CorpseBlueprint == "RankPool" && rank.GetPart<Corpse>().CorpseChance == 100
                && rank.GetPart<PoisonOnHit>().Chance == 50 && rank.GetPart<DiseaseOnHit>().Chance == 50
                && rank.GetPart<RustOnHit>().Chance == 50, "Agolgot changed creature attributes.");
            var blocked = WorldgenCreature();
            blocked.AddPart(new PoisonOnHit(), DoRegistration: false);
            new AgolgotColumn().MutateObject(blocked);
            Check(blocked.GetStringProperty(source + "rank") == null, "Agolgot tagged a creature the original producer skipped.");

            var conjoined = WorldgenCreature();
            new BethsaidaColumn().MutateObject(conjoined);
            Verify(conjoined, "conjoined", "BethsaidaColumn", "连体");
            Check(conjoined.GetPart<SplitOnDeath>().Blueprint == conjoined.Blueprint && conjoined.GetPart<SplitOnDeath>().Amount == "2",
                "Bethsaida changed the split blueprint or amount.");
            blocked = WorldgenCreature();
            blocked.AddPart(new SplitOnDeath(), DoRegistration: false);
            new BethsaidaColumn().MutateObject(blocked);
            Check(blocked.GetStringProperty(source + "conjoined") == null, "Bethsaida tagged a creature the original producer skipped.");

            var plasma = WorldgenCreature();
            new RermadonLair().MutateObject(plasma);
            Verify(plasma, "plasmatic", "RermadonLair", "等离子态");
            Check(plasma.GetPart<Corpse>().CorpseBlueprint == "Plasma1000" && plasma.GetPart<Corpse>().CorpseChance == 100,
                "Rermadon changed the corpse blueprint or chance.");
            blocked = WorldgenCreature();
            blocked.AddPart(new Corpse { CorpseBlueprint = "Plasma1000" }, DoRegistration: false);
            new RermadonLair().MutateObject(blocked);
            Check(blocked.GetStringProperty(source + "plasmatic") == null, "Rermadon tagged a creature the original producer skipped.");

            var variants = new[] { ("polarized", "偏振"), ("dazzling", "耀眼"), ("cryptic", "隐秘") };
            var seen = new HashSet<int>();
            for (int seed = 0; seed < 32 && seen.Count < variants.Length; seed++)
            {
                var reference = new Random(seed);
                int roll = reference.Next(1, 4);
                if (!seen.Add(roll))
                    continue;
                Stat.Rand = Stat.Rnd = new Random(seed);
                var hybrid = WorldgenCreature();
                new QasQonLair().MutateObject(hybrid);
                var (key, translated) = variants[roll - 1];
                Verify(hybrid, key, "QasQonLair", translated);
                Check(hybrid.HasPart<ForcePylon>() == (roll <= 2) && hybrid.HasPart<ConfuseOnHit>() == (roll >= 2)
                    && Stat.Rnd.Next() == reference.Next(), "Qas and Qon changed the original part or RNG selection.");
            }
            Check(seen.Count == variants.Length, "The random fixture did not exercise all Qas and Qon branches.");
            VerifyWorldgenPresentation(chinese, rank);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            (XRLCore.Core, Stat.Rnd, Stat.Rand) = saved;
            worldgenInfections = null;
        }
    }

    private static void VerifyWorldgenPresentation(bool chinese, GameObject rank)
    {
        var part = rank.GetPart<DisplayNameAdjectives>();
        part.RequireAdjective("zen", 0);
        part.RequireAdjective("恶臭的", 0);
        var display = new GetDisplayNameEvent { Object = rank, AsIfKnown = true };
        display.DB.Object = rank;
        display.DB.AddBase("fixture");
        display.DB.AddColor("Y");
        display.AddTag("{{R|tag}}");
        string shown = display.ProcessFor(rank);
        string sort = WorldgenName(rank, sorting: true);
        Check(display.DB.ContainsKey("rank") && display.DB.ContainsKey("恶臭的") && display.DB.ContainsKey("zen")
            && display.DB["rank"] == display.DB["zen"] && part.AdjectiveDict.Count == 3,
            "The generated adjective changed a lookup key or merged a same-display value.");
        string expected = chinese ? sort.Replace("rank", "腐臭") : sort;
        Check(shown == "{{Y|" + expected + "}} {{R|tag}}" && !shown.Contains(StatusMark)
            && sort.IndexOf("rank", StringComparison.Ordinal) < sort.IndexOf("zen", StringComparison.Ordinal),
            "The generated adjective changed order, tags or color: " + shown + " / " + sort);

        part.RemoveAdjective("zen");
        part.RemoveAdjective("恶臭的");
        var single = new GetDisplayNameEvent { Object = rank, AsIfKnown = true };
        single.DB.Object = rank;
        single.DB.AddColor("Y");
        Check(single.ProcessFor(rank) == "{{Y|" + (chinese ? "腐臭" : "rank") + "}}",
            "The adjective-only display does not use the archived short form.");
        part.RemoveAdjective("rank");
        Check(WorldgenName(rank) == "fixture", "A removed adjective reappeared via its source tag.");

        var plain = WorldgenCreature();
        plain.RequirePart<DisplayNameAdjectives>().RequireAdjective("rank");
        Check(WorldgenName(plain) == (chinese ? "恶臭的" : "rank") + " fixture",
            "An unrelated authored adjective used the archive-only source translation.");
    }

    private static void VerifyMultipleItemNameFragments(bool chinese)
    {
        const string blueprint = "AirCurrentMicrosensor";
        const string raw = "{{Y|air current microsensor}}";
        const string translated = "{{Y|微型气流传感器}}";
        const string tag = "{{R|fixture tag}}";

        string Render(string blueprintId, bool forSort = false, bool renamed = false, bool noReturn = false)
        {
            var item = CookbookObject(blueprintId, raw);
            item.GetBlueprint().Tags = new Dictionary<string, string>();
            AccessTools.Field(typeof(GameObjectBlueprint), "_Proper").SetValue(item.GetBlueprint(), false);
            if (renamed)
                item.SetIntProperty("Renamed", 1);
            var display = new GetDisplayNameEvent { Object = item, AsIfKnown = true, ForSort = forSort };
            display.DB.Object = item;
            display.DB.AddBase(raw);
            display.DB.AddColor("C");
            display.AddAdjective("weathered");
            display.AddTag(tag);
            string shown = display.ProcessFor(item, NoReturn: noReturn);
            Check(item.Render.DisplayName == raw && display.DB.PrimaryBase == raw && display.DB.ContainsKey(raw)
                && display.DB.ContainsKey("weathered") && display.DB.ContainsKey(tag),
                "A visible multi-fragment name changed an original name or description key.");
            return shown;
        }

        string Expected(string name) => "{{C|weathered " + name + "}} " + tag;
        Check(Render(blueprint) == Expected(chinese ? translated : raw)
            && Render(blueprint, forSort: true) == Expected(raw)
            && Render(blueprint, renamed: true) == Expected(raw)
            && Render("FixtureUnrelatedMicrosensor") == Expected(raw)
            && Render(blueprint, noReturn: true) == null,
            "The original multi-fragment formatter lost the scoped item name, color, placement or fallback.");
        Console.WriteLine("Multiple item name fragments: standalone scoped base, original adjective and outer tag, colors, sort and no-return paths.");
    }
}
