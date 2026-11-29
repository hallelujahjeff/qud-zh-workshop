namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Linq;
    using System.Reflection.Emit;
    using System.Runtime.CompilerServices;
    using System.Security.Cryptography;
    using System.Text;
    using System.Text.RegularExpressions;
    using ConsoleLib.Console;
    using HarmonyLib;
    using HistoryKit;
    using Newtonsoft.Json.Linq;
    using XRL;
    using XRL.Language;
    using XRL.Liquids;
    using XRL.World;
    using XRL.World.Parts;
    using XRL.World.Text;
    using XRL.World.Text.Attributes;
    using XRL.World.Text.Delegates;

    [HasModSensitiveStaticCache]
    internal static class MarkovTitleText
    {
        internal const string Scope = "HallelujahJeff.QudZh.MarkovTitle";
        internal const string CorpusFile = "LibraryCorpus.json";
        internal const string DecorationScope = "QudNativeReview Markov title display";
        internal const string ClueScope = "QudL10n Markov Isner complete clue";
        internal const string NameScope = "QudL10n Markov fixed world name";
        internal const string Volume = "=title=, Vol. =volume.roman=";
        internal const string Edition = "=title=, =edition.ordinal.digits= Edition";
        internal const string Unabridged = "=title=: Unabridged";
        private static readonly ConditionalWeakTable<MarkovChainData, string> Digests = new();
        private static ConditionalWeakTable<GameObject, Capture> books = new();
        private static string savedCorpusDigest;

        private const RegexOptions SavedTitleOptions = RegexOptions.CultureInvariant | RegexOptions.Singleline;
        private static readonly Regex SavedVolume = new(
            @"\A(?:(?<title>.+), Vol\. (?<number>[IVX]+)|《(?<title>.+)》，\s*第\s*(?<number>[IVX]+|[0-9]+)\s*卷)\z",
            SavedTitleOptions);
        private static readonly Regex SavedEdition = new(
            @"\A(?:(?<title>.+), (?<number>[0-9]+)(?:st|nd|rd|th) Edition|《(?<title>.+)》，\s*第\s*(?<number>[0-9]+)(?:st|nd|rd|th)?\s*版)\z",
            SavedTitleOptions);
        private static readonly Regex SavedComplete = new(
            @"\A(?:《(?<title>.+)》：足本(?:: Unabridged)?|(?<title>.+?): Unabridged(?:: Unabridged)?)\z", SavedTitleOptions);
        private static readonly string[] RomanVolumes = { "I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X" };

        [ModSensitiveCacheInit]
        private static void Reset()
        {
            savedCorpusDigest = null;
            books = new ConditionalWeakTable<GameObject, Capture>();
        }

        [ThreadStatic] internal static Capture Active;

        internal sealed class Capture
        {
            internal MarkovChainData Data;
            internal string Canonical;
            internal string NumberType;
            internal int Number;
            internal string SavedTitle;
            internal string RestoredDigest;
            private string displayed;

            internal void CopyTo(Capture target)
            {
                target.Data = Data;
                target.Canonical = Canonical;
                target.NumberType = NumberType;
                target.Number = Number;
            }

            internal string Present(string original)
            {
                if (string.IsNullOrEmpty(original) || string.IsNullOrEmpty(Canonical))
                    return original;
                string digest = RestoredDigest;
                if (digest == null ? !Reviewed(Data, out digest) : digest != Text("SourceDigest"))
                    return original;
                string title = Project(Canonical, digest);
                if (title == null)
                    return original;
                return NumberType switch
                {
                    "volume" => Decorate(Volume, title, NumberType, Number),
                    "edition" => Decorate(Edition, title, NumberType, Number),
                    "complete" => Decorate(Unabridged, title),
                    _ when original != Canonical && original.EndsWith(": Unabridged", StringComparison.Ordinal)
                        => Decorate(Unabridged, title),
                    _ when original == Canonical => title,
                    _ => original,
                };
            }

            internal string Display(string original) => displayed ??= Present(original);
        }

        internal static void Remember(MarkovBook book, Capture capture)
        {
            if (book.ParentObject == null || capture.Data == null)
                return;
            capture.SavedTitle = book.Title;
            books.Remove(book.ParentObject);
            books.Add(book.ParentObject, capture);
        }

        internal static string BookName(GameObject owner, string original)
        {
            if (!QuestText.IsChinese || owner == null || string.IsNullOrEmpty(original))
                return original;
            if (books.TryGetValue(owner, out var capture))
                return original == capture.SavedTitle ? capture.Display(original) : original;
            if (owner.GetPart<MarkovBook>() is not MarkovBook book || book.Title != original
                || book.BookCorpus != CorpusFile || !ReviewedSavedCorpus(out string digest))
                return original;
            return books.GetValue(owner, _ => Restore(original, digest)).Display(original);
        }

        private static Capture Restore(string title, string digest)
        {
            var capture = new Capture { Canonical = title, SavedTitle = title, RestoredDigest = digest };
            Match volume = SavedVolume.Match(title);
            Match edition = SavedEdition.Match(title);
            int number = volume.Success ? ParseVolume(volume.Groups["number"].Value) : 0;
            if (number is >= 1 and <= 10)
            {
                capture.Canonical = volume.Groups["title"].Value;
                capture.NumberType = "volume";
                capture.Number = number;
            }
            else if (edition.Success && int.TryParse(edition.Groups["number"].Value, NumberStyles.None,
                CultureInfo.InvariantCulture, out int printing) && printing is >= 1 and <= 100)
            {
                capture.Canonical = edition.Groups["title"].Value;
                capture.NumberType = "edition";
                capture.Number = printing;
            }
            else if (SavedComplete.Match(title) is { Success: true } complete)
            {
                capture.Canonical = complete.Groups["title"].Value;
                capture.NumberType = "complete";
            }
            return capture;
        }

        private static int ParseVolume(string value)
            => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int number)
                ? number : Array.IndexOf(RomanVolumes, value) + 1;

        private static bool ReviewedSavedCorpus(out string digest)
        {
            if (MarkovBook.CorpusData.TryGetValue(CorpusFile, out var data))
                return Reviewed(data, out digest);

            // A freshly loaded game may not have parsed its corpus yet. Loading it here would reseed the game RNG.
            digest = savedCorpusDigest ??= ReadSavedCorpusDigest();
            return digest.Length != 0 && digest == Text("SourceDigest");
        }

        private static string ReadSavedCorpusDigest()
        {
            try
            {
                return CorpusDigest(File.ReadAllText(DataManager.FilePathFromBasePreferModFile(CorpusFile)));
            }
            catch (IOException)
            {
                return "";
            }
            catch (UnauthorizedAccessException)
            {
                return "";
            }
        }

        internal static bool Reviewed(MarkovChainData data, out string digest)
        {
            digest = null;
            return data != null && Digests.TryGetValue(data, out digest) && digest == Text("SourceDigest");
        }

        internal static void Stamp(MarkovChainData data, string json)
            => Digests.GetValue(data, _ => CorpusDigest(json));

        private static string CorpusDigest(string json)
        {
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(json)))
                .Replace("-", "").ToLowerInvariant();
        }

        internal static string Text(string key)
            => Strings.TryGetString(Scope, Scope + ":" + key, out string text) ? text : null;

        private static string Decorate(string frame, string title, string argument = null, int number = 0)
        {
            var builder = Strings._T(DecorationScope, frame).SetArgument("title", title);
            if (argument != null)
                builder.SetArgument(argument, number);
            return builder.ToString();
        }

        internal static byte[] Seed(string raw, string digest, string revision, bool title)
        {
            using var input = new MemoryStream();
            using (var writer = new BinaryWriter(input, Encoding.UTF8, leaveOpen: true))
            {
                writer.Write("qudl10n-markov-display-v1");
                writer.Write(digest);
                writer.Write("zh");
                writer.Write(revision);
                writer.Write(title);
                writer.Write(raw);
            }
            using var sha = SHA256.Create();
            var seed = sha.ComputeHash(input.ToArray());
            Array.Resize(ref seed, seed.Length + 4);
            return seed;
        }

        internal static int Pick(SHA256 sha, byte[] seed, int step, int count)
        {
            for (int i = 0; i < 4; i++)
                seed[seed.Length - 4 + i] = unchecked((byte)(step >> (i * 8)));
            byte[] draw = sha.ComputeHash(seed);
            uint index = (uint)draw[0] | ((uint)draw[1] << 8) | ((uint)draw[2] << 16) | ((uint)draw[3] << 24);
            return (int)(index % (uint)count);
        }

        internal static string Project(string raw, string digest)
        {
            string revision = Text("Revision");
            if (revision == null || !int.TryParse(Text("Rows"), out int count) || count <= 0)
                return null;
            using var sha = SHA256.Create();
            string title = Text("Row:" + Pick(sha, Seed(raw, digest, revision, title: true), 0, count));
            if (title == null)
                return null;

            string clue = null;
            if (MarkovTitleClues.HasClue(raw))
            {
                clue = MarkovTitleClues.Present(raw);
                if (clue == null)
                    return null;
            }
            string names = Names(raw);
            if (names.Length > 0)
                title = names + "·" + title;
            return clue == null ? title : title + "（" + clue + "）";
        }

        internal static string Names(string raw)
        {
            var names = new List<string> { "Resheph" };
            var state = The.Game?.StringGameState;
            if (state != null)
                for (int sultan = 1; sultan <= 5; sultan++)
                    if (state.TryGetValue("*Sultan" + sultan + "Name*", out string name))
                        names.Add(name);
            return string.Join("、", names.Where(name => !string.IsNullOrWhiteSpace(name)).Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(name => (Name: name, Match: Regex.Match(raw, @"(?<!\w)" + Regex.Escape(name) + @"(?!\w)", RegexOptions.IgnoreCase)))
                .Where(name => name.Match.Success).OrderBy(name => name.Match.Index)
                .Select(name => name.Name == "Resheph" ? Strings._S(NameScope, "Resheph") : PlaceText.Present(name.Match.Value)));
        }
    }

    [HasModSensitiveStaticCache]
    internal static class MarkovTitleClues
    {
        private const string DirectionScope = "QudL10n Markov Isner direction";
        private const string LandmarkScope = "QudL10n Markov Isner landmark";
        private static (string Key, Regex Pattern)[] patterns;
        private static string[] landmarks;

        [ModSensitiveCacheInit]
        internal static void Reset()
        {
            patterns = null;
            landmarks = null;
        }

        private static (string Key, Regex Pattern)[] ReadPatterns()
        {
            if (!int.TryParse(MarkovTitleText.Text("Clues"), out int count) || count != 84
                || MarkovTitleText.Text("Landmarks") is not string keys)
                return Array.Empty<(string, Regex)>();
            landmarks = keys.Split('|');
            string places = string.Join("|", landmarks.OrderByDescending(key => key.Length).Select(Regex.Escape));
            return Enumerable.Range(0, count).Select(index =>
            {
                string key = MarkovTitleText.Text("Clue:" + index);
                string format = Regex.Escape(key.Replace(",", "").Replace(".", ""));
                string pattern = @"(?<!\w)" + format.Replace("=landmark=", "(?<landmark>" + places + ")")
                    .Replace("=direction=", "(?<direction>east|west|north|south)")
                    .Replace("=distance=", "(?<distance>[0-9]+)") + "$";
                return (key, new Regex(pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
            }).OrderByDescending(item => item.key.Length).ToArray();
        }

        internal static string Present(string source)
        {
            foreach (var (key, pattern) in patterns ??= ReadPatterns())
            {
                var match = pattern.Match(source);
                if (!match.Success)
                    continue;
                string landmark = landmarks.First(place =>
                    string.Equals(place, match.Groups["landmark"].Value, StringComparison.OrdinalIgnoreCase));
                landmark = Strings._S(LandmarkScope, landmark);
                string direction = Strings._S(DirectionScope, match.Groups["direction"].Value.ToLowerInvariant());
                return Strings._T(MarkovTitleText.ClueScope, key).SetArgument("landmark", landmark)
                    .SetArgument("direction", direction).SetArgument("distance", match.Groups["distance"].Value, Silent: true)
                    .ToString();
            }
            return null;
        }

        internal static bool HasClue(string source)
            => source.IndexOf("parasang", StringComparison.OrdinalIgnoreCase) >= 0
                && (source.IndexOf("House Isner", StringComparison.OrdinalIgnoreCase) >= 0
                    || source.IndexOf("masterwork pistol", StringComparison.OrdinalIgnoreCase) >= 0);
    }

    [HarmonyPatch(typeof(MarkovChainData), nameof(MarkovChainData.LoadFromFile))]
    internal static class MarkovTitleCorpusPatch
    {
        private static MarkovChainData FromJson(string json, string file)
        {
            var corpus = UnityEngine.JsonUtility.FromJson<MarkovChainData>(json);
            if (corpus != null && Path.GetFileName(file) == MarkovTitleText.CorpusFile)
                MarkovTitleText.Stamp(corpus, json);
            return corpus;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var parse = AccessTools.Method(typeof(UnityEngine.JsonUtility), nameof(UnityEngine.JsonUtility.FromJson),
                new[] { typeof(string) }, new[] { typeof(MarkovChainData) });
            int index = code.FindIndex(instruction => instruction.Calls(parse));
            if (index < 0 || code.Count(instruction => instruction.Calls(parse)) != 1
                || code[index].labels.Count != 0 || code[index].blocks.Count != 0)
                return code;
            code[index].operand = AccessTools.Method(typeof(MarkovTitleCorpusPatch), nameof(FromJson));
            code.Insert(index, new CodeInstruction(OpCodes.Ldarg_0));
            return code;
        }
    }

    [HarmonyPatch(typeof(MarkovBook), nameof(MarkovBook.SetContents))]
    internal static class MarkovTitleCapturePatch
    {
        private static void Prefix(out MarkovTitleText.Capture __state)
        {
            __state = MarkovTitleText.Active;
            MarkovTitleText.Active = QuestText.IsChinese ? new MarkovTitleText.Capture() : null;
        }

        private static void Postfix(MarkovBook __instance, MarkovTitleText.Capture __state)
        {
            if (MarkovTitleText.Active is not MarkovTitleText.Capture capture)
                return;
            MarkovTitleText.Remember(__instance, capture);
            if (__state != null)
                capture.CopyTo(__state);
        }

        private static void Finalizer(MarkovTitleText.Capture __state) => MarkovTitleText.Active = __state;

        private static string Generate(MarkovChainData data)
        {
            string raw = MarkovChain.GenerateTitle(data);
            if (MarkovTitleText.Active is MarkovTitleText.Capture capture)
            {
                capture.Data = data;
                capture.Canonical = raw;
            }
            return raw;
        }

        private static ReplaceBuilder Bind(ReplaceBuilder builder, string name, object value, bool silent)
        {
            if (MarkovTitleText.Active is MarkovTitleText.Capture capture && (name == "volume" || name == "edition")
                && value is int number)
            {
                capture.NumberType = name;
                capture.Number = number;
            }
            return builder.SetArgument(name, value, silent);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var generator = AccessTools.Method(typeof(MarkovChain), nameof(MarkovChain.GenerateTitle));
            var set = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument),
                new[] { typeof(string), typeof(object), typeof(bool) });
            var title = code.Where(instruction => instruction.Calls(generator)).ToArray();
            var bindings = code.Where(instruction => instruction.Calls(set)).ToArray();
            if (title.Length != 1 || bindings.Length != 5)
                return code;
            title[0].operand = AccessTools.Method(typeof(MarkovTitleCapturePatch), nameof(Generate));
            foreach (var binding in bindings)
            {
                binding.opcode = OpCodes.Call;
                binding.operand = AccessTools.Method(typeof(MarkovTitleCapturePatch), nameof(Bind));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(Cookbook), nameof(Cookbook.GenerateCookbook))]
    internal static class GenericCookbookTitlePatch
    {
        private const string StockQuery = "spice.cooking.cookbooks.genericName.!random";
        private const string ReviewQuery = "spice.nativeTemplateReview.cooking.cookbooks.genericName.!random";

        private static string Expand(string[] query)
        {
            if (QuestText.IsChinese)
            {
                HistoricSpice.CheckInit();
                if (HistoricSpice.root?["nativeTemplateReview"]?["cooking"]?["cookbooks"]?["genericName"] is JArray { Count: 8 })
                    return NativeParameterReplacers.StripRoundMarks(HistoricStringExpander.Expand(ReviewQuery)) + CombatNoticeText.Mark;
            }
            return HistoricStringExpander.Expand(query);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var expand = AccessTools.DeclaredMethod(typeof(HistoricStringExpander), nameof(HistoricStringExpander.Expand),
                new[] { typeof(string[]) });
            var site = code.Where((op, index) => index >= 2 && op.Calls(expand) && code[index - 2].LoadsConstant(StockQuery)).ToArray();
            if (site.Length == 1)
                site[0].operand = AccessTools.DeclaredMethod(typeof(GenericCookbookTitlePatch), nameof(Expand));
            return code;
        }
    }

    [HasVariableReplacer(Lang = "zh")]
    public static class MarkovTitleReplacers
    {
        [VariableReplacer(new[] { "MARKOVTITLE" }, Override = true)]
        public static string Title(VariableContext context)
        {
            if (!context.HasParameter("reviewZh"))
                return VariableReplacers.MarkovTitle(context);
            var previous = MarkovTitleText.Active;
            var capture = new MarkovTitleText.Capture();
            MarkovTitleText.Active = capture;
            try
            {
                return capture.Present(VariableReplacers.MarkovTitle(context));
            }
            finally
            {
                MarkovTitleText.Active = previous;
            }
        }

        [VariablePostProcessor(new[] { "reviewZhCookbookFocus" })]
        public static string CookbookFocus(VariableContext context)
        {
            string source = context.Value.ToString();
            return LiquidVolume.GetLiquid(source) is BaseLiquid liquid ? ColorUtility.StripFormatting(liquid.GetName()) : source;
        }

        [VariablePostProcessor(new[] { "reviewZhMealBook" })]
        public static string MealBook(VariableContext context)
            => NativeParameterReplacers.StripRoundMarks(context.Value.ToString());
    }
}
