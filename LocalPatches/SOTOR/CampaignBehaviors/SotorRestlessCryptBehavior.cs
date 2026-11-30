using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Helpers;
using SOTOR.AbilitySystem;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Encounters;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Party.PartyComponents;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.ObjectSystem;

namespace SOTOR.CampaignBehaviors
{

    public class SotorRestlessCryptBehavior : CampaignBehaviorBase
    {
        internal static SotorRestlessCryptBehavior Current { get; private set; }

        public SotorRestlessCryptBehavior()
        {
            Current = this;
        }

        internal static int BandsOutCap()
        {
            var m = Campaign.Current.Models.BanditDensityModel;
            int total = m.NumberOfMaximumBanditPartiesInEachHideout + m.NumberOfMaximumBanditPartiesAroundEachHideout;
            return Math.Max(1, total - GarrisonParties());
        }

        private static int GarrisonParties() =>
            Math.Max(2, Campaign.Current.Models.BanditDensityModel.NumberOfMinimumBanditPartiesInAHideoutToInfestIt);

        private const float NightlySpawnShare = 0.1f;
        private const int GarrisonMin = 12;
        private const int GarrisonMax = 30;
        private const float TakeLossShare = 0.6f;

        internal const int GarrisonGrowMax = 150;
        internal const int BarrowFirstWave = 60;
        internal const int BarrowBossWave = 45;
        private const int ReturnHomeAt = 36;
        private const int UpgradeOnePer = 15;
        private const float HomeGiveUpDays = 2f;

        internal const string OwnScene = "native";
        internal const string RuinScene = "Ruins_of_Erandel";
        private const int RuinOneIn = 3;
        private static readonly string[] CryptScenes = { OwnScene, RuinScene };
        internal const string QuestScene = "battanian_burial_mound";

        private static string PickScene() => MBRandom.RandomInt(RuinOneIn) == 0 ? RuinScene : OwnScene;

        private sealed class Crypt
        {
            public string HideoutId;
            public string OriginalCulture;
            public string Scene;
            public double LastSpawnHours;

            public int Souls;

            public bool Quest;
        }

        private readonly List<Crypt> _crypts = new List<Crypt>();
        private string _save = "";

        private readonly Dictionary<string, string> _heading = new Dictionary<string, string>();
        private readonly Dictionary<string, double> _headingSince = new Dictionary<string, double>();
        private const float HeadingDays = 3f;

        private readonly List<KeyValuePair<MobileParty, Settlement>> _arrivals = new List<KeyValuePair<MobileParty, Settlement>>();

        private readonly List<KeyValuePair<MobileParty, Settlement>> _homecomings = new List<KeyValuePair<MobileParty, Settlement>>();

        private readonly Dictionary<string, double> _goingHome = new Dictionary<string, double>();

        private readonly Dictionary<string, TroopRoster> _reserve = new Dictionary<string, TroopRoster>();

        private const int ClaimAtLeast = GarrisonMin + 10;

        private readonly Dictionary<string, KeyValuePair<string, double>> _refused = new Dictionary<string, KeyValuePair<string, double>>();

        private bool _warned;

        public override void RegisterEvents()
        {
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, OnSessionLaunched);
            CampaignEvents.HourlyTickPartyEvent.AddNonSerializedListener(this, HourlyTickParty);
            CampaignEvents.HourlyTickEvent.AddNonSerializedListener(this, HourlyTick);
            CampaignEvents.OnHideoutDeactivatedEvent.AddNonSerializedListener(this, OnHideoutDeactivated);
            CampaignEvents.SettlementEntered.AddNonSerializedListener(this, OnSettlementEntered);
            CampaignEvents.DailyTickEvent.AddNonSerializedListener(this, DailyTick);
        }

        public override void SyncData(IDataStore dataStore)
        {
            if (dataStore.IsSaving) _save = Encode();
            dataStore.SyncData("_sotorRestlessCrypts", ref _save);
            if (dataStore.IsLoading) Decode(_save);
        }

        private static bool Enabled =>
            SotorSettings.RestlessDeadCrypts && SotorSettings.EnableRestlessDead && SotorSettings.EnableSkeletonArmies;

        public static bool BarrowsOn => Enabled;
        public static int BarrowCount => Current?._crypts.Count ?? 0;
        public static bool CanMakeBarrows => Current != null && SotorRestlessDeadBehavior.RestlessClan != null && SotorRogueNecromancer.Troop != null;

        internal static Settlement MakeQuestBarrow(string at, out string report)
        {
            report = "The crypt behaviour is not running.";
            var me = Current;
            if (me == null) return null;
            report = me.MakeCryptNearPlayer(at, true);
            foreach (Crypt c in me._crypts)
            {
                if (c.Quest) return Settlement.Find(c.HideoutId);
            }
            return null;
        }

        internal static List<Settlement> StandingBarrows()
        {
            var list = new List<Settlement>();
            var me = Current;
            if (me == null) return list;
            foreach (Crypt c in me._crypts)
            {
                if (c.Quest) continue;
                Settlement s = Settlement.Find(c.HideoutId);
                if (s != null && s.IsHideout && !SotorMythicHooks.IsSanctum(s)) list.Add(s);
            }
            return list;
        }

        internal static Settlement MakeBarrowAnywhere(Func<Settlement, bool> usable, out string report)
        {
            report = "The crypt behaviour is not running.";
            var me = Current;
            if (me == null || MobileParty.MainParty == null) return null;
            var free = new List<Settlement>();
            foreach (Hideout h in Hideout.All)
            {
                Settlement s = h?.Settlement;
                if (s != null && me.CanTarget(s, out bool _)) free.Add(s);
            }
            report = "No hideout could be claimed (all taken, a Fourberie base, or someone inside).";
            for (int tries = 0; tries < 5 && free.Count > 0; tries++)
            {
                int i = MBRandom.RandomInt(free.Count);
                Settlement s = free[i];
                free.RemoveAt(i);
                if (usable != null && !usable(s)) { tries--; continue; }
                report = me.MakeCryptNearPlayer(s.StringId, false, true);
                if (me.Find(s) != null) return s;
            }
            return null;
        }

        private Crypt Find(Settlement s)
        {
            if (s == null) return null;
            foreach (Crypt c in _crypts)
            {
                if (c.HideoutId == s.StringId) return c;
            }
            return null;
        }

        public static bool IsCrypt(Settlement s) => Current?.Find(s) != null;

        internal static bool IsBarrowFightNow
        {
            get
            {
                if (Campaign.Current == null || Current == null) return false;
                Settlement s = FightSettlement();
                return s != null && Current.Find(s) != null;
            }
        }

        internal static Settlement FightSettlement()
        {
            Settlement s = Settlement.CurrentSettlement;
            if (s != null && s.IsHideout) return s;
            s = MobileParty.MainParty?.MapEvent?.MapEventSettlement;
            return s != null && s.IsHideout ? s : null;
        }

        internal static bool IsHeading(MobileParty band) => band != null && Current != null && Current._heading.ContainsKey(band.StringId);

        public static string SceneFor(Settlement s)
        {
            Crypt c = Current?.Find(s);
            if (c == null || string.IsNullOrEmpty(c.Scene)) return null;

            if (c.Quest && c.Scene != QuestScene)
            {
                SotorLog.Info($"Barrows: {s.StringId} is the quest's barrow; its raid scene {c.Scene} becomes {QuestScene}.");
                c.Scene = QuestScene;
            }

            if (!c.Quest && Array.IndexOf(CryptScenes, c.Scene) < 0)
            {
                string old = c.Scene;
                c.Scene = PickScene();
                SotorLog.Info($"Barrows: {s.StringId}'s raid scene {old} is out of the rotation; it uses {c.Scene} now.");
            }
            return c.Scene == OwnScene ? null : c.Scene;
        }

