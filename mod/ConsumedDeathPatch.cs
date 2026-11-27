namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection.Emit;
    using System.Runtime.CompilerServices;
    using HarmonyLib;
    using Qud.API;
    using XRL;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Parts;

    [HarmonyPatch(typeof(Consumer), nameof(Consumer.Consume))]
    internal static class ConsumedDeathContext
    {
        internal sealed class Scope
        {
            internal readonly GameObject Victim;
            internal readonly GameObject Consumer;
            internal readonly XRLGame Game;
            internal readonly bool WasRunning;
            internal readonly bool PlayerVictim;

            internal Scope(GameObject victim, GameObject consumer)
            {
                Victim = victim;
                Consumer = consumer;
                Game = The.Game;
                WasRunning = Game?.Running == true;
                PlayerVictim = ReferenceEquals(The.Player, victim);
            }
        }

        private sealed class Captured
        {
            internal (string Raw, string Display) Cause;
        }

        [ThreadStatic]
        internal static Scope Current;
        private static readonly ConditionalWeakTable<XRLGame, Captured> FinalDeaths = new ConditionalWeakTable<XRLGame, Captured>();

        private static void Prefix(Consumer __instance, GameObject Object, out Scope __state)
        {
            __state = Current;
            if (QuestText.IsChinese && Object != null && __instance.ParentObject != null)
                Current = new Scope(Object, __instance.ParentObject);
        }

        private static Exception Finalizer(Scope __state, Exception __exception)
        {
            var scope = Current;
            Current = __state;
            if (scope != __state && scope?.PlayerVictim == true && scope.WasRunning && !scope.Game.Running
                && IsRawReason(scope.Game.DeathReason) && __exception == null
                && Render("Player", scope) is string display)
                FinalDeaths.GetValue(scope.Game, _ => new Captured()).Cause = (scope.Game.DeathReason, display);
            return __exception;
        }

        internal static bool IsRawReason(string text)
            => text?.StartsWith("You were consumed whole by ", StringComparison.Ordinal) == true;

        internal static string Render(string key, Scope scope)
        {
            if (!QuestText.IsChinese || scope == null || !CreatureNoticeText.TryText(key, "ConsumedDeath", out string frame))
                return null;
            var result = frame.StartReplace().SetSubject(scope.Victim).SetObject(scope.Consumer);
            if (key == "Dated")
                result.SetArgument("month", Calendar.GetMonth());
            return result.ToString();
        }

        internal static string Summary(string source)
        {
            var game = The.Game;
            if (game == null || !IsRawReason(source))
                return null;
            if (Current?.Game == game && Current.PlayerVictim && source == game.DeathReason)
                return Render("Player", Current);
            if (!FinalDeaths.TryGetValue(game, out var death) || death.Cause.Raw != game.DeathReason)
                return null;
            return source == death.Cause.Raw || source == death.Cause.Raw.Replace("!", ".") ? death.Cause.Display : null;
        }
    }

    [HarmonyPatch(typeof(CheckpointingSystem), nameof(CheckpointingSystem.ShowDeathMessage))]
    internal static class PlayerDeathPopupPatch
    {
        private static void Prefix(ref string message, bool SayYouDied)
        {
            const string generic = "You die! (good job)";
            var scope = ConsumedDeathContext.Current;
            if (scope?.PlayerVictim == true && (ConsumedDeathContext.IsRawReason(message) || scope.Victim.Count > 1
                && (message == generic || message == FixedNoticePatch.Translate(generic, "PANEL-0600600D-00BB"))))
                message = ConsumedDeathContext.Render("Player", scope) ?? message;
            else if (SayYouDied)
                message = SpecialDeathText.AtDeath(The.Player, message) ?? DamageDeathText.Popup(The.Player, message) ?? message;
        }
    }

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.Die))]
    internal static class PlayerDeathJournalPatch
    {
        private static void Prefix(GameObject __instance, GameObject Killer, string Reason, string ThirdPersonReason,
            out SpecialDeathText.Cause __state)
            => __state = SpecialDeathText.Begin(__instance, Killer, Reason ?? The.Game?.DeathReason, ThirdPersonReason);

        private static Exception Finalizer(SpecialDeathText.Cause __state, Exception __exception)
        {
            SpecialDeathText.End(__state, __exception);
            return __exception;
        }

        private static string Dated(string original, GameObject victim, string reason)
        {
            var scope = ConsumedDeathContext.Current;
            string raw = The.Game?.DeathReason;
            return scope?.Victim == victim && scope.PlayerVictim && ConsumedDeathContext.IsRawReason(scope.Game.DeathReason)
                ? ConsumedDeathContext.Render("Dated", scope) ?? original
                : DamageDeathText.DateBody(SpecialDeathText.AtDeath(victim, raw)) ?? DamageDeathText.Dated(victim, raw)
                    ?? InitialDeathJournalPatch.Render(victim, reason) ?? original;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            int phrase = code.FindIndex(op => op.LoadsConstant("On the "));
            int[] sites = Enumerable.Range(0, code.Count - 11).Where(i => i > phrase && i - phrase < 32
                && code[i].Calls(concat) && code[i + 11].operand is System.Reflection.MethodInfo method
                && method.DeclaringType == typeof(JournalAPI) && method.Name == nameof(JournalAPI.AddAccomplishment)
                && PlaceNameGenerationPatch.Unlabelled(code[i + 1])).ToArray();
            if (phrase >= 0 && sites.Length == 1)
                code.InsertRange(sites[0] + 1, new[] { new CodeInstruction(OpCodes.Ldarg_0),
                    CodeInstruction.LoadArgument(3),
                    CodeInstruction.Call(typeof(PlayerDeathJournalPatch), nameof(Dated)) });
            return code;
        }
    }

    [HarmonyPatch(typeof(XRLGame), nameof(XRLGame.CreateNewGame))]
    internal static class InitialDeathJournalPatch
    {
        private const string Scope = "QudL10n T300-058 DeathJournal initial-quit";
        private const string Key = "On the =day= of =month=, you quit.";

        private sealed class InitialReason
        {
            internal string Value;
        }

        private static readonly ConditionalWeakTable<XRLGame, InitialReason> Reasons = new();

        private static void Postfix(XRLGame __instance)
            => Reasons.GetValue(__instance, _ => new InitialReason()).Value = __instance.DeathReason;

        internal static string Render(GameObject victim, string reason)
        {
            var game = The.Game;
            if (!QuestText.IsChinese || reason != null || !ReferenceEquals(The.Player, victim)
                || game?.DeathReason == null || !Reasons.TryGetValue(game, out var initial)
                || !ReferenceEquals(game.DeathReason, initial.Value)
                || !ScopedStringLoadPatch.TryGet(Scope, Key, out string frame))
                return null;
            return frame.StartReplace().SetArgument("day", Calendar.GetDay()).SetArgument("month", Calendar.GetMonth()).ToString();
        }
    }

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.Destroy))]
    internal static class CompanionDeathNoticePatch
    {
        private static string Notice(string original, GameObject victim, string reason, string thirdPerson, string legacy, string verb)
        {
            var scope = ConsumedDeathContext.Current;
            return scope?.Victim == victim && original.Contains("consumed whole by ")
                ? ConsumedDeathContext.Render("Companion", scope) ?? original
                : DamageDeathText.Companion(victim, reason, thirdPerson, legacy, verb,
                    verb == "died" ? SpecialDeathText.Companion(victim, reason, thirdPerson) : null) ?? original;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var stringify = AccessTools.Method(typeof(object), nameof(ToString), Type.EmptyTypes);
            int title = code.FindIndex(op => op.LoadsConstant("Your companion, "));
            int[] sites = Enumerable.Range(1, code.Count - 2).Where(i => i > title && i - title < 56
                && code[i - 1].opcode == OpCodes.Ldloc_2 && code[i].Calls(stringify)
                && PlaceNameGenerationPatch.Unlabelled(code[i + 1])).ToArray();
            if (title >= 0 && title + 20 < code.Count && sites.Length == 2 && code[title + 15].opcode == OpCodes.Ldloc_0
                && code[title + 20].opcode == OpCodes.Ldloc_1)
                foreach (int index in sites.Reverse())
                    code.InsertRange(index + 1, new[] { new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldarg_1),
                        new CodeInstruction(OpCodes.Ldarg_S, (byte)4), new CodeInstruction(OpCodes.Ldloc_1),
                        new CodeInstruction(OpCodes.Ldloc_0), CodeInstruction.Call(typeof(CompanionDeathNoticePatch), nameof(Notice)) });
            return code;
        }
    }
}
