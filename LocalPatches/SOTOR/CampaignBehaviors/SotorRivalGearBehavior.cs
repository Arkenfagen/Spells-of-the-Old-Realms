using System;
using System.Collections.Generic;
using System.Linq;
using SOTOR.AbilitySystem.Rivals;
using SOTOR.Items;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Encounters;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.Core;
using TaleWorlds.Library;

namespace SOTOR.CampaignBehaviors
{

    public class SotorRivalGearBehavior : CampaignBehaviorBase
    {
        private const float DefeatDropChance = 0.30f;

        private static int PieceCount(int casterLevel) => Math.Max(1, Math.Min(5, casterLevel));

        private static int TierCap(int casterLevel)
        {
            switch (casterLevel)
            {
                case 1: return 50;
                case 2: return 100;
                case 3: return 150;
                case 4: return 175;
                case 5: return 250;
                default: return 250;
            }
        }

        public override void RegisterEvents()
        {
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, _ => DressAllRivals("session launch"));
            CampaignEvents.WeeklyTickEvent.AddNonSerializedListener(this, () => DressAllRivals("weekly"));
            CampaignEvents.OnPlayerBattleEndEvent.AddNonSerializedListener(this, AwardDefeatDrops);
            CampaignEvents.OnLootDistributedToPartyEvent.AddNonSerializedListener(this, StopVanillaLootCopies);
        }

        private List<string> _masterStaffSlots = new List<string>();

        public override void SyncData(IDataStore dataStore)
        {
            dataStore.SyncData("_sotorMasterStaffSlots", ref _masterStaffSlots);
            if (_masterStaffSlots == null) _masterStaffSlots = new List<string>();
        }

