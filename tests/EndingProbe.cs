using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using HarmonyLib;
using NativeParameterReplacers = HallelujahJeff.QudZhWorkshopProbe.NativeParameterReplacers;
using Overlay.MapEditor;
using Qud.API;
using Qud.UI;
using RedShadow.CommonDialogs;
using Steamworks;
using XRL;
using XRL.Blueprints;
using XRL.Core;
using XRL.EditorFormats.Map;
using XRL.UI;
using XRL.UI.Framework;
using XRL.World;
using XRL.World.AI;
using XRL.World.Biomes;
using XRL.World.Capabilities;
using XRL.World.Conversations;
using XRL.World.Conversations.Parts;
using XRL.World.Parts;
using XRL.World.Quests;
using XRL.World.Quests.GolemQuest;
using XRL.World.Text;
using XRL.World.ZoneBuilders;
using Strings = XRL.Language.Strings;
using ConsoleKeys = ConsoleLib.Console.Keys;
using Keyboard = ConsoleLib.Console.Keyboard;
using ScreenBuffer = ConsoleLib.Console.ScreenBuffer;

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

    private static int retirementSelections;

    private static (string Message, string Title, string Sound, bool Icon, bool Log, bool Frame, string Id) deathHeadingPopup;
    private static (string Intro, string[] Labels) deathHeadingMenu;
    private static int deathHeadingRestores;

    private static void ObserveDeathHeading(string Message, string Title, string Sound, ConsoleLib.Console.Renderable AfterRender,
        bool LogMessage, bool ShowContextFrame, string PopupID)
    {
        deathHeadingPopup = (Message, Title, Sound, AfterRender != null, LogMessage, ShowContextFrame, PopupID);
    }

    private static bool ChooseDeathHeadingReload(string Intro, IReadOnlyList<string> Options, ref int __result)
    {
        deathHeadingMenu = (Intro, Options.ToArray());
        __result = Array.IndexOf(deathHeadingMenu.Labels, Strings._S("CheckpointSystem ReloadFromCheckpoint", "Reload from checkpoint"));
        Check(__result is 0 or 1, "The original restore choice was lost.");
        return false;
    }

    private static bool ObserveDeathHeadingRestore()
    {
        deathHeadingRestores++;
        return false;
    }

    private static void VerifyDeathPopupHeading(bool chinese, XRLGame game, string directory)
    {
        const string cause = "Controlled death body.";
        const string sound = "Sounds/UI/ui_notification_death";
        string heading = chinese ? "你死了。" : "You died.";
        var fixture = new Harmony("qud.zh.probe.checkpoint-heading");
        var prior = (game.StringGameState, Options.Bag, Options.AllowReallydie, Popup.Suppress, lastStepLogColor);
        var priorLog = stepOutput.ToArray();
        void Hook(Type host, string method, string prefix)
            => fixture.Patch(AccessTools.DeclaredMethod(host, method), prefix: new HarmonyMethod(EndingFixture(prefix)));
        try
        {
            Hook(typeof(Popup), nameof(Popup.ShowSpace), nameof(ObserveDeathHeading));
            Hook(typeof(Popup), nameof(Popup.PickOption), nameof(ChooseDeathHeadingReload));
            Hook(typeof(CheckpointingSystem), nameof(CheckpointingSystem.QueueRestore), nameof(ObserveDeathHeadingRestore));
            Options.Bag = new NameValueBag(null);
            Options.Bag.SetValue("Language", chinese ? "zh" : "en", false);
            Options.AllowReallydie = false;
            game.StringGameState = new Dictionary<string, string>();
            Popup.Suppress = true;
            using var rows = new StreamWriter(Path.Combine(directory, "harmony-checkpoint-heading-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (string route in new[] { "classic", "classic-illustrated", "checkpoint", "checkpoint-messages-first" })
            {
                bool checkpoint = route.StartsWith("checkpoint", StringComparison.Ordinal);
                bool illustrated = route == "classic-illustrated";
                bool messagesFirst = route == "checkpoint-messages-first";
                game.StringGameState["GameMode"] = checkpoint ? "Roleplay" : "Classic";
                Options.Bag.SetValue("OptionDefaultDeathToViewFinalMessages", messagesFirst ? "Yes" : "No", false);
                foreach (bool showHeading in new[] { true, false })
                {
                    deathHeadingPopup = default;
                    deathHeadingMenu = default;
                    deathHeadingRestores = 0;
                    stepOutput.Clear();
                    string title = illustrated ? (showHeading ? heading : "") : null;
                    string expected = (showHeading && !illustrated ? heading + "\n\n" : "") + cause;
                    bool restores = CheckpointingSystem.ShowDeathMessage(cause, illustrated ? "lased to death" : null, showHeading);
                    string log = stepOutput.Count == 0 ? null : stepOutput.Single().Message;
                    if (checkpoint)
                    {
                        string reload = Strings._S("CheckpointSystem ReloadFromCheckpoint", "Reload from checkpoint");
                        string messages = Strings._S("CheckpointSystem ViewFinalMessages", "View final messages");
                        Check(restores && deathHeadingRestores == 1 && deathHeadingPopup == default && log == null
                            && deathHeadingMenu.Intro == expected + "\n" && deathHeadingMenu.Labels.SequenceEqual(new[] {
                                messagesFirst ? messages : reload, messagesFirst ? reload : messages,
                                Strings._S("CheckpointSystem RetireCharacter", "Retire character"),
                                Strings._S("CheckpointSystem QuitToMainMenu", "Quit to main menu"),
                            }), "The original checkpoint heading or option order changed: " + deathHeadingMenu.Intro);
                    }
                    else
                        Check(!restores && deathHeadingRestores == 0 && deathHeadingMenu == default && log == expected
                            && deathHeadingPopup == (expected, title, sound, illustrated, true, !illustrated, "DeathMessage"),
                            "The original death heading did not reach the correct popup title or message log: " + deathHeadingPopup);
                    rows.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new
                    {
                        route, showHeading, restores, log, deathHeadingPopup.Title, deathHeadingPopup.Message, deathHeadingPopup.Sound,
                        deathHeadingPopup.Icon, frame = deathHeadingPopup.Frame, intro = deathHeadingMenu.Intro, menu = deathHeadingMenu.Labels,
                    }));
                }
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            (game.StringGameState, Options.Bag, Options.AllowReallydie, Popup.Suppress, lastStepLogColor) = prior;
            stepOutput.Clear();
            stepOutput.AddRange(priorLog);
            deathHeadingPopup = default;
            deathHeadingMenu = default;
            deathHeadingRestores = 0;
        }
        System.Console.WriteLine("Death heading: standalone original popup, illustrated title, native log and checkpoint choice order.");
    }

    private static bool SelectRetirement(IReadOnlyList<string> Options, ref int __result)
    {
        Check(Options.Count == 4 && Options[2] == Strings._S("CheckpointSystem RetireCharacter", "Retire character"),
            "Checkpoint retirement changed its original menu order.");
        retirementSelections++;
        __result = 2;
        return false;
    }

    private static bool ConfirmRetirement(string Message, string Default, string Sound, string RestrictChars,
        string WantsSpecificPrompt, int MaxLength, int MinLength, bool ReturnNullForEscape, bool EscapeNonMarkupFormatting, bool? AllowColorize,
        ref string __result)
    {
        typedEndingConfirmation = retirementSelections == 1 ? "Fixture wrong answer" : WantsSpecificPrompt;
        __result = ConfirmEnding(Message, Default, Sound, RestrictChars, WantsSpecificPrompt, MaxLength, MinLength,
            ReturnNullForEscape, EscapeNonMarkupFormatting, AllowColorize);
        return false;
    }

    private static IEnumerable<CodeInstruction> UseRetirementPlatform(IEnumerable<CodeInstruction> instructions)
        => instructions.MethodReplacer(AccessTools.DeclaredMethod(typeof(CapabilityManager), nameof(CapabilityManager.CurrentPlatformClassification)),
            EndingFixture(nameof(FixtureEndingPlatform)));

    private static void VerifyRetirementAndMenuLabels(bool chinese, XRLGame game)
    {
        var harmony = new Harmony("qud.zh.probe.checkpoint.retire");
        var prior = (game.StringGameState, Options.Bag, Options.AllowReallydie, endingQuestion, endingDefault, endingPlatform,
            typedEndingConfirmation, retirementSelections);
        void Hook(Type type, string original, string prefix)
            => harmony.Patch(AccessTools.DeclaredMethod(type, original), prefix: new HarmonyMethod(EndingFixture(prefix)));
        try
        {
            Hook(typeof(Popup), nameof(Popup.PickOption), nameof(SelectRetirement));
            Hook(typeof(Popup), nameof(Popup.AskString), nameof(ConfirmRetirement));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(CheckpointingSystem), nameof(CheckpointingSystem.ShowDeathMessage)),
                transpiler: new HarmonyMethod(EndingFixture(nameof(UseRetirementPlatform))) { priority = Priority.Last });
            game.StringGameState = new Dictionary<string, string> { ["Checkpointing"] = "Enabled" };
            Options.Bag = new NameValueBag(null);
            Options.Bag.SetValue("Language", chinese ? "zh" : "en", false);
            Options.AllowReallydie = false;
            string keyword = Strings._S("CheckpointingSystem RETIRE", "RETIRE");
            foreach (bool console in new[] { false, true })
            {
                endingPlatform = console ? CapabilityManager.PlatformClassification.Console : CapabilityManager.PlatformClassification.PC;
                Options.Bag.SetValue("OptionDefaultDeathToViewFinalMessages", console ? "Yes" : "No", false);
                retirementSelections = 0;
                Check(!CheckpointingSystem.ShowDeathMessage("Checkpoint fixture.") && retirementSelections == 2
                    && endingQuestion.Keyword == keyword && endingQuestion.Length == keyword.Length + 1 && !endingQuestion.Escape,
                    "Checkpoint retirement skipped the wrong response or changed its accepted token.");
                string prompt = chinese ? "输入「" + keyword + "」确认。" + StatusMark : "Type 'RETIRE' to confirm.";
                Check((!chinese || endingQuestion.Text.Contains("一旦退役")) && (console
                    ? !endingQuestion.Text.Contains(prompt) && endingDefault == null
                    : endingQuestion.Text.EndsWith(prompt, StringComparison.Ordinal) && endingDefault == ""),
                    "Checkpoint retirement used the wrong prompt for " + endingPlatform + ": " + endingQuestion.Text);
            }
        }
        finally
        {
            harmony.UnpatchAll(harmony.Id);
            (game.StringGameState, Options.Bag, Options.AllowReallydie, endingQuestion, endingDefault, endingPlatform,
                typedEndingConfirmation, retirementSelections) = prior;
        }

        var nav = AccessTools.DeclaredMethod(typeof(AchievementView), nameof(AchievementView.UpdateMenuBars));
        var label = AccessTools.DeclaredMethod(typeof(HallelujahJeff.QudZhWorkshopProbe.AchievementNavigationPromptPatch), "Label");
        var navCode = PatchProcessor.GetCurrentInstructions(nav);
        Check(navCode.Count(op => op.Calls(label)) == 1 && navCode.Count(op => op.LoadsConstant("NavigationXYAxis")) == 1
            && HallelujahJeff.QudZhWorkshopProbe.AchievementNavigationPromptPatch.Label("navigate") == (chinese ? "浏览" : "navigate"),
            "The achievement navigation label changed or detached from the stock command.");

        var managing = AccessTools.DeclaredMethod(typeof(SteamWorkshopUploaderView), nameof(SteamWorkshopUploaderView.SetModInfo));
        var managingLabel = AccessTools.DeclaredMethod(typeof(HallelujahJeff.QudZhWorkshopProbe.WorkshopManagingLabelPatch), "Label");
        const string id = "qud.zh.preview-246";
        Check(PatchProcessor.GetCurrentInstructions(managing).Count(op => op.Calls(managingLabel)) == 1
            && HallelujahJeff.QudZhWorkshopProbe.WorkshopManagingLabelPatch.Label("Managing - ", id)
                == (chinese ? "正在管理 " + id + StatusMark : "Managing - " + id),
            "The original Workshop uploader selection did not retain its mod ID.");

        const string menuContext = "ModToolkit menu item text";
        var toolkit = AccessTools.DeclaredMethod(typeof(ModToolkit), "RelocalizeStatics");
        var toolkitCode = PatchProcessor.GetCurrentInstructions(toolkit);
        var menuRows = new[] { ("Mod Manager", "模组管理器"), ("Workshop Uploader", "创意工坊上传器"), ("Map Editor", "地图编辑器"),
            ("Mod Wiki Website", "模组维基网站"), ("Blueprint Browser", "蓝图浏览器"), ("Open Save Folder", "打开存档文件夹"),
            ("Write Mods.csproj File", "写出 Mods.csproj 文件"), ("Histographicnomicon", "史图典籍"), ("Waveform Collapse Map Generator", "波形坍缩地图生成器") };
        Check(toolkitCode.Count(op => op.LoadsConstant(menuContext)) >= menuRows.Length
            && menuRows.All(row => toolkitCode.Any(op => op.LoadsConstant(row.Item1))
                && Strings._S(menuContext, row.Item1) == (chinese ? row.Item2 : row.Item1)),
            "A stock mod toolkit menu label is missing its translation.");
        System.Console.WriteLine("Retirement, achievements, and Workshop labels: original token and retry, menu ID, preserved mod ID, and nine stock toolkit labels.");
    }

    private static readonly List<(string Kind, string Text, float Progress)> workshopNotices = new();

    private static bool CaptureWorkshopPopup(string text)
    {
        workshopNotices.Add(("popup", text, 0));
        return false;
    }

    private static bool CaptureWorkshopProgress(string Text, float Progress)
    {
        workshopNotices.Add(("progress", Text, Progress));
        return false;
    }

    private static bool CaptureWorkshopShowProgress(string Text) => CaptureWorkshopProgress(Text, 0);

    private static bool CaptureWorkshopClear()
    {
        workshopNotices.Add(("clear", "", 0));
        return false;
    }

    private static bool CaptureWorkshopSave(ModInfo __instance)
    {
        workshopNotices.Add(("saved", __instance.WorkshopInfo.WorkshopId.ToString(), 0));
        return false;
    }

    private static bool CaptureSelectedWorkshopMod(ModInfo info)
    {
        workshopNotices.Add(("selected", info.ID, 0));
        return false;
    }

    private static void VerifyWorkshopUploaderDisplays(bool chinese, string catalog)
    {
        var text = typeof(HallelujahJeff.QudZhWorkshopProbe.WorkshopUploaderText);
        var rows = XElement.Load(catalog).Elements("string").Where(node => (string)node.Attribute("Context")
                == HallelujahJeff.QudZhWorkshopProbe.WorkshopUploaderText.Scope)
            .ToDictionary(node => (string)node.Attribute("ID"), node => (string)node.Attribute("Value"));
        Check(rows.Count == 21 && rows.Values.All(value => value.EndsWith(StatusMark, StringComparison.Ordinal)),
            "Incomplete Workshop uploader strings.");
        string Expected(string key) => chinese ? rows[key] : key;
        string Frame(string key, string arg, string value, string raw) => chinese ? rows[key].Replace("=" + arg + "=", value) : raw + value;
        void CheckNotices(params (string Kind, string Text, float Progress)[] expected)
        {
            Check(workshopNotices.SequenceEqual(expected), "Unexpected Workshop display order, text or data: " + string.Join(" / ", workshopNotices));
            workshopNotices.Clear();
        }
        var uploader = typeof(SteamWorkshopUploaderView);
        var created = AccessTools.DeclaredMethod(uploader, "OnItemCreated");
        var submitted = AccessTools.DeclaredMethod(uploader, "OnItemSubmitted");
        var fixture = new Harmony("qud.zh.probe.workshop.display");
        void Hook(Type owner, string method, string handler)
            => fixture.Patch(AccessTools.DeclaredMethod(owner, method),
                prefix: new HarmonyMethod(EndingFixture(handler)) { priority = Priority.Last });
        try
        {
            Hook(uploader, nameof(SteamWorkshopUploaderView.Popup), nameof(CaptureWorkshopPopup));
            Hook(uploader, nameof(SteamWorkshopUploaderView.ShowProgress), nameof(CaptureWorkshopShowProgress));
            Hook(uploader, nameof(SteamWorkshopUploaderView.SetProgress), nameof(CaptureWorkshopProgress));
            Hook(uploader, nameof(SteamWorkshopUploaderView.ClearProgress), nameof(CaptureWorkshopClear));
            Hook(uploader, nameof(SteamWorkshopUploaderView.SetModInfo), nameof(CaptureSelectedWorkshopMod));
            Hook(typeof(ModInfo), nameof(ModInfo.SaveWorkshopInfo), nameof(CaptureWorkshopSave));
            var view = Blank<SteamWorkshopUploaderView>();
            var mod = Blank<ModInfo>();
            mod.ID = "qud.zh.preview.fixture";
            AccessTools.DeclaredField(uploader, "currentMod").SetValue(view, mod);
            const ulong id = 9_876_543_210_987_654_321;
            void Create(EResult result, bool ioFailure = false) => created.Invoke(view, new object[] {
                new CreateItemResult_t { m_eResult = result, m_nPublishedFileId = new PublishedFileId_t(id) }, ioFailure });
            void Submit(EResult result, bool ioFailure = false) => submitted.Invoke(view, new object[] {
                new SubmitItemUpdateResult_t { m_eResult = result }, ioFailure });

            var clear = ("clear", "", 0f);
            Create(EResult.k_EResultOK, ioFailure: true);
            CheckNotices(clear, ("popup", Expected("Error: I/O Failure!"), 0));
            foreach (var (result, message) in new[] {
                (EResult.k_EResultInsufficientPrivilege, "Error: Unfortunately, you're banned by the community from uploading to the workshop! Bummer."),
                (EResult.k_EResultTimeout, "Error: Timeout"), (EResult.k_EResultNotLoggedOn, "Error: You're not logged into Steam!"),
            })
            {
                Create(result);
                CheckNotices(clear, ("progress", Expected("Upload failed"), 100), ("popup", Expected(message), 0));
                Check(mod.WorkshopInfo == null, "A failed Workshop result initialized publication metadata.");
            }
            Create(EResult.k_EResultOK);
            CheckNotices(clear, ("progress", Expected("Upload complete!"), 100),
                ("popup", Frame("Published", "id", id.ToString(), "Item creation successful! Published Item ID: "), 0),
                ("saved", id.ToString(), 0), ("selected", mod.ID, 0));
            Check(mod.WorkshopInfo.WorkshopId == id, "Workshop publication changed the original 64-bit file ID.");
            Submit(EResult.k_EResultOK, ioFailure: true);
            CheckNotices(("popup", Expected("Error: I/O Failure! :("), 0));
            Submit(EResult.k_EResultOK);
            CheckNotices(("popup", Expected("SUCCESS! Item submitted!"), 0), clear);
            foreach (var result in new[] { EResult.k_EResultFail, (EResult)97531 })
            {
                Submit(result);
                CheckNotices(("popup", Frame("UnknownResult", "result", result.ToString(), "Unknown result: "), 0));
            }
            view.Popup("Unmapped exception fixture");
            CheckNotices(("popup", "Unmapped exception fixture", 0));

            var update = PatchProcessor.GetCurrentInstructions(AccessTools.DeclaredMethod(uploader, nameof(SteamWorkshopUploaderView.Update)));
            var progress = AccessTools.DeclaredMethod(uploader, nameof(SteamWorkshopUploaderView.SetProgress));
            Check(update.Count(op => op.Calls(progress)) == 6, "The stock Workshop progress branches changed.");
            foreach (string key in new[] { "Committing changes...", "Item invalid ... dunno why! :(", "Uploading preview image...",
                "Uploading content...", "Preparing configuration...", "Preparing content..." })
            {
                Check(update.Any(op => op.LoadsConstant(key)), "Missing stock Workshop progress branch: " + key);
                view.SetProgress(key, 0.375f);
                CheckNotices(("progress", Expected(key), 0.375f));
            }
            var submitCurrent = PatchProcessor.GetCurrentInstructions(AccessTools.DeclaredMethod(uploader, "SubmitCurrentMod"));
            var showProgress = AccessTools.DeclaredMethod(uploader, nameof(SteamWorkshopUploaderView.ShowProgress));
            foreach (string key in new[] { "Submitting update... Please wait.", "Copying files for deployment...",
                "Requesting a new Steam Workshop item... Please wait." })
            {
                view.ShowProgress(key);
                CheckNotices(("progress", Expected(key), 0));
            }
            foreach (string key in new[] { "Submitting update... Please wait.", "Copying files for deployment..." })
                Check(Enumerable.Range(0, submitCurrent.Count - 1).Count(i => submitCurrent[i].LoadsConstant(key)
                    && submitCurrent[i + 1].Calls(showProgress)) == 1, "Missing original submit progress binding: " + key);
            Console.WriteLine("Workshop submission archive: both original branches reach shared progress translation.");
            var command = PatchProcessor.GetCurrentInstructions(AccessTools.DeclaredMethod(uploader, nameof(SteamWorkshopUploaderView.OnCommand)));
            int title = command.FindIndex(op => op.LoadsConstant("Select Workshop Image"));
            Check(title >= 0 && command[title + 1].Calls(AccessTools.DeclaredMethod(text, "Literal"))
                && HallelujahJeff.QudZhWorkshopProbe.WorkshopUploaderText.Literal("Select Workshop Image") == Expected("Select Workshop Image"),
                "The localized image-picker title did not bind its original entry.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            workshopNotices.Clear();
        }
        System.Console.WriteLine("Workshop uploader: native create and submit callbacks, 64-bit ID, error order, nine progress labels and file picker title.");
    }

    private static string mapEditorCaption;

    private static UnityEngine.GameObject HeadlessMapEditorChild(MapEditorView view, string path) => null;
    private static UnityEngine.UI.Text HeadlessMapEditorText(UnityEngine.GameObject child) => null;
    private static void CaptureMapEditorText(UnityEngine.UI.Text control, string text) => mapEditorCaption = text;

    private static IEnumerable<CodeInstruction> CaptureMapEditorLabels(IEnumerable<CodeInstruction> instructions)
    {
        var setText = AccessTools.PropertySetter(typeof(UnityEngine.UI.Text), "text");
        foreach (var op in instructions)
        {
            if (op.operand is MethodInfo call && call.Name == "FindChild" && call.ReturnType == typeof(UnityEngine.GameObject))
            {
                op.opcode = OpCodes.Call;
                op.operand = EndingFixture(nameof(HeadlessMapEditorChild));
            }
            else if (op.operand is MethodInfo component && component.Name == "GetComponent" && component.ReturnType == typeof(UnityEngine.UI.Text))
            {
                op.opcode = OpCodes.Call;
                op.operand = EndingFixture(nameof(HeadlessMapEditorText));
            }
            else if (op.Calls(setText))
            {
                op.opcode = OpCodes.Call;
                op.operand = EndingFixture(nameof(CaptureMapEditorText));
            }
            yield return op;
        }
    }

    private static void VerifyMapEditorDisplays(bool chinese, string catalog)
    {
        var editor = Blank<MapEditorView>();
        var view = typeof(MapEditorView);
        var label = typeof(HallelujahJeff.QudZhWorkshopProbe.MapEditorText);
        string Fixed(string raw) => HallelujahJeff.QudZhWorkshopProbe.MapEditorText.Label(raw);
        string Expected(string en, string zh) => chinese ? zh + StatusMark : en;
        var hover = AccessTools.DeclaredMethod(view, nameof(MapEditorView.UpdateHoverXY));
        var selection = AccessTools.DeclaredMethod(view, nameof(MapEditorView.UpdateSelectedXY));
        var fixture = new Harmony("qud.zh.probe.map.editor");
        try
        {
            foreach (var method in new[] { hover, selection })
                fixture.Patch(method, transpiler: new HarmonyMethod(EndingFixture(nameof(CaptureMapEditorLabels))) { priority = Priority.Last });
            editor.Brush = new MapFileRegion(1, 1);
            Check(editor.GetBrushText() == (chinese ? "0 个对象" : "0 objects"), "An empty original brush changed its count.");
            const string id = "MapEditor Custom Blueprint";
            editor.Brush.GetOrCreateCellAt(0, 0).Objects.Add(new MapFileObjectBlueprint(id));
            Check(editor.GetBrushText() == id, "A single blueprint ID was translated or altered.");
            editor.Brush.GetOrCreateCellAt(0, 0).Objects.Add(new MapFileObjectBlueprint("Other Item"));
            Check(editor.GetBrushText() == (chinese ? "2 个对象" : "2 objects"), "The native single-cell brush lost its object count.");
            editor.UpdateHoverXY(-3, 42);
            Check(mapEditorCaption == Expected("Mouse Position: -3, 42", "鼠标位置：-3，42"),
                "Wrong stock hover coordinates: " + mapEditorCaption);
            editor.Brush = new MapFileRegion(2, 3);
            editor.Brush.GetOrCreateCellAt(0, 0).Objects.Add(new MapFileObjectBlueprint(id));
            string brush = editor.GetBrushText();
            Check(brush == (chinese ? "2×3 格，1 个对象" : "2x3 brush, 1 objects")
                && string.Format(Fixed("Brush: {0}"), brush) == Expected("Brush: 2x3 brush, 1 objects", "画笔：2×3 格，1 个对象"),
                "Wrong native rectangular brush count or full brush caption: " + brush);
            foreach (var (hasRegion, rect, en, zh) in new[] {
                (false, UnityEngine.Rect.zero, "Selected Cell: none", "未选中格子"),
                (true, new UnityEngine.Rect(3, 7, 0, 0), "Selected Cell: 3, 7", "选中格：3，7"),
                (true, new UnityEngine.Rect(3, 5, 7, 11), "Selected Cell: 3, 5 - 10, 16", "选中范围：（3，5）至（10，16）"),
            })
            {
                (editor.HasSelectedRegion, editor.SelectedRegion) = (hasRegion, rect);
                editor.UpdateSelectedXY();
                Check(mapEditorCaption == Expected(en, zh) && editor.HasSelectedRegion == hasRegion && editor.SelectedRegion.Equals(rect),
                    "Wrong original map selection label or state: " + mapEditorCaption);
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            mapEditorCaption = null;
        }

        var getLabel = AccessTools.DeclaredMethod(label, "Label");
        foreach (var (method, key, expected) in new[] {
            (AccessTools.DeclaredMethod(view, nameof(MapEditorView.SetBrush)), "Brush: {0}", "画笔：{0}"),
            (AccessTools.DeclaredMethod(view, nameof(MapEditorView.UpdateTitle)), "Map Editor", "地图编辑器"),
            (AccessTools.EnumeratorMoveNext(AccessTools.DeclaredMethod(view, "_ReloadBlueprints")),
                "Reloading ObjectBlueprints.xml\nMay take a few seconds...", "正在重新加载 ObjectBlueprints.xml……\n可能需要几秒。"),
            (AccessTools.EnumeratorMoveNext(AccessTools.DeclaredMethod(view, "_ReloadBlueprints")), "Working...", "处理中……"),
        })
        {
            var code = PatchProcessor.GetCurrentInstructions(method);
            int site = code.FindIndex(op => op.LoadsConstant(key));
            Check(site >= 0 && code[site + 1].Calls(getLabel) && Fixed(key) == Expected(key, expected),
                "Map editor did not bind the original caption: " + key);
        }
        foreach (var (method, key, expected, sink) in new[] {
            (nameof(MapEditorView.NewButton), "Create a new map?", "要新建地图吗？", "show"),
            (nameof(MapEditorView.SaveCallback), "Map saved!", "地图已保存。", "notify"),
            (nameof(MapEditorView.SetPartForContext), "New part:", "新部件", "getString"),
            (nameof(MapEditorView.RemovePropertyForContext), "No properties defined.", "尚未定义任何属性。", "info"),
            (nameof(MapEditorView.RemovePropertyForContext), "Choose a property to remove", "选择要移除的属性", "getChoice"),
        })
        {
            var code = PatchProcessor.GetCurrentInstructions(AccessTools.DeclaredMethod(view, method));
            int site = code.FindIndex(op => op.LoadsConstant(key));
            Check(site >= 0 && code[site + 1].Calls(getLabel) && Fixed(key) == Expected(key, expected)
                && code.Skip(site + 2).Take(30).Any(op => op.operand is MethodInfo call && call.Name == sink),
                "The map editor archive caption did not reach its original dialog: " + key);
        }
        System.Console.WriteLine("Map editor archived dialogs: five original confirmation, notification and input captions.");
        foreach (var (method, key, expected, sink) in new[] {
            (nameof(MapEditorView.Exit), "Are you sure you want to go back and lose any unsaved changes?", "要返回并放弃未保存的更改吗？", "show"),
            ("LoadCallback", "Map loaded!", "地图已加载。", "notify"),
            (nameof(MapEditorView.AddPropertyForContext), "Define property name and value", "设置属性名和值", "getPair"),
            (nameof(MapEditorView.SetOwnerInRegion), "New owner:", "新所有者", "getString"),
        })
        {
            var code = PatchProcessor.GetCurrentInstructions(AccessTools.DeclaredMethod(view, method));
            int site = code.FindIndex(op => op.LoadsConstant(key));
            Check(site >= 0 && code[site + 1].Calls(getLabel) && Fixed(key) == Expected(key, expected)
                && code.Skip(site + 2).Take(30).Any(op => op.operand is MethodInfo call && call.Name == sink),
                "The map editor caption lost its original exit, load or input dialog: " + key);
        }
        System.Console.WriteLine("Map editor archived captions: exit confirmation, load notice, property pair and region owner.");
        var dialog = AccessTools.DeclaredMethod(typeof(MessageDialog), nameof(MessageDialog.show));
        var buttonLabel = AccessTools.DeclaredMethod(label, "Button");
        var add = AccessTools.DeclaredMethod(typeof(MessageDialog), nameof(MessageDialog.addButton));
        var show = PatchProcessor.GetCurrentInstructions(dialog);
        foreach (var (raw, translation) in new[] { ("Ok", "确定"), ("Cancel", "取消"), ("Yes", "是"), ("No", "否"),
            ("Abort", "中止"), ("Retry", "重试"), ("Ignore", "忽略") })
        {
            int site = show.FindIndex(op => op.LoadsConstant(raw));
            Check(site >= 0 && show[site + 1].Calls(buttonLabel) && show[site + 3].Calls(add)
                && HallelujahJeff.QudZhWorkshopProbe.MapEditorText.Button(raw) == Expected(raw, translation),
                "Wrong default dialog button label or original result binding: " + raw);
        }
        Check(!PatchProcessor.GetCurrentInstructions(add).Any(op => op.Calls(buttonLabel))
            && HallelujahJeff.QudZhWorkshopProbe.MapEditorText.Button("Custom button") == "Custom button",
            "A custom dialog button was altered.");

        var captions = typeof(HallelujahJeff.QudZhWorkshopProbe.MapEditorMenuPatch);
        var itemCaption = AccessTools.DeclaredMethod(captions, "ItemCaption");
        var barCaption = AccessTools.DeclaredMethod(captions, "BarCaption");
        var enter = PatchProcessor.GetCurrentInstructions(AccessTools.DeclaredMethod(view, nameof(MapEditorView.OnEnter)));
        var recent = PatchProcessor.GetCurrentInstructions(AccessTools.DeclaredMethod(view, nameof(MapEditorView.UpdateRecent)));
        Check(enter.Count(op => op.Calls(itemCaption)) == 19 && enter.Count(op => op.Calls(barCaption)) == 5
            && recent.Count(op => op.Calls(itemCaption)) == 2, "Map editor menu captions lost their original item sites.");
        var menuRows = XElement.Load(catalog).Elements("string").Where(row => (string)row.Attribute("Context")
            == HallelujahJeff.QudZhWorkshopProbe.MapEditorText.Menus).ToArray();
        Check(menuRows.Length == 25 && menuRows.All(row => HallelujahJeff.QudZhWorkshopProbe.MapEditorText.MenuLabel((string)row.Attribute("ID"))
                == (string)row.Attribute(chinese ? "Value" : "ID")),
            "A map editor menu caption is missing.");
        System.Console.WriteLine("Map editor: original brushes, coordinate and selection cases, title, reload statuses, 25 menu labels and seven default dialog buttons.");

        foreach (var (method, key, expected, sink, defaults) in new[] {
            (nameof(MapEditorView.SaveAs), "Save Map As", "地图另存为", "show", new[] { "*.rpm" }),
            (nameof(MapEditorView.SetMapID), "Define map ID", "设置地图 ID", "getString", Array.Empty<string>()),
            (nameof(MapEditorView.AddIntPropertyForContext), "Define property name and value", "设置属性名和值", "getPair", new[] { "[Name]", "1" }),
        })
        {
            var source = AccessTools.DeclaredMethod(view, method);
            var original = PatchProcessor.GetOriginalInstructions(source);
            var code = PatchProcessor.GetCurrentInstructions(source);
            int site = code.FindIndex(op => op.LoadsConstant(key));
            Check(site >= 0 && code[site + 1].Calls(getLabel) && Fixed(key) == Expected(key, expected),
                "The map editor input lost its original caption or original language fallback: " + key);

            int originalStart = original.FindIndex(op => op.LoadsConstant(key)) + 1;
            int originalEnd = original.FindIndex(op => op.operand is MethodInfo call && call.Name == sink);
            int count = originalEnd - originalStart + 1;
            var nativeArgs = original.Skip(originalStart).Take(count);
            var currentArgs = code.Skip(site + 2).Take(count);
            Check(count > 0 && defaults.All(value => nativeArgs.Any(op => op.LoadsConstant(value)))
                && nativeArgs.Zip(currentArgs, (left, right) => left.opcode == right.opcode && Equals(left.operand, right.operand))
                    .Count(same => same) == count,
                "A map editor input changed the original dialog arguments: " + key);
        }
        System.Console.WriteLine("Map editor inputs: original save mask, map ID and integer property prompts with unchanged dialog arguments.");
    }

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

    private static readonly List<string> ascentMessages = new List<string>();
    private static DialogResult ascentAnswer;
    private static DialogResult ascentDefault;
    private static int ascentTurns;
    private static int ascentQueries;
    private static int ascentNotifications;
    private static bool permitAscent;

    private static DialogResult CaptureAscentQuestion(string text, string sound, bool escape, DialogResult defaultValue,
        Action<DialogResult> callback)
    {
        Check(sound == "Sounds/UI/ui_notification" && escape && callback == null, "The original ascent dialog options changed.");
        ascentMessages.Add(text);
        ascentDefault = defaultValue;
        return ascentAnswer;
    }

    private static void CaptureAscentMessage(string text, string title, string sound, bool copy, bool capitalize,
        bool dim, bool log, Genkit.Location2D location) => ascentMessages.Add(text);

    private static bool CaptureAscentFailure(GameObject obj, string text)
    {
        if (obj.IsPlayer())
            ascentMessages.Add(text);
        return false;
    }

    private static void CaptureAscentPass(GameObject obj)
    {
        Check(obj.IsPlayer(), "The ascent wait passed a turn for a non-player.");
        ascentTurns++;
    }

    private static bool CaptureAscentQuery(GameObject obj, string query, GameObject subject, GameObject source, int level, bool result)
    {
        Check(query == "AscendQueryGolem" && subject.IsPlayer() && source == null && level == 0 && result,
            "The original cable query changed its arguments.");
        ascentQueries++;
        return permitAscent;
    }

    private static void CaptureAscentNotify(GameObject obj, string note, GameObject subject, GameObject source, int level)
    {
        Check(note == "AscendNotifyGolem" && subject.IsPlayer() && source == null && level == 0,
            "The original cable notification changed its arguments.");
        ascentNotifications++;
    }

    private static bool CaptureAscentConversation(ConversationScript script, bool silent, bool? mental, IEvent parent)
    {
        Check(silent && mental == null && parent == null, "Barathrum's conversation changed its launch settings.");
        return true;
    }

    private static IEnumerable<CodeInstruction> CaptureAscentOutputs(IEnumerable<CodeInstruction> instructions)
    {
        var endpoint = new Dictionary<MethodInfo, MethodInfo> {
            [AccessTools.Method(typeof(Popup), nameof(Popup.ShowYesNo))] = EndingFixture(nameof(CaptureAscentQuestion)),
            [AccessTools.Method(typeof(Popup), nameof(Popup.Show))] = EndingFixture(nameof(CaptureAscentMessage)),
            [AccessTools.Method(typeof(Extensions), nameof(Extensions.ShowFailure))] = EndingFixture(nameof(CaptureAscentFailure)),
            [AccessTools.Method(typeof(GameObject), nameof(GameObject.PassTurn))] = EndingFixture(nameof(CaptureAscentPass)),
            [AccessTools.Method(typeof(Popup), nameof(Popup.AskString))] = EndingFixture(nameof(ConfirmEnding)),
            [AccessTools.Method(typeof(GenericQueryEvent), nameof(GenericQueryEvent.Check))] = EndingFixture(nameof(CaptureAscentQuery)),
            [AccessTools.Method(typeof(GenericNotifyEvent), nameof(GenericNotifyEvent.Send))] = EndingFixture(nameof(CaptureAscentNotify)),
            [AccessTools.Method(typeof(EndGame), nameof(EndGame.Start), Type.EmptyTypes)] = EndingFixture(nameof(QueueEnding)),
            [AccessTools.Method(typeof(ConversationScript), nameof(ConversationScript.AttemptConversation),
                new[] { typeof(bool), typeof(bool?), typeof(IEvent) })] = EndingFixture(nameof(CaptureAscentConversation)),
        };
        foreach (var op in instructions)
        {
            if (op.operand is MethodInfo method && endpoint.TryGetValue(method, out var replacement))
            {
                op.opcode = OpCodes.Call;
                op.operand = replacement;
            }
            yield return op;
        }
    }

    private static void VerifyAscensionDisplays(bool chinese, XRLCore core)
    {
        var fixture = new Harmony("qud.zh.probe.ascension");
        MethodInfo Handler(Type type) => AccessTools.DeclaredMethod(typeof(AscensionSystem), nameof(AscensionSystem.HandleEvent), new[] { type });
        var targets = new[] { Handler(typeof(AfterConversationEvent)), Handler(typeof(GenericQueryEvent)), Handler(typeof(EndTurnEvent)),
            Handler(typeof(EnteringZoneEvent)), Handler(typeof(BeforePilotChangeEvent)),
            AccessTools.Method(typeof(AscensionSystem), nameof(AscensionSystem.BarathrumStartConversation)),
            AccessTools.Method(typeof(AscensionCable), nameof(AscensionCable.TryAscend)),
            AccessTools.Method(typeof(AscensionCable), nameof(AscensionCable.TryDescend)) };
        GameObject Obj(string blueprint, string name)
        {
            var obj = new GameObject { GenderName = "neuter", PronounSetName = "", Render = new Render { DisplayName = name } };
            GC.SuppressFinalize(obj);
            obj.SetBlueprint(new GameObjectBlueprint { Name = blueprint, Tags = new Dictionary<string, string>() });
            obj.Physics = new Physics { ParentObject = obj };
            return obj;
        }
        void Message(string zh, string en)
        {
            Check(ascentMessages.SequenceEqual(new[] { chinese ? zh + StatusMark : en }),
                "Unexpected ascension display: " + string.Join(" / ", ascentMessages));
            ascentMessages.Clear();
        }
        void Quiet() => Check(ascentMessages.Count == 0, "An inactive ascension branch showed a message.");

        var game = core.Game;
        var prior = (game.Player._Body, game.ZoneManager, game.StringGameState, game.IntGameState, game.BooleanGameState,
            game.Quests, game.FinishedQuests, game.TimeTicks, game.Turns, core.PlayerWalking, AutoAct.Count, AutoAct.Digging);
        try
        {
            foreach (var target in targets)
                fixture.Patch(target, transpiler: new HarmonyMethod(EndingFixture(nameof(CaptureAscentOutputs))) { priority = Priority.Last });
            var golem = Obj("golem probe", "fixture golem");
            golem.GetBlueprint().Tags["Golem"] = "";
            var zone = new InteriorZone(2, 1);
            var exterior = new Zone(1, 1);
            var occupant = Obj("Barathrum", chinese ? "{{W|巴拉瑟姆}}" : "{{W|Barathrum}}");
            occupant.SetIntProperty("ProperNoun", 1);
            golem.Physics._CurrentCell = zone.GetCell(0, 0);
            occupant.Physics._CurrentCell = zone.GetCell(1, 0);
            var interior = golem.AddPart(new Interior(), DoRegistration: false);
            AccessTools.Field(typeof(Interior), "_Zone").SetValue(interior, zone);
            golem.AddPart(new Vehicle { ParentObject = golem }, DoRegistration: false);
            game.Player._Body = golem;
            game.ZoneManager = new ZoneManager { ActiveZone = zone };
            game.StringGameState = new Dictionary<string, string>();
            game.IntGameState = new Dictionary<string, int>();
            game.BooleanGameState = new Dictionary<string, bool>();
            game.Quests = new XRL.Collections.StringMap<Quest>();
            game.FinishedQuests = new XRL.Collections.StringMap<Quest>();
            core.PlayerWalking = "";
            game.TimeTicks = 110;
            game.Turns = 50;
            ascentMessages.Clear();
            ascentTurns = ascentQueries = ascentNotifications = endingQueued = 0;
            var system = new AscensionSystem { Stage = 2, ArrivalTime = 600 };
            var talk = new AfterConversationEvent { Conversation = new Conversation() };
            system.HandleEvent(talk);
            Quiet();
            talk.Conversation["WaitArrive"] = true;
            ascentAnswer = DialogResult.Cancel;
            system.HandleEvent(talk);
            const string wait = "Do you want to wait until the ascent is done?";
            const string zhWait = "要等到魔像升空结束吗？";
            Message("驾驶舱里渐渐安静下来。\n\n" + zhWait, "The control pit dissolves to silence.\n\n" + wait);
            Check(ascentDefault == DialogResult.Cancel && core.PlayerWalking == "" && ascentTurns == 0,
                "Canceling the conversation wait changed the turn or autowait.");
            talk.Conversation.State.Clear();
            for (int i = 1; i <= 4; i++)
                game.BooleanGameState["WaitArrivePartial" + i] = true;
            system.HandleEvent(talk);
            Message("驾驶舱里渐渐安静下来。\n\n" + zhWait, "The control pit dissolves to silence.\n\n" + wait);
            game.BooleanGameState["ReadTornSheet"] = true;
            system.HandleEvent(talk);
            Quiet();
            game.IntGameState["StarfreightAskWait"] = 1;
            game.TimeTicks--;
            system.HandleEvent(new EndTurnEvent());
            Quiet();
            Check(game.HasIntGameState("StarfreightAskWait"), "The wait was cleared before the time threshold.");
            game.TimeTicks++;
            ascentAnswer = DialogResult.Yes;
            system.HandleEvent(new EndTurnEvent());
            Message(zhWait, wait);
            Check(ascentDefault == DialogResult.Cancel && !game.HasIntGameState("StarfreightAskWait")
                && core.PlayerWalking == ":541" && ascentTurns == 1 && system.Stage == 2, "Accepting the wait changed its stock timing.");
            system.HandleEvent(new EndTurnEvent());
            Quiet();

            foreach (var answer in new[] { DialogResult.Cancel, DialogResult.Yes })
            {
                var query = new GenericQueryEvent { Query = AscensionCable.ASCEND_QUERY, Subject = golem, Result = true };
                ascentAnswer = answer;
                bool accept = answer == DialogResult.Yes;
                Check(system.HandleEvent(query) == accept && query.Result == accept && ascentDefault == DialogResult.No,
                    "The missing-companion prompt changed the golem permission.");
                Message("巴拉瑟姆还没进魔像。仍要升空吗？", "Barathrum is not in the golem. Ascend anyway?");
            }
            zone.GetCell(1, 0).Objects.Add(occupant);
            var present = new GenericQueryEvent { Query = AscensionCable.ASCEND_QUERY, Subject = golem, Result = true };
            Check(system.HandleEvent(present) && present.Result, "The present companion blocked ascent.");
            Quiet();

            var exit = new EnteringZoneEvent { Object = golem, Origin = zone.GetCell(0, 0), Cell = exterior.GetCell(0, 0) };
            Check(!system.HandleEvent(exit), "Leaving was permitted in mid-ascent.");
            Message("魔像正在升空，你现在无法离开。", "You can't leave the golem while it is ascending.");
            exit.System = true;
            Check(system.HandleEvent(exit), "A system transfer was blocked.");
            Quiet();
            Check(!system.HandleEvent(new BeforePilotChangeEvent { NewPilot = golem, Vehicle = golem }), "Piloting was permitted mid-ascent.");
            Message("魔像正在升空，你现在无法接手驾驶。", "You can't pilot the golem while it is ascending.");
            Check(system.HandleEvent(new BeforePilotChangeEvent { NewPilot = occupant, Vehicle = golem }), "A non-player pilot was blocked.");
            Quiet();

            occupant.AddPart(new ConversationScript { ParentObject = occupant }, DoRegistration: false);
            occupant.AddPart(new Brain { ParentObject = occupant }, DoRegistration: false);
            occupant.AddPart(new PriorityChat { ParentObject = occupant }, DoRegistration: false);
            var shuttle = occupant.AddPart(new AIBarathrumShuttle { ParentObject = occupant }, DoRegistration: false);
            string englishParty = occupant.Does("have") + " left your party.";
            system.BarathrumStartConversation(occupant);
            Message("{{W|巴拉瑟姆}}离开了你的队伍。", englishParty);
            Check(shuttle.Stage == 0 && !occupant.HasPart<PriorityChat>() && occupant.Brain.Goals.Count == 1,
                "The departure popup changed the original shuttle handoff.");

            string cableName = chinese ? "石墨烯带" : "graphene ribbon";
            var cable = new AscensionCable { ParentObject = Obj("Spindle Ribbon", cableName) };
            foreach (var (location, command, label) in new[] { ("JoppaWorld", "AscendCable", chinese ? "上行" : "ascend"),
                ("NorthSheva", "DescendCable", chinese ? "下行" : "descend") })
            {
                var site = new Zone(1, 1) { ZoneWorld = location };
                cable.ParentObject.Physics._CurrentCell = site.GetCell(0, 0);
                var menu = new GetInventoryActionsEvent { Actor = golem, Object = cable.ParentObject };
                cable.HandleEvent(menu);
                var item = menu.Actions[command];
                Check(item.Command == command && item.Display == label && item.Key == 'a',
                    "The existing cable action XML lost its label, key or command: " + command);
            }
            var cableCaption = new VisiblePartNameFixture { ParentObject = cable.ParentObject, Display = "改装石墨烯带〔本轮〕" };
            cable.ParentObject.AddPart(cableCaption, DoRegistration: false);
            string englishCable = cable.ParentObject.t(int.MaxValue, null, null, AsIfKnown: false, Single: false,
                NoConfusion: false, NoColor: false, Stripped: true);
            golem.GetBlueprint().Tags.Remove("Golem");
            Check(!cable.TryAscend(golem), "A non-golem could ascend.");
            Message("你无法沿改装石墨烯带向上攀爬。", "You don't have the capacity to ascend " + englishCable + ".");
            Check(!cable.TryDescend(golem), "A non-golem could descend.");
            Message("你无法沿改装石墨烯带向下攀爬。", "You don't have the capacity to descend " + englishCable + ".");
            golem.GetBlueprint().Tags["Golem"] = "";
            Check(!cable.TryAscend(golem), "The cable skipped the prerequisite quest.");
            Message("现在沿改装石墨烯带向上攀爬不安全。", "You can't safely ascend " + englishCable + " right now.");
            Check(!cable.TryDescend(golem), "The cable skipped the ark prerequisite.");
            Message("现在沿改装石墨烯带向下攀爬不安全。", "You can't safely descend " + englishCable + " right now.");
            cable.ParentObject.RemovePart(cableCaption);
            Console.WriteLine("Archived cable failures: four stock checks, visible unmarked cable and English fallback.");
            game.Quests["We Are Starfreight"] = new Quest { ID = "We Are Starfreight" };
            game.FinishedQuests["Reclamation"] = new Quest { ID = "Reclamation" };
            game.StringGameState["EndExtra"] = "OpenArk";
            foreach (bool descending in new[] { false, true })
            {
                string token = descending ? "RETURN" : "ASCEND";
                string prompt = descending
                    ? (chinese ? "确定要返回卡德吗？\n\n输入「RETURN」确认。" : "Are you sure you want to return to Qud? \n\nType 'RETURN' to confirm.")
                    : (chinese ? "确定要攀登纺锤吗？你还不知道如何返回地面。\n\n输入「ASCEND」确认。"
                        : "Are you sure you want to ascend the Spindle? You know of no means to descend again.\n\nType 'ASCEND' to confirm.");
                bool Use() => descending ? cable.TryDescend(golem) : cable.TryAscend(golem);
                typedEndingConfirmation = descending ? "ASCEND" : "RETURN";
                Check(!Use() && (descending ? endingQueued == 0 : ascentQueries == 0), "A wrong cable keyword was accepted.");
                Check(endingQuestion == (prompt + (chinese ? StatusMark : ""), token, 6, false) && endingDefault == "",
                    "The cable changed its keyword, length or escape rules: " + endingQuestion);
                typedEndingConfirmation = token.ToLowerInvariant();
                if (!descending)
                {
                    permitAscent = false;
                    Check(!Use() && ascentQueries == 1 && ascentNotifications == 0, "A rejected ascent query triggered the next step.");
                    permitAscent = true;
                }
                Check(Use() && (descending ? endingQueued == 1 && game.GetStringGameState("EndType") == "Return"
                    : ascentQueries == 2 && ascentNotifications == 1), "The original cable action did not recognize the valid case-insensitive keyword.");
            }
            Quiet();
        }
        finally
        {
            foreach (var target in targets)
                fixture.Unpatch(target, HarmonyPatchType.Transpiler, fixture.Id);
            (game.Player._Body, game.ZoneManager, game.StringGameState, game.IntGameState, game.BooleanGameState,
                game.Quests, game.FinishedQuests, game.TimeTicks, game.Turns, core.PlayerWalking, AutoAct.Count, AutoAct.Digging) = prior;
        }
        Console.WriteLine("Stock ascent: wait timing, exit and pilot guards, companion handoff, cable prerequisites, typed confirmation and transitions passed.");
    }

    private static void VerifyThinWorldSceneText(bool chinese)
    {
        const string journalScope = "QudL10n.QuestJournal.ThinWorld";
        const string consoleScope = "QudL10n.Results.ThinWorldConsole";
        var translate = AccessTools.DeclaredMethod(typeof(HallelujahJeff.QudZhWorkshopProbe.BrightsheolDisplayPatch), "Translate");
        var journal = AccessTools.Method(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment));
        var addLine = AccessTools.Method(typeof(List<string>), nameof(List<string>.Add));
        string Read(List<CodeInstruction> code, string raw, string scope, MethodInfo receiver, int offset)
        {
            int[] sites = Enumerable.Range(0, code.Count - offset)
                .Where(i => code[i].LoadsConstant(raw) && code[i + 1].LoadsConstant(scope) && code[i + 2].Calls(translate)
                    && code[i + offset].Calls(receiver)).ToArray();
            Check(sites.Length == 1, "Thin World text was not bound to its original receiver: " + raw);
            return (string)translate.Invoke(null, new object[] { code[sites[0]].operand, code[sites[0] + 1].operand });
        }
        var records = new[] {
            (nameof(ThinWorld.RunThinWorldIntroSequence), "You crossed into the Thin World, rarefied, and stood before the gate to Brightsheol.",
                "你穿过界限，化作稀薄的形体，来到了薄界，站在通往明暗界的门前。"),
            (nameof(ThinWorld.TransitToThinWorld), "You died and were entombed in the burial chamber of Resheph, the Last Sultan.",
                "你死了，被安葬在末代苏丹雷谢夫的墓室里。"),
            (nameof(ThinWorld.ReturnToQud), "You were reconstituted in the material world with a stronger magnetic charge.",
                "你在物质世界重新凝聚成形，身上的磁荷也变强了。"),
        };
        foreach (var (name, raw, localized) in records)
        {
            var method = AccessTools.DeclaredMethod(typeof(ThinWorld), name);
            var code = PatchProcessor.GetCurrentInstructions(method);
            Check(Read(code, raw, journalScope, journal, 13) == (chinese ? localized + StatusMark : raw), "Wrong Thin World record: " + name);
            if (name == nameof(ThinWorld.RunThinWorldIntroSequence))
                foreach (var (offset, original, zh) in new[] {
                    ("00", "CRK SHELL", "破开外壳"), ("10", "GET SEED", "取得种子"), ("20", "MOV BSHEOL", "前往明暗界"),
                    ("30", "PUT SEED", "播下种子"), ("40", "GRW", "生长"),
                })
                {
                    string address = " 000000" + offset + " ";
                    string rendered = Read(code, address + original, consoleScope, addLine, 4);
                    Check(rendered.TrimEnd() == address + (chinese ? zh + StatusMark : original)
                        && rendered.Length >= address.Length + original.Length, "The original console address or command was lost: " + rendered);
                }
        }
        foreach (var (owner, method, context, raw, zh) in new[] {
            (typeof(XRL.World.ZoneFactories.ThinWorldZoneFactory), "BuildZone", "ThinWorld ZoneFactory DisplayName", "Garden at the Gate to Brightsheol", "明暗界之门前的园圃" + StatusMark),
            (typeof(RebornOnDeathInThinWorld), nameof(RebornOnDeathInThinWorld.FireEvent), "RebornOnDeathInThinWorld Popup", "Death has no meaning here.", "此地死亡毫无意义。"),
        })
        {
            var code = PatchProcessor.GetCurrentInstructions(AccessTools.DeclaredMethod(owner, method));
            Check(Enumerable.Range(1, code.Count - 1).Any(i => code[i - 1].LoadsConstant(context) && code[i].LoadsConstant(raw))
                && Strings._S(context, raw) == (chinese ? zh : raw), "The original Thin World lookup was not translated: " + raw);
        }
        Console.WriteLine("Thin World: three native journal writes, five original console rows, garden name and rebirth lookup.");
    }

    private static List<(string Title, string Intro, string[] Rows, char[] Keys, int Spacing, bool Newlines)> wishOptions;
    private static List<string> wishDetails;
    private static Queue<int> wishChoices;

    private static bool UseBuiltInWish(ref bool __result)
    {
        __result = false;
        return false;
    }

    private static bool CaptureWishOptions(string Title, string Intro, IReadOnlyList<string> Options,
        IReadOnlyList<char> Hotkeys, int Spacing, bool RespectOptionNewlines, ref int __result)
    {
        wishOptions.Add((Title, Intro, Options.ToArray(), Hotkeys?.ToArray(), Spacing, RespectOptionNewlines));
        __result = wishChoices.Count > 0 ? wishChoices.Dequeue() : -1;
        return false;
    }

    private static void CaptureWishDetails(string message, string title, string sound, bool copyScrap,
        bool capitalize, bool dimBackground, bool logMessage, Genkit.Location2D popupLocation)
        => wishDetails.Add(message);

    private static IEnumerable<CodeInstruction> CaptureWishDetailCalls(IEnumerable<CodeInstruction> instructions)
    {
        bool questMenu = false;
        foreach (var op in instructions)
        {
            if (op.LoadsConstant("<Quest Debug>"))
                questMenu = true;
            else if (op.LoadsConstant("finishallquests"))
                questMenu = false;
            if (questMenu && op.operand is MethodInfo method && method.DeclaringType == typeof(Popup) && method.Name == nameof(Popup.Show))
                op.operand = EndingFixture(nameof(CaptureWishDetails));
            yield return op;
        }
    }

    private static void VerifyWishDisplays(bool chinese, XRLGame game, string catalog)
    {
        const string scope = "QudL10n.DebugTools.WishDispatch";
        var entries = XDocument.Load(catalog).Descendants("string")
            .Where(n => ((string)n.Attribute("Context"))?.StartsWith(scope, StringComparison.Ordinal) == true)
            .ToDictionary(n => ((string)n.Attribute("Context"), (string)n.Attribute("ID")), n => (string)n.Attribute("Value"));
        string Text(string source, string context = scope) => chinese ? entries[(context, source)] : source;
        var target = AccessTools.DeclaredMethod(typeof(Wishing), nameof(Wishing.HandleWish));
        var active = PatchProcessor.GetCurrentInstructions(target);
        var adapter = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.WishDispatchDisplayPatch");
        int Calls(string name) => active.Count(op => op.Calls(AccessTools.DeclaredMethod(adapter, name)));
        Check(Calls("QuestName") == 1 && Calls("QuestCaption") == 2 && Calls("QuestDetails") == 1
            && Calls("StepCaption") == 1 && Calls("StepDetails") == 2 && Calls("Actions") == 2,
            "The native wish quest menu and details were not bound.");
        Check(Calls("FoundParts") == 2 && Calls("FoundOwner") == 1 && Calls("FoundWithoutContext") == 1,
            "The native object search branches were not bound.");
        Check(Calls("Literal") == 12, "The native wish literals were not all bound.");
        var parts = AccessTools.DeclaredMethod(adapter, "FoundParts");
        string Render(MethodInfo method, params object[] values) => (string)method.Invoke(null, values);
        string[] body = { "{{G|one}}", " found in ", "owner", " body part ", "left hand" };
        string[] cell = { "one", " found in ", "(2,3)", " of ", "NULL" };
        Check(Render(parts, (object)body) == (chinese ? "已找到 {{G|one}}，位于 owner 的部位 left hand。〔第2轮〕" : string.Concat(body))
            && Render(parts, (object)cell) == (chinese ? "已找到 one，位于区域 NULL 的格子 (2,3)。〔第2轮〕" : string.Concat(cell))
            && Render(AccessTools.DeclaredMethod(adapter, "FoundOwner"), "one", " found in ", "owner")
                == (chinese ? "已找到 one，位于 owner 内。〔第2轮〕" : "one found in owner")
            && Render(AccessTools.DeclaredMethod(adapter, "FoundWithoutContext"), "one", " found with no context")
                == (chinese ? "已找到 one，但没有位置或持有者信息。〔第2轮〕" : "one found with no context"),
            "Wish object search lost a parameter, assembly order, or a color.");

        var old = (game.Quests, game.FinishedQuests);
        var step = new QuestStep { ID = "fixture-step", Name = "Fixture Step", Text = "{{Y|Fixture text}}", XP = 7 };
        var quest = new Quest { ID = "What's Eating the Watervine?", Name = "What's Eating the Watervine?",
            StepsByID = new Dictionary<string, QuestStep> { [step.ID] = step } };
        var fixture = new Harmony("hallelujahjeff.qud.zh.wish.fixture");
        void Intercept(MethodBase method, string hook)
            => fixture.Patch(method, prefix: new HarmonyMethod(EndingFixture(hook)) { priority = Priority.Last });
        try
        {
            wishOptions = new();
            wishDetails = new();
            wishChoices = new Queue<int>(new[] { 0, 0, 0, 2, 0, 0, -1, -1, -1 });
            game.Quests = new XRL.Collections.StringMap<Quest> { [quest.ID] = quest };
            game.FinishedQuests = new XRL.Collections.StringMap<Quest>();
            Intercept(AccessTools.DeclaredMethod(typeof(XRL.Wish.WishManager), "HandleWish"), nameof(UseBuiltInWish));
            var popup = active.Select(op => op.operand).OfType<MethodInfo>().First(m => m.DeclaringType == typeof(Popup) && m.Name == nameof(Popup.PickOption));
            Intercept(popup, nameof(CaptureWishOptions));
            fixture.Patch(target, transpiler: new HarmonyMethod(EndingFixture(nameof(CaptureWishDetailCalls))) { priority = Priority.Last });
            Wishing.HandleWish(null, "questdebug");
            Check(wishOptions.Count == 9 && wishChoices.Count == 0 && wishDetails.Count == 2 && !quest.Finished && !step.Finished,
                $"Quest debug menu selection order or state changed: {string.Join(" | ", wishOptions.Select(x => x.Title))}, remaining choices {wishChoices.Count}, details {wishDetails.Count}.");
            string renderedTitle = wishOptions[0].Rows.Single();
            Check(wishOptions[0].Title == Text("<Quest Debug>") && (chinese ? renderedTitle != quest.Name : renderedTitle == quest.Name)
                && wishOptions[1].Rows.SequenceEqual(new[] { Text("info"), Text("complete"), Text("steps") })
                && wishOptions[4].Rows.SequenceEqual(new[] { step.ID })
                && wishOptions[5].Rows.SequenceEqual(new[] { Text("info"), Text("finish") }),
                "Quest debug title, action routing or step key changed.");
            Check(chinese
                ? wishOptions[1].Title.StartsWith("调试任务「") && wishOptions[4].Title.StartsWith("选择「")
                    && wishOptions[5].Title.Contains("说明：{{Y|Fixture text}}") && wishOptions[5].Title.Contains("完成：否〔第2轮〕")
                    && wishDetails[0].Contains("步骤数量：1") && wishDetails[0].Contains("动态奖励：无") && wishDetails[1].Contains("经验值：7")
                : wishOptions[1].Title == "Debug: " + quest.Name && wishOptions[4].Title == "Pick step from " + quest.Name
                    && wishOptions[5].Title == "Debug step " + step && wishDetails[0] == quest.ToString() && wishDetails[1] == step.ToString(),
                "Quest or step details lost the native fields or fallbacks.");

            wishOptions.Clear();
            Wishing.HandleWish(null, "showcharset");
            Check(wishOptions.Count == 1 && wishOptions[0].Title == Text("charset")
                && wishOptions[0].Rows.Length == 255 && wishOptions[0].Rows[9].EndsWith(Text("(newline)")),
                "The character-set test lost a CP437 row or its newline indicator.");

            wishOptions.Clear();
            Wishing.HandleWish(null, "optionspop");
            const string optionScope = scope + ".OptionTest";
            const string intro = "This is a multi line intro of 3 lines\nThe second line &KColors&r something\nbut probably doesnt bleed?";
            Check(wishOptions.Count == 10 && wishOptions.Select(x => x.Rows.Length).SequenceEqual(new[] { 3, 3, 3, 3, 3, 3, 3, 16, 28, 28 })
                && wishOptions.All(x => chinese ? x.Title.EndsWith("〔第2轮〕") && x.Rows.All(r => r.EndsWith("〔第2轮〕")) : x.Title.StartsWith("Title"))
                && wishOptions[1].Keys.SequenceEqual(new[] { 'a', 'b', 'c' }) && wishOptions[3].Keys.SequenceEqual(wishOptions[1].Keys)
                && wishOptions[5].Spacing == 1 && !wishOptions[5].Newlines && wishOptions[6].Newlines
                && wishOptions[8].Intro == Text(intro, optionScope) && wishOptions[8].Intro.Count(c => c == '\n') == 2
                && wishOptions[8].Intro.Contains("&K") && wishOptions[8].Intro.Contains("&r")
                && wishOptions[9].Rows[6] == Text("Option g:\nHas multiple lines", optionScope)
                && wishOptions[8].Newlines && !wishOptions[9].Newlines, "Option tests changed order, hotkeys, spacing, or markup.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            (game.Quests, game.FinishedQuests) = old;
        }
        Console.WriteLine("Wishes: native quest menus and details, charset list, ten option layouts and four object search frames.");
    }

    private static bool SkipEndEvaluation(ref bool __result)
    {
        __result = true;
        return false;
    }

    private static void VerifyDebugToolDisplays(bool chinese, XRLGame game, string catalog)
    {
        const string prefix = "QudL10n.DebugTools.";
        const string deferred = prefix + "DeferredDisplay";
        const string options = deferred + ".WishOptions";
        var entries = XDocument.Load(catalog).Descendants("string")
            .Where(n => ((string)n.Attribute("Context"))?.StartsWith(prefix, StringComparison.Ordinal) == true)
            .ToDictionary(n => ((string)n.Attribute("Context"), (string)n.Attribute("ID")), n => (string)n.Attribute("Value"));
        string Text(string scope, string raw) => chinese ? entries[(scope, raw)] : raw;
        MethodInfo Adapter(string patch, string name)
            => AccessTools.DeclaredMethod(AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe." + patch), name);
        string Render(string patch, string method, params object[] args) => (string)Adapter(patch, method).Invoke(null, args);
        List<CodeInstruction> Code(Type type, string name) => PatchProcessor.GetCurrentInstructions(AccessTools.DeclaredMethod(type, name));

        const string touch = "TouchDiagnosticsDisplayPatch";
        var manager = typeof(UAP_AccessibilityManager);
        var touchSites = new[] { ("UpdateThreeFingerTapDetection", new[] { "TripleTap", "Literal" }),
            ("UpdateExploreByTouch", new[] { "SingleTap", "Ratio", "Literal" }),
            ("UpdateSwipeDetection", new[] { "Swipe", "Literal" }) };
        foreach (var (name, hooks) in touchSites)
        {
            var code = Code(manager, name);
            foreach (string hook in hooks)
                Check(code.Count(op => op.Calls(Adapter(touch, hook))) == (name == "UpdateSwipeDetection" && hook == "Literal" ? 2 : 1),
                    "The stock touch diagnostic is missing its display binding: " + name + "/" + hook);
        }
        string[] tap = { "Explore by Touch Single Tap \nFinger Delta: ", "001.01250", " on a screen with ", "96",
            " dpi. (Start: ", "(1.0, 2.0)", " End: ", "(2.0, 2.0)", ")" };
        Check(Render(touch, "TripleTap", "Three finger touch - Count: ", "3") == (chinese ? "三指触摸，次数：3〔第2轮〕" : "Three finger touch - Count: 3")
            && Render(touch, "SingleTap", (object)tap) == (chinese ? "触摸探索：单击\n手指移动距离：001.01250，屏幕 DPI：96（起点：(1.0, 2.0)，终点：(2.0, 2.0)）〔第2轮〕" : string.Concat(tap))
            && Render(touch, "Ratio", "Explore by Touch. Ratio: ", "3.00421", " distance: ", "17.5321")
                == (chinese ? "触摸探索，比例：3.00421，距离：17.5321〔第2轮〕" : "Explore by Touch. Ratio: 3.00421 distance: 17.5321")
            && Render(touch, "Swipe", "Swipe found. Direction ", "Left", " - Finger Count: ", "2")
                == (chinese ? "已识别滑动，方向：Left，手指数：2〔第2轮〕" : "Swipe found. Direction Left - Finger Count: 2"),
            "Touch displays changed the original direction, decimal format or coordinates.");

        const string geometry = "GeometryExampleDisplayPatch";
        foreach (string shape in new[] { "Cylinder", "Sphere", "Cube" })
        {
            foreach (var (method, count) in new[] { ("Show" + shape + "Info", 2), ("Highlight" + shape, 1) })
            {
                var code = Code(typeof(uGUI3DExampleGameLogic), method);
                var sites = code.Select((op, i) => i).Where(i => code[i].Calls(Adapter(geometry, "Literal"))).ToArray();
                Check(sites.Length == count && sites.All(i => code[i - 1].operand is string raw && raw.Length != 0
                    && Render(geometry, "Literal", raw) == Text(prefix + "GeometryExample", raw)), "Geometry sample text is not bound: " + method);
            }
        }

        const string wish = "WishToolDisplayPatch";
        foreach (var (type, method, adapter) in new[] { (typeof(IntegratedWeaponHosts), "HandleTurretWish", "Turret"),
            (typeof(XRL.World.Quests.GolemQuest.GolemBodySelection), "WishSpec", "Golem"),
            (typeof(Mutations), "WishMutation", "Mutation"), (typeof(GameUnique), "OnCreated", "Unique") })
            Check(Code(type, method).Count(op => op.Calls(Adapter(wish, adapter))) == 1, "Wish failure adapter was not bound: " + method);
        Check(Render(wish, "Turret", "Could not generate turret from blueprint \"", "TEST", "\"\n\n", "Fixture exception\nTrace")
            == (chinese ? "无法从蓝图「TEST」生成炮塔。\n\nFixture exception\nTrace〔第2轮〕" : "Could not generate turret from blueprint \"TEST\"\n\nFixture exception\nTrace")
            && Render(wish, "Golem", "No blueprint by ID '", "FIXTURE", "' found.")
                == (chinese ? "找不到 ID 为「FIXTURE」的蓝图。〔第2轮〕" : "No blueprint by ID 'FIXTURE' found."),
            "Wish failure prompts changed blueprint IDs, line breaks or diagnostic text.");
        var mutation = new MutationEntry { Name = "Wings", BaseDisplayName = "{{Y|翼}}〔第2轮〕" };
        const string uniqueTail = ") is considered unique, are you sure you want to create another?";
        var uniqueObject = new GameObject { GenderName = "neuter", PronounSetName = "", Render = new Render { DisplayName = "{{C|测试物件}}" } };
        uniqueObject.Render.ParentObject = uniqueObject;
        uniqueObject.SetBlueprint(new GameObjectBlueprint { Name = "FixtureUnique", Tags = new Dictionary<string, string>() });
        var unique = new GameUnique { ParentObject = uniqueObject };
        Check(Render(wish, "Mutation", "Did you mean ", mutation, "?")
            == (chinese ? "你指的是「{{Y|翼}}」吗？〔第2轮〕" : "Did you mean Wings?")
            && Render(wish, "Unique", "The fixture", " (", "FixtureUnique", uniqueTail, unique)
                == (chinese ? "{{C|测试物件}}（FixtureUnique）是唯一物件。确定还要再创建一个吗？〔第2轮〕" : "The fixture (FixtureUnique" + uniqueTail),
            "Wish confirmations lost the localized name, original ID, color or English fallback.");

        const string option = "Calm creatures";
        const string command = "fixture-wish";
        var saved = (WishMenu.MenuItems, game.StringGameState);
        var fixture = new Harmony("hallelujahjeff.qud.zh.wish-tools.fixture");
        try
        {
            WishMenu.MenuItems = new();
            const string node = "<wishcommands Encoding='utf-8'><wish Commands='fixture-wish' DisplayName='Calm creatures' Author='Author' ModName='Tool'/></wishcommands>";
            foreach (var origin in new[] { null, (ModInfo)FormatterServices.GetUninitializedObject(typeof(ModInfo)) })
            {
                using var xml = new XmlDataHelper(new System.IO.MemoryStream(System.Text.Encoding.UTF8.GetBytes(node)), origin);
                xml.HandleNodes(WishMenu.nodes);
            }
            Check(WishMenu.MenuItems.Count == 2 && WishMenu.MenuItems.All(x => x.DisplayName == option && x.Commands.Single() == command),
                "Wish XML source or its unchanged command was lost.");
            wishOptions = new();
            wishChoices = new Queue<int>(new[] { -1, 7 });
            var popup = Code(typeof(WishMenu), nameof(WishMenu.OpenWishMenu)).Select(op => op.operand).OfType<MethodInfo>()
                .First(m => m.DeclaringType == typeof(Popup) && m.Name == nameof(Popup.PickOption));
            fixture.Patch(popup, prefix: new HarmonyMethod(EndingFixture(nameof(CaptureWishOptions))) { priority = Priority.Last });
            fixture.Patch(AccessTools.DeclaredMethod(typeof(EndGame), nameof(EndGame.EvaluateState)),
                prefix: new HarmonyMethod(EndingFixture(nameof(SkipEndEvaluation))));
            WishMenu.OpenWishMenu();
            var menu = wishOptions.Single();
            Check(menu.Title == Text(deferred, "Wish Menu") && menu.Rows.Length == 2
                && menu.Rows[0].StartsWith(Text(options, option) + "\n") && menu.Rows[1].StartsWith(option + "\n")
                && menu.Rows.All(x => x.Contains(command) && x.Contains("Tool") && x.Contains("Author")),
                "The native wish menu translated a mod row or changed provenance and command text.");
            game.StringGameState = new Dictionary<string, string>();
            EndGame.PickState();
            string[] states = { "Return", "Return Ultra", "Covenant", "Covenant Ultra", "Accede", "Accede Ultra",
                "Launch", "Launch Ultra", "Marooned", "Marooned Ultra" };
            Check(wishOptions[1].Title == Text(deferred, "Pick end game state")
                && wishOptions[1].Rows.SequenceEqual(states.Select(s => Text(deferred, s)))
                && game.GetStringGameState("EndType") == "Launch" && game.GetStringGameState("EndGrade") == "Super",
                "The native ending state labels changed order or persisted a translated state.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            (WishMenu.MenuItems, game.StringGameState) = saved;
        }
        Console.WriteLine("Debug tools: touch bindings and parameters, geometry labels, stock wish rows, wish failures, and ending states.");
    }

    private static (string Text, bool Escape, int MaxLength) diagnosticWish;
    private static (string Text, string Callback, bool Show) diagnosticLoad;

    private static bool CaptureDiagnosticWish(string Message, bool ReturnNullForEscape, int MaxLength, ref string __result)
    {
        diagnosticWish = (Message, ReturnNullForEscape, MaxLength);
        __result = "";
        return false;
    }

    private static bool CaptureDiagnosticLoad(string description, Action work, bool showToUser)
    {
        diagnosticLoad = (description, work.Method.Name, showToUser);
        return false;
    }

    private static void VerifyPerformanceAndReports(bool chinese, string catalog)
    {
        const string prefix = "QudL10n.DebugTools.";
        const string wishes = prefix + "WishAndVariables";
        const string reports = prefix + "Reports";
        const string panels = "QudL10n.RightPanelLog.LOC-";
        const string error = "{{R|Error}}";
        var entries = XDocument.Load(catalog).Descendants("string")
            .Where(n => (string)n.Attribute("Context") is string scope &&
                (scope.StartsWith(prefix, StringComparison.Ordinal) || scope.StartsWith(panels, StringComparison.Ordinal)))
            .ToDictionary(n => ((string)n.Attribute("Context"), (string)n.Attribute("ID")), n => (string)n.Attribute("Value"));
        string Text(string scope, string key, string fallback) => chinese ? entries[(scope, key)] : fallback;
        MethodInfo Adapter(string patch, string name)
            => AccessTools.DeclaredMethod(AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe." + patch), name);
        string Render(string patch, string name, params object[] args) => (string)Adapter(patch, name).Invoke(null, args);
        void Count(MethodBase method, string patch, string hook, int expected)
            => Check(PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(Adapter(patch, hook))) == expected,
                "Missing diagnostic output binding: " + method + "/" + hook);

        const string performance = "PerformanceDisplayPatch";
        var overlay = AccessTools.DeclaredMethod(typeof(XRLCore), nameof(XRLCore.RenderBase));
        Count(overlay, performance, "Frame", 1);
        Count(overlay, performance, "Counter", 3);
        Count(AccessTools.DeclaredMethod(typeof(Brain), "WriteFeelingSamples"), performance, "Sampling", 1);
        string[] frame = { "Frame: ", "831", " GC:", "5", " M:", "12345678901" };
        Check(Render(performance, "Frame", (object)frame) == (chinese ? "帧：831  第0代回收：5  内存：12345678901" : string.Concat(frame)),
            "The performance overlay changed the frame data or included a legend marker.");
        foreach (var (label, expected) in new[] { ("Objects Created: ", "已创建物件："), ("Rendered Objects: ", "已渲染物件："), ("FPS: ", "帧率：") })
            Check(Render(performance, "Counter", label, "815") == (chinese ? expected : label) + "815", "The counter or rate format changed.");
        Check(Render(performance, "Sampling", "Sampling ", "{{Y|Sample}}", "...") ==
            (chinese ? "正在采样 {{Y|Sample}}……〔第2轮〕" : "Sampling {{Y|Sample}}..."), "Sampling lost its blueprint string.");

        const string status = "DebugStatusDisplayPatch";
        Count(AccessTools.DeclaredMethod(typeof(MarkovCorpusGeneratorView), "OnCommand"), status, "Report", 1);
        var historyCommand = AccessTools.AsyncMoveNext(AccessTools.DeclaredMethod(typeof(HistoryTestView), "OnCommand"));
        Count(historyCommand, status, "Report", 5);
        var historyCode = PatchProcessor.GetCurrentInstructions(historyCommand);
        foreach (string key in new[] { "Reloading strings, please wait...", "Reload complete!",
            "Testing all replacers... please wait, this will take a second...",
            "Testing lang replacers... please wait, this will take a second...", "Temporarily Disabled" })
            Check(Enumerable.Range(0, historyCode.Count - 1).Count(i => historyCode[i].LoadsConstant(key)
                && historyCode[i + 1].Calls(Adapter(status, "Report"))) == 1
                && Render(status, "Report", key) == Text(reports, key, key), "Missing native history report: " + key);
        Console.WriteLine("History test archive: five original async reports and English fallback.");
        Count(AccessTools.DeclaredMethod(typeof(EskhindSonnetBook), "TestSonnet"), status, "Report", 2);
        Count(AccessTools.DeclaredMethod(typeof(XRL.World.Text.Delegates.VariableReplacers), "WishTest", new[] { typeof(bool) }), status, "Wish", 1);
        Count(AccessTools.DeclaredMethod(typeof(ZoneManager), nameof(ZoneManager.GenerateZone)), status, "Connection", 1);
        Check(Render(status, "Report", "Sonnet Test") == Text(reports, "Sonnet Test", "Sonnet Test")
            && Render(status, "Report", "Hotloading game configuration...") == Text(reports, "Hotloading game configuration...", "Hotloading game configuration..."),
            "Debug report labels were not read from the correct resource.");
        var plain = new ZoneConnection { Type = "North" };
        var owned = new ZoneConnection { Type = "North", Object = "Fixture" };
        var cached = new CachedZoneConnection("-", 1, 2, "North", null);
        Check(Render(status, "Connection", plain) == (chinese ? "North <无对象>" : plain.ToString())
            && Render(status, "Connection", owned) == owned.ToString() && Render(status, "Connection", cached) == cached.ToString(),
            "Zone diagnostics changed a connection with an object or a custom formatter.");

        const string errors = "ErrorPopupCaptionPatch";
        var metrics = typeof(MetricsManager);
        Count(AccessTools.DeclaredMethod(metrics, nameof(MetricsManager.LogModError)), errors, "ModCaption", 1);
        var mod = (ModInfo)FormatterServices.GetUninitializedObject(typeof(ModInfo));
        mod.Manifest = new ModManifest { Title = "{{C|Fixture}}" };
        Check(Render(errors, "ModCaption", "{{R|Mod}} " + error, null)
            == Text(panels + "000078", "ModError", "{{R|Mod}} " + error)
            && Render(errors, "ModCaption", "{{C|Fixture}} " + error, mod)
            == "{{C|Fixture}} " + Text(panels + "000078", "ModError", error), "Error captions changed the mod title or color.");
        foreach (var (name, args, scope, key) in new[]
        {
            ("LogError", new[] { typeof(string) }, wishes, error),
            ("LogError", new[] { typeof(string), typeof(string) }, panels + "000083", "StackError"),
            ("LogError", new[] { typeof(string), typeof(Exception) }, panels + "000085", "ExceptionError"),
            ("LogException", new[] { typeof(string), typeof(Exception), typeof(string) }, panels + "000087", "LoggedException"),
        })
        {
            var method = AccessTools.DeclaredMethod(metrics, name, args);
            var code = PatchProcessor.GetCurrentInstructions(method);
            int index = code.FindIndex(op => op.Calls(Adapter(errors, "Caption")));
            Check(index >= 3 && code[index - 3].LoadsConstant(error) && code[index - 2].LoadsConstant(scope)
                && code[index - 1].LoadsConstant(key) && Render(errors, "Caption", error, scope, key) == Text(scope, key, error),
                "The error popup binding did not preserve its original title position.");
        }

        var fixture = new Harmony("hallelujahjeff.qud.zh.diagnostics.fixture");
        try
        {
            fixture.Patch(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.AskString)),
                prefix: new HarmonyMethod(EndingFixture(nameof(CaptureDiagnosticWish))) { priority = Priority.Last });
            fixture.Patch(AccessTools.DeclaredMethod(typeof(Loading), nameof(Loading.LoadTask), new[] { typeof(string), typeof(Action), typeof(bool) }),
                prefix: new HarmonyMethod(EndingFixture(nameof(CaptureDiagnosticLoad))));
            XRL.Wish.WishManager.AskWish();
            XRL.Wish.WishManager.Rewish();
            Check(diagnosticWish == (Text(wishes, "Your wish is my command!", "Your wish is my command!"), false, 999)
                && diagnosticLoad == (Text(wishes, "Loading wish commands", "Loading wish commands"), "UpdateCommandCollection", true),
                "Wish prompts changed the original input options or loading callback.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
        }
        Console.WriteLine("Diagnostics: performance counters, stock reports, reachable map labels, error captions, and native wish prompts.");
    }

    private static IEnumerable<CodeInstruction> CaptureWishDiagnosticCalls(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var op in instructions)
        {
            if (op.operand is MethodInfo method && method.DeclaringType == typeof(Popup) && method.Name == nameof(Popup.Show))
                op.operand = EndingFixture(nameof(CaptureWishDetails));
            yield return op;
        }
    }

    private static void VerifyWishDiagnosticFrames(bool chinese, string catalog)
    {
        const string scope = "QudL10n.RightPanelLog.Wish";
        const string council = "QudL10n.DialogueFaction.FirstCouncil";
        var entries = XDocument.Load(catalog).Descendants("string").ToDictionary(
            n => ((string)n.Attribute("Context") ?? "", (string)n.Attribute("ID")), n => (string)n.Attribute("Value"));
        var frame = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.WishDiagnosticFrames");
        var render = AccessTools.DeclaredMethod(frame, "Render");
        var rules = (Array)AccessTools.Field(frame, "Rules").GetValue(null);
        var target = AccessTools.DeclaredMethod(typeof(Wishing), nameof(Wishing.HandleWish));
        var current = PatchProcessor.GetCurrentInstructions(target);
        var hooks = new Dictionary<int, int>();
        for (int i = 1; i < current.Count; i++)
            if (current[i].operand is MethodInfo method && method.DeclaringType == frame
                && (method.Name is "Raw" or "Pair" or "Triple" or "Quad" or "ArrayParts"))
            {
                int site = (int)current[i - 1].operand;
                hooks[site] = hooks.TryGetValue(site, out int count) ? count + 1 : 1;
            }
        Check(rules.Length == 60 && hooks.Count == rules.Length && current.Count(op => op.Calls(AccessTools.Method(frame, "CouncilLabel"))) == 6,
            "A native wish output or council demo choice is missing: verified " + hooks.Count + "/" + rules.Length
                + ", missing " + string.Join(",", Enumerable.Range(0, rules.Length).Where(i => !hooks.ContainsKey(i))));
        for (int site = 0; site < rules.Length; site++)
        {
            var rule = rules.GetValue(site);
            T Read<T>(string field) => (T)AccessTools.Field(rule.GetType(), field).GetValue(rule);
            string key = Read<string>("Key");
            int loc = Read<int>("Loc"), arity = Read<int>("Arity");
            var parameters = Read<(string, int)[]>("Arguments");
            Check(hooks[site] == (key == "Part?" ? 2 : 1), "Wrong number of bindings for " + loc);
            foreach (bool alternate in new[] { false, true })
            {
                var args = Enumerable.Range(0, arity == 0 ? (key == "Report.ZoneName" ? 21 : 5) : arity)
                    .Select(i => i == 0 ? "{{C|样例}}" : "arg" + i).ToArray();
                string context = scope;
                string id = key;
                if (id == "Statement")
                    context = "QudL10n.RightPanelLog.LOC-" + loc.ToString("D6");
                else if (id.StartsWith("Report."))
                {
                    context += ".Report";
                    id = id[7..];
                }
                else if (id == "Population?")
                {
                    id = alternate ? "PopulationWithHint" : "PopulationWithoutHint";
                    args[3] = alternate ? " hint:{{Y|向导}}:17" : "";
                }
                else if (id == "Part?")
                {
                    id = alternate ? "PartPresent" : "PartMissing";
                    args[0] = alternate ? "Player has " : "No ";
                }
                else if (id.EndsWith("?"))
                {
                    id = id[..^1] + (alternate ? "Yes" : "No");
                    args[arity - 1] = alternate ? bool.TrueString : bool.FalseString;
                }
                if (key == "BooleanState" || key == "ToggleState")
                    args[2] = key == "BooleanState" ? (alternate ? "True" : "False") : (alternate ? "yes" : "no");
                if (id == "ZoneName")
                    foreach (int slot in new[] { 9, 15, 17, 19 })
                        args[slot] = alternate ? "True" : "False";
                string expected = string.Concat(args);
                if (chinese)
                {
                    expected = entries[(context, id)];
                    foreach (var (name, slot) in parameters)
                    {
                        string value = name == "state" || id == "ZoneName" && name is "proper" or "includeContext" or "includeStratum" or "namedByPlayer"
                            ? (alternate ? "是" : "否")
                            : name == "hint" && alternate ? "{{Y|向导}}:17" : args[slot];
                        expected = expected.Replace("=" + name + "=", value);
                    }
                    Check(expected.EndsWith("〔第2轮〕") && !System.Text.RegularExpressions.Regex.IsMatch(expected, "=[A-Za-z][A-Za-z0-9]*="),
                        "Unbound placeholder for " + loc);
                }
                Check((string)render.Invoke(null, new object[] { site, args }) == expected, "Wish diagnostics changed a parameter or fallback for " + loc);
            }
        }

        var fixture = new Harmony("hallelujahjeff.qud.zh.wish-diagnostics.fixture");
        try
        {
            wishDetails = new();
            wishOptions = new();
            wishChoices = new();
            var popup = current.Select(op => op.operand).OfType<MethodInfo>().First(m => m.DeclaringType == typeof(Popup) && m.Name == nameof(Popup.PickOption));
            fixture.Patch(AccessTools.DeclaredMethod(typeof(XRL.Wish.WishManager), "HandleWish"),
                prefix: new HarmonyMethod(EndingFixture(nameof(UseBuiltInWish))));
            fixture.Patch(popup, prefix: new HarmonyMethod(EndingFixture(nameof(CaptureWishOptions))) { priority = Priority.Last });
            fixture.Patch(target, transpiler: new HarmonyMethod(EndingFixture(nameof(CaptureWishDiagnosticCalls))) { priority = Priority.Last });
            var who = new GameObject();
            who.SetStringProperty("fixtureKey", "{{G|fixture-value}}");
            Wishing.HandleWish(who, "showstringproperty:fixtureKey");
            Wishing.HandleWish(who, "showstringproperty:absent");
            Check(wishDetails.SequenceEqual(chinese
                ? new[] { "字符串属性的值：{{G|fixture-value}}〔第2轮〕", "未找到字符串属性「absent」。〔第2轮〕" }
                : new[] { "{{G|fixture-value}}", "no string property 'absent' found" }), "The stock property prompt changed an original branch or value.");
            Wishing.HandleWish(who, "testearl");
            var demo = wishOptions.Single();
            const string intro = "The First Council of Omonporch has begun. Choose how to appease Asphodel.";
            Check(demo.Title == "" && demo.Intro == (chinese ? entries[(council, intro)] : intro) && demo.Spacing == 1
                && demo.Rows.Length == 5 && demo.Keys.SequenceEqual(new[] { 'a', 'b', 'c', 'd', 'e' })
                && demo.Rows[2].Contains(chinese ? "{{C|800}}" : "&C800&y")
                && demo.Rows[3].Contains(chinese ? "{{C|高熵生灵}}" : "&Chighly &Centropic &Cbeings&y")
                && demo.Rows[4] == (chinese ? entries[(council, "Take time to weigh the options.")] : "Take time to weigh the options.")
                && (!chinese || demo.Rows.All(row => row.EndsWith("〔第2轮〕"))),
                "Council demo changed its option order, colors or input layout.");
            VerifyWishReports(chinese, who, current, wishDetails);
            VerifyStructuredWishReports(chinese, who, current, wishDetails, fixture);
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
        }
        Console.WriteLine("Wish diagnostics: 60 native outputs, both state and optional branches, and the five-choice council demo passed.");
    }

    private static void VerifyWishReports(bool chinese, GameObject who, List<CodeInstruction> current, List<string> output)
    {
        var patch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.WishReportDisplayPatch");
        MethodInfo Hook(string name) => AccessTools.DeclaredMethod(patch, name);
        object Render(string name, params object[] args) => Hook(name).Invoke(null, args);
        foreach (var (hook, count) in new[] { ("Cooldown", 1), ("Number", 2), ("FoundObject", 1), ("MissingObject", 1),
            ("Being", 1), ("Record", 2), ("BodyPartText", 3), ("Follower", 2) })
            Check(current.Count(op => op.Calls(Hook(hook))) == count, "Missing original wish report call: " + hook);
        var parts = current.Select((op, i) => i).Where(i => current[i].Calls(Hook("BodyPartText")))
            .Select(i => (string)current[i - 1].operand);
        Check(parts.SequenceEqual(new[] { "IntegralBodyPart", "AttachedBodyPart", "FixedBodyPart" }), "Body part prompts changed original branches.");
        output.Clear();
        foreach (string command in new[] { "showcooldownminima", "testcardinal", "testordinal" })
            Wishing.HandleWish(who, command);
        Check(output.Count == 3 && output[0].StartsWith(chinese ? "20：最低 " : "20: ")
            && output[0].Split('\n', StringSplitOptions.RemoveEmptyEntries).Length == 11
            && output.Skip(1).All(report => report.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length == 151
                && report.Contains(chinese ? "\n150：" : "\n150: ")),
            "Wish numerical report changed its original iteration or row order.");
        using var buffer = TextBuilder.Get();
        Render("MissingObject", buffer, "Fixture: A");
        Check(buffer.ToString() == (chinese ? "当前区域未找到「Fixture: A」。〔第2轮〕" : "no Fixture: A found in zone"), "Missing object lost its original ID.");
        buffer.Clear();
        Render("FoundObject", buffer, 9, 23);
        Check(buffer.ToString() == (chinese ? "坐标（9，23）〔第2轮〕" : "9 23"), "Two coordinates changed order.");
        var worship = new Worshippable { Name = "{{Y|Fixture}}", Faction = "TEST", Sources = "story", Blueprints = "BL", Power = 14 };
        var tracking = new WorshipTracking { Name = "{{Y|Fixture}}", Faction = "TEST", Devoted = true, Times = 5, First = 123, Last = 789 };
        Check((string)Render("Being", worship) == (chinese ? "名称：{{Y|Fixture}}\n派系：TEST\n来源：story\n蓝图：BL\n力量：14〔第2轮〕" : worship.ToString())
            && (string)Render("Record", tracking) == (chinese ? "名称：{{Y|Fixture}}\n派系：TEST\n虔诚：是\n次数：5\n首次：123\n最近：789〔第2轮〕" : tracking.ToString()),
            "Worship report lost colors or changed the original tracking values.");
        var body = new XRL.World.Anatomy.BodyPart("Hand", "left hand", "left hand", null);
        string[] native = { "Your ", "left hand", " is not dismemberable." };
        Check((string)Render("BodyPartText", native, body, "FixedBodyPart") == (chinese ? "你的左手无法切除。〔第2轮〕" : string.Concat(native)),
            "Body part diagnostic lost anatomic laterality.");
        var actor = new GameObject { GenderName = "neuter", PronounSetName = "", Render = new Render { DisplayName = "{{C|测试伙伴}}" } };
        actor.Render.ParentObject = actor;
        actor.SetBlueprint(new GameObjectBlueprint { Name = "FixtureFollower", Tags = new Dictionary<string, string>() });
        Check((string)Render("Follower", "The fixture is", " no longer your follower.", actor)
            == (chinese ? "{{C|测试伙伴}}不再跟随你。〔第2轮〕" : "The fixture is no longer your follower.")
            && (string)Render("Follower", "The fixture is", " now your follower.", actor)
            == (chinese ? "{{C|测试伙伴}}现在会跟随你。〔第2轮〕" : "The fixture is now your follower."),
            "Follower messages lost the original actor, color or direction of the change.");

        var gender = new Gender("fixture", _Subjective: "it", _Objective: "it", _PossessiveAdjective: "its", _SubstantivePossessive: "its",
            _Reflexive: "itself", _PersonTerm: "fixture", _ImmaturePersonTerm: "fixture", _FormalAddressTerm: "fixture",
            _OffspringTerm: "fixture", _SiblingTerm: "fixture", _ParentTerm: "fixture");
        var pronouns = new PronounSet(gender);
        string genderText = gender.GetSummary(), pronounText = pronouns.GetSummary();
        Check(genderText.Contains(chinese ? "主格代词：it" : "Subjective Pronoun: it")
            && genderText.Contains(chinese ? "通用：否" : "Generic: No")
            && pronounText.Contains(chinese ? "源自性别：是" : "From Gender: Yes"), "Grammar reports changed original forms or forgot a label.");
        var pools = AccessTools.Field(typeof(MinEvent), "EventPoolCounts");
        object saved = pools.GetValue(null);
        try
        {
            pools.SetValue(null, new Dictionary<string, MinEvent.EventPoolCount> { ["first"] = () => 11, ["third"] = () => 3, ["second"] = () => 11 });
            Check(MinEvent.GetTopPoolCountReport(1) == (chinese ? "first：11〔第2轮〕\nsecond：11〔第2轮〕\n" : "first: 11\nsecond: 11\n"),
                "Pool report changed sorting or count limits.");
        }
        finally
        {
            pools.SetValue(null, saved);
        }
        Console.WriteLine("Wish reports: original numerical and pool reports, anatomy, worship, grammar fields, and follower frames.");
    }

    private static void VerifyStructuredWishReports(bool chinese, GameObject who, List<CodeInstruction> current, List<string> output, Harmony fixture)
    {
        var patch = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.WishReportDisplayPatch");
        MethodInfo Hook(string name) => AccessTools.DeclaredMethod(patch, name);
        object Render(string name, params object[] args) => Hook(name).Invoke(null, args);
        foreach (var (hook, count) in new[] { ("GateLabel", 11), ("GateCount", 1), ("Weather", 1), ("ZoneParse", 1), ("Recipe", 2),
            ("Duplicate", 1), ("NoDuplicates", 1), ("NamingChance", 1), ("Snapshot", 1), ("CellObjects", 1), ("ModMetadata", 1) })
            Check(current.Count(op => op.Calls(Hook(hook))) == count, "Missing native structured wish binding: " + hook);
        var callbacks = AccessTools.Inner(typeof(Wishing), "<>c");
        var findImportant = AccessTools.DeclaredMethod(callbacks, "<HandleWish>b__1_29");
        Check(PatchProcessor.GetCurrentInstructions(findImportant).Count(op => op.Calls(Hook("CellObjects"))) == 1,
            "The wish callback for important objects missed the common position frame.");
        output.Clear();
        var dispatcher = AccessTools.Field(callbacks, "<>9").GetValue(null);
        foreach (var (method, succeeds, fails, expected, native) in new[] {
            ("<HandleWish>b__1_19", "bc", "xx", "「abcd」缺少预期包含的「xx」。〔第2轮〕", "'abcd' should contain 'xx' but doesn't"),
            ("<HandleWish>b__1_20", "xx", "bc", "「abcd」包含本应排除的「bc」。〔第2轮〕", "'abcd' shouldn't contain 'bc' but does"),
        })
        {
            var callback = AccessTools.DeclaredMethod(callbacks, method);
            Check(PatchProcessor.GetCurrentInstructions(callback).Any(op => op.Calls(Hook("ContainmentMismatch"))),
                "An original string-test callback was missed.");
            fixture.Patch(callback, transpiler: new HarmonyMethod(EndingFixture(nameof(CaptureWishDiagnosticCalls))) { priority = Priority.Last });
            int count = output.Count;
            var input = new System.Text.StringBuilder("abcd");
            callback.Invoke(dispatcher, new object[] { input, succeeds });
            Check(output.Count == count, "A successful string test unexpectedly opened a popup.");
            callback.Invoke(dispatcher, new object[] { input, fails });
            Check(output.Count == count + 1 && output[count] == (chinese ? expected : native), "String-test values or original condition changed.");
        }

        var recipes = XRL.World.Tinkering.TinkerData._TinkerRecipes;
        var gameState = The.Game.ObjectGameState;
        try
        {
            output.Clear();
            The.Game.ObjectGameState = new Dictionary<string, object>();
            Wishing.HandleWish(who, "gates");
            Check(output.Count == 1 && (chinese
                ? output[0].Contains("未找到 2 点环线。") && output[0].Contains("未找到 3 点环线。") && output[0].Contains("未找到 4 点环线。")
                    && output[0].Contains("未找到横跨连线。") && output[0].EndsWith("未找到传送门区域。〔第2轮〕")
                : output[0] == "No 2-rings found!\n\nNo 3-rings found!\n\nNo 4-rings found!\n\nNo secants found!\n\nNo gate zones found!\n"),
                "The original gate report changed empty sections or final punctuation.");

            output.Clear();
            var zone = new Zone(4, 5) { ZoneID = "JoppaWorld.10.20.1.0.13" };
            who.Physics = new Physics { ParentObject = who, _CurrentCell = zone.GetCell(2, 3) };
            Wishing.HandleWish(who, "testzoneparse");
            Check(output.Single() == (chinese
                ? "区域 ID：JoppaWorld.10.20.1.0.13\n解析成功：是\n世界：JoppaWorld\n世界地图横坐标：10\n世界地图纵坐标：20\n区域横坐标：1\n区域纵坐标：0\n区域层位：13\n重组后匹配：是〔第2轮〕"
                : "ZoneID: JoppaWorld.10.20.1.0.13\nParse result: true\nComponents: JoppaWorld 10 20 1 0 13\nMatch on reassemble: true"),
                "The zone parse report changed ID coordinates or boolean state: " + output.Single());
            Check((string)Render("CellObjects", "{{C|物件}}", " at ", "stock cell", who)
                == (chinese ? "{{C|物件}}位于2,3。格内对象：。〔第2轮〕" : "{{C|物件}} at stock cell"),
                "The original cell-object log lost the colored name or cell coordinates.");
            foreach (string name in new[] { "{{Y|样例一}}", "{{G|样例二}}" })
            {
                var occupant = new GameObject { GenderName = "neuter", PronounSetName = "", Render = new Render { DisplayName = name } };
                occupant.Render.ParentObject = occupant;
                occupant.SetBlueprint(new GameObjectBlueprint { Name = "FixtureOccupant", Tags = new Dictionary<string, string>() });
                occupant.Physics = new Physics { ParentObject = occupant, _CurrentCell = who.CurrentCell };
                who.CurrentCell.Objects.Add(occupant);
            }
            Check((string)Render("CellObjects", "{{C|物件}}", " at ", "stock cell", who)
                == (chinese ? "{{C|物件}}位于2,3。格内对象：{{Y|样例一}}、{{G|样例二}}。〔第2轮〕" : "{{C|物件}} at stock cell"),
                "The cell-object summary changed occupants, colors or order.");

            output.Clear();
            var build = new XRL.World.Tinkering.TinkerData { Blueprint = "[fixture]", Type = "Build", DisplayName = "{{Y|Build}}", Tier = 3 };
            var mod = new XRL.World.Tinkering.TinkerData { Blueprint = "[fixture]", Type = "Mod", DisplayName = "{{C|Mod}}",
                Category = "Test", Cost = "25", Ingredient = "TEST", DescriptionLineCount = 4 };
            XRL.World.Tinkering.TinkerData._TinkerRecipes = new() { build, mod };
            Wishing.HandleWish(who, "showrecipes");
            Wishing.HandleWish(who, "showmodrecipes");
            Wishing.HandleWish(who, "findduplicaterecipes");
            XRL.World.Tinkering.TinkerData._TinkerRecipes.Remove(mod);
            Wishing.HandleWish(who, "findduplicaterecipes");
            Check(output.Count == 4 && output[0].Contains("{{Y|Build}}") && output[0].Contains("{{C|Mod}}")
                && output[0].Contains(chinese ? "成本：\n材料：NULL" : "Cost: \nIngredient: NULL")
                && !output[1].Contains("{{Y|Build}}") && output[1].Contains(chinese ? "描述行数：4〔第2轮〕" : "DescriptionLineCount: 4")
                && output[1].Contains(chinese ? "成本：25\n材料：TEST" : "Cost: 25\nIngredient: TEST")
                && output[2] == (chinese ? "[fixture]（2）〔第2轮〕\n" : "[fixture] (2)\n")
                && output[3] == (chinese ? "未发现重复配方。〔第2轮〕" : "no duplicate recipes found"),
                "Recipe reports changed filtering, fields, duplicates or English fallback.");
        }
        finally
        {
            XRL.World.Tinkering.TinkerData._TinkerRecipes = recipes;
            The.Game.ObjectGameState = gameState;
        }

        using var line = TextBuilder.Get();
        Render("GateCount", line, 19);
        Check(line.ToString() == (chinese ? "以上共有 19 个传送门区域：\n\n" : "19 total gate zones in the above:\n\n"),
            "The original gate total format changed: " + line);
        line.Clear();
        Render("Weather", line, false, "3-9", "N|W", null, 7, "W", -21L);
        Check(line.ToString() == (chinese
            ? "有天气：否\n风速：3-9\n风向集合：N|W\n持续时间：\n当前风速：7\n当前风向：W\n下次风况变化：-21〔第2轮〕"
            : "HasWeather: false\nWindSpeed: 3-9\nWindDirections: N|W\nWindDuration: \nCurrentWindSpeed: 7\nCurrentWindDirection: W\nNextWindChange: +-21\n"),
            "Weather lost the original wind direction or signed delay.");
        line.Clear();
        Render("NamingChance", line, 45, "{{Y|物件}}〔第2轮〕");
        Check(line.ToString() == (chinese ? "45：{{Y|物件}}&y〔第2轮〕\n" : "45: {{Y|物件}}〔第2轮〕&y\n"), "Naming report lost the color reset.");
        var modInfo = (ModInfo)FormatterServices.GetUninitializedObject(typeof(ModInfo));
        modInfo.ID = "Fixture";
        modInfo.Path = "x:/foo";
        modInfo.IsScripting = true;
        Check((string)Render("ModMetadata", "raw mod findings", modInfo) == (chinese
            ? "找到模组\nID：Fixture\n无创意工坊 ID\n路径：x:/foo\n包含脚本〔第2轮〕" : "raw mod findings"), "The mod details changed its ID or path.");
        modInfo.WorkshopInfo = new SteamWorkshopInfo { WorkshopId = 4294967297UL };
        modInfo.Path = null;
        modInfo.IsScripting = false;
        Check((string)Render("ModMetadata", "raw mod findings", modInfo) == (chinese
            ? "找到模组\nID：Fixture\n创意工坊 ID：4294967297\n无文件路径〔第2轮〕" : "raw mod findings"),
            "The mod report truncated a Workshop ID or omitted its missing path text.");
        var snapshot = new HistoryKit.HistoricEntitySnapshot();
        snapshot.properties.Add("name", "{{G|Fixture}}");
        snapshot.listProperties.Add("history", new List<string> { "one", "two" });
        string rendered = (string)Render("Snapshot", snapshot);
        Check(chinese ? rendered.StartsWith("---快照---") && rendered.Contains("列表属性")
            && rendered.Contains("| name = {{G|Fixture}}") && rendered.Contains("| one| two") && rendered.EndsWith("〔第2轮〕")
            : rendered == snapshot.ToString(), "Historic snapshot lost native property data or ordering.");
        Console.WriteLine("Structured wish reports: gates, zone parse, recipes, duplicates, weather, names, mods, snapshot, and coordinates.");
    }

    private sealed class ReportAction : OngoingAction { }
    private static List<string> populationClipboard;
    private static List<string> populationProgress;

    private static void CapturePopulationClipboard(string text) => populationClipboard.Add(text);
    private static void CapturePopulationProgress(string text, bool wait) => populationProgress.Add(text);
    private static void CapturePopulationLoad(string text, Action work, bool show)
        => diagnosticLoad = (text, work.Method.Name, show);

    private static IEnumerable<CodeInstruction> CapturePopulationOutputs(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var op in instructions)
        {
            if (op.operand is MethodInfo method)
            {
                if (method.DeclaringType == typeof(Popup) && method.Name == nameof(Popup.Show))
                    op.operand = EndingFixture(nameof(CaptureWishDetails));
                else if (method.DeclaringType == typeof(ClipboardHelper) && method.Name == nameof(ClipboardHelper.SetClipboardData))
                    op.operand = EndingFixture(nameof(CapturePopulationClipboard));
                else if (method.DeclaringType == typeof(Loading) && method.Name == nameof(Loading.SetLoadingStatus))
                    op.operand = EndingFixture(nameof(CapturePopulationProgress));
                else if (method.DeclaringType == typeof(Loading) && method.Name == nameof(Loading.LoadTask))
                    op.operand = EndingFixture(nameof(CapturePopulationLoad));
            }
            yield return op;
        }
    }

    private static void VerifyPopulationTools(bool chinese)
    {
        var manager = typeof(PopulationManager);
        var adapter = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.PopulationToolDisplayPatch");
        var generate = AccessTools.DeclaredMethod(manager, "WishGenerate");
        var find = AccessTools.DeclaredMethod(manager, "WishFindBlueprint");
        var semantic = AccessTools.DeclaredMethod(manager, "RequireSemanticTables");
        foreach (var (method, hook, n) in new[] { (generate, "Failure", 2), (generate, "Partial", 1), (generate, "Finished", 1),
            (generate, "GenerateReport", 1), (find, "LoadingLabel", 1), (find, "FindReport", 1), (find, "TableStatus", 1), (semantic, "TableStatus", 1) })
        {
            var dest = AccessTools.DeclaredMethod(adapter, hook);
            Check(PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(dest)) == n, "A population tool lost its original display site: " + hook);
        }
        var status = AccessTools.DeclaredMethod(adapter, "TableStatus");
        Check((string)status.Invoke(null, new object[] { "Fabricating ", "DynamicSemanticTable:Test::8", "..." })
            == (chinese ? "正在构建语义表「DynamicSemanticTable:Test::8」……〔第2轮〕" : "Fabricating DynamicSemanticTable:Test::8..."),
            "Semantic table progress did not preserve the table ID.");

        var fixture = new Harmony("hallelujahjeff.qud.zh.population.fixture");
        var populations = AccessTools.Field(manager, "_Populations");
        object saved = populations.GetValue(null);
        const string known = "QudZhProbeKnown";
        var blueprints = GameObjectFactory.Factory.Blueprints;
        try
        {
            const string missing = "QudZhProbeUnknown";
            blueprints.Add(known, new GameObjectBlueprint { Name = known });
            var table = new PopulationInfo("Fixture");
            table.Items.Add(new PopulationObject(missing, "1", 1, null));
            var empty = new PopulationInfo("EmptyFixture");
            populations.SetValue(null, new Dictionary<string, PopulationInfo> { [table.Name] = table, [empty.Name] = empty });
            foreach (var method in new[] { generate, find })
                fixture.Patch(method, transpiler: new HarmonyMethod(EndingFixture(nameof(CapturePopulationOutputs))) { priority = Priority.Last });
            wishDetails = new();
            populationProgress = new();
            populationClipboard = new();
            generate.Invoke(null, new object[] { "Fixture#bad" });
            generate.Invoke(null, new object[] { "MissingFixture#3" });
            generate.Invoke(null, new object[] { "EmptyFixture#0" });
            generate.Invoke(null, new object[] { "Fixture#3" });
            string distribution = "\n" + missing + ": " + (1d).ToString("P5");
            string rawGeneration = "The population 'Fixture' distributed as follows over 3 generations;\n" + distribution;
            Check(wishDetails.SequenceEqual(chinese ? new[] { "「bad」不是有效的整数。〔第2轮〕", "未找到名为「MissingFixture」的生成表。〔第2轮〕",
                "生成表「EmptyFixture」未产生结果。〔第2轮〕", "生成表「Fixture」共运行 3 次，结果分布如下。\n" + distribution + "〔第2轮〕" }
                : new[] { "'bad' is not a valid integer.", "No table by the name 'MissingFixture' could be resolved.",
                    "The population 'EmptyFixture' did not generate any results.", rawGeneration }),
                "Population generation changed errors, distribution, counts, or fallback: " + string.Join(" | ", wishDetails));
            Check(populationClipboard.SequenceEqual(new[] { "The population 'EmptyFixture' did not generate any results.", rawGeneration })
                && populationProgress.Where(x => x != null).SequenceEqual(chinese
                    ? new[] { "正在根据 EmptyFixture 生成，已完成 100%……〔第2轮〕", "正在根据 Fixture 生成，已完成 33%……〔第2轮〕",
                        "正在根据 Fixture 生成，已完成 66%……〔第2轮〕", "正在根据 Fixture 生成，已完成 100%……〔第2轮〕" }
                    : new[] { "Generating EmptyFixture 100%...", "Generating Fixture 33%...", "Generating Fixture 66%...", "Generating Fixture 100%..." })
                && populationProgress.Count(x => x == null) == 2, "Population generation changed the progress/reset sequence or native clipboard copy.");

            wishDetails.Clear();
            populationClipboard.Clear();
            find.Invoke(null, new object[] { missing });
            find.Invoke(null, new object[] { known });
            string matches = "\nFixture: " + (1d).ToString("P5");
            string nativeMissing = $"The blueprint '{missing}' was not found in any object blueprints.\nThe blueprint '{missing}' has the approximate probability of generating at least once from the following tables;\n" + matches;
            string nativeKnown = $"The blueprint '{known}' was not found in any population tables.";
            Check(GameObjectFactory.Factory.Blueprints.ContainsKey(known) && !GameObjectFactory.Factory.Blueprints.ContainsKey(missing),
                "Blueprint test no longer distinguishes an existing asset from a missing one.");
            Check(wishDetails.SequenceEqual(chinese ? new[] { $"对象蓝图中没有找到「{missing}」。〔第2轮〕\n蓝图「{missing}」在以下生成表中至少出现一次的估算概率如下。\n" + matches + "〔第2轮〕",
                $"没有生成表会生成蓝图「{known}」。〔第2轮〕" } : new[] { nativeMissing, nativeKnown })
                && populationClipboard.SequenceEqual(new[] { nativeMissing, nativeKnown })
                && diagnosticLoad == (chinese ? "正在构建语义表……〔第2轮〕" : "Fabricating semantic tables...", "RequireSemanticTables", true),
                "Blueprint search changed probability details, missing-asset warning, original clipboard, or load callback: " + string.Join(" | ", wishDetails));
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            blueprints.Remove(known);
            populations.SetValue(null, saved);
        }
        Console.WriteLine("Population and blueprint tools: original reports, errors, progress, two clipboard copies, and loading callbacks.");
    }

    private static readonly List<(string Text, string Walking, int Power)> callToArmsWarningPopups = new();
    private static int callToArmsShakes;

    private static ScreenBuffer CallToArmsScreen(bool loadFromCurrent)
    {
        Check(loadFromCurrent, "The stock warning shake stopped using the current screen.");
        return Blank<ScreenBuffer>();
    }

    private sealed class RitualShareFixture : WaterRitualSellSecret
    {
        internal List<IBaseJournalEntry> Options;
        internal IBaseJournalEntry Sold;

        public override List<IBaseJournalEntry> GetDistinctNotes(int Amount = 3) => Options;
        public override void SellEntry(IBaseJournalEntry Entry) => Sold = Entry;
    }

    private static (string Title, string[] Options) archivedRitualPicker;
    private static int archivedRitualChoice;
    private static string archivedEngulfDirection;

    private static bool ArchivedRitualPicker(string Title, IReadOnlyList<string> Options, bool AllowEscape, bool RespectOptionNewlines,
        int MaxWidth, int DefaultSelected, ref int __result)
    {
        Check(AllowEscape && RespectOptionNewlines && MaxWidth == 60 && DefaultSelected == 0,
            "The stock ritual prompt changed its original menu settings.");
        archivedRitualPicker = (Title, Options.ToArray());
        __result = archivedRitualChoice;
        return false;
    }

    private static bool ArchivedEngulfPicker(string Label, GameObject POV, ref Cell __result)
    {
        Check(POV == null && archivedEngulfDirection == null, "The original engulf direction picker changed its inputs or repeated.");
        archivedEngulfDirection = Label;
        __result = null;
        return false;
    }

    private static void VerifyArchivedFixedOutlets(bool chinese, string directory)
    {
        using var output = new StreamWriter(Path.Combine(directory, "harmony-archived-fixed-outlets-" + (chinese ? "zh" : "en") + ".jsonl"));
        var zone = new Zone(10, 10) { ZoneID = "JoppaWorld.3.3.1.1.10" };
        GameObject At(string id, string label, int x)
        {
            var obj = CookbookObject(id, label);
            var cell = zone.GetCell(x, 4);
            cell.SetExplored();
            obj.Physics = new Physics { ParentObject = obj, _CurrentCell = cell };
            cell.Objects.Add(obj);
            return obj;
        }
        var watcher = At("Point of interest witness", "witness", 3);
        foreach (bool sultan in new[] { false, true })
        {
            string label = chinese ? sultan ? "苏丹神龛" : "神龛" : sultan ? "sultan shrine" : "shrine";
            IPart far = sultan ? new SultanShrine() : new Shrine();
            IPart near = sultan ? new SultanShrine() : new Shrine();
            far.ParentObject = At("Far shrine", label, 7);
            near.ParentObject = At("Near shrine", label, 4);
            bool Collect(IPart part, GetPointsOfInterestEvent points) => sultan
                ? ((SultanShrine)part).HandleEvent(points) : ((Shrine)part).HandleEvent(points);
            foreach (bool nearestFirst in new[] { false, true })
            {
                var points = new GetPointsOfInterestEvent { Actor = watcher, Zone = zone };
                Check(Collect(nearestFirst ? near : far, points) && points.List.Count == 1, "The first shrine did not register one point.");
                var first = points.List.Single();
                string alone = first.GetDisplayName(null);
                Check(first.Explanation == null && alone == label, "A lone shrine acquired a nearest annotation.");
                Check(Collect(nearestFirst ? far : near, points), "A competing shrine did not return normally.");
                var selected = points.List.Single();
                string shown = selected.GetDisplayName(null), here = selected.GetDisplayName(watcher);
                Check(selected.Object == near.ParentObject && selected.Explanation == "nearest"
                    && (selected == first) == nearestFirst && selected.Radius == 1 && selected.Key.StartsWith(sultan ? "Sultan Shrine " : "Shrine ")
                    && shown.Contains(chinese ? "最近" : "[nearest]") && here.Contains(chinese ? "最近" : "[nearest, here]"),
                    "The shrine choice, annotation or direction changed: " + shown + " / " + here);
                output.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { route = sultan ? "sultan" : "shrine", nearestFirst,
                    raw = selected.Explanation, alone, shown, here, distance = selected.GetDistanceTo(watcher), radius = selected.Radius }));
            }
        }

        var previous = ConversationUI.CurrentConversation;
        var ritualField = AccessTools.DeclaredField(typeof(WaterRitual), "_Record");
        var previousRitual = ritualField.GetValue(null);
        var fixture = new Harmony("hallelujahjeff.qud.zh.archive.fixed-outlets.fixture");
        try
        {
            ConversationUI.CurrentConversation = new Conversation();
            foreach (var (suspect, en, zh) in new[] { ("kendren", "a kendren", "一名肯德伦"), ("esk", "Eskhind", "埃斯金德"),
                ("kese", "Kesehind", "凯瑟欣德"), ("keh", "Keh", "凯赫"), ("unknown", "Keh", "凯赫") })
            {
                var motive = new JournalObservation { Attributes = new List<string> { "motive:" + suspect } };
                ConversationUI.CurrentConversation.State["Motive"] = motive;
                using var text = TextBuilder.Get(chinese ? "嫌疑人为=thief.name=。" : "Suspect: =thief.name=.");
                var e = new PrepareTextEvent { Text = text };
                new KithAndKinExclusion().HandleEvent(e);
                string shown = text.ToString();
                Check(shown == (chinese ? "嫌疑人为" + zh + "。" : "Suspect: " + en + ".")
                    && motive.Attributes.SequenceEqual(new[] { "motive:" + suspect }), "The native exclusion text lost its suspect or source state: " + shown);
                output.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { route = "suspect", suspect, shown }));
            }

            ritualField.SetValue(null, new WaterRitualRecord());
            fixture.Patch(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.PickOption)), prefix: new HarmonyMethod(EndingFixture(nameof(ArchivedRitualPicker))));
            var notes = new List<IBaseJournalEntry> { new JournalObservation { Text = "{{Y|first}}" }, new JournalObservation { Text = "{{G|second}}" } };
            foreach (bool secret in new[] { false, true })
            foreach (int choice in new[] { -1, 1 })
            {
                archivedRitualChoice = choice;
                archivedRitualPicker = default;
                var part = new RitualShareFixture { Secret = secret, Options = notes };
                part.Share();
                string expected = chinese ? secret ? "选择要分享的秘密：" : "选择要分享的传闻："
                    : secret ? "Choose a secret to share:" : "Choose some gossip to share:";
                Check(archivedRitualPicker.Title == expected && archivedRitualPicker.Options.SequenceEqual(notes.Select(note => note.GetShareText()))
                    && part.Sold == (choice < 0 ? null : notes[choice]), "The original water ritual changed its prompt, order or selection: " + archivedRitualPicker.Title);
                output.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { route = "ritual", secret, choice,
                    shown = archivedRitualPicker.Title, options = archivedRitualPicker.Options, sold = part.Sold != null }));
            }

            fixture.Patch(AccessTools.DeclaredMethod(typeof(IComponent<GameObject>), "PickDirection", new[] { typeof(string), typeof(GameObject) }),
                prefix: new HarmonyMethod(EndingFixture(nameof(ArchivedEngulfPicker))));
            var engulf = new Engulfing { ParentObject = watcher };
            foreach (bool command in new[] { false, true })
            {
                archivedEngulfDirection = null;
                bool result = engulf.HandleEvent(new CommandEvent { Command = command ? Engulfing.COMMAND_NAME : "FixtureOtherCommand" });
                Check(archivedEngulfDirection == (command ? chinese ? "吞覆" : "Engulf" : null) && result != command && engulf.Engulfed == null,
                    "The original engulf prompt changed its title or cancellation flow: " + archivedEngulfDirection);
                output.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { route = "engulf", command, shown = archivedEngulfDirection, result }));
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            ConversationUI.CurrentConversation = previous;
            ritualField.SetValue(null, previousRitual);
            archivedRitualPicker = default;
            archivedEngulfDirection = null;
        }
        Console.WriteLine("Archive fixed outlets: both shrine tie branches, four suspect names, secret and gossip selection, and the engulf direction prompt.");
    }

    private static Cell archiveSkillTarget;
    private static readonly List<string> archiveSkillFailures = new();

    private static bool PickArchiveSkillTarget(ref Cell __result)
    {
        __result = archiveSkillTarget;
        return false;
    }

    private static bool CaptureArchiveSkillFailure(string __0, ref bool __result)
    {
        archiveSkillFailures.Add(__0);
        __result = false;
        return false;
    }

    private static void VerifyArchivedSkillAndItemOutlets(bool chinese, string directory)
    {
        using var output = new StreamWriter(Path.Combine(directory, "harmony-archived-skill-item-" + (chinese ? "zh" : "en") + ".jsonl"));
        void Record(string loc, string test, string shown) => output.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { loc, test, shown }));
        var fixture = new Harmony("hallelujahjeff.qud.zh.archive.skill-item.fixture");
        var zone = new Zone(10, 10) { ZoneID = "JoppaWorld.3.3.1.1.10" };
        GameObject At(string id, string label, int x)
        {
            var obj = CookbookObject(id, label);
            obj.Physics = new Physics { ParentObject = obj, _CurrentCell = zone.GetCell(x, 2) };
            obj.Physics._CurrentCell.Objects.Add(obj);
            return obj;
        }
        var actor = At("archive test actor", "actor", 1);
        var target = At("archive test target", chinese ? "{{r|裂角}}" : "{{r|horn}}", 8);
        try
        {
            var component = typeof(IComponent<GameObject>);
            fixture.Patch(AccessTools.DeclaredMethod(component, "PickDestinationCell", new[] { typeof(int), typeof(AllowVis), typeof(bool),
                typeof(bool), typeof(bool), typeof(bool), typeof(PickTarget.PickStyle), typeof(string), typeof(bool), typeof(Predicate<GameObject>) }),
                prefix: new HarmonyMethod(EndingFixture(nameof(PickArchiveSkillTarget))));
            fixture.Patch(AccessTools.DeclaredMethod(component, "PickDirection", new[] { typeof(string), typeof(GameObject) }),
                prefix: new HarmonyMethod(EndingFixture(nameof(PickArchiveSkillTarget))));
            fixture.Patch(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Fail), new[] { typeof(string) }),
                prefix: new HarmonyMethod(EndingFixture(nameof(CaptureArchiveSkillFailure))));
            foreach (int range in new[] { 1, 3, 0 })
            {
                archiveSkillTarget = range == 0 ? null : target.CurrentCell;
                archiveSkillFailures.Clear();
                bool result = XRL.World.Parts.Skill.Persuasion_MenacingStare.PickStare(actor, "1d8", 0, range, null);
                string expected = range == 0 ? null : chinese ? $"目标太远了！（最远可达 {range} 格）"
                    : $"That is out of range! ({range} {(range == 1 ? "square" : "squares")})";
                Check(!result && archiveSkillFailures.SequenceEqual(expected == null ? Array.Empty<string>() : new[] { expected }),
                    "The original Menacing Stare picker changed its failure or cancellation: " + string.Join(" / ", archiveSkillFailures));
                Record("LOC-014750", range == 0 ? "cancel" : range.ToString(), archiveSkillFailures.SingleOrDefault());
            }

            target.Brain = new Brain { ParentObject = target };
            target.Flags |= 2; // A combat object for the native target predicate.
            target.Statistics = new Dictionary<string, Statistic>();
            foreach (string stat in new[] { "MA", "Level", "Hitpoints" })
                target.Statistics[stat] = new Statistic(new StatisticBlueprint { Name = stat, Minimum = 0, Maximum = 100 }) { Owner = target, _Value = 10 };
            target.Effects.Add(new XRL.World.Effects.Proselytized(actor));
            var proselytize = new XRL.World.Parts.Skill.Persuasion_Proselytize { ParentObject = actor };
            foreach (bool cancel in new[] { false, true })
            {
                archiveSkillTarget = cancel ? null : target.CurrentCell;
                archiveSkillFailures.Clear();
                string expected = cancel ? null : chinese ? "你已经劝化过{{r|裂角}}。" : "You have already proselytized " + target.t() + ".";
                Check(!proselytize.AttemptProselytization()
                    && archiveSkillFailures.SequenceEqual(expected == null ? Array.Empty<string>() : new[] { expected }),
                    "The original Proselytize picker changed its duplicate failure or cancellation: " + string.Join(" / ", archiveSkillFailures));
                Record("LOC-014751", cancel ? "cancel" : "repeat", archiveSkillFailures.SingleOrDefault());
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            archiveSkillTarget = null;
            archiveSkillFailures.Clear();
        }

        foreach (int chance in new[] { 100, 50, 80 })
        {
            var item = new RefreshAllCooldownsOnEat { ParentObject = actor, ChancePerAbility = chance };
            var examine = new GetShortDescriptionEvent { Object = actor };
            bool result = item.HandleEvent(examine);
            string expected = chance >= 100
                ? chinese ? "食用后会重置各项主动能力的冷却。" : "When eaten, each activated ability's cooldown is refreshed."
                : chinese ? $"食用后，各项主动能力都有 {chance}% 的概率重置冷却。"
                    : "When eaten, there's " + XRL.Language.Grammar.A(chance) + "% chance that each activated ability's cooldown is refreshed.";
            string shown = examine.Postfix.ToString();
            Check(result && shown.Contains("{{rules|" + expected + "}}"), "The original food inspection did not render its rules text: " + shown);
            Record("LOC-007803", chance.ToString(), shown);
        }
        foreach (var (type, zh, chance) in new[] { ("Electric", "电击", 100), ("Heat", "高温", 35),
            ((string)null, (string)null, 100), (null, null, 35), ("Modded", "modded", 50) })
        {
            var item = new ElementalDamage { ParentObject = actor, Attributes = type, Damage = "1d4", Chance = chance };
            var examine = new GetShortDescriptionEvent { Object = actor };
            bool result = item.HandleEvent(examine);
            string englishType = type == null ? "" : " " + type.ToLowerInvariant();
            string chineseType = zh == null ? "" : " " + zh + " ";
            string expected = chinese ? "此武器命中时" + (chance < 100 ? $"有 {chance}% 的概率" : "") + "造成 1d4 点" + chineseType + "伤害。"
                : "This weapon deals 1d4" + englishType + " damage on hit" + (chance < 100 ? $" {chance}% of the time." : ".");
            string shown = examine.Postfix.ToString();
            Check(result && shown.Contains("{{rules|" + expected + "}}") && item.Attributes == type && item.Damage == "1d4" && item.Chance == chance,
                "The original elemental inspection did not render its rules text or changed weapon state: " + shown);
            Record("LOC-007949", (type ?? "none") + "-" + chance, shown);
        }
        Console.WriteLine("Archive skill and item outlets: skill range and duplicate failures, both cancellations, food articles, and elemental rules.");
    }

    private static string archivedTonicQuestion;
    private static bool acceptArchivedTonic;
    private static int archivedTonicPhaseCalls;

    private static bool ArchiveTonicTrueKin(ref bool __result) { __result = true; return false; }

    private static bool CaptureArchivedTonicQuestion(string __0, string __1, bool __2, ref DialogResult __result)
    {
        Check(__1 == "Sounds/UI/ui_notification" && !__2, "The stock Shade Oil popup changed its sound or escape behavior.");
        Check(archivedTonicQuestion == null, "The stock Shade Oil popup repeated.");
        archivedTonicQuestion = __0;
        __result = acceptArchivedTonic ? DialogResult.Yes : DialogResult.No;
        return false;
    }

    private static bool ObserveArchivedTonicPhase(ref bool __result)
    {
        archivedTonicPhaseCalls++;
        __result = true;
        return false;
    }

    private static void VerifyArchivedTonicAndReputation(bool chinese, string directory, XRLGame game)
    {
        using var output = new StreamWriter(Path.Combine(directory, "harmony-archived-tonic-reputation-" + (chinese ? "zh" : "en") + ".jsonl"));
        void Record(string loc, string test, string shown) => output.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { loc, test, shown }));
        var fixture = new Harmony("hallelujahjeff.qud.zh.archive.tonic-reputation.fixture");
        void Bind(MethodBase method, string prefix) => fixture.Patch(method, prefix: new HarmonyMethod(EndingFixture(prefix)));
        var factionTable = AccessTools.DeclaredField(typeof(Factions), "FactionTable");
        var previousFactions = factionTable.GetValue(null);
        var previousReputation = game.PlayerReputation;
        var previousQuests = game.Quests;
        var previousGenders = Gender.Genders;
        string questId = LandingPadsSystem.QUEST_NAME;
        try
        {
            Bind(AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.IsTrueKin)), nameof(ArchiveTonicTrueKin));
            Bind(AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowYesNo)), nameof(CaptureArchivedTonicQuestion));
            Bind(AccessTools.DeclaredMethod(typeof(ActivatedAbilities), nameof(ActivatedAbilities.TestWorldMapFailure)), nameof(ObserveArchivedTonicPhase));
            Gender.Genders = new XRL.Collections.StringMap<Gender> { ["neuter"] = new Gender("neuter", _PossessiveAdjective: "its") };
            var actor = CookbookObject("tonic-actor", "tonic actor");
            actor.AddPart(new Physics { ParentObject = actor });
            var proper = CookbookObject("tonic-maker", chinese ? "{{C|阿岚}}" : "{{C|Aran}}");
            proper.HasProperName = true;
            var held = CookbookObject("tonic-injector", chinese ? "{{g|注射器}}" : "{{g|injector}}");
            held.AddPart(new Physics { ParentObject = held })._InInventory = actor;
            Check(held.GetObjectContext() == actor, "The Shade Oil fixture did not register its carried injector.");
            var remote = CookbookObject("tonic-assistant", chinese ? "{{W|助手}}" : "{{W|assistant}}");
            foreach (var obj in new[] { actor, proper, held, remote })
            {
                obj.GenderName = "neuter";
                obj.PronounSetName = "";
            }
            var tonic = new XRL.World.Effects.ShadeOil_Tonic { Duration = 5, Object = actor };
            string tonicName = ConsoleLib.Console.ColorUtility.CapitalizeExceptFormatting(tonic.GetDescription());
            foreach (var (label, source, prefix, accept) in new[] { ("none", (GameObject)null, "", true),
                ("proper", proper, "", false), ("held", held, "your ", false), ("remote", remote, remote.a, false) })
            {
                archivedTonicQuestion = null;
                archivedTonicPhaseCalls = 0;
                acceptArchivedTonic = accept;
                tonic.FireEvent(XRL.World.Event.New("TonicAutoApplied").SetParameter("By", source));
                string expected = !chinese ? tonicName + " has been applied" + (source == null ? "" : " by " + prefix + source.ShortDisplayName)
                    + ". Do you wish to phase out immediately?" : (source == null ? "已施用" : (label == "held" ? "你的" : "")
                        + source.ShortDisplayName + "已为你施用") + "{{shade|影油}}药剂。要立即脱离相位吗？";
                Check(archivedTonicQuestion == expected && archivedTonicPhaseCalls == (accept ? 1 : 0) && tonic.Duration == 5,
                    "The Shade Oil application lost its source phrase, phase dispatch or duration: " + archivedTonicQuestion + " / " + expected);
                Record("LOC-002328", label, archivedTonicQuestion);
            }
            archivedTonicQuestion = null;
            archivedTonicPhaseCalls = 0;
            tonic.Duration = 0;
            tonic.FireEvent(XRL.World.Event.New("TonicAutoApplied"));
            Check(archivedTonicQuestion == null && archivedTonicPhaseCalls == 0, "Expired Shade Oil offered to phase.");
            Record("LOC-002328", "expired", null);

            var frogs = new Faction { Name = "fixture-frogs", DisplayName = chinese ? "{{G|青蛙议会}}" : "{{G|frog council}}", Visible = true };
            var merchants = new Faction { Name = "fixture-merchants", DisplayName = chinese ? "{{Y|行商}}" : "{{Y|merchants}}", Visible = true };
            factionTable.SetValue(null, new Dictionary<string, Faction> { [frogs.Name] = frogs, [merchants.Name] = merchants });
            string frogName = frogs.GetFormattedName(), merchantName = merchants.GetFormattedName();
            foreach (var (level, prefix, label) in new[] { (2, "Loved by ", "深受 {0} 爱戴"), (1, "Liked by ", "受到 {0} 欢迎"),
                (0, "Indifferent to ", "{0} 对你无感"), (-1, "Disliked by ", "不受 {0} 欢迎"), (-2, "Hated by ", "受到 {0} 憎恨") })
            foreach (bool met in new[] { false, true })
            {
                var requirement = new RequireReputation { Faction = frogs.Name, Value = level, Fulfilled = met };
                var choice = new GetChoiceTagEvent();
                string expected = "{{" + (met ? 'C' : 'r') + "|[" + (chinese ? string.Format(label, frogName) : prefix + frogName) + "]}}";
                Check(!requirement.HandleEvent(choice) && choice.Tag == expected && requirement.HandleEvent(new EnterElementEvent()) == met,
                    "The stock conversation reputation condition lost its tag, color or eligibility: " + choice.Tag);
                Record("LOC-010908", level + (met ? "-met" : "-unmet"), choice.Tag);
            }

            game.PlayerReputation = new Reputation();
            game.PlayerReputation.Set(frogs, 10000);
            game.PlayerReputation.Set(merchants, 0);
            var step = new QuestStep { ID = "Sanctuary Candidates" };
            var consult = new QuestStep { ID = "Consult Settlements", XP = 7, Finished = true };
            game.Quests = new XRL.Collections.StringMap<Quest> {
                [questId] = new Quest { ID = questId, StepsByID = new Dictionary<string, QuestStep> { [step.ID] = step, [consult.ID] = consult } }
            };
            var landing = new LandingPadsSystem();
            string header = chinese ? "下列派系同意庇护斯林斯族。\n" : "The following factions have agreed to provide sanctuary for the slynth.\n";
            landing.updateQuestStatus();
            Check(step.Text == header && !consult.Finished && consult.XP == 0, "The empty sanctuary list lost its heading or original quest reset.");
            Record("LOC-012357", "empty", step.Text);
            landing.candidateFactions.AddRange(new[] { merchants.Name, frogs.Name });
            landing.updateQuestStatus();
            string good = XRL.Language.TextConstants.GetGlyph("Check")?.ToString() + " {{white|" + frogName + "}}";
            string bad = XRL.Language.TextConstants.GetGlyph("Cross")?.ToString() + " {{K|" + merchantName + (chinese ? " [声望过低]}}" : " [reputation too low]}}");
            string candidates = header + "\n\n" + bad + "\n" + good;
            Check(step.Text == candidates && landing.candidateFactionsCount() == 1 && !consult.Finished,
                "The original sanctuary candidate order, glyph or thresholds changed: " + step.Text);
            Record("LOC-012357", "mixed", step.Text);
            landing.stage = 1;
            landing.candidateFactions.Clear();
            landing.updateQuestStatus();
            Check(step.Text == candidates, "Sanctuary list changed after the candidate stage.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            factionTable.SetValue(null, previousFactions);
            game.PlayerReputation = previousReputation;
            game.Quests = previousQuests;
            Gender.Genders = previousGenders;
        }
        Console.WriteLine("Archive tonic and reputation: four sources, phase answer and expiry, five reputation levels and both sanctuary candidate rows.");
    }

    private static void CallToArmsShake(ScreenBuffer buffer, int milliseconds, int frame, ConsoleLib.Console.TextConsole console)
    {
        Check(buffer != null && milliseconds == 1500 && frame == 25 && callToArmsWarningPopups.Count == 0,
            "The original screen shake changed its timing or order.");
        callToArmsShakes++;
    }

    private static void CallToArmsPopup(string message, string title, string sound, bool copyScrap, bool capitalize, bool dimBackground,
        bool logMessage, Genkit.Location2D popupLocation)
    {
        Check(title == null && sound == "Sounds/UI/ui_notification" && copyScrap && capitalize && dimBackground && logMessage
            && popupLocation == null && callToArmsShakes == 1, "The original attack warning changed its popup options.");
        callToArmsWarningPopups.Add((message, AutoAct.Setting, The.Game.GetIntGameState("GritGatePower")));
    }

    private static IEnumerable<CodeInstruction> CaptureCallToArmsWarning(IEnumerable<CodeInstruction> instructions)
    {
        var screen = AccessTools.DeclaredMethod(typeof(ScreenBuffer), nameof(ScreenBuffer.GetScrapBuffer1));
        var shake = AccessTools.DeclaredMethod(typeof(ScreenBuffer), nameof(ScreenBuffer.Shake));
        var popup = AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.Show));
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(screen))
                instruction.operand = EndingFixture(nameof(CallToArmsScreen));
            else if (instruction.Calls(shake))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = EndingFixture(nameof(CallToArmsShake));
            }
            else if (instruction.Calls(popup))
                instruction.operand = EndingFixture(nameof(CallToArmsPopup));
            yield return instruction;
        }
    }

    private static void VerifyCallToArmsWarnings(bool chinese, string directory)
    {
        var oldCore = XRLCore.Core;
        var oldAutoAct = (AutoAct._Action, AutoAct.ResumeSetting, AutoAct._ResumeAction, AutoAct.Attacking, AutoAct.Count, AutoAct.Digging,
            GameObject.AutomoveInterruptBecause, GameObject.AutomoveInterruptTurn);
        var core = Blank<XRLCore>();
        core._PlayerWalking = "";
        core.PlayerAvoid = new();
        core.Game = Blank<XRLGame>();
        core.Game.Player = new GamePlayer { _Body = CookbookObject("Grit Gate witness", "Grit Gate witness") };
        core.Game.IntGameState = new Dictionary<string, int>();
        core.Game.Turns = 71;
        var zone = new Zone(8, 8);
        var ally = CookbookObject("Grit Gate member", "Grit Gate member");
        var bystander = CookbookObject("Grit Gate visitor", "Grit Gate visitor");
        foreach (var (actor, faction, x) in new[] { (ally, "Barathrumites", 1), (bystander, "Beasts", 2) })
        {
            actor.Brain = new Brain { ParentObject = actor };
            actor.Brain.Allegiance[faction] = 100;
            actor.Physics = new Physics { ParentObject = actor, _CurrentCell = zone.GetCell(x, 1) };
            actor.CurrentCell.Objects.Add(actor);
        }
        var warning = new XRL.World.ZoneParts.ScriptCallToArms { ParentZone = zone };
        var fixture = new Harmony("hallelujahjeff.qud.zh.warning.fixture");
        try
        {
            XRLCore.Core = core;
            AutoAct._Action = AutoAct._ResumeAction = null;
            fixture.Patch(AccessTools.DeclaredMethod(typeof(XRL.World.ZoneParts.ScriptCallToArms), nameof(warning.ShowWarning)),
                transpiler: new HarmonyMethod(EndingFixture(nameof(CaptureCallToArmsWarning))) { priority = Priority.Last });
            using var receipts = new StreamWriter(Path.Combine(directory, "harmony-call-to-arms-warnings-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (string name in new[] { "{{C|Fixture}}", "Yana" })
            {
                core.Game.PlayerName = name;
                core.Game.SetIntGameState("GritGatePower", 14);
                ally.Brain.Goals.Clear();
                bystander.Brain.Goals.Clear();
                foreach (var actor in new[] { ally, bystander })
                {
                    actor.SetIntProperty("PreventIdleBehavior", 0);
                    actor.Brain.Goals.Push(new XRL.World.AI.GoalHandlers.Wait(5));
                }
                AutoAct.Setting = ".";
                AutoAct.ResumeSetting = "x";
                AutoAct.Attacking = true;
                callToArmsWarningPopups.Clear();
                callToArmsShakes = 0;
                warning.ShowWarning();
                string[] expected = chinese ? new[] {
                    "整座宅院在你四周隆隆震颤。", "墙壁吱嘎作响，松动的东西四处滑撞，尘土扬起如七彩的云。",
                    "奥索喊道：「{{W|" + name + "！快回来！}}」" + StatusMark,
                } : new[] {
                    "The whole compound rumbles around you.", "The walls creak, loose objects skid about, and dust is stirred up in iridescent clouds.",
                    "Otho yells, '{{W|" + name + "! Come back here!}}'",
                };
                Check(callToArmsWarningPopups.Select(row => row.Text).SequenceEqual(expected)
                    && callToArmsWarningPopups.All(row => row.Walking == "." && row.Power == 14),
                    "The actual attack warning lost a popup, its order or player name and colors: " + string.Join(" | ", callToArmsWarningPopups));
                int power = core.Game.GetIntGameState("GritGatePower");
                int alliedGoals = ally.Brain.Goals.Count, visitorGoals = bystander.Brain.Goals.Count;
                int allyIdle = ally.GetIntProperty("PreventIdleBehavior"), visitorIdle = bystander.GetIntProperty("PreventIdleBehavior");
                Check(!AutoAct.IsActive() && !AutoAct.Attacking && AutoAct.ResumeSetting == "" && GameObject.AutomoveInterruptTurn == core.Game.Turns
                    && power == 1000 && alliedGoals == 0 && visitorGoals == 1 && allyIdle == 1 && visitorIdle == 0,
                    "The stock attack warning changed the interruption, faction-specific goals or power state.");
                foreach (var (row, index) in callToArmsWarningPopups.Select((row, index) => (row, index)))
                    receipts.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { name, number = index + 1, text = row.Text,
                        row.Walking, priorPower = row.Power, power, alliedGoals, visitorGoals, allyIdle, visitorIdle }));
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            XRLCore.Core = oldCore;
            (AutoAct._Action, AutoAct.ResumeSetting, AutoAct._ResumeAction, AutoAct.Attacking, AutoAct.Count, AutoAct.Digging,
                GameObject.AutomoveInterruptBecause, GameObject.AutomoveInterruptTurn) = oldAutoAct;
            callToArmsWarningPopups.Clear();
            callToArmsShakes = 0;
        }
        Console.WriteLine("Call to Arms warnings: all three native popups, player markup and order before stock interruption, faction goals and power.");
    }

    private static Zone callToArmsUpperZone;
    private static readonly List<string> callToArmsBreachOrder = new();
    private static string callToArmsBreachText;

    private static List<PopulationResult> CallToArmsBreachParty(string name, string variable1, string value1,
        string variable2, string value2, string hint)
    {
        Check(name == "Templar War Party Major", "The stock script selected an unexpected party.");
        return new List<PopulationResult>();
    }

    private static PopulationResult CallToArmsBreachDebris(string name, Dictionary<string, string> vars, string defaultIfNull)
    {
        Check(name == "Rocky Debris", "The stock cave-in selected an unexpected debris table.");
        return new PopulationResult("Breach fixture debris", 1, null, null);
    }

    private static Zone CallToArmsBreachZone(Zone zone, string direction)
    {
        Check(direction == "U", "The stock cave-in did not open the zone above it.");
        return callToArmsUpperZone;
    }

    private static GameObject CallToArmsBreachObject(Cell cell, string blueprint, string context,
        List<GameObject> tracking, Action<GameObject> before, Action<GameObject> after)
    {
        if (blueprint == "OpenShaft")
        {
            Check(cell == callToArmsUpperZone.GetCell(4, 4), "The original shaft location changed.");
            callToArmsBreachOrder.Add("shaft");
        }
        else
            Check(blueprint == "Breach fixture debris", "An unexpected object reached the cave-in cell.");
        return null;
    }

    private static bool CallToArmsBreachConnections(ForceConnectionsPlus builder, Zone zone)
    {
        Check(zone == callToArmsUpperZone, "The cave-in rebuilt connections in the wrong zone.");
        callToArmsBreachOrder.Add("connections");
        return true;
    }

    private static void CallToArmsBreachShake(ScreenBuffer buffer, int milliseconds, int frame, ConsoleLib.Console.TextConsole console)
    {
        Check(buffer != null && milliseconds == 1500 && frame == 25, "The stock cave-in shake changed.");
        callToArmsBreachOrder.Add("shake");
    }

    private static void CallToArmsBreachPopup(string message, string title, string sound, bool copyScrap, bool capitalize,
        bool dimBackground, bool logMessage, Genkit.Location2D popupLocation)
    {
        Check(callToArmsBreachText == null && title == null && sound == "Sounds/UI/ui_notification" && copyScrap && capitalize
            && dimBackground && logMessage && popupLocation == null, "The original cave-in changed its popup options or repeated.");
        callToArmsBreachText = message;
        callToArmsBreachOrder.Add("popup");
    }

    private static IEnumerable<CodeInstruction> CaptureCallToArmsBreach(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var replacements = new Dictionary<MethodInfo, string>
        {
            [AccessTools.DeclaredMethod(typeof(PopulationManager), nameof(PopulationManager.Generate), Enumerable.Repeat(typeof(string), 6).ToArray())]
                = nameof(CallToArmsBreachParty),
            [AccessTools.DeclaredMethod(typeof(PopulationManager), nameof(PopulationManager.RollOneFrom))] = nameof(CallToArmsBreachDebris),
            [AccessTools.DeclaredMethod(typeof(Zone), nameof(Zone.GetZoneFromDirection), new[] { typeof(string) })] = nameof(CallToArmsBreachZone),
            [AccessTools.DeclaredMethod(typeof(Cell), nameof(Cell.AddObject), new[] { typeof(string), typeof(string), typeof(List<GameObject>),
                typeof(Action<GameObject>), typeof(Action<GameObject>) })] = nameof(CallToArmsBreachObject),
            [AccessTools.DeclaredMethod(typeof(ForceConnectionsPlus), nameof(ForceConnectionsPlus.BuildZone))] = nameof(CallToArmsBreachConnections),
            [AccessTools.DeclaredMethod(typeof(ScreenBuffer), nameof(ScreenBuffer.GetScrapBuffer1))] = nameof(CallToArmsScreen),
            [AccessTools.DeclaredMethod(typeof(ScreenBuffer), nameof(ScreenBuffer.Shake))] = nameof(CallToArmsBreachShake),
            [AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.Show))] = nameof(CallToArmsBreachPopup),
        };
        Check(replacements.Keys.All(target => code.Any(op => op.Calls(target))), "A stock cave-in fixture call was not found.");
        foreach (var op in code)
            if (op.operand is MethodInfo method && replacements.TryGetValue(method, out string sink))
            {
                op.opcode = OpCodes.Call;
                op.operand = EndingFixture(sink);
            }
        return code;
    }

    private static void VerifyCallToArmsBreach(bool chinese, string directory)
    {
        var oldCore = XRLCore.Core;
        var oldAutoAct = (AutoAct._Action, AutoAct.ResumeSetting, AutoAct._ResumeAction, AutoAct.Attacking, AutoAct.Count, AutoAct.Digging,
            GameObject.AutomoveInterruptBecause, GameObject.AutomoveInterruptTurn);
        var priorRandom = XRL.Rules.Stat.Rnd;
        var core = Blank<XRLCore>();
        core._PlayerWalking = "";
        core.PlayerAvoid = new();
        core.Game = Blank<XRLGame>();
        core.Game.Player = new GamePlayer { _Body = CookbookObject("Grit Gate witness", "Grit Gate witness") };
        core.Game.Quests = new XRL.Collections.StringMap<Quest> { ["A Call to Arms"] = new Quest() };
        core.Game.Turns = 71;
        var script = new XRL.World.ZoneParts.ScriptCallToArms { ParentZone = new Zone(9, 9) };
        script.partyLocations.Add(Genkit.Location2D.Get(4, 4));
        script.partyTypes.AddRange(new[] { "*", "F" });
        callToArmsUpperZone = new Zone(9, 9);
        var fixture = new Harmony("hallelujahjeff.qud.zh.breach.fixture");
        try
        {
            XRLCore.Core = core;
            AutoAct._Action = AutoAct._ResumeAction = null;
            fixture.Patch(AccessTools.DeclaredMethod(typeof(XRL.World.ZoneParts.ScriptCallToArms), nameof(script.spawnParties)),
                transpiler: new HarmonyMethod(EndingFixture(nameof(CaptureCallToArmsBreach))) { priority = Priority.Last });
            using var receipt = new StreamWriter(Path.Combine(directory, "harmony-call-to-arms-breach-" + (chinese ? "zh" : "en") + ".jsonl"));
            foreach (bool breach in new[] { true, false })
            {
                XRL.Rules.Stat.Rnd = new Random(19);
                AutoAct.Setting = ".";
                callToArmsBreachOrder.Clear();
                callToArmsBreachText = null;
                script.partyTypes[0] = breach ? "*" : "fixture ordinary arrival";
                script.spawnParties(0);
                string expected = chinese ? "{{r|天花板轰然坍塌，岩石倾泻而入！}}" : "{{r|The ceiling collapses and rocks come pouring in!}}";
                Check(callToArmsBreachText == (breach ? expected : null) && !AutoAct.IsActive()
                    && callToArmsBreachOrder.SequenceEqual(breach ? new[] { "popup", "shaft", "connections", "shake" } : new[] { "shake" }),
                    "The original party arrival lost its native collapse popup, trigger or event order: " + callToArmsBreachText);
                receipt.WriteLine(Newtonsoft.Json.JsonConvert.SerializeObject(new { breach, text = callToArmsBreachText, order = callToArmsBreachOrder }));
            }
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            XRLCore.Core = oldCore;
            XRL.Rules.Stat.Rnd = priorRandom;
            (AutoAct._Action, AutoAct.ResumeSetting, AutoAct._ResumeAction, AutoAct.Attacking, AutoAct.Count, AutoAct.Digging,
                GameObject.AutomoveInterruptBecause, GameObject.AutomoveInterruptTurn) = oldAutoAct;
            callToArmsUpperZone = null;
            callToArmsBreachOrder.Clear();
            callToArmsBreachText = null;
        }
        Console.WriteLine("Call to Arms breach: the original spawn branch used the native collapse popup before the shaft and shake, and normal arrival stayed silent.");
    }

    private static List<string> soundWarnings;
    private static List<string> soundMessages;

    private static AudioEntrySet MissingDiagnosticClip(string name, bool preload) => null;
    private static void CaptureSoundWarning(string message) => soundWarnings.Add(message);
    private static void CaptureSoundMessage(string text, string color, bool capitalize) => soundMessages.Add(text);

    private static IEnumerable<CodeInstruction> CaptureAudioDiagnostics(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var op in instructions)
        {
            if (op.operand is MethodInfo method)
            {
                if (method.DeclaringType == typeof(SoundManager) && method.Name == nameof(SoundManager.GetClipSet))
                    op.operand = EndingFixture(nameof(MissingDiagnosticClip));
                else if (method.DeclaringType == typeof(MetricsManager) && method.Name == nameof(MetricsManager.LogWarning))
                    op.operand = EndingFixture(nameof(CaptureSoundWarning));
                else if (method.DeclaringType == typeof(XRL.Messages.MessageQueue) && method.Name == "AddPlayerMessage")
                    op.operand = EndingFixture(nameof(CaptureSoundMessage));
            }
            yield return op;
        }
    }

    private static void VerifyAudioDiagnostics(bool chinese)
    {
        var type = typeof(SoundManager);
        var adapter = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.AudioDiagnosticsDisplayPatch");
        MethodInfo Hook(string name) => AccessTools.DeclaredMethod(adapter, name);
        MethodInfo Async(string name) => AccessTools.AsyncMoveNext(AccessTools.DeclaredMethod(type, name));
        string Render(string name, params object[] args) => (string)Hook(name).Invoke(null, args);
        var report = AccessTools.DeclaredMethod(type, nameof(SoundManager.ShowSoundLog), new[] { typeof(string) });
        var music = Async(nameof(SoundManager.SetChannelTrack));
        var effects = Async(nameof(SoundManager._PlaySound));
        var spatial = Async(nameof(SoundManager._PlayWorldSound));
        foreach (var (method, hook, count) in new[] { (report, "Header", 1), (report, "Report", 1), (report, "Row", 1),
            (music, "Track", 1), (music, "MissingTrack", 1), (effects, "AssetFailure", 2), (effects, "AssetPlayed", 1),
            (spatial, "AssetFailure", 2), (spatial, "AssetPlayed", 1) })
            Check(PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(Hook(hook))) == count,
                "The original audio display did not use its specific adapter: " + method + "/" + hook);
        Check(Render("Track", "music", ": ", "{{G|Asset: Track}}")
            == (chinese ? "声道 music 正在播放「{{G|Asset: Track}}」。〔第2轮〕" : "music: {{G|Asset: Track}}")
            && Render("MissingTrack", "ambient", ": ", "missing-track", " (Wasn't found)")
            == (chinese ? "声道 ambient 未找到曲目「missing-track」。〔第2轮〕" : "ambient: missing-track (Wasn't found)")
            && Render("AssetFailure", "{{Y|sample}}", " (invalid)")
            == (chinese ? "音效资源「{{Y|sample}}」无效。〔第2轮〕" : "{{Y|sample}} (invalid)")
            && Render("AssetPlayed", "effect/path") == (chinese ? "播放音效「effect/path」。〔第2轮〕" : "effect/path"),
            "Audio diagnostic formatting lost asset identity, colors or the original fallback.");

        var fixture = new Harmony("hallelujahjeff.qud.zh.audio-diagnostics.fixture");
        var logs = AccessTools.Field(type, "RequestLogs");
        var next = AccessTools.Field(type, "RequestLogNextIndex");
        var old = (logs.GetValue(null), next.GetValue(null), SoundManager.WriteSoundsToLog);
        try
        {
            wishDetails = new();
            soundWarnings = new();
            soundMessages = new();
            fixture.Patch(report, transpiler: new HarmonyMethod(EndingFixture(nameof(CaptureWishDiagnosticCalls))) { priority = Priority.Last });
            foreach (var method in new[] { effects, spatial })
                fixture.Patch(method, transpiler: new HarmonyMethod(EndingFixture(nameof(CaptureAudioDiagnostics))) { priority = Priority.Last });
            var data = Enumerable.Range(0, 5).Select(_ => new SoundRequestLog()).ToArray();
            var cell = new Genkit.Point2D(2, 3);
            data[0] = new SoundRequestLog { timePlayed = 7.125f, Type = SoundRequest.SoundRequestType.Spatial, Clip = "{{Y|event: one}}",
                Channel = "zone", Cell = cell, Crossfade = true, CrossfadeDuration = 9f, Volume = 0.7f, LowPass = 0.75f,
                Pitch = 1.15f, PitchVariance = 0.2f, Effect = SoundRequest.SoundEffectType.FullPanRightToLeft };
            data[4] = new SoundRequestLog { timePlayed = 3.5f, Type = SoundRequest.SoundRequestType.Music, Clip = "track: two", Channel = null };
            logs.SetValue(null, data);
            next.SetValue(null, 1);
            Check(SoundManager.ShowSoundLog("3"), "The native soundlog wish stopped reporting success.");
            var log = wishDetails.Single();
            string display = $"时间：{data[0].timePlayed:#.###}　资源：{{{{Y|event: one}}}}（空间音效／zone）\n"
                + $"  音量：{data[0].Volume}　低通：{data[0].LowPass}　音高：{data[0].Pitch}　音高变化：{data[0].PitchVariance}"
                + $"　淡入淡出：开／9　效果：{data[0].Effect}　位置：{cell}";
            Check(chinese ? log.StartsWith("最近3条声音请求\n\n" + display + "\n", StringComparison.Ordinal)
                && log.Contains("资源：track: two（音乐／）") && log.Contains("淡入淡出：关／12") && log.EndsWith("〔第2轮〕")
                : log == "Log of last 3 sounds:\n\n" + data[0] + "\n" + data[4] + "\n",
                "Soundlog changed ring order, blank slots, asset color, or audio parameters: " + log);
            next.SetValue(null, 4);
            SoundManager.ShowSoundLog("1");
            Check(wishDetails[1] == (chinese ? "最近1条声音请求\n\n〔第2轮〕" : "Log of last 1 sounds:\n\n"),
                "An empty soundlog added a row or dropped its request count.");

            SoundManager.WriteSoundsToLog = false;
            SoundManager._PlaySound("fixture/quiet", 0.4f).GetAwaiter().GetResult();
            Check(soundMessages.Count == 0 && soundWarnings.Count == 0, "The muted diagnostic flag emitted a missing sound warning.");
            SoundManager.WriteSoundsToLog = true;
            SoundManager._PlaySound("fixture: ordinary", 0.4f).GetAwaiter().GetResult();
            SoundManager._PlayWorldSound("fixture: spatial", 0.3f, 0.8f, 1f, 0.2f, cell).GetAwaiter().GetResult();
            Check(soundMessages.SequenceEqual(chinese ? new[] { "未找到音效资源「fixture: ordinary」。〔第2轮〕", "未找到音效资源「fixture: spatial」。〔第2轮〕" }
                : new[] { "fixture: ordinary (missing)", "fixture: spatial (missing)" })
                && soundWarnings.SequenceEqual(new[] { "Missing sound: fixture: ordinary", "Missing sound: fixture: spatial" }),
                "Missing sound paths changed their warnings, identifiers or diagnostic condition.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            logs.SetValue(null, old.Item1);
            next.SetValue(null, old.Item2);
            SoundManager.WriteSoundsToLog = old.WriteSoundsToLog;
        }
        Console.WriteLine("Audio diagnostics: original soundlog in ring order, exact clip and track frames, and native missing sound exits.");
    }

    private static void CaptureStatDebugMessage(XRL.Messages.MessageQueue queue, string text) => wishDetails.Add(text);

    private static IEnumerable<CodeInstruction> CaptureStatDebugOutput(IEnumerable<CodeInstruction> instructions)
    {
        var add = AccessTools.DeclaredMethod(typeof(XRL.Messages.MessageQueue), "Add", new[] { typeof(string) });
        foreach (var op in instructions)
        {
            if (op.Calls(add))
            {
                op.opcode = OpCodes.Call;
                op.operand = EndingFixture(nameof(CaptureStatDebugMessage));
            }
            yield return op;
        }
    }

    private static void VerifyFactoryAndStatistics(bool chinese, XRLGame game)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.factory-statistics.fixture");
        var oldEvents = XRL.World.Event.TopEvents;
        var oldPlayer = game.Player._Body;
        bool oldDebug = Options.DebugStatShift;
        const string blueprintId = "FixtureBlueprint257";
        var blueprints = GameObjectFactory.Factory.Blueprints;
        var pools = GamePartBlueprint.PartReflectionCache.CacheByType;
        var more = typeof(QuestPreviewProbe);
        var less = typeof(ReportAction);
        try
        {
            foreach (var (type, name) in new[] { (typeof(XRL.World.Event), "ShowTopEvents"), (typeof(GameObjectFactory), "HandleBlueprintXML"),
                (typeof(GameObjectFactory), "PartPoolWish"), (typeof(StatWishHandler), "ShowStatShifts") })
                fixture.Patch(AccessTools.DeclaredMethod(type, name),
                    transpiler: new HarmonyMethod(EndingFixture(nameof(CaptureWishDiagnosticCalls))) { priority = Priority.Last });
            foreach (string name in new[] { "AddShift", "RemoveShift", "UpdateShift" })
                fixture.Patch(AccessTools.DeclaredMethod(typeof(Statistic), name),
                    transpiler: new HarmonyMethod(EndingFixture(nameof(CaptureStatDebugOutput))) { priority = Priority.Last });
            wishDetails = new();
            var blueprint = new GameObjectBlueprint { Name = blueprintId, Tags = new Dictionary<string, string> { ["Fixture"] = "one & two ^ =fixture=" } };
            blueprints.Add(blueprintId, blueprint);
            GameObjectFactory.HandleBlueprintXML("absent257");
            GameObjectFactory.HandleBlueprintXML(blueprintId.ToLowerInvariant());
            string originalXml = blueprint.BlueprintXML().Replace("&", "&&").Replace("^", "^^");
            Check(wishDetails.SequenceEqual(chinese ? new[] { "未找到名为「absent257」的蓝图。〔第2轮〕", "蓝图 XML\n" + originalXml + "〔第2轮〕" }
                : new[] { "No blueprint named \"absent257\" found.", originalXml }), "Blueprint search changed the missing branch or XML escapes.");
            wishDetails.Clear();
            XRL.World.Event.TopEvents = Enumerable.Range(0, 22).ToDictionary(i => "event-" + i, i => 3 * i);
            XRL.World.Event.ShowTopEvents();
            string nativeEvents = string.Join("\n", Enumerable.Range(2, 20).Reverse()
                .Select(i => chinese ? $"event-{i}：{3 * i}〔第2轮〕" : $"event-{i}: {3 * i}"));
            Check(wishDetails.Single() == nativeEvents + (chinese ? "\n（共追踪 22 种事件）〔第2轮〕" : "\n(total tracked: 22)"),
                "The actual event report changed sorting, its top-20 limit or total.");

            wishDetails.Clear();
            var a = (GamePartBlueprint.PartReflectionCache)FormatterServices.GetUninitializedObject(typeof(GamePartBlueprint.PartReflectionCache));
            var b = (GamePartBlueprint.PartReflectionCache)FormatterServices.GetUninitializedObject(typeof(GamePartBlueprint.PartReflectionCache));
            a.Pool = new IPartPool(16);
            b.Pool = new IPartPool(8);
            b.Pool.Return(new IPart());
            pools.Add(more, a);
            pools.Add(less, b);
            GameObjectFactory.PartPoolWish();
            var poolLines = wishDetails.Single().Split('\n');
            string big = chinese ? $"{more.Name}：0/{a.Pool.Capacity}〔第2轮〕" : $"{more.Name}: 0/{a.Pool.Capacity}";
            string small = chinese ? $"{less.Name}：1/{b.Pool.Capacity}〔第2轮〕" : $"{less.Name}: 1/{b.Pool.Capacity}";
            Check(Array.IndexOf(poolLines, big) >= 0 && Array.IndexOf(poolLines, small) > Array.IndexOf(poolLines, big),
                "The actual part pool report changed count, capacity or descending order.");

            wishDetails.Clear();
            var owner = new GameObject { GenderName = "neuter", Render = new Render { DisplayName = "{{Y|Fixture}}" } };
            owner.Render.ParentObject = owner;
            owner.SetBlueprint(new GameObjectBlueprint { Name = "FixtureStat257", Tags = new Dictionary<string, string>() });
            game.Player._Body = owner;
            var stat = new Statistic(new XRL.Blueprints.StatisticBlueprint { Name = "Strength", Minimum = -100, Maximum = 100 })
                { Owner = owner, _Value = 10 };
            owner.Statistics.Add(stat.Name, stat);
            const string source = "{{C|测试来源}}";
            Options.DebugStatShift = true;
            Guid id = stat.AddShift(4, source);
            Check(stat.Bonus == 4 && stat.Penalty == 0, "Adding a diagnostic stat shift changed its value.");
            new StatWishHandler().ShowStatShifts();
            Check(stat.UpdateShift(id, -3) && stat.Bonus == 0 && stat.Penalty == 3, "Updating a diagnostic stat shift changed its value.");
            new StatWishHandler().ShowStatShifts();
            stat.RemoveShift(id);
            Options.DebugStatShift = false;
            Guid silent = stat.AddShift(2, source);
            stat.RemoveShift(silent);
            Check(stat.Bonus == 0 && stat.Penalty == 0 && (stat.Shifts == null || stat.Shifts.Count == 0) && wishDetails.Count == 5,
                "Stat shift display changed cleanup, counts or diagnostic flag.");
            string add = owner.DisplayNameOnly, remove = owner.DisplayNameOnlyDirect, debug = owner.DebugName;
            Check(wishDetails.SequenceEqual(chinese ? new[] {
                    $"调试 · 新增属性修正：{source}使{add}的力量变化了 4 点。〔第2轮〕",
                    "力量：〔第2轮〕\n  +4（来源：" + source + "）〔第2轮〕\n",
                    $"调试 · 更新属性修正：{source}对{debug}的力量修正从 4 变为 -3，变化 -7 点。〔第2轮〕",
                    "力量：〔第2轮〕\n  -3（来源：" + source + "）〔第2轮〕\n",
                    $"调试 · 移除属性修正：已撤销{source}对{remove}的力量造成的 -3 点变化。〔第2轮〕" }
                : new[] { $"DEBUG: NEW STAT SHIFT - {add}'s Strength was shifted 4 by the {source}.", "Strength:\n  +4 from " + source + "\n",
                    $"DEBUG: UPDATED STAT SHIFT - {debug}'s Strength shift was 4, now -3, change -7, from {source}.",
                    "Strength:\n  -3 from " + source + "\n", $"DEBUG: REMOVED STAT SHIFT - {remove}'s Strength was shifted -3 by the {source}." }),
                "A real stat report changed the original owner, value, source color or display order: " + string.Join(" | ", wishDetails));
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            XRL.World.Event.TopEvents = oldEvents;
            game.Player._Body = oldPlayer;
            Options.DebugStatShift = oldDebug;
            blueprints.Remove(blueprintId);
            pools.Remove(more);
            pools.Remove(less);
        }
        Console.WriteLine("Factory and statistics: original XML view, sorted part and event reports, and native stat displays with state changes.");
    }

    private static List<(string Text, string Color, bool Capitalize)> worldMessages;
    private static List<(int X, int Y, string Text, bool Markup)> worldCells;
    private static List<string> worldQueries;
    private static (string Faction, int Level, int Tier) worldEncounter;
    private static bool worldEncounterResult;
    private static int worldDraws;

    private sealed class WorldBiomeFixture : IBiome
    {
        internal int Evaluations;
        public override int GetBiomeValue(string zoneId) => ++Evaluations == 1 ? 1 : 0;
    }

    private sealed class PsychicBiomeFixture : PsychicBiome
    {
        public override int GetBiomeValue(string zoneId) => zoneId.EndsWith(".11", StringComparison.Ordinal) ? 513 : 0;
    }

    private sealed class WorldMutationFixture : MutationEntry
    {
        public override string GetDisplayName(bool WithAnnotations = false) => Name == "Test Sight" ? "{{C|试验视力}}〔本轮〕" : "试验心灵";
    }

    private static void CaptureWorldMessage(string text, string color, bool capitalize) => worldMessages.Add((text, color, capitalize));

    private static ScreenBuffer CaptureWorldCell(ScreenBuffer buffer, int x, int y, string text, bool markup)
    {
        worldCells.Add((x, y, text, markup));
        return buffer;
    }

    private static ScreenBuffer WorldDraw(ScreenBuffer buffer)
    {
        worldDraws++;
        return buffer;
    }

    private static ScreenBuffer WorldBuffer(bool current) => null;
    private static void WorldClear(ScreenBuffer buffer) { }

    private static ConsoleKeys WorldKey(bool directions, bool actions, bool wait)
        => worldDraws == 1 ? ConsoleKeys.MouseEvent : ConsoleKeys.Escape;

    private static string WorldZoneName(ZoneManager manager, string id, bool indefinite, bool definite, bool stratum, bool mutate)
    {
        worldQueries.Add(id);
        return worldQueries.Count == 1 ? "Test Place" : "Long Mod Place";
    }

    private static bool WorldEncounter(string faction, Zone zone, int level, int tier)
    {
        worldEncounter = (faction, level, tier);
        return worldEncounterResult;
    }

    private static IEnumerable<CodeInstruction> CaptureWorldReport(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var op in CapturePopulationOutputs(instructions))
        {
            if (op.operand is MethodInfo call)
            {
                string sink = call.DeclaringType == typeof(ScreenBuffer) ? call.Name switch
                {
                    nameof(ScreenBuffer.GetScrapBuffer1) => nameof(WorldBuffer),
                    nameof(ScreenBuffer.Clear) => nameof(WorldClear),
                    nameof(ScreenBuffer.WriteAt) => nameof(CaptureWorldCell),
                    nameof(ScreenBuffer.Draw) => nameof(WorldDraw),
                    _ => null,
                } : call.Name switch
                {
                    "AddPlayerMessage" => nameof(CaptureWorldMessage),
                    "getvk" => nameof(WorldKey),
                    "GetZoneDisplayName" => nameof(WorldZoneName),
                    "BuildFactionEncounter" => nameof(WorldEncounter),
                    _ => null,
                };
                if (sink != null)
                {
                    op.opcode = OpCodes.Call;
                    op.operand = EndingFixture(sink);
                }
            }
            yield return op;
        }
    }

    private static void VerifyWorldReports(bool chinese, XRLGame game)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.world-reports.fixture");
        var oldManager = game.ZoneManager;
        var oldPlayer = game.Player._Body;
        var oldSystems = game.Systems;
        var initialized = AccessTools.Field(typeof(BiomeManager), "Initialized");
        var oldInitialized = initialized.GetValue(null);
        var pool = AccessTools.Field(typeof(PsychicBiome), "Pool");
        var oldPool = pool.GetValue(null);
        var mouse = Keyboard.CurrentMouseEvent;
        var oldMouse = (mouse.Event, mouse.x, mouse.y);
        const string marker = "〔第2轮〕";
        const string place = "QudL10n.RightPanel.PresentedPlace.Test Place";
        initialized.SetValue(null, true);
        var biomes = BiomeManager.Biomes;
        bool hadPsychic = biomes.TryGetValue("Psychic", out IBiome oldPsychic);
        try
        {
            foreach (var (type, name) in new[] { (typeof(PsychicBiome), "WishRootBiomes"), (typeof(BiomeManager), "DisplaySurfaceDistribution"),
                (typeof(FindASiteDynamicQuestManager), "DynamicQuestWhere"), (typeof(FactionEncounters), "HandleFactionEncounterWish"),
                (typeof(ReclamationSystem), "WishTimer"), (typeof(GolemHamsaSelection), "WishList") })
                fixture.Patch(AccessTools.DeclaredMethod(type, name),
                    transpiler: new HarmonyMethod(EndingFixture(nameof(CaptureWorldReport))) { priority = Priority.Last });
            wishDetails = new();
            worldMessages = new();
            worldCells = new();
            worldQueries = new();
            populationClipboard = new();
            worldDraws = 0;
            var biome = new WorldBiomeFixture();
            biomes.Add("FixtureBiome258", biome);
            biomes["Psychic"] = new PsychicBiomeFixture { RootDepth = 3 };
            var mutations = new List<MutationEntry>
            {
                new WorldMutationFixture { Name = "Test Sight" }, new WorldMutationFixture { Name = "Test Mind" },
            };
            pool.SetValue(null, mutations);
            string[] expectedNames = ((PsychicBiome)biomes["Psychic"]).GetMutationsFor(513).Select(m => chinese
                ? m.GetDisplayName().Replace("〔本轮〕", "") : m.Name).ToArray();
            PsychicBiome.WishRootBiomes();
            Check(wishDetails.Single() == (chinese ? "[11]：" + string.Join("、", expectedNames) + marker + "\n[12]：" + marker
                : "[11]: " + string.Join(", ", expectedNames) + "\n[12]: "), "Psychic biome report changed depth, names or row order: " + wishDetails.Last());
            wishDetails.Clear();
            BiomeManager.DisplaySurfaceDistribution("UnknownBiome258");
            Check(wishDetails.Single() == (chinese ? "未找到名为「UnknownBiome258」的生物群系。" + marker
                : "No biome by name 'UnknownBiome258' found."), "Missing biome changed its lookup ID.");
            wishDetails.Clear();
            game.StringGameState.Add(place, "测试地点");
            game.ZoneManager = new ZoneManager(game);
            var zone = new Zone(1, 1) { ZoneWorld = "JoppaWorld" };
            game.ZoneManager.CachedZones["JoppaWorld"] = zone;
            (mouse.Event, mouse.x, mouse.y) = ("LeftClick", 0, 0);
            BiomeManager.DisplaySurfaceDistribution("FixtureBiome258");
            int total = Definitions.Width * Definitions.Height;
            int percentage = (int)(2f / total * 100f);
            Check(worldDraws == 2 && biome.Evaluations == total && worldQueries.Count == total, "Biome map changed the number of evaluations, cell queries or draws.");
            Check(worldMessages.Single() == (chinese ? $"生物群系 FixtureBiome258 的覆盖量为 2/{total}（{percentage}%）。" + marker
                : $"FixtureBiome258 biome: 2/{total}, {percentage}%.", "W", true), "Biome coverage changed its counts, color or calculation.");
            Check(worldCells.SequenceEqual(new[] { (0, 0, "1", true), (0, 0, "1", true),
                (0, 0, chinese ? "{{W|测试地点：1}}" + marker : "{{W|Test Place: 1}}", true),
                (0, 1, chinese ? $"{{{{W|Long Mod Place：{total - 1}}}}}" + marker : $"{{{{W|Long Mod Place: {total - 1}}}}}", true) }),
                "Biome map changed ordering, counts, markup or the clicked cell's name: " + string.Join(" | ", worldCells));

            game.Systems = new List<IGameSystem>();
            Check(FindASiteDynamicQuestManager.DynamicQuestWhere() && worldMessages.Count == 1, "Absent dynamic quest system emitted a report.");
            game.Systems.Add(new FindASiteDynamicQuestManager.FindASiteDynamicQuestManagerSystem
            {
                quests = new()
                {
                    new() { zoneID = "world.1.2.0.0.14", secretID = "secret-15", questID = "=fixture=" },
                    new() { zoneID = "world.3.2.0.0.10", secretID = null, questID = "quest-16" },
                },
            });
            game.Systems.Add(new ReclamationSystem { Timer = -3 });
            Check(FindASiteDynamicQuestManager.DynamicQuestWhere(), "Dynamic quest report changed the wish return value.");
            ReclamationSystem.WishTimer();
            Check(worldMessages.Skip(1).SequenceEqual((chinese ? new[]
            {
                "任务 =fixture= 位于区域 world.1.2.0.0.14，秘密 ID 为 secret-15。" + marker,
                "任务 quest-16 位于区域 world.3.2.0.0.10，秘密 ID 为 —。" + marker, "距涅斐利姆抵达还有 -3 回合。" + marker,
            } : new[] { "quest in world.1.2.0.0.14 secret id is secret-15 for quest =fixture=",
                "quest in world.3.2.0.0.10 secret id is  for quest quest-16", "Turns until nephal arrives: -3" })
                .Select(message => (message, (string)null, true))), "Quest reports changed raw IDs, report order, default color or signed timer: "
                + string.Join(" | ", worldMessages));

            var player = new GameObject();
            AccessTools.Field(typeof(Zone), "_NewTier").SetValue(zone, 4);
            player.Physics = new Physics { ParentObject = player, _CurrentCell = zone.GetCell(0, 0) };
            game.Player._Body = player;
            Match match = Regex.Match("Fixture Faction:2:17", "^([^:]+):(\\d+):(\\d+)$");
            worldEncounterResult = true;
            Check(FactionEncounters.HandleFactionEncounterWish(match) && wishDetails.Count == 0, "Successful faction encounter emitted a failure popup.");
            worldEncounterResult = false;
            Check(FactionEncounters.HandleFactionEncounterWish(match) && worldEncounter == ("Fixture Faction", 17, 2)
                && wishDetails.Single() == (chinese ? "未找到派系「Fixture Faction」的成员。" + marker : "No members found for 'Fixture Faction'."),
                "Faction report changed the original lookup, depth/tier or failure condition.");

            wishDetails.Clear();
            GolemHamsaSelection.WishList();
            const string header = "Hamsa without defined effects\n-----";
            string rawHierarchy = populationClipboard.Single();
            Check(rawHierarchy.StartsWith(header, StringComparison.Ordinal) && wishDetails.Single() == (chinese
                ? "未定义效果的哈姆萨\n-----" + rawHierarchy.Substring(header.Length) + marker : rawHierarchy),
                "Hamsa report changed clipboard contents or the original hierarchy.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            biomes.Remove("FixtureBiome258");
            if (hadPsychic)
                biomes["Psychic"] = oldPsychic;
            else
                biomes.Remove("Psychic");
            initialized.SetValue(null, oldInitialized);
            pool.SetValue(null, oldPool);
            game.ZoneManager = oldManager;
            game.Player._Body = oldPlayer;
            game.Systems = oldSystems;
            game.StringGameState.Remove(place);
            (mouse.Event, mouse.x, mouse.y) = oldMouse;
        }
        Console.WriteLine("World reports: psychic depth, biome clicks and totals, ordered quest locations, faction failure, timer and Hamsa clipboard.");
    }

    private static string feelingSampleFolder;
    private static string FeelingSamplePath(string path)
    {
        Check(path == "Trash/Text/", "Feeling samples changed their original output directory.");
        return feelingSampleFolder;
    }

    private static void CaptureAttitudePopup(string Message, string Title, string Sound, bool CopyScrap, bool Capitalize,
        bool DimBackground, bool LogMessage, Genkit.Location2D PopupLocation)
    {
        Check(!LogMessage && CopyScrap && Title == null && Sound == "Sounds/UI/ui_notification",
            "Attitude report changed its original popup channel or controls.");
        wishDetails.Add(Message);
    }

    private static IEnumerable<CodeInstruction> CaptureBrainDiagnostics(IEnumerable<CodeInstruction> instructions, MethodBase original)
    {
        foreach (var op in CaptureWorldReport(instructions))
        {
            if (op.operand is MethodInfo call && call.DeclaringType == typeof(DataManager) && call.Name == nameof(DataManager.SavePath))
                op.operand = EndingFixture(nameof(FeelingSamplePath));
            if (original.Name == nameof(Brain.HandleEvent) && op.Calls(EndingFixture(nameof(CaptureWishDetails))))
                op.operand = EndingFixture(nameof(CaptureAttitudePopup));
            yield return op;
        }
    }

    private static void VerifyBrainDiagnostics(bool chinese)
    {
        var fixture = new Harmony("hallelujahjeff.qud.zh.brain-diagnostics.fixture");
        var factory = GameObjectFactory.Factory;
        var oldBlueprints = factory.BlueprintList;
        string directory = Path.Combine(Path.GetTempPath(), "qud-zh-feelings-" + Guid.NewGuid().ToString("N"));
        feelingSampleFolder = directory + Path.DirectorySeparatorChar;
        try
        {
            var sample = AccessTools.DeclaredMethod(typeof(Brain), "WriteFeelingSamples");
            var action = AccessTools.DeclaredMethod(typeof(Brain), nameof(Brain.HandleEvent), new[] { typeof(InventoryActionEvent) });
            foreach (var target in new[] { sample, action, AccessTools.DeclaredMethod(typeof(Brain), nameof(Brain.Think)) })
                fixture.Patch(target, transpiler: new HarmonyMethod(EndingFixture(nameof(CaptureBrainDiagnostics))) { priority = Priority.Last });
            wishDetails = new();
            worldMessages = new();
            populationProgress = new();
            const string mark = "〔第2轮〕";
            var actor = new GameObject { Render = new Render { DisplayName = "{{R|Fixture actor}}" } };
            var brain = new Brain { ParentObject = actor };
            actor.Brain = brain;
            brain.Think("quiet");
            Check(worldMessages.Count == 0, "Think-out-loud text ignored the original property.");
            actor.SetIntProperty("ThinkOutLoud", 1);
            brain.Think("=fixture=");
            Check(worldMessages.Count == 1 && worldMessages[0] == (chinese ? actor.DebugName + "在想「=fixture=」。" + mark
                : actor.DebugName + " thinks: '=fixture='", null, true), "Think-out-loud lost its original actor, verbatim text or trigger.");
            long time = Calendar.TurnsPerDay * 15L;
            brain.Allegiance = new AllegianceSet { Reason = new AllyWish { Time = time }, Previous = new AllegianceSet() };
            brain.Allegiance["Fixture"] = 17;
            action.Invoke(brain, new object[] { new InventoryActionEvent { Command = "DebugShowAttitude" } });
            string englishDate = "On the " + Calendar.GetDay(time) + " of " + Calendar.GetMonth(time) + " ";
            string expectedDate = chinese ? Calendar.GetMonth(time) + "月的月中节 " : englishDate;
            Check(wishDetails.Count == 1, "The original attitude action did not open the report exactly once.");
            string report = wishDetails[0];
            Check(report.Contains((chinese ? "基础归属 ()\n" : "Base allegiance ()\n") + expectedDate
                + (chinese ? "基础归属 (Fixture-17)" : "Base allegiance (Fixture-17)"))
                && report.Contains(chinese ? "---- 归属 ---- " : "---- Allegiances ---- ")
                && report.EndsWith(chinese ? "---- 态度 ---- " + mark : "---- Opinions ---- ", StringComparison.Ordinal),
                "Attitude chronology changed its labels, date order or allegiance values: " + report);
            wishDetails.Clear();
            factory.BlueprintList = new();
            sample.Invoke(null, new object[] { false });
            sample.Invoke(null, new object[] { true });
            string[] files = { "AllFeelings.txt", "AllFeelingLevels.txt" };
            Check(wishDetails.SequenceEqual(files.Select(file => chinese ? $"已将 0 条态度样本写入{file}，目录为{feelingSampleFolder}。" + mark
                : $"0 feelings written to {file} in {feelingSampleFolder}!"))
                && files.All(file => File.Exists(Path.Combine(directory, file))) && populationProgress.SequenceEqual(new string[] { null, null }),
                "Feeling sample reports changed filenames, count, output path or clears.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            factory.BlueprintList = oldBlueprints;
            if (Directory.Exists(directory))
            {
                foreach (string file in new[] { "AllFeelings.txt", "AllFeelingLevels.txt" })
                    File.Delete(Path.Combine(directory, file));
                Directory.Delete(directory);
            }
        }
        Console.WriteLine("Brain diagnostics: conditional thoughts, native attitude chronology and both feeling sample exports.");
    }

    private static readonly Dictionary<string, GameObject> wishObjects = new();
    private static Queue<string> wishSentences;
    private static GameObject wishReward, wishAddedReward;
    private static (GameObject Kill, GameObject Inspiration) wishNaming;
    private static int wishUnlocks;

    private static GameObject WishDebugObject(string id) => wishObjects[id];
    private static bool WishDebugNaming(GameObject owner, GameObject kill, GameObject inspiration, string zone, string kind,
        int any, int same, int level, int bypass, bool force)
    {
        Check(owner == The.Player && zone == null && kind == "Wish" && any == 0 && same == 0 && level == 0 && bypass == 0 && force,
            "The naming wish changed its original operation.");
        wishNaming = (kill, inspiration);
        return true;
    }

    private static string WishDebugSentence() => wishSentences.Dequeue();
    private static IEnumerable<MutationEntry> WishNoMutations() => Array.Empty<MutationEntry>();
    private static List<Type> WishNoMutationTypes(Type type, bool cache) => new();
    private static List<Cell> WishDanceCells(Cell cell) => new();

    private static void WishGenerateDemand(RandomAltarBaetyl part, Zone zone)
        => Check(zone == The.Player.CurrentZone, "The baetyl wish changed its demand's zone.");

    private static GameObject WishGenerateReward(RandomAltarBaetyl part, string spec, int value)
    {
        Check(spec == "@Fixture Reward {tier}" && value == 100, "The baetyl wish changed the original reward specification.");
        return wishReward;
    }

    private static string WishRewardDemand(RandomAltarBaetyl part, bool caps) => caps ? "==fixture== x3" : "fixture x3";

    private static GameObject WishAddReward(Cell cell, GameObject reward, bool forced, bool system, bool ignoreGravity,
        bool noStack, bool silent, bool repaint, bool flushTransient, string direction, string type, GameObject dragging,
        GameObject actor, GameObject swap, GameObject ignore, List<GameObject> tracking, IEvent parent)
    {
        Check(cell == The.Player.CurrentCell && wishDetails.Count == 1, "The baetyl wish changed the timing of reward placement or its cell.");
        return wishAddedReward = reward;
    }

    private static void WishUnlock(AchievementInfo info)
    {
        Check(worldMessages.Count == 1 && !info.Achieved, "The achievement was unlocked outside the original message order.");
        info.Achieved = true;
        wishUnlocks++;
    }

    private static IEnumerable<CodeInstruction> CaptureLastWishes(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var op in CaptureWorldReport(instructions))
        {
            if (op.operand is MethodInfo call)
            {
                string handler = call.Name switch
                {
                    "Create" when call.DeclaringType == typeof(GameObject) => nameof(WishDebugObject),
                    nameof(ItemNaming.Opportunity) => nameof(WishDebugNaming),
                    nameof(GameText.GenerateMarkovMessageSentence) => nameof(WishDebugSentence),
                    nameof(MutationFactory.AllMutationEntries) => nameof(WishNoMutations),
                    nameof(ModManager.GetTypesAssignableFrom) => nameof(WishNoMutationTypes),
                    nameof(RandomAltarBaetyl.GenerateDemand) => nameof(WishGenerateDemand),
                    nameof(RandomAltarBaetyl.GenerateItem) => nameof(WishGenerateReward),
                    nameof(RandomAltarBaetyl.GetDemandName) => nameof(WishRewardDemand),
                    nameof(Cell.AddObject) => nameof(WishAddReward),
                    "GetLocalEmptyAdjacentCells" => nameof(WishDanceCells),
                    nameof(AchievementInfo.Unlock) => nameof(WishUnlock),
                    _ => null,
                };
                if (handler != null)
                {
                    op.opcode = OpCodes.Call;
                    op.operand = EndingFixture(handler);
                }
            }
            yield return op;
        }
    }

    private static void VerifyLastWishes(bool chinese, XRLGame game)
    {
        const string mark = "〔第2轮〕";
        var fixture = new Harmony("hallelujahjeff.qud.zh.last-wishes.fixture");
        var adapter = AccessTools.TypeByName("HallelujahJeff.QudZhWorkshopProbe.RemainingWishDisplayPatch");
        var iterator = AccessTools.EnumeratorMoveNext(AccessTools.DeclaredMethod(typeof(MarkovCorpusGenerator), "Generate_"));
        var progress = AccessTools.DeclaredMethod(adapter, "Progress");
        var stockProgress = AccessTools.DeclaredMethod(typeof(MarkovCorpusGenerator), nameof(MarkovCorpusGenerator.ProgressUpdate));
        var ops = PatchProcessor.GetCurrentInstructions(iterator);
        Check(ops.Count(op => op.Calls(stockProgress)) == 12 && Enumerable.Range(1, ops.Count - 1)
            .Count(i => ops[i].Calls(stockProgress) && ops[i - 1].Calls(progress)) == 12,
            "Corpus progress did not bind all of the original generator displays.");
        foreach (var (raw, display) in new[]
        {
            ("Downloading: https://example.invalid", "正在下载：https://example.invalid"), ("Processing book: =book=", "正在处理书籍：=book="),
            ("Processing conversation: DialogueID", "正在处理对话：DialogueID"), ("Processing manual page: 9", "正在处理手册第 9 页"),
            ("Processing quest: QuestID", "正在处理任务：QuestID"), ("Processing skill: SkillID", "正在处理技能：SkillID"),
            ("Reading: C:/data.txt", "正在读取：C:/data.txt"), ("Processing gameobject: 14", "正在处理第 14 个游戏物件"),
            ("Processing sultan: Qas", "正在处理苏丹：Qas"), ("Hotloading game configuration...", "正在热重载游戏配置……"),
            ("Generating corpus...", "正在生成语料库……"), ("Saving corpus...", "正在保存语料库……"),
        })
            Check((string)progress.Invoke(null, new object[] { raw }) == (chinese ? display + mark : raw), "Corpus progress changed: " + raw);
        Check((string)progress.Invoke(null, new object[] { "custom progress" }) == "custom progress", "Unknown corpus progress changed.");

        var oldPlayer = game.Player._Body;
        var oldState = game.StringGameState;
        var oldAchievements = AchievementManager.State;
        var oldRandom = XRL.Rules.Stat.Rnd;
        var callback = typeof(AutoAct).Module.ResolveMethod(0x0600F2AE);
        var rewardCall = AccessTools.DeclaredMethod(typeof(RandomAltarBaetyl), "HandleBaetylRewardWish", new[] { typeof(string) });
        var mutation = AccessTools.DeclaredMethod(typeof(Mutations), nameof(Mutations.WishMutation));
        try
        {
            foreach (var target in new[] { rewardCall, mutation, callback,
                AccessTools.DeclaredMethod(typeof(ItemNaming), nameof(ItemNaming.HandleItemNamingWish)),
                AccessTools.DeclaredMethod(typeof(MarkovBook), nameof(MarkovBook.WishSultanMarkov)),
                AccessTools.DeclaredMethod(typeof(DanceRitualOpponent), nameof(DanceRitualOpponent.HandleEvent), new[] { typeof(BeforeAITakingActionEvent) }),
                AccessTools.DeclaredMethod(typeof(AchievementManager.AchievementWishes), nameof(AchievementManager.AchievementWishes.DebugUnlockAnyAchievement)) })
                fixture.Patch(target, transpiler: new HarmonyMethod(EndingFixture(nameof(CaptureLastWishes))) { priority = Priority.Last });
            var zone = new Zone(1, 1) { ZoneID = "JoppaWorld.10.20.1.0.10" };
            var cell = zone.GetCell(0, 0);
            GameObject Person(string name)
            {
                var item = new GameObject { Render = new Render { DisplayName = name }, PronounSetName = "", GenderName = "neuter" };
                item.SetBlueprint(new GameObjectBlueprint { Name = name });
                item.Physics = new Physics { ParentObject = item, _CurrentCell = cell };
                return item;
            }
            var player = Person("Fixture player");
            game.Player._Body = player;
            wishDetails = new();
            worldMessages = new();
            var kill = Person(chinese ? "{{R|裂颚}}" : "{{R|snapjaw}}");
            var influence = Person(chinese ? "{{G|古树}}" : "{{G|ancient tree}}");
            wishObjects["KillFixture"] = kill;
            wishObjects["InspirationFixture"] = influence;
            Match pair = Regex.Match("itemnaming:KillFixture:InspirationFixture", "^itemnaming:([^:]+):([^:]+)$");
            Check(ItemNaming.HandleItemNamingWish(pair) && wishNaming == (kill, influence)
                && wishDetails.Single() == (chinese ? "［调试：已创建 {{R|裂颚}}，作为击杀对象。］" + mark + "\n［调试：已创建 {{G|古树}}，作为命名灵感来源。］" + mark + "\n"
                    : "[Debug: Created " + kill.DebugName + " as kill.]\n[Debug: Created " + influence.DebugName + " as InfluencedBy.]\n"),
                "The item naming wish changed selection order, names, markup or the original opportunity.");

            wishDetails.Clear();
            wishReward = influence;
            wishAddedReward = null;
            Check((bool)rewardCall.Invoke(null, new object[] { "@Fixture Reward {tier}" }) && ReferenceEquals(wishAddedReward, wishReward)
                && wishDetails.Single() == (chinese ? "为==fixture== x3生成了奖励：{{G|古树}}。" + mark
                    : "Generated " + wishReward.an() + " as reward for ==fixture== x3"), "The original baetyl reward changed its demand or object.");

            wishDetails.Clear();
            game.StringGameState = new();
            for (int i = 1; i <= 5; i++)
                game.StringGameState["*Sultan" + i + "Name*"] = "SultanToken" + i;
            wishSentences = new(new[] { "unmatched first sentence", "custom SultanToken3 =text=" });
            MarkovBook.WishSultanMarkov();
            Check(wishSentences.Count == 0 && wishDetails.Single() == (chinese
                ? "马尔可夫语料抽样\n\ncustom SultanToken3 =text=" + mark : "custom SultanToken3 =text="), "The Sultan sample changed its raw match or second draw.");

            wishDetails.Clear();
            mutation.Invoke(null, new object[] { "missing-mutation" });
            mutation.Invoke(null, new object[] { "missing-mutation:variant-19" });
            Check(wishDetails.SequenceEqual(chinese ? new[] { "未找到名为「missing-mutation」的变异。" + mark,
                "未找到名为「missing-mutation」、变体为「variant-19」的变异。" + mark } : new[]
                { "No mutation by the name 'missing-mutation' could be found.", "No mutation by the name 'missing-mutation' and variant 'variant-19' could be found." }),
                "Missing mutations changed the entered name or the variant branch.");

            var dance = new PlayerDanceRitual { ParentObject = player };
            player.AddPart(dance, DoRegistration: false);
            var opponent = Person("Angor");
            var dancer = new DanceRitualOpponent { ParentObject = opponent };
            XRL.Rules.Stat.Rnd = new Random(130);
            foreach (var (ritual, shown) in new[] { ("Attack", "进攻"), ("Mimic", "模仿"), ("Mirror", "镜像") })
            {
                dance.CurrentState = "#MakeChoice";
                dance.CurrentLeader = "Angor";
                AccessTools.Field(typeof(PlayerDanceRitual), "_Rituals").SetValue(dance, new List<RitualTypeEntry> { new(ritual, "r") });
                worldMessages.Clear();
                dancer.HandleEvent(new BeforeAITakingActionEvent());
                Check(NativeParameterReplacers.StripRoundMarks(worldMessages[0].Text)
                        == (chinese ? "&K调试：安戈尔正在行动……" : "&KDebug: Angor taking a turn...")
                    && worldMessages[0].Color == null && worldMessages[0].Capitalize
                    && worldMessages[1] == (chinese ? "&K调试：安戈尔选择了「" + shown + "」舞式。" + mark : "&KDebug: Angor chooses " + ritual, null, true)
                    && dance.CurrentState == ritual && dance.TurnsLeft == 5 && opponent.Render.ColorString == "&r"
                    && dance.PlayerMovementLog.Count == 0 && dance.OpponentMovementLog.Count == 0, "Dance choice changed the selected move, color or original reset.");
            }
            worldMessages.Clear();
            dance.CurrentState = "Attack";
            dance.TurnsLeft = 1;
            dance.StepsPassed = 6;
            dance.StepsFailed = 3;
            dancer.HandleEvent(new BeforeAITakingActionEvent());
            Check(worldMessages.Count == 2 && NativeParameterReplacers.StripRoundMarks(worldMessages[1].Text) == (chinese
                    ? "&K调试：舞蹈阶段结束，成功6步，失败3步" : "&KDebug: Dance Phase Ends Positive:6 Negative:3")
                && worldMessages[1].Color == null && worldMessages[1].Capitalize
                && dance.CurrentState == "FreeTurn" && dance.TurnsLeft == 2 && dance.StepsPassed == 0 && dance.StepsFailed == 0,
                "Dance phase lost the original counters, reset order or English text.");
            Console.WriteLine("Archived dance opponent: turn, three selected moves, phase counters, and English fallback.");

            worldMessages.Clear();
            wishUnlocks = 0;
            AchievementManager.State = new AchievementState(2);
            _ = new AchievementInfo("first_achievement", "First", "first.png", "") { Achieved = true };
            var locked = new AchievementInfo("second_achievement", "Second", "second.png", "");
            AchievementManager.AchievementWishes.DebugUnlockAnyAchievement();
            Check(locked.Achieved && wishUnlocks == 1 && worldMessages.Single().Text == (chinese
                ? "已解锁成就 second_achievement。" + mark : "Unlocked Achievement: second_achievement"), "The wish changed which achievement was unlocked.");

            worldMessages.Clear();
            var auto = Person("Fixture auto");
            auto.SetIntProperty("AutoexploreTrace", 7);
            auto.SetIntProperty("OtherProperty", 9);
            var closure = AccessTools.Field(callback.DeclaringType, "<>9").GetValue(null);
            callback.Invoke(closure, new object[] { auto });
            callback.Invoke(closure, new object[] { auto });
            Check(worldMessages.Single().Text == (chinese ? "正在重置" + auto.DebugName + "的属性 AutoexploreTrace。" + mark
                : "Resetting AutoexploreTrace on " + auto.DebugName) && !auto.TryGetIntProperty("AutoexploreTrace", out _)
                && auto.TryGetIntProperty("OtherProperty", out int value) && value == 9,
                "The original autoexplore callback reset the wrong properties or logged twice.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            game.Player._Body = oldPlayer;
            game.StringGameState = oldState;
            AchievementManager.State = oldAchievements;
            XRL.Rules.Stat.Rnd = oldRandom;
            wishObjects.Clear();
        }
        Console.WriteLine("Last wishes: 12 corpus progress outputs, named objects and rewards, Sultan sample, mutation failures, dance, achievements and autoexplore reset.");
    }

    private static void VerifyEndingDisplays(bool chinese, XRLCore core, string catalog, string auditDirectory)
    {
        const string ns = "HallelujahJeff.QudZhWorkshopProbe.";
        var endings = AccessTools.TypeByName(ns + "EndingText");
        if (endings == null)
            return;
        var present = AccessTools.Method(endings, "Present");
        VerifyClassicSummary(chinese, ns);
        VerifyScoreboards(chinese, ns);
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
            VerifyRetirementAndMenuLabels(chinese, game);
            var locale = Blank<ModInfo>();
            locale.ID = "hallelujahjeff_qud_zh_harmony_preview";
            string directory = Path.GetDirectoryName(catalog);
            WithProbeStringLayer(chinese, () => new[] { Path.Combine(directory, "QudZhBase.Strings.zh.xml") },
                () => VerifyDeathPopupHeading(chinese, game, auditDirectory),
                locale, standaloneOnly: true);
            VerifyWorkshopUploaderDisplays(chinese, catalog);
            VerifyMapEditorDisplays(chinese, catalog);
            VerifyWishDisplays(chinese, game, catalog);
            VerifyDebugToolDisplays(chinese, game, catalog);
            VerifyPerformanceAndReports(chinese, catalog);
            VerifyWishDiagnosticFrames(chinese, catalog);
            VerifyPopulationTools(chinese);
            Check(new ReportAction().GetDescription() == (chinese ? "行动" : "acting"),
                "The default action description missed its staged resource.");
            VerifyAudioDiagnostics(chinese);
            VerifyFactoryAndStatistics(chinese, game);
            VerifyWorldReports(chinese, game);
            VerifyBrainDiagnostics(chinese);
            VerifyLastWishes(chinese, game);
            VerifyThinWorldSceneText(chinese);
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
            string question = chinese ? "离开村庄就会结束游戏。\n\n请输入「终局」确认。"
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
                    $"Stock exit prompt, wait sequence, raw state or replay exit changed: {typed} / {endingQuestion} / "
                    + $"{game.DeathReason} / {game.Running} / {game.DeathCategory} / {endingDefault} / {string.Join(", ", exitingEffects)}");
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

    private static string capturedScoreboard;

    private static bool CaptureScoreDetails(string Message, ref Task __result)
    {
        capturedScoreboard = Message;
        __result = Task.CompletedTask;
        return false;
    }

    private static IEnumerable<CodeInstruction> ScoreMenuSlice(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var field = AccessTools.Field(typeof(FrameworkDataElement), nameof(FrameworkDataElement.Description));
        int nextDay = code.FindIndex(op => op.LoadsConstant("HighScoresScreen MenuOption NextDay"));
        int stop = code.FindIndex(nextDay, op => op.StoresField(field));
        Check(code.Take(stop + 1).Count(op => op.StoresField(field)) == 6, "The menu must assign all six descriptors.");
        return code.Take(stop + 1).Append(new CodeInstruction(OpCodes.Ret).MoveLabelsFrom(code[stop + 1]));
    }

    private static void VerifyScoreboards(bool chinese, string ns)
    {
        var patch = AccessTools.TypeByName(ns + "ScoreboardDisplayPatch");
        var text = AccessTools.TypeByName(ns + "ScoreboardText");
        var details = AccessTools.Method(text, "Details");
        var title = AccessTools.Method(text, "BoardTitle");
        var classic = AccessTools.Method(typeof(Scores), nameof(Scores.Show));
        var modern = AccessTools.Method(typeof(HighScoresScreen), nameof(HighScoresScreen.Show));
        var inspect = AccessTools.Method(typeof(HighScoresScreen), nameof(HighScoresScreen.SelectedInfo));
        var delete = AccessTools.AsyncMoveNext(AccessTools.Method(typeof(HighScoresScreen), nameof(HighScoresScreen.HandleDelete)));
        foreach (var (method, helper, count) in new[] {
            (classic, details, 2), (classic, AccessTools.Method(patch, "Label"), 16),
            (classic, AccessTools.Method(patch, "DeletePrompt"), 1), (classic, AccessTools.Method(patch, "GameMode"), 1),
            (classic, AccessTools.Method(patch, "NumberPair"), 3), (modern, title, 1),
            (AccessTools.Method(typeof(HighScoresRow), nameof(HighScoresRow.setData)), details, 1),
            (AccessTools.AsyncMoveNext(inspect), details, 1), (delete, details, 1),
            (AccessTools.Method(AccessTools.Inner(typeof(Scores), "<>c__DisplayClass6_1"), "<Show>b__1"), AccessTools.Method(patch, "Retry"), 1),
            (AccessTools.Method(AccessTools.Inner(typeof(XRLCore), "<>c__DisplayClass122_0"), "<BuildScore>b__1"), AccessTools.Method(patch, "Retry"), 1),
        })
            Check(PatchProcessor.GetCurrentInstructions(method).Count(op => op.Calls(helper)) == count,
                "Missing scoreboard bridge: " + method + " / " + helper.Name);

        string Run(string method, params object[] args) => (string)AccessTools.Method(patch, method).Invoke(null, args);
        string Record(params string[] lines) => string.Join("\r\n", lines);
        string Local(string zh, string en) => chinese ? zh : en;
        const string heading = "{{C|{{c|Ω}}}} Game summary for {{W|Ione}} {{C|{{c|Ω}}}}";
        const string translatedHeading = "{{C|{{c|Ω}}}} {{W|Ione}}的游戏总结 {{C|{{c|Ω}}}}";
        const string untouched = "You scored {{C|45}} points.";
        string raw = Record(heading, "", "This game ended on Friday, October 30, 2026 at 7:31:23 PM.",
            "You were bitten to death by a {{R|snapjaw}}.", "You were level {{C|1}}.", "You scored {{C|0}} points.",
            "You survived for {{C|1}} turn.", "You found {{C|1}} lair.", "You named {{C|2}} items.",
            "You generated {{C|8}} storied items.", "The most advanced artifact in your possession was a {{Y|ceremonial vibrokhopesh}}.",
            "This game was played in Roleplay mode.",
            "{{C|Ω}} Chronology for {{W|Ione}} {{C|Ω}}", untouched,
            "{{C|Ω}} Final Messages for {{W|Ione}} {{C|Ω}}", untouched, "");
        string zh = Record(translatedHeading + StatusMark, "", "本局于 2026年10月30日 19:31:23 结束。" + StatusMark,
            "你被{{R|咬颚兽}}咬死了。" + StatusMark, "你的等级为 {{C|1}}。" + StatusMark, "你获得了 {{C|0}} 分。" + StatusMark,
            "你生存了 {{C|1}} 回合。" + StatusMark, "你发现了 {{C|1}} 处巢穴。" + StatusMark, "你给 {{C|2}} 件物品取了名字。" + StatusMark,
            "你创造了 {{C|8}} 件传奇物品。" + StatusMark, "你曾拥有的最高级古物是{{Y|仪典振动卡佩什刀}}。" + StatusMark,
            "本局使用的模式为「角色扮演模式」。" + StatusMark,
            "{{C|Ω}} {{W|Ione}}的冒险年表 {{C|Ω}}" + StatusMark, untouched,
            "{{C|Ω}} {{W|Ione}}最后收到的消息 {{C|Ω}}" + StatusMark, untouched, "");
        string display = (string)details.Invoke(null, new object[] { raw });
        Check(display == Local(zh, raw) && (string)details.Invoke(null, new object[] { display }) == display
            && (string)details.Invoke(null, new object[] { "A custom heading\n" + untouched }) == "A custom heading\n" + untouched,
            "Score summary escaped its report sections, color, numbers, or original line endings: " + display);
        string slain = Record(heading, "You were killed by a snapjaw.", "You were level {{C|9}}.",
            "The most advanced artifact in your possession was a {{Y|steel}} long sword.");
        Check((string)details.Invoke(null, new object[] { slain }) == Local(
            Record(translatedHeading + StatusMark, "你被咬颚兽杀死了。" + StatusMark, "你的等级为 {{C|9}}。" + StatusMark,
                "你曾拥有的最高级古物是{{Y|钢制}} 长剑。" + StatusMark), slain),
            "Score summary failed to localize a known name or retain its inline color.");
        string custom = Record(heading, "You were killed by a {{R|Snapjaw Custom Name}}.", "You were level {{C|9}}.",
            "The most advanced artifact in your possession was an {{Y|opal sword}}.");
        Check((string)details.Invoke(null, new object[] { custom }) == Local(
            Record(translatedHeading + StatusMark, "你被{{R|Snapjaw Custom Name}}杀死了。" + StatusMark, "你的等级为 {{C|9}}。" + StatusMark,
                "你曾拥有的最高级古物是{{Y|opal sword}}。" + StatusMark), custom),
            "Score summary changed a name with no exact stock translation.");
        const string ending = "You annulled the plagues of the Gyre.\n\nThen you returned to Qud to help garden the burgeoning world.";
        string endingText = Strings._S("QudL10n.RightPanelLog.EndGame.Cause", ending);
        string withEnding = Record(heading, ending.Replace("\n", "\r\n"), "You were level {{C|9}}.");
        Check((string)details.Invoke(null, new object[] { withEnding }) == Local(
            Record(translatedHeading + StatusMark, endingText.Replace("\n", "\r\n"), "你的等级为 {{C|9}}。" + StatusMark), withEnding),
            "Score summary lost the complete two-part ending or the following level.");
        Check(Strings._T("Core GameEnd Level", "You were level {{C|=level=}}.").SetArgument("level", 16).ToString()
            == Local("你的等级为 {{C|16}}。" + StatusMark, "You were level {{C|16}}."),
            "A newly generated summary lost its native level frame.");
        Check(Run("NumberPair", "Day ", "63", " of ", "2026") == Local("2026 年第 63 天", "Day 63 of 2026")
            && Run("NumberPair", "Page ", "2", " of ", "11") == Local("第 2 页，共 11 页", "Page 2 of 11")
            && Run("GameMode", "This game was played in ", "Wander", " mode.") == Local("本局使用漫游模式。", "This game was played in Wander mode.")
            && Run("DeletePrompt", "Are you sure you want to delete this?\n\n", Local(translatedHeading + StatusMark, heading))
                == Local("确定要删除这条记录吗？\n\n" + translatedHeading + StatusMark, "Are you sure you want to delete this?\n\n" + heading),
            "Classic leaderboard parameters were lost.");
        string Board(string id) => (string)title.Invoke(null, new object[] { id });
        Check(Board("daily:2026:303") == Local("2026 年第 303 天排行", "daily for day 303 of 2026")
            && Board("weekly:2026:42") == Local("2026 年第 42 周排行", "weekly for week 42 of 2026")
            && Board("custom:region") == Local("未知榜单 custom:region", "unknown custom:region"), "Modern leaderboard range or unknown ID changed.");
        foreach (var (id, localizedTitle, en) in new[]
        {
            ("daily:2026:303", "2026 年第 303 天", "daily for day 303 of 2026"),
            ("weekly:2026:42", "2026 年第 42 周", "weekly for week 42 of 2026"),
            ("custom:region", "未知榜单 custom:region", "unknown custom:region"),
        })
            Check(LeaderboardManager.GetLeaderboardName(id) == Local(localizedTitle + StatusMark, en),
                "The original leaderboard caption changed its key format or date values: " + id);
        foreach (bool friends in new[] { false, true })
        {
            string label = Strings._T("=leaderboard|upper= =friendsOnly.if:(friends only)=")
                .SetArgument("leaderboard", Board("daily:2026:303")).SetArgument("friendsOnly", friends).ToString();
            string expected = chinese ? Board("daily:2026:303") + (friends ? "（仅好友）" : "") + StatusMark
                : "DAILY FOR DAY 303 OF 2026" + (friends ? " (friends only)" : "");
            Check(label == expected, "The leaderboard title lost the optional friends filter: " + label);
        }
        foreach (var (source, translated) in new[] {
            ("&Y>Local Scores", "&Y>本地分数"), (" &yLocal Scores", " &y本地分数"), ("&Y>Daily", "&Y>每日"),
            (" &yDaily", " &y每日"), ("&Y>Daily (friends)", "&Y>每日（好友）"), (" &yDaily (friends)", " &y每日（好友）"),
            ("Local Scores", "本地分数"), ("No high scores!", "暂无高分记录！"),
            ("This game was played in Classic mode.", "本局使用经典模式。"), ("<more...>", "<更多……>"),
            ("&Y[&WR&y - Revisit Epilogue&Y] &Y[&WD / Del&y - Delete&Y]", "&Y[&WR&y - 重访尾声&Y] &Y[&WD / Del&y - 删除&Y]"),
            ("&Y[&WD / Del&y - Delete&Y]", "&Y[&WD / Del&y - 删除&Y]"), ("loading scores...", "正在加载分数……"),
            ("<not connected to provider>", "<未连接排行榜服务>"), ("&WDown&y-next page &WUp&y-previous page", "&W↓&y-下一页 &W↑&y-上一页"),
            ("&W7&y-previous board &W9&y-next board", "&W7&y-上一榜 &W9&y-下一榜"),
        })
            Check(Run("Label", source) == Local(translated, source), "Classic scoreboard label lost control codes: " + source);
        const string retry = "An error has occurred, would you like to retry?";
        const string upload = "An error occurred while posting to the leaderbaord, would you like to try again?";
        Check(Run("Retry", retry) == Local("发生错误，要重试吗？" + StatusMark, retry)
            && Run("Retry", upload) == Local("提交排行榜分数时出错，要重试吗？" + StatusMark, upload),
            "Leaderboard retry lost the translated failure context.");

        var fixture = new Harmony("hallelujahjeff.qud.zh.scoreboard.fixture");
        var menus = new[] { HighScoresScreen.ACHIEVEMENTS, HighScoresScreen.LOCAL_SCORES, HighScoresScreen.GLOBAL_DAILY,
            HighScoresScreen.FRIENDS_DAILY, HighScoresScreen.PREVIOUS_DAY, HighScoresScreen.NEXT_DAY };
        var before = menus.Select(menu => (menu.Description, menu.Id, menu.InputCommand)).ToArray();
        bool wasFirst = HighScoresScreen.FirstShow;
        try
        {
            fixture.Patch(modern, transpiler: new HarmonyMethod(EndingFixture(nameof(ScoreMenuSlice))) { priority = Priority.Last });
            fixture.Patch(AccessTools.Method(typeof(Popup), nameof(Popup.ShowAsync)),
                prefix: new HarmonyMethod(EndingFixture(nameof(CaptureScoreDetails))));
            var screen = Blank<HighScoresScreen>();
            HighScoresScreen.FirstShow = true;
            screen.Show();
            string[] expected = chinese
                ? new[] { "成就", "历次冒险", "每日（全球）", "每日（好友）", "上一天", "下一天" }.Select(item => item + StatusMark).ToArray()
                : new[] { "Achievements", "Ended Runs", "Daily (global)", "Daily (friends)", "Previous Day", "Next Day" };
            Check(menus.Select(menu => menu.Description).SequenceEqual(expected) && !HighScoresScreen.FirstShow
                && menus.Select(menu => (menu.Id, menu.InputCommand)).SequenceEqual(before.Select(menu => (menu.Id, menu.InputCommand))),
                "The original first-open scoreboard menu lost a label or changed navigation.");
            var mode = AccessTools.Field(typeof(HighScoresScreen), "currentMode");
            mode.SetValue(screen, Enum.Parse(mode.FieldType, "Local"));
            var entry = new ScoreEntry2 { Details = raw, Name = "Ione", Level = 16, GameMode = "Classic" };
            const string rowFrame = "=score.name= :: Level =score.level= :: =score.gameMode=";
            Check(Strings._T("HighScoresRow - Top Line", rowFrame).SetArgument("score", entry).ToString()
                == Local("Ione · 16 级 · 经典模式" + StatusMark, "Ione :: Level 16 :: Classic"),
                "The score row title lost its name, level, or game mode.");
            const string deleteFrame = "Are you sure you want to delete this?\n\n=highscore=";
            Check(Strings._T("HighScoresScreen HandleDelete AreYouSure", deleteFrame)
                .SetArgument("highscore", display.Split('\n')[0].TrimEnd('\r')).ToString()
                == Local("确定要删除这条记录吗？\n\n" + translatedHeading + StatusMark, "Are you sure you want to delete this?\n\n" + heading),
                "Modern deletion failed to use the same selected record title.");
            const string traceFrame = "{{R|Error: \n=stacktrace=}}";
            Check(Strings._T("HighScoreScreen FetchLoaderboard ErrorWithStacktrace", traceFrame)
                .SetArgument("stacktrace", "Fixture.Exception").ToString()
                == Local("{{R|发生错误\nFixture.Exception}}" + StatusMark, "{{R|Error: \nFixture.Exception}}"),
                "Modern fetch failure lost its diagnostic or color.");
            capturedScoreboard = null;
            screen.SelectedInfo(new HighScoresDataElement { entry = entry });
            Check(capturedScoreboard == display && entry.Details == raw, "The original score detail popup changed a saved entry or lost text.");
        }
        finally
        {
            fixture.UnpatchAll(fixture.Id);
            HighScoresScreen.FirstShow = wasFirst;
            for (int i = 0; i < menus.Length; i++)
                menus[i].Description = before[i].Description;
            capturedScoreboard = null;
        }
        Console.WriteLine("Leaderboards: classic sites, dynamic titles, original modern menus and detail popup, records and English fallback verified.");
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
