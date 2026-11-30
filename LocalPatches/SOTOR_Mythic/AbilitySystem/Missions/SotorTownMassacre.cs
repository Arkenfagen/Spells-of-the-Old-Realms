using System;
using System.Collections.Generic;
using System.Linq;
using SandBox.Conversation.MissionLogics;
using SandBox.Missions.MissionLogics;
using SOTOR.CampaignBehaviors;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.AgentOrigins;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.Source.Missions;
using TaleWorlds.MountAndBlade.Source.Missions.Handlers;
using TaleWorlds.ObjectSystem;

namespace SOTOR.AbilitySystem.Missions
{

    public class SotorTownMassacre : MissionLogic
    {
        private const string Levels = "level_3 civilian";
        internal const string MissionName = "SotorTownMassacre";
        internal static SotorTownMassacre Current;

        private static readonly Vec3 Market = new Vec3(868.6f, 521.0f, 8.0f);
        private const int MostTownsfolk = 160, MostGuards = 60, Kindred = 40;
        private const float PanicReach = 14f, BarkGap = 7f;

        private static readonly (string Id, int Count)[] KindredMix =
        {
            ("sotor_blood_dragon", 10), ("sotor_blood_dragon_knight", 6), ("sotor_vampire_bloodsworn", 12), ("sotor_vampire_spawn", 12),
        };
        internal static readonly string[] CivilianSpots =
        {
            "sp_npc", "sp_customer", "sp_merchant", "sp_shop_seller", "sp_alley", "sp_notables_parent", "sp_armorer", "sp_weaponsmith",
        };

        internal enum Beat { None, Slaughter, Done, Talking, Leaving }
        internal Beat Phase { get; private set; } = Beat.None;
        internal static Beat CurrentBeat => Current?.Phase ?? Beat.None;

        private Agent _player, _elder, _rowan;
        private Team _ours, _town;
        private readonly HashSet<Agent> _townsfolk = new HashSet<Agent>();
        private readonly HashSet<Agent> _guards = new HashSet<Agent>();
        private readonly Dictionary<Agent, float> _fled = new Dictionary<Agent, float>();
        private int _kills, _quota;
        private float _tick, _lastBark = -99f, _timer;
        private SotorElderFury _elderFury;
        private CultureObject _culture;

        internal static Agent ElderAgent => Current?._elder;
        internal static Agent RowanAgent => Current?._rowan;

        private static string _scene = FallbackTown, _levels = Levels;
        private Vec3 _market = Market;

        private const string FallbackTown = "vlandia_town_a";

