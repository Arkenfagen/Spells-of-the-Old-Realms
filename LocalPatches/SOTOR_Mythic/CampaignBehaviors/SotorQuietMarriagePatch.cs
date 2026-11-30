using HarmonyLib;
using SOTOR.AbilitySystem;
using TaleWorlds.CampaignSystem.SceneInformationPopupTypes;
using TaleWorlds.Core;

namespace SOTOR.CampaignBehaviors
{

    [HarmonyPatchCategory(SotorPatchCategories.MissionOnly)]
    [HarmonyPatch(typeof(MBInformationManager), nameof(MBInformationManager.ShowSceneNotification))]
    public static class SotorQuietMarriagePatch
    {
        internal static bool Quiet;

        public static bool Prefix(SceneNotificationData data)
        {
            if (!Quiet || !(data is MarriageSceneNotificationItem)) return true;
            SotorLog.Info("Path of Blood: native's marriage scene skipped (the wedding's own vows).");
            return false;
        }
    }
}
