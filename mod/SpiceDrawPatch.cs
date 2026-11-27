namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using HistoryKit;
    using HarmonyLib;
    using Newtonsoft.Json.Linq;

    internal sealed class SpiceDraws
    {
        private readonly Dictionary<string, Queue<(int Min, int Max, int Index)>> pools
            = new Dictionary<string, Queue<(int, int, int)>>();
        private readonly Func<string, bool> allowUndrawnPool;
        private int seed = 17;
        private Random replay;
        private bool mismatch;

        internal SpiceDraws(Func<string, bool> allowUndrawnPool = null) => this.allowUndrawnPool = allowUndrawnPool;

        internal bool Recorded => pools.Count > 0;
        internal bool Replaying => replay != null;
        internal bool ReplayedExactly => replay != null && !mismatch && pools.Values.All(choices => choices.Count == 0);
        internal Random BeginReplay() => replay = new Random(seed);

        internal Random ForPool(Random original, string pool) => new PoolRandom(this, original, pool);

        private sealed class PoolRandom : Random
        {
            private readonly SpiceDraws draws;
            private readonly Random source;
            private readonly string pool;

            internal PoolRandom(SpiceDraws draws, Random source, string pool) : base(0)
            {
                this.draws = draws;
                this.source = source;
                this.pool = pool;
            }

            public override int Next(int minValue, int maxValue) => draws.Next(pool, source, minValue, maxValue);
        }

        private int Next(string pool, Random original, int min, int max)
        {
            if (replay != null)
            {
                if (pools.TryGetValue(pool, out var recorded) && recorded.Count > 0)
                {
                    var draw = recorded.Dequeue();
                    if (draw.Min == min && draw.Max == max)
                        return draw.Index;
                }
                if (recorded != null || allowUndrawnPool?.Invoke(pool) != true)
                    mismatch = true;
                return replay.Next(min, max);
            }
            int index = original.Next(min, max);
            seed = unchecked(seed * 31 + index);
            if (!pools.TryGetValue(pool, out var choices))
                pools[pool] = choices = new Queue<(int, int, int)>();
            choices.Enqueue((min, max, index));
            return index;
        }
    }

    [HarmonyPatch(typeof(HistoricStringExpander), "InternalExpandQuery")]
    internal static class ReviewedSpiceFallbackArchivePatch
    {
        [HarmonyPriority(Priority.First)]
        private static void Prefix(ref string[] parts, HistoricEntitySnapshot entity, IDictionary<string, string> vars)
        {
            if (!QuestText.IsChinese || parts.Length < 3 || parts[0] != "spice" || parts[1] != "nativeTemplateReview")
                return;

            JObject stock = HistoricSpice.root;
            var review = At(stock, "nativeTemplateReview");
            if (review != null && !UsesStock(parts, entity, vars, stock, review))
                return;

            // Keep the same resolver, bindings, selection and random source for the original pool.
            var native = new string[parts.Length - 1];
            native[0] = parts[0];
            Array.Copy(parts, 2, native, 1, parts.Length - 2);
            parts = native;
        }

        private static bool UsesStock(string[] parts, HistoricEntitySnapshot entity, IDictionary<string, string> vars,
            JObject stock, JToken review)
        {
            string group = parts[2];
            string selector = parts.Length > 3 ? parts[3] : null;
            string Bound(string key)
                => key != null && vars != null && vars.TryGetValue(key, out string value) ? value : null;
            bool StockEntry(JToken original, JToken localized, string key)
                => At(localized, key) == null && At(original, key) != null;

            switch (group)
            {
                case "cooking" when parts.Length == 5 && selector == "ingredient":
                    return At(At(At(review, group), "terrain"), Bound("$terrain")) == null;
                case "elements" or "itemTypes" when parts.Length > 4 && selector?.StartsWith("$", StringComparison.Ordinal) == true:
                    return StockEntry(At(stock, group), At(review, group), Bound(selector));
                case "friendOrFoe" when parts.Length > 4:
                    return StockEntry(At(stock, group), At(review, group), Bound(selector) ?? selector);
                case "tombstones" when parts.Length > 5 && selector == "cryptPlaque":
                    return StockEntry(At(At(stock, group), selector), At(At(review, group), selector), Bound(parts[4]) ?? parts[4]);
                case "tombstones" when parts.Length == 5 && selector == "urnIntroByFaction":
                    return StockEntry(At(At(stock, group), selector), At(At(review, group), selector), Bound("$faction"));
                case "entity@siteTopology1" or "entity@siteTopology2" when parts.Length == 4:
                    return entity != null && entity.properties.TryGetValue(group.Substring(6), out string topology)
                        && StockEntry(stock, review, topology);
                default:
                    return false;
            }
        }

        private static JToken At(JToken node, string key) => key == null ? null : (node as JObject)?[key];
    }

    [HarmonyPatch(typeof(HistoricStringExpander), "InternalExpandQuery")]
    internal static class ScopedSpiceDrawPatch
    {
        [ThreadStatic] internal static SpiceDraws Annal;

        private static void Prefix(string[] parts, History history, IDictionary<string, string> vars, ref Random R)
        {
            var log = Annal;
            if (log == null && (RecipeNames.Active == null || !RecipeNames.Active.Reading))
                return;
            if (parts.Length < 2)
                return;
            int start = parts[0] == "spice" && parts[1] == "nativeTemplateReview" ? 2 : 1;
            if (log == null)
            {
                if (parts.Length <= start + 2 || parts[0] != "spice" || parts[start] != "cooking"
                    || parts[start + 1] != "recipeNames" || parts[^1] != "!random")
                    return;
                log = RecipeNames.Active.Choices;
            }
            R ??= history?.r ?? HistoricStringExpander.nullHistory?.r;
            if (R == null)
                return;
            string path = parts[0] + "." + string.Join(".", parts.Skip(start)
                .Select(piece => piece != null && vars != null && vars.TryGetValue(piece, out string bound) ? bound : piece));
            R = log.ForPool(R, path);
        }
    }
}
