using System.Collections.Generic;
using System.Linq;
using SOTOR.CampaignBehaviors;
using TaleWorlds.CampaignSystem;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    public static class SotorServantTrial
    {
        public static bool Built => true;

        public const string KTrial = "srv_trial";
        public const int Acquitted = 1, Guilty = 2;

        public const string KChase = "srv_chase";
        public const string KChaseLost = "srv_chase_lost";
        public const int Ran = 1, Caught = 2, HerDone = 3;

        public static int Chase => B?.Get(KChase) ?? 0;

        public const string KEscaped = "srv_chase_escaped";

        public static bool EscapeDuelDue => SotorServantInterlude.Open && Record == Acquitted && (B?.Get(KEscaped) ?? 0) == 1;

        internal static void SetEscaped(int value) => B?.SetValue(KEscaped, value);

        public static bool BeginEscape(Mission mission)
        {
            var court = mission?.GetMissionBehavior<SotorServantTrialCourt>();
            if (court == null)
            {
                SotorLog.Warn("Servant trial: no court logic in this visit for his duel after the lost chase; the visit goes on as usual.");
                return false;
            }
            return court.StartEscape();
        }

        internal static void SetChase(int value) => B?.SetValue(KChase, value);

        public static bool ChaseOwed => SotorServantInterlude.Open && Record == Guilty && Chase <= Ran && SotorServantFlame.InYourPrisoners;

        public static bool SentencingOwed => SotorServantInterlude.Open && Record == Guilty
                                             && ((Chase == Caught && SotorServantFlame.InYourPrisoners) || Chase == HerDone);

        internal static void ForgetGuilty(string why)
        {
            if (Record != Guilty) return;
            SetRecord(0);
            SetChase(0);
            SotorLog.Info($"Servant trial: the guilty path is forgotten ({why}); the trial starts again once she is brought in.");
        }

        private static SotorMythicPathBehavior B => SotorMythicPathBehavior.Current;

        public static int Record => B?.Get(KTrial) ?? 0;

        internal static void SetRecord(int value) => B?.SetValue(KTrial, value);

        public static bool HoldsTheAsk => SotorServantInterlude.Open
                                          && ((SotorServantFlame.InYourPrisoners && (Record == 0 || Record == Guilty)) || Record == Acquitted
                                              || (Record == Guilty && Chase == HerDone));

        public static bool DuelOwed => SotorServantInterlude.Open && Record == Acquitted;

        public static bool HoldsTheRoom { get; internal set; }

        public enum Talk { None, Ready, Wake, Open, AuntIn, T3, Cross, Result, Verdict, AcquitAfter, Altar, Owed, Back, Sentence, After, AllRise, Gone, T4, Adjourn, Escaped }

        public static Talk Next { get; internal set; }
        public static int Testimony { get; internal set; }
        public static int Statement { get; internal set; }
        public static int Points { get; internal set; }
        public static int Warnings { get; internal set; }

        public static bool Ended { get; internal set; }

        public static bool Right { get; internal set; }
        public static int Evidence { get; internal set; } = -1;

        public static int Verdict { get; internal set; }
        internal static bool MotherSaid;

        internal static bool CrossExplained;
        internal static readonly HashSet<int> Pressed = new HashSet<int>();

        internal static int PendingPoints = -1;
        internal static int PendingVerdict;

        private static readonly int[] Statements = { 0, 4, 3, 3, 3 };
        private static readonly int[] RightStatement = { 0, 3, 2, 2, 2 };
        public const int PointsToAcquit = 3, MostWarnings = 2;

        private static readonly string[][] PieceSets =
        {
            null,
            new[] { "ev_t1_cup", "ev_oath", "ev_t1_invite", "ev_t1_flower" },
            new[] { "ev_t2_portrait", "ev_t2_will", "ev_scarf", "ev_t2_stone" },
            new[] { "ev_t3_book", "ev_t3_boot", "ev_t3_note", "ev_cage" },
            new[] { "ev_gem", "ev_t4_rite", "ev_t4_bill", "ev_t4_letter" },
        };
        private static readonly int[] RightPiece = { -1, 1, 2, 3, 0 };

        public static string[] PiecesFor(int testimony) =>
            testimony >= 1 && testimony <= 4 ? PieceSets[testimony].Select(p => "sotor_servant_" + p).ToArray() : new string[0];

        public static int StatementCount(int testimony) => testimony >= 1 && testimony <= 4 ? Statements[testimony] : 0;

        public static bool IsRight(int testimony, int statement, int piece) =>
            testimony >= 1 && testimony <= 4 && piece == RightPiece[testimony] && (RightStatement[testimony] == 0 || RightStatement[testimony] == statement);

        internal static void Reset()
        {
            Next = Talk.None;
            Testimony = Statement = Points = Warnings = Verdict = 0;
            Ended = Right = false;
            Evidence = -1;
            MotherSaid = false;
            CrossExplained = false;
            CounselRefused = false;
            Pressed.Clear();
        }

        internal static bool CounselRefused;

        public static bool Begin(Mission mission, Hero flame)
        {
            var court = mission?.GetMissionBehavior<SotorServantTrialCourt>();
            if (court == null || flame == null)
            {
                SotorLog.Warn("Servant trial: no court in this visit (or no old flame); the visit goes on as usual.");
                return false;
            }
            return court.Start(flame);
        }

        public static bool BeginSentencing(Mission mission)
        {
            var court = mission?.GetMissionBehavior<SotorServantTrialCourt>();
            if (court == null)
            {
                SotorLog.Warn("Servant trial: no court in this visit for the sentencing; the visit goes on as usual.");
                return false;
            }
            return court.StartSentencing(SotorServantFlame.Find());
        }

        public static void OnGuilty()
        {
            Verdict = 2;
            SotorLog.Info($"Servant trial: GUILTY ({Points} point(s) of {PointsToAcquit} needed); her objections, then the jury fight.");
        }

        public static string Describe()
        {
            return $"trial: record {Record}, chase {Chase} (lost {B?.Get(KChaseLost) ?? 0}, escaped {B?.Get(KEscaped) ?? 0}), chase owed {ChaseOwed}, sentencing owed {SentencingOwed}, "
                   + $"holds the ask {HoldsTheAsk}, duel owed {DuelOwed}, next talk {Next}, testimony {Testimony}.{Statement}, "
                   + $"points {Points}, warnings {Warnings}, verdict {Verdict}, pending points {PendingPoints}, pending verdict {PendingVerdict}";
        }

        internal static void Forget(SotorMythicPathBehavior b)
        {
            b?.RemoveCounter(KTrial);
            b?.RemoveCounter(KChase);
            b?.RemoveCounter(KChaseLost);
            b?.RemoveCounter(KEscaped);
            b?.RemoveCounter("srv_trial_robe");
            PendingPoints = -1;
            PendingVerdict = 0;
        }

        private static string GuiltyAt(SotorMythicPathBehavior b, int chase)
        {
            if (b.Path != SotorPath.Lich || b.Step != SotorPathStep.Risen) return "Rise first (sotor.mythic_servant risen).";
            if (SotorServantInterlude.Over) return "The interlude is over; sotor.mythic_servant interlude reset first. " + Describe();
            if (!SotorServantInterlude.Open) SotorServantInterlude.Console(b, "ask", "");
            if (!SotorServantInterlude.Open) return "The interlude could not be opened (see the log). " + SotorServantInterlude.Describe();
            if (SotorServantInterlude.Road < SotorServantInterlude.Fetching) SotorServantInterlude.GetHer();
            b.RemoveCounter(SotorServantFlame.KFreed);
            if (!SotorServantFlame.InYourPrisoners) SotorServantFlame.Take("the console's guilty path");
            if (!SotorServantFlame.InYourPrisoners) return "She could not be taken (see the log). " + Describe();
            SotorServantFlame.Reveal();
            SetRecord(Guilty);
            SetChase(chase);
            return null;
        }

        internal static string Console(SotorMythicPathBehavior b, string cmd, string arg, string arg2)
        {

            if (cmd == "chase")
            {
                var chase = SotorServantChase.Current;
                if (arg == "win" || arg == "lose")
                {
                    if (chase != null && chase.ForceEnd(arg == "win")) return "The chase ends now (" + arg + "). " + Describe();
                    if (arg == "lose") return "Not in the chase. " + Describe();
                    string won = GuiltyAt(b, Caught);
                    return won ?? "Caught: the flashback (the sentencing) on your next walk into the Sanctum. " + Describe();
                }
                string ran = GuiltyAt(b, Ran);
                if (ran != null) return ran;
                if (Mission.Current != null) return "She ran: leave this scene, then \"She went that way\" on the Sanctum's menu (or this command on the map). " + Describe();
                SotorServantChase.Open();
                return "The chase opens. " + Describe();
            }
            if (cmd == "sentence")
            {
                string at = GuiltyAt(b, Caught);
                return at ?? "Caught: the flashback (the sentencing) on your next walk into the Sanctum. " + Describe();
            }
            if (cmd == "rise")
            {

                string at = GuiltyAt(b, Caught);
                if (at != null) return at;
                SotorServantFlame.Executed("the console's rise");
                SetChase(HerDone);
                SotorServant.Set(SotorServant.KNamed, 2);
                bool ok = SotorServantInterlude.EndRisenLich("the console");
                return (ok ? "He rose a lesser lich and joins your clan; the gem is in your packs. " : "He could not be raised (see the log). ")
                       + SotorServantInterlude.Describe() + " " + SotorServantCompanion.Describe();
            }
            if (cmd != "trial") return null;
            var court = SotorServantTrialCourt.Current;
            bool running = court != null && court.Running;
            switch (arg)
            {
                case "guilty":
                {

                    if (running && court.JumpToVerdict(2)) return "To the guilty verdict now. " + Describe();
                    string start = Console(b, "trial", "start", "");
                    PendingVerdict = 2;
                    return "The next trial goes from the court's opening straight to the guilty verdict and the jury fight. " + start;
                }
                case "":
                case "start":
                {
                    if (b.Path != SotorPath.Lich || b.Step != SotorPathStep.Risen) return "Rise first (sotor.mythic_servant risen).";
                    if (SotorServantInterlude.Over) return "The interlude is over; sotor.mythic_servant interlude reset first. " + Describe();
                    if (!SotorServantInterlude.Open) SotorServantInterlude.Console(b, "ask", "");
                    if (!SotorServantInterlude.Open) return "The interlude could not be opened (see the log). " + SotorServantInterlude.Describe();
                    if (SotorServantInterlude.Road < SotorServantInterlude.Fetching) SotorServantInterlude.GetHer();
                    SetRecord(0);
                    SetChase(0);
                    b.RemoveCounter(SotorServantFlame.KFreed);
                    if (!SotorServantFlame.InYourPrisoners) SotorServantFlame.Take("the console's trial");
                    return (SotorServantFlame.InYourPrisoners ? "The trial on your next walk into the Sanctum. " : "She could not be taken (see the log). ") + Describe();
                }
                case "points":
                {
                    if (!int.TryParse(arg2, out int n) || n < 0 || n > 4) return "Usage: sotor.mythic_servant trial points <0-4>";
                    if (running)
                    {
                        Points = n;
                        return "Points now " + n + ". " + Describe();
                    }
                    PendingPoints = n;
                    return "The next trial starts with " + n + " point(s). " + Describe();
                }
                case "verdict":
                {
                    int v = arg2 == "acquit" ? 1 : arg2 == "guilty" ? 2 : 0;
                    if (v == 0) return "Usage: sotor.mythic_servant trial verdict guilty|acquit";
                    if (running && court.JumpToVerdict(v)) return "To the verdict now. " + Describe();
                    PendingVerdict = v;
                    return "The next trial goes from the court's opening straight to the verdict (" + arg2 + "). " + Describe();
                }
                case "duel":
                    if (!SotorServantInterlude.Open) return "The interlude is not open. " + Describe();
                    SetRecord(Acquitted);
                    if (!SotorServantFlame.Freed) SotorServantFlame.WalkFree("the console");
                    return "Acquitted: the choice over him on your next talk with him in the Sanctum (acquit_s, then raise him or the altar). " + Describe();
                case "raise":
                {
                    if (!SotorServantInterlude.Open) return "The interlude is not open. " + Describe();
                    bool ok = SotorServantInterlude.EndRaisedPlainAfterTrial("the console");
                    return (ok ? "He is a plain undead lord of your clan (after the trial). " : "He could not be raised (see the log). ") + SotorServantInterlude.Describe();
                }
                case "altar":
                {
                    if (!SotorServantInterlude.Open) return "The interlude is not open. " + Describe();
                    bool ok = SotorServantInterlude.EndToTheAltar("the console");
                    return (ok ? "His soul went to the altar. " : "The altar failed (see the log). ") + SotorServantInterlude.Describe();
                }
                case "reset":
                    Forget(b);
                    b.RemoveCounter(SotorServantFlame.KFreed);
                    return "The trial's record is forgotten. " + Describe();
                case "status":
                    return Describe();
                default:
                    return "Usage: sotor.mythic_servant trial [start] | guilty | points <0-4> | verdict guilty|acquit | duel | raise | altar | reset | status; "
                           + "chase [win|lose] | sentence | rise. " + Describe();
            }
        }
    }
}
