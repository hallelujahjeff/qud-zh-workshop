using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Serialization;
using System.Threading;
using System.Xml.Linq;
using HarmonyLib;
using Qud.API;
using Qud.UI;
using XRL;
using XRL.Core;
using XRL.UI;
using XRL.World;
using XRL.World.Conversations;
using XRL.World.Conversations.Parts;
using XRL.World.Parts;
using XRL.World.Text;
using Strings = XRL.Language.Strings;

internal static partial class QuestPreviewProbe
{
    private static string endingCaption;
    private static (string Mark, bool Ultra) endingIcon;
    private static string typedEndingConfirmation;
    private static (string Text, string Keyword, int Length, bool Escape) endingQuestion;
    private static string endingDefault;
    private static string brightsheolAccomplishment;
    private static CapabilityManager.PlatformClassification endingPlatform;
    private static int endingQueued;
    private static readonly List<string> exitingEffects = new List<string>();

    private static bool CaptureEndingCaption(UITextSkin skin, string text)
    {
        endingCaption = text;
        return true;
    }

    private static void CaptureEndingIcon(EndgameCredits credits, string mark, bool ultra)
        => endingIcon = (mark, ultra);

    private static UITextSkin HeadlessEndingSkin(object view) => null;

    private static MethodInfo EndingFixture(string name) => AccessTools.Method(typeof(QuestPreviewProbe), name);

    private static IEnumerable<CodeInstruction> CreditsCaptionSlice(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var field = AccessTools.Field(typeof(EndgameCredits), nameof(EndgameCredits.tombstoneText));
        var setText = AccessTools.Method(typeof(UITextSkin), nameof(UITextSkin.SetText));
        var setMark = AccessTools.Method(typeof(EndgameCredits), nameof(EndgameCredits.SetEndmark));
        int start = code.FindIndex(op => op.LoadsConstant("The End"));
        int caption = code.FindIndex(op => op.LoadsField(field));
        int finish = code.FindIndex(caption, op => op.Calls(setText));
        code[caption].opcode = OpCodes.Call;
        code[caption].operand = EndingFixture(nameof(HeadlessEndingSkin));
        code[finish].opcode = OpCodes.Call;
        code[finish].operand = EndingFixture(nameof(CaptureEndingCaption));
        foreach (var op in code.Skip(start).Take(caption - start).Where(op => op.Calls(setMark)))
        {
            op.opcode = OpCodes.Call;
            op.operand = EndingFixture(nameof(CaptureEndingIcon));
        }
        return code.Skip(start).Take(finish + 2 - start).Append(new CodeInstruction(OpCodes.Ret));
    }

    private static IEnumerable<CodeInstruction> SummaryCaptionSlice(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var field = AccessTools.Field(typeof(GameSummaryScreen), nameof(GameSummaryScreen.causeText));
        var setText = AccessTools.Method(typeof(UITextSkin), nameof(UITextSkin.SetText));
        int caption = code.FindIndex(op => op.LoadsField(field));
        int finish = code.FindIndex(caption, op => op.Calls(setText));
        code[caption].opcode = OpCodes.Call;
        code[caption].operand = EndingFixture(nameof(HeadlessEndingSkin));
        code[finish].opcode = OpCodes.Call;
        code[finish].operand = EndingFixture(nameof(CaptureEndingCaption));
        return code.Skip(caption - 1).Take(finish + 3 - caption).Append(new CodeInstruction(OpCodes.Ret));
    }

    private static IEnumerable<CodeInstruction> ScoreCauseSlice(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        int start = code.FindIndex(op => op.LoadsConstant("Core GameEnd DateTime")) + 8;
        int stop = code.FindIndex(op => op.LoadsConstant("Core GameEnd Level"));
        var result = new CodeInstruction(OpCodes.Ldc_I4_0);
        result.labels.AddRange(code[stop].labels);
        return new[] { CodeInstruction.Call(typeof(The), "get_Game"), new CodeInstruction(OpCodes.Stloc_1) }
            .Concat(code.Skip(start).Take(stop - start)).Append(result).Append(new CodeInstruction(OpCodes.Ret));
    }

