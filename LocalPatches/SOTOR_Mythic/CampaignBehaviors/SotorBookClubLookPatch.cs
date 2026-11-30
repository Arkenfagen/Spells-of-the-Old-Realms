using System;
using HarmonyLib;
using SandBox.View.Missions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.CampaignBehaviors
{

    [HarmonyPatch(typeof(MissionConversationCameraView), "MakeAgentLookToSpeaker")]
    public static class SotorBookClubLookPatch
    {
        private static bool _warned;

        private static void Postfix(Agent agent)
        {
            try
            {
                if (agent == null || SotorLichDialogs.BookClubLich == null || SotorLichDialogs.BookClubVisitor == null) return;
                if (!ReferenceEquals(agent, SotorLichDialogs.BookClubLich) && !ReferenceEquals(agent, SotorLichDialogs.BookClubVisitor)) return;
                Agent me = Agent.Main;
                var cm = Campaign.Current?.ConversationManager;
                if (me == null || !me.IsActive() || cm == null) return;
                if (!ReferenceEquals(cm.SpeakerAgent, me) && !ReferenceEquals(cm.ListenerAgent, me)) return;
                Vec3 eye = me.AgentVisuals.GetGlobalStableEyePoint(true);
                agent.SetLookToPointOfInterest(eye);
                Vec3 to = me.Position - agent.Position;
                if (to.LengthSquared > 0.0001f) agent.LookDirection = to.NormalizedCopy();
                agent.SetLookAgent(me);
            }
            catch (Exception ex)
            {
                if (_warned) return;
                _warned = true;
                SotorLog.Warn($"Book club: turning the liches to the player failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
