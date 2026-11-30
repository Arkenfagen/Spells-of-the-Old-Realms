using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using SandBox;
using SandBox.Conversation.MissionLogics;
using SandBox.Missions.MissionLogics;
using SOTOR.CampaignBehaviors;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.AgentOrigins;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.Source.Missions;
using TaleWorlds.MountAndBlade.Source.Missions.Handlers;
using TaleWorlds.ObjectSystem;

namespace SOTOR.AbilitySystem.Missions
{

    public class SotorKeepRoad : MissionLogic
    {
        internal const string MissionName = "SotorKeepRoad";
        private const string Levels = "level_3 civilian";
        internal static SotorKeepRoad Current;

        public const string KRoadDone = "bp_keep_road_done";

        private static readonly Vec3 Start = new Vec3(752.9f, 591.5f, 15.0f);
        private static readonly Vec2 TowardGate = new Vec2(0.18f, 0.98f);
        private static readonly Vec3 KeepDoor = new Vec3(753.0f, 811.3f, 68.1f);
        private const float DoorReach = 3.5f;
        private static readonly int[] SiegeLadderFaces = { 450, 451, 352, 353 };

        private static readonly Vec3[] Road =
        {
            new Vec3(951.7f, 624.7f, -13.0f), new Vec3(931.9f, 626.4f, -16.2f), new Vec3(911.2f, 623.1f, -17.6f), new Vec3(886.5f, 619.9f, -18.8f),
            new Vec3(870.9f, 612.0f, -17.8f), new Vec3(855.5f, 600.4f, -15.5f), new Vec3(845.0f, 590.2f, -2.0f), new Vec3(826.8f, 590.2f, 10.8f),
            new Vec3(804.1f, 589.6f, 15.0f), new Vec3(780.8f, 593.1f, 15.1f), new Vec3(755.5f, 596.3f, 15.0f), new Vec3(759.9f, 620.6f, 19.5f),
            new Vec3(759.9f, 639.7f, 23.3f), new Vec3(764.2f, 663.6f, 28.7f), new Vec3(763.4f, 682.5f, 32.6f), new Vec3(741.6f, 684.1f, 34.7f),
            new Vec3(718.3f, 684.1f, 38.9f), new Vec3(696.4f, 683.8f, 43.4f), new Vec3(674.8f, 683.8f, 48.2f), new Vec3(650.9f, 684.2f, 49.8f),
            new Vec3(638.3f, 695.1f, 49.7f), new Vec3(636.9f, 717.0f, 49.6f), new Vec3(638.7f, 736.8f, 50.0f), new Vec3(657.6f, 744.3f, 52.2f),
            new Vec3(680.1f, 749.1f, 56.6f), new Vec3(701.7f, 753.6f, 61.5f), new Vec3(723.2f, 759.3f, 65.0f), new Vec3(743.7f, 768.2f, 65.1f),
            new Vec3(752.4f, 782.5f, 65.2f), new Vec3(754.7f, 802.8f, 65.4f), new Vec3(752.8f, 810.8f, 67.9f),
        };

        private static readonly string[] DeadMelee =
        {
            "sotor_skeleton_swordsman", "sotor_skeleton_swordsman", "sotor_skeleton_spearman", "sotor_skeleton_spearman", "sotor_skeleton_guard",
            "sotor_crypt_warrior", "sotor_crypt_guard", "sotor_grave_guard_spearman",
        };
        private static readonly string[] DeadRanged = { "sotor_skeleton_archer", "sotor_crypt_archer", "sotor_grave_guard_archer" };
        private static readonly string[] Kindred =
        {
            "sotor_blood_knight", "sotor_blood_knight", "sotor_blood_dragon", "sotor_blood_dragon", "sotor_blood_dragon_knight",
            "sotor_vampire_bloodsworn", "sotor_vampire_spawn",
        };

        private const int DeadAlive = 220, KindredAlive = 75, FirstDead = 160, FirstKindred = 55, PerTick = 24, RangedEvery = 5;
        private const float TopUpGap = 1.5f, SpawnAway = 30f, NearMin = 40f, NearMax = 160f;

        private const int Pockets = 14, PocketDead = 14, PocketKindred = 5;
        private const float SiteScale = 1.5f;
        private const float SiteReach = 70f, SiteLevel = 5f, PocketApart = 20f, PocketFar = 230f, AheadMin = 22f, AheadMax = 200f;

        private sealed class Site
        {
            public Vec3 At;
            public int Dead, Kin;
            public int Route;
            public string Where;
        }

        private static Site S(float x, float y, float z, int dead, int kin, int route, string where) =>
            new Site { At = new Vec3(x, y, z), Dead = dead, Kin = kin, Route = route, Where = where };

