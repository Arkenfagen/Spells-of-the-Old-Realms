using System;
using System.Collections.Generic;
using System.Linq;
using SOTOR.AbilitySystem.Missions;
using SOTOR.Extensions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Conversation;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;
using H = SOTOR.AbilitySystem.Missions.SotorVampireHouse;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorBloodPathDialogs
    {
        private const string G = "sotor_bp";
        private const int P = 640;
        private const string Close = "close_window";
        private static string V(string tail) => "sotor_vp_" + tail;

        private static SotorMythicPathBehavior B => SotorMythicPathBehavior.Current;

        private static IAgent Opened => Campaign.Current?.ConversationManager?.ConversationAgents?.FirstOrDefault();

        private static string OpenedId => (Opened?.Character as CharacterObject)?.StringId ?? CharacterObject.OneToOneConversationCharacter?.StringId;

        private static bool IsElder => OpenedId == SotorMentorDialogs.VampireId;
        private static bool IsRowan => OpenedId == SotorVampireHouse.RowanId || (Opened != null && (object)Opened == H.RowanAgent);
        private static bool IsCountess => OpenedId == SotorMentorHeroes.CountessId;
        private static bool IsDinnerLord => Opened is Agent a && H.LordAgents.Contains(a);

        private static bool InHouse => H.Current != null;

        private static bool Here(Agent a) => a != null && a.IsActive();

        private static bool Is(IAgent a, Agent who) => who != null && (object)a == who;

        private static bool IsPlayer(IAgent a) => a?.Character != null && a.Character == CharacterObject.PlayerCharacter;

        private static bool Begin()
        {
            _asked.Clear();
            _lastSpeaker = null;
            _rowanFirst = false;
            try
            {
                if (CharacterObject.PlayerCharacter != null) Helpers.StringHelpers.SetCharacterProperties("PLAYER", CharacterObject.PlayerCharacter);
                if (Hero.MainHero != null) MBTextManager.SetTextVariable("PLAYER_NAME", Hero.MainHero.Name);
            }
            catch { }
            return true;
        }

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
                SotorLog.Warn($"Path of Blood: an agent could not join the talk ({ex.GetType().Name}): {ex.Message}");
            }
            return true;
        }

        private static readonly HashSet<string> _asked = new HashSet<string>();
        private static bool NotAsked(string key) => !_asked.Contains(key);
        private static void Asked(string key) => _asked.Add(key);

        private static readonly Func<Agent> E = () => H.ElderAgent;
        private static readonly Func<Agent> R = () => H.RowanAgent;
        private static readonly Func<Agent> C = () => H.CountessAgent;
        private static readonly Func<Agent> L = () => H.AnyLord;

        private static Agent _lastSpeaker;

        private static void Say(CampaignGameStarter s, string id, string input, string output, string text, Func<Agent> speaker = null,
            ConversationSentence.OnConditionDelegate condition = null, ConversationSentence.OnConsequenceDelegate consequence = null, int priority = P)
        {
            string textId = text.StartsWith("sotor_", StringComparison.Ordinal) ? text : V(text);
            ConversationSentence.OnConditionDelegate chosen = () =>
            {
                if (condition != null && !condition()) return false;
                _lastSpeaker = speaker?.Invoke();
                return true;
            };
            var line = s.AddDialogLine(G + "_" + id, input, output, SotorText.Get(textId), chosen, consequence, priority);
            if (line == null || speaker == null) return;
            line.IsSpeaker = a => Is(a, speaker());

            Func<Agent> to = SotorTalkListeners.For(text);
            line.IsListener = a => SotorTalkListeners.IsListener(a, to, speaker);
        }

        private static void Run(CampaignGameStarter s, string key, string input, string output, ConversationSentence.OnConditionDelegate condition,
            ConversationSentence.OnConsequenceDelegate consequence, int priority, params (Func<Agent> who, string text)[] lines)
        {
            for (int i = 0; i < lines.Length; i++)
            {
                string from = i == 0 ? input : G + "_" + key + "_" + i;
                string to = i == lines.Length - 1 ? output : G + "_" + key + "_" + (i + 1);
                Say(s, key + "_l" + i, from, to, lines[i].text, lines[i].who, i == 0 ? condition : null, i == lines.Length - 1 ? consequence : null,
                    i == 0 ? priority : P);
            }
        }

        private static void Opt(CampaignGameStarter s, string id, string input, string output, string text,
            ConversationSentence.OnConditionDelegate condition = null, ConversationSentence.OnConsequenceDelegate consequence = null, int priority = 100)
        {
            string textId = text.StartsWith("sotor_", StringComparison.Ordinal) ? text : V(text);
            ConversationSentence.OnConsequenceDelegate chose = () =>
            {
                _lastSpeaker = null;
                consequence?.Invoke();
            };
            var line = s.AddPlayerLine(G + "_" + id, input, output, SotorText.Get(textId), condition, chose, priority);
            if (line != null) line.IsListener = a => Is(a, _lastSpeaker ?? Opened as Agent);
        }

        private static void Ask(CampaignGameStarter s, string id, string input, string output, string text, Func<bool> only = null, int priority = 100)
        {
            Opt(s, id, input, output, text, () => NotAsked(id) && (only == null || only()), () => Asked(id), priority);
        }

        public static void Add(CampaignGameStarter s)
        {
            AddGraveyard(s);
            AddHouseElder(s);
            AddRowan(s);
            AddDinner(s);
            AddDragonBlood(s);
            AddCountess(s);
            AddReport(s);
            AddFallback(s);

            TryAdd("SOTOR.CampaignBehaviors.SotorBloodKissBehavior", "AddPathDialogs", s);
            TryAdd("SOTOR.CampaignBehaviors.SotorHunterHideout", "Add", s);
            TryAdd("SOTOR.CampaignBehaviors.SotorBloodKeep", "Add", s);
            TryAdd("SOTOR.CampaignBehaviors.SotorBloodKeepDialogs", "Add", s);
        }

        private static void TryAdd(string typeName, string method, CampaignGameStarter s)
        {
            try
            {
                var t = typeof(SotorBloodPathDialogs).Assembly.GetType(typeName);
                var m = t?.GetMethod(method, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null, new[] { typeof(CampaignGameStarter) }, null);
                if (m == null) return;
                m.Invoke(null, new object[] { s });
                SotorLog.Info($"Path of Blood: talks added from {typeName}.{method}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Path of Blood: {typeName}.{method} failed ({ex.GetType().Name}): {ex.InnerException?.Message ?? ex.Message}");
            }
        }

        private static bool AtGraveyard => !InHouse && SotorBloodKeepWalk.Current == null
                                           && Mission.Current?.GetMissionBehavior<SotorMythicBaseMission>() != null;

        private static void AddGraveyard(CampaignGameStarter s)
        {

            Run(s, "meet", "start", G + "_meet_ch", () => IsElder && AtGraveyard && B != null && B.Path == SotorPath.Vampire
                                                            && B.Step == SotorPathStep.Called && Begin(), null, P,
                (null, "s1_the_meeting_1"), (null, "s1_the_meeting_2"), (null, "s1_the_meeting_3"));

            Opt(s, "meet_a", G + "_meet_ch", G + "_meet_a", "s1_the_meeting_opt_a", null, null, 102);

            Say(s, "meet_a_r", G + "_meet_a", Close, "s1_the_meeting_4", null, null,
                () => Campaign.Current.ConversationManager.ConversationEndOneShot += AbilitySystem.Missions.SotorMythicBaseMission.BloodKiss);

            Opt(s, "meet_b", G + "_meet_ch", G + "_meet_b", "s1_the_meeting_opt_b", null, null, 101);
            Say(s, "meet_b_r", G + "_meet_b", G + "_meet_b_ch", "s1_the_meeting_5");
            Opt(s, "meet_b1", G + "_meet_b_ch", G + "_meet_b1", "s1_the_meeting_opt_b1", null, null, 101);

            Say(s, "meet_b1_r", G + "_meet_b1", Close, "s1_the_meeting_6", null, null,
                () => Campaign.Current.ConversationManager.ConversationEndOneShot += () => SotorMentorDuel.FirstMeeting(SotorPath.Vampire));
            Opt(s, "meet_b2", G + "_meet_b_ch", G + "_meet_b2", "s1_the_meeting_opt_b2", null, null, 100);
            Say(s, "meet_b2_r", G + "_meet_b2", G + "_meet_ch", "s1_the_meeting_7");

            Opt(s, "meet_c", G + "_meet_ch", G + "_meet_c", "s1_the_meeting_opt_c", null, null, 100);
            Say(s, "meet_c_r", G + "_meet_c", G + "_meet_c_ch", "s1_the_meeting_8");
            Opt(s, "meet_c1", G + "_meet_c_ch", G + "_meet_c1", "s1_the_meeting_opt_c1", null, null, 101);
            Say(s, "meet_c1_r", G + "_meet_c1", Close, "s1_the_meeting_9", null, null,
                () => Campaign.Current.ConversationManager.ConversationEndOneShot += () => SotorMentorDuel.FirstMeeting(SotorPath.Vampire));
            Opt(s, "meet_c2", G + "_meet_c_ch", G + "_meet_c2", "s1_the_meeting_opt_c2", null, null, 100);
            Say(s, "meet_c2_r", G + "_meet_c2", G + "_meet_ch", "s1_the_meeting_10");

            Run(s, "waking", "start", Close, () => IsElder && AtGraveyard && SotorBloodPath.OnPath && B.Step == SotorPathStep.Accepted
                                                     && SotorBloodPath.Step < SotorBloodPath.Waking && Begin(),
                () =>
                {
                    B.SetValue(SotorMythicPathBehavior.KFed, 0);
                    SotorBloodPath.SetStep(SotorBloodPath.Waking);
                    SotorBloodPathFlow.Notice("sotor_vp2_goal_feed");
                }, P,
                (null, "s2_waking_1"), (null, "s2_waking_2"), (null, "s2_waking_3"));

            Say(s, "feast_wait", "start", Close, "s2_still_at_it_1", null,
                () => IsElder && AtGraveyard && SotorBloodPath.Step == SotorBloodPath.Waking && Fed < SotorBloodPath.PrisonersNeeded && Begin());

            Run(s, "feast_done", "start", Close, () => IsElder && AtGraveyard && SotorBloodPath.Step == SotorBloodPath.Waking
                                                         && Fed >= SotorBloodPath.PrisonersNeeded && Begin(),
                () =>
                {
                    SotorBloodPath.SetStep(SotorBloodPath.FeastDone);
                    SotorBloodPathFlow.Notice("sotor_vp2_house_known");
                }, P,
                (null, "s2_feast_done_1"), (null, "s2_feast_done_2"), (null, "s2_feast_done_3"));

            Say(s, "feast_again", "start", Close, "s2_feast_done_4", null,
                () => IsElder && AtGraveyard && SotorBloodPath.AtLeast(SotorBloodPath.FeastDone) && Begin(), null, P - 2);
        }

        private static int Fed => B?.Get(SotorMythicPathBehavior.KFed) ?? 0;

        private static void AddHouseElder(CampaignGameStarter s)
        {

            Run(s, "house", "start", G + "_house_ch", () => IsElder && InHouse && SotorBloodPath.Step == SotorBloodPath.FeastDone && Begin() && Join(H.RowanAgent),
                null, P + 2,
                (E, "s3_the_house_1"), (R, "s3_the_house_2"), (E, "s3_the_house_3"), (E, "s3_the_house_4"));

            Opt(s, "house_a", G + "_house_ch", G + "_house_a", "s3_the_house_opt_a", null, null, 103);
            Run(s, "house_a", G + "_house_a", G + "_house_a_ch", null, null, P,
                (E, "s3_the_house_5"), (E, "s3_the_house_6"), (E, "s3_the_house_7"), (R, "s3_the_house_8"), (E, "s3_the_house_9"));
            Opt(s, "house_a1", G + "_house_a_ch", Close, "s3_the_house_opt_a1", null, () =>
            {

                SotorBloodPath.Set(SotorBloodPath.KLordsTurned, 0);
                SotorBloodPath.SetStep(SotorBloodPath.House);
                SotorBloodPathFlow.Notice("sotor_vp2_goal_lords");

                H.RowanToDummy();
            }, 101);
            Opt(s, "house_a2", G + "_house_a_ch", G + "_house_a2", "s3_the_house_opt_a2", () => NotAsked("house_a2"), () => Asked("house_a2"), 100);
            Say(s, "house_a2_r", G + "_house_a2", G + "_house_a_ch", "s3_the_house_10", E);
            Ask(s, "house_b", G + "_house_ch", G + "_house_b", "s3_the_house_opt_b", null, 104);
            Run(s, "house_b", G + "_house_b", G + "_house_ch", null, null, P, (E, "s3_the_house_11"), (R, "s3_the_house_12"));

            Opt(s, "house_c", G + "_house_a_ch", G + "_house_c", "s3_the_house_opt_c", () => NotAsked("house_c"), () => Asked("house_c"), 99);
            Run(s, "house_c", G + "_house_c", G + "_house_a_ch", null, null, P, (E, "s3_the_house_13"), (E, "s3_the_house_14"));

            Opt(s, "house_nm", G + "_house_ch", G + "_house_nm", "s3_rowan_s_challenge_opt_c6", null, () => SotorBloodPath.SetFlag(KHouseLeft), 90);
            Say(s, "house_nm_r", G + "_house_nm", Close, "sotor_vp2_elder_house_nm", E);
            Say(s, "house_back", "start", G + "_house_ch", "sotor_vp2_elder_house_back", E,
                () => IsElder && InHouse && SotorBloodPath.Step == SotorBloodPath.FeastDone && SotorBloodPath.Flag(KHouseLeft)
                      && Begin() && Join(H.RowanAgent), null, P + 3);

            Say(s, "five", "start", Close, "s4_five_recruited_1", null,
                () => IsElder && InHouse && SotorBloodPath.Step == SotorBloodPath.House && SotorBloodPath.LordsCounted >= SotorBloodPath.LordsNeeded && Begin(),
                () =>
                {
                    SotorBloodPath.SetStep(SotorBloodPath.FiveRecruited);
                    Campaign.Current.ConversationManager.ConversationEndOneShot += H.SetTheTable;
                }, P + 3);

            s.AddDialogLine(G + "_later", "start", G + "_later_ch", "{SOTOR_BP_LINE}",
                () =>
                {
                    if (!(IsElder && InHouse && SotorBloodPath.Step == SotorBloodPath.House && SotorBloodPath.LordsCounted < SotorBloodPath.LordsNeeded)) return false;
                    Begin();
                    string[] openers = { "s3_the_elder_later_1", "s4_still_at_it_1", "s4_still_at_it_2" };
                    SetLine(V(openers[MBRandom.RandomInt(openers.Length)]));
                    return true;
                }, null, P + 1);

            string later = G + "_later_ch", order = G + "_later_order";
            string[] orderKeys = { "later_b", "later_d" };
            bool OrderLeft() => orderKeys.Any(NotAsked);
            Opt(s, "later_a", later, G + "_later_a", "s3_the_elder_later_opt_a", () => NotAsked("later_a") || OrderLeft(), () => Asked("later_a"), 104);
            Say(s, "later_a_r", G + "_later_a", order, "s3_the_elder_later_2", null, () => OrderLeft(), null, P + 1);
            Say(s, "later_a_r_up", G + "_later_a", later, "s3_the_elder_later_2");
            Ask(s, "later_d", order, G + "_later_d", "s3_the_elder_later_opt_d", null, 103);
            Say(s, "later_d_r", G + "_later_d", order, "s3_the_elder_later_3", null, () => OrderLeft(), null, P + 1);
            Say(s, "later_d_r_up", G + "_later_d", later, "s3_the_elder_later_3");
            Ask(s, "later_b", order, G + "_later_b", "s3_the_elder_later_opt_b", null, 102);
            Say(s, "later_b_r", G + "_later_b", order, "s3_the_elder_later_4", null, () => OrderLeft(), null, P + 1);
            Say(s, "later_b_r_up", G + "_later_b", later, "s3_the_elder_later_4");
            Opt(s, "later_order_up", order, G + "_later_up", "s3_rowan_s_challenge_opt_c6", null, null, 90);
            Say(s, "later_up_r", G + "_later_up", later, "sotor_vp2_elder_what_more");
            Ask(s, "later_c", later, G + "_later_c", "s3_the_elder_later_opt_c", null, 102);
            Say(s, "later_c_r", G + "_later_c", later, "s3_the_elder_later_5");
            Opt(s, "later_e", later, Close, "s3_the_elder_later_opt_e", null, null, 99);

            Say(s, "dinner_wait", "start", Close, "s4_five_recruited_1", null,
                () => IsElder && InHouse && SotorBloodPath.Step == SotorBloodPath.FiveRecruited && !H.DinnerSet && Begin(), null, P);
        }

        private static void SetLine(string id) => MBTextManager.SetTextVariable("SOTOR_BP_LINE", SotorText.GetObject(id));

        private static void AddRowan(CampaignGameStarter s)
        {

            Run(s, "rowan_first", "start", G + "_rowan_ch",
                () => IsRowan && InHouse && SotorBloodPath.Step >= SotorBloodPath.House && SotorBloodPath.Step < SotorBloodPath.FiveRecruited
                      && !SotorBloodPath.Flag(KRowanMet) && Begin(),

                () => { SotorBloodPath.SetFlag(KRowanMet); SotorHunterHideout.MeetRowan(); _rowanFirst = true; }, P + 1,

                (null, "sotor_vp2_rowan_intro"), (null, "s3_rowan_s_challenge_2"));

            s.AddDialogLine(G + "_rowan_news", "start", G + "_rowan_offer", "{SOTOR_BP_LINE}",
                () =>
                {
                    if (!RowanLaterTalk) return false;
                    int said = SotorBloodPath.Get(KRowanNews);
                    if (said >= RowanNewsLines || SotorBloodPath.NowHours < SotorBloodPath.Get(KRowanNewsAt)) return false;
                    Begin();
                    SetLine(V("s3_rowan_comes_up_empty_" + (said + 1)));
                    return true;
                },
                () =>
                {
                    SotorBloodPath.Add(KRowanNews, 1);
                    SotorBloodPath.Set(KRowanNewsAt, (int)Math.Ceiling(SotorBloodPath.NowHours + 24f));
                }, P + 1);
            s.AddDialogLine(G + "_rowan_offer", G + "_rowan_offer", G + "_rowan_ch", "{SOTOR_BP_LINE}",
                () => { SetLine(RowanSparAgain()); return true; }, null, P);
            s.AddDialogLine(G + "_rowan_again", "start", G + "_rowan_ch", "{SOTOR_BP_LINE}",
                () =>
                {
                    if (!RowanLaterTalk) return false;
                    Begin();
                    SetLine(RowanSparAgain());
                    return true;
                }, null, P);

            Say(s, "rowan_after_won", "start", G + "_rowan_ch", "s3_rowan_s_challenge_4", null,
                () => IsRowan && InHouse && H.SparJustEnded && H.SparPlayerWon && Begin(), () => H.SparJustEnded = false, P + 3);
            Say(s, "rowan_after", "start", G + "_rowan_ch", "sotor_vp2_rowan_spar_won", null,
                () => IsRowan && InHouse && H.SparJustEnded && Begin(), () => H.SparJustEnded = false, P + 2);

            Say(s, "rowan_early", "start", Close, "s3_the_house_2", null,
                () => IsRowan && InHouse && SotorBloodPath.Step == SotorBloodPath.FeastDone && Begin(), null, P);

            Opt(s, "rowan_a", G + "_rowan_ch", G + "_rowan_a", "s3_rowan_s_challenge_opt_a", null, null, 102);
            Say(s, "rowan_a_r", G + "_rowan_a", Close, "s3_rowan_s_challenge_3", null, null,
                () => Campaign.Current.ConversationManager.ConversationEndOneShot += H.StartSpar);

            Opt(s, "rowan_b", G + "_rowan_ch", G + "_rowan_b", "s3_rowan_s_challenge_opt_b", null, null, 100);
            Say(s, "rowan_b_r", G + "_rowan_b", Close, "s3_rowan_s_challenge_5");

            string q = G + "_rowan_q", qFrom = G + "_rowan_qf", qWhy = G + "_rowan_qw", back = G + "_rowan_back", up = G + "_rowan_up";
            string[] top = { "rq_from", "rq_why", "rq_elder" }, fromKeys = { "rq_knight" }, whyKeys = { "rq_human", "rq_sun" };
            bool Left(string[] keys) => keys.Any(NotAsked);
            void Land(string id, string input, string text, string sub, string[] subKeys)
            {
                if (sub != null) Say(s, id + "_sub", input, sub, text, null, () => Left(subKeys), null, P + 2);
                Say(s, id + "_up", input, q, text, null, () => (sub == null || !Left(subKeys)) && Left(top), null, P + 1);
                Say(s, id + "_ch", input, back, text, null, null, null, P);
            }
            void Up(string id, string list)
            {
                Opt(s, id, list, up, "s3_rowan_s_challenge_opt_c6", () => Left(top), null, 90);
                Opt(s, id + "_ch", list, back, "s3_rowan_s_challenge_opt_c6", () => !Left(top), null, 90);
            }
            Opt(s, "rowan_c", G + "_rowan_ch", G + "_rowan_c", "s3_rowan_s_challenge_opt_c", null,
                () => { _asked.RemoveWhere(k => k.StartsWith("rq_", StringComparison.Ordinal)); }, 101);
            Say(s, "rowan_c_r", G + "_rowan_c", q, "s3_rowan_s_challenge_6");

            Ask(s, "rq_from", q, G + "_rowan_from", "s3_rowan_s_challenge_opt_c1", null, 105);
            Say(s, "rowan_from_r", G + "_rowan_from", G + "_rowan_from2", "s3_rowan_s_challenge_7");
            Land("rowan_from_r2", G + "_rowan_from2", "s3_rowan_s_challenge_8", qFrom, fromKeys);
            Ask(s, "rq_knight", qFrom, G + "_rowan_knight", "s3_rowan_s_challenge_opt_c5", null, 101);
            Land("rowan_knight_r", G + "_rowan_knight", "s3_rowan_s_challenge_12", qFrom, fromKeys);
            Up("rowan_qf_up", qFrom);

            Ask(s, "rq_why", q, G + "_rowan_why", "sotor_vp2_rowan_why_opt", null, 104);
            Land("rowan_why_r", G + "_rowan_why", "s3_rowan_s_challenge_1", qWhy, whyKeys);
            Ask(s, "rq_human", qWhy, G + "_rowan_human", "s3_rowan_s_challenge_opt_c2", null, 102);
            Land("rowan_human_r", G + "_rowan_human", "s3_rowan_s_challenge_9", qWhy, whyKeys);
            Ask(s, "rq_sun", qWhy, G + "_rowan_sun", "s3_rowan_s_challenge_opt_c3", null, 101);
            Land("rowan_sun_r", G + "_rowan_sun", "s3_rowan_s_challenge_10", qWhy, whyKeys);
            Up("rowan_qw_up", qWhy);

            Ask(s, "rq_elder", q, G + "_rowan_elder", "s3_rowan_s_challenge_opt_c4", null, 103);
            Land("rowan_elder_r", G + "_rowan_elder", "s3_rowan_s_challenge_11", null, null);

            Say(s, "rowan_up_r", up, q, "sotor_vp2_rowan_what_else");

            Opt(s, "rowan_c6", q, back, "s3_rowan_s_challenge_opt_c6", null, null, 99);

            Say(s, "rowan_back_first", back, G + "_rowan_ch", "s3_rowan_s_challenge_2", null, () => _rowanFirst, null, P + 1);
            s.AddDialogLine(G + "_rowan_back_r", back, G + "_rowan_ch", "{SOTOR_BP_LINE}", () => { SetLine(RowanSparAgain()); return true; }, null, P);
            AddRowanAfterRescue(s);
        }

        private static bool RowanBack => IsRowan && InHouse && SotorBloodPath.AtLeast(SotorBloodPath.Freed) && SotorBloodPath.Before(SotorBloodPath.KeepOurs)
                                         && SotorBloodPath.Get(SotorBloodPath.KRowanFate) == SotorBloodPath.RowanJoined;

        private static void AddRowanAfterRescue(CampaignGameStarter s)
        {
            string hub = G + "_rowan2_ch", q = G + "_rowan2_q", k = G + "_rowan2_k", up = G + "_rowan2_up";
            Say(s, "rowan2_open_keep", "start", hub, "sotor_vp2_rowan2_open_keep", null,
                () => RowanBack && KeepPhase && !H.SparJustEnded && Begin(), null, P + 3);
            Say(s, "rowan2_open", "start", hub, "sotor_vp2_rowan2_open", null,
                () => RowanBack && !H.SparJustEnded && Begin(), null, P + 2);

            Say(s, "rowan2_after_won", "start", hub, "s3_rowan_s_challenge_4", null,
                () => RowanBack && H.SparJustEnded && H.SparPlayerWon && Begin(), () => H.SparJustEnded = false, P + 5);
            Say(s, "rowan2_after", "start", hub, "sotor_vp2_rowan_spar_won", null,
                () => RowanBack && H.SparJustEnded && !H.SparPlayerWon && Begin(), () => H.SparJustEnded = false, P + 4);

            Opt(s, "rowan2_a", hub, G + "_rowan2_a", "s3_rowan_s_challenge_opt_a", null, null, 103);
            Say(s, "rowan2_a_r", G + "_rowan2_a", Close, "s3_rowan_s_challenge_3", null, null,
                () => Campaign.Current.ConversationManager.ConversationEndOneShot += H.StartSpar);

            Opt(s, "rowan2_q", hub, G + "_rowan2_q_in", "sotor_vp2_rowan2_p_capture", null, () => _asked.RemoveWhere(x => x.StartsWith("r2q_", StringComparison.Ordinal)), 102);
            Say(s, "rowan2_q_r", G + "_rowan2_q_in", q, "s3_rowan_s_challenge_6");
            Opt(s, "rowan2_k", hub, G + "_rowan2_k_in", "sotor_vp2_rowan2_p_keep", () => KeepPhase, () => _asked.RemoveWhere(x => x.StartsWith("r2k_", StringComparison.Ordinal)), 101);
            Say(s, "rowan2_k_r", G + "_rowan2_k_in", k, "sotor_vp2_rowan2_keep_open");
            Opt(s, "rowan2_b", hub, G + "_rowan2_b", "s3_rowan_s_challenge_opt_b", null, null, 99);
            Say(s, "rowan2_b_r", G + "_rowan2_b", Close, "s3_rowan_s_challenge_5");

            string qc = G + "_rowan2_qc", kr = G + "_rowan2_kr", qUp = G + "_rowan2_qup", kUp = G + "_rowan2_kup";
            string[] qTop = { "r2q_cell", "r2q_caught" }, qcKeys = { "r2q_wanted", "r2q_told" };
            string[] kTop = { "r2k_ready", "r2k_know" }, krKeys = { "r2k_after" };
            bool Left(string[] keys) => keys.Any(NotAsked);
            void Land(string id, string input, string text, string list, string[] listKeys, string sub, string[] subKeys)
            {
                if (sub != null) Say(s, id + "_sub", input, sub, text, null, () => Left(subKeys), null, P + 2);
                Say(s, id + "_list", input, list, text, null, () => (sub == null || !Left(subKeys)) && Left(listKeys), null, P + 1);
                Say(s, id + "_hub", input, hub, text, null, null, null, P);
            }
            void Up(string id, string list, string upToken, string[] parentKeys)
            {
                Opt(s, id, list, upToken, "s3_rowan_s_challenge_opt_c6", () => Left(parentKeys), null, 90);
                Opt(s, id + "_hub", list, up, "s3_rowan_s_challenge_opt_c6", () => !Left(parentKeys), null, 90);
            }

            Ask(s, "r2q_cell", q, G + "_r2q_cell", "sotor_vp2_rowan2_p_cell", null, 104);
            Land("r2q_cell_r", G + "_r2q_cell", "sotor_vp2_rowan2_cell", q, qTop, null, null);
            Ask(s, "r2q_caught", q, G + "_r2q_caught", "sotor_vp2_rowan2_p_caught", null, 103);

            Say(s, "r2q_caught_r1", G + "_r2q_caught", G + "_r2q_caught2", "sotor_vp2_rowan2_caught");
            Land("r2q_caught_r", G + "_r2q_caught2", "sotor_vp2_rowan2_caught_2", q, qTop, qc, qcKeys);
            Ask(s, "r2q_wanted", qc, G + "_r2q_wanted", "sotor_vp2_rowan2_p_wanted", null, 102);
            Land("r2q_wanted_r", G + "_r2q_wanted", "sotor_vp2_rowan2_wanted", q, qTop, qc, qcKeys);
            Ask(s, "r2q_told", qc, G + "_r2q_told", "sotor_vp2_rowan2_p_told", null, 101);
            Land("r2q_told_r", G + "_r2q_told", "sotor_vp2_rowan2_told", q, qTop, qc, qcKeys);
            Up("r2qc_up", qc, qUp, qTop);
            Opt(s, "r2q_up", q, up, "s3_rowan_s_challenge_opt_c6", null, null, 90);
            Say(s, "rowan2_qup_r", qUp, q, "sotor_vp2_rowan_what_else");

            Ask(s, "r2k_ready", k, G + "_r2k_ready", "sotor_vp2_rowan2_p_ready", null, 104);
            Land("r2k_ready_r", G + "_r2k_ready", "sotor_vp2_rowan2_ready", k, kTop, kr, krKeys);
            Ask(s, "r2k_after", kr, G + "_r2k_after", "sotor_vp2_rowan2_p_after", null, 102);
            Land("r2k_after_r", G + "_r2k_after", "sotor_vp2_rowan2_after", k, kTop, kr, krKeys);
            Up("r2kr_up", kr, kUp, kTop);
            Ask(s, "r2k_know", k, G + "_r2k_know", "sotor_vp2_rowan2_p_know", null, 103);
            Land("r2k_know_r", G + "_r2k_know", "sotor_vp2_rowan2_know", k, kTop, null, null);
            Opt(s, "r2k_up", k, up, "s3_rowan_s_challenge_opt_c6", null, null, 90);
            Say(s, "rowan2_kup_r", kUp, k, "sotor_vp2_rowan_what_else");

            Say(s, "rowan2_up_r", up, hub, "sotor_vp2_rowan_what_else");
        }

        private static bool RowanLaterTalk => IsRowan && InHouse && SotorBloodPath.Step >= SotorBloodPath.House
                                              && SotorBloodPath.Step < SotorBloodPath.FiveRecruited && SotorBloodPath.Flag(KRowanMet) && !H.SparJustEnded;
        private const string KRowanNews = "bp_rowan_news", KRowanNewsAt = "bp_rowan_news_at";
        private const int RowanNewsLines = 3, RowanSparAgainLines = 2;

        private static bool _rowanFirst;

        private static string RowanSparAgain() => "sotor_vp2_rowan_spar_again_" + (1 + MBRandom.RandomInt(RowanSparAgainLines));

        internal const string KRowanMet = "bp_rowan_met";
        private const string KS5Heard = "bp_s5_heard";

        private const string KHouseLeft = "bp_house_left";

        private static void AddDinner(CampaignGameStarter s)
        {

            Run(s, "arrival", "start", G + "_arrival_ch",
                () => IsElder && InHouse && SotorBloodPath.Step == SotorBloodPath.FiveRecruited && H.DinnerSet && Begin()
                      && Join(H.AnyLord, H.CountessAgent, H.RowanAgent),
                null, P + 4,
                (E, "s5_arrival_1"), (L, "s5_arrival_2"), (E, "s5_arrival_3"), (C, "s5_arrival_4"), (E, "s5_arrival_5"), (C, "s5_arrival_6"), (C, "s5_arrival_7"));
            Opt(s, "arrival_a", G + "_arrival_ch", G + "_arrival_a", "s5_arrival_opt_a", null, null, 101);
            Say(s, "arrival_a_r", G + "_arrival_a", G + "_arrival_after", "s5_arrival_8", C);
            Opt(s, "arrival_b", G + "_arrival_ch", G + "_arrival_b", "s5_arrival_opt_b", null, null, 100);
            Say(s, "arrival_b_r", G + "_arrival_b", G + "_arrival_after", "s5_arrival_9", C);
            Run(s, "arrival_after", G + "_arrival_after", Close, null, () =>
                {
                    SotorBloodPath.SetStep(SotorBloodPath.Dinner);
                    SotorMentorHeroes.Countess()?.SetHasMet();

                    H.CountessToCouch();
                }, P,
                (C, "s5_arrival_10"), (C, "s5_arrival_11"), (E, "s5_arrival_12"),
                (E, "s5_the_toast_1"), (E, "s5_the_toast_2"), (L, "s5_the_toast_3"), (C, "s5_the_toast_4"));

            Run(s, "m_elder", "start", G + "_m_elder_ch", () => IsElder && InHouse && SotorBloodPath.Step == SotorBloodPath.Dinner
                                                               && !SotorBloodPath.Flag(SotorBloodPath.KMistGiven) && Begin(), null, P + 1,
                (null, "s5_mingling_the_elder_1"));
            Opt(s, "m_elder_a", G + "_m_elder_ch", G + "_m_elder_a", "s5_mingling_the_elder_opt_a", null, null, 102);
            Run(s, "m_elder_a", G + "_m_elder_a", G + "_m_elder_gift", null, null, P, (null, "s5_mingling_the_elder_2"), (null, "s5_mingling_the_elder_3"));
            Opt(s, "m_elder_b", G + "_m_elder_ch", G + "_m_elder_b", "s5_mingling_the_elder_opt_b", null, null, 101);
            Run(s, "m_elder_b", G + "_m_elder_b", G + "_m_elder_gift", null, null, P, (null, "s5_mingling_the_elder_4"), (null, "s5_mingling_the_elder_5"));
            Opt(s, "m_elder_c", G + "_m_elder_ch", G + "_m_elder_c", "s5_mingling_the_elder_opt_c", null, null, 100);
            Run(s, "m_elder_c", G + "_m_elder_c", G + "_m_elder_gift", null, null, P, (null, "s5_mingling_the_elder_6"), (null, "s5_mingling_the_elder_7"));
            Run(s, "m_elder_gift", G + "_m_elder_gift", Close, null, GiveMistForm, P,
                (null, "s5_mingling_the_elder_8"), (null, "s5_mingling_the_elder_9"));

            Say(s, "m_elder_wait", "start", Close, "s5_mingling_the_elder_9", null,
                () => IsElder && InHouse && SotorBloodPath.Step == SotorBloodPath.Dinner && SotorBloodPath.Flag(SotorBloodPath.KMistGiven)
                      && !SotorBloodPath.Flag(SotorBloodPath.KMistUsed) && Begin(), null, P + 1);

            Say(s, "m_elder_after", "start", G + "_m_elder_de", "s5_mingling_the_elder_10", null,
                () => IsElder && InHouse && SotorBloodPath.Step == SotorBloodPath.Dinner && SotorBloodPath.Flag(SotorBloodPath.KMistUsed) && Begin(), null, P + 1);
            Ask(s, "m_elder_d", G + "_m_elder_de", G + "_m_elder_d", "s5_mingling_the_elder_opt_d", null, 101);
            Run(s, "m_elder_d", G + "_m_elder_d", G + "_m_elder_de", null, null, P, (null, "s5_mingling_the_elder_11"), (null, "s5_mingling_the_elder_12"));
            Opt(s, "m_elder_e", G + "_m_elder_de", G + "_m_elder_e", "s5_mingling_the_elder_opt_e", null, null, 100);
            Say(s, "m_elder_e_r", G + "_m_elder_e", G + "_m_elder_e_ch", "s5_mingling_the_elder_13");
            Opt(s, "m_elder_e1", G + "_m_elder_e_ch", Close, "s5_mingling_the_elder_opt_e1", null,
                () => Campaign.Current.ConversationManager.ConversationEndOneShot += H.EndTheDinner, 101);
            Opt(s, "m_elder_e2", G + "_m_elder_e_ch", G + "_m_elder_e2", "s5_mingling_the_elder_opt_e2", null, null, 100);
            Say(s, "m_elder_e2_r", G + "_m_elder_e2", Close, "s5_mingling_the_elder_14");

            Opt(s, "m_elder_nm", G + "_m_elder_de", G + "_m_elder_nm", "s3_rowan_s_challenge_opt_c6", null, null, 90);
            Say(s, "m_elder_nm_r", G + "_m_elder_nm", Close, "sotor_vp2_elder_dinner_nm");

            Run(s, "m_countess", "start", G + "_m_countess_ch", () => IsCountess && InHouse && SotorBloodPath.Step == SotorBloodPath.Dinner
                                                                       && !SotorBloodPath.Flag(SotorBloodPath.KCountessMet) && Begin(),
                () => SotorBloodPath.SetFlag(SotorBloodPath.KCountessMet), P + 1, (null, "s5_mingling_the_countess_1"));
            Ask(s, "m_countess_a", G + "_m_countess_ch", G + "_m_countess_a", "s5_mingling_the_countess_opt_a", null, 103);
            Say(s, "m_countess_a_r", G + "_m_countess_a", G + "_m_countess_ch", "s5_mingling_the_countess_2");
            Ask(s, "m_countess_b", G + "_m_countess_ch", G + "_m_countess_b", "s5_mingling_the_countess_opt_b", null, 102);
            Say(s, "m_countess_b_r", G + "_m_countess_b", G + "_m_countess_ch", "s5_mingling_the_countess_3");
            Ask(s, "m_countess_c", G + "_m_countess_ch", G + "_m_countess_c", "s5_mingling_the_countess_opt_c", null, 101);
            Say(s, "m_countess_c_r", G + "_m_countess_c", G + "_m_countess_ch", "s5_mingling_the_countess_4");
            Opt(s, "m_countess_d", G + "_m_countess_ch", G + "_m_countess_d", "s5_mingling_the_countess_opt_d", null, null, 99);
            Say(s, "m_countess_d_r", G + "_m_countess_d", Close, "s5_mingling_the_countess_5");

            Say(s, "m_rowan", "start", G + "_m_rowan_ch", "s5_mingling_rowan_1", null,
                () => IsRowan && InHouse && SotorBloodPath.Step == SotorBloodPath.Dinner && Begin(), null, P + 1);
            Ask(s, "m_rowan_a", G + "_m_rowan_ch", G + "_m_rowan_a", "s5_mingling_rowan_opt_a", null, 103);
            Say(s, "m_rowan_a_r", G + "_m_rowan_a", G + "_m_rowan_ch", "s5_mingling_rowan_2");
            Ask(s, "m_rowan_b", G + "_m_rowan_ch", G + "_m_rowan_b", "s5_mingling_rowan_opt_b", null, 102);
            Say(s, "m_rowan_b_r", G + "_m_rowan_b", G + "_m_rowan_ch", "s5_mingling_rowan_3");
            Ask(s, "m_rowan_c", G + "_m_rowan_ch", G + "_m_rowan_c", "s5_mingling_rowan_opt_c", null, 101);
            Say(s, "m_rowan_c_r", G + "_m_rowan_c", G + "_m_rowan_ch", "s5_mingling_rowan_4");
            Opt(s, "m_rowan_d", G + "_m_rowan_ch", G + "_m_rowan_d", "s5_mingling_rowan_opt_d", null, null, 99);
            Say(s, "m_rowan_d_r", G + "_m_rowan_d", Close, "s5_mingling_rowan_5");

            s.AddDialogLine(G + "_m_lord", "start", Close, "{SOTOR_BP_LINE}",
                () =>
                {
                    if (!(IsDinnerLord && InHouse && (SotorBloodPath.Step == SotorBloodPath.Dinner || SotorBloodPath.Step == SotorBloodPath.FiveRecruited))) return false;
                    Begin();
                    SetLine(LordPartyLines[NextLordLine()]);
                    return true;
                }, null, P + 5);
        }

        private static readonly string[] LordPartyLines = Enumerable.Range(1, 9).Select(i => "sotor_vp_s5_mingling_a_lord_" + i)
            .Concat(Enumerable.Range(1, 11).Select(i => "sotor_vp2_lord_party_" + i)).ToArray();
        private static int _lastLordLine = -1;
        private static readonly List<int> _lordDeck = new List<int>();

        private static int NextLordLine()
        {
            if (_lordDeck.Count == 0)
            {
                _lordDeck.AddRange(Enumerable.Range(0, LordPartyLines.Length).OrderBy(_ => MBRandom.RandomFloat));
                if (_lordDeck.Count > 1 && _lordDeck[0] == _lastLordLine)
                {
                    _lordDeck.RemoveAt(0);
                    _lordDeck.Add(_lastLordLine);
                }
            }
            int pick = _lordDeck[0];
            _lordDeck.RemoveAt(0);
            _lastLordLine = pick;
            return pick;
        }

        private static void GiveMistForm()
        {
            SotorBloodPath.SetFlag(SotorBloodPath.KMistGiven);
            SotorMentorDialogs.AnnouncePowerNow(AbilitySystem.SotorPowers.MistForm);

            Hero main = Hero.MainHero;
            if (main != null)
            {
                var picks = new List<string> { AbilitySystem.SotorPowers.MistForm };
                foreach (string p in AbilitySystem.SotorPowers.Stored(main))
                    if (!picks.Contains(p) && p != AbilitySystem.SotorPowers.Conduit) picks.Add(p);
                AbilitySystem.SotorPowers.Set(main, picks);
            }
            Campaign.Current.ConversationManager.ConversationEndOneShot += H.BeginMistDemo;
        }

        private static int Vials => SotorPhylactery.CountInPacks(SotorPhylactery.DragonBloodId);

        internal static bool DragonBloodReady => SotorBloodPath.Step == SotorBloodPath.DragonBlood && SotorBloodPath.Flag(KS5Heard)
                                                 && Vials >= SotorBloodPath.VialsNeeded;

        private static bool VialsDueNow => H.VialsDue && Vials >= SotorBloodPath.VialsNeeded;

        private static void BloodQuestions(CampaignGameStarter s, string key, string top)
        {
            string use = G + "_" + key + "_use";
            string[] useKeys = { key + "_a", key + "_d" };
            bool UseLeft() => useKeys.Any(NotAsked);
            string T(string part) => G + "_" + key + "_" + part;
            Opt(s, key + "_b", top, T("b"), "s6_stage_5_set_out_opt_b", () => NotAsked(key + "_b") || UseLeft(), () => Asked(key + "_b"), 104);
            Say(s, key + "_b_r", T("b"), use, "s6_stage_5_set_out_1", null, () => UseLeft(), null, P + 1);
            Say(s, key + "_b_r_up", T("b"), top, "s6_stage_5_set_out_1");
            Ask(s, key + "_a", use, T("a"), "s6_stage_5_set_out_opt_a", null, 103);
            Say(s, key + "_a_r", T("a"), use, "s6_stage_5_set_out_2", null, () => UseLeft(), null, P + 1);
            Say(s, key + "_a_r_up", T("a"), top, "s6_stage_5_set_out_2");
            Ask(s, key + "_d", use, T("d"), "s6_stage_5_set_out_opt_d", null, 102);
            Say(s, key + "_d_r", T("d"), use, "s6_stage_5_set_out_3", null, () => UseLeft(), null, P + 1);
            Say(s, key + "_d_r_up", T("d"), top, "s6_stage_5_set_out_3");
            Opt(s, key + "_use_up", use, T("up"), "s3_rowan_s_challenge_opt_c6", null, null, 90);
            Say(s, key + "_up_r", T("up"), top, "sotor_vp2_elder_what_more");
            Ask(s, key + "_c", top, T("c"), "s6_stage_5_set_out_opt_c", null, 103);
            Run(s, key + "_c", T("c"), top, null, null, P, (null, "s6_stage_5_set_out_4"), (null, "s6_stage_5_set_out_5"));
        }

        private static void AddDragonBlood(CampaignGameStarter s)
        {

            string top = G + "_s5_ch";
            Run(s, "s5", "start", top, () => IsElder && InHouse
                                             && (SotorBloodPath.Step == SotorBloodPath.NightOver
                                                 || (SotorBloodPath.Step == SotorBloodPath.DragonBlood && !SotorBloodPath.Flag(KS5Heard)))
                                             && Begin(), null, P + 2,
                (null, "s6_stage_5_set_out_6"), (null, "s6_stage_5_set_out_7"));
            BloodQuestions(s, "s5", top);
            Opt(s, "s5_e", top, Close, "s6_stage_5_set_out_opt_e", null, () =>
            {
                SotorBloodPath.SetFlag(KS5Heard);
                SotorBloodPath.SetStep(SotorBloodPath.DragonBlood);
                SotorBloodPathFlow.Notice("sotor_vp2_goal_blood");
            }, 99);

            Say(s, "s5_wait", "start", G + "_s5_wait_ch", "s6_still_at_it_1", null,
                () => IsElder && InHouse && SotorBloodPath.Step == SotorBloodPath.DragonBlood && SotorBloodPath.Flag(KS5Heard)
                      && !VialsDueNow && Begin(), null, P + 1);
            BloodQuestions(s, "s5w", G + "_s5_wait_ch");
            Ask(s, "s5_wait_a", G + "_s5_wait_ch", G + "_s5_wait_a", "s6_still_at_it_opt_a", null, 101);
            Say(s, "s5_wait_a_r", G + "_s5_wait_a", G + "_s5_wait_ch", "s6_still_at_it_2");
            Opt(s, "s5_wait_b", G + "_s5_wait_ch", Close, "s6_still_at_it_opt_b", null, null, 99);

            Run(s, "db", "start", G + "_db_ch", () => IsElder && InHouse && SotorBloodPath.Step == SotorBloodPath.DragonBlood && SotorBloodPath.Flag(KS5Heard)
                                                     && VialsDueNow && Here(H.CountessAgent) && Begin() && Join(H.CountessAgent),
                () => SotorPhylactery.TakeFromPacks(SotorPhylactery.DragonBloodId, SotorBloodPath.VialsNeeded), P + 3,
                (E, "s6_dragon_blood_done_1"), (C, "s6_dragon_blood_done_2"), (E, "s6_dragon_blood_done_3"), (C, "s6_dragon_blood_done_4"),
                (E, "s6_dragon_blood_done_5"), (C, "s6_dragon_blood_done_6"));
            Opt(s, "db_a", G + "_db_ch", G + "_db_a", "s6_dragon_blood_done_opt_a", null, null, 104);

            Opt(s, "db_a2", G + "_db_ch", G + "_db_a", "sotor_vp2_db_opt_hunters", null, null, 103);
            Run(s, "db_a", G + "_db_a", Close, null, () =>
                {
                    SotorBloodPath.SetStep(SotorBloodPath.Rescue);
                    SotorBloodPathFlow.MarkHideout();

                    H.CountessToCouch();
                }, P,
                (E, "s6_dragon_blood_done_7"), (C, "s6_dragon_blood_done_8"));
            RowanQuestions(s, "db", G + "_db_ch");

            Say(s, "rescue_wait", "start", G + "_rw_ch", "sotor_vp2_elder_rescue_wait", null,
                () => IsElder && InHouse && SotorBloodPath.Step == SotorBloodPath.Rescue && Begin(), null, P);
            RowanQuestions(s, "rw", G + "_rw_ch");
            Opt(s, "rw_a", G + "_rw_ch", Close, "s6_dragon_blood_done_opt_a", null, null, 99);
            Opt(s, "rw_a2", G + "_rw_ch", Close, "sotor_vp2_rescue_opt_long", null, null, 98);
        }

        private static void RowanQuestions(CampaignGameStarter s, string key, string top)
        {
            string fate = G + "_" + key + "_fate";
            string T(string part) => G + "_" + key + "_" + part;
            bool DeadLeft() => NotAsked(key + "_b");
            ConversationSentence.OnConsequenceDelegate suggested = () => SotorBloodPath.SetFlag(SotorBloodPath.KElderSuggestedKill);
            Ask(s, key + "_c", top, T("c"), "s6_dragon_blood_done_opt_c", null, 103);
            Say(s, key + "_c_r", T("c"), top, "s6_dragon_blood_done_9", E);
            Opt(s, key + "_d", top, T("d"), "s6_dragon_blood_done_opt_d", () => NotAsked(key + "_d") || DeadLeft(), () => Asked(key + "_d"), 102);
            Run(s, key + "_d_on", T("d"), fate, () => DeadLeft(), suggested, P + 1,
                (E, "s6_dragon_blood_done_10"), (E, "s6_dragon_blood_done_11"));
            Run(s, key + "_d_up", T("d"), top, null, suggested, P,
                (E, "s6_dragon_blood_done_10"), (E, "s6_dragon_blood_done_11"));
            Ask(s, key + "_b", fate, T("b"), "s6_dragon_blood_done_opt_b", null, 101);
            Say(s, key + "_b_r", T("b"), top, "s6_dragon_blood_done_12", E);
            Opt(s, key + "_fate_up", fate, T("up"), "s3_rowan_s_challenge_opt_c6", null, null, 90);
            Say(s, key + "_up_r", T("up"), top, "sotor_vp2_elder_what_more", E);
        }

        public const string LessonHub = G + "_cl_hub";
        private const string LessonOpts = G + "_cl_opts";

        private const string KScrollsHeard = "bp_cl_scrolls_heard";

        public const int SpellScrollsPerTier = 30, LoreScrolls = 30;

        private static bool HasScrolls => SotorPhylactery.CountInPacks(SotorPhylactery.ArcaneScrollId) > 0;

        private const string NoLine = "\u0000_sotor_no_line";
        private static bool Written(string id)
        {
            string t = SotorText.Get(id, NoLine);
            return t != NoLine && !string.IsNullOrWhiteSpace(t);
        }

        private static bool PayScrolls(int cost, string what)
        {
            int taken = SotorPhylactery.TakeFromPacks(SotorPhylactery.ArcaneScrollId, cost);
            if (taken < cost)
            {
                SotorLog.Warn($"Path of Blood: only {taken} of {cost} Arcane Scrolls could be taken for {what}; no lesson.");
                return false;
            }
            var paid = SotorText.GetObject("sotor_vp2_cl_paid");
            paid.SetTextVariable("COUNT", cost);
            InformationManager.DisplayMessage(new InformationMessage(paid.ToString()));
            return true;
        }

        private static bool CountessLessonsOpen => SotorBloodPath.Flag(SotorBloodPath.KCountessMet) && SotorBloodPath.AtLeast(SotorBloodPath.Dinner);

        private const string LessonList = G + "_cl_lessons", AskList = G + "_cl_asks", LessonUp = G + "_cl_up", MagicList = G + "_cl_magic_list",
            SkillList = G + "_cl_skill_list";

        private static bool BloodPhase => SotorBloodPath.Step == SotorBloodPath.DragonBlood && SotorBloodPath.Flag(KS5Heard);

        private static bool KeepPhase => SotorBloodPath.AtLeast(SotorBloodPath.Reconvened) && SotorBloodPath.Before(SotorBloodPath.KeepOurs);

        private static bool HasCountessQuestions => BloodPhase || SotorBloodPath.Step == SotorBloodPath.Rescue || KeepPhase;

        private static void AddCountess(CampaignGameStarter s)
        {
            Say(s, "cl_open", "start", LessonOpts, "s6_the_countess_s_lessons_1", null,
                () => IsCountess && InHouse && CountessLessonsOpen && SotorBloodPath.Before(SotorBloodPath.KeepOurs) && Begin(), null, P);

            Say(s, "cl_hub", LessonHub, LessonList, "sotor_vp2_cl_which", null, () => { _asked.RemoveWhere(k => k.StartsWith("cl_", StringComparison.Ordinal)); return true; });

            Opt(s, "cl_top_lessons", LessonOpts, G + "_cl_top_lessons", "s9_the_countess_at_the_keep_opt_d", null, null, 110);
            Say(s, "cl_top_lessons_r", G + "_cl_top_lessons", LessonList, "sotor_vp2_cl_which");

            Opt(s, "cl_top_ask", LessonOpts, G + "_cl_top_ask", "sotor_vp2_cl_p_ask",
                () => HasCountessQuestions && SotorBloodPath.Step != SotorBloodPath.Rescue && !KeepPhase, null, 109);
            Opt(s, "cl_top_rowan", LessonOpts, G + "_cl_top_ask", "sotor_vp2_cl_p_rowan",
                () => SotorBloodPath.Step == SotorBloodPath.Rescue, null, 109);
            Say(s, "cl_top_ask_r", G + "_cl_top_ask", AskList, "sotor_vp2_cl_ask");

            Opt(s, "cl_j", LessonOpts, G + "_cl_j", "s6_the_countess_s_lessons_opt_j", null, null, 90);
            Say(s, "cl_j_r", G + "_cl_j", Close, "s6_the_countess_s_lessons_2");
            Say(s, "cl_up_r", LessonUp, LessonOpts, "sotor_vp2_cl_else");

            Opt(s, "cl_arts", LessonList, G + "_cl_arts", "sotor_vp2_cl_opt_arts", null, null, 110);
            Say(s, "cl_arts_r", G + "_cl_arts", SkillList, "sotor_vp2_cl_magic_r");
            SkillLesson(s, "cl_a", "s6_the_countess_s_lessons_opt_a", "s6_the_countess_s_lessons_3", () => DefaultSkills.Charm, 110, SkillList, null, SpellcraftCap);
            SkillLesson(s, "cl_rog", "sotor_vp2_cl_opt_roguery", "sotor_vp2_cl_roguery_r", () => DefaultSkills.Roguery, 109, SkillList, null, SpellcraftCap);
            Opt(s, "cl_arts_back", SkillList, G + "_cl_arts_up", "s6_the_countess_s_lessons_opt_j", null, null, 90);
            Say(s, "cl_arts_up_r", G + "_cl_arts_up", LessonList, "sotor_vp2_cl_which");
            Opt(s, "cl_magic", LessonList, G + "_cl_magic", "sotor_vp2_cl_opt_magic", null, null, 109);
            Say(s, "cl_magic_r", G + "_cl_magic", MagicList, "sotor_vp2_cl_magic_r");

            Ask(s, "cl_where", LessonList, G + "_cl_where", "sotor_vp2_cl_p_where", () => SotorBloodPath.Flag(KScrollsHeard), 107);
            Say(s, "cl_where_r", G + "_cl_where", LessonList, "sotor_vp2_cl_where");
            Opt(s, "cl_lessons_back", LessonList, LessonUp, "s6_the_countess_s_lessons_opt_j", null, null, 90);

            Opt(s, "cl_c", MagicList, G + "_cl_c", "s6_the_countess_s_lessons_opt_c", null, null, 110);
            CountessList(s, "cl_c", G + "_cl_c", "s6_the_countess_s_lessons_4", AbilitySystem.SotorLores.LoreOfNecromancy);
            SkillLesson(s, "cl_b", "s6_the_countess_s_lessons_opt_b", "s6_the_countess_s_lessons_5", () => AbilitySystem.SotorSkills.Spellcraft, 109, MagicList, "sotor_vp2_cl_spellcraft_ae", SpellcraftCap);
            Opt(s, "cl_dark", MagicList, G + "_cl_dark", "s9_the_countess_at_the_keep_opt_c", () => SotorBloodPath.AtLeast(SotorBloodPath.Knighted), null, 108);
            CountessList(s, "cl_dark", G + "_cl_dark", "s9_the_countess_at_the_keep_5", AbilitySystem.SotorLores.DarkMagic);

            Ask(s, "cl_d", MagicList, G + "_cl_d", "s6_the_countess_s_lessons_opt_d", () => !SotorBloodPath.AtLeast(SotorBloodPath.Ascended), 106);
            Say(s, "cl_d_r", G + "_cl_d", MagicList, "s6_the_countess_s_lessons_6");
            Opt(s, "cl_magic_back", MagicList, G + "_cl_magic_up", "s6_the_countess_s_lessons_opt_j", null, null, 90);
            Say(s, "cl_magic_up_r", G + "_cl_magic_up", LessonList, "sotor_vp2_cl_which");

            Ask(s, "cl_e", AskList, G + "_cl_e", "s6_the_countess_s_lessons_opt_e", () => BloodPhase, 106);
            Say(s, "cl_e_r", G + "_cl_e", AskList, "s6_the_countess_s_lessons_7");
            Ask(s, "cl_f", AskList, G + "_cl_f", "s6_the_countess_s_lessons_opt_f", () => BloodPhase, 105);
            Say(s, "cl_f_r", G + "_cl_f", AskList, "s6_the_countess_s_lessons_8");

            Ask(s, "cl_g", AskList, G + "_cl_g", "s6_the_countess_s_lessons_opt_g", () => SotorBloodPath.Step == SotorBloodPath.Rescue, 104);
            Say(s, "cl_g_r", G + "_cl_g", G + "_cl_g_ch", "s6_the_countess_s_lessons_9");
            Opt(s, "cl_g1", G + "_cl_g_ch", G + "_cl_g1", "s6_the_countess_s_lessons_opt_g1", null, null, 100);
            Say(s, "cl_g1_r", G + "_cl_g1", AskList, "s6_the_countess_s_lessons_10");

            Opt(s, "cl_g_nm", G + "_cl_g_ch", G + "_cl_g_nm", "s6_the_countess_s_lessons_opt_j", null, null, 90);
            Say(s, "cl_g_nm_r", G + "_cl_g_nm", AskList, "sotor_vp2_cl_else");
            Ask(s, "cl_h", AskList, G + "_cl_h", "s6_the_countess_s_lessons_opt_h", () => SotorBloodPath.Step == SotorBloodPath.Rescue, 103);
            Say(s, "cl_h_r", G + "_cl_h", AskList, "s6_the_countess_s_lessons_11");
            Ask(s, "cl_i", AskList, G + "_cl_i", "s6_the_countess_s_lessons_opt_i",
                () => SotorBloodPath.Step == SotorBloodPath.Rescue && SotorBloodPath.Flag(SotorBloodPath.KElderSuggestedKill), 102);
            Say(s, "cl_i_r", G + "_cl_i", AskList, "s6_the_countess_s_lessons_12");
            Opt(s, "cl_asks_back", AskList, LessonUp, "s6_the_countess_s_lessons_opt_j", null, null, 90);

            const string KeepList = G + "_cl_keep", KeepStone = G + "_cl_keep_k", KeepElder = G + "_cl_keep_m", KeepUp = G + "_cl_keep_up";
            string[] keepTop = { "cl_k", "cl_l", "cl_m" };
            bool KLeft(string[] keys) => keys.Any(NotAsked);
            void KLand(string id, string input, string text, string sub, string[] subKeys, ConversationSentence.OnConditionDelegate only = null)
            {
                bool Ok() => only == null || only();
                if (sub != null) Say(s, id + "_sub", input, sub, text, null, () => Ok() && KLeft(subKeys), null, P + 2);
                Say(s, id + "_list", input, KeepList, text, null, () => Ok() && (sub == null || !KLeft(subKeys)) && KLeft(keepTop), null, P + 1);
                Say(s, id + "_top", input, LessonOpts, text, null, () => Ok(), null, P);
            }
            Opt(s, "cl_top_keep", LessonOpts, G + "_cl_top_keep", "sotor_vp2_cl_p_keep_topic", () => KeepPhase,
                () => _asked.RemoveWhere(k => k == "cl_k" || k == "cl_k1" || k == "cl_l" || k == "cl_m" || k == "cl_m1"), 109);
            Say(s, "cl_top_keep_r", G + "_cl_top_keep", KeepList, "sotor_vp2_cl_ask");

            Ask(s, "cl_k", KeepList, G + "_cl_k", "sotor_vp2_cl_p_keep_stone", null, 104);
            KLand("cl_k_r", G + "_cl_k", "sotor_vp2_cl_keep_stone", KeepStone, new[] { "cl_k1" });
            Ask(s, "cl_k1", KeepStone, G + "_cl_k1", "sotor_vp2_cl_p_keep_open", null, 101);
            KLand("cl_k1_r", G + "_cl_k1", "sotor_vp2_cl_keep_open", null, null);

            Opt(s, "cl_k_up", KeepStone, KeepUp, "s6_the_countess_s_lessons_opt_j", () => KLeft(keepTop), null, 90);
            Opt(s, "cl_k_up_top", KeepStone, LessonUp, "s6_the_countess_s_lessons_opt_j", () => !KLeft(keepTop), null, 90);

            Ask(s, "cl_l", KeepList, G + "_cl_l", "sotor_vp2_cl_p_keep_fight", null, 103);
            Say(s, "cl_l_r", G + "_cl_l", G + "_cl_l2", "sotor_vp2_cl_keep_fight");
            KLand("cl_l2_necro", G + "_cl_l2", "sotor_vp2_cl_keep_fight_necro", null, null, () => KnowsNecromancy);
            KLand("cl_l2_none", G + "_cl_l2", "sotor_vp2_cl_keep_fight_none", null, null, () => !KnowsNecromancy);

            Ask(s, "cl_m", KeepList, G + "_cl_m", "sotor_vp2_cl_p_keep_elder", null, 102);
            KLand("cl_m_r", G + "_cl_m", "sotor_vp2_cl_keep_elder", KeepElder, new[] { "cl_m1" });
            Ask(s, "cl_m1", KeepElder, G + "_cl_m1", "sotor_vp2_cl_p_keep_whose", null, 101);
            KLand("cl_m1_r", G + "_cl_m1", "sotor_vp2_cl_keep_whose", null, null);
            Opt(s, "cl_m_up", KeepElder, KeepUp, "s6_the_countess_s_lessons_opt_j", () => KLeft(keepTop), null, 90);
            Opt(s, "cl_m_up_top", KeepElder, LessonUp, "s6_the_countess_s_lessons_opt_j", () => !KLeft(keepTop), null, 90);

            Opt(s, "cl_keep_back", KeepList, LessonUp, "s6_the_countess_s_lessons_opt_j", null, null, 90);
            Say(s, "cl_keep_up_r", KeepUp, KeepList, "sotor_vp2_cl_else");
        }

        private static bool KnowsNecromancy =>
            Hero.MainHero?.GetExtendedInfo()?.HasLore(AbilitySystem.SotorLores.LoreOfNecromancy) == true;

        private const int SpellcraftCap = 300;

        private static void SkillLesson(CampaignGameStarter s, string id, string opt, string answer, Func<SkillObject> skill, int order, string list, string afterEnd = null, int cap = 0)
        {
            string chose = G + "_" + id, go = G + "_" + id + "_go";
            Opt(s, id, list, chose, opt, () => NotAsked(id), () => Asked(id), order);
            if (cap > 0)
                Say(s, id + "_max", chose, list, "sotor_vp2_cl_all_known", null,
                    () => Hero.MainHero != null && skill() != null && Hero.MainHero.GetSkillValue(skill()) >= cap, null, P + 3);
            Say(s, id + "_poor", chose, list, "sotor_vp2_cl_price", null, () => !HasScrolls, () => SotorBloodPath.SetFlag(KScrollsHeard), P + 2);
            Say(s, id + "_first", chose, go, "sotor_vp2_cl_price", null, () => !SotorBloodPath.Flag(KScrollsHeard), () => SotorBloodPath.SetFlag(KScrollsHeard), P + 1);
            ConversationSentence.OnConditionDelegate before = null, after = null;
            if (afterEnd != null)
            {
                before = () => !SotorBloodPath.AtLeast(SotorBloodPath.Ascended);
                after = () => SotorBloodPath.AtLeast(SotorBloodPath.Ascended);
                Say(s, id + "_go_ae", go, Close, afterEnd, null, after, () => AskScrolls(skill(), cap));
                Say(s, id + "_r_ae", chose, Close, afterEnd, null, after, () => AskScrolls(skill(), cap), P);
            }
            Say(s, id + "_go", go, Close, answer, null, before, () => AskScrolls(skill(), cap));
            Say(s, id + "_r", chose, Close, answer, null, before, () => AskScrolls(skill(), cap), P);
        }

        private static void AskScrolls(SkillObject skill, int cap = 0)
        {
            if (skill == null) return;
            SotorLog.Info($"Path of Blood: the Countess's {skill.StringId} lesson; the scroll slider after the talk.");
            Campaign.Current.ConversationManager.ConversationEndOneShot += () =>
                SotorLichTeaching.AskAmount(skill, "sotor_vp2_cl_teach_ask", "sotor_vp2_cl_taught_skill", "sotor_vp2_cl_taught_levels", cap);
        }

        private const int CountessSlots = 8;

        private sealed class CountessRow
        {
            public string Id;
            public bool IsLore;
            public int Cost;
            public TextObject Name;
        }

        private enum CountessOutcome { None, Taught, Short }

        private static CountessOutcome _lastCountess;
        private static string _lastCountessLine;

        private static void CountessList(CampaignGameStarter s, string key, string input, string intro, string loreId)
        {
            string list = G + "_" + key + "_list", paid = G + "_" + key + "_paid", end = G + "_" + key + "_end", up = G + "_" + key + "_up";

            Say(s, key + "_r", input, list, intro, null, () => CountessRows(loreId).Count > 0,
                () => SignOffCountessPractice("her lesson list"), P + 1);
            Say(s, key + "_r_done", input, end, intro, null, () => CountessRows(loreId).Count == 0, null, P);
            s.AddDialogLine(G + "_" + key + "_end", end, MagicList, "{SOTOR_BP_LINE}", () =>
            {
                SetLine(CountessMasteryLine(loreId));
                return true;
            }, null, P);
            for (int i = 0; i < CountessSlots; i++)
            {
                int slot = i;
                var row = s.AddPlayerLine(G + "_" + key + "_row_" + slot, list, paid, "{SOTOR_CL_ROW_" + slot + "}",
                    () => SetCountessRow(loreId, slot), () =>
                    {
                        _lastSpeaker = null;
                        PickCountessRow(loreId, slot);
                    }, 120 - slot);
                if (row != null) row.IsListener = a => Is(a, _lastSpeaker ?? Opened as Agent);
            }
            Opt(s, key + "_back", list, up, "s6_the_countess_s_lessons_opt_j", null, null, 90);
            Say(s, key + "_up_r", up, MagicList, "sotor_vp2_cl_else");

            s.AddDialogLine(G + "_" + key + "_taught", paid, list, "{SOTOR_BP_LINE}",
                () => _lastCountess == CountessOutcome.Taught && CountessRows(loreId).Count > 0 && CountessAnswer(), null, P + 3);
            s.AddDialogLine(G + "_" + key + "_taught_last", paid, end, "{SOTOR_BP_LINE}",
                () => _lastCountess == CountessOutcome.Taught && CountessAnswer(), null, P + 2);
            s.AddDialogLine(G + "_" + key + "_short", paid, list, "{SOTOR_BP_LINE}",
                () => _lastCountess == CountessOutcome.Short && CountessAnswer(), null, P + 1);
            Say(s, key + "_none", paid, MagicList, "sotor_vp2_cl_none", null, () => _lastCountess == CountessOutcome.None, null, P);
        }

        private static List<CountessRow> CountessRows(string loreId)
        {
            var rows = new List<CountessRow>();
            Hero main = Hero.MainHero;
            var info = main?.GetExtendedInfo();
            if (info == null) return rows;
            try
            {
                if (!info.HasLore(loreId))
                {
                    rows.Add(new CountessRow
                    {
                        Id = loreId, IsLore = true, Cost = LoreScrolls,
                        Name = new TextObject("{=!}" + AbilitySystem.SotorLores.TitleFor(loreId)),
                    });
                    return rows;
                }
                foreach (var t in AbilitySystem.AbilityFactory.GetTemplatesByLore(loreId)
                             .Where(t => t?.StringID != null && !info.HasSpell(t.StringID) && !main.HasAbility(t.StringID))
                             .OrderBy(t => t.SpellTier).ThenBy(t => t.StringID, StringComparer.Ordinal).Take(CountessSlots))
                {
                    rows.Add(new CountessRow
                    {
                        Id = t.StringID, Cost = SpellScrollsPerTier * Math.Max(1, t.SpellTier),
                        Name = new TextObject("{=!}" + (string.IsNullOrEmpty(t.Name) ? t.StringID : t.Name)),
                    });
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Path of Blood: the Countess's {loreId} list could not be made ({ex.GetType().Name}): {ex.Message}");
            }
            return rows;
        }

        private static bool SetCountessRow(string loreId, int i)
        {
            var rows = CountessRows(loreId);
            if (i < 0 || i >= rows.Count) return false;
            var label = SotorText.GetObject("sotor_vp2_cl_p_row");
            label.SetTextVariable("SPELL", rows[i].Name);
            label.SetTextVariable("COST", rows[i].Cost);
            MBTextManager.SetTextVariable("SOTOR_CL_ROW_" + i, label, false);
            return true;
        }

        private static void PickCountessRow(string loreId, int i)
        {
            _lastCountess = CountessOutcome.None;
            _lastCountessLine = null;
            try
            {
                var rows = CountessRows(loreId);
                if (i < 0 || i >= rows.Count) return;
                CountessRow row = rows[i];
                Hero main = Hero.MainHero;
                var info = main?.GetExtendedInfo();
                if (info == null) return;

                SotorBloodPath.SetFlag(KScrollsHeard);
                MBTextManager.SetTextVariable("COST", row.Cost);
                MBTextManager.SetTextVariable("SPELL", row.Name);
                int have = SotorPhylactery.CountInPacks(SotorPhylactery.ArcaneScrollId);
                if (have < row.Cost || !PayScrolls(row.Cost, row.Id))
                {
                    _lastCountess = CountessOutcome.Short;
                    _lastCountessLine = row.IsLore ? "sotor_vp2_cl_lore_broke" : "sotor_vp2_cl_price";
                    SotorLog.Info($"Path of Blood: the Countess's {row.Id} lesson wants {row.Cost} Arcane Scrolls, {have} carried.");
                    return;
                }
                main.AddAttribute("AbilityUser");
                main.AddAttribute("SpellCaster");
                if (row.IsLore)
                {
                    info.AddLore(row.Id);
                    SOTOR.AbilitySystem.SotorLearnedBanner.Lore(row.Id);
                    _lastCountessLine = Written("sotor_vp2_cl_lore_" + row.Id) ? "sotor_vp2_cl_lore_" + row.Id : "sotor_vp2_cl_lore_taught";
                }
                else
                {
                    if (!info.HasSpell(row.Id))
                    {
                        info.AddSpell(row.Id);
                        SOTOR.AbilitySystem.SotorLearnedBanner.Spell(row.Id);
                    }
                    if (!main.HasAbility(row.Id)) main.AddAbility(row.Id);
                    _lastCountessLine = Written("sotor_vp2_cl_spell_" + row.Id) ? "sotor_vp2_cl_spell_" + row.Id : "sotor_vp2_cl_taught";
                }
                _lastCountess = CountessOutcome.Taught;
                SotorLog.Info($"Path of Blood: the Countess taught {(row.IsLore ? "the lore " : "")}{row.Id} ({loreId}) for {row.Cost} Arcane Scrolls.");
            }
            catch (Exception ex)
            {
                _lastCountess = CountessOutcome.None;
                SotorLog.Warn($"Path of Blood: the Countess's lesson failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static bool CountessAnswer()
        {
            if (string.IsNullOrEmpty(_lastCountessLine)) return false;
            SetLine(_lastCountessLine);
            return true;
        }

        private static string CountessMasteryLine(string loreId)
        {
            if (SotorBloodPath.AtLeast(SotorBloodPath.Ascended) && Written("sotor_vp2_cl_master_" + loreId + "_ae"))
                return "sotor_vp2_cl_master_" + loreId + "_ae";
            return Written("sotor_vp2_cl_master_" + loreId) ? "sotor_vp2_cl_master_" + loreId : "sotor_vp2_cl_all_known";
        }

        public static void SignOffCountessPractice(string why)
        {
            try
            {
                var quests = Campaign.Current?.QuestManager?.Quests;
                if (quests == null) return;
                foreach (var q in quests.OfType<Quests.SotorPracticeQuest>().ToList())
                {
                    if (q.IsFinalized || q.QuestGiver?.StringId != SotorMentorHeroes.CountessId) continue;
                    q.OnAccepted();
                    SotorLog.Info($"Path of Blood: the Countess's old practice quest signed off ({why}).");
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Path of Blood: signing off the Countess's practice failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static int Fate => SotorBloodPath.Get(SotorBloodPath.KRowanFate);

        private static void AddReport(CampaignGameStarter s)
        {

            Run(s, "rep_j", "start", G + "_rep_common",
                () => IsElder && InHouse && SotorBloodPath.Step == SotorBloodPath.Freed && Fate == SotorBloodPath.RowanJoined && Begin()
                      && Join(H.RowanAgent, H.CountessAgent), null, P + 3,
                (E, "s7_the_report_1"), (R, "s7_the_report_2"), (E, "s7_the_report_3"), (R, "s7_the_report_4"));

            Run(s, "rep_d", "start", G + "_rep_common",
                () => IsElder && InHouse && SotorBloodPath.Step == SotorBloodPath.Freed && Fate == SotorBloodPath.RowanDrained && Begin()
                      && Join(H.CountessAgent), null, P + 3,
                (E, "s7_the_report_5"), (E, "s7_the_report_6"));

            Say(s, "rep_s", "start", G + "_rep_s_ch", "s7_the_report_7", null,
                () => IsElder && InHouse && SotorBloodPath.Step == SotorBloodPath.Freed && Fate != SotorBloodPath.RowanJoined && Fate != SotorBloodPath.RowanDrained
                      && Begin() && Join(H.CountessAgent), null, P + 3);
            Opt(s, "rep_s_a", G + "_rep_s_ch", G + "_rep_s_a", "s7_the_report_opt_a", null, null, 101);
            Say(s, "rep_s_a_r", G + "_rep_s_a", G + "_rep_common", "s7_the_report_8", E);
            Opt(s, "rep_s_b", G + "_rep_s_ch", G + "_rep_s_b", "s7_the_report_opt_b", null, null, 100);
            Say(s, "rep_s_b_r", G + "_rep_s_b", G + "_rep_common", "s7_the_report_9", E);

            Run(s, "rep_common", G + "_rep_common", G + "_rep_mid", null, null, P,
                (E, "s7_the_report_10"), (E, "s7_the_report_11"), (C, "s7_the_report_12"), (E, "s7_the_report_13"), (C, "s7_the_report_14"));
            Run(s, "rep_rowan", G + "_rep_mid", G + "_rep_end", () => Fate == SotorBloodPath.RowanJoined && Here(H.RowanAgent), null, P + 1,
                (R, "s7_the_report_15"), (C, "s7_the_report_16"));

            Say(s, "rep_mid_skip", G + "_rep_mid", G + "_rep_end2", "s7_the_report_17", E, null, null, P);
            Say(s, "rep_end_17", G + "_rep_end", G + "_rep_end2", "s7_the_report_17", E);
            Say(s, "rep_end2", G + "_rep_end2", Close, "s7_the_report_18", E, null, OnReported, P);

            Say(s, "rep_wait", "start", Close, "s7_the_report_19", null,
                () => IsElder && InHouse && SotorBloodPath.Step == SotorBloodPath.Report && SotorBloodPath.Waiting && Begin(), null, P + 2);

            Run(s, "rc", "start", G + "_rc_ch",
                () => IsElder && InHouse && SotorBloodPath.Step == SotorBloodPath.Report && !SotorBloodPath.Waiting && Here(H.CountessAgent) && Begin()
                      && Join(H.CountessAgent, H.RowanAgent), null, P + 3,
                (E, "s8_the_reconvening_1"), (C, "s8_the_reconvening_2"), (C, "s8_the_reconvening_3"), (E, "s8_the_reconvening_4"),
                (C, "s8_the_reconvening_5"), (C, "s8_the_reconvening_6"));
            Opt(s, "rc_a", G + "_rc_ch", G + "_rc_a", "s8_the_reconvening_opt_a", null, () => SotorBloodPath.Set(SotorBloodPath.KSided, 1), 102);
            Run(s, "rc_a", G + "_rc_a", G + "_rc_after", null, null, P, (E, "s8_the_reconvening_7"), (C, "s8_the_reconvening_8"));
            Opt(s, "rc_b", G + "_rc_ch", G + "_rc_b", "s8_the_reconvening_opt_b", null, () => SotorBloodPath.Set(SotorBloodPath.KSided, 2), 101);
            Run(s, "rc_b", G + "_rc_b", G + "_rc_after", null, null, P, (E, "s8_the_reconvening_9"), (C, "s8_the_reconvening_10"));
            Opt(s, "rc_c", G + "_rc_ch", G + "_rc_c", "s8_the_reconvening_opt_c", null, () => SotorBloodPath.Set(SotorBloodPath.KSided, 3), 100);
            Say(s, "rc_c_r", G + "_rc_c", G + "_rc_after", "s8_the_reconvening_11", C);
            Run(s, "rc_after", G + "_rc_after", G + "_rc_de", null, null, P,
                (E, "s8_the_reconvening_12"), (E, "s8_the_reconvening_13"), (C, "s8_the_reconvening_14"), (E, "s8_the_reconvening_15"), (E, "s8_the_reconvening_16"));
            Opt(s, "rc_d", G + "_rc_de", Close, "s8_the_reconvening_opt_d", null, () =>
            {
                SotorBloodPath.SetStep(SotorBloodPath.Reconvened);
                SotorBloodPathFlow.MarkBloodKeep();

                H.SendElderAway();
                H.CountessToCouch();
            }, 101);
            Opt(s, "rc_e", G + "_rc_de", G + "_rc_e", "s8_the_reconvening_opt_e", () => NotAsked("rc_e"), () => Asked("rc_e"), 100);
            Say(s, "rc_e_r", G + "_rc_e", G + "_rc_de", "s8_the_reconvening_17", E);

            Say(s, "keep_wait", "start", Close, "s8_the_reconvening_16", null,
                () => IsElder && InHouse && SotorBloodPath.Step >= SotorBloodPath.Reconvened && SotorBloodPath.Step < SotorBloodPath.KeepOurs && Begin(), null, P);
        }

        private static void OnReported()
        {
            SotorBloodPath.SetStep(SotorBloodPath.Report);
            SotorBloodPath.WaitHours(24f);

            Campaign.Current.ConversationManager.ConversationEndOneShot += H.SendCountessAway;
        }

        private static void AddFallback(CampaignGameStarter s)
        {

            Say(s, "none", "start", Close, "sotor_myth_blood_none", null,
                () => IsElder && (AtGraveyard || InHouse) && (B == null || B.Path != SotorPath.Vampire || B.BloodClosed), null, P - 5);

            Say(s, "idle", "start", Close, "s3_the_elder_later_1", null, () => IsElder && (AtGraveyard || InHouse) && SotorBloodPath.OnPath && Begin(), null, P - 6);

            Say(s, "countess_idle", "start", Close, "s6_the_countess_s_lessons_2", null, () => IsCountess && InHouse && Begin(), null, P - 6);
            Say(s, "rowan_idle", "start", Close, "s3_rowan_s_challenge_5", null, () => IsRowan && InHouse && Begin(), null, P - 6);
        }
    }

    public static class SotorBloodPathFlow
    {

        private static readonly HashSet<string> InTheJournalAlready = new HashSet<string>
        {
            "sotor_vp2_goal_feed", "sotor_vp2_house_known", "sotor_vp2_goal_lords", "sotor_vp2_goal_blood", "sotor_vp2_bk_goal_furnish",
        };

        public static void Notice(string id) => Notice(id, null);

        public static void Notice(string id, TextObject text)
        {
            try
            {
                if (InTheJournalAlready.Contains(id)) { SotorLog.Info($"Path of Blood: {id} (the step's journal entry says it)."); return; }
                text = text ?? SotorText.GetObject(id);
                var quest = SOTOR.Quests.SotorMythicQuest.Active(SotorPath.Vampire);
                if (quest != null) quest.Journal(text, true);
                else MBInformationManager.AddQuickInformation(text);
                SotorLog.Info($"Path of Blood: {id} {(quest != null ? "in the journal" : "as a banner (no quest)")}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Path of Blood: notice {id} failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static void Slain(string lineId, Func<Hero> killer, string why)
        {
            SotorLog.Info($"Path of Blood: {why}; the quest fails ({lineId}) and the main hero dies back on the map.");
            SotorMentorDuel.Pending = () =>
            {
                try { SOTOR.Quests.SotorMythicQuest.Active(SotorPath.Vampire)?.EndSlain(SotorText.GetObject(lineId)); }
                catch (Exception ex) { SotorLog.Warn($"Path of Blood: the quest could not fail ({ex.GetType().Name}): {ex.Message}"); }
                SotorNextFrame.Run(() =>
                {
                    try
                    {
                        Hero main = Hero.MainHero;
                        if (main == null || !main.IsAlive) return;
                        Hero by = null;
                        try { by = killer?.Invoke(); } catch { }
                        if (by == main || by?.IsAlive != true) by = null;
                        SotorLog.Info($"Path of Blood: the main hero dies ({why}; by {by?.Name?.ToString() ?? "no one named"}).");
                        TaleWorlds.CampaignSystem.Actions.KillCharacterAction.ApplyByMurder(main, by, true);
                    }
                    catch (Exception ex)
                    {
                        SotorLog.Warn($"Path of Blood: the main hero's death failed ({ex.GetType().Name}): {ex.Message}");
                    }
                });
            };
        }

        public static void Banner(string id)
        {
            try { MBInformationManager.AddQuickInformation(SotorText.GetObject(id)); }
            catch (Exception ex) { SotorLog.Warn($"Path of Blood: banner {id} failed ({ex.GetType().Name}): {ex.Message}"); }
        }

        public static void MarkHideout() => CallStatic("SOTOR.CampaignBehaviors.SotorHunterHideout", "Mark");

        public static void MarkBloodKeep() => CallStatic("SOTOR.CampaignBehaviors.SotorBloodKeep", "Mark");

        private static void CallStatic(string typeName, string method)
        {
            try
            {
                var t = typeof(SotorBloodPathFlow).Assembly.GetType(typeName);
                var m = t?.GetMethod(method, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static, null, Type.EmptyTypes, null);
                if (m == null)
                {
                    SotorLog.Warn($"Path of Blood: {typeName}.{method}() is not built yet; nothing marked.");
                    return;
                }
                m.Invoke(null, null);
                SotorLog.Info($"Path of Blood: {typeName}.{method}() called.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Path of Blood: {typeName}.{method}() failed ({ex.GetType().Name}): {ex.InnerException?.Message ?? ex.Message}");
            }
        }
    }

    public static class SotorBloodKeepWalk
    {
        public static object Current;
    }
}
