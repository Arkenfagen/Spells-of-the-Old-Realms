using System;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.ObjectSystem;
#if BL13
using SotorSpawnLogic = TaleWorlds.MountAndBlade.MissionAgentSpawnLogic;
#else
using SotorSpawnLogic = TaleWorlds.MountAndBlade.DefaultBattleMissionAgentSpawnLogic;
#endif

namespace SOTOR.AbilitySystem.TriggeredScripts
{

    public static class SummonHelper
    {

        private const int AgentSafetyBuffer = 20;

        private const float ReservationSeconds = 5f;
        private static readonly System.Collections.Generic.List<(int casterIndex, int count, float expires)> _reserved =
            new System.Collections.Generic.List<(int, int, float)>();

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Agent, Agent> _summoner =
            new System.Runtime.CompilerServices.ConditionalWeakTable<Agent, Agent>();

        public static void NoteSummoner(Agent summoned, Agent caster)
        {
            if (summoned == null || caster == null) return;
            _summoner.Remove(summoned);
            _summoner.Add(summoned, caster);
        }

        public static bool IsSummonOf(Agent agent, Agent caster)
        {
            if (agent == null || caster == null) return false;
            Agent at = agent;
            for (int depth = 0; depth < 4; depth++)
            {
                if (!_summoner.TryGetValue(at, out Agent by) || by == null) return false;
                if (by == caster) return true;
                at = by;
            }
            return false;
        }

        public static Agent RootSummonerOf(Agent agent)
        {
            if (agent == null || !_summoner.TryGetValue(agent, out Agent by) || by == null) return null;
            for (int depth = 0; depth < 4; depth++)
            {
                if (!_summoner.TryGetValue(by, out Agent up) || up == null) return by;
                by = up;
            }
            return by;
        }

        public const int AiPerCasterLiveCap = 35;
        public const int AiMissionLiveCap = 150;

        public static void CountLiveSummons(Agent caster, out int his, out int allAi)
        {
            his = 0;
            allAi = 0;
            var mission = Mission.Current;
            if (mission == null) return;
            Agent main = Agent.Main;
            foreach (Agent a in mission.Agents)
            {
                if (a == null || !a.IsActive() || !a.IsHuman) continue;
                Agent root = RootSummonerOf(a);
                if (root == null) continue;
                if (root == caster) his++;
                if (root != main) allAi++;
            }
        }

        public static string AiSummonCapReason(Agent caster, int count)
        {
            if (caster == null || caster == Agent.Main || IsSummonOf(caster, Agent.Main)) return null;
            CountLiveSummons(caster, out int his, out int allAi);
            if (his >= AiPerCasterLiveCap) return $"he already keeps {his} raised dead up (cap {AiPerCasterLiveCap})";
            if (allAi + count > AiMissionLiveCap) return $"{allAi} AI-raised dead already stand (cap {AiMissionLiveCap})";
            return null;
        }
        private static Mission _reservedFor;

        private static ActionIndexCache? _actRaiseFromGround;
        private static bool _riseAnimResolved;

        private static ActionIndexCache RiseFromGroundAction
        {
            get
            {
                if (!_riseAnimResolved)
                {
                    try { _actRaiseFromGround = ActionIndexCache.Create("act_raisefromground"); }
                    catch { _actRaiseFromGround = null; }
                    _riseAnimResolved = true;
                }
                return _actRaiseFromGround ?? ActionIndexCache.act_none;
            }
        }

        private static int GetCurrentAgentCount()
            => Mission.Current == null ? 0 : Mission.Current.AllAgents.Count;

        private static int GetMissionAgentLimit()
            => Math.Max(0, SotorSpawnLogic.MaxNumberOfAgentsForMission - AgentSafetyBuffer);

        private static void PruneReservations()
        {
            if (_reservedFor != Mission.Current)
            {
                _reserved.Clear();
                _reservedFor = Mission.Current;
            }
            float now = Mission.Current?.CurrentTime ?? 0f;
            _reserved.RemoveAll(r => r.expires <= now);
        }

