namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using HarmonyLib;
    using XRL;
    using XRL.CharacterBuilds.Qud;
    using XRL.CharacterBuilds.Qud.UI;
    using XRL.Language;
    using XRL.World.Parts.Mutation;

    internal static class MutationVariantText
    {
        private const string Scope = "HallelujahJeff.QudZh.MutationVariants";

        internal static string Show(string key, string source)
            => QuestText.IsChinese && Strings.TryGetString(Scope, Scope + ":" + key, out string value)
                && !string.IsNullOrEmpty(value) ? value : source;

        internal static string Name(BaseMutation mutation, string blueprint)
        {
            string source = mutation.GetVariantName(blueprint);
            if (string.IsNullOrEmpty(source) || !QuestText.IsChinese)
                return source;
            if (mutation is Stinger)
                return Show("Stinger:" + source, source);
            if (mutation is FreezingRay || mutation is FlamingRay)
                return RaySlot(source);
            return source;
        }

        internal static string Title(string source) => Show("Title", source);

        internal static string RaySlot(string source) => Show("Ray:" + source, source);
    }

    [HarmonyPatch]
    internal static class MutationRayChargenNamePatch
    {
        private static IEnumerable<MethodBase> TargetMethods() => new[]
        {
            AccessTools.DeclaredMethod(typeof(FreezingRay), nameof(FreezingRay.GetCreateCharacterDisplayName)),
            AccessTools.DeclaredMethod(typeof(FlamingRay), nameof(FlamingRay.GetCreateCharacterDisplayName)),
        };

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var slot = AccessTools.DeclaredField(original.DeclaringType, nameof(FreezingRay.BodyPartType));
            var sites = Enumerable.Range(2, code.Count - 2).Where(index => code[index].LoadsField(slot)
                && code[index - 1].opcode == OpCodes.Ldarg_0 && code[index - 2].opcode == OpCodes.Ldstr
                && code[index - 2].operand as string == "bodyPartType").ToArray();
            if (sites.Length == 1)
                code.Insert(sites[0] + 1, CodeInstruction.Call(typeof(MutationVariantText), nameof(MutationVariantText.RaySlot)));
            return code;
        }
    }

    [HarmonyPatch]
    internal static class MutationVariantDisplayPatch
    {
        private static readonly MethodInfo GameMenu = AccessTools.Method(typeof(BaseMutation), nameof(BaseMutation.SelectVariant));
        private static readonly MethodInfo Display = AccessTools.Method(typeof(BaseMutation), "GetDisplayName",
            new[] { AccessTools.Inner(typeof(BaseMutation), "DisplayNameRequest") });
        private static readonly MethodInfo Chargen = AccessTools.Method(typeof(QudMutationsModuleWindow),
            nameof(QudMutationsModuleWindow.SelectVariant));
        private static readonly MethodInfo ChargenMenu = AccessTools.AsyncMoveNext(Chargen);
        private static readonly MethodInfo OriginalName = AccessTools.Method(typeof(BaseMutation),
            nameof(BaseMutation.GetVariantName), new[] { typeof(string) });

        private static IEnumerable<MethodBase> TargetMethods()
            => new[] { GameMenu, Display, ChargenMenu }.Where(method => method != null);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var names = code.Where(instruction => instruction.Calls(OriginalName)).ToArray();
            bool IsTitle(CodeInstruction instruction) => instruction.opcode == OpCodes.Ldstr &&
                instruction.operand as string == "Choose variant";
            int title = original == GameMenu ? code.FindIndex(IsTitle) : -1;
            if (names.Length != (original == Display ? 2 : 1) || (original == GameMenu &&
                (title < 0 || code.Count(IsTitle) != 1)))
                return code;

            var adapter = AccessTools.Method(typeof(MutationVariantText), nameof(MutationVariantText.Name));
            foreach (var instruction in names)
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = adapter;
            }
            if (title >= 0)
                code.Insert(title + 1, CodeInstruction.Call(typeof(MutationVariantText), nameof(MutationVariantText.Title)));
            return code;
        }
    }

    [HarmonyPatch(typeof(BaseMutation), nameof(BaseMutation.GetDisplayName),
        new[] { typeof(bool), typeof(bool), typeof(bool), typeof(VariantDisplay) })]
    internal static class MutationHornsDisplayPatch
    {
        private static string Title(BaseMutation mutation, string raw)
        {
            if (!QuestText.IsChinese || mutation.GetType() != typeof(MultiHorns))
                return raw;
            if (raw == "Triple Horn")
                return MutationVariantText.Show(raw, raw);
            return raw is "Horns" or "Antlers" or "Horn" ? Strings._S("QudL10n.LOC-000261", raw) : raw;
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var field = AccessTools.DeclaredField(typeof(BaseMutation), "_DisplayName");
            var site = Enumerable.Range(1, code.Count - 2).Where(i => code[i - 1].IsLdarg(0)
                && code[i].LoadsField(field) && code[i + 1].opcode == OpCodes.Ret).ToArray();
            if (site.Length == 1)
            {
                int load = site[0];
                code.Insert(load, CodeInstruction.LoadArgument(0).MoveLabelsFrom(code[load]));
                code.Insert(load + 2, CodeInstruction.Call(typeof(MutationHornsDisplayPatch), nameof(Title)));
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(QudMutationModuleDataRow), nameof(QudMutationModuleDataRow.DisplayName), MethodType.Getter)]
    internal static class MutationRowDisplayPatch
    {
        private static string EntryName(MutationEntry entry) => QuestText.IsChinese ? entry.GetDisplayName(false) : entry.Name;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var name = AccessTools.Field(typeof(IPartEntry), nameof(IPartEntry.Name));
            var fields = code.Where(instruction => instruction.LoadsField(name)).ToArray();
            if (fields.Length == 1)
            {
                fields[0].opcode = OpCodes.Call;
                fields[0].operand = AccessTools.Method(typeof(MutationRowDisplayPatch), nameof(EntryName));
            }
            return code;
        }
    }
}
