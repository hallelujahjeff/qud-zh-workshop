using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Genkit;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using HistoryKit;
using Newtonsoft.Json.Linq;
using XRL;
using XRL.Blueprints;
using XRL.Language;
using XRL.Rules;
using Strings = XRL.Language.Strings;
using XRL.World;
using XRL.World.Parts;

internal static partial class QuestPreviewProbe
{
    private static void VerifyNativeDescriptionDirectionArchive(bool chinese, string catalog)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        var locale = Blank<ModInfo>();
        locale.ID = ScopedStringLoadPatch.ModId;
        WithProbeStringLayer(chinese, () => new[] { standalone, catalog }, () =>
        {
            var spotter = CookbookObject("Fixture Direction Spotter", "fixture spotter");
            var target = CookbookObject("Fixture Direction Target", "fixture target");
            var zone = new Zone(4, 4) { ZoneID = "JoppaWorld.4.5.1.1.10" };
            spotter.Physics = new Physics { ParentObject = spotter, _CurrentCell = zone.GetCell(2, 2) };
            target.Physics = new Physics { ParentObject = target, _CurrentCell = zone.GetCell(2, 1) };
            string Direction(string frame) => frame.StartReplace().SetArgument("spotter", spotter).SetArgument("target", target).ToString();
            const string originalDirection = "=spotter.generalDirection:noHere#target=";
            const string reviewedDirection = "=spotter.generalDirection:noHere:reviewZhLocation#target=";
            string original = Direction(originalDirection);
            string compass = spotter.GetDirectionToward(target, General: true);
            string reviewed = Direction(reviewedDirection);
            Check(original.Length > 0 && reviewed == (chinese ? NativeParameterReplacers.AttributedPlace(compass) : original)
                && (!chinese || reviewed.EndsWith("边的", StringComparison.Ordinal)),
                "The native spotting direction lost its region marker or English fallback: " + reviewed);
            target.Physics._CurrentCell = spotter.CurrentCell;
            Check(Direction(originalDirection) == "" && Direction(reviewedDirection) == "",
                "The native spotting direction did not suppress the same cell.");

            const string raw = "Here lies a waydroid in unknowing slumber. Might a willing tinker give it life again?";
            const string localized = "一具路径机器人静静地躺着，仿佛陷入无知无觉的沉睡。会有哪位工匠愿意让它重新运转吗？";
            var description = new Description { _Short = raw };
            target.AddPart(description, DoRegistration: false);
            string Painted(string frame) => frame.StartReplace().SetArgument("creature", target).ToString();
            string shown = Painted("Figurine: =creature.description.very.short=");
            Check(shown.StartsWith("Figurine: " + (chinese ? localized : raw), StringComparison.Ordinal) && description._Short == raw,
                "The figurine consumed the wrong creature description: " + shown);
            description._Short = "{{W|custom figurine detail}}";
            Check(Painted("=creature.description.very.short=") == description._Short,
                "The figurine display changed its authored short description.");

            var form = new GameObjectBlueprint { Name = "Fixture Native Disguise" };
            form.Parts["Render"] = new GamePartBlueprint("Render")
            {
                Parameters = new Dictionary<string, string> { ["DisplayName"] = "{{M|opal fox}}" },
            };
            AccessTools.Field(typeof(GameObjectBlueprint), "_Seen").SetValue(form, true);
            target.SetStringProperty("OverrideIArticle", "an authored");
            const string disguiseKey = "=blueprint.disguise.name#parentObject=";
            string disguise = Strings._T("ModDisguise Disguise Appearance Description", disguiseKey)
                .SetArgument("blueprint", form).SetArgument("parentObject", target).ToString();
            string unreviewed = disguiseKey.StartReplace().SetArgument("blueprint", form).SetArgument("parentObject", target).ToString();
            Check(unreviewed == "an authored {{M|opal fox}}" && disguise == (chinese ? "{{M|opal fox}}" : unreviewed)
                && target.GetStringProperty("OverrideIArticle") == "an authored",
                "The native disguise template changed the original article or color data: " + disguise);
            Console.WriteLine("Archived native names: spotting directions, raw figurine descriptions and reviewed disguise articles.");
        }, locale, standaloneOnly: true);
    }

    private static void VerifyNativeMarkovParameters(bool chinese)
    {
        var oldRng = (Stat.Rand, Stat.Rnd, Stat.Rnd2, Stat.Rnd4, Stat.Rnd5, Calc.R);
        var oldHistory = HistoricStringExpander.nullHistory;
        var dreamer = CookbookObject("Fixture Markov Dreamer", "fixture dreamer");
        void BeginDraw(int seed)
        {
            Stat.ReseedFrom(seed);
            HistoricStringExpander.nullHistory = new History(0L, new Random(seed));
        }
        int[] State() => new[] { Stat.Rand.Next(), Stat.Rnd.Next(), Stat.Rnd2.Next(), Stat.Rnd4.Next(),
            Stat.Rnd5.Next(), Calc.R.Next(), HistoricStringExpander.nullHistory.r.Next() };
        (string Text, int[] State) Draw(string template, int seed)
        {
            BeginDraw(seed);
            string text = template.StartReplace().SetSubject(dreamer).ToString();
            return (text, State());
        }
        try
        {
            const string rawDream = "=MARKOVSENTENCE|trim|subject.dreamspeak=";
            const string reviewedDream = "=MARKOVSENTENCE:reviewZh|trim|subject.dreamspeak=";
            var original = Draw(rawDream, 41);
            var reviewed = Draw(reviewedDream, 41);
            Check(original.State.SequenceEqual(reviewed.State) && (chinese
                    ? reviewed.Text.StartsWith("{{c|", StringComparison.Ordinal) && Regex.IsMatch(reviewed.Text, @"[\u3400-\u9fff]")
                    : reviewed.Text == original.Text),
                "The original dream voice lost its color, reviewed prose, or random draw: " + reviewed.Text);

            var corpus = MarkovBook.CorpusData[MarkovTitleText.CorpusFile];
            const string seed = "=markovSeed:is:1=";
            string reviewedSeed = chinese ? "=markovSeed:is:1:reviewZh|reviewZhMarkov=" : "=markovSeed:is:1:reviewZh=";
            var seedRaw = Draw(seed, 53);
            var seedReview = Draw(reviewedSeed, 53);
            Check(seedRaw.State.SequenceEqual(seedReview.State) && (chinese
                    ? seedReview.Text == MarkovSentenceText.PresentLimited(corpus, seedRaw.Text, 1)
                        && seedReview.Text.Length > 0 && seedReview.Text.Length < MarkovSentenceText.Present(corpus, seedRaw.Text).Length
                    : seedReview.Text == seedRaw.Text),
                "The native seeded phrase changed its random draw or ignored the reviewed word limit: " + seedReview.Text);
            Console.WriteLine("Archived Markov parameters: native dream voice, seeded token cap and original random draws.");

            var rawParagraph = Draw("=MARKOVPARAGRAPH|trim|subject.dreamspeak=", 67);
            var reviewedParagraph = Draw("=MARKOVPARAGRAPH:reviewZh|trim|subject.dreamspeak=", 67);
            Check(rawParagraph.State.SequenceEqual(reviewedParagraph.State) && (chinese
                ? reviewedParagraph.Text.StartsWith("{{c|", StringComparison.Ordinal) && HasChinese(reviewedParagraph.Text)
                    && reviewedParagraph.Text.Count(ch => ch is '。' or '！' or '？') >= 2
                : reviewedParagraph.Text == rawParagraph.Text), "The original dream paragraph lost its language, sentences or draws.");
            Console.WriteLine("Markov dream paragraph archive: original generation and draws, complete reviewed paragraph and color.");

            int tattooChoices = 0;
            int noFragments = 0;
            for (int index = 0; index < 12; index++)
            {
                BeginDraw(index);
                string start = MarkovChain.GenerateSeedFromWord(corpus, Grammar.GetWeightedStartingArticle());
                string fragment = MarkovChain.GenerateFragment(corpus, start, Stat.Random(1, 5));
                int[] originalState = State();
                if (fragment == null)
                {
                    noFragments++;
                    Check(start.Contains('.'), "A stock tattoo unexpectedly lacked a fragment: " + start);
                    if (chinese)
                    {
                        var empty = Draw("=markovTattoo:reviewZh|initLower=", index);
                        Check(empty.Text == "" && empty.State.SequenceEqual(originalState),
                            "The empty reviewed tattoo changed the original draws or emitted a placeholder.");
                    }
                    continue;
                }
                string expected = "=fragment|initLower=".StartReplace()
                    .SetArgument("fragment", Grammar.RemoveBadTitleEndingWords(fragment)).ToString();
                var originalTattoo = Draw("=markovTattoo|initLower=", index);
                var reviewedTattoo = Draw("=markovTattoo:reviewZh|initLower=", index);
                Check(originalTattoo.Text == expected && originalTattoo.State.SequenceEqual(originalState)
                    && originalTattoo.State.SequenceEqual(reviewedTattoo.State) && (chinese || reviewedTattoo.Text == originalTattoo.Text),
                    "The tattoo fragment changed its stock draws or English text.");
                if (HasChinese(reviewedTattoo.Text) && reviewedTattoo.Text != originalTattoo.Text)
                    tattooChoices++;
            }
            Check(noFragments is > 0 and < 12, "The stock seeds did not exercise both tattoo outcomes.");
            Check(!chinese || tattooChoices > 0, "The real tattoo template did not project any sampled name fragment.");
            Console.WriteLine("Markov tattoo archive: original fragment selection, reviewed titles and English fallback.");

            (string Text, int[] State) Adjective(string frame)
            {
                Stat.ReseedFrom(83);
                HistoricStringExpander.nullHistory = new History(0L, new Random(83));
                string text = frame.StartReplace().SetArgument("root", "willow").ToString();
                return (text, new[] { Stat.Rand.Next(), Stat.Rnd.Next(), HistoricStringExpander.nullHistory.r.Next() });
            }
            var ordinary = Adjective("=root.adjectify=");
            var tagged = Adjective("=root.adjectify:reviewZh=");
            Check(ordinary.State.SequenceEqual(tagged.State) && tagged.Text == (chinese ? "willow" : ordinary.Text),
                "Village item adjective generation changed its original suffix draw.");
            Console.WriteLine("Village adjective archive: native tagged root, suffix draw and untouched English.");

            var filters = HistoricSpice.root?["nativeTemplateReview"]?["textFilters"] as JObject;
            foreach (string filter in new[] { "angry", "fish" })
            {
                string[] pool = filters?[filter]?.Values<string>().Distinct().ToArray() ?? Array.Empty<string>();
                const string phrase = "one two three four five six seven eight nine ten. eleven twelve thirteen fourteen fifteen sixteen";
                string frame = "=text|" + filter + "=";
                bool shown = false;
                for (int index = 0; index < 16; index++)
                {
                    var renderedFilter = DrawFilter(frame, phrase, index);
                    if (!chinese)
                    {
                        Check(!HasChinese(renderedFilter.Text), "The English text filter used localized noise.");
                        continue;
                    }
                    JToken reviewedPool = filters?[filter];
                    Check(reviewedPool != null && pool.Length > 0, "The bundled filter pool was unavailable: " + filter);
                    try
                    {
                        filters.Remove(filter);
                        var stock = DrawFilter(frame, phrase, index);
                        Check(renderedFilter.State.SequenceEqual(stock.State), "The localized text filter changed the original random draws: " + filter);
                    }
                    finally
                    {
                        filters[filter] = reviewedPool;
                    }
                    shown |= pool.Any(text => renderedFilter.Text.Contains(text, StringComparison.Ordinal));
                }
                Check(!chinese || shown, "The native text filter did not emit a reviewed sound: " + filter);
                Console.WriteLine(filter == "angry"
                    ? "Angry text archive: reviewed spice pool, original sentence draws and English fallback."
                    : "Aquatic voice archive: reviewed sound pool, original insertion draws and English fallback.");
            }
            VerifyLallatedTextFilter(chinese, filters);

            (string Text, int[] State) DrawFilter(string frame, string phrase, int seed)
            {
                Stat.ReseedFrom(seed);
                HistoricStringExpander.nullHistory = new History(0L, new Random(seed));
                string text = frame.StartReplace().SetArgument("text", phrase).ToString();
                return (text, new[] { Stat.Rand.Next(), Stat.Rnd.Next(), HistoricStringExpander.nullHistory.r.Next() });
            }
        }
        finally
        {
            (Stat.Rand, Stat.Rnd, Stat.Rnd2, Stat.Rnd4, Stat.Rnd5, Calc.R) = oldRng;
            HistoricStringExpander.nullHistory = oldHistory;
        }
    }

    private static void VerifyLallatedTextFilter(bool chinese, JObject filters)
    {
        const string phrase = "The original sentence stays intact.";
        const string noises = "sniff,click";
        JToken reviewed = filters?["lallated"];
        string[] voices = reviewed?.Values<string>().SelectMany(frame => noises.Split(',').Select(noise =>
            frame.Replace("=text=", phrase).Replace("=noise=", noise))).ToArray() ?? Array.Empty<string>();
        (string Text, int[] State) Draw(int seed, bool inline)
        {
            Stat.ReseedFrom(seed);
            HistoricStringExpander.nullHistory = new History(0L, new Random(seed));
            string text = inline ? "=text|lallated:sniff,click=".StartReplace().SetArgument("text", phrase).ToString()
                : TextFilters.Filter(phrase, "Lallated", noises);
            return (text, new[] { Stat.Rand.Next(), Stat.Rnd.Next(), HistoricStringExpander.nullHistory.r.Next() });
        }
        bool changed = false;
        for (int seed = 0; seed < 16; seed++)
        {
            var display = Draw(seed, inline: false);
            var inline = Draw(seed, inline: true);
            Check(display.Text == inline.Text && display.State.SequenceEqual(inline.State) && display.Text.Contains(phrase),
                "The configured voice and inline noise selected different draws or lost the source sentence.");
            if (!chinese)
            {
                Check(!display.Text.Contains("……"), "The English domestic voice used the Chinese frame.");
                continue;
            }
            Check(reviewed != null && voices.Contains(display.Text), "The native domestic voice did not use the indexed phrase pool.");
            try
            {
                filters.Remove("lallated");
                var original = Draw(seed, inline: false);
                Check(display.State.SequenceEqual(original.State), "The localized voice changed its noise or frame draw.");
                changed |= display.Text != original.Text;
            }
            finally
            {
                filters["lallated"] = reviewed;
            }
        }
        Check(!chinese || changed, "The domestic voice fixture did not exercise a translated punctuation frame.");
        Console.WriteLine("Lallated voice archive: native configured filter and inline noise, same spice and noise draws, source text and English fallback.");
    }
}
