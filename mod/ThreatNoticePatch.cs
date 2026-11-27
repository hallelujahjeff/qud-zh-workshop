namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using System.Runtime.CompilerServices;
    using ConsoleLib.Console;
    using HarmonyLib;
    using XRL;
    using XRL.Language;
    using Directions = XRL.Rules.Directions;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Capabilities;
    using XRL.World.Parts;
    using XRL.World.Parts.Mutation;
    using XRL.World.Text;

    [HarmonyPatch]
    internal static class NightVisionNoticePatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
            => new[] { typeof(XRL.World.Parts.NightVision), typeof(NightSightInterpolators) }
                .Select(type => AccessTools.DeclaredMethod(type, "HandleEvent", new[] { typeof(EarlyBeforeBeginTakeActionEvent) }));

        private static void Interrupt(string original, Cell cell, GameObject target, bool threat, IPart part)
        {
            string display = QuestText.IsChinese
                ? CharacterSheetText.Frame("QudL10n.RightPanelLog.NightVisionInterrupted", "StoppedWorking",
                    ("device", CreatureNoticeText.VisibleName(part.ParentObject, shortName: true)))
                : null;
            MovementNoticePatch.InterruptMarked(original, cell, target, threat, display);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var original = AccessTools.Method(typeof(AutoAct), nameof(AutoAct.Interrupt),
                new[] { typeof(string), typeof(Cell), typeof(GameObject), typeof(bool) });
            var sites = Enumerable.Range(5, code.Count - 5).Where(i => code[i].Calls(original)
                && code[i - 5].LoadsConstant(" stopped working") && PlaceNameGenerationPatch.Unlabelled(code[i])).ToArray();
            if (sites.Length == 1)
            {
                code[sites[0]].operand = AccessTools.DeclaredMethod(typeof(NightVisionNoticePatch), nameof(Interrupt));
                code.Insert(sites[0], new CodeInstruction(OpCodes.Ldarg_0));
            }
            return code;
        }
    }

    internal static class ThreatNoticeText
    {
        private const string Scope = "HallelujahJeff.QudZh.Threat";
        internal const string DirectRaw = "something is shooting at you";
        internal const string BeamRaw = "you see a decarbonizer targeting beam";
        internal const string BeamPathRaw = "you are in the path of a decarbonizer's molecular cannon";
        internal const string NearbyRaw = "something is shooting at you or ";
        internal const string PerceivedRaw = " something shooting at ";

        [ThreadStatic] private static string originalCause;
        [ThreadStatic] private static string displayCause;
        private static readonly ConditionalWeakTable<string, string> DeferredCauses = new();

        internal static string DisplayCause(string original)
        {
            if (ReferenceEquals(original, originalCause) && displayCause != null)
                return displayCause;
            return QuestText.IsChinese && original != null && DeferredCauses.TryGetValue(original, out string deferred)
                ? deferred : original;
        }

        internal static void RememberDisplayCause(string original, string localized)
            => DeferredCauses.GetValue(original, _ => localized);

        internal static void Interrupt(string because, Cell cell, GameObject target, bool threat, string route)
        {
            string localized = null;
            if (LanguageLoader.ActiveLanguage == "zh")
            {
                string kind = Classify(route, because);
                if (kind == "Direct" || kind == "Beam")
                    localized = Render(kind, null, null);
                else if (kind == "BeamPath")
                    localized = ClassicInterfaceText.Compact(
                        "QudL10n.XRL.World.Parts.Mutation.Decarbonizer.AlertBeamCells.Because.LOC-014354", because);
                else if (kind != null && target != null)
                {
                    string direction = kind == "Heard" ? The.Player?.GetDirectionToward(target) : null;
                    string name = target.IsPlayer() ? "你" : target.GetDisplayName(WithoutTitles: true, Short: true, Reference: true);
                    localized = Render(kind, name, direction);
                }
            }
            InterruptWithDisplay(because, cell, target, threat, localized);
        }

        internal static void InterruptWithDisplay(string because, Cell cell, GameObject target, bool threat, string localized)
        {
            if (localized == null)
            {
                AutoAct.Interrupt(because, cell, target, threat);
                return;
            }

            string previousOriginal = originalCause;
            string previousDisplay = displayCause;
            originalCause = because;
            displayCause = localized;
            try
            {
                AutoAct.Interrupt(because, cell, target, threat);
            }
            finally
            {
                originalCause = previousOriginal;
                displayCause = previousDisplay;
            }
        }

        internal static string Classify(string route, string because)
        {
            if (because == null)
                return null;
            switch (route)
            {
                case "Direct": return because == DirectRaw ? route : null;
                case "Beam": return because == BeamRaw ? route : null;
                case "BeamPath": return because == BeamPathRaw ? route : null;
                case "Nearby": return because.StartsWith(NearbyRaw, StringComparison.Ordinal) ? route : null;
                case "Perceived":
                    if (because.StartsWith("you see" + PerceivedRaw, StringComparison.Ordinal))
                        return "Seen";
                    if (because.StartsWith("you hear" + PerceivedRaw, StringComparison.Ordinal))
                        return "Heard";
                    return null;
                default:
                    return null;
            }
        }

        internal static string Render(string kind, string target, string direction)
        {
            string place = kind == "Heard" ? Place(direction) : null;
            string key = place == null ? kind : "HeardDirection";
            if (!Strings.TryGetString(Scope, Scope + ":" + key, out string template) || string.IsNullOrEmpty(template))
                return null;
            if (kind == "Direct" || kind == "Beam")
                return template;
            if (string.IsNullOrEmpty(target))
                return null;
            return template.StartReplace().SetArgument("target", target, Silent: true)
                .SetArgument("direction", place, Silent: true).ToString();
        }

        internal static string Place(string direction)
        {
            switch (direction?.ToUpperInvariant())
            {
                case "N": case "NE": case "E": case "SE": case "S": case "SW": case "W": case "NW":
                    return Directions.GetDirectionShortDescription(direction) + "边";
                case "U": case "<": case "D": case ">":
                    return Directions.GetDirectionShortDescription(direction) + "方";
                default:
                    return null;
            }
        }
    }

    [HarmonyPatch]
    internal static class ThreatNoticePatch
    {
        private static readonly MethodInfo StockInterrupt = AccessTools.Method(typeof(AutoAct), nameof(AutoAct.Interrupt),
            new[] { typeof(string), typeof(Cell), typeof(GameObject), typeof(bool) });
        private static readonly MethodInfo LocalInterrupt = AccessTools.Method(typeof(ThreatNoticeText), nameof(ThreatNoticeText.Interrupt));
        private static readonly MethodBase Missile = AccessTools.Method(typeof(MissileWeapon), nameof(MissileWeapon.FireEvent),
            new[] { typeof(Event) });
        private static readonly MethodBase Beam = AccessTools.Method(typeof(Decarbonizer), nameof(Decarbonizer.OnPaint),
            new[] { typeof(ScreenBuffer) });
        private static readonly MethodBase BeamPath = AccessTools.DeclaredMethod(typeof(Decarbonizer), "AlertBeamCells");

        private static readonly (int Offset, string Route, string Anchor)[] GunfireSites =
        {
            (0x0A1F, "Direct", ThreatNoticeText.DirectRaw),
            (0x2006, "Perceived", ThreatNoticeText.PerceivedRaw),
            (0x2063, "Nearby", ThreatNoticeText.NearbyRaw),
            (0x2892, null, null), // Silent interruption when the missile path crosses the player.
        };
        private static readonly (int Offset, string Route, string Anchor)[] BeamSites =
        {
            (0x021B, "Beam", ThreatNoticeText.BeamRaw),
        };

        private static readonly (int Offset, string Route, string Anchor)[] BeamPathSites =
        {
            (0x0058, "BeamPath", ThreatNoticeText.BeamPathRaw),
        };

        private static IEnumerable<MethodBase> TargetMethods() => new[] { Missile, Beam, BeamPath };

        private static int[] CallSites(List<CodeInstruction> code,
            (int Offset, string Route, string Anchor)[] rules)
        {
            var calls = Enumerable.Range(0, code.Count).Where(i => code[i].Calls(StockInterrupt)).ToArray();
            if (calls.Length != rules.Length)
                return null;
            int previous = 0;
            for (int j = 0; j < calls.Length; j++)
            {
                int call = calls[j];
                if (code[call].labels.Count != 0 || code[call].blocks.Count != 0
                    || (rules[j].Anchor != null && code.Skip(previous).Take(call - previous).Count(instruction =>
                        instruction.opcode == OpCodes.Ldstr && Equals(instruction.operand, rules[j].Anchor)) != 1))
                    return null;
                previous = call + 1;
            }
            return calls;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var rules = original == Missile ? GunfireSites : original == BeamPath ? BeamPathSites : BeamSites;
            var code = new List<CodeInstruction>(instructions);
            var stock = PatchProcessor.GetOriginalInstructions(original);
            var stockCalls = CallSites(stock, rules);
            if (stockCalls == null)
                return code;

            var offsets = FixedNoticePatch.StockOffsets(stock);
            if (!stockCalls.Select(index => offsets[index]).SequenceEqual(rules.Select(rule => rule.Offset)))
                return code;

            var calls = CallSites(code, rules);
            if (calls == null)
                return code;

            // All original arguments have already been evaluated. Add a display route before the same-signature adapter.
            for (int j = calls.Length - 1; j >= 0; j--)
            {
                if (rules[j].Route == null)
                    continue;
                int call = calls[j];
                code[call].operand = LocalInterrupt;
                code.Insert(call, new CodeInstruction(OpCodes.Ldstr, rules[j].Route));
            }
            return code;
        }
    }

    [HarmonyPatch]
    internal static class LineThreatDisplayPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.DeclaredMethod(typeof(IDelayedLineMutation), nameof(IDelayedLineMutation.AlertTargetLine));
            yield return AccessTools.DeclaredMethod(typeof(IrisdualBeam), nameof(IrisdualBeam.AlertTargetLine));
        }

        internal static string Cause(IPart source, string projectile)
        {
            if (!QuestText.IsChinese)
                return null;
            bool iris = source is IrisdualBeam;
            string beam = iris ? ClassicInterfaceText.Compact("Irisdual Beam Display Name", projectile)
                : NativeParameterReplacers.StripRoundMarks(projectile);
            return CharacterSheetText.Frame(CreatureNoticeText.Prefix + (iris ? "LOC-014357" : "LOC-014356"), "InPath",
                ("actor", CreatureNoticeText.VisibleName(source.ParentObject, shortName: true)), ("beam", beam));
        }

        private static void Interrupt(string raw, Cell cell, GameObject target, bool threat, IPart source, string projectile)
            => MovementNoticePatch.InterruptMarked(raw, cell, target, threat, Cause(source, projectile));

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator, MethodBase original)
        {
            var code = instructions.ToList();
            var sink = AccessTools.DeclaredMethod(typeof(AutoAct), nameof(AutoAct.Interrupt),
                new[] { typeof(string), typeof(Cell), typeof(GameObject), typeof(bool) });
            var concat = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var possessive = AccessTools.DeclaredMethod(typeof(GameObject), nameof(GameObject.poss), new[] { typeof(string), typeof(bool) });
            var name = AccessTools.PropertyGetter(typeof(GameObject), nameof(GameObject.DisplayNameOnlyStripped));
            int alert = code.FindIndex(op => op.Calls(sink));
            int join = alert > 0 ? code.FindLastIndex(alert - 1, Math.Min(8, alert), op => op.Calls(concat)) : -1;
            bool iris = original.DeclaringType == typeof(IrisdualBeam);
            if (join < 3 || !code[join - 1].Calls(possessive) || !PlaceNameGenerationPatch.Unlabelled(code[join - 2])
                || !PlaceNameGenerationPatch.Unlabelled(code[alert])
                || !(iris ? code[join - 3].LoadsConstant("irisdual beam") : code[join - 3].Calls(name)))
                return code;

            var projectile = generator.DeclareLocal(typeof(string));
            code[alert].operand = AccessTools.DeclaredMethod(typeof(LineThreatDisplayPatch), nameof(Interrupt));
            code.InsertRange(alert, new[] { CodeInstruction.LoadArgument(0), new CodeInstruction(OpCodes.Ldloc, projectile) });
            code.InsertRange(join - 2, new[] { new CodeInstruction(OpCodes.Dup), new CodeInstruction(OpCodes.Stloc, projectile) });
            return code;
        }
    }

    [HarmonyPatch(typeof(MagneticPulse), nameof(MagneticPulse.EmitMagneticPulse))]
    internal static class MagneticPulseNoticePatch
    {
        private static readonly (int Prepare, int Output, string Key)[] Sites =
        {
            (0x46A, 0x46A, "Cause"),
            (0x4AC, 0x4B7, "Ripped"),
            (0x5D7, 0x5D7, "CompanionCause"),
            (0x69C, 0x6A7, "CompanionRipped"),
            (0x846, 0x848, "VisiblePull"),
            (0x88C, 0x88E, "HiddenPull"),
        };

        internal static string Render(string raw, GameObject item, GameObject subject, string key)
        {
            if (!CreatureNoticeText.TryText(key, "MagneticPulse", out string template))
                return raw;
            var builder = template.StartReplace()
                .SetArgument("item", CreatureNoticeText.VisibleName(item, shortName: true));
            if (key == "VisiblePull")
                builder.SetArgument("source", CreatureNoticeText.VisibleActor(subject));
            if (key is "CompanionCause" or "CompanionRipped")
                builder.SetArgument("companion", NativeParameterReplacers.StripRoundMarks(subject.GetDisplayName(
                    Visible: true, Short: true, IncludeImplantPrefix: true)));
            return builder.ToString();
        }

        private static void Interrupt(string raw, Cell cell, GameObject threat, bool isThreat, GameObject item, GameObject companion)
        {
            string display = Render(null, item, companion, companion == null ? "Cause" : "CompanionCause");
            MovementNoticePatch.InterruptMarked(raw, cell, threat, isThreat, display);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var offsets = FixedNoticePatch.StockOffsets(code);
            int closureRead = Array.IndexOf(offsets, 0x5C9);
            if (closureRead < 0 || code[closureRead].operand is not FieldInfo companion || companion.FieldType != typeof(GameObject)
                || companion.Name != "affectedObject")
                return code;
            var pullTarget = AccessTools.PropertyGetter(typeof(Tuple<GameObject, int>), nameof(Tuple<GameObject, int>.Item1));
            foreach (var (prepare, output, key) in Sites)
            {
                int at = Array.IndexOf(offsets, prepare);
                int sink = Array.IndexOf(offsets, output);
                if (at < 0 || sink < at || !PlaceNameGenerationPatch.Unlabelled(code[at])
                    || code[sink].operand is not MethodInfo method)
                    return code;
                var expected = key switch
                {
                    "Cause" or "CompanionCause" => (typeof(AutoAct), nameof(AutoAct.Interrupt)),
                    "Ripped" or "CompanionRipped" => (typeof(Popup), nameof(Popup.Show)),
                    _ => (typeof(IComponent<GameObject>), nameof(IComponent<GameObject>.AddPlayerMessage)),
                };
                if ((method.DeclaringType, method.Name) != expected)
                    return code;
            }
            foreach (var (prepare, output, key) in Sites.Reverse())
            {
                int at = Array.IndexOf(offsets, prepare);
                bool pull = key is "VisiblePull" or "HiddenPull";
                bool interrupt = prepare == output;
                var extra = new List<CodeInstruction> { CodeInstruction.LoadLocal(pull ? 28 : 21) };
                if (pull)
                    extra.Add(new CodeInstruction(OpCodes.Callvirt, pullTarget));
                if (key is "CompanionCause" or "CompanionRipped")
                {
                    extra.Add(CodeInstruction.LoadLocal(18));
                    extra.Add(new CodeInstruction(OpCodes.Ldfld, companion));
                }
                else
                    extra.Add(new CodeInstruction(key == "VisiblePull" ? OpCodes.Ldarg_0 : OpCodes.Ldnull));
                if (interrupt)
                    code[at].operand = AccessTools.Method(typeof(MagneticPulseNoticePatch), nameof(Interrupt));
                else
                {
                    extra.Add(new CodeInstruction(OpCodes.Ldstr, key));
                    extra.Add(CodeInstruction.Call(typeof(MagneticPulseNoticePatch), nameof(Render)));
                }
                code.InsertRange(at, extra);
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(AutoAct), nameof(AutoAct.Interrupt),
        new[] { typeof(string), typeof(Cell), typeof(GameObject), typeof(bool) })]
    internal static class ThreatCauseBindingPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            var bind = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument),
                new[] { typeof(string), typeof(object), typeof(bool) });
            var sites = Enumerable.Range(0, Math.Max(0, code.Count - 3)).Where(i =>
                code[i].opcode == OpCodes.Ldstr && Equals(code[i].operand, "because") && code[i + 1].IsLdarg(0)
                && code[i + 2].opcode == OpCodes.Ldc_I4_0 && code[i + 2].labels.Count == 0 && code[i + 2].blocks.Count == 0
                && code[i + 3].Calls(bind)).ToArray();
            if (sites.Length == 1)
                code.Insert(sites[0] + 2,
                    new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(ThreatNoticeText), nameof(ThreatNoticeText.DisplayCause))));
            return code;
        }
    }
}
