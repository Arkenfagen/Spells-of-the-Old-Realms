using System;
using System.Collections.Generic;
using System.Linq;
using SOTOR.AbilitySystem.Missions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Conversation;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;
using Talk = SOTOR.AbilitySystem.Missions.SotorServantTrial.Talk;
using Step = SOTOR.AbilitySystem.Missions.SotorServantTrialCourt.Step;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorServantTrialDialogs
    {
        private const string G = "sotor_trial";

        private const int P = 1100;
        private const string Close = "close_window";
        private const string LineVar = "{SOTOR_TRIAL_LINE}";

        private const string Next = G + "_next", Opts = G + "_opts", Press = G + "_press", PressO = G + "_press_o", Throw = G + "_throw",
            Verdict = G + "_verdict", Point = G + "_point", Open1 = G + "_open1", Open1b = G + "_open1b", Open1c = G + "_open1c",
            Open2 = G + "_open2", Wake1 = G + "_wake1", Wake2 = G + "_wake2", Acq2 = G + "_acq2", Gui2 = G + "_gui2", Gui3 = G + "_gui3",
            Gui4 = G + "_gui4", T3b = G + "_t3b", T3c = G + "_t3c", H3b = G + "_h3b", H3c = G + "_h3c", Last = G + "_last",
            LastA = G + "_last_a", LastB = G + "_last_b", Bind1 = G + "_bind1", Bind2 = G + "_bind2",
            Counsel = G + "_counsel", T1g = G + "_t1g", T1s = G + "_t1s", T2For = G + "_t2for", PressM = G + "_press_m", H3d = G + "_h3d",
            Wrong = G + "_wrong", Read = G + "_read", ReadFor = G + "_read_for", Ready = G + "_ready", ReadyOpts = G + "_ready_opts",
            Go = G + "_go";

        private static readonly Func<Agent> S = () => SotorServantSanctum.ServantAgent;
        private static readonly Func<Agent> M = () => SotorServantSanctum.LichAgent;
        private static readonly Func<Agent> O = () => SotorServantTrialCourt.FlameAgent;

        private static readonly Func<Agent> C = () => SotorCalibanSanctum.Current?.InCourt == true ? SotorCalibanSanctum.CalibanAgent : null;

        private static readonly Func<Agent> CHere = () => SotorCalibanSanctum.CalibanAgent;
        private static readonly Func<Agent> A = () => SotorServantTrialCourt.AuntAgent;

        private static readonly Func<Agent> Witness = () => T == 2 ? A() : T == 3 ? C() : S();

        private static readonly Func<Agent> Presser = () => T == 2 ? M() : Witness();

        private static int T => SotorServantTrial.Testimony;
        private static int St => SotorServantTrial.Statement;

        private static IAgent Opened => Campaign.Current?.ConversationManager?.ConversationAgents?.FirstOrDefault();

        private static bool Is(IAgent a, Agent who) => who != null && (object)a == who;

        private static bool IsPlayer(IAgent a) => a?.Character != null && a.Character == CharacterObject.PlayerCharacter;

        private static Agent _lastSpeaker;

        private static bool Begin()
        {
            _lastSpeaker = null;
            try
            {
                if (CharacterObject.PlayerCharacter != null) Helpers.StringHelpers.SetCharacterProperties("PLAYER", CharacterObject.PlayerCharacter);
            }
            catch { }
            var cm = Campaign.Current?.ConversationManager;
            Agent main = Agent.Main;
            if (cm == null || main == null) return true;
            foreach (Agent a in new[] { M(), S(), O(), C() ?? CHere(), A() })
            {
                if (a == null || !a.IsActive() || a.Position.Distance(main.Position) > 15f) continue;
                try
                {
                    if (!cm.ConversationAgents.Any(c => (object)c == a)) cm.AddConversationAgents(new IAgent[] { a }, true);
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Servant trial: an agent could not join the talk ({ex.GetType().Name}): {ex.Message}");
                }
            }
            return true;
        }

        private static ConversationSentence.OnConditionDelegate Due(Talk talk) =>
            () => SotorServantTrialCourt.Current != null && SotorServantTrial.Next == talk && Begin();

        private static bool ResultDue(bool right, int t, Func<bool> more = null) =>
            SotorServantTrialCourt.Current != null && SotorServantTrial.Next == Talk.Result && SotorServantTrial.Right == right
            && (t == 0 || T == t) && (more == null || more()) && Begin();

        private static bool OwedDue()
        {
            Agent servant = SotorServantSanctum.ServantAgent;

            return SotorServantTrialCourt.Current != null && (SotorServantTrial.Next == Talk.None || SotorServantTrial.Next == Talk.Owed)
                   && SotorServantTrial.DuelOwed && servant != null && (object)Opened == servant && !SotorMythicBaseMission.PreviewNow && Begin();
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
                consequence?.Invoke();
            };
            var line = s.AddPlayerLine(G + "_" + id, input, output, SotorText.Get(text), condition, chose, priority);
            if (line != null) line.IsListener = a => Is(a, _lastSpeaker ?? Opened as Agent);
        }

        private static void Act(Step step)
        {
            SotorServantTrial.Next = Talk.None;
            SotorServantTrialCourt.Ask(step);
        }

        private static bool Banner(string id)
        {
            SotorCourtBannerView.Show(SotorText.Rendered(id));
            return true;
        }

        private static bool Gavel()
        {
            SotorServantTrialCourt.Gavel();
            return true;
        }

        private static void StartRead(int testimony)
        {
            SotorServantTrial.Testimony = testimony;
            SotorServantTrial.Statement = 1;
            SotorServantTrial.Ended = false;
            SotorLog.Info($"Servant trial: testimony {testimony} in full ({SotorServantTrial.StatementCount(testimony)} statements), then the cross examination.");
        }

        private static void StartCross(int testimony)
        {
            SotorServantTrial.Testimony = testimony;
            SotorServantTrial.Statement = 1;
            SotorServantTrial.Ended = false;
            SotorServantTrial.Next = Talk.Cross;
            SotorLog.Info($"Servant trial: testimony {testimony}, the cross examination ({SotorServantTrial.StatementCount(testimony)} statements).");
        }

        private static int Key => T * 10 + St;

        private static bool SetStatement()
        {
            MBTextManager.SetTextVariable("SOTOR_TRIAL_LINE", SotorText.GetObject($"sotor_servant_court_t{T}_{St}"));
            return true;
        }

        private static bool SetPress()
        {
            string id = T == 2 ? "sotor_servant_court_t2_hold" : $"sotor_servant_court_t{T}_hold_{St}";
            MBTextManager.SetTextVariable("SOTOR_TRIAL_LINE", SotorText.GetObject(id));
            return true;
        }

        private static void Hold()
        {
            SotorServantTrial.Pressed.Add(Key);
            SotorCourtBannerView.Show(SotorText.Rendered("sotor_servant_court_p_hold"), SotorCourtBannerView.HoldSound);
        }

        private static void ObjectIt()
        {
            Banner("sotor_servant_court_p_object");
            SotorLog.Info($"Servant trial: \"Objection!\" to testimony {T} statement {St}; the court record.");
            Act(Step.Record);
        }

        private static void Pass()
        {
            if (St < SotorServantTrial.StatementCount(T)) SotorServantTrial.Statement = St + 1;
            else
            {
                SotorServantTrial.Ended = true;
                SotorLog.Info($"Servant trial: testimony {T} passed without a point.");
            }
        }

        private static void ThrowIt()
        {
            SotorServantTrial.Ended = true;
            SotorLog.Info($"Servant trial: testimony {T} thrown (\"My client is obviously guilty.\").");
        }

        private static void AddPoint()
        {
            SotorServantTrial.Points++;
            SotorServantTrial.Ended = true;
            SotorLog.Info($"Servant trial: a point to the defense ({SotorServantTrial.Points}).");
        }

        private static void Decide()
        {

            SotorCourtMusic.Stop("the verdict");

            SotorServantTrialCourt.DismissAunt();
            if (SotorServantTrial.Points >= SotorServantTrial.PointsToAcquit)
            {
                SotorServantTrial.Verdict = 1;
                SotorLog.Info($"Servant trial: NOT GUILTY ({SotorServantTrial.Points} point(s)).");
            }
            else SotorServantTrial.OnGuilty();
        }

        private static void AltarSaid()
        {
            SotorServantTrial.Next = Talk.None;
            SotorServantTrialCourt.WraithToBroom();
        }

        private static bool MortAfterPress => (T == 1 && St == 4) || (T == 3 && St == 2) || (T == 4 && (St == 1 || St == 2));

        private static bool CalibanThirdPress => T == 3 && St == 3;

        private static bool SetLine(string id)
        {
            MBTextManager.SetTextVariable("SOTOR_TRIAL_LINE", SotorText.GetObject(id));
            return true;
        }

        public static void Add(CampaignGameStarter s)
        {

            var readyDue = Due(Talk.Ready);
            Say(s, "ready", "start", Close, "sotor_servant_flame_ready", S,
                () => (object)Opened == SotorServantSanctum.ServantAgent && readyDue(), () => Act(Step.ToWake));
            Run(s, "wake_a", "start", Wake1, Due(Talk.Wake), null, P,
                (O, S, "sotor_servant_flame_wake"), (S, O, "sotor_servant_flame_wake_s"), (O, S, "sotor_servant_flame_wake_o2"),
                (S, O, "sotor_servant_flame_wake_s2"));
            Say(s, "wake_name", Wake1, Wake2, "sotor_servant_flame_name", O, null, SotorServantFlame.Reveal, P, S);

            Run(s, "wake_b", Wake2, G + "_lex", null, null, P,
                (M, O, "sotor_servant_flame_name_m"), (O, M, "sotor_servant_flame_demand"), (M, O, "sotor_servant_flame_granted"),
                (S, M, "sotor_servant_flame_cant"), (M, S, "sotor_servant_flame_lex"));
            Say(s, "wake_order", G + "_lex", G + "_lex2", "sotor_servant_flame_order", CHere, () => CHere() != null, null, P + 1, M);
            Say(s, "wake_order_none", G + "_lex", G + "_wake_c_1", "sotor_servant_flame_correct", M, () => CHere() == null);
            Run(s, "wake_c", G + "_lex2", Counsel, null, null, P,
                (M, CHere, "sotor_servant_flame_correct"), (M, S, "sotor_servant_flame_burden"), (S, M, "sotor_servant_flame_prove"),
                (O, M, "sotor_servant_flame_counsel"), (M, O, "sotor_servant_flame_appoint"));

            Opt(s, "counsel_yes", Counsel, G + "_counsel_yes_a", "sotor_servant_flame_p_counsel_yes", null, null, 101);
            Say(s, "counsel_yes_a", G + "_counsel_yes_a", G + "_happening", "sotor_servant_flame_begin", M);
            Say(s, "happening", G + "_happening", Close, "sotor_servant_flame_happening", S, null, () => Act(Step.ToCourt), P, M);
            Opt(s, "counsel_no", Counsel, G + "_counsel_no_a", "sotor_servant_flame_p_counsel_no", () => !SotorServantTrial.CounselRefused,
                () => SotorServantTrial.CounselRefused = true, 100);
            Say(s, "counsel_no_a", G + "_counsel_no_a", Counsel, "sotor_servant_flame_required", M);

            Say(s, "open", "start", Open1, "sotor_servant_court_open", M, () => Due(Talk.Open)() && Gavel());

            Say(s, "open_o", Open1, Open1b, "sotor_servant_court_open_o", O, null, null, P, M);

            Run(s, "counsel_c", Open1b, Open1c, () => C() != null && !SotorServantTrial.MotherSaid, () => SotorServantTrial.MotherSaid = true, P + 1,
                (M, O, "sotor_servant_court_counsel_c"), (C, O, "sotor_caliban_court_mother"), (O, C, "sotor_servant_court_never_seen"));
            Say(s, "fine_c", Open1c, Open2, "sotor_servant_court_fine", O, null, null, P, M);
            Say(s, "fine", Open1b, Open2, "sotor_servant_court_fine", O, null, null, P, M);
            Run(s, "t1_open", Open2, T1g, null, null, P,
                (O, null, "sotor_servant_court_reward"), (M, O, "sotor_servant_court_open_m"), (S, M, "sotor_servant_court_charges"));

            Say(s, "t1_intro", T1g, G + "_explain", "sotor_servant_court_t1_intro", M, Gavel, null, P, S);
            Say(s, "explain", G + "_explain", Read, "sotor_servant_court_explain", M, null, () => StartRead(1));

            Say(s, "read", Read, Read, LineVar, Witness, () => T != 2 && St < SotorServantTrial.StatementCount(T) && SetStatement(),
                () => SotorServantTrial.Statement = St + 1, P + 1, M);
            Say(s, "read_last", Read, Ready, LineVar, Witness, () => T != 2 && St >= SotorServantTrial.StatementCount(T) && SetStatement(),
                null, P, M);
            Say(s, "read_t2", Read, ReadFor, LineVar, A, () => T == 2 && SetStatement(), null, P + 2, M);
            Say(s, "read_t2_for", ReadFor, Read, LineVar, S, () => St < SotorServantTrial.StatementCount(T) && SetLine($"sotor_servant_court_t2_for_{St}"),
                () => SotorServantTrial.Statement = St + 1, P + 1, M);
            Say(s, "read_t2_last", ReadFor, Ready, LineVar, S, () => St >= SotorServantTrial.StatementCount(T) && SetLine($"sotor_servant_court_t2_for_{St}"), null, P, M);
            Say(s, "ready_q", Ready, ReadyOpts, "sotor_servant_court_ready_q", M);
            Opt(s, "p_ready", ReadyOpts, Go, "sotor_servant_court_p_ready", null, null, 101);
            Opt(s, "p_again", ReadyOpts, G + "_again", "sotor_servant_court_p_again", null, () => SotorServantTrial.Statement = 1, 100);
            Say(s, "again", G + "_again", Read, "sotor_servant_court_repeat", M, Gavel, null, P, Witness);
            Say(s, "go_first", Go, Next, "sotor_servant_court_cross_explain", M, () => !SotorServantTrial.CrossExplained && Gavel(),
                () => { SotorServantTrial.CrossExplained = true; StartCross(T); }, P + 1);
            Say(s, "go", Go, Next, "sotor_servant_court_cross_go", M, () => SotorServantTrial.CrossExplained && Gavel(), () => StartCross(T));

            Say(s, "cross_start", "start", Opts, LineVar, Witness,
                () => SotorServantTrialCourt.Current != null && SotorServantTrial.Next == Talk.Cross && !SotorServantTrial.Ended && T != 2 && Begin() && SetStatement());
            Say(s, "cross_next", Next, Opts, LineVar, Witness, () => !SotorServantTrial.Ended && T != 2 && SetStatement(), null, P + 5);
            Say(s, "cross_start_t2", "start", T2For, LineVar, Witness,
                () => SotorServantTrialCourt.Current != null && SotorServantTrial.Next == Talk.Cross && !SotorServantTrial.Ended && T == 2 && Begin() && SetStatement());
            Say(s, "cross_next_t2", Next, T2For, LineVar, Witness, () => !SotorServantTrial.Ended && T == 2 && SetStatement(), null, P + 5);
            Say(s, "t2_for", T2For, Opts, LineVar, S, () => SetLine($"sotor_servant_court_t2_for_{St}"));
            Opt(s, "hold", Opts, Press, "sotor_servant_court_p_hold", () => !SotorServantTrial.Pressed.Contains(Key), Hold, 103);
            Opt(s, "object", Opts, Close, "sotor_servant_court_p_object", null, ObjectIt, 102);
            Opt(s, "pass", Opts, Next, "sotor_servant_court_p_pass", null, Pass, 101);
            Opt(s, "throw", Opts, Throw, "sotor_servant_court_p_throw", null, ThrowIt, 100);

            Say(s, "press", Press, Opts, LineVar, Presser, () => !(T == 1 && St == 3) && !MortAfterPress && !CalibanThirdPress && SetPress());
            Say(s, "press_t13", Press, PressO, LineVar, Presser, () => T == 1 && St == 3 && SetPress(), null, P + 1);

            Say(s, "press_o", PressO, G + "_press_om", "sotor_servant_court_t1_o", O, null, null, P, S);
            Say(s, "press_om", G + "_press_om", Opts, "sotor_servant_court_t1_o_m", M, null, null, P, O);
            Say(s, "press_m", Press, PressM, LineVar, Presser, () => MortAfterPress && SetPress(), null, P + 1);
            Say(s, "press_m_a", PressM, Opts, LineVar, M, () => SetLine($"sotor_servant_court_t{T}_hold_{St}_m"), null, P, Witness);
            Say(s, "press_t33", Press, G + "_press_t33", "sotor_servant_court_t3_hold_3_c", C, () => CalibanThirdPress, null, P + 1);
            Say(s, "press_t33_s", G + "_press_t33", Opts, "sotor_servant_court_t3_hold_3", S, null, null, P, C);

            Say(s, "throw_o", Throw, Next, "sotor_servant_court_throw_o", O);

            Say(s, "end_t1", Next, Close, "sotor_servant_court_t2_intro", S, () => SotorServantTrial.Ended && T == 1, () => Act(Step.AuntUp), P + 4, M);

            Run(s, "t2", "start", Read, Due(Talk.AuntIn), () => StartRead(2), P,
                (O, M, "sotor_servant_court_t2_o"), (M, A, "sotor_servant_court_oath_m"), (A, M, "sotor_servant_court_t2_1"),
                (S, M, "sotor_servant_court_t2_s"));
            Say(s, "end_t2", Next, Close, "sotor_servant_court_t3_intro", M, () => SotorServantTrial.Ended && T == 2 && C() != null,
                () => { SotorServantTrialCourt.DismissAunt(); Act(Step.AuntOut); }, P + 4);

            Say(s, "end_t2_nc", Next, Read, "sotor_servant_court_t4_intro", M, () => SotorServantTrial.Ended && T == 2 && C() == null,
                () => { SotorServantTrialCourt.DismissAunt(); StartRead(4); }, P + 3, S);
            Run(s, "t3a", "start", T3b, Due(Talk.T3), null, P,
                (M, C, "sotor_servant_court_oath_m"), (C, M, "sotor_servant_court_oath_c"));
            Say(s, "t3_obj", T3b, T3c, "sotor_servant_court_obj_witness", O, () => Banner("sotor_servant_court_p_object"), null, P, M);
            Say(s, "t3c", T3c, Read, "sotor_servant_court_obj_witness_m", M, Gavel, () => StartRead(3), P, O);

            Say(s, "end_t3", Next, Close, "sotor_servant_court_t3_excused", M, () => SotorServantTrial.Ended && T == 3,
                () => Act(Step.CalibanOut), P + 4, C);
            Say(s, "t4", "start", Read, "sotor_servant_court_t4_intro", M, () => Due(Talk.T4)() && Gavel(), () => StartRead(4), P, S);

            Say(s, "end_t4", Next, Verdict, "sotor_servant_court_verdict", M, () => SotorServantTrial.Ended && T >= 4 && SotorServantTrialCourt.JuryRattles(), Decide, P + 4);

            Run(s, "hit_t1", "start", Point, () => ResultDue(true, 1), null, P,
                (S, M, "sotor_servant_court_t1_hit_s"), (O, S, "sotor_servant_court_t1_hit_o"));
            Run(s, "hit_t2", "start", Point, () => ResultDue(true, 2), null, P,
                (M, S, "sotor_servant_court_t2_hit_m"), (S, M, "sotor_servant_court_t2_hit_s"), (O, S, "sotor_servant_court_t2_hit_o"));

            Say(s, "hit_t3", "start", H3b, "sotor_servant_court_t3_break", C, () => ResultDue(true, 3));
            Say(s, "hit_t3_s", H3b, H3c, "sotor_servant_court_t3_hit_s", S, null, null, P, M);
            Say(s, "hit_t3_o", H3c, H3d, "sotor_servant_court_t3_hit_o", O, null, null, P, S);
            Say(s, "hit_t3_m", H3d, G + "_point3", "sotor_servant_court_t3_hit_m", M, Gavel, null, P, S);
            Say(s, "point3", G + "_point3", Next, "sotor_servant_court_t3_point", M, Gavel, AddPoint, P, S);
            Run(s, "hit_t4", "start", Point, () => ResultDue(true, 4), null, P,
                (O, S, "sotor_servant_court_t4_hit_o"), (M, S, "sotor_servant_court_t4_hit_m"), (S, M, "sotor_servant_court_t4_hit_s"));
            Say(s, "point", Point, Next, "sotor_servant_court_point", M, Gavel, AddPoint);

            Say(s, "wrong_o", "start", Wrong, "sotor_servant_court_wrong_o", O, () => ResultDue(false, 0));
            Say(s, "warn_1", Wrong, Next, "sotor_servant_court_warn_1", M, () => SotorServantTrial.Warnings <= 1 && Gavel());
            Say(s, "warn_2", Wrong, Next, "sotor_servant_court_warn_2", M, () => SotorServantTrial.Warnings == 2 && Gavel());
            Say(s, "warn_3", Wrong, Verdict, "sotor_servant_court_verdict", M,
                () => SotorServantTrial.Warnings > SotorServantTrial.MostWarnings && SotorServantTrialCourt.JuryRattles(), Decide, P + 1);

            var verdictDue = Due(Talk.Verdict);
            Say(s, "verdict_jump", "start", Verdict, "sotor_servant_court_verdict", M, () => verdictDue() && SotorServantTrialCourt.JuryRattles(), Decide);
            Say(s, "acquit_m", Verdict, Acq2, "sotor_servant_court_acquit_m", M,
                () => SotorServantTrial.Verdict == 1 && Banner("sotor_servant_court_banner_not_guilty") && Gavel(), null, P + 1, O);

            Say(s, "acquit_o", Acq2, G + "_acquit_m2", "sotor_servant_court_acquit_o", O, null, null, P, S);
            Say(s, "acquit_m2", G + "_acquit_m2", G + "_acquit_rw", "sotor_servant_court_acquit_m2", M, null, SotorServantTrialCourt.NameHim, P, S);
            Say(s, "acquit_rw", G + "_acquit_rw", Close, "sotor_servant_court_acquit_reward", O, null, () =>
            {
                SotorServantTrialCourt.GiveRobe();
                Act(Step.Acquit);
            });

            Run(s, "escaped", "start", Close, Due(Talk.Escaped), () => Act(Step.Duel), P,
                (S, null, "sotor_servant_chase_lost"), (S, null, "sotor_servant_court_acquit_s"), (S, null, "sotor_servant_court_acquit_s2"));

            Run(s, "acq_after", "start", Close, Due(Talk.AcquitAfter), () => Act(Step.Duel), P,
                (S, null, "sotor_servant_court_acquit_s"), (S, null, "sotor_servant_court_acquit_s2"));

            Say(s, "guilty_m", Verdict, Gui2, "sotor_servant_court_guilty_m", M,
                () => SotorServantTrial.Verdict == 2 && Banner("sotor_servant_court_banner_guilty") && Gavel(), null, P, O);
            Say(s, "guilty_obj", Gui2, Gui3, "sotor_servant_court_object", O, () => Banner("sotor_servant_court_p_object"), null, P, M);
            Run(s, "guilty", Gui3, Close, Gavel, () =>
            {
                SotorServantTrial.Next = Talk.None;
                SotorServantTrialCourt.GuiltyRecess();
            }, P,
                (M, O, "sotor_servant_court_overruled"), (O, M, "sotor_servant_court_cheekbones"), (M, O, "sotor_servant_court_frequently"),
                (O, M, "sotor_servant_court_object_all"));

            Run(s, "back", "start", LastA, () => Due(Talk.Back)() && Gavel(), null, P,
                (M, null, "sotor_servant_court_back"), (O, M, "sotor_servant_court_back_o"), (M, O, "sotor_servant_court_sentence"));

            Say(s, "sentence_again", "start", LastA, "sotor_servant_court_sentence", M, Due(Talk.Sentence), null, P, O);
            Say(s, "last", LastA, LastB, "sotor_servant_court_last", O, null, null, P, S);
            Say(s, "name", LastB, Close, "sotor_servant_court_name", M, null, () =>
            {
                SotorServantTrialCourt.NameHim();
                Act(Step.HerExecution);
            }, P, S);

            Say(s, "after", "start", Close, "sotor_servant_court_after", S, Due(Talk.After), () => Act(Step.BindChoice));

            Run(s, "all_rise", "start", Bind1, () => SotorServantTrialCourt.Current != null && SotorServantTrial.Next == Talk.AllRise && Begin()
                                                     && SotorServantTrialCourt.StandJury(), null, P,
                (M, null, "sotor_servant_court_all_rise"), (S, null, "sotor_servant_bind_2"));
            Say(s, "bind_fee", Bind1, Bind2, "sotor_servant_bind_fee", S, null, () => SotorServantCompanion.GiveGem("bind_fee"));

            Say(s, "bind_end_t", Bind2, G + "_title", "sotor_servant_bind_mort", M, () => SotorServantCompanion.TitleDue && Gavel(),
                () => Act(Step.Bound), P + 1, S);
            Say(s, "bind_end", Bind2, Close, "sotor_servant_bind_mort", M, Gavel, () => Act(Step.Bound), P, S);
            Run(s, "bind_title", G + "_title", Close, null, SotorServantCompanion.TitleSaid, P,
                (S, M, "sotor_servant_title_ask"), (M, S, "sotor_servant_title_decline"));

            Say(s, "adjourn", "start", Close, "sotor_servant_court_adjourned", M, () => Due(Talk.Adjourn)() && Gavel(), () => Act(Step.Reset));

            Say(s, "owed", "start", Close, "sotor_servant_court_owed_1", S, OwedDue, () => Act(Step.Choice), P + 1);

            Say(s, "gone", "start", G + "_gone_adj", "sotor_servant_court_owed_2", S, Due(Talk.Gone), null);
            Say(s, "gone_adj", G + "_gone_adj", Close, "sotor_servant_court_adjourned", M, () => SotorServantTrialCourt.JoinMort(),
                () => { Act(Step.Leaves); SotorServantTrialCourt.AdjournedSaid(); });

            Say(s, "altar", "start", G + "_altar_adj", "sotor_servant_m_altar", M,
                () => Due(Talk.Altar)() && SotorServantTrial.Verdict != 2 && SotorServantTrial.Chase != SotorServantTrial.HerDone,
                null, P + 1);
            Say(s, "altar_sentence", "start", G + "_altar_adj", "sotor_servant_m_altar_sentence", M, Due(Talk.Altar), null);
            Say(s, "altar_adj", G + "_altar_adj", Close, "sotor_servant_court_adjourned", M, () => SotorServantTrialCourt.JoinMort(),
                () => { AltarSaid(); SotorServantTrialCourt.AdjournedSaid(); });

            SotorLog.Info("Servant trial: its talks are in (the waking, the counsel, the opening, four testimonies, the verdict, the owed duel, the altar).");
        }
    }
}