        private static readonly Site[] Sites =
        {
            S(756.0f, 615.0f, 18.29f, 12, 4, 0, "the foot of the climbing street"),
            S(760.0f, 639.0f, 23.13f, 12, 4, 1, "the climbing street"),
            S(764.0f, 687.0f, 33.26f, 16, 5, 2, "the top of the climbing street"),
            S(736.0f, 687.0f, 35.53f, 10, 3, 3, "the first bridge's east end, in the outer gate"),
            S(704.0f, 683.0f, 41.71f, 9, 3, 4, "the first bridge's middle"),
            S(680.0f, 683.0f, 47.05f, 9, 3, 5, "the first bridge's west end"),
            S(644.0f, 683.0f, 49.83f, 16, 5, 6, "the square behind the inner gate"),
            S(632.0f, 711.0f, 49.86f, 12, 4, 7, "the west quarter's main street"),
            S(636.0f, 735.0f, 49.97f, 15, 5, 8, "the west quarter's turn onto the second bridge"),
            S(664.0f, 747.0f, 53.50f, 9, 3, 9, "the second bridge's west end"),
            S(688.0f, 751.0f, 58.39f, 9, 3, 10, "the second bridge's middle"),
            S(712.0f, 759.0f, 64.01f, 10, 3, 11, "the second bridge's east end"),
            S(740.0f, 767.0f, 64.92f, 18, 6, 12, "the keep's court"),
            S(752.0f, 775.0f, 65.22f, 15, 5, 13, "the keep gatehouse's arch"),
            S(756.0f, 799.0f, 65.28f, 18, 6, 14, "the inner yard"),
            S(724.0f, 603.0f, 14.86f, 12, 4, -1, "the lower street west of the start"),
            S(744.0f, 663.0f, 27.19f, 10, 3, -1, "the round bastion off the climbing street"),
            S(696.0f, 623.0f, 21.44f, 12, 4, -1, "the outer bailey, east"),
            S(648.0f, 631.0f, 27.59f, 12, 4, -1, "the outer bailey, middle"),
            S(616.0f, 639.0f, 31.83f, 10, 3, -1, "the outer bailey, west"),
            S(792.0f, 691.0f, 37.31f, 12, 4, -1, "the gardens east of the outer gate"),
            S(828.0f, 711.0f, 42.17f, 10, 3, -1, "the gardens' east end"),
            S(740.0f, 719.0f, 46.41f, 12, 4, -1, "the round bastion north of the first bridge"),
            S(768.0f, 767.0f, 58.41f, 12, 4, -1, "the upper avenue below the court"),
            S(804.0f, 779.0f, 61.65f, 12, 4, -1, "the upper avenue east of the court"),
            S(852.0f, 795.0f, 62.27f, 14, 5, -1, "the upper avenue by the arena door"),
            S(876.0f, 827.0f, 67.04f, 10, 3, -1, "the way onto the north-east plateau"),
            S(600.0f, 723.0f, 54.19f, 10, 3, -1, "the west quarter's west street"),
            S(600.0f, 763.0f, 55.83f, 10, 3, -1, "the west quarter's north-west street"),
            S(712.0f, 787.0f, 80.29f, 6, 2, -1, "the court gatehouse tower's balcony"),
        };
        private static readonly FormationClass[] DeadClasses =
        {
            FormationClass.Infantry, FormationClass.Ranged, FormationClass.Cavalry, FormationClass.HorseArcher, FormationClass.Skirmisher,
            FormationClass.HeavyInfantry, FormationClass.LightCavalry, FormationClass.HeavyCavalry,
        };
        private static readonly FormationClass[] KindredClasses =
        {
            FormationClass.Ranged, FormationClass.Cavalry, FormationClass.HorseArcher, FormationClass.Skirmisher,
            FormationClass.HeavyInfantry, FormationClass.LightCavalry, FormationClass.HeavyCavalry,
        };

        private sealed class Pocket
        {
            public int Site = -1;
            public readonly List<Agent> Dead = new List<Agent>(), Kin = new List<Agent>();
            public FormationClass DeadClass, KinClass;
            public Team DeadTeam, KinTeam;
            public int WantDead = PocketDead, WantKin = PocketKindred;
            public float Life;
            public bool Placed => Site >= 0;
        }
        private readonly Pocket[] _pockets = new Pocket[Pockets];

        internal enum Beat { None, GateTalk, Fighting, Arrived, Lost, Left }
        internal Beat Phase { get; private set; } = Beat.None;
        internal static Beat CurrentBeat => Current?.Phase ?? Beat.None;

        private Agent _player, _elder, _rowan;
        private Team _ours, _dead, _oursB, _deadB;
        private readonly List<Agent> _deadAgents = new List<Agent>(), _kindred = new List<Agent>();
        private readonly HashSet<Agent> _downed = new HashSet<Agent>();
        private readonly List<Agent> _stepOut = new List<Agent>();
        private readonly List<Vec3> _sites = new List<Vec3>();
        private readonly Dictionary<int, List<Vec3>> _siteSpots = new Dictionary<int, List<Vec3>>();
        private SotorElderFury _elderFury;
        private float _timer, _topUpAt;
        private bool _talked, _ending;
        private int _madeDead, _madeKindred;

