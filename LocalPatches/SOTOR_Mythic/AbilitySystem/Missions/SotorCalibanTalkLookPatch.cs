using System;
using HarmonyLib;
using SandBox.View.Missions;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.View.MissionViews;

namespace SOTOR.AbilitySystem.Missions
{

    [HarmonyPatch]
    public static class SotorCalibanTalkLookPatch
    {

        private static AccessTools.FieldRef<MissionConversationCameraView, Agent> _speaker;

        private static Agent Speaker(MissionConversationCameraView v) =>
            (_speaker ?? (_speaker = AccessTools.FieldRefAccess<MissionConversationCameraView, Agent>("_speakerAgent")))(v);

        private static bool _warned;

        private static void Warn(string where, Exception ex)
        {
            if (_warned) return;
            _warned = true;
            SotorLog.Warn($"Caliban: keeping him turned and the camera low failed in {where} ({ex.GetType().Name}): {ex.Message}");
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(MissionConversationCameraView), "MakeSpeakerLookToListener")]
        private static void SpeakerPostfix(MissionConversationCameraView __instance)
        {
            try { SotorCalibanSanctum.KeepFacing(Speaker(__instance)); }
            catch (Exception ex) { Warn("the speaker's look", ex); }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(MissionConversationCameraView), "MakeAgentLookToSpeaker")]
        private static void OtherPostfix(Agent agent)
        {
            try { SotorCalibanSanctum.KeepFacing(agent); }
            catch (Exception ex) { Warn("a talker's look", ex); }
        }

    }
}
