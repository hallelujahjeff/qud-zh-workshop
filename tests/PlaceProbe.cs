using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Xml.Linq;
using HarmonyLib;
using Qud.API;
using Qud.UI;
using XRL;
using XRL.Annals;
using XRL.Collections;
using XRL.Core;
using XRL.Names;
using XRL.Rules;
using XRL.UI;
using XRL.World;

internal static partial class QuestPreviewProbe
{
    private static List<(string Channel, string Text)> placeOutput;

    [HarmonyPatch(typeof(IBaseJournalEntry), nameof(IBaseJournalEntry.DisplayMessage))]
    private static class JournalNoticeProbe
    {
        private static bool Prefix(string Message)
        {
            if (placeOutput == null)
                return true;
            placeOutput.Add(("journal", Message));
            return false;
        }
    }

    private static bool VerifyPlaces(Harmony harmony, bool chinese, string catalogPath, string gameData)
    {
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        var generation = Assembly.GetExecutingAssembly().GetType(ns + "PlaceNameGenerationPatch");
        if (generation == null)
            return false;
        var generator = AccessTools.Method(typeof(NameStyle), nameof(NameStyle.Generate));
        Check(PatchProcessor.GetCurrentInstructions(generator).Count(instruction => instruction.operand is MethodInfo method
            && method.DeclaringType == generation && method.Name == "Append") == 7, "Wrong number of stock name draw bindings.");

        var oldCore = XRLCore.Core;
        var oldRandom = Stat.Rnd;
        var oldNamingRandom = Stat.Rand;
        var oldTerminal = CyberneticsTerminal.Instance;
        var oldMaps = JournalAPI.MapNotes;
        var oldObservations = JournalAPI.Observations;
        var oldSultans = JournalAPI.SultanNotes;
        var core = (XRLCore)FormatterServices.GetUninitializedObject(typeof(XRLCore));
        var game = (XRLGame)FormatterServices.GetUninitializedObject(typeof(XRLGame));
        var player = (GameObject)FormatterServices.GetUninitializedObject(typeof(GameObject));
        GC.SuppressFinalize(player);
        player.RegisteredEvents = EventRegistry.Get();
        player.PartsList = new PartRack(8);
        game.StringGameState = new Dictionary<string, string>();
        game.IntGameState = new Dictionary<string, int>();
        game.BooleanGameState = new Dictionary<string, bool>();
        game.RegisteredEvents = EventRegistry.Get();
        game.Player = new GamePlayer { _Body = player };
        game.TimeTicks = 43602;
        core.Game = game;
        XRLCore.Core = core;
        CyberneticsTerminal.Instance = (CyberneticsTerminal)FormatterServices.GetUninitializedObject(typeof(CyberneticsTerminal));
        JournalAPI.MapNotes = new List<JournalMapNote>();
        JournalAPI.Observations = new List<JournalObservation>();
        JournalAPI.SultanNotes = new List<JournalSultanNote>();
        placeOutput = new List<(string Channel, string Text)>();
        try
        {
            const string stateKey = "QudL10n.RightPanel.PresentedPlace.";
            var style = new NameStyle
            {
                Name = "Qudish Site",
                Format = "TitleCase",
                PrefixAmount = "1",
                PostfixAmount = "1",
                HyphenationChance = 100,
                Prefixes = new List<NamePrefix> { new NamePrefix { Name = "a" } },
                Postfixes = new List<NamePostfix> { new NamePostfix { Name = "bal" } },
            };
            string raw = style.Generate();
            string translated = chinese ? "阿·巴尔" : raw;
            Check(raw == "A-Bal", "Actual stock name was altered: " + raw);
            Check(chinese ? game.StringGameState[stateKey + raw] == translated : game.StringGameState.Count == 0,
                "Name generation did not remember the expected display.");

            // Use the same stock method and RNG seed with and without the name hook.
            style.Prefixes.Add(new NamePrefix { Name = "ala", Weight = 5 });
            style.Postfixes.Add(new NamePostfix { Name = "kesh", Weight = 3 });
            string[] DrawNames()
            {
                Stat.Rnd = new Random(90521);
                Stat.Rand = new Random(10429);
                return Enumerable.Range(0, 24).Select(_ => style.Generate()).Append(Stat.Rnd.Next().ToString())
                    .Append(Stat.Rand.Next().ToString()).ToArray();
            }
            var patched = DrawNames();
            harmony.Unpatch(generator, HarmonyPatchType.Transpiler, harmony.Id);
            try
            {
                Check(DrawNames().SequenceEqual(patched), "Name hook changed the original choices or random sequence.");
            }
            finally
            {
                harmony.CreateClassProcessor(generation).Patch();
            }

            style.Prefixes = new List<NamePrefix> { new NamePrefix { Name = "FixtureMissingSyllable" } };
            string unknown = style.Generate();
            Check(!game.StringGameState.ContainsKey(stateKey + unknown), "An incomplete name was saved as translated.");

            style.Prefixes = new List<NamePrefix> { new NamePrefix { Name = "a" } };
            style.Postfixes = new List<NamePostfix> { new NamePostfix { Name = "bal" } };
            int terrainCount = VerifyTerrainNames(style, raw, translated, chinese, catalogPath, gameData);
            VerifyZoneCaptions(raw, translated, chinese);

            var note = new JournalMapNote { Category = "Historic Sites", Text = raw, ID = "harmony-generated-place" };
            var displayCache = AccessTools.Field(typeof(JournalMapNote), "_displayText");
            displayCache.SetValue(note, raw + "\n{{Y|Directions fixture}}");
            Check(note.GetDisplayText() == translated + "\n{{Y|Directions fixture}}" && note.Text == raw
                && (string)displayCache.GetValue(note) == raw + "\n{{Y|Directions fixture}}",
                "Map note changed the raw name, cached text or layout.");
            var custom = new JournalMapNote { Category = "Named Locations", Text = "Bethesda Susa", ID = "harmony-player-place" };
            displayCache.SetValue(custom, custom.Text);
            Check(custom.GetDisplayText() == "Bethesda Susa", "A player-authored name was translated.");

            var forgotten = new JournalMapNote { Category = "Ruins", Text = QudHistoryFactory.GetForgottenRuinsName() };
            forgotten.Reveal("fixture");
            Check(placeOutput.Count == 1 && placeOutput[0].Channel == "journal"
                && (chinese ? placeOutput[0].Text == "你把一处失落遗迹的位置记在日志的「{{W|地点 > 遗迹}}」栏。"
                    : placeOutput[0].Text.Contains("some forgotten ruins")), "Wrong forgotten ruin notice.");
            Check(forgotten.Revealed && forgotten.LearnedFrom == "fixture" && forgotten.Time == game.TimeTicks,
                "Map reveal state or time changed.");
            var silent = new JournalMapNote { Category = "Historic Sites", Text = raw };
            silent.Reveal("fixture", true);
            Check(placeOutput.Count == 1 && silent.Revealed, "A silent map reveal emitted output or skipped the original update.");
            forgotten.Reveal("again");
            Check(placeOutput.Count == 1 && forgotten.LearnedFrom == "fixture", "The same discovery emitted twice.");
            int revealCount = VerifyMapNoticeVariants(raw, translated, chinese, catalogPath);
            JournalAPI.MapNotes.Clear();

            string header = chinese ? "埃列什基伽勒带来了来自薄界的见解：\n\n"
                : "Ereshkigal delivers insight from the Thin World:\n\n";
            JournalAPI.MapNotes.Add(note);
            ActivateTerminal(note, header + (chinese ? "地点：" + translated : "The location of " + raw));
            Check(placeOutput[1].Channel == "journal"
                && (chinese ? placeOutput[1].Text == "你把" + translated + "的位置记在日志的「{{W|地点 > 历史遗址}}」栏。"
                    : placeOutput[1].Text.Contains(raw)), "Wrong historic site notice after terminal popup.");

            var observation = new JournalObservation { Text = "Rumor fixture", ID = "harmony-rumor" };
            JournalAPI.Observations.Add(observation);
            ActivateTerminal(observation, header + observation.Text);
            Check(placeOutput[1].Channel == "journal", "Terminal reveal order changed for a regular journal note.");
            System.Console.WriteLine("Locations verified: original name and RNG, " + terrainCount
                + " terrain styles, 3 HUD routes, " + revealCount + " map notices and both terminal branches.");
            return true;
        }
        finally
        {
            placeOutput = null;
            JournalAPI.MapNotes = oldMaps;
            JournalAPI.Observations = oldObservations;
            JournalAPI.SultanNotes = oldSultans;
            CyberneticsTerminal.Instance = oldTerminal;
            Stat.Rnd = oldRandom;
            Stat.Rand = oldNamingRandom;
            XRLCore.Core = oldCore;
        }
    }

