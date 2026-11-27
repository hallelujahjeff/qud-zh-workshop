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
    using Qud.UI;
    using XRL;
    using XRL.Language;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Anatomy;
    using XRL.World.Parts;
    using XRL.World.Parts.Mutation;
    using XRL.World.Text;
    using XRL.World.Text.Attributes;
    using XRL.World.Text.Delegates;

    [HarmonyPatch(typeof(CharacterStatusScreen), nameof(CharacterStatusScreen.HandleHighlightMutation))]
    internal static class MutationHighlightRankPatch
    {
        private static string RankText(string format, object level)
            => QuestText.IsChinese
                ? Strings._T("CharacterStatusScreen MutationRankText", "{{G|RANK =level=/10}}")
                    .SetArgument("level", level).ToString()
                : string.Format(format, level);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            int format = code.FindIndex(op => op.LoadsConstant("{{{{G|RANK {0}/10}}}}"));
            var method = AccessTools.DeclaredMethod(typeof(string), nameof(string.Format), new[] { typeof(string), typeof(object) });
            int call = format < 0 ? -1 : code.FindIndex(format + 1, op => op.Calls(method));
            if (call > format && call <= format + 6 && code.FindLastIndex(op => op.Calls(method)) == call)
                code[call].operand = AccessTools.DeclaredMethod(typeof(MutationHighlightRankPatch), nameof(RankText));
            return code;
        }
    }

    [HarmonyPatch(typeof(Mutations), nameof(Mutations.AddChimericBodyPart))]
    internal static class ChimericGrowthMessagePatch
    {
        private const string Scope = "QudL10n.LOC-004454";
        private const string Frame = "=partReference= grows out of =possessive= =attachmentName=!";

        private static string Display(string[] pieces, BodyPart part, Mutations mutations, BodyPart attachment)
        {
            if (QuestText.IsChinese)
            {
                string prefix = part.Mass ? "Some " : part.Plural ? "A set of " : "";
                if (ScopedStringLoadPatch.TryGet(Scope, prefix + Frame, out string localized))
                    return localized.StartReplace()
                        .SetArgument("partReference", prefix.Length == 0 ? pieces[0] : part.Name, Silent: true)
                        .SetArgument("possessive", pieces[2], Silent: true)
                        .SetArgument("attachmentName", pieces[4], Silent: true)
                        .SetArgument("newPart", part, Silent: true)
                        .SetArgument("attachment", attachment, Silent: true)
                        .SetArgument("actor", mutations.ParentObject, Silent: true).ToString();
            }
            return string.Concat(pieces);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var mass = AccessTools.PropertyGetter(typeof(BodyPart), nameof(BodyPart.Mass));
            var plural = AccessTools.PropertyGetter(typeof(BodyPart), nameof(BodyPart.Plural));
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var emit = AccessTools.Method(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.EmitMessage),
                new[] { typeof(string), typeof(char), typeof(bool), typeof(bool), typeof(bool), typeof(GameObject), typeof(GameObject), typeof(string) });
            int anchor = code.FindIndex(op => op.LoadsConstant(" grows out of "));
            if (anchor < 0 || code.FindLastIndex(op => op.LoadsConstant(" grows out of ")) != anchor)
                return code;
            int massSite = code.FindLastIndex(anchor, op => op.Calls(mass));
            int pluralSite = code.FindLastIndex(anchor, op => op.Calls(plural));
            int site = code.FindIndex(anchor + 1, op => op.Calls(concat));
            if (massSite < 1 || pluralSite <= massSite || site < 0 || site + 8 >= code.Count
                || !code[massSite - 1].IsLdloc() || code[pluralSite - 1].opcode != code[massSite - 1].opcode
                || !Equals(code[pluralSite - 1].operand, code[massSite - 1].operand)
                || !code[site + 8].Calls(emit) || !PlaceNameGenerationPatch.Unlabelled(code[site]))
                return code;
            code[site].operand = AccessTools.DeclaredMethod(typeof(ChimericGrowthMessagePatch), nameof(Display));
            code.InsertRange(site, new[]
            {
                code[massSite - 1].Clone(), new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldarg_3),
            });
            return code;
        }
    }

    [HarmonyPatch(typeof(Leveler), nameof(Leveler.RapidAdvancement))]
    internal static class RapidAdvancementDisplayPatch
    {
        private const string Scope = "QudL10n.Character.RapidAdvancement";
        private const string EmptyScope = "QudL10n.RightPanelLog.LOC-003147";
        private const string Offer = "Your genome enters an excited state! Would you like to spend {{rules|4}} mutation points to buy ";
        private const string Picker = "Choose a physical ";
        private const string None = "You have no physical ";
        private const string Result = "You have rapidly advanced ";

        private static string Prompt(string start, string originalTerm, string end, string term)
        {
            if (QuestText.IsChinese)
            {
                if (start == None)
                {
                    string variant = term switch {
                        "mutation" or "变异" => "Mutation",
                        "module" or "模块" => "Module",
                        _ => "Other",
                    };
                    string empty = CharacterSheetText.Frame(EmptyScope, variant, ("term", term));
                    if (empty != null)
                        return empty;
                }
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
        private static readonly Regex Gospel = new Regex(@"\AWhile wandering (?<place>.+?), =name= stumbled upon a clan of (?<bearer>.+?)\. Because of .+? (?<quality><spice\.elements\.(?<domain>[^<>]+)\.quality\.!random>), they accepted .+? into their fold and taught .+? their secrets\.\z");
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
                return Frame(Rank, key, ("term", Term(NonPossessive(Read("term")))), ("attribute", CharacterSheetText.StatName(attribute) ?? attribute),
                    ("category", category), ("source", source), ("rank", Read("rank")), ("amount", amount), ("times", Read("times")), ("sign", sign)) ?? raw;
            }
            return raw;
        }

        internal static string ExternalReason(string raw, BaseMutation mutation, Mutations.MutationModifierTracker tracker, string term)
        {
            if (!QuestText.IsChinese)
                return raw;
            string source = tracker.sourceName ?? "";
            if (mutation.ParentObject.GetPart<AgolgotChord>() is AgolgotChord chord && chord.MultipleArmsID == tracker.id
                && ClassicInterfaceText.Find(Rank, "ChordSuffix") is string suffix)
                source = chord.SourceName + NativeParameterReplacers.StripRoundMarks(suffix);
            return Frame(Rank, "External", ("term", Term(term)), ("amount", tracker.bonus.ToString()), ("source", source)) ?? raw;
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
            if (direction == null)
                return raw;
            string domain = match.Groups["domain"].Value;
            string quality = HistoricSpice.root["nativeTemplateReview"]?["elements"]?[domain]?["quality"] is { HasValues: true }
                ? $"<spice.nativeTemplateReview.elements.{domain}.quality.!random>"
                : match.Groups["quality"].Value;
            return Frame(GospelScope, GospelKey, ("placeZh", direction), ("historyName", "=name="),
                ("bearers", match.Groups["bearer"].Value), ("quality", quality)) ?? raw;
        }
    }

    [HarmonyPatch(typeof(BaseMutation), "CalcLevel", typeof(bool))]
    internal static class MutationExternalRankArchivePatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var source = AccessTools.DeclaredField(typeof(Mutations.MutationModifierTracker), nameof(Mutations.MutationModifierTracker.sourceName));
            var reason = AccessTools.DeclaredField(typeof(BaseMutation.LevelCalculation), nameof(BaseMutation.LevelCalculation.reason));
            var possessive = AccessTools.DeclaredMethod(typeof(Grammar), nameof(Grammar.MakePossessive), new[] { typeof(string) });
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            int at = code.FindIndex(op => op.LoadsConstant(" due to "));
            if (at < 20 || at + 12 >= code.Count || code.FindLastIndex(op => op.LoadsConstant(" due to ")) != at
                || !code[at + 4].IsLdloc() || !code[at + 5].LoadsField(source) || !code[at + 11].Calls(concat)
                || !code[at + 12].StoresField(reason) || !PlaceNameGenerationPatch.Unlabelled(code[at + 12]))
                return code;
            int nominal = code.FindLastIndex(at, op => op.Calls(possessive)) - 1;
            if (nominal < at - 20 || !code[nominal].IsLdloc())
                return code;
            code.InsertRange(at + 12, new[] {
                CodeInstruction.LoadArgument(0),
                new CodeInstruction(code[at + 4].opcode, code[at + 4].operand),
                new CodeInstruction(code[nominal].opcode, code[nominal].operand),
                CodeInstruction.Call(typeof(MutationWorkflowText), nameof(MutationWorkflowText.ExternalReason)),
            });
            return code;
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
    internal static class ArchivedMutationFixedTextPatch
    {
        private const string Scope = "QudNativeReview Mutation ";
        private static readonly string[] Descriptions =
        {
            "AcidSlimeGlands", "Astral", "Burrowing", "ColdAbsorption", "ConfusionBreather", "CorrosiveBreather",
            "CrungleGaze", "Crystallinity", "Decarbonizer", "DefensiveChromatophores", "FearAura", "FireBreather",
            "FreezeBreath", "FrostWebs", "Gigantism", "HeightenedEgo", "HeightenedIntelligence", "HeightenedWillpower",
            "Hemophilia", "IceBreather", "Invisibility", "IrisdualBeam", "MagneticPulse", "MultiHorns", "NormalityBreather",
            "PackRat", "PoisonBreather", "ShameBreather", "Skittish", "SleepBreather", "SlogGlands", "StickyTongue",
            "StoneGaze", "StunBreather", "Telekinesis", "UnwelcomeGermination", "WallWalker", "WaveformWorm", "WeakHeart",
        };
        private static readonly string[] Levels =
        {
            "AcidSlimeGlands", "Crystallinity", "Gigantism", "LiquidFont", "LiquidSpitter", "SpiderWebs", "SporePuffer",
        };

        private static IEnumerable<MethodBase> TargetMethods()
        {
            var assembly = typeof(BaseMutation).Assembly;
            string prefix = typeof(BaseMutation).Namespace + ".";
            foreach (string name in Descriptions)
                yield return AccessTools.DeclaredMethod(assembly.GetType(prefix + name, throwOnError: true),
                    nameof(BaseMutation.GetDescription), Type.EmptyTypes);
            foreach (string name in Levels)
                yield return AccessTools.DeclaredMethod(assembly.GetType(prefix + name, throwOnError: true),
                    nameof(BaseMutation.GetLevelText), new[] { typeof(int) });
        }

        private static void Postfix(MethodBase __originalMethod, ref string __result)
        {
            if (!QuestText.IsChinese || __result == null)
                return;
            string field = __originalMethod.Name == nameof(BaseMutation.GetDescription) ? "Description" : "LevelText";
            if (ScopedStringLoadPatch.TryGet(Scope + __originalMethod.DeclaringType.Name + " " + field, __result, out string text))
                __result = text;
        }
    }

    [HarmonyPatch]
    internal static class ArchivedMutationLevelTextPatch
    {
        private const string Scope = "QudNativeReview Mutation ";
        private const string Cone = "Cone length: =reach= tiles\nCone angle: =angle= degrees\nCooldown: 15 rounds\n";
        private const string Gaze = "You can gaze {{rules|=reach=}} squares after a =delay=-turn warmup and ";
        private const string GazeCooldown = "\nCooldown: {{rules|=cooldown=}} rounds";
        private static readonly Dictionary<Type, string> Templates = new()
        {
            [typeof(Burrowing)] = "Cooldown: =cooldown= rounds\n",
            [typeof(ColdAbsorption)] = "Immune to heat damage\n=percent|wrap:Whenever you would have taken cold damage, you heal for : of that damage instead=",
            [typeof(ConfusionBreather)] = "Breathes confusion gas in a cone.\n" + Cone,
            [typeof(CorrosiveBreather)] = "Breathes corrosive gas in a cone.\n" + Cone,
            [typeof(CrungleGaze)] = Gaze + "send your target to a waking dream." + GazeCooldown,
            [typeof(Decarbonizer)] = "Shoots a beam with a 3-round windup that dismembers the limbs of its targets.\nBeam distance: {{rules|=reach=}} spaces\nCooldown: =cooldown= rounds",
            [typeof(DefensiveChromatophores)] = "You can't act while scintillating.\nConfuses nearby hostile creatures per Confusion rank =rank=.\nDuration: 5 rounds\nCooldown: 200 rounds",
            [typeof(FearAura)] = "You cause adjacent creatures to flee in terror.\nCooldown: =cooldown= rounds\nAdditionally, you sometimes scare creatures passively.",
            [typeof(FireBreather)] = "Breathes fire in a cone.\nDamage: =damage=\n" + Cone + "=changes.if:Increased temperature|rules=",
            [typeof(FreezeBreath)] = "Emits a =reach=-square ray of frost in the direction of your choice\nCooldown: 30 rounds\nDamage: =damage=\nCannot wear face accessories",
            [typeof(HeightenedEgo)] = "=bonus= Ego\nCreatures within a radius of =radius= are alerted to your presence [unimplemented]\n"
                + "=current.if:Small chance to frighten an adjacent enemy [unimplemented]==increase.if:Increased chance to frighten an adjacent enemy [unimplemented]=",
            [typeof(HeightenedIntelligence)] = "=bonus= Intelligence\n=penalty= Ego\n"
                + "=current.if:Small chance to reveal the entire map in a flash of insight==increase.if:Increased chance to reveal the entire map in a flash of insight=",
            [typeof(HeightenedWillpower)] = "=bonus= Willpower\n"
                + "=current.if:Small chance that you stubbornly refuse to flee from a fight [unimplemented]==flee.if:Increased chance that you stubbornly refuse to flee from a flight=\n"
                + "=current.if:Small chance when you are injured to ignore all damage for the next 5 rounds [unimplemented]==ignore.if:Increased chance when you are injured to ignore all damage for the next 5 rounds [unimplemented]=",
            [typeof(IceBreather)] = "Breathes ice in a cone.\nDamage: =damage=\n" + Cone + "=changes.if:Decreased temperature.=",
            [typeof(IrisdualBeam)] = "Fires {{rules|=beams=}} beams at random enemies every round for {{rules|=duration=}} rounds\nCooldown: {{rules|=cooldown=}} rounds",
            [typeof(MagneticPulse)] = "After a one-round warmup, you emit a pulse with radius =radius= that attempts to pull metal objects toward you, including metal gear equipped on creatures.\nCooldown: =cooldown= rounds\n",
            [typeof(MultiHorns)] = "20% chance on melee attack to gore your opponent\nDamage increment: =damage=\n"
                + "=changed.if:Increased bleeding save difficulty and intensity|rules==same.if:Goring attacks may cause bleeding=\n"
                + "=armor= AV\nCannot wear helmets\nCan launch into a destructive charge after a one round warm-up.\nCharge distance: =reach=",
            [typeof(NormalityBreather)] = "Breathes normality gas in a cone.\n" + Cone,
            [typeof(PoisonBreather)] = "Breathes poison gas in a cone.\n" + Cone,
            [typeof(ShameBreather)] = "Breathes shame gas in a cone.\n" + Cone,
            [typeof(SleepBreather)] = "Breathes sleep gas in a cone.\n" + Cone,
            [typeof(StickyTongue)] = "You pull the nearest creature toward you.\nRange: =reach=\nCooldown: =cooldown= rounds",
            [typeof(StoneGaze)] = Gaze + "turn targets to stone." + GazeCooldown,
            [typeof(StunBreather)] = "Breathes stun gas in a cone.\n" + Cone,
            [typeof(Telekinesis)] = "You can manipulate objects at a distance and perform some physical tasks with your mind while immobilized.\nRange: =reach= squares\nTelekinetic Strength: =strength=\n",
            [typeof(UrchinBelcher)] = "You belch urchins in a nearby area.\nNumber of urchins: 1d2+=extra= \nRange: =reach=\nRadius: =radius=\nCooldown: =cooldown= rounds\n",
            [typeof(WaveformWorm)] = "You dash in a direction, dealing damage to creatures you pass through.\nRange: =reach=\nDamage: =damage=\nCooldown: =cooldown= rounds\n",
        };

        private static readonly Regex HornsLevelText = new(
            @"\A20% chance on melee attack to gore your opponent\nDamage increment: (?<damage>(?:2d[3-8])?)\n"
            + @"(?:(?<changed>\{\{rules\|Increased bleeding save difficulty and intensity\}\})|Goring attacks may cause bleeding)\n"
            + @"(?<armor>[+-]?\d+) AV\nCannot wear helmets\nCan launch into a destructive charge after a one round warm-up\.\nCharge distance: (?<reach>[+-]?\d+)\z",
            RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture);

        private static IEnumerable<MethodBase> TargetMethods() => Templates.Keys.Select(type =>
            AccessTools.DeclaredMethod(type, nameof(BaseMutation.GetLevelText), new[] { typeof(int) }));

        private static bool Prefix(BaseMutation __instance, MethodBase __originalMethod, int __0, ref string __result)
        {
            if (!QuestText.IsChinese || __originalMethod.DeclaringType == typeof(MultiHorns)
                || !Templates.TryGetValue(__originalMethod.DeclaringType, out string key)
                || !ScopedStringLoadPatch.TryGet(Scope + __originalMethod.DeclaringType.Name + " LevelText", key, out string template))
                return true;
            int level = __0;
            var text = template.StartReplace();
            switch (__instance)
            {
                case BreatherBase breath:
                    if (breath is FireBreather fire)
                        text.SetArgument("damage", fire.ComputeDamage(level));
                    else if (breath is IceBreather ice)
                        text.SetArgument("damage", ice.ComputeDamage(level));
                    text.SetArgument("reach", breath.GetConeLength()).SetArgument("angle", breath.GetConeAngle());
                    if (breath is FireBreather or IceBreather)
                        text.SetArgument("changes", level != breath.Level);
                    break;
                case IDelayedLineMutation gaze:
                    text.SetArgument("reach", gaze.GetRange(level)).SetArgument("delay", gaze.GetDelay(level))
                        .SetArgument("cooldown", gaze.GetCooldown(level));
                    break;
                case Burrowing digging:
                    text.SetArgument("cooldown", digging.GetCooldown(level));
                    break;
                case ColdAbsorption:
                    text.SetArgument("percent", level > 1 ? $"0.{level - 1}%" : "");
                    break;
                case Decarbonizer beam:
                    text.SetArgument("reach", beam.GetBeamDistance(level)).SetArgument("cooldown", beam.GetCooldown(level));
                    break;
                case DefensiveChromatophores:
                    text.SetArgument("rank", level);
                    break;
                case FearAura fear:
                    text.SetArgument("cooldown", fear.GetCooldown(level));
                    break;
                case FreezeBreath frost:
                    text.SetArgument("reach", frost.Range).SetArgument("damage", frost.ComputeDamage(level));
                    break;
                case HeightenedEgo ego:
                    text.SetArgument("bonus", (2 + (level - 1) / 2).Signed()).SetArgument("radius", ego.GetAlertRadius(level))
                        .SetArgument("current", level == ego.BaseLevel).SetArgument("increase", level != ego.BaseLevel && level % 2 == 0);
                    break;
                case HeightenedIntelligence intelligence:
                    text.SetArgument("bonus", (2 + (level - 1) / 2).Signed()).SetArgument("penalty", intelligence.GetEgoPenalty(level))
                        .SetArgument("current", level == intelligence.BaseLevel).SetArgument("increase", level != intelligence.BaseLevel && level % 2 == 0);
                    break;
                case HeightenedWillpower willpower:
                    text.SetArgument("bonus", (2 + (level - 1) / 2).Signed()).SetArgument("current", level == willpower.BaseLevel)
                        .SetArgument("flee", level != willpower.BaseLevel && level % 2 != 0)
                        .SetArgument("ignore", level != willpower.BaseLevel && level % 2 == 0);
                    break;
                case IrisdualBeam iris:
                    text.SetArgument("beams", iris.GetBeams(level)).SetArgument("duration", iris.GetDuration(level))
                        .SetArgument("cooldown", iris.GetCooldown(level));
                    break;
                case MagneticPulse magnet:
                    text.SetArgument("radius", level).SetArgument("cooldown", magnet.Cooldown);
                    break;
                case StickyTongue:
                    text.SetArgument("reach", StickyTongue.GetRange(level)).SetArgument("cooldown", StickyTongue.GetCooldown(level));
                    break;
                case Telekinesis:
                    text.SetArgument("reach", Telekinesis.GetTelekineticRange(level)).SetArgument("strength", Telekinesis.GetTelekineticStrength(level));
                    break;
                case UrchinBelcher urchins:
                    text.SetArgument("extra", level / 4).SetArgument("reach", urchins.GetRange(level))
                        .SetArgument("radius", urchins.GetRadius()).SetArgument("cooldown", urchins.GetCooldown(level));
                    break;
                case WaveformWorm dash:
                    text.SetArgument("reach", dash.GetRange(level)).SetArgument("damage", dash.GetDamage(level))
                        .SetArgument("cooldown", dash.GetCooldownTurns(level));
                    break;
            }
            __result = text.ToString();
            return false;
        }

        private static void Postfix(MethodBase __originalMethod, ref string __result)
        {
            if (!QuestText.IsChinese || __originalMethod.DeclaringType != typeof(MultiHorns) || __result == null)
                return;
            var match = HornsLevelText.Match(__result);
            if (!match.Success || !ScopedStringLoadPatch.TryGet(Scope + "MultiHorns LevelText", Templates[typeof(MultiHorns)], out string template))
                return;
            bool changed = match.Groups["changed"].Success;
            __result = template.StartReplace().SetArgument("damage", match.Groups["damage"].Value)
                .SetArgument("armor", match.Groups["armor"].Value).SetArgument("changed", changed)
                .SetArgument("reach", match.Groups["reach"].Value).SetArgument("same", !changed).ToString();
        }
    }

    [HarmonyPatch]
    internal static class ArchivedMutationDescriptionPatch
    {
        private const string Scope = "QudNativeReview Mutation ";
        private const string SpitPrefix = "You spit a puddle of ";
        private const string SpitKey = SpitPrefix + "=liquid=.";

        private static IEnumerable<MethodBase> TargetMethods() => new[] { typeof(Belcher), typeof(LeyShifting), typeof(LiquidSpitter) }
            .Select(type => AccessTools.DeclaredMethod(type, nameof(BaseMutation.GetDescription), Type.EmptyTypes));

        private static void Postfix(MethodBase __originalMethod, ref string __result)
        {
            if (!QuestText.IsChinese || __result == null)
                return;
            string scope = Scope + __originalMethod.DeclaringType.Name + " Description";
            if (__originalMethod.DeclaringType == typeof(LiquidSpitter))
            {
                if (__result.Length >= SpitPrefix.Length + 1 && __result.StartsWith(SpitPrefix, StringComparison.Ordinal)
                    && __result.EndsWith(".", StringComparison.Ordinal) && ScopedStringLoadPatch.TryGet(scope, SpitKey, out string template))
                    __result = template.StartReplace().SetArgument("liquid", __result.Substring(SpitPrefix.Length, __result.Length - SpitPrefix.Length - 1)).ToString();
            }
            else if ((__originalMethod.DeclaringType != typeof(Belcher) || __result == "You belch forth various urchins.")
                && ScopedStringLoadPatch.TryGet(scope, __result, out string localized))
                __result = localized;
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

    [HasVariableReplacer(Lang = "zh")]
    public static class MutationDetailReplacers
    {
        private const string MissingDescription = "<description>";

        private static string Display(string value) => NativeParameterReplacers.StripRoundMarks(value)?.TrimEnd();

        private static bool IsMissing(string text, string fallback)
            => text == fallback || text == MutationWorkflowText.Fallback(fallback);

        private static string LevelText(BaseMutation mutation, int level)
        {
            string value = mutation.GetLevelText(level);
            return IsMissing(value, "<Does level " + level + " stuff>") ? "" : Display(value);
        }

        [VariableReplacer(new[] { "reviewZhDetails" })]
        public static void Details(VariableContext context, BaseMutation mutation)
        {
            string description = mutation.GetDescription();
            string current = LevelText(mutation, mutation.Level);
            string next = LevelText(mutation, mutation.Level + 1);
            bool shortView = context.HasParameter("short");
            if (IsMissing(description, MissingDescription))
                description = string.IsNullOrEmpty(current) && (shortView || string.IsNullOrEmpty(next))
                    ? Strings._S("QudNativeReview Mutation Empty Description", "No mutation description.") : "";
            context.Value.Append(Display(description));
            if (shortView)
            {
                context.Value.Compound(current, "\n\n");
                return;
            }
            if (!string.IsNullOrEmpty(current))
                context.Value.Compound(Strings._S("DelegatesMutations this rank =mutation.details= replacer", "{{w|This rank}}:\n"), "\n\n").Append(current);
            if (!string.IsNullOrEmpty(next))
                context.Value.Append(Strings._S("DelegatesMutations next rank =mutation.details= replacer", "\n\n{{w|Next rank}}:\n")).Append(next);
        }
    }
}
