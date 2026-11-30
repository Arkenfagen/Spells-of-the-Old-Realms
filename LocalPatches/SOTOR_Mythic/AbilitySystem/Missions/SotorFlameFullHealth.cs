using System;
using SOTOR.CampaignBehaviors;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    public class SotorFlameFullHealth : MissionLogic
    {
        public override void OnAgentBuild(Agent agent, Banner banner)
        {
            base.OnAgentBuild(agent, banner);
            if (!IsFlame(agent)) return;
            Fill(agent, "built");
            SotorNextFrame.Run(() => Fill(agent, "a frame later"));
        }

        private static bool IsFlame(Agent agent)
        {
            try
            {
                if (agent?.Character == null) return false;
                return agent.Character.StringId == SotorMentorHeroes.FlameId;
            }
            catch { return false; }
        }

        private static void Fill(Agent agent, string when)
        {
            try
            {
                if (agent == null || !agent.IsActive()) return;
                if (agent.Health >= agent.HealthLimit) return;
                float was = agent.Health;
                agent.Health = agent.HealthLimit;
                SotorLog.Info($"Sycorax: full health {when} ({was:0} -> {agent.HealthLimit:0}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Sycorax: her health could not be filled ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