        private static CultureObject SkeletonCulture => MBObjectManager.Instance?.GetObject<CultureObject>(SkeletonUpkeep.SkeletonCultureId);

        private const string BarrowNameId = "sotor_barrow_name";

        private static bool IsOurName(TextObject name) =>
            !TextObject.IsNullOrEmpty(name) && name.Value == SotorText.GetObject(BarrowNameId).Value;

        private static void NameBarrow(Settlement s)
        {
            TextObject current = s?.Party?.CustomName;
            if (s?.Party == null || (!TextObject.IsNullOrEmpty(current) && !IsOurName(current))) return;
            s.Party.SetCustomName(SotorText.GetObject(BarrowNameId));
            s.Party.SetVisualAsDirty();
        }

        private static void UnnameBarrow(Settlement s)
        {
            if (s?.Party == null || !IsOurName(s.Party.CustomName)) return;
            s.Party.SetCustomName(null);
            s.Party.SetVisualAsDirty();
        }

        internal static CharacterObject QuestBoss(Settlement s) =>
            s == null ? null : SotorMythicHooks.Ask(() => SotorMythicHooks.BarrowBossOverride(s), null);

        internal static bool HasHealthyNecromancerInside(Settlement s)
        {
            CharacterObject necro = SotorRogueNecromancer.Troop;
            Clan clan = SotorRestlessDeadBehavior.RestlessClan;
            if (s == null || necro == null || clan == null) return false;

            if (QuestBoss(s) != null) return true;
            foreach (MobileParty p in s.Parties)
            {
                if (p.ActualClan != clan) continue;
                int idx = p.MemberRoster.FindIndexOfTroop(necro);
                if (idx < 0) continue;
                TroopRosterElement e = p.MemberRoster.GetElementCopyAtIndex(idx);
                if (e.Number - e.WoundedNumber > 0) return true;
            }
            return false;
        }

        internal static void EnsureNecromancerInside(Settlement s)
        {
            CharacterObject necro = SotorRogueNecromancer.Troop;
            Clan clan = SotorRestlessDeadBehavior.RestlessClan;
            if (s == null || necro == null || clan == null || Current?.Find(s) == null) return;

            if (QuestBoss(s) != null) return;
            if (HasHealthyNecromancerInside(s)) return;
            MobileParty biggest = null;
            foreach (MobileParty p in s.Parties)
            {
                if (p.ActualClan != clan) continue;
                int idx = p.MemberRoster.FindIndexOfTroop(necro);
                if (idx >= 0)
                {
                    TroopRosterElement e = p.MemberRoster.GetElementCopyAtIndex(idx);
                    p.MemberRoster.AddToCounts(necro, 0, false, -e.WoundedNumber);
                    SotorLog.Info($"Barrows: the Necromancer of {s.StringId} rises from his wounds to meet the raid.");
                    return;
                }
                if (biggest == null || p.MemberRoster.TotalManCount > biggest.MemberRoster.TotalManCount) biggest = p;
            }
            if (biggest == null) return;
            biggest.MemberRoster.AddToCounts(necro, 1, true);
            SotorLog.Info($"Barrows: {s.StringId} had no Necromancer before the raid; a new one takes the dead one's place.");
        }

        internal static int SendAwayNecromancers(Settlement s)
        {
            CharacterObject necro = SotorRogueNecromancer.Troop;
            Clan clan = SotorRestlessDeadBehavior.RestlessClan;
            if (s == null || necro == null || clan == null) return 0;
            int gone = 0;
            foreach (MobileParty p in s.Parties)
            {
                if (p.ActualClan != clan) continue;
                int idx = p.MemberRoster.FindIndexOfTroop(necro);
                int n = idx < 0 ? 0 : p.MemberRoster.GetElementCopyAtIndex(idx).Number;
                if (n <= 0) continue;
                p.MemberRoster.AddToCounts(necro, -n);
                gone += n;
            }
            if (gone > 0) SotorLog.Info($"Barrows: {gone} Necromancer(s) left the barrow {s.StringId}; a quest's own boss holds it.");
            return gone;
        }

        internal static Settlement ExistingQuestBarrow()
        {
            var me = Current;
            if (me == null) return null;
            foreach (Crypt c in me._crypts)
            {
                if (!c.Quest) continue;
                Settlement s = Settlement.Find(c.HideoutId);
                if (s != null && s.IsHideout && !SotorMythicHooks.IsSanctum(s)) return s;
            }
            return null;
        }

        private static int OurPartiesInside(Settlement s)
        {
            Clan clan = SotorRestlessDeadBehavior.RestlessClan;
            int n = 0;
            if (s == null || clan == null) return 0;
            foreach (MobileParty p in s.Parties)
            {
                if (p.ActualClan == clan) n++;
            }
            return n;
        }

        private void OnSessionLaunched(CampaignGameStarter starter)
        {
            SotorCryptPatches.Ensure();
            try
            {
                SotorBarrowBossDialog.AddDialogs(starter);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Barrows: the boss lines could not be added ({ex.GetType().Name}): {ex.Message}");
            }
            try
            {
                CultureObject skeleton = SkeletonCulture;
                foreach (Crypt c in _crypts.ToArray())
                {
                    Settlement s = Settlement.Find(c.HideoutId);
                    if (s == null || !s.IsHideout || OurPartiesInside(s) == 0)
                    {
                        Release(c, s, "its garrison is gone");
                        continue;
                    }
                    if (skeleton != null) s.Culture = skeleton;
                    NameBarrow(s);
                }
                if (_crypts.Count > 0) SotorLog.Info($"Barrows: {_crypts.Count} held ({Describe()}).");
            }
            catch (Exception ex)
            {
                WarnOnce("session start", ex);
            }
        }

        private void OnHideoutDeactivated(Settlement hideout)
        {
            try
            {
                Crypt c = Find(hideout);
                if (c != null) Release(c, hideout, "it emptied (raided, or its garrison gone)");
            }
            catch (Exception ex)
            {
                WarnOnce("hideout deactivated", ex);
            }
        }

        private void Release(Crypt c, Settlement s, string why)
        {
            _crypts.Remove(c);
            UnnameBarrow(s);
            if (s != null && !string.IsNullOrEmpty(c.OriginalCulture))
            {
                CultureObject original = MBObjectManager.Instance.GetObject<CultureObject>(c.OriginalCulture);
                if (original != null) s.Culture = original;
            }
            SotorLog.Info($"Barrows: the barrow at {s?.Name?.ToString() ?? c.HideoutId} fell: {why}; its culture is {c.OriginalCulture} again.");
        }

