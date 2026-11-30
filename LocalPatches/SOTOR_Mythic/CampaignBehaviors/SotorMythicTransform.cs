using System;
using System.Collections.Generic;
using System.Linq;
using SOTOR.AbilitySystem;
using SOTOR.Items;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.ObjectSystem;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorMythicTransform
    {
        public const string LichRace = SotorUndeadLordsBehavior.RaceId;
        public const string VampireRace = SotorUndeadLordsBehavior.VampireRaceId;

        public static readonly string[] LichRegalia = { "sotor_lich_robe", "sotor_lich_mantle", "sotor_vc_weapon_staff_nm_002" };
        public static readonly string[] VampireRegalia =
        {
            "sotor_vc_head_helm_vampire_lord_001", "sotor_vc_body_armor_vampire_lord_001", "sotor_vc_shoulder_pauldron_vampire_lord_001",
            "sotor_vc_arm_gauntlet_vampire_lord_001", "sotor_vc_leg_boots_vampire_lord_001", "sotor_vc_weapon_sword_vampire_001",
        };

        public const string ShamshirId = "sotor_shamshir";

        public const string AncientRobeId = "sotor_lich_robe_ancient", AncientMantleId = "sotor_lich_mantle_ancient",
            AncientStaffId = "sotor_ancient_lich_staff";

        private static readonly Dictionary<string, string[]> RegaliaTraits = new Dictionary<string, string[]>
        {
            [AncientRobeId] = new[] { "sotor_mythic_lich_robe", "asrai_enchant_embrace_isha" },
            [AncientMantleId] = new[] { "sotor_mythic_lich_mantle", "asrai_enchant_embrace_isha", "asrai_enchant_radiance_woods" },
            [AncientStaffId] = new[] { "sotor_mythic_ancient_staff", "emp_enchant_shyish_blight", "asrai_enchant_vengeance_khaine" },

            [ShamshirId] = new[] { "dw_rune_cleaving", "dw_master_rune_swiftness", "dw_master_rune_breaking" },

            [NehushtanId] = new[] { "sotor_mythic_nehushtan", "sotor_mythic_nehushtan_live" },

            [SotorRivalLich.CrownId] = new[] { "sotor_mythic_neb_crown", "vc_enchant_secrets_wsoran" },
            [SotorRivalLich.RobesId] = new[] { "sotor_mythic_neb_robes", "vc_enchant_legacy_arkhan" },
            [SotorRivalLich.PeltId] = new[] { "vc_enchant_nightshroud", "vc_enchant_ethereal_whispers" },

            [SotorRivalLich.BootsId] = new[] { "emp_enchant_shyish_messengers", "asrai_enchant_embrace_isha" },
            [SotorRivalLich.NamtarId] = new[] { "sotor_mythic_namtar", "emp_enchant_shyish_blight", "we_enchant_emissaries_mirai" },

            [SOTOR.AbilitySystem.Missions.SotorServantTrialCourt.RobeId] =new[] { "sotor_mythic_sycorax_robe", "vc_enchant_legacy_arkhan", "vc_enchant_nightshroud" },

            ["sotor_sycorax_robe"] = new[] { "we_enchant_tranquillity_cadai", "vc_enchant_nightshroud" },
            ["sotor_sycorax_neckguard"] = new[] { "dw_master_rune_adamant", "emp_enchant_shyish_messengers" },
            ["sotor_sycorax_vambraces"] = new[] { "dw_rune_spell_eating" },
            ["sotor_sycorax_boots"] = new[] { "dw_master_rune_gromril", "asrai_enchant_embrace_isha" },
        };

        public const string NehushtanId = "sotor_gravemoot_nehushtan";

        public static bool IsRegalia(string itemId) => itemId != null && RegaliaTraits.ContainsKey(itemId);

        public static void RegisterRegalia()
        {
            foreach (var pair in RegaliaTraits)
            {
                SotorExtendedItemManager.RegisterItemTraits(pair.Key, pair.Value);
            }
            LogShamshir();
        }

        private static readonly string[] LoggedWeapons = { "sotor_vc_weapon_staff_nm_002", AncientStaffId, SotorRivalLich.NamtarId, "sotor_vc_weapon_sword_vampire_001" };

        private static void LogShamshir()
        {
            foreach (string id in new[] { ShamshirId }.Concat(LoggedWeapons))
            {
                try
                {
                    var w = MBObjectManager.Instance.GetObject<ItemObject>(id)?.WeaponComponent?.PrimaryWeapon;
                    if (w == null)
                    {
                        SotorLog.Warn($"Weapon stats: {id} did not load.");
                        continue;
                    }
                    SotorLog.Info($"Weapon stats: {id}: length {w.WeaponLength}, swing {w.SwingDamage} {w.SwingDamageType} at speed {w.SwingSpeed}, "
                                  + $"thrust {w.ThrustDamage} {w.ThrustDamageType} at speed {w.ThrustSpeed}, handling {w.Handling}.");
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Weapon stats: could not read {id} ({ex.GetType().Name}): {ex.Message}");
                }
            }
        }

        public static void GiveShamshir()
        {
            var roster = MobileParty.MainParty?.ItemRoster;
            var item = MBObjectManager.Instance.GetObject<ItemObject>(ShamshirId);
            if (roster == null || item == null)
            {
                SotorLog.Warn($"Shamshir: not given (roster {(roster != null)}, item {(item != null)}).");
                return;
            }
            var legendary = MBObjectManager.Instance.GetObject<ItemModifier>("sotor_shamshir_legendary")
                            ?? MBObjectManager.Instance.GetObject<ItemModifier>("legendary_sword");
            roster.AddToCounts(new EquipmentElement(item, legendary), 1);

            var line = SotorText.GetObject("sotor_myth_vis_shamshir_given");
            line.SetTextVariable("ITEM", item.Name);
            InformationManager.DisplayMessage(new InformationMessage(line.ToString(), Colors.Magenta));
            SotorLog.Info($"Shamshir: given{(legendary != null ? " (legendary)" : " (no legendary modifier found)")}.");
        }

        private static void GiveRegalia(string[] ids, string messageId)
        {
            var roster = MobileParty.MainParty?.ItemRoster;
            if (roster == null) return;
            var names = new List<string>();
            foreach (string id in ids)
            {
                var item = MBObjectManager.Instance.GetObject<ItemObject>(id);
                if (item == null)
                {
                    SotorLog.Warn($"Mythic transform: reward item {id} is missing; not given.");
                    continue;
                }
                roster.AddToCounts(item, 1);
                names.Add(item.Name.ToString());
            }
            if (names.Count == 0) return;
            SotorLog.Info($"Mythic transform: given {string.Join(", ", ids)}.");
            if (messageId == null) return;
            var line = SotorText.GetObject(messageId);
            line.SetTextVariable("ITEMS", string.Join(", ", names));
            InformationManager.DisplayMessage(new InformationMessage(line.ToString(), Colors.Magenta));
        }

        public static void GiveLichRegalia() => GiveRegalia(LichRegalia, "sotor_myth_lich_robe_given");

        public static bool HoldsLichRegalia()
        {
            var party = MobileParty.MainParty;
            if (party == null) return false;
            string robe = LichRegalia[0];
            foreach (var e in party.ItemRoster)
                if (e.EquipmentElement.Item?.StringId == robe) return true;
            foreach (var t in party.MemberRoster.GetTroopRoster())
            {
                Hero h = t.Character?.HeroObject;
                if (h == null) continue;
                foreach (var gear in new[] { h.BattleEquipment, h.CivilianEquipment })
                    for (int i = 0; i < (int)EquipmentIndex.NumEquipmentSetSlots; i++)
                        if (gear?[i].Item?.StringId == robe) return true;
            }
            return false;
        }

        public static int RaceIndex(string id)
        {
            try
            {
                return FaceGen.GetRaceOrDefault(id);
            }
            catch
            {
                return -1;
            }
        }

        private static bool SetRace(Hero hero, string raceId)
        {
            if (hero?.CharacterObject == null) return false;
            int race = RaceIndex(raceId);

            if (race <= 0)
            {
                SotorLog.Warn($"Mythic transform: race {raceId} did not load ({race}); {hero.Name} keeps their look.");
                return false;
            }
            if (hero.CharacterObject.Race != race) hero.CharacterObject.Race = race;
            return true;
        }

        private static void AddToPage(Hero hero, string id)
        {
            try
            {
                var line = SotorText.GetObject(id);
                Helpers.StringHelpers.SetCharacterProperties("CHARACTER", hero.CharacterObject, line);
                line.SetTextVariable("YEAR", CampaignTime.Now.GetYear.ToString());
                string before = hero.EncyclopediaText?.ToString() ?? "";
                hero.EncyclopediaText = new TaleWorlds.Localization.TextObject("{=!}" + (string.IsNullOrEmpty(before) ? "" : before + " ") + line);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic transform: the encyclopedia line failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static void ReapplyRace()
        {
            Hero main = Hero.MainHero;
            if (main == null) return;
            if (SotorMythicPathBehavior.IsLich(main) && SetRace(main, LichRace)) SotorLog.Info($"Mythic transform: {main.Name} is a lich ({LichRace}).");
            else if (SotorMythicPathBehavior.IsVampire(main) && SetRace(main, VampireRace)) SotorLog.Info($"Mythic transform: {main.Name} is a vampire ({VampireRace}).");
        }

        public static void BloodKissPlayer()
        {
            Hero main = Hero.MainHero;
            if (main == null) return;
            SotorUndeadLordsBehavior.EndPregnancy(main);
            SetRace(main, VampireRace);
            InformationManager.DisplayMessage(new InformationMessage(SotorText.Rendered("sotor_myth_blood_kissed"), Colors.Magenta));
            AddToPage(main, "sotor_myth_page_kissed");
            SotorLog.Info($"Mythic transform: {main.Name} took the Blood Kiss and is a fledgling.");
        }

        public static void RiseLich()
        {
            Hero main = Hero.MainHero;
            var b = SotorMythicPathBehavior.Current;
            if (main == null || b == null) return;
            SotorUndeadLordsBehavior.EndPregnancy(main);
            b.Rise();

            SotorPowers.OnRisenLich(main);
            SetRace(main, LichRace);

            var spellcraft = SotorSkills.Spellcraft;
            if (spellcraft != null && main.GetSkillValue(spellcraft) < 300) main.SetSkillValue(spellcraft, 300);
            main.HitPoints = main.MaxHitPoints;

            AddToPage(main, "sotor_myth_page_lich");
            SotorLog.Info($"Mythic transform: {main.Name} rose a lich (Spellcraft {main.GetSkillValue(spellcraft)}).");
        }

        public static void RiseVampire()
        {
            Hero main = Hero.MainHero;
            var b = SotorMythicPathBehavior.Current;
            if (main == null || b == null) return;
            b.Rise();
            SetRace(main, VampireRace);
            main.HitPoints = main.MaxHitPoints;
            GiveRegalia(VampireRegalia, "sotor_myth_blood_regalia");
            AddToPage(main, "sotor_myth_page_blood");
            SotorLog.Info($"Mythic transform: {main.Name} rose from the coffin with the full blood.");
        }
    }
}
