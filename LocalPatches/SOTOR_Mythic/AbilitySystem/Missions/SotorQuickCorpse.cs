using System;
using System.Collections.Generic;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    public sealed class SotorQuickCorpse : MissionLogic
    {
        internal static bool On = true;

        internal static float QuickAfter = 0.5f;
        private const int MostLogs = 12;

        private readonly List<(Agent body, float at)> _due = new List<(Agent, float)>();
        private int _logs;

        public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
        {
            base.OnAgentRemoved(affectedAgent, affectorAgent, agentState, blow);
            if (!On || affectedAgent == null || affectedAgent.IsMainAgent || !affectedAgent.IsHuman) return;
            if (agentState != AgentState.Killed && agentState != AgentState.Unconscious) return;
            _due.Add((affectedAgent, Mission.CurrentTime + QuickAfter));
        }

        public override void OnMissionTick(float dt)
        {
            base.OnMissionTick(dt);
            if (_due.Count == 0) return;
            float now = Mission.CurrentTime;
            for (int i = _due.Count - 1; i >= 0; i--)
            {
                var (body, at) = _due[i];
                if (now < at) continue;
                _due.RemoveAt(i);
                try
                {
                    if (body == null || body.Mission == null) continue;
                    bool was = body.IsAddedAsCorpse();
                    if (!was) body.AddAsCorpse();
                    if (_logs++ < MostLogs)
                    {
                        string rag = "?";
                        try { rag = body.AgentVisuals?.GetCurrentRagdollState().ToString() ?? "no visuals"; } catch { }
                        SotorLog.Info($"Quick corpse: {body.Name} (#{body.Index}) {(was ? "was already" : "marked")} a corpse {QuickAfter:0.0#} s after death; "
                                      + $"its ragdoll {rag} (the collision goes with the mark).");
                    }
                }
                catch (Exception ex)
                {
                    if (_logs++ < MostLogs) SotorLog.Warn($"Quick corpse: a body could not be marked ({ex.GetType().Name}): {ex.Message}");
                }
            }
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("quick_corpse", "sotor")]
        public static string Switch(List<string> args)
        {
            string how = args != null && args.Count > 0 ? args[0].ToLowerInvariant() : "";
            if (how == "off") On = false;
            else if (how == "on") On = true;
            else if (float.TryParse(how, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float s) && s >= 0f && s <= 3f)
            {
                On = true;
                QuickAfter = s;
            }
            else if (how != "") return "Use: sotor.quick_corpse off|on|<seconds 0-3>";
            return $"Quick corpse {(On ? $"ON, {QuickAfter:0.0#} s after death" : "OFF")} (our dragging missions, from the next one).";
        }
    }
}
