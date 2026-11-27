namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Runtime.CompilerServices;
    using ConsoleLib.Console;
    using HarmonyLib;
    using XRL;
    using XRL.Language;
    using XRL.Messages;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Anatomy;
    using XRL.World.Effects;
    using XRL.World.Parts;
    using XRL.World.Parts.Mutation;
    using XRL.World.Parts.Skill;
    using XRL.World.Text;
    using XRL.World.Text.Attributes;

    internal static class CombatNoticeText
    {
        internal const string Mark = "〔第2轮〕";

        internal static string Actor(GameObject actor)
            => actor.IsPlayer() ? "你" : Name(actor);

        internal static string Name(GameObject obj)
            => obj.GetDisplayName(WithoutTitles: true, Short: true, Reference: true).Replace(Mark, "");

        internal static string Reference(string text)
            => NativeParameterReplacers.StripRoundMarks(NarrativeDisplayPatch.OwnedReference(text));
    }

    [HarmonyPatch(typeof(Persuasion_Berate), nameof(Persuasion_Berate.HandleEvent), new[] { typeof(CommandEvent) })]
    internal static class BerateRangeNoticePatch
    {
        private const string Prefix = "That is out of range! (";
        private const string Suffix = " squares)";
        private const string Scope = "QudL10n.LOC-014746";

        internal static string Range(string prefix, string distance, string suffix)
            => ClassicInterfaceText.Find(Scope, Prefix + "=range=" + Suffix) is string template
                ? template.StartReplace().SetArgument("range", distance).ToString()
                : string.Concat(prefix, distance, suffix);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var format = AccessTools.DeclaredMethod(typeof(int), nameof(ToString), Type.EmptyTypes);
            var fail = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Fail), new[] { typeof(string) });
            var maximum = AccessTools.DeclaredField(typeof(Persuasion_Berate), "VOCAL_RANGE");
            int[] sites = Enumerable.Range(6, code.Count - 7).Where(i => code[i - 6].LoadsConstant(Prefix)
                && code[i - 5].LoadsField(maximum) && code[i - 2].Calls(format)
                && code[i - 1].LoadsConstant(Suffix) && code[i].Calls(concat) && code[i + 1].Calls(fail)).ToArray();
            if (sites.Length == 1)
                code[sites[0]].operand = AccessTools.DeclaredMethod(typeof(BerateRangeNoticePatch), nameof(Range));
            return code;
        }
    }

    [HarmonyPatch(typeof(Persuasion_MenacingStare), nameof(Persuasion_MenacingStare.PickStare))]
    internal static class MenacingStareRangePatch
    {
        private const string Prefix = "That is out of range! (";

        private static string Range(string original, int maximum)
        {
            string key = maximum == 1 ? "That is out of range! (=range= square)" : "That is out of range! (=range= squares)";
            return ClassicInterfaceText.Find("QudL10n.LOC-014750", key) is string template
                ? template.StartReplace().SetArgument("range", maximum).ToString() : original;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var fail = AccessTools.Method(typeof(GameObject), nameof(GameObject.Fail), new[] { typeof(string) });
            int[] sites = Enumerable.Range(2, code.Count - 3).Where(i => code[i].Calls(concat) && code[i + 1].Calls(fail)
                && code[i - 2].LoadsConstant(")") && code.Take(i).Count(op => op.LoadsConstant(Prefix)) == 1).ToArray();
            if (sites.Length == 1)
                code.InsertRange(sites[0] + 1, new[] { new CodeInstruction(OpCodes.Ldarg_3),
                    CodeInstruction.Call(typeof(MenacingStareRangePatch), nameof(Range)) });
            return code;
        }
    }

    [HarmonyPatch(typeof(Persuasion_Proselytize), nameof(Persuasion_Proselytize.AttemptProselytization))]
    internal static class AlreadyProselytizedNoticePatch
    {
        private const string Prefix = "You have already proselytized ";
        private const string Key = "You have already proselytized =target.exactDefiniteName=.";

        private static string Notice(string prefix, string nativeName, string suffix)
        {
            string template = ClassicInterfaceText.Find("QudL10n.LOC-014751", Key);
            // The original call has already resolved the definite name and its display attributes.
            return template == null ? string.Concat(prefix, nativeName, suffix)
                : template.Replace("=target.exactDefiniteName", "=target", StringComparison.Ordinal)
                    .StartReplace().SetArgument("target", nativeName).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var fail = AccessTools.Method(typeof(GameObject), nameof(GameObject.Fail), new[] { typeof(string) });
            int start = code.FindIndex(op => op.LoadsConstant(Prefix));
            if (start < 0 || code.Count(op => op.LoadsConstant(Prefix)) != 1)
                return code;
            int site = code.FindIndex(start + 1, op => op.Calls(concat));
            if (site > start + 2 && site + 1 < code.Count && code[site - 1].LoadsConstant(".") && code[site + 1].Calls(fail)
                && code[site - 2].operand is MethodInfo name && name.DeclaringType == typeof(GameObject) && name.Name == nameof(GameObject.t))
                code[site].operand = AccessTools.DeclaredMethod(typeof(AlreadyProselytizedNoticePatch), nameof(Notice));
            return code;
        }
    }

    [HarmonyPatch]
    internal static class MissingLimbsDisplayPatch
    {
        internal const string Scope = "QudL10n.CombatDamage.MissingLimbs";
        private const string Uncounted = "Body MissingParts summary list item (single, unfound by name)";

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(Body), nameof(Body.GetMissingLimbsDescription), new[] { typeof(TextBuilder), typeof(bool) });
            yield return AccessTools.DeclaredMethod(typeof(Body), "SummarizeMissingBodyParts");
        }

        internal static string PartName(BodyPart part)
            => NativeParameterReplacers.DescribePart(part.Name, concise: true, out string name) ? name : part.Name;

        private static string Part(ReplaceBuilder builder, string original, string context, bool spammy)
        {
            if (!QuestText.IsChinese || !ScopedStringLoadPatch.TryGet(Scope, "CountedPart", out string frame))
                return Strings.InlineLocalizationMatch(builder, original, context, spammy);
            var arguments = (ReplaceBuilder.Core)builder;
            var part = (BodyPart)arguments.GetArgument("part");
            string name = PartName(part);
            int count = arguments.TryGetArgument("num", out object value) && value is int number ? number : 1;
            ReplaceBuilder.Return(builder);
            if (context == Uncounted)
                return name;
            string unit = part.Plural ? (name is "双手" or "双脚" ? "" : "组") : (part.VariantType ?? part.Type) switch
            {
                "Hand" or "Foot" or "Eye" or "Ear" or "Wing" or "Cheliped" => "只",
                "Arm" or "Leg" or "Tail" or "Tentacle" => "条",
                _ => "个",
            };
            return NativeParameterReplacers.StripRoundMarks(frame.StartReplace()
                .SetArgument("count", count == 1 ? "一" : count.ToString(CultureInfo.InvariantCulture), Silent: true)
                .SetArgument("part", unit + name, Silent: true).ToString());
        }

        private static string Summary(ReplaceBuilder builder, string original, string context, bool spammy, Body body)
        {
            bool disability = context == "Body MissingParts Description";
            if (!QuestText.IsChinese || !ScopedStringLoadPatch.TryGet(Scope, disability ? "WithDisability" : "Simple", out string frame)
                || !ScopedStringLoadPatch.TryGet(Scope, "CountedPart", out _))
                return Strings.InlineLocalizationMatch(builder, original, context, spammy);
            var arguments = (ReplaceBuilder.Core)builder;
            var display = frame.StartReplace().SetArgument("subject", CombatNoticeText.Actor(body.ParentObject), Silent: true)
                .SetArgument("missing", string.Join("、", (List<string>)arguments.GetArgument("mainSummary")), Silent: true);
            if (disability)
                display.SetArgument("disabled", string.Join("、", (List<string>)arguments.GetArgument("abstractSummary")), Silent: true);
            ReplaceBuilder.Return(builder);
            return display.ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var native = AccessTools.DeclaredMethod(typeof(Strings), nameof(Strings.InlineLocalizationMatch),
                new[] { typeof(ReplaceBuilder), typeof(string), typeof(string), typeof(bool) });
            bool summary = original.Name == nameof(Body.GetMissingLimbsDescription);
            var sites = code.Where(op => op.Calls(native)).ToArray();
            if (sites.Length == (summary ? 2 : 3))
                foreach (var site in sites)
                {
                    if (summary)
                        code.Insert(code.IndexOf(site), new CodeInstruction(OpCodes.Ldarg_0));
                    site.operand = AccessTools.DeclaredMethod(typeof(MissingLimbsDisplayPatch), summary ? nameof(Summary) : nameof(Part));
                }
            return code;
        }
    }

    [HarmonyPatch(typeof(PickTarget), nameof(PickTarget.ShowPicker))]
    internal static class CombatTargetPickerPatch
    {
        private const string Scope = "QudL10n.CombatDamage.Targeting.PickerLabel";

        internal static void Prefix(ref string Label)
        {
            if (QuestText.IsChinese && !string.IsNullOrEmpty(Label) && ScopedStringLoadPatch.TryGet(Scope, Label, out string display))
                Label = display;
        }
    }

    [HarmonyPatch(typeof(PsychicHunterSystem), nameof(PsychicHunterSystem.CreateSeekerHunters))]
    internal static class SeekerRankDisplayPatch
    {
        internal static string Rank(string source)
            => QuestText.IsChinese && ScopedStringLoadPatch.TryGet("QudL10n.CombatDamage.SeekerRank", source, out string display)
                ? NativeParameterReplacers.StripRoundMarks(display) : source;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var set = AccessTools.DeclaredMethod(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument),
                new[] { typeof(string), typeof(object), typeof(bool) });
            int rank = code.FindIndex(op => op.LoadsConstant("rank"));
            if (rank >= 0 && rank + 3 < code.Count && code[rank + 1].IsLdloc() && code[rank + 2].opcode == OpCodes.Ldc_I4_0
                && code[rank + 3].Calls(set))
                code.Insert(rank + 2, CodeInstruction.Call(typeof(SeekerRankDisplayPatch), nameof(Rank)));
            return code;
        }
    }

    [HarmonyPatch]
    internal static class ConfiguredCombatNoticePatch
    {
        private const string Prefix = "QudL10n.RightPanelLog.";
        private const string GasScope = Prefix + "BlowAwayGas";
        private static readonly MethodInfo Cocoon = AccessTools.DeclaredMethod(typeof(TimeCubeProtection), nameof(TimeCubeProtection.IncrementHarm));
        private static readonly MethodInfo RangedDeflection = AccessTools.DeclaredMethod(typeof(CancelRangedAttacks),
            nameof(CancelRangedAttacks.HandleEvent), new[] { typeof(DefenderMissileHitEvent) });
        private static readonly MethodInfo DamageTeleport = AccessTools.DeclaredMethod(typeof(RandomLongRangeTeleportOnDamage), "PerformTeleport");
        private static readonly Type ObjectRef = typeof(GameObject).MakeByRefType();
        private static readonly Type BoolRef = typeof(bool).MakeByRefType();
        private const string ProjectileObstruction = "QudNativeReview TreatAsSolid Message";
        private static readonly Dictionary<MethodBase, (string Scope, int Sites)> Routes = new()
        {
            [Cocoon] = (Prefix + "TimeCubeProtection", 1),
            [RangedDeflection] = ("QudNativeReview CancelRangedAttacks Message", 1),
            [DamageTeleport] = ("QudNativeReview RandomLongRangeTeleportOnDamage Message", 1),
            [AccessTools.DeclaredMethod(typeof(DestroyOnUnequip), nameof(DestroyOnUnequip.HandleEvent), new[] { typeof(UnequippedEvent) })]
                = ("DestroyOnUnequip Default Message", 1),
            [AccessTools.DeclaredMethod(typeof(LifeSaver), nameof(LifeSaver.CheckLifeSaverActivation))]
                = ("QudNativeReview LifeSaver Message", 2),
            [AccessTools.DeclaredMethod(typeof(NephalProperties), nameof(NephalProperties.HandleEvent), new[] { typeof(TookDamageEvent) })]
                = ("QudNativeReview NephalProperties PhaseMessage", 1),
            [AccessTools.DeclaredMethod(typeof(SplitOnDeath), nameof(SplitOnDeath.Split))]
                = ("QudNativeReview SplitOnDeath Message", 1),
            [AccessTools.DeclaredMethod(typeof(TreatAsSolid), nameof(TreatAsSolid.Match), new[] {
                typeof(Cell), typeof(GameObject), ObjectRef, BoolRef, BoolRef, typeof(GameObject), typeof(GameObject),
                typeof(GameObject), typeof(bool), typeof(bool), typeof(bool),
            })] = (ProjectileObstruction, 1),
            [AccessTools.DeclaredMethod(typeof(TreatAsSolid), nameof(TreatAsSolid.Match), new[] {
                typeof(GameObject), typeof(GameObject), BoolRef, BoolRef, typeof(GameObject), typeof(GameObject),
                typeof(GameObject), typeof(bool), typeof(bool), typeof(bool), typeof(Cell),
            })] = (ProjectileObstruction, 1),
            [AccessTools.DeclaredMethod(typeof(TreatAsSolid), nameof(TreatAsSolid.Match), new[] {
                typeof(GameObject), typeof(GameObject), typeof(GameObject), typeof(GameObject), typeof(GameObject),
                typeof(bool), typeof(bool), typeof(bool), typeof(Cell),
            })] = (ProjectileObstruction, 1),
            [AccessTools.DeclaredMethod(typeof(PortableWall), nameof(PortableWall.HandleEvent), new[] { typeof(InventoryActionEvent) })]
                = ("PortableWall default Message", 1),
            [AccessTools.DeclaredMethod(typeof(PortableWall), "ExamineFailure")]
                = (Prefix + "LOC-003937", 1),
        };

        private static IEnumerable<MethodBase> TargetMethods() => Routes.Keys;

        internal static string Translate(string original, string scope)
            => QuestText.IsChinese && !string.IsNullOrEmpty(original)
                && Strings.TryGetString(scope, original, out string translated) && !string.IsNullOrEmpty(translated)
                ? translated : original;

        private static string Replace(string original, GameObject subject, GameObject obj, bool stripColors, string scope)
            => GameText.VariableReplace(Translate(original, scope), subject, obj, stripColors);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var code = instructions.ToList();
            var (scope, count) = Routes[__originalMethod];
            bool startsBuilder = __originalMethod == Cocoon || __originalMethod == RangedDeflection || __originalMethod == DamageTeleport;
            var stock = startsBuilder
                ? AccessTools.Method(typeof(GameText), nameof(GameText.StartReplace), new[] { typeof(string) })
                : AccessTools.Method(typeof(GameText), nameof(GameText.VariableReplace),
                    new[] { typeof(string), typeof(GameObject), typeof(GameObject), typeof(bool) });
            var sites = Enumerable.Range(0, code.Count).Where(i => code[i].Calls(stock)).ToArray();
            if (sites.Length != count || !sites.All(i => PlaceNameGenerationPatch.Unlabelled(code[i])))
                return code;
            foreach (int site in sites.Reverse())
            {
                if (!startsBuilder)
                    code[site].operand = AccessTools.DeclaredMethod(typeof(ConfiguredCombatNoticePatch), nameof(Replace));
                code.Insert(site, new CodeInstruction(OpCodes.Ldstr, scope));
                if (startsBuilder)
                    code.Insert(site + 1, CodeInstruction.Call(typeof(ConfiguredCombatNoticePatch), nameof(Translate)));
            }
            return code;
        }

        [HarmonyPatch(typeof(BlowAwayGas), nameof(BlowAwayGas.BlowAway))]
        internal static class GasDisplay
        {
            private static void Record(List<string> names, string name, GameObject gas, ref Dictionary<string, GameObject> objects)
            {
                names.Add(name);
                if (QuestText.IsChinese && !string.IsNullOrEmpty(name))
                    (objects ??= new Dictionary<string, GameObject>(StringComparer.Ordinal)).Add(name, gas);
            }

            private static ReplaceBuilder Begin(string original, out bool translated)
            {
                string template = Translate(original, GasScope);
                translated = !ReferenceEquals(original, template);
                return template.StartReplace();
            }

            private static string Name(string original, Dictionary<string, GameObject> objects, bool translated)
                => translated && !string.IsNullOrEmpty(original) && objects != null && objects.TryGetValue(original, out var gas)
                    ? NativeParameterReplacers.StripRoundMarks(CombatNoticeText.Name(gas)) : original;

            private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
            {
                var code = instructions.ToList();
                var add = AccessTools.Method(typeof(List<string>), nameof(List<string>.Add));
                var start = AccessTools.Method(typeof(GameText), nameof(GameText.StartReplace), new[] { typeof(string) });
                var set = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument),
                    new[] { typeof(string), typeof(object), typeof(bool) });
                var render = AccessTools.Field(typeof(GameObject), nameof(GameObject.Render));
                var display = AccessTools.Field(typeof(Render), nameof(Render.DisplayName));
                var records = Enumerable.Range(3, code.Count - 3).Where(i => code[i].Calls(add)
                    && code[i - 3].IsLdloc() && code[i - 2].LoadsField(render) && code[i - 1].LoadsField(display)).ToArray();
                var begins = Enumerable.Range(0, code.Count).Where(i => code[i].Calls(start)).ToArray();
                var arguments = Enumerable.Range(2, code.Count - 3).Where(i => code[i + 1].Calls(set)
                    && code[i - 2].LoadsConstant("gas") && code[i - 1].IsLdloc() && code[i].opcode == OpCodes.Ldc_I4_0).ToArray();
                if (records.Length != 1 || begins.Length != 1 || arguments.Length != 1
                    || !(records[0] < begins[0] && begins[0] < arguments[0])
                    || !new[] { records[0], begins[0], arguments[0] }.All(i => PlaceNameGenerationPatch.Unlabelled(code[i])))
                    return code;
                var objects = generator.DeclareLocal(typeof(Dictionary<string, GameObject>));
                var translated = generator.DeclareLocal(typeof(bool));
                code.InsertRange(arguments[0], new[] { new CodeInstruction(OpCodes.Ldloc, objects),
                    new CodeInstruction(OpCodes.Ldloc, translated), CodeInstruction.Call(typeof(GasDisplay), nameof(Name)) });
                code[begins[0]].operand = AccessTools.DeclaredMethod(typeof(GasDisplay), nameof(Begin));
                code.Insert(begins[0], new CodeInstruction(OpCodes.Ldloca, translated));
                code[records[0]].opcode = OpCodes.Call;
                code[records[0]].operand = AccessTools.DeclaredMethod(typeof(GasDisplay), nameof(Record));
                code.InsertRange(records[0], new[] { new CodeInstruction(code[records[0] - 3].opcode, code[records[0] - 3].operand),
                    new CodeInstruction(OpCodes.Ldloca, objects) });
                return code;
            }
        }
    }

    [HarmonyPatch(typeof(Cudgel_Slam), nameof(Cudgel_Slam.Cast))]
    internal static class SlamImpactNoticePatch
    {
        private const string Scope = "QudL10n.RightPanelLog.SlamImpact";
        private sealed class Impact
        {
            internal GameObject Target;
            internal GameObject Attacker;
            internal GameObject Weapon;
            internal int Walls;
            internal string Reason;
        }
        private static readonly ConditionalWeakTable<string, Impact> Sources = new();

        internal static string Bind(string message, GameObject target, GameObject attacker, GameObject weapon, int walls, string reason)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(message))
                return message;
            string source = new string(message.ToCharArray());
            Sources.Add(source, new Impact { Target = target, Attacker = attacker, Weapon = weapon, Walls = walls, Reason = reason });
            return source;
        }

        internal static string DamageCause(GameObject target, string raw)
        {
            if (raw == null || !Sources.TryGetValue(raw, out var impact) || impact.Target != target)
                return null;
            string owner = impact.Attacker == target ? "自己的" : CombatNoticeText.Actor(impact.Attacker) + "的";
            string walls = impact.Walls.ToString(CultureInfo.InvariantCulture);
            return impact.Walls == 0 ? CharacterSheetText.Frame(Scope, "Direct", ("owner", owner))
                : CharacterSheetText.Frame(Scope, "Wall", ("walls", impact.Walls == 1 ? "一"
                    : impact.Walls == 2 ? "{{W|2}}" : "{{r|" + walls + "}}"));
        }

        internal static string Death(GameObject target, string raw, string reason)
        {
            if (raw == null || reason == null || !Sources.TryGetValue(raw, out var impact)
                || impact.Target != target || !ReferenceEquals(impact.Reason, reason))
                return null;
            string attacker = impact.Attacker == target ? "自己" : CombatNoticeText.Actor(impact.Attacker);
            string instrument = impact.Weapon == null ? "" : CharacterSheetText.Frame(Scope, "Weapon",
                ("weapon", CombatNoticeText.Name(impact.Weapon)));
            return CharacterSheetText.Frame(Scope, impact.Walls == 0 ? "Death" : "Death.Wall",
                ("victim", CombatNoticeText.Actor(target)), ("attacker", attacker), ("weapon", instrument),
                ("walls", impact.Walls.ToString(CultureInfo.InvariantCulture)));
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var sites = Enumerable.Range(23, code.Count - 23)
                .Where(i => code[i].operand is MethodInfo call && call.DeclaringType == typeof(GameObject)
                    && call.Name == nameof(GameObject.TakeDamage) && call.GetParameters()[0].ParameterType == typeof(int)
                    && code[i - 22].IsLdloc() && code[i - 22].LocalIndex() == 36
                    && code[i - 21].LoadsConstant("Crushing") && code[i - 20].IsLdloc() && code[i - 20].LocalIndex() == 37
                    && code[i - 17].IsLdloc() && code[i - 17].LocalIndex() == 14).ToArray();
            if (sites.Length == 1 && PlaceNameGenerationPatch.Unlabelled(code[sites[0] - 21]))
                code.InsertRange(sites[0] - 21, new[] { CodeInstruction.LoadLocal(28), CodeInstruction.LoadLocal(14),
                    CodeInstruction.LoadLocal(4), CodeInstruction.LoadLocal(30), CodeInstruction.LoadLocal(37),
                    CodeInstruction.Call(typeof(SlamImpactNoticePatch), nameof(Bind)) });
            return code;
        }
    }

    [HarmonyPatch(typeof(FabricateFromSelf), "Activate")]
    internal static class FabricationNoticePatch
    {
        private const string Scope = "QudL10n.RightPanelLog.FabricationAction";
        private static readonly ConditionalWeakTable<string, string> Causes = new();

        private static string Material(FabricateFromSelf part, string original)
            => ClassicInterfaceText.Find(Scope, part.FabricateAlternateSource) ?? CombatNoticeText.Reference(original);

        internal static string Present(string original, FabricateFromSelf part, GameObject created, GameObject sample, int amount, string material)
        {
            if (!QuestText.IsChinese)
                return original;
            string action = part.FabricateVerb switch
            {
                "excavate" or "挖掘" => "Excavated",
                "fabricate" or "制造" => "Fabricated",
                _ => null,
            };
            if (action == null || (amount == 1 ? created : sample) is not GameObject product)
                return original;
            bool alternate = !string.IsNullOrEmpty(part.FabricateAlternateSource);
            return CharacterSheetText.Frame(Scope, alternate ? action + ".Material" : action,
                ("actor", CombatNoticeText.Actor(part.ParentObject)), ("item", product.GetDisplayName(Single: true, Short: true, Reference: true)),
                ("amount", amount.ToString(CultureInfo.InvariantCulture)), ("source", alternate ? Material(part, material) : null)) ?? original;
        }

        internal static string BindDamage(string original, FabricateFromSelf part, string material)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(original))
                return original;
            string name = string.IsNullOrEmpty(part.FabricateAlternateSource) ? "自身" : Material(part, material);
            string cause = CharacterSheetText.Frame(Scope, "Damage", ("source", name));
            if (cause == null)
                return original;
            string raw = new string(original.ToCharArray());
            Causes.Add(raw, cause);
            return raw;
        }

        internal static string DamageCause(string original)
            => original != null && Causes.TryGetValue(original, out string cause) ? cause : null;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            var assertion = AccessTools.DeclaredMethod(typeof(Strings), nameof(Strings.AssertLocalizationMatch),
                new[] { typeof(string), typeof(string), typeof(string), typeof(bool) });
            var log = AccessTools.DeclaredMethod(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.AddPlayerMessage),
                new[] { typeof(string), typeof(string), typeof(bool) });
            int logCall = code.FindIndex(op => op.Calls(log));
            int damage = code.FindIndex(op => op.LoadsConstant("Fabrication"));
            int sample = logCall > 0 ? code.FindLastIndex(logCall - 1, op => IsGetter(op, "get_Sample")) : -1;
            int longSource = code.FindIndex(op => IsGetter(op, "get_UseFabricateSource"));
            int shortSource = code.FindIndex(op => IsGetter(op, "get_UseFabricateSourceShort"));
            if (logCall < 3 || logCall >= shortSource || damage <= shortSource || sample < 0 || longSource < sample || longSource >= logCall
                || !code[logCall - 3].Calls(assertion) || !code[damage - 1].Calls(assertion)
                || new[] { logCall - 2, damage, sample + 1, longSource + 1, shortSource + 1 }.Any(i => !PlaceNameGenerationPatch.Unlabelled(code[i])))
                return code;
            var product = generator.DeclareLocal(typeof(GameObject));
            var material = generator.DeclareLocal(typeof(string));
            code.InsertRange(damage, new[] { CodeInstruction.LoadArgument(0), new CodeInstruction(OpCodes.Ldloc, material),
                CodeInstruction.Call(typeof(FabricationNoticePatch), nameof(BindDamage)) });
            Capture(shortSource, material);
            code.InsertRange(logCall - 2, new[] { CodeInstruction.LoadArgument(0), CodeInstruction.LoadLocal(1),
                new CodeInstruction(OpCodes.Ldloc, product), CodeInstruction.LoadLocal(0), new CodeInstruction(OpCodes.Ldloc, material),
                CodeInstruction.Call(typeof(FabricationNoticePatch), nameof(Present)) });
            Capture(longSource, material);
            Capture(sample, product);
            return code;

            static bool IsGetter(CodeInstruction op, string name) => op.operand is MethodInfo method
                && method.DeclaringType == typeof(FabricateFromSelf) && method.Name == name;
            void Capture(int index, LocalBuilder local)
                => code.InsertRange(index + 1, new[] { new CodeInstruction(OpCodes.Dup), new CodeInstruction(OpCodes.Stloc, local) });
        }
    }

    [HarmonyPatch(typeof(Luminous), nameof(Luminous.Remove))]
    internal static class LuminousExitPatch
    {
        private static string Extinguished(string original, GameObject subject)
        {
            string template = ClassicInterfaceText.Find("QudL10n.RightPanelLog.LOC-002157", "GlowEnded");
            return template == null ? original : template.StartReplace()
                .SetArgument("actor", NativeParameterReplacers.StripRoundMarks(CombatNoticeText.Actor(subject)), Silent: true).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            int[] joins = Enumerable.Range(1, code.Count - 2).Where(i => code[i].Calls(concat) && code[i - 1].LoadsConstant(" dims until it's extinguished.")
                && PlaceNameGenerationPatch.Unlabelled(code[i + 1]) && code.Skip(i + 1).Take(10).Any(op => op.operand is MethodInfo method
                    && method.DeclaringType == typeof(IComponent<GameObject>) && method.Name == nameof(IComponent<GameObject>.EmitMessage))).ToArray();
            if (joins.Length == 1)
                code.InsertRange(joins[0] + 1, new[] { CodeInstruction.LoadArgument(1), CodeInstruction.Call(typeof(LuminousExitPatch), nameof(Extinguished)) });
            return code;
        }
    }

    [HarmonyPatch]
    internal static class LightManipulationNoticePatch
    {
        private const string Scope = "QudL10n.RightPanelLog.LightManipulation";

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(LightManipulation), nameof(LightManipulation.HandleEvent), new[] { typeof(CommandEvent) }),
            AccessTools.DeclaredMethod(typeof(LightManipulation), nameof(LightManipulation.Lase)),
        };

        private static string Waiting(string original, LightManipulation mutation)
        {
            string template = ClassicInterfaceText.Find(Scope, "Waiting");
            return template == null ? original : template.StartReplace()
                .SetArgument("rounds", mutation.ParentObject.GetActivatedAbilityCooldownRounds(mutation.LaseActivatedAbilityID), Silent: true).ToString();
        }

        private static string Miss(string original, GameObject target, string key)
        {
            string template = ClassicInterfaceText.Find(Scope, key);
            return template == null ? original : template.StartReplace()
                .SetArgument("target", NativeParameterReplacers.StripRoundMarks(CombatNoticeText.Actor(target)), Silent: true).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var host = typeof(LightManipulationNoticePatch);
            var concat3 = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), Enumerable.Repeat(typeof(string), 3).ToArray());
            if (original.Name == nameof(LightManipulation.HandleEvent))
            {
                int[] joins = Enumerable.Range(1, code.Count - 2).Where(i => code[i].Calls(concat3)
                    && code[i - 1].LoadsConstant("}} before you can enable ambient light.") && PlaceNameGenerationPatch.Unlabelled(code[i + 1])).ToArray();
                if (joins.Length == 2)
                    foreach (int i in joins.Reverse())
                        code.InsertRange(i + 1, new[] { CodeInstruction.LoadArgument(0), CodeInstruction.Call(host, nameof(Waiting)) });
                return code;
            }

            var concat2 = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var log = AccessTools.DeclaredMethod(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.AddPlayerMessage),
                new[] { typeof(string), typeof(char), typeof(bool) });
            var parent = AccessTools.PropertyGetter(typeof(IPart), nameof(IPart.ParentObject));
            for (int i = code.Count - 4; i >= 6; i--)
            {
                if (!code[i + 3].Calls(log) || !PlaceNameGenerationPatch.Unlabelled(code[i + 1]))
                    continue;
                if (code[i].Calls(concat3) && code[i - 6].LoadsConstant("Your laser beam doesn't penetrate ")
                    && code[i - 4].LoadsConstant("armor") && code[i - 5].IsLdloc())
                    code.InsertRange(i + 1, new[] { new CodeInstruction(code[i - 5].opcode, code[i - 5].operand),
                        new CodeInstruction(OpCodes.Ldstr, "PlayerBeam"), CodeInstruction.Call(host, nameof(Miss)) });
                else if (code[i].Calls(concat2) && code[i - 1].LoadsConstant(" doesn't penetrate your armor."))
                    code.InsertRange(i + 1, new[] { CodeInstruction.LoadArgument(0), new CodeInstruction(OpCodes.Callvirt, parent),
                        new CodeInstruction(OpCodes.Ldstr, "HostileBeam"), CodeInstruction.Call(host, nameof(Miss)) });
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(SingleWeaponFighting_OpportuneAttacks), nameof(SingleWeaponFighting_OpportuneAttacks.Refresh))]
    internal static class OpportunisticRefreshNoticePatch
    {
        private const string Scope = "QudL10n.Character.OpportuneAttacks";
        private const string Source = "=subject.Does:take= advantage of =subject.their= opponent's reaction to =subject.their= attack! =skills.andList|capitalize= =skills.pluralize:is:are= refreshed.";

        private static void Record(ref List<string> display, ActivatedAbilityEntry ability)
        {
            if (ClassicInterfaceText.Find(Scope, Source) != null)
                (display ??= new List<string>(2)).Add("{{W|" + NativeParameterReplacers.StripRoundMarks(AbilityStatusText.AbilityName(ability)) + "}}");
        }

        private static ReplaceBuilder Frame(string source) => ClassicInterfaceText.Find(Scope, source) is string text
            ? text.StartReplace() : IComponent<GameObject>._T(source);

        private static List<string> Names(List<string> original, List<string> display) => display ?? original;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            var skills = AccessTools.DeclaredField(typeof(SingleWeaponFighting_OpportuneAttacks), "Skills");
            var displayName = AccessTools.DeclaredField(typeof(ActivatedAbilityEntry), nameof(ActivatedAbilityEntry.DisplayName));
            var add = AccessTools.DeclaredMethod(typeof(List<string>), nameof(List<string>.Add));
            var translate = AccessTools.Method(typeof(IComponent<GameObject>), "_T", new[] { typeof(string) });
            var set = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument), new[] { typeof(string), typeof(object), typeof(bool) });
            int record = code.FindIndex(op => op.Calls(add));
            int frame = code.FindIndex(op => op.LoadsConstant(Source));
            int argument = code.FindIndex(op => op.LoadsConstant("skills"));
            if (record < 3 || frame <= record || argument <= frame || argument + 4 >= code.Count
                || !code[record - 3].LoadsField(skills) || !code[record - 2].IsLdloc() || !code[record - 1].LoadsField(displayName)
                || !code[frame + 1].Calls(translate) || !code[argument + 2].LoadsField(skills) || !code[argument + 4].Calls(set))
                return code;
            var local = generator.DeclareLocal(typeof(List<string>));
            var host = typeof(OpportunisticRefreshNoticePatch);
            code.InsertRange(argument + 3, new[] { new CodeInstruction(OpCodes.Ldloc, local), CodeInstruction.Call(host, nameof(Names)) });
            code[frame + 1].operand = AccessTools.DeclaredMethod(host, nameof(Frame));
            code.InsertRange(record + 1, new[] { new CodeInstruction(OpCodes.Ldloca, local),
                CodeInstruction.LoadLocal(code[record - 2].LocalIndex()), CodeInstruction.Call(host, nameof(Record)) });
            return code;
        }
    }

    [HarmonyPatch(typeof(Persuasion_Berate), nameof(Persuasion_Berate.ApplyBerate))]
    internal static class BerateFailureNoticePatch
    {
        private const string Scope = "QudL10n.Character.Berate";

        private static string Format(string original, GameObject target, string key)
            => ClassicInterfaceText.Find(Scope, key) is string text
                ? text.StartReplace().SetArgument("target", NativeParameterReplacers.StripRoundMarks(CombatNoticeText.Name(target)), Silent: true).ToString() : original;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var fail = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Fail), new[] { typeof(string) });
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var sites = new List<(int Index, int Target, string Key)>();
            for (int i = 26; i < code.Count; i++)
            {
                if (!code[i].Calls(fail) || !code[i - 1].Calls(concat) || !PlaceNameGenerationPatch.Unlabelled(code[i])
                    || code[i - 3].operand is not MethodInfo { Name: "t", DeclaringType: var owner } || owner != typeof(GameObject)
                    || !code[i - 25].IsLdloc())
                    continue;
                string key = (code[i - 26].operand, code[i - 2].operand) switch
                {
                    ("{{r|You cannot berate ", " without a tongue.}}") => "Tongue",
                    ("{{r|You cannot berate ", " while frozen.}}") => "Frozen",
                    ("{{r|You cannot make telepathic contact with ", ".}}") => "Telepathy",
                    _ => null,
                };
                if (key != null)
                    sites.Add((i, code[i - 25].LocalIndex(), key));
            }
            if (sites.Select(site => site.Key).Distinct().Count() != 3 || sites.Count != 3)
                return code;
            foreach (var (index, target, key) in sites.AsEnumerable().Reverse())
                code.InsertRange(index, new[] { CodeInstruction.LoadLocal(target), new CodeInstruction(OpCodes.Ldstr, key),
                    CodeInstruction.Call(typeof(BerateFailureNoticePatch), nameof(Format)) });
            return code;
        }
    }

    [HarmonyPatch]
    internal static class TacticsFailureDisplayPatch
    {
        private const string Charge = "QudL10n.RightPanelLog.ChargeActions";
        private const string Juke = "QudL10n.CombatDamage.Feedback";
        private static readonly string[] ChargeFailures = {
            "You cannot charge while flying.", "You cannot charge while overburdened.",
            "You cannot charge while in melee combat.", "You cannot charge a flying target.", "You must charge at a target!",
        };

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(Tactics_Charge), nameof(Tactics_Charge.PerformCharge)),
            AccessTools.DeclaredMethod(typeof(Tactics_Juke), nameof(Tactics_Juke.HandleEvent), new[] { typeof(CommandEvent) }),
        };

        private static string ChargeFailure(string original) => ClassicInterfaceText.Find(Charge, original) ?? original;

        private static string JukePicker(string original) => ClassicInterfaceText.Find(Juke, original) ?? original;

        private static string ChargeRange(string original, int count, bool maximum)
            => CharacterSheetText.Frame(Charge, maximum ? "MaximumRange" : "MinimumRange",
                ("count", count.ToString(System.Globalization.CultureInfo.InvariantCulture))) ?? original;

        private static string JukeOne(string prefix, string target, string suffix)
            => CharacterSheetText.Frame(Juke, prefix == "You cannot juke into " ? "JukeSolid" : "JukeRooted",
                ("target", CombatNoticeText.Reference(target))) ?? string.Concat(prefix, target, suffix);

        private static string JukeBoth(string[] parts)
            => CharacterSheetText.Frame(Juke, "JukeOccupied",
                ("first", CombatNoticeText.Reference(parts[1])), ("second", CombatNoticeText.Reference(parts[3]))) ?? string.Concat(parts);

        [HarmonyPriority(Priority.First)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var host = typeof(TacticsFailureDisplayPatch);
            var fail = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Fail), new[] { typeof(string) });
            var pack = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var three = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat),
                new[] { typeof(string), typeof(string), typeof(string) });
            var offsets = FixedNoticePatch.StockOffsets(code);
            if (original.DeclaringType == typeof(Tactics_Juke))
            {
                foreach (var (offset, concat, hook) in new[] {
                    (0x010B, three, nameof(JukeOne)), (0x01E6, three, nameof(JukeOne)), (0x026E, pack, nameof(JukeBoth)),
                })
                {
                    int at = Array.IndexOf(offsets, offset);
                    if (at >= 0 && code[at].Calls(concat) && code[at + 1].Calls(fail))
                        code[at].operand = AccessTools.DeclaredMethod(host, hook);
                }
                int title = Array.IndexOf(offsets, 0x0064);
                if (title >= 0 && code[title].LoadsConstant("Juke where?")
                    && code[title + 2].Calls(AccessTools.DeclaredMethod(typeof(IComponent<GameObject>),
                        nameof(IComponent<GameObject>.PickDirectionS), new[] { typeof(string), typeof(GameObject) })))
                    code.Insert(title + 1, CodeInstruction.Call(host, nameof(JukePicker)));
                return code;
            }
            var edits = new Dictionary<int, CodeInstruction[]>();
            int label = Array.IndexOf(offsets, 0x00A4);
            if (label >= 0 && code[label].LoadsConstant("Charge")
                && code[label + 3].Calls(AccessTools.DeclaredMethod(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.PickLine))))
                edits.Add(label + 1, new[] { CodeInstruction.Call(host, nameof(ChargeFailure)) });
            for (int at = 1; at < code.Count; at++)
            {
                if (!code[at].Calls(fail) || !PlaceNameGenerationPatch.Unlabelled(code[at]))
                    continue;
                if (code[at - 1].opcode == OpCodes.Ldstr && code[at - 1].operand is string raw && ChargeFailures.Contains(raw))
                    edits.Add(at, new[] { CodeInstruction.Call(host, nameof(ChargeFailure)) });
                if (!code[at - 1].Calls(pack) || offsets[at - 1] is not (0x0120 or 0x0171))
                    continue;
                bool maximum = offsets[at - 1] == 0x0171;
                edits.Add(at, new[] { CodeInstruction.LoadLocal(maximum ? 1 : 0),
                    new CodeInstruction(maximum ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0), CodeInstruction.Call(host, nameof(ChargeRange)) });
            }
            foreach (var edit in edits.OrderByDescending(edit => edit.Key))
                code.InsertRange(edit.Key, edit.Value);
            return code;
        }
    }

    [HarmonyPatch]
    internal static class MeleeAbilityNoticePatch
    {
        private const string Scope = "QudL10n.RightPanelLog.MeleeAbility";
        private const int ShieldSlam = 0x0600C5A0;
        private const int ShieldTarget = 0x0600C5A1;
        private const int CudgelSlam = 0x0600C3F2;
        private static readonly (int Method, int Offset, int Arity, string Anchor, string Key)[] Sites = {
            (ShieldSlam, 0x01AC, 0, "*resisted*", "Resisted"),
            (ShieldSlam, 0x0206, 2, " your shield slam.", "ResistTarget"),
            (ShieldSlam, 0x023E, 3, "You resist ", "ResistPlayer"),
            (ShieldTarget, 0x0017, 0, "You must have a shield equipped to perform a shield slam.", "NeedsShield"),
            (ShieldTarget, 0x003A, 0, "Shield Slam", "ShieldTitle"),
            (ShieldTarget, 0x00FD, -1, " to shield slam ", "ShieldReach"),
            (ShieldTarget, 0x010E, 0, "There's nothing there you can shield slam.", "NoShieldTarget"),
            (ShieldTarget, 0x013D, 3, "You cannot shield slam ", "ShieldSelf"),
            (CudgelSlam, 0x005C, 0, "Slam what?", "SlamTitle"),
            (CudgelSlam, 0x0147, 3, "You cannot slam ", "CannotSlam"),
            (CudgelSlam, 0x01D5, -1, " to slam ", "SlamReach"),
            (CudgelSlam, 0x01E8, 0, "There's nothing there to slam.", "NoSlamTarget"),
            (CudgelSlam, 0x0234, 0, "You have no weapon!", "NoWeapon"),
            (CudgelSlam, 0x038B, 3, "Are you sure you want to slam ", "SlamSelf"),
            (CudgelSlam, 0x0452, 3, "You aren't strong enough to slam through ", "NotStrongEnough"),
            (CudgelSlam, 0x05EA, 2, " open.", "DoorOpen"),
            (CudgelSlam, 0x0637, 3, "You aren't strong enough to slam through ", "NotStrongEnough"),
        };

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(Shield_Slam), nameof(Shield_Slam.Slam));
            yield return AccessTools.DeclaredMethod(typeof(Shield_Slam), nameof(Shield_Slam.PerformShieldSlam));
            yield return AccessTools.DeclaredMethod(typeof(Cudgel_Slam), nameof(Cudgel_Slam.Cast));
        }

        private static string Render(string original, string key, string name = "")
            => QuestText.IsChinese && name != null && Strings.TryGetString(Scope, key, out string frame) && !string.IsNullOrEmpty(frame)
                ? frame.StartReplace().SetArgument("target", CombatNoticeText.Reference(name), Silent: true).ToString() : original;

        private static string Literal(string original, string key) => Render(original, key);

        private static string Pair(string subject, string suffix, string key, GameObject target)
        {
            if (!QuestText.IsChinese)
                return string.Concat(subject, suffix);
            if (target != null)
                return Render(string.Concat(subject, suffix), key, CreatureNoticeText.VisibleActor(target));
            if (string.IsNullOrEmpty(subject))
                return string.Concat(subject, suffix);
            int last = subject.LastIndexOf(' ');
            string name = last > 0 && subject[(last + 1)..] is "is" or "are" or "resist" or "resists" ? subject[..last] : null;
            return Render(string.Concat(subject, suffix), key, name);
        }

        private static string Triple(string prefix, string name, string suffix, string key, GameObject target)
        {
            const string slam = " shield slam";
            string original = string.Concat(prefix, name, suffix);
            if (QuestText.IsChinese && key == "ResistPlayer")
            {
                if (target != null)
                    return Render(original, key, NarrativeDisplayPatch.ArchiveActionActor(target));
                if (name == null || !name.EndsWith(slam, StringComparison.Ordinal))
                    return original;
                name = name[..^slam.Length];
            }
            return Render(original, key, QuestText.IsChinese && target != null ? CreatureNoticeText.VisibleActor(target) : name);
        }

        private static string Several(string[] parts, string key, GameObject target) => Render(string.Concat(parts), key,
            QuestText.IsChinese && target != null ? CreatureNoticeText.VisibleActor(target) : parts[1]);

        [HarmonyPriority(Priority.First)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            int[] offsets = FixedNoticePatch.StockOffsets(code);
            var edits = new List<(int Index, int Arity, string Key)>();
            foreach (var site in Sites.Where(site => site.Method == original.MetadataToken))
            {
                int index = Array.IndexOf(offsets, site.Offset);
                if (index < 0)
                    return code;
                var concat = site.Arity == 0 ? null : AccessTools.Method(typeof(string), nameof(string.Concat), site.Arity < 0
                    ? new[] { typeof(string[]) } : Enumerable.Repeat(typeof(string), site.Arity).ToArray());
                if (site.Arity == 0 ? !code[index].LoadsConstant(site.Anchor)
                    : !code[index].Calls(concat) || !code.Take(index).Any(op => op.LoadsConstant(site.Anchor)))
                    return code;
                int insertion = site.Arity == 0 ? index + 1 : index;
                if (!PlaceNameGenerationPatch.Unlabelled(code[insertion]))
                    return code;
                edits.Add((insertion, site.Arity, site.Key));
            }

            foreach (var edit in edits.OrderByDescending(row => row.Index))
            {
                string adapter = edit.Arity switch { -1 => nameof(Several), 0 => nameof(Literal), 2 => nameof(Pair), _ => nameof(Triple) };
                var method = AccessTools.Method(typeof(MeleeAbilityNoticePatch), adapter);
                if (edit.Arity == 0)
                    code.Insert(edit.Index, new CodeInstruction(OpCodes.Call, method));
                else
                {
                    code[edit.Index].operand = method;
                    bool cudgelTarget = original.MetadataToken == CudgelSlam
                        && edit.Key is "CannotSlam" or "SlamReach" or "NotStrongEnough" or "DoorOpen";
                    if (edit.Key == "ResistPlayer")
                        code.InsertRange(edit.Index, new[] {
                            CodeInstruction.LoadArgument(0),
                            new CodeInstruction(OpCodes.Callvirt, AccessTools.PropertyGetter(typeof(IPart), nameof(IPart.ParentObject))),
                        });
                    else
                        code.Insert(edit.Index, new CodeInstruction(cudgelTarget ? OpCodes.Ldarg_3
                            : edit.Key == "ResistTarget" ? OpCodes.Ldarg_1 : OpCodes.Ldnull));
                }
                code.Insert(edit.Index, new CodeInstruction(OpCodes.Ldstr, edit.Key));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(Combat), nameof(Combat.ThrowWeapon))]
    internal static class ThrowWeaponFailurePatch
    {
        private const string MissingWeapon = "You do not have a thrown weapon equipped.";

        private static string Translate(string original)
            => ClassicInterfaceText.Find("QudL10n.CombatDamage.Feedback", original) ?? original;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var fail = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Fail), new[] { typeof(string) });
            int[] sites = Enumerable.Range(0, code.Count - 1).Where(i => code[i].LoadsConstant(MissingWeapon)
                && code[i + 1].Calls(fail) && PlaceNameGenerationPatch.Unlabelled(code[i + 1])).ToArray();
            if (sites.Length == 1)
                code.Insert(sites[0] + 1, CodeInstruction.Call(typeof(ThrowWeaponFailurePatch), nameof(Translate)));
            return code;
        }
    }

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.PerformThrow))]
    internal static class ThrowNoticePatch
    {
        private const string Scope = "QudL10n.RightPanelLog.ThrownImpact";

        private static string ConfirmSelf(string text)
            => QuestText.IsChinese && Strings.TryGetString(Scope, "ConfirmSelf", out string frame) ? frame : text;

        private static string Hit(string[] parts)
        {
            if (!QuestText.IsChinese || parts.Length is not (8 or 9 or 10))
                return string.Concat(parts);
            int end = parts.Length;
            if (parts[end - 7] != " with " || parts[end - 5] != " (x" || parts[end - 3] != ") for " || parts[end - 1] != " damage!")
                return string.Concat(parts);
            bool player = end == 9;
            bool hitPlayer = end == 8;
            string actor = "你";
            if (!player)
            {
                int word = parts[0].LastIndexOf(' ');
                if (word <= 0 || parts[0][(word + 1)..] is not ("hit" or "hits"))
                    return string.Concat(parts);
                actor = CombatNoticeText.Reference(parts[0][..word].TrimEnd(','));
            }
            else if (parts[0] != "You hit ")
                return string.Concat(parts);
            string key = player ? "Player" : hitPlayer ? "AgainstPlayer" : "Observed";
            if (!Strings.TryGetString(Scope, key, out string frame))
                return string.Concat(parts);
            string target = hitPlayer ? "你" : CombatNoticeText.Reference(parts[end - 8]);
            if (target is "yourself" or "itself" or "himself" or "herself" or "themselves" or "themself" or "yourselves")
                target = "自己";
            return frame.StartReplace().SetArgument("actor", actor, Silent: true).SetArgument("targetName", target, Silent: true)
                .SetArgument("weaponName", CombatNoticeText.Reference(parts[end - 6]), Silent: true)
                .SetArgument("penetrations", parts[end - 4], Silent: true).SetArgument("amount", parts[end - 2], Silent: true).ToString();
        }

        [HarmonyPriority(Priority.Last)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var host = typeof(ThrowNoticePatch);
            var array = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var log = AccessTools.DeclaredMethod(typeof(MessageQueue), nameof(MessageQueue.AddPlayerMessage),
                new[] { typeof(string), typeof(string), typeof(bool) });
            int[] tails = Enumerable.Range(0, code.Count - 2).Where(i => code[i].LoadsConstant(" damage!") && code[i + 2].Calls(array)
                && code.Skip(i + 3).Take(9).Any(op => op.Calls(log))).ToArray();
            if (tails.Length == 3)
                foreach (int tail in tails)
                    code[tail + 2].operand = AccessTools.DeclaredMethod(host, nameof(Hit));

            var edits = new List<(int Index, CodeInstruction[] Insert)>();
            var confirm = AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowYesNoCancel));
            var triple = AccessTools.Method(typeof(string), nameof(string.Concat), Enumerable.Repeat(typeof(string), 3).ToArray());
            int start = code.FindIndex(op => op.LoadsConstant("Are you sure you want to target "));
            int join = start < 0 ? -1 : code.FindIndex(start + 1, op => op.Calls(triple));
            if (join > start && join - start <= 7 && code[join - 1].LoadsConstant("?")
                && code.Skip(join + 1).Take(10).Any(op => op.Calls(confirm)) && PlaceNameGenerationPatch.Unlabelled(code[join + 1]))
                edits.Add((join + 1, new[] { CodeInstruction.Call(host, nameof(ConfirmSelf)) }));

            int[] impacts = Enumerable.Range(1, code.Count - 1).Where(i => code[i].operand is MethodInfo call
                && call.DeclaringType == typeof(IComponent<GameObject>) && call.Name == "DidXToY"
                && call.GetParameters()[^1].Name == "ExpectMessage" && code[i - 1].opcode == OpCodes.Ldnull).ToArray();
            if (impacts.Length == 1 && PlaceNameGenerationPatch.Unlabelled(code[impacts[0]]))
            {
                int impact = impacts[0];
                code[impact - 1].opcode = OpCodes.Ldstr;
                code[impact - 1].operand = "LOC-000937";
                edits.Add((impact, new[] { CodeInstruction.Call(typeof(NarrativeRoutePatch), nameof(NarrativeRoutePatch.Encode)) }));
            }
            foreach (var edit in edits.OrderByDescending(edit => edit.Index))
                code.InsertRange(edit.Index, edit.Insert);
            return code;
        }
    }

    [HarmonyPatch]
    internal static class TonicUseNoticePatch
    {
        private const string Scope = "QudL10n.RightPanelLog.TonicUse";
        private const string Interaction = "QudL10n.ItemEquipment.Interaction.Tonic";

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(Tonic), nameof(Tonic.HandleEvent), new[] { typeof(InventoryActionEvent) }),
            AccessTools.DeclaredMethod(typeof(Robot), nameof(Robot.FireEvent), new[] { typeof(Event) }),
            AccessTools.DeclaredMethod(typeof(SphynxSalt_Tonic_Applicator), nameof(SphynxSalt_Tonic_Applicator.FireEvent), new[] { typeof(Event) }),
        };

        private static string Describe(string original, string key, string tonic, string target = null)
        {
            if (key == null || !Strings.TryGetString(Interaction, key, out string frame))
                return original;
            return frame.StartReplace().SetArgument("tonic", CombatNoticeText.Reference(tonic), Silent: true)
                .SetArgument("target", CombatNoticeText.Reference(target), Silent: true).ToString();
        }

        private static string Subject(string predicate, string singular, string plural)
        {
            int word = predicate.LastIndexOf(' ');
            if (word < 1 || (predicate[(word + 1)..] != singular && predicate[(word + 1)..] != plural))
                return null;
            string name = predicate[..word].TrimEnd(',');
            return name is "You" or "you" ? "你" : name;
        }

        private static string Condition(string prefix, string suffix, InventoryActionEvent action)
        {
            string original = string.Concat(prefix, suffix);
            if (!QuestText.IsChinese)
                return original;
            if (prefix == "Apply ")
                return Describe(original, "PickTonicTarget", suffix);
            if (suffix == " unable to consume tonics.")
                return Subject(prefix, "is", "are") is string target ? Describe(original, "CannotConsume", null, target) : original;
            string key = suffix switch { " broken..." => "BrokenDose", " rusted..." => "RustedDose", _ => null };
            return key == null ? original : Describe(original, key, action.Item.GetDisplayName(Single: true, BaseOnly: true, Reference: true));
        }

        private static string Reach(string prefix, string target, string end)
        {
            string original = string.Concat(prefix, target, end);
            if (!QuestText.IsChinese || end != ".")
                return original;
            string key = prefix switch { "You are out of phase with " => "OutOfPhase", "You cannot reach " => "CannotReach", _ => null };
            return Describe(original, key, null, target);
        }

        private static string RefuseFood(string predicate, string clause, string tonic, string end)
        {
            string original = string.Concat(predicate, clause, tonic, end);
            return QuestText.IsChinese && clause == " not want to consume " && end == "." && Subject(predicate, "does", "do") is string target
                ? Describe(original, "RefuseFood", tonic, target) : original;
        }

        private static string Immune(string predicate, string clause, string tonic, string end)
        {
            string original = string.Concat(predicate, clause, tonic, end);
            return QuestText.IsChinese && clause == " robotic and cannot be affected by " && end == "."
                && Subject(predicate, "is", "are") is string target ? Describe(original, "RobotImmune", tonic, target) : original;
        }

        private static string Selection(string[] parts)
        {
            string original = string.Concat(parts);
            if (!QuestText.IsChinese)
                return original;
            if (parts.Length == 5)
            {
                if (parts[0] == "There is no one there you can " && parts[4] == " to.")
                    return Describe(original, parts[1] switch { "feed" => "NoOneToFeed", "apply" => "NoOneToApplyTo", _ => null }, parts[3]);
                if (parts[0] == "If you want to eat " && parts[4] == ", you can do so through the eat action.")
                    return Describe(original, "FeedSelf", parts[1]);
                if (parts[0] == "If you want to apply " && parts[4] == ", you can do so through the apply action.")
                    return Describe(original, "ApplySelf", parts[1]);
            }
            if (parts.Length == 10 && parts[1] == " not want " && parts[3] == " applied to " && Subject(parts[0], "does", "do") is string target)
                return Describe(original, "RefuseApplicator", parts[2], target);
            return original;
        }

        private static string Use(string predicate, string space, string tonic, string end)
        {
            if (!QuestText.IsChinese)
                return string.Concat(predicate, space, tonic, end);
            int word = predicate.LastIndexOf(' ');
            string key = word <= 0 ? null : predicate[(word + 1)..] switch
            {
                "apply" or "applies" => "Apply", "eat" or "eats" => "Eat", _ => null,
            };
            if (key == null || !Strings.TryGetString(Scope, key, out string frame))
                return string.Concat(predicate, space, tonic, end);
            return frame.StartReplace().SetArgument("actor", CombatNoticeText.Reference(predicate[..word].TrimEnd(',')), Silent: true)
                .SetArgument("item", CombatNoticeText.Reference(tonic), Silent: true).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var host = typeof(TonicUseNoticePatch);
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), Enumerable.Repeat(typeof(string), 4).ToArray());
            var fail = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Fail), new[] { typeof(string) });
            if (original.DeclaringType == typeof(Robot))
            {
                int[] immunity = Enumerable.Range(1, code.Count - 1).Where(i => code[i].Calls(fail) && code[i - 1].Calls(concat)).ToArray();
                if (immunity.Length == 1 && code.Take(immunity[0]).Any(op => op.LoadsConstant(" robotic and cannot be affected by ")))
                    code[immunity[0] - 1].operand = AccessTools.DeclaredMethod(host, nameof(Immune));
                return code;
            }
            var log = AccessTools.DeclaredMethod(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.AddPlayerMessage),
                new[] { typeof(string), typeof(string), typeof(bool) });
            int[] sites = Enumerable.Range(4, code.Count - 4).Where(i => code[i].Calls(log)
                && code[i - 3].Calls(concat) && code[i - 4].LoadsConstant(".")).ToArray();
            if (sites.Length == 1)
                code[sites[0] - 3].operand = AccessTools.DeclaredMethod(host, nameof(Use));

            if (original.DeclaringType == typeof(SphynxSalt_Tonic_Applicator))
                return code;

            var pair = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var triple = AccessTools.Method(typeof(string), nameof(string.Concat), Enumerable.Repeat(typeof(string), 3).ToArray());
            var array = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var picker = AccessTools.DeclaredMethod(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.PickDirection),
                new[] { typeof(bool), typeof(string), typeof(GameObject) });
            int[] failed = Enumerable.Range(1, code.Count - 1).Where(i => code[i].Calls(fail)).Select(i => i - 1).ToArray();
            int[] conditions = failed.Where(i => code[i].Calls(pair) && (code[i - 1].LoadsConstant(" unable to consume tonics.")
                || code[i - 1].LoadsConstant(" broken...") || code[i - 1].LoadsConstant(" rusted..."))).ToArray();
            int title = code.FindIndex(op => op.Calls(picker)) - 2;
            var conditionSites = new List<int>();
            if (conditions.Length == 5 && conditions.All(i => PlaceNameGenerationPatch.Unlabelled(code[i])))
                conditionSites.AddRange(conditions);
            if (title > 0 && code[title].Calls(pair) && PlaceNameGenerationPatch.Unlabelled(code[title])
                && code.Skip(Math.Max(0, title - 40)).Take(Math.Min(title, 40)).Any(op => op.LoadsConstant("Apply ")))
                conditionSites.Add(title);
            foreach (int site in conditionSites.OrderByDescending(i => i))
            {
                code[site].operand = AccessTools.DeclaredMethod(host, nameof(Condition));
                code.Insert(site, new CodeInstruction(OpCodes.Ldarg_1));
            }
            foreach (var (producer, adapter, count) in new[] { (triple, nameof(Reach), 2), (array, nameof(Selection), 4), (concat, nameof(RefuseFood), 1) })
            {
                int[] candidates = Enumerable.Range(1, code.Count - 1).Where(i => code[i].Calls(fail) && code[i - 1].Calls(producer)).ToArray();
                if (candidates.Length == count)
                    foreach (int site in candidates)
                        code[site - 1].operand = AccessTools.DeclaredMethod(host, adapter);
            }
            return code;
        }
    }

    [HasVariableReplacer(Lang = "zh")]
    public static class CombatNoticeReplacers
    {
        [VariablePostProcessor(new[] { "reviewZhDamageType" })]
        public static string DamageType(VariableContext context)
        {
            string raw = context.Value.ToString();
            string plain = ColorUtility.StripFormatting(raw);
            string localized = plain.ToLowerInvariant() switch
            {
                "damage" => "伤害",
                "heat damage" => "高温伤害",
                "cold damage" => "寒冷伤害",
                "crushing damage" => "碾压伤害",
                _ => null,
            };
            return localized == null ? raw : raw.Replace(plain, localized);
        }
    }

    [HarmonyPatch(typeof(Nectar_Tonic_Applicator), nameof(Nectar_Tonic_Applicator.FireEvent))]
    internal static class NectarNoticePatch
    {
        private const string Scope = "QudL10n.RightPanelLog.Nectar";
        private const string OriginalExperience = "You taste life as it was distilled by the Eaters, Qud's primordial masons.";

        private static string Gain(string original, int amount, string kind, string stat)
        {
            if (!QuestText.IsChinese || !Strings.TryGetString(Scope, kind, out string frame))
                return original;
            string attribute = stat == null ? null : CharacterSheetText.StatName(stat);
            if (stat != null && string.IsNullOrEmpty(attribute))
                return original;
            return NativeParameterReplacers.StripRoundMarks(frame).StartReplace().SetArgument("amount", amount, Silent: true)
                .SetArgument("attribute", attribute, Silent: true).ToString();
        }

        private static string PopupBody(string original, string result)
        {
            if (!QuestText.IsChinese || !Strings.TryGetString(Scope, "Experience", out string experience))
                return original;
            if (string.IsNullOrEmpty(result))
                return experience;
            return Strings.TryGetString(Scope, "WithResult", out string frame)
                ? frame.StartReplace()
                    .SetArgument("experience", NativeParameterReplacers.StripRoundMarks(experience), Silent: true)
                    .SetArgument("result", result, Silent: true).ToString()
                : original;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var code = instructions.ToList();
            var things = AccessTools.Method(typeof(XRL.Extensions), nameof(XRL.Extensions.Things),
                new[] { typeof(int), typeof(string), typeof(string) });
            var text = Enumerable.Range(2, code.Count - 2).Where(i => code[i].Calls(things)).ToArray();
            var story = code.FindIndex(i => i.LoadsConstant(OriginalExperience));
            var popups = code.Where(i => i.operand is MethodInfo method && method.DeclaringType == typeof(Popup)
                && method.Name == nameof(Popup.Show)).ToArray();
            if (text.Length != 3 || story < text[^1] + 2 || popups.Length != 1 || code.Count - story <= 11
                || !code[text[0] - 2].LoadsConstant("attribute point") || !code[text[1] - 2].LoadsConstant("point")
                || !code[text[2] - 2].LoadsConstant("mutation point") || !code[story + 10].IsLdloc()
                || !PlaceNameGenerationPatch.Unlabelled(code[story + 11]))
                return code;
            var concatenations = text.Select(index => code.FindIndex(index + 1, i => i.operand is MethodInfo method
                && method.DeclaringType == typeof(string) && method.Name == nameof(string.Concat))).ToArray();
            if (concatenations.Any(i => i < 0 || i >= story || !code[i + 1].IsStloc()
                || !PlaceNameGenerationPatch.Unlabelled(code[i + 1])))
                return code;
            var variables = __originalMethod.GetMethodBody().LocalVariables;
            if (variables.Count != 5 || variables[0].LocalType != typeof(int)
                || variables[2].LocalType != typeof(string) || variables[3].LocalType != typeof(string))
                return code;
            code.InsertRange(story + 11, new[] { new CodeInstruction(OpCodes.Ldloc_2), CodeInstruction.Call(typeof(NectarNoticePatch), nameof(PopupBody)) });
            string[] kinds = { "AttributePoints", "Stat", "MutationPoints" };
            for (int i = concatenations.Length - 1; i >= 0; i--)
            {
                code.InsertRange(concatenations[i] + 1, new[] { new CodeInstruction(OpCodes.Ldloc_0),
                    new CodeInstruction(OpCodes.Ldstr, kinds[i]), new CodeInstruction(i == 1 ? OpCodes.Ldloc_3 : OpCodes.Ldnull),
                    CodeInstruction.Call(typeof(NectarNoticePatch), nameof(Gain)) });
            }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class IdentificationPopupPatch
    {
        private const string DestroyedScope = "QudL10n.RightPanelLog.LOC-000820";

        private sealed class ItemNames
        {
            internal string Prior;
            internal string Known;
        }

        private static readonly ConditionalWeakTable<IExamineEvent, ItemNames> snapshots = new();

        [HarmonyPatch(typeof(IExamineEvent), nameof(IExamineEvent.Reset))]
        [HarmonyPostfix]
        private static void Forget(IExamineEvent __instance) => snapshots.Remove(__instance);

        [HarmonyPatch(typeof(IExamineEvent), "Setup")]
        [HarmonyPostfix]
        private static void Snapshot(IExamineEvent __instance)
        {
            snapshots.Remove(__instance);
            var item = __instance.Item;
            if (item != null && ClassicInterfaceText.Find(DestroyedScope, "Statement") != null)
                snapshots.Add(__instance, new ItemNames { Prior = item.DisplayNameSingle, Known = item.GetDisplayName(AsIfKnown: true, Single: true) });
        }

        private static string Present(string original, IExamineEvent examination, bool destroyed)
        {
            if (!QuestText.IsChinese)
                return original;
            string prior, known;
            if (destroyed)
            {
                snapshots.TryGetValue(examination, out var saved);
                prior = saved?.Prior ?? CombatNoticeText.Reference(examination.PriorDesc);
                known = saved?.Known ?? CombatNoticeText.Reference(examination.KnownDesc);
            }
            else
            {
                prior = examination.Item.DisplayNameSingle;
                known = examination.Item.GetDisplayName(AsIfKnown: true, Single: true);
            }
            return CharacterSheetText.Frame(destroyed ? DestroyedScope : "QudL10n.RightPanelLog.LOC-000819",
                "Statement", ("priorName", prior), ("knownName", known)) ?? original;
        }

        [HarmonyPatch(typeof(IExamineEvent), "ProcessIdentify")]
        [HarmonyTranspiler]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var popup = AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.Show));
            int[] messages = Enumerable.Range(8, code.Count - 8)
                .Where(i => code[i].Calls(popup) && code[i - 8].operand is MethodInfo join
                    && join.DeclaringType == typeof(string) && join.Name == nameof(string.Concat)
                    && PlaceNameGenerationPatch.Unlabelled(code[i - 7]))
                .Select(i => i - 7).ToArray();
            if (messages.Length != 2 || code.Count(op => op.LoadsConstant("You realize ")) != 2)
                return code;
            for (int i = 1; i >= 0; i--)
                code.InsertRange(messages[i], new[] { CodeInstruction.LoadArgument(0), new CodeInstruction(i == 0 ? OpCodes.Ldc_I4_0 : OpCodes.Ldc_I4_1),
                    CodeInstruction.Call(typeof(IdentificationPopupPatch), nameof(Present)) });
            return code;
        }
    }

    [HarmonyPatch]
    internal static class DamageExamineSourcePatch
    {
        // Associate the original message instance with its item while the damage event holds the message.
        private static readonly ConditionalWeakTable<string, GameObject> examinedItems = new();

        internal static GameObject Find(string raw)
            => raw != null && examinedItems.TryGetValue(raw, out var item) ? item : null;

        private static string Remember(string raw, IPart part)
        {
            if (QuestText.IsChinese && part.ParentObject != null)
                examinedItems.Add(raw, part.ParentObject);
            return raw;
        }

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(ModFreezing), "ExamineFailure");
            yield return AccessTools.DeclaredMethod(typeof(ModRelicFreezing), "ExamineFailure");
            yield return AccessTools.DeclaredMethod(typeof(ModFlaming), "ExamineFailure");
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var sites = Enumerable.Range(1, code.Count - 2).Where(i => code[i].Calls(concat) && code[i - 1].LoadsConstant("!")
                && Enumerable.Range(Math.Max(0, i - 32), Math.Min(i, 32)).Any(j => code[j].LoadsConstant("from "))).ToArray();
            if (sites.Length == 1 && PlaceNameGenerationPatch.Unlabelled(code[sites[0] + 1]))
                code.InsertRange(sites[0] + 1, new[] { new CodeInstruction(OpCodes.Ldarg_0),
                    CodeInstruction.Call(typeof(DamageExamineSourcePatch), nameof(Remember)) });
            return code;
        }
    }

    [HarmonyPatch]
    internal static class EquipmentExamineNoticePatch
    {
        private static readonly MethodInfo Boost = AccessTools.DeclaredMethod(typeof(EquipStatBoost), "ExamineFailure");
        private static readonly MethodInfo Hands = AccessTools.DeclaredMethod(typeof(HelpingHands), "ExamineFailure");
        private static IEnumerable<MethodBase> TargetMethods() => new[] { Boost, Hands };

        private static string Present(string original, IPart part, IExamineEvent examine)
        {
            if (!QuestText.IsChinese)
                return original;
            string target = CombatNoticeText.Actor(examine.Actor);
            if (part is EquipStatBoost)
                return CharacterSheetText.Frame("QudL10n.RightPanelLog.LOC-003750", "Malfunction",
                    ("item", CreatureNoticeText.VisibleName(part.ParentObject)), ("target", target)) ?? original;
            if (CharacterSheetText.Frame("QudL10n.RightPanelLog.LOC-003841", "Battered",
                ("device", CreatureNoticeText.VisibleName(part.ParentObject)),
                ("victim", NativeParameterReplacers.StripRoundMarks(target))) is string battered)
                return battered;
            string item = CombatNoticeText.Reference(CombatNoticeText.Name(part.ParentObject));
            return CharacterSheetText.Frame("QudL10n.LOC-003841",
                "Two tubular sections of =deviceName= flail around and batter =victimName=!", ("deviceName", item), ("victimName", target)) ?? original;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var code = instructions.ToList();
            string anchor = __originalMethod == Boost ? "Suddenly " : "Two tubular sections of ";
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            int start = code.FindIndex(op => op.LoadsConstant(anchor));
            int join = start < 0 ? -1 : code.FindIndex(start + 1, op => op.Calls(concat));
            if (join > start && code[join + 1].LoadsConstant(32L))
                code.InsertRange(join + 1, new[] {
                    CodeInstruction.LoadArgument(0), CodeInstruction.LoadArgument(1),
                    CodeInstruction.Call(typeof(EquipmentExamineNoticePatch), nameof(Present)),
                });
            return code;
        }
    }

    [HarmonyPatch(typeof(Physics), nameof(Physics.ProcessTakeDamage))]
    internal static class CommonDamageNoticePatch
    {
        private const string LegacyScope = "QudL10n.RightPanelLog.LegacyDamage";
        private const string ChargeScope = "QudL10n.RightPanelLog.ChargeDamage";
        private const string SourceScope = "QudL10n.RightPanelLog.DamageSources";
        private const string RunOverScope = "QudL10n.RightPanelLog.LOC-013313";
        private static readonly (string Anchor, int Before)[] DisplaySites = {
            ("Physics TakeDamage Message - Pre-Completed", 13),
            ("Physics TakeDamage Message - Player", 14),
            ("Physics TakeDamage Message - Combat/ShowForInanimate", 13),
        };

        private static string Present(string original, Physics physics, string raw, Damage damage,
            GameObject source, string damageType, bool fragment, bool asserted, Event request, string resolvedDetail)
        {
            if (!QuestText.IsChinese || asserted)
                return original;
            if (fragment && MeleeNoticeText.DisplayHit(raw, source, physics.ParentObject) is string hit)
                return hit;
            if (DamageSource(raw, physics.ParentObject, source, damage, damageType, fragment, request) is string detailed)
                return detailed;
            if (ChargeDamage(raw, physics.ParentObject, source, damage.Amount, damageType, fragment) is string charge)
                return charge;
            if (CirculatoryNoticeText.DamageKind(raw, damage) is string loss)
            {
                string lossShape = fragment ? "Fragment" : damage.Amount > 0 ? "Positive" : "Zero";
                if (Strings.TryGetString(CirculatoryNoticeText.DamageScope, loss + "." + lossShape, out string frame))
                {
                    var victim = physics.ParentObject;
                    string name = fragment ? "" : CombatNoticeText.Actor(victim);
                    if (!fragment && !victim.IsPlayer() && victim.Holder is GameObject owner)
                        name = CombatNoticeText.Actor(owner) + "的" + name;
                    return frame.StartReplace().SetArgument("target", NativeParameterReplacers.StripRoundMarks(name), Silent: true)
                        .SetArgument("amount", damage.Amount, Silent: true)
                        .SetArgument("damageType", damageType ?? "damage", Silent: true).ToString();
                }
            }
            bool enclosure = ReferenceEquals(raw, EnclosureDamageSourcePatch.Message);
            bool sitting = ReferenceEquals(raw, SittingDamageSourcePatch.WithSeat) || raw == SittingDamageSourcePatch.WithoutSeat;
            string gasDetail = GasDetail(raw, request);
            bool coldDamage = damage.IsColdDamage(), heatDamage = damage.IsHeatDamage();
            GameObject examinedItem = coldDamage || heatDamage ? DamageExamineSourcePatch.Find(raw) : null;
            string cold = !coldDamage ? null : raw switch
            {
                "from %t freezing weapon!" => "Weapon",
                "from %t freezing effect!" => "Effect",
                "from %t freeze!" => "Freeze",
                _ => examinedItem != null ? "Examine" : null,
            };
            string liquid = damageType == "damage" ? LiquidNoticeText.DamageSource(raw) : null;
            string collision = damage.HasAttribute("Collision") ? CollisionDetail(raw, physics.ParentObject, request) : null;
            string quills = damage.HasAttribute("Quills") ? QuillDetail(raw, source, physics.ParentObject) : null;
            string legacy = raw switch
            {
                _ when gasDetail != null => "Gas",
                _ when collision != null || quills != null => "Detail",
                "from %t passage!" when source != null => "Waveform",
                "from %t pummeling!" when request.HasFlag("Indirect") => "Pummeling",
                "from %t cryokinesis!" when coldDamage => "Cryokinesis",
                "from the {{icy|cryogenic mist}}." when coldDamage => "CryogenicMist",
                "from %t pyrokinesis!" when heatDamage => "Pyrokinesis",
                "from %t flames!" when heatDamage => "Flames",
                "from a {{fiery|jet of flames}}!" when heatDamage => "WallFlame",
                "from %t flaming weapon!" when heatDamage => "FlamingWeapon",
                "from %t scalding steam!" when heatDamage && damage.HasAttribute("Steam") => "Steam",
                "from a plume of acid!" when damage.IsAcidDamage() => "AcidJet",
                "from %t {{g|poison}}!" when damage.HasAttribute("Poison") => "Poison",
                "from the {{G|hulk}} {{w|honey}}!" when damage.HasAttribute("Metabolic") => "HulkHoney",
                "from being crushed by a machine press." when damage.HasAttribute("Bludgeoning") => "MachinePress",
                "from %t shield slam!" => "ShieldSlam",
                "from %t thorns." when damage.HasAttribute("Thorns") => "Thorns",
                "from %t damage reflection!" when damage.HasAttribute("reflected") => "Reflection",
                "from %t electrical discharge!" or "因 %t 放电！" when damage.IsElectricDamage() => "Discharge",
                "from %t failed assault on the structure of spacetime." when damage.HasAttribute("RealityDistortionFailure") => "Spacetime",
                "from being forced into phase." or "因被强行拉入相位。" when damage.HasAttribute("Normality") && damage.HasAttribute("Phase") => "ForcedPhase",
                "from %t explosion!" when damage.HasAttribute("Explosion") => "Explosion",
                "from being crushed under the weight of a thousand suns." when damage.HasAttribute("Neutron") => "Neutron",
                _ when ReferenceEquals(raw, DefibrillatorDisplayPatch.Message) => "Defibrillator",
                _ when damage.IsElectricDamage() && source?.GetPart<ModDefib>() != null
                    && raw?.StartsWith("from an {{electrical|electrical shock}} delivered by ", StringComparison.Ordinal) == true
                    && raw.EndsWith(".", StringComparison.Ordinal) => "DefibMod",
                _ when heatDamage && examinedItem != null => "FlamingExamine",
                _ => null,
            };
            string scope = enclosure ? EnclosureDamageSourcePatch.Scope : sitting ? SittingDamageSourcePatch.Scope
                : cold != null ? "QudL10n.RightPanelLog.ColdDamage" : liquid != null ? LiquidNoticeText.Damage : raw switch
            {
                "from %t attack." => "QudL10n.RightPanelLog.Damage.DefaultAttack",
                "from %t impalement." => "HallelujahJeff.QudZh.Damage.Impalement",
                "from %t shrapnel." => "HallelujahJeff.QudZh.Damage.Shrapnel",
                _ when legacy != null => LegacyScope,
                _ => null,
            };
            string rockDetail = scope == null ? FallingRockDetail(raw) : null;
            if (scope == null && rockDetail == null)
                return fragment ? original : GenericDamage(physics.ParentObject, damage.Amount, damageType, resolvedDetail) ?? original;
            string shape = fragment ? "Fragment" : damage.Amount > 0 ? "Positive" : "Zero";
            string key = rockDetail == null ? shape + (source == null ? ".Unknown" : ".Named") : "FallingRocks." + shape;
            if (!enclosure && !sitting)
            {
                if (legacy != null)
                    key = legacy + "." + shape;
                if (liquid != null)
                    key = liquid + "." + shape;
                if (cold != null)
                    key = cold + "." + shape + (source != null || examinedItem != null ? ".Named" : ".Unknown");
            }
            scope ??= LegacyScope;
            if (!Strings.TryGetString(scope, key, out string template))
                return original;

            var target = physics.ParentObject;
            string actor = fragment ? "" : CombatNoticeText.Actor(target);
            if (!fragment && !target.IsPlayer() && target.Holder is GameObject holder)
                actor = CombatNoticeText.Actor(holder) + "的" + actor;
            if (enclosure || sitting || liquid != null || cold != null || legacy != null)
                actor = NativeParameterReplacers.StripRoundMarks(actor);
            var builder = template.StartReplace().SetArgument("target", actor, Silent: true)
                .SetArgument("amount", damage.Amount, Silent: true);
            if (enclosure)
            {
                string cause = source == null ? "" : source == target ? "自己" : CombatNoticeText.Actor(source);
                return builder.SetArgument("source", NativeParameterReplacers.StripRoundMarks(cause), Silent: true)
                    .SetArgument("damageType", damageType ?? "damage", Silent: true).ToString();
            }
            if (liquid != null)
                return builder.ToString();
            if (rockDetail != null)
                return builder.SetArgument("type", damageType ?? "damage", Silent: true).SetArgument("detail", rockDetail).ToString();
            if (collision != null || quills != null)
                return builder.SetArgument("type", damageType ?? "damage", Silent: true).SetArgument("detail", collision ?? quills).ToString();
            string attacker = source == null ? "" : source == target ? "自己" : CombatNoticeText.Actor(source);
            if (legacy != null)
            {
                if (gasDetail != null)
                {
                    builder.SetArgument("detail", gasDetail, Silent: true);
                    if (!raw.StartsWith("from %t ", StringComparison.Ordinal))
                        source = null;
                }
                else if (legacy == "FlamingExamine")
                    builder.SetArgument("detail", NativeParameterReplacers.StripRoundMarks(CombatNoticeText.Name(examinedItem)), Silent: true);
                else if (legacy == "DefibMod")
                {
                    builder.SetArgument("detail", NativeParameterReplacers.StripRoundMarks(CombatNoticeText.Name(source)), Silent: true);
                    attacker = NativeParameterReplacers.StripRoundMarks(CombatNoticeText.Actor(target));
                }
                string owner = source == null || legacy == "Spacetime" && source == target
                    ? "" : NativeParameterReplacers.StripRoundMarks(attacker) + "的";
                return builder.SetArgument("owner", owner, Silent: true)
                    .SetArgument("type", damageType ?? "damage", Silent: true).ToString();
            }
            if (cold != null)
            {
                attacker = NativeParameterReplacers.StripRoundMarks(examinedItem == null ? attacker : CombatNoticeText.Name(examinedItem));
                if (damageType is null or "damage")
                    damageType = "{{icy|cold damage}}";
            }
            return builder.SetArgument("source", attacker, Silent: true).SetArgument("damageType", damageType ?? "damage", Silent: true).ToString();
        }

        private static string GenericDamage(GameObject target, int amount, string type, string detail)
        {
            string template = ClassicInterfaceText.Find(LegacyScope + ".Generic", amount > 0 ? "Positive" : "Zero");
            if (template == null)
                return null;
            detail = NativeParameterReplacers.StripRoundMarks(detail)?.TrimStart();
            if (string.IsNullOrWhiteSpace(detail))
                detail = "。";
            else if (!detail.StartsWith("，", StringComparison.Ordinal) && !detail.StartsWith("（", StringComparison.Ordinal))
                detail = "，" + detail;
            return template.StartReplace().SetArgument("target", NativeParameterReplacers.StripRoundMarks(CombatNoticeText.Actor(target)), Silent: true)
                .SetArgument("amount", amount, Silent: true).SetArgument("type", type ?? "damage", Silent: true)
                .SetArgument("detail", detail, Silent: true).ToString();
        }

        private static string DamageSource(string raw, GameObject target, GameObject source, Damage damage,
            string damageType, bool fragment, Event request)
        {
            string bound = SlamImpactNoticePatch.DamageCause(target, raw) ?? FabricationNoticePatch.DamageCause(raw);
            string key = raw switch
            {
                "from %t spores!" when damage.HasAttribute("Spores") => "Spores",
                "from %t adrenal stress!" when damage.HasAttribute("Metabolic") => "Adrenal",
                "being run over by %O." => "RunOver",
                "from %t projectile." => "Projectile",
                "from %t disintegration!" or "来自 %t 的崩解！" when damage.HasAttribute("Disintegration") => "Disintegration",
                "from %t stunning force!" when damage.HasAttribute("Concussion") => "Concussion",
                DamageDeathText.SunderTrauma when damage.HasAttribute("Psionic") => "PsychicTrauma",
                _ => null,
            };
            GameObject objectSource = null;
            if (bound == null && key == null && raw != "from %t attack." && raw?.StartsWith("from ", StringComparison.Ordinal) == true
                && raw.EndsWith(".", StringComparison.Ordinal))
            {
                objectSource = request.GetGameObjectParameter("Source");
                if (objectSource?.GetPart<DamageContents>() != null && objectSource == request.GetGameObjectParameter("Perspective") && source == null)
                    key = "Contents";
                else if (objectSource?.GetPart<ElementalDamage>() != null && source != null)
                    key = "Elemental";
            }
            if (bound == null && key == null)
                return null;

            string shape = fragment ? "Fragment" : damage.Amount > 0 ? "Positive" : "Zero";
            string actor = fragment ? "" : CombatNoticeText.Actor(target);
            if (!fragment && !target.IsPlayer() && target.Holder is GameObject holder)
                actor = CombatNoticeText.Actor(holder) + "的" + actor;
            string number = damage.Amount.ToString(CultureInfo.InvariantCulture);
            string origin = source == null ? "" : source == target ? "自己" : CombatNoticeText.Actor(source);
            if (key == "RunOver")
                return CharacterSheetText.Frame(RunOverScope, shape + (source == null ? ".Unknown" : ".Named"),
                    ("target", actor), ("source", origin), ("amount", number), ("damageType", damageType ?? "damage"));

            string cause = bound ?? CharacterSheetText.Frame(SourceScope, key,
                ("owner", origin.Length == 0 ? "" : origin + "的"),
                ("item", objectSource == null ? null : CombatNoticeText.Name(objectSource)));
            return cause == null ? null : CharacterSheetText.Frame(SourceScope, shape,
                ("target", actor), ("cause", cause), ("amount", number), ("damageType", damageType ?? "damage"));
        }

        private static string ChargeDamage(string raw, GameObject target, GameObject source, int amount, string damageType, bool fragment)
        {
            int walls = 0;
            string cause = raw switch
            {
                "from %t charge!" => "Charge",
                "from being slammed into a wall by %t charge!" => "WallOne",
                "from being slammed into {{W|2}} walls by %t charge!" => "WallTwo",
                _ => null,
            };
            if (cause == null)
            {
                const string prefix = "from being slammed into {{W|";
                const string suffix = "}} walls by %t charge!";
                if (raw?.StartsWith(prefix, StringComparison.Ordinal) != true || !raw.EndsWith(suffix, StringComparison.Ordinal))
                    return null;
                var number = raw.AsSpan(prefix.Length, raw.Length - prefix.Length - suffix.Length);
                if (!int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out walls)
                    || walls < 3 || number[0] == '0')
                    return null;
                cause = "Walls";
            }
            string shape = fragment ? "Fragment" : amount > 0 ? "Hit" : "Zero";
            if (!Strings.TryGetString(ChargeScope, cause + shape, out string template) || string.IsNullOrEmpty(template))
                return null;

            string attacker = source == null ? "" : source == target ? "自己的"
                : NativeParameterReplacers.StripRoundMarks(CombatNoticeText.Actor(source)) + "的";
            string victim = fragment ? "" : CombatNoticeText.Actor(target);
            if (!fragment && !target.IsPlayer() && target.Holder is GameObject owner)
                victim = CombatNoticeText.Actor(owner) + "的" + victim;
            return template.StartReplace().SetArgument("subject", NativeParameterReplacers.StripRoundMarks(victim), Silent: true)
                .SetArgument("owner", attacker, Silent: true).SetArgument("count", walls, Silent: true)
                .SetArgument("amount", amount, Silent: true).SetArgument("damageType", damageType ?? "damage", Silent: true).ToString();
        }

        private static string GasDetail(string raw, Event request)
        {
            if (raw == null || !raw.StartsWith("from ", StringComparison.Ordinal) || !request.HasFlag("Indirect")
                || request.GetGameObjectParameter("Source")?.GetPart<GasDamaging>() is not GasDamaging gas
                || gas.DamageBlueprint != null || string.IsNullOrEmpty(gas.Noun))
                return null;
            string noun = gas.Noun, color = gas.MessageColor;
            string original = string.IsNullOrEmpty(color) ? noun : "{{" + color + "|" + noun + "}}";
            if (raw != "from the " + original + "!" && raw != "from %t " + original + "!")
                return null;
            if (!Strings.TryGetString(LegacyScope, "GasNoun." + noun, out string localized))
                return null;
            return string.IsNullOrEmpty(color) ? localized : "{{" + color + "|" + localized + "}}";
        }

        private static string CollisionDetail(string raw, GameObject target, Event request)
        {
            if (string.IsNullOrEmpty(raw))
                return null;
            string penetrations = null;
            if (raw.StartsWith("{{", StringComparison.Ordinal))
            {
                int end = raw.IndexOf(")}}", StringComparison.Ordinal);
                if (end < 0 || end + 3 >= raw.Length || raw[end + 3] is not (' ' or '，')
                    || (penetrations = FormatPenetrations(raw.Substring(0, end + 3))) == null)
                    return null;
                raw = raw[(end + 3)..].TrimStart(' ');
            }
            else if (raw.EndsWith(")}}", StringComparison.Ordinal))
            {
                int start = raw.LastIndexOf(" {{", StringComparison.Ordinal);
                if (start >= 0 && (penetrations = FormatPenetrations(raw[(start + 1)..])) != null)
                    raw = raw[..start];
            }
            const string scope = "QudL10n.RightPanelLog.Collision";
            var counterpart = request.GetGameObjectParameter("Source");
            string frame;
            bool english = raw.StartsWith("from ", StringComparison.Ordinal) && raw.EndsWith(".", StringComparison.Ordinal);
            bool workshop = raw.StartsWith("因", StringComparison.Ordinal) && raw.EndsWith(" 而", StringComparison.Ordinal);
            bool reviewed = raw.StartsWith("，因", StringComparison.Ordinal) && raw.EndsWith("所致。", StringComparison.Ordinal);
            bool impact = counterpart != null && (english && raw.StartsWith("from colliding with ", StringComparison.Ordinal)
                || workshop && raw.StartsWith("因撞上 ", StringComparison.Ordinal)
                || reviewed && raw.StartsWith("，因撞上", StringComparison.Ordinal));
            bool struck = counterpart != null && !impact && (english && raw.Contains(" colliding with ", StringComparison.Ordinal)
                || workshop && raw.Contains(" 撞上 ", StringComparison.Ordinal)
                || reviewed && raw.Contains("撞上", StringComparison.Ordinal));
            if ((!impact && !struck)
                || !Strings.TryGetString(scope, impact ? "Impact" : "Struck", out frame))
                return null;

            return frame.StartReplace().SetArgument("obstacle", NativeParameterReplacers.StripRoundMarks(CombatNoticeText.Actor(impact ? counterpart : target)), Silent: true)
                .SetArgument("mover", struck ? NativeParameterReplacers.StripRoundMarks(CombatNoticeText.Actor(counterpart)) : "", Silent: true)
                .SetArgument("penetrations", penetrations == null ? "" : " " + penetrations, Silent: true).ToString();
        }

        private static string QuillDetail(string raw, GameObject source, GameObject target)
        {
            const string prefix = "from %t ";
            const string scope = "QudL10n.RightPanelLog.Quills";
            if (raw?.StartsWith(prefix, StringComparison.Ordinal) != true || !raw.EndsWith("!", StringComparison.Ordinal)
                || raw.Length <= prefix.Length + 1 || !Strings.TryGetString(scope, "Damage", out string frame))
                return null;
            string name = NativeParameterReplacers.TranslateQuillName(raw[prefix.Length..^1]);
            string owner = source == null ? "" :
                (source == target ? "自己" : NativeParameterReplacers.StripRoundMarks(CombatNoticeText.Actor(source))) + "的";
            return frame.StartReplace().SetArgument("owner", owner, Silent: true).SetArgument("quills", name, Silent: true).ToString();
        }

        private static string FallingRockDetail(string raw)
        {
            const string prefix = "from falling rocks! ";
            return raw?.StartsWith(prefix, StringComparison.Ordinal) == true ? FormatPenetrations(raw[prefix.Length..]) : null;
        }

        private static string FormatPenetrations(string raw)
        {
            if (!raw.StartsWith("{{", StringComparison.Ordinal) || !raw.EndsWith(")}}", StringComparison.Ordinal))
                return null;
            int multiplier = raw.IndexOf("|(", 2, StringComparison.Ordinal) + 2;
            if (multiplier < 5 || multiplier >= raw.Length - 4
                || raw[multiplier] is not ('x' or '×')
                || !int.TryParse(raw.AsSpan(multiplier + 1, raw.Length - multiplier - 4), NumberStyles.None,
                    CultureInfo.InvariantCulture, out int count) || count <= 0)
                return null;
            return raw.Substring(0, multiplier) + "×" + raw.Substring(multiplier + 1);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
            ILGenerator generator, MethodBase original)
        {
            var code = instructions.ToList();
            var locals = original.GetMethodBody()?.LocalVariables;
            if (locals == null || locals.Count <= 30 || locals[3].LocalType != typeof(Damage)
                || locals[6].LocalType != typeof(GameObject) || locals[9].LocalType != typeof(bool)
                || locals[10].LocalType != typeof(string) || locals[30].LocalType != typeof(string))
                return code;
            var replace = AccessTools.Method(typeof(string), nameof(string.Replace), new[] { typeof(string), typeof(string) });
            int captureAt = code.FindIndex(x => x.LoadsConstant("%d")) - 1;
            if (captureAt < 0 || captureAt + 7 >= code.Count || code[captureAt].opcode != OpCodes.Ldloc_S
                || code[captureAt].LocalIndex() != 10 || !PlaceNameGenerationPatch.Unlabelled(code[captureAt])
                || !code[captureAt + 7].Calls(replace))
                return code;

            var emit = AccessTools.Method(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.EmitMessage),
                new[] { typeof(string), typeof(char), typeof(bool), typeof(bool), typeof(bool), typeof(GameObject), typeof(GameObject), typeof(string) });
            var sites = new int[DisplaySites.Length];
            for (int i = 0; i < sites.Length; i++)
            {
                var (anchor, before) = DisplaySites[i];
                var matches = Enumerable.Range(captureAt + 1, code.Count - captureAt - 2)
                    .Where(index => code[index].LoadsConstant(anchor) && code[index + 1].Calls(emit)).ToArray();
                if (matches.Length != 1)
                    return code;
                int at = matches[0] - before;
                if (at <= captureAt || !code[at].LoadsConstant(32L) || !PlaceNameGenerationPatch.Unlabelled(code[at])
                    || !code[at + 4].LoadsConstant("UsePopups"))
                    return code;
                sites[i] = at;
            }

            var raw = generator.DeclareLocal(typeof(string));
            for (int i = sites.Length - 1; i >= 0; i--)
                code.InsertRange(sites[i], new[] {
                    new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldloc, raw),
                    new CodeInstruction(OpCodes.Ldloc_3), new CodeInstruction(OpCodes.Ldloc_S, (byte)6),
                    new CodeInstruction(OpCodes.Ldloc_S, (byte)30), new CodeInstruction(i == 0 ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0),
                    new CodeInstruction(OpCodes.Ldloc_S, (byte)9), new CodeInstruction(OpCodes.Ldarg_1),
                    new CodeInstruction(OpCodes.Ldloc_S, (byte)10),
                    CodeInstruction.Call(typeof(CommonDamageNoticePatch), nameof(Present)),
                });
            code.InsertRange(captureAt, new[] { new CodeInstruction(OpCodes.Ldloc_S, (byte)10), new CodeInstruction(OpCodes.Stloc, raw) });
            return code;
        }
    }

    [HarmonyPatch]
    internal static class DefibrillatorDisplayPatch
    {
        // Match the original emitter by message identity while retaining its text for the damage event.
        private const string Stock = "from the device.";
        internal static readonly string Message = new string(Stock.ToCharArray());
        private static string Source() => QuestText.IsChinese ? Message : Stock;

        private static string Adjective(string stock, GetDisplayNameEvent display)
            => QuestText.IsChinese && !display.ForSort && Strings.TryGetString("QudL10n.ItemEquipment.Defib", stock, out string text)
                ? NativeParameterReplacers.StripRoundMarks(text) : stock;

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(AutomatedExternalDefibrillator), nameof(AutomatedExternalDefibrillator.AttemptDefibrillate));
            yield return AccessTools.DeclaredMethod(typeof(ModDefib), nameof(ModDefib.HandleEvent), new[] { typeof(GetDisplayNameEvent) });
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            if (original.DeclaringType == typeof(ModDefib))
            {
                int at = code.FindIndex(op => op.LoadsConstant("{{love|defib}}"));
                if (at >= 0 && at + 1 < code.Count && PlaceNameGenerationPatch.Unlabelled(code[at + 1]))
                    code.InsertRange(at + 1, new[] { new CodeInstruction(OpCodes.Ldarg_1),
                        CodeInstruction.Call(typeof(DefibrillatorDisplayPatch), nameof(Adjective)) });
                return code;
            }
            var sites = code.Where(op => op.LoadsConstant(Stock)).ToArray();
            if (sites.Length == 1)
            {
                sites[0].opcode = OpCodes.Call;
                sites[0].operand = AccessTools.Method(typeof(DefibrillatorDisplayPatch), nameof(Source));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(Impaler), nameof(Impaler.HandleEvent), new[] { typeof(InterruptAutowalkEvent) })]
    internal static class ImpalerAutowalkNoticePatch
    {
        private static void Postfix(Impaler __instance, InterruptAutowalkEvent E, bool __result)
        {
            if (__result || !QuestText.IsChinese || E.IndicateObject != __instance.ParentObject
                || E.Because?.StartsWith("you don't want to step on ", StringComparison.Ordinal) != true
                || !Strings.TryGetString("QudL10n.RightPanelLog.AutowalkCause", "Trap", out string frame))
                return;
            var hazard = __instance.ParentObject;
            string place = ThreatNoticeText.Place(E.Actor.GetDirectionToward(hazard));
            string translated = frame.StartReplace().SetArgument("hazard", CombatNoticeText.Name(hazard), Silent: true)
                .SetArgument("where", place == null ? "" : place + "的", Silent: true).ToString();
            ThreatNoticeText.RememberDisplayCause(E.Because, translated);
        }
    }

    [HarmonyPatch(typeof(Impaler), nameof(Impaler.HandleEvent), new[] { typeof(ObjectEnteredCellEvent) })]
    internal static class ImpalerStrikeNoticePatch
    {
        private static string Present(string message, GameObject subject, GameObject target, bool strip)
        {
            if (QuestText.IsChinese && !string.IsNullOrEmpty(message))
            {
                const string scope = "QudL10n.RightPanelLog.Impaler";
                const string floatScope = "QudL10n.CombatDamage.Impaler.Float";
                if (Strings.TryGetString(strip ? floatScope : scope, message, out string localized))
                    message = localized;
            }
            return GameText.VariableReplace(message, subject, target, strip);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var stock = AccessTools.Method(typeof(GameText), nameof(GameText.VariableReplace),
                new[] { typeof(string), typeof(GameObject), typeof(GameObject), typeof(bool) });
            var sites = Enumerable.Range(6, Math.Max(0, code.Count - 6)).Where(i => code[i].Calls(stock)).ToArray();
            var message = AccessTools.Field(typeof(Impaler), nameof(Impaler.Message));
            var floating = AccessTools.Field(typeof(Impaler), nameof(Impaler.FloatMessage));
            if (sites.Length == 2 && code[sites[0] - 6].LoadsField(message) && code[sites[0] - 1].opcode == OpCodes.Ldc_I4_0
                && code[sites[1] - 6].LoadsField(floating) && code[sites[1] - 1].opcode == OpCodes.Ldc_I4_1)
                foreach (int site in sites)
                    code[site].operand = AccessTools.Method(typeof(ImpalerStrikeNoticePatch), nameof(Present));
            return code;
        }
    }

    [HarmonyPatch(typeof(Ill), nameof(Ill.Apply))]
    internal static class IllnessNoticePatch
    {
        private static string Present(string message)
        {
            if (!QuestText.IsChinese)
                return message;
            return message switch
            {
                "You feel shaken and infirm." => Strings._S("QudL10n.RightPanelLog.CardiacArrest.Ill", message),
                "The poison begins to abate, but you still feel nauseous." => Strings._S("Ill Effect Apply Default Player Message", message),
                _ => message,
            };
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var message = AccessTools.Field(typeof(Ill), nameof(Ill.Message));
            var replace = AccessTools.Method(typeof(GameText), nameof(GameText.StartReplace), new[] { typeof(string) });
            var sites = Enumerable.Range(1, Math.Max(0, code.Count - 1)).Where(i => code[i].Calls(replace)
                && code[i - 1].LoadsField(message) && PlaceNameGenerationPatch.Unlabelled(code[i])).ToArray();
            if (sites.Length == 1)
                code.Insert(sites[0], CodeInstruction.Call(typeof(IllnessNoticePatch), nameof(Present)));
            return code;
        }
    }

    [HarmonyPatch]
    internal static class LatchEscapeNoticePatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(LatchedOnto), nameof(LatchedOnto.HandleEvent), new[] { typeof(BeginTakeActionEvent) });
            yield return AccessTools.Method(typeof(LatchedOnto), nameof(LatchedOnto.FireEvent), new[] { typeof(Event) });
        }

        private static string Holder(LatchedOnto effect, bool nullOkay, bool indefinite, bool secondPerson)
        {
            string original = effect.WhatSubjectIsHeldBy(nullOkay, indefinite, secondPerson);
            if (!QuestText.IsChinese || effect.LatchedOnWeapon is not GameObject weapon)
                return original;
            return Name(weapon, secondPerson);
        }

        internal static string Name(GameObject weapon, bool secondPerson)
        {
            string name = CombatNoticeText.Name(weapon);
            return !weapon.HasProperName && weapon.Equipped is GameObject owner
                ? (secondPerson ? "你" : CombatNoticeText.Actor(owner)) + "的" + name : name;
        }

        private static string Particle(string original)
            => QuestText.IsChinese ? Strings._S("QudL10n.RightPanelLog.LatchedOnto", original) : original;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var holder = AccessTools.Method(typeof(LatchedOnto), nameof(LatchedOnto.WhatSubjectIsHeldBy));
            var sites = code.Where(x => x.Calls(holder)).ToArray();
            if (sites.Length == 1)
                sites[0].operand = AccessTools.Method(typeof(LatchEscapeNoticePatch), nameof(Holder));
            int particle = code.FindIndex(x => x.LoadsConstant("*broke free*"));
            if (particle >= 0 && particle + 8 < code.Count && code[particle + 8].operand is MethodInfo call
                && call.Name == nameof(GameObject.ParticleText) && PlaceNameGenerationPatch.Unlabelled(code[particle + 1]))
                code.Insert(particle + 1, CodeInstruction.Call(typeof(LatchEscapeNoticePatch), nameof(Particle)));
            return code;
        }
    }

    [HarmonyPatch(typeof(LatchedOnto), nameof(LatchedOnto.GetDetails))]
    internal static class LatchDetailsNoticePatch
    {
        private const string Scope = "LatchedOnto Effect Details";
        private const string Unknown = "Has been latched onto.\nCan't move without breaking free first.";

        private static void Postfix(LatchedOnto __instance, ref string __result)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(__result))
                return;
            if (__result == Unknown)
                __result = Strings._S(Scope, Unknown);
            else if (__instance.LatchedOnWeapon is GameObject weapon
                && __result.StartsWith("Has been latched onto by ", StringComparison.Ordinal)
                && __result.EndsWith(".\nCan't move without breaking free first.", StringComparison.Ordinal)
                && Strings.TryGetString(Scope, "Named", out string frame))
                __result = frame.StartReplace().SetArgument("source", LatchEscapeNoticePatch.Name(weapon, false)).ToString();
        }
    }
}
