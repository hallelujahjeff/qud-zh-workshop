using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HallelujahJeff.QudZhWorkshopProbe;
using HarmonyLib;
using XRL;
using XRL.Language;
using XRL.World;
using XRL.World.Parts;

internal static partial class QuestPreviewProbe
{
    private static void VerifyArchiveNameProjection(bool chinese, string catalog)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        var locale = Blank<ModInfo>();
        locale.ID = ScopedStringLoadPatch.ModId;
        WithProbeStringLayer(chinese, () => new[] { standalone, catalog }, () =>
        {
            const string sourceName = "untranslated replacement object";
            var holder = CookbookObject("fixture-description-holder", "holder");
            var source = CookbookObject("fixture-description-source", sourceName);
            const string localized = "替代物件";
            if (chinese)
                ScopedStringLoadPatch.Add("QudNativeReview Item Name " + source.Blueprint, sourceName, localized, null);
            var display = new GetDisplayNameEvent { Object = holder, Visible = true, AsIfKnown = true };
            var builder = display.DB;
            builder.Object = holder;
            builder.AddBase(holder.DisplayNameBase);
            GetDisplayNameEvent.ReplaceFor(source, display, source.DisplayNameBase);
            Check(builder.PrimaryBase == sourceName && builder.Object == holder
                && builder.ToString() == (chinese ? localized : sourceName),
                "An actual replacement changed its raw name, display owner or reviewed lookup.");
            builder.AddMark("{{C|fixture mark}}");
            Check(builder.ToString().Contains(chinese ? localized : sourceName, StringComparison.Ordinal)
                && builder.ToString().Contains("{{C|fixture mark}}", StringComparison.Ordinal),
                "A multi-fragment replacement lost the source or a color span.");
            builder.Clear();
            builder.AddBase(sourceName);
            Check(builder.ToString() == sourceName, "A cleared builder kept the previous replacement identity.");
            display.ForSort = true;
            GetDisplayNameEvent.ReplaceFor(source, display, sourceName);
            Check(builder.ToString() == sourceName, "The sort path used a localized replacement display.");

            const string figurineName = "{{w|copper}} a baboon hero figurine";
            var figurine = CookbookObject("fixture-baboon-figurine", figurineName);
            figurine.AddPart(new RandomFigurine { Creature = "Baboon Hero 1", Material = "copper" });
            builder.Reset();
            display.ForSort = false;
            builder.Object = holder;
            builder.AddBase(holder.DisplayNameBase);
            GetDisplayNameEvent.ReplaceFor(figurine, display, figurineName);
            Check(builder.PrimaryBase == figurineName && builder.ToString() == (chinese ? "{{w|铜制}}狒狒英雄小像" : figurineName),
                "A generated figurine replacement lost its original name, translated subject, or material color.");
            figurine.SetIntProperty("Renamed", 1);
            Check(builder.ToString() == figurineName, "A renamed figurine received the default generated name.");

            builder.Reset();
            display.ForSort = false;
            builder.AddBase("fixture traveler");
            ArchiveNameProjection.RememberTitle(display, "Zulu", "甲");
            ArchiveNameProjection.RememberTitle(display, "Alpha", "乙");
            display.AddTitle("Zulu", 0);
            display.AddTitle("Alpha", 0);
            var resolve = AccessTools.DeclaredMethod(typeof(DescriptionBuilder), "ResolveTitles");
            resolve.Invoke(builder, null);
            const string context = "DescriptionBuilder Multiple Titles Clause";
            const string key = ", =titles.andList:noSerial=";
            string Format(params string[] names) => Strings._T(context, key)
                .SetArgument("titles", new List<string>(names)).ToString();
            string raw = Format("Alpha", "Zulu");
            string shown = chinese ? Format("乙", "甲") : raw;
            Check(builder.ContainsKey(raw) && !builder.ContainsKey("Zulu") && builder.ToString().Contains(shown, StringComparison.Ordinal),
                "A grouped title changed the original order or the raw clause key.");
            builder.Remove(raw);
            Check(ArchiveNameProjection.Title(builder, raw) == raw, "Removing a title kept a stale display group.");
            ArchiveNameProjection.RememberTitle(display, "Zulu", "甲");
            display.AddTitle("Zulu", 0);
            resolve.Invoke(builder, null);
            string single = builder.Keys.Single(k => k != "fixture traveler");
            if (chinese)
                Check(ArchiveNameProjection.Title(builder, single).Contains("甲", StringComparison.Ordinal),
                    "The single native title frame did not use its reviewed value.");
            builder.Clear();
            Check(ArchiveNameProjection.Title(builder, single) == single, "A pooled builder kept the title group after Clear.");
        }, locale, standaloneOnly: true);
        Console.WriteLine("Replacement and titles archive: original source, raw sort keys, grouped title order and builder lifecycle.");
    }
}
