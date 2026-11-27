using System.Collections.Generic;
using System.IO;
using Console = System.Console;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using XRL;
using XRL.World;
using XRL.World.Parts;
using XRL.World.Skills;
using XRL.World.Units;

internal static partial class QuestPreviewProbe
{
    private static void VerifyGameObjectUnitArchive(bool chinese, string catalog)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        var locale = Blank<ModInfo>();
        locale.ID = ScopedStringLoadPatch.ModId;
        WithProbeStringLayer(chinese, () => new[] { standalone, catalog }, () =>
        {
            var effects = new GameObjectGolemQuestRandomUnit();
            foreach (int amount in new[] { 0, 1, 3 })
            {
                effects.Amount = amount;
                string expected = chinese ? amount + " 项随机效果" : amount + (amount == 1 ? " random effect" : " random effects");
                Check(effects.GetDescription() == expected && effects.GetDescription(Inscription: true) == null,
                    "The original golem effect count or inscription restriction changed.");
            }
            effects.Description = "{{C|Fixture effect}}";
            Check(effects.GetDescription() == effects.Description && effects.GetDescription(Inscription: true) == effects.Description,
                "An authored random-effect description was replaced.");
            Console.WriteLine("Archived random golem effects: zero, singular, plural, authored text and inscription parity.");

            foreach (var (tier, english, translated) in new[]
            {
                ("1d2", "low", "低阶"), ("1d3", "mid", "中阶"), ("1d5", "mid", "中阶"), ("1d6", "high", "高阶"),
            })
            {
                var unit = new GameObjectRelicUnit { Tier = tier };
                string expected = chinese ? "生成时携带一件" + translated + "遗物" : "Spawns with a " + english + "-tier relic";
                Check(unit.GetDescription() == expected && unit.GetDescription(Inscription: true) == expected && unit.Tier == tier,
                    "The original relic tier threshold or displayed description changed.");
            }
            Console.WriteLine("Archived relic unit: original dice maximum, three tier names and inscription parity.");

            VerifyGameObjectSkillUnitArchive(chinese);
            VerifyBaetylAndSecretUnitArchive(chinese);
            VerifyPartUnitArchive(chinese);
        }, locale, standaloneOnly: true);
    }

    private static void VerifyBaetylAndSecretUnitArchive(bool chinese)
    {
        foreach (string amount in new[] { "1", "0", "2-4", "1d3" })
        {
            var unit = new GameObjectBaetylUnit { Amount = amount, Tier = "1d2", Delay = true };
            string expected = chinese ? $"生成时携带 {amount} 份随机贝提尔奖励"
                : $"Spawns with {amount} random baetyl reward" + (amount == "1" ? "" : "s");
            Check(unit.GetDescription() == expected && unit.GetDescription(Inscription: true) == expected
                && unit.Amount == amount && unit.Tier == "1d2" && unit.Delay,
                "A random reward unit changed its dice, plurality, delayed grant or inscription.");
        }
        foreach (int amount in new[] { 0, 1, 4 })
        {
            var unit = new GameObjectSecretUnit { Amount = amount };
            string expected = chinese ? $"生成时揭示 {amount} 条秘密" : $"Reveals {amount} secrets on creation";
            Check(unit.GetDescription() == expected && unit.GetDescription(Inscription: true) == expected && unit.Amount == amount,
                "A secret unit changed its amount or original inscription.");
        }
        Console.WriteLine("Archived baetyl and secret units: native descriptions, singular amount, dice ranges and inscription.");
    }

    private static void VerifyPartUnitArchive(bool chinese)
    {
        const string confusion = "Immune to confusion";
        const string poison = "Immune to poison";
        const string rust = "Melee attacks cause 2-4 equipped enemy items to rust, starting with held items";
        const string sap = "Melee attacks drain 1 Toughness";
        const string inventory = "Inventory immune to rusting";
        const string equipment = "Equipment immune to rusting";
        const string both = "Inventory and equipment immune to rusting";
        const string stick = "Melee attacks cause enemies to get stuck";
        foreach (var (part, raw, reviewed) in new (IPart, string, string)[]
        {
            (new EffectResistance { Chance = 100, Effects = new[] { "Confusion" } }, confusion, "免疫混乱"),
            (new EffectResistance { Chance = 100, Effects = new[] { "Poison", "PoisonGasPoison" } }, poison, "免疫中毒"),
            (new RustOnHit { Chance = 100, Amount = "2-4", PreferPartType = "Hand", AffectInventory = false, AffectEquipment = true },
                rust, "近战攻击使敌人身上 2 至 4 件装备生锈，优先腐蚀手持物品"),
            (new SapOnPenetration { Chance = 100, Stat = "Toughness", Amount = "1", NaturalOnly = false }, sap, "近战攻击汲取 1 点体质"),
            (new Galvanized { Inventory = true, Equipment = false }, inventory, "随身物品不会生锈"),
            (new Galvanized { Inventory = false, Equipment = true }, equipment, "装备不会生锈"),
            (new Galvanized { Inventory = true, Equipment = true }, both, "随身物品和装备都不会生锈"),
            (new StickOnHit { Chance = 100, Duration = "5", SaveTarget = 15, SaveVs = "Stuck Restraint" }, stick, "近战攻击使敌人受困"),
            (new EffectResistance { Chance = 80, Effects = new[] { "Confusion" } }, confusion, confusion),
            (new EffectResistance { Chance = 100, Effects = new[] { "PoisonGasPoison", "Poison" } }, poison, poison),
            (new Galvanized { Inventory = false, Equipment = true }, both, both),
            (new StickOnHit { Chance = 100, Duration = "6", SaveTarget = 15, SaveVs = "Stuck Restraint" }, stick, stick),
            (new Galvanized(), "{{R|Authored resistance description}}", "{{R|Authored resistance description}}"),
        })
        {
            var unit = new GameObjectPartUnit { Part = part, Description = raw };
            Check(unit.GetDescription() == (chinese ? reviewed : raw)
                && unit.GetDescription(Inscription: true) == (chinese ? reviewed : raw)
                && unit.Description == raw && ReferenceEquals(unit.Part, part),
                "A part unit lost the archive's matching conditions, stored description or part identity: " + raw);
        }
        Console.WriteLine("Archived part units: eight native effect descriptions, exact part configuration and authored fallbacks.");
    }

    private static void VerifyGameObjectSkillUnitArchive(bool chinese)
    {
        var field = AccessTools.Field(typeof(SkillFactory), "_Factory");
        object saved = field.GetValue(null);
        var factory = Blank<SkillFactory>();
        factory.SkillByClass = new Dictionary<string, SkillEntry>();
        factory.PowersByClass = new Dictionary<string, PowerEntry>();
        const string skillKey = "FixtureSkillClass";
        const string powerKey = "FixturePowerClass";
        var skill = new SkillEntry { Class = skillKey, Name = "Fixture skill", BaseDisplayName = "试验技能",
            Powers = new Dictionary<string, PowerEntry>() };
        var power = new PowerEntry { Class = powerKey, Name = "Fixture power", BaseDisplayName = "试验能力" };
        factory.SkillByClass.Add(skillKey, skill);
        factory.PowersByClass.Add(powerKey, power);
        try
        {
            field.SetValue(null, factory);
            foreach (var (skillId, powerId, all, english, translated) in new[]
            {
                (skillKey, "*", true, skill.Name, skill.BaseDisplayName),
                (skillKey, "All", true, skill.Name, skill.BaseDisplayName),
                (skillKey, null, false, skill.Name, skill.BaseDisplayName),
                ("Unknown skill", powerKey, false, power.Name, power.BaseDisplayName),
                ("Unlisted technique", null, false, "Unlisted technique", "Unlisted technique"),
                (null, "Unlisted power", false, "Unlisted power", "Unlisted power"),
                ((string)null, (string)null, false, "", ""),
            })
            {
                var unit = new GameObjectSkillUnit { Skill = skillId, Power = powerId };
                string expected = (all ? "Has every " : "Has the ") + english + " skill";
                if (chinese)
                    expected = string.IsNullOrEmpty(translated) ? "掌握 技能"
                        : "掌握 " + translated + (all ? " 的全部技能" : " 技能");
                string shown = unit.GetDescription();
                Check(shown == expected && unit.GetDescription(Inscription: true) == expected
                    && unit.Skill == skillId && unit.Power == powerId,
                    $"The original skill description lost its group, ability name or unknown identity: {skillId}/{powerId} [{shown}] != [{expected}].");
            }
        }
        finally
        {
            field.SetValue(null, saved);
        }
        Console.WriteLine("Archived skill units: group, skill, power, unknown and empty names through the original descriptions.");
    }
}
