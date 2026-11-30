using System;
using Helpers;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Conversation;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorLichDialogs
    {
        private const string L = "sotor_mentor_lich";
        private const string T = "sotor_myth_lich_";

        private static SotorMythicPathBehavior B => SotorMythicPathBehavior.Current;

        private static bool Talking() => CharacterObject.OneToOneConversationCharacter?.StringId == SotorMentorDialogs.LichId;

        private static bool On(SotorPathStep step) => Talking() && B != null && B.Path == SotorPath.Lich && B.Step == step;

        private static bool AtStage(int stage) => On(SotorPathStep.Accepted) && B.Stage == stage;

        private static int Owed => B?.Get(SotorMythicPathBehavior.KIntroOwed) ?? 0;

        private static readonly string[][] Intros =
        {
            null,
            new[] { "q1_1", "q1_2" },
            new[] { "q2_3" },
            new[] { "q3_2" },
            new[] { "q4_1", "q4_2", "q4_3", "q4_3b", "q4_4", "q4_4b" },
            new[] { "q5_1", "q5_1b", "q5_2", "q5_3" },
            new[] { "q6_1", "q6_2", "q6_3", "q6_3b" },
            new[] { "q7_1" },
        };

        private static readonly string[] Reminders = { null, "q1_3", "q2_4", "q3_wait", "q4_5", "q5_4" };

        public static void Add(CampaignGameStarter s)
        {
            const int P = 300;

            Chain(s, L + "_meet", "start", new[] { "meet1", "meet2", "meet3" }, L + "_meet_choice", () => On(SotorPathStep.Called), null, P);
            s.AddPlayerLine(L + "_accept", L + "_meet_choice", L + "_accepted", SotorText.Get(T + "accept"), null, null, 100);
            s.AddPlayerLine(L + "_refuse", L + "_meet_choice", L + "_refuse_sure", SotorText.Get(T + "refuse"), null, null, 99);
            s.AddPlayerLine(L + "_fight", L + "_meet_choice", L + "_fight_warn", SotorText.Get(T + "fight"), null, null, 98);

            Chain(s, L + "_acc", L + "_accepted", new[] { "accepted", "q1_1", "q1_2" }, NextAfterIntro(SotorMythicPathBehavior.LichSouls), null,
                () => { _introTalk = true; SotorMentorDialogs.OnLichAccepted(); }, P);

            s.AddDialogLine(L + "_refuse_sure", L + "_refuse_sure", L + "_refuse_choice", SotorText.Get(T + "refuse_sure"), null, null, P);
            s.AddPlayerLine(L + "_refuse_yes", L + "_refuse_choice", L + "_refused", SotorText.Get(T + "p_sure"), null, null, 100);
            s.AddPlayerLine(L + "_refuse_no", L + "_refuse_choice", L + "_reconsider", SotorText.Get(T + "p_too_soon"), null, null, 99);
            s.AddDialogLine(L + "_refused", L + "_refused", "close_window", SotorText.Get(T + "refused"), null, () => B?.Close(false), P);
            s.AddDialogLine(L + "_fight_warn", L + "_fight_warn", L + "_fight_choice", SotorText.Get(T + "fight_warn"), null, null, P);
            s.AddPlayerLine(L + "_fight_yes", L + "_fight_choice", L + "_fight_npc", SotorText.Get(T + "p_so_be_it"), null, null, 100);
            s.AddDialogLine(L + "_fight_npc", L + "_fight_npc", "close_window", SotorText.Get(T + "fight_npc"), null,
                () => Campaign.Current.ConversationManager.ConversationEndOneShot += () => SotorMentorDuel.FirstMeeting(SotorPath.Lich), P);
            s.AddPlayerLine(L + "_fight_no", L + "_fight_choice", L + "_reconsider", SotorText.Get(T + "p_too_soon"), null, null, 99);
            s.AddDialogLine(L + "_reconsider", L + "_reconsider", L + "_meet_choice", SotorText.Get(T + "reconsider"), null, null, P);
            s.AddPlayerLine(L + "_ok", L + "_ok", "close_window", SotorText.Get(T + "ok"), null, null, 100);

            s.AddDialogLine(L + "_awake", "start", L + "_awake_feel", SotorText.Get(T + "q8_1"),
                () => On(SotorPathStep.Risen) && B.Get(SotorMythicPathBehavior.KAwake) == 0 && SetPlayer(),
                () =>
                {
                    B?.SetFlag(SotorMythicPathBehavior.KAwake, true);

                    SotorRivalLich.DueFromNow();
                    SotorMythicPathBehavior.Current?.RefreshQuest();
                }, P + 6);
            foreach (var (key, order) in new[] { ("power", 110), ("cold", 109), ("isthis", 108) })
            {
                string k = key;
                s.AddPlayerLine(L + "_awake_p_" + k, L + "_awake_feel", L + "_awake_a_" + k, SotorText.Get(T + "p_awake_" + k), null, null, order);
                s.AddDialogLine(L + "_awake_a_" + k, L + "_awake_a_" + k, L + "_awake_rest", SotorText.Get(T + "a_awake_" + k), null, null, P);
            }
            Chain(s, L + "_awake_rest", L + "_awake_rest", new[] { "q8_2", "q8_3", "q8_4", "q8_5" }, "close_window", null, null, P);

            s.AddDialogLine(L + "_risen_il_first", "start", L + "_risen_choice", SotorText.Get("sotor_servant_il_mort"),
                () => On(SotorPathStep.Risen) && SotorServantInterlude.MortFirstDue && SetPlayer(), () => SotorServantInterlude.MortFirstSaid(), P + 6);
            s.AddDialogLine(L + "_risen_rv", "start", L + "_risen_choice", "{SOTOR_MENTOR_RV}",
                () => On(SotorPathStep.Risen) && AbilitySystem.Missions.SotorMythicBaseMission.LichReadingNow && RollRandomVisit(), null, P + 5);
            s.AddDialogLine(L + "_risen", "start", L + "_risen_choice", SotorText.Get(T + "back"),
                () => On(SotorPathStep.Risen) && SetPlayer(), null, P + 4);

            string lich = L + "_lq", phyl = L + "_lq_phyl", others = L + "_lq_others", changed = L + "_lq_changed";
            ConcernParent[lich] = L + "_risen_choice";
            ConcernParent[phyl] = lich;
            ConcernParent[others] = lich;
            ConcernParent[changed] = lich;
            ConcernKeys[lich] = new[] { "powers", "phyl", "robe", "others", "changed" };
            ConcernKeys[phyl] = new[] { "hisphyl", "topup" };

            ConcernKeys[others] = new[] { "rest", "living", "household" };
            ConcernOnly["household"] = SotorServantDialogs.MortHouseholdOpen;
            ConcernKeys[changed] = new[] { "eat", "heal", "remarry" };
            s.AddPlayerLine(L + "_risen_ask", L + "_risen_choice", L + "_lq_ask", SotorText.Get(T + "p_ask_lich"), null, () => _asked.Clear(), 105);
            s.AddDialogLine(L + "_lq_ask", L + "_lq_ask", lich, SotorText.Get(T + "a_ask_lich"), null, null, P);
            AddQuestion(s, L + "_lq", lich, "powers", T + "p_ask_powers", new[] { "a_powers_1", "a_powers_2" }, lich, null, 110, P);
            AddQuestion(s, L + "_lq", lich, "phyl", T + "p_ask_phyl", new[] { "a_phyl_1", "a_phyl_2", "a_phyl_3" }, phyl, null, 109, P);

            AddQuestion(s, L + "_lq", lich, "robe", T + "p_ask_robe", new[] { "a_robe" }, lich, null, 108, P,
                only: () => B != null && B.Get(SotorMythicPathBehavior.KRegaliaGiven) == 0 && !SotorMythicTransform.HoldsLichRegalia(),
                picked: () =>
                {
                    B?.SetFlag(SotorMythicPathBehavior.KRegaliaGiven, true);
                    SotorMythicTransform.GiveLichRegalia();
                });

            AddQuestion(s, L + "_lq", lich, "others", T + "p_ask_others", new[] { "a_others_1", "a_others_2" }, others, null, 107, P);
            AddQuestion(s, L + "_lq", lich, "changed", T + "p_ask_changed", new[] { "a_changed" }, changed, null, 106, P);
            AddBack(s, lich, L + "_risen_choice", "q6_what_else", null, P);

            AddQuestion(s, L + "_lq", phyl, "hisphyl", T + "p_ask_hisphyl", new[] { "a_hisphyl_1", "a_hisphyl_2" }, phyl, null, 110, P,
                only: () => GmResult == 0);
            AddQuestion(s, L + "_lq", phyl, "topup", T + "p_ask_topup", new[] { "a_topup_1" }, phyl, null, 109, P);
            AddBack(s, phyl, lich, "q6_what_else", null, P);
            AddQuestion(s, L + "_lq", others, "rest", T + "p_ask_rest", new[] { "a_rest_1", "a_rest_2" }, others, null, 110, P);
            AddQuestion(s, L + "_lq", others, "living", T + "p_ask_living", new[] { "a_living_1", "a_living_2" }, others, () => SetPlayer(), 109, P);
            AddBack(s, others, lich, "q6_what_else", null, P);
            AddQuestion(s, L + "_lq", changed, "eat", T + "p_ask_eat", new[] { "a_eat_1", "a_eat_2" }, changed, null, 110, P);

            AddQuestion(s, L + "_lq", changed, "heal", T + "p_ask_heal", new[] { "a_heal_1" }, changed, null, 109, P);
            AddQuestion(s, L + "_lq", changed, "remarry", T + "p_ask_remarry", new[] { "a_remarry_1" }, changed, () => SetPlayer(), 108, P);
            AddBack(s, changed, lich, "q6_what_else", null, P);

            s.AddPlayerLine(L + "_risen_friend", L + "_risen_choice", L + "_friend_risen", SotorText.Get(T + "p_ask_friend"),
                FriendGone, AskedFriend, 103);
            Chain(s, L + "_friend_risen", L + "_friend_risen", new[] { "a_friend_1", "a_friend_2" }, L + "_risen_choice", null, null, P);
            AddRivalLich(s, P);
            s.AddPlayerLine(L + "_risen_teach", L + "_risen_choice", L + "_teach", SotorText.Get(T + "p_ask_teach"), null, null, 102);
            s.AddPlayerLine(L + "_risen_bye", L + "_risen_choice", "close_window", SotorText.Get(T + "bye"), null, null, 99);
            AddTeaching(s, P);
            AddBookClub(s, P);
            AddWedding(s, P);
            AddAfterGravemoot(s, P);

            s.AddDialogLine(L + "_hello", "start", "close_window", SotorText.Get(T + "q2_2"),
                () => AtStage(SotorMythicPathBehavior.LichLords) && B.AwaitingHello && SetLord(), null, P + 7);

            s.AddDialogLine(L + "_lord_master", "start", "close_window", SotorText.Get(T + "lord_master"),
                () => TalkingToFirstLordHere(), null, 1000);

            s.AddDialogLine(L + "_packing", "start", "close_window", SotorText.Get(T + "packing"),
                () => On(SotorPathStep.Accepted) && B.Stage > SotorMythicPathBehavior.LichSanctum && AtHisGraveyard(), null, P + 8);

            for (int stage = 2; stage <= SotorMythicPathBehavior.LichAscension; stage++)
            {
                int n = stage;
                if (n == SotorMythicPathBehavior.LichSanctum) continue;

                Chain(s, L + "_owed" + n, "start", Ids(Intros[n]), NextAfterIntro(n),
                    () => AtStage(n) && Owed == n && !B.AwaitingHello && IntroReady(n) && SetLord() && SetSpouse() && SetPlayer(),
                    () =>
                    {
                        _introTalk = true;
                        B?.SetValue(SotorMythicPathBehavior.KIntroOwed, 0);
                        if (n == SotorMythicPathBehavior.LichLords) B?.FirstLordToJoin();
                        if (n == SotorMythicPathBehavior.LichPhylactery)
                        {

                            B?.SetPhylStep(SotorMythicPathBehavior.PhylGather);
                            AbilitySystem.Missions.SotorMythicBaseMission.WalkBackToBook();
                        }
                        else B?.RefreshQuest();
                    }, P + 6);
            }

            s.AddDialogLine(L + "_q4_7", "start", "close_window", SotorText.Get(T + "q4_7"),
                () => AtStage(SotorMythicPathBehavior.LichPhylactery) && B.PhylReading, null, P + 6);
            s.AddDialogLine(L + "_q4_8", "start", "close_window", SotorText.Get(T + "q4_8"),
                () => AtStage(SotorMythicPathBehavior.LichPhylactery) && B.PhylExtensionDue,
                () => B.SetPhylStep(SotorMythicPathBehavior.PhylCram, 24), P + 6);
            s.AddDialogLine(L + "_q4_8_back", "start", "close_window", SotorText.Get(T + "q4_8_back"),
                () => AtStage(SotorMythicPathBehavior.LichPhylactery) && B.PhylCramming, null, P + 6);
            s.AddDialogLine(L + "_q5_0", "start", "close_window", SotorText.Get(T + "q5_0"),
                () => AtStage(SotorMythicPathBehavior.LichPhylactery) && B.PhylRevealDue,
                () => B.SetPhylStep(SotorMythicPathBehavior.PhylShown), P + 6);

            s.AddDialogLine(L + "_q5_5_back", "start", "close_window", SotorText.Get(T + "q5_5_back"),
                () => AtStage(SotorMythicPathBehavior.LichSpouse) && Owed == SotorMythicPathBehavior.LichSpouse && !B.PhylacteryFinished,
                null, P + 6);

            s.AddDialogLine(L + "_done1", "start", "close_window", SotorText.Get(T + "q2_1"),
                () => Done(SotorMythicPathBehavior.LichSouls) && FirstLordHeld() && SetLord(),
                () =>
                {
                    B.Advance();
                    B.BringBackFirstLord();
                    B.SetValue(SotorMythicPathBehavior.KIntroOwed, SotorMythicPathBehavior.LichLords);
                }, P + 5);
            Chain(s, L + "_done1b", "start", Ids(Intros[2]), NextAfterIntro(SotorMythicPathBehavior.LichLords),
                () => Done(SotorMythicPathBehavior.LichSouls) && !FirstLordHeld(), () => { _introTalk = true; B.Advance(); }, P + 4);

            s.AddDialogLine(L + "_done2_0", "start", L + "_done2_1", SotorText.Get(T + "q3_1"),
                () => Done(SotorMythicPathBehavior.LichLords), null, P + 5);
            s.AddDialogLine(L + "_done2_1", L + "_done2_1", NextAfterIntro(SotorMythicPathBehavior.LichSanctum), SotorText.Get(T + "q3_2"), null, () => { _introTalk = true; B.Advance(); }, 300);

            s.AddDialogLine(L + "_done3_0", "start", L + "_done3_1", SotorText.Get(T + "q3_3"),
                () => Done(SotorMythicPathBehavior.LichSanctum), () => Owe(SotorMythicPathBehavior.LichTomes), P + 5);

            s.AddDialogLine(L + "_done3_1", L + "_done3_1", L + "_done3_2", SotorText.Get(T + "gift"), null, null, 300);
            s.AddDialogLine(L + "_done3_2", L + "_done3_2", "close_window", SotorText.Get(T + "gift_2"),
                null, () => SotorMentorDialogs.AnnounceBlastOfAgony(), 300);

            s.AddDialogLine(L + "_done4", "start", L + "_done4_2", SotorText.Get(T + "q4_6"),
                () => Done(SotorMythicPathBehavior.LichTomes), null, P + 5);
            s.AddDialogLine(L + "_done4_2", L + "_done4_2", "close_window", SotorText.Get(T + "q4_6_tomorrow"), null, SignOffStage4, 300);

            ConversationSentence.OnConsequenceDelegate handOver = () => Campaign.Current.ConversationManager.ConversationEndOneShot += () => SotorPhylactery.HandOver(B, () =>
            {
                B.SetValue(SotorMythicPathBehavior.KChamberAt, (int)CampaignTime.Now.ToHours + 24);
                Owe(SotorMythicPathBehavior.LichSpouse);
            });
            s.AddDialogLine(L + "_done5", "start", "close_window", SotorText.Get(T + "q5_5"),
                () => Done(SotorMythicPathBehavior.LichPhylactery), handOver, P + 5);

            s.AddDialogLine(L + "_done5_cache", "start", L + "_done5_cache_2", SotorText.Get("sotor_servant_q_cache_mort"),
                () => Done(SotorMythicPathBehavior.LichPhylactery) && SotorServantRoads.CacheMortDue, SotorServantRoads.CacheMortSaid, P + 6);
            s.AddDialogLine(L + "_done5_cache_2", L + "_done5_cache_2", "close_window", SotorText.Get(T + "q5_5"), null, handOver, P);

            Chain(s, L + "_done6", "start", new[] { "q6_7a", "q6_7", "q6_7b", "q6_7c" }, "close_window",
                () => Done(SotorMythicPathBehavior.LichSpouse) && B.Get(SotorMythicPathBehavior.KSpouseNoWedding) == 0 && SetSpouse() && SetPlayer(),
                () => Owe(SotorMythicPathBehavior.LichAscension), P + 5);

            Chain(s, L + "_done6_plain", "start", new[] { "q6_7", "q7_1" }, L + "_rite_choice",
                () => Done(SotorMythicPathBehavior.LichSpouse) && B.Get(SotorMythicPathBehavior.KSpouseNoWedding) > 0 && SetSpouse() && SetPlayer(),
                () => B.Advance(), P + 5);

            s.AddDialogLine(L + "_back6_again", "start", L + "_spouse_choice", SotorText.Get(T + "cer_out_6"),
                () => AtStage(SotorMythicPathBehavior.LichSpouse) && Owed != SotorMythicPathBehavior.LichSpouse
                      && AbilitySystem.Missions.SotorMythicBaseMission.WeddingCalledOff && SetSpouse() && SetPlayer(),
                () => AbilitySystem.Missions.SotorMythicBaseMission.ForgetCalledOff(), P + 4);
            s.AddDialogLine(L + "_back6", "start", L + "_spouse_choice", SotorText.Get(T + "q6_6"),
                () => AtStage(SotorMythicPathBehavior.LichSpouse) && Owed != SotorMythicPathBehavior.LichSpouse && SetSpouse() && SetPlayer(), null, P + 3);
            s.AddDialogLine(L + "_back7", "start", L + "_rite_choice", SotorText.Get(T + "q7_3"),
                () => AtStage(SotorMythicPathBehavior.LichAscension), null, P + 3);

            s.AddDialogLine(L + "_wait_rv", "start", L + "_wait_choice", "{SOTOR_MENTOR_RV}",
                () => On(SotorPathStep.Accepted) && B.Stage >= SotorMythicPathBehavior.LichTomes && B.Stage < Reminders.Length
                      && AbilitySystem.Missions.SotorMythicBaseMission.LichReadingNow && RollRandomVisit(), () => _introTalk = false, P + 1);

            s.AddDialogLine(L + "_wait_gy", "start", L + "_gy_choice", "{SOTOR_MENTOR_LINE}",
                () =>
                {
                    if (!On(SotorPathStep.Accepted) || B.Stage < 1 || B.Stage > SotorMythicPathBehavior.LichSanctum) return false;
                    SetLine(Reminders[B.Stage]);
                    return SetPlayer();
                }, () => { _asked.Clear(); _introTalk = false; }, P);
            s.AddPlayerLine(L + "_gy_who", L + "_gy_choice", L + "_gy_who_npc", SotorText.Get(T + "p_gy_who"),
                () => B.Get(SotorMythicPathBehavior.KAskedWho) == 0, () => B.SetFlag(SotorMythicPathBehavior.KAskedWho, true), 101);

            s.AddDialogLine(L + "_gy_who_npc", L + "_gy_who_npc", L + "_gy_choice", SotorText.Get(T + "a_gy_who"),
                () => B.Stage < SotorMythicPathBehavior.LichSanctum && SetPlayer(), null, P + 1);
            s.AddDialogLine(L + "_gy_who_npc3", L + "_gy_who_npc", L + "_gy_choice", SotorText.Get(T + "a_gy_who_3"), () => SetPlayer(), null, P);
            AddGraveyardQuestions(s, P);
            AddSanctumQuestions(s, P);
            s.AddPlayerLine(L + "_gy_why", L + "_gy_choice", L + "_gy_why_npc", SotorText.Get(T + "p_gy_why"),
                () => B.Get(SotorMythicPathBehavior.KAskedWhy) == 0, () => B.SetFlag(SotorMythicPathBehavior.KAskedWhy, true), 100);
            s.AddDialogLine(L + "_gy_why_npc", L + "_gy_why_npc", "close_window", SotorText.Get(T + "a_gy_why"), null, null, P);

            s.AddPlayerLine(L + "_gy_bye", L + "_gy_choice", "close_window", SotorText.Get(T + "bye"), () => !_introTalk, null, 99);
            s.AddPlayerLine(L + "_gy_ok", L + "_gy_choice", "close_window", SotorText.Get(T + "ok"), () => _introTalk, null, 99);
            s.AddDialogLine(L + "_wait", "start", L + "_wait_choice", "{SOTOR_MENTOR_LINE}",
                () =>
                {
                    if (!On(SotorPathStep.Accepted) || B.Stage <= SotorMythicPathBehavior.LichSanctum || B.Stage >= Reminders.Length) return false;
                    SetLine(Reminders[B.Stage]);
                    return true;
                }, () => _introTalk = false, P);

            s.AddPlayerLine(L + "_wait_teach", L + "_wait_choice", L + "_teach", SotorText.Get(T + "p_ask_teach"),
                () => B != null && B.Stage >= SotorMythicPathBehavior.LichTomes, null, 99);

            s.AddPlayerLine(L + "_wait_feed", L + "_wait_choice", "close_window", SotorText.Get(T + "p_feed_phyl"),
                () => SotorPhylactery.CanFeed(B),
                () => Campaign.Current.ConversationManager.ConversationEndOneShot += () => SotorPhylactery.Feed(B), 100);

            s.AddPlayerLine(L + "_wait_friend", L + "_wait_choice", L + "_friend_wait", SotorText.Get(T + "p_ask_friend"),
                FriendGone, AskedFriend, 99);
            Chain(s, L + "_friend_wait", L + "_friend_wait", new[] { "a_friend_1", "a_friend_2" }, L + "_wait_choice", null, null, P);

            s.AddPlayerLine(L + "_wait_why", L + "_wait_choice", L + "_wait_why_npc", SotorText.Get(T + "p_gy_why"),
                () => B != null && B.Stage >= SotorMythicPathBehavior.LichTomes && B.Stage <= SotorMythicPathBehavior.LichPhylactery
                      && B.Get(SotorMythicPathBehavior.KAskedWhy2) == 0,
                () => B.SetFlag(SotorMythicPathBehavior.KAskedWhy2, true), 99);
            s.AddDialogLine(L + "_wait_why_npc", L + "_wait_why_npc", L + "_wait_choice", SotorText.Get(T + "a_sanctum_why"), null, null, P);
            s.AddPlayerLine(L + "_bye", L + "_wait_choice", "close_window", SotorText.Get(T + "bye"), () => !_introTalk, null, 98);
            s.AddPlayerLine(L + "_wait_ok", L + "_wait_choice", "close_window", SotorText.Get(T + "ok"), () => _introTalk, null, 98);

            s.AddPlayerLine(L + "_sp_none", L + "_spouse_choice", L + "_sp_none_npc", SotorText.Get(T + "p_no_spouse"),
                () => !HasSpouse() && SetPlayer(), null, 112);

            s.AddDialogLine(L + "_sp_none_npc_f", L + "_sp_none_npc", L + "_sp_none_npc_1", SotorText.Get(T + "q6_4_1f"),
                () => Hero.MainHero?.IsFemale == true, null, P + 1);
            Chain(s, L + "_sp_none_npc", L + "_sp_none_npc", new[] { "q6_4_1", "q6_4_2" }, "close_window", null, null, P);
            s.AddPlayerLine(L + "_sp_away", L + "_spouse_choice", L + "_sp_away_npc", SotorText.Get(T + "p_spouse_away"),
                () => HasSpouse() && !SpouseHere() && SetSpouse(), null, 111);
            s.AddDialogLine(L + "_sp_away_npc", L + "_sp_away_npc", "close_window", SotorText.Get(T + "q6_away"), null, null, P);

            string top = L + "_spouse_q", why = L + "_sq_why", how = L + "_sq_how", feel = L + "_sq_feel";
            ConcernParent[top] = L + "_spouse_choice";
            ConcernParent[why] = top;
            ConcernParent[how] = top;
            ConcernParent[feel] = how;
            ConcernKeys[top] = new[] { "why", "after", "how" };
            ConcernKeys[why] = new[] { "feelings", "other" };
            ConcernKeys[how] = new[] { "feel" };
            ConcernKeys[feel] = new[] { "trust" };
            s.AddPlayerLine(L + "_sp_concerns", L + "_spouse_choice", L + "_sp_ask", SotorText.Get(T + "p_spouse_concerns"),
                () => SetSpouse() && SetPlayer(), () => _asked.Clear(), 110);
            s.AddDialogLine(L + "_sp_ask", L + "_sp_ask", top, SotorText.Get(T + "q6_concerns"), null, null, P);
            AddSpouseQuestion(s, top, "why", new[] { "a_why_1", "a_why_2", "a_why_3" }, why, 110, P);
            AddSpouseQuestion(s, top, "after", new[] { "a_after_0", "a_after_1", "a_after_2", "a_after_3" }, top, 109, P);
            AddSpouseQuestion(s, top, "how", new[] { "a_how_1", "a_how_2" }, how, 108, P);
            AddSpouseBack(s, top, L + "_spouse_choice", "q6_6", P);
            AddSpouseQuestion(s, why, "feelings", new[] { "a_why_4" }, why, 110, P);
            AddSpouseQuestion(s, why, "other", new[] { "a_other_1" }, why, 109, P);
            AddSpouseBack(s, why, top, "q6_what_else", P);
            AddSpouseQuestion(s, how, "feel", new[] { "a_feel_1", "a_feel_2" }, feel, 110, P);
            AddSpouseBack(s, how, top, "q6_what_else", P);
            AddSpouseQuestion(s, feel, "trust", new[] { "a_trust_1" }, feel, 110, P);
            AddSpouseBack(s, feel, how, "q6_what_else", P);

            s.AddPlayerLine(L + "_sp_do", L + "_spouse_choice", L + "_cer_go", SotorText.Get(T + "p_spouse_do"),
                () => SpouseHere() && SetSpouse(), null, 103);
            s.AddDialogLine(L + "_cer_go", L + "_cer_go", "close_window", SotorText.Get(T + "cer_1"), null,
                () =>
                {
                    if (TaleWorlds.MountAndBlade.Mission.Current?.GetMissionBehavior<AbilitySystem.Missions.SotorMythicBaseMission>() != null)
                        AbilitySystem.Missions.SotorMythicBaseMission.AskWedding();
                    else SotorMentorDuel.RequestLeave(SotorMythicMenusBehavior.SacrificeSpouse);
                }, P);

            s.AddPlayerLine(L + "_sp_kill", L + "_sq_how", "close_window", SotorText.Get(T + "p_spouse_kill"),
                () => SpouseHere() && SetSpouse(),
                () => SotorMentorDuel.RequestLeave(SotorMythicMenusBehavior.SacrificeSpouse), 105);
            s.AddPlayerLine(L + "_sp_no", L + "_spouse_choice", L + "_sp_no_npc", SotorText.Get(T + "p_spouse_no"),
                () => HasSpouse(), null, 101);
            Chain(s, L + "_sp_no_npc", L + "_sp_no_npc", new[] { "q6_5_1", "q6_5_2" }, "close_window", null, null, P);

            s.AddPlayerLine(L + "_sp_leave", L + "_spouse_choice", "close_window", SotorText.Get(T + "p_teach_back"), () => !HasSpouse(), null, 90);

            s.AddPlayerLine(L + "_rite_yes", L + "_rite_choice", L + "_rite_yes_npc", SotorText.Get(T + "p_rite_yes"), null, null, 100);
            s.AddDialogLine(L + "_rite_yes_npc", L + "_rite_yes_npc", "close_window", SotorText.Get(T + "q7_4"), null,
                () => SotorMentorDuel.RequestLeave(SotorMythicMenusBehavior.Ascend), P);

            s.AddPlayerLine(L + "_rite_no", L + "_rite_choice", L + "_rite_no_npc", SotorText.Get(T + "p_rite_no"),
                () => SetSpouse() && SetPlayer(), null, 99);
            Chain(s, L + "_rite_no_npc", L + "_rite_no_npc", new[] { "q7_2_1", "q7_2_2" }, "close_window", null, null, P);

            s.AddDialogLine(L + "_none", "start", "close_window", SotorText.Get(T + "none"), () => Talking(), null, P - 1);
        }

        private static void AddTeaching(CampaignGameStarter s, int P)
        {

            s.AddDialogLine(L + "_teach_poor", L + "_teach", "close_window", SotorText.Get(T + "a_teach_1"),
                () => !SotorLichTeaching.CanAfford(),
                () => B?.SetFlag(SotorMythicPathBehavior.KTeachAsked, true), P + 2);
            s.AddDialogLine(L + "_teach_first", L + "_teach", L + "_teach_menu", SotorText.Get(T + "a_teach_1"),
                () => B != null && B.Get(SotorMythicPathBehavior.KTeachAsked) == 0, () => B?.SetFlag(SotorMythicPathBehavior.KTeachAsked, true), P + 1);
            s.AddDialogLine(L + "_teach_again", L + "_teach", L + "_teach_menu", SotorText.Get(T + "a_teach_2"), null, null, P);

            AddTeachGroup(s, "weapons", SotorLichTeaching.Weapons, 105, P);
            AddTeachGroup(s, "field", SotorLichTeaching.Field, 104, P);
            AddTeachGroup(s, "rule", SotorLichTeaching.Rule, 103, P);
            AddTeachGroup(s, "sea", SotorLichTeaching.Sea, 102, P);
            AddTeachSkill(s, L + "_teach_menu", SotorLichTeaching.SpellcraftId, 101, P);

            s.AddPlayerLine(L + "_teach_spells", L + "_teach_menu", L + "_teach_spells_r", SotorText.Get(T + "p_teach_spells"), null, null, 100);
            s.AddDialogLine(L + "_teach_spells_r", L + "_teach_spells_r", L + "_teach_menu", SotorText.Get(T + "a_teach_spells"), null, null, P);
            s.AddPlayerLine(L + "_teach_back", L + "_teach_menu", "close_window", SotorText.Get(T + "p_teach_back"), null, null, 99);
        }

        private static void AddTeachGroup(CampaignGameStarter s, string group, string[] skills, int order, int P)
        {
            string which = L + "_teach_which_" + group;
            string pick = L + "_teach_pick_" + group;

            s.AddPlayerLine(L + "_teach_g_" + group, L + "_teach_menu", which, SotorText.Get(T + "p_teach_" + group),
                () => SotorLichTeaching.AnyOf(skills), null, order);
            s.AddDialogLine(which, which, pick, SotorText.Get(T + "teach_which"), null, null, P);
            int o = 110;
            foreach (string id in skills) AddTeachSkill(s, pick, id, o--, P);
            s.AddPlayerLine(pick + "_back", pick, "close_window", SotorText.Get(T + "p_teach_back"), null, null, 90);
        }

        private static void AddTeachSkill(CampaignGameStarter s, string menu, string key, int order, int P)
        {
            string var = "SOTOR_TEACH_" + key.ToUpperInvariant();
            string answer = L + "_teach_do_" + key;
            s.AddPlayerLine(L + "_teach_s_" + key, menu, answer, "{" + var + "}",
                () =>
                {
                    var skill = SotorLichTeaching.Find(key);
                    if (skill == null) return false;
                    MBTextManager.SetTextVariable(var, skill.Name);
                    return true;
                }, null, order);

            s.AddDialogLine(answer, answer, "close_window", SotorText.Get(T + "teach_" + key), null,
                () => Campaign.Current.ConversationManager.ConversationEndOneShot += () => SotorLichTeaching.AskAmount(SotorLichTeaching.Find(key)), P);
        }

        private static bool InSanctumVisit()
        {
            var m = TaleWorlds.MountAndBlade.Mission.Current;
            return m != null && m.GetMissionBehavior<AbilitySystem.Missions.SotorMythicBaseMission>() != null
                   && !AbilitySystem.Missions.SotorMythicBaseMission.PreviewNow && !AbilitySystem.Missions.SotorGravemootSiegeTest.InGravemoot(m);
        }

        private static void AddRivalLich(CampaignGameStarter s, int P)
        {
            string rival = L + "_rival_choice", who = L + "_rival_who_list";
            ConcernKeys[rival] = new[] { "rival_who" };
            ConcernParent[who] = rival;
            ConcernKeys[who] = new[] { "rival_why" };
            s.AddDialogLine(L + "_rival", "start", rival, SotorText.Get(T + "rival_1"),
                () => On(SotorPathStep.Risen) && SotorRivalLich.WaitOver && !SotorRivalLich.BriefStarted && InSanctumVisit() && !InBookClub() && SetPlayer(),
                () =>
                {
                    _asked.Clear();
                    SotorRivalLich.MarkBriefStarted();
                }, P + 7);

            s.AddDialogLine(L + "_rival_again", "start", rival, SotorText.Get(T + "rival_reconsider"),
                () => On(SotorPathStep.Risen) && SotorRivalLich.WaitOver && SotorRivalLich.BriefStarted && InSanctumVisit() && !InBookClub() && SetPlayer(),
                () => _asked.Clear(), P + 7);

            s.AddDialogLine(L + "_rival_hunting", "start", L + "_risen_choice", SotorText.Get(T + "rival_again"),
                () => On(SotorPathStep.Risen) && SotorRivalLich.IsHunting && InSanctumVisit() && !InBookClub() && SetPlayer(),
                () => _asked.Clear(), P + 6);
            AddQuestion(s, L + "_rival", rival, "rival_who", T + "p_rival_who", new[] { "rival_who" }, who, null, 110, P);
            AddQuestion(s, L + "_rival", who, "rival_why", T + "p_rival_why", new[] { "rival_why", "rival_why_2" }, who, null, 110, P);
            AddBack(s, who, rival, "q6_what_else", null, P);
            s.AddPlayerLine(L + "_rival_p_go", rival, L + "_rival_go", SotorText.Get(T + "p_rival_go"), null, null, 108);
            s.AddDialogLine(L + "_rival_go", L + "_rival_go", "close_window", SotorText.Get(T + "rival_go"), null, SotorRivalLich.Briefed, P);
            s.AddPlayerLine(L + "_rival_p_later", rival, L + "_rival_later", SotorText.Get(T + "p_rival_later"), null, null, 90);
            s.AddDialogLine(L + "_rival_later", L + "_rival_later", "close_window", SotorText.Get(T + "rival_later"), null, null, P);

            s.AddPlayerLine(L + "_risen_rival_lost", L + "_risen_choice", L + "_rival_lost", SotorText.Get(T + "p_rival_lost"),
                () => SotorRivalLich.ComplaintOpen(), SotorRivalLich.Complained, 106);
            Chain(s, L + "_rival_lost", L + "_rival_lost", new[] { "rival_lost_1", "rival_lost_2" }, L + "_risen_choice", null, null, P);
        }

        public static IAgent BookClubLich, BookClubVisitor;

        private static bool IsL1(IAgent a) => a?.Character?.StringId == SotorMentorDialogs.LichId;
        private static bool IsL2(IAgent a) => a?.Character?.StringId == SotorMentorDialogs.VisitingLichId;

        private static bool InBookClub()
        {
            var cm = Campaign.Current?.ConversationManager;
            if (BookClubLich == null || BookClubVisitor == null || cm == null) return false;
            try
            {
                bool lich = false, visitor = false;
                foreach (var a in cm.ConversationAgents)
                {
                    if (a == BookClubLich) lich = true;
                    else if (a == BookClubVisitor) visitor = true;
                }
                if (!lich && !visitor) return false;
                if (lich && visitor) return true;
                var other = lich ? BookClubVisitor : BookClubLich;
                if (!other.IsActive()) return false;
                cm.AddConversationAgents(new[] { other }, true);
                return true;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Book club: the second lich could not join ({ex.GetType().Name}): {ex.Message}");
                return false;
            }
        }

        private static readonly (string id, int who)[][] ClubExchanges =
        {
            new[] { ("ret_1", 2), ("ret_2", 1) },
            new[] { ("ret_3", 2), ("ret_4", 1), ("ret_5", 2) },
            new[] { ("ret_6", 1), ("ret_7", 2), ("ret_8", 1) },
            new[] { ("ret_9", 1), ("ret_10", 2), ("ret_11", 1), ("ret_12", 2) },
            new[] { ("ret_13", 2), ("ret_14", 1), ("ret_15", 2) },
        };

        private static int _clubExchange = -1;

        private static int ClubExchange()
        {
            if (_clubExchange < 0) _clubExchange = MBRandom.RandomInt(ClubExchanges.Length);
            return _clubExchange;
        }

        private static void MetVisitor()
        {
            _asked.Clear();
            if (AbilitySystem.Missions.SotorMythicBaseMission.PreviewNow || B == null) return;
            B.SetFlag(SotorMythicPathBehavior.KVisitorMet, true);
            AbilitySystem.Missions.SotorMythicBaseMission.StartVisitorDay();

            SotorGravemootInvitation.InviteDueFromNow();
            SotorMythicPathBehavior.Current?.RefreshQuest();
        }

        private static void NextClubExchange()
        {
            int was = ClubExchange();
            _clubExchange = (was + 1 + MBRandom.RandomInt(ClubExchanges.Length - 1)) % ClubExchanges.Length;
        }

        private static void AddBookClub(CampaignGameStarter s, int P)
        {
            const string V = "sotor_myth_vis_";
            string hub = L + "_vis_hub", doing = L + "_vis_doing", playing = L + "_vis_playing", friends = L + "_vis_friends";
            ConcernParent[doing] = hub;
            ConcernParent[playing] = doing;
            ConcernParent[friends] = hub;
            ConcernKeys[doing] = new[] { "club_party", "club_playing" };
            ConcernKeys[playing] = new[] { "club_join" };
            ConcernKeys[friends] = new[] { "club_who", "club_mordecai", "club_pet" };
            Spoken(s, L + "_vis_intro", "start",
                new[] { ("1_1", 2), ("1_1b", 1), ("1_1c", 2), ("1_1d", 1), ("1_2", 2), ("1_3", 1), ("1_4", 2), ("1_5", 1), ("1_6", 2), ("1_7", 1), ("1_8", 2) }, hub,
                () => B != null && B.Get(SotorMythicPathBehavior.KVisitorMet) == 0 && InBookClub() && SetSpouse() && SetPlayer(),
                MetVisitor, P + 9);

            Spoken(s, L + "_vis_intro_nw", "start",
                new[] { ("nw_1", 2), ("nw_2", 1), ("nw_3", 2), ("nw_4", 1), ("nw_5", 2), ("nw_6", 1), ("1_3", 1), ("1_4", 2), ("1_5", 1), ("nw_7", 2), ("nw_8", 1), ("nw_9", 2) }, hub,
                () => B != null && B.Get(SotorMythicPathBehavior.KVisitorMet) == 0 && B.Get(SotorMythicPathBehavior.KSpouseNoWedding) > 0
                      && InBookClub() && SetSpouse() && SetPlayer(),
                MetVisitor, P + 10);
            for (int k = 0; k < ClubExchanges.Length; k++)
            {
                int n = k;
                Spoken(s, L + "_vis_return" + n, "start", ClubExchanges[n], hub,
                    () => B != null && B.Get(SotorMythicPathBehavior.KVisitorMet) > 0 && ClubExchange() == n && InBookClub() && SetPlayer(),
                    () =>
                    {
                        _asked.Clear();
                        NextClubExchange();
                    }, P + 9);
            }

            AddClubQuestion(s, hub, "club_doing", "p_q1", new[] { ("q1_1", 1), ("q1_2", 2) }, doing, 104, P);
            AddClubQuestion(s, doing, "club_party", "p_party",
                new[] { ("party_1", 1), ("party_2", 2), ("party_3", 1), ("party_4", 2), ("party_5", 1), ("party_6", 2), ("party_7", 1) }, doing, 110, P);
            AddClubQuestion(s, doing, "club_playing", "p_playing",
                new[] { ("playing_1", 1), ("playing_2", 2), ("playing_3", 1), ("playing_4", 2), ("playing_5", 1), ("playing_6", 2) }, playing, 109, P);
            AddClubBack(s, doing, hub, P);
            AddTablut(s, playing, P);
            AddClubBack(s, playing, doing, P);

            AddClubQuestion(s, hub, "club_friends", "p_friends",
                new[] { ("friends_1", 2), ("friends_2", 1), ("friends_3", 2), ("friends_4", 1), ("friends_5", 2) }, friends, 106, P);
            AddClubQuestion(s, friends, "club_who", "p_who",
                new[] { ("who_1", 2), ("who_2", 1), ("who_3", 2), ("who_4", 1), ("who_5", 2), ("who_6", 1), ("who_7", 2), ("who_8", 1), ("who_9", 2) }, friends, 111, P);
            AddClubQuestion(s, friends, "club_mordecai", "p_q3", new[] { ("q3_1", 2), ("q3_2", 1) }, friends, 110, P);

            ConcernOnly["club_pet"] = () => SotorServant.CalibanInSanctum;
            Asked(s.AddPlayerLine(L + "_vis_q_club_pet", friends, L + "_vis_a_club_pet", SotorText.Get("sotor_caliban_neb_p_pet"),
                () => Offered("club_pet"), () => _asked.Add("club_pet"), 109));
            Spoken(s, L + "_vis_a_club_pet", L + "_vis_a_club_pet",
                new[] { ("sotor_caliban_neb_pet_1", 2), ("sotor_caliban_neb_pet_2", 1), ("sotor_caliban_neb_pet_3", 2) },
                L + "_vis_a_club_pet_last",
                () =>
                {
                    MBTextManager.SetTextVariable("THE_DEBT", SotorText.GetObject("sotor_caliban_neb_debt"));
                    return true;
                }, null, P);
            AddClubLanding(s, L + "_vis_a_club_pet_end", L + "_vis_a_club_pet_last", ("sotor_caliban_neb_pet_4", 1), friends, P);
            AddClubBack(s, friends, hub, P);
            AddClubQuestion(s, hub, "club_advice", "p_q2", new[] { ("q2_1", 2), ("q2_2", 1), ("q2_3", 2), ("q2_4", 1) }, hub, 102, P);

            AddClubQuestion(s, hub, "club_teach", "p_teach", new[] { ("teach_1", 1), ("teach_2", 2) }, hub, 101, P);
            Asked(s.AddPlayerLine(L + "_vis_p_leave", hub, L + "_vis_bye", SotorText.Get(V + "p_leave"), null, null, 99));
            Spoken(s, L + "_vis_bye", L + "_vis_bye", new[] { ("leave_1", 1), ("leave_2", 2) }, "close_window", null, null, P, true);
        }

        private static void AddTablut(CampaignGameStarter s, string playing, int P)
        {
            string answer = L + "_vis_a_club_join", wager = L + "_vis_wager", hub = L + "_vis_hub";

            ConcernOnly["club_join"] = () => AbilitySystem.Missions.SotorMythicBaseMission.TablutReady && !TablutKnown();
            ConcernOnly["club_join_top"] = () => AbilitySystem.Missions.SotorMythicBaseMission.TablutReady && TablutKnown();
            Asked(s.AddPlayerLine(L + "_vis_q_club_join", playing, answer, SotorText.Get("sotor_myth_vis_p_join"),
                () => Offered("club_join"),
                () =>
                {
                    _asked.Add("club_join");
                    _doubleOrNothing = false;
                    KnowTablut();
                }, 110));
            Asked(s.AddPlayerLine(L + "_vis_q_club_join_top", hub, answer, SotorText.Get("sotor_myth_vis_p_join_again"),
                () => Offered("club_join_top"),
                () =>
                {
                    _asked.Add("club_join_top");
                    _doubleOrNothing = false;
                }, 105));
            Spoken(s, answer + "_first", answer, new[] { ("wager_1", 2), ("wager_2", 1), ("wager_3", 2) }, wager,
                () => !NebbyBeaten() && TablutLast != 2, null, P, true);
            Spoken(s, answer + "_lost", answer, new[] { ("rematch_lost", 2) }, wager, () => !NebbyBeaten() && TablutLast == 2, null, P, true);

            AddClubLanding(s, answer + "_no", answer, ("no_rematch", 2), hub, P, NebbyBeaten);

            Asked(s.AddPlayerLine(L + "_vis_p_deal", wager, L + "_vis_deal", SotorText.Get("sotor_myth_vis_p_wager_yes"), null, null, 110));
            Spoken(s, L + "_vis_deal_seated", L + "_vis_deal", new[] { ("deal_again", 2) }, "close_window",
                () => AbilitySystem.Missions.SotorMythicBaseMission.YouSitAtTheBoard,
                () => Campaign.Current.ConversationManager.ConversationEndOneShot += AbilitySystem.Missions.SotorMythicBaseMission.AskTablut, P + 1, true);
            Spoken(s, L + "_vis_deal", L + "_vis_deal", new[] { ("deal_1", 1) }, "close_window", null,
                () => Campaign.Current.ConversationManager.ConversationEndOneShot += AbilitySystem.Missions.SotorMythicBaseMission.AskTablut, P, true);
            AddClubQuestion(s, wager, "club_putup", "p_wager_ask", new[] { ("putup_1", 2), ("putup_2", 1), ("putup_3", 2) }, wager, 109, P,
                () => !_doubleOrNothing);
            Asked(s.AddPlayerLine(L + "_vis_p_nodeal", wager, L + "_vis_nodeal", SotorText.Get("sotor_myth_vis_p_wager_no"), null, null, 108));
            Spoken(s, L + "_vis_nodeal", L + "_vis_nodeal", new[] { ("declined_1", 1), ("declined_2", 2) }, hub, null, null, P, true);

            Spoken(s, L + "_vis_won", "start", new[] { ("win_1", 2), ("win_2", 1) }, L + "_vis_won_3",
                () => AfterTablut(1) && B != null && B.Get(SotorMythicPathBehavior.KShamshirWon) == 0 && SetPlayer(),
                () =>
                {
                    TablutTalked();

                    if (!AbilitySystem.Missions.SotorMythicBaseMission.PreviewNow) B?.SetFlag(SotorMythicPathBehavior.KShamshirWon, true);
                }, P + 11, true);
            Spoken(s, L + "_vis_won_3", L + "_vis_won_3", new[] { ("win_3", 2) }, L + "_vis_won_4", null,
                () =>
                {
                    if (!AbilitySystem.Missions.SotorMythicBaseMission.PreviewNow) SotorMythicTransform.GiveShamshir();
                }, P, true);
            Spoken(s, L + "_vis_won_4", L + "_vis_won_4", new[] { ("win_4", 1), ("win_5", 2) }, hub, null, null, P, true);

            ConversationSentence.OnConsequenceDelegate lost = () =>
            {
                TablutTalked();
                AbilitySystem.Missions.SotorMythicBaseMission.TablutLosses++;
                _doubleOrNothing = true;
            };
            Func<int> losses = () => AbilitySystem.Missions.SotorMythicBaseMission.TablutLosses;
            Spoken(s, L + "_vis_lost_offer", "start", new[] { ("lose_1", 2), ("lose_2", 1), ("lose_3", 2), ("lose_again", 2) }, wager,
                () => AfterTablut(2) && losses() == 0, lost, P + 11, true);
            Spoken(s, L + "_vis_lost_2", "start", new[] { ("lose_quad", 2) }, wager, () => AfterTablut(2) && losses() == 1, lost, P + 11, true);
            Spoken(s, L + "_vis_lost_3", "start", new[] { ("lose_eight", 2) }, wager, () => AfterTablut(2) && losses() == 2, lost, P + 11, true);
            Spoken(s, L + "_vis_lost_more", "start", new[] { ("lose_track", 2) }, wager, () => AfterTablut(2) && losses() >= 3 && SetPlayer(), lost, P + 11, true);
            Spoken(s, L + "_vis_draw", "start", new[] { ("draw_1", 2) }, hub, () => AfterTablut(3), TablutTalked, P + 10, true);

            Spoken(s, L + "_vis_tablut_off", "start", new[] { ("tablut_off", 1) }, "close_window",
                () => AbilitySystem.Missions.SotorMythicBaseMission.TablutWaiting && InBookClub() && SetPlayer(),
                () =>
                {
                    _asked.Clear();
                    AbilitySystem.Missions.SotorMythicBaseMission.CallOffTablut();
                }, P + 12, true);
        }

        private static int TablutLast => AbilitySystem.Missions.SotorMythicBaseMission.TablutLast;

        private static bool _doubleOrNothing;

        private static bool FriendGone() => B != null && B.Get(SotorMythicPathBehavior.KVisitorMet) > 0
                                            && !AbilitySystem.Missions.SotorMythicBaseMission.VisitorStillHere
                                            && B.Get(SotorMythicPathBehavior.KAskedFriend) == 0
                                            && B.Get(SotorMythicPathBehavior.KGravemootDone) == 0
                                            && B.Get(SotorGravemootInvitation.KInvite) == 0;

        private static void AskedFriend()
        {
            B?.SetFlag(SotorMythicPathBehavior.KAskedFriend, true);
        }

        private static bool TablutKnown() => AbilitySystem.Missions.SotorMythicBaseMission.TablutKnownThisSession
                                             || (B != null && B.Get(SotorMythicPathBehavior.KTablutKnown) > 0);

        private static void KnowTablut()
        {
            AbilitySystem.Missions.SotorMythicBaseMission.TablutKnownThisSession = true;
            if (!AbilitySystem.Missions.SotorMythicBaseMission.PreviewNow) B?.SetFlag(SotorMythicPathBehavior.KTablutKnown, true);
        }

        private static bool NebbyBeaten() => TablutLast == 1 || (B != null && B.Get(SotorMythicPathBehavior.KShamshirWon) > 0);

        private static bool AfterTablut(int result) =>
            AbilitySystem.Missions.SotorMythicBaseMission.TablutJustEnded && TablutLast == result && InBookClub();

        private static void TablutTalked()
        {
            AbilitySystem.Missions.SotorMythicBaseMission.TablutJustEnded = false;
            _asked.Clear();
        }

        private static void AddClubQuestion(CampaignGameStarter s, string hub, string key, string promptId, (string id, int who)[] answers,
            string next, int order, int P, Func<bool> only = null, Action picked = null)
        {
            if (only != null) ConcernOnly[key] = only;
            string answer = L + "_vis_a_" + key;
            Asked(s.AddPlayerLine(L + "_vis_q_" + key, hub, answer, SotorText.Get("sotor_myth_vis_" + promptId),
                () => Offered(key),
                () =>
                {
                    _asked.Add(key);
                    picked?.Invoke();
                }, order));
            string last = answer;
            if (answers.Length > 1)
            {
                var head = new (string id, int who)[answers.Length - 1];
                Array.Copy(answers, head, head.Length);
                last = answer + "_last";
                Spoken(s, answer, answer, head, last, null, null, P, true);
            }
            AddClubLanding(s, answer + "_end", last, answers[answers.Length - 1], next, P);
        }

        private static void AddClubBack(CampaignGameStarter s, string hub, string up, int P)
        {
            Asked(s.AddPlayerLine(hub + "_back", hub, hub + "_back_npc", SotorText.Get("sotor_myth_vis_p_playing_back"), null, null, 90));
            AddClubLanding(s, hub + "_back_npc", hub + "_back_npc", ("back", 1), up, P);
        }

        private static void AddClubLanding(CampaignGameStarter s, string id, string input, (string id, int who) line, string to, int P,
            Func<bool> also = null)
        {
            string at = to;
            for (int i = 0; ; i++)
            {
                string target = at;
                int who = line.who;
                var sentence = s.AddDialogLine(id + "_to" + i, input, target, SotorText.Get(VisId(line.id)),
                    () =>
                    {
                        if ((also != null && !also()) || Landing(to) != target) return false;
                        _lastSpoke = who;
                        return true;
                    }, null, P);
                if (sentence != null)
                {
                    sentence.IsSpeaker = who == 1 ? (ConversationSentence.OnMultipleConversationConsequenceDelegate)IsL1 : IsL2;
                    sentence.IsListener = IsPlayer;
                }
                if (!ConcernParent.TryGetValue(at, out var up)) break;
                at = up;
            }
        }

        private static bool IsPlayer(IAgent a) => a?.Character != null && a.Character == CharacterObject.PlayerCharacter;

        private static string VisId(string id) => id.StartsWith("sotor_", StringComparison.Ordinal) ? id : "sotor_myth_vis_" + id;

        private static int _lastSpoke = 1;

        private static void Asked(ConversationSentence option)
        {
            if (option != null) option.IsListener = a => _lastSpoke == 2 ? IsL2(a) : _lastSpoke == 3 ? IsSpouse(a) : IsL1(a);
        }

        public static IAgent WeddingSpouse;

        private static int _slips;

        private static bool IsSpouse(IAgent a) => a != null && a == WeddingSpouse;

        private static bool WeddingTalk(AbilitySystem.Missions.SotorMythicBaseMission.WeddingTalks talk) =>
            AbilitySystem.Missions.SotorMythicBaseMission.WeddingTalkNow == talk && InWedding() && SetSpouse() && SetPlayer();

        private static bool InWedding()
        {
            var cm = Campaign.Current?.ConversationManager;
            if (WeddingSpouse == null || cm == null || !WeddingSpouse.IsActive()) return false;
            try
            {
                foreach (var a in cm.ConversationAgents)
                    if (a == WeddingSpouse) return true;
                cm.AddConversationAgents(new[] { WeddingSpouse }, true);
                return true;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Wedding: the spouse could not join the talk ({ex.GetType().Name}): {ex.Message}");
                return false;
            }
        }

        private static void AddWedding(CampaignGameStarter s, int P)
        {
            const int Me = 0, Lich = 1, Spouse = 3;
            int W = P + 10;
            var trance = (ConversationSentence.OnConsequenceDelegate)(() => AbilitySystem.Missions.SotorMythicBaseMission.WeddingTrance(true));
            var lucid = (ConversationSentence.OnConsequenceDelegate)(() => AbilitySystem.Missions.SotorMythicBaseMission.WeddingTrance(false));

            Wed(s, L + "_cer_in", "start", new[]
            {
                ("cer_2", Lich, Spouse), ("cer_3", Spouse, Lich), ("cer_4", Lich, Spouse), ("cer_5", Spouse, Lich), ("cer_6", Lich, Spouse),
                ("cer_7", Spouse, Lich), ("cer_8", Lich, Spouse), ("cer_9", Spouse, Me),
                ("cer_10", Spouse, Lich), ("cer_11", Lich, Spouse), ("cer_12", Spouse, Lich), ("cer_13", Lich, Spouse), ("cer_14", Spouse, Lich),
                ("cer_15", Lich, Spouse), ("cer_16", Spouse, Lich), ("cer_17", Lich, Spouse), ("cer_18", Lich, Me), ("cer_19", Lich, Me),
            }, L + "_cer_object", () => WeddingTalk(AbilitySystem.Missions.SotorMythicBaseMission.WeddingTalks.Ceremony), () => _slips = 0, W);

            Asked(s.AddPlayerLine(L + "_cer_p_object", L + "_cer_object", L + "_cer_objected", SotorText.Get(T + "p_cer_object"), null, () => _slips++, 101));
            Wed(s, L + "_cer_objected", L + "_cer_objected", new[] { ("cer_20", Spouse, Lich) }, L + "_cer_objected_1", null, null, P);
            Wed(s, L + "_cer_obj_go", L + "_cer_objected_1", new[] { ("cer_21", Lich, Me) }, L + "_cer_obj_urge", () => _slips <= 1, null, P + 1);
            Wed(s, L + "_cer_obj_off", L + "_cer_objected_1", new[] { ("cer_21", Lich, Me) }, L + "_cer_off", null, null, P);
            Wed(s, L + "_cer_obj_urge", L + "_cer_obj_urge", new[] { ("cer_urge_1", Lich, Me) }, L + "_cer_vows2", null, null, P);
            Asked(s.AddPlayerLine(L + "_cer_p_silent", L + "_cer_object", L + "_cer_vows", SotorText.Get(T + "p_cer_silent"), null, null, 100));

            Wed(s, L + "_cer_vows", L + "_cer_vows", new[] { ("cer_22", Lich, Me) }, L + "_cer_vows2", null, null, P);
            Wed(s, L + "_cer_vows2", L + "_cer_vows2", new[]
            {
                ("cer_23", Spouse, Lich), ("cer_24", Lich, Spouse), ("cer_25", Spouse, Lich), ("cer_26", Lich, Spouse),
                ("cer_27", Spouse, Lich), ("cer_28", Lich, Spouse), ("cer_29", Lich, Spouse), ("cer_30", Spouse, Lich), ("cer_31", Lich, Me),
                ("cer_32", Lich, Me),
            }, L + "_cer_ido", null, null, P);
            Asked(s.AddPlayerLine(L + "_cer_p_ido", L + "_cer_ido", L + "_cer_slip", SotorText.Get(T + "p_cer_ido"), null, null, 101));
            Asked(s.AddPlayerLine(L + "_cer_p_cant", L + "_cer_ido", L + "_cer_cold", SotorText.Get(T + "p_cer_cant"), null, () => _slips++, 100));

            Wed(s, L + "_cer_cold_go", L + "_cer_cold", new[] { ("cer_out_1", Lich, Me), ("cer_urge_2", Lich, Me), ("cer_32", Lich, Me) },
                L + "_cer_ido", () => _slips <= 1, null, P + 1);
            Wed(s, L + "_cer_cold", L + "_cer_cold", new[] { ("cer_out_1", Lich, Me) }, L + "_cer_off", null, null, P);

            Wed(s, L + "_cer_slip", L + "_cer_slip", new[] { ("cer_33", Spouse, Lich), ("cer_34", Lich, Spouse), ("cer_35", Spouse, Me) },
                L + "_cer_lucid", null, null, P, lastConsequence: lucid);
            Asked(s.AddPlayerLine(L + "_cer_p_sorry", L + "_cer_lucid", L + "_cer_sorry", SotorText.Get(T + "p_cer_sorry"), null, null, 101));
            Wed(s, L + "_cer_sorry", L + "_cer_sorry", new[] { ("cer_36", Spouse, Me), ("cer_37", Lich, Me) }, L + "_cer_pron", null, null, P);
            Asked(s.AddPlayerLine(L + "_cer_p_silent2", L + "_cer_lucid", L + "_cer_pron", SotorText.Get(T + "p_cer_silent2"), null, null, 100));

            Wed(s, L + "_cer_pron", L + "_cer_pron", new[] { ("cer_38", Lich, Me), ("cer_39", Spouse, Me) }, L + "_cer_kill", null, null, P);
            Asked(s.AddPlayerLine(L + "_cer_p_execute", L + "_cer_kill", "close_window", SotorText.Get(T + "p_cer_execute"), null,
                () => AbilitySystem.Missions.SotorMythicBaseMission.AskExecution(), 101));
            Asked(s.AddPlayerLine(L + "_cer_p_cant2", L + "_cer_kill", L + "_cer_last", SotorText.Get(T + "p_cer_cant2"), null, () => _slips++, 100));

            Wed(s, L + "_cer_last_go", L + "_cer_last", new[] { ("cer_urge_3", Lich, Me) }, L + "_cer_kill", () => _slips <= 1, null, P + 1);
            Wed(s, L + "_cer_last", L + "_cer_last", new[] { ("cer_out_2", Lich, Spouse) }, L + "_cer_off", null, trance, P);

            Wed(s, L + "_cer_spared", "start", new[] { ("cer_out_2", Lich, Spouse) }, L + "_cer_off",
                () => WeddingTalk(AbilitySystem.Missions.SotorMythicBaseMission.WeddingTalks.Spared), trance, W);

            Wed(s, L + "_cer_off", L + "_cer_off", new[] { ("cer_out_3", Lich, Me), ("cer_out_4", Spouse, Lich), ("cer_out_5", Lich, Spouse) },
                "close_window", null, () => AbilitySystem.Missions.SotorMythicBaseMission.AskCallOff(), P);
        }

        private static void Wed(CampaignGameStarter s, string name, string input, (string id, int who, int to)[] lines, string output,
            ConversationSentence.OnConditionDelegate condition, ConversationSentence.OnConsequenceDelegate consequence, int priority,
            ConversationSentence.OnConsequenceDelegate lastConsequence = null)
        {
            string from = input;
            for (int i = 0; i < lines.Length; i++)
            {
                string to = i == lines.Length - 1 ? output : name + "_" + (i + 1);
                int who = lines[i].who;
                ConversationSentence.OnConditionDelegate first = i == 0 ? condition : null;
                ConversationSentence.OnConsequenceDelegate then = i == 0 ? consequence : null;
                if (i == lines.Length - 1 && lastConsequence != null) then = then == null ? lastConsequence : then + lastConsequence;
                var sentence = s.AddDialogLine(name + "_" + i, from, to, SotorText.Get(T + lines[i].id),
                    () =>
                    {
                        if (first != null && !first()) return false;
                        _lastSpoke = who == 3 ? 3 : 1;
                        return true;
                    }, then, i == 0 ? priority : 300);
                if (sentence != null)
                {
                    sentence.IsSpeaker = WeddingAgent(who);
                    sentence.IsListener = WeddingAgent(lines[i].to);
                }
                from = to;
            }
        }

        private static ConversationSentence.OnMultipleConversationConsequenceDelegate WeddingAgent(int who) =>
            who == 3 ? (ConversationSentence.OnMultipleConversationConsequenceDelegate)IsSpouse : who == 1 ? IsL1 : (ConversationSentence.OnMultipleConversationConsequenceDelegate)IsPlayer;

        private static readonly System.Collections.Generic.HashSet<string> _asked = new System.Collections.Generic.HashSet<string>();

        private static readonly System.Collections.Generic.Dictionary<string, string> ConcernParent = new System.Collections.Generic.Dictionary<string, string>();
        private static readonly System.Collections.Generic.Dictionary<string, string[]> ConcernKeys = new System.Collections.Generic.Dictionary<string, string[]>();

        private static readonly System.Collections.Generic.Dictionary<string, Func<bool>> ConcernOnly = new System.Collections.Generic.Dictionary<string, Func<bool>>();

        private static bool Offered(string key) => !_asked.Contains(key) && (!ConcernOnly.TryGetValue(key, out var only) || only());

        private static bool HasConcerns(string hub)
        {
            if (!ConcernKeys.TryGetValue(hub, out var keys)) return true;
            foreach (string k in keys)
                if (Offered(k)) return true;
            return hub == L + "_sq_how" && SpouseHere();
        }

        private static string Landing(string hub)
        {
            while (!HasConcerns(hub) && ConcernParent.TryGetValue(hub, out var up)) hub = up;
            return hub;
        }

        private static void AddLanding(CampaignGameStarter s, string id, string input, string text, string to,
            ConversationSentence.OnConditionDelegate also, int priority)
        {
            string at = to;
            for (int i = 0; ; i++)
            {
                string target = at;
                s.AddDialogLine(id + "_to" + i, input, target, text, () => (also == null || also()) && Landing(to) == target, null, priority);
                if (!ConcernParent.TryGetValue(at, out var up)) break;
                at = up;
            }
        }

        private static void AddSpouseQuestion(CampaignGameStarter s, string hub, string key, string[] answers, string next, int order, int P) =>
            AddQuestion(s, L + "_sp", hub, key, T + "p_spouse_" + key, answers, next, () => SetSpouse() && SetPlayer(), order, P);

        private static void AddSpouseBack(CampaignGameStarter s, string hub, string up, string line, int P) =>
            AddBack(s, hub, up, line, () => SetSpouse() && SetPlayer(), P);

        private static void AddGraveyardQuestions(CampaignGameStarter s, int P)
        {
            string root = L + "_gy_choice", gq = L + "_gq";
            string wraiths = L + "_gq_wraiths", what = L + "_gq_what", where = L + "_gq_where";
            string lords = L + "_gq_lords", clan = L + "_gq_clan", orders = L + "_gq_orders";
            string barrow = L + "_gq_barrow", necro = L + "_gq_necro", why = L + "_gq_whybarrow";
            ConcernParent[gq] = root;
            ConcernParent[wraiths] = gq;
            ConcernParent[lords] = gq;
            ConcernParent[barrow] = gq;

            ConcernKeys[gq] = new[] { "gyt_wraiths", "gyt_lords", "gyt_barrow" };
            ConcernOnly["gyt_wraiths"] = () => HasConcerns(wraiths);
            ConcernOnly["gyt_lords"] = () => B != null && B.Stage >= SotorMythicPathBehavior.LichLords && HasConcerns(lords);
            ConcernOnly["gyt_barrow"] = () => B != null && B.Stage >= SotorMythicPathBehavior.LichSanctum && HasConcerns(barrow);
            ConcernParent[necro] = barrow;
            ConcernParent[why] = barrow;
            ConcernKeys[barrow] = new[] { "gy_necro", "gy_whybarrow" };
            ConcernKeys[necro] = new[] { "gy_danger", "gy_serve" };
            ConcernKeys[why] = new[] { "gy_graveyard", "gy_yourself" };
            ConcernParent[what] = wraiths;
            ConcernParent[where] = wraiths;
            ConcernParent[clan] = lords;
            ConcernParent[orders] = lords;
            ConcernKeys[wraiths] = new[] { "gy_what", "gy_where" };
            ConcernKeys[what] = new[] { "gy_talk", "gy_kill" };
            ConcernKeys[where] = new[] { "gy_host", "gy_me" };
            ConcernKeys[lords] = new[] { "gy_clan", "gy_orders" };
            ConcernKeys[clan] = new[] { "gy_memory" };
            ConcernKeys[orders] = new[] { "gy_die" };

            s.AddPlayerLine(L + "_gy_more", root, L + "_gy_more_npc", SotorText.Get(T + "p_gy_more"),
                () => B != null && B.Get(SotorMythicPathBehavior.KAskedWho) == 1 && BeforeTheBarrow() && HasConcerns(gq),
                () => _asked.Clear(), 103);
            s.AddDialogLine(L + "_gy_more_npc", L + "_gy_more_npc", gq, SotorText.Get(T + "a_gy_more"), null, null, P);

            s.AddPlayerLine(L + "_gy_wraiths", gq, L + "_gq_wraiths_npc", SotorText.Get(T + "p_q_wraiths"),
                () => Offered("gyt_wraiths"), null, 104);
            s.AddDialogLine(L + "_gq_wraiths_npc", L + "_gq_wraiths_npc", wraiths, SotorText.Get(T + "a_q_topic"), null, null, P);
            s.AddPlayerLine(L + "_gy_lords", gq, L + "_gq_lords_npc", SotorText.Get(T + "p_q_lords"),
                () => Offered("gyt_lords"), null, 103);
            s.AddDialogLine(L + "_gq_lords_npc", L + "_gq_lords_npc", lords, SotorText.Get(T + "a_q_topic"), null, null, P);
            s.AddPlayerLine(L + "_gy_barrow", gq, L + "_gq_barrow_npc", SotorText.Get(T + "p_q_barrow"),
                () => Offered("gyt_barrow"), null, 102);
            s.AddDialogLine(L + "_gq_barrow_npc", L + "_gq_barrow_npc", barrow, SotorText.Get(T + "a_q_topic_it"), null, null, P);
            AddGraveyardBack(s, gq, P);

            string q = L + "_gq";
            AddQuestion(s, q, wraiths, "gy_what", T + "p_q_what", new[] { "a_q_what" }, what, null, 110, P);
            AddQuestion(s, q, what, "gy_talk", T + "p_q_talk", new[] { "a_q_talk" }, what, null, 110, P);
            AddQuestion(s, q, what, "gy_kill", T + "p_q_kill", new[] { "a_q_kill" }, what, null, 109, P);
            AddBack(s, what, wraiths, "q6_what_else", null, P);
            AddQuestion(s, q, wraiths, "gy_where", T + "p_q_where", new[] { "a_q_where_1", "a_q_where_2" }, where, null, 109, P);
            AddQuestion(s, q, where, "gy_host", T + "p_q_host", new[] { "a_q_host" }, where, null, 110, P);
            AddQuestion(s, q, where, "gy_me", T + "p_q_me", new[] { "a_q_me" }, where, null, 109, P);
            AddBack(s, where, wraiths, "q6_what_else", null, P);
            AddBack(s, wraiths, gq, "q6_what_else", null, P);
            AddQuestion(s, q, lords, "gy_clan", T + "p_q_clan", new[] { "a_q_clan" }, clan, null, 110, P);
            AddQuestion(s, q, clan, "gy_memory", T + "p_q_memory", new[] { "a_q_memory" }, clan, null, 110, P);
            AddBack(s, clan, lords, "q6_what_else", null, P);
            AddQuestion(s, q, lords, "gy_orders", T + "p_q_orders", new[] { "a_q_orders" }, orders, null, 109, P);
            AddQuestion(s, q, orders, "gy_die", T + "p_q_die", new[] { "a_q_die" }, orders, null, 110, P);
            AddBack(s, orders, lords, "q6_what_else", null, P);
            AddBack(s, lords, gq, "q6_what_else", null, P);

            AddQuestion(s, q, barrow, "gy_necro", T + "p_q_necro", new[] { "a_q_necro" }, necro, null, 110, P);
            AddQuestion(s, q, necro, "gy_danger", T + "p_q_danger", new[] { "a_q_danger" }, necro, null, 110, P);
            AddQuestion(s, q, necro, "gy_serve", T + "p_q_serve", new[] { "a_q_serve" }, necro, null, 109, P);
            AddBack(s, necro, barrow, "q6_what_else", null, P);
            AddQuestion(s, q, barrow, "gy_whybarrow", T + "p_q_whybarrow", new[] { "a_q_whybarrow" }, why, null, 109, P);
            AddQuestion(s, q, why, "gy_graveyard", T + "p_q_graveyard", new[] { "a_q_graveyard_1", "a_q_graveyard_2" }, why, null, 110, P);
            AddQuestion(s, q, why, "gy_yourself", T + "p_q_yourself", new[] { "a_q_yourself" }, why, null, 109, P);
            AddBack(s, why, barrow, "q6_what_else", null, P);
            AddBack(s, barrow, gq, "q6_what_else", null, P);
        }

        private static void AddSanctumQuestions(CampaignGameStarter s, int P)
        {
            string root = L + "_wait_choice", sq = L + "_sq", studies = L + "_sq_studies", place = L + "_sq_place";
            ConcernParent[sq] = root;
            ConcernParent[studies] = sq;
            ConcernParent[place] = sq;

            ConcernKeys[sq] = new[] { "sqt_studies", "sqt_place", "sqt_others" };
            ConcernOnly["sqt_others"] = SotorServantDialogs.MortHouseholdOpen;
            ConcernKeys[studies] = new[] { "sq_scrolls", "sq_necro", "sq_teach" };
            ConcernKeys[place] = new[] { "sq_like", "sq_do" };
            ConcernOnly["sqt_studies"] = () => B != null && B.Stage == SotorMythicPathBehavior.LichTomes && HasConcerns(studies);
            ConcernOnly["sqt_place"] = () => HasConcerns(place);

            s.AddPlayerLine(L + "_sq_open", root, L + "_sq_open_npc", SotorText.Get(T + "p_gy_more"),
                () => B != null && On(SotorPathStep.Accepted) && B.Stage >= SotorMythicPathBehavior.LichTomes
                      && B.Stage <= SotorMythicPathBehavior.LichPhylactery && HasConcerns(sq),
                () => _asked.Clear(), 101);
            s.AddDialogLine(L + "_sq_open_npc", L + "_sq_open_npc", sq, SotorText.Get(T + "a_ask_lich"), null, null, P);
            s.AddPlayerLine(L + "_sq_studies", sq, L + "_sq_studies_npc", SotorText.Get(T + "p_sq_studies"), () => Offered("sqt_studies"), null, 104);
            s.AddDialogLine(L + "_sq_studies_npc", L + "_sq_studies_npc", studies, SotorText.Get(T + "a_q_topic"), null, null, P);
            s.AddPlayerLine(L + "_sq_place", sq, L + "_sq_place_npc", SotorText.Get(T + "p_sq_place"), () => Offered("sqt_place"), null, 103);
            s.AddDialogLine(L + "_sq_place_npc", L + "_sq_place_npc", place, SotorText.Get(T + "a_q_topic_it"), null, null, P);
            AddBack(s, sq, root, "q6_what_else", null, P);

            string q = L + "_sqq";
            AddQuestion(s, q, studies, "sq_scrolls", T + "p_sq_scrolls", new[] { "a_sq_scrolls" }, studies, null, 110, P);
            AddQuestion(s, q, studies, "sq_necro", T + "p_sq_necro", new[] { "a_sq_necro" }, studies, null, 109, P);
            AddQuestion(s, q, studies, "sq_teach", T + "p_sq_teach", new[] { "a_sq_teach" }, studies, null, 108, P);
            AddBack(s, studies, sq, "q6_what_else", null, P);
            AddQuestion(s, q, place, "sq_like", T + "p_sq_like", new[] { "a_sq_like" }, place, null, 110, P);
            AddQuestion(s, q, place, "sq_do", T + "p_sq_do", new[] { "a_sq_do" }, place, null, 109, P);
            AddBack(s, place, sq, "q6_what_else", null, P);
        }

        private static bool BeforeTheBarrow() =>
            B != null && B.Stage >= SotorMythicPathBehavior.LichSouls && B.Stage <= SotorMythicPathBehavior.LichSanctum
            && !(B.Stage == SotorMythicPathBehavior.LichSanctum && B.StageTaskDone());

        private static void AddGraveyardBack(CampaignGameStarter s, string hub, int P)
        {
            s.AddPlayerLine(hub + "_back", hub, hub + "_back_npc", SotorText.Get(T + "p_teach_back"), null, null, 90);
            s.AddDialogLine(hub + "_back_npc", hub + "_back_npc", L + "_gy_choice", SotorText.Get(T + "a_q_done"),
                () => B != null && B.Stage < SotorMythicPathBehavior.LichSanctum, null, P + 1);
            s.AddDialogLine(hub + "_back_npc3", hub + "_back_npc", L + "_gy_choice", SotorText.Get(T + "a_q_done_3"), null, null, P);
        }

        private static void AddQuestion(CampaignGameStarter s, string prefix, string hub, string key, string prompt, string[] answers,
            string next, ConversationSentence.OnConditionDelegate ready, int order, int P, Func<bool> only = null, Action picked = null)
        {
            if (only != null) ConcernOnly[key] = only;
            string answer = prefix + "_a_" + key;
            s.AddPlayerLine(prefix + "_q_" + key, hub, answer, SotorText.Get(prompt),
                () => Offered(key) && (ready == null || ready()),
                () =>
                {
                    _asked.Add(key);
                    picked?.Invoke();
                }, order);
            string last = answer;
            if (answers.Length > 1)
            {
                var head = new string[answers.Length - 1];
                Array.Copy(answers, head, head.Length);
                last = answer + "_last";
                Chain(s, answer, answer, head, last, null, null, P);
            }
            AddLanding(s, answer + "_end", last, SotorText.Get(T + answers[answers.Length - 1]), next, null, P);
        }

        private static void AddBack(CampaignGameStarter s, string hub, string up, string line, ConversationSentence.OnConditionDelegate ready, int P)
        {
            s.AddPlayerLine(hub + "_back", hub, hub + "_back_npc", SotorText.Get(T + "p_teach_back"), null, null, 90);
            AddLanding(s, hub + "_back_npc", hub + "_back_npc", SotorText.Get(T + line), up, ready, P);
        }

        private static void Spoken(CampaignGameStarter s, string name, string input, (string id, int who)[] lines, string output,
            ConversationSentence.OnConditionDelegate condition, ConversationSentence.OnConsequenceDelegate consequence, int priority,
            bool toPlayer = false)
        {
            string from = input;
            for (int i = 0; i < lines.Length; i++)
            {
                string to = i == lines.Length - 1 ? output : name + "_" + (i + 1);

                int who = lines[i].who;
                ConversationSentence.OnConditionDelegate first = i == 0 ? condition : null;
                var sentence = s.AddDialogLine(name + "_" + i, from, to, SotorText.Get(VisId(lines[i].id)),
                    () =>
                    {
                        if (first != null && !first()) return false;
                        _lastSpoke = who;
                        return true;
                    }, i == 0 ? consequence : null, i == 0 ? priority : 300);
                if (sentence != null)
                {

                    if (lines[i].who == 1) { sentence.IsSpeaker = IsL1; sentence.IsListener = toPlayer ? IsPlayer : IsL2; }
                    else { sentence.IsSpeaker = IsL2; sentence.IsListener = toPlayer ? IsPlayer : IsL1; }
                }
                from = to;
            }
        }

        private static int GmResult => B?.Get(SotorMythicPathBehavior.KGravemootDone) ?? 0;

        private static bool GmWon() => GmResult == 1;

        private static bool GmFlag(string key) => B != null && B.Get(key) > 0;

        private static bool MissedGravemoot() => B != null && GmResult == 0
            && B.Get(SotorGravemootInvitation.KInvite) == SotorGravemootInvitation.Failed
            && (int)CampaignTime.Now.ToHours >= B.Get(SotorGravemootInvitation.KSulkUntil);

        internal static bool AscensionOver() => B != null && On(SotorPathStep.Risen)
            && (GmResult > 0 || B.Get(SotorGravemootInvitation.KInvite) == SotorGravemootInvitation.Failed);

        private static SotorLichBarrowTips.Answer _barrowTip;

        private static void AskBarrow()
        {
            _barrowTip = SotorLichBarrowTips.Ask(out Settlement near);
            try { MBTextManager.SetTextVariable("SETTLEMENT", near?.Name ?? new TextObject("")); } catch { }
        }

        private static void AddAfterGravemoot(CampaignGameStarter s, int P)
        {
            string menu = L + "_risen_choice";

            string f = L + "_gmf";
            ConcernParent[f] = menu;
            ConcernKeys[f] = new[] { "gmf_what", "gmf_sorry" };
            s.AddPlayerLine(L + "_risen_gmf", menu, L + "_gmf_npc", SotorText.Get(T + "p_gm_urgent"), () => MissedGravemoot() && SetPlayer(),
                () => _asked.Clear(), 104);
            s.AddDialogLine(L + "_gmf_npc", L + "_gmf_npc", f, SotorText.Get(T + "gm_urgent"), null, null, P);
            AddQuestion(s, L + "_gmf", f, "gmf_what", T + "p_gm_urgent_what", new[] { "gm_urgent_what" }, f, null, 110, P);
            AddQuestion(s, L + "_gmf", f, "gmf_sorry", T + "p_gm_urgent_sorry", new[] { "gm_urgent_sorry" }, f, null, 109, P);
            AddBack(s, f, menu, "q6_what_else", null, P);

            s.AddPlayerLine(L + "_risen_brw", menu, L + "_brw_npc", SotorText.Get(T + "p_barrow"),
                () => AscensionOver() && !SotorServantDialogs.MortHouseholdOpen() && SetPlayer(), AskBarrow, 103);
            s.AddDialogLine(L + "_brw_new", L + "_brw_npc", menu, SotorText.Get(T + "barrow_new"),
                () => _barrowTip == SotorLichBarrowTips.Answer.New, null, P + 2);
            s.AddDialogLine(L + "_brw_standing", L + "_brw_npc", menu, SotorText.Get(T + "barrow_standing"),
                () => _barrowTip == SotorLichBarrowTips.Answer.Standing, null, P + 1);
            s.AddDialogLine(L + "_brw_none", L + "_brw_npc", menu, SotorText.Get(T + "barrow_none"), null, null, P);

            string e = L + "_gme", e1w = L + "_gme1w", e1l = L + "_gme1l", e2 = L + "_gme2", e2a = L + "_gme2a", e2b = L + "_gme2b",
                e3 = L + "_gme3", e3b = L + "_gme3b", e3c = L + "_gme3c", e3d = L + "_gme3d", e4 = L + "_gme4", e4a = L + "_gme4a";
            ConcernParent[e] = menu;
            foreach (string sub in new[] { e1w, e1l, e2, e3, e4 }) ConcernParent[sub] = e;
            ConcernParent[e2a] = e2;
            ConcernParent[e2b] = e2;
            ConcernParent[e3b] = e3;
            ConcernParent[e3c] = e3;
            ConcernParent[e3d] = e3;
            ConcernParent[e4a] = e4;
            ConcernKeys[e] = new[] { "gm_e1w", "gm_e1l", "gm_e2", "gm_e3", "gm_e4", "gm_whyme" };
            ConcernKeys[e1w] = new[] { "gm_see", "gm_isphyl", "gm_where" };
            ConcernKeys[e1l] = new[] { "gm_lookafter", "gm_getback" };
            ConcernKeys[e2] = new[] { "gm_rules_w", "gm_rules_l", "gm_friend", "gm_goback_w", "gm_goback_l" };
            ConcernKeys[e2a] = new[] { "gm_didi", "gm_changed" };
            ConcernKeys[e2b] = new[] { "gm_gifts", "gm_archers" };
            ConcernKeys[e3] = new[] { "gm_who_h", "gm_who", "gm_place", "gm_guardian", "gm_dassie" };
            ConcernKeys[e3b] = new[] { "gm_rewards", "gm_leave" };
            ConcernKeys[e3c] = new[] { "gm_said" };
            ConcernKeys[e3d] = new[] { "gm_know", "gm_dislike" };
            ConcernKeys[e4] = new[] { "gm_lspouse_w", "gm_lspouse_k", "gm_lphyl_w", "gm_lphyl_l", "gm_lgm", "gm_lfriend", "gm_lall" };
            ConcernKeys[e4a] = new[] { "gm_die" };
            Func<bool> lost = () => !GmWon();

            s.AddPlayerLine(L + "_risen_gme", menu, L + "_gme_npc", SotorText.Get(T + "p_gm_about"), () => GmResult > 0 && SetPlayer(),
                () =>
                {
                    _asked.Clear();
                    SotorServant.GravemootAfterTalkHeard();
                }, 104);
            s.AddDialogLine(L + "_gme_npc_w", L + "_gme_npc", e, SotorText.Get(T + "gm_about_won"), () => GmWon(), null, P + 2);
            s.AddDialogLine(L + "_gme_npc_v", L + "_gme_npc", e, SotorText.Get(T + "gm_about_vash"), () => GmResult == 2, null, P + 1);
            s.AddDialogLine(L + "_gme_npc_n", L + "_gme_npc", e, SotorText.Get(T + "gm_about_neb"), null, null, P);

            AddQuestion(s, L + "_gme", e, "gm_e1w", T + "p_gm_win_back", new[] { "gm_win_back" }, e1w, null, 110, P, only: GmWon);
            AddQuestion(s, L + "_gme", e, "gm_e1l", T + "p_gm_lose", new[] { "gm_lose" }, e1l, null, 110, P, only: lost);
            AddQuestion(s, L + "_gme", e1w, "gm_see", T + "p_gm_see", new[] { "gm_see" }, e1w, null, 110, P);
            AddQuestion(s, L + "_gme", e1w, "gm_isphyl", T + "p_gm_is_phyl", new[] { "gm_is_phyl_1", "gm_is_phyl_2" }, e1w, null, 109, P);
            AddQuestion(s, L + "_gme", e1w, "gm_where", T + "p_gm_where", new[] { "gm_where" }, e1w, null, 108, P);
            AddBack(s, e1w, e, "q6_what_else", null, P);
            AddQuestion(s, L + "_gme", e1l, "gm_lookafter", T + "p_gm_look_after", new[] { "gm_look_after" }, e1l, null, 110, P);
            AddQuestion(s, L + "_gme", e1l, "gm_getback", T + "p_gm_get_back", new[] { "gm_get_back" }, e1l, null, 109, P);
            AddBack(s, e1l, e, "q6_what_else", null, P);

            AddQuestion(s, L + "_gme", e, "gm_e2", T + "p_gm_tourney", new[] { "gm_tourney" }, e2, null, 109, P);
            AddQuestion(s, L + "_gme", e2, "gm_rules_w", T + "p_gm_rules", new[] { "gm_rules_won" }, e2a, null, 110, P, only: GmWon);
            AddQuestion(s, L + "_gme", e2, "gm_rules_l", T + "p_gm_rules", new[] { "gm_rules_lost" }, e2a, null, 110, P, only: lost);
            AddQuestion(s, L + "_gme", e2a, "gm_didi", T + "p_gm_did_i", new[] { "gm_did_i" }, e2a, null, 110, P, only: GmWon);
            AddQuestion(s, L + "_gme", e2a, "gm_changed", T + "p_gm_changed", new[] { "gm_changed" }, e2a, null, 109, P);
            AddBack(s, e2a, e2, "q6_what_else", null, P);
            AddQuestion(s, L + "_gme", e2, "gm_friend", T + "p_gm_friend", new[] { "gm_friend" }, e2b, null, 109, P);
            AddQuestion(s, L + "_gme", e2b, "gm_gifts", T + "p_gm_gifts", new[] { "gm_gifts" }, e2b, null, 110, P,
                only: () => GmFlag(SotorMythicPathBehavior.KShamshirWon) || GmFlag(SotorMythicPathBehavior.KGmRocksOffered));
            AddQuestion(s, L + "_gme", e2b, "gm_archers", T + "p_gm_archers", new[] { "gm_archers" }, e2b, null, 109, P);
            AddBack(s, e2b, e2, "q6_what_else", null, P);
            AddQuestion(s, L + "_gme", e2, "gm_goback_w", T + "p_gm_go_back", new[] { "gm_go_back_won_1", "gm_go_back_won_2" }, e2, null, 108, P, only: GmWon);
            AddQuestion(s, L + "_gme", e2, "gm_goback_l", T + "p_gm_go_back", new[] { "gm_go_back_lost" }, e2, null, 108, P, only: lost);
            AddBack(s, e2, e, "q6_what_else", null, P);

            Func<bool> humbled = () => GmFlag(SotorMythicPathBehavior.KGmHumbledVash);
            AddQuestion(s, L + "_gme", e, "gm_e3", T + "p_gm_lady", new[] { "gm_lady" }, e3, null, 108, P);
            AddQuestion(s, L + "_gme", e3, "gm_who_h", T + "p_gm_who", new[] { "gm_who_1", "gm_who_2", "gm_who_3" }, e3, null, 110, P, only: humbled);
            AddQuestion(s, L + "_gme", e3, "gm_who", T + "p_gm_who", new[] { "gm_who_1", "gm_who_2" }, e3, null, 110, P, only: () => !humbled());
            AddQuestion(s, L + "_gme", e3, "gm_place", T + "p_gm_place", new[] { "gm_place" }, e3b, null, 109, P, only: GmWon);
            AddQuestion(s, L + "_gme", e3b, "gm_rewards", T + "p_gm_rewards", new[] { "gm_rewards" }, e3b, null, 110, P);
            AddQuestion(s, L + "_gme", e3b, "gm_leave", T + "p_gm_leave", new[] { "gm_leave" }, e3b, null, 109, P);
            AddBack(s, e3b, e3, "q6_what_else", null, P);
            AddQuestion(s, L + "_gme", e3, "gm_guardian", T + "p_gm_guardian", new[] { "gm_guardian" }, e3c, null, 108, P,
                only: () => GmFlag(SotorMythicPathBehavior.KGmHeardMortVash));
            AddQuestion(s, L + "_gme", e3c, "gm_said", T + "p_gm_said", new[] { "gm_said" }, e3c, null, 110, P);

            AddBack(s, e3c, e3, "q6_what_else", null, P);
            AddQuestion(s, L + "_gme", e3, "gm_dassie", T + "p_gm_dassie", new[] { "gm_dassie" }, e3d, null, 107, P, only: GmWon);
            AddQuestion(s, L + "_gme", e3d, "gm_know", T + "p_gm_know", new[] { "gm_know_1", "gm_know_2" }, e3d, null, 110, P);
            AddQuestion(s, L + "_gme", e3d, "gm_dislike", T + "p_gm_dislike", new[] { "gm_dislike" }, e3d, null, 109, P);
            AddBack(s, e3d, e3, "q6_what_else", null, P);
            AddBack(s, e3, e, "q6_what_else", null, P);

            Func<bool> noWedding = () => B != null && B.Get(SotorMythicPathBehavior.KSpouseNoWedding) > 0;
            AddQuestion(s, L + "_gme", e, "gm_e4", T + "p_gm_lied", new[] { "gm_lied" }, e4, null, 107, P);
            AddQuestion(s, L + "_gme", e4, "gm_lspouse_w", T + "p_gm_lied_spouse", new[] { "gm_lied_spouse_wed" }, e4a, () => SetSpouse(), 110, P,
                only: () => !noWedding());
            AddQuestion(s, L + "_gme", e4, "gm_lspouse_k", T + "p_gm_lied_spouse", new[] { "gm_lied_spouse_kill" }, e4a, () => SetSpouse(), 110, P,
                only: noWedding);
            AddQuestion(s, L + "_gme", e4a, "gm_die", T + "p_gm_die", new[] { "gm_die" }, e4a, () => SetSpouse(), 110, P);

            AddBack(s, e4a, e4, "q6_what_else", null, P);
            AddQuestion(s, L + "_gme", e4, "gm_lphyl_w", T + "p_gm_lied_phyl", new[] { "gm_lied_phyl_won" }, e4, null, 109, P, only: GmWon);
            AddQuestion(s, L + "_gme", e4, "gm_lphyl_l", T + "p_gm_lied_phyl", new[] { "gm_lied_phyl_lost" }, e4, null, 109, P, only: lost);
            AddQuestion(s, L + "_gme", e4, "gm_lgm", T + "p_gm_lied_gm", new[] { "gm_lied_gm_1", "gm_lied_gm_2" }, e4, null, 108, P);

            AddQuestion(s, L + "_gme", e4, "gm_lfriend", T + "p_gm_lied_friend", new[] { "gm_lied_friend" }, e4, null, 107, P,
                only: () => SotorRivalLich.IsWon);
            AddQuestion(s, L + "_gme", e4, "gm_lall", T + "p_gm_lied_all", new[] { "gm_lied_all" }, e4, null, 106, P);
            AddBack(s, e4, e, "q6_what_else", null, P);

            AddQuestion(s, L + "_gme", e, "gm_whyme", T + "p_gm_why_me", new[] { "gm_why_me_1", "gm_why_me_2" }, e, null, 106, P);

            AddBack(s, e, menu, "q6_what_else", null, P);
        }

        public const float RandomVisitChance = 0.15f;
        private static readonly string[] RandomVisits = { "rv1", "rv2", "rv3", "rv4", "rv5" };

        private static bool RollRandomVisit()
        {
            if (MBRandom.RandomFloat >= RandomVisitChance) return false;
            var pool = new System.Collections.Generic.List<string>(RandomVisits);
            if (SotorServant.CalibanInSanctum) pool.Add("rv6");
            if (SotorServant.CalibanInSanctum && SotorServant.CalibanNamed) pool.Add("rv7");
            MBTextManager.SetTextVariable("SOTOR_MENTOR_RV", SotorText.GetObject(T + pool[MBRandom.RandomInt(pool.Count)]));
            return true;
        }

        private static bool SetPlayer()
        {
            try
            {
                if (CharacterObject.PlayerCharacter != null) StringHelpers.SetCharacterProperties("PLAYER", CharacterObject.PlayerCharacter);
                if (Hero.MainHero != null) MBTextManager.SetTextVariable("PLAYER_NAME", Hero.MainHero.Name);
            }
            catch { }
            return true;
        }

        private static void Chain(CampaignGameStarter s, string name, string input, string[] lines, string output,
            ConversationSentence.OnConditionDelegate condition, ConversationSentence.OnConsequenceDelegate consequence, int priority)
        {
            string from = input;
            for (int i = 0; i < lines.Length; i++)
            {
                string to = i == lines.Length - 1 ? output : name + "_" + (i + 1);
                s.AddDialogLine(name + "_" + i, from, to, SotorText.Get(T + lines[i]),
                    i == 0 ? condition : null, i == 0 ? consequence : null, i == 0 ? priority : 300);
                from = to;
            }
        }

        private static string[] Ids(string[] lines) => lines;

        private static bool _introTalk;

        internal static void MarkIntroTalk() => _introTalk = true;

        private static string NextAfterIntro(int stage)
        {
            if (stage == SotorMythicPathBehavior.LichSpouse) return L + "_spouse_choice";
            if (stage == SotorMythicPathBehavior.LichAscension) return L + "_rite_choice";
            if (stage <= SotorMythicPathBehavior.LichSanctum) return L + "_gy_choice";
            return L + "_wait_choice";
        }

        private static bool Done(int stage) => AtStage(stage) && Owed != stage && !B.AwaitingHello && B.StageTaskDone();

        public static bool Stage4SignOffDue => B != null && Done(SotorMythicPathBehavior.LichTomes);

        public static void SignOffStage4()
        {
            B.TakeTomeScrolls();
            B.SetPhylStep(SotorMythicPathBehavior.PhylChapter, 24);
            Owe(SotorMythicPathBehavior.LichPhylactery);
            if (SotorServantRoads.NotesWon) SotorServantRoads.NotesSaid("at Mort's stage 4 sign-off");
        }

        private static void Owe(int stage)
        {
            B.SetValue(SotorMythicPathBehavior.KIntroOwed, stage);
            B.Advance();
        }

        private static bool IntroReady(int stage)
        {
            if (stage == SotorMythicPathBehavior.LichPhylactery) return B.PhylListDue;
            if (stage == SotorMythicPathBehavior.LichSpouse) return B.PhylacteryFinished;
            return true;
        }

        private static bool TalkingToFirstLordHere()
        {
            Hero lord = B?.FirstLord;
            var c = CharacterObject.OneToOneConversationCharacter;
            return lord != null && c != null && c == lord.CharacterObject && B.Path == SotorPath.Lich
                   && TaleWorlds.MountAndBlade.Mission.Current?.GetMissionBehavior<AbilitySystem.Missions.SotorMythicBaseMission>() != null;
        }

        private static bool AtHisGraveyard()
        {
            var c = CharacterObject.OneToOneConversationCharacter;
            return c != null && c.StringId == SotorMentorDialogs.LichId
                   && TaleWorlds.MountAndBlade.Mission.Current?.GetMissionBehavior<AbilitySystem.Missions.SotorMythicBaseMission>()?.IsLichGraveyard == true;
        }

        private static bool FirstLordHeld() => B != null && (B.FirstLordIsHeld || B.FirstLordBackBeforeSignOff);

        private static bool HasSpouse() => Hero.MainHero?.Spouse != null && Hero.MainHero.Spouse.IsAlive;

        private static bool SpouseHere() => HasSpouse() && Hero.MainHero.Spouse.PartyBelongedTo == MobileParty.MainParty;

        private static bool SetLord()
        {
            try
            {
                Hero lord = B?.FirstLord;
                if (lord?.CharacterObject != null) StringHelpers.SetCharacterProperties("LORD", lord.CharacterObject);
            }
            catch { }
            return true;
        }

        private static bool SetSpouse()
        {
            try
            {
                Hero spouse = Hero.MainHero?.Spouse;
                if (spouse?.CharacterObject != null && spouse.IsAlive)
                {
                    StringHelpers.SetCharacterProperties("SPOUSE", spouse.CharacterObject);
                    MBTextManager.SetTextVariable("SPOUSE_NAME", spouse.Name);
                }
                else
                {
                    int given = B?.Get(SotorMythicPathBehavior.KSpouseFemale) ?? 0;
                    bool female = given > 0 ? given == 1 : Hero.MainHero?.IsFemale != true;

                    var who = TextObject.GetEmpty();
                    who.SetTextVariable("GENDER", female ? 1 : 0);
                    MBTextManager.SetTextVariable("SPOUSE", who);
                }
            }
            catch { }
            return true;
        }

        private static void SetLine(string id)
        {
            MBTextManager.SetTextVariable("SOTOR_MENTOR_LINE", SotorText.GetObject(T + id));
        }
    }
}
