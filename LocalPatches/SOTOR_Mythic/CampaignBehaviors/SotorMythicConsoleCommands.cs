using System.Collections.Generic;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Library;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorMythicConsoleCommands
    {

        private static readonly bool Enabled = false;

        private static string Check(out SotorMythicPathBehavior b)
        {
            b = null;
            if (!Enabled) return "SOTOR's mythic path commands are switched off (SotorMythicConsoleCommands.Enabled).";
            if (!CampaignCheats.CheckCheatUsage(ref CampaignCheats.ErrorType)) return CampaignCheats.ErrorType;
            if (Campaign.Current == null) return "Load a campaign first.";
            b = SotorMythicPathBehavior.Current;
            return b == null ? "The mythic paths behaviour is not running in this campaign." : null;
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("mythic_status", "sotor")]
        public static string Status(List<string> args)
        {
            string e = Check(out var b);
            return e ?? b.Describe() + ", task done=" + b.StageTaskDone();
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("mythic_begin", "sotor")]
        public static string Begin(List<string> args)
        {
            string e = Check(out var b);
            if (e != null) return e;
            string which = args != null && args.Count > 0 ? args[0].ToLowerInvariant() : "";
            return b.DebugBegin(which.StartsWith("l") ? SotorPath.Lich : which.StartsWith("v") ? SotorPath.Vampire : SotorPath.None);
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("mythic_accept", "sotor")]
        public static string Accept(List<string> args)
        {
            string e = Check(out var b);
            if (e != null) return e;
            if (b.Step != SotorPathStep.Called) return "No calling to answer. " + b.Describe();
            b.Accept();
            if (b.Path == SotorPath.Vampire) SotorMythicTransform.BloodKissPlayer();
            return "Accepted: " + b.Describe();
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("mythic_stage", "sotor")]
        public static string Stage(List<string> args)
        {
            string e = Check(out var b);
            if (e != null) return e;
            if (args == null || args.Count == 0 || !int.TryParse(args[0], out int n)) return "Usage: sotor.mythic_stage <n>";
            return b.DebugSetStage(n);
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("mythic_done", "sotor")]
        public static string Done(List<string> args)
        {
            string e = Check(out var b);
            return e ?? b.DebugCompleteTask();
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("mythic_skipwait", "sotor")]
        public static string SkipWait(List<string> args)
        {
            string e = Check(out var b);
            if (e != null) return e;
            int now = (int)CampaignTime.Now.ToHours;
            b.SetValue(SotorMythicPathBehavior.KPhylAt, now);
            if (b.Get(SotorMythicPathBehavior.KChamberAt) > now) b.SetValue(SotorMythicPathBehavior.KChamberAt, now);
            return "The Ancient Lich's wait is over: " + b.Describe();
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("mythic_sanctum", "sotor")]
        public static string Sanctum(List<string> args)
        {
            string e = Check(out var b);
            if (e != null) return e;
            Settlement s = Settlement.CurrentSettlement;
            if (s == null || !s.IsHideout) return "Stand in a hideout first.";
            b.DebugSetSanctum(s.StringId);
            SotorGameCompat.SpotHideout(s);
            return "Sanctum set: " + b.Describe();
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("mythic_lair", "sotor")]
        public static string Lair(List<string> args)
        {
            string e = Check(out var b);
            if (e != null) return e;
            Settlement s = Settlement.CurrentSettlement;
            if (s == null || !s.IsTown) return "Stand in a town first.";
            b.SetLair(s.StringId);
            return "Lair set: " + b.Describe();
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("mythic_rise", "sotor")]
        public static string Rise(List<string> args)
        {
            string e = Check(out var b);
            if (e != null) return e;
            if (b.Step != SotorPathStep.Accepted) return "Accept a mentor first. " + b.Describe();
            if (b.Path == SotorPath.Lich) SotorMythicTransform.RiseLich();
            else SotorMythicTransform.RiseVampire();
            return "Risen: " + b.Describe();
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("mythic_visitor", "sotor")]
        public static string Visitor(List<string> args)
        {
            string e = Check(out var b);
            if (e != null) return e;
            if (b.Path != SotorPath.Lich || b.Step != SotorPathStep.Risen) return "Rise as a lich first. " + b.Describe();
            b.SetFlag(SotorMythicPathBehavior.KAwake, true);

            if (args != null && args.Contains("fresh")) b.SetFlag(SotorMythicPathBehavior.KVisitorMet, false);
            AbilitySystem.Missions.SotorMythicBaseMission.ForceVisitor = true;
            return "The Visiting Lich will be in the Sanctum on your next visit (book club met before: "
                   + (b.Get(SotorMythicPathBehavior.KVisitorMet) > 0) + ").";
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("mythic_shamshir", "sotor")]
        public static string Shamshir(List<string> args)
        {
            string e = Check(out var b);
            if (e != null) return e;
            SotorMythicTransform.GiveShamshir();
            return "A legendary Shamshir is in your inventory (see the log for its length and swing).";
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("mythic_die_next", "sotor")]
        public static string DieNext(List<string> args)
        {
            string e = Check(out var b);
            if (e != null) return e;
            if (!SotorMythicPathBehavior.IsLich(Hero.MainHero)) return "Rise as a lich first. " + b.Describe();
            SotorLichDeath.ForceNext = true;
            return "Your next fall in battle is a death: the death scene, then you wake in the pool of your Hidden Sanctum.";
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("mythic_reset", "sotor")]
        public static string Reset(List<string> args)
        {
            string e = Check(out var b);
            return e ?? b.DebugReset();
        }
    }
}
