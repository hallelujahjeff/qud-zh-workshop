namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection.Emit;
    using System.Text.RegularExpressions;
    using ConsoleLib.Console;
    using HarmonyLib;
    using Qud.API;
    using XRL;
    using XRL.Language;
    using XRL.Names;
    using XRL.World;
    using XRL.World.Parts;
    using XRL.World.Text;
    using XRL.World.WorldBuilders;

    internal sealed class LairNamePool
    {
        internal readonly List<NamePrefix> Prefixes;
        internal readonly List<NameInfix> Infixes;
        internal readonly List<NamePostfix> Postfixes;
        private readonly Dictionary<string, string>[] translations;

        internal LairNamePool((string Source, string Chinese, int Weight)[] prefixes,
            (string Source, string Chinese, int Weight)[] infixes, (string Source, string Chinese, int Weight)[] postfixes)
        {
            Prefixes = prefixes.Select(row => new NamePrefix { Name = row.Source, Weight = row.Weight }).ToList();
            Infixes = infixes.Select(row => new NameInfix { Name = row.Source, Weight = row.Weight }).ToList();
            Postfixes = postfixes.Select(row => new NamePostfix { Name = row.Source, Weight = row.Weight }).ToList();
            translations = new[] { prefixes, infixes, postfixes }
                .Select(pool => pool.ToDictionary(row => row.Source, row => row.Chinese, StringComparer.Ordinal)).ToArray();
        }

        internal string Translate(int pool, string piece) => translations[pool].GetValueOrDefault(piece);
    }

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.GiveProperName))]
    internal static class LairNameRun
    {
        private const string SourceKey = "QudZh.LairName.Source";
        private const string DisplayKey = "QudZh.LairName.Display";

        [ThreadStatic]
        private static Dictionary<string, string> active;

        internal static bool Active => active != null;

        internal static string Localized(string raw) => raw == null ? null : active?.GetValueOrDefault(raw);

        internal static void Remember(string raw, string localized)
        {
            if (!string.IsNullOrEmpty(raw) && !string.IsNullOrEmpty(localized))
                active?.TryAdd(raw, localized);
        }

        internal static string Capture(Func<string> generate, out string display)
        {
            display = null;
            if (!QuestText.IsChinese)
                return generate();
            var previous = active;
            active = new Dictionary<string, string>(StringComparer.Ordinal);
            try
            {
                string raw = generate();
                display = Localized(raw);
                return raw;
            }
            finally
            {
                active = previous;
            }
        }

        internal static string Display(GameObject owner, string raw)
            => QuestText.IsChinese && raw != null && owner.GetStringProperty(SourceKey) == raw
                ? owner.GetStringProperty(DisplayKey) : null;

        private static void Prefix(GameObject __instance, string Name, string Special,
            out Dictionary<string, string> __state)
        {
            __state = active;
            active = QuestText.IsChinese && Special == "Lair" && string.IsNullOrEmpty(Name)
                && __instance.GetIntProperty("LairOwner") != 0
                ? new Dictionary<string, string>(StringComparer.Ordinal) : null;
        }

        private static void Postfix(GameObject __instance, string __result)
        {
            if (Localized(__result) is string display)
            {
                __instance.SetStringProperty(SourceKey, __result);
                __instance.SetStringProperty(DisplayKey, display);
            }
        }

        private static void Finalizer(Dictionary<string, string> __state) => active = __state;
    }

    [HarmonyPatch(typeof(NameStyle), nameof(NameStyle.Generate))]
    internal static class LairNameStockPoolPatch
    {
        private sealed class StyleState
        {
            internal List<NamePrefix> Prefixes;
            internal List<NameInfix> Infixes;
            internal List<NamePostfix> Postfixes;
            internal string Hyphen;
            internal string Separator;
        }

        private static void Prefix(NameStyle __instance, out StyleState __state)
        {
            __state = null;
            if (!LairNameRun.Active || !LairNamePools.Styles.TryGetValue(__instance.Name, out var pool))
                return;
            __state = new StyleState { Prefixes = __instance.Prefixes, Infixes = __instance.Infixes,
                Postfixes = __instance.Postfixes, Hyphen = __instance.HyphenSeparator, Separator = __instance.NameSeparator };
            // Run the original generator on the stock rows. Only its accepted draws acquire a display alias.
            __instance.Prefixes = pool.Prefixes;
            __instance.Infixes = pool.Infixes;
            __instance.Postfixes = pool.Postfixes;
            __instance.HyphenSeparator = "-";
            __instance.NameSeparator = " ";
        }

        private static void Finalizer(NameStyle __instance, StyleState __state)
        {
            if (__state == null)
                return;
            __instance.Prefixes = __state.Prefixes;
            __instance.Infixes = __state.Infixes;
            __instance.Postfixes = __state.Postfixes;
            __instance.HyphenSeparator = __state.Hyphen;
            __instance.NameSeparator = __state.Separator;
        }
    }

    internal static class LairNameText
    {
        private const string NoteKey = "QudZh.LairName.Note.";
        private const string EnglishLair = "the lair of ";
        private const string ChineseLair = "的巢穴";
        private const string LegendaryPrefix = "legendary ";
        private const string SpeciesContext = "QudNativeReview Apparent Species";
        private const string TitleContext = "QudNativeReview Name Style Lair Hero Title";
        private const string TitleTemplate = "Template legendary =creatureType=";
        private static readonly Regex Legendary = new(@"^(?<name>.+?)\s*[,，]\s*legendary (?<species>[^,，]+)$",
            RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);

        internal static string LegendaryTitle(string title)
        {
            if (!QuestText.IsChinese || title == null || !title.StartsWith(LegendaryPrefix, StringComparison.OrdinalIgnoreCase))
                return title;
            string species = title.Substring(LegendaryPrefix.Length);
            string template = ClassicInterfaceText.Find(TitleContext, TitleTemplate) ?? "传奇=creatureType=";
            return template.StartReplace()
                .SetArgument("creatureType", ClassicInterfaceText.Find(SpeciesContext, species) ?? species, Silent: true)
                .ToString();
        }

        internal static string Terrain(string source)
            => source != null && LairNamePools.Terrain.TryGetValue(source, out var display) ? display : source;

        private static string Present(string source, string rawName, string displayName, string ownerTitle = null)
        {
            if (string.IsNullOrEmpty(source))
                return source;
            string plain = ColorUtility.StripFormatting(source);
            bool english = plain.StartsWith(EnglishLair, StringComparison.OrdinalIgnoreCase);
            if (english || plain.EndsWith(ChineseLair, StringComparison.Ordinal))
            {
                string owner = english ? plain.Substring(EnglishLair.Length) : plain[..^ChineseLair.Length];
                var parts = Legendary.Match(owner);
                if (parts.Success)
                {
                    string name = parts.Groups["name"].Value.Trim();
                    string title = LegendaryTitle(LegendaryPrefix + parts.Groups["species"].Value.Trim());
                    string display = title + "「" + ReplaceOwnerName(name, rawName, displayName) + "」";
                    return (source.Contains("{{M|", StringComparison.Ordinal) ? "{{M|" + display + "}}" : display) + ChineseLair;
                }
            }
            string localized = ReplaceOwnerName(source, rawName, displayName);
            return ownerTitle == null ? localized : localized.Replace(ownerTitle, LegendaryTitle(ownerTitle), StringComparison.Ordinal);
        }

        private static string ReplaceOwnerName(string source, string raw, string display)
            => string.IsNullOrEmpty(raw) ? source
                : Regex.Replace(source, "(?<![A-Za-z0-9])" + Regex.Escape(raw) + "(?![A-Za-z0-9])", _ => display);

        internal static string Legacy(string source) => Present(source, null, null);

        internal static string Note(JournalMapNote note)
        {
            if (The.Game?.StringGameState is { } state && state.TryGetValue(NoteKey + note.ID, out string display))
                return display;
            return note.Category == "Lairs" ? Legacy(note.Text) : note.Text;
        }

        internal static void Record(GeneratedLocationInfo location)
        {
            if (location.ownerID == null || !The.ZoneManager.CachedObjects.TryGetValue(location.ownerID, out var owner))
                return;
            string raw = owner.DisplayNameBase;
            string display = LairNameRun.Display(owner, raw);
            if (display == null || JournalAPI.GetMapNote(location.secretID) is not JournalMapNote note)
                return;
            string title = owner.GetPart<Titles>()?.TitleList?.Split(new[] { ";;" }, StringSplitOptions.None)
                .FirstOrDefault(value => value.StartsWith(LegendaryPrefix, StringComparison.OrdinalIgnoreCase));
            string rendered = Present(note.Text, raw, display, title);
            The.Game.StringGameState.TryAdd(NoteKey + note.ID, rendered);
            PlaceText.Remember(note.Text, rendered);
            if (!ZoneID.Parse(location.targetZone, out _, out _, out _, out _, out _, out int bottom))
                return;
            for (int depth = note.ZoneZ; depth <= bottom; depth++)
            {
                string zone = ZoneID.Assemble(note.WorldID, location.zoneLocation, depth);
                string context = The.Game.GetStringGameState("ZoneNameContext_" + zone, null);
                PlaceText.Remember(context, Present(context, raw, display, title));
            }
        }
    }

    [HarmonyPatch(typeof(JoppaWorldBuilder), nameof(JoppaWorldBuilder.AddLairAt))]
    internal static class LairNameRegistrationPatch
    {
        private static void Postfix(JoppaWorldBuilder __instance, bool __result)
        {
            if (__result && QuestText.IsChinese)
                LairNameText.Record(__instance.worldInfo.lairs.Last());
        }
    }

    [HarmonyPatch(typeof(LocationFinder), nameof(LocationFinder.TriggerFind))]
    internal static class LairDiscoveryNamePatch
    {
        private static string Present(string original, JournalMapNote note)
        {
            if (!QuestText.IsChinese)
                return original;
            string display = PlaceText.MapName(note);
            return display == note.Text ? original : display;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            int start = code.FindIndex(op => op.LoadsConstant("LocationFinder Lair =locName="));
            if (start < 0)
                return code;
            var argument = AccessTools.DeclaredMethod(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument));
            var render = AccessTools.DeclaredMethod(typeof(object), nameof(ToString), Type.EmptyTypes);
            int set = code.FindIndex(start + 1, op => op.Calls(argument));
            if (set <= start + 3 || set + 1 >= code.Count || !code[set - 3].LoadsConstant("location")
                || !code[set - 2].IsLdloc() || !code[set + 1].Calls(render))
                return code;
            var note = code[set - 2];
            code.InsertRange(set + 2, new[] { new CodeInstruction(note.opcode, note.operand),
                CodeInstruction.Call(typeof(LairDiscoveryNamePatch), nameof(Present)) });
            return code;
        }
    }
}
