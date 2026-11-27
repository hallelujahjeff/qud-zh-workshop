using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Serialization;
using System.Xml.Linq;
using ConsoleLib.Console;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using HistoryKit;
using Qud.API;
using XRL;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Core;
using XRL.Language;
using XRL.Messages;
using Directions = XRL.Rules.Directions;
using XRL.UI;
using XRL.World;
using XRL.World.AI;
using XRL.World.AI.GoalHandlers;
using XRL.World.Effects;
using XRL.World.Encounters;
using XRL.World.Capabilities;
using Stat = XRL.Rules.Stat;
using XRL.World.Conversations;
using XRL.World.Parts;
using XRL.World.Parts.Mutation;
using XRL.World.Quests;
using XRL.World.Skills;
using XRL.World.Text;
using XRL.World.Text.Delegates;

internal static partial class QuestPreviewProbe
{
    private const BindingFlags PrivateStatic = BindingFlags.NonPublic | BindingFlags.Static;
    private const string Water = "What's Eating the Watervine?";
    private const string RedRock = "Travel to Red Rock";
    private const string RawBody = "Journey two parasangs north of Joppa to Red Rock.";
    private const string ReviewedBody = "向北行进两个帕拉桑，从乔帕前往红岩。";

    private static void Check(bool condition, string reason)
    {
        if (!condition)
            throw new InvalidOperationException(reason);
    }

    private static void Initialize(string language, string path)
    {
        UnityEngine.Debug.unityLogger.logHandler = new ProbeLogHandler();
        Options.Bag = new NameValueBag(null);
        Options.Bag.SetValue("Language", language, false);
        GameManager.Playing = true;
        LanguageLoader.Initialized = true;
        var roots = new Dictionary<string, List<DataFile>>(StringComparer.OrdinalIgnoreCase);
        typeof(DataManager).GetField("XMLFilesByRoot", PrivateStatic).SetValue(null, roots);
        var mod = (ModInfo)FormatterServices.GetUninitializedObject(typeof(ModInfo));
        mod.ID = "hallelujahjeff_qud_zh_harmony_preview";
        mod.Manifest = new ModManifest();
        string[] catalogs = PreviewStringCatalogs(path).ToArray();
        foreach (string catalog in catalogs)
        {
            typeof(DataManager).GetMethod("CacheFile", PrivateStatic).Invoke(null, new object[] { catalog, mod });
            DataManager.contents[Path.GetFileName(catalog).ToLowerInvariant()] = File.ReadAllText(catalog);
        }
        typeof(DataManager).GetField("_XMLCacheInitialized", PrivateStatic).SetValue(null, true);
        Check((roots.TryGetValue("strings", out var selected) ? selected.Count : 0) == (language == "zh" ? catalogs.Length : 0),
            "Chinese-only XML discovery did not match the active language.");
        Markup.Enabled = false;
        TextConstants.LoadTextConstants();
        typeof(TextConstants).GetField("_Glyphs", PrivateStatic).SetValue(null, new StringMap<TextConstants.GlyphData>
        {
            ["Bullet"] = new TextConstants.GlyphData { Name = "Bullet", Glyph = "*" },
            ["Cross"] = new TextConstants.GlyphData { Name = "Cross", Glyph = "x" },
            ["Check"] = new TextConstants.GlyphData { Name = "Check", Glyph = "+" },
            ["DV"] = new TextConstants.GlyphData { Name = "DV", Glyph = "d" },
            ["AV"] = new TextConstants.GlyphData { Name = "AV", Glyph = "a" },
            ["Credits"] = new TextConstants.GlyphData { Name = "Credits", Glyph = "¢", Color = "C" },
            ["Eszett"] = new TextConstants.GlyphData { Name = "Eszett", Glyph = "ß", Color = "y" },
            ["PhiLower"] = new TextConstants.GlyphData { Name = "PhiLower", Glyph = "Φ", Color = "c" },
        });
    }

