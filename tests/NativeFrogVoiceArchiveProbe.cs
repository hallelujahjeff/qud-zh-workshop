using System;
using System.Linq;
using Genkit;
using HistoryKit;
using Newtonsoft.Json.Linq;
using XRL.Rules;
using XRL.World.Text.Delegates;

internal static partial class QuestPreviewProbe
{
    private static void VerifyNativeFrogVoiceArchive(bool chinese)
    {
        var root = HistoricSpice.root;
        var oldStock = root["textFilters"];
        var oldReview = root["nativeTemplateReview"];
        var oldHistory = HistoricStringExpander.nullHistory;
        var oldRng = (Stat.Rand, Stat.Rnd, Stat.Rnd2, Stat.Rnd4, Stat.Rnd5, Calc.R);
        const string raw = "Alpha beta gamma =protected words here= delta *quiet words here* epsilon eta theta iota kappa lambda.";
        const string stockCry = "{{emote|*croak*}}";
        const string reviewedCry = "{{emote|*咯*}}";
        (string Text, int[] State) Render(int seed, Action<VariableContext> action)
        {
            Stat.ReseedFrom(seed);
            HistoricStringExpander.nullHistory = new History(0L, new Random(seed));
            var context = new VariableContext();
            context.Value.Append(raw);
            action(context);
            return (context.Value.ToString(), new[] { Stat.Rand.Next(), Stat.Rnd.Next(), Stat.Rnd2.Next(), Stat.Rnd4.Next(),
                Stat.Rnd5.Next(), Calc.R.Next(), HistoricStringExpander.nullHistory.r.Next() });
        }

        try
        {
            root["textFilters"] = new JObject { ["frog"] = new JArray(stockCry) };
            root["nativeTemplateReview"] = new JObject
            {
                ["textFilters"] = new JObject { ["frog"] = new JArray(reviewedCry) },
            };
            bool inserted = false;
            for (int seed = 0; seed < 32; seed++)
            {
                var original = Render(seed, context => PostProcessors.RNGWordInsert(context,
                    () => HistoricStringExpander.Expand("spice.textFilters.frog.!random"), 9));
                var shown = Render(seed, PostProcessors.Frog);
                Check(shown.Text == (chinese ? original.Text.Replace(stockCry, reviewedCry) : original.Text)
                    && original.State.SequenceEqual(shown.State)
                    && shown.Text.Contains("=protected words here=") && shown.Text.Contains("*quiet words here*"),
                    "The original frog filter changed its nine-percent draw or insertion positions: " + shown.Text);
                inserted |= original.Text.Contains(stockCry);
            }
            Check(inserted, "The native frog voice probe missed the insertion path.");
            root.Remove("nativeTemplateReview");
            var fallback = Render(5, PostProcessors.Frog);
            var baseline = Render(5, context => PostProcessors.RNGWordInsert(context,
                () => HistoricStringExpander.Expand("spice.textFilters.frog.!random"), 9));
            Check(fallback.Text == baseline.Text && fallback.State.SequenceEqual(baseline.State), "Missing reviewed frog data changed the stock filter.");
            Console.WriteLine("Archived frog voice: reviewed pool, original nine-percent draws, protected spans and fallback.");
        }
        finally
        {
            if (oldStock == null)
                root.Remove("textFilters");
            else
                root["textFilters"] = oldStock;
            if (oldReview == null)
                root.Remove("nativeTemplateReview");
            else
                root["nativeTemplateReview"] = oldReview;
            HistoricStringExpander.nullHistory = oldHistory;
            (Stat.Rand, Stat.Rnd, Stat.Rnd2, Stat.Rnd4, Stat.Rnd5, Calc.R) = oldRng;
        }
    }
}
