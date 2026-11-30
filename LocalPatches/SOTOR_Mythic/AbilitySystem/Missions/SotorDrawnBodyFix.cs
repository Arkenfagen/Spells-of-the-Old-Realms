using System;
using System.Collections.Generic;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    public sealed class SotorDrawnBodyFix : MissionLogic
    {
        private const float SnapBelow = 0.35f, Cooldown = 0.3f;
        private const int MostLogs = 12;
        private readonly Dictionary<int, float> _lastSnap = new Dictionary<int, float>();
        private readonly List<(Agent Agent, float Before)> _check = new List<(Agent, float)>();
        private int _logs, _snaps;

        public override void OnMissionTick(float dt)
        {
            try
            {
                Tick();
            }
            catch (Exception ex)
            {
                if (_logs++ < MostLogs) SotorLog.Warn($"Drawn body fix: the tick failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void Tick()
        {

            if (_check.Count > 0)
            {
                foreach (var (a, before) in _check)
                {
                    if (a == null || !a.IsActive()) continue;
                    float after = a.VisualPosition.z - a.Position.z;
                    SotorLog.Info($"Drawn body fix: {a.Name} was drawn {before * 100f:+0;-0} cm off its feet; a tick after the snap {after * 100f:+0;-0} cm.");
                }
                _check.Clear();
            }
            if (Mission.Mode == MissionMode.Conversation || Mission.Mode == MissionMode.CutScene) return;
            float now = Mission.CurrentTime;
            foreach (Agent a in Mission.Agents)
            {
                if (a == null || !a.IsActive() || !a.IsHuman || a.HasMount) continue;
                float dz;
                try { dz = a.VisualPosition.z - a.Position.z; }
                catch { continue; }
                if (dz > -SnapBelow) continue;
                if (_lastSnap.TryGetValue(a.Index, out float last) && now - last < Cooldown) continue;
                if (a.CurrentlyUsedGameObject != null) continue;
                try { if ((a.MovementMode & AgentMovementMode.WaterDiving) != AgentMovementMode.Land) continue; } catch { }
                if (InTalk(a)) continue;
                _lastSnap[a.Index] = now;
                a.TeleportToPosition(a.Position);
                _snaps++;
                if (_logs < MostLogs)
                {
                    _logs++;
                    _check.Add((a, dz));
                }
            }
        }

        private static bool InTalk(Agent a)
        {
            try
            {
                var agents = TaleWorlds.CampaignSystem.Campaign.Current?.ConversationManager?.ConversationAgents;
                if (agents == null) return false;
                foreach (var c in agents)
                    if ((object)c == a) return true;
            }
            catch { }
            return false;
        }

        protected override void OnEndMission()
        {
            base.OnEndMission();
            if (_snaps > 0) SotorLog.Info($"Drawn body fix: {_snaps} snap(s) this visit.");
        }
    }
}
