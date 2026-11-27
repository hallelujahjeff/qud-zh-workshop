namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using HarmonyLib;
    using XRL.Language;
    using XRL.World.Capabilities;

    [HarmonyPatch(typeof(PsychicGlimmer), nameof(PsychicGlimmer.Update))]
    internal static class PsychicGlimmerDisplayPatch
    {
        private const string Scope = "QudL10n.LOC-001255";
        private const string Sensed = "You had the feeling of being watched, and learned that there's a sight older than sight.";
        private const string CosmicTruth = "You learned a cosmic truth, early among truths, about the locality of space and time as you knew them and an aether vaster than both.";
        private const string MortalFriends = " befriended the Seekers of the Sightless Way and learned there's a sight older than sight.";
        private const string PsychicPond = " thought was the psychic sea was only a pond.";

        private static string Popup(string prefix, string reflexive, string suffix)
            => (QuestText.IsChinese ? CharacterSheetText.Frame(Scope, prefix + "=reflexive=" + suffix, ("reflexive", reflexive)) : null)
                ?? string.Concat(prefix, reflexive, suffix);

        private static string Accomplishment(string source)
            => QuestText.IsChinese ? Strings._S(Scope, source) : source;

        private static string Mural(string[] parts)
            => (QuestText.IsChinese && parts.Length == 5 ? CharacterSheetText.Frame(Scope,
                "In the month of =month= of =year=" + parts[4].Replace("=name=", "=historyName="),
                ("month", parts[1]), ("year", parts[3]), ("historyName", "=name=")) : null)
                ?? string.Concat(parts);

        private static string Gospel(string[] parts)
        {
            if (!QuestText.IsChinese || parts.Length != 5)
                return string.Concat(parts);

            string pronoun = parts[4] == MortalFriends ? "subjective" : "possessive";
            string frame = parts[0] + "=terrain=" + parts[2].Replace("=name=", "=historyName=") + "=" + pronoun + "=" + parts[4];
            return CharacterSheetText.Frame(Scope, frame, ("terrain", parts[1]), ("historyName", "=name="), (pronoun, parts[3]))
                ?? string.Concat(parts);
        }

        [HarmonyPriority(Priority.Last)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var three = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var array = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var frames = new[]
            {
                (" from these seeing eyes, if there are new kinds of darknesses to befriend, you know nothing of them.}}", three, nameof(Popup)),
                (". For now.}}", three, nameof(Popup)),
                (" from extradimensional watchers. For now.}}", three, nameof(Popup)),
                (", =name= was gifted with a divine sight older than sight.", array, nameof(Mural)),
                (", =name= saw the psychic aether for what it was and became an extradimensional being of note.", array, nameof(Mural)),
                (MortalFriends, array, nameof(Gospel)),
                (PsychicPond, array, nameof(Gospel)),
            };
            var replacements = new Dictionary<int, MethodInfo>();
            foreach (var (suffix, concat, renderer) in frames)
            {
                int anchor = code.FindIndex(op => op.LoadsConstant(suffix));
                if (anchor < 0 || code.Count(op => op.LoadsConstant(suffix)) != 1)
                    return code;
                int join = anchor + (concat == array ? 2 : 1);
                if (join >= code.Count || (concat == array && code[anchor + 1].opcode != OpCodes.Stelem_Ref)
                    || !code[join].Calls(concat) || replacements.ContainsKey(join))
                    return code;
                replacements.Add(join, AccessTools.DeclaredMethod(typeof(PsychicGlimmerDisplayPatch), renderer));
            }
            int mortalRecord = code.FindIndex(op => op.LoadsConstant(Sensed));
            int cosmicRecord = code.FindIndex(op => op.LoadsConstant(CosmicTruth));
            if (mortalRecord < 0 || cosmicRecord <= mortalRecord || code.Count(op => op.LoadsConstant(Sensed)) != 1
                || code.Count(op => op.LoadsConstant(CosmicTruth)) != 1)
                return code;
            foreach (var change in replacements)
                code[change.Key].operand = change.Value;
            code.Insert(cosmicRecord + 1, CodeInstruction.Call(typeof(PsychicGlimmerDisplayPatch), nameof(Accomplishment)));
            code.Insert(mortalRecord + 1, CodeInstruction.Call(typeof(PsychicGlimmerDisplayPatch), nameof(Accomplishment)));
            return code;
        }
    }
}
