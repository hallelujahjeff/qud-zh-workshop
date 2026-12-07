using HarmonyLib;
using XRL.UI;

namespace HallelujahJeff.QudZhWorkshopProbe
{
    [HarmonyPatch(typeof(Options), nameof(Options.GetOption), new[] { typeof(string), typeof(string) })]
    internal static class FullscreenResolutionCompatibilityPatch
    {
        [HarmonyPrepare]
        private static void NormalizeCachedResolution()
        {
            // Startup caches the value before loading mods and queues the display update.
            Options.FullscreenResolution = Normalize(Options.FullscreenResolution);
        }

        private static void Postfix(string ID, ref string __result)
        {
            if (ID == "OptionDisplayResolution")
                __result = Normalize(__result);
        }

        // Previous XML stored the localized label in PlayerOptions.json.
        private static string Normalize(string value) => value switch
        {
            "屏幕" => "Screen",
            "未设置" => "Unset",
            _ => value,
        };
    }
}