        private static int ReservedSlots()
        {
            PruneReservations();
            int sum = 0;
            foreach (var r in _reserved) sum += r.count;
            return sum;
        }

        public static int GetAvailableSummonSlots()
            => Math.Max(0, GetMissionAgentLimit() - GetCurrentAgentCount() - ReservedSlots());

        public static bool HasRoomFor(int count) => count > 0 && GetAvailableSummonSlots() >= count;

        public static int SummonCountFor(AbilityTemplate template)
        {
            if (template == null || string.IsNullOrEmpty(template.TriggeredEffectID)) return 0;
            return TriggeredEffectManager.GetTemplate(template.TriggeredEffectID)?.NumberToSummon ?? 0;
        }

        public static void Reserve(Agent caster, int count)
        {
            if (count <= 0 || Mission.Current == null) return;
            PruneReservations();
            _reserved.Add((caster?.Index ?? -1, count, Mission.Current.CurrentTime + ReservationSeconds));
        }

        public static void Release(Agent caster)
        {
            PruneReservations();
            int index = caster?.Index ?? -1;
            int i = _reserved.FindIndex(r => r.casterIndex == index);
            if (i >= 0) _reserved.RemoveAt(i);
        }

        public static AgentBuildData GetAgentBuildData(Agent caster, string summonedUnitId)
        {
            var troop = MBObjectManager.Instance.GetObject<BasicCharacterObject>(summonedUnitId);
            if (troop == null)
            {
                SotorLog.Warn($"SummonHelper: troop '{summonedUnitId}' not found (troop XML not loaded?).");
                return null;
            }

            var team = caster.Team;
            Formation formation = team?.GetFormation(FormationClass.Infantry) ?? caster.Formation;

            var origin = new BasicBattleAgentOrigin(troop);
            var dir = Vec2.Forward;

            return new AgentBuildData(troop)
                .Team(team)
                .Formation(formation)
                .ClothingColor1(team != null ? team.Color : uint.MaxValue)
                .ClothingColor2(team != null ? team.Color2 : uint.MaxValue)

                .Equipment(troop.RandomBattleEquipment)
                .TroopOrigin(origin)
                .IsReinforcement(true)
                .InitialDirection(dir);
        }

        public static Agent SpawnAgent(AgentBuildData buildData, Vec3 position, bool withAnimation)
        {

            Vec3 spawnPos = position;
            bool offMesh = Mission.Current.Scene.GetNavigationMeshForPosition(position) == UIntPtr.Zero;
            if (offMesh)
            {
                spawnPos = Mission.Current.GetRandomPositionAroundPoint(position, 0.05f, 5f, true);
            }
            bool stillBad = !spawnPos.IsValid || !spawnPos.IsNonZero
                            || Mission.Current.Scene.GetNavigationMeshForPosition(spawnPos) == UIntPtr.Zero;
            if (stillBad)
            {
                SotorLog.Warn($"SummonHelper.SpawnAgent: no valid navmesh at {position} (nudged {spawnPos}); spawning nothing.");
                return null;
            }

            buildData = buildData.InitialPosition(spawnPos);

            Agent agent = Mission.Current.SpawnAgent(buildData, false);
            if (agent == null)
            {
                return null;
            }

            agent.FadeIn();
            agent.WieldInitialWeapons(Agent.WeaponWieldActionType.InstantAfterPickUp, Equipment.InitialWeaponEquipPreference.Any);
            agent.SetWatchState(Agent.WatchState.Alarmed);

            if (withAnimation)
            {
                var rise = RiseFromGroundAction;
                if (rise.Index != ActionIndexCache.act_none.Index)
                {
                    agent.SetActionChannel(0, rise, false, 0UL, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
                    agent.SetCurrentActionProgress(0, 0f);
                    agent.SetCurrentActionSpeed(0, 1f);
                }
            }

            return agent;
        }
    }
}
