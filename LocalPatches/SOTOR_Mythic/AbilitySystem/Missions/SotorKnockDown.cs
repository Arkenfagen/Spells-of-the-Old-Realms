using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using SandBox;
using SandBox.Missions.AgentBehaviors;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    internal static class SotorKnockDown
    {
        internal const float HoldAt = 1.4f, RiseFor = 2.6f;
        private static ActionIndexCache _fall, _rise;
        private static bool _made;
        private static readonly Dictionary<Agent, int> Stage = new Dictionary<Agent, int>();
        private static readonly Dictionary<Agent, (Team team, Formation formation)> Side = new Dictionary<Agent, (Team, Formation)>();

        private static readonly Dictionary<Agent, (Agent Target, bool Scripted)> Follow = new Dictionary<Agent, (Agent, bool)>();
        private static readonly FieldInfo SelectedAgent = AccessTools.Field(typeof(FollowAgentBehavior), "_selectedAgent");

        private static DailyBehaviorGroup Daily(Agent a) => a?.GetComponent<CampaignAgentComponent>()?.AgentNavigator?.GetBehaviorGroup<DailyBehaviorGroup>();

        private static void PauseFollow(Agent a)
        {
            try
            {
                DailyBehaviorGroup daily = Daily(a);
                FollowAgentBehavior f = daily?.GetBehavior<FollowAgentBehavior>();
                if (f == null || Follow.ContainsKey(a)) return;
                Follow[a] = ((SelectedAgent?.GetValue(f) as Agent) ?? Agent.Main, daily.ScriptedBehavior == f);
                daily.RemoveBehavior<FollowAgentBehavior>();
            }
            catch { }
        }

        private static void ResumeFollow(Agent a)
        {
            if (a == null || !Follow.TryGetValue(a, out var f)) return;
            Follow.Remove(a);
            try
            {
                if (!a.IsActive() || a.Team == null) return;
                DailyBehaviorGroup daily = Daily(a);
                if (daily == null || daily.HasBehavior<FollowAgentBehavior>()) return;
                FollowAgentBehavior b = daily.AddBehavior<FollowAgentBehavior>();
                if (f.Scripted) daily.SetScriptedBehavior<FollowAgentBehavior>();
                if (f.Target != null && f.Target.IsActive()) b.SetTargetAgent(f.Target);
            }
            catch { }
        }

        private static void Untarget(Agent a)
        {
            PauseFollow(a);
            try
            {
                if (a.Team == null || Side.ContainsKey(a)) return;
                Side[a] = (a.Team, a.Formation);

                SOTOR.AbilitySystem.SotorAgentSide.Remember(a, a.Team);
                a.Formation = null;
                a.SetTeam(null, false);
            }
            catch { }
        }

        private static void Retarget(Agent a)
        {
            if (a == null || !Side.TryGetValue(a, out var side)) return;
            Side.Remove(a);
            SOTOR.AbilitySystem.SotorAgentSide.Forget(a);
            try
            {
                if (!a.IsActive() || side.team == null) return;
                a.SetTeam(side.team, true);
                if (side.formation != null && side.formation.Team == side.team) a.Formation = side.formation;
            }
            catch { }
            ResumeFollow(a);
        }

        private static void Make()
        {
            if (_made) return;
            _fall = ActionIndexCache.Create("act_death_fall_back_heavy");
            _rise = ActionIndexCache.Create("act_strike_fall_back_heavy_back_rise");
            _made = true;
        }

        internal static void Fall(Agent a)
        {
            if (a == null || !a.IsActive()) return;
            Make();
            Stage[a] = 0;
            Untarget(a);
            Play(a, _fall, 1f, 0f);
        }

        internal static void Tick(Agent a, float t, float back)
        {
            if (a == null || !a.IsActive()) { if (a != null) { Stage.Remove(a); Side.Remove(a); } return; }
            Make();
            Stage.TryGetValue(a, out int stage);
            if (stage == 0 && t >= HoldAt) { Play(a, _fall, 0f, 0.98f); Stage[a] = 1; }
            else if (stage == 1 && t >= back - RiseFor) { Play(a, _rise, 1f, 0f); Stage[a] = 2; }
        }

        internal static void Up(Agent a)
        {
            if (a == null) return;
            Stage.Remove(a);
            Retarget(a);
        }

        internal static void Rise(Agent a)
        {
            if (a == null) return;
            Make();
            if (a.IsActive()) Play(a, _rise, 1f, 0f);
            Up(a);
        }

        internal static void Clear() { Stage.Clear(); Side.Clear(); Follow.Clear(); }

        private static void Play(Agent a, ActionIndexCache action, float speed, float progress)
        {
            try { a.SetActionChannel(0, action, true, (AnimFlags)0, 0f, speed, -0.2f, 0.4f, progress, false, -0.2f, 0, true); }
            catch { }
        }
    }
}
