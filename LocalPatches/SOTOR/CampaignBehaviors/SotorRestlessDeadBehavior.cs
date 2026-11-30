using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Xml;
using HarmonyLib;
using Helpers;
using SOTOR.AbilitySystem;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.CampaignBehaviors;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Party.PartyComponents;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Localization;
using TaleWorlds.ModuleManager;
using TaleWorlds.ObjectSystem;

namespace SOTOR.CampaignBehaviors
{

    public class SotorRestlessDeadBehavior : CampaignBehaviorBase
    {
        public const string ClanId = "sotor_restless_dead";
        private const string DeserterClanId = "deserters";
        private const string NameId = "sotor_restless_dead_name";
        private const string NecromancerNameId = "sotor_rogue_necro_band_name";
        private const string CryptNameId = "sotor_crypt_dead_name";

        internal static bool IsCryptBand(MobileParty party)
        {

            Clan clan = RestlessClan;
            return clan != null && party?.ActualClan == clan && !party.IsCurrentlyUsedByAQuest && party.HomeSettlement != null
                   && party.HomeSettlement.IsHideout && !HasRogueNecromancer(party);
        }

        private static float RiseChance => SotorSettings.RestlessDeadRisePercent / 100f;

        private static int NecromancerAt => SotorSettings.RogueNecromancerAt;

        internal static int NecromancerCountOf(MobileParty band) => NecromancerCount(band);
        internal static float RiseChanceNow => RiseChance;
        internal static bool RoomForAnotherBandNow() => RoomForAnotherBand();

        private static int NecromancerCount(MobileParty band)
        {
            CharacterObject troop = SotorRogueNecromancer.Troop;
            if (troop == null) return 0;
            int idx = band.MemberRoster.FindIndexOfTroop(troop);
            return idx < 0 ? 0 : band.MemberRoster.GetElementCopyAtIndex(idx).Number;
        }

        internal static int NecromancerAtNow => NecromancerAt;

        internal static void SortBand(MobileParty band)
        {
            PartyBaseHelper.SortRoster(band);
            KeepNecromancerInFront(band);
        }

        private static void KeepNecromancerInFront(MobileParty band)
        {
            CharacterObject troop = SotorRogueNecromancer.Troop;
            if (troop == null || band?.MemberRoster == null || band.MemberRoster.Count < 2) return;
            int idx = band.MemberRoster.FindIndexOfTroop(troop);
            if (idx <= 0) return;
            band.MemberRoster.SwapTroopsAtIndices(idx, 0);
            band.Party.SetVisualAsDirty();
        }

        public static int MaxBands => SotorSettings.RestlessDeadMaxBands;

        private const int MinNewBand = 10;

        public static int MaxBand => SotorSettings.RestlessDeadMaxBand;

        private bool _warned;

        internal static SotorRestlessDeadBehavior Current { get; private set; }

        public SotorRestlessDeadBehavior()
        {
            Current = this;
        }

        private const int WeakLift = 1;

        private static Clan _clan, _deserters;
        private static bool _looked;

        public static Clan RestlessClan
        {
            get
            {
                if (!_looked)
                {
                    _looked = true;
                    _clan = Clan.FindFirst(c => c.StringId == ClanId);
                    _deserters = Clan.FindFirst(c => c.StringId == DeserterClanId);
                }
                return _clan;
            }
        }

        private static Clan DeserterClan
        {
            get { _ = RestlessClan; return _deserters; }
        }

        private static void ForgetClans()
        {
            _looked = false;
            _clan = null;
            _deserters = null;
        }

        public override void RegisterEvents()
        {
            ForgetClans();

            CampaignEvents.OnNewGameCreatedEvent.AddNonSerializedListener(this, OnSessionLaunched);

            CampaignEvents.OnGameLoadedEvent.AddNonSerializedListener(this, OnGameLoaded);
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, OnSessionLaunched);

            CampaignEvents.HourlyTickPartyEvent.AddNonSerializedListener(this, HourlyTickParty);
            CampaignEvents.MapEventEnded.AddNonSerializedListener(this, OnMapEventEnded);
            CampaignEvents.MapEventStarted.AddNonSerializedListener(this, OnMapEventStartedLog);
            CampaignEvents.MapEventEnded.AddNonSerializedListener(this, OnMapEventEndedLog);
            CampaignEvents.OnTroopsDesertedEvent.AddNonSerializedListener(this, OnTroopsDeserted);
            CampaignEvents.DailyTickEvent.AddNonSerializedListener(this, DailyTick);
        }

        private void DailyTick()
        {
            try
            {
                if (!SotorSettings.EnableSkeletonArmies || !SotorSettings.EnableRestlessDead) return;
                foreach (WaitingDead group in _waiting.ToArray()) TryRaiseWaiting(group);
            }
            catch (Exception ex)
            {
                WarnOnce("daily check", ex);
            }
        }

        private bool _clanHandled;

        private string _youngSave = "";
        private string _waitingSave = "";

        public override void SyncData(IDataStore dataStore)
        {
            dataStore.SyncData("_sotorRestlessDeadClanHandled", ref _clanHandled);
            if (dataStore.IsSaving)
            {
                _youngSave = EncodeYoung();
                _waitingSave = EncodeWaiting();
            }
            dataStore.SyncData("_sotorRestlessDeadYoung", ref _youngSave);
            dataStore.SyncData("_sotorRestlessDeadWaiting", ref _waitingSave);
            if (dataStore.IsLoading)
            {
                DecodeYoung(_youngSave);
                DecodeWaiting(_waitingSave);
            }
        }

        private void OnGameLoaded(CampaignGameStarter starter)
        {
            try
            {
                ForgetClans();
                if (!_clanHandled && RestlessClan == null) RetrofitClan();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Restless Dead: could not add the clan to this campaign ({ex.GetType().Name}): {ex.Message}");
            }

            _clanHandled = true;
            ForgetClans();
        }

