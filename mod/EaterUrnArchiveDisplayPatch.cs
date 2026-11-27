namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using HarmonyLib;
    using XRL;
    using XRL.World;
    using XRL.World.Parts;
    using XRL.World.Text;
    using XRL.World.Text.Delegates;

    [HarmonyPatch(typeof(EaterUrn), nameof(EaterUrn.HandleEvent), new[] { typeof(GetShortDescriptionEvent) })]
    internal static class EaterUrnArchiveDisplayPatch
    {
        private const string RawInscription = "QudL10nUrnInscriptionRaw";
        private const string ChineseInscription = "QudL10nUrnInscriptionChinese";

        internal static void Remember(EaterUrn urn, string raw, string localized)
        {
            if (urn.ParentObject is GameObject item && !string.IsNullOrEmpty(raw) && !string.IsNullOrEmpty(localized) && raw != localized)
            {
                item.SetStringProperty(ChineseInscription, localized);
                item.SetStringProperty(RawInscription, raw);
            }
        }

        internal static string Present(EaterUrn urn, string raw)
        {
            if (QuestText.IsChinese && !string.IsNullOrEmpty(raw) && urn.ParentObject is GameObject item
                && item.GetStringProperty(RawInscription) == raw
                && item.GetStringProperty(ChineseInscription) is string display && display.Length != 0)
                return display;
            return raw;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var inscription = AccessTools.DeclaredField(typeof(EaterUrn), nameof(EaterUrn.Inscription));
            var append = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(string) });
            var sites = Enumerable.Range(2, code.Count - 2).Where(i => code[i].Calls(append)
                && code[i - 1].LoadsField(inscription) && code[i - 2].IsLdarg(0)).ToArray();
            if (sites.Length == 1)
            {
                int site = sites[0];
                code.Insert(site, CodeInstruction.Call(typeof(EaterUrnArchiveDisplayPatch), nameof(Present)).MoveLabelsFrom(code[site]));
                code.Insert(site - 2, CodeInstruction.LoadArgument(0).MoveLabelsFrom(code[site - 2]));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(EaterUrn), nameof(EaterUrn.GenerateUrn))]
    internal static class UrnGenerationArchivePatch
    {
        private const string FinalizerKey = "=engraving|urn=";
        private const string Separation = "\n\n\n";
        [ThreadStatic] private static Capture active;

        private sealed class Capture
        {
            internal bool Reading;
            internal string Sentence;
            internal int SentenceCount;
            internal string Engraving;
            internal bool StockFinalizer;
        }

        internal static bool UseRawBinding => active?.Reading == true;

        private static void Prefix(out Capture __state)
        {
            __state = active;
            active = QuestText.IsChinese ? new Capture() : null;
        }

        private static void Finalizer(Capture __state) => active = __state;

        internal static void ObserveSentence(string sentence)
        {
            if (active?.Reading == true)
            {
                active.SentenceCount++;
                active.Sentence = sentence;
            }
        }

        private static ReplaceBuilder BeginEngraving(ReplaceBuilder builder)
        {
            if (active != null)
                active.Reading = true;
            return builder;
        }

        private static string ObserveEngraving(string engraving)
        {
            if (active != null)
            {
                active.Reading = false;
                active.Engraving = engraving;
            }
            return engraving;
        }

        private static ReplaceBuilder ObserveFormat(ReplaceBuilder builder)
        {
            if (active?.Engraving != null)
            {
                var core = (ReplaceBuilder.Core)builder;
                active.StockFinalizer = core.Target.Equals(FinalizerKey)
                    && core.TryGetArgument("engraving", out object value) && Equals(value, active.Engraving);
            }
            return builder;
        }

        private static void Postfix(EaterUrn __instance, string __result)
        {
            var capture = active;
            if (capture?.StockFinalizer != true || capture.SentenceCount != 1
                || string.IsNullOrEmpty(capture.Sentence) || capture.Engraving.Contains("{{")
                || !MarkovBook.CorpusData.TryGetValue(MarkovTitleText.CorpusFile, out var corpus))
                return;

            string engraving = capture.Engraving.TrimEnd('\n');
            string nameLine = Separation + __instance.MemorializedName + Separation;
            string quote = "「" + capture.Sentence + "」";
            if (!engraving.EndsWith(nameLine + quote, StringComparison.Ordinal))
                quote = "\"" + capture.Sentence + "\"";
            string suffix = nameLine + quote;
            if (!engraving.EndsWith(suffix, StringComparison.Ordinal))
                return;

            string name = HistoricRegionNamePatch.Name(__instance.MemorializedName);
            string sentence = MarkovSentenceText.Present(corpus, capture.Sentence + " ").TrimEnd(' ');
            if (name == __instance.MemorializedName && sentence == capture.Sentence)
                return;

            string display = engraving[..^suffix.Length] + Separation + name + Separation
                + "「" + sentence + "」\n〔第2轮〕" + capture.Engraving[engraving.Length..];
            string formatted = FinalizerKey.StartReplace().SetArgument("engraving", display, Silent: true).ToString();
            EaterUrnArchiveDisplayPatch.Remember(__instance, __result, formatted);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var bind = AccessTools.DeclaredMethod(typeof(EaterUrn), "WithVariables", new[] { typeof(ReplaceBuilder) });
            var sites = Enumerable.Range(0, code.Count).Where(i => code[i].Calls(bind)).ToArray();
            if (sites.Length != 2 || sites.Any(i => code[i].labels.Count != 0 || code[i].blocks.Count != 0))
                return code;

            code.Insert(sites[1], CodeInstruction.Call(typeof(UrnGenerationArchivePatch), nameof(ObserveFormat)));
            code.Insert(sites[0] + 1, CodeInstruction.Call(typeof(UrnGenerationArchivePatch), nameof(ObserveEngraving)));
            code.Insert(sites[0], CodeInstruction.Call(typeof(UrnGenerationArchivePatch), nameof(BeginEngraving)));
            return code;
        }
    }

    [HarmonyPatch(typeof(VariableReplacers), nameof(VariableReplacers.ShortMarkov))]
    internal static class UrnShortMarkovCapturePatch
    {
        private static void Postfix(string __result) => UrnGenerationArchivePatch.ObserveSentence(__result);
    }
}
