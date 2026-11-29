namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using ConsoleLib.Console;
    using Genkit;
    using HarmonyLib;
    using HistoryKit;
    using XRL.Annals;
    using XRL.Language;
    using XRL.Names;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Capabilities;
    using XRL.World.Text;

    [HarmonyPatch]
    internal static class ItemNamingDisplayPatch
    {
        private const string Scope = "QudL10n.ItemEquipment.Naming";
        private const string CulturePrefix = "Choose a random name from ";
        private const string ColorPrefix = "You select the name '";
        private const string ColorSuffix = ". Choose a color for ";
        private const string MuralPrefix = "Blessed by divine beings, =name= discovered the legendary ";
        private const string GospelPrefix = "At a remote <spice.professions.";
        private const string SingleItemPrefix = "You swell with the inspiration to name your ";
        private const string SingleItemSuffix = ". Do you wish to?";
        private const string BestowalSuffix = " to have taken on new qualities.";
        private static readonly MethodInfo GeneratorMethod = AccessTools.DeclaredMethod(typeof(ItemNaming), "GenerateRelicStyleName");
        private static readonly MethodInfo OpportunityMethod = AccessTools.DeclaredMethod(typeof(ItemNaming), nameof(ItemNaming.Opportunity));
        private static readonly MethodInfo BestowalMethod = AccessTools.DeclaredMethod(typeof(ItemNaming), "CheckBestowals");
        private static readonly MethodInfo SelectionMethod = AccessTools.GetDeclaredMethods(typeof(ItemNaming))
            .Single(method => method.Name == nameof(ItemNaming.NameItem) && method.ReturnType == typeof(bool?));
        private static readonly MethodInfo CommitMethod = AccessTools.GetDeclaredMethods(typeof(ItemNaming))
            .Single(method => method.Name == nameof(ItemNaming.NameItem) && method.ReturnType == typeof(bool));
        private static readonly MethodInfo CultureMethod = AccessTools.GetDeclaredMethods(typeof(NameMaker))
            .Single(method => method.Name == nameof(NameMaker.MakeName) && method.ReturnType == typeof(string));
        private delegate string NameGenerator(GameObject item, GameObject owner, GameObject kill,
            GameObject influence, string zone, ref string element, ref string type);
        private static readonly NameGenerator Generate = AccessTools.MethodDelegate<NameGenerator>(GeneratorMethod);

        private sealed class LegacyName
        {
            internal SpiceDraws LocationDraws;
            internal string Display;
        }

        [ThreadStatic] private static LegacyName legacyName;
        [ThreadStatic] private static string committedName;

        private static IEnumerable<MethodBase> TargetMethods() =>
            new[] { GeneratorMethod, SelectionMethod, CommitMethod, OpportunityMethod, BestowalMethod };

        private static bool TryFrame(string key, out string frame)
        {
            frame = null;
            return QuestText.IsChinese && Strings.TryGetString(Scope, key, out frame) && !string.IsNullOrEmpty(frame);
        }

        private static string Generated(GameObject item, GameObject owner, GameObject kill, GameObject influence, string zone,
            ref string element, ref string type, out string display)
        {
            display = null;
            if (!QuestText.IsChinese)
                return Generate(item, owner, kill, influence, zone, ref element, ref type);
            if (HistoricSpice.root?["nativeTemplateReview"] == null)
            {
                string raw = Generate(item, owner, kill, influence, zone, ref element, ref type);
                display = ChineseName(null, raw);
                return raw;
            }
            var previous = legacyName;
            var current = new LegacyName();
            legacyName = current;
            try
            {
                string result = Generate(item, owner, kill, influence, zone, ref element, ref type);
                display = ChineseName(current.Display, result);
                return result;
            }
            finally
            {
                legacyName = previous;
            }
        }

        private static string Cultural(GameObject entity, string genotype, string subtype, string species, string culture,
            string faction, string region, string gender, List<string> mutations, string tag, string special, string type,
            Dictionary<string, string> context, bool failureOkay, bool specialFaildown, bool? honorific, bool? epithet,
            out string display)
        {
            string raw = LairNameRun.Capture(() => NameMaker.MakeName(entity, genotype, subtype, species, culture, faction,
                region, gender, mutations, tag, special, type, context, failureOkay, specialFaildown, honorific, epithet),
                out string localized);
            display = QuestText.IsChinese ? ChineseName(localized, raw) : null;
            return raw;
        }

        private static string ChineseName(string display, string raw)
        {
            string plain = ColorUtility.StripFormatting(display ?? raw ?? "");
            if (plain.Any(c => c is >= '\u3400' and <= '\u9fff')
                && !plain.Any(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z'))
                return display ?? raw;
            // Unreviewed proper names still get a repeatable Chinese display with no additional draws.
            const string first = "阿贝丹德恩法格赫卡黎玛纳欧萨塔维";
            const string middle = "安波达尔菲加凯兰洛梅缪宁佩瑞索提";
            const string last = "艾本多凡歌吉寇利伦曼诺帕瑟托亚泽";
            uint hash = Hash.FNV1A32(raw ?? plain);
            return string.Concat(first[(int)(hash & 15)], middle[(int)((hash >> 4) & 15)], last[(int)((hash >> 8) & 15)]);
        }

        private static string Reference(string raw)
        {
            string source = NarrativeDisplayPatch.Reference(NativeParameterReplacers.StripRoundMarks(raw));
            if (source == null)
                return ChineseName(null, raw);
            string projected = PlaceText.PresentDecorated(source);
            if (projected == source)
            {
                string plain = ColorUtility.StripFormatting(source);
                if (plain.StartsWith("the ", StringComparison.OrdinalIgnoreCase))
                    plain = plain.Substring(4);
                projected = LairNameText.Terrain(PlaceText.Present(plain));
            }
            return ChineseName(projected, source);
        }

        private static string Record(SpiceDraws draws, Func<string> stock, Func<string> review = null)
        {
            var previous = ScopedSpiceDrawPatch.Annal;
            ScopedSpiceDrawPatch.Annal = draws;
            try
            {
                string original = stock();
                if (review != null && draws.Recorded)
                {
                    draws.BeginReplay();
                    string display = review();
                    if (draws.ReplayedExactly && !string.IsNullOrWhiteSpace(display) && !display.Contains("<undefined")
                        && !display.Contains("=spice:") && !display.Contains('\u001f'))
                        legacyName.Display = NativeParameterReplacers.StripRoundMarks(display);
                }
                return original;
            }
            finally
            {
                ScopedSpiceDrawPatch.Annal = previous;
            }
        }

        private static string ExpandItem(string input, Random random)
        {
            if (legacyName == null || !TryFrame("LegacyLocation", out _))
                return HistoricStringExpander.ExpandString(input, random);
            var draws = new SpiceDraws();
            legacyName.LocationDraws = draws;
            return Record(draws, () => HistoricStringExpander.ExpandString(input, random));
        }

        private static string ExpandLocation(string input, Random random, string region, string element, string type)
        {
            if (legacyName?.LocationDraws == null || !TryFrame("LegacyLocation", out string template))
                return HistoricStringExpander.ExpandString(input, random);
            return Record(legacyName.LocationDraws, () => HistoricStringExpander.ExpandString(input, random),
                () => template.StartReplace().AddSpiceVariable("$element", element).AddSpiceVariable("$itemType", type)
                    .SetArgument("region", Reference(region), Silent: true).ToString());
        }

        private static string ExpandHistory(string input, HistoricEntitySnapshot entity, History history,
            Dictionary<string, string> vars, Random random, string actor)
        {
            if (legacyName == null || !TryFrame("LegacyHistory", out string template))
                return HistoricStringExpander.ExpandString(input, entity, history, vars, random);
            string element = vars["*element*"];
            string type = vars["*itemType*"];
            var creature = new GenderedNoun(Reference(actor), Gender.Get("neuter"), Proper: true);
            // The legacy API drops the starred item and element bindings. Only those missing
            // draws can come from the isolated replay. The live history still selects the frame.
            var draws = new SpiceDraws(pool => pool == $"spice.itemTypes.{type}.!random"
                || pool.StartsWith($"spice.elements.{element}.", StringComparison.Ordinal));
            return Record(draws, () => HistoricStringExpander.ExpandString(input, entity, history, vars, random),
                () => template.StartReplace().AddSpiceVariable("$element", element).AddSpiceVariable("$itemType", type)
                    .SetArgument("creature", creature, Silent: true).ToString());
        }

        private static bool Commit(GameObject item, GameObject owner, string name, string color, string element, string type,
            bool useAnsify, bool canBestow, GameObject kill, GameObject influence, string kind, bool bestowalsChecked,
            int basicBestowals, bool elementBestowal, string display)
        {
            var previous = committedName;
            committedName = display;
            try
            {
                return ItemNaming.NameItem(item, owner, name, color, element, type, useAnsify, canBestow, kill,
                    influence, kind, bestowalsChecked, basicBestowals, elementBestowal);
            }
            finally
            {
                committedName = previous;
            }
        }

        private static string ColoredName(string original)
        {
            string translated = committedName;
            committedName = null;
            return RelicNameDisplayPatch.Display(original, translated);
        }

        private static string Preview(string original, string translated) => RelicNameDisplayPatch.Display(original, translated);

        private static string Menu(string original, string key)
        {
            if (!TryFrame(key, out string template))
                return original;
            switch (key)
            {
                case "RenameTitle":
                    return template.StartReplace().SetArgument("item", original["Rename ".Length..^1]).ToString();
                case "EnterName":
                    return template.StartReplace().SetArgument("item", original["Enter a new name for ".Length..^1]).ToString();
                case "NameOnlyItem":
                    return template.StartReplace().SetArgument("item", original[SingleItemPrefix.Length..^SingleItemSuffix.Length]).ToString();
                case "NameFromKillCulture":
                case "NameFromInfluenceCulture":
                    const string culture = " culture.";
                    return original.EndsWith(culture, StringComparison.Ordinal)
                        ? template.StartReplace().SetArgument("source", original[CulturePrefix.Length..^culture.Length]).ToString()
                        : original;
                default:
                    return template;
            }
        }

        private static string BestowedQualities(string original, GameObject item)
            => TryFrame("NewQualities", out string template)
                ? template.StartReplace().SetArgument("item", item.GetDisplayName()).ToString()
                : original;

        private static string ColorPrompt(string original, string name, string translated)
        {
            if (!TryFrame("ChooseNameColor", out string template))
                return original;
            int start = ColorPrefix.Length + name.Length + "' for ".Length;
            int end = original.LastIndexOf(ColorSuffix, StringComparison.Ordinal);
            return end < start ? original : template.StartReplace()
                .SetArgument("name", translated ?? name).SetArgument("item", original[start..end]).ToString();
        }

        private static string Named(string original, string name)
        {
            return NameSentence(original, name, "Named", "You name ", " '", "item", "name");
        }

        private static string Journal(string original, string name) =>
            NameSentence(original, name, "Journal", "You named ", " '", "oldItemReference", "newName");

        private static string Mural(string original, string name) =>
            NameSentence(original, name, "Mural", MuralPrefix, " known as '", "oldItemName", "newName");

        private static string NameSentence(string original, string name, string key, string prefix, string join,
            string itemArgument, string nameArgument)
        {
            if (!TryFrame(key, out string template))
                return original;
            string suffix = join + name + "'.";
            if (!original.StartsWith(prefix, StringComparison.Ordinal) || !original.EndsWith(suffix, StringComparison.Ordinal)
                || original.Length < prefix.Length + suffix.Length)
                return original;
            return template.StartReplace().SetArgument("historyName", "=name=", Silent: true)
                .SetArgument(nameArgument, name, Silent: true)
                .SetArgument(itemArgument, original[prefix.Length..^suffix.Length], Silent: true).ToString();
        }

        private static string Gospel(string original, string name)
        {
            if (!TryFrame("Gospel", out string template) || !original.StartsWith(GospelPrefix, StringComparison.Ordinal))
                return original;
            const string near = ".guildhall> near ";
            const string group = ", =name= met with a group of <spice.professions.";
            int professionEnd = original.IndexOf(near, GospelPrefix.Length, StringComparison.Ordinal);
            if (professionEnd < 0)
                return original;
            string profession = original[GospelPrefix.Length..professionEnd];
            string middle = group + profession + ".plural> and commissioned ";
            int landmarkStart = professionEnd + near.Length;
            int landmarkEnd = original.IndexOf(middle, landmarkStart, StringComparison.Ordinal);
            string suffix = " named " + name + ".";
            if (landmarkEnd < 0 || landmarkEnd + middle.Length + suffix.Length > original.Length
                || !original.EndsWith(suffix, StringComparison.Ordinal))
                return original;
            return template.StartReplace().SetArgument("historyName", "=name=", Silent: true)
                .SetArgument("guildhall", "<spice.professions." + profession + ".guildhall>", Silent: true)
                .SetArgument("professionPlural", "<spice.professions." + profession + ".plural>", Silent: true)
                .SetArgument("landmarkName", original[landmarkStart..landmarkEnd], Silent: true)
                .SetArgument("oldItemReference", original[(landmarkEnd + middle.Length)..^suffix.Length], Silent: true)
                .SetArgument("newName", name, Silent: true).ToString();
        }

        private static int AfterConcat(List<CodeInstruction> code, int literal)
            => code.FindIndex(literal + 1, op => op.operand is MethodInfo method && method.DeclaringType == typeof(string)
                && method.Name == nameof(string.Concat)) + 1;

        private static int[] Calls(List<CodeInstruction> code, MethodInfo method)
            => Enumerable.Range(0, code.Count).Where(i => code[i].Calls(method)).ToArray();

        private static void Insert(List<CodeInstruction> code, int at, params CodeInstruction[] instructions)
        {
            instructions[0].labels.AddRange(code[at].labels);
            code[at].labels.Clear();
            code.InsertRange(at, instructions);
        }

        private static void ReplaceCall(List<CodeInstruction> code, int at, string name, params CodeInstruction[] arguments)
        {
            code[at].opcode = OpCodes.Call;
            code[at].operand = AccessTools.DeclaredMethod(typeof(ItemNamingDisplayPatch), name);
            if (arguments.Length > 0)
                Insert(code, at, arguments);
        }

        private static IEnumerable<CodeInstruction> PatchGenerator(List<CodeInstruction> code)
        {
            var expand = AccessTools.Method(typeof(HistoricStringExpander), nameof(HistoricStringExpander.ExpandString),
                new[] { typeof(string), typeof(Random) });
            var expandWithVariables = AccessTools.Method(typeof(HistoricStringExpander), nameof(HistoricStringExpander.ExpandString),
                new[] { typeof(string), typeof(HistoricEntitySnapshot), typeof(History), typeof(Dictionary<string, string>), typeof(Random) });
            int[] simple = Calls(code, expand);
            int[] history = Calls(code, expandWithVariables);
            int zoneStore = code.FindIndex(op => op.Calls(AccessTools.DeclaredMethod(typeof(ItemNaming), "FindZoneName"))) + 1;
            int actorLoad = code.FindLastIndex(op => op.Calls(AccessTools.Method(typeof(Grammar), nameof(Grammar.MakePossessive)))) - 1;
            if (simple.Length != 3 || history.Length != 1 || zoneStore <= 0 || !code[zoneStore].IsStloc()
                || actorLoad < 0 || !code[actorLoad].IsLdloc() || actorLoad >= history[0] || history[0] <= simple[^1])
                return code;
            ReplaceCall(code, history[0], nameof(ExpandHistory), CodeInstruction.LoadLocal(code[actorLoad].LocalIndex()));
            ReplaceCall(code, simple[1], nameof(ExpandLocation), CodeInstruction.LoadLocal(code[zoneStore].LocalIndex()),
                CodeInstruction.LoadArgument(5), new CodeInstruction(OpCodes.Ldind_Ref),
                CodeInstruction.LoadArgument(6), new CodeInstruction(OpCodes.Ldind_Ref));
            ReplaceCall(code, simple[0], nameof(ExpandItem));
            return code;
        }

        private static IEnumerable<CodeInstruction> PatchSelection(List<CodeInstruction> code, ILGenerator generator)
        {
            int[] generate = Calls(code, GeneratorMethod);
            int[] commit = Calls(code, CommitMethod);
            int[] cultural = Calls(code, CultureMethod);
            int color = code.FindIndex(op => op.operand is MethodInfo method && method.DeclaringType == typeof(XRL.UI.Popup)
                && method.Name == "ShowColorPicker");
            int colorLiteral = code.FindIndex(op => op.LoadsConstant(ColorPrefix));
            int colorPrompt = colorLiteral < 0 ? 0 : AfterConcat(code, colorLiteral);
            var menuLiterals = new[] { "Enter a name.", "Name ", "Choose a random name from your own culture.", CulturePrefix,
                CulturePrefix, "Rename ", "Enter a new name for " };
            var keys = new[] { "Enter a name.", "NameByQualities", "Choose a random name from your own culture.",
                "NameFromKillCulture", "NameFromInfluenceCulture", "RenameTitle", "EnterName" };
            var prompts = new List<(int At, string Key)>();
            int last = -1;
            for (int i = 0; i < menuLiterals.Length; i++)
            {
                last = code.FindIndex(last + 1, op => op.LoadsConstant(menuLiterals[i]));
                if (last < 0)
                    return code;
                int at = i is 0 or 2 ? last + 1 : AfterConcat(code, last);
                if (at <= 0 || at > colorLiteral)
                    return code;
                prompts.Add((at, keys[i]));
            }
            if (generate.Length != 2 || commit.Length != 1 || cultural.Length != 6 || color <= 0 || !code[color - 1].IsLdloc()
                || colorPrompt <= 0 || colorPrompt >= color)
                return code;
            var translated = generator.DeclareLocal(typeof(string));
            int nameLocal = code[color - 1].LocalIndex();
            ReplaceCall(code, commit[0], nameof(Commit), new CodeInstruction(OpCodes.Ldloc, translated));
            ReplaceCall(code, generate[1], nameof(Generated), new CodeInstruction(OpCodes.Ldloca, translated));
            Insert(code, color, new CodeInstruction(OpCodes.Ldloc, translated),
                CodeInstruction.Call(typeof(ItemNamingDisplayPatch), nameof(Preview)));
            Insert(code, colorPrompt, CodeInstruction.LoadLocal(nameLocal), new CodeInstruction(OpCodes.Ldloc, translated),
                CodeInstruction.Call(typeof(ItemNamingDisplayPatch), nameof(ColorPrompt)));
            ReplaceCall(code, generate[0], nameof(Generated), new CodeInstruction(OpCodes.Ldloca, translated));
            foreach (var (at, key) in prompts.OrderByDescending(prompt => prompt.At))
                Insert(code, at, new CodeInstruction(OpCodes.Ldstr, key), CodeInstruction.Call(typeof(ItemNamingDisplayPatch), nameof(Menu)));
            foreach (int call in Calls(code, CultureMethod).Reverse())
                ReplaceCall(code, call, nameof(Cultural), new CodeInstruction(OpCodes.Ldloca, translated));
            return code;
        }

        private static IEnumerable<CodeInstruction> PatchCommit(List<CodeInstruction> code)
        {
            int color = code.FindIndex(op => op.Calls(AccessTools.Method(typeof(QudHistoryHelpers), nameof(QudHistoryHelpers.Ansify))));
            int store = color < 0 ? -1 : code.FindIndex(color + 1, op => op.opcode == OpCodes.Starg || op.opcode == OpCodes.Starg_S);
            int other = store < 0 ? -1 : code.FindIndex(store + 1, op => op.opcode == OpCodes.Starg || op.opcode == OpCodes.Starg_S);
            var phrases = new[] { ("You name ", nameof(Named)), ("You named ", nameof(Journal)),
                (MuralPrefix, nameof(Mural)), (GospelPrefix, nameof(Gospel)) };
            var messages = phrases.Select(phrase => (Index: code.FindIndex(op => op.LoadsConstant(phrase.Item1)), Hook: phrase.Item2))
                .Select(phrase => (At: phrase.Index < 0 ? 0 : AfterConcat(code, phrase.Index), phrase.Hook)).ToArray();
            if (other != store + 5 || store < 0 || !Equals(code[store].operand, code[other].operand)
                || messages.Any(message => message.At <= other + 1) || messages.Select(message => message.At).Distinct().Count() != 4)
                return code;
            foreach (var (at, hook) in messages.OrderByDescending(message => message.At))
                Insert(code, at, CodeInstruction.LoadArgument(2), CodeInstruction.Call(typeof(ItemNamingDisplayPatch), hook));
            Insert(code, other + 1, CodeInstruction.LoadArgument(2),
                CodeInstruction.Call(typeof(ItemNamingDisplayPatch), nameof(ColoredName)),
                new CodeInstruction(code[store].opcode, code[store].operand));
            return code;
        }

        private static IEnumerable<CodeInstruction> PatchOpportunity(List<CodeInstruction> code)
        {
            string[] literals = { "You swell with the inspiration to name an item.", "What would you like to name?", "nothing", SingleItemPrefix };
            var sites = literals.Select(literal => (Index: code.FindIndex(op => op.LoadsConstant(literal)), Literal: literal)).ToArray();
            if (sites.Any(site => site.Index < 0))
                return code;
            int custom = AfterConcat(code, sites[^1].Index);
            if (custom == 0)
                return code;
            var menu = AccessTools.DeclaredMethod(typeof(ItemNamingDisplayPatch), nameof(Menu));
            Insert(code, custom, new CodeInstruction(OpCodes.Ldstr, "NameOnlyItem"), new CodeInstruction(OpCodes.Call, menu));
            foreach (var (index, literal) in sites.Take(3).OrderByDescending(site => site.Index))
                Insert(code, index + 1, new CodeInstruction(OpCodes.Ldstr, literal), new CodeInstruction(OpCodes.Call, menu));
            return code;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original, ILGenerator generator)
        {
            var code = instructions.ToList();
            if (original == GeneratorMethod)
                return PatchGenerator(code);
            if (original == SelectionMethod)
                return PatchSelection(code, generator);
            if (original == CommitMethod)
                return PatchCommit(code);
            if (original == OpportunityMethod)
                return PatchOpportunity(code);
            int literal = code.FindIndex(op => op.LoadsConstant(BestowalSuffix));
            int outlet = literal < 0 ? 0 : AfterConcat(code, literal);
            if (outlet > 0 && outlet < code.Count)
                Insert(code, outlet, CodeInstruction.LoadArgument(0),
                    CodeInstruction.Call(typeof(ItemNamingDisplayPatch), nameof(BestowedQualities)));
            return code;
        }
    }

    [HarmonyPatch(typeof(Popup), "SetupColorPickers")]
    internal static class ItemNamingColorLabelPatch
    {
        internal static string Label(string original)
            => QuestText.IsChinese && original != null && ItemNamingColors.Labels.TryGetValue(original, out string display)
                ? display : original;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var getter = AccessTools.DeclaredMethod(typeof(IMarkupShader), nameof(IMarkupShader.GetDisplayName));
            var sites = Enumerable.Range(0, code.Count).Where(index => code[index].Calls(getter)).ToArray();
            if (sites.Length == 4)
                foreach (int site in sites.Reverse())
                    code.Insert(site + 1, CodeInstruction.Call(typeof(ItemNamingColorLabelPatch), nameof(Label)));
            return code;
        }
    }
}
