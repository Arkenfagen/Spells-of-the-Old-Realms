using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Helpers;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Conversation;
using TaleWorlds.CampaignSystem.Encounters;
using TaleWorlds.CampaignSystem.GameMenus;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Party.PartyComponents;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;
using TaleWorlds.ObjectSystem;

namespace SOTOR.CampaignBehaviors
{

    public sealed class SotorRivalLich : CampaignBehaviorBase
    {

        public const string CrownId = "sotor_neb_crown", RobesId = "sotor_neb_robes", PeltId = "sotor_neb_pelt",
            BootsId = "sotor_elamite_boots", NamtarId = "sotor_neb_namtar", BardingId = "sotor_neb_camel_barding",
            DancerSilksId = "sotor_neb_dancer_silks";

        public const string NebCamelId = "special_camel", ChampionCamelId = "noble_camel";
        public const string LegendaryId = "sotor_shamshir_legendary";

        public static readonly string[] ChampionIds = { "sotor_gravemoot_neb_shadrach", "sotor_gravemoot_neb_meshach", "sotor_gravemoot_neb_abednego" };

        public const string DancerId = "sotor_neb_dancer";
        public static readonly string[] MusicianIds = { "sotor_neb_musician_archer", "sotor_neb_musician_slinger" };

        private static readonly (string id, int count)[] Host =
        {

            ("sotor_skeleton_swordsman", 10), ("sotor_skeleton_spearman", 10), ("sotor_skeleton_guard", 40),
            ("sotor_crypt_warrior", 50), ("sotor_crypt_guard", 55), ("sotor_grave_guard_spearman", 55), ("sotor_spirit_host", 20),
            ("sotor_grave_guard_seneschal", 40), ("sotor_grave_guardian", 40), ("sotor_cairn_wraith", 45), ("sotor_crypt_wraith", 30),

            ("sotor_skeleton_archer", 45), ("sotor_crypt_archer", 55), ("sotor_grave_guard_archer", 65), ("sotor_grave_marksman", 50),

            ("sotor_black_knight", 60), ("sotor_hell_knight", 55), ("sotor_hex_wraith", 30), ("sotor_hell_wraith", 18),

            ("sotor_skeleton_horse_archer", 40), ("sotor_grave_horse_archer", 35),

            (SOTOR.AbilitySystem.SotorRogueNecromancer.TroopId, 2),
        };

        public const int NotYet = 0, Waiting = 1, Hunting = 2, Won = 3;

        public const int WaitDays = 7;

        private const float NearMin = 40f, NearMax = 55f;

        private int _state, _due, _complaint, _losses, _briefStarted, _walkedAway;
        private string _partyId;
        private MobileParty _party;
        private bool _regenOwed, _removeOwed;

        public static SotorRivalLich Current => Campaign.Current?.GetCampaignBehavior<SotorRivalLich>();

        private static int Now => (int)CampaignTime.Now.ToHours;

        public static int State => Current?._state ?? NotYet;
        public static bool IsWon => State == Won;
        public static bool IsHunting => State == Hunting;
        public static int Losses => Current?._losses ?? 0;
        public static int DueHour => Current?._due ?? 0;
        public static bool WaitOver => State == Waiting && Now >= DueHour;

        public override void RegisterEvents()
        {
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, OnSessionLaunched);
            CampaignEvents.TickEvent.AddNonSerializedListener(this, OnTick);
            CampaignEvents.DailyTickEvent.AddNonSerializedListener(this, OnDailyTick);
            CampaignEvents.OnPlayerBattleEndEvent.AddNonSerializedListener(this, OnPlayerBattleEnd);
            CampaignEvents.MobilePartyDestroyed.AddNonSerializedListener(this, OnPartyDestroyed);
        }

