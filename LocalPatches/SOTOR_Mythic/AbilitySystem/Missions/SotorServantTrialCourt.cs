using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using SandBox;
using SandBox.Conversation.MissionLogics;
using SandBox.Objects.AnimationPoints;
using SandBox.Objects.Usables;
using SOTOR.CampaignBehaviors;
using SOTOR.Extensions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.AgentOrigins;
using TaleWorlds.CampaignSystem.SceneInformationPopupTypes;
using TaleWorlds.Core;
using TaleWorlds.Core.ImageIdentifiers;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.View;
using TaleWorlds.MountAndBlade.View.MissionViews;
using TaleWorlds.ObjectSystem;

namespace SOTOR.AbilitySystem.Missions
{

    public sealed class SotorServantTrialCourt : MissionLogic
    {
        public static SotorServantTrialCourt Current { get; private set; }

        public bool Running { get; private set; }

        public bool InSequence => Running && !_resetDone && (!_over || _resetDue);

        public static Agent FlameAgent => Current?._flame != null && Current._flame.IsActive() ? Current._flame : null;

        public static Agent AuntAgent => Current != null && Current._auntOnStand && Current._aunt != null && Current._aunt.IsActive() ? Current._aunt : null;

        private const string DefenseSpot = "sp_court_defense", DockSpot = "sp_court_dock", LecternSpot = "sp_wedding_lich";

        private static readonly Vec3 DefenseAt = new Vec3(150.4f, 37.7f, -6.2f), DockAt = new Vec3(147.6f, 34.6f, -6.22f), LecternAt = new Vec3(152.9f, 36.55f, -5.8f);
        private const float DefenseYaw = -2.002f, DockYaw = -1.218f, LecternYaw = 1.574f;
        private const string ProsecutionSpot = "sp_court_prosecution", AuntSpot = "sp_court_aunt", AuntLanePrefix = "sp_court_aunt_lane_",
            FlameExitPrefix = "sp_court_flame_exit_", DoorSpawnPrefix = "sp_court_door_spawn_", FlameStairsPrefix = "sp_court_flame_stairs_",
            StairsGuardPrefix = "sp_court_stairs_guard_", ExitDoorSpot = "sp_court_exit_door";
        private static readonly Vec3 ProsecutorAt = new Vec3(151.000f, 34.550f, -6.251f);
        private const float ProsecutorYaw = -0.760f;

        private const string CourtCalibanSpot = "sp_court_caliban_wait";
        private static readonly Vec3 CourtCalibanAt = new Vec3(150.6f, 33.1f, -6.17f);
        private const float CourtCalibanYaw = 0.395f;
        private static readonly Vec3 AuntStandAt = new Vec3(149.100f, 36.700f, -6.219f);
        private const float AuntYaw = -1.610f;

        private static readonly Vec3 CalibanStandAt = new Vec3(147.200f, 36.550f, -6.050f);

        private static readonly Vec3[] AuntLane = { new Vec3(145.2f, 41.5f, -6.06f), new Vec3(146.1f, 39.8f, -6.221f), new Vec3(146.3f, 39.3f, -6.224f), new Vec3(146.8f, 38.8f, -6.235f) };

        private static readonly Vec3[] FlameExit = { new Vec3(147.0f, 34.3f, -6.194f), new Vec3(146.5f, 33.8f, -6.174f), new Vec3(145.6f, 32.7f, -6.096f), new Vec3(145.2f, 32.3f, -6.063f), new Vec3(144.0f, 31.5f, -5.971f) };
        private const string BenchPrefix = "sotor_court_bench";

        private Vec3 _prosAt, _auntAt, _exitDoorAt;
        private Vec2 _prosFace, _auntFace, _exitDoorFace;
        private Vec2[] _auntRoute, _flameExit, _doorFaces, _guardFaces;
        private float _auntEntryZ;
        private Vec3[] _doorSpawns, _flameStairs, _guardAt;

        private void ReadPlaces()
        {
            var m = new SotorSceneMarkers(Mission.Scene, "Servant trial");
            _prosAt = m.Spot(ProsecutionSpot, ProsecutorAt, ProsecutorYaw, out _prosFace);
            _auntAt = m.Spot(AuntSpot, AuntStandAt, AuntYaw, out _auntFace);
            Vec3[] lane = m.List(AuntLanePrefix, 1, AuntLane, null, out _);
            _auntEntryZ = lane[0].z;
            _auntRoute = lane.Select(p => p.AsVec2).Concat(new[] { _auntAt.AsVec2 }).ToArray();
            _flameExit = m.List(FlameExitPrefix, 1, FlameExit, null, out _).Select(p => p.AsVec2).ToArray();
            _doorSpawns = m.List(DoorSpawnPrefix, 1, DoorSpawns, DoorSpawns.Select(_ => DoorYaw).ToArray(), out _doorFaces);
            _flameStairs = m.List(FlameStairsPrefix, 1, FlameStairs, null, out _);
            _guardAt = m.List(StairsGuardPrefix, 1, StairsGuards, StairsGuardYaws, out _guardFaces);
            _exitDoorAt = m.Spot(ExitDoorSpot, ExitDoorAt, ExitDoorYaw, out _exitDoorFace);
            _standSpot = m.Spot(WitnessStandSpot, CalibanStandAt, AuntYaw, out _standFace);
            try { _standArrow = (Mission.Scene.FindEntityWithTag(WitnessStandSpot) ?? Mission.Scene.FindEntityWithName(WitnessStandSpot)) != null; } catch { _standArrow = false; }
            m.Log();
        }

        private const string WitnessStandSpot = "sp_court_witness_stand";
        private Vec3 _standSpot;
        private Vec2 _standFace;
        private bool _standArrow;
        private Vec3 _defenseAt = DefenseAt;
        private float _standAt;
        private const float StandAfter = 2.0f;

        private void CageToStand()
        {
            try { if (_aunt != null && _aunt.IsActive()) _aunt.FadeOut(true, false); } catch { }
            _auntOnStand = false;
            var frame = MatrixFrame.Identity;
            frame.origin = _standSpot;

            Vec2 f = _standArrow && _standFace.LengthSquared > 0.01f ? _standFace.Normalized() : TowardBench(_standSpot);
            frame.rotation.RotateAboutUp((float)Math.Atan2(-f.x, f.y));
            if (SotorCalibanSanctum.Current?.MoveToStand(frame) != true)
                SotorLog.Warn("Servant trial: Caliban's cage could not be carried to the witness stand; he testifies from beside the jury.");

            Shut(SotorCalibanSanctum.CalibanAgent);
        }

        private static Vec2 FaceOf(float yaw) => new Vec2(-(float)Math.Sin(yaw), (float)Math.Cos(yaw));

        private Vec2 TowardBench(Vec3 from)
        {
            Agent lich = SotorServantSanctum.LichAgent;
            Vec3 to = lich != null && lich.IsActive() ? lich.Position : LecternAt;
            Vec2 d = to.AsVec2 - from.AsVec2;
            return d.LengthSquared > 0.01f ? d.Normalized() : TowardDefense(from);
        }

        private Vec2 TowardDefense(Vec3 from)
        {
            Agent main = Agent.Main;
            Vec3 to = main != null && main.IsActive() ? main.Position : _defenseAt;
            Vec2 d = to.AsVec2 - from.AsVec2;
            return d.LengthSquared > 0.01f ? d.Normalized() : FaceOf(AuntYaw);
        }

        public enum Step { None, ToWake, ToCourt, AuntUp, AuntOut, Record, Acquit, Duel, Recess, Choice, HerExecution, BindChoice, Bound, Leaves, CalibanOut, Reset }

        private Step _step;
        private SotorServantTrial.Talk _due;
        private float _dueAt;
        private int _openFails;
        private float _idle;
        private const float ResumeAfter = 3f;

        internal static void Ask(Step step)
        {
            if (Current != null) Current._step = step;
        }

        internal static void Due(SotorServantTrial.Talk talk, float delay = 0.3f)
        {
            var c = Current;
            if (c == null) return;
            c._due = talk;
            c._dueAt = c.Mission.CurrentTime + delay;
        }

        private Hero _flameHero;
        private Agent _flame, _aunt;
        private bool _auntOnStand, _auntDismissed, _courtSet, _over;
        private readonly List<Agent> _jurors = new List<Agent>();
        private readonly List<Agent> _shut = new List<Agent>();
        private float _poseCheck;

        private static readonly AccessTools.FieldRef<MissionConversationLogic, HashSet<Agent>> Uninteractable =
            AccessTools.FieldRefAccess<MissionConversationLogic, HashSet<Agent>>("_uninteractableAgents");

        public override void OnBehaviorInitialize()
        {
            base.OnBehaviorInitialize();
            Current = this;
            SotorServantTrial.Reset();
            SotorServantTrial.HoldsTheRoom = false;
        }