        private void HourlyTickParty(MobileParty band)
        {
            try
            {
                if (!Enabled || band == null || !band.IsActive || band.MapEvent != null || band.CurrentSettlement != null) return;
                if (SotorRestlessDeadBehavior.IsCryptBand(band))
                {
                    SendHome(band);
                    return;
                }
                if (!SotorRestlessDeadBehavior.IsRestlessDead(band) || !SotorRestlessDeadBehavior.HasRogueNecromancer(band)) return;
                if (SotorRestlessDeadBehavior.IsYoung(band) || band.MemberRoster.TotalManCount < ClaimAtLeast) return;

                if (_heading.TryGetValue(band.StringId, out string target))
                {
                    Settlement s = Settlement.Find(target);
                    if (s == null || !CanTarget(s, out bool _))
                    {
                        StopHeading(band);
                        return;
                    }
                    float arrive = Campaign.Current.EstimatedAverageBanditPartySpeed;
                    if (band.Position.Distance(s.GatePosition) <= arrive)
                    {

                        StopHeading(band);
                        _arrivals.Add(new KeyValuePair<MobileParty, Settlement>(band, s));
                        return;
                    }
                    if (_headingSince.TryGetValue(band.StringId, out double since)
                        && CampaignTime.Now.ToHours - since > HeadingDays * CampaignTime.HoursInDay)
                    {
                        StopHeading(band);
                        _refused[band.StringId] = new KeyValuePair<string, double>(s.StringId, CampaignTime.Now.ToHours);
                        SotorLog.Info($"Barrows: {band.StringId} gave up on reaching {s.Name}.");
                        return;
                    }

                    band.SetMovePatrolAroundPoint(s.GatePosition, MobileParty.NavigationType.Default);
                    return;
                }

                Settlement pick = PickHideout(band, out bool occupied);
                if (pick == null) return;
                _heading[band.StringId] = pick.StringId;
                _headingSince[band.StringId] = CampaignTime.Now.ToHours;
                band.SetMovePatrolAroundPoint(pick.GatePosition, MobileParty.NavigationType.Default);
                SotorLog.Info($"Barrows: {band.StringId} ({band.MemberRoster.TotalManCount} men) makes for the hideout {pick.Name} "
                              + (occupied ? "to take it from the bandits inside." : "to claim it."));
            }
            catch (Exception ex)
            {
                WarnOnce("hourly check", ex);
            }
        }

        private void StopHeading(MobileParty band)
        {
            _heading.Remove(band.StringId);
            _headingSince.Remove(band.StringId);
        }

        private Settlement PickHideout(MobileParty band, out bool occupied)
        {
            occupied = false;
            float reach = Campaign.Current.EstimatedAverageBanditPartySpeed * CampaignTime.HoursInDay;
            float ours = band.Party.EstimatedStrength;
            Settlement best = null;
            float bestD = float.MaxValue;
            bool bestOccupied = false;
            foreach (Hideout h in Hideout.All)
            {
                Settlement s = h?.Settlement;
                if (s == null) continue;
                float d = s.Position.Distance(band.Position);
                if (d > reach || d >= bestD) continue;
                if (!CanTarget(s, out bool full)) continue;
                if (WasRefused(band, s)) continue;
                if (full && ours < DefendersStrength(s) * SotorRestlessDeadPatches.AttackAtStrength) continue;
                best = s;
                bestD = d;
                bestOccupied = full;
            }
            occupied = bestOccupied;
            return best;
        }

        internal static bool CanClaim(Settlement s) => Current != null && Current.CanTarget(s, out bool _);

        private bool CanTarget(Settlement s, out bool occupied)
        {
            occupied = false;
            if (s == null || !s.IsHideout || Find(s) != null || IsFourberieBase(s)) return false;

            if (SotorMythicHooks.IsSanctum(s)) return false;
            if (MobileParty.MainParty?.CurrentSettlement == s) return false;
            foreach (MobileParty p in s.Parties)
            {
                if (p == MobileParty.MainParty || p.IsCurrentlyUsedByAQuest) return false;
                if (p.IsBandit || p.IsBanditBossParty)
                {
                    if (p.ActualClan == SotorRestlessDeadBehavior.RestlessClan) return false;
                    occupied = true;
                }
                else
                {
                    return false;
                }
            }
            if (!occupied) occupied = Defenders(s).Count > 0;
            return true;
        }

        private static List<MobileParty> Defenders(Settlement s)
        {
            var list = new List<MobileParty>();
            foreach (MobileParty p in s.Parties)
            {
                if (p.IsBandit || p.IsBanditBossParty) list.Add(p);
            }
            foreach (MobileParty p in MobileParty.AllBanditParties)
            {
                if (LivesAroundIt(p, s) && p.MapEvent == null) list.Add(p);
            }
            return list;
        }

        private static bool LivesAroundIt(MobileParty p, Settlement s)
            => p != null && p.IsActive && p.IsBandit && p.HomeSettlement == s && p.CurrentSettlement == null
               && p.ActualClan != null && p.ActualClan.IsBanditFaction && p.ActualClan != SotorRestlessDeadBehavior.RestlessClan
               && !p.IsCurrentlyUsedByAQuest;

        private static float DefendersStrength(Settlement s)
        {
            float total = 0f;
            foreach (MobileParty p in Defenders(s)) total += p.Party.EstimatedStrength;
            return total;
        }

        private bool WasRefused(MobileParty band, Settlement s)
        {
            if (!_refused.TryGetValue(band.StringId, out var r)) return false;
            if (r.Key != s.StringId) return false;
            if (CampaignTime.Now.ToHours - r.Value < 3 * CampaignTime.HoursInDay) return true;
            _refused.Remove(band.StringId);
            return false;
        }

        private void Arrive(MobileParty band, Settlement s)
        {
            if (!CanTarget(s, out bool occupied)) return;
            if (occupied && !Take(band, s)) return;
            Claim(band, s);
        }

        private bool Take(MobileParty band, Settlement s)
        {
            float ours = band.Party.EstimatedStrength;
            float theirs = DefendersStrength(s);
            if (theirs <= 0f) return true;
            if (ours < theirs * SotorRestlessDeadPatches.AttackAtStrength)
            {
                _refused[band.StringId] = new KeyValuePair<string, double>(s.StringId, CampaignTime.Now.ToHours);
                SotorLog.Info($"Barrows: {band.StringId} reached {s.Name} but the bandits inside are too strong now "
                              + $"({ours:0} vs {theirs:0}); it turns away.");
                return false;
            }

            List<MobileParty> defenders = Defenders(s);
            var dead = new List<CharacterObject>();
            int enemyMen = 0;
            int outside = 0;
            foreach (MobileParty p in defenders)
            {
                if (p.CurrentSettlement != s) outside++;
                foreach (TroopRosterElement e in p.MemberRoster.GetTroopRoster())
                {
                    if (e.Character == null || e.Character.IsHero || e.Number <= 0) continue;
                    enemyMen += e.Number;
                    if (SkeletonUpkeep.IsSkeletonChar(e.Character)) continue;
                    for (int i = 0; i < e.Number; i++) dead.Add(e.Character);
                }
            }

            int men = band.MemberRoster.TotalManCount;
            int loss = (int)Math.Round(enemyMen * TakeLossShare * (theirs / Math.Max(1f, ours)));
            loss = Math.Max(0, Math.Min(loss, men - ClaimAtLeast));
            if (loss > 0)
            {
                CharacterObject necro = SotorRogueNecromancer.Troop;
                int necros = SotorRestlessDeadBehavior.NecromancerCountOf(band);
                if (necros > 0) band.MemberRoster.AddToCounts(necro, -necros);
                band.MemberRoster.RemoveNumberOfNonHeroTroopsRandomly(loss);
                if (necros > 0) band.MemberRoster.AddToCounts(necro, necros);
            }

            foreach (MobileParty p in defenders) DestroyPartyAction.Apply(band.Party, p);

            int risen = 0;
            float chance = SotorRestlessDeadBehavior.RiseChanceNow;
            foreach (CharacterObject _ in dead)
            {
                if (MBRandom.RandomFloat < chance) risen++;
            }
            risen = Math.Min(risen, SotorRestlessDeadBehavior.MaxBand - band.MemberRoster.TotalManCount);
            string rose = "none";
            if (risen > 0)
            {
                var picks = SotorRaisedSkeletonPicker.Pick(dead, risen, 1);
                foreach (var kv in picks) band.MemberRoster.AddToCounts(kv.Key, kv.Value);
                rose = SotorRaisedSkeletonPicker.Describe(picks);
            }
            SotorRestlessDeadBehavior.SortBand(band);
            SotorLog.Info($"Barrows: {band.StringId} took {s.Name}: {defenders.Count} bandit party(ies) ({outside} from around it), {enemyMen} men destroyed "
                          + $"({ours:0} vs {theirs:0}); it lost {loss}, and {risen} of the slain rose: {rose}.");
            return true;
        }

