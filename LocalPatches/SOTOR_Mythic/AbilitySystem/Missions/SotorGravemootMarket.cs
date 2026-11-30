using System;
using System.Collections.Generic;
using System.Linq;
using SandBox;
using SandBox.Conversation.MissionLogics;
using SandBox.Objects;
using SandBox.Objects.AnimationPoints;
using SandBox.Objects.Usables;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.AgentOrigins;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.ObjectSystem;

namespace SOTOR.AbilitySystem.Missions
{

    public class SotorGravemootMarket : MissionLogic
    {

        public const string SceneId = "sotor_gravemoot_market";

        private const string PlayerMarker = "sp_gravemoot_player", MortMarker = "sp_gravemoot_mort";
        private static readonly Vec3 PlayerSpot = new Vec3(866.212f, 510.606f, 7.980f);
        private static readonly Vec3 MortSpot = new Vec3(868.986f, 510.647f, 7.980f);
        private const float PlayerTurn = -1.580f, MortTurn = 1.588f;

        private static readonly SotorSceneTourMission.TourScene Market = new SotorSceneTourMission.TourScene(
            SceneId, PlayerMarker, PlayerSpot, new Vec2(-MathF.Sin(PlayerTurn), MathF.Cos(PlayerTurn)));

        private static readonly Vec3 MarketMin = new Vec3(845f, 495f, 5f), MarketMax = new Vec3(897f, 554f, 11f);

        private enum Role
        {
            Townsfolk, Vash, Neb, ElderVampire, Count, Wraith, Master, Vendor, Champion, Kid, Slave, NebChampion, NebGuard,
            Guard, Merchant, Musician, Dancer, Beggar, Empty, NebFolk, SpiritHost, RestingGuard,
        }

        private static readonly (string Name, bool Exact, Role Role)[] ByName =
        {
            ("seat_vash", true, Role.Vash),
            ("sp_vash", true, Role.Empty),
            ("sp_vash_slave_champ", true, Role.Champion),
            ("sp_vash_slave_kid", true, Role.Kid),
            ("vash_slave", false, Role.Slave),
            ("sp_vash_supplicant", false, Role.Townsfolk),
            ("sp_elder_vampire", true, Role.ElderVampire),
            ("sp_count", true, Role.Count),
            ("sp_wraith", true, Role.Wraith),
            ("sp_juice_merchant", true, Role.Vendor),
            ("neb_champ", false, Role.NebChampion),
            ("neb_guard", false, Role.NebGuard),
            ("arena_guard", false, Role.Guard),
            ("sp_tournament_master", true, Role.Master),
            ("neb_customer", false, Role.NebFolk),
            ("customer", false, Role.Townsfolk),
            ("merchant", false, Role.Merchant),
            ("worker", false, Role.Merchant),
        };

        private static readonly (Vec3 Spot, Role Role)[] BySpot =
        {
            (new Vec3(885.91f, 541.98f, 8.07f), Role.ElderVampire),
            (new Vec3(886.78f, 541.19f, 8.11f), Role.Count),
            (new Vec3(886.95f, 542.49f, 8.22f), Role.Wraith),
            (new Vec3(871.02f, 545.28f, 7.95f), Role.Champion),
        };

        private const string NotablesSet = "sp_notables_parent";

        internal const string VendorId = "sotor_gravemoot_vendor";
        private const string ChampionId = "sotor_vashti_champion";
        private const string MerchantId = "sotor_gravemoot_skeleton_merchant";

        private const string NebGuardId = "sotor_gravemoot_neb_guard";
        private static int _nebNext;
        private const string GuardId = "sotor_gravemoot_guard";

        private const float PatrolWaitMin = 15f, PatrolWaitMax = 35f, PatrolArrived = 0.8f;

        private const float VashLift = 0.12f;

        private const float SpotGrace = 4f;
        private const string MusicianId = "sotor_skeleton_musician", DancerId = "sotor_skeleton_dancer";
        private const string BeggarId = "sotor_gravemoot_skeleton_beggar";

        internal const string KidId = "sotor_gravemoot_kid";
        private static readonly string[] KidIds = { KidId, "townsman_child_empire", "townsman_child_vlandia" };

        private static readonly (string Id, int Weight)[] Slaves = { ("sotor_vashti_slave", 1), ("sotor_vashti_slave_woman", 1) };

        internal const float ChampionHeight = 1f, ChampionWeight = 0.55f, ChampionBuild = 0.95f, ChampionAge = 30f;
        private static bool _championLogged;

        private static readonly (string Id, int Weight)[] UndeadFolk =
        {
            ("sotor_gravemoot_vampire_noble", 36), ("sotor_gravemoot_vampire_lady", 24),
            ("sotor_gravemoot_skeleton_townsman", 27), ("sotor_gravemoot_skeleton_townswoman", 13),
        };

        private static readonly (string Id, int Weight)[] NebFolk =
        {
            ("sotor_gravemoot_skeleton_townsman", 2), ("sotor_gravemoot_skeleton_townswoman", 1),
        };

        private const string SpiritHostMarker = "sp_spirit_host";

        private const string BandSong = "sotor_tavern_party", BandSongFallback = "vlandia_01";

        private const float BandFullVolume = 20f, BandFadeOut = 75f;

        internal const string NightAtmosphere = "sotor_gravemoot_night";
        private const float OpeningHour = 22f;

        private static readonly uint[] VillagerColors =
        {
            4292860590u, 4291351206u, 4289117081u, 4288460959u, 4287541416u, 4288922566u, 4292654718u, 4289243320u, 4290286483u, 4290288531u,
            4290156159u, 4291136871u, 4289233774u, 4291205980u, 4291735684u, 4292722283u, 4293119406u, 4293911751u, 4294110933u, 4291535494u,
            4289955192u, 4289631650u, 4292133587u, 4288785593u, 4286288275u, 4286222496u, 4287601851u, 4286622134u, 4285898909u, 4285638289u,
            4289830302u, 4287593853u, 4289957781u, 4287071646u, 4284445583u,
        };

        private static readonly (uint, uint) VendorColors = (0xFFE0B020u, 0xFF5A1E8Cu);

        private readonly List<(Agent agent, StandingPoint point)> _placed = new List<(Agent, StandingPoint)>();
        private bool _filled;
        private float _check;

        private sealed class Patrol
        {
            public Agent Guard;
            public List<Vec3> Ends;
            public int Next;
            public float Wait;
        }

        private readonly List<Patrol> _patrols = new List<Patrol>();

        private readonly Dictionary<Agent, (float since, int tries)> _stuck = new Dictionary<Agent, (float, int)>();

        private Agent _vash;
        private StandingPoint _vashSeat;
        private Agent _neb;
        private StandingPoint _nebSeat;
        private float _nebSince;
        private bool _nebMug;

        private const float WraithSize = 2f;

        internal static float SizeFor(Agent agent)
        {
            if (agent?.Character?.StringId != SotorGravemootPreview.WraithId) return 0f;
            Mission mission = Mission.Current;
            if (mission?.GetMissionBehavior<SotorGravemootMarket>() == null && mission?.GetMissionBehavior<SotorGravemootPreview>() == null) return 0f;
            float own = 0f;
            try { own = MBBodyProperties.GetScaleFromKey(agent.Character.Race, agent.IsFemale ? 1 : 0, agent.BodyPropertiesValue); } catch { }
            if (own <= 0.5f || own > 2f) own = 1f;
            return own * WraithSize;
        }

        private readonly HashSet<Agent> _ghosts = new HashSet<Agent>();

        internal static Agent Mort, Neb, Vash, Champion, Kid, Elder, Count, Wraith, Master, Vendor, Servant;

        internal static Agent ServantLich;
        internal static bool SrvMet;

        internal static bool Entered, Overheard;

        internal static bool NebMet, NebShamshirSaid, VashMet, ChampMet, ElderMet, MasterMet;
        internal static bool VashWantsMort, MortSent, MortAtVash, MortAndVashHeard;

        internal static bool Mingled;
        internal static int CountTalks;

        internal static int JuiceSold;

        internal enum Result { None, YouWon, VashWon, NebWon }
        internal static Result PendingResult;

        internal static Result Outcome;
        internal static bool ResultHeard, ChampionWithNeb;

        internal static bool PendingRocks, RocksOwed;

        internal static string PendingGiant, GiantWeapon;
        private static bool _giantGiven;

        internal static bool GiantSlain => GiantWeapon != null;

        internal static bool FatherGone => ResultHeard && Current != null && Current._vaporized;
        private const int RocksKept = 2;

