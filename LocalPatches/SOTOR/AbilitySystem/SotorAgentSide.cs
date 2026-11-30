using System.Runtime.CompilerServices;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem
{

    public static class SotorAgentSide
    {
        private static readonly ConditionalWeakTable<Agent, Team> Sides = new ConditionalWeakTable<Agent, Team>();

        public static void Remember(Agent agent, Team team)
        {
            if (agent == null || team == null) return;
            Sides.Remove(agent);
            Sides.Add(agent, team);
        }

        public static void Forget(Agent agent)
        {
            if (agent != null) Sides.Remove(agent);
        }

        public static Team Of(Agent agent)
        {
            if (agent == null) return null;
            if (agent.Team != null) return agent.Team;
            return Sides.TryGetValue(agent, out Team team) ? team : null;
        }
    }
}
