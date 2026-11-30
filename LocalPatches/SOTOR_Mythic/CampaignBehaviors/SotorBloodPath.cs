using System;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Library;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorBloodPath
    {
        public const string KStep = "bp_step";
        public const string KFed = "bp_fed";
        public const string KLordsTurned = "bp_lords";
        public const string KVials = "bp_vials";
        public const string KWaitUntil = "bp_wait_until";
        public const string KRowanFate = "bp_rowan_fate";
        public const string KElderSuggestedKill = "bp_elder_kill";
        public const string KCountessMet = "bp_countess_met";
        public const string KMistGiven = "bp_mist_given";
        public const string KMistUsed = "bp_mist_used";
        public const string KSided = "bp_sided";
        public const string KHalderTurned = "bp_halder_turned";
        public const string KHalderLost = "bp_halder_lost";
        public const string KKnighted = "bp_knighted";
        public const string KNotables = "bp_notables";
        public const string KHideout = "bp_hideout";
        public const string KSparred = "bp_sparred";
        public const string KDinnerOver = "bp_dinner_over";

        public const string KRoyalDone = "bp_royal_done";
        public const string KGrandMaster = "bp_grand_master";

        public const int Waking = 10, FeastDone = 20, House = 30, FiveRecruited = 40, Dinner = 50, NightOver = 55, DragonBlood = 60,
                         Rescue = 70, Freed = 75, Report = 80, Reconvened = 90, SiegeWon = 95, KeepOurs = 100,
                         Knighted = 105, Furnishing = 110, Furnished = 120,

                         RoyalOrders = 125, BrideTurned = 130, PlanHeard = 135,

                         WeddingDone = 140, MassacreDone = 150, CountessReturned = 160, ElderFaced = 170,

                         Ascended = 190;

        public const string BridePrefix = "bp_bride:";
        public const string KBrideTried = "bp_bride_tried";
        public const string KIsKing = "bp_is_king";

        public static Hero Bride()
        {
            var r = Record;
            if (r == null) return null;
            foreach (var kv in r.CountersStartingWith(BridePrefix))
            {
                if (kv.Value <= 0) continue;
                Hero h = Campaign.Current?.CampaignObjectManager?.Find<Hero>(kv.Key.Substring(BridePrefix.Length));
                if (h != null && h.IsAlive) return h;
            }
            return null;
        }

        public static void SetBride(Hero bride)
        {
            var r = Record;
            if (r == null || bride == null) return;
            foreach (var kv in r.CountersStartingWith(BridePrefix).ToList()) r.SetValue(kv.Key, 0);
            r.SetValue(BridePrefix + bride.StringId, 1);
        }

        public const string KSchism = "bp_schism";
        public const int SchismElder = 1, SchismCountess = 2;

        public const string KWeddingSeat = "bp_wedding_seat";

        public const string KCourtyardRowan = "bp_courtyard_rowan";
        public const string KElderEnd = "bp_elder_end";

        public const int LordsNeeded = 5, PrisonersNeeded = 100, VialsNeeded = 40;
        public const int RowanJoined = 1, RowanDrained = 2, RowanSentAway = 3;

        private static SotorMythicPathBehavior Record => SotorMythicPathBehavior.Current;

        public static int Step => Record?.Get(KStep) ?? 0;

        public static bool OnPath => Record != null && Record.Path == SotorPath.Vampire;

        public static bool AtLeast(int step) => OnPath && Step >= step;

        public static bool Before(int step) => OnPath && Step < step;

        public static void RegressTo(int step)
        {
            var r = Record;
            if (r == null) return;
            int was = r.Get(KStep);
            if (step >= was) return;
            r.SetValue(KStep, step);
            SotorLog.Info($"Path of Blood: step {was} -> {step} (back).");
            r.RefreshQuest();
        }

        public static Hero BrideRecorded()
        {
            var r = Record;
            if (r == null) return null;
            foreach (var kv in r.CountersStartingWith(BridePrefix))
                if (kv.Value > 0) return Campaign.Current?.CampaignObjectManager?.Find<Hero>(kv.Key.Substring(BridePrefix.Length));
            return null;
        }

        public static void ClearBride()
        {
            var r = Record;
            if (r == null) return;
            foreach (var kv in r.CountersStartingWith(BridePrefix).ToList()) r.SetValue(kv.Key, 0);
        }

        public static void SetStep(int step)
        {
            var r = Record;
            if (r == null) return;
            int was = r.Get(KStep);
            if (step <= was) return;
            r.SetValue(KStep, step);
            SotorLog.Info($"Path of Blood: step {was} -> {step}.");
            r.RefreshQuest();
        }

        public static int Get(string key) => Record?.Get(key) ?? 0;
        public static void Set(string key, int value) => Record?.SetValue(key, value);
        public static void Add(string key, int amount) => Record?.Add(key, amount);
        public static bool Flag(string key) => Get(key) != 0;
        public static void SetFlag(string key, bool on = true) => Record?.SetFlag(key, on);

        public static float NowHours => (float)CampaignTime.Now.ToHours;

        public static void WaitHours(float hours) => Set(KWaitUntil, (int)Math.Ceiling(NowHours + hours));

        public const int WitchingFrom = SotorMythicGifts.NightFrom, WitchingUntil = SotorMythicGifts.NightUntil;

        public static void WaitUntilWitchingHour()
        {
            Set(KWaitUntil, 0);
            SetFlag(KWaitWindowed);
        }

        public const string KWaitWindowed = "bp_wait_windowed";

        public static void FixOldWitchingWait()
        {
            if (!OnPath || Step != CountessReturned || Flag(KWaitWindowed)) return;
            int until = Get(KWaitUntil);
            SetFlag(KWaitWindowed);
            if (until <= 0 || until % 24 != 0) return;
            Set(KWaitUntil, until - 24);
            SotorLog.Info($"Path of Blood: an old witching-hour wait (hour {until}) moved to the death day's own midnight (hour {until - 24}).");
        }

        public static bool InWitchingHour
        {
            get
            {
                int hour = (int)Math.Floor(CampaignTime.Now.CurrentHourInDay);
                return hour >= WitchingFrom || hour < WitchingUntil;
            }
        }

        public static bool Waiting => NowHours < Get(KWaitUntil);

        public static bool RowanAtHouse => AtLeast(FeastDone) && Before(NightOver);

        public static bool CountessAtHouse => AtLeast(FiveRecruited) && Before(KeepOurs) && !(Step == Report && Waiting);

        public static bool ElderAtHouse => AtLeast(FeastDone) && Before(Reconvened);

        public static bool HouseOpen => AtLeast(FeastDone) && Before(KeepOurs);

        public const string LordPrefix = "bp_lord:";

        public static void AddTurnedLord(Hero lord)
        {
            var r = Record;
            if (r == null || lord == null) return;
            string key = LordPrefix + lord.StringId;
            if (r.Get(key) > 0) return;
            r.SetValue(key, 1);
            if (OnPath && Step >= House && Step < FiveRecruited) r.Add(KLordsTurned, 1);
            SotorLog.Info($"Path of Blood: {lord.Name} ({lord.StringId}) turned; lords counted {LordsCounted}/{LordsNeeded} (tally {r.Get(KLordsTurned)}).");
            r.RefreshQuest();
        }

        public static System.Collections.Generic.List<Hero> TurnedLords()
        {
            var list = new System.Collections.Generic.List<Hero>();
            var r = Record;
            if (r == null) return list;
            Clan order = SotorElderKingdom.OrderClan;
            foreach (var kv in r.CountersStartingWith(LordPrefix))
            {
                if (kv.Value <= 0) continue;
                Hero h = Campaign.Current?.CampaignObjectManager?.Find<Hero>(kv.Key.Substring(LordPrefix.Length));
                if (h != null && h.IsAlive && h.Clan != null && (h.Clan == Clan.PlayerClan || (order != null && h.Clan == order))) list.Add(h);
            }
            return list;
        }

        public static bool IsTurnedLord(Hero hero) => hero != null && Get(LordPrefix + hero.StringId) > 0;

        public static int LordsCounted => TurnedLords().Count;

        public static void OnRescued(int rowanFate)
        {
            Set(KRowanFate, rowanFate);
            SetStep(Freed);
        }
    }
}
