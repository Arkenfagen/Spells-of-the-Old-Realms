using System;
using HarmonyLib;
using SandBox;
using SandBox.Objects.AnimationPoints;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    [HarmonyPatchCategory(SotorPatchCategories.MissionOnly)]
    [HarmonyPatch(typeof(AnimationPoint), nameof(AnimationPoint.SetAgentItemsVisibility))]
    public static class SotorAnimationPointItemsGuard
    {
        private static bool _logged;

        public static bool Prefix(AnimationPoint __instance)
        {
            try
            {
                Agent user = __instance.UserAgent;
                if (user == null || user.IsMainAgent) return true;
                if (user.AgentVisuals != null && user.GetComponent<CampaignAgentComponent>()?.AgentNavigator != null) return true;
                if (!_logged)
                {
                    _logged = true;
                    SotorLog.Info($"Animation point guard: {user.Character?.StringId}'s hand items left alone (no navigator).");
                }
                return false;
            }
            catch
            {
                return true;
            }
        }
    }
}
