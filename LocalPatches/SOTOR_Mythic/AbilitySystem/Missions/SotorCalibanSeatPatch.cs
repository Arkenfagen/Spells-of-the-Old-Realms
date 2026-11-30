using System;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    [HarmonyPatchCategory(SotorPatchCategories.MissionOnly)]
    [HarmonyPatch]
    public static class SotorCalibanSeatPatch
    {
        private static MethodBase Target() =>
            AccessTools.Method(typeof(SandBox.Missions.MissionLogics.CampaignMissionComponent), "GetIdleAnimationId",
                new[] { typeof(Agent), typeof(string), typeof(bool) });

        private const string KeepOwnClip = "sotor_caliban_own_clip";

        public static bool Prepare() => Target() != null;

        public static MethodBase TargetMethod() => Target();

        public static void Postfix(Agent agent, ref string __result)
        {
            try
            {
                if (agent != null && (object)agent == SotorCalibanSanctum.CalibanAgent) __result = KeepOwnClip;
            }
            catch
            {

            }
        }
    }
}
