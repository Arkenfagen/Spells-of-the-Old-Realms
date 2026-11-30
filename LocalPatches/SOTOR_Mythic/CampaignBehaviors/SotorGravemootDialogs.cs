using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Conversation;
using TaleWorlds.Core;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;
using M = SOTOR.AbilitySystem.Missions.SotorGravemootMarket;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorGravemootDialogs
    {
        private const string G = "sotor_gm";
        private const string T = "sotor_gm_";
        private const int P = 600;
        private const string Close = "close_window";

        private const string NeverMind = "sotor_myth_lich_p_teach_back", MortWhatElse = "sotor_myth_lich_q6_what_else", NebWhereWere = "sotor_myth_vis_back";

        private const float TranslatorRange = 8f;

        private static readonly HashSet<string> _asked = new HashSet<string>();

        private static int _translation;

        public static void Add(CampaignGameStarter s)
        {
            AddMordecai(s);
            AddMordecaiAndVash(s);
            AddElderAndCount(s);
            AddWraith(s);
            AddJuice(s);
            AddNebby(s);
            AddVash(s);
            AddChampion(s);
            AddMaster(s);
            AddResult(s);
            AddWandering(s);
            AddServantLich(s);
        }

        private static void AddMordecai(CampaignGameStarter s)
        {
            string carnival = G + "_mort_carnival", hub = G + "_mort_hub";
            Say(s, "arrive", "start", carnival, "arrive", null, null, () => With(M.Mort) && !M.Entered, () => _asked.Clear(), P + 2);
            s.AddPlayerLine(G + "_q_carnival", carnival, G + "_a_carnival", SotorText.Get(T + "p_carnival"), null, null, 100);
            Say(s, "a_carnival", G + "_a_carnival", G + "_tourney", "carnival", null, null);
            Say(s, "tourney", G + "_tourney", hub, "tourney", null, null);
            Ask(s, hub, "political", "p_political", "political", hub, 102);
            Ask(s, hub, "his_gain", "p_his_gain", "his_gain", hub, 101);
            s.AddPlayerLine(G + "_q_enter", hub, Close, SotorText.Get(T + "p_enter"), null, () =>
            {
                if (!M.Entered) SotorLog.Info("Gravemoot market: \"I will enter.\" The market is open.");
                M.Entered = true;
            }, 100);

            string back = G + "_mort_back", about = G + "_mort_about", who = G + "_mort_who_more", after = G + "_mort_after_more";
            Tree(back, null);
            Tree(about, back, "mort_who", "mort_why");
            Tree(who, about, "mort_humans", "mort_watch");
            Tree(after, back, "mort_wager");
            Say(s, "ret_mort", "start", back, "ret_mort", null, null, () => With(M.Mort) && M.Entered, () => _asked.Clear(), P + 1);

            s.AddPlayerLine(G + "_q_mort_about", back, G + "_a_mort_about", SotorText.Get(T + "p_about"), () => M.Mingled, null, 105);
            Say(s, "a_mort_about", G + "_a_mort_about", about, "mort_about", null, null);
            s.AddPlayerLine(G + "_q_mort_vash", back, G + "_a_mort_vash", SotorText.Get(T + "p_mort_vash"),
                () => M.VashWantsMort && !M.MortSent, () =>
                {
                    M.MortSent = true;
                    SotorLog.Info("Gravemoot market: Mordecai is sent to Vash.");
                }, 104);
            Say(s, "a_mort_vash", G + "_a_mort_vash", Close, "mort_vash", null, null);
            Question(s, back, "mort_after", "p_mort_after", 103, after, new[] { "mort_after" }, only: () => M.MortAndVashHeard);
            Question(s, after, "mort_wager", "p_mort_wager", 110, after, new[] { "mort_wager" });
            Back(s, after, MortWhatElse, null);
            s.AddPlayerLine(G + "_q_ret_mort_bye", back, G + "_a_ret_mort_bye", SotorText.Get(T + "p_ret_mort_bye"), null, null, 100);
            Say(s, "a_ret_mort_bye", G + "_a_ret_mort_bye", Close, "ret_mort_bye", null, null);

            Question(s, about, "mort_who", "p_mort_who", 110, who, new[] { "mort_who" });
            Question(s, about, "mort_why", "p_mort_why", 109, about, new[] { "mort_why" });
            Back(s, about, MortWhatElse, null);
            Question(s, who, "mort_humans", "p_mort_humans", 110, who, new[] { "mort_humans" });
            Question(s, who, "mort_watch", "p_mort_watch", 109, who, new[] { "mort_watch", "mort_watch_2" });
            Back(s, who, MortWhatElse, null);
        }

        private static void AddMordecaiAndVash(CampaignGameStarter s)
        {
            Func<Agent> vash = () => M.Vash, mort = () => M.Mort;
            Say(s, "mv_1", "start", G + "_mv_2", "mv_1", vash, mort,
                () => M.MortAtVash && !M.MortAndVashHeard && (With(M.Vash) || With(M.Mort)) && Here(M.Vash) && Here(M.Mort) && Join(M.Vash, M.Mort),
                () =>
                {
                    M.MortAndVashHeard = true;

                    SotorMythicPathBehavior.Current?.SetFlag(SotorMythicPathBehavior.KGmHeardMortVash, true);
                    SotorLog.Info("Gravemoot market: Mordecai and Vash's talk is heard.");
                }, P + 4);
            for (int i = 2; i <= 9; i++)
            {
                bool hers = i % 2 == 1;
                Say(s, "mv_" + i, G + "_mv_" + i, i == 9 ? Close : G + "_mv_" + (i + 1), "mv_" + i, hers ? vash : mort, hers ? mort : vash);
            }
        }

        private static void AddElderAndCount(CampaignGameStarter s)
        {

            Say(s, "heard_1", "start", G + "_heard_2", "overheard_1", () => M.Count, () => M.Elder,
                () => !M.Overheard && (With(M.Count) || With(M.Elder)) && Here(M.Count) && Here(M.Elder) && Join(M.Count, M.Elder),
                () => M.Overheard = true, P + 3);
            Say(s, "heard_2", G + "_heard_2", G + "_heard_3", "overheard_2", () => M.Elder, () => M.Count);

            Say(s, "heard_3", G + "_heard_3", G + "_heard_4", "overheard_3", () => M.Count, null);

            Say(s, "heard_4", G + "_heard_4", Close, "overheard_4", () => M.Elder, () => M.Count);

            string scent = G + "_elder_scent", lich = G + "_elder_lich", round = G + "_elder_round";
            Say(s, "elder_1", "start", scent, "elder_1", null, null, () => With(M.Elder) && !M.ElderMet && (M.Overheard || !Here(M.Count)),
                () => M.ElderMet = true, P);
            Say(s, "elder_scent", scent, lich, "elder_scent", null, null, ElderSlain, null, P + 1);
            Say(s, "elder_2", scent, round, "elder_2", null, null);
            Say(s, "elder_2b", lich, round, "elder_2", null, null);
            Say(s, "elder_3", round, Close, "elder_3", null, null);
            Say(s, "ret_elder", "start", Close, "ret_elder", null, null, () => With(M.Elder) && M.ElderMet, null, P + 1);

            Say(s, "count_1_half", "start", G + "_count_four", "count_1", () => M.Count, null,
                () => With(M.Count) && M.CountTalks == 0 && M.Overheard && Here(M.ServantLich) && ElderByCount() && Join(M.Elder),
                () => M.CountTalks = 1, P + 1);
            Say(s, "elder_four", G + "_count_four", G + "_count_half", "elder_four", () => M.Elder, () => M.Count);
            Say(s, "count_half", G + "_count_half", G + "_count_point", "count_half", () => M.Count, () => M.Elder);
            Say(s, "elder_half", G + "_count_point", G + "_count_2_half", "elder_half", () => M.Elder, () => M.Count);
            Say(s, "count_2_half", G + "_count_2_half", Close, "count_2", () => M.Count, null);
            Say(s, "count_1", "start", G + "_count_2", "count_1", null, null, () => With(M.Count) && M.CountTalks == 0 && (M.Overheard || !Here(M.Elder)),
                () => M.CountTalks = 1, P);
            Say(s, "count_2", G + "_count_2", Close, "count_2", null, null);
            for (int n = 2; n <= 20; n++)
            {
                int visit = n;
                Say(s, "count_visit_" + n, "start", Close, "count_visit_" + n, null, null, () => With(M.Count) && M.CountTalks == visit - 1,
                    () =>
                    {
                        M.CountTalks = visit;
                        if (visit == 20) SotorGravemootJuice.Gift("the Count, at his twentieth count", AbilitySystem.Missions.SotorGravemootPreview.CountId);
                    }, P + 1);
            }
            Say(s, "count_zero", "start", Close, "count_zero", null, null, () => With(M.Count) && M.CountTalks >= 20, () => M.CountTalks++, P + 1);
        }

        private static void AddWraith(CampaignGameStarter s)
        {
            string said = G + "_wraith_said", offer = G + "_wraith_offer", glad = G + "_wraith_glad", thanks = G + "_wraith_thanks";
            Func<Agent> wraith = () => M.Wraith, count = () => M.Count;
            Say(s, "wraith_tr", "start", said, "wraith", wraith, null, () => With(M.Wraith) && Translator() && Join(M.Count) && RollTranslation(), null, P + 2);
            Say(s, "wraith_offer", "start", offer, "wraith", wraith, null, () => With(M.Wraith) && SotorGravemootJuice.Carrying(), null, P + 1);
            Say(s, "wraith", "start", Close, "wraith", wraith, null, () => With(M.Wraith), null, P);
            for (int k = 0; k < 3; k++)
            {
                int which = k;
                Say(s, "count_tr_" + (k + 1) + "_offer", said, offer, "count_tr_" + (k + 1), count, null,
                    () => _translation == which && SotorGravemootJuice.Carrying(), null, P + 1);
                Say(s, "count_tr_" + (k + 1), said, Close, "count_tr_" + (k + 1), count, null, () => _translation == which, null, P);
            }

            Func<IAgent, bool> lastSpeaker = a => Is(a, Translator() ? M.Count : M.Wraith);
            var give = s.AddPlayerLine(G + "_q_wraith_juice", offer, glad, SotorText.Get(T + "p_wraith_juice"), null, () => SotorGravemootJuice.HandOver("the Wraith", AbilitySystem.Missions.SotorGravemootPreview.WraithId), 101);
            var bye = s.AddPlayerLine(G + "_q_wraith_bye", offer, Close, SotorText.Get(T + "p_ret_neb_bye"), null, null, 100);
            if (give != null) give.IsListener = a => lastSpeaker(a);
            if (bye != null) bye.IsListener = a => lastSpeaker(a);
            Say(s, "wraith_glad_tr", glad, thanks, "wraith_glad", wraith, null, () => Translator() && Join(M.Count), null, P + 1);
            Say(s, "wraith_glad", glad, Close, "wraith_glad", wraith, null);
            Say(s, "count_tr_juice", thanks, Close, "count_tr_juice", count, null);
        }

        private static bool Translator() => Here(M.Count) && Here(M.Wraith) && M.Count.Position.Distance(M.Wraith.Position) < TranslatorRange;

        private static bool ElderByCount() => Here(M.Count) && Here(M.Elder) && M.Count.Position.Distance(M.Elder.Position) < TranslatorRange;

        private static bool RollTranslation()
        {
            _translation = MBRandom.RandomInt(3);
            return true;
        }

        private static void AddJuice(CampaignGameStarter s)
        {
            string hub = G + "_juice_hub";
            Say(s, "juice_ask", "start", hub, "juice_ask", null, null, () => With(M.Vendor), null, P);
            s.AddPlayerLine(G + "_q_juice_what", hub, G + "_a_juice_what", SotorText.Get(T + "p_juice_what"), null, null, 102);
            Say(s, "a_juice_what", G + "_a_juice_what", hub, "juice", null, null);

            s.AddPlayerLine(G + "_q_juice_buy", hub, G + "_a_juice_buy", SotorText.Get(T + "p_juice_buy"), null, SotorGravemootJuice.Buy, 101,
                SotorGravemootJuice.CanBuy);

            Say(s, "a_juice_buy_none", G + "_a_juice_buy", hub, "juice_none", null, null, () => SotorGravemootJuice.LastTryEmpty, null, P + 1);
            Say(s, "a_juice_buy", G + "_a_juice_buy", hub, "juice", null, null);
            s.AddPlayerLine(G + "_q_juice_no", hub, G + "_a_juice_no", SotorText.Get(T + "p_juice_no"), null, null, 100);
            Say(s, "a_juice_no", G + "_a_juice_no", Close, "juice", null, null);
        }

        private static readonly string[] NebbyQuestions = { "neb_three", "neb_reigning" };

        private static void AddNebby(CampaignGameStarter s)
        {

            string hub = G + "_neb_hub";
            Say(s, "neb_1_sham", "start", G + "_neb_sham", "neb_1", null, null, () => With(M.Neb) && !M.NebMet && ShamshirToSay(), FirstNebby, P + 1);
            Say(s, "neb_1", "start", hub, "neb_1", null, null, () => With(M.Neb) && !M.NebMet, FirstNebby, P);
            Say(s, "neb_sham", G + "_neb_sham", G + "_neb_sham_2", "neb_shamshir", null, null, null, () => M.NebShamshirSaid = true);
            Say(s, "neb_sham_2", G + "_neb_sham_2", hub, "neb_shamshir_2", null, null);

            string back = G + "_neb_back", about = G + "_neb_about";
            AskUntilAllAsked(s, hub, "neb_three", "p_neb_three", "neb_three", 101, NebbyQuestions, back);
            AskUntilAllAsked(s, hub, "neb_reigning", "p_neb_reigning", "neb_reigning", 100, NebbyQuestions, back);

            Say(s, "ret_neb_sham", "start", G + "_ret_neb_sham", "ret_neb", null, null, () => With(M.Neb) && M.NebMet && ShamshirToSay(), () => _asked.Clear(), P + 2);
            Say(s, "ret_neb", "start", back, "ret_neb", null, null, () => With(M.Neb) && M.NebMet, () => _asked.Clear(), P + 1);
            Say(s, "ret_neb_sham_1", G + "_ret_neb_sham", G + "_ret_neb_sham_2", "neb_shamshir", null, null, null, () => M.NebShamshirSaid = true);
            Say(s, "ret_neb_sham_2", G + "_ret_neb_sham_2", back, "neb_shamshir_2", null, null);
            s.AddPlayerLine(G + "_q_neb_about", back, G + "_a_neb_about", SotorText.Get(T + "p_about"), null, null, 101);
            Say(s, "a_neb_about", G + "_a_neb_about", about, "neb_about", null, null);
            s.AddPlayerLine(G + "_q_ret_neb_bye", back, G + "_a_ret_neb_bye", SotorText.Get(T + "p_ret_neb_bye"), null, null, 100);
            Say(s, "a_ret_neb_bye", G + "_a_ret_neb_bye", Close, "ret_neb_bye", null, null);

            string what = G + "_neb_what_more", won = G + "_neb_won_more";
            Tree(about, back, "neb_what", "neb_won");
            Tree(what, about, "neb_juice");
            Tree(won, about, "neb_prize");
            Question(s, about, "neb_what", "p_neb_what", 110, what, new[] { "neb_what" });
            Question(s, about, "neb_won", "p_neb_won", 109, won, new[] { "neb_won" });
            Back(s, about, NebWhereWere, null);
            Question(s, what, "neb_juice", "p_neb_juice", 110, what, new[] { "neb_juice" });
            Back(s, what, NebWhereWere, null);
            Question(s, won, "neb_prize", "p_neb_prize", 110, won, new[] { "neb_prize" });
            Back(s, won, NebWhereWere, null);
        }

        private static void FirstNebby()
        {
            M.NebMet = true;
            _asked.Clear();
        }

        private static bool ShamshirToSay() => !M.NebShamshirSaid && CarryingShamshir();

        private static bool CarryingShamshir()
        {
            var shamshir = TaleWorlds.ObjectSystem.MBObjectManager.Instance.GetObject<ItemObject>(SotorMythicTransform.ShamshirId);
            Hero me = Hero.MainHero;
            if (shamshir == null || me == null) return false;
            if (TaleWorlds.CampaignSystem.Party.MobileParty.MainParty?.ItemRoster?.GetItemNumber(shamshir) > 0) return true;
            foreach (Equipment set in new[] { me.BattleEquipment, me.CivilianEquipment })
            {
                if (set == null) continue;
                for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot < EquipmentIndex.NumAllWeaponSlots; slot++)
                    if (set[slot].Item == shamshir) return true;
            }
            return false;
        }

        private static void AddVash(CampaignGameStarter s)
        {
            string chorus = G + "_vash_chorus", stench = G + "_vash_stench", hub = G + "_vash_hub", love = G + "_vash_love";
            Func<Agent> vash = () => M.Vash, servant = () => M.Servant;

            Say(s, "ret_vash_done", "start", Close, "ret_vash_done", vash, null, () => With(M.Vash) && M.MortAndVashHeard, null, P + 2);
            Say(s, "ret_vash", "start", Close, "ret_vash", vash, null, () => With(M.Vash) && M.VashWantsMort, null, P + 1);
            Say(s, "vash_1", "start", chorus, "vash_1", vash, null, () => With(M.Vash) && Join(M.Servant), () =>
            {
                M.VashMet = true;
                _asked.Clear();
            }, P);

            Say(s, "servants_1", chorus, stench, "servants_1", servant, vash, () => Here(M.Servant), null, P + 1);
            Say(s, "vash_2_alone", chorus, hub, "vash_2", vash, null);
            Say(s, "vash_2", stench, hub, "vash_2", vash, null);

            string whoMore = G + "_vash_who_more", servantsMore = G + "_vash_servants_more";
            Tree(hub, null);
            Tree(whoMore, hub, "vash_veil");
            Tree(servantsMore, hub, "vash_champ", "vash_free");

            ToHer(QuestionOption(s, hub, "vash_who", "p_vash_who", 110));
            Say(s, "a_vash_who", G + "_a_vash_who", G + "_a_vash_who_2", "vash_who", vash, null);
            Say(s, "a_vash_who_2_chorus", G + "_a_vash_who_2", G + "_vash_queen", "vash_who_2", vash, null, () => Here(M.Servant), null, P + 1);
            Land(s, "a_vash_who_2", G + "_a_vash_who_2", "vash_who_2", vash, null, whoMore);
            Land(s, "servants_queen", G + "_vash_queen", "servants_queen", servant, vash, whoMore);
            ToHer(Question(s, whoMore, "vash_veil", "p_vash_veil", 110, whoMore, new[] { "vash_veil" }, vash));
            Back(s, whoMore, "vash_back", vash, true);

            ToHer(QuestionOption(s, hub, "vash_servants", "p_vash_servants", 109));
            Say(s, "a_vash_servants_chorus", G + "_a_vash_servants", love, "vash_servants", vash, null, () => Here(M.Servant), null, P + 1);
            Land(s, "a_vash_servants", G + "_a_vash_servants", "vash_servants", vash, null, servantsMore);
            Land(s, "servants_2", love, "servants_2", servant, vash, servantsMore);
            ToHer(Question(s, servantsMore, "vash_champ", "p_vash_champ", 110, servantsMore, new[] { "vash_champ" }, vash));
            ToHer(QuestionOption(s, servantsMore, "vash_free", "p_vash_free", 109));
            Say(s, "a_vash_free_chorus", G + "_a_vash_free", G + "_vash_yes", "vash_free", vash, null, () => Here(M.Servant), null, P + 1);
            Land(s, "a_vash_free", G + "_a_vash_free", "vash_free", vash, null, servantsMore);
            Land(s, "servants_yes", G + "_vash_yes", "servants_1", servant, vash, servantsMore);
            Back(s, servantsMore, "vash_back", vash, true);

            ToHer(QuestionOption(s, hub, "vash_tribute", "p_vash_tribute", 108, SotorGravemootJuice.Carrying, () => SotorGravemootJuice.HandOver("Vash", SotorMentorHeroes.VeiledLichId)));
            Say(s, "a_vash_tribute_taste", G + "_a_vash_tribute", G + "_vash_taste", "vash_tribute", vash, null, () => Here(M.Servant), null, P + 1);
            Say(s, "a_vash_tribute", G + "_a_vash_tribute", hub, "vash_tribute", vash, null);
            Say(s, "vash_taste", G + "_vash_taste", G + "_vash_tasted", "vash_tribute_2", vash, servant);
            Say(s, "servants_tasted", G + "_vash_tasted", hub, "servants_1", servant, vash);

            string wantMore = G + "_vash_want_more";
            ToHer(s.AddPlayerLine(G + "_q_vash_want", hub, G + "_a_vash_want", SotorText.Get(T + "p_vash_want"), null, () => M.VashWantsMort = true, 100));
            Say(s, "a_vash_want", G + "_a_vash_want", wantMore, "vash_want", vash, null);
            ToHer(s.AddPlayerLine(G + "_q_vash_business", wantMore, G + "_a_vash_business", SotorText.Get(T + "p_vash_business"), null, null, 101));
            Say(s, "a_vash_business", G + "_a_vash_business", Close, "vash_business", vash, null);
            ToHer(s.AddPlayerLine(G + "_q_vash_bye", wantMore, Close, SotorText.Get(T + "p_ret_neb_bye"), null, null, 100));
        }

        private static void AddChampion(CampaignGameStarter s)
        {

            Say(s, "champ_1", "start", G + "_champ_kid", "champ_1", () => M.Champion, null,
                () => !M.ChampMet && (With(M.Champion) || With(M.Kid)) && Here(M.Champion) && Here(M.Kid) && Here(M.Vash) && Join(M.Champion, M.Kid, M.Vash),
                () => M.ChampMet = true, P + 1);
            Say(s, "champ_1_alone", "start", Close, "champ_1", () => M.Champion, null,
                () => !M.ChampMet && (With(M.Champion) || With(M.Kid)) && Here(M.Champion) && Join(M.Champion), () => M.ChampMet = true, P);
            Say(s, "kid_1", G + "_champ_kid", G + "_champ_silence", "kid_1", () => M.Kid, () => M.Champion);

            Say(s, "kid_grow", "start", Close, "kid_grow", () => M.Kid, null, () => With(M.Kid) && Here(M.Kid) && M.FatherGone, null, P + 4);

            Say(s, "kid_where", "start", Close, "kid_where", () => M.Kid, null,
                () => With(M.Kid) && Here(M.Kid) && M.ResultHeard && M.Outcome == M.Result.NebWon, null, ResultP + 1);
            Say(s, "vash_silence", G + "_champ_silence", Close, "vash_silence", () => M.Vash, () => M.Kid);

            string offer = G + "_champ_offer";
            Say(s, "ret_champ_offer", "start", offer, "ret_champ", () => M.Champion, null,
                () => M.ChampMet && (With(M.Champion) || With(M.Kid)) && Here(M.Champion) && Here(M.Kid) && Here(M.Vash) && SotorGravemootJuice.Carrying()
                      && Join(M.Champion, M.Kid, M.Vash), null, P + 3);
            Say(s, "ret_champ", "start", Close, "ret_champ", () => M.Champion, null,
                () => M.ChampMet && (With(M.Champion) || With(M.Kid)) && Here(M.Champion) && Join(M.Champion), null, P + 2);
            s.AddPlayerLine(G + "_q_kid_juice", offer, G + "_a_kid_juice", SotorText.Get(T + "p_kid_juice"), null, null, 101);
            s.AddPlayerLine(G + "_q_champ_bye", offer, Close, SotorText.Get(T + "p_ret_neb_bye"), null, null, 100);
            Say(s, "a_kid_juice", G + "_a_kid_juice", G + "_kid_stock", "kid_juice", () => M.Kid, null);

            Say(s, "vash_stock", G + "_kid_stock", Close, "vash_stock", () => M.Vash, null);
        }

        private static void AddMaster(CampaignGameStarter s)
        {
            string hub = G + "_master_hub";
            Say(s, "master_1", "start", G + "_master_2", "master_1", null, null, () => With(M.Master) && !M.MasterMet, () => M.MasterMet = true, P);
            Say(s, "master_2", G + "_master_2", hub, "master_2", null, null);
            Say(s, "ret_master", "start", hub, "ret_master", null, null, () => With(M.Master) && M.MasterMet, null, P + 1);

            Say(s, "master_after", "start", Close, "master_after", null, null,
                () => With(M.Master) && M.ResultHeard && M.Outcome != M.Result.None, null, P + 2);

            s.AddPlayerLine(G + "_q_master_enter", hub, Close, SotorText.Get(T + "p_master_enter"), null,
                () => AbilitySystem.Missions.SotorGravemootTournament.EnterFromMarket(), 101);
            s.AddPlayerLine(G + "_q_master_wait", hub, Close, SotorText.Get(T + "p_master_wait"), null, null, 100);
        }

        private const int ResultP = P + 20;
        private const string R = G + "_res_";

        private static bool Outcome(M.Result result) => M.Outcome == result && !M.ResultHeard;

        private static void AddResult(CampaignGameStarter s)
        {
            Func<Agent> master = () => M.Master, vash = () => M.Vash, champ = () => M.Champion, kid = () => M.Kid,
                mort = () => M.Mort, neb = () => M.Neb;
            ConversationSentence.OnConsequenceDelegate ended = () => M.ResultEnded();

            Say(s, "w_1", "start", R + "w_2", "sotor_gt_result_win", master, null,
                () => With(M.Master) && Outcome(M.Result.YouWon) && Join(M.Vash, M.Champion, M.Kid, M.Mort, M.Neb), null, ResultP);
            Say(s, "w_2", R + "w_2", R + "w_3", "sotor_gr_w_prize", master, null, null, () =>
            {
                M.GivePrize();
                M.VashStands();
            });

            Say(s, "w_giant", R + "w_3", R + "w_3g", "sotor_gr_w_giant", master, null, () => M.GiantSlain, M.GiveGiantWeapon, P + 1);
            Say(s, "w_3g", R + "w_3g", R + "w_4", "sotor_gr_w_vash_lost", vash, champ);
            Say(s, "w_3", R + "w_3", R + "w_4", "sotor_gr_w_vash_lost", vash, champ);
            Say(s, "w_4", R + "w_4", R + "w_5", "sotor_gr_w_champ_please", champ, vash);

            Say(s, "w_5", R + "w_5", R + "w_6", "sotor_gr_w_vash_silent", vash, null, null, () => M.Vaporize());

            Say(s, "w_6_kid", R + "w_6", R + "w_8", "sotor_gr_kid_daddy", kid, vash, () => Here(M.Kid), null, P + 1);
            Say(s, "w_6_mort", R + "w_6", R + "w_10", "sotor_gr_w_mort_waste", mort, null);
            Say(s, "w_8", R + "w_8", R + "w_9", "sotor_gr_w_vash_hush", vash, kid);
            Say(s, "w_9", R + "w_9", R + "w_10", "sotor_gr_w_mort_waste", mort, null);
            Say(s, "w_10", R + "w_10", R + "w_11", "sotor_gr_w_neb_forgot", neb, mort);
            Say(s, "w_11", R + "w_11", R + "w_ask", "sotor_gr_w_mort_splendid", mort, null);
            ToMort(s.AddPlayerLine(G + "_q_res_won", R + "w_ask", R + "a_won", SotorText.Get("sotor_gr_w_p_won"), null, null, 101));
            ToMort(s.AddPlayerLine(G + "_q_res_back", R + "w_ask", R + "a_back", SotorText.Get("sotor_gr_w_p_back"), null, null, 100));
            Say(s, "res_a_won", R + "a_won", R + "w_12", "sotor_gr_w_mort_fool", mort, null);
            Say(s, "res_a_back", R + "a_back", R + "w_12", "sotor_gr_w_mort_sentimental", mort, null);

            Say(s, "w_12", R + "w_12", R + "w_13", "sotor_gr_w_vash_take", vash, mort);
            Say(s, "w_13", R + "w_13", R + "w_14", "sotor_gr_w_mort_dassie", mort, vash);
            Say(s, "w_14", R + "w_14", R + "w_15", "sotor_gr_w_vash_missed", vash, mort);
            Say(s, "w_15", R + "w_15", Close, "sotor_gt_result_mort_win", mort, null, null, ended);

            Say(s, "v_1", "start", R + "v_2", "sotor_gt_result_vash", master, null,
                () => With(M.Master) && Outcome(M.Result.VashWon) && Join(M.Vash, M.Champion, M.Kid, M.Mort, M.Neb), null, ResultP);
            Say(s, "v_2", R + "v_2", R + "v_3", "sotor_gr_v_vash_course", vash, null);
            Say(s, "v_3", R + "v_3", R + "v_4", "sotor_gr_v_champ_won", champ, vash);
            Say(s, "v_4", R + "v_4", R + "v_5", "sotor_gr_v_vash_luck", vash, champ);
            Say(s, "v_5", R + "v_5", R + "v_6", "sotor_gr_v_mort_lost", mort, null);
            Say(s, "v_6", R + "v_6", R + "v_7", "sotor_gr_v_vash_century", vash, mort);
            Say(s, "v_7", R + "v_7", R + "v_8", "sotor_gr_v_neb_chin", neb, mort);
            Say(s, "v_8", R + "v_8", Close, "sotor_gt_result_mort_vash", mort, null, null, ended);

            Say(s, "n_1", "start", R + "n_2", "sotor_gt_result_neb", master, null,
                () => With(M.Master) && Outcome(M.Result.NebWon) && Join(M.Vash, M.Champion, M.Kid, M.Mort, M.Neb), null, ResultP);
            Say(s, "n_2", R + "n_2", R + "n_3", "sotor_gr_n_neb_claim", neb, vash);
            Say(s, "n_3", R + "n_3", R + "n_4", "sotor_gr_n_vash_what", vash, neb);
            Say(s, "n_4", R + "n_4", R + "n_5", "sotor_gr_n_neb_wager", neb, master);
            Say(s, "n_5", R + "n_5", R + "n_6", "sotor_gr_n_master_correct", master, vash);
            Say(s, "n_6_kid", R + "n_6", R + "n_7", "sotor_gr_kid_daddy", kid, vash, () => Here(M.Kid), null, P + 1);
            Say(s, "n_6_vash", R + "n_6", R + "n_8", "sotor_gr_n_vash_silence", vash, null);
            Say(s, "n_7", R + "n_7", R + "n_8", "sotor_gr_n_vash_silence", vash, kid);
            Say(s, "n_8", R + "n_8", R + "n_9", "sotor_gr_n_neb_skin", neb, champ);
            Say(s, "n_9", R + "n_9", R + "n_10", "sotor_gr_n_champ_what", champ, neb);
            Say(s, "n_10", R + "n_10", R + "n_11", "sotor_gr_n_vash_wager", vash, neb);
            Say(s, "n_11", R + "n_11", Close, "sotor_gt_result_mort_neb", mort, null, null, ended);
        }

        private static void ToMort(ConversationSentence option)
        {
            if (option != null) option.IsListener = a => Is(a, M.Mort);
        }

        private static void AddWandering(CampaignGameStarter s)
        {
            Func<bool> after = () => M.Outcome != M.Result.None && M.ResultHeard;
            string home = R + "home";
            Say(s, "m_mort", "start", home, "sotor_gr_m_mort_home", null, null, () => With(M.Mort) && after(), null, ResultP);
            s.AddPlayerLine(G + "_q_res_home", home, Close, SotorText.Get("sotor_gr_m_p_home"), null, () => M.GoHome(), 101);
            s.AddPlayerLine(G + "_q_res_not_yet", home, Close, SotorText.Get("sotor_gt_p_not_yet"), null, null, 100);

            Say(s, "m_neb_won", "start", Close, "sotor_gr_m_neb_won", null, null,
                () => With(M.Neb) && after() && M.Outcome == M.Result.NebWon, null, ResultP + 1);
            Say(s, "m_neb_lost", "start", Close, "sotor_gr_m_neb_lost", null, null, () => With(M.Neb) && after(), null, ResultP);

            string rocks = R + "neb_rocks";
            Say(s, "m_neb_won_rocks", "start", rocks, "sotor_gr_m_neb_won", null, null,
                () => With(M.Neb) && after() && M.Outcome == M.Result.NebWon && M.RocksOwed, null, ResultP + 3);
            Say(s, "m_neb_lost_rocks", "start", rocks, "sotor_gr_m_neb_lost", null, null,
                () => With(M.Neb) && after() && M.RocksOwed, null, ResultP + 2);
            Say(s, "m_neb_rocks", rocks, Close, "sotor_gr_m_neb_rocks", null, null, null, () => M.KeepRocks());
            Say(s, "m_vash_you", "start", Close, "sotor_gr_m_vash_you", null, null,
                () => With(M.Vash) && after() && M.Outcome == M.Result.YouWon, null, ResultP + 1);
            Say(s, "m_vash_lost", "start", Close, "sotor_gr_m_vash_lost", null, null, () => With(M.Vash) && after(), null, ResultP);

            Say(s, "m_champ_vash_kid", "start", Close, "sotor_gr_m_champ_vash", () => M.Champion, () => M.Kid,
                () => (With(M.Champion) || With(M.Kid)) && after() && M.Outcome == M.Result.VashWon && Here(M.Champion) && Here(M.Kid)
                      && Join(M.Champion, M.Kid), null, ResultP + 2);
            Say(s, "m_champ_vash", "start", Close, "sotor_gr_m_champ_vash", null, null,
                () => With(M.Champion) && after() && M.Outcome == M.Result.VashWon, null, ResultP + 1);
            Say(s, "m_champ_neb", "start", Close, "sotor_gr_m_champ_neb", null, null,
                () => With(M.Champion) && after() && M.Outcome == M.Result.NebWon, null, ResultP + 1);
            Say(s, "m_elder", "start", Close, "sotor_gr_m_elder", null, null, () => With(M.Elder) && after(), null, ResultP);
            Say(s, "m_count_won", "start", Close, "sotor_gr_m_count_won", null, null,
                () => With(M.Count) && after() && M.Outcome == M.Result.VashWon, null, ResultP + 1);
            Say(s, "m_count_lost", "start", Close, "sotor_gr_m_count_lost", null, null, () => With(M.Count) && after(), null, ResultP);
            Say(s, "m_wraith", "start", Close, "sotor_gm_wraith", null, null, () => With(M.Wraith) && after(), null, ResultP);

            string wraithTr = R + "wraith_tr";
            Say(s, "m_wraith_tr", "start", wraithTr, "sotor_gm_wraith", () => M.Wraith, null,
                () => With(M.Wraith) && after() && Here(M.Count) && Join(M.Count), null, ResultP + 1);
            Say(s, "m_wraith_tr_won", wraithTr, Close, "sotor_gr_m_count_tr_won", () => M.Count, null,
                () => M.Outcome == M.Result.YouWon, null, ResultP + 1);
            Say(s, "m_wraith_tr_lost", wraithTr, Close, "sotor_gr_m_count_tr_lost", () => M.Count, null, null, null, ResultP);
        }

        private static void AddServantLich(CampaignGameStarter s)
        {
            string hub = G + "_srv_hub";
            Tree(hub, null, "srv_why", "srv_sweep");
            Say(s, "srv_hello", "start", hub, "srv_hello", null, null, () => With(M.ServantLich) && M.Outcome == M.Result.None && !M.SrvMet,
                () =>
                {
                    M.SrvMet = true;
                    _asked.Clear();
                }, P);
            Say(s, "srv_again", "start", hub, "srv_again", null, null, () => With(M.ServantLich) && M.Outcome == M.Result.None && M.SrvMet,
                () => _asked.Clear(), P + 1);
            Question(s, hub, "srv_why", "srv_p_why", 110, hub, new[] { "srv_why" });
            Question(s, hub, "srv_sweep", "srv_p_sweep", 109, hub, new[] { "srv_sweep" });
            s.AddPlayerLine(G + "_q_srv_bye", hub, Close, SotorText.Get(NeverMind), null, null, 90);
            Say(s, "srv_after", "start", Close, "srv_after", null, null, () => With(M.ServantLich) && M.Outcome != M.Result.None, null, ResultP);
        }

        private static IAgent Opened => Campaign.Current?.ConversationManager?.ConversationAgents?.FirstOrDefault();

        private static bool With(Agent who)
        {
            if (who == null || (object)Opened != who) return false;

            if (who != M.Mort) M.Mingled = true;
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

        private static bool ElderSlain() => SotorMythicPathBehavior.Current?.Get(SotorMythicPathBehavior.KElderSlain) > 0;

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
                SotorLog.Warn($"Gravemoot market: an agent could not join the talk ({ex.GetType().Name}): {ex.Message}");
            }
            return true;
        }

        private static Agent _lastSpeaker;

        private static void Say(CampaignGameStarter s, string id, string input, string output, string text, Func<Agent> speaker, Func<Agent> listener,
            ConversationSentence.OnConditionDelegate condition = null, ConversationSentence.OnConsequenceDelegate consequence = null, int priority = P)
        {
            string textId = text.StartsWith("sotor_", StringComparison.Ordinal) ? text : T + text;
            ConversationSentence.OnConditionDelegate chosen = condition;
            if (speaker != null)
                chosen = () =>
                {
                    if (condition != null && !condition()) return false;
                    _lastSpeaker = speaker();
                    return true;
                };
            var line = s.AddDialogLine(G + "_" + id, input, output, SotorText.Get(textId), chosen, consequence, priority);
            if (line == null || speaker == null) return;
            line.IsSpeaker = a => Is(a, speaker());
            line.IsListener = a => listener == null ? IsPlayer(a) : Is(a, listener());
        }

        private static readonly Dictionary<string, string> ConcernParent = new Dictionary<string, string>();
        private static readonly Dictionary<string, string[]> ConcernKeys = new Dictionary<string, string[]>();
        private static readonly Dictionary<string, Func<bool>> ConcernOnly = new Dictionary<string, Func<bool>>();

        private static void Tree(string list, string parent, params string[] keys)
        {
            if (parent != null) ConcernParent[list] = parent;
            ConcernKeys[list] = keys;
        }

        private static bool Offered(string key) => !_asked.Contains(key) && (!ConcernOnly.TryGetValue(key, out var only) || only());

        private static bool HasLeft(string list) =>
            !ConcernParent.ContainsKey(list) || (ConcernKeys.TryGetValue(list, out var keys) && keys.Any(Offered));

        private static string Landing(string list)
        {
            while (!HasLeft(list) && ConcernParent.TryGetValue(list, out var up)) list = up;
            return list;
        }

        private static void Land(CampaignGameStarter s, string id, string input, string text, Func<Agent> speaker, Func<Agent> listener, string to)
        {
            string at = to;
            for (int i = 0; ; i++)
            {
                string target = at;
                Say(s, id + "_to" + i, input, target, text, speaker, listener, () => Landing(to) == target, null, P);
                if (!ConcernParent.TryGetValue(at, out var up)) break;
                at = up;
            }
        }

        private static ConversationSentence QuestionOption(CampaignGameStarter s, string list, string key, string prompt, int order,
            Func<bool> only = null, Action picked = null)
        {
            if (only != null) ConcernOnly[key] = only;
            return s.AddPlayerLine(G + "_q_" + key, list, G + "_a_" + key, SotorText.Get(T + prompt), () => Offered(key), () =>
            {
                _asked.Add(key);
                picked?.Invoke();
            }, order);
        }

        private static ConversationSentence Question(CampaignGameStarter s, string list, string key, string prompt, int order, string next,
            string[] answers, Func<Agent> speaker = null, Func<bool> only = null, Action picked = null)
        {
            var option = QuestionOption(s, list, key, prompt, order, only, picked);
            string from = G + "_a_" + key;
            for (int i = 0; i < answers.Length - 1; i++)
            {
                string to = G + "_a_" + key + "_" + (i + 1);
                Say(s, "a_" + key + "_" + i, from, to, answers[i], speaker, null);
                from = to;
            }
            Land(s, "a_" + key + "_end", from, answers[answers.Length - 1], speaker, null, next);
            return option;
        }

        private static void Back(CampaignGameStarter s, string list, string line, Func<Agent> speaker, bool toHer = false)
        {
            var option = s.AddPlayerLine(G + "_q_back" + list, list, G + "_a_back" + list, SotorText.Get(NeverMind), null, null, 90);
            if (toHer) ToHer(option);
            Land(s, "a_back" + list, G + "_a_back" + list, line, speaker, null, ConcernParent[list]);
        }

        private static void ToHer(ConversationSentence option)
        {
            if (option != null) option.IsListener = a => Is(a, Here(_lastSpeaker) ? _lastSpeaker : M.Vash);
        }

        private static void Ask(CampaignGameStarter s, string hub, string key, string prompt, string answer, string next, int order, Func<bool> shown = null)
        {
            s.AddPlayerLine(G + "_q_" + key, hub, G + "_a_" + key, SotorText.Get(T + prompt),
                () => !_asked.Contains(key) && (shown == null || shown()), () => _asked.Add(key), order);
            Say(s, "a_" + key, G + "_a_" + key, next, answer, null, null);
        }

        private static void AskUntilAllAsked(CampaignGameStarter s, string hub, string key, string prompt, string answer, int order, string[] all, string done)
        {
            s.AddPlayerLine(G + "_q_" + key, hub, G + "_a_" + key, SotorText.Get(T + prompt), () => !_asked.Contains(key), () => _asked.Add(key), order);
            Say(s, "a_" + key + "_last", G + "_a_" + key, done, answer, null, null, () => all.All(_asked.Contains), null, P + 1);
            Say(s, "a_" + key, G + "_a_" + key, hub, answer, null, null);
        }
    }
}
