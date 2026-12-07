using HarmonyLib;
using XRL.World;

namespace HallelujahJeff.QudZhWorkshopProbe
{
    [HarmonyPatch(typeof(GameObject), nameof(GameObject.GetPronounSet))]
    internal static class PronounSetCompatibilityPatch
    {
        private static void Prefix(GameObject __instance)
        {
            if (__instance.PronounSetName == "她" && __instance.Blueprint is "Q Girl" or "Yla Haj")
            {
                // Prior releases serialized this value. Let the game read the corrected blueprint.
                __instance.PronounSetName = null;
            }
        }
    }
}
