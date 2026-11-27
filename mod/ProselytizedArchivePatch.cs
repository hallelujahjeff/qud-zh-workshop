namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection.Emit;
    using HarmonyLib;
    using Qud.API;
    using XRL.World.Effects;

    [HarmonyPatch(typeof(Proselytized), nameof(Proselytized.Apply))]
    internal static class ProselytizedArchivePatch
    {
        private const string Scope = "QudL10n.LOC-002257";
        private const string TextPrefix = "You convinced ";
        private const string TextSuffix = " to join your cause.";
        private const string MuralPrefix = "Few were possessed of such potent charm as =name=, who -- on the ";
        private const string MuralSuffix = " with mere words.";
        private const string GospelPrefix = "<spice.elements.";
        private const string WeddingSuffix = ".weddingConditions.!random.capitalize>";
        private const string GospelBridge = WeddingSuffix + ", =name= cemented ";
        private const string GospelKey = "=weddingCondition=, =historyName= cemented =playerPossessive= friendship with =factionName= by marrying =targetName=.";

        internal static string Record(string prefix, string target, string suffix)
            => (QuestText.IsChinese ? ArchiveJournalDisplayPatch.History(Scope, TextPrefix + "=targetName=" + TextSuffix,
                ("targetName", target ?? "")) : null) ?? string.Concat(prefix, target, suffix);

        internal static string Mural(string[] parts)
        {
            if (!QuestText.IsChinese || parts.Length != 7 || parts[0] != MuralPrefix || parts[6] != MuralSuffix)
                return string.Concat(parts);
            string key = MuralPrefix.Replace("=name=", "=historyName=") + "=day=" + parts[2] + "=month=" + parts[4]
                + "=targetName=" + MuralSuffix;
            return ArchiveJournalDisplayPatch.History(Scope, key, ("day", parts[1] ?? ""), ("month", parts[3] ?? ""),
                ("targetName", parts[5] ?? "")) ?? string.Concat(parts);
        }

        internal static string Gospel(string[] parts)
        {
            if (!QuestText.IsChinese || parts.Length != 9 || parts[0] != GospelPrefix || parts[2] != GospelBridge)
                return string.Concat(parts);
            string condition = GospelPrefix + parts[1] + WeddingSuffix;
            return ArchiveJournalDisplayPatch.History(Scope, GospelKey, ("weddingCondition", condition),
                ("playerPossessive", parts[3] ?? ""), ("factionName", parts[5] ?? ""), ("targetName", parts[7] ?? ""))
                ?? string.Concat(parts);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var journal = AccessTools.DeclaredMethod(typeof(JournalAPI), nameof(JournalAPI.AddAccomplishment));
            int write = code.FindIndex(op => op.Calls(journal));
            if (write < 0 || code.Count(op => op.Calls(journal)) != 1)
                return code;
            var triple = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string), typeof(string), typeof(string) });
            var array = AccessTools.DeclaredMethod(typeof(string), nameof(string.Concat), new[] { typeof(string[]) });
            int text = code.FindIndex(op => op.LoadsConstant(TextSuffix));
            int mural = code.FindIndex(op => op.LoadsConstant(MuralSuffix));
            int gospel = code.FindLastIndex(write, op => op.LoadsConstant("."));
            if (text < 1 || mural <= text || gospel <= mural || gospel + 2 >= write
                || !code[text + 1].Calls(triple)
                || code[mural + 1].opcode != OpCodes.Stelem_Ref || !code[mural + 2].Calls(array)
                || code[gospel + 1].opcode != OpCodes.Stelem_Ref || !code[gospel + 2].Calls(array)
                || !code.Take(text).Any(op => op.LoadsConstant(TextPrefix))
                || !code.Skip(text + 2).Take(mural - text - 2).Any(op => op.LoadsConstant(MuralPrefix))
                || !code.Skip(mural + 3).Take(gospel - mural - 3).Any(op => op.LoadsConstant(GospelBridge)))
                return code;
            var patch = typeof(ProselytizedArchivePatch);
            code[text + 1].operand = AccessTools.DeclaredMethod(patch, nameof(Record));
            code[mural + 2].operand = AccessTools.DeclaredMethod(patch, nameof(Mural));
            code[gospel + 2].operand = AccessTools.DeclaredMethod(patch, nameof(Gospel));
            return code;
        }
    }
}
