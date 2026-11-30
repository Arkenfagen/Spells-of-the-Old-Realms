using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.AgentOrigins;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.ObjectSystem;

namespace SOTOR.AbilitySystem.Missions
{

    public class SotorGravemootSiege : SotorGravemootRound
    {

        internal const int DefaultAttackers = 120, DefaultDefenders = 80;

        protected override string Name => "siege";
        protected override bool KeepsSiege => true;

        private static readonly Vec2 YouSpot = new Vec2(420.5f, 436.5f);
        private static readonly Vec2 AttackerFront = new Vec2(422f, 436.5f);

        private const float ArcherRowX0 = 397.4f, ArcherRowX1 = 398.8f;
        private static readonly (float From, float To)[] ArcherFences = { (421.0f, 432.6f), (440.4f, 452.2f) };
        private static readonly Vec2 ArcherLine = new Vec2(398.1f, 436.5f);

        private const float LaneSouthMaxY = 431f, LaneNorthMinY = 442f;
        private static readonly Vec2 GateWait = new Vec2(413f, 436.5f);

        private static readonly Vec2 SouthLadderWait = new Vec2(404f, 426f), NorthLadderWait = new Vec2(404f, 447f);

        private static readonly string[] LadderMerlons = { "merlon_3", "merlon_8" };
        private static readonly Vec2 GatehouseAt = new Vec2(370f, 436.1f);
        private const float GateShare = 0.4f;
        private static readonly Vec2 YardCenter = new Vec2(347f, 436.5f), KeepLordSpot = new Vec2(340f, 425f);
        private const float YardMinX = 335f, YardMaxX = 360f, YardMinY = 422f, YardMaxY = 451f;

        private static readonly Vec2 HunterSpot = new Vec2(444f, 436.5f);
        private const float RearMinX = 437f, RearMaxX = 444.5f, RearMinY = 432.5f, RearMaxY = 440.5f;
        private const float BlockMinY = 419f, BlockMaxY = 454f;

        private const float WingMinY = 424.5f, WingMaxY = 448.5f, WingStep = 1.2f;
        private const float ScanMinX = 362f, ScanMaxX = 377.5f, ScanStep = 0.5f;
        private const float WalkHeight = 5.06f, WalkTolerance = 0.8f, RayTop = 40f;

        private const float CastleBackX = 361f;

        private const float FootMinX = 360f, FootMaxX = 380.5f, FootMinY = 418f, FootMaxY = 455f, FootMinZ = -3f, FootMaxZ = 8f;

        internal const string CastlePropTag = "gravemoot_castle_prop";

        private const float GateHold = 14f, CrowdReach = 3.5f, CrowdSeconds = 30f;
        private const int GateCrowd = 3;

        private const float DoorFirstRow = 0.97f, DoorRowStep = 0.75f, DoorFileStep = 0.9f;
        private const int DoorRows = 8;

        internal const int SandUnderCastleFaces = 7500, WallWalkFaces = 7510;
        internal static readonly int[] CastleOnlyFaces = { 7510, 7302, 7312, 7410, 7430 };
        internal static readonly int[] GateFaces = { 7400, 7420 };

        private static readonly (string Id, int Weight)[] Infantry =
        {
            ("sotor_skeleton_warrior", 6), ("sotor_skeleton_spearman", 4), ("sotor_grave_guard_warrior", 3),
            ("sotor_crypt_warrior", 2), ("sotor_vampire_spawn", 2), ("sotor_vampire_bloodsworn", 1), ("sotor_crypt_wraith", 1),
        };

        private static readonly (string Id, int Weight)[] LadderInfantry = Infantry.Where(i => i.Id != "sotor_crypt_wraith").ToArray();
        private static readonly (string Id, int Weight)[] Archers =
        {
            ("sotor_skeleton_archer", 3), ("sotor_grave_guard_archer", 1),
        };
        private const float AttackerArcherShare = 0.25f, DefenderArcherShare = 0.45f;

        private static readonly string[] LordBodies = { "townsman_empire", "townsman_vlandia", "sotor_vashti_slave" };

        private static readonly (EquipmentIndex Slot, string Id)[] KeepLordOutfit =
        {
            (EquipmentIndex.Head, "sotor_vc_blood_keep_grandmaster_helm"), (EquipmentIndex.Body, "sotor_vc_body_armor_red_duke"),
            (EquipmentIndex.Cape, "sotor_vc_shoulder_pauldron_red_duke"), (EquipmentIndex.Gloves, "sotor_vc_arm_gauntlet_red_duke"),
            (EquipmentIndex.Leg, "sotor_vc_leg_boots_red_duke"), (EquipmentIndex.Weapon0, CaptainTorch),
            (EquipmentIndex.Weapon1, "banner_of_the_knight_t3"),
        };
        private static readonly (EquipmentIndex Slot, string Id)[] HunterOutfit =
        {
            (EquipmentIndex.Head, "sotor_empire_head_hat_witch_hunter_001"), (EquipmentIndex.Body, "padded_leather_overcoat"),
            (EquipmentIndex.Leg, "fine_town_boots"), (EquipmentIndex.Weapon0, CaptainTorch),
            (EquipmentIndex.Weapon1, "standard_of_discipline_t3"),
        };

        private const string CaptainTorch = "sotor_gravemoot_captain_torch";
        private static readonly MatrixFrame TorchTip = new MatrixFrame(Mat3.Identity, new Vec3(0f, 0f, 0.362f));
        private readonly System.Collections.Generic.Dictionary<Agent, ParticleSystem> _torchFires =
            new System.Collections.Generic.Dictionary<Agent, ParticleSystem>();
        private const float ScreamMin = 2f, ScreamMax = 4.5f;

        internal const uint AttackerColor = 0xFF2B4C7Eu, AttackerColor2 = 0xFFB8C4D6u;
        internal const uint DefenderColor = 0xFF7A1E1Eu, DefenderColor2 = 0xFF1A1A1Au;

        private const float TimeLimit = 720f;
        private const float LastStandDelay = 15f;
        private const string WraithGlad = "sotor_gm_wraith_glad";

        private const string CatapultSouth = "sp_siege_catapult_south", CatapultNorth = "sp_siege_catapult_north";
        private static readonly Vec2[] CatapultFallback = { new Vec2(375f, 421.9f), new Vec2(375f, 450.6f) };
        private const float CatapultMin = 12f, CatapultMax = 18f, CatapultFirstMin = 8f, CatapultFirstMax = 14f;
        private const float FlightTime = 2.2f, ArcHeight = 9f, MarkLinger = 3f, LaunchLift = 2f;
        private const float TargetMinX = 385f, ClusterRadius = 4f, TargetSpread = 1.5f;

        private const float CaptainClear = 7f;
        private const int ClusterSample = 40;
        private const string LaunchSound = "event:/mission/siege/mangonel/fire";
        private const string TrailParticle = "psys_game_burning_jar_trail", MarkParticle = "psys_burning_projectile_default_coll";
        private const string BlastEffect = "fireball_explosion";

        private sealed class Catapult
        {
            public Vec3 Origin;
            public float Wait;
        }

        private sealed class Shot
        {
            public Vec3 From, To;
            public float T, Linger;
            public bool Landed;
            public GameEntity Trail, Mark;
        }

        private readonly List<Catapult> _catapults = new List<Catapult>();
        private readonly List<Shot> _shots = new List<Shot>();
        private int _shotsFired;

        private readonly int _attackerCount, _defenderCount;
        private Team _attackers, _defenders;
        private Agent _attackerLord, _keepLord;
        private CastleGate _outerGate, _innerGate;
        private SiegeLadder _southLadder, _northLadder;
        private BatteringRam _ram;
        private Formation _southLane, _northLane;
        private bool _southUp, _northUp;
        private readonly List<(Agent Agent, WorldPosition Spot)> _wallArchers = new List<(Agent, WorldPosition)>();
        private readonly List<(Agent Agent, WorldPosition Spot)> _fieldArchers = new List<(Agent, WorldPosition)>();
        private bool _hackingInner, _innerFell, _laneCharged, _allCharge, _yardCharged, _crowdLogged;
        private DestructableComponent _innerBody;
        private float _hackedFor;

