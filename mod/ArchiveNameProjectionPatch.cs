namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection.Emit;
    using System.Runtime.CompilerServices;
    using HarmonyLib;
    using XRL.Language;
    using XRL.World;

    internal static class ArchiveNameProjection
    {
        private sealed class Entry
        {
            internal GameObject Source;
            internal readonly Dictionary<string, string> Titles = new();
            internal readonly Dictionary<string, TitleGroup> Groups = new();
        }

        internal sealed class TitleGroup
        {
            internal List<string> Names;
            internal string Context;
            internal string Pattern;
            internal string Result;

            internal string Render() => Result ??= Strings._T(Context, Pattern)
                .SetArgument(Names.Count == 1 ? "title" : "titles", Names.Count == 1 ? (object)Names[0] : Names)
                .ToString();
        }

        private static readonly ConditionalWeakTable<DescriptionBuilder, Entry> Labels = new();

        internal static GameObject Replacement(DescriptionBuilder builder)
            => Labels.TryGetValue(builder, out var entry) ? entry.Source : null;

        internal static void SetSource(GetDisplayNameEvent display, GameObject source)
        {
            if (QuestText.IsChinese && !display.ForSort && !display.ColorOnly && source != null)
                Labels.GetValue(display.DB, _ => new Entry()).Source = source;
        }

        internal static void Clear(DescriptionBuilder builder) => Labels.Remove(builder);

        internal static void RememberTitle(GetDisplayNameEvent display, string raw, string translated)
        {
            if (QuestText.IsChinese && !display.ForSort && !display.ColorOnly && raw != null && raw != translated)
                Labels.GetValue(display.DB, _ => new Entry()).Titles[raw] = translated;
        }

        internal static TitleGroup CaptureGroup(DescriptionBuilder builder)
        {
            if (!Labels.TryGetValue(builder, out var entry) || entry.Titles.Count == 0
                || builder.Titles == null || builder.Titles.Count == 0)
                return null;
            var names = new List<string>(builder.Titles.Count);
            bool changed = false;
            foreach (string title in builder.Titles)
            {
                if (title != null && entry.Titles.TryGetValue(title, out string display))
                {
                    names.Add(display);
                    changed = true;
                }
                else
                    names.Add(title);
            }
            if (!changed)
                return null;
            var (context, pattern) = names.Count > 1
                ? ("DescriptionBuilder Multiple Titles Clause", ", =titles.andList:noSerial=")
                : (builder.Epithets?.Count ?? 0) == 0 && (builder.Object == null || !builder.Object.HasProperName)
                    ? ("DescriptionBuilder Single Title Clause", "and =title.toString=")
                    : ("DescriptionBuilder Single Title Clause With Epithets", ", =title.toString=");
            return new TitleGroup { Names = names, Context = context, Pattern = pattern };
        }

        internal static void RecordGroup(DescriptionBuilder builder, string raw, TitleGroup group)
        {
            if (group != null && builder.ContainsKey(raw) && Labels.TryGetValue(builder, out var entry))
                entry.Groups[raw] = group;
        }

        internal static string Title(DescriptionBuilder builder, string raw)
            => raw != null && Labels.TryGetValue(builder, out var entry)
                && entry.Groups.TryGetValue(raw, out var group) ? group.Render() : raw;

        internal static void RemoveGroup(DescriptionBuilder builder, string raw)
        {
            if (raw != null && Labels.TryGetValue(builder, out var entry))
                entry.Groups.Remove(raw);
        }
    }

    [HarmonyPatch(typeof(GetDisplayNameEvent), nameof(GetDisplayNameEvent.ReplaceFor))]
    internal static class ArchiveReplacementNamePatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var replace = AccessTools.DeclaredMethod(typeof(GetDisplayNameEvent), nameof(GetDisplayNameEvent.ReplacePrimaryBase));
            var process = AccessTools.DeclaredMethod(typeof(GetDisplayNameEvent), nameof(GetDisplayNameEvent.ProcessFor));
            int site = code.FindIndex(op => op.Calls(replace));
            if (site >= 0 && site + 4 < code.Count && code[site + 1].IsLdarg(1)
                && code[site + 2].IsLdarg(0) && code[site + 3].LoadsConstant(1) && code[site + 4].Calls(process)
                && code.Count(op => op.Calls(process)) == 1 && PlaceNameGenerationPatch.Unlabelled(code[site + 1]))
            {
                code.InsertRange(site + 1, new[] { CodeInstruction.LoadArgument(1), CodeInstruction.LoadArgument(0),
                    CodeInstruction.Call(typeof(ArchiveNameProjection), nameof(ArchiveNameProjection.SetSource)) });
            }
            return code;
        }
    }

    [HarmonyPatch(typeof(DescriptionBuilder), nameof(DescriptionBuilder.Clear))]
    internal static class ArchiveNameClearPatch
    {
        private static void Postfix(DescriptionBuilder __instance) => ArchiveNameProjection.Clear(__instance);
    }

    [HarmonyPatch(typeof(DescriptionBuilder), nameof(DescriptionBuilder.Remove))]
    internal static class ArchiveNameRemovePatch
    {
        private static void Postfix(DescriptionBuilder __instance, string Desc) => ArchiveNameProjection.RemoveGroup(__instance, Desc);
    }

    [HarmonyPatch(typeof(DescriptionBuilder), "ResolveTitles")]
    internal static class ArchiveTitleGroupPatch
    {
        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList();
            var resolved = AccessTools.DeclaredMethod(typeof(DescriptionBuilder), "ResolvedTitles", new[] { typeof(string) });
            int site = code.FindIndex(op => op.Calls(resolved));
            if (site >= 2 && site + 1 < code.Count && code[site - 2].IsLdarg(0) && code[site - 1].IsLdloc()
                && code.Count(op => op.Calls(resolved)) == 1 && code[site - 2].blocks.Count == 0
                && PlaceNameGenerationPatch.Unlabelled(code[site + 1]))
            {
                var group = generator.DeclareLocal(typeof(ArchiveNameProjection.TitleGroup));
                code.InsertRange(site + 1, new[] { CodeInstruction.LoadArgument(0),
                    new CodeInstruction(code[site - 1].opcode, code[site - 1].operand),
                    new CodeInstruction(OpCodes.Ldloc, group),
                    CodeInstruction.Call(typeof(ArchiveNameProjection), nameof(ArchiveNameProjection.RecordGroup)) });
                code.InsertRange(site - 2, new[] { CodeInstruction.LoadArgument(0).MoveLabelsFrom(code[site - 2]),
                    CodeInstruction.Call(typeof(ArchiveNameProjection), nameof(ArchiveNameProjection.CaptureGroup)),
                    new CodeInstruction(OpCodes.Stloc, group) });
            }
            return code;
        }
    }
}
