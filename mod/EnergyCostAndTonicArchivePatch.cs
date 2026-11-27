namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection.Emit;
    using HarmonyLib;
    using XRL.World;
    using XRL.World.Parts;
    using XRL.World.Text;

    [HarmonyPatch(typeof(ReduceEnergyCosts), nameof(ReduceEnergyCosts.HandleEvent), typeof(GetShortDescriptionEvent))]
    internal static class EnergyCostDescriptionArchivePatch
    {
        private static IReadOnlyList<string> DisplayTypes(string source)
        {
            var types = global::Extensions.CachedCommaExpansion(source);
            return QuestText.IsChinese && types != null && types.Contains("Medication")
                ? types.Select(type => type == "Medication" ? "用药" : type).ToArray()
                : types;
        }

        private static string DisplayScope(string value) => ClassicInterfaceText.Compact("QudNativeReview ReduceEnergyCosts Message", value);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var expand = AccessTools.DeclaredMethod(typeof(global::Extensions), nameof(global::Extensions.CachedCommaExpansion),
                new[] { typeof(string) });
            var include = AccessTools.DeclaredField(typeof(ReduceEnergyCosts), nameof(ReduceEnergyCosts.IncludeTypes));
            var exclude = AccessTools.DeclaredField(typeof(ReduceEnergyCosts), nameof(ReduceEnergyCosts.ExcludeTypes));
            var scope = AccessTools.DeclaredField(typeof(ReduceEnergyCosts), nameof(ReduceEnergyCosts.ScopeDescription));
            var types = Enumerable.Range(1, code.Count - 1)
                .Where(i => code[i].Calls(expand) && (code[i - 1].LoadsField(include) || code[i - 1].LoadsField(exclude))).ToArray();
            var scopes = Enumerable.Range(2, code.Count - 3)
                .Where(i => code[i].LoadsField(scope) && code[i - 2].LoadsConstant("scopedescription")
                    && code[i - 1].opcode == OpCodes.Ldarg_0 && code[i + 1].opcode == OpCodes.Dup
                    && PlaceNameGenerationPatch.Unlabelled(code[i + 1])).ToArray();
            if (types.Length != 2 || scopes.Length != 6)
                return code;
            foreach (int site in types)
                code[site].operand = AccessTools.DeclaredMethod(typeof(EnergyCostDescriptionArchivePatch), nameof(DisplayTypes));
            foreach (int site in scopes.Reverse())
                code.Insert(site + 1, CodeInstruction.Call(typeof(EnergyCostDescriptionArchivePatch), nameof(DisplayScope)));
            return code;
        }
    }

    [HarmonyPatch(typeof(Tonic), nameof(Tonic.HandleEvent), typeof(GetShortDescriptionEvent))]
    internal static class TonicDescriptionArchivePatch
    {
        private const string StockWarning = "This item is a tonic. Applying one tonic while under the effects of another may produce undesired results.";

        private static string Display(string value) => value == StockWarning
            ? ClassicInterfaceText.Find("QudL10n.LOC-007948", StockWarning) ?? value
            : value;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var field = AccessTools.DeclaredField(typeof(Tonic), nameof(Tonic.BehaviorDescription));
            var append = AccessTools.DeclaredMethod(typeof(XRL.Extensions), nameof(XRL.Extensions.AppendRules),
                new[] { typeof(TextBuilder), typeof(string) });
            var sites = Enumerable.Range(1, code.Count - 1).Where(i => code[i - 1].LoadsField(field)
                && code[i].Calls(append) && PlaceNameGenerationPatch.Unlabelled(code[i])).ToArray();
            if (sites.Length == 1)
                code.Insert(sites[0], CodeInstruction.Call(typeof(TonicDescriptionArchivePatch), nameof(Display)));
            return code;
        }
    }
}
