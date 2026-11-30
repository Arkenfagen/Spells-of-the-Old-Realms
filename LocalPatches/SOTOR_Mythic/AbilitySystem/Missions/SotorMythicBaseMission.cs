using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using SandBox;
using SandBox.Conversation.MissionLogics;
using SandBox.Missions.MissionLogics;
using SandBox.Objects;
using SandBox.Objects.AnimationPoints;
using SandBox.Objects.Usables;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.AgentOrigins;
using TaleWorlds.CampaignSystem.SceneInformationPopupTypes;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.InputSystem;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.Source.Missions;
using TaleWorlds.MountAndBlade.Source.Missions.Handlers;
using TaleWorlds.MountAndBlade.View;
using TaleWorlds.MountAndBlade.View.MissionViews;
using TaleWorlds.ObjectSystem;

namespace SOTOR.AbilitySystem.Missions
{

    public class SotorMythicBaseMission : MissionLogic
    {
        public sealed class Base
        {
            public readonly string Scene;
            public readonly Vec3 PlayerSpawn;
            public readonly Vec3 MentorSpot;
            public readonly string MentorId;
            public readonly bool OwnAtmosphere;

            public readonly Func<bool> FightPossible;

            public readonly Func<bool> MentorHere;

            public Base(string scene, Vec3 playerSpawn, Vec3 mentorSpot, string mentorId, bool ownAtmosphere = false,
                Func<bool> fightPossible = null, Func<bool> mentorHere = null)
            {
                Scene = scene;
                PlayerSpawn = playerSpawn;
                MentorSpot = mentorSpot;
                MentorId = mentorId;
                OwnAtmosphere = ownAtmosphere;
                FightPossible = fightPossible;
                MentorHere = mentorHere;
            }
        }

        private static CampaignBehaviors.SotorMythicPathBehavior Paths => CampaignBehaviors.SotorMythicPathBehavior.Current;

        private static readonly Vec3 LichByTheChalice = new Vec3(514.03f, 540.48f, 20.45f);

        public static readonly Base GraveyardLich = new Base(SotorProvingGroundMission.Graveyard.Scene,
            SotorProvingGroundMission.Graveyard.PlayerSpot, LichByTheChalice,
            CampaignBehaviors.SotorMentorDialogs.LichId, true,
            () => Paths != null && Paths.Step == CampaignBehaviors.SotorPathStep.Called,
            () => Paths != null && Paths.LichAtGraveyard);

        public static readonly Base GraveyardVampire = new Base(SotorProvingGroundMission.Graveyard.Scene,
            SotorProvingGroundMission.Graveyard.PlayerSpot, LichByTheChalice,
            CampaignBehaviors.SotorMentorDialogs.VampireId, true,
            () => Paths != null && Paths.Step == CampaignBehaviors.SotorPathStep.Called);

        public static readonly Base Sanctum = new Base("sotor_hidden_sanctum",
            new Vec3(82.068f, 38.227f, 0.145f), new Vec3(89.727f, 51.805f, -0.019f), CampaignBehaviors.SotorMentorDialogs.LichId,
            false, null, () => Paths != null && Paths.LichHereInSanctum);

        private static bool RitualRoomLich => Paths != null && Paths.LichInRitualRoom;
        private const string MainRoomSpawn = "sp_lich_main_room", RitualRoomSpawn = "sp_lich_ritual_room";

        public static readonly Base Lair = new Base("sotor_vampire_keep",
            new Vec3(29.260f, 66.993f, 21.457f), new Vec3(25.578f, 67.013f, 21.448f), CampaignBehaviors.SotorMentorDialogs.VampireId,
            false,
            () => Paths != null && Paths.Path == CampaignBehaviors.SotorPath.Vampire
                  && Paths.Step == CampaignBehaviors.SotorPathStep.Accepted
                  && Paths.Stage == CampaignBehaviors.SotorMythicPathBehavior.BloodDuel);

        private readonly Base _base;

        public bool IsLichGraveyard => _base == GraveyardLich;
        private Agent _player;
        private Agent _mentor;

        private readonly bool _preview;
        private readonly bool _previewVisitor;

        public sealed class PreviewState
        {
            public readonly bool DoorsOpen, PhylacteryActive, LichInRitualRoom, Visitor;

            public PreviewState(bool doorsOpen, bool phylacteryActive, bool lichInRitualRoom, bool visitor)
            {
                DoorsOpen = doorsOpen;
                PhylacteryActive = phylacteryActive;
                LichInRitualRoom = lichInRitualRoom;
                Visitor = visitor;
            }

            public override string ToString() =>
                $"doors {(DoorsOpen ? "open" : "closed")}, phylactery {(PhylacteryActive ? "active" : "dormant")}, "
                + $"lich in the {(LichInRitualRoom ? "ritual room" : "main room")}{(Visitor ? ", the Visiting Lich" : "")}";
        }

        private readonly PreviewState _state;

        public SotorMythicBaseMission(Base b, bool preview = false, bool withVisitor = false, PreviewState state = null)
        {
            _base = b;
            _state = state;
            _preview = preview || state != null;
            _previewVisitor = state != null ? state.Visitor : withVisitor;
        }

        public static bool PreviewNow { get; private set; }

        public override void AfterStart()
        {
            base.AfterStart();
            PreviewNow = _preview;
            _testClub = TestClubVisit && _base == Sanctum && !_preview;
            TestClubVisit = false;
            EndWeddingState();

            CampaignBehaviors.SotorMentorDuel.ClearRequest();
            _walkBackAsked = false;

            if (_base == GraveyardLich || _base == GraveyardVampire)
            {
                try { Mission.Scene.SetAtmosphereWithName(CampaignBehaviors.SotorGraveyardBehavior.NightAtmosphere); }
                catch (Exception ex) { SotorLog.Warn($"Mythic base: the graveyard's night atmosphere failed ({ex.GetType().Name}): {ex.Message}"); }
            }
            try
            {
                Mission.SetMissionMode(MissionMode.StartUp, true);
                Mission.IsInventoryAccessible = false;
                Team team = Mission.Teams.Add(BattleSideEnum.Defender, Hero.MainHero.MapFaction.Color, Hero.MainHero.MapFaction.Color2);
                Mission.PlayerTeam = team;

                bool armed = false;
                try { armed = _base.FightPossible?.Invoke() == true; } catch { }

                Vec2 toMentor = (_base.MentorSpot.AsVec2 - _base.PlayerSpawn.AsVec2);
                Vec2 facing = toMentor.LengthSquared > 0.01f ? toMentor.Normalized() : Vec2.Forward;

                Vec3 playerAt = _base.PlayerSpawn;
                Vec2 playerFace = facing;
                bool waking = WakeInPool && _base == Sanctum && !_preview;
                WakeInPool = false;
                if (waking)
                {
                    playerAt = BloodPoolCentre;
                    Vec2 toPhylactery = PhylacteryAt - BloodPoolCentre.AsVec2;
                    playerFace = toPhylactery.LengthSquared > 0.01f ? toPhylactery.Normalized() : Vec2.Side;
                    _poolCheck = PoolCheckAfter;
                    SotorLog.Info("Mythic base: the lich, dead in battle, wakes in the pool of blood.");
                }
                _player = Mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(CharacterObject.PlayerCharacter))
                    .Team(team)
                    .InitialPosition(playerAt + new Vec3(0f, 0f, 0.3f))
                    .InitialDirection(playerFace)
                    .NoHorses(true)
                    .CivilianEquipment(!armed)
                    .Controller(AgentControllerType.Player));
                _player.FadeIn();

                if (_base.MentorId == CampaignBehaviors.SotorMentorDialogs.LichId) CampaignBehaviors.SotorMentorHeroes.Lich();

                if (_base.MentorId == CampaignBehaviors.SotorMentorDialogs.VampireId) CampaignBehaviors.SotorMentorHeroes.Elder();
                var mentor = MentorCharacter;
                bool here = true;
                try { here = _preview || _testClub || _base.MentorHere == null || _base.MentorHere(); } catch { }
                if (!here) mentor = null;
                if (_base == Sanctum) SetRoomStates();

