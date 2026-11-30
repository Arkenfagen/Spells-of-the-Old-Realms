using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml;
using HarmonyLib;
using Helpers;
using SandBox.Missions.MissionLogics.Hideout;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Conversation;
using TaleWorlds.CampaignSystem.Encounters;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Party.PartyComponents;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.SceneInformationPopupTypes;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.ModuleManager;
using TaleWorlds.MountAndBlade;
using TaleWorlds.ObjectSystem;

namespace SOTOR.CampaignBehaviors
{

    public class SotorHunterHideout : CampaignBehaviorBase
    {
        public const string ClanId = "sotor_silver_hammer";
        public const string InquisitorId = "sotor_wh_inquisitor";
        public const string RowanTemplateId = "sotor_vampire_rowan";
        public const string AssaultScene = "Scene_Levente";

        private const int RowanFaceSeed = 7177;
        private const int OpeningPriority = 655;

        private static readonly (string Id, int Count)[] Band =
        {
            (InquisitorId, 1),
            ("sotor_wh_warrior_priest", 10),
            ("sotor_wh_retinue_headhunter", 8),
            ("sotor_wh_retinue_hunter", 16),
            ("sotor_wh_templar", 18),
            ("sotor_wh_retinue", 20),

            ("sotor_wh_prophet", 4),
            ("sotor_wh_flagellant", 8),
            ("sotor_wh_zealot", 20),
        };

        private const int None = 0, Marked = 1, Won = 2, Done = 3;

        internal static SotorHunterHideout Current { get; private set; }

        public SotorHunterHideout()
        {
            Current = this;
        }

        private string _hideoutId = "";
        private string _originalCulture = "";
        private int _phase;
        private bool _wanted;
        private string _rowanId = "";
        private int _fate;

        private bool _raid;
        private int _raidWeek = -1;

        public override void RegisterEvents()
        {
            CampaignEvents.OnNewGameCreatedEvent.AddNonSerializedListener(this, _ => SotorHunterHideoutPatches.EnsureEarly());
            CampaignEvents.OnGameLoadedEvent.AddNonSerializedListener(this, OnGameLoaded);
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, OnSessionLaunched);
            CampaignEvents.HourlyTickEvent.AddNonSerializedListener(this, HourlyTick);
            CampaignEvents.IsSettlementBusyEvent.AddNonSerializedListener(this, IsSettlementBusy);
            CampaignEvents.OnHideoutBattleCompletedEvent.AddNonSerializedListener(this, OnHideoutBattleCompleted);
            CampaignEvents.OnMissionStartedEvent.AddNonSerializedListener(this, OnMissionStarted);
        }

        public override void SyncData(IDataStore dataStore)
        {
            dataStore.SyncData("_sotorHunterHideoutId", ref _hideoutId);
            dataStore.SyncData("_sotorHunterHideoutCulture", ref _originalCulture);
            dataStore.SyncData("_sotorHunterHideoutPhase", ref _phase);
            dataStore.SyncData("_sotorHunterHideoutWanted", ref _wanted);
            dataStore.SyncData("_sotorHunterHideoutRowan", ref _rowanId);
            dataStore.SyncData("_sotorHunterHideoutFate", ref _fate);
            dataStore.SyncData("_sotorHunterRaid", ref _raid);
            dataStore.SyncData("_sotorHunterRaidWeek", ref _raidWeek);
            dataStore.SyncData("_sotorHunterRaidLevente", ref _raidLevente);
            if (dataStore.IsLoading)
            {
                _hideoutId = _hideoutId ?? "";
                _originalCulture = _originalCulture ?? "";
                _rowanId = _rowanId ?? "";
            }
        }

        public static void Mark()
        {
            var me = Current;
            if (me == null)
            {
                SotorLog.Warn("Hunter hideout: Mark() called with no campaign behavior running.");
                return;
            }
            try
            {
                me.DoMark(true);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Hunter hideout: marking failed ({ex.GetType().Name}): {ex.Message}; tried again in an hour.");
                me._wanted = true;
            }
        }

        internal enum RaidAnswer { None, New, Standing }

        private static int WeekNow => (int)(CampaignTime.Now.ToDays / 7.0);

        internal static RaidAnswer AskRaid(out Settlement near)
        {
            near = null;
            var me = Current;
            if (me == null) return RaidAnswer.None;
            try
            {
                if (me._phase == Marked)
                {
                    if (!me._raid) return RaidAnswer.None;
                    near = NearestTown(me.HeldSettlement);

                    Refresh(me.HeldSettlement);
                    SotorLog.Info($"Hunter raid: the standing hideout {me.HeldSettlement?.Name} marked again on asking.");
                    return RaidAnswer.Standing;
                }

                if (me._phase != None && me._phase != Done) return RaidAnswer.None;
                if (me._raidWeek == WeekNow) return RaidAnswer.None;
                if (EnsureClan() == null) return RaidAnswer.None;

                Settlement pick = me.PickRandomHideout(out bool occupied);
                if (pick == null) { SotorLog.Info("Hunter raid: no hideout free this week."); return RaidAnswer.None; }
                int was = me._phase;
                me._raid = true;
                bool claimed = false;
                try { claimed = me.Claim(pick, occupied); }
                finally
                {

                    if (!claimed) { me._raid = false; me._phase = was; }
                }
                if (!claimed) return RaidAnswer.None;
                me._raidLevente = MBRandom.RandomInt(LeventeOneIn) == 0;
                me._raidWeek = WeekNow;
                me._wanted = false;
                near = NearestTown(pick);
                Announce(pick);
                SotorLog.Info($"Hunter raid: {pick.Name} ({pick.StringId}) given for week {WeekNow}, near {near?.Name}.");
                return RaidAnswer.New;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Hunter raid: could not be given ({ex.GetType().Name}): {ex.Message}");
                return RaidAnswer.None;
            }
        }

        private static Settlement NearestTown(Settlement s)
        {
            if (s == null) return null;
            try { return SettlementHelper.FindNearestSettlementToSettlement(s, MobileParty.NavigationType.Default, x => x.IsTown) ?? s; }
            catch { return s; }
        }

        internal static Hero RowanAnyState => Current?.FindRowan();

        internal static string RowanHeroId => Current?._rowanId ?? "";
        internal static int RowanFate => Current?._fate ?? 0;

        public static Hero RowanHero
        {
            get
            {
                var me = Current;
                if (me == null || me._fate != SotorBloodPath.RowanJoined) return null;
                Hero h = me.FindRowan();
                return h != null && h.IsAlive ? h : null;
            }
        }

        internal static bool IsHeld(Settlement s)
        {
            var me = Current;
            return s != null && me != null && me._phase == Marked && !string.IsNullOrEmpty(me._hideoutId) && s.StringId == me._hideoutId;
        }

        private const int LeventeOneIn = 3;
        private bool _raidLevente;
        internal const string RuinScene = SotorRestlessCryptBehavior.RuinScene;

        internal static bool UsesAssaultScene(Settlement s)
        {
            var me = Current;
            return IsHeld(s) && !me._raid;
        }

        internal static bool UsesRuinScene(Settlement s)
        {
            var me = Current;
            return IsHeld(s) && me._raid && me._raidLevente;
        }

