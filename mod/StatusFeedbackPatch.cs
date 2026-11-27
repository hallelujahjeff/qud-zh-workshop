namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Text.RegularExpressions;
    using ConsoleLib.Console;
    using HarmonyLib;
    using XRL;
    using XRL.Collections;
    using XRL.Language;
    using XRL.Messages;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Capabilities;
    using XRL.World.Effects;
    using XRL.World.Parts;
    using XRL.World.Text;

    [HarmonyPatch(typeof(Asleep), nameof(Asleep.HandleEvent), new[] { typeof(BeginTakeActionEvent) })]
    internal static class AsleepPlayerStatusArchivePatch
    {
        private const string Scope = "Asleep Effect Player Message Log";

        private static ReplaceBuilder Message(Asleep effect)
            => QuestText.IsChinese && effect.UsesSleepMode()
                && ScopedStringLoadPatch.TryGet(Scope, "You are in sleep mode.", out string frame)
                ? frame.StartReplace() : Asleep.PlayerMessage;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var getter = AccessTools.DeclaredPropertyGetter(typeof(Asleep), nameof(Asleep.PlayerMessage));
            var sites = Enumerable.Range(0, code.Count).Where(i => code[i].Calls(getter)).ToArray();
            if (sites.Length == 2)
            {
                var message = AccessTools.DeclaredMethod(typeof(AsleepPlayerStatusArchivePatch), nameof(Message));
                foreach (int site in sites.Reverse())
                {
                    code[site].operand = message;
                    code.Insert(site, CodeInstruction.LoadArgument(0).MoveLabelsFrom(code[site]));
                }
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(IActivePart), nameof(IActivePart.GetStatusName))]
    internal static class ActivePartEmpStatusArchivePatch
    {
        private static void Postfix(ActivePartStatus Status, ref string __result)
        {
            if (Status == ActivePartStatus.EMP
                && ClassicInterfaceText.Find("QudL10n.ItemEquipment.Device.StatusState", "EMP") is string name)
                __result = NativeParameterReplacers.StripRoundMarks(name);
        }
    }

    [HarmonyPatch(typeof(VehicleUnpowered), nameof(VehicleUnpowered.PreventActionMessage))]
    internal static class VehiclePowerFailurePatch
    {
        private const string Drained = "=socket.exactCellDoesAre= drained or nearly drained.\n\nRecharge or replace =socket.exactCellIt= to power =vehicle.exactVehicleShort=.";
        private const string Insert = "Insert =socket.exactSlotWithArticle= to power =vehicle.exactVehicleShort=.";
        private const string NoSocket = "=vehicle.exactVehicleLacks= the power to act.";

        private static string Message(string original, VehicleUnpowered effect)
        {
            if (!QuestText.IsChinese)
                return original;
            var vehicle = effect.Object;
            var socket = vehicle.GetPart<EnergyCellSocket>();
            var cell = socket?.Cell;
            string key = socket == null ? NoSocket : GameObject.Validate(cell) ? Drained : Insert;
            string template = ClassicInterfaceText.Find("QudL10n.LOC-002459", key);
            if (template == null)
                return original;
            var builder = template.Replace("=vehicle.exactVehicleShort=", "=vehicleName=", StringComparison.Ordinal)
                .Replace("=socket.exactCellDoesAre:reviewZh=", "=cellName=", StringComparison.Ordinal)
                .Replace("=socket.exactSlotWithArticle:reviewZh=", "=slotName=", StringComparison.Ordinal).StartReplace()
                .SetArgument("vehicleName", CombatNoticeText.Reference(vehicle.t(WithoutTitles: true, Short: true, SecondPerson: false)));
            string slotLabel = key == Insert ? ClassicInterfaceText.Find("QudL10n.ItemEquipment.VehiclePowerCell", socket.GetSlotTypeName()) : null;
            if (key == Drained)
                builder.SetArgument("cellName", CombatNoticeText.Reference(cell.t(WithoutTitles: true, Short: true, SecondPerson: false)));
            else if (key == Insert)
                builder.SetArgument("slotName", slotLabel == null ? socket.GetSlotTypeName() : NativeParameterReplacers.StripRoundMarks(slotLabel));
            return builder.ToString() + (slotLabel?.EndsWith(CombatNoticeText.Mark, StringComparison.Ordinal) == true ? CombatNoticeText.Mark : "");
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var popup = AccessTools.DeclaredMethod(typeof(Popup), nameof(Popup.ShowFail), new[] { typeof(string), typeof(bool), typeof(bool), typeof(bool) });
            var toString = AccessTools.DeclaredMethod(typeof(object), nameof(ToString));
            int[] sites = Enumerable.Range(4, code.Count - 4).Where(i => code[i].Calls(popup) && code[i - 4].Calls(toString)).ToArray();
            if (sites.Length == 1 && code.Count(op => op.LoadsConstant(" the power to act.")) == 1)
            {
                int input = sites[0] - 3;
                code.InsertRange(input, new[] { new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code[input]),
                    CodeInstruction.Call(typeof(VehiclePowerFailurePatch), nameof(Message)) });
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(ShadeOil_Tonic), nameof(ShadeOil_Tonic.FireEvent))]
    internal static class ShadeOilPhasePromptPatch
    {
        private const string Scope = "QudL10n.LOC-002328";
        private const string Applied = " has been applied";
        private const string Phase = ". Do you wish to phase out immediately?";

        private static void AppendPrompt(TextBuilder text, ShadeOil_Tonic tonic, GameObject source)
        {
            string originalName = tonic.GetDescription();
            string name = ColorUtility.CapitalizeExceptFormatting(ClassicInterfaceText.Find(Scope, originalName) ?? originalName);
            string sourceName = null, article = "", sourceKey = "";
            if (source != null)
            {
                sourceKey = " by =sourceName=";
                if (!source.HasProperName)
                {
                    if (source.GetObjectContext() == tonic.Object)
                    {
                        article = "your ";
                        sourceKey = " by your =sourceName=";
                    }
                    else
                    {
                        article = source.a;
                        sourceKey = " by =sourceArticle==sourceName=";
                    }
                }
                sourceName = source.ShortDisplayName;
            }
            string template = ClassicInterfaceText.Find(Scope, "=tonicName=" + Applied + sourceKey + Phase);
            if (template == null)
            {
                text.Append(name).Append(Applied);
                if (source != null)
                    text.Append(" by ").Append(article).Append(sourceName);
                text.Append(Phase);
                return;
            }
            var builder = template.StartReplace().SetArgument("tonicName", name ?? "")
                .SetArgument("target", tonic.Object, Silent: true).SetArgument("tonic", tonic, Silent: true);
            if (source != null)
                builder.SetArgument("sourceName", sourceName ?? "").SetArgument("source", source, Silent: true)
                    .SetArgument("sourceArticle", article ?? "", Silent: true);
            text.Append(builder.ToString());
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var append = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(string) });
            var getSource = AccessTools.DeclaredMethod(typeof(Event), nameof(Event.GetGameObjectParameter), new[] { typeof(string) });
            int by = code.FindIndex(op => op.LoadsConstant("By"));
            int question = code.FindIndex(op => op.LoadsConstant(Phase));
            int start = by + 3, end = question + 3;
            if (by < 0 || question < start + 6 || end + 2 >= code.Count || !code[by + 1].Calls(getSource)
                || code[by + 2].opcode != OpCodes.Stloc_1 || code[start].opcode != OpCodes.Ldloc_0
                || !code[start + 5].LoadsConstant(Applied) || !code[question + 1].Calls(append)
                || code[question + 2].opcode != OpCodes.Pop || code[end].opcode != OpCodes.Ldloc_0
                || !code[end + 2].LoadsConstant("Sounds/UI/ui_notification"))
                return code;
            var replaced = code.GetRange(start, end - start);
            var labels = replaced.SelectMany(op => op.labels).ToHashSet();
            if (replaced.Any(op => op.blocks.Count != 0) || code.Take(start).Concat(code.Skip(end)).Any(op =>
                op.operand is Label label && labels.Contains(label) || op.operand is Label[] targets && targets.Any(labels.Contains)))
                return code;
            code.RemoveRange(start, replaced.Count);
            code.InsertRange(start, new[] { new CodeInstruction(OpCodes.Ldloc_0), new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Ldloc_1), CodeInstruction.Call(typeof(ShadeOilPhasePromptPatch), nameof(AppendPrompt)) });
            return code;
        }
    }

    [HarmonyPatch(typeof(Engulfing), nameof(Engulfing.HandleEvent), new[] { typeof(CommandEvent) })]
    internal static class EngulfDirectionPromptPatch
    {
        private static string Prompt(string source)
            => ClassicInterfaceText.Find("QudL10n.Character.AbilityName.CommandEngulf", source) ?? source;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            int[] names = Enumerable.Range(0, code.Count).Where(i => code[i].LoadsConstant("Engulf")).ToArray();
            if (names.Length == 1 && code.Skip(names[0] + 1).Take(20).Any(op => op.operand is MethodInfo method
                && method.DeclaringType == typeof(IComponent<GameObject>) && method.Name == "PickDirection"))
                code.Insert(names[0] + 1, CodeInstruction.Call(typeof(EngulfDirectionPromptPatch), nameof(Prompt)));
            return code;
        }
    }

    [HarmonyPatch(typeof(GameObject), nameof(GameObject.FireEvent), new[] { typeof(Event) })]
    internal static class RegenerationNoticePatch
    {
        private const string Scope = "LOC-000870";
        private const string Tonic = "QudL10n.LOC-007126";
        private const string TonicCause = "The {{ubernostrum|ubernostrum}} tonic cures you of";

        private static string Present(string original, Effect effect, GameObject source, Event e)
        {
            if (!QuestText.IsChinese)
                return original;
            string description = source == null ? e.GetStringParameter("SourceDescription") : null;
            if (description != null && description != TonicCause)
                return original;
            string raw = effect.DisplayName;
            bool named = raw != effect.ClassName;
            string condition = named ? NativeParameterReplacers.StripRoundMarks(
                AbilityStatusText.LocalizeEffectName(effect, raw)) : null;
            if (description == TonicCause)
            {
                string key = TonicCause + (named ? " =maladyName=." : " a malady.");
                return CharacterSheetText.Frame(Tonic, key, ("maladyName", condition)) ?? original;
            }
            string from;
            if (source != null)
                from = CombatNoticeText.Actor(source);
            else if (!CreatureNoticeText.TryText("Metabolism", Scope, out from))
                return original;
            if (!named && !CreatureNoticeText.TryText("Malady", Scope, out condition))
                return original;
            return CharacterSheetText.Frame(CreatureNoticeText.Prefix + Scope, "Recovered",
                ("source", NativeParameterReplacers.StripRoundMarks(from)),
                ("condition", NativeParameterReplacers.StripRoundMarks(condition))) ?? original;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var log = AccessTools.Method(typeof(MessageQueue), nameof(MessageQueue.AddPlayerMessage),
                new[] { typeof(string), typeof(string), typeof(bool) });
            var display = AccessTools.Field(typeof(Effect), nameof(Effect.DisplayName));
            var getSource = AccessTools.Method(typeof(Event), nameof(Event.GetGameObjectParameter), new[] { typeof(string) });
            int regen = code.FindIndex(i => i.LoadsConstant("Regenera"));
            if (regen < 0)
                return code;
            int from = code.FindIndex(regen + 1, op => op.LoadsConstant("Source"));
            var sites = Enumerable.Range(8, code.Count - 8).Where(i => code[i].Calls(log)
                && code[i - 7].LoadsField(display) && code[i - 8].IsLdloc()
                && code[i - 5].operand is MethodInfo join && join.DeclaringType == typeof(string) && join.Name == nameof(string.Concat)
                && PlaceNameGenerationPatch.Unlabelled(code[i - 2])).ToArray();
            if (sites.Length != 1 || from < 0 || from + 2 >= sites[0] || !code[from + 1].Calls(getSource) || !code[from + 2].IsStloc())
                return code;
            var effect = code[sites[0] - 8];
            code.InsertRange(sites[0] - 2, new[] { new CodeInstruction(effect.opcode, effect.operand),
                new CodeInstruction(OpCodes.Ldloc, code[from + 2].operand), new CodeInstruction(OpCodes.Ldarg_1),
                CodeInstruction.Call(typeof(RegenerationNoticePatch), nameof(Present)) });
            return code;
        }
    }

    [HarmonyPatch]
    internal static class ClockworkBreakageNoticePatch
    {
        private const string FlywheelScope = "QudL10n.LOC-004548";

        private static string Present(string original, Clockwork part)
        {
            if (!QuestText.IsChinese)
                return original;
            string component = CreatureNoticeText.Lookup(part.Description, "ClockworkBreakage");
            string owner = NativeParameterReplacers.StripRoundMarks(CombatNoticeText.Actor(part.ParentObject));
            return CharacterSheetText.Frame("QudL10n.RightPanelLog.LOC-004523", "BreaksApart", ("owner", owner),
                ("component", NativeParameterReplacers.StripRoundMarks(component))) ?? original;
        }

        private static string PresentFlywheel(string owner, string separator, string component, string suffix)
        {
            string key = component == "flywheel" ? "=devicePossessive= flywheel tears itself apart!"
                : "=devicePossessive= =componentDescription= tears itself apart!";
            return (QuestText.IsChinese ? CharacterSheetText.Frame(FlywheelScope, key,
                ("devicePossessive", owner), ("componentDescription", component)) : null)
                ?? string.Concat(owner, separator, component, suffix);
        }

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(Clockwork), nameof(Clockwork.FireEvent));
            yield return AccessTools.DeclaredMethod(typeof(Flywheel), nameof(Flywheel.FireEvent));
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var log = AccessTools.Method(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.AddPlayerMessage),
                new[] { typeof(string), typeof(char), typeof(bool) });
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat),
                new[] { typeof(string), typeof(string), typeof(string), typeof(string) });
            var sites = Enumerable.Range(5, code.Count - 5).Where(i => code[i].Calls(log) && code[i - 3].Calls(concat)
                && code[i - 4].LoadsConstant(" tears itself apart!") && PlaceNameGenerationPatch.Unlabelled(code[i - 2])).ToArray();
            if (sites.Length != 1)
                return code;
            int site = sites[0];
            if (original.DeclaringType == typeof(Flywheel))
                code[site - 3].operand = AccessTools.DeclaredMethod(typeof(ClockworkBreakageNoticePatch), nameof(PresentFlywheel));
            else
                code.InsertRange(site - 2, new[] { new CodeInstruction(OpCodes.Ldarg_0),
                    CodeInstruction.Call(typeof(ClockworkBreakageNoticePatch), nameof(Present)) });
            return code;
        }
    }

    [HarmonyPatch(typeof(Firefighting), "AttemptFirefightingCore")]
    internal static class FirefightingAlertDisplayPatch
    {
        internal const string Scope = "QudL10n.LOC-001161";
        internal const string ReachKey = "You cannot reach =article==targetName=!";
        private const string Reach = "You cannot reach ";
        internal const string RollOffer = "You have no hands to beat at the flames with. Do you want to roll on the ground to try to put them out?";
        private static readonly HashSet<string> Alerts = new()
        {
            "You have no hands to beat at the flames with!",
            "You have no hands to beat at the flames with, and cannot roll on the ground because you are flying!",
            "You have no hands to beat at the flames with, and cannot roll on the ground because you are phased out!",
            RollOffer,
        };

        internal static string Alert(string raw) => ClassicInterfaceText.Find(Scope, raw) ?? raw;

        internal static string ReachTarget(string prefix, string article, string target, string punctuation)
            => ClassicInterfaceText.Find(Scope, ReachKey) is string template
                ? template.StartReplace().SetArgument("targetName", CombatNoticeText.Reference(target), Silent: true).ToString()
                : string.Concat(prefix, article, target, punctuation);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat),
                new[] { typeof(string), typeof(string), typeof(string), typeof(string) });
            bool reaching = false;
            foreach (var op in instructions)
            {
                if (op.LoadsConstant(Reach))
                    reaching = true;
                if (reaching && op.Calls(concat))
                {
                    op.operand = AccessTools.Method(typeof(FirefightingAlertDisplayPatch), nameof(ReachTarget));
                    reaching = false;
                }
                yield return op;
                if (op.opcode == OpCodes.Ldstr && op.operand is string raw && Alerts.Contains(raw))
                    yield return CodeInstruction.Call(typeof(FirefightingAlertDisplayPatch), nameof(Alert));
            }
        }
    }

    [HarmonyPatch]
    internal static class FireSuppressionDisplayPatch
    {
        private static readonly MethodBase Device = AccessTools.DeclaredMethod(typeof(FireSuppressionSystem),
            nameof(FireSuppressionSystem.CheckFireSuppression), new[] { typeof(GameObject) });
        private static readonly MethodBase Implant = AccessTools.DeclaredMethod(typeof(CyberneticsFireSuppressionSystem),
            nameof(CyberneticsFireSuppressionSystem.TurnTick));
        private static readonly MethodInfo Log = AccessTools.DeclaredMethod(typeof(IComponent<GameObject>),
            nameof(IComponent<GameObject>.AddPlayerMessage), new[] { typeof(string), typeof(string), typeof(bool) });

        private static IEnumerable<MethodBase> TargetMethods() => new[] { Device, Implant };

        private static string Spray(string original, IPart item, GameObject target, int amount, string liquid, int loc)
        {
            if (!QuestText.IsChinese)
                return original;
            string scope = CreatureNoticeText.Prefix + "LOC-" + loc.ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
            string number = amount.ToString(System.Globalization.CultureInfo.InvariantCulture);
            return (loc switch
            {
                3098 => CharacterSheetText.Frame(scope, "Discharge", ("amount", number), ("liquid", liquid)),
                3099 => CharacterSheetText.Frame(scope, "Discharge", ("amount", number), ("liquid", liquid),
                    ("target", CombatNoticeText.Actor(target))),
                3272 => CharacterSheetText.Frame(scope, "Player", ("amount", number), ("liquid", liquid),
                    ("device", CombatNoticeText.Name(item.ParentObject))),
                3273 => CharacterSheetText.Frame(scope, "Observer", ("amount", number), ("liquid", liquid),
                    ("device", CombatNoticeText.Name(item.ParentObject)), ("target", CombatNoticeText.Actor(target))),
                _ => null,
            }) ?? original;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var offsets = FixedNoticePatch.StockOffsets(code);
            bool implanted = original == Implant;
            var sites = implanted ? new[] { (0xE7, 3272), (0x183, 3273) } : new[] { (0xCA, 3098), (0x13A, 3099) };
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var edits = new List<(int Index, int Loc)>();
            foreach (var (offset, loc) in sites)
            {
                int index = Array.IndexOf(offsets, offset);
                if (index < 3 || !code[index].Calls(Log) || !code[index - 3].Calls(concat)
                    || !PlaceNameGenerationPatch.Unlabelled(code[index - 2]))
                    return code;
                edits.Add((index - 2, loc));
            }
            foreach (var (index, loc) in edits.AsEnumerable().Reverse())
            {
                var target = implanted ? CodeInstruction.LoadLocal(0) : CodeInstruction.LoadArgument(1);
                code.InsertRange(index, new[] { CodeInstruction.LoadArgument(0), target,
                    CodeInstruction.LoadLocal(1), CodeInstruction.LoadLocal(2), new CodeInstruction(OpCodes.Ldc_I4, loc),
                    CodeInstruction.Call(typeof(FireSuppressionDisplayPatch), nameof(Spray)) });
            }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class GenomeOutcomeDisplayPatch
    {
        private const string Scope = "QudL10n.RightPanelLog.GenomeOutcome";
        private const string Mutation = "Your genome destabilizes and you gain a new mutation:\n\n{{W|";
        private const string Defect = "Your genome destabilizes and you gain a new defect:\n\n{{W|";
        private const string PointPrefix = "Your genome destabilizes and you gain ";

        private static string Outcome(string prefix, string name, string suffix)
        {
            string key = prefix == Mutation ? "LOC-002165" : "LOC-002168";
            return ClassicInterfaceText.Find(Scope, key) is string template
                ? template.StartReplace().SetArgument("mutation", NativeParameterReplacers.StripRoundMarks(name), Silent: true).ToString()
                : string.Concat(prefix, name, suffix);
        }

        private static string Points(string original, int count)
            => ClassicInterfaceText.Find(Scope, "LOC-002171") is string template
                ? template.StartReplace().SetArgument("count", count, Silent: true).ToString() : original;

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(Mutating), nameof(Mutating.HandleEvent), new[] { typeof(EndTurnEvent) });
            yield return AccessTools.DeclaredMethod(typeof(MutationPointsOnEat), nameof(MutationPointsOnEat.FireEvent));
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat),
                new[] { typeof(string), typeof(string), typeof(string) });
            var name = AccessTools.DeclaredMethod(typeof(MutationEntry), nameof(MutationEntry.GetDisplayName), new[] { typeof(bool) });
            for (int i = 5; i < code.Count; i++)
                if (code[i].Calls(concat) && code[i - 1].LoadsConstant("}}") && code[i - 2].Calls(name)
                    && code[i - 3].LoadsConstant(0) && (code[i - 5].LoadsConstant(Mutation) || code[i - 5].LoadsConstant(Defect)))
                    code[i].operand = AccessTools.Method(typeof(GenomeOutcomeDisplayPatch), nameof(Outcome));
            var cardinal = AccessTools.Method(typeof(Grammar), nameof(Grammar.Cardinal), new[] { typeof(int) });
            int points = code.FindIndex(op => op.LoadsConstant(PointPrefix));
            int count = points < 0 ? -1 : code.FindIndex(points, op => op.Calls(cardinal));
            int output = count < 1 ? -1 : code.FindIndex(count + 1, op => op.operand is MethodInfo call
                && call.DeclaringType == typeof(string) && call.Name == nameof(string.Concat));
            if (count > points && output > count && output + 1 < code.Count && code[count - 1].IsLdloc()
                && PlaceNameGenerationPatch.Unlabelled(code[output + 1]))
                code.InsertRange(output + 1, new[] { CodeInstruction.LoadLocal(code[count - 1].LocalIndex()),
                    CodeInstruction.Call(typeof(GenomeOutcomeDisplayPatch), nameof(Points)) });
            var foodPoints = AccessTools.DeclaredField(typeof(MutationPointsOnEat), nameof(MutationPointsOnEat.Points));
            if (original.DeclaringType == typeof(MutationPointsOnEat) && count > points && output > count
                && output + 1 < code.Count && code[count - 1].LoadsField(foodPoints)
                && code[count - 2].IsLdarg(0) && PlaceNameGenerationPatch.Unlabelled(code[output + 1]))
                code.InsertRange(output + 1, new[] { new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldfld, foodPoints),
                    CodeInstruction.Call(typeof(GenomeOutcomeDisplayPatch), nameof(Points)) });
            return code;
        }
    }

    [HarmonyPatch(typeof(RealityStabilized), "InterdictMessage")]
    internal static class RealityInterdictPatch
    {
        private static void Postfix(RealityStabilized.RealityRegion Region, string Purpose, ref string __result)
        {
            if (!QuestText.IsChinese)
                return;
            string key = Region.ToString();
            if (!string.IsNullOrEmpty(Purpose))
                key += "WithPurpose";
            if (Strings.TryGetString("QudL10n.RightPanelLog.RealityInterdict", key, out string template))
                __result = template.StartReplace().SetSubject(The.Player)
                    .SetArgument("purpose", NativeParameterReplacers.StripRoundMarks(Purpose), Silent: true).ToString();
        }
    }

    [HarmonyPatch]
    internal static class StatusFeedbackPatch
    {
        private const string Scope = "QudL10n.Character.StatusFeedback";
        private const int Cripple = 0x0600877F;
        private const int EngulfedMovement = 0x060088B8;
        private const int EngulfedPosture = 0x060088BF;
        private const int ParalyzedPopup = 0x06008B77;
        private const int SphynxExpiry = 0x06008D9C;
        private const int SwimmingTag = 0x06008E4E;
        private const int WadingTag = 0x06008F0A;
        private const int RustedApply = 0x06008C82;
        private const int RustedNameTag = 0x06008C85;
        private const int RustedEquip = 0x06008C8A;
        private const int RealityContest = 0x06008C19;
        private const string RealityContestScope = "QudL10n.LOC-002262";
        private const string ChanceKey = "{{=chanceColor=|=chanceText=%}}=chanceColor=";
        private static readonly Regex ContestChance = new(@"\{\{(?<color>&[A-Za-z])\|(?<chance>[0-9]+)%\}\}\k<color>",
            RegexOptions.CultureInvariant);
        private const int ShatterArmor = 0x06008D10;
        private const int ShatterMentalArmor = 0x06008D25;
        private const int ShatteredArmor = 0x06008D3B;
        private const int CrackedNameTag = 0x06008D3F;
        private static readonly (int Method, string Caller, int Offset, string Raw)[] DisplaySites = {
            (Cripple, "XRL.World.Effects.Cripple::Apply", 0x005A, "*crippled*"),
            (Cripple, "XRL.World.Effects.Cripple::Apply", 0x009C, "*crippled*"),
            (0x06008B1E, "XRL.World.Effects.MobilityImpaired::Apply", 0x0049, "*mobility impaired*"),
            (0x06008B5F, "XRL.World.Effects.Overburdened::Apply", 0x002D, "*overburdened*"),
            (0x06008B6C, "XRL.World.Effects.Paralyzed::Apply", 0x007C, "*paralyzed*"),
            (ParalyzedPopup, "XRL.World.Effects.Paralyzed::FireEvent", 0x007C, "You are {{C|paralyzed}}!"),
            (SphynxExpiry, "XRL.World.Effects.SphynxSalt_Tonic::Remove", 0x0025,
                "Your {{sphynx|sphynx}} {{Y|salt}} is about to run out. Would you like to return to the start of your vision?"),
            (SwimmingTag, "XRL.World.Effects.Swimming::HandleEvent", 0x001F, "{{y|[{{B|swimming}}]}}"),
            (WadingTag, "XRL.World.Effects.Wading::HandleEvent", 0x001F, "{{y|[{{B|wading}}]}}"),
            (0x06008BD8, "XRL.World.Effects.Prone::Apply", 0x010D, "*knocked prone*"),
            (RustedNameTag, "XRL.World.Effects.Rusted::HandleEvent", 0x0008, "[{{r|rusted}}]"),
            (0x06008CA5, "XRL.World.Effects.Scintillating::Apply", 0x0055, "*scintillating*"),
            (CrackedNameTag, "XRL.World.Effects.ShatteredArmor::HandleEvent", 0x000F, "[{{r|cracked}}]"),
            (0x06008E08, "XRL.World.Effects.Stun::Apply", 0x00B8, "*stunned*"),
            (0x06008E0D, "XRL.World.Effects.Stun::HandleEvent", 0x006C, "*made save vs. stun*"),
            (0x06008E0D, "XRL.World.Effects.Stun::HandleEvent", 0x00EA, "*remains stunned*"),
            (0x06008E1E, "XRL.World.Effects.StunGasStun::FireEvent", 0x009E, "*stunned*"),
            (0x06008E3B, "XRL.World.Effects.Suppressed::Apply", 0x0081, "*suppressed*"),
            (0x06008E5B, "XRL.World.Effects.SynapseSnap::Apply", 0x0013, "*synapse snap*"),
            (0x06008E5C, "XRL.World.Effects.SynapseSnap::Remove", 0x0013, "*synapse snap wore off*"),
        };

        private static readonly (int Method, string Caller, int Offset, int ConcatOffset, string Prefix, string Suffix, string Key)[] CaptionSites = {
            (ShatterArmor, "XRL.World.Effects.ShatterArmor::Apply", 0x019E, 0x0187, "*cleave (-", " AV)*", "ExistingArmorPenalty"),
            (ShatterArmor, "XRL.World.Effects.ShatterArmor::Apply", 0x0214, 0x01FD, "*cleave (-", " AV)*", "NewArmorPenalty"),
            (ShatterMentalArmor, "XRL.World.Effects.ShatterMentalArmor::Apply", 0x00D8, 0x00C6, "*psionic cleave (-", " MA)*", "ExistingMentalArmorPenalty"),
            (ShatterMentalArmor, "XRL.World.Effects.ShatterMentalArmor::Apply", 0x010D, 0x00FB, "*psionic cleave (-", " MA)*", "NewMentalArmorPenalty"),
            (ShatteredArmor, "XRL.World.Effects.ShatteredArmor::Apply", 0x012E, 0x0112, "*", " cracked*", "CrackedEquipment"),
            (RustedApply, "XRL.World.Effects.Rusted::Apply", 0x008F, 0x007D, "*", " reduced to dust*", "DustParticle"),
            (RustedApply, "XRL.World.Effects.Rusted::Apply", 0x0155, 0x0143, "*", " rusted*", "RustParticle"),
        };
        private const string CrackedNotice = "QudL10n.RightPanelLog.LOC-002337";
        private const string RustedEquipPrefix = "You can't equip ";
        private const string RustedEquipSuffix = " badly rusted!";

        private static IEnumerable<MethodBase> TargetMethods()
            => DisplaySites.Select(site => (site.Method, site.Caller)).Concat(CaptionSites.Select(site => (site.Method, site.Caller)))
                .Concat(new[] { (Method: EngulfedMovement, Caller: "XRL.World.Effects.Engulfed::HandleEvent"),
                    (Method: EngulfedPosture, Caller: "XRL.World.Effects.Engulfed::FireEvent"),
                    (Method: RustedEquip, Caller: "XRL.World.Effects.Rusted::FireEvent"),
                    (Method: RealityContest, Caller: "XRL.World.Effects.RealityStabilized::OptionToContest") })
                .Distinct().Select(site => FixedNoticePatch.FindCaller(site.Method, site.Caller)).Where(method => method != null);

        private static string Translate(string original)
            => QuestText.IsChinese && Strings.TryGetString(Scope, original, out string text) && !string.IsNullOrEmpty(text)
                ? text : original;

        private static string CrippleDuration(string original, int duration)
            => QuestText.IsChinese && Strings.TryGetString("QudL10n.RightPanelLog.LOC-001883", "Crippled", out string frame)
                && !string.IsNullOrEmpty(frame)
                ? frame.StartReplace().SetArgument("rounds", duration).ToString() : original;

        private static string StatusCaption(string prefix, string argument, string suffix, string key)
        {
            if (!QuestText.IsChinese || !Strings.TryGetString(Scope, key, out string frame) || string.IsNullOrEmpty(frame))
                return string.Concat(prefix, argument, suffix);
            return key is "CrackedEquipment" or "DustParticle" or "RustParticle"
                ? frame.StartReplace().SetArgument("item", NativeParameterReplacers.StripRoundMarks(argument), Silent: true).ToString()
                : frame.StartReplace().SetArgument("amount", argument).ToString();
        }

        private static string RustedEquipMessage(string[] parts)
        {
            if (!QuestText.IsChinese || parts.Length != 5 || parts[0] != RustedEquipPrefix
                || parts[2] != ", " || parts[4] != RustedEquipSuffix
                || !Strings.TryGetString(Scope, "RustedEquip", out string frame) || string.IsNullOrEmpty(frame))
                return string.Concat(parts);
            return frame.StartReplace().SetArgument("item", CombatNoticeText.Reference(parts[1]), Silent: true).ToString();
        }

        private static string CrackedLog(string original, GameObject item)
        {
            if (!QuestText.IsChinese || !Strings.TryGetString(CrackedNotice, "Cracked", out string frame) || string.IsNullOrEmpty(frame))
                return original;
            string name = NativeParameterReplacers.StripRoundMarks(item.GetDisplayName(Visible: true, IncludeImplantPrefix: true));
            return frame.StartReplace().SetArgument("item", name, Silent: true).ToString();
        }

        private const string EngulfedPrefix = "You cannot do that while engulfed by ";

        private static string TranslateRealityContest(string original)
        {
            if (!QuestText.IsChinese)
                return original;
            var chance = ContestChance.Match(original);
            if (!chance.Success)
                return original;
            string key = original.Remove(chance.Index, chance.Length).Insert(chance.Index, ChanceKey);
            if (!Strings.TryGetString(RealityContestScope, key, out string frame) || string.IsNullOrEmpty(frame))
                return original;
            return frame.StartReplace().SetArgument("chance", chance.Groups["chance"].Value)
                .SetArgument("chanceColor", chance.Groups["color"].Value).ToString();
        }

        private static string EngulfedBlocked(string original, Engulfed effect, bool movement)
        {
            if (!QuestText.IsChinese || effect.EngulfedBy == null)
                return original;
            string frame = ClassicInterfaceText.Find("QudL10n.RightPanelLog.Engulfment", "Blocked");
            if (frame != null)
            {
                string name = NativeParameterReplacers.StripRoundMarks(CombatNoticeText.Actor(effect.EngulfedBy));
                return frame.StartReplace().SetArgument("engulfer", name, Silent: true).ToString();
            }
            string fallback = movement ? ClassicInterfaceText.Find("QudL10n.LOC-014637",
                "You cannot do that while engulfed by =container.exactDefiniteName=.") : null;
            return fallback == null ? original : fallback.StartReplace().SetArgument("container", effect.EngulfedBy, Silent: true).ToString();
        }

        [HarmonyPriority(Priority.First)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var offsets = FixedNoticePatch.StockOffsets(code);
            var particle = AccessTools.Method(typeof(GameObject), nameof(GameObject.ParticleText),
                new[] { typeof(string), typeof(char), typeof(bool), typeof(float), typeof(float) });
            var popup = AccessTools.Method(typeof(Popup), nameof(Popup.ShowFail));
            var confirm = AccessTools.Method(typeof(Popup), nameof(Popup.ShowYesNo));
            var tag = AccessTools.Method(typeof(GetDisplayNameEvent), nameof(GetDisplayNameEvent.AddTag));
            var translate = AccessTools.Method(typeof(StatusFeedbackPatch), nameof(Translate));
            var inserts = new List<(int Index, CodeInstruction[] Code)>();
            var captionConcats = new List<int>();
            if (original.MetadataToken == RustedEquip)
            {
                var join = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
                int index = Array.IndexOf(offsets, 0x006E);
                if (index < 2 || !code[index].Calls(join) || !code[index - 2].LoadsConstant(RustedEquipSuffix)
                    || !code.Take(index).Any(op => op.LoadsConstant(RustedEquipPrefix)))
                    return code;
                code[index].operand = AccessTools.Method(typeof(StatusFeedbackPatch), nameof(RustedEquipMessage));
            }
            if (original.MetadataToken == RealityContest)
            {
                var popupYesNo = AccessTools.Method(typeof(Popup), nameof(Popup.ShowYesNo));
                int sink = Array.IndexOf(offsets, 0x0201);
                int render = sink - 5;
                if (render < 1 || !code[sink].Calls(popupYesNo)
                    || !code[render].Calls(AccessTools.Method(typeof(object), nameof(ToString), Type.EmptyTypes))
                    || !code.Take(render).Any(op => op.LoadsConstant(" chance of success. Do you want to try?"))
                    || !PlaceNameGenerationPatch.Unlabelled(code[render + 1]))
                    return code;
                inserts.Add((render + 1, new[] { CodeInstruction.Call(typeof(StatusFeedbackPatch), nameof(TranslateRealityContest)) }));
            }
            if (original.MetadataToken is EngulfedMovement or EngulfedPosture)
            {
                bool posture = original.MetadataToken == EngulfedPosture;
                var destination = posture ? AccessTools.Method(typeof(Popup), nameof(Popup.Show))
                    : AccessTools.Method(typeof(GameObject), nameof(GameObject.Fail), new[] { typeof(string) });
                var join = AccessTools.Method(typeof(string), nameof(string.Concat),
                    Enumerable.Repeat(typeof(string), posture ? 4 : 3).ToArray());
                int call = Array.IndexOf(offsets, posture ? 0x011F : 0x005E);
                int joinIndex = call - (posture ? 8 : 1);
                int prefix = posture ? joinIndex - 8 : Array.IndexOf(offsets, 0x0025);
                if (joinIndex < 10 || prefix < 0 || prefix >= joinIndex
                    || !code[call].Calls(destination) || !code[joinIndex].Calls(join)
                    || !code[joinIndex - 1].LoadsConstant(".") || !PlaceNameGenerationPatch.Unlabelled(code[joinIndex + 1])
                    || !code.Skip(prefix).Take(joinIndex - prefix).Any(op => op.LoadsConstant(EngulfedPrefix)))
                    return code;
                inserts.Add((joinIndex + 1, new[] { CodeInstruction.LoadArgument(0),
                    new CodeInstruction(posture ? OpCodes.Ldc_I4_0 : OpCodes.Ldc_I4_1),
                    CodeInstruction.Call(typeof(StatusFeedbackPatch), nameof(EngulfedBlocked)) }));
            }
            foreach (var rule in DisplaySites.Where(site => site.Method == original.MetadataToken))
            {
                int call = Array.IndexOf(offsets, rule.Offset);
                var destination = rule.Method switch {
                    ParalyzedPopup => popup,
                    SphynxExpiry => confirm,
                    CrackedNameTag or RustedNameTag or SwimmingTag or WadingTag => tag,
                    _ => particle,
                };
                if (call < 1 || !code[call].Calls(destination))
                    return code;
                int start = Math.Max(0, call - 10);
                int[] anchors = Enumerable.Range(start, call - start).Where(i => code[i].LoadsConstant(rule.Raw)).ToArray();
                if (anchors.Length != 1 || !PlaceNameGenerationPatch.Unlabelled(code[anchors[0] + 1]))
                    return code;
                inserts.Add((anchors[0] + 1, new[] { new CodeInstruction(OpCodes.Call, translate) }));
            }
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            foreach (var rule in CaptionSites.Where(site => site.Method == original.MetadataToken))
            {
                int call = Array.IndexOf(offsets, rule.Offset);
                if (call < 2 || !code[call].Calls(particle))
                    return code;
                int anchor = Array.IndexOf(offsets, rule.ConcatOffset);
                if (anchor < 6 || !code[anchor].Calls(concat) || !code[anchor - 1].LoadsConstant(rule.Suffix)
                    || !code.Skip(anchor - 6).Take(5).Any(op => op.LoadsConstant(rule.Prefix))
                    || !PlaceNameGenerationPatch.Unlabelled(code[anchor]))
                    return code;
                captionConcats.Add(anchor);
                inserts.Add((anchor, new[] { new CodeInstruction(OpCodes.Ldstr, rule.Key) }));
            }
            if (original.MetadataToken == ShatteredArmor)
            {
                var log = AccessTools.Method(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.AddPlayerMessage),
                    new[] { typeof(string), typeof(char), typeof(bool) });
                var pair = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
                int call = Array.IndexOf(offsets, 0x01A8);
                if (call < 4 || !code[call].Calls(log) || !code[call - 2].LoadsConstant('R') || !code[call - 1].LoadsConstant(1L)
                    || !code[call - 3].Calls(pair) || !code[call - 4].LoadsConstant(" cracked.")
                    || !PlaceNameGenerationPatch.Unlabelled(code[call - 2]))
                    return code;
                inserts.Add((call - 2, new[] {
                    new CodeInstruction(OpCodes.Ldarg_1),
                    CodeInstruction.Call(typeof(StatusFeedbackPatch), nameof(CrackedLog)),
                }));
            }
            if (original.MetadataToken == Cripple)
            {
                var log = AccessTools.Method(typeof(MessageQueue), nameof(MessageQueue.AddPlayerMessage),
                    new[] { typeof(string), typeof(char), typeof(bool) });
                int call = Array.IndexOf(offsets, 0x0082);
                if (call < 2 || !code[call].Calls(log) || !code[call - 2].LoadsConstant('R')
                    || !code[call - 1].LoadsConstant(1L) || !PlaceNameGenerationPatch.Unlabelled(code[call - 2]))
                    return code;
                inserts.Add((call - 2, new[] {
                    new CodeInstruction(OpCodes.Ldarg_0),
                    new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(typeof(Effect), nameof(Effect.Duration))),
                    CodeInstruction.Call(typeof(StatusFeedbackPatch), nameof(CrippleDuration)),
                }));
            }
            var statusCaption = AccessTools.Method(typeof(StatusFeedbackPatch), nameof(StatusCaption));
            foreach (int index in captionConcats)
                code[index].operand = statusCaption;
            foreach (var insert in inserts.OrderByDescending(item => item.Index))
                code.InsertRange(insert.Index, insert.Code);
            return code;
        }
    }

    [HarmonyPatch]
    internal static class ContainmentFeedbackPatch
    {
        private const string Scope = "QudL10n.Character.ContainmentFeedback";
        private const int Enter = 0x0600A2D4;
        private const int Exit = 0x0600A2D5;
        private const int ExitBlocked = 0x0600A2D6;
        private const int Engulf = 0x06009A69;
        private const int EnclosedTag = 0x060088A3;
        private const int EngulfedTag = 0x060088BB;
        private const int None = -1;
        private const int Player = -2;
        private const int SubjectWithVerb = -3;
        private const int SecondSubjectWithVerb = -4;

        private static readonly (int Method, int Offset, int Arity, string Anchor, string Key, int Actor, int Target)[] Sites = {
            (Engulf, 0x0085, 2, " too large for you to engulf.", "EngulfTooLarge", SubjectWithVerb, None),
            (Engulf, 0x0110, -1, " present situation.", "EngulfBlocked", SecondSubjectWithVerb, None),
            (Engulf, 0x01B8, 3, "You fail to engulf ", "EngulfFailed", None, 1),
            (Engulf, 0x0220, 4, " to engulf you, but", "Resisted", SubjectWithVerb, Player),
            (Engulf, 0x02D3, -1, " to engulf ", "Resisted", SubjectWithVerb, 2),
            (Enter, 0x001A, 3, "You cannot enter ", "Self", None, None),
            (Enter, 0x0079, 3, "You are too large to enter ", "TooLarge", None, 1),
            (Enter, 0x00CF, 2, " sealed.", "Sealed", None, SubjectWithVerb),
            (Enter, 0x012C, 3, "You are already in ", "AlreadyIn", None, 1),
            (Enter, 0x022E, -1, "You fail to get ", "EnterFailed.Player", None, 3),
            (Enter, 0x02F3, -1, " to get ", "EnterFailed.Other", 0, 6),
            (Exit, 0x0016, 0, "You are not enclosed.", "NotEnclosed", None, None),
            (Exit, 0x006F, 3, " that you are enclosed by.", "WrongEnclosure", None, 1),
            (Exit, 0x011F, -1, "You fail to extricate ", "ExitFailed.Player", None, 4),
            (Exit, 0x01F4, -1, " to extricate ", "ExitFailed.Other", 0, 5),
            (Exit, 0x02B9, -1, "You extricate ", "Exited", Player, 3),
            (Exit, 0x0372, -1, "extricate", "Exited", 0, 5),
            (ExitBlocked, 0x0050, 3, "You cannot do that while enclosed by ", "ExitBlocked", None, 1),
        };

        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (string method in new[] { nameof(Enclosing.EnterEnclosure), nameof(Enclosing.ExitEnclosure), nameof(Enclosing.EnclosureExitImpeded) })
                yield return AccessTools.DeclaredMethod(typeof(Enclosing), method);
            yield return AccessTools.DeclaredMethod(typeof(Engulfing), nameof(Engulfing.Engulf));
            foreach (var type in new[] { typeof(Enclosed), typeof(Engulfed) })
                yield return AccessTools.DeclaredMethod(type, nameof(Enclosed.HandleEvent), new[] { typeof(GetDisplayNameEvent) });
        }

        private static string DisplayName(string[] parts, int slot)
        {
            if (slot == None)
                return "";
            if (slot == Player)
                return "你";
            if (slot >= 0)
                return CombatNoticeText.Reference(parts[slot]);
            string part = parts[slot == SubjectWithVerb ? 0 : 1];
            int end = part.LastIndexOf(' ');
            if (end <= 0 || part[(end + 1)..] is not ("is" or "are" or "try" or "tries"))
                return null;
            string name = CombatNoticeText.Reference(part[..end]);
            return name.Equals("you", StringComparison.OrdinalIgnoreCase) ? "你" : name;
        }

        private static string Render(string[] parts, int site)
        {
            var rule = Sites[site];
            if (!QuestText.IsChinese || !Strings.TryGetString(Scope, rule.Key, out string frame) || string.IsNullOrEmpty(frame))
                return string.Concat(parts);
            string actor = DisplayName(parts, rule.Actor);
            string target = DisplayName(parts, rule.Target);
            if (actor == null || target == null)
                return string.Concat(parts);
            return frame.StartReplace().SetArgument("actor", actor, Silent: true)
                .SetArgument("target", target, Silent: true).ToString();
        }

        private static string Single(string text, int site) => QuestText.IsChinese ? Render(new[] { text }, site) : text;
        private static string Pair(string a, string b, int site) => QuestText.IsChinese ? Render(new[] { a, b }, site) : string.Concat(a, b);
        private static string Triple(string a, string b, string c, int site) => QuestText.IsChinese ? Render(new[] { a, b, c }, site) : string.Concat(a, b, c);
        private static string Four(string a, string b, string c, string d, int site)
            => QuestText.IsChinese ? Render(new[] { a, b, c, d }, site) : string.Concat(a, b, c, d);

        private static string RenderEnclosure(string original, Enclosing enclosure, GameObject actor, int site)
        {
            string key = Sites[site].Key;
            if (ClassicInterfaceText.Find(Scope, key) is not string frame)
                return original;
            var text = frame.StartReplace();
            if (frame.Contains("=actor=", StringComparison.Ordinal))
                text.SetArgument("actor", NativeParameterReplacers.StripRoundMarks(CombatNoticeText.Actor(actor)), Silent: true);
            if (frame.Contains("=target=", StringComparison.Ordinal))
                text.SetArgument("target", CreatureNoticeText.VisibleName(enclosure.ParentObject, shortName: key != "WrongEnclosure"), Silent: true);
            return text.ToString();
        }

        private static string Tag(Effect effect)
        {
            bool enclosed = effect is Enclosed;
            GameObject container = enclosed ? ((Enclosed)effect).EnclosedBy : ((Engulfed)effect).EngulfedBy;
            string frame = ClassicInterfaceText.Find(Scope, enclosed ? "TagEnclosed" : "TagEngulfed");
            if (frame != null)
            {
                string name = container.GetDisplayName(Single: enclosed, Short: true, BaseOnly: !enclosed, SecondPerson: true);
                return frame.StartReplace().SetArgument("target", NativeParameterReplacers.StripRoundMarks(name), Silent: true).ToString();
            }
            return enclosed ? "[{{B|enclosed in " + container.an(Single: true) + "}}]"
                : "[{{B|engulfed by " + container.an(Short: true, BaseOnly: true) + "}}]";
        }

        [HarmonyPriority(Priority.First)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            int[] offsets = FixedNoticePatch.StockOffsets(code);
            if (original.MetadataToken is EnclosedTag or EngulfedTag)
            {
                bool enclosed = original.MetadataToken == EnclosedTag;
                int concat = Array.IndexOf(offsets, enclosed ? 0x0044 : 0x0045);
                string prefix = enclosed ? "[{{B|enclosed in " : "[{{B|engulfed by ";
                int start = code.FindIndex(op => op.LoadsConstant(prefix));
                var join = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
                var addTag = AccessTools.Method(typeof(GetDisplayNameEvent), nameof(GetDisplayNameEvent.AddTag));
                if (start >= 0 && concat > start + 4 && concat + 2 < code.Count
                    && code[start + 1].IsLdarg(0) && code[start + 2].LoadsField(AccessTools.DeclaredField(original.DeclaringType,
                        enclosed ? nameof(Enclosed.EnclosedBy) : nameof(Engulfed.EngulfedBy)))
                    && code[concat - 2].Calls(AccessTools.Method(typeof(GameObject), nameof(GameObject.an)))
                    && code[concat - 1].LoadsConstant("}}]") && code[concat].Calls(join) && code[concat + 1].LoadsConstant(0)
                    && code[concat + 2].Calls(addTag) && code[start].blocks.Count == 0
                    && code.Skip(start + 1).Take(concat - start).All(PlaceNameGenerationPatch.Unlabelled))
                {
                    var effect = CodeInstruction.LoadArgument(0).MoveLabelsFrom(code[start]);
                    code.RemoveRange(start, concat - start + 1);
                    code.InsertRange(start, new[] { effect, CodeInstruction.Call(typeof(ContainmentFeedbackPatch), nameof(Tag)) });
                }
                return code;
            }
            var edits = new List<(int Index, int Site, bool Literal, bool Enclosure, MethodInfo Render)>();
            for (int site = 0; site < Sites.Length; site++)
            {
                var rule = Sites[site];
                if (rule.Method != original.MetadataToken)
                    continue;
                int index = Array.IndexOf(offsets, rule.Offset);
                if (index < 0)
                    return code;
                bool literal = rule.Arity == 0;
                var concat = literal ? null : AccessTools.Method(typeof(string), nameof(string.Concat), rule.Arity < 0
                    ? new[] { typeof(string[]) } : Enumerable.Repeat(typeof(string), rule.Arity).ToArray());
                if (literal ? !code[index].LoadsConstant(rule.Anchor)
                    : !code[index].Calls(concat) || !code.Take(index).Any(op => op.LoadsConstant(rule.Anchor)))
                    return code;
                bool enclosure = !literal && rule.Method is Enter or Exit;
                int insertion = literal || enclosure ? index + 1 : index;
                if (!PlaceNameGenerationPatch.Unlabelled(code[insertion]))
                    return code;
                string renderer = enclosure ? nameof(RenderEnclosure) : rule.Arity switch { -1 => nameof(Render), 0 => nameof(Single), 2 => nameof(Pair), 3 => nameof(Triple), _ => nameof(Four) };
                edits.Add((insertion, site, literal, enclosure, AccessTools.Method(typeof(ContainmentFeedbackPatch), renderer)));
            }
            foreach (var edit in edits.OrderByDescending(row => row.Index))
            {
                if (edit.Enclosure)
                {
                    code.InsertRange(edit.Index, new[] { CodeInstruction.LoadArgument(0), CodeInstruction.LoadArgument(1),
                        new CodeInstruction(OpCodes.Ldc_I4, edit.Site), new CodeInstruction(OpCodes.Call, edit.Render) });
                    continue;
                }
                if (edit.Literal)
                    code.Insert(edit.Index, new CodeInstruction(OpCodes.Call, edit.Render));
                else
                    code[edit.Index].operand = edit.Render;
                code.Insert(edit.Index, new CodeInstruction(OpCodes.Ldc_I4, edit.Site));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(Stasis), nameof(Stasis.HandleEvent), new[] { typeof(BeforeApplyDamageEvent) })]
    internal static class StasisDeflectionDisplayPatch
    {
        private const string PlayerScope = "QudL10n.RightPanelLog.LOC-002369";
        private const string ObserverScope = "QudL10n.RightPanelLog.LOC-002371";
        private const string PlayerKey = "Your attack bounces harmlessly off of =objectName1=.";

        private static string Player(string start, string target, string end, Stasis effect)
            => (QuestText.IsChinese ? CharacterSheetText.Frame(PlayerScope, PlayerKey,
                ("objectName1", effect.Object.GetDisplayName())) : null) ?? string.Concat(start, target, end);

        private static string Observer(string possessive, string middle, string target, string end,
            Stasis effect, BeforeApplyDamageEvent e)
            => (QuestText.IsChinese ? CharacterSheetText.Frame(ObserverScope, "Bounced",
                ("attacker", CombatNoticeText.Actor(e.Actor)), ("target", CombatNoticeText.Actor(effect.Object))) : null)
                ?? string.Concat(possessive, middle, target, end);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var player = AccessTools.Method(typeof(string), nameof(string.Concat),
                new[] { typeof(string), typeof(string), typeof(string) });
            var other = AccessTools.Method(typeof(string), nameof(string.Concat),
                new[] { typeof(string), typeof(string), typeof(string), typeof(string) });
            for (int i = 0; i < code.Count; i++)
            {
                var op = code[i];
                if (i > 0 && code[i - 1].LoadsConstant("."))
                {
                    if (op.Calls(player))
                    {
                        yield return CodeInstruction.LoadArgument(0).MoveLabelsFrom(op);
                        op.operand = AccessTools.Method(typeof(StasisDeflectionDisplayPatch), nameof(Player));
                    }
                    else if (op.Calls(other))
                    {
                        yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(op);
                        yield return new CodeInstruction(OpCodes.Ldarg_1);
                        op.operand = AccessTools.Method(typeof(StasisDeflectionDisplayPatch), nameof(Observer));
                    }
                }
                yield return op;
            }
        }
    }

    [HarmonyPatch]
    internal static class StasisEntanglerNoticePatch
    {
        private const string Scope = "QudL10n.RightPanelLog.StasisEntangler";
        private const string Title = "Stasis Entangler";
        private const string NoTarget = "There is no one there for you to entangle.";
        private const string Around = " appear all around.";
        private const string Near = " appear nearby.";

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(CyberneticsStasisEntangler), nameof(CyberneticsStasisEntangler.ActivateStasisEntangler));
            yield return AccessTools.DeclaredMethod(typeof(CyberneticsStasisEntangler), "DeployToCells");
        }

        private static string Fixed(string original)
            => QuestText.IsChinese && Strings.TryGetString(Scope, original, out string text) && !string.IsNullOrEmpty(text) ? text : original;

        internal static string FieldName(string name)
        {
            string field = NativeParameterReplacers.StripRoundMarks(name);
            string stock = ConsoleLib.Console.Markup.Strip(field);
            return !string.IsNullOrEmpty(stock) && Strings.TryGetString(Scope, "Name:" + stock, out string translated)
                ? field.Replace(stock, translated) : field;
        }

        private static string Fields(string name, string key)
            => QuestText.IsChinese && Strings.TryGetString(Scope, key, out string frame) && !string.IsNullOrEmpty(frame)
                ? frame.StartReplace().SetArgument("field", FieldName(name), Silent: true).ToString() : null;

        private static string AllAround(string field, string suffix)
            => Fields(field, "AllAround") ?? string.Concat(field.Pluralize().Capitalize(), suffix);

        private static string Nearby(string prefix, string field, string suffix)
            => Fields(field, "Nearby") ?? string.Concat(prefix, field.Pluralize(), suffix);

        private static bool IsNameCall(CodeInstruction op, string name)
            => op.operand is MethodInfo method && method.Name == name;

        [HarmonyPriority(Priority.First)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            int[] offsets = FixedNoticePatch.StockOffsets(code);
            var host = typeof(StasisEntanglerNoticePatch);
            if (original.Name == nameof(CyberneticsStasisEntangler.ActivateStasisEntangler))
            {
                int title = Array.IndexOf(offsets, 0x00CA);
                int fail = Array.IndexOf(offsets, 0x00F5);
                if (title < 0 || fail < 0 || !code[title].LoadsConstant(Title) || !code[fail].LoadsConstant(NoTarget))
                    return code;
                code.Insert(fail + 1, CodeInstruction.Call(host, nameof(Fixed)));
                code.Insert(title + 1, CodeInstruction.Call(host, nameof(Fixed)));
                return code;
            }

            int around = Array.IndexOf(offsets, 0x0187);
            int near = Array.IndexOf(offsets, 0x01AE);
            var pair = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var triple = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            if (around < 4 || near < 5 || !code[around].Calls(pair) || !code[near].Calls(triple)
                || !code[around - 1].LoadsConstant(Around) || !code[near - 1].LoadsConstant(Near) || !code[near - 5].LoadsConstant("Several ")
                || !IsNameCall(code[around - 4], "get_ShortDisplayName") || !IsNameCall(code[near - 3], "get_ShortDisplayName")
                || !IsNameCall(code[around - 3], "Pluralize") || !IsNameCall(code[around - 2], "Capitalize")
                || !IsNameCall(code[near - 2], "Pluralize"))
                return code;
            foreach (int index in new[] { around - 3, around - 2, near - 2 })
            {
                code[index].opcode = OpCodes.Nop;
                code[index].operand = null;
            }
            code[around].operand = AccessTools.Method(host, nameof(AllAround));
            code[near].operand = AccessTools.Method(host, nameof(Nearby));
            return code;
        }
    }

    [HarmonyPatch(typeof(Stuck), nameof(Stuck.GetDetails))]
    internal static class StuckDetailsPatch
    {
        private static void Postfix(Stuck __instance, ref string __result)
        {
            if (QuestText.IsChinese && !string.IsNullOrEmpty(__result))
                __result = AbilityStatusText.StuckDetails(__instance, __result) ?? __result;
        }
    }

    [HarmonyPatch]
    internal static class SubmergedDenialPatch
    {
        private const string Raw = "You cannot do that while submerged.";
        private const string Scope = "QudL10n.RightPanelLog.Submerged";

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(Submerged), nameof(Submerged.FireEvent), new[] { typeof(Event) }),
            AccessTools.DeclaredMethod(typeof(Submerged), nameof(Submerged.HandleEvent), new[] { typeof(CanChangeMovementModeEvent) }),
        };

        private static string Denial(string raw) => ClassicInterfaceText.Find(Scope, raw) ?? raw;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var op in instructions)
            {
                yield return op;
                if (op.LoadsConstant(Raw))
                    yield return CodeInstruction.Call(typeof(SubmergedDenialPatch), nameof(Denial));
            }
        }
    }

    [HarmonyPatch]
    internal static class LifeDrainFeedbackPatch
    {
        internal const string Scope = "QudL10n.RightPanelLog.LifeDrainActions";
        internal const string Heard = "you hear a cry of distress from =objectName1=";

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(LifeDrain), nameof(LifeDrain.Apply), new[] { typeof(GameObject) }),
            AccessTools.DeclaredMethod(typeof(LifeDrain), nameof(LifeDrain.HandleEvent), new[] { typeof(EndTurnEvent) }),
        };

        private static string BondCaption(string raw) => ClassicInterfaceText.Find(Scope, raw) ?? raw;

        private static string Resistance(string original, LifeDrain effect, bool drainerIsPlayer)
        {
            if (!QuestText.IsChinese)
                return original;
            string scope = drainerIsPlayer ? "QudL10n.RightPanelLog.LOC-002125" : "QudL10n.RightPanelLog.LOC-002126";
            var witness = drainerIsPlayer ? effect.Object : effect.Drainer;
            return CharacterSheetText.Frame(scope, "Resisted", (drainerIsPlayer ? "target" : "drainer", CombatNoticeText.Actor(witness)))
                ?? original;
        }

        private static void Distress(string because, Cell cell, GameObject victim, bool threat)
        {
            string display = !QuestText.IsChinese || victim == null ? null
                : CharacterSheetText.Frame("QudL10n.RightPanelLog.LOC-014333", Heard, ("target", CombatNoticeText.Name(victim)));
            ThreatNoticeText.InterruptWithDisplay(because, cell, victim, threat, display);
        }

        [HarmonyPriority(Priority.First)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var offsets = FixedNoticePatch.StockOffsets(code);
            var host = typeof(LifeDrainFeedbackPatch);
            if (original.Name == nameof(LifeDrain.Apply))
            {
                int interrupt = Array.IndexOf(offsets, 0x01F9);
                var stock = AccessTools.DeclaredMethod(typeof(AutoAct), nameof(AutoAct.Interrupt),
                    new[] { typeof(string), typeof(Cell), typeof(GameObject), typeof(bool) });
                if (interrupt >= 0 && code[interrupt].Calls(stock))
                    code[interrupt].operand = AccessTools.DeclaredMethod(host, nameof(Distress));
                int particle = Array.IndexOf(offsets, 0x0111);
                if (particle >= 0 && code[particle].LoadsConstant("*bonded*"))
                    code.Insert(particle + 1, CodeInstruction.Call(host, nameof(BondCaption)));
            }
            else
            {
                foreach (var (offset, drainerIsPlayer) in new[] { (0x01D9, false), (0x01A2, true) })
                {
                    int at = Array.IndexOf(offsets, offset);
                    if (at < 0 || code[at].operand is not MethodInfo concat || concat.DeclaringType != typeof(string) || concat.Name != nameof(string.Concat))
                        continue;
                    code.InsertRange(at + 1, new[] { CodeInstruction.LoadArgument(0),
                        new CodeInstruction(drainerIsPlayer ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0),
                        CodeInstruction.Call(host, nameof(Resistance)) });
                }
            }
            return code;
        }
    }

    internal static class CirculatoryNoticeText
    {
        internal const string DamageScope = "QudL10n.RightPanelLog.LOC-013176";
        internal const string DisplayScope = "QudL10n.RightPanelLog.Bleeding";

        internal static string Kind(string term) => term switch
        {
            "bleeding" or "流血" => "bleeding",
            "leaking" or "正在泄漏" or "泄漏" => "leaking",
            "oozing" or "正在渗漏" or "渗液" => "oozing",
            "fluxing" or "流变" or "逸流" or "渗出通量液" => "fluxing",
            "hemorrhaging" or "大出血" or "出血" => "hemorrhaging",
            "nosebleed" or "nose流血" or "鼻出血" => "nasal-bleeding",
            "noseleak" or "nose泄漏" or "鼻部泄漏" => "nasal-leaking",
            "noseooze" or "nose软泥" or "鼻部渗液" => "nasal-oozing",
            "nosefluxation" or "nose流变物" or "鼻部逸流" => "nasal-fluxing",
            _ => null,
        };

        internal static string Word(string raw)
            => Kind(NativeParameterReplacers.StripRoundMarks(raw)?.Trim()) is string kind
                ? ClassicInterfaceText.Find(DisplayScope, "Term." + kind) : null;

        internal static string Label(string raw)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(raw) || raw.Contains(CombatNoticeText.Mark))
                return raw;
            string plain = ColorUtility.StripFormatting(raw);
            int at = raw.LastIndexOf(plain, StringComparison.Ordinal);
            return at >= 0 && Word(plain) is string shown ? raw[..at] + shown + raw[(at + plain.Length)..] + CombatNoticeText.Mark : raw;
        }

        internal static string DamageKind(string raw, Damage damage)
        {
            bool bleeding = damage.HasAttribute("Bleeding");
            if (!bleeding && (!damage.HasAttribute("Circulatory") || !damage.HasAttribute("Unavoidable")))
                return null;
            string message = NativeParameterReplacers.StripRoundMarks(raw);
            string term = message?.StartsWith("from ", StringComparison.Ordinal) == true && message.EndsWith(".", StringComparison.Ordinal)
                ? message[5..^1]
                : message?.StartsWith("来自", StringComparison.Ordinal) == true && message.EndsWith("。", StringComparison.Ordinal)
                    ? message[2..^1] : null;
            if (term == null)
                return null;
            term = CombatNoticeText.Reference(term.Trim());
            if (bleeding)
                return Kind(term);
            return term switch
            {
                "nosebleed" or "流鼻血" => "SunderNosebleed",
                "processor leak" or "处理器泄漏" => "SunderProcessor",
                "hemorrhage" or "脑出血" => "SunderHemorrhage",
                "psychic attack" or "心灵攻击" => "SunderPsychic",
                _ => null,
            };
        }
    }

    [HarmonyPatch(typeof(Bleeding), nameof(Bleeding.GetDescription))]
    internal static class BleedingLabelPatch
    {
        private static void Postfix(Bleeding __instance, ref string __result)
        {
            if (__instance.GetType().Assembly == typeof(Bleeding).Assembly)
                __result = CirculatoryNoticeText.Label(__result);
        }
    }

    [HarmonyPatch(typeof(Nosebleed), nameof(Nosebleed.GetStateDescription))]
    internal static class NosebleedStatePatch
    {
        private static void Postfix(Nosebleed __instance, ref string __result)
        {
            if (!QuestText.IsChinese || __instance.GetType().Assembly != typeof(Nosebleed).Assembly
                || CirculatoryNoticeText.Word(__instance.CirculatoryLossTerm) is not string loss)
                return;
            string area = __instance.Hemorrhage ? "Cerebral" : "Nasal";
            if (ClassicInterfaceText.Find(CirculatoryNoticeText.DisplayScope, "State." + area) is string frame)
                __result = frame.StartReplace().SetArgument("loss", loss).ToString().Color(__instance.Color);
        }
    }

    [HarmonyPatch]
    internal static class NosebleedNoticePatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(Nosebleed), nameof(Nosebleed.StartMessage)),
            AccessTools.DeclaredMethod(typeof(Nosebleed), nameof(Nosebleed.StopMessage)),
        };

        private static string Present(string possessor, string verb, string term, string suffix, GameObject actor, string key)
        {
            if (!QuestText.IsChinese || CirculatoryNoticeText.Word(term) is not string loss
                || ClassicInterfaceText.Find(CirculatoryNoticeText.DisplayScope, key) is not string frame)
                return string.Concat(possessor, verb, term, suffix);
            string name = CombatNoticeText.Actor(actor);
            if (!actor.IsPlayer() && actor.Holder is GameObject holder)
                name = CombatNoticeText.Actor(holder) + "的" + name;
            return frame.StartReplace().SetArgument("actorName", NativeParameterReplacers.StripRoundMarks(name))
                .SetArgument("loss", loss).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat),
                new[] { typeof(string), typeof(string), typeof(string), typeof(string) });
            var calls = Enumerable.Range(0, code.Count).Where(at => code[at].Calls(concat)).ToArray();
            if (calls.Length != 4 || calls.Where((at, index) => code[at - 1].operand as string != (index % 2 == 0
                ? original.Name == nameof(Nosebleed.StartMessage) ? " more heavily." : " quite so heavily." : ".")).Any())
                return code;
            string action = original.Name == nameof(Nosebleed.StartMessage) ? "Start" : "Stop";
            for (int index = calls.Length - 1; index >= 0; index--)
            {
                int at = calls[index];
                string key = "Nasal." + action + "." + (index < 2 ? "noses" : "nose") + "." + index % 2;
                code[at].operand = AccessTools.DeclaredMethod(typeof(NosebleedNoticePatch), nameof(Present));
                code.InsertRange(at, new[] { CodeInstruction.LoadArgument(1).MoveLabelsFrom(code[at]), new CodeInstruction(OpCodes.Ldstr, key) });
            }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class RecoveryNoticePatch
    {
        private const string HealScope = "GameObject Heal Message";
        private const string LossScope = "QudL10n.RightPanelLog.LOC-000856";
        private const string BleedScope = "QudL10n.RightPanelLog.Bleeding";

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Heal), new[] { typeof(int), typeof(bool), typeof(bool), typeof(bool) }),
            AccessTools.DeclaredMethod(typeof(Bleeding), nameof(Bleeding.StartMessage)),
            AccessTools.DeclaredMethod(typeof(Bleeding), nameof(Bleeding.StopMessage)),
        };

        private static string Health(string original, string phrase, int amount)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(phrase))
                return original;
            int split = phrase.LastIndexOf(' ');
            if (split <= 0 || phrase[(split + 1)..] is not ("heal" or "heals" or "lose" or "loses"))
                return original;
            bool gain = amount > 0;
            if (!Strings.TryGetString(gain ? HealScope : LossScope, gain ? "FromStockName" : "Statement", out string frame))
                return original;
            string actor = NativeParameterReplacers.StripRoundMarks(NarrativeDisplayPatch.OwnedReference(phrase[..split].TrimEnd(',')));
            if (actor is "You" or "you")
                actor = "你";
            return frame.StartReplace().SetArgument(gain ? "actorName" : "subject", actor, Silent: true)
                .SetArgument(gain ? "amount" : "points", Math.Abs((long)amount), Silent: true).ToString();
        }

        private static string OtherWound(string original, GameObject actor)
        {
            const string stops = " stops ";
            if (!QuestText.IsChinese || !Strings.TryGetString(BleedScope, "Stop.Another", out string frame))
                return original;
            int boundary = original.LastIndexOf(stops, StringComparison.Ordinal);
            if (boundary < 0 || !original.EndsWith(".", StringComparison.Ordinal))
                return original;
            string tail = original[(boundary + stops.Length)..^1];
            string loss = NarrativeActorDisplayPatch.LossName(tail);
            if (loss == null)
                return original;
            return frame.StartReplace().SetArgument("actor", actor, Silent: true)
                .SetArgument("loss", loss, Silent: true).ToString();
        }

        private static bool Concat(CodeInstruction op) => op.operand is MethodInfo method
            && method.DeclaringType == typeof(string) && method.Name == nameof(string.Concat);

        [HarmonyPriority(Priority.Last)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions,
            MethodBase original, ILGenerator generator)
        {
            var code = instructions.ToList();
            var host = typeof(RecoveryNoticePatch);
            if (original.DeclaringType == typeof(GameObject))
            {
                var log = AccessTools.DeclaredMethod(typeof(MessageQueue), nameof(MessageQueue.AddPlayerMessage),
                    new[] { typeof(string), typeof(char), typeof(bool) });
                var does = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Does));
                int[] names = Enumerable.Range(0, code.Count).Where(i => code[i].Calls(does)).ToArray();
                int[] logs = Enumerable.Range(0, code.Count).Where(i => code[i].Calls(log)).ToArray();
                var locals = original.GetMethodBody().LocalVariables;
                if (names.Length != 2 || logs.Length != 2 || locals.Count == 0 || locals[0].LocalType != typeof(int))
                    return code;
                var edits = new List<(int At, CodeInstruction[] Code)>();
                for (int branch = 0; branch < names.Length; branch++)
                {
                    int name = names[branch];
                    int output = code.FindLastIndex(logs[branch] - 1, op => Concat(op)) + 1;
                    if (output <= name + 1 || !PlaceNameGenerationPatch.Unlabelled(code[output])
                        || !PlaceNameGenerationPatch.Unlabelled(code[name + 1]))
                        return code;
                    var subject = generator.DeclareLocal(typeof(string));
                    edits.Add((name + 1, new[] { new CodeInstruction(OpCodes.Dup), new CodeInstruction(OpCodes.Stloc, subject) }));
                    edits.Add((output, new[] { new CodeInstruction(OpCodes.Ldloc, subject), new CodeInstruction(OpCodes.Ldloc_0),
                        CodeInstruction.Call(host, nameof(Health)) }));
                }
                foreach (var edit in edits.OrderByDescending(edit => edit.At))
                    code.InsertRange(edit.At, edit.Code);
                return code;
            }

            bool start = original.Name == nameof(Bleeding.StartMessage);
            int[] branches = Enumerable.Range(1, code.Count - 1).Where(i => code[i].operand is MethodInfo call
                && call.Name == "DidX" && call.GetParameters()[^1].Name == "ExpectMessage").ToArray();
            if (branches.Length != (start ? 2 : 1) || branches.Any(i => code[i - 1].opcode != OpCodes.Ldnull
                || !PlaceNameGenerationPatch.Unlabelled(code[i])))
                return code;
            for (int branch = branches.Length - 1; branch >= 0; branch--)
            {
                int call = branches[branch];
                code[call - 1].opcode = OpCodes.Ldstr;
                code[call - 1].operand = start ? branch == 0 ? "LOC-001774" : "LOC-001779" : "LOC-001785";
                code.Insert(call, CodeInstruction.Call(typeof(NarrativeRoutePatch), nameof(NarrativeRoutePatch.Encode)));
            }
            if (!start)
            {
                int other = code.FindIndex(op => op.LoadsConstant("One of "));
                int output = other < 0 ? 0 : code.FindIndex(other + 1, Concat) + 1;
                if (output > other && output > 0 && PlaceNameGenerationPatch.Unlabelled(code[output]))
                    code.InsertRange(output, new[] { new CodeInstruction(OpCodes.Ldarg_1), CodeInstruction.Call(host, nameof(OtherWound)) });
            }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class WindupNoticePatch
    {
        private const string Scope = "QudL10n.RightPanelLog.Windup";
        private const string MenuScope = "QudL10n.ItemEquipment.StockDeviceAction";
        private static readonly MethodInfo Action = AccessTools.DeclaredMethod(typeof(Windup), nameof(Windup.HandleEvent),
            new[] { typeof(InventoryActionEvent) });
        private static readonly MethodInfo Menu = AccessTools.DeclaredMethod(typeof(Windup), nameof(Windup.HandleEvent),
            new[] { typeof(GetInventoryActionsEvent) });

        private static IEnumerable<MethodBase> TargetMethods() => new[] { Action, Menu };

        private static string MenuLabel(string original, Windup part)
            => QuestText.IsChinese && part.ParentObject.Blueprint == "Massage Chair" && string.IsNullOrEmpty(original)
                && Strings.TryGetString(MenuScope, "WindUp", out string label) ? label : original;

        private static string Render(Windup part, GameObject actor, string device, bool success)
        {
            if (!QuestText.IsChinese)
                return null;
            string verb = part.ActionVerb;
            string action = "";
            if (verb != null && !Strings.TryGetString("QudL10n.RightPanelLog.PowerAction", "Verb:" + verb.ToLowerInvariant(), out action))
            {
                if (!ConsoleLib.Console.Markup.Strip(verb).Any(c => c is >= '\u3400' and <= '\u9fff'))
                    return null;
                action = NativeParameterReplacers.StripRoundMarks(verb);
            }
            string key = (verb == null ? "Default" : "Configured") + (success ? "Success" : "Failure");
            if (!Strings.TryGetString(Scope, key, out string frame) || string.IsNullOrEmpty(frame))
                return null;
            return frame.StartReplace().SetArgument("actor", CombatNoticeText.Actor(actor), Silent: true)
                .SetArgument("device", CombatNoticeText.Reference(device), Silent: true)
                .SetArgument("action", action, Silent: true).ToString();
        }

        private static string ArrayMessage(string[] parts, Windup part, InventoryActionEvent e)
        {
            string device = parts.Length switch { 5 or 7 => parts[3], 8 => parts[4], _ => null };
            return (device == null ? null : Render(part, e.Actor, device, parts.Length == 5)) ?? string.Concat(parts);
        }

        private static string ObservedSuccess(string predicate, string space, string device, string end, Windup part, InventoryActionEvent e)
            => Render(part, e.Actor, device, success: true) ?? string.Concat(predicate, space, device, end);

        [HarmonyPriority(Priority.First)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            int[] offsets = FixedNoticePatch.StockOffsets(code);
            if (original == Menu)
            {
                int field = Array.IndexOf(offsets, 0x001A);
                if (field >= 0 && code[field].LoadsField(AccessTools.Field(typeof(Windup), nameof(Windup.ActionLabel))))
                    code.InsertRange(field + 1, new[] { new CodeInstruction(OpCodes.Ldarg_0),
                        CodeInstruction.Call(typeof(WindupNoticePatch), nameof(MenuLabel)) });
                return code;
            }
            int[] sites = new[] { 0x00BA, 0x0181, 0x01F3, 0x027C }.Select(offset => Array.IndexOf(offsets, offset)).ToArray();
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var four = AccessTools.Method(typeof(string), nameof(string.Concat), Enumerable.Repeat(typeof(string), 4).ToArray());
            if (sites.Any(i => i < 0 || !PlaceNameGenerationPatch.Unlabelled(code[i]))
                || !sites.Take(3).All(i => code[i].Calls(concat)) || !code[sites[3]].Calls(four))
                return code;
            for (int i = sites.Length - 1; i >= 0; i--)
            {
                int site = sites[i];
                code[site].operand = AccessTools.Method(typeof(WindupNoticePatch), i == 3 ? nameof(ObservedSuccess) : nameof(ArrayMessage));
                code.InsertRange(site, new[] { new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldarg_1) });
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(IActivePart), nameof(IActivePart.GetStatusDescription))]
    internal static class ActivePartStatusNamePatch
    {
        private const string Scope = "QudL10n.ItemEquipment.Device.StatusName";
        private const string Configured = "QudL10n.ItemEquipment.Device.ConfiguredStatus.";

        private static string LocalFailure(string source, IActivePart part)
        {
            var type = part.GetType();
            string scope = part is SlottedCellCharger ? "SlottedCellCharger Status " + source
                : type.Assembly == typeof(IActivePart).Assembly ? "Active Part Local Failure " + type.Name : null;
            return scope == null ? source : ClassicInterfaceText.Find(scope, source) ?? source;
        }

        private static string Format(string name, string value, string style, IActivePart part)
        {
            if (!QuestText.IsChinese)
                return StyledStatus.Format(name, value, style);
            string translated = part switch
            {
                IntPropertyChanger { AffectedProperty: "ButcheryToolEquipped" } => ClassicInterfaceText.Find(Scope + ".ButcheryTool", name),
                SolarArray when part.GetType() == typeof(SolarArray) && name == "SolarArray" => ClassicInterfaceText.Find("Active Part Status Name SolarArray", name),
                ReclamationCist when name == "ReclamationSystems" => ClassicInterfaceText.Find("Active Part Status Name ReclamationSystems", name),
                CyberneticsBiodynamicPowerPlant when name == "BiodynamicPowerPlant" => ClassicInterfaceText.Find("Active Part Status Name BiodynamicPowerPlant", name),
                CyberneticsPrecisionForceLathe when name == "PrecisionForceLathe" => ClassicInterfaceText.Find("Active Part Status Name PrecisionForceLathe", name),
                _ => null,
            };
            translated ??= ClassicInterfaceText.Find(Scope, name);
            if (part.NameForStatus != null)
                for (var blueprint = part.ParentObject?.GetBlueprint(UseDefault: false); blueprint != null; blueprint = blueprint.ShallowParent)
                    if (ClassicInterfaceText.Find(Configured + blueprint.Name + "." + part.Name, name) is string configured)
                    {
                        translated = configured;
                        break;
                    }
            bool markedReason = value?.EndsWith(CombatNoticeText.Mark, StringComparison.Ordinal) == true;
            string shown = StyledStatus.Format(translated == null ? name : NativeParameterReplacers.StripRoundMarks(translated),
                markedReason ? NativeParameterReplacers.StripRoundMarks(value) : value, style);
            return translated != null || markedReason ? shown + CombatNoticeText.Mark : shown;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var format = AccessTools.DeclaredMethod(typeof(StyledStatus), nameof(StyledStatus.Format));
            var failure = AccessTools.DeclaredMethod(typeof(IActivePart), nameof(IActivePart.GetActivePartLocallyDefinedFailureDescription));
            var host = typeof(ActivePartStatusNamePatch);
            int at = code.FindIndex(op => op.Calls(format));
            if (at >= 0 && code.Count(op => op.Calls(format)) == 1)
            {
                code[at].operand = AccessTools.DeclaredMethod(host, nameof(Format));
                code.Insert(at, CodeInstruction.LoadArgument(0).MoveLabelsFrom(code[at]));
            }
            int failureAt = code.FindIndex(op => op.Calls(failure));
            if (failureAt >= 0 && code.FindLastIndex(op => op.Calls(failure)) == failureAt)
                code.InsertRange(failureAt + 1, new[] { CodeInstruction.LoadArgument(0), CodeInstruction.Call(host, nameof(LocalFailure)) });
            return code;
        }
    }

    [HarmonyPatch(typeof(CyberneticsPrecisionForceLathe), nameof(CyberneticsPrecisionForceLathe.ActivatePrecisionForceLathe))]
    internal static class ForceLatheFailurePatch
    {
        private const string Scope = "QudL10n.ItemEquipment.Interaction.Lathe";

        private static string NoRoom(string original, GameObject product)
        {
            string template = ClassicInterfaceText.Find(Scope, product == null ? "NoRoom" : "NoRoomForProduct");
            return template == null || product == null ? template ?? original : template.StartReplace()
                .SetArgument("product", CreatureNoticeText.VisibleName(product, shortName: true), Silent: true).ToString();
        }

        private static string Failure(string original) => ClassicInterfaceText.Find(Scope, original) ?? original;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var host = typeof(ForceLatheFailurePatch);
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var generate = AccessTools.DeclaredMethod(typeof(CyberneticsPrecisionForceLathe), "GenerateObject");
            var fail = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Fail), new[] { typeof(string) });
            int producer = code.FindIndex(op => op.Calls(generate));
            for (int i = 0; i < code.Count; i++)
            {
                yield return code[i];
                if (i + 1 >= code.Count || !PlaceNameGenerationPatch.Unlabelled(code[i + 1]))
                    continue;
                if (producer >= 0 && i > producer + 2 && code[producer + 1].opcode == OpCodes.Stloc_1
                    && code[i].Calls(concat) && code[i - 1].LoadsConstant(".") && code[i - 2].LoadsConstant("the result"))
                {
                    yield return CodeInstruction.LoadLocal(1);
                    yield return CodeInstruction.Call(host, nameof(NoRoom));
                }
                else if (code[i].LoadsConstant("Something went wrong.") && code[i + 1].Calls(fail))
                    yield return CodeInstruction.Call(host, nameof(Failure));
            }
        }
    }

    [HarmonyPatch]
    internal static class PoweredDeviceNoticePatch
    {
        private const string Scope = "QudL10n.RightPanelLog.PowerSwitch";
        private const string DeviceScope = "QudL10n.ItemEquipment.Device.PowerSwitch";
        private const string FailureScope = "QudL10n.ItemEquipment.Device.PowerFailure";

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(CyberneticsPrecisionForceLathe), nameof(CyberneticsPrecisionForceLathe.ActivatePrecisionForceLathe)),
            AccessTools.DeclaredMethod(typeof(CyberneticsStasisArena), nameof(CyberneticsStasisArena.ActivateStasisArena)),
            AccessTools.DeclaredMethod(typeof(CyberneticsStasisEntangler), nameof(CyberneticsStasisEntangler.ActivateStasisEntangler)),
            AccessTools.DeclaredMethod(typeof(CyberneticsTerminal2), nameof(CyberneticsTerminal2.AttemptInterface)),
            AccessTools.DeclaredMethod(typeof(AutomatedExternalDefibrillator), nameof(AutomatedExternalDefibrillator.AttemptDefibrillate)),
            AccessTools.DeclaredMethod(typeof(PowerSwitch), nameof(PowerSwitch.TryPowerSwitchOn)),
            AccessTools.DeclaredMethod(typeof(PowerSwitch), nameof(PowerSwitch.TryPowerSwitchOff)),
            AccessTools.DeclaredMethod(typeof(PowerSwitch), nameof(PowerSwitch.AccessCheck)),
            AccessTools.DeclaredMethod(typeof(PowerSwitch), nameof(PowerSwitch.HandleEvent), new[] { typeof(GetShortDescriptionEvent) }),
            AccessTools.DeclaredMethod(typeof(PowerSwitch), nameof(PowerSwitch.HandleEvent), new[] { typeof(GetDisplayNameEvent) }),
            AccessTools.DeclaredMethod(typeof(RemotePowerSwitch), nameof(RemotePowerSwitch.HandleEvent), new[] { typeof(InventoryActionEvent) }),
        };

        private static string Failure(string predicate, string space, string status, string punctuation)
        {
            if (!QuestText.IsChinese || !Strings.TryGetString(FailureScope, "Statement", out string frame))
                return string.Concat(predicate, space, status, punctuation);
            int spaceBeforeVerb = predicate.LastIndexOf(' ');
            if (spaceBeforeVerb <= 0 || predicate[(spaceBeforeVerb + 1)..] is not ("is" or "are"))
                return string.Concat(predicate, space, status, punctuation);
            string device = NativeParameterReplacers.StripRoundMarks(
                NarrativeDisplayPatch.OwnedReference(predicate[..spaceBeforeVerb].TrimEnd(',')));
            if (Strings.TryGetString(FailureScope, status, out string localized))
                status = localized;
            return frame.StartReplace().SetArgument("device", device, Silent: true)
                .SetArgument("status", NativeParameterReplacers.StripRoundMarks(status), Silent: true).ToString();
        }

        private static string SwitchMessage(string stock, GameObject device, GameObject key, bool strip)
            => SwitchMessageForActor(stock, device, key, strip, null);

        private static string SwitchMessageForActor(string stock, GameObject device, GameObject key, bool strip, GameObject actor)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(stock) || !Strings.TryGetString(Scope, stock, out string frame))
                return GameText.VariableReplace(stock, device, key, strip);
            var display = frame.StartReplace().SetArgument("device", CreatureNoticeText.VisibleActor(device), Silent: true);
            if (actor != null)
                display.SetArgument("operator", CreatureNoticeText.VisibleActor(actor), Silent: true);
            if (key != null)
                display.SetArgument("key", CreatureNoticeText.VisibleName(key, shortName: true), Silent: true);
            return display.StripColors(strip).ToString();
        }

        private static string Description(string stock, GameObject device, GameObject key, bool strip)
        {
            if (QuestText.IsChinese && !string.IsNullOrEmpty(stock) && Strings.TryGetString(DeviceScope, stock, out string text))
                stock = text;
            return GameText.VariableReplace(stock, device, key, strip);
        }

        private static string Adjective(string stock, GetDisplayNameEvent display)
            => QuestText.IsChinese && !display.ForSort && !string.IsNullOrEmpty(stock)
                && Strings.TryGetString(DeviceScope, stock, out string text) ? NativeParameterReplacers.StripRoundMarks(text) : stock;

        [HarmonyPriority(Priority.Last)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var host = typeof(PoweredDeviceNoticePatch);
            if (original.DeclaringType != typeof(PowerSwitch) && original.DeclaringType != typeof(RemotePowerSwitch))
            {
                var phrase = AccessTools.DeclaredMethod(typeof(IActivePart), nameof(IActivePart.GetStatusPhrase), Type.EmptyTypes);
                var concat = AccessTools.Method(typeof(string), nameof(string.Concat), Enumerable.Repeat(typeof(string), 4).ToArray());
                var fail = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.Fail), new[] { typeof(string) });
                int site = code.FindIndex(op => op.Calls(phrase));
                if (site > 0 && site + 3 < code.Count && code[site + 1].LoadsConstant(".")
                    && code[site + 2].Calls(concat) && code[site + 3].Calls(fail)
                    && code.FindLastIndex(op => op.Calls(phrase)) == site)
                    code[site + 2].operand = AccessTools.Method(host, nameof(Failure));
                return code;
            }

            if (original.GetParameters()[0].ParameterType == typeof(GetDisplayNameEvent))
            {
                var inactive = AccessTools.Field(typeof(PowerSwitch), nameof(PowerSwitch.InactiveAdjective));
                int site = code.FindLastIndex(op => op.LoadsField(inactive));
                if (site >= 0 && site + 2 < code.Count && code[site + 1].opcode == OpCodes.Ldc_I4_0
                    && code[site + 2].operand is MethodInfo add
                    && add.DeclaringType == typeof(GetDisplayNameEvent) && add.Name == nameof(GetDisplayNameEvent.AddAdjective)
                    && PlaceNameGenerationPatch.Unlabelled(code[site + 1]))
                    code.InsertRange(site + 1, new[] { new CodeInstruction(OpCodes.Ldarg_1), CodeInstruction.Call(host, nameof(Adjective)) });
                return code;
            }

            var replace = AccessTools.Method(typeof(GameText), nameof(GameText.VariableReplace),
                new[] { typeof(string), typeof(GameObject), typeof(GameObject), typeof(bool) });
            int[] calls = Enumerable.Range(0, code.Count).Where(i => code[i].Calls(replace)).ToArray();
            bool access = original.Name == nameof(PowerSwitch.AccessCheck);
            int expected = access ? 3 : original.DeclaringType == typeof(RemotePowerSwitch) ? 4 : 2;
            if (calls.Length != expected || (access && calls.Any(i => !PlaceNameGenerationPatch.Unlabelled(code[i]))))
                return code;
            bool description = original.GetParameters()[0].ParameterType == typeof(GetShortDescriptionEvent);
            var adapter = AccessTools.Method(host, access ? nameof(SwitchMessageForActor) : description ? nameof(Description) : nameof(SwitchMessage));
            foreach (int call in calls.Reverse())
            {
                code[call].operand = adapter;
                if (access)
                    code.Insert(call, new CodeInstruction(OpCodes.Ldarg_1));
            }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class EquipmentPowerNoticePatch
    {
        private const string Scope = "QudL10n.ItemEquipment.DeviceFeedback";
        private const string GridWarning = "You are leaving the ambient broadcast power grid and transitioning to backup power. Are you sure?";
        private const string Slag = "=objectName1= burns into bright slag.";

        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            AccessTools.DeclaredMethod(typeof(RequiresPowerToEquip), nameof(RequiresPowerToEquip.FireEvent)),
            AccessTools.DeclaredMethod(typeof(RequiresPowerToEquip), nameof(RequiresPowerToEquip.CheckEquip)),
            AccessTools.DeclaredMethod(typeof(CursedCellSocket), nameof(CursedCellSocket.HandleEvent), new[] { typeof(CellChangedEvent) }),
            AccessTools.DeclaredMethod(typeof(CursedCellSocket), nameof(CursedCellSocket.HandleEvent), new[] { typeof(CellDepletedEvent) }),
            AccessTools.DeclaredMethod(typeof(LiquidFueledPowerPlant), nameof(LiquidFueledPowerPlant.HandleEvent), new[] { typeof(EndTurnEvent) }),
            AccessTools.DeclaredMethod(typeof(AmbientPowerReceiver), nameof(AmbientPowerReceiver.HandleEvent), new[] { typeof(EnteringZoneEvent) }),
            AccessTools.DeclaredMethod(typeof(EnergyAmmoLoader), nameof(EnergyAmmoLoader.FireEvent)),
            AccessTools.DeclaredMethod(typeof(ElectricalDischargeLoader), nameof(ElectricalDischargeLoader.FireEvent)),
        };

        private static string EquipFailure(string article, string name, string verb, string ending, RequiresPowerToEquip part)
            => (QuestText.IsChinese ? CharacterSheetText.Frame(Scope, "EquipInoperative",
                ("object", CreatureNoticeText.VisibleName(part.ParentObject, shortName: true))) : null)
                ?? string.Concat(article, name, verb, ending);

        private static string Unequip(string[] pieces, RequiresPowerToEquip part)
            => (QuestText.IsChinese ? CharacterSheetText.Frame(Scope, "EquipStopped",
                ("object", CreatureNoticeText.VisibleName(part.ParentObject, shortName: true))) : null)
                ?? string.Concat(pieces);

        private static string CellLocked(string subjectAndVerb, string ending, CellChangedEvent change)
            => (QuestText.IsChinese ? CharacterSheetText.Frame(Scope, "CellLocked",
                ("object", CreatureNoticeText.VisibleName(change.NewCell, shortName: true))) : null)
                ?? string.Concat(subjectAndVerb, ending);

        private static string CellSlag(string subject, string ending, CellDepletedEvent depleted)
            => (QuestText.IsChinese ? CharacterSheetText.Frame("QudL10n.RightPanelLog.LOC-004527", Slag,
                ("objectName1", CreatureNoticeText.VisibleName(depleted.Object))) : null) ?? string.Concat(subject, ending);

        private static string FuelSpent(string[] pieces)
            => (QuestText.IsChinese ? CharacterSheetText.Frame(Scope, "FuelConsumed", ("object", NativeParameterReplacers.StripRoundMarks(pieces[1])),
                ("liquid", pieces[6])) : null) ?? string.Concat(pieces);

        private static string GridNotice(string original) => ClassicInterfaceText.Find(Scope, original) ?? original;

        private static string EmptySupplyOption(string original) => ClassicInterfaceText.Find(Scope, "CellSupplyNone") ?? original;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            Type host = original.DeclaringType;
            string adapter;
            string anchor;
            Type[] concatArguments;
            if (host == typeof(AmbientPowerReceiver) || host == typeof(EnergyAmmoLoader) || host == typeof(ElectricalDischargeLoader))
            {
                bool ambient = host == typeof(AmbientPowerReceiver);
                anchor = ambient ? GridWarning : "none";
                adapter = ambient ? nameof(GridNotice) : nameof(EmptySupplyOption);
                int literal = code.FindIndex(op => op.LoadsConstant(anchor));
                if (literal >= 0 && code.FindLastIndex(op => op.LoadsConstant(anchor)) == literal)
                    code.Insert(literal + 1, CodeInstruction.Call(typeof(EquipmentPowerNoticePatch), adapter));
                return code;
            }

            if (host == typeof(RequiresPowerToEquip) && original.Name == nameof(RequiresPowerToEquip.FireEvent))
            {
                (anchor, adapter) = (" not seem operational.", nameof(EquipFailure));
                concatArguments = new[] { typeof(string), typeof(string), typeof(string), typeof(string) };
            }
            else if (host == typeof(CursedCellSocket))
            {
                bool locked = original.GetParameters()[0].ParameterType == typeof(CellChangedEvent);
                (anchor, adapter) = locked ? (" firmly into the socket, preventing removal.", nameof(CellLocked))
                    : (" burns into bright slag.", nameof(CellSlag));
                concatArguments = new[] { typeof(string), typeof(string) };
            }
            else
            {
                (anchor, adapter) = host == typeof(LiquidFueledPowerPlant) ? (" consumed all of ", nameof(FuelSpent))
                    : (" operating; you unequip ", nameof(Unequip));
                concatArguments = new[] { typeof(string[]) };
            }

            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), concatArguments);
            int index = code.FindIndex(op => op.LoadsConstant(anchor));
            if (index < 0 || code.FindLastIndex(op => op.LoadsConstant(anchor)) != index)
                return code;
            int site = concatArguments[0] == typeof(string[]) ? code.FindIndex(index + 1, op => op.Calls(concat)) : index + 1;
            if (site < 0 || site >= code.Count || !code[site].Calls(concat))
                return code;
            code[site].operand = AccessTools.DeclaredMethod(typeof(EquipmentPowerNoticePatch), adapter);
            if (adapter == nameof(Unequip) || adapter == nameof(EquipFailure))
                code.Insert(site, CodeInstruction.LoadArgument(0).MoveLabelsFrom(code[site]));
            if (adapter is nameof(CellLocked) or nameof(CellSlag))
                code.Insert(site, CodeInstruction.LoadArgument(1).MoveLabelsFrom(code[site]));
            return code;
        }
    }

    [HarmonyPatch(typeof(BasicCookingEffect_XP), nameof(BasicCookingEffect_XP.ApplyEffect))]
    internal static class ExperienceMealNoticePatch
    {
        private const string DefaultPreface = "You eat the meal. It's tastier than usual.";

        private static string Notice(string fed, string effects)
        {
            if (!QuestText.IsChinese)
                return string.Concat(fed, effects);
            string preface = fed == DefaultPreface
                ? ClassicInterfaceText.Find("BasicCookingEffect WellFedMessage", DefaultPreface) ?? fed
                : fed;
            return CharacterSheetText.Frame("QudL10n.RightPanelLog.LOC-001847", "Gained", ("fed", preface))
                ?? string.Concat(fed, effects);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            int label = code.FindIndex(op => op.LoadsConstant("\n\n{{W|+5% XP gained for the rest of the day}}"));
            if (label >= 0 && code[label + 1].Calls(concat))
                code[label + 1].operand = AccessTools.DeclaredMethod(typeof(ExperienceMealNoticePatch), nameof(Notice));
            return code;
        }
    }

    [HarmonyPatch]
    internal static class SavedDeviceRulePatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => new[] {
            typeof(FollowersGetTeleport), typeof(GreaseBoots), typeof(IntPropertyChanger), typeof(TemperatureAdjuster),
            typeof(Toolbox), typeof(LatchesOn), typeof(SapChargeOnHit),
        }.Select(type => AccessTools.DeclaredMethod(type, nameof(IPart.HandleEvent), new[] { typeof(GetShortDescriptionEvent) }));

        private static string Translate(string original, string scope) => ClassicInterfaceText.Find(scope, original) ?? original;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var field = AccessTools.DeclaredField(original.DeclaringType, "BehaviorDescription");
            int load = code.FindLastIndex(op => op.LoadsField(field));
            if (load >= 0 && code.Skip(load + 1).Any(op => op.operand is MethodInfo method
                && method.DeclaringType == typeof(XRL.Extensions) && method.Name == nameof(XRL.Extensions.AppendRules)))
                code.InsertRange(load + 1, new[] {
                    new CodeInstruction(OpCodes.Ldstr, "QudL10n.ItemEquipment.Device.SavedRules." + original.DeclaringType.Name),
                    CodeInstruction.Call(typeof(SavedDeviceRulePatch), nameof(Translate)),
                });
            return code;
        }
    }

    [HarmonyPatch(typeof(BroadcastPowerReceiver), nameof(BroadcastPowerReceiver.HandleEvent), new[] { typeof(GetShortDescriptionEvent) })]
    internal static class BroadcastReceiverDescriptionPatch
    {
        private const string RulesPrefix = "\n{{rules|";
        private const string ReceiverStart = RulesPrefix + "This object has a broadcast power receiver that can pick up electrical charge";
        private const string ReceiverEnd = " from a nearby broadcast power transmitter.";
        private const string OcclusionStart = "\n{{rules|Satellite broadcast power is currently occluded by {{R|";
        private const string Scope = "QudL10n.ItemEquipment.Device.Satellite";

        private static TextBuilder AppendReceiver(TextBuilder builder, string start, string satellite, string end)
        {
            if (QuestText.IsChinese && ClassicInterfaceText.Find("QudL10n.LOC-008075", start[RulesPrefix.Length..] + satellite + end) is string text)
                return builder.Append(RulesPrefix).Append(text);
            return builder.Append(start).Append(satellite).Append(end);
        }

        private static string Occlusion(string start, string reason, string end)
        {
            if (!QuestText.IsChinese)
                return string.Concat(start, reason, end);
            if (string.IsNullOrEmpty(reason))
                return ClassicInterfaceText.Find(Scope, "OccludedUnknown") ?? string.Concat(start, reason, end);
            return CharacterSheetText.Frame(Scope, "Occluded", ("reason", ClassicInterfaceText.Find(Scope + ".Reason", reason) ?? reason))
                ?? string.Concat(start, reason, end);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var append = AccessTools.DeclaredMethod(typeof(TextBuilder), nameof(TextBuilder.Append), new[] { typeof(string) });
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            int start = code.FindIndex(op => op.LoadsConstant(ReceiverStart));
            int end = code.FindIndex(op => op.LoadsConstant(ReceiverEnd));
            if (start >= 0 && end > start + 2 && code[start + 1].Calls(append) && code[end - 1].Calls(append) && code[end + 1].Calls(append))
            {
                foreach (int intermediate in new[] { start + 1, end - 1 })
                {
                    code[intermediate].opcode = OpCodes.Nop;
                    code[intermediate].operand = null;
                }
                code[end + 1].opcode = OpCodes.Call;
                code[end + 1].operand = AccessTools.DeclaredMethod(typeof(BroadcastReceiverDescriptionPatch), nameof(AppendReceiver));
            }
            int occluded = code.FindIndex(op => op.LoadsConstant(OcclusionStart));
            if (occluded >= 0 && code[occluded + 3].Calls(concat))
                code[occluded + 3].operand = AccessTools.DeclaredMethod(typeof(BroadcastReceiverDescriptionPatch), nameof(Occlusion));
            return code;
        }
    }

    [HarmonyPatch(typeof(SapChargeOnHit), nameof(SapChargeOnHit.CheckApply))]
    internal static class ChargeSapMessagePatch
    {
        private const string Scope = "QudL10n.RightPanelLog.SapCharge";

        private static string Render(string original, string raw, SapChargeOnHit part, GameObject victim, bool drainedVictim,
            Dictionary<string, int> counts, Dictionary<string, GameObject> examples)
        {
            string template = ClassicInterfaceText.Find(Scope, raw);
            if (template == null || counts == null)
                return original;
            string target = NativeParameterReplacers.StripRoundMarks(CombatNoticeText.Actor(victim));
            var worn = counts.Select(row => {
                string name = NativeParameterReplacers.StripRoundMarks(examples[row.Key].GetDisplayName(Single: true, Short: true, WithoutTitles: true));
                return row.Value == 1 ? name : row.Value + "件" + name;
            });
            string items = counts.Count == 0 ? "" : target + "身上的" + string.Join("、", worn);
            string origin = drainedVictim ? target + (items.Length == 0 ? "" : "和" + items) : items;
            var builder = template.StartReplace().SetArgument("origin", origin, Silent: true);
            if (raw.Contains("%w", StringComparison.Ordinal))
            {
                var receiver = part.ParentObject;
                string name = receiver.IsPlayer() ? "你" : CreatureNoticeText.VisibleName(receiver, shortName: true);
                if (!receiver.IsPlayer() && receiver.Equipped is GameObject holder && !receiver.HasProperName)
                    name = CombatNoticeText.Actor(holder) + "的" + name;
                builder.SetArgument("recipient", NativeParameterReplacers.StripRoundMarks(name), Silent: true);
            }
            return builder.ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator, MethodBase original)
        {
            var code = instructions.ToList();
            var stock = FixedNoticePatch.StockOffsets(code);
            int chosen = Array.IndexOf(stock, 0x0279);
            int emit = Array.IndexOf(stock, 0x07C1);
            var stored = AccessTools.DeclaredField(typeof(SapChargeOnHit), nameof(SapChargeOnHit.ChargeStoredMessage));
            var output = AccessTools.DeclaredMethod(typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.AddPlayerMessage),
                new[] { typeof(string), typeof(string), typeof(bool) });
            if (chosen < 1 || emit < 3 || !code[chosen - 1].LoadsField(stored) || !code[chosen].IsStloc() || code[chosen].LocalIndex() != 18
                || !code[emit].Calls(output) || !code[emit - 3].IsLdloc() || code[emit - 3].LocalIndex() != 18
                || original.GetMethodBody().LocalVariables[19].LocalType != typeof(Dictionary<string, int>)
                || original.GetMethodBody().LocalVariables[20].LocalType != typeof(Dictionary<string, GameObject>))
                return code;
            var raw = generator.DeclareLocal(typeof(string));
            code.InsertRange(emit - 2, new[] {
                new CodeInstruction(OpCodes.Ldloc, raw), CodeInstruction.LoadArgument(0), CodeInstruction.LoadLocal(1),
                CodeInstruction.LoadLocal(17), CodeInstruction.LoadLocal(19), CodeInstruction.LoadLocal(20),
                CodeInstruction.Call(typeof(ChargeSapMessagePatch), nameof(Render)),
            });
            code.InsertRange(chosen, new[] { new CodeInstruction(OpCodes.Dup).MoveLabelsFrom(code[chosen]), new CodeInstruction(OpCodes.Stloc, raw) });
            return code;
        }
    }

    [HarmonyPatch(typeof(EnergyStorage), nameof(EnergyStorage.GetChargeStatus))]
    internal static class EnergyChargeDisplayPatch
    {
        [ThreadStatic] internal static int Sorting;

        private static void Postfix(string Style, ref string __result)
        {
            // The stock cache stays in English. Apply the current language to its returned display value.
            if (Sorting != 0 || Style is "amount" or "percentage" or "roughpercentage" || !QuestText.IsChinese || __result == null || __result.Length < 7
                || __result[3] != '|' || !__result.StartsWith("{{", StringComparison.Ordinal)
                || !__result.EndsWith("}}", StringComparison.Ordinal))
                return;
            string label = ClassicInterfaceText.Find("Energy Charge Status " + Style, __result[4..^2]);
            if (label != null)
                __result = __result[..4] + NativeParameterReplacers.StripRoundMarks(label) + "}}" + CombatNoticeText.Mark;
        }
    }

    [HarmonyPatch]
    internal static class EnergyChargeTagPatch
    {
        internal const string Scope = "QudL10n.ItemEquipment.Device.ChargeTag";

        private static IEnumerable<MethodBase> TargetMethods()
            => new[] { typeof(Capacitor), typeof(Circuitry), typeof(Clockwork), typeof(EnergyCell), typeof(Flywheel), typeof(IntegratedPowerSystems) }
                .Select(part => AccessTools.DeclaredMethod(part, nameof(IPart.HandleEvent), new[] { typeof(GetDisplayNameEvent) }));

        private static void Prefix(GetDisplayNameEvent E, out bool __state)
        {
            __state = E.ForSort;
            if (__state)
                EnergyChargeDisplayPatch.Sorting++;
        }

        private static void Finalizer(bool __state)
        {
            if (__state)
                EnergyChargeDisplayPatch.Sorting--;
        }

        private static void AddTag(GetDisplayNameEvent display, string original, int order, string component, string status)
        {
            if (!display.ForSort && QuestText.IsChinese)
            {
                string name = ClassicInterfaceText.Find(Scope, component) ?? component;
                original = (component == null ? CharacterSheetText.Frame(Scope, "StatusOnly", ("status", status))
                    : CharacterSheetText.Frame(Scope, "ComponentStatus", ("component", name), ("status", status))) ?? original;
            }
            display.AddTag(original, order);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var add = AccessTools.DeclaredMethod(typeof(GetDisplayNameEvent), nameof(GetDisplayNameEvent.AddTag));
            int site = code.FindIndex(op => op.Calls(add));
            int status = code.FindIndex(op => op.operand is MethodInfo method && method.Name == nameof(EnergyCell.ChargeStatus)
                && method.ReturnType == typeof(string) && method.GetParameters().Length == 0);
            if (site < 0 || code.FindLastIndex(op => op.Calls(add)) != site || status < 0 || !code[status + 1].IsStloc())
                return code;
            var loadStatus = CodeInstruction.LoadLocal(code[status + 1].LocalIndex());
            var description = AccessTools.DeclaredField(original.DeclaringType, "Description");
            var arguments = description == null ? new[] { new CodeInstruction(OpCodes.Ldnull), loadStatus }
                : new[] { CodeInstruction.LoadArgument(0), new CodeInstruction(OpCodes.Ldfld, description), loadStatus };
            arguments[0].MoveLabelsFrom(code[site]);
            code[site].opcode = OpCodes.Call;
            code[site].operand = AccessTools.DeclaredMethod(typeof(EnergyChargeTagPatch), nameof(AddTag));
            code.InsertRange(site, arguments);
            return code;
        }
    }

    [HarmonyPatch(typeof(IPowerTransmission), nameof(IPowerTransmission.GetBehaviorDescription))]
    internal static class PowerTransmissionDescriptionPatch
    {
        private const string Scope = "QudL10n.ItemEquipment.Device.Transmission";

        private static string Name(string category, string source)
            => ClassicInterfaceText.Find(Scope + "." + category, source) ?? source;

        private static bool Prefix(IPowerTransmission __instance, ref string __result)
        {
            if (!QuestText.IsChinese)
                return true;
            var part = __instance;
            string kind = part.IsConduit ? "Conduit" : part.IsProducer ? "Producer" : part.IsConsumer ? "Consumer" : "Relay";
            string template = ClassicInterfaceText.Find(Scope, kind);
            if (template == null)
                return true;
            string medium = part.GetPowerTransmissionType() + " " + part.Substance;
            string assembly = ClassicInterfaceText.Find("QudL10n Power Readout Assembly", part.Assembly) ?? part.Assembly;
            __result = template.StartReplace().SetArgument("assembly", NativeParameterReplacers.StripRoundMarks(assembly), Silent: true)
                .SetArgument("medium", NativeParameterReplacers.StripRoundMarks(Name("Medium", medium)), Silent: true)
                .SetArgument("activity", NativeParameterReplacers.StripRoundMarks(Name("Activity", part.Activity)), Silent: true)
                .SetArgument("constituent", NativeParameterReplacers.StripRoundMarks(Name("Constituent", part.Constituent)), Silent: true).ToString();
            return false;
        }
    }

    [HarmonyPatch(typeof(IPowerTransmission), nameof(IPowerTransmission.HandleEvent), new[] { typeof(GetShortDescriptionEvent) })]
    internal static class PowerReadoutArchivePatch
    {
        private const string Lead = "\n{{rules|";
        private static readonly (int Start, int Value, int End, string Anchor, string Key)[] Lines =
        {
            (0x009A, 0x00B0, 0x00E4, "Power available: ", Lead + "Power available: =value= =unit="),
            (0x010C, 0x0137, 0x016B, " production: ", Lead + "Total =assembly= production: =value= =unit="),
            (0x0193, 0x01BE, 0x01F2, " availability: ", Lead + "Total =assembly= availability: =value= =unit="),
            (0x021A, 0x0245, 0x0279, " draw: ", Lead + "Total =assembly= draw: =value= =unit="),
            (0x02A6, 0x02D1, 0x0305, " capacity: ", Lead + "Local =assembly= capacity: =value= =unit="),
        };

        private static bool Append(IPowerTransmission part, GetShortDescriptionEvent description, string value, int index)
        {
            string template = ClassicInterfaceText.Find("QudL10n.LOC-008082", Lines[index].Key);
            if (template == null)
                return false;

            string rawUnit = value == "1" ? part.Unit : Grammar.Pluralize(part.Unit);
            string unit = ClassicInterfaceText.Compact("QudL10n Power Readout Unit", rawUnit);
            string assembly = ClassicInterfaceText.Compact("QudL10n Power Readout Assembly", part.Assembly);
            description.Postfix.Append(template.StartReplace().SetArgument("value", value, Silent: true)
                .SetArgument("unit", unit, Silent: true).SetArgument("assembly", assembly, Silent: true).ToString());
            return true;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            var offsets = FixedNoticePatch.StockOffsets(code);
            var postfix = AccessTools.Field(typeof(IShortDescriptionEvent), nameof(IShortDescriptionEvent.Postfix));
            var sites = Lines.Select(line => (Start: Array.IndexOf(offsets, line.Start),
                Value: Array.IndexOf(offsets, line.Value), End: Array.IndexOf(offsets, line.End), line.Anchor)).ToArray();
            if (sites.Any(site => site.Start < 0 || site.Value < site.Start + 2 || site.End <= site.Value || site.End + 1 >= code.Count
                || !code[site.Start].IsLdarg(1) || !code[site.Start + 1].LoadsField(postfix)
                || !code[site.Value - 2].LoadsConstant(site.Anchor) || !code[site.Value].IsLdloc()
                || code[site.End].opcode != OpCodes.Pop || code[site.Start].blocks.Count != 0 || code[site.End + 1].blocks.Count != 0))
                return code;

            for (int index = sites.Length - 1; index >= 0; index--)
            {
                var site = sites[index];
                var after = generator.DefineLabel();
                code[site.End + 1].labels.Add(after);
                code.InsertRange(site.Start, new[] {
                    new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(code[site.Start]),
                    new CodeInstruction(OpCodes.Ldarg_1),
                    new CodeInstruction(code[site.Value].opcode, code[site.Value].operand),
                    new CodeInstruction(OpCodes.Ldc_I4, index),
                    CodeInstruction.Call(typeof(PowerReadoutArchivePatch), nameof(Append)),
                    new CodeInstruction(OpCodes.Brtrue, after),
                });
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(Effect), nameof(Effect.GetStateDescription))]
    internal static class StuckStatePatch
    {
        private static void Postfix(Effect __instance, ref string __result)
        {
            if (__instance is not Stuck || !QuestText.IsChinese)
                return;
            string display = AbilityStatusText.LocalizeEffectName(__instance, __result);
            if (display != __result)
                __result = NativeParameterReplacers.StripRoundMarks(display);
        }
    }

    [HarmonyPatch]
    internal static class StuckOutputPatch
    {
        private const string Block = "QudL10n.RightPanelLog.Stuck";
        private const string ParticleScope = "QudL10n.LOC-002380";
        private const string Generic = "QudL10n.LOC-014641";

        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Stuck), nameof(Stuck.HandleEvent), new[] { typeof(GetDisplayNameEvent) });
            yield return AccessTools.Method(typeof(Stuck), nameof(Stuck.HandleEvent), new[] { typeof(CanChangeMovementModeEvent) });
            yield return AccessTools.Method(typeof(Stuck), nameof(Stuck.FireEvent), new[] { typeof(Event) });
            yield return AccessTools.Method(typeof(Stuck), nameof(Stuck.Apply), new[] { typeof(GameObject) });
        }

        private static string NameTag(string prefix, string state, string suffix, Stuck effect)
        {
            string display = AbilityStatusText.LocalizeEffectName(effect, state);
            return display == state ? string.Concat(prefix, state, suffix)
                : string.Concat(prefix, NativeParameterReplacers.StripRoundMarks(display), suffix, CombatNoticeText.Mark);
        }

        private static string FailedMove(string prefix, string adjective, string suffix)
        {
            if (!QuestText.IsChinese)
                return string.Concat(prefix, adjective, suffix);
            string state = NativeParameterReplacers.RestraintAdjective(adjective);
            string key = state == "被困" ? "Stuck" : state == "被抓住" ? "Grabbed" : null;
            if (key != null && Strings.TryGetString(Block, key, out string fixedText))
                return fixedText;
            const string raw = "You are =adjective=!";
            return Strings.TryGetString(Generic, raw, out string frame)
                ? frame.StartReplace().SetArgument("adjective", state).ToString()
                : string.Concat(prefix, adjective, suffix);
        }

        private static string Particle(string prefix, string adjective, string suffix)
        {
            if (!QuestText.IsChinese)
                return string.Concat(prefix, adjective, suffix);
            string state = NativeParameterReplacers.RestraintAdjective(adjective);
            string key = state == "被困" ? "*stuck*" : state == "被抓住" ? "*grabbed*" : null;
            if (key != null)
                return ClassicInterfaceText.Find(ParticleScope, key) ?? string.Concat(prefix, adjective, suffix);
            return CharacterSheetText.Frame(ParticleScope, "*=adjective=*", ("adjective", adjective))
                ?? string.Concat(prefix, adjective, suffix);
        }

        private static string ApplyState(string state, Stuck effect)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(state) || state is "stuck" or "grabbed"
                || (effect.Adjective, effect.Preposition) is ("stuck", "in") or ("grabbed", "by"))
                return state;
            return NativeParameterReplacers.StripRoundMarks(AbilityStatusText.LocalizeEffectName(effect, state));
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var argument = original.GetParameters()[0].ParameterType;
            bool tag = argument == typeof(GetDisplayNameEvent);
            bool apply = original.Name == nameof(Stuck.Apply);
            string prefix = tag ? "[{{B|" : apply ? "*" : "You are ";
            string suffix = tag ? "}}]" : apply ? "*" : "!";
            var field = tag ? AccessTools.Field(typeof(Effect), nameof(Effect.DisplayName)) : AccessTools.Field(typeof(Stuck), nameof(Stuck.Adjective));
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var matches = Enumerable.Range(4, Math.Max(0, code.Count - 4)).Where(i => code[i].Calls(concat)
                && code[i - 4].LoadsConstant(prefix) && code[i - 3].IsLdarg(0) && code[i - 2].LoadsField(field)
                && code[i - 1].LoadsConstant(suffix) && PlaceNameGenerationPatch.Unlabelled(code[i])).ToArray();
            if (matches.Length != (original.Name == nameof(Stuck.FireEvent) ? 2 : 1))
                return code;
            var replacement = AccessTools.Method(typeof(StuckOutputPatch), tag ? nameof(NameTag) : apply ? nameof(Particle) : nameof(FailedMove));
            foreach (int index in matches.Reverse())
            {
                code[index].operand = replacement;
                if (tag)
                    code.Insert(index, new CodeInstruction(OpCodes.Ldarg_0));
            }
            if (apply)
            {
                var displayName = AccessTools.Field(typeof(Effect), nameof(Effect.DisplayName));
                int state = code.FindIndex(op => op.LoadsField(displayName));
                if (state >= 3 && state + 1 < code.Count && code[state - 3].IsLdarg(0)
                    && code[state - 2].LoadsConstant("are") && code[state - 1].IsLdarg(0) && code[state + 1].LoadsConstant("!"))
                    code.InsertRange(state + 1, new[] { CodeInstruction.LoadArgument(0),
                        CodeInstruction.Call(typeof(StuckOutputPatch), nameof(ApplyState)) });
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(GetCompanionStatusEvent), nameof(GetCompanionStatusEvent.GetFor))]
    internal static class CompanionStatusDisplayPatch
    {
        private const string Scope = "QudL10n.Character.CompanionStatus";
        private static readonly Regex Distance = new(@"\A([0-9]+) squares? away\z", RegexOptions.CultureInvariant);
        private static readonly Func<string, StringMap<string>> ContextStrings =
            AccessTools.MethodDelegate<Func<string, StringMap<string>>>(AccessTools.Method(typeof(StringsLoader), "ContextStrings"));

        private static bool Read(string key, out string text)
            => ContextStrings(Scope).TryGetValue(key, out text) && !string.IsNullOrEmpty(text);

        private static string Single(string original)
        {
            if (!QuestText.IsChinese || string.IsNullOrEmpty(original))
                return original;
            if (original is not ("Distance" or "List") && Read(original, out string text))
                return text;
            var range = Distance.Match(original);
            return range.Success && Read("Distance", out string frame)
                ? frame.StartReplace().SetArgument("distance", range.Groups[1].Value).ToString()
                : original;
        }

        private static string Multiple(ReplaceBuilder builder)
        {
            if (!QuestText.IsChinese || !Read("List", out string frame)
                || !((ReplaceBuilder.Core)builder).TryGetArgument("status", out object value) || value is not IReadOnlyList<string> sorted)
                return builder.ToString();
            var translated = sorted.Select(Single).ToArray();
            bool hasReviewedStatus = false;
            for (int i = 0; i < translated.Length; i++)
            {
                if (translated[i] == sorted[i])
                    continue;
                hasReviewedStatus = true;
                translated[i] = NativeParameterReplacers.StripRoundMarks(translated[i]);
            }
            if (!hasReviewedStatus)
                frame = NativeParameterReplacers.StripRoundMarks(frame);
            string items = string.Join("、", translated);
            return frame.StartReplace().SetArgument("items", items, Silent: true).ToString();
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var current = AccessTools.PropertyGetter(typeof(Dictionary<string, int>.KeyCollection.Enumerator), "Current");
            var render = AccessTools.Method(typeof(object), nameof(ToString), Type.EmptyTypes);
            int single = code.FindIndex(instruction => instruction.Calls(current));
            int frame = code.FindIndex(instruction => instruction.LoadsConstant("GetCompanionStatusEvent - Join multiple status"));
            int multiple = code.FindIndex(frame + 1, instruction => instruction.Calls(render));
            if (single < 0 || frame <= single || multiple < 0 || single + 1 >= code.Count
                || !PlaceNameGenerationPatch.Unlabelled(code[single + 1]) || !PlaceNameGenerationPatch.Unlabelled(code[multiple]))
                return code;
            code[multiple].opcode = OpCodes.Call;
            code[multiple].operand = AccessTools.Method(typeof(CompanionStatusDisplayPatch), nameof(Multiple));
            code.Insert(single + 1, CodeInstruction.Call(typeof(CompanionStatusDisplayPatch), nameof(Single)));
            return code;
        }
    }
}
