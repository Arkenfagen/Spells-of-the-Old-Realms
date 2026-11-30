using System;
using System.Collections.Generic;
using System.Linq;
using SandBox;
using SandBox.Missions.MissionLogics;
using SOTOR.CampaignBehaviors;
using SOTOR.Extensions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.AgentOrigins;
using TaleWorlds.CampaignSystem.GameMenus;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.Source.Missions;
using TaleWorlds.MountAndBlade.Source.Missions.Handlers;
using TaleWorlds.MountAndBlade.View;
using TaleWorlds.MountAndBlade.View.MissionViews;
using TaleWorlds.ObjectSystem;

namespace SOTOR.AbilitySystem.Missions
{

    public sealed class SotorServantChase : MissionLogic
    {
        internal const string MissionName = "SotorServantChase";
        internal const string SceneId = "battanian_burial_mound";

        public static SotorServantChase Current { get; private set; }

        private const string StartSpot = "sp_chase_start", RoutePrefix = "sp_chase_wp_", CheckpointTag = "sp_chase_checkpoint",
            WavePrefix = "sp_chase_wave_", MouthWavePrefix = "sp_chase_wave_mouth_", BoatSpot = "sp_chase_boat";
        private static readonly Vec3 PlayerAt = new Vec3(256.25f, 298.75f, 11.991f);
        private const float PlayerYaw = -0.7854f;
        private const float FlameYaw = -1.4841f;

        private static readonly Vec3 BoatAt = new Vec3(442.45f, 545.84f, 1.107f);
        private const float BoatYaw = 1.0276f;

        private static readonly Vec3[] CodedRoute =
        {
            new Vec3(261.75f, 304.25f, 11.943f), new Vec3(273.25f, 305.25f, 11.969f), new Vec3(276.75f, 315.75f, 12.603f),
            new Vec3(292.75f, 331.25f, 12.732f), new Vec3(294.75f, 336.75f, 12.355f), new Vec3(300.75f, 336.75f, 11.803f),
            new Vec3(318.75f, 352.75f, 3.143f), new Vec3(332.25f, 371.25f, 1.185f), new Vec3(344.75f, 391.25f, 1.163f),
            new Vec3(355.75f, 400.75f, 1.23f), new Vec3(380.75f, 400.25f, 1.475f), new Vec3(393.75f, 393.25f, 1.492f),
            new Vec3(410.25f, 389.75f, 1.499f), new Vec3(414.25f, 391.25f, 1.5f), new Vec3(426.75f, 411.25f, 1.12f),
            new Vec3(429.75f, 416.75f, 1.916f), new Vec3(431.25f, 435.25f, 1.48f), new Vec3(431.25f, 451.75f, 1.5f),
            new Vec3(428.25f, 464.75f, 1.444f), new Vec3(420.75f, 486.75f, 1.476f), new Vec3(409.75f, 499.25f, 1.497f),
            new Vec3(408.75f, 506.25f, 1.5f), new Vec3(409.75f, 510.25f, 1.5f), new Vec3(425.75f, 527.75f, 0.951f),
            new Vec3(440.25f, 539.75f, 1.09f), new Vec3(453.86f, 546.47f, 0.921f),
        };
        private static readonly int[] CodedCheckpoints = { 5, 9, 13, 17, 22 };
        private static readonly Vec3[][] CodedWaveSpots =
        {
            new[] { new Vec3(295.75f, 336.75f, 12.263f), new Vec3(294.84f, 335.71f, 12.376f), new Vec3(293.36f, 335.45f, 12.519f), new Vec3(293.75f, 336.75f, 12.447f), new Vec3(297.25f, 336.75f, 12.126f) },
            new[] { new Vec3(351.15f, 396.89f, 0.812f), new Vec3(350.58f, 398.87f, 0.932f), new Vec3(352.75f, 395.55f, 0.982f), new Vec3(349.69f, 397.25f, 0.928f), new Vec3(353.82f, 398.45f, 0.683f) },
            new[] { new Vec3(409.33f, 390.38f, 1.499f), new Vec3(407.85f, 390.12f, 1.497f), new Vec3(410.8f, 390.64f, 1.5f), new Vec3(409.92f, 388.75f, 1.5f), new Vec3(406.37f, 389.86f, 1.491f) },
            new[] { new Vec3(431.25f, 446.75f, 1.49f), new Vec3(429.54f, 447.05f, 1.422f), new Vec3(432.96f, 447.05f, 1.487f), new Vec3(430.56f, 447.81f, 1.492f), new Vec3(431.94f, 447.81f, 1.495f) },
            new[] { new Vec3(408.88f, 505.33f, 1.5f), new Vec3(409.14f, 506.8f, 1.5f), new Vec3(408.62f, 503.85f, 1.5f), new Vec3(407.25f, 505.92f, 1.5f), new Vec3(407.36f, 503.67f, 1.5f) },
        };
        private static readonly float[] WaveYaws = { 2.64f, 2.26f, 0.85f, -3.05f, -2.85f };
        private static readonly Vec3[] CodedMouthWaves =
        {
            new Vec3(449.53f, 543.97f, 1.169f), new Vec3(448.94f, 545.6f, 1.152f), new Vec3(450.1f, 545.1f, 1.126f),
            new Vec3(448.22f, 544.42f, 1.217f), new Vec3(450.65f, 542.64f, 1.16f),
        };
        private const float MouthWaveYaw = 2.05f;

        private Vec3 _playerAt;
        private Vec2 _playerFace, _flameFace, _boatFace;
        private Vec3[] _route;
        private int[] _checkpoints;
        private Vec3[][] _waves;
        private Vec2[][] _waveFaces;
        private Vec3[] _mouthWaves;
        private Vec2[] _mouthFaces;

        private static float[] Same(float yaw, int n)
        {
            var a = new float[n];
            for (int i = 0; i < n; i++) a[i] = yaw;
            return a;
        }

        private void ReadPlaces()
        {
            var m = new SotorSceneMarkers(Mission.Scene, "Servant chase");
            _playerAt = m.Spot(StartSpot, PlayerAt, PlayerYaw, out _playerFace);
            Vec3[] way = m.List(RoutePrefix, 2, CodedRoute, new[] { FlameYaw }, out Vec2[] wayFaces, out GameEntity[] wayArrows);
            _flameFace = wayFaces[0];
            Vec3 boat = m.Spot(BoatSpot, BoatAt, BoatYaw, out _boatFace);
            _route = way.Concat(new[] { boat }).ToArray();

            _checkpoints = CodedCheckpoints;
            if (wayArrows != null)
            {
                var tagged = new List<int>();
                for (int i = 0; i < wayArrows.Length; i++)
                    try { if (wayArrows[i] != null && wayArrows[i].HasTag(CheckpointTag)) tagged.Add(i); } catch { }
                if (tagged.Count == CodedWaveSpots.Length) _checkpoints = tagged.ToArray();
                else m.Coded($"the checkpoints ({tagged.Count} waypoint(s) tagged {CheckpointTag}, {CodedWaveSpots.Length} needed)");
            }
            if (_checkpoints.Any(c => c <= 0 || c >= _route.Length - 1))
            {
                m.Coded("the checkpoints (outside the route; none used)");
                _checkpoints = new int[0];
            }
            _waves = new Vec3[CodedWaveSpots.Length][];
            _waveFaces = new Vec2[CodedWaveSpots.Length][];
            for (int g = 0; g < CodedWaveSpots.Length; g++)
                _waves[g] = m.List(WavePrefix + (g + 1) + "_", 1, CodedWaveSpots[g], Same(WaveYaws[g], CodedWaveSpots[g].Length), out _waveFaces[g]);
            _mouthWaves = m.List(MouthWavePrefix, 1, CodedMouthWaves, Same(MouthWaveYaw, CodedMouthWaves.Length), out _mouthFaces);
            m.Log();
        }

