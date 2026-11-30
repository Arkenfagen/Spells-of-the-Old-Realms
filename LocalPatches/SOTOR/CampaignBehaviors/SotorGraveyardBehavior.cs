using System;
using System.Collections.Generic;
using SOTOR.AbilitySystem;
using SOTOR.Extensions;
using Helpers;
#if BL13
using SotorSpawnLogic = TaleWorlds.MountAndBlade.MissionAgentSpawnLogic;
#else
using SotorSpawnLogic = TaleWorlds.MountAndBlade.DefaultBattleMissionAgentSpawnLogic;
#endif
using SandBox;
using SandBox.Missions.MissionLogics;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Encounters;
using TaleWorlds.CampaignSystem.GameMenus;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.TroopSuppliers;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.Missions.Handlers;
using TaleWorlds.MountAndBlade.Source.Missions;
using TaleWorlds.MountAndBlade.Source.Missions.Handlers.Logic;
using TaleWorlds.ObjectSystem;

namespace SOTOR.CampaignBehaviors
{

    public class SotorGraveyardBehavior : CampaignBehaviorBase
    {
        public const string GraveyardScene = "sotor_graveyard_01_atmo_w_night";

        public const string NightAtmosphere = "sotor_graveyard_night";
        private const string RaisedTroopId = "sotor_skeleton";

        private const int MaxDefenderTroops = 5;

        private CharacterObject _skeleton;
        private CampaignTime _startWaitTime = CampaignTime.Zero;
        private Settlement _currentSettlement;
        private MobileParty _watchParty;
        private bool _isMissionStarted;

        private System.Collections.Generic.HashSet<CharacterObject> _selectedDefenders;

        public override void RegisterEvents()
        {
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, Initialize);

            CampaignEvents.OnAfterSessionLaunchedEvent.AddNonSerializedListener(this, AddMenuOptions);
            CampaignEvents.HourlyTickPartyEvent.AddNonSerializedListener(this, HourlyPartyTick);
            CampaignEvents.OnPlayerBattleEndEvent.AddNonSerializedListener(this, OnBattleEnded);
        }

        public override void SyncData(IDataStore dataStore) { }

        private void AddMenuOptions(CampaignGameStarter starter)
        {
            starter.AddGameMenuOption("town", "sotor_graveyard",
                SotorText.Rendered("sotor_graveyard_menu_goto"),
                GraveyardAccessCondition,
                args => GameMenu.SwitchToMenu("sotor_graveyard"),

                false, SotorMenuOrder.After("town", SotorMenuOrder.TownRecruitTroops), false);

            starter.AddGameMenuOption("village", "sotor_graveyard",
                SotorText.Rendered("sotor_graveyard_menu_goto"),
                GraveyardAccessCondition,
                args => GameMenu.SwitchToMenu("sotor_graveyard"),

                false, SotorMenuOrder.After("village", SotorMenuOrder.TownRecruitTroops), false);
        }

        private void Initialize(CampaignGameStarter starter)
        {
            starter.AddGameMenu("sotor_graveyard", "{SOTOR_GRAVEYARD_INTRODUCTION}",
                args =>
                {
                    args.MenuTitle = SotorText.GetObject("sotor_graveyard_title");
                    var intro = SotorText.GetObject("sotor_graveyard_intro");
                    intro.SetTextVariable("SETTLEMENT_NAME", Settlement.CurrentSettlement?.Name
                                          ?? SotorText.GetObject("sotor_graveyard_settlement_fallback"));
                    MBTextManager.SetTextVariable("SOTOR_GRAVEYARD_INTRODUCTION", intro, false);
                },
                GameMenu.MenuOverlayType.SettlementWithCharacters);

            starter.AddGameMenuOption("sotor_graveyard", "sotor_raise_dead_attempt",
                SotorText.Rendered("sotor_graveyard_opt_raise"),
                RaiseDeadAttemptCondition,
                args => GameMenu.SwitchToMenu("sotor_raising_dead"),
                false, -1, false);

            starter.AddGameMenuOption("sotor_graveyard", "sotor_dark_rite",
                SotorText.Rendered("sotor_rite_opt"),
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.Submenu;
                    if (GetBestRaiser() == null || Settlement.CurrentSettlement.IsUnderSiege) return false;
                    if (!AltarHere()) return false;
                    return SotorDarkRite.RiteOption(args);
                },
                args => SotorDarkRite.OpenAltar(SotorDarkRite.BatchSizeFor(false), StartRite),
                false, -1, false);

