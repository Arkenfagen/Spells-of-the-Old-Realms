using System;
using System.Collections.Generic;
using System.Linq;
using SOTOR.AbilitySystem.Missions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Conversation;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;
using K = SOTOR.AbilitySystem.Missions.SotorBloodKeepMission;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorBloodAfterEndDialogs
    {
        private const string G = "sotor_ae";
        private const int P = 658;
        private const string Close = "close_window";
        private static string V(string tail) => "sotor_vp_" + tail;

        private static IAgent Opened => Campaign.Current?.ConversationManager?.ConversationAgents?.FirstOrDefault();
        private static bool Is(IAgent a, Agent who) => who != null && a != null && (object)a == who;
        private static bool InKeepWalk => K.Current != null && K.CurrentVisit != K.Visit.Fight;
        private static bool Ascended => SotorBloodPath.AtLeast(SotorBloodPath.Ascended);

        private static readonly HashSet<string> _asked = new HashSet<string>();

        private static bool Begin()
        {
            _asked.Clear();
            try
            {
                if (CharacterObject.PlayerCharacter != null) Helpers.StringHelpers.SetCharacterProperties("PLAYER", CharacterObject.PlayerCharacter);
                if (Hero.MainHero != null) MBTextManager.SetTextVariable("PLAYER_NAME", Hero.MainHero.Name);

                MBTextManager.SetTextVariable("SOTOR_TITLE", SotorText.GetObject(Ascended ? "sotor_vp2_title_grand_master" : "sotor_vp2_title_castellan"));
            }
            catch { }
            return true;
        }

        private static void Say(CampaignGameStarter s, string id, string input, string output, string text,
            ConversationSentence.OnConditionDelegate condition = null, ConversationSentence.OnConsequenceDelegate consequence = null, int priority = P)
        {
            string textId = text.StartsWith("sotor_", StringComparison.Ordinal) ? text : V(text);
            s.AddDialogLine(G + "_" + id, input, output, SotorText.Get(textId), condition, consequence, priority);
        }

        private static void Opt(CampaignGameStarter s, string id, string input, string output, string text,
            ConversationSentence.OnConditionDelegate condition = null, ConversationSentence.OnConsequenceDelegate consequence = null, int priority = 100)
        {
            string textId = text.StartsWith("sotor_", StringComparison.Ordinal) ? text : V(text);
            s.AddPlayerLine(G + "_" + id, input, output, SotorText.Get(textId), condition, consequence, priority);
        }

        private static void Ask(CampaignGameStarter s, string id, string input, string output, string text, Func<bool> only = null, int priority = 100)
        {
            Opt(s, id, input, output, text, () => !_asked.Contains(id) && (only == null || only()), () => _asked.Add(id), priority);
        }

        public static void Add(CampaignGameStarter s)
        {
            AddElder(s);
            AddSteward(s);
            AddRowan(s);
            AddPuppets(s);
        }

        private static SotorHunterHideout.RaidAnswer _raid;

        private static int _raidPick;

        private static void AskRaid()
        {
            _raidPick = MBRandom.RandomInt(3);
            _raid = SotorHunterHideout.AskRaid(out Settlement near);
            try { MBTextManager.SetTextVariable("SETTLEMENT", near?.Name ?? new TextObject("")); } catch { }
        }

        private static void AddRaidReplies(CampaignGameStarter s, string key, string input, string output, string newId, string standingId, string noneId)
        {
            Say(s, key + "_new", input, output, newId, () => _raid == SotorHunterHideout.RaidAnswer.New, null, P + 2);
            Say(s, key + "_standing", input, output, standingId, () => _raid == SotorHunterHideout.RaidAnswer.Standing, null, P + 1);
            Say(s, key + "_none", input, output, noneId, null, null, P);
        }

        private static bool ElderServes => Ascended && SotorBloodPath.Get(SotorBloodPath.KElderEnd) == 3;
        private const string ElderPriceHeard = "bp_elder_price_heard";
        private const string KElderFirst = "bp_elder_yard_greeting";

        private static readonly (string key, string skill, string opt, string line)[] Lessons =
        {
            ("a", "onehanded", "s11_after_elder_lesson_opt_a", "s11_after_elder_lesson_a"),
            ("b", "twohanded", "s11_after_elder_lesson_opt_b", "s11_after_elder_lesson_b"),
            ("c", "polearm", "s11_after_elder_lesson_opt_c", "s11_after_elder_lesson_c"),
            ("d", "riding", "s11_after_elder_lesson_opt_d", "s11_after_elder_lesson_d"),
        };

        private const int SkillCeiling = 330;

        private static int Vials => SotorPhylactery.CountInPacks(SotorPhylactery.DragonBloodId);
        private static SkillObject _lesson;

        private static void AddElder(CampaignGameStarter s)
        {
            const string Top = G + "_el_ch", Lsn = G + "_el_ls", Qs = G + "_el_q";

            Say(s, "el_first", "start", Top, "sotor_vp2_after_elder_first",
                () => InKeepWalk && Is(Opened, K.ElderAgent) && ElderServes && !SotorBloodPath.Flag(KElderFirst) && Begin(),
                () => SotorBloodPath.SetFlag(KElderFirst), P + 3);
            Say(s, "el", "start", Top, "s11_after_elder_1", () => InKeepWalk && Is(Opened, K.ElderAgent) && ElderServes && Begin(), null, P + 2);

            Say(s, "el_again", G + "_el_up", Top, "s11_after_elder_again");

            Opt(s, "el_a", Top, G + "_el_a", "s11_after_elder_opt_a", null, null, 103);
            Say(s, "el_a_r", G + "_el_a", Lsn, "s11_after_elder_2");

            const string Yard = G + "_el_y";
            Opt(s, "el_b", Top, G + "_el_b", "sotor_vp2_after_elder_opt_train", null, null, 102);
            Say(s, "el_b_r", G + "_el_b", Yard, "sotor_vp2_after_elder_train");

            const string YardWhy = G + "_el_yw";
            Ask(s, "el_yb", Yard, G + "_el_yb", "sotor_vp2_after_elder_t_opt_why", null, 104);
            Say(s, "el_yb_r", G + "_el_yb", YardWhy, "sotor_vp2_after_elder_t_why");
            Ask(s, "el_ya", YardWhy, G + "_el_ya", "sotor_vp2_after_elder_t_opt_advice", null, 104);
            Say(s, "el_ya_r", G + "_el_ya", Yard, "sotor_vp2_after_elder_t_advice");
            Opt(s, "el_ywx", YardWhy, G + "_el_yup", "s11_after_elder_opt_d", null, null, 90);
            Say(s, "el_yagain", G + "_el_yup", Yard, "s11_after_elder_again");
            Ask(s, "el_yc", Yard, G + "_el_yc", "sotor_vp2_after_elder_t_opt_rowan", () => K.RowanAgent != null, 102);
            Say(s, "el_yc_r", G + "_el_yc", Yard, "sotor_vp2_after_elder_t_rowan");
            Opt(s, "el_yx", Yard, G + "_el_up", "s11_after_elder_opt_d", null, null, 90);

            Opt(s, "el_c", Top, G + "_el_c", "s11_after_elder_opt_c", null, null, 101);
            Say(s, "el_c_r", G + "_el_c", Qs, "s11_after_elder_3");

            Opt(s, "el_d", Top, G + "_el_d", "s11_after_elder_opt_d", null, null, 90);
            Say(s, "el_d_r", G + "_el_d", Close, "s11_after_elder_4");

            foreach (var l in Lessons)
            {
                string k = "el_l" + l.key, chosen = G + "_" + k;
                string skillKey = l.skill;
                Opt(s, k, Lsn, chosen, l.opt, () => SotorLichTeaching.Find(skillKey) != null, () => _lesson = SotorLichTeaching.Find(skillKey), 104 - Array.IndexOf(Lessons, l));

                Say(s, k + "_max", chosen, Lsn, "s11_after_elder_maxed", () => _lesson != null && Hero.MainHero != null && Hero.MainHero.GetSkillValue(_lesson) >= SkillCeiling, null, P + 3);

                Say(s, k + "_price", chosen, Lsn, "s11_after_elder_price", () => Vials <= 0, () => SotorBloodPath.SetFlag(ElderPriceHeard), P + 2);

                Say(s, k + "_first", chosen, chosen + "_go", "s11_after_elder_price", () => !SotorBloodPath.Flag(ElderPriceHeard), () => SotorBloodPath.SetFlag(ElderPriceHeard), P + 1);
                Say(s, k + "_go", chosen + "_go", Close, l.line, null, () => AskVials(_lesson));
                Say(s, k + "_r", chosen, Close, l.line, null, () => AskVials(_lesson), P);
            }

            Ask(s, "el_le", Lsn, G + "_el_le", "s11_after_elder_lesson_opt_e", () => SotorBloodPath.Flag(ElderPriceHeard), 99);
            Say(s, "el_le_r", G + "_el_le", Lsn, "s11_after_elder_lesson_e");

            Opt(s, "el_lx", Lsn, G + "_el_up", "s11_after_elder_opt_d", null, null, 90);

            const string QsServe = G + "_el_qs1", QsMiss = G + "_el_qs2";
            Ask(s, "el_qa", Qs, G + "_el_qa", "s11_after_elder_q_opt_a", null, 104);
            Say(s, "el_qa_r", G + "_el_qa", QsServe, "s11_after_elder_q_a");
            Ask(s, "el_qb", QsServe, G + "_el_qb", "s11_after_elder_q_opt_b", null, 104);
            Say(s, "el_qb_r", G + "_el_qb", QsMiss, "s11_after_elder_q_b");

            Ask(s, "el_qf", QsServe, G + "_el_qf", "sotor_vp2_after_elder_q_opt_place", null, 103);
            Say(s, "el_qf_r_more", G + "_el_qf", QsServe, "sotor_vp2_he_serves_2", () => !_asked.Contains("el_qb"), null, P + 1);
            Say(s, "el_qf_r", G + "_el_qf", Qs, "sotor_vp2_he_serves_2");

            Ask(s, "el_qe", Qs, G + "_el_qe", "sotor_vp2_after_elder_q_opt_blood", null, 103);
            Say(s, "el_qe_r", G + "_el_qe", Qs, "sotor_vp2_he_serves_blood");
            Ask(s, "el_qc", QsMiss, G + "_el_qc", "sotor_vp2_after_elder_q_opt_brothers", null, 104);
            Say(s, "el_qc_r", G + "_el_qc", Qs, "s11_after_elder_q_c");
            Opt(s, "el_qs1x", QsServe, G + "_el_qup", "s11_after_elder_opt_d", null, null, 90);
            Opt(s, "el_qs2x", QsMiss, G + "_el_qup", "s11_after_elder_opt_d", null, null, 90);
            Say(s, "el_qagain", G + "_el_qup", Qs, "s11_after_elder_3");
            Ask(s, "el_qd", Qs, G + "_el_qd", "s11_after_elder_q_opt_d", () => SotorBloodPath.Flag(SotorBloodEnd.KHeardKnight), 103);
            Say(s, "el_qd_r", G + "_el_qd", Qs, "s11_after_elder_q_d");
            Opt(s, "el_qx", Qs, G + "_el_up", "s11_after_elder_opt_d", null, null, 90);
        }

        private static void AskVials(SkillObject skill)
        {
            if (skill == null) return;
            Campaign.Current.ConversationManager.ConversationEndOneShot += () =>
                SotorLichTeaching.AskAmount(skill, "sotor_vp2_after_elder_ask", "sotor_vp2_after_elder_taught_skill", "sotor_vp_s11_after_elder_taught",
                    SotorPhylactery.DragonBloodId, "sotor_vp2_after_elder_count", "sotor_vp_s11_after_elder_paid");
        }

        private const string KStewardDuties = "bp_steward_duties_heard";

        private static void AddSteward(CampaignGameStarter s)
        {
            const string Top = G + "_st_ch", Qs = G + "_st_q";
            Say(s, "st", "start", Top, "s11_after_steward_1", () => InKeepWalk && Is(Opened, K.StewardAgent) && Ascended && Begin(), null, P + 2);
            Say(s, "st_early", "start", Top, "sotor_vp2_bk_steward_hello", () => InKeepWalk && Is(Opened, K.StewardAgent) && !Ascended && Begin(), null, P + 2);

            Say(s, "st_again", G + "_st_up", Top, "sotor_vp2_bk_steward_hello");

            Ask(s, "st_w", Top, G + "_st_w", "sotor_vp2_steward_opt_duties", () => !SotorBloodPath.Flag(KStewardDuties), 105);
            Say(s, "st_w_r", G + "_st_w", Top, "sotor_vp2_steward_duties", null, () => SotorBloodPath.SetFlag(KStewardDuties));

            Ask(s, "st_g", Top, G + "_st_g", "sotor_vp2_steward_opt_garrison", null, 103);
            Say(s, "st_g_r", G + "_st_g", G + "_st_g2", "sotor_vp2_steward_garrison_1");
            Say(s, "st_g_r2", G + "_st_g2", G + "_st_g3", "sotor_vp2_steward_garrison_2");

            Say(s, "st_g_r3e", G + "_st_g3", G + "_st_g4", "sotor_vp2_steward_garrison_3", () => SotorBloodKeepBehavior.ElderDrills, null, P + 1);
            Say(s, "st_g_r3", G + "_st_g3", Top, "sotor_vp2_steward_garrison_3");
            Say(s, "st_g_r4", G + "_st_g4", Top, "sotor_vp2_steward_garrison_elder");

            Opt(s, "st_a", Top, G + "_st_a", "s11_after_elder_opt_b", () => SotorBloodPath.Flag(KStewardDuties), AskRaid, 104);
            Say(s, "st_a_standing_early", G + "_st_a", Top, "sotor_vp2_steward_raid_standing",
                () => _raid == SotorHunterHideout.RaidAnswer.Standing && !Ascended, null, P + 3);
            AddRaidReplies(s, "st_a", G + "_st_a", Top, "s11_after_steward_raid_new", "s11_after_steward_raid_standing", "s11_after_steward_raid_none");

            const SotorHunterHideout.RaidAnswer New = SotorHunterHideout.RaidAnswer.New, Standing = SotorHunterHideout.RaidAnswer.Standing;
            Say(s, "st_a_new_2", G + "_st_a", Top, "sotor_vp2_steward_raid_new_2", () => _raid == New && _raidPick == 1, null, P + 5);
            Say(s, "st_a_new_3", G + "_st_a", Top, "sotor_vp2_steward_raid_new_3", () => _raid == New && _raidPick == 2, null, P + 5);
            Say(s, "st_a_standing_2", G + "_st_a", Top, "sotor_vp2_steward_raid_standing_2", () => _raid == Standing && _raidPick == 1, null, P + 5);
            Say(s, "st_a_standing_3", G + "_st_a", Top, "sotor_vp2_steward_raid_standing_3", () => _raid == Standing && _raidPick == 2, null, P + 5);
            Say(s, "st_a_none_2", G + "_st_a", Top, "sotor_vp2_steward_raid_none_2", () => _raid != New && _raid != Standing && _raidPick == 1, null, P + 5);
            Say(s, "st_a_none_3", G + "_st_a", Top, "sotor_vp2_steward_raid_none_3", () => _raid != New && _raid != Standing && _raidPick == 2, null, P + 5);

            Opt(s, "st_b", Top, G + "_st_b", "s11_after_elder_opt_c", null, null, 102);
            Say(s, "st_b_r", G + "_st_b", Qs, "sotor_vp2_steward_ask_r");
            Ask(s, "st_qb", Qs, G + "_st_qb", "s11_after_steward_opt_b", null, 104);
            Say(s, "st_qb_r", G + "_st_qb", Qs, "s11_after_steward_b");
            Ask(s, "st_qc", Qs, G + "_st_qc", "s11_after_steward_opt_c", null, 103);
            Say(s, "st_qc_r", G + "_st_qc", Qs, "s11_after_steward_c");
            Ask(s, "st_qd", Qs, G + "_st_qd", "s11_after_steward_opt_d", null, 102);

            Say(s, "st_qd_r", G + "_st_qd", G + "_st_qd2", "s11_after_steward_d");
            Say(s, "st_qd_r2", G + "_st_qd2", Qs, "sotor_vp2_steward_d_2");
            Opt(s, "st_qx", Qs, G + "_st_up", "s11_after_elder_opt_d", null, null, 90);

            Opt(s, "st_e", Top, Close, "s11_after_steward_opt_e", null, null, 90);
        }

        private const string KKnockedDown = "bp_rowan_knocked_down";
        private static bool _rowanFirst, _rowanAgain;

        private static bool RowanHere => InKeepWalk && Is(Opened, K.RowanAgent) && Ascended && SotorBloodKeep.RowanHero?.IsAlive == true;

        private static void AddRowan(CampaignGameStarter s)
        {
            const string Top = G + "_rw_ch", Qs = G + "_rw_q";

            Say(s, "rw_won", "start", Top, "s11_after_rowan_won", () => RowanHere && SotorKeepSpar.JustEnded && SotorKeepSpar.PlayerWon && Begin(),
                () => { SotorKeepSpar.JustEnded = false; _rowanAgain = true; _rowanFirst = false; }, P + 4);
            Say(s, "rw_lost", "start", Top, "s11_after_rowan_lost", () => RowanHere && SotorKeepSpar.JustEnded && Begin(),
                () => { SotorKeepSpar.JustEnded = false; _rowanAgain = true; _rowanFirst = false; }, P + 3);
            Say(s, "rw", "start", Top, "s11_after_rowan_1", () => RowanHere && Begin(), () => { _rowanAgain = false; _rowanFirst = true; }, P + 2);

            Opt(s, "rw_a", Top, G + "_rw_a", "s11_after_rowan_opt_a", () => _rowanFirst && !SotorBloodPath.Flag(KKnockedDown) && SotorBloodEnd.IsYours(SotorBloodKeep.RowanHero),
                () => SotorBloodPath.SetFlag(KKnockedDown), 104);

            Opt(s, "rw_back", Top, Close, RejoinLine, () => SotorBloodKeep.RowanJoined && !SotorBloodEnd.IsYours(SotorBloodKeep.RowanHero), RowanBack, 95);
            Say(s, "rw_a_r", G + "_rw_a", Top, "s11_after_rowan_2");

            Opt(s, "rw_again", Top, Close, "s11_after_rowan_opt_gladly", () => _rowanAgain,
                () => Campaign.Current.ConversationManager.ConversationEndOneShot += SotorKeepSpar.Start, 103);
            Opt(s, "rw_b", Top, G + "_rw_spar", "s11_after_rowan_opt_b", () => !_rowanAgain, null, 103);
            Say(s, "rw_b_r", G + "_rw_spar", Close, "s11_after_rowan_3", null,
                () => Campaign.Current.ConversationManager.ConversationEndOneShot += SotorKeepSpar.Start);

            Opt(s, "rw_c", Top, G + "_rw_c", "s11_after_rowan_opt_c", null, null, 102);
            Say(s, "rw_c_r", G + "_rw_c", Qs, "s11_after_rowan_4");

            Opt(s, "rw_d", Top, G + "_rw_d", "s11_after_rowan_opt_d", null, null, 90);
            Say(s, "rw_d_r", G + "_rw_d", Close, "s11_after_rowan_5");

            Ask(s, "rw_qa", Qs, G + "_rw_qa", "s11_after_rowan_q_opt_a", null, 104);
            Say(s, "rw_qa_r", G + "_rw_qa", G + "_rw_qa_ch", "s11_after_rowan_q_a", null, K.RowanLooksAtTheMoon);
            Opt(s, "rw_qa1", G + "_rw_qa_ch", G + "_rw_qa1", "s11_after_rowan_q_opt_a1", null, null, 101);
            Say(s, "rw_qa1_r", G + "_rw_qa1", G + "_rw_qa1b", "s11_after_rowan_q_a1");
            Say(s, "rw_qa1_r2", G + "_rw_qa1b", Qs, "s11_after_rowan_q_a2", null, K.RowanLooksBack);
            Opt(s, "rw_qa_x", G + "_rw_qa_ch", G + "_rw_qa_x", "s11_after_rowan_q_opt_d", null, K.RowanLooksBack, 90);
            Say(s, "rw_qa_x_r", G + "_rw_qa_x", Qs, "s11_after_rowan_q_d");
            Ask(s, "rw_qb", Qs, G + "_rw_qb", "s11_after_rowan_q_opt_b", () => SotorBloodPath.Get(SotorBloodPath.KElderEnd) == 3, 103);
            Say(s, "rw_qb_r", G + "_rw_qb", Qs, "s11_after_rowan_q_b");
            Ask(s, "rw_qc", Qs, G + "_rw_qc", "s11_after_rowan_q_opt_c", () => SotorBloodPath.Get(SotorBloodPath.KElderEnd) == 1, 102);
            Say(s, "rw_qc_r", G + "_rw_qc", Qs, "s11_after_rowan_q_c");
            Opt(s, "rw_qx", Qs, G + "_rw_qx", "s11_after_rowan_q_opt_d", null, null, 90);
            Say(s, "rw_qx_r", G + "_rw_qx", Top, "s11_after_rowan_q_d");
        }

        private static Hero Talked => Hero.OneToOneConversationHero;

        private static bool Puppet(string id)
        {
            Hero h = Talked;

            return h != null && h.StringId == id && InKeepWalk && Ascended && (SotorBloodEnd.IsYours(h) || SotorBloodEnd.WasBound(h));
        }

        private const string NativeHub = Close;

        private const string RejoinLine = "sotor_vp2_rejoin_opt";
        private static bool LetGo() => Talked != null && !SotorBloodEnd.IsYours(Talked);
        private static void TakeBack() => SotorBloodEnd.TakeCompanion(Talked, "asked back at the keep");

        private static void RowanBack()
        {
            Hero r = SotorBloodKeep.RowanHero;
            if (r == null || !r.IsAlive || SotorBloodEnd.IsYours(r)) return;
            try
            {
                TaleWorlds.CampaignSystem.Actions.AddCompanionAction.Apply(Clan.PlayerClan, r);
                if (TaleWorlds.CampaignSystem.Party.MobileParty.MainParty != null)
                    TaleWorlds.CampaignSystem.Actions.AddHeroToPartyAction.Apply(r, TaleWorlds.CampaignSystem.Party.MobileParty.MainParty, true);
                SotorLog.Info($"Path of Blood: {r.Name} rides with you again (asked back at the keep).");
            }
            catch (Exception ex) { SotorLog.Warn($"Path of Blood: Rowan could not rejoin ({ex.GetType().Name}): {ex.Message}"); }
        }

        private static void AddPuppets(CampaignGameStarter s)
        {

            Say(s, "pe", "start", G + "_pe_ch", "s11_puppet_elder_1",
                () => SotorBloodPath.Get(SotorBloodPath.KElderEnd) == 2 && Puppet(SotorMentorDialogs.VampireId) && Begin(), null, P + 2);
            Opt(s, "pe_a", G + "_pe_ch", G + "_pe_a", "s11_puppet_elder_opt_a", null, null, 101);
            Say(s, "pe_a_r", G + "_pe_a", G + "_pe_a_ch", "s11_puppet_elder_2");
            Opt(s, "pe_a1", G + "_pe_a_ch", G + "_pe_a1", "s11_puppet_elder_opt_a1", null, null, 101);
            Say(s, "pe_a1_r", G + "_pe_a1", Close, "s11_puppet_elder_3");
            Opt(s, "pe_a_x", G + "_pe_a_ch", Close, "s11_puppet_opt_back", null, null, 90);
            Opt(s, "pe_back", G + "_pe_ch", Close, RejoinLine, LetGo, TakeBack, 95);
            Opt(s, "pe_x", G + "_pe_ch", NativeHub, "s11_puppet_opt_back", null, null, 90);

            Say(s, "pc", "start", G + "_pc_ch", "s11_puppet_countess_1",
                () => SotorBloodPath.Get(SotorCountessNight.KCountessEnd) == 3 && Puppet(SotorMentorHeroes.CountessId) && Begin(), null, P + 2);
            Opt(s, "pc_a", G + "_pc_ch", G + "_pc_a", "s11_puppet_countess_opt_a", null, null, 102);
            Say(s, "pc_a_r", G + "_pc_a", Close, "s11_puppet_countess_2");
            Opt(s, "pc_b", G + "_pc_ch", G + "_pc_b", "s11_puppet_countess_opt_b", null, null, 101);
            Say(s, "pc_b_r", G + "_pc_b", Close, "s11_puppet_countess_3");
            Opt(s, "pc_back", G + "_pc_ch", Close, RejoinLine, LetGo, TakeBack, 95);
            Opt(s, "pc_x", G + "_pc_ch", NativeHub, "s11_puppet_opt_back", null, null, 90);

            Func<bool> halder = () => Puppet(SotorMentorHeroes.HalderId);
            for (int i = 1; i <= 3; i++)
            {
                int n = i;
                Say(s, "ph" + n, "start", G + "_ph_ch", "s11_puppet_halder_" + n, () => halder() && _halderLine == n && Begin(), null, P + 2);
            }
            Say(s, "ph_pick", "start", G + "_ph_ch", "s11_puppet_halder_1", () => halder() && PickHalderLine() && false, null, P + 3);
            Opt(s, "ph_a", G + "_ph_ch", G + "_ph_a", "s11_puppet_halder_opt_a", null, null, 102);
            Say(s, "ph_a_r", G + "_ph_a", G + "_ph_a_ch", "s11_puppet_halder_4");
            Opt(s, "ph_a1", G + "_ph_a_ch", G + "_ph_a1", "s11_puppet_halder_opt_a1", null, null, 102);
            Say(s, "ph_a1_r", G + "_ph_a1", Close, "s11_puppet_halder_5");
            Opt(s, "ph_a2", G + "_ph_a_ch", G + "_ph_a2", "s11_puppet_halder_opt_a2", null, null, 101);
            Say(s, "ph_a2_r", G + "_ph_a2", Close, "s11_puppet_halder_6");
            Opt(s, "ph_a3", G + "_ph_a_ch", Close, "s11_puppet_opt_back", null, null, 90);
            Opt(s, "ph_b", G + "_ph_ch", G + "_ph_b", "s11_puppet_halder_opt_b", null, null, 101);
            Say(s, "ph_b_r", G + "_ph_b", G + "_ph_b_ch", "s11_puppet_halder_7");
            Opt(s, "ph_b1", G + "_ph_b_ch", G + "_ph_b1", "s11_puppet_halder_opt_b1", null, null, 101);
            Say(s, "ph_b1_r", G + "_ph_b1", Close, "s11_puppet_halder_8");
            Opt(s, "ph_b2", G + "_ph_b_ch", Close, "s11_puppet_opt_back", null, null, 90);
            Opt(s, "ph_back", G + "_ph_ch", Close, RejoinLine, LetGo, TakeBack, 95);
            Opt(s, "ph_x", G + "_ph_ch", NativeHub, "s11_puppet_opt_back", null, null, 90);
        }

        private static int _halderLine = 1;

        private static bool PickHalderLine()
        {
            _halderLine = MBRandom.RandomInt(1, 4);
            return true;
        }
    }
}
