using System;
using System.Reflection;
using HarmonyLib;
using SandBox.Missions.MissionLogics.Hideout;

namespace SOTOR.AbilitySystem
{

    [HarmonyPatch(typeof(HideoutCinematicController), nameof(HideoutCinematicController.StartCinematic))]
    public static class SotorChampionHideoutDuelPatch
    {
        public static void Prefix()
        {
            try
            {
                SotorChampionMissionLogic.OnHideoutDuelStarting();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Champion hideout duel hook failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }

    [HarmonyPatch]
    public static class SotorChampionAmbushDuelPatch
    {
        private const string AmbushController = "SandBox.Missions.MissionLogics.Hideout.HideoutAmbushBossFightCinematicController";

        public static bool Prepare() => TargetMethod() != null;

        public static MethodBase TargetMethod()
        {
            var type = AccessTools.TypeByName(AmbushController);
            return type == null ? null : AccessTools.Method(type, "StartCinematic");
        }

        public static void Prefix()
        {
            try
            {
                SotorChampionMissionLogic.OnHideoutDuelStarting();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Champion ambush duel hook failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