            starter.AddGameMenuOption("sotor_graveyard", "sotor_feed",
                SotorText.Rendered("sotor_feed_opt"),
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.Submenu;
                    if (!SotorMythicHooks.CanFeed(Hero.MainHero) || Settlement.CurrentSettlement.IsUnderSiege) return false;
                    bool any = SotorDarkRite.HasOffering();
                    return MenuHelper.SetOptionProperties(args, any, !any, SotorText.GetObject("sotor_rite_need_prisoners"));
                },
                args => SotorDarkRite.OpenAltar(SotorDarkRite.BatchSizeFor(false), StartFeeding, SotorDarkRite.RiteKind.Feeding),
                false, -1, false);

            starter.AddGameMenuOption("sotor_graveyard", "sotor_dark_rite_lord",
                SotorText.Rendered("sotor_rite_lord_opt"),
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.Submenu;
                    if (GetBestRaiser() == null || Settlement.CurrentSettlement.IsUnderSiege) return false;
                    if (!AltarHere()) return false;
                    return SotorDarkRite.LordOption(args, GetBestRaiser());
                },
                args => SotorDarkRite.ChooseLord(lord =>
                    SotorDarkRite.SacrificeLord(lord, Settlement.CurrentSettlement?.StringId, () => GameMenu.SwitchToMenu("sotor_graveyard"))),
                false, -1, false);

            starter.AddWaitGameMenu("sotor_dark_rite_wait",
                "{SOTOR_RITE_WAIT}",
                args =>
                {
                    MBTextManager.SetTextVariable("SOTOR_RITE_WAIT",
                        SotorText.GetObject(_run?.Kind == SotorDarkRite.RiteKind.Feeding ? "sotor_feed_wait" : "sotor_rite_wait_chant"), false);
                    _startWaitTime = CampaignTime.Now;
                    PlayerEncounter.Current.IsPlayerWaiting = true;

                    args.MenuContext.GameMenu.SetTargetedWaitingTimeAndInitialProgress(_run?.Hours ?? 1f, 0f);
                    args.MenuContext.GameMenu.StartWait();
                },
                null,
                DarkRiteConsequence,
                DarkRiteTick,
                GameMenu.MenuAndOptionType.WaitMenuShowProgressAndHoursOption,
                GameMenu.MenuOverlayType.SettlementWithCharacters,
                1f);

            starter.AddGameMenuOption("sotor_dark_rite_wait", "sotor_dark_rite_leave",
                SotorText.Rendered("sotor_graveyard_opt_leave"),
                args => { args.optionLeaveType = GameMenuOption.LeaveType.Leave; return true; },
                args =>
                {

                    FinishRite("you left");
                    PlayerEncounter.Current.IsPlayerWaiting = false;
                    args.MenuContext.GameMenu.EndWait();
                    GameMenu.SwitchToMenu("sotor_graveyard");
                },
                true, -1, false);

            starter.AddGameMenuOption("sotor_graveyard", "sotor_graveyard_leave",
                SotorText.Rendered("sotor_graveyard_opt_leave"),
                args => { args.optionLeaveType = GameMenuOption.LeaveType.Leave; return true; },
                args => GameMenu.SwitchToMenu(ParentSettlementMenu()),
                true, -1, false);

            starter.AddWaitGameMenu("sotor_raising_dead",
                SotorText.Rendered("sotor_graveyard_raise_result"),
                args =>
                {
                    _startWaitTime = CampaignTime.Now;
                    PlayerEncounter.Current.IsPlayerWaiting = true;
                    args.MenuContext.GameMenu.StartWait();
                },
                null,
                RaisingDeadConsequence,
                RaisingDeadTick,
                GameMenu.MenuAndOptionType.WaitMenuShowProgressAndHoursOption,
                GameMenu.MenuOverlayType.SettlementWithCharacters,
                8f);

            starter.AddGameMenuOption("sotor_raising_dead", "sotor_raising_dead_leave",
                SotorText.Rendered("sotor_graveyard_opt_leave"),
                args => { args.optionLeaveType = GameMenuOption.LeaveType.Leave; return true; },
                args =>
                {

                    PlayerEncounter.Current.IsPlayerWaiting = false;
                    args.MenuContext.GameMenu.EndWait();
                    args.MenuContext.GameMenu.SetProgressOfWaitingInMenu(0f);
                    GameMenu.SwitchToMenu("sotor_graveyard");
                },
                true, -1, false);

            starter.AddGameMenu("sotor_graveyard_interrupt", "{SOTOR_GRAVEYARD_INTERRUPT}",
                args =>
                {
                    args.MenuTitle = SotorText.GetObject("sotor_graveyard_caught_title");
                    MBTextManager.SetTextVariable("SOTOR_GRAVEYARD_INTERRUPT",
                        SotorText.GetObject("sotor_graveyard_caught_body"), false);
                    CalculateAndApplyCrimeRatingChange();
                    if (_riteCaught)
                    {
                        RiteCaughtRelations();
                        FinishRite("caught");
                    }
                },
                GameMenu.MenuOverlayType.SettlementWithCharacters);

            starter.AddGameMenuOption("sotor_graveyard_interrupt", "sotor_interrupt_battle",
                SotorText.Rendered("sotor_graveyard_opt_defend"),
                args =>
                {
                    if (!Hero.MainHero.IsWounded) { args.optionLeaveType = GameMenuOption.LeaveType.DefendAction; return true; }
                    return false;
                },
                args => OpenCompanionSelection(args),
                false, -1, false);

            starter.AddGameMenuOption("sotor_graveyard_interrupt", "sotor_interrupt_surrender",
                SotorText.Rendered("sotor_graveyard_opt_surrender"),
                args => { args.optionLeaveType = GameMenuOption.LeaveType.LeaveTroopsAndFlee; return true; },
                args =>
                {
                    PlayerEncounter.Current.IsPlayerWaiting = false;
                    PlayerEncounter.Finish(false);

                    var prison = PrisonSettlementFor(Settlement.CurrentSettlement);
                    if (prison != null) TakePrisonerAction.Apply(prison.Party, Hero.MainHero);
                },
                true, -1, false);

            _skeleton = MBObjectManager.Instance.GetObject<CharacterObject>(RaisedTroopId);
        }

        private static bool AltarHere() => Settlement.CurrentSettlement?.IsTown == true;

        private bool GraveyardAccessCondition(MenuCallbackArgs args)
        {

            args.optionLeaveType = GameMenuOption.LeaveType.Mission;
            if (!SotorSettings.EnableSkeletonArmies) return false;
            var settlement = Settlement.CurrentSettlement;
            if (settlement == null) return false;
            if (!settlement.IsTown && !settlement.IsVillage) return false;

            bool disabled = false;
            TextObject disabledText = SotorText.GetObject("sotor_graveyard_gates_closed");

            bool canAccess = settlement.IsVillage
                || Campaign.Current.Models.SettlementAccessModel.CanMainHeroAccessLocation(
                    settlement, "center", out disabled, out disabledText);
            if (canAccess)
                canAccess = (GetBestRaiser() != null || SotorMythicHooks.WantsGraveyard(settlement)) && !settlement.IsUnderSiege;
            return MenuHelper.SetOptionProperties(args, canAccess, disabled, disabledText);
        }

        private bool RaiseDeadAttemptCondition(MenuCallbackArgs args)
        {
            if (GetBestRaiser() != null && !Settlement.CurrentSettlement.IsUnderSiege)
            {
                args.optionLeaveType = GameMenuOption.LeaveType.Wait;
                return true;
            }
            return false;
        }

        private void RaisingDeadConsequence(MenuCallbackArgs args)
        {
            PlayerEncounter.Current.IsPlayerWaiting = false;
            args.MenuContext.GameMenu.EndWait();
            args.MenuContext.GameMenu.SetProgressOfWaitingInMenu(0f);
            GameMenu.SwitchToMenu("sotor_graveyard");
        }

        private void RaisingDeadTick(MenuCallbackArgs args, CampaignTime dt)
        {
            if (Settlement.CurrentSettlement.IsUnderSiege) { InterruptWaitSiege(args); return; }

            float progress = args.MenuContext.GameMenu.Progress;
            int elapsedHours = (int)_startWaitTime.ElapsedHoursUntilNow;
            if (elapsedHours <= 0) return;

            args.MenuContext.GameMenu.SetProgressOfWaitingInMenu(elapsedHours * 0.125f);
            if (args.MenuContext.GameMenu.Progress != progress)
            {
                if (_skeleton != null && MobileParty.MainParty.MemberRoster.TotalManCount <= MobileParty.MainParty.Party.PartySizeLimit)
                {
                    Hero raiser = GetBestRaiser() ?? Hero.MainHero;
                    int tier = Math.Max(1, (int)SotorSpellcraftHelper.GetCastingLevel(raiser));

                    int perLevel = Settlement.CurrentSettlement.IsVillage ? 1 : 2;
                    int raised = perLevel * tier;
                    MobileParty.MainParty.MemberRoster.AddToCounts(_skeleton, raised, false, 0, 0, true, -1);
                    NotifyRaised(raiser, raised);
                }

                if (MBRandom.RandomFloatRanged(0f, 1f) > 0.95f
                    && Settlement.CurrentSettlement != null
                    && Settlement.CurrentSettlement.OwnerClan != Clan.PlayerClan)
                {
                    InterruptWait(args);
                }
            }
        }

        private void OpenCompanionSelection(MenuCallbackArgs args)
        {

            var heroesRoster = TroopRoster.CreateDummyTroopRoster();
            heroesRoster.AddToCounts(CharacterObject.PlayerCharacter, 1);
            foreach (var el in MobileParty.MainParty.MemberRoster.GetTroopRoster())
            {
                var c = el.Character;
                if (c != null && !c.IsPlayerCharacter && c.IsHero) heroesRoster.AddToCounts(c, 1);
            }

            var initial = TroopRoster.CreateDummyTroopRoster();
            initial.AddToCounts(CharacterObject.PlayerCharacter, 1);
            int companions = 0;
            foreach (var el in heroesRoster.GetTroopRoster())
            {
                var c = el.Character;
                if (c == null || c.IsPlayerCharacter) continue;
                if (1 + companions >= MaxDefenderTroops) break;
                initial.AddToCounts(c, 1);
                companions++;
            }

            Func<CharacterObject, bool> canChange = c => !c.IsPlayerCharacter && c.IsHero;
            Action<TroopRoster> onDone = OnCompanionSelectionDone;
            InvokeOpenTroopSelection(args.MenuContext, heroesRoster, initial, canChange, onDone, MaxDefenderTroops, 1);
        }

        public static void InvokeOpenTroopSelection(object menuContext, TroopRoster fullRoster,
            TroopRoster initial, Func<CharacterObject, bool> canChange, Action<TroopRoster> onDone,
            int maxSel, int minSel)
        {
            try
            {
                var mi = menuContext.GetType().GetMethod("OpenTroopSelection");
                if (mi == null)
                {
                    SotorLog.Warn("OpenTroopSelection method not found — graveyard companion-select unavailable.");
                    return;
                }
                var ps = mi.GetParameters();
                var args = new object[ps.Length];

                args[0] = fullRoster;
                args[1] = initial;
                int idx = 2;

                if (ps[idx].ParameterType != typeof(Func<CharacterObject, bool>))
                {
                    args[idx] = null;
                    idx++;
                }
                args[idx++] = canChange;
                args[idx++] = onDone;
                args[idx++] = maxSel;
                if (idx < ps.Length) args[idx++] = minSel;

                for (int k = idx; k < ps.Length; k++)
                    args[k] = ps[k].HasDefaultValue ? ps[k].DefaultValue : (ps[k].ParameterType.IsValueType ? Activator.CreateInstance(ps[k].ParameterType) : null);
                mi.Invoke(menuContext, args);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"InvokeOpenTroopSelection failed: {ex.Message}");
            }
        }

        private void OnCompanionSelectionDone(TroopRoster selected)
        {
            _selectedDefenders = new System.Collections.Generic.HashSet<CharacterObject>();
            _selectedDefenders.Add(CharacterObject.PlayerCharacter);
            foreach (var el in selected.GetTroopRoster())
            {
                if (el.Character != null && el.Character.IsHero)
                    _selectedDefenders.Add(el.Character);
            }
            SetupBattle();
        }

        private void SetupBattle()
        {
            PlayerEncounter.Current.IsPlayerWaiting = false;
            _watchParty = SotorGraveyardNightWatchPartyComponent.CreateParty(Settlement.CurrentSettlement);
            _currentSettlement = Settlement.CurrentSettlement;
            PlayerEncounter.RestartPlayerEncounter(PartyBase.MainParty, _watchParty.Party, true);
            if (PlayerEncounter.Battle == null)
            {
                PlayerEncounter.StartBattle();
                PlayerEncounter.Update();
            }
            _isMissionStarted = true;
            OpenGraveyardBattleMission();
        }

        private Mission OpenGraveyardBattleMission()
        {
            var rec = SandBoxMissions.CreateSandBoxMissionInitializerRecord(GraveyardScene, "", false, (DecalAtlasGroup)0);
            rec.PlayingInCampaignMode = false;
            rec.AtmosphereOnCampaign = AtmosphereInfo.GetInvalidAtmosphereInfo();

            var mapEvent = MobileParty.MainParty.MapEvent;

            var defenderPriors = BuildDefenderPriorTroops(out int defenderPriorCount);

            SotorGraveyardFightMissionController.DefenderSpawnCap = defenderPriorCount;
            Hero atkLeader = mapEvent.AttackerSide.LeaderParty.LeaderHero;
            Hero defLeader = mapEvent.DefenderSide.LeaderParty.LeaderHero;
            var attackerLeaderName = atkLeader?.Name;
            var defenderLeaderName = defLeader?.Name;

            return MissionState.OpenNew("Battle", rec, mission =>
            {

                var suppliers = new IMissionTroopSupplier[]
                {
                    new PartyGroupTroopSupplier(mapEvent, BattleSideEnum.Defender, defenderPriors, null),
                    new PartyGroupTroopSupplier(mapEvent, BattleSideEnum.Attacker, null, null),
                };
                var list = new System.Collections.Generic.List<MissionBehavior>
                {
                    new SotorSpawnLogic(suppliers, BattleSideEnum.Defender, Mission.BattleSizeType.Battle),
                    new BattlePowerCalculationLogic(),
                    new BattleSpawnLogic("battle_set"),
                    new SotorGraveyardFightMissionController(),

                    new CampaignMissionComponent(),
                    new BattleAgentLogic(),
                    new MountAgentLogic(),
                    new MissionOptionsComponent(),
                    new BattleEndLogic(),
                    new MissionCombatantsLogic(
                        mapEvent.InvolvedParties, PartyBase.MainParty,
                        mapEvent.GetLeaderParty(BattleSideEnum.Defender),
                        mapEvent.GetLeaderParty(BattleSideEnum.Attacker),
                        Mission.MissionTeamAITypeEnum.FieldBattle, false),
                    new BattleObserverMissionLogic(),
                    new AgentHumanAILogic(),
                    new AgentVictoryLogic(),
                    new MissionAgentPanicHandler(),
                    new BattleMissionAgentInteractionLogic(),
                    new AgentMoraleInteractionLogic(),
                    new AssignPlayerRoleInTeamMissionController(true, false, false, null),
                    new BannerBearerLogic(),
                    new SandboxGeneralsAndCaptainsAssignmentLogic(attackerLeaderName, defenderLeaderName, null, null, false),
                    new EquipmentControllerLeaveLogic(),
                    new MissionHardBorderPlacer(),
                    new MissionBoundaryPlacer(),
                    new MissionBoundaryCrossingHandler(10f),
                    new HighlightsController(),
                    new BattleHighlightsController(),
                    new BattleDeploymentMissionController(false),
                    new BattleDeploymentHandler(false),
                };
                return list.ToArray();
            }, true, true);
        }

        private FlattenedTroopRoster BuildDefenderPriorTroops(out int count)
        {
            var roster = TroopRoster.CreateDummyTroopRoster();
            roster.AddToCounts(CharacterObject.PlayerCharacter, 1);
            count = 1;
            if (_selectedDefenders != null)
            {
                foreach (var c in _selectedDefenders)
                    if (c != null && !c.IsPlayerCharacter && c.IsHero) { roster.AddToCounts(c, 1); count++; }
            }
            return roster.ToFlattenedRoster();
        }

        private void OnBattleEnded(MapEvent mapevent)
        {
            if (_isMissionStarted && mapevent.WinningSide == mapevent.PlayerSide)
            {
                _isMissionStarted = false;
                _watchParty = null;
                _currentSettlement = null;
            }
        }

        private void HourlyPartyTick(MobileParty party)
        {
            if (party == _watchParty && _isMissionStarted)
            {
                _isMissionStarted = false;
                Settlement settlement = _currentSettlement ?? Town.AllTowns.GetRandomElementInefficiently().Settlement;

                if (Hero.MainHero.IsPrisoner && _watchParty.PrisonRoster.Contains(CharacterObject.PlayerCharacter))
                {
                    var prison = PrisonSettlementFor(settlement);
                    if (prison != null)
                        TransferPrisonerAction.Apply(CharacterObject.PlayerCharacter, _watchParty.Party, prison.Party);
                    else
                        EndCaptivityAction.ApplyByEscape(Hero.MainHero);
                }
                DestroyPartyAction.ApplyForDisbanding(_watchParty, settlement);
                _watchParty = null;
                _currentSettlement = null;
            }
        }

        private void NotifyRaised(Hero raiser, int count)
        {
            if (count <= 0) return;
            var msg = SotorText.GetObject("sotor_graveyard_raised_more");
            msg.SetTextVariable("COUNT", count);
            InformationManager.DisplayMessage(new InformationMessage(msg.ToString()));

            var settlement = Settlement.CurrentSettlement;
            if (settlement != null && _skeleton != null)
            {
                using (SotorGraveyardRecruitTextPatch.Scope())
                    CampaignEventDispatcher.Instance.OnTroopRecruited(raiser, settlement, null, _skeleton, count);
            }
        }

        private void SwitchToMenuIfThereIsAnInterrupt(string currentMenuId)
        {
            string genericStateMenu = Campaign.Current.Models.EncounterGameMenuModel.GetGenericStateMenu();
            if (genericStateMenu != currentMenuId)
            {
                if (!string.IsNullOrEmpty(genericStateMenu)) GameMenu.SwitchToMenu(genericStateMenu);

                else if (PlayerEncounter.Current != null && Settlement.CurrentSettlement != null) GameMenu.SwitchToMenu(ParentSettlementMenu());
                else GameMenu.ExitToLast();
            }
        }

        private static string ParentSettlementMenu()
        {
            string stateMenu = Campaign.Current?.Models?.EncounterGameMenuModel?.GetGenericStateMenu();
            if (!string.IsNullOrEmpty(stateMenu))
            {
                return stateMenu;
            }

            return Settlement.CurrentSettlement != null && Settlement.CurrentSettlement.IsVillage ? "village" : "town";
        }

        private static Settlement PrisonSettlementFor(Settlement settlement)
        {
            if (settlement == null) return null;
            if (settlement.IsTown || settlement.IsCastle) return settlement;
            if (settlement.IsVillage)
            {
                var bound = settlement.Village?.Bound;
                if (bound != null && (bound.IsTown || bound.IsCastle)) return bound;
                return null;
            }
            return null;
        }

        private void InterruptWait(MenuCallbackArgs args)
        {
            PlayerEncounter.Current.IsPlayerWaiting = false;
            args.MenuContext.GameMenu.EndWait();
            args.MenuContext.GameMenu.SetProgressOfWaitingInMenu(0f);
            GameMenu.SwitchToMenu("sotor_graveyard_interrupt");
        }

        private void InterruptWaitSiege(MenuCallbackArgs args)
        {
            PlayerEncounter.Current.IsPlayerWaiting = false;
            args.MenuContext.GameMenu.EndWait();
            args.MenuContext.GameMenu.SetProgressOfWaitingInMenu(0f);
            GameMenu.SwitchToMenu(ParentSettlementMenu());
        }

        private SotorDarkRite.Run _run;
        private bool _riteCaught;

        private void StartRite(SotorDarkRite.Offering offering)
        {
            _riteCaught = false;
            _run = new SotorDarkRite.Run(offering, SotorDarkRite.BatchSizeFor(false), GetBestRaiser() ?? Hero.MainHero, Settlement.CurrentSettlement?.StringId);
            if (_run.IsEmpty)
            {
                FinishRite("too few");
                return;
            }
            GameMenu.SwitchToMenu("sotor_dark_rite_wait");
        }

        private void StartFeeding(SotorDarkRite.Offering offering)
        {
            _riteCaught = false;
            _run = new SotorDarkRite.Run(offering, SotorDarkRite.BatchSizeFor(false), Hero.MainHero, Settlement.CurrentSettlement?.StringId,
                SotorDarkRite.RiteKind.Feeding);
            if (_run.IsEmpty)
            {
                FinishRite("too few");
                return;
            }
            GameMenu.SwitchToMenu("sotor_dark_rite_wait");
        }

        private void DarkRiteTick(MenuCallbackArgs args, CampaignTime dt)
        {
            if (Settlement.CurrentSettlement.IsUnderSiege)
            {
                FinishRite("siege");
                InterruptWaitSiege(args);
                return;
            }
            if (_run == null)
            {

                args.MenuContext.GameMenu.SetProgressOfWaitingInMenu(1f);
                return;
            }
            float progress = args.MenuContext.GameMenu.Progress;
            int elapsedHours = (int)_startWaitTime.ElapsedHoursUntilNow;
            if (elapsedHours <= 0) return;
            float now = _run.ProgressAt(elapsedHours);
            args.MenuContext.GameMenu.SetProgressOfWaitingInMenu(now);
            if (args.MenuContext.GameMenu.Progress == progress) return;

            bool safeInLair = _run.Kind == SotorDarkRite.RiteKind.Feeding && SotorMythicHooks.IsLair(Settlement.CurrentSettlement);
            bool watched = Settlement.CurrentSettlement != null && Settlement.CurrentSettlement.OwnerClan != Clan.PlayerClan && !safeInLair;
            float roll = MBRandom.RandomFloat;

            SotorLog.Debug($"Dark rite watch, hour {elapsedHours} at {Settlement.CurrentSettlement?.StringId}: "
                           + (watched ? $"roll {roll:0.000}, caught below 0.050 -> {(roll < 0.05f ? "CAUGHT" : "unseen")}" : "your own clan's town (or your lair): never watched") + ".");
            if (watched && roll < 0.05f)
            {
                _riteCaught = true;
                SotorLog.Info($"Dark rite at {Settlement.CurrentSettlement.StringId}: caught after {elapsedHours} hour(s), "
                              + $"{_run.Next} of {_run.Batches.Count} batch(es) done.");
                InterruptWait(args);
                return;
            }
            _run.SacrificeUpTo(now, GetBestRaiser() ?? Hero.MainHero);

            if (_run.PartyFull) args.MenuContext.GameMenu.SetProgressOfWaitingInMenu(1f);
        }

        private void DarkRiteConsequence(MenuCallbackArgs args)
        {
            PlayerEncounter.Current.IsPlayerWaiting = false;
            args.MenuContext.GameMenu.EndWait();
            args.MenuContext.GameMenu.SetProgressOfWaitingInMenu(0f);
            _run?.SacrificeUpTo(1f, GetBestRaiser() ?? Hero.MainHero);
            FinishRite(_run?.PartyFull == true ? "the party is full" : "done");
            GameMenu.SwitchToMenu("sotor_graveyard");
        }

        private void FinishRite(string why)
        {
            _run?.Finish(why);
            _run = null;
        }

        private void RiteCaughtRelations()
        {
            var s = Settlement.CurrentSettlement;
            _riteCaught = false;
            if (s == null) return;
            try
            {
                Hero owner = s.OwnerClan?.Leader;
                if (owner != null && owner != Hero.MainHero) ChangeRelationAction.ApplyPlayerRelation(owner, -5, true, true);
                foreach (Hero notable in s.Notables)
                {
                    if (notable != null && notable.IsAlive) ChangeRelationAction.ApplyPlayerRelation(notable, -3, false, false);
                }
                SotorLog.Info($"Dark rite at {s.StringId}: caught; relations lost with the owner (5) and {s.Notables.Count} notable(s) (3 each).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Dark rite: relation hits failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void CalculateAndApplyCrimeRatingChange()
        {
            float delta = 0f;
            float crime = Settlement.CurrentSettlement.MapFaction.MainHeroCrimeRating;
            if (crime < 30f) delta = 30f - crime + 5f;
            else if (crime < 65f) delta = Math.Min(20f, 65f - crime - 5f);
            else delta = 20f;
            if (delta > 0f)
                ChangeCrimeRatingAction.Apply(Settlement.CurrentSettlement.MapFaction, delta, true);
        }

        private static Hero GetBestRaiser()
        {
            var party = Hero.MainHero?.PartyBelongedTo;
            if (party == null) return null;
            Hero best = null; int bestSkill = -1;
            foreach (var element in party.MemberRoster.GetTroopRoster())
            {
                var hero = element.Character?.HeroObject;
                if (hero == null || !CanRaiseDead(hero)) continue;
                int skill = SpellcraftOf(hero);
                if (skill > bestSkill) { bestSkill = skill; best = hero; }
            }
            return best;
        }

        private static bool CanRaiseDead(Hero hero)
        {
            var info = hero?.GetExtendedInfo();
            if (info == null || !info.HasLore(SotorLores.LoreOfNecromancy)) return false;
            return info.HasSpell("SummonSkeleton") || info.HasSpell("GraveCall");
        }

        private static int SpellcraftOf(Hero hero)
        {
            var skill = SotorSkills.Spellcraft;
            return skill != null ? hero.GetSkillValue(skill) : 0;
        }
    }
}
