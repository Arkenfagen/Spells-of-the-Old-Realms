using System;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.CampaignSystem;

namespace SOTOR.CampaignBehaviors
{

    [HarmonyPatch]
    public static class SotorNoOwnClanBloodFeud
    {
        private const string ActionType = "TaleWorlds.CampaignSystem.Actions.ChangeBloodFeudStateAction";
        private const string StartMethod = "StartBloodFeudWithClanByPlayerExecutingAHero";

        private static MethodBase Target()
        {
            Type type = AccessTools.TypeByName(ActionType);
            return type == null ? null : AccessTools.Method(type, StartMethod);
        }

        static bool Prepare()
        {
            bool found = Target() != null;
            if (!found) SotorLog.Info("No own-clan blood feud: this game has no blood feuds (before 1.5); the guard is off.");
            return found;
        }

        static MethodBase TargetMethod() => Target();

        static bool Prefix(Clan clan, Hero executedHero)
        {
            if (clan == null || clan != Clan.PlayerClan) return true;
            SotorLog.Info($"No own-clan blood feud: executing {executedHero?.Name} ({executedHero?.StringId}) would have started a blood "
                          + "feud with your own clan; skipped.");
            return false;
        }

        public static void ClearOwnFeud()
        {
            try
            {
                Clan own = Clan.PlayerClan;
                PropertyInfo flag = AccessTools.Property(typeof(Clan), "HasBloodFeudWithPlayer");
                if (own == null || flag == null || flag.GetValue(own) is not bool on || !on) return;
                flag.SetValue(own, false);
                SotorLog.Info($"No own-clan blood feud: your clan {own.Name} had a blood feud with you (from before the guard); ended.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"No own-clan blood feud: the check at launch failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
