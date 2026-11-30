using System;
using System.Linq;
using SOTOR.CampaignBehaviors;
using SOTOR.Extensions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.ObjectSystem;

namespace SOTOR.AbilitySystem.Missions
{

    public sealed class SotorRivalLichBattle : MissionLogic
    {
        private bool _on, _spawned;
        private float _clock;
        private PartyBase _party;

        public override void AfterStart()
        {
            try
            {
                MapEvent battle = MapEvent.PlayerMapEvent;
                if (battle == null || !SotorRivalLich.IsRivalBattle(battle)) return;
                if (Mission.Scene == null || SotorGravemootSiegeTest.InGravemoot(Mission)) return;
                _party = SotorRivalLich.RivalPartyIn(battle);
                _on = _party != null;
                if (_on) SotorLog.Info($"Rival Lich battle: against {_party.Name} ({_party.NumberOfAllMembers} men); his company joins after the deployment.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Rival Lich battle: the start check failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public override void OnDeploymentFinished()
        {
            if (_on && !_spawned) SpawnCompany();
        }

        public override void OnMissionTick(float dt)
        {
            if (!_on) return;
            if (_spawned) return;
            _clock += dt;
            if (_clock >= 3f && Mission.Mode == MissionMode.Battle) SpawnCompany();
        }

        private Agent _neb;

        public override void OnMissionResultReady(MissionResult missionResult)
        {
            try
            {
                if (_on && missionResult != null && missionResult.PlayerDefeated) SotorLichDeath.ForceDeath("lost to the Rival Lich");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Rival Lich battle: the result check failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void SpawnCompany()
        {
            _spawned = true;
            try
            {
                Team enemy = Mission.PlayerEnemyTeam;
                Agent near = Mission.Agents.FirstOrDefault(a => a != null && a.IsActive() && a.IsHuman && a.Team == enemy
                                                                  && a.Origin?.BattleCombatant == _party)
                             ?? Mission.Agents.FirstOrDefault(a => a != null && a.IsActive() && a.IsHuman && a.Team == enemy);
                if (enemy == null || near == null)
                {
                    SotorLog.Warn("Rival Lich battle: no one on his side to stand his company beside.");
                    return;
                }

                Vec2 face = Agent.Main != null && Agent.Main.IsActive()
                    ? (Agent.Main.Position.AsVec2 - near.Position.AsVec2)
                    : near.LookDirection.AsVec2;
                if (face.LengthSquared < 0.01f) face = Vec2.Forward;
                face = face.Normalized();
                Vec2 side = face.LeftVec();
                _anchor = near.Position.AsVec2;
                Vec2 back = near.Position.AsVec2 - face * 6f;

                Formation mounted = Pick(enemy, FormationClass.Cavalry, near.Formation);

                int n = 0;
                Hero neb = SotorMentorHeroes.Visitor();
                CharacterObject nebChar = neb?.CharacterObject;
                if (nebChar != null)
                {
                    _neb = Spawn(nebChar, SotorRivalLich.NebEquipment(nebChar), back, face, enemy, mounted, true);
                    if (_neb != null) n++;
                }
                for (int i = 0; i < SotorRivalLich.ChampionIds.Length; i++)
                {
                    CharacterObject c = MBObjectManager.Instance.GetObject<CharacterObject>(SotorRivalLich.ChampionIds[i]);
                    if (c == null) continue;
                    Vec2 at = back + side * (i - 1) * 3f - face * 3f;
                    if (Spawn(c, SotorRivalLich.ChampionEquipment(c), at, face, enemy, mounted, true) != null) n++;
                }

                SotorLog.Info($"Rival Lich battle: his company of {n} takes the field behind {near.Name} ({enemy.Side}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Rival Lich battle: his company could not take the field ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static Formation Pick(Team team, FormationClass kind, Formation fallback)
        {
            Formation f = team.GetFormation(kind);
            return f != null && f.CountOfUnits > 0 ? f : fallback;
        }

        private Vec2 Walkable(Vec2 want, Vec2 anchor)
        {
            for (int i = 0; i <= 5; i++)
            {
                float t = i / 5f;
                Vec2 p = new Vec2(want.x + (anchor.x - want.x) * t, want.y + (anchor.y - want.y) * t);
                if (OnMesh(p)) return p;
            }
            return anchor;
        }

        private bool OnMesh(Vec2 p)
        {
            try
            {
                if (!Mission.IsPositionInsideBoundaries(p)) return false;
                Vec3 g = new Vec3(p.x, p.y, 0f);
                g.z = Mission.Scene.GetGroundHeightAtPosition(g);
                PathFaceRecord record = PathFaceRecord.NullFaceRecord;
                Mission.Scene.GetNavMeshFaceIndex(ref record, g, true);
                return record.IsValid();
            }
            catch
            {
                return false;
            }
        }

        private Vec2 _anchor;

        private Agent Spawn(CharacterObject who, Equipment equipment, Vec2 at2, Vec2 face, Team team, Formation formation, bool mounted)
        {
            try
            {
                Vec2 safe = Walkable(at2, _anchor);
                if (safe.DistanceSquared(at2) > 0.01f)
                    SotorLog.Info($"Rival Lich battle: {who.StringId}'s spot moved {safe.Distance(at2):0.0} m onto walkable ground.");
                Vec3 at = new Vec3(safe.x, safe.y, 0f);
                at.z = Mission.Scene.GetGroundHeightAtPosition(at);
                var build = new AgentBuildData(new SotorGuestAgentOrigin(who, _party))
                    .Team(team)
                    .InitialPosition(at)
                    .InitialDirection(face)
                    .Equipment(equipment)
                    .NoHorses(!mounted)
                    .CivilianEquipment(false)
                    .Controller(AgentControllerType.AI);
                if (formation != null) build.Formation(formation);
                Agent agent = Mission.SpawnAgent(build);
                if (agent != null && formation != null) agent.Formation = formation;
                return agent;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Rival Lich battle: {who?.StringId} did not spawn ({ex.GetType().Name}): {ex.Message}");
                return null;
            }
        }
    }
}
