using System;
using System.Linq;
using Helpers;
using SOTOR.AbilitySystem;
using SOTOR.AbilitySystem.Missions;
using SOTOR.Items;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Encounters;
using TaleWorlds.CampaignSystem.GameMenus;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.SceneInformationPopupTypes;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.ObjectSystem;

namespace SOTOR.CampaignBehaviors
{

    public class SotorMythicMenusBehavior : CampaignBehaviorBase
    {
        public const int LairCost = 20000;
        public const float LairHours = 24f;
        public const float CoffinHours = 72f;

        private CampaignTime _waitStart;
        private string _raidSettlement;
        private MapEvent _raid;

        public override void RegisterEvents()
        {
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, AddMenus);
            CampaignEvents.OnAfterSessionLaunchedEvent.AddNonSerializedListener(this, AddOptions);
            CampaignEvents.MapEventStarted.AddNonSerializedListener(this, OnMapEventStarted);
            CampaignEvents.OnPlayerBattleEndEvent.AddNonSerializedListener(this, OnPlayerBattleEnded);

            CampaignEvents.HourlyTickEvent.AddNonSerializedListener(this, KeepSanctumVisible);

            CampaignEvents.OnHideoutDeactivatedEvent.AddNonSerializedListener(this, h =>
            {
                if (h != null && SotorMythicMenus.IsSanctum(h)) KeepSanctumVisible();
            });
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, _ => KeepSanctumVisible());
        }

        public override void SyncData(IDataStore dataStore) { }

        private static SotorMythicPathBehavior B => SotorMythicPathBehavior.Current;

        private static bool IsSanctum(Settlement s) => SotorMythicMenus.IsSanctum(s);
        private static bool IsLair(Settlement s) => SotorMythicMenus.IsLair(s);

        private void AddOptions(CampaignGameStarter starter)
        {

            starter.AddGameMenuOption("sotor_graveyard", "sotor_myth_mentor", "{SOTOR_MYTH_MENTOR_OPT}",
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.Mission;
                    var b = B;
                    if (b == null || b.Path == SotorPath.None) return false;

                    if (Settlement.CurrentSettlement?.IsTown != true) return false;

                    if (b.Path == SotorPath.Lich && !b.LichAtGraveyard) return false;

                    if (b.Path == SotorPath.Vampire && SotorBloodPath.AtLeast(SotorBloodPath.FeastDone)) return false;

                    string id = b.Path == SotorPath.Lich ? "sotor_myth_opt_enter_graveyard"
                        : b.Step == SotorPathStep.Called ? "sotor_myth_opt_answer" : "sotor_myth_opt_speak_blood";
                    MBTextManager.SetTextVariable("SOTOR_MYTH_MENTOR_OPT", SotorText.GetObject(id), false);
                    return true;
                },
                args => SotorMythicBaseMission.Open(B.Path == SotorPath.Lich ? SotorMythicBaseMission.GraveyardLich : SotorMythicBaseMission.GraveyardVampire),
                false, 0, false);

            starter.AddGameMenuOption("sotor_graveyard", "sotor_bp_house", SotorText.Rendered("sotor_vp2_opt_house"),
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.Mission;
                    return Settlement.CurrentSettlement?.IsTown == true && SotorBloodPath.HouseOpen
                           && SotorMythicPathBehavior.OnBloodPath(Hero.MainHero);
                },
                args => AbilitySystem.Missions.SotorVampireHouse.Open(),
                false, 0, false);

            starter.AddGameMenuOption("sotor_graveyard", "sotor_myth_lair_make", SotorText.Rendered("sotor_myth_opt_lair_make"),
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.Submenu;
                    var b = B;
                    var s = Settlement.CurrentSettlement;
                    if (b == null || s == null || !s.IsTown || b.Path != SotorPath.Vampire || b.Step != SotorPathStep.Accepted
                        || b.Stage != SotorMythicPathBehavior.BloodLair || !string.IsNullOrEmpty(b.LairId)) return false;
                    bool gold = Hero.MainHero.Gold >= LairCost;
                    var reason = SotorText.GetObject("sotor_myth_lair_no_gold");
                    reason.SetTextVariable("GOLD", LairCost);
                    return MenuHelper.SetOptionProperties(args, gold, !gold, reason);
                },
                args => AskMakeLair(),
                false, 1, false);

            starter.AddGameMenuOption("sotor_graveyard", "sotor_myth_lair_enter", SotorText.Rendered("sotor_myth_opt_lair_enter"),
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.Submenu;
                    return IsLair(Settlement.CurrentSettlement);
                },
                args => GameMenu.SwitchToMenu("sotor_lair"),
                false, 0, false);

            starter.AddGameMenuOption("hideout_place", "sotor_myth_sanctum_walk", SotorText.Rendered("sotor_myth_opt_sanctum_walk"),
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.Mission;
                    if (!IsSanctum(Settlement.CurrentSettlement)) return false;
                    var path = SotorMythicPathBehavior.Current;
                    if (path != null && path.LichAtGraveyard) args.IsEnabled = false;
                    return true;
                },
                args => SotorMythicBaseMission.Open(SotorMythicBaseMission.Sanctum),
                false, 0, false);

            starter.AddGameMenuOption("hideout_place", "sotor_myth_sanctum_wait", SotorText.Rendered("sotor_myth_opt_sanctum_wait"),
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.Wait;
                    return IsSanctum(Settlement.CurrentSettlement);
                },
                args => GameMenu.SwitchToMenu(SanctumWaitMenu),
                false, 1, false);

            InstallDrinkHook();

            SotorGravemootJuice.InstallUseHook();
        }

        private void AddMenus(CampaignGameStarter starter)
        {

            starter.AddGameMenu("sotor_lair", "{=!}{SOTOR_LAIR_TEXT}",
                args =>
                {
                    args.MenuTitle = SotorText.GetObject("sotor_myth_lair_title");
                    var t = SotorText.GetObject("sotor_myth_lair_intro");
                    t.SetTextVariable("TOWN", Settlement.CurrentSettlement?.Name ?? TextObject.GetEmpty());
                    MBTextManager.SetTextVariable("SOTOR_LAIR_TEXT", t, false);
                },
                GameMenu.MenuOverlayType.SettlementWithCharacters);
            starter.AddGameMenuOption("sotor_lair", "sotor_myth_lair_walk", SotorText.Rendered("sotor_myth_opt_lair_walk"),
                args => { args.optionLeaveType = GameMenuOption.LeaveType.Mission; return true; },
                args => SotorMythicBaseMission.Open(SotorMythicBaseMission.Lair), false, -1, false);

            starter.AddGameMenuOption("sotor_lair", "sotor_myth_coffin", SotorText.Rendered("sotor_myth_opt_coffin"),
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.Wait;
                    var b = B;
                    return b != null && b.Step == SotorPathStep.Accepted && b.Stage == SotorMythicPathBehavior.BloodCoffin;
                },
                args => AskCoffin(), false, -1, false);
            starter.AddGameMenuOption("sotor_lair", "sotor_myth_lair_leave", SotorText.Rendered("sotor_graveyard_opt_leave"),
                args => { args.optionLeaveType = GameMenuOption.LeaveType.Leave; return true; },
                args => GameMenu.SwitchToMenu("sotor_graveyard"), true, -1, false);

            starter.AddWaitGameMenu("sotor_myth_lair_work", SotorText.Rendered("sotor_myth_lair_work"),
                args =>
                {
                    _waitStart = CampaignTime.Now;
                    if (PlayerEncounter.Current != null) PlayerEncounter.Current.IsPlayerWaiting = true;
                    args.MenuContext.GameMenu.SetTargetedWaitingTimeAndInitialProgress(LairHours, 0f);
                    args.MenuContext.GameMenu.StartWait();
                },
                null,
                args =>
                {
                    EndWait(args);
                    var s = Settlement.CurrentSettlement;
                    B?.SetLair(s?.StringId);
                    var t = SotorText.GetObject("sotor_myth_lair_made");
                    t.SetTextVariable("TOWN", s?.Name ?? TextObject.GetEmpty());
                    SotorMentorDuel.Popup("sotor_myth_lair_title", null, t);
                    GameMenu.SwitchToMenu("sotor_lair");
                },
                LairWorkTick,
                GameMenu.MenuAndOptionType.WaitMenuShowProgressAndHoursOption,
                GameMenu.MenuOverlayType.SettlementWithCharacters,
                LairHours);
            starter.AddGameMenuOption("sotor_myth_lair_work", "sotor_myth_lair_work_leave", SotorText.Rendered("sotor_graveyard_opt_leave"),
                args => { args.optionLeaveType = GameMenuOption.LeaveType.Leave; return true; },
                args =>
                {
                    EndWait(args);
                    InformationManager.DisplayMessage(new InformationMessage(SotorText.Rendered("sotor_myth_lair_stopped"), Colors.Magenta));
                    GameMenu.SwitchToMenu("sotor_graveyard");
                },
                true, -1, false);

            starter.AddWaitGameMenu("sotor_myth_coffin_wait", SotorText.Rendered("sotor_myth_coffin_wait"),
                args =>
                {
                    _waitStart = CampaignTime.Now;
                    if (PlayerEncounter.Current != null) PlayerEncounter.Current.IsPlayerWaiting = true;
                    args.MenuContext.GameMenu.SetTargetedWaitingTimeAndInitialProgress(CoffinHours, 0f);
                    args.MenuContext.GameMenu.StartWait();
                },
                null,
                args =>
                {
                    EndWait(args);
                    SotorMythicTransform.RiseVampire();
                    SotorMentorDuel.Popup("sotor_myth_blood_risen_title", "sotor_myth_blood_risen");
                    GameMenu.SwitchToMenu("sotor_lair");
                },
                (args, dt) =>
                {
                    int hours = (int)_waitStart.ElapsedHoursUntilNow;
                    args.MenuContext.GameMenu.SetProgressOfWaitingInMenu(Math.Min(1f, hours / CoffinHours));
                },
                GameMenu.MenuAndOptionType.WaitMenuHideProgressAndHoursOption,
                GameMenu.MenuOverlayType.None,
                CoffinHours);

            starter.AddWaitGameMenu(SanctumWaitMenu, SotorText.Rendered("sotor_myth_sanctum_waiting"),
                args =>
                {
                    if (PlayerEncounter.Current != null) PlayerEncounter.Current.IsPlayerWaiting = true;
                    MobileParty.MainParty.SetMoveModeHold();
                },
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.Wait;
                    return true;
                },
                null,
                (args, dt) =>
                {
                    string state = Campaign.Current.Models.EncounterGameMenuModel.GetGenericStateMenu();
                    if (state == SanctumWaitMenu || state == "hideout_place") return;
                    if (!string.IsNullOrEmpty(state)) GameMenu.SwitchToMenu(state);
                    else GameMenu.ExitToLast();
                },
                GameMenu.MenuAndOptionType.WaitMenuHideProgressAndHoursOption);
            starter.AddGameMenuOption(SanctumWaitMenu, "sotor_myth_sanctum_stop_wait", SotorText.Rendered("sotor_myth_opt_sanctum_stop_wait"),
                args => { args.optionLeaveType = GameMenuOption.LeaveType.Leave; return true; },
                args =>
                {
                    if (PlayerEncounter.Current != null) PlayerEncounter.Current.IsPlayerWaiting = false;
                    GameMenu.SwitchToMenu("hideout_place");
                },
                true, -1, false);
        }

        private const string SanctumWaitMenu = "sotor_myth_sanctum_wait";

        [GameMenuInitializationHandler(SanctumWaitMenu)]
        private static void SanctumWaitBackground(MenuCallbackArgs args)
        {
            var hideout = Settlement.CurrentSettlement?.Hideout;
            if (hideout != null) args.MenuContext.SetBackgroundMeshName(hideout.WaitMeshName);
        }

        private static void EndWait(MenuCallbackArgs args)
        {
            if (PlayerEncounter.Current != null) PlayerEncounter.Current.IsPlayerWaiting = false;
            args.MenuContext.GameMenu.EndWait();
            args.MenuContext.GameMenu.SetProgressOfWaitingInMenu(0f);
        }

        private void AskMakeLair()
        {
            var s = Settlement.CurrentSettlement;
            if (s == null) return;
            var text = SotorText.GetObject("sotor_myth_lair_ask");
            text.SetTextVariable("TOWN", s.Name);
            text.SetTextVariable("GOLD", LairCost);
            InformationManager.ShowInquiry(new InquiryData(SotorText.Rendered("sotor_myth_lair_title"), text.ToString(), true, true,
                SotorText.Rendered("sotor_str_accept"), SotorText.Rendered("sotor_myth_not_yet"),
                () =>
                {
                    if (Hero.MainHero.Gold < LairCost) return;
                    GiveGoldAction.ApplyBetweenCharacters(Hero.MainHero, null, LairCost, true);
                    GameMenu.SwitchToMenu("sotor_myth_lair_work");
                }, null));
        }

        private void LairWorkTick(MenuCallbackArgs args, CampaignTime dt)
        {
            int hours = (int)_waitStart.ElapsedHoursUntilNow;
            float progress = args.MenuContext.GameMenu.Progress;
            args.MenuContext.GameMenu.SetProgressOfWaitingInMenu(Math.Min(1f, hours / LairHours));
            if (args.MenuContext.GameMenu.Progress == progress) return;
            var s = Settlement.CurrentSettlement;
            if (s == null || s.OwnerClan == Clan.PlayerClan || MBRandom.RandomFloat >= 0.04f) return;
            EndWait(args);
            try
            {
                ChangeCrimeRatingAction.Apply(s.MapFaction, 30f, true);
                Hero owner = s.OwnerClan?.Leader;
                if (owner != null && owner != Hero.MainHero) ChangeRelationAction.ApplyPlayerRelation(owner, -10, true, true);
                foreach (Hero notable in s.Notables)
                {
                    if (notable != null && notable.IsAlive) ChangeRelationAction.ApplyPlayerRelation(notable, -10, false, false);
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic menus: the lair's caught costs failed ({ex.GetType().Name}): {ex.Message}");
            }
            var t = SotorText.GetObject("sotor_myth_lair_caught");
            t.SetTextVariable("TOWN", s.Name);
            SotorMentorDuel.Popup("sotor_myth_lair_title", null, t);
            SotorLog.Info($"Mythic menus: seen making the lair at {s.StringId} after {hours} hour(s).");
            GameMenu.SwitchToMenu("sotor_graveyard");
        }

        private void AskCoffin()
        {
            InformationManager.ShowInquiry(new InquiryData(SotorText.Rendered("sotor_myth_coffin_title"), SotorText.Rendered("sotor_myth_coffin_ask"),
                true, true, SotorText.Rendered("sotor_myth_coffin_yes"), SotorText.Rendered("sotor_myth_not_yet"),
                () => GameMenu.SwitchToMenu("sotor_myth_coffin_wait"), null));
        }

        public static void SacrificeSpouse()
        {
            Hero spouse = Hero.MainHero.Spouse;
            if (spouse == null || !spouse.IsAlive) return;
            if (!spouse.CanDie(KillCharacterAction.KillCharacterActionDetail.Executed))
            {

                var refused = SotorText.GetObject("sotor_undead_refused");
                refused.SetTextVariable("NAME", spouse.Name);
                InformationManager.DisplayMessage(new InformationMessage(refused.ToString(), Colors.Magenta));
                return;
            }
            try
            {
                MBInformationManager.ShowSceneNotification(HeroExecutionSceneNotificationData.CreateForPlayerExecutingHero(spouse, () =>
                {
                    try
                    {
                        if (!spouse.IsAlive) return;
                        string name = spouse.Name.ToString();
                        B?.SetValue(SotorMythicPathBehavior.KSpouseFemale, spouse.IsFemale ? 1 : 2);
                        SotorUndeadLordsBehavior.EndPregnancy(spouse);
                        KillCharacterAction.ApplyByExecution(spouse, Hero.MainHero, true, false);
                        if (spouse.IsAlive)
                        {
                            SotorLog.Info($"Mythic menus: native refused to execute the spouse {name}.");
                            return;
                        }
                        B?.SetFlag(SotorMythicPathBehavior.KSpouseGiven, true);
                        B?.SetFlag(SotorMythicPathBehavior.KSpouseNoWedding, true);
                        B?.RefreshQuest();
                        SotorLog.Info($"Mythic menus: the spouse {name} was given to the phylactery (no wedding).");
                    }
                    catch (Exception ex)
                    {
                        SotorLog.Warn($"Mythic menus: the spouse's sacrifice failed ({ex.GetType().Name}): {ex.Message}");
                    }
                    try { GameMenu.SwitchToMenu("hideout_place"); } catch { }
                }));
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic menus: the execution scene failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static void Ascend()
        {
            var lich = SotorMentorDialogs.Lich;
            try
            {
                if (lich != null)
                {
                    MBInformationManager.ShowSceneNotification(new SotorLichExecutionScene(Hero.MainHero, lich, AfterAscension));
                    return;
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic menus: the ascension scene failed ({ex.GetType().Name}): {ex.Message}; rising without it.");
            }
            AfterAscension();
        }

        private static void AfterAscension()
        {
            SotorMythicTransform.RiseLich();

            try
            {
                GameMenu.SwitchToMenu("hideout_place");
            }
            catch
            {

            }
        }

        public const float SanctumClaimLootShare = 0.4f;
        public const float SanctumClaimHoardShare = 0.5f;
        public static MapEvent SanctumClaimFight { get; private set; }

        private void OnMapEventStarted(MapEvent mapEvent, PartyBase attacker, PartyBase defender)
        {
            try
            {
                _raid = null;
                _raidSettlement = null;
                if (mapEvent != null && mapEvent.IsPlayerMapEvent) SanctumClaimFight = null;
                var b = B;
                if (mapEvent == null || !mapEvent.IsPlayerMapEvent || b == null) return;

                if (b.Path != SotorPath.Lich || b.Step != SotorPathStep.Accepted || !string.IsNullOrEmpty(b.SanctumId)) return;
                Settlement s = mapEvent.MapEventSettlement ?? Settlement.CurrentSettlement;

                if (s == null || !s.IsHideout) return;
                if (SotorRestlessCryptBehavior.CanMakeBarrows && !SotorServant.IsHisBarrow(s)) return;
                _raid = mapEvent;
                _raidSettlement = s.StringId;
                SanctumClaimFight = mapEvent;
                SotorLog.Info($"Mythic menus: fighting for the barrow {s.StringId} while the Sanctum is to be claimed (its loot cut).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic menus: barrow fight check failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void OnPlayerBattleEnded(MapEvent mapEvent)
        {
            try
            {
                if (_raid == null || mapEvent != _raid || string.IsNullOrEmpty(_raidSettlement)) return;
                string id = _raidSettlement;
                _raid = null;
                _raidSettlement = null;
                if (!mapEvent.HasWinner || mapEvent.PlayerSide != mapEvent.WinningSide) return;
                var b = B;
                if (b == null || !string.IsNullOrEmpty(b.SanctumId)) return;
                Settlement s = Settlement.Find(id);

                var t = SotorText.GetObject("sotor_myth_sanctum_claimed");
                t.SetTextVariable("NAME", s?.Name?.CopyTextObject() ?? TextObject.GetEmpty());
                b.SetSanctum(id);

                KeepSanctumVisible();
                InformationManager.DisplayMessage(new InformationMessage(t.ToString(), Colors.Magenta));
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic menus: claiming the Sanctum failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void KeepSanctumVisible()
        {
            try
            {
                var b = B;
                if (b == null || string.IsNullOrEmpty(b.SanctumId)) return;
                Settlement s = Settlement.Find(b.SanctumId);
                if (s?.Hideout == null || !SotorMythicMenus.IsSanctum(s)) return;
                if (!SotorGameCompat.IsHideoutSpotted(s)) SotorGameCompat.SpotHideout(s);
                if (!s.IsVisible) s.IsVisible = true;
                SotorMythicMenus.NameSanctum(s);
            }
            catch
            {

            }
        }

        private static void InstallDrinkHook()
        {
            var isUsable = SotorInventoryUse.IsUsable;
            var use = SotorInventoryUse.Use;
            SotorInventoryUse.IsUsable = id =>
            {
                try
                {

                    if (IsDragonBlood(id) && IsPlainInventoryOpen()) return CanStillDrink();
                }
                catch
                {

                }
                return isUsable != null && isUsable(id);
            };
            SotorInventoryUse.Use = id =>
            {
                if (IsDragonBlood(id))
                {
                    Drink();
                    return;
                }
                use?.Invoke(id);
            };
        }

        private static bool IsDragonBlood(string id) => id != null && id.StartsWith(SotorPhylactery.DragonBloodId, StringComparison.Ordinal);

        private static bool CanStillDrink()
        {
            var b = B;
            if (b == null || Hero.MainHero == null) return false;
            if (b.Path != SotorPath.None || b.BloodClosed) return false;
            return !SotorMythicPathBehavior.OnLichPath(Hero.MainHero) && !SotorMythicPathBehavior.IsLich(Hero.MainHero);
        }

        private static bool IsPlainInventoryOpen()
        {
            return TaleWorlds.Core.GameStateManager.Current?.ActiveState is TaleWorlds.CampaignSystem.GameState.InventoryState state
                   && state.InventoryMode == InventoryScreenHelper.InventoryMode.Default;
        }

        private static void Drink()
        {
            var b = B;
            if (b == null) return;
            TextObject block = b.DrinkBlock(Hero.MainHero);
            if (block != null)
            {
                InformationManager.DisplayMessage(new InformationMessage(block.ToString(), Colors.Magenta));
                return;
            }
            InformationManager.ShowInquiry(new InquiryData(SotorText.Rendered("sotor_myth_seal_title"), SotorText.Rendered("sotor_myth_seal_drink"),
                true, true, SotorText.Rendered("sotor_myth_seal_yes_drink"), SotorText.Rendered("sotor_myth_not_yet"),
                () =>
                {
                    var item = MBObjectManager.Instance.GetObject<ItemObject>(SotorPhylactery.DragonBloodId);
                    var roster = MobileParty.MainParty?.ItemRoster;
                    if (item == null || roster == null || roster.GetItemNumber(item) <= 0) return;
                    roster.AddToCounts(item, -1);

                    SotorDarkRite.PlayFeedSound();
                    SotorLog.Info("Mythic menus: the main hero drank the Dragon Blood.");
                    B?.OnDrank();
                }, null));
        }
    }

    public static class SotorMythicMenus
    {
        private static SotorMythicPathBehavior B => SotorMythicPathBehavior.Current;

        public static bool IsSanctum(Settlement s)
        {
            var b = B;
            return s != null && b != null && !string.IsNullOrEmpty(b.SanctumId) && s.StringId == b.SanctumId
                   && SotorMythicPathBehavior.OnLichPath(Hero.MainHero);
        }

        private const string SanctumNameId = "sotor_myth_sanctum_name";

        public static void NameSanctum(Settlement s)
        {
            if (s?.Party == null) return;
            TextObject name = SotorText.GetObject(SanctumNameId);
            if (!TextObject.IsNullOrEmpty(s.Party.CustomName) && s.Party.CustomName.Value == name.Value) return;
            s.Party.SetCustomName(name);
            s.Party.SetVisualAsDirty();
        }

        public static void UnnameSanctum(string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            Settlement s = Settlement.Find(id);
            if (s?.Party == null || TextObject.IsNullOrEmpty(s.Party.CustomName)) return;
            if (s.Party.CustomName.Value != SotorText.GetObject(SanctumNameId).Value) return;
            s.Party.SetCustomName(null);
            s.Party.SetVisualAsDirty();
        }

        public static bool IsLair(Settlement s)
        {
            var b = B;
            return s != null && b != null && !string.IsNullOrEmpty(b.LairId) && s.StringId == b.LairId
                   && SotorMythicPathBehavior.OnBloodPath(Hero.MainHero);
        }

        public static bool WantsGraveyard(Settlement s)
        {
            var b = B;
            if (b == null || s == null || b.Path == SotorPath.None) return false;
            if (b.Step == SotorPathStep.Called) return true;
            if (b.Path == SotorPath.Lich) return string.IsNullOrEmpty(b.SanctumId);
            return true;
        }
    }
}
