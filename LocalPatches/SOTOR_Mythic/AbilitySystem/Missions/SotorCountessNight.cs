using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using SandBox;
using SandBox.Conversation.MissionLogics;
using SandBox.Missions.MissionLogics;
using SOTOR.CampaignBehaviors;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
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

    public class SotorCountessNight : MissionLogic
    {
        internal const string MissionName = "SotorCountessNight";
        internal static SotorCountessNight Current;

        private static readonly Vec3 Gate = new Vec3(55.05f, 51.61f, 0.01f);
        private static readonly Vec2 UpTheCourtyard = new Vec2(0f, 1f);
        private static readonly Vec3 RowanWaits = new Vec3(55.4f, 64.0f, 0.2f);
        private static readonly Vec3 ElderWaits = new Vec3(25.58f, 67.01f, 21.45f);
        private static readonly Vec2 DownTheHall = new Vec2(1f, 0f);
        private static readonly Vec3 StairHead = new Vec3(34.5f, 68.5f, 21.45f);

        private static readonly Vec3 HallStart = new Vec3(33.6f, 67.0f, 21.45f);
        private static readonly Vec3 MidPlayer = new Vec3(28.6f, 67.0f, 21.50f);
        private static readonly Vec3 MidBeside = new Vec3(28.3f, 69.0f, 21.48f);
        private static readonly Vec3 MidCountess = new Vec3(26.9f, 68.5f, 21.48f);
        private static readonly Vec3 MidHalder = new Vec3(27.6f, 69.8f, 21.48f);
        private readonly SotorFade _fade = new SotorFade("Countess's night");
        private bool _fallStaged;

        private bool _elderSpoke;
        private const float RowanSpeaksAt = 8f, YieldsAt = 0.15f, ElderHealthFactor = 3f, CountessHealthFactor = 2.5f, RowanHealthFactor = 1.5f;
        private const float StandAfter = 2.2f, TalkAfterStand = 0.9f;
        private const string WardenKit = "sotor_blood_dragon";

        internal enum Beat
        {
            None, ToCourtyard, RowanTalk, RowanDuel, RowanDown, RowanFate, ToHall, ElderTalk, ElderDuel, ElderDown, ElderFate,
            AfterElder, OfferTalk, CountessDuel, CountessDown, CountessFate, HalderRelease, Ascension, AscTalk, SparWait, Leaving, Lost,
        }
        internal Beat Phase { get; private set; } = Beat.None;
        internal static Beat CurrentBeat => Current?.Phase ?? Beat.None;

        public enum Mode { Night, Challenge, Spar }
        private readonly Mode _mode;
        internal static Mode CurrentMode => Current?._mode ?? Mode.Night;

        private Agent _player, _rowan, _elder, _countess, _foe, _down;
        private Team _ours, _keep, _witnessTeam;
        private float _timer;
        private bool _yieldAsked, _staged, _duelAsked;

        private SotorStoryFight _storyFight;
        private SotorStoryFight Story => _storyFight ?? (_storyFight = new SotorStoryFight(Mission, "Countess's night"));
        private int _rowanChoice, _elderChoice, _countessChoice;
        private SotorElderFury _elderFury;

        internal static Agent RowanAgent => Current?._rowan;
        internal static Agent ElderAgent => Current?._elder;
        internal static Agent CountessAgent => Current?._countess;
        internal static Agent HalderAgent => Current?._halder;

        private Agent _halder;
        private int _halderChoice;
        internal static void ChooseHalder(int c) { if (Current != null) Current._halderChoice = c; }

        private static Hero TurnedHalder()
        {
            if (!SotorBloodKeep.HalderTurned) return null;
            Hero h = CampaignBehaviors.SotorMentorHeroes.Halder(false);
            return h != null && h.IsAlive && h.CharacterObject != null ? h : null;
        }

        internal static void AskDuel() { if (Current == null) return; Current._duelAsked = true; }
        internal static void ChooseRowan(int c) { if (Current != null) Current._rowanChoice = c; }

        internal static void ChooseElder(int c)
        {
            if (Current == null) return;
            Current._elderChoice = c;
            if (c == 1 || c == 2 || (c == 3 && Current._mode == Mode.Challenge))
                try { CampaignBehaviors.SotorDarkRite.PlayFeedSound(); } catch { }
        }
        internal static void ChooseCountess(int c) { if (Current != null) Current._countessChoice = c; }

        internal static void ChooseCountessFate(int c) { if (Current != null) Current._countessFateChoice = c; }
        private int _countessFateChoice;

        private Agent _halderFoe;
        private bool _halderOut;

        private StandingPoint _throne;

        private static readonly AccessTools.FieldRef<MissionConversationLogic, HashSet<Agent>> Uninteractable =
            AccessTools.FieldRefAccess<MissionConversationLogic, HashSet<Agent>>("_uninteractableAgents");

        internal static Hero CourtyardRowan()
        {
            if (!SotorBloodKeep.RowanJoined || SotorBloodPath.Get(SotorBloodPath.KCourtyardRowan) != 0) return null;
            Hero h = SotorBloodKeep.RowanHero;
            return h != null && h.IsAlive && h.CharacterObject != null ? h : null;
        }

        public static Mission Open() => Open(Mode.Night);

        public static Mission Open(Mode mode)
        {
            CampaignBehaviors.SotorMentorHeroes.Elder();
            CampaignBehaviors.SotorMentorHeroes.Countess();
            string scene = SotorBloodKeepMission.FightSceneId;
            var rec = SandBoxMissions.CreateSandBoxMissionInitializerRecord(scene, "", false, DecalAtlasGroup.All);
            AtmosphereInfo atmosphere = rec.AtmosphereOnCampaign;
            if (rec.PlayingInCampaignMode)
            {
                atmosphere.TimeInfo.TimeOfDay = 23f;
                rec.AtmosphereOnCampaign = atmosphere;
            }
            SotorLog.Info($"Countess's night: opening the keep ({scene}, {mode}).");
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
                new SotorCountessNight(mode),
            }.ToArray(), true, true);
        }

        public SotorCountessNight(Mode mode)
        {
            _mode = mode;
            Current = this;
        }

        protected override void OnEndMission()
        {
            base.OnEndMission();
            try { _arrive?.End(); } catch { }
            try { Story.End(); } catch { }
            if (Current == this) Current = null;
        }

        private const float ArriveFrom = 5f;
        private SotorBatsArrive _arrive;

        private void StartArrival()
        {
            if (_arrive == null || _arrive.Done || _countess == null || !_countess.IsActive()) return;
            Vec3 at = _countess.Position;
            Vec2 d = (StairHead - at).AsVec2;
            d = d.LengthSquared > 0.01f ? d.Normalized() : -DownTheHall;
            _arrive.Start(new Vec3(at.x + d.x * ArriveFrom, at.y + d.y * ArriveFrom, at.z + 1.6f));
        }

        private const float BandMin = 30f, BandMax = 120f, BandEar = 3f, BandHeard = 70f;
        private SotorServantBand _band;

        private void PlaceBand()
        {
            _band = SotorServantBand.Start(Mission, Ground(SotorBloodKeepMission.KeepBandAt), SotorBloodKeepMission.KeepBandFacing, null, "Countess's night");
            if (_band == null) return;

            _band.StayPut = true;
            _band.FollowEar = true;
            _band.MinHeard = BandMin;
            _band.MaxHeard = BandMax;
            _band.Ear = BandEar;
            _band.Heard = BandHeard;
            _band.PlayStandard();
        }

        private bool _feastOn;

        private void StrikeUpTheBand()
        {
            if (_feastOn) return;

            if (Phase == Beat.RowanTalk || Phase == Beat.RowanDuel || (_foe != null && _foe == _rowan)) return;
            _feastOn = true;
            _band?.Play(SotorServantBand.Feast);
        }

        private void BandLeaves()
        {
            if (_band == null) return;
            _band.Leave();
            _band = null;
        }

        public override void AfterStart()
        {
            base.AfterStart();
            try
            {
                SotorBloodKeepMission.Brighten(Mission, "the Countess's night");
                SotorVampireHouse.PaintBloodDragonBanners(Mission.Scene, "Countess's night");

                Mission.SetMissionMode(MissionMode.Battle, true);
                Mission.IsFriendlyMission = false;
                Mission.IsInventoryAccessible = false;
                uint c1 = Hero.MainHero?.MapFaction?.Color ?? uint.MaxValue, c2 = Hero.MainHero?.MapFaction?.Color2 ?? uint.MaxValue;
                _ours = Mission.Teams.Add(BattleSideEnum.Attacker, c1, c2);
                Mission.PlayerTeam = _ours;
                _keep = Mission.Teams.Add(BattleSideEnum.Defender, 0xFF5A0A0Au, 0xFF140404u);
                AtPeace(true);
                bool challenge = _mode == Mode.Challenge;
                _player = Mission.SpawnAgent(new AgentBuildData(new SimpleAgentOrigin(CharacterObject.PlayerCharacter))
                    .Team(_ours).InitialPosition((challenge ? Ground(HallStart) : Gate) + new Vec3(0f, 0f, 0.3f))
                    .InitialDirection(challenge ? -DownTheHall : UpTheCourtyard)
                    .NoHorses(true).CivilianEquipment(false).Controller(AgentControllerType.Player));
                _player.FadeIn();

                bool spar = _mode == Mode.Spar;
                Hero rowan = challenge ? null : spar ? SotorBloodKeep.RowanHero : CourtyardRowan();
                if (rowan != null && rowan.IsAlive && rowan.CharacterObject != null)
                {
                    SotorVampireHouse.FullHealth(rowan);

                    Vec3 rowanAt = RowanWaits;
                    Vec2 rowanFace = -UpTheCourtyard;
                    SotorBloodKeepMission.NamedSpot(Mission.Scene, spar ? SotorBloodKeepMission.SpRowanSpar : SotorBloodKeepMission.SpRowanConfrontation,
                        ref rowanAt, ref rowanFace);
                    _rowan = Spawn(rowan.CharacterObject, rowanAt, rowanFace, _keep, spar ? null : WardenEquipment());
                    NoTalk(_rowan);
                }
                if (spar)
                {
                    Phase = _rowan != null ? Beat.SparWait : Beat.Leaving;
                    SotorLog.Info($"Countess's night (spar): Rowan {(_rowan != null ? "waits in the courtyard" : "MISSING")}.");
                    return;
                }

                Hero witness = SotorBloodKeep.RowanJoined && SotorBloodPath.Get(SotorBloodPath.KCourtyardRowan) == 0 ? SotorBloodKeep.RowanHero : null;
                if (challenge && witness != null && witness.IsAlive && witness.CharacterObject != null)
                {

                    _witnessTeam = Mission.Teams.Add(BattleSideEnum.None, _ours.Color, _ours.Color2);
                    _rowan = Spawn(witness.CharacterObject, Ground(HallStart + new Vec3(0.8f, 1.6f, 0f)), -DownTheHall, _witnessTeam, null);
                    NoTalk(_rowan);
                    if (_rowan != null)
                    {
                        try { _rowan.SetAgentFlags(_rowan.GetAgentFlags() & ~AgentFlag.CanAttack); } catch { }
                        _rowan.SetMortalityState(Agent.MortalityState.Invulnerable);
                    }
                }
                _elder = Spawn(SotorGravemootPreview.Character(CampaignBehaviors.SotorMentorDialogs.VampireId), ElderWaits, DownTheHall, _keep, null);
                if (challenge) CanTalk(_elder); else NoTalk(_elder);
                try { PlaceBand(); }
                catch (Exception ex) { SotorLog.Warn($"Countess's night: no band ({ex.GetType().Name}): {ex.Message}"); }

                if (_mode == Mode.Night && _elder != null) TakeTheThrone(_elder);

                Phase = challenge ? Beat.ToHall : _rowan != null ? Beat.ToCourtyard : Beat.ToHall;
                _elderSpoke = false;
                SotorLog.Info($"Countess's night: the keep; Rowan {(_rowan != null ? "in the courtyard, in the Blood Warden's kit" : "not here")}, "
                              + $"the Elder {(_elder != null ? "before the throne" : "MISSING")}.");
            }
            catch (Exception ex)
            {
                SotorLog.Error($"Countess's night: failed to start ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void TakeTheThrone(Agent elder)
        {
            try
            {
                foreach (UsableMachine machine in Mission.MissionObjects.OfType<UsableMachine>())
                {
                    if (!(machine is SandBox.Objects.Usables.Chair) || machine.StandingPoints == null || machine.StandingPoints.Count == 0) continue;
                    bool throne = machine.GameEntity.HasTag("sp_throne")
                                  || machine.StandingPoints.Any(p => p.GameEntity.HasTag("sp_throne")
                                                                     || (p.GameEntity.Parent != null && p.GameEntity.Parent.IsValid && p.GameEntity.Parent.HasTag("sp_throne")));
                    if (!throne) continue;
                    _throne = machine.StandingPoints.FirstOrDefault(p => p.GameEntity.Name.Contains("front") && !p.GameEntity.HasTag("alternative"))
                              ?? machine.StandingPoints[0];
                    break;
                }
                if (_throne == null) { SotorLog.Info("Countess's night: no throne seat (sp_throne); the Elder waits before it."); return; }
                MatrixFrame f = _throne.GameEntity.GetGlobalFrame();
                elder.TeleportToPosition(f.origin);
                try { elder.GetComponent<CampaignAgentComponent>()?.CreateAgentNavigator(); } catch { }
                SotorMythicBaseMission.GiveBandActions(elder, "_villager");
                elder.UseGameObject(_throne, -1);
                SotorLog.Info("Countess's night: the Elder sits his throne.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Countess's night: the Elder could not take his throne ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void LeaveTheThrone()
        {
            if (_throne == null || _elder == null || !_elder.IsActive()) return;
            try { if (_elder.CurrentlyUsedGameObject != null) _elder.StopUsingGameObject(true); } catch { }
            _throne = null;
        }

        private static void WearForGood(Hero hero, Equipment kit)
        {
            if (hero == null || kit == null) return;
            try
            {
                hero.BattleEquipment?.FillFrom(kit, false);
                hero.CivilianEquipment?.FillFrom(kit, false);
                SotorLog.Info($"Countess's night: {hero.Name} keeps the Blood Knight's armor, both his sets.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Countess's night: {hero.Name}'s armor was not kept ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static Equipment WardenEquipment()
        {
            CharacterObject warden = MBObjectManager.Instance.GetObject<CharacterObject>(WardenKit);
            Equipment kit = warden?.FirstBattleEquipment;
            if (kit == null) SotorLog.Warn($"Countess's night: no {WardenKit} troop; Rowan keeps his own gear.");
            return kit?.Clone(false);
        }

        private Agent Spawn(CharacterObject who, Vec3 at, Vec2 face, Team team, Equipment equipment)
        {
            if (who == null) return null;
            if (who.IsHero && who.HeroObject != null) SotorVampireHouse.FullHealth(who.HeroObject);
            var build = new AgentBuildData(new SimpleAgentOrigin(who))
                .Team(team)
                .InitialPosition(Ground(at) + new Vec3(0f, 0f, 0.3f))
                .InitialDirection(face.LengthSquared > 0.01f ? face.Normalized() : Vec2.Forward)
                .NoHorses(true)
                .CivilianEquipment(false)
                .Controller(AgentControllerType.AI);
            if (equipment != null) build.Equipment(equipment);
            Agent a = Mission.SpawnAgent(build);
            if (a == null) return null;
            a.FadeIn();
            a.Health = a.HealthLimit;
            a.SetWatchState(Agent.WatchState.Patrolling);
            return a;
        }

        private Vec3 Ground(Vec3 p)
        {
            Vec3 g = new WorldPosition(Mission.Scene, UIntPtr.Zero, p + new Vec3(0f, 0f, 0.6f), false).GetGroundVec3();
            return g.IsValid && Math.Abs(g.z - p.z) < 1.5f ? g : p;
        }

        private void AtPeace(bool peace)
        {
            if (_ours == null || _keep == null) return;
            _ours.SetIsEnemyOf(_keep, !peace);
            _keep.SetIsEnemyOf(_ours, !peace);
        }

        private void NoTalk(Agent a)
        {
            var talk = Mission.GetMissionBehavior<MissionConversationLogic>();
            if (a != null && talk != null) Uninteractable(talk).Add(a);
        }

        private void CanTalk(Agent a)
        {
            var talk = Mission.GetMissionBehavior<MissionConversationLogic>();
            if (a != null && talk != null) Uninteractable(talk).Remove(a);
        }

        private void Talk(Agent with, string what)
        {
            try
            {
                if (with == null || !with.IsActive()) return;
                CanTalk(with);
                Mission.GetMissionBehavior<MissionConversationLogic>()?.StartConversation(with, false);
                SotorLog.Info($"Countess's night: {what} begins.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Countess's night: {what} did not start ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static bool Talking => Campaign.Current?.ConversationManager?.IsConversationInProgress == true;

        private bool InHall(Vec3 p) => p.z > 20.5f && p.x < 37.6f && p.AsVec2.Distance(ElderWaits.AsVec2) < 14f;

        private bool _doorSlammed;

        public override void OnMissionTick(float dt)
        {
            base.OnMissionTick(dt);
            try
            {
                _timer += dt;
                _fade.Tick(dt);
                _band?.Tick();
                _arrive?.Tick(dt);

                if (!_doorSlammed && _timer >= 0.8f)
                {
                    _doorSlammed = true;
                    if (SotorTownStealth.TakeRousedArrival())
                        try { SotorSound.Play2D("sotor_wedding_door", "sotor_wedding_door.ogg", "SOTOR_Mythic"); } catch { }
                }
                if (Phase == Beat.ElderDuel) _elderFury?.Tick(Mission);

                if (!_halderOut && _halderFoe != null && _halderFoe.IsActive()
                    && _halderFoe.Health <= Math.Max(1.5f, _halderFoe.HealthLimit * YieldsAt)) _halderStepOut = true;
                if (_halderStepOut) { _halderStepOut = false; HalderStepsOut(true); }

                Story.TickOuts();

                if (!_yieldAsked && _foe != null && _foe.IsActive() && (Phase == Beat.RowanDuel || Phase == Beat.ElderDuel || Phase == Beat.CountessDuel)
                    && _foe.Health <= Math.Max(1.5f, _foe.HealthLimit * YieldsAt)
                    && !(Phase == Beat.CountessDuel && SotorCountessMist.Handled(_foe))) _yieldAsked = true;
                if (_yieldAsked) { _yieldAsked = false; Yield(); }
                if (_slainIn != Beat.None) { Beat was = _slainIn; _slainIn = Beat.None; AfterDuel(was); }

                if (Phase == Beat.RowanFate) PlayWeary(_rowan, false);
                else if (Phase == Beat.ElderFate) PlayWeary(_elder, false);
                else if (Phase == Beat.CountessFate) PlayWeary(_countess, false);
                else if (Phase == Beat.HalderRelease) PlayWeary(_halder, false);
                switch (Phase)
                {
                    case Beat.ToCourtyard:
                        if (Talking || _player == null || !_player.IsActive() || _rowan == null) return;
                        if (_player.Position.Distance(_rowan.Position) > RowanSpeaksAt) return;
                        Phase = Beat.RowanTalk;
                        _duelAsked = false;
                        Talk(_rowan, "Rowan's stand in the courtyard");
                        return;
                    case Beat.RowanTalk:
                        if (Talking) return;
                        StartDuel(_rowan, RowanHealthFactor, Beat.RowanDuel);
                        return;
                    case Beat.ElderTalk:

                        if (Talking) { _elderSpoke = true; LeaveTheThrone(); return; }

                        if (_mode == Mode.Challenge && (!_elderSpoke || !_duelAsked)) { _elderSpoke = false; Phase = Beat.ToHall; _timer = 0f; return; }
                        LeaveTheThrone();
                        StartDuel(_elder, ElderHealthFactor, Beat.ElderDuel);
                        if (_foe == _elder) _elderFury = SotorElderFury.Empower(_elder, "the throne room");
                        return;
                    case Beat.OfferTalk:
                        if (Talking) return;
                        if (_countessChoice == 2)
                        {
                            ArmHer();
                            StartDuel(_countess, CountessHealthFactor, Beat.CountessDuel);
                        }
                        else Finish();
                        return;
                    case Beat.RowanDown:
                    case Beat.ElderDown:
                    case Beat.CountessDown:
                        TickDown();
                        return;
                    case Beat.RowanFate:
                        if (Talking) return;
                        RowanEnds();
                        return;
                    case Beat.ToHall:
                        if (Talking || _player == null || !_player.IsActive()) return;
                        if (_elder == null) { Finish(); return; }
                        if (_mode == Mode.Challenge && _timer < 1.5f) return;
                        if (_mode != Mode.Challenge && !InHall(_player.Position)) return;
                        Phase = Beat.ElderTalk;
                        Talk(_elder, "the Elder's words in the throne room");
                        return;
                    case Beat.ElderFate:
                        if (Talking) return;
                        ElderEnds();
                        return;
                    case Beat.AfterElder:
                        if (_timer < 1.2f || Talking) return;
                        Phase = Beat.OfferTalk;
                        Talk(_countess, "her offer");
                        return;
                    case Beat.CountessFate:
                        if (Talking) return;

                        if (_countessFateChoice == 2)
                        {
                            SotorBloodPath.Set(KCountessEnd, 3);
                            SotorLog.Info("Countess's night: the Countess is your puppet now.");
                        }
                        else
                        {
                            Kill(_countess, "the Countess");
                            _countess = null;
                            SotorBloodPath.Set(KCountessEnd, 2);
                        }

                        if (!ReleaseHalder(true)) Finish();
                        return;
                    case Beat.HalderRelease:
                        if (_timer < 1.5f || Talking) return;
                        if (!_halderTalked) { _halderTalked = true; Talk(_halder, "Halder's release"); return; }
                        HalderEnds();
                        Finish();
                        return;
                    case Beat.AscTalk:
                        TickAscensionTalks();
                        return;
                    case Beat.SparWait:
                        if (_timer < 2f) return;
                        StartDuel(_rowan, 1f, Beat.RowanDuel);
                        return;
                    case Beat.Leaving:
                        if (_timer < 0.6f || Talking) return;
                        Phase = Beat.None;
                        Mission.EndMission();
                        return;
                    case Beat.Lost:
                        if (_timer < 2.5f) return;
                        Phase = Beat.None;
                        Mission.EndMission();
                        return;
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Countess's night: tick failed harmlessly ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public const string KCountessEnd = "bp_countess_end";

        private void StartDuel(Agent foe, float healthFactor, Beat beat)
        {
            Phase = beat;
            _timer = 0f;
            _foe = foe != null && foe.IsActive() ? foe : null;
            if (_foe == null)
            {
                SotorLog.Warn($"Countess's night: no one to fight at {beat}; the next beat.");
                AfterDuel(beat);
                return;
            }

            Story.Begin();
            Mission.SetMissionMode(MissionMode.Battle, false);
            Mission.IsFriendlyMission = false;
            float hp = _foe.HealthLimit * healthFactor;
            _foe.BaseHealthLimit = hp;
            _foe.HealthLimit = hp;
            _foe.Health = hp;
            _foe.SetMortalityState(Agent.MortalityState.Mortal);
            _foe.UpdateAgentProperties();
            NoTalk(_foe);
            AtPeace(false);
            _foe.SetWatchState(Agent.WatchState.Alarmed);
            _player?.SetWatchState(Agent.WatchState.Alarmed);
            SotorLog.Info($"Countess's night: the duel with {_foe.Name} (health {hp:0}{(_duelAsked ? "" : "; the talk was cut short")}).");
            _duelAsked = false;
            StrikeUpTheBand();
        }

        public override void OnAgentHit(Agent affectedAgent, Agent affectorAgent, in MissionWeapon affectorWeapon, in Blow blow, in AttackCollisionData attackCollisionData)
        {
            base.OnAgentHit(affectedAgent, affectorAgent, affectorWeapon, blow, attackCollisionData);

            if (_mode != Mode.Spar) SotorStoryFight.HoldAtOne(affectedAgent, _foe, _down, _elder, _countess, _rowan, _halder, _halderFoe);

            if (_mode == Mode.Spar && affectedAgent != null && affectedAgent == _player && Phase == Beat.RowanDuel)
            {
                if (affectedAgent.Health < 1f) affectedAgent.Health = 1f;
                if (affectedAgent.Health <= 1.5f)
                {
                    affectedAgent.SetMortalityState(Agent.MortalityState.Invulnerable);
                    AtPeace(true);
                    Mission.SetMissionMode(MissionMode.StartUp, false);
                    SotorBloodPath.Add(SotorBloodPath.KSparred, 1);
                    Phase = Beat.Leaving;
                    _timer = -1.5f;
                    SotorLog.Info("Countess's night (spar): Rowan wins the last spar.");
                }
                return;
            }

            if (affectedAgent != null && affectedAgent == _halderFoe)
            {
                if (affectedAgent.Health < 1f) affectedAgent.Health = 1f;
                if (!_halderOut && affectedAgent.Health <= Math.Max(1.5f, affectedAgent.HealthLimit * YieldsAt)) _halderStepOut = true;
                return;
            }

            if (_elderAside && affectedAgent != null && affectedAgent == _elder && affectedAgent != _foe)
            {
                if (affectedAgent.Health < 1f) affectedAgent.Health = 1f;
                return;
            }
            if (affectedAgent == null || affectedAgent != _foe) return;

            if (Phase == Beat.CountessDuel && SotorCountessMist.Handled(affectedAgent)) return;

            if (affectedAgent.Health < 1f) affectedAgent.Health = 1f;
            if (affectedAgent.Health <= Math.Max(1.5f, affectedAgent.HealthLimit * YieldsAt)) _yieldAsked = true;
        }

        public override void OnAgentRemoved(Agent affectedAgent, Agent affectorAgent, AgentState agentState, KillingBlow blow)
        {
            base.OnAgentRemoved(affectedAgent, affectorAgent, agentState, blow);
            _elderFury?.OnAgentRemoved(affectedAgent, affectorAgent, agentState);
            if (affectedAgent == null) return;
            if (affectedAgent == _player && Phase != Beat.Leaving && Phase != Beat.None) Lose();
            else if (affectedAgent == _foe)
            {

                _foe = null;
                _slainIn = Phase;
                Phase = Beat.None;
            }
        }

        private Beat _slainIn = Beat.None;

        private void Yield()
        {
            if (_foe == null || !_foe.IsActive()) return;
            Beat down = Phase == Beat.RowanDuel ? Beat.RowanDown : Phase == Beat.ElderDuel ? Beat.ElderDown : Phase == Beat.CountessDuel ? Beat.CountessDown : Beat.None;
            if (down == Beat.None) return;
            Phase = down;
            _timer = 0f;
            _staged = false;
            Mission.SetMissionMode(MissionMode.StartUp, false);
            Mission.IsFriendlyMission = true;
            AtPeace(true);
            try { _player?.SetWatchState(Agent.WatchState.Patrolling); } catch { }

            Story.KnockOut(_foe);
            _down = _foe;
            _foe = null;

            _feastOn = false;
            if (down == Beat.RowanDown) _band?.PlayStandard();
            else _band?.Play(SotorServantBand.Pyre);
            if (down == Beat.CountessDown)
            {

                HalderStepsOut();
                foreach (Agent a in _keep?.ActiveAgents.ToList() ?? new List<Agent>())
                    if (a != null && a != _down && a != _halder && a != _halderFoe) try { a.FadeOut(true, false); } catch { }
            }
            SotorLog.Info($"Countess's night: {_down.Name} is beaten down.");
        }

        private bool _halderStepOut;

        private void HalderStepsOut(bool beaten = false)
        {
            if (_halderOut || _halderFoe == null || !_halderFoe.IsActive()) return;
            _halderOut = true;

            Story.KnockOut(_halderFoe);
        }

        private bool _elderAside;

        private void ElderStandsAside()
        {
            if (_elder == null || !_elder.IsActive()) return;
            _elderAside = true;
            Story.KnockOut(_elder);
        }

        private void TickDown()
        {

            if (!_staged && Phase != Beat.RowanDown)
            {
                if (_timer < StandAfter || _fade.Busy) return;
                _staged = true;
                _fallStaged = false;
                _fade.Through(StageTheFall, () => { _fallStaged = true; _timer = 0f; StartArrival(); });
                return;
            }
            if (Phase != Beat.RowanDown && !_fallStaged) return;

            if (_arrive != null && !_arrive.Done) { _timer = 0f; return; }
            if (!_staged)
            {
                if (_timer < StandAfter) return;
                _staged = true;
                _timer = 0f;
                Agent fallen = _down;
                _down = null;
                Agent stood = Restand(fallen);
                if (Phase == Beat.RowanDown) _rowan = stood;
                else if (Phase == Beat.ElderDown && _mode == Mode.Challenge) _elder = stood;
                else if (Phase == Beat.ElderDown)
                {
                    _elder = stood;

                    _countess = Spawn(SotorGravemootPreview.Character(CampaignBehaviors.SotorMentorHeroes.CountessId), StairHead, -DownTheHall, _ours, null);
                    if (_countess != null)
                    {
                        _countess.SetMortalityState(Agent.MortalityState.Invulnerable);
                        NoTalk(_countess);
                        WalkTo(_countess, _player != null ? _player.Position + new Vec3(1.2f, 1.2f, 0f) : StairHead);
                    }

                    Hero halder = TurnedHalder();
                    if (halder != null)
                    {
                        _halder = Spawn(halder.CharacterObject, StairHead + new Vec3(-0.6f, -1.6f, 0f), -DownTheHall, _ours, null);
                        if (_halder != null)
                        {
                            _halder.SetMortalityState(Agent.MortalityState.Invulnerable);
                            try { _halder.SetAgentFlags(_halder.GetAgentFlags() & ~AgentFlag.CanAttack); } catch { }
                            NoTalk(_halder);
                            WalkTo(_halder, _player != null ? _player.Position + new Vec3(2.2f, 0.4f, 0f) : StairHead);
                        }
                    }
                }
                else if (Phase == Beat.CountessDown) _countess = stood;
                return;
            }
            if (_timer < TalkAfterStand || Talking) return;
            PlayWeary(Phase == Beat.RowanDown ? _rowan : Phase == Beat.ElderDown ? _elder : _countess, false);
            if (Phase == Beat.RowanDown) { Phase = Beat.RowanFate; Talk(_rowan, "Rowan's fall"); }
            else if (Phase == Beat.ElderDown) { Phase = Beat.ElderFate; Talk(_elder, "the Elder's fall"); }
            else { Phase = Beat.CountessFate; Talk(_countess, "the Countess's fall"); }
        }

        private void StageTheFall()
        {
            ClearTheHall();
            Agent fallen = _down;
            _down = null;
            Vec3 before = Ground(ElderWaits);
            Vec2 toYou = (MidPlayer - before).AsVec2.Normalized();
            Agent stood = Restand(fallen, before, toYou);
            if (Phase == Beat.ElderDown)
            {
                _elder = stood;
                if (_mode == Mode.Night)
                {

                    _countess = Spawn(SotorGravemootPreview.Character(CampaignBehaviors.SotorMentorHeroes.CountessId), Ground(MidCountess), (before - MidCountess).AsVec2.Normalized(), _ours, null);
                    if (_countess != null)
                    {
                        _countess.SetMortalityState(Agent.MortalityState.Invulnerable);
                        NoTalk(_countess);

                        SotorBatsArrive.Hide(_countess);
                        _arrive = new SotorBatsArrive(Mission, _countess, "Countess's night");
                    }
                    Hero halder = TurnedHalder();
                    if (halder != null)
                    {
                        _halder = Spawn(halder.CharacterObject, Ground(MidHalder), (before - MidHalder).AsVec2.Normalized(), _ours, null);
                        if (_halder != null)
                        {
                            _halder.SetMortalityState(Agent.MortalityState.Invulnerable);
                            try { _halder.SetAgentFlags(_halder.GetAgentFlags() & ~AgentFlag.CanAttack); } catch { }
                            NoTalk(_halder);
                        }
                    }
                }
            }
            else if (Phase == Beat.CountessDown)
            {
                _countess = stood;

                if (_elderAside && _elder != null && _elder.IsActive())
                {
                    try { Story.WakeOut(_elder); _elder.FadeOut(true, false); SotorLog.Info("Countess's night: the puppet Elder leaves in the dark after her fall."); }
                    catch (Exception ex) { SotorLog.Warn($"Countess's night: the puppet Elder could not leave ({ex.GetType().Name}): {ex.Message}"); }
                }
            }
            Put(_player, MidPlayer, before);
            if (_rowan != null && _rowan.IsActive()) Put(_rowan, MidBeside, before);
            SotorLog.Info($"Countess's night: {stood?.Name} stands again before the throne; the fall staged in the hall's middle.");
        }

        private void ClearTheHall() => Story.ClearHall(_player);

        private void Put(Agent a, Vec3 at, Vec3 look)
        {
            if (a == null || !a.IsActive()) return;
            try
            {
                Vec3 p = SotorTalkStaging.Ground(Mission, at) ?? Ground(at);
                Vec2 d = (look - p).AsVec2;
                d = d.LengthSquared > 0.01f ? d.Normalized() : -DownTheHall;
                SotorTalkStaging.Put(a, p, d);
            }
            catch { }
        }

        private Agent Restand(Agent fallen, Vec3? at = null, Vec2? face = null)
        {
            if (fallen == null) return null;
            Story.WakeOut(fallen);
            Vec3 where = at ?? (fallen.IsActive() ? fallen.Position : _player?.Position ?? Gate);
            CharacterObject who = fallen.Character as CharacterObject;
            Equipment eq = fallen == _rowan && _mode == Mode.Night ? WardenEquipment() : null;
            try { fallen.FadeOut(true, false); } catch { }
            Vec2 turned = face ?? (_player != null ? (_player.Position.AsVec2 - where.AsVec2) : Vec2.Forward);
            Agent a = Spawn(who, where, turned, _ours, eq);
            if (a == null) return null;
            a.SetMortalityState(Agent.MortalityState.Invulnerable);
            a.Health = Math.Max(1f, a.HealthLimit * 0.1f);
            try { a.SetAgentFlags(a.GetAgentFlags() & ~AgentFlag.CanAttack); } catch { }
            PlayWeary(a, true);
            return a;
        }

        private void AfterDuel(Beat was)
        {
            if (was == Beat.RowanDuel || was == Beat.RowanDown) { _rowanChoice = 1; RowanEnds(); }
            else if (was == Beat.ElderDuel || was == Beat.ElderDown) { Story.ClearHall(_player); _elderChoice = 1; ElderEnds(); }
            else if (was == Beat.CountessDuel || was == Beat.CountessDown)
            {

                SotorBloodPath.Set(KCountessEnd, 2);
                Mission.SetMissionMode(MissionMode.StartUp, false);
                Mission.IsFriendlyMission = true;
                AtPeace(true);
                HalderStepsOut();
                foreach (Agent a in _keep?.ActiveAgents.ToList() ?? new List<Agent>())
                    if (a != null && a != _halder && a != _halderFoe && a != _elder) try { a.FadeOut(true, false); } catch { }
                Story.ClearHall(_player);
                if (!ReleaseHalder()) Finish();
            }
        }

        private void RowanEnds()
        {
            if (_mode == Mode.Spar)
            {

                SotorBloodPath.Add(SotorBloodPath.KSparred, 1);
                Mission.SetMissionMode(MissionMode.StartUp, false);
                Phase = Beat.Leaving;
                _timer = 0f;
                SotorLog.Info("Countess's night (spar): you win Rowan's last spar.");
                return;
            }
            Agent r = _rowan;
            _rowan = null;
            int choice = _rowanChoice == 0 ? 1 : _rowanChoice;
            if (r != null && r.IsActive())
            {
                if (choice == 2) PlayAct(r, "act_death_fall_back_heavy");
                Kill(r, "Rowan");
            }
            SotorBloodPath.Set(SotorBloodPath.KCourtyardRowan, choice);
            SotorBloodPath.SetFlag(SotorRowanGuard.KRowanMortal);
            try
            {
                Hero h = SotorBloodKeep.RowanHero;

                if (h != null && _mode == Mode.Night) WearForGood(h, WardenEquipment());
                if (h != null && h.IsAlive) KillCharacterAction.ApplyByMurder(h, Hero.MainHero, false);
                SotorLog.Info($"Countess's night: Rowan {(choice == 2 ? "bled out" : "was killed")}; his hero {(h == null ? "missing" : h.IsAlive ? "STILL ALIVE (a mod kept him)" : "dead")}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Countess's night: Rowan's hero could not be marked dead ({ex.GetType().Name}): {ex.Message}");
            }
            Mission.SetMissionMode(MissionMode.StartUp, false);
            Phase = Beat.ToHall;
            _timer = 0f;
        }

        private void ElderEnds()
        {
            int choice = _elderChoice == 0 ? 1 : _elderChoice;
            SotorBloodPath.Set(SotorBloodPath.KElderEnd, choice);

            if (_elderChoice == 0)
                try { CampaignBehaviors.SotorDarkRite.PlayFeedSound(); } catch { }
            if (choice == 1)
            {
                Kill(_elder, "the Elder");
                _elder = null;
            }

            else if (choice == 2 && _mode == Mode.Night) ElderStandsAside();
            SotorLog.Info($"Countess's night ({_mode}): the Elder {(choice == 1 ? "is slain" : choice == 2 ? "is her puppet" : "serves you")}.");
            if (_mode == Mode.Challenge)
            {
                Mission.SetMissionMode(MissionMode.StartUp, false);
                SotorBloodPath.SetStep(SotorBloodPath.ElderFaced);
                BeginAscension();
                return;
            }
            if (choice == 1)
            {
                Phase = Beat.AfterElder;
                _timer = 0f;
            }
            else
            {

                Phase = Beat.OfferTalk;
            }
        }

        private bool _ascTalkRowanDone, _ascTalkCountessDone;

        private void BeginAscension()
        {
            Phase = Beat.Ascension;
            _timer = 0f;

            if (_band != null) { _feastOn = false; _band.Play(SotorServantBand.Pyre); }
            Mission.IsFriendlyMission = true;
            AtPeace(true);
            int end = SotorBloodPath.Get(SotorBloodPath.KElderEnd);
            try { SotorBloodEnd.Ascend(end, _elder); }
            catch (Exception ex) { SotorLog.Warn($"Countess's night: the ascension's gifts failed ({ex.GetType().Name}): {ex.Message}"); }

            Phase = Beat.AscTalk;
        }

        private void TickAscensionTalks()
        {
            if (_timer < 0.8f || Talking) return;
            if (!_ascTalkRowanDone)
            {
                _ascTalkRowanDone = true;
                if (_rowan != null && _rowan.IsActive() && (_rowan.Team == _ours || (_witnessTeam != null && _rowan.Team == _witnessTeam)))
                {
                    SotorTalkStaging.Gather(Mission, _player, _rowan, _countess);
                    Talk(_rowan, "Rowan's word at the ascension");
                    return;
                }
            }

            _ascTalkCountessDone = true;
            Phase = Beat.Leaving;
            _timer = 0f;
        }

        private void ArmHer()
        {
            if (_countess == null || !_countess.IsActive()) return;

            ElderStandsAside();
            if (_halder != null && _halder.IsActive())
            {
                Hero halderHero = TurnedHalder();
                Vec3 hAt = _halder.Position;
                try { _halder.FadeOut(true, false); } catch { }
                _halder = null;
                if (halderHero != null)
                {
                    Mission.SetMissionMode(MissionMode.Battle, false);
                    Vec2 hFace = _player != null ? _player.Position.AsVec2 - hAt.AsVec2 : Vec2.Forward;
                    _halderFoe = Spawn(halderHero.CharacterObject, hAt, hFace, _keep, null);
                    if (_halderFoe != null)
                    {
                        float hp = _halderFoe.HealthLimit * 2f;
                        _halderFoe.BaseHealthLimit = hp;
                        _halderFoe.HealthLimit = hp;
                        _halderFoe.Health = hp;
                        _halderFoe.SetMortalityState(Agent.MortalityState.Mortal);
                        _halderFoe.UpdateAgentProperties();
                        _halderFoe.SetWatchState(Agent.WatchState.Alarmed);
                        NoTalk(_halderFoe);
                        _halderOut = false;
                    }
                }
            }

            Mission.SetMissionMode(MissionMode.Battle, false);
            Agent was = _countess;
            Vec3 at = was.Position;
            Vec2 face = _player != null ? _player.Position.AsVec2 - at.AsVec2 : Vec2.Forward;
            face = face.LengthSquared > 0.01f ? face.Normalized() : Vec2.Forward;
            try { was.FadeOut(true, false); } catch { }
            _countess = Spawn(SotorGravemootPreview.Character(CampaignBehaviors.SotorMentorHeroes.CountessId), at - new Vec3(face.x * 3f, face.y * 3f, 0f), face, _keep, null);
            if (_countess != null) SotorBloodKeepMission.ArmCountess(_countess);
        }

        private bool _halderTalked;

        private bool ReleaseHalder(bool staged = false)
        {
            Hero h = TurnedHalder();
            if (h == null) return false;

            Vec3 at = staged ? Ground(MidHalder)
                      : _halderFoe != null && _halderFoe.IsActive() ? _halderFoe.Position
                      : _player != null ? _player.Position + new Vec3(-2.0f, 0.8f, 0f) : StairHead;
            if (_halderFoe != null)
            {
                try { Story.WakeOut(_halderFoe); } catch { }
                if (_halderFoe.IsActive()) { try { _halderFoe.FadeOut(true, false); } catch { } }
            }
            _halderFoe = null;
            if (_halder != null && _halder.IsActive()) { try { _halder.FadeOut(true, false); } catch { } }
            Vec2 face = _player != null ? _player.Position.AsVec2 - at.AsVec2 : Vec2.Forward;
            _halder = Spawn(h.CharacterObject, at, face, _ours, null);
            if (_halder == null) return false;
            _halder.SetMortalityState(Agent.MortalityState.Invulnerable);
            try { _halder.SetAgentFlags(_halder.GetAgentFlags() & ~AgentFlag.CanAttack); } catch { }
            NoTalk(_halder);
            PlayWeary(_halder, true);
            Phase = Beat.HalderRelease;
            _timer = 0f;
            _halderTalked = false;
            _halderChoice = 0;
            return true;
        }

        private void HalderEnds()
        {
            if (_halderChoice == 2) SotorBloodEnd.TakeHalder("his mind wiped at your word");
            else
            {
                Kill(_halder, "Halder");
                CampaignBehaviors.SotorMentorHeroes.HalderExecuted();
            }
            SotorBloodPath.Set(SotorBloodEnd.KHalderEnd, _halderChoice == 2 ? 2 : 1);
            SotorLog.Info($"Countess's night: Halder {(_halderChoice == 2 ? "serves you" : "is at rest")}.");
        }

        private void Finish()
        {
            if (Phase == Beat.Leaving || Phase == Beat.Ascension || Phase == Beat.AscTalk) return;
            if (SotorBloodPath.Get(KCountessEnd) == 0 && _countessChoice == 1)
            {
                SotorBloodPath.Set(KCountessEnd, 1);

                if (TurnedHalder() != null) SotorBloodEnd.TakeHalder("the Countess's gift");
            }

            if (SotorBloodPath.Get(SotorBloodPath.KElderEnd) == 2) SotorBloodEnd.TakeCompanion(CampaignBehaviors.SotorMentorHeroes.Elder(false), "the Countess's puppet");
            if (SotorBloodPath.Get(KCountessEnd) == 3) SotorBloodEnd.TakeCompanion(CampaignBehaviors.SotorMentorHeroes.Countess(false), "your puppet");
            SotorBloodPath.SetStep(SotorBloodPath.ElderFaced);
            Mission.SetMissionMode(MissionMode.StartUp, false);
            SotorLog.Info($"Countess's night: done (Rowan {SotorBloodPath.Get(SotorBloodPath.KCourtyardRowan)}, the Elder {SotorBloodPath.Get(SotorBloodPath.KElderEnd)}, "
                          + $"the Countess {SotorBloodPath.Get(KCountessEnd)}); the ascension.");
            BeginAscension();
        }

        private void Lose()
        {
            if (Phase == Beat.Lost || Phase == Beat.Ascension || Phase == Beat.AscTalk || Phase == Beat.Leaving) return;
            Beat at = Phase;
            Phase = Beat.Lost;
            _timer = 0f;

            if (_mode == Mode.Spar) { SotorLog.Info("Countess's night (spar): the player fell; the spar ends."); return; }

            bool rowan = at == Beat.ToCourtyard || at == Beat.RowanTalk || at == Beat.RowanDuel || at == Beat.RowanDown || at == Beat.RowanFate;
            bool countess = at == Beat.OfferTalk || at == Beat.CountessDuel || at == Beat.CountessDown || at == Beat.CountessFate || at == Beat.HalderRelease;
            if (rowan) SotorBloodPathFlow.Slain("sotor_vp2_die_rowan", () => SotorBloodKeep.RowanHero, $"the keep's night was lost ({_mode}, {at})");
            else if (countess) SotorBloodPathFlow.Slain("sotor_vp2_die_countess", () => CampaignBehaviors.SotorMentorHeroes.Countess(false), $"the keep's night was lost ({_mode}, {at})");
            else SotorBloodPathFlow.Slain("sotor_vp2_die_elder", () => CampaignBehaviors.SotorMentorHeroes.Elder(false), $"the keep's night was lost ({_mode}, {at})");
            SotorLog.Info($"Countess's night ({_mode}): the player fell ({at}); the Path of Blood ends with you.");
        }

        private void Kill(Agent a, string who)
        {
            if (a == null || !a.IsActive()) return;
            try
            {
                a.SetMortalityState(Agent.MortalityState.Mortal);
                var blow = new Blow(_player != null ? _player.Index : a.Index)
                {
                    DamageType = DamageTypes.Cut,
                    BaseMagnitude = 10000f,
                    GlobalPosition = a.Position,
                    DamagedPercentage = 1f,
                };
                a.Die(blow, Agent.KillInfo.Invalid);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Countess's night: {who} could not be slain ({ex.GetType().Name}): {ex.Message}; taken away instead.");
                try { a.FadeOut(true, false); } catch { }
            }
        }

        private static void WalkTo(Agent agent, Vec3 to)
        {
            try
            {
                if (agent == null || !agent.IsActive()) return;
                var pos = new WorldPosition(Mission.Current.Scene, UIntPtr.Zero, to, false);
                agent.SetScriptedPosition(ref pos, false, Agent.AIScriptedFrameFlags.NoAttack | Agent.AIScriptedFrameFlags.DoNotRun);
            }
            catch { }
        }

        private static void PlayAct(Agent agent, string action)
        {
            if (agent == null || !agent.IsActive()) return;
            try { agent.SetActionChannel(0, ActionIndexCache.Create(action), true, (AnimFlags)0, 0f, 1f, -0.2f, 0.4f, 0f, false, -0.2f, 0, true); }
            catch { }
        }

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
    }
}