        private void Claim(MobileParty band, Settlement s)
        {
            Clan clan = SotorRestlessDeadBehavior.RestlessClan;
            CharacterObject necro = SotorRogueNecromancer.Troop;
            CultureObject skeleton = SkeletonCulture;
            if (clan == null || necro == null || skeleton == null || s.Hideout == null) return;
            if (SotorRestlessDeadBehavior.NecromancerCountOf(band) <= 0 || band.MemberRoster.TotalManCount < ClaimAtLeast) return;

            int men = band.MemberRoster.TotalManCount;
            int take = Math.Max(GarrisonMin, Math.Min(GarrisonMax, men / 5));
            take = Math.Min(take, men - 1);
            band.MemberRoster.AddToCounts(necro, -1);
            TroopRoster garrison = band.MemberRoster.RemoveNumberOfNonHeroTroopsRandomly(Math.Max(0, take));
            int parties = GarrisonParties();

            var rosters = new List<TroopRoster>();
            for (int i = 0; i < parties; i++) rosters.Add(TroopRoster.CreateDummyTroopRoster());
            rosters[0].AddToCounts(necro, 1);
            int k = 0;
            foreach (TroopRosterElement e in garrison.GetTroopRoster())
            {
                for (int i = 0; i < e.Number; i++)
                {
                    rosters[k % parties].AddToCounts(e.Character, 1);
                    k++;
                }
            }
            for (int i = 1; i < parties; i++)
            {

                CharacterObject filler = MBObjectManager.Instance.GetObject<CharacterObject>(SotorRaisedSkeletonPicker.BaseSkeletonId);
                if (rosters[i].TotalManCount == 0 && filler != null) rosters[i].AddToCounts(filler, 1);
            }

            string originalCulture = s.Culture?.StringId;
            s.Culture = skeleton;
            int placed = 0;
            MobileParty keeper = null;
            foreach (TroopRoster r in rosters)
            {
                try
                {
                    MobileParty p = MakeCryptParty(clan, s, r);
                    if (p == null) continue;
                    EnterSettlementAction.ApplyForParty(p, s);
                    p.Ai.DisableAi();
                    placed += p.MemberRoster.TotalManCount;
                    if (keeper == null) keeper = p;
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Barrows: a garrison party at {s.Name} could not be made ({ex.GetType().Name}): {ex.Message}");
                }
            }
            if (placed == 0)
            {

                if (!string.IsNullOrEmpty(originalCulture))
                {
                    CultureObject original = MBObjectManager.Instance.GetObject<CultureObject>(originalCulture);
                    if (original != null) s.Culture = original;
                }
                band.MemberRoster.Add(garrison);
                band.MemberRoster.AddToCounts(necro, 1);
                SotorLog.Warn($"Barrows: {band.StringId} could not garrison {s.Name}; no barrow made.");
                return;
            }

            string hideoutName = s.Name?.ToString();
            NameBarrow(s);
            var crypt = new Crypt
            {
                HideoutId = s.StringId,
                OriginalCulture = originalCulture,
                Scene = PickScene(),
                LastSpawnHours = CampaignTime.Now.ToHours,
            };
            _crypts.Add(crypt);
            string bandId = band.StringId;
            string settled = Settle(band, s, clan, keeper);
            SotorLog.Info($"Barrows: {bandId} claimed {hideoutName} ({s.StringId}) as a barrow: the Rogue Necromancer and {placed - 1} dead "
                          + $"stay inside in {parties} parties (was {originalCulture}; raid scene {crypt.Scene}); {settled}.");
        }

        private const int BarrowBandMaxDefault = 50;

        private static int BarrowBandMax()
        {
            int at = SotorRestlessDeadBehavior.NecromancerAtNow;
            return at > 0 ? Math.Max(1, Math.Min(BarrowBandMaxDefault, at / 2)) : BarrowBandMaxDefault;
        }

        private static string Settle(MobileParty band, Settlement s, Clan clan, MobileParty keeper)
        {
            int slots = Math.Max(0, BandsOutCap() - BandsOut(s, clan));
            int per = BarrowBandMax();
            int men = band.MemberRoster.TotalManCount;
            int bands = men <= 0 ? 0 : Math.Min(slots, (men + per - 1) / per);
            int gold = band.PartyTradeGold;
            int made = 0, sent = 0;
            for (int i = 0; i < bands; i++)
            {
                int left = band.MemberRoster.TotalManCount;
                int share = Math.Min(per, (left + (bands - i) - 1) / (bands - i));
                if (share <= 0) break;
                TroopRoster troops = band.MemberRoster.RemoveNumberOfNonHeroTroopsRandomly(share);
                if (troops.TotalManCount == 0) break;
                MobileParty b = SotorRestlessDeadBehavior.CreateBand(s, HauntSpot(s), troops, Math.Max(1, gold / bands));
                if (b == null)
                {
                    band.MemberRoster.Add(troops);
                    break;
                }
                made++;
                sent += troops.TotalManCount;
            }

            int heroes = 0, regulars = 0;
            if (keeper != null && keeper.IsActive)
            {
                foreach (TroopRosterElement e in band.PrisonRoster.GetTroopRoster())
                {
                    if (e.Character?.HeroObject == null) continue;
                    TransferPrisonerAction.Apply(e.Character, band.Party, keeper.Party);
                    heroes++;
                }
                regulars = band.PrisonRoster.TotalManCount;
                keeper.PrisonRoster.Add(band.PrisonRoster);
            }

            int joined = 0;
            List<MobileParty> garrison = GarrisonOf(s);
            int room = GarrisonGrowMax - MenIn(garrison);
            if (garrison.Count > 0 && room > 0 && band.MemberRoster.TotalManCount > 0)
            {
                TroopRoster extra = band.MemberRoster.RemoveNumberOfNonHeroTroopsRandomly(Math.Min(room, band.MemberRoster.TotalManCount));
                joined = extra.TotalManCount;
                Smallest(garrison).MemberRoster.Add(extra);
            }
            int rest = band.MemberRoster.TotalManCount;
            DestroyPartyAction.Apply(null, band);
            return $"the band is gone: {sent} went out as {made} band(s) of Barrow Dead, {joined} more joined the garrison, "
                   + $"{rest} lay down in the barrow, {heroes} lord(s) and {regulars} other prisoner(s) are held inside";
        }

