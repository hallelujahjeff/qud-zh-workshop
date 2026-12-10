using System;
using Steamworks;
using UnityEngine;
using XRL;

namespace HallelujahJeff.QudZhWorkshopProbe
{
    [HasModSensitiveStaticCache]
    internal static class DiasporaBuildCheck
    {
        // Steam diaspora branch, Assembly-CSharp 2.0.213.19.
        private const int ReferenceBuildId = 27268110;
        private static readonly Guid ReferenceModuleId = new("b8383bc3-ac2e-4aec-92e9-fe9e1e04dadc");
        private static bool reported;

        [ModSensitiveCacheInit]
        private static void ReportGameBuild()
        {
            if (reported)
                return;
            reported = true;

            var assembly = typeof(XRLGame).Assembly;
            Guid moduleId = assembly.ManifestModule.ModuleVersionId;
            int buildId = ReadSteamBuildId();
            string steamBuild = buildId > 0 ? buildId.ToString() : "unavailable";
            string current = $"[QudZh Diaspora] Steam BuildID {steamBuild}, Assembly-CSharp {assembly.GetName().Version}, MVID {moduleId}.";

            if ((buildId > 0 && buildId != ReferenceBuildId) || moduleId != ReferenceModuleId)
            {
                Debug.LogWarning($"{current} Differs from reference BuildID {ReferenceBuildId}, MVID {ReferenceModuleId}. Verify localization on this build.");
                return;
            }

            Debug.Log(current);
        }

        private static int ReadSteamBuildId()
        {
            if (!PlatformManager.IsInitialized())
                return 0;

            try
            {
                return SteamApps.GetAppBuildId();
            }
            catch (Exception ex) when (ex is InvalidOperationException or DllNotFoundException or EntryPointNotFoundException)
            {
                return 0;
            }
        }
    }
}