    private static string ConfirmEnding(string Message, string Default, string Sound, string RestrictChars,
        string WantsSpecificPrompt, int MaxLength, int MinLength, bool ReturnNullForEscape, bool EscapeNonMarkupFormatting, bool? AllowColorize)
    {
        endingQuestion = (Message, WantsSpecificPrompt, MaxLength, ReturnNullForEscape);
        endingDefault = Default;
        Check(RestrictChars == null && EscapeNonMarkupFormatting && MinLength == 0
            && Sound == "Sounds/UI/ui_notification" && AllowColorize == false, "Stock ending confirmation controls changed.");
        return typedEndingConfirmation;
    }

    private static CapabilityManager.PlatformClassification FixtureEndingPlatform() => endingPlatform;
    private static void QueueEnding() => endingQueued++;

    private static IEnumerable<CodeInstruction> StartEndingWithoutUi(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var platform = AccessTools.Method(typeof(CapabilityManager), nameof(CapabilityManager.CurrentPlatformClassification));
        var Ask = AccessTools.Method(typeof(Popup), nameof(Popup.AskString));
        var manager = AccessTools.Field(typeof(GameManager), nameof(GameManager.Instance));
        var start = AccessTools.Method(typeof(EndGame), nameof(EndGame.Start), Type.EmptyTypes);
        int queue = code.FindIndex(op => op.LoadsField(manager));
        int queuedAction = code.FindIndex(queue, op => op.opcode == OpCodes.Ldftn && Equals(op.operand, start));
        var increment = CodeInstruction.Call(typeof(QuestPreviewProbe), nameof(QueueEnding));
        increment.labels.AddRange(code[queue].labels);
        code.RemoveRange(queue, queuedAction + 5 - queue);
        code.Insert(queue, increment);
        code.Single(op => op.Calls(platform)).operand = EndingFixture(nameof(FixtureEndingPlatform));
        code.Single(op => op.Calls(Ask)).operand = EndingFixture(nameof(ConfirmEnding));
        return code;
    }

    private static void CaptureBrightsheolJournal(string text, string muralText, string gospelText, string aggregateWith,
        string category, MuralCategory muralCategory, MuralWeight muralWeight, string secretId, long time, bool revealed)
    {
        Check(revealed && category == "general" && time == -1L, "Brightsheol journal metadata changed.");
        brightsheolAccomplishment = text;
    }

    private static IEnumerable<CodeInstruction> CrossBrightsheolWithoutUi(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var ask = AccessTools.Method(typeof(Popup), nameof(Popup.AskString));
        int start = code.FindIndex(op => op.LoadsConstant("You cannot cross into Brightsheol from this place."));
        int branch = code.FindIndex(start, op => op.Calls(ask)) + 4;
        int endType = code.FindIndex(op => op.LoadsConstant("EndType")) - 1;
        int journal = code.FindIndex(endType, op => op.operand is MethodInfo method && method.Name == nameof(JournalAPI.AddAccomplishment)
            && method.DeclaringType == typeof(JournalAPI));
        var field = AccessTools.Field(typeof(XRLGame), nameof(XRLGame.DeathReason));
        int stored = code.FindIndex(op => op.StoresField(field)) - 2;
        code[branch - 4].operand = EndingFixture(nameof(ConfirmEnding));
        code[journal].operand = EndingFixture(nameof(CaptureBrightsheolJournal));
        return code.Skip(start).Take(branch + 1 - start)
            .Concat(code.Skip(endType).Take(journal + 1 - endType))
            .Concat(code.Skip(stored));
    }

    private static void ExitStopMusic(string channel, bool crossfade, float duration) => exitingEffects.Add("stop " + channel);
    private static void ExitFade(float duration, bool fadeManager) => exitingEffects.Add("fade");
    private static void ExitSleep(int milliseconds) => exitingEffects.Add(milliseconds.ToString());
    private static void ExitPlayMusic(string track, string channel, bool crossfade, float duration,
        float volume, Action onPlay, bool loop) => exitingEffects.Add(track);

