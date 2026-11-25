namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using HarmonyLib;
    using XRL.Language;
    using XRL.UI;
    using XRL.World;
    using XRL.World.Parts;
    using XRL.World.Parts.Skill;
    using XRL.World.Text;

    [HarmonyPatch]
    internal static class RepairDisplayPatch
    {
        private const string Scope = "QudL10n.RightPanelLog.Tinkering";
        private const int InventoryRepair = 0x0600C69B;
        private const int CriticalFailure = 0x0600C6A7;
        private enum Form { Literal, Triple, Sequence, Broken }

        // Stock IL offsets point to the literal, the final string producer and its display consumer.
        private static readonly (int Token, string Method, int Start, int Producer, int Sink, Form Shape, string Consumer, string Prefix, string Key)[] Sites = {
            (InventoryRepair, "HandleEvent", 0x003C, 0x003C, 0x0041, Form.Literal, "ShowFailure",
                "You're too confused to do that.", "You're too confused to do that."),
            (InventoryRepair, "HandleEvent", 0x0066, 0x00AE, 0x00B3, Form.Sequence, "ShowFailure",
                "You cannot reach ", "OutOfReach"),
            (InventoryRepair, "HandleEvent", 0x00CD, 0x0115, 0x011A, Form.Sequence, "ShowFailure",
                "You are out of phase with ", "OutOfPhase"),
            (InventoryRepair, "HandleEvent", 0x0138, 0x0138, 0x013D, Form.Literal, "ShowFailure",
                "You can't repair with hostile creatures nearby.", "You can't repair with hostile creatures nearby."),
            (InventoryRepair, "HandleEvent", 0x015D, 0x01A5, 0x01AD, Form.Sequence, nameof(Popup.ShowFail),
                "You cannot repair ", "NotUnderstood"),
            (InventoryRepair, "HandleEvent", 0x01C1, 0x01F1, 0x01F9, Form.Triple, nameof(Popup.ShowFail),
                "You cannot repair ", "CannotRepair"),
            (InventoryRepair, "HandleEvent", 0x023A, 0x028C, 0x0294, Form.Sequence, nameof(Popup.ShowFail),
                "You don't have <", "InsufficientBits"),
            (InventoryRepair, "HandleEvent", 0x02A3, 0x02F5, 0x0301, Form.Sequence, nameof(Popup.ShowYesNoCancel),
                "Do you want to spend <", "ConfirmCost"),
            (0x0600C6A3, nameof(Tinkering_Repair.RepairResultSuccess), 0x001C, 0x004B, 0x005B, Form.Triple, nameof(Popup.ShowBlock),
                "You repair ", "Repaired"),
            (0x0600C6A4, nameof(Tinkering_Repair.RepairResultExceptionalSuccess), 0x003B, 0x004B, 0x005B, Form.Triple, nameof(Popup.Show),
                "You receive tinkering bits <{{|", "Bits"),
            (0x0600C6A5, nameof(Tinkering_Repair.RepairResultPartialSuccess), 0x0008, 0x0037, 0x0047, Form.Triple, nameof(Popup.Show),
                "You make some progress repairing ", "RepairProgress"),
            (0x0600C6A6, nameof(Tinkering_Repair.RepairResultFailure), 0x0008, 0x0037, 0x0047, Form.Triple, nameof(Popup.Show),
                "You can't figure out how to fix ", "RepairFailed"),
            (CriticalFailure, nameof(Tinkering_Repair.RepairResultCriticalFailure), 0x006C, 0x007C, 0x00AC, Form.Broken, nameof(Popup.Show),
                "You think you broke ", "Broken"),
            (0x0600BD25, nameof(Tinkering_Mine.DisarmingResultSuccess), 0x0009, 0x0038, 0x0048, Form.Triple, "EmitMessage",
                "You disarm ", "Disarmed"),
            (0x0600BD26, nameof(Tinkering_Mine.DisarmingResultExceptionalSuccess), 0x0042, 0x0052, 0x0062, Form.Triple, "EmitMessage",
                "You receive tinkering bits <{{|", "Bits"),
            (0x0600BD27, nameof(Tinkering_Mine.DisarmingResultPartialSuccess), 0x0009, 0x0038, 0x0048, Form.Triple, "EmitMessage",
                "You make some progress disarming ", "DisarmProgress"),
        };

        private static IEnumerable<MethodBase> TargetMethods() => Sites.Select(site => (site.Token, site.Method, Mine: site.Consumer == "EmitMessage")).Distinct()
            .Select(site => FixedNoticePatch.FindCaller(site.Token, (site.Mine ? typeof(Tinkering_Mine) : typeof(Tinkering_Repair)).FullName + "::" + site.Method))
            .Where(method => method != null);

        private static string Read(string key) => QuestText.IsChinese
            && Strings.TryGetString(Scope, key, out string value) && !string.IsNullOrEmpty(value) ? value : null;

        internal static string Name(string value) => NarrativeDisplayPatch.OwnedReference(
            NarrativeDisplayPatch.Reference(NativeParameterReplacers.StripRoundMarks(value)));

        private static string Literal(string source, string key) => Read(key) ?? source;

        private static string Triple(string prefix, string value, string suffix, string key)
        {
            string frame = Read(key);
            if (frame == null)
                return string.Concat(prefix, value, suffix);
            return key == "Bits" ? frame.StartReplace().SetArgument("bits", value, Silent: true).ToString()
                : frame.StartReplace().SetArgument("item", key is "Disarmed" or "DisarmProgress"
                    ? CombatNoticeText.Reference(value) : Name(value), Silent: true).ToString();
        }

        private static string Sequence(string[] values, string key)
        {
            string frame = Read(key);
            bool cost = key is "ConfirmCost" or "InsufficientBits";
            if (frame == null || values.Length != (cost ? 6 : 5))
                return string.Concat(values);
            var builder = frame.StartReplace().SetArgument("item", Name(values[cost ? 3 : 1]), Silent: true);
            if (cost)
            {
                string inventory = values[5] == "no bits" ? Read("EmptyBits") ?? values[5] : values[5];
                builder.SetArgument("cost", values[1], Silent: true).SetArgument("have", inventory, Silent: true);
            }
            return builder.ToString();
        }

        private static string Broken(string original, GameObject item)
        {
            string frame = Read("Broken");
            return frame == null ? original : frame.StartReplace()
                .SetArgument("item", Name(item.GetDisplayName(Single: true, Reference: true)), Silent: true).ToString();
        }

        [HarmonyPriority(Priority.First)]
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            int[] offsets = FixedNoticePatch.StockOffsets(code);
            var concatThree = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var concatArray = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            var changes = new List<(int Producer, Form Shape, string Key)>();
            foreach (var site in Sites.Where(site => site.Token == original.MetadataToken))
            {
                int prefix = System.Array.IndexOf(offsets, site.Start);
                int producer = System.Array.IndexOf(offsets, site.Producer);
                int sink = System.Array.IndexOf(offsets, site.Sink);
                var consumer = site.Consumer switch
                {
                    "ShowFailure" => AccessTools.Method(typeof(global::Extensions), site.Consumer, new[] { typeof(GameObject), typeof(string) }),
                    "EmitMessage" => AccessTools.Method(typeof(IComponent<GameObject>), site.Consumer,
                        new[] { typeof(GameObject), typeof(string), typeof(char), typeof(bool), typeof(bool), typeof(bool),
                            typeof(GameObject), typeof(GameObject), typeof(string) }),
                    _ => AccessTools.Method(typeof(Popup), site.Consumer),
                };
                if (prefix < 0 || producer < prefix || sink <= producer || !code[prefix].LoadsConstant(site.Prefix)
                    || !code[sink].Calls(consumer))
                    return code;
                if (site.Shape != Form.Literal && !code[producer].Calls(site.Shape == Form.Sequence ? concatArray : concatThree))
                    return code;
                int insertion = site.Shape is Form.Triple or Form.Sequence ? producer : producer + 1;
                if (!PlaceNameGenerationPatch.Unlabelled(code[insertion]))
                    return code;
                changes.Add((producer, site.Shape, site.Key));
            }
            foreach (var (producer, shape, key) in changes.OrderByDescending(change => change.Producer))
            {
                if (shape is Form.Triple or Form.Sequence)
                {
                    code[producer].operand = AccessTools.Method(typeof(RepairDisplayPatch), shape.ToString());
                    code.Insert(producer, new CodeInstruction(OpCodes.Ldstr, key));
                }
                else
                {
                    var argument = shape == Form.Broken ? new CodeInstruction(OpCodes.Ldarg_2) : new CodeInstruction(OpCodes.Ldstr, key);
                    code.InsertRange(producer + 1, new[] { argument, CodeInstruction.Call(typeof(RepairDisplayPatch), shape.ToString()) });
                }
            }
            return code;
        }
    }
}
