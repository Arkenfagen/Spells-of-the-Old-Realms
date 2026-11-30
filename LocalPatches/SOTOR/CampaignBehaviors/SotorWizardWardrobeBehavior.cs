using System;
using System.Collections.Generic;
using SOTOR.AbilitySystem;
using SOTOR.Extensions;
using SOTOR.Extensions.ExtendedInfoSystem;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.ObjectSystem;

namespace SOTOR.CampaignBehaviors
{

    public class SotorWizardWardrobeBehavior : CampaignBehaviorBase
    {
        private class Wardrobe
        {
            public string[] Armor;
            public string[] Staffs;

            public Dictionary<string, string> ForWomen;
        }

        private static readonly Dictionary<string, Wardrobe> ByLore = new Dictionary<string, Wardrobe>
        {
            [SotorLores.LoreOfFire] = new Wardrobe
            {
                Armor = new[] { "sotor_empire_head_helm_bright_wizard_001", "sotor_empire_body_robe_bright_wizard_001", "sotor_empire_shoulder_cape_bright_wizard_001", "sotor_empire_arm_bracers_bright_wizard_001", "sotor_empire_leg_boots_bright_wizard_001" },
                Staffs = new[] { "sotor_empire_staff_bw_001_combined", "sotor_empire_weapon_staff_bw_001" },
            },
            [SotorLores.LoreOfHeavens] = new Wardrobe
            {
                Armor = new[] { "sotor_empire_head_hat_celestial_wizard_001", "sotor_empire_body_robe_celestial_wizard_001", "sotor_empire_shoulder_pauldron_celestial_wizard_001", "sotor_empire_arm_bracers_celestial_wizard_001", "sotor_empire_leg_boots_celestial_wizard_001" },
                Staffs = new[] { "sotor_empire_staff_cw_002_combined", "sotor_empire_weapon_staff_cl_001" },
            },
            [SotorLores.LoreOfLight] = new Wardrobe
            {
                Armor = new[] { "sotor_empire_head_hat_light_wizard_001", "sotor_empire_body_robe_light_wizard_001", "sotor_empire_shoulder_pauldron_light_wizard_001", "sotor_empire_arm_bracers_light_wizard_001", "sotor_empire_leg_boots_light_wizard_001" },
                Staffs = new[] { "sotor_empire_staff_lw_001_combined", "sotor_empire_weapon_staff_lw_001" },
            },
            [SotorLores.LoreOfMetal] = new Wardrobe
            {
                Armor = new[] { "sotor_empire_head_mask_gold_wizard_001", "sotor_empire_body_robe_gold_wizard_001", "sotor_empire_shoulder_cape_gold_wizard_001", "sotor_empire_arm_bracers_gold_wizard_001", "sotor_empire_leg_boots_gold_wizard_001" },
                Staffs = new[] { "sotor_empire_staff_metal_001" },
            },
            [SotorLores.LoreOfLife] = new Wardrobe
            {

                Armor = new[] { "sotor_empire_head_hat_life_wizard_001", "sotor_empire_body_robe_life_wizard_001", "sotor_druid_cape", "sotor_druid_bracers", "sotor_druid_boots" },
                ForWomen = new Dictionary<string, string>
                {
                    ["sotor_empire_body_robe_life_wizard_001"] = "sotor_druid_garb_f",
                    ["sotor_druid_bracers"] = "sotor_druid_armbands_f",
                },
                Staffs = new[] { "sotor_prophetess_staff_combined" },
            },
            [SotorLores.LoreOfBeasts] = new Wardrobe
            {
                Armor = new[] { "sotor_empire_head_hat_beast_wizard_001", "sotor_empire_body_robe_beast_wizard_001" },
                Staffs = new[] { "sotor_empire_staff_lw_003_combined" },
            },
            [SotorLores.LoreOfDeath] = new Wardrobe
            {

                Armor = new string[0],
                Staffs = new[] { "sotor_empire_staff_death_003" },
            },

            [SotorLores.LoreOfNecromancy] = new Wardrobe
            {
                Armor = new[] { "sotor_necromancer_hood", "sotor_necromancer_robe", "sotor_necromancer_shoulders", "sotor_necromancer_boots" },
                Staffs = new[] { "sotor_necromancer_staff" },
            },
        };

        internal static bool TryGetOutfit(string loreId, out string[] armor, out string[] staffs)
        {
            armor = staffs = null;
            if (loreId == null || !ByLore.TryGetValue(loreId, out Wardrobe wardrobe)) return false;
            armor = wardrobe.Armor;
            staffs = wardrobe.Staffs;
            return true;
        }

        private List<string> _originals = new List<string>();

        private List<string> _gifted = new List<string>();

        public override void RegisterEvents()
        {
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, _ => Sweep());
            CampaignEvents.DailyTickEvent.AddNonSerializedListener(this, Sweep);
            CampaignEvents.NewCompanionAdded.AddNonSerializedListener(this, OnHired);
        }