    private static int VerifyMapNoticeVariants(string source, string display, bool chinese, string catalogPath)
    {
        const string prefix = "HallelujahJeff.QudZh.Places:Reveal:";
        const string forgotten = " (forgotten)";
        int tested = 0;
        foreach (var row in XElement.Load(catalogPath).Elements("string"))
        {
            string id = (string)row.Attribute("ID");
            if (!id.StartsWith(prefix, StringComparison.Ordinal))
                continue;
            string key = id.Substring(prefix.Length);
            bool hidden = key.EndsWith(forgotten, StringComparison.Ordinal);
            string category = hidden ? key.Substring(0, key.Length - forgotten.Length) : key;
            string name = hidden ? QudHistoryFactory.GetForgottenRuinsName() : source;
            var note = new JournalMapNote { Category = category, Text = name };
            placeOutput.Clear();
            note.Reveal("fixture");
            string expected = chinese
                ? ((string)row.Attribute("Value")).Replace("=tab=", "地点").Replace("=place=", category == "Named Locations" ? source : display)
                : "You note the location of " + name + " in the {{W|Locations > " + category + "}} section of your journal.";
            Check(placeOutput.Count == 1 && placeOutput[0] == ("journal", expected) && note.Text == name,
                "Wrong map notice or source for " + category + ": " + string.Join(" | ", placeOutput));
            tested++;
        }
        Check(tested == 13, "Some reviewed map notice variants were missing.");
        return tested;
    }