        private static void RetrofitClan()
        {
            string path = Path.Combine(ModuleHelper.GetModuleFullPath("SOTOR"), "ModuleData", "sotor_clans.xml");
            if (!File.Exists(path))
            {
                SotorLog.Warn($"Restless Dead: {path} not found - the clan cannot be added to this campaign.");
                return;
            }
            var doc = new XmlDocument();
            doc.Load(path);
            XmlNode node = null;
            foreach (XmlNode n in doc.SelectNodes("//Faction"))
            {
                if (n.Attributes?["id"]?.Value == ClanId) { node = n; break; }
            }
            if (node == null) return;

            XmlNode spec = node.CloneNode(true);
            var om = MBObjectManager.Instance;
            string culture = Ref(spec, "culture", "Culture.");
            string template = Ref(spec, "default_party_template", "PartyTemplate.");
            if (culture == null || om.GetObject<CultureObject>(culture) == null
                || template == null || om.GetObject<PartyTemplateObject>(template) == null)
            {
                SotorLog.Warn($"Restless Dead: culture '{culture}' or party template '{template}' missing - the clan was not added.");
                return;
            }
            string home = Ref(spec, "initial_home_settlement", "Settlement.");
            if (home != null && om.GetObject<Settlement>(home) == null) spec.Attributes.RemoveNamedItem("initial_home_settlement");

            Clan clan = Clan.CreateClan(ClanId);
            clan.Deserialize(om, spec);
            SotorLog.Info($"Restless Dead: added the {clan.Name} clan ({clan.StringId}) to a campaign that started without it.");
        }

        private static string Ref(XmlNode node, string attribute, string prefix)
        {
            string v = node.Attributes?[attribute]?.Value;
            if (string.IsNullOrEmpty(v)) return null;
            return v.StartsWith(prefix, StringComparison.Ordinal) ? v.Substring(prefix.Length) : v;
        }

        private void OnSessionLaunched(CampaignGameStarter starter)
        {
            ForgetClans();
            Clan clan = RestlessClan;
            if (clan == null)
            {
                SotorLog.Info("Restless Dead: no sotor_restless_dead clan in this campaign - skeleton deserter bands are named in place.");
                return;
            }
            _clanHandled = true;
            EnsureCulture(clan);
            EnsureTemplate(clan);
            EnsureColors(clan);
            EnsureBanner(clan);
            SotorRestlessDeadPatches.Ensure();
            DeclareWarOnTheLiving(clan);
        }

        private static void EnsureCulture(Clan clan)
        {
            CultureObject skeleton = MBObjectManager.Instance.GetObject<CultureObject>(SkeletonUpkeep.SkeletonCultureId);
            if (skeleton == null || clan.Culture == skeleton) return;
            clan.Culture = skeleton;
            SotorLog.Info("Restless Dead: the clan's culture is now the skeleton culture.");
        }

        public const uint ClanColor = 0xFF111111, ClanColor2 = 0xFF2A2A2A;