        private static MobileParty MakeCryptParty(Clan clan, Settlement s, TroopRoster troops)
        {
            MobileParty p = BanditPartyComponent.CreateBanditParty(clan.StringId + "_1", clan, s.Hideout, false,
                clan.DefaultPartyTemplate, s.GatePosition);
            if (p == null) return null;
            p.MemberRoster.Clear();
            p.MemberRoster.Add(troops);
            p.ActualClan = clan;
            p.Aggressiveness = 0f;
            p.Party.SetVisualAsDirty();
            SotorRestlessDeadBehavior.SortBand(p);
            return p;
        }

        private static List<MobileParty> GarrisonOf(Settlement s)
        {
            var list = new List<MobileParty>();
            Clan clan = SotorRestlessDeadBehavior.RestlessClan;
            if (s == null || clan == null) return list;
            foreach (MobileParty p in s.Parties)
            {
                if (p.ActualClan == clan && p.IsActive && p.Ai.IsDisabled) list.Add(p);
            }
            return list;
        }

        private static int MenIn(List<MobileParty> parties)
        {
            int n = 0;
            foreach (MobileParty p in parties) n += p.MemberRoster.TotalManCount;
            return n;
        }

        private static MobileParty Smallest(List<MobileParty> parties)
        {
            MobileParty best = null;
            foreach (MobileParty p in parties)
            {
                if (best == null || p.MemberRoster.TotalManCount < best.MemberRoster.TotalManCount) best = p;
            }
            return best;
        }

        private static MobileParty Keeper(List<MobileParty> parties)
        {
            CharacterObject necro = SotorRogueNecromancer.Troop;
            MobileParty biggest = null;
            foreach (MobileParty p in parties)
            {
                if (necro != null && p.MemberRoster.FindIndexOfTroop(necro) >= 0) return p;
                if (biggest == null || p.MemberRoster.TotalManCount > biggest.MemberRoster.TotalManCount) biggest = p;
            }
            return biggest;
        }

        private void OnSettlementEntered(MobileParty party, Settlement s, Hero hero)
        {
            try
            {
                if (party == null || s == null || !s.IsHideout || Find(s) == null) return;
                if (party.ActualClan == null || party.ActualClan != SotorRestlessDeadBehavior.RestlessClan) return;
                _homecomings.Add(new KeyValuePair<MobileParty, Settlement>(party, s));
            }
            catch (Exception ex)
            {
                WarnOnce("settlement entered", ex);
            }
        }

        private void Homecomings()
        {
            if (_homecomings.Count == 0) return;
            var due = _homecomings.ToArray();
            _homecomings.Clear();
            if (!Enabled) return;
            foreach (var kv in due)
            {
                MobileParty band = kv.Key;
                Settlement s = kv.Value;
                if (band == null || !band.IsActive || band.CurrentSettlement != s || band.MapEvent != null) continue;
                if (band.Ai.IsDisabled || Find(s) == null) continue;
                Homecoming(band, s);
            }
        }

        private void Homecoming(MobileParty band, Settlement s)
        {
            string id = band.StringId;
            _goingHome.Remove(id);
            List<MobileParty> garrison = GarrisonOf(s);
            if (garrison.Count == 0 || SotorRestlessDeadBehavior.HasRogueNecromancer(band))
            {
                SendBackOut(band, s);
                return;
            }
            int room = GarrisonGrowMax - MenIn(garrison);
            int men = band.MemberRoster.TotalManCount;
            int moved = 0;
            if (room > 0)
            {
                TroopRoster troops = band.MemberRoster.RemoveNumberOfNonHeroTroopsRandomly(Math.Min(room, men));
                moved = troops.TotalManCount;
                Smallest(garrison).MemberRoster.Add(troops);
            }
            MobileParty keeper = Keeper(garrison);
            int prisoners = 0;
            if (keeper != null && band.PrisonRoster.TotalManCount > 0)
            {
                foreach (TroopRosterElement e in band.PrisonRoster.GetTroopRoster())
                {
                    if (e.Character?.HeroObject != null) TransferPrisonerAction.Apply(e.Character, band.Party, keeper.Party);
                }
                prisoners = band.PrisonRoster.TotalManCount;
                keeper.PrisonRoster.Add(band.PrisonRoster);
                band.PrisonRoster.Clear();
            }
            if (band.PartyTradeGold > 0)
            {
                s.SettlementComponent?.ChangeGold(band.PartyTradeGold);
                band.PartyTradeGold = 0;
            }
            int left = band.MemberRoster.TotalManCount;
            if (left == 0) DestroyPartyAction.Apply(null, band);
            else SendBackOut(band, s);
            SotorLog.Info($"Barrows: {id} came home to the barrow at {s.StringId}: {moved} joined the garrison "
                          + $"(now {MenIn(GarrisonOf(s))}), {prisoners} prisoner(s) handed over"
                          + (left > 0 ? $", {left} walk back out (the barrow is full)." : "."));
        }

        private static void SendBackOut(MobileParty band, Settlement s)
        {
            LeaveSettlementAction.ApplyForParty(band);
            band.SetMovePatrolAroundPoint(HauntSpot(s), MobileParty.NavigationType.Default);
        }

        private void SendHome(MobileParty band)
        {
            if (!SotorRestlessDeadBehavior.IsCryptBand(band) || band.MapEvent != null || band.CurrentSettlement != null) return;
            Settlement home = band.HomeSettlement;
            if (home == null || Find(home) == null) return;
            string id = band.StringId;
            double now = CampaignTime.Now.ToHours;
            if (_goingHome.TryGetValue(id, out double since))
            {
                if (now - since > HomeGiveUpDays * CampaignTime.HoursInDay)
                {
                    _goingHome.Remove(id);
                    band.SetMovePatrolAroundPoint(HauntSpot(home), MobileParty.NavigationType.Default);
                    return;
                }
                band.SetMoveGoToSettlement(home, MobileParty.NavigationType.Default, false);
                return;
            }
            bool laden = band.PrisonRoster.TotalManCount > 0 || band.MemberRoster.TotalManCount >= ReturnHomeAt;
            if (!laden || MenIn(GarrisonOf(home)) >= GarrisonGrowMax) return;
            _goingHome[id] = now;
            band.SetMoveGoToSettlement(home, MobileParty.NavigationType.Default, false);
            SotorLog.Info($"Barrows: {id} ({band.MemberRoster.TotalManCount} men, {band.PrisonRoster.TotalManCount} prisoner(s)) "
                          + $"heads home to the barrow at {home.StringId}.");
        }

        private const int SoulsPerSpirit = 30;
        private const int SpiritWraithFrom = 60;
        private const int SpiritEliteFrom = 120;
        private const int SpiritPerGarrison = 15;
        private const int SpiritCap = 8;

        private static readonly string[] LesserSpiritIds = { SotorSpectralDead.SpiritHostId, SotorSpectralDead.SpiritHostId };
        private static readonly string[] SpiritIds = { "sotor_cairn_wraith", "sotor_hex_wraith" };
        private static readonly string[] EliteSpiritIds = { "sotor_crypt_wraith", "sotor_hell_wraith" };

        internal static void AddSouls(MobileParty killer, int count)
        {
            var self = Current;
            if (self == null || killer == null || count <= 0) return;
            Settlement home = killer.CurrentSettlement != null && killer.CurrentSettlement.IsHideout ? killer.CurrentSettlement : killer.HomeSettlement;
            Crypt c = self.Find(home);
            if (c == null) return;
            c.Souls += count;
            SotorLog.Debug($"Barrows: {count} soul(s) to the barrow at {home.StringId} ({c.Souls} banked).");
        }

