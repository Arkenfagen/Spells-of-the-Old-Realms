using System;
using System.Collections.Generic;
using Helpers;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Conversation;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.MountAndBlade;
using TaleWorlds.MountAndBlade.View;
using SOTOR.AbilitySystem.Missions;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorGravemootInvitation
    {
        private const string L = "sotor_gravemoot_invite";
        private const string T = "sotor_gi_";

        internal const string KInvite = "gm_invite";
        internal const string KInviteUntil = "gm_invite_until";
        internal const string KSulkUntil = "gm_sulk_until";
        internal const string KInviteForced = "gm_invite_forced";
        internal const string KInviteDue = "gm_invite_due";
        internal const int Raised = 1, Pitched = 2, Failed = 3;

        internal const int InviteDays = 5, SulkDays = 14, InviteAfterDays = 7;
        private const float FadeSeconds = 1f;

        private static SotorMythicPathBehavior B => SotorMythicPathBehavior.Current;

        private static int Now => (int)CampaignTime.Now.ToHours;

        private static int State => B?.Get(KInvite) ?? 0;

        private static bool Talking() => CharacterObject.OneToOneConversationCharacter?.StringId == SotorMentorDialogs.LichId;

        private static bool InSanctum()
        {
            Mission m = Mission.Current;
            return m != null && m.GetMissionBehavior<SotorMythicBaseMission>() != null && !SotorMythicBaseMission.PreviewNow
                   && !SotorGravemootSiegeTest.InGravemoot(m);
        }

        private static bool Applies()
        {
            var b = B;
            if (b == null || !Talking() || !InSanctum()) return false;
            if (b.Get(SotorMythicPathBehavior.KGravemootDone) > 0 || b.Get(KInvite) == Failed) return false;
            if (b.Get(KInviteForced) > 0) return true;

            return b.Path == SotorPath.Lich && b.Step == SotorPathStep.Risen && b.Get(SotorMythicPathBehavior.KAwake) > 0
                   && b.Get(SotorMythicPathBehavior.KVisitorMet) > 0 && !SotorMythicBaseMission.VisitorStillHere
                   && !SotorServantInterlude.HoldsInvitation && Now >= b.Get(KInviteDue);
        }

        internal static void InviteDueFromNow()
        {
            B?.SetValue(KInviteDue, Now + InviteAfterDays * 24);
            SotorLog.Info($"Gravemoot: the invitation can be raised in {InviteAfterDays} days.");
        }

        private static bool TimedOut()
        {
            int until = B?.Get(KInviteUntil) ?? 0;
            return until > 0 && Now >= until;
        }

        private static bool Sulking() => Talking() && InSanctum() && B != null && B.Get(KInvite) == Failed && Now < B.Get(KSulkUntil);

        private static bool SetPlayer()
        {
            try
            {
                if (CharacterObject.PlayerCharacter != null) StringHelpers.SetCharacterProperties("PLAYER", CharacterObject.PlayerCharacter);
                if (Hero.MainHero != null) MBTextManager.SetTextVariable("PLAYER_NAME", Hero.MainHero.Name);
            }
            catch { }
            return true;
        }

        public static void Add(CampaignGameStarter s)
        {

            const int P = 308;

            s.AddDialogLine(L + "_sulk", "start", "close_window", SotorText.Get(T + "sulk"), Sulking, null, P + 1);

            s.AddDialogLine(L + "_timed_out", "start", "close_window", SotorText.Get(T + "timed_out"),
                () => Applies() && (State == Raised || State == Pitched) && TimedOut() && SetPlayer(),
                () => Fail("the timer ran out"), P + 1);

            s.AddDialogLine(L + "_first", "start", L + "_ask", SotorText.Get(T + "first"),
                () => Applies() && State == 0 && SetPlayer(), Raise, P);
            s.AddDialogLine(L + "_again", "start", L + "_ask", SotorText.Get(T + "again"),
                () => Applies() && State == Raised && !TimedOut() && SetPlayer(), null, P);
            s.AddPlayerLine(L + "_p_what", L + "_ask", L + "_pitch_0", SotorText.Get(T + "p_what"), null, null, 100);
            s.AddPlayerLine(L + "_p_not_now", L + "_ask", L + "_not_now", SotorText.Get(T + "p_not_now"), null, null, 99);
            s.AddDialogLine(L + "_not_now", L + "_not_now", "close_window", SotorText.Get(T + "not_now"), null, null, P);

            s.AddDialogLine(L + "_pitch_0", L + "_pitch_0", L + "_pitch_1", SotorText.Get(T + "pitch_1"), null,
                () =>
                {
                    B?.SetValue(KInvite, Pitched);
                    Quests.SotorGravemootQuest.PitchHeard();
                }, P);
            s.AddDialogLine(L + "_pitch_1", L + "_pitch_1", L + "_pitch_2", SotorText.Get(T + "pitch_2"), null, null, P);
            s.AddDialogLine(L + "_pitch_2", L + "_pitch_2", L + "_go", SotorText.Get(T + "pitch_3"), null, null, P);
            s.AddDialogLine(L + "_ready", "start", L + "_go", SotorText.Get(T + "ready"),
                () => Applies() && State == Pitched && !TimedOut() && SetPlayer(), null, P);
            s.AddPlayerLine(L + "_p_go", L + "_go", "close_window", SotorText.Get(T + "p_go"), null,
                () => Campaign.Current.ConversationManager.ConversationEndOneShot += Go, 100);
            s.AddPlayerLine(L + "_p_no", L + "_go", L + "_reconsider", SotorText.Get(T + "p_no"), null, null, 99);
            s.AddDialogLine(L + "_reconsider", L + "_reconsider", "close_window", SotorText.Get(T + "reconsider"), null, null, P);
        }

        private static void Raise()
        {
            var b = B;
            if (b == null) return;
            b.SetValue(KInvite, Raised);
            b.SetValue(KInviteUntil, Now + InviteDays * 24);
            SotorLog.Info($"Gravemoot invitation: raised; the timer runs {InviteDays} days (until hour {Now + InviteDays * 24}).");

            Quests.SotorGravemootQuest.Begin();
        }

        private static void Fail(string why)
        {
            var b = B;
            if (b == null) return;
            b.SetValue(KInvite, Failed);
            b.SetValue(KInviteUntil, 0);
            b.SetValue(KSulkUntil, Now + SulkDays * 24);
            SotorLog.Info($"Gravemoot invitation: failed ({why}); he sulks {SulkDays} days (until hour {Now + SulkDays * 24}).");

            Quests.SotorGravemootQuest.TimeOut();
        }

        private static void Go()
        {
            B?.SetValue(KInviteUntil, 0);
            SotorLog.Info("Gravemoot invitation: to the Gravemoot.");
            Quests.SotorGravemootQuest.ToMarket();
            Fade(true);
            After(FadeSeconds + 0.1f, () =>
            {
                try { Mission.Current?.EndMission(); }
                catch (Exception ex) { SotorLog.Warn($"Gravemoot invitation: leaving the Sanctum failed ({ex.GetType().Name}): {ex.Message}"); }
                SotorGravemootTournament.AfterMission(() =>
                {

                    SotorGravemootMarket.ChainNext = true;
                    SotorGravemootMarket.Open();
                    LightWhenUp(0);
                }, "the Gravemoot's market");
            });
        }

        private static void After(float seconds, Action then, int startedAt = -1)
        {
            int start = startedAt < 0 ? Environment.TickCount : startedAt;
            SotorNextFrame.Run(() =>
            {
                if (Environment.TickCount - start < seconds * 1000f) After(seconds, then, start);
                else then();
            });
        }

        private static void LightWhenUp(int tries)
        {
            SotorNextFrame.Run(() =>
            {
                bool up = Mission.Current != null && Agent.Main != null && Agent.Main.IsActive();
                if (!up && tries < 1200)
                {
                    LightWhenUp(tries + 1);
                    return;
                }
                Fade(false);
            });
        }

        private static void Fade(bool toBlack)
        {
            try
            {
#if BL13
                var view = Mission.Current?.GetMissionBehavior<TaleWorlds.MountAndBlade.View.MissionViews.MissionCameraFadeView>();
                if (toBlack) view?.BeginFadeOut(FadeSeconds);
                else view?.BeginFadeIn(FadeSeconds);
#else
                if (toBlack) ScreenFadeController.BeginFadeOut(FadeSeconds);
                else ScreenFadeController.BeginFadeIn(FadeSeconds);
#endif
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot invitation: the fade failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("gravemoot_invite", "sotor")]
        public static string Invite(List<string> args)
        {
            if (!CampaignCheats.CheckCheatUsage(ref CampaignCheats.ErrorType)) return CampaignCheats.ErrorType;
            var b = B;
            if (Campaign.Current == null || b == null) return "Load a campaign first.";
            string what = args != null && args.Count > 0 ? args[0].ToLowerInvariant() : "now";
            switch (what)
            {
                case "now":
                    b.SetValue(KInvite, 0);
                    b.SetValue(KInviteUntil, 0);
                    b.SetValue(KSulkUntil, 0);
                    b.SetValue(KInviteForced, 1);

                    Quests.SotorGravemootQuest.Cancel();
                    return "Gravemoot invitation: Mordecai raises it on your next talk with him in the Hidden Sanctum.";
                case "fail":
                    if (b.Get(KInvite) == 0 || b.Get(KInvite) == Failed) b.SetValue(KInvite, Raised);
                    b.SetValue(KInviteForced, 1);
                    b.SetValue(KInviteUntil, Math.Max(1, Now - 1));

                    Quests.SotorGravemootQuest.Begin();
                    Quests.SotorGravemootQuest.TimeOut();
                    return "Gravemoot invitation: the timer has run out; his complaint on your next talk, then two weeks of sulking.";
                case "reset":
                    b.SetValue(KInvite, 0);
                    b.SetValue(KInviteUntil, 0);
                    b.SetValue(KSulkUntil, 0);
                    b.SetValue(KInviteForced, 0);
                    Quests.SotorGravemootQuest.Cancel();
                    return "Gravemoot invitation: cleared (state 0, no timer, no sulk, no journal quest).";
                default:
                    return "Usage: sotor.gravemoot_invite [now|fail|reset]. State " + b.Get(KInvite) + ", timer until hour "
                           + b.Get(KInviteUntil) + ", sulk until hour " + b.Get(KSulkUntil) + ", now hour " + Now + ".";
            }
        }
    }
}