        private static void EnsureBanner(Clan clan)
        {
            try
            {
                string key = XmlBannerKey();
                if (string.IsNullOrEmpty(key)) return;
                foreach (string p in new[] { "BannerBackgroundColorPrimary", "BannerBackgroundColorSecondary", "BannerIconColor" })
                    AccessTools.Property(typeof(Clan), p)?.SetValue(clan, 0u);
                var wanted = new Banner(key);
                if (clan.Banner != null && clan.Banner.Serialize() == wanted.Serialize()) return;
                FieldInfo field = AccessTools.Field(typeof(Clan), "_banner");
                if (field == null)
                {
                    SotorLog.Warn("Restless Dead: the clan's banner field was not found; the skull keeps native's colours.");
                    return;
                }
                field.SetValue(clan, wanted);
                SotorLog.Info("Restless Dead: the clan's skull banner is back in its own colours.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Restless Dead: the banner could not be restored ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static string XmlBannerKey()
        {
            string path = Path.Combine(ModuleHelper.GetModuleFullPath("SOTOR"), "ModuleData", "sotor_clans.xml");
            if (!File.Exists(path)) return null;
            var doc = new XmlDocument();
            doc.Load(path);
            foreach (XmlNode n in doc.SelectNodes("//Faction"))
            {
                if (n.Attributes?["id"]?.Value == ClanId) return n.Attributes?["banner_key"]?.Value?.Trim();
            }
            return null;
        }

        private static void EnsureColors(Clan clan)
        {
            if (clan.Color == ClanColor && clan.Color2 == ClanColor2) return;
            clan.Color = ClanColor;
            clan.Color2 = ClanColor2;
            SotorLog.Info("Restless Dead: the clan's colours are now black.");
        }

        private const string TemplateId = "sotor_restless_dead_template";

        private static void EnsureTemplate(Clan clan)
        {
            try
            {
                PartyTemplateObject ours = MBObjectManager.Instance.GetObject<PartyTemplateObject>(TemplateId);
                if (ours == null || clan.DefaultPartyTemplate == ours) return;
                FieldInfo field = AccessTools.Field(typeof(Clan), "_defaultPartyTemplate");
                if (field == null) return;
                string was = clan.DefaultPartyTemplate?.StringId ?? "none";
                field.SetValue(clan, ours);
                SotorLog.Info($"Restless Dead: the clan's band template is now {TemplateId} (was {was}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Restless Dead: could not set the clan's band template ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void DeclareWarOnTheLiving(Clan clan)
        {
            int declared = 0;
            foreach (Clan other in Clan.BanditFactions)
            {
                if (other == null || other == clan || other.IsEliminated) continue;
                if (FactionManager.IsAtWarAgainstFaction(clan, other)) continue;
                FactionManager.DeclareWar(clan, other);
                declared++;
            }
            if (declared > 0) SotorLog.Info($"Restless Dead: now at war with {declared} other bandit clan(s).");
        }

        private static bool IsHost(MobileParty party)
        {
            if (party?.ActualClan == null) return false;
            Clan clan = RestlessClan;
            return clan != null ? party.ActualClan == clan : party.ActualClan.StringId == DeserterClanId;
        }

        private static bool MostlyDead(MobileParty party)
        {
            int total = party.MemberRoster.TotalManCount;
            if (total <= 0) return false;
            int dead = 0;
            foreach (TroopRosterElement e in party.MemberRoster.GetTroopRoster())
            {
                if (SkeletonUpkeep.IsSkeletonChar(e.Character)) dead += e.Number;
            }
            return dead * 2 > total;
        }

        public static bool IsRestlessDead(MobileParty party)
        {
            if (party == null || party.IsCurrentlyUsedByAQuest || !IsHost(party)) return false;
            return RestlessClan != null || MostlyDead(party);
        }

        public static bool HasRogueNecromancer(MobileParty party)
        {
            if (party == null || party.IsCurrentlyUsedByAQuest || !IsHost(party)) return false;
            CharacterObject troop = SotorRogueNecromancer.Troop;
            return troop != null && party.MemberRoster.Contains(troop);
        }

        private static bool IsFree(MobileParty party)
            => party.IsActive && party.MapEvent == null && party.CurrentSettlement == null && !party.IsCurrentlyUsedByAQuest;

        private void HourlyTickParty(MobileParty party)
        {
            try
            {

                if (!SotorSettings.EnableRestlessDead) return;
                if (party == null || !party.IsActive || party.ActualClan == null) return;

                Clan clan = RestlessClan;
                if (clan != null && party.ActualClan.StringId == DeserterClanId && IsFree(party)
                    && (MostlyDead(party) || party.MemberRoster.Contains(SotorRogueNecromancer.Troop)))
                {
                    JoinTheClan(party, clan);
                }

                if (!IsHost(party)) return;
                if (IsRestlessDead(party))
                {
                    if (party.MapEvent == null)
                    {
                        AbsorbTheDead(party);
                        ExecuteAndRaise(party);
                    }
                    TryAddNecromancer(party);
                    if (!TrySplit(party))
                    {
                        TryMerge(party);
                        if (party.IsActive) TryGather(party);
                    }
                }
                if (HasRogueNecromancer(party))
                {
                    TurnTheLiving(party);
                    KeepNecromancerInFront(party);
                }

                UpdateName(party);
            }
            catch (Exception ex)
            {
                WarnOnce("hourly check", ex);
            }
        }

        private static void JoinTheClan(MobileParty band, Clan clan)
        {
            band.ActualClan = clan;
            band.PartyComponent?.ClearCachedName();
            ClearOurName(band);
            band.Party.SetVisualAsDirty();
            SotorLog.Info($"Restless Dead: {band.StringId} ({band.MemberRoster.TotalManCount} men) joins the Restless Dead.");
        }

        internal static void UpdateName(MobileParty party)
        {
            TextObject current = party.Party.CustomName;
            bool ours = IsOurName(current);
            if (!TextObject.IsNullOrEmpty(current) && !ours) return;

            string wantId = HasRogueNecromancer(party) ? NecromancerNameId
                : IsCryptBand(party) ? CryptNameId
                : (RestlessClan == null && IsRestlessDead(party)) ? NameId : null;
            string want = wantId == null ? null : SotorText.GetObject(wantId).Value;
            string have = ours ? current.Value : null;
            if (want == have) return;

            party.Party.SetCustomName(wantId == null ? null : SotorText.GetObject(wantId));
            string label = wantId == NecromancerNameId ? "Rogue Necromancer" : wantId == CryptNameId ? "Barrow Dead"
                : wantId == NameId ? "Restless Dead" : "its clan's name";
            SotorLog.Info($"Restless Dead: {party.StringId} is now {label} ({party.MemberRoster.TotalManCount} men).");
        }

        private static bool IsOurName(TextObject name)
        {
            if (TextObject.IsNullOrEmpty(name)) return false;
            return name.Value == SotorText.GetObject(NecromancerNameId).Value || name.Value == SotorText.GetObject(NameId).Value
                   || name.Value == SotorText.GetObject(CryptNameId).Value;
        }

        private static void ClearOurName(MobileParty party)
        {
            if (IsOurName(party.Party.CustomName)) party.Party.SetCustomName(null);
        }

        private void OnMapEventEnded(MapEvent mapEvent)
        {
            try
            {
                if (!SotorSettings.EnableSkeletonArmies || !SotorSettings.EnableRestlessDead) return;
                if (mapEvent == null || mapEvent.IsNavalMapEvent) return;
                if (mapEvent.WinningSide == BattleSideEnum.None || mapEvent.DefeatedSide == BattleSideEnum.None) return;

                List<MobileParty> bands = null;
                List<MobileParty> mixed = null;
                foreach (MapEventParty p in mapEvent.PartiesOnSide(mapEvent.WinningSide))
                {
                    MobileParty mp = p.Party?.MobileParty;
                    if (mp == null || !mp.IsActive) continue;
                    if (IsRestlessDead(mp))
                    {
                        if (bands == null) bands = new List<MobileParty>();
                        bands.Add(mp);
                    }
                    else if (IsMixedDeserters(mp))
                    {
                        if (mixed == null) mixed = new List<MobileParty>();
                        mixed.Add(mp);
                    }
                }
                if (bands == null)
                {
                    if (mixed != null) RaiseForMixedDeserters(mapEvent, mixed);
                    return;
                }

                foreach (MobileParty band in bands) AbsorbTheDead(band);
                var executed = new List<CharacterObject>();
                foreach (MobileParty band in bands) ExecuteTheLiving(band, executed);

                List<CharacterObject> dead = SotorRaisedSkeletonPicker.DeadFromTally(mapEvent);
                dead.RemoveAll(c => SkeletonUpkeep.IsSkeletonChar(c));
                dead.AddRange(executed);

                MobileParty barrowBand = bands.Find(b => SotorRestlessCryptBehavior.IsCrypt(b.HomeSettlement));
                if (barrowBand != null) SotorRestlessCryptBehavior.AddSouls(barrowBand, dead.Count);
                int risen = 0;
                for (int i = 0; i < dead.Count; i++)
                {
                    if (MBRandom.RandomFloat < RiseChance) risen++;
                }
                if (risen == 0) return;

                foreach (MobileParty band in bands)
                {
                    int room = MaxBand - band.MemberRoster.TotalManCount;
                    if (room <= 0) continue;
                    int n = Math.Min(room, risen);
                    var picks = SotorRaisedSkeletonPicker.Pick(new List<CharacterObject>(dead), n, WeakLift);
                    foreach (var kv in picks) band.MemberRoster.AddToCounts(kv.Key, kv.Value);
                    risen -= n;
                    SotorLog.Info($"Restless Dead: {band.StringId} won; {n} of {dead.Count} slain rose "
                                  + $"({band.MemberRoster.TotalManCount} men): {SotorRaisedSkeletonPicker.Describe(picks)}.");
                    if (risen <= 0) break;
                }
            }
            catch (Exception ex)
            {
                WarnOnce("rise", ex);
            }
        }

        private static bool IsOurs(PartyBase p) => p?.MobileParty != null && RestlessClan != null && p.MobileParty.ActualClan == RestlessClan;

        private static string Who(PartyBase p)
        {
            if (p == null) return "nobody";
            MobileParty m = p.MobileParty;
            string kind = m == null ? "settlement" : m.IsLordParty ? "lord" : m.IsBandit ? "bandit" : m.IsCaravan ? "caravan"
                : m.IsVillager ? "villagers" : m.IsMilitia ? "militia" : m.IsGarrison ? "garrison" : "party";
            return $"{p.Name} [{kind}, {p.MapFaction?.Name}, {p.NumberOfHealthyMembers} men, str {p.EstimatedStrength:0}]";
        }

        private void OnMapEventStartedLog(MapEvent mapEvent, PartyBase attacker, PartyBase defender)
        {
            try
            {
                if (mapEvent == null || (!IsOurs(attacker) && !IsOurs(defender))) return;
                string verb = IsOurs(attacker) ? "attacks" : "is attacked by";
                PartyBase ours = IsOurs(attacker) ? attacker : defender;
                PartyBase other = IsOurs(attacker) ? defender : attacker;
                SotorLog.Debug($"Restless Dead FIGHT: {Who(ours)} {verb} {Who(other)}"
                              + (IsOurs(attacker) ? "" : $" ({ours.MobileParty?.StringId} was {(ours.MobileParty?.ShortTermBehavior.ToString() ?? "?")})."));
            }
            catch
            {

            }
        }

        private void OnMapEventEndedLog(MapEvent mapEvent)
        {
            try
            {
                if (mapEvent == null) return;
                bool ours = false;
                foreach (PartyBase p in mapEvent.InvolvedParties)
                {
                    if (IsOurs(p)) { ours = true; break; }
                }
                if (!ours) return;
                string Side(BattleSideEnum side)
                {
                    var names = new List<string>();
                    foreach (MapEventParty mep in mapEvent.PartiesOnSide(side)) names.Add(Who(mep.Party));
                    return string.Join(" + ", names);
                }
                SotorLog.Debug($"Restless Dead FIGHT OVER: attackers {Side(BattleSideEnum.Attacker)} | defenders {Side(BattleSideEnum.Defender)} "
                              + $"| winner {mapEvent.WinningSide}.");
            }
            catch
            {

            }
        }

        private static bool IsMixedDeserters(MobileParty party)
        {
            if (party?.ActualClan == null || party.ActualClan.StringId != DeserterClanId || party.IsCurrentlyUsedByAQuest) return false;
            return SkeletonShare(party) > 0f;
        }

        private static float SkeletonShare(MobileParty party)
        {
            int total = party.MemberRoster.TotalManCount;
            if (total <= 0) return 0f;
            int dead = 0;
            foreach (TroopRosterElement e in party.MemberRoster.GetTroopRoster())
            {
                if (SkeletonUpkeep.IsSkeletonChar(e.Character)) dead += e.Number;
            }
            return dead / (float)total;
        }

        private static void RaiseForMixedDeserters(MapEvent mapEvent, List<MobileParty> mixed)
        {
            List<CharacterObject> dead = SotorRaisedSkeletonPicker.DeadFromTally(mapEvent);
            dead.RemoveAll(c => SkeletonUpkeep.IsSkeletonChar(c));
            if (dead.Count == 0) return;

            int winners = 0;
            foreach (MobileParty band in mixed) winners += band.MemberRoster.TotalManCount;
            if (winners <= 0) return;
            foreach (MobileParty band in mixed)
            {
                float share = SkeletonShare(band);
                int bodies = (int)Math.Round(dead.Count * band.MemberRoster.TotalManCount / (float)winners);

                int risen = bodies <= 0 ? 0 : (int)Math.Ceiling(bodies * RiseChance * share - 0.0001);
                risen = Math.Min(risen, MaxBand - band.MemberRoster.TotalManCount);
                if (risen <= 0) continue;
                var picks = SotorRaisedSkeletonPicker.Pick(new List<CharacterObject>(dead), risen, WeakLift);
                foreach (var kv in picks) band.MemberRoster.AddToCounts(kv.Key, kv.Value);
                SotorLog.Info($"Restless Dead: the deserters {band.StringId} ({share:P0} undead) won; {risen} of {bodies} slain rose "
                              + $"({band.MemberRoster.TotalManCount} men, now {SkeletonShare(band):P0} undead): {SotorRaisedSkeletonPicker.Describe(picks)}.");
            }
        }

        private static void AbsorbTheDead(MobileParty band)
        {
            TroopRoster prison = band.PrisonRoster;
            if (prison == null || prison.Count == 0) return;
            int room = MaxBand - band.MemberRoster.TotalManCount;
            int moved = 0;
            for (int i = prison.Count - 1; i >= 0 && room > 0; i--)
            {
                TroopRosterElement e = prison.GetElementCopyAtIndex(i);
                if (e.Character == null || e.Character.IsHero || e.Number <= 0 || !SkeletonUpkeep.IsSkeletonChar(e.Character)) continue;
                int n = Math.Min(room, e.Number);
                int wounded = Math.Min(e.WoundedNumber, n);
                prison.AddToCounts(e.Character, -n, false, -wounded);
                band.MemberRoster.AddToCounts(e.Character, n, false, wounded);
                room -= n;
                moved += n;
            }
            if (moved == 0) return;
            SortBand(band);
            SotorLog.Info($"Restless Dead: {moved} captured skeleton(s) rose and joined {band.StringId} ({band.MemberRoster.TotalManCount} men).");
        }

        private static int ExecuteTheLiving(MobileParty band, List<CharacterObject> dead)
        {
            TroopRoster prison = band?.PrisonRoster;
            if (prison == null || prison.Count == 0) return 0;
            int executed = 0;
            for (int i = prison.Count - 1; i >= 0; i--)
            {
                TroopRosterElement e = prison.GetElementCopyAtIndex(i);
                CharacterObject c = e.Character;
                if (c == null || c.IsHero || e.Number <= 0 || SkeletonUpkeep.IsSkeletonChar(c)) continue;
                prison.AddToCounts(c, -e.Number, false, -e.WoundedNumber);
                for (int k = 0; k < e.Number; k++) dead.Add(c);
                executed += e.Number;
            }
            if (executed > 0) SotorLog.Info($"Restless Dead: {band.StringId} put {executed} captured living soldier(s) to death.");
            return executed;
        }

        private static void ExecuteAndRaise(MobileParty band)
        {
            var dead = new List<CharacterObject>();
            if (ExecuteTheLiving(band, dead) == 0) return;

            SotorRestlessCryptBehavior.AddSouls(band, dead.Count);
            int risen = 0;
            for (int i = 0; i < dead.Count; i++)
            {
                if (MBRandom.RandomFloat < RiseChance) risen++;
            }
            risen = Math.Min(risen, MaxBand - band.MemberRoster.TotalManCount);
            if (risen <= 0) return;
            var picks = SotorRaisedSkeletonPicker.Pick(dead, risen, WeakLift);
            foreach (var kv in picks) band.MemberRoster.AddToCounts(kv.Key, kv.Value);
            SortBand(band);
            SotorLog.Info($"Restless Dead: {risen} of the {dead.Count} put to death rose and joined {band.StringId}: "
                          + $"{SotorRaisedSkeletonPicker.Describe(picks)}.");
        }

        private void OnTroopsDeserted(MobileParty source, TroopRoster deserted)
        {
            try
            {
                if (!SotorSettings.EnableSkeletonArmies || !SotorSettings.EnableRestlessDead) return;
                if (source == null || deserted == null || deserted.Count == 0) return;
                if (source.IsCurrentlyAtSea) return;

                var dead = TroopRoster.CreateDummyTroopRoster();
                foreach (TroopRosterElement e in deserted.GetTroopRoster())
                {
                    if (e.Character == null || e.Character.IsHero || e.Number <= 0) continue;
                    if (!SkeletonUpkeep.IsSkeletonChar(e.Character)) continue;
                    dead.AddToCounts(e.Character, e.Number, false, e.WoundedNumber);
                }
                int count = dead.TotalManCount;
                if (count == 0) return;

                CampaignVec2 from = source.CurrentSettlement != null ? source.CurrentSettlement.GatePosition : source.Position;
                LeaveTheDead(from, dead, source.Name?.ToString() ?? source.StringId, "deserting");
            }
            catch (Exception ex)
            {
                WarnOnce("desertion", ex);
            }
        }

        internal void LeaveTheDead(CampaignVec2 from, TroopRoster dead, string whence, string how)
        {
            int count = dead?.TotalManCount ?? 0;
            if (count == 0) return;
            MobileParty band = ClosestBandWithRoom(from, count);
            if (band != null)
            {
                band.MemberRoster.Add(dead);
                SortBand(band);
                SotorLog.Info($"Restless Dead: {count} skeleton(s) {how} {whence} joined {band.StringId} "
                              + $"({band.MemberRoster.TotalManCount} men).");
                return;
            }
            if (count < MinNewBand || !RoomForAnotherBand())
            {

                Wait(from, dead, whence);
                return;
            }
            Settlement village = SettlementHelper.FindNearestSettlementToPoint(in from, s => s.IsVillage);
            if (village == null) return;
            CampaignVec2 spot = NavigationHelper.FindReachablePointAroundPosition(village.GatePosition, MobileParty.NavigationType.Default, 2f);
            MobileParty created = CreateBand(village, spot, dead, 0);
            if (created != null)
            {
                SotorLog.Info($"Restless Dead: {count} skeleton(s) {how} {whence} became {created.StringId} near {village.Name}.");
            }
        }

        private static MobileParty ClosestBandWithRoom(CampaignVec2 from, int count)
        {
            float reach = Campaign.Current.EstimatedAverageBanditPartySpeed * CampaignTime.HoursInDay / 2f;
            MobileParty best = null;
            float bestD = float.MaxValue;
            foreach (MobileParty p in MobileParty.AllBanditParties)
            {
                if (!IsRestlessDead(p) || !p.IsActive || p.MapEvent != null) continue;
                if (p.MemberRoster.TotalManCount + count > MaxBand) continue;
                float d = p.Position.Distance(from);
                if (d <= reach && d < bestD)
                {
                    best = p;
                    bestD = d;
                }
            }
            return best;
        }

        private static Clan HostClan => RestlessClan ?? DeserterClan;

        private static bool RoomForAnotherBand()
        {
            Clan clan = HostClan;
            if (clan == null) return false;
            if (clan == RestlessClan)
            {
                int roaming = 0;
                foreach (WarPartyComponent w in clan.WarPartyComponents)
                {
                    if (w?.MobileParty?.HomeSettlement?.IsHideout != true) roaming++;
                }
                return roaming < MaxBands;
            }
            return clan.WarPartyComponents.Count < Campaign.Current.Models.BanditDensityModel.GetMaxSupportedNumberOfLootersForClan(clan);
        }

        internal static MobileParty CreateBand(Settlement home, CampaignVec2 spot, TroopRoster troops, int gold)
        {
            Clan clan = HostClan;
            if (clan == null || home == null) return null;
            MobileParty band = BanditPartyComponent.CreateLooterParty(clan.StringId + "_1", clan, home, false, null, spot);
            band.MemberRoster.Add(troops);
            band.Party.SetVisualAsDirty();
            band.ActualClan = clan;
            band.Aggressiveness = 1f - 0.2f * MBRandom.RandomFloat;
            band.InitializePartyTrade(gold > 0 ? gold : (int)(10f * band.MemberRoster.TotalManCount * (0.5f + MBRandom.RandomFloat)));
            band.SetMovePatrolAroundPoint(spot, MobileParty.NavigationType.Default);
            SortBand(band);
            UpdateName(band);
            return band;
        }

        private static void TryAddNecromancer(MobileParty band)
        {
            if (band.MapEvent != null || NecromancerAt <= 0 || band.MemberRoster.TotalManCount < NecromancerAt) return;
            if (NecromancerCount(band) > 0) return;
            if (band.CurrentSettlement != null) return;

            if (IsCryptBand(band) && !SotorRestlessCryptBehavior.BarrowsOn) return;
            CharacterObject troop = SotorRogueNecromancer.Troop;
            if (troop == null) return;
            band.MemberRoster.AddToCounts(troop, 1);
            SortBand(band);
            SotorLog.Info($"Restless Dead: a Rogue Necromancer now leads {band.StringId} ({band.MemberRoster.TotalManCount} men).");
        }

        private static void TurnTheLiving(MobileParty band)
        {
            if (band.MapEvent != null) return;
            var living = new List<TroopRosterElement>();
            foreach (TroopRosterElement e in band.MemberRoster.GetTroopRoster())
            {
                CharacterObject c = e.Character;
                if (c == null || c.IsHero || e.Number <= 0) continue;
                if (SkeletonUpkeep.IsSkeletonChar(c) || SotorRogueNecromancer.Is(c)) continue;
                living.Add(e);
            }
            if (living.Count == 0) return;
            int turned = 0;
            var into = new Dictionary<CharacterObject, int>();
            foreach (TroopRosterElement e in living)
            {
                CharacterObject skeleton = SotorRaisedSkeletonPicker.SkeletonFor(e.Character);
                if (skeleton == null) continue;
                band.MemberRoster.AddToCounts(e.Character, -e.Number, false, -e.WoundedNumber);
                band.MemberRoster.AddToCounts(skeleton, e.Number, false, e.WoundedNumber);
                turned += e.Number;
                into.TryGetValue(skeleton, out int had);
                into[skeleton] = had + e.Number;
            }
            if (turned == 0) return;
            SortBand(band);
            SotorLog.Info($"Restless Dead: the Rogue Necromancer of {band.StringId} turned {turned} living soldier(s): "
                          + SotorRaisedSkeletonPicker.Describe(into) + ".");
        }

        private const float MergeChance = 0.25f;

        private static void TryMerge(MobileParty band)
        {
            if (RestlessClan == null || !CanGather(band) || band.MemberRoster.TotalRegulars >= MaxBand) return;
            if (IsYoung(band) || IsCryptBand(band)) return;
            float chance = MergeChance;
            float reach = band.Speed * 2f;
            var data = MobileParty.StartFindingLocatablesAroundPosition(band.Position.ToVec2(), reach);
            for (MobileParty other = MobileParty.FindNextLocatable(ref data); other != null; other = MobileParty.FindNextLocatable(ref data))
            {
                if (!CanJoin(band, other)) continue;
                if (MBRandom.RandomFloat >= chance) continue;
                Merge(band, other);
                break;
            }
        }

        private static bool CanJoin(MobileParty band, MobileParty other)
        {
            if (other == band || other == null || other.ActualClan != RestlessClan || !CanGather(other) || IsYoung(other)) return false;
            if (NecromancerCount(band) > 0 && NecromancerCount(other) > 0) return false;
            return other.MemberRoster.TotalRegulars + band.MemberRoster.TotalRegulars <= MaxBand;
        }

        private const int GatherBelowDefault = 100;
        private readonly Dictionary<string, string> _gatheringTo = new Dictionary<string, string>();
        private readonly Dictionary<string, CampaignVec2> _gatherPoint = new Dictionary<string, CampaignVec2>();

        private static void TryGather(MobileParty band)
        {
            var self = Current;
            if (self == null || RestlessClan == null) return;
            if (!IsFree(band) || !CanGather(band) || IsYoung(band) || IsCryptBand(band) || SotorRestlessCryptBehavior.IsHeading(band)) return;
            int men = band.MemberRoster.TotalManCount;
            int below = NecromancerAt > 0 ? NecromancerAt : GatherBelowDefault;
            if (men >= below)
            {
                self._gatheringTo.Remove(band.StringId);
                return;
            }
            float day = Campaign.Current.EstimatedAverageBanditPartySpeed * CampaignTime.HoursInDay;
            float reach = day / 4f;
            float near = band.Speed * 2f;
            MobileParty best = null;
            float bestD = float.MaxValue;
            foreach (MobileParty other in MobileParty.AllBanditParties)
            {

                if (!CanJoin(band, other)) continue;
                int theirs = other.MemberRoster.TotalManCount;
                if (theirs < men || (theirs == men && string.CompareOrdinal(other.StringId, band.StringId) < 0)) continue;
                float d = other.Position.Distance(band.Position);
                if (d <= reach && d < bestD)
                {
                    best = other;
                    bestD = d;
                }
            }
            if (best == null)
            {
                self._gatheringTo.Remove(band.StringId);
                return;
            }
            if (bestD <= near) return;
            bool same = self._gatheringTo.TryGetValue(band.StringId, out string was) && was == best.StringId
                        && self._gatherPoint.TryGetValue(band.StringId, out CampaignVec2 sent)
                        && sent.Distance(best.Position) < near;
            if (same) return;
            band.SetMovePatrolAroundPoint(best.Position, MobileParty.NavigationType.Default);
            self._gatheringTo[band.StringId] = best.StringId;
            self._gatherPoint[band.StringId] = best.Position;
            SotorLog.Info($"Restless Dead: {band.StringId} ({men} men) gathers toward {best.StringId} "
                          + $"({best.MemberRoster.TotalManCount} men), {bestD:0.0} away.");
        }

        private static bool CanGather(MobileParty p)
            => p.IsActive && p.MapEvent == null && p.CurrentSettlement == null && !p.IsCurrentlyUsedByAQuest && !p.IsFleeing();

        private static void Merge(MobileParty band, MobileParty other)
        {
            int before = band.MemberRoster.TotalManCount;
            band.MemberRoster.Add(other.MemberRoster);
            foreach (TroopRosterElement item in other.PrisonRoster.GetTroopRoster())
            {
                if (item.Character.HeroObject != null) TransferPrisonerAction.Apply(item.Character, other.Party, band.Party);
            }
            band.PrisonRoster.Add(other.PrisonRoster);
            band.PartyTradeGold += other.PartyTradeGold;
            band.ItemRoster.Add(other.ItemRoster);
            string otherId = other.StringId;
            DestroyPartyAction.Apply(null, other);
            SortBand(band);
            SotorLog.Info($"Restless Dead: {otherId} merged into {band.StringId} ({before} -> {band.MemberRoster.TotalManCount} men).");
        }

        private static bool TrySplit(MobileParty band)
        {
            if (band.MemberRoster.TotalManCount < MaxBand || !IsFree(band) || IsCryptBand(band)) return false;
            if (!RoomForAnotherBand()) return false;
            Settlement haunt = PickHaunt(band);
            if (haunt == null) return false;

            CharacterObject necromancer = SotorRogueNecromancer.Troop;
            int necros = NecromancerCount(band);
            if (necros > 0) band.MemberRoster.AddToCounts(necromancer, -necros);
            TroopRoster half = band.MemberRoster.RemoveNumberOfNonHeroTroopsRandomly(band.MemberRoster.TotalManCount / 2);
            int leaving = necros / 2;
            if (necros > 0) band.MemberRoster.AddToCounts(necromancer, necros - leaving);
            if (leaving > 0) half.AddToCounts(necromancer, leaving);
            int gold = band.PartyTradeGold / 2;
            band.PartyTradeGold -= gold;
            MobileParty child = CreateBand(haunt, band.Position, half, Math.Max(1, gold));
            if (child == null) return false;
            child.Aggressiveness = band.Aggressiveness;
            var food = new List<ItemRosterElement>();
            for (int i = 0; i < band.ItemRoster.Count; i++)
            {
                ItemRosterElement e = band.ItemRoster.GetElementCopyAtIndex(i);
                if (e.EquipmentElement.Item != null && e.EquipmentElement.Item.IsFood && e.Amount > 1) food.Add(e);
            }
            foreach (ItemRosterElement e in food)
            {
                int n = e.Amount / 2;
                band.ItemRoster.AddToCounts(e.EquipmentElement, -n);
                child.ItemRoster.AddToCounts(e.EquipmentElement, n);
            }
            child.SetMovePatrolAroundPoint(haunt.GatePosition, MobileParty.NavigationType.Default);

            TryAddNecromancer(child);

            MarkYoung(band);
            MarkYoung(child);
            SotorLog.Info($"Restless Dead: {band.StringId} split; {child.StringId} ({child.MemberRoster.TotalManCount} men) "
                          + $"walks off to haunt {haunt.Name}, {band.MemberRoster.TotalManCount} stay.");
            return true;
        }

        private static Settlement PickHaunt(MobileParty band)
        {
            float day = Campaign.Current.EstimatedAverageBanditPartySpeed * CampaignTime.HoursInDay;
            float min = day / 4f;
            var options = new List<Settlement>();
            foreach (Settlement s in Settlement.All)
            {
                if (!s.IsVillage || s == band.HomeSettlement) continue;
                float d = s.Position.Distance(band.Position);
                if (d >= min && d <= day) options.Add(s);
            }
            return options.Count == 0 ? null : options[MBRandom.RandomInt(options.Count)];
        }

        public const float YoungDays = 3f;
        private readonly Dictionary<string, double> _youngUntil = new Dictionary<string, double>();

        internal static void MarkYoung(MobileParty band, float days = YoungDays)
        {
            var self = Current;
            if (self == null || band == null) return;
            self._youngUntil[band.StringId] = CampaignTime.Now.ToHours + days * CampaignTime.HoursInDay;
        }

        internal static bool IsYoung(MobileParty band)
        {
            var self = Current;
            if (self == null || band == null || !self._youngUntil.TryGetValue(band.StringId, out double until)) return false;
            if (CampaignTime.Now.ToHours < until) return true;
            self._youngUntil.Remove(band.StringId);
            return false;
        }

        private string EncodeYoung()
        {
            double now = CampaignTime.Now.ToHours;
            var parts = new List<string>();
            foreach (var kv in _youngUntil)
            {
                if (kv.Value > now) parts.Add(kv.Key + "=" + kv.Value.ToString("R", System.Globalization.CultureInfo.InvariantCulture));
            }
            return string.Join(";", parts);
        }

        private void DecodeYoung(string saved)
        {
            _youngUntil.Clear();
            if (string.IsNullOrEmpty(saved)) return;
            foreach (string part in saved.Split(';'))
            {
                int eq = part.LastIndexOf('=');
                if (eq <= 0) continue;
                if (double.TryParse(part.Substring(eq + 1), System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out double until))
                {
                    _youngUntil[part.Substring(0, eq)] = until;
                }
            }
        }

        private sealed class WaitingDead
        {
            public string VillageId;
            public readonly Dictionary<string, int> Troops = new Dictionary<string, int>();

            public int Total
            {
                get
                {
                    int n = 0;
                    foreach (int v in Troops.Values) n += v;
                    return n;
                }
            }
        }

        private readonly List<WaitingDead> _waiting = new List<WaitingDead>();

        private void Wait(CampaignVec2 from, TroopRoster dead, string sourceName)
        {
            int count = dead.TotalManCount;
            float day = Campaign.Current.EstimatedAverageBanditPartySpeed * CampaignTime.HoursInDay;
            WaitingDead group = null;
            Settlement at = null;
            float bestD = float.MaxValue;
            foreach (WaitingDead w in _waiting)
            {
                Settlement s = Settlement.Find(w.VillageId);
                if (s == null) continue;
                float d = s.Position.Distance(from);
                if (d <= day && d < bestD)
                {
                    group = w;
                    at = s;
                    bestD = d;
                }
            }
            if (group == null)
            {
                at = SettlementHelper.FindNearestSettlementToPoint(in from, s => s.IsVillage);
                if (at == null) return;
                group = new WaitingDead { VillageId = at.StringId };
                _waiting.Add(group);
            }
            int room = MaxBand - group.Total;
            int kept = 0;
            foreach (TroopRosterElement e in dead.GetTroopRoster())
            {
                if (e.Character == null || e.Number <= 0 || room <= 0) continue;
                int n = Math.Min(room, e.Number);
                group.Troops.TryGetValue(e.Character.StringId, out int had);
                group.Troops[e.Character.StringId] = had + n;
                room -= n;
                kept += n;
            }
            SotorLog.Info($"Restless Dead: {kept} skeleton(s) deserting {sourceName} wait near {at.Name} ({group.Total} waiting there)"
                          + (kept < count ? $"; {count - kept} crumbled (the group is full)." : "."));
            TryRaiseWaiting(group);
        }

        private void TryRaiseWaiting(WaitingDead group)
        {
            Settlement village = Settlement.Find(group.VillageId);
            int total = group.Total;
            if (village == null || total <= 0)
            {
                _waiting.Remove(group);
                return;
            }
            MobileParty band = ClosestBandWithRoom(village.GatePosition, total);
            if (band == null && (total < MinNewBand || !RoomForAnotherBand())) return;

            var troops = TroopRoster.CreateDummyTroopRoster();
            foreach (var kv in group.Troops)
            {
                var c = MBObjectManager.Instance.GetObject<CharacterObject>(kv.Key);
                if (c != null && kv.Value > 0) troops.AddToCounts(c, kv.Value);
            }
            _waiting.Remove(group);
            if (troops.TotalManCount == 0) return;
            if (band != null)
            {
                band.MemberRoster.Add(troops);
                SortBand(band);
                SotorLog.Info($"Restless Dead: {troops.TotalManCount} waiting skeleton(s) near {village.Name} joined {band.StringId} "
                              + $"({band.MemberRoster.TotalManCount} men).");
                return;
            }
            CampaignVec2 spot = NavigationHelper.FindReachablePointAroundPosition(village.GatePosition, MobileParty.NavigationType.Default, 2f);
            MobileParty created = CreateBand(village, spot, troops, 0);
            if (created != null)
            {
                SotorLog.Info($"Restless Dead: {troops.TotalManCount} waiting skeleton(s) rose as {created.StringId} near {village.Name}.");
            }
        }

        private string EncodeWaiting()
        {
            var groups = new List<string>();
            foreach (WaitingDead w in _waiting)
            {
                var troops = new List<string>();
                foreach (var kv in w.Troops)
                {
                    if (kv.Value > 0) troops.Add(kv.Key + ":" + kv.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
                if (troops.Count > 0) groups.Add(w.VillageId + "|" + string.Join(",", troops));
            }
            return string.Join(";", groups);
        }

        private void DecodeWaiting(string saved)
        {
            _waiting.Clear();
            if (string.IsNullOrEmpty(saved)) return;
            foreach (string g in saved.Split(';'))
            {
                int bar = g.IndexOf('|');
                if (bar <= 0) continue;
                var w = new WaitingDead { VillageId = g.Substring(0, bar) };
                foreach (string t in g.Substring(bar + 1).Split(','))
                {
                    int colon = t.LastIndexOf(':');
                    if (colon <= 0) continue;
                    if (int.TryParse(t.Substring(colon + 1), System.Globalization.NumberStyles.Integer,
                            System.Globalization.CultureInfo.InvariantCulture, out int n) && n > 0)
                    {
                        w.Troops[t.Substring(0, colon)] = n;
                    }
                }
                if (w.Troops.Count > 0) _waiting.Add(w);
            }
        }

        private void WarnOnce(string what, Exception ex)
        {
            if (_warned) return;
            _warned = true;
            SotorLog.Warn($"Restless Dead: {what} failed ({ex.GetType().Name}): {ex.Message}");
        }
    }
}
