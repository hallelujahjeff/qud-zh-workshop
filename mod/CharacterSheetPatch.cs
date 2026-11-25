namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Text.RegularExpressions;
    using ConsoleLib.Console;
    using Genkit;
    using HarmonyLib;
    using Qud.UI;
    using XRL;
    using XRL.Language;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Conversations;
    using XRL.World.Conversations.Parts;
    using XRL.World.Parts.Mutation;
    using XRL.World.Skills;

    [HarmonyPatch]
    internal static class ModernAttributeDisplayPatch
    {
        private const string Scope = "QudL10n.Character.Attribute.";

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(CharacterAttributeLine), nameof(CharacterAttributeLine.setData)),
            AccessTools.DeclaredMethod(typeof(CharacterStatusScreen), nameof(CharacterStatusScreen.HandleHighlightAttribute)),
            AccessTools.DeclaredMethod(typeof(CharacterStatusScreen), nameof(CharacterStatusScreen.UpdateData)),
        };

        private static bool Label(UITextSkin skin, string original, CharacterAttributeLineData row)
            => skin.SetText(ClassicInterfaceText.Find(Scope + (row.data?.Name ?? row.stat), original) ?? original);

        private static string HelpName(Statistic statistic)
            => ClassicInterfaceText.Compact(Scope + "Help." + statistic.Name, statistic.GetDisplayName());

        private static string Glimmer(string original) => ClassicInterfaceText.Find("QudL10n.Character.Status", original) ?? original;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var host = typeof(ModernAttributeDisplayPatch);
            if (original.DeclaringType == typeof(CharacterAttributeLine))
            {
                var setText = AccessTools.DeclaredMethod(typeof(UITextSkin), nameof(UITextSkin.SetText), new[] { typeof(string) });
                var label = AccessTools.DeclaredField(typeof(CharacterAttributeLine), "attributeText");
                int field = code.FindIndex(op => op.LoadsField(label));
                int site = field < 0 ? -1 : code.FindIndex(field + 1, op => op.Calls(setText));
                if (site >= 0)
                {
                    code[site].opcode = OpCodes.Call;
                    code[site].operand = AccessTools.DeclaredMethod(host, nameof(Label));
                    code.Insert(site, CodeInstruction.LoadLocal(0).MoveLabelsFrom(code[site]));
                }
            }
            else if (original.Name == nameof(CharacterStatusScreen.HandleHighlightAttribute))
            {
                var name = AccessTools.DeclaredMethod(typeof(Statistic), nameof(Statistic.GetDisplayName));
                int site = code.FindIndex(op => op.Calls(name));
                if (site > 1 && code[site - 2].LoadsConstant("statName") && code.FindLastIndex(op => op.Calls(name)) == site)
                {
                    code[site].opcode = OpCodes.Call;
                    code[site].operand = AccessTools.DeclaredMethod(host, nameof(HelpName));
                }
            }
            else
            {
                var display = AccessTools.DeclaredMethod(typeof(BaseMutation), nameof(BaseMutation.SetDisplayName));
                int site = code.FindIndex(op => op.Calls(display));
                if (site > 0 && code[site - 1].LoadsConstant("Psychic Glimmer"))
                    code.Insert(site, CodeInstruction.Call(host, nameof(Glimmer)).MoveLabelsFrom(code[site]));
            }
            return code;
        }
    }

    internal static class CharacterSheetText
    {
        private const string Scope = "QudL10n.Character.Sheet";
        private const string Confirmation = "QudL10n.LOC-006339";
        private const string Purchase = "QudL10n.RightPanelLog.LOC-";
        private const string Mark = "〔第2轮〕";
        private const string ColoredNumber = @"\{\{[A-Za-z]\|-?\d+\}\}";
        private const string Ask = "It will cost {{C|1}} attribute point to increase =statName= by 1.\nDo you wish to increase this attribute?";
        private static readonly Regex Resist = new Regex(@"\A(?<kind>Acid|Cold|Electrical|Heat) Resist: (?:\{\{(?<color>[GR])\|(?<value>-?\d+)\}\}|(?<value>-?\d+))\z");
        private static readonly Regex Stat = new Regex(@"\A(?:> \{\{W\|(?<value>[^{}]+)\}\}|  (?<value>[^{}]+))\z");
        private static readonly Regex Points = new Regex(@"\ASkill points: (?<sp>" + ColoredNumber + @"), Attribute points: (?<ap>" + ColoredNumber + @")(?:, Mutation points: (?<mp>" + ColoredNumber + @"))?\z");
        private static readonly Regex Current = new Regex(@"\AYour (?:(?<modified>base) )?(?<stat>.+?) is \{\{C\|(?<base>-?\d+)\}\}(?:, modified to \{\{(?<color>[RG])\|(?<value>-?\d+)\}\})?\.\n\n(?<tail>[\s\S]+)\z");
        private static readonly Regex Advanced = new Regex(@"\AYou have increased your (?<stat>.+?) to \{\{C\|(?<current>-?\d+)\}\}!\z");
        private static readonly (string Prefix, Regex Pattern, string Key, string[] Args)[] Frames =
        {
            ("< {{W|", new Regex(@"\A< \{\{W\|(?<left>.+?)\}\} Skills \| Inventory \{\{W\|(?<right>.+?)\}\} >\z"), "GamepadTabs", new[] { "left", "right" }),
            (" {{W|", new Regex(@"\A \{\{W\|(?<key>.+?)\}\} to exit \z"), "Exit", new[] { "key" }),
            (" [{{W|", new Regex(@"\A \[\{\{W\|(?<key>.+?)\}\}\] Raise\z"), "Raise", new[] { "key" }),
            (" [{{W|space}}]", new Regex(@"\A \[\{\{W\|space\}\}\] Raise selected statistic or (?<term>.+) \z"), "RaiseOrMutate", new[] { "term" }),
            ("Buy a new random ", new Regex(@"\ABuy a new random (?<term>.+) for 4 MP\z"), "BuyGamepad", new[] { "term" }),
            ("{{W|M}}", new Regex(@"\A\{\{W\|M\}\} - Buy a new random (?<term>.+) for 4 MP\z"), "BuyKeyboard", new[] { "term" }),
            ("active {{W|e}}ffects", new Regex(@"\Aactive \{\{W\|e\}\}ffects \[\{\{C\|(?<count>\d+)\}\}\]\z"), "Effects", new[] { "count" }),
            ("[ {{", new Regex(@"\A\[ \{\{(?<color>[^|{}]+)\|(?<term>.+)\}\} \]\z"), "MutationHeader", new[] { "color", "term" }),
            ("Psychic Glimmer (", new Regex(@"\APsychic Glimmer \(\{\{R\|(?<score>-?\d+)\}\}\)\z"), "Glimmer", new[] { "score" }),
            ("HP: ", new Regex(@"\AHP: (?<hp>.+)\z"), "Health", new[] { "hp" }),
            ("Level: ", new Regex(@"\ALevel: \{\{C\|(?<level>-?\d+)\}\}\z"), "Level", new[] { "level" }),
            ("XP: ", new Regex(@"\AXP: \{\{C\|(?<xp>-?\d+)\}\} \{\{K\|\(\{\{c\|(?<needed>-?\d+)\}\} till next level\)\}\}\z"), "Experience", new[] { "xp", "needed" }),
        };

        internal static string Frame(string scope, string key, params (string Name, string Value)[] arguments)
        {
            if (!Strings.TryGetString(scope, key, out string localized) || string.IsNullOrEmpty(localized))
                return null;
            var builder = localized.StartReplace();
            foreach (var (name, value) in arguments)
                builder.SetArgument(name, NativeParameterReplacers.StripRoundMarks(value), Silent: true);
            return builder.ToString();
        }

        internal static string StatName(string value) => AbilityStatusText.Text("StatAttribute:" + value);

        internal static string MutationTerm(string term) => term?.ToLowerInvariant() is "mutation" or "mutations" or "变异s" ? "变异" : term;

        internal static string Attribute(string raw)
        {
            if (!QuestText.IsChinese || raw == null)
                return raw;
            var match = Stat.Match(raw);
            string name = match.Success ? StatName(match.Groups["value"].Value) : null;
            string output = name == null ? null : Frame(Scope, "Attribute", ("attribute", name));
            return output == null ? raw : raw.StartsWith(">", StringComparison.Ordinal)
                ? "> {{W|" + NativeParameterReplacers.StripRoundMarks(output) + "}}" + Mark : "  " + output;
        }

        internal static string Display(string raw)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(raw))
                return raw;
            if (Strings.TryGetString(Scope, raw, out string literal) && !string.IsNullOrEmpty(literal) && !literal.Contains('='))
                return literal;
            foreach (var (prefix, pattern, key, fields) in Frames)
            {
                if (!raw.StartsWith(prefix, StringComparison.Ordinal))
                    continue;
                var match = pattern.Match(raw);
                if (match.Success)
                    return Frame(Scope, key, fields.Select(field => (field, field == "term"
                        ? MutationTerm(match.Groups[field].Value) : match.Groups[field].Value)).ToArray()) ?? raw;
            }
            if (raw.StartsWith("Skill points: ", StringComparison.Ordinal))
            {
                var points = Points.Match(raw);
                if (!points.Success)
                    return raw;
                var sp = ("sp", points.Groups["sp"].Value);
                var ap = ("ap", points.Groups["ap"].Value);
                return (points.Groups["mp"].Success
                    ? Frame(Scope, "AllPoints", sp, ap, ("mp", points.Groups["mp"].Value))
                    : Frame(Scope, "TrueKinPoints", sp, ap)) ?? raw;
            }
            var resist = Resist.Match(raw);
            if (!resist.Success)
                return raw;
            string variant = resist.Groups["color"].Value switch { "G" => "Positive", "R" => "Negative", _ => "Zero" };
            return Frame(Scope, resist.Groups["kind"].Value + variant, ("value", resist.Groups["value"].Value)) ?? raw;
        }

        internal static string Measure(ReadOnlySpan<char> raw)
            => ColorUtility.StripFormatting(QuestText.IsChinese ? Display(raw.ToString()).AsSpan() : raw);

        internal static string PurchaseMessage(string raw)
        {
            if (!QuestText.IsChinese || raw == null)
                return raw;
            var advanced = Advanced.Match(raw);
            if (advanced.Success)
                return Frame(Purchase + "006340", "Statement", ("stat", StatName(advanced.Groups["stat"].Value) ?? advanced.Groups["stat"].Value),
                    ("current", advanced.Groups["current"].Value)) ?? raw;
            var current = Current.Match(raw);
            if (!current.Success)
                return raw;
            string stat = current.Groups["stat"].Value, value = current.Groups["value"].Value, baseline = current.Groups["base"].Value;
            string color = current.Groups["color"].Value, tail = current.Groups["tail"].Value;
            string variant = color switch { "R" => "Lower", "G" => "Higher", _ => "Same" };
            if (tail == "You may not raise an attribute above 100." || tail == "You have no attribute points to raise this attribute.")
                return Frame(Purchase + (tail.StartsWith("You may", StringComparison.Ordinal) ? "006338" : "006341"), variant,
                    ("stat", StatName(stat) ?? stat), ("base", baseline), ("current", value)) ?? raw;
            if (tail != Ask.Replace("=statName=", stat))
                return raw;
            string key = color == "" ? "Your =statName= is {{C|=baseValue=}}.\n\n"
                : "Your base =statName= is {{C|=baseValue=}}, modified to {{" + color + "|=value=}}.\n\n";
            var name = ("statName", StatName(stat) ?? stat);
            string description = Frame(Confirmation, key, name, ("baseValue", baseline), ("value", value));
            string question = Frame(Confirmation, Ask, name);
            return description == null || question == null ? raw
                : NativeParameterReplacers.StripRoundMarks(description).TrimEnd() + "\n\n" + question;
        }
    }

    [HarmonyPatch]
    internal static class CharacterSheetDisplayPatch
    {
        private static readonly MethodInfo Show = AccessTools.Method(typeof(StatusScreen), nameof(StatusScreen.Show));

        private static IEnumerable<MethodBase> TargetMethods() => new[] { Show, AccessTools.DeclaredMethod(typeof(StatusScreen), "WriteStat") };

        private static ScreenBuffer Line(ScreenBuffer buffer, string text, bool markup, bool horizontal, bool vertical, List<string> imposters, int maximum)
            => buffer.Write(CharacterSheetText.Display(text), markup, horizontal, vertical, imposters, maximum);

        private static ScreenBuffer At(ScreenBuffer buffer, int x, int y, string text, bool markup)
            => buffer.WriteAt(x, y, CharacterSheetText.Display(text), markup);

        private static ScreenBuffer StatLine(ScreenBuffer buffer, string text, bool markup, bool horizontal, bool vertical, List<string> imposters, int maximum)
            => buffer.Write(CharacterSheetText.Attribute(text), markup, horizontal, vertical, imposters, maximum);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var code = instructions.ToList();
            var write = AccessTools.Method(typeof(ScreenBuffer), nameof(ScreenBuffer.Write),
                new[] { typeof(string), typeof(bool), typeof(bool), typeof(bool), typeof(List<string>), typeof(int) });
            var writeAt = AccessTools.Method(typeof(ScreenBuffer), nameof(ScreenBuffer.WriteAt), new[] { typeof(int), typeof(int), typeof(string), typeof(bool) });
            var strip = AccessTools.Method(typeof(ColorUtility), nameof(ColorUtility.StripFormatting), new[] { typeof(ReadOnlySpan<char>) });
            var name = AccessTools.PropertyGetter(typeof(BasePronounProvider), nameof(BasePronounProvider.Name));
            var title = AccessTools.Method(typeof(Grammar), nameof(Grammar.MakeTitleCase), new[] { typeof(string) });
            bool isSheet = __originalMethod == Show;
            var line = AccessTools.Method(typeof(CharacterSheetDisplayPatch), isSheet ? nameof(Line) : nameof(StatLine));
            foreach (var op in code.Where(op => op.Calls(write)))
            {
                op.opcode = OpCodes.Call;
                op.operand = line;
            }
            if (!isSheet)
                return code;
            foreach (var op in code.Where(op => op.Calls(writeAt) || op.Calls(strip)))
            {
                op.operand = op.Calls(strip) ? AccessTools.Method(typeof(CharacterSheetText), nameof(CharacterSheetText.Measure))
                    : AccessTools.Method(typeof(CharacterSheetDisplayPatch), nameof(At));
                op.opcode = OpCodes.Call;
            }
            for (int i = 0; i + 1 < code.Count; i++)
                if (code[i].Calls(name) && code[i + 1].Calls(title) && PlaceNameGenerationPatch.Unlabelled(code[i + 1]))
                {
                    code[i].opcode = OpCodes.Nop;
                    code[i].operand = null;
                    code[i + 1].operand = AccessTools.Method(typeof(LegacyPronounText), nameof(LegacyPronounText.GenderChoice));
                }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class ClassicSkillDisplayPatch
    {
        private const string Scope = "QudL10n.Character.Skills";
        private const string Loading = "Loading Skills.xml";
        private const string Ritual = "You don't have enough skill points.";

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(SkillsAndPowersScreen), nameof(SkillsAndPowersScreen.Show));
            yield return AccessTools.DeclaredMethod(typeof(SkillsAndPowersScreen), nameof(SkillsAndPowersScreen.SelectNode));
            yield return AccessTools.DeclaredPropertyGetter(typeof(SkillFactory), nameof(SkillFactory.Factory));
            yield return AccessTools.DeclaredMethod(typeof(WaterRitualLearnSkill), nameof(WaterRitualLearnSkill.HandleEvent), new[] { typeof(EnteredElementEvent) });
        }

        internal static string Label(string raw) => ClassicInterfaceText.Find(raw == Loading ? "QudL10n.Character.Loading"
            : "QudL10n.DialogueFaction.WaterRitual", raw) ?? raw;

        internal static string RequirementName(IPartEntry entry)
            => QuestText.IsChinese ? entry is MutationEntry mutation ? mutation.GetDisplayName(false) : entry.GetDisplayName() : entry.Name;

        internal static string Price(string[] parts)
        {
            if (!QuestText.IsChinese || parts.Length != 5)
                return string.Concat(parts);
            string key = (parts[2] == "}}sp] {{W|" ? "Known" : "Unknown") + (parts[0] == "[{{C|" ? "Affordable" : "Unaffordable");
            string display = CharacterSheetText.Frame(Scope, key, ("cost", parts[1]), ("name", parts[3]));
            return display != null ? NativeParameterReplacers.StripRoundMarks(display) : string.Concat(parts);
        }

        private static DialogResult Purchase(string original, string sound, bool escape, DialogResult answer, Action<DialogResult> callback,
            SkillEntry skill, PowerEntry power, int cost)
        {
            IBaseSkillEntry entry = (IBaseSkillEntry)power ?? skill;
            string text = QuestText.IsChinese && entry != null
                ? CharacterSheetText.Frame(Scope, "ConfirmPurchase", ("cost", cost.ToString()), ("name", entry.GetDisplayName())) ?? original
                : original;
            return Popup.ShowYesNo(text, sound, escape, answer, callback);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var pack = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var name = AccessTools.Field(typeof(IPartEntry), nameof(IPartEntry.Name));
            var prompt = AccessTools.Method(typeof(Popup), nameof(Popup.ShowYesNo));
            var host = typeof(ClassicSkillDisplayPatch);
            for (int index = 0; index < code.Count; index++)
            {
                var op = code[index];
                if (original.Name == nameof(SkillsAndPowersScreen.Show))
                {
                    if (op.LoadsField(name))
                    {
                        op.opcode = OpCodes.Call;
                        op.operand = AccessTools.DeclaredMethod(host, nameof(RequirementName));
                    }
                    else if (op.Calls(pack) && index >= 14 && code[index - 14].operand is "}}sp] {{W|" or "}}sp] {{w|")
                        op.operand = AccessTools.DeclaredMethod(host, nameof(Price));
                }
                else if (original.Name == nameof(SkillsAndPowersScreen.SelectNode) && op.Calls(prompt) && PlaceNameGenerationPatch.Unlabelled(op))
                {
                    yield return CodeInstruction.LoadLocal(4);
                    yield return CodeInstruction.LoadLocal(5);
                    yield return CodeInstruction.LoadLocal(3);
                    op.operand = AccessTools.DeclaredMethod(host, nameof(Purchase));
                }
                yield return op;
                if (op.LoadsConstant(Loading) || op.LoadsConstant(Ritual))
                    yield return CodeInstruction.Call(host, nameof(Label));
            }
        }
    }

    [HarmonyPatch(typeof(StatusScreen), nameof(StatusScreen.BuyStat))]
    internal static class CharacterSheetPurchasePatch
    {
        private static void Show(string text, string title, string sound, bool copy, bool capitalize, bool dim, bool log, Location2D location)
            => Popup.Show(CharacterSheetText.PurchaseMessage(text), title, sound, copy, capitalize, dim, log, location);

        private static DialogResult Ask(string text, string sound, bool escape, DialogResult answer, Action<DialogResult> callback)
            => Popup.ShowYesNo(CharacterSheetText.PurchaseMessage(text), sound, escape, answer, callback);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var show = AccessTools.Method(typeof(Popup), nameof(Popup.Show));
            var ask = AccessTools.Method(typeof(Popup), nameof(Popup.ShowYesNo));
            foreach (var op in instructions)
            {
                if (op.Calls(show) || op.Calls(ask))
                    op.operand = AccessTools.Method(typeof(CharacterSheetPurchasePatch), op.Calls(ask) ? nameof(Ask) : nameof(Show));
                yield return op;
            }
        }
    }
}
