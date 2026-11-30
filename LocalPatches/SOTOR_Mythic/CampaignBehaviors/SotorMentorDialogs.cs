using System;
using SOTOR.AbilitySystem.Missions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Conversation;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.ObjectSystem;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorMentorDialogs
    {
        public const string LichId = "sotor_ancient_lich";
        public const string VampireId = "sotor_elder_vampire";
        public const string VisitingLichId = "sotor_visiting_lich";
        private const int Priority = 300;

        private static int _introStage = 1;

        public static CharacterObject Lich => MBObjectManager.Instance.GetObject<CharacterObject>(LichId);
        public static CharacterObject Vampire => MBObjectManager.Instance.GetObject<CharacterObject>(VampireId);

        private static bool Talking(string id) => CharacterObject.OneToOneConversationCharacter?.StringId == id;
        private static SotorMythicPathBehavior B => SotorMythicPathBehavior.Current;

        public static void Open(SotorPath path)
        {
            var mentor = path == SotorPath.Lich ? Lich : Vampire;
            if (mentor == null)
            {
                SotorLog.Warn($"Mentors: the {path} mentor troop is missing; nothing opened.");
                return;
            }
            try
            {
                CampaignMapConversation.OpenConversation(
                    new ConversationCharacterData(CharacterObject.PlayerCharacter, PartyBase.MainParty),
                    new ConversationCharacterData(mentor, null, true, false));
                SotorLog.Info($"Mentors: conversation with {mentor.StringId} ({B?.Describe()}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mentors: could not open the conversation ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static void AddDialogs(CampaignGameStarter starter)
        {

            SotorLichDialogs.Add(starter);

            SotorBloodPathDialogs.Add(starter);

            SotorGravemootDialogs.Add(starter);

            SotorGravemootTournamentDialogs.Add(starter);

            SotorGravemootInvitation.Add(starter);

            SotorVampireHouseDialogs.Add(starter);
        }

        public static void OnLichAccepted() => OnAccepted(SotorPath.Lich);

        public static void AnnounceBlastOfAgony() => AnnouncePower(AbilitySystem.SotorPowers.BlastOfAgony);

        private static void AddPath(CampaignGameStarter s, string k, string troopId, SotorPath path)
        {
            string p = "sotor_mentor_" + k;

            s.AddDialogLine(p + "_meet1", "start", p + "_meet2", SotorText.Get("sotor_myth_" + k + "_meet1"),
                () => Talking(troopId) && B != null && B.Path == path && B.Step == SotorPathStep.Called, null, Priority);
            s.AddDialogLine(p + "_meet2", p + "_meet2", p + "_meet_choice", SotorText.Get("sotor_myth_" + k + "_meet2"), null, null, Priority);
            s.AddPlayerLine(p + "_accept", p + "_meet_choice", p + "_accepted", SotorText.Get("sotor_myth_" + k + "_accept"), null, null, 100);
            s.AddPlayerLine(p + "_refuse", p + "_meet_choice", p + "_refused", SotorText.Get("sotor_myth_" + k + "_refuse"), null, null, 99);
            s.AddPlayerLine(p + "_fight", p + "_meet_choice", p + "_fight_npc", SotorText.Get("sotor_myth_" + k + "_fight"), null, null, 98);
            s.AddDialogLine(p + "_accepted", p + "_accepted", p + "_gift", SotorText.Get("sotor_myth_" + k + "_accepted"),
                () => { _introStage = 1; return true; }, () => OnAccepted(path), Priority);

            s.AddDialogLine(p + "_gift", p + "_gift", p + "_stage_intro", SotorText.Get("sotor_myth_" + k + "_gift"), null, null, Priority);
            s.AddDialogLine(p + "_refused", p + "_refused", "close_window", SotorText.Get("sotor_myth_" + k + "_refused"), null,
                () => B?.Close(false), Priority);
            s.AddDialogLine(p + "_fight_npc", p + "_fight_npc", "close_window", SotorText.Get("sotor_myth_" + k + "_fight_npc"), null,
                () => Campaign.Current.ConversationManager.ConversationEndOneShot += () => SotorMentorDuel.FirstMeeting(path), Priority);

            s.AddDialogLine(p + "_stage_intro", p + "_stage_intro", p + "_stage_ok", "{SOTOR_MENTOR_LINE}",
                () => { SetLine(IntroId(k, _introStage)); return true; }, null, Priority);
            s.AddPlayerLine(p + "_stage_ok", p + "_stage_ok", "close_window", SotorText.Get("sotor_myth_" + k + "_ok"), null, null, 100);

            s.AddDialogLine(p + "_done", "start", p + "_stage_intro", "{SOTOR_MENTOR_LINE}",
                () =>
                {
                    if (!Talking(troopId) || B == null || B.Path != path || B.Step != SotorPathStep.Accepted || !B.StageTaskDone()) return false;
                    if (path == SotorPath.Vampire && B.Stage == SotorMythicPathBehavior.BloodDuel) return false;
                    SetLine("sotor_myth_" + k + "_done" + B.Stage);
                    _introStage = B.Stage + 1;
                    return true;
                },
                () => B?.Advance(), Priority + 1);

            s.AddDialogLine(p + "_wait", "start", p + "_wait_choice", "{SOTOR_MENTOR_LINE}",
                () =>
                {
                    if (!Talking(troopId) || B == null || B.Path != path || B.Step != SotorPathStep.Accepted) return false;
                    SetReminder(k, path);
                    return true;
                }, null, Priority);
            if (path == SotorPath.Vampire)
            {

                s.AddPlayerLine(p + "_duel_go", p + "_wait_choice", p + "_duel_npc", SotorText.Get("sotor_myth_blood_duel_go"),

                    () => B != null && B.Stage == SotorMythicPathBehavior.BloodDuel, null, 101);
                s.AddDialogLine(p + "_duel_npc", p + "_duel_npc", "close_window", SotorText.Get("sotor_myth_blood_duel_npc"), null,
                    () => Campaign.Current.ConversationManager.ConversationEndOneShot += SotorMentorDuel.LastTest, Priority);

                s.AddPlayerLine(p + "_wed_ask", p + "_wait_choice", p + "_wed_offer", SotorText.Get("sotor_myth_blood_wed_ask"),
                    () => B != null && B.Stage == SotorMythicPathBehavior.BloodRoyal && HasCommonSpouse(), null, 102);
                s.AddDialogLine(p + "_wed_offer", p + "_wed_offer", p + "_wed_choice", SotorText.Get("sotor_myth_blood_wed_offer"), null, null, Priority);
                s.AddPlayerLine(p + "_wed_yes", p + "_wed_choice", p + "_wed_done", SotorText.Get("sotor_myth_blood_wed_yes"), null, null, 100);
                s.AddPlayerLine(p + "_wed_no", p + "_wed_choice", p + "_wed_later", SotorText.Get("sotor_myth_blood_wed_no"), null, null, 99);
                s.AddDialogLine(p + "_wed_done", p + "_wed_done", "close_window", SotorText.Get("sotor_myth_blood_wed_done"), null, Divorce, Priority);
                s.AddDialogLine(p + "_wed_later", p + "_wed_later", "close_window", SotorText.Get("sotor_myth_blood_wed_later"), null, null, Priority);
            }
            s.AddPlayerLine(p + "_ask", p + "_wait_choice", p + "_explain", SotorText.Get("sotor_myth_" + k + "_ask"), null, null, 100);
            s.AddDialogLine(p + "_explain", p + "_explain", p + "_wait_choice", "{SOTOR_MENTOR_LINE}",
                () => { SetLine(IntroId(k, B?.Stage ?? 1)); return true; }, null, Priority);
            s.AddPlayerLine(p + "_bye", p + "_wait_choice", "close_window", SotorText.Get("sotor_myth_" + k + "_bye"), null, null, 99);

            s.AddDialogLine(p + "_risen", "start", p + "_risen_choice", SotorText.Get("sotor_myth_" + k + "_risen_greet"),
                () => Talking(troopId) && B != null && B.Path == path && B.Step == SotorPathStep.Risen, null, Priority);
            s.AddPlayerLine(p + "_risen_ask", p + "_risen_choice", p + "_risen_explain", SotorText.Get("sotor_myth_" + k + "_risen_ask"), null, null, 100);
            s.AddDialogLine(p + "_risen_explain", p + "_risen_explain", p + "_risen_choice", SotorText.Get("sotor_myth_" + k + "_risen_explain"), null, null, Priority);
            s.AddPlayerLine(p + "_risen_bye", p + "_risen_choice", "close_window", SotorText.Get("sotor_myth_" + k + "_bye"), null, null, 99);

            s.AddDialogLine(p + "_none", "start", "close_window", SotorText.Get("sotor_myth_" + k + "_none"),
                () => Talking(troopId), null, Priority - 1);
        }

        private static bool HasCommonSpouse()
        {
            Hero spouse = Hero.MainHero?.Spouse;
            return spouse != null && spouse.IsAlive && !SotorBloodKissBehavior.IsRoyalSpouse(spouse);
        }

        private static void Divorce()
        {
            Hero main = Hero.MainHero;
            Hero ex = main?.Spouse;
            if (ex == null) return;
            try
            {
                SotorDramalordCompat.EndMarriage(main, ex);
                main.Spouse = null;
                Clan home = ex.Father?.Clan != null && ex.Father.Clan != Clan.PlayerClan && !ex.Father.Clan.IsEliminated ? ex.Father.Clan
                          : ex.Mother?.Clan != null && ex.Mother.Clan != Clan.PlayerClan && !ex.Mother.Clan.IsEliminated ? ex.Mother.Clan : null;
                if (home != null && ex.Clan == Clan.PlayerClan)
                {
                    var move = HarmonyLib.AccessTools.Method(typeof(TaleWorlds.CampaignSystem.Actions.MarriageAction), "HandleClanChangeAfterMarriageForHero");
                    if (move != null) move.Invoke(null, new object[] { ex, home });
                }
                TaleWorlds.CampaignSystem.Actions.ChangeRelationAction.ApplyPlayerRelation(ex, -30, true, true);
                var line = SotorText.GetObject("sotor_myth_blood_wed_log");
                line.SetTextVariable("NAME", ex.Name);
                InformationManager.DisplayMessage(new InformationMessage(line.ToString(), Colors.Magenta));
                SotorLog.Info($"Mentors: the Elder Vampire parted the main hero from {ex.Name} ({ex.StringId}); now in clan {ex.Clan?.StringId}.");
            }
            catch (Exception ex2)
            {
                SotorLog.Warn($"Mentors: the divorce failed ({ex2.GetType().Name}): {ex2.Message}");
            }
        }

        private static string IntroId(string k, int stage) => "sotor_myth_" + k + "_stage" + Math.Max(1, stage) + HideoutSuffix(k, stage);

        private static string HideoutSuffix(string k, int stage)
            => k == "lich" && stage == SotorMythicPathBehavior.LichSanctum && !SotorRestlessCryptBehavior.CanMakeBarrows ? "_hideout" : "";

        private static void SetLine(string id)
        {
            var t = SotorText.GetObject(id);
            var b = B;
            if (b != null)
            {
                Hero main = Hero.MainHero;
                t.SetTextVariable("COUNT", CountFor(b));
                t.SetTextVariable("SPELLS", SotorMythicPathBehavior.KnownSpells(main));
                t.SetTextVariable("ENCHANTS", SotorMythicPathBehavior.KnownEnchantments(main));
                t.SetTextVariable("KINGDOM", b.RoyalKingdomName(main?.Spouse));
            }
            MBTextManager.SetTextVariable("SOTOR_MENTOR_LINE", t);
        }

        private static void SetReminder(string k, SotorPath path)
        {
            int stage = Math.Max(1, B?.Stage ?? 1);
            SetLine("sotor_myth_" + k + "_wait" + stage + HideoutSuffix(k, stage));
        }

        private static int CountFor(SotorMythicPathBehavior b)
        {
            if (b.Path == SotorPath.Lich)
            {
                switch (b.Stage)
                {
                    case SotorMythicPathBehavior.LichSouls: return b.Get(SotorMythicPathBehavior.KSouls);
                    case SotorMythicPathBehavior.LichLords: return b.Get(SotorMythicPathBehavior.KLords);
                }
                return 0;
            }
            switch (b.Stage)
            {
                case SotorMythicPathBehavior.BloodFeed: return b.Get(SotorMythicPathBehavior.KFed);
                case SotorMythicPathBehavior.BloodHunt: return b.Get(SotorMythicPathBehavior.KHunt);
                case SotorMythicPathBehavior.BloodThralls: return b.Get(SotorMythicPathBehavior.KThralls);
            }
            return 0;
        }

        internal static void OnAccepted(SotorPath path)
        {
            var b = B;
            if (b == null) return;
            b.Accept();
            if (path == SotorPath.Vampire) SotorMythicTransform.BloodKissPlayer();

        }

        internal static void AnnouncePowerNow(string power) => AnnouncePower(power);

        private static void AnnouncePower(string power)
        {
            try
            {
                var template = AbilitySystem.AbilityFactory.GetTemplate(power);
                var line = SotorText.GetObject("sotor_myth_power_new");
                line.SetTextVariable("NAME", string.IsNullOrEmpty(template?.Name) ? power : template.Name);
                MBInformationManager.AddQuickInformation(line);
                SotorLog.Info($"Mentors: announced the new power {power}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mentors: announcing the new power failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }

    public static class SotorMentorDuel
    {
        public static Action Pending;

        private static Action<bool> _request;

        public static void RequestFight(Action<bool> onResult) => _request = onResult;

        public static Action<bool> TakeRequest()
        {
            var r = _request;
            _request = null;
            return r;
        }

        public static void ClearRequest()
        {
            _request = null;
            _leave = null;
        }

        private static Action _leave;

        public static void RequestLeave(Action onMenu) => _leave = onMenu;

        public static Action TakeLeave()
        {
            var a = _leave;
            _leave = null;
            return a;
        }

        public static void RunPending()
        {
            if (Pending == null || TaleWorlds.MountAndBlade.Mission.Current != null) return;
            var a = Pending;
            Pending = null;
            try
            {
                a();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mentors: the after-fight step failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static void FirstMeeting(SotorPath path)
        {
            string k = path == SotorPath.Lich ? "lich" : "blood";
            SotorLog.Info($"Mentors: the first meeting turns to a fight ({path}).");
            RequestFight(won =>
            {
                Pending = () =>
                {
                    if (won)
                    {
                        SotorMythicPathBehavior.Current?.Close(true);
                        if (path == SotorPath.Lich) SotorMentorHeroes.Slain(Hero.MainHero);

                        else SotorMythicPathBehavior.Current?.SetFlag(SotorMythicPathBehavior.KElderSlain, true);
                        Popup("sotor_myth_" + k + "_won_title", "sotor_myth_" + k + "_won");
                    }
                    else if (path == SotorPath.Lich)
                    {
                        SotorMythicPathBehavior.Current?.Close(false, attacked: true);

                        SotorNextFrame.Run(TakeTheSoul);
                    }
                    else
                    {

                        SotorMythicPathBehavior.Current?.Close(false, attacked: true);
                        SotorNextFrame.Run(() => DrainedByTheElder("the first-meeting fight was lost"));
                    }
                };
            });
        }

        internal static void DrainedByTheElder(string why)
        {
            try
            {
                Hero main = Hero.MainHero;
                if (main == null || !main.IsAlive) return;
                SotorLog.Info($"Mentors: {why}; the Elder Vampire drains the main hero (death).");
                KillCharacterAction.ApplyByMurder(main, SotorMentorHeroes.Elder(false), true);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mentors: the main hero's death failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void TakeTheSoul()
        {
            try
            {
                Hero main = Hero.MainHero;
                if (main == null || !main.IsAlive) return;
                SotorLog.Info("Mentors: the first-meeting fight was lost; the Ancient Lich takes the main hero's soul (death).");
                KillCharacterAction.ApplyByMurder(main, SotorMentorHeroes.Lich(false), true);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mentors: the main hero's death failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static void LastTest()
        {
            SotorLog.Info("Mentors: the Elder Vampire's last test begins.");
            RequestFight(won =>
            {
                Pending = () =>
                {
                    var b = SotorMythicPathBehavior.Current;
                    if (b == null) return;
                    if (won)
                    {
                        b.SetFlag(SotorMythicPathBehavior.KDuelWon, true);
                        b.Advance();
                        PopupLines("sotor_myth_blood_duel_won_title", "sotor_myth_blood_done6", "sotor_myth_blood_stage7");
                    }
                    else
                    {
                        Popup("sotor_myth_blood_duel_lost_title", "sotor_myth_blood_duel_lost");
                    }
                };
            });
        }

        public static void Popup(string titleId, string textId, TextObject text = null, Action onAccept = null)
        {
            string body = text != null ? text.ToString() : SotorText.Rendered(textId);
            InformationManager.ShowInquiry(new InquiryData(SotorText.Rendered(titleId), body, true, false,
                SotorText.Rendered("sotor_str_accept"), "", onAccept, null));
        }

        public static void PopupLines(string titleId, string firstId, string secondId)
        {
            InformationManager.ShowInquiry(new InquiryData(SotorText.Rendered(titleId),
                SotorText.Rendered(firstId) + "\n\n" + SotorText.Rendered(secondId), true, false,
                SotorText.Rendered("sotor_str_accept"), "", null, null));
        }
    }
}
