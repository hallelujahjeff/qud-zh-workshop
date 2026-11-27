namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using HarmonyLib;
    using HistoryKit;
    using Qud.API;
    using XRL;
    using XRL.Language;
    using XRL.World;
    using XRL.World.Effects;
    using XRL.World.Parts;
    using XRL.World.Quests;
    using XRL.World.Text.Delegates;

    [HarmonyPatch]
    internal static class ArchiveJournalDisplayPatch
    {
        private const string DreamScope = "QudL10n.LOC-001903";
        private const string AnimationScope = "QudL10n.LOC-002723";
        private const string ClamScope = "QudL10n.LOC-002917";
        private const string LandingScope = "QudL10n.LOC-001546";
        private const string DreamMuralTail = " plans to return to it!";
        private const string DreamGospelTail = " but was instead the Moon King =name=. <spice.commonPhrases.fromThenOn.!random.capitalize>, <entity.subjectPronoun> always kept some moondust on <entity.possessivePronoun> person.";
        private const string AnimateMuralTail = ". Many of the local denizens declared it a miracle. Some weren't so sure.";
        private const string AnimateGospelTail = ". Many of the local denizens declared it a miracle.";
        private const string ClamGospelTail = " sat at the conjunction of leylines and befriended three hundred clams.";
        private const string ClamText = "While dimensionally lost, you discovered a passageway to the pocket dimension Tzimtzlum and traveled there.";
        private const string ClamMuralSource = "Via the power of an imaginative mind at cosmological scales, =name= created the pocket dimension Tzimtzlum and traveled there, immanentizing it for all astral wanderers.";
        private const string LandingText = "You found a new home for a young people.";
        private const string LandingMural = "Inwith Maqqom Yd, =name= created a new people from lilypads and coral-stuff, and sent them to live throughout wider Qud.";
        private const string LandingGospelPrefix = "Acting against labor laws restricting the rights of newly sentient beings, =name= trekked to the reef-skirted pad of the Hydropon and led the plant people there to their new home, ";

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(DeepDream), nameof(DeepDream.Crungle));
            yield return AccessTools.DeclaredMethod(typeof(AnimatorSpray), nameof(AnimatorSpray.HandleEvent), new[] { typeof(InventoryActionEvent) });
            yield return AccessTools.DeclaredMethod(typeof(GiantClamProperties), "TeleportToClamWorld");
            yield return AccessTools.DeclaredMethod(typeof(LandingPadsSystem), nameof(LandingPadsSystem.Finish));
        }

        internal static string History(string scope, string key, params (string Name, string Value)[] arguments)
        {
            if (!Strings.TryGetString(scope, key, out string localized) || string.IsNullOrEmpty(localized))
                return null;
            // JournalAPI expands the historical name, pronouns and spice using its original history state.
            var builder = localized.StartReplace().Explicit().Cull(false);
            foreach (var (name, value) in arguments)
                builder.SetArgument(name, NativeParameterReplacers.StripRoundMarks(value), Silent: true);
            return builder.SetArgument("historyName", "=name=", Silent: true).ToString();
        }

        private static string DreamMural(string[] parts, DeepDream dream)
            => (QuestText.IsChinese && parts.Length == 7 && dream.Target != null ? History(DreamScope,
                parts[0].Replace("=name=", "=historyName=") + "=firstPossessive=" + parts[2] + "=blueprintName=" + parts[4] + "=secondPossessive=" + parts[6],
                ("firstPossessive", parts[1]), ("blueprintName", GeneratedBlueprintText.Name(dream.Target.Blueprint, parts[3])),
                ("secondPossessive", parts[5])) : null) ?? string.Concat(parts);

        private static string DreamGospel(string[] parts, DeepDream dream)
            => (QuestText.IsChinese && parts.Length == 7 && dream.Target != null ? History(DreamScope,
                parts[0] + "=firstTargetName=" + parts[2] + "=blueprintName=" + parts[4] + "=secondTargetName="
                + parts[6].Replace("=name=", "=historyName="),
                ("firstTargetName", GeneratedBlueprintText.Name(dream.Target.Blueprint, parts[1])),
                ("blueprintName", GeneratedBlueprintText.Name(dream.Target.Blueprint, parts[3])),
                ("secondTargetName", GeneratedBlueprintText.Name(dream.Target.Blueprint, parts[5]))) : null) ?? string.Concat(parts);

        private static string AnimationText(string prefix, string target, string suffix)
            => (QuestText.IsChinese ? CharacterSheetText.Frame(AnimationScope, prefix + "=objectName=" + suffix, ("objectName", target)) : null)
                ?? string.Concat(prefix, target, suffix);

        internal static string AnimationTrait(string query, Random random)
        {
            const string prefix = "<spice.elements.";
            const string suffix = ".babeTrait.!random>";
            if (!QuestText.IsChinese || !query.StartsWith(prefix, StringComparison.Ordinal) || !query.EndsWith(suffix, StringComparison.Ordinal)
                || query.Length <= prefix.Length + suffix.Length)
                return HistoricStringExpander.ExpandString(query, random);
            string domain = query.Substring(prefix.Length, query.Length - prefix.Length - suffix.Length);
            if (HistoricSpice.root?["nativeTemplateReview"]?["elements"]?[domain]?["babeTrait"] == null)
                return HistoricStringExpander.ExpandString(query, random);
            var previous = ScopedSpiceDrawPatch.Annal;
            var draws = new SpiceDraws();
            ScopedSpiceDrawPatch.Annal = draws;
            try
            {
                string original = HistoricStringExpander.ExpandString(query, random);
                if (!draws.Recorded)
                    return original;
                var replay = draws.BeginReplay();
                var context = new SpiceContext { History = new History(0, replay) };
                string shown = ("=spice:nativeTemplateReview.elements." + domain + ".babeTrait.!random=")
                    .StartReplace().ForceThirdPerson().SetArgument("spice", context, Silent: true).ToString();
                return draws.ReplayedExactly && !string.IsNullOrWhiteSpace(shown) && !shown.Contains("<undefined") && !shown.Contains("=spice:")
                    ? shown : original;
            }
            finally
            {
                ScopedSpiceDrawPatch.Annal = previous;
            }
        }

        private static string AnimationHistory(string[] parts)
            => (QuestText.IsChinese && parts.Length == 11 ? History(AnimationScope,
                parts[0] + "=place=" + parts[2].Replace("=name=", "=historyName=") + "=objectName=" + parts[4]
                + "=imbuedPronoun=" + parts[6] + "=arrangedPronoun=" + parts[8] + "=trait=" + parts[10],
                ("place", parts[1]), ("objectName", parts[3]), ("imbuedPronoun", parts[5]), ("arrangedPronoun", parts[7]), ("trait", parts[9])) : null)
                ?? string.Concat(parts);

        private static string ClamFixed(string source)
            => (QuestText.IsChinese ? History(ClamScope, source.Replace("=name=", "=historyName=")) : null) ?? source;

        private static string ClamGospel(string prefix, string subjective, string suffix)
            => (QuestText.IsChinese ? History(ClamScope, prefix.Replace("=name=", "=historyName=") + "=subjective=" + suffix,
                ("subjective", subjective)) : null) ?? string.Concat(prefix, subjective, suffix);

        private static string LandingFixed(string source)
            => (QuestText.IsChinese ? History(LandingScope, source.Replace("=name=", "=historyName=")) : null) ?? source;

        private static string LandingGospel(string prefix, string zone, string suffix)
            => (QuestText.IsChinese ? History(LandingScope, prefix.Replace("=name=", "=historyName=") + "=zoneName=" + suffix,
                ("zoneName", zone ?? "")) : null) ?? string.Concat(prefix, zone, suffix);

        [HarmonyPriority(Priority.Last)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var journal = AccessTools.DeclaredMethod(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment));
            int write = code.FindIndex(op => op.Calls(journal));
            if (write < 0 || code.Count(op => op.Calls(journal)) != 1)
                return code;

            bool dream = original.DeclaringType == typeof(DeepDream);
            bool landing = original.DeclaringType == typeof(LandingPadsSystem);
            var array = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var triple = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var sites = dream
                ? new[] { (DreamMuralTail, array, nameof(DreamMural)), (DreamGospelTail, array, nameof(DreamGospel)) }
                : original.DeclaringType == typeof(AnimatorSpray)
                    ? new[] { (" with life. Why?", triple, nameof(AnimationText)), (AnimateMuralTail, array, nameof(AnimationHistory)),
                        (AnimateGospelTail, array, nameof(AnimationHistory)) }
                    : landing
                        ? new[] { (".", triple, nameof(LandingGospel)), (LandingText, (MethodInfo)null, nameof(LandingFixed)),
                            (LandingMural, (MethodInfo)null, nameof(LandingFixed)) }
                        : new[] { (ClamGospelTail, triple, nameof(ClamGospel)), (ClamText, (MethodInfo)null, nameof(ClamFixed)),
                            (ClamMuralSource, (MethodInfo)null, nameof(ClamFixed)) };
            var edits = new List<(int Index, MethodInfo Site, MethodInfo Renderer)>();
            foreach (var (literal, concat, renderer) in sites)
            {
                int anchor = code.FindIndex(op => op.LoadsConstant(literal));
                if (anchor < 0 || code.Count(op => op.LoadsConstant(literal)) != 1)
                    return code;
                int index = anchor + (concat == array ? 2 : 1);
                if (index >= write || !PlaceNameGenerationPatch.Unlabelled(code[index])
                    || (concat == array && code[anchor + 1].opcode != OpCodes.Stelem_Ref)
                    || (landing && concat == triple && (anchor < 2 || !code[anchor - 2].LoadsConstant(LandingGospelPrefix)))
                    || (concat != null && !code[index].Calls(concat)))
                    return code;
                edits.Add((index, concat, AccessTools.DeclaredMethod(typeof(ArchiveJournalDisplayPatch), renderer)));
            }
            if (original.DeclaringType == typeof(AnimatorSpray))
            {
                var expand = AccessTools.DeclaredMethod(typeof(HistoricStringExpander), nameof(HistoricStringExpander.ExpandString),
                    new[] { typeof(string), typeof(Random) });
                int[] traits = Enumerable.Range(0, write).Where(i => code[i].Calls(expand)).ToArray();
                if (traits.Length != 2 || traits.Any(i => i < 3 || code[i - 1].opcode != OpCodes.Ldnull
                    || !code[i - 3].LoadsConstant(".babeTrait.!random>")))
                    return code;
                foreach (int trait in traits)
                    edits.Add((trait, expand, AccessTools.DeclaredMethod(typeof(ArchiveJournalDisplayPatch), nameof(AnimationTrait))));
            }
            foreach (var (index, concat, renderer) in edits.OrderByDescending(site => site.Index))
            {
                if (concat == null)
                    code.Insert(index, new CodeInstruction(OpCodes.Call, renderer));
                else
                {
                    code[index].operand = renderer;
                    if (dream)
                        code.Insert(index, CodeInstruction.LoadArgument(0));
                }
            }
            return code;
        }
    }
}
