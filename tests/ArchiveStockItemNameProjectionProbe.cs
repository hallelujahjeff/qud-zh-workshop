using System.IO;
using HallelujahJeff.QudZhWorkshopProbe;
using XRL;
using XRL.World;

internal static partial class QuestPreviewProbe
{
    private static void VerifyArchiveStockItemNameProjection(bool chinese, string catalog)
    {
        string standalone = Path.Combine(Path.GetDirectoryName(catalog), "QudZhBase.Strings.zh.xml");
        if (!File.Exists(standalone))
            return;
        var locale = Blank<ModInfo>();
        locale.ID = ScopedStringLoadPatch.ModId;
        WithProbeStringLayer(chinese, () => new[] { standalone, catalog }, () =>
        {
            const string chineseRaw = "{{Y|精密力车床}}";
            const string englishRaw = "{{Y|precision force lathe}}";
            const string localized = "{{Y|精密力场车床}}";
            string raw = chinese ? chineseRaw : englishRaw;
            string expected = chinese ? localized : raw;
            var stock = CookbookObject("PrecisionForceLathe", raw);
            var other = CookbookObject("FixtureOtherLathe", raw);

            string Display(GameObject item, bool sort = false)
                => GetDisplayNameEvent.GetFor(item, raw, AsIfKnown: true, ForSort: sort,
                    WithoutTitles: true, BaseOnly: true);

            Check(Display(stock) == expected && Display(stock, sort: true) == raw && Display(other) == raw
                && stock.Blueprint == "PrecisionForceLathe" && stock.Render.DisplayName == raw,
                "The visible stock name lost its exact blueprint or original display and sort key.");

            var display = new GetDisplayNameEvent { Object = stock, Visible = true, AsIfKnown = true };
            var builder = display.DB;
            builder.Object = stock;
            builder.AddBase(raw);
            Check(builder.Count == 1 && CodaMechanicalGolemArchivePatch.Render(builder, display) == expected,
                "The single-fragment name without an outer color lost its archive projection.");
            builder.Color = "C";
            Check(CodaMechanicalGolemArchivePatch.Render(builder, display) == "{{C|" + expected + "}}"
                && builder.ToString() == "{{C|" + raw + "}}",
                "The colored single-fragment name lost its original span or leaked the active display scope.");

            stock.SetIntProperty("Renamed", 1);
            Check(Display(stock) == raw, "An authored stock name was overwritten by the default reviewed entry.");
        }, locale, standaloneOnly: true);
        System.Console.WriteLine("Archived single-fragment names: exact published blueprint labels, original colors, sort and custom fallback.");
    }
}
