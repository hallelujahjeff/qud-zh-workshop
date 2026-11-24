using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using ConsoleLib.Console;
using HarmonyLib;
using XRL;
using XRL.Collections;
using XRL.Language;
using XRL.UI;
using XRL.World;

internal static class QuestPreviewProbe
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
        Options.Bag = new NameValueBag(null);
        Options.Bag.SetValue("Language", language, false);
        GameManager.Playing = true;
        var roots = new Dictionary<string, List<DataFile>>();
        typeof(DataManager).GetField("XMLFilesByRoot", PrivateStatic).SetValue(null, roots);
        var mod = (ModInfo)FormatterServices.GetUninitializedObject(typeof(ModInfo));
        mod.ID = "hallelujahjeff_qud_zh_harmony_preview";
        mod.Manifest = new ModManifest();
        typeof(DataManager).GetMethod("CacheFile", PrivateStatic).Invoke(null, new object[] { path, mod });
        DataManager.contents[Path.GetFileName(path).ToLowerInvariant()] = File.ReadAllText(path);
        typeof(DataManager).GetField("_XMLCacheInitialized", PrivateStatic).SetValue(null, true);
        Check((roots.TryGetValue("strings", out var selected) && selected.Count == 1) == (language == "zh"),
            "Chinese-only XML discovery did not match the active language.");
        StringsLoader.LoadStrings();
        Markup.Enabled = false;
        typeof(TextConstants).GetField("_Glyphs", PrivateStatic).SetValue(null, new StringMap<TextConstants.GlyphData>
        {
            ["Bullet"] = new TextConstants.GlyphData { Name = "Bullet", Glyph = "*" },
            ["Cross"] = new TextConstants.GlyphData { Name = "Cross", Glyph = "x" },
            ["Check"] = new TextConstants.GlyphData { Name = "Check", Glyph = "+" },
        });
    }

    private static string lastPopup;

    [HarmonyPatch(typeof(Popup), nameof(Popup.Show))]
    private static class PopupProbe
    {
        private static bool Prefix(string Message)
        {
            lastPopup = Message;
            return false;
        }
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

    private static int Main(string[] args)
    {
        string language = args[0];
        bool chinese = language == "zh";
        Initialize(language, args[1]);
        var harmony = new Harmony("hallelujahjeff.qud.zh.quest.test");
        harmony.PatchAll(Assembly.GetExecutingAssembly());

        var display = typeof(Quest).GetProperty(nameof(Quest.DisplayName)).GetGetMethod();
        string Title(Quest quest) => (string)display.Invoke(quest, null);
        var render = typeof(QuestLog).GetMethod(nameof(QuestLog.GetLinesForQuest));
        List<string> Lines(Quest quest) => (List<string>)render.Invoke(null, new object[] { quest, true, false, 74 });
        Check(Harmony.GetPatchInfo(display)?.Postfixes.Count == 1 && Harmony.GetPatchInfo(render)?.Transpilers.Count == 1,
            "Harmony did not register the intended postfix and transpiler.");

        var redRock = new QuestStep { ID = RedRock, Name = RedRock, Text = RawBody, Optional = true, Collapse = true, XP = 25, Ordinal = 1 };
        var hidden = new QuestStep { ID = "Find the Vermin", Name = "Find the Vermin", Text = "hidden fixture", Hidden = true, Ordinal = 2 };
        var failed = new QuestStep { ID = "Get a Corpse", Name = "Get a Corpse", Text = "unmapped fixture", Failed = true, Ordinal = 3 };
        var quest = new Quest
        {
            ID = Water, Name = Water,
            StepsByID = new Dictionary<string, QuestStep> { [failed.ID] = failed, [hidden.ID] = hidden, [redRock.ID] = redRock }
        };
        VerifyNotices(quest, failed, chinese);
        var lines = Lines(quest);
        string flat = string.Join("\n", lines);
        Check(lines[0] == (chinese ? "{{W|什么在啃食水藤？}}" : "{{W|" + Water + "}}"),
            "Quest title or markup changed unexpectedly: " + flat);
        Check(lines[2].Contains(chinese ? "（可选）前往红岩" : "Optional: Travel to Red Rock"), "Wrong optional step: " + flat);
        Check(flat.Contains(chinese ? ReviewedBody : RawBody) &&
            flat.Contains(chinese ? "取得一具害兽尸体" : "Get a Corpse") &&
            flat.Contains("unmapped fixture") && !flat.Contains("hidden fixture"), "Wrong body, fallback or visibility: " + flat);
        redRock.Finished = true;
        flat = string.Join("\n", Lines(quest));
        Check(!flat.Contains(ReviewedBody) && !flat.Contains(RawBody) && redRock.XP == 25 && redRock.Optional &&
            redRock.Text == RawBody && redRock.Name == RedRock && quest.Name == Water && failed.Failed && hidden.Hidden,
            "Completed-step display modified collapse, labels, or persistent quest state.");

        var retry = new Quest { ID = "Reclamation", Name = "Reclamation, attempt #12", StepsByID = new Dictionary<string, QuestStep>() };
        var warleader = new QuestStep { ID = "Warleader3", Name = "Defeat {{Y|裂角}}", Text = "authored body" };
        retry.StepsByID.Add(warleader.ID, warleader);
        Check(Title(retry) == (chinese ? "{{W|夺回失地（第12次尝试）}}" : "{{W|" + retry.Name + "}}"),
            "Retry suffix or exact English fallback changed.");
        flat = string.Join("\n", Lines(retry));
        Check(flat.Contains(chinese ? "击败{{Y|裂角}}" : "Defeat {{Y|裂角}}"), "Unexpected dynamic step: " + flat);
        retry.ID = "community-reclamation";
        Check(Title(retry) == "{{W|" + retry.Name + "}}" &&
              string.Join("\n", Lines(retry)).Contains("Defeat {{Y|裂角}}"), "Mod-authored quest ID matched a stock template.");
        System.Console.WriteLine("Stock DLL with applied Harmony patches: " + language + " title, steps, bodies, four popups, retry, markup, visibility and state passed.");
        return 0;
    }
}
