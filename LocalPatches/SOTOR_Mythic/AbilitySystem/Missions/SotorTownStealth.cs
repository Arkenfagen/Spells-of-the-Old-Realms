using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using SandBox;
using SandBox.Conversation.MissionLogics;
using SandBox.Missions;
using SandBox.Missions.AgentBehaviors;
using SandBox.Missions.MissionLogics;
using SandBox.Objects;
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

    public class SotorTownStealth : MissionLogic
    {
        internal const string MissionName = "SotorTownStealth";
        private const string Levels = "level_3 civilian";
        internal static SotorTownStealth Current;

        private static readonly Vec3 Dock = new Vec3(848.40f, 636.80f, -18.0f);
        private static readonly Vec2 DockFacing = new Vec2(-0.178f, 0.984f);
        private static readonly Vec3 CountessSpot = new Vec3(849.68f, 637.02f, -18.0f);
        private static readonly Vec3 LadderFoot = new Vec3(848.118f, 638.371f, -17.8f);
        private static readonly Vec3 LadderEuler = new Vec3(-0.332f, 0f, 0.179f);

        private static readonly Vec3 CountessAway = new Vec3(921.26f, 628.60f, -15.0f);
        private static readonly Vec3 KeepDoor = new Vec3(753.0f, 811.3f, 68.1f);
        private const float FailSeconds = 4f;

        private static readonly int[] SiegeLadderFaces = { 450, 451, 352, 353 };

        private static readonly Vec3[] Route =
        {
            new Vec3(848.1f, 638.4f, -18.0f),
            new Vec3(847.6f, 641.4f, -12.3f), new Vec3(850.7f, 645.4f, -12.2f), new Vec3(865.8f, 655.9f, -1.5f), new Vec3(852.7f, 664.3f, 4.7f),
            new Vec3(846.6f, 668.4f, 4.7f), new Vec3(863.6f, 675.5f, 12.2f), new Vec3(858.6f, 686.9f, 19.8f), new Vec3(853.9f, 693.1f, 24.2f),
            new Vec3(864.9f, 700.8f, 31.2f), new Vec3(848.6f, 710.5f, 43.6f), new Vec3(839.5f, 715.9f, 51.3f), new Vec3(833.5f, 717.6f, 57.9f),
            new Vec3(827.4f, 719.2f, 58.7f), new Vec3(827.2f, 727.3f, 63.0f), new Vec3(807.3f, 731.4f, 62.8f), new Vec3(801.1f, 732.0f, 55.9f),
            new Vec3(786.9f, 734.9f, 58.4f), new Vec3(777.4f, 746.8f, 58.5f), new Vec3(768.4f, 756.6f, 58.3f), new Vec3(771.5f, 770.9f, 59.1f),
            new Vec3(775.5f, 789.2f, 65.2f), new Vec3(764.2f, 798.5f, 65.5f), new Vec3(753.0f, 811.3f, 68.0f),
        };

        private static readonly (Vec3[] Points, bool PingPong, int Men)[] Patrols =
        {

            (new[] { new Vec3(865.5f, 656.0f, -1.7f), new Vec3(870.5f, 657.5f, -1.4f), new Vec3(861.5f, 653.6f, -5.0f) }, false, 1),
            (new[] { new Vec3(856.5f, 662.5f, 4.6f), new Vec3(845.5f, 666.0f, 4.7f), new Vec3(840.0f, 671.0f, 5.8f) }, false, 1),
            (new[] { new Vec3(852.5f, 673.3f, 8.9f), new Vec3(866f, 675f, 12.2f), new Vec3(869.5f, 681f, 12.3f), new Vec3(861f, 680f, 14.7f) }, true, 1),
            (new[] { new Vec3(859.5f, 685.5f, 18.5f), new Vec3(848f, 692f, 24.3f), new Vec3(844.5f, 692f, 24.6f), new Vec3(852f, 697.5f, 24.3f) }, false, 1),
            (new[] { new Vec3(857f, 696f, 26.5f), new Vec3(866.5f, 700f, 31.2f), new Vec3(863.5f, 706f, 31.8f) }, true, 1),
            (new[] { new Vec3(862f, 703.5f, 31.9f), new Vec3(850f, 709.5f, 42.7f), new Vec3(840.5f, 715.3f, 51.2f) }, true, 1),
            (new[] { new Vec3(826.8f, 727.5f, 63f), new Vec3(816f, 729.6f, 63f), new Vec3(807.5f, 731.3f, 62.8f), new Vec3(797.5f, 733f, 58.6f) }, true, 1),
            (new[] { new Vec3(790f, 746f, 66.6f), new Vec3(810f, 741f, 66.6f), new Vec3(830f, 732f, 66.7f), new Vec3(846f, 728f, 66.6f) }, true, 2),

            (new[] { new Vec3(783.0f, 739.6f, 58.4f), new Vec3(777f, 746.5f, 58.5f), new Vec3(764f, 754f, 58.4f) }, true, 2),
            (new[] { new Vec3(771.6f, 792.1f, 65.3f), new Vec3(765f, 796f, 65.5f), new Vec3(752f, 798f, 65.3f), new Vec3(757.5f, 804.5f, 65.6f) }, false, 1),

            (new[] { new Vec3(784.00f, 693.00f, 36.37f), new Vec3(796.00f, 696.00f, 38.03f), new Vec3(808.00f, 699.00f, 38.62f) }, true, 1),
            (new[] { new Vec3(636.00f, 716.00f, 49.62f), new Vec3(624.00f, 716.00f, 50.05f), new Vec3(612.00f, 716.00f, 50.13f) }, true, 1),
            (new[] { new Vec3(748.00f, 756.00f, 65.39f), new Vec3(748.00f, 765.00f, 65.22f), new Vec3(748.00f, 773.00f, 65.27f) }, true, 1),
        };

        private static readonly (Vec3 At, Vec2 Facing)[] Sentries =
        {
            (new Vec3(829.4f, 718.7f, 58.8f), new Vec2(-0.97f, 0.24f)),
            (new Vec3(788.5f, 734.6f, 58.4f), new Vec2(-1f, 0f)),
            (new Vec3(775.5f, 789.2f, 65.2f), new Vec2(0f, 1f)),

            (new Vec3(755.7f, 811.6f, 67.9f), new Vec2(-1f, 0f)),
        };

        private static readonly (Vec3 At, Vec2 Facing)[] Posts =
        {
            (new Vec3(606.00f, 712.00f, 49.06f), new Vec2(-0.94f, -0.34f)),
            (new Vec3(602.87f, 760.64f, 55.78f), new Vec2(-0.71f, 0.71f)),
            (new Vec3(646.00f, 772.00f, 50.23f), new Vec2(0f, 1f)),
            (new Vec3(662.00f, 670.00f, 49.81f), new Vec2(0f, -1f)),
            (new Vec3(740.00f, 722.00f, 46.49f), new Vec2(0f, 1f)),
            (new Vec3(763.00f, 676.00f, 31.12f), new Vec2(0f, -1f)),
            (new Vec3(786.28f, 707.38f, 37.46f), new Vec2(-1f, 0f)),
            (new Vec3(818.00f, 693.00f, 37.57f), new Vec2(1f, 0f)),
            (new Vec3(820.00f, 714.00f, 42.53f), new Vec2(1f, 0f)),
            (new Vec3(628.00f, 745.00f, 50.61f), new Vec2(-1f, 0f)),
            (new Vec3(742.00f, 755.00f, 65.34f), new Vec2(-0.34f, -0.94f)),
            (new Vec3(805.59f, 778.06f, 61.83f), new Vec2(1f, 0f)),
            (new Vec3(850.00f, 792.00f, 62.16f), new Vec2(1f, 0f)),
            (new Vec3(878.00f, 826.00f, 67.25f), new Vec2(0f, 1f)),
            (new Vec3(711.00f, 786.00f, 80.37f), new Vec2(-0.71f, -0.71f)),
            (new Vec3(712.50f, 783.50f, 80.37f), new Vec2(-0.34f, -0.94f)),
        };

        private readonly List<SotorArenaExitDoor> _waysIn = new List<SotorArenaExitDoor>();
        private const int MostPosts = 14, DoorPostsMost = 1;
        private const float PostNearRoute = 14f, PostSpacing = 6f, DoorRadius = 25f;

        private static readonly string[] GuardTroops = { "sotor_vampire_bloodsworn", "sotor_blood_dragon", "sotor_vampire_spawn", "sotor_blood_knight" };

        internal enum Beat { None, Briefing, Sneaking, Arrived, Failed }
        internal Beat Phase { get; private set; } = Beat.None;
        internal static Beat CurrentBeat => Current?.Phase ?? Beat.None;

        private Agent _player, _countess;
        private Team _ours, _town;
        private readonly List<Agent> _guards = new List<Agent>();
        private float _timer;
        private bool _briefed;
        private int _gi;

        internal static Agent CountessAgent => Current?._countess;

        private static readonly AccessTools.FieldRef<MissionConversationLogic, HashSet<Agent>> Uninteractable =
            AccessTools.FieldRefAccess<MissionConversationLogic, HashSet<Agent>>("_uninteractableAgents");

        public static Mission Open()
        {
            CampaignBehaviors.SotorMentorHeroes.Countess();

            SotorBloodKeepMission.KnightToRowan(storyPoint: true);
            SotorBloodKeepMission.HelmToRowan();
            var rec = SandBoxMissions.CreateSandBoxMissionInitializerRecord(SotorBloodKeepSiege.StreetsScene, Levels, false, DecalAtlasGroup.All);
            rec.DisableCorpseFadeOut = true;

            AtmosphereInfo atmosphere = rec.AtmosphereOnCampaign;
            if (rec.PlayingInCampaignMode)
            {
                atmosphere.TimeInfo.TimeOfDay = 23f;
                rec.AtmosphereOnCampaign = atmosphere;
                SotorLog.Info("Town stealth: the hour set to 23:00 on the campaign atmosphere before the load (the torches lit).");
            }

            bool handler = TaleWorlds.CampaignSystem.Settlements.Settlement.CurrentSettlement != null;
            SotorLog.Info($"Town stealth: opening {SotorBloodKeepSiege.StreetsScene} ({Levels}); native's agent handler {(handler ? "in" : "out (no current settlement)")}.");
            return MissionState.OpenNew(MissionName, rec, mission =>
            {
                var list = new List<MissionBehavior>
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
                    new CorpseDraggingMissionLogic(),
                    new SotorStealthRules("Town stealth"),
                    new SotorTownStealth(),
                };
                if (handler) list.Insert(9, new MissionAgentHandler());

                int at = list.FindIndex(b => b is SotorStealthRules);
                list.InsertRange(at, new MissionBehavior[]
                {
                    new MissionSettlementPrepareLogic(),
                    new MountAgentLogic(),
                    new MissionAgentPanicHandler(),
                    new MissionCrimeHandler(),
                    new MissionFightHandler(),
                    new CheckpointMissionLogic(),
                    new VisualTrackerMissionBehavior(),
                    new EquipmentControllerLeaveLogic(),
                    new SandBox.Missions.MissionEvents.MissionAIActivationDeactivationEventListenerLogic(),
                    new StealthPatrolPointMissionLogic(),
                    new SandBox.Missions.MissionEvents.ShowQuickInformationEventListenerLogic(),
                });
                return list.ToArray();
            }, true, true);
        }

        public SotorTownStealth()
        {
            Current = this;

            try { SotorDoorMarkerProvider.Show(MissionName, "sotor_blood_keep_door", KeepDoor, "lordshall", SotorText.GetObject("sotor_vp2_bk_name")); }
            catch (Exception ex) { SotorLog.Warn($"Town stealth: the keep door's Alt marker failed ({ex.GetType().Name}): {ex.Message}"); }
        }

        internal static bool SpellsOn(Mission m) => Current != null && m != null && ReferenceEquals(Current.Mission, m);

        protected override void OnEndMission()
        {
            base.OnEndMission();
            SotorDoorMarkerProvider.Clear(MissionName);
            if (_rules != null) _rules.OnGeneralAlarm -= OnAlarm;
            if (Phase == Beat.Arrived) SotorBloodEndFlow.OpenAfterThisMission(() => SotorCountessNight.Open(), "the keep");

            else if (Phase != Beat.None && Phase != Beat.Failed) SotorBloodPathFlow.Notice("sotor_vp2_ts_failed");
            if (Current == this) Current = null;
        }

        public override void AfterStart()
        {
            base.AfterStart();
            _rousedArrival = false;
            try
            {
                SotorBloodKeepSiege.TownNight(Mission, "the town by stealth", SotorBloodKeepSiege.TownStealthAtmosphere);
                Mission.SetMissionMode(MissionMode.Stealth, true);
                Mission.IsInventoryAccessible = false;
                Mission.IsFriendlyMission = false;
                foreach (int id in SiegeLadderFaces) try { Mission.Scene.SetAbilityOfFacesWithId(id, false); } catch { }
                uint c1 = Hero.MainHero?.MapFaction?.Color ?? uint.MaxValue, c2 = Hero.MainHero?.MapFaction?.Color2 ?? uint.MaxValue;

                _ours = Mission.AttackerTeam ?? Mission.Teams.Add(BattleSideEnum.Attacker, c1, c2);
                _town = Mission.DefenderTeam ?? Mission.Teams.Add(BattleSideEnum.Defender, 0xFF5A0A0Au, 0xFF140404u);
                Mission.PlayerTeam = _ours;

                Mission.PlayerTeam = _ours;

                _player = Mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(CharacterObject.PlayerCharacter))
                    .Team(_ours).InitialPosition(Ground(Dock) + new Vec3(0f, 0f, 0.3f)).InitialDirection(DockFacing.Normalized())
                    .NoHorses(true).CivilianEquipment(false).Controller(AgentControllerType.Player));
                _player.FadeIn();
                PlaceLadder();
                OpenTheRoute();
                SpawnGuards();
                PlaceWaysIn();

                try { _player.UpdateSpawnEquipmentAndRefreshVisuals(Hero.MainHero.StealthEquipment); }
                catch (Exception ex) { SotorLog.Warn($"Town stealth: your stealth gear was not put on ({ex.GetType().Name}): {ex.Message}"); }

                Vec3 by = Ground(CountessSpot);
                _countess = Mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(SotorGravemootPreview.Character(CampaignBehaviors.SotorMentorHeroes.CountessId)))
                    .Team(_ours).InitialPosition(by + new Vec3(0f, 0f, 0.3f)).InitialDirection(Toward(CountessSpot, Dock))
                    .NoHorses(true).CivilianEquipment(false).Controller(AgentControllerType.AI));
                _countess?.FadeIn();
                _countess?.SetMortalityState(Agent.MortalityState.Invulnerable);

                _rules = Mission.GetMissionBehavior<SotorStealthRules>();
                if (_rules != null)
                {
                    foreach (Agent g in _guards) _rules.AddWatcher(g);
                    _rules.OnGeneralAlarm += OnAlarm;
                }
                Phase = Beat.Briefing;

                if (_rules != null) _rules.Hushed = true;
                SotorLog.Info($"Town stealth: {_guards.Count} guards on the way to the keep; you at the ladder's foot outside the wall, the Countess {(_countess != null ? "beside you" : "MISSING")}.");
            }
            catch (Exception ex)
            {
                SotorLog.Error($"Town stealth: failed to start ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private SotorStealthRules _rules;
        private SotorBatsExit _batsExit;

        private const string HiveTroop = "sotor_blood_dragon_elite";

        private const int HiveFirst = 4, HiveBurst = 3, HiveMost = 30, HiveLeast = 12, HiveRoom = 10, RingTries = 24;
        private const float HiveNear = 20f, HiveFar = 45f, HiveWide = 70f, SameLevel = 8f, HiveEvery = 10f;
        private readonly List<Agent> _hive = new List<Agent>();
        private List<Vec3> _spots;
        private bool _hiveOn;
        private float _hiveNext, _hiveLogAt;
        private int _hiveSpawned;

        private static bool _rousedArrival;

        internal static bool TakeRousedArrival()
        {
            bool was = _rousedArrival;
            _rousedArrival = false;
            return was;
        }

        private void OnAlarm()
        {
            if (Phase != Beat.Sneaking && Phase != Beat.Briefing) return;
            if (_hiveOn) return;
            _hiveOn = true;
            _hiveNext = _timer;
            SotorLog.Info("Town stealth: the alarm is raised; the hive stirs (Blood Dragons all around you until you reach the keep).");
        }

        private List<Vec3> Spots()
        {
            if (_spots != null) return _spots;
            var all = new List<Vec3>();
            var entities = new List<GameEntity>();
            Mission.Scene.GetEntities(ref entities);
            uint shown = Mission.Scene.GetUpgradeLevelMask();
            foreach (GameEntity e in entities)
            {
                string[] names = SotorTownMassacre.MarkerNames(e);
                if (names.Length == 0) continue;
                bool marker = names.Any(n => n == "sp_guard" || n.StartsWith("sp_guard_", StringComparison.Ordinal)
                                             || SotorTownMassacre.CivilianSpots.Any(p => n.StartsWith(p, StringComparison.Ordinal)));
                if (marker && InTheseLevels(e, shown)) all.Add(Ground(e.GetGlobalFrame().origin));
            }
            all.AddRange(Sentries.Select(x => Ground(x.At)));
            all.AddRange(Posts.Select(x => Ground(x.At)));
            all.AddRange(Patrols.SelectMany(p => p.Points).Select(Ground));
            _spots = all.Where(OnNavMesh).ToList();
            SotorLog.Info($"Town stealth: {_spots.Count} spot(s) for the hive across the town.");
            return _spots;
        }

        private List<Vec3> AroundYou(Vec3 you, float far)
        {
            var near = Spots().Where(p => { float d = p.Distance(you); return d >= HiveNear && d <= far && Math.Abs(p.z - you.z) <= SameLevel; }).ToList();
            for (int k = 0; k < RingTries; k++)
            {
                float ang = MBRandom.RandomFloat * MathF.PI * 2f, r = HiveNear + MBRandom.RandomFloat * (far - HiveNear);
                Vec3 p = Ground(new Vec3(you.x + MathF.Cos(ang) * r, you.y + MathF.Sin(ang) * r, you.z));
                if (Math.Abs(p.z - you.z) <= SameLevel && OnNavMesh(p)) near.Add(p);
            }
            return near;
        }

        private void StirTheHive(int n)
        {
            CharacterObject dragon = MBObjectManager.Instance.GetObject<CharacterObject>(HiveTroop);
            if (dragon == null) { _hiveOn = false; SotorLog.Warn($"Town stealth: no {HiveTroop}; no hive."); return; }
            Vec3 you = _player.Position;
            List<Vec3> from = AroundYou(you, HiveFar);
            if (from.Count < 4) from = AroundYou(you, HiveWide);
            if (from.Count == 0) return;
            int made = 0;
            for (int i = 0; i < n; i++)
            {
                Vec3 at = from[MBRandom.RandomInt(from.Count)];
                Vec3 off = at + new Vec3(MBRandom.RandomFloat * 2f - 1f, MBRandom.RandomFloat * 2f - 1f, 0f);
                Agent a = Spawn(OnNavMesh(off) ? off : at, Toward(at, you), new[] { at }, false, null, dragon);
                if (a == null) continue;
                _hive.Add(a);
                _rules?.AddWatcher(a);
                _rules?.Aggro(a, true);
                made++;
            }
            _hiveSpawned += made;
            if (_timer >= _hiveLogAt)
            {
                _hiveLogAt = _timer + 20f;
                SotorLog.Info($"Town stealth: the hive: {made} more from {from.Count} spot(s) round you, {_hive.Count(x => x.IsActive())} alive, {_hiveSpawned} so far.");
            }
        }

        private void TickHive()
        {
            if (!_hiveOn || _timer < _hiveNext) return;
            _hiveNext = _timer + HiveEvery;
            _hive.RemoveAll(a => a == null || !a.IsActive());
            int room = HiveCap() - _hive.Count;
            if (room <= 0) return;
            StirTheHive(Math.Min(room, _hiveSpawned == 0 ? HiveFirst : HiveBurst));
        }

        private int HiveCap()
        {
            int size = 200;
            try { size = BannerlordConfig.GetRealBattleSize(); } catch { }
            int others = Mission.Agents.Count(a => a != null && a.IsActive() && a.IsHuman) - _hive.Count;
            return Math.Max(HiveLeast, Math.Min(HiveMost, size - others - HiveRoom));
        }

        private void PlaceLadder()
        {
            try
            {
                var entities = new List<GameEntity>();
                Mission.Scene.GetEntities(ref entities);
                GameEntity placed = entities.FirstOrDefault(e => e != null && e.Name == "civilian_ladder_6m"
                                                                 && e.GetGlobalFrame().origin.Distance(LadderFoot) < 1f);
                if (placed != null)
                {
                    SotorLog.Info($"Town stealth: the ladder up the wall is the scene's own (its body flags {placed.BodyFlag}, "
                                  + $"{((placed.BodyFlag & BodyFlags.Ladder) != 0 ? "climbable" : "NOT marked a ladder")}).");
                    return;
                }
                SotorLog.Warn("Town stealth: the scene has no ladder at the wall (an older streets scene?); making one at runtime.");
                MatrixFrame f = MatrixFrame.Identity;
                f.rotation.ApplyEulerAngles(LadderEuler);
                f.origin = LadderFoot;
                GameEntity ladder = GameEntity.Instantiate(Mission.Scene, "civilian_ladder_6m", f, true);
                if (ladder == null) { SotorLog.Warn("Town stealth: no civilian_ladder_6m prefab; no ladder at the wall."); return; }
                SotorLog.Info($"Town stealth: the ladder up the wall at its foot ({LadderFoot.x:0.0}, {LadderFoot.y:0.0}, {LadderFoot.z:0.0}), "
                              + $"made at its frame; its body flags {ladder.BodyFlag} ({((ladder.BodyFlag & BodyFlags.Ladder) != 0 ? "climbable" : "NOT marked a ladder")}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Town stealth: the ladder was not placed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static readonly (string Name, Vec3 At)[] SiegeClimb =
        {
            ("civilian_ladder_5m", new Vec3(839.43f, 715.76f, 51.30f)), ("civilian_ladder_5m", new Vec3(839.59f, 716.51f, 51.31f)),
            ("civilian_ladder_4m", new Vec3(834.96f, 716.92f, 55.44f)), ("civilian_ladder_4m", new Vec3(835.15f, 717.66f, 55.53f)),
            ("wooden_platform_c", new Vec3(835.95f, 718.56f, 54.95f)),

            ("wooden_platform_fence_b", new Vec3(835.90f, 718.63f, 53.89f)),
            ("wooden_platform_plank_f_column", new Vec3(836.20f, 716.25f, 50.14f)),
            ("wooden_platform_plank_f_column", new Vec3(836.89f, 718.65f, 51.23f)),
        };

        private bool _routeRechecked;

        private void OpenTheRoute()
        {
            try
            {
                var entities = new List<GameEntity>();
                Mission.Scene.GetEntities(ref entities);
                var off = new List<string>();
                foreach (GameEntity e in entities)
                {
                    string n = e?.Name;
                    if (string.IsNullOrEmpty(n) || !(n.StartsWith("barrier_", StringComparison.Ordinal) || n.StartsWith("barier_", StringComparison.Ordinal))) continue;
                    e.SetPhysicsState(false, true);
                    off.Add(n);
                }
                SotorLog.Info($"Town stealth: {off.Count} path barrier(s) off for the night{(_routeRechecked ? " (the 2 s check)" : "")}: {string.Join(", ", off)}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Town stealth: the path barriers could not be switched off ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void HideSiegeClimb()
        {
            try
            {
                var entities = new List<GameEntity>();
                Mission.Scene.GetEntities(ref entities);
                var hidden = new List<string>();

                var found = new bool[SiegeClimb.Length];
                foreach (GameEntity e in entities)
                {
                    if (e == null) continue;
                    string name = e.Name ?? "", prefab = "";
                    try { prefab = e.GetPrefabName() ?? ""; } catch { }
                    Vec3 at = e.GetGlobalFrame().origin;
                    int k = Array.FindIndex(SiegeClimb, p => (p.Name == name || p.Name == prefab) && p.At.Distance(at) < 0.6f);
                    if (k < 0) continue;
                    found[k] = true;
                    e.SetVisibilityExcludeParents(false);
                    e.SetPhysicsState(false, true);
                    hidden.Add(SiegeClimb[k].Name);
                }
                SotorLog.Info($"Town stealth: the cliff's siege ladders and platform hidden ({hidden.Count} of {SiegeClimb.Length}: "
                              + $"{string.Join(", ", hidden)}); TOR's civilian stair is the climb.");
                for (int k = 0; k < SiegeClimb.Length; k++)
                {
                    if (found[k]) continue;
                    Vec3 spot = SiegeClimb[k].At;
                    var near = entities.Where(e => e != null && e.GetGlobalFrame().origin.Distance(spot) < 1.5f)
                                       .Select(e => { string pf = ""; try { pf = e.GetPrefabName(); } catch { } return $"'{e.Name}'/{pf} {e.GetGlobalFrame().origin.Distance(spot):0.00} m"; });
                    SotorLog.Warn($"Town stealth: {SiegeClimb[k].Name} at ({spot.x:0.0}, {spot.y:0.0}, {spot.z:0.0}) not found; near it: {string.Join("; ", near)}.");
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Town stealth: the cliff's ladders were not hidden ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void PlaceWaysIn()
        {
            var made = new List<string>();
            foreach (var way in SotorKeepRoad.KeepDoors)
            {
                try
                {
                    SotorArenaExitDoor door = SotorArenaExitDoor.PlaceFacing(Mission.Scene, way.Name, way.StandAt, way.Toward, way.Width, way.Height,
                        "sotor_vp2_kr_door_enter", out string how);
                    if (door == null) continue;
                    string name = way.Name;
                    door.Open = false;
                    door.OnLeave = () => SotorNextFrame.Run(() => Arrive(name));
                    _waysIn.Add(door);
                    made.Add($"{name} ({how})");
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Town stealth: the door {way.Name} failed ({ex.GetType().Name}): {ex.Message}");
                }
            }
            SotorLog.Info($"Town stealth: {_waysIn.Count} of {SotorKeepRoad.KeepDoors.Length} ways into the keep to press E on: {string.Join("; ", made)}.");
        }

        private void OpenWaysIn()
        {
            foreach (SotorArenaExitDoor door in _waysIn) if (door != null) door.Open = true;
        }

        private void Arrive(string how)
        {
            if (Phase != Beat.Sneaking) return;
            Phase = Beat.Arrived;
            _rousedArrival = _hiveOn;
            foreach (SotorArenaExitDoor door in _waysIn) if (door != null) door.Open = false;
            SotorLog.Info($"Town stealth: you enter by {how}{(_hiveOn ? " with the hive behind you" : " unseen")} ({_timer:0} s).");
            Mission.EndMission();
        }

        private Vec3 Ground(Vec3 p)
        {
            Vec3 g = new WorldPosition(Mission.Scene, UIntPtr.Zero, p + new Vec3(0f, 0f, 0.6f), false).GetGroundVec3();
            return g.IsValid && Math.Abs(g.z - p.z) < 2f ? g : p;
        }

        private bool OnNavMesh(Vec3 p)
        {
            PathFaceRecord r = PathFaceRecord.NullFaceRecord;
            Mission.Scene.GetNavMeshFaceIndex(ref r, p, true);
            return r.IsValid();
        }

        private CharacterObject NextTroop()
        {
            for (int k = 0; k < GuardTroops.Length; k++)
            {
                CharacterObject c = MBObjectManager.Instance.GetObject<CharacterObject>(GuardTroops[_gi++ % GuardTroops.Length]);
                if (c != null) return c;
            }
            return null;
        }

        private void SpawnGuards()
        {
            int offNav = 0;
            foreach (var (points, pingPong, men) in Patrols)
            {
                var pts = points.Select(Ground).ToArray();
                offNav += pts.Count(p => !OnNavMesh(p));
                for (int m = 0; m < men; m++)
                {
                    int start = (m * pts.Length / Math.Max(1, men)) % pts.Length;
                    Spawn(pts[start], Toward(pts[start], pts[(start + 1) % pts.Length]), pts, pingPong, null);
                }
            }
            foreach (var (at, facing) in Sentries.Concat(Posts))
            {
                Vec3 p = Ground(at);
                if (!OnNavMesh(p)) offNav++;
                Spawn(p, facing, new[] { p }, false, facing);
            }

            var entities = new List<GameEntity>();
            Mission.Scene.GetEntities(ref entities);
            int posts = 0, hidden = 0, atDoor = 0, spaced = 0;
            var placed = new List<Vec3>(Sentries.Select(x => x.At));
            uint shown = Mission.Scene.GetUpgradeLevelMask();
            foreach (GameEntity e in entities)
            {
                if (posts >= MostPosts) break;
                if (!SotorTownMassacre.MarkerNames(e).Any(n => n == "sp_guard" || n.StartsWith("sp_guard_", StringComparison.Ordinal))) continue;
                if (!InTheseLevels(e, shown)) { hidden++; continue; }
                MatrixFrame g = e.GetGlobalFrame();
                if (!NearRoute(g.origin)) continue;
                if (placed.Any(q => q.Distance(g.origin) < PostSpacing)) { spaced++; continue; }
                bool nearDoor = g.origin.AsVec2.Distance(KeepDoor.AsVec2) < DoorRadius;
                if (nearDoor && atDoor >= DoorPostsMost) { spaced++; continue; }
                Vec3 p = Ground(g.origin);
                if (!OnNavMesh(p)) continue;
                Vec2 face = g.rotation.f.AsVec2;
                face = face.LengthSquared > 0.01f ? face.Normalized() : Vec2.Forward;
                Spawn(p, face, new[] { p }, false, face);
                placed.Add(g.origin);
                if (nearDoor) atDoor++;
                posts++;
            }
            SotorLog.Info($"Town stealth: the town's posts: {posts} placed, {atDoor} of them by the keep's door, {spaced} skipped to keep them apart.");
            SotorLog.Info($"Town stealth: {Patrols.Sum(x => x.Men)} on patrol, {Sentries.Length} sentries, {Posts.Length} standing posts off the route, "
                          + $"{posts} at the town's own posts near the route ({hidden} marker(s) of hidden levels skipped; levels mask {shown})"
                          + (offNav > 0 ? $"; {offNav} point(s) OFF the navmesh" : "") + ".");
        }

        private static bool InTheseLevels(GameEntity e, uint shown)
        {
            try
            {
                uint m = (uint)e.GetUpgradeLevelMaskCumulative();
                const uint LevelBits = 0xF, ModeBits = 0x30;
                if ((m & LevelBits) != 0 && (shown & LevelBits) != 0 && (m & shown & LevelBits) == 0) return false;
                if ((m & ModeBits) != 0 && (shown & ModeBits) != 0 && (m & shown & ModeBits) == 0) return false;
                return true;
            }
            catch { return true; }
        }

        private static bool NearRoute(Vec3 p)
        {
            for (int i = 0; i + 1 < Route.Length; i++)
            {
                Vec3 a = Route[i], b = Route[i + 1];
                Vec2 ab = b.AsVec2 - a.AsVec2;
                float t = ab.LengthSquared > 0.01f ? MathF.Clamp(Vec2.DotProduct(p.AsVec2 - a.AsVec2, ab) / ab.LengthSquared, 0f, 1f) : 0f;
                Vec3 q = a + (b - a) * t;
                if (q.AsVec2.Distance(p.AsVec2) < PostNearRoute && Math.Abs(q.z - p.z) < 3f) return true;
            }
            return false;
        }

        private static Vec2 Toward(Vec3 from, Vec3 to)
        {
            Vec2 d = to.AsVec2 - from.AsVec2;
            return d.LengthSquared > 0.01f ? d.Normalized() : Vec2.Forward;
        }

        private const string CrossbowId = "crossbow_e", BoltsId = "bolt_b";
        private static ItemObject _crossbow, _bolts;
        private int _spawned;

        private static Equipment WithCrossbow(CharacterObject troop)
        {
            try
            {
                if (_crossbow == null) _crossbow = MBObjectManager.Instance.GetObject<ItemObject>(CrossbowId);
                if (_bolts == null) _bolts = MBObjectManager.Instance.GetObject<ItemObject>(BoltsId);
                if (_crossbow == null || _bolts == null || troop?.RandomBattleEquipment == null) return null;
                Equipment kit = troop.RandomBattleEquipment.Clone(false);
                var free = new List<EquipmentIndex>();
                for (EquipmentIndex i = EquipmentIndex.WeaponItemBeginSlot; i < EquipmentIndex.NumAllWeaponSlots; i++)
                    if (kit[i].IsEmpty) free.Add(i);
                EquipmentIndex bow = free.Count > 0 ? free[0] : EquipmentIndex.Weapon2;
                EquipmentIndex quiver = free.Count > 1 ? free[1] : (bow == EquipmentIndex.Weapon3 ? EquipmentIndex.Weapon2 : EquipmentIndex.Weapon3);
                kit[bow] = new EquipmentElement(_crossbow);
                kit[quiver] = new EquipmentElement(_bolts);
                return kit;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Town stealth: no crossbow kit for {troop?.StringId} ({ex.GetType().Name}): {ex.Message}");
                return null;
            }
        }

        private int _handMade;

        private Agent Spawn(Vec3 at, Vec2 face, Vec3[] route, bool pingPong, Vec2? sentryFacing, CharacterObject who = null)
        {
            CharacterObject troop = who ?? NextTroop();
            if (troop == null) return null;
            Equipment kit = _spawned++ % 3 == 2 ? WithCrossbow(troop) : null;
            Vec3 pos = at + new Vec3(0f, 0f, 0.3f);
            try { pos = new Vec3(at.x, at.y, Mission.Scene.GetGroundHeightAtPosition(at + new Vec3(0f, 0f, 0.5f), (BodyFlags)544321929)); } catch { }

            MissionAgentHandler handler = Mission.GetMissionBehavior<MissionAgentHandler>();
            string why = handler == null ? "no MissionAgentHandler in the mission" : Mission.PlayerEnemyTeam == null ? "PlayerEnemyTeam is NULL"
                       : Mission.PlayerEnemyTeam != _town ? $"PlayerEnemyTeam is team {Mission.PlayerEnemyTeam.TeamIndex}, not the town's {_town?.TeamIndex}" : null;
            if (why == null)
            {
                try
                {
                    AgentData nd = new AgentData(new SimpleAgentOrigin(troop)).NoHorses(true);
                    if (kit != null) nd = nd.Equipment(kit);
                    string gset = ActionSetCode.GenerateActionSetNameWithSuffix(nd.AgentMonster, nd.AgentIsFemale, "_guard");
                    Vec3[] r = route; bool pp = pingPong; Vec2? sf = sentryFacing;
                    var nlc = new TaleWorlds.CampaignSystem.Settlements.Locations.LocationCharacter(nd, ag =>
                    {
                        AgentNavigator n = ((Agent)ag).GetComponent<CampaignAgentComponent>()?.AgentNavigator;
                        if (n == null) return;
                        n.AddBehaviorGroup<DailyBehaviorGroup>();
                        n.AddBehaviorGroup<InterruptingBehaviorGroup>();
                        AlarmedBehaviorGroup al = n.AddBehaviorGroup<AlarmedBehaviorGroup>();
                        al.AddBehavior<CautiousBehavior>();
                        al.AddBehavior<FightBehavior>();
                        n.GetBehaviorGroup<DailyBehaviorGroup>().AddBehavior<SotorRouteBehavior>().SetRoute(r, pp, sf);
                    }, "", true, TaleWorlds.CampaignSystem.Settlements.Locations.LocationCharacter.CharacterRelations.Enemy, gset, false, false, null, false, false, true, null, false);
                    Vec2 f = face.LengthSquared > 0.01f ? face.Normalized() : Vec2.Forward;
                    Mat3 rot = Mat3.Identity;
                    rot.f = new Vec3(f.x, f.y, 0f);
                    rot.OrthonormalizeAccordingToForwardAndKeepUpAsZAxis();
                    Agent na = handler.SpawnWanderingAgentWithInitialFrame(nlc, new MatrixFrame(rot, at), default(WeakGameEntity), true, false);
                    if (na != null)
                    {
                        na.SetAgentFlags(na.GetAgentFlags() | (AgentFlag)0x10000);
                        _guards.Add(na);
                        return na;
                    }
                    why = "native's spawner returned null";
                }
                catch (Exception ex)
                {
                    why = $"native's spawner threw {ex.GetType().Name}: {ex.Message}";
                }
            }

            if (_handMade++ == 0) SotorLog.Warn($"Town stealth: a guard made by hand, not by native's spawner ({why}).");
            AgentData ad = new AgentData(new SimpleAgentOrigin(troop)).NoHorses(true);
            if (kit != null) ad = ad.Equipment(kit);
            string set = ActionSetCode.GenerateActionSetNameWithSuffix(ad.AgentMonster, ad.AgentIsFemale, "_guard");
            var lc = new TaleWorlds.CampaignSystem.Settlements.Locations.LocationCharacter(ad, x => { }, "", true, TaleWorlds.CampaignSystem.Settlements.Locations.LocationCharacter.CharacterRelations.Enemy, set, false, false, null, false, false, true, null, false);
            AgentBuildData data = new AgentBuildData(lc.AgentData).Team(_town).InitialPosition(pos).InitialDirection(face).CivilianEquipment(false).NoHorses(true);
            Agent a = Mission.SpawnAgent(data);
            if (a == null) return null;
            try
            {
                AgentNavigator nav = a.GetComponent<CampaignAgentComponent>().CreateAgentNavigator(lc);
                nav.AddBehaviorGroup<DailyBehaviorGroup>();
                nav.AddBehaviorGroup<InterruptingBehaviorGroup>();
                nav.AddBehaviorGroup<AlarmedBehaviorGroup>();
                AlarmedBehaviorGroup alarmed = nav.GetBehaviorGroup<AlarmedBehaviorGroup>();
                alarmed.AddBehavior<CautiousBehavior>();
                alarmed.AddBehavior<FightBehavior>();
                nav.GetBehaviorGroup<DailyBehaviorGroup>().AddBehavior<SotorRouteBehavior>().SetRoute(route, pingPong, sentryFacing);
                MBActionSet gs = MBGlobals.GetActionSet(ActionSetCode.GenerateActionSetNameWithSuffix(a.Monster, a.IsFemale, "_guard"));
                AnimationSystemData anim = a.Monster.FillAnimationSystemData(gs, troop.GetStepSize(), false);
                a.SetActionSet(ref anim);
                a.SetAgentFlags(a.GetAgentFlags() | (AgentFlag)0x10000);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Town stealth: a guard's watch failed ({ex.GetType().Name}): {ex.Message}");
            }
            _guards.Add(a);
            return a;
        }

        private static bool Talking => Campaign.Current?.ConversationManager?.IsConversationInProgress == true;

        public override void OnMissionTick(float dt)
        {
            base.OnMissionTick(dt);
            try
            {
                _timer += dt;
                _batsExit?.Tick(dt);
                switch (Phase)
                {
                    case Beat.Briefing:
                        if (!_briefed)
                        {
                            if (_timer < 1.2f) return;
                            _briefed = true;
                            if (_countess != null && _countess.IsActive())
                            {
                                var talk = Mission.GetMissionBehavior<MissionConversationLogic>();
                                if (talk != null) Uninteractable(talk).Remove(_countess);
                                talk?.StartConversation(_countess, false);
                            }
                            return;
                        }
                        if (Talking) return;

                        if (_countess != null && _countess.IsActive())
                        {
                            _batsExit = new SotorBatsExit(Mission, _countess, "Town stealth");
                            _batsExit.Burst();
                            _batsExit.FlyTo(CountessAway, 18f);
                        }
                        _countess = null;
                        if (_rules != null) _rules.Hushed = false;
                        Phase = Beat.Sneaking;
                        OpenWaysIn();
                        _timer = 0f;
                        return;
                    case Beat.Sneaking:
                        if (_player == null || !_player.IsActive()) return;
                        if (!_routeRechecked && _timer >= 2f) { _routeRechecked = true; OpenTheRoute(); }
                        TickHive();

                        return;
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Town stealth: tick failed harmlessly ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
        {
            base.OnAgentRemoved(affectedAgent, affectorAgent, agentState, blow);
            if (affectedAgent != null && affectedAgent == _player && (Phase == Beat.Sneaking || Phase == Beat.Briefing))
            {
                Phase = Beat.Failed;
                Caught("the player fell");
            }
        }

        private bool _caught;

        private void Caught(string why)
        {
            if (_caught) return;
            _caught = true;
            SotorBloodPathFlow.Slain("sotor_vp2_die_stealth", () => CampaignBehaviors.SotorMentorHeroes.Elder(false), "the night over the rooftops failed: " + why);
            SotorLog.Info($"Town stealth: {why}; the Path of Blood ends with you.");
        }

        public override void OnObjectUsed(Agent userAgent, UsableMissionObject usedObject)
        {
            base.OnObjectUsed(userAgent, usedObject);
            if (userAgent == null || !userAgent.IsMainAgent || Phase != Beat.Sneaking) return;
            if (usedObject is PassageUsePoint && userAgent.Position.Distance(KeepDoor) < 6f) Arrive("the keep's own passage");
        }
    }

    public class SotorRouteBehavior : AgentBehavior
    {
        private const float PatrolSpeed = 1.05f, PauseMin = 2.5f, PauseMax = 6f;
        private Vec3[] _points;
        private bool _pingPong;
        private Vec2? _sentryFacing;
        private int _i, _dir = 1;
        private float _waitUntil = -1f;
        private bool _arrived;

        public SotorRouteBehavior(AgentBehaviorGroup behaviorGroup) : base(behaviorGroup)
        {
        }

        public void SetRoute(Vec3[] points, bool pingPong, Vec2? sentryFacing)
        {
            _points = points;
            _pingPong = pingPong;
            _sentryFacing = sentryFacing;
        }

        protected override void OnActivate()
        {
            if (_points == null || _points.Length == 0) return;
            OwnerAgent.SetMaximumSpeedLimit(PatrolSpeed, false);
            float best = float.MaxValue;
            for (int k = 0; k < _points.Length; k++)
            {
                float d = _points[k].DistanceSquared(OwnerAgent.Position);
                if (d < best) { best = d; _i = k; }
            }
            _waitUntil = -1f;
            _arrived = false;
            Go(true);
        }

        protected override void OnDeactivate()
        {
            _waitUntil = -1f;
            try { Navigator.ClearTarget(); } catch { }
            OwnerAgent.SetMaximumSpeedLimit(-1f, false);
        }

        public override void Tick(float dt, bool isSimulation)
        {
            if (_points == null || _points.Length == 0) return;
            if (_waitUntil >= 0f)
            {
                if (Mission.CurrentTime < _waitUntil) return;
                _waitUntil = -1f;
                Step();
                Go(false);
                return;
            }
            if (!Navigator.IsTargetReached()) return;
            if (_points.Length == 1)
            {
                if (_arrived) return;
                _arrived = true;
                Face(_points[0], _sentryFacing ?? OwnerAgent.LookDirection.AsVec2);
                return;
            }

            Vec3 here = _points[_i];
            Vec3 from = _points[Prev()];
            Vec2 look = here.AsVec2 - from.AsVec2;
            Face(here, look.LengthSquared > 0.01f ? look.Normalized() : OwnerAgent.LookDirection.AsVec2);
            _waitUntil = Mission.CurrentTime + MBRandom.RandomFloatRanged(PauseMin, PauseMax);
        }

        private int Prev()
        {
            if (_pingPong) return Math.Max(0, Math.Min(_points.Length - 1, _i - _dir));
            return (_i - 1 + _points.Length) % _points.Length;
        }

        private void Step()
        {
            if (_pingPong)
            {
                if (_i + _dir >= _points.Length || _i + _dir < 0) _dir = -_dir;
                _i += _dir;
            }
            else _i = (_i + 1) % _points.Length;
        }

        private void Go(bool correctRotation)
        {
            Vec3 p = _points[_i];
            Vec2 d = p.AsVec2 - OwnerAgent.Position.AsVec2;
            float rot = new Vec3(d.x, d.y, 0f).RotationX;
            Navigator.SetTargetFrame(Target(p), rot, 1f, correctRotation ? 0.8f : -10f, Flags);
        }

        private void Face(Vec3 at, Vec2 facing)
        {
            float rot = new Vec3(facing.x, facing.y, 0f).RotationX;
            Navigator.SetTargetFrame(Target(at), rot, 1.5f, 0.8f, Flags);
        }

        private WorldPosition Target(Vec3 p) => new WorldPosition(Mission.Scene, p);
        private static Agent.AIScriptedFrameFlags Flags => Agent.AIScriptedFrameFlags.None;

        public override float GetAvailability(bool isSimulation)
        {
            if (!OwnerAgent.IsAlarmed() && !OwnerAgent.IsPatrollingCautious()) return 0.5f;
            return 0f;
        }

        public override string GetDebugInfo() => "SOTOR route";
    }
}
