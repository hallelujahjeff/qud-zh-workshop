namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Runtime.CompilerServices;
    using System.Text;
    using System.Text.RegularExpressions;
    using ConsoleLib.Console;
    using HarmonyLib;
    using HistoryKit;
    using Qud.API;
    using Qud.UI;
    using XRL.Annals;
    using XRL.Language;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Parts;
    using XRL.World.Text;
    using XRL.World.Text.Attributes;
    using XRL.World.Text.Delegates;
    using BookPageInfo = XRL.World.Parts.IBookContents.BookPageInfo;
    using Calendar = XRL.World.Calendar;

    [HasVariableReplacer(Lang = "zh")]
    public static class InscriptionText
    {
        [VariablePostProcessor(new[] { "reviewZhInscriptionLines" })]
        public static void Wrap(VariableContext context, int width = 25)
        {
            const string roundMark = "〔第2轮〕";
            string text = Markup.Transform(context.Value.ToString());
            var wrapped = new StringBuilder(text.Length);
            string newline = "";
            foreach (string original in text.Split('\n'))
            {
                wrapped.Append(newline);
                newline = "\n";
                string line = original;
                char? foreground = null;
                char? background = null;
                while (ColorUtility.LengthExceptFormatting(line.AsSpan()) > width)
                {
                    string head = ColorUtility.ClipExceptFormatting(line, width);
                    int mark = line.IndexOf(roundMark, StringComparison.Ordinal);
                    if (mark > 0 && mark < head.Length && head.Length < mark + roundMark.Length)
                        head = line[..mark];
                    wrapped.Append(head).Append('\n');
                    line = line[head.Length..];
                    ColorUtility.FindLastForegroundAndBackground(head.AsSpan(), ref foreground, ref background);
                    if (foreground.HasValue)
                        wrapped.Append('&').Append(foreground.Value);
                    if (background.HasValue)
                        wrapped.Append('^').Append(background.Value);
                }
                wrapped.Append(line);
            }
            context.Value.Rebase(wrapped.ToString());
        }
    }

    [HarmonyPatch(typeof(EaterCryptPlaque), "WithVariables")]
    internal static class CryptFamilyNamePatch
    {
        private static void Prefix(ref string familyName)
        {
            if (QuestText.IsChinese)
                familyName = NativeParameterReplacers.StripRoundMarks(PlaceText.Present(familyName));
        }
    }

    [HarmonyPatch]
    internal static class HistoricRegionNamePatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(ReshephAppointsRebekah), nameof(ReshephAppointsRebekah.Generate)),
            AccessTools.DeclaredMethod(typeof(HistoricEvent), nameof(HistoricEvent.PerformRegionReveal)),
            AccessTools.DeclaredMethod(typeof(HistoricEvent), nameof(HistoricEvent.AddQuestsForRegion)),
        };

        internal static string Name(string region) => QuestText.IsChinese
            ? NativeParameterReplacers.StripRoundMarks(PlaceText.Present(region)) : region;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var argument = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument),
                new[] { typeof(string), typeof(object), typeof(bool) });
            bool quest = original.Name == nameof(HistoricEvent.AddQuestsForRegion);
            int expected = quest ? 3 : original.Name == nameof(HistoricEvent.PerformRegionReveal) ? 4 : 1;
            int[] sites = Enumerable.Range(0, code.Count - 3)
                .Where(i => code[i].LoadsConstant("region") && (quest ? code[i + 1].opcode == OpCodes.Ldarg_0 : code[i + 1].IsLdloc())
                    && code[i + 2].LoadsConstant(0) && code[i + 3].Calls(argument)).ToArray();
            if (sites.Length == expected && sites.All(i => PlaceNameGenerationPatch.Unlabelled(code[i + 2])))
                foreach (int i in sites.Reverse())
                    code.Insert(i + 2, CodeInstruction.Call(typeof(HistoricRegionNamePatch), nameof(Name)));
            return code;
        }
    }

    internal static class HistoricRelicText
    {
        internal static string Name(GameObject relic)
            => QuestText.IsChinese ? NativeParameterReplacers.StripRoundMarks(
                relic.GetDisplayName(AsIfKnown: true, Single: true, WithoutTitles: true)) : null;

        internal static string Recovered(string original, string name)
            => name != null && Strings.TryGetString("QudL10n.QuestJournal.HistoricRelic", "Recovered", out string frame)
                && !string.IsNullOrEmpty(frame)
                ? frame.StartReplace().SetArgument("relic", name, Silent: true).ToString() : original;
    }

    [HarmonyPatch(typeof(HistoricEvent), nameof(HistoricEvent.AddQuestsForRelic))]
    internal static class HistoricRelicQuestDisplayPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var argument = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument),
                new[] { typeof(string), typeof(object), typeof(bool) });
            int[] sites = Enumerable.Range(0, code.Count - 3)
                .Where(i => (code[i].LoadsConstant("region") || code[i].LoadsConstant("location"))
                    && code[i + 2].LoadsConstant(0) && code[i + 3].Calls(argument)).ToArray();
            if (sites.Length == 3 && sites.All(i => PlaceNameGenerationPatch.Unlabelled(code[i + 2])))
                foreach (int i in sites.Reverse())
                    code.Insert(i + 2, CodeInstruction.Call(typeof(HistoricRegionNamePatch), nameof(HistoricRegionNamePatch.Name)));
            return code;
        }
    }

    [HarmonyPatch(typeof(LocateRelicQuestManager.LocateRelicQuestManagerSystem),
        nameof(LocateRelicQuestManager.LocateRelicQuestManagerSystem.CheckCompleted))]
    internal static class HistoricRelicRecoveryDisplayPatch
    {
        private static string DisplayName(string original, string display) => display ?? original;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            var argument = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument),
                new[] { typeof(string), typeof(object), typeof(bool) });
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat),
                new[] { typeof(string), typeof(string), typeof(string) });
            int mural = code.FindIndex(op => op.LoadsConstant("SultanShrine Relic Discovery Mural"));
            int gospel = code.FindIndex(op => op.LoadsConstant("SultanShrine Relic Discovery Gospel"));
            if (mural < 3 || gospel <= mural || !code[mural - 1].Calls(concat)
                || !code[mural - 2].LoadsConstant(".") || !PlaceNameGenerationPatch.Unlabelled(code[mural]))
                return code;
            var sites = Enumerable.Range(mural, code.Count - mural - 4)
                .Where(i => (code[i].LoadsConstant("relic") || code[i].LoadsConstant("location"))
                    && code[i + 3].LoadsConstant(0) && code[i + 4].Calls(argument)).ToArray();
            if (sites.Length != 3 || sites.Count(i => code[i].LoadsConstant("relic")) != 2
                || sites.Any(i => !PlaceNameGenerationPatch.Unlabelled(code[i + 3])))
                return code;

            var name = generator.DeclareLocal(typeof(string));
            foreach (int i in sites.Reverse())
            {
                if (code[i].LoadsConstant("location"))
                    code.Insert(i + 3, CodeInstruction.Call(typeof(HistoricRegionNamePatch), nameof(HistoricRegionNamePatch.Name)));
                else
                    code.InsertRange(i + 3, new[] { new CodeInstruction(OpCodes.Ldloc, name),
                        CodeInstruction.Call(typeof(HistoricRelicRecoveryDisplayPatch), nameof(DisplayName)) });
            }
            code.InsertRange(mural, new[] { new CodeInstruction(OpCodes.Ldarg_1),
                CodeInstruction.Call(typeof(HistoricRelicText), nameof(HistoricRelicText.Name)),
                new CodeInstruction(OpCodes.Stloc, name), new CodeInstruction(OpCodes.Ldloc, name),
                CodeInstruction.Call(typeof(HistoricRelicText), nameof(HistoricRelicText.Recovered)) });
            return code;
        }
    }

    [HarmonyPatch]
    internal static class JournalReportDisplayPatch
    {
        private const string Scope = "QudL10n.DebugTools.Reports";

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.Method(typeof(JournalAPI), nameof(JournalAPI.WishJournalAccomplishments)),
            AccessTools.Method(typeof(JournalAPI), nameof(JournalAPI.WishGospelAccomplishments)),
        };

        private static string Translate(string original)
            => QuestText.IsChinese && Strings.TryGetString(Scope, original, out string translated)
                && !string.IsNullOrEmpty(translated) ? translated : original;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var instruction in instructions)
            {
                yield return instruction;
                if (instruction.opcode == OpCodes.Ldstr && instruction.operand is
                    ("Journal" or "Gospel" or "{{W|[MISSING MURAL]}}" or "{{W|[MISSING GOSPEL]}}"))
                    yield return CodeInstruction.Call(typeof(JournalReportDisplayPatch), nameof(Translate));
            }
        }
    }

    [HarmonyPatch(typeof(OpeningStory), nameof(OpeningStory.AddAccomplishment))]
    internal static class OpeningStoryGospelPatch
    {
        internal static ReplaceBuilder Bind(ReplaceBuilder builder, string key, object value, bool silent, string domain)
        {
            if (QuestText.IsChinese && value is string source
                && ((ReplaceBuilder.Core)builder).Target.ToString().Contains("=elementNoun=", StringComparison.Ordinal))
            {
                if (key == "elementNoun")
                    builder.SetArgument("name", "=player.name=".StartReplace().ForceThirdPerson().ToString(), Silent: true);
                string context = key == "color" ? "QudL10n.QuestJournal.OpeningColor" : "QudL10n.RightPanelLog.RustedArchNoun";
                string id = key == "color" ? source : domain + "/" + source;
                if (ScopedStringLoadPatch.TryGet(context, id, out string translated))
                    value = NativeParameterReplacers.StripRoundMarks(translated);
            }
            return builder.SetArgument(key, value, silent);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            var domain = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.GetMythicDomain));
            var set = AccessTools.DeclaredMethod(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument),
                new[] { typeof(string), typeof(object), typeof(bool) });
            int draw = code.FindIndex(op => op.Calls(domain));
            var args = Enumerable.Range(0, Math.Max(0, code.Count - 3)).Where(i =>
                (code[i].LoadsConstant("color") || code[i].LoadsConstant("elementNoun"))
                && code[i + 1].IsLdloc() && code[i + 2].opcode == OpCodes.Ldc_I4_0 && code[i + 3].Calls(set)).ToArray();
            if (draw < 0 || args.Length != 2 || args[0] <= draw)
                return code;
            var selectedDomain = generator.DeclareLocal(typeof(string));
            foreach (int index in args.Reverse())
            {
                code[index + 3].opcode = OpCodes.Call;
                code[index + 3].operand = AccessTools.DeclaredMethod(typeof(OpeningStoryGospelPatch), nameof(Bind));
                code.Insert(index + 3, new CodeInstruction(OpCodes.Ldloc, selectedDomain));
            }
            code.InsertRange(draw + 1, new[] { new CodeInstruction(OpCodes.Dup), new CodeInstruction(OpCodes.Stloc, selectedDomain) });
            return code;
        }
    }

    [HarmonyPatch(typeof(ZoneManager), nameof(ZoneManager.SetActiveZone), new[] { typeof(Zone) })]
    internal static class ZoneVisitRecordPatch
    {
        private const string Scope = "QudL10n.WorldExploration.Visit";
        private const string ArchNouns = "QudL10n.RightPanelLog.RustedArchNoun";
        private static readonly int[] VisitSites = { 0x01B1, 0x025F, 0x02E5, 0x038D, 0x047F, 0x04F4, 0x0569,
            0x064F, 0x06D8, 0x07BE, 0x0833, 0x08A8, 0x091D, 0x0992, 0x0A07 };

        private static void Record(string text, string muralText, string gospelText, string aggregateWith,
            string category, MuralCategory muralCategory, MuralWeight muralWeight, string secretId, long time, bool revealed,
            int loc, int years, string domain, string noun, string month, int year, string playerName)
        {
            if (QuestText.IsChinese && Read("Text", out string recordFrame)
                && Read("Mural", out string muralFrame) && Read("Gospel", out string gospelFrame))
            {
                text = recordFrame;
                muralText = Render(muralFrame);
                gospelText = Render(gospelFrame);
            }
            JournalAPI.AddAccomplishment(text, muralText, gospelText, aggregateWith, category,
                muralCategory, muralWeight, secretId, time, revealed);

            bool Read(string part, out string frame)
                => Strings.TryGetString(Scope, loc + "." + part, out frame) && !string.IsNullOrEmpty(frame);

            string Render(string frame)
            {
                string archNoun = noun != null && Strings.TryGetString(ArchNouns, domain + "/" + noun, out string reviewed)
                    ? reviewed : noun;
                var builder = frame.StartReplace().Explicit().Cull(false)
                    .SetArgument("historyName", "=player.name:stripped=", Silent: true)
                    .SetArgument("years", years, Silent: true).SetArgument("month", month, Silent: true)
                    .SetArgument("year", year, Silent: true).SetArgument("playerName", playerName, Silent: true)
                    .SetArgument("mythicPractice", "<spice.elements." + domain + ".practices.!random>", Silent: true)
                    .SetArgument("method", "<spice.elements." + domain + ".murdermethods.!random>", Silent: true)
                    .SetArgument("timeOfDay", "<spice.time.partsOfDay.!random>", Silent: true)
                    .SetArgument("strangeZh", "<spice.commonPhrases.strange.!random>", Silent: true)
                    .SetArgument("noun", archNoun, Silent: true);
                if (frame.Contains("=historyYear="))
                    builder.SetArgument("historyYear", Calendar.GetYear());
                return builder.ToString();
            }
        }

        [HarmonyPriority(Priority.First)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            int[] offsets = FixedNoticePatch.StockOffsets(code);
            var journal = AccessTools.Method(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment));
            int[] sites = VisitSites.Select(offset => Array.IndexOf(offsets, offset)).ToArray();
            int years = Array.IndexOf(offsets, 0x0198);
            var domainGetter = AccessTools.Method(typeof(GameObject), nameof(GameObject.GetMythicDomain));
            var nounGetter = AccessTools.Method(typeof(HistoricStringExpander), nameof(HistoricStringExpander.ExpandString),
                new[] { typeof(string), typeof(Random) });
            var monthGetter = AccessTools.Method(typeof(Calendar), nameof(Calendar.GetMonth), Type.EmptyTypes);
            var yearGetter = AccessTools.Method(typeof(Calendar), nameof(Calendar.GetYear), Type.EmptyTypes);
            var playerNameGetter = AccessTools.PropertyGetter(typeof(GameObject), nameof(GameObject.BaseDisplayNameStripped));
            var domain = generator.DeclareLocal(typeof(string));
            var noun = generator.DeclareLocal(typeof(string));
            var month = generator.DeclareLocal(typeof(string));
            var year = generator.DeclareLocal(typeof(int));
            var playerName = generator.DeclareLocal(typeof(string));
            var captures = new[] {
                (0x021A, domainGetter, domain), (0x036D, domainGetter, domain), (0x03D4, domainGetter, domain),
                (0x03E4, nounGetter, noun), (0x05B9, monthGetter, month), (0x05C9, yearGetter, year),
                (0x06B3, playerNameGetter, playerName), (0x0728, monthGetter, month), (0x0738, yearGetter, year),
            }.Select(c => (Index: Array.IndexOf(offsets, c.Item1), Method: c.Item2, Local: c.Item3)).ToArray();
            if (sites.Any(i => i < 0 || !code[i].Calls(journal) || !PlaceNameGenerationPatch.Unlabelled(code[i]))
                || years < 0 || code[years].opcode != OpCodes.Ldloc_S
                || captures.Any(c => c.Index < 0 || !code[c.Index].Calls(c.Method)
                    || c.Index + 1 >= code.Count || !PlaceNameGenerationPatch.Unlabelled(code[c.Index + 1])))
            {
                foreach (var instruction in code)
                    yield return instruction;
                yield break;
            }

            CodeInstruction StringArgument(LocalBuilder local, bool present)
                => present ? new CodeInstruction(OpCodes.Ldloc, local) : new CodeInstruction(OpCodes.Ldnull);
            var after = captures.ToDictionary(c => code[c.Index], c => c.Local);
            var before = sites.Select((index, visit) => (Instruction: code[index], Visit: visit))
                .ToDictionary(site => site.Instruction, site => site.Visit);
            foreach (var instruction in code)
            {
                if (before.TryGetValue(instruction, out int visit))
                {
                    bool dated = visit is 7 or 9;
                    yield return new CodeInstruction(OpCodes.Ldc_I4, 1031 + visit * 6);
                    yield return visit == 0 ? new CodeInstruction(code[years].opcode, code[years].operand) : new CodeInstruction(OpCodes.Ldc_I4_0);
                    yield return StringArgument(domain, visit is 1 or 3 or 4);
                    yield return StringArgument(noun, visit == 4);
                    yield return StringArgument(month, dated);
                    yield return dated ? new CodeInstruction(OpCodes.Ldloc, year) : new CodeInstruction(OpCodes.Ldc_I4_0);
                    yield return StringArgument(playerName, visit == 8);
                    instruction.operand = AccessTools.Method(typeof(ZoneVisitRecordPatch), nameof(Record));
                }
                yield return instruction;
                if (after.TryGetValue(instruction, out var capture))
                {
                    yield return new CodeInstruction(OpCodes.Dup);
                    yield return new CodeInstruction(OpCodes.Stloc, capture);
                }
            }
        }
    }

    internal static class HistoricJournalText
    {
        internal const string NameScope = "QudL10n.RightPanelLog.HistoricEntityName";
        internal const string FrameScope = "HallelujahJeff.QudZh.HistoricJournal";
        internal const string Heading = "[History of ";
        internal const string NoticeStart = "You note this piece of information in the {{W|";
        internal const string NoticeEnd = "}} section of your journal.";
        internal const string NoticeTemplate = NoticeStart + "=categoryName= > =entityName=" + NoticeEnd;

        internal static string Name(string source, string id)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(source))
                return source;
            if (id is "Joppa" or "Kyakukya" or "The Yd Freehold")
            {
                string key = id == "The Yd Freehold" ? "the Yd Freehold" : id;
                return Strings.TryGetString(NameScope, key, out string fixedName) ? fixedName : source;
            }
            string display = PlaceText.Present(source);
            if (display != source || string.IsNullOrEmpty(id))
                return display;
            return NameFromSnapshot(source, HistoryAPI.GetEntityCurrentSnapshot(id));
        }

        internal static string SnapshotName(string source, HistoricEntitySnapshot snapshot)
        {
            string display = PlaceText.Present(source);
            return display != source || string.IsNullOrEmpty(source) ? display : NameFromSnapshot(source, snapshot);
        }

        private static string NameFromSnapshot(string source, HistoricEntitySnapshot snapshot)
        {
            if (source == "unknown" && snapshot != null && !snapshot.TryGetProperty("name", out _))
                return Strings._S(NameScope, source);
            if (snapshot?.GetProperty("type") != "sultan"
                || !int.TryParse(snapshot.GetProperty("suffix"), NumberStyles.None, CultureInfo.InvariantCulture, out int suffix)
                || suffix < 1 || suffix > 3999)
                return source;
            string root = snapshot.GetProperty("nameRoot");
            if (source != root + " " + Grammar.GetRomanNumeral(suffix))
                return source;
            string localized = PlaceText.Present(root);
            if (localized == root || !Strings.TryGetString("QudL10n.RightPanelLog.HistoricSultanName",
                "=basename= =suffix.roman=", out string template) || string.IsNullOrEmpty(template))
                return source;
            return template.StartReplace().SetArgument("basename", localized, Silent: true)
                .SetArgument("suffix", suffix, Silent: true).ToString();
        }

        internal static string Notice(string[] parts, IBaseJournalEntry entry)
        {
            if (!QuestText.IsChinese || parts.Length != 5 || parts[0] != NoticeStart
                || parts[2] != " > " || parts[4] != NoticeEnd)
                return string.Concat(parts);
            string scope;
            string id;
            if (entry is JournalSultanNote sultan)
            {
                scope = "QudL10n.LOC-011417";
                id = sultan.SultanID;
            }
            else if (entry is JournalVillageNote village)
            {
                scope = "QudL10n.LOC-011418";
                id = village.VillageID;
            }
            else
                return string.Concat(parts);
            if (!Strings.TryGetString(scope, NoticeTemplate, out string template) || string.IsNullOrEmpty(template))
                return string.Concat(parts);
            return template.StartReplace().SetArgument("categoryName", Strings._S(JournalRecordText.TabScope, parts[1]), Silent: true)
                .SetArgument("entityName", Name(parts[3], id) ?? "", Silent: true).ToString();
        }
    }

    [HarmonyPatch(typeof(GetDisplayNameEvent), nameof(GetDisplayNameEvent.GetFor))]
    internal static class HistoricObjectNamePatch
    {
        private const string ShrinePrefix = "shrine to ";
        private static readonly Regex Period = new Regex(@"Period([1-6])(?:$| )", RegexOptions.CultureInvariant);

        private static string Sultan(string name, HistoricEntitySnapshot snapshot)
            => ClassicInterfaceText.Compact("QudL10n Markov fixed world name", HistoricJournalText.SnapshotName(name, snapshot));

        private static string Surface(string blueprint, string source)
        {
            (string key, string prefix) = blueprint switch
            {
                string id when id.StartsWith("SultanSarcophagus", StringComparison.Ordinal) => ("Sarcophagus", "imperial sarcophagus of "),
                string id when id.StartsWith("InnerSultanWall_", StringComparison.Ordinal) => ("Marble", "gilded marble from the sultanate of "),
                string id when id.StartsWith("SultanWall_", StringComparison.Ordinal)
                    || id.StartsWith("HighCapacityWiredSultanWall_", StringComparison.Ordinal) => ("Carved", "carved stone from the sultanate of "),
                _ => (null, null),
            };
            if (key == null || !source.StartsWith(prefix, StringComparison.Ordinal))
                return null;
            var match = Period.Match(blueprint);
            if (!match.Success)
                return null;
            var snapshot = HistoryAPI.GetSultanForPeriod(match.Groups[1].Value[0] - '0');
            string name = snapshot?.GetProperty("name");
            if (string.IsNullOrEmpty(name) || source != prefix + name
                || !ScopedStringLoadPatch.TryGet("QudL10n.HistoricalText.SultanSurface", key, out string frame))
                return null;
            return frame.StartReplace().SetArgument("sultan", Sultan(name, snapshot), Silent: true).ToString();
        }

        private static string Shrine(GameObject item, string source)
        {
            if (!source.StartsWith(ShrinePrefix, StringComparison.Ordinal) || item.GetPart<SultanShrine>() is not { RevealedEventID: >= 0 } shrine)
                return null;
            var snapshot = HistoryAPI.GetEvent(shrine.RevealedEventID)?.entity?.GetCurrentSnapshot();
            string name = snapshot?.GetProperty("name");
            if (string.IsNullOrEmpty(name))
                return null;
            string prefix = ShrinePrefix + name;
            string cognomen = "";
            if (source != prefix)
            {
                prefix += ", ";
                if (!source.StartsWith(prefix, StringComparison.Ordinal))
                    return null;
                cognomen = source[prefix.Length..];
                if (cognomen.Length == 0 || !snapshot.GetList("cognomen").Contains(cognomen))
                    return null;
            }
            string key = cognomen.Length == 0 ? "shrine to =sultanName=" : "shrine to =sultanName=, =cognomen=";
            if (!ScopedStringLoadPatch.TryGet("QudL10n.LOC-011637", key, out string frame))
                return null;
            return frame.StartReplace().SetArgument("sultanName", Sultan(name, snapshot), Silent: true)
                .SetArgument("cognomen", ClassicInterfaceText.Compact("Resheph Cognomen", PlaceText.Present(cognomen)), Silent: true).ToString();
        }

        private static void Prefix(GameObject Object, ref string Base, bool ForSort)
        {
            if (QuestText.IsChinese && !ForSort && Base != null && Base == Object?.Render?.DisplayName)
            {
                Base = Surface(Object.Blueprint, Base) ?? Shrine(Object, Base) ?? Base;
                if (Base.StartsWith(VillageBookReadingPatch.TitlePrefix, StringComparison.Ordinal)
                    && Object.GetPart<VillageHistoryBook>() is { } book && Base == book.Title)
                    Base = VillageBookReadingPatch.Title(book);
            }
        }
    }

    [HarmonyPatch(typeof(EskhindSonnetBook), nameof(EskhindSonnetBook.GetContents))]
    internal static class EskhindSonnetDisplayPatch
    {
        private const string Scope = "QudL10n.HistoricalText.EskhindSonnet";
        private static readonly (int First, int Second)[] Positions = { (0, 2), (1, 3), (5, 7), (6, 8), (10, 12), (11, 13), (15, 16) };

        private static void Postfix(EskhindSonnetBook __instance, ref List<BookPageInfo> __result)
        {
            if (!QuestText.IsChinese || __result?.Count != 1
                || __result[0] is not { Format: "Auto", Margins: "1,2,2,2", Text: string poem } page
                || !ScopedStringLoadPatch.TryGet(Scope, "CachedPage", out string frame))
                return;
            string title = __instance.GetTitle();
            if (page.Title != "{{W|a crumpled sheet of paper}}" && page.Title != title)
                return;
            string[] lines = poem.Replace("\r\n", "\n").Split('\n');
            if (lines.Length != 18 || lines[4] != "" || lines[9] != "" || lines[14] != "" || lines[17] != "")
                return;
            string firstChoice = null;
            for (int i = 0; i < Positions.Length; i++)
            {
                var (first, second) = Positions[i];
                string key = lines[first] + "\n" + lines[second];
                if (!ScopedStringLoadPatch.TryGet(Scope + ".Pair." + i.ToString(CultureInfo.InvariantCulture), key, out string pair))
                    return;
                string[] translated = pair.Split('\n');
                if (translated.Length != 3 || i == 1 && translated[0] == firstChoice)
                    return;
                if (i == 0)
                    firstChoice = translated[0];
                lines[first] = translated[1];
                lines[second] = translated[2];
            }
            string display = frame.StartReplace().SetArgument("poem", string.Join("\n", lines, 0, 17), Silent: true).ToString();
            __result = new List<BookPageInfo> { new BookPageInfo { Text = display + "\n", Title = title, Format = page.Format, Margins = page.Margins } };
        }
    }

    [HarmonyPatch]
    internal static class HistoricJournalNoticePatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(JournalSultanNote), nameof(JournalSultanNote.Reveal));
            yield return AccessTools.Method(typeof(JournalVillageNote), nameof(JournalVillageNote.Reveal));
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var name = AccessTools.Method(typeof(HistoryAPI), nameof(HistoryAPI.GetEntityName));
            var display = AccessTools.Method(typeof(IBaseJournalEntry), nameof(IBaseJournalEntry.DisplayMessage));
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var matches = Enumerable.Range(6, Math.Max(0, code.Count - 8)).Where(i => code[i].Calls(concat)
                && code[i - 6].Calls(name) && code[i - 2].LoadsConstant(HistoricJournalText.NoticeEnd)
                && code[i + 1].opcode == OpCodes.Ldnull && code[i + 2].Calls(display)).ToArray();
            if (matches.Length == 1)
            {
                var original = code[matches[0]];
                var note = new CodeInstruction(OpCodes.Ldarg_0);
                note.labels.AddRange(original.labels);
                original.labels.Clear();
                original.operand = AccessTools.Method(typeof(HistoricJournalText), nameof(HistoricJournalText.Notice));
                code.Insert(matches[0], note);
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(JournalScreen), nameof(JournalScreen.UpdateEntries))]
    internal static class ClassicHistoricJournalPatch
    {
        private static void Postfix(JournalScreen __instance, string selectedTab, List<string> ___categories, List<string> ___displayLines)
        {
            if (!QuestText.IsChinese || !Strings.TryGetString(HistoricJournalText.FrameScope, "Heading", out string frame)
                || (selectedTab != JournalScreen.STR_SULTANS && selectedTab != JournalScreen.STR_VILLAGES))
                return;
            string selected = __instance.selectedCategory;
            if (selected == null)
            {
                for (int i = 0; i < ___categories.Count && i < ___displayLines.Count; i++)
                    ___displayLines[i] = HistoricJournalText.Name(___displayLines[i], ___categories[i]);
            }
            else if (___displayLines.Count > 0)
            {
                string title = ___displayLines[0];
                string prefix = HistoricJournalText.Heading;
                if (title.Length <= prefix.Length || !title.StartsWith(prefix, StringComparison.Ordinal)
                    || !title.EndsWith("]", StringComparison.Ordinal))
                    return;
                string name = HistoricJournalText.Name(title.Substring(prefix.Length, title.Length - prefix.Length - 1), selected);
                ___displayLines[0] = frame.StartReplace().SetArgument("entityName", name, Silent: true).ToString();
            }
        }
    }

    internal static class ModernHistoricJournal
    {
        private sealed class Label
        {
            internal readonly string Source;
            internal readonly string Display;

            internal Label(string source, string display)
            {
                Source = source;
                Display = display;
            }
        }

        private static readonly ConditionalWeakTable<JournalLineData, Label> labels
            = new ConditionalWeakTable<JournalLineData, Label>();

        internal static JournalLineData Remember(IEnumerable<JournalLineData> lines, JournalLineData heading, string key)
        {
            var first = lines.FirstOrDefault();
            labels.Remove(heading);
            if (!QuestText.IsChinese || first == null)
                return first;
            string tab = heading.screen?.currentInfo?.Name;
            string original = heading.categoryName;
            string category = Missing(key, original, tab, lines);
            if (category == null && (tab == JournalScreen.STR_LOCATIONS || tab == JournalScreen.STR_OBSERVATIONS))
                category = JournalCategoryDisplayPatch.Heading(key, original);
            if (category != null && category != original)
            {
                labels.Add(heading, new Label(original, category));
                return first;
            }
            bool sultan = first.entry is JournalSultanNote;
            string id = first.entry switch
            {
                JournalSultanNote ruler => ruler.SultanID,
                JournalVillageNote village => village.VillageID,
                _ => null,
            };
            if (string.IsNullOrEmpty(id))
                return first;
            string source = HistoryAPI.GetEntityName(id);
            string display = HistoricJournalText.Name(source, id);
            if (!string.IsNullOrEmpty(display) && display != source)
            {
                if (sultan)
                    display = Strings._T("JournalStatusScreen History Of Sultan Category Label", "{{W|HISTORY OF =sultan|upper=}}")
                        .SetArgument("sultan", display).ToString();
                labels.Add(heading, new Label(heading.categoryName, display));
            }
            return first;
        }

        private static string Missing(string key, string original, string tab, IEnumerable<JournalLineData> lines)
        {
            bool sultan = tab == JournalScreen.STR_SULTANS;
            if (key != "Unknown" || (!sultan && original != key))
                return null;
            bool missing = tab switch
            {
                var name when name == JournalScreen.STR_LOCATIONS => lines.All(row => (row.entry as JournalMapNote)?.Category == null),
                var name when name == JournalScreen.STR_OBSERVATIONS => lines.All(row => row.entry?.LearnedFrom == null),
                var name when name == JournalScreen.STR_SULTANS => lines.All(row => row.entry is not JournalSultanNote note || HistoryAPI.GetEntityName(note.SultanID) == null),
                var name when name == JournalScreen.STR_VILLAGES => lines.All(row => row.entry is not JournalVillageNote note || HistoryAPI.GetEntityName(note.VillageID) == null),
                _ => false,
            };
            return missing && ScopedStringLoadPatch.TryGet("QudL10n.QuestJournal.MissingCategory", sultan ? "UnknownSultan" : "Unknown", out string label)
                ? label : null;
        }

        internal static string Title(JournalLineData heading)
            => QuestText.IsChinese && labels.TryGetValue(heading, out var label)
                && heading.categoryName == label.Source ? label.Display : heading.categoryName;
    }

    [HarmonyPatch(typeof(JournalMapNote.Categories), nameof(JournalMapNote.Categories.GetDisplayName))]
    internal static class JournalCategoryDisplayPatch
    {
        private static string Supplemental(string category) => QuestText.IsChinese && category != null
            && ScopedStringLoadPatch.TryGet("QudL10n.QuestJournal.JournalCategory", category, out string display) ? display : null;

        internal static string Heading(string key, string original)
        {
            if (key is "General" or "Miscellaneous")
                return JournalMapNote.Categories.GetDisplayName(key);
            return Supplemental(key) ?? original;
        }

        private static void Postfix(string Category, ref string __result)
        {
            if (Supplemental(Category) is string display)
                __result = NativeParameterReplacers.StripRoundMarks(display);
        }
    }

    [HarmonyPatch(typeof(JournalStatusScreen), nameof(JournalStatusScreen.UpdateViewFromData))]
    internal static class ModernHistoricGroupPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var add = AccessTools.Method(typeof(List<JournalLineData>), nameof(List<JournalLineData>.Add));
            var fields = AccessTools.Field(typeof(JournalStatusScreen), "rawLineData");
            var categories = AccessTools.Field(typeof(JournalStatusScreen), "usedCategories");
            var addKey = AccessTools.DeclaredMethod(typeof(List<string>), nameof(List<string>.Add));
            var matches = Enumerable.Range(5, Math.Max(0, code.Count - 5)).Where(i =>
                code[i].operand is MethodInfo method && method.DeclaringType == typeof(Enumerable)
                && method.Name == nameof(Enumerable.FirstOrDefault) && method.ReturnType == typeof(JournalLineData)
                && method.GetParameters().Length == 1 && code[i - 1].IsLdloc() && code[i - 2].Calls(add)
                && code[i - 3].IsLdloc() && code[i - 4].LoadsField(fields)).ToArray();
            if (matches.Length == 1)
            {
                int index = matches[0];
                int key = code.FindLastIndex(index - 1, op => op.LoadsField(categories));
                if (key < 0 || key + 2 >= index || !code[key + 1].IsLdloc() || !code[key + 2].Calls(addKey))
                    return code;
                var original = code[index];
                var heading = new CodeInstruction(code[index - 3].opcode, code[index - 3].operand);
                heading.labels.AddRange(original.labels);
                original.labels.Clear();
                original.operand = AccessTools.Method(typeof(ModernHistoricJournal), nameof(ModernHistoricJournal.Remember));
                code.InsertRange(index, new[] { heading, CodeInstruction.LoadLocal(code[key + 1].LocalIndex()) });
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(JournalStatusScreen), nameof(JournalStatusScreen.UpdateStatues))]
    internal static class JournalStatueNameDisplayPatch
    {
        internal static string Name(string source, HistoricEntitySnapshot snapshot) => !QuestText.IsChinese ? source
            : ClassicInterfaceText.Compact("QudL10n Markov fixed world name", HistoricJournalText.SnapshotName(source, snapshot));

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var text = AccessTools.DeclaredField(typeof(JournalSultanStatueLine), nameof(JournalSultanStatueLine.text));
            var write = AccessTools.Method(typeof(UITextSkin), nameof(UITextSkin.SetText), new[] { typeof(string) });
            var read = AccessTools.DeclaredMethod(typeof(HistoricEntitySnapshot), nameof(HistoricEntitySnapshot.GetProperty),
                new[] { typeof(string), typeof(string) });
            int source = code.FindIndex(op => op.LoadsConstant("<unknown>"));
            int sink = code.FindIndex(op => op.LoadsField(text));
            if (source >= 2 && sink > source && sink + 2 < code.Count && code[source - 1].LoadsConstant("name")
                && code[source - 2].IsLdloc() && code[source + 1].Calls(read) && code[source + 2].IsStloc()
                && code[sink + 1].IsLdloc() && code[sink + 1].LocalIndex() == code[source + 2].LocalIndex() && code[sink + 2].Calls(write))
                code.InsertRange(sink + 2, new[] { CodeInstruction.LoadLocal(code[source - 2].LocalIndex()),
                    CodeInstruction.Call(typeof(JournalStatueNameDisplayPatch), nameof(Name)) });
            return code;
        }
    }

    [HarmonyPatch(typeof(JournalLine), nameof(JournalLine.setData))]
    internal static class ModernHistoricLabelPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var category = AccessTools.Field(typeof(JournalLineData), nameof(JournalLineData.categoryName));
            var bind = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument),
                new[] { typeof(string), typeof(object), typeof(bool) });
            var reads = Enumerable.Range(2, Math.Max(0, code.Count - 4)).Where(i => code[i].LoadsField(category)
                && code[i - 1].IsLdloc() && code[i - 2].LoadsConstant("category")
                && code[i + 1].LoadsConstant(0) && code[i + 2].Calls(bind)).ToArray();
            if (reads.Length == 2)
            {
                var title = AccessTools.Method(typeof(ModernHistoricJournal), nameof(ModernHistoricJournal.Title));
                foreach (int index in reads)
                {
                    code[index].opcode = OpCodes.Call;
                    code[index].operand = title;
                }
            }
            return code;
        }
    }
}