        private enum RiseAt { Wave, Ahead, Beside, Around }

        private sealed class Group
        {
            internal readonly string Name;
            internal readonly RiseAt At;
            internal readonly string[] Troops;

            internal bool Horses, Hold;
            internal int Skip = 1, Offset;

            internal Group(string name, RiseAt at, params string[] troops)
            {
                Name = name;
                At = at;
                Troops = troops;
            }
        }

        private sealed class Trail
        {
            internal readonly string Name;
            internal readonly string[] Troops;
            internal bool Screen;

            internal Trail(string name, params string[] troops)
            {
                Name = name;
                Troops = troops;
            }
        }

        private static readonly Trail[] Trails =
        {
            new Trail("the barrow's rabble", "sotor_skeleton", "sotor_skeleton_swordsman"),
            new Trail("swords and spears", "sotor_skeleton_swordsman", "sotor_skeleton_spearman"),
            new Trail("guards and bows", "sotor_skeleton_guard", "sotor_skeleton_archer", "sotor_skeleton_guard", "sotor_skeleton_spearman"),
            new Trail("the cold ones", "sotor_spirit_host", "sotor_crypt_warrior", "sotor_skeleton_guard", "sotor_crypt_warrior"),
            new Trail("the armored dead", "sotor_crypt_warrior", "sotor_crypt_guard"),
            new Trail("out of her fog", "sotor_grave_guard_spearman", "sotor_crypt_guard") { Screen = true },
        };

        private static readonly Group[][] CheckpointWaves =
        {
            new[] { new Group("the barrow wakes", RiseAt.Wave, "sotor_skeleton", "sotor_skeleton", "sotor_skeleton_swordsman", "sotor_skeleton_swordsman", "sotor_skeleton_spearman") },
            new[]
            {
                new Group("swords and spears", RiseAt.Wave, "sotor_skeleton_swordsman", "sotor_skeleton_swordsman", "sotor_skeleton_spearman"),
                new Group("bows down the path", RiseAt.Ahead, "sotor_skeleton_archer", "sotor_skeleton_archer", "sotor_crypt_archer") { Hold = true },
            },

            new[] { new Group("the Undead Captain", RiseAt.Wave, "sotor_grave_champion", "sotor_skeleton_guard", "sotor_skeleton_guard") },
            new[]
            {
                new Group("the cold ones", RiseAt.Beside, "sotor_cairn_wraith", "sotor_spirit_host"),
                new Group("crypt warriors", RiseAt.Wave, "sotor_crypt_warrior", "sotor_crypt_warrior"),
            },
            new[]
            {
                new Group("the rider", RiseAt.Ahead, "sotor_hex_wraith") { Horses = true, Skip = 2 },
                new Group("crypt guards and a bow", RiseAt.Wave, "sotor_crypt_guard", "sotor_crypt_guard", "sotor_crypt_guard", "sotor_grave_guard_archer"),
            },
        };

        private static readonly Group[][] StandWaves =
        {
            new[] { new Group("the mouth", RiseAt.Wave, "sotor_grave_guard_spearman", "sotor_grave_guard_spearman", "sotor_crypt_guard", "sotor_crypt_guard", "sotor_grave_guardian") },
            new[]
            {
                new Group("her shield wall", RiseAt.Around, "sotor_grave_guard_warrior", "sotor_grave_guard_warrior"),
                new Group("her bows", RiseAt.Around, "sotor_grave_guard_archer", "sotor_grave_guard_archer") { Hold = true, Offset = 2 },
            },
            new[] { new Group("the cold ones", RiseAt.Beside, "sotor_cairn_wraith", "sotor_spirit_host", "sotor_spirit_host") },
        };

        private const float RaiseWithin = 26f, LegLimit = 15f, ArrivedWithin = 1.3f;

        private const float TrailEvery = 3.5f, TrailFirst = 2f, TrailWithin = 50f, TrailMinGap = 6f, TrailBack = 4f, TrailClear = 2.5f, TrailSpread = 1.4f, ScreenEvery = 1.2f;
        private const int TrailCount = 2, TrailCap = 10;

        private const float FlankOut = 7f, FlankIn = 3.5f, FlankAhead = 2f, RiseStep = 2.5f;
        private static readonly (float Fore, float Side)[] AroundHer = { (3f, -1.3f), (3f, 1.3f), (0.3f, -2f), (0.3f, 2f), (3.4f, 0f), (1.5f, -2.6f), (1.5f, 2.6f) };

        private const float StandReach = 40f, StragglerLimit = 45f, StandBeat = 2.5f;
        private const string MistParticle = "mistform_smoke";
        private const float MistLasts = 4f, EndBeat = 3f;

        private const string UntieAction = "act_citizen_stall", UntieSuffix = "_hideout_bandit", UntieSet = "as_human_hideout_bandit";
        private const float HostileWithin = 7f;

        private const float IslandReach = 45f, IslandStep = 1f, IslandEvery = 0.25f, DryAbove = 0.05f;
        private float _islandIn;

        private const float TurnWithin = 60f;

        private bool OnHerIsland(Agent main, float dt)
        {
            _islandIn -= dt;
            if (_islandIn > 0f) return false;
            _islandIn = IslandEvery;
            try
            {
                Vec3 her = _flame.Position, you = main.Position;
                float dist = her.AsVec2.Distance(you.AsVec2);
                if (dist > IslandReach) return false;
                int steps = Math.Max(1, (int)(dist / IslandStep));
                for (int i = 0; i <= steps; i++)
                {
                    Vec2 p = Vec2.Lerp(her.AsVec2, you.AsVec2, (float)i / steps);
                    float top = Math.Max(her.z, you.z) + 3f;
                    float ground = Mission.Scene.GetGroundHeightAtPosition(new Vec3(p.x, p.y, top));
                    float water = Mission.Scene.GetWaterLevelAtPosition(p, false, true);
                    if (float.IsNaN(ground) || ground < water + DryAbove) return false;
                }
                SotorLog.Info($"Servant chase: you set foot on her island, {dist:0} m from her; she turns.");
                return true;
            }
            catch
            {
                return false;
            }
        }

        private enum Beat { Running, Untying, Stand, Down, Lost, Leaving }

        private Beat _beat = Beat.Running;
        private Agent _player, _flame;
        private Team _ours, _hers;
        private int _wp, _nextCheckpoint;
        private bool _mouthWaveUp, _armed, _started;
        private float _leg, _timer;
        private readonly List<Agent> _dead = new List<Agent>();
        private readonly List<(GameEntity Holder, float Until)> _mists = new List<(GameEntity, float)>();

        private readonly List<Agent> _trail = new List<Agent>();
        private float _trailAt, _screenAt;
        private int _trailTurn;

        private float _ran, _stretchSince;
        private Vec2 _lastAt;