        public override void SyncData(IDataStore dataStore)
        {
            dataStore.SyncData("sotor_rival_lich_state", ref _state);
            dataStore.SyncData("sotor_rival_lich_due", ref _due);
            dataStore.SyncData("sotor_rival_lich_complaint", ref _complaint);
            dataStore.SyncData("sotor_rival_lich_losses", ref _losses);
            dataStore.SyncData("sotor_rival_lich_party", ref _partyId);
            dataStore.SyncData("sotor_rival_lich_brief_started", ref _briefStarted);
            dataStore.SyncData("sotor_rival_lich_walked_away", ref _walkedAway);
            dataStore.SyncData("sotor_rival_lich_host_version", ref _hostVersion);
        }

        private void OnSessionLaunched(CampaignGameStarter starter)
        {
            AddMeeting(starter);
            Patch();
            _party = null;
            MobileParty p = Party;
            if (p != null)
            {
                Quiet(p, patrol: true);
                p.Party.SetVisualAsDirty();
                if (_state == Hunting) Mark(p);
            }
            SotorLog.Info($"Rival Lich: step {_state}, due hour {_due}, party {_partyId ?? "none"}{(p == null ? "" : $" ({p.MemberRoster.TotalManCount} men)")}, {_losses} loss(es).");
        }

        public static void DueFromNow()
        {
            var me = Current;
            if (me == null || me._state != NotYet) return;
            me._state = Waiting;
            me._due = Now + WaitDays * 24;
            SotorLog.Info($"Rival Lich: the Ancient Lich speaks of him in {WaitDays} days (hour {me._due}).");
            SotorMythicPathBehavior.Current?.RefreshQuest();
        }

        public static void Briefed()
        {
            var me = Current;
            if (me == null || me._state != Waiting) return;
            me._state = Hunting;
            SotorLog.Info("Rival Lich: briefed; his army camps near the Sanctum once you are back on the map.");
            SotorMythicPathBehavior.Current?.RefreshQuest();
        }

        public static bool BriefStarted => Current != null && Current._briefStarted > 0;

        public static void MarkBriefStarted()
        {
            if (Current != null) Current._briefStarted = 1;
        }

        public static bool ComplaintOpen() => Current != null && Current._state == Hunting && Current._complaint > 0;

        public static void Complained()
        {
            if (Current != null) Current._complaint = 0;
        }

        public MobileParty Party
        {
            get
            {
                if (_party != null && _party.IsActive) return _party;
                _party = null;
                if (string.IsNullOrEmpty(_partyId)) return null;
                _party = MobileParty.All.FirstOrDefault(p => p != null && p.StringId == _partyId && p.IsActive);
                return _party;
            }
        }

        public static bool IsRivalParty(PartyBase party)
        {
            var me = Current;
            if (me == null || party?.MobileParty == null || string.IsNullOrEmpty(me._partyId)) return false;
            return party.MobileParty.StringId == me._partyId;
        }

        public static bool IsRivalBattle(MapEvent battle) =>
            battle != null && Current != null && !string.IsNullOrEmpty(Current._partyId) && battle.InvolvedParties.Any(IsRivalParty);

        public static PartyBase RivalPartyIn(MapEvent battle) => battle?.InvolvedParties.FirstOrDefault(IsRivalParty);

