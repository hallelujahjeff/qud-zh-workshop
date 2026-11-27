namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Runtime.CompilerServices;
    using HarmonyLib;
    using XRL;
    using XRL.Language;
    using XRL.World;
    using XRL.World.Parts;

    internal static class SpecialDeathText
    {
        private const string Scope = "QudL10n.RightPanelLog.DeathReason.Special";
        internal const string Destroyed = "You were destroyed";
        internal const string Obliterated = "You were obliterated";
        internal const string MindWinked = "Your mind winked out of existence.";

        internal sealed class Cause
        {
            internal GameObject Victim;
            internal GameObject Killer;
            internal XRLGame Game;
            internal string Raw;
            internal string ThirdPerson;
            internal string Frame;
            internal string Display;
            internal bool WasRunning;
        }

        [ThreadStatic]
        private static Cause active;
        [ThreadStatic]
        private static Cause pending;
        private static readonly ConditionalWeakTable<XRLGame, Cause> committed = new();
        private static readonly ConditionalWeakTable<GameObject, Cause> psyche = new();

        internal static Cause Begin(GameObject victim, GameObject killer, string raw, string thirdPerson)
        {
            var previous = active;
            active = pending != null && ReferenceEquals(pending.Victim, victim)
                && ReferenceEquals(pending.Raw, raw) && ReferenceEquals(pending.ThirdPerson, thirdPerson)
                ? pending : Identify(victim, killer, raw, thirdPerson);
            return previous;
        }

        internal static bool DieWithDisplay(GameObject victim, GameObject killer, string killerText, string reason, string thirdPerson,
            bool accidental, GameObject weapon, GameObject projectile, bool force, bool usePopups, string message, string verb,
            string deathCategory, string display)
        {
            var previous = pending;
            var game = display != null && !string.IsNullOrEmpty(reason) ? The.Game : null;
            pending = game == null ? null : new Cause {
                Victim = victim, Game = game, Raw = reason, ThirdPerson = thirdPerson,
                Display = display, WasRunning = game.Running,
            };
            try
            {
                return victim.Die(killer, killerText, reason, thirdPerson, accidental, weapon, projectile,
                    force, usePopups, message, verb, deathCategory);
            }
            finally
            {
                pending = previous;
            }
        }

        internal static void End(Cause previous, Exception error)
        {
            var current = active;
            active = previous;
            if (error != null || current?.WasRunning != true || current.Game.Running
                || !ReferenceEquals(current.Game.DeathReason, current.Raw) || !current.Victim.IsPlayer())
                return;
            committed.Remove(current.Game);
            committed.Add(current.Game, current);
        }

        private static Cause Identify(GameObject victim, GameObject killer, string raw, string thirdPerson)
        {
            if (!QuestText.IsChinese || victim == null || string.IsNullOrEmpty(raw) || raw[0] == '@')
                return null;
            string key = raw;
            if (victim.Physics is { } physics && ReferenceEquals(physics.LastDeathReason, raw)
                && physics.LastDamagedBy == victim && raw.StartsWith("You dashed ", StringComparison.Ordinal)
                && raw.EndsWith(" against the crags of spacetime.", StringComparison.Ordinal))
                key = "@RealityFailure";
            else if (killer != null && raw.EndsWith(".", StringComparison.Ordinal))
            {
                if (raw.StartsWith("You were decapitated by ", StringComparison.Ordinal))
                    key = "@Head";
                else if (raw.StartsWith("You were relieved of your vital anatomy by ", StringComparison.Ordinal))
                    key = "@VitalAnatomy";
                else if (raw.StartsWith("You were turned to stone by the gaze of ", StringComparison.Ordinal))
                    key = "@Stone";
            }
            if (!Strings.TryGetString(Scope, key, out string frame))
                return null;
            var game = The.Game;
            return new Cause {
                Victim = victim, Killer = killer, Game = game, Raw = raw, ThirdPerson = thirdPerson,
                Frame = frame, WasRunning = game?.Running == true,
            };
        }

        private static string Display(Cause cause)
        {
            if (cause == null || cause.Display != null)
                return cause?.Display;
            bool usesSource = cause.Frame.Contains("=source=", StringComparison.Ordinal);
            if (usesSource && cause.Killer == null)
                return null;
            var builder = cause.Frame.StartReplace();
            if (cause.Frame.Contains("=victim=", StringComparison.Ordinal))
                builder.SetArgument("victim", NativeParameterReplacers.StripRoundMarks(CombatNoticeText.Actor(cause.Victim)));
            if (usesSource)
            {
                var killer = cause.Killer;
                string source = killer == cause.Victim ? "自己" : killer.IsPlayer() ? "你"
                    : killer.GetDisplayName(Reference: true);
                builder.SetArgument("source", NativeParameterReplacers.StripRoundMarks(source));
            }
            return cause.Display = builder.ToString();
        }

        internal static string AtDeath(GameObject victim, string raw)
            => active != null && active.Victim == victim && ReferenceEquals(active.Raw, raw) ? Display(active) : null;

        internal static string Companion(GameObject victim, string raw, string thirdPerson)
        {
            if (!QuestText.IsChinese)
                return null;
            if (psyche.TryGetValue(victim, out var rewritten))
            {
                psyche.Remove(victim);
                if (ReferenceEquals(rewritten.Raw, raw) && ReferenceEquals(rewritten.ThirdPerson, thirdPerson))
                    return Display(rewritten);
            }
            if (active != null && active.Victim == victim && ReferenceEquals(active.Raw, raw) && ReferenceEquals(active.ThirdPerson, thirdPerson))
                return Display(active);
            return string.IsNullOrEmpty(thirdPerson) ? Display(Identify(victim, null, raw, null)) : null;
        }

        internal static string Summary(string source)
        {
            var game = The.Game;
            string raw = game?.DeathReason;
            if (game?.Running != false || string.IsNullOrEmpty(raw) || (source != raw && source != raw.Replace("!", ".")))
                return null;
            if (committed.TryGetValue(game, out var cause) && ReferenceEquals(raw, cause.Raw))
                return Display(cause);
            return AtDeath(The.Player, raw) ?? Display(Identify(The.Player, null, raw, null));
        }

        internal static string DestroyPopup(string original, GameObject victim, string raw, bool obliterate)
            => Display(Identify(victim, null, raw ?? (obliterate ? Obliterated : Destroyed), null)) ?? original;

        internal static void RememberPsyche(GameObject victim, GameObject source, string raw, string thirdPerson)
        {
            const string encoded = "Your psyche exploded, and its psionic bits were encoded on the holographic boundary surrounding the psyche of ";
            string key = raw == "You were resorbed into the Mass Mind." ? "@MassMind"
                : raw?.StartsWith(encoded, StringComparison.Ordinal) == true && raw.EndsWith(".", StringComparison.Ordinal)
                    ? "@EncodedPsyche" : null;
            if (key == null || !Strings.TryGetString(Scope, key, out string frame))
                return;
            psyche.Remove(victim);
            psyche.Add(victim, new Cause {
                Victim = victim, Killer = source, Raw = raw, ThirdPerson = thirdPerson, Frame = frame,
            });
        }
    }

    [HarmonyPatch(typeof(AbsorbablePsyche), nameof(AbsorbablePsyche.HandleEvent), new[] { typeof(KilledEvent) })]
    internal static class PsycheDeathPatch
    {
        private static void Prefix(KilledEvent E, out (string Reason, string ThirdPerson) __state)
            => __state = (E.Reason, E.ThirdPersonReason);

        private static void Postfix(AbsorbablePsyche __instance, KilledEvent E, (string Reason, string ThirdPerson) __state)
        {
            if (QuestText.IsChinese && E.Dying != null && __instance.ParentObject != null
                && !ReferenceEquals(E.Reason, __state.Reason) && !ReferenceEquals(E.ThirdPersonReason, __state.ThirdPerson))
                SpecialDeathText.RememberPsyche(E.Dying, __instance.ParentObject, E.Reason, E.ThirdPersonReason);
        }
    }

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.Destroy))]
    internal static class PlayerDestroyDeathPatch
    {
        [HarmonyPriority(Priority.Last)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var popup = AccessTools.Method(typeof(CheckpointingSystem), nameof(CheckpointingSystem.ShowDeathMessage));
            int[] sites = Enumerable.Range(3, code.Count - 3).Where(i => code[i].Calls(popup)).ToArray();
            if (sites.Length != 2 || sites.Any(i => code[i - 2].opcode != OpCodes.Ldnull
                || !code[i - 1].LoadsConstant(0L) || !PlaceNameGenerationPatch.Unlabelled(code[i - 2])))
                return code;
            var present = AccessTools.Method(typeof(SpecialDeathText), nameof(SpecialDeathText.DestroyPopup));
            code.InsertRange(sites[1] - 2, new[] {
                new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldarg_1),
                new CodeInstruction(OpCodes.Ldarg_3), new CodeInstruction(OpCodes.Call, present),
            });
            code.InsertRange(sites[0] - 2, new[] {
                new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldstr, SpecialDeathText.MindWinked),
                new CodeInstruction(OpCodes.Ldc_I4_0), new CodeInstruction(OpCodes.Call, present),
            });
            return code;
        }
    }

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.Die))]
    internal static class ConfiguredDeathMessagePatch
    {
        private static string Render(string source, GameObject subject, GameObject killer, bool usePopup)
            => GameText.VariableReplace(QuestText.IsChinese
                && ScopedStringLoadPatch.TryGet("QudNativeReview CustomDeathMessage Value", source, out string localized)
                ? localized : source, subject, killer, usePopup);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var getTag = AccessTools.Method(typeof(GameObject), nameof(GameObject.GetTagOrStringProperty));
            var replace = AccessTools.Method(typeof(GameText), nameof(GameText.VariableReplace),
                new[] { typeof(string), typeof(GameObject), typeof(GameObject), typeof(bool) });
            var emit = AccessTools.Method(typeof(GameObject), nameof(GameObject.EmitMessage));
            int[] sites = Enumerable.Range(2, code.Count - 2)
                .Where(i => code[i].Calls(getTag) && code[i - 2].LoadsConstant("CustomDeathMessage")).ToArray();
            if (sites.Length != 1)
                return code;
            int render = code.FindIndex(sites[0] + 1, op => op.Calls(replace) || op.Calls(emit));
            if (render < 0 || !code[render].Calls(replace))
                return code;
            int output = code.FindIndex(render + 1, op => op.Calls(replace) || op.Calls(emit));
            if (output > render && code[output].Calls(emit))
                code[render].operand = AccessTools.DeclaredMethod(typeof(ConfiguredDeathMessagePatch), nameof(Render));
            return code;
        }
    }

    [HarmonyPatch]
    internal static class DebugDeathConfirmationPatch
    {
        private const string Prompt = "DEBUG: Do you really want to die?";

        private static string Present(string source) => DebugToolText.Literal("CheckpointingSystem ReallyWantToDie", source);

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Destroy));
            yield return AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Die));
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var op in instructions)
            {
                yield return op;
                if (op.LoadsConstant(Prompt))
                    yield return CodeInstruction.Call(typeof(DebugDeathConfirmationPatch), nameof(Present));
            }
        }
    }
}
