using System;
using SOTOR.AbilitySystem;
using SOTOR.Extensions;
using TaleWorlds.CampaignSystem;
using Helpers;
using TaleWorlds.CampaignSystem.Encounters;
using TaleWorlds.CampaignSystem.GameMenus;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.ObjectSystem;

namespace SOTOR.CampaignBehaviors
{

    public class SotorBarrowRitesBehavior : CampaignBehaviorBase
    {
        private const float RaiseHours = 4f;
        private const int RaisePerLevel = 3;

        private CampaignTime _startWait = CampaignTime.Zero;
        private SotorDarkRite.Run _run;

        public override void RegisterEvents()
        {
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, AddMenus);
            CampaignEvents.OnAfterSessionLaunchedEvent.AddNonSerializedListener(this, AddHideoutOption);
        }

        public override void SyncData(IDataStore dataStore) { }

        public static bool KnownToTheDead()
        {
            try
            {
                Hero me = Hero.MainHero;
                if (me == null) return false;

                if (SotorMythicHooks.IsLich(me)) return true;
                if (SotorMythicHooks.HasSanctum() && SotorMythicHooks.OnLichPath(me)) return true;
                Clan dead = SotorRestlessDeadBehavior.RestlessClan;
                if (dead != null && me.MapFaction != null && !FactionManager.IsAtWarAgainstFaction(me.MapFaction, dead)) return true;
                var info = me.GetExtendedInfo();
                return info != null && info.HasLore(SotorLores.LoreOfNecromancy)
                       && SotorSpellcraftHelper.GetCastingLevel(me) >= SpellCastingLevel.Master;
            }
            catch
            {
                return false;
            }
        }

        private static bool AtABarrow => Settlement.CurrentSettlement != null && Settlement.CurrentSettlement.IsHideout
                                         && SotorMythicHooks.IsSanctum(Settlement.CurrentSettlement);

        private static Hero Raiser => SotorRaiseDeadBehavior.BestRaiserOf(MobileParty.MainParty);

