using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using XRL;
using XRL.Language;
using XRL.UI;
using XRL.World;

internal static partial class QuestPreviewProbe
{
    private static void VerifyArchiveFixedLiterals(bool chinese, string catalog, string signedSites)
    {
        var routes = new Dictionary<int, MethodInfo>();
        void Bind(Type type, string adapter, params int[] tokens)
        {
            var method = AccessTools.DeclaredMethod(type, adapter);
            Check(method != null, "The archived literal display adapter is missing: " + type.Name + "::" + adapter);
            foreach (int token in tokens)
                routes.Add(token, method);
        }
        Bind(typeof(MapEditorText), "Label", 0x0600257E, 0x060025AD, 0x060025AE, 0x060025B3, 0x0600259D);
        Bind(typeof(PronounBasicSummaryPatch), "Label", 0x060064B3, 0x06006534);
        Bind(typeof(GraftekDescriptionPatch), "Description", 0x060079E5);
        Bind(typeof(ItemInteractionNoticePatch), "Translate",
            0x06009E6E, 0x06009EBD, 0x06009EED, 0x06009F48, 0x06009F4D, 0x06009F5E, 0x060063AB);
        Bind(typeof(ClassicConversationControlsPatch), "More", 0x0600D412);
        Bind(typeof(DebugStatusDisplayPatch), "Report", 0x0600054E, 0x06009680);
        Bind(typeof(DebugStatusDisplayPatch), "Wish", 0x06003C6D);
        Bind(typeof(GeometryExampleDisplayPatch), "Literal", 0x06000BBA, 0x06000BBB, 0x06000BBC, 0x06000BBD, 0x06000BBE, 0x06000BBF);
        Bind(typeof(JournalReportDisplayPatch), "Translate", 0x060027DC);
        Bind(typeof(InteractionDisplayLiteralPatch), "CompactText", 0x06002967);
        Bind(typeof(InteractionDisplayLiteralPatch), "Text", 0x06007F30, 0x06007F5B, 0x06009C51, 0x0600B7CD);
        Bind(typeof(ModUpdateQuestionPatch), "Question", 0x0600393E);
        Bind(typeof(BrainBrineNoticePatch), "Taste", 0x06003BFC);
        Bind(typeof(LibraryDonationDisplayPatch), "FixedText", 0x06007F28);
        Bind(typeof(ClassicSkillDisplayPatch), "Label", 0x06007FE7);
        Bind(typeof(ClassicJournalDisplayPatch), "Fixed", 0x0600D4E9);
        Bind(typeof(AscensionDisplayPatch), "Prompt", 0x06007550, 0x06007552, 0x06007553, 0x06007557, 0x06007558);

        var archive = JArray.Parse(File.ReadAllText(signedSites)).Cast<JObject>()
            .ToLookup(row => int.Parse((string)row["stock_token"], NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        var standalone = Blank<ModInfo>();
        standalone.ID = ScopedStringLoadPatch.ModId;
        string baseStrings = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        WithProbeStringLayer(chinese, () => new[] { baseStrings }, () =>
        {
            foreach (var (token, renderer) in routes.OrderBy(pair => pair.Key))
            {
                var method = typeof(GameObject).Module.ResolveMethod(token);
                var stock = PatchProcessor.GetOriginalInstructions(method);
                var current = PatchProcessor.GetCurrentInstructions(method);
                var offsets = FixedNoticePatch.StockOffsets(stock);
                var sites = archive[token].ToArray();
                Check(sites.Length != 0, "Missing signed archived literal method: " + method);
                int parameters = renderer.GetParameters().Length;
                foreach (var site in sites)
                {
                    string offset = (string)site["stock_offset"];
                    string scope = (string)site["scope"];
                    string raw = (string)site["key"];
                    int position = Array.IndexOf(offsets, int.Parse(offset, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                    Check(position >= 0 && stock[position].LoadsConstant(raw), $"Wrong original literal at {token:X8}:{offset}.");
                    int ordinal = stock.Take(position).Count(instruction => instruction.LoadsConstant(raw));
                    var matches = Enumerable.Range(0, current.Count).Where(i => current[i].LoadsConstant(raw)).ToArray();
                    // Some helpers append the same label later to preserve the end-of-field annotation.
                    if (renderer.DeclaringType == typeof(PronounBasicSummaryPatch))
                        matches = matches.Where(i => i + 1 < current.Count && current[i + 1].Calls(renderer)).ToArray();
                    Check(matches.Length == stock.Count(instruction => instruction.LoadsConstant(raw))
                        && current.Count > matches[ordinal] + parameters && current[matches[ordinal] + parameters].Calls(renderer),
                        $"The archived literal has no current adapter at {token:X8}:{offset}.");
                    int start = matches[ordinal];
                    var arguments = new object[parameters];
                    arguments[0] = raw;
                    for (int i = 1; i < parameters; ++i)
                    {
                        var constant = current[start + i];
                        Check(constant.opcode == OpCodes.Ldnull || constant.opcode == OpCodes.Ldstr,
                            $"The literal adapter has a dynamic argument at {token:X8}:{offset}.");
                        arguments[i] = constant.opcode == OpCodes.Ldnull ? null : constant.operand;
                    }
                    if (parameters > 1)
                        Check((string)arguments[1] == scope, $"Wrong literal scope at {token:X8}:{offset}.");
                    if (parameters > 2)
                        Check(arguments[2] == null, $"Unexpected literal alias at {token:X8}:{offset}.");
                    string shown = (string)renderer.Invoke(null, arguments);
                    string expected = raw;
                    if (chinese)
                    {
                        Check(Strings.TryGetString(scope, raw, out expected) && !string.IsNullOrEmpty(expected) && expected != raw,
                            $"Archive resource was not loaded at {token:X8}:{offset}.");
                        if (token == 0x06007552 && expected.Contains("=wait="))
                        {
                            const string wait = "Do you want to wait until the ascent is done?";
                            Check(Strings.TryGetString(scope, wait, out string question) && !string.IsNullOrEmpty(question),
                                "The quiet ascension sentence lost its wait question.");
                            expected = expected.StartReplace().SetArgument("wait", question, Silent: true).ToString();
                        }
                    }
                    Check(NativeParameterReplacers.StripRoundMarks(shown) == NativeParameterReplacers.StripRoundMarks(expected),
                        $"Wrong literal at {token:X8}:{offset}: {shown}");
                }
                Console.WriteLine($"Archive fixed literal bindings {token:X8} {sites.Length}");
            }
            VerifySharedArchiveFixedLiterals(chinese, archive);
        }, standalone, standaloneOnly: true);
    }

    private static void VerifySharedArchiveFixedLiterals(bool chinese, ILookup<int, JObject> archive)
    {
        var picker = AccessTools.DeclaredMethod(typeof(PickTarget), nameof(PickTarget.ShowPicker));
        Check(Harmony.GetPatchInfo(picker)?.Prefixes.Any(patch => patch.PatchMethod.DeclaringType == typeof(CombatTargetPickerPatch)) == true,
            "The conveyor's shared targeting picker lost its display prefix.");
        foreach (var (token, host, sink) in new[] {
            (0x060065F2, typeof(Loading), nameof(Loading.LoadTask)),
            (0x0600C2E1, typeof(PickTarget), nameof(PickTarget.ShowPicker)),
        })
        {
            var method = typeof(GameObject).Module.ResolveMethod(token);
            var original = PatchProcessor.GetOriginalInstructions(method);
            var offsets = FixedNoticePatch.StockOffsets(original);
            var sites = archive[token].ToArray();
            Check(sites.Length == (host == typeof(Loading) ? 1 : 2), "Wrong archived shared display site count: " + method);
            foreach (var site in sites)
            {
                string raw = (string)site["key"];
                string scope = (string)site["scope"];
                int offset = int.Parse((string)site["stock_offset"], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                int index = Array.IndexOf(offsets, offset);
                Check(index >= 0 && original[index].LoadsConstant(raw) && original.Skip(index + 1).Take(14)
                    .Any(op => op.operand is MethodInfo call && call.DeclaringType == host && call.Name == sink),
                    $"The original literal no longer reaches its shared display at {token:X8}:{offset:X4}.");
                string shown = raw;
                if (host == typeof(Loading))
                    shown = LoadingStatusDisplayPatch.Text(raw);
                else
                    CombatTargetPickerPatch.Prefix(ref shown);
                string expected = raw;
                if (chinese)
                    Check(Strings.TryGetString(scope, raw, out expected) && !string.IsNullOrEmpty(expected) && expected != raw,
                        "The archived shared display resource did not load: " + raw);
                Check(NativeParameterReplacers.StripRoundMarks(shown) == NativeParameterReplacers.StripRoundMarks(expected),
                    $"Wrong shared archive text at {token:X8}:{offset:X4}: {shown}");
            }
            Console.WriteLine($"Archive fixed literal bindings {token:X8} {sites.Length}");
        }
    }
}
