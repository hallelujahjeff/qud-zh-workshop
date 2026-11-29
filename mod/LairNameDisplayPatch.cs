namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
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

        internal string Recover(string source)
        {
            string name = source.ToLowerInvariant();
            var candidates = new HashSet<string>(StringComparer.Ordinal);
            void Match(int offset, int pool, string display)
            {
                if (offset == name.Length)
                {
                    if (pool == 3)
                        candidates.Add(display);
                    return;
                }
                if (pool == 3 || candidates.Count > 1)
                    return;
                if (pool == 1)
                    Match(offset, 2, display);
                bool hyphen = offset > 0 && name[offset] == '-';
                if (hyphen)
                    offset++;
                foreach (var (piece, translation) in translations[pool])
                    if (piece.Length > 0 && name.AsSpan(offset).StartsWith(piece, StringComparison.Ordinal))
                        Match(offset + piece.Length, pool == 1 ? 1 : pool + 1,
                            display + (hyphen ? "·" : "") + translation);
            }
            Match(0, 0, "");
            return candidates.Count == 1 ? candidates.Single() : null;
        }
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
        private const string OwnerSource = "QudZh.LairName.OwnerSource.";
        private const string OwnerDisplay = "QudZh.LairName.OwnerDisplay.";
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

        internal static bool IsLairContext(string source)
            => source != null && (source.EndsWith(ChineseLair, StringComparison.Ordinal)
                || source.StartsWith(EnglishLair, StringComparison.OrdinalIgnoreCase));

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

        internal static string ReplaceOwnerName(string source, string raw, string display)
            => string.IsNullOrEmpty(raw) ? source
                : Regex.Replace(source, "(?<![A-Za-z0-9])" + Regex.Escape(raw) + "(?![A-Za-z0-9])", _ => display);

        internal static string Legacy(string source) => Present(source, null, null);

        internal static string Note(JournalMapNote note)
        {
            if (The.Game?.StringGameState is { } state && state.TryGetValue(NoteKey + note.ID, out string display))
                return display;
            if (note.Category != "Lairs")
                return note.Text;
            if (note.ID != null && The.Game?.ObjectGameState?.GetValueOrDefault("JoppaWorldInfo") is WorldInfo world)
            {
                var lair = world.lairs.Find(location => location.secretID == note.ID);
                if (TryOwnerName(lair?.ownerID, out string raw, out string name, lair))
                    return Present(note.Text, raw, name);
            }
            return Legacy(note.Text);
        }

        internal static bool TryOwnerName(string id, out string raw, out string display, GeneratedLocationInfo location = null)
        {
            raw = display = null;
            if (string.IsNullOrEmpty(id) || The.Game is not XRLGame game)
                return false;
            var state = game.StringGameState;
            if (state != null && state.TryGetValue(OwnerSource + id, out raw) && state.TryGetValue(OwnerDisplay + id, out display))
                return true;
            var manager = game.ZoneManager;
            if (manager == null)
                return false;
            var owner = manager.CachedObjects.GetValueOrDefault(id);
            if (owner == null)
            {
                if (location == null && game.ObjectGameState?.GetValueOrDefault("JoppaWorldInfo") is WorldInfo world)
                    location = world.lairs.Find(lair => lair.ownerID == id);
                if (location?.targetZone is string zoneId)
                    owner = manager.CachedZones.GetValueOrDefault(zoneId)?.FindObjectByID(id);
            }
            raw = owner?.DisplayNameBase;
            if (string.IsNullOrEmpty(raw))
                return false;
            display = LairNameRun.Display(owner, raw);
            if (display == null && owner.GetPropertyOrTag("Culture") is string culture
                && LairNamePools.Styles.TryGetValue(culture, out var pool))
                display = pool.Recover(raw);
            return display != null;
        }

        internal static string Context(string source, string zoneId)
        {
            int depth = zoneId.LastIndexOf('.');
            if (depth >= 0 && IsLairContext(source) && JournalAPI.MapNotes != null)
            {
                // The lair's journal note belongs to the surface, including for its underground zones.
                var notes = JournalAPI.GetMapNotesForZone(zoneId[..(depth + 1)] + "10");
                string name = PlaceText.SiteNoteName(notes.Where(note => note.Category == "Lairs"), source);
                if (name != null)
                    return ColorUtility.StripFormatting(name);
            }
            return Legacy(PlaceText.PresentDecorated(source));
        }

        internal static void Record(GeneratedLocationInfo location)
        {
            if (location.ownerID == null || !The.ZoneManager.CachedObjects.TryGetValue(location.ownerID, out var owner))
                return;
            string raw = owner.DisplayNameBase;
            string display = LairNameRun.Display(owner, raw);
            if (display == null || JournalAPI.GetMapNote(location.secretID) is not JournalMapNote note)
                return;
            The.Game.StringGameState[OwnerSource + location.ownerID] = raw;
            The.Game.StringGameState[OwnerDisplay + location.ownerID] = display;
            string title = owner.GetPart<Titles>()?.TitleList?.Split(new[] { ";;" }, StringSplitOptions.None)
                .FirstOrDefault(value => value.StartsWith(LegendaryPrefix, StringComparison.OrdinalIgnoreCase));
            string rendered = Present(note.Text, raw, display, title);
            PlaceText.RememberNote(note.ID, note.Text, rendered);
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
}
