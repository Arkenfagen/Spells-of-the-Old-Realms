using System;
using System.Collections.Generic;
using System.Linq;
using SandBox.Objects.AnimationPoints;
using SandBox.Objects.Usables;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.AgentOrigins;
using TaleWorlds.CampaignSystem.Conversation;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.ObjectSystem;

namespace SOTOR.AbilitySystem.Missions
{

    public class SotorGravemootPreview : MissionLogic
    {

        public const string SceneId = "sotor_gravemoot_arena";

        internal static readonly SotorSceneTourMission.TourScene VipBox = new SotorSceneTourMission.TourScene(
            SceneId, "the box's back passage", new Vec3(386.45f, 470.0f, 7.563f), new Vec2(386.876f - 386.45f, 464.630f - 470.0f));

        private static readonly (string Seat, string Character)[] Vips =
        {
            ("seat_mort", CampaignBehaviors.SotorMentorDialogs.LichId),
            ("seat_neb", CampaignBehaviors.SotorMentorDialogs.VisitingLichId),
            ("seat_vash", CampaignBehaviors.SotorMentorHeroes.VeiledLichId),
            ("seat_elder_vampire", CampaignBehaviors.SotorMentorDialogs.VampireId),
            ("seat_count", CountId),
            ("seat_wraith", WraithId),
        };

        internal const string CountId = "sotor_gravemoot_count", WraithId = "sotor_gravemoot_wraith";

        internal const string MasterId = "sotor_tournament_master";
        private const string MasterMarker = "sp_tournament_master";

        private static readonly Vec3 MasterSpot = new Vec3(386.876f, 464.630f, 7.509f);
        private const float MasterTurn = 0.095f;

        internal const string ServantId = "sotor_vashti_servant";
        private const string ServantMarker = "sp_vashti_servant", VashSeat = "seat_vash";

        private static readonly Vec3 ServantOffset = new Vec3(1.1f, 0.4f, 0f);

        private const float WraithHover = 0.3f;

        private readonly List<(Agent agent, StandingPoint point)> _seated = new List<(Agent, StandingPoint)>();
        private Agent _wraith;
        private StandingPoint _wraithSeat;
        private int _lifts;
        private Agent _neb;
        private StandingPoint _nebSeat;
        private float _nebSince;
        private bool _nebMug;
        private bool _filled;
        private float _seatCheck;

        public static Mission Open()
        {

            CampaignBehaviors.SotorMentorHeroes.Lich(false);
            CampaignBehaviors.SotorMentorHeroes.Visitor(false);
            CampaignBehaviors.SotorMentorHeroes.Elder(false);
            CampaignBehaviors.SotorMentorHeroes.Vash(false);
            CampaignBehaviors.SotorMentorHeroes.Champion(false);
            CampaignBehaviors.SotorMentorHeroes.Count(false);
            CampaignBehaviors.SotorMentorHeroes.Wraith(false);
            CampaignBehaviors.SotorMentorHeroes.TournamentMaster(false);
            return SotorSceneTourMission.Open(VipBox, SotorGravemootMarketViewCreator.QuietTourName, SotorGravemootMarket.AtNightNoWinter,
                new AgentHumanAILogic(), new SotorGravemootPreview());
        }

        public override void AfterStart()
        {
            base.AfterStart();
            Night(Mission, "the VIP box");
        }

        private const string ArenaNight = "sotor_gravemoot_arena_night";

