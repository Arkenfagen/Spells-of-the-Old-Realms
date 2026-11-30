using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Helpers;
using SOTOR.AbilitySystem.Rivals;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.CharacterDevelopment;
using TaleWorlds.CampaignSystem.Conversation;
using TaleWorlds.CampaignSystem.Conversation.Persuasion;
using TaleWorlds.CampaignSystem.Encounters;
using TaleWorlds.CampaignSystem.GameMenus;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.SceneInformationPopupTypes;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.View;

namespace SOTOR.CampaignBehaviors
{

    public class SotorBloodKissBehavior : CampaignBehaviorBase
    {

        public const int RetryCooldownDays = 30;
        public static int RejectionPenalty() => -MBRandom.RandomInt(2, 4);
        public const int LiegeRelationPenalty = -20;
        public const int ClanLeaderRelationPenalty = -15;

        public const int OldAge = 45;

        private const float SuccessValue = 1f;
        private const float FailValue = 0f;
        private const float CriticalSuccessValue = 2f;
        private const float CriticalFailValue = 2f;
        private const int ArgSlots = 4;

        private enum Reservation { Trust = 0, Oath = 1, Loyalty = 2, Kin = 3, Thirst = 4 }

        private enum Refusal { None, Royal, Recent, Relation, Army, Battle, Stranger }

        private Refusal _shownRefusal = Refusal.None;

        private Dictionary<string, CampaignTime> _heardAt = new Dictionary<string, CampaignTime>();

        private Hero _target;
        private List<PersuasionTask> _tasks;
        private readonly List<Reservation> _kinds = new List<Reservation>();
        private readonly List<int> _results = new List<int>();
        private readonly Dictionary<PersuasionOptionArgs, string> _optionIds = new Dictionary<PersuasionOptionArgs, string>();
        private Hero _named;
        private int _goal;
        private int _tally;
        private Refusal _loggedRefusal = Refusal.None;

        private bool _recruit;
        private int _row;
        private bool _won;
        private string _noLine;

        private Hero _pendingTurn;
        private bool _pendingElder;
        private readonly List<SceneNotificationData> _pendingScenes = new List<SceneNotificationData>();

        private string _pendingDestroy = "";

        private string _pendingJoin = "";

        private string _pendingKingdomEnd = "";

        internal void QueueKingdomEnd(Kingdom realm)
        {
            if (realm != null) Queue(ref _pendingKingdomEnd, realm.StringId);
        }

