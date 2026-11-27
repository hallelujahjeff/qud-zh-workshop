using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using XRL;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Language;
using XRL.Rules;
using XRL.World;
using XRL.World.Capabilities;
using XRL.World.Units;

internal static partial class QuestPreviewProbe
{
    private static void VerifyUnitDetailArchiveDisplays(bool chinese, string catalog)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        var locale = Blank<ModInfo>();
        locale.ID = ScopedStringLoadPatch.ModId;
        WithProbeStringLayer(chinese, () => new[] { standalone, catalog }, () =>
        {
            VerifyArchivedAttributeUnits(chinese);
            VerifyArchivedMutationUnits(chinese);
            VerifyArchivedReputationUnits(chinese);
            VerifyArchivedArmorUnits(chinese);
            VerifyArchivedSavingThrowDescriptions(chinese);
        }, locale, standaloneOnly: true);
    }

    private static void VerifyArchivedAttributeUnits(bool chinese)
    {
        var stats = (StringMap<StatisticBlueprint>)AccessTools.Field(typeof(IFactory<StatisticBlueprint>), "Valid").GetValue(null);
        const string stat = "ArchiveAttributeUnitFixture";
        string name = chinese ? "移速" : "Move Speed";
        stats[stat] = new StatisticBlueprint { Name = stat, DisplayName = name, Inverse = true };
        try
        {
            foreach (var (key, percent, zh, en) in new[] {
                ("*", false, "所有属性 +4", "+4 to all stats"),
                ("aLL", true, "所有属性 +4%", "+4% to all stats"),
                (stat, false, name + " -4", "-4 " + name),
                (stat, true, name + " -4%", "-4% " + name),
                ("UnlistedArchiveAttributeFixture", false, "+4 ", null),
                ("UnlistedArchiveAttributeFixture", true, "+4% ", null),
            })
            {
                var unit = new GameObjectAttributeUnit { Attribute = key, Percent = percent, Value = 4 };
                string result = unit.GetDescription();
                Check((en == null ? result.TrimEnd() == zh.TrimEnd() : result == (chinese ? zh : en))
                    && unit.GetDescription(Inscription: true) == result && unit.Attribute == key && unit.Percent == percent && unit.Value == 4,
                    "The archived attribute unit lost its native sign, percent, raw fields, or inscription: " + result);
            }
        }
        finally { stats.Remove(stat); }
        Console.WriteLine("Archived attribute units: all six size and stat combinations, inverse sign and raw fields.");
    }

    private static void VerifyArchivedMutationUnits(bool chinese)
    {
        const string raw = "Fixture Mutation";
        const string translated = "{{Y|试验变异}}";
        var entry = new MutationEntry { Name = raw, BaseDisplayName = chinese ? translated : raw };
        var savedEntry = AccessTools.Field(typeof(GameObjectMutationUnit), "_Entry");
        foreach (var (name, showLevel, englishName, chineseName) in new[] {
            ((string)null, true, raw, translated), (raw, true, raw, translated), (raw, false, raw, translated),
            ("{{C|Authored mutation}}", true, "{{C|Authored mutation}}", "{{C|Authored mutation}}"),
        })
        {
            var unit = new GameObjectMutationUnit { Name = name, Level = 2, ShouldShowLevel = showLevel };
            savedEntry.SetValue(unit, entry);
            string expected = chinese ? (showLevel ? "2 级 " : "") + chineseName : englishName + (showLevel ? " at level 2" : "");
            Check(unit.GetDescription() == expected && unit.GetDescription(Inscription: true) == expected
                && unit.Name == (chinese ? name : name ?? raw) && unit.ShouldShowLevel == showLevel && unit.Level == 2,
                "The archived mutation unit lost its name, color, level gate, or raw identity.");
        }
        Console.WriteLine("Archived mutation units: stock translated names, custom color, optional level and original unit identity.");
    }

    private static void VerifyArchivedReputationUnits(bool chinese)
    {
        var faction = new Faction { Name = "ArchiveReputationFixture", _DisplayName = chinese ? "{{G|试验阵营}}" : "{{G|Fixture faction}}" };
        var unit = new GameObjectReputationUnit { Entry = faction };
        foreach (int amount in new[] { -6, 9 })
        {
            unit.Value = amount;
            string label = faction.GetFormattedName();
            string signed = amount < 0 ? amount.ToString() : "+" + amount;
            string expected = chinese ? "与 " + label + " 的声望 " + signed : signed + " reputation with " + label;
            Check(unit.GetDescription() == expected && unit.GetDescription(Inscription: true) == expected
                && unit.Faction == faction.Name && unit.Value == amount && unit.Entry == faction,
                "The reputation unit lost the original faction, color or signed amount.");
        }
        Console.WriteLine("Archived reputation units: signed amounts, original faction formatting and inscription parity.");
    }

    private static void VerifyArchivedArmorUnits(bool chinese)
    {
        var oldRandom = Stat.Rand;
        try
        {
            Stat.Rand = new Random(234);
            var expectedRandom = new Random(234);
            foreach (var (tier, english, translated) in new[] {
                ("2", "low", "低阶"), ("1d5", "low-to-mid", "低至中阶"), ("2d4", "low-to-high", "低至高阶"),
                ("3", "mid", "中阶"), ("3d2", "mid-to-high", "中至高阶"), ("6", "high", "高阶"),
            })
            foreach (bool gigantic in new[] { false, true })
            foreach (int amount in new[] { 1, 3 })
            {
                var unit = new GameObjectTieredArmorUnit { Tier = tier, Amount = amount, Gigantic = gigantic };
                string expected = chinese ? "生成时随机携带" + amount + "件" + (gigantic ? "巨型" : "") + translated + "护甲"
                    : "Spawns with " + amount + " random pieces of " + (gigantic ? "gigantic, " : "") + english + " tier armor";
                Check(unit.GetDescription() == expected && unit.GetDescription(Inscription: true) == expected
                    && unit.Tier == tier && unit.Amount == amount && unit.Gigantic == gigantic,
                    "The archived armor unit changed the native range, size or count.");
            }
            Check(Stat.Rand.Next() == expectedRandom.Next(), "An armor description rolled the game's random state.");
        }
        finally { Stat.Rand = oldRandom; }
        Console.WriteLine("Archived armor units: native tier ranges, ordinary and gigantic armor, count, inscription and RNG.");
    }

    private static void VerifyArchivedSavingThrowDescriptions(bool chinese)
    {
        var method = AccessTools.DeclaredMethod(typeof(SavingThrows), "SingleDesc");
        var cache = AccessTools.Field(typeof(SavingThrows), "VariantDescriptions");
        var prior = cache.GetValue(null);
        var scratch = new Dictionary<string, string>();
        var context = AccessTools.Method(typeof(StringsLoader), "ContextStrings");
        var poisonTerms = (StringMap<string>)context.Invoke(null, new object[] { "Saving Throw Vs Poison" });
        bool hadTerm = poisonTerms.TryGetValue("poison", out string priorTerm);
        try
        {
            cache.SetValue(null, scratch);
            if (chinese)
            {
                const string overrideText = "{{R|抗毒种类}}";
                poisonTerms["poison"] = overrideText;
                Check((string)method.Invoke(null, new object[] { "Poison" }) == overrideText
                    && scratch.TryGetValue("Poison", out string cached) && cached == overrideText,
                    "The localized generic default shadowed the exact native key or cached the wrong value.");
                scratch.Remove("Poison");
                poisonTerms.Remove("poison");
            }
            foreach (var (raw, original, display) in new[] {
                ("Poison", "poison", "中毒"), ("Disease", "disease", "疾病"),
                ("FixtureArchiveCategory", "fixture archive category", "fixture archive category"),
            })
                Check((string)method.Invoke(null, new object[] { raw }) == (chinese ? display : original)
                    && scratch[raw] == (chinese ? display : original), "The saving throw default changed source or fallback: " + raw);

            foreach (var (raw, original, display) in new[] { ("Poison", "poison", "中毒"), ("Disease", "disease", "疾病"), ("Stun", "stun", "震慑") })
            {
                string bare = "=vs.saveThrowVersusDefault=".StartReplace().SetArgument("vs", raw).ToString();
                string reviewed = "=vs.saveThrowVersusDefault:reviewZh=".StartReplace().SetArgument("vs", raw).ToString();
                Check(bare == original && reviewed == (chinese ? display : original), "The saving throw review mode changed its native raw key.");
            }
            var listType = AccessTools.Inner(typeof(SavingThrows), "SaveBonusTypeDescription");
            var generator = Activator.CreateInstance(listType, nonPublic: true);
            var generate = AccessTools.DeclaredMethod(listType, "Generate", new[] { typeof(string) });
            string Describe(string key) => (string)generate.Invoke(generator, new object[] { key });
            string originalList = "=list.andList=".StartReplace().SetArgument("list", new List<string> { "poison", "disease" }).ToString();
            string listed = Describe("Poison,Disease");
            Check(listed == (chinese ? "中毒、疾病" + StatusMark : originalList)
                && Describe("Poison") == (chinese ? "中毒" : "poison")
                && SavingThrows.VsList("Poison,Disease").SequenceEqual(new[] { "Poison", "Disease" }),
                "The original saving throw list lost a term, its list separator or its native raw values: " + listed);
            if (chinese)
            {
                const string scope = "Saving Throw Vs (List)";
                const string originalKey = "=list.andList=";
                var frames = (StringMap<string>)context.Invoke(null, new object[] { scope });
                string reviewedFrame = frames["List"];
                try
                {
                    frames["List"] = "{{C|=list.join:／=}}";
                    Check(Describe("Poison,Disease") == "{{C|中毒／疾病}}" && Describe("Poison") == "中毒",
                        "A reviewed list frame lost its original slots, color or list-only scope.");
                    frames.Remove("List");
                    string fallback = XRL.Language.Strings._T(scope, originalKey)
                        .SetArgument("list", new List<string> { "中毒", "疾病" }).ToString();
                    Check(Describe("Poison,Disease") == fallback, "A missing reviewed list frame lost its native fallback.");
                }
                finally
                {
                    frames["List"] = reviewedFrame;
                }
            }
            Console.WriteLine("Saving throw lists: native generator, reviewed enumerator, original raw terms and English fallback.");
        }
        finally
        {
            cache.SetValue(null, prior);
            if (hadTerm)
                poisonTerms["poison"] = priorTerm;
            else
                poisonTerms.Remove("poison");
        }
        Console.WriteLine("Saving throw description archive: exact native override, reviewed fallback, original key and cached value.");
    }
}
