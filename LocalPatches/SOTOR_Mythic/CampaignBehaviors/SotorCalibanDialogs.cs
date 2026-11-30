using System;
using System.Collections.Generic;
using System.Linq;
using SOTOR.AbilitySystem;
using SOTOR.AbilitySystem.Missions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Conversation;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorCalibanDialogs
    {
        private const string G = "sotor_clb";
        private const int P = 670;
        private const string Close = "close_window";
        private const string LineVar = "{SOTOR_CLB_LINE}";

        private const string Hub = G + "_hub", Open = G + "_open", Terms = G + "_terms", Books = G + "_books", Place = G + "_place",
            TwEnd = G + "_tw_end", TwMoan = G + "_tw_moan";

        private static SotorMythicPathBehavior B => SotorMythicPathBehavior.Current;

        private static readonly Func<Agent> C = () => SotorCalibanSanctum.CalibanAgent;
        private static readonly Func<Agent> S = () => SotorServantSanctum.ServantAgent;
        private static readonly Func<Agent> You = () => Agent.Main;

        private static IAgent Opened => Campaign.Current?.ConversationManager?.ConversationAgents?.FirstOrDefault();

        private static bool InSanctum => SotorCalibanSanctum.Current != null && !SotorMythicBaseMission.PreviewNow
                                         && Mission.Current?.GetMissionBehavior<SotorMythicBaseMission>() != null;

        private static bool CalibanTalk()
        {
            Agent caliban = C();
            return caliban != null && InSanctum && (object)Opened == caliban;
        }

        private static bool ServantTalk()
        {
            Agent servant = S();
            return servant != null && InSanctum && (object)Opened == servant;
        }

        private static bool Is(IAgent a, Agent who) => who != null && (object)a == who;

        private static bool IsPlayer(IAgent a) => a?.Character != null && a.Character == CharacterObject.PlayerCharacter;

        private static bool Risen => B != null && B.Path == SotorPath.Lich && B.Step == SotorPathStep.Risen;

        private static int Rec(string key) => SotorCaliban.Get(key);

        private static bool DoorsOpen => B != null && B.Path == SotorPath.Lich
            && (B.Step == SotorPathStep.Risen || (B.Step == SotorPathStep.Accepted
                && ((B.Stage == SotorMythicPathBehavior.LichPhylactery && B.PhylStep >= SotorMythicPathBehavior.PhylShown)
                    || B.Stage >= SotorMythicPathBehavior.LichSpouse)));

        private static bool AfterGravemoot => B != null && B.Get(SotorMythicPathBehavior.KGravemootDone) > 0;

        private const string KServantForm = "clb_srv_form";

        private static bool ServantFormDue => Rec(KServantForm) == 0 && !SotorCaliban.LessonOwed;

        private static void ServantFormSaid() => SotorCaliban.Set(KServantForm, 1);

        private static readonly HashSet<string> _asked = new HashSet<string>();
        private static Agent _lastSpeaker;

        private static bool Begin()
        {
            _asked.Clear();
            _lastSpeaker = null;
            try
            {
                if (CharacterObject.PlayerCharacter != null) Helpers.StringHelpers.SetCharacterProperties("PLAYER", CharacterObject.PlayerCharacter);
                if (Hero.MainHero != null) MBTextManager.SetTextVariable("PLAYER_NAME", Hero.MainHero.Name);
            }
            catch { }
            return true;
        }

        internal static void OnTalkEnded()
        {
            _asked.Clear();
            _lastSpeaker = null;

            SotorCaliban.LessonsFade("the talk ended");
            if (SotorVoiceActingCompat.LineVoiceSwapped) SotorVoiceActingCompat.RestoreLineVoice("the talk ended");
        }

        private static bool Join(Func<Agent> who)
        {
            var cm = Campaign.Current?.ConversationManager;
            Agent a = who?.Invoke();
            if (cm == null || a == null || !a.IsActive()) return true;
            try
            {
                if (!cm.ConversationAgents.Any(c => (object)c == a)) cm.AddConversationAgents(new IAgent[] { a }, true);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Caliban: an agent could not join the talk ({ex.GetType().Name}): {ex.Message}");
            }
            return true;
        }

        private static readonly Dictionary<string, string> Parent = new Dictionary<string, string>();
        private static readonly Dictionary<string, List<(string key, Func<bool> only)>> Keys = new Dictionary<string, List<(string, Func<bool>)>>();

        private static bool HasLeft(string hub)
        {
            if (!Keys.TryGetValue(hub, out var keys)) return true;
            foreach (var (key, only) in keys)
                if (!_asked.Contains(key) && (only == null || only())) return true;
            return false;
        }

        private static string Landing(string hub)
        {
            while (!HasLeft(hub) && Parent.TryGetValue(hub, out var up)) hub = up;
            return hub;
        }

        private static void Say(CampaignGameStarter s, string id, string input, string output, string text, Func<Agent> speaker = null,
            ConversationSentence.OnConditionDelegate condition = null, ConversationSentence.OnConsequenceDelegate consequence = null,
            int priority = P, Func<Agent> to = null)
        {
            ConversationSentence.OnConditionDelegate chosen = () =>
            {
                if (condition != null && !condition()) return false;
                _lastSpeaker = speaker?.Invoke();
                return true;
            };
            string body = text.StartsWith("{", StringComparison.Ordinal) ? text : SotorText.Get(text);
            var line = s.AddDialogLine(G + "_" + id, input, output, body, chosen, consequence, priority);
            if (line == null || speaker == null) return;
            line.IsSpeaker = a => Is(a, speaker());
            line.IsListener = a =>
            {
                Agent t = to?.Invoke();
                return t != null ? Is(a, t) : IsPlayer(a);
            };
        }

        private static void Run(CampaignGameStarter s, string key, string input, string output, ConversationSentence.OnConditionDelegate condition,
            ConversationSentence.OnConsequenceDelegate consequence, int priority, params (Func<Agent> who, Func<Agent> to, string text)[] lines)
        {
            for (int i = 0; i < lines.Length; i++)
            {
                string from = i == 0 ? input : G + "_" + key + "_" + i;
                string next = i == lines.Length - 1 ? output : G + "_" + key + "_" + (i + 1);
                Say(s, key + "_l" + i, from, next, lines[i].text, lines[i].who, i == 0 ? condition : null,
                    i == lines.Length - 1 ? consequence : null, i == 0 ? priority : P, lines[i].to);
            }
        }

        private static void Opt(CampaignGameStarter s, string id, string input, string output, string text,
            ConversationSentence.OnConditionDelegate condition = null, ConversationSentence.OnConsequenceDelegate consequence = null, int priority = 100)
        {
            ConversationSentence.OnConsequenceDelegate chose = () =>
            {
                _lastSpeaker = null;
                if (SotorVoiceActingCompat.LineVoiceSwapped) SotorVoiceActingCompat.RestoreLineVoice("your next choice");
                consequence?.Invoke();
            };

            string body = text.StartsWith("{", StringComparison.Ordinal) ? text : SotorText.Get(text);
            var line = s.AddPlayerLine(G + "_" + id, input, output, body, condition, chose, priority);
            if (line != null) line.IsListener = a => Is(a, _lastSpeaker ?? Opened as Agent);
        }

        private static void Ask(CampaignGameStarter s, string id, string input, string output, string text, Func<bool> only = null, int priority = 100)
        {
            if (!Keys.TryGetValue(input, out var list)) Keys[input] = list = new List<(string, Func<bool>)>();
            list.Add((id, only));
            Opt(s, id, input, output, text, () => !_asked.Contains(id) && (only == null || only()), () => _asked.Add(id), priority);
        }

        private static void Land(CampaignGameStarter s, string id, string input, string hub, string text, Func<Agent> speaker,
            ConversationSentence.OnConditionDelegate ready = null, ConversationSentence.OnConsequenceDelegate consequence = null, Func<Agent> to = null)
        {
            string at = hub;
            for (int i = 0; ; i++)
            {
                string target = at;
                Say(s, id + "_to" + i, input, target, text, speaker, () => (ready == null || ready()) && Landing(hub) == target, consequence, P, to);
                if (!Parent.TryGetValue(at, out var up)) break;
                at = up;
            }
        }

        private static bool SetLine(string id)
        {
            MBTextManager.SetTextVariable("SOTOR_CLB_LINE", SotorText.GetObject(id));
            return true;
        }

        private static readonly string[] Hungry = { "sotor_caliban_beg_1", "sotor_caliban_flip", "sotor_caliban_unfed", "sotor_caliban_cage", "sotor_caliban_threat_1" };

        private const string Lessons = G + "_lessons", Spells = G + "_spells", Like = G + "_like", AboutL = G + "_about",
            Lucid = G + "_lucid", Fade = G + "_fade", Who = G + "_who", Qs = G + "_qs";
        private const int SpellRows = 8;
        private const float ClarityChance = 0.1f;
        private static string _lore;

        public static void Add(CampaignGameStarter s)
        {
            Parent.Clear();
            Keys.Clear();
            Parent[AboutL] = Hub;
            Parent[Terms] = AboutL;

            Parent[Qs] = Hub;
            Parent[Books] = Qs;
            Parent[Place] = Qs;
            Parent[Like] = Terms;
            Parent[Lucid] = Books;
            Parent[Who] = Qs;

            AddLesson(s);
            AddThreeWays(s);
            AddOpeners(s);
            AddHub(s);
            SotorLog.Info("Caliban: his talks are in (the openers, his questions, the lesson menu, the three ways at the cage).");
        }

        private static bool SetLoreRow(int i)
        {
            if (i < 0 || i >= SotorCaliban.Lores.Length || SotorCaliban.PicksOwed <= 0) return false;
            string lore = SotorCaliban.Lores[i];
            if (SotorCaliban.TeachableIn(lore).Count == 0) return false;
            MBTextManager.SetTextVariable("SOTOR_CLB_LORE_" + i, new TextObject("{=!}" + SotorLores.TitleFor(lore)), false);
            return true;
        }

        private static void PickLore(int i)
        {
            _lore = SotorCaliban.Lores[i];

            if (!SotorCaliban.OwnsLore(_lore)) SotorCaliban.Teach(new SotorCaliban.Lesson { Id = _lore, IsLore = true, LoreId = _lore });
        }

        private static bool SetSpellRow(int j)
        {
            if (_lore == null || SotorCaliban.PicksOwed <= 0 || !SotorCaliban.OwnsLore(_lore)) return false;
            var spells = SotorCaliban.TeachableIn(_lore);
            if (j < 0 || j >= spells.Count || spells[j].IsLore) return false;
            MBTextManager.SetTextVariable("SOTOR_CLB_SPELL_" + j, new TextObject("{=!}" + SotorCaliban.SpellName(spells[j].Id)), false);
            return true;
        }

        private static void PickSpell(int j)
        {
            var spells = _lore == null ? null : SotorCaliban.TeachableIn(_lore);
            if (spells == null || j < 0 || j >= spells.Count) return;
            SotorCaliban.Teach(spells[j]);
        }

        private static bool MoreOwed => SotorCaliban.PicksOwed > 0 && !SotorCaliban.NothingLeft;
        private static bool AWoman => SotorCaliban.LastKind >= SotorCaliban.KindLady;

        private static bool LessonLine()
        {
            if (SotorCaliban.PendingLine == null) return false;
            SetLine(SotorCaliban.PendingLine);
            SotorCaliban.WhisperNow();
            return true;
        }

        private static void LessonSaid() => SotorCaliban.PendingLine = null;

        private static void LessonAnswer(CampaignGameStarter s, string id, string input, ConversationSentence.OnConditionDelegate ready)
        {
            Say(s, id + "_another", input, G + "_another", LineVar, C, () => ready() && LessonLine() && MoreOwed && AWoman, LessonSaid, P + 3);
            Say(s, id + "_menu", input, Lessons, LineVar, C, () => ready() && LessonLine() && MoreOwed && !AWoman, LessonSaid, P + 2);
            Say(s, id + "_done", input, G + "_done", LineVar, C, () => ready() && LessonLine() && SotorCaliban.NothingLeft, LessonSaid, P + 1);
            Say(s, id + "_hub", input, Hub, LineVar, C, () => ready() && LessonLine(), LessonSaid, P);
        }

        private static void AddLesson(CampaignGameStarter s)
        {

            for (int i = 0; i < SotorCaliban.Lores.Length; i++)
            {
                int row = i;
                Opt(s, "les_lore_" + row, Lessons, G + "_lore_a", "{SOTOR_CLB_LORE_" + row + "}", () => SetLoreRow(row), () => PickLore(row), 103 - row);
            }

            Opt(s, "les_back", Lessons, G + "_les_back_npc", "sotor_caliban_p_back", null, null, 90);
            Say(s, "les_back_npc", G + "_les_back_npc", Fade, "sotor_caliban_fade_warn", C, SotorCaliban.SetLordName);
            Opt(s, "fade_choose", Fade, G + "_fade_choose_a", "sotor_caliban_p_fade_choose", null, null, 101);
            Say(s, "fade_choose_a", G + "_fade_choose_a", Lessons, "sotor_caliban_fade_choose", C);
            Opt(s, "fade_let", Fade, G + "_fade_let_a", "sotor_caliban_p_fade_let", null, null, 100);
            Say(s, "fade_let_a", G + "_fade_let_a", Hub, "sotor_caliban_fade_gone", C, SotorCaliban.SetLordName,
                () => SotorCaliban.LessonsFade("\"Let him fade.\""));

            Say(s, "lore_first", G + "_lore_a", G + "_lore_line", "sotor_caliban_offer_lore", C, () => SotorCaliban.PendingLore && SotorCaliban.PendingLine != null, null, P + 1);
            LessonAnswer(s, "lore_line", G + "_lore_line", () => true);
            Say(s, "which_page", G + "_lore_a", Spells, "sotor_caliban_which_page", C,
                () =>
                {
                    MBTextManager.SetTextVariable("LORE", new TextObject("{=!}" + SotorLores.TitleFor(_lore ?? SotorLores.DarkMagic)), false);
                    return true;
                });

            for (int j = 0; j < SpellRows; j++)
            {
                int row = j;
                Opt(s, "les_spell_" + row, Spells, G + "_spell_a", "{SOTOR_CLB_SPELL_" + row + "}", () => SetSpellRow(row), () => PickSpell(row), 110 - row);
            }
            Opt(s, "spells_back", Spells, G + "_spells_back_npc", "sotor_caliban_p_back", null, null, 90);
            Say(s, "spells_back_npc", G + "_spells_back_npc", Lessons, "sotor_caliban_back", C);
            LessonAnswer(s, "spell_line", G + "_spell_a", () => true);

            Say(s, "spell_none", G + "_spell_a", Lessons, "sotor_caliban_back", C, () => SotorCaliban.PendingLine == null, null, P - 1);

            Say(s, "another", G + "_another", Lessons, "sotor_caliban_offer_second", C);
            Say(s, "done", G + "_done", Hub, "sotor_caliban_all_known", C);
        }

        private static bool ServantAtCage()
        {
            Agent c = C(), sv = S();
            return c != null && sv != null && c.Position.Distance(sv.Position) <= 9f;
        }

        private static ConversationSentence.OnConditionDelegate TwDue(string scene) =>
            () => !SotorServantInterlude.Over && (CalibanTalk() || ServantTalk()) && SotorCaliban.ThreeWayToday == scene && ServantAtCage()
                  && Begin() && Join(C) && Join(S);

        private static ConversationSentence.OnConsequenceDelegate TwPlayed(string scene) => () => SotorCaliban.ThreeWayPlayed(scene);

        private static void AddThreeWays(CampaignGameStarter s)
        {
            Run(s, "tw_reading", "start", TwEnd, TwDue("reading"), TwPlayed("reading"), P + 40,
                (S, C, "sotor_caliban_tw_reading_1"), (C, S, "sotor_caliban_tw_reading_2"), (S, You, "sotor_caliban_tw_reading_3"));
            Run(s, "tw_rat", "start", TwEnd, TwDue("rat"), TwPlayed("rat"), P + 40,
                (S, C, "sotor_caliban_tw_rat_1"), (C, S, "sotor_caliban_tw_rat_2"));
            Run(s, "tw_measure", "start", TwEnd, TwDue("measure"), TwPlayed("measure"), P + 40,
                (S, C, "sotor_caliban_tw_measure_1"), (C, S, "sotor_caliban_tw_measure_2"), (S, You, "sotor_caliban_tw_measure_3"));

            Run(s, "tw_notes", "start", TwEnd, TwDue("notes"), TwPlayed("notes"), P + 40,
                (S, C, "sotor_caliban_tw_notes_1"), (C, S, "sotor_caliban_tw_notes_2"), (S, You, "sotor_caliban_tw_notes_3"));

            Run(s, "tw_moan", "start", TwMoan, TwDue("moan"), TwPlayed("moan"), P + 40,
                (S, C, "sotor_caliban_tw_moan_1"), (C, S, "sotor_caliban_tw_moan_2"), (S, C, "sotor_caliban_tw_moan_3"));
            Opt(s, "tw_p_friends", TwMoan, G + "_tw_friends", "sotor_caliban_tw_p_friends", null, null, 101);
            Opt(s, "tw_moan_leave", TwMoan, Close, "sotor_caliban_tw_p_leave", null, null, 99);
            Run(s, "tw_friends", G + "_tw_friends", TwEnd, null, null, P,
                (S, You, "sotor_caliban_tw_moan_4"), (C, You, "sotor_caliban_tw_moan_5"));

            Opt(s, "tw_p_lesson", TwEnd, Open, "sotor_caliban_tw_p_lesson", null, () => _asked.Clear(), 101);
            Opt(s, "tw_p_leave", TwEnd, Close, "sotor_caliban_tw_p_leave", null, null, 99);
        }

        private static void Opener(CampaignGameStarter s, string id, string text, Func<bool> when, ConversationSentence.OnConsequenceDelegate said,
            int priority, Func<bool> ready = null, string output = Hub)
        {
            Say(s, id, "start", output, text, C, () => CalibanTalk() && when() && Begin() && (ready == null || ready()), said, priority);
            Say(s, id + "_o", Open, output, text, C, () => when() && (ready == null || ready()), said, priority);
        }

        private static void AddOpeners(CampaignGameStarter s)
        {

            Run(s, "meet", "start", Hub, () => CalibanTalk() && Rec(SotorCaliban.KMeetSaid) == 0 && Begin(),
                () => SotorCaliban.Set(SotorCaliban.KMeetSaid, 1), P + 20,
                (C, You, "sotor_caliban_meet"), (C, You, "sotor_caliban_meet_2"));
            Run(s, "meet_o", Open, Hub, () => Rec(SotorCaliban.KMeetSaid) == 0,
                () => SotorCaliban.Set(SotorCaliban.KMeetSaid, 1), P + 20,
                (C, You, "sotor_caliban_meet"), (C, You, "sotor_caliban_meet_2"));
            Opener(s, "risen", "sotor_caliban_risen", () => Risen && Rec(SotorCaliban.KRisenSaid) == 0,
                () => SotorCaliban.Set(SotorCaliban.KRisenSaid, 1), P + 19);
            Opener(s, "gm_after", "sotor_caliban_gm_after", () => AfterGravemoot && Rec(SotorCaliban.KGmSaid) == 0,
                () => SotorCaliban.Set(SotorCaliban.KGmSaid, 1), P + 18);

            Opener(s, "srv_bones", "sotor_caliban_srv_bones", () => ServantFormDue && SotorServantInterlude.ServantMortal, ServantFormSaid, P + 17);
            Opener(s, "srv_wraith", "sotor_caliban_srv_wraith",
                () => ServantFormDue && SotorServantInterlude.Ending == SotorServantInterlude.EndAltar, ServantFormSaid, P + 17);
            Opener(s, "srv_lich", "sotor_caliban_srv_lich",
                () => ServantFormDue && SotorServantInterlude.Ending == SotorServantInterlude.EndRisen, ServantFormSaid, P + 17);

            Opener(s, "offer_maid", "sotor_caliban_offer_maid", () => SotorCaliban.LessonOwed && SotorCaliban.LastKind == SotorCaliban.KindMaid,
                null, P + 17, null, Lessons);
            Opener(s, "offer_lady", "sotor_caliban_offer_lady", () => SotorCaliban.LessonOwed && SotorCaliban.LastKind == SotorCaliban.KindLady
                && SotorCaliban.LastWasMother, null, P + 17, null, Lessons);
            Opener(s, "offer_lady_b", "sotor_caliban_offer_lady_b", () => SotorCaliban.LessonOwed && SotorCaliban.LastKind == SotorCaliban.KindLady
                && !SotorCaliban.LastWasMother, null, P + 17, null, Lessons);
            Opener(s, "offer", "sotor_caliban_offer", () => SotorCaliban.LessonOwed && SotorCaliban.LastKind == SotorCaliban.KindLord,
                null, P + 17, SotorCaliban.SetLordName, Lessons);
            Opener(s, "all_known", "sotor_caliban_all_known", () => SotorCaliban.NothingLeft, null, P + 16);

            Opener(s, "clarity", "sotor_caliban_clarity", () => Rec(SotorCaliban.KClarity) == 0 && MBRandom.RandomFloat < ClarityChance,
                () => SotorCaliban.Set(SotorCaliban.KClarity, 1), P + 11);

            Opener(s, "hungry", LineVar, () => true, HungrySaid, P + 10, () => SetLine(HungryLine()));
        }

        private static int HungryIndex()
        {
            int i = Math.Abs(Rec(SotorCaliban.KRot)) % Hungry.Length;
            if (Hungry[i] == "sotor_caliban_unfed" && !SotorCaliban.Told) i = (i + 1) % Hungry.Length;
            return i;
        }

        private static string HungryLine() => Hungry[HungryIndex()];

        private static void HungrySaid()
        {
            int i = HungryIndex();
            if (Hungry[i] == "sotor_caliban_beg_1") SotorCaliban.MarkBooksSaid("his hungry beg_1");
            SotorCaliban.Set(SotorCaliban.KRot, i + 1);
        }

        private static void AddHub(CampaignGameStarter s)
        {

            Opt(s, "p_about", Hub, G + "_about_a", "sotor_caliban_p_about", () => SotorCaliban.Told, () => _asked.Clear(), 105);
            Say(s, "about_a", G + "_about_a", AboutL, "sotor_caliban_about_lessons", C, null, SotorCaliban.MarkMagicSaid);

            Opt(s, "p_feed", Hub, Close, "{SOTOR_CLB_FEED_OPT}", SotorCaliban.CanFeedInTalk, () =>
            {
                var cm = Campaign.Current?.ConversationManager;
                if (cm != null) cm.ConversationEndOneShot += SotorCaliban.ChooseLord;
            }, 106);
            Opt(s, "p_terms", AboutL, G + "_terms_a", "sotor_caliban_p_terms", () => !SotorCaliban.NothingLeft, () => _asked.Clear(), 102);
            Say(s, "terms_a", G + "_terms_a", Terms, "sotor_caliban_terms", C, null, SotorCaliban.MarkAsked);
            Opt(s, "about_back", AboutL, G + "_about_back_npc", "sotor_caliban_p_back", null, null, 90);
            Say(s, "about_back_npc", G + "_about_back_npc", Hub, "sotor_caliban_back", C);

            Opt(s, "p_qs", Hub, G + "_qs_a", "sotor_caliban_p_questions", null, null, 104);
            Say(s, "qs_a", G + "_qs_a", Qs, "sotor_caliban_a_questions", C);
            Opt(s, "qs_back", Qs, Qs + "_back_npc", "sotor_caliban_p_back", null, null, 90);
            Land(s, "qs_back_npc", Qs + "_back_npc", Hub, "sotor_caliban_back", C);

            Opt(s, "p_who", Qs, G + "_who_a", "sotor_caliban_p_who", null, () => _asked.Clear(), 104);
            Say(s, "who_a", G + "_who_a", Who, "sotor_caliban_who", C);
            Ask(s, "q_caught", Who, G + "_caught_a", "sotor_caliban_p_caught", null, 101);
            Say(s, "caught_a", G + "_caught_a", G + "_caught_b", "sotor_caliban_library_2", C);
            Land(s, "caught_b", G + "_caught_b", Who, "sotor_caliban_caught", C);
            Opt(s, "who_back", Who, Who + "_back_npc", "sotor_caliban_p_back", null, null, 90);
            Land(s, "who_back_npc", Who + "_back_npc", Qs, "sotor_caliban_back", C);

            Opt(s, "p_books", Qs, G + "_books_a", "sotor_caliban_p_books", () => SotorCaliban.BooksSaid, () => _asked.Clear(), 103);
            Say(s, "books_a", G + "_books_a", Books, "sotor_caliban_library_1", C);
            Opt(s, "p_place", Qs, G + "_place_a", "sotor_caliban_p_place", null, () => _asked.Clear(), 102);
            Say(s, "place_a", G + "_place_a", Place, "sotor_caliban_place", C);
            Opt(s, "p_bye", Hub, G + "_bye_a", "sotor_caliban_p_bye", null, null, 99);
            Say(s, "bye_a", G + "_bye_a", Close, "sotor_caliban_bye", C);

            Ask(s, "q_soldier", Terms, G + "_soldier_a", "sotor_caliban_p_soldier", null, 103);
            Land(s, "soldier_a", G + "_soldier_a", Terms, "sotor_caliban_no_common_1", C);
            Ask(s, "q_undead", Terms, G + "_undead_a", "sotor_caliban_p_undead", null, 102);
            Land(s, "undead_a", G + "_undead_a", Terms, "sotor_caliban_no_undead", C);
            Ask(s, "q_like", Terms, G + "_like_a", "sotor_caliban_p_like", null, 101);
            Say(s, "like_a", G + "_like_a", Like, "sotor_caliban_like_1", C);
            Opt(s, "terms_back", Terms, Terms + "_back_npc", "sotor_caliban_p_back", null, null, 90);
            Land(s, "terms_back_npc", Terms + "_back_npc", AboutL, "sotor_caliban_back", C);

            Ask(s, "q_why_ladies", Like, G + "_why_ladies_a", "sotor_caliban_p_why_ladies", null, 103);
            Land(s, "why_ladies_a", G + "_why_ladies_a", Like, "sotor_caliban_like_2", C);
            Ask(s, "q_why_maidens", Like, G + "_why_maidens_a", "sotor_caliban_p_why_maidens", null, 102);
            Land(s, "why_maidens_a", G + "_why_maidens_a", Like, "sotor_caliban_like_3", C);
            Opt(s, "like_back", Like, Like + "_back_npc", "sotor_caliban_p_back", null, null, 90);
            Land(s, "like_back_npc", Like + "_back_npc", Terms, "sotor_caliban_back", C);

            Ask(s, "q_knights", Books, G + "_knights_a", "sotor_caliban_p_knights", null, 103);

            Say(s, "knights_named", G + "_knights_a", Lucid, "sotor_caliban_knights_named", C,
                () => AfterGravemoot && !SotorCaliban.LucidSaid
                      && SotorVoiceActingCompat.VoiceForThisLine(SotorMentorHeroes.CalibanId, SotorVoiceActingCompat.CalibanLucidVoice),
                SotorCaliban.MarkLucidSaid);

            Opt(s, "lucid_what", Lucid, G + "_lucid_what_a", "sotor_caliban_p_knights_what", null, null, 101);
            Land(s, "lucid_what_a", G + "_lucid_what_a", Books, "sotor_caliban_knights_what", C);
            Opt(s, "lucid_back", Lucid, G + "_lucid_back_npc", "sotor_caliban_p_back", null, null, 90);
            Land(s, "lucid_back_npc", G + "_lucid_back_npc", Books, "sotor_caliban_back", C);
            Land(s, "knights", G + "_knights_a", Books, "sotor_caliban_knights", C, () => !AfterGravemoot);

            Land(s, "knights_refuse", G + "_knights_a", Books, "sotor_caliban_knights_refuse", C, () => AfterGravemoot && SotorCaliban.LucidSaid);

            Ask(s, "q_elf", Books, G + "_elf_a", "sotor_caliban_p_elf", () => SotorCaliban.MagicSaid, 102);
            Land(s, "elf_a", G + "_elf_a", Books, "sotor_caliban_elf", C);

            Opt(s, "books_back", Books, Books + "_back_npc", "sotor_caliban_p_back", null, null, 90);
            Land(s, "books_back_npc", Books + "_back_npc", Qs, "sotor_caliban_back", C);

            Ask(s, "q_mort", Place, G + "_mort_a", "sotor_caliban_p_mort", null, 103);
            Land(s, "mort_a", G + "_mort_a", Place, "sotor_caliban_mort", C);
            Ask(s, "q_doors", Place, G + "_doors_a", "sotor_caliban_p_doors", null, 102);
            Land(s, "doors_open", G + "_doors_a", Place, "sotor_caliban_doors_open", C, () => DoorsOpen);
            Land(s, "doors_shut", G + "_doors_a", Place, "sotor_caliban_doors", C, () => !DoorsOpen);

            Opt(s, "place_back", Place, Place + "_back_npc", "sotor_caliban_p_back", null, null, 90);
            Land(s, "place_back_npc", Place + "_back_npc", Qs, "sotor_caliban_back", C);
        }
    }
}