    private static IEnumerable<string> PreviewStringCatalogs(string path)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(path), "QudZhBase.Strings.zh.xml");
        if (!string.Equals(standalone, path, StringComparison.OrdinalIgnoreCase) && File.Exists(standalone))
            yield return standalone;
        yield return path;
    }

    private static string lastPopup;
    private static string lastPopupTitle;
    private static string lastPopupSound;
    private static bool lastPopupLogged;

    [HarmonyPatch(typeof(Popup), nameof(Popup.Show))]
    private static class PopupProbe
    {
        private static bool Prefix(string Message, string Title, string Sound, bool LogMessage)
        {
            lastPopup = Message;
            lastPopupTitle = Title;
            lastPopupSound = Sound;
            lastPopupLogged = LogMessage;
            placeOutput?.Add(("popup", Message));
            return false;
        }
    }

    private static readonly List<(string Channel, string Message, bool Flag)> stepOutput = new List<(string, string, bool)>();
    private static string lastStepLogColor;

    [HarmonyPatch(typeof(Popup), nameof(Popup.ShowBlock))]
    private static class BlockProbe
    {
        private static bool Prefix(string Message, bool LogMessage)
        {
            stepOutput.Add(("popup", Message, LogMessage));
            return false;
        }
    }

    [HarmonyPatch(typeof(MessageQueue), nameof(MessageQueue.AddPlayerMessage),
        new Type[] { typeof(string), typeof(string), typeof(bool) })]
    private static class LogProbe
    {
        private static bool Prefix(string Message, string Color, bool Capitalize)
        {
            lastStepLogColor = Color;
            stepOutput.Add(("log", Message, Capitalize));
            guardFixture?.Record("log", Message, Color);
            return false;
        }
    }

    private static void VerifyXmlQuestLabels(bool chinese, string catalogPath, string gameData, string languagePack, string auditDirectory)
    {
        string path = Path.Combine(gameData, "Quests.xml");
        var originals = XElement.Load(path).Elements("quest").ToDictionary(
            row => (string)row.Attribute("ID") ?? (string)row.Attribute("Name"));
        var roots = (Dictionary<string, List<DataFile>>)AccessTools.Field(typeof(DataManager), "XMLFilesByRoot").GetValue(null);
        bool hadQuests = roots.TryGetValue("quests", out var oldQuests);
        var loaderField = AccessTools.Field(typeof(QuestLoader), "_Loader");
        object oldLoader = loaderField.GetValue(null);
        var loader = new QuestLoader();
        const string scope = "HallelujahJeff.QudZh.Quests";
        var values = XElement.Load(catalogPath).Elements("string")
            .Where(row => (string)row.Attribute("Context") == scope)
            .ToDictionary(row => ((string)row.Attribute("ID"))[(scope.Length + 1)..], row => (string)row.Attribute("Value"));
        static string Part(string key) => key.Length + ":" + key;
        static string Csv(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
        var audit = new List<string> { "Quest,Step,RawLabel,LoadedLabel,Display" };
        try
        {
            roots["quests"] = new List<DataFile> { new DataFile { Path = path } };
            if (chinese)
                roots["quests"].Add(new DataFile { Path = Path.Combine(languagePack, "Quests.xml") });
            loaderField.SetValue(null, loader);
            loader.LoadQuests();
            foreach (var quest in loader.QuestsByID.Values)
            {
                string questKey = Part(quest.ID);
                XElement source = originals[quest.ID];
                string rawTitle = (string)source.Attribute("Name");
                string title = "{{W|" + (chinese ? values["title:" + questKey + rawTitle] : rawTitle) + "}}";
                Check(quest.DisplayName == title && QuestLog.GetLinesForQuest(quest, Clip: false)[0] == title,
                    "Wrong stock quest title: " + quest.ID);
                audit.Add(string.Join(",", Csv(quest.ID), Csv(""), Csv(rawTitle), Csv(quest.Name), Csv(title)));
                var rawSteps = source.Elements("step").ToDictionary(
                    row => (string)row.Attribute("ID") ?? (string)row.Attribute("Name"), row => (string)row.Attribute("Name"));
                foreach (var step in quest.StepsByID.Values)
                {
                    string raw = rawSteps[step.ID];
                    string loaded = step.Name;
                    bool hidden = step.Hidden;
                    string color = step.Failed ? "black" : "white";
                    string optional = !step.Optional ? "" : chinese ? "（可选）" : "Optional: ";
                    string shown;
                    // CreateWarleaders resolves the XML token before the player sees the quest step.
                    if (quest.ID == "Reclamation" && raw == "Defeat =name=")
                    {
                        const string Leader = "{{Y|裂角}}";
                        step.Name = loaded.StartReplace().SetArgument("name", Leader).ToString();
                        shown = chinese ? values["Warleader"].Replace("=name=", Leader) : step.Name;
                    }
                    else
                        shown = chinese ? values["step:" + questKey + Part(step.ID) + raw] : raw;
                    string suffix = "{{" + color + "|" + optional + shown + "}}}}";
                    bool Matches(string line) => line.EndsWith(suffix, StringComparison.Ordinal);
                    string currentName = step.Name;
                    if (hidden)
                    {
                        Check(!QuestLog.GetLinesForQuest(quest, Clip: false).Any(Matches), "A hidden quest step leaked: " + step.ID);
                        // SpawnNephilim reveals this step when the reinforcement arrives.
                        step.Hidden = false;
                    }
                    string output = QuestLog.GetLinesForQuest(quest, Clip: false).SingleOrDefault(Matches);
                    Check(output != null && step.Name == currentName, "Wrong stock quest step: " + quest.ID + "/" + step.ID + " expected " + suffix);
                    audit.Add(string.Join(",", Csv(quest.ID), Csv(step.ID), Csv(raw), Csv(loaded), Csv(output)));
                    step.Name = loaded;
                    step.Hidden = hidden;
                }
            }
            Check(audit.Count == 113, "Expected 28 quest titles and 84 quest step labels from Quests.xml.");
            File.WriteAllLines(Path.Combine(auditDirectory, "harmony-xml-quest-labels-" + (chinese ? "zh" : "en") + ".csv"), audit);
            Console.WriteLine("Quest XML labels: 28 titles and 84 steps rendered through the original quest log.");
            Quest reclamation = loader.QuestsByID["Reclamation"];
            VerifyReclamationArrival(chinese, reclamation, values);
            VerifyReclamationObjectives(chinese, reclamation);
            string nativeRetry = Strings._T("Reclamation Quest, failed attempt rename", "=questName=, attempt #=number=")
                .SetArgument("questName", reclamation.Name).SetArgument("number", 12).ToString();
            foreach (string name in new[] { nativeRetry, "Reclamation（第 12 次尝试）" })
            {
                reclamation.Name = name;
                Check(QuestLog.GetLinesForQuest(reclamation, Clip: false)[0]
                    == (chinese ? "{{W|夺回失地（第12次尝试）〔第2轮〕}}" : "{{W|" + name + "}}") && reclamation.Name == name,
                    "Reclamation retry propagated a mixed label or modified the stored title: " + name);
            }
            Console.WriteLine("Reclamation title: native retry rename and mixed-language stored title verified.");
        }
        finally
        {
            if (hadQuests)
                roots["quests"] = oldQuests;
            else
                roots.Remove("quests");
            loaderField.SetValue(null, oldLoader);
        }
    }

    private static void VerifyReclamationArrival(bool chinese, Quest quest, Dictionary<string, string> values)
    {
        var target = AccessTools.Method(typeof(ReclamationSystem), nameof(ReclamationSystem.SpawnNephilim));
        var code = PatchProcessor.GetCurrentInstructions(target);
        var patch = typeof(HallelujahJeff.QudZhWorkshopProbe.ReclamationArrivalPatch);
        foreach (string method in new[] { "Begin", "DescribeDirection", "Name", "Direction" })
            Check(code.Count(i => i.Calls(AccessTools.Method(patch, method))) == 1, "Missing arrival display route: " + method);

        const string name = "{{Y|炼狱王}}〔本轮〕";
        var sources = values.Keys.Where(key => key.StartsWith("arrival:", StringComparison.Ordinal))
            .Select(key => key["arrival:".Length..]).ToArray();
        Check(sources.Length == 4 && sources.Contains(quest.GetProperty("MessageArrival"))
            && sources.Contains(quest.GetProperty("MessageArrivalSuper")), "The installed or stock arrival XML did not match the selected keys.");
        var directions = new[] { ("NE", "东北边"), ("U", "上方"), (".", "近处") };
        foreach (string source in sources.Append("Custom arrival =name= {{R|=direction=}}"))
        foreach ((string direction, string translated) in directions)
        {
            string stockDirection = Directions.GetDirectionDescription(direction);
            var builder = HallelujahJeff.QudZhWorkshopProbe.ReclamationArrivalPatch.Begin(source, out bool localized);
            string shown = builder.SetArgument("name", HallelujahJeff.QudZhWorkshopProbe.ReclamationArrivalPatch.Name(name, localized), true)
                .SetArgument("direction", HallelujahJeff.QudZhWorkshopProbe.ReclamationArrivalPatch.Direction(stockDirection, direction, localized), true).ToString();
            bool expectedLocalized = chinese && sources.Contains(source);
            string expected = expectedLocalized
                ? values["arrival:" + source].Replace("=name=", "{{Y|炼狱王}}").Replace("=direction=", translated)
                : source.StartReplace().SetArgument("name", name, true).SetArgument("direction", stockDirection, true).ToString();
            Check(localized == expectedLocalized && shown == expected && !shown.Contains("=direction=") && !shown.Contains("=name="),
                "Wrong Reclamation arrival for " + direction + ": " + shown);
        }
        Console.WriteLine("Reclamation arrival: four authored forms, unknown-template fallback, three directions and original spawn wiring verified.");
    }

    private static (string Text, string Sound, bool Escape, DialogResult Default, bool Callback)? retreatPopup;

    private static bool CancelRetreat(string Message, string Sound, bool AllowEscape, DialogResult defaultResult,
        Action<DialogResult> callback, ref DialogResult __result)
    {
        retreatPopup = (Message, Sound, AllowEscape, defaultResult, callback != null);
        __result = DialogResult.No;
        return false;
    }

    private static void VerifyReclamationObjectives(bool chinese, Quest quest)
    {
        var fixture = new Harmony("qud.zh.probe.reclamation.retreat");
        var popup = AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowYesNo));
        fixture.Patch(popup, prefix: new HarmonyMethod(AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(CancelRetreat))));
        string originalPrompt = quest.GetProperty("MessageLeaving");
        const string StockPrompt = "Leaving the battlefield may give the Templar time to regroup and result in more Barathrumite casualties. Proceed?";
        const string ChinesePrompt = "离开战场可能让圣殿骑士有时间重整旗鼓，导致更多巴拉瑟姆人伤亡。要继续吗？";
        try
        {
            var system = new ReclamationSystem { Quest = quest, Active = true };
            var zone = new Zone(2, 2) { ZoneID = "JoppaWorld.0.0.0.0.10" };
            var leaving = new EnteringZoneEvent { Cell = zone.GetCell(0, 0) };
            string indented = "\r\n      " + StockPrompt + "\r\n    ";
            const string custom = "\r\n      Custom retreat?\r\n    ";
            string expectedConfigured = chinese && originalPrompt?.Trim() == StockPrompt ? ChinesePrompt + StatusMark : originalPrompt;
            foreach (var (source, expected) in new[] { (StockPrompt, chinese ? ChinesePrompt + StatusMark : StockPrompt),
                (indented, chinese ? ChinesePrompt + StatusMark : indented),
                (originalPrompt, expectedConfigured), (custom, custom) })
            {
                quest.SetProperty("MessageLeaving", source);
                retreatPopup = null;
                Check(!system.HandleEvent(leaving) && retreatPopup == (expected, "Sounds/UI/ui_notification", true, DialogResult.No, false)
                    && quest.GetProperty("MessageLeaving") == source,
                    "Retreat prompt changed the frame, dialog options or original cancellation: " + retreatPopup);
            }
            leaving.Forced = true;
            retreatPopup = null;
            Check(system.HandleEvent(leaving) && retreatPopup == null, "Forced travel showed a retreat prompt.");
            Console.WriteLine("Reclamation retreat archive: native indented text, author fallback, cancellation and forced bypass.");
        }
        finally
        {
            fixture.Unpatch(popup, HarmonyPatchType.Prefix, fixture.Id);
            quest.SetProperty("MessageLeaving", originalPrompt);
            retreatPopup = null;
        }

        var step = quest.StepsByID["Nephal"];
        var original = (step.Hidden, step.Value, step.Text);
        try
        {
            step.Hidden = false;
            step.Value = "Ehalcodon";
            foreach (string source in new[] { "Remove the threat of Ehalcodon.", "消除 Ehalcodon 的威胁。", "Custom objective." })
            {
                step.Text = source;
                string expected = chinese && source != "Custom objective." ? "消除{{M|埃哈尔科顿}}的威胁。" + StatusMark : source;
                var lines = QuestLog.GetLinesForQuest(quest, IncludeTitle: false, Clip: false);
                Check(lines.Any(line => line.Contains(expected)) && step.Text == source && step.Value == "Ehalcodon",
                    "Wrong Nephilim objective display: " + string.Join(" / ", lines));
            }
        }
        finally { (step.Hidden, step.Value, step.Text) = original; }
        Console.WriteLine("Reclamation: original retreat event and popup flags; original quest log with both Nephilim objective frames.");
    }

    private static void VerifyDynamicQuestNames(bool chinese)
    {
        var item = new GameObject();
        GC.SuppressFinalize(item);
        item.SetBlueprint(new GameObjectBlueprint { Name = "Torch" });
        item.Render = new Render { DisplayName = "torch", ParentObject = item };
        var delivery = AccessTools.DeclaredMethod(typeof(FindASpecificItemDynamicQuestTemplate), nameof(FindASpecificItemDynamicQuestTemplate.init));
        var baseName = AccessTools.DeclaredMethod(typeof(QuestDeliveryItemNamePatch), "BaseName");
        var award = AccessTools.DeclaredMethod(typeof(DynamicQuestRewardElement_ChoiceFromPopulation), nameof(DynamicQuestRewardElement_ChoiceFromPopulation.award));
        var awardCode = PatchProcessor.GetCurrentInstructions(award);
        Check(PatchProcessor.GetCurrentInstructions(delivery).Count(op => op.Calls(baseName)) == 1
            && awardCode.Count(op => op.Calls(AccessTools.DeclaredMethod(typeof(QuestRewardDisplayPatch), "ItemName"))) == 1
            && awardCode.Count(op => op.Calls(AccessTools.DeclaredMethod(typeof(QuestRewardDisplayPatch), "Group"))) == 1,
            "Missing original delivery item or reward grouping binding.");
        string name = chinese ? "火炬" : "torch";
        Check(QuestDeliveryItemNamePatch.BaseName(item.Render) == name && QuestRewardDisplayPatch.ItemName(item) == name
            && item.Render.DisplayName == "torch", "The original reward and delivery item lost the same blueprint name.");
        item.Render.DisplayName = "Custom item";
        Check(QuestDeliveryItemNamePatch.BaseName(item.Render) == "Custom item" && QuestRewardDisplayPatch.ItemName(item) == "Custom item",
            "A custom item name was overwritten.");
        foreach (var entries in new[] { new List<string> { "{{Y|" + name + "}}" }, new List<string> { "{{Y|" + name + "}} {{W|x2}}", "{{G|罗盘}}" } })
        {
            const string context = "DynamicQuest entry list", source = "=entries.commaList=";
            string expected = chinese ? string.Join("、", entries) + StatusMark : Strings._T(context, source).SetArgument("entries", entries).ToString();
            Check(QuestRewardDisplayPatch.Group(context, source).SetArgument("entries", entries).ToString() == expected,
                "Reward option lost its items, counts or colors.");
        }
        Console.WriteLine("Dynamic quest items: named delivery and reward name routes, one or multiple entries, counts and markup.");
    }

    private static void VerifyStepCompleted(Quest quest, QuestStep step, bool chinese)
    {
        string title = chinese ? "{{W|什么在啃食水藤？}}" : "{{W|" + Water + "}}";
        string notice = chinese ? "你完成了任务「" + title + "」的步骤「{{G|前往红岩}}」。"
            : "You have finished the step, {{G|Travel to Red Rock}}, of the quest " + title + "!";
        int originalXp = step.XP;
        foreach (int xp in new[] {0, 1, 25})
        {
            step.XP = xp;
            stepOutput.Clear();
            quest.ShowFinishStepPopup(step);
            string suffix = chinese ? "\n你获得了 {{C|" + xp + "}} 点经验！" : "\nYou gain {{C|" + xp + "}} XP!";
            var expected = xp > 0
                ? new[] { ("popup", notice + suffix, false), ("log", notice, true) }
                : new[] { ("popup", notice, true) };
            Check(stepOutput.SequenceEqual(expected), "Quest XP popup or log order changed: " + string.Join(" / ", stepOutput));
            Check(step.XP == xp && !step.Finished && step.Name == RedRock, "Step output changed the quest state.");
        }
        step.XP = originalXp;
    }

    private static void VerifyNotices(Quest quest, QuestStep failed, bool chinese)
    {
        string title = chinese ? "{{W|什么在啃食水藤？}}" : "{{W|" + Water + "}}";
        void Expect(string expected) => Check(lastPopup == expected, "Unexpected popup: " + lastPopup);
        quest.ShowStartPopup();
        Expect(chinese ? "你接到了新任务「" + title + "」。" : "You have received a new quest, " + title + "!");
        quest.ShowFailPopup();
        Expect(chinese ? "任务「" + title + "」失败了。" : "You have failed the quest " + title + "!");
        quest.ShowFailStepPopup(failed);
        Expect(chinese ? "任务「" + title + "」的步骤「{{R|取得一具害兽尸体}}」失败了。"
            : "You have failed the step, {{R|Get a Corpse}}, of the quest " + title + "!");
        quest.ShowFinishPopup();
        Expect(chinese ? "你完成了任务「" + title + "」。" : "You have completed the quest " + title + "!");
    }

    private static void VerifyFixedNotices(bool chinese, string auditPath, string catalog)
    {
        var patch = Assembly.GetExecutingAssembly().GetType("HallelujahJeff.QudZhWorkshopProbe.FixedNoticePatch");
        if (patch == null)
            return;
        var translate = patch.GetMethod("Translate", PrivateStatic);
        var rules = (System.Collections.IEnumerable)patch.GetProperty("VerifiedRules", PrivateStatic).GetValue(null);
        var rejected = (Dictionary<string, string>)patch.GetField("Rejected", PrivateStatic).GetValue(null);
        var checkedSites = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var methods = new Dictionary<int, (List<CodeInstruction> Patched, List<CodeInstruction> Stock, int[] Offsets)>();
        var literalReceipts = new List<string> { "stock_token\tstock_offset\tsite\toriginal_base64\toutput_base64" };
        string Encode(string value) => Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(value));
        var stockOffsets = patch.GetMethod("StockOffsets", PrivateStatic);
        var matches = patch.GetMethod("Matches", PrivateStatic);
        foreach (var rule in rules)
        {
            var type = rule.GetType();
            object Field(string key) => type.GetField(key, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(rule);
            int token = (int)Field("CallerToken");
            string site = (string)Field("Site");
            string original = (string)Field("Text");
            if (!methods.TryGetValue(token, out var methodCode))
            {
                var method = typeof(GameObject).Module.ResolveMethod(token);
                Check(Harmony.GetPatchInfo(method)?.Transpilers.Count > 0, "Missing fixed Harmony patch: " + method);
                var stock = PatchProcessor.GetOriginalInstructions(method);
                methods[token] = methodCode = (PatchProcessor.GetCurrentInstructions(method), stock,
                    (int[])stockOffsets.Invoke(null, new object[] { stock }));
            }

            var code = methodCode.Patched;
            int inserted = 0;
            for (int i = 1; i + 1 < code.Count; i++)
                if (Equals(code[i - 1].operand, original) && code[i].opcode == OpCodes.Ldstr && Equals(code[i].operand, site)
                    && code[i + 1].Calls(translate))
                    inserted++;
            Check(inserted == 1, "Wrong fixed notice injection count: " + site);
            const string scope = "HallelujahJeff.QudZh.Fixed";
            string expected = original;
            if (chinese)
                Check(Strings.TryGetString(scope, scope + ":" + site, out expected) && !string.IsNullOrEmpty(expected),
                    "Missing fixed notice resource: " + site);
            string output = (string)translate.Invoke(null, new object[] { original, site });
            Check(output == expected, "Wrong fixed notice output: " + site);
            int call = ((IEnumerable<int>)matches.Invoke(null, new[] { methodCode.Stock, rule }))
                .Single(index => methodCode.Offsets[index] == (int)Field("Offset"));
            int producer = call - ((MethodBase)methodCode.Stock[call].operand).GetParameters().Length + (int)Field("Argument");
            literalReceipts.Add($"{token:X8}\t{methodCode.Offsets[producer]:X4}\t{site}\t{Encode(original)}\t{Encode(output)}");
            checkedSites.Add(site, "verified");
        }

        VerifyFixedPopupEndToEnd(chinese, catalog);
        int accepted = checkedSites.Count;
        Check(accepted > 0, "The generated fixed notice rules did not match any original routes.");
        Check((string)translate.Invoke(null, new object[] { "missing fixture", "NO-MATCH" }) == "missing fixture",
            "Missing fixed notice key did not preserve original text.");
        VerifyThreatNotices(chinese, checkedSites);
        foreach (var entry in rejected)
            if (!checkedSites.ContainsKey(entry.Key))
                checkedSites.Add(entry.Key, entry.Value);
        int unresolved = checkedSites.Count(row => row.Value != "verified" && row.Value != "verified-threat");
        File.WriteAllLines(auditPath, new[] {"site,status"}.Concat(checkedSites.Select(row => row.Key + "," + row.Value)));
        File.WriteAllLines(Path.Combine(Path.GetDirectoryName(auditPath),
            "harmony-fixed-literals-" + (chinese ? "zh" : "en") + ".tsv"), literalReceipts);
        System.Console.WriteLine("Fixed notices verified: " + accepted + " sites in " + methods.Count
            + " methods; specialized threat sites: " + checkedSites.Count(row => row.Value == "verified-threat")
            + "; deferred " + unresolved + ".");
    }

    private static string lastThreat;
    private static (char Color, bool FromDialog, bool UsePopup, bool AlwaysVisible) lastThreatOptions;

    [HarmonyPatch(typeof(ReplaceBuilder), nameof(ReplaceBuilder.EmitMessage),
        new[] { typeof(char), typeof(bool), typeof(bool), typeof(bool), typeof(GameObject), typeof(GameObject), typeof(string) })]
    private static class ThreatLogProbe
    {
        private static bool Prefix(ReplaceBuilder __instance, char Color, bool FromDialog, bool UsePopup, bool AlwaysVisible,
            ref string __result)
        {
            if (melee?.ChargeDust != null || tinkeringUsesNativeEmit || holographicUsesNativeEmit || damageUsesNativeEmit
                || joppaSpeechActive || cleaningUsesNativeEmit || moteMessages != null || nativeTeleport != null || nativeStatusLifecycle)
                return true;
            lastThreat = __result = __instance.ToString();
            lastThreatOptions = (Color, FromDialog, UsePopup, AlwaysVisible);
            meleeBuilders?.Add((lastThreat, Color, AlwaysVisible));
            return false;
        }
    }

    private static void VerifyThreatNotices(bool chinese, IDictionary<string, string> checkedSites)
    {
        const string module = "HallelujahJeff.QudZhWorkshopProbe.";
        var text = Assembly.GetExecutingAssembly().GetType(module + "ThreatNoticeText");
        var adapter = text.GetMethod("Interrupt", PrivateStatic);
        var translateCause = text.GetMethod("DisplayCause", PrivateStatic);
        var missile = AccessTools.Method(typeof(MissileWeapon), nameof(MissileWeapon.FireEvent), new[] { typeof(Event) });
        var beam = AccessTools.Method(typeof(Decarbonizer), nameof(Decarbonizer.OnPaint), new[] { typeof(ScreenBuffer) });
        string[] Routed(MethodBase method)
        {
            var code = PatchProcessor.GetCurrentInstructions(method);
            return code.Skip(1).Select((instruction, i) => instruction.Calls(adapter) ? code[i].operand as string : null)
                .Where(route => route != null).ToArray();
        }
        Check(Routed(missile).SequenceEqual(new[] { "Direct", "Perceived", "Nearby" }),
            "Gunfire branches did not keep their stock order and arguments.");
        Check(Routed(beam).SequenceEqual(new[] { "Beam" }), "The beam warning did not retain its indexed cell argument.");
        var beamPath = AccessTools.DeclaredMethod(typeof(Decarbonizer), "AlertBeamCells");
        Check(Routed(beamPath).SequenceEqual(new[] { "BeamPath" }), "The original beam-cell threat was not bound.");
        var interrupt = AccessTools.Method(typeof(AutoAct), nameof(AutoAct.Interrupt),
            new[] { typeof(string), typeof(Cell), typeof(GameObject), typeof(bool) });
        Check(PatchProcessor.GetCurrentInstructions(missile).Count(instruction => instruction.Calls(interrupt)) == 1,
            "The silent missile-path interrupt was altered.");
        Check(PatchProcessor.GetCurrentInstructions(interrupt).Count(instruction => instruction.Calls(translateCause)) == 1,
            "AutoAct cause binding was not injected at the shared display call.");

        var classify = text.GetMethod("Classify", PrivateStatic);
        Check((string)classify.Invoke(null, new object[] { "Perceived", "you see something shooting at the companion" }) == "Seen"
            && (string)classify.Invoke(null, new object[] { "Perceived", "you hear something shooting at the companion to the north" }) == "Heard"
            && classify.Invoke(null, new object[] { "Perceived", "an unrelated sound" }) == null,
            "Perceived gunfire did not follow the stock vision or hearing branch.");
        if (chinese)
        {
            var render = text.GetMethod("Render", PrivateStatic);
            string Render(string kind, string direction = null) =>
                (string)render.Invoke(null, new object[] { kind, "{{Y|同伴}}", direction });
            Check(Render("Nearby") == "有东西正在朝你或{{Y|同伴}}开火"
                && Render("Seen") == "你看见有东西在朝{{Y|同伴}}射击"
                && Render("Heard") == "你听见有东西在朝{{Y|同伴}}射击"
                && Render("Heard", "N") == "你听见有东西在朝北边的{{Y|同伴}}射击"
                && Render("Heard", "U") == "你听见有东西在朝上方的{{Y|同伴}}射击"
                && Render("Heard", ".") == "你听见有东西在朝{{Y|同伴}}射击",
                "Gunfire names, markup or directional variants changed.");
        }

        VerifyThreatInterruptEndToEnd(adapter, translateCause, chinese);
        Console.WriteLine("Archived beam path: original cell threat outlet, displayed cause and unchanged AutoAct reason.");
        foreach (string site in new[] { "PANEL-0600B133-0A1F", "PANEL-0600B133-2006",
                                        "PANEL-0600B133-2063", "PANEL-0600CB0D-021B" })
            checkedSites.Add(site, "verified-threat");
    }

    private static void VerifyThreatInterruptEndToEnd(MethodInfo adapter, MethodInfo translateCause, bool chinese)
    {
        var oldCore = XRLCore.Core;
        var player = (GameObject)FormatterServices.GetUninitializedObject(typeof(GameObject));
        GC.SuppressFinalize(player);
        var core = (XRLCore)FormatterServices.GetUninitializedObject(typeof(XRLCore));
        core.Game = (XRLGame)FormatterServices.GetUninitializedObject(typeof(XRLGame));
        core.Game.Player = new GamePlayer { _Body = player };
        core.Game.Turns = 37;
        var avoid = typeof(XRLCore).GetField("PlayerAvoid");
        avoid.SetValue(core, Activator.CreateInstance(avoid.FieldType));
        XRLCore.Core = core;
        try
        {
            foreach (var sample in new[] { ("Direct", "something is shooting at you", "有东西正在朝你开火"),
                                           ("Beam", "you see a decarbonizer targeting beam", "你看到了脱碳器的瞄准光束"),
                                           ("BeamPath", "you are in the path of a decarbonizer's molecular cannon", "你正处在脱碳器的分子炮射线上") })
            {
                core.PlayerWalking = "?";
                lastThreat = null;
                adapter.Invoke(null, new object[] { sample.Item2, null, null, true, sample.Item1 });
                string expected = chinese ? "因为" + sample.Item3 + "，你停止了探索。"
                    : "You stop exploring because " + sample.Item2 + ".";
                Check(lastThreat == expected && lastThreatOptions == ('r', false, false, true),
                    "Wrong rendered threat or visibility: " + lastThreat);
                Check(!AutoAct.IsActive() && GameObject.AutomoveInterruptBecause == sample.Item2
                    && GameObject.AutomoveInterruptTurn == 37, "The original AutoAct state was not preserved.");
                Check((string)translateCause.Invoke(null, new object[] { sample.Item2 }) == sample.Item2,
                    "Threat display alias leaked beyond its invocation.");
                lastThreat = null;
                adapter.Invoke(null, new object[] { sample.Item2, null, null, true, sample.Item1 });
                Check(lastThreat == null, "An inactive AutoAct emitted an unexpected threat.");
            }
        }
        finally
        {
            XRLCore.Core = oldCore;
        }
    }

    private static void VerifyFixedPopupEndToEnd(bool chinese, string catalog)
    {
        var oldCore = XRLCore.Core;
        var player = (GameObject)FormatterServices.GetUninitializedObject(typeof(GameObject));
        var npc = (GameObject)FormatterServices.GetUninitializedObject(typeof(GameObject));
        GC.SuppressFinalize(player);
        GC.SuppressFinalize(npc);
        var core = (XRLCore)FormatterServices.GetUninitializedObject(typeof(XRLCore));
        core.Game = (XRLGame)FormatterServices.GetUninitializedObject(typeof(XRLGame));
        core.Game.Player = new GamePlayer { _Body = player };
        XRLCore.Core = core;
        try
        {
            var tonic = new Salve_Tonic();
            lastPopup = null;
            tonic.Remove(npc);
            Check(lastPopup == null, "The original NPC branch emitted a player popup.");
            tonic.Remove(player);
            Check(lastPopup == (chinese ? "舒缓的酥麻感消失了。" : "The soothing tingle fades."),
                "Fixed notice did not reach its original popup: " + lastPopup);

            var psychic = CookbookObject("Psychic glimmer fixture", "traveler");
            core.Game.Player._Body = psychic;
            core.Game.IntGameState = new Dictionary<string, int> { ["ExceededGlimmerExtraFloor"] = 1 };
            psychic.SetIntProperty("LastGlimmer", 39);
            psychic.SetIntProperty("GlimmerModifier", 40);
            lastPopup = null;
            PsychicGlimmer.Update(psychic);
            Check(lastPopup != null && psychic.GetIntProperty("LastGlimmer") == 40
                && (chinese ? lastPopup.StartsWith("{{K|你曾以为那是灵能之海") && lastPopup.EndsWith("}}" + StatusMark)
                    : lastPopup.StartsWith("{{K|What you understood to be the psychic sea") && lastPopup.EndsWith("}}")),
                "The original glimmer threshold did not use the expected display: " + lastPopup);
            lastPopup = null;
            PsychicGlimmer.Update(psychic);
            Check(lastPopup == null, "The original glimmer threshold repeated without a transition.");
            Console.WriteLine("Psychic glimmer: the original extradimensional threshold emitted its popup with color and did not repeat.");
            string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
            if (File.Exists(standalone))
            {
                var mod = Blank<ModInfo>();
                mod.ID = ScopedStringLoadPatch.ModId;
                WithProbeStringLayer(chinese, () => new[] { standalone },
                    () => VerifyGlimmerThresholds(chinese, core.Game, psychic), mod, standaloneOnly: true);
            }
        }
        finally
        {
            XRLCore.Core = oldCore;
        }
    }

    private static readonly List<(string Text, string Mural, string Gospel, string Popup)> glimmerRecords = new();

    private static bool CaptureGlimmerRecord(string text, string muralText, string gospelText, string aggregateWith,
        string category, MuralCategory muralCategory, MuralWeight muralWeight, string secretId, long time, bool revealed)
    {
        Check(aggregateWith == null && category == "general" && muralCategory == MuralCategory.LearnsSecret
            && muralWeight == MuralWeight.High && secretId == null && time == -1L && revealed,
            "The original glimmer accomplishment changed its journal parameters.");
        glimmerRecords.Add((text, muralText, gospelText, lastPopup));
        return false;
    }

    private static void VerifyGlimmerThresholds(bool chinese, XRLGame game, GameObject psychic)
    {
        var fixture = new Harmony("qud.zh.probe.glimmer");
        var previous = (PronounSet.DefaultPlayer, paxTerrain, Gender.Genders, Gender.DefaultNeuter);
        void Prefix(MethodBase method, string handler) => fixture.Patch(method, prefix: new HarmonyMethod(EndingFixture(handler)));
        try
        {
            Prefix(AccessTools.DeclaredMethod(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment)), nameof(CaptureGlimmerRecord));
            Prefix(AccessTools.Method(typeof(AchievementInfo), nameof(AchievementInfo.Unlock)), nameof(SkipConsumedUi));
            Prefix(AccessTools.DeclaredMethod(typeof(Zone), nameof(Zone.GetTerrainDisplayName), Type.EmptyTypes), nameof(PaxTerrainFixture));
            paxTerrain = chinese ? "{{C|盐沼}}" + StatusMark : "{{C|the Salt Marsh}}";
            PronounSet.DefaultPlayer = new PronounSet(_Subjective: "you", _Objective: "you", _PossessiveAdjective: "your", _Reflexive: "yourself");
            Gender.Genders = new StringMap<Gender> { ["neuter"] = Gender.DefaultNeuter = new Gender("neuter") };
            psychic.GenderName = "neuter";
            var zone = new Zone(1, 1) { ZoneID = "JoppaWorld.3.3.1.1.10" };
            psychic.Physics = new Physics { ParentObject = psychic, _CurrentCell = zone.GetCell(0, 0) };
            game.TimeTicks = Calendar.TurnsPerDay * 16L;
            game.IntGameState = new Dictionary<string, int>();
            glimmerRecords.Clear();

            string Bump(int glimmer)
            {
                lastPopup = null;
                psychic.SetIntProperty("GlimmerModifier", glimmer);
                PsychicGlimmer.Update(psychic);
                Check(psychic.GetIntProperty("LastGlimmer") == glimmer, "The original glimmer value was not stored.");
                return lastPopup;
            }

            psychic.SetIntProperty("LastGlimmer", 19);
            string watched = Bump(20);
            Check(watched != null && (chinese ? watched.StartsWith("{{K|有人在注视你。\n\n") && watched.EndsWith("}}" + StatusMark)
                && !watched.Contains("yourself") && !watched.Contains("=reflexive=")
                : watched.StartsWith("{{K|You are being watched.\n\n") && watched.Contains("conceal " + psychic.itself + " from") && watched.EndsWith("}}")),
                "The ordinary glimmer threshold did not use its original popup: " + watched);
            Check(Bump(20) == null && glimmerRecords.Count == 1 && glimmerRecords[0].Popup == watched
                && game.GetIntGameState("ExceededGlimmerFloor") == 1, "The ordinary threshold changed its journal or repeat behavior.");
            Check(Bump(19) == (chinese ? "{{K|你找到了一种能藏起自己的方法。至少目前如此。}}" + StatusMark
                : "{{K|You've discovered a way to conceal " + psychic.itself + ". For now.}}"), "Wrong ordinary glimmer concealment popup: " + lastPopup);

            psychic.SetIntProperty("LastGlimmer", 39);
            string extra = Bump(40);
            Check(extra != null && glimmerRecords.Count == 2 && glimmerRecords[1].Popup == extra
                && game.GetIntGameState("ExceededGlimmerExtraFloor") == 1, "The extradimensional threshold changed its journal behavior.");
            Check(Bump(39) == (chinese ? "{{K|你找到了一种能让自己躲过异维注视者的方法。至少目前如此。}}" + StatusMark
                : "{{K|You've discovered a way to conceal " + psychic.itself + " from extradimensional watchers. For now.}}"),
                "Wrong extradimensional glimmer concealment popup: " + lastPopup);
            Check(Bump(40) == extra && glimmerRecords.Count == 2, "Re-crossing repeated a first-time glimmer accomplishment.");

            string month = Calendar.GetMonth();
            int year = Calendar.GetYear();
            var ordinary = glimmerRecords[0];
            var extradimensional = glimmerRecords[1];
            if (chinese)
            {
                Check(ordinary.Text == "你感觉有人在注视你，并得知有一种视觉比视觉本身更古老。" + StatusMark
                    && ordinary.Mural == $"{year}年{month}月，=name=获赐一种比视觉本身更古老的神圣视觉。" + StatusMark
                    && ordinary.Gospel == "在{{C|盐沼}}的荒野深处，=name=发现了灵能之海。在那里，=name=与无视之道的寻者结交，得知有一种视觉比视觉本身更古老。" + StatusMark,
                    "Wrong Chinese ordinary glimmer record: " + ordinary);
                Check(extradimensional.Text == "你领悟了一项太初的宇宙真理。你所认识的时间与空间只在局部成立，而以太比两者都辽阔。" + StatusMark
                    && extradimensional.Mural == $"{year}年{month}月，=name=看清灵能以太的本质，成为一位声名卓著的异维存在。" + StatusMark
                    && extradimensional.Gospel == "在{{C|盐沼}}的荒野深处，=name=发现了一片没有方向、无从排序的空间。在那儿结识了异维生物，并得知自己以为的灵能之海不过是个池塘。" + StatusMark,
                    "Wrong Chinese extradimensional glimmer record: " + extradimensional);
            }
            else
            {
                var pronoun = psychic.GetPronounProvider();
                Check(ordinary.Text == "You had the feeling of being watched, and learned that there's a sight older than sight."
                    && ordinary.Mural == $"In the month of {month} of {year}, =name= was gifted with a divine sight older than sight."
                    && ordinary.Gospel == $"Deep in the wilds of {paxTerrain}, =name= discovered the psychic sea. There {pronoun.Subjective} befriended the Seekers of the Sightless Way and learned there's a sight older than sight.",
                    "Wrong English ordinary glimmer record: " + ordinary);
                Check(extradimensional.Text == "You learned a cosmic truth, early among truths, about the locality of space and time as you knew them and an aether vaster than both."
                    && extradimensional.Mural == $"In the month of {month} of {year}, =name= saw the psychic aether for what it was and became an extradimensional being of note."
                    && extradimensional.Gospel == $"Deep in the wilds of {paxTerrain}, =name= discovered the the directionless space that cannot be ordered. There she befriended extradimensional beings and learned that what {pronoun.PossessiveAdjective} thought was the psychic sea was only a pond.",
                    "Wrong English extradimensional glimmer record: " + extradimensional);
            }
            Console.WriteLine("Psychic glimmer: both original thresholds, both concealment popups, and six historic record fields.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            (PronounSet.DefaultPlayer, paxTerrain, Gender.Genders, Gender.DefaultNeuter) = previous;
            glimmerRecords.Clear();
        }
    }

    private static void VerifyNumericNotices(bool chinese, string auditPath, bool terminalVerified)
    {
        const string scope = "HallelujahJeff.QudZh.Number";
        var patch = Assembly.GetExecutingAssembly().GetType("HallelujahJeff.QudZhWorkshopProbe.NumericNoticePatch");
        if (patch == null)
            return;
        var rules = (System.Collections.IEnumerable)patch.GetProperty("VerifiedRules", PrivateStatic).GetValue(null);
        var rejected = (Dictionary<string, string>)patch.GetField("Rejected", PrivateStatic).GetValue(null);
        var checkedSites = new SortedDictionary<string, string>(StringComparer.Ordinal);
        var codeByMethod = new Dictionary<int, List<CodeInstruction>>();
        int totalVariants = 0;
        bool missingChecked = false;
        foreach (var rule in rules)
        {
            var type = rule.GetType();
            object Field(string key) => type.GetField(key, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(rule);
            int token = (int)Field("CallerToken");
            string site = (string)Field("Site");
            bool packed = (bool)Field("Packed");
            var formatted = (Type[])Field("Formatted");
            var adapter = (MethodInfo)patch.GetMethod("Adapter", PrivateStatic).Invoke(null, new[] { rule });
            if (!codeByMethod.TryGetValue(token, out var code))
            {
                var method = typeof(GameObject).Module.ResolveMethod(token);
                Check(Harmony.GetPatchInfo(method)?.Transpilers.Count > 0, "Missing numeric Harmony patch: " + method);
                codeByMethod[token] = code = PatchProcessor.GetCurrentInstructions(method);
            }
            Check(code.Where((instruction, i) => instruction.opcode == OpCodes.Ldstr && Equals(instruction.operand, site)
                && i + 1 < code.Count && code[i + 1].Calls(adapter)).Count() == 1,
                "Wrong numeric notice injection count: " + site);

            foreach (var variant in (System.Collections.IEnumerable)Field("Variants"))
            {
                var variantType = variant.GetType();
                object VariantField(string key) => variantType.GetField(key, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(variant);
                var pattern = (string[])VariantField("Parts");
                var names = (string[])VariantField("Names");
                string key = (string)VariantField("Key");
                string template = null;
                if (chinese)
                    Check(Strings.TryGetString(scope, key, out template) && !string.IsNullOrEmpty(template),
                        "Missing numeric notice resource: " + key);
                foreach (long number in new long[] { -3, 0, 1, 29 })
                {
                    var parts = (string[])pattern.Clone();
                    int slot = 0;
                    for (int i = 0; i < parts.Length; i++)
                        if (names[i] != null)
                        {
                            long value = formatted[slot] == typeof(long) ? 4_000_000_000L + number : number + slot * 7;
                            parts[i] = value.ToString();
                            slot++;
                        }
                    string expected = string.Concat(parts);
                    object[] args = packed ? new object[] { parts, site } : parts.Cast<object>().Concat(new[] { site }).ToArray();
                    if (chinese)
                    {
                        string localized = template;
                        for (int i = 0; i < parts.Length; i++)
                            if (names[i] != null)
                                localized = localized.Replace("=" + names[i] + "=", parts[i]);
                        if (!missingChecked && formatted.Length > 0)
                        {
                            var lookup = typeof(StringsLoader).GetMethod("ContextStrings", PrivateStatic);
                            var context = (StringMap<string>)lookup.Invoke(null, new object[] { scope });
                            var fallback = (StringMap<string>)lookup.Invoke(null, new object[] { null });
                            Check(context.Remove(key) && fallback.Remove(key), "Could not remove numeric fixture key: " + key);
                            try
                            {
                                Check((string)adapter.Invoke(null, args) == expected, "Missing numeric key changed output: " + key);
                            }
                            finally
                            {
                                context.Add(key, template);
                                fallback.Add(key, template);
                            }
                            missingChecked = true;
                        }
                        expected = localized;
                    }
                    Check((string)adapter.Invoke(null, args) == expected, "Wrong numeric notice output: " + key);
                }
                totalVariants++;
            }
            checkedSites.Add(site, "verified");
        }

        var blueprint = patch.GetMethod("Concat3", PrivateStatic);
        const string prefix = "Error creating player body. Unknown blueprint \"";
        Check((string)blueprint.Invoke(null, new object[] { prefix, "OtherFixture", "\"", "PANEL-06003EA6-00BF" })
            == prefix + "OtherFixture\"", "Numeric adapter consumed an unaudited blueprint.");
        VerifyNumericPopupEndToEnd(chinese);
        int accepted = checkedSites.Count;
        foreach (var entry in rejected)
            checkedSites.Add(entry.Key, terminalVerified && entry.Key == "PANEL-0600D487-0051" ? "verified-place" : entry.Value);
        File.WriteAllLines(auditPath, new[] { "site,status" }.Concat(checkedSites.Select(row => row.Key + "," + row.Value)));
        Check(accepted == 30 && rejected.Count == 1 && rejected.ContainsKey("PANEL-0600D487-0051") && terminalVerified,
            "Review unsupported numeric notices in " + auditPath + ".");
        Check(!chinese || missingChecked, "No numeric missing resource fallback was exercised.");
        System.Console.WriteLine("Numeric notices verified: " + accepted + " sites, " + totalVariants
            + " variants in " + codeByMethod.Count + " methods and 1 specialized terminal site.");
    }

    private static void VerifyNumericPopupEndToEnd(bool chinese)
    {
        var oldCore = XRLCore.Core;
        var player = (GameObject)FormatterServices.GetUninitializedObject(typeof(GameObject));
        var npc = (GameObject)FormatterServices.GetUninitializedObject(typeof(GameObject));
        GC.SuppressFinalize(player);
        GC.SuppressFinalize(npc);
        var blueprint = new StatisticBlueprint { Minimum = 0, Maximum = int.MaxValue };
        var points = new Statistic(blueprint) { Name = "SP" };
        var npcPoints = new Statistic(blueprint) { Name = "SP" };
        var mutations = new Statistic(blueprint) { Name = "MP" };
        player.Statistics = new Dictionary<string, Statistic> { ["SP"] = points, ["MP"] = mutations };
        npc.Statistics = new Dictionary<string, Statistic> { ["SP"] = npcPoints };
        var core = (XRLCore)FormatterServices.GetUninitializedObject(typeof(XRLCore));
        core.Game = (XRLGame)FormatterServices.GetUninitializedObject(typeof(XRLGame));
        core.Game.Player = new GamePlayer { _Body = player };
        XRLCore.Core = core;
        try
        {
            foreach (int amount in new[] { 1, 7 })
            {
                lastPopup = null;
                player.GainSP(amount);
                string expected = chinese ? "你获得了{{C|" + amount + "}}点技能点！" : "You gain {{C|" + amount + "}} skill points!";
                Check(lastPopup == expected, "Numeric notice did not reach its original popup: " + lastPopup);
            }
            lastPopup = null;
            player.GainSP(3, false);
            npc.GainSP(2);
            Check(lastPopup == null && points.BaseValue == 11 && npcPoints.BaseValue == 2,
                "Numeric notice changed the original skill point update or visibility.");

            stepOutput.Clear();
            foreach (int amount in new[] { 1, 7 })
            {
                var food = new MPOnEat { Value = amount.ToString() };
                Check(food.FireEvent(new Event("OnEat").SetParameter("Eater", player)), "Original eating event result changed.");
                string expected = chinese ? "你获得了 " + amount + " 点变异点！"
                    : "You gain " + amount + (amount == 1 ? " mutation point!" : " mutation points!");
                Check(stepOutput.LastOrDefault() == ("log", expected, true), "Wrong mutation point message.");
            }
            Check(stepOutput.Count == 2 && mutations.BaseValue == 8, "Mutation output changed its count or accumulation.");
            stepOutput.Clear();
        }
        finally
        {
            XRLCore.Core = oldCore;
        }
    }

    private static bool expectStockQuestGospelDiagnostic;
    private static bool expectStockCleaningNullSource;

    private sealed class ProbeLogHandler : UnityEngine.ILogHandler
    {
        public void LogFormat(UnityEngine.LogType level, UnityEngine.Object context, string format, params object[] args)
        {
            if (level == UnityEngine.LogType.Error || level == UnityEngine.LogType.Exception)
            {
                string diagnostic = string.Format(format, args);
                if (expectStockQuestGospelDiagnostic && diagnostic.Contains("in spice.commonPhrases.strange.!random.article wasn't a node"))
                    return;
                if (expectStockCleaningNullSource && diagnostic.Contains("Attempting to set null object for message")
                    && diagnostic.Contains("LiquidVolume.CleaningMessage"))
                    return;
                if (expectStockSurfaceMural && diagnostic == "ERROR  - No variable replacer by key 'regionName' found.")
                {
                    stockSurfaceWarnings++;
                    return;
                }
                if (expectStockRevivalWarning && diagnostic.Contains("Message Expect RestoreOnDeath, AppendEffect v2"))
                    return;
                if (expectStockLovesickWarning && diagnostic.Contains("No post processor by key '*sob*}}' found."))
                    return;
                if (expectStockRobotWakeDiagnostic && diagnostic.Contains("You press =object.poss:activation panel=.")
                    && (diagnostic.Contains("Variable replacer =GameObject.poss= not found.")
                        || diagnostic.Contains("Message Expect Asleep Effect WakeSleeper v4 expected(")))
                {
                    stockRobotWakeDiagnostics++;
                    return;
                }
                if (expectStockRealityDiagnostic &&
                    (diagnostic.Contains("Message Expect RealityStabilized FailedToContest Player Witnessing expected(")
                    || diagnostic.Contains("Variable replacer =GameObject.The.name's#GameObject= not found.")
                    || diagnostic.Contains("Message Expect RealityStabilized ShortCircuitDevice, other user v4 expected(")))
                    return;
                // Stock ownerless gas death reasons and zero-damage comparisons log diagnostics.
                if (expectStockGasDiagnostic && (diagnostic.Contains("No variable replacer by key 'responsible.a.damage.source' found.")
                    || diagnostic.Contains("Message Expect LastDeathReason (")
                    || diagnostic.Contains("Message Expect Physics TakeDamage Message - Player expected(")))
                    return;
                if (expectStockLegacyNamingWarning && (diagnostic.Contains("No variable replacer by key 'creature.a.name's' found.")
                    || diagnostic.Contains("spice reference $itemType => $itemType in spice.itemTypes.")
                    || diagnostic.Contains("spice reference $element => $element in spice.elements.")))
                {
                    stockLegacyNamingWarnings++;
                    return;
                }
                if (expectMissingStockRecipeIngredient && diagnostic.Contains("spice reference Amaranthine Dust => Amaranthine Dust")
                    && diagnostic.Contains("in spice.cooking.recipeNames.ingredients.Amaranthine Dust.") && diagnostic.EndsWith("wasn't a node", StringComparison.Ordinal))
                {
                    missingStockRecipeIngredient++;
                    return;
                }
                throw new InvalidOperationException(diagnostic);
            }
        }

        public void LogException(Exception exception, UnityEngine.Object context) => throw exception;
    }

    private static Dictionary<string, (string Source, string Text)> VerifyConversations(bool chinese, string catalogPath, string gameData)
    {
        const string scope = "HallelujahJeff.QudZh.Conversation";
        var rows = XElement.Load(catalogPath).Elements("string").ToArray();
        var expected = rows
            .Where(row => (string)row.Attribute("Context") == scope)
            .ToDictionary(row => (string)row.Attribute("ID"), row => (string)row.Attribute("Value"));
        var speech = rows.Where(row => MarkovDialoguePaths.Contains(((string)row.Attribute("Context") ?? "")
                .Replace("Conversation ", "", StringComparison.Ordinal)))
            .ToDictionary(row => ((string)row.Attribute("Context"), (string)row.Attribute("ID")),
                row => (string)row.Attribute("Value"));
        var native = PreviewStringCatalogs(catalogPath).SelectMany(path => XElement.Load(path).Elements("string"))
            .Where(row => ((string)row.Attribute("Context") ?? "").StartsWith("Conversation ", StringComparison.Ordinal))
            .GroupBy(row => ((string)row.Attribute("Context"), (string)row.Attribute("ID")))
            .ToDictionary(group => group.Key, group => (string)group.Last().Attribute("Value") ?? group.Last().Value);
        var markovDialogueFrames = new Dictionary<string, (string Source, string Text)>();
        if (expected.Count == 0)
            return markovDialogueFrames;
        var finalize = typeof(ConversationXMLBlueprint).GetMethod("FinalizeConversationTree", PrivateStatic);
        var loadText = typeof(ConversationXMLBlueprint).GetMethod("LoadTextFromTranslation", PrivateStatic);
        Check(Harmony.GetPatchInfo(loadText)?.Prefixes.Count > 0, "Missing conversation translation hook.");
        var field = typeof(Conversation).GetField("_Blueprints", PrivateStatic | BindingFlags.Public);
        var blueprints = new Dictionary<string, ConversationXMLBlueprint>();
        field.SetValue(null, blueprints);
        XRLCore.DataPath = gameData;
        using var context = new BuildContext();
        var read = typeof(ConversationLoader).GetMethod("ReadConversation", PrivateStatic);
        foreach (string filename in new[] { "Conversations.xml", "HiddenConversations.xml" })
        {
            string key = "qud-zh-stock-" + filename.ToLowerInvariant();
            DataManager.contents[key] = File.ReadAllText(Path.Combine(gameData, filename));
            context.File = new DataFile { Path = key };
            read.Invoke(null, new object[] { context.File, context });
        }

        var lines = new List<(ConversationXMLBlueprint Node, string Path, string Source)>();
        void Capture(ConversationXMLBlueprint node)
        {
            if (!string.IsNullOrWhiteSpace(node.Text))
                lines.Add((node, context.AssemblePathID(), node.Text));
            if (node.Children == null)
                return;
            foreach (var child in node.Children)
            {
                context.Push(child);
                Capture(child);
                context.Pop();
            }
        }

        foreach (var root in blueprints.Values)
        {
            context.Push(root);
            Capture(root);
            finalize.Invoke(null, new object[] { root, context });
            context.Pop();
        }

        var matches = new HashSet<string>();
        var reviewedNameLines = new List<(ConversationXMLBlueprint Node, string Path)>();
        string ReviewedKey(string path, string source) => scope + ":" + path.Length + ":" + path + source;
        foreach (var line in lines)
        {
            string path = "Conversation " + line.Path;
            string key = ReviewedKey(path, line.Source);
            string text = line.Source;
            if (expected.TryGetValue(key, out string translation))
            {
                matches.Add(key);
                if (chinese)
                    text = context.Text.Clear().Append(translation).Unindent().ToString();
                if (line.Source.Contains("=name="))
                    reviewedNameLines.Add((line.Node, line.Path));
            }
            if (speech.TryGetValue((path, line.Source), out string markov))
            {
                Check(text == line.Source, "Two resources claimed the same Markov dialogue line: " + path);
                if (chinese)
                    text = context.Text.Clear().Append(markov).Unindent().ToString();
                markovDialogueFrames.Add(line.Path, (line.Source, line.Node.Text));
            }
            else if (chinese && !matches.Contains(key) && (native.TryGetValue((path, line.Source), out string local)
                || Strings.TryGetString(null, line.Source, out local)) && !string.IsNullOrEmpty(local))
                text = context.Text.Clear().Append(local).Unindent().ToString();
            Check(line.Node.Text == text, $"Stock conversation text differs in {line.Path}: {line.Node.Text} / {text}");
        }
        Check(matches.SetEquals(expected.Keys) && lines.Count > matches.Count, "Conversation catalog has unmatched stock paths.");
        Check(markovDialogueFrames.Count == speech.Count, "A Markov dialogue template did not bind to its stock conversation.");

        const string reviewed = "Mehmet.BackFromRedrock.Text";
        var sample = lines.First(line => line.Path == reviewed);
        var unrelated = new ConversationXMLBlueprint { ID = "UnrelatedFixture", Text = sample.Source };
        string unrelatedExpected = chinese && Strings.TryGetString(null, sample.Source, out string fallback)
            ? context.Text.Clear().Append(fallback).Unindent().ToString() : sample.Source;
        context.Push(unrelated);
        finalize.Invoke(null, new object[] { unrelated, context });
        context.Pop();
        Check(unrelated.Text == unrelatedExpected, "An unrelated dialogue path picked up the scoped reviewed text.");
        if (chinese)
        {
            foreach (var line in reviewedNameLines)
            {
                string rendered = line.Node.Text.StartReplace().SetArgument("name", "旅人").ToString();
                Check(rendered.Contains("旅人") && !rendered.Contains("=name="), "Dialogue name did not bind at " + line.Path);
            }
            Check(reviewedNameLines.Count == 5, "The stock dialogue name fixtures did not all render.");
            string pluralText = lines.First(line => line.Path == "Lulihart.Very Well.Text").Node.Text;
            VerifyDialoguePronouns(pluralText);
        }
        VerifyNativeConversationWindow(sample.Node.Text, lines.First(line => line.Path == "Mehmet.BackFromRedrock.EndChoice.Text").Node.Text);
        System.Console.WriteLine("Stock dialogue verified: " + matches.Count + " reviewed fields and "
            + markovDialogueFrames.Count + " generated fields across " + blueprints.Count + " dialogue trees.");
        return markovDialogueFrames;
    }

    private static (string Body, string[] Choices) nativeConversationPopup;

    private static bool CaptureNativeConversationPopup(string Intro, List<string> Options, ref int __result)
    {
        nativeConversationPopup = (Intro, Options.ToArray());
        __result = Options.Count;
        return false;
    }

    private static void VerifyNativeConversationWindow(string body, string choice)
    {
        var old = (ConversationUI.CurrentConversation, ConversationUI.CurrentNode, ConversationUI.CurrentChoices, ConversationUI.Speaker);
        var fixture = new Harmony("qud.zh.native-dialogue-sink");
        fixture.Patch(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowConversation),
            new[] { typeof(string), typeof(IRenderable), typeof(string), typeof(List<string>), typeof(bool), typeof(bool), typeof(bool) }),
            prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(CaptureNativeConversationPopup)));
        try
        {
            ConversationUI.Speaker = null;
            var conversation = ConversationUI.CurrentConversation = new Conversation { ID = "Mehmet" };
            var current = ConversationUI.CurrentNode = new Node { ID = "BackFromRedrock", Text = body, Parent = conversation };
            ConversationUI.CurrentChoices = new List<Choice> {
                new Choice { ID = "EndChoice", Text = choice, Parent = current },
                new Choice { ID = "Authored", Text = "{{Y|Expected custom choice.}}", Parent = current },
            };
            ConversationUI.Render();
            Check(nativeConversationPopup.Body == current.GetDisplayText(WithColor: true)
                && nativeConversationPopup.Body.Contains(body)
                && nativeConversationPopup.Choices.SequenceEqual(ConversationUI.CurrentChoices.Select(item => item.GetDisplayText(WithColor: true)))
                && nativeConversationPopup.Choices[0].Contains(choice)
                && nativeConversationPopup.Choices[1].Contains("{{Y|Expected custom choice.}}"),
                "The actual conversation window lost a reviewed prompt, colored choice, original order or custom text: "
                + nativeConversationPopup.Body + " / " + string.Join(" / ", nativeConversationPopup.Choices));
        }
        finally
        {
            (ConversationUI.CurrentConversation, ConversationUI.CurrentNode, ConversationUI.CurrentChoices, ConversationUI.Speaker) = old;
            nativeConversationPopup = default;
            fixture.UnpatchAll(fixture.Id);
        }
    }

    private static void VerifyDialoguePronouns(string template)
    {
        var oldCore = XRLCore.Core;
        var oldPronouns = PronounSet.PronounSets;
        bool oldSecondPerson = Grammar.AllowSecondPerson;
        var player = (GameObject)FormatterServices.GetUninitializedObject(typeof(GameObject));
        GC.SuppressFinalize(player);
        var core = (XRLCore)FormatterServices.GetUninitializedObject(typeof(XRLCore));
        core.Game = (XRLGame)FormatterServices.GetUninitializedObject(typeof(XRLGame));
        core.Game.Player = new GamePlayer { _Body = player };
        XRLCore.Core = core;
        Grammar.AllowSecondPerson = false;
        try
        {
            PronounSet.PronounSets = new Dictionary<string, PronounSet>();
            foreach (bool plural in new[] { false, true })
            {
                var pronouns = new PronounSet(_Plural: plural, _FormalAddressTerm: "旅人");
                PronounSet.PronounSets[pronouns.Name] = pronouns;
                player.SetPronounSet(pronouns);
                string rendered = template.StartReplace().ToString();
                string person = plural ? "你们" : "你";
                Check(rendered.StartsWith("愿" + person + "蒙福，旅人。") && !rendered.Contains("=ifplayerplural")
                    && !rendered.Contains("=player.formalAddressTerm="), "Wrong stock dialogue pronoun output: " + rendered);
            }
        }
        finally
        {
            Grammar.AllowSecondPerson = oldSecondPerson;
            PronounSet.PronounSets = oldPronouns;
            XRLCore.Core = oldCore;
        }
    }

    private static void VerifyNativeParameters(bool chinese, string catalog)
    {
        var patch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.ScopedStringLoadPatch");
        if (patch == null)
            return;
        var rows = PreviewStringCatalogs(catalog).SelectMany(path => XElement.Load(path).Elements("string")).ToArray();
        var scoped = rows.Where(row => (string)row.Attribute("QudL10nScoped") == "true")
            .GroupBy(row => ((string)row.Attribute("Context") ?? "", (string)row.Attribute("ID")))
            .Select(group => group.Last()).ToArray();
        var possibleGlobal = new HashSet<string>(rows.Where(row => (string)row.Attribute("QudL10nScoped") != "true"
            || (string)row.Attribute("QudNativeContextless") == "true").Select(row => (string)row.Attribute("ID")));
        var contextMaps = (StringMap<StringMap<string>>)typeof(StringsLoader).GetField("CStrings", PrivateStatic).GetValue(null);
        var globals = (StringMap<string>)typeof(StringsLoader).GetField("Strings", PrivateStatic).GetValue(null);
        foreach (var row in scoped)
        {
            string context = (string)row.Attribute("Context") ?? "";
            string id = (string)row.Attribute("ID");
            string text = (string)row.Attribute("Value") ?? row.Value;
            if (context.Length == 0)
                Check(globals.TryGetValue(id, out string found) == chinese && (!chinese || found == text),
                    "Unexpected contextless template: " + id);
            else
            {
                Check((contextMaps.TryGetValue(context, out var map) && map.TryGetValue(id, out string found) && found == text) == chinese,
                    "Native template was not isolated by context or language: " + context);
                Check(possibleGlobal.Contains(id) || !globals.ContainsKey(id), "Scoped template leaked to global lookup: " + context);
            }
        }

        const string notesContext = "ZoneManager MessageLog Entering Zone - Zone has notes";
        const string notesTemplate = "Notes: =notes.commaList=";
        if (scoped.Any(row => (string)row.Attribute("Context") == notesContext))
        {
            using var notes = ScopeDisposedList<Qud.API.JournalMapNote>.GetFromPool();
            notes.Add(new Qud.API.JournalMapNote { Text = "有水源" });
            notes.Add(new Qud.API.JournalMapNote { Text = "门锁坏了" });
            string notice = Strings._T(notesContext, notesTemplate).SetArgument("notes", notes).ToString();
            Check(notice == (chinese ? "备注：有水源、门锁坏了" + StatusMark : "Notes: 有水源, 门锁坏了"),
                "Zone notes changed order or lost their native note bindings: " + notice);
        }

        const string conversion = "InventoryItemConvertor VerbedAnObject";
        const string single = "=subject.Does#verb= =object.a.name= =preposition= =something.a.name=.";
        const string list = "=subject.Does#verb= =object.a.name= =preposition= =all.andList=.";
        var producer = AccessTools.Method(typeof(InventoryItemConvertor), "ProcessItem");
        var code = PatchProcessor.GetOriginalInstructions(producer);
        Check(code.Count(instruction => instruction.LoadsConstant(single) || instruction.LoadsConstant(list)) == 2,
            "The original conversion branches no longer use their reviewed template keys.");
        var oldCore = XRLCore.Core;
        var oldGenders = Gender.Genders;
        var oldPronouns = PronounSet.DefaultPlayer;
        GameObject Fixture(string name)
        {
            var obj = new GameObject { Render = new Render { DisplayName = name } };
            GC.SuppressFinalize(obj);
            var blueprint = new GameObjectBlueprint { Name = "Native template fixture" };
            AccessTools.Field(typeof(GameObjectBlueprint), "_Proper").SetValue(blueprint, false);
            obj.SetBlueprint(blueprint);
            return obj;
        }
        var player = Fixture("工匠");
        var ore = Fixture("{{r|矿石}}");
        var powder = Fixture("{{y|矿粉}}");
        var dross = Fixture("{{K|矿渣}}");
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.Player = new GamePlayer { _Body = player };
        XRLCore.Core = core;
        Gender.Genders = new StringMap<Gender> { ["neuter"] = new Gender("neuter") };
        PronounSet.DefaultPlayer = new PronounSet(_Subjective: "you", _Reflexive: "yourself", _Plural: false);
        try
        {
            ReplaceBuilder Conversion(string context, string id, string preposition, string verb, string result, object products)
                => Strings._T(context, id).SetSubject(player).SetObject(ore).SetArgument("preposition", preposition)
                    .SetArgument(result, products).SetArgument("verb", verb);
            string first = Conversion(conversion, single, "into", "grind", "something", powder).ToString();
            string multiple = Conversion(conversion + " WithList", list, "into", "grind", "all",
                new List<GameObject> { powder, dross }).ToString();
            string custom = Conversion(conversion, single, "并编入", "复合", "something", powder).ToString();
            string thirdPerson = Conversion(conversion, single, "into", "grind", "something", powder)
                .ForceThirdPerson().ToString();
            if (chinese)
                Check(first == "你把{{r|矿石}}磨成了{{y|矿粉}}。" && multiple == "你把{{r|矿石}}磨成了{{y|矿粉}}与{{K|矿渣}}。"
                    && custom == "你把{{r|矿石}}按「复合 并编入」加工成了{{y|矿粉}}。" && thirdPerson.StartsWith("工匠把"),
                    "Wrong single, multiple, custom or third-person Chinese conversion: " + string.Join(" / ", first, multiple, custom, thirdPerson));
            else
                Check(first.StartsWith("You grind ") && first.Contains(" into ") && multiple.Contains(" and ")
                    && custom.Contains("并编入") && thirdPerson.Contains("grinds"), "English conversion failed its native fallback: "
                    + string.Join(" / ", first, multiple, custom, thirdPerson));
            PronounSet.DefaultPlayer = new PronounSet(_Subjective: "you", _Reflexive: "yourselves", _Plural: true);
            Check("=subject.name=".StartReplace().SetSubject(player).ToString() == (chinese ? "你们" : "you"),
                "Native player-name plural or fallback is incorrect.");
        }
        finally
        {
            PronounSet.DefaultPlayer = oldPronouns;
            Gender.Genders = oldGenders;
            XRLCore.Core = oldCore;
        }
        System.Console.WriteLine($"Native parameters: {scoped.Length} scoped resources, conversion and language filtering.");
    }

    private static void VerifyHistoryVocabulary(bool chinese, string catalog, string gameData, string workshop, string auditPath,
        IReadOnlyDictionary<string, (string Source, string Text)> markovDialogueFrames)
    {
        string directory = Path.GetDirectoryName(auditPath);
        WithStandaloneHistorySpice(chinese, catalog, gameData, directory, (loaded, mod) =>
        {
            if (chinese)
            {
                var history = new HistoryKit.History(0, new Random(3));
                string word = "=spice:nativeTemplateReview.elements.glass.nouns.!random=".StartReplace()
                    .AddSpiceHistory(history).ToString();
                Check(word.Any(ch => ch >= '\u3400' && ch <= '\u9fff'), "Reviewed words were not used: " + word);
                VerifySludgeGospelVocabulary();
            }
            VerifyEntropicReasons(chinese);
            string nativeBase = Path.GetDirectoryName(catalog);
            WithProbeStringLayer(chinese, () => new[] { Path.Combine(nativeBase, "QudZhBase.Strings.zh.xml") },
                () =>
                {
                    VerifyNativeReputationReasons(chinese, nativeBase, directory);
                    VerifyDoorNotices(chinese, directory);
                    VerifyRifleReloadNotices(chinese, directory);
                    VerifyWaterAndCleaning(chinese, gameData, nativeBase, directory);
                    VerifyConversationTakeLiquid(chinese, directory);
                    VerifyConversationBuildGolem(chinese, directory);
                    VerifyOpeningStoryPopup(chinese, directory);
                    VerifyWarmStaticDrinkPoints(chinese, gameData, nativeBase, directory);
                    VerifyCallToArmsWarnings(chinese, directory);
                    VerifyCallToArmsBreach(chinese, directory);
                    VerifyNativeTeleportNotices(chinese, directory);
                    VerifyNativeAbilityAcquisition(chinese, directory);
                }, mod);
            VerifyNativeDimensionGeneration(chinese, gameData, directory);
            VerifyRecipeNames(chinese, gameData, workshop, Path.Combine(nativeBase, "QudZhBase.Strings.zh.xml"));
            if (chinese)
                VerifyRecipeVocabulary(directory);
            VerifyChronicleSpice(chinese, catalog, gameData, directory);
            VerifyHeroTitles(chinese, catalog, gameData, workshop);
            VerifyZoneVisitRecords(chinese, directory, nativeBase);
            VerifyBundledVillageTerms(chinese, catalog, loaded);
            VerifyRegionalCreatures(chinese, catalog, gameData, loaded);
            VerifyRelicNames(chinese, catalog);
            VerifyItemNaming(chinese, catalog);
            VerifyVillageQuestDisplays(chinese, gameData, workshop, directory, nativeBase);
            VerifyGeneratedGossip(chinese, directory);
            WithProbeStringLayer(chinese, () => new[] { Path.Combine(nativeBase, "QudZhBase.Strings.zh.xml"), catalog },
                () => VerifyDynamicQuestCompletion(chinese), mod, standaloneOnly: true);
            VerifyJoppaLandmarks(chinese, gameData, catalog, mod);
            WithWorkshopStatusStrings(chinese, workshop, () =>
            {
                VerifyHistoricItemSource(chinese);
                VerifyGossipSharing(chinese, directory);
                VerifyPsycheRewards(chinese);
                VerifyQuestNarrativeOutputs(chinese, catalog, gameData, workshop, mod);
                VerifySpreadPaxDisplays(chinese, directory, nativeBase);
                VerifyInvestigationClues(chinese, catalog);
            });
            string cookbookTitle = VerifyCookbookTitles(chinese, gameData, workshop, catalog, markovDialogueFrames);
            VerifyCampfireIngredients(chinese, gameData, workshop, cookbookTitle, directory,
                Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml"));
            VerifyFarmNames(chinese, catalog, gameData, directory);
            VerifyVillageWalls(chinese, catalog);
            System.Console.WriteLine("History vocabulary: stock JSON registration with language filter.");
        });
    }

    private static void WithStandaloneHistorySpice(bool chinese, string catalog, string gameData, string directory,
        Action<Newtonsoft.Json.Linq.JObject, ModInfo> verify)
    {
        string path = Path.Combine(Path.GetDirectoryName(catalog), "historyspice.qudzh.json");
        if (!File.Exists(path))
            return;
        var root = AccessTools.Field(typeof(HistoryKit.HistoricSpice), "_root");
        var oldRoot = root.GetValue(null);
        var oldRoots = HistoryKit.HistoricSpice._roots;
        var mod = Blank<ModInfo>();
        mod.ID = "hallelujahjeff_qud_zh_harmony_preview";
        mod.Files = new Rack<ModFile>();
        var file = Blank<ModFile>();
        file.Mod = mod;
        file.Name = Path.GetFileName(path);
        file.OriginalName = path;
        file.Type = ModFileType.JSON;
        mod.Files.Add(file);
        ModManager.ActiveMods.Add(mod);
        var localPath = AccessTools.Field(typeof(XRLCore), "_LocalPath");
        string oldData = XRLCore.DataPath;
        var oldLocal = localPath.GetValue(null);
        try
        {
            XRLCore.DataPath = gameData;
            XRLCore.LocalPath = Directory.CreateDirectory(Path.Combine(
                directory, chinese ? "history-vocabulary-zh" : "history-vocabulary-en")).FullName;
            root.SetValue(null, null);
            HistoryKit.HistoricSpice._roots = null;
            var loaded = HistoryKit.HistoricSpice.root;
            Check((loaded["nativeTemplateReview"] != null) == chinese
                && loaded["elements"] != null && loaded["history"] != null, "Unexpected history vocabulary namespace.");
            verify(loaded, mod);
        }
        finally
        {
            XRLCore.DataPath = oldData;
            localPath.SetValue(null, oldLocal);
            root.SetValue(null, oldRoot);
            HistoryKit.HistoricSpice._roots = oldRoots;
            ModManager.ActiveMods.Remove(mod);
        }
    }

    private static void VerifyDynamicQuestCompletion(bool chinese)
    {
        var prior = XRLCore.Core;
        var priorNullHistory = HistoricStringExpander.nullHistory;
        var priorGenders = Gender.Genders;
        var priorPronouns = PronounSet.DefaultPlayer;
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.Quests = new StringMap<Quest>();
        core.Game.FinishedQuests = new StringMap<Quest>();
        var player = new GameObject { GenderName = "neuter", PronounSetName = "" };
        GC.SuppressFinalize(player);
        player.SetBlueprint(new GameObjectBlueprint { Name = "Dynamic quest fixture player" });
        core.Game.Player = new GamePlayer { _Body = player };
        XRLCore.Core = core;
        try
        {
            Gender.Genders = new StringMap<Gender> { ["neuter"] = new Gender("neuter") };
            PronounSet.DefaultPlayer = new PronounSet(_Reflexive: "yourself");
            foreach (bool village in new[] { false, true })
            {
                core.Game.sultanHistory = new HistoryKit.History(0, new Random(13));
                HistoricStringExpander.nullHistory = new HistoryKit.History(0, new Random(7));
                var quest = new Quest { ID = "fixture-dynamic-quest" };
                if (village)
                    quest._dynamicReward = new DynamicQuestReward { rewards = { new DynamicQuestRewardElement_VillageZeroMainQuestHook() } };
                var dialogue = new ConversationXMLBlueprint { Name = "Conversation", ID = "fixture" };
                var start = Qud.API.ConversationsAPI.AddStart(dialogue);
                var intro = Qud.API.ConversationsAPI.AddNode(dialogue, "intro");
                var finalize = new List<ConversationXMLBlueprint>();
                DynamicQuestConversationHelper.appendQuestCompletionSequence(dialogue, quest, intro, "Completion choice", "Incomplete choice",
                    finalize.Add, finalize.Add, finalize.Add, finalize.Add);
                Check(finalize.Count == 4 && finalize[1]["IfNotHaveQuest"] == quest.ID && finalize[1]["IfNotFinishedQuest"] == quest.ID
                    && finalize[2]["IfHaveQuest"] == quest.ID && finalize[2]["IfNotFinishedQuest"] == quest.ID
                    && finalize[3]["IfHaveQuest"] == quest.ID && finalize[3]["Target"] == "End",
                    "The original dynamic quest completion gates changed.");
                IEnumerable<ConversationXMLBlueprint> All(ConversationXMLBlueprint node)
                    => new[] { node }.Concat(node.Children?.SelectMany(All) ?? Array.Empty<ConversationXMLBlueprint>());
                var graph = All(dialogue).Distinct().ToArray();
                var texts = graph.Where(node => !string.IsNullOrEmpty(node.Text)).Select(node => node.Text).ToArray();
                string Has(string zh, string en)
                {
                    string expected = chinese ? zh : en;
                    string found = texts.FirstOrDefault(line => line.Contains(expected, StringComparison.Ordinal));
                    Check(found != null, "Missing native dynamic quest output: " + expected + " / " + string.Join(" | ", texts));
                    return found;
                }
                string opening = All(finalize[1]).Single(node => node.Name == "Text").Text;
                Check(!opening.Contains("=spice", StringComparison.Ordinal)
                    && (chinese ? opening.EndsWith(StatusMark) && opening.Any(c => c is >= '\u3400' and <= '\u9fff')
                        : !opening.Contains(StatusMark, StringComparison.Ordinal)), "The generated quest opening failed: " + opening);
                if (!village)
                {
                    Has("请从我们的库藏中选一样东西", "please choose a reward from our stockpile");
                    Has("生生不息，饮水不断。", "Live and drink.");
                    continue;
                }
                Has("你已经证明自己是我们村的朋友", "a friend to our village. Take this recoiler");
                Has("古怪的印记", "data disk bearing a peculiar stamp");
                Has("他们是巴拉瑟姆的门徒。", "They are disciples of Barathrum.");
                Has("我会把数据盘带到砂砾门", "I will take the disk to Grit Gate");
                Has("这件事我暂且不能答应", "I must pass on this offer");
                Has("这些巴拉瑟姆人是谁？", "Who are these Barathrumites?");
                var thank = Has("多谢，=pronouns.formalAddressTerm=。", "My thanks, =pronouns.formalAddressTerm=.");
                foreach (string term in new[] { "旅伴", "各位", "{{W|旅伴}}" })
                {
                    string final = thank.StartReplace().SetSubject(new GenderedNoun("speaker",
                        new PronounSet(_FormalAddressTerm: term))).ToString();
                    Check(final == (chinese ? "多谢，" + term + "。" + StatusMark : "My thanks, " + term + "."),
                        "The generated quest address did not resolve: " + final);
                }
                Check(graph.Count(node => node["GiveItem"] == "Stamped Data Disk" && node["StartQuest"] == "A Signal in the Noise") == 1
                    && start.Children.Any(node => node["IfFinishedQuest"] == quest.ID && node["IfNotHaveQuest"] == "A Signal in the Noise"),
                    "The original handoff or returning conversation condition changed.");
            }
        }
        finally
        {
            XRLCore.Core = prior;
            HistoricStringExpander.nullHistory = priorNullHistory;
            Gender.Genders = priorGenders;
            PronounSet.DefaultPlayer = priorPronouns;
        }
        Console.WriteLine("Dynamic quest completion: stock reward and village graphs, opening, speaker address, handoff and quest gates passed.");
    }

    private static void VerifyEntropicReasons(bool chinese)
    {
        if (chinese && !Strings.TryGetString("GenerateFriendOrFoe HEB", "=spice:friendOrFoe.$spiceKey.hateReasons.!random=", out _))
            return;
        string[] starts = chinese
            ? new[] { "发明了无理数", "毁灭了", "在梦中创造了翠绿之界域", "发明了", "调换了", "将一小片时空" }
            : new[] { "inventing the irrational numbers", "destroying the ", "dreaming The Realm of Viridian into being", "inventing the concept", "swapping how ", "warping a pocket" };
        var unseenHate = new HashSet<string>(starts);
        var unseenLike = new HashSet<string>(starts);
        var oldCore = XRLCore.Core;
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        var dimensions = new XRL.World.Encounters.DimensionManager();
        dimensions.ExtraDimensions.Add(new XRL.World.Encounters.ExtraDimension { Name = "The Realm of Viridian" });
        core.Game.ObjectGameState = new Dictionary<string, object> { ["DimensionManager"] = dimensions };
        XRLCore.Core = core;
        try
        {
            VerifyDimensionDisplays(chinese, dimensions.ExtraDimensions[0]);
            int seed = 0;
            while ((unseenHate.Count != 0 || unseenLike.Count != 0) && seed < 100)
            {
                core.Game.sultanHistory = new HistoryKit.History(0, new Random(seed));
                string hate = GenerateFriendOrFoe_HEB.getHateReason();
                core.Game.sultanHistory = new HistoryKit.History(0, new Random(seed++));
                string like = GenerateFriendOrFoe_HEB.getLikeReason();
                Verify(hate, unseenHate);
                Verify(like, unseenLike);
            }
            Check(unseenHate.Count == 0 && unseenLike.Count == 0, "Some original Entropic branches were not rendered.");
            string unknownReason = chinese ? "做了件如今已无人记得的事" : "some reason no one remembers";
            var spice = chinese ? HistoricSpice.root["nativeTemplateReview"] : HistoricSpice.root;
            var family = spice["friendOrFoe"][GenerateFriendOrFoe.SpiceKey];
            var reasons = family["hateReasons"];
            string source = chinese ? "缘由已无人记得" : unknownReason;
            Check(reasons.Values<string>().Contains(source), "Missing the forgotten reason in the original generic hate pool.");
            try
            {
                family["hateReasons"] = new Newtonsoft.Json.Linq.JArray(source);
                string reason = GenerateFriendOrFoe.getHateReason();
                Check(reason == unknownReason, "The original generic hate reason was not rendered correctly: " + reason);
            }
            finally { family["hateReasons"] = reasons; }
            System.Console.WriteLine("Entropic reasons: six original reason branches, in both like and hate pools.");
        }
        finally
        {
            XRLCore.Core = oldCore;
        }

        void Verify(string reason, HashSet<string> unseen)
        {
            string start = starts.FirstOrDefault(value => reason.StartsWith(value, StringComparison.Ordinal));
            Check(start != null && (!chinese || !reason.Contains("=")), "Bad original Entropic branch or unbound variable: " + reason);
            unseen.Remove(start);
        }
    }

    private static void VerifyDimensionDisplays(bool chinese, XRL.World.Encounters.ExtraDimension dimension)
    {
        const string raw = "The Realm of Viridian";
        const string context = "DimensionManager Journal Observation";
        const string dynamicTemplate = "There exists a dimension known as {{O|=dimensionName=}}.";
        const string pocketTemplate = "There exists a pocket dimension known as {{O|Tzimtzlum}}.";
        var observations = Qud.API.JournalAPI.Observations;
        Qud.API.JournalAPI.Observations = new List<Qud.API.JournalObservation>();
        var entries = new[]
        {
            ("harmony-dimension", Strings._T(context, dynamicTemplate).SetArgument("dimensionName", dimension.Name).ToString(),
                chinese ? "有一个维度名为{{O|翠绿之界域}}。" : dynamicTemplate.Replace("=dimensionName=", raw)),
            ("harmony-pocket-dimension", Strings._S(context, pocketTemplate),
                chinese ? "有一个袖珍维度名为{{O|茨姆茨卢姆}}。" : pocketTemplate),
        };
        try
        {
            foreach (var (id, text, expected) in entries)
            {
                Qud.API.JournalAPI.AddObservation(text, id, "Dimensions", id, new[] { "dimension" }, time: 19L);
                var note = Qud.API.JournalAPI.GetObservation(id);
                Check(note != null && note.Text == expected && note.Category == "Dimensions" && !note.Revealed
                    && note.Attributes.SequenceEqual(new[] { "dimension" }) && note.Time == 19L,
                    "Dimension observation changed its label, metadata or reveal state: " + text);
            }
            var item = new ModExtradimensional { DimensionName = dimension.Name };
            string description = item.GetDescription(1);
            Check(description.Contains(chinese ? "{{O|翠绿之界域}}" : "{{O|" + raw + "}}")
                && item.DimensionName == raw && dimension.Name == raw, "Dimension display changed the stored name: " + description);
            System.Console.WriteLine("Dimension display: stock observation registration, pocket dimension and equipment description.");
        }
        finally
        {
            foreach (var (id, _, _) in entries)
                Qud.API.JournalAPI.NotesByID.Remove(id);
            Qud.API.JournalAPI.Observations = observations;
        }
    }

    private static Dictionary<string, (string Path, string Raw)[]> dimensionSpicePicks;

    private static void TraceDimensionObservation(string id, string category)
    {
        if (category != "Dimensions")
            return;
        dimensionSpicePicks[id] = campfireSpicePicks.ToArray();
        campfireSpicePicks.Clear();
    }

    private static bool PsychicFactionFixtureMembers(string Faction, ref bool __result)
    {
        __result = Faction == "Baboons";
        return false;
    }

    private sealed class PsychicFactionFixtureRandom : Random
    {
        internal PsychicFactionFixtureRandom(int seed) : base(seed) { }

        public override int Next(int minValue, int maxValue)
            => minValue == 1 && maxValue == 101 ? 100 : base.Next(minValue, maxValue);
    }

    private static void VerifyPsychicFactionNames(bool chinese, string directory, Harmony fixture, XRLGame game)
    {
        var table = AccessTools.DeclaredField(typeof(Factions), "FactionTable");
        var factory = AccessTools.DeclaredField(typeof(GameObjectFactory), "_Factory");
        var previous = (table.GetValue(null), factory.GetValue(null));
        try
        {
            table.SetValue(null, new Dictionary<string, Faction> {
                ["Baboons"] = new Faction("Baboons") { Visible = true, ExtradimensionalVersions = true },
            });
            factory.SetValue(null, Blank<GameObjectFactory>());
            fixture.Patch(AccessTools.DeclaredMethod(typeof(GameObjectFactory), nameof(GameObjectFactory.AnyFactionMembers)),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(PsychicFactionFixtureMembers)));
            using var output = new StreamWriter(Path.Combine(directory, "harmony-psychic-faction-dimension-" + (chinese ? "zh" : "en") + ".jsonl"));
            for (int seed = 0; seed < 128; seed++)
            {
                Stat.Rnd = new PsychicFactionFixtureRandom(seed);
                Stat.Rand = new PsychicFactionFixtureRandom(seed + 128);
                Stat.Rnd4 = new PsychicFactionFixtureRandom(seed + 256);
                HistoricStringExpander.nullHistory = game.sultanHistory = new History(0, new Random(seed + 384));
                campfireSpicePicks.Clear();
                var manager = new DimensionManager();
                var faction = manager.InitializeFaction();
                var note = Qud.API.JournalAPI.GetObservation(faction.dimensionSecretID);
                Check(note != null && Qud.API.JournalAPI.Observations.Count == 1 && faction.factionName == "Baboons"
                    && faction.preferredMutation == "none" && note.Category == "Dimensions" && !note.Revealed
                    && note.Attributes.SequenceEqual(new[] { "dimension" }) && note.Time == game.TimeTicks,
                    "The original psychic faction did not record its generated dimension as a secret.");
                output.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    seed, name = faction.dimensionName, glyph = faction.dimensionSymbolString, symbol = faction.dimensionSymbol,
                    cultureData = new { faction.factionName, faction.cultSymbol, faction.mainColor, faction.weirdSeed,
                        faction.dimensionalWeaponIndex, faction.dimensionalMissileWeaponIndex, faction.dimensionalArmorIndex,
                        faction.dimensionalShieldIndex, faction.dimensionalMiscIndex, faction.dimensionalTraining },
                    picks = dimensionSpicePicks[faction.dimensionSecretID].Select(pick => new { path = pick.Path, raw = pick.Raw }),
                    journal = note.Text, world = Stat.Rnd.Next(), choice = Stat.Rand.Next(), history = Stat.Rnd4.Next(),
                }));
                Qud.API.JournalAPI.NotesByID.Remove(note.ID);
                Qud.API.JournalAPI.Observations.Clear();
                dimensionSpicePicks.Clear();
            }
        }
        finally
        {
            table.SetValue(null, previous.Item1);
            factory.SetValue(null, previous.Item2);
        }
        Console.WriteLine("Psychic faction dimensions: native faction initialization and journal observation replayed across 128 seeds.");
    }

    private static void VerifyNativeDimensionGeneration(bool chinese, string gameData, string auditDirectory)
    {
        var chooser = AccessTools.DeclaredMethod(typeof(HistoricStringExpander), "InternalExpandQuery");
        var register = AccessTools.DeclaredMethod(typeof(Qud.API.JournalAPI), nameof(Qud.API.JournalAPI.AddObservation));
        var faction = AccessTools.DeclaredMethod(typeof(DimensionManager), nameof(DimensionManager.InitializeFaction));
        var factionCode = PatchProcessor.GetOriginalInstructions(faction);
        Check(factionCode.Count(op => op.Calls(register)) == 1
            && factionCode.Any(op => op.LoadsConstant("DimensionManager faction.dimensionName"))
            && factionCode.Any(op => op.LoadsConstant("DimensionManager Journal Observation")),
            "The psychic faction did not use the same native observation template.");
        var fixture = new Harmony("qud.zh.dimension.vocabulary.probe");
        var priorCore = XRLCore.Core;
        var priorObservations = Qud.API.JournalAPI.Observations;
        var priorNullHistory = HistoricStringExpander.nullHistory;
        var priorGenders = Gender.Genders;
        var priorWorld = Stat.Rnd;
        var priorChoice = Stat.Rand;
        var priorHistory = Stat.Rnd4;
        var powerField = AccessTools.Field(typeof(SkillFactory), "Powers");
        var priorPowers = powerField.GetValue(null);
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.TimeTicks = 31L;
        core.Game.ObjectGameState = new Dictionary<string, object>();
        core.Game.Player = new GamePlayer();
        var creature = new GameObject { Render = new Render { DisplayName = chinese ? "异维旅者" : "traveler" }, GenderName = "neuter" };
        GC.SuppressFinalize(creature);
        creature.SetBlueprint(new GameObjectBlueprint { Name = "DimensionCreatureFixture" });
        try
        {
            XRLCore.Core = core;
            Qud.API.JournalAPI.Observations = new List<Qud.API.JournalObservation>();
            Gender.Genders = new StringMap<Gender> { ["neuter"] = new Gender("neuter") };
            powerField.SetValue(null, XElement.Load(Path.Combine(gameData, "Skills.xml")).Descendants("power")
                .Select(row => (string)row.Attribute("Class")).Where(name => !string.IsNullOrEmpty(name)).Distinct()
                .Select(name => new PowerEntry { Class = name }).ToList());
            fixture.Patch(chooser, transpiler: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(TraceCampfireSpiceChoices)));
            fixture.Patch(register, prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(TraceDimensionObservation)));
            using var output = new StreamWriter(Path.Combine(auditDirectory, "harmony-dimension-words-" + (chinese ? "zh" : "en") + ".jsonl"));
            for (int seed = 0; seed < 512; seed++)
            {
                Stat.Rnd = new Random(seed);
                Stat.Rand = new Random(seed + 512);
                Stat.Rnd4 = new Random(seed + 1024);
                var history = new History(0, new Random(seed + 1536));
                HistoricStringExpander.nullHistory = history;
                core.Game.sultanHistory = history;
                dimensionSpicePicks = new();
                campfireSpicePicks.Clear();
                var manager = new DimensionManager();
                manager.GenerateMoreDimensions();
                Check(manager.ExtraDimensions.Count == DimensionManager.NUM_EXTRA_DIMENSIONS
                    && Qud.API.JournalAPI.Observations.Count == DimensionManager.NUM_EXTRA_DIMENSIONS + 1,
                    "The original dimension generation missed journal entries.");
                output.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    seed,
                    world = Stat.Rnd.Next(),
                    choice = Stat.Rand.Next(),
                    history = Stat.Rnd4.Next(),
                    dimensions = manager.ExtraDimensions.Select(dimension =>
                    {
                        var observation = Qud.API.JournalAPI.GetObservation(dimension.SecretID);
                        var mod = new ModExtradimensional { DimensionName = dimension.Name, SecretID = dimension.SecretID };
                        var part = new Extradimensional { DimensionName = dimension.Name, ParentObject = creature, SecretID = dimension.SecretID };
                        var look = new GetShortDescriptionEvent { Object = creature };
                        part.HandleEvent(look);
                        Check(observation.Category == "Dimensions" && !observation.Revealed
                            && observation.Attributes.SequenceEqual(new[] { "dimension" }) && observation.Time == 31L
                            && mod.DimensionName == dimension.Name && part.DimensionName == dimension.Name,
                            "The native dimension observation changed its identity, flags or time.");
                        return new
                        {
                            name = dimension.Name,
                            symbol = dimension.Symbol,
                            glyph = dimension.SymbolString,
                            data = new { dimension.mainColor, dimension.weirdSeed, dimension.Training, dimension.WeaponIndex,
                                dimension.MissileWeaponIndex, dimension.ArmorIndex, dimension.ShieldIndex, dimension.MiscIndex },
                            journal = observation.Text,
                            equipment = mod.GetDescription(1),
                            creature = look.Postfix.ToString(),
                            picks = dimensionSpicePicks[dimension.SecretID].Select(pick => new { path = pick.Path, raw = pick.Raw }),
                        };
                    }),
                }));
                foreach (var observation in Qud.API.JournalAPI.Observations)
                    Qud.API.JournalAPI.NotesByID.Remove(observation.ID);
                Qud.API.JournalAPI.Observations.Clear();
            }
            VerifyPsychicFactionNames(chinese, auditDirectory, fixture, core.Game);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            foreach (var observation in Qud.API.JournalAPI.Observations)
                Qud.API.JournalAPI.NotesByID.Remove(observation.ID);
            Qud.API.JournalAPI.Observations = priorObservations;
            XRLCore.Core = priorCore;
            HistoricStringExpander.nullHistory = priorNullHistory;
            Gender.Genders = priorGenders;
            Stat.Rnd = priorWorld;
            Stat.Rand = priorChoice;
            Stat.Rnd4 = priorHistory;
            powerField.SetValue(null, priorPowers);
            dimensionSpicePicks = null;
            campfireSpicePicks.Clear();
        }
        Console.WriteLine("Dimension vocabulary: 512 native worlds with journal, equipment and creature consumers and full random traces.");
    }

    private static void VerifyAndList(bool chinese, string catalog)
    {
        if (!XElement.Load(catalog).Elements("string").Any(row => (string)row.Attribute("Context") == "MakeAndList Alternate Separator"))
            return;
        var provider = new TranslatorBase();
        string Format(string[] entries, bool serial) => provider.MakeAndList(entries, new Translator.Provider.MakeAndListParams(serial));
        var rows = new[]
        {
            (Array.Empty<string>(), "", ""),
            (new[] { "{{Y|A}}" }, "{{Y|A}}", "{{Y|A}}"),
            (new[] { "A", "B" }, "A与B", "A and B"),
            (new[] { "{{Y|A}}", "B", "{{C|C}}" }, "{{Y|A}}、B与{{C|C}}", "{{Y|A}}, B{0} and {{C|C}}"),
            (new[] { "A, B", "C", "D" }, "A, B；C与D", "A, B; C{1} and D"),
            (new[] { "A、B", "C", "D" }, "A、B；C与D", "A、B, C{0} and D"),
        };
        foreach (bool serial in new[] { false, true })
        {
            foreach (var (entries, zh, en) in rows)
            {
                string actual = Format(entries, serial);
                string expected = chinese ? zh : en.Replace("{0}", serial ? "," : "").Replace("{1}", serial ? ";" : "");
                Check(actual == expected, "Wrong list size, punctuation, ordering or color: " + actual);
                string alternative = provider.MakeOrList(entries, new Translator.Provider.MakeOrListParams(serial));
                string expectedAlternative = chinese ? zh.Replace("与", "或") : expected.Replace(" and ", " or ");
                Check(alternative == expectedAlternative, "Wrong alternative list, punctuation or markup: " + alternative);
            }
        }
        System.Console.WriteLine("List display: six original list variants, with both serial flags.");
        System.Console.WriteLine("Alternative list archive: six original sizes and grouping cases, both serial flags and original markup.");
    }

    private static void VerifyMoveConfirmation(bool chinese, string directory)
    {
        var patch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.MoveConfirmationPatch");
        if (patch == null)
            return;
        var move = (MethodBase)AccessTools.Method(patch, "TargetMethod").Invoke(null, null);
        var liquid = AccessTools.Method(patch, "Liquid");
        var fall = AccessTools.Method(patch, "Fall");
        var log = AccessTools.Method(typeof(MessageQueue), nameof(MessageQueue.AddPlayerMessage),
            new[] { typeof(string), typeof(char), typeof(bool) });
        var coreDirection = AccessTools.Field(typeof(XRLCore), "MoveConfirmDirection");
        var code = PatchProcessor.GetCurrentInstructions(move);
        foreach (var renderer in new[] { liquid, fall })
        {
            int index = code.FindIndex(instruction => instruction.Calls(renderer));
            Check(index > 0 && code.Count(instruction => instruction.Calls(renderer)) == 1
                && code[index - 1].IsLdarg(1) && code[index + 1].LoadsConstant('R')
                && code[index + 2].LoadsConstant(1) && code[index + 3].Calls(log)
                && code.Skip(index + 4).Take(7).Any(instruction => instruction.StoresField(coreDirection)),
                "Movement confirmation no longer uses the original red message and confirmation state: " + renderer.Name);
        }

        const string liquidPrefix = "Are you sure you want to move into ";
        const string fallPrefix = "Are you sure you want to drop down a level? Move ";
        const string suffix = " again to confirm.";
        var cases = new[]
        {
            ("N", "north", "再向北移动一次"), ("S", "south", "再向南移动一次"),
            ("E", "east", "再向东移动一次"), ("W", "west", "再向西移动一次"),
            ("NW", "northwest", "再向西北移动一次"), ("NE", "northeast", "再向东北移动一次"),
            ("SW", "southwest", "再向西南移动一次"), ("SE", "southeast", "再向东南移动一次"),
            ("U", "up", "再向上移动一次"), ("D", "down", "再向下移动一次"),
            (".", "here", "再执行一次原地移动操作"), ("?", "somewhere", "再执行一次相同的移动操作"),
            ("<", "up", "再向上移动一次"), (">", "down", "再向下移动一次"), ("ne", "northeast", "再向东北移动一次"),
        };
        var report = new List<string> { "Direction,Liquid,Fall" };
        foreach (var (direction, expanded, instruction) in cases)
        {
            var parts = new[] { liquidPrefix, "the {{r|熔岩}}", "? Move ", expanded, suffix };
            string a = (string)liquid.Invoke(null, new object[] { parts, direction });
            string b = (string)fall.Invoke(null, new object[] { fallPrefix, expanded, suffix, direction });
            Check(a == (chinese ? "确定要进入{{r|熔岩}}吗？" + instruction + "即可确认。" : string.Concat(parts))
                && b == (chinese ? "确定要跳到下一层吗？" + instruction + "即可确认。" : fallPrefix + expanded + suffix),
                "Wrong movement confirmation for " + direction + ": " + a + " / " + b);
            report.Add(direction + ",\"" + a + "\",\"" + b + "\"");
        }
        File.WriteAllLines(Path.Combine(directory, "harmony-move-confirmation-" + (chinese ? "zh" : "en") + ".csv"), report);
        System.Console.WriteLine("Movement confirmation: 2 stock red-log locations, 12 directions and 3 aliases.");
        VerifyMovementNotices(chinese, move);
    }

    private static bool indicatedByMove;

    private static bool CaptureMoveIndicator(bool AsThreat)
    {
        indicatedByMove = AsThreat;
        return false;
    }

    private static void VerifyMovementNotices(bool chinese, MethodBase move)
    {
        var code = PatchProcessor.GetCurrentInstructions(move);
        var patch = typeof(MovementNoticePatch);
        var render = AccessTools.Method(patch, nameof(MovementNoticePatch.Notice));
        var popup = AccessTools.Method(typeof(Popup), nameof(Popup.WarnYesNo));
        var log = AccessTools.Method(typeof(MessageQueue), nameof(MessageQueue.AddPlayerMessage),
            new[] { typeof(string), typeof(string), typeof(bool) });
        var routed = code.Select((op, i) => (op, i)).Where(entry => entry.op.Calls(render)).ToArray();
        Check(routed.Length == 7 && code.Count(op => op.Calls(AccessTools.Method(patch, nameof(MovementNoticePatch.Failure)))) == 5
            && code.Count(op => op.Calls(AccessTools.Method(patch, nameof(MovementNoticePatch.InterruptMovement)))) == 2,
            "Movement notices did not bind to all original branches: " + string.Join(" / ", routed.Select(entry => code[entry.i - 1].operand)));
        foreach (var (op, i) in routed)
        {
            string key = (string)code[i - 1].operand;
            bool warning = !key.StartsWith("000", StringComparison.Ordinal);
            Check(warning ? code[i + 1].LoadsConstant("Sounds/UI/ui_notification_warning") && code[i + 2].LoadsConstant(1)
                    && code[i + 3].LoadsConstant(1) && code[i + 4].Calls(popup)
                : code[i + 1].opcode == OpCodes.Ldnull && code[i + 2].LoadsConstant(1) && code[i + 3].Calls(log),
                "Movement display changed a warning default, channel or log flag: " + key);
        }

        var obstacle = new GameObject { Render = new Render { DisplayName = chinese ? "{{R|熔岩池}}〔本轮〕" : "{{R|lava pool}}", Visible = true } };
        GC.SuppressFinalize(obstacle);
        obstacle.SetBlueprint(new GameObjectBlueprint { Name = "MovementFixture" });
        foreach (var (key, english, localized) in new[] {
            ("000837", "You are stopped short by a lava pool.", "{{R|熔岩池}}挡住了你的去路。"),
            ("000838", "The lava pool cannot be moved.", "你挪不动{{R|熔岩池}}。"),
            ("000839", "The lava pool is stuck.", "{{R|熔岩池}}被卡住了。"),
            ("000840", "You can't budge the lava pool.", "你推不动{{R|熔岩池}}。"),
            ("DangerousLiquid", "Your path would take you into a lava pool. Are you sure you want to do this?", "继续走会进入{{R|熔岩池}}。确定要继续吗？"),
            ("DangerousAppearance", "There is a dangerous-looking lava pool that way. Are you sure you want to move into it?",
                "前方有{{R|熔岩池}}，看起来很危险。确定要进去吗？"),
            ("DropLevel", "There is a lava pool that way. Are you sure you want to move there and drop down a level?",
                "前方是{{R|熔岩池}}。确定要走过去并落到下一层吗？"),
        })
        {
            string shown = MovementNoticePatch.Notice(english, obstacle, key);
            Check(shown == (chinese ? localized + StatusMark : english), "Movement object or color changed: " + shown);
        }
        foreach (var (english, localized) in new[] {
            ("You are not a mobile creature.", "你无法自行移动。"), ("You are paralyzed!", "你麻痹了，无法移动！"),
            ("You are carrying too much to move!", "你带的东西太重，无法移动！"),
            ("You are an aquatic creature and may not move onto land!", "你是水生生物，无法上岸！"),
            ("You are a wall-dwelling creature and may only move onto walls.", "你是栖壁生物，只能沿墙壁移动。"),
        })
            Check(MovementNoticePatch.Failure(english) == (chinese ? localized + StatusMark : english), "Wrong stock movement failure: " + english);

        var previous = XRLCore.Core;
        var player = new GameObject();
        GC.SuppressFinalize(player);
        var core = Blank<XRLCore>();
        core.Game = Blank<XRLGame>();
        core.Game.Player = new GamePlayer { _Body = player };
        core.Game.Turns = 190;
        var avoid = AccessTools.Field(typeof(XRLCore), "PlayerAvoid");
        avoid.SetValue(core, Activator.CreateInstance(avoid.FieldType));
        var fixture = new Harmony("hallelujahjeff.qud.zh.movement.fixture");
        var indicate = AccessTools.Method(typeof(GameObject), nameof(GameObject.Indicate), new[] { typeof(bool) });
        var capture = AccessTools.Method(typeof(QuestPreviewProbe), nameof(CaptureMoveIndicator));
        fixture.Patch(indicate, prefix: new HarmonyMethod(capture) { priority = Priority.First });
        var oldGenders = Gender.Genders;
        try
        {
            XRLCore.Core = core;
            foreach (var (cause, localized, refused) in new[] {
                ("you chose not to enter the lava pool", "你选择不进入{{R|熔岩池}}", true),
                ("there is a lava pool in your way", "{{R|熔岩池}}挡住了你的去路", false),
                ("Lava Pool is in your way", "{{R|熔岩池}}挡住了你的去路", false),
            })
            {
                core.PlayerWalking = "?";
                indicatedByMove = false;
                lastThreat = null;
                MovementNoticePatch.InterruptMovement(cause, null, obstacle, true, refused);
                string expected = chinese ? "因为" + localized + "，你停止了探索。" + StatusMark
                    : "You stop exploring because " + cause + ".";
                Check(lastThreat == expected && lastThreatOptions == ('r', false, false, true)
                    && indicatedByMove && !AutoAct.IsActive() && GameObject.AutomoveInterruptBecause == cause
                    && GameObject.AutomoveInterruptTurn == 190 && MovementNoticePatch.MarkedInterruptCause == null,
                    "The movement interruption lost its raw cause, display or resets: " + lastThreat);
                lastThreat = null;
                MovementNoticePatch.InterruptMovement(cause, null, obstacle, true, refused);
                Check(lastThreat == null, "Inactive movement emitted an interruption.");
            }
            VerifyMagneticPulseNotices(chinese, core, obstacle);
            Gender.Genders = new StringMap<Gender> { ["neuter"] = new Gender("neuter") };
            obstacle.GenderName = "neuter";
            obstacle.PronounSetName = "";
            VerifyPreparedMovementThreat(chinese, core, obstacle);
            VerifyFleeNotice(chinese, core);
            VerifyStolenGoodsNotice(chinese);
        }
        finally
        {
            fixture.Unpatch(indicate, capture);
            Gender.Genders = oldGenders;
            XRLCore.Core = previous;
        }
        System.Console.WriteLine($"Movement notices: {(chinese ? "zh" : "en")} five failure sites, seven named warning/log sites and native interrupted movement passed.");
    }

    private static readonly List<(string Text, char Color, bool Capitalize)> fleeNotices = new();

    private static void CaptureFleeNotice(string text, char color, bool capitalize) => fleeNotices.Add((text, color, capitalize));

    private static IEnumerable<CodeInstruction> CaptureFleeNoticeAtExit(IEnumerable<CodeInstruction> code)
    {
        var output = AccessTools.DeclaredMethod(typeof(GoalHandler), nameof(GoalHandler.AddPlayerMessage),
            new[] { typeof(string), typeof(char), typeof(bool) });
        foreach (var op in code)
        {
            if (op.Calls(output))
                op.operand = AccessTools.DeclaredMethod(typeof(QuestPreviewProbe), nameof(CaptureFleeNotice));
            yield return op;
        }
    }

    private static void VerifyFleeNotice(bool chinese, XRLCore core)
    {
        var actor = CookbookObject("Flee player fixture", "traveler");
        var npc = CookbookObject("Flee non-player fixture", "traveler");
        var target = CookbookObject("Flee threat fixture", chinese ? "{{R|恨根}}〔本轮〕" : "{{R|dreadroot}}");
        target.Physics = new Physics { ParentObject = target };
        var original = AccessTools.DeclaredMethod(typeof(Flee), nameof(Flee.TakeAction));
        var fixture = new Harmony("hallelujahjeff.qud.zh.flee.fixture");
        var previousPlayer = core.Game.Player._Body;
        try
        {
            fixture.Patch(original, transpiler: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(CaptureFleeNoticeAtExit)) { priority = Priority.Last });
            core.Game.Player._Body = actor;
            Check(actor.IsPlayer() && GameObject.Validate(target), "The flee fixtures must be a player and a valid target.");
            fleeNotices.Clear();
            Flee Run(GameObject who, GameObject from, int duration)
            {
                var brain = new Brain { ParentObject = who };
                var flee = new Flee(from, duration, Panicked: true);
                brain.Goals.Push(flee);
                flee.TakeAction();
                return flee;
            }
            var active = Run(actor, target, 2);
            string expected = chinese ? "你正在逃离{{R|恨根}}！" + StatusMark
                : "You are fleeing from " + target.an(Short: true, SecondPerson: true, Reflexive: true) + "!";
            Check(fleeNotices.SequenceEqual(new[] { (expected, 'r', true) }) && active.Duration == 1,
                "The original flee action changed its text, color or duration: " + string.Join(" | ", fleeNotices));
            Run(npc, target, 2);
            Run(actor, null, 2);
            Run(actor, target, 0);
            Check(fleeNotices.Count == 1, "A non-player, expired or targetless flee produced a player message.");
        }
        finally
        {
            core.Game.Player._Body = previousPlayer;
            fixture.UnpatchAll(fixture.Id);
            fleeNotices.Clear();
        }
        Console.WriteLine("Flee: the original goal emitted the localized danger log once, preserving color, duration and silent branches.");
    }

    private static bool dropOffVisible;

    private static bool DropOffFixtureVisibility(ref bool __result)
    {
        __result = dropOffVisible;
        return false;
    }

    private static void VerifyStolenGoodsNotice(bool chinese)
    {
        var original = AccessTools.DeclaredMethod(typeof(DropOffStolenGoods), nameof(DropOffStolenGoods.MoveToDropoff));
        var render = AccessTools.DeclaredMethod(typeof(DropOffStolenGoodsNoticePatch), "Render");
        Check(PatchProcessor.GetCurrentInstructions(original).Count(op => op.Calls(render)) == 1,
            "The stock stolen goods notice is missing its translation binding.");
        var fixture = new Harmony("hallelujahjeff.qud.zh.stolen-goods.fixture");
        var savedRandom = (Stat.Rand, Stat.Rnd);
        var previousGenders = Gender.Genders;
        try
        {
            Gender.Genders = new StringMap<Gender> { ["neuter"] = new Gender("neuter") };
            fixture.Patch(original, transpiler: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(CaptureFleeNoticeAtExit))
                { priority = Priority.Last });
            fixture.Patch(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.IsVisible)),
                prefix: new HarmonyMethod(typeof(QuestPreviewProbe), nameof(DropOffFixtureVisibility)));
            foreach (bool visible in new[] { true, false })
            {
                var zone = new Zone(4, 4) { ZoneID = "JoppaWorld.3.3.1.1.10" };
                var thief = CookbookObject("Thief fixture", chinese ? "{{G|窃贼}}" : "{{G|thief}}");
                thief.GenderName = "neuter";
                var item = CookbookObject("Stolen item fixture", chinese ? "{{Y|红球}}〔本轮〕" : "{{Y|red ball}}");
                var shaft = CookbookObject("OpenShaft", chinese ? "{{C|深井}}" : "{{C|deep shaft}}");
                thief.Physics = new Physics { ParentObject = thief, _CurrentCell = zone.GetCell(1, 1) };
                item.Physics = new Physics { ParentObject = item, InInventory = thief };
                shaft.Physics = new Physics { ParentObject = shaft, _CurrentCell = zone.GetCell(1, 2) };
                thief.Inventory = new Inventory { ParentObject = thief };
                thief.Inventory.Objects.Add(item);
                shaft.CurrentCell.Objects.Add(shaft);
                thief.Brain = new Brain { ParentObject = thief };
                var goal = new DropOffStolenGoods();
                thief.Brain.Goals.Push(goal);
                dropOffVisible = visible;
                Stat.Rand = new Random(12);
                Stat.Rnd = new Random(16);
                fleeNotices.Clear();
                string expected = chinese ? "{{G|窃贼}}扔下{{Y|红球}}，让它落进{{C|深井}}。" + StatusMark
                    : thief.Does("drop") + " " + item.an() + " down " + shaft.t() + ".";
                goal.MoveToDropoff();
                Check((visible ? fleeNotices.SequenceEqual(new[] { (expected, 'W', true) }) : fleeNotices.Count == 0)
                    && thief.Inventory.Objects.Contains(item) != visible && shaft.CurrentCell.Objects.Contains(item) == visible,
                    "The stock stolen goods path changed its log or transferred the wrong item: " + string.Join(" / ", fleeNotices));
            }
        }
        finally
        {
            (Stat.Rand, Stat.Rnd) = savedRandom;
            Gender.Genders = previousGenders;
            fixture.UnpatchAll(fixture.Id);
            fleeNotices.Clear();
        }
        Console.WriteLine("Stolen goods: the native drop-off goal preserved visibility, inventory transfer, color and the bilingual message.");
    }

    private static void VerifyMagneticPulseNotices(bool chinese, XRLCore core, GameObject item)
    {
        var pulse = AccessTools.Method(typeof(MagneticPulse), nameof(MagneticPulse.EmitMagneticPulse));
        var render = AccessTools.Method(typeof(MagneticPulseNoticePatch), "Render");
        var interrupt = AccessTools.Method(typeof(MagneticPulseNoticePatch), "Interrupt");
        var instructions = PatchProcessor.GetCurrentInstructions(pulse);
        Check(instructions.Count(op => op.Calls(render)) == 4 && instructions.Count(op => op.Calls(interrupt)) == 2,
            "Magnetic Pulse display did not bind to all stock branches.");
        var prior = item.Render.DisplayName;
        item.Render.DisplayName = "{{R|铁盔}}〔本轮〕";
        var companion = new GameObject { Render = new Render { DisplayName = "{{G|随从}}〔第2轮〕" } };
        GC.SuppressFinalize(companion);
        var pullName = new VisiblePartNameFixture { ParentObject = item, Display = "{{R|佩戴式铁盔〔本轮〕}}" };
        if (chinese)
            item.AddPart(pullName, DoRegistration: false);
        const string raw = "stock magnetic force";
        foreach (var (key, subject, zh) in new[] {
            ("Ripped", (GameObject)null, "{{R|佩戴式铁盔}}被从你身上扯了下来！"),
            ("CompanionRipped", companion, "你的同伴{{G|随从}}身上的{{R|佩戴式铁盔}}被扯下来了！"),
            ("HiddenPull", null, "{{R|佩戴式铁盔}}被吸向某处。"),
            ("VisiblePull", companion, "{{R|佩戴式铁盔}}被吸向{{G|随从}}。"),
            ("VisiblePull", core.Game.Player.Body, "{{R|佩戴式铁盔}}被吸向你。"),
        })
        {
            string text = MagneticPulseNoticePatch.Render(raw, item, subject, key);
            Check(text == (chinese ? zh + StatusMark : raw), "Wrong magnetic pull visibility, subject or colors: " + text);
        }
        foreach (var (who, localized) in new[] {
            ((GameObject)null, "{{R|佩戴式铁盔}}被从你身上扯了下来"),
            (companion, "你的同伴{{G|随从}}身上的{{R|佩戴式铁盔}}被扯下来了"),
        })
        {
            core.PlayerWalking = "?";
            indicatedByMove = false;
            lastThreat = null;
            interrupt.Invoke(null, new object[] { raw, null, companion, true, item, who });
            Check(lastThreat == (chinese ? "因为" + localized + "，你停止了探索。" + StatusMark
                    : "You stop exploring because " + raw + ".")
                && lastThreatOptions == ('r', false, false, true) && indicatedByMove
                && !AutoAct.IsActive() && GameObject.AutomoveInterruptBecause == raw && MovementNoticePatch.MarkedInterruptCause == null,
                "Magnetic Pulse changed the native interruption or leaked a display cause: " + lastThreat);
        }
        if (chinese)
            item.RemovePart(pullName);
        item.Render.DisplayName = prior;
        Console.WriteLine("Magnetic pulse: six original display sites, item/companion and visible/hidden formatting, and native interruption passed.");
    }

    private static void VerifyPreparedMovementThreat(bool chinese, XRLCore core, GameObject source)
    {
        GameObject player = core.Game.Player.Body;
        player.AddPart(new Brain { ParentObject = player, Mobile = true }, DoRegistration: false);
        player.SetIntProperty("Creature", 1);
        player.Statistics["Intelligence"] = new Statistic(new StatisticBlueprint { Name = "Intelligence", Minimum = 0 })
            { Owner = player, _Value = 17 };
        string oldName = source.Render.DisplayName;
        source.Render.DisplayName = chinese ? "{{R|盐海妖}}〔本轮〕" : "{{R|saltwurm}}";
        var prep = new SlowDangerousMovement { ParentObject = source };
        foreach (var (immediate, localized) in new[] {
            (true, "你正挡在{{R|盐海妖}}的路上"), (false, "你位于{{R|盐海妖}}的行进路线附近"),
        })
        {
            string raw = "you are " + (immediate ? "in" : "near") + " the path of " + source.an();
            core.PlayerWalking = "?";
            indicatedByMove = false;
            lastThreat = null;
            prep.CauseFleeing(player, Immediate: immediate);
            Check(lastThreat == (chinese ? "因为" + localized + "，你停止了探索。" + StatusMark
                    : "You stop exploring because " + raw + ".")
                && lastThreatOptions == ('r', false, false, true) && indicatedByMove && !AutoAct.IsActive()
                && GameObject.AutomoveInterruptBecause == raw && MovementNoticePatch.MarkedInterruptCause == null,
                "Original kraken movement changed the interruption, indicator or stored reason: " + lastThreat);
        }
        lastThreat = null;
        prep.CauseFleeing(player, Immediate: true);
        Check(lastThreat == null, "An inactive AutoAct gained a kraken movement warning.");
        source.Render.DisplayName = oldName;
        Console.WriteLine("Prepared movement: two original flee warnings preserved native trigger, threat indicator and raw reason.");
    }

    private static void VerifyWorldBootDimensionComparisons()
    {
        if (AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.WorldBootDimensionPatch") == null)
            return;
        var dimensions = new XRL.World.Encounters.DimensionManager();
        dimensions.PsychicFactions.Add(new XRL.World.Encounters.PsychicFaction { cultSymbol = 7 });
        dimensions.PsychicFactions.Add(new XRL.World.Encounters.PsychicFaction { dimensionalTraining = "Strength" });
        dimensions.ExtraDimensions.Add(new XRL.World.Encounters.ExtraDimension());
        dimensions.ExtraDimensions.Add(new XRL.World.Encounters.ExtraDimension { Training = "Agility" });
        Check(!dimensions.IsValueTaken_PsychicFactions("dimensionalTraining", "Ego")
            && dimensions.IsValueTaken_PsychicFactions("dimensionalTraining", "Strength")
            && dimensions.IsValueTaken_PsychicFactions("cultSymbol", "7")
            && !dimensions.IsValueTaken_ExtraDimensions("Training", "Ego")
            && dimensions.IsValueTaken_ExtraDimensions("Training", "Agility"),
            "World initialization did not handle missing training while preserving stock comparisons.");
        Console.WriteLine("World boot: both original dimension comparisons skip missing training and still find existing values.");
    }

    private static int Main(string[] args)
    {
        if (args[0] == "archive-mutation-baseline")
        {
            Initialize(args[1], args[2]);
            VariableReplacers.Reset();
            StringsLoader.LoadStrings();
            RunMutationLevelSamples(args[1] == "zh", args[3], archive: true);
            RunMutationDescriptionSamples(args[1] == "zh", args[3], archive: true);
            RunMutationDetailsSamples(args[1] == "zh", args[3], args[4], archive: true);
            return 0;
        }
        string language = args[0];
        bool chinese = language == "zh";
        Initialize(language, args[1]);
        var harmony = new Harmony("hallelujahjeff.qud.zh.quest.test");
        harmony.PatchAll(Assembly.GetExecutingAssembly());
        VerifyWorldBootDimensionComparisons();
        if (AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.ScopedStringLoadPatch") != null)
        {
            ModManager.ActiveModules.AddRange(Assembly.GetExecutingAssembly().GetModules());
            VariableReplacers.Reset();
            StringsLoader.LoadStrings();
            VerifyNativeParameters(chinese, args[1]);
        }
        if (args.Length > 14)
            VerifyArchivedEffectTitleDispatch(chinese, args[14], Path.GetDirectoryName(args[2]));
        if (args.Length > 15)
            VerifyArchiveFixedLiterals(chinese, args[1], args[15]);
        var markovDialogueFrames = VerifyConversations(chinese, args[1], args[4]);
        VerifyHistoryVocabulary(chinese, args[1], args[4], args[7], args[2], markovDialogueFrames);
        VerifyAndList(chinese, args[1]);
        VerifyMoveConfirmation(chinese, Path.GetDirectoryName(args[2]));
        VerifyMovementArchiveParity(chinese, args[1]);
        VerifyMovementRouteArchive(chinese, args[1]);
        VerifySettlementShrineArchive(chinese, args[1]);
        VerifyProselytizedArchive(chinese, args[1], args[4], Path.GetDirectoryName(args[2]));
        VerifyInitialDeathJournal(chinese, args[1]);
        VerifySpeechAccessibilityArchive(chinese, args[1]);
        VerifyArchivedDisguiseAndSkillDialog(chinese, args[1]);
        VerifyHistoricCompatibilityArchive(chinese);
        VerifyModernMenuArchive(chinese, args[1]);
        VerifyModernSkillStatsArchive(chinese, args[1], args[4]);
        VerifyCodaWorshipsArchive(chinese, args[1]);
        VerifyCodaMechanicalGolemArchive(chinese, args[1]);
        VerifyGrammarArchiveDisplay(chinese, args[1]);
        VerifyArchiveNameProjection(chinese, args[1]);
        VerifyDescriptionWithArchive(chinese, args[1]);
        VerifyGameObjectUnitArchive(chinese, args[1]);
        VerifyUnitDetailArchiveDisplays(chinese, args[1]);
        VerifyArchivePowerRequirements(chinese, args[1], args[4]);
        VerifyGolemRuleLineArchive(chinese, args[1]);
        VerifyCodaShrineNameArchive(chinese, args[1]);
        VerifyInvestigationRitualArchive(chinese, args[1]);
        VerifyWorldgenArchive(chinese, args[1]);
        VerifyArchiveStockItemNameProjection(chinese, args[1]);
        VerifyPlayerMuralArchive(chinese, args[1]);
        VerifyFixedNotices(chinese, args[2], args[1]);
        VerifyMissileNotices(chinese, args[1], args[6]);
        bool terminalVerified = VerifyPlaces(harmony, chinese, args[1], args[4], args[7], Path.GetDirectoryName(args[2]));
        VerifyNumericNotices(chinese, args[3], terminalVerified);

        var display = typeof(Quest).GetProperty(nameof(Quest.DisplayName)).GetGetMethod();
        string Title(Quest quest) => (string)display.Invoke(quest, null);
        var render = typeof(QuestLog).GetMethod(nameof(QuestLog.GetLinesForQuest));
        List<string> Lines(Quest quest) => (List<string>)render.Invoke(null, new object[] { quest, true, false, 74 });
        Check(Harmony.GetPatchInfo(display)?.Postfixes.Count == 1 && Harmony.GetPatchInfo(render)?.Transpilers.Count == 1,
            "Harmony did not register the intended postfix and transpiler.");
        VerifyXmlQuestLabels(chinese, args[1], args[4], args[7], Path.GetDirectoryName(args[2]));
        VerifyDynamicQuestNames(chinese);

        var redRock = new QuestStep { ID = RedRock, Name = RedRock, Text = RawBody, Optional = true, Collapse = true, XP = 25, Ordinal = 1 };
        var hidden = new QuestStep { ID = "Find the Vermin", Name = "Find the Vermin", Text = "hidden fixture", Hidden = true, Ordinal = 2 };
        var failed = new QuestStep { ID = "Get a Corpse", Name = "Get a Corpse", Text = "unmapped fixture", Failed = true, Ordinal = 3 };
        var quest = new Quest
        {
            ID = Water, Name = Water,
            StepsByID = new Dictionary<string, QuestStep> { [failed.ID] = failed, [hidden.ID] = hidden, [redRock.ID] = redRock }
        };
        VerifyNotices(quest, failed, chinese);
        VerifyStepCompleted(quest, redRock, chinese);
        var lines = Lines(quest);
        string flat = string.Join("\n", lines);
        Check(lines[0] == (chinese ? "{{W|什么在啃食水藤？}}" : "{{W|" + Water + "}}"),
            "Quest title or markup changed unexpectedly: " + flat);
        Check(lines[2].Contains(chinese ? "（可选）前往红岩" : "Optional: Travel to Red Rock"), "Wrong optional step: " + flat);
        Check(flat.Contains(chinese ? ReviewedBody : RawBody) &&
            flat.Contains(chinese ? "取得一具害兽尸体" : "Get a Corpse") &&
            flat.Contains("unmapped fixture") && !flat.Contains("hidden fixture"), "Wrong body, fallback or visibility: " + flat);
        var questRow = AccessTools.DeclaredMethod(typeof(Qud.UI.QuestsLine), nameof(Qud.UI.QuestsLine.setData));
        Check(PatchProcessor.GetCurrentInstructions(questRow).Count(op => op.Calls(render)) == 1,
            "The modern quest row no longer uses the original quest log renderer.");
        var clipped = QuestLog.GetLinesForQuest(quest, IncludeTitle: false, ClipWidth: 74);
        Check(clipped.Any(line => line.Contains(chinese ? ReviewedBody : RawBody)) && !clipped.Any(line => line.Contains(Water)),
            "Wrong modern clipped quest body or extra heading: " + string.Join("\n", clipped));
        redRock.Finished = true;
        flat = string.Join("\n", Lines(quest));
        Check(!flat.Contains(ReviewedBody) && !flat.Contains(RawBody) && redRock.XP == 25 && redRock.Optional &&
            redRock.Text == RawBody && redRock.Name == RedRock && quest.Name == Water && failed.Failed && hidden.Hidden,
            "Completed-step display modified collapse, labels, or persistent quest state.");

        var retry = new Quest { ID = "Reclamation", Name = "Reclamation, attempt #12", StepsByID = new Dictionary<string, QuestStep>() };
        var warleader = new QuestStep { ID = "Warleader3", Name = "Defeat {{Y|裂角}}", Text = "authored body" };
        retry.StepsByID.Add(warleader.ID, warleader);
        Check(Title(retry) == (chinese ? "{{W|夺回失地（第12次尝试）〔第2轮〕}}" : "{{W|" + retry.Name + "}}"),
            "Retry suffix or exact English fallback changed.");
        flat = string.Join("\n", Lines(retry));
        Check(flat.Contains(chinese ? "击败{{Y|裂角}}" : "Defeat {{Y|裂角}}"), "Unexpected dynamic step: " + flat);
        retry.ID = "community-reclamation";
        Check(Title(retry) == "{{W|" + retry.Name + "}}" &&
              string.Join("\n", Lines(retry)).Contains("Defeat {{Y|裂角}}"), "Mod-authored quest ID matched a stock template.");
        VerifyMutations(chinese, args[1], args[4], args[7], args[8], args.Length > 14 ? args[14] : null);
        VerifyAchievementDisplays(chinese, args[1]);
        VerifyStatusNotices(chinese, args[7], args[1], args[4], Path.GetDirectoryName(args[2]));
        VerifyVariantMenus(chinese, args[1], args[4], args[7], args[9]);
        VerifyChargen(chinese, args[1], args[4], args[7], args[10]);
        VerifyAbilityAndStatus(chinese, args[1], args[11]);
        VerifyComplexStatus(chinese, args[1], args[4], args[7], args[12]);
        VerifyNativeAbilityTemplates(chinese, args[1], args[4], args[7], args[13]);
        VerifyPartStatAndTargetArchive(chinese, args[1], args[4]);
        VerifyCooldownAndUrnArchive(chinese, args[1]);
        VerifyEquipmentCommandArchive(chinese, args[1]);
        VerifyMutationAndDateArchive(chinese, args[1]);
        VerifyNativeDescriptionDirectionArchive(chinese, args[1]);
        VerifyNativeKeyAndNumberArchive(chinese, args[1]);
        VerifyJournalHistoryFinishArchive(chinese);
        VerifyAbilityLifecycle(chinese, Path.GetDirectoryName(args[13]), args[4], args[7]);
        VerifyNarratives(chinese, args[1], args[4], Path.GetDirectoryName(args[13]));
        VerifyNativeLiquidVocabulary(chinese, args[4], args[1], Path.GetDirectoryName(args[2]));
        var targets = harmony.GetPatchedMethods().Where(method => method.Module == typeof(GameObject).Module)
            .Select(method => (Token: method.MetadataToken.ToString("X8"), Hooks: Harmony.GetPatchInfo(method)))
            .Select(target => (target.Token, Names: target.Hooks.Prefixes.Concat(target.Hooks.Postfixes)
                .Concat(target.Hooks.Transpilers).Concat(target.Hooks.Finalizers).Where(patch => patch.owner == harmony.Id
                    && patch.PatchMethod.DeclaringType.Namespace == "HallelujahJeff.QudZhWorkshopProbe")
                .Select(patch => patch.PatchMethod.DeclaringType.Name).Distinct().OrderBy(name => name, StringComparer.Ordinal).ToArray()))
            .Where(target => target.Names.Length > 0).OrderBy(target => target.Token, StringComparer.Ordinal);
        File.WriteAllLines(args[5], new[] { "stock_token\tharmony_hooks" }
            .Concat(targets.Select(target => target.Token + "\t" + string.Join("|", target.Names))));
        System.Console.WriteLine("Stock DLL with applied Harmony patches: " + language + " title, steps, bodies, quest notices, XP branches, retry, markup, visibility and state passed.");
        return 0;
    }
}
