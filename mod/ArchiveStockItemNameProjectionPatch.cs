namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using HarmonyLib;
    using XRL.Collections;
    using XRL.Language;
    using XRL.World;

    internal static class ArchiveStockItemNameProjection
    {
        private const string Scope = "QudNativeReview Item Name ";
        private static readonly AccessTools.FieldRef<StringMap<StringMap<string>>> Contexts =
            AccessTools.StaticFieldRefAccess<StringMap<StringMap<string>>>(
                AccessTools.DeclaredField(typeof(StringsLoader), "CStrings"));

        [ThreadStatic] private static DescriptionBuilder active;

        internal static string Render(DescriptionBuilder builder, GetDisplayNameEvent display)
        {
            var previous = active;
            active = QuestText.IsChinese && !display.ForSort && !display.ColorOnly ? builder : null;
            try { return WorldgenArchiveAdjectivePatch.Render(builder, display); }
            finally { active = previous; }
        }

        internal static string Present(DescriptionBuilder builder, string raw)
        {
            if (!ReferenceEquals(active, builder) || string.IsNullOrEmpty(raw) || raw != builder.PrimaryBase
                || ArchiveNameProjection.Replacement(builder) != null || builder.Object is not GameObject item
                || string.IsNullOrEmpty(item.Blueprint) || raw != item.Render?.DisplayName
                || item.GetIntProperty("Renamed") != 0)
                return raw;

            if (Contexts() == null)
                StringsLoader.LoadStrings();
            var contexts = Contexts();
            return contexts != null && contexts.TryGetValue(Scope + item.Blueprint, out var names)
                && names.TryGetValue(raw, out string localized) ? localized : raw;
        }
    }
}
