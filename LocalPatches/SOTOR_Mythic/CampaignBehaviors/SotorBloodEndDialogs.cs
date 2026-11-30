using System;
using System.Collections.Generic;
using System.Linq;
using SOTOR.AbilitySystem.Missions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Conversation;
using TaleWorlds.Core;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;
using M = SOTOR.AbilitySystem.Missions.SotorTownMassacre;
using N = SOTOR.AbilitySystem.Missions.SotorCountessNight;
using W = SOTOR.AbilitySystem.Missions.SotorRedWedding;
using K = SOTOR.AbilitySystem.Missions.SotorBloodKeepMission;
using R = SOTOR.AbilitySystem.Missions.SotorCountessReturns;
using RD = SOTOR.AbilitySystem.Missions.SotorKeepRoad;
using PBK = SOTOR.AbilitySystem.Missions.SotorPrisonBreak;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorBloodEndDialogs
    {
        private const string G = "sotor_be";
        private const int P = 650;
        private const string Close = "close_window";
        private static string V(string tail) => "sotor_vp_" + tail;

        private static IAgent Opened => Campaign.Current?.ConversationManager?.ConversationAgents?.FirstOrDefault();

        private static bool Is(IAgent a, Agent who) => who != null && a != null && (object)a == who;
        private static bool Here(Agent a) => a != null && a.IsActive();
        private static bool IsPlayer(IAgent a) => a?.Character != null && a.Character == CharacterObject.PlayerCharacter;

        internal static bool Begin()
        {
            try
            {
                if (CharacterObject.PlayerCharacter != null) Helpers.StringHelpers.SetCharacterProperties("PLAYER", CharacterObject.PlayerCharacter);
                if (Hero.MainHero != null) MBTextManager.SetTextVariable("PLAYER_NAME", Hero.MainHero.Name);
            }
            catch { }
            return true;
        }

        internal static bool Join(params Agent[] others)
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

        private static void Say(CampaignGameStarter s, string id, string input, string output, string text, Func<Agent> speaker = null,
            ConversationSentence.OnConditionDelegate condition = null, ConversationSentence.OnConsequenceDelegate consequence = null, int priority = P)
        {
            string textId = text.StartsWith("sotor_", StringComparison.Ordinal) ? text : V(text);

            ConversationSentence.OnConditionDelegate said = () =>
            {
                if (condition != null && !condition()) return false;
                _lastSpoke = speaker?.Invoke();
                return true;
            };
            var line = s.AddDialogLine(G + "_" + id, input, output, SotorText.Get(textId), said, consequence, priority);
            if (line == null || speaker == null) return;
            line.IsSpeaker = a => Is(a, speaker());

            Func<Agent> to = SotorTalkListeners.For(text);
            line.IsListener = a => SotorTalkListeners.IsListener(a, to, speaker);
        }

        private static Agent _lastSpoke;
        private static Func<Agent> LastOr(Func<Agent> fallback) => () => _lastSpoke != null && Here(_lastSpoke) ? _lastSpoke : fallback();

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

        private static void Butcher()
        {
            try { SotorDarkRite.PlayFeedSound(); } catch { }
        }

        private static void Opt(CampaignGameStarter s, string id, string input, string output, string text,
            ConversationSentence.OnConditionDelegate condition = null, ConversationSentence.OnConsequenceDelegate consequence = null, int priority = 100,
            Func<Agent> listener = null)
        {
            string textId = text.StartsWith("sotor_", StringComparison.Ordinal) ? text : V(text);
            var line = s.AddPlayerLine(G + "_" + id, input, output, SotorText.Get(textId), condition, consequence, priority);
            if (line == null || listener == null) return;
            line.IsSpeaker = a => IsPlayer(a);
            line.IsListener = a => Is(a, listener());
        }

        public static void Add(CampaignGameStarter s)
        {
            AddRoyalStage(s);
            AddMassacre(s);
            AddCountessReturns(s);
            AddWedding(s);
            AddOutsideTheCity(s);
            AddPrisonBreak(s);
            AddCountessNight(s);
            SotorBloodAfterEndDialogs.Add(s);
            SotorLog.Info("Path of Blood: the end's talks added (sections 10 and 11, vs_update.md of 2026-11-17).");
        }

        public const int WonOver = 10;

        private static string OpenedId => (Opened?.Character as CharacterObject)?.StringId ?? CharacterObject.OneToOneConversationCharacter?.StringId;
        private static bool InKeepWalk => K.Current != null && K.CurrentVisit != K.Visit.Fight;
        private static bool IsKeepElder => InKeepWalk && OpenedId == SotorMentorDialogs.VampireId;
        private static bool IsKeepCountess => InKeepWalk && OpenedId == SotorMentorHeroes.CountessId;
        private static int Step => SotorBloodPath.Step;
        private static readonly Func<Agent> KE = () => K.ElderAgent;
        private static readonly Func<Agent> KC = () => K.CountessAgent ?? K.ElderAgent;

        private static Kingdom ServedRealm => Clan.PlayerClan?.Kingdom;
        private static bool PlayerIsKing => ServedRealm != null && ServedRealm.RulingClan == Clan.PlayerClan;
        private static bool PlayerServesNoKing => ServedRealm == null || Clan.PlayerClan.IsUnderMercenaryService;
        private static bool PlayerMarried => Hero.MainHero?.Spouse != null && Hero.MainHero.Spouse.IsAlive;

        private static bool SetMarriedSpouse()
        {
            try
            {
                Hero spouse = Hero.MainHero?.Spouse;
                if (spouse?.CharacterObject == null) return true;
                Helpers.StringHelpers.SetCharacterProperties("SPOUSE", spouse.CharacterObject);
                MBTextManager.SetTextVariable("SPOUSE_NAME", spouse.Name);
            }
            catch { }
            return true;
        }

        private static bool SpouseIsRoyal
        {
            get
            {
                Hero s = Hero.MainHero?.Spouse;
                return s != null && s.IsAlive && !s.IsKingdomLeader && SotorRoyalCourtship.IsRoyalBlood(s);
            }
        }

        private static void SpouseIsTheBride()
        {
            Hero s = Hero.MainHero?.Spouse;
            if (s == null) return;
            SotorBloodPath.SetBride(s);
            SotorBloodPath.SetFlag(SotorRoyalCourtship.KBrideAgreed);
            SotorRoyalCourtship.SetBrideNames(s);
            SotorRoyalCourtship.Journal("sotor_vp2_rc_log_agreed");
            SotorLog.Info($"Path of Blood: your spouse {s.Name} ({s.StringId}) is of the royal blood: the courtship skipped, the bride of the Red Wedding.");
        }

        private static bool SpouseIsKindred
        {
            get
            {
                Hero s = Hero.MainHero?.Spouse;
                if (s?.CharacterObject == null) return false;
                if (SotorMythicPathBehavior.IsThrall(s)) return true;
                int race = SotorMythicTransform.RaceIndex(SotorUndeadLordsBehavior.VampireRaceId);
                return race > 0 && s.CharacterObject.Race == race;
            }
        }

        private static bool HalderHere => Here(K.HalderAgent);

        internal static bool IsRoyalMatch(Hero h) => SotorRoyalCourtship.IsRoyalTarget(h) && h.Spouse == null;

        private static readonly HashSet<string> _asked = new HashSet<string>();

        private static bool ResetAsked()
        {
            _asked.Clear();
            return true;
        }

        private static void Note(string id, string var, TextObject value)
        {
            try
            {
                TextObject t = SotorText.GetObject(id);
                if (var != null) t.SetTextVariable(var, value ?? new TextObject(""));
                MBInformationManager.AddQuickInformation(t);
            }
            catch { }
        }

        private static bool FurnishedNow => Step == SotorBloodPath.Furnished
                                            || (Step == SotorBloodPath.Furnishing && (SotorBloodPath.Get(SotorBloodPath.KNotables) & 7) == 7);

        private static bool TookSides => SotorBloodPath.Flag(SotorBloodEnd.KExiled) || SotorBloodPath.Flag(SotorBloodEnd.KAgainstElder);

        private static bool KingsAnswerStep => Step >= SotorBloodPath.Furnished && Step <= SotorBloodPath.PlanHeard;

        private static readonly Func<Agent> KR = () => K.RowanAgent;
        private static readonly Func<Agent> KH = () => K.HalderAgent;

        private static void AddRoyalStage(CampaignGameStarter s)
        {

            Run(s, "rk", "start", G + "_rk_6",
                () => IsKeepElder && SotorBloodPath.OnPath && FurnishedNow && !SotorBloodPath.Flag(SotorBloodEnd.KReckoned) && !TookSides
                      && Here(K.CountessAgent) && Begin() && ResetAsked() && Furnish() && Join(K.CountessAgent, K.HalderAgent)
                      && K.BringToTalk(K.CountessAgent, K.HalderAgent, PlayerIsKing ? K.RowanAgent : null),
                null, P + 9,
                (KE, "s10_reckoning_1"), (KE, "s10_reckoning_2"), (KC, "s10_reckoning_3"), (KE, "s10_reckoning_4"), (KC, "s10_reckoning_5"));

            Say(s, "rk_6k", G + "_rk_6", G + "_ka_in", "s10_reckoning_6", KC, () => PlayerIsKing && Join(K.RowanAgent) && K.BringToTalk(K.RowanAgent), null, P + 1);
            Say(s, "rk_6", G + "_rk_6", G + "_rk_ch", "s10_reckoning_6", KC, null, null, P);

            Opt(s, "rk_a", G + "_rk_ch", G + "_rk_plea", "s10_reckoning_opt_a", null, null, 101, KC);
            Opt(s, "rk_b", G + "_rk_ch", G + "_rk_b", "s10_reckoning_opt_b", null, null, 100, KE);
            Say(s, "rk_b_r", G + "_rk_b", G + "_rk_plea", "s10_reckoning_7", KE);

            Run(s, "rk_plea", G + "_rk_plea", G + "_ro_br", null, () => SotorBloodPath.SetFlag(SotorBloodEnd.KReckoned), P,
                (KC, "s10_reckoning_8"), (KC, "s10_reckoning_9"), (KE, "s10_reckoning_10"), (KC, "s10_reckoning_11"), (KC, "s10_reckoning_12"),
                (KE, "s10_reckoning_13"), (KC, "s10_reckoning_14"), (KE, "s10_reckoning_15"));

            Run(s, "ka", G + "_ka_in", G + "_ka_6", null, null, P,
                (KE, "s10_kings_answer_1"), (KC, "s10_kings_answer_2"), (KC, "s10_kings_answer_3"), (KC, "s10_kings_answer_4"), (KC, "s10_kings_answer_5"));
            Say(s, "ka_6r", G + "_ka_6", G + "_ka_rw", "s10_kings_answer_6", KE, () => Here(K.RowanAgent) && SotorBloodKeep.RowanJoined, null, P + 1);
            Say(s, "ka_6", G + "_ka_6", G + "_ka_ch", "s10_kings_answer_6", KE, null, null, P);
            Say(s, "ka_rw", G + "_ka_rw", G + "_ka_ch", "s10_kings_answer_7", KR);
            AddSides(s, "ka", G + "_ka_ch", "s10_kings_answer_opt_a", "s10_kings_answer_opt_b", AgainstCountess, AgainstElder, KE, KC);

            Opt(s, "ka_c", G + "_ka_ch", G + "_ka_c", "s10_kings_answer_opt_c", () => !_asked.Contains("ka_c"), () => _asked.Add("ka_c"), 99, KE);
            Run(s, "ka_c", G + "_ka_c", G + "_ka_ch", null, null, P, (KE, "s10_kings_answer_8"), (KC, "s10_kings_answer_9"));

            Run(s, "kb", G + "_ka_in", G + "_kb_ch", () => SotorRoyalCourtship.RoyalHouseStands, null, P + 1,
                (KE, "s10_kings_answer_1"), (KC, "s10_kings_answer_2"), (KC, "sotor_vp2_ka_blood_1"), (KC, "sotor_vp2_ka_blood_2"));
            Opt(s, "kb_a", G + "_kb_ch", G + "_rk_plea", "s10_reckoning_opt_a", () => !SotorBloodPath.Flag(SotorBloodEnd.KReckoned), TakeKingRoad, 101, KC);
            Opt(s, "kb_a2", G + "_kb_ch", G + "_ro_br", "s10_reckoning_opt_a", () => SotorBloodPath.Flag(SotorBloodEnd.KReckoned), TakeKingRoad, 101, KC);
            Opt(s, "kb_b", G + "_kb_ch", G + "_kbb", "sotor_vp2_ka_opt_enough", null, null, 100, KC);
            Say(s, "kbb_r", G + "_kbb", G + "_kbb_go", "sotor_vp2_ka_enough_r", KE);
            Run(s, "kbb", G + "_kbb_go", G + "_ka_6", null, null, P,
                (KC, "s10_kings_answer_3"), (KC, "s10_kings_answer_4"), (KC, "s10_kings_answer_5"));

            Say(s, "rk_retry", "start", Close, "sotor_vp2_rk_retry", null,
                () => IsKeepElder && SotorBloodPath.OnPath && KingsAnswerStep && SotorBloodPath.Flag(SotorBloodEnd.KExiled)
                      && K.ReckonBeat == K.Reckon.None && K.RebelBeat == K.Rebel.None && Here(K.CountessAgent) && Begin(),
                () => Campaign.Current.ConversationManager.ConversationEndOneShot += K.StartReckoning, P + 9);
            Say(s, "rk_retry_e", "start", Close, "s10_sides_elder_1", null,
                () => IsKeepElder && SotorBloodPath.OnPath && KingsAnswerStep && SotorBloodPath.Flag(SotorBloodEnd.KAgainstElder)
                      && K.ReckonBeat == K.Reckon.None && K.RebelBeat == K.Rebel.None && Here(K.CountessAgent) && Begin(),
                () => Campaign.Current.ConversationManager.ConversationEndOneShot += K.StartReckoning, P + 9);
            Say(s, "rk_c_retry", "start", Close, "sotor_vp2_rk_c_retry", null,
                () => IsKeepCountess && SotorBloodPath.OnPath && KingsAnswerStep && TookSides
                      && K.ReckonBeat == K.Reckon.None && K.RebelBeat == K.Rebel.None && Begin(),
                () => Campaign.Current.ConversationManager.ConversationEndOneShot += K.StartReckoning, P + 10);

            Run(s, "rk_last", "start", Close,
                () => Is(Opened, K.CountessAgent) && K.ReckonBeat == K.Reckon.LastWords && Begin() && Join(K.ElderAgent) && HeardKnight(), null, P + 12,
                (KC, "s11_the_countess_returns_5"), (KE, "s10_against_countess_1"));
            Run(s, "rk_after", "start", Close, () => Is(Opened, K.ElderAgent) && K.ReckonBeat == K.Reckon.AfterTalk && Begin(), null, P + 12,
                (KE, "s10_against_countess_2"), (KE, "s11_the_countess_returns_8"));

            AddRowanFall(s, "rbr", () => Is(Opened, K.RowanAgent) && K.RebelBeat == K.Rebel.RowanFate, KR, K.ChooseRowan);
            AddThroneRoomEnd(s, "rb", true,
                () => Is(Opened, K.ElderAgent) && K.RebelBeat == K.Rebel.ElderFate,
                () => Is(Opened, K.CountessAgent) && K.RebelBeat == K.Rebel.OfferTalk,
                () => Is(Opened, K.CountessAgent) && K.RebelBeat == K.Rebel.CountessFate,
                () => Is(Opened, K.HalderAgent) && K.RebelBeat == K.Rebel.HalderRelease,
                KE, KC, KH, K.ChooseElder, K.ChooseCountess, K.ChooseCountessFate, K.ChooseHalder);
            AddAscensionTalks(s, "rb", () => K.RebelBeat == K.Rebel.AscTalk, KR, KC);

            Say(s, "ro_again", "start", G + "_ro_br", "sotor_vp2_rk_again", KE,
                () => IsKeepElder && SotorBloodPath.OnPath && SotorBloodPath.Flag(SotorBloodEnd.KReckoned) && !TookSides
                      && (Step == SotorBloodPath.Furnished || (PlayerIsKing && !SotorRoyalCourtship.KingRoad && KingsAnswerStep))
                      && (!PlayerIsKing || Here(K.CountessAgent))
                      && Begin() && ResetAsked() && Join(K.CountessAgent, K.HalderAgent)
                      && K.BringToTalk(K.CountessAgent, K.HalderAgent, PlayerIsKing ? K.RowanAgent : null), null, P + 8);

            Say(s, "ro_king", G + "_ro_br", G + "_ka_in", "s10_reckoning_6", KC,
                () => PlayerIsKing && !SotorRoyalCourtship.KingRoad && Here(K.CountessAgent) && Join(K.CountessAgent) && Join(K.RowanAgent)
                      && K.BringToTalk(K.CountessAgent, K.RowanAgent), null, P + 4);

            Say(s, "ro_merc", G + "_ro_br", G + "_ro_merc2", "s10_you_are_a_mercenary_1", KE, () => PlayerServesNoKing, null, P + 3);
            Say(s, "ro_merc2", G + "_ro_merc2", G + "_ro_br2", "sotor_vp2_rw_why_vassal", KC);

            Say(s, "ro_wed_late", "start", G + "_ro_wd1", "s10_you_are_married_1", KE,
                () => IsKeepElder && SotorBloodPath.OnPath && Step == SotorBloodPath.RoyalOrders && PlayerMarried && Here(K.CountessAgent)
                      && Begin() && ResetAsked() && Join(K.CountessAgent, K.HalderAgent) && K.BringToTalk(K.CountessAgent, K.HalderAgent)
                      && SetMarriedSpouse(), null, P + 9);

            Say(s, "ro_wed2", G + "_ro_br2", G + "_ro_wd1", "s10_you_are_married_1", KE, () => PlayerMarried && SetMarriedSpouse(), null, P + 2);
            Say(s, "ro_fam2", G + "_ro_br2", Close, "s10_marry_into_the_family_1", KE, null, ToRoyalOrders, P + 1);

            Say(s, "ro_wedr", G + "_ro_br", Close, "sotor_vp2_ro_wed_royal", KC, () => PlayerMarried && SpouseIsRoyal && SetMarriedSpouse(),
                () => { ToRoyalOrders(); SpouseIsTheBride(); }, P + 3);
            Say(s, "ro_wed", G + "_ro_br", G + "_ro_wd1", "s10_you_are_married_1", KE, () => PlayerMarried && SetMarriedSpouse(), null, P + 2);
            Say(s, "ro_wd1h", G + "_ro_wd1", G + "_ro_wd2", "sotor_vp2_rw_wed_priest_halder", KC, () => HalderHere, null, P + 1);
            Say(s, "ro_wd1c", G + "_ro_wd1", G + "_ro_wd2", "sotor_vp2_rw_wed_priest", KC);
            Say(s, "ro_wd2", G + "_ro_wd2", G + "_ro_mch", "sotor_vp2_rw_wed_mockery", KE);

            Opt(s, "ro_wa", G + "_ro_mch", G + "_ro_wa", "s10_you_are_married_opt_a", null, null, 103, LastOr(KE));
            Say(s, "ro_wa_r", G + "_ro_wa", G + "_ro_wa2", "sotor_vp2_rw_wed_of_course", KC);
            Run(s, "ro_wah", G + "_ro_wa2", G + "_ro_wae", () => HalderHere, null, P + 1,
                (KH, "sotor_vp2_rw_wed_halder_1"), (KH, "sotor_vp2_rw_wed_halder_2"), (KC, "sotor_vp2_rw_wed_thanks"));
            Say(s, "ro_wac", G + "_ro_wa2", G + "_ro_wae", "sotor_vp2_rw_wed_rite", KC);
            Say(s, "ro_wae", G + "_ro_wae", Close, "sotor_vp2_rw_wed_farce", KE, null, () => { PutAsideSpouse(); ToRoyalOrders(); });

            Opt(s, "ro_waa", G + "_ro_mch", G + "_ro_waa", "sotor_vp2_rw_wed_opt_elder", null, null, 102, LastOr(KE));
            Run(s, "ro_waa", G + "_ro_waa", Close, null, () => { PutAsideSpouse(); ToRoyalOrders(); }, P, (KE, "sotor_vp2_rw_wed_sire_1"), (KE, "sotor_vp2_rw_wed_sire_2"));

            Opt(s, "ro_wb", G + "_ro_mch", G + "_ro_mb", "s10_you_are_married_opt_b", () => !_asked.Contains("ro_wb"), () => _asked.Add("ro_wb"), 101, LastOr(KE));
            Say(s, "ro_wb_r", G + "_ro_mb", G + "_ro_mch", "s10_you_are_married_2", KC);
            Opt(s, "ro_wc", G + "_ro_mch", G + "_ro_mc", "s10_you_are_married_opt_c", () => _asked.Contains("ro_wb"), null, 100, LastOr(KE));
            Run(s, "ro_wc", G + "_ro_mc", Close, null, () => { TheCountessSeesToIt(); ToRoyalOrders(); }, P, (KC, "s10_you_are_married_3"), (KE, "s10_you_are_married_4"));

            Opt(s, "ro_wd", G + "_ro_mch", G + "_ro_wl", "sotor_vp2_rw_wed_opt_love", () => !_asked.Contains("ro_wd"), () => _asked.Add("ro_wd"), 99, LastOr(KE));
            Run(s, "ro_wlk", G + "_ro_wl", G + "_ro_mch", () => SpouseIsKindred, null, P + 1,
                (KE, "sotor_vp2_rw_wed_love_kin_1"), (KC, "sotor_vp2_rw_wed_love_kin_2"));
            Run(s, "ro_wlh", G + "_ro_wl", G + "_ro_mch", null, null, P,
                (KE, "sotor_vp2_rw_wed_love_human_1"), (KC, "sotor_vp2_rw_wed_love_human_2"));

            Say(s, "ro_fam", G + "_ro_br", Close, "s10_marry_into_the_family_1", KE, () => !SotorRoyalCourtship.KingRoad, ToRoyalOrders, P + 1);

            Say(s, "ro_fam_k", G + "_ro_br", Close, "sotor_vp2_ka_orders", KE, () => SotorRoyalCourtship.KingRoad, ToRoyalOrders, P + 1);

            Say(s, "rc_wed", "lord_conclude_courtship_stage_2", Close, "sotor_vp2_rc_wed_line", null,
                () =>
                {
                    Hero h = Hero.OneToOneConversationHero;
                    return SotorRoyalCourtship.Courting && SotorRoyalCourtship.IsRoyalTarget(h) && h.Spouse != null && h.Spouse.IsAlive
                           && SotorRoyalCourtship.SetSpouseOf(h);
                },
                () => { SotorRoyalCourtship.SetBeloved(Hero.OneToOneConversationHero); LeaveEncounter(); }, P + 20);

            const string Discuss = "lord_talk_speak_diplomacy_2";
            Opt(s, "rc_widow", Discuss, G + "_rc_widow", "sotor_vp2_rc_widow_opt", () =>
            {
                Hero h = Hero.OneToOneConversationHero;
                return SotorRoyalCourtship.Courting && Hero.MainHero.Spouse == null && h != null && h == SotorRoyalCourtship.Beloved
                       && h.Spouse == null && !SotorRoyalCourtship.Promised(h) && SotorRoyalCourtship.SetHeadOf(h) != null;
            }, () => SotorRoyalCourtship.SentToHead(Hero.OneToOneConversationHero), 110);
            Say(s, "rc_widow_lead", G + "_rc_widow", "lord_pretalk", "sotor_vp2_rc_widow_lead", null,
                () => Hero.OneToOneConversationHero?.Clan?.Leader == Hero.OneToOneConversationHero, null, P + 1);
            Say(s, "rc_widow_head", G + "_rc_widow", "lord_pretalk", "sotor_vp2_rc_widow_head");

            Opt(s, "br", Discuss, G + "_br_1", "sotor_vp2_br_opt", () =>
            {
                Hero h = Hero.OneToOneConversationHero;
                return SotorRoyalCourtship.Courting && Hero.MainHero.Spouse == null && IsRoyalMatch(h) && SotorRoyalCourtship.Promised(h)
                       && !(SotorBloodPath.Flag(SotorRoyalCourtship.KBrideAgreed) && SotorBloodPath.Bride() == h);
            }, null, 110);
            Say(s, "br_1", G + "_br_1", G + "_br_2", "sotor_vp2_br_open");
            Opt(s, "br_a", G + "_br_2", G + "_br_3", "sotor_vp2_br_pitch", null, null, 101);
            Opt(s, "br_x", G + "_br_2", "lord_pretalk", "sotor_vp2_br_later", null, null, 90);
            Say(s, "br_2", G + "_br_3", G + "_br_4", "s10_the_bride_1");
            Opt(s, "br_b", G + "_br_4", G + "_bk_1", "s10_the_bride_pl_1", null, null, 100);

            Opt(s, "br_b_x", G + "_br_4", Close, "sotor_vp2_br_later", null, null, 90);

            Say(s, "bk_1", G + "_bk_1", G + "_bk_2", "s10_the_blood_kiss_1");
            Opt(s, "bk_a", G + "_bk_2", G + "_bk_3", "s10_the_blood_kiss_pl_1", null, null, 100);
            Opt(s, "bk_x", G + "_bk_2", Close, "sotor_vp2_br_later", null, null, 90);

            Run(s, "bk_r", G + "_bk_3", Close, null, BrideAgrees, P,
                (null, "s10_the_blood_kiss_2"), (null, "s10_the_blood_kiss_3"));

            Opt(s, "pl", "sotor_bk_cak_ch", G + "_pl_praise", "sotor_vp2_pl_opt",
                () => IsKeepCountess && SotorBloodPath.OnPath
                      && (Step == SotorBloodPath.BrideTurned
                          || Step < SotorBloodPath.BrideTurned && SotorBloodPath.Flag(SotorRoyalCourtship.KBrideAgreed) && SotorBloodPath.Bride()?.IsAlive == true)
                      && SotorRoyalCourtship.SetBrideNames(SotorBloodPath.Bride()),
                () => ResetAsked(), 110);
            Say(s, "pl_praise", G + "_pl_praise", G + "_pl_plan", "sotor_vp2_pl_praise", null, null, TurnTheBride);
            Say(s, "pl_plan", G + "_pl_plan", G + "_pl_ch", "s10_the_plan_1");
            Opt(s, "pl_a", G + "_pl_ch", G + "_pl_a", "s10_the_plan_opt_a", null, () =>
            {
                SotorBloodPath.SetStep(SotorBloodPath.PlanHeard);

                SotorRoyalCourtship.LogWedding();
            }, 101);
            Say(s, "pl_a_r", G + "_pl_a", Close, "s10_the_plan_2");
            Opt(s, "pl_b", G + "_pl_ch", G + "_pl_b", "s10_the_plan_opt_b", () => !_asked.Contains("pl_b"), () => _asked.Add("pl_b"), 102);
            Say(s, "pl_b_r", G + "_pl_b", G + "_pl_ch", "s10_the_plan_3");

            Opt(s, "pl_w", G + "_pl_ch", G + "_pl_w", "sotor_vp2_pl_opt_what", () => !_asked.Contains("pl_w"), () => _asked.Add("pl_w"), 103);
            Say(s, "pl_w_r", G + "_pl_w", G + "_pl_ch", "sotor_vp2_pl_what_r");
        }

        private static void ToRoyalOrders()
        {
            bool fresh = Step < SotorBloodPath.RoyalOrders || _kingRoadFresh;
            _kingRoadFresh = false;

            if (Step < SotorBloodPath.RoyalOrders) SotorBloodPath.SetStep(SotorBloodPath.RoyalOrders);
            if (!fresh) return;
            if (SotorRoyalCourtship.KingRoad) Note("sotor_vp2_log_royal_king", null, null);
            else Note("sotor_vp2_rw_goal_royal", "KINGDOM", ServedRealm?.Name);
        }

        private static bool _kingRoadFresh;

        private static void TakeKingRoad()
        {
            _kingRoadFresh = !SotorBloodPath.Flag(SotorRoyalCourtship.KKingRoad);
            SotorBloodPath.SetFlag(SotorRoyalCourtship.KKingRoad);
            SotorLog.Info($"Path of Blood: the king's road taken; {SotorRoyalCourtship.RoyalRealms().Count} other royal house(s) stand "
                          + $"({string.Join(", ", SotorRoyalCourtship.RoyalRealms().Select(k => k.Name.ToString()))}).");
        }

        private static bool Furnish()
        {
            if (Step == SotorBloodPath.Furnishing) SotorBloodPath.SetStep(SotorBloodPath.Furnished);
            return true;
        }

        internal static bool HeardKnight()
        {
            SotorBloodPath.SetFlag(SotorBloodEnd.KHeardKnight);
            return true;
        }

        private static void AgainstCountess()
        {
            SotorBloodPath.SetFlag(SotorBloodEnd.KExiled);
            SotorBloodPath.SetFlag(SotorBloodPath.KIsKing);
            Campaign.Current.ConversationManager.ConversationEndOneShot += K.StartReckoning;
            SotorLog.Info("Path of Blood: the king's answer: you stand with the Elder; against the Countess.");
        }

        private static void AgainstElder()
        {
            SotorBloodPath.SetFlag(SotorBloodEnd.KAgainstElder);
            SotorBloodPath.SetFlag(SotorBloodPath.KIsKing);
            Campaign.Current.ConversationManager.ConversationEndOneShot += K.StartReckoning;
            SotorLog.Info("Path of Blood: the king's answer: you stand with the Countess; against the Elder.");
        }

        private static void AddSides(CampaignGameStarter s, string key, string hub, string optA, string optB, string outA, string outB,
            ConversationSentence.OnConsequenceDelegate onA, ConversationSentence.OnConsequenceDelegate onB, Func<Agent> elder, Func<Agent> countess)
        {
            Opt(s, key + "_a", hub, G + "_" + key + "_a", optA, null, null, 101, LastOr(elder));
            Say(s, key + "_a_r", G + "_" + key + "_a", G + "_" + key + "_ach", "s10_sides_countess_1", countess);
            Opt(s, key + "_a1", G + "_" + key + "_ach", outA, "s10_sides_opt_choice", null, onA, 101, countess);
            Opt(s, key + "_a2", G + "_" + key + "_ach", G + "_" + key + "_a2", "s10_sides_opt_wait", null, null, 100, countess);
            Say(s, key + "_a2_r", G + "_" + key + "_a2", hub, "s10_sides_countess_2", countess);
            Opt(s, key + "_b", hub, G + "_" + key + "_b", optB, null, null, 100, countess);
            Say(s, key + "_b_r", G + "_" + key + "_b", G + "_" + key + "_bch", "s10_sides_elder_2", elder);
            Opt(s, key + "_b1", G + "_" + key + "_bch", outB, "s10_sides_opt_choice", null, onB, 101, elder);
            Opt(s, key + "_b2", G + "_" + key + "_bch", G + "_" + key + "_b2", "s10_sides_opt_wait", null, null, 100, elder);
            Say(s, key + "_b2_r", G + "_" + key + "_b2", hub, "s10_sides_elder_1", elder);
        }

        private static void AddSides(CampaignGameStarter s, string key, string hub, string optA, string optB, Action onA, Action onB,
            Func<Agent> elder, Func<Agent> countess)
        {
            AddSides(s, key, hub, optA, optB, Close, Close, () => onA(), () => onB(), elder, countess);
        }

        private static bool InTalk(Agent a) =>
            a != null && Campaign.Current?.ConversationManager?.ConversationAgents?.Any(c => (object)c == a) == true;

        private static void PutAsideSpouse()
        {
            Hero me = Hero.MainHero, spouse = me?.Spouse;
            if (spouse == null) return;
            try
            {

                SotorDramalordCompat.EndMarriage(me, spouse);
                spouse.Spouse = null;
                me.Spouse = null;
                Note("sotor_vp2_rw_divorced", "NAME", spouse.Name);
                SotorLog.Info($"Path of Blood: {spouse.Name} put aside (unmarried).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Path of Blood: putting the spouse aside failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void TheCountessSeesToIt()
        {
            Hero spouse = Hero.MainHero?.Spouse;
            if (spouse == null || !spouse.IsAlive) return;
            try
            {

                SotorDramalordCompat.EndMarriage(Hero.MainHero, spouse);
                TaleWorlds.CampaignSystem.Actions.KillCharacterAction.ApplyByMurder(spouse, SotorMentorHeroes.Countess(false), true);
                SotorBloodPath.SetFlag(SotorBloodEnd.KSpouseRemoved);
                SotorLog.Info($"Path of Blood: the Countess saw to {spouse.Name} ({(spouse.IsAlive ? "STILL ALIVE (a mod kept them)" : "dead")}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Path of Blood: the Countess's errand failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void LeaveEncounter()
        {
            try { if (TaleWorlds.CampaignSystem.Encounters.PlayerEncounter.Current != null) TaleWorlds.CampaignSystem.Encounters.PlayerEncounter.LeaveEncounter = true; } catch { }
        }

        private static void BrideAgrees()
        {
            Hero h = Hero.OneToOneConversationHero;
            if (h == null) return;
            SotorBloodPath.SetBride(h);
            SotorBloodPath.SetFlag(SotorRoyalCourtship.KBrideAgreed);
            SotorRoyalCourtship.SetBrideNames(h);
            SotorRoyalCourtship.Journal("sotor_vp2_rc_log_agreed");
            SotorLog.Info($"Path of Blood: {h.Name} ({h.StringId}) agrees to join the Order; the Countess will turn her.");
        }

        private static void TurnTheBride()
        {
            if (Step >= SotorBloodPath.BrideTurned) return;
            Hero h = SotorBloodPath.Bride();
            if (h == null || !h.IsAlive) return;
            SotorBloodPath.SetStep(SotorBloodPath.BrideTurned);
            Note("sotor_vp2_rw_bride_turned", "NAME", h.Name);
            SotorBloodKissBehavior.TurnBride(h);
            SotorLog.Info($"Path of Blood: the Countess turns {h.Name} ({h.StringId}); the bride of the Red Wedding.");
        }

        private static readonly Func<Agent> ME = () => M.ElderAgent;
        private static readonly Func<Agent> MR = () => M.RowanAgent;

        private static void AddMassacre(CampaignGameStarter s)
        {

            Run(s, "ma_r", "start", Close,
                () => Is(Opened, M.ElderAgent) && M.CurrentBeat == M.Beat.Talking && Here(M.RowanAgent) && Begin() && Join(M.RowanAgent), null, P + 13,
                (ME, "s11_the_elders_way_9"), (MR, "s11_the_elders_way_10"), (ME, "s11_the_elders_way_11"));

            Say(s, "ma_7", "start", Close, "s11_the_elders_way_9", ME,
                () => Is(Opened, M.ElderAgent) && M.CurrentBeat == M.Beat.Talking && Begin(), null, P + 12);

            Say(s, "ma_again", "start", Close, "s11_the_elders_way_9", null,
                () => Is(Opened, M.ElderAgent) && M.Current != null && Begin(), null, P + 2);
        }

        private static readonly Func<Agent> RC = () => R.CountessAgent;
        private static readonly Func<Agent> RH = () => R.HalderAgent;
        private static readonly Func<Agent> RE = () => R.ElderAgent;

        private static void AddCountessReturns(CampaignGameStarter s)
        {

            Say(s, "crg", "start", Close, "s11_the_countess_returns_10", RE,
                () => Is(Opened, R.ElderAgent) && R.CurrentBeat == R.Beat.GateTalk && Begin(), null, P + 13);

            Say(s, "krg", "start", Close, "s11_the_countess_returns_10", () => RD.ElderAgent,
                () => Is(Opened, RD.ElderAgent) && RD.CurrentBeat == RD.Beat.GateTalk && Begin(), null, P + 13);

            Say(s, "cr", "start", G + "_cr_2", "s11_the_countess_returns_1", RC,
                () => Is(Opened, R.CountessAgent) && R.CurrentBeat == R.Beat.Talking && Begin(), null, P + 12);
            Say(s, "cr_2h", G + "_cr_2", G + "_cr_h", "s11_the_countess_returns_11", RC, () => Here(R.HalderAgent) && Join(R.HalderAgent), null, P + 1);
            Say(s, "cr_2", G + "_cr_2", Close, "s11_the_countess_returns_11", RC, null, R.Fight, P);
            Run(s, "cr_h", G + "_cr_h", Close, null, R.Fight, P, (RC, "s11_the_countess_returns_2"), (RH, "s11_the_countess_returns_3"));

            Run(s, "crd", "start", Close,
                () => Is(Opened, R.CountessAgent) && R.CurrentBeat == R.Beat.Defeated && Begin() && Join(R.ElderAgent) && HeardKnight(), null, P + 12,
                (RC, "s11_the_countess_returns_5"), (RC, "s11_the_countess_returns_6"));

            Run(s, "cre", "start", Close, () => Is(Opened, R.ElderAgent) && R.CurrentBeat == R.Beat.AfterTalk && Begin(), null, P + 12,
                (RE, "s11_the_countess_returns_7"), (RE, "s11_the_countess_returns_8"));

            Say(s, "rsp", "start", G + "_rsp_ch", "sotor_vp2_rsp_offer", null, () =>
            {
                Hero h = Hero.OneToOneConversationHero;
                return h != null && h == SotorBloodKeep.RowanHero && SotorBloodPath.OnPath && Step == SotorBloodPath.CountessReturned
                       && !SotorBloodPath.Flag(SotorBloodEnd.KLastSparOffered) && Mission.Current == null && Begin();
            }, null, P + 12);
            Opt(s, "rsp_a", G + "_rsp_ch", Close, "s11_the_countess_returns_opt_a", null, () =>
            {
                SotorBloodPath.SetFlag(SotorBloodEnd.KLastSparOffered);
                Campaign.Current.ConversationManager.ConversationEndOneShot += () =>
                    SotorBloodEndFlow.OpenAfterThisMission(() => N.Open(N.Mode.Spar), "Rowan's last spar");
            }, 101);
            Opt(s, "rsp_b", G + "_rsp_ch", G + "_rsp_b", "s11_the_countess_returns_opt_b", null, () => SotorBloodPath.SetFlag(SotorBloodEnd.KLastSparOffered), 100);
            Say(s, "rsp_b_r", G + "_rsp_b", Close, "sotor_vp2_rsp_no_r");
        }

        private static readonly Func<Agent> WK = () => W.KingAgent ?? W.PriestAgent;
        private static readonly Func<Agent> WN = () => W.NobleAgent ?? W.KingAgent;
        private static readonly Func<Agent> WP = () => W.PriestAgent;
        private static readonly Func<Agent> WB = () => W.BrideAgent;
        private static readonly Func<Agent> WC = () => W.CountessAgent;
        private static readonly Func<Agent> WE = () => W.ElderAgent;
        private static readonly Func<Agent> WR = () => W.RowanAgent;

        private static bool BrideNamed()
        {
            try
            {
                MBTextManager.SetTextVariable("SPOUSE_NAME", W.BrideName);
                MBTextManager.SetTextVariable("BRIDE_NAME", W.BrideName);
            }
            catch { }
            return true;
        }

        private sealed class LineDeck
        {
            private readonly string[] _ids;
            private readonly List<int> _deck = new List<int>();
            private int _last = -1;

            public LineDeck(string prefix, int count)
            {
                _ids = Enumerable.Range(1, count).Select(i => prefix + i).ToArray();
            }

            public string Next()
            {
                if (_deck.Count == 0)
                {
                    _deck.AddRange(Enumerable.Range(0, _ids.Length).OrderBy(_ => MBRandom.RandomFloat));
                    if (_deck.Count > 1 && _deck[0] == _last)
                    {
                        _deck.RemoveAt(0);
                        _deck.Add(_last);
                    }
                }
                int pick = _deck[0];
                _deck.RemoveAt(0);
                _last = pick;
                return _ids[pick];
            }
        }

        private static readonly LineDeck OurLordsDeck = new LineDeck("sotor_vp2_rw_ours_", 10);
        private static readonly LineDeck TheirLordsDeck = new LineDeck("sotor_vp2_rw_theirs_", 10);
        private static readonly LineDeck GuestsDeck = new LineDeck("sotor_vp2_rw_guest_", 12);
        private static readonly LineDeck ServersDeck = new LineDeck("sotor_vp2_rw_server_", 4);
        private static readonly LineDeck DancersDeck = new LineDeck("sotor_vp2_rw_dancer_", 4);

        private static bool AtFeast(Agent who) => W.CurrentBeat == W.Beat.Feast && Is(Opened, who);

        private static void DeckLine(CampaignGameStarter s, string id, LineDeck deck, Func<Agent, bool> who, int priority)
        {
            s.AddDialogLine(G + "_" + id, "start", Close, "{SOTOR_RW_LINE}", () =>
            {
                if (W.CurrentBeat != W.Beat.Feast || !who(Opened as Agent)) return false;
                Begin();
                BrideNamed();
                MBTextManager.SetTextVariable("SOTOR_RW_LINE", SotorText.GetObject(deck.Next()));
                return true;
            }, null, priority);
        }

        private static void AddWeddingMingling(CampaignGameStarter s)
        {

            Say(s, "rwk", "start", G + "_rwk_ch", "s10_the_wedding_1", WK,
                () => AtFeast(W.KingAgent) && !W.Asked("king") && Begin() && BrideNamed(), () => W.Ask("king"), P + 13);
            Say(s, "rwk2", "start", G + "_rwk_ch", "sotor_vp2_rw_k_again", WK,
                () => AtFeast(W.KingAgent) && W.Asked("king") && Begin() && BrideNamed(), null, P + 13);
            Opt(s, "rwk_o1", G + "_rwk_ch", G + "_rwk_r1", "sotor_vp2_rw_k_opt_thanks", () => !W.Asked("king_1"), () => W.Ask("king_1"), 103, WK);
            Say(s, "rwk_r1", G + "_rwk_r1", G + "_rwk_ch", "sotor_vp2_rw_k_thanks", WK);
            Opt(s, "rwk_o2", G + "_rwk_ch", G + "_rwk_r2", "sotor_vp2_rw_k_opt_hall", () => !W.Asked("king_2"), () => W.Ask("king_2"), 102, WK);
            Say(s, "rwk_r2", G + "_rwk_r2", G + "_rwk_ch", "sotor_vp2_rw_k_hall", WK);
            Opt(s, "rwk_o3", G + "_rwk_ch", G + "_rwk_r3", "sotor_vp2_rw_k_opt_bye", null, null, 100, WK);
            Say(s, "rwk_r3", G + "_rwk_r3", Close, "sotor_vp2_rw_k_bye", WK);

            Say(s, "rwg", "start", G + "_rwg_k", "s10_the_wedding_2", WN,
                () => AtFeast(W.NobleAgent) && W.Greeting && Begin() && BrideNamed() && Join(W.KingAgent),
                () => { W.Greeted(); W.Ask("noble"); W.Ask("king"); }, P + 14);
            Say(s, "rwg_k", G + "_rwg_k", G + "_rwk_ch", "s10_the_wedding_1", WK);

            Say(s, "rwn", "start", Close, "s10_the_wedding_2", WN,
                () => AtFeast(W.NobleAgent) && !W.Asked("noble") && Begin(), () => W.Ask("noble"), P + 13);

            Say(s, "rwb", "start", G + "_rwb_ch", "sotor_vp2_rw_b_pale", WB,
                () => AtFeast(W.BrideAgent) && !W.Asked("bride") && Begin() && BrideNamed(), () => W.Ask("bride"), P + 13);

            Opt(s, "rwb_o1", G + "_rwb_ch", G + "_rwb_r1", "sotor_vp2_rw_b_opt_radiant", null, null, 101, WB);
            Say(s, "rwb_r1", G + "_rwb_r1", G + "_rwb_end", "sotor_vp2_rw_b_radiant", WB);
            Opt(s, "rwb_o2", G + "_rwb_ch", G + "_rwb_r2", "sotor_vp2_rw_b_opt_little", null, null, 100, WB);
            Say(s, "rwb_r2", G + "_rwb_r2", G + "_rwb_end", "sotor_vp2_rw_b_little", WB);
            Say(s, "rwb_end", G + "_rwb_end", Close, "sotor_vp2_rw_b_again", WB);
            Say(s, "rwb2", "start", Close, "sotor_vp2_rw_b_again", WB,
                () => AtFeast(W.BrideAgent) && W.Asked("bride") && Begin(), null, P + 13);

            Say(s, "rwc", "start", Close, "sotor_vp2_rw_c_line", WC, () => AtFeast(W.CountessAgent) && Begin(), null, P + 13);
            Say(s, "rwe", "start", Close, "sotor_vp2_rw_e_line", WE, () => AtFeast(W.ElderAgent) && Begin(), null, P + 13);
            Say(s, "rwr", "start", Close, "sotor_vp2_rw_r_line", WR, () => AtFeast(W.RowanAgent) && Begin(), null, P + 13);

            Say(s, "rwp0", "start", G + "_rwp_r0", "sotor_vp2_rw_p_greet", WP,
                () => AtFeast(W.PriestAgent) && !W.Asked("priest") && Begin(), () => W.Ask("priest"), P + 14);
            Say(s, "rwp0_r", G + "_rwp_r0", G + "_rwp_ch", "sotor_vp2_rw_p_ready", WP);
            Say(s, "rwp", "start", G + "_rwp_ch", "sotor_vp2_rw_p_ready", WP, () => AtFeast(W.PriestAgent) && Begin(), null, P + 13);
            Opt(s, "rwp_adv", G + "_rwp_ch", G + "_rwp_adv", "sotor_vp2_rw_p_opt_advice", () => !W.Asked("priest_adv"), () => W.Ask("priest_adv"), 101, WP);
            Say(s, "rwp_adv_r", G + "_rwp_adv", G + "_rwp_ch", "sotor_vp2_rw_p_advice", WP);
            Opt(s, "rwp_go", G + "_rwp_ch", G + "_rwp_go", "sotor_vp2_rw_p_opt_begin", null, null, 102, WP);
            Say(s, "rwp_go_r", G + "_rwp_go", Close, "sotor_vp2_rw_p_begin", WP, null, W.BeginVows);
            Opt(s, "rwp_wait", G + "_rwp_ch", G + "_rwp_wait", "sotor_vp2_rw_p_opt_wait", null, null, 100, WP);
            Say(s, "rwp_wait_r", G + "_rwp_wait", Close, "sotor_vp2_rw_p_wait", WP);

            DeckLine(s, "rwl_g", GuestsDeck, W.IsGuest, P + 12);
            DeckLine(s, "rwl_s", ServersDeck, W.IsServer, P + 12);
            DeckLine(s, "rwl_d", DancersDeck, W.IsDancer, P + 12);
        }

        private static void AddWedding(CampaignGameStarter s)
        {

            Run(s, "rw", "start", G + "_rw_ido",
                () => Is(Opened, W.PriestAgent) && W.CurrentBeat == W.Beat.Vows && Begin() && BrideNamed()
                      && Join(W.PriestAgent, W.BrideAgent, W.CountessAgent, W.ElderAgent),
                null, P + 12,
                (WP, "sotor_vp2_rw_p_open_1"), (WP, "sotor_vp2_rw_p_open_2"), (WP, "s10_the_wedding_3"));
            Opt(s, "rw_ido", G + "_rw_ido", G + "_rw_after", "s10_the_wedding_pl_1", null, null, 100, WP);

            Opt(s, "rw_ido2", G + "_rw_ido", G + "_rw_after", "sotor_vp2_rw_opt_till_death", null, null, 99, WP);

            Run(s, "rw_after", G + "_rw_after", G + "_rw_doors", null, W.Vows, P,
                (WP, "s10_the_wedding_4"), (WB, "s10_the_wedding_5"), (WP, "sotor_vp2_rw_p_wed"));

            Say(s, "rw_doors", G + "_rw_doors", G + "_rw_now", "s10_the_wedding_6", WC, null, W.DoorsClose);
            Say(s, "rw_now", G + "_rw_now", Close, "s10_the_wedding_7", WC);

            s.AddDialogLine(G + "_rwl_o", "start", Close, "{SOTOR_RW_LINE}", () =>
            {
                if (W.CurrentBeat != W.Beat.Feast || !W.IsOurLord(Opened as Agent)) return false;
                Begin();
                MBTextManager.SetTextVariable("SOTOR_RW_LINE", SotorText.GetObject(OurLordsDeck.Next()));
                return true;
            }, null, P + 12);
            s.AddDialogLine(G + "_rwl_t", "start", Close, "{SOTOR_RW_LINE}", () =>
            {
                if (W.CurrentBeat != W.Beat.Feast || !W.IsTheirLord(Opened as Agent)) return false;
                Begin();
                BrideNamed();
                MBTextManager.SetTextVariable("SOTOR_RW_LINE", SotorText.GetObject(TheirLordsDeck.Next()));
                return true;
            }, null, P + 12);
            AddWeddingMingling(s);

            Run(s, "ah", "start", G + "_ah_f5",
                () => (Is(Opened, W.CountessAgent) || Is(Opened, W.ElderAgent)) && W.CurrentBeat == W.Beat.AfterTalk && Begin() && ResetAsked()
                      && Join(W.ElderAgent, W.CountessAgent, W.RowanAgent),
                null, P + 12,
                (WC, "s10_after_the_hall_1"), (WE, "s10_after_the_hall_2"), (WE, "s10_after_the_hall_3"), (WE, "s10_after_the_hall_4"),
                (WC, "s10_after_the_hall_5"), (WE, "s10_after_the_hall_6"), (WC, "s10_after_the_hall_7"), (WE, "s10_after_the_hall_8"),
                (WC, "s11_the_falling_out_1"), (WC, "s11_the_falling_out_2"), (WC, "s11_the_falling_out_3"), (WE, "s11_the_falling_out_4"));

            Say(s, "ah_5r", G + "_ah_f5", G + "_ah_rw", "s11_the_falling_out_5", WE, () => Here(W.RowanAgent), null, P + 1);
            Say(s, "ah_5", G + "_ah_f5", G + "_ah_ch", "s11_the_falling_out_5", WE, null, null, P);
            Run(s, "ah_rw", G + "_ah_rw", G + "_ah_ch", null, null, P, (WR, "s11_the_falling_out_6"), (WR, "s11_the_falling_out_7"));

            AddSides(s, "ah", G + "_ah_ch", "s11_the_falling_out_opt_a", "s11_the_falling_out_opt_b", G + "_ah_ew", G + "_ah_cw",
                () => W.ChooseWay(SotorBloodPath.SchismElder), () => W.ChooseWay(SotorBloodPath.SchismCountess), WE, WC);

            Say(s, "ah_ew1", G + "_ah_ew", G + "_ah_ew2", "s11_the_elders_way_1", WE);
            Say(s, "ah_ew2", G + "_ah_ew2", G + "_ah_ew3", "s11_the_elders_way_2", WC, null, W.CountessToBats);
            Say(s, "ah_ew3", G + "_ah_ew3", Close, "s11_the_elders_way_3", WE, null, W.CountessFlees);

            Say(s, "ah_cw_r", G + "_ah_cw", G + "_ah_cw2", "s11_the_countesss_way_1", WE, () => Here(W.RowanAgent), null, P + 1);
            Say(s, "ah_cw", G + "_ah_cw", G + "_ah_cwc", "s11_the_countesss_way_1", WE, null, null, P);
            Run(s, "ah_cw2", G + "_ah_cw2", G + "_ah_cwc", null, null, P,
                (WR, "s11_the_countesss_way_2"), (WE, "s11_the_countesss_way_3"), (WR, "s11_the_countesss_way_4"));
            Say(s, "ah_cwc", G + "_ah_cwc", Close, "sotor_vp2_countesss_way_come", WC);
        }

        private static bool OutsideNow()
        {

            Hero h = Hero.OneToOneConversationHero;
            return h != null && h.StringId == SotorMentorHeroes.CountessId && Mission.Current == null && SotorBloodPath.OnPath
                   && !SotorBloodPath.Flag(SotorBloodEnd.KBriefed) && SotorBloodPath.AtLeast(SotorBloodPath.WeddingDone)
                   && SotorBloodPath.Before(SotorBloodPath.ElderFaced)
                   && SotorBloodPath.Get(SotorBloodPath.KSchism) == SotorBloodPath.SchismCountess;
        }

        private static bool SetSpouse()
        {
            try
            {
                Hero spouse = Hero.MainHero?.Spouse ?? SotorBloodPath.Bride();
                if (spouse?.CharacterObject != null) Helpers.StringHelpers.SetCharacterProperties("SPOUSE", spouse.CharacterObject);
            }
            catch { }
            return true;
        }

        private static void AddOutsideTheCity(CampaignGameStarter s)
        {
            Func<Agent> pc = () => PBK.CountessAgent;

            AddCountessPlan(s, "pd", () => (Is(Opened, PBK.CountessAgent) && PBK.CurrentBeat == PBK.Beat.Briefing)
                                           || (!PBK.UseOld && PBK.Needed && OutsideNow()), pc, true);
            AddCountessPlan(s, "oc", () => OutsideNow() && !PBK.Needed, null, false);
            SotorNativePrisonBreak.AddDialogs(s);
        }

        private static void AddCountessPlan(CampaignGameStarter s, string key, Func<bool> when, Func<Agent> her, bool atDoor)
        {
            string K(string tail) => key + "_" + tail;
            string N(string tail) => G + "_" + key + "_" + tail;
            string Top = N("ch");
            if (atDoor)
            {

                Run(s, key, "start", Top, () => when() && Begin() && ResetAsked() && SetSpouse(), null, P + 13,
                    (her, "s11_outside_the_city_1"), (her, "s11_outside_the_city_2"), (her, "sotor_vp2_oc_spouse_1"), (her, "sotor_vp2_oc_spouse_2"),
                    (her, "sotor_vp2_oc_spouse_3"));
                string Prison = N("pr");

                Opt(s, K("pr"), Top, N("pr_in"), "sotor_vp2_pd_opt_prison", null, null, 104, her);
                Say(s, K("pr_in_r"), N("pr_in"), Prison, "sotor_vp2_pd_prison_r", her);
                Opt(s, K("pw"), Prison, N("pw"), "sotor_vp2_pd_opt_where", () => !_asked.Contains(K("pw")), () => _asked.Add(K("pw")), 103, her);
                Say(s, K("pw_r"), N("pw"), Prison, "sotor_vp2_pd_where_r", her);
                Opt(s, K("ph"), Prison, N("ph"), "sotor_vp2_pd_opt_help", () => !_asked.Contains(K("ph")), () => _asked.Add(K("ph")), 102, her);
                Say(s, K("ph_r"), N("ph"), Prison, "sotor_vp2_pd_help_r", her);
                Opt(s, K("py"), Prison, N("py"), "sotor_vp2_pd_opt_you", () => !_asked.Contains(K("py")), () => _asked.Add(K("py")), 101, her);
                Say(s, K("py_r"), N("py"), Prison, "sotor_vp2_pd_you_r", her);
                Opt(s, K("pr_back"), Prison, N("up"), "sotor_vp2_cak_opt_back", null, null, 90, her);
                Say(s, K("up_r"), N("up"), Top, "sotor_vp2_cl_ask", her);
            }
            else
            {

                Run(s, key, "start", Top, () => when() && Begin() && ResetAsked() && SetSpouse(), null, P + 12,
                    (her, "s11_outside_the_city_1"), (her, "s11_outside_the_city_2"));
            }

            Opt(s, K("d"), Top, N("d"), "s11_outside_the_city_opt_d", null, null, 100, her);
            Say(s, K("d_r"), N("d"), Close, "s11_outside_the_city_11", her, null, SotorBloodEnd.Briefed);
        }

        private static void AddKeepQuestions(CampaignGameStarter s, string key, string hub, Func<Agent> her)
        {
            string K(string tail) => key + "_" + tail;
            string N(string tail) => G + "_" + key + "_" + tail;
            bool RowanAlive() => SotorBloodKeep.RowanJoined && SotorBloodKeep.RowanHero?.IsAlive == true;
            bool ALeft() => !_asked.Contains(K("a1")) || (!_asked.Contains(K("a2")) && RowanAlive());

            Opt(s, K("a"), hub, N("a"), "s11_outside_the_city_opt_a", () => !_asked.Contains(K("a")), () => _asked.Add(K("a")), 103, her);
            Say(s, K("a_r"), N("a"), N("as"), "s11_outside_the_city_4", her);
            Opt(s, K("a1"), N("as"), N("a1"), "s11_outside_the_city_opt_a1", () => !_asked.Contains(K("a1")), () => _asked.Add(K("a1")), 102, her);
            Say(s, K("a1_more"), N("a1"), N("as"), "s11_outside_the_city_5", her, () => ALeft(), null, P + 1);
            Say(s, K("a1_r"), N("a1"), hub, "s11_outside_the_city_5", her);
            Opt(s, K("a2"), N("as"), N("a2"), "s11_outside_the_city_opt_a2", () => !_asked.Contains(K("a2")) && RowanAlive(), () => _asked.Add(K("a2")), 101, her);
            Say(s, K("a2_more"), N("a2"), N("as"), "s11_outside_the_city_6", her, () => ALeft(), null, P + 1);
            Say(s, K("a2_r"), N("a2"), hub, "s11_outside_the_city_6", her);
            Opt(s, K("a_back"), N("as"), N("back"), "sotor_vp2_cak_opt_back", null, null, 90, her);

            Opt(s, K("b"), hub, N("b"), "s11_outside_the_city_opt_b", () => !_asked.Contains(K("b")), () => _asked.Add(K("b")), 102, her);
            Say(s, K("b_r"), N("b"), N("bs"), "s11_outside_the_city_7", her);
            Opt(s, K("b1"), N("bs"), N("b1"), "s11_outside_the_city_opt_b1", null, null, 101, her);
            Say(s, K("b1_r"), N("b1"), hub, "s11_outside_the_city_8", her);
            Opt(s, K("b_back"), N("bs"), N("back"), "sotor_vp2_cak_opt_back", null, null, 90, her);

            Opt(s, K("c"), hub, N("c"), "s11_outside_the_city_opt_c", () => !_asked.Contains(K("c")), () => _asked.Add(K("c")), 101, her);
            Say(s, K("c_r"), N("c"), N("cs"), "s11_outside_the_city_9", her);
            Opt(s, K("c1"), N("cs"), N("c1"), "s11_outside_the_city_opt_c1", null, null, 101, her);
            Say(s, K("c1_r"), N("c1"), hub, "s11_outside_the_city_10", her);
            Opt(s, K("c_back"), N("cs"), N("back"), "sotor_vp2_cak_opt_back", null, null, 90, her);
            Say(s, K("back_r"), N("back"), hub, "sotor_vp2_cl_ask", her);
        }

        private static void AddPrisonBreak(CampaignGameStarter s)
        {
            Say(s, "pb", "start", G + "_pb_ch", "sotor_vp2_pb_spouse_1", () => PBK.SpouseAgent,
                () => Is(Opened, PBK.SpouseAgent) && PBK.CurrentBeat == PBK.Beat.Sneaking && Begin() && SetSpouse(), null, P + 12);
            Opt(s, "pb_go", G + "_pb_ch", G + "_pb_go", "sotor_vp2_pb_opt_go", null, null, 101);
            Say(s, "pb_go_r", G + "_pb_go", Close, "sotor_vp2_pb_spouse_2", () => PBK.SpouseAgent, null, PBK.Escape);
            Opt(s, "pb_wait", G + "_pb_ch", Close, "sotor_vp2_pb_opt_wait", null, null, 100);

            Say(s, "pbn_cell", "start", G + "_pbn_ch", "sotor_vp2_pb_spouse_1", () => SotorPrisonBreakExtras.HerTalkAgent,
                () => Is(Opened, SotorPrisonBreakExtras.HerTalkAgent) && Begin() && SetSpouse(), null, P + 12);
            Opt(s, "pbn_go", G + "_pbn_ch", G + "_pbn_go", "sotor_vp2_pb_opt_go", null, null, 101);
            Say(s, "pbn_go_r", G + "_pbn_go", Close, "sotor_vp2_pb_spouse_2", () => SotorPrisonBreakExtras.HerTalkAgent, null, SotorPrisonBreakExtras.FreeHer);
            Opt(s, "pbn_wait", G + "_pbn_ch", Close, "sotor_vp2_pb_opt_wait", null, null, 100);

            Func<Agent> PX = () => PBK.DoorLeader;
            Say(s, "pbx", "start", G + "_pbx_ch", "sotor_vp2_pb_exemplar_see", PX,
                () => Is(Opened, PBK.DoorLeader) && PBK.DoorTalkOpen && PBK.RowanSendsWord && Begin() && SetSpouse(), null, P + 12);

            Say(s, "pbx_n", "start", Close, "sotor_vp2_pb_exemplar_see_alone", PX,
                () => Is(Opened, PBK.DoorLeader) && PBK.DoorTalkOpen && !PBK.RowanSendsWord && Begin() && SetSpouse(), PBK.DoorTalkDone, P + 12);
            Opt(s, "pbx_w", G + "_pbx_ch", G + "_pbx_w", "sotor_vp2_pb_exemplar_opt_word", () => PBK.RowanSendsWord, null, 101, PX);
            Say(s, "pbx_w_r", G + "_pbx_w", G + "_pbx_w2", "sotor_vp2_pb_exemplar_rowan", PX);
            Say(s, "pbx_w2", G + "_pbx_w2", Close, "sotor_vp2_pb_exemplar_delivered", PX, null, PBK.DoorTalkDone);
            Opt(s, "pbx_a", G + "_pbx_ch", G + "_pbx_r", "sotor_vp2_pb_exemplar_opt_a", null, null, 100, PX);
            Say(s, "pbx_r", G + "_pbx_r", Close, "sotor_vp2_pb_exemplar_order", PX, null, PBK.DoorTalkDone);
        }

        private static readonly Func<Agent> NR = () => N.RowanAgent;
        private static readonly Func<Agent> NE = () => N.ElderAgent;
        private static readonly Func<Agent> NC = () => N.CountessAgent;
        private static readonly Func<Agent> NH = () => N.HalderAgent;
        private static bool At(N.Beat b) => N.Current != null && N.CurrentBeat == b;

        private static void AddCountessNight(CampaignGameStarter s)
        {

            Func<Agent> TC = () => SotorTownStealth.CountessAgent;

            const string TsHub = G + "_ts_ch";
            Run(s, "ts_pb", "start", TsHub,
                () => Is(Opened, SotorTownStealth.CountessAgent) && SotorTownStealth.CurrentBeat == SotorTownStealth.Beat.Briefing
                      && SotorBloodPath.Flag(PBK.KBrideFreed) && Begin() && SetSpouse() && ResetAsked(), null, P + 13,
                (TC, "sotor_vp2_ts_kingdom"), (TC, "s11_outside_the_city_3"), (TC, "sotor_vp2_ts_plan_2"));
            Run(s, "ts", "start", TsHub,
                () => Is(Opened, SotorTownStealth.CountessAgent) && SotorTownStealth.CurrentBeat == SotorTownStealth.Beat.Briefing && Begin() && ResetAsked(),
                null, P + 12,
                (TC, "s11_outside_the_city_3"), (TC, "sotor_vp2_ts_plan_2"));
            AddKeepQuestions(s, "tsq", TsHub, TC);
            Opt(s, "ts_go", TsHub, G + "_ts_go", "sotor_vp2_ts_opt_ready", null, null, 100, TC);

            Opt(s, "ts_go2", TsHub, G + "_ts_go", "sotor_vp2_ts_opt_codger",
                () => new[] { "tsq_a", "tsq_b", "tsq_c" }.Count(k => _asked.Contains(k)) >= 1, null, 99, TC);
            Say(s, "ts_go_r", G + "_ts_go", Close, "s11_the_countesss_way_5", TC);

            Say(s, "cy", "start", G + "_cy_ch", "s11_the_courtyard_1", NR,
                () => Is(Opened, N.RowanAgent) && At(N.Beat.RowanTalk) && Night && Begin() && ResetAsked(), null, P + 12);
            Opt(s, "cy_q", G + "_cy_ch", G + "_cy_q", "s11_the_courtyard_opt_q", () => !_asked.Contains("cy_q"), () => _asked.Add("cy_q"), 102, NR);
            Say(s, "cy_q_r", G + "_cy_q", G + "_cy_ch", "s11_the_courtyard_2", NR);
            Opt(s, "cy_a", G + "_cy_ch", G + "_cy_a", "s11_the_courtyard_opt_a", () => !_asked.Contains("cy_a1"), null, 101, NR);
            Say(s, "cy_a_r", G + "_cy_a", G + "_cy_as", "s11_the_courtyard_3", NR);
            Opt(s, "cy_a1", G + "_cy_as", G + "_cy_a1", "s11_the_courtyard_opt_a1", null, () => _asked.Add("cy_a1"), 100, NR);

            Opt(s, "cy_a2", G + "_cy_as", G + "_cy_a1", "sotor_vp2_cy_opt_pint", null, () => _asked.Add("cy_a1"), 99, NR);
            Opt(s, "cy_b2", G + "_cy_ch", G + "_cy_b", "sotor_vp2_cy_opt_have_it", () => _asked.Contains("cy_a1"), null, 99, NR);
            Run(s, "cy_a1", G + "_cy_a1", G + "_cy_ch", null, null, P, (NR, "s11_the_courtyard_4"), (NR, "s11_the_courtyard_5"));
            Opt(s, "cy_b", G + "_cy_ch", G + "_cy_b", "s11_the_courtyard_opt_b", null, null, 100, NR);
            Say(s, "cy_b_r", G + "_cy_b", Close, "s11_the_courtyard_6", NR, null, N.AskDuel);

            AddRowanFall(s, "cyf", () => Is(Opened, N.RowanAgent) && At(N.Beat.RowanFate) && Night, NR, N.ChooseRowan);

            Say(s, "spf", "start", Close, "s11_the_countess_returns_r_a", NR,
                () => Is(Opened, N.RowanAgent) && At(N.Beat.RowanFate) && N.CurrentMode == N.Mode.Spar && Begin(), null, P + 12);

            Run(s, "tr", "start", Close, () => Is(Opened, N.ElderAgent) && At(N.Beat.ElderTalk) && Night && Begin(), N.AskDuel, P + 12,
                (NE, "s11_the_throne_room_1"), (NE, "s11_the_throne_room_2"), (NE, "s11_the_throne_room_3"));
            AddThroneRoomEnd(s, "n", false,
                () => Is(Opened, N.ElderAgent) && At(N.Beat.ElderFate) && Night,
                () => Is(Opened, N.CountessAgent) && At(N.Beat.OfferTalk),
                () => Is(Opened, N.CountessAgent) && At(N.Beat.CountessFate),
                () => Is(Opened, N.HalderAgent) && At(N.Beat.HalderRelease),
                NE, NC, NH, N.ChooseElder, N.ChooseCountess, N.ChooseCountessFate, N.ChooseHalder);

            Run(s, "ch", "start", G + "_ch_ch", () => Is(Opened, N.ElderAgent) && At(N.Beat.ElderTalk) && !Night && Begin() && ResetAsked(), null, P + 12,
                (NE, "s11_the_challenge_1"), (NE, "s11_the_challenge_2"), (NE, "s11_the_challenge_3"));
            Opt(s, "ch_c1", G + "_ch_ch", G + "_ch_c1", "s11_the_challenge_opt_c1", () => !_asked.Contains("ch_c1"), () => _asked.Add("ch_c1"), 102, NE);
            Say(s, "ch_c1_r", G + "_ch_c1", G + "_ch_ch", "s11_the_challenge_4", NE);
            Opt(s, "ch_c2", G + "_ch_ch", G + "_ch_c2", "s11_the_challenge_opt_c2", () => !_asked.Contains("ch_c2"), () => _asked.Add("ch_c2"), 101, NE);
            Say(s, "ch_c2_r", G + "_ch_c2", G + "_ch_ch", "s11_the_challenge_5", NE);
            Opt(s, "ch_c3", G + "_ch_ch", G + "_ch_c3", "s11_the_challenge_opt_c3", null, null, 100, NE);
            Say(s, "ch_c3_r", G + "_ch_c3", Close, "s11_the_challenge_6", NE, null, N.AskDuel);

            Say(s, "chf", "start", G + "_chf_ch", "s11_the_challenge_7", NE, () => Is(Opened, N.ElderAgent) && At(N.Beat.ElderFate) && !Night && Begin(), null, P + 12);

            Opt(s, "chf_a", G + "_chf_ch", Close, "s11_the_challenge_opt_a", null, () => N.ChooseElder(1), 101, NE);
            Opt(s, "chf_b", G + "_chf_ch", G + "_chf_b", "s11_the_challenge_opt_b", null, () => N.ChooseElder(3), 100, NE);

            Say(s, "chf_b_r", G + "_chf_b", Close, "s11_he_serves_1", NE);

            AddAscensionTalks(s, "n", () => At(N.Beat.AscTalk), NR, NC);
        }

        private static bool Night => N.CurrentMode == N.Mode.Night;

        private static void AddRowanFall(CampaignGameStarter s, string key, Func<bool> when, Func<Agent> rowan, Action<int> choose)
        {
            Say(s, key, "start", G + "_" + key + "_ch", "s11_the_courtyard_7", rowan, () => when() && Begin(), null, P + 12);
            Opt(s, key + "_d", G + "_" + key + "_ch", Close, "s11_the_courtyard_opt_c", null, () => { Butcher(); choose(1); }, 101, rowan);
            Opt(s, key + "_e", G + "_" + key + "_ch", G + "_" + key + "_e", "s11_the_courtyard_opt_d", null, () => choose(2), 100, rowan);
            Say(s, key + "_e_r", G + "_" + key + "_e", Close, "s11_the_courtyard_8", rowan);
        }

        private static void AddThroneRoomEnd(CampaignGameStarter s, string key, bool kingPath, Func<bool> elderFate, Func<bool> offer,
            Func<bool> countessFate, Func<bool> halderRelease, Func<Agent> elder, Func<Agent> countess, Func<Agent> halder,
            Action<int> chooseElder, Action<int> chooseCountess, Action<int> chooseCountessFate, Action<int> chooseHalder)
        {
            string k = G + "_" + key;
            string offerOpener = kingPath ? "s11_her_offer_1k" : "s11_her_offer_1";
            Run(s, key + "_tf", "start", kingPath ? k + "_tf_k" : k + "_tf_q",
                () => elderFate() && Begin() && ResetAsked() && Join(countess()), null, P + 12,
                (elder, "s11_the_throne_room_4"), (countess, "s11_the_throne_room_5"));
            if (kingPath) Say(s, key + "_tf_k", k + "_tf_k", k + "_tf_rest", "s11_the_throne_room_6", countess);
            else
            {

                Opt(s, key + "_tf_q", k + "_tf_q", k + "_tf_q2", "s11_the_throne_room_opt_q", null, null, 101, countess);
                Opt(s, key + "_tf_q_b", k + "_tf_q", k + "_tf_q2", "sotor_vp2_tr_opt_q2", null, null, 100, countess);
                Say(s, key + "_tf_q2", k + "_tf_q2", k + "_tf_rest", "s11_the_throne_room_7", countess);
            }
            Run(s, key + "_tf_rest", k + "_tf_rest", k + "_tf_ch", null, null, P,
                (elder, "s11_the_throne_room_8"), (countess, "s11_the_throne_room_9"), (countess, "s11_the_throne_room_10"));
            Opt(s, key + "_tf_a", k + "_tf_ch", k + "_tf_a", "s11_the_throne_room_opt_a", null, () => chooseElder(1), 101, LastOr(elder));
            Run(s, key + "_tf_a", k + "_tf_a", Close, null, null, P, (countess, "s11_the_throne_room_11"), (elder, "s11_the_throne_room_12"));
            Opt(s, key + "_tf_b", k + "_tf_ch", k + "_tf_b", "s11_the_throne_room_opt_b", null, () => chooseElder(2), 100, elder);
            Run(s, key + "_tf_b", k + "_tf_b", k + "_ho_ch", null, null, P,
                (elder, "s11_the_throne_room_13"), (countess, "s11_the_puppet_1"), (elder, "s11_the_puppet_2"),
                (countess, offerOpener), (countess, "s11_her_offer_2"));

            Run(s, key + "_ho", "start", k + "_ho_ch", () => offer() && Begin(), null, P + 12,
                (countess, "s11_the_throne_room_14"), (countess, offerOpener), (countess, "s11_her_offer_2"));
            Opt(s, key + "_ho_a", k + "_ho_ch", k + "_ho_a", "s11_her_offer_opt_a", null, () => chooseCountess(1), 101, countess);
            Say(s, key + "_ho_a_r", k + "_ho_a", Close, "s11_her_offer_3", countess);
            Opt(s, key + "_ho_b", k + "_ho_ch", k + "_ho_b", "s11_her_offer_opt_b", null, () => chooseCountess(2), 100, countess);
            Say(s, key + "_ho_b_rh", k + "_ho_b", k + "_ho_bh", "s11_her_offer_4", countess, () => Here(halder()), null, P + 1);
            Say(s, key + "_ho_b_r", k + "_ho_b", Close, "s11_her_offer_4", countess, null, null, P);
            Say(s, key + "_ho_bh", k + "_ho_bh", Close, "s11_her_offer_5", countess);

            Say(s, key + "_cf", "start", k + "_cf_ch", "s11_her_offer_6", countess, () => countessFate() && Begin(), null, P + 12);
            Opt(s, key + "_cf_b1", k + "_cf_ch", Close, "s11_her_offer_opt_b1", null, () => { Butcher(); chooseCountessFate(1); }, 101, countess);
            Opt(s, key + "_cf_b2", k + "_cf_ch", k + "_cf_b2", "s11_her_offer_opt_b2", null, () => chooseCountessFate(2), 100, countess);
            Say(s, key + "_cf_b2_r", k + "_cf_b2", Close, "s11_her_offer_7", countess);

            Run(s, key + "_hr", "start", k + "_hr_ch", () => halderRelease() && Begin(), null, P + 12,
                (halder, "s11_halders_release_1"), (halder, "s11_halders_release_2"));
            Opt(s, key + "_hr_a", k + "_hr_ch", Close, "s11_halders_release_opt_a", null, () => { Butcher(); chooseHalder(1); }, 101, halder);
            Opt(s, key + "_hr_b", k + "_hr_ch", k + "_hr_b", "s11_halders_release_opt_b", null, () => chooseHalder(2), 100, halder);
            Say(s, key + "_hr_b_r", k + "_hr_b", k + "_hr_b2", "s11_halders_release_3", halder);
            Opt(s, key + "_hr_pl", k + "_hr_b2", k + "_hr_c", "s11_halders_release_pl_1", null, null, 101, halder);
            Opt(s, key + "_hr_pl_b", k + "_hr_b2", k + "_hr_c", "sotor_vp2_hr_pl_2", null, null, 100, halder);
            Say(s, key + "_hr_c", k + "_hr_c", Close, "s11_halders_release_4", halder);
        }

        private static void AddAscensionTalks(CampaignGameStarter s, string key, Func<bool> when, Func<Agent> rowan, Func<Agent> countess)
        {
            Say(s, key + "_asr", "start", G + "_" + key + "_asr_ch", "s11_the_ascension_1", rowan, () => when() && Is(Opened, rowan()) && Begin(), null, P + 12);

            Opt(s, key + "_asr_gm", G + "_" + key + "_asr_ch", G + "_" + key + "_asr_gm", "sotor_vp2_asc_pl_gm", null, null, 101, rowan);
            Say(s, key + "_asr_gm_r", G + "_" + key + "_asr_gm", Close, "sotor_vp2_asc_r_gm", rowan);
            Opt(s, key + "_asr_a", G + "_" + key + "_asr_ch", G + "_" + key + "_asr_a", "s11_the_ascension_pl_1", null, null, 100, rowan);
            Say(s, key + "_asr_a_r", G + "_" + key + "_asr_a", Close, "sotor_vp2_asc_r_dont", rowan);

        }
    }
}
