namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Runtime.CompilerServices;
    using System.Text.RegularExpressions;
    using ConsoleLib.Console;
    using HarmonyLib;
    using Qud.UI;
    using XRL;
    using XRL.Language;
    using XRL.Templates;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Capabilities;
    using XRL.World.Effects;
    using XRL.World.Parts;
    using XRL.World.Parts.Mutation;
    using XRL.World.Text;
    using XRL.World.Text.Delegates;

    [HarmonyPatch(typeof(MemberOfPsychicBattle), nameof(MemberOfPsychicBattle.CollectStats))]
    internal static class PsychicBattleDetailsArchivePatch
    {
        private static void SetNosebleed(StatCollector stats, string key, bool value, bool changes, int changedState)
        {
            stats.Set(key, value, changes, changedState);
            if (QuestText.IsChinese)
                stats.Set("BloodyNose", value, changes, changedState);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var set = AccessTools.DeclaredMethod(typeof(StatCollector), nameof(StatCollector.Set),
                new[] { typeof(string), typeof(bool), typeof(bool), typeof(int) });
            int key = code.FindIndex(op => op.LoadsConstant("Nosebleed"));
            int[] sites = Enumerable.Range(0, code.Count).Where(i => code[i].Calls(set)).ToArray();
            if (sites.Length == 1 && key > 0 && sites[0] > key && code[key - 1].IsLdarg(1))
            {
                code[sites[0]].opcode = OpCodes.Call;
                code[sites[0]].operand = AccessTools.DeclaredMethod(typeof(PsychicBattleDetailsArchivePatch), nameof(SetNosebleed));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(QuickenMind), nameof(QuickenMind.Activate))]
    internal static class QuickenMindRefreshDisplayPatch
    {
        private const string Scope = "QudL10n.WorldExploration.Feedback";
        private const string Key = "RefreshedAbilities";

        private static string Name(ActivatedAbilityEntry ability) => ClassicInterfaceText.Find(Scope, Key) == null
            ? ability.DisplayName : NativeParameterReplacers.StripRoundMarks(AbilityStatusText.AbilityName(ability));

        private static ReplaceBuilder Frame(string context, string source) => ClassicInterfaceText.Find(Scope, Key) is string text
            ? text.StartReplace() : IComponent<GameObject>._T(context, source);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var field = AccessTools.DeclaredField(typeof(ActivatedAbilityEntry), nameof(ActivatedAbilityEntry.DisplayName));
            var replace = AccessTools.Method(typeof(IComponent<GameObject>), "_T", new[] { typeof(string), typeof(string) });
            int name = code.FindIndex(op => op.LoadsField(field));
            int frame = code.FindIndex(op => op.LoadsConstant("QuickenMind SomeCooldowns Success"));
            if (name < 1 || frame <= name || !code[name - 1].IsLdloc() || !code[frame + 2].Calls(replace))
                return code;
            var host = typeof(QuickenMindRefreshDisplayPatch);
            code[name].opcode = OpCodes.Call;
            code[name].operand = AccessTools.DeclaredMethod(host, nameof(Name));
            code[frame + 2].operand = AccessTools.DeclaredMethod(host, nameof(Frame));
            return code;
        }
    }

    internal static partial class AbilityStatusText
    {
        private const string StuckStateScope = "QudL10n.LOC-007688";
        private const string StuckDetailsScope = "Stuck Effect Details";
        private const string Scope = "HallelujahJeff.QudZh.AbilityStatus";
        private const string GolemMotivation = "&Cmotivated|Stat:Speed:5|Mult:Hitpoints:20|Stat:Strength:3|Stat:Agility:3"
            + "|Stat:Toughness:3|Stat:Intelligence:3|Stat:Willpower:3|Stat:Ego:3";
        internal const string BookPrefix = "&WActive Effects&Y - ";

        private static readonly Regex Quills = new Regex(
            @"\A(?:Quill Fling|飞羽弹射) \[(?:(?<amount>-?[0-9]+) quills? left|剩余 (?<amount>-?[0-9]+) 根(?:quills?|棘刺))\]\z");
        private static readonly Regex Clones = new Regex(@"\AClone \[(-?[0-9]+) left\]\z");
        private static readonly Regex Flame = new Regex(
            @"\AEmits a ([0-9]+)-square ray of flame in the direction of your choice\.\r?\nDamage: (?:\{\{rules\|)?([0-9]+d[0-9]+(?:[-+][0-9]+)?)(?:\}\})?\r?\nCooldown: ([0-9]+)(?: rounds?)?\r?\nMelee attacks heat opponents by (?:\{\{rules\|)?([0-9]+)(?:\}\})? degrees?\.?\s*\z");
        private static readonly Regex Axons = new Regex(
            @"\AYou gain \+(-?[0-9]+) quickness for (-?[0-9]+) rounds, then you become sluggish for 10 rounds \(-10 quickness\)\.\z");
        private static readonly Regex StatusNumber = new Regex(@"\A[+-]?[0-9]+\z");
        private static readonly Regex StatusDice = new Regex(@"\A[+-]?[0-9]+(?:[dD][0-9]+(?:[+-][0-9]+)?)?\z");

        private enum PanelValue { None, Number, Dice, Name, Text, Stat }

        private readonly struct PanelFrame
        {
            internal readonly string Prefix;
            internal readonly string Suffix;
            internal readonly string Key;
            internal readonly PanelValue Value;

            internal PanelFrame(string prefix, string suffix, string key, PanelValue value)
            {
                Prefix = prefix;
                Suffix = suffix;
                Key = key;
                Value = value;
            }

            internal bool TryMatch(string source, out string amount, string expectedDice)
            {
                amount = null;
                if (Value == PanelValue.None)
                    return source == Prefix;
                int length = source.Length - Prefix.Length - Suffix.Length;
                if (length < 1 || !source.StartsWith(Prefix, StringComparison.Ordinal)
                    || !source.EndsWith(Suffix, StringComparison.Ordinal))
                    return false;
                amount = source.Substring(Prefix.Length, length);
                return Value switch
                {
                    PanelValue.Number => StatusNumber.IsMatch(amount),
                    PanelValue.Dice => amount == expectedDice || StatusDice.IsMatch(amount),
                    _ => true,
                };
            }
        }

        internal static string Text(string key) => QuestText.IsChinese
            && Strings.TryGetString(Scope, Scope + ":" + key, out string value) && !string.IsNullOrEmpty(value) ? value : null;

        internal static string Match(string group, string identity, string source)
            => !string.IsNullOrEmpty(identity) && !string.IsNullOrEmpty(source)
                ? Text(group + ":" + QuestText.Part(identity) + source) : null;

        internal static string AbilityCategory(string source)
            => QuestText.IsChinese && !string.IsNullOrEmpty(source)
                && Strings.TryGetString("activated ability classes", source, out string display) && !string.IsNullOrEmpty(display)
                ? display : source;

        internal static string HudEmptyAbility(string source) => Text("HudEmptyAbility") ?? source;

        internal static string AbilityName(ActivatedAbilityEntry ability)
        {
            string source = ability.DisplayName;
            if (!QuestText.IsChinese || string.IsNullOrEmpty(source))
                return source;
            string command = ability._DescriptionCommand ?? ability.Command;
            return Match("AbilityName", command, source) ?? Match("AbilityName", ability.Command, source)
                ?? DynamicName(ability, command, source) ?? InventoryAbilityText.ForEntry(ability) ?? source;
        }

        private static string DynamicName(ActivatedAbilityEntry ability, string command, string source)
        {
            if (command == "CommandPlaceMine" && source.StartsWith("Lay Mine [", StringComparison.Ordinal)
                && source.EndsWith("]", StringComparison.Ordinal))
            {
                int rank = source.LastIndexOf("mk ", StringComparison.Ordinal);
                if (rank > "Lay Mine [".Length
                    && GeneratedObjectText.MinerLabel("Ability", source["Lay Mine [".Length..rank], source[(rank + 3)..^1]) is string label)
                    return label;
            }
            if (command == "CommandFlyToggle")
            {
                const string scope = "QudL10n.LOC-008571";
                const string prefix = "Fly (";
                if (source == "Fly")
                    return ClassicInterfaceText.Find(scope, source);
                if (source.StartsWith(prefix, StringComparison.Ordinal) && source.EndsWith(")", StringComparison.Ordinal)
                    && ClassicInterfaceText.Find(scope, "Fly (=sourceName=)") is string frame)
                {
                    string name = source[prefix.Length..^1];
                    if (ability.Command == "CommandActivateCathedraFlight" && name == "Cathedra")
                        name = ClassicInterfaceText.Find(scope + ".Source", name) ?? name;
                    return frame.StartReplace().SetArgument("sourceName", NativeParameterReplacers.StripRoundMarks(name), Silent: true).ToString();
                }
            }
            if (command == "CommandQuillFling" || command == "CommandClone")
            {
                bool quill = command == "CommandQuillFling";
                var match = (quill ? Quills : Clones).Match(source);
                string template = match.Success ? Text(quill ? "AbilityCounter.Quills:Remaining" : "AbilityCounter.Clone:Remaining") : null;
                return template?.StartReplace().SetArgument("amount", match.Groups[1].Value, Silent: true).ToString();
            }
            if (command is "CommandActivateTetheredRecoilerTeleporter" or "CommandActivateOnboardRecoilerTeleporter")
            {
                const string prefix = "Recoil to ";
                if (source == "Recoil")
                    return Text("TetheredRecoil:Recoil");
                if (source.StartsWith(prefix, StringComparison.Ordinal) && source.Length > prefix.Length)
                    return Text("TetheredRecoil:Destination")?.StartReplace()
                        .SetArgument("zone", AbilityRecoilerNames.Present(ability, source.Substring(prefix.Length)), Silent: true).ToString();
            }
            if (command == "ActivateFabricateFromSelf" && source.StartsWith("Fabricate ", StringComparison.Ordinal))
            {
                string item = source.Substring("Fabricate ".Length);
                string plain = ColorUtility.StripFormatting(item);
                string translated = Text("FabricatedAbility:" + plain);
                int start = item.IndexOf(plain, StringComparison.Ordinal);
                if (translated != null && start >= 0)
                {
                    string name = item.Substring(0, start) + translated + item.Substring(start + plain.Length);
                    return Text("FabricatedAbility:Stored")?.StartReplace().SetArgument("item", name, Silent: true).ToString();
                }
            }
            return null;
        }

        internal static string AbilityDescription(ActivatedAbilityEntry ability)
        {
            string source = ability.Description;
            if (!QuestText.IsChinese || string.IsNullOrEmpty(source))
                return source;
            string command = ability._DescriptionCommand ?? ability.Command;
            if (command == "CommandFlamingRay")
            {
                var match = Flame.Match(source);
                if (match.Success && Text("FlamingRayDetails:Stored") is string template)
                    return template.StartReplace().SetArgument("range", match.Groups[1].Value, Silent: true)
                        .SetArgument("damage", match.Groups[2].Value, Silent: true)
                        .SetArgument("cooldown", match.Groups[3].Value, Silent: true)
                        .SetArgument("heat", match.Groups[4].Value, Silent: true).ToString();
            }
            if (command == "CommandInflateAxons")
            {
                var match = Axons.Match(source);
                if (match.Success && Text("InflatableAxons:Stored") is string template)
                    return template.StartReplace().SetArgument("bonus", match.Groups[1].Value, Silent: true)
                        .SetArgument("duration", match.Groups[2].Value, Silent: true).ToString();
            }
            return Match("AbilityDescription", command, source) ?? Match("AbilityDescription", ability.Command, source) ?? source;
        }

        internal static string EffectName(Effect effect) => LocalizeEffectName(effect, effect.DisplayName);

        internal static string EffectDescription(Effect effect) => ProjectEffectDescription(effect, effect.GetDescription());

        internal static string ProjectEffectDescription(Effect effect, string source)
            => ReviewedEffectPanel(effect, source, description: true)
                ?? ArmorEffectText(effect, source, details: false) ?? LocalizeEffectName(effect, source);

        internal static string LocalizeEffectName(Effect effect, string source)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(source) || effect.GetType().Assembly != typeof(Effect).Assembly)
                return source;
            string kind = effect.GetType().FullName;
            if (effect is BoostStatistic boost && Match("StatBoostName", boost.Statistic, source) is string boosted)
                return boosted;
            if (effect is Adjusted adjusted && adjusted.StatAdjusts != null && adjusted.StatAdjusts.TryGetValue("Speed", out int percent)
                && source == $"&Coverclocked {percent}%" && adjusted.Spec == $"{source}|Stat:Speed:{percent}|Animate:ColorString:&W|Animate:FirstFrame:20|Animate:LastFrame:27"
                && Match("EffectName", kind, "&Coverclocked =percent=%") is string overclocked)
                return overclocked.StartReplace().SetArgument("percent", percent, Silent: true).ToString();
            if (effect is Adjusted golem && source == "&Cmotivated" && golem.Spec == GolemMotivation
                && ClassicInterfaceText.Find("QudL10n.LOC-007540", source) is string motivated)
                return motivated;
            if (effect is EnergyCellChargeLevelEffect charge && source == "{{r|low power}}"
                && (charge.Level != 1 || charge.Details != "Nearly drained of core power."))
                return source;
            if (Match("EffectName", kind, source) is string exact)
                return exact;
            if (effect is Bleeding && CirculatoryNoticeText.Label(source) is string bleeding && bleeding != source)
                return bleeding;
            if (effect is Nosebleed nasal && source == ("nose" + nasal.CirculatoryLossNoun).Color(nasal.Color)
                && ClassicInterfaceText.Find("QudL10n.LOC-007646", "nose=lossNoun=") is string nasalTitle)
            {
                string display = nasalTitle.StartReplace().SetArgument("lossNoun", nasal.CirculatoryLossNoun ?? "")
                    .SetArgument("effect", nasal).ToString();
                return NativeParameterReplacers.StripRoundMarks(display).Color(nasal.Color) + CombatNoticeText.Mark;
            }
            if (effect is Stuck stuck && StuckLabel(stuck, source) is string restraint)
                return restraint;
            if (effect is Enclosed or Engulfed && ContainmentLabel(effect, source) is string contained)
                return contained;
            if (SupportedEffectName(effect, kind, source) is string supported)
                return supported;
            for (Type type = effect.GetType(); type != typeof(Effect); type = type.BaseType)
                if (Match("ArchivedEffectName", type.FullName, source) is string archived)
                    return archived;
            return source;
        }

        private static string SupportedEffectName(Effect effect, string kind, string source)
        {
            (string Prefix, GameObject Support) state;
            if (effect is Prone prone)
                state = ("{{C|lying on ", prone.LyingOn);
            else if (effect is Sitting sitting)
                state = ("{{C|sitting on ", sitting.SittingOn);
            else if (effect is Piloting piloting)
                state = ("{{C|piloting ", piloting.Vehicle);
            else
                return null;
            if (state.Support == null || !source.StartsWith(state.Prefix, StringComparison.Ordinal)
                || !source.EndsWith("}}", StringComparison.Ordinal)
                || !(Match("EffectName", kind, "WithSupport") is string template))
                return null;
            bool proneDisplay = effect is Prone;
            string name = state.Support.GetDisplayName(Short: true, Single: proneDisplay, Stripped: proneDisplay, SecondPerson: true);
            return template.StartReplace().SetArgument("object", NativeParameterReplacers.StripRoundMarks(name), Silent: true).ToString();
        }

        internal static string EffectDetails(Effect effect)
        {
            string source = effect.GetDetails();
            if (!QuestText.IsChinese || string.IsNullOrEmpty(source) || effect.GetType().Assembly != typeof(Effect).Assembly)
                return source;
            string kind = effect.GetType().FullName;
            if (effect is Stressed stressed && source == stressed.Bonus.Signed() + " Quickness"
                && Match("EffectDetails", kind, "StressedQuickness") is string template)
                return template.StartReplace().SetArgument("change", stressed.Bonus.Signed(), Silent: true).ToString();
            return ReviewedEffectPanel(effect, source, description: false) ?? ArmorEffectText(effect, source, details: true)
                ?? Match("EffectDetails", kind, source) ?? source;
        }

        private static string ReviewedEffectPanel(Effect effect, string source, bool description)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(source) || effect.GetType().Assembly != typeof(Effect).Assembly)
                return null;
            if (effect is EnergyCellChargeLevelEffect power && (power.Level != 1 || power.DisplayName != "{{r|low power}}"))
                return null;
            if (description && effect is LiquidStained { Liquid: not null } stain)
                return StainedLiquidTitle(stain.Liquid);
            if (!description && effect is LiquidCovered covering)
                return LiquidCoveringDetails(covering.Liquid, source);
            if (!description && effect is LiquidStained stained)
            {
                const string prefix = "Stained by ";
                if (source == "Stained by .")
                    source = "Stained by liquid.";
                else if (stained.Liquid != null && source.StartsWith(prefix, StringComparison.Ordinal)
                    && source.EndsWith(".", StringComparison.Ordinal) && source.Length > prefix.Length + 1)
                    source = prefix + ExactLiquidEffectName(stained.Liquid, source.Substring(prefix.Length, source.Length - prefix.Length - 1)) + ".";
            }
            if (!description && CompositeEffectDetails(effect, source) is string composed)
                return composed;
            string kind = effect switch
            {
                Bleeding => nameof(Bleeding),
                ITimeDilated => nameof(ITimeDilated),
                Poisoned => nameof(Poisoned),
                _ => effect.GetType().Name,
            };
            string dice = effect switch
            {
                XRL.World.Effects.LifeDrain drain => drain.Damage,
                Poisoned poison => poison.DamageIncrement,
                PhasePoisoned phasePoison => phasePoison.DamageIncrement,
                _ => null,
            };
            return MatchPanel(kind, source, description, dice)
                ?? (!description && effect is Bleeding bleeding ? BleedingDetails(bleeding, source) : null);
        }

        private static string BleedingDetails(Bleeding bleeding, string source)
        {
            string damage = bleeding.Damage ?? "";
            string suffix = " damage per turn." + (bleeding.Internal ? " Internal." : "")
                + (bleeding.Bandaged ? " Has been bandaged." : "");
            return source == damage + suffix && Strings.TryGetString("QudL10n.LOC-006830", "=damage=" + suffix, out string frame)
                ? AddPanelMark(frame.StartReplace().SetArgument("damage", damage, Silent: true).ToString()) : null;
        }

        private static string MatchPanel(string kind, string source, bool description = false, string expectedDice = null)
        {
            if (!ReviewedPanelFrames.TryGetValue((kind, description), out var frames))
                return null;
            foreach (var frame in frames)
            {
                if (!frame.TryMatch(source, out string value, expectedDice) || PanelText(frame.Key) is not string localized)
                    continue;
                if (frame.Value == PanelValue.Name)
                    return localized.StartReplace().SetArgument("name", PanelReference(value), Silent: true).ToString();
                if (frame.Value == PanelValue.Text)
                    return localized.StartReplace().SetArgument("name", NativeParameterReplacers.StripRoundMarks(value), Silent: true).ToString();
                if (frame.Value == PanelValue.Stat)
                    return localized.StartReplace().SetArgument("stat", Text("StatAttribute:" + value) ?? value, Silent: true).ToString();
                return value == null ? localized : localized.StartReplace().SetArgument("amount", value, Silent: true).ToString();
            }
            return null;
        }

        private static string PanelText(string key)
            => Strings.TryGetString(ReviewedPanelScope, key, out string value) && !string.IsNullOrEmpty(value) ? value : null;

        private static string PanelReference(string text)
            => NarrativeDisplayPatch.Reference(NativeParameterReplacers.StripRoundMarks(text));

        private static string CompositeEffectDetails(Effect effect, string source)
        {
            switch (effect)
            {
                case Enclosed enclosed when enclosed.EnclosedBy?.GetPart<Enclosing>() is Enclosing part:
                    return ContainmentDetails(source, part.EffectDescriptionPrefix, part.EffectDescriptionPostfix);
                case Engulfed engulfed when engulfed.EngulfedBy?.GetPart<Engulfing>() is Engulfing part:
                    return ContainmentDetails(source, part.EffectDescriptionPrefix, part.EffectDescriptionPostfix);
                case Running:
                    return AddPanelMark(TranslateLines("RunningLines", source));
                case Rubbergum_Tonic:
                    return AddPanelMark(TranslateLines("RubbergumLines", source));
                case Shamed shamed:
                    return ShamedDetails(shamed, source);
                case Unpiloted unpiloted when unpiloted.CanTakeAction && unpiloted.SpeedPenaltyPercent > 0
                    && unpiloted.SpeedPenaltyPercent % 100 == 0:
                    int multiplier = unpiloted.SpeedPenaltyPercent / 100 + 1;
                    return source == "This creature performs non-movement actions " + Translator.Multiplicative(multiplier) + " as slowly."
                        ? PanelText("Unpiloted.Multiplier")?.StartReplace().SetArgument("amount", multiplier).ToString()
                        : null;
                case ItemEffectBonusMutation<Teleportation> bonus:
                    return GrantedTeleportDetails(bonus, source);
                default:
                    return null;
            }
        }

        private static string TranslateLines(string kind, string source)
        {
            string[] lines = source.Split('\n');
            bool modified = false;
            for (int i = 0; i < lines.Length; i++)
            {
                if (MatchPanel(kind, lines[i]) is not string translated)
                    continue;
                lines[i] = NativeParameterReplacers.StripRoundMarks(translated);
                modified = true;
            }
            return modified ? string.Join("\n", lines) : null;
        }

        private static string AddPanelMark(string text) => text == null ? null
            : NativeParameterReplacers.StripRoundMarks(text) + CombatNoticeText.Mark;

        private static string ContainmentDetails(string source, string prefix, string postfix)
        {
            prefix ??= "";
            postfix = postfix?.TrimEnd('\n') ?? "";
            int length = source.Length - prefix.Length - postfix.Length;
            if (length <= 0 || !source.StartsWith(prefix, StringComparison.Ordinal) || !source.EndsWith(postfix, StringComparison.Ordinal))
                return null;
            string body = TranslateLines("ContainmentLines", source.Substring(prefix.Length, length));
            if (body == null)
                return null;
            if (postfix == "Adds 10 levels to mental mutations.")
                postfix = PanelText("Enclosed.PsiAmp") ?? postfix;
            return AddPanelMark(prefix + body + postfix);
        }

        private static string ContainmentLabel(Effect effect, string source)
        {
            string prefix = effect is Enclosed ? "{{C|enclosed in " : "{{B|engulfed by ";
            if (source.Length <= prefix.Length + 2 || !source.StartsWith(prefix, StringComparison.Ordinal)
                || !source.EndsWith("}}", StringComparison.Ordinal))
                return null;
            return PanelText(effect is Enclosed ? "Enclosed.Label" : "Engulfed.Label")?.StartReplace()
                .SetArgument("name", PanelReference(source.Substring(prefix.Length, source.Length - prefix.Length - 2)), Silent: true).ToString();
        }

        private static string ShamedDetails(Shamed effect, string source)
        {
            int penalty = -effect.Penalty;
            int speed = effect.Object == null ? -effect.SpeedPenaltyPercent : -effect.SpeedPenalty;
            string prefix = $"{penalty} DV\n{penalty} to-hit\n{penalty} Willpower\n{penalty} Ego\n";
            string key = effect.Object == null ? "Preview" : speed == 0 ? "Base" : "Speed";
            string suffix = key == "Preview" ? speed + "% Quickness" : key == "Speed" ? speed + " Quickness" : "";
            return source == prefix + suffix ? PanelText("Shamed." + key)?.StartReplace()
                .SetArgument("penalty", penalty).SetArgument("speed", speed, Silent: true).ToString() : null;
        }

        private static string GrantedTeleportDetails(ItemEffectBonusMutation<Teleportation> effect, string source)
        {
            const string mutation = "Teleportation";
            if (effect._MutationDisplayName != mutation || PanelText("Granted.Teleportation") is not string name)
                return null;
            int tier = effect.Tier;
            bool added = effect.mutationWasAdded;
            string english = added ? $"Can use {mutation} at level {tier}."
                : tier.Signed() + (tier == 1 ? " level to " : " levels to ") + mutation + ".";
            string branch = added ? "MutationWasAdded" : "MutationImproved";
            string raw = added ? "Can use =mutation= at level =tier=." : "=tier.signed= =tier.pluralize:level= to =mutation=.";
            if (source != english && source != Strings._T("FollowersGetTeleport GetDetails " + branch, raw)
                .SetArgument("mutation", mutation).SetArgument("tier", tier).ToString())
                return null;
            return PanelText(added ? "Granted.Added" : "Granted.Improved")?.StartReplace()
                .SetArgument("mutation", NativeParameterReplacers.StripRoundMarks(name)).SetArgument("tier", tier).ToString();
        }

        internal static string CookingDescription(string original, bool action)
        {
            return QuestText.IsChinese && original == (action ? "[action takes place]" : "[effect]")
                ? PanelText(action ? "Cooking.TriggeredAction" : "Cooking.Unit") ?? original : original;
        }

        private static bool IsGrabbed(Stuck effect) => NativeParameterReplacers.RestraintAdjective(effect.Adjective) == "被抓住";

        private static string StuckLabel(Stuck effect, string source)
        {
            bool grabbed = IsGrabbed(effect);
            if (grabbed && source == effect.Adjective)
                return PanelText("Stuck.GrabbedLabel");
            bool generic = grabbed ? effect.Preposition != "by" : effect.Adjective != "stuck" || effect.Preposition != "in";
            bool hasPreposition = !string.IsNullOrEmpty(effect.Preposition);
            string prefix = effect.Adjective + (hasPreposition ? " " + effect.Preposition : "") + " ";
            if (!source.StartsWith(prefix, StringComparison.Ordinal) || source.Length == prefix.Length)
                return null;
            string name = PanelReference(source.Substring(prefix.Length));
            if (generic)
            {
                string key = hasPreposition ? "=adjective= =preposition= =sourceName=" : "=adjective= =sourceName=";
                return Strings.TryGetString(StuckStateScope, key, out string frame)
                    ? frame.StartReplace().SetArgument("adjective", effect.Adjective).SetArgument("preposition", effect.Preposition ?? "")
                        .SetArgument("sourceName", name, Silent: true).ToString()
                    : null;
            }
            return PanelText(grabbed ? "Stuck.GrabbedLabelWithSource" : "Stuck.LabelWithSource")?.StartReplace()
                .SetArgument("name", name, Silent: true).ToString();
        }

        private static string LiquidCoveringDetails(LiquidVolume liquid, string source)
        {
            if (liquid == null)
                return source == "Covered in liquid." ? PanelText("LiquidCovered.Unknown") : null;
            string prefix = "Covered in " + liquid.Volume.Things("dram") + " of ";
            if (!source.StartsWith(prefix, StringComparison.Ordinal) || !source.EndsWith(".", StringComparison.Ordinal)
                || PanelText("LiquidCovered.Volume") is not string frame)
                return null;
            string name = ExactLiquidEffectName(liquid, source.Substring(prefix.Length, source.Length - prefix.Length - 1));
            if (string.IsNullOrWhiteSpace(name))
                return PanelText("LiquidCovered.Unknown");
            return frame.StartReplace().SetArgument("volume", liquid.Volume).SetArgument("name", name, Silent: true).ToString();
        }

        internal static string ExactLiquidEffectName(LiquidVolume liquid, string original)
        {
            if (!QuestText.IsChinese)
                return original;
            if (liquid == null || liquid.ComponentLiquids.Count <= 1)
                return NativeParameterReplacers.StripRoundMarks(original);

            var keys = liquid.GetSortedComponentLiquidKeys();
            string separator = NativeParameterReplacers.StripRoundMarks(Strings._S("QudL10n Liquid Mixture Adjective Separator", " "));
            string modifiers = string.Join(separator, keys.Skip(1).Select(id => LiquidVolume.Liquids[id].GetAdjective(liquid))
                .Where(word => !string.IsNullOrEmpty(word)));
            string primary = LiquidVolume.Liquids[keys[0]].GetName(liquid);
            return NativeParameterReplacers.StripRoundMarks(modifiers + primary);
        }

        private static string StainedLiquidTitle(LiquidVolume liquid)
        {
            string text;
            if (liquid.ComponentLiquids.Count == 0)
            {
                text = PanelText("LiquidStained.Title.Unknown");
            }
            else
            {
                bool mixed = !string.IsNullOrEmpty(liquid.Secondary);
                string frame = PanelText(mixed ? "LiquidStained.Title.Mixed" : "LiquidStained.Title.Single");
                if (frame == null)
                    return null;
                var builder = frame.StartReplace().SetArgument("volume", liquid).SetArgument("primary", liquid.RequirePrimaryLiquid());
                if (mixed)
                    builder.SetArgument("secondary", liquid.RequireSecondaryLiquid());
                text = builder.ToString();
            }
            return text == null ? null
                : NativeParameterReplacers.StripRoundMarks(text).Color(liquid.StainedColor) + CombatNoticeText.Mark;
        }

        internal static string StuckDetails(Stuck effect, string source)
        {
            bool grabbed = IsGrabbed(effect);
            bool stuck = NativeParameterReplacers.RestraintAdjective(effect.Adjective) == "被困";
            string save = SavingThrows.GetSaveBonusDescription(effect.DefendingSaveBonus, effect.DefendingSaveBonusVs);
            string tail = string.IsNullOrEmpty(save) ? "" : "\n" + save;
            if (!source.EndsWith(tail, StringComparison.Ordinal))
                return null;
            string lead = source.Substring(0, source.Length - tail.Length);
            string adjective = effect.Adjective.InitUpper();
            string withSource = adjective + " in ";
            string withoutSource = adjective + " where ";
            string text;
            if (lead.StartsWith(withSource, StringComparison.Ordinal))
            {
                string name = PanelReference(lead.Substring(withSource.Length));
                if (grabbed && effect.Preposition == "by" || stuck && effect.Preposition == "in")
                    text = PanelText(grabbed ? "Stuck.GrabbedWithSource" : "Stuck.WithSource")?.StartReplace()
                        .SetArgument("name", name, Silent: true).ToString();
                else
                    text = Strings.TryGetString(StuckDetailsScope, "=adjective= in =dependency.exactIndefiniteName=", out string frame)
                        ? frame.StartReplace().SetArgument("adjective", effect.Adjective).SetArgument("name", name, Silent: true)
                            .SetArgument("preposition", effect.Preposition ?? "").ToString()
                        : null;
            }
            else if (lead.StartsWith(withoutSource, StringComparison.Ordinal) && lead.EndsWith(".", StringComparison.Ordinal))
            {
                if (grabbed || stuck)
                    text = PanelText(grabbed ? "Stuck.GrabbedWithoutSource" : "Stuck.WithoutSource");
                else
                    text = Strings.TryGetString(StuckDetailsScope, "=adjective= where =subject.exactItIs=.", out string frame)
                        ? frame.StartReplace().SetArgument("adjective", effect.Adjective).SetSubject(effect.Object).ToString()
                        : null;
            }
            else
            {
                return null;
            }
            return text == null ? null : NativeParameterReplacers.StripRoundMarks(text + tail) + CombatNoticeText.Mark;
        }

        private static string ArmorEffectText(Effect effect, string source, bool details)
        {
            if (effect is not IShatterEffect armor || !QuestText.IsChinese)
                return null;
            string format = effect switch
            {
                ShatterArmor => details ? "-=amount= AV" : "{{r|cleaved ({{C|-=amount= AV}})}}",
                ShatterMentalArmor => details ? "-=amount= MA" : "{{psionic|psionically cleaved (-=amount= MA)}}",
                ShatteredArmor when details => "-=amount= AV",
                _ => null,
            };
            if (format == null || effect.GetType().Assembly != typeof(Effect).Assembly)
                return null;
            string amount = armor.GetPenalty().ToString();
            if (!string.Equals(source, format.Replace("=amount=", amount), StringComparison.Ordinal))
                return null;
            string template = Match(details ? "ArmorDetails" : "ArmorDescription", effect.GetType().FullName, format);
            return template?.StartReplace().SetArgument("amount", amount, Silent: true).ToString();
        }

        internal static string BookTitle(string original)
            => Text("Book:Title")?.StartReplace().SetArgument("objectName", original.Substring(BookPrefix.Length), Silent: true).ToString()
                ?? original;

        internal static string BookEmpty(string original) => Text("Book:Empty") ?? original;
    }

    [HarmonyPatch]
    internal static class CookingFallbackPatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => new[]
        {
            AccessTools.DeclaredMethod(typeof(ProceduralCookingTriggeredAction), nameof(ProceduralCookingTriggeredAction.GetDescription)),
            AccessTools.DeclaredMethod(typeof(ProceduralCookingEffectUnit), nameof(ProceduralCookingEffectUnit.GetDescription)),
        };

        private static void Postfix(MethodBase __originalMethod, ref string __result)
            => __result = AbilityStatusText.CookingDescription(__result, __originalMethod.DeclaringType == typeof(ProceduralCookingTriggeredAction));
    }

    internal static class AbilityRecoilerNames
    {
        private sealed class Destination { internal ITeleporter Teleporter; }

        private static readonly ConditionalWeakTable<ActivatedAbilityEntry, Destination> Sources = new();
        [ThreadStatic] internal static TetheredOnboardRecoilerTeleporter Registering;

        internal static void Remember(ActivatedAbilityEntry entry, ITeleporter teleporter)
        {
            if (entry != null)
                Sources.GetValue(entry, _ => new Destination()).Teleporter = teleporter;
        }

        internal static string Present(ActivatedAbilityEntry entry, string raw)
        {
            var teleporter = Sources.TryGetValue(entry, out var source) ? source.Teleporter
                : entry.Command == TetheredOnboardRecoilerTeleporter.ABL_CMD ? Registering : null;
            return Present(raw, teleporter);
        }

        internal static string Present(string raw, ITeleporter teleporter)
        {
            if (teleporter == null || string.IsNullOrEmpty(teleporter.DestinationZone)
                || The.ZoneManager == null || The.ZoneManager.GetZoneNamedByPlayer(teleporter.DestinationZone))
                return raw;
            string display = PlaceText.PresentDecorated(raw);
            if (display == raw)
            {
                string bare = NarrativeDisplayPatch.Reference(raw);
                string localized = PlaceText.PresentDecorated(bare);
                if (localized != bare)
                    display = localized;
            }
            return NativeParameterReplacers.StripRoundMarks(display);
        }
    }

    [HarmonyPatch]
    internal static class RecoilerItemNameDisplayPatch
    {
        private const string Scope = "QudL10n.ItemEquipment.RecoilerLocation";
        private const string Key = "=locationNameCache= recoiler";

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(ProgrammableRecoiler), nameof(ProgrammableRecoiler.HandleEvent), new[] { typeof(GetDisplayNameEvent) }),
            AccessTools.DeclaredMethod(typeof(RandomRuinRecoiler), nameof(RandomRuinRecoiler.HandleEvent), new[] { typeof(GetDisplayNameEvent) }),
        };

        private static string Location(string cached, ITeleporter teleporter)
        {
            string name = AbilityRecoilerNames.Present(cached, teleporter);
            var zones = The.ZoneManager;
            string destination = teleporter?.DestinationZone;
            if (name != cached || zones == null || string.IsNullOrEmpty(destination)
                || zones.GetZoneNamedByPlayer(destination) || zones.GetZoneHasProperName(destination))
                return name;
            string root = zones.GetZoneNameContext(destination);
            if (string.IsNullOrEmpty(root))
                return name;
            Translator.ExtractArticle(ref root, out _);
            if (string.IsNullOrEmpty(root) || !cached.StartsWith(root, StringComparison.Ordinal)
                || (cached.Length > root.Length && char.IsLetterOrDigit(cached[root.Length])))
                return name;
            return PlaceText.PresentDecorated(root) + cached[root.Length..];
        }

        private static string Present(string original, IPart part, GetDisplayNameEvent display, string cached)
        {
            if (!QuestText.IsChinese || display.ForSort || string.IsNullOrEmpty(cached))
                return original;
            string name = Location(NativeParameterReplacers.StripRoundMarks(cached), part.ParentObject.GetPart<Teleporter>());
            return CharacterSheetText.Frame(Scope, Key, ("locationNameCache", name))
                ?? original;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var code = instructions.ToList();
            var cache = AccessTools.Field(__originalMethod.DeclaringType, "NameCache");
            var addBase = AccessTools.Method(typeof(GetDisplayNameEvent), nameof(GetDisplayNameEvent.AddBase),
                new[] { typeof(string), typeof(int), typeof(bool) });
            var toString = AccessTools.Method(typeof(object), nameof(ToString), Type.EmptyTypes);
            int anchor = code.FindIndex(op => op.LoadsConstant(Key));
            int join = anchor < 0 ? -1 : code.FindIndex(anchor + 1, op => op.Calls(toString));
            if (join > anchor && code.Skip(anchor).Take(join - anchor).Any(op => op.LoadsField(cache))
                && code.Skip(join + 1).Take(7).Any(op => op.Calls(addBase)))
                code.InsertRange(join + 1, new[] {
                    CodeInstruction.LoadArgument(0), CodeInstruction.LoadArgument(1), CodeInstruction.LoadArgument(0),
                    new CodeInstruction(OpCodes.Ldfld, cache), CodeInstruction.Call(typeof(RecoilerItemNameDisplayPatch), nameof(Present)),
                });
            return code;
        }
    }

    [HarmonyPatch]
    internal static class RecoilerDestinationDetails
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(TetheredOnboardRecoilerTeleporter), nameof(TetheredOnboardRecoilerTeleporter.CollectStats));
            yield return AccessTools.DeclaredMethod(typeof(CyberneticsOnboardRecoilerTeleporter), nameof(CyberneticsOnboardRecoilerTeleporter.CollectStats));
            yield return AccessTools.DeclaredMethod(typeof(CyberneticsOnboardRecoilerImprinting), nameof(CyberneticsOnboardRecoilerImprinting.CollectStats));
        }

        private static void Set(StatCollector stats, string key, string value, bool changes, int changedState,
            ITeleporter part, bool isStatus)
        {
            if (QuestText.IsChinese)
                value = isStatus || key == "TetherStatus" ? AbilityStatusText.Text("RecoilerDestinationStatus:" + value) ?? value
                    : AbilityRecoilerNames.Present(value, part);
            stats.Set(key, value, changes, changedState);
        }

        private static void SetImprinting(StatCollector stats, string key, string value, bool changes, int changedState,
            CyberneticsOnboardRecoilerImprinting part, bool isStatus)
            => Set(stats, key, value, changes, changedState,
                QuestText.IsChinese && !isStatus ? part.ParentObject?.GetPart<CyberneticsOnboardRecoilerTeleporter>() : null, isStatus);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var set = AccessTools.DeclaredMethod(typeof(StatCollector), nameof(StatCollector.Set),
                new[] { typeof(string), typeof(string), typeof(bool), typeof(int) });
            bool imprinting = original.DeclaringType == typeof(CyberneticsOnboardRecoilerImprinting);
            for (int index = 0; index < code.Count; index++)
            {
                var op = code[index];
                if (op.Calls(set) && index >= 4 && (!imprinting || code[index - 4].LoadsConstant("Location")))
                {
                    bool defaultLocation = code[index - 3].operand is "none" or "{{R|Uninitialized}}";
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(defaultLocation ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0);
                    op.opcode = OpCodes.Call;
                    op.operand = AccessTools.DeclaredMethod(typeof(RecoilerDestinationDetails), imprinting ? nameof(SetImprinting) : nameof(Set));
                }
                yield return op;
            }
        }
    }

    [HarmonyPatch(typeof(TetheredOnboardRecoilerTeleporter), "CheckAbility")]
    internal static class TetheredAbilityNameSource
    {
        private static void Prefix(TetheredOnboardRecoilerTeleporter __instance, out TetheredOnboardRecoilerTeleporter __state)
        {
            __state = AbilityRecoilerNames.Registering;
            AbilityRecoilerNames.Registering = __instance;
        }

        private static void Finalizer(TetheredOnboardRecoilerTeleporter __state) => AbilityRecoilerNames.Registering = __state;

        private static void Remember(GameObject owner, TetheredOnboardRecoilerTeleporter part)
            => AbilityRecoilerNames.Remember(owner.GetActivatedAbility(part.AbilityID), part);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var identity = AccessTools.Field(typeof(TetheredOnboardRecoilerTeleporter), nameof(TetheredOnboardRecoilerTeleporter.AbilityID));
            var name = AccessTools.Field(typeof(ActivatedAbilityEntry), nameof(ActivatedAbilityEntry.DisplayName));
            foreach (var op in instructions)
            {
                yield return op;
                if (op.StoresField(identity) || op.StoresField(name))
                {
                    yield return CodeInstruction.LoadLocal(0);
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return CodeInstruction.Call(typeof(TetheredAbilityNameSource), nameof(Remember));
                }
            }
        }
    }

    [HarmonyPatch(typeof(CyberneticsOnboardRecoilerImprinting), nameof(CyberneticsOnboardRecoilerImprinting.UpdateName))]
    internal static class OnboardAbilityNameSource
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var name = AccessTools.Field(typeof(ActivatedAbilityEntry), nameof(ActivatedAbilityEntry.DisplayName));
            foreach (var op in instructions)
            {
                yield return op;
                if (op.StoresField(name))
                {
                    yield return CodeInstruction.LoadLocal(1);
                    yield return CodeInstruction.LoadLocal(0);
                    yield return CodeInstruction.Call(typeof(AbilityRecoilerNames), nameof(AbilityRecoilerNames.Remember));
                }
            }
        }
    }

    [HarmonyPatch]
    internal static class AbilityDisplayPatch
    {
        private static readonly MethodInfo Classic = AccessTools.Method(typeof(AbilityManager), nameof(AbilityManager.Show));
        private static readonly MethodInfo Panel = AccessTools.Method(typeof(AbilityManagerScreen), nameof(AbilityManagerScreen.HandleHighlightLeft));
        private static readonly MethodInfo SidebarRenderer = AccessTools.Method(typeof(Sidebar), nameof(Sidebar.Render));
        private static readonly MethodInfo AbilitySelector = AccessTools.Method(typeof(GameManager), nameof(GameManager.UpdateSelectedAbility));
        private static readonly FieldInfo NameField = AccessTools.Field(typeof(ActivatedAbilityEntry), nameof(ActivatedAbilityEntry.DisplayName));
        private static readonly FieldInfo DescriptionField = AccessTools.Field(typeof(ActivatedAbilityEntry), nameof(ActivatedAbilityEntry.Description));

        private static IEnumerable<MethodBase> TargetMethods() => new[]
        {
            Classic, Panel, SidebarRenderer,
            AccessTools.Method(typeof(AbilitiesReplacers), nameof(AbilitiesReplacers.Name)),
            AbilitySelector,
        };

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var names = code.Where(instruction => instruction.LoadsField(NameField)).ToArray();
            var descriptions = code.Where(instruction => instruction.LoadsField(DescriptionField)).ToArray();
            int nameCount = original == Classic ? 5 : original == SidebarRenderer ? 2 : 1;
            int descriptionCount = original == Classic || original == Panel ? 1 : 0;
            if (names.Length != nameCount || descriptions.Length != descriptionCount)
                return code;
            ReplaceWith(names, nameof(AbilityStatusText.AbilityName));
            ReplaceWith(descriptions, nameof(AbilityStatusText.AbilityDescription));
            if (original == Classic)
                ClassicAbilityDisplayPatch.Rewrite(code);
            if (original == AbilitySelector)
            {
                int[] empty = Enumerable.Range(0, code.Count).Where(i => code[i].opcode == OpCodes.Ldstr
                    && code[i].operand as string == " <none>").ToArray();
                if (empty.Length == 1)
                    code.Insert(empty[0] + 1, CodeInstruction.Call(typeof(AbilityStatusText), nameof(AbilityStatusText.HudEmptyAbility)));
            }
            return code;
        }

        internal static void ReplaceWith(IEnumerable<CodeInstruction> sites, string name)
        {
            var target = AccessTools.Method(typeof(AbilityStatusText), name);
            foreach (var site in sites)
            {
                site.opcode = OpCodes.Call;
                site.operand = target;
            }
        }
    }

    [HarmonyPatch]
    internal static class CompanionAbilityDisplayPatch
    {
        private const string Menu = "QudL10n.Character.CompanionAbility";
        private const string Direction = "QudL10n.Character.CompanionAndImplants";
        private const string Follow = "QudL10n.ItemEquipment.Interaction.Follow";
        private const string Log = "QudL10n.RightPanelLog.LOC-";

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(GameObject), "ChangeCompanionAbilityUse"),
            AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.CheckCompanionDirection)),
            AccessTools.DeclaredMethod(typeof(GameObject), "HandleInventoryActionEvent"),
        };

        private static string Name(ActivatedAbilityEntry ability)
            => QuestText.IsChinese ? NativeParameterReplacers.StripRoundMarks(AbilityStatusText.AbilityName(ability)) : ability.DisplayName;

        private static string Badge(string badge) => ClassicInterfaceText.Find(Menu, badge) ?? badge;

        private static string CompanionName(GameObject companion)
            => CombatNoticeText.Reference(CombatNoticeText.Name(companion));

        private static string Prompt(string prefix, string owned, string suffix, GameObject companion)
            => (QuestText.IsChinese ? CharacterSheetText.Frame(Menu, "Prompt", ("companion", CompanionName(companion))) : null)
                ?? string.Concat(prefix, owned, suffix);

        private static string Outcome(string owned, string verb, string state, string punctuation, GameObject companion,
            ActivatedAbilityEntry ability)
        {
            if (QuestText.IsChinese)
            {
                string text = state switch
                {
                    "on" when verb == " is now toggled " => Response("000904", "Enabled", companion, ability),
                    "off" when verb == " is now toggled " => Response("000904", "Disabled", companion, ability),
                    "allowed" when verb == " is now " => Response("000906", "Allowed", companion, ability),
                    "forbidden" when verb == " is now " => Response("000906", "Forbidden", companion, ability),
                    _ => null,
                };
                if (text != null)
                    return text;
            }
            return string.Concat(owned, verb, state, punctuation);
        }

        private static string Response(string loc, string key, GameObject companion, ActivatedAbilityEntry ability)
            => CharacterSheetText.Frame(Log + loc, key, ("companion", CompanionName(companion)), ("ability", Name(ability)));

        private static string Failed(string owned, string suffix, GameObject companion, ActivatedAbilityEntry ability)
            => (QuestText.IsChinese ? Response("000905", "Statement", companion, ability) : null)
                ?? string.Concat(owned, suffix);

        private static string CannotHear(string subject, string suffix, GameObject companion)
            => (QuestText.IsChinese ? CharacterSheetText.Frame(Direction, "CannotHear", ("subject", CompanionName(companion))) : null)
                ?? string.Concat(subject, suffix);

        private static string FollowPrompt(string prefix, string companion, string suffix, InventoryActionEvent action)
            => (QuestText.IsChinese ? CharacterSheetText.Frame(Follow, "DistancePrompt", ("companion", CompanionName(action.Item))) : null)
                ?? string.Concat(prefix, companion, suffix);

        private static string Distance(string label) => ClassicInterfaceText.Find(Follow, label) ?? label;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var code = instructions.ToList();
            int[] offsets = FixedNoticePatch.StockOffsets(code);
            int At(int offset) => Array.IndexOf(offsets, offset);
            bool Literal(int offset, string expected)
            {
                int i = At(offset);
                return i >= 0 && code[i].opcode == OpCodes.Ldstr && Equals(code[i].operand, expected);
            }
            bool Concat(int offset, params Type[] types)
            {
                int i = At(offset);
                return i >= 0 && code[i].Calls(AccessTools.Method(typeof(string), nameof(string.Concat), types));
            }

            var str = typeof(string);
            if (__originalMethod.Name == "HandleInventoryActionEvent")
            {
                var distances = new[] { (0x500, "close"), (0x508, "medium"), (0x510, "far") };
                if (Literal(0x4E4, " to follow at what distance?") && Concat(0x4E9, str, str, str)
                    && distances.All(label => Literal(label.Item1, label.Item2)))
                {
                    foreach (var (offset, _) in distances.Reverse())
                        code.Insert(At(offset) + 1, CodeInstruction.Call(typeof(CompanionAbilityDisplayPatch), nameof(Distance)));
                    ReplaceConcat(code, At(0x4E9), nameof(FollowPrompt), CodeInstruction.LoadArgument(1));
                }
                return code;
            }
            if (__originalMethod.Name == nameof(GameObject.CheckCompanionDirection))
            {
                if (Literal(0x4A, " hear you!") && Concat(0x4F, str, str))
                    ReplaceConcat(code, At(0x4F), nameof(CannotHear), CodeInstruction.LoadArgument(1));
                return code;
            }

            var badges = new[] {
                (0x9B, " {{g|[toggled on]}}"), (0xAB, " {{y|[toggled off]}}"),
                (0xC4, " {{K|[forbidden]}}"), (0xD4, " {{Y|[allowed]}}"),
            };
            int name = At(0x69);
            if (name < 0 || code[name].opcode != OpCodes.Ldfld
                || !Equals(code[name].operand, AccessTools.Field(typeof(ActivatedAbilityEntry), nameof(ActivatedAbilityEntry.DisplayName)))
                || !badges.All(badge => Literal(badge.Item1, badge.Item2))
                || !Literal(0x14E, " abilities to forbid or allow.") || !Concat(0x153, str, str, str)
                || !Literal(0x1FF, " is now toggled ") || !Concat(0x21E, str, str, str, str)
                || !Literal(0x24C, " cannot be toggled at this time.") || !Concat(0x251, str, str)
                || !Literal(0x290, " is now ") || !Concat(0x2AF, str, str, str, str))
                return code;

            ReplaceConcat(code, At(0x2AF), nameof(Outcome), CodeInstruction.LoadArgument(1), CodeInstruction.LoadLocal(9));
            ReplaceConcat(code, At(0x251), nameof(Failed), CodeInstruction.LoadArgument(1), CodeInstruction.LoadLocal(9));
            ReplaceConcat(code, At(0x21E), nameof(Outcome), CodeInstruction.LoadArgument(1), CodeInstruction.LoadLocal(9));
            ReplaceConcat(code, At(0x153), nameof(Prompt), CodeInstruction.LoadArgument(1));
            foreach (var (offset, _) in badges.Reverse())
                code.Insert(At(offset) + 1, CodeInstruction.Call(typeof(CompanionAbilityDisplayPatch), nameof(Badge)));
            code[name].opcode = OpCodes.Call;
            code[name].operand = AccessTools.Method(typeof(CompanionAbilityDisplayPatch), nameof(Name));
            return code;
        }

        private static void ReplaceConcat(List<CodeInstruction> code, int index, string replacement, params CodeInstruction[] args)
        {
            var original = code[index];
            args[0].labels.AddRange(original.labels);
            args[0].blocks.AddRange(original.blocks);
            original.labels.Clear();
            original.blocks.Clear();
            original.operand = AccessTools.Method(typeof(CompanionAbilityDisplayPatch), replacement);
            code.InsertRange(index, args);
        }
    }

    [HarmonyPatch]
    internal static class EffectDisplayPatch
    {
        private static readonly MethodInfo Book = AccessTools.Method(typeof(GameObject), nameof(GameObject.ShowActiveEffects));
        private static readonly MethodInfo Line = AccessTools.Method(typeof(CharacterEffectLine), nameof(CharacterEffectLine.setData));
        private static readonly MethodInfo Stage = AccessTools.DeclaredMethod(typeof(AbilityBar), "InternalUpdateActiveEffects");
        private static readonly MethodInfo Details = AccessTools.Method(typeof(Effect), nameof(Effect.GetDetails));
        private static readonly MethodInfo Description = AccessTools.Method(typeof(Effect), nameof(Effect.GetDescription));

        private static IEnumerable<MethodBase> TargetMethods() => new[]
        {
            Book, Line, Stage, AccessTools.Method(typeof(CharacterStatusScreen), nameof(CharacterStatusScreen.HandleHighlightEffect)),
        };

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            if (original == Line)
            {
                var field = AccessTools.Field(typeof(Effect), nameof(Effect.DisplayName));
                var name = code.Where(instruction => instruction.LoadsField(field)).ToArray();
                if (name.Length == 1)
                    AbilityDisplayPatch.ReplaceWith(name, nameof(AbilityStatusText.EffectName));
                return code;
            }
            if (original == Stage)
            {
                TranslateStage(code);
                return code;
            }
            var details = code.Where(instruction => instruction.Calls(Details)).ToArray();
            if (details.Length != 1)
                return code;
            if (original == Book)
                TranslateBook(code);
            AbilityDisplayPatch.ReplaceWith(details, nameof(AbilityStatusText.EffectDetails));
            return code;
        }

        private static void TranslateStage(List<CodeInstruction> code)
        {
            var empty = AccessTools.DeclaredMethod(typeof(global::Extensions), nameof(global::Extensions.IsNullOrEmpty), new[] { typeof(string) });
            var descriptions = AccessTools.DeclaredField(typeof(AbilityBar), "Descriptions");
            var append = AccessTools.DeclaredMethod(typeof(List<string>), nameof(List<string>.Add));
            int read = code.FindIndex(instruction => instruction.Calls(Description));
            if (read < 1 || read + 9 >= code.Count || code.Count(instruction => instruction.Calls(Description)) != 1
                || !code[read - 1].IsLdloc() || !code[read + 1].IsStloc() || !code[read + 2].IsLdloc()
                || code[read + 1].LocalIndex() != code[read + 2].LocalIndex() || !code[read + 3].Calls(empty)
                || (code[read + 4].opcode != OpCodes.Brtrue && code[read + 4].opcode != OpCodes.Brtrue_S)
                || code[read + 5].opcode != OpCodes.Ldarg_0 || !code[read + 6].LoadsField(descriptions)
                || !code[read + 7].IsLdloc() || code[read + 7].LocalIndex() != code[read + 2].LocalIndex()
                || !code[read + 8].Calls(append) || code[read + 5].blocks.Count != 0)
                return;
            var receiver = code[read - 1];
            var load = code[read + 2];
            var store = code[read + 1];
            // The raw description must pass the stock eligibility check before display translation.
            code.InsertRange(read + 5, new[]
            {
                new CodeInstruction(receiver.opcode, receiver.operand).MoveLabelsFrom(code[read + 5]),
                new CodeInstruction(load.opcode, load.operand),
                CodeInstruction.Call(typeof(AbilityStatusText), nameof(AbilityStatusText.ProjectEffectDescription)),
                new CodeInstruction(store.opcode, store.operand),
            });
        }

        private static void TranslateBook(List<CodeInstruction> code)
        {
            var names = code.Where(instruction => instruction.Calls(Description)).ToArray();
            // Keep the first call as the original visibility test.
            if (names.Length == 2)
                AbilityDisplayPatch.ReplaceWith(names.Skip(1), nameof(AbilityStatusText.EffectDescription));
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var actorName = AccessTools.PropertyGetter(typeof(GameObject), nameof(GameObject.DisplayName));
            var titles = Enumerable.Range(3, code.Count - 3).Where(i => code[i].Calls(concat) && code[i - 1].Calls(actorName)
                && code[i - 3].opcode == OpCodes.Ldstr && code[i - 3].operand as string == AbilityStatusText.BookPrefix).ToArray();
            var empty = Enumerable.Range(0, code.Count).Where(i => code[i].opcode == OpCodes.Ldstr
                && code[i].operand as string == "No active effects.").ToArray();
            foreach (var site in titles.Select(index => (Index: index, Method: nameof(AbilityStatusText.BookTitle)))
                .Concat(empty.Select(index => (Index: index, Method: nameof(AbilityStatusText.BookEmpty))))
                .OrderByDescending(site => site.Index))
                code.Insert(site.Index + 1, CodeInstruction.Call(typeof(AbilityStatusText), site.Method));
        }
    }

    [HarmonyPatch(typeof(ProjectileReflectionShield), nameof(ProjectileReflectionShield.GetDetails))]
    internal static class ProjectileReflectionDetailsArchivePatch
    {
        private static void Postfix(ProjectileReflectionShield __instance, ref string __result)
        {
            int chance = __instance.Chance;
            if (__result == $"Reflects incoming projectiles and thrown objects at a {chance}% chance."
                && AbilityStatusText.Text("Reflection") is string frame)
                __result = frame.StartReplace().SetArgument("chance", chance, Silent: true).ToString();
        }
    }

    [HarmonyPatch]
    internal static class EffectVariableDisplayPatch
    {
        private static string Argument(string original, string localized)
            => original == localized ? original : NativeParameterReplacers.StripRoundMarks(localized);

        [HarmonyPostfix, HarmonyPatch(typeof(EffectReplacers), nameof(EffectReplacers.Name))]
        private static void Name(Effect fx, ref string __result)
            => __result = Argument(__result, AbilityStatusText.LocalizeEffectName(fx, __result));

        [HarmonyPostfix, HarmonyPatch(typeof(EffectReplacers), nameof(EffectReplacers.Description))]
        private static void Description(Effect fx, ref string __result)
            => __result = Argument(__result, AbilityStatusText.ProjectEffectDescription(fx, __result));
    }
}