        public static Mission Open()
        {
            CampaignBehaviors.SotorMentorHeroes.Elder();
            _scene = FallbackTown;
            try { _levels = Campaign.Current.Models.LocationModel.GetCivilianUpgradeLevelTag(3); }
            catch { _levels = Levels; }
            try
            {
                Settlement seat = Seat() ?? SotorRedWedding.Seat;
                var center = seat?.LocationComplex?.GetLocationWithId("center");
                if (seat != null && seat.IsTown && center != null)
                {
                    int wall = seat.Town?.GetWallLevel() ?? 1;
                    string s = center.GetSceneName(wall);
                    if (!string.IsNullOrEmpty(s))
                    {
                        _scene = s;
                        _levels = Campaign.Current.Models.LocationModel.GetCivilianUpgradeLevelTag(wall);
                    }
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Town massacre: the seat's own streets could not be found ({ex.GetType().Name}): {ex.Message}; a Vlandian town instead.");
            }
            var rec = SandBox.SandBoxMissions.CreateSandBoxMissionInitializerRecord(_scene, _levels, false, DecalAtlasGroup.All);
            Midnight(ref rec, _scene);
            SotorLog.Info($"Town massacre: opening {_scene} ({_levels}){(_scene == FallbackTown ? ", a Vlandian town (no seat to bleed)" : ", the seat's own streets")}.");
            return MissionState.OpenNew(MissionName, rec, mission => new List<MissionBehavior>
            {
                new SotorNoTab(),
                new MissionOptionsComponent(),
                new CampaignMissionComponent(),
                new MissionBasicTeamLogic(),
                new BasicLeaveMissionLogic(),
                new MissionAgentLookHandler(),
                new MissionFacialAnimationHandler(),
                new HeroSkillHandler(),
                new MissionConversationLogic(),
                new AgentHumanAILogic(),

                new TaleWorlds.MountAndBlade.Missions.MissionLogics.MissionObjectiveLogic(),
                new SotorTownMassacre(),
            }.ToArray(), true, true);
        }

        public SotorTownMassacre()
        {
            Current = this;
        }

        private const float MoonAltitude = 52f, MoonAngle = 20f, MoonBrightness = 1.0f, MoonSize = 0.2f;
        private static readonly Vec3 MoonColor = new Vec3(0.32f, 0.40f, 0.62f);
        private static readonly string[] NativeSkies = { "aserai", "battania", "empire", "khuzait", "sturgia", "vlandia" };

        private static void Midnight(ref MissionInitializerRecord rec, string scene)
        {
            try
            {
                if (!rec.PlayingInCampaignMode) return;
                AtmosphereInfo a = rec.AtmosphereOnCampaign;

                float n = MoonAltitude / 180f * 2f;
                n = n > 1f ? 2f - n : n;
                n = (float)Math.Sqrt(n);
                float n3 = MBMath.ClampFloat(n * (1f - MoonAngle / 90f), 0f, 1f);
                float env = MBMath.ClampFloat(Math.Min((float)Math.Sin(n3 * n3) * 2f, 1f), 0f, 1f) * 0.999f + 0.001f;
                const float moonMod = 0.001f;
                float x = (env - 0.001f) / 0.999f;
                a.SunInfo.Altitude = MoonAltitude;
                a.SunInfo.Angle = MoonAngle;
                a.SunInfo.Color = MoonColor;
                a.SunInfo.Brightness = MoonBrightness;
                a.SunInfo.MaxBrightness = 35f;
                a.SunInfo.Size = MoonSize;
                a.SunInfo.RayStrength = 0.01f;
                a.RainInfo.Density = 0f;
                a.SnowInfo.Density = 0f;
                a.AmbientInfo.EnvironmentMultiplier = 0.001f;
                a.AmbientInfo.AmbientColor = new Vec3(0.15f + moonMod / 3f, 0.3f + moonMod / 2f, 0.5f + moonMod / 1.5f);
                a.AmbientInfo.MieScatterStrength = (1f + (1f - env)) * 10f;
                a.AmbientInfo.RayleighConstant = Math.Min(Math.Max(1f - (float)Math.Sin(Math.Pow(x, 0.45) * Math.PI / 2.0) + (0.14f + x * 2f), 0.65f), 0.99f);
                a.SkyInfo.Brightness = 0.055f;
                a.FogInfo.Density = Math.Min(0.5f * (1f - env), 10f);
                a.FogInfo.Color = Vec3.Vec3Max(new Vec3(1f - moonMod * 10f, 0.75f + moonMod * 1.5f, 0.65f + moonMod * 2f), new Vec3(0.55f, 0.59f, 0.6f));
                a.FogInfo.Falloff = 1.48f;
                a.TimeInfo.TimeOfDay = 0f;
                a.TimeInfo.NightTimeFactor = 1f;
                a.TimeInfo.WinterTimeFactor = 0f;
                a.TimeInfo.Season = (int)CampaignTime.Seasons.Summer;
                a.PostProInfo.MinExposure = -2f;
                a.PostProInfo.MaxExposure = MBMath.Lerp(2f, 0f, moonMod);
                a.PostProInfo.BrightpassThreshold = MBMath.Lerp(0.7f, 0.9f, moonMod);
                a.PostProInfo.MiddleGray = 0.1f;

                string prefix = (scene ?? "").Split('_')[0];
                a.InterpolatedAtmosphereName = NativeSkies.Contains(prefix) ? "semicloudy_" + prefix : "semicloudy_field_battle";
                rec.AtmosphereOnCampaign = a;
                SotorLog.Info($"Town massacre: midnight, a clear summer sky ({a.InterpolatedAtmosphereName}), the moon at {MoonAltitude:0} degrees, brightness {MoonBrightness:0.0}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Town massacre: midnight could not be set ({ex.GetType().Name}): {ex.Message}");
            }
        }

        protected override void OnEndMission()
        {
            base.OnEndMission();
            try { Mission.CanAgentRout_AdditionalCondition -= NeverRoutsHere; } catch { }
            try { if (_sack != null) { _sack.Stop(); _sack.Release(); } } catch { }
            _sack = null;
            try { if (_bells != null) { _bells.Stop(); _bells.Release(); } } catch { }
            _bells = null;
            if (Current == this) Current = null;
        }

        private const string SackSound = "event:/map/ambient/node/settlements/2d/village_raided";
        private SoundEvent _sack;

        private void StartSackSound()
        {
            try
            {
                int id = SoundEvent.GetEventIdFromString(SackSound);
                if (id < 0)
                {
                    SotorLog.Warn($"Town massacre: the sound {SackSound} is not registered; no sacked-town background.");
                    return;
                }
                _sack = SoundEvent.CreateEvent(id, Mission.Scene);
                _sack.Play();
                SotorLog.Info("Town massacre: the sacked town's background plays (native's raided-village ambience).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Town massacre: the sacked town's background failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public override void AfterStart()
        {
            base.AfterStart();
            try
            {
                _market = SquareOfTown();

                Mission.SetMissionMode(MissionMode.Battle, true);
                Mission.IsFriendlyMission = false;
                Mission.IsInventoryAccessible = false;
                Mission.CanAgentRout_AdditionalCondition += NeverRoutsHere;
                _culture = SeatCulture();
                uint c1 = Hero.MainHero?.MapFaction?.Color ?? uint.MaxValue, c2 = Hero.MainHero?.MapFaction?.Color2 ?? uint.MaxValue;
                _ours = Mission.Teams.Add(BattleSideEnum.Attacker, c1, c2);
                Mission.PlayerTeam = _ours;
                _town = Mission.Teams.Add(BattleSideEnum.Defender, _culture?.Color ?? 0xFF808080u, _culture?.Color2 ?? 0xFF404040u);
                SpawnOurs();
                SpawnTown();
                StartBand();
                StartSackSound();
                StartBells();
                _quota = Quota;
                Phase = Beat.Slaughter;
                _topUpAt = Mission.CurrentTime + TopUpGap;
                _nextCry = Mission.CurrentTime + 2f;

                Agent g = _guards.FirstOrDefault(a => a != null && a.IsActive());
                if (g != null) Bark(g, MBRandom.RandomInt(2) == 0 ? "sotor_vp_s11_the_elders_way_7" : "sotor_vp_s11_the_elders_way_8", true);

                Tally();

                try { SoundEvent.PlaySound2D("event:/alerts/horns/attack"); } catch { }
                SotorLog.Info($"Town massacre: {_townsfolk.Count} townsfolk and {_guards.Count} guards ({_culture?.StringId ?? "no culture"}), "
                              + $"yours: the Elder {(_elder != null ? "in" : "MISSING")}, Rowan {(_rowan != null ? "in" : "out")}, {_kindred.Count} kindred, {_ours.ActiveAgents.Count} in all; "
                              + $"quota {_quota} by your own hand.");
            }
            catch (Exception ex)
            {
                SotorLog.Error($"Town massacre: failed to start ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private Vec3 SquareOfTown()
        {
            try
            {
                foreach (string tag in new[] { "spawnpoint_player", "sp_player" })
                {
                    GameEntity e = Mission.Scene.FindEntityWithTag(tag);
                    if (e != null) return e.GlobalPosition;
                }
                var all = new List<GameEntity>();
                Mission.Scene.GetEntities(ref all);
                var spots = all.Where(e => e != null && MarkerNames(e).Any(n => n.StartsWith("sp_npc", StringComparison.Ordinal))).Select(e => e.GlobalPosition).ToList();
                if (spots.Count > 0)
                {
                    Vec3 mid = spots.Aggregate(Vec3.Zero, (a, b) => a + b) * (1f / spots.Count);
                    return spots.OrderBy(p => p.DistanceSquared(mid)).First();
                }
            }
            catch { }
            return Market;
        }

        private static CultureObject SeatCulture()
        {
            Settlement seat = Seat();
            CultureObject c = seat?.Culture ?? Hero.MainHero?.MapFaction?.Culture;
            if (c == null || c.MeleeMilitiaTroop == null || c.Townsman == null)
                c = MBObjectManager.Instance.GetObject<CultureObject>("empire") ?? c;
            return c;
        }

        internal static Settlement Seat()
        {
            int i = SotorBloodPath.Get(SotorBloodPath.KWeddingSeat) - 1;
            var all = Settlement.All;
            return i >= 0 && all != null && i < all.Count ? all[i] : null;
        }

        private bool NeverRoutsHere(Agent agent) => false;

        internal static void FleeFrom(Mission mission, Agent a, Vec3 from, float dist)
        {
            if (a == null || !a.IsActive()) return;
            try
            {
                Vec2 away = a.Position.AsVec2 - from.AsVec2;
                away = away.LengthSquared > 0.01f ? away.Normalized() : new Vec2(MBRandom.RandomFloat - 0.5f, MBRandom.RandomFloat - 0.5f).Normalized();
                float[] turns = { 0f, 0.6f, -0.6f, 1.2f, -1.2f, 2.0f, -2.0f };
                foreach (float t in turns)
                {
                    Vec2 d = away;
                    d.RotateCCW(t);
                    Vec3 probe = a.Position + new Vec3(d.x * dist, d.y * dist, 1f);
                    Vec3 g = new WorldPosition(mission.Scene, UIntPtr.Zero, probe, false).GetGroundVec3();
                    if (!g.IsValid || Math.Abs(g.z - a.Position.z) > 6f) continue;
                    PathFaceRecord r = PathFaceRecord.NullFaceRecord;
                    mission.Scene.GetNavMeshFaceIndex(ref r, g, true);
                    if (!r.IsValid()) continue;
                    var pos = new WorldPosition(mission.Scene, UIntPtr.Zero, g, false);
                    a.SetScriptedPosition(ref pos, false, Agent.AIScriptedFrameFlags.NoAttack);
                    return;
                }
            }
            catch { }
        }

        private Agent Spawn(CharacterObject who, Vec3 at, Vec2 face, Team team, bool civilian, Formation formation = null)
        {
            if (who == null) return null;
            var build = new AgentBuildData(new SimpleAgentOrigin(who))
                .Team(team)
                .InitialPosition(at + new Vec3(0f, 0f, 0.3f))
                .InitialDirection(face.LengthSquared > 0.01f ? face.Normalized() : Vec2.Forward)
                .NoHorses(true)
                .CivilianEquipment(civilian)
                .Controller(AgentControllerType.AI);
            if (formation != null) build.Formation(formation);
            Agent a = Mission.SpawnAgent(build);
            a?.FadeIn();
            return a;
        }

        private void SpawnOurs()
        {
            _player = Mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(CharacterObject.PlayerCharacter))
                .Team(_ours).InitialPosition(_market + new Vec3(0f, 0f, 0.3f)).InitialDirection(Vec2.Forward)
                .NoHorses(true).CivilianEquipment(false).Controller(AgentControllerType.Player));
            _player.FadeIn();
            Formation f = _ours.GetFormation(FormationClass.Infantry);
            _player.Formation = f;
            var spots = SpotsNear(_market, Kindred + 12);
            int s = 0;
            Vec3 Next() => s < spots.Count ? spots[s++] : _market;
            CharacterObject elder = SotorGravemootPreview.Character(CampaignBehaviors.SotorMentorDialogs.VampireId);
            _elder = Spawn(elder, Next(), Vec2.Forward, _ours, false, f);
            if (_elder != null)
            {
                _elder.Health = _elder.HealthLimit;
                _elderFury = SotorElderFury.Empower(_elder, "the massacre");
            }
            if (SotorBloodKeep.RowanJoined && SotorBloodKeep.RowanHero?.CharacterObject != null)
            {
                SotorVampireHouse.FullHealth(SotorBloodKeep.RowanHero);
                _rowan = Spawn(SotorBloodKeep.RowanHero.CharacterObject, Next(), Vec2.Forward, _ours, false, f);
            }

            foreach (var e in MobileParty.MainParty?.MemberRoster?.GetTroopRoster() ?? new List<TaleWorlds.CampaignSystem.Roster.TroopRosterElement>())
            {
                CharacterObject c = e.Character;
                if (c == null || !c.IsHero || c.IsPlayerCharacter || c.HeroObject == null || c.HeroObject.IsWounded) continue;
                if (SotorBloodKeep.RowanHero != null && c.HeroObject == SotorBloodKeep.RowanHero) continue;
                Spawn(c, Next(), Vec2.Forward, _ours, false, f);
            }

            f.SetMovementOrder(MovementOrder.MovementOrderCharge);
            foreach (Agent a in _ours.ActiveAgents) try { a.SetWatchState(Agent.WatchState.Alarmed); } catch { }
        }

        private const int Quota = 400;
        private const float TopUpGap = 2f, CivReach = 14f, NewAway = 18f, CryGap = 15f;
        private int CivCap => _castle ? 110 : 190;
        private int GuardCap => _castle ? 30 : 50;
        private int KindredCap => _castle ? 15 : 26;
        private bool _castle;
        private readonly List<Vec3> _civSpots = new List<Vec3>();
        private readonly List<(Vec3 at, Vec2 face)> _posts = new List<(Vec3, Vec2)>();
        private readonly HashSet<Agent> _kindred = new HashSet<Agent>();
        private int _playerKills;
        private float _topUpAt, _nextCry;

        internal static string CountText
        {
            get
            {
                var m = Current;
                if (m == null || m.Phase != Beat.Slaughter) return null;
                TextObject t = SotorText.GetObject("sotor_vp2_massacre_count");
                t.SetTextVariable("KILLS", m._playerKills);
                t.SetTextVariable("QUOTA", Quota);
                return t.ToString();
            }
        }

        private void SpawnTown()
        {
            var entities = new List<GameEntity>();
            Mission.Scene.GetEntities(ref entities);
            foreach (GameEntity e in entities)
            {
                string[] names = MarkerNames(e);
                if (names.Length == 0) continue;
                MatrixFrame g = e.GetGlobalFrame();
                if (names.Any(n => n == "sp_guard" || n.StartsWith("sp_guard_", StringComparison.Ordinal) || n == "sp_prison_guard"))
                    _posts.Add((g.origin, g.rotation.f.AsVec2));
                else if (names.Any(n => CivilianSpots.Any(p => n.StartsWith(p, StringComparison.Ordinal))))
                    _civSpots.Add(Ground(g.origin));
            }

            if (_posts.Count < 12) foreach (Vec3 c in _civSpots.Take(40)) _posts.Add((c, RandomFace()));
            _castle = Seat()?.IsCastle == true;
            TopUp(true);
            SotorLog.Info($"Town massacre: {_civSpots.Count} townsfolk spots and {_posts.Count} guard posts across the town; caps {CivCap} townsfolk, "
                          + $"{GuardCap} garrison, {KindredCap} kindred.");
        }

        private void TopUp(bool start)
        {
            Vec3 you = _player != null && _player.IsActive() ? _player.Position : _market;
            CharacterObject man = _culture?.Townsman, woman = _culture?.Townswoman;
            CharacterObject[] garrison = new[] { _culture?.MeleeMilitiaTroop, _culture?.RangedMilitiaTroop, _culture?.MeleeEliteMilitiaTroop, _culture?.RangedEliteMilitiaTroop }
                .Where(c => c != null).ToArray();
            int civMore = start ? CivCap : 8, guardMore = start ? GuardCap : 4, kinMore = start ? KindredCap : 2;
            int tries = 0;
            while (_townsfolk.Count < CivCap && civMore > 0 && _civSpots.Count > 0 && tries++ < 400)
            {
                Vec3 at = _civSpots[MBRandom.RandomInt(_civSpots.Count)];
                if (!start && at.Distance(you) < NewAway) continue;
                CharacterObject who = (MBRandom.RandomInt(2) == 0 ? man : woman) ?? man ?? woman;
                Agent a = Spawn(who, at + new Vec3(MBRandom.RandomFloat - 0.5f, MBRandom.RandomFloat - 0.5f, 0f), RandomFace(), _town, true);
                if (a == null) continue;
                try { a.SetAgentFlags(a.GetAgentFlags() & ~AgentFlag.CanAttack); } catch { }
                a.SetWatchState(Agent.WatchState.Patrolling);
                SotorPanicBehavior p = SotorPanicBehavior.On(a);
                if (p != null)
                {
                    p.Killer = KillerNear;
                    p.Reach = CivReach;
                    p.WanderPoints = _civSpots.Where(s => s.Distance(at) < 25f).ToArray();
                }
                _townsfolk.Add(a);
                civMore--;
            }
            Formation gf = _town.GetFormation(FormationClass.Infantry);
            Formation kf = _ours.GetFormation(FormationClass.Infantry);
            tries = 0;

            while (_guards.Count < GuardCap && guardMore > 0 && garrison.Length > 0 && (_civSpots.Count > 0 || _posts.Count > 0) && tries++ < 200)
            {
                var (at, face) = _civSpots.Count > 0
                    ? (_civSpots[MBRandom.RandomInt(_civSpots.Count)] + new Vec3(MBRandom.RandomFloat * 2f - 1f, MBRandom.RandomFloat * 2f - 1f, 0f), RandomFace())
                    : _posts[MBRandom.RandomInt(_posts.Count)];
                if (!start && at.Distance(you) < NewAway) continue;
                Agent a = Spawn(garrison[MBRandom.RandomInt(garrison.Length)], Ground(at), face, _town, false, gf);
                if (a == null) continue;
                a.SetWatchState(Agent.WatchState.Alarmed);
                _guards.Add(a);
                guardMore--;
            }
            tries = 0;
            while (_kindred.Count < KindredCap && kinMore > 0 && _posts.Count > 0 && tries++ < 100)
            {
                var (at, face) = _posts[MBRandom.RandomInt(_posts.Count)];
                if (!start && at.Distance(you) < NewAway) continue;
                var (id, _) = KindredMix[MBRandom.RandomInt(KindredMix.Length)];
                CharacterObject troop = MBObjectManager.Instance.GetObject<CharacterObject>(id);
                Agent a = Spawn(troop, Ground(at), face, _ours, false, kf);
                if (a == null) continue;
                a.SetWatchState(Agent.WatchState.Alarmed);
                _kindred.Add(a);
                kinMore--;
            }
            gf?.SetMovementOrder(MovementOrder.MovementOrderCharge);
            kf?.SetMovementOrder(MovementOrder.MovementOrderCharge);
        }

        private readonly MBList<Agent> _killerBuf = new MBList<Agent>();

        private Agent KillerNear(Vec3 at, float reach)
        {
            if (Phase != Beat.Slaughter) return null;
            _killerBuf.Clear();
            Agent best = null;
            float bd = float.MaxValue;
            foreach (Agent o in Mission.GetNearbyAgents(at.AsVec2, reach, _killerBuf))
            {
                if (o == null || !o.IsActive() || !o.IsHuman || o.Team != _ours) continue;
                float d = o.Position.DistanceSquared(at);
                if (d < bd) { bd = d; best = o; }
            }
            return best;
        }

        private const float BandMinHeard = 20f, BandMaxHeard = 130f;

        private const float DoorReach = 30f;
        private SotorServantBand _band;

        private void StartBand()
        {
            Vec2 face = Vec2.Forward;
            Vec3? spot = null;
            foreach (float back in new[] { 4f, 3f, 5.5f, 2f })
            {
                Vec3 p = Ground(_market - new Vec3(face.x * back, face.y * back, 0f));
                PathFaceRecord r = PathFaceRecord.NullFaceRecord;
                Mission.Scene.GetNavMeshFaceIndex(ref r, p, true);
                if (!r.IsValid() || Math.Abs(p.z - _market.z) > 2f) continue;
                spot = p;
                break;
            }
            if (spot != null && DoorSpot(spot.Value, out Vec3 byDoor, out Vec2 doorFace, out string door))
            {
                SotorLog.Info($"Town massacre: the band by {door}, {byDoor.Distance(spot.Value):0.0} m from where they stood.");
                spot = byDoor;
                face = doorFace;
            }
            if (spot == null) { SotorLog.Warn("Town massacre: no spot behind you for the band; no band."); return; }
            _band = SotorServantBand.Start(Mission, spot.Value, face, SotorServantBand.Feast, "Town massacre");
            if (_band == null) return;
            _band.MinHeard = BandMinHeard;
            _band.MaxHeard = BandMaxHeard;
            _band.FollowEar = false;
        }

        private bool DoorSpot(Vec3 near, out Vec3 at, out Vec2 face, out string what)
        {
            at = near;
            face = Vec2.Forward;
            what = null;
            try
            {
                Vec3 door = Vec3.Invalid;
                float best = DoorReach * DoorReach;
                foreach (MissionObject o in Mission.MissionObjects)
                {
                    if (!(o is CastleGate) && !(o is SandBox.Objects.PassageUsePoint)) continue;
                    if (o.GameEntity == null) continue;
                    Vec3 p = o.GameEntity.GlobalPosition;
                    if (Math.Abs(p.z - near.z) > 3f) continue;
                    float d = p.DistanceSquared(near);
                    if (d >= best) continue;
                    best = d;
                    door = p;
                    what = o is CastleGate ? "the gate" : "a door";
                }
                if (!door.IsValid) return false;

                Vec2 street = near.AsVec2 - door.AsVec2;
                if (street.LengthSquared < 1f) street = _market.AsVec2 - door.AsVec2;
                if (street.LengthSquared < 0.01f) return false;
                street = street.Normalized();
                foreach (float gap in new[] { 3f, 2.5f, 4f, 2f, 5f })
                {
                    Vec3 p = Ground(door + new Vec3(street.x * gap, street.y * gap, 0f));
                    if (Math.Abs(p.z - door.z) > 2f) continue;
                    PathFaceRecord r = PathFaceRecord.NullFaceRecord;
                    Mission.Scene.GetNavMeshFaceIndex(ref r, p, true);
                    if (!r.IsValid()) continue;
                    at = p;
                    face = street;
                    return true;
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Town massacre: no door for the band ({ex.GetType().Name}): {ex.Message}");
            }
            return false;
        }

        private const string BellsSound = "event:/mission/ambient/detail/warning_bells";
        private const float BellsMin = 60f, BellsMax = 400f, BellsHeight = 15f;
        private SoundEvent _bells;

        private void StartBells()
        {
            try
            {
                Vec3 at = _market;
                if (_civSpots.Count > 0)
                {
                    Vec3 mid = _civSpots.Aggregate(Vec3.Zero, (s, p) => s + p) * (1f / _civSpots.Count);
                    at = _civSpots.OrderBy(p => p.DistanceSquared(mid)).First();
                }
                at += new Vec3(0f, 0f, BellsHeight);
                _bells = SoundEvent.CreateEventFromString(BellsSound, Mission.Scene);
                if (_bells == null) { SotorLog.Warn($"Town massacre: the sound {BellsSound} could not be made; no bells."); return; }
                try
                {
                    Vec3 was = _bells.GetEventMinMaxDistance();
                    _bells.SetEventMinMaxDistance(new Vec3(Math.Max(was.x, BellsMin), Math.Max(was.y, BellsMax), was.z));
                }
                catch { }
                _bells.PlayInPosition(at);
                SotorLog.Info($"Town massacre: the alarm bells ring at ({at.x:0.0}, {at.y:0.0}, {at.z:0.0}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Town massacre: the bells failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private readonly List<string> _criesLeft = new List<string>
            { "sotor_vp_s11_the_elders_way_4", "sotor_vp_s11_the_elders_way_5", "sotor_vp_s11_the_elders_way_6" };

        private void TickCries()
        {
            if (_criesLeft.Count == 0 || Mission.CurrentTime < _nextCry) return;
            Vec3 you = _player != null && _player.IsActive() ? _player.Position : _market;
            var near = _townsfolk.Where(a => a != null && a.IsActive() && a.Position.Distance(you) < 35f).ToList();
            if (near.Count == 0) return;
            _nextCry = Mission.CurrentTime + CryGap + MBRandom.RandomFloat * 6f;
            int k = MBRandom.RandomInt(_criesLeft.Count);
            Bark(near[MBRandom.RandomInt(near.Count)], _criesLeft[k], false);
            _criesLeft.RemoveAt(k);
        }

        internal static string[] MarkerNames(GameEntity e)
        {
            var list = new List<string>();
            try
            {
                string n = e.Name;
                if (!string.IsNullOrEmpty(n) && n.StartsWith("sp_", StringComparison.Ordinal)) list.Add(n);
                foreach (string t in e.Tags ?? new string[0])
                    if (!string.IsNullOrEmpty(t) && t.StartsWith("sp_", StringComparison.Ordinal)) list.Add(t);
            }
            catch { }
            return list.ToArray();
        }

        private static void Shuffle<T>(List<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = MBRandom.RandomInt(i + 1);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }

        private static Vec2 RandomFace()
        {
            float a = MBRandom.RandomFloat * 6.2832f;
            return new Vec2((float)Math.Cos(a), (float)Math.Sin(a));
        }

        private Vec3 Ground(Vec3 p)
        {
            Vec3 g = new WorldPosition(Mission.Scene, UIntPtr.Zero, p + new Vec3(0f, 0f, 0.5f), false).GetGroundVec3();
            return g.IsValid ? g : p;
        }

        private List<Vec3> SpotsNear(Vec3 center, int count)
        {
            var list = new List<Vec3>();
            for (int ring = 0; ring <= 12 && list.Count < count; ring++)
                for (int j = -ring; j <= ring && list.Count < count; j++)
                    for (int i = -ring; i <= ring && list.Count < count; i++)
                    {
                        if (Math.Max(Math.Abs(i), Math.Abs(j)) != ring) continue;
                        Vec3 g = Ground(center + new Vec3(i * 1.4f, j * 1.4f, 0f));
                        if (Math.Abs(g.z - center.z) > 2f) continue;
                        PathFaceRecord r = PathFaceRecord.NullFaceRecord;
                        Mission.Scene.GetNavMeshFaceIndex(ref r, g, true);
                        if (!r.IsValid()) continue;
                        list.Add(g);
                    }
            return list;
        }

        public override void OnMissionTick(float dt)
        {
            base.OnMissionTick(dt);
            try
            {
                _timer += dt;
                _band?.Tick();
                if (Phase == Beat.Slaughter)
                {
                    _elderFury?.Tick(Mission);
                    TickCries();
                    if (Mission.CurrentTime >= _topUpAt)
                    {
                        _topUpAt = Mission.CurrentTime + TopUpGap;
                        TopUp(false);
                    }
                    if (_playerKills >= Quota) Done();
                }
                else if (Phase == Beat.Done)
                {
                    if (_timer < 1.5f || Talking) return;
                    Phase = Beat.Talking;
                    SotorTalkStaging.Gather(Mission, _player, _elder, _rowan);
                    Talk(_elder, "the Elder's word on the baptism");
                }
                else if (Phase == Beat.Talking)
                {
                    if (Talking) return;
                    Phase = Beat.Leaving;
                    _timer = 0f;
                }
                else if (Phase == Beat.Leaving)
                {
                    if (_timer < 0.5f) return;
                    Phase = Beat.None;
                    AfterTheBaptism();
                    Mission.EndMission();
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Town massacre: tick failed harmlessly ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static bool Talking => Campaign.Current?.ConversationManager?.IsConversationInProgress == true;

        private void RunFromKillers()
        {
            foreach (Agent a in _townsfolk)
            {
                if (a == null || !a.IsActive()) continue;

                if (_fled.TryGetValue(a, out float ranAt) && Mission.CurrentTime - ranAt < 4f) continue;
                Agent k = NearestKiller(a.Position, PanicReach);
                if (k == null) continue;
                bool first = !_fled.ContainsKey(a);
                _fled[a] = Mission.CurrentTime;
                FleeFrom(Mission, a, k.Position, 18f);
                if (first && Mission.CurrentTime - _lastBark > BarkGap)
                {
                    string[] cries = { "sotor_vp_s11_the_elders_way_4", "sotor_vp_s11_the_elders_way_5", "sotor_vp_s11_the_elders_way_6" };
                    Bark(a, cries[MBRandom.RandomInt(cries.Length)], false);
                }
            }
        }

        private readonly MBList<Agent> _near = new MBList<Agent>();

        private Agent NearestKiller(Vec3 at, float reach)
        {
            _near.Clear();
            var found = Mission.GetNearbyAgents(at.AsVec2, reach, _near);
            Agent best = null;
            float bd = float.MaxValue;
            foreach (Agent o in found)
            {
                if (o == null || !o.IsActive() || !o.IsHuman || o.Team != _ours) continue;
                float d = o.Position.DistanceSquared(at);
                if (d < bd) { bd = d; best = o; }
            }
            return best;
        }

        private void Bark(Agent who, string id, bool always)
        {
            if (who == null) return;
            _lastBark = Mission.CurrentTime;
            try
            {
                TextObject line = SotorText.GetObject(id);
                MBInformationManager.AddQuickInformation(line, 2500, who.Character);

                CampaignBehaviors.SotorVoiceActingCompat.Speak(null, who.Character as CharacterObject, line.ToString());
            }
            catch { }
        }

        public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
        {
            base.OnAgentRemoved(affectedAgent, affectorAgent, agentState, blow);
            _elderFury?.OnAgentRemoved(affectedAgent, affectorAgent, agentState);
            if (affectedAgent == null) return;
            if (affectedAgent == _player && Phase == Beat.Slaughter)
            {

                SotorBloodPathFlow.Slain("sotor_vp2_die_massacre", () => null, "the massacre was lost");
                SotorLog.Info("Town massacre: the player fell; the Path of Blood ends with you.");
                Phase = Beat.None;
                Mission.EndMission();
                return;
            }
            _kindred.Remove(affectedAgent);
            if (affectedAgent.Team != _town || (agentState != AgentState.Killed && agentState != AgentState.Unconscious)) return;
            if (!_townsfolk.Remove(affectedAgent) && !_guards.Remove(affectedAgent)) return;
            _kills++;

            Agent me = _player;
            if (affectorAgent != null && (affectorAgent.Team == _ours || (me != null && SOTOR.AbilitySystem.TriggeredScripts.SummonHelper.IsSummonOf(affectorAgent, me))))
                _playerKills++;
        }

        private void Tally()
        {
            try
            {
                var logic = Mission.GetMissionBehavior<TaleWorlds.MountAndBlade.Missions.MissionLogics.MissionObjectiveLogic>();
                if (logic == null) { SotorLog.Warn("Town massacre: no objective logic, so no count on screen."); return; }
                TextObject goal = SotorText.GetObject("sotor_vp2_massacre_goal");
                goal.SetTextVariable("QUOTA", _quota);

                goal.SetTextVariable("TOWN_NAME", TownName());
                var objective = TaleWorlds.MountAndBlade.Missions.Objectives.MissionObjective
                    .CreateGenericObjectiveBuilder(Mission, "sotor_baptism", SotorText.GetObject("sotor_vp2_massacre_title"), goal)
                    .SetObjectiveGiver(_elder?.Character)
                    .SetProgressCallback(_ => new TaleWorlds.MountAndBlade.Missions.Objectives.MissionObjectiveProgressInfo
                    {
                        CurrentProgressAmount = Math.Min(_playerKills, _quota),
                        RequiredProgressAmount = _quota,
                    })

                    .SetIsCompletionRequirementsMetCallback(_ => Phase != Beat.Slaughter)
                    .Build();
                logic.StartObjective(objective);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Town massacre: the count on screen failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private string Line(string id)
        {
            TextObject t = SotorText.GetObject(id);
            t.SetTextVariable("KILLS", _kills);
            t.SetTextVariable("QUOTA", _quota);
            t.SetTextVariable("TOWN_NAME", TownName());
            return t.ToString();
        }

        internal static TextObject TownName()
        {
            Settlement seat = Seat() ?? SotorRedWedding.Seat;
            return seat?.Name ?? SotorText.GetObject("sotor_vp2_massacre_this_town");
        }

        private void Done()
        {
            Phase = Beat.Done;
            _timer = 0f;
            Mission.SetMissionMode(MissionMode.StartUp, false);
            Mission.IsFriendlyMission = true;
            foreach (Agent a in _townsfolk.Concat(_guards).ToList()) if (a != null && a.IsActive()) try { a.FadeOut(true, false); } catch { }
            _townsfolk.Clear();
            _guards.Clear();
            foreach (Agent a in _ours.ActiveAgents) try { a.SetWatchState(Agent.WatchState.Patrolling); } catch { }
            _ours.GetFormation(FormationClass.Infantry)?.SetMovementOrder(MovementOrder.MovementOrderStop);
            SotorLog.Info($"Town massacre: {_kills} of {_quota} slain; the seat is baptized.");
        }

        private void Talk(Agent with, string what)
        {
            try
            {
                if (with == null || !with.IsActive()) return;
                Mission.GetMissionBehavior<MissionConversationLogic>()?.StartConversation(with, false);
                SotorLog.Info($"Town massacre: {what} begins.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Town massacre: {what} did not start ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void AfterTheBaptism()
        {
            try
            {
                Settlement seat = Seat();

                CampaignBehaviors.SotorBloodEnd.DevastateSeat("the baptism");
                SotorBloodPath.SetStep(SotorBloodPath.MassacreDone);

                SotorBloodPathFlow.Notice("sotor_vp2_massacre_done");
                SotorLog.Info($"Town massacre: done; {seat?.Name?.ToString() ?? "no seat recorded"} loses loyalty and prosperity.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Town massacre: its aftermath failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