        internal static Agent ElderAgent => Current?._elder;

        private static readonly AccessTools.FieldRef<MissionConversationLogic, HashSet<Agent>> Uninteractable =
            AccessTools.FieldRefAccess<MissionConversationLogic, HashSet<Agent>>("_uninteractableAgents");

        public static Mission Open()
        {
            CampaignBehaviors.SotorMentorHeroes.Elder();
            var rec = SandBoxMissions.CreateSandBoxMissionInitializerRecord(SotorBloodKeepSiege.StreetsScene, Levels, false, DecalAtlasGroup.All);
            AtmosphereInfo atmosphere = rec.AtmosphereOnCampaign;
            if (rec.PlayingInCampaignMode)
            {
                atmosphere.TimeInfo.TimeOfDay = 23f;
                rec.AtmosphereOnCampaign = atmosphere;
            }
            SotorLog.Info($"The road to the keep: opening {SotorBloodKeepSiege.StreetsScene} ({Levels}).");
            return MissionState.OpenNew(MissionName, rec, mission => new List<MissionBehavior>
            {
                new SotorNoTab(),
                new MissionOptionsComponent(),
                new CampaignMissionComponent(),
                new MissionBasicTeamLogic(),
                new BasicLeaveMissionLogic(),
                new BattleAgentLogic(),
                new MissionAgentLookHandler(),
                new MissionFacialAnimationHandler(),
                new HeroSkillHandler(),
                new MissionConversationLogic(),
                new AgentHumanAILogic(),
                new SotorKeepRoad(),
            }.ToArray(), true, true);
        }

        public SotorKeepRoad()
        {
            Current = this;

            try { SotorDoorMarkerProvider.Show(MissionName, "sotor_blood_keep_door", KeepDoor, "lordshall", SotorText.GetObject("sotor_vp2_bk_name")); }
            catch (Exception ex) { SotorLog.Warn($"Keep road: the keep door's Alt marker failed ({ex.GetType().Name}): {ex.Message}"); }
        }

        internal static bool SpellsOn(Mission m) => Current != null && m != null && ReferenceEquals(Current.Mission, m);

        protected override void OnEndMission()
        {
            base.OnEndMission();
            SotorDoorMarkerProvider.Clear(MissionName);
            try { Mission.CanAgentRout_AdditionalCondition -= NoOneLeaves; } catch { }
            if (Phase == Beat.Arrived)
            {
                SotorBloodPath.SetFlag(KRoadDone);
                SotorBloodEndFlow.OpenAfterThisMission(() => SotorCountessReturns.Open(true), "the keep");
            }
            else if (Phase == Beat.GateTalk || Phase == Beat.Fighting)
            {
                SotorBloodPathFlow.Notice("sotor_vp2_cr_lost");
                SotorLog.Info("The road to the keep: left before the door; the keep is still hers.");
            }
            if (Current == this) Current = null;
        }

        private bool NoOneLeaves(Agent a) => false;

        public override void AfterStart()
        {
            base.AfterStart();
            try
            {

                SotorBloodKeepSiege.TownNight(Mission, "the road to the keep", SotorBloodKeepSiege.TownStealthAtmosphere);
                SotorVampireHouse.PaintBloodDragonBanners(Mission.Scene, "the road to the keep");

                Mission.SetMissionMode(MissionMode.Battle, true);
                Mission.IsFriendlyMission = false;
                Mission.IsInventoryAccessible = false;
                Mission.CanAgentRout_AdditionalCondition += NoOneLeaves;
                foreach (int id in SiegeLadderFaces) try { Mission.Scene.SetAbilityOfFacesWithId(id, false); } catch { }
                OpenGates();
                CollectSites();
                FindKeepDoor();
                PlaceKeepDoors();
                uint c1 = Hero.MainHero?.MapFaction?.Color ?? uint.MaxValue, c2 = Hero.MainHero?.MapFaction?.Color2 ?? uint.MaxValue;
                _ours = Mission.Teams.Add(BattleSideEnum.Attacker, c1, c2);
                Mission.PlayerTeam = _ours;
                _dead = Mission.Teams.Add(BattleSideEnum.Defender, 0xFF2B1A3Au, 0xFF0A0A0Au);

                _oursB = Mission.Teams.Add(BattleSideEnum.Attacker, c1, c2);
                _deadB = Mission.Teams.Add(BattleSideEnum.Defender, 0xFF2B1A3Au, 0xFF0A0A0Au);

                Formation ours = _ours.GetFormation(FormationClass.Infantry);
                List<Vec3> spots = SpotsAround(Start + new Vec3(-1.5f, 0f, 0f), TowardGate, 4);
                int s = 0;
                Vec3 Next() => s < spots.Count ? spots[s++] : Start;
                _player = Mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(CharacterObject.PlayerCharacter))
                    .Team(_ours).InitialPosition(Start + new Vec3(0f, 0f, 0.3f)).InitialDirection(TowardGate)
                    .NoHorses(true).CivilianEquipment(false).Controller(AgentControllerType.Player));
                _player.FadeIn();
                _player.Formation = ours;
                _elder = Spawn(SotorGravemootPreview.Character(CampaignBehaviors.SotorMentorDialogs.VampireId), Next(), TowardGate, _ours, ours);
                if (_elder != null) _elderFury = SotorElderFury.Empower(_elder, "the road to the keep");
                Hero rowan = SotorBloodKeep.RowanJoined && SotorBloodPath.Get(SotorBloodPath.KCourtyardRowan) == 0 ? SotorBloodKeep.RowanHero : null;
                if (rowan != null && rowan.IsAlive && rowan.CharacterObject != null) _rowan = Spawn(rowan.CharacterObject, Next(), TowardGate, _ours, ours);
                NoTalk(_rowan);
                NoTalk(_elder);
                SotorLog.Info($"The road to the keep: you at the siege's start outside the main gate with the Elder {(_elder != null ? "in" : "MISSING")} "
                              + $"and Rowan {(_rowan != null ? "in" : "out")}; the road {Road.Length} points to the keep's door.");