        private void DressAllRivals(string reason)
        {
            try
            {

                var behavior = SotorEnchantingBehavior.Instance;
                bool enchanting = SotorSettings.EnableEnchanting && behavior != null;

                bool rivalsOn = SotorSettings.EnableRivalCasters;
                int dressed = 0, undressed = 0;
                foreach (var hero in Hero.AllAliveHeroes.ToList())
                {
                    if (hero == null || !hero.IsLord || hero == Hero.MainHero || hero.Clan == Clan.PlayerClan) continue;
                    bool isCaster = rivalsOn && SotorRivalSeeder.HeroIsCasterPublic(hero);
                    if (!isCaster)
                    {
                        if (enchanting ? Undress(hero, behavior) : RestoreMasterStaff(hero)) undressed++;
                        continue;
                    }
                    if (enchanting)
                    {
                        if (Dress(hero, behavior)) dressed++;
                    }
                    else if (hero.BattleEquipment != null)
                    {
                        EnsureMasterStaff(hero, hero.BattleEquipment, behavior);
                    }
                }
                if (dressed > 0 || undressed > 0)
                    SotorLog.Info($"Rival gear ({reason}): dressed {dressed}, undressed {undressed} hero(es)");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"DressAllRivals failed: {ex.Message}");
            }
        }

        private bool Undress(Hero hero, SotorEnchantingBehavior behavior)
        {
            bool changed = false;
            var equipment = hero.BattleEquipment;
            if (equipment == null) return false;
            for (var slot = EquipmentIndex.WeaponItemBeginSlot; slot < EquipmentIndex.NumEquipmentSetSlots; slot++)
            {
                var item = equipment[slot].Item;
                if (item == null || !behavior.EnchantedItems.TryGetValue(item, out var data)) continue;
                var original = TaleWorlds.ObjectSystem.MBObjectManager.Instance.GetObject<ItemObject>(data.OriginalItemStringId);
                equipment[slot] = original != null ? new EquipmentElement(original) : EquipmentElement.Invalid;

                changed = true;
            }
            if (RestoreMasterStaff(hero)) changed = true;
            return changed;
        }

        private void EnsureMasterStaff(Hero hero, Equipment equipment, SotorEnchantingBehavior behavior)
        {
            if (!SotorRivalSeeder.IsSeededMemberOnlyMaster(hero)) { RestoreMasterStaff(hero); return; }
            string lore = SotorTraditions.LoreIdFor(SotorRivalSeeder.MemberOnlyTraditionForHero(hero));
            if (lore == null || !SotorWizardWardrobeBehavior.ArchmageStaffs.TryGetValue(lore, out string staffId)) return;
            var staff = TaleWorlds.ObjectSystem.MBObjectManager.Instance.GetObject<ItemObject>(staffId);
            if (staff == null) return;

            var target = EquipmentIndex.None;
            for (var slot = EquipmentIndex.WeaponItemBeginSlot; slot < EquipmentIndex.NumAllWeaponSlots; slot++)
            {
                var item = equipment[slot].Item;
                if (item == null) { if (target == EquipmentIndex.None) target = slot; continue; }
                if (item == staff) return;
                if (behavior != null && behavior.EnchantedItems.TryGetValue(item, out var data) && data.OriginalItemStringId == staffId) return;
            }
            if (target == EquipmentIndex.None)
            {
                for (var slot = EquipmentIndex.NumAllWeaponSlots - 1; slot >= EquipmentIndex.WeaponItemBeginSlot; slot--)
                {
                    var type = equipment[slot].Item?.ItemType;
                    if (type == null || type == ItemObject.ItemTypeEnum.Shield || type == ItemObject.ItemTypeEnum.Arrows
                        || type == ItemObject.ItemTypeEnum.Bolts || type == ItemObject.ItemTypeEnum.Banner) continue;
                    target = slot;
                    break;
                }
            }
            if (target == EquipmentIndex.None) return;

            if (!_masterStaffSlots.Any(r => r.StartsWith(hero.StringId + "|", StringComparison.Ordinal)))
            {
                var old = equipment[target];
                _masterStaffSlots.Add(string.Join("|", hero.StringId, ((int)target).ToString(),
                    old.Item?.StringId ?? "", old.ItemModifier?.StringId ?? ""));
            }
            equipment[target] = new EquipmentElement(staff);
            SotorLog.Info($"Rival gear: {hero.Name} carries {staff.Name} (slot {(int)target}).");
        }

        private bool RestoreMasterStaff(Hero hero)
        {
            string row = _masterStaffSlots.FirstOrDefault(r => r.StartsWith(hero.StringId + "|", StringComparison.Ordinal));
            if (row == null) return false;
            _masterStaffSlots.Remove(row);
            string[] p = row.Split('|');
            var equipment = hero.BattleEquipment;
            if (equipment == null || p.Length < 4 || !int.TryParse(p[1], out int slot)) return false;
            var item = string.IsNullOrEmpty(p[2]) ? null : TaleWorlds.ObjectSystem.MBObjectManager.Instance.GetObject<ItemObject>(p[2]);
            var modifier = string.IsNullOrEmpty(p[3]) ? null : TaleWorlds.ObjectSystem.MBObjectManager.Instance.GetObject<ItemModifier>(p[3]);
            equipment[(EquipmentIndex)slot] = item != null ? new EquipmentElement(item, modifier) : EquipmentElement.Invalid;
            SotorLog.Info($"Rival gear: {hero.Name} put his staff away.");
            return true;
        }

        private const string SkeletalHandsId = "sotor_skeletal_hands";
        private static int _skeletonRace = int.MinValue;

        private static void SkeletalHands(Hero hero, SotorEnchantingBehavior behavior)
        {
            try
            {
                if (_skeletonRace == int.MinValue) _skeletonRace = TaleWorlds.Core.FaceGen.GetRaceOrDefault("sotor_undead");
                if (_skeletonRace > 0 && hero.CharacterObject?.Race == _skeletonRace) return;
                var hands = TaleWorlds.ObjectSystem.MBObjectManager.Instance.GetObject<ItemObject>(SkeletalHandsId);
                if (hands == null) return;
                int put = 0;
                foreach (var equipment in new[] { hero.BattleEquipment, hero.CivilianEquipment })
                {
                    if (equipment == null) continue;
                    var current = equipment[EquipmentIndex.Gloves].Item;
                    if (current == hands) continue;
                    if (current != null && behavior != null && behavior.EnchantedItems.TryGetValue(current, out var data)
                        && data.OriginalItemStringId == SkeletalHandsId) continue;
                    equipment[EquipmentIndex.Gloves] = new EquipmentElement(hands);
                    put++;
                }
                if (put > 0) SotorLog.Info($"Rival gear: {hero.Name}'s hands are bone ({put} outfit(s)).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Rival gear: {hero?.Name}'s skeletal hands failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private bool Dress(Hero hero, SotorEnchantingBehavior behavior)
        {
            var equipment = hero.BattleEquipment;
            if (equipment == null || hero.Clan == null) return false;
            EnsureMasterStaff(hero, equipment, behavior);
            var trad = SotorRivalSeeder.DeriveClanTradition(hero.Clan);

            if (SotorRivalSeeder.IsSeededMemberOnlyMaster(hero))
            {
                trad = SotorRivalSeeder.MemberOnlyTraditionForHero(hero);
            }
            if (trad == Trad.None) return Undress(hero, behavior);

            string lore = SotorTraditions.LoreIdFor(trad);
            if (lore == SOTOR.AbilitySystem.SotorLores.LoreOfNecromancy) SkeletalHands(hero, behavior);
            int level = SotorRivalSeeder.HeroCasterLevel(hero, hero.Clan.Tier);
            int pieces = PieceCount(level);
            int cap = TierCap(level);

            bool doubleEverything = level >= 6;

            var line = SotorItemTraitManager.CraftableTraits
                .Where(t => t.RequiredLore == lore && t.LearnThreshold <= cap)
                .OrderBy(t => t.ItemTraitStringId, StringComparer.Ordinal)
                .ToList();
            if (line.Count == 0) return Undress(hero, behavior);

            var plan = new List<(EquipmentIndex slot, SotorItemTraitItemType[] kinds, int traitCount)>();
            var weaponSlot = FindWeaponSlot(equipment);
            if (weaponSlot != EquipmentIndex.None)
            {
                plan.Add((weaponSlot, new[] { SotorItemTraitItemType.Weapon, SotorItemTraitItemType.Melee, SotorItemTraitItemType.Ranged },
                    doubleEverything ? 2 : 1));
            }
            foreach (var slot in new[] { EquipmentIndex.Body, EquipmentIndex.Head, EquipmentIndex.Cape, EquipmentIndex.Gloves, EquipmentIndex.Leg })
            {
                if (plan.Count >= pieces) break;
                if (equipment[slot].Item != null)
                {
                    plan.Add((slot, new[] { SotorItemTraitItemType.Armor }, doubleEverything ? 2 : 1));
                }
            }

            bool changed = false;
            int applied = 0;
            string seed = SotorRivalSeeder.WorldSeedText();
            foreach (var (slot, kinds, traitCount) in plan)
            {
                if (applied >= pieces) break;
                var current = equipment[slot].Item;
                if (current == null) continue;

                var baseItem = current;
                bool wearsClone = behavior.EnchantedItems.TryGetValue(current, out var cloneData);
                if (wearsClone)
                {
                    baseItem = TaleWorlds.ObjectSystem.MBObjectManager.Instance.GetObject<ItemObject>(cloneData.OriginalItemStringId);
                    if (baseItem == null) continue;
                }

                var fitting = line.Where(t => kinds.Contains(t.ValidItemType) && t.IsValidForItem(baseItem)).ToList();
                if (fitting.Count == 0) continue;

                var traits = SotorTraitAffinity.PickSet(fitting, traitCount,
                    i => SotorBookShelf.Roll(seed + "|rivalgear|" + hero.StringId + "|" + (int)slot + "|" + i), baseItem, lore);
                if (traits.Count == 0) continue;

                if (wearsClone && SotorEnchantmentHelper.SameTraitSet(cloneData.ItemTraits, traits)
                    && cloneData.OriginalItemStringId == baseItem.StringId)
                {
                    applied++;
                    continue;
                }

                var clone = SotorEnchantmentHelper.CreateEnchantedItem(baseItem, traits);
                if (clone == null) continue;
                equipment[slot] = new EquipmentElement(clone);
                applied++;
                changed = true;
            }
            return changed;
        }

        private static EquipmentIndex FindWeaponSlot(Equipment equipment)
        {
            for (var slot = EquipmentIndex.WeaponItemBeginSlot; slot < EquipmentIndex.NumAllWeaponSlots; slot++)
            {
                var item = equipment[slot].Item;
                if (item != null && item.HasWeaponComponent && item.ItemType != ItemObject.ItemTypeEnum.Shield
                    && item.ItemType != ItemObject.ItemTypeEnum.Banner)
                {
                    return slot;
                }
            }
            return EquipmentIndex.None;
        }

        private void AwardDefeatDrops(MapEvent mapEvent)
        {
            try
            {
                if (!SotorSettings.EnableRivalCasters) return;
                if (mapEvent == null || !mapEvent.HasWinner || mapEvent.PlayerSide != mapEvent.WinningSide) return;
                var behavior = SotorEnchantingBehavior.Instance;
                bool enchanting = SotorSettings.EnableEnchanting && behavior != null;
                var enemySide = mapEvent.GetMapEventSide(
                    mapEvent.PlayerSide == BattleSideEnum.Attacker ? BattleSideEnum.Defender : BattleSideEnum.Attacker);
                if (enemySide == null) return;
                var roster = PlayerEncounter.Current?.RosterToReceiveLootItems ?? PartyBase.MainParty.ItemRoster;

                foreach (var party in enemySide.Parties)
                {
                    var lord = party.Party?.LeaderHero;
                    if (lord == null || !SotorRivalSeeder.HeroIsCasterPublic(lord)) continue;
                    TryDropLoreGear(lord, roster, enchanting);
                    if (!enchanting || MBRandom.RandomFloat > DefeatDropChance) continue;
                    var equipment = lord.BattleEquipment;
                    if (equipment == null) continue;

                    var worn = new List<(EquipmentIndex slot, ItemObject clone, SotorEnchantedItemData data)>();
                    for (var slot = EquipmentIndex.WeaponItemBeginSlot; slot < EquipmentIndex.NumEquipmentSetSlots; slot++)
                    {
                        var item = equipment[slot].Item;
                        if (item != null && behavior.EnchantedItems.TryGetValue(item, out var data))
                        {
                            worn.Add((slot, item, data));
                        }
                    }
                    if (worn.Count == 0) continue;
                    var pick = worn[MBRandom.RandomInt(worn.Count)];
                    var original = TaleWorlds.ObjectSystem.MBObjectManager.Instance.GetObject<ItemObject>(pick.data.OriginalItemStringId);
                    equipment[pick.slot] = original != null ? new EquipmentElement(original) : EquipmentElement.Invalid;
                    roster.AddToCounts(pick.clone, 1);
                    SotorLog.Info($"Defeat drop: '{pick.clone.Name}' taken from {lord.Name}");
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"AwardDefeatDrops failed: {ex.Message}");
            }
        }

        private static void TryDropLoreGear(Hero lord, ItemRoster roster, bool enchanting)
        {
            try
            {
                if (lord?.Clan == null || roster == null || MBRandom.RandomFloat > DefeatDropChance) return;
                var clanTrad = SotorRivalSeeder.DeriveClanTradition(lord.Clan);
                string clanLore = clanTrad != Trad.None ? SotorTraditions.LoreIdFor(clanTrad) : null;
                var ids = SotorWizardWardrobeBehavior.LoreGear(clanLore, lord);
                bool master = SotorRivalSeeder.IsSeededMemberOnlyMaster(lord);
                var dressTrad = master ? SotorRivalSeeder.MemberOnlyTraditionForHero(lord) : clanTrad;
                string dressLore = dressTrad != Trad.None ? SotorTraditions.LoreIdFor(dressTrad) : null;
                if (master && dressLore != null && SotorWizardWardrobeBehavior.ArchmageStaffs.TryGetValue(dressLore, out string staffId)
                    && !ids.Contains(staffId))
                {
                    ids.Add(staffId);
                }
                var pool = ids.Select(id => TaleWorlds.ObjectSystem.MBObjectManager.Instance.GetObject<ItemObject>(id))
                              .Where(i => i != null).ToList();
                if (pool.Count == 0) return;
                var baseItem = pool[MBRandom.RandomInt(pool.Count)];

                ItemObject drop = baseItem;
                if (enchanting && dressLore != null)
                {
                    int level = SotorRivalSeeder.HeroCasterLevel(lord, lord.Clan.Tier);
                    int cap = TierCap(level);
                    var fitting = SotorItemTraitManager.CraftableTraits
                        .Where(t => t.RequiredLore == dressLore && t.LearnThreshold <= cap && t.IsValidForItem(baseItem))
                        .ToList();
                    var traits = new List<string>();
                    for (int i = 0; i < (level >= 6 ? 2 : 1) && fitting.Count > 0; i++)
                    {
                        var pick = fitting[MBRandom.RandomInt(fitting.Count)];
                        traits.Add(pick.ItemTraitStringId);
                        fitting.Remove(pick);
                    }
                    if (traits.Count > 0) drop = SotorEnchantmentHelper.CreateEnchantedItem(baseItem, traits) ?? baseItem;
                }
                roster.AddToCounts(drop, 1);
                SotorLog.Info($"Defeat drop: lore gear '{drop.Name}' from {lord.Name} (clan lore '{clanLore}').");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Lore gear drop failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void StopVanillaLootCopies(PartyBase winner, PartyBase defeated, ItemRoster loot)
        {
            try
            {
                if (winner != PartyBase.MainParty || loot == null || loot.Count == 0) return;
                var behavior = SotorEnchantingBehavior.Instance;
                if (behavior == null || behavior.EnchantedItems.Count == 0) return;

                foreach (var element in loot.ToList())
                {
                    var copy = element.EquipmentElement;
                    if (copy.Item == null || element.Amount <= 0) continue;
                    if (!behavior.EnchantedItems.TryGetValue(copy.Item, out var data) || data == null) continue;
                    var original = TaleWorlds.ObjectSystem.MBObjectManager.Instance.GetObject<ItemObject>(data.OriginalItemStringId);
                    loot.AddToCounts(copy, -element.Amount);
                    if (original != null) loot.AddToCounts(new EquipmentElement(original, copy.ItemModifier), element.Amount);
                    SotorLog.Info($"Battle loot: '{copy.Item.Name}' x{element.Amount} off {defeated?.Name} was a copy of worn gear; "
                                  + $"given as plain '{original?.Name}' instead.");
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"StopVanillaLootCopies failed: {ex.Message}");
            }
        }
    }
}
