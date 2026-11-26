namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Runtime.CompilerServices;
    using HarmonyLib;
    using HistoryKit;
    using Newtonsoft.Json.Linq;
    using Qud.API;
    using XRL;
    using XRL.Language;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Conversations;
    using XRL.World.Parts;
    using XRL.World.Text;
    using XRL.World.Text.Attributes;
    using XRL.World.ZoneBuilders;
    using ColorUtility = ConsoleLib.Console.ColorUtility;

    [HarmonyPatch(typeof(IConversationElement), nameof(IConversationElement.Prepare))]
    internal static class GeneratedVillageSpeechPatch
    {
        private const string Scope = "QudL10n.DialogueFaction.Generated";
        private const string StoryScope = "QudL10n.LOC-011023";
        private const string StoryPrompt = "Tell me about {{=color=|=snippet=}}...";
        private const string StoryPrefix = "Tell me about {{";
        private const string StorySuffix = "}}...";

        private static string Present(string raw, IConversationElement element)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(raw))
                return raw;
            var speaker = The.Speaker;
            string translated = speaker?.GetIntProperty("VillageWarden") == 1 ? ClassicInterfaceText.Find(Scope + ".Warden", raw) : null;
            translated ??= ClassicInterfaceText.Find(Scope, raw);
            if (translated != null)
                return translated;
            if (element is not Choice || speaker?.Blueprint is not ("Village Crier" or "Village Robot")
                || !raw.StartsWith(StoryPrefix, StringComparison.Ordinal) || !raw.EndsWith(StorySuffix, StringComparison.Ordinal))
                return raw;
            int separator = raw.IndexOf('|', StoryPrefix.Length);
            int end = raw.Length - StorySuffix.Length;
            if (separator <= StoryPrefix.Length || separator >= end)
                return raw;
            return CharacterSheetText.Frame(StoryScope, StoryPrompt,
                ("color", raw.Substring(StoryPrefix.Length, separator - StoryPrefix.Length)),
                ("snippet", raw.Substring(separator + 1, end - separator - 1))) ?? raw;
        }

        private static void Postfix(IConversationElement __instance)
        {
            if (QuestText.IsChinese && The.Speaker?.GetIntProperty("VillageWarden") == 1)
                __instance.Text = ClassicInterfaceText.Find(Scope + ".Warden", __instance.Text) ?? __instance.Text;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var draw = AccessTools.DeclaredMethod(typeof(global::Extensions), nameof(global::Extensions.GetRandomSubstring),
                new[] { typeof(string), typeof(char), typeof(bool), typeof(Random) });
            foreach (var op in instructions)
            {
                yield return op;
                if (op.Calls(draw))
                {
                    yield return CodeInstruction.LoadArgument(0);
                    yield return CodeInstruction.Call(typeof(GeneratedVillageSpeechPatch), nameof(Present));
                }
            }
        }
    }

    [HarmonyPatch]
    internal static class VillageStoryDisplayPatch
    {
        private static readonly char[] SentenceEnds = { '。', '？', '！' };

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(VillageBase), nameof(VillageBase.placeStories)),
            AccessTools.DeclaredMethod(typeof(VillageCodaBase), nameof(VillageCodaBase.placeStories)),
        };

        internal static string Body(JournalVillageNote note)
        {
            string raw = note.Text;
            if (string.IsNullOrEmpty(raw))
                return raw;
            int suffix = raw.LastIndexOf('|');
            if (suffix >= 0 && long.TryParse(raw.Substring(suffix + 1), out _))
                raw = raw.Substring(0, suffix);
            string scope = note.ID switch {
                "JoppaSecret1" or "JoppaSecret2" => "Journal - Village Notes, Joppa",
                "KyakukyaSecret1" or "KyakukyaSecret2" => "Journal - Village Notes, Kyakukya",
                "YdFreeholdSecret1" or "YdFreeholdSecret2" => "Journal - Village Notes, Yd",
                _ => null,
            };
            return scope == null ? raw : ClassicInterfaceText.Find(scope, raw) ?? raw;
        }

        private static string StoryOptionBody(JournalVillageNote note) => QuestText.IsChinese ? Body(note) : note.Text.Split('|')[0];

        private static string StorySnippet(JournalVillageNote note, int spaces, int characters)
        {
            if (!QuestText.IsChinese)
                return note.Text.Snippet(spaces, characters);
            string plain = ColorUtility.StripFormatting(NativeParameterReplacers.StripRoundMarks(Body(note))) ?? "";
            int boundary = plain.IndexOfAny(SentenceEnds);
            if (boundary >= 0 && boundary < characters)
                return plain.Substring(0, boundary);
            int length = Math.Min(characters, plain.Length);
            if (length > 0 && length < plain.Length && char.IsHighSurrogate(plain[length - 1]))
                length--;
            return plain.Substring(0, length);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var text = AccessTools.Field(typeof(IBaseJournalEntry), nameof(IBaseJournalEntry.Text));
            var snippet = AccessTools.DeclaredMethod(typeof(global::Extensions), nameof(global::Extensions.Snippet));
            var split = AccessTools.DeclaredMethod(typeof(string), nameof(string.Split), new[] { typeof(char), typeof(StringSplitOptions) });
            var information = AccessTools.DeclaredMethod(typeof(ConversationsAPI), nameof(ConversationsAPI.addSimpleRootInformationOption));
            for (int i = 0; i < code.Count; i++)
            {
                var op = code[i];
                if (op.LoadsField(text) && i + 6 < code.Count)
                {
                    if (code[i + 1].LoadsConstant('|') && code[i + 2].LoadsConstant(0) && code[i + 3].Calls(split)
                        && code[i + 4].LoadsConstant(0) && code[i + 5].opcode == OpCodes.Ldelem_Ref && code[i + 6].Calls(information))
                    {
                        yield return CodeInstruction.Call(typeof(VillageStoryDisplayPatch), nameof(StoryOptionBody)).MoveLabelsFrom(op);
                        i += 5;
                        continue;
                    }
                    if (code[i + 3].Calls(snippet))
                    {
                        var firstArgument = code[++i];
                        firstArgument.labels.AddRange(op.labels);
                        yield return firstArgument;
                        yield return code[++i];
                        yield return CodeInstruction.Call(typeof(VillageStoryDisplayPatch), nameof(StorySnippet)).MoveLabelsFrom(code[++i]);
                        continue;
                    }
                }
                yield return op;
            }
        }
    }

    [HarmonyPatch(typeof(JournalVillageNote), nameof(JournalVillageNote.GetShortText))]
    internal static class VillageJournalBodyPatch
    {
        private static void Postfix(JournalVillageNote __instance, ref string __result)
        {
            if (QuestText.IsChinese)
                __result = VillageStoryDisplayPatch.Body(__instance);
        }
    }

    [HarmonyPatch(typeof(VillageCoda), nameof(VillageCoda.GenerateEndEvent))]
    internal static class CodaEndingPatch
    {
        private static string Translate(string source)
            => QuestText.IsChinese && Strings.TryGetString("QudL10n.LOC-007969", source, out string frame)
                && !string.IsNullOrEmpty(frame) ? frame : source;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var start = AccessTools.Method(typeof(XRL.GameText), nameof(XRL.GameText.StartReplace), new[] { typeof(string) });
            var subject = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetSubject), new[] { typeof(object), typeof(bool) });
            int[] sites = Enumerable.Range(0, code.Count - 6)
                .Where(i => code[i].opcode == OpCodes.Ldloc_2 && code[i + 1].Calls(start)
                    && code[i + 6].Calls(subject) && PlaceNameGenerationPatch.Unlabelled(code[i + 1])).ToArray();
            if (sites.Length == 1)
                code.Insert(sites[0] + 1, CodeInstruction.Call(typeof(CodaEndingPatch), nameof(Translate)));
            return code;
        }
    }

    [HasVariableReplacer(Lang = "zh")]
    public static class CodaEndingReplacers
    {
        private static readonly ConditionalWeakTable<JObject, Dictionary<string, string>> CanvasWords = new();

        [VariablePostProcessor(new[] { "reviewZhCodaWord" })]
        public static string Word(VariableContext context)
        {
            string original = context.Value.ToString();
            if (context.Parameters.Count == 0)
                return original;
            string group = context.Parameters[0];
            if (group == "title")
                return NativeParameterReplacers.FactionTerm(context);
            return Lookup(original, group);
        }

        internal static string Lookup(string original, string group)
        {
            string scope = group == "species" ? "QudNativeReview Apparent Species"
                : "HallelujahJeff.QudZh.CodaWord." + group;
            string key = group == "species" ? original : original.ToLowerInvariant();
            return Strings.TryGetString(scope, key, out string translated) ? translated : Term(original);
        }

        [VariablePostProcessor(new[] { "reviewZhCodaTerm" })]
        public static string Term(VariableContext context) => Term(context.Value.ToString());

        private static string Term(string original)
            => Strings.TryGetString("QudNativeReview Annal coda", original, out string display) ? display : original;

        [VariablePostProcessor(new[] { "reviewZhCodaYear" })]
        public static string Year(VariableContext context)
        {
            string original = context.Value.ToString();
            return original.EndsWith(" AR", StringComparison.Ordinal) ? original[..^3] : original;
        }

        [VariablePostProcessor(new[] { "reviewZhCodaPlace" })]
        public static string Place(VariableContext context)
            => NativeParameterReplacers.StripRoundMarks(PlaceText.Present(context.Value.ToString()));

        [VariablePostProcessor(new[] { "reviewZhCanvasInspiration" })]
        public static string CanvasInspiration(VariableContext context)
        {
            string source = context.Value.ToString();
            return HistoricSpice.root?["nativeTemplateReview"]?["codaTentInspiration"] is JObject words
                && CanvasWords.GetValue(words, BuildCanvasWords).TryGetValue(source, out string motif) ? motif : source;
        }

        private static Dictionary<string, string> BuildCanvasWords(JObject vocabulary)
        {
            var words = vocabulary.Properties().ToDictionary(item => item.Name, item => (string)item.Value, StringComparer.Ordinal);
            foreach (var item in vocabulary.Properties())
            {
                string plural = Grammar.Pluralize(item.Name);
                if (!words.ContainsKey(plural))
                    words.Add(plural, (string)item.Value);
            }
            return words;
        }
    }

    [HarmonyPatch]
    internal static class CodaStructurePatch
    {
        private const string Scope = "HallelujahJeff.QudZh.CodaStructure";
        private const string CanvasFrame = "A leather wrought from the peeled and tanned {0} of {1} was hung in a fashion inspired by {2}.";
        private const string NounQuery = "<spice.nouns.!random>";

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.Method(typeof(VillageCodaBase), nameof(VillageCodaBase.getAVillageWall)),
            AccessTools.Method(typeof(VillageCodaBase), nameof(VillageCodaBase.getAVillageCanvas)),
        };

        private static bool Frame(string original, out string frame)
        {
            frame = null;
            return QuestText.IsChinese && Strings.TryGetString(Scope, original, out frame) && !string.IsNullOrEmpty(frame);
        }

        private static string Reference(string text)
            => NarrativeDisplayPatch.Reference(NativeParameterReplacers.StripRoundMarks(text));

        private static string Skin(string text)
            => NativeParameterReplacers.StripRoundMarks(CodaEndingReplacers.Lookup(text, "material"));

        private static string HedgeName(string plant, string suffix)
            => Frame("=plantBaseName= hedge", out string frame)
                ? frame.StartReplace().SetArgument("plantBaseName", Reference(plant), Silent: true).ToString()
                : string.Concat(plant, suffix);

        private static string BoneName(string prefix, string first, string link, string second)
        {
            bool named = link == " of ";
            if (!Frame(named ? "compacted =material= of =creatureName=" : "compacted =creatureName= =material=", out string frame))
                return string.Concat(prefix, first, link, second);
            return frame.StartReplace().SetArgument("creatureName", Reference(named ? second : first), Silent: true)
                .SetArgument("material", NativeParameterReplacers.Material(named ? first : second, "hard-material"), Silent: true).ToString();
        }

        private static string CanvasName(string species, string space, string skin, string suffix)
            => Frame("=species= =skin= tent", out string frame)
                ? frame.StartReplace().SetArgument("species", Reference(CodaEndingReplacers.Lookup(species, "species")), Silent: true)
                    .SetArgument("skin", Skin(skin), Silent: true).ToString()
                : string.Concat(species, space, skin, suffix);

        private static string PoolWord(JToken stock, JToken reviewed, string source)
        {
            if (stock is JArray originals && reviewed is JArray translations && originals.Count == translations.Count)
                for (int i = 0; i < originals.Count; i++)
                    if ((string)originals[i] == source && translations[i] is JValue text)
                        return (string)text;
            return null;
        }

        private static string Style(JObject stock, JObject reviewed, string source)
        {
            if (string.IsNullOrWhiteSpace(source) || !Frame("Style", out string frame))
                return "";
            string word = null;
            if (stock?["elements"] is JObject elements && reviewed?["elements"] is JObject terms)
                foreach (var pair in elements.Properties())
                {
                    word = PoolWord((pair.Value as JObject)?["adjectives"], (terms[pair.Name] as JObject)?["adjectives"], source);
                    if (word != null)
                        break;
                }
            return frame.StartReplace().SetArgument("word", Reference(word ?? source), Silent: true).ToString();
        }

        private static string WallDescription(string format, object[] args)
        {
            if (!Frame(format, out string frame))
                return string.Format(format, args);
            bool bone = format.StartsWith("Crack-stuck ", StringComparison.Ordinal);
            var stock = HistoricSpice.root as JObject;
            var reviewed = stock?["nativeTemplateReview"] as JObject;
            string tar = (string)args[bone ? 0 : 3];
            string material = Grammar.SingularFromPlural(bone ? (string)args[2] : ((string)args[0]).ToLowerInvariant());
            if (!bone && material == "staff" && ((string)args[0]).Equals("staves", StringComparison.OrdinalIgnoreCase))
                material = "stave";
            var builder = frame.StartReplace()
                .SetArgument("tar", PoolWord(stock?["instancesOf"]?["tar"], reviewed?["instancesOf"]?["tar"], tar) ?? tar, Silent: true)
                .SetArgument("style", Style(stock, reviewed, (string)args[bone ? 1 : 2]), Silent: true)
                .SetArgument("material", NativeParameterReplacers.Material(material, bone ? "hard-material" : "building-material"), Silent: true);
            if (bone)
                return builder.SetArgument("creatureName", Reference(Grammar.SingularFromPlural((string)args[3])), Silent: true).ToString();
            builder.SetArgument("plant", Reference((string)args[1]), Silent: true);
            if (args.Length == 7)
                builder.SetArgument("other", Reference((string)args[5]), Silent: true)
                    .SetArgument("fiber", NativeParameterReplacers.Material(Grammar.SingularFromPlural((string)args[4]), "building-material"), Silent: true)
                    .SetArgument("fiberMaterial", NativeParameterReplacers.Material((string)args[6], "building-material"), Silent: true);
            if (args.Length == 6)
            {
                bool named = format.EndsWith("the {4} of {5}.", StringComparison.Ordinal);
                builder.SetArgument("other", Reference((string)args[named ? 5 : 4]), Silent: true)
                    .SetArgument("skin", Skin((string)args[named ? 4 : 5]), Silent: true);
            }
            return builder.ToString();
        }

        private static string CanvasDescription(string format, object skin, object creature, object inspiration)
            => Frame(format, out string frame)
                ? frame.StartReplace().SetArgument("skin", Skin((string)skin), Silent: true)
                    .SetArgument("creatureReference", Reference((string)creature), Silent: true)
                    .SetArgument("inspiration", Reference((string)inspiration), Silent: true).ToString()
                : string.Format(format, skin, creature, inspiration);

        private static string CanvasInspiration(string input, Random random)
        {
            if (input != NounQuery || !Frame(CanvasFrame, out _) || HistoricSpice.root?["nativeTemplateReview"]?["nouns"] is not JArray)
                return Grammar.Pluralize(HistoricStringExpander.ExpandString(input, random));
            var previous = ScopedSpiceDrawPatch.Annal;
            var draws = new SpiceDraws();
            ScopedSpiceDrawPatch.Annal = draws;
            try
            {
                string original = Grammar.Pluralize(HistoricStringExpander.ExpandString(input, random));
                if (!draws.Recorded)
                    return original;
                string translated = HistoricStringExpander.ExpandString("=spice:nativeTemplateReview.nouns.!random=", draws.BeginReplay());
                return string.IsNullOrWhiteSpace(translated) || translated.Contains("<undefined") || translated.Contains("=spice:") ? original : translated;
            }
            finally
            {
                ScopedSpiceDrawPatch.Annal = previous;
            }
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            bool canvas = original.Name == nameof(VillageCodaBase.getAVillageCanvas);
            var setName = AccessTools.PropertySetter(typeof(GameObject), nameof(GameObject.DisplayName));
            var setShort = AccessTools.PropertySetter(typeof(Description), nameof(Description.Short));
            var article = AccessTools.Method(typeof(Grammar), nameof(Grammar.ConvertAtoAn), new[] { typeof(string) });
            var concatTwo = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var concatFour = AccessTools.Method(typeof(string), nameof(string.Concat), Enumerable.Repeat(typeof(string), 4).ToArray());
            var format = AccessTools.Method(typeof(string), nameof(string.Format), canvas
                ? new[] { typeof(string), typeof(object), typeof(object), typeof(object) }
                : new[] { typeof(string), typeof(object[]) });
            var names = Enumerable.Range(1, code.Count - 1).Where(i => code[i].Calls(setName)).Select(i => i - 1).ToArray();
            var details = Enumerable.Range(0, code.Count - 2).Where(i => code[i].Calls(format)
                && code[i + 1].Calls(article) && code[i + 2].Calls(setShort)).ToArray();
            if (names.Length != (canvas ? 1 : 4) || details.Length != (canvas ? 2 : 6)
                || names.Count(i => code[i].Calls(concatTwo) && i > 0 && code[i - 1].LoadsConstant(" hedge")) != (canvas ? 0 : 2)
                || names.Count(i => code[i].Calls(concatFour)) != (canvas ? 1 : 2))
                return code;

            if (canvas)
            {
                var expand = AccessTools.Method(typeof(HistoricStringExpander), nameof(HistoricStringExpander.ExpandString), new[] { typeof(string), typeof(Random) });
                var plural = AccessTools.Method(typeof(Grammar), nameof(Grammar.Pluralize), new[] { typeof(string) });
                if (names[0] < 1 || !code[names[0] - 1].LoadsConstant(" tent") || details.Any(i => i < 4 || !code[i - 4].LoadsConstant(NounQuery)
                    || !code[i - 2].Calls(expand) || !code[i - 1].Calls(plural) || !PlaceNameGenerationPatch.Unlabelled(code[i - 1])))
                    return code;
                foreach (int i in details)
                {
                    code[i - 2].operand = AccessTools.Method(typeof(CodaStructurePatch), nameof(CanvasInspiration));
                    code[i - 1].opcode = OpCodes.Nop;
                    code[i - 1].operand = null;
                }
            }

            foreach (int i in names)
                code[i].operand = AccessTools.Method(typeof(CodaStructurePatch), canvas ? nameof(CanvasName)
                    : code[i].Calls(concatTwo) ? nameof(HedgeName) : nameof(BoneName));
            foreach (int i in details)
                code[i].operand = AccessTools.Method(typeof(CodaStructurePatch), canvas ? nameof(CanvasDescription) : nameof(WallDescription));
            return code;
        }
    }

    [HarmonyPatch(typeof(VillageCoda), nameof(VillageCoda.SetStatueDescription))]
    internal static class CodaShrineDescriptionPatch
    {
        private const string Scope = "QudL10n.LOC-011668";
        private const string Original = "This shrine depicts a significant event from the life of the ancient =sultan.term= =subject.name=:\n\n";

        private static string TranslatePrefix(string text)
            => QuestText.IsChinese && Strings.TryGetString(Scope, text, out string localized) ? localized : text;

        private static string Description(string prefix, string eventText)
            => QuestText.IsChinese && Strings.TryGetString(Scope, Original, out _)
                ? prefix + NativeParameterReplacers.StripRoundMarks(eventText) + "〔第2轮〕"
                : prefix + eventText;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var setter = AccessTools.PropertySetter(typeof(XRL.World.Parts.Description), nameof(XRL.World.Parts.Description.Short));
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var start = AccessTools.Method(typeof(XRL.GameText), nameof(XRL.GameText.StartReplace), new[] { typeof(string) });
            var prefixes = Enumerable.Range(0, code.Count - 1).Where(i => code[i].LoadsConstant(Original) && code[i + 1].Calls(start)).ToArray();
            var sink = Enumerable.Range(0, code.Count - 1).Where(i => code[i].Calls(concat) && code[i + 1].Calls(setter)).ToArray();
            if (prefixes.Length == 1 && sink.Length == 1)
            {
                code[sink[0]].operand = AccessTools.Method(typeof(CodaShrineDescriptionPatch), nameof(Description));
                code.Insert(prefixes[0] + 1, CodeInstruction.Call(typeof(CodaShrineDescriptionPatch), nameof(TranslatePrefix)));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(VillageSurface), nameof(VillageSurface.CheckReveal))]
    internal static class VillageDiscoveryPatch
    {
        private const string Scope = "QudL10n.RightPanelLog.VillageDiscovery";

        private static string Translate(string source, VillageSurface surface)
        {
            string name = surface.VillageName;
            if (!QuestText.IsChinese || string.IsNullOrEmpty(name))
                return source;

            string variant = source == "You discover the abandoned village of " + name + "."
                || source == "你发现了被遗弃的 " + name + " 村。" || source == "你发现了已经废弃的" + name + "村。" ? "Abandoned"
                : source == "You discover the village of " + name + "." || source == "你发现了 " + name + " 村。"
                    || source == "你发现了" + name + "村。" ? "Inhabited" : null;
            if (variant == null || !Strings.TryGetString(Scope, variant, out string frame) || string.IsNullOrEmpty(frame))
                return source;
            string place = NativeParameterReplacers.StripRoundMarks(PlaceText.Present(name));
            return frame.StartReplace().SetArgument("village", place, Silent: true).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var source = AccessTools.Field(typeof(VillageSurface), nameof(VillageSurface.RevealString));
            var popup = AccessTools.Method(typeof(Popup), nameof(Popup.Show));
            int[] sites = Enumerable.Range(0, code.Count - 8)
                .Where(i => code[i].LoadsField(source) && code[i + 2].LoadsConstant("sfx_newLocation_discovered")
                    && code[i + 8].Calls(popup) && PlaceNameGenerationPatch.Unlabelled(code[i + 1])).ToArray();
            if (sites.Length == 1)
                code.InsertRange(sites[0] + 1, new[] { new CodeInstruction(OpCodes.Ldarg_0),
                    CodeInstruction.Call(typeof(VillageDiscoveryPatch), nameof(Translate)) });
            return code;
        }
    }
}
