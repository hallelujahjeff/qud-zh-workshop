namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using HarmonyLib;
    using XRL;
    using XRL.Language;
    using XRL.World;
    using XRL.World.Parts;
    using XRL.World.Units;

    [HarmonyPatch]
    internal static class GameObjectUnitArchivePatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(GameObjectGolemQuestRandomUnit), nameof(GameObjectGolemQuestRandomUnit.GetDescription));
            yield return AccessTools.DeclaredMethod(typeof(GameObjectRelicUnit), nameof(GameObjectRelicUnit.GetDescription));
            yield return AccessTools.DeclaredMethod(typeof(GameObjectSkillUnit), nameof(GameObjectSkillUnit.GetDescription));
        }

        private static string RandomEffect(string format, object amount, object plural)
        {
            if (!QuestText.IsChinese)
                return string.Format(format, amount, plural);
            string key = (string)plural == "s" ? "=amount= random effects" : "=amount= random effect";
            return Strings._T("GameObjectGolemQuestRandomUnit Description", key).SetArgument("amount", amount, Silent: true).ToString();
        }

        private static string RelicTier(string prefix, string tier, string suffix)
        {
            string source = string.Concat(prefix, tier, suffix);
            return QuestText.IsChinese ? Strings._S("GameObjectRelicUnit Description", source) : source;
        }

        private static string SkillName(IPartEntry entry) => QuestText.IsChinese ? entry.GetDisplayName() : entry.Name;

        private static string Skill(string prefix, string name, string suffix)
        {
            if (!QuestText.IsChinese)
                return string.Concat(prefix, name, suffix);
            string key = prefix == "Has every " ? "Has every =skillName= skill" : "Has the =skillName= skill";
            return Strings._T("GameObjectSkillUnit Description", key).SetArgument("skillName", name ?? "", Silent: true).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var host = typeof(GameObjectUnitArchivePatch);
            if (original.DeclaringType == typeof(GameObjectGolemQuestRandomUnit))
            {
                var format = AccessTools.DeclaredMethod(typeof(string), nameof(string.Format), new[] { typeof(string), typeof(object), typeof(object) });
                var matches = code.Where(op => op.Calls(format)).ToArray();
                if (matches.Length == 1)
                    matches[0].operand = AccessTools.DeclaredMethod(host, nameof(RandomEffect));
                return code;
            }

            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var joins = code.Where(op => op.Calls(concat)).ToArray();
            if (original.DeclaringType == typeof(GameObjectRelicUnit))
            {
                if (joins.Length == 1)
                    joins[0].operand = AccessTools.DeclaredMethod(host, nameof(RelicTier));
                return code;
            }

            var field = AccessTools.DeclaredField(typeof(IPartEntry), nameof(IPartEntry.Name));
            var names = code.Where(op => op.LoadsField(field)).ToArray();
            if (joins.Length == 4 && names.Length == 3)
            {
                var renderName = AccessTools.DeclaredMethod(host, nameof(SkillName));
                foreach (var name in names)
                {
                    name.opcode = OpCodes.Call;
                    name.operand = renderName;
                }
                var renderSkill = AccessTools.DeclaredMethod(host, nameof(Skill));
                foreach (var join in joins)
                    join.operand = renderSkill;
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(GameObjectBaetylUnit), nameof(GameObjectBaetylUnit.GetDescription))]
    internal static class BaetylUnitArchivePatch
    {
        private static void Postfix(GameObjectBaetylUnit __instance, ref string __result)
        {
            string amount = __instance.Amount;
            const string singular = "Spawns with =amount= random baetyl reward";
            string key = amount == "1" ? singular : singular + "s";
            if (ClassicInterfaceText.Find("GameObjectBaetylUnit Description", key) is string frame)
                __result = frame.StartReplace().SetArgument("amount", amount, Silent: true).ToString();
        }
    }

    [HarmonyPatch(typeof(GameObjectSecretUnit), nameof(GameObjectSecretUnit.GetDescription))]
    internal static class SecretUnitArchivePatch
    {
        private static void Postfix(GameObjectSecretUnit __instance, ref string __result)
        {
            if (ClassicInterfaceText.Find("GameObjectSecretUnit Description", "Reveals =amount= secrets on creation") is string frame)
                __result = frame.StartReplace().SetArgument("amount", __instance.Amount, Silent: true).ToString();
        }
    }

    [HarmonyPatch(typeof(GameObjectPartUnit), nameof(GameObjectPartUnit.GetDescription))]
    internal static class PartUnitArchivePatch
    {
        private const string Rust = "Melee attacks cause 2-4 equipped enemy items to rust, starting with held items";
        private const string Rustproof = "QudL10n.LOC-008160";

        private static string Scope(IPart part, string source) => (part, source) switch
        {
            (EffectResistance { Chance: 100, Effects: var effects }, "Immune to confusion")
                when effects != null && effects.Length == 1 && effects[0] == "Confusion" => "QudL10n.TMP-F300-160-WINE",
            (EffectResistance { Chance: 100, Effects: var effects }, "Immune to poison")
                when effects != null && effects.Length == 2 && effects[0] == "Poison" && effects[1] == "PoisonGasPoison"
                => "QudL10n.TMP-G300-023-POISON",
            (RustOnHit { Chance: 100, Amount: "2-4", PreferPartType: "Hand", AffectInventory: false, AffectEquipment: true }, Rust)
                => "QudL10n.TMP-F300-160-SLUDGE",
            (SapOnPenetration { Chance: 100, Stat: "Toughness", Amount: "1", NaturalOnly: false }, "Melee attacks drain 1 Toughness")
                => "QudL10n.TMP-G300-023-TOUGHNESS",
            (Galvanized { Inventory: true, Equipment: true } galvanized, "Inventory and equipment immune to rusting")
                when galvanized.GetType() == typeof(Galvanized) => Rustproof,
            (Galvanized { Inventory: true, Equipment: false } galvanized, "Inventory immune to rusting")
                when galvanized.GetType() == typeof(Galvanized) => Rustproof,
            (Galvanized { Inventory: false } galvanized, "Equipment immune to rusting")
                when galvanized.GetType() == typeof(Galvanized) => Rustproof,
            (StickOnHit { Chance: 100, Duration: "5", SaveTarget: 15, SaveVs: "Stuck Restraint" } sticky,
                "Melee attacks cause enemies to get stuck") when sticky.GetType() == typeof(StickOnHit) => Rustproof,
            _ => null,
        };

        private static void Postfix(GameObjectPartUnit __instance, ref string __result)
        {
            if (QuestText.IsChinese && Scope(__instance.Part, __result) is string scope
                && ClassicInterfaceText.Find(scope, __result) is string text)
                __result = text;
        }
    }
}
