using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using SandBox.CampaignBehaviors;
using SandBox.Conversation.MissionLogics;
using SandBox.Missions;
using SandBox.Missions.MissionLogics;
using SandBox.Missions.MissionLogics.Towns;
using TaleWorlds.MountAndBlade.Missions.Handlers;
using TaleWorlds.MountAndBlade.Source.Missions;
using TaleWorlds.MountAndBlade.Source.Missions.Handlers;
using SOTOR.CampaignBehaviors;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Encounters;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.Settlements.Locations;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    public static class SotorNativePrisonBreak
    {
        private static readonly FieldInfo PrisonerField = typeof(PrisonBreakCampaignBehavior).GetField("_prisonerHero", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly FieldInfo LaunchingField = typeof(PrisonBreakCampaignBehavior).GetField("_launchingPrisonBreakMission", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly MethodInfo EndedInternal = typeof(PrisonBreakCampaignBehavior).GetMethod("PrisonBreakEndedInternal", BindingFlags.NonPublic | BindingFlags.Instance);

        private static Hero _hero;
        private static Settlement _seat;
        private static string _scene;
        private static PrisonMap _map;
        private static int _tries;

        internal const string FullMission = "SotorPrisonBreakFull";
        internal static bool Extras = true;
        private static bool _fullRunning;

        internal static bool GuardsAreTheElders => Extras && (_fullOpening || _fullRunning);
        private static bool _fullOpening;

        internal static bool SpellsOn(Mission m)
        {
            try { return m != null && m.GetMissionBehavior<SotorNativePrisonBreakLogic>() != null; }
            catch { return false; }
        }

        internal static bool Opening { get; private set; }

        private static bool _awaitingTalk;

        internal static Hero Prisoner => _hero;

        internal static void Start(string mapId = null)
        {
            Hero h = SotorPrisonBreak.Spouse;
            Settlement seat = SotorTownMassacre.Seat();
            if (h == null || !h.IsAlive) { SotorLog.Warn("Native prison break: no spouse to free."); return; }
            if (seat?.Town == null) { SotorLog.Warn("Native prison break: no seat recorded (the wedding's city)."); return; }

            if (!Extras && !SotorBloodPath.Flag(CampaignBehaviors.SotorBloodEnd.KBriefed))
            {
                SotorBloodEndFlow.OpenAfterThisMission(CampaignBehaviors.SotorBloodEnd.OpenCountessTalk, "the Countess's plan before the prison");
                SotorLog.Info("Native prison break: the Countess's plan first (on the map).");
                return;
            }
            PrisonMap pm = PrisonMap.Find(mapId) ?? PrisonMap.Find(SotorPrisonBreak.QuestMap) ?? PrisonMap.All[0];
            _hero = h;
            _seat = seat;
            _scene = pm.Scene;
            _map = pm;
            if (InSeat())
            {
                OpenNow();
                return;
            }
            try
            {
                if (PlayerEncounter.Current != null) PlayerEncounter.Finish(true);
                MobileParty party = MobileParty.MainParty;
                if (party.CurrentSettlement != null) LeaveSettlementAction.ApplyForParty(party);
                party.Position = seat.GatePosition;
                party.IsCurrentlyAtSea = false;
                SotorLog.Info($"Native prison break: set down at {seat.Name}'s gate and in (native's prison break starts inside the town).");
                EncounterManager.StartSettlementEncounter(party, seat);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Native prison break: could not enter {seat.Name} ({ex.GetType().Name}): {ex.Message}");
                return;
            }
            _tries = 0;
            SotorNextFrame.Run(WaitForTheTown);
        }

        private static bool InSeat() =>
            Settlement.CurrentSettlement == _seat && PlayerEncounter.Current != null && LocationComplex.Current != null;

        private static void WaitForTheTown()
        {
            try
            {
                bool map = Mission.Current == null && Game.Current?.GameStateManager?.ActiveState is TaleWorlds.CampaignSystem.GameState.MapState;
                if (map && InSeat()) { OpenNow(); return; }

                if (map && _tries == 30 && PlayerEncounter.Current != null && PlayerEncounter.LocationEncounter == null
                    && PlayerEncounter.EncounterSettlement == _seat)
                {
                    SotorLog.Info($"Native prison break: {_seat.Name}'s menu made no location encounter; entering it (PlayerEncounter.EnterSettlement).");
                    PlayerEncounter.EnterSettlement();
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Native prison break: waiting for the town failed ({ex.GetType().Name}): {ex.Message}");
                return;
            }
            if (++_tries < 600) SotorNextFrame.Run(WaitForTheTown);
            else SotorLog.Warn($"Native prison break: never got inside {_seat?.Name} (current {Settlement.CurrentSettlement?.Name}, location complex {(LocationComplex.Current != null)}).");
        }

        private static void OpenNow()
        {
            Hero h = _hero;
            try
            {

                if (!h.IsPrisoner)
                {
                    TakePrisonerAction.Apply(_seat.Party, h);
                    SotorLog.Info($"Native prison break: {h.Name} is a prisoner in {_seat.Name}'s dungeon (prisoner: {h.IsPrisoner}).");
                }
                PrisonBreakCampaignBehavior pb = Campaign.Current.GetCampaignBehavior<PrisonBreakCampaignBehavior>();
                if (pb == null || PrisonerField == null || LaunchingField == null)
                {
                    SotorLog.Warn("Native prison break: native's PrisonBreakCampaignBehavior (or its fields) not found; nothing opened.");
                    return;
                }
                PrisonerField.SetValue(pb, h);
                LaunchingField.SetValue(pb, true);
                Location prison = LocationComplex.Current.GetLocationWithId("prison");
                if (prison == null) { SotorLog.Warn($"Native prison break: {_seat.Name} has no prison location."); return; }
                _awaitingTalk = false;
                if (Extras)
                {
                    _fullOpening = true;
                    SotorLog.Info($"Prison break (full): opening native's prison break, copied with ours on top, on {_scene} in {_seat.Name}'s prison for {h.Name}.");
                    OpenFull(_scene, prison, h.CharacterObject, _map);
                }
                else
                {
                    Opening = true;
                    SotorLog.Info($"Native prison break: opening native's own prison break on {_scene} in {_seat.Name}'s prison for {h.Name}.");
                    CampaignMission.OpenPrisonBreakMission(_scene, prison, h.CharacterObject);
                }
            }
            catch (Exception ex)
            {
                Opening = false;
                _fullOpening = false;
                SotorLog.Warn($"Native prison break: failed to open ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void OpenFull(string scene, Location location, CharacterObject prisoner, PrisonMap map)
        {
            MissionInitializerRecord rec = SandBox.SandBoxMissions.CreateSandBoxMissionInitializerRecord(scene, "prison_break", true, (TaleWorlds.Engine.DecalAtlasGroup)3);
            rec.DisableCorpseFadeOut = true;
            Mission m = MissionState.OpenNew(FullMission, rec, mission => new List<MissionBehavior>
            {
                new SotorPrisonNoTab(),
                new MissionOptionsComponent(),
                new CampaignMissionComponent(),
                new MissionBasicTeamLogic(),
                new BasicLeaveMissionLogic(),
                new LeaveMissionLogic(),
                new SandBoxMissionHandler(),
                new BattleAgentLogic(),
                new MissionAgentLookHandler(),
                new MissionAgentHandler(),
                new StealthAreaMissionLogic(),
                new MissionLocationLogic(location, "sp_prison_break"),
                new HeroSkillHandler(),
                new AgentHumanAILogic(),
                new MissionCrimeHandler(),
                new MissionFacialAnimationHandler(),
                new LocationItemSpawnHandler(),
                new PrisonBreakMissionController(prisoner),
                new CorpseDraggingMissionLogic(),
                new StealthFailCounterMissionLogic(),
                new VisualTrackerMissionBehavior(),
                new EquipmentControllerLeaveLogic(),
                new BattleSurgeonLogic(),
                new StealthPatrolPointMissionLogic(),

                new MissionConversationLogic(),
                new SotorNativePrisonBreakLogic(),
                new SotorPrisonBreakExtras(map),
            }.ToArray(), true, true);
            if (m != null) m.ForceNoFriendlyFire = true;
        }

        internal static bool IsOurs(Mission mission)
        {
            if (!Opening || mission == null) return false;
            try { return mission.GetMissionBehavior<PrisonBreakMissionController>() != null; }
            catch { return false; }
        }

        internal static void MissionMade(bool full)
        {
            Opening = false;
            _fullRunning = full;
            _fullOpening = false;
        }

        internal static void MissionEnded(bool escaped, bool slain)
        {
            _fullRunning = false;
            Extras = true;
            _awaitingTalk = escaped;
            CampaignBehaviors.SotorBloodEnd.DevastateSeat("the Elder's massacre, after the prison break");

            if (escaped && !slain) { SotorBloodKeepMission.KnightToRowan(storyPoint: true); SotorBloodKeepMission.HelmToRowan(); }
            if (slain) Slain();
            else if (!escaped)
            {
                SotorBloodPathFlow.Notice("sotor_vp2_pb_lost");
                SotorLog.Info("Native prison break: not out with her (native's menu follows); try again from the city's menu.");
            }
        }

        private static bool TalkNow()
        {
            if (!_awaitingTalk || _hero == null) return false;
            return CharacterObject.OneToOneConversationCharacter == _hero.CharacterObject;
        }

        internal static void AddDialogs(CampaignGameStarter s)
        {
            s.AddDialogLine("sotor_pbn_start", "start", "sotor_pbn_go", SotorText.Rendered("sotor_vp2_pbn_start"),
                TalkNow, null, 300, null);
            s.AddPlayerLine("sotor_pbn_go", "sotor_pbn_go", "close_window", SotorText.Rendered("sotor_vp2_pbn_go"),
                null, Rejoin, 300, null, null);
        }

        private static void Slain()
        {
            bool swapped = false;
            try
            {
                Settlement s = Settlement.CurrentSettlement;
                string menu = s == null ? null : s.IsTown ? "town" : s.IsCastle ? "castle" : null;
                if (menu != null)
                {
                    TaleWorlds.CampaignSystem.GameMenus.GameMenu.SwitchToMenu(menu);
                    swapped = true;
                }
            }
            catch (Exception ex) { SotorLog.Warn($"Native prison break: native's cell menu could not be swapped ({ex.GetType().Name}): {ex.Message}"); }
            if (swapped)
            {
                try
                {
                    PrisonBreakCampaignBehavior pb = Campaign.Current?.GetCampaignBehavior<PrisonBreakCampaignBehavior>();
                    if (pb != null) PrisonerField?.SetValue(pb, null);
                }
                catch { }
            }
            _awaitingTalk = false;
            SotorBloodPathFlow.Slain("sotor_vp2_die_prison", () => SotorMentorHeroes.Elder(false), "the prison break was lost (you fell)");
            SotorLog.Info($"Native prison break: you fell; {(swapped ? "native's cell menu swapped for the seat's" : "native's cell menu stays (no seat menu)")}, the Path of Blood ends with you.");
        }

        private static void Rejoin()
        {
            Hero h = _hero;
            _awaitingTalk = false;
            PrisonBreakCampaignBehavior pb = Campaign.Current?.GetCampaignBehavior<PrisonBreakCampaignBehavior>();
            try { if (pb != null) EndedInternal?.Invoke(pb, null); } catch (Exception ex) { SotorLog.Warn($"Native prison break: native's reward failed ({ex.GetType().Name})."); }
            try { if (h != null && h.IsPrisoner) EndCaptivityAction.ApplyByEscape(h, Hero.MainHero, false); } catch (Exception ex) { SotorLog.Warn($"Native prison break: her captivity could not end ({ex.GetType().Name}): {ex.Message}"); }
            try { if (h != null && h.HeroState != Hero.CharacterStates.Active) h.ChangeState(Hero.CharacterStates.Active); } catch { }
            try { if (pb != null) PrisonerField?.SetValue(pb, null); } catch { }
            SotorPrisonBreak.FreeTheSpouse(h);
            _hero = null;
        }
    }

    public sealed class SotorPrisonNoTab : MissionLogic
    {
        private float _saidAt = -10f;

        public override TaleWorlds.Library.InquiryData OnEndMissionRequest(out bool canLeave)
        {
            canLeave = Agent.Main == null || !Agent.Main.IsActive();
            if (!canLeave && Mission.CurrentTime - _saidAt > 3f)
            {
                _saidAt = Mission.CurrentTime;
                MBInformationManager.AddQuickInformation(GameTexts.FindText("str_can_not_retreat"));
            }
            return null;
        }
    }

    public sealed class SotorNativePrisonBreakLogic : MissionLogic
    {
        private static readonly FieldInfo CounterFailedField = typeof(PrisonBreakMissionController).GetField("_missionFailedByStealthCounter", BindingFlags.NonPublic | BindingFlags.Instance);

        public override void AfterStart()
        {
            base.AfterStart();
            bool full = Mission.GetMissionBehavior<SotorPrisonBreakExtras>() != null;
            SotorNativePrisonBreak.MissionMade(full);
            SotorLog.Info($"Native prison break: the mission is up on {Mission.SceneName} for {SotorNativePrisonBreak.Prisoner?.Name} ({(full ? "the full version" : "native's own")}).");
        }

        protected override void OnEndMission()
        {
            base.OnEndMission();
            bool youUp = Agent.Main != null && Agent.Main.IsActive();
            bool herUp = false;
            Hero h = SotorNativePrisonBreak.Prisoner;
            try
            {
                foreach (Agent a in Mission.Agents)
                    if (a != null && a.IsActive() && h != null && a.Character == h.CharacterObject) { herUp = true; break; }
            }
            catch { }

            bool escaped = youUp && herUp && Mission.GetMissionBehavior<SandBox.Missions.StealthFailCounterMissionLogic>() == null;

            bool counterFailed = false;
            try
            {
                var c = Mission.GetMissionBehavior<PrisonBreakMissionController>();
                if (c != null && CounterFailedField != null) counterFailed = (bool)CounterFailedField.GetValue(c);
            }
            catch { }
            bool slain = !youUp || counterFailed;
            SotorLog.Info($"Native prison break: the mission ends (you up: {youUp}, {h?.Name} up: {herUp}, counter failed: {counterFailed}; escaped: {escaped}, slain: {slain}).");
            SotorNativePrisonBreak.MissionEnded(escaped, slain);
        }
    }
}