    private static int VerifyTerrainNames(NameStyle baseStyle, string source, string display, bool chinese, string catalogPath, string gameData)
    {
        const string prefix = "HallelujahJeff.QudZh.Places:Terrain:";
        var templates = XElement.Load(catalogPath).Elements("string")
            .Where(row => ((string)row.Attribute("ID")).StartsWith(prefix, StringComparison.Ordinal))
            .ToDictionary(row => ((string)row.Attribute("ID")).Substring(prefix.Length), row => (string)row.Attribute("Value"));
        if (templates.Count == 0)
            return 0;
        var table = AccessTools.Field(typeof(NameStyles), "_NameStyleTable");
        var defaults = AccessTools.Field(typeof(NameStyles), "_DefaultTemplateVars");
        object oldTable = table.GetValue(null);
        object oldDefaults = defaults.GetValue(null);
        table.SetValue(null, new Dictionary<string, NameStyle> { [baseStyle.Name] = baseStyle });
        defaults.SetValue(null, new Dictionary<string, List<NameValue>>());
        int checkedCount = 0;
        try
        {
            var originals = XElement.Load(Path.Combine(gameData, "Naming.xml")).Descendants("namestyle")
                .Where(style => (string)style.Attribute("Base") == baseStyle.Name);
            foreach (var original in originals)
            {
                string style = (string)original.Attribute("Name");
                string rawFormat = (string)original.Element("templates").Element("template").Attribute("Name");
                string key = style.Length + ":" + style + rawFormat.Substring(0, rawFormat.Length - "=name=".Length);
                if (!templates.TryGetValue(key, out string localized))
                    continue;
                var derived = new NameStyle { Name = style, Base = baseStyle.Name,
                    Templates = new List<NameTemplate> { new NameTemplate { Name = rawFormat } } };
                string raw = derived.Generate();
                Check(raw == rawFormat.Replace("=name=", source), "Original terrain name changed for " + style);
                bool mapped = The.Game.StringGameState.TryGetValue("QudL10n.RightPanel.PresentedPlace." + raw, out string presented);
                Check(chinese ? mapped && presented == localized.Replace("=name=", display) : !mapped,
                    "Wrong terrain presentation for " + style + ": " + presented);
                checkedCount++;
            }
        }
        finally
        {
            defaults.SetValue(null, oldDefaults);
            table.SetValue(null, oldTable);
        }
        Check(checkedCount == templates.Count && checkedCount == 17, "Some terrain templates have no exact stock equivalent.");
        return checkedCount;
    }

