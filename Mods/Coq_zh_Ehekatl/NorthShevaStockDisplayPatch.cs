using HarmonyLib;
using XRL.Language;
using XRL.World;
using XRL.World.Parts;

namespace HallelujahJeff.QudZhWorkshopProbe
{
    internal static class NorthShevaStockDisplay
    {
        private const string Scope = "QudL10n.WorldExploration.NorthShevaStock.";

        internal static string Present(GameObject item, string raw, string part, string field)
        {
            if (LanguageLoader.ActiveLanguage != "zh" || string.IsNullOrEmpty(raw)
                || item?.Blueprint is not string id || item.GetBlueprint(UseDefault: false) is not { } blueprint
                || blueprint.GetTag("Terrain") != "NorthSheva"
                || !ScopedStringLoadPatch.TryGet(Scope + id, field, out string stock) || raw != stock)
                return raw;

            // The active blueprint has the current translation, even if this instance was saved in English.
            return blueprint.GetPartParameter(part, field, raw);
        }
    }

    [HarmonyPatch(typeof(GetDisplayNameEvent), nameof(GetDisplayNameEvent.GetFor))]
    internal static class NorthShevaStockNamePatch
    {
        private static void Prefix(GameObject Object, ref string Base, bool ColorOnly, bool ForSort)
        {
            if (ColorOnly || ForSort || Base == null || Base != Object?.Render?.DisplayName)
                return;

            string display = NorthShevaStockDisplay.Present(Object, Base, "Render", "DisplayName");
            if (display != Base && Object.GetIntProperty("Renamed") == 0)
                Base = display;
        }
    }

    [HarmonyPatch(typeof(GetShortDescriptionEvent), nameof(GetShortDescriptionEvent.FromPool),
        new[] { typeof(GameObject), typeof(string), typeof(string), typeof(bool) })]
    internal static class NorthShevaStockDescriptionPatch
    {
        private static void Prefix(GameObject Object, ref string Base)
        {
            if (Base == Object?.GetPart<Description>()?._Short)
                Base = NorthShevaStockDisplay.Present(Object, Base, "Description", "Short");
        }
    }
}
