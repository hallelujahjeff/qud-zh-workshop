namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection.Emit;
    using HarmonyLib;
    using XRL;
    using XRL.Language;
    using XRL.UI;

    internal static class ClassicAbilityDisplayPatch
    {
        private const string ReasonPrefix = "You must wait {{C|";
        private const string ReasonSuffix = "}} to use that ability again.";
        private const string CategoryContext = "activated ability classes";
        private static readonly Dictionary<string, int> Literals = new Dictionary<string, int>
        {
            ["[ {{W|Manage Abilities}} ]"] = 1,
            ["{{W|<More...>}}"] = 2,
            [" [attack]"] = 2,
            [" [{{W|attack}}]"] = 1,
            [" [disabled]}}"] = 1,
            [" [astrally tethered]}}"] = 1,
            [" {{K|[{{g|Toggled on}}]}}"] = 1,
            [" {{K|[{{y|Toggled off}}]}}"] = 1,
            [" [{{C|"] = 2,
            ["}} turn cooldown]"] = 1,
            ["}} turn cooldown, astrally tethered]"] = 1,
            ["}}-exit "] = 1,
            ["-Use Ability"] = 1,
            ["-Map key"] = 1,
            ["-unbind"] = 1,
            ["-Change Order"] = 1,
        };

        private static string Text(string source) => AbilityStatusText.Text("Classic:" + source) ?? source;

        private static string Category(string source)
            => QuestText.IsChinese && !string.IsNullOrEmpty(source)
                && Strings.TryGetString(CategoryContext, source, out string display) && !string.IsNullOrEmpty(display)
                ? display : source;

        private static string Reason(string original)
        {
            string template = AbilityStatusText.Text("ClassicReason");
            if (template == null)
                return original;
            string reason = original.Substring(ReasonPrefix.Length, original.Length - ReasonPrefix.Length - ReasonSuffix.Length);
            return template.StartReplace().SetArgument("reason", reason, Silent: true).ToString();
        }

        internal static void Rewrite(List<CodeInstruction> code)
        {
            var literalSites = Enumerable.Range(0, code.Count).Where(i => code[i].opcode == OpCodes.Ldstr
                && code[i].operand is string text && Literals.ContainsKey(text)).GroupBy(i => (string)code[i].operand).ToArray();
            if (literalSites.Length != Literals.Count || literalSites.Any(sites => sites.Count() != Literals[sites.Key]))
                return;

            var category = AccessTools.Field(typeof(ConsoleTreeNode<AbilityNode>), nameof(AbilityNode.Category));
            var concat = AccessTools.Method(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            int[] categorySites = Enumerable.Range(2, code.Count - 2).Where(i => code[i].Calls(concat)
                && code[i - 1].opcode == OpCodes.Ldstr && code[i - 1].operand as string == "}}"
                && code[i - 2].LoadsField(category)).Select(i => i - 2).ToArray();
            int[] reasonSites = Enumerable.Range(3, code.Count - 3).Where(i => code[i].Calls(concat)
                && code[i - 1].opcode == OpCodes.Ldstr && code[i - 1].operand as string == ReasonSuffix
                && code[i - 3].opcode == OpCodes.Ldstr && code[i - 3].operand as string == ReasonPrefix).ToArray();
            if (categorySites.Length != 1 || reasonSites.Length != 1)
                return;

            var inserts = literalSites.SelectMany(sites => sites.Select(i => (Index: i, Method: nameof(Text))))
                .Append((Index: categorySites[0], Method: nameof(Category)))
                .Append((Index: reasonSites[0], Method: nameof(Reason)));
            foreach (var site in inserts.OrderByDescending(site => site.Index))
                code.Insert(site.Index + 1, CodeInstruction.Call(typeof(ClassicAbilityDisplayPatch), site.Method));
        }
    }
}