        private void OnTick(float dt)
        {
            if (_state != Hunting && !_removeOwed) return;
            if (Mission.Current != null || PlayerEncounter.Current != null) return;
            try
            {
                MobileParty p = Party;
                if (_removeOwed)
                {
                    if (p != null && p.MapEvent != null) return;
                    _removeOwed = false;
                    Remove(p, "beaten");
                    return;
                }
                if (p == null)
                {
                    Spawn();
                    return;
                }
                if (_regenOwed && p.MapEvent == null)
                {
                    _regenOwed = false;
                    Regenerate(p, "after the battle");
                }
            }
            catch (Exception ex)
            {
                _regenOwed = false;
                SotorLog.Warn($"Rival Lich: the map step failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void OnDailyTick()
        {
            MobileParty p = Party;
            if (p == null || _state != Hunting) return;
            Quiet(p, patrol: false);
            Mark(p);
            if (p.MapEvent == null && p.MemberRoster.TotalHealthyCount < HostSize) Regenerate(p, "a new day");

            else if (p.MapEvent == null && _hostVersion < HostVersion) Regenerate(p, "his army's new make-up");
            if (p.MapEvent == null) _hostVersion = HostVersion;
        }

        private const int HostVersion = 2;
        private int _hostVersion;

        private void OnPartyDestroyed(MobileParty party, PartyBase destroyer)
        {
            if (party == null || party.StringId != _partyId) return;
            _party = null;
            MapTracker15(party, false);
            SotorLog.Info($"Rival Lich: his party is gone from the map (step {_state}).");
        }

        private static int HostSize => Host.Sum(h => h.count);

        private void Spawn()
        {
            var b = SotorMythicPathBehavior.Current;
            Settlement sanctum = string.IsNullOrEmpty(b?.SanctumId) ? null : Settlement.Find(b.SanctumId);
            if (sanctum == null)
            {
                SotorLog.Warn("Rival Lich: no Hidden Sanctum to camp near; not made.");
                _state = Waiting;
                return;
            }

            Settlement home = HideoutNear(sanctum);
            if (home == null)
            {
                SotorLog.Warn("Rival Lich: no hideout to camp by; not made.");
                return;
            }
            Clan clan = SotorRestlessDeadBehavior.RestlessClan ?? Clan.BanditFactions.FirstOrDefault();
            MobileParty p = CustomPartyComponent.CreateCustomPartyWithTroopRoster(home.GatePosition, SpawnRadius, home,
                SotorText.GetObject("sotor_rl_party"), clan, BuildRoster(), TroopRoster.CreateDummyTroopRoster(), null);
            if (p == null)
            {
                SotorLog.Warn("Rival Lich: native made no party.");
                return;
            }
            _party = p;
            _hostVersion = HostVersion;
            _partyId = p.StringId;
            Quiet(p, patrol: true);
            p.Party.SetVisualAsDirty();
            p.ItemRoster.AddToCounts(DefaultItems.Grain, 200);
            Mark(p);
            SotorLog.Info($"Rival Lich: his army ({p.MemberRoster.TotalManCount} men, {clan?.StringId}) patrols around {home.Name} ({home.StringId}), "
                          + $"{home.GatePosition.Distance(sanctum.GatePosition):0} from the Sanctum; party {p.StringId}.");
            SotorMythicPathBehavior.Current?.RefreshQuest();
        }

        private const float SpawnRadius = 15f;

        private static void Mark(MobileParty p)
        {
            if (p == null || !p.IsActive) return;
            try
            {
                var tracker = Campaign.Current?.VisualTrackerManager;
                bool wasTracked = tracker != null && tracker.CheckTracked(p);
                var quest = Quests.SotorMythicQuest.Active(SotorPath.Lich);
                quest?.TrackParty(p);
                if (tracker != null && !tracker.CheckTracked(p))
                {
                    tracker.RegisterObject(p);
                    SotorLog.Info($"Rival Lich: his army marked on the map ({p.StringId}).");
                }
                if (!p.IsCurrentlyUsedByAQuest) p.SetPartyUsedByQuest(true);
                else if (!wasTracked)
                {
                    p.SetPartyUsedByQuest(false);
                    p.SetPartyUsedByQuest(true);
                }
                bool onMap15 = MapTracker15(p, true);
                IFaction mine = Hero.MainHero?.MapFaction;
                SotorLog.Info($"Rival Lich: marker check: at war with you {(mine != null && FactionManager.IsAtWarAgainstFaction(p.MapFaction, mine))}, "
                              + $"tracked {tracker?.CheckTracked(p)}, quest party {p.IsCurrentlyUsedByAQuest}, quest tracking {quest?.IsTrackEnabled}, "
                              + $"1.5 map tracker {(onMap15 ? "added" : "none (before 1.5)")}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Rival Lich: the map marker failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static bool MapTracker15(MobileParty p, bool add)
        {
            try
            {
                object manager = Campaign.Current?.GetType().GetProperty("MapTrackerManager")?.GetValue(Campaign.Current);
                if (manager == null || p == null) return false;
                var method = manager.GetType().GetMethod(add ? "AddMapTracker" : "RemoveMapTracker");
                if (method == null) return false;
                method.Invoke(manager, new object[] { p });
                return true;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Rival Lich: 1.5's map tracker {(add ? "add" : "removal")} failed ({ex.GetType().Name}): {ex.InnerException?.Message ?? ex.Message}");
                return false;
            }
        }

        private static Settlement HideoutNear(Settlement sanctum)
        {
            float middle = (NearMin + NearMax) / 2f;
            Settlement inRange = null, any = null;
            float bestIn = float.MaxValue, bestAny = float.MaxValue;
            foreach (Hideout h in Hideout.All)
            {
                Settlement s = h?.Settlement;
                if (s == null || s == sanctum) continue;
                float d = s.GatePosition.Distance(sanctum.GatePosition);
                float score = Math.Abs(d - middle);
                if (d >= NearMin && d <= NearMax && score < bestIn) { bestIn = score; inRange = s; }
                if (d >= 20f && score < bestAny) { bestAny = score; any = s; }
            }
            return inRange ?? any;
        }

        private static TroopRoster BuildRoster()
        {
            TroopRoster roster = TroopRoster.CreateDummyTroopRoster();
            Fill(roster);
            return roster;
        }

        private static void Fill(TroopRoster roster)
        {
            foreach (var (id, count) in Host)
            {
                CharacterObject troop = MBObjectManager.Instance.GetObject<CharacterObject>(id);
                if (troop != null) roster.AddToCounts(troop, count);
                else SotorLog.Warn($"Rival Lich: his army has no troop {id}.");
            }
        }

        private static void Quiet(MobileParty p, bool patrol)
        {
            try
            {
                if (p.Ai.IsDisabled) p.Ai.EnableAi();
                Settlement home = p.HomeSettlement;
                if (patrol && home != null)
                {
                    SetPartyAiAction.GetActionForPatrollingAroundSettlement(p, home, MobileParty.NavigationType.Default, false, false);
                    p.Ai.SetDoNotMakeNewDecisions(true);
                }
                p.IgnoreByOtherPartiesTill(CampaignTime.Never);
                p.Aggressiveness = 0f;

            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Rival Lich: the party's settings failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void Regenerate(MobileParty p, string why)
        {
            int before = p.MemberRoster.TotalHealthyCount;
            p.MemberRoster.Clear();
            Fill(p.MemberRoster);
            if (p.PrisonRoster.TotalManCount > 0) p.PrisonRoster.Clear();
            SotorLog.Info($"Rival Lich: his army is whole again ({why}): {before} -> {p.MemberRoster.TotalHealthyCount}.");
        }

        private void Remove(MobileParty p, string why)
        {
            if (p != null && p.IsActive)
            {
                try
                {
                    Quests.SotorMythicQuest.Active(SotorPath.Lich)?.UntrackParty(p);
                    Campaign.Current?.VisualTrackerManager?.RemoveTrackedObject(p);
                    MapTracker15(p, false);
                    DestroyPartyAction.Apply(null, p);
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Rival Lich: his party could not be removed ({ex.GetType().Name}): {ex.Message}");
                }
            }
            _party = null;
            SotorLog.Info($"Rival Lich: his army leaves the map ({why}).");
        }

        private void OnPlayerBattleEnd(MapEvent battle)
        {
            try
            {
                if (_state != Hunting || !IsRivalBattle(battle)) return;
                bool won = battle.HasWinner && battle.WinningSide == battle.PlayerSide;
                if (won)
                {
                    _state = Won;
                    _removeOwed = true;

                    SotorMythicPathBehavior.Current?.SetValue(SotorMythicPathBehavior.KVisitorDue, 0);
                    SotorLog.Info($"Rival Lich: BEATEN (after {_losses} loss(es)); the book club is due.");
                    var line = SotorText.GetObject("sotor_rl_won");
                    InformationManager.DisplayMessage(new InformationMessage(line.ToString(), Colors.Magenta));
                    SotorMythicPathBehavior.Current?.RefreshQuest();
                    return;
                }
                _losses++;
                _complaint = 1;
                _regenOwed = true;
                SotorLog.Info($"Rival Lich: the battle was not won ({battle.WinningSide}); loss {_losses}. His army will be whole again.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Rival Lich: the battle's end failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static EquipmentElement El(string id, string modifierId = null)
        {
            ItemObject item = MBObjectManager.Instance.GetObject<ItemObject>(id);
            if (item == null)
            {
                SotorLog.Warn($"Rival Lich: no item {id}.");
                return EquipmentElement.Invalid;
            }
            ItemModifier modifier = modifierId == null ? null : MBObjectManager.Instance.GetObject<ItemModifier>(modifierId);
            return new EquipmentElement(item, modifier);
        }

        public static Equipment NebEquipment(CharacterObject neb)
        {
            Equipment eq = neb.FirstBattleEquipment.Clone(true);
            eq[EquipmentIndex.Weapon0] = El(NamtarId, LegendaryId);
            eq[EquipmentIndex.Head] = El(CrownId);
            eq[EquipmentIndex.Body] = El(RobesId);
            eq[EquipmentIndex.Cape] = El(PeltId);
            eq[EquipmentIndex.Leg] = El(BootsId);
            eq[EquipmentIndex.Horse] = El(NebCamelId);
            eq[EquipmentIndex.HorseHarness] = El(BardingId);
            return eq;
        }

        public static Equipment ChampionEquipment(CharacterObject champion)
        {
            Equipment eq = champion.FirstBattleEquipment.Clone(true);
            eq[EquipmentIndex.Weapon0] = El("aserai_sword_5_t4");
            eq[EquipmentIndex.Weapon1] = El("desert_round_shield");
            eq[EquipmentIndex.Weapon2] = El("composite_steppe_bow");
            eq[EquipmentIndex.Weapon3] = El("steppe_arrows");
            eq[EquipmentIndex.Horse] = El(ChampionCamelId);
            eq[EquipmentIndex.HorseHarness] = El(BardingId);
            return eq;
        }

        public static bool IsCompany(BasicCharacterObject c)
        {
            if (c == null) return false;
            string id = c.StringId;
            return id == DancerId || Array.IndexOf(MusicianIds, id) >= 0 || Array.IndexOf(ChampionIds, id) >= 0;
        }

        private const string R = "sotor_rl_";

        private static bool MeetingNeb()
        {
            try
            {
                return Campaign.Current.CurrentConversationContext == ConversationContext.PartyEncounter
                       && IsRivalParty(PlayerEncounter.EncounteredParty)
                       && CharacterObject.OneToOneConversationCharacter?.StringId == SotorMentorDialogs.VisitingLichId;
            }
            catch
            {
                return false;
            }
        }

        private static bool WalkedAway => Current != null && Current._walkedAway > 0;

        private static void AddMeeting(CampaignGameStarter s)
        {
            const int P = 2000;
            s.AddDialogLine(R + "meet", "start", R + "meet_choice", SotorText.Get(R + "meet"), () => MeetingNeb() && Losses == 0 && !WalkedAway, null, P);
            s.AddDialogLine(R + "meet_return", "start", R + "meet_choice", SotorText.Get(R + "meet_return"), () => MeetingNeb() && Losses == 0 && WalkedAway, null, P);
            s.AddDialogLine(R + "meet_again", "start", R + "meet_choice", SotorText.Get(R + "meet_again"), () => MeetingNeb() && Losses > 0, null, P);
            s.AddPlayerLine(R + "p_fight", R + "meet_choice", R + "fight", SotorText.Get(R + "p_fight"), null, null, 100);
            s.AddDialogLine(R + "fight", R + "fight", "close_window", SotorText.Get(R + "fight"), null, null, P);
            s.AddPlayerLine(R + "p_leave", R + "meet_choice", R + "leave", SotorText.Get(R + "p_leave"), null, null, 99);
            s.AddDialogLine(R + "leave", R + "leave", "close_window", SotorText.Get(R + "leave"), null,
                () =>
                {
                    PlayerEncounter.LeaveEncounter = true;
                    if (Current != null) Current._walkedAway = 1;
                }, P);
        }

        [CommandLineFunctionality.CommandLineArgumentFunction("rival_lich", "sotor")]
        public static string Command(List<string> args)
        {
            if (!CampaignCheats.CheckCheatUsage(ref CampaignCheats.ErrorType)) return CampaignCheats.ErrorType;
            var me = Current;
            if (me == null) return "Load a campaign first.";
            string what = args != null && args.Count > 0 ? args[0].ToLowerInvariant() : "";
            switch (what)
            {
                case "due":
                    me._state = Waiting;
                    me._due = Now;
                    SotorMythicPathBehavior.Current?.RefreshQuest();
                    return "Rival Lich: the Ancient Lich speaks of him on your next talk in the Hidden Sanctum.";
                case "hunt":
                    me._state = Hunting;
                    SotorMythicPathBehavior.Current?.RefreshQuest();
                    return "Rival Lich: his army camps near the Hidden Sanctum once you are on the open map.";
                case "win":
                    me._state = Won;
                    me._removeOwed = true;
                    SotorMythicPathBehavior.Current?.SetValue(SotorMythicPathBehavior.KVisitorDue, 0);
                    SotorMythicPathBehavior.Current?.RefreshQuest();
                    return "Rival Lich: beaten; the book club is on your next Sanctum visit.";
                case "reset":
                    me.Remove(me.Party, "reset");
                    me._state = NotYet;
                    me._due = 0;
                    me._complaint = 0;
                    me._losses = 0;
                    me._briefStarted = 0;
                    me._walkedAway = 0;
                    me._partyId = null;
                    return "Rival Lich: reset (no step, no army).";
                default:
                    return "Usage: sotor.rival_lich [due|hunt|win|reset]. Step " + me._state + ", due hour " + me._due + " (now " + Now
                           + "), " + me._losses + " loss(es), party " + (me.Party?.StringId ?? "none") + ".";
            }
        }

        private static bool _patched;

        private static void Patch()
        {
            if (_patched) return;
            _patched = true;
            var harmony = SubModule.HarmonyInstance;
            if (harmony == null) return;
            Hook(harmony, typeof(ConversationHelper), "GetConversationCharacterPartyLeader", nameof(MeetNebPostfix));

            Hook(harmony, typeof(PartyBaseHelper), "GetVisualPartyLeader", nameof(MeetNebPostfix));
            Hook(harmony, typeof(MenuHelper), "EncounterOrderAttackCondition", nameof(NoSendTroopsPostfix));

        }

        private static void Hook(Harmony harmony, Type type, string method, string postfix)
        {
            try
            {
                var original = AccessTools.Method(type, method);
                if (original == null)
                {
                    SotorLog.Warn($"Rival Lich: {type.Name}.{method} not found; that part is off.");
                    return;
                }
                harmony.Patch(original, postfix: new HarmonyMethod(typeof(SotorRivalLich), postfix));
                SotorLog.Info($"Rival Lich: hooked {type.Name}.{method}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Rival Lich: could not hook {type.Name}.{method} ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void MeetNebPostfix(PartyBase __0, ref CharacterObject __result)
        {
            try
            {
                if (!IsRivalParty(__0)) return;
                Hero neb = SotorMentorHeroes.Visitor();
                if (neb?.CharacterObject != null) __result = neb.CharacterObject;
            }
            catch
            {

            }
        }

        private static void NoSendTroopsPostfix(ref bool __result)
        {
            try
            {
                if (!__result) return;
                if (IsRivalParty(PlayerEncounter.EncounteredParty) || IsRivalBattle(PlayerEncounter.Battle)) __result = false;
            }
            catch
            {

            }
        }
    }
}