        public override void AfterStart()
        {
            base.AfterStart();
            ReadPlaces();

            try { Mission.CanAgentRout_AdditionalCondition += NotHer; } catch { }

            try
            {
                foreach (StandingPoint p in BenchPoints(false)) p.SetIsDisabledForPlayersSynched(true);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant trial: the benches' seats could not be shut to you ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private bool NotHer(Agent a) => a != _flame && !_walks.Any(w => w.Run && w.Agent == a);

        public override void OnRemoveBehavior()
        {
            if (Current == this) Current = null;
            base.OnRemoveBehavior();
        }

        protected override void OnEndMission()
        {
            base.OnEndMission();
            try { Mission.CanAgentRout_AdditionalCondition -= NotHer; } catch { }
            LetYouGo("the visit's end");
            SotorCourtMusic.Stop("the visit's end");
            SotorServantTrial.HoldsTheRoom = false;
            SotorServantTrial.Next = SotorServantTrial.Talk.None;
            if (_fade != 0) Fade(false, 0.1f);
            if (Running && SotorServantTrial.Verdict == 0)
                SotorLog.Info("Servant trial: the visit ended before the verdict; the trial starts again on the next walk in while she is your prisoner.");
            if (Running && _sentencing && !_over)
                SotorLog.Info($"Servant trial: the visit ended during the sentencing (srv_chase {SotorServantTrial.Chase}); it picks up again on the next walk in.");
        }

        internal bool Start(Hero flame)
        {
            if (Running) return true;
            Agent servant = SotorServantSanctum.ServantAgent, lich = SotorServantSanctum.LichAgent;
            if (servant == null || lich == null)
            {
                SotorLog.Warn($"Servant trial: {(servant == null ? "no servant" : "no Ancient Lich")} in this visit; the trial waits for the next walk in.");
                return false;
            }
            _flameHero = flame;
            Running = true;
            SotorServantTrial.Reset();
            SotorServantTrial.HoldsTheRoom = true;
            SotorServantSanctum.Current?.Hold(true);
            SotorCaliban.CancelThreeWay("the trial");

            SotorServantTrial.Next = SotorServantTrial.Talk.Ready;
            SotorLog.Info($"Servant trial: '{flame.Name}' is in your prisoners on the walk in; the trial begins (flame_ready).");
            return true;
        }

        private bool _youHeld;
        private MissionMainAgentController _youController;

        private bool YouHeldNow => Running && !_escape && _courtSet && !_resetDone && _duel == Duel.None && _jury == Duel.None;

        private const float StuckAfter = 60f;
        private float _stuckFor;
        private bool _stuckSaid;

        internal static bool LeavingBarred
        {
            get
            {
                var c = Current;
                if (c == null || !c.Running) return false;

                if (SotorServantTrial.Next == SotorServantTrial.Talk.Ready && c._due == SotorServantTrial.Talk.None) return false;
                bool owes = !c._over || c._due != SotorServantTrial.Talk.None || SotorServantTrial.Next != SotorServantTrial.Talk.None;
                return owes && c._stuckFor < StuckAfter;
            }
        }

        private void TickStuck(float dt)
        {
            if (!Running) return;
            bool talking = Campaign.Current?.ConversationManager?.IsConversationInProgress == true;
            bool busy = talking || _due != SotorServantTrial.Talk.None || _fade != 0 || _duel != Duel.None || _jury != Duel.None
                        || _step != Step.None || _executionShown || SotorCourtBannerView.Up || _standAt > 0f
                        || SotorServantTrial.Next == SotorServantTrial.Talk.Ready;
            _stuckFor = busy ? 0f : _stuckFor + dt;
            if (_stuckFor >= StuckAfter && !_stuckSaid && (!_over || SotorServantTrial.Next != SotorServantTrial.Talk.None))
            {
                _stuckSaid = true;
                SotorLog.Warn($"Servant trial: nothing has moved for {StuckAfter:0} s (next talk {SotorServantTrial.Next}); you may leave the Sanctum again.");
            }
        }

        private void TickYouHeld()
        {
            bool hold = YouHeldNow;
            if (!hold && !_youHeld) return;
            if (_youController == null) _youController = Mission.GetMissionBehavior<MissionMainAgentController>();
            if (hold)
            {
                if (_youController != null) _youController.IsChatOpen = true;
                AbilityManagerMissionLogic.MainAgentHeld = true;
                Agent main = Agent.Main;
                if (main != null && main.IsActive() && !main.IsAIControlled)
                {
                    main.MovementInputVector = Vec2.Zero;
                    main.MovementFlags = 0U;
                }
                if (!_youHeld) SotorLog.Info($"Servant trial: you are held at the defense ({(_youController != null ? "native's controller reads no keys, you still turn" : "NO controller found, only the keys cleared")}).");
                _youHeld = true;
                return;
            }
            LetYouGo("the court's hold over");
        }

        private void LetYouGo(string why)
        {
            if (!_youHeld) return;
            _youHeld = false;
            try { if (_youController != null) _youController.IsChatOpen = false; } catch { }
            AbilityManagerMissionLogic.MainAgentHeld = false;
            SotorLog.Info($"Servant trial: you are free to move ({why}).");
        }

        public override void OnMissionTick(float dt)
        {
            try
            {
                SotorCourtMusic.Tick();
                TickYouHeld();
                TickStuck(dt);
                if (_fade != 0)
                {
                    TickFade(dt);
                    return;
                }
                TickWalks(dt);
                KeepGavel(dt);
                KeepKnife(dt);
                if (_duel != Duel.None)
                {
                    TickDuel(dt);
                    return;
                }
                if (_jury != Duel.None)
                {
                    TickJury(dt);
                    return;
                }

                if (_executionShown) return;
                bool talking = Campaign.Current?.ConversationManager?.IsConversationInProgress == true;
                HoldPoses(dt, talking);
                if (talking)
                {
                    _idle = 0f;
                    return;
                }
                if (_auntDismissed && _auntOnStand) AuntLeaves();
                if (_standAt > 0f)
                {
                    if (Mission.CurrentTime < _standAt) return;
                    _standAt = 0f;
                    FadeThrough(CageToStand, () => Due(SotorServantTrial.Talk.T3, 0.5f));
                    return;
                }
                if (_step != Step.None)
                {
                    Step step = _step;
                    _step = Step.None;
                    Act(step);
                    return;
                }
                if (_due != SotorServantTrial.Talk.None)
                {
                    if (Mission.CurrentTime >= _dueAt && !SotorCourtBannerView.Up && ServantHasWalkedUp(dt)) OpenTalk();
                    return;
                }
                if (_resetDue)
                {
                    TickReset(dt);
                    return;
                }

                if (Running && !_over && SotorServantTrial.Next != SotorServantTrial.Talk.None && SotorServantTrial.Next != SotorServantTrial.Talk.Ready
                    && !SotorCourtBannerView.Up)
                {
                    _idle += dt;
                    if (_idle < ResumeAfter) return;
                    _idle = 0f;
                    SotorLog.Info($"Servant trial: the talk '{SotorServantTrial.Next}' closed early; opened again.");
                    Due(SotorServantTrial.Next, 0f);
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant trial: the tick failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void Act(Step step)
        {
            switch (step)
            {
                case Step.ToWake:
                    FadeThrough(PlaceForWake, () => Due(SotorServantTrial.Talk.Wake, 0.4f));
                    break;
                case Step.ToCourt:
                    FadeThrough(() => SetCourt(), AfterCourtSet);
                    break;
                case Step.AuntUp:
                    AuntComesUp();
                    break;
                case Step.AuntOut:

                    if (_auntOnStand) AuntLeaves();
                    _standAt = Mission.CurrentTime + StandAfter;
                    break;
                case Step.Leaves:
                    HeLeaves();
                    break;
                case Step.Record:
                    ShowCourtRecord();
                    break;
                case Step.Acquit:
                    Acquit();
                    break;
                case Step.Duel:
                    StartDuel();
                    break;
                case Step.Recess:
                    JuryRises();
                    break;
                case Step.Choice:

                    ShowChoice(true);
                    break;
                case Step.HerExecution:
                    ShowHerExecution();
                    break;
                case Step.BindChoice:
                    ShowBindChoice();
                    break;
                case Step.Bound:
                    SotorLog.Info("Servant trial: \"Where do you want me, then?\" The court is over; he rides with you.");

                    _adjourned = true;
                    TrialDone();
                    break;
                case Step.CalibanOut:
                    FadeThrough(CalibanHome, () => Due(SotorServantTrial.Talk.T4, 0.5f));
                    break;
                case Step.Reset:
                    _adjourned = true;
                    FadeThrough(ResetRoom, null);
                    break;
            }
        }

        private void CalibanHome() => CalibanTo(CourtCalibanSpot, CourtCalibanAt, CourtCalibanYaw, "after his testimony");

        private const float AdjournBeat = 0.2f;

        internal static bool InSession => Current != null && Current.Running && Current._courtSet && !Current._resetDone;

        internal static bool JoinMort()
        {
            try
            {
                Agent lich = SotorServantSanctum.LichAgent;
                var cm = Campaign.Current?.ConversationManager;
                if (lich == null || !lich.IsActive() || cm == null) return lich != null;
                if (!cm.ConversationAgents.Any(c => (object)c == lich)) cm.AddConversationAgents(new IAgent[] { lich }, true);
                return true;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant trial: Mort could not join the talk for his last word ({ex.GetType().Name}): {ex.Message}");
                return false;
            }
        }

        internal static void AdjournedSaid()
        {
            var c = Current;
            if (c == null) return;
            c._adjourned = true;
            Gavel();
            SotorLog.Info("Servant trial: \"Court is adjourned!\" said in the talk; to black once it closes.");
        }
        private bool _resetDue, _resetDone, _adjourned;
        private float _resetIdle;
        private MBActionSet _lichActions;
        private bool _lichActionsKept;

        private void TickReset(float dt)
        {
            if (!_resetDue || _resetDone) return;

            if (SotorServantTrial.Next == SotorServantTrial.Talk.Adjourn)
            {
                SotorServantTrial.Next = SotorServantTrial.Talk.None;
                _adjourned = true;
            }

            bool busy = SotorServantTrial.Next != SotorServantTrial.Talk.None
                        || Mission.GetMissionBehavior<SotorServantInterludeSanctum>()?.Busy == true;
            if (busy)
            {
                _resetIdle = 0f;
                return;
            }
            if (!_adjourned)
            {
                _adjourned = true;
                SotorLog.Info("Servant trial: the trial is over with no \"Court is adjourned!\" talk; to black at once.");
            }
            _resetIdle += dt;
            if (_resetIdle < AdjournBeat) return;
            _resetIdle = 0f;
            FadeThrough(ResetRoom, null);
        }

        private void ResetRoom()
        {
            if (_resetDone) return;
            _resetDone = true;
            _resetDue = false;
            SotorCourtMusic.Stop("the court put away");
            try
            {
                foreach (Agent j in _jurors.Concat(_risen))
                    try { if (j != null && j.IsActive()) j.FadeOut(true, false); } catch { }
                _jurors.Clear();
                _jurorSeats.Clear();
                _jurorLooks.Clear();
                HideTheDead();
                if (_flame != null && _flame.IsActive() && !_flameRunning)
                {
                    try { _flame.FadeOut(true, false); } catch { }
                    _flame = null;
                }
                SotorMythicBaseMission.Court(false);
                Unshut(SotorServantSanctum.LichAgent);
                if (!SotorMythicBaseMission.LichHome(_lichActions, _lichActionsKept))
                    SotorLog.Warn("Servant trial: the Ancient Lich could not be set back on his seat; he stays at the lectern.");
                SotorCalibanSanctum.Current?.MoveHome();
                Unshut(SotorCalibanSanctum.CalibanAgent);

                foreach (WalkPlan w in _walks) { w.Runner?.Stop(); try { w.Agent?.DisableScriptedMovement(); } catch { } }
                _walks.Clear();
                bool leaving = SotorServantInterlude.Ending == SotorServantInterlude.EndLeft;

                if (leaving)
                {
                    Agent gone = SotorServantSanctum.ServantAgent;
                    try { if (gone != null && gone.IsActive()) gone.FadeOut(true, false); } catch { }
                }
                if (!leaving && (SotorServantInterlude.Open || SotorServantInterlude.Ending == SotorServantInterlude.EndRisen))
                {
                    Agent him = SotorServantSanctum.ServantAgent;
                    Unshut(him);
                    if (SotorServantInterlude.Ending == SotorServantInterlude.EndRisen)
                    {

                        try { him?.FadeOut(true, false); } catch { }
                        SotorServantSanctum.Current?.BackToBroom("the court put away (the lich made again at his broom)");
                    }
                    else SotorServantSanctum.Current?.ReleaseToBroom("the court put away");
                }
                SotorLog.Info("Servant trial: the court is put away; everyone back in their places.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant trial: putting the court away failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private const float TalkWithin = 2.5f, ApproachGiveUp = 15f, ReAimEvery = 0.5f;

        private const float PoolTalkWithin = 8f;
        private float _approachFor = -1f, _reAim;

        private bool ServantHasWalkedUp(float dt)
        {
            SotorServantTrial.Talk talk = _due;
            if (talk != SotorServantTrial.Talk.Ready && talk != SotorServantTrial.Talk.Owed && talk != SotorServantTrial.Talk.Gone
                && talk != SotorServantTrial.Talk.Escaped) return true;
            Agent him = SotorServantSanctum.ServantAgent, main = Agent.Main;
            if (him == null || main == null || !him.IsActive() || !main.IsActive()) return true;

            float within = _courtSet && (talk == SotorServantTrial.Talk.Escaped || talk == SotorServantTrial.Talk.Owed || talk == SotorServantTrial.Talk.Gone)
                ? PoolTalkWithin : TalkWithin;
            float d = him.Position.AsVec2.Distance(main.Position.AsVec2);
            if (d <= within || _approachFor >= ApproachGiveUp)
            {
                if (_approachFor >= 0f)
                    SotorLog.Info($"Servant trial: he {(d <= within ? "reached you" : "could not reach you")} ({d:0.0} m); '{talk}' opens.");
                _approachFor = -1f;
                return true;
            }
            if (_approachFor < 0f)
            {
                _approachFor = 0f;
                _reAim = 0f;
                try { if (him.CurrentlyUsedGameObject != null) him.StopUsingGameObject(true); } catch { }
                SotorLog.Info($"Servant trial: he walks up to you before '{talk}' ({d:0.0} m away).");
            }
            _approachFor += dt;
            _reAim -= dt;
            if (_reAim <= 0f)
            {
                _reAim = ReAimEvery;
                try
                {
                    Vec3 away = him.Position - main.Position;
                    away.z = 0f;

                    Vec3 to = main.Position + (away.LengthSquared > 1e-4f ? away.NormalizedCopy() : Vec3.Forward) * (within * 0.64f);
                    var wp = new WorldPosition(Mission.Scene, UIntPtr.Zero, to, false);
                    him.SetScriptedPosition(ref wp, false, Agent.AIScriptedFrameFlags.DoNotRun | Agent.AIScriptedFrameFlags.NoAttack);
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Servant trial: his walk up to you failed ({ex.GetType().Name}): {ex.Message}; the talk opens where he is.");
                    _approachFor = ApproachGiveUp;
                }
            }
            return false;
        }

        private void OpenTalk()
        {
            SotorServantTrial.Talk talk = _due;
            _due = SotorServantTrial.Talk.None;
            SotorServantTrial.Next = talk;
            Agent opener = talk == SotorServantTrial.Talk.Ready || talk == SotorServantTrial.Talk.Owed || talk == SotorServantTrial.Talk.Gone
                           || talk == SotorServantTrial.Talk.Escaped
                ? SotorServantSanctum.ServantAgent
                : SotorServantSanctum.LichAgent ?? SotorServantSanctum.ServantAgent;
            var logic = Mission.GetMissionBehavior<MissionConversationLogic>();
            if (opener == null || logic == null || Agent.Main == null || !Agent.Main.IsActive())
            {

                if (++_openFails <= 5)
                {
                    _due = talk;
                    _dueAt = Mission.CurrentTime + 1.5f;
                }
                SotorLog.Warn($"Servant trial: the talk '{talk}' could not open (no {(opener == null ? "speaker" : logic == null ? "conversation logic" : "player")}); "
                              + (_openFails <= 5 ? "trying again." : "given up."));
                return;
            }
            _openFails = 0;
            try
            {
                logic.StartConversation(opener, false);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant trial: the talk '{talk}' failed to open ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private const string RiteFlameSpot = "sp_trial_rite_flame", RitePlayerSpot = "sp_trial_rite_player",
            RiteServantSpot = "sp_trial_rite_servant", RiteLichSpot = "sp_trial_rite_lich";

        private static readonly Vec3 RiteFlameAt = new Vec3(96.400f, 40.300f, 0.000f), RitePlayerAt = new Vec3(94.700f, 37.300f, 0.000f),
            RiteServantAt = new Vec3(97.300f, 38.700f, 0.000f), RiteLichAt = new Vec3(94.600f, 41.100f, 0.000f);
        private const float RiteFlameYaw = 2.626f, RitePlayerYaw = -0.516f, RiteServantYaw = 2.064f, RiteLichYaw = -3.115f;

        private void CalibanTo(string spot, Vec3 at, float yaw, string why)
        {
            var caliban = SotorCalibanSanctum.Current;
            if (caliban == null) return;
            Vec2 face = FaceOf(yaw);
            Spot(spot, ref at, ref face);
            SotorMythicBaseMission.ShowEntity(SotorCalibanSanctum.CourtCageName);
            if (!caliban.InCourt && !caliban.MoveToCourt())
            {
                SotorLog.Warn($"Servant trial: Caliban could not be brought into the court for {why}.");
                return;
            }
            var frame = MatrixFrame.Identity;
            frame.origin = at;
            frame.rotation.RotateAboutUp((float)Math.Atan2(-face.x, face.y));
            if (!caliban.MoveToStand(frame)) SotorLog.Warn($"Servant trial: Caliban's cage could not be carried to {spot} for {why}.");
            Shut(SotorCalibanSanctum.CalibanAgent);
        }

        private void PlaceForWake()
        {
            Vec3 flameAt = RiteFlameAt, playerAt = RitePlayerAt, servantAt = RiteServantAt, lichAt = RiteLichAt;
            Vec2 flameFace = FaceOf(RiteFlameYaw), playerFace = FaceOf(RitePlayerYaw), servantFace = FaceOf(RiteServantYaw), lichFace = FaceOf(RiteLichYaw);
            Spot(RiteFlameSpot, ref flameAt, ref flameFace);
            Spot(RitePlayerSpot, ref playerAt, ref playerFace);
            Spot(RiteServantSpot, ref servantAt, ref servantFace);
            Spot(RiteLichSpot, ref lichAt, ref lichFace);
            Agent player = Agent.Main;
            if (player != null && player.IsActive())
            {
                player.TeleportToPosition(playerAt + new Vec3(0f, 0f, 0.4f));
                player.LookDirection = new Vec3(playerFace.x, playerFace.y, 0f);
                SotorCourtBannerView.FaceCamera(playerFace);
            }
            Agent servant = SotorServantSanctum.ServantAgent;
            if (servant != null)
            {
                try { if (servant.CurrentlyUsedGameObject != null) servant.StopUsingGameObject(true); } catch { }
                Stand(servant, servantAt + new Vec3(0f, 0f, 0.3f), servantFace);

                if (!_sentencing) GiveKnife();
            }

            if (!SotorMythicBaseMission.LichToCourt(lichAt + new Vec3(0f, 0f, 0.3f), lichFace))
                SotorLog.Warn("Servant trial: the Ancient Lich could not be stood at the side of the room.");
            SpawnFlame(flameAt, flameFace);
            Shut(SotorServantSanctum.LichAgent);
            Shut(SotorServantSanctum.ServantAgent);
            Shut(SotorCalibanSanctum.CalibanAgent);
            Shut(_flame);
            SotorLog.Info($"Servant trial: his rite in the main room: her standing bound by the ritual room's doors ({flameAt.x:0.00}, {flameAt.y:0.00}), "
                          + $"the servant beside her ({servantAt.x:0.00}, {servantAt.y:0.00}), Mort ({lichAt.x:0.00}, {lichAt.y:0.00}), you ({playerAt.x:0.00}, {playerAt.y:0.00}), "
                          + $"Caliban in his own cage{(SotorCalibanSanctum.CalibanAgent == null ? " (NOT here)" : "")}.");
        }

        private void PlaceForCourt(bool movePlayer = true)
        {
            Vec3 defense = DefenseAt, dock = DockAt, lectern = LecternAt;
            Vec2 defenseFace = FaceOf(DefenseYaw), dockFace = FaceOf(DockYaw), lecternFace = FaceOf(LecternYaw);
            Spot(DefenseSpot, ref defense, ref defenseFace);
            Spot(DockSpot, ref dock, ref dockFace);
            Spot(LecternSpot, ref lectern, ref lecternFace);
            _defenseAt = defense;
            Agent player = Agent.Main;
            if (movePlayer && player != null && player.IsActive())
            {
                player.TeleportToPosition(defense + new Vec3(0f, 0f, 0.4f));
                player.LookDirection = new Vec3(defenseFace.x, defenseFace.y, 0f);

                SotorCourtBannerView.FaceCamera(defenseFace);
            }
            if (!SotorMythicBaseMission.LichToCourt(lectern + new Vec3(0f, 0f, 0.3f), lecternFace))
                SotorLog.Warn("Servant trial: the Ancient Lich could not be stood at the court's lectern.");
            if (_flame != null && _flame.IsActive())
            {
                Stand(_flame, dock + new Vec3(0f, 0f, 0.3f), dockFace);
                Pose(_flame, ChainedAction);
            }
            SotorLog.Info($"Servant trial: the court's places: you at the defense ({defense.x:0.00}, {defense.y:0.00}), her in the dock ({dock.x:0.00}, {dock.y:0.00}) before the south jury, "
                          + $"Mort at the podium ({lectern.x:0.00}, {lectern.y:0.00}).");
        }

        private void SpawnFlame(Vec3 at, Vec2 face)
        {
            if (_flame != null && _flame.IsActive()) return;
            if (_flameHero == null || !_flameHero.IsAlive) return;
            CharacterObject who = _flameHero?.CharacterObject;
            if (who == null) return;
            try
            {

                Equipment eq = (who.FirstBattleEquipment ?? who.FirstCivilianEquipment ?? new Equipment()).Clone(false);
                for (EquipmentIndex i = EquipmentIndex.WeaponItemBeginSlot; i < EquipmentIndex.NumAllWeaponSlots; i++) eq[i] = default(EquipmentElement);
                _flame = Mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(who))
                    .Team(Mission.PlayerTeam)
                    .InitialPosition(at + new Vec3(0f, 0f, 0.3f))
                    .InitialDirection(face)
                    .NoHorses(true)
                    .Equipment(eq)
                    .Controller(AgentControllerType.AI));
                if (_flame == null) return;
                _flame.SetMortalityState(Agent.MortalityState.Invulnerable);
                try { _flame.SetAgentFlags(_flame.GetAgentFlags() & ~AgentFlag.CanAttack); } catch { }
                Stand(_flame, at + new Vec3(0f, 0f, 0.3f), face);
                Pose(_flame, ChainedAction);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant trial: she could not be put in the dock ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void SetCourt(bool inPlace = false)
        {
            TakeKnife();
            PlaceForCourt(!inPlace);
            SotorMythicBaseMission.Court(true);
            _courtSet = true;

            if (_sentencing || _escape) { if (!_deadFellHere) LayOutTheDead(); }
            else SeatJury();
            CalibanTo(CourtCalibanSpot, CourtCalibanAt, CourtCalibanYaw, "the court");
            Agent lich = SotorServantSanctum.LichAgent;
            if (lich != null)
            {

                try
                {
                    if (!_lichActionsKept)
                    {
                        _lichActions = lich.ActionSet;
                        _lichActionsKept = true;
                    }
                }
                catch { }

                try { lich.SetActionChannel(0, ActionIndexCache.act_none, true, 0UL, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true); } catch { }
                SotorMythicBaseMission.LichBookShown(false);
                GiveGavel();
            }
            Agent servant = SotorServantSanctum.ServantAgent;
            if (servant != null && !inPlace) Stand(servant, _prosAt + new Vec3(0f, 0f, 0.3f), _prosFace);
            if (!inPlace) SotorCourtMusic.Start("the court is set");
            SotorLog.Info($"Servant trial: the court is set ({_jurors.Count} juror(s) seated, Caliban {(SotorCalibanSanctum.Current?.InCourt == true ? "in his witness cage on the right" : "NOT in the witness cage")}).");
        }

        private void AfterCourtSet()
        {
            SotorCourtBannerView.Show(SotorText.Rendered("sotor_servant_court_title"), SotorCourtBannerView.TitleSound, SotorCourtBannerView.TitleSeconds);
            if (SotorServantTrial.PendingPoints >= 0)
            {
                SotorServantTrial.Points = SotorServantTrial.PendingPoints;
                SotorServantTrial.PendingPoints = -1;
                SotorLog.Info($"Servant trial: the console's {SotorServantTrial.Points} point(s) to start with.");
            }
            if (SotorServantTrial.PendingVerdict != 0)
            {
                SotorServantTrial.Points = SotorServantTrial.PendingVerdict == 1 ? 4 : 0;
                SotorServantTrial.PendingVerdict = 0;
                SotorServantTrial.Testimony = 4;
                SotorLog.Info($"Servant trial: the console's jump straight to the verdict ({SotorServantTrial.Points} point(s)).");
                Due(SotorServantTrial.Talk.Verdict, 0.5f);
                return;
            }
            Due(SotorServantTrial.Talk.Open, 0.5f);
        }

        internal bool JumpToVerdict(int verdict)
        {
            if (!Running || !_courtSet || _fade != 0 || _duel != Duel.None || SotorServantTrial.Verdict != 0) return false;
            if (Campaign.Current?.ConversationManager?.IsConversationInProgress == true) return false;
            SotorServantTrial.Points = verdict == 1 ? 4 : 0;
            SotorServantTrial.Testimony = 4;
            _step = Step.None;
            Due(SotorServantTrial.Talk.Verdict, 0.2f);
            return true;
        }

        private static readonly int[] FewerBones = { 2, 6, 10 };
        private bool _fewerJurors;

        private readonly Dictionary<Agent, (CharacterObject Who, int Set)> _jurorLooks = new Dictionary<Agent, (CharacterObject, int)>();

        private readonly Dictionary<Agent, StandingPoint> _jurorSeats = new Dictionary<Agent, StandingPoint>();

        private void SeatJury()
        {
            if (_jurors.Any(j => j != null && j.IsActive())) return;
            var talk = Mission.GetMissionBehavior<MissionConversationLogic>();
            int i = 0, k = -1;
            foreach (StandingPoint seat in BenchPoints(true))
            {
                if (i >= 12) break;
                k++;
                if (_fewerJurors && FewerBones.Contains(k))
                {
                    i++;
                    continue;
                }
                bool woman = i % 3 == 1, merchant = i % 4 == 3;
                CharacterObject who = SotorMythicBaseMission.GuestTroop(woman, merchant);
                if (who == null)
                {
                    SotorLog.Warn("Servant trial: no skeleton townsfolk for the jury.");
                    return;
                }
                try
                {
                    MatrixFrame f = seat.GameEntity.GetGlobalFrame();
                    Vec2 face = f.rotation.f.AsVec2.LengthSquared > 0.01f ? f.rotation.f.AsVec2.Normalized() : Vec2.Forward;
                    var data = new AgentBuildData(new SimpleAgentOrigin(who))
                        .Team(Mission.PlayerTeam)
                        .InitialPosition(f.origin + new Vec3(0f, 0f, 0.2f))
                        .InitialDirection(face)
                        .NoHorses(true)
                        .CivilianEquipment(true)
                        .Equipment(SotorMythicBaseMission.GuestOutfitFor(who, woman ? 8 + i % 6 : i % 8))
                        .Controller(AgentControllerType.AI);
                    try
                    {
                        Monster monster = TaleWorlds.Core.FaceGen.GetMonsterWithSuffix(who.Race, "_settlement");
                        if (monster != null) data.Monster(monster);
                    }
                    catch { }
                    Agent a = Mission.SpawnAgent(data);
                    if (a == null) continue;
                    a.SetMortalityState(Agent.MortalityState.Invulnerable);
                    try { a.SetAgentFlags(a.GetAgentFlags() & ~AgentFlag.CanAttack); } catch { }
                    if (talk != null) Uninteractable(talk).Add(a);
                    try { a.GetComponent<CampaignAgentComponent>()?.CreateAgentNavigator(); } catch { }
                    try { a.UseGameObject(seat, -1); } catch (Exception ex) { SotorLog.Warn($"Servant trial: a juror could not sit ({ex.GetType().Name}): {ex.Message}"); }
                    _jurors.Add(a);
                    _jurorSeats[a] = seat;
                    _jurorLooks[a] = (who, woman ? 8 + i % 6 : i % 8);
                    i++;
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Servant trial: a juror failed ({ex.GetType().Name}): {ex.Message}");
                }
            }
        }

        private const int WaveDead = 8;
        private readonly List<Agent> _corpses = new List<Agent>();
        private bool _laidOut;

        private void LayOutTheDead()
        {

            if (_laidOut) return;
            _laidOut = true;
            int i = 0, made = 0;
            var used = new List<Vec2>();
            foreach (StandingPoint seat in BenchPoints(true))
            {
                if (i >= 12) break;
                bool woman = i % 3 == 1, merchant = i % 4 == 3;
                CharacterObject who = SotorMythicBaseMission.GuestTroop(woman, merchant);
                if (who == null) break;
                MatrixFrame f = seat.GameEntity.GetGlobalFrame();
                Vec2 face = f.rotation.f.AsVec2.LengthSquared > 0.01f ? f.rotation.f.AsVec2.Normalized() : Vec2.Forward;
                Vec2 side = new Vec2(-face.y, face.x);
                Vec2 at = f.origin.AsVec2 + face * (0.9f + MBRandom.RandomFloat * 1.3f) + side * (MBRandom.RandomFloat - 0.5f);
                if (LayDead(who, SotorMythicBaseMission.GuestOutfitFor(who, woman ? 8 + i % 6 : i % 8), at, used)) made++;
                i++;
            }
            for (int k = 0, tries = 0; k < WaveDead && tries < WaveDead * 6; tries++)
            {
                Vec2 at = new Vec2(144.5f + MBRandom.RandomFloat * 7.5f, 33.6f + MBRandom.RandomFloat * 5.0f);
                CharacterObject who = MBObjectManager.Instance.GetObject<CharacterObject>(WaveTroops[k % WaveTroops.Length]);
                if (who == null) break;
                if (LayDead(who, null, at, used)) { made++; k++; }
            }
            SotorLog.Info($"Servant trial: the jury fight's dead lie where they fell ({made} bodies).");
        }

        private bool LayDead(CharacterObject who, Equipment clothes, Vec2 at, List<Vec2> used)
        {
            Vec2[] keepClear = { _defenseAt.AsVec2, DockAt.AsVec2, _prosAt.AsVec2, _standSpot.AsVec2, LecternAt.AsVec2, CourtCalibanAt.AsVec2 };
            if (keepClear.Any(p => p.Distance(at) < 1.3f) || used.Any(p => p.Distance(at) < 0.8f)) return false;
            Vec3 ground = new Vec3(at.x, at.y, _defenseAt.z);
            try { float z = Mission.Scene.GetGroundHeightAtPosition(new Vec3(at.x, at.y, _defenseAt.z + 1f)); if (!float.IsNaN(z) && Math.Abs(z - _defenseAt.z) < 1.5f) ground.z = z; } catch { }
            PathFaceRecord face = PathFaceRecord.NullFaceRecord;
            try { Mission.Scene.GetNavMeshFaceIndex(ref face, ground, true); } catch { }
            if (!face.IsValid()) return false;
            try
            {
                var data = new AgentBuildData(new SimpleAgentOrigin(who)).Team(Mission.PlayerTeam)
                    .InitialPosition(ground + new Vec3(0f, 0f, 0.2f))
                    .InitialDirection(new Vec2(MBRandom.RandomFloat - 0.5f, MBRandom.RandomFloat - 0.5f).Normalized())
                    .NoHorses(true).CivilianEquipment(clothes != null).Controller(AgentControllerType.AI);
                if (clothes != null) data.Equipment(clothes);
                Agent a = Mission.SpawnAgent(data);
                if (a == null) return false;
                a.SetMortalityState(Agent.MortalityState.Mortal);
                var blow = new Blow(a.Index) { DamageType = DamageTypes.Blunt, BaseMagnitude = 10000f, GlobalPosition = a.Position, DamagedPercentage = 1f };
                a.Die(blow, Agent.KillInfo.Invalid);
                _corpses.Add(a);
                used.Add(at);
                return true;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant trial: a body could not be laid out ({ex.GetType().Name}): {ex.Message}");
                return false;
            }
        }

        private void HideTheDead()
        {
            int n = 0, items = 0;
            foreach (Agent c in _corpses)
                try { if (c != null && !c.IsActive()) { c.AgentVisuals?.SetVisible(false); n++; } } catch { }
            _corpses.Clear();

            try { Mission.ClearCorpses(false); }
            catch (Exception ex) { SotorLog.Warn($"Servant trial: the corpses could not be cleared ({ex.GetType().Name}): {ex.Message}"); }
            try
            {
                foreach (SpawnedItemEntity s in Mission.MissionObjects.OfType<SpawnedItemEntity>().ToList())
                {
                    if (s == null || !s.CreatedAtRuntime || s.IsRemoved || s.HasUser) continue;
                    s.GameEntity.Remove(80);
                    items++;
                }
            }
            catch (Exception ex) { SotorLog.Warn($"Servant trial: the dropped weapons could not be cleared ({ex.GetType().Name}): {ex.Message}"); }
            SotorLog.Info($"Servant trial: {n} bod{(n == 1 ? "y" : "ies")} and {items} dropped item(s) taken off the floor.");
        }

        private IEnumerable<StandingPoint> BenchPoints(bool oneASeat)
        {
            var all = new List<StandingPoint>();
            foreach (Chair chair in Mission.MissionObjects.OfType<Chair>())
            {
                if (chair?.StandingPoints == null || !NameStarts(chair.GameEntity, BenchPrefix)) continue;
                if (!oneASeat)
                {
                    all.AddRange(chair.StandingPoints.Where(p => p != null));
                    continue;
                }
                var seats = new Dictionary<int, StandingPoint>();
                int solo = -1000;
                foreach (StandingPoint p in chair.StandingPoints)
                {
                    if (p == null) continue;
                    int group = p is AnimationPoint ap && ap.GroupId >= 0 ? ap.GroupId : solo--;
                    if (!seats.TryGetValue(group, out StandingPoint had) || (!IsFront(had) && IsFront(p))) seats[group] = p;
                }
                all.AddRange(seats.Values);
            }
            return all;
        }

        private static bool IsFront(StandingPoint p)
        {
            try { return p != null && (p.GameEntity.Name ?? "").Contains("front"); }
            catch { return false; }
        }

        private static bool NameStarts(WeakGameEntity e, string prefix)
        {
            for (int depth = 0; depth < 8 && e.IsValid; depth++)
            {
                if ((e.Name ?? "").StartsWith(prefix, StringComparison.Ordinal)) return true;
                e = e.Parent;
            }
            return false;
        }

        private void AuntComesUp()
        {
            try
            {
                CharacterObject who = SotorMythicBaseMission.GuestTroop(true, false);
                if (who == null) throw new InvalidOperationException("no skeleton townswoman");
                Vec2 start = _auntRoute[0], next = _auntRoute[1];
                var data = new AgentBuildData(new SimpleAgentOrigin(who))
                    .Team(Mission.PlayerTeam)
                    .InitialPosition(new Vec3(start.x, start.y, _auntEntryZ + 0.3f))
                    .InitialDirection((next - start).Normalized())
                    .NoHorses(true)
                    .CivilianEquipment(true)
                    .Equipment(SotorMythicBaseMission.GuestOutfitFor(who, 11, "headscarf"))
                    .Controller(AgentControllerType.AI);
                try
                {
                    Monster monster = TaleWorlds.Core.FaceGen.GetMonsterWithSuffix(who.Race, "_settlement");
                    if (monster != null) data.Monster(monster);
                }
                catch { }
                _aunt = Mission.SpawnAgent(data);
                if (_aunt == null) throw new InvalidOperationException("her agent could not be made");
                _aunt.SetMortalityState(Agent.MortalityState.Invulnerable);
                try { _aunt.SetAgentFlags(_aunt.GetAgentFlags() & ~AgentFlag.CanAttack); } catch { }
                Shut(_aunt);
                _aunt.FadeIn();
                Walk(_aunt, _auntRoute, 1, false);
                SotorLog.Info("Servant trial: the late great aunt shuffles up from behind the pews.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant trial: the aunt could not come up ({ex.GetType().Name}): {ex.Message}; her testimony goes on without her body.");
                Due(SotorServantTrial.Talk.AuntIn, 0.5f);
            }
        }

        internal static void DismissAunt()
        {
            if (Current != null) Current._auntDismissed = true;
        }

        private void AuntLeaves()
        {
            _auntDismissed = false;
            _auntOnStand = false;
            if (_aunt == null || !_aunt.IsActive()) return;
            var back = _auntRoute.Reverse().ToArray();
            Walk(_aunt, back, 1, true);
            SotorLog.Info("Servant trial: the aunt shuffles off behind the pews.");
        }

        private sealed class WalkPlan
        {
            public Agent Agent;
            public Vec3[] Route;
            public bool UseZ;
            public int Index;
            public bool FadeAtEnd, Run;

            public SotorRunner Runner;
            public float Leg, Total, Limit, LegMax;
        }

        private readonly List<WalkPlan> _walks = new List<WalkPlan>();
        private const float LegLimit = 6f, WalkLimit = 18f, Arrived = 0.45f, ArrivedHeight = 1.0f;

        private void Walk(Agent agent, Vec2[] route, int from, bool fadeAtEnd, bool run = false) =>
            Walk(agent, route.Select(p => new Vec3(p.x, p.y, 0f)).ToArray(), false, from, fadeAtEnd, run, WalkLimit);

        private void Walk(Agent agent, Vec3[] route, bool useZ, int from, bool fadeAtEnd, bool run, float limit)
        {
            foreach (WalkPlan old in _walks.Where(w => w.Agent == agent)) old.Runner?.Stop();
            _walks.RemoveAll(w => w.Agent == agent);
            var plan = new WalkPlan { Agent = agent, Route = route, UseZ = useZ, Index = from, FadeAtEnd = fadeAtEnd, Run = run, Limit = limit };
            _walks.Add(plan);
            Toward(plan);
        }

        private Vec3 PointOf(WalkPlan w) => w.UseZ ? w.Route[w.Index] : new Vec3(w.Route[w.Index].x, w.Route[w.Index].y, w.Agent.Position.z);

        internal static void ForceRun(Agent a)
        {
            if (a == null || !a.IsActive()) return;
            try { a.SetMaximumSpeedLimit(-1f, false); } catch { }
            try { if (a.WalkMode) a.EventControlFlags |= Agent.EventControlFlag.Run; } catch { }
        }

        private void Toward(WalkPlan w)
        {
            try
            {
                Vec3 to = PointOf(w);
                if (w.Run)
                {
                    if (w.Runner == null) w.Runner = new SotorRunner(w.Agent, "Sycorax (the court)");
                    w.Runner.Go(to);
                }
                else
                {
                    var wp = new WorldPosition(Mission.Scene, UIntPtr.Zero, to, false);
                    w.Agent.SetScriptedPosition(ref wp, false, Agent.AIScriptedFrameFlags.DoNotRun | Agent.AIScriptedFrameFlags.NoAttack);
                }
                w.Leg = 0f;

                w.LegMax = Math.Max(LegLimit, w.Agent.Position.AsVec2.Distance(to.AsVec2) / 3f + 2f);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant trial: a walk could not go on ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void TickWalks(float dt)
        {
            for (int i = _walks.Count - 1; i >= 0; i--)
            {
                WalkPlan w = _walks[i];
                if (w.Agent == null || !w.Agent.IsActive())
                {
                    _walks.RemoveAt(i);
                    continue;
                }
                w.Leg += dt;
                w.Total += dt;
                Vec3 to = PointOf(w);
                if (w.Run) w.Runner?.Tick(dt);
                bool there = w.Agent.Position.AsVec2.Distance(to.AsVec2) <= Arrived && (!w.UseZ || Math.Abs(w.Agent.Position.z - to.z) <= ArrivedHeight);
                if (!there && w.Leg > w.LegMax)
                {
                    if (w.Run)
                    {

                        SotorLog.Info($"Servant trial: {w.Agent.Character?.StringId} did not reach ({to.x:0.0}, {to.y:0.0}, {to.z:0.0}) in {w.LegMax:0} s; on to the next (no teleport).");
                    }
                    else
                    {

                        SotorLog.Info($"Servant trial: {w.Agent.Character?.StringId} set down at ({to.x:0.0}, {to.y:0.0}, {to.z:0.0}) after {w.LegMax:0} s.");
                        w.Agent.TeleportToPosition(to);
                    }
                    there = true;
                }
                if (!there && w.Total < w.Limit) continue;
                if (there && w.Index < w.Route.Length - 1 && w.Total < w.Limit)
                {
                    w.Index++;
                    Toward(w);
                    continue;
                }
                _walks.RemoveAt(i);
                w.Runner?.Stop();
                try { w.Agent.DisableScriptedMovement(); } catch { }
                if (w.FadeAtEnd)
                {

                    if (Campaign.Current?.ConversationManager?.ConversationAgents?.Any(a => (object)a == w.Agent) == true)
                    {
                        _walks.Insert(i, w);
                        w.Total = w.Limit;
                        continue;
                    }
                    try { w.Agent.FadeOut(true, false); } catch { }

                    if (w.Agent == _flame && _jury == Duel.On) SotorSound.Play2D("sotor_wedding_door", "sotor_wedding_door.ogg", "SOTOR_Mythic");
                }
                else if (w.Agent == _aunt) AuntArrived();
            }
        }

        private void AuntArrived()
        {
            Stand(_aunt, _auntAt + new Vec3(0f, 0f, 0.3f), _auntFace);
            _auntOnStand = true;
            Due(SotorServantTrial.Talk.AuntIn, 0.3f);
        }

        private void ShowCourtRecord()
        {
            int t = SotorServantTrial.Testimony, s = SotorServantTrial.Statement;
            string[] pieces = SotorServantTrial.PiecesFor(t);
            try
            {
                var text = SotorText.GetObject("sotor_servant_court_record_text");
                text.SetTextVariable("WHO", SotorText.GetObject(t == 1 || t == 4 ? "sotor_servant_court_record_pros" : "sotor_servant_court_record_wit"));
                text.SetTextVariable("STATEMENT", SotorText.GetObject(t == 2 ? $"sotor_servant_court_t2_for_{s}" : $"sotor_servant_court_t{t}_{s}"));
                var rows = pieces.Select(p => (SotorText.Rendered(p), SotorText.Rendered(p + "_desc"))).ToList();
                bool open = SotorCourtRecordPopup.Open(SotorText.Rendered("sotor_servant_court_record_title"), text.ToString(), rows,
                    SotorText.Rendered("sotor_servant_p_back"), SotorText.Rendered("sotor_servant_court_p_take"),
                    SotorText.Rendered("sotor_servant_court_record_back"), SotorText.Rendered("sotor_servant_court_record_none"),
                    k => SotorNextFrame.Run(() => PiecePicked(k, pieces)), () => SotorNextFrame.Run(PieceCancelled));
                if (!open) PieceCancelled();
                else SotorLog.Info($"Servant trial: the court record for testimony {t} statement {s} ({pieces.Length} piece(s)).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant trial: the court record could not be shown ({ex.GetType().Name}): {ex.Message}");
                PieceCancelled();
            }
        }

        private void PiecePicked(int piece, string[] pieces)
        {
            int t = SotorServantTrial.Testimony, s = SotorServantTrial.Statement;
            SotorServantTrial.Evidence = piece;
            SotorServantTrial.Right = SotorServantTrial.IsRight(t, s, piece);
            if (!SotorServantTrial.Right) SotorServantTrial.Warnings++;
            SotorCourtBannerView.Show(SotorText.Rendered("sotor_servant_court_p_take"));
            SotorLog.Info($"Servant trial: \"Take that!\" {(piece >= 0 && piece < pieces.Length ? pieces[piece] : "?")} against testimony {t} statement {s}: "
                          + (SotorServantTrial.Right ? "RIGHT" : $"wrong (warning {SotorServantTrial.Warnings})") + ".");
            Due(SotorServantTrial.Talk.Result, 0.2f);
        }

        private void PieceCancelled()
        {
            SotorServantTrial.Evidence = -1;
            Due(SotorServantTrial.Talk.Cross, 0.2f);
        }

        private void Acquit()
        {
            SotorServantTrial.SetRecord(SotorServantTrial.Acquitted);
            SotorServantFlame.WalkFree("acquitted at the trial");

            if (_flame != null && _flame.IsActive()) Walk(_flame, _flameExit, 0, true);
            Due(SotorServantTrial.Talk.AcquitAfter, 2.5f);
        }

        internal static void GuiltyRecess() => Ask(Step.Recess);

        private static readonly Vec3[] DoorSpawns =
        {
            new Vec3(98.45f, 38.70f, 0.088f), new Vec3(98.45f, 37.60f, 0.187f), new Vec3(99.85f, 38.70f, 0.019f),
            new Vec3(101.95f, 36.60f, -0.738f), new Vec3(102.65f, 37.40f, -0.874f), new Vec3(102.95f, 38.40f, -1.177f),
        };
        private const float DoorYaw = -1.61f;

        private static readonly Vec3[] FlameStairs =
        {
            new Vec3(146.5f, 33.8f, -6.174f), new Vec3(144.0f, 31.5f, -5.971f), new Vec3(140.12f, 30.62f, -6.006f), new Vec3(135.88f, 32.38f, -6.18f),
            new Vec3(131.78f, 34.88f, -5.789f), new Vec3(127.38f, 36.38f, -6.161f), new Vec3(122.62f, 36.88f, -6.277f), new Vec3(117.62f, 36.88f, -6.179f),
            new Vec3(112.33f, 36.88f, -4.134f), new Vec3(102.88f, 37.12f, -0.819f), new Vec3(98.38f, 38.62f, 0.097f), new Vec3(93.78f, 36.73f, 0.089f),
            new Vec3(90.12f, 34.62f, -0.109f), new Vec3(85.53f, 35.92f, -0.006f), new Vec3(80.87f, 37.29f, 0.679f), new Vec3(80.15f, 36.69f, 1.52f),
            new Vec3(79.22f, 36.58f, 2.235f), new Vec3(78.37f, 36.93f, 2.96f), new Vec3(77.89f, 37.65f, 3.67f), new Vec3(77.8f, 38.49f, 4.363f),
        };

        private static readonly Vec3[] StairsGuards = { new Vec3(82.75f, 38.75f, -0.048f), new Vec3(80.75f, 39.6f, 5.859f), new Vec3(80.8f, 39.6f, 11.499f) };
        private static readonly float[] StairsGuardYaws = { -1.6739f, 1.3208f, 1.3633f };

        private static readonly Vec3 ExitDoorAt = new Vec3(81.6f, 38.39f, 11.514f);

        private const float ExitDoorYaw = -1.5708f, ExitDoorWidth = 2.4f, ExitDoorHeight = 3f, GuardWakeWithin = 8f, FlightLimit = 60f;

        private const int FlightCutBeforeEnd = 7;
        private SotorArenaExitDoor _juryDoor;
        private static readonly string[] WaveTroops = { "sotor_skeleton_swordsman", "sotor_skeleton_spearman", "sotor_skeleton", "sotor_skeleton_swordsman", "sotor_skeleton_spearman", "sotor_skeleton" };
        private const string JurorBladeFrom = "sotor_skeleton_swordsman";
        private const int Waves = 2;
        private const float FirstWaveAt = 5f, NextWaveAt = 25f, StefanoAt = 1.0f, RecessAt = 4.5f, JuryEndBeat = 2.5f, StragglerWait = 90f;
        private const int StragglersAtMost = 3;

        private Duel _jury;
        private float _juryTime, _juryEndTimer, _targetCheck;
        private int _wavesSent;
        private bool _juryWon, _saidStefano, _saidRecess, _flameRunning, _doorUnreachable, _stragglersCrumbled;
        private Team _jurySide;
        private readonly List<Agent> _risen = new List<Agent>();
        private readonly List<Agent> _guards = new List<Agent>();
        private readonly HashSet<Agent> _guardsAwake = new HashSet<Agent>();

        private void JuryRises()
        {
            SotorCourtMusic.Stop("the jury rises");
            Agent main = Agent.Main;
            if (_jury != Duel.None || main == null || !main.IsActive())
            {
                SotorLog.Warn("Servant trial: no jury fight (no player); the chase waits on the Sanctum's menu.");
                SotorServantTrial.SetRecord(SotorServantTrial.Guilty);
                SotorServantTrial.SetChase(SotorServantTrial.Ran);
                TrialDone();
                return;
            }
            SotorServantTrial.Next = SotorServantTrial.Talk.None;
            SotorServantTrial.SetRecord(SotorServantTrial.Guilty);
            SotorServantTrial.SetChase(SotorServantTrial.Ran);
            SotorServantTrial.HoldsTheRoom = true;
            Mission.SetMissionMode(MissionMode.Battle, false);

            Mission.IsFriendlyMission = false;
            _jurySide = Mission.Teams.Attacker ?? Mission.Teams.Add(BattleSideEnum.Attacker, 0xFF2A1A3Au, 0xFF101010u, null, true, false, true);
            try { _jurySide.SetIsEnemyOf(Mission.PlayerTeam, true); Mission.PlayerTeam.SetIsEnemyOf(_jurySide, true); } catch { }

            Formation jury = _jurySide.GetFormation(FormationClass.Infantry);
            EquipmentElement blade = default(EquipmentElement), shield = default(EquipmentElement);
            Bladed(out blade, out shield);
            var stood = _jurors.Where(j => j != null && j.IsActive()).ToList();
            int nudged = 0;
            jury.BeginSpawn(stood.Count, false);
            foreach (Agent j in stood)
            {
                try
                {
                    if (RisenSpot(j, out Vec3 at, out Vec2 face)) nudged++;
                    _jurorLooks.TryGetValue(j, out var look);
                    try { if (j.CurrentlyUsedGameObject != null) j.StopUsingGameObject(true); } catch { }
                    try { j.FadeOut(true, false); } catch { }
                    CharacterObject who = look.Who ?? SotorMythicBaseMission.GuestTroop(false, false);
                    if (who == null) continue;
                    Equipment eq = SotorMythicBaseMission.GuestOutfitFor(who, look.Set).Clone(false);
                    if (!blade.IsEmpty) eq[EquipmentIndex.WeaponItemBeginSlot] = blade;
                    if (!shield.IsEmpty) eq[EquipmentIndex.Weapon1] = shield;
                    Agent a = SpawnFoe(who, eq, at, face, jury);
                    if (a != null) _risen.Add(a);
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Servant trial: a juror could not rise ({ex.GetType().Name}): {ex.Message}");
                }
            }
            jury.EndSpawn();
            _jurors.Clear();
            _jurorSeats.Clear();
            try { jury.SetMovementOrder(MovementOrder.MovementOrderCharge); } catch { }

            StandBack(true);
            if (_flame != null && _flame.IsActive())
            {
                _flameRunning = true;
                try { _flame.SetActionChannel(0, ActionIndexCache.act_none, true, 0UL, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true); } catch { }

                Vec3[] flight = _flameStairs.Take(Math.Max(1, _flameStairs.Length - FlightCutBeforeEnd)).ToArray();
                Walk(_flame, flight, true, 0, true, true, FlightLimit);
                SotorLog.Info($"Servant trial: her flight ends at ({flight[flight.Length - 1].x:0.0}, {flight[flight.Length - 1].y:0.0}) where she fades ({flight.Length} of {_flameStairs.Length} points).");
            }
            SpawnGuards();
            _doorUnreachable = !DoorReachable(main) || !OpenJuryDoor();
            _stragglersCrumbled = false;
            main.SetMortalityState(Agent.MortalityState.Mortal);
            LendWeapons(main);
            _jury = Duel.On;
            _juryTime = 0f;
            _wavesSent = 0;
            _saidStefano = _saidRecess = false;
            _due = SotorServantTrial.Talk.None;
            SotorLog.Info($"Servant trial: THE JURY RISES ({_risen.Count} juror(s) armed beside the benches, {nudged} moved out of a bench); "
                          + $"she runs for the spiral stairs; {_guards.Count} on the stairs; the door at the top ends it "
                          + $"{(_doorUnreachable ? "NOT (no route to it or no panel: the last wave's end does)" : "(E on it)")}; the chase is owed from now (srv_chase 1).");
        }

        private const float ExitDoorPullOut = 0.65f;
        private static readonly Vec3 MiddleDoorAt = new Vec3(81.6f, 38.39f, 5.86f);
        private SotorArenaExitDoor _juryDoorMiddle;

        private SotorArenaExitDoor MakeJuryDoor(string name, Vec3 at)
        {
            Vec2 toward = _exitDoorFace.LengthSquared > 0.01f ? _exitDoorFace : new Vec2(1f, 0f);
            SotorArenaExitDoor door = SotorArenaExitDoor.PlaceFacing(Mission.Scene, name, at, toward, ExitDoorWidth, ExitDoorHeight,
                "sotor_servant_court_door", out string how, ExitDoorPullOut);
            if (door == null) SotorLog.Warn($"Servant trial: {name} could not be made.");
            else SotorLog.Info($"Servant trial: {name} made ({how}).");
            return door;
        }

        private bool OpenJuryDoor()
        {
            try
            {
                if (_juryDoor == null) _juryDoor = MakeJuryDoor("the door at the stairs' top", _exitDoorAt);
                if (_juryDoor == null) return false;
                foreach (SotorArenaExitDoor door in new[] { _juryDoor, _juryDoorMiddle })
                {
                    if (door == null) continue;
                    door.Open = true;
                    door.OnLeave = () => SotorNextFrame.Run(() =>
                    {
                        if (_jury != Duel.On) return;
                        int left = _risen.Count(a => a != null && a.IsActive() && a.Health > 0f);
                        SotorLog.Info($"Servant trial: you used a door up the stairs ({left} of hers still standing); the cut to the chase.");
                        JuryOver(true);
                    });
                }
                return true;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant trial: the door at the stairs' top failed ({ex.GetType().Name}): {ex.Message}");
                return false;
            }
        }

        private const float RiseAhead = 0.15f, BodyRadius = 0.22f;
        private static readonly Vec2 BenchHalf = new Vec2(1.36f, 0.25f);

        private bool RisenSpot(Agent j, out Vec3 at, out Vec2 face)
        {
            at = j.Position;
            face = j.LookDirection.AsVec2.LengthSquared > 0.01f ? j.LookDirection.AsVec2.Normalized() : Vec2.Forward;
            if (!_jurorSeats.TryGetValue(j, out StandingPoint seat) || seat == null) return false;
            try
            {
                MatrixFrame f = seat.GameEntity.GetGlobalFrame();
                Vec2 fw = f.rotation.f.AsVec2;
                if (fw.LengthSquared > 0.01f) face = fw.Normalized();
                at = f.origin + new Vec3(face.x * RiseAhead, face.y * RiseAhead, 0f);
                WeakGameEntity bench = seat.GameEntity;
                for (int depth = 0; depth < 8 && bench.IsValid && !(bench.Name ?? "").StartsWith(BenchPrefix, StringComparison.Ordinal); depth++)
                    bench = bench.Parent;
                if (!bench.IsValid) return false;
                MatrixFrame b = bench.GetGlobalFrame();
                Vec3 local = b.TransformToLocal(at);
                if (Math.Abs(local.x) > BenchHalf.x + BodyRadius || Math.Abs(local.y) > BenchHalf.y + BodyRadius) return false;
                Vec3 seatLocal = b.TransformToLocal(f.origin);
                float side = seatLocal.y < 0f ? -1f : 1f;
                local.y = side * (BenchHalf.y + BodyRadius + 0.05f);
                at = b.TransformToParent(local);
                return true;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant trial: a juror's rising spot failed ({ex.GetType().Name}): {ex.Message}; where he sat.");
                return false;
            }
        }

        private void SpawnGuards()
        {
            _guards.Clear();
            _guardsAwake.Clear();
            Formation f = _jurySide.GetFormation(FormationClass.Skirmisher);
            f.BeginSpawn(_guardAt.Length, false);
            for (int i = 0; i < _guardAt.Length; i++)
            {
                try
                {
                    CharacterObject who = MBObjectManager.Instance.GetObject<CharacterObject>(WaveTroops[i % WaveTroops.Length]);
                    if (who == null) continue;
                    Vec2 face = _guardFaces[i];
                    Agent a = Mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(who))
                        .Team(_jurySide)
                        .Formation(f)
                        .InitialPosition(_guardAt[i] + new Vec3(0f, 0f, 0.3f))
                        .InitialDirection(face)
                        .NoHorses(true)
                        .Controller(AgentControllerType.AI));
                    if (a == null) continue;
                    a.FadeIn();
                    a.SetWatchState(Agent.WatchState.Alarmed);
                    a.SetAutomaticTargetSelection(false);
                    var wp = new WorldPosition(Mission.Scene, UIntPtr.Zero, _guardAt[i] + new Vec3(0f, 0f, 0.3f), false);
                    a.SetScriptedPositionAndDirection(ref wp, face.RotationInRadians, false, Agent.AIScriptedFrameFlags.None);
                    _guards.Add(a);
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Servant trial: a guard on the stairs could not be placed ({ex.GetType().Name}): {ex.Message}");
                }
            }
            f.EndSpawn();
        }

        private static readonly Vec3[] Pointers = { new Vec3(98.45f, 38.70f, 0.09f), new Vec3(89.2f, 34.3f, -0.11f) };
        private static readonly float[] PointerYaws = { -1.61f, -1.134f };
        private const float CourtWestEdge = 143f;
        private bool _pointersUp, _saidStairs;

        private void TickEscapeCues()
        {

            if (_pointersUp) return;
            WalkPlan w = _walks.FirstOrDefault(p => p.Agent == _flame);
            int foot = Math.Max(0, _flameStairs.Length - 7);
            bool atStairs = w != null ? w.Index >= foot : true;
            if (!atStairs) return;
            _pointersUp = true;
            SpawnPointers();
            if (!_saidStairs && SotorServantSanctum.ServantAgent != null)
            {
                _saidStairs = true;
                Ribbon("sotor_servant_court_stairs_s", SotorServantSanctum.ServantAgent);
            }
        }

        private void SpawnPointers()
        {
            Formation f = _jurySide.GetFormation(FormationClass.Skirmisher);
            f.BeginSpawn(Pointers.Length, false);
            int made = 0;
            for (int i = 0; i < Pointers.Length; i++)
            {
                try
                {
                    CharacterObject who = MBObjectManager.Instance.GetObject<CharacterObject>(WaveTroops[(i + 1) % WaveTroops.Length]);
                    if (who == null) continue;
                    Vec2 face = FaceOf(PointerYaws[i]);
                    Agent a = Mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(who)).Team(_jurySide).Formation(f)
                        .InitialPosition(Pointers[i] + new Vec3(0f, 0f, 0.3f)).InitialDirection(face).NoHorses(true).Controller(AgentControllerType.AI));
                    if (a == null) continue;
                    a.FadeIn();
                    a.SetWatchState(Agent.WatchState.Alarmed);
                    a.SetAutomaticTargetSelection(false);
                    var wp = new WorldPosition(Mission.Scene, UIntPtr.Zero, Pointers[i] + new Vec3(0f, 0f, 0.3f), false);
                    a.SetScriptedPositionAndDirection(ref wp, face.RotationInRadians, false, Agent.AIScriptedFrameFlags.None);
                    _guards.Add(a);
                    made++;
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Servant trial: one of her doorway guards could not be placed ({ex.GetType().Name}): {ex.Message}");
                }
            }
            f.EndSpawn();
            SotorLog.Info($"Servant trial: she reaches the stairs' foot; {made} of hers stand in the doorways she ran through.");
        }

        private void TickGuards(Agent main)
        {
            foreach (Agent g in _guards)
            {
                if (g == null || !g.IsActive() || _guardsAwake.Contains(g)) continue;
                if (g.Position.Distance(main.Position) > GuardWakeWithin && g.Health >= g.HealthLimit) continue;
                WakeGuard(g, main);
            }
        }

        private void WakeGuard(Agent g, Agent main)
        {
            _guardsAwake.Add(g);
            try
            {
                g.DisableScriptedMovement();
                g.SetTargetAgent(main);
                g.Formation?.SetMovementOrder(MovementOrder.MovementOrderCharge);
            }
            catch { }
            SotorLog.Info($"Servant trial: a guard on the stairs wakes ({g.Character?.StringId}).");
        }

        private bool DoorReachable(Agent main)
        {
            try
            {
                var from = new WorldPosition(Mission.Scene, UIntPtr.Zero, main.Position, false);
                var to = new WorldPosition(Mission.Scene, UIntPtr.Zero, _exitDoorAt + new Vec3(0f, 0f, 0.3f), false);
                if (Mission.Scene.GetPathDistanceBetweenPositions(ref from, ref to, 0.3f, out float length))
                {
                    SotorLog.Info($"Servant trial: the door at the stairs' top ({_exitDoorAt.x:0.0}, {_exitDoorAt.y:0.0}, {_exitDoorAt.z:0.0}): the engine's route {length:0} m.");
                    return true;
                }
                SotorLog.Warn($"Servant trial: no route to the door at the stairs' top ({_exitDoorAt.x:0.0}, {_exitDoorAt.y:0.0}, {_exitDoorAt.z:0.0}); "
                              + "the jury fight ends after the last wave instead.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant trial: the door's route check failed ({ex.GetType().Name}): {ex.Message}; the jury fight ends after the last wave instead.");
            }
            return false;
        }

        private static void Bladed(out EquipmentElement blade, out EquipmentElement shield)
        {
            blade = shield = default(EquipmentElement);
            try
            {
                Equipment eq = MBObjectManager.Instance.GetObject<CharacterObject>(JurorBladeFrom)?.FirstBattleEquipment;
                if (eq == null) return;
                for (EquipmentIndex i = EquipmentIndex.WeaponItemBeginSlot; i < EquipmentIndex.NumAllWeaponSlots; i++)
                {
                    EquipmentElement e = eq[i];
                    if (e.IsEmpty || e.Item?.PrimaryWeapon == null) continue;
                    if (blade.IsEmpty && e.Item.PrimaryWeapon.IsMeleeWeapon && !e.Item.PrimaryWeapon.IsShield) blade = e;
                    else if (shield.IsEmpty && e.Item.PrimaryWeapon.IsShield) shield = e;
                }
            }
            catch
            {

            }
        }

        private Agent SpawnFoe(CharacterObject who, Equipment eq, Vec3 at, Vec2 face, Formation formation)
        {
            var data = new AgentBuildData(new SimpleAgentOrigin(who))
                .Team(_jurySide)
                .Formation(formation)
                .InitialPosition(at + new Vec3(0f, 0f, 0.3f))
                .InitialDirection(face)
                .NoHorses(true)
                .Controller(AgentControllerType.AI);
            if (eq != null) data.Equipment(eq);
            else data.CivilianEquipment(false);
            Agent a = Mission.SpawnAgent(data);
            if (a == null) return null;
            a.FadeIn();
            try
            {
                a.SetWatchState(Agent.WatchState.Alarmed);
                a.SetAutomaticTargetSelection(false);
                if (Agent.Main != null && Agent.Main.IsActive()) a.SetTargetAgent(Agent.Main);
            }
            catch { }
            return a;
        }

        private static readonly Vec3[] WaveGroupA = { new Vec3(153.6f, 39.3f, -6.2f), new Vec3(154.2f, 39.3f, -6.2f), new Vec3(154.2f, 38.1f, -6.2f), new Vec3(153.6f, 35.1f, -6.2f), new Vec3(154.2f, 34.5f, -6.2f), new Vec3(154.2f, 35.7f, -6.2f) };
        private static readonly Vec3[] WaveGroupB = { new Vec3(133.8f, 38.0f, -6.2f), new Vec3(134.6f, 38.8f, -6.2f), new Vec3(135.4f, 39.6f, -6.2f), new Vec3(134.6f, 33.2f, -6.2f), new Vec3(135.4f, 32.4f, -6.2f), new Vec3(136.2f, 33.2f, -6.2f) };
        private static readonly Vec3[] WaveGroupC = { new Vec3(120f, 40f, -6.2f), new Vec3(121f, 41f, -6.2f), new Vec3(122f, 39f, -6.2f), new Vec3(120f, 34f, -6.2f), new Vec3(121f, 35f, -6.2f), new Vec3(122f, 36f, -6.2f) };
        private const float WaveSplitA = 124f, WaveSplitB = 112f;

        private Vec3[] WaveSpotsBehind(out string where)
        {
            float x = Agent.Main != null && Agent.Main.IsActive() ? Agent.Main.Position.x : 150f;
            Vec3[] group = x > WaveSplitA ? WaveGroupA : x > WaveSplitB ? WaveGroupB : WaveGroupC;
            where = x > WaveSplitA ? "the portal ring behind Mort" : x > WaveSplitB ? "the pool room's west end" : "the middle chamber";

            var spots = new List<Vec3>();
            foreach (Vec3 p in group)
            {
                Vec3 g = new WorldPosition(Mission.Scene, UIntPtr.Zero, p + new Vec3(0f, 0f, 1.5f), false).GetGroundVec3();
                Vec3 at = g.IsValid && Math.Abs(g.z - p.z) < 4f ? g : p;
                PathFaceRecord face = PathFaceRecord.NullFaceRecord;
                try { Mission.Scene.GetNavMeshFaceIndex(ref face, at, true); } catch { }
                if (face.IsValid()) spots.Add(at);
            }
            if (spots.Count >= 3) return spots.ToArray();
            where = "the ritual room's door (no ground behind you)";
            return _doorSpawns;
        }

        private void SendWave()
        {
            _wavesSent++;
            Formation wave = _jurySide.GetFormation(_wavesSent == 1 ? FormationClass.Ranged : FormationClass.Cavalry);
            int n = 0;
            Vec3[] spots = WaveSpotsBehind(out string where);
            bool doors = spots == _doorSpawns;
            wave.BeginSpawn(spots.Length, false);
            for (int i = 0; i < spots.Length; i++)
            {
                CharacterObject who = MBObjectManager.Instance.GetObject<CharacterObject>(WaveTroops[i % WaveTroops.Length]);
                if (who == null) continue;

                Vec2 face = doors ? _doorFaces[i] : new Vec2(-1f, 0f);
                Agent a = SpawnFoe(who, null, spots[i] + new Vec3(0f, 0f, 0.3f), face, wave);
                if (a == null) continue;
                _risen.Add(a);
                n++;
            }
            wave.EndSpawn();
            try { wave.SetMovementOrder(MovementOrder.MovementOrderCharge); } catch { }
            SotorLog.Info($"Servant trial: wave {_wavesSent} of {Waves}: {n} skeleton(s) rise behind you, at {where}.");
        }

        private const int RibbonMs = 4500;

        private static void Ribbon(string id, Agent who)
        {
            try
            {
                TaleWorlds.Localization.TextObject line = SotorText.GetObject(id);
                MBInformationManager.AddQuickInformation(line, RibbonMs, who?.Character, null, "");

                CampaignBehaviors.SotorVoiceActingCompat.Speak(null, who?.Character as CharacterObject, line.ToString());
            }
            catch (Exception ex) { SotorLog.Warn($"Servant trial: the line {id} could not be shown or spoken ({ex.GetType().Name}): {ex.Message}"); }
        }

        private void TickJury(float dt)
        {
            if (_jury == Duel.On)
            {
                _juryTime += dt;
                if (!_saidStefano && _juryTime >= StefanoAt)
                {
                    _saidStefano = true;
                    Ribbon("sotor_servant_court_stefano", SotorServantSanctum.ServantAgent);
                }
                if (!_saidRecess && _juryTime >= RecessAt)
                {
                    _saidRecess = true;
                    Gavel();
                    Ribbon("sotor_servant_court_recess", SotorServantSanctum.LichAgent);
                }

                int alive = _risen.Count(a => a != null && a.IsActive() && a.Health > 0f);
                bool pastCourt = Agent.Main != null && Agent.Main.IsActive() && Agent.Main.Position.x < WaveSplitA;
                if (_wavesSent < Waves && (_wavesSent == 0 ? _juryTime >= FirstWaveAt : _juryTime >= FirstWaveAt + NextWaveAt * _wavesSent || alive <= 4 || pastCourt))
                    SendWave();
                TickEscapeCues();

                _targetCheck += dt;
                if (_targetCheck >= 1f)
                {
                    _targetCheck = 0f;
                    Agent main = Agent.Main;
                    if (main != null && main.IsActive())
                    {
                        foreach (Agent a in _risen.Concat(_guardsAwake))
                            if (a != null && a.IsActive() && a.GetTargetAgent() != main)
                                try { a.SetTargetAgent(main); } catch { }
                    }
                }
                Agent you = Agent.Main;
                if (you != null && you.IsActive())
                {

                    TickGuards(you);
                }

                if (_doorUnreachable && _wavesSent >= Waves && alive == 0 && _juryTime > FirstWaveAt + 1f) JuryOver(true);

                else if (!_stragglersCrumbled && _wavesSent >= Waves && alive > 0 && alive <= StragglersAtMost && _juryTime > FirstWaveAt + NextWaveAt * Waves + StragglerWait)
                {
                    _stragglersCrumbled = true;
                    foreach (Agent a in _risen) try { if (a != null && a.IsActive()) a.FadeOut(false, false); } catch { }
                    SotorLog.Info($"Servant trial: {alive} skeleton(s) never reached the court; they crumble.");
                    if (_doorUnreachable) JuryOver(true);
                }
                return;
            }
            _juryEndTimer += dt;

            if (_juryEndTimer < (_juryWon && !_doorUnreachable ? 0f : JuryEndBeat)) return;
            _jury = Duel.None;
            if (_juryWon)
            {
                SotorLog.Info($"Servant trial: {(_doorUnreachable ? "the jury is beaten" : "out through the door")}; the straight cut to the chase.");
                SotorServantChase.CutFromSanctum();
            }
            else JuryLost();
        }

        private void JuryOver(bool won)
        {
            if (_jury != Duel.On) return;
            _jury = Duel.Over;
            _juryWon = won;
            _juryEndTimer = 0f;
            if (_juryDoor != null) { _juryDoor.Open = false; _juryDoor.OnLeave = null; }
            if (_juryDoorMiddle != null) { _juryDoorMiddle.Open = false; _juryDoorMiddle.OnLeave = null; }
            Agent main = Agent.Main;
            if (main != null && main.IsActive())
            {
                main.SetMortalityState(Agent.MortalityState.Immortal);
                if (!won) Pose(main, "act_death_fall_back_heavy");
            }
            try { _jurySide?.GetFormation(FormationClass.Infantry)?.SetMovementOrder(MovementOrder.MovementOrderStop); } catch { }
            SotorLog.Info($"Servant trial: the jury fight is over; the player {(won ? "WON" : "LOST (knocked down)")}.");
        }

        private bool _deadFellHere;

        private void JuryLost()
        {
            FadeThrough(() =>
            {
                Agent servant = SotorServantSanctum.ServantAgent;
                if (servant != null && servant.IsActive())
                {
                    LostToTheJury(servant);
                    return;
                }
                Peace();

                TrialDone();
                foreach (Agent a in _risen.Concat(_guards)) try { if (a != null && a.IsActive()) a.FadeOut(true, false); } catch { }
                _risen.Clear();
                _guards.Clear();
                _guardsAwake.Clear();
                SotorMythicBaseMission.HideCourtBenches();
                SotorServantSanctum.Current?.Hold(false);

                _adjourned = true;
                ResetRoom();
                Agent main = Agent.Main;
                if (main != null && main.IsActive()) main.TeleportToPosition(SotorMythicBaseMission.PoolCentre + new Vec3(0f, 0f, 0.3f));
                SotorLog.Info("Servant trial: you wake in the pool of blood; she got away (\"She went that way\" on the Sanctum's menu).");
            }, () => Pose(Agent.Main, "act_stand_up_floor_1"));
        }

        private void LostToTheJury(Agent servant)
        {

            int fell = 0;
            foreach (Agent a in Mission.Agents.ToList())
            {
                if (a == null || !a.IsActive() || a.Team == null || a.Team != _jurySide || a == _flame) continue;
                try
                {
                    a.SetMortalityState(Agent.MortalityState.Mortal);
                    var blow = new Blow(a.Index) { DamageType = DamageTypes.Blunt, BaseMagnitude = 10000f, GlobalPosition = a.Position, DamagedPercentage = 1f };
                    a.Die(blow, Agent.KillInfo.Invalid);
                    fell++;
                }
                catch (Exception ex) { SotorLog.Warn($"Servant trial: one of her dead could not fall ({ex.GetType().Name}): {ex.Message}"); }
            }
            _risen.Clear();
            _guards.Clear();
            _guardsAwake.Clear();

            foreach (WalkPlan w in _walks.Where(w => w.Agent == _flame)) w.Runner?.Stop();
            _walks.RemoveAll(w => w.Agent == _flame);
            _flameRunning = false;
            try { if (_flame != null && _flame.IsActive()) _flame.FadeOut(true, false); } catch { }
            _flame = null;
            Peace();

            int gone = 0;
            Agent lich = SotorServantSanctum.LichAgent, caliban = SotorCalibanSanctum.CalibanAgent;
            foreach (Agent a in Mission.Agents.ToList())
            {
                if (a == null || !a.IsActive() || !a.IsHuman || a == Agent.Main || a == servant || a == lich || a == caliban) continue;
                if (a.Team != Mission.PlayerTeam || !SOTOR.AbilitySystem.SkeletonVoice.IsSkeleton(a)) continue;
                try { a.FadeOut(true, true); gone++; } catch { }
            }
            SotorServantChase.GotAway("she got away after the jury fight");
            Agent main = Agent.Main;
            if (main != null && main.IsActive()) main.TeleportToPosition(SotorMythicBaseMission.PoolCentre + new Vec3(0f, 0f, 0.3f));
            _deadFellHere = true;
            SetUpEscape(servant);
            SotorLog.Info($"Servant trial: you fell to the jury; {fell} of her dead fall where they stood, {gone} of your summons go, she is gone; "
                          + "you wake in the pool with the court still set, and his duel (the lost chase's scene).");
        }

        private bool _sentencing, _executionShown;
        private int _bindChoice;

        private bool _escape;
        private static readonly Vec2 PoolToProsecution = new Vec2(0.978f, -0.206f);

        internal bool StartEscape()
        {
            if (Running) return true;
            Agent servant = SotorServantSanctum.ServantAgent;
            if (servant == null)
            {
                SotorLog.Warn("Servant trial: no servant in this visit for his duel after the lost chase; it waits for the next walk in.");
                return false;
            }
            Running = true;
            SetUpEscape(servant);
            return true;
        }

        private Vec3 PoolEdge(out Vec2 face)
        {
            Vec3 pool = SotorMythicBaseMission.PoolCentre;
            Vec3 at = new Vec3(pool.x + PoolToProsecution.x * PoolOuterOut, pool.y + PoolToProsecution.y * PoolOuterOut, DefenseAt.z);
            try
            {
                float z = Mission.Scene.GetGroundHeightAtPosition(new Vec3(at.x, at.y, DefenseAt.z + 1f));
                if (!float.IsNaN(z) && Math.Abs(z - DefenseAt.z) < 1.5f) at.z = z;
            }
            catch { }
            face = new Vec2(-PoolToProsecution.x, -PoolToProsecution.y);
            return at;
        }

        private void SetUpEscape(Agent servant)
        {
            _escape = true;

            SotorServantTrial.Reset();
            SotorServantTrial.HoldsTheRoom = true;
            SotorServantSanctum.Current?.Hold(true);
            SotorCaliban.CancelThreeWay("his duel after the lost chase");
            if (Hero.MainHero != null) Hero.MainHero.HitPoints = Hero.MainHero.MaxHitPoints;
            Vec3 at = PoolEdge(out Vec2 face);
            try { if (servant.CurrentlyUsedGameObject != null) servant.StopUsingGameObject(true); } catch { }
            try { SetCourt(inPlace: true); }
            catch (Exception ex) { SotorLog.Warn($"Servant trial: the court could not be set for his duel ({ex.GetType().Name}): {ex.Message}"); }
            Stand(servant, at + new Vec3(0f, 0f, 0.3f), face);
            Due(SotorServantTrial.Talk.Escaped, 5f);
            SotorLog.Info($"Servant trial: she got away; he waits at the pool's edge ({at.x:0.0}, {at.y:0.0}) and his talk opens once you are up.");
        }

        internal bool StartSentencing(Hero flame)
        {
            if (Running) return true;
            Agent servant = SotorServantSanctum.ServantAgent, lich = SotorServantSanctum.LichAgent;
            if (servant == null || lich == null)
            {
                SotorLog.Warn($"Servant trial: {(servant == null ? "no servant" : "no Ancient Lich")} in this visit; the sentencing waits for the next walk in.");
                return false;
            }
            _flameHero = flame;
            Running = true;
            _sentencing = true;
            _fewerJurors = true;
            SotorServantTrial.Reset();
            SotorServantTrial.Verdict = 2;
            SotorServantTrial.HoldsTheRoom = true;
            SotorServantSanctum.Current?.Hold(true);
            SotorCaliban.CancelThreeWay("the sentencing");
            bool resumed = SotorServantTrial.Chase == SotorServantTrial.HerDone || flame == null || !flame.IsAlive;

            Fade(true, 0.05f);
            _inBlack = () =>
            {
                PlaceForWake();
                SetCourt();
            };
            _afterFade = () => Due(resumed ? SotorServantTrial.Talk.After : SotorServantTrial.Talk.Back, 0.6f);
            _fade = 2;
            _fadeTimer = FadeOutTime + 0.1f;
            SotorLog.Info($"Servant trial: the flashback; the court is back in session ({(resumed ? "resumed after her execution" : "at sentencing")}).");
            return true;
        }

        internal static void NameHim()
        {
            SotorServant.Set(SotorServant.KNamed, 2);
            Hero hero = SotorServant.Find();
            if (hero != null) SotorServant.ApplyName(hero);
        }

        internal static bool StandJury()
        {
            var c = Current;
            if (c == null) return true;
            foreach (Agent j in c._jurors)
                try { if (j != null && j.IsActive() && j.CurrentlyUsedGameObject != null) j.StopUsingGameObject(true); } catch { }
            return true;
        }

        private void ShowHerExecution()
        {

            SotorCourtMusic.Stop("her sentence carried out");
            Hero her = _flameHero;
            if (her == null || !her.IsAlive)
            {
                Due(SotorServantTrial.Talk.After, 0.5f);
                return;
            }

            Hero him = SotorServant.Find();
            if (him != null && him.IsAlive)
            {
                try
                {
                    _executionShown = true;
#if BL13 || BL14
                    var native = HeroExecutionSceneNotificationData.CreateForInformingPlayer(him, her);
#else
                    var native = HeroExecutionSceneNotificationData.CreateForInformingPlayer(him, her, CampaignTime.Now);
#endif
                    MBInformationManager.ShowSceneNotification(new SotorSpouseExecutionScene(native, null, _ =>
                    {
                        _executionShown = false;
                        FadeThrough(KillHer, () => Due(SotorServantTrial.Talk.After, 0.6f));
                    }, spareShown: false));
                    SotorLog.Info("Servant trial: native's execution scene, the servant carrying out her sentence.");
                    return;
                }
                catch (Exception ex)
                {
                    _executionShown = false;
                    SotorLog.Warn($"Servant trial: her execution scene failed ({ex.GetType().Name}): {ex.Message}; the dark alone.");
                }
            }
            FadeThrough(KillHer, () => Due(SotorServantTrial.Talk.After, 0.6f));
            SotorLog.Info("Servant trial: to black; the servant carries out her sentence with his favorite knife.");
        }

        private void KillHer()
        {
            if (SotorServantFlame.Executed("the court's sentence")) SotorServantTrial.SetChase(SotorServantTrial.HerDone);
            try { if (_flame != null && _flame.IsActive()) _flame.FadeOut(true, false); } catch { }
            _flame = null;
        }

        private void ShowBindChoice()
        {
            Hero hero = SotorServant.Find();
            if (hero == null || !hero.IsAlive || !SotorServantInterlude.Open)
            {
                SotorLog.Warn("Servant trial: nobody to bind (no servant, or the interlude is over).");
                TrialDone();
                return;
            }
            try
            {

                bool opened = SotorCourtRecordPopup.Open(hero.Name?.ToString() ?? "", SotorText.Rendered("sotor_servant_choice_text"),
                    new List<(string, string)>
                    {
                        (SotorText.Rendered("sotor_servant_opt_bind"), SotorText.Rendered("sotor_servant_opt_bind_note")),
                        (SotorText.Rendered("sotor_servant_opt_altar"), SotorText.Rendered("sotor_servant_opt_altar_note")),
                    },
                    null, SotorText.Rendered("sotor_str_accept"), null, SotorText.Rendered("sotor_servant_choice_hint"),
                    k =>
                    {
                        _bindChoice = k == 1 ? 2 : 1;
                        SotorNextFrame.Run(ShowHisExecution);
                    },
                    () => _step = Step.BindChoice);
                if (opened)
                {
                    SotorLog.Info("Servant trial: bind his soul to his gem or give it to the altar (the court record's popup).");
                    return;
                }
                var elements = new List<InquiryElement>
                {
                    new InquiryElement(1, SotorText.Rendered("sotor_servant_opt_bind"), null, true, SotorText.Rendered("sotor_servant_opt_bind_note")),
                    new InquiryElement(2, SotorText.Rendered("sotor_servant_opt_altar"), null, true, SotorText.Rendered("sotor_servant_opt_altar_note")),
                };
                MBInformationManager.ShowMultiSelectionInquiry(new MultiSelectionInquiryData(
                    hero.Name?.ToString() ?? "", "", elements, false, 1, 1, SotorText.Rendered("sotor_str_accept"), "",
                    picked =>
                    {
                        _bindChoice = picked != null && picked.Count > 0 && picked[0]?.Identifier is int k ? k : 1;
                        SotorNextFrame.Run(ShowHisExecution);
                    },
                    _ => { }));
                SotorLog.Info("Servant trial: bind his soul to his gem (the one choice).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant trial: the choice could not be shown ({ex.GetType().Name}): {ex.Message}; bound by default.");
                _bindChoice = 1;
                ShowHisExecution();
            }
        }

        private void ShowHisExecution()
        {
            Hero him = SotorServant.Find();
            if (him == null || !him.IsAlive)
            {
                TrialDone();
                return;
            }
            try
            {
                _executionShown = true;
                var native = HeroExecutionSceneNotificationData.CreateForPlayerExecutingHero(him, null);

                MBInformationManager.ShowSceneNotification(new SotorSpouseExecutionScene(native, null, executed =>
                {
                    _executionShown = false;
                    if (!executed)
                    {
                        SotorLog.Info("Servant trial: his execution backed out of; the choice again.");
                        if (_judging) SotorNextFrame.Run(() => ShowChoice(true));
                        else _step = Step.BindChoice;
                        return;
                    }
                    if (_bindChoice == ChoiceAltar)
                        FadeThrough(_judging ? (Action)(() => SoulToAltar("the Sanctum, after the trial")) : ToTheAltar, () =>
                        {
                            if (SotorServantInterlude.Ending == SotorServantInterlude.EndAltar) Due(SotorServantTrial.Talk.Altar, 0.4f);
                            TrialDone();
                        });
                    else if (_bindChoice == ChoiceSkeleton) RaiseSkeleton();
                    else FadeThrough(RiseInPool, () =>
                    {

                        if (SotorServantInterlude.Ending != SotorServantInterlude.EndRisen) return;

                        Due(SotorServantTrial.Talk.AllRise, 0.6f);
                    });
                }, spareShown: false)
                {
                    Title = SotorText.GetObject("sotor_servant_execution_title"),
                    Affirmative = SotorText.GetObject("sotor_myth_lich_execution_rise"),
                });
                SotorLog.Info($"Servant trial: his execution scene ({(_bindChoice == ChoiceAltar ? "the altar" : _bindChoice == ChoiceSkeleton ? "a skeleton" : "his gem")}), one button: Rise.");
            }
            catch (Exception ex)
            {
                _executionShown = false;

                if (_judging)
                {
                    SotorLog.Warn($"Servant trial: his execution scene failed ({ex.GetType().Name}): {ex.Message}; on without it.");
                    if (_bindChoice == ChoiceSkeleton) RaiseSkeleton();
                    else FadeThrough(() => SoulToAltar("the Sanctum, after the trial"), () =>
                    {
                        if (SotorServantInterlude.Ending == SotorServantInterlude.EndAltar) Due(SotorServantTrial.Talk.Altar, 0.4f);
                        TrialDone();
                    });
                    return;
                }
                SotorLog.Warn($"Servant trial: his execution scene failed ({ex.GetType().Name}): {ex.Message}; the choice again.");
                _step = Step.BindChoice;
            }
        }

        private void ToTheAltar() => SoulToAltar("the court's sentence");

        private static void SoulToAltar(string why)
        {
            Agent body = SotorServantSanctum.ServantAgent;
            Vec3 at = body != null && body.IsActive() ? body.Position : SotorMythicBaseMission.PoolCentre;
            Vec2 face = body != null && body.IsActive() ? body.LookDirection.AsVec2 : Vec2.Forward;
            if (!SotorServantInterlude.EndToTheAltar(why)) return;
            try { if (body != null && body.IsActive()) body.FadeOut(true, false); } catch { }
            SotorServantSanctum.Current?.RaiseWraith(at, face);
        }

        internal static void WraithToBroom() => SotorServantSanctum.Current?.WraithToBroom();

        public const string RobeId = "sotor_sycorax_moon_robe";

        internal static void GiveRobe()
        {
            try
            {
                if (SotorServant.Get(KRobeGiven) > 0) return;
                ItemObject robe = MBObjectManager.Instance.GetObject<ItemObject>(RobeId);
                if (robe == null)
                {
                    SotorLog.Warn($"Servant trial: no {RobeId} item; her reward is lost.");
                    return;
                }
                TaleWorlds.CampaignSystem.Party.PartyBase.MainParty?.ItemRoster.AddToCounts(robe, 1);
                SotorServant.Set(KRobeGiven, 1);

                SotorServantCompanion.SayReceived(robe);
                SotorLog.Info($"Servant trial: her reward, {robe.Name}, is in your packs.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant trial: her reward could not be given ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private const string KRobeGiven = "srv_trial_robe";

        private void RiseInPool()
        {
            Agent old = SotorServantSanctum.ServantAgent;
            if (!SotorServantInterlude.EndRisenLich("the court's sentence", gemNow: false))
            {
                SotorLog.Warn("Servant trial: he could not be raised; he goes back to his broom and the rite stays owed (the next walk in).");
                try { old?.DisableScriptedMovement(); } catch { }
                Unshut(old);
                SotorServantSanctum.Current?.Hold(false);
                TrialDone();
                return;
            }
            try { if (old != null && old.IsActive()) old.FadeOut(true, false); } catch { }
            Hero hero = SotorServant.Find();
            Vec3 at = SotorMythicBaseMission.PoolCentre;
            Vec2 toCourt = DefenseAt.AsVec2 - at.AsVec2;
            Vec2 face = toCourt.LengthSquared > 0.01f ? toCourt.Normalized() : Vec2.Forward;
            try
            {
                var build = new AgentBuildData(new SimpleAgentOrigin(hero.CharacterObject))
                    .Team(Mission.PlayerTeam)
                    .InitialPosition(at + new Vec3(0f, 0f, 0.3f))
                    .InitialDirection(face)
                    .NoHorses(true)
                    .CivilianEquipment(true)
                    .Controller(AgentControllerType.AI);
                try
                {
                    Monster monster = TaleWorlds.Core.FaceGen.GetMonsterWithSuffix(hero.CharacterObject.Race, "_settlement");
                    if (monster != null) build.Monster(monster);
                }
                catch { }
                Agent risen = Mission.SpawnAgent(build);
                if (risen != null)
                {
                    risen.FadeIn();
                    SotorServantSanctum.Current?.Replace(risen);
                    Stand(risen, at + new Vec3(0f, 0f, 0.3f), face);
                    Shut(risen);
                }
                SotorLog.Info($"Servant trial: he rises in the pool of blood, a lesser lich ({(risen != null ? "his new body placed" : "NO BODY spawned")}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant trial: his new body could not be placed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private const float PoolInnerOut = 2.8f, PoolOuterOut = 5.0f;

        private void WalkOutOfPool()
        {
            Agent him = SotorServantSanctum.ServantAgent;
            if (him == null || !him.IsActive()) return;
            Vec3 pool = SotorMythicBaseMission.PoolCentre;
            Vec2 dir = _prosAt.AsVec2 - pool.AsVec2;
            if (dir.LengthSquared < 0.01f) return;
            dir = dir.Normalized();
            Vec2[] route = { pool.AsVec2 + dir * PoolInnerOut, pool.AsVec2 + dir * PoolOuterOut, _prosAt.AsVec2 };
            Walk(him, route, 0, false, false);
            SotorLog.Info($"Servant trial: he walks out of the pool to the prosecution's spot ({_prosAt.x:0.0}, {_prosAt.y:0.0}).");
        }

        private enum Duel { None, On, Over }

        private Duel _duel;
        private Agent _foe;
        private bool _armDue, _won;
        private float _duelTimer, _orderAt;
        private int _orders;
        private readonly List<(Agent Agent, bool CouldAttack, Team Team, Formation Formation)> _standingBack = new List<(Agent, bool, Team, Formation)>();
        private readonly List<EquipmentIndex> _lent = new List<EquipmentIndex>();
        private Vec3 _foeLast;
        private Vec2 _foeFace;
        private const float DuelEndBeat = 2.2f, OrderEvery = 12f;

        private const int MostOrders = 1;

        private void StartDuel()
        {

            SotorCourtMusic.Stop("the duel");
            Agent main = Agent.Main, old = SotorServantSanctum.ServantAgent;
            Hero hero = SotorServant.Find();
            if (_duel != Duel.None || main == null || !main.IsActive() || old == null || hero?.CharacterObject == null || !hero.IsAlive)
            {
                SotorLog.Warn("Servant trial: no duel (the servant or the player is missing).");
                return;
            }
            SotorServantTrial.HoldsTheRoom = true;

            if (_escape)
            {
                SotorServantTrial.SetEscaped(0);
                main.Health = main.HealthLimit;
                if (Hero.MainHero != null) Hero.MainHero.HitPoints = Hero.MainHero.MaxHitPoints;
            }
            Mission.SetMissionMode(MissionMode.Battle, false);

            Mission.IsFriendlyMission = false;
            Team theirs = Mission.Teams.Attacker ?? Mission.Teams.Add(BattleSideEnum.Attacker, 0xFF2A1A3Au, 0xFF101010u, null, true, false, true);
            try { theirs.SetIsEnemyOf(Mission.PlayerTeam, true); Mission.PlayerTeam.SetIsEnemyOf(theirs, true); } catch { }

            Vec3 at = old.Position;
            Vec2 toPlayer = main.Position.AsVec2 - at.AsVec2;
            Vec2 face = toPlayer.LengthSquared > 0.01f ? toPlayer.Normalized() : Vec2.Forward;
            try { if (old.CurrentlyUsedGameObject != null) old.StopUsingGameObject(true); } catch { }
            try { old.FadeOut(true, false); } catch { }

            Formation formation = theirs.GetFormation(FormationClass.Infantry);
            formation.BeginSpawn(1, false);
            _foe = Mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(hero.CharacterObject))
                .Team(theirs)
                .Formation(formation)
                .InitialPosition(at + new Vec3(0f, 0f, 0.2f))
                .InitialDirection(face)
                .NoHorses(true)
                .CivilianEquipment(false)
                .Controller(AgentControllerType.AI));
            formation.EndSpawn();
            if (_foe == null)
            {
                SotorLog.Warn("Servant trial: his fighting body could not be made; no duel.");
                Mission.SetMissionMode(MissionMode.StartUp, false);
                Mission.IsFriendlyMission = true;
                SotorServantSanctum.Current?.BackToBroom("no duel");
                return;
            }
            SotorServantSanctum.Current?.Replace(_foe);
            _foe.Health = _foe.HealthLimit;
            _foe.SetWatchState(Agent.WatchState.Alarmed);
            formation.SetMovementOrder(MovementOrder.MovementOrderCharge);
            _foe.SetAutomaticTargetSelection(false);
            _foe.SetTargetAgent(main);
            _foe.SetMortalityState(Agent.MortalityState.Mortal);

            main.SetMortalityState(Agent.MortalityState.Mortal);
            StandBack(true);
            LendWeapons(main);
            _armDue = true;
            _won = false;
            _duel = Duel.On;
            _orders = 0;
            _orderAt = Mission.CurrentTime;
            _due = SotorServantTrial.Talk.None;
            SotorServantTrial.Next = SotorServantTrial.Talk.None;
            SotorLog.Info($"Servant trial: the duel in the court (his health {_foe.HealthLimit:0}, yours {main.Health:0}/{main.HealthLimit:0}).");
        }

        private void Arm()
        {
            try
            {
                Hero hero = SotorServant.Find();
                float pool = hero != null && hero.GetExtendedInfo() != null ? hero.GetMaxWindsOfMagic() : 0f;

                var extra = new List<string> { SotorNecromanticChampionHelper.AbilityId };
                bool casts = SotorApprenticeCaster.EquipSchool(_foe, SotorLores.LoreOfNecromancy, SpellCastingLevel.Master, extra, pool);
                if (casts) SotorNecromanticChampionHelper.SetPiecesFor(_foe, SotorRogueNecromancer.ChampionPieces);
                if (casts && hero != null && hero.GetExtendedInfo() != null) hero.AddWindsOfMagic(hero.GetMaxWindsOfMagic() - hero.GetWindsOfMagic());
                SotorLog.Info($"Servant trial: he casts Necromancy at Master and his champion at step {SotorRogueNecromancer.ChampionPieces} in the duel "
                              + $"({(casts ? $"{pool:0} Winds" : "NOT armed")}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant trial: his magic failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void StandBack(bool on)
        {
            if (on)
            {
                _standingBack.Clear();
                var court = new HashSet<Agent>(new[] { SotorServantSanctum.LichAgent, SotorCalibanSanctum.CalibanAgent,
                    SotorServantSanctum.ServantAgent, _flame, _aunt }.Where(x => x != null));
                foreach (Agent a in Mission.Agents)
                {
                    if (a == null || !a.IsActive() || !a.IsHuman || a == Agent.Main || a == _foe) continue;
                    if (a.Team != null && a.Team != Mission.PlayerTeam) continue;
                    try
                    {
                        bool could = a.GetAgentFlags().HasAnyFlag(AgentFlag.CanAttack);
                        Team team = a.Team;
                        Formation formation = a.Formation;
                        a.SetMortalityState(Agent.MortalityState.Invulnerable);
                        if (could) a.SetAgentFlags(a.GetAgentFlags() & ~AgentFlag.CanAttack);
                        bool offTeam = court.Contains(a) && team != null;
                        if (offTeam)
                        {
                            try { a.Formation = null; } catch { }
                            SOTOR.AbilitySystem.SotorAgentSide.Remember(a, team);
                            try { a.SetTeam(null, false); } catch (Exception ex) { offTeam = false; SotorLog.Warn($"Servant trial: {a.Name} could not be taken off the teams ({ex.GetType().Name}): {ex.Message}"); }
                        }
                        _standingBack.Add((a, could, offTeam ? team : null, offTeam ? formation : null));
                    }
                    catch { }
                }
                SotorLog.Info($"Servant trial: {_standingBack.Count} stand back, {_standingBack.Count(e => e.Team != null)} of the court's people off every team for the fight.");
                return;
            }
            foreach (var (a, could, team, formation) in _standingBack)
            {
                if (a == null || !a.IsActive()) continue;
                try
                {
                    if (team != null)
                    {
                        try { a.SetTeam(team, true); } catch (Exception ex) { SotorLog.Warn($"Servant trial: {a.Name} could not go back on his team ({ex.GetType().Name}): {ex.Message}"); }
                        try { if (formation != null && formation.Team == team) a.Formation = formation; } catch { }
                    }
                    if (could) a.SetAgentFlags(a.GetAgentFlags() | AgentFlag.CanAttack);
                    a.SetWatchState(Agent.WatchState.Patrolling);
                }
                catch { }
            }
            _standingBack.Clear();
        }

        private void LendWeapons(Agent main)
        {
            _lent.Clear();
            Equipment battle = Hero.MainHero?.BattleEquipment;
            if (battle == null) return;
            for (EquipmentIndex s = EquipmentIndex.WeaponItemBeginSlot; s < EquipmentIndex.NumAllWeaponSlots; s++)
                if (!main.Equipment[s].IsEmpty) return;
            for (EquipmentIndex s = EquipmentIndex.WeaponItemBeginSlot; s < EquipmentIndex.NumAllWeaponSlots; s++)
            {
                EquipmentElement e = battle[s];
                if (e.IsEmpty || e.Item == null) continue;
                var weapon = new MissionWeapon(e.Item, e.ItemModifier, Hero.MainHero.ClanBanner);
                main.EquipWeaponWithNewEntity(s, ref weapon);
                _lent.Add(s);
            }
        }

        public override void OnAgentHit(Agent affectedAgent, Agent affectorAgent, in MissionWeapon affectorWeapon, in Blow blow, in AttackCollisionData attackCollisionData)
        {
            base.OnAgentHit(affectedAgent, affectorAgent, affectorWeapon, blow, attackCollisionData);

            if (_jury == Duel.On && affectedAgent != null && affectedAgent == Agent.Main && affectedAgent.Health < 1.5f)
            {
                if (affectedAgent.Health < 1f) affectedAgent.Health = 1f;
                JuryOver(false);
                return;
            }

            if (_duel != Duel.On && affectedAgent != null && affectedAgent == SotorServantSanctum.ServantAgent && affectedAgent.Health < affectedAgent.HealthLimit)
            {
                affectedAgent.Health = affectedAgent.HealthLimit;
                return;
            }
            if (_duel != Duel.On || affectedAgent == null) return;
            if (affectedAgent == _foe && affectedAgent.Health < 1f)
            {

                affectedAgent.Health = 1f;
                EndTheFight(true);
            }
            else if (affectedAgent == Agent.Main && affectedAgent.Health < 1.5f)
            {
                if (affectedAgent.Health < 1f) affectedAgent.Health = 1f;
                EndTheFight(false);
            }
        }

        public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
        {
            base.OnAgentRemoved(affectedAgent, affectorAgent, agentState, blow);

            if (Running && affectedAgent != null && affectedAgent != Agent.Main && affectedAgent.IsHuman
                && (agentState == AgentState.Killed || agentState == AgentState.Unconscious) && !_corpses.Contains(affectedAgent))
                _corpses.Add(affectedAgent);
            if (_duel != Duel.On || affectedAgent == null) return;
            if (affectedAgent == _foe) EndTheFight(true);
        }

        private bool _clearSummonsDue;

        internal static bool HoldsCasting(Agent a)
        {
            var c = Current;
            if (c == null || a == null) return false;

            if (c._flameRunning && a == c._flame) return true;
            return c._foe == a && c._duel != Duel.On;
        }

        private void ClearHisSummons()
        {
            _clearSummonsDue = false;
            if (_foe == null) return;
            int gone = 0;
            foreach (Agent a in Mission.Agents.ToList())
            {
                if (a == null || a == _foe || !a.IsActive() || SOTOR.AbilitySystem.TriggeredScripts.SummonHelper.RootSummonerOf(a) != _foe) continue;
                try { a.FadeOut(true, false); gone++; } catch { }
            }
            SotorLog.Info($"Servant trial: his raised dead are taken off the field ({gone}); he casts nothing more.");
        }

        private void EndTheFight(bool won)
        {
            if (_duel != Duel.On) return;
            _duel = Duel.Over;
            _won = won;
            _duelTimer = 0f;
            _clearSummonsDue = true;
            Agent loser = won ? _foe : Agent.Main;
            if (_foe != null && _foe.IsActive())
            {
                _foeLast = _foe.Position;
                _foeFace = _foe.LookDirection.AsVec2.LengthSquared > 0.01f ? _foe.LookDirection.AsVec2.Normalized() : Vec2.Forward;
            }
            foreach (Agent a in new[] { Agent.Main, _foe })
                if (a != null && a.IsActive()) a.SetMortalityState(Agent.MortalityState.Immortal);
            if (loser != null && loser.IsActive()) Pose(loser, "act_death_fall_back_heavy");
            try { _foe?.Formation?.SetMovementOrder(MovementOrder.MovementOrderStop); } catch { }
            SotorLog.Info($"Servant trial: the duel is over; the player {(won ? "WON (he is knocked out)" : "LOST (knocked down)")}.");
        }

        private void TickDuel(float dt)
        {
            if (_duel == Duel.On)
            {
                if (_armDue && _foe != null && _foe.IsActive())
                {
                    _armDue = false;
                    Arm();
                }
                if (_foe != null && _foe.IsActive() && Agent.Main != null && Agent.Main.IsActive() && _foe.GetTargetAgent() != Agent.Main)
                    _foe.SetTargetAgent(Agent.Main);

                if (_orders < MostOrders && Mission.CurrentTime >= _orderAt)
                {
                    _orders++;
                    _orderAt = Mission.CurrentTime + OrderEvery;
                    Order();
                }
                return;
            }
            if (_clearSummonsDue) ClearHisSummons();
            _duelTimer += dt;
            if (_duelTimer < DuelEndBeat) return;
            _duel = Duel.None;
            if (_won) AfterWin();
            else AfterLoss();
        }

        private void Order()
        {
            try
            {
                Gavel();
                Ribbon("sotor_servant_court_duel_m", SotorServantSanctum.LichAgent);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant trial: Mort's order failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static void Gavel() => SotorSound.Play2D("sotor_gavel", "sotor_gavel.ogg", "SOTOR_Mythic");

        private void Peace()
        {
            StandBack(false);
            foreach (Agent a in Mission.Agents.ToList())
            {
                if (a == null || !a.IsActive() || a == _foe || a.Team == null || a.Team == Mission.PlayerTeam) continue;
                try { a.FadeOut(true, false); } catch { }
            }
            try
            {
                Team theirs = Mission.Teams.Attacker;
                if (theirs != null)
                {
                    theirs.SetIsEnemyOf(Mission.PlayerTeam, false);
                    Mission.PlayerTeam.SetIsEnemyOf(theirs, false);
                }
            }
            catch { }
            Agent main = Agent.Main;
            if (main != null && main.IsActive())
            {
                main.Health = main.HealthLimit;
                main.SetMortalityState(Agent.MortalityState.Mortal);
                foreach (EquipmentIndex s in _lent)
                    try { main.RemoveEquippedWeapon(s); } catch { }
                try { main.SetWatchState(Agent.WatchState.Patrolling); } catch { }
            }
            _lent.Clear();
            try { if (Hero.MainHero != null) Hero.MainHero.HitPoints = Hero.MainHero.MaxHitPoints; } catch { }
            Mission.SetMissionMode(MissionMode.StartUp, false);
            Mission.IsFriendlyMission = true;
            SotorServantTrial.HoldsTheRoom = Running && !_over;
        }

        private void AfterWin()
        {
            Peace();
            ShowChoice(true);
        }

        private void ShowChoice(bool cancellable)
        {
            Hero hero = SotorServant.Find();
            if (hero == null || !hero.IsAlive || !SotorServantTrial.DuelOwed)
            {
                SotorLog.Warn("Servant trial: nothing to judge (no servant, or the interlude is over).");
                return;
            }

            try
            {
                var pieces = new List<(string, string)>
                {
                    (SotorText.Rendered("sotor_servant_opt_raise"), SotorText.Rendered("sotor_servant_opt_raise_note")),
                    (SotorText.Rendered("sotor_servant_opt_altar"), SotorText.Rendered("sotor_servant_opt_altar_note")),
                };

                string back = cancellable ? SotorText.Rendered("sotor_str_cancel") : null;
                bool opened = SotorCourtRecordPopup.Open(hero.Name?.ToString() ?? "", SotorText.Rendered("sotor_servant_choice_text"), pieces, back,
                    SotorText.Rendered("sotor_str_accept"), back, SotorText.Rendered("sotor_servant_choice_hint"),
                    k => SotorNextFrame.Run(() => Judge(k == 1 ? 2 : 1)),
                    () =>
                    {
                        if (cancellable)
                        {
                            SotorLog.Info("Servant trial: the choice cancelled; his goodbye, then he leaves for good.");
                            SotorNextFrame.Run(() => Due(SotorServantTrial.Talk.Gone, 0.4f));
                        }
                        else SotorNextFrame.Run(() => ShowChoice(false));
                    });
                if (opened)
                {
                    SotorLog.Info("Servant trial: raise him or give his soul to the altar (the court record's popup).");
                    return;
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant trial: the choice's popup failed ({ex.GetType().Name}): {ex.Message}; native's list.");
            }
            try
            {
                var elements = new List<InquiryElement>
                {
                    new InquiryElement(1, SotorText.Rendered("sotor_servant_opt_raise"), null, true, SotorText.Rendered("sotor_servant_opt_raise_note")),
                    new InquiryElement(2, SotorText.Rendered("sotor_servant_opt_altar"), null, true, SotorText.Rendered("sotor_servant_opt_altar_note")),
                };
                MBInformationManager.ShowMultiSelectionInquiry(new MultiSelectionInquiryData(
                    hero.Name?.ToString() ?? "", "", elements, cancellable, 1, 1, SotorText.Rendered("sotor_str_accept"),
                    cancellable ? SotorText.Rendered("sotor_str_cancel") : "",
                    picked =>
                    {
                        int choice = picked != null && picked.Count > 0 && picked[0]?.Identifier is int k ? k : 1;
                        SotorNextFrame.Run(() => Judge(choice));
                    },
                    _ =>
                    {

                        SotorLog.Info("Servant trial: the choice cancelled; his goodbye, then he leaves for good.");
                        SotorNextFrame.Run(() => Due(SotorServantTrial.Talk.Gone, 0.4f));
                    }));
                SotorLog.Info("Servant trial: raise him or give his soul to the altar.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant trial: the choice could not be shown ({ex.GetType().Name}): {ex.Message}; it stays owed (his next talk).");
            }
        }

        private const int ChoiceLich = 1, ChoiceAltar = 2, ChoiceSkeleton = 3;
        private bool _judging;

        private void Judge(int choice)
        {
            _bindChoice = choice == 2 ? ChoiceAltar : ChoiceSkeleton;
            _judging = true;
            SotorLog.Info($"Servant trial: the judgment after the duel: {(_bindChoice == ChoiceAltar ? "his soul to the altar" : "raised a skeleton")}; his execution's scene first.");
            ShowHisExecution();
        }

        private void RaiseSkeleton()
        {
            try
            {
                Agent him = SotorServantSanctum.ServantAgent;
                Vec3 at = him != null && him.IsActive() ? him.Position : _foeLast;
                Vec2 face = him != null && him.IsActive() && him.LookDirection.AsVec2.LengthSquared > 0.01f ? him.LookDirection.AsVec2.Normalized() : _foeFace;
                var interlude = Mission.GetMissionBehavior<SotorServantInterludeSanctum>();
                if (interlude == null || !interlude.RaiseAfterTrial(at, face))
                    SotorLog.Warn("Servant trial: he could not be raised here; the choice stays owed (talk to him again).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant trial: raising him failed ({ex.GetType().Name}): {ex.Message}");
            }
            TrialDone();
        }

        private void HeLeaves()
        {
            Agent him = SotorServantSanctum.ServantAgent;
            SotorServantSanctum.Current?.Hold(true);
            bool gone = SotorServantInterlude.EndLeftForGood("the owed choice cancelled");
            if (him == null || !him.IsActive()) return;
            Shut(him);
            try { if (him.CurrentlyUsedGameObject != null) him.StopUsingGameObject(true); } catch { }
            if (!gone)
            {
                Unshut(him);
                SotorServantSanctum.Current?.Hold(false);
                return;
            }

            TrialDone();
            SotorLog.Info("Servant trial: he leaves for good; gone in the court's last fade.");
        }

        private void AfterLoss()
        {
            FadeThrough(() =>
            {
                Peace();
                Agent main = Agent.Main;
                if (main != null && main.IsActive()) main.TeleportToPosition(SotorMythicBaseMission.PoolCentre + new Vec3(0f, 0f, 0.3f));
                Agent him = _foe != null && _foe.IsActive() ? _foe : SotorServantSanctum.ServantAgent;
                if (him != null && him.IsActive())
                {
                    Vec3 at = PoolEdge(out Vec2 face);
                    try { him.SetMortalityState(Agent.MortalityState.Invulnerable); } catch { }
                    Stand(him, at + new Vec3(0f, 0f, 0.3f), face);
                }
                else SotorServantSanctum.Current?.BackToBroom("the duel lost, his fighting body gone");
                SotorLog.Info("Servant trial: you wake in the pool of blood with the court still set; he waits at the pool's edge, gloating, then the choice over him.");
            }, () =>
            {
                Pose(Agent.Main, "act_stand_up_floor_1");

                Due(SotorServantTrial.Talk.Owed, 2.5f);
            });
        }

        private void TrialDone()
        {
            _over = true;

            if (_courtSet && !_resetDone) _resetDue = true;

            SotorServantTrial.HoldsTheRoom = false;
            TakeGavel();
            Unshut(SotorServantSanctum.LichAgent);
            Unshut(SotorCalibanSanctum.CalibanAgent);
        }

        private const string GavelItem = "peasant_hammer_1_t1";
        private Agent _gavelHand;
        private EquipmentIndex _gavelSlot = EquipmentIndex.None, _gavelWasWielded = EquipmentIndex.None;
        private MissionWeapon _gavelSlotWas;
        private bool _gavelCouldAttack;
        private float _gavelCheck;

        private void GiveGavel()
        {
            Agent lich = SotorServantSanctum.LichAgent;
            if (lich == null || !lich.IsActive() || _gavelHand == lich) return;
            if (_gavelHand != null) TakeGavel();
            ItemObject item = MBObjectManager.Instance.GetObject<ItemObject>(GavelItem);
            if (item == null)
            {
                SotorLog.Warn($"Servant trial: no {GavelItem} item; Mort holds no gavel.");
                return;
            }
            try
            {
                EquipmentIndex slot = EquipmentIndex.None;
                for (EquipmentIndex s = EquipmentIndex.WeaponItemBeginSlot; s < EquipmentIndex.NumAllWeaponSlots; s++)
                    if (lich.Equipment[s].IsEmpty)
                    {
                        slot = s;
                        break;
                    }
                if (slot == EquipmentIndex.None) slot = EquipmentIndex.WeaponItemBeginSlot;
                _gavelWasWielded = lich.GetPrimaryWieldedItemIndex();
                _gavelSlotWas = lich.Equipment[slot];
                if (!_gavelSlotWas.IsEmpty) lich.RemoveEquippedWeapon(slot);
                var hammer = new MissionWeapon(item, null, null);
                lich.EquipWeaponWithNewEntity(slot, ref hammer);
                lich.TryToWieldWeaponInSlot(slot, Agent.WeaponWieldActionType.Instant, false);
                _gavelCouldAttack = lich.GetAgentFlags().HasAnyFlag(AgentFlag.CanAttack);
                if (_gavelCouldAttack) lich.SetAgentFlags(lich.GetAgentFlags() & ~AgentFlag.CanAttack);
                _gavelHand = lich;
                _gavelSlot = slot;
                SotorLog.Info($"Servant trial: Mort takes up the gavel ({GavelItem} in slot {slot}, wielded {lich.GetPrimaryWieldedItemIndex() == slot}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant trial: the gavel could not be put in Mort's hand ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void KeepGavel(float dt)
        {
            Agent a = _gavelHand;
            if (a == null) return;
            _gavelCheck += dt;
            if (_gavelCheck < 0.5f) return;
            _gavelCheck = 0f;
            try
            {
                if (!a.IsActive() || a.Equipment[_gavelSlot].IsEmpty || a.GetPrimaryWieldedItemIndex() == _gavelSlot) return;
                a.TryToWieldWeaponInSlot(_gavelSlot, Agent.WeaponWieldActionType.Instant, false);
            }
            catch
            {

            }
        }

        private void TakeGavel()
        {
            Agent a = _gavelHand;
            EquipmentIndex slot = _gavelSlot, was = _gavelWasWielded;
            MissionWeapon slotWas = _gavelSlotWas;
            _gavelHand = null;
            _gavelSlot = _gavelWasWielded = EquipmentIndex.None;
            _gavelSlotWas = default(MissionWeapon);
            if (a == null || !a.IsActive() || slot == EquipmentIndex.None) return;
            try
            {
                a.RemoveEquippedWeapon(slot);
                if (!slotWas.IsEmpty) a.EquipWeaponWithNewEntity(slot, ref slotWas);
                if (was != EquipmentIndex.None && !a.Equipment[was].IsEmpty) a.TryToWieldWeaponInSlot(was, Agent.WeaponWieldActionType.Instant, false);
                if (_gavelCouldAttack)
                {
                    int k = _standingBack.FindIndex(e => e.Agent == a);
                    if (k >= 0) _standingBack[k] = (a, true, _standingBack[k].Team, _standingBack[k].Formation);
                    else a.SetAgentFlags(a.GetAgentFlags() | AgentFlag.CanAttack);
                }
                SotorLog.Info($"Servant trial: Mort puts the gavel down{(was != EquipmentIndex.None ? $" and takes his own weapon again (slot {was})" : "")}.");
                SotorMythicBaseMission.LichBookShown(true);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant trial: the gavel could not be taken back ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private const string KnifeItem = "seax";
        private Agent _knifeHand;
        private EquipmentIndex _knifeSlot = EquipmentIndex.None, _knifeWasWielded = EquipmentIndex.None;
        private bool _knifeCouldAttack;
        private float _knifeCheck;

        private void GiveKnife()
        {
            Agent him = SotorServantSanctum.ServantAgent;
            if (him == null || !him.IsActive() || _knifeHand == him) return;
            if (_knifeHand != null) TakeKnife();
            ItemObject item = MBObjectManager.Instance.GetObject<ItemObject>(KnifeItem);
            if (item == null)
            {
                SotorLog.Warn($"Servant trial: no {KnifeItem} item; he comes back without his knife.");
                return;
            }
            try
            {
                EquipmentIndex slot = EquipmentIndex.None;
                for (EquipmentIndex s = EquipmentIndex.WeaponItemBeginSlot; s < EquipmentIndex.NumAllWeaponSlots; s++)
                    if (him.Equipment[s].IsEmpty)
                    {
                        slot = s;
                        break;
                    }
                if (slot == EquipmentIndex.None)
                {
                    SotorLog.Warn("Servant trial: no free hand slot for his knife; he comes back without it.");
                    return;
                }
                _knifeWasWielded = him.GetPrimaryWieldedItemIndex();
                var knife = new MissionWeapon(item, null, null);
                him.EquipWeaponWithNewEntity(slot, ref knife);
                him.TryToWieldWeaponInSlot(slot, Agent.WeaponWieldActionType.Instant, false);
                _knifeCouldAttack = him.GetAgentFlags().HasAnyFlag(AgentFlag.CanAttack);
                if (_knifeCouldAttack) him.SetAgentFlags(him.GetAgentFlags() & ~AgentFlag.CanAttack);
                _knifeHand = him;
                _knifeSlot = slot;
                SotorLog.Info($"Servant trial: he is back with his favorite knife ({KnifeItem} in slot {slot}, wielded {him.GetPrimaryWieldedItemIndex() == slot}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant trial: his knife could not be put in his hand ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void KeepKnife(float dt)
        {
            Agent a = _knifeHand;
            if (a == null) return;
            _knifeCheck += dt;
            if (_knifeCheck < 0.5f) return;
            _knifeCheck = 0f;
            try
            {
                if (!a.IsActive() || a.Equipment[_knifeSlot].IsEmpty || a.GetPrimaryWieldedItemIndex() == _knifeSlot) return;
                a.TryToWieldWeaponInSlot(_knifeSlot, Agent.WeaponWieldActionType.Instant, false);
            }
            catch
            {

            }
        }

        private void TakeKnife()
        {
            Agent a = _knifeHand;
            EquipmentIndex slot = _knifeSlot, was = _knifeWasWielded;
            _knifeHand = null;
            _knifeSlot = _knifeWasWielded = EquipmentIndex.None;
            if (a == null || !a.IsActive() || slot == EquipmentIndex.None) return;
            try
            {
                a.RemoveEquippedWeapon(slot);
                if (was != EquipmentIndex.None && !a.Equipment[was].IsEmpty) a.TryToWieldWeaponInSlot(was, Agent.WeaponWieldActionType.Instant, false);
                if (_knifeCouldAttack) a.SetAgentFlags(a.GetAgentFlags() | AgentFlag.CanAttack);
                SotorLog.Info("Servant trial: he puts his knife away.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant trial: his knife could not be put away ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private bool _juryRattled;

        internal static bool JuryRattles()
        {
            var c = Current;
            if (c == null || c._juryRattled) return true;
            c._juryRattled = true;
            try
            {
                var seated = c._jurors.Where(j => j != null && j.IsActive()).ToList();
                int n = Math.Min(5, seated.Count);
                for (int k = 0; k < n; k++)
                {
                    Agent j = seated[n == 1 ? 0 : k * (seated.Count - 1) / (n - 1)];
                    SkeletonVoice.QueueRattle(j, k * 0.25f);
                }
                SotorLog.Info($"Servant trial: the jury rattles ({n} of {seated.Count} juror(s), over {Math.Max(0, n - 1) * 0.25f:0.00} s).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant trial: the jury's rattle failed ({ex.GetType().Name}): {ex.Message}");
            }
            return true;
        }

        private const string ChainedAction = "act_prisoner_conversation_idle_1", PreacherAction = "act_preacher";

        private void HoldPoses(float dt, bool talking)
        {
            _poseCheck += dt;
            if (_poseCheck < 0.5f) return;
            _poseCheck = 0f;
            if (_flame != null && _flame.IsActive() && SotorServantTrial.Verdict != 1 && !_flameRunning) Pose(_flame, ChainedAction);

        }

        private static void Pose(Agent agent, string action)
        {
            if (agent == null || !agent.IsActive()) return;
            try
            {
                ActionIndexCache act = ActionIndexCache.Create(action);
                if (agent.GetCurrentAction(0) == act) return;
                agent.SetActionChannel(0, act, true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true);
            }
            catch
            {

            }
        }

        private void Spot(string name, ref Vec3 at, ref Vec2 face)
        {
            GameEntity e = null;
            try { e = Mission.Scene.FindEntityWithTag(name) ?? Mission.Scene.FindEntityWithName(name); } catch { }
            if (e == null)
            {
                SotorLog.Warn($"Servant trial: no {name} in the Sanctum's scene; the rendered spot ({at.x:0.00}, {at.y:0.00}) is used.");
                return;
            }
            MatrixFrame f = e.GetGlobalFrame();
            at = f.origin;
            if (f.rotation.f.AsVec2.LengthSquared > 0.01f) face = f.rotation.f.AsVec2.Normalized();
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
                SotorLog.Warn($"Servant trial: placing {agent.Character?.StringId} failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void Shut(Agent a)
        {
            var talk = Mission.GetMissionBehavior<MissionConversationLogic>();
            if (a == null || talk == null) return;
            Uninteractable(talk).Add(a);
            if (!_shut.Contains(a)) _shut.Add(a);
        }

        private void Unshut(Agent a)
        {
            var talk = Mission.GetMissionBehavior<MissionConversationLogic>();
            if (a == null || talk == null) return;
            Uninteractable(talk).Remove(a);
            _shut.Remove(a);
        }

        private Action _inBlack, _afterFade;
        private int _fade;
        private float _fadeTimer;
        private const float FadeOutTime = 0.8f, BlackTime = 1.2f, FadeInTime = 2.0f;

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
                    Fade(true, FadeOutTime);
                    _fade = 2;
                    _fadeTimer = 0f;
                    break;
                case 2:
                    if (_fadeTimer < FadeOutTime + 0.1f) break;
                    try { _inBlack?.Invoke(); }
                    catch (Exception ex) { SotorLog.Warn($"Servant trial: a step in the dark failed ({ex.GetType().Name}): {ex.Message}"); }
                    _fade = 3;
                    _fadeTimer = 0f;
                    break;
                case 3:
                    if (_fadeTimer < BlackTime) break;
                    Fade(false, FadeInTime);
                    _fade = 4;
                    _fadeTimer = 0f;
                    break;
                case 4:
                    if (_fadeTimer < FadeInTime * 0.5f) break;
                    _fade = 0;
                    Action after = _afterFade;
                    _inBlack = _afterFade = null;
                    try { after?.Invoke(); }
                    catch (Exception ex) { SotorLog.Warn($"Servant trial: a step after the fade failed ({ex.GetType().Name}): {ex.Message}"); }
                    break;
            }
        }

        private void Fade(bool toBlack, float seconds)
        {
            try
            {
#if BL13
                var view = Mission.GetMissionBehavior<MissionCameraFadeView>();
                if (toBlack) view?.BeginFadeOut(seconds);
                else view?.BeginFadeIn(seconds);
#else
                if (toBlack) ScreenFadeController.BeginFadeOut(seconds);
                else ScreenFadeController.BeginFadeIn(seconds);
#endif
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Servant trial: the fade failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
