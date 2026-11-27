namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Reflection.Emit;
    using Cysharp.Text;
    using HarmonyLib;
    using XRL;
    using XRL.World;
    using XRL.World.Biomes;
    using XRL.World.Parts;
    using XRL.World.ZoneBuilders;

    [HarmonyPatch]
    internal static class WorldgenArchiveAdjectiveSourcePatch
    {
        internal const string SourcePrefix = "QudL10nLairAdjective:";
        internal const string Infection = "QudL10nFungusInfectionBlueprint";
        internal static readonly (Type Owner, int Token, string Adjective, string Scope)[] Sources =
        {
            (typeof(FungusColonizedTemplate), 0x06007079, "fungus-ridden", "QudL10n.LOC-012035"),
            (typeof(AgolgotColumn), 0x060071C0, "rank", "QudL10n.LOC-012044"),
            (typeof(BethsaidaColumn), 0x060071C7, "conjoined", "QudL10n.LOC-012045"),
            (typeof(QasQonLair), 0x060071EF, "dazzling", "QudL10n.LOC-012047"),
            (typeof(QasQonLair), 0x060071EF, "polarized", "QudL10n.LOC-012047"),
            (typeof(QasQonLair), 0x060071EF, "cryptic", "QudL10n.LOC-012047"),
            (typeof(RermadonLair), 0x060071FC, "plasmatic", "QudL10n.LOC-012050"),
        };

        private static IEnumerable<MethodBase> TargetMethods()
        {
            foreach (var (owner, token) in Sources.Select(source => (source.Owner, source.Token)).Distinct())
            {
                bool fungus = owner == typeof(FungusColonizedTemplate);
                var method = AccessTools.DeclaredMethod(owner, fungus ? nameof(FungusColonizedTemplate.Apply) : nameof(QasQonLair.MutateObject));
                if (method?.MetadataToken == token)
                    yield return method;
            }
        }

        private static void Remember(GameObject item, string adjective, string source, string infectionBlueprint)
        {
            item.SetStringProperty(SourcePrefix + adjective, source);
            if (source == nameof(FungusColonizedTemplate))
                item.SetStringProperty(Infection, infectionBlueprint ?? "");
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var code = instructions.ToList();
            var require = AccessTools.DeclaredMethod(typeof(DisplayNameAdjectives), nameof(DisplayNameAdjectives.RequireAdjective));
            var sites = new List<(int Index, string Adjective)>();
            foreach (var source in Sources.Where(source => source.Token == original.MetadataToken))
            {
                var matches = Enumerable.Range(2, code.Count - 2).Where(i => code[i].Calls(require) &&
                    code[i - 2].LoadsConstant(source.Adjective) && code[i - 1].LoadsConstant(0)).ToArray();
                if (matches.Length != 1 || matches[0] + 1 >= code.Count || code[matches[0] + 1].blocks.Count != 0)
                    return code;
                sites.Add((matches[0] + 1, source.Adjective));
            }
            bool fungus = original.DeclaringType == typeof(FungusColonizedTemplate);
            foreach (var (index, adjective) in sites.OrderByDescending(site => site.Index))
                code.InsertRange(index, new[]
                {
                    CodeInstruction.LoadArgument(fungus ? 0 : 1),
                    new CodeInstruction(OpCodes.Ldstr, adjective),
                    new CodeInstruction(OpCodes.Ldstr, original.DeclaringType.Name),
                    fungus ? new CodeInstruction(OpCodes.Ldarg_1) : new CodeInstruction(OpCodes.Ldnull),
                    CodeInstruction.Call(typeof(WorldgenArchiveAdjectiveSourcePatch), nameof(Remember)),
                });
            return code;
        }
    }

    internal static class WorldgenArchiveAdjectivePatch
    {
        private static readonly Dictionary<string, (string Owner, string Scope)> Sources =
            WorldgenArchiveAdjectiveSourcePatch.Sources.ToDictionary(source => source.Adjective,
                source => (source.Owner.Name, source.Scope), StringComparer.Ordinal);

        private sealed class Projection
        {
            internal DescriptionBuilder Builder;
            internal DisplayNameAdjectives Adjectives;
            internal List<(int Start, int End, string Scope, string Owner, string Key)> Spans;
            internal int CoreStart = -1;
            internal int CoreEnd;
            internal bool AfterCore;
        }

        [ThreadStatic]
        private static Projection active;

        internal static bool HasArchivedText(GameObject item, string key)
            => TrySource(item, key, out var source)
                && ScopedStringLoadPatch.TryGet(source.Scope, key, out string word) && !string.IsNullOrEmpty(word)
                && ScopedStringLoadPatch.TryGet(source.Scope, Frame(key), out string frame) && !string.IsNullOrEmpty(frame);

        private static bool TrySource(GameObject item, string key, out (string Owner, string Scope) source)
            => Sources.TryGetValue(key, out source) && item?.GetStringProperty(WorldgenArchiveAdjectiveSourcePatch.SourcePrefix + key) == source.Owner;

        private static string Frame(string key) => "=before=" + key + "=after=";

        internal static string Render(DescriptionBuilder builder, GetDisplayNameEvent display)
        {
            var item = builder.Object;
            if (display.ForSort || display.ColorOnly || !QuestText.IsChinese
                || item?.GetPart<DisplayNameAdjectives>() is not DisplayNameAdjectives part
                || !part.AdjectiveDict.Any(adjective => HasArchivedText(item, adjective.Key)))
                return builder.ToString();

            var old = active;
            var projection = new Projection { Builder = builder, Adjectives = part };
            string rendered;
            active = projection;
            try { rendered = builder.ToString(); }
            finally { active = old; }

            // Resolve and sort use the original adjective keys. The rendered spans carry the text for each archived frame.
            if (builder.Count == 1 && builder.LastAdded is string key && part.AdjectiveDict.ContainsKey(key)
                && TrySource(item, key, out var source) && ScopedStringLoadPatch.TryGet(source.Scope, key, out string word)
                && !string.IsNullOrEmpty(word))
            {
                string compact = NativeParameterReplacers.StripRoundMarks(word);
                if (string.IsNullOrEmpty(builder.Color) && rendered == key)
                    return compact;
                string color = "{{" + builder.Color + "|";
                if (rendered == color + key + "}}")
                    return color + compact + "}}";
            }

            if (projection.Spans == null)
                return rendered;

            int end = projection.CoreEnd;
            string tail = rendered.Substring(projection.Spans[projection.Spans.Count - 1].End,
                end - projection.Spans[projection.Spans.Count - 1].End);
            for (int i = projection.Spans.Count - 1; i >= 0; i--)
            {
                var span = projection.Spans[i];
                int start = i == 0 ? projection.CoreStart : projection.Spans[i - 1].End;
                string before = rendered.Substring(start, span.Start - start);
                if (!ScopedStringLoadPatch.TryGet(span.Scope, Frame(span.Key), out string frame) || string.IsNullOrEmpty(frame))
                {
                    tail = before + span.Key + tail;
                    continue;
                }
                var replacement = NativeParameterReplacers.StripRoundMarks(frame).StartReplace()
                    .SetArgument("before", before, Silent: true).SetArgument("after", tail, Silent: true)
                    .SetArgument("subject", item, Silent: true).SetArgument("sourceId", span.Owner, Silent: true)
                    .SetArgument("blueprintId", item.Blueprint, Silent: true);
                if (span.Owner == nameof(FungusColonizedTemplate))
                    replacement.SetArgument("infectionBlueprintId", item.GetStringProperty(WorldgenArchiveAdjectiveSourcePatch.Infection), Silent: true);
                tail = replacement.ToString();
            }
            return rendered.Substring(0, projection.CoreStart) + tail + rendered.Substring(end);
        }

        internal static void AppendFragment(ref Utf16ValueStringBuilder text, string key, string projected, DescriptionBuilder builder)
        {
            var projection = active;
            if (projection?.Builder == builder && !projection.AfterCore)
            {
                if (projection.CoreStart < 0)
                    projection.CoreStart = text.Length;
                else if (builder[key] > 600)
                    projection.AfterCore = true;

                if (!projection.AfterCore)
                {
                    int end = text.Length + projected.Length;
                    if (projected == key && TrySource(builder.Object, key, out var source)
                        && projection.Adjectives.AdjectiveDict.ContainsKey(key))
                    {
                        if (projection.Spans == null)
                            projection.Spans = new List<(int, int, string, string, string)>();
                        projection.Spans.Add((text.Length, end, source.Scope, source.Owner, key));
                    }
                    projection.CoreEnd = end;
                }
            }
            text.Append(projected);
        }
    }
}
