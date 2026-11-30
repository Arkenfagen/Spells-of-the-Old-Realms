using System;
using System.Collections.Generic;
using System.Linq;
using Helpers;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;

namespace SOTOR.CampaignBehaviors
{

    public class SotorLichBarrowTips : CampaignBehaviorBase
    {
        internal enum Answer { None, New, Standing }

        private string _barrowId = "";
        private int _week = -1;

        private static SotorLichBarrowTips Current => Campaign.Current?.GetCampaignBehavior<SotorLichBarrowTips>();

        private static int WeekNow => (int)(CampaignTime.Now.ToDays / 7.0);

        public override void RegisterEvents()
        {
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, _ => Refresh());
            CampaignEvents.DailyTickEvent.AddNonSerializedListener(this, Refresh);
        }

        public override void SyncData(IDataStore dataStore)
        {
            dataStore.SyncData("_sotorLichTipBarrow", ref _barrowId);
            dataStore.SyncData("_sotorLichTipWeek", ref _week);
            if (dataStore.IsLoading) _barrowId = _barrowId ?? "";
        }

        internal static Answer Ask(out Settlement near) => Ask(out near, out _, false);

        internal const int NearestPick = 3;

        internal static Answer AskNearest(out Settlement near, out Settlement barrow) => Ask(out near, out barrow, true);

        private static Answer Ask(out Settlement near, out Settlement barrow, bool nearest)
        {
            near = null;
            barrow = null;
            var me = Current;
            if (me == null) return Answer.None;
            try
            {
                Settlement held = me.Held();
                if (held != null)
                {
                    Show(held);
                    near = NearestTown(held);
                    barrow = held;
                    return Answer.Standing;
                }
                if (me._week == WeekNow) return Answer.None;
                if (!SotorRestlessCryptBehavior.BarrowsOn) { SotorLog.Info("Lich barrows: the barrows are switched off; none to tell of."); return Answer.None; }
                Settlement pick = nearest ? TakeNearest(SotorRestlessCryptBehavior.StandingBarrows()) : TakeReachable(SotorRestlessCryptBehavior.StandingBarrows());
                string how = nearest ? "standing, among the nearest" : "standing";
                if (pick == null && SotorRestlessCryptBehavior.CanMakeBarrows)
                {
                    string report = null;
                    if (nearest)
                    {
                        var close = NearestHideouts(NearestPick + 2);
                        pick = SotorRestlessCryptBehavior.MakeBarrowAnywhere(s => close.Contains(s) && Reachable(s), out report);
                    }
                    if (pick == null) pick = SotorRestlessCryptBehavior.MakeBarrowAnywhere(Reachable, out report);
                    how = "made: " + report;
                }
                if (pick == null) { SotorLog.Info("Lich barrows: no barrow to tell of this week."); return Answer.None; }
                me._barrowId = pick.StringId;
                me._week = WeekNow;
                Show(pick);
                near = NearestTown(pick);
                barrow = pick;
                SotorLog.Info($"Lich barrows: {pick.Name} ({pick.StringId}) told of for week {WeekNow}, near {near?.Name} ({how}).");
                return Answer.New;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Lich barrows: could not be told of ({ex.GetType().Name}): {ex.Message}");
                return Answer.None;
            }
        }

        private Settlement Held()
        {
            if (string.IsNullOrEmpty(_barrowId)) return null;
            Settlement s = Settlement.Find(_barrowId);
            if (s != null && SotorRestlessCryptBehavior.IsCrypt(s)) return s;
            if (s != null)
            {
                try
                {
                    var tracker = Campaign.Current?.VisualTrackerManager;
                    if (tracker != null && tracker.CheckTracked(s)) tracker.RemoveTrackedObject(s);
                }
                catch { }
            }
            SotorLog.Info($"Lich barrows: {_barrowId} is no barrow any more; let go.");
            _barrowId = "";
            return null;
        }

