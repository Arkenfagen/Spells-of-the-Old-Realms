using HarmonyLib;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    [HarmonyPatchCategory(SotorPatchCategories.MissionOnly)]
    [HarmonyPatch(typeof(MBAgentVisuals), nameof(MBAgentVisuals.GetGlobalStableEyePoint))]
    public static class SotorCalibanEyePatch
    {
        public static void Postfix(MBAgentVisuals __instance, ref Vec3 __result)
        {
            try
            {
                MBAgentVisuals his = SotorCalibanSanctum.CalibanVisuals;
                if (his == null || __instance == null || !his.Equals(__instance)) return;
                Agent caliban = SotorCalibanSanctum.CalibanAgent;
                if (caliban == null) return;
                __result = caliban.Position + new Vec3(0f, 0f, SotorCalibanSanctum.SeatedHead);
            }
            catch
            {

            }
        }
    }
}
