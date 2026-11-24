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
    using XRL.World;
    using XRL.World.Text;
    using Strings = XRL.Language.Strings;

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
}
