using System;
using System.Reflection;
using HarmonyLib;
using SandBox.View.Missions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    [HarmonyPatch]
    public static class SotorGravemootLookPatch
    {
        private const string MethodName = "UpdateAgentLooksForConversation";
        private const float GazeReach = 10f;
        private static bool _warned, _logged;

        private static MethodBase Target() => AccessTools.Method(typeof(MissionConversationCameraView), MethodName);

        private static bool Prepare()
        {
            if (Target() != null) return true;
            SotorLog.Warn($"Gravemoot look: MissionConversationCameraView.{MethodName} not found - the Arena Master and the Elder turn to you in a talk.");
            return false;
        }

        private static MethodBase TargetMethod() => Target();

        private static void Postfix()
        {
            try
            {
                var agents = Campaign.Current?.ConversationManager?.ConversationAgents;
                if (agents == null) return;
                foreach (var talker in agents)
                {
                    if (!(talker is Agent agent) || !agent.IsActive()) continue;
                    Vec3 way;
                    if (SotorGravemootPreview.TalkFacing(agent, out Vec2 facing) && facing.LengthSquared >= 0.0001f)
                        way = new Vec3(facing.x, facing.y, 0f).NormalizedCopy();

                    else if (!SotorBloodKeepMission.TalkGaze(agent, out way)) continue;
                    agent.SetLookAgent(null);
                    agent.SetLookToPointOfInterest(agent.AgentVisuals.GetGlobalStableEyePoint(true) + way * GazeReach);
                    agent.LookDirection = way;
                    if (_logged) continue;
                    _logged = true;
                    SotorLog.Info($"Gravemoot look: {agent.Character?.StringId} keeps his own way through the talk camera's aim.");
                }
            }
            catch (Exception ex)
            {
                if (_warned) return;
                _warned = true;
                SotorLog.Warn($"Gravemoot look: keeping a talker's way failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