        internal static bool RuinSceneShipped()
        {
            try
            {
                return File.Exists(Path.Combine(ModuleHelper.GetModuleFullPath("SOTOR"), "SceneObj", RuinScene, "scene.xscene"));
            }
            catch
            {
                return false;
            }
        }

        internal static bool AssaultSceneShipped()
        {
            try
            {
                return File.Exists(Path.Combine(ModuleHelper.GetModuleFullPath("SOTOR_Mythic"), "SceneObj", AssaultScene, "scene.xscene"));
            }
            catch
            {
                return false;
            }
        }

        private static CharacterObject Troop(string id) => MBObjectManager.Instance?.GetObject<CharacterObject>(id);

        internal static CharacterObject Inquisitor => Troop(InquisitorId);

        private Settlement HeldSettlement => _phase == Marked && !string.IsNullOrEmpty(_hideoutId) ? Settlement.Find(_hideoutId) : null;

        internal static Clan HammerClan => Clan.FindFirst(c => c.StringId == ClanId);

        private static Clan EnsureClan()
        {
            Clan clan = HammerClan;
            if (clan != null)
            {

                CultureObject own = MBObjectManager.Instance?.GetObject<CultureObject>(HunterCultureId);
                if (own != null && clan.Culture != own)
                {
                    clan.Culture = own;
                    SotorLog.Info($"Hunter hideout: the {clan.Name} clan's culture is {own.StringId} now.");
                }

                try
                {
                    string key = FactionNode()?.Attributes?["banner_key"]?.Value;
                    if (!string.IsNullOrEmpty(key) && clan.Banner?.Serialize() != key)
                    {
                        clan.Banner = new Banner(key);
                        SotorLog.Info($"Hunter hideout: the {clan.Name} clan flies the banner of sotor_vp_hunters.xml now.");
                    }
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Hunter hideout: the clan's banner was not changed ({ex.GetType().Name}): {ex.Message}");
                }
                return clan;
            }
            try
            {
                XmlNode node = FactionNode();
                if (node == null) return null;
                XmlNode spec = node.CloneNode(true);
                var om = MBObjectManager.Instance;
                string culture = Ref(spec, "culture", "Culture.");
                string template = Ref(spec, "default_party_template", "PartyTemplate.");
                if (culture == null || om.GetObject<CultureObject>(culture) == null
                    || template == null || om.GetObject<PartyTemplateObject>(template) == null)
                {
                    SotorLog.Warn($"Hunter hideout: culture '{culture}' or party template '{template}' missing - the Silver Hammer was not added.");
                    return null;
                }
                clan = Clan.CreateClan(ClanId);
                clan.Deserialize(om, spec);
                SotorLog.Info($"Hunter hideout: added the {clan.Name} clan ({clan.StringId}) to a campaign that started without it.");
                return clan;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Hunter hideout: could not add the Silver Hammer ({ex.GetType().Name}): {ex.Message}");
                return null;
            }
        }

        private static XmlNode FactionNode()
        {
            string path = Path.Combine(ModuleHelper.GetModuleFullPath("SOTOR_Mythic"), "ModuleData", "sotor_vp_hunters.xml");
            if (!File.Exists(path))
            {
                SotorLog.Warn($"Hunter hideout: {path} not found - the Silver Hammer cannot be added to this campaign.");
                return null;
            }
            var doc = new XmlDocument();
            doc.Load(path);
            foreach (XmlNode n in doc.SelectNodes("//Faction"))
            {
                if (n.Attributes?["id"]?.Value == ClanId) return n;
            }
            return null;
        }

        private static string Ref(XmlNode node, string attribute, string prefix)
        {
            string v = node.Attributes?[attribute]?.Value;
            if (string.IsNullOrEmpty(v)) return null;
            return v.StartsWith(prefix, StringComparison.Ordinal) ? v.Substring(prefix.Length) : v;
        }

        internal const string HunterCultureId = "sotor_witch_hunters";

        private static CultureObject HunterCulture =>
            HammerClan?.Culture ?? MBObjectManager.Instance?.GetObject<CultureObject>(HunterCultureId)
            ?? MBObjectManager.Instance?.GetObject<CultureObject>("neutral_culture");

