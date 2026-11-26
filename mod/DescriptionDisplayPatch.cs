namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Text.RegularExpressions;
    using Cysharp.Text;
    using HarmonyLib;
    using XRL;
    using XRL.Language;
    using XRL.World.AI.GoalHandlers;
    using XRL.World;
    using XRL.World.ObjectBuilders;
    using XRL.World.Parts;
    using XRL.World.Skills;
    using XRL.World.Text;
    using XRL.World.Text.Attributes;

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
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var append = AccessTools.DeclaredMethod(typeof(Extensions), nameof(Extensions.AppendRules),
                new[] { typeof(TextBuilder), typeof(string) });
            int site = code.FindIndex(op => op.Calls(append));
            if (site >= 0 && PlaceNameGenerationPatch.Unlabelled(code[site]))
                code.Insert(site, CodeInstruction.Call(typeof(CherubDisplayText), nameof(CherubDisplayText.Rules)));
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
            if (!display.ForSort && QuestText.IsChinese)
            {
                const string scope = "QudL10n.ItemEquipment.GeneratedName.StoredAdjective";
                if (adjective == "{{c|mechanical}}" && display.Object?.HasPart<Robot>() == true)
                    adjective = ClassicInterfaceText.Compact(MechanicalDescriptionText.Scope, adjective);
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
        private static string Label(string raw) => ClassicInterfaceText.Find(Scope + raw, raw) ?? raw;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var append = AccessTools.Method(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(string) });
            int index = Enumerable.Range(1, code.Count - 1)
                .FirstOrDefault(i => code[i - 1].IsLdarg(3) && code[i].Calls(append));
            if (index > 0)
                code.Insert(index, CodeInstruction.Call(typeof(ArmorBonusDisplayPatch), nameof(Label)).MoveLabelsFrom(code[index]));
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
        private static bool AppendFeeling(SmartItem item, GetShortDescriptionEvent e)
        {
            if (!QuestText.IsChinese)
                return false;
            string text = CharacterSheetText.Frame(SentientItemText.Feeling, item.GetFeelingDescription(),
                ("name", item.Name ?? ""));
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

        [ThreadStatic]
        internal static Description Inspecting;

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

        private static string Project(string raw, Description description, string context)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(raw))
                return raw;
            if (raw == "A really ugly specimen." && ClassicInterfaceText.Find("Description Default Text", raw) is string defaultText)
                return defaultText;
            if (raw == description._Short && description.ParentObject is GameObject parent
                && (CherubDisplayText.Description(parent, raw) ?? MechanicalDescriptionText.Description(parent, raw)
                    ?? CryptWall(parent, raw) ?? RegionalCreatureDisplayPatch.Inspection(parent, raw)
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
            return (Inspecting == description || context == "Tinkering") && Strings.TryGetString(Scope, raw, out string text)
                ? text : raw;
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
                    loadDescription, new CodeInstruction(OpCodes.Ldarg_3),
                    CodeInstruction.Call(typeof(DescriptionDisplayPatch), nameof(Project)),
                });
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(Description), nameof(Description.GetLongDescription), new[] { typeof(TextBuilder) })]
    internal static class InspectDescriptionPatch
    {
        private static void Prefix(Description __instance, out Description __state)
        {
            __state = DescriptionDisplayPatch.Inspecting;
            if (QuestText.IsChinese)
                DescriptionDisplayPatch.Inspecting = __instance;
        }

        private static Exception Finalizer(Description __state, Exception __exception)
        {
            DescriptionDisplayPatch.Inspecting = __state;
            return __exception;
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
            if (!QuestText.IsChinese || raw == null || raw != builder.PrimaryBase || builder.Object is not GameObject item)
                return raw;
            string cloneName = ClonelingDisplayName.Project(item, raw);
            if (cloneName != raw)
                return cloneName;
            string deployment = DeploymentNamePatch.Project(item, raw);
            if (deployment == raw)
                deployment = GeneratedItemName(item, raw);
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
                if (exits.Length != 1)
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
