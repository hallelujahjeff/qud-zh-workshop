namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Runtime.CompilerServices;
    using System.Text.RegularExpressions;
    using Cysharp.Text;
    using HarmonyLib;
    using XRL;
    using XRL.Language;
    using XRL.World.AI.GoalHandlers;
    using XRL.World;
    using XRL.World.Anatomy;
    using XRL.World.ObjectBuilders;
    using XRL.World.Parts;
    using XRL.World.Skills;
    using XRL.World.Text;
    using XRL.World.Text.Attributes;

    [HarmonyPatch(typeof(AgolgotChord), nameof(AgolgotChord.AppendRules))]
    internal static class AgolgotChordRuleArchivePatch
    {
        private const string Scope = "QudL10n.LOC-008513";
        private const string Open = "\n• +";
        private const string Link = " arms with ";
        private const string Template = Open + "=armCountText=" + Link + "=behaviorName=";
        private static readonly ConditionalWeakTable<AgolgotChord, GameObjectBlueprint> Behaviors = new();

        private static string Remember(GameObjectBlueprint blueprint, AgolgotChord chord)
        {
            string raw = blueprint.CachedDisplayNameStripped;
            Behaviors.Remove(chord);
            Behaviors.Add(chord, blueprint);
            return raw;
        }

        private static void Append(TextBuilder target, AgolgotChord chord, string raw)
        {
            int count = chord.ArmPairs * 2;
            string template = ClassicInterfaceText.Find(Scope, Template);
            if (template == null)
            {
                target.Append(Open).Append(count).Append(Link).Append(raw);
                return;
            }
            Behaviors.TryGetValue(chord, out var blueprint);
            using var countText = TextBuilder.Get();
            target.Append(template.StartReplace()
                .SetArgument("armCountText", countText.Append(count).ToString())
                .SetArgument("behaviorName", blueprint?.CachedDisplayNameStripped ?? raw ?? "")
                .SetArgument("armCount", count)
                .SetArgument("behavior", blueprint)
                .ToString());
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var displayName = AccessTools.PropertyGetter(typeof(GameObjectBlueprint), nameof(GameObjectBlueprint.CachedDisplayNameStripped));
            var cache = AccessTools.DeclaredField(typeof(AgolgotChord), "DefaultBehaviorDesc");
            var appendText = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(string) });
            var appendCount = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(int) });
            var armPairs = AccessTools.PropertyGetter(typeof(AgolgotChord), nameof(AgolgotChord.ArmPairs));
            int nameAt = code.FindIndex(op => op.Calls(displayName));
            int tail = code.FindIndex(op => op.LoadsConstant(Open));
            if (nameAt < 0 || !PlaceNameGenerationPatch.Unlabelled(code[nameAt]) || tail < 1 || tail + 12 >= code.Count
                || code[tail - 1].opcode != OpCodes.Ldarg_1 || !code[tail + 1].Calls(appendText)
                || code[tail + 2].opcode != OpCodes.Ldarg_0 || !code[tail + 3].Calls(armPairs)
                || !code[tail + 4].LoadsConstant(2) || code[tail + 5].opcode != OpCodes.Mul || !code[tail + 6].Calls(appendCount)
                || !code[tail + 7].LoadsConstant(Link) || !code[tail + 8].Calls(appendText)
                || code[tail + 9].opcode != OpCodes.Ldarg_0 || !code[tail + 10].LoadsField(cache)
                || !code[tail + 11].Calls(appendText) || code[tail + 12].opcode != OpCodes.Pop
                || !code.Skip(tail).Take(13).All(PlaceNameGenerationPatch.Unlabelled))
                return code;
            code.RemoveRange(tail, 13);
            code.InsertRange(tail, new[] {
                CodeInstruction.LoadArgument(0), CodeInstruction.LoadArgument(0), new CodeInstruction(OpCodes.Ldfld, cache),
                CodeInstruction.Call(typeof(AgolgotChordRuleArchivePatch), nameof(Append)),
            });
            code[nameAt] = CodeInstruction.Call(typeof(AgolgotChordRuleArchivePatch), nameof(Remember));
            code.Insert(nameAt, CodeInstruction.LoadArgument(0));
            return code;
        }
    }

    [HarmonyPatch(typeof(EquipCharge), nameof(EquipCharge.HandleEvent), typeof(GetShortDescriptionEvent))]
    internal static class EquipChargeRuleDisplayPatch
    {
        private const string Open = "\n{{rules|Regains charge when ";
        private const string End = ".}}";
        private const string PropertyScope = "QudL10n.ItemEquipment.ChargeCondition";
        private static readonly string[] CombatSuffixes = {
            ", much more quickly while in combat", ", more quickly while in combat", ", much less quickly while in combat",
            ", less quickly while in combat", " not in combat", " in combat", "",
        };

        private static void Rule(TextBuilder text, int start, List<string> conditions, EquipCharge part)
        {
            if (!QuestText.IsChinese || start < 0 || start >= text.Length)
                return;
            string stock = text.ToString(start, text.Length - start);
            if (!stock.StartsWith(Open, StringComparison.Ordinal))
                return;
            string property = part.EquipperProperty;
            string description = part.PropertyConditionDescription;
            string clause = property == null ? "" : description != null ? " " + description : " by someone " + property;
            string suffix = CombatSuffixes.FirstOrDefault(value => stock.EndsWith(clause + value + End, StringComparison.Ordinal));
            if (suffix == null)
                return;
            string propertyKey = property == null ? "" : description != null ? " =conditionText=" : " by someone =conditionText=";
            string template = ClassicInterfaceText.Find("QudL10n.LOC-008424", Open + "=conditions=" + propertyKey + suffix + End);
            if (template == null)
                return;
            var labels = (conditions.Count == 0 ? new[] { "used in some indeterminate fashion" } : conditions.ToArray())
                .Select(label => ClassicInterfaceText.Compact("QudL10n EquipCharge Condition", label)).ToArray();
            string condition = labels.Length == 1 ? labels[0] : string.Join("、", labels.Take(labels.Length - 1)) + "或" + labels[^1];
            var builder = template.StartReplace().SetArgument("conditions", condition);
            string propertyText = "";
            if (property != null)
            {
                propertyText = description ?? ClassicInterfaceText.Find(PropertyScope, property)
                    ?? ClassicInterfaceText.Find(PropertyScope, "Other") ?? property;
                builder.SetArgument("conditionText", NativeParameterReplacers.StripRoundMarks(propertyText));
            }
            string rendered = builder.ToString();
            if (propertyText.EndsWith(CombatNoticeText.Mark, StringComparison.Ordinal))
                rendered += CombatNoticeText.Mark;
            text.Remove(start, stock.Length).Append(rendered);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            var append = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(string) });
            int first = code.FindIndex(op => op.LoadsConstant(Open));
            int last = code.FindIndex(op => op.LoadsConstant(End));
            if (first < 1 || last <= first || last + 2 >= code.Count || code[first - 1].opcode != OpCodes.Ldloc_0
                || !code[first + 1].Calls(append) || !code[last + 1].Calls(append) || code[last + 2].opcode != OpCodes.Pop)
                return code;
            var list = AccessTools.Constructor(typeof(List<string>), Type.EmptyTypes);
            if (!code.Skip(first + 1).Take(last - first).Select((op, i) => (op, at: first + i + 1))
                .Any(row => row.op.opcode == OpCodes.Newobj && Equals(row.op.operand, list) && code[row.at + 1].opcode == OpCodes.Stloc_1))
                return code;
            var start = generator.DeclareLocal(typeof(int));
            code.InsertRange(last + 2, new[] { new CodeInstruction(OpCodes.Dup).MoveLabelsFrom(code[last + 2]),
                new CodeInstruction(OpCodes.Ldloc, start), new CodeInstruction(OpCodes.Ldloc_1), new CodeInstruction(OpCodes.Ldarg_0),
                CodeInstruction.Call(typeof(EquipChargeRuleDisplayPatch), nameof(Rule)) });
            code.InsertRange(first, new[] { new CodeInstruction(OpCodes.Dup).MoveLabelsFrom(code[first]),
                new CodeInstruction(OpCodes.Ldfld, AccessTools.DeclaredField(typeof(TextBuilder), nameof(TextBuilder.Length))),
                new CodeInstruction(OpCodes.Stloc, start) });
            return code;
        }
    }

    [HarmonyPatch(typeof(HornsProperties), nameof(HornsProperties.HandleEvent), typeof(GetShortDescriptionEvent))]
    internal static class HornsRuleDisplayPatch
    {
        private const string Bleeding = "On penetration, this weapon causes bleeding: ";
        private const string Key = "+=toHit= to hit\n" + Bleeding + "=damage= damage per round; save difficulty =saveTarget=.";

        private static string Rule(string original, string damage, int saveTarget, int toHit)
            => ClassicInterfaceText.Find("QudL10n.LOC-008120", Key) is string template
                ? template.StartReplace().SetArgument("toHit", toHit).SetArgument("damage", damage ?? "")
                    .SetArgument("saveTarget", saveTarget).ToString() : original;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var append = AccessTools.DeclaredMethod(typeof(XRL.Extensions), nameof(XRL.Extensions.AppendRules), new[] { typeof(TextBuilder), typeof(string) });
            var attack = AccessTools.DeclaredMethod(typeof(HornsProperties), nameof(HornsProperties.GetToHitBonus), Type.EmptyTypes);
            var performance = AccessTools.DeclaredMethod(typeof(HornsProperties), "GetBleedingPerformance");
            int site = code.FindIndex(op => op.Calls(append));
            int bonus = code.FindIndex(op => op.Calls(attack));
            if (site > 0 && bonus >= 0 && code[bonus + 1].opcode == OpCodes.Stloc_3 && code.Any(op => op.Calls(performance))
                && code.Count(op => op.LoadsConstant(Bleeding)) == 1)
                code.InsertRange(site, new[] { new CodeInstruction(OpCodes.Ldloc_0).MoveLabelsFrom(code[site]),
                    new CodeInstruction(OpCodes.Ldloc_1), new CodeInstruction(OpCodes.Ldloc_3),
                    CodeInstruction.Call(typeof(HornsRuleDisplayPatch), nameof(Rule)) });
            return code;
        }
    }

    [HarmonyPatch(typeof(MissileWeapon), nameof(MissileWeapon.GetDetailedStats))]
    internal static class MissileWeaponRuleDisplayPatch
    {
        private const string Scope = "QudL10n.LOC-007953";
        private const string WeaponClass = "Weapon Class: ";
        private const string Penetration = "Projectiles fired with this weapon receive bonus penetration based on the wielder's ";
        private const string Ammo = "Multiple ammo used per shot: ";
        private const string Shots = "Multiple projectiles per shot: ";

        private static string Row(string raw)
        {
            string key = "\n" + raw;
            if (ClassicInterfaceText.Find(Scope, key) is string fixedText)
                return fixedText.StartsWith("\n", StringComparison.Ordinal) ? fixedText[1..] : fixedText;
            string text = null;
            if (raw.StartsWith(WeaponClass, StringComparison.Ordinal))
                text = CharacterSheetText.Frame(Scope, "\n" + WeaponClass + "=skill=", ("skill", raw[WeaponClass.Length..]));
            else if (raw.StartsWith(Penetration, StringComparison.Ordinal) && raw.EndsWith(".", StringComparison.Ordinal))
            {
                string stat = raw[Penetration.Length..^1];
                if (ClassicInterfaceText.Find(Scope, "\n" + Penetration + "=stat.exactStatKeyDisplay=.") is string frame)
                    text = frame.Replace("=stat.exactStatKeyDisplay", "=stat", StringComparison.Ordinal).StartReplace()
                        .SetArgument("stat", CharacterSheetText.StatName(stat) ?? stat).ToString();
            }
            else
            {
                string prefix = raw.StartsWith(Ammo, StringComparison.Ordinal) ? Ammo : raw.StartsWith(Shots, StringComparison.Ordinal) ? Shots : null;
                if (prefix != null)
                    text = CharacterSheetText.Frame(Scope, "\n" + prefix + "=countText=", ("countText", raw[prefix.Length..]), ("count", raw[prefix.Length..]));
            }
            return text != null && text.StartsWith("\n", StringComparison.Ordinal) ? text[1..] : raw;
        }

        private static void Postfix(ref string __result)
        {
            const string start = "{{rules|\n";
            if (!QuestText.IsChinese || __result == null || !__result.StartsWith(start, StringComparison.Ordinal)
                || !__result.EndsWith("}}", StringComparison.Ordinal))
                return;
            __result = start + string.Join("\n", __result[start.Length..^2].Split('\n').Select(Row)) + "}}";
        }
    }

    [HarmonyPatch(typeof(NavigationBonus), nameof(NavigationBonus.HandleEvent), typeof(GetShortDescriptionEvent))]
    internal static class NavigationRuleDisplayPatch
    {
        private const string Scope = "QudL10n.LOC-007873";
        private const string Open = "\n{{rules|";
        private static readonly string[] Headings = {
            "Chance of becoming lost ", "Chance of interesting encounters while traveling ",
            "Chance of encountering ", "Speed while traveling on the world map ",
        };
        private const string WorldMap = " on the world map ";
        private static readonly Regex Percentages = new(@"\A(?<title>.*)(?<verb> increased by | reduced by | adjusted by |increased by |reduced by )(?<first>[-+\d]+)%(?: to (?<last>[-+\d]+)%)?\.\z",
            RegexOptions.CultureInvariant);

        private static void Summarize(NavigationBonus navigation, TextBuilder text, int start, int rule)
        {
            if (QuestText.IsChinese && start >= 0 && start + Open.Length < text.Length)
            {
                string original = text.ToString(start + Open.Length, text.Length - start - Open.Length);
                var match = Percentages.Match(original);
                if (match.Success)
                {
                    var groups = match.Groups;
                    // Keep the original spacing and preserve both endpoints as the game calculated them.
                    string title = original[..groups["first"].Index];
                    string amountKey = groups["last"].Success ? "=first=% to =last=%." : "=amount=%.";
                    string terrain = "", encounter = "";
                    string terrainStart = rule switch { 0 or 3 => Headings[rule] + "in ", 1 => Headings[rule] + "through ", _ => "" };
                    if (terrainStart.Length > 0 && title.StartsWith(terrainStart, StringComparison.Ordinal))
                    {
                        int direction = groups["verb"].Index;
                        int end = rule == 1 ? title.LastIndexOf(WorldMap, StringComparison.Ordinal) : direction;
                        while (end > terrainStart.Length && title[end - 1] == ' ')
                            --end;
                        if (end > terrainStart.Length)
                        {
                            terrain = title[terrainStart.Length..end];
                            if (terrain != "certain terrain")
                                title = title[..terrainStart.Length] + "=terrainName=" + title[end..];
                        }
                    }
                    else if (rule == 2 && !string.IsNullOrEmpty(navigation.EncounterType)
                        && title.StartsWith(Headings[rule] + navigation.EncounterType + " while traveling ", StringComparison.Ordinal))
                    {
                        encounter = ClassicInterfaceText.Compact("QudL10n Navigation Encounter Type", navigation.EncounterType);
                        title = Headings[rule] + "=encounterName=" + title[(Headings[rule].Length + navigation.EncounterType.Length)..];
                    }
                    if (CharacterSheetText.Frame(Scope, title + amountKey, ("terrainName", terrain), ("encounterName", encounter),
                        ("amount", groups["first"].Value), ("first", groups["first"].Value), ("last", groups["last"].Value)) is string display)
                        text.Remove(start + Open.Length, original.Length).Append(display);
                }
            }
            navigation.AddStatusSummary(text);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            var summary = AccessTools.DeclaredMethod(typeof(IActivePart), nameof(IActivePart.AddStatusSummary), new[] { typeof(TextBuilder) });
            var append = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(string) });
            int[] headers = Enumerable.Range(0, code.Count - 1).Where(i => Headings.Any(heading => code[i].LoadsConstant(Open + heading))
                && code[i + 1].Calls(append)).ToArray();
            int[] summaries = Enumerable.Range(0, code.Count).Where(i => code[i].Calls(summary)).ToArray();
            if (headers.Length != Headings.Length || summaries.Length != headers.Length || Enumerable.Range(0, headers.Length)
                .Any(i => !code[headers[i]].LoadsConstant(Open + Headings[i]) || headers[i] >= summaries[i] || i > 0 && summaries[i - 1] >= headers[i]))
                return code;
            var length = generator.DeclareLocal(typeof(int));
            var field = AccessTools.DeclaredField(typeof(TextBuilder), nameof(TextBuilder.Length));
            var render = AccessTools.DeclaredMethod(typeof(NavigationRuleDisplayPatch), nameof(Summarize));
            for (int rule = headers.Length - 1; rule >= 0; --rule)
            {
                int write = summaries[rule];
                code[write].opcode = OpCodes.Call;
                code[write].operand = render;
                code.InsertRange(write, new[] { new CodeInstruction(OpCodes.Ldloc, length).MoveLabelsFrom(code[write]), new CodeInstruction(OpCodes.Ldc_I4, rule) });
                int read = headers[rule];
                code.InsertRange(read, new[] { new CodeInstruction(OpCodes.Dup).MoveLabelsFrom(code[read]), new CodeInstruction(OpCodes.Ldfld, field),
                    new CodeInstruction(OpCodes.Stloc, length) });
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(ElementalDamage), nameof(ElementalDamage.HandleEvent), typeof(GetShortDescriptionEvent))]
    internal static class ElementalWeaponDescriptionPatch
    {
        private const string Scope = "QudL10n.LOC-007949";

        private static string DamageType(ElementalDamage part)
        {
            string attributes = part.Attributes;
            if (attributes == null)
            {
                string blueprint = part.DamageBlueprint;
                string configured = null;
                if (string.IsNullOrEmpty(blueprint)
                    && part.ParentObject?.GetBlueprint()?.TryGetPartParameter<string>("ElementalDamage", "DamageBlueprint", out configured) == true)
                    blueprint = configured;
                if (!string.IsNullOrEmpty(blueprint) && XRL.Blueprints.DamageBlueprint.TryGet(blueprint, out var definition))
                    attributes = definition.AttributesString;
            }
            return attributes?.ToLower();
        }

        private static string Rule(string[] parts, int chance)
        {
            string damageType = parts[3];
            string fallback = damageType == null
                ? string.Concat(parts[0], parts[1], parts[4], parts[5], parts[6]) : string.Concat(parts);
            if (!QuestText.IsChinese)
                return fallback;
            string key = "This weapon deals =damage=" + (damageType == null ? "" : " =damageType=")
                + " damage on hit" + (chance < 100 ? " =chance=% of the time." : ".");
            if (ClassicInterfaceText.Find(Scope, key) is not string template)
                return fallback;
            var builder = template.StartReplace().SetArgument("damage", parts[1] ?? "");
            if (damageType != null)
                builder.SetArgument("damageType", ClassicInterfaceText.Find("QudL10n Elemental Damage Type", damageType) ?? damageType);
            if (chance < 100)
                builder.SetArgument("chance", chance);
            return builder.ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var append = AccessTools.DeclaredMethod(typeof(XRL.Extensions), nameof(XRL.Extensions.AppendRules), new[] { typeof(TextBuilder), typeof(string) });
            var attributes = AccessTools.DeclaredField(typeof(ElementalDamage), nameof(ElementalDamage.Attributes));
            var lower = AccessTools.Method(typeof(string), nameof(string.ToLower), Type.EmptyTypes);
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var chance = AccessTools.DeclaredMethod(typeof(ElementalDamage), "GetEffectiveChance");
            int start = code.FindIndex(op => op.LoadsConstant("This weapon deals "));
            if (start < 1)
                return code;
            int type = code.FindIndex(start + 1, op => op.LoadsField(attributes));
            int site = code.FindIndex(start + 1, op => op.Calls(concat));
            int chanceCall = code.FindIndex(op => op.Calls(chance));
            if (chanceCall < 0 || chanceCall + 1 >= start || code[chanceCall + 1].opcode != OpCodes.Stloc_2
                || type <= start || type + 1 >= site || site + 1 >= code.Count || !code[site + 1].Calls(append)
                || code[type - 1].opcode != OpCodes.Ldarg_0 || !code[type + 1].Calls(lower))
                return code;
            code[type].opcode = OpCodes.Nop;
            code[type].operand = null;
            code[type + 1].opcode = OpCodes.Call;
            code[type + 1].operand = AccessTools.DeclaredMethod(typeof(ElementalWeaponDescriptionPatch), nameof(DamageType));
            code[site].operand = AccessTools.DeclaredMethod(typeof(ElementalWeaponDescriptionPatch), nameof(Rule));
            code.Insert(site, new CodeInstruction(OpCodes.Ldloc_2).MoveLabelsFrom(code[site]));
            return code;
        }
    }

    internal static class CherubDisplayText
    {
        private const string Prefix = "QudL10n.ItemEquipment.";
        private const string BaseName = "QudNativeReview Cherub Base Name";
        private const string NameFrame = "QudL10n.LOC-011547";
        private static readonly Regex OrganicDescription = DescriptionPattern(CherubimSpawner.BaseDescription);
        private static readonly Regex MechanicalDescription = DescriptionPattern(CherubimSpawner.BaseMechanicalDescription);

        private static Regex DescriptionPattern(string template)
        {
            string pattern = Regex.Escape(template);
            foreach (string slot in new[] { "*skin*", "*creatureType*", "*features*" })
                pattern = pattern.Replace(Regex.Escape(slot), @"[^\r\n]+");
            return new Regex(@"\A" + pattern + @"\z", RegexOptions.CultureInvariant);
        }

        internal static bool IsCherub(GameObject item) => item.Blueprint?.EndsWith(" Cherub", StringComparison.Ordinal) == true;

        internal static string Name(GameObject item, string raw)
        {
            if (item.GetIntProperty("CherubimLock") == 1 && item.GetStringProperty("SpawnedFrom") == null
                && item.HasPart<HeatSelfOnFreeze>() && item.HasPart<ReflectProjectiles>()
                && ClassicInterfaceText.Find(Prefix + "GeneratedName.Hexacherub." + item.Blueprint, raw) is string hex)
                return hex;

            string prefix = raw.StartsWith("mechanical ", StringComparison.Ordinal) ? "mechanical " : "";
            string rest = raw[prefix.Length..];
            string species = ClassicInterfaceText.Find(BaseName, rest);
            if (species == null)
            {
                int split = rest.IndexOf(' ');
                if (split < 0 || ClassicInterfaceText.Find(BaseName, rest[(split + 1)..]) is not string type)
                    return null;
                prefix += rest[..(split + 1)];
                species = type;
            }
            return prefix.Length == 0 ? species : CharacterSheetText.Frame(NameFrame, prefix + "=baseName=", ("baseName", species));
        }

        internal static string Description(GameObject item, string raw)
        {
            if (!IsCherub(item))
                return null;
            string scope = Prefix + "CherubDescription." + item.Blueprint;
            string exact = ClassicInterfaceText.Find(scope, raw);
            if (exact != null || !raw.Any(character => character is >= '\u3400' and <= '\u9fff'))
                return exact;
            // The Workshop language pack supplies translated skin and feature fragments before the English frame is assembled.
            var pattern = item.Blueprint.StartsWith("Mechanical ", StringComparison.Ordinal) ? MechanicalDescription : OrganicDescription;
            return pattern.IsMatch(raw) ? ClassicInterfaceText.Find(scope, "Generated") : null;
        }

        internal static string Rules(string raw)
            => raw.StartsWith("\nThis creature belongs to the caste of ", StringComparison.Ordinal)
                ? ClassicInterfaceText.Find(Prefix + "CherubRules", raw) ?? raw : raw;
    }

    [HarmonyPatch(typeof(CherubimSpawner), nameof(CherubimSpawner.ReplaceDescription))]
    internal static class CherubDescriptionTypePatch
    {
        private static string TypeName(string name, int start, int length)
            => length < 0 && QuestText.IsChinese ? name : name.Substring(start, length);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            => instructions.MethodReplacer(AccessTools.DeclaredMethod(typeof(string), nameof(string.Substring),
                new[] { typeof(int), typeof(int) }), AccessTools.DeclaredMethod(typeof(CherubDescriptionTypePatch), nameof(TypeName)));
    }

    [HarmonyPatch(typeof(RulesDescription), nameof(RulesDescription.HandleEvent), new[] { typeof(GetShortDescriptionEvent) })]
    internal static class CherubRulesDisplayPatch
    {
        private static readonly Dictionary<string, string> GolemRules = new(StringComparer.Ordinal)
        {
            ["+50 to all resists"] = "QudL10n.QuestJournal.GolemRules",
            ["Two golems, each with one-third HP"] = "QudL10n.TMP-G300-007-CLONING-AGGREGATE",
            ["Immune to confusion"] = "QudL10n.TMP-F300-160-WINE",
            ["Melee attacks cause 2-4 equipped enemy items to rust, starting with held items"] = "QudL10n.TMP-F300-160-SLUDGE",
            ["Immune to poison"] = "QudL10n.TMP-G300-023-POISON",
            ["Melee attacks drain 1 Toughness"] = "QudL10n.TMP-G300-023-TOUGHNESS",
            ["Melee attacks cause enemies to get stuck"] = "QudL10n.LOC-008160",
            ["3 random body parts"] = "Golem Incantation Unit Body Parts",
            ["+75 to all resists"] = "Golem Incantation Unit Resist",
            ["+5 quickness, +20% HP, and +3 to all attributes for nearby followers"] = "Golem Incantation Unit Motivating Aura",
            ["Share effects of worn sultan mask"] = "Golem Incantation Unit Sultan",
        };

        private static string Present(string text, RulesDescription part)
        {
            if (QuestText.IsChinese && part.ParentObject?.HasTag("Golem") == true)
            {
                string[] lines = text.Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    bool carriageReturn = line.EndsWith("\r", StringComparison.Ordinal);
                    string key = carriageReturn ? line[..^1] : line;
                    if (GolemRules.TryGetValue(key, out string context) && ClassicInterfaceText.Find(context, key) is string localized)
                        lines[i] = carriageReturn ? localized + "\r" : localized;
                }
                text = string.Join("\n", lines);
            }
            return CherubDisplayText.Rules(text);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var append = AccessTools.DeclaredMethod(typeof(Extensions), nameof(Extensions.AppendRules),
                new[] { typeof(TextBuilder), typeof(string) });
            int site = code.FindIndex(op => op.Calls(append));
            if (site >= 0 && PlaceNameGenerationPatch.Unlabelled(code[site]))
                code.InsertRange(site, new[] { CodeInstruction.LoadArgument(0), CodeInstruction.Call(typeof(CherubRulesDisplayPatch), nameof(Present)) });
            return code;
        }
    }

    internal static class MechanicalDescriptionText
    {
        internal const string Scope = "QudL10n.ItemEquipment.GeneratedName.Roboticized";
        private const string Hum = "There is a low, persistent hum emanating outward.";
        private const string Ticking = "There is sharp, persistent ticking emanating outward.";

        internal static string Description(GameObject item, string raw)
        {
            if (!item.HasPart<Robot>())
                return null;
            const string native = "Roboticized ObjectBuilder - Postfix Description default";
            string defaultNotice = ClassicInterfaceText.Find(native, Hum) ?? Hum;
            string footer = raw.EndsWith(Ticking, StringComparison.Ordinal) ? Ticking
                : raw.EndsWith(Hum, StringComparison.Ordinal) ? Hum
                : raw.EndsWith(defaultNotice, StringComparison.Ordinal) ? defaultNotice : null;
            if (footer == null)
                return null;
            string separator = item.HasTag("VerseDescription") ? "\n\n" : " ";
            if (!raw.EndsWith(separator + footer, StringComparison.Ordinal)
                || ClassicInterfaceText.Find(Scope, footer == Ticking ? Ticking : Hum) is not string translated)
                return null;
            string body = raw[..^(separator.Length + footer.Length)];
            if (body.Length == 0)
                return translated;
            body = ClassicInterfaceText.Compact(DescriptionDisplayPatch.Scope, body);
            return body + separator + translated;
        }
    }

    [HarmonyPatch]
    internal static class EquipmentAdjectiveDisplayPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(DisplayNameAdjectives), nameof(DisplayNameAdjectives.HandleEvent),
                new[] { typeof(GetDisplayNameEvent) });
            yield return AccessTools.DeclaredMethod(typeof(SizeAdjective), nameof(SizeAdjective.HandleEvent),
                new[] { typeof(GetDisplayNameEvent) });
            yield return AccessTools.DeclaredMethod(typeof(CyberneticsHasRandomImplants), nameof(CyberneticsHasRandomImplants.HandleEvent),
                new[] { typeof(GetDisplayNameEvent) });
            yield return AccessTools.DeclaredMethod(typeof(ModJewelEncrusted), nameof(ModJewelEncrusted.HandleEvent),
                new[] { typeof(GetDisplayNameEvent) });
        }

        private static void Add(GetDisplayNameEvent display, string adjective, int order)
        {
            if (!display.ForSort && QuestText.IsChinese && !WorldgenArchiveAdjectivePatch.HasArchivedText(display.Object, adjective))
            {
                const string scope = "QudL10n.ItemEquipment.GeneratedName.StoredAdjective";
                if (adjective == "{{c|mechanical}}" && display.Object?.HasPart<Robot>() == true)
                    adjective = ClassicInterfaceText.Compact(MechanicalDescriptionText.Scope, adjective);
                if (adjective == "cryptic" && display.Object?.HasPart<NephilimCultistIconColor>() == true)
                    adjective = ClassicInterfaceText.Compact("QudL10n.WorldExploration.Feedback", adjective);
                adjective = ClassicInterfaceText.Compact(scope, adjective);
            }
            display.AddAdjective(adjective, order);
        }

        private static void Size(GetDisplayNameEvent display, string adjective, int priority, int order)
        {
            if (!display.ForSort)
                adjective = ClassicInterfaceText.Compact("QudL10n.ItemEquipment.SizeAdjective", adjective);
            display.ApplySizeAdjective(adjective, priority, order);
        }

        private static void Implant(GetDisplayNameEvent display, string adjective, int order)
            => display.AddAdjective(display.ForSort ? adjective : ClassicInterfaceText.Compact("Cybernetics RandomCyberImplant", adjective), order);

        private static void Jewel(GetDisplayNameEvent display, string adjective, int order)
        {
            const string source = "jewel-encrusted";
            if (!display.ForSort && adjective?.StartsWith("{{", StringComparison.Ordinal) == true
                && adjective.EndsWith(" sequence|" + source + "}}", StringComparison.Ordinal)
                && ClassicInterfaceText.Find("ModJewelEncrusted Display Adjective", source) is string localized)
                adjective = adjective[..^(source.Length + 2)] + NativeParameterReplacers.StripRoundMarks(localized) + "}}";
            display.AddAdjective(adjective, order);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            bool size = original.DeclaringType == typeof(SizeAdjective);
            string method = size ? nameof(GetDisplayNameEvent.ApplySizeAdjective) : nameof(GetDisplayNameEvent.AddAdjective);
            return instructions.MethodReplacer(AccessTools.DeclaredMethod(typeof(GetDisplayNameEvent), method),
                AccessTools.DeclaredMethod(typeof(EquipmentAdjectiveDisplayPatch), original.DeclaringType.Name switch
                {
                    nameof(SizeAdjective) => nameof(Size),
                    nameof(CyberneticsHasRandomImplants) => nameof(Implant),
                    nameof(ModJewelEncrusted) => nameof(Jewel),
                    _ => nameof(Add),
                }));
        }
    }

    [HarmonyPatch]
    internal static class ArchivedEquipmentRulePatch
    {
        private const string Have = "=item.exactProximal= =item.exactDescriptiveCategory==item.exactSpacedVerb:have= =note.signedNoteAmount= to =item.its= ";
        private const string Visage = "=amount.signed= reputation with =faction.factionName=";
        private static readonly (Type Owner, string Scope, string Key, string Anchor)[] Notes = {
            (typeof(NoteImprovedArmorValue), "QudL10n.LOC-007933", Have + "armor value.", " armor value."),
            (typeof(NoteImprovedDodgeValue), "QudL10n.LOC-007934", Have + "dodge value.", " dodge value."),
            (typeof(NoteImprovedSpeedPenalty), "QudL10n.LOC-007935", Have + "speed penalty.", " speed penalty."),
            (typeof(NoteReducedWeight), "QudL10n.LOC-007936", "=item.exactProximal= =item.exactDescriptiveCategory==item.exactSpacedVerb:weigh= =note.cardinalNoteAmount= =note.noteWeightUnit= less than usual.", " less than usual."),
            (typeof(NoteReducedLicensePoints), "QudL10n.LOC-007792", "=item.exactProximal= =item.exactDescriptiveCategory==item.exactSpacedVerb:cost= =note.cardinalNoteAmount= fewer license =note.noteLicensePointUnit= than usual to install.", " than usual to install."),
        };

        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (Type owner in Notes.Select(note => note.Owner).Append(typeof(CyberneticsCustomVisage)))
                yield return AccessTools.DeclaredMethod(owner, nameof(IPart.HandleEvent), new[] { typeof(GetShortDescriptionEvent) });
        }

        private static string Rule(string original, IPart note, string scope, string key)
            => ClassicInterfaceText.Find(scope, key) is string template
                ? template.StartReplace().SetArgument("item", note.ParentObject).SetArgument("note", note).ToString() : original;

        private static string Reputation(string amount, string middle, string faction)
        {
            string template = ClassicInterfaceText.Find("QudL10n.LOC-007783", Visage);
            return template == null ? string.Concat(amount, middle, faction)
                : template.Replace("=amount.signed=", "=amount=", StringComparison.Ordinal)
                    .Replace("=faction.factionName=", "=faction=", StringComparison.Ordinal).StartReplace()
                    .SetArgument("amount", amount).SetArgument("faction", faction).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var append = AccessTools.DeclaredMethod(typeof(XRL.Extensions), nameof(XRL.Extensions.AppendRules), new[] { typeof(TextBuilder), typeof(string) });
            int[] sites = Enumerable.Range(1, code.Count - 1).Where(i => code[i].Calls(append)).ToArray();
            if (sites.Length != 1)
                return code;
            int index = sites[0];
            var host = typeof(ArchivedEquipmentRulePatch);
            if (original.DeclaringType == typeof(CyberneticsCustomVisage))
            {
                var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
                if (code[index - 1].Calls(concat) && code.Take(index).Count(op => op.LoadsConstant(" reputation with ")) == 1)
                    code[index - 1].operand = AccessTools.DeclaredMethod(host, nameof(Reputation));
                return code;
            }
            var note = Notes.Single(row => row.Owner == original.DeclaringType);
            var join = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            if (index > 3 && code[index - 1].Calls(join) && code[index - 3].LoadsConstant(note.Anchor))
                code.InsertRange(index, new[] { new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code[index]),
                    new CodeInstruction(OpCodes.Ldstr, note.Scope), new CodeInstruction(OpCodes.Ldstr, note.Key), CodeInstruction.Call(host, nameof(Rule)) });
            return code;
        }
    }

    [HarmonyPatch(typeof(NoteExpandedSlots), nameof(NoteExpandedSlots.HandleEvent), new[] { typeof(GetShortDescriptionEvent) })]
    internal static class ExpandedEquipmentSlotsPatch
    {
        private const string Scope = "QudL10n.ItemEquipment.RelicSlots";

        private static string Rules(string original, NoteExpandedSlots part)
        {
            string template = ClassicInterfaceText.Find(Scope, "Additional equipment slots");
            if (template == null)
                return original;
            var slots = part.Slots.CachedCommaExpansion().Select(slot => ClassicInterfaceText.Compact(Scope, slot)).ToArray();
            return template.StartReplace().SetArgument("slots", slots).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var append = AccessTools.DeclaredMethod(typeof(Extensions), nameof(Extensions.AppendRules),
                new[] { typeof(TextBuilder), typeof(string) });
            int site = code.FindIndex(op => op.Calls(append));
            if (site > 0 && PlaceNameGenerationPatch.Unlabelled(code[site]))
                code.InsertRange(site, new[] { new CodeInstruction(OpCodes.Ldarg_0),
                    CodeInstruction.Call(typeof(ExpandedEquipmentSlotsPatch), nameof(Rules)) });
            return code;
        }
    }

    [HasVariableReplacer]
    public static class EquipmentDescriptionReplacers
    {
        [VariableReplacer(new[] { "signedNoteAmount" })]
        public static string SignedNote(VariableContext context, NoteImprovedArmorValue note) => note.Amount.Signed();

        [VariableReplacer(new[] { "signedNoteAmount" })]
        public static string SignedNote(VariableContext context, NoteImprovedDodgeValue note) => note.Amount.Signed();

        [VariableReplacer(new[] { "signedNoteAmount" })]
        public static string SignedNote(VariableContext context, NoteImprovedSpeedPenalty note) => note.Amount.Signed();

        [VariableReplacer(new[] { "cardinalNoteAmount" })]
        public static string CardinalNote(VariableContext context, NoteReducedWeight note) => Cardinal(context, note.Amount);

        [VariableReplacer(new[] { "cardinalNoteAmount" })]
        public static string CardinalNote(VariableContext context, NoteReducedLicensePoints note) => Cardinal(context, note.Amount);

        private static string Cardinal(VariableContext context, int amount) => context.HasParameter("reviewZh")
            ? amount.ToString(System.Globalization.CultureInfo.InvariantCulture) : Translator.Cardinal(amount);

        [VariablePostProcessor(new[] { "reviewZhTransmutationTerm" })]
        public static string TransmutationTerm(VariableContext context)
            => ClassicInterfaceText.Compact("QudL10n.ItemEquipment.TransmutationTerm",
                NativeParameterReplacers.StripRoundMarks(context.Value.ToString()));

        [VariablePostProcessor(new[] { "reviewZhMutationSnapshot" })]
        public static string MutationSnapshot(VariableContext context)
            => ClassicInterfaceText.Compact("QudL10n.ItemEquipment.MutationSnapshot",
                NativeParameterReplacers.StripRoundMarks(context.Value.ToString()));

        [VariablePostProcessor(new[] { "reviewZhBannerEffect", "reviewZhBannerFaction" })]
        public static string BannerTerm(VariableContext context)
            => ClassicInterfaceText.Compact("QudL10n.ItemEquipment.Banner", context.Value.ToString());
    }

    [HarmonyPatch(typeof(RegenTank), nameof(RegenTank.HandleEvent), new[] { typeof(GetShortDescriptionEvent) })]
    internal static class RegenTankDescriptionPatch
    {
        private const string Scope = "QudL10n.ItemEquipment.RegenTank";
        private const string StatusScope = "QudL10n.LOC-007837";
        private const string Insufficient = "{{K|insufficient ";

        private static string Status(string label, string status)
        {
            string key = label switch {
                "{{C|Rejuvenation status: }}" => "RejuvenationStatusLine",
                "{{C|Limb regeneration status: }}" => "LimbRegenerationStatusLine",
                _ => null,
            };
            if (ClassicInterfaceText.Find(Scope, key) is not string frame)
                return label + status;

            string shown = ClassicInterfaceText.Compact(StatusScope, status);
            if (status != null && status.StartsWith(Insufficient, StringComparison.Ordinal) && status.EndsWith("}}", StringComparison.Ordinal))
            {
                string liquid = ClassicInterfaceText.Compact(Scope, status[Insufficient.Length..^2]);
                shown = CharacterSheetText.Frame(StatusScope, "{{K|insufficient =liquidName=}}", ("liquidName", liquid)) ?? shown;
            }
            return frame.StartReplace().SetArgument("status", NativeParameterReplacers.StripRoundMarks(shown)).ToString();
        }

        private static string Rules(string text)
            => text == DefaultRules && ClassicInterfaceText.Find(Scope, "Rules") is string reviewed ? reviewed : text;

        private const string DefaultRules = "Rejuvenates health and regenerates lost body parts.\n"
            + "Must be filled with at least 100 drams of a liquid mixture that's at least 2/3rds convalessence to be fully functional.\n"
            + "If 1+ dram of cloning draught is present in the mixture, all lost body parts are regenerated over time and 1 dram of cloning draught is consumed. Excess cloning draught is not consumed.\n"
            + "Must be entered and waited inside for regeneration to take effect.";

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var calls = new[] { AccessTools.Method(typeof(RegenTank), nameof(RegenTank.GetRejuvenationStatusString)),
                AccessTools.Method(typeof(RegenTank), nameof(RegenTank.GetLimbRegenerationStatusString)) };
            var append = AccessTools.Method(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(string) });
            var status = Enumerable.Range(2, code.Count - 3).Where(i => calls.Any(code[i].Calls)
                && code[i - 2].Calls(append) && code[i - 1].IsLdarg(0) && code[i + 1].Calls(append)).ToArray();
            if (status.Length == calls.Length)
                foreach (int i in status.Reverse())
                {
                    code[i - 2].opcode = OpCodes.Nop;
                    code[i - 2].operand = null;
                    code.Insert(i + 1, CodeInstruction.Call(typeof(RegenTankDescriptionPatch), nameof(Status)));
                }

            var rules = AccessTools.Field(typeof(RegenTank), nameof(RegenTank.RulesDescription));
            int[] reads = Enumerable.Range(0, code.Count - 1).Where(i => code[i].LoadsField(rules)
                && code[i + 1].operand is MethodInfo method && method.Name == "AppendRules").ToArray();
            if (reads.Length == 1)
                code.Insert(reads[0] + 1, CodeInstruction.Call(typeof(RegenTankDescriptionPatch), nameof(Rules)));
            return code;
        }
    }

    [HarmonyPatch]
    internal static class TrainingBookNoticePatch
    {
        private const string Scope = "QudL10n.ItemEquipment.TrainingBook";

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.Method(typeof(TrainingBook), nameof(TrainingBook.HandleEvent), new[] { typeof(GetShortDescriptionEvent) }),
            AccessTools.Method(typeof(TrainingBook), nameof(TrainingBook.HandleEvent), new[] { typeof(InventoryActionEvent) }),
        };

        private static string Render(string original, TrainingBook book, string route)
        {
            if (!QuestText.IsChinese)
                return original;
            if (route == "Skill")
            {
                var factory = SkillFactory.Factory;
                IPartEntry entry;
                if (factory.SkillByClass.TryGetValue(book.Skill, out var skill))
                    entry = skill;
                else if (factory.PowersByClass.TryGetValue(book.Skill, out var power))
                    entry = power;
                else
                    return original;
                string name = NativeParameterReplacers.StripRoundMarks(entry.GetDisplayName());
                return CharacterSheetText.Frame(Scope, "Skill", ("skill", name)) ?? original;
            }
            string attribute = CharacterSheetText.StatName(book.Attribute) ?? book.Attribute;
            string scope = route == "Increased" ? "QudL10n.RightPanelLog.LOC-002802" : Scope;
            return CharacterSheetText.Frame(scope, route, ("attribute", attribute)) ?? original;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            bool description = original.GetParameters()[0].ParameterType == typeof(GetShortDescriptionEvent);
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), description ? new[] { typeof(string[]) }
                : new[] { typeof(string), typeof(string), typeof(string) });
            var sites = new List<(int Index, string Key)>();
            for (int i = 0; i < code.Count; i++)
            {
                string key = code[i].operand as string switch {
                    "Increases the " when description => "Attribute",
                    "Teaches " when description => "Skill",
                    "Your " when !description => "Increased",
                    _ => null,
                };
                if (key == null)
                    continue;
                int combined = code.FindIndex(i + 1, op => op.Calls(concat));
                if (combined > 0 && combined - i < 30)
                    sites.Add((combined + 1, key));
            }
            foreach (var (index, key) in sites.AsEnumerable().Reverse())
                code.InsertRange(index, new[] { new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldstr, key),
                    CodeInstruction.Call(typeof(TrainingBookNoticePatch), nameof(Render)) });
            return code;
        }
    }

    [HarmonyPatch]
    internal static class GraftekDescriptionPatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.Method(typeof(GraftekGraft), nameof(GraftekGraft.HandleEvent), new[] { typeof(GetDisplayNameEvent) }),
            AccessTools.Method(typeof(GraftekGraft), nameof(GraftekGraft.AddShortDescription)),
        };

        private static string Adjective(string raw, GetDisplayNameEvent e)
            => e.ForSort ? raw : ClassicInterfaceText.Compact("QudL10n.ItemEquipment.GraftekGraft", raw);

        private static string Description(string raw) => ClassicInterfaceText.Find("QudL10n.LOC-007735", raw) ?? raw;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            bool adjective = original.Name == nameof(GraftekGraft.HandleEvent);
            foreach (var op in instructions)
            {
                yield return op;
                if (op.opcode != OpCodes.Ldstr || op.operand is not string text)
                    continue;
                if (adjective && text is "grafted" or "cyberized" or "chromed")
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_1);
                    yield return CodeInstruction.Call(typeof(GraftekDescriptionPatch), nameof(Adjective));
                }
                else if (!adjective && text.StartsWith("\n", StringComparison.Ordinal))
                    yield return CodeInstruction.Call(typeof(GraftekDescriptionPatch), nameof(Description));
            }
        }
    }

    [HarmonyPatch(typeof(CyberneticsMedassistModule), nameof(CyberneticsMedassistModule.AppendCurrentLoadout))]
    internal static class MedassistLoadoutPatch
    {
        private const string Scope = "QudL10n.LOC-008475";
        private static string Header(string raw) => ClassicInterfaceText.Compact(Scope, raw);
        private static string Empty(string raw) => ClassicInterfaceText.Find(Scope, raw) ?? raw;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var op in instructions)
            {
                yield return op;
                if (op.LoadsConstant("\n{{c|Current loadout:}}"))
                    yield return CodeInstruction.Call(typeof(MedassistLoadoutPatch), nameof(Header));
                else if (op.LoadsConstant(" {{y|no injectors}}"))
                    yield return CodeInstruction.Call(typeof(MedassistLoadoutPatch), nameof(Empty));
            }
        }
    }

    [HarmonyPatch(typeof(Armor), nameof(Armor.HandleEvent), new[] { typeof(GetShortDescriptionEvent) })]
    internal static class ArmorRuleDisplayPatch
    {
        private const string Scope = "QudL10n.ItemEquipment.Armor";
        private static string Rule(string raw) => ClassicInterfaceText.Find(Scope, raw) ?? raw;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var op in instructions)
            {
                yield return op;
                if (op.opcode == OpCodes.Ldstr && op.operand is string text
                    && text.EndsWith(" being averaged across all body parts of the same type.", StringComparison.Ordinal))
                    yield return CodeInstruction.Call(typeof(ArmorRuleDisplayPatch), nameof(Rule));
            }
        }
    }

    [HarmonyPatch(typeof(Armor), "DescribeBonus")]
    internal static class ArmorBonusDisplayPatch
    {
        private const string Scope = "QudL10n Armor Bonus Label ";
        private const string Frames = "QudL10n.LOC-008168";
        private static string Label(string raw) => ClassicInterfaceText.Find(Scope + raw, raw) ?? raw;

        private static bool Render(TextBuilder target, int amount, string what, char positive, char negative, bool percent)
        {
            if (!QuestText.IsChinese)
                return false;
            string key = percent ? "\n{{=color=|=sign==amount=% =statName=}}" : "\n{{=color=|=sign==amount= =statName=}}";
            string text = CharacterSheetText.Frame(Frames, key, ("color", (amount > 0 ? positive : negative).ToString()),
                ("sign", amount > 0 ? "+" : ""), ("amount", amount.ToString()), ("statName", Label(what)));
            if (text == null)
                return false;
            target.Append(text);
            return true;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            var host = typeof(ArmorBonusDisplayPatch);
            var append = AccessTools.Method(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(string) });
            var visible = AccessTools.DeclaredMethod(typeof(ShouldDescribeStatBonusEvent), nameof(ShouldDescribeStatBonusEvent.Check));
            int start = code.FindIndex(op => op.LoadsConstant("\n{{")) - 1;
            int end = code.FindLastIndex(op => op.opcode == OpCodes.Ret);
            if (start < 2 || end != code.Count - 1 || !code[start].IsLdarg(1) || !code[start - 2].Calls(visible)
                || !code[start + 2].Calls(append) || !PlaceNameGenerationPatch.Unlabelled(code[start]))
                return code;
            int index = Enumerable.Range(1, code.Count - 1)
                .FirstOrDefault(i => code[i - 1].IsLdarg(3) && code[i].Calls(append));
            if (index > 0)
                code.Insert(index, CodeInstruction.Call(host, nameof(Label)).MoveLabelsFrom(code[index]));
            for (int i = 0; i < start; i++)
                if (code[i].opcode == OpCodes.Brfalse_S)
                    code[i].opcode = OpCodes.Brfalse;
            var done = generator.DefineLabel();
            code[^1].labels.Add(done);
            code.InsertRange(start, Enumerable.Range(1, 6).Select(argument => CodeInstruction.LoadArgument(argument))
                .Append(CodeInstruction.Call(host, nameof(Render))).Append(new CodeInstruction(OpCodes.Brtrue, done)));
            return code;
        }
    }

    internal static class SentientItemText
    {
        internal const string Scope = "QudL10n.ItemEquipment.Sentient";
        internal const string Feeling = "QudL10n.LOC-008130";

        internal static string Frame(string key, params (string Name, string Value)[] args)
            => CharacterSheetText.Frame(Scope, key, args);

        internal static string Attitude(SmartItem item, string attitude)
        {
            string[] parts = attitude.Split(':');
            if (parts[0] == "drink" && parts.Length > 1)
                return Frame("Drink", ("liquid", LiquidVolume.GetLiquid(parts[1])?.GetName() ?? parts[1]))
                    ?? item.FormatAttitude(attitude);
            if (parts[0] == "violence")
                return ClassicInterfaceText.Find(Scope, "Violence") ?? item.FormatAttitude(attitude);
            return NativeParameterReplacers.StripRoundMarks(item.FormatAttitude(attitude));
        }
    }

    [HarmonyPatch(typeof(SmartItem), nameof(SmartItem.HandleEvent), new[] { typeof(GetShortDescriptionEvent) })]
    internal static class SentientItemDescriptionPatch
    {
        internal static string FeelingText(string name, string feeling)
            => CharacterSheetText.Frame(SentientItemText.Feeling, feeling, ("name", name))
                ?? CharacterSheetText.Frame(SentientItemText.Feeling, "Other", ("name", name), ("feeling", feeling));

        private static bool AppendFeeling(SmartItem item, GetShortDescriptionEvent e)
        {
            if (!QuestText.IsChinese)
                return false;
            string text = FeelingText(item.Name ?? "", item.GetFeelingDescription() ?? "");
            if (text == null)
                return false;
            e.Postfix.Append(text);
            return true;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            var append = AccessTools.Method(typeof(SmartItem), nameof(SmartItem.AppendLikesAndDislikes));
            int preferences = code.FindIndex(op => op.Calls(append)) - 3;
            if (preferences <= 0 || !code[preferences].IsLdarg(0) || !code[preferences + 1].IsLdarg(1)
                || !code[0].IsLdarg(1))
                return code;

            Label next = generator.DefineLabel();
            code[preferences].labels.Add(next);
            code.InsertRange(0, new[] { new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code[0]),
                new CodeInstruction(OpCodes.Ldarg_1), CodeInstruction.Call(typeof(SentientItemDescriptionPatch), nameof(AppendFeeling)),
                new CodeInstruction(OpCodes.Brtrue, next) });
            return code;
        }
    }

    [HarmonyPatch(typeof(SmartItem), nameof(SmartItem.AppendLikesAndDislikes))]
    internal static class SentientItemPreferencesPatch
    {
        private static bool Prefix(SmartItem __instance, TextBuilder SB, ref string __result)
        {
            if (!QuestText.IsChinese)
                return true;
            var item = __instance;
            string key = item.Likes.Count == 0 ? (item.Dislikes.Count == 0 ? "None" : "Dislikes")
                : item.Dislikes.Count == 0 ? "Likes" : "Preferences";
            if (ClassicInterfaceText.Find(SentientItemText.Scope, key) == null)
                return true;
            string text = SentientItemText.Frame(key, ("name", item.Name ?? ""),
                ("likes", string.Join("、", item.Likes.Select(entry => SentientItemText.Attitude(item, entry)))),
                ("dislikes", string.Join("、", item.Dislikes.Select(entry => SentientItemText.Attitude(item, entry)))));
            __result = SB.Append(text).ToString();
            return false;
        }
    }

    [HarmonyPatch(typeof(SmartItem), nameof(SmartItem.HandleEvent), new[] { typeof(GetDisplayNameEvent) })]
    internal static class SentientItemAdjectivePatch
    {
        private static void AddAdjective(GetDisplayNameEvent e, string raw, int order, SmartItem item)
        {
            string text = QuestText.IsChinese && !e.ForSort
                ? SentientItemText.Frame("NamedItem", ("name", item.Name ?? "")) : null;
            e.AddAdjective(text ?? raw, order);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var append = AccessTools.Method(typeof(GetDisplayNameEvent), nameof(GetDisplayNameEvent.AddAdjective));
            foreach (var op in instructions)
            {
                if (op.Calls(append))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(op);
                    op.opcode = OpCodes.Call;
                    op.operand = AccessTools.Method(typeof(SentientItemAdjectivePatch), nameof(AddAdjective));
                }
                yield return op;
            }
        }
    }

    [HarmonyPatch(typeof(GetDisplayNameEvent), nameof(GetDisplayNameEvent.GetFor))]
    internal static class PitInspectionNamePatch
    {
        internal const string Scope = "QudL10n.WorldExploration.PitInspection";

        private static void Prefix(GameObject Object, ref string Base, bool ForSort)
        {
            if (!ForSort && (Base is "open air" or "craggy ledge") && Base == Object?.Render?.DisplayName
                && Object.HasPart<PitMaterial>() && ClassicInterfaceText.Find(Scope, Base) is string name)
                Base = name;
        }
    }

    [HarmonyPatch(typeof(CreatureRegionSpice), nameof(CreatureRegionSpice.Apply))]
    internal static class RegionalCreatureDisplayPatch
    {
        private const string Prefix = "QudL10n.WorldExploration.RegionalCreature.";
        private const string StoredSource = "QudZh.RegionalCreature.Source";
        private const string StoredDisplay = "QudZh.RegionalCreature.Display";

        private static bool IsRegional(GameObject creature)
            => creature.Blueprint?.StartsWith("Chiliad Creature ", StringComparison.Ordinal) == true;

        internal static string Name(GameObject creature, string raw) => IsRegional(creature)
            && ClassicInterfaceText.Find(Prefix + "Name." + creature.Blueprint, raw) is string display
                ? NativeParameterReplacers.StripRoundMarks(display) : null;

        internal static string Inspection(GameObject creature, string raw) => IsRegional(creature) && creature.GetStringProperty(StoredSource) == raw
            ? creature.GetStringProperty(StoredDisplay) : null;

        private static void Record(GameObject creature, Description description, string seed, string adjective, string noun,
            string locale, string cast, string[] features)
        {
            if (!QuestText.IsChinese || !IsRegional(creature) || string.IsNullOrEmpty(seed)
                || ClassicInterfaceText.Find(Prefix + "Description", "Description") is not string frame)
                return;
            string Text(string key, string value) => ClassicInterfaceText.Compact(Prefix + key, value);
            string body = Text("Base." + creature.Blueprint, seed).StartReplace().SetSubject(creature)
                .SetArgument("creatureRegionAdjective", Text("Adjective", adjective), Silent: true)
                .SetArgument("creatureRegionNoun", Text("Noun", noun), Silent: true).ToString();
            string detail = frame.StartReplace().SetArgument("locale", Text("Locale", locale), Silent: true)
                .SetArgument("cast", Text("Cast", cast), Silent: true)
                .SetArgument("features", string.Join("、", features.Select(feature => Text("Feature." + creature.Blueprint, feature))), Silent: true).ToString();
            creature.SetStringProperty(StoredSource, description._Short);
            creature.SetStringProperty(StoredDisplay, body + detail);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            var description = AccessTools.DeclaredField(typeof(Description), nameof(Description._Short));
            var set = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument), new[] { typeof(string), typeof(object), typeof(bool) });
            int seed = code.FindIndex(op => op.LoadsField(description));
            int save = code.FindIndex(op => op.StoresField(description));
            if (seed <= 0 || save <= seed || !code[seed - 1].IsLdloc() || !PlaceNameGenerationPatch.Unlabelled(code[seed + 1]))
                return code;
            var variables = new[] { "creatureRegionAdjective", "creatureRegionNoun", "locale", "cast", "fragments" };
            var locals = variables.Select(name => code.FindLastIndex(save - 3, op => op.LoadsConstant(name))).ToArray();
            if (locals.Any(i => i <= seed || !code[i + 1].IsLdloc() || !code[i + 3].Calls(set)))
                return code;
            var original = generator.DeclareLocal(typeof(string));
            var prepare = new List<CodeInstruction> { CodeInstruction.LoadArgument(1), CodeInstruction.LoadLocal(code[seed - 1].LocalIndex()),
                new CodeInstruction(OpCodes.Ldloc, original) };
            prepare.AddRange(locals.Select(i => CodeInstruction.LoadLocal(code[i + 1].LocalIndex())));
            prepare.Add(CodeInstruction.Call(typeof(RegionalCreatureDisplayPatch), nameof(Record)));
            code.InsertRange(save + 1, prepare);
            code.InsertRange(seed + 1, new[] { new CodeInstruction(OpCodes.Dup), new CodeInstruction(OpCodes.Stloc, original) });
            return code;
        }
    }

    [HarmonyPatch(typeof(Description), nameof(Description.GetShortDescription))]
    internal static class DescriptionDisplayPatch
    {
        internal const string Scope = "QudNativeReview Description Short";
        private static readonly string[] EskhindClueEndings = {
            " Eskhind is favoring a leg.",
            " 埃斯欣德在护着一条腿。",
        };
        private static readonly string[] KesehindClueEndings = {
            " Kesehind's armor has bloodstains that he failed to remove. ",
            " Kesehind's armor has bloodstains that he failed to remove.",
            " 凯塞金德的盔甲上有他没擦掉的血迹。",
        };

        private static string SeveredLimb(GameObject item, string raw)
        {
            if (item.GetPart<DismemberedProperties>() is not { BodyPart: { } part } limb
                || string.IsNullOrEmpty(part.Name) || string.IsNullOrEmpty(limb.SourceBlood)
                || !ScopedStringLoadPatch.TryGet("QudL10n.CombatDamage.SeveredLimb", "Stock", out string frame))
                return null;
            string id = XRL.World.Effects.Bleeding.GetPrimaryLiquidNameForLiquidSpecification(limb.SourceBlood);
            if (LiquidVolume.GetLiquid(id) is not { } liquid)
                return null;
            string liquidName = NativeParameterReplacers.StripRoundMarks(liquid.GetName());
            string prefix = "Dried " + id + " crusts on the severed " + part.Name + " of ";
            string suffix = ".";
            if (!raw.StartsWith(prefix, StringComparison.Ordinal))
            {
                prefix = "干涸的 " + id + " 在 ";
                if (!raw.StartsWith(prefix, StringComparison.Ordinal))
                    prefix = "干涸的 " + liquidName + " 在 ";
                suffix = " 断落的 " + part.Name + " 上结成了硬壳。";
            }
            if (!raw.StartsWith(prefix, StringComparison.Ordinal) || !raw.EndsWith(suffix, StringComparison.Ordinal)
                || raw.Length <= prefix.Length + suffix.Length)
                return null;
            string owner = NarrativeDisplayPatch.Reference(raw[prefix.Length..^suffix.Length]);
            return frame.StartReplace()
                .SetArgument("liquid", liquidName, Silent: true)
                .SetArgument("owner", QuestText.BlueprintName(limb.SourceBlueprint, owner), Silent: true)
                .SetArgument("limb", MissingLimbsDisplayPatch.PartName(part), Silent: true).ToString();
        }

        private static string CryptWall(GameObject wall, string raw)
        {
            if (wall.Blueprint?.StartsWith("CryptWall", StringComparison.Ordinal) != true)
                return null;
            int start = raw.LastIndexOf("In tracery around the margins, ", StringComparison.Ordinal);
            if (start < 0)
                start = raw.LastIndexOf(' ') + 1;
            if (start > 0 && raw[start - 1] != ' ')
                return null;
            string frame = ClassicInterfaceText.Find("QudL10n.WorldExploration.CryptWall", raw[start..]);
            if (frame == null)
                return null;
            string body = raw[..start].TrimEnd();
            string shown = body.Length == 0 ? body : GeneratedObjectText.Description(wall, body) ?? ClassicInterfaceText.Find(Scope, body) ?? body;
            return frame.StartReplace().SetArgument("wall", NativeParameterReplacers.StripRoundMarks(shown), Silent: true).ToString();
        }

        private static string HindrenClue(GameObject item, string raw)
        {
            (string[] endings, string scope) = item.Blueprint switch {
                "Eskhind" => (EskhindClueEndings, "KithAndKinGameState MotiveEvidence Esk LookText 1"),
                "Kesehind" => (KesehindClueEndings, "KithAndKinGameState MotiveEvidence Kese LookText 1"),
                _ => (null, null),
            };
            if (endings == null || !item.HasPart<HindrenClueItem>())
                return null;

            string key = endings[0].Substring(1);
            string native = ClassicInterfaceText.Find(scope, key);
            string clue = ScopedStringLoadPatch.TryGet("QudL10n.QuestJournal.InvestigationClue", key, out string reviewed)
                && !string.IsNullOrEmpty(reviewed) ? reviewed : native;
            if (clue == null)
                return null;
            string plain = NativeParameterReplacers.StripRoundMarks(clue);
            string ending = endings.FirstOrDefault(value => raw.EndsWith(value, StringComparison.Ordinal));
            if (ending == null)
            {
                ending = new[] { native, clue, plain }.Where(value => value != null)
                    .Select(value => " " + value).FirstOrDefault(value => raw.EndsWith(value, StringComparison.Ordinal));
                if (ending == null)
                    return null;
            }
            string body = raw.Substring(0, raw.Length - ending.Length);
            return (ScopedStringLoadPatch.TryGet(Scope, body, out string description) ? description : body) + " " + plain;
        }

        private static string Project(string raw, Description description, bool known)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(raw))
                return raw;
            if (raw == "A really ugly specimen." && ClassicInterfaceText.Find("Description Default Text", raw) is string defaultText)
                return defaultText;
            if (raw == description._Short && description.ParentObject is GameObject parent
                && (CherubDisplayText.Description(parent, raw) ?? MechanicalDescriptionText.Description(parent, raw)
                    ?? (known ? CodaStructurePatch.StoredWallDescription(parent, raw) : null)
                    ?? CryptWall(parent, raw) ?? RegionalCreatureDisplayPatch.Inspection(parent, raw)
                    ?? (known ? HindrenClue(parent, raw) : null)
                    ?? SeveredLimb(parent, raw)
                    ?? GeneratedObjectText.Description(parent, raw)) is string generated)
                return generated;
            if (raw == "Ground material splinters and opens onto a void." && description.ParentObject?.HasPart<PitMaterial>() == true
                && ClassicInterfaceText.Find(PitInspectionNamePatch.Scope, raw) is string pit)
                return pit;
            if (description.ParentObject?.GetStringProperty("EvilTwin") == "true"
                && ScopedStringLoadPatch.TryGet("QudL10n.CombatDamage.TwinInspection", raw, out string twin))
                return twin;
            if (description.ParentObject?.Blueprint is "Molting Basilisk" or "Molting Basilisk Husk"
                && ClassicInterfaceText.Find("QudL10n.LOC-011712", raw) is string basilisk)
                return basilisk;
            return ClassicInterfaceText.Find(Scope, raw) ?? raw;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var parameters = new[] { typeof(GameObject), typeof(string), typeof(string), typeof(bool) };
            var known = AccessTools.Method(typeof(GetShortDescriptionEvent), nameof(GetShortDescriptionEvent.FromPool), parameters);
            var unknown = AccessTools.Method(typeof(GetUnknownShortDescriptionEvent), nameof(GetUnknownShortDescriptionEvent.FromPool), parameters);
            int[] sites = Enumerable.Range(2, code.Count - 2)
                .Where(i => code[i].Calls(known) || code[i].Calls(unknown)).ToArray();
            if (sites.Length != 3 || sites.Count(i => code[i].Calls(known)) != 1
                || sites.Any(i => !code[i - 2].IsLdarg(3) || !code[i - 1].IsLdarg(1)
                    || code[i - 2].blocks.Count != 0))
                return code;
            foreach (int i in sites.Reverse())
            {
                var loadDescription = new CodeInstruction(OpCodes.Ldarg_0);
                loadDescription.labels.AddRange(code[i - 2].labels);
                code[i - 2].labels.Clear();
                code.InsertRange(i - 2, new[] {
                    loadDescription,
                    new CodeInstruction(code[i].Calls(known) ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0),
                    CodeInstruction.Call(typeof(DescriptionDisplayPatch), nameof(Project)),
                });
            }
            return code;
        }
    }

    [HasVariableReplacer(Lang = "zh")]
    public static class InspectionReplacers
    {
        [VariableReplacer(new[] { "reviewZhInspectEffect" })]
        public static string EffectDescription(VariableContext context, Effect effect)
        {
            string original = effect.GetDescription();
            if (string.IsNullOrEmpty(original))
                return original;
            string display = AbilityStatusText.ProjectEffectDescription(effect, original);
            return display == original ? original : NativeParameterReplacers.StripRoundMarks(display) + "〔第2轮〕";
        }

        [VariableReplacer(new[] { "reviewZhInspectGender" })]
        public static string GenderName(VariableContext context, Gender gender)
            => ChargenDisplayText.Choice(gender, gender.Name);

        [VariableReplacer(new[] { "reviewZhImplantSlots" })]
        public static string ImplantSlots(VariableContext context, IReadOnlyList<string> slots)
            => string.Join("、", slots.Select(slot => NativeParameterReplacers.DescribePart(slot.Trim(), concise: true, out string text) ? text : slot));
    }

    internal static class ImplantSoftwareText
    {
        internal static bool TrySchemaTerms(string category, string tier, out string categoryText, out string tierText)
        {
            categoryText = tierText = null;
            return !string.IsNullOrEmpty(category)
                && Strings.TryGetString("QudL10n Schemasoft Category Title", category.ToLowerInvariant(), out categoryText)
                && Strings.TryGetString("QudL10n Schemasoft Tier Title", tier.ToLowerInvariant(), out tierText);
        }

        internal static XRL.IBaseSkillEntry FindSkill(string skill)
        {
            if (string.IsNullOrEmpty(skill))
                return null;
            var factory = SkillFactory.Factory;
            return factory.SkillByClass.TryGetValue(skill, out var entry) ? (XRL.IBaseSkillEntry)entry
                : factory.PowersByClass.TryGetValue(skill, out var power) ? power : null;
        }

        internal static string SkillLabel(XRL.IBaseSkillEntry entry)
        {
            string display = entry.GetDisplayName();
            if (string.IsNullOrEmpty(display) || display == entry.Name)
                display = Strings._S("QudL10n DataDisk Skill Fallback", entry.Name);
            return NativeParameterReplacers.StripRoundMarks(display);
        }
    }

    [HarmonyPatch(typeof(CyberneticsBaseItem), nameof(CyberneticsBaseItem.HandleEvent), new[] { typeof(GetShortDescriptionEvent) })]
    internal static class ImplantBehaviorDescriptionPatch
    {
        private const string Scope = "QudL10n.ItemEquipment.CyberneticBehavior.";
        internal const string RuleScope = "QudL10n.ItemEquipment.CyberneticRules";

        private static string Project(string rendered, CyberneticsBaseItem implant)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(rendered) || implant.ParentObject is not GameObject item)
                return rendered;
            string source = implant.BehaviorDescription;
            if (!string.IsNullOrEmpty(source) && Strings.TryGetString(Scope + item.Blueprint, source, out string display)
                && !string.IsNullOrEmpty(display))
            {
                int end = source.TrimEnd('\r', '\n').Length;
                string prefix = source.EndsWith("\n", StringComparison.Ordinal) ? source : source + "\n";
                if (rendered == source || rendered.StartsWith(prefix, StringComparison.Ordinal))
                    rendered = display + rendered[end..];
            }
            return ProjectEventLines(rendered, item);
        }

        private static string ProjectEventLines(string rendered, GameObject item)
        {
            var schema = item.GetPart<CyberneticsSchemasoft>();
            string single = item.GetPart<CyberneticsSingleSkillsoft>()?.Skill;
            string tree = item.GetPart<CyberneticsTreeSkillsoft>()?.Skill;
            bool stat = item.GetPart<CyberneticsStatModifier>() != null;
            if (schema == null && string.IsNullOrEmpty(single) && string.IsNullOrEmpty(tree) && !stat)
                return rendered;

            // The event has already applied its replacement, deduplication, and append order.
            string[] lines = rendered.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (schema != null && line.StartsWith("You gain access to every schematic of ", StringComparison.Ordinal))
                    lines[i] = Schema(line, schema);
                else if (!string.IsNullOrEmpty(single) && line.StartsWith("You gain the skill ", StringComparison.Ordinal))
                    lines[i] = Skill(line, single, tree: false);
                else if (!string.IsNullOrEmpty(tree) && line.StartsWith("You gain access to the ", StringComparison.Ordinal))
                    lines[i] = Skill(line, tree, tree: true);
                else if (stat && line.StartsWith("[error in ", StringComparison.Ordinal) && line.EndsWith("]", StringComparison.Ordinal)
                    && Strings.TryGetString(RuleScope, "StatError", out string error))
                    lines[i] = error.StartReplace().SetArgument("entry", line[10..^1], Silent: true).ToString();
            }
            return string.Join("\n", lines);
        }

        private static string Schema(string line, CyberneticsSchemasoft schema)
        {
            string tier = schema.GetTierDisplay();
            string category = schema.Category;
            if (string.IsNullOrEmpty(category) || line != "You gain access to every schematic of " + tier + " " + category + "."
                || !ImplantSoftwareText.TrySchemaTerms(category, tier, out string categoryText, out string tierText)
                || !Strings.TryGetString(RuleScope, "Schema", out string frame))
                return line;
            return frame.StartReplace().SetArgument("category", categoryText, Silent: true)
                .SetArgument("tier", tierText, Silent: true).ToString();
        }

        private static string Skill(string line, string skill, bool tree)
        {
            var entry = ImplantSoftwareText.FindSkill(skill);
            string name = entry?.Name;
            if (string.IsNullOrEmpty(name) || line != (tree ? "You gain access to the " + name + " skill tree." : "You gain the skill " + name + ".")
                || !Strings.TryGetString(RuleScope, tree ? "Tree" : "Single", out string frame))
                return line;
            return frame.StartReplace().SetArgument("skill", ImplantSoftwareText.SkillLabel(entry), Silent: true).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var get = AccessTools.Method(typeof(GetCyberneticsBehaviorDescriptionEvent), nameof(GetCyberneticsBehaviorDescriptionEvent.GetFor));
            int[] sites = Enumerable.Range(0, code.Count - 1).Where(i => code[i].Calls(get)).ToArray();
            if (sites.Length == 1 && PlaceNameGenerationPatch.Unlabelled(code[sites[0] + 1]))
                code.InsertRange(sites[0] + 1, new[] {
                    new CodeInstruction(OpCodes.Ldarg_0), CodeInstruction.Call(typeof(ImplantBehaviorDescriptionPatch), nameof(Project)),
                });
            return code;
        }
    }

    internal static class ClonelingDisplayName
    {
        private const string Prefix = "clone of ";
        private const string Scope = "QudL10n.ItemEquipment.GeneratedName.Clone";

        internal static string Project(GameObject item, string raw)
        {
            if (!raw.StartsWith(Prefix, StringComparison.Ordinal) || raw.Length == Prefix.Length
                || raw != item.Render?.DisplayName || item.GetIntProperty("IsClonelingClone") <= 0
                || item.GetIntProperty("Renamed") > 0 || string.IsNullOrEmpty(item.GetStringProperty("CloneOf"))
                || item.HasPropertyOrTag("CloneNoNameChange"))
                return raw;
            string target = raw[Prefix.Length..];
            string baseName = item.GetBlueprint(UseDefault: false)?.DisplayName();
            string withoutArticle = NarrativeDisplayPatch.Reference(target);
            if (ClassicInterfaceText.Find("QudL10n.ItemEquipment.GeneratedName.Blueprint." + item.Blueprint, withoutArticle) is string translated)
                target = translated;
            else if (withoutArticle == baseName)
                target = withoutArticle;
            return CharacterSheetText.Frame(Scope, "Name", ("target", target)) ?? raw;
        }
    }

    [HarmonyPatch(typeof(Body), nameof(Body.Dismember))]
    internal static class SeveredLimbNamePatch
    {
        private const string Original = "QudL10nSeveredRaw";
        private const string Owner = "QudL10nSeveredOwnerName";
        private const string Open = "QudL10nSeveredColorOpen";
        private const string Close = "QudL10nSeveredColorClose";

        private static void Store(Render render, string raw, GameObject item, string owner, string color)
        {
            render.DisplayName = raw;
            item.SetStringProperty(Original, raw);
            item.SetStringProperty(Owner, owner);
            item.SetStringProperty(Open, color == null ? "" : "{{" + color + "|");
            item.SetStringProperty(Close, color == null ? "" : "}}");
        }

        internal static string Project(GameObject item, string raw)
        {
            if (raw == null || raw != item.Render?.DisplayName || item.Property == null || raw != item.GetStringProperty(Original)
                || item.GetPart<DismemberedProperties>() is not { BodyPart: { } part }
                || item.GetStringProperty(Owner) is not string owner || item.GetStringProperty(Open) is not string open
                || item.GetStringProperty(Close) is not string close
                || !ScopedStringLoadPatch.TryGet("QudL10n.LOC-011545", "=ownerName|possessive= =colorOpen==partName==colorClose=", out string frame))
                return raw;
            return frame.StartReplace().SetArgument("ownerName", NativeParameterReplacers.StripRoundMarks(owner))
                .SetArgument("partName", MissingLimbsDisplayPatch.PartName(part))
                .SetArgument("colorOpen", open).SetArgument("colorClose", close).SetArgument("part", part).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var locals = original.GetMethodBody().LocalVariables;
            var name = AccessTools.DeclaredField(typeof(Render), nameof(Render.DisplayName));
            var stringify = AccessTools.DeclaredMethod(typeof(object), nameof(ToString), Type.EmptyTypes);
            int store = code.FindIndex(op => op.StoresField(name));
            if (store < 1 || code.Count(op => op.StoresField(name)) != 1 || !code[store - 1].Calls(stringify)
                || !PlaceNameGenerationPatch.Unlabelled(code[store]) || locals.Count <= 9
                || locals[0].LocalType != typeof(GameObject) || locals[5].LocalType != typeof(string) || locals[9].LocalType != typeof(string))
                return code;
            code[store].opcode = OpCodes.Call;
            code[store].operand = AccessTools.DeclaredMethod(typeof(SeveredLimbNamePatch), nameof(Store));
            code.InsertRange(store, new[] { new CodeInstruction(OpCodes.Ldloc_0), new CodeInstruction(OpCodes.Ldloc_S, (byte)5),
                new CodeInstruction(OpCodes.Ldloc_S, (byte)9) });
            return code;
        }
    }

    [HarmonyPatch]
    internal static class ImplantSoftwareNamePatch
    {
        private const string SchemaScope = "QudL10n.LOC-011575";
        private const string SingleScope = "QudL10n.LOC-011576";
        private const string TreeScope = "QudL10n.LOC-011577";
        private const string SchemaPrefix = "{{Y|Schemasoft [{{C|";
        private const string SinglePrefix = "{{Y|Skillsoft [{{W|";
        private const string TreePrefix = "{{Y|Skillsoft Plus [{{W|";
        private const string End = "}}]}}";

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.Method(typeof(DescriptionBuilder), "ToStringCount1"),
            AccessTools.Method(typeof(DescriptionBuilder), "ToStringCountMany"),
        };

        private static string Project(string raw, DescriptionBuilder builder)
        {
            string specialized = ProjectSpecialized(raw, builder);
            return specialized == raw ? ArchiveStockItemNameProjection.Present(builder, raw) : specialized;
        }

        private static string ProjectSpecialized(string raw, DescriptionBuilder builder)
        {
            if (!QuestText.IsChinese || raw == null)
                return raw;
            if (raw != builder.PrimaryBase)
                return ArchiveNameProjection.Title(builder, raw);
            if (CodaMechanicalGolemArchivePatch.Present(builder, raw) is string mechanicalGolem)
                return mechanicalGolem;
            var replacement = ArchiveNameProjection.Replacement(builder);
            var item = replacement ?? builder.Object;
            if (item == null)
                return raw;
            if (replacement != null && GeneratedObjectText.Name(replacement, raw) is string generated)
                return generated;
            if (GeneratedFigurineName(item, raw) is string figurine)
                return figurine;
            string cloneName = ClonelingDisplayName.Project(item, raw);
            if (cloneName != raw)
                return cloneName;
            string severedName = SeveredLimbNamePatch.Project(item, raw);
            if (severedName != raw)
                return severedName;
            string deployment = DeploymentNamePatch.Project(item, raw);
            if (deployment == raw)
                deployment = GeneratedItemName(item, raw);
            if (deployment == raw && replacement != null && raw == replacement.DisplayNameBase)
                deployment = ClassicInterfaceText.Find("QudNativeReview Item Name " + replacement.Blueprint, raw) ?? raw;
            if (deployment != raw || !raw.StartsWith("{{Y|", StringComparison.Ordinal))
                return deployment;
            string scope = item.Blueprint switch {
                "Schemasoft2" or "Schemasoft3" or "Schemasoft4" => SchemaScope,
                "SingleSkillsoft1" or "SingleSkillsoft2" or "SingleSkillsoft3" => SingleScope,
                "TreeSkillsoft" => TreeScope,
                _ => null,
            };
            if (scope == null || raw != item.DisplayNameBase || item.GetIntProperty("Renamed") != 0 || item.GetHasProperName(AsIfKnown: true))
                return raw;
            bool isBase = scope == SchemaScope ? raw is "{{Y|Schemasoft}}" or "{{Y|图纸软体}}"
                : raw is "{{Y|skillsoft}}" or "{{Y|技能软体}}";
            if (isBase)
                return Strings.TryGetString(scope, raw, out string baseName) ? baseName : raw;
            if (scope == SchemaScope)
            {
                var part = item.GetPart<CyberneticsSchemasoft>();
                if (part == null || string.IsNullOrEmpty(part.Category) || !raw.StartsWith(SchemaPrefix, StringComparison.Ordinal))
                    return raw;
                string tier = part.GetTierDisplay(Capitalized: true);
                if (raw != SchemaPrefix + Grammar.MakeTitleCase(part.Category) + ", " + tier + End
                    || !ImplantSoftwareText.TrySchemaTerms(part.Category, tier, out string categoryText, out string tierText)
                    || !Strings.TryGetString(scope, SchemaPrefix + "=categoryTitle=, =tierTitle=" + End, out string frame))
                    return raw;
                return frame.StartReplace().SetArgument("categoryTitle", categoryText, Silent: true)
                    .SetArgument("tierTitle", tierText, Silent: true).ToString();
            }

            bool tree = scope == TreeScope;
            string prefix = tree ? TreePrefix : SinglePrefix;
            if (!raw.StartsWith(prefix, StringComparison.Ordinal))
                return raw;
            string skill = tree ? item.GetPart<CyberneticsTreeSkillsoft>()?.Skill : item.GetPart<CyberneticsSingleSkillsoft>()?.Skill;
            var entry = ImplantSoftwareText.FindSkill(skill);
            if (entry == null || raw != prefix + entry.Name + End
                || !Strings.TryGetString(scope, prefix + "=skillName=" + End, out string template))
                return raw;
            return template.StartReplace().SetArgument("skillName", ImplantSoftwareText.SkillLabel(entry), Silent: true).ToString();
        }

        private static string GeneratedFigurineName(GameObject item, string raw)
        {
            const string scope = "QudL10n.ItemEquipment.GeneratedName.Figurine";
            const string suffix = " figurine";
            if (raw != item.Render?.DisplayName || item.GetIntProperty("Renamed") != 0
                || !raw.StartsWith("{{", StringComparison.Ordinal) || !raw.EndsWith(suffix, StringComparison.Ordinal)
                || item.GetPart<RandomFigurine>() is not RandomFigurine part
                || ClassicInterfaceText.Find(scope, "Name") is not string frame)
                return null;
            int materialEnd = raw.IndexOf("}} ", StringComparison.Ordinal);
            int start = materialEnd + 3;
            int length = raw.Length - start - suffix.Length;
            if (materialEnd < 0 || length <= 0
                || ClassicInterfaceText.Find(scope + ".MaterialMarkup." + part.Material, raw[..(materialEnd + 2)]) is not string material)
                return null;
            string subject = raw.Substring(start, length);
            bool wrapped = subject.StartsWith("{{|", StringComparison.Ordinal) && subject.EndsWith("}}", StringComparison.Ordinal);
            string name = wrapped ? subject[3..^2] : subject;
            string key = name.StartsWith("a ", StringComparison.Ordinal) ? name[2..]
                : name.StartsWith("an ", StringComparison.Ordinal) ? name[3..] : name;
            if (ClassicInterfaceText.Find("QudL10n.ItemEquipment.GeneratedName.Blueprint." + part.Creature, key) is string reviewed)
            {
                name = NativeParameterReplacers.StripRoundMarks(ConsoleLib.Console.ColorUtility.StripFormatting(reviewed));
                subject = wrapped ? "{{|" + name + "}}" : name;
            }
            return NativeParameterReplacers.StripRoundMarks(frame.StartReplace()
                .SetArgument("material", NativeParameterReplacers.StripRoundMarks(material), Silent: true)
                .SetArgument("creature", subject, Silent: true).ToString());
        }

        private static string GeneratedItemName(GameObject item, string raw)
        {
            string scope = item.Blueprint switch {
                "Humor_Pseudopod" or "Gyrohumor_Pseudopod" => "Pseudopod",
                "Cyclopean Prism" => "Prism",
                "Di-Thermo Beam" => "ThermalBeam",
                "Molting Basilisk" or "Molting Basilisk Husk" => "Basilisk",
                "ForceKnife" => "Blueprint.ForceKnife",
                "Gaslight Chisel" or "Gaslight Dagger" or "Gaslight Sword" => "Gaslight." + item.Blueprint,
                _ => null,
            };
            if (scope == null || item.GetIntProperty("Renamed") != 0 || item.GetHasProperName(AsIfKnown: true))
                return raw;
            if (raw != item.DisplayNameBase && !(scope.StartsWith("Gaslight.", StringComparison.Ordinal)
                && item.GetPart<Gaslight>() is Gaslight light && (raw == light.ChargedName || raw == light.UnchargedName)))
                return raw;
            return ClassicInterfaceText.Find("QudL10n.ItemEquipment.GeneratedName." + scope, raw) ?? raw;
        }

        private static void AppendFragment(ref Utf16ValueStringBuilder text, string raw, DescriptionBuilder builder)
            => WorldgenArchiveAdjectivePatch.AppendFragment(ref text, raw, Project(raw, builder), builder);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            int[] exits;
            if (original.Name == "ToStringCount1")
            {
                var last = AccessTools.Field(typeof(DescriptionBuilder), nameof(DescriptionBuilder.LastAdded));
                exits = Enumerable.Range(1, code.Count - 1).Where(i => code[i - 1].LoadsField(last)).ToArray();
                if (exits.Length != 2)
                    return code;
            }
            else
            {
                var spacing = AccessTools.Method(typeof(DescriptionBuilder), "ShouldAddSpaceBetween");
                var append = AccessTools.Method(typeof(Utf16ValueStringBuilder), nameof(Utf16ValueStringBuilder.Append), new[] { typeof(string) });
                int[] checks = Enumerable.Range(1, code.Count - 1).Where(i => code[i].Calls(spacing) && code[i - 1].IsLdloc()).ToArray();
                if (checks.Length != 1)
                    return code;
                int fragment = code[checks[0] - 1].LocalIndex();
                exits = Enumerable.Range(checks[0] + 1, code.Count - checks[0] - 1)
                    .Where(i => code[i].Calls(append) && code[i - 1].IsLdloc() && code[i - 1].LocalIndex() == fragment).ToArray();
                if (exits.Length != 1 || !PlaceNameGenerationPatch.Unlabelled(code[exits[0]]))
                    return code;
                int appendSite = exits[0];
                code[appendSite].operand = AccessTools.DeclaredMethod(typeof(ImplantSoftwareNamePatch), nameof(AppendFragment));
                code.Insert(appendSite, new CodeInstruction(OpCodes.Ldarg_0));
                return code;
            }

            if (exits.Any(i => !PlaceNameGenerationPatch.Unlabelled(code[i])))
                return code;
            foreach (int i in exits.Reverse())
                code.InsertRange(i, new[] { new CodeInstruction(OpCodes.Ldarg_0), CodeInstruction.Call(typeof(ImplantSoftwareNamePatch), nameof(Project)) });
            return code;
        }
    }

    [HarmonyPatch]
    internal static class ImplantStasisDescriptionPatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.Method(typeof(CyberneticsStasisArena), nameof(CyberneticsStasisArena.HandleEvent),
                new[] { typeof(GetCyberneticsBehaviorDescriptionEvent) }),
            AccessTools.Method(typeof(CyberneticsStasisEntangler), nameof(CyberneticsStasisEntangler.GetBehaviorDescription)),
        };

        private static string Arena(string source, int cooldown, int exclusion, int min, int max)
            => Project(source, min == max ? "ArenaFixed" : "ArenaRange", cooldown, min, max, exclusion);

        private static string Entangler(string source, int cooldown, int min, int max)
            => Project(source, min == max ? "StasisFixed" : "StasisRange", cooldown, min, max, null);

        private static string Project(string source, string key, int cooldown, int min, int max, int? exclusion)
        {
            if (!QuestText.IsChinese || !Strings.TryGetString(ImplantBehaviorDescriptionPatch.RuleScope, key, out string frame))
                return source;
            var builder = frame.StartReplace().SetArgument("cooldown", cooldown, Silent: true)
                .SetArgument("min", min, Silent: true).SetArgument("max", max, Silent: true);
            if (exclusion.HasValue)
                builder.SetArgument("exclusion", exclusion.Value, Silent: true);
            return builder.ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            bool arena = original.DeclaringType == typeof(CyberneticsStasisArena);
            string[] arguments = arena ? new[] { "GetCooldown", "GetExclusionSize", "GetMinDuration", "GetMaxDuration" }
                : new[] { "GetCooldown", "GetMinDuration", "GetMaxDuration" };
            var description = AccessTools.Field(typeof(GetCyberneticsBehaviorDescriptionEvent), nameof(GetCyberneticsBehaviorDescriptionEvent.Description));
            int[] exits = Enumerable.Range(0, code.Count).Where(i => arena ? code[i].StoresField(description) : code[i].opcode == OpCodes.Ret).ToArray();
            if (exits.Length != 1 || code[exits[0]].blocks.Count != 0)
                return code;
            int exit = exits[0];
            var loads = new List<CodeInstruction>();
            foreach (string argument in arguments)
            {
                var accessor = AccessTools.Method(original.DeclaringType, argument, new[] { typeof(int) });
                int[] stores = Enumerable.Range(1, exit - 1).Where(i => code[i - 1].Calls(accessor) && code[i].IsStloc()).ToArray();
                if (stores.Length != 1)
                    return code;
                loads.Add(CodeInstruction.LoadLocal(code[stores[0]].LocalIndex()));
            }
            loads[0].labels.AddRange(code[exit].labels);
            code[exit].labels.Clear();
            loads.Add(CodeInstruction.Call(typeof(ImplantStasisDescriptionPatch), arena ? nameof(Arena) : nameof(Entangler)));
            code.InsertRange(exit, loads);
            return code;
        }
    }
}