        private int _standWave;
        private bool _standDone;
        private readonly List<Agent> _standDead = new List<Agent>();
        private float _standDownAt = -1f, _stragglerSince = -1f;

        internal static bool Test { get; private set; }
        private const float TestEndBeat = 1f;

        private static CharacterObject Who()
        {
            Hero flame = SotorServantFlame.Find();
            if (flame?.CharacterObject != null && (flame.IsAlive || Test)) return flame.CharacterObject;
            if (!Test) return null;
            try { return MBObjectManager.Instance.GetObject<CharacterObject>(SotorServantFlame.Id); }
            catch { return null; }
        }

        public static Mission Open() => Open(false);

        private static Mission Open(bool test)
        {
            Test = test;
            if (Who() == null)
            {
                SotorLog.Warn($"Servant chase: no Sycorax to chase{(test ? " (the test)" : "")}; nothing opened.");
                Test = false;
                return null;
            }
            var rec = SandBoxMissions.CreateSandBoxMissionInitializerRecord(SceneId, "", false, DecalAtlasGroup.All);
            SotorLog.Info(test ? $"Servant chase: THE TEST CHASE ({SceneId}): nothing in it writes the quest; it ends when she is down or you are."
                               : $"Servant chase: the barrow backwards ({SceneId}); {SotorServantTrial.Describe()}.");

            return MissionState.OpenNew(MissionName, rec, mission => new List<MissionBehavior>
            {
                new MissionOptionsComponent(),
                new CampaignMissionComponent(),
                new BasicLeaveMissionLogic(),
                new MissionAgentLookHandler(),
                new MissionFacialAnimationHandler(),
                new HeroSkillHandler(),
                new AgentHumanAILogic(),
                new SotorServantChase(),

            }.ToArray(), true, true);
        }

        public SotorServantChase()
        {
            Current = this;
        }

        protected override void OnEndMission()
        {
            base.OnEndMission();
            try { Mission.CanAgentRout_AdditionalCondition -= NoOneLeaves; } catch { }
            foreach (var (holder, _) in _mists) try { holder?.Remove(0); } catch { }
            _mists.Clear();
            if (_armed) WindsBackToHerMaximum();
            _run?.Stop();
            if (Test) SotorLog.Info("Servant chase: the test chase is over (nothing written).");
            else if (_beat != Beat.Down && _beat != Beat.Lost && _beat != Beat.Leaving)
                SotorLog.Info("Servant chase: left before its end; \"She went that way\" waits on the Sanctum's menu.");
            Test = false;
            if (Current == this) Current = null;
        }

        private bool NoOneLeaves(Agent a) => false;

