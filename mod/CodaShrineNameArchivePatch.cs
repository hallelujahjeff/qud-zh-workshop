namespace HallelujahJeff.QudZhWorkshopProbe
{
    using System;
    using HarmonyLib;
    using XRL;
    using XRL.World;
    using XRL.World.ZoneBuilders;

    internal static class CodaShrineName
    {
        internal const string Prefix = "shrine to ";
        internal const string Raw = "QudL10nCodaShrineRaw";
        internal const string Name = "QudL10nCodaShrineName";
        internal const string Source = "QudL10nCodaShrineSultanBaseID";
    }

    [HarmonyPatch(typeof(VillageCoda), nameof(VillageCoda.SetStatueVisuals))]
    internal static class CodaShrineNameCapturePatch
    {
        private static void Postfix(VillageCoda __instance, GameObject Object)
        {
            string raw = Object.Render.DisplayName;
            if (!raw.StartsWith(CodaShrineName.Prefix, StringComparison.Ordinal))
                return;
            Object.SetStringProperty(CodaShrineName.Raw, raw);
            Object.SetStringProperty(CodaShrineName.Name, raw[CodaShrineName.Prefix.Length..]);
            Object.SetIntProperty(CodaShrineName.Source, __instance.System.Sultan._BaseID);
        }
    }

    [HarmonyPatch(typeof(GetDisplayNameEvent), nameof(GetDisplayNameEvent.GetFor))]
    internal static class CodaShrineNameArchivePatch
    {
        private static void Prefix(GameObject Object, ref string Base, bool ForSort)
        {
            if (!QuestText.IsChinese || ForSort || Base?.StartsWith(CodaShrineName.Prefix, StringComparison.Ordinal) != true
                || Base != Object?.Render?.DisplayName
                || Base != Object.GetStringProperty(CodaShrineName.Raw)
                || Object.GetStringProperty(CodaShrineName.Name) is not string name
                || !ScopedStringLoadPatch.TryGet("QudL10n.LOC-011532", "shrine to =sultanName=", out string frame))
                return;

            int sourceId = Object.GetIntProperty(CodaShrineName.Source);
            var sultan = The.Game?.GetSystem<CodaSystem>()?.Sultan;
            if (sourceId <= 0 || sultan?._BaseID != sourceId)
                sultan = null;
            Base = frame.StartReplace().SetArgument("sultanName", name, Silent: true)
                .SetArgument("shrine", Object, Silent: true).SetArgument("sultan", sultan, Silent: true)
                .SetArgument("sultanHistoryId", "CodaSultan", Silent: true).SetArgument("sultanBaseId", sourceId, Silent: true).ToString();
        }
    }
}
