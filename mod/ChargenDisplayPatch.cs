namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using HarmonyLib;
    using XRL;
    using XRL.CharacterBuilds.Qud;
    using XRL.CharacterBuilds.Qud.UI;
    using XRL.Language;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Parts;
    using XRL.World.Parts.Mutation;
    using XRL.World.Text;

    internal static class ChargenDisplayText
    {
        private const string Scope = "HallelujahJeff.QudZh.Chargen";

        internal static string Show(string key, string source)
            => QuestText.IsChinese && Strings.TryGetString(Scope, Scope + ":" + key + source, out string value)
                && !string.IsNullOrEmpty(value) ? value : source;

        internal static string Choice(BasePronounProvider row, string source)
            => row == null || row.Generated || string.IsNullOrEmpty(source)
                ? source : Show(row is Gender ? "Gender:" : "Pronoun:", source);
    }

    [HarmonyPatch(typeof(AttributeSelectionControl), nameof(AttributeSelectionControl.Updated))]
    internal static class ChargenAttributeShortLabelPatch
    {
        private static string Label(string attribute, int start, int length)
        {
            string original = attribute.Substring(start, length).ToUpper();
            return QuestText.IsChinese && attribute is "Strength" or "Agility" or "Toughness" or "Intelligence" or "Willpower" or "Ego"
                ? Strings._S("QudL10n Chargen Attribute Short " + attribute, original) : original;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var attribute = AccessTools.DeclaredField(typeof(AttributeDataElement), nameof(AttributeDataElement.Attribute));
            var substring = AccessTools.DeclaredMethod(typeof(string), nameof(string.Substring), new[] { typeof(int), typeof(int) });
            var upper = AccessTools.DeclaredMethod(typeof(string), nameof(string.ToUpper), Type.EmptyTypes);
            int site = code.FindIndex(op => op.LoadsField(attribute));
            if (site >= 0 && site + 4 < code.Count && code[site + 1].LoadsConstant(0) && code[site + 2].LoadsConstant(3)
                && code[site + 3].Calls(substring) && code[site + 4].Calls(upper) && PlaceNameGenerationPatch.Unlabelled(code[site + 4]))
            {
                code[site + 3].opcode = OpCodes.Call;
                code[site + 3].operand = AccessTools.DeclaredMethod(typeof(ChargenAttributeShortLabelPatch), nameof(Label));
                code[site + 4].opcode = OpCodes.Nop;
                code[site + 4].operand = null;
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(QudMutationModuleDataRow), nameof(QudMutationModuleDataRow.DisplayName), MethodType.Getter)]
    internal static class MutationSelectionFallbackDisplayPatch
    {
        private static BaseMutation Generic(string mutation, string variant, GameObject actor)
            => QuestText.IsChinese && mutation == null ? null : Mutations.GetGenericMutation(mutation, variant, actor);

        private static string Name(MutationEntry entry) => QuestText.IsChinese ? entry.GetDisplayName() : entry.Name;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var generic = AccessTools.DeclaredMethod(typeof(Mutations), nameof(Mutations.GetGenericMutation));
            var name = AccessTools.Field(typeof(MutationEntry), nameof(MutationEntry.Name));
            foreach (var op in instructions)
            {
                if (op.LoadsField(name) || op.Calls(generic))
                {
                    op.opcode = OpCodes.Call;
                    op.operand = AccessTools.DeclaredMethod(typeof(MutationSelectionFallbackDisplayPatch),
                        Equals(op.operand, name) ? nameof(Name) : nameof(Generic));
                }
                yield return op;
            }
        }
    }

    internal static class LegacyPronounText
    {
        internal const string Menus = "QudL10n.Character.LegacyPronouns";
        internal const string GenderNames = "QudL10n.Character.LegacyGenderChoice";
        internal const string Prefixes = "QudL10n.Character.LegacyPronounPrefix";
        internal const string Summary = "QudL10n.Character.PronounSummary";
        internal const string Mark = "〔第2轮〕";

        internal static bool TryText(string scope, string key, out string value)
        {
            value = null;
            return QuestText.IsChinese && Strings.TryGetString(scope, key, out value) && !string.IsNullOrEmpty(value);
        }

        internal static string Menu(string raw) => TryText(Menus, raw, out string text) ? text : raw;

        internal static string GenderChoice(Gender gender)
        {
            string original = Grammar.MakeTitleCase(gender.Name);
            if (!QuestText.IsChinese || gender.Generated)
                return original;
            bool stock = (gender.Name, gender.Subjective, gender.Objective) switch
            {
                ("neuter" or "neuterperson", "it", "it") => true,
                ("male", "he", "him") or ("female", "she", "her") => true,
                ("nonspecific" or "plural" or "collective" or "males" or "females", "they", "them") => true,
                _ => false,
            };
            return stock && TryText(GenderNames, gender.Name, out string text) ? text : original;
        }

        internal static string PronounChoice(PronounSet pronouns)
        {
            string raw = pronouns.GetShortName();
            if (!QuestText.IsChinese)
                return raw;
            string identity = pronouns.Name;
            string known = ChargenDisplayText.Choice(pronouns, identity);
            if (known != identity)
                return NativeParameterReplacers.StripRoundMarks(known) + Mark;
            const string plural = "plural/", person = "nonperson/";
            int offset = 0;
            string prefix = "";
            if (pronouns.Plural && raw.StartsWith(plural, StringComparison.Ordinal))
            {
                prefix = TryText(Prefixes, plural, out string text) ? NativeParameterReplacers.StripRoundMarks(text) : plural;
                offset = plural.Length;
            }
            if (pronouns.UseBareIndicative && raw.IndexOf(person, offset, StringComparison.Ordinal) == offset)
            {
                prefix += TryText(Prefixes, person, out string text) ? NativeParameterReplacers.StripRoundMarks(text) : person;
                offset += person.Length;
            }
            return offset != 0 && prefix != raw[..offset] ? prefix + raw[offset..] + Mark : raw;
        }
    }

    [HarmonyPatch]
    internal static class LegacyPronounSelectionPatch
    {
        private static readonly MethodInfo Pick = AccessTools.Method(typeof(PronounAndGenderSets), nameof(PronounAndGenderSets.ShowPickGenderAndPronounSet));
        private static readonly HashSet<string> Labels = new HashSet<string>(StringComparer.Ordinal) {
            "&WGender&y", "&WPronoun Set&y", "&k^Y<from gender>&y&k", "<from gender>",
            "&Wenter &yto copy and customize", "&Wenter &yto select", "&WF1 &yfor both random", "&WF1 &yfor random",
            "&WF2 &yto generate", "&WF2 &yto generate gender", "&WF2 &yto generate pronoun set",
            "[ &YChange Pronoun Set&y ]", "[ &WCharacter Creation &y- &YChoose Gender and Pronoun Set&y ]",
            "[ &WCharacter Creation &y- &YChoose Gender&y ]", " press {{hotkey|Space}} to keep changes and continue ",
            " press {{hotkey|Space}} to return ", "Are you sure you want to discard your changes?", "Cannot proceed, no usable base genders",
        };

        private static IEnumerable<MethodBase> TargetMethods() => new[]
        {
            Pick, AccessTools.Method(typeof(PronounAndGenderSets), nameof(PronounAndGenderSets.ShowChangePronounSet)),
        };

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var code = instructions.ToList();
            var title = AccessTools.Method(typeof(Grammar), nameof(Grammar.MakeTitleCase), new[] { typeof(string) });
            var gender = AccessTools.PropertyGetter(typeof(Gender), nameof(Gender.Name));
            var providerName = AccessTools.PropertyGetter(typeof(BasePronounProvider), nameof(BasePronounProvider.Name));
            var pronoun = AccessTools.Method(typeof(PronounSet), nameof(PronounSet.GetShortName));
            int[] genderRows = Enumerable.Range(0, code.Count - 1).Where(i => (code[i].Calls(gender) || code[i].Calls(providerName)) && code[i + 1].Calls(title)
                && PlaceNameGenerationPatch.Unlabelled(code[i + 1])).ToArray();
            var pronounRows = code.Where(op => op.Calls(pronoun)).ToArray();
            if (genderRows.Length != (__originalMethod == Pick ? 2 : 0) || pronounRows.Length != 2)
                return code;
            foreach (int index in genderRows)
            {
                code[index].opcode = OpCodes.Nop;
                code[index].operand = null;
                code[index + 1].opcode = OpCodes.Call;
                code[index + 1].operand = AccessTools.Method(typeof(LegacyPronounText), nameof(LegacyPronounText.GenderChoice));
            }
            foreach (var op in pronounRows)
            {
                op.opcode = OpCodes.Call;
                op.operand = AccessTools.Method(typeof(LegacyPronounText), nameof(LegacyPronounText.PronounChoice));
            }
            for (int i = code.Count - 2; i >= 0; i--)
                if (code[i].opcode == OpCodes.Ldstr && code[i].operand is string label && Labels.Contains(label))
                    code.Insert(i + 1, CodeInstruction.Call(typeof(LegacyPronounText), nameof(LegacyPronounText.Menu)));
            return code;
        }
    }

    [HarmonyPatch]
    internal static class PronounBasicSummaryPatch
    {
        private static readonly HashSet<string> Labels = new HashSet<string>(StringComparer.Ordinal) {
            "Plural\n", "Pseudo-Plural\n", "Nonpersonal\n", "Subjective Pronoun: ", "Objective Pronoun: ", "Possessive Adjective: ",
            "Substantive Possessive: ", "Reflexive Pronoun: ", "Person Term: ", "Immature Person Term: ", "Formal Address Term: ",
            "Offspring Term: ", "Sibling Term: ", "Parent Term: ",
        };

        private static IEnumerable<MethodBase> TargetMethods() => new[] { typeof(Gender), typeof(PronounSet) }
            .Select(type => AccessTools.DeclaredMethod(type, "GetBasicSummary", new[] { typeof(TextBuilder) }));

        private static string Label(string key) => LegacyPronounText.TryText(LegacyPronounText.Summary, key, out string translated)
            ? key.EndsWith("\n", StringComparison.Ordinal) ? translated : NativeParameterReplacers.StripRoundMarks(translated) : key;

        private static TextBuilder EndField(TextBuilder builder, string key)
            => LegacyPronounText.TryText(LegacyPronounText.Summary, key, out _) ? builder.Append(LegacyPronounText.Mark) : builder;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var append = AccessTools.Method(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(string) });
            var newline = AccessTools.Method(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(char) });
            var fields = Enumerable.Range(0, code.Count - 1).Where(i => code[i].opcode == OpCodes.Ldstr && code[i].operand is string literal
                && Labels.Contains(literal) && code[i + 1].Calls(append)).ToArray();
            if (fields.Length != Labels.Count || fields.Select(i => code[i].operand).Distinct().Count() != Labels.Count)
                return code;
            var ends = new Dictionary<int, string>();
            foreach (int field in fields)
            {
                string label = (string)code[field].operand;
                if (label.EndsWith("\n", StringComparison.Ordinal))
                    continue;
                int end = code.FindIndex(field + 2, op => op.Calls(newline)) - 1;
                if (end <= field || !code[end].LoadsConstant(10) || !PlaceNameGenerationPatch.Unlabelled(code[end]) || ends.ContainsKey(end))
                    return code;
                ends.Add(end, label);
            }
            for (int i = code.Count - 1; i >= 0; i--)
            {
                if (ends.TryGetValue(i, out string label))
                    code.InsertRange(i, new[] { new CodeInstruction(OpCodes.Ldstr, label), CodeInstruction.Call(typeof(PronounBasicSummaryPatch), nameof(EndField)) });
                if (fields.Contains(i))
                    code.Insert(i + 1, CodeInstruction.Call(typeof(PronounBasicSummaryPatch), nameof(Label)));
            }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class ChargenSelectionDisplayPatch
    {
        private static readonly MethodInfo Genders = AccessTools.AsyncMoveNext(AccessTools.Method(
            typeof(QudCustomizeCharacterModuleWindow), nameof(QudCustomizeCharacterModuleWindow.OnChooseGenderAsync)));
        private static readonly MethodInfo Pronouns = AccessTools.AsyncMoveNext(AccessTools.Method(
            typeof(QudCustomizeCharacterModuleWindow), nameof(QudCustomizeCharacterModuleWindow.OnChoosePronounSetAsync)));

        private static IEnumerable<MethodBase> TargetMethods()
            => new[] { Genders, Pronouns }.Where(method => method != null);

        private static IEnumerable<string> Display<T>(IEnumerable<T> rows, Func<T, string> original)
            where T : BasePronounProvider
            => QuestText.IsChinese
                ? rows.Select(row => ChargenDisplayText.Choice(row, original(row)))
                : rows.Select(original);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var rowType = original == Genders ? typeof(Gender) : typeof(PronounSet);
            var sites = code.Where(instruction => instruction.operand is MethodInfo target
                && target.DeclaringType == typeof(Enumerable) && target.Name == nameof(Enumerable.Select)
                && target.IsGenericMethod && target.GetGenericArguments().SequenceEqual(new[] { rowType, typeof(string) })
                && target.GetParameters()[1].ParameterType == typeof(Func<,>).MakeGenericType(rowType, typeof(string))).ToArray();
            if (sites.Length == 2)
            {
                var display = AccessTools.Method(typeof(ChargenSelectionDisplayPatch), nameof(Display)).MakeGenericMethod(rowType);
                foreach (var site in sites)
                    site.operand = display;
            }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class ChargenSelectedLabelPatch
    {
        private static readonly MethodInfo GenderLabel = AccessTools.PropertyGetter(
            typeof(QudCustomizeCharacterModule), nameof(QudCustomizeCharacterModule.genderName));

        private static IEnumerable<MethodBase> TargetMethods() => new[]
        {
            GenderLabel,
            AccessTools.PropertyGetter(typeof(QudCustomizeCharacterModule), nameof(QudCustomizeCharacterModule.pronounSetName)),
        };

        private static void Postfix(QudCustomizeCharacterModule __instance, MethodBase __originalMethod, ref string __result)
        {
            var data = __instance.data;
            BasePronounProvider row = __originalMethod == GenderLabel ? (BasePronounProvider)data?.gender : data?.pronounSet;
            __result = ChargenDisplayText.Choice(row, __result);
        }
    }

    [HarmonyPatch]
    internal static class PronounPromptPatch
    {
        private const string Scope = "QudL10n.LOC-006606";
        private const string GenderPrefix = "What name should be used for your ";
        private const string GrammarKey = "Is an entity with this =what= treated grammatically as a person, such that it would be improper to say \"look at =indicativeFirst=\" in reference to =objectiveFirst= -- one would say \"look at =indicativeSecond= =personTerm=\" or \"look at =objectiveSecond=\" instead?";
        private static readonly string[] Prefixes = {
            "Should your ",
            "What subjective pronoun (he, she, they, etc.) should be used for this ",
            "What objective pronoun (him, her, them, etc.) should be used for this ",
            "What possessive adjective (his, her, their, etc.) should be used for this ",
            "What substantive possessive (his, hers, theirs, etc.) should be used for this ",
            "What reflexive pronoun (himself, herself, themself, themselves, etc.) should be used for this ",
            "What term should be used for a mature person of this ",
            "What term should be used for an immature person of this ",
            "What term should be used to formally address a person of this ",
            "What term should be used to address a person of this ",
            "Is an entity with this ",
            GenderPrefix,
        };

        private static IEnumerable<MethodBase> TargetMethods() => new[] { typeof(BasePronounProvider), typeof(Gender) }
            .Select(type => AccessTools.AsyncMoveNext(AccessTools.DeclaredMethod(type, "CustomizeProcess", new[] { typeof(string) })));

        private static string Render(string original, BasePronounProvider provider, string what, int prefix)
        {
            if (!QuestText.IsChinese || original.Length < prefix + (what?.Length ?? 0))
                return original;
            if (original.StartsWith(GenderPrefix, StringComparison.Ordinal))
                return Strings.TryGetString("QudL10n.Character.Customize", "GenderName", out string genderPrompt) ? genderPrompt : original;
            bool grammar = original.StartsWith("Is an entity with this ", StringComparison.Ordinal);
            string key = grammar ? GrammarKey : original.Substring(0, prefix) + "=what=" + original.Substring(prefix + (what?.Length ?? 0));
            if (!Strings.TryGetString(Scope, key, out string localized))
                return original;
            var text = localized.StartReplace().SetArgument("what", what ?? "");
            if (grammar)
                text.SetArgument("indicativeFirst", provider.IndicativeDistal).SetArgument("indicativeSecond", provider.IndicativeDistal)
                    .SetArgument("objectiveFirst", provider.Objective).SetArgument("objectiveSecond", provider.Objective)
                    .SetArgument("personTerm", provider.PersonTerm);
            return text.ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var machine = original.DeclaringType;
            var provider = AccessTools.Field(machine, "<>4__this");
            var label = AccessTools.Field(machine, "What");
            if (provider == null || !typeof(BasePronounProvider).IsAssignableFrom(provider.FieldType) || label?.FieldType != typeof(string))
                return code;
            var sites = new List<(int End, int PrefixLength)>();
            for (int i = 0; i < code.Count; i++)
            {
                if (code[i].opcode != OpCodes.Ldstr || code[i].operand is not string prefix || !Prefixes.Contains(prefix))
                    continue;
                int end = code.FindIndex(i + 1, instruction => instruction.operand is MethodInfo sink && sink.DeclaringType == typeof(Popup)
                    && sink.Name is nameof(Popup.AskStringAsync) or nameof(Popup.ShowYesNoCancelAsync));
                if (end < 0)
                    return code;
                int concat = code.FindLastIndex(end - 1, end - i, instruction => instruction.operand is MethodInfo method
                    && method.DeclaringType == typeof(string) && method.Name == nameof(string.Concat));
                if (concat < i || code[concat + 1].labels.Count != 0 || code[concat + 1].blocks.Count != 0)
                    return code;
                sites.Add((concat, prefix.Length));
            }
            bool gender = machine.DeclaringType == typeof(Gender);
            int expected = gender ? 1 : 14;
            if (sites.Count != expected || sites.Select(site => site.End).Distinct().Count() != expected)
                return code;
            foreach (var (end, length) in sites.OrderByDescending(site => site.End))
                code.InsertRange(end + 1, new[] {
                    new CodeInstruction(OpCodes.Ldarg_0),
                    new CodeInstruction(OpCodes.Ldfld, provider),
                    new CodeInstruction(OpCodes.Ldarg_0),
                    new CodeInstruction(OpCodes.Ldfld, label),
                    new CodeInstruction(OpCodes.Ldc_I4, length),
                    CodeInstruction.Call(typeof(PronounPromptPatch), nameof(Render)),
                });
            return code;
        }
    }

    [HarmonyPatch(typeof(QudBuildSummaryModule), nameof(QudBuildSummaryModule.GetSummaryBlock))]
    internal static class ChargenBodySummaryPatch
    {
        private static string Body(string source) => source == "Humanoid" ? ChargenDisplayText.Show("Body:", source) : source;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var getTag = AccessTools.Method(typeof(GameObjectBlueprint), nameof(GameObjectBlueprint.GetTag),
                new[] { typeof(string), typeof(string) });
            int[] sites = Enumerable.Range(2, code.Count - 2).Where(index => code[index].Calls(getTag)
                && code[index - 2].opcode == OpCodes.Ldstr && code[index - 2].operand as string == "BodyDisplayName").ToArray();
            if (sites.Length == 1)
                code.Insert(sites[0] + 1, CodeInstruction.Call(typeof(ChargenBodySummaryPatch), nameof(Body)));
            return code;
        }
    }
}