    private static IEnumerable<CodeInstruction> ExitWithoutUi(IEnumerable<CodeInstruction> instructions)
    {
        var replacements = new Dictionary<MethodInfo, MethodInfo> {
            [AccessTools.Method(typeof(Popup), nameof(Popup.AskString))] = EndingFixture(nameof(ConfirmEnding)),
            [AccessTools.Method(typeof(SoundManager), nameof(SoundManager.StopMusic))] = EndingFixture(nameof(ExitStopMusic)),
            [AccessTools.Method(typeof(FadeToBlackHigh), nameof(FadeToBlackHigh.FadeOut), new[] { typeof(float), typeof(bool) })] = EndingFixture(nameof(ExitFade)),
            [AccessTools.Method(typeof(Thread), nameof(Thread.Sleep), new[] { typeof(int) })] = EndingFixture(nameof(ExitSleep)),
            [AccessTools.Method(typeof(SoundManager), nameof(SoundManager.PlayMusic))] = EndingFixture(nameof(ExitPlayMusic)),
        };
        foreach (var instruction in instructions)
        {
            if (instruction.opcode == OpCodes.Call && instruction.operand is MethodInfo method
                && replacements.TryGetValue(method, out var standIn))
                instruction.operand = standIn;
            yield return instruction;
        }
    }

    private static void VerifyEndingDisplays(bool chinese, XRLCore core, string catalog)
    {
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        var endings = AccessTools.TypeByName(ns + "EndingText");
        if (endings == null)
            return;
        var present = AccessTools.Method(endings, "Present");
        VerifyClassicSummary(chinese, ns);
        var score = AccessTools.Method(typeof(XRLCore), nameof(XRLCore.ConstructScore),
            new[] { typeof(string), typeof(TextBuilder), typeof(string).MakeByRefType() });
        var creditsWindow = AccessTools.Inner(typeof(EndGame), "<>c__DisplayClass48_0");
        var credits = AccessTools.Method(creditsWindow, "<RunCreditsAsync>b__0");
        var summary = AccessTools.AsyncMoveNext(AccessTools.Method(typeof(GameSummaryScreen), nameof(GameSummaryScreen._ShowGameSummary)));
        var exit = AccessTools.Method(typeof(CodaSystem), nameof(CodaSystem.EndGamePrompt));
        var begin = AccessTools.Method(typeof(EndGame), nameof(EndGame.HandleEvent), new[] { typeof(EnterElementEvent) });
        var cross = AccessTools.Method(typeof(ThinWorld), nameof(ThinWorld.CrossIntoBrightsheol));
        foreach (var (method, expected) in new[] { (score, 2), (credits, 1), (summary, 1), (exit, 0) })
            Check(PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(present)) == expected,
                "Ending text is not bound to its exact display destination: " + method);

        var document = XDocument.Load(catalog);
        var entries = document.Descendants("string").ToArray();
        var local = entries.Where(n => (string)n.Attribute("Context") == "QudL10n.RightPanelLog.EndGame.Cause")
            .ToDictionary(n => (string)n.Attribute("ID"), n => (string)n.Attribute("Value"));
        var legacy = entries.Where(n => ((string)n.Attribute("Context"))?.StartsWith("GameSummary Ultimate ", StringComparison.Ordinal) == true
            || ((string)n.Attribute("Context"))?.StartsWith("GameSummary NonUltimate ", StringComparison.Ordinal) == true).ToArray();
        const string entombed = "You were entombed in the burial chamber of Resheph, the Last Sultan.";
        const string ended = "You ended the game.";
        const string crossed = "You crossed into Brightsheol.";
        const string winked = "Your mind winked out of existence.";
        var game = core.Game;
        var oldState = (game.StringGameState, game.DeathReason, game.DeathCategory, game.Running, game.DontSaveThisIsAReplay);
        game.StringGameState = new Dictionary<string, string>();
        var headless = new Harmony("hallelujahjeff.qud.zh.ending.fixture");
        void Slice(MethodBase target, string fixture)
            => headless.Patch(target, transpiler: new HarmonyMethod(EndingFixture(fixture)) { priority = Priority.Last });
        string Display(string raw) => chinese && local.TryGetValue(raw, out string value) ? value : raw;
        void Summary(string raw, string expected)
        {
            var state = Activator.CreateInstance(summary.DeclaringType);
            AccessTools.Field(summary.DeclaringType, "cause").SetValue(state, raw);
            endingCaption = null;
            summary.Invoke(state, null);
            Check(endingCaption == expected, "Wrong modern summary caption: " + endingCaption);
        }
        void Details(string fake, string raw, string expected)
        {
            using var details = TextBuilder.Get();
            core.ConstructScore(fake, details, out string cause);
            Check(cause == raw && details.ToString() == expected + "\n", "Summary details changed cause state or rendered the wrong line.");
        }

