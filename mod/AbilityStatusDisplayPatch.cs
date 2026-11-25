namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Text.RegularExpressions;
    using ConsoleLib.Console;
    using HarmonyLib;
    using Qud.UI;
    using XRL;
    using XRL.Language;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Capabilities;
    using XRL.World.Effects;
    using XRL.World.Parts;
    using XRL.World.Text.Delegates;

    internal static partial class AbilityStatusText
    {
        private const string Scope = "HallelujahJeff.QudZh.AbilityStatus";
        internal const string BookPrefix = "&WActive Effects&Y - ";

        private static readonly Regex Quills = new Regex(@"\AQuill Fling \[(-?[0-9]+) quills? left\]\z");
        private static readonly Regex Clones = new Regex(@"\AClone \[(-?[0-9]+) left\]\z");
        private static readonly Regex Flame = new Regex(
            @"\AEmits a ([0-9]+)-square ray of flame in the direction of your choice\.\r?\nDamage: (?:\{\{rules\|)?([0-9]+d[0-9]+(?:[-+][0-9]+)?)(?:\}\})?\r?\nCooldown: ([0-9]+)(?: rounds?)?\r?\nMelee attacks heat opponents by (?:\{\{rules\|)?([0-9]+)(?:\}\})? degrees?\.?\s*\z");
        private static readonly Regex Axons = new Regex(
            @"\AYou gain \+(-?[0-9]+) quickness for (-?[0-9]+) rounds, then you become sluggish for 10 rounds \(-10 quickness\)\.\z");
        private static readonly Regex StatusNumber = new Regex(@"\A[+-]?[0-9]+\z");
        private static readonly Regex StatusDice = new Regex(@"\A[+-]?[0-9]+(?:[dD][0-9]+(?:[+-][0-9]+)?)?\z");

        private enum PanelValue { None, Number, Dice, Name, Text }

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

            internal bool TryMatch(string source, out string amount)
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
                    PanelValue.Dice => StatusDice.IsMatch(amount),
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
                ?? DynamicName(command, source) ?? source;
        }

        private static string DynamicName(string command, string source)
        {
            if (command == "CommandQuillFling" || command == "CommandClone")
            {
                bool quill = command == "CommandQuillFling";
                var match = (quill ? Quills : Clones).Match(source);
                string template = match.Success ? Text(quill ? "AbilityCounter.Quills:Remaining" : "AbilityCounter.Clone:Remaining") : null;
                return template?.StartReplace().SetArgument("amount", match.Groups[1].Value, Silent: true).ToString();
            }
            if (command == "CommandActivateTetheredRecoilerTeleporter")
            {
                const string prefix = "Recoil to ";
                if (source == "Recoil")
                    return Text("TetheredRecoil:Recoil");
                if (source.StartsWith(prefix, StringComparison.Ordinal) && source.Length > prefix.Length)
                    return Text("TetheredRecoil:Destination")?.StartReplace()
                        .SetArgument("zone", source.Substring(prefix.Length), Silent: true).ToString();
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

        internal static string EffectDescription(Effect effect)
        {
            string source = effect.GetDescription();
            return ReviewedEffectPanel(effect, source, description: true)
                ?? ArmorEffectText(effect, source, details: false) ?? LocalizeEffectName(effect, source);
        }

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
            if (Match("EffectName", kind, source) is string exact)
                return exact;
            if (effect is Stuck stuck && StuckLabel(stuck, source) is string restraint)
                return restraint;
            return SupportedEffectName(effect, kind, source) ?? source;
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
            return template.StartReplace().SetArgument("object", name, Silent: true).ToString();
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
            if (effect is ProjectileReflectionShield shield && source == $"Reflects incoming projectiles and thrown objects at a {shield.Chance}% chance."
                && Text("Reflection") is string reflection)
                return reflection.StartReplace().SetArgument("chance", shield.Chance, Silent: true).ToString();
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
            if (!description && effect is LiquidStained && source == "Stained by .")
                source = "Stained by liquid.";
            if (!description && effect is Stuck stuck)
                return StuckDetails(stuck, source);
            string kind = effect switch
            {
                Bleeding => nameof(Bleeding),
                ITimeDilated => nameof(ITimeDilated),
                Poisoned => nameof(Poisoned),
                _ => effect.GetType().Name,
            };
            if (!ReviewedPanelFrames.TryGetValue((kind, description), out var frames))
                return null;
            foreach (var frame in frames)
            {
                if (!frame.TryMatch(source, out string value) || PanelText(frame.Key) is not string localized)
                    continue;
                if (frame.Value == PanelValue.Name)
                    return localized.StartReplace().SetArgument("name", PanelReference(value), Silent: true).ToString();
                if (frame.Value == PanelValue.Text)
                    return localized.StartReplace().SetArgument("name", NativeParameterReplacers.StripRoundMarks(value), Silent: true).ToString();
                return value == null ? localized : localized.StartReplace().SetArgument("amount", value, Silent: true).ToString();
            }
            return null;
        }

        private static string PanelText(string key)
            => Strings.TryGetString(ReviewedPanelScope, key, out string value) && !string.IsNullOrEmpty(value) ? value : null;

        private static string PanelReference(string text)
            => NarrativeDisplayPatch.Reference(NativeParameterReplacers.StripRoundMarks(text));

        private static bool IsGrabbed(Stuck effect) => effect.Adjective is "grabbed" or "抓取" or "被抓住";

        private static string StuckLabel(Stuck effect, string source)
        {
            bool grabbed = IsGrabbed(effect);
            if (grabbed && source == effect.Adjective)
                return PanelText("Stuck.GrabbedLabel");
            if (grabbed ? effect.Preposition != "by" : effect.Adjective != "stuck" || effect.Preposition != "in")
                return null;
            string prefix = effect.Adjective + " " + effect.Preposition + " ";
            if (!source.StartsWith(prefix, StringComparison.Ordinal) || source.Length == prefix.Length)
                return null;
            return PanelText(grabbed ? "Stuck.GrabbedLabelWithSource" : "Stuck.LabelWithSource")?.StartReplace()
                .SetArgument("name", PanelReference(source.Substring(prefix.Length)), Silent: true).ToString();
        }

        private static string LiquidCoveringDetails(LiquidVolume liquid, string source)
        {
            if (liquid == null)
                return source == "Covered in liquid." ? PanelText("LiquidCovered.Unknown") : null;
            string prefix = "Covered in " + liquid.Volume.Things("dram") + " of ";
            if (!source.StartsWith(prefix, StringComparison.Ordinal) || !source.EndsWith(".", StringComparison.Ordinal)
                || PanelText("LiquidCovered.Volume") is not string frame)
                return null;
            string name = NativeParameterReplacers.StripRoundMarks(source.Substring(prefix.Length, source.Length - prefix.Length - 1));
            if (string.IsNullOrWhiteSpace(name))
                return PanelText("LiquidCovered.Unknown");
            return frame.StartReplace().SetArgument("volume", liquid.Volume).SetArgument("name", name, Silent: true).ToString();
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

        private static string StuckDetails(Stuck effect, string source)
        {
            bool grabbed = IsGrabbed(effect);
            if (!grabbed && effect.Adjective is not ("stuck" or "被困"))
                return null;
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
                string frame = PanelText(grabbed ? "Stuck.GrabbedWithSource" : "Stuck.WithSource");
                text = frame?.StartReplace().SetArgument("name", PanelReference(lead.Substring(withSource.Length)), Silent: true).ToString();
            }
            else if (lead.StartsWith(withoutSource, StringComparison.Ordinal) && lead.EndsWith(".", StringComparison.Ordinal))
            {
                text = PanelText(grabbed ? "Stuck.GrabbedWithoutSource" : "Stuck.WithoutSource");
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
    internal static class EffectDisplayPatch
    {
        private static readonly MethodInfo Book = AccessTools.Method(typeof(GameObject), nameof(GameObject.ShowActiveEffects));
        private static readonly MethodInfo Line = AccessTools.Method(typeof(CharacterEffectLine), nameof(CharacterEffectLine.setData));
        private static readonly MethodInfo Details = AccessTools.Method(typeof(Effect), nameof(Effect.GetDetails));
        private static readonly MethodInfo Description = AccessTools.Method(typeof(Effect), nameof(Effect.GetDescription));

        private static IEnumerable<MethodBase> TargetMethods() => new[]
        {
            Book, Line, AccessTools.Method(typeof(CharacterStatusScreen), nameof(CharacterStatusScreen.HandleHighlightEffect)),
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
            var details = code.Where(instruction => instruction.Calls(Details)).ToArray();
            if (details.Length != 1)
                return code;
            if (original == Book)
                TranslateBook(code);
            AbilityDisplayPatch.ReplaceWith(details, nameof(AbilityStatusText.EffectDetails));
            return code;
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
}