                try { ours?.SetMovementOrder(MovementOrder.MovementOrderStop); } catch { }
                HoldForTheTalk(true);
                Phase = Beat.GateTalk;
                _timer = 0f;

                SotorBattleMusicView.Begin(600);
            }
            catch (Exception ex)
            {
                SotorLog.Error($"The road to the keep: failed to start ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void CollectSites()
        {
            int onNav = 0;
            foreach (Site site in Sites)
            {
                _sites.Add(site.At);
                if (Floor(site.At) != null) onNav++;
            }
            SotorLog.Info($"The road to the keep: {_sites.Count} fixed places for the fights, {onNav} on the walkable ground here "
                          + $"({Sites.Count(s => s.Route >= 0)} along the way to the keep, {Sites.Count(s => s.Route < 0)} off it).");
        }

        private const float FloorAbove = 1.8f, FloorBelow = 3f;

        private Vec3? Floor(Vec3 near)
        {
            try
            {
                Vec3 top = new Vec3(near.x, near.y, near.z + FloorAbove), bottom = new Vec3(near.x, near.y, near.z - FloorBelow);
                if (!Mission.Scene.RayCastForClosestEntityOrTerrain(top, bottom, out float dist, 0.05f)) return null;
                Vec3 g = new Vec3(near.x, near.y, top.z - dist);
                PathFaceRecord r = PathFaceRecord.NullFaceRecord;
                Mission.Scene.GetNavMeshFaceIndex(ref r, g, true);
                return r.IsValid() ? g : (Vec3?)null;
            }
            catch { return null; }
        }

        private static int NearestRoad(Vec3 at, out float across)
        {
            int best = 0;
            float bd = float.MaxValue;
            for (int i = 0; i < Road.Length; i++)
            {
                float d = Road[i].AsVec2.DistanceSquared(at.AsVec2);
                if (d < bd) { bd = d; best = i; }
            }
            across = (float)Math.Sqrt(bd);
            return best;
        }

        private void OpenGates()
        {
            int opened = 0;
            foreach (CastleGate gate in Mission.MissionObjects.OfType<CastleGate>().ToList())
            {
                try
                {
                    gate.OpenDoorAndDisableGateForCivilianMission();
                    opened++;
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"The road to the keep: a gate would not open ({ex.GetType().Name}): {ex.Message}");
                }
            }
            SotorLog.Info($"The road to the keep: {opened} town gate(s) opened, the civilian way.");
        }

        private Agent Spawn(CharacterObject who, Vec3 at, Vec2 face, Team team, Formation formation)
        {
            if (who == null) return null;
            if (who.IsHero && who.HeroObject != null) SotorVampireHouse.FullHealth(who.HeroObject);
            var build = new AgentBuildData(new SimpleAgentOrigin(who)).Team(team).InitialPosition(at + new Vec3(0f, 0f, 0.3f))
                .InitialDirection(face).NoHorses(true).CivilianEquipment(false).Controller(AgentControllerType.AI);
            if (formation != null) build.Formation(formation);
            Agent a = Mission.SpawnAgent(build);
            if (a == null) return null;
            a.FadeIn();
            a.Health = a.HealthLimit;
            return a;
        }

        private List<Vec3> SpotsAround(Vec3 center, Vec2 facing, int count, float spacing = 1.4f)
        {
            var list = new List<Vec3>();
            Vec2 side = new Vec2(-facing.y, facing.x);
            for (int ring = 0; ring <= 10 && list.Count < count; ring++)
                for (int j = -ring; j <= ring && list.Count < count; j++)
                    for (int i = -ring; i <= ring && list.Count < count; i++)
                    {
                        if (Math.Max(Math.Abs(i), Math.Abs(j)) != ring) continue;
                        Vec2 d = side * (i * spacing) - facing * (j * spacing);
                        Vec3? f = Floor(new Vec3(center.x + d.x, center.y + d.y, center.z));
                        if (f == null || Math.Abs(f.Value.z - center.z) > 1.5f) continue;
                        Vec3 ground = f.Value;
                        if (list.Any(q => q.DistanceSquared(ground) < spacing * spacing * 0.8f)) continue;
                        list.Add(ground);
                    }
            return list;
        }

        private void NoTalk(Agent a)
        {
            var talk = Mission.GetMissionBehavior<MissionConversationLogic>();
            if (a != null && talk != null) Uninteractable(talk).Add(a);
        }

        private void Talk(Agent with, string what)
        {
            try
            {
                if (with == null || !with.IsActive()) return;
                var talk = Mission.GetMissionBehavior<MissionConversationLogic>();
                if (talk != null) Uninteractable(talk).Remove(with);
                talk?.StartConversation(with, false);
                SotorLog.Info($"The road to the keep: {what} begins.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"The road to the keep: {what} did not start ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static bool Talking => Campaign.Current?.ConversationManager?.IsConversationInProgress == true;

        private const float TalkAfter = 1.2f, TalkGrace = 2f;
        private bool _talkSeen;
        private float _talkAskedAt;

        private void HoldForTheTalk(bool hold)
        {
            foreach (Agent a in new[] { _elder, _rowan })
            {
                if (a == null || !a.IsActive()) continue;
                try
                {
                    if (hold)
                    {
                        var pos = new WorldPosition(Mission.Scene, UIntPtr.Zero, a.Position, false);
                        a.SetScriptedPosition(ref pos, false, Agent.AIScriptedFrameFlags.NoAttack | Agent.AIScriptedFrameFlags.DoNotRun);
                    }
                    else a.DisableScriptedMovement();
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"The road to the keep: {a.Name} could not be {(hold ? "held for" : "let go after")} the Elder's word ({ex.GetType().Name}): {ex.Message}");
                }
            }
        }

        public override void OnMissionTick(float dt)
        {
            base.OnMissionTick(dt);
            try
            {
                _timer += dt;
                _elderFury?.Tick(Mission);
                foreach (Agent a in _stepOut) StepOut(a);
                _stepOut.Clear();
                TickRecoveries();
                switch (Phase)
                {
                    case Beat.GateTalk:
                        if (Talking) { _talkSeen = true; return; }
                        if (!_talked)
                        {
                            if (_timer < TalkAfter) return;
                            _talked = true;
                            _talkAskedAt = _timer;
                            if (_elder != null && _elder.IsActive()) { Talk(_elder, "the Elder's word outside the gate"); return; }
                        }
                        if (!_talkSeen && _elder != null && _elder.IsActive() && _timer - _talkAskedAt < TalkGrace) return;
                        SotorLog.Info(_talkSeen
                            ? "The road to the keep: the Elder's word outside the gate closed; the fight begins."
                            : $"The road to the keep: the Elder's word outside the gate never opened (the Elder {(_elder != null && _elder.IsActive() ? "here" : "MISSING")}); the fight begins without it.");
                        BeginTheFight();
                        return;
                    case Beat.Fighting:
                        if (_player == null || !_player.IsActive()) return;
                        if (Mission.CurrentTime >= _topUpAt)
                        {
                            _topUpAt = Mission.CurrentTime + TopUpGap;
                            TickPockets();
                            Orders();
                        }
                        if (!_doorUsable && _player.Position.Distance(KeepDoor) <= DoorReach) Arrive("reached");
                        return;
                    case Beat.Arrived:
                    case Beat.Lost:
                        if (_ending || _timer < (Phase == Beat.Lost ? 3f : 0.6f)) return;
                        _ending = true;

                        if (Phase == Beat.Lost) Phase = Beat.Left;
                        Mission.EndMission();
                        return;
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"The road to the keep: a tick failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void BeginTheFight()
        {
            NoTalk(_elder);
            HoldForTheTalk(false);
            try { Mission.SetMissionMode(MissionMode.Battle, false); } catch { }
            foreach (Agent a in new[] { _player, _elder, _rowan }) if (a != null && a.IsActive()) try { a.SetWatchState(Agent.WatchState.Alarmed); } catch { }
            try { _ours.GetFormation(FormationClass.Infantry)?.SetMovementOrder(MovementOrder.MovementOrderFollow(_player)); } catch { }
            try { SoundEvent.PlaySound2D("event:/alerts/horns/attack"); } catch { }
            SotorBattleMusicView.Begin(600);

            for (int i = 0; i < Pockets; i++)
            {
                bool first = i < 7;
                int c = first ? i : i - 7;
                _pockets[i] = new Pocket
                {
                    DeadTeam = first ? _dead : _deadB,
                    KinTeam = first ? _ours : _oursB,
                    DeadClass = DeadClasses[c],
                    KinClass = first ? KindredClasses[c] : DeadClasses[c],
                };
            }

            for (int i = 0; i < Pockets; i++) PlacePocket(_pockets[i], true, i < 2 ? StartFightNear : 0f);
            Orders();
            _topUpAt = Mission.CurrentTime + TopUpGap;
            Phase = Beat.Fighting;
            _timer = 0f;
            SotorLog.Info($"The road to the keep: \"With me!\" The town at war: {_pockets.Count(p => p.Placed)} small fights "
                          + $"({_pockets.Sum(p => p.Dead.Count)} of her dead, {_pockets.Sum(p => p.Kin.Count)} kindred) across {_sites.Count} places.");
        }

        private const float StartFightNear = 70f;

        private void PlacePocket(Pocket p, bool first, float within = 0f)
        {
            if (p == null || p.Placed || _sites.Count == 0 || _player == null) return;
            Vec3 you = _player.Position;
            int progress = Progress(you);
            float far = within > 0f ? within : first ? AheadMax * 1.6f : AheadMax;
            var taken = _pockets.Where(q => q != null && q != p && q.Placed).Select(q => _sites[q.Site]).ToList();
            var open = Enumerable.Range(0, _sites.Count).Where(i =>
            {
                float d = _sites[i].Distance(you);
                return d >= AheadMin && d <= far && taken.All(t => t.Distance(_sites[i]) >= PocketApart);
            }).ToList();
            if (open.Count == 0) return;

            float yourWay = you.Distance(KeepDoor);
            var ahead = open.Where(i => Sites[i].Route > progress || (Sites[i].Route < 0 && Sites[i].At.Distance(KeepDoor) < yourWay + 30f)).ToList();
            List<int> from = ahead.Count > 0 && MBRandom.RandomFloat < 0.8f ? ahead : open;
            p.Site = from[MBRandom.RandomInt(from.Count)];
            p.Life = Mission.CurrentTime + PocketLife;
            p.WantDead = Math.Max(4, (int)Math.Round(Sites[p.Site].Dead * SiteScale));
            p.WantKin = Math.Max(2, (int)Math.Round(Sites[p.Site].Kin * SiteScale));
            TopUpPocket(p, int.MaxValue);
        }

        private int TopUpPocket(Pocket p, int max)
        {
            if (!p.Placed) return 0;
            Vec3 you = _player.Position;
            List<Vec3> spots = SiteSpots(p.Site).Where(q => q.Distance(you) >= SpawnAway).ToList();
            if (spots.Count == 0) return 0;
            int made = 0, k = 0;
            while (made < max && p.Kin.Count < p.WantKin && k < spots.Count)
            {
                if (MakeOne(false, spots[k++], p)) made++;
            }
            int d = spots.Count - 1;
            while (made < max && p.Dead.Count < p.WantDead && d >= 0)
            {
                if (MakeOne(true, spots[d--], p)) made++;
            }
            return made;
        }

        private static int Progress(Vec3 at)
        {
            int best = 0;
            float bd = float.MaxValue;
            foreach (Site s in Sites)
            {
                if (s.Route < 0) continue;
                float d = s.At.DistanceSquared(at);
                if (d < bd) { bd = d; best = s.Route; }
            }
            return best;
        }

        private const float PocketLife = 60f;

        private void TickPockets()
        {
            Vec3 you = _player.Position;
            int budget = PerTick;
            foreach (Pocket p in _pockets)
            {
                if (p == null) continue;
                p.Dead.RemoveAll(a => a == null || !a.IsActive());
                p.Kin.RemoveAll(a => a == null || !a.IsActive());
                if (!p.Placed) continue;
                float d = _sites[p.Site].Distance(you);
                if (d > PocketFar)
                {

                    foreach (Agent a in p.Dead.Concat(p.Kin).ToList()) try { a.FadeOut(true, false); } catch { }
                    p.Dead.Clear();
                    p.Kin.Clear();
                    p.Site = -1;
                    continue;
                }
                bool young = Mission.CurrentTime < p.Life;
                if (young && d >= SpawnAway && budget > 0) budget -= TopUpPocket(p, budget);

                if (!young && (p.Dead.Count == 0 || p.Kin.Count == 0))
                {
                    if (p.Dead.Count + p.Kin.Count == 0) p.Site = -1;
                    else if (d > 80f)
                    {
                        foreach (Agent a in p.Dead.Concat(p.Kin).ToList()) try { a.FadeOut(true, false); } catch { }
                        p.Dead.Clear();
                        p.Kin.Clear();
                        p.Site = -1;
                    }
                }
            }
            foreach (Pocket p in _pockets)
                if (p != null && !p.Placed && p.Dead.Count + p.Kin.Count == 0 && budget > 0) { PlacePocket(p, false); budget -= p.WantDead + p.WantKin; }
        }

        private bool MakeOne(bool dead, Vec3 at, Pocket p)
        {
            Vec3 middle = _sites[p.Site];
            Vec2 face = (middle - at).AsVec2;
            face = face.LengthSquared > 0.01f ? face.Normalized() : (_player.Position - at).AsVec2.Normalized();
            CharacterObject who;
            if (dead)
            {
                bool ranged = (_madeDead % RangedEvery) == RangedEvery - 1;
                string id = ranged ? DeadRanged[MBRandom.RandomInt(DeadRanged.Length)] : DeadMelee[MBRandom.RandomInt(DeadMelee.Length)];
                who = MBObjectManager.Instance.GetObject<CharacterObject>(id);
            }
            else who = MBObjectManager.Instance.GetObject<CharacterObject>(Kindred[MBRandom.RandomInt(Kindred.Length)]);
            if (who == null) return false;
            Team team = dead ? p.DeadTeam : p.KinTeam;
            Formation f = team?.GetFormation(dead ? p.DeadClass : p.KinClass);
            Agent a = Spawn(who, at, face, team, f);
            if (a == null) return false;
            NoTalk(a);
            try { a.SetWatchState(Agent.WatchState.Alarmed); } catch { }
            if (dead) { p.Dead.Add(a); _madeDead++; }
            else { p.Kin.Add(a); _madeKindred++; }
            return true;
        }

        private List<Vec3> SiteSpots(int site)
        {
            if (_siteSpots.TryGetValue(site, out List<Vec3> found)) return found;
            int want = (int)Math.Round((Sites[site].Dead + Sites[site].Kin) * SiteScale) + 6;
            found = SpotsAround(_sites[site], Vec2.Forward, want, 1.3f);
            _siteSpots[site] = found;
            return found;
        }

        private void Orders()
        {
            try
            {
                foreach (Pocket p in _pockets)
                {
                    if (p == null || p.DeadTeam == null || p.KinTeam == null) continue;
                    Formation d = p.DeadTeam.GetFormation(p.DeadClass);
                    if (d != null && d.CountOfUnits > 0)
                    {
                        d.SetMovementOrder(MovementOrder.MovementOrderCharge);
                        d.SetFiringOrder(FiringOrder.FiringOrderFireAtWill);
                    }
                    Formation k = p.KinTeam.GetFormation(p.KinClass);
                    if (k != null && k.CountOfUnits > 0) k.SetMovementOrder(MovementOrder.MovementOrderCharge);
                }
                Formation you = _ours.GetFormation(FormationClass.Infantry);
                if (you != null && you.CountOfUnits > 0 && _player != null && _player.IsActive())
                    you.SetMovementOrder(MovementOrder.MovementOrderFollow(_player));
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"The road to the keep: orders failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private bool _doorUsable;

        private void FindKeepDoor()
        {
            try
            {
                var points = Mission.MissionObjects.OfType<SandBox.Objects.PassageUsePoint>().Where(p => p.GameEntity != null).ToList();
                var near = points.Where(p => p.GameEntity.GlobalPosition.Distance(KeepDoor) < 10f).ToList();
                _doorUsable = near.Count > 0;
                SotorLog.Info($"The road to the keep: {points.Count} door(s) to use in the town, {near.Count} by the keep's door"
                              + $"{(_doorUsable ? "; the keep opens by using it" : "; none, so walking up to the door opens the keep")}.");
            }
            catch (Exception ex)
            {
                _doorUsable = false;
                SotorLog.Warn($"The road to the keep: the keep's door could not be looked for ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static readonly (string Name, Vec3 StandAt, Vec2 Toward, float Width, float Height)[] KeepDoors =
        {
            ("the keep's door", new Vec3(752.9f, 809.3f, 67.41f), new Vec2(0f, 1f), 3.2f, 4.2f),
            ("the balcony door", new Vec3(714.2f, 789.6f, 80.97f), new Vec2(1.4f, 1.5f), 1.8f, 2.8f),
            ("the high balcony door", new Vec3(753.7f, 780.5f, 94.30f), new Vec2(0f, 1f), 1.8f, 2.8f),
        };
        private readonly List<SotorArenaExitDoor> _keepDoors = new List<SotorArenaExitDoor>();

        private void PlaceKeepDoors()
        {
            var made = new List<string>();
            foreach (var way in KeepDoors)
            {
                try
                {
                    SotorArenaExitDoor door = SotorArenaExitDoor.PlaceFacing(Mission.Scene, way.Name, way.StandAt, way.Toward, way.Width, way.Height,
                        "sotor_vp2_kr_door_enter", out string how);
                    if (door == null) continue;
                    string name = way.Name;
                    door.Open = true;
                    door.OnLeave = () => SotorNextFrame.Run(() => Arrive("used (" + name + ")"));
                    _keepDoors.Add(door);
                    made.Add($"{name} ({how})");
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"The road to the keep: the door {way.Name} failed ({ex.GetType().Name}): {ex.Message}");
                }
            }
            if (_keepDoors.Count > 0) _doorUsable = true;
            SotorLog.Info($"The road to the keep: {_keepDoors.Count} of {KeepDoors.Length} doors into the keep to use: {string.Join("; ", made)}.");
        }

        public override void OnObjectUsed(Agent userAgent, UsableMissionObject usedObject)
        {
            base.OnObjectUsed(userAgent, usedObject);
            if (Phase == Beat.Fighting && userAgent != null && userAgent == _player && usedObject is SandBox.Objects.PassageUsePoint
                && usedObject.GameEntity != null && usedObject.GameEntity.GlobalPosition.Distance(KeepDoor) < 10f)
                Arrive("used");
        }

        private void Arrive(string how)
        {
            if (Phase != Beat.Fighting) return;
            Phase = Beat.Arrived;
            _timer = 0f;

            SotorBattleMusicView.CarryOn();
            SotorLog.Info($"The road to the keep: the keep's door {how}; {_madeDead} of her dead and {_madeKindred} kindred made in all; the keep next.");
        }

        public override void OnAgentHit(Agent affectedAgent, Agent affectorAgent, in MissionWeapon affectorWeapon, in Blow blow, in AttackCollisionData attackCollisionData)
        {
            base.OnAgentHit(affectedAgent, affectorAgent, affectorWeapon, blow, attackCollisionData);

            if (affectedAgent == null || Phase != Beat.Fighting) return;
            if (affectedAgent != _elder && affectedAgent != _rowan) return;
            if (affectedAgent.Health < 1f) affectedAgent.Health = 1f;
            if (affectedAgent.Health <= 1.5f && !_downed.Contains(affectedAgent)) _stepOut.Add(affectedAgent);
        }

        internal static bool SparesHero(BasicCharacterObject c)
        {
            var r = Current;
            if (r == null || c == null || r.Mission == null || !ReferenceEquals(r.Mission, Mission.Current)) return false;
            return c == r._elder?.Character || c == r._rowan?.Character;
        }

        private void StepOut(Agent a)
        {
            if (a == null || !a.IsActive() || !_downed.Add(a)) return;
            try
            {
                a.SetMortalityState(Agent.MortalityState.Invulnerable);
                a.SetAgentFlags(a.GetAgentFlags() & ~AgentFlag.CanAttack);
                _downedAt[a] = Mission.CurrentTime;

                try
                {
                    var pos = new WorldPosition(Mission.Scene, UIntPtr.Zero, a.Position, false);
                    a.SetScriptedPosition(ref pos, false, Agent.AIScriptedFrameFlags.NoAttack);
                }
                catch { }
                SotorKnockDown.Fall(a);
                SotorLog.Info($"The road to the keep: {a.Name} is knocked down (back on his feet soon).");
            }
            catch { }
        }

        private const float RecoverAfter = 12f, RecoverHealth = 0.5f;
        private readonly Dictionary<Agent, float> _downedAt = new Dictionary<Agent, float>();

        private static ActionIndexCache _wearyStart, _wearyLoop;
        private static bool _wearyMade;

        private static void PlayWeary(Agent agent, bool start)
        {
            if (agent == null || !agent.IsActive()) return;
            try
            {
                if (!_wearyMade) { _wearyStart = ActionIndexCache.Create("act_conversation_weary_start"); _wearyLoop = ActionIndexCache.Create("act_conversation_weary_loop"); _wearyMade = true; }
                ActionIndexCache now = agent.GetCurrentAction(0);
                if (!start && (now == _wearyStart || now == _wearyLoop)) return;
                agent.SetActionChannel(0, start ? _wearyStart : _wearyLoop, true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
            }
            catch { }
        }

        private void TickRecoveries()
        {
            if (_downedAt.Count == 0) return;
            foreach (var kv in _downedAt.ToList())
            {
                Agent a = kv.Key;
                if (a == null || !a.IsActive()) { _downedAt.Remove(a); continue; }
                if (Mission.CurrentTime - kv.Value < RecoverAfter) { SotorKnockDown.Tick(a, Mission.CurrentTime - kv.Value, RecoverAfter); continue; }
                _downedAt.Remove(a);
                _downed.Remove(a);
                SotorKnockDown.Up(a);
                try
                {
                    try { a.DisableScriptedMovement(); } catch { }
                    try { a.SetActionChannel(0, ActionIndexCache.act_none, true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true); } catch { }
                    a.Health = Math.Max(a.Health, a.HealthLimit * RecoverHealth);
                    a.SetMortalityState(Agent.MortalityState.Mortal);
                    a.SetAgentFlags(a.GetAgentFlags() | AgentFlag.CanAttack);
                    SotorLog.Info($"The road to the keep: {a.Name} rises again.");
                }
                catch { }
            }
        }

        public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
        {
            base.OnAgentRemoved(affectedAgent, affectorAgent, agentState, blow);
            _elderFury?.OnAgentRemoved(affectedAgent, affectorAgent, agentState);
            if (affectedAgent == null || affectedAgent != _player) return;
            if (Phase != Beat.GateTalk && Phase != Beat.Fighting) return;
            Phase = Beat.Lost;
            _timer = 0f;

            SotorBloodPathFlow.Notice("sotor_vp2_cr_saved");
            SotorLog.Info("The road to the keep: you fall and are dragged out (try again from the Blood Keep's menu).");
        }
    }
}
