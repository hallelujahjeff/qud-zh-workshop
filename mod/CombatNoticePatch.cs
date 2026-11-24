namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using ConsoleLib.Console;
    using HarmonyLib;
    using XRL;
    using XRL.Language;
    using XRL.World;
    using XRL.World.Effects;
    using XRL.World.Parts;
    using XRL.World.Text;
    using XRL.World.Text.Attributes;

    internal static class CombatNoticeText
    {
        internal const string Mark = "〔第2轮〕";

        internal static string Actor(GameObject actor)
            => actor.IsPlayer() ? "你" : Name(actor);

        internal static string Name(GameObject obj)
            => obj.GetDisplayName(WithoutTitles: true, Short: true, Reference: true).Replace(Mark, "");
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
                _ => null,
            };
            return localized == null ? raw : raw.Replace(plain, localized);
        }
    }

    [HarmonyPatch(typeof(Physics), nameof(Physics.ProcessTakeDamage))]
    internal static class CommonDamageNoticePatch
    {
        private static readonly (string Anchor, int Before)[] DisplaySites = {
            ("Physics TakeDamage Message - Pre-Completed", 13),
            ("Physics TakeDamage Message - Player", 14),
            ("Physics TakeDamage Message - Combat/ShowForInanimate", 13),
        };

        private static string Present(string original, Physics physics, string raw, Damage damage,
            GameObject source, string damageType, bool fragment, bool asserted)
        {
            if (!QuestText.IsChinese || asserted)
                return original;
            if (fragment && MeleeNoticeText.DisplayHit(raw, source, physics.ParentObject) is string hit)
                return hit;
            string scope = raw switch
            {
                "from %t attack." => "QudL10n.RightPanelLog.Damage.DefaultAttack",
                "from %t impalement." => "HallelujahJeff.QudZh.Damage.Impalement",
                "from %t shrapnel." => "HallelujahJeff.QudZh.Damage.Shrapnel",
                _ => null,
            };
            string rockDetail = scope == null ? FallingRockDetail(raw) : null;
            if (scope == null && rockDetail == null)
                return original;
            string shape = fragment ? "Fragment" : damage.Amount > 0 ? "Positive" : "Zero";
            string key = rockDetail == null ? shape + (source == null ? ".Unknown" : ".Named") : "FallingRocks." + shape;
            scope ??= "QudL10n.RightPanelLog.LegacyDamage";
            if (!Strings.TryGetString(scope, key, out string template))
                return original;

            var target = physics.ParentObject;
            string actor = fragment ? "" : CombatNoticeText.Actor(target);
            if (!fragment && !target.IsPlayer() && target.Holder is GameObject holder)
                actor = CombatNoticeText.Actor(holder) + "的" + actor;
            var builder = template.StartReplace().SetArgument("target", actor, Silent: true)
                .SetArgument("amount", damage.Amount, Silent: true);
            if (rockDetail != null)
                return builder.SetArgument("type", damageType ?? "damage", Silent: true).SetArgument("detail", rockDetail).ToString();
            string attacker = source == null ? "" : source == target ? "自己" : CombatNoticeText.Actor(source);
            return builder.SetArgument("source", attacker, Silent: true).SetArgument("damageType", damageType ?? "damage", Silent: true).ToString();
        }

        private static string FallingRockDetail(string raw)
        {
            const string prefix = "from falling rocks! ";
            if (raw?.StartsWith(prefix + "{{", StringComparison.Ordinal) != true || !raw.EndsWith(")}}", StringComparison.Ordinal))
                return null;
            int multiplier = raw.IndexOf("|(x", prefix.Length + 2, StringComparison.Ordinal) + 2;
            if (multiplier < prefix.Length + 5 || multiplier >= raw.Length - 4
                || !int.TryParse(raw.AsSpan(multiplier + 1, raw.Length - multiplier - 4), NumberStyles.None,
                    CultureInfo.InvariantCulture, out int count) || count <= 0)
                return null;
            return raw.Substring(prefix.Length, multiplier - prefix.Length) + "×" + raw.Substring(multiplier + 1);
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
                    new CodeInstruction(OpCodes.Ldloc_S, (byte)9), CodeInstruction.Call(typeof(CommonDamageNoticePatch), nameof(Present)),
                });
            code.InsertRange(captureAt, new[] { new CodeInstruction(OpCodes.Ldloc_S, (byte)10), new CodeInstruction(OpCodes.Stloc, raw) });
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
            => QuestText.IsChinese && message == "You feel shaken and infirm."
                ? Strings._S("QudL10n.RightPanelLog.CardiacArrest.Ill", message) : message;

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