        public override void SyncData(IDataStore dataStore)
        {
            dataStore.SyncData("_sotorWardrobeOriginals", ref _originals);
            dataStore.SyncData("_sotorWardrobeGifted", ref _gifted);
            if (_originals == null) _originals = new List<string>();
            if (_gifted == null) _gifted = new List<string>();
        }

        private static bool IsGeneric(Hero hero)
        {
            var template = hero?.CharacterObject?.OriginalCharacter;
            string raw = template?.Name?.Value;
            return raw != null && raw.Contains("{FIRSTNAME}");
        }

        private static Wardrobe WardrobeOf(Hero hero)
        {
            var lores = hero?.GetExtendedInfo()?.AcquiredLores;
            if (lores == null) return null;
            foreach (string lore in lores)
            {
                if (lore != null && ByLore.TryGetValue(lore, out var w)) return w;
            }
            return null;
        }

        public static readonly Dictionary<string, string> ArchmageStaffs = new Dictionary<string, string>
        {
            [SotorLores.HighMagic] = "sotor_we_weapon_staff_exiled_wizard_001",
            [SotorLores.DarkMagic] = "sotor_vc_weapon_staff_nm_002",
        };

        public static List<string> LoreGear(string loreId, Hero forHero = null)
        {
            var ids = new List<string>();
            if (string.IsNullOrEmpty(loreId)) return ids;
            if (ByLore.TryGetValue(loreId, out var w))
            {
                if (forHero != null)
                {
                    ids.AddRange(ArmorFor(forHero, w));
                }
                else
                {
                    ids.AddRange(w.Armor);
                    if (w.ForWomen != null)
                    {
                        foreach (string swap in w.ForWomen.Values)
                            foreach (string piece in swap.Split('|'))
                                if (!string.IsNullOrEmpty(piece)) ids.Add(piece);
                    }
                }
                if (w.Staffs != null) ids.AddRange(w.Staffs);
            }
            if (ArchmageStaffs.TryGetValue(loreId, out string staff)) ids.Add(staff);
            var distinct = new List<string>();
            foreach (string id in ids) if (!distinct.Contains(id)) distinct.Add(id);
            return distinct;
        }

        private static HashSet<string> _allLoreGear;
        public static bool IsLoreGearId(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return false;
            if (_allLoreGear == null)
            {
                var all = new HashSet<string>(StringComparer.Ordinal);
                foreach (string lore in ByLore.Keys) foreach (string id in LoreGear(lore)) all.Add(id);
                foreach (string id in ArchmageStaffs.Values) all.Add(id);
                _allLoreGear = all;
            }
            return _allLoreGear.Contains(itemId);
        }

        private static IEnumerable<string> ArmorFor(Hero hero, Wardrobe w)
        {
            foreach (string id in w.Armor)
            {
                string piece = hero.IsFemale && w.ForWomen != null && w.ForWomen.TryGetValue(id, out string swap) ? Pick(hero, swap) : id;
                if (!string.IsNullOrEmpty(piece)) yield return piece;
            }
        }

        private static string Pick(Hero hero, string options)
        {
            string[] all = options.Split('|');
            if (all.Length == 1) return all[0];
            uint seed = (uint)(hero.StringId ?? "").GetDeterministicHashCode();
            return all[seed % (uint)all.Length];
        }

        private static bool IsUnhiredWanderer(Hero hero)
            => hero != null && hero.IsAlive && hero.IsWanderer && !hero.IsNotable && !hero.IsChild
               && !ExtendedInfoManager.IsPlayerSideCaster(hero);

