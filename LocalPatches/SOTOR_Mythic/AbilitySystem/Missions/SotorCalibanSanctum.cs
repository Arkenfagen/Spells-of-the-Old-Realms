using System;
using System.Collections.Generic;
using System.Linq;
using SandBox;
using SOTOR.CampaignBehaviors;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.AgentOrigins;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    public sealed class SotorCalibanSanctum : MissionLogic
    {
        public static SotorCalibanSanctum Current { get; private set; }

        public const string Spot = "sp_caliban";

        private const string SitAction = "act_sit_beggar_beg", TalkSitAction = "act_sit_beggar_idle";

        private const float SeatBack = 0.55f, TalkBack = 0f;

        internal const float SeatedHead = 0.80f;

        internal static TaleWorlds.MountAndBlade.MBAgentVisuals CalibanVisuals;

        public Agent Caliban { get; private set; }

        public static Agent CalibanAgent => Current?.Caliban != null && Current.Caliban.IsActive() ? Current.Caliban : null;

        private StandingPoint _point;
        private MatrixFrame _spot;
        private bool _placed, _remainsDone, _held;
        private int _lifts;
        private float _actionCheck;
        private readonly List<GameEntity> _remains = new List<GameEntity>();

        public override void AfterStart()
        {
            base.AfterStart();
            Current = this;
            try
            {
                if (SotorMythicBaseMission.PreviewNow || !SotorCaliban.Due) return;
                Hero hero = SotorMentorHeroes.Caliban(true);
                if (hero?.CharacterObject == null) return;
                if (!FindSpot(Mission, out _point, out _spot))
                {
                    SotorLog.Warn($"Caliban: no {Spot} in the Sanctum's scene (a usable point or a marker); he is not placed.");
                    SotorCaliban.CancelThreeWay("no cage spot");
                    return;
                }
                Spawn(hero);
                if (Caliban != null) SotorCaliban.MarkPlaced();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Caliban: he could not be placed in his cage ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public override void OnRemoveBehavior()
        {
            if (Current == this)
            {
                Current = null;
                CalibanVisuals = null;
            }
            base.OnRemoveBehavior();
        }

        internal static bool SpotIn(Mission m) => m != null && FindSpot(m, out _, out _);

        public const string SitPoint = "sp_caliban_sit";

        private static bool FindSpot(Mission m, out StandingPoint point, out MatrixFrame frame) => FindSpot(m, SitPoint, Spot, out point, out frame);

        private static bool FindSpot(Mission m, string sitPoint, string spot, out StandingPoint point, out MatrixFrame frame)
        {
            point = null;
            frame = MatrixFrame.Identity;
            try
            {
                foreach (UsableMachine machine in m.MissionObjects.OfType<UsableMachine>())
                {
                    if (machine?.StandingPoints == null || machine.StandingPoints.Count == 0) continue;
                    bool machineNamed = HasName(machine.GameEntity, sitPoint) || HasName(machine.GameEntity, spot);
                    foreach (StandingPoint p in machine.StandingPoints)
                    {
                        if (p == null || !(machineNamed || HasName(p.GameEntity, sitPoint) || HasName(p.GameEntity, spot))) continue;
                        point = p;
                        frame = p.GameEntity.GetGlobalFrame();
                        break;
                    }
                    if (point != null) break;
                }

                GameEntity marker = m.Scene.FindEntityWithTag(spot) ?? m.Scene.FindEntityWithName(spot);
                if (marker != null) frame = marker.GetGlobalFrame();
                return point != null || marker != null;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Caliban: looking for {spot} failed ({ex.GetType().Name}): {ex.Message}");
                return false;
            }
        }

        public const string CourtSpot = "sp_caliban_court", CourtSitPoint = "sp_caliban_court_sit";

        public bool InCourt { get; private set; }

        internal bool MoveToCourt()
        {
            if (Caliban == null || !Caliban.IsActive()) return false;
            if (!FindSpot(Mission, CourtSitPoint, CourtSpot, out StandingPoint point, out MatrixFrame frame))
            {
                SotorLog.Warn($"Caliban: no {CourtSpot} in the Sanctum's scene; he stays in his own cage for the trial.");
                return false;
            }
            try
            {
                try { if (Caliban.CurrentlyUsedGameObject != null) Caliban.StopUsingGameObject(true); } catch { }

                _point = null;
                _spot = frame;
                _spot.rotation.Orthonormalize();
                Caliban.TeleportToPosition(Seat(false));
                Caliban.LookDirection = new Vec3(Facing.x, Facing.y, 0f);
                Act(SitAction, true);
                InCourt = true;

                SotorMythicBaseMission.HideEntity(HomeCageName);
                SotorLog.Info($"Caliban: carried to the witness cage at {CourtSpot} ({_spot.origin.x:0.00}, {_spot.origin.y:0.00}, {_spot.origin.z:0.00}); his own cage put away.");
                return true;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Caliban: the move to the witness cage failed ({ex.GetType().Name}): {ex.Message}");
                return false;
            }
        }

        internal const string CourtCageName = "sotor_court_witness_cage";

        internal const string HomeCageName = "sotor_caliban_cage";

        internal bool MoveToStand(MatrixFrame stand)
        {
            if (!InCourt || Caliban == null || !Caliban.IsActive()) return false;
            try
            {
                stand.rotation.Orthonormalize();
                MatrixFrame was = _spot;
                GameEntity cage = null;
                try { cage = Mission.Scene.FindEntityWithName(CourtCageName); } catch { }
                if (cage != null)
                {
                    MatrixFrame local = was.TransformToLocal(cage.GetGlobalFrame());
                    cage.SetGlobalFrame(stand.TransformToParent(local));
                }
                else SotorLog.Warn($"Caliban: no {CourtCageName} in the scene; he moves to the stand without it.");
                _spot = stand;
                Caliban.TeleportToPosition(Seat(false));
                Reface("at the stand");
                Act(SitAction, true);
                SotorLog.Info($"Caliban: his cage carried to the witness stand ({stand.origin.x:0.00}, {stand.origin.y:0.00}, {stand.origin.z:0.00}), "
                              + $"facing ({Facing.x:0.00}, {Facing.y:0.00}){(cage == null ? " (no cage)" : "")}.");
                return true;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Caliban: the move to the witness stand failed ({ex.GetType().Name}): {ex.Message}");
                return false;
            }
        }

        internal bool MoveHome()
        {
            if (!InCourt) return true;
            if (Caliban == null || !Caliban.IsActive()) return false;
            try
            {
                if (!FindSpot(Mission, out _, out MatrixFrame home))
                {
                    SotorLog.Warn($"Caliban: no {Spot} to go home to; he stays at the witness stand.");
                    return false;
                }
                _spot = home;
                _spot.rotation.Orthonormalize();
                Caliban.TeleportToPosition(Seat(false));
                Reface("in his own cage");
                Act(SitAction, true);
                InCourt = false;
                SotorMythicBaseMission.HideEntity(CourtCageName);
                SotorMythicBaseMission.ShowEntity(HomeCageName);
                SotorLog.Info($"Caliban: back in his own cage at {Spot} ({_spot.origin.x:0.00}, {_spot.origin.y:0.00}, {_spot.origin.z:0.00}); the witness cage put away.");
                return true;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Caliban: the move home failed ({ex.GetType().Name}): {ex.Message}");
                return false;
            }
        }

        private const float TurnFor = 1.5f;
        private float _turnLeft;

        private void Reface(string why)
        {
            Agent old = Caliban;
            Hero hero = (old?.Character as CharacterObject)?.HeroObject;
            if (old == null || hero?.CharacterObject == null)
            {
                TurnBody();
                return;
            }
            try
            {
                Spawn(hero);
                if (Caliban == null || Caliban == old)
                {
                    Caliban = old;
                    TurnBody();
                    return;
                }
                try { if (old.IsActive()) old.FadeOut(true, false); } catch { }
                SotorLog.Info($"Caliban: made again facing ({Facing.x:0.00}, {Facing.y:0.00}) {why} (his body cannot turn while he sits).");
            }
            catch (Exception ex)
            {
                if (Caliban == null) Caliban = old;
                SotorLog.Warn($"Caliban: making him again failed ({ex.GetType().Name}): {ex.Message}; turned as before.");
                TurnBody();
            }
        }

        private void TurnBody()
        {
            Vec2 f = Facing;
            Caliban.LookDirection = new Vec3(f.x, f.y, 0f);
            try
            {
                var wp = new WorldPosition(Mission.Scene, UIntPtr.Zero, Seat(false), false);
                Caliban.SetScriptedPositionAndDirection(ref wp, f.RotationInRadians, false, Agent.AIScriptedFrameFlags.NoAttack | Agent.AIScriptedFrameFlags.DoNotRun);
                _turnLeft = TurnFor;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Caliban: turning his body failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void TickTurn(float dt)
        {
            if (_turnLeft <= 0f) return;
            _turnLeft -= dt;
            if (_turnLeft > 0f) return;
            try
            {
                Caliban.DisableScriptedMovement();
                Vec2 body = Caliban.GetMovementDirection();
                SotorLog.Info($"Caliban: turned; his body faces ({body.x:0.00}, {body.y:0.00}), wanted ({Facing.x:0.00}, {Facing.y:0.00}).");
            }
            catch { }
        }

        private static bool HasName(WeakGameEntity e, string name)
        {
            for (int depth = 0; depth < 8 && e.IsValid; depth++)
            {
                if (e.Name == name) return true;
                e = e.Parent;
            }
            return false;
        }

        internal static void KeepFacing(Agent agent)
        {
            var me = Current;
            if (me == null || agent == null || !ReferenceEquals(agent, me.Caliban) || !agent.IsActive()) return;
            Vec2 f = me.Facing;
            agent.LookDirection = new Vec3(f.x, f.y, 0f);
        }

        private Vec2 Facing
        {
            get
            {
                Vec2 f = _spot.rotation.f.AsVec2;

                return f.LengthSquared < 0.01f ? new Vec2(-1f, 0f) : f.Normalized();
            }
        }

        private void Spawn(Hero hero)
        {

            _spot.rotation.Orthonormalize();
            var build = new AgentBuildData(new SimpleAgentOrigin(hero.CharacterObject))
                .Team(Mission.PlayerTeam)
                .InitialPosition(Seat(false))
                .InitialDirection(Facing)
                .NoHorses(true)
                .CivilianEquipment(true)
                .Controller(AgentControllerType.AI);
            try
            {
                Monster monster = TaleWorlds.Core.FaceGen.GetMonsterWithSuffix(hero.CharacterObject.Race, "_settlement");
                if (monster != null) build.Monster(monster);
            }
            catch { }
            Agent agent = Mission.SpawnAgent(build);
            if (agent == null)
            {
                SotorLog.Warn("Caliban: his agent could not be made.");
                return;
            }
            SotorMythicBaseMission.GiveBandActions(agent, "_villager");
            Caliban = agent;
            try { CalibanVisuals = agent.AgentVisuals; } catch { CalibanVisuals = null; }

            _point = null;
            Act(SitAction, true);
            agent.FadeIn();
            _placed = true;
            SotorLog.Info($"Caliban: '{hero.Name}' sits in his cage at {Spot} ({_spot.origin.x:0.00}, {_spot.origin.y:0.00}, {_spot.origin.z:0.00}), "
                          + (_point != null ? "on its usable point" : "on its marker with the sitting clip forced") + ".");
        }

        private void Act(string action, bool instant = false)
        {
            try
            {
                ActionIndexCache act = ActionIndexCache.Create(action);
                if (Caliban.GetCurrentAction(0) == act) return;
                Caliban.SetActionChannel(0, act, true, (AnimFlags)0, 0f, 1f, instant ? 0f : -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Caliban: {action} failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private bool Talking()
        {
            var cm = Campaign.Current?.ConversationManager;
            return cm != null && cm.IsConversationInProgress && cm.ConversationAgents != null && cm.ConversationAgents.Any(a => (object)a == Caliban);
        }

        public override void OnMissionTick(float dt)
        {
            if (!_placed || Caliban == null || !Caliban.IsActive()) return;
            try
            {
                if (!_remainsDone && Agent.Main != null)
                {
                    _remainsDone = true;
                    PlaceRemains();
                    if (SotorCaliban.BurstToday) StartBurst();
                }
                TickBurst(dt);
                TickTurn(dt);
                Hold();

                bool talking = Talking();
                _talking = talking;
                _actionCheck += dt;
                if (!talking && _actionCheck < 0.25f) return;
                _actionCheck = 0f;
                Act(talking ? TalkSitAction : SitAction, talking);
            }
            catch (Exception ex)
            {
                _placed = false;
                SotorLog.Warn($"Caliban: holding him in his cage failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private bool _talking;

        private Vec3 Seat(bool talking)
        {
            Vec2 f = Facing;
            float back = SeatBack + (talking ? TalkBack : 0f);
            return new Vec3(_spot.origin.x - f.x * back, _spot.origin.y - f.y * back, _spot.origin.z);
        }

        private void Hold()
        {
            Vec3 want = Seat(_talking);
            Vec3 at = Caliban.Position;
            bool slid = at.AsVec2.DistanceSquared(want.AsVec2) > 0.25f * 0.25f;
            bool sank = at.z < want.z - 0.04f;
            if (!slid && !sank) return;

            Vec3 to = _point != null && !slid ? new Vec3(at.x, at.y, want.z) : want;
            Caliban.TeleportToPosition(to);
            if (++_lifts == 1 || !_held)
            {
                _held = true;
                SotorLog.Info($"Caliban: held in his cage (he was at {at.x:0.00}, {at.y:0.00}, {at.z:0.00}; the spot is at z {want.z:0.00}).");
            }
        }

        private const float BurstMealAhead = 1.5f, BurstYouBack = 4.5f;
        private const float BurstScreamAt = 1.0f, BurstBurstAt = 1.9f, BurstTalkAt = 3.9f;
        private Agent _meal;
        private float _burstClock = -1f;
        private int _burstStep;

        private void StartBurst()
        {
            try
            {
                Hero lord = SotorCaliban.LastLord();
                if (lord?.CharacterObject == null)
                {
                    SotorLog.Warn("Caliban: the burst has no meal (the last lord is not found); his talk waits for a click.");
                    return;
                }
                Vec2 f = Facing;
                Vec2 at2 = _spot.origin.AsVec2 + f * BurstMealAhead;
                float z = NavZ(at2);
                if (float.IsNaN(z)) z = _spot.origin.z;
                var build = new AgentBuildData(new SimpleAgentOrigin(lord.CharacterObject))
                    .Team(Mission.PlayerTeam)
                    .InitialPosition(new Vec3(at2.x, at2.y, z))
                    .InitialDirection(-f)
                    .NoHorses(true)
                    .CivilianEquipment(false)
                    .Controller(AgentControllerType.AI);
                _meal = Mission.SpawnAgent(build);
                if (_meal == null)
                {
                    SotorLog.Warn($"Caliban: {lord.Name}'s body could not be made for the burst.");
                    return;
                }
                _meal.SetAgentFlags(_meal.GetAgentFlags() & ~AgentFlag.CanAttack);
                var wp = new WorldPosition(Mission.Scene, new Vec3(at2.x, at2.y, z));
                _meal.SetScriptedPositionAndDirection(ref wp, (-f).RotationInRadians, false, Agent.AIScriptedFrameFlags.ConsiderRotation);
                _meal.FadeIn();

                Agent me = Agent.Main;
                if (me != null && me.IsActive())
                {
                    Vec2 you2 = _spot.origin.AsVec2 + f * BurstYouBack;
                    float yz = NavZ(you2);
                    if (!float.IsNaN(yz) && Clear(_spot.origin.AsVec2, you2, yz))
                    {
                        me.TeleportToPosition(new Vec3(you2.x, you2.y, yz));
                        me.LookDirection = new Vec3(-f.x, -f.y, 0f);
                    }
                }

                SotorSound.Play2D(SotorDarkRite.FeedSound, SotorDarkRite.FeedSound + ".ogg", "SOTOR_Mythic");
                _burstClock = 0f;
                _burstStep = 2;
                SotorLog.Info($"Caliban: {lord.Name} stands before his cage, the feeding sound playing; the scream in {BurstScreamAt:0.0} s, the burst in {BurstBurstAt:0.0} s.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Caliban: the burst could not start ({ex.GetType().Name}): {ex.Message}");
                _burstStep = 0;
            }
        }

        private const float FeedFade = 0.8f;

        internal void FeedBurst()
        {
            if (_burstStep > 0 && _burstStep < 5) return;
            Fade(true, FeedFade);
            _burstClock = 0f;
            _burstStep = 1;
            SotorLog.Info("Caliban: fed from his talk; to black for the burst.");
        }

        private static void Fade(bool toBlack, float seconds) => SotorServantChase.Fade(toBlack, seconds);

        private void TickBurst(float dt)
        {
            if (_burstStep <= 0 || _burstStep >= 5) return;
            _burstClock += dt;
            try
            {

                if (_burstStep == 1)
                {
                    if (_burstClock < FeedFade + 0.15f) return;
                    StartBurst();
                    Fade(false, FeedFade);
                    if (_burstStep != 2) _burstStep = 5;
                    return;
                }
                if (_burstStep == 2 && _burstClock >= BurstScreamAt)
                {
                    _burstStep = 3;

                    bool voiced = false;
                    if (_meal != null && _meal.IsActive())
                    {
                        try
                        {
                            _meal.MakeVoice(SkinVoiceManager.VoiceType.Death, SkinVoiceManager.CombatVoiceNetworkPredictionType.NoPrediction);
                            voiced = true;
                        }
                        catch (Exception ex) { SotorLog.Warn($"Caliban: the meal's own scream failed ({ex.GetType().Name}): {ex.Message}"); }
                    }
                    if (!voiced)
                    {
                        Hero lord = SotorCaliban.LastLord();
                        string scream = lord != null && lord.IsFemale ? SotorCaliban.ScreamFemale : SotorCaliban.ScreamMale;
                        SotorSound.Play2D(scream, scream + ".ogg", "SOTOR_Mythic");
                    }
                    SotorLog.Info($"Caliban: the meal screams ({(voiced ? "their own voice" : "the .ogg")}); the burst in {BurstBurstAt - BurstScreamAt:0.0} s.");
                }
                else if (_burstStep == 3 && _burstClock >= BurstBurstAt)
                {
                    _burstStep = 4;

                    bool burst = false;
                    if (_meal != null && _meal.IsActive())
                    {
                        try { burst = SotorSpellGoreMissionLogic.BurstScripted(_meal); }
                        catch (Exception ex) { SotorLog.Warn($"Caliban: the meal's burst failed ({ex.GetType().Name}): {ex.Message}"); }
                        if (!burst)
                        {

                            try { _meal.AgentVisuals?.SetVisible(false); } catch { }
                            try
                            {
                                int boom = TaleWorlds.Engine.SoundEvent.GetEventIdFromString("sotor_blood_explosion");
                                if (boom >= 0) Mission.MakeSound(boom, _meal.Position, false, true, -1, -1);
                            }
                            catch { }
                        }
                        try { _meal.FadeOut(true, true); } catch { }
                    }
                    BurstBlood();
                    SotorLog.Info($"Caliban: the meal bursts before his cage{(burst ? "" : " (Spell Gore off: hidden, the blood only)")}.");
                }
                else if (_burstStep == 4 && _burstClock >= BurstTalkAt)
                {
                    _burstStep = 5;
                    var talk = Mission.GetMissionBehavior<SandBox.Conversation.MissionLogics.MissionConversationLogic>();
                    if (talk != null && Caliban != null && Caliban.IsActive() && Campaign.Current?.ConversationManager?.IsConversationInProgress != true)
                    {
                        talk.StartConversation(Caliban, false);
                        SotorLog.Info("Caliban: his talk opens after the burst.");
                    }
                }
            }
            catch (Exception ex)
            {
                _burstStep = 5;
                SotorLog.Warn($"Caliban: the burst failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void BurstBlood()
        {
            try
            {
                Vec2 f = Facing, side = new Vec2(-f.y, f.x);
                Vec2 c = _spot.origin.AsVec2, m = c + f * BurstMealAhead;
                float floor = NavZ(m);
                if (float.IsNaN(floor)) floor = _spot.origin.z;
                Decal("blood_terrain_decal_9", new Vec3(m.x, m.y, floor + 0.3f), Yaw(f) + 0.4f, new Vec3(1.8f, 1.8f, 1.8f), null);
                Vec2 a = m + f * 0.8f + side * 0.4f, b = m - side * 0.9f, d = c + f * 0.6f;
                if (Clear(c, a, floor)) Decal("blood_terrain_decal_1", new Vec3(a.x, a.y, floor + 0.3f), Yaw(f) - 2.885f, new Vec3(1.544f, 1.544f, 1.544f), null);
                if (Clear(c, b, floor)) Decal("blood_terrain_decal_4", new Vec3(b.x, b.y, floor + 0.3f), Yaw(f) + 1.515f, new Vec3(1.865f, 0.875f, 2.421f), null);
                if (Clear(c, d, floor)) Decal("blood_decal_a", new Vec3(d.x, d.y, floor + 0.6f), Yaw(f), new Vec3(1.6f, 1.6f, 1.6f), new[] { 0.5f, 0.5f, 0f, 0.5f });
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Caliban: the burst's blood failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static readonly string[] MessPieces =
        {
            "sotor_exploded_arms_001", "sotor_exploded_arms_002", "sotor_exploded_legs_002", "sotor_exploded_legs_003",
            "sotor_exploded_flesh_pieces_001", "sotor_exploded_flesh_pieces_002", "sotor_exploded_flesh_pieces_003",
            "sotor_exploded_limb_pieces_001", "sotor_exploded_limb_pieces_002", "sotor_exploded_limb_pieces_003",
        };

        private static readonly string[] SweptPieces = { "sotor_exploded_flesh_pieces_002", "sotor_exploded_limb_pieces_001", "sotor_exploded_limb_pieces_003" };

        private void PlaceRemains()
        {
            bool mess = SotorCaliban.MessToday, sweeping = SotorCaliban.SweepingToday;
            if (!mess && !sweeping) return;
            try
            {
                Vec2 f = Facing, side = new Vec2(-f.y, f.x);
                Vec2 c = _spot.origin.AsVec2;

                Vec2 front = c + f * 1.2f;
                float floor = NavZ(front);
                if (float.IsNaN(floor)) floor = Mission.Scene.GetGroundHeightAtPosition(new Vec3(front.x, front.y, _spot.origin.z + 0.5f));
                if (float.IsNaN(floor) || Math.Abs(floor - _spot.origin.z) > 3f) floor = _spot.origin.z;
                bool gore = SotorSettings.EnableSpellGore;
                var rng = new Random(SotorCaliban.Get(SotorCaliban.KMeals) * 7919 + 17);
                int pieces = 0;
                if (mess)
                {

                    Decal("blood_terrain_decal_9", new Vec3(c.x, c.y, floor + 0.3f), Yaw(f), new Vec3(1.5f, 1.5f, 1.5f), null);
                    Vec2 a = c + f * 1.0f, b = c + f * 0.5f - side * 0.6f, d = c + f * 1.4f + side * 0.3f;
                    if (Clear(c, a, floor)) Decal("blood_terrain_decal_1", new Vec3(a.x, a.y, floor + 0.3f), Yaw(f) - 2.885f, new Vec3(1.544f, 1.544f, 1.544f), null);
                    if (Clear(c, b, floor)) Decal("blood_terrain_decal_4", new Vec3(b.x, b.y, floor + 0.3f), Yaw(f) + 1.515f, new Vec3(1.865f, 0.875f, 2.421f), null);
                    if (Clear(c, d, floor)) Decal("blood_decal_a", new Vec3(d.x, d.y, floor + 0.6f), Yaw(f), new Vec3(1.6f, 1.6f, 1.6f), new[] { 0.5f, 0.5f, 0f, 0.5f });
                    if (gore)
                    {
                        var list = new List<string> { rng.Next(2) == 0 ? "sotor_exploded_head_001" : "sotor_exploded_torso_001" };
                        list.AddRange(MessPieces);
                        foreach (string prefab in list) if (Piece(prefab, c, f, floor, rng, 0.35f, 1.7f)) pieces++;
                    }
                }
                else
                {
                    Decal("blood_terrain_decal_9", new Vec3(c.x, c.y, floor + 0.3f), Yaw(f) + 0.7f, new Vec3(1.0f, 1.0f, 1.2f), null);
                    if (gore)
                        foreach (string prefab in SweptPieces) if (Piece(prefab, c, f, floor, rng, 0.6f, 1.5f)) pieces++;
                }
                SotorLog.Info($"Caliban: the remains of {SotorCaliban.LastLordName()} round his cage ({(mess ? "the mess" : "swept up, a little left")}): "
                              + $"{pieces} piece(s){(gore ? "" : " (Spell Gore off: blood only)")}, {_remains.Count - pieces} stain(s), the floor at z {floor:0.00}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Caliban: the remains could not be placed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static float Yaw(Vec2 f) => (float)Math.Atan2(-f.x, f.y);

        private float NavZ(Vec2 p)
        {
            try { return new WorldPosition(Mission.Scene, UIntPtr.Zero, new Vec3(p.x, p.y, _spot.origin.z), false).GetNavMeshZ(); }
            catch { return float.NaN; }
        }

        private bool OnFloor(Vec2 p, float floor)
        {
            float z = NavZ(p);
            return !float.IsNaN(z) && Math.Abs(z - floor) < 0.4f;
        }

        private bool Clear(Vec2 from, Vec2 p, float floor)
        {
            if (!OnFloor(p, floor)) return false;
            try
            {
                Vec3 a = new Vec3(from.x, from.y, floor + 0.25f), b = new Vec3(p.x, p.y, floor + 0.25f);
                Vec2 d = p - from;
                if (d.LengthSquared < 0.01f) return true;

                Vec3 past = b + new Vec3(d.Normalized().x * 0.3f, d.Normalized().y * 0.3f, 0f);
                return !Mission.Scene.RayCastForClosestEntityOrTerrain(a, past, out float _, 0.05f);
            }
            catch
            {
                return true;
            }
        }

        private bool Piece(string prefab, Vec2 c, Vec2 f, float floor, Random rng, float near, float far)
        {
            for (int tries = 0; tries < 6; tries++)
            {
                double angle = (rng.NextDouble() * 2 - 1) * 1.75;
                float r = near + (float)rng.NextDouble() * (far - near);
                float cos = (float)Math.Cos(angle), sin = (float)Math.Sin(angle);
                Vec2 dir = new Vec2(f.x * cos - f.y * sin, f.x * sin + f.y * cos);
                Vec2 p = c + dir * r;
                if (!Clear(c, p, floor)) continue;
                try
                {
                    GameEntity e = GameEntity.Instantiate(Mission.Scene, prefab, false, false, "");
                    if (e == null)
                    {
                        SotorLog.Warn($"Caliban: the gore piece {prefab} is not loaded (SOTOR's Prefabs/sotor_gore_parts.xml).");
                        return false;
                    }
                    MatrixFrame frame = MatrixFrame.Identity;
                    frame.rotation.RotateAboutUp((float)(rng.NextDouble() * Math.PI * 2));
                    frame.origin = new Vec3(p.x, p.y, floor);
                    e.SetGlobalFrame(frame);

                    float low = e.GlobalBoxMin.z;
                    if (!float.IsNaN(low) && Math.Abs(low - floor) < 1f)
                    {
                        frame.origin.z += floor - low + 0.01f;
                        e.SetGlobalFrame(frame);
                    }
                    _remains.Add(e);
                    return true;
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Caliban: the gore piece {prefab} failed ({ex.GetType().Name}): {ex.Message}");
                    return false;
                }
            }
            return false;
        }

        private void Decal(string material, Vec3 at, float yaw, Vec3 scale, float[] argument)
        {
            try
            {
                Material m = Material.GetFromResource(material);
                if (m == null)
                {
                    SotorLog.Warn($"Caliban: decal material {material} not found.");
                    return;
                }
                GameEntity e = GameEntity.CreateEmpty(Mission.Scene, false);
                Decal decal = TaleWorlds.Engine.Decal.CreateDecal(null);
                decal.SetMaterial(m);
                if (argument != null && argument.Length == 4) decal.SetVectorArgument(argument[0], argument[1], argument[2], argument[3]);
                e.AddComponent(decal);
                MatrixFrame frame = MatrixFrame.Identity;
                frame.rotation.RotateAboutUp(yaw);
                frame.rotation.ApplyScaleLocal(scale);
                frame.origin = at;
                e.SetGlobalFrame(frame);
                decal.CheckAndRegisterToDecalSet();
                _remains.Add(e);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Caliban: decal {material} failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