        private void Refresh()
        {
            try
            {
                Settlement s = Held();
                if (s != null) Show(s);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Lich barrows: refresh failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void Show(Settlement s)
        {
            SotorGameCompat.SpotHideout(s);
            s.IsVisible = true;
            var tracker = Campaign.Current?.VisualTrackerManager;
            if (tracker != null && !tracker.CheckTracked(s)) tracker.RegisterObject(s);
        }

        private static Settlement TakeReachable(List<Settlement> list)
        {
            while (list.Count > 0)
            {
                int i = MBRandom.RandomInt(list.Count);
                Settlement s = list[i];
                list.RemoveAt(i);
                if (Reachable(s)) return s;
            }
            return null;
        }

        private static Settlement TakeNearest(List<Settlement> list)
        {
            var here = MobileParty.MainParty;
            if (here == null) return TakeReachable(list);
            var close = new List<Settlement>();
            foreach (Settlement s in list.Where(Reachable).OrderBy(s => s.Position.Distance(here.Position)))
            {
                close.Add(s);
                if (close.Count >= NearestPick) break;
            }
            return close.Count == 0 ? null : close[MBRandom.RandomInt(close.Count)];
        }

        private static HashSet<Settlement> NearestHideouts(int count)
        {
            var set = new HashSet<Settlement>();
            var here = MobileParty.MainParty;
            if (here == null) return set;
            foreach (var h in Hideout.All.Where(h => h?.Settlement != null && SotorRestlessCryptBehavior.CanClaim(h.Settlement))
                         .OrderBy(h => h.Settlement.Position.Distance(here.Position)).Take(count))
                set.Add(h.Settlement);
            return set;
        }

        internal static bool Reachable(Settlement s)
        {
            MobileParty me = MobileParty.MainParty;
            if (me == null || s == null) return false;
            try
            {
                CampaignVec2 from = me.Position;
                CampaignVec2 to = s.GatePosition;
                return Campaign.Current.Models.MapDistanceModel.PathExistBetweenPoints(in from, in to, MobileParty.NavigationType.Default);
            }
            catch
            {
                return true;
            }
        }

        private static Settlement NearestTown(Settlement s)
        {
            if (s == null) return null;
            try { return SettlementHelper.FindNearestSettlementToSettlement(s, MobileParty.NavigationType.Default, x => x.IsTown) ?? s; }
            catch { return s; }
        }

        internal static string ConsoleStatus()
        {
            var me = Current;
            if (me == null) return "The lich's barrow tips are not running.";
            Settlement s = string.IsNullOrEmpty(me._barrowId) ? null : Settlement.Find(me._barrowId);
            return $"Lich barrows: named {(s == null ? "none" : s.Name + " (" + s.StringId + ")" + (SotorRestlessCryptBehavior.IsCrypt(s) ? ", still a barrow" : ", fallen"))}; "
                   + $"last told week {me._week}, now week {WeekNow}; standing barrows {SotorRestlessCryptBehavior.StandingBarrows().Count}; barrows on {SotorRestlessCryptBehavior.BarrowsOn}.";
        }

        internal static string ConsoleReset()
        {
            var me = Current;
            if (me == null) return "The lich's barrow tips are not running.";
            Settlement s = string.IsNullOrEmpty(me._barrowId) ? null : Settlement.Find(me._barrowId);
            if (s != null)
            {
                try { Campaign.Current?.VisualTrackerManager?.RemoveTrackedObject(s); } catch { }
            }
            me._week = -1;
            me._barrowId = "";
            return "Lich barrows: reset; Mordecai has a new barrow to tell of.";
        }
    }

    public static class SotorLichBarrowTipsConsole
    {
        [CommandLineFunctionality.CommandLineArgumentFunction("lich_barrow", "sotor")]
        public static string Run(List<string> args)
        {
            if (!CampaignCheats.CheckCheatUsage(ref CampaignCheats.ErrorType)) return CampaignCheats.ErrorType;
            if (Campaign.Current == null) return "Load a campaign first.";
            string what = args != null && args.Count > 0 ? args[0].ToLowerInvariant() : "status";
            try
            {
                return what == "reset"
                    ? SotorLichBarrowTips.ConsoleReset()
                    : SotorLichBarrowTips.ConsoleStatus() + " Usage: sotor.lich_barrow status | reset";
            }
            catch (Exception ex)
            {
                return $"Failed ({ex.GetType().Name}): {ex.Message}";
            }
        }
    }
}
