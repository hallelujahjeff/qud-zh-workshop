using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ConsoleLib.Console;
using Genkit;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using Newtonsoft.Json.Linq;
using XRL;
using XRL.Blueprints;
using XRL.Collections;
using XRL.Core;
using XRL.Language;
using XRL.Liquids;
using XRL.Rules;
using Strings = XRL.Language.Strings;
using XRL.World;
using XRL.World.Parts;
using XRL.World.Text.Delegates;

internal static partial class QuestPreviewProbe
{
    private static void VerifyNativeKeyAndNumberArchive(bool chinese, string catalog)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        var locale = Blank<ModInfo>();
        locale.ID = ScopedStringLoadPatch.ModId;
        WithProbeStringLayer(chinese, () => new[] { standalone, catalog }, () =>
        {
            var key = AccessTools.DeclaredMethod(typeof(VariableReplacers), nameof(VariableReplacers.CommandKey));
            var adapter = AccessTools.DeclaredMethod(typeof(LongCommandKeyArchivePatch), nameof(LongCommandKeyArchivePatch.TryDisplay));
            Check(PatchProcessor.GetCurrentInstructions(key).Count(op => op.Calls(adapter)) == 1,
                "The stock long key label did not reach its availability and all-bindings formatter.");
            const string two = "{{W|Ctrl+A}} {{y|or}} {{W|F2}}";
            Check(LongCommandKeyArchivePatch.TryDisplay(two, true, out string all) == chinese
                && (!chinese || all == Markup.Color("keybind", "{{W|Ctrl+A}} {{y|或}} {{W|F2}}"))
                && !LongCommandKeyArchivePatch.TryDisplay(two, false, out _)
                && !LongCommandKeyArchivePatch.TryDisplay("Keyboard 1", true, out _),
                "The native long key adapter changed a key, color, or unscoped binding.");
            foreach (var (binding, display) in new[] {
                ((string)null, "未绑定"), ("{{K|<nothing bound to this command>}}", "未绑定"), ("NEEDUICONTEXT", "按键暂不可用"),
            })
                Check(LongCommandKeyArchivePatch.TryDisplay(binding, false, out string shown) == chinese
                    && (!chinese || shown == Markup.Color("K", display + StatusMark)),
                    "The long key did not use the shared availability value: " + shown);

            const string quills = "Quills ActivatedAbility Name";
            const string raw = "=abilityName= [=quillsAmount.things#quillsSingular#quillsName= left]";
            foreach (int count in new[] { 1, 2 })
            {
                string report = Strings._T(quills, raw).SetArgument("abilityName", "Quill Fling").SetArgument("quillsAmount", count)
                    .SetArgument("quillsSingular", "棘刺").SetArgument("quillsName", "棘刺").ToString();
                Check(report == (chinese ? $"Quill Fling [剩余 {count} 根棘刺]" : $"Quill Fling [{count} 棘刺 left]"),
                    "The original quill ability quantity did not use its classifier: " + report);
                if (chinese)
                {
                    var ability = new ActivatedAbilityEntry
                    {
                        Command = "CommandQuillFling",
                        DisplayName = $"Quill Fling [剩余 {count} 根" + (count == 1 ? "quill]" : "quills]"),
                    };
                    Check(AbilityStatusText.AbilityName(ability) == $"飞羽弹射［剩余 {count} 根棘刺］",
                        "The ability list exposed a transitional quill label.");
                }
            }
            Check("=n.things:reviewZhQuills#word=".StartReplace().SetArgument("n", 2).SetArgument("word", "coil").ToString()
                == (chinese ? "2 根coils" : "2 coils"), "The reviewed classifier changed the stock fallback plural.");

            var originalCore = XRLCore.Core;
            var core = Blank<XRLCore>();
            var game = core.Game = Blank<XRLGame>();
            var liquids = AccessTools.DeclaredField(typeof(LiquidVolume), "_Liquids");
            object originalLiquids = liquids.GetValue(null);
            try
            {
                XRLCore.Core = core;
                var water = new BaseLiquid { ID = "water", Blueprint = Blank<LiquidBlueprint>() };
                water.Blueprint.DisplayName = "{{B|淡水}}";
                var honey = new BaseLiquid { ID = "honey", Blueprint = Blank<LiquidBlueprint>() };
                honey.Blueprint.DisplayName = "{{Y|蜂蜜}}";
                liquids.SetValue(null, new StringMap<BaseLiquid> { ["water"] = water, ["honey"] = honey });
                game.StringGameState = new Dictionary<string, string> { ["GlotrotCure2"] = "honey", ["MonochromeCure"] = "water" };
                Check("=GR2=/=MC1=".StartReplace().ToString() == (chinese ? "蜂蜜/淡水" : "honey/water")
                    && game.GetStringGameState("GlotrotCure2") == "honey" && game.GetStringGameState("MonochromeCure") == "water",
                    "The two additional cure variables changed saved liquid IDs or kept color markup.");
                game.StringGameState["MonochromeCure"] = "fixture liquid";
                game.StringGameState.Remove("GlotrotCure2");
                string absent = "=GR2=/=MC1=".StartReplace().ToString();
                Check(absent == "/fixture liquid", "An absent cure key or unrecognized liquid changed the native fallback: " + absent);
                game.StringGameState["GlotrotCure2"] = null;
                string unset = "=GR2=/=MC1=".StartReplace().ToString();
                Check(unset == "*GLOTROT CURE LIQUID 2 MISSING*/fixture liquid",
                    "An explicitly unset cure did not use its original default: " + unset);
                core.Game = null;
                string withoutGame = "=GR2=/=MC1=".StartReplace().ToString();
                Check(withoutGame == "*GLOTROT CURE LIQUID 2 MISSING*/*MONOCHROME CURE MISSING*",
                    "The two cure variables lost their original no-game defaults: " + withoutGame);
            }
            finally
            {
                XRLCore.Core = originalCore;
                liquids.SetValue(null, originalLiquids);
            }
            Console.WriteLine("Archived native formatting: long key bindings, stock quill amount, and both additional cure liquids.");
        }, locale, standaloneOnly: true);
    }

    private static void VerifyNativeGraffitiObfuscation(bool chinese, string gameData)
    {
        const string graffiti = "Graffiti Text";
        const string rawFrame = "=markovShort:18|obfuscate=";
        const string originalColor = "W";
        var oldRng = (Stat.Rand, Stat.Rnd, Stat.Rnd2, Stat.Rnd4, Stat.Rnd5, Calc.R);
        var palette = AccessTools.Field(typeof(ColorUtility), "CharToColorStringCache");
        object previousPalette = palette.GetValue(null);
        (string Text, int[] State) Draw(int seed, Func<string> render)
        {
            Stat.ReseedFrom(seed);
            return (render(), new[] { Stat.Rand.Next(), Stat.Rnd.Next(), Stat.Rnd2.Next(), Stat.Rnd4.Next(),
                Stat.Rnd5.Next(), Calc.R.Next() });
        }

        try
        {
            bool foundVisible = false, foundErased = false;
            for (int seed = 1; seed <= 96 && !(foundVisible && foundErased); seed++)
            {
                var raw = Draw(seed, () => "=markovShort:18=".StartReplace().ToString());
                var native = Draw(seed, () => rawFrame.StartReplace().ToString());
                var shown = Draw(seed, () => Strings._T(graffiti, rawFrame).ToString());
                bool erased = raw.Text.Length != native.Text.Length;
                Check(shown.State.SequenceEqual(native.State)
                    && (chinese && !erased ? HasChinese(shown.Text) : shown.Text == native.Text),
                    "Graffiti changed the original random draw, invisible result, or the readable display: " + shown.Text);
                foundVisible |= !erased;
                foundErased |= erased;
            }
            Check(foundVisible && foundErased, "The stock graffiti fixtures missed a damage outcome.");
            var stockColors = (JObject)JObject.Parse(File.ReadAllText(Path.Combine(gameData, "Display.txt")))["colors"];
            palette.SetValue(null, stockColors.Properties().ToDictionary(entry => entry.Name[0], entry => "&" + entry.Name));
            var wall = CookbookObject("Fixture Graffiti Wall", "fixture wall");
            wall.Render.ColorString = "&" + originalColor;
            var inscription = new Graffitied { ParentObject = wall };
            string chosenColor = null;
            var expected = Draw(41, () =>
            {
                chosenColor = Crayons.GetRandomColorExcept(color => color == originalColor);
                return Strings._T(graffiti, rawFrame).ToString();
            });
            var produced = Draw(41, () =>
            {
                inscription.Graffiti(wall);
                return inscription.Text;
            });
            Check(produced.Text != null && produced.Text == expected.Text && produced.State.SequenceEqual(expected.State)
                && wall.Render.GetForegroundColor() == chosenColor && wall.GetIntProperty("HasGraffiti") == 1,
                "The original graffiti producer changed its color, text, property or random state.");
            Console.WriteLine("Archived graffiti: native short sentence, readable and erased draws, and unchanged random state.");
        }
        finally
        {
            palette.SetValue(null, previousPalette);
            (Stat.Rand, Stat.Rnd, Stat.Rnd2, Stat.Rnd4, Stat.Rnd5, Calc.R) = oldRng;
        }
    }
}
