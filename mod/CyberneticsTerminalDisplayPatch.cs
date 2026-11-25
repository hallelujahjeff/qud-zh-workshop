namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Text.RegularExpressions;
    using HarmonyLib;
    using XRL;
    using XRL.Language;
    using XRL.UI;

    internal static class CyberneticsTerminalText
    {
        private const string Scope = "QudL10n.Character.Cybernetics";
        private const string Mark = "〔第2轮〕";
        private const string Credits = " Credits: ", Tier = " License Tier: ", Used = " Points Used: ";
        private const string Duplicate = " {{R|[already installed]}}";
        private const string NoRemove = " {{R|[cannot be uninstalled]}}";
        private const string Destroy = "{{R|[destroyed on uninstall]}}";
        private const string NoCredits = " {{R|insufficent credits}}";
        private static readonly string[] InstallWarnings = { Destroy };
        private static readonly string[] RemoveWarnings = { " " + Destroy, NoRemove };
        private static readonly string[] FooterFields = { Credits, Tier, Used };
        private static readonly (string Key, string Prefix, string Suffix)[] Rejections =
        {
            ("AlreadyPresent", "Cybernetics already present:\n  -", "\n\nPlease uninstall existing implant."),
            ("CapacityShort", "Insufficent license points to install:\n  -", "\n\nPlease uninstall an implant or upgrade your license."),
            ("Condition", "Error: Condition inadequate for installation\n  -", "\n\nPlease supply a replacement."),
        };
        private static readonly Regex Capacity = new Regex(@" \{\{([CR])\|\[(-?\d+) license points?\]\}\}\z");
        private static readonly Regex Upgrade = new Regex(@"\AUpgrade Your License \[\{\{C\|(-?\d+)\}\} credits?\]\z");

        private static string Read(string key) => Strings.TryGetString(Scope, key, out string text) && !string.IsNullOrEmpty(text) ? text : null;
        private static string Unmark(string text) => NativeParameterReplacers.StripRoundMarks(text);

        private static string Frame(string key, params (string Name, string Value)[] arguments)
        {
            string text = Read(key);
            if (text == null)
                return null;
            var builder = text.StartReplace();
            foreach (var (name, value) in arguments)
                builder.SetArgument(name, Unmark(value), Silent: true);
            return builder.ToString();
        }

        private static string Middle(string raw, string prefix, string suffix)
            => raw.Length > prefix.Length + suffix.Length && raw.StartsWith(prefix, StringComparison.Ordinal)
                && raw.EndsWith(suffix, StringComparison.Ordinal) ? raw.Substring(prefix.Length, raw.Length - prefix.Length - suffix.Length) : null;

        internal static string Literal(string raw)
        {
            if (!QuestText.IsChinese || raw == null)
                return raw;
            string text = Read(raw);
            return text != null && !text.Contains('=') ? text : raw;
        }

        internal static string Page(TerminalScreen screen, string raw)
        {
            switch (screen)
            {
                case CyberneticsScreenMainMenu:
                    const string welcome = "Welcome, Aristocrat, to a becoming nook. ";
                    const string grand = " one step closer to the Grand Unification. Please choose from the following options.";
                    if (Middle(raw, welcome, grand) == null || screen.Terminal?.Subject == null)
                        return raw;
                    var subject = screen.Terminal.Subject;
                    return Frame("Welcome", ("subject", subject.IsPlayer() ? "您" : CombatNoticeText.Actor(subject))) ?? raw;
                case CyberneticsScreenInstall:
                    return EmptyPage(raw, "\n\n{{R|<No implants available>}}");
                case CyberneticsScreenRemove:
                    return EmptyPage(raw, "\n\n{{R|<no implants installed>}}");
                case CyberneticsScreenUpgrade:
                    return UpgradePage(raw);
                case CyberneticsInstallResult:
                    return Result(raw, installing: true);
                case CyberneticsRemoveResult:
                    return Result(raw, installing: false);
                case CyberneticsScreenSimpleText:
                    return Rejection(raw);
                default:
                    return Literal(raw);
            }
        }

        private static string EmptyPage(string raw, string empty)
        {
            if (!raw.EndsWith(empty, StringComparison.Ordinal))
                return Literal(raw);
            string label = Read(raw[..^empty.Length]), detail = Read(empty);
            return label != null && detail != null ? Unmark(label) + detail : raw;
        }

        private static string UpgradePage(string raw)
        {
            const string prefix = "\nRemember, Aristocrat, your base license tier is {{C|";
            int split = raw.LastIndexOf(prefix, StringComparison.Ordinal);
            if (split < 0)
                return Literal(raw);
            string tier = Middle(raw[split..], prefix, "}}."), body = Read(raw[..split]);
            string detail = tier == null ? null : Frame("BaseTier", ("tier", tier));
            return body != null && detail != null ? Unmark(body) + detail : raw;
        }

        private static string Rejection(string raw)
        {
            foreach (var (key, prefix, suffix) in Rejections)
                if (Middle(raw, prefix, suffix) is string implant)
                    return Frame(key, ("implant", implant)) ?? raw;
            return Literal(raw);
        }

        private static string Result(string raw, bool installing)
        {
            const string interfaceLine = "Interfacing with nervous system...................\n";
            const string complete = ".....Complete!\n\n";
            const string installed = "Congratulations! Your cybernetic implant was successfully installed.\n";
            const string becoming = "You are becoming.";
            const string congratulations = "Congratulations! ";
            const string uninstalled = "Your cybernetic implant was successfully uninstalled.";
            string begin = installing ? "Installing " : "Uninstalling ";
            string dots = installing ? ".............\n" : "...........\n";
            int start = raw.IndexOf("\n" + begin, StringComparison.Ordinal) + 1;
            int lineEnd = raw.IndexOf(dots + interfaceLine, start, StringComparison.Ordinal);
            int finish = raw.IndexOf(complete, StringComparison.Ordinal);
            string tail = installing ? installed + becoming : congratulations + uninstalled;
            if (start == 0 || lineEnd <= start + begin.Length || finish < lineEnd || raw[(finish + complete.Length)..] != tail)
                return raw;
            string heading = Frame(installing ? "Installing" : "Uninstalling", ("implant", raw.Substring(start + begin.Length, lineEnd - start - begin.Length)));
            string connection = Read(interfaceLine), ending = Read(complete);
            string preamble = Read(installing ? installed : congratulations), final = Read(installing ? becoming : uninstalled);
            return heading != null && connection != null && ending != null && preamble != null && final != null
                ? raw[..start] + Unmark(heading) + Unmark(connection) + raw[(lineEnd + dots.Length + interfaceLine.Length)..finish]
                    + Unmark(ending) + Unmark(preamble) + final : raw;
        }

        internal static string Option(TerminalScreen screen, int index, string raw)
        {
            if (index == screen.Options.Count - 1 || screen is not (CyberneticsScreenInstall or CyberneticsScreenRemove
                or CyberneticsScreenInstallLocation or CyberneticsScreenUpgrade))
                return Literal(raw);
            if (screen is CyberneticsScreenInstall)
            {
                if (raw.EndsWith(Duplicate, StringComparison.Ordinal) && Read(Duplicate) is string warning)
                    return Unmark(raw[..^Duplicate.Length]) + warning;
                var capacity = Capacity.Match(raw);
                string label = capacity.Success ? Frame("Capacity", ("cost", capacity.Groups[2].Value)) : null;
                return label == null ? raw : Unmark(raw[..capacity.Index]) + " " + Unmark(label).Color(capacity.Groups[1].Value) + Mark;
            }
            if (screen is CyberneticsScreenUpgrade)
            {
                bool insufficient = raw.EndsWith(NoCredits, StringComparison.Ordinal);
                var cost = Upgrade.Match(insufficient ? raw[..^NoCredits.Length] : raw);
                string label = cost.Success ? Frame("Upgrade", ("cost", cost.Groups[1].Value)) : null;
                string warning = insufficient ? Read(NoCredits) : "";
                return label == null || warning == null ? raw : Unmark(label) + Unmark(warning) + Mark;
            }

            string content = raw, warnings = "";
            bool replacing = screen is CyberneticsScreenInstallLocation;
            foreach (string suffix in replacing ? InstallWarnings : RemoveWarnings)
                if (content.EndsWith(suffix, StringComparison.Ordinal) && Read(suffix) is string warning)
                {
                    content = content[..^suffix.Length];
                    warnings = Unmark(warning) + warnings;
                }
            string separator = replacing ? " [will replace " : " [";
            int bracket = content.LastIndexOf(separator, StringComparison.Ordinal);
            if (bracket < 0 || !content.EndsWith("]", StringComparison.Ordinal))
                return replacing ? Frame("Slot", ("slot", raw)) ?? raw : raw;
            string outer = content[..bracket], inner = content[(bracket + separator.Length)..^1];
            return Frame(replacing ? "Replace" : "UninstallChoice", ("implant", replacing ? inner : outer),
                ("slot", replacing ? outer : inner), ("warning", warnings)) ?? raw;
        }

        internal static string ModernFooter(string raw)
        {
            if (!QuestText.IsChinese || !raw.StartsWith(Credits, StringComparison.Ordinal))
                return raw;
            int tier = raw.IndexOf(" " + Tier, Credits.Length, StringComparison.Ordinal);
            int used = tier < 0 ? -1 : raw.IndexOf(" " + Used, tier + Tier.Length + 1, StringComparison.Ordinal);
            return tier >= 0 && used >= 0 ? Frame("Footer", ("credits", raw[Credits.Length..tier]),
                ("tier", raw[(tier + Tier.Length + 1)..used]), ("used", raw[(used + Used.Length + 1)..])) ?? raw : raw;
        }

        internal static string ClassicFooter(string raw)
        {
            if (!QuestText.IsChinese)
                return raw;
            foreach (string prefix in FooterFields)
                if (Middle(raw, prefix, " ") is string value && Read(prefix) is string text)
                    return Unmark(text) + value + (prefix == Used ? Mark : "") + " ";
            return raw;
        }
    }

    [HarmonyPatch(typeof(CyberneticsScreen), nameof(CyberneticsScreen.BeforeRender))]
    internal static class CyberneticsFooterPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            int footer = code.FindIndex(op => op.opcode == OpCodes.Stind_Ref);
            int[] labels = Enumerable.Range(0, code.Count - 1).Where(i => code[i].Calls(concat)
                && PlaceNameGenerationPatch.Unlabelled(code[i + 1])).ToArray();
            if (footer < 0 || labels.Length != 3 || !PlaceNameGenerationPatch.Unlabelled(code[footer]))
                return code;
            foreach (int label in labels.Reverse())
                code.Insert(label + 1, CodeInstruction.Call(typeof(CyberneticsTerminalText), nameof(CyberneticsTerminalText.ClassicFooter)));
            code.Insert(footer, CodeInstruction.Call(typeof(CyberneticsTerminalText), nameof(CyberneticsTerminalText.ModernFooter)));
            return code;
        }
    }

    [HarmonyPatch(typeof(CyberneticsTerminal), "_ShowTerminal")]
    internal static class CyberneticsScrollLabelPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            int[] labels = Enumerable.Range(0, code.Count - 1).Where(i => code[i].LoadsConstant("<more...>")
                && PlaceNameGenerationPatch.Unlabelled(code[i + 1])).ToArray();
            if (labels.Length == 2)
                foreach (int label in labels.Reverse())
                    code.Insert(label + 1, CodeInstruction.Call(typeof(CyberneticsTerminalText), nameof(CyberneticsTerminalText.Literal)));
            return code;
        }
    }
}
