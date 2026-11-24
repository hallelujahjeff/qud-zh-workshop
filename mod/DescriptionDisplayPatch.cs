namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection.Emit;
    using HarmonyLib;
    using XRL.Language;
    using XRL.World;
    using XRL.World.Parts;
    using XRL.World.Text;

    [HarmonyPatch(typeof(Description), nameof(Description.GetShortDescription))]
    internal static class DescriptionDisplayPatch
    {
        internal const string Scope = "QudNativeReview Description Short";

        [ThreadStatic]
        internal static Description Inspecting;

        private static string Project(string raw, Description description, string context)
            => QuestText.IsChinese && (Inspecting == description || context == "Tinkering")
                && !string.IsNullOrEmpty(raw) && Strings.TryGetString(Scope, raw, out string text) ? text : raw;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var parameters = new[] { typeof(GameObject), typeof(string), typeof(string), typeof(bool) };
            var known = AccessTools.Method(typeof(GetShortDescriptionEvent), nameof(GetShortDescriptionEvent.FromPool), parameters);
            var unknown = AccessTools.Method(typeof(GetUnknownShortDescriptionEvent), nameof(GetUnknownShortDescriptionEvent.FromPool), parameters);
            int[] sites = Enumerable.Range(2, code.Count - 2)
                .Where(i => code[i].Calls(known) || code[i].Calls(unknown)).ToArray();
            if (sites.Length != 3 || sites.Count(i => code[i].Calls(known)) != 1
                || sites.Any(i => !code[i - 2].IsLdarg(3) || !code[i - 1].IsLdarg(1)
                    || code[i - 2].blocks.Count != 0))
                return code;
            foreach (int i in sites.Reverse())
            {
                var loadDescription = new CodeInstruction(OpCodes.Ldarg_0);
                loadDescription.labels.AddRange(code[i - 2].labels);
                code[i - 2].labels.Clear();
                code.InsertRange(i - 2, new[] {
                    loadDescription, new CodeInstruction(OpCodes.Ldarg_3),
                    CodeInstruction.Call(typeof(DescriptionDisplayPatch), nameof(Project)),
                });
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(Description), nameof(Description.GetLongDescription), new[] { typeof(TextBuilder) })]
    internal static class InspectDescriptionPatch
    {
        private static void Prefix(Description __instance, out Description __state)
        {
            __state = DescriptionDisplayPatch.Inspecting;
            if (QuestText.IsChinese)
                DescriptionDisplayPatch.Inspecting = __instance;
        }

        private static Exception Finalizer(Description __state, Exception __exception)
        {
            DescriptionDisplayPatch.Inspecting = __state;
            return __exception;
        }
    }
}