        private static void Queue(ref string slot, string id)
        {
            if (string.IsNullOrEmpty(id)) return;
            var ids = (slot ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            if (ids.Contains(id)) return;
            ids.Add(id);
            slot = string.Join(";", ids);
        }

        private static List<string> TakeAll(ref string slot)
        {
            var ids = (slot ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            slot = "";
            return ids;
        }

        private string _elderClanId = "";
        private string _elderKingdomId = "";

        public static SotorBloodKissBehavior Current => Campaign.Current?.GetCampaignBehavior<SotorBloodKissBehavior>();

        public string ElderClanId => _elderClanId;
        public string ElderKingdomId => _elderKingdomId;

        public void NoteElderIds(string clanId, string kingdomId)
        {
            if (clanId != null) _elderClanId = clanId;
            if (kingdomId != null) _elderKingdomId = kingdomId;
        }

        public override void RegisterEvents()
        {
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, OnSessionLaunched);
            CampaignEvents.ConversationEnded.AddNonSerializedListener(this, OnConversationEnded);
            CampaignEvents.BeforeHeroesMarried.AddNonSerializedListener(this, OnBeforeHeroesMarried);

            CampaignEvents.TickEvent.AddNonSerializedListener(this, dt => TryRunPending());
            CampaignEvents.GameMenuOpened.AddNonSerializedListener(this, args => TryRunPending());
            CampaignEvents.DailyTickEvent.AddNonSerializedListener(this, OnDailyTick);

            CampaignEvents.CanKingdomBeDiscontinuedEvent.AddNonSerializedListener(this, SotorElderKingdom.CanKingdomBeDiscontinued);
        }

        public override void SyncData(IDataStore dataStore)
        {
            dataStore.SyncData("sotor_kiss_heard_at", ref _heardAt);
            dataStore.SyncData("sotor_kiss_pending_destroy", ref _pendingDestroy);
            dataStore.SyncData("sotor_kiss_pending_join", ref _pendingJoin);
            dataStore.SyncData("sotor_kiss_pending_kingdom_end", ref _pendingKingdomEnd);
            if (_pendingKingdomEnd == null) _pendingKingdomEnd = "";
            dataStore.SyncData("sotor_elder_clan_id", ref _elderClanId);
            dataStore.SyncData("sotor_elder_kingdom_id", ref _elderKingdomId);
            dataStore.SyncData("sotor_kiss_duel_lord", ref _duelLordId);
            if (_duelLordId == null) _duelLordId = "";
            if (_heardAt == null) _heardAt = new Dictionary<string, CampaignTime>();
            if (_pendingDestroy == null) _pendingDestroy = "";
            if (_pendingJoin == null) _pendingJoin = "";
            if (_elderClanId == null) _elderClanId = "";
            if (_elderKingdomId == null) _elderKingdomId = "";
        }

        private static WeakReference<CampaignGameStarter> _registeredOn;

        public static void Add(CampaignGameStarter s)
        {
            var self = Current;
            if (s == null || self == null) return;
            if (_registeredOn != null && _registeredOn.TryGetTarget(out var was) && ReferenceEquals(was, s)) return;
            _registeredOn = new WeakReference<CampaignGameStarter>(s);
            self.AddDialogs(s);
        }

        public static void AddPathDialogs(CampaignGameStarter s) => Add(s);

        private void OnSessionLaunched(CampaignGameStarter starter)
        {
            Add(starter);
            ReapplyThrallRace();

            try { SotorMentorHeroes.Halder(false); } catch (Exception ex) { SotorLog.Warn($"Blood Kiss: Halder's race at launch failed ({ex.GetType().Name}): {ex.Message}"); }
            if (SotorElderKingdom.Realm != null) SotorLog.Info($"Elder's kingdom: {SotorElderKingdom.Describe()}.");
        }

        private static void ReapplyThrallRace()
        {

            try
            {
                Hero bride = SotorBloodPath.AtLeast(SotorBloodPath.BrideTurned) ? SotorBloodPath.Bride() : null;
                int vr = SotorMythicTransform.RaceIndex(SotorUndeadLordsBehavior.VampireRaceId);
                if (bride?.CharacterObject != null && vr > 0 && bride.CharacterObject.Race != vr)
                {
                    bride.CharacterObject.Race = vr;
                    SotorLog.Info($"Blood Kiss: the bride {bride.Name}'s race re-applied ({vr}).");
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Kiss: the bride's race at launch failed ({ex.GetType().Name}): {ex.Message}");
            }
            var path = SotorMythicPathBehavior.Current;
            if (path == null || path.Thralls == null || path.Thralls.Count == 0) return;
            int race = SotorMythicTransform.RaceIndex(SotorUndeadLordsBehavior.VampireRaceId);
            if (race <= 0)
            {
                SotorLog.Warn($"Blood Kiss: race {SotorUndeadLordsBehavior.VampireRaceId} is missing ({race}); {path.Thralls.Count} thrall(s) keep their look.");
                return;
            }
            int applied = 0, missing = 0;
            foreach (string id in path.Thralls)
            {
                Hero hero = Hero.FindFirst(h => h.StringId == id);
                if (hero?.CharacterObject == null)
                {
                    missing++;
                    continue;
                }
                if (!hero.IsAlive) continue;
                if (hero.CharacterObject.Race != race)
                {
                    hero.CharacterObject.Race = race;
                    applied++;
                }
                if (hero.IsPregnant)
                {
                    SotorUndeadLordsBehavior.EndPregnancy(hero);
                    SotorLog.Info($"Blood Kiss: thrall {hero.Name} ({hero.StringId}) is no longer pregnant.");
                }
            }
            SotorLog.Info($"Blood Kiss: {path.Thralls.Count} thrall(s), race {SotorUndeadLordsBehavior.VampireRaceId} = {race}, re-applied to {applied}, {missing} not found.");
        }

        private void AddDialogs(CampaignGameStarter starter)
        {
            starter.AddPlayerLine("sotor_kiss_offer", "hero_main_options", "sotor_kiss_gate",
                SotorText.Get("sotor_kiss_offer"), CanOffer, OnOffered, 105);

            starter.AddDialogLine("sotor_kiss_refuse", "sotor_kiss_gate", "lord_pretalk",
                "{SOTOR_KISS_REFUSE}", GateRefuses, OnRefused, 200);

            starter.AddDialogLine("sotor_kiss_listen", "sotor_kiss_gate", "sotor_kiss_next",
                "{SOTOR_KISS_LISTEN}", GateListens, StartKissPersuasion, 100);

            starter.AddDialogLine("sotor_kiss_success", "sotor_kiss_next", "close_window",
                "{SOTOR_KISS_SUCCESS}", HubSuccess, OnKissWon, int.MaxValue);
            starter.AddDialogLine("sotor_kiss_fail", "sotor_kiss_next", "lord_pretalk",
                "{SOTOR_KISS_FAIL}", HubFail, OnKissLost, 100);
            starter.AddDialogLine("sotor_kiss_task", "sotor_kiss_next", "sotor_kiss_options",
                "{SOTOR_KISS_TASK}", HubAttempt, null, 90);

            for (int i = 0; i < ArgSlots; i++)
            {
                int slot = i;
                starter.AddPlayerLine("sotor_kiss_arg_" + (slot + 1), "sotor_kiss_options", "sotor_kiss_reaction",
                    "{SOTOR_KISS_ARG_" + (slot + 1) + "}", () => ArgExists(slot), null, 100,
                    (out TextObject e) => ArgClickable(slot, out e), () => OptionAt(slot));
            }

            starter.AddPlayerLine("sotor_kiss_bail", "sotor_kiss_options", "lord_pretalk",
                SotorText.Get("sotor_kiss_arg_bail"), null, OnAbandoned, 50);

            starter.AddDialogLine("sotor_kiss_reaction", "sotor_kiss_reaction", "sotor_kiss_next",
                "{SOTOR_KISS_REACTION}", SetReaction, OnReacted, 100);

            AddRecruitDialogs(starter);
        }

        private void AddRecruitDialogs(CampaignGameStarter starter)
        {

            starter.AddPlayerLine("sotor_vp2_rec_pitch", "hero_main_options", "sotor_vp2_rec_gate",
                "{SOTOR_VP2_PITCH}", CanPitch, OnPitched, 105);

            starter.AddDialogLine("sotor_vp2_rec_refuse", "sotor_vp2_rec_gate", "lord_pretalk",
                "{SOTOR_KISS_REFUSE}", GateRefuses, OnRefused, 200);
            starter.AddDialogLine("sotor_vp2_rec_listen", "sotor_vp2_rec_gate", "sotor_vp2_rec_next",
                "{SOTOR_VP2_LISTEN}", RecGateListens, StartRecruitPersuasion, 100);

            starter.AddDialogLine("sotor_vp2_rec_success", "sotor_vp2_rec_next", "sotor_vp2_rec_duel",
                "{SOTOR_VP2_YES}", RecHubSuccess, OnRecWon, int.MaxValue);
            starter.AddDialogLine("sotor_vp2_rec_fail", "sotor_vp2_rec_next", "close_window",
                "{SOTOR_VP2_NO}", RecHubFail, OnRecLost, 100);
            starter.AddDialogLine("sotor_vp2_rec_task", "sotor_vp2_rec_next", "sotor_vp2_rec_options",
                "{SOTOR_KISS_TASK}", RecHubAttempt, null, 90);

            for (int i = 0; i < SotorArgumentPool.OfferedCount; i++)
            {
                int slot = i;
                starter.AddPlayerLine("sotor_vp2_rec_arg_" + (slot + 1), "sotor_vp2_rec_options", "sotor_vp2_rec_reaction",
                    "{SOTOR_KISS_ARG_" + (slot + 1) + "}", () => ArgExists(slot), null, 100,
                    (out TextObject e) => ArgClickable(slot, out e), () => OptionAt(slot));
            }
            starter.AddPlayerLine("sotor_vp2_rec_bail", "sotor_vp2_rec_options", "lord_pretalk",
                SotorText.Get("sotor_kiss_arg_bail"), null, OnAbandoned, 50);

            starter.AddDialogLine("sotor_vp2_rec_reaction", "sotor_vp2_rec_reaction", "sotor_vp2_rec_next",
                "{SOTOR_KISS_REACTION}", SetReaction, OnRecReacted, 100);

            starter.AddPlayerLine("sotor_vp2_rec_duel_yes", "sotor_vp2_rec_duel", "close_window",
                SotorText.Get("sotor_vp2_rec_duel_accept"), () => _won, () => ChallengeToDuel(_target), 101);
            starter.AddPlayerLine("sotor_vp2_rec_duel_no", "sotor_vp2_rec_duel", "close_window",
                SotorText.Get("sotor_vp2_rec_duel_decline"), () => _won, () =>
                    SotorLog.Info($"Path of Blood: the duel with {_target?.Name} put off; talk him round again another time."), 100);

            AddDuelMenus(starter);
        }

        private const string DuelPrepMenu = "sotor_kiss_duel_prep", DuelWonMenu = "sotor_kiss_duel_won", DuelLostMenu = "sotor_kiss_duel_lost";
        private const int BackOutLines = 3;
        private string _duelLordId = "";
        private bool _duelFinishing;

        private bool _duelTalk, _duelTalkOpening;

        private Hero DuelLord => string.IsNullOrEmpty(_duelLordId) ? null : Hero.FindFirst(h => h.StringId == _duelLordId);

        private void OpenDuelTalkWhenClear(int tries)
        {
            SotorNextFrame.Run(() =>
            {
                if (_duelTalk || DuelLord == null) return;
                var talk = Campaign.Current?.ConversationManager;
                bool busy = Mission.Current != null || talk == null || talk.IsConversationFlowActive || talk.IsConversationInProgress;
                if (busy)
                {
                    if (tries < 600) OpenDuelTalkWhenClear(tries + 1);
                    else SotorLog.Warn("Path of Blood: the talk after the duel did not open by itself; Continue opens it.");
                    return;
                }
                OpenDuelTalk();
            });
        }

        private void OpenDuelTalk()
        {
            Hero lord = DuelLord;
            if (lord?.CharacterObject == null || _duelTalk) return;
            try
            {
                _duelTalk = true;
                CampaignMapConversation.OpenConversation(
                    new ConversationCharacterData(CharacterObject.PlayerCharacter, PartyBase.MainParty),
                    new ConversationCharacterData(lord.CharacterObject, null, true, true));
                SotorLog.Info($"Path of Blood: {lord.Name}'s talk after the duel opened.");
            }
            catch (Exception ex)
            {
                _duelTalk = false;
                SotorLog.Warn($"Path of Blood: the talk after the duel could not open ({ex.GetType().Name}): {ex.Message}; Continue opens it.");
            }
        }

        private void GiveAfterDuel()
        {
            Hero lord = DuelLord;
            if (lord == null) return;
            SotorLog.Info($"Path of Blood: the Blood Kiss given to {lord.Name} after the duel.");
            _pendingTurn = lord;
            _pendingElder = true;
            FadeKiss(true);
            After(KissFadeOut + KissBlack, () => { if (_kissBlack) FadeKiss(false); });
        }

        private void ChallengeToDuel(Hero lord)
        {
            if (lord == null) return;
            _duelLordId = lord.StringId;
            SotorLog.Info($"Path of Blood: {lord.Name} ({lord.StringId}) challenges you to a duel for the kiss.");
            OpenDuelMenu(DuelPrepMenu);
        }

        private void AddDuelMenus(CampaignGameStarter starter)
        {
            starter.AddGameMenu(DuelPrepMenu, "{SOTOR_KISS_DUEL}", args => DuelText("sotor_vp2_duel_prep", null), GameMenu.MenuOverlayType.None);
            starter.AddGameMenuOption(DuelPrepMenu, "sotor_kiss_duel_fight", SotorText.Get("sotor_vp2_duel_fight"),
                args => { args.optionLeaveType = GameMenuOption.LeaveType.Mission; return DuelLord != null; },
                args => FightDuel(), false, 1);
            starter.AddGameMenuOption(DuelPrepMenu, "sotor_kiss_duel_withdraw", SotorText.Get("sotor_vp2_duel_withdraw"),
                args => { args.optionLeaveType = GameMenuOption.LeaveType.Leave; return true; },
                args =>
                {
                    SotorLog.Info($"Path of Blood: you walked away from the duel with {DuelLord?.Name}.");
                    _duelLordId = "";
                    FinishDuelMenu();
                }, true, 2);

            starter.AddGameMenu(DuelWonMenu, "{SOTOR_KISS_DUEL}", args =>
            {
                DuelText("sotor_vp2_duel_yields", null);
                if (!_duelTalkOpening && DuelLord != null)
                {
                    _duelTalkOpening = true;
                    OpenDuelTalkWhenClear(0);
                }
            }, GameMenu.MenuOverlayType.None);
            starter.AddGameMenuOption(DuelWonMenu, "sotor_kiss_duel_talk", SotorText.Get("sotor_duel_menu_continue"),
                args => { args.optionLeaveType = GameMenuOption.LeaveType.Conversation; return DuelLord != null; },
                args => OpenDuelTalk(), false, 1);

            starter.AddDialogLine("sotor_kiss_duel_talk", "start", "sotor_kiss_duel_talk_opts", SotorText.Get("sotor_vp_s4_the_blood_kiss_1"),
                () => _duelTalk && DuelLord != null && Hero.OneToOneConversationHero == DuelLord, null, 10000);
            starter.AddPlayerLine("sotor_kiss_duel_talk_give", "sotor_kiss_duel_talk_opts", "sotor_kiss_duel_talk_given",
                SotorText.Get("sotor_vp2_rec_give_kiss"), () => _duelTalk, GiveAfterDuel, 101);
            starter.AddPlayerLine("sotor_kiss_duel_talk_back", "sotor_kiss_duel_talk_opts", "sotor_kiss_duel_talk_wtf",
                SotorText.Get("sotor_vp2_duel_back_out"), () => _duelTalk,
                () => SotorLog.Info($"Path of Blood: you backed out of turning {DuelLord?.Name} after the duel."), 100);
            starter.AddDialogLine("sotor_kiss_duel_talk_kissed", "sotor_kiss_duel_talk_given", "close_window",
                SotorText.Get("sotor_vp_s4_the_blood_kiss_2"), () => _duelTalk, null, 100);
            starter.AddDialogLine("sotor_kiss_duel_talk_wtf_r", "sotor_kiss_duel_talk_wtf", "close_window", "{SOTOR_KISS_WTF}", () =>
            {
                MBTextManager.SetTextVariable("SOTOR_KISS_WTF", SotorText.GetObject("sotor_vp2_duel_wtf_" + MBRandom.RandomInt(1, BackOutLines + 1)));
                return _duelTalk;
            }, null, 100);

            starter.AddGameMenu(DuelLostMenu, "{SOTOR_KISS_DUEL}", args => DuelText("sotor_vp2_duel_lost", null), GameMenu.MenuOverlayType.None);
            starter.AddGameMenuOption(DuelLostMenu, "sotor_kiss_duel_lost_leave", SotorText.Get("sotor_duel_menu_continue"),
                args => { args.optionLeaveType = GameMenuOption.LeaveType.Continue; return true; },
                args =>
                {
                    Hero lord = DuelLord;
                    _duelLordId = "";
                    if (lord != null)
                    {
                        int penalty = RejectionPenalty();
                        ChangeRelationAction.ApplyPlayerRelation(lord, penalty, false, true);
                        BeginCooldown(lord);
                        SotorLog.Info($"Path of Blood: you lost the duel to {lord.Name}; relation {penalty}, no new attempt for {RetryCooldownDays} days.");
                    }
                    FinishDuelMenu();
                }, true, 1);
        }

        private void DuelText(string id, string lineId)
        {
            _duelFinishing = false;
            var t = SotorText.GetObject(id);
            t.SetTextVariable("LORD", DuelLord?.Name ?? TextObject.GetEmpty());
            if (lineId != null) t.SetTextVariable("LINE", SotorText.GetObject(lineId));
            MBTextManager.SetTextVariable("SOTOR_KISS_DUEL", t, false);
        }

        private void FightDuel()
        {
            Hero lord = DuelLord;
            if (lord?.CharacterObject == null)
            {
                SotorLog.Warn("Path of Blood: the duel's lord is gone; no fight.");
                _duelLordId = "";
                FinishDuelMenu();
                return;
            }
            SotorLog.Info($"Path of Blood: the duel with {lord.Name} begins on the Proving Ground.");
            AbilitySystem.Missions.SotorProvingGroundMission.Open(lord.CharacterObject, null, won =>
            {
                SotorLog.Info($"Path of Blood: the duel with {lord.Name} is over; you {(won ? "WON" : "LOST")}.");
                OpenDuelMenu(won ? DuelWonMenu : DuelLostMenu);
            }, null, true);
        }

        private static void OpenDuelMenu(string menuId)
        {
            try
            {
                bool hasContext = Campaign.Current?.CurrentMenuContext != null;
                if (hasContext) GameMenu.SwitchToMenu(menuId);
                else GameMenu.ActivateGameMenu(menuId);
                SotorLog.Info($"Path of Blood: duel menu '{menuId}' via {(hasContext ? "SwitchToMenu" : "ActivateGameMenu")}.");
            }
            catch (Exception ex)
            {
                SotorLog.Error($"Path of Blood: could not open menu '{menuId}': {ex.GetType().Name}: {ex.Message}");
            }
        }

        private void FinishDuelMenu()
        {
            if (_duelFinishing) return;
            _duelFinishing = true;
            try
            {
                string stateMenu = Campaign.Current?.Models?.EncounterGameMenuModel?.GetGenericStateMenu();
                if (!string.IsNullOrEmpty(stateMenu))
                {
                    GameMenu.SwitchToMenu(stateMenu);
                    return;
                }
                if (PlayerEncounter.Current != null)
                {
                    PlayerEncounter.Finish(true);
                    return;
                }
                if (Campaign.Current?.CurrentMenuContext != null) GameMenu.ExitToLast();
            }
            catch (Exception ex)
            {
                SotorLog.Error($"Path of Blood: leaving the duel menu failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private bool CanPitch()
        {
            if (!SotorMythicPathBehavior.IsVampire(Hero.MainHero) || !SotorBloodPath.AtLeast(SotorBloodPath.House)) return false;
            Hero hero = Hero.OneToOneConversationHero;
            if (!IsTurnable(hero) || !hero.IsLord || hero.Clan == Clan.PlayerClan) return false;
            MBTextManager.SetTextVariable("SOTOR_VP2_PITCH", SotorText.GetObject("sotor_vp2_rec_pitch"));
            return true;
        }

        private void OnPitched()
        {
            ResetConversation();
            _target = Hero.OneToOneConversationHero;
            if (_target == null) return;
            _recruit = true;
            _row = StrongestRow(_target);
            SotorLog.Info($"Path of Blood: the pitch to {_target.Name} ({_target.StringId}, clan {_target.Clan?.StringId}, realm "
                          + $"{_target.Clan?.Kingdom?.StringId}, relation {(int)_target.GetRelationWithPlayer()}): row 03.{_row} "
                          + $"(valor {Trait(_target, DefaultTraits.Valor)}, honor {Trait(_target, DefaultTraits.Honor)}, "
                          + $"calculating {Trait(_target, DefaultTraits.Calculating)}, mercy {Trait(_target, DefaultTraits.Mercy)}, "
                          + $"generosity {Trait(_target, DefaultTraits.Generosity)}).");
        }

        public const int DefaultRow = 7;

        private static string RowId(int row, string side) => "sotor_vp_s4_recruiting_a_lord_row_03_" + row + "_" + side;

        public static int StrongestRow(Hero hero)
        {
            TraitObject[] traits = { DefaultTraits.Valor, DefaultTraits.Honor, DefaultTraits.Calculating, DefaultTraits.Mercy, DefaultTraits.Generosity };
            int best = -1, bestLevel = 0;
            for (int i = 0; i < traits.Length; i++)
            {
                int level = Trait(hero, traits[i]);
                if (Math.Abs(level) > Math.Abs(bestLevel))
                {
                    best = i;
                    bestLevel = level;
                }
            }
            return best < 0 ? DefaultRow : 3 + best * 2 + (bestLevel > 0 ? 0 : 1);
        }

        private static SotorArgumentPool.ArgSkill TiedSkill(int row)
        {
            switch (row)
            {
                case 3: return SotorArgumentPool.ArgSkill.Tactics;
                case 4: return SotorArgumentPool.ArgSkill.Medicine;
                case 5: return SotorArgumentPool.ArgSkill.Charm;
                case 6: return SotorArgumentPool.ArgSkill.Roguery;
                case 8: return SotorArgumentPool.ArgSkill.Spellcraft;
                case 9: return SotorArgumentPool.ArgSkill.Steward;
                case 10: return SotorArgumentPool.ArgSkill.Leadership;
                case 11: return SotorArgumentPool.ArgSkill.Steward;
                default: return SotorArgumentPool.ArgSkill.Trade;
            }
        }

        private static TraitObject RowTrait(int row)
        {
            switch ((row - 3) / 2)
            {
                case 0: return DefaultTraits.Valor;
                case 1: return DefaultTraits.Honor;
                case 2: return DefaultTraits.Calculating;
                case 3: return DefaultTraits.Mercy;
                default: return DefaultTraits.Generosity;
            }
        }

        private static SkillObject SkillOf(SotorArgumentPool.ArgSkill skill)
        {
            switch (skill)
            {
                case SotorArgumentPool.ArgSkill.Leadership: return DefaultSkills.Leadership;
                case SotorArgumentPool.ArgSkill.Spellcraft: return AbilitySystem.SotorSkills.Spellcraft ?? DefaultSkills.Charm;
                case SotorArgumentPool.ArgSkill.Trade: return DefaultSkills.Trade;
                case SotorArgumentPool.ArgSkill.Roguery: return DefaultSkills.Roguery;
                case SotorArgumentPool.ArgSkill.Medicine: return DefaultSkills.Medicine;
                case SotorArgumentPool.ArgSkill.Tactics: return DefaultSkills.Tactics;
                case SotorArgumentPool.ArgSkill.Steward: return DefaultSkills.Steward;
                default: return DefaultSkills.Charm;
            }
        }

        private static string ArgLineId(SotorArgumentPool.ArgSkill skill) => "sotor_vp2_rec_arg_" + skill.ToString().ToLowerInvariant();

        private bool RecGateListens()
        {
            Hero t = _target ?? Hero.OneToOneConversationHero;
            if (t == null || ResolveRefusal(t, out _) != Refusal.None) return false;
            MBTextManager.SetTextVariable("SOTOR_VP2_LISTEN", SotorText.GetObject("sotor_kiss_listen"));
            return true;
        }

        private const uint SaltRecruitArgs = 0x5B10D0C5u;
        private const int DearFriend = 50;

        private void StartRecruitPersuasion()
        {
            Hero t = _target ?? Hero.OneToOneConversationHero;
            if (t == null) return;
            _target = t;
            _recruit = true;
            if (_row < 3) _row = StrongestRow(t);
            _noLine = "sotor_vp_s4_turned_down_" + MBRandom.RandomInt(1, 4);
            string summary;
            try
            {
                summary = BuildRecruitTask(t);
            }
            catch (Exception ex)
            {

                SotorLog.Error($"Path of Blood: building the persuasion for {t.Name} failed ({ex.GetType().Name}): {ex.Message}");
                _tasks = new List<PersuasionTask>();
                _kinds.Clear();
                _results.Clear();
                _optionIds.Clear();
                summary = "none";
            }
            _goal = RecruitGoal(t);
            _tally = 0;
            ConversationManager.StartPersuasion(GoalPastPerks(_goal), SuccessValue, FailValue, CriticalSuccessValue, CriticalFailValue,
                0f, PersuasionDifficulty.Medium);
            SotorLog.Info($"Path of Blood: persuading {t.Name}, row 03.{_row}, needs {_goal}: {summary}.");
        }

        private static int RecruitGoal(Hero t)
        {
            int goal = 3;
            if (t.Clan != null && t.Clan.Leader == t && t.Clan.Fiefs.Count > 0) goal++;
            if (t.GetRelationWithPlayer() >= DearFriend) goal--;
            return Math.Max(2, Math.Min(4, goal));
        }

        private static float GoalPastPerks(int goal)
        {
            try
            {
                float after = Campaign.Current.Models.PersuasionModel.CalculatePersuasionGoalValue(CharacterObject.OneToOneConversationCharacter, goal);
                return goal + Math.Max(0f, goal - after);
            }
            catch
            {
                return goal;
            }
        }

        private static int RecruitSkillShift(int skillValue)
        {
            float t = Math.Max(0, Math.Min(SotorArgumentPool.MaxSkill, skillValue)) / (float)SotorArgumentPool.MaxSkill;
            return (int)Math.Round(t * 2f - 1f);
        }

        private struct RecruitReservation
        {
            public Reservation Kind;
            public string SpokenId;
            public Hero Named;
            public int Shift;
        }

        private static RecruitReservation ReservationFor(Hero t)
        {
            Kingdom realm = t.Clan?.Kingdom;
            Hero liege = realm?.Leader;
            bool foreignLiege = liege != null && liege.IsAlive && liege != t && liege != Hero.MainHero
                                && realm != Clan.PlayerClan?.Kingdom && !SotorElderKingdom.IsRealm(realm);
            int honor = Trait(t, DefaultTraits.Honor), mercy = Trait(t, DefaultTraits.Mercy);
            if (foreignLiege)
            {
                if (t.IsEnemy(liege)) return new RecruitReservation { Kind = Reservation.Loyalty, SpokenId = "sotor_kiss_loyal_enemy", Named = liege, Shift = 1 };
                if (t.IsFriend(liege)) return new RecruitReservation { Kind = Reservation.Loyalty, SpokenId = "sotor_kiss_loyal_friend", Named = liege, Shift = -1 };
                if (honor > 0) return new RecruitReservation { Kind = Reservation.Oath, SpokenId = "sotor_kiss_oath_honor", Named = liege, Shift = -1 };
                if (honor + mercy < 0) return new RecruitReservation { Kind = Reservation.Oath, SpokenId = "sotor_kiss_oath_loose", Named = liege, Shift = 1 };
                return new RecruitReservation { Kind = Reservation.Oath, SpokenId = "sotor_kiss_oath_plain", Named = liege, Shift = 0 };
            }
            if (t.Clan != null && t.Clan.Leader == t)
                return new RecruitReservation { Kind = Reservation.Kin, SpokenId = "sotor_kiss_kin_lead", Shift = honor > 0 ? -1 : 0 };
            if (mercy > 0) return new RecruitReservation { Kind = Reservation.Thirst, SpokenId = "sotor_kiss_thirst_mercy", Shift = -1 };
            if (mercy < 0) return new RecruitReservation { Kind = Reservation.Thirst, SpokenId = "sotor_kiss_thirst_cruel", Shift = 1 };
            if (t.Age >= OldAge) return new RecruitReservation { Kind = Reservation.Thirst, SpokenId = "sotor_kiss_thirst_old", Shift = 1 };
            return new RecruitReservation { Kind = Reservation.Thirst, SpokenId = "sotor_kiss_thirst_plain", Shift = 0 };
        }

        private string BuildRecruitTask(Hero t)
        {
            _tasks = new List<PersuasionTask>();
            _kinds.Clear();
            _results.Clear();
            _optionIds.Clear();

            RecruitReservation res = ReservationFor(t);
            _named = res.Named;
            var task = NewTask(res.Kind, res.SpokenId, _noLine, res.Named);

            float rel = t.GetRelationWithPlayer();
            PersuasionArgumentStrength baseline = rel >= DearFriend ? PersuasionArgumentStrength.Hard : PersuasionArgumentStrength.VeryHard;
            baseline = Shift(baseline, res.Shift);

            SotorArgumentPool.ArgSkill tied = TiedSkill(_row);
            var skills = new List<SotorArgumentPool.ArgSkill> { tied };
            float roll = t.RandomFloatWithSeed(SaltRecruitArgs);
            foreach (int index in SotorArgumentPool.Draw(roll))
            {
                var skill = SotorArgumentPool.All[index].Skill;
                if (skills.Count < SotorArgumentPool.OfferedCount && !skills.Contains(skill)) skills.Add(skill);
            }
            foreach (var skill in SotorArgumentPool.All.Select(a => a.Skill))
            {
                if (skills.Count < SotorArgumentPool.OfferedCount && !skills.Contains(skill)) skills.Add(skill);
            }

            var parts = new List<string>();
            TraitObject trait = RowTrait(_row);
            TraitObject[] others = { DefaultTraits.Honor, DefaultTraits.Mercy, DefaultTraits.Valor };
            for (int i = 0; i < skills.Count; i++)
            {
                bool isTied = i == 0;
                SkillObject skill = SkillOf(skills[i]);
                int skillValue = Hero.MainHero.GetSkillValue(skill);
                var strength = Shift(baseline, RecruitSkillShift(skillValue) + (isTied ? 1 : 0));
                string id = ArgLineId(skills[i]);
                var option = new PersuasionOptionArgs(skill, isTied ? trait : others[i % others.Length], TraitEffect.Positive,
                    strength, isTied, Line(id, null), null, false, true);
                task.AddOptionToTask(option);
                _optionIds[option] = id;
                parts.Add($"{skills[i]}({skillValue})->{strength}{(isTied ? " tied/crit" : "")}");
            }
            return $"{res.Kind} '{res.SpokenId}' named={res.Named?.Name} rel={rel:0}->{baseline} [{string.Join(", ", parts)}]";
        }

        private bool RecHubSuccess()
        {
            if (!_recruit || _tasks == null || !Live || !ConversationManager.GetPersuasionProgressSatisfied()) return false;

            MBTextManager.SetTextVariable("SOTOR_VP2_YES", SotorText.GetObject("sotor_vp2_rec_duel_challenge"));

            _won = true;
            return true;
        }

        private bool RecHubFail()
        {
            if (!_recruit || _tasks == null || !Live || ConversationManager.GetPersuasionProgressSatisfied() || CurrentTask() != null) return false;
            MBTextManager.SetTextVariable("SOTOR_VP2_NO", SotorText.GetObject(_noLine ?? "sotor_vp_s4_turned_down_1"));
            return true;
        }

        private bool RecHubAttempt()
        {
            return _recruit && HubAttempt();
        }

        private void OnRecReacted()
        {
            var chosen = LastChosen();
            if (chosen?.Item1 == null || _tasks == null) return;
            int index = _tasks.FindIndex(task => task.Options.Contains(chosen.Item1));
            if (index >= 0) _results[index] = (int)chosen.Item2;
            switch (chosen.Item2)
            {
                case PersuasionOptionResult.Success: _tally += 1; break;
                case PersuasionOptionResult.CriticalSuccess: _tally += 2; break;
                case PersuasionOptionResult.CriticalFailure: _tally = Math.Max(0, _tally - 2); break;
            }
            BeginCooldown(_target);
            _optionIds.TryGetValue(chosen.Item1, out string id);
            SotorLog.Info($"Path of Blood: {_target?.Name} - {id} ({chosen.Item1.SkillUsed?.StringId}, {chosen.Item1.ArgumentStrength}) "
                          + $"-> {chosen.Item2}, progress {_tally}/{_goal}.");
        }

        private void OnRecWon()
        {
            Hero t = _target;
            SotorLog.Info($"Path of Blood: {t?.Name} ({t?.StringId}) is won over ({_tally}/{_goal}).");
            ClearCooldown(t);
            EndPersuasionSafe();
            _won = true;
        }

        private void OnRecLost()
        {
            Hero t = _target;
            int penalty = RejectionPenalty();
            SotorLog.Info($"Path of Blood: {t?.Name} ({t?.StringId}) turns you down ({_tally}/{_goal}, '{_noLine}'); relation "
                          + $"{penalty}, no new attempt for {RetryCooldownDays} days.");
            if (t != null && _tasks != null && _tasks.Count > 0)
            {
                ChangeRelationAction.ApplyPlayerRelation(t, penalty, false, true);
                BeginCooldown(t);
            }
            EndPersuasionSafe();
        }

        private void KissInTheDark()
        {
            SotorLog.Info($"Path of Blood: the Blood Kiss given to {_target?.Name}; the fade.");

            _pendingTurn = _target;
            _pendingElder = true;
            FadeKiss(true);
            After(KissFadeOut + KissBlack, () => { if (_kissBlack) FadeKiss(false); });
        }

        private void OnKissGiven()
        {
            _pendingTurn = _target;
            _pendingElder = true;
            LeaveEncounterLikeNative();
        }

        private const float KissFadeOut = 0.6f, KissBlack = 1.2f, KissFadeIn = 1.0f;
        private static bool _kissBlack;

        private static void FadeKiss(bool toBlack)
        {
            _kissBlack = toBlack;
            try
            {
#if BL13
                var view = Mission.Current?.GetMissionBehavior<TaleWorlds.MountAndBlade.View.MissionViews.MissionCameraFadeView>();
                if (toBlack) view?.BeginFadeOut(KissFadeOut);
                else view?.BeginFadeIn(KissFadeIn);
#else
                if (toBlack) ScreenFadeController.BeginFadeOut(KissFadeOut);
                else ScreenFadeController.BeginFadeIn(KissFadeIn);
#endif
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Path of Blood: the fade {(toBlack ? "out" : "in")} failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void After(float seconds, Action then, int startedAt = -1)
        {
            int start = startedAt < 0 ? Environment.TickCount : startedAt;
            SotorNextFrame.Run(() =>
            {
                if (Environment.TickCount - start < seconds * 1000f) After(seconds, then, start);
                else then();
            });
        }

        private bool CanOffer()
        {
            if (!SotorMythicPathBehavior.IsVampire(Hero.MainHero) || !SotorBloodPath.AtLeast(SotorBloodPath.House)) return false;
            Hero hero = Hero.OneToOneConversationHero;
            return IsTurnable(hero) && hero.Clan == Clan.PlayerClan;
        }

        public static bool IsTurnable(Hero hero)
        {
            Hero main = Hero.MainHero;
            if (hero == null || main == null || hero == main || hero.CharacterObject == null) return false;
            if (!hero.IsAlive || hero.IsChild || hero.IsPrisoner) return false;
            bool lord = hero.IsLord;
            bool companion = hero.Clan == Clan.PlayerClan && (hero.IsPlayerCompanion || hero.IsWanderer);
            if (!lord && !companion) return false;
            if (SotorMythicPathBehavior.IsThrall(hero) || SotorUndeadLordsBehavior.IsUndead(hero)) return false;
            return !IsVampireRace(hero);
        }

        private static bool IsVampireRace(Hero hero)
        {
            int race = SotorMythicTransform.RaceIndex(SotorUndeadLordsBehavior.VampireRaceId);
            return race > 0 && hero.CharacterObject.Race == race;
        }

        private void OnOffered()
        {
            ResetConversation();
            _target = Hero.OneToOneConversationHero;
            if (_target == null) return;
            SotorLog.Info($"Blood Kiss: offered to {_target.Name} ({_target.StringId}, clan {_target.Clan?.StringId}, "
                          + $"relation {(int)_target.GetRelationWithPlayer()}, inClan={_target.Clan == Clan.PlayerClan}, "
                          + $"spouse={_target == Hero.MainHero.Spouse}).");
        }

        private void ResetConversation()
        {
            _target = null;
            _tasks = null;
            _kinds.Clear();
            _results.Clear();
            _optionIds.Clear();
            _named = null;
            _goal = 0;
            _tally = 0;
            _loggedRefusal = Refusal.None;
            _recruit = false;
            _row = 0;
            _won = false;
            _noLine = null;
        }

        private Refusal ResolveRefusal(Hero t, out int daysLeft)
        {
            daysLeft = 0;
            if (t == null) return Refusal.None;
            if (IsRoyal(t) && t != Hero.MainHero.Spouse) return Refusal.Royal;
            daysLeft = DaysLeft(t);
            if (daysLeft > 0) return Refusal.Recent;

            if (t.Clan == Clan.PlayerClan) return Refusal.None;

            if (_recruit && !t.IsFriend(Hero.MainHero)) return Refusal.Stranger;
            MobileParty party = t.PartyBelongedTo;
            if (party != null && party != MobileParty.MainParty && (party.Army != null || party.AttachedTo != null)
                && party.Army?.LeaderParty != MobileParty.MainParty)
                return Refusal.Army;

            if (party?.MapEvent != null || party?.SiegeEvent != null || MobileParty.MainParty?.MapEvent != null
                || PlayerEncounter.EncounteredBattle != null)
                return Refusal.Battle;
            return Refusal.None;
        }

        private bool GateRefuses()
        {
            Hero t = _target ?? Hero.OneToOneConversationHero;
            Refusal r = ResolveRefusal(t, out int days);
            if (r == Refusal.None) return false;
            TextObject line;
            switch (r)
            {
                case Refusal.Royal:
                    line = SotorText.GetObject("sotor_kiss_refuse_royal");

                    line.SetTextVariable("CLAN", RoyalClanOf(t)?.Name ?? t.Clan?.Name ?? TextObject.GetEmpty());
                    line.SetTextVariable("KINGDOM", RoyalClanOf(t)?.Kingdom?.Name ?? t.Clan?.Kingdom?.Name ?? TextObject.GetEmpty());
                    break;
                case Refusal.Recent:
                    line = SotorText.GetObject("sotor_kiss_refuse_recent");
                    line.SetTextVariable("DAYS", days);
                    break;
                case Refusal.Relation:
                    line = SotorText.GetObject("sotor_kiss_refuse_relation");
                    break;
                case Refusal.Battle:
                    line = SotorText.GetObject("sotor_kiss_refuse_battle");
                    break;
                case Refusal.Stranger:
                    line = SotorText.GetObject(StrangerLineId(t));
                    break;
                default:
                    line = SotorText.GetObject("sotor_kiss_refuse_army");
                    break;
            }
            _shownRefusal = r;
            MBTextManager.SetTextVariable("SOTOR_KISS_REFUSE", line);
            if (_loggedRefusal != r)
            {
                _loggedRefusal = r;
                SotorLog.Info($"Blood Kiss: {t.Name} refuses outright: {r} (relation {(int)t.GetRelationWithPlayer()}, "
                              + $"royal={IsRoyal(t)}, days left={days}, army={t.PartyBelongedTo?.Army != null}).");
            }
            return true;
        }

        private void OnRefused()
        {

            Hero t = _target ?? Hero.OneToOneConversationHero;
            if (_shownRefusal == Refusal.Stranger && t != null)
            {
                int penalty = RejectionPenalty();
                ChangeRelationAction.ApplyPlayerRelation(t, penalty);
                SotorLog.Info($"Path of Blood: {t.Name} turns the Order's pitch down as a stranger (relation now {(int)t.GetRelationWithPlayer()}, {penalty}).");
            }
            _shownRefusal = Refusal.None;
            _target = null;
        }

        private const int SaltStranger = 7193, StrangerLines = 4;

        private static string StrangerLineId(Hero t)
        {
            var written = new List<string>();
            for (int i = 1; i <= StrangerLines; i++)
            {
                string id = "sotor_vp2_rec_stranger_" + i;
                string text = SotorText.Get(id, "");
                if (!string.IsNullOrWhiteSpace(text)) written.Add(id);
            }
            if (written.Count == 0) return "sotor_kiss_refuse_relation";
            int k = (int)(t.RandomFloatWithSeed(SaltStranger) * written.Count);
            return written[Math.Max(0, Math.Min(written.Count - 1, k))];
        }

        private bool GateListens()
        {
            Hero t = _target ?? Hero.OneToOneConversationHero;
            if (t == null || ResolveRefusal(t, out _) != Refusal.None) return false;
            string id = t == Hero.MainHero.Spouse ? "sotor_kiss_listen_spouse"
                : t.Clan == Clan.PlayerClan ? "sotor_kiss_listen_clan" : "sotor_kiss_listen";
            MBTextManager.SetTextVariable("SOTOR_KISS_LISTEN", SotorText.GetObject(id));
            return true;
        }

        private void StartKissPersuasion()
        {
            Hero t = _target ?? Hero.OneToOneConversationHero;
            if (t == null) return;
            _target = t;
            try
            {
                BuildTasks(t);
            }
            catch (Exception ex)
            {

                SotorLog.Error($"Blood Kiss: building the persuasion for {t.Name} failed ({ex.GetType().Name}): {ex.Message}");
                _tasks = new List<PersuasionTask>();
                _kinds.Clear();
                _results.Clear();
                _optionIds.Clear();
            }
            _goal = Math.Max(2, _tasks.Count - 1);
            _tally = 0;
            ConversationManager.StartPersuasion(_goal, SuccessValue, FailValue, CriticalSuccessValue, CriticalFailValue,
                0f, PersuasionDifficulty.Medium);
            var parts = new List<string>();
            for (int i = 0; i < _tasks.Count; i++)
            {
                var opts = _tasks[i].Options.Select(o => $"{(_optionIds.TryGetValue(o, out string oid) ? oid : "?")}:{o.SkillUsed?.StringId}/{o.ArgumentStrength}{(o.GivesCriticalSuccess ? "*" : "")}");
                parts.Add($"{_kinds[i]}[{string.Join(", ", opts)}]");
            }
            SotorLog.Info($"Blood Kiss: persuading {t.Name}, needs {_goal} of {_tasks.Count} reservation(s), named={_named?.Name}: {string.Join(" ", parts)}.");
        }

        private void BuildTasks(Hero t)
        {
            _tasks = new List<PersuasionTask>();
            _kinds.Clear();
            _results.Clear();
            _optionIds.Clear();
            _named = null;

            bool inClan = t.Clan == Clan.PlayerClan;
            AddTrust(t);
            if (!inClan)
            {
                Kingdom realm = t.Clan?.Kingdom;
                Hero liege = realm?.Leader;
                bool foreignLiege = liege != null && liege.IsAlive && liege != t && liege != Hero.MainHero && realm != Clan.PlayerClan.Kingdom;
                Hero head = t.Clan?.Leader;
                if (foreignLiege)
                {
                    _named = liege;
                    AddOath(t, liege);
                    AddLoyalty(t, liege);
                }
                else if (head != null && head != t && head != Hero.MainHero && head.IsAlive)
                {
                    _named = head;
                    AddLoyalty(t, head);
                }
                else if (head == t)
                {
                    AddKin(t);
                }
            }
            AddThirst(t, inClan);
        }

        private PersuasionTask NewTask(Reservation kind, string spokenId, string failId, Hero named)
        {
            var task = new PersuasionTask((int)kind)
            {
                SpokenLine = Line(spokenId, named),
                FinalFailLine = Line(failId, named),
            };
            _tasks.Add(task);
            _kinds.Add(kind);
            _results.Add(-1);
            return task;
        }

        private static TextObject Line(string id, Hero named)
        {
            TextObject text = SotorText.GetObject(id);
            if (named?.CharacterObject != null) StringHelpers.SetCharacterProperties("LIEGE", named.CharacterObject, text);
            return text;
        }

        private void AddOption(PersuasionTask task, SkillObject skill, TraitObject trait, PersuasionArgumentStrength strength,
            bool crit, string id, Hero named)
        {
            if (skill == null) skill = DefaultSkills.Charm;
            int skillValue = Hero.MainHero.GetSkillValue(skill);
            var shifted = Shift(strength, SotorArgumentPool.SkillStrengthShift(skillValue));
            var option = new PersuasionOptionArgs(skill, trait, TraitEffect.Positive, shifted, crit, Line(id, named),
                null, false, true);
            task.AddOptionToTask(option);
            _optionIds[option] = id;
        }

        private static PersuasionArgumentStrength Shift(PersuasionArgumentStrength strength, int steps)
        {
            int v = (int)strength + steps;
            if (v < (int)PersuasionArgumentStrength.ExtremelyHard) v = (int)PersuasionArgumentStrength.ExtremelyHard;
            if (v > (int)PersuasionArgumentStrength.ExtremelyEasy) v = (int)PersuasionArgumentStrength.ExtremelyEasy;
            return (PersuasionArgumentStrength)v;
        }

        private static int Trait(Hero hero, TraitObject trait) => hero == null || trait == null ? 0 : hero.GetTraitLevel(trait);

        private void AddTrust(Hero t)
        {
            float rel = t.GetRelationWithPlayer();
            PersuasionArgumentStrength s;
            string spoken;
            if (rel >= 50f) { s = PersuasionArgumentStrength.VeryEasy; spoken = "sotor_kiss_trust_dear"; }
            else if (rel >= 20f) { s = PersuasionArgumentStrength.Easy; spoken = "sotor_kiss_trust_friend"; }
            else if (rel > 0f) { s = PersuasionArgumentStrength.Normal; spoken = "sotor_kiss_trust_stranger"; }
            else if (rel > -10f) { s = PersuasionArgumentStrength.Hard; spoken = "sotor_kiss_trust_wary"; }
            else { s = PersuasionArgumentStrength.VeryHard; spoken = "sotor_kiss_trust_wary"; }

            var task = NewTask(Reservation.Trust, spoken, "sotor_kiss_fail_trust", null);
            AddOption(task, DefaultSkills.Charm, DefaultTraits.Honor, s, true, "sotor_kiss_trust_arg_word", null);
            AddOption(task, DefaultSkills.Roguery, DefaultTraits.Calculating, s, false, "sotor_kiss_trust_arg_dead", null);
            AddOption(task, DefaultSkills.Leadership, DefaultTraits.Valor, rel >= 20f ? s : s - 1, false, "sotor_kiss_trust_arg_open", null);
        }

        private void AddOath(Hero t, Hero liege)
        {
            int honor = Trait(t, DefaultTraits.Honor);
            int mercy = Trait(t, DefaultTraits.Mercy);
            PersuasionArgumentStrength s;
            string spoken;

            if (t.IsEnemy(liege)) { s = PersuasionArgumentStrength.Easy; spoken = "sotor_kiss_oath_enemy"; }
            else if (honor > 0) { s = PersuasionArgumentStrength.VeryHard; spoken = "sotor_kiss_oath_honor"; }
            else if (honor + mercy < 0) { s = PersuasionArgumentStrength.Easy; spoken = "sotor_kiss_oath_loose"; }
            else { s = PersuasionArgumentStrength.Normal; spoken = "sotor_kiss_oath_plain"; }

            var task = NewTask(Reservation.Oath, spoken, "sotor_kiss_fail_oath", liege);
            if (Trait(liege, DefaultTraits.Honor) + Trait(liege, DefaultTraits.Mercy) < 0)
                AddOption(task, DefaultSkills.Charm, DefaultTraits.Mercy, PersuasionArgumentStrength.Normal, false, "sotor_kiss_oath_arg_evil", liege);
            if (Trait(liege, DefaultTraits.Honor) < 0)
                AddOption(task, DefaultSkills.Charm, DefaultTraits.Honor, s + 1, false, "sotor_kiss_oath_arg_liar", liege);
            AddOption(task, DefaultSkills.Roguery, DefaultTraits.Calculating, s, true, "sotor_kiss_oath_arg_life", liege);
            AddOption(task, DefaultSkills.Charm, DefaultTraits.Calculating, PersuasionArgumentStrength.Hard, false, "sotor_kiss_oath_arg_politics", liege);
        }

        private void AddLoyalty(Hero t, Hero liege)
        {
            PersuasionArgumentStrength s;
            string spoken;

            if (t.IsEnemy(liege)) { s = PersuasionArgumentStrength.VeryEasy; spoken = "sotor_kiss_loyal_enemy"; }
            else if (t.IsFriend(liege)) { s = PersuasionArgumentStrength.VeryHard; spoken = "sotor_kiss_loyal_friend"; }
            else if (SharedIdeology(t, liege)) { s = PersuasionArgumentStrength.Hard; spoken = "sotor_kiss_loyal_belief"; }
            else if ((Trait(t, DefaultTraits.Mercy) > 0 && Trait(liege, DefaultTraits.Mercy) > 0)
                     || (Trait(t, DefaultTraits.Honor) > 0 && Trait(liege, DefaultTraits.Honor) > 0))
            { s = PersuasionArgumentStrength.Hard; spoken = "sotor_kiss_loyal_upright"; }
            else { s = PersuasionArgumentStrength.Normal; spoken = "sotor_kiss_loyal_plain"; }

            var task = NewTask(Reservation.Loyalty, spoken, "sotor_kiss_fail_loyal", liege);
            if (liege.IsEnemy(t))
                AddOption(task, DefaultSkills.Charm, DefaultTraits.Generosity, s, false, "sotor_kiss_loyal_arg_hate", liege);
            else if (Trait(liege, DefaultTraits.Generosity) < 0)
                AddOption(task, DefaultSkills.Charm, DefaultTraits.Generosity, s, false, "sotor_kiss_loyal_arg_stingy", liege);
            else
                AddOption(task, DefaultSkills.Charm, DefaultTraits.Valor, s - 1, false, "sotor_kiss_loyal_arg_repaid", liege);
            AddOption(task, DefaultSkills.Leadership, DefaultTraits.Valor, s, true, "sotor_kiss_loyal_arg_blood", liege);
            if (Trait(t, DefaultTraits.Mercy) > 0 && Trait(liege, DefaultTraits.Mercy) < 0)
                AddOption(task, DefaultSkills.Charm, DefaultTraits.Mercy, s, false, "sotor_kiss_loyal_arg_cruel", liege);
            AddOption(task, DefaultSkills.Charm, DefaultTraits.Calculating, s, false, "sotor_kiss_loyal_arg_self", liege);
        }

        private static bool SharedIdeology(Hero a, Hero b)
        {
            return (Trait(a, DefaultTraits.Egalitarian) > 0 && Trait(b, DefaultTraits.Egalitarian) > 0)
                   || (Trait(a, DefaultTraits.Oligarchic) > 0 && Trait(b, DefaultTraits.Oligarchic) > 0)
                   || (Trait(a, DefaultTraits.Authoritarian) > 0 && Trait(b, DefaultTraits.Authoritarian) > 0);
        }

        private void AddKin(Hero t)
        {
            PersuasionArgumentStrength s = Trait(t, DefaultTraits.Honor) > 0 ? PersuasionArgumentStrength.Hard : PersuasionArgumentStrength.Normal;
            var task = NewTask(Reservation.Kin, "sotor_kiss_kin_lead", "sotor_kiss_fail_kin", null);
            bool heir = false;
            try
            {
                heir = t.Clan != null && t.Clan.GetHeirApparents().Count > 0;
            }
            catch
            {

            }
            if (heir) AddOption(task, DefaultSkills.Charm, DefaultTraits.Generosity, s, false, "sotor_kiss_kin_arg_heir", null);
            AddOption(task, DefaultSkills.Leadership, DefaultTraits.Valor, s, true, "sotor_kiss_kin_arg_blood", null);
            AddOption(task, DefaultSkills.Roguery, DefaultTraits.Calculating, s - 1, false, "sotor_kiss_kin_arg_visit", null);
        }

        private void AddThirst(Hero t, bool inClan)
        {
            int mercy = Trait(t, DefaultTraits.Mercy);
            bool old = t.Age >= OldAge;
            PersuasionArgumentStrength s = mercy > 0 ? PersuasionArgumentStrength.Hard
                : mercy < 0 ? PersuasionArgumentStrength.Easy : PersuasionArgumentStrength.Normal;
            if (old) s = Shift(s, 1);
            string spoken = mercy > 0 ? "sotor_kiss_thirst_mercy" : mercy < 0 ? "sotor_kiss_thirst_cruel"
                : old ? "sotor_kiss_thirst_old" : "sotor_kiss_thirst_plain";

            var task = NewTask(Reservation.Thirst, spoken, "sotor_kiss_fail_thirst", null);
            AddOption(task, DefaultSkills.Charm, DefaultTraits.Valor, s, true, "sotor_kiss_thirst_arg_life", null);
            AddOption(task, DefaultSkills.Leadership, DefaultTraits.Valor, s, false, "sotor_kiss_thirst_arg_power", null);
            AddOption(task, DefaultSkills.Roguery, DefaultTraits.Calculating, Shift(s, mercy < 0 ? 1 : mercy > 0 ? -1 : 0), false,
                "sotor_kiss_thirst_arg_prisoners", null);
            if (inClan)
                AddOption(task, DefaultSkills.Charm, DefaultTraits.Generosity, t == Hero.MainHero.Spouse ? Shift(s, 1) : s, false,
                    "sotor_kiss_thirst_arg_bond", null);
        }

        private PersuasionTask CurrentTask()
        {
            if (_tasks == null) return null;
            foreach (var task in _tasks)
            {
                if (task.Options.Any(o => !o.IsBlocked)) return task;
            }
            return null;
        }

        private static bool Live => ConversationManager.GetPersuasionIsActive();

        private bool HubSuccess()
        {
            if (_tasks == null || !Live || !ConversationManager.GetPersuasionProgressSatisfied()) return false;
            string id = _target != null && _target == Hero.MainHero.Spouse ? "sotor_kiss_success_spouse" : "sotor_kiss_success";
            MBTextManager.SetTextVariable("SOTOR_KISS_SUCCESS", SotorText.GetObject(id));
            return true;
        }

        private bool HubFail()
        {
            if (_tasks == null || !Live || ConversationManager.GetPersuasionProgressSatisfied() || CurrentTask() != null) return false;
            TextObject line = null;
            for (int i = 0; i < _tasks.Count; i++)
            {
                int r = _results[i];
                if (r != (int)PersuasionOptionResult.Success && r != (int)PersuasionOptionResult.CriticalSuccess)
                {
                    line = _tasks[i].FinalFailLine;
                    break;
                }
            }
            MBTextManager.SetTextVariable("SOTOR_KISS_FAIL", line ?? SotorText.GetObject("sotor_kiss_fail_generic"));
            return true;
        }

        private bool HubAttempt()
        {
            if (_tasks == null || !Live || ConversationManager.GetPersuasionProgressSatisfied()) return false;
            var task = CurrentTask();
            if (task == null) return false;
            MBTextManager.SetTextVariable("SOTOR_KISS_TASK", task.SpokenLine ?? TextObject.GetEmpty());
            return true;
        }

        private PersuasionOptionArgs OptionAt(int slot)
        {
            var task = CurrentTask();
            return task != null && slot < task.Options.Count ? task.Options[slot] : null;
        }

        private bool ArgExists(int slot)
        {
            var option = OptionAt(slot);
            if (option == null) return false;
            MBTextManager.SetTextVariable("SOTOR_KISS_ARG_" + (slot + 1), option.Line);
            return true;
        }

        private bool ArgClickable(int slot, out TextObject explanation)
        {
            explanation = TextObject.GetEmpty();
            var option = OptionAt(slot);
            return option != null && !option.IsBlocked;
        }

        private Tuple<PersuasionOptionArgs, PersuasionOptionResult> LastChosen()
        {
            if (_tasks == null || !Live) return null;
            try
            {
                return ConversationManager.GetPersuasionChosenOptions()?.LastOrDefault();
            }
            catch
            {
                return null;
            }
        }

        private bool SetReaction()
        {
            var chosen = LastChosen();
            string id;
            switch (chosen?.Item2)
            {
                case PersuasionOptionResult.CriticalSuccess: id = "sotor_kiss_react_crit"; break;
                case PersuasionOptionResult.Success: id = "sotor_kiss_react_success"; break;
                case PersuasionOptionResult.CriticalFailure: id = "sotor_kiss_react_critfail"; break;
                default: id = "sotor_kiss_react_fail"; break;
            }
            MBTextManager.SetTextVariable("SOTOR_KISS_REACTION", SotorText.GetObject(id));
            return true;
        }

        private void OnReacted()
        {
            var chosen = LastChosen();
            if (chosen?.Item1 == null || _tasks == null) return;
            int index = _tasks.FindIndex(task => task.Options.Contains(chosen.Item1));
            if (index < 0) return;
            _tasks[index].BlockAllOptions();
            _results[index] = (int)chosen.Item2;
            switch (chosen.Item2)
            {
                case PersuasionOptionResult.Success: _tally += 1; break;
                case PersuasionOptionResult.CriticalSuccess: _tally += 2; break;
                case PersuasionOptionResult.CriticalFailure: _tally = Math.Max(0, _tally - 2); break;
            }
            BeginCooldown(_target);
            _optionIds.TryGetValue(chosen.Item1, out string id);
            SotorLog.Info($"Blood Kiss: {_target?.Name} - {_kinds[index]}: {id} ({chosen.Item1.SkillUsed?.StringId}, "
                          + $"{chosen.Item1.ArgumentStrength}) -> {chosen.Item2}, progress {_tally}/{_goal}.");
        }

        private void OnKissWon()
        {
            Hero t = _target;
            SotorLog.Info($"Blood Kiss: {t?.Name} ({t?.StringId}) is won over ({_tally}/{_goal}).");
            ClearCooldown(t);
            EndPersuasionSafe();
            _pendingTurn = t;
            _pendingElder = false;
            LeaveEncounterLikeNative();
        }

        private void OnKissLost()
        {
            Hero t = _target;
            int penalty = RejectionPenalty();
            SotorLog.Info($"Blood Kiss: {t?.Name} ({t?.StringId}) is not convinced ({_tally}/{_goal}); relation {penalty}, "
                          + $"no new attempt for {RetryCooldownDays} days.");
            if (t != null && _tasks != null && _tasks.Count > 0)
            {
                ChangeRelationAction.ApplyPlayerRelation(t, penalty, false, true);
                BeginCooldown(t);
            }
            EndPersuasionSafe();
        }

        private void OnAbandoned()
        {
            SotorLog.Info($"Blood Kiss: the player backed out with {_target?.Name} ({_tally}/{_goal}).");
            EndPersuasionSafe();
        }

        private void EndPersuasionSafe()
        {
            try
            {
                if (ConversationManager.GetPersuasionIsActive()) ConversationManager.EndPersuasion();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Kiss: ending the persuasion failed ({ex.GetType().Name}): {ex.Message}");
            }
            _tasks = null;
        }

        private int DaysLeft(Hero hero)
        {
            if (hero == null || RetryCooldownDays <= 0 || _heardAt == null) return 0;
            if (!_heardAt.TryGetValue(hero.StringId, out CampaignTime at)) return 0;
            float elapsed = at.ElapsedDaysUntilNow;
            if (elapsed >= RetryCooldownDays) return 0;
            return (int)Math.Ceiling(RetryCooldownDays - elapsed);
        }

        private void BeginCooldown(Hero hero)
        {
            if (hero == null || RetryCooldownDays <= 0) return;
            if (_heardAt == null) _heardAt = new Dictionary<string, CampaignTime>();
            _heardAt[hero.StringId] = CampaignTime.Now;
        }

        private void ClearCooldown(Hero hero)
        {
            if (hero != null) _heardAt?.Remove(hero.StringId);
        }

        private static void LeaveEncounterLikeNative()
        {
            try
            {
                if (PlayerEncounter.Current != null
                    && Campaign.Current.ConversationManager.ConversationParty == PlayerEncounter.EncounteredMobileParty
                    && (PlayerEncounter.EncounteredBattle != null
                        || PlayerEncounter.EncounterSettlement?.Party.MapEvent != null
                        || PlayerEncounter.EncounterSettlement?.Party.SiegeEvent != null
                        || (PlayerEncounter.EncounterSettlement == null && Settlement.CurrentSettlement == null)))
                {
                    PlayerEncounter.LeaveEncounter = true;
                }
            }
            catch (Exception ex)
            {
                SotorLog.Error($"Blood Kiss: LeaveEncounterLikeNative failed: {ex.GetType().Name}: {ex.Message}");
            }
        }

        private void OnConversationEnded(IEnumerable<CharacterObject> characters)
        {

            bool afterDuel = _duelTalk;
            if (afterDuel)
            {
                _duelTalk = false;
                _duelTalkOpening = false;
                _duelLordId = "";
                SotorNextFrame.Run(FinishDuelMenu);
            }
            if (_tasks != null) EndPersuasionSafe();

            if (_kissBlack) FadeKiss(false);
            Hero turn = _pendingTurn;
            bool toElder = _pendingElder;
            _pendingTurn = null;
            _pendingElder = false;
            ResetConversation();
            if (turn != null)
            {
                Turn(turn, toElder);
                TryRunPending();
            }
        }

        private void Turn(Hero hero, bool toElder = false)
        {
            var path = SotorMythicPathBehavior.Current;
            if (hero == null || !hero.IsAlive || path == null)
            {
                SotorLog.Warn($"Blood Kiss: cannot turn {hero?.StringId} (alive={hero?.IsAlive}, path={(path != null)}).");
                return;
            }
            bool wasInClan = hero.Clan == Clan.PlayerClan;
            Clan oldClan = hero.Clan;
            Kingdom oldRealm = oldClan?.Kingdom;
            Hero oldLiege = oldRealm?.Leader;
            bool leftRealm = !wasInClan && oldRealm != null && oldRealm != Clan.PlayerClan.Kingdom;

            if (hero.IsLord && !wasInClan && SotorBloodPath.OnPath)
            {
                try
                {
                    SotorBloodPath.AddTurnedLord(hero);
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Path of Blood: counting {hero.Name} failed ({ex.GetType().Name}): {ex.Message}");
                }
            }

            if (toElder && !wasInClan)
            {
                MakeVampire(hero, path);
                Queue(ref _pendingJoin, hero.StringId);
                SotorLog.Info($"Path of Blood: {hero.Name} is turned; he joins the Elder's realm on the map.");
                return;
            }

            MakeVampire(hero, path);

            if (!wasInClan)
            {
                try
                {
                    if (MoveToPlayerClan(hero, oldClan)) Queue(ref _pendingDestroy, oldClan.StringId);
                }
                catch (Exception ex)
                {
                    SotorLog.Error($"Blood Kiss: moving {hero.Name} into your clan failed ({ex.GetType().Name}): {ex.Message}\n{ex.StackTrace}");
                }

                try
                {
                    RelationHits(hero, oldClan, oldLiege, leftRealm);
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Blood Kiss: the relation hits failed ({ex.GetType().Name}): {ex.Message}");
                }
            }

            CheckRoyal(hero);

            try
            {
                TextObject title = SotorText.GetObject(wasInClan ? "sotor_kiss_scene_title_clan" : "sotor_kiss_scene_title");
                title.SetTextVariable("NAME", hero.Name);
                _pendingScenes.Add(new SotorBloodKissScene(hero, title));
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Kiss: the cutscene could not be made ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static void TurnBride(Hero bride)
        {
            if (bride?.CharacterObject == null || !bride.IsAlive) return;
            try
            {
                SotorUndeadLordsBehavior.EndPregnancy(bride);
                int race = SotorMythicTransform.RaceIndex(SotorUndeadLordsBehavior.VampireRaceId);
                if (race > 0) bride.CharacterObject.Race = race;
                else SotorLog.Warn($"Blood Kiss: race {SotorUndeadLordsBehavior.VampireRaceId} did not load ({race}); the bride {bride.Name} keeps her look.");
                SotorLog.Info($"Blood Kiss: the bride {bride.Name} ({bride.StringId}) is a vampire, race {race}; not a thrall, still of {bride.Clan?.Name}.");
            }
            catch (Exception ex)
            {
                SotorLog.Error($"Blood Kiss: turning the bride {bride.Name} failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static void BrideKissFade()
        {
            FadeKiss(true);
            After(KissFadeOut + KissBlack, () => { if (_kissBlack) FadeKiss(false); });
        }

        internal static void MakeVampire(Hero hero, SotorMythicPathBehavior path)
        {
            try
            {
                SotorUndeadLordsBehavior.EndPregnancy(hero);
                int race = SotorMythicTransform.RaceIndex(SotorUndeadLordsBehavior.VampireRaceId);
                if (race > 0) hero.CharacterObject.Race = race;
                else SotorLog.Warn($"Blood Kiss: race {SotorUndeadLordsBehavior.VampireRaceId} did not load ({race}); {hero.Name} keeps his look.");
                path.AddThrall(hero);
                SotorLog.Info($"Blood Kiss: {hero.Name} ({hero.StringId}) is a thrall, race {race}. {path.Describe()}.");
            }
            catch (Exception ex)
            {
                SotorLog.Error($"Blood Kiss: turning {hero.Name} failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void JoinElder(Hero hero)
        {
            if (hero == null || !hero.IsAlive)
            {
                SotorLog.Warn($"Path of Blood: {hero?.StringId} cannot join your clan (alive={hero?.IsAlive}).");
                return;
            }
            Clan oldClan = hero.Clan;
            Kingdom oldRealm = oldClan?.Kingdom;
            Hero oldLiege = oldRealm?.Leader;
            SceneNotificationData scene = null;

            if (hero.Clan != Clan.PlayerClan)
            {
                try
                {
                    Clan from = hero.Clan;
                    if (MoveToPlayerClan(hero, from)) Queue(ref _pendingDestroy, from?.StringId);
                }
                catch (Exception ex)
                {
                    SotorLog.Error($"Blood Kiss: moving {hero.Name} into your clan failed ({ex.GetType().Name}): {ex.Message}\n{ex.StackTrace}");
                }
            }

            try
            {

                TextObject title = SotorText.GetObject("sotor_vp2_rec_scene_title");
                title.SetTextVariable("NAME", hero.Name);
                title.SetTextVariable("KINGDOM", SotorElderKingdom.RealmName);
                scene = new SotorElderJoinScene(hero, SotorElderKingdom.SceneBanner(), title);
                SotorLog.Info($"Path of Blood: {hero.Name}'s join scene, {(SotorElderJoinScene.PlayerRules ? "you" : "the Elder")} on the throne.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Path of Blood: the Elder's cutscene could not be made ({ex.GetType().Name}): {ex.Message}; the Blood Kiss scene instead.");
                try
                {
                    TextObject title = SotorText.GetObject("sotor_kiss_scene_title");
                    title.SetTextVariable("NAME", hero.Name);
                    scene = new SotorBloodKissScene(hero, title);
                }
                catch (Exception ex2)
                {
                    SotorLog.Warn($"Blood Kiss: the cutscene could not be made ({ex2.GetType().Name}): {ex2.Message}");
                }
            }

            try
            {
                bool leftRealm = oldRealm != null && oldRealm != Clan.PlayerClan.Kingdom && hero.Clan?.Kingdom != oldRealm;
                RelationHits(hero, oldClan, oldLiege, leftRealm);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Kiss: the relation hits failed ({ex.GetType().Name}): {ex.Message}");
            }

            if (scene != null) _pendingScenes.Add(scene);
            SotorLog.Info($"Path of Blood: {hero.Name} is now of {hero.Clan?.Name} ({hero.Clan?.StringId}), party {hero.PartyBelongedTo?.Name}; "
                          + $"the cutscene shows him joining the Elder's kingdom; lords counted {SotorBloodPath.LordsCounted}/{SotorBloodPath.LordsNeeded}.");

            SotorMythicPathBehavior.Current?.RefreshQuest();
        }

        private static readonly MethodInfo NativeClanChange =
            AccessTools.Method(typeof(MarriageAction), "HandleClanChangeAfterMarriageForHero");

        private static bool MoveToPlayerClan(Hero hero, Clan oldClan) => MoveToClan(hero, oldClan, Clan.PlayerClan, true);

        internal static bool MoveToClan(Hero hero, Clan oldClan, Clan clan, bool intoMainParty)
        {
            if (hero.IsKingdomLeader)
            {

                SotorLog.Warn($"Blood Kiss: {hero.Name} rules a kingdom; he stays where he is.");
                return false;
            }
            bool wasLeader = oldClan != null && oldClan.Leader == hero;
            if (wasLeader)
            {

                ChangeClanLeaderAction.ApplyWithoutSelectedNewLeader(oldClan);
                SotorLog.Info($"Blood Kiss: {oldClan.Name} passes from {hero.Name} to {oldClan.Leader?.Name}.");
            }

            if (oldClan == null)
            {
                hero.Clan = clan;
            }
            else if (NativeClanChange != null)
            {
                NativeClanChange.Invoke(null, new object[] { hero, clan });
            }
            else
            {
                SotorLog.Warn("Blood Kiss: MarriageAction.HandleClanChangeAfterMarriageForHero not found; using SOTOR's copy of it.");
                ClanChangeCopy(hero, clan);
            }

            if (hero.CompanionOf != null) hero.CompanionOf = null;
            if (hero.Occupation != Occupation.Lord) hero.SetNewOccupation(Occupation.Lord);
            if (hero.Clan != clan) hero.Clan = clan;

            if (intoMainParty && hero.PartyBelongedTo == null && !hero.IsPrisoner && MobileParty.MainParty != null)
            {
                if (hero.HeroState != Hero.CharacterStates.Active) hero.ChangeState(Hero.CharacterStates.Active);
                AddHeroToPartyAction.Apply(hero, MobileParty.MainParty, false);
            }
            SotorLog.Info($"Blood Kiss: {hero.Name} left {oldClan?.Name} ({oldClan?.StringId}) and joined {(clan == Clan.PlayerClan ? "your clan" : clan.Name.ToString())} "
                          + $"(state {hero.HeroState}, party {hero.PartyBelongedTo?.Name}).");

            return oldClan != null && NoAdultLord(oldClan);
        }

        internal bool BrideJoinsYou(Hero bride)
        {
            Clan old = bride?.Clan;
            if (old == Clan.PlayerClan) return true;
            if (old == null || Hero.MainHero == null) return false;
            bool last = !old.Heroes.Any(h => h != bride && h.Clan == old && h.IsAlive && !h.IsChild && h.IsLord);
            if (last)
            {
                foreach (var s in old.Settlements.ToList())
                {
                    try { ChangeOwnerOfSettlementAction.ApplyByDefault(Hero.MainHero, s); }
                    catch (Exception ex) { SotorLog.Warn($"Red Wedding: {s.Name} could not pass to you ({ex.GetType().Name}): {ex.Message}"); }
                }
            }
            if (MoveToClan(bride, old, Clan.PlayerClan, true)) Queue(ref _pendingDestroy, old.StringId);
            bool joined = bride.Clan == Clan.PlayerClan;
            if (joined)
                SotorLog.Info($"Red Wedding: the bride {bride.Name} left {old.Name} for your clan{(last ? "; its fiefs are yours and the house ends" : $"; {old.Leader?.Name} heads it now")}.");
            else
                SotorLog.Warn($"Red Wedding: the bride {bride.Name} could NOT leave {old.Name} (a ruler of a kingdom: {bride.IsKingdomLeader}).");
            return joined;
        }

        internal int EndTheHouse(Clan clan, Hero spare)
        {
            if (clan == null || clan == Clan.PlayerClan || clan.IsEliminated || Hero.MainHero == null) return 0;
            foreach (var s in clan.Settlements.ToList())
            {
                try { ChangeOwnerOfSettlementAction.ApplyByDefault(Hero.MainHero, s); }
                catch (Exception ex) { SotorLog.Warn($"Red Wedding: {s.Name} could not pass to you ({ex.GetType().Name}): {ex.Message}"); }
            }
            int dead = 0;
            foreach (Hero h in clan.Heroes.Where(h => h != null && h != spare && h != Hero.MainHero && h.Clan == clan && h.IsAlive && !h.IsChild && h.IsLord).ToList())
            {
                try { KillCharacterAction.ApplyByMurder(h, Hero.MainHero, false); dead++; }
                catch (Exception ex) { SotorLog.Warn($"Red Wedding: {h.Name} of {clan.Name} could not be killed ({ex.GetType().Name}): {ex.Message}"); }
            }
            if (!clan.IsEliminated) Queue(ref _pendingDestroy, clan.StringId);
            SotorLog.Info($"Red Wedding: the house of {clan.Name} ends: {dead} more of its lords dead, its fiefs yours, the clan destroyed on the map.");
            return dead;
        }

        private static bool NoAdultLord(Clan clan)
        {
            return !clan.IsEliminated && !clan.Heroes.Any(h => h.Clan == clan && h.IsAlive && !h.IsChild && h.IsLord);
        }

        private void TryRunPending()
        {
            if (_pendingScenes.Count == 0 && string.IsNullOrEmpty(_pendingDestroy) && string.IsNullOrEmpty(_pendingJoin)
                && string.IsNullOrEmpty(_pendingKingdomEnd)) return;
            if (Mission.Current != null) return;
            if (Campaign.Current?.ConversationManager?.IsConversationInProgress == true) return;

            foreach (string id in TakeAll(ref _pendingJoin))
            {
                try
                {
                    JoinElder(Campaign.Current?.CampaignObjectManager?.Find<Hero>(id));
                }
                catch (Exception ex)
                {
                    SotorLog.Error($"Path of Blood: the oath of {id} to the Elder failed ({ex.GetType().Name}): {ex.Message}");
                }
            }

            foreach (string id in TakeAll(ref _pendingDestroy))
            {
                try
                {
                    Clan clan = Clan.All.FirstOrDefault(c => c.StringId == id);

                    if (clan != null && clan != Clan.PlayerClan && clan != SotorElderKingdom.OrderClan && NoAdultLord(clan))
                    {
                        SotorLog.Info($"Blood Kiss: {clan.Name} ({id}) has no adult lord left and is destroyed (ApplyByClanLeaderDeath).");
                        DestroyClanAction.ApplyByClanLeaderDeath(clan);
                    }
                    else
                    {
                        SotorLog.Info($"Blood Kiss: {id} no longer needs destroying (found={clan != null}).");
                    }
                }
                catch (Exception ex)
                {
                    SotorLog.Error($"Blood Kiss: destroying {id} failed ({ex.GetType().Name}): {ex.Message}");
                }
            }

            foreach (string id in TakeAll(ref _pendingKingdomEnd))
            {
                try
                {
                    Kingdom realm = Kingdom.All.FirstOrDefault(k => k.StringId == id);
                    if (realm == null || realm.IsEliminated)
                    {
                        SotorRoyalCourtship.DoneAbsorbing(realm);
                        SotorLog.Info($"King's road: {id} no longer needs ending (found={realm != null}).");
                        continue;
                    }
                    Kingdom mine = Clan.PlayerClan?.Kingdom;
                    if (realm.Clans.Any(c => c != null && !c.IsEliminated) && mine != null && mine != realm)
                        SotorRoyalCourtship.MoveAllClans(realm, mine);
                    SotorRoyalCourtship.DoneAbsorbing(realm);
                    var left = realm.Clans.Where(c => c != null && !c.IsEliminated).ToList();
                    if (left.Count > 0)
                    {

                        if (realm.RulingClan == null || realm.RulingClan.Kingdom != realm || realm.RulingClan.IsEliminated)
                        {
                            Clan heir = left.Where(c => !c.IsUnderMercenaryService).OrderByDescending(c => c.Tier).FirstOrDefault() ?? left[0];
                            ChangeRulingClanAction.Apply(realm, heir);
                        }
                        SotorLog.Warn($"King's road: {realm.Name} still holds {left.Count} clan(s); left standing under {realm.RulingClan?.Name}.");
                        continue;
                    }

                    realm.RulingClan = null;
                    DestroyKingdomAction.Apply(realm);
                    SotorLog.Info($"King's road: {realm.Name} ({id}) is no more (DestroyKingdomAction, no clan left in it).");
                }
                catch (Exception ex)
                {
                    SotorLog.Error($"King's road: ending {id} failed ({ex.GetType().Name}): {ex.Message}");
                }
            }

            var scenes = _pendingScenes.ToList();
            _pendingScenes.Clear();
            foreach (var scene in scenes) ShowScene(scene);
        }

        private static void ClanChangeCopy(Hero hero, Clan newClan)
        {
            Clan clan = hero.Clan;
            if (hero.GovernorOf != null) ChangeGovernorAction.RemoveGovernorOf(hero);
            if (hero.PartyBelongedTo != null)
            {
                if (clan.Kingdom != newClan.Kingdom)
                {
                    if (hero.PartyBelongedTo.Army != null)
                    {
                        if (hero.PartyBelongedTo.Army.LeaderParty == hero.PartyBelongedTo) DisbandArmyAction.ApplyByUnknownReason(hero.PartyBelongedTo.Army);
                        else hero.PartyBelongedTo.Army = null;
                    }
                    FactionHelper.FinishAllRelatedHostileActionsOfNobleToFaction(hero, (IFaction)newClan.Kingdom ?? newClan);
                }
                MobileParty party = hero.PartyBelongedTo;
                bool led = party.LeaderHero == hero;
                party.MemberRoster.RemoveTroop(hero.CharacterObject);
                MakeHeroFugitiveAction.Apply(hero);
                if (led && party.IsLordParty) DisbandPartyAction.StartDisband(party);
            }
            hero.Clan = newClan;
            foreach (Hero h in clan.Heroes) h.UpdateHomeSettlement();
            foreach (Hero h in newClan.Heroes) h.UpdateHomeSettlement();
        }

        private static void RelationHits(Hero hero, Clan oldClan, Hero oldLiege, bool leftRealm)
        {
            Hero main = Hero.MainHero;
            if (leftRealm && oldLiege != null && oldLiege.IsAlive && oldLiege != hero && oldLiege != main)
            {
                ChangeRelationAction.ApplyPlayerRelation(oldLiege, LiegeRelationPenalty, false, true);
                SotorLog.Info($"Blood Kiss: {oldLiege.Name}, the liege {hero.Name} left, {LiegeRelationPenalty}.");
            }
            Hero head = oldClan != null && !oldClan.IsEliminated ? oldClan.Leader : null;
            if (head != null && head.IsAlive && head != hero && head != main && head != oldLiege)
            {
                ChangeRelationAction.ApplyPlayerRelation(head, ClanLeaderRelationPenalty, true, true);
                SotorLog.Info($"Blood Kiss: {head.Name}, head of {oldClan.Name}, {ClanLeaderRelationPenalty}.");
            }
        }

        public static bool InRulingClan(Hero hero)
        {
            Clan clan = hero?.Clan;
            return clan != null && clan != Clan.PlayerClan && clan.Kingdom != null && clan.Kingdom.RulingClan == clan;
        }

        public static bool IsRoyal(Hero hero)
        {
            if (hero == null) return false;
            if (InRulingClan(hero) || InRulingClan(hero.Father) || InRulingClan(hero.Mother)) return true;
            foreach (Hero sibling in hero.Siblings)
            {
                if (InRulingClan(sibling)) return true;
            }
            return false;
        }

        public static Clan RoyalClanOf(Hero hero)
        {
            if (hero == null) return null;
            if (InRulingClan(hero)) return hero.Clan;
            if (InRulingClan(hero.Father)) return hero.Father.Clan;
            if (InRulingClan(hero.Mother)) return hero.Mother.Clan;
            foreach (Hero sibling in hero.Siblings)
            {
                if (InRulingClan(sibling)) return sibling.Clan;
            }
            return null;
        }

        public static bool IsRoyalSpouse(Hero spouse)
        {
            if (spouse == null || spouse != Hero.MainHero?.Spouse) return false;
            var path = SotorMythicPathBehavior.Current;
            if (path != null && !string.IsNullOrEmpty(path.RoyalSpouseId) && path.RoyalSpouseId == spouse.StringId) return true;
            return IsRoyal(spouse);
        }

        private void OnBeforeHeroesMarried(Hero first, Hero second, bool showNotification)
        {
            Hero main = Hero.MainHero;
            Hero spouse = first == main ? second : second == main ? first : null;
            if (spouse == null) return;
            bool royal = InRulingClan(spouse);
            SotorLog.Info($"Blood Kiss: the main hero marries {spouse.Name} ({spouse.StringId}, clan {spouse.Clan?.StringId}), royal={royal}.");
            if (royal) SotorMythicPathBehavior.Current?.NoteRoyalMarriage(spouse);
        }

        private static bool OnRoyalStage(SotorMythicPathBehavior path)
        {
            return path != null && path.Path == SotorPath.Vampire && path.Step == SotorPathStep.Accepted
                   && path.Stage == SotorMythicPathBehavior.BloodRoyal && path.Get(SotorMythicPathBehavior.KRoyalTurned) == 0;
        }

        private static void CheckRoyal(Hero hero)
        {
            try
            {
                if (hero == null || hero != Hero.MainHero.Spouse) return;
                var path = SotorMythicPathBehavior.Current;
                bool royal = IsRoyalSpouse(hero);
                SotorLog.Info($"Blood Kiss: {hero.Name} is the player's spouse, royal={royal}, stage={path?.Stage}, step={path?.Step}.");
                if (!royal || !OnRoyalStage(path)) return;
                path.SetFlag(SotorMythicPathBehavior.KRoyalTurned, true);
                path.RefreshQuest();
                SotorLog.Info($"Blood Kiss: the royal blood is turned ({hero.Name}). {path.Describe()}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Kiss: the royal check failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void OnDailyTick()
        {
            SotorElderKingdom.KeepPeaceWithPlayer();
            try
            {
                var path = SotorMythicPathBehavior.Current;
                Hero spouse = Hero.MainHero?.Spouse;
                if (!OnRoyalStage(path) || spouse == null || !spouse.IsAlive || !SotorMythicPathBehavior.IsThrall(spouse)) return;
                if (!IsRoyalSpouse(spouse)) return;
                path.SetFlag(SotorMythicPathBehavior.KRoyalTurned, true);
                path.RefreshQuest();
                SotorLog.Info($"Blood Kiss: {spouse.Name} took the kiss before stage 5; the royal blood counts. {path.Describe()}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Kiss: the daily royal check failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void ShowScene(SceneNotificationData scene)
        {
            try
            {
                MBInformationManager.ShowSceneNotification(scene);
                SotorLog.Info($"Blood Kiss: cutscene shown ({scene.SceneID}): {scene.TitleText}");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Kiss: the cutscene failed ({ex.GetType().Name}): {ex.Message}; showing the line instead.");
                try
                {
                    InformationManager.ShowInquiry(new InquiryData(SotorText.Rendered("sotor_kiss_scene_head"),
                        scene.TitleText.ToString(), true, false, SotorText.Rendered("sotor_str_ok"), "", null, null));
                }
                catch (Exception ex2)
                {
                    SotorLog.Warn($"Blood Kiss: the fallback popup failed too ({ex2.GetType().Name}): {ex2.Message}");
                }
            }
        }
    }

    public class SotorBloodKissScene : SceneNotificationData
    {
        private const int Audience = 5;
        private readonly Hero _thrall;
        private readonly TextObject _title;

        public SotorBloodKissScene(Hero thrall, TextObject title)
        {
            _thrall = thrall;
            _title = title;
        }

        public override string SceneID => "scn_cutscene_factionjoin";

        public override TextObject TitleText => _title;

        public override RelevantContextType RelevantContext => RelevantContextType.Any;

        public override Banner[] GetBanners()
        {
            Banner banner = Clan.PlayerClan?.Banner;
            return banner == null ? Array.Empty<Banner>() : new[] { banner, banner };
        }

        public override SceneNotificationCharacter[] GetSceneNotificationCharacters()
        {
            var list = new List<SceneNotificationCharacter> { Dressed(_thrall) };
            var seen = new HashSet<Hero> { _thrall };
            var audience = new List<Hero>();
            Clan clan = Clan.PlayerClan;
            if (Hero.MainHero != null) audience.Add(Hero.MainHero);
            if (Hero.MainHero?.Spouse != null) audience.Add(Hero.MainHero.Spouse);
            if (clan != null)
            {
                audience.AddRange(clan.Heroes.OrderByDescending(h => h.Level));
                audience.AddRange(clan.Companions.OrderByDescending(h => h.Level));
            }
            foreach (Hero hero in audience)
            {
                if (list.Count > Audience) break;
                if (hero == null || !hero.IsAlive || hero.IsChild || hero.CharacterObject == null || !seen.Add(hero)) continue;
                list.Add(Dressed(hero));
            }
            return list.ToArray();
        }

        private static SceneNotificationCharacter Dressed(Hero hero)
        {
            return CampaignSceneNotificationHelper.CreateNotificationCharacterFromHero(hero, SotorElderJoinScene.Armor(hero));
        }
    }

    [HarmonyPatch(typeof(Clan), nameof(Clan.GetHeirApparents))]
    public static class SotorThrallHeirPatch
    {
        public static void Postfix(Dictionary<Hero, int> __result)
        {
            if (__result == null || __result.Count == 0) return;
            List<Hero> thralls = null;
            foreach (Hero hero in __result.Keys)
            {
                if (SotorMythicPathBehavior.IsThrall(hero)) (thralls ??= new List<Hero>()).Add(hero);
            }
            if (thralls == null) return;
            foreach (Hero hero in thralls) __result.Remove(hero);
        }
    }
}
