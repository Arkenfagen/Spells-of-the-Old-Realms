using System;
using HarmonyLib;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    [HarmonyPatch(typeof(LightCycle), "SetVisibility")]
    public static class SotorGravemootTorchesPatch
    {
        private const string ArenaScene = SotorGravemootPreview.SceneId;

        public static void Prefix(LightCycle __instance)
        {
            try
            {
                if (__instance == null || __instance.alwaysBurn) return;
                if (__instance.GameEntity.Scene?.GetName() == ArenaScene) __instance.alwaysBurn = true;
            }
            catch (Exception)
            {

            }
        }
    }
}
