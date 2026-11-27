namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Runtime.CompilerServices;
    using System.Text.RegularExpressions;
    using ConsoleLib.Console;
    using HarmonyLib;
    using JoppaTutorial;
    using XRL;
    using XRL.Core;
    using XRL.Language;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Effects;
    using XRL.World.Parts;
    using XRL.World.Parts.Mutation;
    using XRL.World.Parts.Skill;

    internal static class MovementMenuProjection
    {
        private const string Scope = "QudL10n.WorldExploration.MovementMenu";
        private const string Mark = "〔第2轮〕";
        private static readonly ConditionalWeakTable<GetMovementCapabilitiesEvent, Dictionary<(string Command, string Name), string>>
            Rows = new();

        private static string Local(string value) => ClassicInterfaceText.Find(Scope, value) ?? value;

        internal static void Record(GetMovementCapabilitiesEvent movement, string name, string command,
            ActivatedAbilityEntry ability, bool attack, bool stock)
        {
            if (!QuestText.IsChinese || (attack && !movement.IncludeAttacks))
                return;
            bool unavailable = ability != null && !ability.IsUsable;
            string attackLabel = !attack ? "" : unavailable ? " [attack]" : " {{W|[attack]}}";
            string toggleLabel = ability?.Toggleable != true ? "" : !ability.ToggleState ? " [toggled off]"
                : unavailable ? " [toggled on]" : " {{g|[toggled on]}}";
            string original = name + attackLabel + toggleLabel;
            string displayName = stock ? Local(name)
                : ability != null && ability.DisplayName == name ? AbilityStatusText.AbilityName(ability) : name;
            string translated = displayName + Local(attackLabel) + Local(toggleLabel);
            string key = unavailable ? original.Color("K") : original;
            var rows = Rows.GetValue(movement, _ => new Dictionary<(string, string), string>());
            if (translated == original)
                rows.Remove((command, key));
            else
            {
                translated = NativeParameterReplacers.StripRoundMarks(translated) + Mark;
                rows[(command, key)] = unavailable ? translated.Color("K") : translated;
            }
        }

        internal static string[] Present(GetMovementCapabilitiesEvent movement)
        {
            var output = movement.Descriptions.ToArray();
            if (QuestText.IsChinese && Rows.TryGetValue(movement, out var rows))
                for (int i = 0; i < output.Length && i < movement.Commands.Count; i++)
                    if (rows.TryGetValue((movement.Commands[i], output[i]), out string translated))
                        output[i] = translated;
            return output;
        }

        internal static void Clear(GetMovementCapabilitiesEvent movement) => Rows.Remove(movement);
    }

    [HarmonyPatch(typeof(GetMovementCapabilitiesEvent), nameof(GetMovementCapabilitiesEvent.Add))]
    internal static class MovementMenuEntryArchivePatch
    {
        private static void Prefix(string Description, out string __state) => __state = Description;

        private static void Postfix(GetMovementCapabilitiesEvent __instance, string Command,
            ActivatedAbilityEntry Ability, bool IsAttack, string __state)
            => MovementMenuProjection.Record(__instance, __state, Command, Ability, IsAttack, stock: false);
    }

    [HarmonyPatch(typeof(GetMovementCapabilitiesEvent), nameof(GetMovementCapabilitiesEvent.Reset))]
    internal static class MovementMenuResetArchivePatch
    {
        private static void Postfix(GetMovementCapabilitiesEvent __instance) => MovementMenuProjection.Clear(__instance);
    }

    [HarmonyPatch]
    internal static class StockMovementMenuArchivePatch
    {
        internal static readonly Type[] Producers = {
            typeof(GameObject), typeof(CyberneticsHighFidelityMatterRecompositer), typeof(CyberneticsMatterRecompositer),
            typeof(LeyShifting), typeof(RecoilAbility), typeof(Tactics_Charge), typeof(Tactics_Juke), typeof(Tactics_DeathFromAbove),
        };

        private static IEnumerable<MethodBase> TargetMethods()
            => Producers.Select(type => AccessTools.DeclaredMethod(type, nameof(GameObject.HandleEvent),
                new[] { typeof(GetMovementCapabilitiesEvent) }));

        internal static void AddStock(GetMovementCapabilitiesEvent movement, string name, string command, int order,
            ActivatedAbilityEntry ability = null, bool attack = false)
        {
            movement.Add(name, command, order, ability, attack);
            MovementMenuProjection.Record(movement, name, command, ability, attack, stock: true);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var add = AccessTools.DeclaredMethod(typeof(GetMovementCapabilitiesEvent), nameof(GetMovementCapabilitiesEvent.Add));
            var sites = code.Where(op => op.Calls(add)).ToArray();
            if (sites.Length == (original.DeclaringType == typeof(GameObject) ? 6 : 1))
                foreach (var site in sites)
                {
                    site.opcode = OpCodes.Call;
                    site.operand = AccessTools.DeclaredMethod(typeof(StockMovementMenuArchivePatch), nameof(AddStock));
                }
            return code;
        }
    }

    [HarmonyPatch(typeof(XRLCore), nameof(XRLCore.PlayerTurn))]
    internal static class PlayerTurnDisplayPatch
    {
        private const string Seed = "QudL10n.RightPanelLog.LOC-000615";
        private const string SeedControls = " {{W|C}} - Copy seed  {{W|ESC}} - Exit ";
        private static readonly Regex SeedReport = new(@"\A\n\n           (?<mode>.*?) mode\.\n\n           Turn (?<turn>[^\n]+)\n\n          World seed: (?<seed>.*?)     \n\n\n   \z");

        private static string Text(string scope, string key)
            => Strings.TryGetString(scope, key, out string value) && !string.IsNullOrEmpty(value) ? value : null;

        internal static string Label(string raw)
            => QuestText.IsChinese && PlayerTurnLabels.Scopes.TryGetValue(raw, out string scope) ? Text(scope, raw) ?? raw : raw;

        internal static string FormatSeedReport(string raw)
        {
            if (!QuestText.IsChinese || Text(Seed, "Report") is not string frame)
                return raw;
            var match = SeedReport.Match(raw);
            if (!match.Success)
                return raw;
            string mode = match.Groups["mode"].Value;
            if (mode.Length != 0 && mode != "Report" && mode != "Controls")
                mode = Text(Seed, mode) ?? mode;
            return frame.StartReplace().SetArgument("mode", NativeParameterReplacers.StripRoundMarks(mode), Silent: true)
                .SetArgument("turn", match.Groups["turn"].Value, Silent: true)
                .SetArgument("seed", match.Groups["seed"].Value, Silent: true).ToString();
        }

        internal static string FormatSeedControls(string raw)
            => QuestText.IsChinese && raw == SeedControls ? Text(Seed, "Controls") ?? raw : raw;

        private static Keys ShowSeed(string message, string prompt, string title, string payload, bool log, string copyMessage)
            => Popup.ShowBlockWithCopy(FormatSeedReport(message), FormatSeedControls(prompt), title, payload, log, copyMessage);

        internal static string[] MovementRows(GetMovementCapabilitiesEvent movement) => MovementMenuProjection.Present(movement);

        [HarmonyPriority(Priority.Last)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var label = AccessTools.Method(typeof(PlayerTurnDisplayPatch), nameof(Label));
            var seed = AccessTools.Method(typeof(Popup), nameof(Popup.ShowBlockWithCopy));
            var descriptions = AccessTools.Field(typeof(GetMovementCapabilitiesEvent), nameof(GetMovementCapabilitiesEvent.Descriptions));
            var toArray = AccessTools.Method(typeof(List<string>), nameof(List<string>.ToArray));
            var openLabels = new HashSet<int>();
            var getPoints = AccessTools.Method(typeof(GetPointsOfInterestEvent), nameof(GetPointsOfInterestEvent.GetFor));
            int collect = code.FindIndex(op => op.Calls(getPoints));
            int poiTitle = code.FindIndex(op => op.LoadsConstant("Go to which point of interest?"));
            var points = collect >= 0 && collect + 1 < code.Count && code[collect + 1].IsStloc() ? code[collect + 1].operand as LocalBuilder : null;
            var options = poiTitle >= 0 && poiTitle + 21 < code.Count && code[poiTitle + 4].IsLdloc() ? code[poiTitle + 4].operand as LocalBuilder : null;
            var hotkeys = poiTitle >= 0 && poiTitle + 21 < code.Count && code[poiTitle + 5].IsLdloc() ? code[poiTitle + 5].operand as LocalBuilder : null;
            bool bindPoi = points?.LocalType == typeof(List<PointOfInterest>) && options?.LocalType == typeof(string[])
                && hotkeys?.LocalType == typeof(char[]) && PlaceNameGenerationPatch.Unlabelled(code[poiTitle])
                && code[poiTitle + 21].LoadsConstant("CmdMoveToPointOfInterestMenu");
            for (int i = 0; i < code.Count; i++)
            {
                var op = code[i];
                if (op.operand is not MethodInfo method)
                    continue;
                if ((method.DeclaringType == typeof(PickDirection) && method.Name == nameof(PickDirection.ShowPicker))
                    || (method.DeclaringType == typeof(Popup) && method.Name == nameof(Popup.PickGameObject)))
                {
                    int precedingOpen = code.FindLastIndex(i - 1, Math.Min(i, 22), item => item.LoadsConstant("Open"));
                    if (precedingOpen >= 0)
                        openLabels.Add(precedingOpen);
                }
                if (op.Calls(seed))
                    op.operand = AccessTools.Method(typeof(PlayerTurnDisplayPatch), nameof(ShowSeed));
                if (i > 0 && op.Calls(toArray) && code[i - 1].LoadsField(descriptions))
                {
                    code[i - 1].opcode = OpCodes.Nop;
                    code[i - 1].operand = null;
                    op.opcode = OpCodes.Call;
                    op.operand = AccessTools.Method(typeof(PlayerTurnDisplayPatch), nameof(MovementRows));
                }
            }
            for (int i = 0; i < code.Count; i++)
            {
                if (bindPoi && i == poiTitle)
                {
                    yield return new CodeInstruction(OpCodes.Ldloc, points);
                    yield return new CodeInstruction(OpCodes.Ldloc, options);
                    yield return new CodeInstruction(OpCodes.Ldloc, hotkeys);
                    yield return CodeInstruction.Call(typeof(TutorialPoiDisplayPatch), nameof(TutorialPoiDisplayPatch.Bind));
                }
                var op = code[i];
                yield return op;
                if (op.opcode == OpCodes.Ldstr && op.operand is string raw &&
                    (raw == "Open" ? openLabels.Contains(i) : PlayerTurnLabels.Scopes.ContainsKey(raw)))
                    yield return new CodeInstruction(OpCodes.Call, label);
            }
        }
    }

    [HarmonyPatch]
    internal static class PointOfInterestDisplayPatch
    {
        private const string LabelScope = "QudL10n.LOC-006733";
        private const string NavigationScope = "QudL10n.WorldExploration.Navigation";

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(PointOfInterest), nameof(PointOfInterest.GetDisplayName));
            yield return AccessTools.DeclaredMethod(typeof(PointOfInterest), nameof(PointOfInterest.NavigateTo));
        }

        private static string Here(string stock) =>
            NativeParameterReplacers.StripRoundMarks(ClassicInterfaceText.Find(LabelScope, stock) ?? stock);

        private static string Annotations(string name, string open, string joined, string close, List<string> items, PointOfInterest point)
        {
            if (QuestText.IsChinese)
            {
                string first = items.Count > 0 ? items[0] : null;
                if (first == "nearest" && point.Explanation == first && (point.Key?.StartsWith("Shrine ", StringComparison.Ordinal) == true
                    || point.Key?.StartsWith("Sultan Shrine ", StringComparison.Ordinal) == true))
                    first = ClassicInterfaceText.Find("QudL10n.WorldExploration.PointOfInterest", first) ?? first;
                string display = items.Count switch
                {
                    1 => CharacterSheetText.Frame(LabelScope, "=name= [=annotation=]", ("name", name), ("annotation", first)),
                    2 => CharacterSheetText.Frame(LabelScope, "=name= [=explanation=, =direction=]",
                        ("name", name), ("explanation", first), ("direction", items[1])),
                    _ => null,
                };
                if (display != null)
                    return display;
            }
            return string.Concat(name, open, joined, close);
        }

        private static string NavigationFailure(string stock, PointOfInterest point, bool arrived)
        {
            if (!QuestText.IsChinese)
                return stock;
            string key = arrived ? point.Preposition : "MissingSite";
            if (arrived && key is not ("at" or "in"))
                return stock;
            return CharacterSheetText.Frame(NavigationScope, key, ("site", CombatNoticeText.Reference(point.DisplayName))) ?? stock;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var patch = typeof(PointOfInterestDisplayPatch);
            if (original.Name == nameof(PointOfInterest.GetDisplayName))
            {
                var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), Enumerable.Repeat(typeof(string), 4).ToArray());
                var items = AccessTools.Field(typeof(PointOfInterest), "DisplayItems");
                for (int i = 0; i < code.Count; i++)
                {
                    var op = code[i];
                    if (i > 0 && op.Calls(concat) && code[i - 1].LoadsConstant("]")
                        && PlaceNameGenerationPatch.Unlabelled(op))
                    {
                        yield return new CodeInstruction(OpCodes.Ldsfld, items);
                        yield return CodeInstruction.LoadArgument(0);
                        op.operand = AccessTools.DeclaredMethod(patch, nameof(Annotations));
                    }
                    yield return op;
                    if (op.LoadsConstant("here"))
                        yield return CodeInstruction.Call(patch, nameof(Here));
                }
                yield break;
            }

            var popup = AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowFail));
            var sentenceName = AccessTools.DeclaredMethod(typeof(PointOfInterest), nameof(PointOfInterest.GetSentenceName));
            for (int i = 0; i < code.Count; i++)
            {
                var op = code[i];
                yield return op;
                if (i < 3 || i + 4 >= code.Count || !code[i + 4].Calls(popup)
                    || op.operand is not MethodInfo method || method.DeclaringType != typeof(string) || method.Name != nameof(string.Concat)
                    || !PlaceNameGenerationPatch.Unlabelled(code[i + 1]))
                    continue;
                int start = Math.Max(0, i - 30);
                var producer = code.Skip(start).Take(i - start);
                if (!producer.Any(candidate => candidate.Calls(sentenceName)))
                    continue;
                int anchor = code.FindLastIndex(i - 1, i - start, candidate => candidate.LoadsConstant("You are already ")
                    || candidate.LoadsConstant("Somehow there seems to be no location for "));
                if (anchor < 0)
                    continue;
                yield return CodeInstruction.LoadArgument(0);
                yield return new CodeInstruction(code[anchor].LoadsConstant("You are already ") ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0);
                yield return CodeInstruction.Call(patch, nameof(NavigationFailure));
            }
        }
    }

    [HarmonyPatch]
    internal static class LostNavigationDisplayPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(ConversationUI), nameof(ConversationUI.CheckLost));
            yield return AccessTools.DeclaredMethod(typeof(Lost), nameof(Lost.HandleEvent), new[] { typeof(GetDisplayNameEvent) });
        }

        private static string Located(string stock) => QuestText.IsChinese
            ? CharacterSheetText.Frame("QudL10n.RightPanelLog.LOC-006220", "Located",
                ("speaker", CreatureNoticeText.VisibleActor(ConversationUI.Speaker))) ?? stock
            : stock;

        private static string LostAdjective(string stock) => NativeParameterReplacers.StripRoundMarks(
            ClassicInterfaceText.Find("QudL10n.Character.StatusFeedback", stock) ?? stock);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var patch = typeof(LostNavigationDisplayPatch);
            var popup = AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.Show));
            var adjective = AccessTools.DeclaredMethod(typeof(GetDisplayNameEvent), nameof(GetDisplayNameEvent.AddAdjective));
            for (int i = 0; i < code.Count; i++)
            {
                var op = code[i];
                yield return op;
                if (original.DeclaringType == typeof(Lost))
                {
                    if (i + 2 < code.Count && op.LoadsConstant("lost") && code[i + 2].Calls(adjective))
                        yield return CodeInstruction.Call(patch, nameof(LostAdjective));
                }
                else if (i > 2 && i + 8 < code.Count && code[i + 8].Calls(popup)
                    && op.operand is MethodInfo join && join.DeclaringType == typeof(string) && join.Name == nameof(string.Concat)
                    && (code[i - 1].LoadsConstant(" no longer lost.") || code[i - 2].LoadsConstant(" no longer lost."))
                    && PlaceNameGenerationPatch.Unlabelled(code[i + 1]))
                    yield return CodeInstruction.Call(patch, nameof(Located));
            }
        }
    }

    [HarmonyPatch(typeof(ExploreJoppa), nameof(ExploreJoppa.LateUpdate))]
    internal static class TutorialPoiDisplayPatch
    {
        private sealed class Selection
        {
            internal string ControlId;
        }

        private static readonly ConditionalWeakTable<ExploreJoppa, Selection> Selections = new();

        internal static void Bind(List<PointOfInterest> points, string[] options, char[] hotkeys)
        {
            if (QuestText.IsChinese && TutorialManager.currentStep is ExploreJoppa tutorial)
                BindOption(tutorial, points, options, hotkeys);
        }

        internal static void BindOption(ExploreJoppa tutorial, List<PointOfInterest> points, string[] options, char[] hotkeys)
        {
            int index = tutorial.mehmet == null ? -1 : points.FindIndex(point => point.Object == tutorial.mehmet);
            Selections.GetValue(tutorial, _ => new Selection()).ControlId = index < 0 ? null
                : "QudTextMenuItem:" + Popup.GetPopupOption(index, options, hotkeys).simpleText;
        }

        internal static string Highlight(string raw, ExploreJoppa tutorial)
            => QuestText.IsChinese && Selections.TryGetValue(tutorial, out var selection) ? selection.ControlId ?? raw : raw;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var op in instructions)
            {
                yield return op;
                if (op.LoadsConstant("QudTextMenuItem:mehmet [ne]"))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return CodeInstruction.Call(typeof(TutorialPoiDisplayPatch), nameof(Highlight));
                }
            }
        }
    }
}
