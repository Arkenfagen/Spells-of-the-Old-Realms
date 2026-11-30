using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    internal sealed class SotorStoryFight
    {
        internal const float RiseAfter = 12f, RiseHealth = 0.5f;
        private const float NeverRises = float.MaxValue;

        private readonly Mission _mission;
        private readonly string _where;
        private readonly Dictionary<Agent, float> _down = new Dictionary<Agent, float>();
        private readonly Dictionary<Agent, float> _out = new Dictionary<Agent, float>();
        private readonly HashSet<Agent> _before = new HashSet<Agent>();

        internal SotorStoryFight(Mission mission, string where)
        {
            _mission = mission;
            _where = where;
        }

        private float Now => _mission?.CurrentTime ?? 0f;

        internal void Begin()
        {

            UpAll();
            _before.Clear();
            foreach (Agent a in _mission.Agents) if (a != null && a.IsActive()) _before.Add(a);
            ClearEffects();
        }

        internal void Keep(Agent a) { if (a != null) _before.Add(a); }

        internal void ClearEffects() => SOTOR.AbilitySystem.StatusEffects.StatusEffectComponent.ExpireAllSpellEffects(_mission);

        internal bool IsDown(Agent a) => a != null && _down.ContainsKey(a);

        internal void KnockDown(Agent a)
        {
            if (a == null || !a.IsActive() || IsDown(a) || IsOut(a)) return;
            try
            {
                if (a.Health < 1f) a.Health = 1f;
                a.SetMortalityState(Agent.MortalityState.Invulnerable);
                a.SetAgentFlags(a.GetAgentFlags() & ~AgentFlag.CanAttack);
                try { a.SetAutomaticTargetSelection(true); } catch { }

                try { Vec3? g = SotorTalkStaging.Ground(_mission, a.Position); if (g.HasValue) a.TeleportToPosition(g.Value); } catch { }
                SotorKnockDown.Fall(a);
                _down[a] = Now;
                SotorLog.Info($"{_where}: {a.Name} is knocked down; up again in {RiseAfter:0} s.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{_where}: {a.Name} could not be knocked down ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal List<Agent> TickDowns(Formation formation)
        {
            var risen = new List<Agent>();
            TickOuts();
            foreach (var kv in _down.ToList())
            {
                Agent a = kv.Key;
                if (a == null || !a.IsActive()) { _down.Remove(a); continue; }
                float t = Now - kv.Value;
                if (t < RiseAfter) { SotorKnockDown.Tick(a, t, RiseAfter); continue; }
                _down.Remove(a);
                StandUp(a, RiseHealth);
                try
                {
                    if (formation != null && a.Formation != formation) a.Formation = formation;
                    a.SetWatchState(Agent.WatchState.Alarmed);
                }
                catch { }
                risen.Add(a);
                SotorLog.Info($"{_where}: {a.Name} rises again and rejoins the fight.");
            }
            return risen;
        }

        internal void StandUp(Agent a, float health)
        {
            if (a == null) return;
            _down.Remove(a);
            _out.Remove(a);
            SotorKnockDown.Up(a);
            if (!a.IsActive()) return;
            try
            {
                try { a.DisableScriptedMovement(); } catch { }
                try { a.SetActionChannel(0, ActionIndexCache.act_none, true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true); } catch { }
                a.Health = Math.Max(a.Health, a.HealthLimit * health);
                a.SetMortalityState(Agent.MortalityState.Mortal);
                a.SetAgentFlags(a.GetAgentFlags() | AgentFlag.CanAttack);
            }
            catch { }
        }

        internal void UpAll()
        {
            foreach (Agent a in _down.Keys.ToList()) StandUp(a, 1f);
            _down.Clear();
        }

        internal bool IsOut(Agent a) => a != null && _out.ContainsKey(a);

        internal void TickOuts()
        {
            foreach (var kv in _out.ToList())
            {
                if (kv.Key == null || !kv.Key.IsActive()) { _out.Remove(kv.Key); continue; }
                SotorKnockDown.Tick(kv.Key, Now - kv.Value, NeverRises);
            }
        }

        internal void KnockOut(Agent a)
        {
            if (a == null || !a.IsActive() || IsOut(a)) return;
            if (_down.Remove(a)) SotorKnockDown.Up(a);
            try
            {
                if (a.Health < 1f) a.Health = 1f;
                a.SetMortalityState(Agent.MortalityState.Invulnerable);
                a.SetAgentFlags(a.GetAgentFlags() & ~AgentFlag.CanAttack);
                try { a.SetAutomaticTargetSelection(true); } catch { }
                try { a.DisableScriptedMovement(); } catch { }

                try { Vec3? g = SotorTalkStaging.Ground(_mission, a.Position); if (g.HasValue) a.TeleportToPosition(g.Value); } catch { }
                SotorKnockDown.Fall(a);
                _out[a] = Now;
                SotorLog.Info($"{_where}: {a.Name} is knocked out (on the floor, off every team, no spells).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{_where}: {a.Name} could not be knocked out ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal void WakeOut(Agent a)
        {
            if (a == null || !_out.Remove(a)) return;
            SotorKnockDown.Up(a);
        }

        internal void Forget(Agent a)
        {
            if (a == null) return;
            _out.Remove(a);
            _down.Remove(a);
        }

        internal int ClearRaised(params Agent[] keep)
        {
            Agent main = Agent.Main;
            var kept = new HashSet<Agent>(keep.Where(k => k != null));
            if (main != null) kept.Add(main);
            int n = 0;
            foreach (Agent a in _mission.Agents.ToList())
            {
                if (a == null || !a.IsActive() || kept.Contains(a)) continue;
                bool raised = SOTOR.AbilitySystem.TriggeredScripts.SummonHelper.RootSummonerOf(a) != null;
                if (!raised)
                {
                    if (_before.Contains(a)) continue;
                    if (a.Character is CharacterObject c && c.IsHero) continue;
                    if (a.IsMount && a.RiderAgent != null && (kept.Contains(a.RiderAgent) || _before.Contains(a.RiderAgent))) continue;
                }
                try { a.FadeOut(true, false); n++; } catch { }
            }
            if (n > 0) SotorLog.Info($"{_where}: {n} raised dead gone from the hall.");
            return n;
        }

        internal void ClearFloor()
        {
            try { _mission.ClearCorpses(false); } catch (Exception ex) { SotorLog.Warn($"{_where}: the bodies could not be cleared ({ex.GetType().Name}): {ex.Message}"); }
            try { SotorGravemootTournament.SweepTheSand(_mission); } catch (Exception ex) { SotorLog.Warn($"{_where}: the dropped weapons could not be swept ({ex.GetType().Name}): {ex.Message}"); }
            try { _mission.ClearMissiles(); } catch (Exception ex) { SotorLog.Warn($"{_where}: the missiles could not be cleared ({ex.GetType().Name}): {ex.Message}"); }
        }

        internal void ClearHall(params Agent[] keep)
        {
            ClearEffects();
            ClearRaised(keep);
            ClearFloor();
        }

        internal void End()
        {
            foreach (Agent a in _out.Keys.ToList()) WakeOut(a);
            UpAll();
            SotorKnockDown.Clear();
        }

        internal static void HoldAtOne(Agent hit, params Agent[] story)
        {
            if (hit == null || hit.Health >= 1f) return;
            foreach (Agent s in story)
                if (s != null && s == hit) { hit.Health = 1f; return; }
        }
    }
}