        try
        {
            Slice(credits, nameof(CreditsCaptionSlice));
            Slice(summary, nameof(SummaryCaptionSlice));
            Slice(score, nameof(ScoreCauseSlice));
            Slice(exit, nameof(ExitWithoutUi));
            Slice(begin, nameof(StartEndingWithoutUi));
            Slice(cross, nameof(CrossBrightsheolWithoutUi));
            var window = FormatterServices.GetUninitializedObject(creditsWindow);
            var seen = new HashSet<string>();
            foreach (var (end, extra, mark) in new[] {
                ("Brightsheol", "", "brightsheol"), ("Marooned", "", "marooned"), ("Covenant", "", "covenant"),
                ("Accede", "", "accede"), ("Return", "", "return"), ("Return", "OpenArk", "return"),
                ("Launch", "", "spaceship"), ("Launch", "OpenArk", "spaceship"),
                ("Launch", "WithBarathrum", "spaceship"), ("Launch", "OpenArk,WithBarathrum", "spaceship"),
                ("", "", "tombstone"),
            })
            {
                foreach (bool ultra in end == "" ? new[] { false } : new[] { false, true })
                {
                    game.StringGameState["EndType"] = end;
                    game.StringGameState["EndExtra"] = extra;
                    game.StringGameState["EndGrade"] = ultra ? "Super" : "";
                    credits.Invoke(window, null);
                    string raw = game.GetStringGameState("EndgameCause");
                    Check(seen.Add(raw) && local.ContainsKey(raw) && endingCaption == "\n" + Display(raw)
                        && game.GetStringGameState("FinalEndmark") == mark && endingIcon == (mark, ultra),
                        "Credits changed a branch, ending mark or caption: " + endingCaption);
                    if (end == "Launch")
                        Check(raw.Contains("with Barathrum") == extra.Contains("WithBarathrum")
                            && raw.Contains("destroyed Resheph") == extra.Contains("OpenArk"), "Wrong launch branch.");
                    Summary(raw, Display(raw));
                    Details(raw, raw, Display(raw));
                }
            }
            Check(seen.SetEquals(local.Keys.Where(raw => raw != entombed)) && legacy.Length == 20,
                "The source credits and reviewed captions differ.");
            foreach (var entry in legacy)
            {
                string raw = (string)entry.Attribute("ID");
                string lookup = Strings._S((string)entry.Attribute("Context"), raw);
                string source = seen.Single(key => key.Replace("launched  yourself", "launched yourself") == raw);
                Check(lookup == (chinese ? Display(source) : raw), "The original summary fallback chose a different translation.");
                Summary(lookup, lookup);
            }
            Summary(entombed, Display(entombed));
            Details(entombed, entombed, Display(entombed));
            Summary("A custom cause.", "A custom cause.");

            string keyword = chinese ? "终局" : "END GAME";
            string question = chinese ? "离开村庄将结束游戏。\n\n输入 终局 以确认。"
                : "Leaving the village will end the game.\n\nType END GAME to confirm.";
            foreach (var (typed, replay, reason, effects) in new[] {
                ("wrong", false, "original reason", Array.Empty<string>()),
                (keyword, true, "<nodeath>", new[] { "stop music" }),
                (keyword, false, ended, new[] { "stop music", "fade", "3000", "Music/CodaOut", "7000" }),
            })
            {
                game.Running = true;
                game.DeathReason = "original reason";
                game._DeathCategory = null;
                game.DontSaveThisIsAReplay = replay;
                typedEndingConfirmation = typed;
                exitingEffects.Clear();
                CodaSystem.EndGamePrompt();
                Check(endingQuestion == (question, keyword, keyword.Length, false) && game.DeathReason == reason
                    && game.Running == (typed != keyword) && (!replay || game.DeathCategory == "exit")
                    && endingDefault == "" && exitingEffects.SequenceEqual(effects),
                    "Stock exit prompt, wait sequence, raw state or replay exit changed.");
            }
            string exitText = chinese ? "你结束了游戏。" + StatusMark : ended;
            Summary(ended, exitText);
            Details(null, ended, exitText);
            game.DeathReason = winked;
            string winkedText = chinese ? "你的意识倏然消逝了。" + StatusMark : winked;
            Summary(winked, winkedText);
            Details(null, winked, winkedText);

            var startEnding = new EndGame { Type = "Launch", Grade = "Super", Prompt = "PILOT" };
            foreach (bool pc in new[] { true, false })
            {
                endingPlatform = pc ? CapabilityManager.PlatformClassification.PC : (CapabilityManager.PlatformClassification)1;
                foreach (bool accept in new[] { false, true })
                {
                    typedEndingConfirmation = accept ? "pilot" : "wrong";
                    endingQueued = 0;
                    game.SetStringGameState("EndType", "original");
                    game.SetStringGameState("EndGrade", "original");
                    Check(startEnding.HandleEvent((EnterElementEvent)null) == accept && endingQueued == (accept ? 1 : 0)
                        && game.GetStringGameState("EndType") == (accept ? "Launch" : "original")
                        && game.GetStringGameState("EndGrade") == (accept ? "Super" : "original"),
                        "Ending confirmation changed branch selection, case comparison or queueing.");
                    string startQuestion = chinese ? "结束游戏？" + (pc ? "\n\n输入 PILOT 确认。" : "") + StatusMark
                        : "End game?" + (pc ? "\n\nType PILOT to confirm." : "");
                    Check(endingQuestion == (startQuestion, "PILOT", 5, false) && endingDefault == (pc ? "" : null),
                        "Wrong ending confirmation for PC or controller: " + endingQuestion.Text);
                }
            }
            foreach (bool accept in new[] { false, true })
            {
                game.Running = true;
                game.DeathReason = "prior reason";
                game.SetStringGameState("EndType", "original");
                brightsheolAccomplishment = lastPopup = null;
                typedEndingConfirmation = accept ? "cross" : "WRONG";
                Check(ThinWorld.CrossIntoBrightsheol() == accept && game.Running == !accept
                    && game.DeathReason == (accept ? crossed : "prior reason")
                    && game.GetStringGameState("EndType") == (accept ? "Brightsheol" : "original"), "Brightsheol retirement controls changed.");
                string warning = chinese ? "你无法从这里进入明暗界。" : "You cannot cross into Brightsheol from this place.";
                string crossQuestion = chinese ? "踏入明暗界会让当前角色退役。确定要继续吗？输入「CROSS」以确认。" + StatusMark
                    : "Crossing into Brightsheol will retire your character. Are you sure you want to do it? Type 'CROSS' to confirm.";
                Check(lastPopup == warning && endingQuestion == (crossQuestion, null, 5, false)
                    && brightsheolAccomplishment == (accept ? chinese ? "你踏入了明暗界。" + StatusMark : crossed : null),
                    "Brightsheol warning, prompt or journal text is wrong: " + endingQuestion.Text);
            }
            string crossedText = chinese ? "你跨入了明暗界。" + StatusMark : crossed;
            Summary(crossed, crossedText);
            Details(null, crossed, crossedText);
            var cult = new Faction("PlayerCult", DisplayName: "Cult of {{W|岚影}}");
            var other = new Faction("other-faction", DisplayName: cult._DisplayName);
            Check(cult.DisplayName == (chinese ? "{{W|岚影}}教团" + StatusMark : cult._DisplayName)
                && other.DisplayName == other._DisplayName && cult._DisplayName == "Cult of {{W|岚影}}",
                "Coda faction display modified the original stored name or an unrelated faction.");
        }
        finally
        {
            foreach (var method in new[] { score, credits, summary, exit, begin, cross })
                headless.Unpatch(method, HarmonyPatchType.Transpiler, headless.Id);
            (game.StringGameState, game.DeathReason, game._DeathCategory, game.Running, game.DontSaveThisIsAReplay) = oldState;
            exitingEffects.Clear();
        }
        System.Console.WriteLine("Ending displays: 21 stock credits, 20 summary fallbacks, score details, entombment, both confirmations, Brightsheol, exit and Coda faction verified.");
    }

    private static void VerifyClassicSummary(bool chinese, string ns)
    {
        var patch = AccessTools.TypeByName(ns + "ClassicSummaryDisplayPatch");
        var formatLabel = AccessTools.Method(patch, "Label");
        var formatSave = AccessTools.Method(patch, "SaveResult");
        var original = AccessTools.Method(typeof(GameSummaryUI), nameof(GameSummaryUI.Show));
        var instructions = PatchProcessor.GetCurrentInstructions(original);
        Check(instructions.Count(op => op.Calls(formatLabel)) == 5 && instructions.Count(op => op.Calls(formatSave)) == 2,
            "The five classic summary labels and two export messages must bind at the stock destinations.");
        foreach (var (source, localized) in new[] {
            ("[ &wGame Summary && Chronology&y ]", "[ &w冒险回顾与纪事&y ]" + StatusMark),
            (" &WESC&y - Exit ", " &WESC&y - 退出 " + StatusMark),
            (" [&Ws or F1&y - save tombstone file]", " [&Ws 或 F1&y - 保存墓碑文件]" + StatusMark),
            ("<requesting leaderboard results...>", "<正在请求排行榜结果……>" + StatusMark),
            (" &ySteam leaderboard results &C", " &ySteam 排行榜结果" + StatusMark + " &C"),
        })
        {
            Check((string)formatLabel.Invoke(null, new object[] { source }) == (chinese ? localized : source),
                "Wrong classic summary label or inline colors: " + source);
        }
        const string path = @"C:\卡德\旅人 1023.txt";
        foreach (var (prefix, output) in new[] {
            ("Your tombstone file was saved:\n\n", "墓志记录已保存。\n\n"),
            ("There was an error saving: ", "保存墓志记录时出错。\n\n"),
        })
        {
            string display = (string)formatSave.Invoke(null, new object[] { prefix, path });
            Check(display == (chinese ? output + path + StatusMark : prefix + path), "Classic summary export changed the path.");
        }
    }

    private static readonly List<string> achievementRowText = new List<string>();
    private static Notification.Data achievementNotification;

    private static bool CaptureAchievementRow(UITextSkin skin, string text)
    {
        achievementRowText.Add(text);
        return true;
    }

    private static bool CaptureAchievementNotification(string Title, string Text, string Icon, string Sound, int? Value, int? MaxValue,
        UnityEngine.Color? TitleColor, UnityEngine.Color? FrameColor)
    {
        achievementNotification = new Notification.Data
        {
            Title = Title, Text = Text, Icon = Icon, Sound = Sound, Value = Value, MaxValue = MaxValue,
            TitleColor = TitleColor, FrameColor = FrameColor,
        };
        return false;
    }

    private static IEnumerable<CodeInstruction> AchievementRowSlice(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var set = AccessTools.Method(typeof(UITextSkin), nameof(UITextSkin.SetText));
        var description = AccessTools.Field(typeof(AchievementViewRow), nameof(AchievementViewRow.Description));
        int stop = code.FindIndex(code.FindIndex(op => op.LoadsField(description)), op => op.Calls(set));
        foreach (var op in code.Take(stop + 1))
        {
            if (op.LoadsField(description) || op.LoadsField(AccessTools.Field(typeof(AchievementViewRow), nameof(AchievementViewRow.Name))))
            {
                op.opcode = OpCodes.Call;
                op.operand = EndingFixture(nameof(HeadlessEndingSkin));
            }
            else if (op.Calls(set))
            {
                op.opcode = OpCodes.Call;
                op.operand = EndingFixture(nameof(CaptureAchievementRow));
            }
        }
        return code.Take(stop + 2).Append(new CodeInstruction(OpCodes.Ret));
    }

    private static void VerifyAchievementDisplays(bool chinese, string catalog)
    {
        const string scope = "QudL10n.Results.Achievement.";
        var records = XElement.Load(catalog).Elements("string")
            .Where(node => node.Attribute("Context")?.Value.StartsWith(scope, StringComparison.Ordinal) == true)
            .ToDictionary(node => (node.Attribute("Context").Value, node.Attribute("ID").Value), node => node.Attribute("Value").Value);
        string Expected(string context, string raw)
        {
            string reviewed = records[(scope + context, raw)];
            Check(reviewed.EndsWith(StatusMark, StringComparison.Ordinal), "Missing round marker on the achievement: " + context);
            return chinese ? reviewed : raw;
        }

        Check(Achievement.DIE != null && records.Count == 302 && AchievementManager.State.Achievements.Count == 150,
            "The staged catalog or stock achievement definitions changed.");
        var definitions = AchievementManager.State.Achievements.Values.ToArray();
        var view = Blank<AchievementViewRow>();
        var method = AccessTools.Method(typeof(AchievementViewRow), nameof(AchievementViewRow.SetAchievementData));
        var notify = AccessTools.Method(typeof(Notification), nameof(Notification.Enqueue));
        var fixture = new Harmony("hallelujahjeff.qud.zh.achievement.fixture");
        fixture.Patch(method, transpiler: new HarmonyMethod(EndingFixture(nameof(AchievementRowSlice))) { priority = Priority.Last });
        fixture.Patch(notify, prefix: new HarmonyMethod(EndingFixture(nameof(CaptureAchievementNotification))));
        try
        {
            foreach (var definition in definitions)
            {
                string id = definition.ID, rawName = definition.Name, rawDescription = definition.Description;
                var data = new XRL.UI.Framework.AchievementInfoData(definition);
                view.SetAchievementData(data);
                string name = Expected("Name." + id, rawName), description = Expected("Description." + id, rawDescription);
                Check(data.Id == id && data.Achievement == definition && data.Description == name
                    && achievementRowText.SequenceEqual(new[] { name, description })
                    && definition.Name == rawName && definition.Description == rawDescription && definition.ID == id,
                    "Wrong achievement row or original identity: " + id + " / " + string.Join(" / ", achievementRowText));
                achievementRowText.Clear();
            }

            var progress = definitions.First(definition => definition.Progress != null && !definition.Hidden);
            bool achievedBefore = progress.Achieved;
            DateTime stampBefore = progress.TimeStamp;
            progress.NotifyProgress();
            Check(achievementNotification.Title == Expected("Name." + progress.ID, progress.Name)
                && achievementNotification.Text == Expected("Notification", "Achievement progress.")
                && achievementNotification.Icon == progress.IconLocked && achievementNotification.Sound == null
                && achievementNotification.Value == progress.Progress.Value && achievementNotification.MaxValue == progress.AchievedAt
                && achievementNotification.TitleColor == The.Color.DarkCyan && achievementNotification.FrameColor == The.Color.Black,
                "Wrong progress notification payload.");
            progress.NotifyUnlock();
            Check(achievementNotification.Title == Expected("Name." + progress.ID, progress.Name)
                && achievementNotification.Text == Expected("Notification", "Achievement unlocked!")
                && achievementNotification.Icon == progress.IconUnlocked && achievementNotification.Sound == "Sounds/UI/ui_achievement_unlock"
                && achievementNotification.Value == null && achievementNotification.MaxValue == null
                && achievementNotification.TitleColor == The.Color.Yellow && achievementNotification.FrameColor == The.Color.Yellow
                && progress.Achieved == achievedBefore && progress.TimeStamp == stampBefore, "Wrong unlock notification payload or state.");

            var unrelated = new AchievementInfo("untranslated-achievement-fixture", Achievement.DIE.Name, "die.png", Achievement.DIE.Description);
            try
            {
                var data = new XRL.UI.Framework.AchievementInfoData(unrelated);
                view.SetAchievementData(data);
                Check(data.Description == unrelated.Name && achievementRowText.SequenceEqual(new[] { unrelated.Name, unrelated.Description }),
                    "Another achievement with the same words matched a stock ID.");
            }
            finally
            {
                AchievementManager.State.Achievements.Remove(unrelated.ID);
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            achievementRowText.Clear();
            achievementNotification = default;
        }
        System.Console.WriteLine("Achievements: all 150 rows, both notifications, original IDs and unknown-ID fallback.");
    }
}