        internal static void Night(Mission mission, string where)
        {
            try
            {
                mission?.Scene?.SetAtmosphereWithName(ArenaNight);
                SotorLog.Info($"Gravemoot: {where} at night ({ArenaNight}).");
                SotorGravemootMarket.NoSnow(mission?.Scene, where);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot: {where}'s night ({ArenaNight}) failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public override void OnMissionTick(float dt)
        {
            if (!_filled)
            {
                _filled = true;

                SotorGravemootSiege.SetCastleFaces(true);
                Fill();
                return;
            }
            LandTheStrike();
            FaceTheCrowd();
            AnnounceToTheStands();
            KeepSeated(dt);
        }

        private void Fill()
        {
            Team team = Mission.PlayerTeam;
            int seated = 0;
            foreach (var vip in Vips)
            {
                try
                {
                    if (Seat(team, vip.Seat, vip.Character)) seated++;
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Gravemoot preview: {vip.Character} in {vip.Seat} failed ({ex.GetType().Name}): {ex.Message}");
                }
            }
            try
            {
                MatrixFrame frame = MarkerFrame(MasterMarker, MasterSpot, MasterTurn, out bool found);
                Stand(team, MasterId, frame, found ? MasterMarker : "its spot in the scene file");
                _masterHome = new WorldPosition(Mission.Scene, UIntPtr.Zero, frame.origin, false);
                Vec2 face = frame.rotation.f.AsVec2;
                _masterTurn = face.LengthSquared > 0.01f ? face.RotationInRadians : MasterTurn;
                _masterHeld = true;
                HoldMaster(_masterTurn);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot preview: the Tournament Master failed ({ex.GetType().Name}): {ex.Message}");
            }
            try
            {
                StandServant(team);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot preview: Vashti's servant failed ({ex.GetType().Name}): {ex.Message}");
            }
            SotorLog.Info($"Gravemoot preview: {seated} of {Vips.Length} VIPs seated.");
        }

        internal bool WaitForArrival;
        private static readonly Dictionary<string, Vec2> ArrivalSpots = new Dictionary<string, Vec2>
        {
            [CampaignBehaviors.SotorMentorDialogs.VisitingLichId] = new Vec2(386.25f, 467.10f),
            [CampaignBehaviors.SotorMentorDialogs.LichId] = new Vec2(387.45f, 467.15f),
        };
        private static readonly Dictionary<string, string> ArrivalStances = new Dictionary<string, string>
        {
            [CampaignBehaviors.SotorMentorDialogs.VisitingLichId] = "act_conversation_hip_loop",
            [CampaignBehaviors.SotorMentorDialogs.LichId] = "act_conversation_closed_loop",
        };
        private readonly Dictionary<Agent, string> _waiting = new Dictionary<Agent, string>();

        internal bool Waiting(string characterId)
        {
            Agent agent = AgentOf(characterId);
            return agent != null && _waiting.ContainsKey(agent);
        }

        internal void SeatAllNow()
        {
            int seated = 0;
            foreach (var (agent, point) in _seated)
            {
                if (agent == null || !agent.IsActive() || point == null || agent.CurrentlyUsedGameObject == point) continue;
                if (_upright.ContainsKey(agent)) continue;
                try
                {
                    _waiting.Remove(agent);
                    _sitWhenFree.Remove(agent);
                    _walkingToSeat.Remove(agent);
                    agent.DisableScriptedMovement();
                    FreeLook(agent);
                    agent.TeleportToPosition(point.GameEntity.GlobalPosition);
                    agent.UseGameObject(point, -1);
                    seated++;
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Gravemoot preview: {agent.Character?.StringId} could not be seated at once ({ex.GetType().Name}): {ex.Message}");
                }
            }
            if (seated > 0) SotorLog.Info($"Gravemoot preview: {seated} put in their chairs at once as you go down.");
        }

        internal static void LeaveSeatAndFade(Agent agent, bool hideMount)
        {
            if (agent == null || !agent.IsActive()) return;

            ForgetSeat(agent, false);
            if (agent.CurrentlyUsedGameObject != null)
            {
                try { agent.StopUsingGameObject(true); }
                catch (Exception ex) { SotorLog.Warn($"Gravemoot: {agent.Character?.StringId} could not leave his seat before fading ({ex.GetType().Name}): {ex.Message}"); }
            }
            agent.FadeOut(true, hideMount);
        }

        internal static void ForgetSeat(Agent agent, bool removeChair)
        {
            if (agent == null) return;
            try
            {
                WalkLimit.Remove(agent);
                var p = Mission.Current?.GetMissionBehavior<SotorGravemootPreview>();
                if (p == null) return;
                StandingPoint point = null;
                for (int i = p._seated.Count - 1; i >= 0; i--)
                {
                    if (p._seated[i].agent != agent) continue;
                    point = p._seated[i].point;
                    p._seated.RemoveAt(i);
                }
                p._walkingToSeat.Remove(agent);
                p._upright.Remove(agent);
                p._waiting.Remove(agent);
                p._sitWhenFree.Remove(agent);
                if (removeChair && point != null) RemoveChair(point, agent.Character?.StringId);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot: {agent.Character?.StringId} could not be taken off the seats ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void RemoveChair(StandingPoint point, string whose)
        {
            WeakGameEntity e = point.GameEntity;
            for (int i = 0; e.IsValid && i < 4; i++, e = e.Parent)
            {
                var chair = e.GetFirstScriptOfType<SandBox.Objects.Usables.Chair>();
                if (chair == null) continue;
                chair.SetDisabledAndMakeInvisible(true, false);
                SotorLog.Info($"Gravemoot: {whose}'s chair taken out of the box ({chair.GameEntity.Name}).");
                return;
            }
            try { point.SetDisabledAndMakeInvisible(); } catch { }
            SotorLog.Info($"Gravemoot: {whose}'s seat point taken away (no chair above it).");
        }

        internal static bool IsLiveHandle(Agent agent)
        {
            if (agent == null || !agent.IsActive()) return false;
            Agent main = Agent.Main;
            if (main != null && (agent == main || agent.Index == main.Index)) return false;
            var mission = Mission.Current;
            return mission != null && mission.Agents.Contains(agent);
        }

        internal void SendToSeats()
        {
            if (_waiting.Count == 0) return;
            foreach (Agent agent in _waiting.Keys) _sitWhenFree.Add(agent);
            SotorLog.Info($"Gravemoot preview: the talk heard; {_waiting.Count} walk to their chairs.");
            _waiting.Clear();
        }

        private const float StandBeforeYou = 1.5f;

        internal void StandBefore(string characterId, Vec3 you, Vec2 yourFacing)
        {
            Agent agent = AgentOf(characterId);
            if (agent == null || !agent.IsActive()) return;
            try
            {
                if (agent.CurrentlyUsedGameObject != null) agent.StopUsingGameObject(true);
                Vec2 ahead = yourFacing.Normalized();
                Vec3 spot = new Vec3(you.x + ahead.x * StandBeforeYou, you.y + ahead.y * StandBeforeYou, you.z);
                float ground = Mission.Scene.GetGroundHeightAtPosition(spot);
                if (!float.IsNaN(ground) && Math.Abs(ground - you.z) < 1.5f) spot.z = ground;
                agent.TeleportToPosition(spot);
                float face = (-ahead).RotationInRadians;
                WorldPosition stand = new WorldPosition(Mission.Scene, UIntPtr.Zero, spot, false);
                agent.SetScriptedPositionAndDirection(ref stand, face, false, Agent.AIScriptedFrameFlags.NoAttack);
                _sitWhenFree.Remove(agent);
                _waiting[agent] = ArrivalStances.TryGetValue(characterId, out string stance) ? stance : "act_conversation_normal_loop";
                SotorLog.Info($"Gravemoot preview: {characterId} on his feet before you at ({spot.x:0.00}, {spot.y:0.00}), his chair waiting.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot preview: {characterId} could not stand before you ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void KeepWaiting()
        {
            if (_waiting.Count == 0 || Mission.Mode == MissionMode.Conversation) return;
            foreach (var w in _waiting)
            {
                Agent agent = w.Key;
                if (agent == null || !agent.IsActive()) continue;
                ActionIndexCache stance = ActionIndexCache.Create(w.Value);
                if (agent.GetCurrentAction(0) == stance) continue;
                try { agent.SetActionChannel(0, stance, true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, MBRandom.RandomFloat * 0.5f, false, -0.2f, 0, true); }
                catch (Exception ex) { SotorLog.Warn($"Gravemoot preview: {agent.Character?.StringId}'s stance failed ({ex.GetType().Name}): {ex.Message}"); }
            }
        }

        private bool StandForArrival(Team team, CharacterObject who, StandingPoint point, Vec2 at)
        {
            Vec3 master = MarkerFrame(MasterMarker, MasterSpot, MasterTurn, out _).origin;
            Vec3 spot = new Vec3(at.x, at.y, point.GameEntity.GlobalPosition.z);
            Vec2 face = (master - spot).AsVec2;
            face = face.LengthSquared > 0.01f ? face.Normalized() : -BoxFront;
            Mat3 rotation = Mat3.Identity;
            rotation.RotateAboutUp(face.RotationInRadians);
            Agent agent = Spawn(team, who, new MatrixFrame(rotation, spot));
            WorldPosition stand = new WorldPosition(Mission.Scene, UIntPtr.Zero, spot, false);
            agent.SetScriptedPositionAndDirection(ref stand, face.RotationInRadians, false, Agent.AIScriptedFrameFlags.NoAttack);
            _seated.Add((agent, point));
            _waiting[agent] = ArrivalStances.TryGetValue(who.StringId, out string stance) ? stance : "act_conversation_normal_loop";
            if (who.StringId == CampaignBehaviors.SotorMentorDialogs.VisitingLichId)
            {
                _neb = agent;
                _nebSeat = point;
            }
            SotorLog.Info($"Gravemoot preview: {who.StringId} on his feet for the arrival at ({spot.x:0.00}, {spot.y:0.00}), his chair waiting.");
            return true;
        }

        private bool Seat(Team team, string seatName, string characterId)
        {
            StandingPoint point = SitPoint(seatName);
            if (point == null)
            {
                SotorLog.Warn($"Gravemoot preview: no sittable chair named {seatName} in {SceneId}.");
                return false;
            }
            var who = Character(characterId);
            if (who == null)
            {
                SotorLog.Warn($"Gravemoot preview: no character {characterId}.");
                return false;
            }
            if (WaitForArrival && ArrivalSpots.TryGetValue(characterId, out Vec2 arrivalAt))
            {
                point.AutoSheathWeapons = true;
                if (characterId == CampaignBehaviors.SotorMentorDialogs.VisitingLichId)
                {
                    try { SotorGravemootMarket.Carouse(point); }
                    catch (Exception ex) { SotorLog.Warn($"Gravemoot preview: the Carousing Lich's drink failed ({ex.GetType().Name}): {ex.Message}"); }
                }
                return StandForArrival(team, who, point, arrivalAt);
            }
            point.AutoSheathWeapons = true;
            bool neb = characterId == CampaignBehaviors.SotorMentorDialogs.VisitingLichId;

            if (neb)
            {
                try { SotorGravemootMarket.Carouse(point); }
                catch (Exception ex) { SotorLog.Warn($"Gravemoot preview: the Carousing Lich's drink failed ({ex.GetType().Name}): {ex.Message}"); }
            }
            MatrixFrame frame = point.GameEntity.GetGlobalFrame();
            Agent agent = Spawn(team, who, frame);
            if (neb)
            {
                _neb = agent;
                _nebSeat = point;
            }
            try
            {
                agent.UseGameObject(point, -1);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot preview: {characterId} could not take {seatName} ({ex.GetType().Name}): {ex.Message}");
            }
            _seated.Add((agent, point));
            if (characterId == WraithId)
            {
                _wraith = agent;
                _wraithSeat = point;
            }
            SotorLog.Info($"Gravemoot preview: {characterId} in {seatName} ({frame.origin.x:0.00}, {frame.origin.y:0.00}, {frame.origin.z:0.00}).");
            return true;
        }

        internal static CharacterObject Character(string id)
        {
            Hero hero = id != null ? Campaign.Current?.CampaignObjectManager?.Find<Hero>(id) : null;
            return hero?.CharacterObject ?? MBObjectManager.Instance.GetObject<CharacterObject>(id);
        }

        private StandingPoint SitPoint(string seatName)
        {
            GameEntity entity = Mission.Scene.FindEntityWithName(seatName);
            Chair chair = entity?.GetFirstScriptOfType<Chair>();
            return chair?.StandingPoints != null && chair.StandingPoints.Count > 0 ? chair.StandingPoints[0] : null;
        }

        private void Stand(Team team, string characterId, MatrixFrame frame, string where)
        {
            var who = Character(characterId);
            if (who == null)
            {
                SotorLog.Warn($"Gravemoot preview: no character {characterId}.");
                return;
            }
            Spawn(team, who, frame);
            SotorLog.Info($"Gravemoot preview: {characterId} stands at {where} ({frame.origin.x:0.00}, {frame.origin.y:0.00}, {frame.origin.z:0.00}).");
        }

        private const float ServantForward = 0.5f, ServantHealth = 1f;
        private static readonly Vec2 BoxFront = new Vec2(0f, -1f);

        private void StandServant(Team team)
        {
            GameEntity marker = Mission.Scene.FindEntityWithTag(ServantMarker);
            MatrixFrame frame;
            string where;
            if (marker != null)
            {
                frame = marker.GetGlobalFrame();
                where = ServantMarker;
            }
            else
            {
                StandingPoint vash = SitPoint(VashSeat);
                if (vash == null)
                {
                    SotorLog.Warn($"Gravemoot preview: no {VashSeat}, so no servant beside it.");
                    return;
                }
                frame = vash.GameEntity.GetGlobalFrame();
                frame.origin += ServantOffset;
                where = "beside " + VashSeat;
            }
            frame.origin += new Vec3(BoxFront.x * ServantForward, BoxFront.y * ServantForward, 0f);
            Stand(team, ServantId, frame, where + $", {ServantForward:0.0} m toward the sand");
            Agent servant = AgentOf(ServantId);
            if (servant != null) servant.Health = ServantHealth;
        }

        private MatrixFrame MarkerFrame(string name, Vec3 spot, float turn, out bool found)
        {
            GameEntity marker = Mission.Scene.FindEntityWithName(name);
            found = marker != null;
            if (found) return marker.GetGlobalFrame();
            Mat3 rotation = Mat3.Identity;
            rotation.RotateAboutUp(turn);
            return new MatrixFrame(rotation, spot);
        }

        private Agent Spawn(Team team, CharacterObject who, MatrixFrame frame)
        {
            Vec2 face = frame.rotation.f.AsVec2;
            if (face.LengthSquared < 0.01f) face = Vec2.Forward;
            var build = new AgentBuildData(new SimpleAgentOrigin(who))
                .Team(team)
                .InitialPosition(frame.origin + new Vec3(0f, 0f, 0.3f))
                .InitialDirection(face.Normalized())
                .NoHorses(true)
                .CivilianEquipment(true)
                .Controller(AgentControllerType.AI);

            Equipment armed = SotorGravemootMarket.ArmedOutfit(who);
            if (armed == null)
            {
                Equipment civilian = who.IsHero ? who.HeroObject?.CivilianEquipment : who.FirstCivilianEquipment;
                if (HasShield(civilian)) armed = civilian.Clone(false);
            }
            if (armed != null)
            {
                int dropped = DropShields(armed);
                if (dropped > 0) SotorLog.Info($"Gravemoot preview: {who.StringId} in the box without the outfit's shield.");
                build.Equipment(armed);
            }
            if (who.StringId == CountId) build.BodyProperties(CountFace(who));
            else if (who.StringId == MasterId) build.BodyProperties(MasterFace(who));

            else if (who.StringId == ServantId && !who.IsHero)
                SotorGravemootMarket.WithBody(build, SotorGravemootMarket.YoungBody(who, armed, MBRandom.RandomInt(100000)));

            if (who.StringId == CampaignBehaviors.SotorMentorDialogs.VisitingLichId)
                build.ClothingColor1(SotorMythicBaseMission.VisitorRobeColor).ClothingColor2(SotorMythicBaseMission.VisitorTrimColor);
            Agent agent = Mission.SpawnAgent(build);
            agent.FadeIn();
            _byId[who.StringId] = agent;
            return agent;
        }

        private static bool HasShield(Equipment outfit)
        {
            if (outfit == null) return false;
            for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot < EquipmentIndex.NumAllWeaponSlots; slot++)
                if (outfit[slot].Item?.Type == ItemObject.ItemTypeEnum.Shield) return true;
            return false;
        }

        private static int DropShields(Equipment outfit)
        {
            int dropped = 0;
            for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot < EquipmentIndex.NumAllWeaponSlots; slot++)
            {
                if (outfit[slot].Item?.Type != ItemObject.ItemTypeEnum.Shield) continue;
                outfit[slot] = EquipmentElement.Invalid;
                dropped++;
            }
            return dropped;
        }

        private readonly Dictionary<string, Agent> _byId = new Dictionary<string, Agent>();

        internal Agent AgentOf(string characterId) => characterId != null && _byId.TryGetValue(characterId, out Agent a) ? a : null;

        internal bool Filled => _filled;

        private static readonly Dictionary<string, float> CountSliders = new Dictionary<string, float>
        {
            ["face_width"] = 0.15f, ["cheeks"] = 0.1f, ["cheekbone_height"] = 0.85f, ["cheekbone_width"] = 0.75f,
            ["face_sharpness"] = 0.85f, ["brow_outer_height"] = 0.85f, ["brow_inner_height"] = 0.15f,
            ["nose_length"] = 0.85f, ["nose_size"] = 0.35f, ["nose_width"] = 0.2f, ["nose_bump"] = 0.75f,
            ["lip_thickness"] = 0.1f, ["jaw_line"] = 0.8f, ["chin_length"] = 0.85f, ["chin_shape"] = 0.6f,
        };
        private const int CountSeed = 1897;

        private const int CountHair = 14, CountBeard = 0;
        private const float CountHairColor = 22f / 31f;

        internal static BodyProperties CountFace(CharacterObject who) =>
            HandSetFace(who, "the Count", CountSeed, CountSliders, CountHair, CountBeard, CountHairColor);

        private const int MasterSeed = 2207, MasterHair = 7, MasterBeard = 7;
        private const float MasterHairColor = 1f / 31f;

        internal static BodyProperties MasterFace(CharacterObject who) =>
            HandSetFace(who, "the Arena Master", MasterSeed, null, MasterHair, MasterBeard, MasterHairColor);

        internal static BodyProperties HandSetFace(CharacterObject who, string whose, int seed, Dictionary<string, float> sliders,
            int hair, int beard, float hairColor)
        {
            MBBodyProperty range = who.BodyPropertyRange;
            BodyProperties body = TaleWorlds.Core.FaceGen.GetRandomBodyProperties(who.Race, who.IsFemale, who.GetBodyPropertiesMin(true), who.GetBodyPropertiesMax(true),
                0, seed, range?.HairTags, range?.BeardTags, range?.TattooTags, 0f);
            try
            {
                FaceGenerationParams face = FaceGenerationParams.Create();
                MBBodyProperties.GetParamsFromKey(ref face, body, false, false);
                int age = (int)face.CurrentAge, set = 0, keys = 0;
                if (sliders != null)
                {
                    keys = MBBodyProperties.GetNumEditableDeformKeys(who.Race, false, age);
                    for (int j = 0; j < keys && j < face.KeyWeights.Length; j++)
                    {
                        DeformKeyData key = MBBodyProperties.GetDeformKeyData(j, who.Race, 0, age);
                        if (key.Id != null && sliders.TryGetValue(key.Id, out float weight))
                        {
                            face.KeyWeights[j] = weight;
                            set++;
                        }
                    }
                }
                face.CurrentHair = hair;
                face.CurrentBeard = beard;
                face.CurrentHairColorOffset = hairColor;
                MBBodyProperties.ProduceNumericKeyWithParams(face, false, false, ref body);
                SotorLog.Debug($"Gravemoot preview: {whose}'s face, {set} of {sliders?.Count ?? 0} sliders set ({keys} keys), hair {hair}, beard {beard}, key {Key(body.StaticProperties)}");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot preview: {who.StringId}'s face failed ({ex.GetType().Name}): {ex.Message}");
            }
            return body;
        }

        private static string Key(StaticBodyProperties s) =>
            $"{s.KeyPart1:X16}{s.KeyPart2:X16}{s.KeyPart3:X16}{s.KeyPart4:X16}{s.KeyPart5:X16}{s.KeyPart6:X16}{s.KeyPart7:X16}{s.KeyPart8:X16}";

        private static readonly string[] Heckles = { "act_argue", "act_argue_2", "act_argue_3", "act_argue_4" };
        private const float HeckleAfter = 1.5f;
        private readonly Dictionary<Agent, float> _upright = new Dictionary<Agent, float>();
        private readonly HashSet<Agent> _sitWhenFree = new HashSet<Agent>();
        private int _heckle;

        internal void StandUp(string characterId, Vec2 facing)
        {
            Agent agent = AgentOf(characterId);
            if (agent == null || !agent.IsActive() || _upright.ContainsKey(agent)) return;
            StandingPoint point = _seated.Where(s => s.agent == agent).Select(s => s.point).FirstOrDefault();
            try
            {
                if (agent.CurrentlyUsedGameObject != null) agent.StopUsingGameObject(true);

                Sheathe(agent, Agent.WeaponWieldActionType.WithAnimation);
                Vec3 at = point != null ? point.GameEntity.GlobalPosition : agent.Position;
                WorldPosition spot = new WorldPosition(Mission.Scene, UIntPtr.Zero, at, false);
                agent.SetScriptedPositionAndDirection(ref spot, facing.RotationInRadians, false, Agent.AIScriptedFrameFlags.NoAttack);
                _standAt[agent] = (spot, facing.RotationInRadians, facing.Normalized());
                _upright[agent] = Mission.CurrentTime + HeckleAfter;
                _sitWhenFree.Remove(agent);
                SotorLog.Info($"Gravemoot preview: {characterId} is on his feet, shouting at the crowd.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot preview: {characterId} could not stand ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private const string StrikeAction = "act_release_slashright_1h";
        private const float StrikeRiseTime = 1.0f, StrikeDrawTime = 1.3f, StrikeHitAfter = 0.45f;
        private enum StrikeStep { None, Rising, Drawing, Swinging }
        private StrikeStep _strikeStep;
        private EquipmentIndex _strikeSlot = EquipmentIndex.None;
        private float _strikeNextAt;
        private Agent _striker, _strikeVictim;
        private WorldPosition _strikeSpot;
        private Vec2 _strikeFacing;
        private Action _onStrikeHit;

        internal bool Strike(string strikerId, string victimId, Action onHit)
        {
            Agent striker = AgentOf(strikerId), victim = AgentOf(victimId);
            if (striker == null || !striker.IsActive() || victim == null || !victim.IsActive()) return false;
            StandingPoint point = _seated.Where(s => s.agent == striker).Select(s => s.point).FirstOrDefault();
            if (striker.CurrentlyUsedGameObject != null) striker.StopUsingGameObject(true);
            _sitWhenFree.Add(striker);
            Vec3 at = point != null ? point.GameEntity.GlobalPosition : striker.Position;
            Vec2 toVictim = (victim.Position - at).AsVec2;
            if (toVictim.LengthSquared < 0.0001f) toVictim = striker.GetMovementDirection();
            toVictim.Normalize();
            _striker = striker;
            _strikeVictim = victim;
            _strikeSpot = new WorldPosition(Mission.Scene, UIntPtr.Zero, at, false);
            _strikeFacing = toVictim;
            _onStrikeHit = onHit;
            FaceTheVictim();
            _strikeStep = StrikeStep.Rising;
            _strikeNextAt = Mission.CurrentTime + StrikeRiseTime;
            SotorLog.Info($"Gravemoot preview: {strikerId} rises to strike {victimId}.");
            return true;
        }

        private void FaceTheVictim()
        {
            Agent.AIScriptedFrameFlags flags = _striker.GetScriptedFlags();
            if ((flags & Agent.AIScriptedFrameFlags.InConversation) != 0) _striker.SetScriptedFlags(flags & ~Agent.AIScriptedFrameFlags.InConversation);
            WorldPosition spot = _strikeSpot;
            Vec2 facing = _strikeFacing;
            _striker.SetScriptedPositionAndDirection(ref spot, facing.RotationInRadians, false, Agent.AIScriptedFrameFlags.NoAttack);
            _striker.SetMovementDirection(in facing);
            _striker.LookDirection = new Vec3(facing.x, facing.y, 0f);
        }

        private void LandTheStrike()
        {
            if (_strikeStep == StrikeStep.None) return;
            if (_striker == null || !_striker.IsActive() || _strikeVictim == null || !_strikeVictim.IsActive())
            {

                _strikeStep = StrikeStep.None;
                Land();
                return;
            }

            if ((_striker.GetScriptedFlags() & Agent.AIScriptedFrameFlags.InConversation) != 0) FaceTheVictim();
            if (Mission.CurrentTime < _strikeNextAt) return;
            try
            {
                switch (_strikeStep)
                {
                    case StrikeStep.Rising:
                        _strikeSlot = EquipmentIndex.None;
                        for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot < EquipmentIndex.NumAllWeaponSlots; slot++)
                        {
                            ItemObject item = _striker.Equipment[slot].Item;
                            if (item == null || item.ItemType != ItemObject.ItemTypeEnum.OneHandedWeapon) continue;
                            _strikeSlot = slot;
                            _striker.TryToWieldWeaponInSlot(slot, Agent.WeaponWieldActionType.WithAnimation, false);
                            break;
                        }
                        if (_strikeSlot == EquipmentIndex.None) SotorLog.Warn($"Gravemoot preview: {_striker.Character?.StringId} has no one-handed blade to draw.");
                        _strikeStep = StrikeStep.Drawing;
                        _strikeNextAt = Mission.CurrentTime + StrikeDrawTime;
                        break;
                    case StrikeStep.Drawing:

                        if (_strikeSlot != EquipmentIndex.None && _striker.GetPrimaryWieldedItemIndex() != _strikeSlot)
                        {
                            _striker.TryToWieldWeaponInSlot(_strikeSlot, Agent.WeaponWieldActionType.Instant, false);
                            SotorLog.Info($"Gravemoot preview: {_striker.Character?.StringId}'s blade not drawn in time; in hand at once.");
                        }
                        FaceTheVictim();
                        _striker.SetActionChannel(1, ActionIndexCache.Create(StrikeAction), true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
                        _strikeStep = StrikeStep.Swinging;
                        _strikeNextAt = Mission.CurrentTime + StrikeHitAfter;
                        break;
                    case StrikeStep.Swinging:
                        _strikeStep = StrikeStep.None;
                        Land();
                        if (Mission.Mode == MissionMode.Conversation && _striker.IsActive()) _striker.SetAsConversationAgent(true);
                        break;
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot preview: the blow's step {_strikeStep} failed ({ex.GetType().Name}): {ex.Message}");
                _strikeStep = StrikeStep.None;
                Land();
            }
        }

        private static readonly string[] StrikeSounds = { "event:/mission/combat/cut/high", "event:/mission/combat/impact/metal_weapon/flesh" };

        private void Land()
        {
            Action hit = _onStrikeHit;
            _onStrikeHit = null;
            try
            {
                if (hit != null && _strikeVictim != null && _strikeVictim.IsActive())
                {
                    Vec3 chest = _strikeVictim.GetChestGlobalPosition();
                    foreach (string sound in StrikeSounds)
                    {
                        int id = SoundEvent.GetEventIdFromString(sound);
                        if (id >= 0) Mission.MakeSound(id, chest, false, true, -1, -1);
                    }
                }
            }
            catch (Exception ex) { SotorLog.Warn($"Gravemoot preview: the blow's sound failed ({ex.GetType().Name}): {ex.Message}"); }
            try { hit?.Invoke(); }
            catch (Exception ex) { SotorLog.Warn($"Gravemoot preview: the blow failed to land ({ex.GetType().Name}): {ex.Message}"); }
        }

        internal void SitDown(string characterId)
        {
            Agent agent = AgentOf(characterId);
            if (agent == null || !_upright.Remove(agent)) return;
            _standAt.Remove(agent);
            _sitWhenFree.Add(agent);
            try
            {
                agent.SetActionChannel(0, ActionIndexCache.act_none, true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
                agent.DisableScriptedMovement();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot preview: {characterId} could not stop shouting ({ex.GetType().Name}): {ex.Message}");
            }
            SotorLog.Info($"Gravemoot preview: {characterId} sits back down.");
        }

        internal bool Ranting(string characterId)
        {
            Agent agent = AgentOf(characterId);
            return agent != null && agent.IsActive() && _upright.ContainsKey(agent);
        }

        private static void Sheathe(Agent agent, Agent.WeaponWieldActionType how)
        {
            if (agent.GetPrimaryWieldedItemIndex() != EquipmentIndex.None) agent.TryToSheathWeaponInHand(Agent.HandIndex.MainHand, how);
            if (agent.GetOffhandWieldedItemIndex() != EquipmentIndex.None) agent.TryToSheathWeaponInHand(Agent.HandIndex.OffHand, how);
        }

        private readonly Dictionary<Agent, (WorldPosition Spot, float Turn, Vec2 Facing)> _standAt = new Dictionary<Agent, (WorldPosition, float, Vec2)>();
        private bool _facedLogged;

        internal static bool TalkFacing(Agent agent, out Vec2 facing)
        {
            facing = Vec2.Zero;
            SotorGravemootPreview box = agent != null ? Mission.Current?.GetMissionBehavior<SotorGravemootPreview>() : null;
            if (box == null) return false;
            if (box._strikeStep != StrikeStep.None && ReferenceEquals(agent, box._striker)) facing = box._strikeFacing;
            else if (box._masterToStands && ReferenceEquals(agent, box.AgentOf(MasterId))) facing = BoxFront;
            else if (box._masterToYou && ReferenceEquals(agent, box.AgentOf(MasterId))) facing = box._masterYouFacing;
            else if (box._standAt.TryGetValue(agent, out var up)) facing = up.Facing;
            else return false;
            return true;
        }

        private void FaceTheCrowd()
        {
            if (_standAt.Count == 0 || Mission.Mode != MissionMode.Conversation) return;
            foreach (var up in _standAt)
            {
                Agent agent = up.Key;
                if (agent == null || !agent.IsActive()) continue;
                Agent.AIScriptedFrameFlags flags = agent.GetScriptedFlags();
                if ((flags & Agent.AIScriptedFrameFlags.InConversation) == 0) continue;
                try
                {
                    agent.SetScriptedFlags(flags & ~Agent.AIScriptedFrameFlags.InConversation);
                    WorldPosition spot = up.Value.Spot;
                    agent.SetScriptedPositionAndDirection(ref spot, up.Value.Turn, false, Agent.AIScriptedFrameFlags.NoAttack);
                    if (_facedLogged) continue;
                    _facedLogged = true;
                    SotorLog.Info($"Gravemoot preview: {agent.Character?.StringId} keeps facing the crowd through the talk.");
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Gravemoot preview: {agent.Character?.StringId} could not keep facing the crowd ({ex.GetType().Name}): {ex.Message}");
                }
            }
        }

        private const string AnnouncementPrefix = "sotor_gt_ann", CountAside = "sotor_gt_ann5_count";
        private static readonly AccessTools.FieldRef<ConversationManager, int> CurrentSentence =
            AccessTools.FieldRefAccess<ConversationManager, int>("_currentSentence");
        private static readonly AccessTools.FieldRef<ConversationManager, List<ConversationSentence>> Sentences =
            AccessTools.FieldRefAccess<ConversationManager, List<ConversationSentence>>("_sentences");
        private bool _masterToStands, _standsLogged;

        private WorldPosition _masterHome;
        private float _masterTurn;
        private bool _masterHeld;
        private const float MasterDrift = 0.4f;

        private void HoldMaster(float turn)
        {
            Agent master = AgentOf(MasterId);
            if (!_masterHeld || master == null || !master.IsActive()) return;
            WorldPosition home = _masterHome;
            master.SetScriptedPositionAndDirection(ref home, turn, false, Agent.AIScriptedFrameFlags.NoAttack);
        }

        private void KeepMasterHome()
        {
            Agent master = AgentOf(MasterId);
            if (!_masterHeld || master == null || !master.IsActive() || Mission.Mode == MissionMode.Conversation) return;
            if (master.Position.AsVec2.DistanceSquared(_masterHome.AsVec2) < MasterDrift * MasterDrift) return;
            try
            {
                HoldMaster(_masterTurn);
                SotorLog.Info($"Gravemoot preview: the Arena Master had drifted {master.Position.AsVec2.Distance(_masterHome.AsVec2):0.0} m; back to his spot.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot preview: the Arena Master could not be put back ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static string LineOnScreen(ConversationManager cm)
        {
            int i = CurrentSentence(cm);
            List<ConversationSentence> all = Sentences(cm);
            return all != null && i >= 0 && i < all.Count ? all[i]?.Id : null;
        }

        private bool _masterToYou, _toYouLogged;
        private Vec2 _masterYouFacing;

        private void TurnToYou(Agent master)
        {
            Agent you = Agent.Main;
            if (you == null || !you.IsActive()) return;
            Vec2 toYou = (you.Position - master.Position).AsVec2;
            if (toYou.LengthSquared < 0.01f) return;
            _masterYouFacing = toYou.Normalized();
            float turn = _masterYouFacing.RotationInRadians;
            if (_masterHeld) HoldMaster(turn);
            else
            {
                WorldPosition spot = new WorldPosition(Mission.Scene, UIntPtr.Zero, master.Position, false);
                master.SetScriptedPositionAndDirection(ref spot, turn, false, Agent.AIScriptedFrameFlags.NoAttack);
            }
            if (_toYouLogged) return;
            _toYouLogged = true;
            SotorLog.Info("Gravemoot preview: the Arena Master turns to you for his own lines.");
        }

        private void AnnounceToTheStands()
        {
            Agent master = AgentOf(MasterId);
            if (master == null || !master.IsActive()) return;
            ConversationManager cm = Campaign.Current?.ConversationManager;
            bool talking = Mission.Mode == MissionMode.Conversation && cm != null && cm.IsConversationInProgress;
            if (!talking && !_masterToStands && !_masterToYou) return;
            try
            {
                string id = talking && (object)cm.SpeakerAgent == master ? LineOnScreen(cm) : null;
                bool toStands = id != null && id.StartsWith(AnnouncementPrefix, StringComparison.Ordinal) && id != CountAside;
                if (toStands)
                {
                    Agent.AIScriptedFrameFlags flags = master.GetScriptedFlags();
                    if ((flags & Agent.AIScriptedFrameFlags.InConversation) != 0) master.SetScriptedFlags(flags & ~Agent.AIScriptedFrameFlags.InConversation);
                    if (_masterToStands) return;
                    _masterToStands = true;
                    _masterToYou = false;
                    if (_masterHeld) HoldMaster(BoxFront.RotationInRadians);
                    else
                    {
                        WorldPosition spot = new WorldPosition(Mission.Scene, UIntPtr.Zero, master.Position, false);
                        master.SetScriptedPositionAndDirection(ref spot, BoxFront.RotationInRadians, false, Agent.AIScriptedFrameFlags.NoAttack);
                    }
                    if (_standsLogged) return;
                    _standsLogged = true;
                    SotorLog.Info($"Gravemoot preview: the Arena Master announces to the stands ({id}).");
                }
                else if (talking && (object)cm.SpeakerAgent == master)
                {

                    bool toYou = (object)cm.ListenerAgent == Agent.Main;
                    if (_masterToStands)
                    {
                        _masterToStands = false;
                        if (!toYou) master.SetAsConversationAgent(true);
                    }
                    if (!toYou && !_masterToYou) return;
                    Agent.AIScriptedFrameFlags flags = master.GetScriptedFlags();
                    if ((flags & Agent.AIScriptedFrameFlags.InConversation) != 0) master.SetScriptedFlags(flags & ~Agent.AIScriptedFrameFlags.InConversation);
                    if (_masterToYou) return;
                    _masterToYou = true;
                    TurnToYou(master);
                }
                else if (!talking && (_masterToStands || _masterToYou))
                {

                    _masterToStands = _masterToYou = false;
                    if (_masterHeld) HoldMaster(_masterTurn);
                    else master.DisableScriptedMovement();
                }
            }
            catch (Exception ex)
            {
                _masterToStands = _masterToYou = false;
                SotorLog.Warn($"Gravemoot preview: the Arena Master's turn to the stands failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void Heckle()
        {
            if (_upright.Count == 0) return;

            foreach (var up in _upright)
            {
                Agent agent = up.Key;
                if (agent == null || !agent.IsActive() || Mission.CurrentTime < up.Value) continue;
                Sheathe(agent, Agent.WeaponWieldActionType.Instant);
                string current = agent.GetCurrentAction(0).GetName();
                if (current != null && Heckles.Contains(current)) continue;
                try
                {
                    ActionIndexCache next = ActionIndexCache.Create(Heckles[_heckle++ % Heckles.Length]);
                    agent.SetActionChannel(0, next, true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Gravemoot preview: a heckle failed ({ex.GetType().Name}): {ex.Message}");
                }
            }
        }

        internal static void FreeLook(Agent agent)
        {
            if (agent == null || !agent.IsActive()) return;
            try
            {
                agent.ResetLookAgent();
                agent.DisableLookToPointOfInterest();
            }
            catch
            {

            }
        }

        private const float SeatReach = 0.8f, SeatStuckReach = 2.5f, SeatWalkFor = 8f, SeatSnapFrom = 0.3f;

        private const float ApproachReach = 0.5f, ApproachMost = 2.5f;
        private static readonly float[] ApproachLifts = { 0f, 0.3f, 0.6f, -0.3f };
        private static readonly Dictionary<Agent, float> WalkLimit = new Dictionary<Agent, float>();

        internal static void WalkThenSit(Agent agent, StandingPoint point, Dictionary<Agent, float> walking)
        {

            if (!IsLiveHandle(agent))
            {
                walking.Remove(agent);
                return;
            }
            FreeLook(agent);
            Vec3 seat = point.GameEntity.GlobalPosition;
            bool found = Approach(point, out Vec3 approach);
            float now = Mission.Current?.CurrentTime ?? 0f;
            float d2 = agent.Position.AsVec2.DistanceSquared(seat.AsVec2);
            float a2 = agent.Position.AsVec2.DistanceSquared(approach.AsVec2);
            bool on = walking.TryGetValue(agent, out float since);
            float limit = WalkLimit.TryGetValue(agent, out float allowed) ? allowed : SeatWalkFor;
            bool stuck = on && (now - since > limit
                                || now - since > 1.5f && d2 <= SeatStuckReach * SeatStuckReach && agent.MovementVelocity.LengthSquared < 0.01f);
            if (d2 <= SeatReach * SeatReach || (found && a2 <= ApproachReach * ApproachReach) || stuck)
            {
                walking.Remove(agent);
                WalkLimit.Remove(agent);
                agent.DisableScriptedMovement();
                if (d2 > SeatSnapFrom * SeatSnapFrom) agent.TeleportToPosition(seat);
                if (stuck) SotorLog.Info($"Gravemoot: {agent.Character?.StringId} put on his seat from {Math.Sqrt(d2):0.0} m after {now - since:0} s (stopped short).");
                agent.UseGameObject(point, -1);
                return;
            }
            if (!on)
            {
                walking[agent] = now;
                WalkLimit[agent] = SeatWalkFor + (float)Math.Sqrt(a2);
                SotorLog.Info($"Gravemoot: {agent.Character?.StringId} walks to his seat, {Math.Sqrt(a2):0.0} m, "
                              + (found ? $"to a navmesh point {approach.AsVec2.Distance(seat.AsVec2):0.0} m before it" : "to the seat itself (no navmesh point near it)")
                              + RouteNote(agent.Position, approach) + ".");
            }
            WorldPosition to = new WorldPosition(Mission.Current.Scene, UIntPtr.Zero, approach, false);
            agent.SetScriptedPosition(ref to, false, Agent.AIScriptedFrameFlags.NoAttack | Agent.AIScriptedFrameFlags.DoNotRun);
        }

        internal static string RouteNote(Vec3 from, Vec3 to)
        {
            try
            {
                Scene scene = Mission.Current?.Scene;
                if (scene == null) return "";
                WorldPosition a = new WorldPosition(scene, UIntPtr.Zero, from, false);
                WorldPosition b = new WorldPosition(scene, UIntPtr.Zero, to, false);
                return scene.GetPathDistanceBetweenPositions(ref a, ref b, 0.3f, out float length)
                    ? $"; the engine's route {length:0.0} m (straight {from.AsVec2.Distance(to.AsVec2):0.0} m)"
                    : "; the engine finds NO route";
            }
            catch (Exception ex)
            {
                return $"; the route check failed ({ex.GetType().Name})";
            }
        }

        internal static bool Approach(StandingPoint point, out Vec3 at)
        {
            MatrixFrame frame = point.GameEntity.GetGlobalFrame();
            Vec3 seat = frame.origin;
            at = seat;
            Scene scene = Mission.Current?.Scene;
            if (scene == null) return false;
            Vec2 ahead = frame.rotation.f.AsVec2;
            ahead = ahead.LengthSquared > 1e-4f ? ahead.Normalized() : new Vec2(0f, 1f);
            for (float r = 0.4f; r <= ApproachMost; r += 0.3f)
            {
                for (int k = 0; k < 12; k++)
                {
                    float turn = ((k + 1) / 2) * (k % 2 == 1 ? 1f : -1f) * (float)Math.PI / 6f;
                    float c = (float)Math.Cos(turn), s = (float)Math.Sin(turn);
                    Vec2 dir = new Vec2(ahead.x * c - ahead.y * s, ahead.x * s + ahead.y * c);
                    foreach (float lift in ApproachLifts)
                    {
                        Vec3 p = new Vec3(seat.x + dir.x * r, seat.y + dir.y * r, seat.z + lift);
                        PathFaceRecord record = PathFaceRecord.NullFaceRecord;
                        scene.GetNavMeshFaceIndex(ref record, p, true);
                        if (!record.IsValid()) continue;
                        at = new Vec3(p.x, p.y, seat.z);
                        return true;
                    }
                }
            }
            return false;
        }

        private readonly Dictionary<Agent, float> _walkingToSeat = new Dictionary<Agent, float>();

        private void KeepSeated(float dt)
        {
            if (_seated.Count == 0) return;
            _seatCheck += dt;
            if (_seatCheck < 1f) return;
            float step = _seatCheck;
            _seatCheck = 0f;
            Heckle();
            KeepWaiting();

            bool talking = Mission.Mode == MissionMode.Conversation;

            _seated.RemoveAll(s =>
            {
                if (s.agent == null || IsLiveHandle(s.agent) || s.agent.IsActive() == false) return false;
                SotorLog.Warn($"Gravemoot: a seat's body ({s.agent.Character?.StringId}) is gone and its slot taken; off the seat list.");
                _walkingToSeat.Remove(s.agent);
                return true;
            });
            foreach (var (agent, point) in _seated)
            {
                if (!IsLiveHandle(agent) || agent.CurrentlyUsedGameObject == point) continue;
                if (_upright.ContainsKey(agent) || _waiting.ContainsKey(agent)) continue;
                if (talking)
                {
                    if (_walkingToSeat.ContainsKey(agent)) _walkingToSeat[agent] += step;
                    continue;
                }
                if (_sitWhenFree.Contains(agent))
                {
                    if (Mission.Mode == MissionMode.Conversation) continue;
                    _sitWhenFree.Remove(agent);

                    try
                    {
                        agent.SetActionChannel(0, ActionIndexCache.act_none, true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
                        agent.DisableScriptedMovement();
                    }
                    catch { }
                }
                try
                {
                    WalkThenSit(agent, point, _walkingToSeat);
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Gravemoot preview: {agent.Character?.StringId} could not sit again ({ex.GetType().Name}): {ex.Message}");
                }
            }
            LiftWraith();
            KeepDrinking();
            KeepMasterHome();
        }

        private void KeepDrinking()
        {
            if (_neb == null || !_neb.IsActive() || _neb.CurrentlyUsedGameObject != _nebSeat) return;
            if (Mission.Mode == MissionMode.Conversation) return;
            if (_nebSeat is AnimationPoint seat && !seat.IsArriveActionFinished) return;
            ActionIndexCache drink = ActionIndexCache.Create(SotorGravemootMarket.CarouseAction);
            if (_neb.GetCurrentAction(0) == drink)
            {
                _nebSince = 0f;
                return;
            }
            _nebSince += 1f;
            if (_nebSince < 3f) return;
            _nebSince = 0f;
            _neb.SetActionChannel(0, drink, true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
            if (_nebMug) return;
            _nebMug = true;
            try { _neb.AddSynchedPrefabComponentToBone(SotorGravemootMarket.CarouseMug, _neb.AgentVisuals.GetRealBoneIndex(HumanBone.ItemR)); }
            catch (Exception ex) { SotorLog.Warn($"Gravemoot preview: the Carousing Lich's mug failed ({ex.GetType().Name}): {ex.Message}"); }
            SotorLog.Info("Gravemoot preview: the Carousing Lich's seat did not start his drink; played on him, the mug in hand.");
        }

        private void LiftWraith()
        {
            if (_wraith == null || !_wraith.IsActive() || _wraith.CurrentlyUsedGameObject != _wraithSeat) return;
            if (_wraithSeat is AnimationPoint seat && !seat.IsArriveActionFinished) return;
            float seatZ = _wraithSeat.GameEntity.GetGlobalFrame().origin.z;
            Vec3 at = _wraith.Position;
            if (at.z >= seatZ + WraithHover - 0.05f) return;
            try
            {
                _wraith.TeleportToPosition(new Vec3(at.x, at.y, seatZ + WraithHover));
                _lifts++;

                if (_lifts == 1 || _lifts % 30 == 0)
                    SotorLog.Info($"Gravemoot preview: the Wraith lifted {WraithHover:0.00} m above his chair ({_lifts} lift(s) so far; z was {at.z:0.00}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot preview: lifting the Wraith failed ({ex.GetType().Name}): {ex.Message}");
                _wraith = null;
            }
        }
    }
}
