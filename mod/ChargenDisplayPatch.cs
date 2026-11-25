namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using HarmonyLib;
    using XRL.CharacterBuilds.Qud;
    using XRL.CharacterBuilds.Qud.UI;
    using XRL.Language;
    using XRL.UI;
    using XRL.World;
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