        public override void OnBehaviorInitialize()
        {
            base.OnBehaviorInitialize();
            try
            {
                MakeTeams();
            }
            catch (Exception ex)
            {
                SotorLog.Error($"Servant chase: the teams could not be made ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void MakeTeams()
        {
            if (_ours != null) return;
            uint c1 = Hero.MainHero?.MapFaction?.Color ?? uint.MaxValue, c2 = Hero.MainHero?.MapFaction?.Color2 ?? uint.MaxValue;
            _ours = Mission.Teams.Add(BattleSideEnum.Defender, c1, c2);
            Mission.PlayerTeam = _ours;
            _hers = Mission.Teams.Add(BattleSideEnum.Attacker, 0xFF2A1A3Au, 0xFF101010u);
            try { _hers.SetIsEnemyOf(_ours, true); _ours.SetIsEnemyOf(_hers, true); } catch { }
        }

        public override void AfterStart()
        {
            base.AfterStart();
            try
            {
                ReadPlaces();

                Mission.SetMissionMode(MissionMode.Battle, true);
                Mission.IsFriendlyMission = false;
                Mission.IsInventoryAccessible = false;
                Mission.CanAgentRout_AdditionalCondition += NoOneLeaves;
                MakeTeams();

                _player = Mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(CharacterObject.PlayerCharacter))
                    .Team(_ours).InitialPosition(_playerAt + new Vec3(0f, 0f, 0.3f)).InitialDirection(_playerFace)
                    .NoHorses(true).CivilianEquipment(false).Controller(AgentControllerType.Player));
                _player.FadeIn();
                _player.Formation = _ours.GetFormation(FormationClass.Infantry);
                try { _player.SetWatchState(Agent.WatchState.Alarmed); } catch { }
                YourOrders();

                CharacterObject flame = Who();
                Vec3 flameAt = StartNearTheTurn(out Vec2 flameFace);
                if (flame != null)
                {
                    _flame = Mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(flame))
                        .Team(_hers).InitialPosition(flameAt + new Vec3(0f, 0f, 0.3f)).InitialDirection(flameFace)
                        .NoHorses(true).CivilianEquipment(false).Controller(AgentControllerType.AI));
                    if (_flame != null)
                    {
                        _flame.FadeIn();

                        _flame.SetMortalityState(Agent.MortalityState.Mortal);
                        try { _flame.SetAgentFlags(_flame.GetAgentFlags() & ~AgentFlag.CanAttack); } catch { }
                        try { _flame.SetWatchState(Agent.WatchState.Alarmed); } catch { }
                        try { _flame.SetAutomaticTargetSelection(false); _flame.SetTargetAgent(null); } catch { }
                        _flame.Health = _flame.HealthLimit;
                    }
                }
                _wp = _route.Length > 2 ? 2 : 1;
                _nextCheckpoint = 0;
                _beat = Beat.Running;
                _leg = 0f;
                _trailAt = Mission.CurrentTime + TrailFirst;
                if (_flame != null)
                {
                    _stretchSince = Mission.CurrentTime;
                    _lastAt = _flame.Position.AsVec2;
                    RunTo(_wp);
                    string state = "?";
                    try { state = $"{_flame.CurrentWatchState}, walk mode {(_flame.WalkMode ? "on" : "off")}, formation {(_flame.Formation != null ? _flame.Formation.FormationIndex.ToString() : "none")}"; } catch { }
                    SotorLog.Info($"Servant chase: Sycorax spawned mortal ({_flame.Health:0} hp, {state}); a killing blow knocks her down anywhere.");
                }
                Light();
                SotorLog.Info($"Servant chase: you at the boss's spot ({_playerAt.x:0.0}, {_playerAt.y:0.0}), Sycorax {(_flame != null ? "ahead" : "MISSING")}; "
                              + $"{_route.Length - 1} waypoints, {_checkpoints.Length} checkpoints, then the boat ({_route[_route.Length - 1].x:0.0}, {_route[_route.Length - 1].y:0.0}).");
            }
            catch (Exception ex)
            {
                SotorLog.Error($"Servant chase: failed to start ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static Vec2 FaceOf(float yaw) => new Vec2(-(float)Math.Sin(yaw), (float)Math.Cos(yaw));

        private const float StartBeforeTurn = 7f;

        private Vec3 StartNearTheTurn(out Vec2 face)
        {
            face = _flameFace;
            if (_route == null || _route.Length < 3) return _route != null && _route.Length > 0 ? _route[0] : _playerAt;
            Vec3 a = _route[1], b = _route[2];
            float len = (b - a).AsVec2.Length;
            if (len < 0.5f) return a;
            float t = Math.Max(0f, (len - StartBeforeTurn) / len);
            Vec3 at = a + (b - a) * t;
            Vec2 d = (b - a).AsVec2;
            face = d.Normalized();
            SotorLog.Info($"Servant chase: she starts {StartBeforeTurn:0} m short of the first turn (waypoint 2) at ({at.x:0.0}, {at.y:0.0}), {at.AsVec2.Distance(_playerAt.AsVec2):0} m from you.");
            return at;
        }

        private void YourOrders()
        {
            int n = 0;
            foreach (Formation f in _ours.FormationsIncludingEmpty)
            {
                try
                {
                    f.PlayerOwner = _player;
                    f.SetMovementOrder(MovementOrder.MovementOrderCharge);
                    f.SetFiringOrder(FiringOrder.FiringOrderFireAtWill);
                    n++;
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Servant chase: your formation {f?.FormationIndex} could not be made yours ({ex.GetType().Name}): {ex.Message}");
                }
            }
            try
            {
                _ours.PlayerOrderController.Owner = _player;
                _ours.PlayerOrderController.SelectAllFormations(false);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant chase: your orders could not be set up ({ex.GetType().Name}): {ex.Message}");
            }
            SotorLog.Info($"Servant chase: your {n} formations are yours to order and charge until you say otherwise; your raised dead join your Infantry.");
        }

        public override void OnMissionTick(float dt)
        {
            try
            {
                TickMists();
                if (_beat == Beat.Leaving) return;
                if (_beat == Beat.Down || _beat == Beat.Lost)
                {
                    _timer += dt;
                    if (_timer < (Test ? TestEndBeat : EndBeat)) return;
                    if (Test) EndTest();
                    else End(_beat == Beat.Down);
                    return;
                }
                Agent main = Agent.Main;
                if (main == null || !main.IsActive() || _flame == null || !_flame.IsActive()) return;
                if (!_started)
                {
                    _started = true;
                    _hers.GetFormation(FormationClass.Infantry)?.SetMovementOrder(MovementOrder.MovementOrderCharge);
                }
                float d = main.Position.AsVec2.Distance(_flame.Position.AsVec2);
                if (_beat == Beat.Stand)
                {
                    if (!_mouthWaveUp && d <= RaiseWithin) RaiseMouthWave();
                    TickStandWaves(main);
                    TickStandWinds(dt);
                    return;
                }
                if (_beat == Beat.Untying)
                {
                    if (!_mouthWaveUp && d <= RaiseWithin) RaiseMouthWave();
                    if (d <= HostileWithin || d <= TurnWithin || OnHerIsland(main, dt))
                    {
                        MakeStand(main);
                        return;
                    }
                    KeepUntying(dt);
                    return;
                }

                if (_beat == Beat.Running)
                {

                    _leg += dt;
                    KeepRunning(dt);
                    TickTrail(main, d);
                    bool there = _flame.Position.AsVec2.Distance(_route[_wp].AsVec2) <= ArrivedWithin;
                    if (!there && _leg > LegLimit)
                    {
                        SotorLog.Info($"Servant chase: waypoint {_wp} not reached in {LegLimit:0} s; she runs on to the next (no teleport).");
                        there = true;
                    }
                    if (there) Arrived(main);
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant chase: the tick failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private bool IsCheckpoint(int wp) => _nextCheckpoint < _checkpoints.Length && _checkpoints[_nextCheckpoint] == wp;

        private void Arrived(Agent main)
        {
            if (IsCheckpoint(_wp))
            {
                LogPace(main);
                RaiseWave(_nextCheckpoint);
                if (_wp < _route.Length - 1) _wp++;
                RunTo(_wp);
                return;
            }
            if (_wp >= _route.Length - 1)
            {
                LogPace(main);
                StartUntying();
                return;
            }
            _wp++;
            RunTo(_wp);
        }

        private SotorRunner _run;

        private void RunTo(int wp)
        {
            _leg = 0f;
            if (_run == null) _run = new SotorRunner(_flame, "Sycorax (the chase)");
            _run.Go(_route[wp]);
        }

        private void KeepRunning(float dt)
        {
            _run?.Tick(dt);
            Vec2 at = _flame.Position.AsVec2;
            float step = at.Distance(_lastAt);
            if (step < 10f) _ran += step;
            _lastAt = at;
        }

        private void StopRun() => _run?.Stop();

        private void LogPace(Agent main)
        {
            try
            {
                float t = Mission.CurrentTime - _stretchSince;
                float you = main != null && main.IsActive() ? main.Position.AsVec2.Distance(_flame.Position.AsVec2) : -1f;
                string where = IsCheckpoint(_wp) ? $"checkpoint {_nextCheckpoint + 1} (waypoint {_wp})" : "the boat";
                SotorLog.Info($"Servant chase: she reaches {where}: {_ran:0} m in {t:0.0} s ({(t > 0.1f ? _ran / t : 0f):0.0} m/s; "
                              + $"walk mode {(_flame.WalkMode ? "on" : "off")}, runner {(_run != null ? _run.Current.ToString() : "none")} "
                              + $"at {(_run != null ? _run.LastPace : 0f):0.0} m/s, {_flame.CurrentWatchState}); you {you:0} m behind.");
            }
            catch
            {

            }
            _ran = 0f;
            _stretchSince = Mission.CurrentTime;
        }

        private void Mist(Vec3 at, bool bats = false)
        {
            try
            {
                GameEntity holder = GameEntity.CreateEmpty(Mission.Scene, true, true, true);
                holder.SetGlobalFrame(new MatrixFrame(Mat3.Identity, at + new Vec3(0f, 0f, 0.6f)), true);
                MatrixFrame local = MatrixFrame.Identity;
                ParticleSystem.CreateParticleSystemAttachedToEntity(MistParticle, holder, ref local);
                _mists.Add((holder, Mission.CurrentTime + MistLasts));
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant chase: the mist failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void TickMists()
        {
            for (int i = _mists.Count - 1; i >= 0; i--)
            {
                if (Mission.CurrentTime < _mists[i].Until) continue;
                try { _mists[i].Holder?.Remove(0); } catch { }
                _mists.RemoveAt(i);
            }
        }

        private void RaiseWave(int checkpoint)
        {
            if (checkpoint >= _checkpoints.Length || checkpoint != _nextCheckpoint) return;
            _nextCheckpoint++;
            Group[] wave = CheckpointWaves[Math.Min(checkpoint, CheckpointWaves.Length - 1)];
            int cursor = 0;
            foreach (Group g in wave)
                RaiseGroup(g, _waves[checkpoint], _waveFaces[checkpoint], _checkpoints[checkpoint], null, ref cursor, "checkpoint " + (checkpoint + 1));
        }

        private void RaiseMouthWave()
        {
            _mouthWaveUp = true;
            RaiseStandWave();
        }

        private void RaiseStandWave()
        {
            if (_standWave >= StandWaves.Length) return;
            Group[] wave = StandWaves[_standWave];
            _standWave++;
            _standDead.Clear();
            _standDownAt = -1f;
            _stragglerSince = -1f;
            int cursor = 0;
            foreach (Group g in wave)
                RaiseGroup(g, _mouthWaves, _mouthFaces, _route.Length - 2, _standDead, ref cursor, $"her stand (wave {_standWave} of {StandWaves.Length})");
        }

        private int RaiseGroup(Group g, Vec3[] waveSpots, Vec2[] waveFaces, int routeAt, List<Agent> into, ref int cursor, string where)
        {
            Agent main = Agent.Main;
            bool you = main != null && main.IsActive();
            int n = g.Troops.Length;
            List<(Vec3 At, Vec2 Face)> spots;
            switch (g.At)
            {
                case RiseAt.Ahead: spots = SpotsAhead(routeAt + g.Skip, n, main); break;
                case RiseAt.Beside: spots = you ? SpotsBesideYou(main, n) : new List<(Vec3, Vec2)>(); break;
                case RiseAt.Around: spots = you ? SpotsAroundHer(main, n, g.Offset) : new List<(Vec3, Vec2)>(); break;
                default: spots = new List<(Vec3, Vec2)>(); break;
            }
            if (g.At != RiseAt.Wave && spots.Count < n)
                SotorLog.Info($"Servant chase: {g.Name}: ground for {spots.Count} of {n} {g.At.ToString().ToLowerInvariant()}; the rest on the wave's spots.");
            while (spots.Count < n && waveSpots != null && waveSpots.Length > 0)
            {
                int k = cursor++ % waveSpots.Length;
                spots.Add((waveSpots[k], waveFaces[k]));
            }
            return Raise(spots, g.Troops, $"{where}: {g.Name}", into, g.Horses, g.Hold);
        }

        private int Raise(List<(Vec3 At, Vec2 Face)> spots, string[] troops, string where, List<Agent> into = null, bool horses = false, bool hold = false)
        {
            Formation f = _hers.GetFormation(FormationClass.Infantry);
            int n = 0, count = Math.Min(spots.Count, troops.Length);
            if (count <= 0) return 0;
            Agent main = Agent.Main != null && Agent.Main.IsActive() ? Agent.Main : null;
            f.BeginSpawn(count, false);
            for (int i = 0; i < count; i++)
            {
                CharacterObject who = MBObjectManager.Instance.GetObject<CharacterObject>(troops[i]);
                if (who == null)
                {
                    SotorLog.Warn($"Servant chase: no troop {troops[i]}; one fewer of her dead at {where}.");
                    continue;
                }
                Vec3 at = spots[i].At;
                try
                {
                    Agent a = Mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(who)).Team(_hers).Formation(f)
                        .InitialPosition(at + new Vec3(0f, 0f, 0.3f)).InitialDirection(spots[i].Face).NoHorses(!horses)
                        .CivilianEquipment(false).Controller(AgentControllerType.AI));
                    if (a == null) continue;
                    a.FadeIn();
                    try { a.WieldInitialWeapons(Agent.WeaponWieldActionType.InstantAfterPickUp, Equipment.InitialWeaponEquipPreference.Any); } catch { }
                    a.SetWatchState(Agent.WatchState.Alarmed);

                    Mist(at, n == 0);
                    if (hold) Keep(a, at, Agent.AIScriptedFrameFlags.None);
                    _dead.Add(a);
                    into?.Add(a);
                    n++;
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Servant chase: one of her dead could not rise ({ex.GetType().Name}): {ex.Message}");
                }
            }
            f.EndSpawn();
            try { f.SetMovementOrder(MovementOrder.MovementOrderCharge); } catch { }
            SotorLog.Info($"Servant chase: she raises {n} of the barrow's dead at {where}, standing{(horses ? " (mounted)" : "")}{(hold ? " (holding)" : "")}.");
            return n;
        }

        private void Keep(Agent a, Vec3 at, Agent.AIScriptedFrameFlags flags)
        {
            try
            {
                var pos = new WorldPosition(Mission.Scene, UIntPtr.Zero, at, false);
                a.SetScriptedPosition(ref pos, false, flags);
            }
            catch { }
        }

        private Trail Stretch => Trails[_nextCheckpoint >= _checkpoints.Length ? Trails.Length - 1 : Math.Min(_nextCheckpoint, Trails.Length - 2)];

        private void TickTrail(Agent main, float d)
        {
            float now = Mission.CurrentTime;
            Trail t = Stretch;
            if (t.Screen && now >= _screenAt)
            {
                _screenAt = now + ScreenEvery;
                Mist(_flame.Position, false);
            }
            if (now < _trailAt || d > TrailWithin || d < TrailMinGap) return;
            _trail.RemoveAll(a => a == null || !a.IsActive());
            int room = Math.Min(TrailCount, TrailCap - _trail.Count);
            if (room <= 0)
            {
                _trailAt = now + 1f;
                return;
            }
            List<(Vec3 At, Vec2 Face)> spots = SpotsBehindHer(main, room, d);

            _trailAt = now + (spots.Count > 0 ? TrailEvery : 0.5f);
            if (spots.Count == 0) return;
            var troops = new string[spots.Count];
            for (int k = 0; k < troops.Length; k++) troops[k] = t.Troops[(_trailTurn + k) % t.Troops.Length];
            _trailTurn += troops.Length;
            Raise(spots, troops, $"her heels ({t.Name}, waypoint {_wp})", _trail);
        }

        private Vec3? Ground(Vec2 xy, float nearZ)
        {
            try
            {
                Vec3 g = new WorldPosition(Mission.Scene, UIntPtr.Zero, new Vec3(xy.x, xy.y, nearZ + 1f), false).GetGroundVec3();
                if (!g.IsValid || Math.Abs(g.z - nearZ) > RiseStep) return null;
                PathFaceRecord r = PathFaceRecord.NullFaceRecord;
                Mission.Scene.GetNavMeshFaceIndex(ref r, g, true);
                return r.IsValid() ? g : (Vec3?)null;
            }
            catch
            {
                return null;
            }
        }

        private static Vec2 FaceTo(Vec3 from, Agent main)
        {
            Vec2 to = main.Position.AsVec2 - from.AsVec2;
            return to.LengthSquared > 0.01f ? to.Normalized() : new Vec2(0f, 1f);
        }

        private static bool Crowded(List<(Vec3 At, Vec2 Face)> spots, Vec3 p) => spots.Any(s => s.At.AsVec2.Distance(p.AsVec2) < 0.9f);

        private List<(Vec3 At, Vec2 Face)> SpotsBehindHer(Agent main, int count, float d)
        {
            var list = new List<(Vec3 At, Vec2 Face)>();
            Vec2 her = _flame.Position.AsVec2, you = main.Position.AsVec2;
            float back = Math.Min(TrailBack, d - TrailClear);
            if (back < 1.5f) return list;
            Vec2 toYou = (you - her).Normalized();
            Vec2 wayBack = _wp > 0 ? _route[_wp - 1].AsVec2 - her : toYou;
            wayBack = wayBack.LengthSquared > 0.25f ? wayBack.Normalized() : toYou;
            foreach (Vec2 dir in new[] { toYou, wayBack })
            {
                var side = new Vec2(-dir.y, dir.x);
                for (int k = 0; k < count && list.Count < count; k++)
                {
                    float off = (k - (count - 1) * 0.5f) * TrailSpread;
                    Vec2 p = her + dir * back + side * off;
                    if (p.Distance(you) < TrailClear) continue;
                    Vec3? g = Ground(p, _flame.Position.z);
                    if (g == null || Crowded(list, g.Value)) continue;
                    list.Add((g.Value, FaceTo(g.Value, main)));
                }
                if (list.Count >= count) break;
            }
            return list;
        }

        private List<(Vec3 At, Vec2 Face)> SpotsAhead(int fromWp, int count, Agent main)
        {
            var list = new List<(Vec3 At, Vec2 Face)>();
            for (int k = 0; k < count; k++)
            {
                int wp = Math.Max(1, Math.Min(fromWp + k / 2, _route.Length - 2));
                Vec3 c = _route[wp];
                Vec2 along = _route[wp + 1].AsVec2 - _route[wp - 1].AsVec2;
                along = along.LengthSquared > 0.01f ? along.Normalized() : new Vec2(1f, 0f);
                var side = new Vec2(-along.y, along.x);
                float off = count == 1 ? 0f : (k % 2 == 0 ? -1.2f : 1.2f);
                Vec3? g = Ground(c.AsVec2 + side * off, c.z) ?? Ground(c.AsVec2, c.z);
                if (g == null || Crowded(list, g.Value)) continue;
                Vec2 face = main != null && main.IsActive() ? FaceTo(g.Value, main) : new Vec2(-along.x, -along.y);
                list.Add((g.Value, face));
            }
            return list;
        }

        private List<(Vec3 At, Vec2 Face)> SpotsBesideYou(Agent main, int count)
        {
            var list = new List<(Vec3 At, Vec2 Face)>();
            Vec2 you = main.Position.AsVec2;
            Vec2 fwd = _flame.Position.AsVec2 - you;
            fwd = fwd.LengthSquared > 0.01f ? fwd.Normalized() : main.LookDirection.AsVec2.Normalized();
            var side = new Vec2(-fwd.y, fwd.x);
            foreach (float outBy in new[] { FlankOut, FlankIn })
            {
                for (int k = 0; k < count && list.Count < count; k++)
                {
                    float sign = k % 2 == 0 ? 1f : -1f;
                    Vec2 p = you + side * (sign * (outBy + k / 2 * 1.5f)) + fwd * (FlankAhead + k / 2);
                    Vec3? g = Ground(p, main.Position.z);
                    if (g == null || Crowded(list, g.Value)) continue;
                    list.Add((g.Value, FaceTo(g.Value, main)));
                }
                if (list.Count >= count) break;
            }
            return list;
        }

        private List<(Vec3 At, Vec2 Face)> SpotsAroundHer(Agent main, int count, int offset)
        {
            var list = new List<(Vec3 At, Vec2 Face)>();
            Vec2 her = _flame.Position.AsVec2;
            Vec2 fwd = main.Position.AsVec2 - her;
            fwd = fwd.LengthSquared > 0.01f ? fwd.Normalized() : _flame.LookDirection.AsVec2.Normalized();
            var side = new Vec2(-fwd.y, fwd.x);
            for (int k = 0; k < AroundHer.Length && list.Count < count; k++)
            {
                var (fore, sideBy) = AroundHer[(offset + k) % AroundHer.Length];
                Vec3? g = Ground(her + fwd * fore + side * sideBy, _flame.Position.z);
                if (g == null || Crowded(list, g.Value)) continue;
                list.Add((g.Value, FaceTo(g.Value, main)));
            }
            return list;
        }

        private MBActionSet _ownSet;
        private bool _setSwapped;
        private float _poseCheck;

        private void StartUntying()
        {
            _beat = Beat.Untying;
            Vec3 at = _route[_route.Length - 1];
            StopRun();

            SotorLog.Info("Servant chase: (breadcrumb) at the boat, her moves cleared before the mooring loop's action set.");
            try
            {
                _flame.SetActionChannel(0, ActionIndexCache.act_none, true, 0UL, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
                _flame.SetActionChannel(1, ActionIndexCache.act_none, true, 0UL, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
            }
            catch { }
            try
            {
                var pos = new WorldPosition(Mission.Scene, UIntPtr.Zero, at, false);
                _flame.SetScriptedPositionAndDirection(ref pos, _boatFace.RotationInRadians, false, Agent.AIScriptedFrameFlags.NoAttack);
                _flame.LookDirection = new Vec3(_boatFace.x, _boatFace.y, 0f);
            }
            catch { }
            bool posed = false;
            try
            {

                MBActionSet set = MBActionSet.GetActionSet(ActionSetCode.GenerateActionSetNameWithSuffix(_flame.Monster, _flame.IsFemale, UntieSuffix));
                if (!set.IsValid) set = MBActionSet.GetActionSet(UntieSet);
                if (set.IsValid)
                {
                    _ownSet = _flame.ActionSet;
                    AnimationSystemData data = _flame.Monster.FillAnimationSystemData(set, _flame.Character.GetStepSize(), false);
                    _flame.SetActionSet(ref data);
                    _setSwapped = true;
                    posed = PoseUntie();
                }
                else SotorLog.Warn($"Servant chase: no {UntieSet} action set; she stands at the boat without the mooring loop.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant chase: the mooring loop failed ({ex.GetType().Name}): {ex.Message}");
            }
            string setName = "?";
            try { setName = _flame.ActionSet.GetName(); } catch { }
            SotorLog.Info($"Servant chase: she reaches the boat ({at.x:0.0}, {at.y:0.0}) and works at its mooring ({UntieAction} on {setName}: "
                          + $"{(posed ? "playing" : "NOT playing")}); she turns within {HostileWithin:0} m.");
        }

        private bool PoseUntie()
        {
            try
            {
                ActionIndexCache act = ActionIndexCache.Create(UntieAction);
                if (_flame.GetCurrentAction(0) != act)
                    _flame.SetActionChannel(0, act, true, 0UL, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
                return _flame.GetCurrentAction(0) == act;
            }
            catch
            {
                return false;
            }
        }

        private void KeepUntying(float dt)
        {
            _poseCheck += dt;
            if (_poseCheck < 0.5f) return;
            _poseCheck = 0f;
            if (_setSwapped) PoseUntie();
        }

        private void OwnSetBack()
        {
            if (!_setSwapped) return;
            _setSwapped = false;
            SotorLog.Info("Servant chase: (breadcrumb) her own action set back.");
            try
            {
                _flame.SetActionChannel(0, ActionIndexCache.act_none, true, 0UL, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
                _flame.SetActionChannel(1, ActionIndexCache.act_none, true, 0UL, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
                AnimationSystemData data = _flame.Monster.FillAnimationSystemData(_ownSet, _flame.Character.GetStepSize(), false);
                _flame.SetActionSet(ref data);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant chase: her own action set could not be put back ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void MakeStand(Agent main)
        {
            _beat = Beat.Stand;
            StopRun();
            OwnSetBack();
            try
            {
                _flame.DisableScriptedMovement();
                Vec2 toYou = main.Position.AsVec2 - _flame.Position.AsVec2;
                if (toYou.LengthSquared > 0.01f) _flame.LookDirection = new Vec3(toYou.Normalized().x, toYou.Normalized().y, 0f);
                _flame.SetMortalityState(Agent.MortalityState.Mortal);
                _flame.SetAgentFlags(_flame.GetAgentFlags() | AgentFlag.CanAttack);
                _flame.Formation = _hers.GetFormation(FormationClass.Infantry);
                _flame.SetWatchState(Agent.WatchState.Alarmed);
                _flame.SetAutomaticTargetSelection(false);
                _flame.SetTargetAgent(main);
            }
            catch { }
            Arm();
            if (!_mouthWaveUp && main.Position.AsVec2.Distance(_flame.Position.AsVec2) <= RaiseWithin) RaiseMouthWave();

            try
            {
                TaleWorlds.Localization.TextObject turn = SotorText.GetObject("sotor_servant_chase_turn");
                MBInformationManager.AddQuickInformation(turn, 4500, _flame.Character, null, "");

                CampaignBehaviors.SotorVoiceActingCompat.Speak(null, _flame.Character as CharacterObject, turn.ToString());
            }
            catch (Exception ex) { SotorLog.Warn($"Servant chase: her line as she turns could not be shown or spoken ({ex.GetType().Name}): {ex.Message}"); }
            SotorLog.Info($"Servant chase: you are {main.Position.AsVec2.Distance(_flame.Position.AsVec2):0} m from her (she turns within {TurnWithin:0} m, "
                          + $"on her island or at a blow); she turns from the boat and makes her stand, mortal "
                          + $"({_flame.Health:0} hp; her dead in {StandWaves.Length} waves, {_standWave} up).");
        }

        private void TickStandWaves(Agent main)
        {
            if (_standDone || _standWave == 0) return;
            float now = Mission.CurrentTime;
            Vec2 her = _flame.Position.AsVec2, you = main.Position.AsVec2;
            int left = 0;
            foreach (Agent a in _standDead)
                if (a != null && a.IsActive() && (a.Position.AsVec2.Distance(her) <= StandReach || a.Position.AsVec2.Distance(you) <= StandReach))
                    left++;
            if (left == 1)
            {
                if (_stragglerSince < 0f) _stragglerSince = now;
                else if (now - _stragglerSince >= StragglerLimit)
                {
                    SotorLog.Info($"Servant chase: one of her stand's wave {_standWave} stood alone {StragglerLimit:0} s (stuck?); counted down.");
                    left = 0;
                }
            }
            else _stragglerSince = -1f;
            if (left > 0)
            {
                _standDownAt = -1f;
                return;
            }
            if (_standDownAt < 0f)
            {
                _standDownAt = now;
                SotorLog.Info($"Servant chase: her stand's wave {_standWave} of {StandWaves.Length} is down.");
                return;
            }
            if (now - _standDownAt < StandBeat) return;
            if (_standWave < StandWaves.Length) RaiseStandWave();
            else
            {
                _standDone = true;
                SotorLog.Info($"Servant chase: the last of her {StandWaves.Length} stand waves is down; she fights on alone.");
            }
        }

        private static readonly string[] StandExtras = { };
        private const float StandWinds = SotorSpellcraftHelper.BaseMaxWinds + SotorSpellcraftHelper.MaxWindsPerSpellcraftPoint * 666f, StandWindsPerSecond = 3f;
        private float _windsIn;

        private void Arm()
        {
            if (_armed) return;
            _armed = true;
            try
            {
                Hero hero = SotorServantFlame.Find();
                bool winds = hero != null && hero.GetExtendedInfo() != null;
                float pool = winds ? Math.Max(hero.GetMaxWindsOfMagic(), StandWinds) : StandWinds;

                var extras = new List<string>(StandExtras) { SotorNecromanticChampionHelper.AbilityId };
                bool casts = SotorApprenticeCaster.EquipSchool(_flame, SotorLores.LoreOfNecromancy, SpellCastingLevel.Archmage, extras, pool, true);
                if (!casts) return;
                SotorNecromanticChampionHelper.SetPiecesFor(_flame, SotorRogueNecromancer.ChampionPieces);
                SotorDuelWizardAIComponent.FightLikeTheLich(_flame, 2f);
                if (winds) hero.AddWindsOfMagic(pool - hero.GetWindsOfMagic(), true);
                SotorLog.Info($"Servant chase: she casts Necromancy at Archmage only (no Dark Magic, no hexes), "
                              + $"{(winds ? hero.GetWindsOfMagic() : pool):0} Winds (+{StandWindsPerSecond:0}/s).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant chase: her magic failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void TickStandWinds(float dt)
        {
            _windsIn -= dt;
            if (_windsIn > 0f) return;
            _windsIn = 1f;
            try
            {
                Hero hero = SotorServantFlame.Find();
                if (hero == null || hero.GetExtendedInfo() == null) return;
                float room = Math.Max(hero.GetMaxWindsOfMagic(), StandWinds) - hero.GetWindsOfMagic();
                if (room > 0f) hero.AddWindsOfMagic(Math.Min(room, StandWindsPerSecond), true);
            }
            catch
            {

            }
        }

        private static void WindsBackToHerMaximum()
        {
            try
            {
                Hero hero = SotorServantFlame.Find();
                if (hero != null && hero.GetExtendedInfo() != null && hero.GetWindsOfMagic() > hero.GetMaxWindsOfMagic())
                    hero.SetWindsOfMagic(hero.GetMaxWindsOfMagic());
            }
            catch
            {

            }
        }

        internal static bool HoldsCasting(Agent a)
        {
            var c = Current;
            return c != null && a != null && a == c._flame && c._beat != Beat.Stand && ReferenceEquals(c.Mission, Mission.Current);
        }

        public override void OnAgentHit(Agent affectedAgent, Agent affectorAgent, in MissionWeapon affectorWeapon, in Blow blow, in AttackCollisionData attackCollisionData)
        {
            base.OnAgentHit(affectedAgent, affectorAgent, affectorWeapon, blow, attackCollisionData);
            if (affectedAgent == null || _beat == Beat.Down || _beat == Beat.Lost || _beat == Beat.Leaving) return;

            if (affectedAgent == _flame && _beat == Beat.Untying && affectedAgent.Health >= 1f && Agent.Main != null && Agent.Main.IsActive())
            {
                SotorLog.Info($"Servant chase: hit at the mooring by {affectorAgent?.Name ?? "?"}; she turns.");
                MakeStand(Agent.Main);
            }
            if (affectedAgent == _flame && affectedAgent.Health < 1f)
            {

                affectedAgent.Health = 1f;
                KnockHerDown(affectorAgent);
            }
            else if (affectedAgent == Agent.Main && affectedAgent.Health < 1.5f)
            {
                if (affectedAgent.Health < 1f) affectedAgent.Health = 1f;
                YouFall();
            }
        }

        public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
        {
            base.OnAgentRemoved(affectedAgent, affectorAgent, agentState, blow);
            if (affectedAgent == null || affectedAgent != _flame || _beat == Beat.Down || _beat == Beat.Lost || _beat == Beat.Leaving) return;

            if (Mission.MissionEnded || (agentState != AgentState.Killed && agentState != AgentState.Unconscious)) return;
            SotorLog.Warn($"Servant chase: Sycorax left the scene ({agentState}) without being knocked down; counted as caught.");
            KnockHerDown();
        }

        private string HerPlace()
        {
            switch (_beat)
            {
                case Beat.Running: return $"on her run (waypoint {_wp} of {_route.Length - 1}, {_nextCheckpoint} of {_checkpoints.Length} checkpoints passed)";
                case Beat.Untying: return "at the boat's mooring";
                case Beat.Stand: return $"at her stand by the boat (wave {_standWave} of {StandWaves.Length})";
                default: return "at the barrow";
            }
        }

        private void KnockHerDown(Agent by = null)
        {
            string where = HerPlace();
            _beat = Beat.Down;
            _timer = 0f;
            OwnSetBack();
            WindsBackToHerMaximum();
            if (!Test) SotorServantTrial.SetChase(SotorServantTrial.Caught);
            foreach (Agent a in new[] { _flame, Agent.Main })
                if (a != null && a.IsActive()) a.SetMortalityState(Agent.MortalityState.Immortal);

            if (_flame != null && _flame.IsActive())
            {
                StopRun();
                try { _flame.DisableScriptedMovement(); } catch { }
                try { _flame.SetMaximumSpeedLimit(0f, false); } catch { }
                try { _flame.SetAgentFlags(_flame.GetAgentFlags() & ~AgentFlag.CanAttack); } catch { }
            }
            Pose(_flame, "act_death_fall_back_heavy");
            Crumble();
            string who = by == null ? "" : by == Agent.Main ? " by you" : $" by {by.Name}";
            SotorLog.Info(Test ? $"Servant chase: Sycorax is knocked down {where}{who}; the test chase ends."
                               : $"Servant chase: Sycorax is knocked down {where}{who}; caught (srv_chase 2): the flashback next.");
        }

        private void YouFall()
        {
            _beat = Beat.Lost;
            _timer = 0f;
            var b = SotorMythicPathBehavior.Current;
            if (!Test) b?.SetValue(SotorServantTrial.KChaseLost, (b.Get(SotorServantTrial.KChaseLost)) + 1);
            if (Agent.Main != null && Agent.Main.IsActive())
            {
                Agent.Main.SetMortalityState(Agent.MortalityState.Immortal);
                Pose(Agent.Main, "act_death_fall_back_heavy");
            }
            SotorLog.Info("Servant chase: you are knocked down; she gets away, and you wake in the Sanctum's pool with him waiting.");
        }

        internal static void GotAway(string why = "she got away after the chase")
        {
            try
            {
                SotorServantFlame.WalkFree(why);
                SotorServantTrial.SetRecord(SotorServantTrial.Acquitted);
                SotorServantTrial.SetChase(0);
                SotorServantTrial.SetEscaped(1);
                if (Hero.MainHero != null) Hero.MainHero.HitPoints = Hero.MainHero.MaxHitPoints;
                SotorLog.Info("Servant chase: she got away for good; the record is Acquitted (his duel next), you are healed, he waits by the pool.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant chase: her escape could not be recorded ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void Crumble()
        {
            foreach (Agent a in _dead)
                try { if (a != null && a.IsActive()) a.FadeOut(false, false); } catch { }
        }

        private static void Pose(Agent agent, string action) => Play(agent, action, 1f, 0f);

        private static void Play(Agent agent, string action, float speed, float progress)
        {
            if (agent == null || !agent.IsActive()) return;
            try { agent.SetActionChannel(0, ActionIndexCache.Create(action), true, 0UL, 0f, speed, -0.2f, 0.4f, progress, false, -0.2f, 0, true); }
            catch { }
        }

        private void EndTest()
        {
            _beat = Beat.Leaving;
            SotorLog.Info("Servant chase: the test chase ends; back to the Sanctum's menu.");
            try { Mission.EndMission(); }
            catch (Exception ex) { SotorLog.Warn($"Servant chase: the test chase could not end ({ex.GetType().Name}): {ex.Message}"); }
        }

        private void End(bool caught)
        {
            _beat = Beat.Leaving;
            if (caught) CutTo(() => SotorMythicBaseMission.Open(SotorMythicBaseMission.Sanctum), "the flashback in the Sanctum");
            else CutTo(() =>
            {

                GotAway();
                SotorMythicBaseMission.WakeInPool = true;
                SotorMythicBaseMission.Open(SotorMythicBaseMission.Sanctum);
            }, "the Sanctum (you wake in the pool, he is waiting)");
        }

        internal bool ForceEnd(bool win)
        {
            if (_beat == Beat.Down || _beat == Beat.Lost || _beat == Beat.Leaving) return false;
            if (win) KnockHerDown();
            else YouFall();
            return true;
        }

        internal static void CutFromSanctum() => CutTo(() => Open(), "the chase");

        internal static void CutTo(Action open, string what)
        {
            SotorNextFrame.Run(() =>
            {
                try { Mission.Current?.EndMission(); }
                catch (Exception ex) { SotorLog.Warn($"Servant chase: leaving the scene for {what} failed ({ex.GetType().Name}): {ex.Message}"); }
                SotorBloodEndFlow.OpenAfterThisMission(() =>
                {
                    try { open(); }
                    catch (Exception ex) { SotorLog.Warn($"Servant chase: {what} could not open ({ex.GetType().Name}): {ex.Message}"); }
                }, what);
            });
        }

        private static void After(float seconds, Action then, int startedAt = -1)
        {
            int start = startedAt < 0 ? Environment.TickCount : startedAt;
            SotorNextFrame.Run(() =>
            {
                if (Environment.TickCount - start < seconds * 1000f) After(seconds, then, start);
                else then();
            });
        }

        private static void LightWhenUp(Mission was, int tries)
        {
            SotorNextFrame.Run(() =>
            {
                Mission now = Mission.Current;
                bool up = now != null && !ReferenceEquals(now, was) && Agent.Main != null && Agent.Main.IsActive();
                if (!up && tries < 1200)
                {
                    LightWhenUp(was, tries + 1);
                    return;
                }
                Fade(false, 1.5f);
            });
        }

        private static void Light() => Fade(false, 1.5f);

        internal static void Fade(bool toBlack, float seconds)
        {
            try
            {
#if BL13
                var view = Mission.Current?.GetMissionBehavior<MissionCameraFadeView>();
                if (toBlack) view?.BeginFadeOut(seconds);
                else view?.BeginFadeIn(seconds);
#else
                if (toBlack) ScreenFadeController.BeginFadeOut(seconds);
                else ScreenFadeController.BeginFadeIn(seconds);
#endif
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant chase: the fade failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static void AddMenuOption(CampaignGameStarter starter)
        {
            try
            {
                starter.AddGameMenuOption("hideout_place", "sotor_servant_chase_retry", SotorText.Rendered("sotor_servant_opt_chase_retry"),
                    args =>
                    {
                        args.optionLeaveType = GameMenuOption.LeaveType.Mission;
                        return SotorMythicMenus.IsSanctum(Settlement.CurrentSettlement) && SotorServantTrial.ChaseOwed;
                    },
                    args =>
                    {
                        try { Open(); }
                        catch (Exception ex) { SotorLog.Warn($"Servant chase: the chase could not open ({ex.GetType().Name}): {ex.Message}"); }
                    },
                    false, 2, false);

            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant chase: the menu option could not be added ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }

    [ViewCreatorModule]
    public class SotorServantChaseViewCreator
    {
        [ViewMethod(SotorServantChase.MissionName)]
        public static MissionView[] OpenChase(Mission mission)
        {
            var list = SotorBloodEndViewParts.Base(mission);
            list.Add(new SotorBattleMusicView(true));
            list.Add(ViewCreator.CreateMissionOrderUIHandler(null));
            list.Add(new TaleWorlds.MountAndBlade.View.MissionViews.Order.OrderTroopPlacer(null));
            list.Add(ViewCreator.CreateMissionFormationMarkerUIHandler(mission));
            list.Add(new MissionFormationTargetSelectionHandler());
            return list.ToArray();
        }
    }
}
