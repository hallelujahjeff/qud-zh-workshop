namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using HistoryKit;
    using HarmonyLib;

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
