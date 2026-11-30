using System;
using SOTOR.CampaignBehaviors;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.SaveSystem;

namespace SOTOR.Quests
{

    public class SotorGravemootQuest : QuestBase
    {
        internal const int Raised = 1, Pitched = 2, AtMarket = 3, InTournament = 4, ResultKnown = 5;
        private const int Rounds = 5;
        private const bool Quiet = true;

        [SaveableField(1)] private int _stage;

        [SaveableField(2)] private int _roundsLogged;

        public SotorGravemootQuest()
            : base("sotor_gravemoot_" + (Hero.MainHero?.StringId ?? "x") + "_" + (int)CampaignTime.Now.ToHours,
                   Hero.MainHero, CampaignTime.HoursFromNow(SotorGravemootInvitation.InviteDays * 24), 0)
        {
        }

        public override TextObject Title => SotorText.GetObject("sotor_gq_title");

        public override bool IsRemainingTimeHidden => _stage >= AtMarket || QuestDueTime.Equals(CampaignTime.Never);

        public override string SpecialQuestType => "SotorGravemootQuest";

        protected override void SetDialogs()
        {
        }

        protected override void InitializeQuestOnGameLoad()
        {
            SotorLog.Info($"Gravemoot quest: survived the load (stage {_stage}, rounds logged {_roundsLogged}).");
        }

        protected override void OnStartQuest()
        {
            SotorLog.Info("Gravemoot quest: started.");
        }

        protected override void RegisterEvents()
        {
        }

        protected override void OnTimedOut()
        {
            AddLog(SotorText.GetObject("sotor_gq_timed_out"));
            SotorLog.Info("Gravemoot quest: timed out (the invitation's days ran out).");
        }

        private void Write(int stage, string lineId, bool quiet = Quiet)
        {
            _stage = stage;
            AddLog(SotorText.GetObject(lineId), quiet);
            SotorLog.Info($"Gravemoot quest: stage {stage} ({lineId}).");
        }

        private static SotorMythicQuest Lich => SotorMythicQuest.Active(SotorPath.Lich);

        public static void Begin()
        {
            if (Lich != null)
            {
                Lich.GmBegin();
                return;
            }
            if (Active != null) return;
            try
            {
                var quest = new SotorGravemootQuest();
                quest.StartQuest();
                quest.Write(Raised, "sotor_gq_raised");
                var line = SotorText.GetObject("sotor_myth_quest_new");
                line.SetTextVariable("TITLE", quest.Title);
                InformationManager.DisplayMessage(new InformationMessage(line.ToString(), Colors.Magenta));
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot quest: starting failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static void PitchHeard()
        {
            if (Lich != null)
            {
                Lich.GmPitched();
                return;
            }
            var q = Active;
            if (q == null || q._stage >= Pitched) return;
            q.Write(Pitched, "sotor_gq_pitched");
        }

        public static void ToMarket()
        {
            if (Lich != null)
            {
                Lich.GmToMarket();
                return;
            }
            var q = Active;
            if (q == null) return;
            q.ChangeQuestDueTime(CampaignTime.Never);
            q.Write(AtMarket, "sotor_gq_market");
        }

        public static void Entered()
        {
            if (Lich != null)
            {
                Lich.GmEntered();
                return;
            }
            var q = Active;
            if (q == null || q._stage >= InTournament) return;
            q.Write(InTournament, "sotor_gq_tournament");
        }

        private const string WonMark = "<img src=\"General\\Icons\\icon_quest_done_checkmark\" extend=\"8\">";
        private const string LostMark = "<img src=\"General\\Icons\\icon_quest_failed_mark\" extend=\"8\">";

        public static void RoundDone(int round, bool won)
        {
            if (Lich != null)
            {
                Lich.GmRound(round, won);
                SotorLog.Info($"Gravemoot (Ascension's journal): round {round} {(won ? "won" : "lost")}.");
                return;
            }
            var q = Active;
            if (q == null || round < 1 || round > Rounds || (q._roundsLogged & (1 << round)) != 0) return;
            q._roundsLogged |= 1 << round;
            q.AddLog(RoundLine(round, won), Quiet);
            SotorLog.Info($"Gravemoot quest: round {round} {(won ? "won" : "lost")}.");
        }

        internal static TextObject RoundLine(int round, bool won)
        {
            TextObject line = SotorText.GetObject(won ? "sotor_gq_round_won" : "sotor_gq_round_lost");
            line.SetTextVariable("ROUND", SotorText.GetObject("sotor_gq_round_" + round));
            line.SetTextVariable("MARK", won ? WonMark : LostMark);
            return line;
        }

        public static void ResultHeard()
        {
            if (Lich != null)
            {
                Lich.GmResultHeard();
                return;
            }
            var q = Active;
            if (q == null || q._stage >= ResultKnown) return;
            q.Write(ResultKnown, "sotor_gq_go_home");
        }

        internal static void WentHome(AbilitySystem.Missions.SotorGravemootMarket.Result outcome)
        {
            if (Lich != null)
            {
                try { Lich.GmWentHome(outcome); }
                catch (Exception ex) { SotorLog.Warn($"Gravemoot (Ascension's journal): going home failed to write ({ex.GetType().Name}): {ex.Message}"); }
                return;
            }
            var q = Active;
            if (q == null) return;
            try
            {
                switch (outcome)
                {
                    case AbilitySystem.Missions.SotorGravemootMarket.Result.YouWon:
                        q.AddLog(SotorText.GetObject("sotor_gq_end_won"));
                        q.CompleteQuestWithSuccess();
                        SotorLog.Info("Gravemoot quest: succeeded (you won the grand prize).");
                        return;
                    case AbilitySystem.Missions.SotorGravemootMarket.Result.VashWon:
                        q.CompleteQuestWithFail(SotorText.GetObject("sotor_gq_end_vash"));
                        SotorLog.Info("Gravemoot quest: failed (Vashti's champion won).");
                        return;
                    case AbilitySystem.Missions.SotorGravemootMarket.Result.NebWon:
                        q.CompleteQuestWithFail(SotorText.GetObject("sotor_gq_end_neb"));
                        SotorLog.Info("Gravemoot quest: failed (Nebby's champions won).");
                        return;
                }
                if (q._stage >= AtMarket) q.Write(Pitched, "sotor_gq_left_early");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot quest: going home failed to write ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static void TimeOut()
        {
            if (Lich != null)
            {
                Lich.GmTimeOut();
                return;
            }
            Active?.CompleteQuestWithTimeOut();
        }

        public static void Cancel()
        {
            Lich?.GmCancel();
            var q = Active;
            if (q == null) return;
            q.CompleteQuestWithCancel();
            SotorLog.Info("Gravemoot quest: canceled (a test's reset).");
        }

        public static SotorGravemootQuest Active
        {
            get
            {
                var manager = Campaign.Current?.QuestManager;
                if (manager == null) return null;
                foreach (var q in manager.Quests)
                {
                    if (q is SotorGravemootQuest g && !g.IsFinalized) return g;
                }
                return null;
            }
        }
    }
}