                if (_base == Sanctum) SetCourtState(false);
                if (mentor != null)
                {
                    Vec3 mentorAt = _base.MentorSpot + new Vec3(0f, 0f, 0.3f);
                    Vec2 mentorFace = -facing;

                    bool inRitualRoom = !_testClub && (_state != null ? _state.LichInRitualRoom : !_preview && RitualRoomLich);
                    bool ritual = _base == Sanctum && inRitualRoom && AtSpawnPoint(RitualRoomSpawn, ref mentorAt, ref mentorFace);

                    bool visitor = _base == Sanctum && !ritual && (_preview ? _previewVisitor : _testClub || VisitorComes());

                    bool bookDown = _base == Sanctum && !ritual && !visitor && !_preview && Paths != null && Paths.LichStandsWithoutBook
                                    && AtSpawnPoint(MainRoomSpawn, ref mentorAt, ref mentorFace);
                    bool placed = _base == Sanctum && !ritual && !bookDown && (visitor ? BuildReadingCorner() : BuildReadingSpot(mentorFace));
                    if (placed) SeatSpawn(LichSeat, ref mentorAt, ref mentorFace);
                    var mentorData = new AgentBuildData(new SimpleAgentOrigin(mentor))
                        .Team(team)
                        .InitialPosition(mentorAt)
                        .InitialDirection(mentorFace)
                        .NoHorses(true)
                        .CivilianEquipment(!armed);

                    if (!armed && _base.MentorId == CampaignBehaviors.SotorMentorDialogs.LichId && _base != GraveyardLich)
                    {
                        Equipment unarmed = mentor.FirstCivilianEquipment?.Clone(true);
                        if (unarmed != null) mentorData.Equipment(unarmed);
                    }
                    _mentor = Mission.SpawnAgent(mentorData);
                    _mentor.FadeIn();
                    if (placed) Seat(_mentor, LichSeat, reading: !visitor);
                    LichReadingNow = placed && !visitor;
                    if (bookDown) SetPose(BookDownPose);
                    if (visitor) ShowVisitor(team, facing, placed);
                }
                if (_base == Sanctum && _visitor == null) PutAwayClubTable();
                if (_base == Sanctum) PlaceLichRug();
                if (_visitor != null) EnableTablut();
                SotorLog.Info($"Mythic base: {_base.Scene}, the player at ({_base.PlayerSpawn.x:0.0}, {_base.PlayerSpawn.y:0.0}), "
                              + $"{_base.MentorId} at ({_base.MentorSpot.x:0.0}, {_base.MentorSpot.y:0.0}){(mentor == null ? " MISSING" : "")}"
                              + $"{(armed ? ", armed (a fight can be chosen)" : "")}.");
            }
            catch (Exception ex)
            {
                SotorLog.Error($"Mythic base: {_base?.Scene} failed to start: {ex.GetType().Name}: {ex.Message}");
            }
        }

        private CharacterObject MentorCharacter => TaleWorlds.ObjectSystem.MBObjectManager.Instance.GetObject<CharacterObject>(_base.MentorId);

        private GameEntity FindNamed(string name)
        {
            GameEntity found = null;
            try { found = Mission.Scene.FindEntityWithName(name); } catch { }
            if (found != null) return found;
            foreach (var e in SceneEntities())
                if (e != null && e.Name == name) return e;
            return null;
        }

        private GameEntity FindSpot(string name)
        {
            GameEntity found = null;
            try { found = Mission.Scene.FindEntityWithTag(name); } catch { }
            return found ?? FindNamed(name);
        }

        private bool AtSpawnPoint(string name, ref Vec3 at, ref Vec2 face)
        {
            GameEntity spawn = FindNamed(name);
            if (spawn == null)
            {
                SotorLog.Warn($"Mythic base: no {name} in {_base.Scene}; the Ancient Lich stands at his usual spot.");
                return false;
            }
            MatrixFrame frame = spawn.GetGlobalFrame();
            at = frame.origin + new Vec3(0f, 0f, 0.3f);
            Vec2 f = frame.rotation.f.AsVec2;
            if (f.LengthSquared > 0.01f) face = f.Normalized();
            SotorLog.Info($"Mythic base: the Ancient Lich stands at {name} ({frame.origin.x:0.00}, {frame.origin.y:0.00}, {frame.origin.z:0.00}).");
            return true;
        }

        private const string DoorPrefix = "ritual_room_door_";
        private const string PhylacteryActive = "sotor_phylactery_active", PhylacteryDormant = "sotor_phylactery_inactive";
        private static readonly string[] RoomPieces =
        {
            PhylacteryActive, PhylacteryDormant, DoorPrefix + "left_open", DoorPrefix + "right_open",
            DoorPrefix + "left_closed", DoorPrefix + "right_closed",
        };

        private IEnumerable<GameEntity> RoomPieceEntities()
        {
            var found = new HashSet<GameEntity>();
            foreach (string tag in RoomPieces)
            {
                try
                {
                    foreach (var e in Mission.Scene.FindEntitiesWithTag(tag))
                        if (e != null) found.Add(e);
                }
                catch { }
            }
            foreach (var e in SceneEntities())
            {
                string name = e?.Name;
                if (!string.IsNullOrEmpty(name) && (name.StartsWith(DoorPrefix) || name == PhylacteryActive || name == PhylacteryDormant))
                    found.Add(e);
            }
            return found;
        }

        private void SetRoomStates()
        {
            try
            {
                bool open = _state != null ? _state.DoorsOpen : Paths != null && Paths.ChamberOpen;
                bool risen = _state != null ? _state.PhylacteryActive
                    : Paths != null && Paths.Path == CampaignBehaviors.SotorPath.Lich && Paths.Step == CampaignBehaviors.SotorPathStep.Risen;
                if (_state != null) SotorLog.Info($"Mythic base: a Sanctum preview: {_state}.");
                var shown = new List<string>();
                var hidden = new List<string>();
                foreach (var e in RoomPieceEntities())
                {
                    string name = e?.Name;
                    if (string.IsNullOrEmpty(name)) continue;
                    bool show;
                    if (name.StartsWith(DoorPrefix) && name.EndsWith("_open")) show = open;
                    else if (name.StartsWith(DoorPrefix) && name.EndsWith("_closed")) show = !open;
                    else if (name == PhylacteryActive) show = risen;
                    else if (name == PhylacteryDormant) show = !risen;
                    else continue;
                    if (show)
                    {
                        ShowWithChildren(e);
                        shown.Add(name);
                    }
                    else
                    {
                        HideWithChildren(e);
                        hidden.Add(name);
                    }
                }
                SotorLog.Info($"Mythic base: the ritual room {(open ? "open" : "closed")}, the phylactery {(risen ? "active" : "dormant")}; "
                              + $"shown {string.Join(", ", shown)}; hidden {string.Join(", ", hidden)}.");
                var missing = RoomPieces.Where(p => !shown.Contains(p) && !hidden.Contains(p)).ToList();
                if (missing.Count > 0)
                    SotorLog.Warn($"Mythic base: not found in {_base.Scene}: {string.Join(", ", missing)} (untagged, or renamed in the editor?).");
                SetPortalLight(risen);
                SetPhylacteryHum(risen);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: setting the ritual room's doors and the phylactery failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal const string CourtTag = "sotor_court", CourtLecternTag = "sotor_lectern_court", StudyLecternTag = "sotor_lectern_study";

        internal void SetCourtState(bool on)
        {
            try
            {
                int shown = 0, hidden = 0;
                foreach (string tag in new[] { CourtTag, CourtLecternTag, StudyLecternTag })
                {
                    bool show = tag == StudyLecternTag ? !on : on;
                    foreach (GameEntity e in Mission.Scene.FindEntitiesWithTag(tag).ToList())
                    {
                        if (e == null) continue;
                        if (show)
                        {
                            ShowWithChildren(e);
                            shown++;
                        }
                        else
                        {
                            HideWithChildren(e);
                            hidden++;
                        }
                    }
                }
                SotorLog.Info($"Mythic base: the court {(on ? "set" : "put away")} ({shown} piece(s) shown, {hidden} hidden).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: the court's room state failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static void Court(bool on) => Mission.Current?.GetMissionBehavior<SotorMythicBaseMission>()?.SetCourtState(on);

        internal static void ShowEntity(string name)
        {
            var m = Mission.Current?.GetMissionBehavior<SotorMythicBaseMission>();
            if (m == null || string.IsNullOrEmpty(name)) return;
            try
            {
                GameEntity e = m.Mission.Scene.FindEntityWithName(name);
                if (e != null) m.ShowWithChildren(e);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: {name} could not be shown ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static void HideEntity(string name)
        {
            var m = Mission.Current?.GetMissionBehavior<SotorMythicBaseMission>();
            if (m == null || string.IsNullOrEmpty(name)) return;
            try
            {
                GameEntity e = m.Mission.Scene.FindEntityWithName(name);
                if (e != null) m.HideWithChildren(e);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: {name} could not be put away ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal const string CourtBenchPrefix = "sotor_court_bench";

        internal static void HideCourtBenches()
        {
            var m = Mission.Current?.GetMissionBehavior<SotorMythicBaseMission>();
            if (m == null) return;
            try
            {
                int hidden = 0;
                foreach (GameEntity e in m.Mission.Scene.FindEntitiesWithTag(CourtTag).ToList())
                {
                    if (e == null || !(e.Name ?? "").StartsWith(CourtBenchPrefix, StringComparison.Ordinal)) continue;
                    m.HideWithChildren(e);
                    hidden++;
                }
                SotorLog.Info($"Mythic base: the court's benches put away in the dark after the jury fight ({hidden} hidden).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: the court's benches could not be put away ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static bool LichToCourt(Vec3 at, Vec2 face)
        {
            var m = Mission.Current?.GetMissionBehavior<SotorMythicBaseMission>();
            if (m == null || m._mentor == null || !m._mentor.IsActive()) return false;
            try
            {
                m._seated.RemoveAll(s => s.agent == m._mentor);
                if (m._mentor.CurrentlyUsedGameObject != null) m._mentor.StopUsingGameObject(true);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: the Ancient Lich could not leave his seat ({ex.GetType().Name}): {ex.Message}");
            }
            if (LichReadingNow) m._bookInHand = true;
            LichReadingNow = false;
            m.Stand(m._mentor, at, face);
            return true;
        }

        private bool _bookInHand;

        internal static bool LichHome(MBActionSet actionsBefore, bool restore)
        {
            var m = Mission.Current?.GetMissionBehavior<SotorMythicBaseMission>();
            if (m == null || m._base != Sanctum || m._mentor == null || !m._mentor.IsActive()) return false;
            try
            {
                if (restore && actionsBefore.IsValid)
                {
                    AnimationSystemData data = m._mentor.Monster.FillAnimationSystemData(actionsBefore, m._mentor.Character.GetStepSize(), false);
                    m._mentor.SetActionSet(ref data);
                }
                if (!m._seatPoints.ContainsKey(LichSeat) && !m.BuildReadingSpot(m._mentor.LookDirection.AsVec2)) return false;
                Vec3 at = m._mentor.Position;
                Vec2 face = m._mentor.LookDirection.AsVec2;
                m.SeatSpawn(LichSeat, ref at, ref face);
                m._mentor.DisableScriptedMovement();
                m._mentor.TeleportToPosition(at);
                m._mentor.LookDirection = new Vec3(face.x, face.y, 0f);
                m._seated.RemoveAll(s => s.agent == m._mentor);
                m.Seat(m._mentor, LichSeat, reading: false);
                LichReadingNow = m._bookInHand;
                SotorLog.Info($"Mythic base: the Ancient Lich back on his reading seat after the court ({at.x:0.0}, {at.y:0.0}){(m._bookInHand ? ", reading" : "")}.");
                return true;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: the Ancient Lich could not be set back on his seat ({ex.GetType().Name}): {ex.Message}");
                return false;
            }
        }

        internal static Vec3 PoolCentre => BloodPoolCentre;

        private const string PortalLight = "sotor_phylactery_portal_light";
        private static readonly Vec3 PortalViolet = new Vec3(0.40f, 0.05f, 1f);
        private const float PortalVioletIntensity = 35f, PortalRisenIntensity = 200f;
        private Vec3? _portalRed;
        private float _portalRedIntensity;

        private void SetPortalLight(bool risen)
        {
            GameEntity entity = null;
            try { entity = Mission.Scene.FindEntitiesWithTag(PortalLight).FirstOrDefault(); } catch { }
            Light light = (entity ?? FindNamed(PortalLight))?.GetLight();
            if (light == null)
            {
                SotorLog.Warn($"Mythic base: no {PortalLight} in {_base.Scene}; the portal's light keeps the scene's colour.");
                return;
            }
            if (_portalRed == null)
            {
                _portalRed = light.LightColor;
                _portalRedIntensity = light.Intensity;
            }
            light.LightColor = risen ? _portalRed.Value : PortalViolet;

            light.Intensity = risen ? Math.Max(_portalRedIntensity, PortalRisenIntensity) : PortalVioletIntensity;
            SotorLog.Info($"Mythic base: the portal's light {(risen ? "red" : "violet")} at {light.Intensity:0}.");
        }

        private const string PhylacteryHumSound = "sotor_phylactery_hum";
        private SoundEvent _hum;

        private void SetPhylacteryHum(bool on)
        {
            try
            {
                if (!on)
                {
                    StopPhylacteryHum();
                    return;
                }
                if (_hum != null) return;
                GameEntity orb = null;
                try { orb = Mission.Scene.FindEntitiesWithTag(PhylacteryActive).FirstOrDefault(); } catch { }
                orb = orb ?? FindNamed(PhylacteryActive);
                if (orb == null) return;
                int id = SoundEvent.GetEventIdFromString(PhylacteryHumSound);
                if (id < 0)
                {
                    SotorLog.Warn($"Mythic base: the sound {PhylacteryHumSound} is not registered; the phylactery is silent.");
                    return;
                }
                _hum = SoundEvent.CreateEvent(id, Mission.Scene);
                _hum.SetPosition(orb.GlobalPosition);
                _hum.Play();
                SotorLog.Info($"Mythic base: the phylactery hums at ({orb.GlobalPosition.x:0.0}, {orb.GlobalPosition.y:0.0}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: the phylactery's sound failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void TickPhylacteryHum()
        {
            try
            {
                if (_hum != null && _hum.IsValid && !_hum.IsPlaying()) _hum.Play();
            }
            catch
            {
                _hum = null;
            }
        }

        private void StopPhylacteryHum()
        {
            try
            {
                if (_hum != null && _hum.IsValid)
                {
                    _hum.Stop();
                    _hum.Release();
                }
            }
            catch
            {

            }
            _hum = null;
        }

        private readonly Dictionary<GameEntity, float> _lightWas = new Dictionary<GameEntity, float>();

        private void HideWithChildren(GameEntity e)
        {
            if (e == null) return;
            Hide(e);
            try
            {
                Light light = e.GetLight();
                if (light != null)
                {
                    if (!_lightWas.ContainsKey(e)) _lightWas[e] = light.Intensity;
                    light.Intensity = 0f;
                }
            }
            catch { }
            foreach (var child in e.GetChildren()) HideWithChildren(child);
        }

        private void ShowWithChildren(GameEntity e)
        {
            if (e == null) return;
            bool wasHidden = _hiddenByUs.Contains(e);
            if (wasHidden)
            {
                e.SetVisibilityExcludeParents(true);
                e.SetPhysicsState(true, true);
                _hiddenByUs.Remove(e);
            }
            try
            {
                if (_lightWas.TryGetValue(e, out float was))
                {
                    Light light = e.GetLight();
                    if (light != null) light.Intensity = was;
                    _lightWas.Remove(e);
                }
            }
            catch { }
            foreach (var child in e.GetChildren()) ShowWithChildren(child);
        }

        public const int VisitorAfterDays = 4;

        public const uint VisitorRobeColor = 0xFFFFFFFF, VisitorTrimColor = 0xFFFFFFFF;
        public static bool ForceVisitor;

        public static bool TestClubVisit;

        public static bool WakeInPool;
        private bool _testClub;
        private Agent _visitor;

        private static bool VisitorComes()
        {
            var b = Paths;
            if (b == null || b.Path != CampaignBehaviors.SotorPath.Lich || b.Step != CampaignBehaviors.SotorPathStep.Risen
                || b.Get(CampaignBehaviors.SotorMythicPathBehavior.KAwake) == 0) return false;
            if (ForceVisitor) { ForceVisitor = false; return true; }

            bool met = b.Get(CampaignBehaviors.SotorMythicPathBehavior.KVisitorMet) > 0;
            int until = b.Get(CampaignBehaviors.SotorMythicPathBehavior.KVisitorUntil);
            if (until > 0 && !met)
            {
                if (until != VisitorWaiting) WaitForVisitorTalk();
                return true;
            }
            if (until == VisitorWaiting) StartVisitorDay();
            if (until > 0) return VisitorStillHere;
            if (met) return false;

            if (!CampaignBehaviors.SotorRivalLich.IsWon) return false;
            int due = b.Get(CampaignBehaviors.SotorMythicPathBehavior.KVisitorDue);
            if (due > 0 && (int)CampaignTime.Now.ToHours < due) return false;
            WaitForVisitorTalk();
            return true;
        }

        public static void VisitorDueFromNow()
        {
            Paths?.SetValue(CampaignBehaviors.SotorMythicPathBehavior.KVisitorDue, (int)CampaignTime.Now.ToHours + VisitorAfterDays * 24);
            SotorLog.Info($"Mythic base: the Visiting Lich comes in {VisitorAfterDays} days.");
        }

        public const int VisitorStays = 24;

        public const int VisitorWaiting = int.MaxValue;

        private static void WaitForVisitorTalk()
        {
            Paths?.SetValue(CampaignBehaviors.SotorMythicPathBehavior.KVisitorUntil, VisitorWaiting);
            SotorLog.Info("Mythic base: the Visiting Lich has come; he stays until the book club has been talked.");
        }

        public static bool VisitorStillHere
        {
            get
            {
                var b = Paths;
                int until = b?.Get(CampaignBehaviors.SotorMythicPathBehavior.KVisitorUntil) ?? 0;
                return until > 0 && (int)CampaignTime.Now.ToHours < until;
            }
        }

        public static void StartVisitorDay()
        {
            Paths?.SetValue(CampaignBehaviors.SotorMythicPathBehavior.KVisitorUntil, (int)CampaignTime.Now.ToHours + VisitorStays);
            SotorLog.Info($"Mythic base: the Visiting Lich stays {VisitorStays} more hours (the book club has been talked).");
        }

        private void ShowVisitor(Team team, Vec2 facing, bool reading)
        {
            try
            {
                CampaignBehaviors.SotorMentorHeroes.Visitor();
                var who = TaleWorlds.ObjectSystem.MBObjectManager.Instance.GetObject<CharacterObject>(CampaignBehaviors.SotorMentorDialogs.VisitingLichId);
                if (who == null || _mentor == null) return;
                Vec2 side = new Vec2(-facing.y, facing.x);
                Vec3 at = _base.MentorSpot + new Vec3(side.x * 1.6f, side.y * 1.6f, 0.3f);
                Vec2 face = -facing;
                if (reading && AddSeat(VisitorSeat)) SeatSpawn(VisitorSeat, ref at, ref face);
                else reading = false;
                _visitor = Mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(who))
                    .Team(team)
                    .InitialPosition(at)
                    .InitialDirection(face)
                    .NoHorses(true)
                    .CivilianEquipment(true)
                    .ClothingColor1(VisitorRobeColor)
                    .ClothingColor2(VisitorTrimColor));
                _visitor.FadeIn();
                if (reading)
                {
                    Seat(_visitor, VisitorSeat, reading: false);
                    StartDrinking();
                }
                ShowBand(team);

                CampaignBehaviors.SotorLichDialogs.BookClubLich = _mentor;
                CampaignBehaviors.SotorLichDialogs.BookClubVisitor = _visitor;
                SotorLog.Info($"Mythic base: the Visiting Lich is in the Sanctum ({at.x:0.0}, {at.y:0.0}); a book club.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: the Visiting Lich could not be shown ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private const string BandSpot = "sp_skeleton_band", BandTroop = "sotor_skeleton_musician", BandDancerTroop = "sotor_skeleton_dancer";

        private const float BandFromTable = 4f, BandSpacing = 1.3f, BandPairSpacing = 1.8f, BandDancerAhead = 1.4f, BandShiftRight = 1.2f;
        private const float BandBack = 1f;

        private const string MusicianSpot = "sp_skeleton_musician_", DancerSpot = "sp_skeleton_dancer";

        public static int PreviewBand;

        private const int DancerHair = 2;
        private const float DancerWeight = 0.05f, DancerBuild = 0.1f, DancerHeight = 0.5f, DancerAge = 22f;

        private const string PartyBand = "aserai_02";

        private const float BandRest = 8f;

        public static List<SettlementMusicData> BandTracks(bool all)
        {
            var tracks = MBObjectManager.Instance.GetObjectTypeList<SettlementMusicData>().Where(t => t != null).ToList();
            return all ? tracks : tracks.Where(t => t.LocationId == "tavern").ToList();
        }

        private static List<SettlementMusicData> BandPlaylist(SettlementMusicData first)
        {
            string key = InstrumentsKey(first);
            var rest = BandTracks(true).Where(t => t != first && InstrumentsKey(t) == key).ToList();
            rest.Shuffle();
            rest.Insert(0, first);
            return rest;
        }

        private static string InstrumentsKey(SettlementMusicData track) =>
            string.Join(",", track.Instruments.Where(x => x != null).Select(x => x.StringId).OrderBy(x => x));

        private readonly List<(Agent agent, ActionIndexCache action)> _band = new List<(Agent, ActionIndexCache)>();
        private List<SettlementMusicData> _bandTracks;
        private int _bandIndex = -1;
        private SoundEvent _bandMusic;
        private float _bandSpeed = 1f;
        private float _bandRest = -1f;
        private MatrixFrame _bandFrame;
        private Team _bandTeam;
        private float _bandCheck;

        private static readonly AccessTools.FieldRef<MissionConversationLogic, HashSet<Agent>> Uninteractable =
            AccessTools.FieldRefAccess<MissionConversationLogic, HashSet<Agent>>("_uninteractableAgents");

        private void ShowBand(Team team)
        {
            if (_base != Sanctum || _bandTracks != null) return;
            try
            {
                GameEntity spot = null;
                try { spot = Mission.Scene.FindEntityWithTag(BandSpot); } catch { }
                spot = spot ?? FindNamed(BandSpot);
                if (spot != null) _bandFrame = spot.GetGlobalFrame();
                else
                {
                    Vec2 toDoor = _base.PlayerSpawn.AsVec2 - TableAt;
                    toDoor = toDoor.LengthSquared > 0.01f ? toDoor.Normalized() : -Vec2.Forward;
                    Vec2 at = TableAt + toDoor * BandFromTable;
                    _bandFrame = FrameAt(new Vec3(at.x, at.y, Floor), -toDoor);

                    _bandFrame.origin += _bandFrame.rotation.s * BandShiftRight;
                }

                _bandFrame.origin -= _bandFrame.rotation.f * BandBack;
                _bandTeam = team;

                var all = BandTracks(true);
                SettlementMusicData first = null;
                if (_preview && PreviewBand >= 0 && PreviewBand < all.Count) first = all[PreviewBand];
                first = first ?? all.FirstOrDefault(t => t.StringId == PartyBand);
                if (first == null)
                {
                    var tavern = BandTracks(false);
                    if (tavern.Count > 0) first = tavern[MBRandom.RandomInt(tavern.Count)];
                }
                if (first == null)
                {
                    SotorLog.Warn("Mythic base: no settlement music tracks are loaded; no band.");
                    return;
                }
                _bandTracks = BandPlaylist(first);
                SotorLog.Info($"Mythic base: the skeleton band at ({_bandFrame.origin.x:0.0}, {_bandFrame.origin.y:0.0})"
                              + $"{(spot != null ? $", {BandSpot}" : ", by the book club's table")}; songs "
                              + string.Join(", ", _bandTracks.Select(t => t.StringId)) + ".");
                SpawnBand(first);
                StartSong(0);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: the band failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void SpawnBand(SettlementMusicData track)
        {
            ClearBand();
            try
            {
                var troop = MBObjectManager.Instance.GetObject<CharacterObject>(BandTroop);
                if (troop == null)
                {
                    SotorLog.Warn($"Mythic base: troop {BandTroop} is not loaded; no band.");
                    return;
                }
                var dancerTroop = MBObjectManager.Instance.GetObject<CharacterObject>(BandDancerTroop);
                int race = CampaignBehaviors.SotorUndeadLordsBehavior.RaceIndex();
                if (race >= 0)
                {
                    troop.Race = race;
                    if (dancerTroop != null) dancerTroop.Race = race;
                }

                var outfits = troop.CivilianEquipments.Where(e => e != null).ToList();
                var instruments = track.Instruments.Where(x => x != null).ToList();
                var players = instruments.Where(x => !IsDance(x)).ToList();
                var talk = Mission.GetMissionBehavior<MissionConversationLogic>();
                Vec3 side = _bandFrame.rotation.s;
                Vec3 ahead = _bandFrame.rotation.f;
                Vec2 face = ahead.AsVec2.LengthSquared > 0.01f ? ahead.AsVec2.Normalized() : Vec2.Forward;
                int seat = 0;
                Vec3 sum = Vec3.Zero;
                int placed = 0, own = 0;
                foreach (InstrumentData instrument in instruments)
                {

                    bool dance = IsDance(instrument);
                    CharacterObject who = dance && dancerTroop != null ? dancerTroop : troop;

                    float spacing = players.Count <= 2 ? BandPairSpacing : BandSpacing;
                    int mySeat = dance ? -1 : seat++;
                    Vec3 at = dance
                        ? _bandFrame.origin + ahead * BandDancerAhead
                        : _bandFrame.origin + side * ((mySeat - (players.Count - 1) / 2f) * spacing);
                    Vec2 myFace = face;
                    string spotName = dance ? DancerSpot : MusicianSpot + (mySeat + 1);
                    if (TrySpot(spotName, ref at, ref myFace)) own++;
                    at += new Vec3(0f, 0f, 0.1f);
                    var data = new AgentBuildData(new SimpleAgentOrigin(who))
                        .Team(_bandTeam)
                        .InitialPosition(at)
                        .InitialDirection(myFace)
                        .NoHorses(true)
                        .CivilianEquipment(true);
                    Monster monster = null;
                    try { monster = TaleWorlds.Core.FaceGen.GetMonsterWithSuffix(who.Race, "_settlement"); } catch { }
                    if (monster != null) data.Monster(monster);
                    if (!dance && outfits.Count > 0) data.Equipment(outfits[MBRandom.RandomInt(outfits.Count)]);

                    if (dance) SotorGravemootMarket.WithBody(data, DancerBody(who));
                    Agent musician = Mission.SpawnAgent(data);
                    if (musician == null) continue;
                    if (talk != null) Uninteractable(talk).Add(musician);
                    GiveBandActions(musician, dance ? "_dancer" : "_musician");
                    sum += at;
                    placed++;
                    SotorLog.Info($"Mythic base: band member {who.StringId} ({instrument.StringId}, {instrument.StandingAction}) at ({at.x:0.0}, {at.y:0.0})"
                                  + $"{(FindSpot(spotName) != null ? ", " + spotName : "")}.");
                    foreach (var (bone, prefab) in instrument.InstrumentEntities)
                    {
                        try { musician.AddSynchedPrefabComponentToBone(prefab, musician.AgentVisuals.GetRealBoneIndex(bone)); }
                        catch (Exception ex) { SotorLog.Warn($"Mythic base: the instrument {prefab} failed ({ex.GetType().Name}): {ex.Message}"); }
                    }
                    _band.Add((musician, ActionIndexCache.Create(instrument.StandingAction)));
                }

                if (own > 0 && placed > 0) _bandFrame.origin = sum * (1f / placed);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: the band of {track?.StringId} failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void StartSong(int index)
        {
            if (_bandTracks == null || _bandTracks.Count == 0) return;
            _bandIndex = ((index % _bandTracks.Count) + _bandTracks.Count) % _bandTracks.Count;
            SettlementMusicData track = _bandTracks[_bandIndex];
            _bandRest = -1f;
            try
            {
                _bandSpeed = MathF.Clamp(track.Tempo / 120f, 0.6f, 1.6f);
                foreach (var (agent, action) in _band)
                {
                    if (agent == null || !agent.IsActive()) continue;
                    agent.SetActionChannel(0, action, true, (AnimFlags)0, 0f, _bandSpeed, -0.2f, 0.4f, MBRandom.RandomFloat * 0.5f, false, -0.2f, 0, true);
                }

                _bandMusic = null;
                int id = SoundEvent.GetEventIdFromString(track.MusicPath);
                if (id >= 0)
                {
                    _bandMusic = SoundEvent.CreateEvent(id, Mission.Scene);
                    _bandMusic.SetPosition(_bandFrame.origin + new Vec3(0f, 0f, 1.2f));
                    _bandMusic.Play();
                }
                else SotorLog.Warn($"Mythic base: the band's music {track.MusicPath} is not a sound event.");
                string playing = string.Join(", ", track.Instruments.Where(x => x != null).Select(x => x.StringId));
                SotorLog.Info($"Mythic base: the band plays {track.StringId} ({_bandIndex + 1} of {_bandTracks.Count}): {playing}, tempo {track.Tempo}, "
                              + $"{_band.Count} on stage.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: the song {track?.StringId} failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static BodyProperties DancerBody(CharacterObject who)
        {
            BodyProperties body = who.GetBodyProperties(null, MBRandom.RandomInt(100000));
            try
            {
                FaceGenerationParams face = FaceGenerationParams.Create();
                MBBodyProperties.GetParamsFromKey(ref face, body, false, false);
                face.CurrentHair = DancerHair;
                face.HeightMultiplier = DancerHeight;

                face.CurrentAge = DancerAge;
                MBBodyProperties.ProduceNumericKeyWithParams(face, false, false, ref body);
                body = new BodyProperties(new DynamicBodyProperties(DancerAge, DancerWeight, DancerBuild), body.StaticProperties);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: the dancer's look failed ({ex.GetType().Name}): {ex.Message}");
            }
            return body;
        }

        private static bool IsDance(InstrumentData instrument) =>
            instrument != null && (instrument.Tag == "npc_dancer" || instrument.StringId == "dancing" || instrument.IsDataWithoutInstrument);

        internal static void GiveBandActions(Agent agent, string suffix)
        {
            try
            {
                MBActionSet set = MBActionSet.GetActionSet(ActionSetCode.GenerateActionSetNameWithSuffix(agent.Monster, agent.IsFemale, suffix));
                if (!set.IsValid) set = MBActionSet.GetActionSet((agent.IsFemale ? "as_human_female" : "as_human") + suffix);
                if (!set.IsValid)
                {
                    SotorLog.Warn($"Mythic base: no {suffix} action set; this band member stands still.");
                    return;
                }
                AnimationSystemData data = agent.Monster.FillAnimationSystemData(set, agent.Character.GetStepSize(), false);
                agent.SetActionSet(ref data);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: the band's action set failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void ClearBand()
        {
            try
            {

                if (_bandMusic != null && _bandMusic.IsValid && _bandMusic.IsPlaying()) _bandMusic.Stop();
            }
            catch
            {

            }
            _bandMusic = null;
            foreach (var (agent, _) in _band)
            {
                try { if (agent != null && agent.IsActive()) agent.FadeOut(true, false); } catch { }
            }
            _band.Clear();
        }

        private void TickBand(float dt)
        {
            if (_bandTracks == null) return;
            _bandCheck += dt;
            if (_bandCheck < 0.5f) return;
            float step = _bandCheck;
            _bandCheck = 0f;
            try
            {

                bool playing = _bandMusic == null || (_bandMusic.IsValid && _bandMusic.IsPlaying());
                if (playing)
                {
                    foreach (var (agent, action) in _band)
                    {
                        if (agent == null || !agent.IsActive() || agent.GetCurrentAction(0) == action) continue;
                        agent.SetActionChannel(0, action, true, (AnimFlags)0, 0f, _bandSpeed, -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
                    }
                    return;
                }
                if (_bandRest < 0f)
                {
                    _bandRest = 0f;
                    foreach (var (agent, _) in _band)
                    {
                        if (agent == null || !agent.IsActive()) continue;
                        agent.SetActionChannel(0, ActionIndexCache.act_none, true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
                    }
                    return;
                }
                _bandRest += step;
                if (_bandRest >= BandRest) StartSong(_bandIndex + 1);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: keeping the band playing failed ({ex.GetType().Name}): {ex.Message}");
                _bandTracks = null;
            }
        }

        public static bool LichReadingNow { get; private set; }

        public override void OnRemoveBehavior()
        {
            base.OnRemoveBehavior();
            StopPhylacteryHum();
            ClearBand();
            EndWeddingState();
            PreviewNow = false;
            LichReadingNow = false;
            CampaignBehaviors.SotorLichDialogs.BookClubLich = null;
            CampaignBehaviors.SotorLichDialogs.BookClubVisitor = null;
        }

        private static readonly Vec2 TableAt = new Vec2(88.989f, 52.7f);
        private const int LichSeat = 10, VisitorSeat = 2;
        private const float SeatOut = 1.0f;

        private const string HandBook = "schoolbook", HandPen = "pen";

        private const string ChairPrefab = "sotor_reading_chair", ReadingSpotPrefab = "sotor_reading_spot";
        private readonly Dictionary<int, StandingPoint> _seatPoints = new Dictionary<int, StandingPoint>();
        private readonly List<(Agent agent, StandingPoint point)> _seated = new List<(Agent, StandingPoint)>();
        private float _seatCheck;

        private static Vec2 Clock(int hour)
        {
            float a = hour * (float)Math.PI / 6f;
            return new Vec2((float)Math.Sin(a), (float)Math.Cos(a));
        }

        private float Floor => _base.MentorSpot.z;

        private Vec3 SeatAt(int hour)
        {
            Vec2 at = TableAt + Clock(hour) * SeatOut;
            return new Vec3(at.x, at.y, Floor);
        }

        private static Vec2 SeatFace(int hour) => -Clock(hour);

        private static MatrixFrame FrameAt(Vec3 at, Vec2 face)
        {
            MatrixFrame frame = MatrixFrame.Identity;
            frame.rotation.RotateAboutUp((float)Math.Atan2(-face.x, face.y));
            frame.origin = at;
            return frame;
        }

        private const string NpcSpawn = "sp_npc_wait";

        private bool BuildReadingSpot(Vec2 face)
        {
            try
            {
                GameEntity chair = FindSceneSeat(LichSeat);
                GameEntity spawn = FindNamed(MainRoomSpawn) ?? Mission.Scene.FindEntityWithName(NpcSpawn) ?? Mission.Scene.FindEntityWithTag(NpcSpawn);
                MatrixFrame frame;
                if (spawn != null) frame = spawn.GetGlobalFrame();
                else frame = FrameAt(new Vec3(_base.MentorSpot.x, _base.MentorSpot.y, Floor), face);
                GameEntity spot = GameEntity.Instantiate(Mission.Scene, ReadingSpotPrefab, frame, true);
                UsablePlace place = spot?.GetFirstScriptOfType<UsablePlace>();
                StandingPoint point = place?.StandingPoints != null && place.StandingPoints.Count > 0 ? place.StandingPoints[0] : null;
                if (point == null)
                {
                    SotorLog.Warn($"Mythic base: the reading spot {ReadingSpotPrefab} has no point (entity {(spot == null ? "missing" : "ok")}).");
                    return false;
                }
                point.AutoSheathWeapons = true;
                _seatPoints[LichSeat] = point;
                if (chair != null)
                {
                    Chair usable = chair.GetFirstScriptOfType<Chair>();
                    if (usable != null) usable.SetDisabledAndMakeInvisible(true);
                    else Hide(chair);
                }
                Vec3 at = frame.origin;
                SotorLog.Info($"Mythic base: no visitor, the Ancient Lich reads standing at ({at.x:0.00}, {at.y:0.00}){(spawn != null ? $", {spawn.Name}" : "")}{(chair != null ? $"; his chair {chair.Name} hidden" : "")}.");
                return true;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: the reading spot failed ({ex.GetType().Name}): {ex.Message}");
                return false;
            }
        }

        private bool BuildReadingCorner()
        {
            try
            {
                if (!AddSeat(LichSeat)) return false;
                SotorLog.Info($"Mythic base: the reading corner around ({TableAt.x:0.0}, {TableAt.y:0.0}); the Ancient Lich sits at {LichSeat} o'clock.");
                return true;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: the reading corner failed ({ex.GetType().Name}): {ex.Message}");
                return false;
            }
        }

        public const string LichSeatTag = "sotor_lich_seat", VisitorSeatTag = "sotor_visitor_seat";
        private const string LichChair = "bd_chair_b", VisitorChair = "bd_chair_b_01";

        private const string LichChairName = "main_lich_chair", VisitorChairName = "visiting_lich_chair";
        private const float SceneSeatsWithin = 4f;

        private GameEntity FindSceneSeat(int hour)
        {
            string tag = hour == LichSeat ? LichSeatTag : VisitorSeatTag;
            GameEntity entity = FindNamed(hour == LichSeat ? LichChairName : VisitorChairName)
                                ?? Mission.Scene.FindEntityWithTag(tag) ?? Mission.Scene.FindEntityWithName(tag);
            return entity ?? NearestNamed(hour == LichSeat ? LichChair : VisitorChair, _base.MentorSpot.AsVec2, SceneSeatsWithin);
        }

        private GameEntity NearestNamed(string name, Vec2 around, float within)
        {
            GameEntity best = null;
            float bestSq = within * within;
            foreach (var e in SceneEntities())
            {
                if (!IsNamed(e, name)) continue;
                float sq = e.GlobalPosition.AsVec2.DistanceSquared(around);
                if (sq > bestSq) continue;
                best = e;
                bestSq = sq;
            }
            return best;
        }

        private static bool IsNamed(GameEntity e, string name)
        {
            if (e == null) return false;
            if (e.Name == name) return true;
            try { return e.GetPrefabName() == name; } catch { return false; }
        }

        private List<GameEntity> SceneEntities()
        {
            var all = new List<GameEntity>();
            Mission.Scene.GetEntities(ref all);
            return all;
        }

        private static void PrepareSeat(StandingPoint point)
        {
            point.AutoSheathWeapons = true;
        }

        private const string SideSeat = "chair_sit_position_right";

        private static StandingPoint SidePoint(Chair chair)
        {
            if (chair?.StandingPoints == null || chair.StandingPoints.Count == 0) return null;
            foreach (var p in chair.StandingPoints)
            {
                string name = null;
                try { name = p?.GameEntity.Name; } catch { }
                if (name == SideSeat) return p;
            }
            return chair.StandingPoints[0];
        }

        private bool UseSceneSeat(int hour)
        {
            string tag = hour == LichSeat ? LichSeatTag : VisitorSeatTag;
            GameEntity entity = FindSceneSeat(hour);
            if (entity == null) return false;
            Chair chair = entity.GetFirstScriptOfType<Chair>();
            StandingPoint point = SidePoint(chair);
            if (point != null) PrepareSeat(point);
            if (point == null)
            {

                GameEntity seat = GameEntity.Instantiate(Mission.Scene, ChairPrefab, entity.GetGlobalFrame(), true);
                Chair ours = seat?.GetFirstScriptOfType<Chair>();
                point = ours?.StandingPoints != null && ours.StandingPoints.Count > 0 ? ours.StandingPoints[0] : null;
                if (point == null)
                {
                    SotorLog.Warn($"Mythic base: the scene's {tag} could not be made sittable; the coded chair is used.");
                    return false;
                }
                entity.SetVisibilityExcludeParents(false);
            }
            _seatPoints[hour] = point;
            Vec3 at = entity.GlobalPosition;
            SotorLog.Info($"Mythic base: {tag} is the scene's own chair {entity.Name} at ({at.x:0.00}, {at.y:0.00}, {at.z:0.00}).");
            return true;
        }

        public const string ClubTag = "sotor_book_club";
        private const string ClubTable = "bd_table_small_b";
        private static readonly string[] OnClubTable = { "lib_book", "mead_cup", "kitchen_mug", "BoardGame" };
        private const float ClubTableTop = 0.8f;

        private void PutAwayClubTable()
        {
            try
            {
                GameEntity hisChair = FindSceneSeat(LichSeat);
                if (hisChair != null)
                {
                    Chair seat = hisChair.GetFirstScriptOfType<Chair>();
                    if (seat != null) seat.SetDisabledAndMakeInvisible(true);
                    else Hide(hisChair);
                }
                var tagged = new List<GameEntity>(Mission.Scene.FindEntitiesWithTag(ClubTag));
                if (tagged.Count > 0)
                {
                    var names = new List<string>();
                    foreach (var e in tagged)
                    {
                        Chair usable = e.GetFirstScriptOfType<Chair>();
                        if (usable != null) usable.SetDisabledAndMakeInvisible(true);
                        else Hide(e);
                        names.Add(e.Name);
                    }
                    SotorLog.Info($"Mythic base: no visitor, the book club's table put away ({tagged.Count} tagged piece(s) hidden: {string.Join(", ", names)}).");
                    return;
                }
                GameEntity table = NearestNamed(ClubTable, _base.MentorSpot.AsVec2, SceneSeatsWithin);
                GameEntity chair = NearestNamed(VisitorChair, _base.MentorSpot.AsVec2, SceneSeatsWithin);
                if (table == null && chair == null) return;
                int hidden = 0;
                if (table != null)
                {
                    Vec2 at = table.GlobalPosition.AsVec2;
                    foreach (var e in SceneEntities())
                    {
                        if (e == table || !OnTop(e, at)) continue;
                        Hide(e);
                        hidden++;
                    }
                    Hide(table);
                    hidden++;
                }
                if (chair != null)
                {
                    Chair seat = chair.GetFirstScriptOfType<Chair>();
                    if (seat != null) seat.SetDisabledAndMakeInvisible(true);
                    else Hide(chair);
                    hidden++;
                }
                SotorLog.Info($"Mythic base: no visitor, the book club's table put away ({hidden} piece(s) hidden).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: putting the book club's table away failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private bool OnTop(GameEntity e, Vec2 table)
        {
            string name = e?.Name;
            string prefab = null;
            try { prefab = e?.GetPrefabName(); } catch { }
            bool kind = false;
            foreach (string start in OnClubTable)
                if ((name != null && name.StartsWith(start)) || (prefab != null && prefab.StartsWith(start))) { kind = true; break; }
            if (!kind) return false;
            Vec3 at = e.GlobalPosition;
            return at.AsVec2.DistanceSquared(table) <= ClubTableTop * ClubTableTop && at.z > Floor + 0.4f && at.z < Floor + 1.4f;
        }

        private const string LichRug = "lich_rug";

        private void PlaceLichRug()
        {
            try
            {
                GameEntity rug = FindSpot(LichRug);
                if (rug == null)
                {
                    SotorLog.Warn($"Mythic base: no {LichRug} in {_base.Scene} (tagged with its name?).");
                    return;
                }
                var b = Paths;
                bool hasCome = !_preview && b != null && (b.Get(CampaignBehaviors.SotorMythicPathBehavior.KVisitorUntil) > 0
                                                          || b.Get(CampaignBehaviors.SotorMythicPathBehavior.KVisitorMet) > 0);
                if (_visitor != null || hasCome)
                {
                    SotorLog.Info($"Mythic base: the Visiting Lich's rug is down ({(_visitor != null ? "he is in" : "he left it")}).");
                    return;
                }
                Hide(rug);
                SotorLog.Info("Mythic base: no rug yet (the Visiting Lich has not come).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: the rug failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private readonly HashSet<GameEntity> _hiddenByUs = new HashSet<GameEntity>();

        private void Hide(GameEntity e)
        {
            e.SetVisibilityExcludeParents(false);
            e.SetPhysicsState(false, true);
            _hiddenByUs.Add(e);
        }

        private bool AddSeat(int hour)
        {
            try
            {
                if (UseSceneSeat(hour)) return true;
                Vec2 face = SeatFace(hour);
                Vec3 seat = SeatAt(hour);
                GameEntity chairEntity = GameEntity.Instantiate(Mission.Scene, ChairPrefab, FrameAt(seat, -face), true);
                Chair chair = chairEntity?.GetFirstScriptOfType<Chair>();
                StandingPoint point = chair?.StandingPoints != null && chair.StandingPoints.Count > 0 ? chair.StandingPoints[0] : null;
                if (point == null)
                {
                    SotorLog.Warn($"Mythic base: the chair {ChairPrefab} at {hour} o'clock has no seat point (entity {(chairEntity == null ? "missing" : "ok")}).");
                    return false;
                }
                _seatPoints[hour] = point;
                HideFloorClutter(seat.AsVec2);
                return true;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: the chair at {hour} o'clock failed ({ex.GetType().Name}): {ex.Message}");
                return false;
            }
        }

        private void SeatSpawn(int hour, ref Vec3 at, ref Vec2 face)
        {
            if (!_seatPoints.TryGetValue(hour, out var point)) return;
            MatrixFrame frame = point.GameEntity.GetGlobalFrame();
            at = frame.origin + new Vec3(0f, 0f, 0.3f);
            Vec2 f = frame.rotation.f.AsVec2;
            if (f.LengthSquared > 0.01f) face = f.Normalized();
        }

        private void HideFloorClutter(Vec2 around)
        {
            try
            {
                var all = new List<GameEntity>();
                Mission.Scene.GetEntities(ref all);
                int hidden = 0;
                foreach (var e in all)
                {
                    string name = e?.Name;
                    if (string.IsNullOrEmpty(name) || !(name.StartsWith("brushwood") || name.StartsWith("ashes"))) continue;
                    Vec3 at = e.GlobalPosition;
                    if (at.z > Floor + 0.6f || at.AsVec2.DistanceSquared(around) > 0.9f * 0.9f) continue;
                    e.SetVisibilityExcludeParents(false);
                    hidden++;
                }
                if (hidden > 0) SotorLog.Info($"Mythic base: {hidden} floor prop(s) hidden under the chair at ({around.x:0.0}, {around.y:0.0}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: hiding the floor props failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void Seat(Agent agent, int hour, bool reading)
        {
            if (agent == null || !_seatPoints.TryGetValue(hour, out var point)) return;
            _seated.Add((agent, point));
            TakeSeat(agent, point);
            if (reading) GiveBook(agent);
        }

        private static void GiveBook(Agent agent)
        {
            try
            {
                int book = agent.AddSynchedPrefabComponentToBone(HandBook, agent.AgentVisuals.GetRealBoneIndex(HumanBone.ItemL));
                int pen = agent.AddSynchedPrefabComponentToBone(HandPen, agent.AgentVisuals.GetRealBoneIndex(HumanBone.ItemR));
                _bookParts[agent.Index] = (book, pen);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: the book in hand failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static readonly Dictionary<int, (int Book, int Pen)> _bookParts = new Dictionary<int, (int, int)>();

        internal static void LichBookShown(bool shown)
        {
            var m = Mission.Current?.GetMissionBehavior<SotorMythicBaseMission>();
            Agent lich = m?._mentor;
            if (lich == null || !lich.IsActive() || !_bookParts.TryGetValue(lich.Index, out var parts)) return;
            try
            {
                if (parts.Book >= 0) lich.SetSynchedPrefabComponentVisibility(parts.Book, shown);
                if (parts.Pen >= 0) lich.SetSynchedPrefabComponentVisibility(parts.Pen, shown);
                SotorLog.Info($"Mythic base: the Ancient Lich's book and pen {(shown ? "back in his hands" : "put away")}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: his book could not be {(shown ? "shown" : "put away")} ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void TakeSeat(Agent agent, StandingPoint point)
        {
            try
            {
                agent.UseGameObject(point, -1);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: taking the reading seat failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void KeepSeated(float dt)
        {
            if (_seated.Count == 0) return;
            _seatCheck += dt;
            if (_seatCheck < 1f) return;
            _seatCheck = 0f;
            if (Campaign.Current?.ConversationManager?.IsConversationInProgress == true) return;
            foreach (var (agent, point) in _seated)
            {
                if (agent == null || !agent.IsActive() || agent.CurrentlyUsedGameObject == point) continue;

                if (_lichUp && agent == _mentor) continue;
                SotorLog.Info($"Mythic base: {agent.Character?.StringId} takes his seat again.");
                TakeSeat(agent, point);
            }
        }

        private const string DrinkLoop = "act_sit_and_drink_idle", DrinkMug = "sotor_hand_drink_mug";

        private static readonly AccessTools.FieldRef<AnimationPoint, ActionIndexCache> LoopCode =
            AccessTools.FieldRefAccess<AnimationPoint, ActionIndexCache>("LoopStartActionCode");
        private static readonly AccessTools.FieldRef<AnimationPoint, ActionIndexCache> PairLoopCode =
            AccessTools.FieldRefAccess<AnimationPoint, ActionIndexCache>("PairLoopStartActionCode");

        private readonly List<(Agent agent, AnimationPoint seat, float speed)> _drinkers = new List<(Agent, AnimationPoint, float)>();
        private ActionIndexCache _drinkCode;
        private float _drinkCheck;

        private void StartDrinking()
        {
            _drinkCode = ActionIndexCache.Create(DrinkLoop);
            foreach (var (agent, point) in _seated)
            {
                if (agent == null || !(point is AnimationPoint seat)) continue;
                _drinkers.Add((agent, seat, MBRandom.RandomFloatRanged(0.85f, 1.1f)));
                try { agent.AddSynchedPrefabComponentToBone(DrinkMug, agent.AgentVisuals.GetRealBoneIndex(HumanBone.ItemR)); }
                catch (Exception ex) { SotorLog.Warn($"Mythic base: the mug in hand failed ({ex.GetType().Name}): {ex.Message}"); }
                SotorLog.Info($"Mythic base: {agent.Character?.StringId} drinks ({DrinkLoop}, {DrinkMug}).");
            }
        }

        private void TickDrinking(float dt)
        {
            if (_drinkers.Count == 0) return;
            _drinkCheck += dt;
            if (_drinkCheck < 0.5f) return;
            _drinkCheck = 0f;
            if (Campaign.Current?.ConversationManager?.IsConversationInProgress == true) return;
            try
            {
                foreach (var (agent, seat, speed) in _drinkers)
                {
                    if (agent == null || !agent.IsActive()) continue;
                    if (LoopCode(seat) != _drinkCode)
                    {
                        LoopCode(seat) = _drinkCode;
                        PairLoopCode(seat) = _drinkCode;
                    }

                    if (agent.CurrentlyUsedGameObject != seat || !seat.IsArriveActionFinished || agent.GetCurrentAction(0) == _drinkCode) continue;
                    agent.SetActionChannel(0, _drinkCode, true, (AnimFlags)0, 0f, speed, -0.2f, 0.4f, MBRandom.RandomFloat, false, -0.2f, 0, true);
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: keeping the liches drinking failed ({ex.GetType().Name}): {ex.Message}");
                _drinkers.Clear();
            }
        }

        public const string OpponentSeatTag = "gambler_npc", PlayerSeatTag = "gambler_player";
        private SandBox.BoardGames.MissionLogics.MissionBoardGameLogic _board;
        private static bool _tablutAsked;
        private bool _lichUp, _lichReturning, _tablutWaiting;

        public static int TablutLast;
        public static bool TablutJustEnded;

        public static int TablutLosses;

        private static readonly System.Reflection.PropertyInfo OpposingAgentProperty =
            typeof(SandBox.BoardGames.MissionLogics.MissionBoardGameLogic).GetProperty("OpposingAgent");

        private static bool MightHaveBookClub(Base b, bool preview, PreviewState state)
        {
            if (b != Sanctum) return false;
            if (preview || state != null) return state != null && state.Visitor;
            if (TestClubVisit) return true;
            var p = Paths;
            return p != null && p.Path == CampaignBehaviors.SotorPath.Lich && p.Step == CampaignBehaviors.SotorPathStep.Risen
                   && p.Get(CampaignBehaviors.SotorMythicPathBehavior.KAwake) > 0;
        }

        public override void OnBehaviorInitialize()
        {
            base.OnBehaviorInitialize();
            _bookParts.Clear();
            TablutLosses = 0;
            TagTablutSeats();
        }

        private void TagTablutSeats()
        {
            var board = Mission.GetMissionBehavior<SandBox.BoardGames.MissionLogics.MissionBoardGameLogic>();
            if (board == null) return;
            try
            {
                GameEntity his = FindSceneSeat(LichSeat), guest = FindSceneSeat(VisitorSeat);
                bool chairs = his?.GetFirstScriptOfType<Chair>() != null && guest?.GetFirstScriptOfType<Chair>() != null;
                if (!chairs)
                {
                    his = HiddenChair();
                    guest = HiddenChair();
                }
                guest?.AddTag(OpponentSeatTag);
                his?.AddTag(PlayerSeatTag);
                SotorLog.Info(chairs
                    ? $"Mythic base: Tablut's seats tagged, {guest.Name} his and {his.Name} yours."
                    : "Mythic base: the book club's chairs are not in the scene; Tablut's seats are two hidden chairs (no game).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: tagging Tablut's seats failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private GameEntity HiddenChair()
        {
            GameEntity e = GameEntity.Instantiate(Mission.Scene, ChairPrefab, FrameAt(_base.MentorSpot - new Vec3(0f, 0f, 50f), Vec2.Forward), true);
            Chair chair = e?.GetFirstScriptOfType<Chair>();
            if (chair != null) chair.SetDisabledAndMakeInvisible(true);
            return e;
        }

        private void EnableTablut()
        {
            var board = Mission.GetMissionBehavior<SandBox.BoardGames.MissionLogics.MissionBoardGameLogic>();
            if (board == null || Mission.Scene.FindEntityWithTag(OpponentSeatTag)?.GetFirstScriptOfType<Chair>() == null) return;
            if (Mission.Scene.FindEntityWithTag("boardgame") == null)
            {
                SotorLog.Warn("Mythic base: no board on the book club's table (tag boardgame); no Tablut.");
                return;
            }
            _board = board;
            _board.GameEnded += OnTablutEnded;
            SotorLog.Info("Mythic base: Tablut is on the table.");
        }

        public static bool TablutReady
        {
            get
            {
                var m = Mission.Current?.GetMissionBehavior<SotorMythicBaseMission>();
                return m != null && m._board != null && (!m._lichUp || YouSitAtTheBoard) && !m._tablutWaiting && !m._board.IsGameInProgress
                       && m._visitor != null && m._visitor.IsActive() && m._mentor != null && m._mentor.IsActive()
                       && TaleWorlds.CampaignSystem.Settlements.Settlement.CurrentSettlement?.LocationComplex != null && CampaignMission.Current != null;
            }
        }

        public static void AskTablut() => _tablutAsked = true;

        public static bool TablutWaiting => Mission.Current?.GetMissionBehavior<SotorMythicBaseMission>()?._tablutWaiting == true;

        private static bool _tablutOffAsked;

        public static void CallOffTablut() => _tablutOffAsked = true;

        public static bool YouSitAtTheBoard
        {
            get
            {
                try
                {
                    var chair = Mission.Current?.Scene?.FindEntityWithTag(PlayerSeatTag)?.GetFirstScriptOfType<Chair>();
                    return chair != null && Agent.Main != null && chair.IsAgentFullySitting(Agent.Main);
                }
                catch
                {
                    return false;
                }
            }
        }

        public static bool TablutKnownThisSession;

        public static void ResetTablut()
        {
            TablutLast = 0;
            TablutJustEnded = false;
            TablutKnownThisSession = false;
            _tablutAsked = _tablutOffAsked = false;
        }

        private void TickTablut()
        {
            if (_board == null) return;
            if (_tablutOffAsked)
            {
                _tablutOffAsked = false;
                if (_tablutWaiting && !_board.IsGameInProgress && _board.OpposingAgent != null)
                {
                    _tablutWaiting = false;

                    _board.SetGameOver(SandBox.BoardGames.GameOverEnum.PlayerCanceledTheGame);
                    SotorLog.Info("Mythic base: Tablut called off before it began; the Ancient Lich takes his seat back.");
                }
            }
            if (_tablutAsked) SetUpTablut();

            if (_tablutWaiting && !_board.IsGameInProgress && _board.OpposingAgent != null && _board.CheckIfBothSidesAreSitting())
            {
                _tablutWaiting = false;
                SotorLog.Info("Mythic base: both sit; the Tablut game begins.");
                _board.StartBoardGame();
            }
            if (_lichReturning) TickLichReturn();
        }

        private void SetUpTablut()
        {
            _tablutAsked = false;
            if (_visitor == null || !_visitor.IsActive() || _mentor == null || !_mentor.IsActive()) return;
            try
            {
                var component = _visitor.GetComponent<CampaignAgentComponent>();
                if (component == null)
                {
                    SotorLog.Warn("Mythic base: the Visiting Lich has no campaign component; no Tablut.");
                    return;
                }
                var navigator = component.AgentNavigator ?? component.CreateAgentNavigator();
                if (navigator.GetBehaviorGroup<SandBox.Missions.AgentBehaviors.InterruptingBehaviorGroup>() == null)
                    navigator.AddBehaviorGroup<SandBox.Missions.AgentBehaviors.InterruptingBehaviorGroup>();
                OpposingAgentProperty.SetValue(_board, _visitor);
                Campaign.Current?.GetCampaignBehavior<SandBox.CampaignBehaviors.BoardGameCampaignBehavior>()?.SetBetAmount(0);
                _board.SetBoardGame(CultureObject.BoardGameType.Tablut);
                _board.SetCurrentDifficulty(Helpers.BoardGameHelper.AIDifficulty.Hard);
                _tablutWaiting = true;

                _lichReturning = false;
                if (!_lichUp) GiveUpHisSeat();
                SotorLog.Info("Mythic base: Tablut set up (the Visiting Lich on hard); waiting for you to sit in the Ancient Lich's chair.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: setting up Tablut failed ({ex.GetType().Name}): {ex.Message}");
                _tablutWaiting = false;
            }
        }

        private void GiveUpHisSeat()
        {
            _lichUp = true;
            if (_mentor.IsUsingGameObject) _mentor.StopUsingGameObject(true);
            GameEntity board = Mission.Scene.FindEntityWithTag("boardgame");
            GameEntity his = Mission.Scene.FindEntityWithTag(PlayerSeatTag), guest = Mission.Scene.FindEntityWithTag(OpponentSeatTag);
            if (board == null || his == null || guest == null) return;
            Vec2 centre = board.GlobalPosition.AsVec2;
            Vec2 axis = guest.GlobalPosition.AsVec2 - his.GlobalPosition.AsVec2;
            Vec2 side = axis.LengthSquared > 0.01f ? new Vec2(-axis.y, axis.x).Normalized() : Vec2.Side;
            Vec2 you = (_player != null && _player.IsActive() ? _player.Position.AsVec2 : _base.PlayerSpawn.AsVec2) - centre;
            if (Vec2.DotProduct(side, you) < 0f) side = -side;
            Vec2 at = centre + side * WatchFromTable;
            var target = new WorldPosition(Mission.Scene, UIntPtr.Zero, new Vec3(at.x, at.y, Floor), false);
            Vec2 face = (centre - at).Normalized();
            _mentor.SetScriptedPositionAndDirection(ref target, face.RotationInRadians, false,
                Agent.AIScriptedFrameFlags.DoNotRun | Agent.AIScriptedFrameFlags.NoAttack);
            SotorLog.Info($"Mythic base: the Ancient Lich gives up his seat and watches from ({at.x:0.00}, {at.y:0.00}).");
        }

        private const float WatchFromTable = 1.1f;

        private void OnTablutEnded()
        {
            try
            {
                _tablutWaiting = false;
                int state = (int)_board.BoardGameFinalState;
                _lichReturning = true;
                if (state == 0) return;
                TablutLast = state;
                TablutJustEnded = true;
                SotorLog.Info($"Mythic base: the Tablut game is over ({(state == 1 ? "you won" : state == 2 ? "he won" : "a draw")}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: the end of the Tablut game failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void TickLichReturn()
        {
            if (_mentor == null || !_mentor.IsActive() || !_seatPoints.TryGetValue(LichSeat, out var point))
            {
                _lichUp = _lichReturning = false;
                return;
            }
            if (_board.IsGameInProgress || point.HasUser || (Agent.Main != null && Agent.Main.CurrentlyUsedGameObject == point)) return;
            _lichUp = _lichReturning = false;
            _mentor.DisableScriptedMovement();
            TakeSeat(_mentor, point);
            SotorLog.Info("Mythic base: the Ancient Lich takes his seat back.");
        }

        private const string BookDownPose = "act_conversation_nervous_loop";
        private ActionIndexCache _pose;
        private bool _posing;
        private string _poseName;
        private float _poseCheck;

        private void SetPose(string action)
        {
            if (_mentor == null || !_mentor.IsActive()) return;
            try
            {
                _poseName = action;
                _posing = !string.IsNullOrEmpty(action);
                _pose = _posing ? ActionIndexCache.Create(action) : ActionIndexCache.act_none;
                _mentor.SetActionChannel(0, _pose, true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
                SotorLog.Info($"Mythic base: the Ancient Lich's pose is {(_posing ? action : "none")}.");
            }
            catch (Exception ex)
            {
                _posing = false;
                SotorLog.Warn($"Mythic base: the pose {action} failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void KeepPose(float dt)
        {
            if (!_posing || _mentor == null || !_mentor.IsActive()) return;
            _poseCheck += dt;
            if (_poseCheck < 1f) return;
            _poseCheck = 0f;
            if (Campaign.Current?.ConversationManager?.IsConversationInProgress == true) return;
            if (_mentor.GetCurrentAction(0) != _pose) SetPose(_poseName);
        }

        private static bool _walkBackAsked;
        private bool _walkingBack;
        private float _walkTime;
        private const float WalkBackLimit = 60f, ArrivedWithin = 0.7f;

        public static void WalkBackToBook() => _walkBackAsked = true;

        private void StartWalkBack()
        {
            _walkBackAsked = false;
            if (_base != Sanctum || _mentor == null || !_mentor.IsActive()) return;
            try
            {
                if (!_seatPoints.ContainsKey(LichSeat) && !BuildReadingSpot(_mentor.LookDirection.AsVec2)) return;
                Vec3 to = _seatPoints[LichSeat].GameEntity.GlobalPosition;
                var target = new WorldPosition(Mission.Scene, UIntPtr.Zero, to, false);
                _mentor.SetScriptedPosition(ref target, false, Agent.AIScriptedFrameFlags.DoNotRun | Agent.AIScriptedFrameFlags.NoAttack);
                _walkingBack = true;
                _walkTime = 0f;
                SotorLog.Info($"Mythic base: the Ancient Lich walks back to his book, ({_mentor.Position.x:0.0}, {_mentor.Position.y:0.0}) to ({to.x:0.0}, {to.y:0.0}), "
                              + $"{_mentor.Position.AsVec2.Distance(to.AsVec2):0.0} m.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: the walk back to his book failed to start ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void TickWalkBack(float dt)
        {
            if (_mentor == null || !_mentor.IsActive() || !_seatPoints.TryGetValue(LichSeat, out var point))
            {
                _walkingBack = false;
                return;
            }
            _walkTime += dt;
            Vec3 to = point.GameEntity.GlobalPosition;
            float left = _mentor.Position.AsVec2.Distance(to.AsVec2);
            if (left > ArrivedWithin && _walkTime < WalkBackLimit) return;
            _walkingBack = false;
            _mentor.DisableScriptedMovement();
            if (left > ArrivedWithin)
            {
                SotorLog.Warn($"Mythic base: the Ancient Lich did not reach his book in {WalkBackLimit:0} s ({left:0.0} m short; no path "
                              + "through the doorway?); he is set down there.");
                _mentor.TeleportToPosition(to);
            }
            else SotorLog.Info($"Mythic base: the Ancient Lich reached his book in {_walkTime:0.0} s.");
            Seat(_mentor, LichSeat, reading: true);
            LichReadingNow = true;
        }

        private Agent _fighter;

        private SotorElderFury _elderFury;
        private Action<bool> _fightDone;
        private bool _fightOver;
        private float _endDelay;
        private bool _leaving;

        public override void OnMissionTick(float dt)
        {
            base.OnMissionTick(dt);
            if (_leaving) return;
            try
            {
                if (_fightOver)
                {

                    _endDelay += dt;
                    if (_endDelay > 3f) Leave("the fight is over");
                    return;
                }
                if (_fighter != null)
                {
                    _elderFury?.Tick(Mission);
                    return;
                }
                TickPhylacteryHum();
                TickBand(dt);

                if (_poolCheck > 0f) TickPoolCheck(dt);
                if (_rising != Rising.None)
                {
                    TickRising(dt);
                    return;
                }
                if (TickBloodKiss(dt)) return;
                if (TickWedding(dt)) return;

                if (SotorServantTrial.HoldsTheRoom) return;
                KeepSeated(dt);
                KeepPose(dt);
                TickDrinking(dt);
                if (Campaign.Current?.ConversationManager?.IsConversationInProgress == true) return;
                TickTablut();
                if (_walkBackAsked) StartWalkBack();
                if (_walkingBack) TickWalkBack(dt);

                if (!_firstLordShown && _mentor != null && _base == GraveyardLich && Paths != null
                    && Paths.ShowFirstLordAtGraveyard) ShowFirstLord();

                var after = CampaignBehaviors.SotorMentorDuel.TakeLeave();
                if (after != null)
                {

                    if (_base == Sanctum && after == (Action)CampaignBehaviors.SotorMythicMenusBehavior.Ascend)
                    {
                        BeginRising();
                        return;
                    }
                    CampaignBehaviors.SotorMentorDuel.Pending = after;
                    Leave("a rite waits on the menu");
                    return;
                }

                var request = CampaignBehaviors.SotorMentorDuel.TakeRequest();
                if (request != null)
                {
                    StartFight(request);
                    return;
                }

                if (!_preview && Paths?.Path == CampaignBehaviors.SotorPath.None) Leave("the path is closed");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: tick failed ({ex.GetType().Name}): {ex.Message}");
                Leave("an error");
            }
        }

        public enum WeddingTalks { None, Ceremony, Spared }

        public static WeddingTalks WeddingTalkNow { get; private set; }

        private static bool _weddingAsked, _executionAsked, _callOffAsked;
        private static int _tranceAsked;

        public static void AskWedding() => _weddingAsked = true;
        public static void AskExecution() => _executionAsked = true;
        public static void AskCallOff() => _callOffAsked = true;
        public static void WeddingTrance(bool on) => _tranceAsked = on ? 1 : -1;

        private const string WeddingLichSpot = "sp_wedding_lich", WeddingPlayerSpot = "sp_wedding_player", WeddingSpouseSpot = "sp_wedding_spouse";
        private static readonly Vec3 WeddingLichAt = new Vec3(152.9f, 36.55f, -5.8f);
        private const float WeddingAhead = 1.5f, WeddingRing = 1.5f, WeddingFloor = -6.2f, WeddingPoolRim = 5.2f;

        private const string TranceParticle = "general_life_buff", ExecutionSound = "sotor_bats_loop";
        private const sbyte TranceBone = 1;

        private Agent _spouse;
        private Hero _spouseHero;
        private bool _weddingOn, _weddingTalkSeen, _executionShown;
        private float _weddingIdle;
        private GameEntity _tranceEntity;
        private ParticleSystem _trance;

        private bool TickWedding(float dt)
        {
            if (_tranceAsked != 0)
            {
                SetTrance(_tranceAsked > 0);
                _tranceAsked = 0;
            }
            if (_fade != 0)
            {
                TickFade(dt);
                return true;
            }
            if (_executionShown) return true;
            if (Campaign.Current?.ConversationManager?.IsConversationInProgress == true)
            {
                if (_weddingOn) _weddingTalkSeen = true;
                return _weddingOn;
            }
            if (_weddingAsked)
            {
                _weddingAsked = false;
                BeginWedding();
                return true;
            }
            if (_executionAsked)
            {
                _executionAsked = false;
                ShowExecution();
                return true;
            }
            if (_callOffAsked)
            {
                _callOffAsked = false;
                CallOffWedding("called off");
                return true;
            }
            if (!_weddingOn) return false;

            _weddingIdle += dt;
            if (_weddingTalkSeen || _weddingIdle > 4f)
            {
                SotorLog.Warn("Mythic base: the wedding's talk ended with nothing asked; the wedding is called off.");
                CallOffWedding("its talk ended");
            }
            return true;
        }

        private void BeginWedding()
        {
            _spouseHero = Hero.MainHero?.Spouse;
            if (_spouseHero == null || !_spouseHero.IsAlive || _mentor == null || !_mentor.IsActive())
            {
                SotorLog.Warn($"Mythic base: no wedding ({(_spouseHero == null ? "no spouse" : !_spouseHero.IsAlive ? "the spouse is dead" : "no Ancient Lich")}).");
                return;
            }
            SotorLog.Info($"Mythic base: the wedding of {_spouseHero.Name} begins; the room fades.");

            FadeThrough(() =>
            {
                if (_spouse != null) RemoveSpouse();
                PlaceWedding();
            }, () => StartWeddingTalk(WeddingTalks.Ceremony));
        }

        private void PlaceWedding()
        {
            Vec3 lich = WeddingLichAt;
            Vec2 face = (BloodPoolCentre.AsVec2 - lich.AsVec2).Normalized();
            if (TrySpot(WeddingLichSpot, ref lich, ref face)) { }
            Vec2 toHim = -face;
            Vec2 right = new Vec2(toHim.y, -toHim.x);
            Vec2 centre = lich.AsVec2 + face * WeddingAhead;
            const float d = 0.7071f;
            Vec2 me = centre + (toHim * -d - right * d) * WeddingRing;
            Vec2 them = centre + (toHim * -d + right * d) * WeddingRing;
            Vec2 fromPool = them - BloodPoolCentre.AsVec2;
            if (fromPool.Length < WeddingPoolRim) them = BloodPoolCentre.AsVec2 + fromPool.Normalized() * WeddingPoolRim;
            Vec3 meAt = new Vec3(me.x, me.y, WeddingFloor), themAt = new Vec3(them.x, them.y, WeddingFloor);
            Vec2 meFace = (lich.AsVec2 - me).Normalized(), themFace = (lich.AsVec2 - them).Normalized();
            TrySpot(WeddingPlayerSpot, ref meAt, ref meFace);
            TrySpot(WeddingSpouseSpot, ref themAt, ref themFace);

            Stand(_mentor, lich + new Vec3(0f, 0f, 0.3f), face);
            Agent player = Agent.Main ?? _player;
            if (player != null && player.IsActive())
            {
                player.TeleportToPosition(meAt + new Vec3(0f, 0f, 0.4f));
                player.LookDirection = new Vec3(meFace.x, meFace.y, 0f);
            }
            _spouse = Mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(_spouseHero.CharacterObject))
                .Team(Mission.PlayerTeam)
                .InitialPosition(themAt + new Vec3(0f, 0f, 0.4f))
                .InitialDirection(themFace)
                .NoHorses(true)
                .CivilianEquipment(true));
            var talk = Mission.GetMissionBehavior<MissionConversationLogic>();
            if (talk != null && _spouse != null) Uninteractable(talk).Add(_spouse);
            CampaignBehaviors.SotorLichDialogs.WeddingSpouse = _spouse;
            _weddingOn = _spouse != null;
            if (_weddingOn) SpawnGuests();
            SetTrance(true);
            SotorLog.Info($"Mythic base: the wedding: the Ancient Lich at ({lich.x:0.0}, {lich.y:0.0}), you at ({meAt.x:0.0}, {meAt.y:0.0}), "
                          + $"{_spouseHero.Name} at ({themAt.x:0.0}, {themAt.y:0.0}){(_spouse == null ? " (NOT spawned)" : "")}.");
        }

        internal static void WeddingPlaces(Scene scene, out Vec3 you, out Vec2 youFace, out Vec3 other, out Vec2 otherFace)
        {
            Vec3 lich = WeddingLichAt;
            Vec2 face = (BloodPoolCentre.AsVec2 - lich.AsVec2).Normalized();
            StaticSpot(scene, WeddingLichSpot, ref lich, ref face);
            Vec2 toHim = -face;
            Vec2 right = new Vec2(toHim.y, -toHim.x);
            Vec2 centre = lich.AsVec2 + face * WeddingAhead;
            const float d = 0.7071f;
            Vec2 me = centre + (toHim * -d - right * d) * WeddingRing;
            Vec2 them = centre + (toHim * -d + right * d) * WeddingRing;
            Vec2 fromPool = them - BloodPoolCentre.AsVec2;
            if (fromPool.Length < WeddingPoolRim) them = BloodPoolCentre.AsVec2 + fromPool.Normalized() * WeddingPoolRim;
            you = new Vec3(me.x, me.y, WeddingFloor);
            other = new Vec3(them.x, them.y, WeddingFloor);
            youFace = (lich.AsVec2 - me).Normalized();
            otherFace = (lich.AsVec2 - them).Normalized();
            StaticSpot(scene, WeddingPlayerSpot, ref you, ref youFace);
            StaticSpot(scene, WeddingSpouseSpot, ref other, ref otherFace);
        }

        private static void StaticSpot(Scene scene, string name, ref Vec3 at, ref Vec2 face)
        {
            GameEntity spot = null;
            try { spot = scene?.FindEntityWithTag(name) ?? scene?.FindEntityWithName(name); } catch { }
            if (spot == null) return;
            MatrixFrame f = spot.GetGlobalFrame();
            at = f.origin;
            if (f.rotation.f.AsVec2.LengthSquared > 0.01f) face = f.rotation.f.AsVec2.Normalized();
        }

        private bool TrySpot(string name, ref Vec3 at, ref Vec2 face)
        {
            GameEntity spot = FindSpot(name);
            if (spot == null) return false;
            MatrixFrame f = spot.GetGlobalFrame();
            at = f.origin;
            if (f.rotation.f.AsVec2.LengthSquared > 0.01f) face = f.rotation.f.AsVec2.Normalized();
            return true;
        }

        private void Stand(Agent agent, Vec3 at, Vec2 face)
        {
            if (agent == null || !agent.IsActive()) return;
            try
            {
                agent.TeleportToPosition(at);
                agent.LookDirection = new Vec3(face.x, face.y, 0f);
                var wp = new WorldPosition(Mission.Scene, UIntPtr.Zero, at, false);
                agent.SetScriptedPositionAndDirection(ref wp, face.RotationInRadians, false, Agent.AIScriptedFrameFlags.None);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: placing {agent.Character?.StringId} failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void StartWeddingTalk(WeddingTalks talk)
        {
            WeddingTalkNow = talk;
            _weddingTalkSeen = false;
            _weddingIdle = 0f;
            try
            {
                Mission.GetMissionBehavior<MissionConversationLogic>()?.StartConversation(_mentor, false);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: the wedding's talk did not start ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void ShowExecution()
        {
            WeddingTalkNow = WeddingTalks.None;
            Hero spouse = _spouseHero;
            if (spouse == null || !spouse.IsAlive)
            {
                CallOffWedding("no spouse to execute");
                return;
            }
            if (!spouse.CanDie(KillCharacterAction.KillCharacterActionDetail.Executed))
            {

                var refused = SotorText.GetObject("sotor_undead_refused");
                refused.SetTextVariable("NAME", spouse.Name);
                InformationManager.DisplayMessage(new InformationMessage(refused.ToString(), Colors.Magenta));
                Spare();
                return;
            }
            try
            {
                _executionShown = true;
                var native = HeroExecutionSceneNotificationData.CreateForPlayerExecutingHero(spouse, null);
                MBInformationManager.ShowSceneNotification(new CampaignBehaviors.SotorSpouseExecutionScene(native, PlayExecutionSound, executed =>
                {
                    _executionShown = false;
                    if (executed) FadeThrough(KillSpouse, () => StartWeddingTalk(WeddingTalks.None));
                    else Spare();
                }));
                SotorLog.Info("Mythic base: the wedding's execution scene.");
            }
            catch (Exception ex)
            {
                _executionShown = false;
                SotorLog.Warn($"Mythic base: the wedding's execution scene failed ({ex.GetType().Name}): {ex.Message}; called off.");
                CallOffWedding("the execution scene failed");
            }
        }

        private void Spare()
        {
            SotorLog.Info("Mythic base: the execution was backed out of.");
            FadeThrough(() => SetTrance(true), () => StartWeddingTalk(WeddingTalks.Spared));
        }

        private const string ExecutionSoundFile = "bats_loop.ogg";

        private static void PlayExecutionSound() => SotorSound.Play2D(ExecutionSound, ExecutionSoundFile);

        private void KillSpouse()
        {
            Hero spouse = _spouseHero;
            RemoveSpouse();
            if (spouse == null || !spouse.IsAlive) return;
            try
            {
                Paths?.SetValue(CampaignBehaviors.SotorMythicPathBehavior.KSpouseFemale, spouse.IsFemale ? 1 : 2);
                CampaignBehaviors.SotorUndeadLordsBehavior.EndPregnancy(spouse);
                KillCharacterAction.ApplyByExecution(spouse, Hero.MainHero, true, false);
                if (spouse.IsAlive)
                {
                    SotorLog.Warn($"Mythic base: native refused to execute the spouse {spouse.Name}.");
                    return;
                }
                Paths?.SetFlag(CampaignBehaviors.SotorMythicPathBehavior.KSpouseGiven, true);
                WeddingCalledOff = false;
                Paths?.RefreshQuest();
                SotorLog.Info($"Mythic base: {spouse.Name} was sacrificed at the wedding.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: the spouse's death failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void CallOffWedding(string why)
        {
            WeddingTalkNow = WeddingTalks.None;
            SotorLog.Info($"Mythic base: the wedding ends ({why}); the room fades and the spouse goes.");
            FadeThrough(() =>
            {
                RemoveSpouse();
                WeddingCalledOff = true;
            }, null);
        }

        public static bool WeddingCalledOff { get; private set; }

        public static void ForgetCalledOff() => WeddingCalledOff = false;

        private void RemoveSpouse()
        {
            SetTrance(false);
            try { if (_spouse != null && _spouse.IsActive()) _spouse.FadeOut(true, false); } catch { }
            _spouse = null;
            _weddingOn = false;
            CampaignBehaviors.SotorLichDialogs.WeddingSpouse = null;
        }

        private void SetTrance(bool on)
        {
            try
            {
                if (!on)
                {
                    if (_trance == null) return;
                    var visuals = _spouse?.AgentVisuals;
                    try { visuals?.GetSkeleton()?.RemoveBoneComponent(TranceBone, _trance); } catch { }
                    try { if (_tranceEntity != null) visuals?.RemoveChildEntity(_tranceEntity, 0); } catch { }
                    _trance = null;
                    _tranceEntity = null;
                    return;
                }
                if (_trance != null || _spouse == null || !_spouse.IsActive()) return;
                var skeleton = _spouse.AgentVisuals?.GetSkeleton();
                if (skeleton == null || TranceBone >= skeleton.GetBoneCount()) return;
                var child = GameEntity.CreateEmpty(Mission.Scene, true, true, true);
                var frame = MatrixFrame.Identity;
                var ps = ParticleSystem.CreateParticleSystemAttachedToEntity(TranceParticle, child, ref frame);
                if (ps == null)
                {
                    child.Remove(0);
                    return;
                }
                _spouse.AgentVisuals.AddChildEntity(child);
                skeleton.AddComponentToBone(TranceBone, ps);
                _trance = ps;
                _tranceEntity = child;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: the trance's glow failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void EndWeddingState()
        {
            WeddingTalkNow = WeddingTalks.None;
            WeddingCalledOff = false;
            _weddingAsked = _executionAsked = _callOffAsked = false;
            _tranceAsked = 0;
            CampaignBehaviors.SotorLichDialogs.WeddingSpouse = null;
        }

        private static readonly (Vec3 At, Vec2 Face, bool Woman, int Set)[] WeddingGuests =
        {
            (new Vec3(149.00f, 39.25f, -5.91f), new Vec2(0.6651f, -0.7468f), false, 0),
            (new Vec3(149.00f, 40.05f, -5.73f), new Vec2(0.5661f, -0.8244f), true, 8),
            (new Vec3(149.00f, 40.85f, -5.54f), new Vec2(0.4878f, -0.8730f), false, 1),
            (new Vec3(149.00f, 33.85f, -5.92f), new Vec2(0.6637f, 0.7480f), true, 9),
            (new Vec3(149.00f, 32.95f, -5.91f), new Vec2(0.5542f, 0.8324f), false, 2),
            (new Vec3(149.00f, 32.05f, -5.89f), new Vec2(0.4702f, 0.8826f), true, 10),
            (new Vec3(149.00f, 31.15f, -5.83f), new Vec2(0.4058f, 0.9140f), false, 3),
            (new Vec3(147.85f, 39.25f, -5.84f), new Vec2(0.7965f, -0.6047f), true, 10),
            (new Vec3(147.85f, 40.10f, -5.65f), new Vec2(0.7076f, -0.7066f), false, 2),
            (new Vec3(147.85f, 40.95f, -5.45f), new Vec2(0.6284f, -0.7779f), true, 8),
            (new Vec3(147.85f, 33.85f, -5.97f), new Vec2(0.7954f, 0.6061f), false, 1),
            (new Vec3(147.85f, 32.95f, -5.94f), new Vec2(0.7017f, 0.7125f), true, 9),
            (new Vec3(147.85f, 32.05f, -5.88f), new Vec2(0.6189f, 0.7854f), false, 0),
            (new Vec3(147.85f, 31.15f, -5.82f), new Vec2(0.5490f, 0.8358f), true, 8),
            (new Vec3(146.75f, 41.50f, -5.35f), new Vec2(0.6850f, -0.7285f), false, 4),
            (new Vec3(146.70f, 31.35f, -5.83f), new Vec2(0.6702f, 0.7422f), true, 11),
            (new Vec3(146.70f, 30.45f, -5.78f), new Vec2(0.6100f, 0.7924f), false, 5),

        };

        private static readonly string[][] GuestSets =
        {
            new[] { "imperial_robes", "", "empire_cape_a", "fine_town_boots" },
            new[] { "eastern_silk_clothing", "", "", "fine_town_boots" },
            new[] { "nordic_tunic", "", "scarf", "fine_town_boots" },
            new[] { "aserai_tunic_waistcoat", "", "", "folded_town_boots" },
            new[] { "fine_town_tunic", "", "scarf", "folded_town_boots" },
            new[] { "merchants_fur_coat", "merchants_hat", "", "strapped_leather_boots" },
            new[] { "khuzait_civil_coat", "", "", "leather_shoes" },
            new[] { "battania_civil_c", "", "", "strapped_shoes" },
            new[] { "vlandian_noble_woman_dress", "", "", "ladys_shoe" },
            new[] { "vlandian_dress", "headscarf_c", "", "ladys_shoe" },
            new[] { "empire_dress_b", "", "scarf", "ladys_shoe" },
            new[] { "fine_southern_dress", "", "", "ladys_shoe" },
            new[] { "vlandian_corset_dress", "", "", "ladys_shoe" },
            new[] { "empire_dress", "", "wrapped_scarf", "fine_town_boots" },
        };

        private const string GuestMan = "sotor_gravemoot_skeleton_townsman", GuestMerchant = "sotor_gravemoot_skeleton_merchant",
                             GuestWoman = "sotor_gravemoot_skeleton_townswoman";
        private readonly List<Agent> _guests = new List<Agent>();

        private void SpawnGuests()
        {

            if (_guests.Any(g => g != null && g.IsActive())) return;
            _guests.Clear();
            CharacterObject man = MBObjectManager.Instance.GetObject<CharacterObject>(GuestMan);
            CharacterObject merchant = MBObjectManager.Instance.GetObject<CharacterObject>(GuestMerchant) ?? man;
            CharacterObject woman = MBObjectManager.Instance.GetObject<CharacterObject>(GuestWoman) ?? man;
            if (man == null)
            {
                SotorLog.Warn($"Mythic base: no wedding guests ({GuestMan} not found).");
                return;
            }
            var talk = Mission.GetMissionBehavior<MissionConversationLogic>();
            int men = 0;
            foreach (var g in WeddingGuests)
            {
                CharacterObject who = g.Woman ? woman : (men++ % 3 == 2 ? merchant : man);
                try
                {
                    var data = new AgentBuildData(new SimpleAgentOrigin(who))
                        .Team(Mission.PlayerTeam)
                        .InitialPosition(g.At + new Vec3(0f, 0f, 0.3f))
                        .InitialDirection(g.Face)
                        .NoHorses(true)
                        .CivilianEquipment(true)
                        .Equipment(GuestOutfit(who, GuestSets[g.Set]));
                    Monster monster = null;
                    try { monster = TaleWorlds.Core.FaceGen.GetMonsterWithSuffix(who.Race, "_settlement"); } catch { }
                    if (monster != null) data.Monster(monster);
                    Agent a = Mission.SpawnAgent(data);
                    if (a == null) continue;
                    a.SetMortalityState(Agent.MortalityState.Invulnerable);
                    try { a.SetAgentFlags(a.GetAgentFlags() & ~AgentFlag.CanAttack); } catch { }
                    if (talk != null) Uninteractable(talk).Add(a);
                    _guests.Add(a);
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Mythic base: a wedding guest failed ({ex.GetType().Name}): {ex.Message}");
                }
            }
            SotorLog.Info($"Mythic base: {_guests.Count} of {WeddingGuests.Length} wedding guests stand in the ritual room (Mort's risen dead in their best).");
        }

        internal static CharacterObject GuestTroop(bool woman, bool merchant)
        {
            CharacterObject man = MBObjectManager.Instance.GetObject<CharacterObject>(GuestMan);
            if (woman) return MBObjectManager.Instance.GetObject<CharacterObject>(GuestWoman) ?? man;
            return merchant ? MBObjectManager.Instance.GetObject<CharacterObject>(GuestMerchant) ?? man : man;
        }

        internal static Equipment GuestOutfitFor(CharacterObject who, int set, string head = null)
        {
            string[] s = (string[])GuestSets[Math.Max(0, Math.Min(GuestSets.Length - 1, set))].Clone();
            if (head != null) s[1] = head;
            return GuestOutfit(who, s);
        }

        private static Equipment GuestOutfit(CharacterObject who, string[] set)
        {
            Equipment eq = (who.FirstCivilianEquipment ?? who.FirstBattleEquipment ?? new Equipment()).Clone(false);
            for (EquipmentIndex i = EquipmentIndex.WeaponItemBeginSlot; i < EquipmentIndex.NumAllWeaponSlots; i++) eq[i] = default(EquipmentElement);
            eq[EquipmentIndex.Gloves] = default(EquipmentElement);
            PutItem(eq, EquipmentIndex.Body, set[0]);
            PutItem(eq, EquipmentIndex.Head, set[1]);
            PutItem(eq, EquipmentIndex.Cape, set[2]);
            PutItem(eq, EquipmentIndex.Leg, set[3]);
            return eq;
        }

        private static void PutItem(Equipment eq, EquipmentIndex slot, string id)
        {
            ItemObject item = string.IsNullOrEmpty(id) ? null : MBObjectManager.Instance.GetObject<ItemObject>(id);
            eq[slot] = item != null ? new EquipmentElement(item) : default(EquipmentElement);
        }

        private void RemoveGuests(string why)
        {
            int n = 0;
            foreach (Agent a in _guests)
                if (a != null && a.IsActive()) { try { a.FadeOut(true, false); n++; } catch { } }
            _guests.Clear();
            if (n > 0) SotorLog.Info($"Mythic base: the {n} wedding guests are gone ({why}).");
        }

        internal static void BloodKiss()
        {
            var m = Mission.Current?.GetMissionBehavior<SotorMythicBaseMission>();
            if (m == null || m._player == null || !m._player.IsActive())
            {
                CampaignBehaviors.SotorMentorDialogs.OnAccepted(CampaignBehaviors.SotorPath.Vampire);
                return;
            }
            m._kissStage = KissCollapse;
            m._kissTimer = 0f;
        }

        private const int KissCollapse = 1, KissFalling = 2, KissFading = 3, KissBlack = 4, KissRising = 5, KissStanding = 6;
        private const float KissFallTime = 1.3f, KissStandTime = 2.4f;
        private int _kissStage;
        private float _kissTimer;

        private bool TickBloodKiss(float dt)
        {
            if (_kissStage == 0) return false;
            _kissTimer += dt;
            switch (_kissStage)
            {
                case KissCollapse:
                    PlayAct(_player, "act_death_fall_back_heavy");
                    _kissStage = KissFalling;
                    _kissTimer = 0f;
                    SotorLog.Info("Mythic base: the Blood Kiss; the player collapses.");
                    return true;
                case KissFalling:
                    if (_kissTimer < KissFallTime) return true;
                    _kissStage = KissFading;
                    FadeThrough(KissInBlack, () =>
                    {
                        _kissStage = KissStanding;
                        _kissTimer = 0f;
                    });
                    return false;
                case KissBlack:

                    if (_kissTimer >= BlackTime - 0.4f)
                    {
                        PlayAct(_player, "act_stand_up_floor_1");
                        _kissStage = KissRising;
                    }
                    return false;
                case KissFading:
                case KissRising:
                    return false;
                case KissStanding:
                    if (_kissTimer < KissStandTime) return true;
                    _kissStage = 0;
                    if (_mentor != null && _mentor.IsActive())
                    {
                        Mission.GetMissionBehavior<MissionConversationLogic>()?.StartConversation(_mentor, false);
                        SotorLog.Info("Mythic base: risen from the Blood Kiss; the Elder speaks (Waking).");
                    }
                    return true;
            }
            return false;
        }

        private void KissInBlack()
        {
            try
            {
                CampaignBehaviors.SotorMentorDialogs.OnAccepted(CampaignBehaviors.SotorPath.Vampire);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: the Blood Kiss failed ({ex.GetType().Name}): {ex.Message}");
            }
            try
            {
                Vec3 at = _player != null && _player.IsActive() ? _player.Position : _base.PlayerSpawn;
                Vec2 toHim = (_mentor != null && _mentor.IsActive() ? _mentor.Position.AsVec2 : at.AsVec2 + Vec2.Forward) - at.AsVec2;
                Vec2 face = toHim.LengthSquared > 0.01f ? toHim.Normalized() : Vec2.Forward;
                Agent old = _player;
                _player = Mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(CharacterObject.PlayerCharacter))
                    .Team(Mission.PlayerTeam)
                    .InitialPosition(at + new Vec3(0f, 0f, 0.3f))
                    .InitialDirection(face)
                    .NoHorses(true)
                    .CivilianEquipment(true)
                    .Controller(AgentControllerType.Player));
                if (old != null && old.IsActive())
                {
                    old.Controller = AgentControllerType.AI;
                    old.FadeOut(true, false);
                }
                SotorLog.Info($"Mythic base: the fledgling's new body at ({at.x:0.0}, {at.y:0.0}), race {CharacterObject.PlayerCharacter?.Race}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: the fledgling's body could not be placed ({ex.GetType().Name}): {ex.Message}");
            }
            _kissStage = KissBlack;
            _kissTimer = 0f;
        }

        private static void PlayAct(Agent agent, string action)
        {
            if (agent == null || !agent.IsActive()) return;
            try
            {
                agent.SetActionChannel(0, ActionIndexCache.Create(action), true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: {action} could not be played ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private Action _inBlack, _afterFade;
        private int _fade;
        private float _fadeTimer;

        private void FadeThrough(Action inBlack, Action afterFade)
        {
            _inBlack = inBlack;
            _afterFade = afterFade;
            _fade = 1;
            _fadeTimer = 0f;
        }

        private void TickFade(float dt)
        {
            _fadeTimer += dt;
            switch (_fade)
            {
                case 1:
                    FadeOut(FadeOutTime);
                    _fade = 2;
                    _fadeTimer = 0f;
                    break;
                case 2:
                    if (_fadeTimer < FadeOutTime + 0.1f) break;
                    try { _inBlack?.Invoke(); }
                    catch (Exception ex) { SotorLog.Warn($"Mythic base: a step in the dark failed ({ex.GetType().Name}): {ex.Message}"); }
                    _fade = 3;
                    _fadeTimer = 0f;
                    break;
                case 3:
                    if (_fadeTimer < BlackTime) break;
                    FadeIn(FadeInTime);
                    _fade = 4;
                    _fadeTimer = 0f;
                    break;
                case 4:
                    if (_fadeTimer < FadeInTime * 0.5f) break;
                    _fade = 0;
                    Action after = _afterFade;
                    _inBlack = _afterFade = null;
                    try { after?.Invoke(); }
                    catch (Exception ex) { SotorLog.Warn($"Mythic base: a step after the fade failed ({ex.GetType().Name}): {ex.Message}"); }
                    break;
            }
        }

        private enum Rising { None, Execution, FadeOut, FadingOut, Black, FadingIn, Done }
        private Rising _rising;
        private float _riseTimer;
        private const string PlayerRisingSpot = "sp_player_ritual_room";

        private static readonly Vec3 BloodPoolCentre = new Vec3(141.71f, 36.51f, -5.52f);
        private static readonly Vec2 PhylacteryAt = new Vec2(156.0f, 36.5f);
        private const float PoolCheckAfter = 1.5f, PoolTooDeep = 1.0f;
        private float _poolCheck;

        private void TickPoolCheck(float dt)
        {
            _poolCheck -= dt;
            if (_poolCheck > 0f) return;
            _poolCheck = 0f;
            try
            {
                if (_player == null || !_player.IsActive()) return;
                Vec3 now = _player.Position;
                if (now.z >= BloodPoolCentre.z - PoolTooDeep)
                {
                    SotorLog.Info($"Mythic base: the risen player stands in the pool at height {now.z:0.00} (the candles at {BloodPoolCentre.z:0.00}).");
                    return;
                }
                if (_mentor == null || !_mentor.IsActive()) return;
                Vec2 his = _mentor.LookDirection.AsVec2;
                if (his.LengthSquared < 0.01f) his = Vec2.Forward;
                his = his.Normalized();
                _player.TeleportToPosition(_mentor.Position + new Vec3(his.x * 1.8f, his.y * 1.8f, 0.3f));
                SotorLog.Warn($"Mythic base: the risen player sank to {now.z:0.00} in the pool (the candles at {BloodPoolCentre.z:0.00}); moved before the Ancient Lich.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: the pool check failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
        private const float FadeOutTime = 0.8f, BlackTime = 1.5f, FadeInTime = 2.5f;

        private void BeginRising()
        {
            _rising = Rising.Execution;
            SotorLog.Info("Mythic base: the final rite in the ritual room; the execution scene.");
            try
            {
                var lich = CampaignBehaviors.SotorMentorDialogs.Lich;
                if (lich != null)
                {
                    MBInformationManager.ShowSceneNotification(new CampaignBehaviors.SotorLichExecutionScene(Hero.MainHero, lich,
                        () => { if (_rising == Rising.Execution) _rising = Rising.FadeOut; }));
                    return;
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: the execution scene failed ({ex.GetType().Name}): {ex.Message}; rising without it.");
            }
            _rising = Rising.FadeOut;
        }

        private void TickRising(float dt)
        {
            _riseTimer += dt;
            switch (_rising)
            {
                case Rising.FadeOut:
                    FadeOut(FadeOutTime);
                    _rising = Rising.FadingOut;
                    _riseTimer = 0f;
                    break;
                case Rising.FadingOut:
                    if (_riseTimer < FadeOutTime + 0.1f) break;
                    RiseHere();
                    _rising = Rising.Black;
                    _riseTimer = 0f;
                    break;
                case Rising.Black:
                    if (_riseTimer < BlackTime) break;
                    FadeIn(FadeInTime);
                    _rising = Rising.FadingIn;
                    _riseTimer = 0f;
                    break;
                case Rising.FadingIn:
                    if (_riseTimer < FadeInTime + 0.1f) break;

                    _rising = Rising.Done;
                    break;
                case Rising.Done:

                    _rising = Rising.None;
                    break;
            }
        }

        private void FadeOut(float seconds)
        {
            try
            {
#if BL13
                Mission.GetMissionBehavior<MissionCameraFadeView>()?.BeginFadeOut(seconds);
#else
                ScreenFadeController.BeginFadeOut(seconds);
#endif
            }
            catch (Exception ex) { SotorLog.Warn($"Mythic base: the fade to black failed ({ex.GetType().Name}): {ex.Message}"); }
        }

        private void FadeIn(float seconds)
        {
            try
            {
#if BL13
                Mission.GetMissionBehavior<MissionCameraFadeView>()?.BeginFadeIn(seconds);
#else
                ScreenFadeController.BeginFadeIn(seconds);
#endif
            }
            catch (Exception ex) { SotorLog.Warn($"Mythic base: the fade in failed ({ex.GetType().Name}): {ex.Message}"); }
        }

        private void RiseHere()
        {

            RemoveGuests("the rising");
            try
            {
                CampaignBehaviors.SotorMythicTransform.RiseLich();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: rising failed ({ex.GetType().Name}): {ex.Message}");
            }
            SetRoomStates();
            try
            {

                Vec3 at = _base.MentorSpot;
                Vec2 face = Vec2.Forward;
                GameEntity spot = FindNamed(PlayerRisingSpot);
                bool pool = false;
                if (spot != null)
                {
                    MatrixFrame f = spot.GetGlobalFrame();
                    at = f.origin;
                    if (f.rotation.f.AsVec2.LengthSquared > 0.01f) face = f.rotation.f.AsVec2.Normalized();
                }
                else if (_base == Sanctum)
                {
                    pool = true;
                    at = BloodPoolCentre;
                    Vec2 toHim = (_mentor != null && _mentor.IsActive() ? _mentor.Position.AsVec2 : PhylacteryAt) - at.AsVec2;
                    face = toHim.LengthSquared > 0.01f ? toHim.Normalized() : Vec2.Side;
                    _poolCheck = PoolCheckAfter;
                }
                else if (_mentor != null && _mentor.IsActive())
                {
                    Vec2 his = _mentor.LookDirection.AsVec2;
                    if (his.LengthSquared < 0.01f) his = Vec2.Forward;
                    his = his.Normalized();
                    at = _mentor.Position + new Vec3(his.x * 1.8f, his.y * 1.8f, 0f);
                    face = -his;
                }
                else if (_player != null)
                {
                    at = _player.Position;
                    face = _player.LookDirection.AsVec2.Normalized();
                }
                Agent old = _player;
                _player = Mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(CharacterObject.PlayerCharacter))
                    .Team(Mission.PlayerTeam)
                    .InitialPosition(at + new Vec3(0f, 0f, 0.3f))
                    .InitialDirection(face)
                    .NoHorses(true)
                    .CivilianEquipment(true)
                    .Controller(AgentControllerType.Player));
                if (old != null && old.IsActive())
                {
                    old.Controller = AgentControllerType.AI;
                    old.FadeOut(true, false);
                }
                SotorLog.Info($"Mythic base: risen; the player stands in the ritual room at ({at.x:0.00}, {at.y:0.00}, {at.z:0.00})"
                              + $"{(spot != null ? $", {PlayerRisingSpot}" : pool ? ", in the pool of blood" : ", before the Ancient Lich")}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: the risen player could not be placed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private bool _firstLordShown;

        private void ShowFirstLord()
        {
            _firstLordShown = true;
            try
            {
                Hero lord = Paths?.FirstLord;
                if (lord?.CharacterObject == null || _mentor == null) return;
                Vec2 toPlayer = (_player != null ? _player.Position.AsVec2 : _base.PlayerSpawn.AsVec2) - _mentor.Position.AsVec2;
                Vec2 side = toPlayer.LengthSquared > 0.01f ? new Vec2(-toPlayer.Normalized().y, toPlayer.Normalized().x) : Vec2.Side;
                Vec3 at = _mentor.Position + new Vec3(side.x * 2.5f, side.y * 2.5f, 0.3f);
                Vec2 face = toPlayer.LengthSquared > 0.01f ? toPlayer.Normalized() : Vec2.Forward;

                var data = new AgentBuildData(new SimpleAgentOrigin(lord.CharacterObject))
                    .Team(Mission.PlayerTeam)
                    .InitialPosition(at)
                    .InitialDirection(face)
                    .NoHorses(true)
                    .CivilianEquipment(false);

                Agent agent = Mission.SpawnAgent(data);
                agent.FadeIn();
                SotorLog.Info($"Mythic base: the first lord {lord.Name} stands beside the Ancient Lich.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: the first lord could not be shown ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void Leave(string why)
        {
            if (_leaving) return;
            _leaving = true;
            SotorLog.Info($"Mythic base: leaving {_base.Scene} ({why}).");
            Mission.EndMission();
        }

        private void StartFight(Action<bool> onResult)
        {
            var mentorCharacter = MentorCharacter;
            if (mentorCharacter == null || _player == null || !_player.IsActive())
            {
                SotorLog.Warn("Mythic base: no fight (the mentor or the player is missing).");
                return;
            }
            _fightDone = onResult;

            Mission.SetMissionMode(MissionMode.Battle, false);

            Mission.IsFriendlyMission = false;

            Team ours = Mission.PlayerTeam;
            var c1 = Hero.MainHero?.MapFaction?.Color ?? uint.MaxValue;
            var c2 = Hero.MainHero?.MapFaction?.Color2 ?? uint.MaxValue;
            Team theirs = Mission.Teams.Add(BattleSideEnum.Attacker, c2, c1, null, true, false, true);

            Formation ourFormation = ours.GetFormation(FormationClass.Infantry);
            _player.Formation = ourFormation;

            Vec3 at = _mentor != null && _mentor.IsActive() ? _mentor.Position : _base.MentorSpot + new Vec3(0f, 0f, 0.3f);
            Vec2 toPlayer = _player.Position.AsVec2 - at.AsVec2;
            Vec2 face = toPlayer.LengthSquared > 0.01f ? toPlayer.Normalized() : Vec2.Forward;
            if (_mentor != null && _mentor.IsActive()) _mentor.FadeOut(true, false);
            _mentor = null;

            Formation theirFormation = theirs.GetFormation(FormationClass.Infantry);
            theirFormation.BeginSpawn(1, false);
            var build = new AgentBuildData(new SimpleAgentOrigin(mentorCharacter))
                .Team(theirs)
                .Formation(theirFormation)
                .InitialPosition(at)
                .InitialDirection(face)
                .NoHorses(true)
                .CivilianEquipment(false)
                .Controller(AgentControllerType.AI);

            if (_base == Lair || _base == GraveyardVampire) build.Equipment(WithElderHelm(mentorCharacter));
            _fighter = Mission.SpawnAgent(build);
            theirFormation.EndSpawn();
            _fighter.SetWatchState(Agent.WatchState.Alarmed);
            theirFormation.SetMovementOrder(MovementOrder.MovementOrderCharge);
            theirFormation.SetFiringOrder(FiringOrder.FiringOrderFireAtWill);
            if (mentorCharacter.StringId == CampaignBehaviors.SotorMentorDialogs.VampireId)
                _elderFury = SotorElderFury.Empower(_fighter, _base == Lair ? "the last test" : "the first meeting");

            SotorLog.Info($"Mythic base: {mentorCharacter.StringId} turns hostile in {_base.Scene}; the fight is on "
                          + $"(mode={(int)Mission.Mode}, friendly={Mission.IsFriendlyMission}, health {_fighter.Health:0}/{_fighter.HealthLimit:0}).");
        }

        private const string ElderHelmId = "sotor_vc_head_helm_blood_dragon_knight_001";

        private static Equipment WithElderHelm(CharacterObject elder)
        {
            var equipment = elder.FirstBattleEquipment.Clone(false);
            var helm = TaleWorlds.ObjectSystem.MBObjectManager.Instance.GetObject<ItemObject>(ElderHelmId);
            if (helm != null) equipment[EquipmentIndex.Head] = new EquipmentElement(helm);
            else SotorLog.Warn($"Mythic base: {ElderHelmId} is missing; the Elder fights bareheaded.");
            return equipment;
        }

        public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
        {
            base.OnAgentRemoved(affectedAgent, affectorAgent, agentState, blow);
            _elderFury?.OnAgentRemoved(affectedAgent, affectorAgent, agentState);
            if (_fightDone == null || _fightOver || affectedAgent == null) return;
            if (affectedAgent == _fighter) EndFight(true);
            else if (affectedAgent == _player) EndFight(false);
        }

        private void EndFight(bool playerWon)
        {
            _fightOver = true;
            _endDelay = 0f;
            SotorLog.Info($"Mythic base: the fight is over, the player {(playerWon ? "WON" : "LOST")}.");
            if (!playerWon)
            {
                try
                {
                    if (Hero.MainHero != null) Hero.MainHero.HitPoints = 1;
                }
                catch { }
            }
            try
            {
                _fightDone?.Invoke(playerWon);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic base: the fight's result failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static Mission Open(Base b, PreviewState state) => Open(b, true, state != null && state.Visitor, state);

        public static Mission Open(Base b, bool preview = false, bool withVisitor = false, PreviewState state = null)
        {

            if (!preview && b == GraveyardLich) Paths?.FirstLordRisesAtGraveyard();
            var rec = SandBoxMissions.CreateSandBoxMissionInitializerRecord(b.Scene, "", false, DecalAtlasGroup.All);

            if (b == Sanctum && !preview && SotorServantTrial.SentencingOwed) rec.DisableCorpseFadeOut = true;
            if (b.OwnAtmosphere)
            {

                rec.PlayingInCampaignMode = false;
                rec.AtmosphereOnCampaign = AtmosphereInfo.GetInvalidAtmosphereInfo();
            }
            return MissionState.OpenNew(
                "SotorMythicBase",
                rec,
                mission =>
                {
                    var list = new List<MissionBehavior>
                    {
                        new MissionOptionsComponent(),
                        new CampaignMissionComponent(),
                        new MissionBasicTeamLogic(),
                        new BasicLeaveMissionLogic(),
                        new MissionAgentLookHandler(),
                        new MissionFacialAnimationHandler(),
                        new HeroSkillHandler(),
                    };

                    if (b == Sanctum && !preview) list.Insert(0, new SotorSanctumNoLeave());

                    if (b == Sanctum) list.Add(new SotorDrawnBodyFix());

                    if (!preview || (state != null && state.Visitor)) list.Add(new MissionConversationLogic());

                    list.Add(new AgentHumanAILogic());
                    list.Add(new SotorMythicBaseMission(b, preview, withVisitor, state));

                    if (b == Sanctum && !preview) list.Add(new SotorServantSanctum());

                    if (b == Sanctum && !preview) list.Add(new SotorCalibanSanctum());

                    if (b == Sanctum && !preview) list.Add(new SotorServantInterludeSanctum());

                    if (b == Sanctum && !preview) list.Add(new SotorServantTrialCourt());

                    if (MightHaveBookClub(b, preview, state)) list.Add(new SandBox.BoardGames.MissionLogics.MissionBoardGameLogic());
                    return list.ToArray();
                },
                true, true);
        }
    }

    [ViewCreatorModule]
    public class SotorMythicBaseViewCreator
    {
        [ViewMethod("SotorMythicBase")]
        public static MissionView[] OpenBase(Mission mission)
        {
            var views = new List<MissionView>
            {
                new SandBox.View.Missions.MissionCampaignView(),
                new SandBox.View.Missions.MissionConversationCameraView(),
                SandBox.View.SandBoxViewCreator.CreateMissionConversationView(mission),
                new SandBox.View.Missions.MissionSingleplayerViewHandler(),
                ViewCreator.CreateMissionSingleplayerEscapeMenu(CampaignOptions.IsIronmanMode),
                ViewCreator.CreateOptionsUIHandler(),
                ViewCreator.CreateMissionAgentStatusUIHandler(mission),

                ViewCreator.CreateSingleplayerMissionKillNotificationUIHandler(),
                ViewCreator.CreateMissionMainAgentEquipmentController(mission),
                ViewCreator.CreateMissionMainAgentEquipDropView(mission),
                ViewCreator.CreateMissionAgentLockVisualizerView(mission),
                ViewCreator.CreateMissionLeaveView(),
            };

            if (mission.GetMissionBehavior<SandBox.BoardGames.MissionLogics.MissionBoardGameLogic>() != null)
                views.Add(SandBox.View.SandBoxViewCreator.CreateBoardGameView());

            if (mission.GetMissionBehavior<SotorServantTrialCourt>() != null) views.Add(new SotorCourtBannerView());
            return views.ToArray();
        }
    }
}
