namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Text.RegularExpressions;
    using Genkit;
    using HarmonyLib;
    using HistoryKit;
    using Qud.API;
    using XRL;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Parts;
    using XRL.World.Parts.Mutation;
    using XRL.World.Text;

    [HarmonyPatch(typeof(Leveler), nameof(Leveler.RapidAdvancement))]
    internal static class RapidAdvancementDisplayPatch
    {
        private const string Scope = "QudL10n.Character.RapidAdvancement";
        private const string Offer = "Your genome enters an excited state! Would you like to spend {{rules|4}} mutation points to buy ";
        private const string Picker = "Choose a physical ";
        private const string None = "You have no physical ";
        private const string Result = "You have rapidly advanced ";

        private static string Prompt(string start, string originalTerm, string end, string term)
        {
            if (QuestText.IsChinese)
            {
                string key = start == Offer ? "Offer" : start == Picker ? "PickPhysical" : "None";
                string shown = CharacterSheetText.Frame(Scope, key, ("term", CharacterSheetText.MutationTerm(term)));
                if (shown != null)
                    return shown;
            }
            return string.Concat(start, originalTerm, end);
        }

        private static string Advanced(string[] pieces, int amount)
            => (QuestText.IsChinese ? CharacterSheetText.Frame(Scope, "Advanced", ("mutation", pieces[1]),
                ("amount", amount.ToString()), ("rank", pieces[5])) : null) ?? string.Concat(pieces);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var concatArray = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var host = typeof(RapidAdvancementDisplayPatch);
            foreach (string start in new[] { Offer, Picker, None, Result })
            {
                int anchor = code.FindIndex(op => op.LoadsConstant(start));
                if (anchor < 0 || code.FindLastIndex(op => op.LoadsConstant(start)) != anchor)
                    continue;
                bool success = start == Result;
                int site = code.FindIndex(anchor + 1, op => op.Calls(success ? concatArray : concat));
                if (site < 0)
                    continue;
                code[site].operand = AccessTools.DeclaredMethod(host, success ? nameof(Advanced) : nameof(Prompt));
                code.Insert(site, (success ? CodeInstruction.LoadArgument(0) : CodeInstruction.LoadLocal(0)).MoveLabelsFrom(code[site]));
            }
            return code;
        }
    }

    internal static class MutationWorkflowText
    {
        internal const string Ui = "QudL10n.Character.Mutations";
        private const string Rank = "QudL10n.Character.MutationRank";
        private const string Journal = "QudL10n.LOC-006358";
        private const string GospelScope = "QudL10n.RightPanelLog.LOC-006360";
        private const string GospelKey = "While wandering =place=, =historyName= stumbled upon a clan of =bearers=. Because of =playerNamePossessive= =quality=, they accepted =acceptedObjective= into their fold and taught =taughtObjective= their secrets.";
        private const string MuralKey = "<spice.commonPhrases.oneStarryNight.!random.capitalize>, =historyName= manifested a latent power inside =objective= and joined the divine ranks of =bearer=.";
        private const string AccomplishmentKey = "Your genome destabilized and you gained the =mutationName= =mutationTerm=.";
        private const string AccomplishmentStart = "Your genome destabilized and you gained the ";
        private static readonly Regex Answer = new Regex(@"It will cost \{\{C\|1\}\} mutation point to increase (?<name>[^\n]+)'s rank by 1\.\nDo you wish to increase this (?<term>[^\n]+) rank\?\z");
        private static readonly Regex Increase = new Regex(@"\AYou have increased (?<name>[^\n]+) base rank to \{\{C\|(?<rank>\d+)\}\}!");
        private static readonly Regex Blocked = new Regex(@"\{\{C\|You (?:(?<empty>do not have enough mutation points to increase that) (?<term>[^\n]+) rank\.|may not advance this (?<term>[^\n]+) rank yet\.)\}\}\z");
        private static readonly Regex ChoiceFrame = new Regex(@"\AChoose (?:an? )?(?<term>[^\n]+)\.\z");
        private static readonly Regex PickResult = new Regex(@"\A(?:You gain (?<name>[^\n]+)!|You have all available (?<term>[^\n]+)\.)\z");
        private static readonly Regex Missing = new Regex(@"\A<Does level (?<rank>-?\d+) stuff>\z");
        private static readonly Regex Mural = new Regex(@"\A<spice\.commonPhrases\.oneStarryNight\.!random\.capitalize>, =name= manifested a latent power inside .+? and joined the divine ranks of (?<bearer>.+)\.\z");
        private static readonly Regex Gospel = new Regex(@"\AWhile wandering (?<place>.+?), =name= stumbled upon a clan of (?<bearer>.+?)\. Because of .+? (?<quality><spice\.elements\.[^<>]+\.quality\.!random>), they accepted .+? into their fold and taught .+? their secrets\.\z");
        private const string IncreaseBy = @"+ This (?<term>.+?) rank is increased by (?<amount>-?\d+)";
        private const string Raised = IncreaseBy + " due to ";
        private static readonly (string Key, Regex Pattern)[] Reasons =
        {
            Rule("NotInnate", @"* You do not possess this (?<term>.+?) inherently, and so you cannot advance its rank\."),
            Rule("BaseRank", @"* This (?<term>.+?) base rank is (?<rank>-?\d+)\."),
            Rule("Adrenaline", Raised + @"your high adrenaline\."),
            Rule("AttributeBonus", Raised + @"your high (?<attribute>.+)\."),
            Rule("AttributePenalty", @"- This (?<term>.+?) rank is decreased by (?<amount>\d+) due to your low (?<attribute>.+)\."),
            Rule("CategoryBonus", @"+ All your (?<category>\{\{.+\}\}) (?<term>[^ ]+) ranks are increased by (?<amount>\d+)\."),
            Rule("CategoryPenalty", @"- All your (?<category>\{\{.+\}\}) (?<term>[^ ]+) ranks are decreased by (?<amount>\d+)\."),
            Rule("AllBonus", @"+ All your (?<term>.+?)' ranks are increased by (?<amount>\d+)\."),
            Rule("AllPenalty", @"- All your (?<term>.+?)' ranks are decreased by (?<amount>\d+)\."),
            Rule("RapidAdvancement", IncreaseBy + @" due to being rapidly advanced (?<times>\d+) times?\."),
            Rule("Cooking", Raised + @"a metabolizing effect\."),
            Rule("Tonic", Raised + @"a tonic effect\."),
            Rule("Equipment", Raised + @"your equipped item, (?<source>.*)\."),
            Rule("OtherSource", Raised + @"your (?<source>.*)\."),
            Rule("External", Raised + @"(?<source>.*)\."),
            Rule("MinimumRank", @"+ (?<term>.+?) ranks cannot be reduced below 1\."),
            Rule("LevelCap", @"- This (?<term>.+?) rank is capped at (?<rank>\d+) due to your level\."),
        };

        private static (string, Regex) Rule(string key, string pattern) => (key, new Regex(@"\A\" + pattern + @"\z"));

        private static string Frame(string scope, string key, params (string Name, string Value)[] args)
            => CharacterSheetText.Frame(scope, key, args);

        private static string NonPossessive(string value)
        {
            int end = value.Length;
            while (end >= 2 && value[end - 2] == '}' && value[end - 1] == '}')
                end -= 2;
            string name = value[..end];
            return (name.EndsWith("'s", StringComparison.Ordinal) ? name[..^2] : name.TrimEnd('\'')) + value[end..];
        }

        private static string Term(string value) => CharacterSheetText.MutationTerm(value);

        internal static string Literal(string raw) => QuestText.IsChinese ? Frame(Ui, raw) ?? raw : raw;

        internal static string Detail(string raw)
        {
            if (!QuestText.IsChinese || raw == null)
                return raw;
            var match = Answer.Match(raw);
            if (match.Success)
                return Join(Frame(Ui, "AdvanceCost", ("mutation", match.Groups["name"].Value),
                    ("term", Term(NonPossessive(match.Groups["term"].Value)))));
            match = Increase.Match(raw);
            if (match.Success)
                return Join(Frame(Ui, "Advanced", ("mutation", NonPossessive(match.Groups["name"].Value)), ("level", match.Groups["rank"].Value)));
            match = Blocked.Match(raw);
            return match.Success ? Join(Frame(Ui, match.Groups["empty"].Success ? "InsufficientPoints" : "RankCapped",
                ("term", Term(NonPossessive(match.Groups["term"].Value))))) : raw;

            string Join(string translated)
                => translated == null ? raw : raw[..match.Index] + translated + raw[(match.Index + match.Length)..];
        }

        internal static string Choice(string raw)
        {
            var match = QuestText.IsChinese ? ChoiceFrame.Match(raw) : Match.Empty;
            return match.Success ? Frame(Ui, "Choose", ("term", Term(match.Groups["term"].Value))) ?? raw : raw;
        }

        internal static string Result(string raw)
        {
            var match = QuestText.IsChinese ? PickResult.Match(raw) : Match.Empty;
            if (!match.Success)
                return raw;
            return (match.Groups["name"].Success
                ? Frame("QudL10n.RightPanelLog.LOC-006355", "Statement", ("mutation", match.Groups["name"].Value))
                : Frame("QudL10n.RightPanelLog.LOC-006364", "Statement", ("term", Term(match.Groups["term"].Value)))) ?? raw;
        }

        internal static string Fallback(string raw)
        {
            if (!QuestText.IsChinese || raw == null)
                return raw;
            if (raw == "<description>")
                return Frame(Rank, raw) ?? raw;
            var match = Missing.Match(raw);
            return match.Success ? Frame(Rank, "MissingLevelDetails", ("rank", match.Groups["rank"].Value)) ?? raw : raw;
        }

        internal static string Reason(string color, string raw)
        {
            if (!QuestText.IsChinese)
                return raw;
            foreach (var (key, pattern) in Reasons)
            {
                var match = pattern.Match(raw);
                if (!match.Success)
                    continue;
                string Read(string name) => match.Groups[name].Value;
                string source = Read("source"), attribute = Read("attribute"), category = Read("category"), amount = Read("amount");
                string sign = color == "R" ? "-" : "+";
                if (key == "OtherSource" && sign == "-")
                    amount = "-" + amount;
                if (key == "External" && source.EndsWith(" chord", StringComparison.Ordinal)
                    && Frame(Rank, "ChordSuffix") is string chord)
                    source = NonPossessive(source[..^6]) + chord;
                return Frame(Rank, key, ("term", Term(NonPossessive(Read("term")))), ("attribute", CharacterSheetText.StatName(attribute) ?? attribute),
                    ("category", category), ("source", source), ("rank", Read("rank")), ("amount", amount), ("times", Read("times")), ("sign", sign)) ?? raw;
            }
            return raw;
        }

        internal static string RenderAccomplishment(string raw, string term)
        {
            string tail = " " + term + ".";
            if (!QuestText.IsChinese || !raw.StartsWith(AccomplishmentStart, StringComparison.Ordinal) || !raw.EndsWith(tail, StringComparison.Ordinal)
                || raw.Length <= AccomplishmentStart.Length + tail.Length)
                return raw;
            return Frame(Journal, AccomplishmentKey, ("mutationName", raw[AccomplishmentStart.Length..^tail.Length]),
                ("mutationTerm", Term(term))) ?? raw;
        }

        internal static string RenderMural(string raw)
        {
            var match = QuestText.IsChinese ? Mural.Match(raw) : Match.Empty;
            return match.Success ? Frame(Journal, MuralKey, ("historyName", "=name="), ("bearer", match.Groups["bearer"].Value)) ?? raw : raw;
        }

        internal static string RenderGospel(string raw)
        {
            var match = QuestText.IsChinese ? Gospel.Match(raw) : Match.Empty;
            if (!match.Success)
                return raw;
            string place = match.Groups["place"].Value;
            string direction = place == "under the salt sun" ? Frame(GospelScope, "UnderSaltSun")
                : place.StartsWith("around ", StringComparison.Ordinal) ? Frame(GospelScope, "InTerrain", ("terrain", place[7..])) : null;
            return direction == null ? raw : Frame(GospelScope, GospelKey, ("placeZh", direction), ("historyName", "=name="),
                ("bearers", match.Groups["bearer"].Value), ("quality", match.Groups["quality"].Value)) ?? raw;
        }
    }

    [HarmonyPatch]
    internal static class MutationWorkflowPatch
    {
        private static readonly MethodInfo Detail = AccessTools.Method(typeof(StatusScreen), nameof(StatusScreen.ShowMutationPopup));
        private static readonly MethodInfo Rank = AccessTools.DeclaredMethod(typeof(StatusScreen), "AppendRankBoost");
        private static readonly MethodInfo Buy = AccessTools.Method(typeof(StatusScreen), nameof(StatusScreen.BuyRandomMutation));

        private static IEnumerable<MethodBase> TargetMethods() => new[] { Detail, Rank, Buy };

        private static void ShowDetail(string text, string title, string sound, bool copy, bool capitalize, bool dim, bool log, Location2D location)
            => Popup.Show(MutationWorkflowText.Detail(text), title, sound, copy, capitalize, dim, log, location);

        private static DialogResult Ask(string text, string sound, bool escape, DialogResult answer, Action<DialogResult> callback)
            => Popup.ShowYesNo(MutationWorkflowText.Detail(text), sound, escape, answer, callback);

        private static void ShowResult(string text, string title, string sound, bool copy, bool capitalize, bool dim, bool log, Location2D location)
            => Popup.Show(MutationWorkflowText.Result(text), title, sound, copy, capitalize, dim, log, location);

        private static TextBuilder Colored(TextBuilder builder, string color, string reason)
            => builder.AppendColored(color, MutationWorkflowText.Reason(color, reason));

        private static string Expand(string raw, Random random)
            => HistoricStringExpander.ExpandString(MutationWorkflowText.RenderMural(raw), random);

        private static void Record(string text, string mural, string gospel, string aggregateWith, string category,
            MuralCategory muralCategory, MuralWeight muralWeight, string secretId, long time, bool revealed, string term)
            => JournalAPI.AddAccomplishment(MutationWorkflowText.RenderAccomplishment(text, term), mural,
                MutationWorkflowText.RenderGospel(gospel), aggregateWith, category, muralCategory, muralWeight, secretId, time, revealed);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator, MethodBase __originalMethod)
        {
            var code = instructions.ToList();
            var popup = AccessTools.Method(typeof(Popup), nameof(Popup.Show));
            var question = AccessTools.Method(typeof(Popup), nameof(Popup.ShowYesNo));
            var colored = AccessTools.Method(typeof(Extensions), nameof(Extensions.AppendColored),
                new[] { typeof(TextBuilder), typeof(string), typeof(string) });
            var literal = AccessTools.Method(typeof(MutationWorkflowText), nameof(MutationWorkflowText.Literal));

            if (__originalMethod != Buy)
            {
                foreach (var op in code)
                {
                    if (__originalMethod == Detail && (op.Calls(popup) || op.Calls(question)))
                        op.operand = AccessTools.Method(typeof(MutationWorkflowPatch), op.Calls(question) ? nameof(Ask) : nameof(ShowDetail));
                    if (__originalMethod == Rank && op.Calls(colored))
                        op.operand = AccessTools.Method(typeof(MutationWorkflowPatch), nameof(Colored));
                    yield return op;
                    if (__originalMethod == Detail && (op.LoadsConstant("{{w|This rank}}:\n") || op.LoadsConstant("\n\n{{w|Next rank}}:\n")))
                        yield return new CodeInstruction(OpCodes.Call, literal);
                }
                yield break;
            }

            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var term = AccessTools.Method(typeof(GetMutationTermEvent), nameof(GetMutationTermEvent.GetFor), new[] { typeof(GameObject), typeof(BaseMutation) });
            var journal = AccessTools.Method(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment));
            var expand = AccessTools.Method(typeof(HistoricStringExpander), nameof(HistoricStringExpander.ExpandString), new[] { typeof(string), typeof(Random) });
            int choiceStart = code.FindIndex(op => op.LoadsConstant("Choose "));
            int choiceEnd = choiceStart < 0 ? -1 : code.FindIndex(choiceStart + 1, op => op.Calls(concat));
            var terms = code.Where(op => op.Calls(term)).ToArray();
            var records = code.Where(op => op.Calls(journal)).ToArray();
            bool useRecord = terms.Length == 1 && records.Length == 1 && PlaceNameGenerationPatch.Unlabelled(records[0])
                && code.Count(op => op.Calls(expand)) == 1;
            var termLocal = useRecord ? generator.DeclareLocal(typeof(string)) : null;
            for (int i = 0; i < code.Count; i++)
            {
                var op = code[i];
                bool capture = useRecord && op == terms[0];
                if (op.Calls(popup))
                    op.operand = AccessTools.Method(typeof(MutationWorkflowPatch), nameof(ShowResult));
                if (useRecord && op.Calls(expand))
                    op.operand = AccessTools.Method(typeof(MutationWorkflowPatch), nameof(Expand));
                if (useRecord && op == records[0])
                {
                    yield return new CodeInstruction(OpCodes.Ldloc, termLocal);
                    op.operand = AccessTools.Method(typeof(MutationWorkflowPatch), nameof(Record));
                }
                yield return op;
                if (capture)
                {
                    yield return new CodeInstruction(OpCodes.Dup);
                    yield return new CodeInstruction(OpCodes.Stloc, termLocal);
                }
                if (i == choiceEnd)
                    yield return new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(MutationWorkflowText), nameof(MutationWorkflowText.Choice)));
                if (op.LoadsConstant("{{G| + grow a new body part}}"))
                    yield return new CodeInstruction(OpCodes.Call, literal);
            }
        }
    }

    [HarmonyPatch]
    internal static class MutationFallbackPatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(BaseMutation), nameof(BaseMutation.GetDescription)),
            AccessTools.DeclaredMethod(typeof(BaseMutation), nameof(BaseMutation.GetLevelText)),
        };

        private static void Postfix(ref string __result) => __result = MutationWorkflowText.Fallback(__result);
    }
}