        private void Sweep()
        {
            try
            {

                var dressed = new HashSet<string>();
                foreach (string row in _originals) dressed.Add(row.Split('|')[0]);
                foreach (string heroId in new List<string>(dressed))
                {
                    Hero hero = MBObjectManager.Instance.GetObject<Hero>(heroId);
                    if (hero == null || !hero.IsAlive) { Forget(heroId); continue; }
                    if (ExtendedInfoManager.IsPlayerSideCaster(hero)) continue;

                    Wardrobe was = WardrobeOf(hero);
                    if (!SotorSettings.EnableRivalCasters || was == null || was.Armor.Length == 0) RestoreCivilian(hero);
                }
                if (!SotorSettings.EnableRivalCasters) return;

                foreach (Hero hero in Hero.AllAliveHeroes)
                {
                    if (!IsUnhiredWanderer(hero) || !IsGeneric(hero) || dressed.Contains(hero.StringId)) continue;
                    Wardrobe w = WardrobeOf(hero);
                    if (w == null || w.Armor.Length == 0) continue;
                    DressCivilian(hero, w);
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Wardrobe: sweep failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void DressCivilian(Hero hero, Wardrobe w)
        {
            Equipment civ = hero.CivilianEquipment;
            int put = 0;
            foreach (string id in ArmorFor(hero, w))
            {
                ItemObject item = MBObjectManager.Instance.GetObject<ItemObject>(id);
                if (item == null || !TrySlot(item, out EquipmentIndex slot)) continue;
                EquipmentElement old = civ[slot];
                _originals.Add(string.Join("|", hero.StringId, ((int)slot).ToString(), old.Item?.StringId ?? "", old.ItemModifier?.StringId ?? ""));
                civ[slot] = new EquipmentElement(item);
                put++;
            }
            if (put > 0) SotorLog.Info($"Wardrobe: {hero.Name} ({hero.StringId}) dressed in his tradition's robes ({put} pieces).");
        }

        private void RestoreCivilian(Hero hero)
        {
            Equipment civ = hero.CivilianEquipment;
            foreach (string row in RowsFor(hero.StringId))
            {
                string[] p = row.Split('|');
                if (p.Length < 4 || !int.TryParse(p[1], out int slot)) continue;
                civ[(EquipmentIndex)slot] = Element(p[2], p[3]);
            }
            Forget(hero.StringId);
            SotorLog.Info($"Wardrobe: {hero.Name} back in his own clothes.");
        }

        private void OnHired(Hero hero)
        {
            try
            {
                if (hero == null || _gifted.Contains(hero.StringId)) return;
                Wardrobe w = WardrobeOf(hero);
                if (w == null) { Forget(hero.StringId); return; }
                ItemRoster bag = MobileParty.MainParty?.ItemRoster;
                if (bag == null) return;
                int toBag = 0;

                if (IsGeneric(hero))
                {

                    Equipment battle = hero.BattleEquipment;
                    foreach (string id in ArmorFor(hero, w))
                    {
                        ItemObject item = MBObjectManager.Instance.GetObject<ItemObject>(id);
                        if (item == null || !TrySlot(item, out EquipmentIndex slot)) continue;
                        EquipmentElement old = battle[slot];
                        if (!old.IsEmpty) { bag.AddToCounts(old, 1); toBag++; }
                        battle[slot] = new EquipmentElement(item);
                    }

                    var rows = RowsFor(hero.StringId);
                    if (rows.Count > 0)
                    {
                        foreach (string row in rows)
                        {
                            string[] p = row.Split('|');
                            if (p.Length < 4) continue;
                            EquipmentElement old = Element(p[2], p[3]);
                            if (!old.IsEmpty) { bag.AddToCounts(old, 1); toBag++; }
                        }
                        Forget(hero.StringId);
                    }
                    else
                    {
                        Equipment civ = hero.CivilianEquipment;
                        foreach (string id in ArmorFor(hero, w))
                        {
                            ItemObject item = MBObjectManager.Instance.GetObject<ItemObject>(id);
                            if (item == null || !TrySlot(item, out EquipmentIndex slot)) continue;
                            EquipmentElement old = civ[slot];
                            if (!old.IsEmpty) { bag.AddToCounts(old, 1); toBag++; }
                            civ[slot] = new EquipmentElement(item);
                        }
                    }
                }
                else
                {

                    foreach (string id in ArmorFor(hero, w))
                    {
                        ItemObject item = MBObjectManager.Instance.GetObject<ItemObject>(id);
                        if (item == null) continue;
                        bag.AddToCounts(item, 1);
                        toBag++;
                    }
                }

                foreach (string id in w.Staffs)
                {
                    ItemObject item = MBObjectManager.Instance.GetObject<ItemObject>(id);
                    if (item == null) continue;
                    bag.AddToCounts(item, 1);
                    toBag++;
                }

                _gifted.Add(hero.StringId);
                SotorLog.Info($"Wardrobe: hired {hero.Name} ({(IsGeneric(hero) ? "generic, robes on" : "named, left as made")}); {toBag} item(s) to the party inventory.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Wardrobe: hire handling failed for {hero?.Name} ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static bool TrySlot(ItemObject item, out EquipmentIndex slot)
        {
            switch (item.ItemType)
            {
                case ItemObject.ItemTypeEnum.HeadArmor: slot = EquipmentIndex.Head; return true;
                case ItemObject.ItemTypeEnum.BodyArmor: slot = EquipmentIndex.Body; return true;
                case ItemObject.ItemTypeEnum.Cape: slot = EquipmentIndex.Cape; return true;
                case ItemObject.ItemTypeEnum.HandArmor: slot = EquipmentIndex.Gloves; return true;
                case ItemObject.ItemTypeEnum.LegArmor: slot = EquipmentIndex.Leg; return true;
                default: slot = EquipmentIndex.None; return false;
            }
        }

        private static EquipmentElement Element(string itemId, string modifierId)
        {
            if (string.IsNullOrEmpty(itemId)) return default(EquipmentElement);
            ItemObject item = MBObjectManager.Instance.GetObject<ItemObject>(itemId);
            if (item == null) return default(EquipmentElement);
            ItemModifier mod = string.IsNullOrEmpty(modifierId) ? null : MBObjectManager.Instance.GetObject<ItemModifier>(modifierId);
            return new EquipmentElement(item, mod);
        }

        private List<string> RowsFor(string heroId)
        {
            var rows = new List<string>();
            string prefix = heroId + "|";
            foreach (string row in _originals) if (row.StartsWith(prefix, StringComparison.Ordinal)) rows.Add(row);
            return rows;
        }

        private void Forget(string heroId)
        {
            string prefix = heroId + "|";
            _originals.RemoveAll(r => r.StartsWith(prefix, StringComparison.Ordinal));
        }
    }
}
