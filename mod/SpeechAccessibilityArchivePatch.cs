namespace HallelujahJeff.QudZhWorkshopProbe
{
    using HarmonyLib;

    [HarmonyPatch(typeof(UAP_AccessibilityManager), nameof(UAP_AccessibilityManager.Localize_Internal))]
    internal static class SpeechAccessibilityArchivePatch
    {
        private const string Scope = "QudL10n.SystemUI.Accessibility";

        private static bool Prefix(string key, ref string __result)
        {
            if (!QuestText.IsChinese || key == null
                || !ScopedStringLoadPatch.TryGet(Scope, key.Contains('\r') ? key.Replace("\r", "") : key, out string text))
                return true;

            __result = NativeParameterReplacers.StripRoundMarks(text);
            return false;
        }
    }
}
