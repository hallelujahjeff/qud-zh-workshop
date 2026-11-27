namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Runtime.CompilerServices;
    using System.Text;
    using System.Text.RegularExpressions;
    using ConsoleLib.Console;
    using HarmonyLib;
    using XRL;
    using XRL.Language;
    using XRL.Liquids;
    using XRL.Liquids.Parts;
    using XRL.World;
    using XRL.World.Capabilities;
    using XRL.World.Parts;
    using XRL.World.Text;
    using XRL.World.Text.Delegates;
    using LiquidSoupSpawner = XRL.Liquids.Parts.SoupSludgeSpawner;

    [HarmonyPatch(typeof(LiquidVolume), "GetNameForCleaningMessage")]
    internal static class CleaningSelfArchivePatch
    {
        private static void Postfix(GameObject Actor, GameObject Object, ref string __result)
        {
            if (Actor == Object && ClassicInterfaceText.Find("QudL10n.RightPanelLog.Cleaning", "Self") is string name)
                __result = NativeParameterReplacers.StripRoundMarks(name);
        }
    }

    [HarmonyPatch(typeof(LiquidReplacers), nameof(LiquidReplacers.EitherOrList))]
    internal static class LiquidEitherListPatch
    {
        private static string PrefixText(string original) => QuestText.IsChinese ? "" : original;

        private static string Join(IReadOnlyList<string> names, bool serial)
            => QuestText.IsChinese ? NativeParameterReplacers.EitherList(null, names) : Translator.MakeOrList(names, serial);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var makeOrList = AccessTools.DeclaredMethod(typeof(Grammar), nameof(Grammar.MakeOrList),
                new[] { typeof(IReadOnlyList<string>), typeof(bool) });
            foreach (var op in instructions)
            {
                if (op.Calls(makeOrList))
                    op.operand = AccessTools.DeclaredMethod(typeof(LiquidEitherListPatch), nameof(Join));
                yield return op;
                if (op.LoadsConstant("either "))
                    yield return CodeInstruction.Call(typeof(LiquidEitherListPatch), nameof(PrefixText));
            }
        }
    }

    internal static class LiquidNoticeText
    {
        internal const string Prefix = "QudL10n.RightPanelLog.";
        internal const string Drink = Prefix + "DrinkMessage";
        internal const string Scald = "QudNativeReview MessageOnDrink Message";
        internal const string Slip = Prefix + "Narrative.slipperyMessage";
        internal const string Damage = Prefix + "LiquidDamage";

        internal static string DamageSource(string source) => source switch
        {
            "from {{G|acid}}!" or "因 {{G|酸液}}！" or "因{{G|酸液腐蚀}}！" => "ContactAcid",
            "from {{G|drinking acid}}!" or "因 {{G|喝下酸液}}！" or "因{{G|喝下酸液}}！" => "DrinkAcid",
            "from {{K|drinking asphalt}}!" or "因 {{K|喝下沥青}}！" or "因{{K|喝下沥青}}！" => "DrinkAsphalt",
            "from {{lava|drinking lava}}!" or "因 {{lava|喝下岩浆}}！" or "因{{lava|喝下岩浆}}！" => "DrinkLava",
            _ => null,
        };

        internal static string Lookup(string original, string scope)
            => QuestText.IsChinese && !string.IsNullOrEmpty(original) && Strings.TryGetString(scope, original, out string text)
                ? text : original;
    }

    internal static class SludgeDisplayText
    {
        private const string Scope = "QudL10n SoupSludge complete name";
        private static readonly ConditionalWeakTable<SoupSludge, Dictionary<string, string>> Captures = new();

        internal static string Species(string raw) => ClassicInterfaceText.Find(Scope, raw);

        internal static string Resolve(SoupSludge sludge, string raw)
            => Captures.TryGetValue(sludge, out var captured) && captured.TryGetValue(raw, out string localized) ? localized : null;

        internal static void Remember(SoupSludge sludge, string raw, string localized)
            => Captures.GetOrCreateValue(sludge)[raw] = localized;

        internal static void CopyCaptures(SoupSludge source, SoupSludge target)
        {
            Captures.Remove(target);
            if (Captures.TryGetValue(source, out var captured))
                Captures.Add(target, new Dictionary<string, string>(captured));
        }

        internal static string Name(GameObject item, string raw)
        {
            if (raw.IndexOf("sludge", StringComparison.OrdinalIgnoreCase) < 0 || item.GetPart<SoupSludge>() is not SoupSludge sludge
                || sludge.ComponentLiquids.Count == 0)
                return null;
            if (Resolve(sludge, raw) is string name)
                return name;
            string common = SoupSludge.GetPrefix(sludge.ComponentLiquids.Count) + "sludge";
            return !item.HasProperName && string.Equals(raw, common, StringComparison.OrdinalIgnoreCase) ? Species(common) : null;
        }
    }

    [HarmonyPatch(typeof(SoupSludge), nameof(SoupSludge.CatalyzeName))]
    internal static class SludgeCatalysisNamePatch
    {
        private static string Record(string source, string previous, string next, StringComparison comparison, bool titleCase, SoupSludge sludge)
        {
            string result = global::Extensions.Replace(source, previous, next, comparison, titleCase);
            if (QuestText.IsChinese && source.IndexOf(previous, comparison) >= 0 && SludgeDisplayText.Species(next) is string species)
            {
                string localized = global::Extensions.Replace(source, previous, NativeParameterReplacers.StripRoundMarks(species),
                    comparison, RespectTitleCase: false);
                SludgeDisplayText.Remember(sludge, result, NativeParameterReplacers.StripRoundMarks(localized) + CombatNoticeText.Mark);
            }
            return result;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var replace = AccessTools.DeclaredMethod(typeof(global::Extensions), nameof(global::Extensions.Replace),
                new[] { typeof(string), typeof(string), typeof(string), typeof(StringComparison), typeof(bool) });
            for (int index = code.Count - 1; index >= 0; index--)
            {
                if (!code[index].Calls(replace) || !PlaceNameGenerationPatch.Unlabelled(code[index]))
                    continue;
                code[index] = CodeInstruction.Call(typeof(SludgeCatalysisNamePatch), nameof(Record));
                code.Insert(index, new CodeInstruction(OpCodes.Ldarg_0));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(SocialRoles), nameof(SocialRoles.HandleEvent), new[] { typeof(GetDisplayNameEvent) })]
    internal static class SocialRoleDisplayPatch
    {
        internal const string TitleScope = "QudL10n.DialogueFaction.Titles";
        private const string CultScope = "QudL10n.DialogueFaction.CultRole";
        private const string MemberPrefix = "member of the ";
        private const string LeaderPrefix = "{{W|leader of the ";

        internal static string Title(string raw)
            => ClassicInterfaceText.Find(TitleScope, raw)
                ?? ClassicInterfaceText.Find("QudL10n.Character.NamedTitle", raw)
                ?? HeroTitleText.Find(raw) ?? raw;

        private static string Present(string raw, SocialRoles roles, GetDisplayNameEvent display)
        {
            if (!QuestText.IsChinese || display.ForSort)
                return raw;
            var owner = roles.ParentObject;
            if (owner.GetPart<SoupSludge>() is SoupSludge sludge && SludgeDisplayText.Resolve(sludge, raw) is string projected)
                return projected;
            if (raw.EndsWith(" Pariah", StringComparison.Ordinal) && owner.GetBlueprint().DisplayName() is string species
                && raw == Grammar.MakeTitleCase(species) + " Pariah")
                return CharacterSheetText.Frame(TitleScope, "NamedPariah", ("creature", species)) ?? raw;
            if (raw.StartsWith(MemberPrefix, StringComparison.Ordinal) && raw.Length > MemberPrefix.Length)
                return Cult("Member", raw[MemberPrefix.Length..], owner) ?? raw;
            if (raw.StartsWith(LeaderPrefix, StringComparison.Ordinal) && raw.EndsWith("}}", StringComparison.Ordinal)
                && raw.Length > LeaderPrefix.Length + 2)
                return Cult("Leader", raw[LeaderPrefix.Length..^2], owner) ?? raw;
            return Title(raw);
        }

        private static string Cult(string role, string name, GameObject owner)
        {
            var faction = owner.GetPrimaryFactionObject();
            if (faction?.DisplayName != name)
                faction = Factions.GetByDisplayName(name);
            string localized = faction == null ? name : GeneratedFactionNamePatch.DisplayName(faction);
            return CharacterSheetText.Frame(CultScope, role, ("cultName", PlaceText.PresentDecorated(localized)));
        }

        private static void AddTitle(GetDisplayNameEvent display, string expanded, int order, SocialRoles roles, string raw)
        {
            if (QuestText.IsChinese && !display.ForSort && !display.ColorOnly)
            {
                string presented = Present(raw, roles, display);
                if (presented != raw)
                {
                    if (presented.Contains("=", StringComparison.Ordinal))
                        presented = GameText.VariableReplace(presented, roles.ParentObject, (GameObject)null, display.NoColor);
                    ArchiveNameProjection.RememberTitle(display, expanded, presented);
                }
            }
            display.AddTitle(expanded, order);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            var item = AccessTools.PropertyGetter(typeof(List<string>), "Item");
            var addTitle = AccessTools.DeclaredMethod(typeof(GetDisplayNameEvent), nameof(GetDisplayNameEvent.AddTitle),
                new[] { typeof(string), typeof(int) });
            int index = code.FindIndex(op => op.Calls(item)) + 1;
            int sink = code.FindIndex(op => op.Calls(addTitle));
            if (index > 0 && sink > index && code[index].IsStloc()
                && code.Count(op => op.Calls(item)) == 1 && code.Count(op => op.Calls(addTitle)) == 1
                && PlaceNameGenerationPatch.Unlabelled(code[index]) && PlaceNameGenerationPatch.Unlabelled(code[sink]))
            {
                var source = generator.DeclareLocal(typeof(string));
                code[sink].opcode = OpCodes.Call;
                code[sink].operand = AccessTools.DeclaredMethod(typeof(SocialRoleDisplayPatch), nameof(AddTitle));
                code.InsertRange(sink, new[] { CodeInstruction.LoadArgument(0), new CodeInstruction(OpCodes.Ldloc, source) });
                code.InsertRange(index, new[] { new CodeInstruction(OpCodes.Dup), new CodeInstruction(OpCodes.Stloc, source) });
            }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class LiquidSurfaceAdjectivePatch
    {
        private const string Scope = "QudL10n.ItemEquipment.Device.LiquidAdjective.";
        private static readonly Regex SmearTerm = new(@"\{\{[^{}]+\}\}|[^\s{}]+", RegexOptions.CultureInvariant);

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(LiquidVolume), nameof(LiquidVolume.ProcessSmear)),
            AccessTools.DeclaredMethod(typeof(LiquidVolume), nameof(LiquidVolume.ProcessStain)),
        };

        private static string Term(string kind, string value)
            => ClassicInterfaceText.Find(Scope + kind, value)
                ?? (Markup.Strip(value).Any(character => character is >= '\u3400' and <= '\u9fff') ? value : null);

        private static string Smear(string raw)
        {
            if (ClassicInterfaceText.Find(Scope + "Smear", raw) is string single)
                return single;
            var terms = SmearTerm.Matches(raw);
            if (terms.Count < 2)
                return raw;
            var parts = new string[terms.Count];
            int end = 0;
            for (int i = 0; i < terms.Count; i++)
            {
                Match term = terms[i];
                if (!string.IsNullOrWhiteSpace(raw[end..term.Index]))
                    return raw;
                string value = Term(i == terms.Count - 1 ? "Smear" : "SmearModifier", term.Value);
                if (value == null)
                    return raw;
                parts[i] = NativeParameterReplacers.StripRoundMarks(value);
                end = term.Index + term.Length;
            }
            return string.IsNullOrWhiteSpace(raw[end..]) ? string.Join("、", parts) : raw;
        }

        private static string Stain(string raw)
        {
            const string englishSuffix = "-stained";
            const string chinesePrefix = "沾有";
            const string chineseSuffix = "污渍的";
            string[] terms;
            if (raw.EndsWith(englishSuffix, StringComparison.Ordinal))
                terms = raw[..^englishSuffix.Length].Split(new[] { "-and-" }, StringSplitOptions.None);
            else if (raw.StartsWith(chinesePrefix, StringComparison.Ordinal) && raw.EndsWith(chineseSuffix, StringComparison.Ordinal))
                terms = raw[chinesePrefix.Length..^chineseSuffix.Length].Split('和');
            else
                return ClassicInterfaceText.Compact(Scope + "Stain", raw);
            if (terms.Length > 2 || Term("Stain", terms[0]) is not string first)
                return raw;
            if (terms.Length == 1)
                return CharacterSheetText.Frame(Scope + "StainFormat", "One", ("first", first)) ?? raw;
            return Term("Stain", terms[1]) is string second
                ? CharacterSheetText.Frame(Scope + "StainFormat", "Two", ("first", first), ("second", second)) ?? raw : raw;
        }

        private static void AddSmear(GetDisplayNameEvent display, string raw, int order)
            => display.AddAdjective(QuestText.IsChinese && !display.ForSort && !string.IsNullOrEmpty(raw)
                ? NativeParameterReplacers.StripRoundMarks(Smear(raw)) : raw, order);

        private static void AddStain(GetDisplayNameEvent display, string raw, int order)
            => display.AddAdjective(QuestText.IsChinese && !display.ForSort && !string.IsNullOrEmpty(raw)
                ? NativeParameterReplacers.StripRoundMarks(Stain(raw)) : raw, order);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
            => instructions.MethodReplacer(AccessTools.DeclaredMethod(typeof(GetDisplayNameEvent), nameof(GetDisplayNameEvent.AddAdjective)),
                AccessTools.DeclaredMethod(typeof(LiquidSurfaceAdjectivePatch), original.Name == nameof(LiquidVolume.ProcessSmear)
                    ? nameof(AddSmear) : nameof(AddStain)));
    }

    [HarmonyPatch(typeof(AltAdjectiveWhenPurityBelow), nameof(AltAdjectiveWhenPurityBelow.GetAdjective))]
    internal static class SaltAdjectivePatch
    {
        private static string Present(string original, AltAdjectiveWhenPurityBelow part)
        {
            const string scope = "Narrative.AltAdjectiveWhenPurityBelow.Alt";
            return QuestText.IsChinese && part.Liquid?.ID == "salt" && CreatureNoticeText.TryText(original, scope, out string name)
                ? NativeParameterReplacers.StripRoundMarks(name) : original;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var alt = AccessTools.Field(typeof(AltAdjectiveWhenPurityBelow), nameof(AltAdjectiveWhenPurityBelow.Alt));
            var word = AccessTools.Field(typeof(BaseLiquidPart.GetDescriptiveWordEvent), nameof(BaseLiquidPart.GetDescriptiveWordEvent.Word));
            var sites = Enumerable.Range(0, code.Count - 1).Where(i => code[i].LoadsField(alt)
                && code[i + 1].StoresField(word) && PlaceNameGenerationPatch.Unlabelled(code[i + 1])).ToArray();
            if (sites.Length == 1)
                code.InsertRange(sites[0] + 1, new[] { new CodeInstruction(OpCodes.Ldarg_0),
                    CodeInstruction.Call(typeof(SaltAdjectivePatch), nameof(Present)) });
            return code;
        }
    }

    [HarmonyPatch]
    internal static class NeutronFluxContainmentNoticePatch
    {
        private const string WarningScope = "QudL10n.RightPanelLog.LOC-003888";
        private const string TravelScope = "QudL10n.LOC-003887";
        private const string PourScope = "QudL10n.ItemEquipment.Device.MagneticContainment";
        private const string PowerStatus = "QudL10n.ItemEquipment.Device.PowerFailure";
        private const string CannotPourInto = " and cannot be poured into.";
        private const string CannotPourFrom = " and cannot be poured from.";
        private const string PourAnyway = ". Pour anyway?";
        private const string StopTravelling = " Do you want to stop travelling?";

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(NeutronFluxContainment), nameof(NeutronFluxContainment.HandleEvent), new[] { typeof(BeginTakeActionEvent) }),
            AccessTools.DeclaredMethod(typeof(NeutronFluxContainment), nameof(NeutronFluxContainment.HandleEvent), new[] { typeof(NeutronFluxPourExplodesEvent) }),
        };

        private static string Warning(string original, NeutronFluxContainment part)
            => QuestText.IsChinese ? RenderWarning(part) ?? original : original;

        private static string RenderWarning(NeutronFluxContainment part)
            => CharacterSheetText.Frame(WarningScope, "Warning", ("container", CreatureNoticeText.VisibleName(part.ParentObject)));

        private static string TravelWarning(string original, string question, NeutronFluxContainment part)
        {
            if (QuestText.IsChinese && RenderWarning(part) is string warning)
                return CharacterSheetText.Frame(TravelScope, "StopTravel", ("warning", warning)) ?? string.Concat(original, question);
            return string.Concat(original, question);
        }

        private static string PourFailure(string description, string separator, string status, string suffix, NeutronFluxContainment part)
        {
            if (QuestText.IsChinese)
            {
                string key = suffix == CannotPourInto ? "CannotPourInto" : "CannotPourFrom";
                string label = ClassicInterfaceText.Compact(PowerStatus, status);
                string result = CharacterSheetText.Frame(PourScope, key,
                    ("container", CreatureNoticeText.VisibleName(part.ParentObject, shortName: true)), ("status", label));
                if (result != null)
                    return result;
            }
            return string.Concat(description, separator, status, suffix);
        }

        private static string NoContainment(string original, NeutronFluxPourExplodesEvent e)
            => QuestText.IsChinese ? CharacterSheetText.Frame(PourScope, "NoContainment",
                ("destination", CreatureNoticeText.VisibleName(e.PouredTo))) ?? original : original;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            bool pour = original.GetParameters()[0].ParameterType == typeof(NeutronFluxPourExplodesEvent);
            var host = typeof(NeutronFluxContainmentNoticePatch);
            var warning = AccessTools.DeclaredMethod(typeof(NeutronFluxContainment), "GetWarningMessage");
            var pair = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var triple = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var four = AccessTools.Method(typeof(string), nameof(string.Concat), Enumerable.Repeat(typeof(string), 4).ToArray());
            for (int i = 0; i < code.Count; i++)
            {
                var op = code[i];
                string preceding = i > 0 && code[i - 1].opcode == OpCodes.Ldstr ? code[i - 1].operand as string : null;
                string binding = pour && op.Calls(four) && preceding is CannotPourInto or CannotPourFrom ? nameof(PourFailure)
                    : !pour && op.Calls(pair) && preceding == StopTravelling ? nameof(TravelWarning) : null;
                if (binding != null)
                {
                    yield return CodeInstruction.LoadArgument(0).MoveLabelsFrom(op);
                    op.operand = AccessTools.DeclaredMethod(host, binding);
                }
                yield return op;
                if (pour && op.Calls(triple) && preceding == PourAnyway)
                {
                    yield return CodeInstruction.LoadArgument(1);
                    yield return CodeInstruction.Call(host, nameof(NoContainment));
                }
                else if (!pour && op.Calls(warning) && i + 1 < code.Count && !code[i + 1].LoadsConstant(StopTravelling))
                {
                    yield return CodeInstruction.LoadArgument(0);
                    yield return CodeInstruction.Call(host, nameof(Warning));
                }
            }
        }
    }

    [HarmonyPatch]
    internal static class LiquidPartNoticePatch
    {
        private static readonly (Type Owner, string Method, Type[] Arguments, string[] Fields)[] Targets = {
            (typeof(DiseaseOnGoingProne), nameof(DiseaseOnGoingProne.ObjectGoingProne), new[] { typeof(BaseLiquidPart.ObjectGoingProneEvent).MakeByRefType() }, new[] { "Message" }),
            (typeof(PoisonOnGoingProne), nameof(PoisonOnGoingProne.ObjectGoingProne), new[] { typeof(BaseLiquidPart.ObjectGoingProneEvent).MakeByRefType() }, new[] { "Message" }),
            (typeof(RustOnGoingProne), nameof(RustOnGoingProne.ObjectGoingProne), new[] { typeof(BaseLiquidPart.ObjectGoingProneEvent).MakeByRefType() }, new[] { "Message" }),
            (typeof(LiquidSoupSpawner), nameof(LiquidSoupSpawner.ProcessTurns), new[] { typeof(LiquidVolume), typeof(GameObject), typeof(int) },
                new[] { "SpawnMessage", "StartMessage", "StopMessage" }),
            (typeof(LiquidProximityFrenzies), nameof(LiquidProximityFrenzies.TriggerEffect), new[] { typeof(GameObject) }, new[] { "Message" }),
            (typeof(TongueOnEat), nameof(TongueOnEat.FireEvent), new[] { typeof(Event) }, new[] { "Message" }),
            (typeof(WaterHydration), nameof(WaterHydration.Drank), new[] { typeof(BaseLiquidPart.DrankEvent).MakeByRefType() },
                new[] { "AmphibiousMessage", "FreshMessage" }),
            (typeof(CloningBehaviors), nameof(CloningBehaviors.Drank), new[] { typeof(BaseLiquidPart.DrankEvent).MakeByRefType() }, new[] { "DrinkMessage" }),
        };

        private static IEnumerable<MethodBase> TargetMethods()
            => Targets.Select(target => AccessTools.Method(target.Owner, target.Method, target.Arguments));

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var target = Targets.Single(row => row.Owner == original.DeclaringType);
            var bindings = new List<(int Index, string Scope)>();
            foreach (string name in target.Fields)
            {
                var field = AccessTools.Field(target.Owner, name);
                int[] reads = Enumerable.Range(0, code.Count - 1).Where(i => code[i].LoadsField(field)).ToArray();
                bool frenzy = target.Owner == typeof(LiquidProximityFrenzies);
                if (reads.Length != (frenzy ? 2 : 1) || !PlaceNameGenerationPatch.Unlabelled(code[reads[^1] + 1]))
                    return code;
                string scope = frenzy ? LiquidNoticeText.Prefix + "LiquidProximityFrenzy"
                    : original.Name == nameof(WaterHydration.Drank) ? LiquidNoticeText.Drink
                    : target.Owner == typeof(TongueOnEat) ? "QudL10n.LOC-014510" : LiquidNoticeText.Prefix + target.Owner.Name + "." + name;
                bindings.Add((reads[^1] + 1, scope));
            }
            foreach (var (index, scope) in bindings.OrderByDescending(row => row.Index))
                code.InsertRange(index, new[] { new CodeInstruction(OpCodes.Ldstr, scope),
                    CodeInstruction.Call(typeof(LiquidNoticeText), nameof(LiquidNoticeText.Lookup)) });
            return code;
        }
    }

    [HarmonyPatch(typeof(BaseLiquid), nameof(BaseLiquid.ObjectEnteredCell), new[] { typeof(LiquidVolume), typeof(IObjectCellInteractionEvent) })]
    internal static class LiquidSlipNoticePatch
    {
        private static string SlipMessage(string original) => LiquidNoticeText.Lookup(original, LiquidNoticeText.Slip);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var getter = AccessTools.PropertyGetter(typeof(BaseLiquid), nameof(BaseLiquid.SlipperyMessage));
            var reads = Enumerable.Range(0, code.Count - 1).Where(i => code[i].Calls(getter)).ToArray();
            // Each branch first checks the configured text and then reads it for rendering.
            if (reads.Length != 4 || !PlaceNameGenerationPatch.Unlabelled(code[reads[1] + 1])
                || !PlaceNameGenerationPatch.Unlabelled(code[reads[3] + 1]))
                return code;
            foreach (int index in new[] { reads[3], reads[1] })
                code.Insert(index + 1, CodeInstruction.Call(typeof(LiquidSlipNoticePatch), nameof(SlipMessage)));
            return code;
        }
    }

    [HarmonyPatch(typeof(BrainBrineOnDrink), nameof(BrainBrineOnDrink.Drank))]
    internal static class BrainBrineNoticePatch
    {
        private static string Taste(string original) => LiquidNoticeText.Lookup(original, LiquidNoticeText.Drink);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var append = AccessTools.Method(typeof(TextBuilder), nameof(TextBuilder.Compound), new[] { typeof(string) });
            int[] sites = Enumerable.Range(0, code.Count - 1).Where(i => code[i].LoadsConstant("It tastes salty. Your mind starts to swim.")
                && code[i + 1].Calls(append) && PlaceNameGenerationPatch.Unlabelled(code[i + 1])).ToArray();
            if (sites.Length == 1)
                code.Insert(sites[0] + 1, CodeInstruction.Call(typeof(BrainBrineNoticePatch), nameof(Taste)));
            return code;
        }
    }

    [HarmonyPatch(typeof(MessageOnDrink), nameof(MessageOnDrink.BuildMessage))]
    internal static class DrinkMessagePatch
    {
        private static void Prefix(ref string Message)
        {
            string reviewed = LiquidNoticeText.Lookup(Message, LiquidNoticeText.Drink);
            Message = reviewed != Message ? reviewed : LiquidNoticeText.Lookup(Message, LiquidNoticeText.Scald);
        }
    }

    [HarmonyPatch(typeof(SunSlagOnDrink), nameof(SunSlagOnDrink.BuildMessage))]
    internal static class SunSlagNoticePatch
    {
        private static void Prefix(ref string Message)
        {
            string gospel = LiquidNoticeText.Lookup(Message, "Native Review SunSlagOnDrink GospelText");
            if (gospel != Message)
                Message = gospel.Replace("=gospelTerrain=", "=terrain.t|reviewZhReference=")
                    .Replace("=gospelPlayer=", "=player.name=").Replace("=gospelLandmark=", "=landmark.nearest=");
            else
                Message = LiquidNoticeText.Lookup(Message, "HallelujahJeff.QudZh.SunSlagJournal");
        }
    }

    [HarmonyPatch(typeof(GlitchOnPour), nameof(GlitchOnPour.PourIntoCell))]
    internal static class WarmStaticZoneNoticePatch
    {
        private static string Present(string message) => LiquidNoticeText.Lookup(message, LiquidNoticeText.Prefix + "WarmStatic");
        private static string Accomplishment(string message) => LiquidNoticeText.Lookup(message, LiquidNoticeText.Prefix + "WarmStatic.Journal");

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var field = AccessTools.Field(typeof(GlitchOnPour), nameof(GlitchOnPour.MessageZone));
            var objectJournal = AccessTools.Field(typeof(GlitchOnPour), nameof(GlitchOnPour.AccomplishmentObject));
            var zoneJournal = AccessTools.Field(typeof(GlitchOnPour), nameof(GlitchOnPour.AccomplishmentZone));
            foreach (var op in instructions)
            {
                yield return op;
                if (op.LoadsField(field))
                    yield return CodeInstruction.Call(typeof(WarmStaticZoneNoticePatch), nameof(Present));
                else if (op.LoadsField(objectJournal) || op.LoadsField(zoneJournal))
                    yield return CodeInstruction.Call(typeof(WarmStaticZoneNoticePatch), nameof(Accomplishment));
            }
        }
    }

    [HarmonyPatch(typeof(BaseGlitchPart), nameof(BaseGlitchPart.GlitchLiquidComponents))]
    internal static class GlitchLiquidNoticePatch
    {
        private static string Present(string original, GameObject container, bool closed)
        {
            if (!QuestText.IsChinese)
                return original;
            string scope = LiquidNoticeText.Prefix + (closed ? "LOC-000506" : "LOC-000505");
            string key = (closed ? "The liquid mixture inside " : "") + "=objectName1= starts to glitch.";
            return CharacterSheetText.Frame(scope, key, ("objectName1", CreatureNoticeText.ReactionName(container))) ?? original;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var open = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var closed = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            for (int i = 0; i < code.Count; i++)
            {
                var op = code[i];
                yield return op;
                if (i > 0 && code[i - 1].LoadsConstant(" starts to glitch.") && (op.Calls(open) || op.Calls(closed)))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(op.Calls(closed) ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0);
                    yield return CodeInstruction.Call(typeof(GlitchLiquidNoticePatch), nameof(Present));
                }
            }
        }
    }

    [HarmonyPatch]
    internal static class GlitchBodyNoticePatch
    {
        internal const string SkillScope = "QudL10n.LOC-014402";
        internal const string MutationScope = "QudL10n.LOC-014404";
        internal const string Genome = "genome fluctuates and genes start turning on and off at random.";
        internal const string GenomeKey = "{{W|=possessive=genome fluctuates and genes start turning on and off at random.}}";
        internal const string SkillPrefix = "knowledge of {{rules|";
        internal const string MutationPrefix = "mutation {{rules|";
        internal const string SkillLink = "}} distorts into knowledge of {{rules|";
        internal const string MutationLink = "}} transmutes into the mutation {{rules|";
        internal const string SkillKey = "=possessive=knowledge of {{rules|=oldName=}} distorts into knowledge of {{rules|=newName=}}.";
        internal const string MutationKey = "=possessive=mutation {{rules|=oldName=}} transmutes into the mutation {{rules|=newName=}}.";
        internal const string SkillJournal = "You drank the raw entropy of the universe and your mind fluctuated in and out of coherence.";
        internal const string MutationJournal = "You drank the raw entropy of the universe and your genome fluctuated in and out of coherence.";

        private static string TranslateChange(string scope, string key, string prefix, string tail, string oldName, string newName)
            => QuestText.IsChinese && prefix.EndsWith(tail, StringComparison.Ordinal)
                ? CharacterSheetText.Frame(scope, key, ("possessive", prefix[..^tail.Length]),
                    ("oldName", oldName), ("newName", newName)) : null;

        private static TextBuilder AppendSkill(TextBuilder builder, string prefix, char separator, string oldName,
            string link, string newName, string suffix)
            => TranslateChange(SkillScope, SkillKey, prefix, SkillPrefix, oldName, newName) is string line
                ? builder.Compound(line, separator) : builder.Compound(prefix, separator).Append(oldName).Append(link).Append(newName).Append(suffix);

        private static StringBuilder AppendMutation(StringBuilder builder, string prefix, char separator, string oldName,
            string link, string newName, string suffix)
            => TranslateChange(MutationScope, MutationKey, prefix, MutationPrefix, oldName, newName) is string line
                ? builder.Compound(line, separator) : builder.Compound(prefix, separator).Append(oldName).Append(link).Append(newName).Append(suffix);

        private static StringBuilder AppendGenome(StringBuilder builder, string prefix, string suffix)
            => QuestText.IsChinese && prefix.EndsWith(Genome, StringComparison.Ordinal)
                && CharacterSheetText.Frame(MutationScope, GenomeKey, ("possessive", prefix[..^Genome.Length])) is string line
                ? builder.Clear().Append(line) : builder.Append(prefix).Append(suffix);

        private static string Journal(string raw)
            => ClassicInterfaceText.Find(raw == SkillJournal ? SkillScope : MutationScope, raw) ?? raw;

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(BaseGlitchPart), "GlitchSkills");
            yield return AccessTools.DeclaredMethod(typeof(BaseGlitchPart), "GlitchMutations");
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            bool skills = original.Name == "GlitchSkills";
            var builder = skills ? typeof(TextBuilder) : typeof(StringBuilder);
            var append = AccessTools.DeclaredMethod(builder, "Append", new[] { typeof(string) });
            var compound = skills
                ? AccessTools.DeclaredMethod(builder, "Compound", new[] { typeof(string), typeof(char) })
                : AccessTools.DeclaredMethod(typeof(global::Extensions), "Compound", new[] { builder, typeof(string), typeof(char) });
            int start = code.FindIndex(op => op.LoadsConstant(skills ? SkillPrefix : MutationPrefix));
            int link = code.FindIndex(op => op.LoadsConstant(skills ? SkillLink : MutationLink));
            int end = code.FindIndex(op => op.LoadsConstant("}}."));
            if (start >= 0 && start + 5 < link && link + 2 < end && end + 1 < code.Count
                && code[start + 3].LoadsConstant(10L) && code[start + 4].Calls(compound)
                && code[link - 1].Calls(append) && code[link + 1].Calls(append)
                && code[end - 1].Calls(append) && code[end + 1].Calls(append))
                ReplaceBuilderCalls(code, end + 1, skills ? nameof(AppendSkill) : nameof(AppendMutation),
                    start + 4, link - 1, link + 1, end - 1);
            if (!skills)
            {
                int genome = code.FindIndex(op => op.LoadsConstant(Genome));
                if (genome >= 0 && genome + 5 < code.Count && code[genome + 3].Calls(append)
                    && code[genome + 4].LoadsConstant("}}") && code[genome + 5].Calls(append))
                    ReplaceBuilderCalls(code, genome + 5, nameof(AppendGenome), genome + 3);
            }
            int journal = code.FindIndex(op => op.LoadsConstant(skills ? SkillJournal : MutationJournal));
            if (journal >= 0 && code.Skip(journal + 1).Take(12).Any(op => op.operand is MethodInfo call
                    && call.DeclaringType == typeof(Qud.API.JournalAPI) && call.Name == nameof(Qud.API.JournalAPI.AddAccomplishment)))
                code.Insert(journal + 1, CodeInstruction.Call(typeof(GlitchBodyNoticePatch), nameof(Journal)));
            return code;
        }

        private static void ReplaceBuilderCalls(List<CodeInstruction> code, int output, string renderer, params int[] intermediate)
        {
            if (!PlaceNameGenerationPatch.Unlabelled(code[output]) || intermediate.Any(i => !PlaceNameGenerationPatch.Unlabelled(code[i])))
                return;
            foreach (int i in intermediate)
            {
                code[i].opcode = OpCodes.Nop;
                code[i].operand = null;
            }
            code[output].opcode = OpCodes.Call;
            code[output].operand = AccessTools.DeclaredMethod(typeof(GlitchBodyNoticePatch), renderer);
        }
    }

    [HarmonyPatch(typeof(Transmutation), nameof(Transmutation.TransmuteObject))]
    internal static class GlitchTransformationNoticePatch
    {
        private static string Render(string message, GameObject subject, GameObject result)
        {
            if (message?.StartsWith("=subject.", StringComparison.Ordinal) != true)
                return null;
            string display = LiquidNoticeText.Lookup(message, LiquidNoticeText.Prefix + "WarmStatic");
            return display == message ? null : GameText.VariableReplace(display, subject, result);
        }

        private static string Present(string original, string message, GameObject subject, GameObject result)
            => Render(message, subject, result) ?? original;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var locals = original.GetMethodBody()?.LocalVariables;
            if (locals == null || locals.Count <= 5 || locals[2].LocalType != typeof(GameObject) || locals[5].LocalType != typeof(string))
                return code;
            var emit = AccessTools.Method(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.EmitMessage),
                new[] { typeof(string), typeof(char), typeof(bool), typeof(bool), typeof(bool), typeof(GameObject), typeof(GameObject), typeof(string) });
            int[] sites = Enumerable.Range(1, Math.Max(0, code.Count - 8)).Where(i => code[i].LoadsConstant((long)'W')
                && code[i - 1].opcode == OpCodes.Ldloc_S && code[i - 1].LocalIndex() == 5 && code[i + 7].Calls(emit)
                && PlaceNameGenerationPatch.Unlabelled(code[i])).ToArray();
            if (sites.Length == 1)
                code.InsertRange(sites[0], new[] { new CodeInstruction(OpCodes.Ldarg_S, (byte)5), new CodeInstruction(OpCodes.Ldarg_0),
                    new CodeInstruction(OpCodes.Ldloc_2), CodeInstruction.Call(typeof(GlitchTransformationNoticePatch), nameof(Present)) });

            var die = AccessTools.Method(typeof(GameObject), nameof(GameObject.Die));
            int deathSite = code.FindIndex(op => op.Calls(die));
            if (deathSite >= 0)
            {
                var call = code[deathSite];
                call.opcode = OpCodes.Call;
                call.operand = AccessTools.Method(typeof(SpecialDeathText), nameof(SpecialDeathText.DieWithDisplay));
                code.InsertRange(deathSite, new[] { new CodeInstruction(OpCodes.Ldarg_S, (byte)5).MoveLabelsFrom(call),
                    new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldloc_2),
                    CodeInstruction.Call(typeof(GlitchTransformationNoticePatch), nameof(Render)) });
            }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class WarmEffectWishDisplayPatch
    {
        private const string AppliedScope = LiquidNoticeText.Prefix + "LOC-014408";
        private const string NoTargetScope = LiquidNoticeText.Prefix + "LOC-014412";

        private static string Applied(string effectName, string separator, string targetName, string suffix, GameObject target, Effect effect)
            => DebugToolText.TryFind(AppliedScope, effect == null ? "Failed" : "Applied", out string frame)
                ? frame.StartReplace().SetArgument("target", CombatNoticeText.Actor(target), Silent: true)
                    .SetArgument("effect", NativeParameterReplacers.StripRoundMarks(effectName ?? ""), Silent: true).ToString()
                : string.Concat(effectName, separator, targetName, suffix);

        private static string NoTarget(string prefix, string effect, string suffix)
            => DebugToolText.TryFind(NoTargetScope, "NoTarget", out string frame)
                ? frame.StartReplace().SetArgument("effect", NativeParameterReplacers.StripRoundMarks(effect ?? ""), Silent: true).ToString()
                : string.Concat(prefix, effect, suffix);

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(BaseGlitchPart), nameof(BaseGlitchPart.WishWarmEffect));
            yield return AccessTools.DeclaredMethod(typeof(BaseGlitchPart), nameof(BaseGlitchPart.WishWarmEffectSpec));
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var concatThree = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var concatFour = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat),
                new[] { typeof(string), typeof(string), typeof(string), typeof(string) });
            var targetName = AccessTools.PropertyGetter(typeof(GameObject), nameof(GameObject.DisplayNameOnlyDirectAndStripped));
            int missing = code.FindIndex(op => op.LoadsConstant("No valid targets for "));
            if (missing >= 0 && code[missing + 4].Calls(concatThree))
                code[missing + 4].operand = AccessTools.DeclaredMethod(typeof(WarmEffectWishDisplayPatch), nameof(NoTarget));
            int applied = code.FindIndex(op => op.LoadsConstant(" applied to "));
            var effect = original.GetMethodBody()?.LocalVariables.FirstOrDefault(local => local.LocalType == typeof(Effect));
            if (applied >= 0 && effect != null && code[applied + 2].Calls(targetName) && code[applied + 3].LoadsConstant(".")
                && code[applied + 4].Calls(concatFour))
            {
                var call = code[applied + 4];
                call.operand = AccessTools.DeclaredMethod(typeof(WarmEffectWishDisplayPatch), nameof(Applied));
                var loadTarget = code[applied + 1];
                code.InsertRange(applied + 4, new[] { new CodeInstruction(loadTarget.opcode, loadTarget.operand).MoveLabelsFrom(call),
                    CodeInstruction.LoadLocal(effect.LocalIndex) });
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(DesalinationPellet), nameof(DesalinationPellet.PurifyLiquid))]
    internal static class DesalinationResultNoticePatch
    {
        private const string Scope = "QudNativeReview DesalinationPellet Message";
        private const string RawConvert = "=object.T= =object.verb:react= strangely with =subject.t= and =object.verb:convert= =pronouns.objective= to =volume.drams.of.liquid|strip=.";
        private const string ConfiguredConvert = "=object.T= 与 =subject.t= 发生了奇怪的 =object.verb:反应=，并将 =pronouns.objective= =object.verb:转化= 为 =volume.drams.of.liquid|strip=。";

        private static string Fizzle(string original) => LiquidNoticeText.Lookup(original, Scope);

        private static string ConvertResult(ReplaceBuilder original, string template, string before, string after,
            LiquidVolume volume, GameObject pellet)
        {
            if (!QuestText.IsChinese || (template != RawConvert && template != ConfiguredConvert)
                || !Strings.TryGetString(Scope, "Convert", out string frame))
                return original.ToString();
            ReplaceBuilder.Return(original);
            return frame.StartReplace().StripColors().SetArgument("pellet", CreatureNoticeText.VisibleName(pellet, shortName: true))
                .SetArgument("before", NativeParameterReplacers.StripRoundMarks(before))
                .SetArgument("after", NativeParameterReplacers.StripRoundMarks(after)).SetArgument("drams", volume.Volume).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var locals = original.GetMethodBody()?.LocalVariables;
            if (locals == null || locals.Count <= 4 || locals[3].LocalType != typeof(string) || locals[4].LocalType != typeof(string))
                return code;
            var closure = locals[0].LocalType;
            var oldLiquid = AccessTools.Field(closure, "oldLiquidName");
            var purifier = AccessTools.Field(closure, "purifier");
            var volume = AccessTools.Field(closure, "LV");
            if (oldLiquid?.FieldType != typeof(string) || purifier?.FieldType != typeof(GameObject) || volume?.FieldType != typeof(LiquidVolume))
                return code;
            int[] sites = Enumerable.Range(2, Math.Max(0, code.Count - 8)).Where(i => code[i].operand is MethodInfo method
                && method.DeclaringType == typeof(DesalinationPellet) && method.Name.Contains("SetupBuilder")
                && method.ReturnType == typeof(ReplaceBuilder) && code[i - 1].opcode == OpCodes.Ldloca_S
                && PlaceNameGenerationPatch.Unlabelled(code[i - 1])).ToArray();
            var fizzle = AccessTools.Field(typeof(DesalinationPellet), nameof(DesalinationPellet.Message));
            var destroy = AccessTools.Field(typeof(DesalinationPellet), nameof(DesalinationPellet.DestroyMessage));
            var convert = AccessTools.Field(typeof(DesalinationPellet), nameof(DesalinationPellet.ConvertMessage));
            if (sites.Length != 3 || !code[sites[0] - 2].LoadsField(destroy) || !code[sites[1] - 2].LoadsField(convert)
                || !code[sites[2] - 2].LoadsField(fizzle))
                return code;
            int consume = sites[1] + 6;
            var toString = AccessTools.Method(typeof(object), nameof(ToString), Type.EmptyTypes);
            if (!code[sites[1] + 1].LoadsConstant("newLiquid") || !code[consume - 1].Calls(toString)
                || code[consume].opcode != OpCodes.Stloc_S || code[consume].LocalIndex() != 4
                || !PlaceNameGenerationPatch.Unlabelled(code[consume - 1]))
                return code;

            code.Insert(sites[2] - 1, CodeInstruction.Call(typeof(DesalinationResultNoticePatch), nameof(Fizzle)));
            code[consume - 1] = CodeInstruction.Call(typeof(DesalinationResultNoticePatch), nameof(ConvertResult));
            code.InsertRange(consume - 1, new[] { new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldfld, convert),
                new CodeInstruction(OpCodes.Ldloc_0), new CodeInstruction(OpCodes.Ldfld, oldLiquid), new CodeInstruction(OpCodes.Ldloc_3),
                new CodeInstruction(OpCodes.Ldloc_0), new CodeInstruction(OpCodes.Ldfld, volume),
                new CodeInstruction(OpCodes.Ldloc_0), new CodeInstruction(OpCodes.Ldfld, purifier) });
            code.Insert(sites[0] - 1, CodeInstruction.Call(typeof(DesalinationResultNoticePatch), nameof(Fizzle)));
            return code;
        }
    }

    [HarmonyPatch(typeof(DesalinationPellet), nameof(DesalinationPellet.HandleEvent), new[] { typeof(InventoryActionEvent) })]
    internal static class DesalinationDropNoticePatch
    {
        private const string Scope = "QudL10n.RightPanelLog.LOC-002728";

        private static string DisplayName(GameObject item, bool container)
            => ClassicInterfaceText.Find(Scope, "Drop") == null ? (container ? item.t(Single: true) : item.an(Single: true))
                : item.GetDisplayName(Single: true, Short: true, WithoutTitles: container);

        private static string Present(string[] parts)
        {
            if (!QuestText.IsChinese || parts.Length != 6 || parts[0] != "You drop " || parts[2] != " into " || parts[4] != ".\n\n"
                || !Strings.TryGetString(Scope, "Drop", out string frame))
                return string.Concat(parts);
            return frame.StartReplace().SetArgument("pellet", NativeParameterReplacers.StripRoundMarks(parts[1]))
                .SetArgument("container", NativeParameterReplacers.StripRoundMarks(parts[3]))
                .SetArgument("result", NativeParameterReplacers.StripRoundMarks(parts[5])).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var purify = AccessTools.Method(typeof(DesalinationPellet), nameof(DesalinationPellet.PurifyLiquid));
            var sites = Enumerable.Range(2, Math.Max(0, code.Count - 2)).Where(i => code[i].Calls(concat)
                && code[i - 2].Calls(purify) && code[i - 1].opcode == OpCodes.Stelem_Ref).ToArray();
            if (sites.Length != 1 || code.Count(op => op.LoadsConstant("You drop ")) != 1)
                return code;
            int first = code.FindIndex(op => op.LoadsConstant("You drop "));
            int pellet = code.FindIndex(first, op => op.Calls(AccessTools.Method(typeof(GameObject), nameof(GameObject.an))));
            int container = code.FindIndex(first, op => op.Calls(AccessTools.Method(typeof(GameObject), nameof(GameObject.t))));
            if (pellet <= first || container <= pellet || container + 1 >= sites[0])
                return code;
            int pelletArgs = code.FindIndex(first + 1, op => op.LoadsConstant(int.MaxValue));
            int containerArgs = code.FindIndex(pellet + 1, op => op.LoadsConstant(int.MaxValue));
            if (pelletArgs <= first + 1 || pelletArgs >= pellet || containerArgs <= pellet + 1 || containerArgs >= container
                || code[pellet + 1].opcode != OpCodes.Stelem_Ref || code[container + 1].opcode != OpCodes.Stelem_Ref
                || !code[pelletArgs - 1].Calls(AccessTools.PropertyGetter(typeof(IPart), nameof(IPart.ParentObject)))
                || !code[containerArgs - 1].IsLdloc()
                || !code.Skip(pelletArgs).Take(pellet - pelletArgs + 1).All(PlaceNameGenerationPatch.Unlabelled)
                || !code.Skip(containerArgs).Take(container - containerArgs + 1).All(PlaceNameGenerationPatch.Unlabelled))
                return code;

            code[sites[0]].operand = AccessTools.Method(typeof(DesalinationDropNoticePatch), nameof(Present));
            foreach (var (start, end, isContainer) in new[] { (containerArgs, container, true), (pelletArgs, pellet, false) })
            {
                code.RemoveRange(start, end - start + 1);
                code.InsertRange(start, new[] { new CodeInstruction(isContainer ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0),
                    CodeInstruction.Call(typeof(DesalinationDropNoticePatch), nameof(DisplayName)) });
            }
            return code;
        }
    }
}
