namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using HarmonyLib;
    using XRL.Messages;
    using XRL.Rules;
    using XRL.UI;
    using XRL.World;
    using XRL.World.AI;
    using XRL.World.AI.GoalHandlers;
    using XRL.World.Capabilities;
    using XRL.World.Parts;
    using XRL.World.Text;
    using Strings = XRL.Language.Strings;

    [HarmonyPatch(typeof(Flee), nameof(Flee.TakeAction))]
    internal static class FleeNoticePatch
    {
        private const string Scope = "QudL10n.LOC-014496";
        private const string Key = "You are fleeing from =target.exactIndefiniteName:reflexive=!";

        private static string Render(string prefix, string targetName, string suffix)
            => ClassicInterfaceText.Find(Scope, Key) is string template
                ? template.StartReplace().SetArgument("targetName", targetName, Silent: true).ToString()
                : string.Concat(prefix, targetName, suffix);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat),
                new[] { typeof(string), typeof(string), typeof(string) });
            var emit = AccessTools.DeclaredMethod(typeof(GoalHandler), nameof(GoalHandler.AddPlayerMessage),
                new[] { typeof(string), typeof(char), typeof(bool) });
            int start = code.FindIndex(op => op.LoadsConstant("You are fleeing from "));
            int line = start < 0 ? -1 : code.FindIndex(start + 1, op => op.Calls(emit));
            if (line > start + 4 && code[line - 4].LoadsConstant("!") && code[line - 3].Calls(concat)
                && code[line - 2].LoadsConstant((long)'r') && code[line - 1].LoadsConstant(1L))
                code[line - 3].operand = AccessTools.DeclaredMethod(typeof(FleeNoticePatch), nameof(Render));
            return code;
        }
    }

    [HarmonyPatch(typeof(DropOffStolenGoods), nameof(DropOffStolenGoods.MoveToDropoff))]
    internal static class DropOffStolenGoodsNoticePatch
    {
        private const string Scope = "QudL10n.LOC-014498";
        private const string Key = "=actor.Does:drop= =item.exactIndefiniteName= down =destination.exactDefiniteName=.";

        private static string Render(string[] fragments, DropOffStolenGoods goal)
        {
            if (QuestText.IsChinese && fragments.Length == 6 && fragments[1] == " " && fragments[3] == " down "
                && fragments[5] == "." && CharacterSheetText.Frame(Scope, Key,
                    ("actor", CombatNoticeText.Actor(goal.ParentObject)), ("item", fragments[2]), ("destination", fragments[4])) is string message)
                return message;
            return string.Concat(fragments);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var emit = AccessTools.DeclaredMethod(typeof(GoalHandler), nameof(GoalHandler.AddPlayerMessage),
                new[] { typeof(string), typeof(char), typeof(bool) });
            int[] sites = Enumerable.Range(3, code.Count - 3)
                .Where(i => code[i].Calls(emit) && code[i - 3].Calls(concat) && code[i - 2].LoadsConstant((long)'W')
                    && code[i - 1].LoadsConstant(1L) && PlaceNameGenerationPatch.Unlabelled(code[i - 3])).ToArray();
            if (sites.Length != 1)
                return code;
            int index = sites[0] - 3;
            code[index].operand = AccessTools.DeclaredMethod(typeof(DropOffStolenGoodsNoticePatch), nameof(Render));
            code.Insert(index, new CodeInstruction(OpCodes.Ldarg_0));
            return code;
        }
    }

    [HarmonyPatch]
    internal static class TravelFailureDisplayPatch
    {
        private const string Device = "QudL10n.ItemEquipment.DeviceFeedback";
        private const string VehicleFailure = "You can't do that here.";
        private const string GateSealed = "The gates are sealed for eternity.";
        private const string GateQuest = "The gates are secured shut until the threat to Omonporch is eliminated.";
        private const string Unresponsive = " unresponsive.";
        private const string Socket = "'s socket is sealed.";
        private const string FlightQuestion = " you're above. Are you sure you want to stop flying?";

        private static readonly HashSet<string> Failures = new(StringComparer.Ordinal) {
            VehicleFailure, GateSealed, GateQuest,
            "You can only teleport to a place you have seen before!",
            "You may only teleport into an empty square!",
            "There are no places to escape to safely!",
        };

        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (Type recipient in new[] { typeof(RunOver), typeof(CyberneticsHighFidelityMatterRecompositer),
                typeof(CyberneticsMatterRecompositer), typeof(CyberneticsCathedra) })
                yield return AccessTools.DeclaredMethod(recipient, nameof(IPart.HandleEvent), new[] { typeof(CommandEvent) });
            foreach (Type recipient in new[] { typeof(LifeGate), typeof(DeathGate), typeof(VehicleSocketSeal) })
                yield return AccessTools.DeclaredMethod(recipient, nameof(IPart.FireEvent), new[] { typeof(Event) });
            yield return AccessTools.DeclaredMethod(typeof(ForceProjector), nameof(ForceProjector.ForceProjectorActivate));
            yield return AccessTools.DeclaredMethod(typeof(ForceProjector), nameof(ForceProjector.ForceProjectorDeactivate));
        }

        private static string Failure(string raw)
        {
            string scope = raw switch {
                VehicleFailure => "QudL10n.ItemEquipment.Interaction.Vehicle",
                GateSealed or GateQuest => "QudL10n.WorldExploration.Obstructions",
                _ => "QudL10n.ItemEquipment.Interaction.Teleport",
            };
            return ClassicInterfaceText.Find(scope, raw) ?? raw;
        }

        private static string Notice(string predicate, string ending, IPart part)
        {
            if (!QuestText.IsChinese)
                return string.Concat(predicate, ending);
            return (ending == Socket
                ? CharacterSheetText.Frame(Device, "SocketSealed", ("object", CreatureNoticeText.VisibleName(part.ParentObject, shortName: true)))
                : CharacterSheetText.Frame(Device, "UnresponsiveProjector", ("object", CombatNoticeText.Name(part.ParentObject))))
                ?? string.Concat(predicate, ending);
        }

        private static string StopFlight(string prefix, string article, string pit, string suffix)
            => (QuestText.IsChinese ? CharacterSheetText.Frame("QudL10n.Character.CompanionAndImplants", "StopFlyingOverPit",
                ("pit", CombatNoticeText.Reference(pit))) : null) ?? string.Concat(prefix, article, pit, suffix);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var patch = typeof(TravelFailureDisplayPatch);
            var pair = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var four = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string), typeof(string) });
            var warning = AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.WarnYesNo));
            for (int i = 0; i < code.Count; i++)
            {
                var op = code[i];
                if (i > 0 && op.Calls(four) && code[i - 1].LoadsConstant(FlightQuestion)
                    && code.Skip(i + 1).Take(5).Any(candidate => candidate.Calls(warning)))
                    op.operand = AccessTools.DeclaredMethod(patch, nameof(StopFlight));
                if (i > 0 && op.Calls(pair) && (code[i - 1].LoadsConstant(Unresponsive) || code[i - 1].LoadsConstant(Socket))
                    && code.Skip(i + 1).Take(6).Any(candidate => candidate.operand is MethodInfo call && call.Name == "ShowFailure"))
                {
                    yield return CodeInstruction.LoadArgument(0).MoveLabelsFrom(op);
                    op.operand = AccessTools.DeclaredMethod(patch, nameof(Notice));
                }
                yield return op;
                if (op.opcode == OpCodes.Ldstr && op.operand is string raw && Failures.Contains(raw)
                    && code.Skip(i + 1).Take(6).Any(candidate => candidate.operand is MethodInfo call && call.Name is "Fail" or "ShowFailure" or "ShowFail"))
                    yield return CodeInstruction.Call(patch, nameof(Failure));
            }
        }
    }

    [HarmonyPatch]
    internal static class ShaftDisplayPatch
    {
        private const string DefaultFall = "You fall down a deep shaft!";

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(StairsDown), nameof(StairsDown.HandleEvent), new[] { typeof(ObjectEnteringCellEvent) });
            yield return AccessTools.DeclaredMethod(typeof(StairsDown), nameof(StairsDown.CheckPullDown));
        }

        private static string JumpText(string original)
            => ClassicInterfaceText.Find("QudL10n.WorldExploration.JumpPrompt", original) ?? original;

        private static string FallText(string original)
            => ClassicInterfaceText.Find(original == DefaultFall ? "StairsDown PullMessage Default" : "QudL10n.RightPanelLog.ShaftFall", original) ?? original;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            bool jump = original.Name == nameof(StairsDown.HandleEvent);
            var field = AccessTools.DeclaredField(typeof(StairsDown), jump ? nameof(StairsDown.JumpPrompt) : nameof(StairsDown.PullMessage));
            var sink = jump ? AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.WarnYesNoCancel))
                : AccessTools.DeclaredMethod(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.AddPlayerMessage),
                    new[] { typeof(string), typeof(string), typeof(bool) });
            int[] sites = Enumerable.Range(0, code.Count - 1).Where(i => code[i].LoadsField(field)
                && PlaceNameGenerationPatch.Unlabelled(code[i + 1]) && code.Skip(i + 1).Take(jump ? 4 : 3).Any(op => op.Calls(sink))).ToArray();
            if (sites.Length == 1)
                code.Insert(sites[0] + 1, CodeInstruction.Call(typeof(ShaftDisplayPatch), jump ? nameof(JumpText) : nameof(FallText)));
            return code;
        }
    }

    [HarmonyPatch]
    internal static class FlightNoticePatch
    {
        private const string Underground = "You can't fly underground!";
        private const string Panel = "QudL10n.RightPanelLog.LOC-";
        private static readonly (string Method, string Tail, string Loc)[] Routes = {
            (nameof(Flight.StartFlying), " flying.", "001201"),
            (nameof(Flight.StopFlying), " to the ground.", "001204"),
            (nameof(Flight.Land), " to the ground.", "001204"),
            (nameof(Flight.FailFlying), " to the ground.", "001209"),
        };

        private static IEnumerable<MethodBase> TargetMethods()
            => Routes.Select(route => AccessTools.DeclaredMethod(typeof(Flight), route.Method));

        private static string Refusal(string original)
            => ClassicInterfaceText.Find("QudL10n.RightPanelLog.FlightFailure", original) ?? original;

        private static string Observation(string original, GameObject actor, string loc)
        {
            string template = ClassicInterfaceText.Find(Panel + loc, "Statement");
            return template == null ? original : template.StartReplace()
                .SetArgument("actor", NativeParameterReplacers.StripRoundMarks(CombatNoticeText.Name(actor)), Silent: true).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var route = Routes.Single(item => item.Method == original.Name);
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var fail = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Fail), new[] { typeof(string) });
            var host = typeof(FlightNoticePatch);
            for (int i = 0; i < code.Count; i++)
            {
                yield return code[i];
                if (i + 1 < code.Count && route.Method == nameof(Flight.StartFlying) && code[i].LoadsConstant(Underground)
                    && code[i + 1].Calls(fail) && PlaceNameGenerationPatch.Unlabelled(code[i + 1]))
                    yield return CodeInstruction.Call(host, nameof(Refusal));
                if (i < 2 || i + 1 >= code.Count || !code[i].Calls(concat) || !code[i - 1].LoadsConstant(route.Tail)
                    || code[i - 2].operand is not MethodInfo verb || verb.DeclaringType != typeof(GameObject) || verb.Name != nameof(GameObject.Does)
                    || !PlaceNameGenerationPatch.Unlabelled(code[i + 1]) || !code.Skip(i + 1).Take(4).Any(op => op.operand is MethodInfo call
                        && call.DeclaringType == typeof(MessageQueue) && call.Name == nameof(MessageQueue.AddPlayerMessage)))
                    continue;
                yield return CodeInstruction.LoadArgument(route.Method == nameof(Flight.Land) ? 0 : 1);
                yield return new CodeInstruction(OpCodes.Ldstr, route.Loc);
                yield return CodeInstruction.Call(host, nameof(Observation));
            }
        }
    }

    [HarmonyPatch]
    internal static class MoveConfirmationPatch
    {
        private const string LiquidScope = "QudL10n.RightPanelLog.LOC-000846";
        private const string FallScope = "QudL10n.RightPanelLog.LOC-000849";
        private const string DirectionScope = "QudL10n.RightPanelLog.MoveConfirmation.DirectionInstruction";
        private const string LiquidKey = "Are you sure you want to move into =objectName1=? Move =direction2= again to confirm.";
        private const string FallKey = "Are you sure you want to drop down a level? Move =direction1= again to confirm.";
        private const string LiquidStart = "Are you sure you want to move into ";
        private const string FallStart = "Are you sure you want to drop down a level? Move ";
        private const string End = " again to confirm.";

        private static readonly MethodInfo Message = AccessTools.Method(typeof(MessageQueue), nameof(MessageQueue.AddPlayerMessage),
            new[] { typeof(string), typeof(char), typeof(bool) });
        private static readonly MethodInfo ExpandDirection = AccessTools.Method(typeof(Directions), nameof(Directions.GetExpandedDirection));
        private static readonly MethodInfo Pack = AccessTools.Method(typeof(string), nameof(string.Concat),
            new[] { typeof(string[]) });
        private static readonly MethodInfo Triple = AccessTools.Method(typeof(string), nameof(string.Concat),
            new[] { typeof(string), typeof(string), typeof(string) });

        private static MethodBase TargetMethod()
            => FixedNoticePatch.FindCaller(0x06005ED0, "XRL.World.GameObject::Move");

        private static string Instruction(string direction)
        {
            string key = direction?.ToUpperInvariant() switch
            {
                "N" => "north", "S" => "south", "E" => "east", "W" => "west",
                "NW" => "northwest", "NE" => "northeast", "SW" => "southwest", "SE" => "southeast",
                "U" or "<" => "up", "D" or ">" => "down", "." => "here", _ => "somewhere",
            };
            return Strings.TryGetString(DirectionScope, key, out string value) && !string.IsNullOrEmpty(value) ? value : null;
        }

        private static ReplaceBuilder Start(string scope, string key, string direction, string alias)
        {
            if (!QuestText.IsChinese || !Strings.TryGetString(scope, key, out string template) || string.IsNullOrEmpty(template))
                return null;
            string instruction = Instruction(direction);
            return instruction == null ? null : template.StartReplace().SetArgument(alias, instruction, Silent: true);
        }

        internal static string Liquid(string[] parts, string direction)
        {
            if (parts.Length != 5 || parts[0] != LiquidStart || parts[2] != "? Move " || parts[4] != End)
                return string.Concat(parts);
            var builder = Start(LiquidScope, LiquidKey, direction, "direction2");
            return builder?.SetArgument("objectName1", NarrativeDisplayPatch.Reference(parts[1]), Silent: true).ToString()
                ?? string.Concat(parts);
        }

        internal static string Fall(string prefix, string expanded, string suffix, string direction)
        {
            if (prefix != FallStart || suffix != End)
                return string.Concat(prefix, expanded, suffix);
            return Start(FallScope, FallKey, direction, "direction1")?.ToString() ?? string.Concat(prefix, expanded, suffix);
        }

        private static IEnumerable<(int Concat, int Consumer, string Method)> Find(List<CodeInstruction> code)
        {
            for (int i = 48; i < code.Count; i++)
            {
                if (!code[i].Calls(Message) || !code[i - 1].LoadsConstant(1) || !code[i - 2].LoadsConstant('R'))
                    continue;
                int concat = i - 3;
                if (code[concat].Calls(Triple) && code[concat - 1].LoadsConstant(End)
                    && code[concat - 2].Calls(ExpandDirection) && code[concat - 3].IsLdarg(1)
                    && code[concat - 4].LoadsConstant(FallStart))
                    yield return (concat, i, nameof(Fall));
                if (code[concat].Calls(Pack) && code[concat - 1].opcode == OpCodes.Stelem_Ref
                    && code[concat - 2].LoadsConstant(End) && code[concat - 3].LoadsConstant(4)
                    && code[concat - 6].Calls(ExpandDirection) && code[concat - 7].IsLdarg(1)
                    && code[concat - 11].LoadsConstant("? Move ") && code[concat - 41].LoadsConstant(LiquidStart)
                    && code[concat - 44].opcode == OpCodes.Newarr && Equals(code[concat - 44].operand, typeof(string)))
                    yield return (concat, i, nameof(Liquid));
            }
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var stock = PatchProcessor.GetOriginalInstructions(original);
            int[] offsets = FixedNoticePatch.StockOffsets(stock);
            if (!Find(stock).Select(site => offsets[site.Consumer]).SequenceEqual(new[] { 0x06ED, 0x0815 }))
                return code;
            var matches = Find(code).ToArray();
            if (matches.Length != 2)
                return code;
            foreach (var match in matches.Reverse())
            {
                var concat = code[match.Concat];
                var direction = new CodeInstruction(OpCodes.Ldarg_1);
                direction.labels.AddRange(concat.labels);
                concat.labels.Clear();
                concat.operand = AccessTools.Method(typeof(MoveConfirmationPatch), match.Method);
                code.Insert(match.Concat, direction);
            }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class MovementNoticePatch
    {
        internal const string Scope = "QudL10n.RightPanelLog.MovementConfirmation";
        internal const string BlockedKey = "You are stopped short by =objectName1=.";
        internal const string RejectedKey = "you chose not to enter =objectName1=";
        [ThreadStatic] internal static string MarkedInterruptCause;
        private const string Panel = "QudL10n.RightPanelLog.LOC-";
        private static readonly MethodInfo Log = AccessTools.Method(typeof(MessageQueue), nameof(MessageQueue.AddPlayerMessage),
            new[] { typeof(string), typeof(string), typeof(bool) });
        private static readonly MethodInfo Warn = AccessTools.Method(typeof(Popup), nameof(Popup.WarnYesNo));
        private static readonly MethodInfo Interrupt = AccessTools.Method(typeof(AutoAct), nameof(AutoAct.Interrupt),
            new[] { typeof(string), typeof(Cell), typeof(GameObject), typeof(bool) });

        private static readonly (string Anchor, string Key, int ObjectLocal, bool Popup)[] Notices =
        {
            ("Your path would take you into ", "DangerousLiquid", 22, true),
            (" that way. Are you sure you want to move into ", "DangerousAppearance", 24, true),
            (" that way. Are you sure you want to move there and drop down a level?", "DropLevel", 24, true),
            ("You are stopped short by ", "000837", 13, false),
            (" be moved.", "000838", 13, false),
            (" stuck.", "000839", 13, false),
            ("You can't budge ", "000840", 13, false),
        };
        private static readonly HashSet<string> Failures = new()
        {
            "You are not a mobile creature.", "You are paralyzed!", "You are carrying too much to move!",
            "You are an aquatic creature and may not move onto land!", "You are a wall-dwelling creature and may only move onto walls.",
        };

        private static MethodBase TargetMethod() => FixedNoticePatch.FindCaller(0x06005ED0, "XRL.World.GameObject::Move");

        internal static string Failure(string raw) => ClassicInterfaceText.Find(Scope, raw) ?? raw;

        internal static string Notice(string raw, GameObject obstacle, string route)
        {
            if (!QuestText.IsChinese || obstacle == null)
                return raw;
            var (scope, key, parameter) = route switch
            {
                "000837" => (Panel + route, BlockedKey, "objectName1"),
                "000838" or "000839" => (Panel + route, "Statement", "obstacle"),
                "000840" => (Panel + route, "You can't budge =objectName1=.", "objectName1"),
                _ => (Scope, route, "terrain"),
            };
            return CharacterSheetText.Frame(scope, key, (parameter, CombatNoticeText.Name(obstacle))) ?? raw;
        }

        internal static void InterruptMovement(string because, Cell cell, GameObject obstacle, bool threat, bool rejectedLiquid)
        {
            string display = null;
            if (QuestText.IsChinese && obstacle != null)
            {
                if (rejectedLiquid)
                    display = CharacterSheetText.Frame(Panel + "014313", RejectedKey, ("liquid", CombatNoticeText.Name(obstacle)));
                else
                {
                    string blocked = Notice(null, obstacle, "000837");
                    if (blocked != null)
                        display = NativeParameterReplacers.StripRoundMarks(blocked).TrimEnd('。');
                }
            }
            InterruptMarked(because, cell, obstacle, threat, display);
        }

        internal static void InterruptMarked(string because, Cell cell, GameObject obstacle, bool threat, string display)
        {
            string previous = MarkedInterruptCause;
            MarkedInterruptCause = display != null ? because : null;
            try
            {
                ThreatNoticeText.InterruptWithDisplay(because, cell, obstacle, threat, display == null ? null : NativeParameterReplacers.StripRoundMarks(display));
            }
            finally
            {
                MarkedInterruptCause = previous;
            }
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var producers = new Dictionary<int, (LocalBuilder Object, string Key)>();
            foreach (var (anchor, key, objectLocal, popup) in Notices)
            {
                int literal = code.FindIndex(op => op.LoadsConstant(anchor));
                if (literal < 0)
                    continue;
                MethodInfo sink = popup ? Warn : Log;
                int destination = code.FindIndex(literal + 1, Math.Min(52, code.Count - literal - 1), op => op.Calls(sink));
                int producer = destination - (popup ? 4 : 3);
                if (producer <= literal || code[producer].operand is not MethodInfo concat
                    || concat.DeclaringType != typeof(string) || concat.Name != nameof(string.Concat)
                    || !PlaceNameGenerationPatch.Unlabelled(code[producer + 1]))
                    continue;
                var local = code.Skip(Math.Max(0, literal - 30)).Take(destination - Math.Max(0, literal - 30))
                    .Select(op => op.operand as LocalBuilder).FirstOrDefault(local => local?.LocalIndex == objectLocal
                        && local.LocalType == typeof(GameObject));
                if (local != null)
                    producers.Add(producer, (local, key));
            }

            for (int index = 0; index < code.Count; index++)
            {
                var op = code[index];
                if (op.Calls(Interrupt) && index > 2 && code[index - 2].operand is LocalBuilder local &&
                    local.LocalType == typeof(GameObject) && local.LocalIndex is 13 or 22 && PlaceNameGenerationPatch.Unlabelled(op))
                {
                    yield return new CodeInstruction(local.LocalIndex == 22 ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0);
                    op.operand = AccessTools.Method(typeof(MovementNoticePatch), nameof(InterruptMovement));
                }
                yield return op;
                if (op.opcode == OpCodes.Ldstr && op.operand is string text && Failures.Contains(text))
                    yield return CodeInstruction.Call(typeof(MovementNoticePatch), nameof(Failure));
                if (producers.TryGetValue(index, out var notice))
                {
                    yield return new CodeInstruction(OpCodes.Ldloc, notice.Object);
                    yield return new CodeInstruction(OpCodes.Ldstr, notice.Key);
                    yield return CodeInstruction.Call(typeof(MovementNoticePatch), nameof(Notice));
                }
            }
        }
    }

    [HarmonyPatch]
    internal static class PreparedMovementPatch
    {
        private const string Scope = "QudL10n.ItemEquipment.PreparedMovement";
        private const int Inspection = 0x06009D0A;
        private const int Prepare = 0x06009D0D;
        private const int Threat = 0x06009D0F;

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return FixedNoticePatch.FindCaller(Inspection, "XRL.World.Parts.SlowDangerousMovement::HandleEvent");
            yield return FixedNoticePatch.FindCaller(Prepare, "XRL.World.Parts.SlowDangerousMovement::TryToMoveTo");
            yield return FixedNoticePatch.FindCaller(Threat, "XRL.World.Parts.SlowDangerousMovement::CauseFleeing");
        }

        private static string Preparation(string raw) => ClassicInterfaceText.Find(Scope, raw) ?? raw;

        private static bool AppendDescription(SlowDangerousMovement part, GetShortDescriptionEvent e)
        {
            if (!QuestText.IsChinese)
                return false;
            int chance = part.LinkedToConsumer ? part.ParentObject.GetPart<Consumer>()?.Chance ?? 0 : 0;
            string key = chance <= 0 ? "Moving" : chance < 100 ? "MaybeSwallow" : "Swallow";
            string text = CharacterSheetText.Frame(Scope, key,
                ("direction", Directions.GetIndicativeDirection(part.PreparedDirection)));
            if (text == null)
                return false;
            e.Infix.Compound(text, "\n");
            return true;
        }

        private static void Interrupt(string raw, Cell cell, GameObject source, bool threat, bool immediate)
        {
            string display = QuestText.IsChinese ? CharacterSheetText.Frame(Scope, immediate ? "InPath" : "NearPath",
                ("source", CombatNoticeText.Reference(CombatNoticeText.Name(source)))) : null;
            MovementNoticePatch.InterruptMarked(raw, cell, source, threat, display);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            int[] offsets = FixedNoticePatch.StockOffsets(code);
            switch (original.MetadataToken)
            {
                case Inspection:
                    int body = Array.IndexOf(offsets, 0x1B);
                    int literal = Array.IndexOf(offsets, 0x36);
                    if (body > 0 && literal >= 0 && code[literal].LoadsConstant(" preparing to move ")
                        && code[body].IsLdarg(1) && code[body - 1].opcode == OpCodes.Brfalse
                        && code[body - 1].operand is Label tail)
                        code.InsertRange(body, new[] { new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code[body]),
                            new CodeInstruction(OpCodes.Ldarg_1), CodeInstruction.Call(typeof(PreparedMovementPatch), nameof(AppendDescription)),
                            new CodeInstruction(OpCodes.Brtrue, tail) });
                    break;
                case Prepare:
                    int message = Array.IndexOf(offsets, 0xA1);
                    if (message >= 0 && code[message].IsLdloc() && code[message + 1].LoadsConstant("=dir="))
                        code.InsertRange(message, new[] { CodeInstruction.LoadLocal(2).MoveLabelsFrom(code[message]),
                            CodeInstruction.Call(typeof(PreparedMovementPatch), nameof(Preparation)), CodeInstruction.StoreLocal(2) });
                    break;
                case Threat:
                    int interrupt = Array.IndexOf(offsets, 0x9B);
                    var stockInterrupt = AccessTools.Method(typeof(AutoAct), nameof(AutoAct.Interrupt),
                        new[] { typeof(string), typeof(Cell), typeof(GameObject), typeof(bool) });
                    if (interrupt >= 0 && code[interrupt].Calls(stockInterrupt))
                    {
                        code[interrupt].operand = AccessTools.Method(typeof(PreparedMovementPatch), nameof(Interrupt));
                        code.Insert(interrupt, new CodeInstruction(OpCodes.Ldarg_3).MoveLabelsFrom(code[interrupt]));
                    }
                    break;
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(AutoAct), nameof(AutoAct.Interrupt),
        new[] { typeof(string), typeof(Cell), typeof(GameObject), typeof(bool) })]
    internal static class MovementInterruptDisplayPatch
    {
        private static ReplaceBuilder Template(string scope, string key, string cause)
            => cause != null && ReferenceEquals(cause, MovementNoticePatch.MarkedInterruptCause)
                && ClassicInterfaceText.Find(MovementNoticePatch.Scope, "MarkedInterrupt") != null
                ? Strings._T(MovementNoticePatch.Scope, "MarkedInterrupt") : Strings._T(scope, key);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var lookup = AccessTools.Method(typeof(Strings), nameof(Strings._T), new[] { typeof(string), typeof(string) });
            const string message = "You stop =autoActDescription= because =because=.";
            for (int index = 0; index < code.Count; index++)
            {
                var op = code[index];
                if (index >= 2 && op.Calls(lookup) && code[index - 2].LoadsConstant("AutoAct Interrupt Message")
                    && code[index - 1].LoadsConstant(message) && PlaceNameGenerationPatch.Unlabelled(op))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    op.operand = AccessTools.Method(typeof(MovementInterruptDisplayPatch), nameof(Template));
                }
                yield return op;
            }
        }
    }
}