        private readonly List<WorldPosition> _doorSpots = new List<WorldPosition>();
        private readonly List<Agent> _doorQueue = new List<Agent>();
        private readonly Dictionary<Agent, int> _doorPlace = new Dictionary<Agent, int>();
        private float _check, _keepWander, _hunterWander, _keepScream, _hunterScream, _lastStand = -1f, _roundTime;

        public SotorGravemootSiege() : this(DefaultAttackers, DefaultDefenders)
        {
        }

        public SotorGravemootSiege(int attackers, int defenders)
        {
            _attackerCount = attackers;
            _defenderCount = defenders;
        }

        private readonly Dictionary<Agent, BattleSideEnum> _scored = new Dictionary<Agent, BattleSideEnum>();
        private SotorRoundScoreVM ScoreBar => Mission?.GetMissionBehavior<SotorRoundScoreView>()?.Score;

        public override void OnAgentBuild(Agent agent, Banner banner)
        {
            base.OnAgentBuild(agent, banner);
            if (!IsActive || agent == null || !agent.IsHuman || _attackers == null || (agent.Team != _attackers && agent.Team != _defenders)) return;
            BattleSideEnum side = agent.Team.Side;
            _scored[agent] = side;
            Try("the battle bar", () => ScoreBar?.Count(side, agent.Character, 1, 0, 0, 0));
        }

        public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
        {
            if (affectedAgent != null && _scored.TryGetValue(affectedAgent, out BattleSideEnum side))
            {
                _scored.Remove(affectedAgent);
                bool killed = agentState == AgentState.Killed, down = agentState == AgentState.Unconscious;
                Try("the battle bar", () => ScoreBar?.Count(side, affectedAgent.Character, -1, killed ? 1 : 0, down ? 1 : 0, killed || down ? 0 : 1));
            }
            base.OnAgentRemoved(affectedAgent, affectorAgent, agentState, blow);
        }

        protected override void ClearSand()
        {
            _scored.Clear();
            Try("the battle bar", () => ScoreBar?.EndRound());
            if (_innerHitsWatched && _innerBody != null) _innerBody.OnHitTaken -= InnerGateHit;
            _innerHitsWatched = false;
        }

        protected override void Setup()
        {
            Try("the props in the castle", HidePropsInCastle);
            Try("the ladders' openings", OpenTheLadderTops);
            Try("the castle's navmesh", () => SetCastleFaces(true));

            Try("the palisade's torches", () => SotorSiegeWallTorches.Light(Mission));

            _attackers = AddTeam(BattleSideEnum.Attacker, AttackerColor, AttackerColor2, Clan.PlayerClan?.Banner);
            _defenders = AddTeam(BattleSideEnum.Defender, DefenderColor, DefenderColor2, CampaignBehaviors.SotorRestlessDeadBehavior.RestlessClan?.Banner);
            Mission.PlayerTeam = _attackers;
            _scored.Clear();
            Try("the battle bar", () => ScoreBar?.BeginRound(_attackers.Banner, _defenders.Banner, AttackerColor, DefenderColor));
            FindGates();
            FindMachines();

            int attackerArchers = (int)Math.Round(_attackerCount * AttackerArcherShare);
            int defenderArchers = (int)Math.Round(_defenderCount * DefenderArcherShare);

            var roster = Roster(0);
            Formation attackInf = _attackers.GetFormation(FormationClass.Infantry);
            Formation yardInf = _defenders.GetFormation(FormationClass.Infantry);
            var named = roster.Where(r => r.Group == Group.NebThree || r.Group == Group.VashChampion).ToList();
            var wraith = roster.Where(r => r.Group == Group.WraithChampion).ToList();

            Spawn(CharacterObject.PlayerCharacter, Group.Player, _attackers, null, OnSand(YouSpot), new Vec2(-1f, 0f),
                OwnArmor(CharacterObject.PlayerCharacter), false);

            int infantry = _attackerCount - attackerArchers;
            int gateCount = (int)Math.Round(infantry * GateShare);
            int southCount = (infantry - gateCount) / 2, northCount = infantry - gateCount - southCount;
            _southLane = _attackers.GetFormation(FormationClass.HeavyInfantry);
            _northLane = _attackers.GetFormation(FormationClass.Skirmisher);

            attackInf.BeginSpawn(gateCount + named.Count, false);
            for (int i = 0; i < named.Count; i++)
                Spawn(named[i].Who, named[i].Group, _attackers, attackInf, OnSand(AttackerFront + new Vec2(1f, -3f + i * 1.5f)), new Vec2(-1f, 0f),
                    OwnArmor(named[i].Who), false);
            int aInf = SpawnRanks(_attackers, attackInf, Infantry, gateCount, AttackerFront.x + 2.5f, 1f, new Vec2(-1f, 0f), LaneSouthMaxY, LaneNorthMinY);
            attackInf.EndSpawn();
            _southLane.BeginSpawn(southCount, false);
            aInf += SpawnRanks(_attackers, _southLane, LadderInfantry, southCount, AttackerFront.x + 2.5f, 1f, new Vec2(-1f, 0f), BlockMinY + 2f, LaneSouthMaxY - 0.6f);
            _southLane.EndSpawn();
            _northLane.BeginSpawn(northCount, false);
            aInf += SpawnRanks(_attackers, _northLane, LadderInfantry, northCount, AttackerFront.x + 2.5f, 1f, new Vec2(-1f, 0f), LaneNorthMinY + 0.6f, BlockMaxY - 2f);
            _northLane.EndSpawn();

            Formation attackArc = _attackers.GetFormation(FormationClass.Ranged);
            attackArc.BeginSpawn(attackerArchers, false);
            int aArc = SpawnRanks(_attackers, attackArc, Archers, attackerArchers, AttackerFront.x + 14f, 1f, new Vec2(-1f, 0f));
            attackArc.EndSpawn();

            List<Vec3> perches = Perches();
            int up = Math.Min(defenderArchers, perches.Count);
            Formation wallArc = _defenders.GetFormation(FormationClass.Ranged);
            wallArc.BeginSpawn(up, false);
            for (int i = 0; i < up; i++)
            {
                Agent archer = SpawnTroop(_defenders, wallArc, Pick(Archers), perches[i], new Vec2(1f, 0f), null);
                if (archer != null) _wallArchers.Add((archer, new WorldPosition(Mission.Scene, perches[i])));
            }
            wallArc.EndSpawn();
            Formation yardArc = _defenders.GetFormation(FormationClass.Skirmisher);
            yardArc.BeginSpawn(defenderArchers - up, false);
            int dYardArc = SpawnRanks(_defenders, yardArc, Archers, defenderArchers - up, YardMaxX - 6f, -1f, new Vec2(1f, 0f));
            yardArc.EndSpawn();
            yardInf.BeginSpawn(_defenderCount - defenderArchers + wraith.Count, false);
            foreach (var w in wraith)
                Spawn(w.Who, w.Group, _defenders, yardInf, OnSand(YardCenter + new Vec2(6f, 0f)), new Vec2(1f, 0f), OwnArmor(w.Who), false);
            int dInf = SpawnRanks(_defenders, yardInf, Infantry, _defenderCount - defenderArchers, YardMaxX - 2f, -1f, new Vec2(1f, 0f));
            yardInf.EndSpawn();

            _keepLord = SpawnLord(_defenders, KeepLordSpot, new Vec2(1f, 0f), KeepLordOutfit);
            _attackerLord = SpawnLord(_attackers, HunterSpot, new Vec2(-1f, 0f), HunterOutfit);

            attackInf.SetMovementOrder(MovementOrder.MovementOrderMove(new WorldPosition(Mission.Scene, OnSand(GateWait))));
            attackInf.SetFacingOrder(FacingOrder.FacingOrderLookAtDirection(new Vec2(-1f, 0f)));
            _southLane.SetMovementOrder(MovementOrder.MovementOrderMove(new WorldPosition(Mission.Scene, OnSand(SouthLadderWait))));
            _southLane.SetFacingOrder(FacingOrder.FacingOrderLookAtDirection(new Vec2(-1f, 0f)));
            _northLane.SetMovementOrder(MovementOrder.MovementOrderMove(new WorldPosition(Mission.Scene, OnSand(NorthLadderWait))));
            _northLane.SetFacingOrder(FacingOrder.FacingOrderLookAtDirection(new Vec2(-1f, 0f)));
            Try("the ram's crew", () => { if (_ram != null && attackInf.CountOfUnits > 0) attackInf.StartUsingMachine(_ram); });
            Try("the south ladder's crew", () => { if (_southLadder != null && _southLane.CountOfUnits > 0) _southLane.StartUsingMachine(_southLadder); });
            Try("the north ladder's crew", () => { if (_northLadder != null && _northLane.CountOfUnits > 0) _northLane.StartUsingMachine(_northLadder); });
            attackArc.SetMovementOrder(MovementOrder.MovementOrderMove(new WorldPosition(Mission.Scene, OnSand(ArcherLine))));
            attackArc.SetFacingOrder(FacingOrder.FacingOrderLookAtDirection(new Vec2(-1f, 0f)));
            Try("the archers' spots", () => PlaceFieldArchers(attackArc));
            yardInf.SetMovementOrder(MovementOrder.MovementOrderMove(new WorldPosition(Mission.Scene, OnSand(YardCenter + new Vec2(8f, 0f)))));
            yardArc.SetMovementOrder(MovementOrder.MovementOrderMove(new WorldPosition(Mission.Scene, OnSand(YardCenter + new Vec2(2f, 0f)))));
            KeepWallArchers(true);

            foreach (Agent a in Mission.Agents.Where(a => a.IsHuman && a != Agent.Main && (a.Team == _attackers || a.Team == _defenders)))
                a.SetWatchState(Agent.WatchState.Alarmed);
            Try("the catapults", PlaceCatapults);

            var machines = Mission.MissionObjects.OfType<SiegeWeapon>().ToList();
            SotorLog.Info($"Gravemoot siege: {aInf + aArc + named.Count} attackers ({aArc} archers; Nebby's three and Vashti's champion among "
                          + $"them) + you + their lord against {dInf + up + dYardArc + wraith.Count} defenders ({up} archers on the wall of "
                          + $"{perches.Count} spots found, {dYardArc} in the yard; the wraith's champion: {wraith.Count}) + the keep's lord; "
                          + $"{_fieldArchers.Count} attacking archers at their spots behind the stakes; "
                          + $"machines: {machines.Count} ({string.Join(", ", machines.Select(m => m.GetType().Name))}); gates: outer "
                          + $"{(_outerGate != null ? "found" : "MISSING")}, inner {(_innerGate != null ? "found" : "MISSING")}; lanes: gate "
                          + $"{attackInf.CountOfUnits}, south ladder {_southLane.CountOfUnits} ({(_southLadder != null ? "found" : "MISSING")}), "
                          + $"north ladder {_northLane.CountOfUnits} ({(_northLadder != null ? "found" : "MISSING")}), ram {(_ram != null ? "found" : "MISSING")}.");
        }

