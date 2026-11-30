using System;
using System.Collections.Generic;
using System.Linq;
using SOTOR.CampaignBehaviors;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    public partial class SotorBloodKeepMission
    {

        private readonly List<(Agent Agent, Team Team, bool CouldAttack, CharacterObject Who, Vec3 At, Vec2 Face)> _kfGuards =
            new List<(Agent, Team, bool, CharacterObject, Vec3, Vec2)>();

        private bool KfIsJoinedGuard(Agent a) => a != null && _kfGuards.Any(g => g.Agent == a);

        private static bool KfIsGuardType(Agent a)
        {
            if (a == null || !a.IsActive() || !a.IsHuman || a.IsMainAgent) return false;
            if (!(a.Character is CharacterObject c) || c.IsHero) return false;
            string id = c.StringId ?? "";
            if (id.Contains("musician") || id.Contains("dancer") || id.Contains("servant")) return false;
            return SotorMythicGifts.IsVampireTroop(c) || c.Occupation == Occupation.Soldier;
        }

        private void KfGuardsJoin(Team side, Formation formation, params Agent[] fighters)
        {
            _kfGuards.Clear();
            var skip = new HashSet<Agent>(fighters.Where(f => f != null));
            foreach (Agent a in Mission.Agents.ToList())
            {
                if (!KfIsGuardType(a) || skip.Contains(a)) continue;
                try
                {
                    bool could = a.GetAgentFlags().HasAnyFlag(AgentFlag.CanAttack);
                    Vec2 face = a.LookDirection.AsVec2;
                    if (face.LengthSquared < 0.01f) face = Vec2.Forward;
                    _kfGuards.Add((a, a.Team, could, a.Character as CharacterObject, a.Position, face.Normalized()));
                    try { if (a.CurrentlyUsedGameObject != null) a.StopUsingGameObject(true); } catch { }
                    if (side != null && a.Team != side) a.SetTeam(side, true);
                    a.SetMortalityState(Agent.MortalityState.Mortal);
                    a.SetAgentFlags(a.GetAgentFlags() | AgentFlag.CanAttack);
                    try { a.DisableScriptedMovement(); } catch { }
                    if (formation != null) a.Formation = formation;
                    a.SetWatchState(Agent.WatchState.Alarmed);
                }
                catch { }
            }
            SotorLog.Info($"Blood Keep: {_kfGuards.Count} of the keep's guards take the Elder's side ({side?.Side}).");
        }

        private void KfGuardsLeave(bool remove)
        {
            int n = 0;
            foreach (var (a, team, could, _, _, _) in _kfGuards)
            {
                if (a == null || !a.IsActive()) continue;
                try
                {

                    if (remove) { a.FadeOut(true, false); n++; continue; }
                    if (team != null && a.Team != team) a.SetTeam(team, true);
                    a.Formation = null;
                    if (!could) a.SetAgentFlags(a.GetAgentFlags() & ~AgentFlag.CanAttack);
                    a.SetWatchState(Agent.WatchState.Patrolling);
                    n++;
                }
                catch { }
            }
            if (!remove) _kfGuards.Clear();
            if (n > 0) SotorLog.Info($"Blood Keep: {n} guard(s) {(remove ? "leave the hall" : "back at ease")}.");
        }

        private void KfGuardsReset()
        {
            int back = 0, made = 0;
            foreach (var (a, team, could, who, at, face) in _kfGuards)
            {
                try
                {
                    Team home = team ?? Mission.PlayerTeam;
                    if (a != null && a.IsActive())
                    {
                        if (a.Team != home) a.SetTeam(home, true);
                        if (!could) a.SetAgentFlags(a.GetAgentFlags() & ~AgentFlag.CanAttack);
                        Place(a, at, at + new Vec3(face.x, face.y, 0f));
                        back++;
                    }
                    else if (who != null)
                    {
                        Agent g = Spawn(who, FirstSpot(at, face), face, home, false);
                        if (g != null)
                        {
                            Story.Keep(g);
                            try { g.SetWatchState(Agent.WatchState.Patrolling); } catch { }
                            if (!could) try { g.SetAgentFlags(g.GetAgentFlags() & ~AgentFlag.CanAttack); } catch { }
                            made++;
                        }
                    }
                }
                catch { }
            }
            _kfGuards.Clear();
            SotorLog.Info($"Blood Keep: the guards back at their posts ({back} returned, {made} made again).");
        }

        private bool _kfTradesmenAway;

        private void KfTradesmenAway()
        {
            int n = 0;
            foreach (Agent t in new[] { _smith, _merchant, _steward })
            {
                if (t == null || !t.IsActive()) continue;
                try { if (t.CurrentlyUsedGameObject != null) t.StopUsingGameObject(true); } catch { }
                try { t.FadeOut(true, false); n++; } catch { }
            }
            _posts.RemoveAll(p => p.Agent == null || p.Agent == _smith || p.Agent == _merchant || p.Agent == _steward);
            if (n > 0) _kfTradesmenAway = true;
            if (n > 0) SotorLog.Info($"Blood Keep: {n} tradesmen leave the hall for the fight.");
        }

        private void KfTradesmenBack()
        {
            if (!_kfTradesmenAway) return;
            _kfTradesmenAway = false;
            Team team = Mission.PlayerTeam;
            Try("the tradesmen back", () =>
            {
                if (_smith == null || !_smith.IsActive()) _smith = PlaceSmith(team) ?? PlaceNotableAt(SotorBloodKeep.Smith, SpSmith, SmithSpot, SmithFacing, team);
                if (_merchant == null || !_merchant.IsActive()) _merchant = PlaceNotableAt(SotorBloodKeep.Merchant, SpMerchant, MerchantSpot, MerchantFacing, team);
                if (_steward == null || !_steward.IsActive()) _steward = PlaceNotableAt(SotorBloodKeep.Steward, SpSteward, StewardSpot, HallAxis, team);
            });
            foreach (Agent t in new[] { _smith, _merchant, _steward })
                if (t != null) Story.Keep(t);
            SotorLog.Info($"Blood Keep: the tradesmen back on their spots ({(_smith != null ? 1 : 0) + (_merchant != null ? 1 : 0) + (_steward != null ? 1 : 0)}).");
        }

        private void KfGuardsFresh()
        {
            var old = new HashSet<Agent>(_guards.Where(g => g != null));
            foreach (var g in _kfGuards) if (g.Agent != null) old.Add(g.Agent);
            if (_patroller != null) old.Add(_patroller);
            foreach (Agent a in old)
            {
                if (!a.IsActive()) continue;
                try { if (a.CurrentlyUsedGameObject != null) a.StopUsingGameObject(true); } catch { }
                try { a.FadeOut(true, false); } catch { }
            }
            _guards.Clear();
            _kfGuards.Clear();
            _patroller = null;
            Try("the guards back on their spawners", () => PlaceGuards(Mission.PlayerTeam));
            foreach (Agent g in _guards) Story.Keep(g);
            SotorLog.Info($"Blood Keep: the keep's guards made again on the scene's spawners ({_guards.Count}).");
        }

        private SotorStoryFight _storyFight;
        private SotorStoryFight Story => _storyFight ?? (_storyFight = new SotorStoryFight(Mission, "Blood Keep"));

        private void KfSnapshot() => Story.Begin();
        private bool KfIsDown(Agent a) => Story.IsDown(a);
        private void KfDown(Agent a) => Story.KnockDown(a);
        private void KfTickDowns(Formation formation) => Story.TickDowns(formation);
        private void KfStandUp(Agent a, float health) => Story.StandUp(a, health);
        private void KfUpAll() => Story.UpAll();
        private bool KfIsOut(Agent a) => Story.IsOut(a);
        private void KfKnockOut(Agent a) => Story.KnockOut(a);
        private void KfTickOuts() => Story.TickOuts();
        private void KfWakeOut(Agent a) => Story.WakeOut(a);
        private void KfClearEffects() => Story.ClearEffects();
        private void KfClearRaised(params Agent[] keep) => Story.ClearRaised(keep);
        private void KfClearFloor() => Story.ClearFloor();

        internal static bool HoldsCasting(Agent a)
        {
            var m = Current;
            if (m == null || a == null || a.IsMainAgent || !ReferenceEquals(m.Mission, Mission.Current)) return false;
            if (m._reckon != Reckon.None && m._reckon != Reckon.Fighting) return true;
            return m._rebel != Rebel.None && m._rebel != Rebel.Fighting && m._rebel != Rebel.CountessFight;
        }

        private float _kfDeadAt = -1f;

        private void KfYouFell()
        {
            if (_kfDeadAt >= 0f) return;
            _kfDeadAt = Mission.CurrentTime;

            if (_rebel == Rebel.Fighting || _rebel == Rebel.RowanDown || _rebel == Rebel.RowanFate || _rebel == Rebel.ElderDown || _rebel == Rebel.ElderFate)
                SotorBloodPathFlow.Slain("sotor_vp2_die_elder", () => CampaignBehaviors.SotorMentorHeroes.Elder(false), "the king's answer was lost against the Elder");
            else
                SotorBloodPathFlow.Slain("sotor_vp2_die_countess", () => CampaignBehaviors.SotorMentorHeroes.Countess(false), "the king's answer was lost against the Countess");
            SotorLog.Info("Blood Keep: you fall in the king's answer; the Path of Blood ends with you.");
        }

        private bool KfTickDeath()
        {
            if (_kfDeadAt < 0f) return false;
            if (Mission.CurrentTime - _kfDeadAt >= 3f) Leave("you fell in the king's answer");
            return true;
        }

        private Agent KfStandBeforeThrone(Agent fallen, CharacterObject who, Team team)
        {
            KfWakeOut(fallen);
            try { if (fallen != null && fallen.IsActive()) fallen.FadeOut(true, false); } catch { }
            if (who == null) return null;
            Vec2 face = Toward(HalderSpot, FatePlayer);
            Agent a = Spawn(who, FirstSpot(HalderSpot, face), face, team, false);
            if (a == null) return null;
            a.SetMortalityState(Agent.MortalityState.Invulnerable);
            a.Health = Math.Max(1f, a.HealthLimit * 0.1f);
            try { a.SetAgentFlags(a.GetAgentFlags() & ~AgentFlag.CanAttack); } catch { }
            NoTalk(a);
            PlayWeary(a, true);
            return a;
        }

        private void KfPlaceYou()
        {
            Agent main = _player != null && _player.IsActive() ? _player : Agent.Main;
            if (main == null) return;
            Try("you to the throne room", () =>
            {
                main.TeleportToPosition(FatePlayer);
                Vec2 d = Toward(FatePlayer, HalderSpot);
                main.LookDirection = new Vec3(d.x, d.y, 0f);
                main.SetMovementDirection(in d);
            });
        }
    }
}
