namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Security.Cryptography;
    using System.Text;
    using HarmonyLib;
    using HistoryKit;
    using Qud.API;
    using Qud.UI;
    using XRL;
    using XRL.Language;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Parts;
    using XRL.World.Quests.GolemQuest;
    using XRL.World.Text;
    using XRL.World.Text.Attributes;
    using XRL.World.Text.Delegates;
    using Strings = XRL.Language.Strings;

    [HasModSensitiveStaticCache]
    internal static class MarkovSentenceText
    {
        private static SentenceGraph graph;

        [ModSensitiveCacheInit]
        internal static void Reset() => graph = null;

        private sealed class SentenceGraph
        {
            private readonly Dictionary<(string, string), List<string>> paths = new();
            private readonly string[][] rows;
            private readonly int limit;

            internal SentenceGraph(string[][] source, int steps)
            {
                rows = source;
                limit = steps;
                foreach (var words in source)
                {
                    (string, string) state = default;
                    foreach (string word in words)
                    {
                        Add(state, word);
                        state = (state.Item2, word);
                    }
                    Add(state, null);
                }
            }

            private void Add((string, string) state, string word)
            {
                if (!paths.TryGetValue(state, out var available))
                    paths.Add(state, available = new List<string>());
                available.Add(word);
            }

            internal string Walk(byte[] seed, int maxWords)
            {
                using var sha = SHA256.Create();
                var result = new StringBuilder();
                (string, string) state = default;
                for (int step = 0; step <= limit && paths.TryGetValue(state, out var available); step++)
                {
                    if (maxWords > 0 && step == maxWords)
                        return result.ToString();
                    if (step == limit)
                    {
                        if (available.Contains(null) && result.Length > 0)
                            return result.ToString();
                        break;
                    }
                    string word = available[MarkovTitleText.Pick(sha, seed, step, available.Count)];
                    if (word == null)
                        return result.ToString();
                    result.Append(word);
                    state = (state.Item2, word);
                }
                var fallback = rows[MarkovTitleText.Pick(sha, seed, -1, rows.Length)];
                return string.Concat(maxWords > 0 ? fallback.Take(maxWords) : fallback);
            }
        }

        private static SentenceGraph Load()
        {
            if (!int.TryParse(MarkovTitleText.Text("SentenceRows"), out int count) || count != 189
                || !int.TryParse(MarkovTitleText.Text("SentenceSteps"), out int steps))
                return null;
            var rows = Enumerable.Range(0, count).Select(index => MarkovTitleText.Text("Sentence:" + index)?.Split('|')).ToArray();
            return rows.Any(row => row == null) ? null : new SentenceGraph(rows, steps);
        }

        internal static string Present(MarkovChainData corpus, string raw)
            => PresentLimited(corpus, raw, 0);

        internal static string PresentLimited(MarkovChainData corpus, string raw, int maxWords)
        {
            if (!QuestText.IsChinese || string.IsNullOrWhiteSpace(raw) || !MarkovTitleText.Reviewed(corpus, out string digest)
                || MarkovTitleText.Text("Revision") is not string revision || (graph ??= Load()) == null)
                return raw;
            string clue = null;
            if (MarkovTitleClues.HasClue(raw))
            {
                clue = MarkovTitleClues.Present(raw.TrimEnd().Replace(",", "").Replace(".", ""));
                if (clue == null)
                    return raw;
            }
            string text = graph.Walk(MarkovTitleText.Seed(raw, digest, revision, title: false), maxWords);
            string names = MarkovTitleText.Names(raw);
            if (names.Length > 0)
                text = "（" + names + "）" + text;
            return clue == null ? text : text + "\n" + clue;
        }

        internal static string Excerpt(MarkovBook book)
        {
            string raw = book.Sentence;
            if (!QuestText.IsChinese || string.IsNullOrEmpty(raw) || string.IsNullOrEmpty(book.BookCorpus)
                || !MarkovBook.CorpusData.TryGetValue(book.BookCorpus, out var data))
                return raw;
            return Present(data, raw + " ").TrimEnd(' ');
        }

        internal static string Paragraph(MarkovChainData corpus, out string raw)
        {
            var sentences = new List<string>();
            raw = MarkovParagraphCapturePatch.Generate(corpus, sentences);
            return raw == string.Concat(sentences) + "\n\n"
                ? string.Concat(sentences.Select(text => Present(corpus, text))) + "\n\n"
                : raw;
        }
    }

    [HasVariableReplacer(Lang = "zh")]
    public static class MarkovConversationText
    {
        internal const string ReviewedDream = "QudZh.Markov.ReviewedDream";
        internal const string ReviewedDreamParagraph = "QudZh.Markov.ReviewedDreamParagraph";
        internal const string ReviewedSeedLimit = "QudZh.Markov.ReviewedSeedLimit";
        private const string VoiceScope = "HallelujahJeff.QudZh.MarkovVoice";
        private const char Boundary = '\u0001';
        private const string ClauseEnds = "，、；。！？";

        [VariablePostProcessor(new[] { "reviewZhMarkov" })]
        public static void PresentSeededSentence(VariableContext context)
        {
            var corpus = MarkovBook.CorpusData[MarkovTitleText.CorpusFile];
            context.Value.Rebase(MarkovSentenceText.PresentLimited(corpus, context.Value.ToString(),
                context.GetState(ReviewedSeedLimit, 0)));
        }

        [VariableReplacer(new[] { "reviewZhMarkov" })]
        public static void Speech(VariableContext context)
        {
            string mode = context.GetParameter(0);
            if (mode == "paragraph")
            {
                MarkovBook.EnsureCorpusLoaded(MarkovTitleText.CorpusFile);
                var data = MarkovBook.CorpusData[MarkovTitleText.CorpusFile];
                context.Value.Rebase(MarkovTitleText.Reviewed(data, out _)
                    ? MarkovSentenceText.Paragraph(data, out _)
                    : MarkovChain.GenerateParagraph(data));
                return;
            }

            string raw = GameText.GenerateMarkovMessageSentence();
            context.Value.Rebase(raw);
            var corpus = MarkovBook.CorpusData[MarkovTitleText.CorpusFile];
            string display = MarkovSentenceText.Present(corpus, raw);
            if (mode is "corvid" or "waterbird")
                display = Voice(context, raw, display, mode);
            context.Value.Rebase(display);
        }

        internal static bool TryPresentDreamspeak(VariableContext context, GameObject speaker)
        {
            if (!context.GetState(ReviewedDream, false) || !MarkovBook.CorpusData.TryGetValue(MarkovTitleText.CorpusFile, out var corpus))
                return false;
            string raw = context.Value.ToString();
            string display = context.GetState<string>(ReviewedDreamParagraph, null) ?? MarkovSentenceText.Present(corpus, raw);
            if (display == raw)
                return false;
            if (speaker.GetPrimaryFaction() == "Birds")
                display = Voice(context, raw, display, speaker.GetTag("Species") == "flamingo" ? "waterbird" : "corvid");
            else if (speaker.Brain?.Aquatic == true)
                display = Voice(context, raw, display, "fish");
            context.Value.Rebase(display);
            PostProcessors.Color(context, "c");
            return true;
        }

        private static string Voice(VariableContext context, string raw, string display, string mode)
        {
            if (display == raw || raw.IndexOf(Boundary) >= 0)
            {
                if (mode == "corvid")
                    PostProcessors.Corvid(context);
                else if (mode == "fish")
                    PostProcessors.Fish(context);
                else
                    PostProcessors.WaterBird(context);
                return context.Value.ToString();
            }

            // The stock insertion loop skips its inserted text. Internal markers record its exact source positions.
            var cries = new List<string>();
            PostProcessors.RNGWordInsert(context, () =>
            {
                string pool = mode == "fish" && HistoricSpice.root?["nativeTemplateReview"]?["textFilters"]?["fish"] != null
                    ? "nativeTemplateReview.textFilters." : "textFilters.";
                string cry = HistoricStringExpander.Expand("spice." + pool + mode + ".!random");
                cries.Add(Strings._S(VoiceScope, cry));
                return Boundary.ToString();
            });
            if (cries.Count == 0)
                return display;

            var positions = new List<int>(cries.Count);
            for (int index = 0; index < context.Value.Length; index++)
                if (context.Value[index] == Boundary)
                    positions.Add(index - 1 - 2 * positions.Count);
            int bodyLength = display.IndexOf('\n');
            if (bodyLength < 0)
                bodyLength = display.Length;
            var result = new StringBuilder(display);
            for (int index = cries.Count - 1; index >= 0; index--)
            {
                int offset = positions.Count == cries.Count
                    ? Math.Min(bodyLength, (int)((long)positions[index] * bodyLength / Math.Max(1, raw.Length)))
                    : bodyLength;
                while (offset < bodyLength && ClauseEnds.IndexOf(display[offset++]) < 0)
                {
                }
                result.Insert(offset, cries[index]);
            }
            return result.ToString();
        }
    }

    [HarmonyPatch(typeof(GolemIncantationSelection), nameof(GolemIncantationSelection.CreateAccomplishments))]
    internal static class MarkovIncantationText
    {
        private const string Prefix = "HallelujahJeff.QudZh.Incantation.";
        private const string ModifierScope = "HallelujahJeff.QudZh.Incantation Modifier";
        [ThreadStatic] private static (MuralCategory Category, string Source, string Display)? pending;

        private static string Key(JournalAccomplishment entry)
            => Prefix + entry.Time + ":" + (int)entry.MuralCategory + ":" + entry.Text;

        private static bool HasIncantationShape(JournalAccomplishment entry)
            => entry.Category == "general" && entry.MuralWeight == MuralWeight.Nil && string.IsNullOrEmpty(entry.ID)
                && !string.IsNullOrEmpty(entry.Text);

        internal static string Present(JournalAccomplishment entry)
        {
            var state = The.Game?.StringGameState;
            return QuestText.IsChinese && HasIncantationShape(entry) && state != null
                && state.TryGetValue(Key(entry), out string text) ? text : entry.Text;
        }

        internal static void Remember(JournalAccomplishment entry)
        {
            if (pending is not { } item || entry.MuralCategory != item.Category || !HasIncantationShape(entry))
                return;
            pending = null;
            string source = item.Source.TrimEnd();
            string lower = source.InitLower();
            int index = entry.Text.IndexOf(source, StringComparison.Ordinal);
            if (index < 0)
                index = entry.Text.IndexOf(lower, StringComparison.Ordinal);
            if (index < 0)
                return;
            string lead = entry.Text[..index];
            foreach (string prefix in new[] { "While on fire, ", "While frozen solid, " })
            {
                if (lead.StartsWith(prefix, StringComparison.Ordinal))
                {
                    lead = Strings._S(ModifierScope, prefix) + lead[prefix.Length..];
                    break;
                }
            }
            string display = lead + item.Display.TrimEnd() + entry.Text[(index + source.Length)..].TrimEnd();
            The.Game?.StringGameState?.TryAdd(Key(entry), display + JournalRecordText.Mark);
        }

        internal static string RenderLovesick(ReplaceBuilder builder)
        {
            const string raw = "=spice:lovesick.!random=";
            if (pending is not { } item || !Strings.TryGetString(ModifierScope, raw, out string frame)
                || !((ReplaceBuilder.Core)builder).TryGetArgument("lover", out object lover))
                return builder.ToString();
            var previous = ScopedSpiceDrawPatch.Annal;
            var trace = new SpiceDraws();
            ScopedSpiceDrawPatch.Annal = trace;
            try
            {
                string original = builder.ToString();
                if (!trace.Recorded)
                    return original;
                trace.BeginReplay();
                string display = frame.StartReplace().SetSubject(The.Player)
                    .SetArgument("lover", lover).SetArgument("text", item.Display.TrimEnd()).ToString();
                if (!string.IsNullOrEmpty(display) && !display.Contains("<undefined") && !display.Contains("=spice:"))
                    pending = (item.Category, original, display);
                return original;
            }
            finally
            {
                ScopedSpiceDrawPatch.Annal = previous;
            }
        }

        private static void Add(string text, string muralText, string gospelText, string aggregateWith,
            string category, MuralCategory muralCategory, MuralWeight muralWeight, string secretId, long time, bool revealed)
        {
            var previous = pending;
            pending = null;
            try
            {
                if (QuestText.IsChinese && !string.IsNullOrWhiteSpace(text)
                    && MarkovBook.CorpusData.TryGetValue(MarkovTitleText.CorpusFile, out var corpus))
                {
                    string display = MarkovSentenceText.Present(corpus, text);
                    if (display != text)
                        pending = (muralCategory, text, display);
                }
                JournalAPI.AddAccomplishment(text, muralText, gospelText, aggregateWith, category,
                    muralCategory, muralWeight, secretId, time, revealed);
            }
            finally
            {
                pending = previous;
            }
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var original = AccessTools.Method(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment));
            var generate = AccessTools.Method(typeof(GameText), nameof(GameText.GenerateMarkovMessageSentence));
            var targets = code.Where(op => op.Calls(original)).ToArray();
            if (targets.Length == 1 && code.Count(op => op.Calls(generate)) == 1)
                targets[0].operand = AccessTools.Method(typeof(MarkovIncantationText), nameof(Add));
            return code;
        }
    }

    [HarmonyPatch(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment))]
    internal static class IncantationRecordPatch
    {
        private static void Added(IBaseJournalEntry entry)
        {
            if (entry is JournalAccomplishment accomplishment)
                MarkovIncantationText.Remember(accomplishment);
            JournalAPI.AddedNote(entry);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var note = AccessTools.Method(typeof(JournalAPI), nameof(JournalAPI.AddedNote));
            var notes = code.Where(instruction => instruction.Calls(note)).ToArray();
            if (notes.Length == 1)
                notes[0].operand = AccessTools.Method(typeof(IncantationRecordPatch), nameof(Added));

            int frame = code.FindIndex(instruction => instruction.LoadsConstant("JournalAPI Accomplishment Modifier Lovesick"));
            int next = code.FindIndex(frame + 1, instruction => instruction.LoadsConstant("JournalAPI Accomplishment Modifier Aflame"));
            var render = AccessTools.Method(typeof(object), nameof(ToString), Type.EmptyTypes);
            if (frame >= 0 && next > frame)
            {
                var formats = code.Skip(frame + 1).Take(next - frame - 1).Where(instruction => instruction.Calls(render)).ToArray();
                if (formats.Length == 1)
                {
                    formats[0].opcode = OpCodes.Call;
                    formats[0].operand = AccessTools.Method(typeof(MarkovIncantationText), nameof(MarkovIncantationText.RenderLovesick));
                }
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(GolemIncantationSelection), nameof(GolemIncantationSelection.GetNameFor))]
    internal static class IncantationMaterialNamePatch
    {
        private static void Postfix(JournalAccomplishment Material, ref string __result)
        {
            if (Material != null && __result == Material.Text)
                __result = MarkovIncantationText.Present(Material);
        }
    }

    [HarmonyPatch]
    internal static class IncantationJournalPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(IBaseJournalEntry), nameof(IBaseJournalEntry.GetShortText));
            yield return AccessTools.Method(typeof(IBaseJournalEntry), nameof(IBaseJournalEntry.GetDisplayText));
        }

        private static void Postfix(IBaseJournalEntry __instance, ref string __result)
        {
            if (__instance is not JournalAccomplishment entry || string.IsNullOrEmpty(entry.Text))
                return;
            string display = MarkovIncantationText.Present(entry);
            if (display != entry.Text && __result?.StartsWith(entry.Text, StringComparison.Ordinal) == true)
                __result = display + __result[entry.Text.Length..];
        }
    }

    [HarmonyPatch(typeof(DescriptionBuilder), nameof(DescriptionBuilder.ToString))]
    internal static class MarkovInventoryNamePatch
    {
        private static void Postfix(DescriptionBuilder __instance, ref string __result)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(__instance.PrimaryBase)
                || __instance.Object?.Render?.DisplayName != __instance.PrimaryBase)
                return;
            string original = __instance.PrimaryBase;
            string title = MarkovTitleText.BookName(__instance.Object, original);
            if (title == original)
                return;
            int index = __result.IndexOf(original, StringComparison.Ordinal);
            if (index >= 0)
                __result = __result[..index] + title + "〔第2轮〕" + __result[(index + original.Length)..];
        }
    }

    [HarmonyPatch(typeof(MarkovBook), nameof(MarkovBook.HandleEvent), new[] { typeof(InventoryActionEvent) })]
    internal static class MarkovReadDisplayPatch
    {
        internal static string Title(MarkovBook book) => MarkovTitleText.BookName(book.ParentObject, book.Title);

        private static string Citation(MarkovBook book)
        {
            string display = Title(book);
            if (display == book.Title || !display.StartsWith("《", StringComparison.Ordinal))
                return display;
            int close = display.IndexOf('》');
            if (close <= 1)
                return display;
            string name = display[1..close];
            string decoration = display[(close + 1)..].TrimStart('，', ' ');
            return decoration.Length == 0 ? name : name + "（" + decoration + "）";
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var title = AccessTools.Field(typeof(MarkovBook), nameof(MarkovBook.Title));
            var sentence = AccessTools.Field(typeof(MarkovBook), nameof(MarkovBook.Sentence));
            var titles = code.Where(instruction => instruction.LoadsField(title)).ToArray();
            var excerpts = code.Where((instruction, index) => instruction.LoadsField(sentence) && index >= 2
                && code[index - 2].LoadsConstant("sentence") && code[index - 1].IsLdarg(0)).ToArray();
            if (titles.Length != 4 || excerpts.Length != 1)
                return code;
            foreach (var boundary in titles)
            {
                boundary.opcode = OpCodes.Call;
                boundary.operand = AccessTools.Method(typeof(MarkovReadDisplayPatch), nameof(Citation));
            }
            excerpts[0].opcode = OpCodes.Call;
            excerpts[0].operand = AccessTools.Method(typeof(MarkovSentenceText), nameof(MarkovSentenceText.Excerpt));
            return code;
        }
    }

    [HarmonyPatch]
    internal static class MarkovModernHeadingPatch
    {
        private static MethodBase TargetMethod() => AccessTools.AsyncMoveNext(AccessTools.Method(
            typeof(BookScreen), "showScreen", new[] { typeof(MarkovBook), typeof(string), typeof(Action<int>), typeof(Action<int>) }));

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var title = AccessTools.Field(typeof(MarkovBook), nameof(MarkovBook.Title));
            var headings = code.Where(instruction => instruction.LoadsField(title)).ToArray();
            if (headings.Length == 1)
            {
                headings[0].opcode = OpCodes.Call;
                headings[0].operand = AccessTools.Method(typeof(MarkovReadDisplayPatch), nameof(MarkovReadDisplayPatch.Title));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(MarkovBook), nameof(MarkovBook.GenerateFormattedPage))]
    internal static class MarkovPageDisplayPatch
    {
        [ThreadStatic] private static PageCapture active;

        private sealed class PageCapture
        {
            internal GameObject Owner;
            internal readonly StringBuilder Raw = new();
            internal readonly StringBuilder Display = new();
            internal string Note;
            internal string DisplayNote;
        }

        private static void Prefix(MarkovBook __instance, out PageCapture __state)
        {
            __state = active;
            active = QuestText.IsChinese ? new PageCapture { Owner = __instance.ParentObject } : null;
        }

        private static void Finalizer(PageCapture __state) => active = __state;

        private static string Paragraph(MarkovChainData corpus)
        {
            var capture = active;
            if (capture == null || !MarkovTitleText.Reviewed(corpus, out _))
                return MarkovChain.GenerateParagraph(corpus);
            capture.Display.Append(MarkovSentenceText.Paragraph(corpus, out string raw));
            capture.Raw.Append(raw);
            return raw;
        }

        private static string Note(MarkovChainData corpus, string seed)
        {
            string raw = MarkovChain.GenerateSentence(corpus, seed);
            if (active != null)
            {
                active.Note = raw;
                active.DisplayNote = MarkovSentenceText.Present(corpus, raw);
            }
            return raw;
        }

        private static List<BookPage> Format(string title, string text, string format, string margins)
        {
            var capture = active;
            string raw = capture?.Raw.ToString();
            if (string.IsNullOrEmpty(raw) || !text.EndsWith(raw, StringComparison.Ordinal))
                return BookUI.AutoformatPages(title, text, format, margins);
            string note = text[..(text.Length - raw.Length)];
            if (capture.Note != null)
                note = note.Replace(capture.Note, capture.DisplayNote);
            string heading = MarkovTitleText.BookName(capture.Owner, title);
            string display = capture.Display.ToString();
            var pages = BookUI.AutoformatPages(heading, note + display + "〔第2轮〕", format, margins);
            if (display != raw || capture.Note != capture.DisplayNote)
                foreach (var page in pages)
                    MarkovPageRenderArchivePatch.Remember(page);
            return pages;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var format = AccessTools.Method(typeof(BookUI), nameof(BookUI.AutoformatPages),
                new[] { typeof(string), typeof(string), typeof(string), typeof(string) });
            var paragraphs = code.Where(instruction => instruction.Calls(
                AccessTools.Method(typeof(MarkovChain), nameof(MarkovChain.GenerateParagraph)))).ToArray();
            var notes = code.Where(instruction => instruction.Calls(
                AccessTools.Method(typeof(MarkovChain), nameof(MarkovChain.GenerateSentence)))).ToArray();
            var pages = code.Where(instruction => instruction.Calls(format)).ToArray();
            if (paragraphs.Length != 2 || notes.Length != 1 || pages.Length != 1)
                return code;
            foreach (var site in paragraphs)
                site.operand = AccessTools.Method(typeof(MarkovPageDisplayPatch), nameof(Paragraph));
            notes[0].operand = AccessTools.Method(typeof(MarkovPageDisplayPatch), nameof(Note));
            pages[0].operand = AccessTools.Method(typeof(MarkovPageDisplayPatch), nameof(Format));
            return code;
        }
    }

    [HarmonyPatch(typeof(MarkovBook), nameof(MarkovBook.GeneratePages))]
    internal static class MarkovManualPageArchivePatch
    {
        [ThreadStatic] private static Capture active;

        private sealed class Capture
        {
            internal MarkovBook Book;
            internal string Raw;
            internal string Display;
        }

        private static void Prefix(MarkovBook __instance, out Capture __state)
        {
            __state = active;
            active = QuestText.IsChinese ? new Capture { Book = __instance } : null;
        }

        private static void Finalizer(Capture __state) => active = __state;

        private static string Normalize(string paragraph) => paragraph.Replace("\n", " ").Replace("  ", " ").Trim();

        private static string Paragraph(MarkovChainData corpus)
        {
            var capture = active;
            if (capture == null || !MarkovTitleText.Reviewed(corpus, out _))
                return MarkovChain.GenerateParagraph(corpus);

            string display = MarkovSentenceText.Paragraph(corpus, out string raw);
            capture.Raw = Normalize(raw);
            capture.Display = display == raw ? null : Normalize(display);
            return raw;
        }

        private static BookPage Page(string title, string data)
        {
            var capture = active;
            if (capture == null || !MarkovBook.CorpusData.TryGetValue(capture.Book.BookCorpus, out var corpus)
                || !MarkovTitleText.Reviewed(corpus, out _))
                return new BookPage(title, data);

            string display = capture.Raw == data ? capture.Display : null;
            capture.Raw = capture.Display = null;
            var page = new BookPage(MarkovTitleText.BookName(capture.Book.ParentObject, title),
                display == null ? data : display + "〔第2轮〕");
            if (display != null)
                MarkovPageRenderArchivePatch.Remember(page);
            return page;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var paragraph = AccessTools.DeclaredMethod(typeof(MarkovChain), nameof(MarkovChain.GenerateParagraph),
                new[] { typeof(MarkovChainData) });
            var ctor = AccessTools.Constructor(typeof(BookPage), new[] { typeof(string), typeof(string) });
            var paragraphs = code.Where(op => op.Calls(paragraph)).ToArray();
            var pages = code.Where(op => op.opcode == OpCodes.Newobj && Equals(op.operand, ctor)).ToArray();
            if (paragraphs.Length != 1 || pages.Length != 3)
                return code;

            paragraphs[0].operand = AccessTools.DeclaredMethod(typeof(MarkovManualPageArchivePatch), nameof(Paragraph));
            foreach (var page in pages)
            {
                page.opcode = OpCodes.Call;
                page.operand = AccessTools.DeclaredMethod(typeof(MarkovManualPageArchivePatch), nameof(Page));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(MarkovChain), nameof(MarkovChain.GenerateParagraph))]
    internal static class MarkovParagraphCapturePatch
    {
        [ThreadStatic] private static List<string> active;

        internal static string Generate(MarkovChainData corpus, List<string> sentences)
        {
            var previous = active;
            active = sentences;
            try
            {
                return MarkovChain.GenerateParagraph(corpus);
            }
            finally
            {
                active = previous;
            }
        }

        private static string Sentence(MarkovChainData corpus, string seed)
        {
            string raw = MarkovChain.GenerateSentence(corpus, seed);
            active?.Add(raw);
            return raw;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var sentence = AccessTools.Method(typeof(MarkovChain), nameof(MarkovChain.GenerateSentence));
            var match = code.Where(instruction => instruction.Calls(sentence)).ToArray();
            if (match.Length == 1)
                match[0].operand = AccessTools.Method(typeof(MarkovParagraphCapturePatch), nameof(Sentence));
            return code;
        }
    }
}