        private void FindMachines()
        {
            foreach (SiegeWeapon machine in Mission.MissionObjects.OfType<SiegeWeapon>())
            {
                if (!machine.GameEntity.HasTag(SiegeTag)) continue;
                if (machine is BatteringRam ram) _ram = ram;
                else if (machine is SiegeLadder ladder)
                {
                    if (machine.GameEntity.GlobalPosition.y < SandCenter.y) _southLadder = ladder;
                    else _northLadder = ladder;
                }
            }
        }

        private void FindGates()
        {
            foreach (CastleGate gate in Mission.MissionObjects.OfType<CastleGate>())
            {
                if (!gate.GameEntity.HasTag(SiegeTag)) continue;
                if (gate.GameEntity.HasTag("outer_gate")) _outerGate = gate;
                else if (gate.GameEntity.HasTag("inner_gate")) _innerGate = gate;
            }

            _innerBody = _innerGate?.GameEntity.GetFirstScriptOfType<DestructableComponent>();
            if (_innerBody != null && !_innerHitsWatched)
            {
                _innerBody.OnHitTaken += InnerGateHit;
                _innerHitsWatched = true;
            }
        }

        private List<Vec3> Perches()
        {
            var found = new List<Vec3>();
            for (float y = WingMinY; y <= WingMaxY; y += WingStep)
            {
                Vec3 best = Vec3.Invalid;
                float bestOff = float.MaxValue;
                for (float x = ScanMinX; x <= ScanMaxX; x += ScanStep)
                {
                    if (!SurfaceAt(new Vec2(x, y), out float z, out float height)) continue;
                    float off = Math.Abs(height - WalkHeight);
                    if (off > WalkTolerance || off >= bestOff) continue;
                    bestOff = off;
                    best = new Vec3(x, y, z + 0.1f);
                }
                if (best.IsValid) found.Add(best);
            }
            return found;
        }

        private void OpenTheLadderTops()
        {
            GameEntity gatehouse = Mission.Scene.FindEntitiesWithTag(SiegeTag)
                .FirstOrDefault(e => e.Parent == null && e.GlobalPosition.AsVec2.DistanceSquared(GatehouseAt) < 1f);
            if (gatehouse == null)
            {
                SotorLog.Warn("Gravemoot siege: no gatehouse found; the ladders' tops stay shut.");
                return;
            }
            var opened = new List<string>();
            foreach (string name in LadderMerlons)
            {
                GameEntity merlon = ChildNamed(gatehouse, name);
                if (merlon == null)
                {
                    SotorLog.Warn($"Gravemoot siege: the gatehouse has no {name}; that ladder's top stays shut.");
                    continue;
                }

                Vec3 lo = merlon.GlobalBoxMin, hi = merlon.GlobalBoxMax;
                merlon.SetVisibilityExcludeParents(false);
                merlon.SetPhysicsState(false, true);
                opened.Add($"{name} over x {lo.x:0.0}-{hi.x:0.0}, y {lo.y:0.0}-{hi.y:0.0}");
            }
            SotorLog.Info($"Gravemoot siege: the ladders' tops opened: {string.Join(", ", opened)}.");
        }

        private static GameEntity ChildNamed(GameEntity e, string name)
        {
            for (int i = 0; i < e.ChildCount; i++)
            {
                GameEntity child = e.GetChild(i);
                if (child == null) continue;
                if (child.Name == name) return child;
                GameEntity deeper = ChildNamed(child, name);
                if (deeper != null) return deeper;
            }
            return null;
        }

        private void PlaceFieldArchers(Formation archers)
        {
            _fieldArchers.Clear();
            var units = _attackers.ActiveAgents.Where(a => a.Formation == archers && a.IsHuman).ToList();
            int perRow = Math.Max(1, (int)Math.Ceiling(units.Count / 4f));
            for (int i = 0; i < units.Count; i++)
            {
                var fence = ArcherFences[i % 2];
                int k = i / 2, row = k % 2, at = k / 2;
                float step = (fence.To - fence.From) / perRow;
                float y = fence.From + (at + 0.25f + row * 0.5f) * step;
                Vec2 spot = new Vec2(row == 0 ? ArcherRowX0 : ArcherRowX1, Math.Min(y, fence.To));
                _fieldArchers.Add((units[i], new WorldPosition(Mission.Scene, OnSand(spot))));
            }
            KeepFieldArchers(true);
        }