        private void OnGameLoaded(CampaignGameStarter starter)
        {
            SotorHunterHideoutPatches.EnsureEarly();
            try
            {

                if (_phase == Marked || _wanted || SotorBloodPath.AtLeast(SotorBloodPath.DragonBlood)) EnsureClan();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Hunter hideout: load check failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void OnSessionLaunched(CampaignGameStarter starter)
        {
            SotorHunterHideoutPatches.Ensure();
            Add(starter);
            try
            {
                RefreshRowan();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Hunter hideout: Rowan's page and face not refreshed ({ex.GetType().Name}): {ex.Message}");
            }
            try
            {
                if (_phase != Marked) return;
                Settlement s = Settlement.Find(_hideoutId);
                if (s == null || !s.IsHideout)
                {
                    SotorLog.Warn($"Hunter hideout: {_hideoutId} is gone from the map; a new hideout will be marked.");
                    _hideoutId = "";
                    _originalCulture = "";
                    _phase = None;
                    _wanted = true;
                    return;
                }

                CultureObject culture = HunterCulture;
                if (culture != null) s.Culture = culture;
                Refresh(s);
                SotorLog.Info($"Hunter hideout: {s.StringId} held by the Silver Hammer ({Describe(s)}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Hunter hideout: session start failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void HourlyTick()
        {
            try
            {
                LetPlayerGo();
                if (_wanted && _phase == None && SotorBloodPath.OnPath && SotorBloodPath.Step == SotorBloodPath.Rescue)
                {
                    if (DoMark(true)) SotorLog.Info("Hunter hideout: marked on a later try.");
                }
                if (_phase == Marked)
                {
                    if (!_raid && SotorBloodPath.AtLeast(SotorBloodPath.Freed))
                    {
                        Abandon("the path moved on without the rescue");
                        return;
                    }
                    Settlement s = HeldSettlement;
                    if (s == null || !s.IsHideout)
                    {
                        _phase = None;
                        _hideoutId = "";
                        _wanted = true;
                        return;
                    }
                    Refresh(s);
                    bool playerThere = MobileParty.MainParty?.CurrentSettlement == s || s.Party?.MapEvent != null
                                       || MobileParty.MainParty?.MapEvent?.MapEventSettlement == s;
                    if (!playerThere) EnsureGarrison(s);
                }
                if (_phase == Won && _fate == 0) TryRowanTalkLater();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Hunter hideout: hourly check failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void IsSettlementBusy(Settlement settlement, object asker, ref int priority)
        {
            if (asker != this && IsHeld(settlement)) priority = Math.Max(priority, 400);
        }

        private bool DoMark(bool announce)
        {
            if (_phase >= Won) return false;
            Settlement held = HeldSettlement;
            if (held != null)
            {
                Refresh(held);
                EnsureGarrison(held);
                if (announce) Announce(held);
                return true;
            }
            _wanted = true;
            if (EnsureClan() == null)
            {
                SotorLog.Warn("Hunter hideout: no Silver Hammer clan; the hideout is tried again in an hour.");
                return false;
            }
            Settlement pick = PickHideout(out bool occupied);
            if (pick == null)
            {
                SotorLog.Warn("Hunter hideout: no hideout could be taken (all held, named, busy or out of reach); tried again in an hour.");
                return false;
            }
            if (!Claim(pick, occupied)) return false;
            _wanted = false;
            _phase = Marked;
            if (announce) Announce(pick);
            return true;
        }

        private Settlement PickHideout(out bool occupied)
        {
            occupied = false;
            MobileParty me = MobileParty.MainParty;
            if (me == null) return null;
            Settlement bestEmpty = null, bestTaken = null;
            float dEmpty = float.MaxValue, dTaken = float.MaxValue;
            foreach (Hideout h in Hideout.All)
            {
                Settlement s = h?.Settlement;
                if (!CanUse(s, out bool taken)) continue;
                float d = s.GatePosition.Distance(me.Position);
                if (taken ? d >= dTaken : d >= dEmpty) continue;
                if (!Reachable(me, s)) continue;
                if (taken) { bestTaken = s; dTaken = d; }
                else { bestEmpty = s; dEmpty = d; }
            }
            if (bestEmpty != null) return bestEmpty;
            occupied = bestTaken != null;
            return bestTaken;
        }

        private Settlement PickRandomHideout(out bool occupied)
        {
            occupied = false;
            MobileParty me = MobileParty.MainParty;
            if (me == null) return null;
            var empty = new List<Settlement>();
            var taken = new List<Settlement>();
            foreach (Hideout h in Hideout.All)
            {
                Settlement s = h?.Settlement;
                if (!CanUse(s, out bool t)) continue;
                (t ? taken : empty).Add(s);
            }
            Settlement pick = TakeReachable(me, empty);
            if (pick != null) return pick;
            pick = TakeReachable(me, taken);
            occupied = pick != null;
            return pick;
        }

        private static Settlement TakeReachable(MobileParty me, List<Settlement> list)
        {
            while (list.Count > 0)
            {
                int i = MBRandom.RandomInt(list.Count);
                Settlement s = list[i];
                list.RemoveAt(i);
                if (Reachable(me, s)) return s;
            }
            return null;
        }

        private static bool Reachable(MobileParty me, Settlement s)
        {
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

        private bool CanUse(Settlement s, out bool occupied)
        {
            occupied = false;
            if (s == null || !s.IsHideout || s.Hideout == null || s.Party == null) return false;
            if (SotorRestlessCryptBehavior.IsCrypt(s) || SotorMythicMenus.IsSanctum(s) || SotorMythicMenus.IsLair(s)) return false;
            if (IsBloodKeep(s) || IsFourberieBase(s)) return false;
            if (!TextObject.IsNullOrEmpty(s.Party.CustomName)) return false;
            if (MobileParty.MainParty?.CurrentSettlement == s || s.Party.MapEvent != null) return false;
            if (s.IsSettlementBusy(this)) return false;
            foreach (MobileParty p in s.Parties)
            {
                if (p == MobileParty.MainParty || p.IsCurrentlyUsedByAQuest) return false;
                if (p.IsBandit || p.IsBanditBossParty) occupied = true;
                else return false;
            }
            return true;
        }

        private static MethodInfo _isKeep;
        private static bool _keepLooked;

        private static bool IsBloodKeep(Settlement s)
        {
            try
            {
                if (!_keepLooked)
                {
                    _keepLooked = true;
                    _isKeep = typeof(SotorHunterHideout).Assembly.GetType("SOTOR.CampaignBehaviors.SotorBloodKeep")
                        ?.GetMethod("IsBloodKeep", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static, null, new[] { typeof(Settlement) }, null);
                }
                return _isKeep != null && _isKeep.Invoke(null, new object[] { s }) is bool b && b;
            }
            catch
            {
                return true;
            }
        }

        private static FieldInfo _crimeBase;
        private static bool _crimeLooked;

        private static bool IsFourberieBase(Settlement s)
        {
            try
            {
                if (!_crimeLooked)
                {
                    _crimeLooked = true;
                    _crimeBase = AccessTools.TypeByName("Fourberie.FourberieBehavior")
                        ?.GetField("_crimeBase", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                }
                return _crimeBase != null && ReferenceEquals(_crimeBase.GetValue(null), s);
            }
            catch
            {
                return true;
            }
        }

        private bool Claim(Settlement s, bool occupied)
        {
            Clan clan = HammerClan;
            CultureObject culture = HunterCulture;
            if (clan == null || culture == null) return false;
            int driven = 0;
            if (occupied)
            {
                foreach (MobileParty p in s.Parties.ToList())
                {
                    if (!(p.IsBandit || p.IsBanditBossParty) || p.ActualClan == clan) continue;
                    DestroyPartyAction.Apply(null, p);
                    driven++;
                }
            }
            string original = s.Culture?.StringId ?? "";
            s.Culture = culture;
            _hideoutId = s.StringId;
            _originalCulture = original;
            _phase = Marked;
            string garrison = EnsureGarrison(s);
            if (Ours(s).Count == 0)
            {
                CultureObject back = MBObjectManager.Instance.GetObject<CultureObject>(original);
                if (back != null) s.Culture = back;
                _hideoutId = "";
                _originalCulture = "";
                _phase = None;
                SotorLog.Warn($"Hunter hideout: no party could be made at {s.Name}; not marked ({garrison}).");
                return false;
            }
            Refresh(s);
            SotorLog.Info($"Hunter hideout: {s.Name} ({s.StringId}) is the Silver Hammer's, {Distance(s)} from you "
                          + $"(was {original}{(driven > 0 ? $", {driven} bandit party(ies) driven off" : ", empty")}); {garrison}.");
            return true;
        }

        private static string Distance(Settlement s)
        {
            try { return ((int)s.GatePosition.Distance(MobileParty.MainParty.Position)).ToString(); }
            catch { return "?"; }
        }

        private static void Announce(Settlement s)
        {
            try
            {
                Settlement town = SettlementHelper.FindNearestSettlementToSettlement(s, MobileParty.NavigationType.Default, x => x.IsTown);
                TextObject text = SotorText.GetObject(Current?._raid == true ? "sotor_vp2_hh_raid_marked" : "sotor_vp2_hh_marked");
                text.SetTextVariable("SETTLEMENT", town?.Name ?? s.Name);
                MBInformationManager.AddQuickInformation(text, 2000, Inquisitor, null, "");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Hunter hideout: notice failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void Refresh(Settlement s)
        {
            if (s == null) return;
            SotorGameCompat.SpotHideout(s);
            s.IsVisible = true;

            if (s.Party != null && TextObject.IsNullOrEmpty(s.Party.CustomName))
            {
                s.Party.SetCustomName(SotorText.GetObject("sotor_vp2_hh_name"));
                s.Party.SetVisualAsDirty();
            }
            try
            {
                var tracker = Campaign.Current?.VisualTrackerManager;
                if (tracker != null && !tracker.CheckTracked(s)) tracker.RegisterObject(s);
            }
            catch
            {

            }
        }

        private void Release(Settlement s, bool destroyGarrison, string why)
        {
            if (s != null)
            {
                if (destroyGarrison)
                {
                    foreach (MobileParty p in Ours(s)) DestroyPartyAction.Apply(null, p);
                }
                CultureObject back = string.IsNullOrEmpty(_originalCulture) ? null : MBObjectManager.Instance.GetObject<CultureObject>(_originalCulture);
                if (back != null) s.Culture = back;
                TextObject ours = SotorText.GetObject("sotor_vp2_hh_name");
                if (s.Party != null && !TextObject.IsNullOrEmpty(s.Party.CustomName) && s.Party.CustomName.Value == ours.Value)
                {
                    s.Party.SetCustomName(null);
                    s.Party.SetVisualAsDirty();
                }
                try { Campaign.Current?.VisualTrackerManager?.RemoveTrackedObject(s); } catch { }
            }
            SotorLog.Info($"Hunter hideout: {(s?.StringId ?? _hideoutId)} let go ({why}); its culture is {(_originalCulture == "" ? "unchanged" : _originalCulture)} again.");
            _hideoutId = "";
            _originalCulture = "";
        }

        private void Abandon(string why)
        {
            Release(HeldSettlement, true, why);
            _phase = None;
            _wanted = false;
        }

        private static List<MobileParty> Ours(Settlement s)
        {
            var list = new List<MobileParty>();
            Clan clan = HammerClan;
            if (s == null || clan == null) return list;
            foreach (MobileParty p in s.Parties)
            {
                if (p != null && p.IsActive && p.ActualClan == clan) list.Add(p);
            }
            return list;
        }

        private static int PartiesWanted()
        {
            int infest = 2;
            try { infest = Campaign.Current.Models.BanditDensityModel.NumberOfMinimumBanditPartiesInAHideoutToInfestIt; } catch { }
            return Math.Max(2, infest);
        }

        internal static string EnsureGarrison(Settlement s)
        {
            Clan clan = HammerClan;
            if (s == null || s.Hideout == null || clan == null) return "no clan or hideout";
            List<MobileParty> parties = Ours(s);
            int healed = 0;
            var present = new Dictionary<string, int>();
            foreach (MobileParty p in parties)
            {
                foreach (TroopRosterElement e in p.MemberRoster.GetTroopRoster().ToList())
                {
                    if (e.Character == null) continue;
                    if (e.WoundedNumber > 0)
                    {
                        p.MemberRoster.AddToCounts(e.Character, 0, false, -e.WoundedNumber);
                        healed += e.WoundedNumber;
                    }
                    present.TryGetValue(e.Character.StringId, out int n);
                    present[e.Character.StringId] = n + e.Number;
                }
            }
            var missing = new List<CharacterObject>();
            foreach (var (id, count) in Band)
            {
                CharacterObject troop = Troop(id);
                if (troop == null) continue;
                present.TryGetValue(id, out int have);
                for (int i = have; i < count; i++) missing.Add(troop);
            }
            int addedTotal = missing.Count;
            int want = PartiesWanted();
            int made = 0;
            while (parties.Count < want)
            {
                int left = want - parties.Count;
                int share = left <= 1 ? missing.Count : (missing.Count + left - 1) / left;
                TroopRoster roster = TroopRoster.CreateDummyTroopRoster();
                for (int i = 0; i < share && missing.Count > 0; i++)
                {
                    roster.AddToCounts(missing[0], 1);
                    missing.RemoveAt(0);
                }
                if (roster.TotalManCount == 0)
                {

                    MobileParty big = parties.OrderByDescending(p => p.MemberRoster.TotalManCount).FirstOrDefault();
                    TroopRosterElement pick = big == null ? default : big.MemberRoster.GetTroopRoster()
                        .FirstOrDefault(e => e.Character != null && e.Character.StringId != InquisitorId && e.Number > 0);
                    if (pick.Character == null || big.MemberRoster.TotalManCount <= 1) break;
                    big.MemberRoster.AddToCounts(pick.Character, -1);
                    roster.AddToCounts(pick.Character, 1);
                }
                MobileParty made1 = MakeParty(clan, s, roster);
                if (made1 == null) break;
                parties.Add(made1);
                made++;
            }
            foreach (CharacterObject troop in missing)
            {
                MobileParty smallest = parties.OrderBy(p => p.MemberRoster.TotalManCount).FirstOrDefault();
                if (smallest == null) break;
                smallest.MemberRoster.AddToCounts(troop, 1);
            }
            foreach (MobileParty p in parties)
            {
                if (!p.IsCurrentlyUsedByAQuest) p.SetPartyUsedByQuest(true);
                if (p.Ai != null && !p.Ai.IsDisabled) p.Ai.DisableAi();
                p.Party.SetVisualAsDirty();
            }
            int men = parties.Sum(p => p.MemberRoster.TotalManCount);
            if (healed == 0 && addedTotal == 0 && made == 0) return $"{men} men in {parties.Count} parties, at strength";
            string report = $"{men} men in {parties.Count} parties ({made} party(ies) made, {addedTotal} man/men added, {healed} healed)";
            SotorLog.Info($"Hunter hideout: the band at {s.StringId} back to strength: {report}.");
            return report;
        }

        private static MobileParty MakeParty(Clan clan, Settlement s, TroopRoster troops)
        {
            try
            {
                MobileParty p = BanditPartyComponent.CreateBanditParty(clan.StringId + "_1", clan, s.Hideout, false,
                    clan.DefaultPartyTemplate, s.GatePosition);
                if (p == null) return null;
                p.MemberRoster.Clear();
                p.MemberRoster.Add(troops);
                p.ActualClan = clan;
                p.Aggressiveness = 0f;
                p.SetPartyUsedByQuest(true);
                EnterSettlementAction.ApplyForParty(p, s);
                p.Ai.DisableAi();
                p.Party.SetVisualAsDirty();
                return p;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Hunter hideout: a party at {s?.Name} could not be made ({ex.GetType().Name}): {ex.Message}");
                return null;
            }
        }

        private static string Describe(Settlement s)
        {
            var parts = new List<string>();
            foreach (MobileParty p in Ours(s)) parts.Add(p.MemberRoster.TotalManCount.ToString());
            return parts.Count == 0 ? "no parties" : $"{parts.Count} parties of {string.Join("+", parts)} men";
        }

        private void OnMissionStarted(IMission iMission)
        {
            try
            {
                if (!(iMission is Mission mission)) return;
                Settlement s = SotorRestlessCryptBehavior.FightSettlement();
                if (!IsHeld(s)) return;
                ResetMissionLines(mission);
                CharacterObject inquisitor = Inquisitor;
                if (inquisitor == null) return;
                var ambush = mission.GetMissionBehavior<HideoutAmbushMissionController>();
                if (ambush != null)
                {
                    ambush.SetOverriddenHideoutBossCharacterObject(inquisitor);
                    SotorLog.Info($"Hunter hideout: sneaking into {s.StringId}; the Inquisitor is the boss.");
                    return;
                }
                var assault = mission.GetMissionBehavior<HideoutMissionController>();
                if (assault == null) return;
                if (InquisitorInBossWave(out string why))
                {
                    assault.SetOverriddenHideoutBossCharacterObject(inquisitor);
                    SotorLog.Info($"Hunter hideout: assaulting {s.StringId}; the Inquisitor is the boss ({why}).");
                }
                else
                {
                    SotorLog.Warn($"Hunter hideout: assaulting {s.StringId}; the Inquisitor may not be in the boss wave ({why}); native picks the boss, the postfix prefers him.");
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Hunter hideout: could not name the boss ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static bool InquisitorInBossWave(out string why)
        {
            CharacterObject inq = Inquisitor;
            MapEvent ev = MapEvent.PlayerMapEvent;
            why = "no map event";
            if (inq == null || ev == null) return false;
            int total = 0, above = 0, peers = 0, him = 0, heroes = 0;
            foreach (MapEventParty mp in ev.PartiesOnSide(BattleSideEnum.Defender))
            {
                if (mp?.Party == null || !mp.Party.IsMobile) continue;
                foreach (TroopRosterElement e in mp.Party.MemberRoster.GetTroopRoster())
                {
                    if (e.Character == null) continue;
                    int healthy = e.Number - e.WoundedNumber;
                    if (healthy <= 0) continue;
                    total += healthy;
                    if (e.Character.IsHero) { heroes += healthy; continue; }
                    if (e.Character == inq) him += healthy;
                    else if (e.Character.Level > inq.Level) above += healthy;
                    else if (e.Character.Level == inq.Level) peers += healthy;
                }
            }
            var model = Campaign.Current.Models.BanditDensityModel;
            int first = Math.Min((int)Math.Floor(total * model.SpawnPercentageForFirstFightInHideoutMission), model.NumberOfMaximumTroopCountForFirstFightInHideout);
            int bossWave = total - first - heroes;
            why = $"{total} men, first wave {first}, boss wave {bossWave}; {above} above his level, {peers} beside it";
            return him > 0 && above + peers + 1 <= bossWave;
        }

        private static Mission _linesMission;
        private static bool _bark1, _bark2, _lastWords;
        private static float _bark1At;

        private static void ResetMissionLines(Mission m)
        {
            _linesMission = m;
            _bark1 = _bark2 = _lastWords = false;
            _bark1At = 0f;
        }

        private static void EnsureLinesFor(Mission m)
        {
            if (m != _linesMission) ResetMissionLines(m);
        }

        internal static void OnGuardAlarmed(Agent agent)
        {
            Mission m = Mission.Current;
            if (m == null) return;
            EnsureLinesFor(m);
            if (!_bark1)
            {
                _bark1 = true;
                _bark1At = m.CurrentTime;
                Bark("sotor_vp_s7_at_the_cell_1", agent.Character);
            }
            else if (!_bark2 && m.CurrentTime - _bark1At >= 6f)
            {
                _bark2 = true;
                Bark("sotor_vp_s7_at_the_cell_2", agent.Character);
            }
        }

        internal static void OnInquisitorDown(Agent agent)
        {
            Mission m = Mission.Current;
            if (m == null) return;
            EnsureLinesFor(m);
            if (_lastWords) return;
            _lastWords = true;
            Bark("sotor_vp_s7_at_the_cell_3", agent.Character);
            SotorLog.Info("Hunter hideout: the Inquisitor is down.");
        }

        private static void Bark(string id, BasicCharacterObject speaker)
        {
            try
            {
                TextObject line = SotorText.GetObject(id);
                MBInformationManager.AddQuickInformation(line, 2500, speaker, null, "");

                CharacterObject voice = Inquisitor;
                if (voice != null) SotorVoiceActingCompat.Speak(null, voice, line.ToString());
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Hunter hideout: line {id} failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void OnHideoutBattleCompleted(BattleSideEnum winnerSide, HideoutEventComponent component, HideoutEventComponent.HideoutBattleEndState state)
        {
            try
            {
                Settlement s = component?.MapEvent?.MapEventSettlement;
                if (!IsHeld(s)) return;
                MobileParty attacker = s.LastAttackerParty;
                if (attacker == null || !attacker.IsMainParty) return;
                if ((state == HideoutEventComponent.HideoutBattleEndState.Victory || state == HideoutEventComponent.HideoutBattleEndState.SendTroops) && _raid)
                {

                    Settlement town = NearestTown(s);
                    _phase = Done;
                    _raid = false;
                    Release(s, false, "a raid cleared");
                    try
                    {
                        TextObject t = SotorText.GetObject("sotor_vp2_hh_raid_cleared");
                        t.SetTextVariable("SETTLEMENT", town?.Name ?? s.Name);
                        MBInformationManager.AddQuickInformation(t);
                    }
                    catch { }
                    return;
                }
                if (state == HideoutEventComponent.HideoutBattleEndState.Victory || state == HideoutEventComponent.HideoutBattleEndState.SendTroops)
                {
                    _phase = Won;
                    Release(s, false, state == HideoutEventComponent.HideoutBattleEndState.Victory ? "cleared by you" : "cleared by your men");
                    OpenRowanTalk(TalkMode.Freed);
                    return;
                }
                SotorLog.Info($"Hunter hideout: the fight at {s.StringId} ended {state}; the hunters stay for a retry.");
                LetPlayerGo();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Hunter hideout: the fight's end failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void LetPlayerGo()
        {
            Hero me = Hero.MainHero;
            if (me == null || !me.IsPrisoner || string.IsNullOrEmpty(_hideoutId)) return;
            MobileParty captor = me.PartyBelongedToAsPrisoner?.MobileParty;
            if (captor == null || captor.ActualClan?.StringId != ClanId) return;
            if (captor.CurrentSettlement?.StringId != _hideoutId && captor.HomeSettlement?.StringId != _hideoutId) return;
            EndCaptivityAction.ApplyByPeace(me, null);
            MBInformationManager.AddQuickInformation(SotorText.GetObject(_raid ? "sotor_vp2_hh_raid_escaped" : "sotor_vp2_hh_escaped"), 0, Inquisitor, null, "");
            SotorLog.Info("Hunter hideout: the hunters beat you; you were let go (native's rescue-quest rule).");
        }

        private enum TalkMode { None, Freed, BackedOut }

        private static TalkMode _talkMode = TalkMode.None;

        private Hero FindRowan()
        {
            if (string.IsNullOrEmpty(_rowanId) || Campaign.Current == null) return null;
            return Campaign.Current.CampaignObjectManager.Find<Hero>(_rowanId);
        }

        private Hero EnsureRowanHero(bool list = true)
        {
            Hero h = FindRowan();
            if (h != null) return h;
            CharacterObject template = Troop(RowanTemplateId);
            if (template == null)
            {
                SotorLog.Warn($"Hunter hideout: no {RowanTemplateId} troop; Rowan cannot talk.");
                return null;
            }
            BodyProperties face = SOTOR.AbilitySystem.Missions.SotorVampireHouse.RowanBody(template);
            int age = SOTOR.AbilitySystem.Missions.SotorVampireHouse.RowanAge;
            Settlement born = SettlementHelper.FindNearestSettlementToMobileParty(MobileParty.MainParty, MobileParty.NavigationType.Default, x => x.IsTown);
            h = HeroCreator.CreateSpecialHero(template, born, null, null, age);
            h.SetName(template.Name, template.Name);
            h.StaticBodyProperties = face.StaticProperties;
            h.Weight = face.Weight;
            h.Build = face.Build;
            if (template.Culture != null) h.Culture = template.Culture;
            h.ChangeState(Hero.CharacterStates.Disabled);
            if (list) List(h);
            _rowanId = h.StringId;
            Develop(h);
            SotorLog.Info($"Hunter hideout: Rowan made a hero ({h.StringId}, aged {(int)h.Age}, face {RowanFaceSeed}, listed {list}).");

            SotorVoiceActingCompat.ApplyPreferences(SotorMythicPathBehavior.Current);
            return h;
        }

        private static void List(Hero h)
        {
            h.HiddenInEncyclopedia = false;
            if (h.CharacterObject != null) h.CharacterObject.HiddenInEncyclopedia = false;
            if (!h.HasMet) h.SetHasMet();
        }

        private static void Develop(Hero h)
        {
            if (h?.HeroDeveloper == null || !h.IsAlive) return;
            try
            {
                CharacterObject template = Troop(RowanTemplateId);
                if (template != null)
                {
                    foreach (SkillObject skill in TaleWorlds.CampaignSystem.Extensions.Skills.All)
                    {
                        int want = template.GetSkillValue(skill);
                        if (want > h.GetSkillValue(skill)) h.HeroDeveloper.SetInitialSkillLevel(skill, want);
                    }
                }
                int perksBefore = TaleWorlds.CampaignSystem.CharacterDevelopment.PerkObject.All.Count(p => h.GetPerkValue(p));
                h.HeroDeveloper.DevelopCharacterStats();
                int perksAfter = TaleWorlds.CampaignSystem.CharacterDevelopment.PerkObject.All.Count(p => h.GetPerkValue(p));
                if (perksAfter != perksBefore)
                    SotorLog.Info($"Hunter hideout: Rowan ({h.StringId}) developed: {perksAfter} perks (was {perksBefore}), level {h.Level}, health {h.MaxHitPoints}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Hunter hideout: Rowan's perks could not be set ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static Hero RowanForHouse()
        {
            try
            {
                var me = Current;
                if (me == null || me._fate == SotorBloodPath.RowanDrained) return me?.FindRowan();
                Hero h = me.EnsureRowanHero(SotorBloodPath.Flag(SotorBloodPathDialogs.KRowanMet));
                SotorAgelessVampires.Refresh();
                return h != null && h.IsAlive ? h : null;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Hunter hideout: Rowan's hero for the house failed ({ex.GetType().Name}): {ex.Message}");
                return null;
            }
        }

        internal static void MeetRowan()
        {
            try
            {
                Hero h = Current?.EnsureRowanHero();
                if (h != null) List(h);
                SotorAgelessVampires.Refresh();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Hunter hideout: Rowan's hero could not be made at the house ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void RefreshRowan()
        {
            Hero h = FindRowan();
            if (h == null)
            {
                if (_fate == 0 && SotorBloodPath.Flag(SotorBloodPathDialogs.KRowanMet)) EnsureRowanHero();
                return;
            }

            if (_fate != 0 || SotorBloodPath.Flag(SotorBloodPathDialogs.KRowanMet)) List(h);
            Develop(h);

            int want = SOTOR.AbilitySystem.Missions.SotorVampireHouse.RowanAge;
            if (h.IsAlive && h.Age < want - 5)
            {
                h.SetBirthDay(CampaignTime.YearsFromNow(-want));
                SotorLog.Info($"Hunter hideout: Rowan ({h.StringId}) is {want} now.");
            }
            CharacterObject template = Troop(RowanTemplateId);
            if (template == null) return;
            StaticBodyProperties face = SOTOR.AbilitySystem.Missions.SotorVampireHouse.RowanBody(template).StaticProperties;
            if (face.Equals(h.StaticBodyProperties)) return;
            h.StaticBodyProperties = face;
            SotorLog.Info($"Hunter hideout: Rowan ({h.StringId}) has the house's face again.");
        }

        private bool OpenRowanTalk(TalkMode mode)
        {
            Hero rowan = EnsureRowanHero();
            if (rowan == null) return false;
            _talkMode = mode;
            try
            {
                CampaignMapConversation.OpenConversation(
                    new ConversationCharacterData(CharacterObject.PlayerCharacter, PartyBase.MainParty),
                    new ConversationCharacterData(rowan.CharacterObject, null, true, true));
                SotorLog.Info($"Hunter hideout: Rowan's talk opened ({mode}).");
                return true;
            }
            catch (Exception ex)
            {
                _talkMode = TalkMode.None;
                SotorLog.Warn($"Hunter hideout: Rowan's talk could not open ({ex.GetType().Name}): {ex.Message}; tried again later.");
                return false;
            }
        }

        private void TryRowanTalkLater()
        {
            if (Mission.Current != null || Hero.MainHero == null || Hero.MainHero.IsPrisoner) return;
            if (Campaign.Current.ConversationManager.IsConversationFlowActive || Campaign.Current.ConversationManager.IsConversationInProgress) return;
            if (MobileParty.MainParty?.MapEvent != null || PlayerEncounter.Current != null) return;
            OpenRowanTalk(_talkMode == TalkMode.BackedOut ? TalkMode.BackedOut : TalkMode.Freed);
        }

        private static bool RowanTalk(TalkMode mode)
        {
            var me = Current;
            if (me == null || _talkMode != mode || me._phase != Won) return false;
            Hero rowan = me.FindRowan();
            return rowan != null && Hero.OneToOneConversationHero == rowan;
        }

        private static bool RowanTalkAny() => RowanTalk(TalkMode.Freed) || RowanTalk(TalkMode.BackedOut);

        private void Finish(int fate, string what)
        {
            _fate = fate;
            _phase = Done;
            _talkMode = TalkMode.None;
            SotorLog.Info($"Hunter hideout: Rowan's fate: {what}.");
            try
            {
                SotorBloodPath.OnRescued(fate);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Hunter hideout: the path was not told ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void Join()
        {
            Hero rowan = FindRowan();
            if (rowan == null || !rowan.IsAlive) return;
            try
            {
                if (rowan.Occupation != Occupation.Wanderer) rowan.SetNewOccupation(Occupation.Wanderer);
                rowan.HiddenInEncyclopedia = false;
                if (rowan.CharacterObject != null) rowan.CharacterObject.HiddenInEncyclopedia = false;
                rowan.SetHasMet();
                rowan.ChangeState(Hero.CharacterStates.Active);
                AddCompanionAction.Apply(Clan.PlayerClan, rowan);
                AddHeroToPartyAction.Apply(rowan, MobileParty.MainParty, true);
                if (rowan.HitPoints < rowan.MaxHitPoints) rowan.HitPoints = rowan.MaxHitPoints;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Hunter hideout: Rowan could not join ({ex.GetType().Name}): {ex.Message}");
            }
            Finish(SotorBloodPath.RowanJoined, $"joined you ({rowan.StringId}, in your party: {rowan.PartyBelongedTo == MobileParty.MainParty})");

            SotorRowanGuard.OnJoined();
        }

        private void Drain()
        {
            Hero rowan = FindRowan();
            if (rowan == null || !rowan.IsAlive) return;
            try
            {
                var native = HeroExecutionSceneNotificationData.CreateForPlayerExecutingHero(rowan, null, SceneNotificationData.RelevantContextType.Any, true);
                MBInformationManager.ShowSceneNotification(new SotorRowanExecutionScene(native, struck => AfterExecutionScene(rowan, struck)));
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Hunter hideout: the execution scene failed ({ex.GetType().Name}): {ex.Message}; native's execution without it.");
                AfterExecutionScene(rowan, true);
            }
        }

        private void AfterExecutionScene(Hero rowan, bool struck)
        {
            if (!struck)
            {
                SotorLog.Info("Hunter hideout: you backed out of Rowan's execution.");
                SotorNextFrame.Run(() => OpenRowanTalk(TalkMode.BackedOut));
                return;
            }
            try
            {
                if (rowan.IsAlive) KillCharacterAction.ApplyByExecution(rowan, Hero.MainHero, true, true);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Hunter hideout: Rowan's execution failed ({ex.GetType().Name}): {ex.Message}");
            }
            if (rowan.IsAlive)
            {
                SotorLog.Warn("Hunter hideout: Rowan did not die (another mod refused it); back to the talk.");
                SotorNextFrame.Run(() => OpenRowanTalk(TalkMode.BackedOut));
                return;
            }
            Finish(SotorBloodPath.RowanDrained, "drained (executed by you)");
        }

        private void SendAway()
        {
            Hero rowan = FindRowan();
            try
            {
                if (rowan != null && rowan.IsAlive && rowan.HeroState != Hero.CharacterStates.Disabled) rowan.ChangeState(Hero.CharacterStates.Disabled);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Hunter hideout: Rowan's leaving failed ({ex.GetType().Name}): {ex.Message}");
            }
            Finish(SotorBloodPath.RowanSentAway, "sent away (\"start me own cheese business\")");
        }

        private static CampaignGameStarter _addedTo;

        public static void Add(CampaignGameStarter s)
        {
            if (s == null || ReferenceEquals(_addedTo, s)) return;
            _addedTo = s;
            try
            {
                AddBoss(s);
                AddRowan(s);
                SotorLog.Info("Hunter hideout: the Inquisitor's and Rowan's lines added.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Hunter hideout: lines could not be added ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void AddBoss(CampaignGameStarter s)
        {
            const string choice = "sotor_vp2_hh_boss_choice";

            s.AddDialogLine("sotor_vp2_hh_boss_raid", "start", choice, SotorText.Get("sotor_vp2_hh_boss_raid"), () => InBossTalk() && Current?._raid == true, null, OpeningPriority + 1);
            s.AddDialogLine("sotor_vp2_hh_boss", "start", choice, SotorText.Get("sotor_vp_s7_at_the_cell_4"), InBossTalk, null, OpeningPriority);
            s.AddPlayerLine("sotor_vp2_hh_boss_duel", choice, "close_window", SotorText.Get("sotor_vp_s7_at_the_cell_opt_a"), null, StartDuel, 101);
            s.AddPlayerLine("sotor_vp2_hh_boss_battle", choice, "close_window", SotorText.Get("sotor_vp_s7_at_the_cell_opt_b"), null, StartBattle, 100, HasMen);
        }

        private static bool InBossTalk()
        {
            try
            {
                Mission m = Mission.Current;
                if (m == null) return false;
                if (m.GetMissionBehavior<HideoutMissionController>() == null && m.GetMissionBehavior<HideoutAmbushMissionController>() == null) return false;
                Settlement s = PlayerEncounter.EncounteredParty?.Settlement ?? SotorRestlessCryptBehavior.FightSettlement();
                return IsHeld(s);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Hunter hideout: boss talk check failed ({ex.GetType().Name}): {ex.Message}; native's line stands.");
                return false;
            }
        }

        private static void StartDuel()
        {
            Mission m = Mission.Current;
            if (m?.GetMissionBehavior<HideoutMissionController>() != null)
                Campaign.Current.ConversationManager.ConversationEndOneShot += HideoutMissionController.StartBossFightDuelMode;
            else if (m?.GetMissionBehavior<HideoutAmbushMissionController>() != null)
                Campaign.Current.ConversationManager.ConversationEndOneShot += HideoutAmbushMissionController.StartBossFightDuelMode;
            Campaign.Current.ConversationManager.ConversationEndOneShot += SteelTheInquisitor;
            SotorLog.Info("Hunter hideout: the duel with the Inquisitor.");
        }

        internal const float InquisitorHealthFactor = 3f;

        private static void SteelTheInquisitor()
        {
            try
            {
                Mission m = Mission.Current;
                if (m == null) return;
                foreach (Agent a in m.Agents)
                {
                    if (a == null || !a.IsActive() || !a.IsHuman || a.Character?.StringId != InquisitorId) continue;
                    float hp = a.HealthLimit * InquisitorHealthFactor;
                    a.BaseHealthLimit = hp;
                    a.HealthLimit = hp;
                    a.Health = hp;
                    SotorLog.Info($"Hunter hideout: the Inquisitor's health tripled for the boss fight ({hp:0}).");
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Hunter hideout: the Inquisitor's health was not raised ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void StartBattle()
        {
            Mission m = Mission.Current;
            if (m?.GetMissionBehavior<HideoutMissionController>() != null)
                Campaign.Current.ConversationManager.ConversationEndOneShot += HideoutMissionController.StartBossFightBattleMode;
            else if (m?.GetMissionBehavior<HideoutAmbushMissionController>() != null)
                Campaign.Current.ConversationManager.ConversationEndOneShot += HideoutAmbushMissionController.StartBossFightBattleMode;
            Campaign.Current.ConversationManager.ConversationEndOneShot += SteelTheInquisitor;
            SotorLog.Info("Hunter hideout: the Inquisitor and his hunters, all at once.");
        }

        private static bool HasMen(out TextObject explanation)
        {
            explanation = TextObject.GetEmpty();
            foreach (Agent a in Mission.Current.PlayerTeam.ActiveAgents)
            {
                if (!a.IsMount && a.Character != CharacterObject.PlayerCharacter) return true;
            }
            explanation = SotorText.GetObject("sotor_vp2_hh_no_men");
            return false;
        }

        private static void AddRowan(CampaignGameStarter s)
        {
            const int P = OpeningPriority + 5;
            const string q1 = "sotor_vp2_hh_q1", fate = "sotor_vp2_hh_fate", kill = "sotor_vp2_hh_kill";
            s.AddDialogLine("sotor_vp2_hh_freed_1", "start", q1, SotorText.Get("sotor_vp_s7_freed_1"), () => RowanTalk(TalkMode.Freed), null, P);
            s.AddDialogLine("sotor_vp2_hh_freed_9", "start", fate, SotorText.Get("sotor_vp_s7_freed_2"), () => RowanTalk(TalkMode.BackedOut), null, P);

            s.AddPlayerLine("sotor_vp2_hh_opt_a", q1, "sotor_vp2_hh_a", SotorText.Get("sotor_vp_s7_freed_opt_a"), null, null, 101);
            s.AddPlayerLine("sotor_vp2_hh_opt_b", q1, "sotor_vp2_hh_b", SotorText.Get("sotor_vp_s7_freed_opt_b"), null, null, 100);
            s.AddDialogLine("sotor_vp2_hh_freed_2", "sotor_vp2_hh_a", "sotor_vp2_hh_4", SotorText.Get("sotor_vp_s7_freed_3"), RowanTalkAny, null, P);
            s.AddDialogLine("sotor_vp2_hh_freed_3", "sotor_vp2_hh_b", "sotor_vp2_hh_4", SotorText.Get("sotor_vp_s7_freed_4"), RowanTalkAny, null, P);
            s.AddDialogLine("sotor_vp2_hh_freed_4", "sotor_vp2_hh_4", "sotor_vp2_hh_5", SotorText.Get("sotor_vp_s7_freed_5"), RowanTalkAny, null, P);
            s.AddDialogLine("sotor_vp2_hh_freed_5", "sotor_vp2_hh_5", "sotor_vp2_hh_6", SotorText.Get("sotor_vp_s7_freed_6"), RowanTalkAny, null, P);
            s.AddDialogLine("sotor_vp2_hh_freed_6", "sotor_vp2_hh_6", fate, SotorText.Get("sotor_vp_s7_freed_7"), RowanTalkAny, null, P);

            s.AddPlayerLine("sotor_vp2_hh_opt_c", fate, "sotor_vp2_hh_c", SotorText.Get("sotor_vp_s7_freed_opt_c"), null,
                () => After(me => me.Join()), 101);
            s.AddPlayerLine("sotor_vp2_hh_opt_d", fate, "sotor_vp2_hh_d", SotorText.Get("sotor_vp_s7_freed_opt_d"),
                () => SotorBloodPath.Flag(SotorBloodPath.KElderSuggestedKill), null, 100);
            s.AddDialogLine("sotor_vp2_hh_freed_7", "sotor_vp2_hh_c", "close_window", SotorText.Get("sotor_vp_s7_freed_8"), RowanTalkAny, null, P);
            s.AddDialogLine("sotor_vp2_hh_freed_8", "sotor_vp2_hh_d", kill, SotorText.Get("sotor_vp_s7_freed_9"), RowanTalkAny, null, P);

            s.AddPlayerLine("sotor_vp2_hh_opt_d1", kill, "close_window", SotorText.Get("sotor_vp_s7_freed_opt_d1"), null,
                () => After(me => SotorNextFrame.Run(me.Drain)), 101);
            s.AddPlayerLine("sotor_vp2_hh_opt_d2", kill, "sotor_vp2_hh_d2", SotorText.Get("sotor_vp_s7_freed_opt_d2"), null,
                () => After(me => me.SendAway()), 100);
            s.AddDialogLine("sotor_vp2_hh_freed_10", "sotor_vp2_hh_d2", "close_window", SotorText.Get("sotor_vp_s7_freed_10"), RowanTalkAny, null, P);
        }

        private static void After(Action<SotorHunterHideout> act)
        {
            var me = Current;
            if (me == null) return;
            Campaign.Current.ConversationManager.ConversationEndOneShot += () =>
            {
                try
                {
                    act(me);
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Hunter hideout: Rowan's answer failed ({ex.GetType().Name}): {ex.Message}");
                }
            };
        }

        internal string ConsoleStatus()
        {
            Settlement s = Settlement.Find(_hideoutId ?? "");
            return $"phase {_phase} (0 none, 1 marked, 2 won/talk pending, 3 done), wanted {_wanted}, hideout {(s == null ? "none" : $"{s.Name} ({s.StringId}, {Describe(s)}, culture {s.Culture?.StringId})")}, "
                   + $"Rowan {(_rowanId == "" ? "no hero" : _rowanId)}, fate {_fate}, path step {SotorBloodPath.Step}, Elder's [D] heard {SotorBloodPath.Flag(SotorBloodPath.KElderSuggestedKill)}.";
        }

        internal string ConsoleGo()
        {
            Settlement s = HeldSettlement;
            if (s == null) return "No hideout held. Use sotor.vp_hideout mark.";
            MobileParty.MainParty.Position = s.GatePosition;
            return $"Moved to {s.Name}'s gate. Assault by day, sneak in by night.";
        }

        internal string ConsoleWin()
        {
            Settlement s = HeldSettlement;
            if (s == null) return "No hideout held.";
            if (_raid)
            {

                _raid = false;
                _phase = Done;
                Release(s, true, "console win (raid)");
                return "The raid's hideout is cleared.";
            }
            _phase = Won;
            Release(s, true, "console win");
            return OpenRowanTalk(TalkMode.Freed) ? "The hunters are gone; Rowan's talk is open." : "The hunters are gone; Rowan's talk could not open (see the log).";
        }

        internal string ConsoleReset()
        {
            Settlement s = HeldSettlement;
            if (s != null) Release(s, true, "console reset");
            _phase = None;
            _wanted = false;
            _fate = 0;
            _talkMode = TalkMode.None;
            _raid = false;
            _raidWeek = -1;
            return "Reset (Rowan's hero, if made, is left as he is; the path step is not changed).";
        }
    }

    public class SotorRowanExecutionScene : SceneNotificationData
    {
        private readonly HeroExecutionSceneNotificationData _native;
        private readonly Action<bool> _onClose;
        private bool _struck, _closed;

        public SotorRowanExecutionScene(HeroExecutionSceneNotificationData native, Action<bool> onClose)
        {
            _native = native;
            _onClose = onClose;
        }

        public override string SceneID => _native.SceneID;
        public override TextObject TitleText => _native.TitleText;
        public override TextObject AffirmativeText => _native.AffirmativeText;
        public override TextObject AffirmativeTitleText => _native.AffirmativeTitleText;
        public override TextObject AffirmativeDescriptionText => _native.AffirmativeDescriptionText;
        public override TextObject AffirmativeHintText => _native.AffirmativeHintText;
        public override TextObject AffirmativeHintTextExtended => _native.AffirmativeHintTextExtended;
        public override TextObject NegativeText => _native.NegativeText;
        public override bool IsAffirmativeOptionShown => true;
        public override bool IsNegativeOptionShown => true;
        public override RelevantContextType RelevantContext => RelevantContextType.Any;

        public override SceneNotificationCharacter[] GetSceneNotificationCharacters() =>
            SotorExecutionLook.Characters(_native.Victim, _native.Executer) ?? _native.GetSceneNotificationCharacters();

        public override void OnAffirmativeAction() => _struck = true;

        public override void OnNegativeAction() => Close(false);

        public override void OnCloseAction() => Close(_struck);

        private void Close(bool struck)
        {
            if (_closed) return;
            _closed = true;
            try
            {
                _onClose?.Invoke(struck);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Hunter hideout: the execution scene's close step failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }

    public static class SotorHunterHideoutConsole
    {
        [CommandLineFunctionality.CommandLineArgumentFunction("vp_hideout", "sotor")]
        public static string Run(List<string> args)
        {
            if (!CampaignCheats.CheckCheatUsage(ref CampaignCheats.ErrorType)) return CampaignCheats.ErrorType;
            var me = SotorHunterHideout.Current;
            if (Campaign.Current == null || me == null) return "Load a campaign first.";
            string what = args != null && args.Count > 0 ? args[0].ToLowerInvariant() : "status";
            try
            {
                switch (what)
                {
                    case "mark":
                        SotorHunterHideout.Mark();
                        return me.ConsoleStatus();
                    case "go":
                        return me.ConsoleGo();
                    case "win":
                        return me.ConsoleWin();
                    case "elderkill":
                        bool on = args.Count < 2 || args[1] != "0";
                        SotorBloodPath.SetFlag(SotorBloodPath.KElderSuggestedKill, on);
                        return $"The Elder's [D] ({SotorBloodPath.KElderSuggestedKill}) is {(on ? "heard" : "not heard")}.";
                    case "reset":
                        return me.ConsoleReset();
                    default:
                        return me.ConsoleStatus() + " Usage: sotor.vp_hideout status | mark | go | win | elderkill [0|1] | reset";
                }
            }
            catch (Exception ex)
            {
                return $"Failed ({ex.GetType().Name}): {ex.Message}";
            }
        }
    }
}