        private void AddHideoutOption(CampaignGameStarter starter)
        {
            starter.AddGameMenuOption("hideout_place", "sotor_barrow_commune",
                SotorText.Rendered("sotor_barrow_rites_opt"),
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.Submenu;
                    if (!SotorSettings.EnableSkeletonArmies || !AtABarrow) return false;
                    return true;
                },
                args => GameMenu.SwitchToMenu("sotor_barrow_rites"),
                false, 0, false);
        }

        private void AddMenus(CampaignGameStarter starter)
        {
            starter.AddGameMenu("sotor_barrow_rites", "{=!}{SOTOR_BARROW_RITES}",
                args =>
                {
                    args.MenuTitle = SotorText.GetObject("sotor_barrow_rites_title");
                    TaleWorlds.Localization.MBTextManager.SetTextVariable("SOTOR_BARROW_RITES", SotorText.GetObject("sotor_barrow_rites_intro"), false);
                },
                GameMenu.MenuOverlayType.None);

            starter.AddGameMenuOption("sotor_barrow_rites", "sotor_barrow_raise",
                SotorText.Rendered("sotor_barrow_raise_opt"),
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.Wait;
                    return Raiser != null;
                },
                args => GameMenu.SwitchToMenu("sotor_barrow_raising"),
                false, -1, false);

            starter.AddGameMenuOption("sotor_barrow_rites", "sotor_barrow_rite",
                SotorText.Rendered("sotor_barrow_rite_opt"),
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.Submenu;
                    if (Raiser == null) return false;
                    return SotorDarkRite.RiteOption(args);
                },
                args => SotorDarkRite.OpenAltar(SotorDarkRite.BatchSizeFor(true), offering =>
                {
                    _run = new SotorDarkRite.Run(offering, SotorDarkRite.BatchSizeFor(true), Raiser ?? Hero.MainHero, Settlement.CurrentSettlement?.StringId);
                    if (_run.IsEmpty)
                    {
                        FinishRite("too few");
                        return;
                    }
                    GameMenu.SwitchToMenu("sotor_barrow_rite_wait");
                }),
                false, -1, false);

            starter.AddWaitGameMenu("sotor_barrow_rite_wait",
                SotorText.Rendered("sotor_rite_wait_chant"),
                args =>
                {
                    _startWait = CampaignTime.Now;
                    if (PlayerEncounter.Current != null) PlayerEncounter.Current.IsPlayerWaiting = true;
                    args.MenuContext.GameMenu.SetTargetedWaitingTimeAndInitialProgress(_run?.Hours ?? 1f, 0f);
                    args.MenuContext.GameMenu.StartWait();
                },
                null,
                args =>
                {
                    if (PlayerEncounter.Current != null) PlayerEncounter.Current.IsPlayerWaiting = false;
                    args.MenuContext.GameMenu.EndWait();
                    args.MenuContext.GameMenu.SetProgressOfWaitingInMenu(0f);
                    _run?.SacrificeUpTo(1f, Raiser);
                    FinishRite(_run?.PartyFull == true ? "the party is full" : "done");
                    GameMenu.SwitchToMenu("sotor_barrow_rites");
                },
                RiteTick,
                GameMenu.MenuAndOptionType.WaitMenuShowProgressAndHoursOption,
                GameMenu.MenuOverlayType.None,
                1f);

            starter.AddGameMenuOption("sotor_barrow_rite_wait", "sotor_barrow_rite_leave",
                SotorText.Rendered("sotor_barrow_leave"),
                args => { args.optionLeaveType = GameMenuOption.LeaveType.Leave; return true; },
                args =>
                {

                    FinishRite("you left");
                    if (PlayerEncounter.Current != null) PlayerEncounter.Current.IsPlayerWaiting = false;
                    args.MenuContext.GameMenu.EndWait();
                    GameMenu.SwitchToMenu("sotor_barrow_rites");
                },
                true, -1, false);

            starter.AddGameMenuOption("sotor_barrow_rites", "sotor_barrow_rite_lord",
                SotorText.Rendered("sotor_rite_lord_opt"),
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.Submenu;
                    if (Raiser == null) return false;
                    return SotorDarkRite.LordOption(args, Raiser);
                },
                args => SotorDarkRite.ChooseLord(lord =>
                    SotorDarkRite.SacrificeLord(lord, Settlement.CurrentSettlement?.StringId, () => GameMenu.SwitchToMenu("sotor_barrow_rites"))),
                false, -1, false);

            starter.AddGameMenuOption("sotor_barrow_rites", "sotor_sanctum_dead",
                SotorText.Rendered("sotor_sanctum_dead_opt"),
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.Recruit;
                    return SotorMythicHooks.SanctumDeadOpen();
                },
                args => SotorMythicHooks.OpenSanctumDead(),
                false, -1, false);

            starter.AddGameMenuOption("sotor_barrow_rites", "sotor_barrow_leave",
                SotorText.Rendered("sotor_barrow_leave"),
                args => { args.optionLeaveType = GameMenuOption.LeaveType.Leave; return true; },
                args => GameMenu.SwitchToMenu("hideout_place"),
                true, -1, false);

            starter.AddWaitGameMenu("sotor_barrow_raising",
                SotorText.Rendered("sotor_barrow_raise_wait"),
                args =>
                {
                    _startWait = CampaignTime.Now;
                    if (PlayerEncounter.Current != null) PlayerEncounter.Current.IsPlayerWaiting = true;
                    args.MenuContext.GameMenu.StartWait();
                },
                null,
                args =>
                {
                    if (PlayerEncounter.Current != null) PlayerEncounter.Current.IsPlayerWaiting = false;
                    args.MenuContext.GameMenu.EndWait();
                    args.MenuContext.GameMenu.SetProgressOfWaitingInMenu(0f);
                    GameMenu.SwitchToMenu("sotor_barrow_rites");
                },
                RaisingTick,
                GameMenu.MenuAndOptionType.WaitMenuShowProgressAndHoursOption,
                GameMenu.MenuOverlayType.None,
                RaiseHours);

            starter.AddGameMenuOption("sotor_barrow_raising", "sotor_barrow_raising_leave",
                SotorText.Rendered("sotor_barrow_leave"),
                args => { args.optionLeaveType = GameMenuOption.LeaveType.Leave; return true; },
                args =>
                {
                    if (PlayerEncounter.Current != null) PlayerEncounter.Current.IsPlayerWaiting = false;
                    args.MenuContext.GameMenu.EndWait();
                    GameMenu.SwitchToMenu("sotor_barrow_rites");
                },
                true, -1, false);
        }

        private void RiteTick(MenuCallbackArgs args, CampaignTime dt)
        {
            try
            {
                if (_run == null)
                {

                    args.MenuContext.GameMenu.SetProgressOfWaitingInMenu(1f);
                    return;
                }
                float progress = args.MenuContext.GameMenu.Progress;
                int hours = (int)_startWait.ElapsedHoursUntilNow;
                if (hours <= 0) return;
                float now = _run.ProgressAt(hours);
                args.MenuContext.GameMenu.SetProgressOfWaitingInMenu(now);
                if (args.MenuContext.GameMenu.Progress == progress) return;
                _run.SacrificeUpTo(now, Raiser);

                if (_run.PartyFull) args.MenuContext.GameMenu.SetProgressOfWaitingInMenu(1f);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Barrow rites: the rite's hour failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void FinishRite(string why)
        {
            _run?.Finish(why);
            _run = null;
        }

        private void RaisingTick(MenuCallbackArgs args, CampaignTime dt)
        {
            try
            {
                float progress = args.MenuContext.GameMenu.Progress;
                int hours = (int)_startWait.ElapsedHoursUntilNow;
                if (hours <= 0) return;
                args.MenuContext.GameMenu.SetProgressOfWaitingInMenu(hours / RaiseHours);
                if (args.MenuContext.GameMenu.Progress == progress) return;
                var party = MobileParty.MainParty;
                Hero raiser = Raiser;
                if (party == null || raiser == null) return;
                int room = party.Party.PartySizeLimit - party.MemberRoster.TotalManCount;
                if (room <= 0) return;
                var skeleton = MBObjectManager.Instance.GetObject<CharacterObject>(SotorRaisedSkeletonPicker.BaseSkeletonId);
                if (skeleton == null) return;
                int level = Math.Max(1, (int)SotorSpellcraftHelper.GetCastingLevel(raiser));
                int raised = Math.Min(room, RaisePerLevel * level);
                party.MemberRoster.AddToCounts(skeleton, raised);
                SotorLog.Info($"Barrow rites at {Settlement.CurrentSettlement?.StringId}: {raiser.Name} raised {raised} skeleton(s).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Barrow rites: raising failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
