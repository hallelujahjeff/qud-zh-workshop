namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using HarmonyLib;
    using XRL.Annals;
    using XRL.Language;
    using XRL.Names;
    using XRL.World.Text;

    [HarmonyPatch(typeof(SettlementNames), "GenerateFarmNameInner")]
    internal static class FarmNamePatch
    {
        private const string TitleContext = "Settlements Generate Farm Name TitleFinal chance";
        private static readonly string[] Titles =
        {
            "=prefixPlusSuffix|title=",
            "=article|spaceAfter==prefix|title= =suffix|title=",
            "the =suffix|title= of =article|spaceAfter==prefix=",
        };

        private static string PresentPrefix(string source)
        {
            string display = PlaceText.Present(source);
            if (display != source)
                return display;
            foreach (string ending in new[] { "的", "'s" })
            {
                if (source.Length > ending.Length && source.EndsWith(ending, StringComparison.Ordinal))
                    return PlaceText.Present(source.Substring(0, source.Length - ending.Length)) + "的";
            }
            return source;
        }

        internal static string Render(ReplaceBuilder builder, string prefix, string suffix, int frame)
        {
            string original = builder.ToString();
            if (!QuestText.IsChinese || string.IsNullOrWhiteSpace(prefix) || string.IsNullOrWhiteSpace(suffix)
                || !PlaceText.TryText("Farm:Suffix:" + suffix.Trim().ToLowerInvariant(), out string tail))
                return original;
            string head;
            if (frame == 0)
            {
                if (!PlaceText.TryText("Farm:Prefix:" + prefix.Trim().ToLowerInvariant(), out head))
                    return original;
            }
            else
                head = PresentPrefix(prefix);

            string key = frame == 2 && !head.EndsWith("的", StringComparison.Ordinal) ? "Farm:Possessive" : "Farm:Name";
            if (PlaceText.TryText(key, out string template))
                PlaceText.Remember(original, template.StartReplace().SetArgument("prefix", head, Silent: true)
                    .SetArgument("suffix", tail, Silent: true).ToString());
            return original;
        }

        private static CodeInstruction ReadLocal(CodeInstruction instruction)
            => new CodeInstruction(instruction.opcode, instruction.operand);

        private static int FindArgument(List<CodeInstruction> code, int start, int end, string name, MethodInfo bind)
        {
            for (int i = start; i + 3 < end; i++)
            {
                if (code[i].LoadsConstant(name) && code[i + 1].IsLdloc()
                    && code[i + 2].LoadsConstant(0) && code[i + 3].Calls(bind))
                    return i + 1;
            }
            return -1;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var lookup = AccessTools.Method(typeof(Strings), nameof(Strings._T), new[] { typeof(string), typeof(string) });
            var bind = AccessTools.Method(typeof(ReplaceBuilder), nameof(ReplaceBuilder.SetArgument),
                new[] { typeof(string), typeof(object), typeof(bool) });
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string) });
            var edits = new List<(int Call, int Prefix, int Suffix, int Frame)>();
            for (int frame = 0; frame < Titles.Length; frame++)
            {
                int[] starts = Enumerable.Range(1, code.Count - 2).Where(i =>
                    code[i - 1].LoadsConstant(TitleContext) && code[i].LoadsConstant(Titles[frame])
                    && code[i + 1].Calls(lookup)).ToArray();
                if (starts.Length != 1)
                    return code;
                int start = starts[0];
                int finish = code.FindIndex(start + 2, instruction => instruction.operand is MethodInfo method
                    && method.Name == nameof(ToString) && method.GetParameters().Length == 0);
                if (finish < 0 || finish - start > 24 || finish + 1 >= code.Count || code[finish + 1].opcode != OpCodes.Ret)
                    return code;
                int prefix;
                int suffix;
                if (frame == 0)
                {
                    int merge = code.FindIndex(start + 2, finish - start - 2, instruction => instruction.Calls(concat));
                    if (merge < start + 4 || !code[merge - 2].IsLdloc() || !code[merge - 1].IsLdloc())
                        return code;
                    prefix = merge - 2;
                    suffix = merge - 1;
                }
                else
                {
                    prefix = FindArgument(code, start, finish, "prefix", bind);
                    suffix = FindArgument(code, start, finish, "suffix", bind);
                    if (prefix < 0 || suffix < 0)
                        return code;
                }
                edits.Add((finish, prefix, suffix, frame));
            }
            var render = AccessTools.Method(typeof(FarmNamePatch), nameof(Render));
            foreach (var edit in edits.OrderByDescending(edit => edit.Call))
            {
                var call = code[edit.Call];
                var head = ReadLocal(code[edit.Prefix]);
                var tail = ReadLocal(code[edit.Suffix]);
                head.labels.AddRange(call.labels);
                call.labels.Clear();
                call.opcode = OpCodes.Call;
                call.operand = render;
                code.InsertRange(edit.Call, new[] { head, tail, new CodeInstruction(OpCodes.Ldc_I4, edit.Frame) });
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(InitializeRegion), nameof(InitializeRegion.NameRegion))]
    internal static class RegionNamePatch
    {
        private static bool LatinWord(char c) => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9';

        private static void Remember(string source, string root, string display)
        {
            if (string.IsNullOrEmpty(source))
                return;
            int at = source.IndexOf(root, StringComparison.OrdinalIgnoreCase);
            if (at < 0 || (at > 0 && LatinWord(source[at - 1])))
                return;
            int end = at + root.Length;
            if (end == source.Length || !LatinWord(source[end]))
                PlaceText.Remember(source, source.Substring(0, at) + display + source.Substring(end));
        }

        private static void Postfix(InitializeRegion __instance)
        {
            if (!QuestText.IsChinese || __instance.entityProperties == null
                || !__instance.entityProperties.TryGetValue("nameRoot", out string root) || string.IsNullOrEmpty(root))
                return;
            string display = PlaceText.Present(root);
            if (display == root)
                return;
            Remember(__instance.Name, root, display);
            if (__instance.entityProperties.TryGetValue("newName", out string alternate))
                Remember(alternate, root, display);
        }
    }
}