        internal static bool IsSpirit(CharacterObject troop)
        {
            if (troop == null) return false;
            string id = troop.StringId;
            return Array.IndexOf(LesserSpiritIds, id) >= 0 || Array.IndexOf(SpiritIds, id) >= 0 || Array.IndexOf(EliteSpiritIds, id) >= 0;
        }

        private static int SpiritsIn(List<MobileParty> garrison)
        {
            int n = 0;
            foreach (MobileParty p in garrison)
            {
                foreach (TroopRosterElement e in p.MemberRoster.GetTroopRoster())
                {
                    if (IsSpirit(e.Character)) n += e.Number;
                }
            }
            return n;
        }

        private void RaiseSpirits(Crypt c, Settlement s, List<MobileParty> garrison, int men)
        {
            if (c.Souls < SoulsPerSpirit) return;
            int room = Math.Min(SpiritCap, men / SpiritPerGarrison) - SpiritsIn(garrison);
            if (room <= 0) return;
            var raised = new List<string>();
            while (c.Souls >= SoulsPerSpirit && room > 0)
            {
                string[] pool = c.Souls >= SpiritEliteFrom ? EliteSpiritIds : c.Souls >= SpiritWraithFrom ? SpiritIds : LesserSpiritIds;
                string id = MBRandom.RandomInt(3) == 0 ? pool[1] : pool[0];
                CharacterObject spirit = MBObjectManager.Instance.GetObject<CharacterObject>(id);
                if (spirit == null) break;
                Smallest(garrison).MemberRoster.AddToCounts(spirit, 1);
                c.Souls -= SoulsPerSpirit;
                room--;
                raised.Add(spirit.Name.ToString());
            }
            if (raised.Count > 0)
            {
                SotorLog.Info($"Barrows: the barrow at {s.StringId} raised {string.Join(", ", raised)} from its souls ({c.Souls} left).");
            }
        }

        private void DailyTick()
        {
            try
            {
                if (!Enabled || _crypts.Count == 0) return;
                CharacterObject necro = SotorRogueNecromancer.Troop;
                CharacterObject fresh = MBObjectManager.Instance.GetObject<CharacterObject>(SotorRaisedSkeletonPicker.BaseSkeletonId);
                foreach (Crypt c in _crypts)
                {
                    Settlement s = Settlement.Find(c.HideoutId);
                    if (s == null || s.Party?.MapEvent != null) continue;
                    List<MobileParty> garrison = GarrisonOf(s);
                    if (garrison.Count == 0) continue;
                    int men = MenIn(garrison);
                    if (fresh != null && men < GarrisonGrowMax)
                    {
                        Smallest(garrison).MemberRoster.AddToCounts(fresh, 1);
                        men++;
                    }
                    int ups = Math.Max(1, men / UpgradeOnePer);
                    int done = 0;
                    for (int i = 0; i < ups * 3 && done < ups; i++)
                    {
                        MobileParty p = garrison[MBRandom.RandomInt(garrison.Count)];
                        if (Harden(p, necro)) done++;
                    }
                    if (done > 0) SotorLog.Debug($"Barrows: {done} of the dead in the barrow at {s.StringId} grew stronger ({men} in all).");
                    RaiseSpirits(c, s, garrison, men);
                }
            }
            catch (Exception ex)
            {
                WarnOnce("daily growth", ex);
            }
        }

        private static bool Harden(MobileParty p, CharacterObject necro)
        {
            var candidates = new List<TroopRosterElement>();
            foreach (TroopRosterElement e in p.MemberRoster.GetTroopRoster())
            {
                CharacterObject c = e.Character;
                if (c == null || c.IsHero || c == necro || e.Number - e.WoundedNumber <= 0) continue;
                if (c.UpgradeTargets == null || c.UpgradeTargets.Length == 0 || !SkeletonUpkeep.IsSkeletonChar(c)) continue;
                candidates.Add(e);
            }
            if (candidates.Count == 0) return false;
            int total = 0;
            foreach (var e in candidates) total += e.Number - e.WoundedNumber;
            int pick = MBRandom.RandomInt(total);
            foreach (var e in candidates)
            {
                pick -= e.Number - e.WoundedNumber;
                if (pick >= 0) continue;
                CharacterObject to = e.Character.UpgradeTargets[MBRandom.RandomInt(e.Character.UpgradeTargets.Length)];
                if (to == null) return false;
                p.MemberRoster.AddToCounts(e.Character, -1);
                p.MemberRoster.AddToCounts(to, 1);
                return true;
            }
            return false;
        }

        internal static void ReserveExcess(Settlement s)
        {
            var self = Current;
            if (self == null || s == null) return;
            CharacterObject necro = SotorRogueNecromancer.Troop;
            List<MobileParty> garrison = GarrisonOf(s);
            int healthy = 0;
            foreach (MobileParty p in s.Parties)
            {
                if (p.IsBandit || p.IsBanditBossParty) healthy += p.MemberRoster.TotalHealthyCount;
            }
            int excess = healthy - (BarrowFirstWave + BarrowBossWave);
            if (excess <= 0 || garrison.Count == 0) return;
            if (!self._reserve.TryGetValue(s.StringId, out TroopRoster held))
            {
                held = TroopRoster.CreateDummyTroopRoster();
                self._reserve[s.StringId] = held;
            }
            int taken = 0;
            for (int guard = 0; taken < excess && guard < 50; guard++)
            {
                MobileParty p = null;
                foreach (MobileParty g in garrison)
                {
                    if (p == null || g.MemberRoster.TotalHealthyCount > p.MemberRoster.TotalHealthyCount) p = g;
                }
                if (p == null) break;
                int necros = necro == null ? 0 : SotorRestlessDeadBehavior.NecromancerCountOf(p);
                if (necros > 0) p.MemberRoster.AddToCounts(necro, -necros);

                var spirits = TroopRoster.CreateDummyTroopRoster();
                foreach (TroopRosterElement e in p.MemberRoster.GetTroopRoster())
                {
                    if (IsSpirit(e.Character) && e.Number > 0) spirits.AddToCounts(e.Character, e.Number, false, e.WoundedNumber);
                }
                foreach (TroopRosterElement e in spirits.GetTroopRoster()) p.MemberRoster.AddToCounts(e.Character, -e.Number, false, -e.WoundedNumber);
                int want = Math.Min(excess - taken, Math.Max(0, p.MemberRoster.TotalHealthyCount - 1));
                TroopRoster out_ = p.MemberRoster.RemoveNumberOfNonHeroTroopsRandomly(want);
                p.MemberRoster.Add(spirits);
                if (necros > 0) p.MemberRoster.AddToCounts(necro, necros, true);
                if (out_.TotalManCount == 0) break;
                held.Add(out_);
                taken += out_.TotalManCount;
            }
            if (taken > 0) SotorLog.Info($"Barrows: the raid on {s.StringId} meets {healthy - taken} of the dead; {taken} more are held back for after.");
        }

