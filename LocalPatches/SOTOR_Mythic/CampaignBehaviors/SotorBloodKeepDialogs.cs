using System;
using System.Collections.Generic;
using System.Linq;
using SOTOR.AbilitySystem.Missions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CharacterDevelopment;
using TaleWorlds.CampaignSystem.Conversation;
using TaleWorlds.CampaignSystem.Conversation.Persuasion;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;
using K = SOTOR.AbilitySystem.Missions.SotorBloodKeepMission;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorBloodKeepDialogs
    {
        private const string G = "sotor_bk";
        private const int P = 650;
        private const string Close = "close_window";
        private static string V(string tail) => "sotor_vp_" + tail;

        private static IAgent Opened => Campaign.Current?.ConversationManager?.ConversationAgents?.FirstOrDefault();
        private static string OpenedId => (Opened?.Character as CharacterObject)?.StringId ?? CharacterObject.OneToOneConversationCharacter?.StringId;

        private static bool InKeep => K.Current != null;
        private static bool InVisit(K.Visit v) => K.CurrentVisit == v;
        private static bool IsElder => InKeep && OpenedId == SotorMentorDialogs.VampireId;
        private static bool IsCountess => InKeep && OpenedId == SotorMentorHeroes.CountessId;
        private static bool IsHalder => InKeep && (OpenedId == K.HalderId || Is(Opened, K.HalderAgent));
        private static bool IsRowan => InKeep && Is(Opened, K.RowanAgent);
        private static bool IsLord => InKeep && Opened is Agent a && K.LordAgents.Contains(a);
        private static bool IsSmith => InKeep && Is(Opened, K.SmithAgent);
        private static bool IsMerchant => InKeep && Is(Opened, K.MerchantAgent);
        private static bool IsSteward => InKeep && Is(Opened, K.StewardAgent);

        private static bool Is(IAgent a, Agent who) => who != null && a != null && (object)a == who;
        private static bool Here(Agent a) => a != null && a.IsActive();
        private static bool IsPlayer(IAgent a) => a?.Character != null && a.Character == CharacterObject.PlayerCharacter;

        private static int Step => SotorBloodPath.Step;

        private static bool Evening => SotorBloodPath.OnPath && Step == SotorBloodPath.Knighted && !SotorBloodKeep.CeremonyOver;

        private static bool Begin()
        {
            _asked.Clear();
            try
            {
                if (CharacterObject.PlayerCharacter != null) Helpers.StringHelpers.SetCharacterProperties("PLAYER", CharacterObject.PlayerCharacter);
                if (Hero.MainHero != null) MBTextManager.SetTextVariable("PLAYER_NAME", Hero.MainHero.Name);

                MBTextManager.SetTextVariable("SOTOR_TITLE", SotorText.GetObject(SotorBloodPath.AtLeast(SotorBloodPath.Ascended)
                    ? "sotor_vp2_title_grand_master" : "sotor_vp2_title_castellan"));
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
                SotorLog.Warn($"Blood Keep: an agent could not join the talk ({ex.GetType().Name}): {ex.Message}");
            }
            return true;
        }

        private static bool _rakAgain;
        private static readonly HashSet<string> _asked = new HashSet<string>();
        private static bool NotAsked(string key) => !_asked.Contains(key);
        private static void Asked(string key) => _asked.Add(key);

        private static readonly Func<Agent> E = () => K.ElderAgent;
        private static readonly Func<Agent> C = () => K.CountessAgent;
        private static readonly Func<Agent> H = () => K.HalderAgent;
        private static readonly Func<Agent> R = () => K.RowanAgent;

        private static readonly Func<Agent> L = () => K.AnyWitness ?? K.ElderAgent;

        private static void Say(CampaignGameStarter s, string id, string input, string output, string text, Func<Agent> speaker = null,
            ConversationSentence.OnConditionDelegate condition = null, ConversationSentence.OnConsequenceDelegate consequence = null, int priority = P)
        {
            string textId = text.StartsWith("sotor_", StringComparison.Ordinal) ? text : V(text);
            var line = s.AddDialogLine(G + "_" + id, input, output, SotorText.Get(textId), condition, consequence, priority);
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
            ConversationSentence.OnConditionDelegate condition = null, ConversationSentence.OnConsequenceDelegate consequence = null, int priority = 100,
            Func<Agent> listener = null)
        {
            string textId = text.StartsWith("sotor_", StringComparison.Ordinal) ? text : V(text);
            var line = s.AddPlayerLine(G + "_" + id, input, output, SotorText.Get(textId), condition, consequence, priority);
            if (line == null || listener == null) return;
            line.IsSpeaker = a => IsPlayer(a);
            line.IsListener = a => Is(a, listener());
        }

        private static void Ask(CampaignGameStarter s, string id, string input, string output, string text, Func<bool> only = null, int priority = 100)
        {
            Opt(s, id, input, output, text, () => NotAsked(id) && (only == null || only()), () => Asked(id), priority);
        }

        private static void SetLine(string id) => MBTextManager.SetTextVariable("SOTOR_BK_LINE", SotorText.GetObject(id));

        public static void Add(CampaignGameStarter s)
        {
            AddGrandLector(s);
            AddKeepIsOurs(s);
            AddKnighting(s);
            AddEvening(s);
            AddWalk(s);
            AddPoaching(s);
            SotorBloodEndDialogs.Add(s);
            SotorLog.Info("Blood Keep: talks added.");
        }

        private static void AddGrandLector(CampaignGameStarter s)
        {

            Run(s, "gl_pre", "start", Close,
                () => IsHalder && InVisit(K.Visit.Fight) && (K.CurrentBeat == K.Beat.PreTalk || K.CurrentBeat == K.Beat.Approach) && Begin(),
                () => K.AskFight(), P + 12,
                (H, "s8_the_grand_lector_1"), (H, "s8_the_grand_lector_2"), (H, "s8_the_grand_lector_3"));

            Run(s, "gl_def", "start", G + "_gl_ch",
                () => IsHalder && InVisit(K.Visit.Fight) && (K.CurrentBeat == K.Beat.HalderTalk || K.CurrentBeat == K.Beat.Yielded) && Begin() && Join(K.CountessAgent),
                null, P + 12,
                (H, "s8_the_grand_lector_4"), (C, "s8_the_grand_lector_5"));

            Say(s, "gl_dazed", "start", Close, "s8_the_grand_lector_6", null,
                () => IsHalder && InVisit(K.Visit.Fight) && SotorBloodKeep.HalderTurned && Begin(), null, P + 1);

            Opt(s, "gl_a", G + "_gl_ch", G + "_gl_a", "s8_the_grand_lector_opt_a", null, () => K.ChooseExecute(), 101, C);
            Say(s, "gl_a_r", G + "_gl_a", Close, "s8_the_grand_lector_7", H);
            Opt(s, "gl_b", G + "_gl_ch", G + "_gl_b", "s8_the_grand_lector_opt_b", null, () => K.ChooseTurn(), 100, C);
            Run(s, "gl_b", G + "_gl_b", Close, () => Join(K.ElderAgent), null, P,
                (C, "s8_the_grand_lector_8"), (H, "s8_the_grand_lector_6"), (E, "s8_the_grand_lector_9"), (C, "s8_the_grand_lector_10"));

            Say(s, "ko_2b", "start", G + "_ko_3", "s8_the_keep_is_ours_1", E,
                () => IsElder && InVisit(K.Visit.Fight) && K.CurrentBeat == K.Beat.ElderTalk && Begin(), null, P + 12);
            Say(s, "ko_3", G + "_ko_3", Close, "s8_the_keep_is_ours_2", E, null, () => K.AskFollow());

            Say(s, "ko_follow", "start", Close, "s8_the_keep_is_ours_2", null,
                () => IsElder && InVisit(K.Visit.Fight) && Begin(), null, P + 2);
        }

        private static void AddKeepIsOurs(CampaignGameStarter s)
        {
            Run(s, "ar", "start", G + "_ar_mid",
                () => IsElder && InVisit(K.Visit.Arrival) && Step < SotorBloodPath.KeepOurs && Begin() && Join(K.CountessAgent, K.RowanAgent),
                () => SotorMythicPathBehavior.Current?.SetFlag(SotorMythicPathBehavior.KBloodKeep, true), P + 12,
                (E, "s8_the_keep_is_ours_3"), (C, "s8_the_keep_is_ours_4"), (E, "s8_the_keep_is_ours_5"), (C, "s8_the_keep_is_ours_6"),
                (E, "s8_the_keep_is_ours_7"));

            Say(s, "ar_r9", G + "_ar_mid", G + "_ar_r", "s8_the_keep_is_ours_8", R, () => Here(K.RowanAgent), null, P + 1);
            Say(s, "ar_10a", G + "_ar_r", G + "_ar_tail", "s8_the_keep_is_ours_9", E);
            Say(s, "ar_10b", G + "_ar_mid", G + "_ar_tail", "s8_the_keep_is_ours_9", E, null, null, P);
            Run(s, "ar_tail", G + "_ar_tail", Close, null, OnKeepOurs, P,
                (C, "s8_the_keep_is_ours_10"), (E, "s8_the_keep_is_ours_11"), (E, "s8_the_keep_is_ours_12"));
        }

        private static void OnKeepOurs()
        {
            SotorMythicPathBehavior.Current?.SetFlag(SotorMythicPathBehavior.KBloodKeep, true);
            SotorBloodPath.SetStep(SotorBloodPath.KeepOurs);
            Campaign.Current.ConversationManager.ConversationEndOneShot += K.AfterArrivalTalk;
        }

        private static void AddKnighting(CampaignGameStarter s)
        {

            Say(s, "kn_kneel", "start", G + "_kn_k1", "s8_the_knighting_1", E,
                () => IsElder && InVisit(K.Visit.Knighting) && Step == SotorBloodPath.KeepOurs && Begin() && Join(K.AnyWitness, K.CountessAgent, K.RowanAgent),
                K.KneelPlayer, P + 12);
            Run(s, "kn", G + "_kn_k1", G + "_kn_ch", null, null, P,
                (E, "s8_the_knighting_2"), (E, "s8_the_knighting_3"), (E, "s8_the_knighting_4"),
                (L, "s8_the_knighting_5"), (E, "s8_the_knighting_6"));

            Opt(s, "kn_a", G + "_kn_ch", G + "_kn_a", "s8_the_knighting_opt_a", null, null, 102);
            Say(s, "kn_a_r", G + "_kn_a", G + "_kn_after", "s8_the_knighting_7", E);

            Opt(s, "kn_b", G + "_kn_ch", G + "_kn_b", "s8_the_knighting_opt_b", null, () => SotorBloodPath.SetFlag("bp_blood_oath"), 101);
            Say(s, "kn_b_r", G + "_kn_b", G + "_kn_after", "s8_the_knighting_8", E);

            Ask(s, "kn_c", G + "_kn_ch", G + "_kn_c", "s8_the_knighting_opt_c", null, 100);
            Say(s, "kn_c_r", G + "_kn_c", G + "_kn_ch", "s8_the_knighting_9", E);

            Say(s, "kn_rise", G + "_kn_after", G + "_kn_r1", "s8_the_knighting_10", E, null, K.RisePlayer);
            Run(s, "kn_after", G + "_kn_r1", G + "_kn_armor", null, SotorBloodKeep.GiveKnightArmor, P,
                (E, "s8_the_knighting_11"), (L, "s8_the_knighting_12"));
            Say(s, "kn_13", G + "_kn_armor", G + "_kn_13", "s8_the_knighting_13", E);
            Say(s, "kn_14", G + "_kn_13", G + "_kn_rf", "s8_the_knighting_14", R, () => Here(K.RowanAgent), null, P + 1);
            Say(s, "kn_15a", G + "_kn_rf", G + "_kn_rf2", "s8_the_knighting_15", E);
            Say(s, "kn_15b", G + "_kn_13", G + "_kn_rf2", "s8_the_knighting_15", E, null, null, P);

            Run(s, "kn_rf2", G + "_kn_rf2", Close, null, OnKnighted, P,
                (E, "s8_the_knighting_16"), (E, "s8_the_knighting_17"), (L, "s8_the_knighting_18"),

                (E, "s8_the_knighting_19"));
        }

        private static void OnKnighted()
        {
            SotorBloodPath.SetFlag(SotorBloodPath.KKnighted);
            SotorBloodPath.SetFlag("bp_red_fury");
            try
            {
                SotorMentorDialogs.AnnouncePowerNow(AbilitySystem.SotorPowers.RedFury);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: Red Fury's notice failed ({ex.GetType().Name}): {ex.Message}");
            }
            SlotRedFury();
            SotorBloodPath.SetStep(SotorBloodPath.Knighted);
            SotorLog.Info("Blood Keep: the player is knighted, Castellan of the Blood Keep; Red Fury given.");
        }

        private static void SlotRedFury()
        {
            Hero main = Hero.MainHero;
            if (main == null) return;
            try
            {
                var picks = new List<string> { AbilitySystem.SotorPowers.RedFury };
                foreach (string p in AbilitySystem.SotorPowers.Stored(main))
                    if (!picks.Contains(p) && p != AbilitySystem.SotorPowers.Conduit) picks.Add(p);
                AbilitySystem.SotorPowers.Set(main, picks);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: Red Fury could not be slotted ({ex.GetType().Name}): {ex.Message}");
                return;
            }
            Campaign.Current.ConversationManager.ConversationEndOneShot += () =>
            {
                try
                {
                    var wheel = Agent.Main?.GetComponent<AbilitySystem.AbilityComponent>();
                    if (wheel == null) return;
                    foreach (string p in new[] { AbilitySystem.SotorPowers.Conduit, AbilitySystem.SotorPowers.Champion, AbilitySystem.SotorPowers.MistForm })
                        if (!AbilitySystem.SotorPowers.Holds(main, p)) wheel.RemoveKnown(p);
                    wheel.AddKnown(AbilitySystem.SotorPowers.RedFury);
                    SotorLog.Info("Blood Keep: Red Fury on the wheel (the powers no longer held taken off).");
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Blood Keep: Red Fury could not go on the wheel ({ex.GetType().Name}): {ex.Message}");
                }
            };
        }

        private static void AddEvening(CampaignGameStarter s)
        {

            Say(s, "akc", "start", G + "_akc_ch", "s8_after_the_knighting_the_countess_1", null,
                () => IsCountess && Evening && Begin(), null, P + 8);

            Ask(s, "akc_a", G + "_akc_ch", G + "_akc_a", "s8_after_the_knighting_the_countess_opt_a", null, 103);
            Say(s, "akc_a_r", G + "_akc_a", G + "_akc_kneel", "s8_after_the_knighting_the_countess_2");
            Ask(s, "akc_c", G + "_akc_kneel", G + "_akc_c", "s8_after_the_knighting_the_countess_opt_c", null, 101);
            Say(s, "akc_c_r", G + "_akc_c", G + "_akc_ch", "s8_after_the_knighting_the_countess_3");
            Opt(s, "akc_kneel_back", G + "_akc_kneel", G + "_akc_kneel_back", "sotor_vp2_cak_opt_back", null, null, 90);
            Say(s, "akc_kneel_back_r", G + "_akc_kneel_back", G + "_akc_ch", "sotor_vp2_cak_back_r");
            Ask(s, "akc_b", G + "_akc_ch", G + "_akc_b", "s8_after_the_knighting_the_countess_opt_b", null, 102);
            Say(s, "akc_b_r", G + "_akc_b", G + "_akc_ch", "s8_after_the_knighting_the_countess_4");
            Opt(s, "akc_d", G + "_akc_ch", G + "_akc_d", "s8_after_the_knighting_the_countess_opt_d", null, null, 90);
            Say(s, "akc_d_r", G + "_akc_d", Close, "s8_after_the_knighting_the_countess_5");

            Say(s, "akr", "start", G + "_akr_ch", "s8_after_the_knighting_rowan_1", null, () => IsRowan && Evening && Begin(), null, P + 8);
            Ask(s, "akr_a", G + "_akr_ch", G + "_akr_a", "s8_after_the_knighting_rowan_opt_a", null, 102);
            Say(s, "akr_a_r", G + "_akr_a", G + "_akr_ch", "s8_after_the_knighting_rowan_2");
            Ask(s, "akr_b", G + "_akr_ch", G + "_akr_b", "s8_after_the_knighting_rowan_opt_b", null, 101);

            Say(s, "akr_b_r", G + "_akr_b", G + "_akr_more", "s8_after_the_knighting_rowan_3");
            Ask(s, "akr_b1", G + "_akr_more", G + "_akr_b1", "sotor_vp2_akr_opt_feel", null, 101);
            Say(s, "akr_b1_r", G + "_akr_b1", G + "_akr_ch", "sotor_vp2_akr_feel_r");
            Opt(s, "akr_more_back", G + "_akr_more", G + "_akr_more_back", "s3_rowan_s_challenge_opt_c6", null, null, 90);
            Say(s, "akr_more_back_r", G + "_akr_more_back", G + "_akr_ch", "sotor_vp2_rak_back_r");
            Opt(s, "akr_c", G + "_akr_ch", G + "_akr_c", "s8_after_the_knighting_rowan_opt_c", null, null, 90);
            Say(s, "akr_c_r", G + "_akr_c", Close, "s8_after_the_knighting_rowan_4");

            Say(s, "akh", "start", G + "_akh_ch", "s8_after_the_knighting_halder_1", null, () => IsHalder && Evening && Begin(), null, P + 8);
            Opt(s, "akh_a", G + "_akh_ch", G + "_akh_a", "s8_after_the_knighting_halder_opt_a", null, null, 101);
            Say(s, "akh_a_r", G + "_akh_a", Close, "s8_after_the_knighting_halder_2");
            Opt(s, "akh_b", G + "_akh_ch", Close, "s8_after_the_knighting_halder_opt_b", null, null, 100);

            s.AddDialogLine(G + "_akl", "start", Close, "{SOTOR_BK_LINE}", () =>
            {
                if (!(IsLord && Evening)) return false;
                Begin();
                SetLine(NextKnightingLordLine());
                return true;
            }, null, P + 8);

            Say(s, "ake", "start", G + "_ake_ch", "s8_after_the_knighting_the_elder_1", null, () => IsElder && Evening && Begin(), null, P + 8);
            Ask(s, "ake_a", G + "_ake_ch", G + "_ake_a", "s8_after_the_knighting_the_elder_opt_a", null, 102);
            Say(s, "ake_a_r", G + "_ake_a", G + "_ake_ch", "s8_after_the_knighting_the_elder_2");
            Ask(s, "ake_b", G + "_ake_ch", G + "_ake_b", "s8_after_the_knighting_the_elder_opt_b", null, 101);
            Say(s, "ake_b_r", G + "_ake_b", G + "_ake_ch", "s8_after_the_knighting_the_elder_3");
            Opt(s, "ake_c", G + "_ake_ch", G + "_ake_c", "s8_after_the_knighting_the_elder_opt_c", null, null, 90);
            Say(s, "ake_c_r", G + "_ake_c", Close, "s8_after_the_knighting_the_elder_4", null, null, () =>
            {

                if (InVisit(K.Visit.Knighting)) K.AskEndCeremony();
                else SotorBloodKeep.EndCeremony();
            });

            Opt(s, "ake_x", G + "_ake_ch", Close, "sotor_vp2_eak_opt_back", null, null, 80);
        }

        private static readonly (string Id, Func<bool> Ok)[] KnightingLordLines =
        {
            (V("s8_after_the_knighting_a_lord_1"), null), (V("s8_after_the_knighting_a_lord_2"), null),
            (V("s8_after_the_knighting_a_lord_3"), null), (V("s8_after_the_knighting_a_lord_4"), null),
            ("sotor_vp2_kn_lord_1", () => SotorBloodKeep.HalderTurned), ("sotor_vp2_kn_lord_2", null), ("sotor_vp2_kn_lord_3", null),
            ("sotor_vp2_kn_lord_4", null), ("sotor_vp2_kn_lord_5", null), ("sotor_vp2_kn_lord_6", null), ("sotor_vp2_kn_lord_7", null),
            ("sotor_vp2_kn_lord_8", () => SotorBloodKeep.RowanJoined), ("sotor_vp2_kn_lord_9", null), ("sotor_vp2_kn_lord_10", null),
            ("sotor_vp2_kn_lord_11", null),
        };
        private static readonly List<int> _klDeck = new List<int>();
        private static int _klLast = -1;

        private static string NextKnightingLordLine()
        {
            for (int tries = 0; tries < KnightingLordLines.Length * 2 + 2; tries++)
            {
                if (_klDeck.Count == 0)
                {
                    _klDeck.AddRange(Enumerable.Range(0, KnightingLordLines.Length).OrderBy(_ => MBRandom.RandomFloat));
                    if (_klDeck.Count > 1 && _klDeck[0] == _klLast)
                    {
                        _klDeck.RemoveAt(0);
                        _klDeck.Add(_klLast);
                    }
                }
                int pick = _klDeck[0];
                _klDeck.RemoveAt(0);
                var line = KnightingLordLines[pick];
                if (line.Ok != null && !line.Ok()) continue;
                _klLast = pick;
                return line.Id;
            }
            return V("s8_after_the_knighting_a_lord_1");
        }

        private static int Notables => SotorBloodPath.Get(SotorBloodPath.KNotables);

        private const string KLibrarySeen = "bp_bk_library_seen";

        private static bool Walking => InKeep && !InVisit(K.Visit.Fight);

        private static bool RoyalStage => SotorBloodPath.OnPath && SotorBloodPath.Flag(SotorBloodEnd.KReckoned) && Step < SotorBloodPath.WeddingDone;

        private static void AddWalk(CampaignGameStarter s)
        {

            Say(s, "e_dusk", "start", Close, "s8_the_keep_is_ours_12", null,
                () => IsElder && Walking && Step == SotorBloodPath.KeepOurs && Begin(), null, P + 4);

            Run(s, "fu", "start", G + "_fu_ch", () => IsElder && Walking && Step == SotorBloodPath.Knighted && SotorBloodKeep.CeremonyOver && Begin(),
                null, P + 6, (E, "s9_furnishing_1"), (E, "s9_furnishing_2"));
            Ask(s, "fu_a", G + "_fu_ch", G + "_fu_a", "s9_furnishing_opt_a", null, 102);
            Say(s, "fu_a_r", G + "_fu_a", G + "_fu_ch", "s9_furnishing_3", E);
            Ask(s, "fu_b", G + "_fu_ch", G + "_fu_b", "s9_furnishing_opt_b", null, 101);
            Say(s, "fu_b_r", G + "_fu_b", G + "_fu_ch", "s9_furnishing_4", E);
            Opt(s, "fu_c", G + "_fu_ch", Close, "s9_furnishing_opt_c", null, () =>
            {
                SotorBloodPath.SetStep(SotorBloodPath.Furnishing);
                SotorBloodPathFlow.Notice("sotor_vp2_bk_goal_furnish");
            }, 100);

            Say(s, "eak", "start", G + "_eak_ch", "s9_the_elder_at_the_keep_1", null,
                () => IsElder && Walking && Step == SotorBloodPath.Furnishing && (Notables & 7) != 7 && Begin(), null, P + 5);
            Say(s, "eak_royal", "start", G + "_eak_ch", "sotor_vp2_eak_royal_1", null,
                () => IsElder && Walking && Step == SotorBloodPath.RoyalOrders && Begin(), null, P + 5);
            Say(s, "eak_plan", "start", G + "_eak_ch", "sotor_vp2_eak_plan_1", null,
                () => IsElder && Walking && Step == SotorBloodPath.PlanHeard && Begin(), null, P + 5);

            Say(s, "eak_massacre", "start", Close, "sotor_vp2_eak_massacre", null,
                () => IsElder && Walking && SotorBloodEnd.MassacreOpen && Begin(), null, P + 6);
            Say(s, "dusk", "start", G + "_dusk_ch", "sotor_vp2_dusk_1", null,
                () => IsElder && Walking && SotorBloodEnd.BeforeTheChallenge && Begin(), null, P + 6);

            Ask(s, "dusk_q", G + "_dusk_ch", G + "_dusk_q", "sotor_vp2_dusk_opt_what", null, 101);
            Say(s, "dusk_q_r", G + "_dusk_q", G + "_dusk_ch", "sotor_vp2_dusk_what_r");
            Opt(s, "dusk_d", G + "_dusk_ch", G + "_dusk_d", "sotor_vp2_dusk_opt_d", null, null, 90);
            Say(s, "dusk_d_r", G + "_dusk_d", Close, "sotor_vp2_dusk_d_r");

            Say(s, "eak_challenge", "start", G + "_ekc_ch", "sotor_vp2_eak_challenge", null,
                () => IsElder && Walking && SotorBloodEnd.ChallengeOpen && Begin(), null, P + 6);
            Opt(s, "ekc_yes", G + "_ekc_ch", G + "_ekc_yes", "sotor_vp2_eak_ch_yes", null, null, 101);
            Say(s, "ekc_yes_r", G + "_ekc_yes", Close, "sotor_vp2_eak_ch_yes_r", null, null, SotorBloodKeepMission.ToTheChallenge);
            Opt(s, "ekc_no", G + "_ekc_ch", Close, "sotor_vp2_eak_ch_no", null, null, 100);

            Say(s, "eak_late", "start", G + "_eak_ch", "s8_after_the_knighting_the_elder_1", null,
                () => IsElder && Walking && Step >= SotorBloodPath.Furnished && Begin(), null, P + 3);

            Ask(s, "eak_a", G + "_eak_ch", G + "_eak_a", "s9_the_elder_at_the_keep_opt_a", () => Step == SotorBloodPath.Furnishing, 104);
            Say(s, "eak_a_r", G + "_eak_a", G + "_eak_ch", "s9_the_elder_at_the_keep_2");

            Func<bool> royalStage = () => Step >= SotorBloodPath.RoyalOrders && Step <= SotorBloodPath.PlanHeard;
            bool TrustMoreLeft() => NotAsked("eak_b4");
            bool StayMoreLeft() => NotAsked("eak_after");
            bool WedLeft() => SotorRoyalCourtship.Courting && NotAsked("eak_wed");
            bool GateLeft() => NotAsked("eak_c");
            bool CountessLeft() => NotAsked("eak_trust") || TrustMoreLeft() || NotAsked("eak_stay") || StayMoreLeft();
            bool CrownTopicLeft() => NotAsked("eak_force") || NotAsked("eak_b3") || WedLeft();
            bool OrderLeft() => NotAsked("eak_b") || NotAsked("eak_d") || GateLeft();

            void ELine(string id, string input, string text, params (Func<bool> when, string to)[] routes)
            {
                for (int i = 0; i < routes.Length; i++)
                {
                    var r = routes[i];
                    TaleWorlds.CampaignSystem.Conversation.ConversationSentence.OnConditionDelegate c = null;
                    if (r.when != null) { var w = r.when; c = () => w(); }
                    Say(s, id + "_" + i, input, r.to, text, null, c, null, P + routes.Length - i);
                }
            }
            string Up = G + "_eak_up";
            Opt(s, "eak_ct", G + "_eak_ch", G + "_eak_ct_in", "sotor_vp2_eak_opt_countess", () => royalStage() && CountessLeft(), null, 104);
            Say(s, "eak_ct_in", G + "_eak_ct_in", G + "_eak_ct", "sotor_vp2_eak_speak");
            Opt(s, "eak_cr", G + "_eak_ch", G + "_eak_cr_in", "sotor_vp2_eak_opt_crown", () => royalStage() && CrownTopicLeft(), null, 103);
            Say(s, "eak_cr_in", G + "_eak_cr_in", G + "_eak_cr", "sotor_vp2_eak_speak");
            Opt(s, "eak_or", G + "_eak_ch", G + "_eak_or_in", "sotor_vp2_eak_opt_order", () => OrderLeft(), null, 102);
            Say(s, "eak_or_in", G + "_eak_or_in", G + "_eak_or", "sotor_vp2_eak_speak");
            Opt(s, "eak_e", G + "_eak_ch", Close, "s9_the_elder_at_the_keep_opt_e", null, null, 90);

            Say(s, "eak_up", Up, G + "_eak_ch", "sotor_vp2_eak_back_r");

            Opt(s, "eak_trust", G + "_eak_ct", G + "_eak_trust", "sotor_vp2_eak_opt_trust", () => NotAsked("eak_trust") || TrustMoreLeft(), () => Asked("eak_trust"), 104);
            ELine("eak_trust_r", G + "_eak_trust", "sotor_vp2_eak_trust_r", (TrustMoreLeft, G + "_eak_trf"), (CountessLeft, G + "_eak_ct"), (null, Up));
            Ask(s, "eak_b4", G + "_eak_trf", G + "_eak_b4", "s10_royal_elder_opt_b4", null, 104);
            ELine("eak_b4_r", G + "_eak_b4", "s10_royal_elder_b4", (CountessLeft, G + "_eak_ct"), (null, Up));
            Opt(s, "eak_trf_back", G + "_eak_trf", G + "_eak_ctb", "sotor_vp2_eak_opt_back", null, null, 90);
            Opt(s, "eak_stay", G + "_eak_ct", G + "_eak_stay", "sotor_vp2_eak_opt_stay", () => NotAsked("eak_stay") || StayMoreLeft(), () => Asked("eak_stay"), 103);
            ELine("eak_stay_r", G + "_eak_stay", "sotor_vp2_eak_stay_r", (StayMoreLeft, G + "_eak_stf"), (CountessLeft, G + "_eak_ct"), (null, Up));
            Ask(s, "eak_after", G + "_eak_stf", G + "_eak_after", "sotor_vp2_eak_opt_after", null, 104);
            ELine("eak_after_r", G + "_eak_after", "sotor_vp2_eak_after_r", (CountessLeft, G + "_eak_ct"), (null, Up));
            Opt(s, "eak_stf_back", G + "_eak_stf", G + "_eak_ctb", "sotor_vp2_eak_opt_back", null, null, 90);
            ELine("eak_ctb_r", G + "_eak_ctb", "sotor_vp2_eak_back_r", (CountessLeft, G + "_eak_ct"), (null, G + "_eak_ch"));
            Opt(s, "eak_ct_back", G + "_eak_ct", G + "_eak_back", "sotor_vp2_eak_opt_back", null, null, 90);

            Ask(s, "eak_force", G + "_eak_cr", G + "_eak_force", "sotor_vp2_eak_opt_force", null, 104);
            ELine("eak_force_r", G + "_eak_force", "sotor_vp2_eak_force_r", (CrownTopicLeft, G + "_eak_cr"), (null, Up));
            Opt(s, "eak_b3", G + "_eak_cr", G + "_eak_b3", "s10_royal_elder_opt_b3", () => NotAsked("eak_b3") || WedLeft(), () => Asked("eak_b3"), 103);
            ELine("eak_b3_r", G + "_eak_b3", "s10_royal_elder_b3", (WedLeft, G + "_eak_b3f"), (CrownTopicLeft, G + "_eak_cr"), (null, Up));
            Ask(s, "eak_wed", G + "_eak_b3f", G + "_eak_wed", "sotor_vp2_cak_opt_wed_whatif", () => SotorRoyalCourtship.Courting, 104);
            ELine("eak_wed_r", G + "_eak_wed", "sotor_vp2_eak_wed_r", (CrownTopicLeft, G + "_eak_cr"), (null, Up));
            Opt(s, "eak_b3f_back", G + "_eak_b3f", G + "_eak_crb", "sotor_vp2_eak_opt_back", null, null, 90);
            ELine("eak_crb_r", G + "_eak_crb", "sotor_vp2_eak_back_r", (CrownTopicLeft, G + "_eak_cr"), (null, G + "_eak_ch"));
            Opt(s, "eak_cr_back", G + "_eak_cr", G + "_eak_back", "sotor_vp2_eak_opt_back", null, null, 90);

            Ask(s, "eak_b", G + "_eak_or", G + "_eak_b", "s9_the_elder_at_the_keep_opt_b", null, 103);
            Say(s, "eak_b_l0", G + "_eak_b", G + "_eak_b_1", "s9_the_elder_at_the_keep_3");
            Say(s, "eak_b_l1", G + "_eak_b_1", G + "_eak_b_2", "s9_the_elder_at_the_keep_4");
            ELine("eak_b_l2", G + "_eak_b_2", "s9_the_elder_at_the_keep_5", (OrderLeft, G + "_eak_or"), (null, Up));
            Opt(s, "eak_d", G + "_eak_or", G + "_eak_d", "s9_the_elder_at_the_keep_opt_d", () => NotAsked("eak_d") || GateLeft(), () => Asked("eak_d"), 102);
            ELine("eak_d_r", G + "_eak_d", "s9_the_elder_at_the_keep_6", (GateLeft, G + "_eak_df"), (OrderLeft, G + "_eak_or"), (null, Up));
            Ask(s, "eak_c", G + "_eak_df", G + "_eak_c", "s9_the_elder_at_the_keep_opt_c", null, 104);
            ELine("eak_c_r", G + "_eak_c", "s9_the_elder_at_the_keep_7", (OrderLeft, G + "_eak_or"), (null, Up));
            Opt(s, "eak_df_back", G + "_eak_df", G + "_eak_orb", "sotor_vp2_eak_opt_back", null, null, 90);
            ELine("eak_orb_r", G + "_eak_orb", "sotor_vp2_eak_back_r", (OrderLeft, G + "_eak_or"), (null, G + "_eak_ch"));
            Opt(s, "eak_or_back", G + "_eak_or", G + "_eak_back", "sotor_vp2_eak_opt_back", null, null, 90);
            Say(s, "eak_back_r", G + "_eak_back", G + "_eak_ch", "sotor_vp2_eak_back_r");

            Say(s, "e_idle", "start", Close, "s8_the_keep_is_ours_12", null, () => IsElder && Walking && Step < SotorBloodPath.Knighted && Begin(), null, P);
            Say(s, "e_idle_k", "start", G + "_eak_ch", "s8_after_the_knighting_the_elder_1", null, () => IsElder && Walking && Begin(), null, P - 1);

            Say(s, "cak", "start", G + "_cak_ch", "s9_the_countess_at_the_keep_1", null,
                () => IsCountess && Walking && SotorBloodPath.AtLeast(SotorBloodPath.Knighted) && !Evening && Begin(), null, P + 5);

            Say(s, "cak_ae_greet", "start", G + "_cak_ch", "sotor_vp2_cak_ae_greet", null,
                () => IsCountess && Walking && SotorBloodPath.AtLeast(SotorBloodPath.Ascended) && !Evening && Begin(), null, P + 6);

            Opt(s, "cak_q", G + "_cak_ch", G + "_cak_q_in", "sotor_vp2_cak_opt_ask", () => !SotorBloodPath.AtLeast(SotorBloodPath.Ascended) || AeAnyLeft(), null, 105);
            Say(s, "cak_q_in", G + "_cak_q_in", G + "_cak_q", "sotor_vp2_cak_ask_r");

            Func<bool> afterEnd = () => SotorBloodPath.AtLeast(SotorBloodPath.Ascended);
            Ask(s, "cak_a", G + "_cak_q", G + "_cak_a", "s9_the_countess_at_the_keep_opt_a", () => !afterEnd(), 105);
            Run(s, "cak_a", G + "_cak_a", G + "_cak_q", null, null, P,
                (null, "s9_the_countess_at_the_keep_2"), (null, "s9_the_countess_at_the_keep_3"), (null, "s9_the_countess_at_the_keep_4"));

            Func<bool> royal = () => SotorBloodPath.Flag(SotorBloodEnd.KReckoned) && Step < SotorBloodPath.WeddingDone;
            Func<bool> wooing = () => Step == SotorBloodPath.RoyalOrders;
            bool WhatIf() => wooing() && SotorRoyalCourtship.Obstacle == null && NotAsked("cak_wed");
            bool HitOpen() => wooing() && SotorRoyalCourtship.Obstacle != null && !SotorRoyalCourtship.HitAccepted;
            bool WinMoreLeft() => NotAsked("cak_g") || WhatIf();
            bool ExileMoreLeft() => NotAsked("cak_i") || NotAsked("cak_j");

            bool CrownLeft() => wooing();
            bool ElderTopicLeft() => NotAsked("cak_axe") || ExileMoreLeft() || NotAsked("cak_h");

            void CLine(string id, string input, string text, params (Func<bool> when, string to)[] routes)
            {
                for (int i = 0; i < routes.Length; i++)
                {
                    var r = routes[i];
                    TaleWorlds.CampaignSystem.Conversation.ConversationSentence.OnConditionDelegate c = null;
                    if (r.when != null) { var w = r.when; c = () => w(); }
                    Say(s, id + "_" + i, input, r.to, text, null, c, null, P + routes.Length - i);
                }
            }
            string Qs = G + "_cak_q";

            bool ElderServesHer() => SotorBloodPath.Get(SotorBloodPath.KElderEnd) == 2 || SotorBloodPath.Get(SotorBloodPath.KElderEnd) == 3;
            bool ElderDrunk() => SotorBloodPath.Get(SotorBloodPath.KElderEnd) == 1;

            bool AeBloodLeft() => NotAsked("cak_ae_blood") || NotAsked("cak_ae_knew");
            bool AeWhyMore() => NotAsked("cak_ae_shoot") || NotAsked("cak_ae_queen");
            bool AeWhyLeft() => NotAsked("cak_ae_why") || AeWhyMore();
            bool AeFolLeft() => NotAsked("cak_ae_fol") || NotAsked("cak_ae_told");
            bool AeUsLeft() => AeWhyLeft() || AeFolLeft();
            bool AeFamilyLeft() => NotAsked("cak_ae_family") || NotAsked("cak_ae_mother");

            bool AeRowanLeft() => SotorBloodPath.Get(SotorBloodPath.KRowanFate) != SotorBloodPath.RowanSentAway
                                  && (NotAsked("cak_ae_rowan") || NotAsked("cak_ae_lich"));
            bool AeKeepLeft() => AeFamilyLeft() || AeRowanLeft() || (ElderServesHer() && NotAsked("cak_ae_elder")) || (ElderDrunk() && NotAsked("cak_ae_codger"));
            bool AeAnyLeft() => AeBloodLeft() || AeUsLeft() || AeKeepLeft();
            string AeUs = G + "_cak_ae_us", AeKeep = G + "_cak_ae_kp", Top = G + "_cak_ch";

            Opt(s, "cak_ae_blood", Qs, G + "_cak_ae_blood", "sotor_vp2_cak_ae_opt_blood", () => afterEnd() && AeBloodLeft(), () => Asked("cak_ae_blood"), 107);
            CLine("cak_ae_blood_r", G + "_cak_ae_blood", "sotor_vp2_cak_ae_blood", (() => NotAsked("cak_ae_knew"), G + "_cak_ae_bl"), (AeAnyLeft, Qs), (null, Top));
            Ask(s, "cak_ae_knew", G + "_cak_ae_bl", G + "_cak_ae_knew", "sotor_vp2_cak_ae_opt_knew", null, 104);
            CLine("cak_ae_knew_r", G + "_cak_ae_knew", "sotor_vp2_cak_ae_knew", (AeAnyLeft, Qs), (null, Top));
            Opt(s, "cak_ae_bl_back", G + "_cak_ae_bl", G + "_cak_ae_bl_back", "sotor_vp2_cak_opt_back", null, null, 90);
            CLine("cak_ae_bl_back_r", G + "_cak_ae_bl_back", "sotor_vp2_cl_ask", (AeAnyLeft, Qs), (null, Top));

            Opt(s, "cak_ae_us", Qs, G + "_cak_ae_us_in", "sotor_vp2_cak_ae_opt_us", () => afterEnd() && AeUsLeft(), null, 106);

            Say(s, "cak_ae_us_in_wed", G + "_cak_ae_us_in", AeUs, "sotor_vp2_cak_ae_us_wed", null, () =>
            {
                Hero spouse = Hero.MainHero?.Spouse;
                if (spouse == null || !spouse.IsAlive || spouse.CharacterObject == null) return false;
                Helpers.StringHelpers.SetCharacterProperties("SPOUSE", spouse.CharacterObject);
                return true;
            }, null, P + 1);

            Say(s, "cak_ae_us_in", G + "_cak_ae_us_in", AeUs, "sotor_vp2_cak_ae_us_single", null, () =>
            {
                try
                {
                    Hero ex = SotorBloodPath.Bride() ?? Hero.MainHero?.ExSpouses?.LastOrDefault();
                    if (ex?.CharacterObject != null) Helpers.StringHelpers.SetCharacterProperties("SPOUSE", ex.CharacterObject);
                    else
                    {
                        var who = new TextObject("");
                        who.SetTextVariable("GENDER", Hero.MainHero != null && Hero.MainHero.IsFemale ? 0 : 1);
                        MBTextManager.SetTextVariable("SPOUSE", who);
                    }
                }
                catch { }
                return true;
            });
            Opt(s, "cak_ae_why", AeUs, G + "_cak_ae_why", "sotor_vp2_cak_ae_opt_why", () => AeWhyLeft(), () => Asked("cak_ae_why"), 104);

            Say(s, "cak_ae_why_r", G + "_cak_ae_why", G + "_cak_ae_why2", "sotor_vp2_cak_ae_why");
            Say(s, "cak_ae_why_r2", G + "_cak_ae_why2", G + "_cak_ae_why3", "sotor_vp2_cak_ae_why_2");
            Say(s, "cak_ae_why_r3", G + "_cak_ae_why3", G + "_cak_ae_why4", "sotor_vp2_cak_ae_why_3");
            CLine("cak_ae_why_r4", G + "_cak_ae_why4", "sotor_vp2_cak_ae_why_4", (AeWhyMore, G + "_cak_ae_wf"), (AeUsLeft, AeUs), (AeAnyLeft, Qs), (null, Top));
            Ask(s, "cak_ae_shoot", G + "_cak_ae_wf", G + "_cak_ae_shoot", "sotor_vp2_cak_ae_opt_shoot", null, 104);
            CLine("cak_ae_shoot_r", G + "_cak_ae_shoot", "sotor_vp2_cak_ae_shoot", (AeWhyMore, G + "_cak_ae_wf"), (AeUsLeft, AeUs), (AeAnyLeft, Qs), (null, Top));

            Ask(s, "cak_ae_queen", G + "_cak_ae_wf", G + "_cak_ae_queen", "sotor_vp2_cak_ae_opt_queen", null, 103);
            CLine("cak_ae_queen_r", G + "_cak_ae_queen", "sotor_vp2_cak_ae_queen", (AeWhyMore, G + "_cak_ae_wf"), (AeUsLeft, AeUs), (AeAnyLeft, Qs), (null, Top));
            Opt(s, "cak_ae_fol", AeUs, G + "_cak_ae_fol", "sotor_vp2_cak_ae_opt_followed", () => AeFolLeft(), () => Asked("cak_ae_fol"), 103);
            CLine("cak_ae_fol_r", G + "_cak_ae_fol", "sotor_vp2_cak_ae_followed", (() => NotAsked("cak_ae_told"), G + "_cak_ae_ff"), (AeUsLeft, AeUs), (AeAnyLeft, Qs), (null, Top));
            Ask(s, "cak_ae_told", G + "_cak_ae_ff", G + "_cak_ae_told", "sotor_vp2_cak_ae_opt_told", null, 104);
            CLine("cak_ae_told_r", G + "_cak_ae_told", "sotor_vp2_cak_ae_told", (AeUsLeft, AeUs), (AeAnyLeft, Qs), (null, Top));
            Opt(s, "cak_ae_wf_back", G + "_cak_ae_wf", G + "_cak_ae_wf_back", "sotor_vp2_cak_opt_back", null, null, 90);
            CLine("cak_ae_wf_back_r", G + "_cak_ae_wf_back", "sotor_vp2_cl_ask", (AeUsLeft, AeUs), (AeAnyLeft, Qs), (null, Top));
            Opt(s, "cak_ae_ff_back", G + "_cak_ae_ff", G + "_cak_ae_ff_back", "sotor_vp2_cak_opt_back", null, null, 90);
            CLine("cak_ae_ff_back_r", G + "_cak_ae_ff_back", "sotor_vp2_cl_ask", (AeUsLeft, AeUs), (AeAnyLeft, Qs), (null, Top));
            Opt(s, "cak_ae_us_back", AeUs, G + "_cak_ae_us_back", "sotor_vp2_cak_opt_back", null, null, 90);
            CLine("cak_ae_us_back_r", G + "_cak_ae_us_back", "sotor_vp2_cl_ask", (AeAnyLeft, Qs), (null, Top));

            Opt(s, "cak_ae_kp", Qs, G + "_cak_ae_kp_in", "sotor_vp2_cak_ae_opt_keep", () => afterEnd() && AeKeepLeft(), null, 105);
            Say(s, "cak_ae_kp_in", G + "_cak_ae_kp_in", AeKeep, "sotor_vp2_cak_ae_keep");
            Opt(s, "cak_ae_family", AeKeep, G + "_cak_ae_family", "sotor_vp2_cak_ae_opt_family", () => AeFamilyLeft(), () => Asked("cak_ae_family"), 104);
            CLine("cak_ae_family_r", G + "_cak_ae_family", "sotor_vp2_cak_ae_family", (() => NotAsked("cak_ae_mother"), G + "_cak_ae_mf"), (AeKeepLeft, AeKeep), (AeAnyLeft, Qs), (null, Top));
            Ask(s, "cak_ae_mother", G + "_cak_ae_mf", G + "_cak_ae_mother", "sotor_vp2_cak_ae_opt_mother", null, 104);
            CLine("cak_ae_mother_r", G + "_cak_ae_mother", "sotor_vp2_cak_ae_mother", (AeKeepLeft, AeKeep), (AeAnyLeft, Qs), (null, Top));
            Opt(s, "cak_ae_mf_back", G + "_cak_ae_mf", G + "_cak_ae_mf_back", "sotor_vp2_cak_opt_back", null, null, 90);
            CLine("cak_ae_mf_back_r", G + "_cak_ae_mf_back", "sotor_vp2_cl_ask", (AeKeepLeft, AeKeep), (AeAnyLeft, Qs), (null, Top));

            Opt(s, "cak_ae_rowan", AeKeep, G + "_cak_ae_rowan", "sotor_vp2_cak_ae_opt_rowan", () => AeRowanLeft(), () => Asked("cak_ae_rowan"), 102);
            CLine("cak_ae_rowan_r", G + "_cak_ae_rowan", "sotor_vp2_cak_ae_rowan", (() => NotAsked("cak_ae_lich"), G + "_cak_ae_rf"), (AeKeepLeft, AeKeep), (AeAnyLeft, Qs), (null, Top));
            Ask(s, "cak_ae_lich", G + "_cak_ae_rf", G + "_cak_ae_lich", "sotor_vp2_cak_ae_opt_lich", null, 104);
            CLine("cak_ae_lich_r", G + "_cak_ae_lich", "sotor_vp2_cak_ae_lich", (AeKeepLeft, AeKeep), (AeAnyLeft, Qs), (null, Top));
            Opt(s, "cak_ae_rf_back", G + "_cak_ae_rf", G + "_cak_ae_rf_back", "sotor_vp2_cak_opt_back", null, null, 90);
            CLine("cak_ae_rf_back_r", G + "_cak_ae_rf_back", "sotor_vp2_cl_ask", (AeKeepLeft, AeKeep), (AeAnyLeft, Qs), (null, Top));
            Ask(s, "cak_ae_elder", AeKeep, G + "_cak_ae_elder", "sotor_vp2_cak_ae_opt_elder", ElderServesHer, 103);
            CLine("cak_ae_elder_r", G + "_cak_ae_elder", "sotor_vp2_cak_ae_elder", (AeKeepLeft, AeKeep), (AeAnyLeft, Qs), (null, Top));
            Ask(s, "cak_ae_codger", AeKeep, G + "_cak_ae_codger", "sotor_vp2_cak_ae_opt_codger", ElderDrunk, 103);
            CLine("cak_ae_codger_r", G + "_cak_ae_codger", "sotor_vp2_cak_ae_codger", (AeKeepLeft, AeKeep), (AeAnyLeft, Qs), (null, Top));
            Opt(s, "cak_ae_kp_back", AeKeep, G + "_cak_ae_kp_back", "sotor_vp2_cak_opt_back", null, null, 90);
            CLine("cak_ae_kp_back_r", G + "_cak_ae_kp_back", "sotor_vp2_cl_ask", (AeAnyLeft, Qs), (null, Top));

            Opt(s, "cak_cr", Qs, G + "_cak_cr_in", "sotor_vp2_eak_opt_crown", () => royal() && CrownLeft(), null, 103);
            Say(s, "cak_cr_in", G + "_cak_cr_in", G + "_cak_cr", "sotor_vp2_cak_ask_r");
            Opt(s, "cak_royal", G + "_cak_cr", G + "_cak_royal", "sotor_vp2_cak_opt_royal", () => wooing() && (NotAsked("cak_royal") || WinMoreLeft()), () => Asked("cak_royal"), 104);
            Say(s, "cak_royal_r1", G + "_cak_royal", G + "_cak_royal_2", "sotor_vp2_cak_royal_r1");
            CLine("cak_royal_r2", G + "_cak_royal_2", "sotor_vp2_cak_royal_r2", (WinMoreLeft, G + "_cak_crf"), (CrownLeft, G + "_cak_cr"), (null, Qs));
            Ask(s, "cak_g", G + "_cak_crf", G + "_cak_g", "s10_royal_countess_opt_g", null, 104);
            CLine("cak_g_r", G + "_cak_g", "s10_royal_countess_g", (WinMoreLeft, G + "_cak_crf"), (CrownLeft, G + "_cak_cr"), (null, Qs));
            Ask(s, "cak_wed", G + "_cak_crf", G + "_cak_wed", "sotor_vp2_cak_opt_wed_whatif", () => SotorRoyalCourtship.Obstacle == null, 103);
            CLine("cak_wed_r", G + "_cak_wed", "sotor_vp2_cak_wed_whatif_r", (WinMoreLeft, G + "_cak_crf"), (CrownLeft, G + "_cak_cr"), (null, Qs));

            Opt(s, "cak_plan", G + "_cak_cr", G + "_cak_plan", "sotor_vp2_cak_opt_plan", () => wooing(), null, 102);
            CLine("cak_plan_r", G + "_cak_plan", "sotor_vp2_cak_plan_r", (CrownLeft, G + "_cak_cr"), (null, Qs));
            Opt(s, "cak_crf_back", G + "_cak_crf", G + "_cak_crb", "sotor_vp2_cak_opt_back", null, null, 90);
            CLine("cak_crb_r", G + "_cak_crb", "sotor_vp2_cl_ask", (CrownLeft, G + "_cak_cr"), (null, Qs));

            Opt(s, "cak_hit", G + "_cak_cr", G + "_cak_hit", "sotor_vp2_cak_opt_hit", () => HitOpen() && SotorRoyalCourtship.SetNames(), null, 105);

            Say(s, "cak_hit_r", G + "_cak_hit", G + "_cak_hit_ch", "sotor_vp2_cak_hit_r", null,
                () => { SotorRoyalCourtship.OfferSettlement(); return SotorRoyalCourtship.SetNames(); });
            Opt(s, "cak_hit_yes", G + "_cak_hit_ch", G + "_cak_hit_yes", "sotor_vp2_cak_opt_hit_yes", null, SotorRoyalCourtship.AcceptHit, 103);
            CLine("cak_hit_yes_r", G + "_cak_hit_yes", "sotor_vp2_cak_hit_yes_r", (CrownLeft, G + "_cak_cr"), (null, Qs));
            Opt(s, "cak_hit_you", G + "_cak_hit_ch", G + "_cak_hit_you", "sotor_vp2_cak_opt_hit_you", () => NotAsked("cak_hit_you"), () => Asked("cak_hit_you"), 102);
            Say(s, "cak_hit_you_r", G + "_cak_hit_you", G + "_cak_hit_ch", "sotor_vp2_cak_hit_you_r");
            Opt(s, "cak_hit_no", G + "_cak_hit_ch", G + "_cak_hit_no", "sotor_vp2_cak_opt_hit_later", null, null, 90);
            CLine("cak_hit_no_r", G + "_cak_hit_no", "sotor_vp2_cak_hit_later_r", (CrownLeft, G + "_cak_cr"), (null, Qs));
            Opt(s, "cak_cr_back", G + "_cak_cr", G + "_cak_cr_back", "sotor_vp2_cak_opt_back", null, null, 90);
            Say(s, "cak_cr_back_r", G + "_cak_cr_back", Qs, "sotor_vp2_cl_ask");

            Opt(s, "cak_et", Qs, G + "_cak_et_in", "sotor_vp2_cak_opt_about_elder", () => royal() && ElderTopicLeft(), null, 102);
            Say(s, "cak_et_in", G + "_cak_et_in", G + "_cak_et", "sotor_vp2_cak_ask_r");
            Opt(s, "cak_axe", G + "_cak_et", G + "_cak_axe", "sotor_vp2_cak_opt_axe", () => NotAsked("cak_axe") || ExileMoreLeft(), () => Asked("cak_axe"), 104);
            CLine("cak_axe_r", G + "_cak_axe", "sotor_vp2_cak_axe_r", (ExileMoreLeft, G + "_cak_etf"), (ElderTopicLeft, G + "_cak_et"), (null, Qs));
            Ask(s, "cak_i", G + "_cak_etf", G + "_cak_i", "s10_royal_countess_opt_i", null, 104);
            CLine("cak_i_r", G + "_cak_i", "s10_royal_countess_i", (ExileMoreLeft, G + "_cak_etf"), (ElderTopicLeft, G + "_cak_et"), (null, Qs));
            Ask(s, "cak_j", G + "_cak_etf", G + "_cak_j", "s10_royal_countess_opt_j", null, 103);
            CLine("cak_j_r", G + "_cak_j", "s10_royal_countess_j", (ExileMoreLeft, G + "_cak_etf"), (ElderTopicLeft, G + "_cak_et"), (null, Qs));
            Opt(s, "cak_etf_back", G + "_cak_etf", G + "_cak_etb", "sotor_vp2_cak_opt_back", null, null, 90);
            CLine("cak_etb_r", G + "_cak_etb", "sotor_vp2_cl_ask", (ElderTopicLeft, G + "_cak_et"), (null, Qs));
            Ask(s, "cak_h", G + "_cak_et", G + "_cak_h", "s10_royal_countess_opt_h", null, 103);
            CLine("cak_h_r", G + "_cak_h", "s10_royal_countess_h", (ElderTopicLeft, G + "_cak_et"), (null, Qs));
            Opt(s, "cak_et_back", G + "_cak_et", G + "_cak_et_back", "sotor_vp2_cak_opt_back", null, null, 90);
            Say(s, "cak_et_back_r", G + "_cak_et_back", Qs, "sotor_vp2_cl_ask");

            bool ElderLeft() => NotAsked("cak_wo1") || NotAsked("cak_el");
            Ask(s, "cak_wo", G + "_cak_q", G + "_cak_wo", "s8_after_the_knighting_the_countess_opt_b",
                () => !SotorBloodPath.Flag(SotorBloodEnd.KReckoned) && Step < SotorBloodPath.WeddingDone, 104);
            Say(s, "cak_wo_r", G + "_cak_wo", G + "_cak_wo_ch", "s8_after_the_knighting_the_countess_4");
            Ask(s, "cak_wo1", G + "_cak_wo_ch", G + "_cak_wo1", "s8_after_the_knighting_the_countess_opt_c", null, 102);
            Say(s, "cak_wo1_more", G + "_cak_wo1", G + "_cak_wo_ch", "s8_after_the_knighting_the_countess_3", null, () => ElderLeft(), null, P + 1);
            Say(s, "cak_wo1_r", G + "_cak_wo1", G + "_cak_q", "s8_after_the_knighting_the_countess_3");
            Ask(s, "cak_el", G + "_cak_wo_ch", G + "_cak_el", "sotor_vp2_cak_opt_elder", null, 101);
            Say(s, "cak_el_r", G + "_cak_el", G + "_cak_el_ch", "sotor_vp2_cak_elder_r");
            Ask(s, "cak_el1", G + "_cak_el_ch", G + "_cak_el1", "sotor_vp2_cak_opt_peace", null, 101);
            Say(s, "cak_el1_more", G + "_cak_el1", G + "_cak_wo_ch", "sotor_vp2_cak_peace_r", null, () => ElderLeft(), null, P + 1);
            Say(s, "cak_el1_r", G + "_cak_el1", G + "_cak_q", "sotor_vp2_cak_peace_r");
            Opt(s, "cak_el_back", G + "_cak_el_ch", G + "_cak_el_back", "sotor_vp2_cak_opt_back", null, null, 90);
            Say(s, "cak_el_back_more", G + "_cak_el_back", G + "_cak_wo_ch", "sotor_vp2_cl_ask", null, () => ElderLeft(), null, P + 1);
            Say(s, "cak_el_back_r", G + "_cak_el_back", G + "_cak_q", "sotor_vp2_cl_ask");
            Opt(s, "cak_wo_back", G + "_cak_wo_ch", G + "_cak_wo_back", "sotor_vp2_cak_opt_back", null, null, 90);
            Say(s, "cak_wo_back_r", G + "_cak_wo_back", G + "_cak_q", "sotor_vp2_cl_ask");
            Opt(s, "cak_q_back", G + "_cak_q", G + "_cak_q_back", "sotor_vp2_cak_opt_back", null, null, 90);
            Say(s, "cak_q_back_r", G + "_cak_q_back", G + "_cak_ch", "sotor_vp2_cak_back_r");

            Opt(s, "cak_d", G + "_cak_ch", SotorBloodPathDialogs.LessonHub, "s9_the_countess_at_the_keep_opt_d", null, null, 103);

            Ask(s, "cak_e", G + "_cak_q", G + "_cak_e", "s9_the_countess_at_the_keep_opt_e", () => Step == SotorBloodPath.Furnishing, 104);
            Run(s, "cak_e", G + "_cak_e", G + "_cak_q", null, null, P,
                (null, "s9_the_countess_at_the_keep_6"), (null, "s9_the_countess_at_the_keep_7"),

                (null, "sotor_vp2_cak_tradesmen_who"));
            Opt(s, "cak_f", G + "_cak_ch", G + "_cak_f", "s9_the_countess_at_the_keep_opt_f", null, null, 90);
            Say(s, "cak_f_r", G + "_cak_f", Close, "s9_the_countess_at_the_keep_8");

            Say(s, "c_early_lib", "start", Close, "sotor_vp2_c_library", null,
                () => IsCountess && Walking && Step < SotorBloodPath.Knighted && !SotorBloodPath.Flag(KLibrarySeen) && Begin(),
                () => SotorBloodPath.SetFlag(KLibrarySeen), P + 2);

            Say(s, "c_early", "start", Close, "sotor_vp2_c_early_greet", null,
                () => IsCountess && Walking && Step < SotorBloodPath.Knighted && Begin(), null, P + 1);

            Say(s, "hak", "start", G + "_hak_ch", "s9_halder_at_the_keep_1", null,
                () => IsHalder && Walking && !Evening && Begin(), null, P + 5);

            Ask(s, "hak_a", G + "_hak_ch", G + "_hak_a", "s9_halder_at_the_keep_opt_a", null, 102);
            Say(s, "hak_a_sub", G + "_hak_a", G + "_hak_a_more", "s9_halder_at_the_keep_2", null, () => Step < SotorBloodPath.RoyalOrders, null, P + 1);
            Say(s, "hak_a_r", G + "_hak_a", G + "_hak_ch", "s9_halder_at_the_keep_2");
            Ask(s, "hak_h", G + "_hak_a_more", G + "_hak_h", "sotor_vp2_hak_opt_hunters", null, 101);
            Say(s, "hak_h_r", G + "_hak_h", G + "_hak_ch", "sotor_vp2_hak_hunters_r");
            Opt(s, "hak_a_back", G + "_hak_a_more", G + "_hak_back", "s9_halder_at_the_keep_opt_c", null, null, 90);
            Ask(s, "hak_b", G + "_hak_ch", G + "_hak_b", "s9_halder_at_the_keep_opt_b", null, 101);
            Say(s, "hak_b_r", G + "_hak_b", G + "_hak_b_more", "s9_halder_at_the_keep_3");
            Ask(s, "hak_b1", G + "_hak_b_more", G + "_hak_b1", "sotor_vp2_hak_opt_hungry", null, 101);
            Say(s, "hak_b1_r", G + "_hak_b1", G + "_hak_ch", "sotor_vp2_hak_hungry_r");
            Opt(s, "hak_b_back", G + "_hak_b_more", G + "_hak_back", "s9_halder_at_the_keep_opt_c", null, null, 90);
            Say(s, "hak_back_r", G + "_hak_back", G + "_hak_ch", "sotor_vp2_hak_back_r");
            Ask(s, "hak_w", G + "_hak_ch", G + "_hak_w", "sotor_vp2_hak_opt_wedding",
                () => Step >= SotorBloodPath.RoyalOrders && Step <= SotorBloodPath.PlanHeard, 100);
            Say(s, "hak_w_r", G + "_hak_w", G + "_hak_ch", "sotor_vp2_hak_wedding_r");
            Opt(s, "hak_c", G + "_hak_ch", Close, "s9_halder_at_the_keep_opt_c", null, null, 90);

            Say(s, "rak", "start", G + "_rak_ch", "s9_rowan_at_the_keep_1", null,
                () => IsRowan && Walking && !Evening && Begin(), () => _rakAgain = false, P + 4);

            Say(s, "rak_royal_sp", "start", G + "_rak_ch", "s10_royal_rowan_1", null,
                () => IsRowan && Walking && !Evening && RoyalStage && SotorBloodPath.Flag(SotorBloodEnd.KSpouseRemoved) && Begin(), () => _rakAgain = false, P + 5);
            Say(s, "rak_royal", "start", G + "_rak_ch", "s10_royal_rowan_2", null,
                () => IsRowan && Walking && !Evening && RoyalStage && Begin(), () => _rakAgain = false, P + 5);

            Say(s, "rak_after_won", "start", G + "_rak_ch", "s3_rowan_s_challenge_4", null,
                () => IsRowan && Walking && SotorKeepSpar.JustEnded && SotorKeepSpar.PlayerWon && Begin(),
                () => { SotorKeepSpar.JustEnded = false; _rakAgain = true; }, P + 7);
            Say(s, "rak_after", "start", G + "_rak_ch", "sotor_vp2_rowan_spar_won", null,
                () => IsRowan && Walking && SotorKeepSpar.JustEnded && Begin(),
                () => { SotorKeepSpar.JustEnded = false; _rakAgain = true; }, P + 6);

            Say(s, "rak_last", "start", G + "_rak_last_ch", "sotor_vp2_rsp_offer", null,
                () => IsRowan && Walking && Step == SotorBloodPath.CountessReturned
                      && !SotorBloodPath.Flag(SotorBloodEnd.KLastSparOffered) && Begin(), () => _rakAgain = false, P + 8);
            Opt(s, "rak_last_a", G + "_rak_last_ch", Close, "s11_the_countess_returns_opt_a", null, () =>
            {
                SotorBloodPath.SetFlag(SotorBloodEnd.KLastSparOffered);
                Campaign.Current.ConversationManager.ConversationEndOneShot += SotorKeepSpar.Start;
            }, 101);
            Opt(s, "rak_last_b", G + "_rak_last_ch", G + "_rak_last_b", "s11_the_countess_returns_opt_b", null,
                () => SotorBloodPath.SetFlag(SotorBloodEnd.KLastSparOffered), 100);
            Say(s, "rak_last_b_r", G + "_rak_last_b", Close, "sotor_vp2_rsp_no_r");
            Opt(s, "rak_spar_again", G + "_rak_ch", G + "_rak_spar", "s3_rowan_s_challenge_opt_a", () => _rakAgain, null, 103);
            Opt(s, "rak_spar", G + "_rak_ch", G + "_rak_spar", "sotor_vp2_rak_opt_spar", () => !_rakAgain, null, 103);
            Say(s, "rak_spar_r", G + "_rak_spar", Close, "s3_rowan_s_challenge_3", null, null,
                () => Campaign.Current.ConversationManager.ConversationEndOneShot += SotorKeepSpar.Start);

            const string RQ = G + "_rak_q", RTop = G + "_rak_ch";
            var rakQs = new (string Key, Func<bool> Avail)[]
            {

                ("rak_a", () => SotorBloodPath.Before(SotorBloodPath.WeddingDone)),
                ("rak_b", () => Step <= SotorBloodPath.Furnished),
                ("rak_cn", () => !SotorBloodEnd.CountessGone),

                ("rak_wd", () => RoyalStage),
                ("rak_af", () => Step == SotorBloodPath.CountessReturned),
                ("rak_now", () => SotorBloodPath.AtLeast(SotorBloodPath.Ascended)),

                ("rak_fu", () => SotorBloodPath.AtLeast(SotorBloodPath.Knighted)),
            };
            bool RLeft() => rakQs.Any(q => NotAsked(q.Key) && q.Avail());
            void RLand(string id, string input, string text, string more = null, string moreKey = null)
            {
                if (more != null) Say(s, id + "_more", input, more, text, null, () => NotAsked(moreKey), null, P + 2);
                Say(s, id + "_list", input, RQ, text, null, () => RLeft(), null, P + 1);
                Say(s, id + "_top", input, RTop, text, null, null, null, P);
            }
            void RMore(string key, string more, string opt, string answer)
            {
                Ask(s, key, more, G + "_" + key, opt, null, 101);
                RLand(key + "_r", G + "_" + key, answer);
                Opt(s, key + "_back", more, G + "_rak_more_back", "s3_rowan_s_challenge_opt_c6", null, null, 90);
            }
            Opt(s, "rak_q", RTop, G + "_rak_q_in", "s3_rowan_s_challenge_opt_c", null, null, 102);
            Say(s, "rak_q_in", G + "_rak_q_in", RQ, "s3_rowan_s_challenge_6");
            Ask(s, "rak_a", RQ, G + "_rak_a", "s9_rowan_at_the_keep_opt_a", rakQs[0].Avail, 104);
            RLand("rak_a_r", G + "_rak_a", "s9_rowan_at_the_keep_2", G + "_rak_a_more", "rak_a1");
            RMore("rak_a1", G + "_rak_a_more", "sotor_vp2_rak_opt_found", "sotor_vp2_rak_found_r");
            Ask(s, "rak_b", RQ, G + "_rak_b", "s9_rowan_at_the_keep_opt_b", rakQs[1].Avail, 103);
            RLand("rak_b_r", G + "_rak_b", "s9_rowan_at_the_keep_3", G + "_rak_b_more", "rak_b1");
            RMore("rak_b1", G + "_rak_b_more", "sotor_vp2_rak_opt_bother", "sotor_vp2_rak_bother_r");
            Ask(s, "rak_cn", RQ, G + "_rak_cn", "sotor_vp2_rak_opt_countess", rakQs[2].Avail, 102);
            RLand("rak_cn_r", G + "_rak_cn", "sotor_vp2_rak_countess_r", G + "_rak_cn_more", "rak_cn1");
            RMore("rak_cn1", G + "_rak_cn_more", "sotor_vp2_rak_opt_elder", "sotor_vp2_rak_elder_r");
            Ask(s, "rak_fu", RQ, G + "_rak_fu", "s8_after_the_knighting_rowan_opt_b", rakQs[6].Avail, 102);
            RLand("rak_fu_r", G + "_rak_fu", "s8_after_the_knighting_rowan_3", G + "_rak_fu_more", "rak_fu1");
            RMore("rak_fu1", G + "_rak_fu_more", "sotor_vp2_akr_opt_feel", "sotor_vp2_akr_feel_r");
            Ask(s, "rak_wd", RQ, G + "_rak_wd", "sotor_vp2_rak_opt_wedding", rakQs[3].Avail, 101);

            bool WdLeft() => NotAsked("rak_pl") || NotAsked("rak_ct");
            Say(s, "rak_wd_r_more", G + "_rak_wd", G + "_rak_wd_more", "sotor_vp2_rak_wedding_r", null, () => WdLeft(), null, P + 2);
            RLand("rak_wd_r", G + "_rak_wd", "sotor_vp2_rak_wedding_r");
            Ask(s, "rak_pl", G + "_rak_wd_more", G + "_rak_pl", "s10_royal_rowan_opt_i", null, 102);
            Say(s, "rak_pl_more", G + "_rak_pl", G + "_rak_wd_more", "s10_royal_rowan_i", null, () => WdLeft(), null, P + 2);
            RLand("rak_pl_r", G + "_rak_pl", "s10_royal_rowan_i");
            Ask(s, "rak_ct", G + "_rak_wd_more", G + "_rak_ct", "s10_royal_rowan_opt_j", null, 101);
            Say(s, "rak_ct_more", G + "_rak_ct", G + "_rak_wd_more", "s10_royal_rowan_j", null, () => WdLeft(), null, P + 2);
            RLand("rak_ct_r", G + "_rak_ct", "s10_royal_rowan_j");
            Opt(s, "rak_wd_back", G + "_rak_wd_more", G + "_rak_more_back", "s3_rowan_s_challenge_opt_c6", null, null, 90);
            Ask(s, "rak_af", RQ, G + "_rak_af", "sotor_vp2_rak_opt_after", rakQs[4].Avail, 101);
            RLand("rak_af_r", G + "_rak_af", "sotor_vp2_rak_after_r");
            Ask(s, "rak_now", RQ, G + "_rak_now", "sotor_vp2_rak_opt_now", rakQs[5].Avail, 101);
            RLand("rak_now_r", G + "_rak_now", "sotor_vp2_rak_now_r");

            Say(s, "rak_more_back_list", G + "_rak_more_back", RQ, "sotor_vp2_rak_back_r", null, () => RLeft(), null, P + 1);
            Say(s, "rak_more_back_top", G + "_rak_more_back", RTop, "sotor_vp2_rak_back_r");
            Opt(s, "rak_q_back", RQ, G + "_rak_q_back", "s3_rowan_s_challenge_opt_c6", null, null, 90);
            Say(s, "rak_q_back_r", G + "_rak_q_back", RTop, "sotor_vp2_rak_back_r");
            Opt(s, "rak_c", G + "_rak_ch", G + "_rak_c", "s9_rowan_at_the_keep_opt_c", null, null, 90);
            Say(s, "rak_c_r", G + "_rak_c", Close, "s9_rowan_at_the_keep_4");

            Say(s, "nb_smith", "start", G + "_nb_ch", "sotor_vp2_bk_smith_hello", null, () => IsSmith && Begin(), null, P + 5);
            Say(s, "nb_merchant", "start", G + "_nb_ch", "sotor_vp2_bk_merchant_hello", null, () => IsMerchant && Begin(), null, P + 5);
            Say(s, "nb_steward", "start", Close, "sotor_vp2_bk_steward_hello", null, () => IsSteward && Begin(), null, P + 5);

            Opt(s, "nb_wares", G + "_nb_ch", G + "_nb_wares", "sotor_vp2_bk_opt_wares", null, null, 101);
            Say(s, "nb_wares_r", G + "_nb_wares", Close, "sotor_vp2_bk_wares_r", null, null, () =>
            {
                if (IsMerchant) SotorBloodKeep.OpenMerchant();
                else SotorBloodKeep.OpenArmory();
            });

            Ask(s, "nb_table", G + "_nb_ch", G + "_nb_table", "sotor_vp2_bk_opt_table", () => IsMerchant, 102);
            Say(s, "nb_table_r", G + "_nb_table", G + "_nb_tq", "sotor_vp2_bk_merchant_table_r");
            Ask(s, "nb_juice", G + "_nb_tq", G + "_nb_juice", "sotor_vp2_bk_opt_juice", () => IsMerchant, 102);
            Say(s, "nb_juice_r", G + "_nb_juice", G + "_nb_ch", "sotor_vp2_bk_merchant_juice_r");

            Opt(s, "nb_tq_back", G + "_nb_tq", G + "_nb_tq_back", "s9_rowan_at_the_keep_opt_c", null, null, 90);
            Say(s, "nb_tq_back_r", G + "_nb_tq_back", G + "_nb_ch", "sotor_vp2_cl_else");
            Opt(s, "nb_bye", G + "_nb_ch", Close, "sotor_vp2_bk_opt_carry_on", null, null, 100);
        }

        public const int PoachRelation = 10, PoachGold = 10000, PoachGoal = 2;

        private static Hero Notable => Hero.OneToOneConversationHero;

        private static string RoleOf(Hero h)
        {
            if (h == null || !h.IsNotable || h.IsDead) return null;
            if (h.IsArtisan) return SotorBloodKeep.Smith;
            if (h.IsMerchant) return SotorBloodKeep.Merchant;
            if (h.IsHeadman || h.IsGangLeader) return SotorBloodKeep.Steward;
            return null;
        }

        private static bool CanAsk(string role)
        {
            if (!SotorBloodPath.OnPath || Step != SotorBloodPath.Furnishing || InKeep) return false;
            Hero h = Notable;
            var b = SotorBloodKeep.B;

            if (h == null || b == null || RoleOf(h) != role || b.RoleFilled(role) || b.IsPoached(h)) return false;
            Begin();
            return true;
        }

        private static bool PoachWaitLine()
        {
            int days = SotorBloodKeep.B?.PoachDaysLeft(Notable) ?? 0;
            if (days <= 0) return false;
            MBTextManager.SetTextVariable("SOTOR_RETRY_DAYS", days);
            MBTextManager.SetTextVariable("SOTOR_PO_WAIT", SotorText.GetObject("sotor_teach_refuse_recent_failure"));
            return true;
        }

        private static bool KnowsYou => (Notable?.GetRelationWithPlayer() ?? 0) >= PoachRelation;

        private static PersuasionTask _poTask;
        private static bool _poArgued;
        private static readonly Dictionary<PersuasionOptionArgs, string> _poIds = new Dictionary<PersuasionOptionArgs, string>();
        private static bool PoLive => _poTask != null && ConversationManager.GetPersuasionIsActive();

        private const float PoSuccess = 1f, PoFail = 0f, PoCritSuccess = 2f, PoCritFail = 2f;

        private static (SkillObject Skill, TraitObject Trait, string Line)[] PoArguments(string role)
        {
            var charm = (DefaultSkills.Charm, DefaultTraits.Honor, "sotor_vp2_po_arg_charm");
            var trade = (DefaultSkills.Trade, DefaultTraits.Calculating, "sotor_vp2_po_arg_trade");
            var roguery = (DefaultSkills.Roguery, DefaultTraits.Mercy, "sotor_vp2_po_arg_roguery");
            var steward = (DefaultSkills.Steward, DefaultTraits.Generosity, "sotor_vp2_po_arg_steward");
            if (role == SotorBloodKeep.Smith) return new[] { steward, charm, trade };
            if (role == SotorBloodKeep.Merchant) return new[] { trade, charm, roguery };
            return new[] { roguery, steward, charm };
        }

        private static PersuasionArgumentStrength Band(int relation) =>
            relation >= 50 ? PersuasionArgumentStrength.Normal : relation >= 20 ? PersuasionArgumentStrength.Hard : PersuasionArgumentStrength.VeryHard;

        private static PersuasionArgumentStrength Shift(PersuasionArgumentStrength s, int steps)
        {
            int v = Math.Max((int)PersuasionArgumentStrength.ExtremelyHard, Math.Min((int)PersuasionArgumentStrength.ExtremelyEasy, (int)s + steps));
            return (PersuasionArgumentStrength)v;
        }

        private static int SkillShift(int value) => (int)Math.Round(Math.Max(0, Math.Min(250, value)) / 250f * 2f - 1f);

        private static void StartPoachPersuasion(string role)
        {
            Hero h = Notable;
            _poArgued = false;
            _poIds.Clear();
            try
            {
                int rel = (int)(h?.GetRelationWithPlayer() ?? 0f);
                PersuasionArgumentStrength band = Band(rel);
                _poTask = new PersuasionTask(0)
                {
                    SpokenLine = SotorText.GetObject("sotor_vp2_po_listen"),
                    FinalFailLine = SotorText.GetObject("sotor_kiss_fail_generic"),
                };
                var parts = new List<string>();
                var args = PoArguments(role);
                for (int i = 0; i < args.Length; i++)
                {
                    bool own = i == 0;
                    int skill = Hero.MainHero?.GetSkillValue(args[i].Skill) ?? 0;
                    var strength = Shift(band, SkillShift(skill) + (own ? 1 : 0));
                    var option = new PersuasionOptionArgs(args[i].Skill, args[i].Trait, TraitEffect.Positive, strength, own,
                        SotorText.GetObject(args[i].Line), null, false, true);
                    _poTask.AddOptionToTask(option);
                    _poIds[option] = args[i].Line;
                    parts.Add($"{args[i].Skill.StringId}({skill})->{strength}{(own ? " own/crit" : "")}");
                }
                ConversationManager.StartPersuasion(GoalPastPerks(PoachGoal), PoSuccess, PoFail, PoCritSuccess, PoCritFail, 0f, PersuasionDifficulty.Medium);
                SotorLog.Info($"Blood Keep: persuading {h?.Name} ({role}), relation {rel} -> {band}, needs {PoachGoal}: {string.Join(", ", parts)}.");
            }
            catch (Exception ex)
            {
                SotorLog.Error($"Blood Keep: the persuasion for {h?.Name} failed to start ({ex.GetType().Name}): {ex.Message}");
                _poTask = null;
            }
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

        private static PersuasionOptionArgs PoOption(int slot) =>
            _poTask != null && slot < _poTask.Options.Count ? _poTask.Options[slot] : null;

        private static bool PoArgShown(int slot)
        {
            var o = PoOption(slot);
            if (!PoLive || o == null) return false;
            MBTextManager.SetTextVariable("SOTOR_PO_ARG_" + (slot + 1), o.Line);
            return true;
        }

        private static bool PoWon() => PoLive && ConversationManager.GetPersuasionProgressSatisfied();

        private static bool PoLost() => PoLive && !ConversationManager.GetPersuasionProgressSatisfied() && _poTask.Options.All(o => o.IsBlocked);

        private static bool PoReact()
        {
            if (!PoLive) return false;
            Tuple<PersuasionOptionArgs, PersuasionOptionResult> last = null;
            try { last = ConversationManager.GetPersuasionChosenOptions()?.LastOrDefault(); } catch { }
            string id;
            switch (last?.Item2)
            {
                case PersuasionOptionResult.CriticalSuccess: id = "sotor_kiss_react_crit"; break;
                case PersuasionOptionResult.Success: id = "sotor_kiss_react_success"; break;
                case PersuasionOptionResult.CriticalFailure: id = "sotor_kiss_react_critfail"; break;
                default: id = "sotor_kiss_react_fail"; break;
            }
            MBTextManager.SetTextVariable("SOTOR_PO_REACT", SotorText.GetObject(id));
            return true;
        }

        private static void PoArgued(int slot)
        {
            _poArgued = true;
            var o = PoOption(slot);
            string id = o != null && _poIds.TryGetValue(o, out string v) ? v : "?";
            SotorLog.Info($"Blood Keep: argued {id} ({o?.SkillUsed?.StringId}, {o?.ArgumentStrength}) with {Notable?.Name}.");
        }

        private static void EndPoachPersuasion()
        {
            try
            {
                if (ConversationManager.GetPersuasionIsActive()) ConversationManager.EndPersuasion();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: ending the persuasion failed ({ex.GetType().Name}): {ex.Message}");
            }
            _poTask = null;
        }

        private static void PoachWon(string role)
        {
            Hero h = Notable;
            EndPoachPersuasion();
            if (h == null) return;
            TaleWorlds.CampaignSystem.Actions.GiveGoldAction.ApplyBetweenCharacters(Hero.MainHero, h, PoachGold, false);
            SotorBloodKeep.B?.Poach(h, role);
            SotorLog.Info($"Blood Keep: {h.Name} ({role}) is won over for {PoachGold} gold.");
        }

        private static void PoachRefused(string role, string why)
        {
            Hero h = Notable;
            EndPoachPersuasion();
            if (h == null) return;
            int penalty = SotorBloodKissBehavior.RejectionPenalty();
            SotorBloodKeep.B?.PoachRefused(h);
            TaleWorlds.CampaignSystem.Actions.ChangeRelationAction.ApplyPlayerRelation(h, penalty);
            SotorLog.Info($"Blood Keep: {h.Name} ({role}) turns you down ({why}); relation {penalty}, a week's wait.");
        }

        private static void PoachAbandoned(string role)
        {
            Hero h = Notable;
            bool argued = _poArgued;
            EndPoachPersuasion();
            if (argued && h != null) SotorBloodKeep.B?.PoachRefused(h);
            SotorLog.Info($"Blood Keep: you backed out with {h?.Name} ({role}){(argued ? "; a week's wait" : "")}.");
        }

        private static bool HasGold(out TextObject why)
        {
            why = null;
            if (Hero.MainHero != null && Hero.MainHero.Gold >= PoachGold) return true;
            why = SotorText.GetObject("sotor_vp2_bk_poach_cost");
            why.SetTextVariable("COST", PoachGold);
            return false;
        }

        private static void AddPoaching(CampaignGameStarter s)
        {
            AddPoach(s, SotorBloodKeep.Smith, "s9_poaching_a_smith");
            AddPoach(s, SotorBloodKeep.Merchant, "s9_poaching_a_merchant");
            AddPoach(s, SotorBloodKeep.Steward, "s9_poaching_a_steward");
        }

        private static void AddPoach(CampaignGameStarter s, string role, string scene)
        {
            string k = "po_" + role;

            s.AddPlayerLine(G + "_" + k, "hero_main_options", G + "_" + k + "_r", SotorText.Get(V(scene + "_1")), () => CanAsk(role), null, 110);

            s.AddDialogLine(G + "_" + k + "_wait", G + "_" + k + "_r", Close, "{SOTOR_PO_WAIT}", () => PoachWaitLine(), null, P + 1);
            Say(s, k + "_2", G + "_" + k + "_r", G + "_" + k + "_ch", scene + "_2", null, null, null, P);

            s.AddPlayerLine(G + "_" + k + "_a", G + "_" + k + "_ch", G + "_" + k + "_a", SotorText.Get(V(scene + "_opt_a")), null,
                null, 102, (out TextObject why) => HasGold(out why));
            Say(s, k + "_a_no", G + "_" + k + "_a", Close, scene + "_no", null, () => !KnowsYou, () => PoachRefused(role, "a stranger"), P + 2);
            Say(s, k + "_a_listen", G + "_" + k + "_a", G + "_" + k + "_opts", "sotor_vp2_po_listen", null, () => KnowsYou,
                () => StartPoachPersuasion(role), P + 1);

            for (int i = 0; i < 3; i++)
            {
                int slot = i;
                s.AddPlayerLine(G + "_" + k + "_arg" + slot, G + "_" + k + "_opts", G + "_" + k + "_rx", "{SOTOR_PO_ARG_" + (slot + 1) + "}",
                    () => PoArgShown(slot), () => PoArgued(slot), 100 - slot,
                    (out TextObject e) => { e = TextObject.GetEmpty(); return PoOption(slot) != null && !PoOption(slot).IsBlocked; },
                    () => PoOption(slot));
            }
            s.AddPlayerLine(G + "_" + k + "_bail", G + "_" + k + "_opts", Close, SotorText.Get("sotor_kiss_arg_bail"), () => PoLive,
                () => PoachAbandoned(role), 50);
            Say(s, k + "_yes", G + "_" + k + "_rx", Close, scene + "_3", null, () => PoWon(), () => PoachWon(role), P + 3);
            Say(s, k + "_no", G + "_" + k + "_rx", Close, "sotor_kiss_fail_generic", null, () => PoLost(), () => PoachRefused(role, "not persuaded"), P + 2);
            s.AddDialogLine(G + "_" + k + "_react", G + "_" + k + "_rx", G + "_" + k + "_opts", "{SOTOR_PO_REACT}", () => PoReact(), null, P + 1);

            Opt(s, k + "_x", G + "_" + k + "_ch", Close, "s9_rowan_at_the_keep_opt_c", null, null, 90);
        }
    }
}