        internal static void KeepRocks()
        {
            RocksOwed = false;
            try
            {
                ItemObject rocks = MBObjectManager.Instance.GetObject<ItemObject>(Items.SotorFireBallsItem.SlingId);
                var roster = TaleWorlds.CampaignSystem.Party.MobileParty.MainParty?.ItemRoster;
                if (rocks == null || roster == null)
                {
                    SotorLog.Warn($"Gravemoot market: Nebby's rocks not given ({(rocks == null ? "no item " + Items.SotorFireBallsItem.SlingId : "no party")}).");
                    return;
                }
                roster.AddToCounts(rocks, RocksKept);
                SotorLog.Info($"Gravemoot market: Nebby's rocks yours to keep; {roster.GetItemNumber(rocks)} stack(s) in the party's inventory.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot market: Nebby's rocks failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
        internal static SotorGravemootMarket Current;

        private const float ArrivalDelay = 1.5f, OverhearDistance = 6f;

        private const float ResultDelay = 0.1f;
        private float _sinceFilled;
        private bool _arrivalStarted;

        private static readonly HarmonyLib.AccessTools.FieldRef<MissionConversationLogic, HashSet<Agent>> Uninteractable =
            HarmonyLib.AccessTools.FieldRefAccess<MissionConversationLogic, HashSet<Agent>>("_uninteractableAgents");

        private readonly List<Agent> _slaves = new List<Agent>();

        public static Mission Open()
        {

            CampaignBehaviors.SotorMentorHeroes.Lich();
            CampaignBehaviors.SotorMentorHeroes.Visitor();
            CampaignBehaviors.SotorMentorHeroes.Elder();
            CampaignBehaviors.SotorMentorHeroes.Vash();

            CampaignBehaviors.SotorMentorHeroes.Champion();

            CampaignBehaviors.SotorMentorHeroes.Count();
            CampaignBehaviors.SotorMentorHeroes.Wraith();

            CampaignBehaviors.SotorMentorHeroes.TournamentMaster();
            return SotorSceneTourMission.Open(Market, MissionName, AtNightNoWinter, new MissionConversationLogic(), new AgentHumanAILogic(), new SotorGravemootMarket());
        }

        internal const string MissionName = "SotorGravemootMarket";

        public SotorGravemootMarket()
        {
            Forget();
            Outcome = PendingResult;
            PendingResult = Result.None;
            RocksOwed = PendingRocks && Outcome != Result.None;
            PendingRocks = false;
            GiantWeapon = Outcome == Result.YouWon ? PendingGiant : null;
            PendingGiant = null;
            _chain = ChainNext;
            ChainNext = false;
            Current = this;
        }

        internal static bool ChainNext;
        private readonly bool _chain;

        public override InquiryData OnEndMissionRequest(out bool canPlayerLeave)
        {
            canPlayerLeave = !_chain || (Outcome != Result.None && (Mort == null || !Mort.IsActive()));
            return null;
        }

        protected override void OnEndMission()
        {
            base.OnEndMission();
            Try("the crowd's noise", StopNoise);
            Forget();
            if (Current == this) Current = null;
        }

        private static void Forget()
        {
            Mort = Neb = Vash = Champion = Kid = Elder = Count = Wraith = Master = Vendor = Servant = ServantLich = null;
            SrvMet = false;
            Outcome = Result.None;
            ResultHeard = ChampionWithNeb = RocksOwed = _giantGiven = false;
            GiantWeapon = null;
            Entered = Overheard = false;
            NebMet = NebShamshirSaid = VashMet = ChampMet = ElderMet = MasterMet = false;
            VashWantsMort = MortSent = MortAtVash = MortAndVashHeard = Mingled = false;
            CountTalks = 0;
            JuiceSold = 0;
            _nebNext = 0;
        }

        internal const float YoungMin = 19f, YoungMax = 30f;

        internal static AgentBuildData WithBody(AgentBuildData build, BodyProperties body) =>
            build.BodyProperties(body).Age((int)body.Age);

        internal static BodyProperties YoungBody(CharacterObject who, Equipment outfit, int seed) =>
            MakeYoung(who.GetBodyProperties(outfit, seed), YoungMin + MBRandom.RandomFloat * (YoungMax - YoungMin));

        internal static BodyProperties MakeYoung(BodyProperties body, float age)
        {
            try
            {
                FaceGenerationParams face = FaceGenerationParams.Create();
                MBBodyProperties.GetParamsFromKey(ref face, body, false, false);
                face.CurrentAge = age;
                MBBodyProperties.ProduceNumericKeyWithParams(face, false, false, ref body);
                body = new BodyProperties(new DynamicBodyProperties(age, body.Weight, body.Build), body.StaticProperties);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot: a young face could not be made ({ex.GetType().Name}): {ex.Message}");
            }
            return body;
        }

        internal static MissionInitializerRecord AtNight(MissionInitializerRecord record)
        {
            AtmosphereInfo atmosphere = record.AtmosphereOnCampaign;
            if (atmosphere.IsValid)
            {
                atmosphere.TimeInfo.TimeOfDay = OpeningHour;
                record.AtmosphereOnCampaign = atmosphere;
            }
            return record;
        }

        internal static MissionInitializerRecord AtNightNoWinter(MissionInitializerRecord record) => NoWinter(AtNight(record));

        internal static MissionInitializerRecord NoWinter(MissionInitializerRecord record)
        {
            try
            {
                if (!record.PlayingInCampaignMode) return record;
                AtmosphereInfo a = record.AtmosphereOnCampaign;
                int season = a.TimeInfo.Season;
                float winter = a.TimeInfo.WinterTimeFactor, snow = a.SnowInfo.Density, rain = a.RainInfo.Density;
                string sky = a.InterpolatedAtmosphereName;
                bool snowing = season == (int)TaleWorlds.CampaignSystem.CampaignTime.Seasons.Winter;
                a.TimeInfo.Season = (int)TaleWorlds.CampaignSystem.CampaignTime.Seasons.Summer;
                a.TimeInfo.WinterTimeFactor = 0f;
                a.SnowInfo.Density = 0f;
                if (snowing) a.RainInfo.Density = 0f;
                if (!string.IsNullOrEmpty(sky) && sky.IndexOf("snow", StringComparison.OrdinalIgnoreCase) >= 0)
                    a.InterpolatedAtmosphereName = ClearSky;
                record.AtmosphereOnCampaign = a;
                SotorLog.Info($"Gravemoot: summer from the load (the campaign gave season {season}, winter {winter:0.00}, snow {snow:0.00}, " +
                              $"rain {rain:0.00}, sky {sky}; now season {a.TimeInfo.Season}, winter 0, snow 0, rain {a.RainInfo.Density:0.00}, " +
                              $"sky {a.InterpolatedAtmosphereName}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot: the summer could not be set in the record ({ex.GetType().Name}): {ex.Message}");
            }
            return record;
        }

        private const string ClearSky = "semicloudy_field_battle";

        public override void AfterStart()
        {
            base.AfterStart();

            Mission.IsInventoryAccessible = true;

            Mission.DoesMissionRequireCivilianEquipment = true;
            try
            {
                Mission.Scene.SetAtmosphereWithName(NightAtmosphere);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot market: the town's night ({NightAtmosphere}) failed ({ex.GetType().Name}): {ex.Message}");
            }
            NoSnow(Mission.Scene, "the market");
        }

        internal static void NoSnow(TaleWorlds.Engine.Scene scene, string where)
        {
            if (scene == null) return;
            try
            {
                scene.SetWinterTimeFactor(0f);
                scene.SetSnowDensity(0f);
                SotorLog.Info($"Gravemoot: no snow in {where}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot: the snow could not be taken off {where} ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public override void OnMissionTick(float dt)
        {
            if (!_filled)
            {
                _filled = true;
                Fill();
                return;
            }
            KeepPlaced(dt);
            Try("the band's sound", WidenBandSound);
            Try("the talks", () => TickTalks(dt));
        }

        private static bool Talking => Campaign.Current?.ConversationManager?.IsConversationInProgress == true;

        private static bool Here(Agent agent) => agent != null && agent.IsActive();

        private void TickTalks(float dt)
        {
            if (Talking || Agent.Main == null || !Agent.Main.IsActive()) return;
            if (!_arrivalStarted)
            {
                _sinceFilled += dt;
                if (_sinceFilled < (Outcome != Result.None ? ResultDelay : ArrivalDelay)) return;
                _arrivalStarted = true;

                if (Outcome != Result.None)
                {
                    Entered = true;
                    Mingled = true;
                    Try("the tournament's result", StageResult);
                    return;
                }

                if (!Here(Mort)) Entered = true;
                else StartTalk(Mort, "Mordecai's welcome");
                return;
            }

            if (_afterResult)
            {
                _afterResult = false;
                Try("after the result", AfterResult);
            }
            TickChampionToNeb(dt);
            TickErrand(dt);

            if (MortAtVash && !MortAndVashHeard && !_mortAndVashTried && Here(Mort) && Here(Vash))
            {
                Vec2 me = Agent.Main.Position.AsVec2;
                if (me.Distance(Mort.Position.AsVec2) < OverhearDistance || me.Distance(Vash.Position.AsVec2) < OverhearDistance)
                {
                    _mortAndVashTried = true;
                    StartTalk(Vash, "Mordecai and Vash's talk");
                    return;
                }
            }

            if (Outcome != Result.None) return;
            if (!Entered || Overheard || _overhearTried || !Here(Count) || !Here(Elder)) return;
            Vec2 you = Agent.Main.Position.AsVec2;
            if (you.Distance(Count.Position.AsVec2) < OverhearDistance || you.Distance(Elder.Position.AsVec2) < OverhearDistance)
            {
                _overhearTried = true;
                StartTalk(Count, "the Elder and the Count's exchange");
            }
        }

        private bool _overhearTried, _mortAndVashTried;

        private enum Errand { None, ToVash, AtVash, Home }
        private Errand _errand;
        private float _errandTime;
        private Vec3 _errandTo;
        private const float BeforeVash = 1.6f, ErrandArrived = 1.2f, ErrandGiveUp = 30f;
        private static readonly Vec3 AfterVashSpot = new Vec3(868.3f, 519.5f, 7.99f);
        private static readonly Vec2 StallFront = new Vec2(869.6f, 516.6f);

        private const string MortBeforeVashMarker = "sp_gravemoot_mort_vash", MortAfterVashMarker = "sp_gravemoot_mort_after";
        private Vec2 _errandFace;

        private void TickErrand(float dt)
        {
            if (!Here(Mort)) return;
            if (_errand == Errand.None && MortSent && !MortAtVash && !MortAndVashHeard && _vashSeat != null) WalkMort(Errand.ToVash);
            else if (_errand == Errand.AtVash && MortAndVashHeard) WalkMort(Errand.Home);
            if (_errand != Errand.ToVash && _errand != Errand.Home) return;
            _errandTime += dt;
            if (Mort.Position.AsVec2.Distance(_errandTo.AsVec2) > ErrandArrived && _errandTime < ErrandGiveUp) return;
            bool toVash = _errand == Errand.ToVash;
            Vec2 face = _errandFace.LengthSquared > 0.01f ? _errandFace
                : toVash && Here(Vash) ? (Vash.Position.AsVec2 - Mort.Position.AsVec2) : (StallFront - Mort.Position.AsVec2);
            if (face.LengthSquared < 0.01f) face = Mort.LookDirection.AsVec2;
            face = face.Normalized();
            var at = new WorldPosition(Mission.Scene, toVash ? Mort.Position : _errandTo);
            Mort.SetScriptedPositionAndDirection(ref at, face.RotationInRadians, false, Agent.AIScriptedFrameFlags.None);
            _errand = toVash ? Errand.AtVash : Errand.None;
            if (toVash) MortAtVash = true;
            SotorLog.Info($"Gravemoot market: Mordecai {(toVash ? "stands before Vash" : "stands by the juice stall's left side")} after {_errandTime:0}s"
                          + $"{(_errandTime >= ErrandGiveUp ? " (gave up on the last stretch)" : "")}.");
        }

        private void WalkMort(Errand to)
        {
            Vec3 target;
            _errandFace = Vec2.Zero;
            GameEntity arrow = Mission.Scene.FindEntityWithTag(to == Errand.ToVash ? MortBeforeVashMarker : MortAfterVashMarker);
            if (arrow != null)
            {
                MatrixFrame frame = arrow.GetGlobalFrame();
                target = frame.origin;
                _errandFace = frame.rotation.f.AsVec2;
            }
            else if (to == Errand.ToVash)
            {
                MatrixFrame seat = _vashSeat.GameEntity.GetGlobalFrame();
                Vec2 f = seat.rotation.f.AsVec2;
                f = f.LengthSquared > 0.01f ? f.Normalized() : Vec2.Forward;
                target = seat.origin + new Vec3(f.x * BeforeVash, f.y * BeforeVash, 0f);
                target.z = Mission.Scene.GetGroundHeightAtPosition(target);
            }
            else target = AfterVashSpot;
            _errandTo = target;
            _errandTime = 0f;
            _errand = to;

            try { Mort.SetMaximumSpeedLimit(1.1f, false); } catch { }
            var wp = new WorldPosition(Mission.Scene, target);
            Mort.SetScriptedPosition(ref wp, false, Agent.AIScriptedFrameFlags.None);
            SotorLog.Info($"Gravemoot market: Mordecai walks {(to == Errand.ToVash ? "to Vash" : "to the juice stall's left side")} ({target.x:0.0}, {target.y:0.0}).");
        }

        private readonly List<(Agent agent, StandingPoint point)> _gathered = new List<(Agent, StandingPoint)>();
        private bool _afterResult, _vaporized;

        private const float RingYou = 2.8f, RingMiddle = 1.4f;

        private const float RingLift = 0.02f;

        private float SurfaceZ(Vec2 at, float near)
        {
            Vec3 top = new Vec3(at.x, at.y, near + 1.5f), bottom = new Vec3(at.x, at.y, near - 3f);
            try
            {
                if (Mission.Scene.RayCastForClosestEntityOrTerrain(top, bottom, out float distance, 0.05f)) return top.z - distance;
            }
            catch
            {

            }
            return near;
        }

        private void StageResult()
        {
            if (!Here(Master) || !Here(Vash) || !Here(Mort) || !Here(Neb) || !Here(Champion) || Agent.Main == null)
            {

                SotorLog.Warn("Gravemoot market: the result's scene is missing someone; the result as ribbons instead.");
                ShowResultRibbons();
                ResultHeard = true;
                Try("the journal's result", Quests.SotorGravemootQuest.ResultHeard);
                return;
            }

            Vec2 m = Master.Position.AsVec2;
            Vec2 f = Master.Frame.rotation.f.AsVec2;
            f = f.LengthSquared > 0.01f ? f.Normalized() : Vec2.Forward;
            Vec2 side = new Vec2(f.y, -f.x);
            float z = Master.Position.z;
            Vec2 middle = m + f * RingMiddle;
            Vec2 you = m + f * RingYou;
            Vec2 look = (m - you).Normalized();
            float youZ = z;
            if (RingMarker("you", out Vec2 markedAt, out float markedZ, out Vec2 markedFace))
            {
                you = markedAt;
                youZ = markedZ;
                look = markedFace;
            }
            Agent.Main.TeleportToPosition(new Vec3(you.x, you.y, SurfaceZ(you, youZ) + RingLift));
            Agent.Main.LookDirection = new Vec3(look.x, look.y, 0f);

            Gather(Master, null, m, z, you);
            Gather(Mort, "mort", m + f * 2.5f - side * 1.3f, z, middle);
            Gather(Champion, "champion", m + f * 2.0f + side * 1.5f, z, middle);
            Gather(Vash, "vash", m + f * 1.0f + side * 2.4f, z, middle);
            if (Here(Kid)) Gather(Kid, "kid", m + f * 0.2f + side * 3.1f, z, middle);
            Gather(Neb, "neb", m + f * 1.0f - side * 2.4f, z, middle);
            SotorLog.Info($"Gravemoot market: the result's scene ({Outcome}) around the Tournament Master at ({m.x:0.0}, {m.y:0.0}); {_gathered.Count} gathered.");
            StartTalk(Master, "the tournament's result");
        }

        private const string RingMarkerPrefix = "sp_gravemoot_result_";

        private const string NebChampionMarker = "sp_gravemoot_champion_neb";

        private GameEntity Marker(string tag)
        {
            GameEntity other = null;
            foreach (GameEntity e in Mission.Scene.FindEntitiesWithTag(tag))
            {
                if (e == null || e.Name == NebChampionMarker) continue;
                if (e.Name == tag) return e;
                other = other ?? e;
            }
            return other;
        }

        private GameEntity NebChampionSpot() =>
            Mission.Scene.FindEntityWithTag(NebChampionMarker)
            ?? Mission.Scene.FindEntitiesWithTag(RingMarkerPrefix + "champion").FirstOrDefault(e => e != null && e.Name == NebChampionMarker);

        private bool RingMarker(string who, out Vec2 at, out float z, out Vec2 face)
        {
            at = Vec2.Zero;
            z = 0f;
            face = Vec2.Forward;
            GameEntity marker = Marker(RingMarkerPrefix + who);
            if (marker == null) return false;
            MatrixFrame frame = marker.GetGlobalFrame();
            at = frame.origin.AsVec2;
            z = frame.origin.z;
            Vec2 f = frame.rotation.f.AsVec2;
            face = f.LengthSquared > 0.01f ? f.Normalized() : Vec2.Forward;
            return true;
        }

        private void Gather(Agent agent, string marker, Vec2 at, float z, Vec2 lookAt)
        {
            if (!Here(agent)) return;
            StandingPoint point = _placed.Where(p => p.agent == agent).Select(p => p.point).FirstOrDefault();
            _placed.RemoveAll(p => p.agent == agent);
            _gathered.Add((agent, point));
            try { if (agent.IsUsingGameObject) agent.StopUsingGameObject(true); } catch { }
            Vec2 face = lookAt - at;
            face = face.LengthSquared > 0.01f ? face.Normalized() : Vec2.Forward;
            if (marker != null && RingMarker(marker, out Vec2 markedAt, out float markedZ, out Vec2 markedFace))
            {
                at = markedAt;
                z = markedZ;
                face = markedFace;
            }
            var spot = new Vec3(at.x, at.y, SurfaceZ(at, z));
            agent.TeleportToPosition(spot + new Vec3(0f, 0f, RingLift));
            var wp = new WorldPosition(Mission.Scene, spot);
            agent.SetScriptedPositionAndDirection(ref wp, face.RotationInRadians, false, Agent.AIScriptedFrameFlags.None);
        }

        internal static void ResultEnded()
        {
            ResultHeard = true;
            if (Current != null) Current._afterResult = true;
            SotorLog.Info($"Gravemoot market: the result's scene ({Outcome}) is over; the market is open.");
            Try("the journal's result", Quests.SotorGravemootQuest.ResultHeard);
        }

        private void AfterResult()
        {
            var talk = Mission.GetMissionBehavior<MissionConversationLogic>();
            foreach (var (agent, point) in _gathered)
            {
                if (!Here(agent) || agent == Mort) continue;

                SotorGravemootPreview.FreeLook(agent);
                agent.DisableScriptedMovement();
                if (point != null) _placed.Add((agent, point));
            }
            _gathered.RemoveAll(g => g.agent != Mort);

            if (Here(Champion) && _vaporized)
            {
                _placed.RemoveAll(p => p.agent == Champion);
                Champion.FadeOut(true, true);
                SotorLog.Info("Gravemoot market: Vashti's champion is gone (the bolt).");
                Champion = null;
            }
            else if (Here(Champion) && Outcome == Result.NebWon) Try("the champion to Nebby", ChampionToNeb);

            if (talk != null && Here(Kid)) Uninteractable(talk).Remove(Kid);
        }

        private const float ChampionStroll = 1.1f, ChampionArrive = 0.6f, ChampionWalkFor = 40f;
        private Vec3 _champTo;
        private Vec2 _champFace;
        private float _champWalked = -1f;

        private void ChampionToNeb()
        {
            GameEntity marker = NebChampionSpot();
            string how;
            if (marker != null)
            {
                MatrixFrame frame = marker.GetGlobalFrame();
                _champTo = frame.origin;
                Vec2 f = frame.rotation.f.AsVec2;
                _champFace = f.LengthSquared > 0.01f ? f.Normalized() : Vec2.Forward;
                how = "the scene's marker";
            }
            else if (_nebSeat != null)
            {
                MatrixFrame throne = _nebSeat.GameEntity.GetGlobalFrame();
                Vec2 tf = throne.rotation.f.AsVec2;
                tf = tf.LengthSquared > 0.01f ? tf.Normalized() : Vec2.Forward;
                Vec2 by = throne.origin.AsVec2 + tf * 1.8f + new Vec2(tf.y, -tf.x) * 1.2f;
                _champTo = new Vec3(by.x, by.y, throne.origin.z);
                _champFace = tf;
                how = "beside the throne (no marker)";
            }
            else
            {
                SotorLog.Warn("Gravemoot market: Vashti's champion has nowhere to go to Nebby (no marker, no throne); he stays.");
                return;
            }
            _placed.RemoveAll(p => p.agent == Champion);
            try { if (Champion.IsUsingGameObject) Champion.StopUsingGameObject(true); } catch { }
            var wp = new WorldPosition(Mission.Scene, _champTo);
            try { Champion.SetMaximumSpeedLimit(ChampionStroll, false); } catch { }
            Champion.SetScriptedPosition(ref wp, false, Agent.AIScriptedFrameFlags.None);
            _champWalked = 0f;
            ChampionWithNeb = true;
            SotorLog.Info($"Gravemoot market: Vashti's champion goes to Nebby: {how} ({_champTo.x:0.0}, {_champTo.y:0.0})"
                          + SotorGravemootPreview.RouteNote(Champion.Position, _champTo) + ".");
        }

        private void TickChampionToNeb(float dt)
        {
            if (_champWalked < 0f) return;
            if (!Here(Champion))
            {
                _champWalked = -1f;
                return;
            }
            _champWalked += dt;
            bool there = Champion.Position.AsVec2.DistanceSquared(_champTo.AsVec2) <= ChampionArrive * ChampionArrive;
            if (!there && _champWalked < ChampionWalkFor) return;
            if (!there) Champion.TeleportToPosition(_champTo);
            _champWalked = -1f;
            var wp = new WorldPosition(Mission.Scene, _champTo);
            Champion.SetScriptedPositionAndDirection(ref wp, _champFace.RotationInRadians, false, Agent.AIScriptedFrameFlags.ConsiderRotation);
            SotorLog.Info($"Gravemoot market: Vashti's champion is at Nebby's ({(there ? "walked" : "put there after " + ChampionWalkFor.ToString("0") + " s")}).");
        }

        internal static void VashStands()
        {
            try { if (Here(Vash) && Vash.IsUsingGameObject) Vash.StopUsingGameObject(true); }
            catch (Exception ex) { SotorLog.Warn($"Gravemoot market: Vashti could not stand ({ex.GetType().Name}): {ex.Message}"); }
        }

        private const string BoltPrefab = "thunderbolt", BoltSound = "sotor_lightning_strike";
        private const float BoltLinger = 2.5f;

        internal static void Vaporize()
        {
            if (Current == null || !Here(Champion)) return;
            Current._vaporized = true;
            Vec3 at = Champion.Position;
            try
            {
                GameEntity bolt = GameEntity.Instantiate(Current.Mission.Scene, BoltPrefab, true, true, string.Empty);
                if (bolt != null)
                {
                    bolt.SetGlobalFrame(new MatrixFrame(Mat3.Identity, at), true);
                    GameEntityExtensions.FadeOut(bolt, BoltLinger, true);
                }
                int sound = SoundEvent.GetEventIdFromString(BoltSound);
                if (sound >= 0) Current.Mission.MakeSound(sound, at, false, false, -1, -1);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot market: the bolt failed ({ex.GetType().Name}): {ex.Message}");
            }
            bool burst = false;
            try { burst = SotorSpellGoreMissionLogic.BurstScripted(Champion); }
            catch (Exception ex) { SotorLog.Warn($"Gravemoot market: the champion's burst failed ({ex.GetType().Name}): {ex.Message}"); }
            if (!burst) try { Champion.AgentVisuals?.SetVisible(false); } catch { }
            SotorLog.Info($"Gravemoot market: Vashti's bolt strikes her champion{(burst ? "; he bursts" : "")}.");
        }

        internal static void GivePrize()
        {
            var roster = TaleWorlds.CampaignSystem.Party.MobileParty.MainParty?.ItemRoster;
            var item = MBObjectManager.Instance.GetObject<ItemObject>(CampaignBehaviors.SotorMythicTransform.NehushtanId);
            if (roster == null || item == null)
            {
                SotorLog.Warn($"Gravemoot market: the grand prize not given (roster {(roster != null)}, item {(item != null)}).");
                return;
            }
            roster.AddToCounts(new EquipmentElement(item), 1);
            var line = SotorText.GetObject("sotor_gr_prize_given");
            line.SetTextVariable("ITEM", item.Name);
            InformationManager.DisplayMessage(new InformationMessage(line.ToString(), Colors.Magenta));
            SotorLog.Info("Gravemoot market: the grand prize (Nehushtan) given.");
        }

        internal static void GiveGiantWeapon()
        {
            if (_giantGiven || GiantWeapon == null) return;
            _giantGiven = true;
            var roster = TaleWorlds.CampaignSystem.Party.MobileParty.MainParty?.ItemRoster;
            var item = MBObjectManager.Instance.GetObject<ItemObject>(GiantWeapon);
            if (roster == null || item == null)
            {
                SotorLog.Warn($"Gravemoot market: the giant's weapon not given (roster {(roster != null)}, {GiantWeapon} {(item != null)}).");
                return;
            }
            roster.AddToCounts(new EquipmentElement(item), 1);
            var line = SotorText.GetObject("sotor_gr_prize_given");
            line.SetTextVariable("ITEM", item.Name);
            InformationManager.DisplayMessage(new InformationMessage(line.ToString(), Colors.Magenta));
            SotorLog.Info($"Gravemoot market: the giant's weapon ({GiantWeapon}) given.");
        }

        internal static void GoHome()
        {
            var b = CampaignBehaviors.SotorMythicPathBehavior.Current;
            if (b != null && Outcome != Result.None)
            {
                int was = b.Get(CampaignBehaviors.SotorMythicPathBehavior.KGravemootDone);
                b.Add(CampaignBehaviors.SotorMythicPathBehavior.KGravemootDone, (int)Outcome - was);

                if (Here(ServantLich)) CampaignBehaviors.SotorServant.GmWent();
            }
            SotorLog.Info($"Gravemoot market: \"Take me home.\" The Gravemoot is over ({Outcome}).");

            Try("the journal's end", () => Quests.SotorGravemootQuest.WentHome(Outcome));
            SotorNextFrame.Run(() =>
            {
                try { Mission.Current?.EndMission(); }
                catch (Exception ex) { SotorLog.Warn($"Gravemoot market: going home failed ({ex.GetType().Name}): {ex.Message}"); }
            });
        }

        private static void ShowResultRibbons()
        {
            Result result = Outcome;
            string master = result == Result.YouWon ? "sotor_gt_result_win" : result == Result.VashWon ? "sotor_gt_result_vash" : "sotor_gt_result_neb";
            string mort = result == Result.YouWon ? "sotor_gt_result_mort_win" : result == Result.VashWon ? "sotor_gt_result_mort_vash" : "sotor_gt_result_mort_neb";
            Ribbon(master, SotorGravemootPreview.MasterId);
            Ribbon(mort, CampaignBehaviors.SotorMentorDialogs.LichId);
            if (result == Result.YouWon)
            {
                GivePrize();
                GiveGiantWeapon();
            }
            SotorLog.Info($"Gravemoot market: the tournament's result, {result}.");
        }

        private static void Ribbon(string lineId, string speakerId)
        {
            TaleWorlds.Localization.TextObject line = SotorText.GetObject(lineId);
            if (Hero.MainHero != null) Helpers.StringHelpers.SetCharacterProperties("PLAYER", Hero.MainHero.CharacterObject, line);
            MBInformationManager.AddQuickInformation(line, 5000, MBObjectManager.Instance.GetObject<CharacterObject>(speakerId), null, "");
        }

        private void StartTalk(Agent with, string what)
        {
            try
            {
                Mission.GetMissionBehavior<MissionConversationLogic>()?.StartConversation(with, false);
                SotorLog.Info($"Gravemoot market: {what} begins.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot market: {what} did not start ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void Fill()
        {
            Try("the doors", ShutDoors);
            Try("your arrow", PlaceYou);
            Try("Mordecai", () => StandMort(Mission.PlayerTeam));
            Try("the Servant Lich", StandServantLich);
            Try("the band's songs", SetBandSongs);
            Try("the patrols", StartPatrols);
            Try("the crowd's noise", StartCrowdNoise);
            var counts = new Dictionary<Role, int>();
            int failed = 0;
            Try("the Spirit Hosts", SpawnSpiritHosts);

            var spots = Spots().ToList();
            foreach (var (point, role) in spots)
            {

                if (role == Role.NebChampion) continue;
                try
                {
                    if (Place(point, role)) counts[role] = counts.TryGetValue(role, out int n) ? n + 1 : 1;
                    else failed++;
                }
                catch (Exception ex)
                {
                    failed++;
                    SotorLog.Warn($"Gravemoot market: {role} at {Describe(point)} failed ({ex.GetType().Name}): {ex.Message}");
                }
            }
            SotorLog.Info($"Gravemoot market: {_placed.Count} placed ({string.Join(", ", counts.OrderBy(c => c.Key).Select(c => c.Key + " " + c.Value))}); {failed} not.");
            Try("Nebby's three", () => StandNebsThree(spots.Where(s => s.role == Role.NebChampion).Select(s => s.point).ToList()));
            Try("the talks' cast", OnlyTheCastTalk);
        }

        private const float NebAhead = 0.55f, NebBehind = 0.55f, NebHalf = 0.75f;

        private void StandNebsThree(List<StandingPoint> spots)
        {
            if (spots.Count == 0) return;
            StandingPoint middle = spots.OrderBy(p => spots.Sum(q => q.GameEntity.GlobalPosition.Distance(p.GameEntity.GlobalPosition))).First();
            MatrixFrame mid = middle.GameEntity.GetGlobalFrame();
            Vec2 f = mid.rotation.f.AsVec2;
            f = f.LengthSquared < 0.01f ? Vec2.Forward : f.Normalized();
            Vec2 side = new Vec2(f.y, -f.x), c = mid.origin.AsVec2;
            var at = new List<Vec3>
            {
                (c + f * NebAhead + side * NebHalf).ToVec3(mid.origin.z),
                (c + f * NebAhead - side * NebHalf).ToVec3(mid.origin.z),
                (c - f * NebBehind).ToVec3(mid.origin.z),
            };
            var three = new List<Agent>();
            for (int i = 0; i < at.Count && i < spots.Count; i++)
            {
                CharacterObject who = Who(Role.NebChampion);
                if (who == null) continue;
                three.Add(Spawn(who, new MatrixFrame(mid.rotation, at[i]), Role.NebChampion));
            }

            if (three.Count == at.Count)
            {
                Agent tall = three.OrderByDescending(a => a.AgentScale).First();
                int k = three.IndexOf(tall);
                if (k != at.Count - 1)
                {
                    (three[k], three[at.Count - 1]) = (three[at.Count - 1], three[k]);
                    three[k].TeleportToPosition(at[k]);
                    three[at.Count - 1].TeleportToPosition(at[at.Count - 1]);
                }
            }
            for (int i = 0; i < three.Count; i++)
            {
                WorldPosition wp = new WorldPosition(Mission.Scene, at[i]);
                three[i].SetScriptedPositionAndDirection(ref wp, f.RotationInRadians, false, Agent.AIScriptedFrameFlags.None);
            }
            SotorLog.Info($"Gravemoot market: Nebby's three in a wedge around {Describe(middle)}, "
                          + $"[{string.Join(", ", three.Select(a => $"{a.Character?.StringId} {a.AgentScale:0.000}"))}] (front, front, back).");
        }

        private void SpawnSpiritHosts()
        {
            var who = Get(SotorSpectralDead.SpiritHostId);
            if (who == null)
            {
                SotorLog.Warn("Gravemoot market: the Spirit Host troop is not loaded.");
                return;
            }
            var arrows = Mission.Scene.FindEntitiesWithTag(SpiritHostMarker).ToList();
            foreach (GameEntity arrow in arrows)
            {
                Agent ghost = Spawn(who, arrow.GetGlobalFrame(), Role.SpiritHost);
                _ghosts.Add(ghost);
            }
            SotorLog.Info($"Gravemoot market: {arrows.Count} Spirit Host(s) at their arrows ({SpiritHostMarker}).");
        }

        private static void Try(string what, Action action)
        {
            try { action(); }
            catch (Exception ex) { SotorLog.Warn($"Gravemoot market: {what} failed ({ex.GetType().Name}): {ex.Message}"); }
        }

        private IEnumerable<(StandingPoint point, Role role)> Spots()
        {
            var seen = new HashSet<StandingPoint>();
            foreach (UsableMachine machine in Mission.MissionObjects.OfType<UsableMachine>())
            {
                if (!(machine is Chair || machine is UsablePlace || machine is MusicianGroup)) continue;
                if (machine.StandingPoints == null || machine.StandingPoints.Count == 0) continue;
                IEnumerable<StandingPoint> points = machine.StandingPoints;
                if (machine is Chair)
                {
                    StandingPoint one = machine.StandingPoints.FirstOrDefault(p => p.GameEntity.Name.Contains("front") && !p.GameEntity.HasTag("alternative"))
                                        ?? machine.StandingPoints[0];
                    points = new[] { one };
                }
                foreach (StandingPoint point in points)
                {
                    if (point == null || !seen.Add(point)) continue;
                    if (!InMarket(point.GameEntity.GlobalPosition)) continue;
                    List<string> names = Names(point);
                    if (names.Contains(NotablesSet)) continue;
                    Role role = RoleOf(point, machine, names);
                    if (role == Role.Empty) continue;
                    yield return (point, role);
                }
            }
        }

        private static bool InMarket(Vec3 at) =>
            at.x >= MarketMin.x && at.x <= MarketMax.x && at.y >= MarketMin.y && at.y <= MarketMax.y && at.z >= MarketMin.z && at.z <= MarketMax.z;

        private static List<string> Names(StandingPoint point)
        {
            var names = new List<string>();
            var e = point.GameEntity;
            for (int depth = 0; depth < 8 && e.IsValid; depth++)
            {
                string name = e.Name;
                if (!string.IsNullOrEmpty(name)) names.Add(name);
                e = e.Parent;
            }
            return names;
        }

        private static Role RoleOf(StandingPoint point, UsableMachine machine, List<string> names)
        {
            if (point is PlayMusicPoint)
                return point.GameEntity.Parent.IsValid && point.GameEntity.Parent.HasTag("npc_dancer") ? Role.Dancer : Role.Musician;

            if (machine.GameEntity.HasTag("sp_throne") || point.GameEntity.HasTag("sp_throne")
                || (point.GameEntity.Parent.IsValid && point.GameEntity.Parent.HasTag("sp_throne"))) return Role.Neb;
            if (machine.GameEntity.HasTag("spawnpoint_tournamentmaster")) return Role.Master;
            foreach (string name in names)
                foreach (var rule in ByName)
                    if (rule.Exact ? name == rule.Name : name.Contains(rule.Name))
                        return rule.Role;
            Vec3 at = point.GameEntity.GlobalPosition;
            foreach (var spot in BySpot)
                if (at.Distance(spot.Spot) < 0.35f) return spot.Role;
            if (machine.GameEntity.HasTag("sp_guard_with_spear") || point.GameEntity.HasTag("sp_guard_with_spear")) return Role.Guard;

            if (machine.GameEntity.HasTag("sp_guard") || machine.GameEntity.HasTag("sp_guard_unarmed")) return Role.RestingGuard;
            if (machine.GameEntity.HasTag("npc_beggar")) return Role.Beggar;
            if (machine is Chair) return Role.Merchant;
            return Role.Townsfolk;
        }

        private static string Describe(StandingPoint point)
        {
            Vec3 at = point.GameEntity.GlobalPosition;
            return $"{string.Join("/", Names(point).Take(3))} ({at.x:0.0}, {at.y:0.0})";
        }

        private bool Place(StandingPoint point, Role role)
        {
            CharacterObject who = Who(role);
            if (who == null)
            {
                SotorLog.Warn($"Gravemoot market: no character for {role} at {Describe(point)}.");
                return false;
            }

            point.AutoSheathWeapons = !IsGuard(role);
            if (role == Role.Neb) Try("the Carousing Lich's drink", () => Carouse(point));
            if (role == Role.Guard) Try("a guard's spot moved", () => ShiftSpot(point));
            Agent agent = Spawn(who, point.GameEntity.GetGlobalFrame(), role);
            try
            {
                agent.UseGameObject(point, -1);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot market: {who.StringId} could not take {Describe(point)} ({ex.GetType().Name}): {ex.Message}");
            }
            _placed.Add((agent, point));
            if (role == Role.Vash)
            {
                _vash = agent;
                _vashSeat = point;
            }
            if (role == Role.Neb)
            {
                _neb = agent;
                _nebSeat = point;
            }
            if (role == Role.SpiritHost) _ghosts.Add(agent);
            Cast(role, agent);
            if (role != Role.Townsfolk && role != Role.Slave && role != Role.Merchant)
                SotorLog.Info($"Gravemoot market: {role} {who.StringId} at {Describe(point)}.");
            return true;
        }

        private static readonly (Vec2 Spot, Vec2 Shift)[] SpotShifts =
        {
            (new Vec2(891.82f, 524.61f), new Vec2(0f, 1.2f)),
        };

        private void ShiftSpot(StandingPoint point)
        {
            MatrixFrame frame = point.GameEntity.GetGlobalFrame();
            foreach (var s in SpotShifts)
            {
                if (frame.origin.AsVec2.Distance(s.Spot) > 0.3f) continue;
                Vec3 from = frame.origin;
                Vec3 to = new Vec3(from.x + s.Shift.x, from.y + s.Shift.y, from.z + 1f);
                to.z = Mission.Scene.GetGroundHeightAtPosition(to);
                frame.origin = to;
                point.GameEntity.SetGlobalFrame(frame);
                SotorLog.Info($"Gravemoot market: a guard's spot moved off the rugs, ({from.x:0.00}, {from.y:0.00}, {from.z:0.00}) -> ({to.x:0.00}, {to.y:0.00}, {to.z:0.00}).");
                return;
            }
        }

        private void Cast(Role role, Agent agent)
        {
            switch (role)
            {
                case Role.Vash: Vash = agent; break;
                case Role.Neb: Neb = agent; break;
                case Role.ElderVampire: Elder = agent; break;
                case Role.Count: Count = agent; break;
                case Role.Wraith: Wraith = agent; break;
                case Role.Master: Master = agent; break;
                case Role.Vendor: Vendor = agent; break;
                case Role.Champion: Champion = agent; break;
                case Role.Kid: Kid = agent; break;
                case Role.Slave: _slaves.Add(agent); break;
            }
        }

        private void OnlyTheCastTalk()
        {
            if (Here(Vash))
                Servant = _slaves.Where(Here).OrderBy(s => s.Position.DistanceSquared(Vash.Position)).FirstOrDefault();
            var talk = Mission.GetMissionBehavior<MissionConversationLogic>();
            if (talk == null)
            {
                SotorLog.Warn("Gravemoot market: no conversation logic; nobody can be talked to.");
                return;
            }
            var cast = new HashSet<Agent> { Mort, Neb, Vash, Elder, Count, Wraith, Master, Vendor, Champion, ServantLich };

            if (Here(Champion) && Outcome == Result.None) cast.Add(Kid);
            int closed = 0;
            foreach (Agent agent in Mission.Agents)
            {
                if (agent == null || agent == Agent.Main || !agent.IsHuman || cast.Contains(agent)) continue;
                Uninteractable(talk).Add(agent);
                closed++;
            }
            SotorLog.Info($"Gravemoot market: the cast can be talked to ({string.Join(", ", cast.Where(Here).Select(a => a.Character?.StringId))}); "
                          + $"{closed} others cannot; her servants speak through {Servant?.Character?.StringId ?? "nobody"}.");
        }

        internal const string CarouseAction = "act_sit_and_drink_idle", CarouseSitDown = "act_sit_down_from_front";
        internal const string CarouseMug = "kitchen_mug_a_drink_anim";

        internal static void Carouse(StandingPoint point)
        {
            if (!(point is ChairUsePoint seat)) return;
            seat.ArriveAction = CarouseSitDown;
            seat.LoopStartAction = CarouseAction;
            seat.RightHandItem = CarouseMug;
            seat.RightHandItemBone = HumanBone.ItemR;
            HarmonyLib.AccessTools.Method(typeof(AnimationPoint), "SetActionCodes").Invoke(seat, null);
        }

        private static CharacterObject Who(Role role)
        {
            switch (role)
            {
                case Role.Vash: return Get(CampaignBehaviors.SotorMentorHeroes.VeiledLichId);
                case Role.Neb: return Get(CampaignBehaviors.SotorMentorDialogs.VisitingLichId);
                case Role.ElderVampire: return Get(CampaignBehaviors.SotorMentorDialogs.VampireId);
                case Role.Count: return Get(SotorGravemootPreview.CountId);
                case Role.Wraith: return Get(SotorGravemootPreview.WraithId);
                case Role.Master: return Get(SotorGravemootPreview.MasterId);
                case Role.Vendor: return Get(VendorId);
                case Role.Champion: return Get(ChampionId);
                case Role.Kid: return KidIds.Select(Get).FirstOrDefault(c => c != null);
                case Role.Slave: return Pick(Slaves);
                case Role.NebChampion: return Get(SotorGravemootRound.NebChampionIds[_nebNext++ % SotorGravemootRound.NebChampionIds.Length]);
                case Role.NebGuard: return Get(NebGuardId);
                case Role.Guard: case Role.RestingGuard: return Get(GuardId);
                case Role.Merchant: return Get(MerchantId);
                case Role.Musician: return Skeleton(Get(MusicianId));
                case Role.Dancer: return Skeleton(Get(DancerId));
                case Role.Beggar: return Get(BeggarId);
                case Role.NebFolk: return Pick(NebFolk);
                case Role.SpiritHost: return Get(SotorSpectralDead.SpiritHostId);
                default: return Pick(UndeadFolk);
            }
        }

        private static CharacterObject Get(string id) => SotorGravemootPreview.Character(id);

        private static CharacterObject Pick(IEnumerable<(string Id, int Weight)> choices)
        {
            var loaded = choices.Select(c => (who: Get(c.Id), c.Weight)).Where(c => c.who != null).ToList();
            int total = loaded.Sum(c => c.Weight);
            if (total <= 0) return null;
            int roll = MBRandom.RandomInt(total);
            foreach (var c in loaded)
            {
                if (roll < c.Weight) return c.who;
                roll -= c.Weight;
            }
            return loaded[0].who;
        }

        private static CharacterObject Skeleton(CharacterObject troop)
        {
            int race = CampaignBehaviors.SotorUndeadLordsBehavior.RaceIndex();

            if (race < 0) try { race = TaleWorlds.Core.FaceGen.GetRaceOrDefault("sotor_undead"); } catch { }
            if (troop != null && race > 0) troop.Race = race;
            return troop;
        }

        private static string ActionSuffix(Role role)
        {
            switch (role)
            {
                case Role.Guard: case Role.NebGuard: case Role.NebChampion: case Role.RestingGuard: return "_guard";
                case Role.Beggar: return "_beggar";
                case Role.Kid: return "_child";
                case Role.Musician: return "_musician";
                case Role.Dancer: return "_dancer";
                default: return "_villager";
            }
        }

        private static bool IsGuard(Role role) => role == Role.Guard || role == Role.NebGuard || role == Role.NebChampion;

        private static bool IsCast(Role role) =>
            role == Role.Vash || role == Role.Neb || role == Role.ElderVampire || role == Role.Count || role == Role.Wraith
            || role == Role.Master || role == Role.Empty;

        private Agent Spawn(CharacterObject who, MatrixFrame frame, Role role)
        {
            Vec2 face = frame.rotation.f.AsVec2;
            if (face.LengthSquared < 0.01f) face = Vec2.Forward;
            bool guard = IsGuard(role);

            bool resting = role == Role.RestingGuard;
            var build = new AgentBuildData(new SimpleAgentOrigin(who))
                .Team(Mission.PlayerTeam)
                .InitialPosition(frame.origin + new Vec3(0f, 0f, 0.3f))
                .InitialDirection(face.Normalized())
                .NoHorses(true)
                .CivilianEquipment(!guard && !resting)
                .Controller(AgentControllerType.AI);
            bool ghost = role == Role.SpiritHost;
            if (ghost)
            {

                Equipment outfit = Unarmed(Outfit(who, true));
                if (outfit != null) build.Equipment(outfit);
                WithBody(build, who.GetBodyProperties(outfit, MBRandom.RandomInt(100000)));
            }
            else if (!who.IsHero && !IsCast(role))
            {
                Equipment outfit = resting ? Unarmed(Outfit(who, true)) : Outfit(who, guard);
                if (outfit != null) build.Equipment(outfit);
                if (role == Role.Dancer) WithBody(build, SotorMythicBaseMission.DancerBody(who));
                else if (role == Role.Slave) WithBody(build, YoungBody(who, outfit, MBRandom.RandomInt(100000)));
                else
                {

                    BodyProperties b = role == Role.Champion ? ChampionBody(who) : who.GetBodyProperties(outfit, MBRandom.RandomInt(100000));
                    int vampire = CampaignBehaviors.SotorMythicTransform.RaceIndex(CampaignBehaviors.SotorUndeadLordsBehavior.VampireRaceId);
                    if (role != Role.Champion && vampire > 0 && who.Race == vampire) b = MakeYoung(b, 22f);
                    WithBody(build, b);
                }
                Monster monster = null;
                try { monster = TaleWorlds.Core.FaceGen.GetMonsterWithSuffix(who.Race, role == Role.Kid ? "_child" : "_settlement"); } catch { }
                if (monster != null) build.Monster(monster);
                if (role == Role.Vendor) build.ClothingColor1(VendorColors.Item1).ClothingColor2(VendorColors.Item2);
                else if (!guard && !resting && role != Role.Musician && role != Role.Dancer)
                    build.ClothingColor1(VillagerColors[MBRandom.RandomInt(VillagerColors.Length)])
                         .ClothingColor2(VillagerColors[MBRandom.RandomInt(VillagerColors.Length)]);
            }
            Equipment armed = ArmedOutfit(who);
            if (armed != null) build.Equipment(armed);
            if (who.StringId == SotorGravemootPreview.CountId) build.BodyProperties(SotorGravemootPreview.CountFace(who));
            else if (who.StringId == SotorGravemootPreview.MasterId) build.BodyProperties(SotorGravemootPreview.MasterFace(who));

            if (role == Role.Champion) WithBody(build, ChampionBody(who));

            if (role == Role.Neb)
                build.ClothingColor1(SotorMythicBaseMission.VisitorRobeColor).ClothingColor2(SotorMythicBaseMission.VisitorTrimColor);
            Agent agent = Mission.SpawnAgent(build);

            try { agent.GetComponent<CampaignAgentComponent>()?.CreateAgentNavigator(); }
            catch (Exception ex) { SotorLog.Warn($"Gravemoot market: {who.StringId}'s navigator failed ({ex.GetType().Name}): {ex.Message}"); }
            if (ghost) Glide(agent);
            else SotorMythicBaseMission.GiveBandActions(agent, ActionSuffix(role));
            if (guard) Arm(agent);
            agent.FadeIn();
            return agent;
        }

        private static void Glide(Agent agent)
        {
            try
            {
                MBActionSet set = MBActionSet.GetActionSet(SotorSpiritHostGlideMissionLogic.ActionSetId);
                if (!set.IsValid) return;
                AnimationSystemData data = agent.Monster.FillAnimationSystemData(set, agent.Character.GetStepSize(), false);
                agent.SetActionSet(ref data);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot market: the Spirit Host's glide failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private const string VashBlade = "sotor_vc_weapon_sword_vampire_001", NebBlade = "aserai_noble_sword_2_t5";

        private const string ChampionBlade = "sotor_champion_greatsword";

        internal static Equipment ArmedOutfit(CharacterObject who)
        {
            string blade = who?.StringId == CampaignBehaviors.SotorMentorHeroes.VeiledLichId ? VashBlade
                : who?.StringId == CampaignBehaviors.SotorMentorDialogs.VisitingLichId ? NebBlade
                : who?.StringId == ChampionId ? ChampionBlade : null;
            return blade == null ? null : WithBlade(who, blade);
        }

        private static Equipment WithBlade(CharacterObject who, string bladeId)
        {
            ItemObject blade = MBObjectManager.Instance.GetObject<ItemObject>(bladeId);
            Equipment outfit = who.IsHero ? who.HeroObject.CivilianEquipment : who.FirstCivilianEquipment;
            if (blade == null || outfit == null)
            {
                SotorLog.Warn($"Gravemoot: {who.StringId} has no {bladeId} (item {(blade != null)}, outfit {(outfit != null)}).");
                return null;
            }
            for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot < EquipmentIndex.NumAllWeaponSlots; slot++)
            {
                if (outfit[slot].Item != blade) continue;
                SotorLog.Info($"Gravemoot: {who.StringId} carries {bladeId} already.");
                return null;
            }
            Equipment armed = outfit.Clone(false);
            for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot < EquipmentIndex.NumAllWeaponSlots; slot++)
            {
                if (!armed[slot].IsEmpty) continue;
                armed[slot] = new EquipmentElement(blade);
                SotorLog.Info($"Gravemoot: {who.StringId} carries {bladeId}.");
                return armed;
            }
            SotorLog.Warn($"Gravemoot: {who.StringId} has no free weapon slot for {bladeId}.");
            return null;
        }

        private static Equipment Unarmed(Equipment outfit)
        {
            if (outfit == null) return null;
            Equipment bare = outfit.Clone(false);
            for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot < EquipmentIndex.NumAllWeaponSlots; slot++)
                bare[slot] = EquipmentElement.Invalid;
            return bare;
        }

        private static Equipment Outfit(CharacterObject who, bool battle)
        {
            var civilian = battle ? new List<Equipment>() : who.CivilianEquipments.Where(e => e != null).ToList();
            var from = civilian.Count > 0 ? civilian : who.BattleEquipments.Where(e => e != null).ToList();
            return from.Count > 0 ? from[MBRandom.RandomInt(from.Count)] : null;
        }

        private static void Arm(Agent agent)
        {
            try
            {
                agent.SpawnEquipment.GetInitialWeaponIndicesToEquip(out EquipmentIndex main, out EquipmentIndex off, out bool _,
                    Equipment.InitialWeaponEquipPreference.Any);
                if (main != EquipmentIndex.None) agent.TryToWieldWeaponInSlot(main, Agent.WeaponWieldActionType.Instant, true);
                if (off != EquipmentIndex.None) agent.TryToWieldWeaponInSlot(off, Agent.WeaponWieldActionType.Instant, true);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot market: {agent.Character?.StringId} could not take up his weapons ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private const int ChampionSeed = 3030, ChampionSeedTries = 40;

        internal static BodyProperties ChampionBody(CharacterObject who)
        {
            MBBodyProperty range = who.BodyPropertyRange;
            BodyProperties body = who.GetBodyProperties(null, ChampionSeed);
            try
            {
                FaceGenerationParams face = FaceGenerationParams.Create();
                int seed = ChampionSeed;
                for (int t = 0; t < ChampionSeedTries; t++, seed++)
                {
                    body = TaleWorlds.Core.FaceGen.GetRandomBodyProperties(who.Race, who.IsFemale, who.GetBodyPropertiesMin(true),
                        who.GetBodyPropertiesMax(true), 0, seed, range?.HairTags, range?.BeardTags, range?.TattooTags, 0f);
                    face = FaceGenerationParams.Create();
                    MBBodyProperties.GetParamsFromKey(ref face, body, false, false);
                    if (face.CurrentBeard > 0) break;
                }
                face.HeightMultiplier = ChampionHeight;
                MBBodyProperties.ProduceNumericKeyWithParams(face, false, false, ref body);
                body = new BodyProperties(new DynamicBodyProperties(ChampionAge, ChampionWeight, ChampionBuild), body.StaticProperties);
                if (!_championLogged)
                {
                    _championLogged = true;
                    SotorLog.Info($"Gravemoot market: the champion's body, seed {seed}, beard {face.CurrentBeard}, height {face.HeightMultiplier:0.00}.");
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot market: the champion's body failed ({ex.GetType().Name}): {ex.Message}");
            }
            return body;
        }

        private void PlaceYou()
        {
            Agent you = Agent.Main;
            GameEntity arrow = Mission.Scene.FindEntityWithTag(PlayerMarker);
            if (you == null || arrow == null) return;
            MatrixFrame frame = arrow.GetGlobalFrame();
            you.TeleportToPosition(frame.origin + new Vec3(0f, 0f, 0.3f));
            Vec2 face = frame.rotation.f.AsVec2;
            if (face.LengthSquared > 0.01f)
            {
                face = face.Normalized();
                you.LookDirection = new Vec3(face.x, face.y, 0f);
            }
        }

        private void StandMort(Team team)
        {
            var mort = Get(CampaignBehaviors.SotorMentorDialogs.LichId);
            if (mort == null)
            {
                SotorLog.Warn("Gravemoot market: Mordecai's character is not loaded.");
                return;
            }
            GameEntity arrow = Mission.Scene.FindEntityWithTag(MortMarker);
            MatrixFrame frame;
            if (arrow != null) frame = arrow.GetGlobalFrame();
            else
            {
                Mat3 rotation = Mat3.Identity;
                rotation.RotateAboutUp(MortTurn);
                frame = new MatrixFrame(rotation, MortSpot);
            }
            Mort = Spawn(mort, frame, Role.Empty);
            SotorLog.Info($"Gravemoot market: Mordecai at {(arrow != null ? MortMarker : "his spot in the scene file")} ({frame.origin.x:0.0}, {frame.origin.y:0.0}).");
        }

        private const string ServantLichMarker = "sp_gravemoot_servant_lich";
        private static readonly Vec3 ServantLichSpot = new Vec3(872.6f, 514.65f, 8.0f);
        private const float ServantLichTurn = 1.98f;

        internal static bool ServantLichDue => CampaignBehaviors.SotorServantCompanion.IsLesserLich && CampaignBehaviors.SotorServant.CompanionAtBroom;

        private void StandServantLich()
        {
            if (!ServantLichDue) return;
            Hero hero = CampaignBehaviors.SotorServant.Find();
            if (hero?.CharacterObject == null) return;
            CampaignBehaviors.SotorServant.ApplyName(hero);
            GameEntity arrow = Mission.Scene.FindEntityWithTag(ServantLichMarker);
            MatrixFrame frame;
            if (arrow != null) frame = arrow.GetGlobalFrame();
            else
            {
                Mat3 rotation = Mat3.Identity;
                rotation.RotateAboutUp(ServantLichTurn);
                frame = new MatrixFrame(rotation, ServantLichSpot);
            }
            ServantLich = Spawn(hero.CharacterObject, frame, Role.Empty);
            Vec2 f = frame.rotation.f.AsVec2;
            f = f.LengthSquared < 0.01f ? Vec2.Forward : f.Normalized();
            var wp = new WorldPosition(Mission.Scene, frame.origin);
            ServantLich.SetScriptedPositionAndDirection(ref wp, f.RotationInRadians, false, Agent.AIScriptedFrameFlags.None);
            SotorLog.Info($"Gravemoot market: '{hero.Name}' sneaked in, by the juice stall at {(arrow != null ? ServantLichMarker : "his spot")} "
                          + $"({frame.origin.x:0.0}, {frame.origin.y:0.0}).");
        }

        private void ShutDoors()
        {
            int shut = 0;
            foreach (UsableMachine machine in Mission.MissionObjects.OfType<UsableMachine>())
            {
                string name = machine.GameEntity.Name ?? "";
                if (!(machine is Passage) && !name.Contains("door") && !name.Contains("gate")) continue;
                if (machine.StandingPoints == null) continue;
                foreach (StandingPoint point in machine.StandingPoints)
                {
                    point.IsDisabledForPlayers = true;
                    shut++;
                }
            }
            SotorLog.Info($"Gravemoot market: {shut} door use point(s) shut.");
        }

        private void SetBandSongs()
        {
            var all = MBObjectManager.Instance.GetObjectTypeList<SettlementMusicData>();
            var songs = all.Where(t => t != null && t.StringId == BandSong).ToList();
            if (songs.Count == 0)
            {
                SotorLog.Warn($"Gravemoot market: the song {BandSong} is not loaded; the band plays {BandSongFallback}.");
                songs = all.Where(t => t != null && t.StringId == BandSongFallback).ToList();
            }
            if (songs.Count == 0)
            {
                SotorLog.Warn($"Gravemoot market: the song {BandSongFallback} is not loaded either; the band stays quiet.");
                return;
            }
            int bands = 0;
            foreach (MusicianGroup band in Mission.MissionObjects.OfType<MusicianGroup>())
            {
                if (!InMarket(band.GameEntity.GlobalPosition)) continue;
                band.SetPlayList(songs);
                _bands.Add(band);
                bands++;
                SotorLog.Info($"Gravemoot market: a band at ({band.GameEntity.GlobalPosition.x:0.0}, {band.GameEntity.GlobalPosition.y:0.0}), "
                              + $"{band.StandingPoints.OfType<PlayMusicPoint>().Count()} music points, songs {string.Join(", ", songs.Select(s => s.StringId))}.");
            }
            if (bands == 0) SotorLog.Warn("Gravemoot market: no band (MusicianGroup) in the market.");
        }

        private static readonly (float x, float y, string sound)[] CrowdNoise =
        {
            (871f, 512f, "event:/mission/ambient/area/market"), (871f, 512f, "event:/mission/ambient/detail/marketplace"),
            (870f, 528f, "event:/mission/ambient/area/market"),
            (877f, 543f, "event:/mission/ambient/area/market"), (877f, 543f, "event:/mission/ambient/detail/marketplace"),
        };

        private readonly List<SoundEvent> _noise = new List<SoundEvent>();

        private void StartCrowdNoise()
        {
            foreach (var (x, y, sound) in CrowdNoise)
            {
                int id = SoundEvent.GetEventIdFromString(sound);
                if (id < 0)
                {
                    SotorLog.Warn($"Gravemoot market: the sound {sound} is not registered.");
                    continue;
                }
                var at = new Vec3(x, y, 0f);
                at.z = Mission.Scene.GetGroundHeightAtPosition(at) + 1.5f;
                SoundEvent noise = SoundEvent.CreateEvent(id, Mission.Scene);
                noise.SetPosition(at);
                noise.Play();
                _noise.Add(noise);
            }
            SotorLog.Info($"Gravemoot market: the crowd's noise from {_noise.Count} emitter(s).");
        }

        private void KeepNoise()
        {
            foreach (SoundEvent noise in _noise)
                if (noise != null && noise.IsValid && !noise.IsPlaying()) noise.Play();
        }

        private void StopNoise()
        {
            foreach (SoundEvent noise in _noise)
                try { if (noise != null && noise.IsValid) noise.Stop(); } catch { }
            _noise.Clear();
        }

        private readonly List<MusicianGroup> _bands = new List<MusicianGroup>();
        private readonly HashSet<SoundEvent> _widened = new HashSet<SoundEvent>();
        private static readonly HarmonyLib.AccessTools.FieldRef<MusicianGroup, SoundEvent> BandTrack =
            HarmonyLib.AccessTools.FieldRefAccess<MusicianGroup, SoundEvent>("_trackEvent");
        private bool _bandLogged;

        private void WidenBandSound()
        {
            foreach (MusicianGroup band in _bands)
            {
                SoundEvent track = BandTrack(band);
                if (track == null || !track.IsValid || _widened.Contains(track)) continue;
                _widened.Add(track);
                Vec3 was = track.GetEventMinMaxDistance();
                track.SetEventMinMaxDistance(new Vec3(BandFullVolume, BandFadeOut, was.z));
                if (_bandLogged) continue;
                _bandLogged = true;
                Vec3 now = track.GetEventMinMaxDistance();
                SotorLog.Info($"Gravemoot market: the band's song fall-off ({was.x:0.0}, {was.y:0.0}) -> ({now.x:0.0}, {now.y:0.0}) m.");
            }
        }

        private void KeepPlaced(float dt)
        {

            if (Talking) return;
            _check += dt;
            if (_check < 1f) return;
            float step = _check;
            _check = 0f;
            foreach (var (agent, point) in _placed)
            {
                if (agent == null || !agent.IsActive()) continue;
                if (agent.CurrentlyUsedGameObject != point && !point.HasUser)
                {
                    try
                    {

                        SotorGravemootPreview.WalkThenSit(agent, point, _walkingToSpot);
                    }
                    catch (Exception ex)
                    {
                        SotorLog.Warn($"Gravemoot market: {agent.Character?.StringId} could not take its spot again ({ex.GetType().Name}): {ex.Message}");
                    }
                    continue;
                }
                Try("a spot's animation", () => Unstick(agent, point, step));
            }
            Try("Vash's seat", LiftVash);
            Try("the crowd's noise", KeepNoise);
            Try("the Carousing Lich's drink", () => KeepDrinking(step));
            Try("the patrols", () => WalkPatrols(step));
        }

        private readonly Dictionary<Agent, float> _walkingToSpot = new Dictionary<Agent, float>();

        private static bool IsStanding(string action) => string.IsNullOrEmpty(action) || action == "act_stand_1";

        private int _forced;
        private readonly HashSet<Agent> _working = new HashSet<Agent>();

        private void Unstick(Agent agent, StandingPoint point, float step)
        {
            if (_ghosts.Contains(agent)) return;
            if (!(point is AnimationPoint spot) || spot is ChairUsePoint || spot is PlayMusicPoint || agent.CurrentlyUsedGameObject != point) return;
            string wanted = !IsStanding(spot.PairLoopStartAction) ? spot.PairLoopStartAction : spot.LoopStartAction;
            if (IsStanding(wanted)) return;
            ActionIndexCache playing = agent.GetCurrentAction(0);
            ActionIndexCache wantedAction = ActionIndexCache.Create(wanted);
            bool own = playing == wantedAction
                       || (!IsStanding(spot.LoopStartAction) && playing == ActionIndexCache.Create(spot.LoopStartAction))
                       || (!string.IsNullOrEmpty(spot.ArriveAction) && playing == ActionIndexCache.Create(spot.ArriveAction));

            if (_working.Contains(agent)) return;
            if (own)
            {
                if (!_stuck.TryGetValue(agent, out var s) || s.tries < 2) _working.Add(agent);
                _stuck.Remove(agent);
                return;
            }
            _stuck.TryGetValue(agent, out var state);
            state.since += step;
            if (state.since < SpotGrace)
            {
                _stuck[agent] = state;
                return;
            }
            MatrixFrame frame = point.GameEntity.GetGlobalFrame();
            if (state.tries == 0)
            {
                agent.TeleportToPosition(frame.origin);
                Vec2 face = frame.rotation.f.AsVec2;
                if (face.LengthSquared > 0.01f)
                {
                    face = face.Normalized();
                    agent.LookDirection = new Vec3(face.x, face.y, 0f);
                }
                _stuck[agent] = (0f, 1);
                return;
            }
            agent.SetActionChannel(0, wantedAction, true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, MBRandom.RandomFloat * 0.5f, false, -0.2f, 0, true);
            if (state.tries == 1 && !string.IsNullOrEmpty(spot.RightHandItem))
            {
                try { agent.AddSynchedPrefabComponentToBone(spot.RightHandItem, agent.AgentVisuals.GetRealBoneIndex(spot.RightHandItemBone)); }
                catch (Exception ex) { SotorLog.Warn($"Gravemoot market: the {spot.RightHandItem} in hand failed ({ex.GetType().Name}): {ex.Message}"); }
            }
            if (state.tries == 1 && _forced++ < 12)
                SotorLog.Info($"Gravemoot market: {agent.Character?.StringId} at {Describe(point)} did not start; {wanted} played on him.");
            _stuck[agent] = (0f, 2);
        }

        private void KeepDrinking(float step)
        {
            if (_neb == null || !_neb.IsActive() || _neb.CurrentlyUsedGameObject != _nebSeat) return;
            if (_nebSeat is AnimationPoint sat && !sat.IsArriveActionFinished) return;
            ActionIndexCache drink = ActionIndexCache.Create(CarouseAction);
            if (_neb.GetCurrentAction(0) == drink)
            {
                _nebSince = 0f;
                return;
            }
            _nebSince += step;
            if (_nebSince < SpotGrace * 2f) return;
            _nebSince = 0f;
            _neb.SetActionChannel(0, drink, true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
            if (_nebMug) return;
            _nebMug = true;
            try { _neb.AddSynchedPrefabComponentToBone(CarouseMug, _neb.AgentVisuals.GetRealBoneIndex(HumanBone.ItemR)); }
            catch (Exception ex) { SotorLog.Warn($"Gravemoot market: the Carousing Lich's mug failed ({ex.GetType().Name}): {ex.Message}"); }
            SotorLog.Info("Gravemoot market: the Carousing Lich's seat did not start his drink; played on him, the mug in hand.");
        }

        private int _vashLifts;

        private void LiftVash()
        {
            if (_vash == null || !_vash.IsActive() || _vash.CurrentlyUsedGameObject != _vashSeat) return;
            if (_vashSeat is AnimationPoint seat && !seat.IsArriveActionFinished) return;
            float seatZ = _vashSeat.GameEntity.GlobalPosition.z;
            Vec3 at = _vash.Position;
            if (at.z >= seatZ + VashLift - 0.03f) return;
            _vash.TeleportToPosition(new Vec3(at.x, at.y, seatZ + VashLift));
            if (++_vashLifts == 1 || _vashLifts % 30 == 0)
                SotorLog.Info($"Gravemoot market: Vash lifted {VashLift:0.00} m on her sofa ({_vashLifts} lift(s) so far; z was {at.z:0.00}).");
        }

        private void StartPatrols()
        {
            var who = Get(GuardId);
            if (who == null)
            {
                SotorLog.Warn($"Gravemoot market: no character {GuardId}; no patrols.");
                return;
            }
            foreach (PatrolArea route in Mission.MissionObjects.OfType<PatrolArea>().ToList())
            {
                if (!InMarket(route.GameEntity.GlobalPosition) || route.StandingPoints == null) continue;
                var ends = route.StandingPoints.Select(p => p.GameEntity.GlobalPosition).ToList();
                if (ends.Count < 2) continue;
                Vec3 toward = ends[1] - ends[0];
                Mat3 rotation = Mat3.Identity;
                rotation.RotateAboutUp(MathF.Atan2(-toward.x, toward.y));
                Agent guard = Spawn(who, new MatrixFrame(rotation, ends[0]), Role.Guard);
                try { guard.SetMaximumSpeedLimit(1.1f, false); } catch { }
                _patrols.Add(new Patrol { Guard = guard, Ends = ends, Next = 1, Wait = MBRandom.RandomFloatRanged(2f, 8f) });
                SotorLog.Info($"Gravemoot market: a patrol from ({ends[0].x:0.0}, {ends[0].y:0.0}) to ({ends[1].x:0.0}, {ends[1].y:0.0}).");
            }
        }

        private void WalkPatrols(float step)
        {
            foreach (Patrol patrol in _patrols)
            {
                Agent guard = patrol.Guard;
                if (guard == null || !guard.IsActive()) continue;
                Vec3 target = patrol.Ends[patrol.Next];
                if (patrol.Wait > 0f)
                {
                    patrol.Wait -= step;
                    if (patrol.Wait <= 0f)
                    {
                        var to = new WorldPosition(Mission.Scene, target);
                        guard.SetScriptedPosition(ref to, false, (Agent.AIScriptedFrameFlags)0);
                    }
                    continue;
                }
                if (guard.Position.AsVec2.Distance(target.AsVec2) > PatrolArrived) continue;
                guard.DisableScriptedMovement();
                patrol.Next = (patrol.Next + 1) % patrol.Ends.Count;
                patrol.Wait = MBRandom.RandomFloatRanged(PatrolWaitMin, PatrolWaitMax);
            }
        }
    }

    [ViewCreatorModule]
    public class SotorGravemootMarketViewCreator
    {
        [ViewMethod(SotorGravemootMarket.MissionName)]
        public static TaleWorlds.MountAndBlade.View.MissionViews.MissionView[] OpenMarket(Mission mission)
        {
            return new TaleWorlds.MountAndBlade.View.MissionViews.MissionView[]
            {
                new SandBox.View.Missions.MissionCampaignView(),
                new SandBox.View.Missions.MissionConversationCameraView(),
                SandBox.View.SandBoxViewCreator.CreateMissionConversationView(mission),
                new SandBox.View.Missions.MissionSingleplayerViewHandler(),
                TaleWorlds.MountAndBlade.View.ViewCreator.CreateMissionSingleplayerEscapeMenu(CampaignOptions.IsIronmanMode),
                TaleWorlds.MountAndBlade.View.ViewCreator.CreateOptionsUIHandler(),
                TaleWorlds.MountAndBlade.View.ViewCreator.CreateMissionAgentStatusUIHandler(mission),
                TaleWorlds.MountAndBlade.View.ViewCreator.CreateMissionLeaveView(),

                new TaleWorlds.MountAndBlade.View.MissionViews.Sound.MusicSilencedMissionView(),
                new SotorRestlessBannersView(),
            };
        }

        internal const string QuietTourName = "SotorGravemootQuietTour";

        [ViewMethod(QuietTourName)]
        public static TaleWorlds.MountAndBlade.View.MissionViews.MissionView[] OpenQuietTour(Mission mission)
        {
            return new TaleWorlds.MountAndBlade.View.MissionViews.MissionView[]
            {
                TaleWorlds.MountAndBlade.View.ViewCreator.CreateMissionSingleplayerEscapeMenu(CampaignOptions.IsIronmanMode),
                TaleWorlds.MountAndBlade.View.ViewCreator.CreateOptionsUIHandler(),
                TaleWorlds.MountAndBlade.View.ViewCreator.CreateMissionAgentStatusUIHandler(mission),
                TaleWorlds.MountAndBlade.View.ViewCreator.CreateMissionLeaveView(),
                new TaleWorlds.MountAndBlade.View.MissionViews.Sound.MusicSilencedMissionView(),
                new SotorRestlessBannersView(),
            };
        }
    }

    public class SotorRestlessBannersView : TaleWorlds.MountAndBlade.View.MissionViews.MissionView
    {
        private const string BannerTag = "bd_banner_b";

        public override void AfterStart()
        {
            base.AfterStart();
            try
            {
                List<GameEntity> banners = Mission.Scene?.FindEntitiesWithTag(BannerTag).ToList() ?? new List<GameEntity>();
                if (banners.Count == 0) return;
                Banner banner = (CampaignBehaviors.SotorRestlessDeadBehavior.RestlessClan
                    ?? Clan.FindFirst(c => c.StringId == CampaignBehaviors.SotorRestlessDeadBehavior.ClanId))?.Banner;
                if (banner == null)
                {
                    SotorLog.Warn("Gravemoot banners: no Restless Dead clan, the banners stay plain.");
                    return;
                }
                var info = TaleWorlds.MountAndBlade.View.Tableaus.Thumbnails.BannerDebugInfo.CreateManual(GetType().Name);
                TaleWorlds.MountAndBlade.View.BannerVisualExtensions.GetTableauTextureLarge(banner, info, tex => Paint(banners, tex));
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot banners: painting failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void Paint(List<GameEntity> banners, Texture tex)
        {
            int painted = 0;
            foreach (GameEntity entity in banners)
            {
                Mesh mesh = entity?.GetFirstMesh();
                if (mesh == null) continue;
                Material material = mesh.GetMaterial().CreateCopy();
                material.SetTexture(Material.MBTextureType.DiffuseMap2, tex);
                uint flag = (uint)material.GetShader().GetMaterialShaderFlagMask("use_tableau_blending", true);
                material.SetShaderFlags(material.GetShaderFlags() | flag);
                mesh.SetMaterial(material);
                painted++;
            }
            SotorLog.Info($"Gravemoot banners: {painted} of {banners.Count} fly the Restless Dead's banner.");
        }
    }

    public static class SotorGravemootResultCommand
    {
        private const string Usage = "Usage: sotor.gravemoot_result <you|vash|neb> (who won the final) [rocks: you took Nebby's magic rocks] [giant: you slew the troll, his club yours].";
        private const string GiantClub = "sotor_greenskin_weapon_club_troll_001_human";

        [CommandLineFunctionality.CommandLineArgumentFunction("gravemoot_result", "sotor")]
        public static string ShowResult(List<string> args)
        {
            if (!CampaignCheats.CheckCheatUsage(ref CampaignCheats.ErrorType)) return CampaignCheats.ErrorType;
            if (Campaign.Current == null) return "Load a campaign first.";
            if (Mission.Current != null) return "Leave the current scene first (run this from the campaign map).";
            string pick = args != null && args.Count > 0 ? args[0].ToLowerInvariant() : "";
            SotorGravemootMarket.Result result = pick == "you" ? SotorGravemootMarket.Result.YouWon
                : pick == "vash" ? SotorGravemootMarket.Result.VashWon
                : pick == "neb" ? SotorGravemootMarket.Result.NebWon
                : SotorGravemootMarket.Result.None;
            if (result == SotorGravemootMarket.Result.None) return Usage;
            bool rocks = args.Skip(1).Any(a => string.Equals(a, "rocks", StringComparison.OrdinalIgnoreCase));
            bool giant = args.Skip(1).Any(a => string.Equals(a, "giant", StringComparison.OrdinalIgnoreCase));
            SotorGravemootMarket.PendingResult = result;
            SotorGravemootMarket.PendingRocks = rocks;
            SotorGravemootMarket.PendingGiant = giant ? GiantClub : null;
            SotorGravemootMarket.Open();
            return "The Gravemoot's market after the final: " + result + (rocks ? ", Nebby's rocks yours to keep (talk to him)" : "")
                   + (giant && result == SotorGravemootMarket.Result.YouWon ? ", the giant slain by you" : "") + ".";
        }
    }
}
