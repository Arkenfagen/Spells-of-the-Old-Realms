using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.Missions
{

    public class SotorGravemootJoust : SotorGravemootRound
    {
        protected override string Name => "joust";

        private const int EntrantCount = 8, EntrantTeams = 3;
        private const string LanceId = "vlandia_lance_1_t3", HorseId = "sotor_vc_mount_horse_skeleton_horse_001";

        private const float RingX = 42f, RingY = 13f;

        private const string ElderId = CampaignBehaviors.SotorMentorDialogs.VampireId;
        private const string ElderHelmId = "sotor_vc_head_helm_blood_dragon_knight_001", ElderLanceId = "sotor_empire_weapon_lance_knight_005";
        private const string NightmareId = "sotor_vc_mount_nightmare_001", VampireBardingId = "sotor_vc_mountarmor_horsearmor_vampire_001";
        private const string BlackKnightLanceId = "sotor_vc_weapon_lance_black_knight_001";
        private const string ChampionGreatswordId = "sotor_champion_greatsword";
        private const string RottingSteedId = "sotor_vc_mount_horse_zombie_horse_001", BlackKnightBardingId = "sotor_vc_mountarmor_horsearmor_black_knight_001";
        private const string SpectralHarnessId = "sotor_spectral_steed_harness", ScytheId = "sotor_vampiric_scythe";
        private static readonly string[] SpectralSteeds = { "sotor_spectral_steed_001", "sotor_spectral_steed_002", "sotor_spectral_steed_003" };
        private const string BlackKnightId = "sotor_black_knight", VampireKnightId = "sotor_vc_von_carstein_knight";
        private static readonly string[] Halberds = { "sotor_vc_weapon_halberd_001", "sotor_vc_weapon_halberd_002", "sotor_vc_weapon_halberd_003" };

        private readonly Dictionary<Team, Group> _teamGroup = new Dictionary<Team, Group>();
        private Team _elderTeam;
        private Agent _elder, _boxElder;
        private bool _huntSaid;

        protected override void Setup()
        {
            Try("the field's clutter", ClearTheField);
            Team you = Side(Group.Player, 0), neb = Side(Group.NebThree, 1), vash = Side(Group.VashChampion, 2), wraith = Side(Group.WraithChampion, 3);
            CharacterObject elder = Elder();
            _elderTeam = elder != null ? Side(Group.Other, 4) : null;
            var entrantTeams = Enumerable.Range(0, EntrantTeams).Select(i => Side(Group.Other, 5 + i)).ToList();
            Mission.PlayerTeam = you;
            List<Team> all = _teamGroup.Keys.ToList();
            for (int i = 0; i < all.Count; i++)
                for (int j = i + 1; j < all.Count; j++)
                    all[i].SetIsEnemyOf(all[j], true);

            var roster = Roster(EntrantCount - 2);
            foreach (string id in new[] { BlackKnightId, VampireKnightId })
            {
                CharacterObject who = Get(id);
                if (who != null) roster.Add((who, Group.Other));
                else SotorLog.Warn($"Gravemoot joust: no troop {id}.");
            }
            if (elder != null) roster.Add((elder, Group.Other));
            int others = 0;
            for (int i = 0; i < roster.Count; i++)
            {
                var (who, group) = roster[i];
                bool isElder = who == elder;
                Team team = group == Group.Player ? you : group == Group.NebThree ? neb : group == Group.VashChampion ? vash
                    : group == Group.WraithChampion ? wraith : isElder ? _elderTeam : entrantTeams[others++ % entrantTeams.Count];
                float angle = MathF.PI * 2f * i / roster.Count;
                Vec2 at = SandCenter + new Vec2(MathF.Cos(angle) * RingX, MathF.Sin(angle) * RingY);
                Agent rider = Spawn(who, group, team, team.GetFormation(FormationClass.Cavalry), OnSand(at), SandCenter - at, Kit(who, group, isElder), true);
                if (isElder) _elder = rider;
            }
            foreach (Team team in all)
                team.GetFormation(FormationClass.Cavalry).SetMovementOrder(MovementOrder.MovementOrderCharge);

            if (_elder != null) Try("the Elder's remount", () => _elderTeam.GetFormation(FormationClass.Cavalry).SetRidingOrder(RidingOrder.RidingOrderMount));
            if (Host != null) Host.ElderRode = _elder != null;
            SotorLog.Info($"Gravemoot joust: {roster.Count} riders{(_elder != null ? ", the Elder among them" : "")}"
                          + $"{(_boxElder != null ? " (his seat in the box empty)" : "")}.");
        }

        private CharacterObject Elder()
        {
            CharacterObject elder = null;
            Try("the Elder", () => elder = CampaignBehaviors.SotorMentorHeroes.Elder()?.CharacterObject);
            if (elder == null) elder = Get(ElderId);
            if (elder == null) return null;
            _boxElder = Host?.AgentOf(ElderId);
            if (_boxElder != null) Try("the Elder's seat", () => _boxElder.AgentVisuals?.SetVisible(false));
            return elder;
        }

        protected override void ClearSand()
        {
            if (_boxElder != null && _boxElder.IsActive()) Try("the Elder's seat", () => _boxElder.AgentVisuals?.SetVisible(true));
            _boxElder = null;
            int back = 0;
            foreach (GameEntity e in _cleared)
            {
                try
                {
                    e.SetVisibilityExcludeParents(true);
                    e.SetPhysicsState(true, true);
                    back++;
                }
                catch (System.Exception ex)
                {
                    SotorLog.Warn($"Gravemoot joust: a piece of clutter could not come back ({ex.GetType().Name}): {ex.Message}");
                }
            }
            if (_cleared.Count > 0) SotorLog.Info($"Gravemoot joust: {back} of {_cleared.Count} piece(s) of clutter back on the sand.");
            _cleared.Clear();
        }

        private const string ClutterTag = "gravemoot_joust_clutter";
        private readonly List<GameEntity> _cleared = new List<GameEntity>();

        private void ClearTheField()
        {
            _cleared.Clear();
            foreach (GameEntity e in Mission.Scene.FindEntitiesWithTag(ClutterTag))
            {
                if (e == null) continue;
                try
                {
                    e.SetVisibilityExcludeParents(false);
                    e.SetPhysicsState(false, true);
                    _cleared.Add(e);
                }
                catch (System.Exception ex)
                {
                    SotorLog.Warn($"Gravemoot joust: a piece of clutter could not go ({ex.GetType().Name}): {ex.Message}");
                }
            }
            SotorLog.Info($"Gravemoot joust: {_cleared.Count} piece(s) of clutter off the sand for the gallop.");
        }

        private SotorElderFury _elderFury;

        protected override void OnGo()
        {
            if (_elder == null || !_elder.IsActive()) return;
            Announce("sotor_gmr_joust_elder_charge", ElderId);
            _elderFury = SotorElderFury.Empower(_elder, "the Gravemoot's joust");
        }

        protected override void Tick(float dt)
        {
            _elderFury?.Tick(Mission);
        }

        private Team Side(Group group, int color)
        {
            Team team = AddTeam(group == Group.Player ? BattleSideEnum.Defender : BattleSideEnum.Attacker, color);
            _teamGroup[team] = group;
            return team;
        }

        private Equipment Kit(CharacterObject who, Group group, bool isElder)
        {
            string id = who.StringId;
            if (group == Group.Player) return YourKit(who);
            if (group == Group.WraithChampion || id.Contains("wraith")) return WraithKit(who);
            Equipment kit = RiderKit(who, group, isElder);
            Backup(kit, who);

            if (!kit[EquipmentIndex.Horse].IsEmpty && kit[EquipmentIndex.HorseHarness].IsEmpty) Give(kit, EquipmentIndex.HorseHarness, LightBardingId);
            return kit;
        }

        private const string BackupSwordId = "empire_sword_3_t3", LightBardingId = "northern_noble_harness";

        private static void Backup(Equipment kit, CharacterObject who)
        {
            EquipmentIndex free = EquipmentIndex.None;
            for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot < EquipmentIndex.NumAllWeaponSlots; slot++)
            {
                ItemObject item = kit[slot].Item;
                if (item == null) { if (free == EquipmentIndex.None) free = slot; continue; }
                if (IsSidearm(item)) return;
            }
            if (free == EquipmentIndex.None) return;
            foreach (Equipment outfit in who.BattleEquipments)
            {
                if (outfit == null) continue;
                for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot < EquipmentIndex.NumAllWeaponSlots; slot++)
                {
                    if (!IsSidearm(outfit[slot].Item)) continue;
                    kit[free] = outfit[slot];
                    return;
                }
            }
            Give(kit, free, BackupSwordId);
        }

        private static bool IsSidearm(ItemObject item) =>
            item != null && (item.ItemType == ItemObject.ItemTypeEnum.OneHandedWeapon || item.ItemType == ItemObject.ItemTypeEnum.TwoHandedWeapon);

        private Equipment RiderKit(CharacterObject who, Group group, bool isElder)
        {
            string id = who.StringId;
            if (isElder) return ElderKit(who);
            if (group == Group.VashChampion)
            {

                Equipment kit = OwnArmor(who);
                ClearWeapons(kit);
                Give(kit, EquipmentIndex.Weapon0, ChampionGreatswordId);
                ClearHorse(kit);
                Give(kit, EquipmentIndex.Horse, RottingSteedId);
                Give(kit, EquipmentIndex.HorseHarness, BlackKnightBardingId);
                return kit;
            }
            if (id == BlackKnightId) return Mounted(who, BlackKnightLanceId, HorseId, BlackKnightBardingId);
            if (id == VampireKnightId) return HalberdKit(who);
            return Mounted(who, LanceId, HorseId, null);
        }

        private static Equipment Mounted(CharacterObject who, string lance, string horse, string barding)
        {
            Equipment eq = OwnArmor(who);
            EquipmentElement shield = OwnShield(eq);
            ClearWeapons(eq);
            Give(eq, EquipmentIndex.Weapon0, lance);
            if (!shield.IsEmpty) eq[EquipmentIndex.Weapon1] = shield;
            if (eq[EquipmentIndex.Horse].IsEmpty)
            {
                Give(eq, EquipmentIndex.Horse, horse);
                if (barding != null) Give(eq, EquipmentIndex.HorseHarness, barding);
            }
            return eq;
        }

        private Equipment YourKit(CharacterObject you)
        {
            bool horse = Host?.JoustHorse ?? true;
            Equipment eq = Mounted(you, LanceId, HorseId, null);
            eq[EquipmentIndex.Weapon1] = EquipmentElement.Invalid;
            bool own = !(Hero.MainHero?.BattleEquipment?[EquipmentIndex.Horse].IsEmpty ?? true);
            if (!own && !horse) ClearHorse(eq);
            SotorLog.Info($"Gravemoot joust: you ride with the arena's lance, "
                          + $"{(own ? "your own horse" : horse ? "the arena's horse" : "no horse")}.");
            return eq;
        }

        private static Equipment ElderKit(CharacterObject elder)
        {
            Equipment eq = Mounted(elder, ElderLanceId, NightmareId, VampireBardingId);
            Give(eq, EquipmentIndex.Head, ElderHelmId);
            ClearHorse(eq);
            Give(eq, EquipmentIndex.Horse, NightmareId);
            Give(eq, EquipmentIndex.HorseHarness, VampireBardingId);
            return eq;
        }

        private static Equipment WraithKit(CharacterObject wraith)
        {
            Equipment eq = OwnArmor(wraith);
            EquipmentElement scythe = EquipmentElement.Invalid;
            for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot < EquipmentIndex.NumAllWeaponSlots; slot++)
                if (!eq[slot].IsEmpty && eq[slot].Item?.StringId?.Contains("scythe") == true) { scythe = eq[slot]; break; }
            ClearWeapons(eq);
            if (!scythe.IsEmpty) eq[EquipmentIndex.Weapon0] = scythe;
            else Give(eq, EquipmentIndex.Weapon0, ScytheId);
            if (eq[EquipmentIndex.Horse].IsEmpty || eq[EquipmentIndex.Horse].Item?.StringId?.StartsWith("sotor_spectral_steed") != true)
            {
                ClearHorse(eq);
                Give(eq, EquipmentIndex.Horse, SpectralSteeds[MBRandom.RandomInt(SpectralSteeds.Length)]);
            }
            if (eq[EquipmentIndex.HorseHarness].IsEmpty) Give(eq, EquipmentIndex.HorseHarness, SpectralHarnessId);
            return eq;
        }

        private static Equipment HalberdKit(CharacterObject vampire)
        {
            Equipment eq = OwnArmor(vampire);
            ClearWeapons(eq);
            Give(eq, EquipmentIndex.Weapon0, Halberds[MBRandom.RandomInt(Halberds.Length)]);
            if (eq[EquipmentIndex.Horse].IsEmpty)
            {
                Give(eq, EquipmentIndex.Horse, RottingSteedId);
                Give(eq, EquipmentIndex.HorseHarness, VampireBardingId);
            }
            return eq;
        }

        private static EquipmentElement OwnShield(Equipment eq)
        {
            for (EquipmentIndex slot = EquipmentIndex.WeaponItemBeginSlot; slot < EquipmentIndex.NumAllWeaponSlots; slot++)
                if (!eq[slot].IsEmpty && eq[slot].Item?.Type == ItemObject.ItemTypeEnum.Shield) return eq[slot];
            return EquipmentElement.Invalid;
        }

        protected override void OnFallen(Agent fallen, Agent by, AgentState state)
        {
            _elderFury?.OnAgentRemoved(fallen, by, state);
            if (!Contestants.ContainsKey(fallen)) return;

            if (fallen == _elder && !Over) Announce("sotor_gmr_joust_elder_down", ElderId);
            var left = Standing.Where(c => c.Key != fallen).Select(c => c.Key.Team).Where(t => t != null).Distinct().ToList();

            if (!_huntSaid && !Over && left.Count == 2 && _elder != null && _elder.IsActive() && left.Contains(_elderTeam)
                && Agent.Main != null && left.Contains(Agent.Main.Team))
            {
                _huntSaid = true;
                Announce("sotor_gmr_joust_elder_hunt", ElderId);
                SotorLog.Info("Gravemoot joust: only you and the Elder ride on; he calls the hunt.");
            }
            if (left.Count > 1) return;
            Team last = left.Count == 1 ? left[0] : null;
            Decide(last, "the last rider stands", fallen);
        }

        private void Decide(Team last, string why, Agent gone = null)
        {
            Group winner = last != null && _teamGroup.TryGetValue(last, out Group g) ? g : Group.Other;
            bool elderWon = last != null && last == _elderTeam;
            if (Host != null) Host.ElderWonJoust = elderWon;
            var riders = Standing.Where(c => c.Key != gone && c.Key.Team == last).Select(c => c.Key).ToList();
            bool wraiths = last != null && (winner == Group.WraithChampion
                || riders.Count > 0 && riders.All(a => a.Character?.StringId?.Contains("wraith") == true));
            string line = elderWon ? "sotor_gmr_joust_win_elder" : winner == Group.Player ? "sotor_gmr_joust_win_you"
                : winner == Group.NebThree ? "sotor_gmr_joust_win_neb" : winner == Group.VashChampion ? "sotor_gmr_joust_win_vash"
                : wraiths ? "sotor_gmr_joust_win_wraith" : "sotor_gmr_joust_win_count";
            string who = elderWon ? "the Elder himself" : wraiths ? "a wraith (the wraith's)"
                : winner == Group.Other ? "no one's rider (the Count's)" : winner.ToString();
            Finish(line, $"{why}; {who} won");
        }

        protected override void DecideOnSkip()
        {
            var riders = Standing.Where(c => c.Value != Group.Player).ToList();
            if (riders.Count == 0)
            {
                Decide(null, "skipped, no one left");
                return;
            }
            Decide(riders[MBRandom.RandomInt(riders.Count)].Key.Team, "skipped");
        }
    }
}