        private void KeepFieldArchers(bool always)
        {
            foreach (var w in _fieldArchers)
            {
                if (w.Agent == null || !w.Agent.IsActive()) continue;
                if (!always && w.Agent.Position.AsVec2.DistanceSquared(w.Spot.AsVec2) < 1f) continue;
                WorldPosition spot = w.Spot;
                w.Agent.SetScriptedPosition(ref spot, false);
            }
        }

        private bool SurfaceAt(Vec2 at, out float z, out float height)
        {
            float ground = Mission.Scene.GetGroundHeightAtPosition(new Vec3(at.x, at.y, 0f));
            z = height = 0f;
            Vec3 top = new Vec3(at.x, at.y, RayTop), bottom = new Vec3(at.x, at.y, ground - 1f);
            if (!Mission.Scene.RayCastForClosestEntityOrTerrain(top, bottom, out float distance, 0.05f)) return false;
            z = RayTop - distance;
            height = z - ground;
            return true;
        }

        private static readonly List<(GameEntity Entity, bool Physics)> HiddenProps = new List<(GameEntity, bool)>();
        private static Mission _propsMission;

        private void HidePropsInCastle()
        {
            if (_propsMission != Mission)
            {
                HiddenProps.Clear();
                _propsMission = Mission;
            }
            var all = new List<GameEntity>();
            Mission.Scene.GetEntities(ref all);
            int listed = 0, tagged = 0;
            foreach (GameEntity e in all)
            {
                if (e == null || e.Parent != null) continue;
                Vec3 p = e.GlobalPosition;
                if (p.x < FootMinX || p.x > FootMaxX || p.y < FootMinY || p.y > FootMaxY || p.z < FootMinZ || p.z > FootMaxZ) continue;

                if (e.HasTag(SiegeTag) || e.HasTag("outer_gate") || e.HasTag("inner_gate") || e.HasTag(SotorSiegeWallTorches.Tag)) continue;
                string name = (e.Name ?? "").ToLowerInvariant();
                if (name.StartsWith("sp_") || name.Contains("barrier") || name.Contains("audience") || name.Contains("crowd")
                    || name.Contains("skeleton") || name.Contains(SiegeTag) || name.Contains("grandstand")) continue;
                if (HideProp(e)) listed++;
            }
            foreach (GameEntity e in Mission.Scene.FindEntitiesWithTag(CastlePropTag).ToList())
                if (e != null && e.Parent == null && HideProp(e)) tagged++;
            SotorLog.Info($"Gravemoot siege: {listed + tagged} prop(s) inside the castle's footprint hidden ({listed} from the scene's list, "
                          + $"{tagged} more by their tag).");
        }

        private static bool HideProp(GameEntity e)
        {
            if (!e.GetVisibilityExcludeParents()) return false;
            HiddenProps.Add((e, e.GetPhysicsState()));
            e.SetVisibilityExcludeParents(false);
            e.SetPhysicsState(false, true);
            return true;
        }

        private static void ShowCastleProps()
        {
            Mission mission = Mission.Current;
            if (mission == null || mission != _propsMission || HiddenProps.Count == 0)
            {
                HiddenProps.Clear();
                return;
            }
            int shown = 0;
            foreach (var (entity, physics) in HiddenProps)
            {
                try
                {
                    entity.SetVisibilityExcludeParents(true);
                    entity.SetPhysicsState(physics, true);
                    shown++;
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Gravemoot siege: a castle prop not shown again ({ex.GetType().Name}): {ex.Message}");
                }
            }
            HiddenProps.Clear();
            SotorLog.Info($"Gravemoot siege: the castle is gone; its {shown} prop(s) are back on the sand.");
        }

        private int SpawnRanks(Team team, Formation formation, (string Id, int Weight)[] mix, int count, float frontX, float step, Vec2 facing,
            float bandMinY = float.NaN, float bandMaxY = float.NaN)
        {
            if (count <= 0) return 0;
            float minY = BlockMinY + 2f, maxY = BlockMaxY - 2f;
            if (team == _defenders) { minY = YardMinY; maxY = YardMaxY; }
            if (!float.IsNaN(bandMinY)) { minY = bandMinY; maxY = bandMaxY; }
            int perRank = Math.Max(1, (int)((maxY - minY) / 1.2f));
            int spawned = 0;
            for (int i = 0; i < count; i++)
            {
                int rank = i / perRank, file = i % perRank;
                float x = frontX + step * rank * 1.4f;
                float y = minY + file * 1.2f + (rank % 2) * 0.6f;
                if (SpawnTroop(team, formation, Pick(mix), OnSand(new Vec2(x, y)), facing, null) != null) spawned++;
            }
            return spawned;
        }

        private Agent SpawnTroop(Team team, Formation formation, CharacterObject who, Vec3 at, Vec2 facing, Equipment eq, bool withBanner = false)
        {
            if (who == null) return null;
            var build = new AgentBuildData(new SimpleAgentOrigin(who))
                .Team(team)
                .InitialPosition(at)
                .InitialDirection(facing)
                .NoHorses(true)
                .ClothingColor1(team.Color)
                .ClothingColor2(team.Color2)
                .Controller(AgentControllerType.AI);
            if (formation != null) build.Formation(formation);

            if (withBanner && team.Banner != null) build.Banner(team.Banner);
            if (eq != null) build.Equipment(eq);
            Agent agent = Mission.SpawnAgent(build);
            agent.FadeIn();
            return agent;
        }