        private void RestoreReserves()
        {
            if (_reserve.Count == 0) return;
            foreach (string id in new List<string>(_reserve.Keys))
            {
                Settlement s = Settlement.Find(id);
                if (s != null && s.Party?.MapEvent != null) continue;
                if (MobileParty.MainParty?.CurrentSettlement == s && PlayerEncounter.Current != null) continue;
                TroopRoster held = _reserve[id];
                _reserve.Remove(id);
                List<MobileParty> garrison = Find(s) != null ? GarrisonOf(s) : new List<MobileParty>();
                if (garrison.Count == 0)
                {
                    SotorLog.Info($"Barrows: the {held.TotalManCount} dead held back from the raid on {id} scatter: the barrow fell.");
                    continue;
                }
                Smallest(garrison).MemberRoster.Add(held);
                SotorLog.Info($"Barrows: the {held.TotalManCount} dead held back from the raid on {id} are home again.");
            }
        }

        private void HourlyTick()
        {
            try
            {

                bool on = Enabled;
                if (!on)
                {
                    bool anyOther = false;
                    foreach (Crypt c in _crypts) if (!c.Quest) anyOther = true;
                    if (anyOther) EmptyAllBarrows();
                }
                SettleArrivals();
                Homecomings();
                RestoreReserves();
                if (_crypts.Count == 0) return;
                Clan clan = SotorRestlessDeadBehavior.RestlessClan;
                if (clan == null) return;
                bool night = Campaign.Current.IsNight;
                int cap = BandsOutCap();
                double now = CampaignTime.Now.ToHours;
                foreach (Crypt c in _crypts.ToArray())
                {
                    if (!on && !c.Quest) continue;
                    Settlement s = Settlement.Find(c.HideoutId);
                    if (s == null || OurPartiesInside(s) == 0)
                    {
                        Release(c, s, "its garrison is gone");
                        continue;
                    }
                    DriveOffItsBandits(s);
                    if (!night) continue;
                    int shortfall = cap - BandsOut(s, clan);
                    if (shortfall <= 0) continue;
                    int n = MBRandom.RoundRandomized(shortfall * NightlySpawnShare);
                    for (int i = 0; i < n; i++) SendOutBand(s);
                    if (n > 0) c.LastSpawnHours = now;
                }
            }
            catch (Exception ex)
            {
                WarnOnce("hourly crypt check", ex);
            }
        }

        private void EmptyAllBarrows()
        {
            Clan clan = SotorRestlessDeadBehavior.RestlessClan;
            foreach (Crypt c in _crypts.ToArray())
            {
                if (c.Quest) continue;
                Settlement s = Settlement.Find(c.HideoutId);
                if (s != null && (s.Party?.MapEvent != null || MobileParty.MainParty?.CurrentSettlement == s)) continue;
                int gone = 0;
                if (s != null && clan != null)
                {
                    foreach (MobileParty p in new List<MobileParty>(s.Parties))
                    {
                        if (p.ActualClan != clan) continue;
                        foreach (TroopRosterElement e in p.PrisonRoster.GetTroopRoster())
                        {
                            if (e.Character?.HeroObject != null) EndCaptivityAction.ApplyByEscape(e.Character.HeroObject);
                        }
                        gone += p.MemberRoster.TotalManCount;
                        DestroyPartyAction.Apply(null, p);
                    }
                }
                _reserve.Remove(c.HideoutId);
                if (_crypts.Contains(c)) Release(c, s, $"the undead are switched off; its {gone} dead are gone and it is an empty hideout again");
            }
        }

        private void SettleArrivals()
        {
            if (_arrivals.Count == 0) return;
            var due = _arrivals.ToArray();
            _arrivals.Clear();
            if (!Enabled) return;
            foreach (var kv in due)
            {
                MobileParty band = kv.Key;
                if (band == null || !band.IsActive || band.MapEvent != null || band.CurrentSettlement != null) continue;
                if (!SotorRestlessDeadBehavior.HasRogueNecromancer(band)) continue;
                StopHeading(band);
                Arrive(band, kv.Value);
            }
        }

        private void DriveOffItsBandits(Settlement s)
        {
            List<MobileParty> stray = null;
            foreach (MobileParty p in MobileParty.AllBanditParties)
            {
                if (!LivesAroundIt(p, s) || p.MapEvent != null || p.BanditPartyComponent == null) continue;
                if (stray == null) stray = new List<MobileParty>();
                stray.Add(p);
            }
            if (stray == null) return;
            foreach (MobileParty p in stray)
            {
                Hideout home = NearestHideoutOfItsKind(p, s);
                if (home != null)
                {
                    p.BanditPartyComponent.SetHomeHideout(home);
                    SotorLog.Info($"Barrows: {p.StringId} ({p.ActualClan.StringId}) is driven off from the barrow at {s.StringId} to {home.Settlement.Name}.");
                }
                else
                {
                    SotorLog.Info($"Barrows: {p.StringId} ({p.ActualClan.StringId}) has nowhere to go and scatters from the barrow at {s.StringId}.");
                    DestroyPartyAction.Apply(null, p);
                }
            }
        }

        private Hideout NearestHideoutOfItsKind(MobileParty p, Settlement from)
        {
            Hideout best = null;
            float bestD = float.MaxValue;
            foreach (Hideout h in Hideout.All)
            {
                Settlement s = h?.Settlement;
                if (s == null || s == from || Find(s) != null || s.Culture != p.ActualClan.Culture) continue;
                float d = s.Position.Distance(p.Position);
                if (d < bestD)
                {
                    best = h;
                    bestD = d;
                }
            }
            return best;
        }

        private static int BandsOut(Settlement s, Clan clan)
        {
            int n = 0;
            foreach (WarPartyComponent w in clan.WarPartyComponents)
            {
                MobileParty p = w?.MobileParty;
                if (p != null && p.IsActive && p.HomeSettlement == s && p.CurrentSettlement != s
                    && !SotorRestlessDeadBehavior.HasRogueNecromancer(p)) n++;
            }
            return n;
        }

        private static readonly string[] RisingDead =
        {
            "sotor_skeleton", "sotor_skeleton", "sotor_skeleton", "sotor_skeleton_swordsman", "sotor_skeleton_spearman",
            "sotor_skeleton_archer", "sotor_skeleton_warrior", "sotor_skeleton_guard",
        };

        private static CampaignVec2 HauntSpot(Settlement crypt)
        {
            float quarterDay = Campaign.Current.EstimatedAverageBanditPartySpeed * CampaignTime.HoursInDay / 4f;
            return NavigationHelper.FindReachablePointAroundPosition(crypt.GatePosition, MobileParty.NavigationType.Default,
                quarterDay, quarterDay * 0.25f);
        }

        private static void SendOutBand(Settlement crypt)
        {
            var troops = TroopRoster.CreateDummyTroopRoster();
            List<MobileParty> garrison = GarrisonOf(crypt);
            int men = MenIn(garrison);
            float strength = Math.Max(0f, Math.Min(1f, (men - GarrisonMax) / (float)(GarrisonGrowMax - GarrisonMax)));
            var kinds = new List<CharacterObject>();
            CharacterObject necro = SotorRogueNecromancer.Troop;
            foreach (MobileParty p in garrison)
            {
                foreach (TroopRosterElement e in p.MemberRoster.GetTroopRoster())
                {
                    if (e.Character == null || e.Character.IsHero || e.Character == necro || !SkeletonUpkeep.IsSkeletonChar(e.Character)) continue;
                    for (int k = 0; k < e.Number; k++) kinds.Add(e.Character);
                }
            }
            int n = 12 + MBRandom.RandomInt(13) + (int)Math.Round(12 * strength);
            for (int i = 0; i < n; i++)
            {
                CharacterObject c = kinds.Count > 0 && MBRandom.RandomFloat < 0.6f * strength
                    ? kinds[MBRandom.RandomInt(kinds.Count)]
                    : MBObjectManager.Instance.GetObject<CharacterObject>(RisingDead[MBRandom.RandomInt(RisingDead.Length)]);
                if (c != null) troops.AddToCounts(c, 1);
            }
            if (troops.TotalManCount == 0) return;

            MobileParty band = SotorRestlessDeadBehavior.CreateBand(crypt, HauntSpot(crypt), troops, 0);
            if (band == null) return;
            SotorLog.Info($"Barrows: {band.StringId} ({band.MemberRoster.TotalManCount} Barrow Dead) rose from the barrow at {crypt.Name}.");
        }

