using System;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Conversation;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;
using H = SOTOR.AbilitySystem.Missions.SotorGravemootTournament;
using Box = SOTOR.AbilitySystem.Missions.SotorGravemootPreview;
using FinalRound = SOTOR.AbilitySystem.Missions.SotorGravemootFinal;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorGravemootTournamentDialogs
    {
        private const string G = "sotor_gt";
        private const string T = "sotor_gt_";
        private const int P = 650;
        private const string Close = "close_window";

        private static H Host => H.Current;
        private static Agent Master => Host?.AgentOf(Box.MasterId);
        private static Agent Neb => Host?.AgentOf(SotorMentorDialogs.VisitingLichId);
        private static Agent Mort => Host?.AgentOf(SotorMentorDialogs.LichId);
        private static Agent Count => Host?.AgentOf(Box.CountId);
        private static Agent Vash => Host?.AgentOf(SotorMentorHeroes.VeiledLichId);
        private static Agent Elder => Host?.AgentOf(SotorMentorDialogs.VampireId);
        private static Agent Wraith => Host?.AgentOf(Box.WraithId);

        public static void Add(CampaignGameStarter s)
        {
            AddArrival(s);
            AddAnnouncements(s);
            AddReady(s);
            AddBreaks(s);
        }

        private static void AddBreaks(CampaignGameStarter s)
        {
            AddMelee(s);
            AddArcheryBreak(s);
            AddJoustBreak(s);
            AddDuelBreak(s);
            AddVampires(s);
        }

        private static bool AtBreak(int b) => Host != null && Host.Break == b;

        private static bool OpensScene(int b) =>
            AtBreak(b) && !Host.LichSceneHeard.Contains(b) && (With(Mort) || With(Neb) || With(Vash))
            && Here(Mort) && Here(Neb) && Here(Vash) && Join(Mort, Neb, Vash);

        private static ConversationSentence.OnConsequenceDelegate Heard(int b) => () => Host?.LichSceneHeard.Add(b);

        private static void Own(CampaignGameStarter s, int b, string id, Func<Agent> who, Func<bool> only = null)
        {
            Say(s, id, "start", Close, id, who, null,
                () => AtBreak(b) && Host.LichSceneHeard.Contains(b) && With(who()) && (only == null || only()), null, P + 3);
        }

        private static void AddMelee(CampaignGameStarter s)
        {
            string b = G + "_b1_";
            Say(s, "b1_neb_1", "start", b + "1", "b1_neb_1", () => Neb, () => Vash, () => OpensScene(1), null, P + 7);
            Say(s, "b1_vash_1", b + "1", b + "2", "b1_vash_1", () => Vash, () => Neb);
            Say(s, "b1_neb_2", b + "2", b + "3", "b1_neb_2", () => Neb, () => Vash);
            Say(s, "b1_vash_2", b + "3", b + "4", "b1_vash_2", () => Vash, () => Mort);
            Say(s, "b1_mort_won", b + "4", b + "won", "b1_mort_won", () => Mort, () => Vash, () => Host.YouWon(1), null, P + 1);
            Say(s, "b1_mort_lost", b + "4", b + "lost", "b1_mort_lost", () => Mort, () => Vash);
            Say(s, "b1_vash_won", b + "won", b + "won2", "b1_vash_won", () => Vash, () => Mort);
            Say(s, "b1_mort_won_2", b + "won2", b + "end", "b1_mort_won_2", () => Mort, () => Vash);
            Say(s, "b1_vash_lost", b + "lost", b + "lost2", "b1_vash_lost", () => Vash, () => Mort);
            Say(s, "b1_mort_lost_2", b + "lost2", b + "end", "b1_mort_lost_2", () => Mort, () => Vash);
            Say(s, "b1_vash_3", b + "end", Close, "b1_vash_3", () => Vash, () => Mort, null, Heard(1));
            Own(s, 1, "b1_mort_won_ind", () => Mort, () => Host.YouWon(1));
            Own(s, 1, "b1_mort_lost_ind", () => Mort, () => !Host.YouWon(1));
            Own(s, 1, "b1_neb_ind", () => Neb);
            Own(s, 1, "b1_vash_ind", () => Vash);
        }

        private static void AddArcheryBreak(CampaignGameStarter s)
        {
            string b = G + "_b2_";
            Say(s, "b2_neb_1", "start", b + "1", "b2_neb_1", () => Neb, null, () => OpensScene(2), null, P + 7);
            Say(s, "b2_mort_1", b + "1", b + "2", "b2_mort_1", () => Mort, () => Vash);
            Say(s, "b2_vash_1", b + "2", b + "3", "b2_vash_1", () => Vash, () => Mort);
            Say(s, "b2_mort_won", b + "3", b + "won", "b2_mort_won", () => Mort, () => Vash, () => Host.YouWon(2), null, P + 1);
            Say(s, "b2_mort_lost", b + "3", b + "lost", "b2_mort_lost", () => Mort, () => Vash);
            Say(s, "b2_vash_won", b + "won", b + "4", "b2_vash_won", () => Vash, () => Mort);
            Say(s, "b2_vash_lost", b + "lost", b + "4", "b2_vash_lost", () => Vash, () => Mort);
            Say(s, "b2_neb_2", b + "4", b + "5", "b2_neb_2", () => Neb, () => Mort);
            Say(s, "b2_mort_2", b + "5", b + "6", "b2_mort_2", () => Mort, () => Neb);
            Say(s, "b2_vash_2", b + "6", Close, "b2_vash_2", () => Vash, () => Mort, null, Heard(2));
            Own(s, 2, "b2_mort_ind", () => Mort);
            Own(s, 2, "b2_neb_ind", () => Neb);
            Own(s, 2, "b2_vash_ind", () => Vash);
        }

        private static void AddJoustBreak(CampaignGameStarter s)
        {
            string b = G + "_b3_";
            Say(s, "b3_neb_1", "start", b + "1", "b3_neb_1", () => Neb, null, () => OpensScene(3), null, P + 7);
            Say(s, "b3_mort_1", b + "1", b + "2", "b3_mort_1", () => Mort, () => Neb);
            Say(s, "b3_neb_2", b + "2", b + "3", "b3_neb_2", () => Neb, () => Mort);
            Say(s, "b3_vash_won", b + "3", b + "won", "b3_vash_won", () => Vash, () => Neb, () => Host.VashWon(3), null, P + 1);

            Say(s, "b3_vash_useless", b + "3", b + "struck", "b3_vash_useless", () => Vash, null, null, () => Host?.VashKillsServant());
            Say(s, "b3_vash_lost", b + "struck", b + "lost", "b3_vash_lost", () => Vash, null);
            Say(s, "b3_mort_won", b + "won", b + "won2", "b3_mort_won", () => Mort, () => Vash);
            Say(s, "b3_vash_won_2", b + "won2", Close, "b3_vash_won_2", () => Vash, () => Mort, null, Heard(3));
            Say(s, "b3_mort_lost", b + "lost", b + "lost2", "b3_mort_lost", () => Mort, () => Vash);
            Say(s, "b3_vash_lost_2", b + "lost2", b + "lost3", "b3_vash_lost_2", () => Vash, () => Mort);
            Say(s, "b3_vash_words", b + "lost3", Close, "b3_vash_words", () => Vash, null, null, Heard(3));
            Own(s, 3, "b3_mort_ind", () => Mort);
            Own(s, 3, "b3_neb_ind", () => Neb);
            Own(s, 3, "b3_vash_ind", () => Vash);
        }

        private static void AddDuelBreak(CampaignGameStarter s)
        {

            string w = G + "_b4_wait_";
            Say(s, "b4_wait_1", "start", w + "ask", "b4_wait_1", () => Mort, null,
                () => AtBreak(4) && Host.MortWaitPending && With(Mort), null, P + 8);

            Say(s, "b4v_mort_lost", "start", w + "open", "b4v_mort_lost", () => Mort, null,
                () => MortWaits() && Host.VashDueled && Host.VashWon(4), null, P + 9);
            Say(s, "b4v_mort_won", "start", w + "open", "b4v_mort_won", () => Mort, null,
                () => MortWaits() && Host.VashDueled && !Host.VashWon(4) && Host.YouWon(4), null, P + 9);
            Say(s, "b4v_mort_outlast", "start", w + "open", "b4v_mort_outlast", () => Mort, null,
                () => MortWaits() && Host.VashDueled && !Host.VashWon(4) && !Host.YouWon(4) && Host.YouOutlastedVash, null, P + 9);
            Say(s, "b4v_wait_1", w + "open", w + "ask", "b4_wait_1", () => Mort, null);
            s.AddPlayerLine(G + "_b4_p_yes", w + "ask", w + "yes", SotorText.Get(T + "b4_p_yes"), null, null, 101);
            s.AddPlayerLine(G + "_b4_p_no", w + "ask", w + "no", SotorText.Get(T + "b4_p_no"), null, null, 100);
            Say(s, "b4_wait_yes", w + "yes", w + "listen", "b4_wait_yes", () => Mort, null);
            Say(s, "b4_wait_no", w + "no", w + "listen", "b4_wait_no", () => Mort, null);
            Say(s, "b4_wait_2", w + "listen", w + "juice", "b4_wait_2", () => Mort, null);

            Say(s, "b4_wait_juice", w + "juice", Close, "b4_wait_juice", () => Mort, null, null, () =>
            {
                SotorGravemootJuice.Gift("Mordecai, before the final", SotorMentorDialogs.LichId);
                if (Host == null) return;
                Host.MortWaitPending = false;
                Host.MortWaited = true;
                Host.MortSitsDown();
            });

            string b = G + "_b4_";
            Say(s, "b4_vash_lost", "start", b + "1", "b4_vash_lost", () => Vash, null,
                () => OpensScene(4) && !Host.MortWaitPending && !Host.VashWon(4), null, P + 7);
            Say(s, "b4_vash_1_open", "start", b + "2", "b4_vash_1", () => Vash, () => Mort,
                () => OpensScene(4) && !Host.MortWaitPending, null, P + 6);
            Say(s, "b4_vash_1", b + "1", b + "2", "b4_vash_1", () => Vash, () => Mort);
            Say(s, "b4_mort_1", b + "2", b + "3", "b4_mort_1", () => Mort, () => Vash);

            Say(s, "b4_neb_1", b + "3", b + "4", "b4_neb_1", () => Neb, () => Mort);
            Say(s, "b4_mort_2", b + "4", b + "5", "b4_mort_2", () => Mort, () => Neb);
            Say(s, "b4_neb_2", b + "5", b + "6", "b4_neb_2", () => Neb, () => Vash);
            Say(s, "b4_vash_2", b + "6", Close, "b4_vash_2", () => Vash, () => Mort, null, Heard(4));

            Own(s, 4, "b4_mort_ind", () => Mort, () => Host.MortWaited);
            Own(s, 4, "b4_neb_ind", () => Neb);
            Own(s, 4, "b4_vash_ind", () => Vash);

            Say(s, "b4v_vash_gloat", "start", b + "g1", "b4v_vash_gloat", () => Vash, () => Neb,
                () => OpensScene(4) && !Host.MortWaitPending && Host.VashDueled && Host.VashWon(4), null, P + 8);
            Say(s, "b4v_neb_sporting", b + "g1", b + "g2", "b4v_neb_sporting", () => Neb, () => Vash);
            Say(s, "b4v_vash_sporting", b + "g2", b + "1", "b4v_vash_sporting", () => Vash, () => Neb);
            Say(s, "b4v_neb_1", "start", b + "v1", "b4v_neb_1", () => Neb, () => Mort, () => WithoutVash(), null, P + 8);
            Say(s, "b4v_mort_1", b + "v1", b + "v2", "b4v_mort_1", () => Mort, () => Neb);
            Say(s, "b4v_neb_2", b + "v2", b + "v3", "b4v_neb_2", () => Neb, () => Mort);
            Say(s, "b4v_mort_2", b + "v3", b + "v4", "b4_mort_2", () => Mort, () => Neb);
            Say(s, "b4v_neb_3", b + "v4", Close, "b4v_neb_3", () => Neb, () => Mort, null, Heard(4));

            Say(s, "b4v_neb_rocks_after", "start", Close, "b4v_neb_rocks_after", () => Neb, null,
                () => OwnAt4(Neb) && Host.RocksOffered, null, P + 4);

            string r = G + "_b4v_rocks_";
            Say(s, "b4v_neb_ind_won_rocks", "start", r + "1", "b4v_neb_ind_won", () => Neb, null,
                () => VashDown() && Host.YouWon(4) && !Host.RocksOffered, null, P + 5);
            Say(s, "b4v_neb_ind_stretcher_rocks", "start", r + "1", "b4v_neb_ind_stretcher", () => Neb, null,
                () => VashDown() && !Host.YouWon(4) && !Host.RocksOffered, null, P + 5);
            Say(s, "b4v_neb_ind_elders_rocks", "start", r + "1", "b4v_neb_ind_elders", () => Neb, null,
                () => OwnAt4(Neb) && Host.VashDueled && Host.VashWon(4) && !Host.RocksOffered, null, P + 5);
            Say(s, "b4_neb_ind_rocks", "start", r + "1", "b4_neb_ind", () => Neb, null,
                () => OwnAt4(Neb) && !Host.VashDueled && !Host.RocksOffered, null, P + 5);
            Say(s, "b4v_neb_rocks_1", r + "1", r + "2", "b4v_neb_rocks_1", () => Neb, null);
            Say(s, "b4v_neb_rocks_2", r + "2", r + "ask", "b4v_neb_rocks_2", () => Neb, null);
            s.AddPlayerLine(G + "_b4v_p_rocks_yes", r + "ask", r + "yes", SotorText.Get(T + "b4v_p_rocks_yes"), null, () => Rocks(true), 101);
            s.AddPlayerLine(G + "_b4v_p_rocks_no", r + "ask", r + "no", SotorText.Get(T + "b4v_p_rocks_no"), null, () => Rocks(false), 100);
            Say(s, "b4v_neb_rocks_yes", r + "yes", Close, "b4v_neb_rocks_yes", () => Neb, null);
            Say(s, "b4v_neb_rocks_no", r + "no", Close, "b4v_neb_rocks_no", () => Neb, null);

            Say(s, "b4v_vash_ind_taunt", "start", G + "_b4v_vash_bred", "b4v_vash_ind_taunt", () => Vash, null,
                () => OwnAt4(Vash) && Host.VashDueled && Host.VashWon(4) && !Host.VashTaunted, () => Host.VashTaunted = true, P + 4);
            Say(s, "b4v_vash_bred", G + "_b4v_vash_bred", Close, "b4_vash_ind", () => Vash, null);
        }

        private static bool MortWaits() => AtBreak(4) && Host.MortWaitPending && With(Mort);

        private static bool OwnAt4(Agent who) => AtBreak(4) && Host.LichSceneHeard.Contains(4) && With(who);

        private static bool VashDown() => OwnAt4(Neb) && Host.VashDueled && !Host.VashWon(4);

        private static void Rocks(bool taken)
        {
            if (Host == null) return;
            Host.RocksOffered = true;

            SotorMythicPathBehavior.Current?.SetFlag(SotorMythicPathBehavior.KGmRocksOffered, true);
            Host.RocksWith = taken ? FinalRound.Rocks.You : FinalRound.Rocks.Neb;
            SotorLog.Info(taken ? "Gravemoot tournament: you took Nebby's magic rocks for the final." : "Gravemoot tournament: you turned down Nebby's magic rocks; his three carry them in the final.");
        }

        private static bool WithoutVash() =>
            AtBreak(4) && !Host.LichSceneHeard.Contains(4) && !Host.MortWaitPending && Host.VashDueled && !Host.VashWon(4)
            && (With(Mort) || With(Neb)) && Here(Mort) && Here(Neb) && Join(Mort, Neb);

        private static void AddVampires(CampaignGameStarter s)
        {
            string tr = G + "_b1_translate";

            Say(s, "b1_wraith_tr", "start", tr, "b1_wraith", () => Wraith, null,
                () => AtBreak(1) && With(Wraith) && Here(Count) && Join(Count), null, P + 4);
            Say(s, "b1_count_tr_won", tr, Close, "b1_count_tr_won", () => Count, null, () => Host.WraithWon(1), null, P + 1);
            Say(s, "b1_count_tr", tr, Close, "b1_count_tr", () => Count, null);

            Say(s, "b_wraith", "start", Close, "b1_wraith", () => Wraith, null, () => Host != null && Host.Break > 0 && With(Wraith), null, P + 3);

            string e = G + "_b1_elder_";
            Say(s, "b1_elder_1", "start", e + "2", "b1_elder_1", () => Elder, null, () => AtBreak(1) && With(Elder) && !Host.ElderRanted, null, P + 3);
            Say(s, "b1_elder_2", e + "2", e + "3", "b1_elder_2", () => Elder, null);
            Say(s, "b1_elder_3", e + "3", e + "4", "b1_elder_3", () => Elder, null);

            Say(s, "b1_elder_4", e + "4", Close, "b1_elder_4", () => Elder, null, null, () =>
            {
                if (Host == null) return;
                Host.ElderRanted = true;
                Host.ElderSitsDown();
            });

            Say(s, "b1_elder_after", "start", Close, "b1_elder_after", () => Elder, null, () => AtBreak(1) && With(Elder) && Host.ElderRanted, null, P + 3);
            Say(s, "b1_count", "start", Close, "b1_count", () => Count, null, () => AtBreak(1) && With(Count), null, P + 3);

            Say(s, "b2_elder", "start", Close, "b2_elder", () => Elder, null, () => AtBreak(2) && With(Elder), null, P + 3);
            Say(s, "b2_count", "start", Close, "b2_count", () => Count, null, () => AtBreak(2) && With(Count), null, P + 3);
            Say(s, "b3_count", "start", Close, "b3_count", () => Count, null, () => AtBreak(3) && With(Count), null, P + 3);

            Say(s, "b3_elder_won", "start", Close, "b3_elder_won", () => Elder, null,
                () => AtBreak(3) && With(Elder) && Host.ElderWonJoust, null, P + 4);
            Say(s, "b3_elder_lost", "start", Close, "b3_elder_lost", () => Elder, null,
                () => AtBreak(3) && With(Elder) && Host.ElderRode && !Host.ElderWonJoust && !Host.YouWon(3), null, P + 4);
            Say(s, "b3_elder", "start", Close, "b3_elder", () => Elder, null, () => AtBreak(3) && With(Elder), null, P + 3);
            Say(s, "b4_elder", "start", Close, "b4_elder", () => Elder, null, () => AtBreak(4) && With(Elder), null, P + 3);
            Say(s, "b4_count", "start", Close, "b4_count", () => Count, null, () => AtBreak(4) && With(Count), null, P + 3);
        }

        private static void AddArrival(CampaignGameStarter s)
        {

            Say(s, "arrive_1", "start", G + "_arrive_2", "arrive_1", () => Master, () => Neb,
                () => (With(Master) || With(Neb) || With(Mort)) && Host.InBox && Host.ArrivalPending && Here(Master) && Here(Neb) && Here(Mort)
                      && Join(Master, Neb, Mort), null, P + 6);
            Say(s, "arrive_2", G + "_arrive_2", G + "_arrive_3", "arrive_2", () => Neb, () => Master);
            Say(s, "arrive_3", G + "_arrive_3", G + "_arrive_3b", "arrive_3", () => Master, () => Neb);

            Say(s, "arrive_3b", G + "_arrive_3b", G + "_arrive_3c", "arrive_3b", () => Master, () => Mort);
            Say(s, "arrive_3c", G + "_arrive_3c", G + "_arrive_4", "arrive_3c", () => Neb, () => Master);
            Say(s, "arrive_4", G + "_arrive_4", G + "_arrive_5", "arrive_4", () => Mort, () => Neb);
            Say(s, "arrive_5", G + "_arrive_5", Close, "arrive_5", () => Neb, () => Mort, null, () => Host?.ArrivalHeard());

            Say(s, "b0_neb", "start", Close, "b0_neb", () => Neb, null, () => BeforeRoundOne() && With(Neb), null, P + 3);
            Say(s, "b0_mort", "start", Close, "b0_mort", () => Mort, null, () => BeforeRoundOne() && With(Mort), null, P + 3);

            Say(s, "b0_vash", "start", Close, "b0_vash", () => Vash, null, () => InBoxBeforeRoundOne() && With(Vash), null, P + 3);

            Say(s, "b0_elder", "start", Close, "b0_elder", () => Elder, null, () => InBoxBeforeRoundOne() && With(Elder), null, P + 3);
            Say(s, "b0_count", "start", Close, "b0_count", () => Count, null, () => InBoxBeforeRoundOne() && With(Count), null, P + 3);
            Say(s, "b0_wraith", "start", Close, "b1_wraith", () => Wraith, null, () => InBoxBeforeRoundOne() && With(Wraith), null, P + 3);
        }

        private static bool BeforeRoundOne() => InBoxBeforeRoundOne() && !Host.ArrivalPending;

        private static bool InBoxBeforeRoundOne() => Host != null && Host.InBox && Host.Next == 1;

        private static void AddAnnouncements(CampaignGameStarter s)
        {
            string ask = G + "_ask";
            Announce(s, 1, ask, "ann1_1", "ann1_2", "ann1_3");
            Announce(s, 2, ask, "ann2_1", "ann2_2");

            Announce(s, 3, ask, "ann3_1", "ann3_2", "ann3_guest");

            Announce(s, 4, ask, "ann4_1");

            string a2 = G + "_ann5_2", c = G + "_ann5_count", k = G + "_ann5_mort", rules = G + "_ann5_rules";
            Say(s, "ann5_1", "start", a2, "ann5_1", () => Master, null, () => Opens(5) && Join(Count, Mort), () => Host.Announced.Add(5), P + 5);
            Say(s, "ann5_2", a2, c, "ann5_2", () => Master, null);
            Say(s, "ann5_count_mort", c, k, "ann5_count", () => Count, () => Master, () => Here(Count) && Here(Mort), null, P + 2);
            Say(s, "ann5_mort", k, rules, "ann5_mort", () => Mort, () => Count);
            Say(s, "ann5_count", c, rules, "ann5_count", () => Count, () => Master, () => Here(Count), null, P + 1);
            Say(s, "ann5_rules_c", c, ask, "ann5_3", () => Master, null, null, null, P);
            Say(s, "ann5_rules", rules, ask, "ann5_3", () => Master, null);
        }

        private static void Announce(CampaignGameStarter s, int n, string ask, params string[] lines)
        {
            for (int i = 0; i < lines.Length; i++)
            {
                string input = i == 0 ? "start" : G + "_" + lines[i - 1];
                string output = i == lines.Length - 1 ? ask : G + "_" + lines[i];
                if (i == 0) Say(s, lines[i], input, output, lines[i], () => Master, null, () => Opens(n), () => Host.Announced.Add(n), P + 5);
                else Say(s, lines[i], input, output, lines[i], () => Master, null);
            }
        }

        private static bool Opens(int n) =>
            With(Master) && Host.InBox && !Host.ArrivalPending && Host.Next == n && !Host.Announced.Contains(n) && !Host.SaidNotYet;

        private static void AddReady(CampaignGameStarter s)
        {
            string ask = G + "_ask", ready = G + "_ready", notYet = G + "_not_yet";
            Say(s, "ready", ask, ready, "ready", () => Master, null);

            Say(s, "ready_again", "start", ready, "ready", () => Master, null,
                () => With(Master) && Host.InBox && !Host.ArrivalPending && Host.Announced.Contains(Host.Next) && !Host.SaidNotYet, null, P + 4);
            s.AddPlayerLine(G + "_p_yes", ready, Close, SotorText.Get(T + "p_yes"), () => Host?.Next != 3, () => Host?.RequestStart(), 101);
            s.AddPlayerLine(G + "_p_yes_joust", ready, G + "_lance_q", SotorText.Get(T + "p_yes"), () => Host?.Next == 3, null, 101);
            s.AddPlayerLine(G + "_p_not_yet", ready, notYet, SotorText.Get(T + "p_not_yet"), null, null, 100);
            AddJoustKit(s);
            Say(s, "quickly", notYet, Close, "quickly", () => Master, null, null, () => { if (Host != null) Host.SaidNotYet = true; });

            Say(s, "hurry", "start", ready, "hurry", () => Master, null,
                () => With(Master) && Host.InBox && Host.SaidNotYet, null, P + 4);
        }

        private static void AddJoustKit(CampaignGameStarter s)
        {
            string lanceQ = G + "_lance_q";
            string horse = G + "_horse", horseQ = G + "_horse_q", horseYes = G + "_horse_yes", horseNo = G + "_horse_no";
            Say(s, "lance_rules", lanceQ, horse, "lance_rules", () => Master, null);

            Say(s, "horse_own", horse, Close, "joust_go", () => Master, null, () => !NoHorseOfYourOwn, () => Host?.RequestStart(), P + 1);
            Say(s, "horse_q", horse, horseQ, "horse_q", () => Master, null, () => NoHorseOfYourOwn, null, P);
            s.AddPlayerLine(G + "_p_horse_yes", horseQ, horseYes, SotorText.Get(T + "p_need_yes"), null, () => { if (Host != null) Host.JoustHorse = true; }, 101);
            s.AddPlayerLine(G + "_p_horse_no", horseQ, horseNo, SotorText.Get(T + "p_need_no"), null, () => { if (Host != null) Host.JoustHorse = false; }, 100);
            Say(s, "horse_take", horseYes, Close, "horse_take", () => Master, null, null, () => Host?.RequestStart());
            Say(s, "horse_funeral", horseNo, Close, "funeral", () => Master, null, null, () => Host?.RequestStart());
        }

        private static bool NoHorseOfYourOwn => Hero.MainHero?.BattleEquipment?[EquipmentIndex.Horse].IsEmpty ?? true;

        private static IAgent Opened => Campaign.Current?.ConversationManager?.ConversationAgents?.FirstOrDefault();

        private static bool With(Agent who)
        {
            if (Host == null || who == null || (object)Opened != who) return false;
            try
            {
                if (CharacterObject.PlayerCharacter != null) Helpers.StringHelpers.SetCharacterProperties("PLAYER", CharacterObject.PlayerCharacter);
            }
            catch
            {

            }
            return true;
        }

        private static bool Here(Agent agent) => agent != null && agent.IsActive();

        private static bool Is(IAgent a, Agent who) => who != null && (object)a == who;

        private static bool IsPlayer(IAgent a) => a?.Character != null && a.Character == CharacterObject.PlayerCharacter;

        private static bool Join(params Agent[] others)
        {
            var cm = Campaign.Current?.ConversationManager;
            if (cm == null) return true;
            try
            {
                var add = others.Where(a => Here(a) && !cm.ConversationAgents.Any(c => (object)c == a)).Cast<IAgent>().ToArray();
                if (add.Length > 0) cm.AddConversationAgents(add, true);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot tournament: an agent could not join the talk ({ex.GetType().Name}): {ex.Message}");
            }
            return true;
        }

        private static void Say(CampaignGameStarter s, string id, string input, string output, string text, Func<Agent> speaker, Func<Agent> listener,
            ConversationSentence.OnConditionDelegate condition = null, ConversationSentence.OnConsequenceDelegate consequence = null, int priority = P)
        {
            var line = s.AddDialogLine(G + "_" + id, input, output, SotorText.Get(T + text), condition, consequence, priority);
            if (line == null || speaker == null) return;
            line.IsSpeaker = a => Is(a, speaker());
            line.IsListener = a => listener == null ? IsPlayer(a) : Is(a, listener());
        }
    }
}