        private Agent SpawnLord(Team team, Vec2 spot, Vec2 facing, (EquipmentIndex Slot, string Id)[] outfit)
        {
            CharacterObject who = LordBodies.Select(Get).FirstOrDefault(c => c != null);
            if (who == null)
            {
                SotorLog.Warn("Gravemoot siege: no lord's character loaded.");
                return null;
            }
            var eq = new Equipment();
            foreach (var piece in outfit) Give(eq, piece.Slot, piece.Id);
            Agent lord = SpawnTroop(team, null, who, OnSand(spot), facing, eq, true);
            if (lord == null) return null;
            SotorLog.Info($"Gravemoot siege: a lord for the {team.Side} with {(eq[EquipmentIndex.Weapon0].IsEmpty ? "no flag" : eq[EquipmentIndex.Weapon0].Item.StringId)}"
                          + $"{(team.Banner != null ? ", his side's banner on it" : ", no banner for its cloth")}.");
            WorldPosition stay = new WorldPosition(Mission.Scene, OnSand(spot));
            lord.SetScriptedPosition(ref stay, false);
            Try("the captain's torch", () => ArmCaptain(lord));
            return lord;
        }

        private void ArmCaptain(Agent lord)
        {
            lord.SetAgentFlags(lord.GetAgentFlags() & ~(AgentFlag.CanAttack | AgentFlag.CanDefend));
            HoldTorchAndFlag(lord);
            sbyte hand = lord.Monster != null ? lord.Monster.MainHandItemBoneIndex : (sbyte)-1;
            if (Items.SotorFireBallsFlameLogic.FlameOnBone(Mission.Scene, lord, hand, TorchTip, out _, out ParticleSystem fire, out _))
                _torchFires[lord] = fire;
            SotorLog.Info($"Gravemoot siege: a captain's torch drawn{(_torchFires.ContainsKey(lord) ? " and lit" : ", not lit")}, his flag in the other hand ({lord.WieldedWeapon.Item?.StringId} / {lord.WieldedOffhandWeapon.Item?.StringId}).");
        }

        private static void HoldTorchAndFlag(Agent lord)
        {
            if (lord.GetPrimaryWieldedItemIndex() != EquipmentIndex.Weapon0)
                lord.TryToWieldWeaponInSlot(EquipmentIndex.Weapon0, Agent.WeaponWieldActionType.Instant, true);
            if (lord.GetOffhandWieldedItemIndex() != EquipmentIndex.Weapon1)
                lord.TryToWieldWeaponInSlot(EquipmentIndex.Weapon1, Agent.WeaponWieldActionType.Instant, true);
        }

        private void KeepTorchesUp()
        {
            foreach (Agent lord in new[] { _keepLord, _attackerLord })
                if (lord != null && lord.IsActive()) HoldTorchAndFlag(lord);
        }

        protected override void Tick(float dt)
        {

            _roundTime += dt;
            _check -= dt;
            if (_check <= 0f)
            {
                _check = 1f;
                Try("the gates", PressTheGates);
                Try("the ladders", PressTheLadders);
                Try("the captains' torches", KeepTorchesUp);
                Try("the defenders' yard", ChargeIntoTheBreach);
                Try("the wall archers", () => KeepWallArchers(false));
                if (!_allCharge) Try("the field archers", () => KeepFieldArchers(false));
                Try("the last stand", LastStand);
                if (_roundTime > TimeLimit) DecideOnSkip();
            }
            if (Over) return;

            if (SotorLog.DebugOn) Try("the AI watch", () => WatchTheAI(dt));
            Try("the catapults", () => TickCatapults(dt));
            Try("the Elder's heckles", ElderHeckles);
            Flee(ref _keepWander, _keepLord, YardMinX, YardMaxX - 8f, YardMinY, YardMaxY, true);
            Flee(ref _hunterWander, _attackerLord, RearMinX, RearMaxX, RearMinY, RearMaxY, false);
            Run(ref _keepWander, _keepLord, YardMinX, YardMaxX - 8f, YardMinY, YardMaxY);
            HoldSpot(ref _hunterWander, _attackerLord, HunterSpot);
            Scream(ref _keepScream, _keepLord, dt);
            Scream(ref _hunterScream, _attackerLord, dt);
            _keepWander -= dt;
            _hunterWander -= dt;
        }

        private void PressTheGates()
        {
            Formation inf = _attackers.GetFormation(FormationClass.Infantry);
            bool outerDown = _outerGate == null || _outerGate.IsDestroyed || _outerGate.IsGateOpen;
            bool innerDown = _innerGate == null || _innerGate.IsDestroyed || _innerGate.IsGateOpen;
            bool ramWorks = _ram != null && !_ram.IsDestroyed && !_ram.IsDisabled;
            if (!_allCharge && (innerDown && outerDown || _attackers.ActiveAgents.Any(a => a.IsHuman && a.Position.x < CastleBackX)))
            {
                _allCharge = true;
                foreach (var w in _fieldArchers)
                    if (w.Agent != null && w.Agent.IsActive()) w.Agent.DisableScriptedMovement();
                _fieldArchers.Clear();
                foreach (Formation f in new[] { _southLane, _northLane, _attackers.GetFormation(FormationClass.Ranged) })
                    if (f != null && f.CountOfUnits > 0) f.SetMovementOrder(MovementOrder.MovementOrderCharge);
                SotorLog.Info($"Gravemoot siege: the way is open; the attackers charge (outer gate {(outerDown ? "down" : "standing")}, "
                              + $"inner gate {(innerDown ? "down" : "standing")}, ram {(ramWorks ? "at work" : "gone")}).");
            }

            if (_allCharge && !_laneCharged && (innerDown && outerDown || !outerDown && !ramWorks))
            {
                _laneCharged = true;
                if (inf != null && inf.CountOfUnits > 0) inf.SetMovementOrder(MovementOrder.MovementOrderCharge);
                SotorLog.Info($"Gravemoot siege: the gate's lane charges ({(outerDown ? "both gates down" : "no ram for the outer gate")}).");
            }
            if (_innerGate == null) return;
            if (innerDown)
            {
                if (!_hackingInner || _innerFell) return;
                _innerFell = true;

                foreach (Agent a in _doorQueue)
                {
                    if (a == null || !a.IsActive()) continue;
                    a.DisableScriptedMovement();
                    a.DisableScriptedCombatMovement();
                }
                _doorQueue.Clear();
                _doorPlace.Clear();
                _laneCharged = true;
                if (inf != null && inf.CountOfUnits > 0) inf.SetMovementOrder(MovementOrder.MovementOrderCharge);
                SotorLog.Info($"Gravemoot siege: the inner gate is down ({_hackedFor:0} s after the order); the gate's lane charges.");
                return;
            }
            if (outerDown && !_hackingInner)
            {
                _hackingInner = true;

                _watchDone = false;

                GameEntity inner = Mission.Scene.FindEntitiesWithTag("inner_gate").FirstOrDefault(e => e.HasTag(SiegeTag));
                if (inner == null) return;
                inf.SetMovementOrder(MovementOrder.MovementOrderAttackEntity(inner, false));
                if (_innerBody == null) _innerBody = _innerGate.GameEntity.GetFirstScriptOfType<DestructableComponent>();
                Try("the door rows", DoorSpots);
                SotorLog.Info($"Gravemoot siege: the outer gate is down; the gate's lane ({inf.CountOfUnits}) hacks at the inner gate "
                              + $"({_doorSpots.Count} places in rows before its door){(_allCharge ? ", the rest charging already" : "")}.");
                return;
            }
            if (_hackingInner) Try("the inner gate's hackers", () => HackAtTheGate(inf));
        }

        private void HackAtTheGate(Formation inf)
        {
            _hackedFor += 1f;
            Vec2 gate = _innerGate.GameEntity.GlobalPosition.AsVec2;
            _doorQueue.RemoveAll(a => a == null || !a.IsActive());
            var fresh = new List<(Agent Agent, float D2)>();
            foreach (Agent a in _attackers.ActiveAgents)
            {
                if (!a.IsHuman || a == Agent.Main || a.Formation != inf || _doorPlace.ContainsKey(a)) continue;
                float d2 = a.Position.AsVec2.DistanceSquared(gate);
                if (d2 <= GateHold * GateHold) fresh.Add((a, d2));
            }
            foreach (var f in fresh.OrderBy(f => f.D2))
            {
                _doorQueue.Add(f.Agent);
                _doorPlace[f.Agent] = -1;
            }
            Agent nearest = null;
            float nearestD2 = float.MaxValue;
            int crowd = 0;
            for (int i = 0; i < _doorQueue.Count; i++)
            {
                Agent a = _doorQueue[i];
                a.SetScriptedTargetEntity(_innerGate.GameEntity, Agent.AISpecialCombatModeFlags.None, false);
                if (i < _doorSpots.Count && _doorPlace[a] != i)
                {
                    WorldPosition spot = _doorSpots[i];
                    a.SetScriptedPosition(ref spot, false);
                    _doorPlace[a] = i;
                }
                float d2 = a.Position.AsVec2.DistanceSquared(gate);
                if (d2 > CrowdReach * CrowdReach) continue;
                crowd++;
                if (d2 < nearestD2) { nearestD2 = d2; nearest = a; }
            }
            if (_innerBody == null || _innerBody.IsDestroyed || crowd < GateCrowd || nearest == null) return;
            int blow = (int)Math.Ceiling(_innerBody.MaxHitPoint / CrowdSeconds);
            MissionWeapon weapon = nearest.WieldedWeapon;
            Vec3 at = _innerGate.GameEntity.GlobalPosition + new Vec3(0f, 0f, 1.2f);
            Vec3 dir = (at - nearest.Position).NormalizedCopy();
            _crowdBlow = true;
            try
            {
                _innerBody.TriggerOnHit(nearest, blow, at, dir, in weapon, -1, null);
            }
            finally
            {
                _crowdBlow = false;
            }
            if (_crowdLogged) return;
            _crowdLogged = true;
            SotorLog.Info($"Gravemoot siege: {crowd} attackers at the inner gate ({_hackedFor:0} s after the order); their blows take "
                          + $"{blow} of its {_innerBody.MaxHitPoint:0} hit points a second (it has {_innerBody.HitPoint:0} left).");
        }

        private void DoorSpots()
        {
            _doorSpots.Clear();
            if (_innerGate == null) return;
            MatrixFrame frame = _innerGate.GameEntity.GetGlobalFrame();
            Vec2 origin = frame.origin.AsVec2;
            Vec2 forward = frame.rotation.f.AsVec2.Normalized(), across = frame.rotation.s.AsVec2.Normalized();
            if (_outerGate != null && forward.DotProduct(_outerGate.GameEntity.GlobalPosition.AsVec2 - origin) < 0f) forward = -forward;
            for (int row = 0; row < DoorRows; row++)
            {
                int files = row % 2 == 0 ? 4 : 3;
                foreach (float off in Enumerable.Range(0, files).Select(k => (k - (files - 1) / 2f) * DoorFileStep).OrderBy(o => Math.Abs(o)))
                {
                    Vec2 at = origin + forward * (DoorFirstRow + row * DoorRowStep) + across * off;
                    _doorSpots.Add(new WorldPosition(Mission.Scene, OnSand(at)));
                }
            }
        }

        private bool _innerHitsWatched, _crowdBlow;
        private int _menHits, _yourHits;
        private float _menDamage, _yourDamage, _crowdDamage;

        private void InnerGateHit(DestructableComponent target, Agent attacker, in MissionWeapon weapon, ScriptComponentBehavior by, int damage)
        {
            if (_crowdBlow)
            {
                _crowdDamage += damage;
                return;
            }
            if (attacker != null && attacker == Agent.Main)
            {
                _yourHits++;
                _yourDamage += damage;
                return;
            }
            _menHits++;
            _menDamage += damage;
        }

        private const float WatchEvery = 4f, FootReach = 3f, LadderSide = 1.2f, LadderTopRun = 3.6f, OffGround = 0.7f;
        private float _watchIn = WatchEvery;
        private bool _watchDone;

        private sealed class LaneWatch
        {
            public SiegeLadder Ladder;
            public Formation Lane;
            public string Side;
            public Vec3 Foot;
            public Vec2 ToWall, Across;
            public int Lifting, AtFoot, OnLadder, OnWalk, Elsewhere, Queued;
            public Agent Near1, Near2;
            public float D1 = float.MaxValue, D2 = float.MaxValue;
        }

        private void WatchTheAI(float dt)
        {
            if (_watchDone || _attackers == null) return;
            _watchIn -= dt;
            if (_watchIn > 0f) return;
            _watchIn = WatchEvery;

            if (_allCharge && (!_hackingInner || _innerFell)) _watchDone = true;
            var lanes = new List<LaneWatch>(2);
            foreach (var (ladder, lane, side) in new[] { (_southLadder, _southLane, "south"), (_northLadder, _northLane, "north") })
            {
                if (ladder == null || lane == null) continue;
                MatrixFrame frame = ladder.GameEntity.GetGlobalFrame();
                Vec2 toWall = frame.rotation.f.AsVec2.Normalized();
                lanes.Add(new LaneWatch { Ladder = ladder, Lane = lane, Side = side, Foot = frame.origin, ToWall = toWall, Across = new Vec2(-toWall.y, toWall.x) });
            }
            bool gateWatch = _hackingInner && _innerGate != null;
            Vec2 gate = gateWatch ? _innerGate.GameEntity.GlobalPosition.AsVec2 : Vec2.Zero;
            int g3 = 0, g6 = 0, g12 = 0, swinging = 0, targeting = 0;
            foreach (Agent a in _attackers.ActiveAgents)
            {
                if (!a.IsHuman) continue;
                Vec3 p = a.Position;
                foreach (LaneWatch w in lanes)
                {
                    if (a.Formation != w.Lane) continue;
                    Vec2 rel = p.AsVec2 - w.Foot.AsVec2;
                    float along = rel.DotProduct(w.ToWall), off = Math.Abs(rel.DotProduct(w.Across)), d2 = rel.LengthSquared;
                    bool alongLadder = off < LadderSide && along > -0.5f && along < LadderTopRun;
                    if (a.IsUsingGameObject) w.Lifting++;
                    else if (p.z >= WalkHeight - WalkTolerance && !alongLadder) w.OnWalk++;
                    else if (p.z - w.Foot.z > OffGround && alongLadder) w.OnLadder++;
                    else if (d2 < FootReach * FootReach) w.AtFoot++;
                    else w.Elsewhere++;
                    if (a.IsInLadderQueue) w.Queued++;
                    if (d2 < w.D1)
                    {
                        w.Near2 = w.Near1;
                        w.D2 = w.D1;
                        w.Near1 = a;
                        w.D1 = d2;
                    }
                    else if (d2 < w.D2)
                    {
                        w.Near2 = a;
                        w.D2 = d2;
                    }
                    break;
                }
                if (!gateWatch) continue;
                float g2 = p.AsVec2.DistanceSquared(gate);
                if (g2 > 144f) continue;
                g12++;
                if (g2 <= 36f) g6++;
                if (g2 <= 9f) g3++;
                if (Swinging(a)) swinging++;
                if (a.GetScriptedCombatFlags().HasAnyFlag(Agent.AISpecialCombatModeFlags.AttackEntity)) targeting++;
            }
            foreach (LaneWatch w in lanes)
            {
                SotorLog.Info($"Gravemoot siege AI: the {w.Side} lane ({w.Lane.CountOfUnits}), its ladder {w.Ladder.State}, order "
                              + $"{w.Lane.GetReadonlyMovementOrderReference().OrderType}: lifting {w.Lifting}, at the foot {w.AtFoot}, on the "
                              + $"ladder {w.OnLadder}, on the wall-walk {w.OnWalk}, elsewhere {w.Elsewhere}; in its queue {w.Queued}. "
                              + $"Nearest the foot: {Sample(w.Near1, w.Ladder)}; {Sample(w.Near2, w.Ladder)}.");
            }
            if (!gateWatch) return;
            int placed = 0;
            for (int i = 0; i < _doorQueue.Count && i < _doorSpots.Count; i++)
                if (_doorQueue[i] != null && _doorQueue[i].IsActive() && _doorQueue[i].Position.AsVec2.DistanceSquared(_doorSpots[i].AsVec2) < 0.5f) placed++;
            Formation inf = _attackers.GetFormation(FormationClass.Infantry);
            string median = inf != null && inf.CountOfUnits > 0 ? $"{inf.CachedMedianPosition.AsVec2.Distance(gate):0.0} m" : "-";
            SotorLog.Info($"Gravemoot siege AI: the inner gate ({(_innerBody != null ? $"{_innerBody.HitPoint:0} of {_innerBody.MaxHitPoint:0}" : "?")} "
                          + $"hit points): attackers within 3 / 6 / 12 m {g3} / {g6} / {g12}; of those {swinging} swinging, {targeting} with it "
                          + $"as their target; {_doorQueue.Count} in the door rows ({_doorSpots.Count} places, {placed} standing at theirs); the gate lane "
                          + $"({inf?.CountOfUnits ?? 0}) order {(inf != null ? inf.GetReadonlyMovementOrderReference().OrderType.ToString() : "-")}, "
                          + $"its median {median} off. Its hit points taken by the men's own blows {_menDamage:0} ({_menHits} hits), "
                          + $"yours {_yourDamage:0} ({_yourHits}), the crowd's {_crowdDamage:0}.");
        }

        private static bool Swinging(Agent a)
        {
            Agent.ActionCodeType t = a.GetCurrentActionType(1);
            return (t >= Agent.ActionCodeType.ReadyMelee && t <= Agent.ActionCodeType.BlockedMelee) || t == Agent.ActionCodeType.HitObject;
        }

        private static string Sample(Agent a, SiegeLadder ladder)
        {
            if (a == null || !a.IsActive()) return "-";
            Vec3 p = a.Position;
            Agent target = a.GetTargetAgent();
            return $"({p.x:0.0}, {p.y:0.0}, z {p.z:0.0}) face {a.GetCurrentNavigationFaceId()} flags {a.GetScriptedFlags()} "
                   + $"queued {(a.IsInLadderQueue ? "yes" : "no")} path via {ladder.OnWallNavMeshId} "
                   + $"{(a.HasPathThroughNavigationFaceIdFromDirection(ladder.OnWallNavMeshId, Vec2.Zero) ? "yes" : "no")} "
                   + $"speed {a.GetCurrentVelocity().Length:0.0} target {(target != null ? $"z {target.Position.z:0.0}" : "none")}";
        }

        private void PressTheLadders()
        {
            if (_allCharge) return;
            PressLadder(_southLadder, _southLane, SouthLadderWait, ref _southUp, "south");
            PressLadder(_northLadder, _northLane, NorthLadderWait, ref _northUp, "north");
        }

        private void PressLadder(SiegeLadder ladder, Formation lane, Vec2 wait, ref bool up, string side)
        {
            if (ladder == null || lane == null || lane.CountOfUnits == 0) return;
            bool onWall = LadderUp(ladder);
            if (onWall == up) return;
            up = onWall;
            if (onWall)
            {
                lane.SetMovementOrder(MovementOrder.MovementOrderCharge);
                SotorLog.Info($"Gravemoot siege: the {side} ladder is up; its lane climbs.");
                return;
            }
            lane.SetMovementOrder(MovementOrder.MovementOrderMove(new WorldPosition(Mission.Scene, OnSand(wait))));
            lane.SetFacingOrder(FacingOrder.FacingOrderLookAtDirection(new Vec2(-1f, 0f)));
            if (!ladder.IsUsedByFormation(lane)) lane.StartUsingMachine(ladder);
            SotorLog.Info($"Gravemoot siege: the {side} ladder was pushed off the wall; its lane goes back to raise it.");
        }

        private static bool LadderUp(SiegeLadder ladder) => ladder != null && ladder.State == SiegeLadder.LadderState.OnWall;

        private void ChargeIntoTheBreach()
        {
            if (_yardCharged) return;
            bool innerDown = _innerGate != null && (_innerGate.IsDestroyed || _innerGate.IsGateOpen);
            bool inside = _attackers.ActiveAgents.Any(a => a.IsHuman && a.Position.x < CastleBackX);
            if (!inside && !innerDown) return;
            _yardCharged = true;
            _defenders.GetFormation(FormationClass.Infantry).SetMovementOrder(MovementOrder.MovementOrderCharge);
            _defenders.GetFormation(FormationClass.Skirmisher).SetMovementOrder(MovementOrder.MovementOrderCharge);
            SotorLog.Info("Gravemoot siege: the attackers are in; the yard charges.");
        }

        private void KeepWallArchers(bool always)
        {
            foreach (var w in _wallArchers)
            {
                if (w.Agent == null || !w.Agent.IsActive()) continue;
                if (!always && w.Agent.Position.AsVec2.DistanceSquared(w.Spot.AsVec2) < 1f) continue;
                WorldPosition spot = w.Spot;
                w.Agent.SetScriptedPosition(ref spot, false);
            }
        }

        private void LastStand()
        {
            if (_attackerLord == null || !_attackerLord.IsActive()) return;
            bool anyLeft = _attackers.ActiveAgents.Any(a => a.IsHuman && a != _attackerLord);
            if (anyLeft) { _lastStand = -1f; return; }
            if (_lastStand < 0f) { _lastStand = LastStandDelay; return; }
            _lastStand -= 1f;
            if (_lastStand > 0f) return;
            SotorLog.Info("Gravemoot siege: the attackers are all down; their lord falls with them.");
            Mission.KillAgentCheat(_attackerLord);
        }

        private const string ElderId = CampaignBehaviors.SotorMentorDialogs.VampireId;
        private const float RamMoved = 0.5f;
        private bool _ramSaid, _yardSaid, _fleeSaid, _ramStartKnown;
        private Vec3 _ramStart;

        private void ElderHeckles()
        {
            if (!_ramSaid && _ram != null)
            {
                Vec3 at = _ram.GameEntity.GlobalPosition;
                if (!_ramStartKnown)
                {
                    _ramStart = at;
                    _ramStartKnown = true;
                }
                else if (at.Distance(_ramStart) > RamMoved)
                {
                    _ramSaid = true;
                    Announce("sotor_gmr_siege_elder_ram", ElderId);
                }
            }
            if (!_yardSaid && _yardCharged)
            {
                _yardSaid = true;
                Announce("sotor_gmr_siege_elder_gate", ElderId);
            }
        }

        private const float FleeFrom = 8f, FleeTo = 7f, FleeFor = 2.5f, FleeEvery = 0.5f;
        private readonly Dictionary<Agent, float> _nextFlee = new Dictionary<Agent, float>();

        private void Flee(ref float wait, Agent lord, float minX, float maxX, float minY, float maxY, bool keep)
        {
            if (lord == null || !lord.IsActive()) return;
            float now = Mission.CurrentTime;
            if (_nextFlee.TryGetValue(lord, out float next) && now < next) return;
            _nextFlee[lord] = now + FleeEvery;
            Agent near = null;
            float best = FleeFrom * FleeFrom;
            foreach (Agent a in Mission.Agents)
            {
                if (a == null || !a.IsActive() || !a.IsHuman || !a.IsEnemyOf(lord)) continue;
                float d = a.Position.AsVec2.DistanceSquared(lord.Position.AsVec2);
                if (d < best) { best = d; near = a; }
            }
            if (near == null) return;
            Vec2 away = lord.Position.AsVec2 - near.Position.AsVec2;
            away = away.LengthSquared > 0.01f ? away.Normalized() : new Vec2(-1f, 0f);
            Vec2 to = lord.Position.AsVec2 + away * FleeTo;
            to = new Vec2(MathF.Clamp(to.x, minX, maxX), MathF.Clamp(to.y, minY, maxY));
            WorldPosition spot = new WorldPosition(Mission.Scene, OnSand(to));
            lord.SetScriptedPosition(ref spot, false, Agent.AIScriptedFrameFlags.NeverSlowDown);
            if (wait < FleeFor) wait = FleeFor;
            if (!keep || _fleeSaid) return;
            _fleeSaid = true;
            Announce("sotor_gmr_siege_elder_flee", ElderId);
            SotorLog.Info($"Gravemoot siege: the keep's lord flees from {near.Character?.StringId}; the Elder yells.");
        }

        private void Run(ref float wait, Agent lord, float minX, float maxX, float minY, float maxY)
        {
            if (wait > 0f || lord == null || !lord.IsActive()) return;
            wait = MBRandom.RandomFloatRanged(4f, 8f);
            Vec2 to = new Vec2(MBRandom.RandomFloatRanged(minX, maxX), MBRandom.RandomFloatRanged(minY, maxY));
            WorldPosition spot = new WorldPosition(Mission.Scene, OnSand(to));
            lord.SetScriptedPosition(ref spot, false);
        }

        private void HoldSpot(ref float wait, Agent lord, Vec2 spot)
        {
            if (wait > 0f || lord == null || !lord.IsActive()) return;
            wait = 2f;
            if (lord.Position.AsVec2.DistanceSquared(spot) < 1f) return;
            WorldPosition at = new WorldPosition(Mission.Scene, OnSand(spot));
            lord.SetScriptedPosition(ref at, false);
        }

        private static void Scream(ref float wait, Agent lord, float dt)
        {
            if (lord == null || !lord.IsActive()) return;
            wait -= dt;
            if (wait > 0f) return;
            wait = MBRandom.RandomFloatRanged(ScreamMin, ScreamMax);
            lord.MakeVoice(SkinVoiceManager.VoiceType.Fear, SkinVoiceManager.CombatVoiceNetworkPredictionType.NoPrediction);
        }

        private void PlaceCatapults()
        {
            string[] names = { CatapultSouth, CatapultNorth };
            for (int i = 0; i < names.Length; i++)
            {
                GameEntity marker = Mission.Scene.FindEntityWithName(names[i]);
                Vec3 at;
                if (marker != null) at = marker.GlobalPosition;
                else if (SurfaceAt(CatapultFallback[i], out float z, out float _)) at = new Vec3(CatapultFallback[i].x, CatapultFallback[i].y, z);
                else continue;
                at.z += LaunchLift;
                _catapults.Add(new Catapult { Origin = at, Wait = MBRandom.RandomFloatRanged(CatapultFirstMin, CatapultFirstMax) });
            }
            SotorLog.Info($"Gravemoot siege: {_catapults.Count} fire catapult(s) on the towers"
                          + (_catapults.Count > 0 ? $" ({string.Join(", ", _catapults.Select(c => $"{c.Origin.x:0.0}, {c.Origin.y:0.0}, {c.Origin.z:0.0}"))})." : "."));
        }

        private void TickCatapults(float dt)
        {
            foreach (Catapult c in _catapults)
            {
                c.Wait -= dt;
                if (c.Wait > 0f) continue;
                c.Wait = MBRandom.RandomFloatRanged(CatapultMin, CatapultMax);
                Fire(c);
            }
            for (int i = _shots.Count - 1; i >= 0; i--)
            {
                Shot s = _shots[i];
                s.T += dt;
                if (!s.Landed)
                {
                    float u = Math.Min(1f, s.T / FlightTime);
                    Vec3 p = s.From + (s.To - s.From) * u;
                    p.z += 4f * ArcHeight * u * (1f - u);
                    s.Trail?.SetGlobalFrame(new MatrixFrame(Mat3.Identity, p), true);
                    if (u >= 1f) Land(s);
                    continue;
                }
                s.Linger -= dt;
                if (s.Linger > 0f) continue;
                s.Mark?.Remove(0);
                _shots.RemoveAt(i);
            }
        }

        private void Fire(Catapult c)
        {
            if (Caster() == null) return;
            Vec3? target = PickTarget();
            if (target == null) return;
            Vec3 to = target.Value;
            to.z = Mission.Scene.GetGroundHeightAtPosition(to) + 0.05f;
            try
            {
                SoundEvent launch = SoundEvent.CreateEvent(SoundEvent.GetEventIdFromString(LaunchSound), Mission.Scene);
                launch.SetPosition(c.Origin);
                launch.Play();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot siege: the catapult's sound failed ({ex.GetType().Name}): {ex.Message}");
            }
            _shots.Add(new Shot { From = c.Origin, To = to, Trail = Particle(TrailParticle, c.Origin), Mark = Particle(MarkParticle, to) });
            if (_shotsFired++ == 0) SotorLog.Info($"Gravemoot siege: the catapults open fire (first at {to.x:0.0}, {to.y:0.0}).");
        }

        private void Land(Shot s)
        {
            s.Landed = true;
            s.Linger = MarkLinger;
            s.Trail?.Remove(0);
            s.Trail = null;
            Agent caster = Caster();
            TriggeredEffectTemplate template = TriggeredEffectManager.GetTemplate(BlastEffect);
            if (caster == null || template == null) return;

            var hit = Mission.GetNearbyAgents(s.To.AsVec2, template.Radius, new MBList<Agent>());
            hit.Remove(_attackerLord);
            new TriggeredEffect(template) { OwnerSpellName = "Fire catapult" }.Trigger(s.To, Vec3.Up, caster, hit);
        }

        private Agent Caster()
        {
            foreach (var w in _wallArchers)
                if (w.Agent != null && w.Agent.IsActive()) return w.Agent;
            return _defenders?.ActiveAgents.FirstOrDefault(a => a.IsHuman && a != _keepLord);
        }

        private Vec3? PickTarget()
        {
            bool captain = _attackerLord != null && _attackerLord.IsActive();
            Vec2 captainAt = captain ? _attackerLord.Position.AsVec2 : Vec2.Zero;
            float clear2 = CaptainClear * CaptainClear;
            var open = _attackers.ActiveAgents.Where(a => a.IsHuman && a.Position.x > TargetMinX && a != _attackerLord
                                                          && (!captain || a.Position.AsVec2.DistanceSquared(captainAt) > clear2)).ToList();
            if (open.Count == 0) return null;
            var sample = open.Count <= ClusterSample ? open : open.OrderBy(_ => MBRandom.RandomInt()).Take(ClusterSample).ToList();
            float r2 = ClusterRadius * ClusterRadius;
            Agent best = null;
            int bestCount = -1;
            foreach (Agent a in sample)
            {
                Vec2 at = a.Position.AsVec2;
                int near = open.Count(o => o.Position.AsVec2.DistanceSquared(at) <= r2);
                if (near > bestCount) { bestCount = near; best = a; }
            }
            if (best == null) return null;
            Vec3 p = best.Position;
            return new Vec3(p.x + MBRandom.RandomFloatRanged(-TargetSpread, TargetSpread), p.y + MBRandom.RandomFloatRanged(-TargetSpread, TargetSpread), p.z);
        }

        private GameEntity Particle(string name, Vec3 at)
        {
            try
            {
                GameEntity holder = GameEntity.CreateEmpty(Mission.Scene, true, true, true);
                holder.SetGlobalFrame(new MatrixFrame(Mat3.Identity, at), true);
                MatrixFrame local = MatrixFrame.Identity;
                ParticleSystem.CreateParticleSystemAttachedToEntity(name, holder, ref local);
                return holder;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot siege: the particle {name} failed ({ex.GetType().Name}): {ex.Message}");
                return null;
            }
        }

        protected override void OnFallen(Agent fallen, Agent by, AgentState state)
        {

            if (fallen != null && _torchFires.TryGetValue(fallen, out ParticleSystem fire))
            {
                _torchFires.Remove(fallen);
                try
                {
                    if (fallen.AgentVisuals != null && fallen.AgentVisuals.IsValid()) fire?.SetEnable(false);
                }
                catch { }
            }
            if (fallen == _keepLord)
            {
                Group? g = GroupOf(by);
                string who = by?.Character?.StringId ?? "nobody";
                if (g == Group.Player) Finish("sotor_gmr_siege_win_you", "the keep's lord fell to you");
                else if (g == Group.NebThree) Finish("sotor_gmr_siege_win_neb", "the keep's lord fell to Nebby's three (" + who + ")");
                else if (g == Group.VashChampion) Finish("sotor_gmr_siege_win_vash", "the keep's lord fell to Vashti's champion");
                else WraithWins("sotor_gmr_siege_win_other", "the keep's lord fell to another entrant (" + who + ")");
            }
            else if (fallen == _attackerLord)
            {
                WraithWins("sotor_gmr_siege_win_defenders", "the attackers' lord fell (" + (by?.Character?.StringId ?? "nobody") + ")");
            }
        }

        protected override void DecideOnSkip()
        {
            WraithWins("sotor_gmr_siege_time_up", "skipped or out of time: the wraith, the default victor");
        }

        private void WraithWins(string lineId, string why)
        {
            if (Over) return;
            Finish(lineId, why);
            Announce(WraithGlad, SotorGravemootPreview.WraithId);
        }

        internal static void SetCastleFaces(bool castleStands)
        {
            Scene scene = Mission.Current?.Scene;
            if (scene == null) return;
            int sand = scene.SetAbilityOfFacesWithId(SandUnderCastleFaces, !castleStands);
            SotorLog.Info($"Gravemoot siege: the sand under the castle ({SandUnderCastleFaces}) {(castleStands ? "off" : "on")}: {sand} face(s).");
            if (castleStands)
            {
                scene.SetAbilityOfFacesWithId(WallWalkFaces, true);
                return;
            }
            foreach (int id in CastleOnlyFaces) scene.SetAbilityOfFacesWithId(id, false);
            foreach (int id in GateFaces) scene.SetAbilityOfFacesWithId(id, true);
            Try("the castle's props", ShowCastleProps);
        }
    }
}