    private static void VerifyZoneCaptions(string source, string display, bool chinese)
    {
        var patch = Assembly.GetExecutingAssembly().GetType("HallelujahJeff.QudZhWorkshopProbe.ZoneCaptionPatch");
        var modern = AccessTools.Method(typeof(PlayerStatusBar), "BeginEndTurn");
        var classic = AccessTools.Method(typeof(Sidebar), nameof(Sidebar.Render));
        MethodInfo modernCaption = patch.GetMethod("StatusCaption", PrivateStatic);
        MethodInfo classicCaption = patch.GetMethod("SidebarCaption", PrivateStatic);
        Check(PatchProcessor.GetCurrentInstructions(modern).Count(instruction => instruction.Calls(modernCaption)) == 2,
            "Missing stock modern HUD location bindings.");
        Check(PatchProcessor.GetCurrentInstructions(classic).Count(instruction => instruction.Calls(classicCaption)) == 1,
            "Missing stock classic HUD location binding.");

        var zone = (Zone)FormatterServices.GetUninitializedObject(typeof(Zone));
        GC.SuppressFinalize(zone);
        const string id = "JoppaWorld.0.0.1.1.10";
        AccessTools.Field(typeof(Zone), "_ZoneID").SetValue(zone, id);
        var cache = AccessTools.Field(typeof(Zone), "_DisplayName");
        The.Game.StringGameState["ZoneName_" + id] = source;
        foreach (string raw in new[] { source, "{{Y|" + source + "}}", "{{Y|" + source + ", surface}}", "prefix" + source, "Bethesda Susa" })
        {
            cache.SetValue(zone, raw);
            string expected = raw.StartsWith("prefix", StringComparison.Ordinal) ? raw : raw.Replace(source, display);
            if (chinese && raw == "Bethesda Susa")
                expected = "拜塞斯达·苏萨";
            Check((string)modernCaption.Invoke(null, new object[] { zone }) == expected && zone.DisplayName == raw,
                "HUD location changed the expected display, markup, or original name: " + raw);
        }
        The.Game.BooleanGameState["ZoneNamedByPlayer_" + id] = true;
        Check((string)modernCaption.Invoke(null, new object[] { zone }) == "Bethesda Susa",
            "HUD translated a player-named location.");
    }

    private static void ActivateTerminal(IBaseJournalEntry entry, string expected)
    {
        The.Game.IntGameState.Remove("EreshkigalSecret");
        var screen = new GritGateTerminalScreenKnowledge();
        CyberneticsTerminal.Instance._CurrentScreen = screen;
        placeOutput.Clear();
        screen.Activate();
        Check(placeOutput.Count == 2 && placeOutput[0].Channel == "popup"
            && placeOutput[0].Text.Replace("\r\n", "\n") == expected, "Wrong terminal popup or journal order: " + lastPopup);
        Check(entry.Revealed && entry.LearnedFrom == "Ereshkigal" && The.Game.IntGameState["EreshkigalSecret"] == 1
            && CyberneticsTerminal.Instance.CurrentScreen == null, "Terminal reveal state changed.");
    }
}