        private static FieldInfo _crimeBaseField;
        private static bool _crimeBaseLooked;

        private static bool IsFourberieBase(Settlement s)
        {
            try
            {
                if (!_crimeBaseLooked)
                {
                    _crimeBaseLooked = true;
                    Type t = AccessTools.TypeByName("Fourberie.FourberieBehavior");
                    _crimeBaseField = t?.GetField("_crimeBase", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    if (_crimeBaseField != null) SotorLog.Info("Barrows: Fourberie found; its player base is never claimed.");
                }
                return _crimeBaseField != null && ReferenceEquals(_crimeBaseField.GetValue(null), s);
            }
            catch
            {
                return true;
            }
        }

        internal string MakeCryptNearPlayer(string which = null, bool quest = false, bool dropIfNotTaken = false)
        {
            if (SotorRestlessDeadBehavior.RestlessClan == null) return "No Restless Dead clan in this campaign.";
            CharacterObject necro = SotorRogueNecromancer.Troop;
            if (necro == null) return "Troop sotor_rogue_necromancer is not loaded.";
            Settlement best = null;
            float bestD = float.MaxValue;
            bool named = !string.IsNullOrWhiteSpace(which);
            foreach (Hideout h in Hideout.All)
            {
                Settlement s = h?.Settlement;
                if (s == null) continue;
                if (named && !string.Equals(s.StringId, which, StringComparison.OrdinalIgnoreCase)
                    && (s.Name?.ToString() ?? "").IndexOf(which, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (!CanTarget(s, out bool _)) continue;
                float d = s.Position.Distance(MobileParty.MainParty.Position);
                if (d < bestD)
                {
                    best = s;
                    bestD = d;
                }
            }
            if (best == null)
            {
                return named
                    ? $"No hideout matching '{which}' could be claimed (no such hideout, already a barrow, a Fourberie base, or someone inside)."
                    : "No hideout could be claimed (all taken, a Fourberie base, or someone inside).";
            }

            TroopRoster troops = SotorRestlessDeadConsoleCommand.AverageDead(quest ? 120 : 150, true);
            troops.AddToCounts(necro, 1, true);
            Settlement village = SettlementHelper.FindNearestSettlementToSettlement(best, MobileParty.NavigationType.Default, x => x.IsVillage);
            MobileParty band = SotorRestlessDeadBehavior.CreateBand(village ?? best, best.GatePosition, troops, 200);
            if (band == null) return "The band could not be made.";
            CanTarget(best, out bool occupied);
            string bandName = band.Name?.ToString() ?? band.StringId;
            string hideoutName = best.Name?.ToString() ?? best.StringId;
            Arrive(band, best);
            bool claimed = Find(best) != null;
            if (claimed && quest)
            {
                Find(best).Quest = true;
                Find(best).Scene = QuestScene;
                SotorGameCompat.SpotHideout(best);
                best.IsVisible = true;
                SotorLog.Info($"Barrows: {hideoutName} is Ascension's barrow (made by the quest; kept with its Barrow Dead even with the barrows off); "
                              + $"its garrison: {FortifyQuestBarrow(best)}.");
            }
            else if ((quest || dropIfNotTaken) && band.IsActive)
            {

                DestroyPartyAction.Apply(null, band);
            }
            SotorLog.Info($"Console: make_barrow at {hideoutName} ({(occupied ? "occupied" : "empty")}): {(claimed ? "claimed" : "NOT claimed")}.");
            return claimed
                ? $"{bandName} claimed {hideoutName} as a barrow ({Find(best).Scene}). See the SOTOR log for details."
                : $"{bandName} could not take {hideoutName}; see the SOTOR log.";
        }

        private const int QuestBarrowAgeDays = 14;

        private static string FortifyQuestBarrow(Settlement s)
        {
            try
            {
                List<MobileParty> garrison = GarrisonOf(s);
                if (garrison.Count == 0) return "none to fortify";
                int room = GarrisonGrowMax - MenIn(garrison);
                if (room > 0)
                {
                    int k = 0;
                    foreach (TroopRosterElement e in SotorRestlessDeadConsoleCommand.AverageDead(room, true).GetTroopRoster())
                    {
                        for (int i = 0; i < e.Number; i++) garrison[k++ % garrison.Count].MemberRoster.AddToCounts(e.Character, 1);
                    }
                }
                CharacterObject necro = SotorRogueNecromancer.Troop;
                int men = MenIn(garrison);
                int ups = Math.Max(1, men / UpgradeOnePer) * QuestBarrowAgeDays;
                int done = 0;
                for (int i = 0; i < ups * 3 && done < ups; i++)
                {
                    if (Harden(garrison[MBRandom.RandomInt(garrison.Count)], necro)) done++;
                }
                foreach (MobileParty p in garrison) SotorRestlessDeadBehavior.SortBand(p);
                return $"{men} inside, {done} step(s) hardened ({QuestBarrowAgeDays} days' worth)";
            }
            catch (Exception ex)
            {
                return $"fortifying failed ({ex.GetType().Name}: {ex.Message})";
            }
        }

        internal string ListForConsole()
        {
            string rule = $"(each keeps {BandsOutCap()} band(s) of Barrow Dead out)";
            return _crypts.Count == 0 ? "No barrows " + rule + "." : $"{_crypts.Count} barrow(s) {rule}: {Describe()}";
        }

        private string Describe()
        {
            var names = new List<string>();

            foreach (Crypt c in _crypts) names.Add(c.HideoutId + " [" + c.Scene + "]");
            return string.Join(", ", names);
        }

        private string Encode()
        {
            var parts = new List<string>();
            foreach (Crypt c in _crypts)
            {
                parts.Add(string.Join("|", c.HideoutId, c.OriginalCulture ?? "", c.Scene ?? "",
                    c.LastSpawnHours.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                    c.Souls.ToString(System.Globalization.CultureInfo.InvariantCulture), c.Quest ? "q" : ""));
            }
            return string.Join(";", parts);
        }

        private void Decode(string saved)
        {
            _crypts.Clear();
            if (string.IsNullOrEmpty(saved)) return;
            foreach (string part in saved.Split(';'))
            {
                string[] f = part.Split('|');
                if (f.Length < 4 || string.IsNullOrEmpty(f[0])) continue;
                double.TryParse(f[3], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double t);

                int souls = 0;
                if (f.Length > 4) int.TryParse(f[4], System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out souls);

                bool quest = f.Length > 5 && f[5] == "q";
                _crypts.Add(new Crypt { HideoutId = f[0], OriginalCulture = f[1], Scene = f[2], LastSpawnHours = t, Souls = souls, Quest = quest });
            }
        }

        private void WarnOnce(string what, Exception ex)
        {
            if (_warned) return;
            _warned = true;
            SotorLog.Warn($"Barrows: {what} failed ({ex.GetType().Name}): {ex.Message}");
        }
    }
}
