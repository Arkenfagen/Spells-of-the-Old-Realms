using System;
using SOTOR.Extensions;
using SOTOR.Extensions.ExtendedInfoSystem;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CharacterDevelopment;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;
using TaleWorlds.ObjectSystem;

namespace SOTOR.AbilitySystem
{

    public static class SotorNecromanticChampionHelper
    {
        public const string AbilityId = "NecromanticChampion";
        public const string TriggeredEffectId = "summon_necromantic_champion";

        private static readonly string[] TroopByPieces =
            { "sotor_skeleton_champion", "sotor_skeleton_champion", "sotor_grave_champion", "sotor_dread_champion", "sotor_undead_champion", "sotor_undead_champion" };
        private static readonly int[] TierHealthByPieces = { 60, 60, 70, 80, 90, 130 };
        private static readonly float[] WindsShareByPieces = { 0.02f, 0.03f, 0.04f, 0.05f, 0.06f, 0.06f };

        private static readonly int[] DrainPerSecondByPieces = { 2, 2, 2, 1, 1, 0 };
        private static readonly int[] CooldownByPieces = { 120, 120, 100, 80, 60, 60 };

        public const int BaseHealth = 100;
        public const float HealthPerSpellcraftPoint = 0.33f;
        public const float MinWindsPerKill = 1f;
        public const int XpPerVictimLevel = 5;

        public static bool IsChampionActive(Hero hero) => SotorPowers.Holds(hero, SotorPowers.Champion);

        public static bool IsConduitActive(Hero hero) => SotorPowers.Holds(hero, SotorPowers.Conduit);

        public static int GetPieces(Hero hero) => SotorArcaneConduitHelper.GetPieces(hero);

        public static int PiecesFor(Agent caster)
        {
            if (caster != null && _piecesMission == Mission.Current && _piecesFor.TryGetValue(caster.Index, out int own)) return own;
            if (caster != null && SotorRogueNecromancer.CastsAsLich(caster.Character)) return SotorRogueNecromancer.LichChampionPieces;
            if (caster != null && SotorRogueNecromancer.Is(caster.Character)) return SotorRogueNecromancer.ChampionPieces;
            return GetPieces(caster.GetHero());
        }

        private static readonly System.Collections.Generic.Dictionary<int, int> _piecesFor = new System.Collections.Generic.Dictionary<int, int>();
        private static Mission _piecesMission;

        public static void SetPiecesFor(Agent caster, int pieces)
        {
            if (caster == null) return;
            if (_piecesMission != Mission.Current)
            {
                _piecesMission = Mission.Current;
                _piecesFor.Clear();
            }
            _piecesFor[caster.Index] = pieces;
        }

        public static void ClearPiecesFor() => _piecesFor.Clear();

        public const string BodyWardStatusId = "sotor_champion_body_ward";
        private static readonly float[] BodyWardByPieces = { 0.50f, 0.60f, 0.70f, 0.80f, 0.90f, 0.90f };

        public static float BodyWardFor(int pieces) => BodyWardByPieces[Clamp(pieces)];

        public static int ChampionTierOf(BasicCharacterObject troop)
        {
            string id = troop?.StringId;
            if (id == null) return -1;
            for (int tier = 0; tier < ChampionTroops.Length; tier++)
            {
                if (ChampionTroops[tier] == id) return tier;
            }
            return -1;
        }

        public static bool IsChampion(Agent agent) => agent != null && ChampionTierOf(agent.Character) >= 0;

        private static readonly string[][] EnchantmentsByTier =
        {
            new string[0],
            new string[0],
            new[] { "vc_enchant_drinker_blood" },
            new[] { "vc_enchant_drinker_blood", "emp_enchant_azyr_gale", "vc_enchant_chilling_hand" },
        };

        public static string[] WeaponEnchantmentsFor(BasicCharacterObject troop)
        {
            int tier = ChampionTierOf(troop);
            return tier < 0 ? new string[0] : EnchantmentsByTier[tier];
        }

        private static readonly EquipmentIndex[] ArmorSlots =
            { EquipmentIndex.Head, EquipmentIndex.Cape, EquipmentIndex.Gloves, EquipmentIndex.Leg, EquipmentIndex.Body };

        private static readonly string[] MarshalArmorEnchantments =
            { null, "eo_enchant_sanctuary_saphery", "dw_master_rune_gromril", null, "dw_master_rune_gromril" };

        private static readonly string[][] ArmorEnchantmentsByTier =
        {
            null,
            null,
            MarshalArmorEnchantments,
            new[] { "emp_enchant_shyish_messengers", "dw_master_rune_gromril", "dw_master_rune_gromril",
                    "eo_enchant_sanctuary_saphery", "dw_master_rune_gromril" },
        };

        public static bool NeverBlocks(Agent agent)
        {
            int tier = agent == null ? -1 : ChampionTierOf(agent.Character);
            return tier >= 2;
        }

        public static bool IsTwoHandedWeapon(WeaponComponentData weapon)
        {
            if (weapon == null) return false;
            switch (weapon.WeaponClass)
            {
                case WeaponClass.TwoHandedSword:
                case WeaponClass.TwoHandedAxe:
                case WeaponClass.TwoHandedMace:
                case WeaponClass.TwoHandedPolearm:
                    return true;
                default:
                    return false;
            }
        }

        public static string ArmorEnchantmentFor(BasicCharacterObject troop, EquipmentIndex slot)
        {
            int tier = ChampionTierOf(troop);
            var traits = tier < 0 ? null : ArmorEnchantmentsByTier[tier];
            if (traits == null) return null;
            int i = Array.IndexOf(ArmorSlots, slot);
            return i < 0 ? null : traits[i];
        }

        public static EquipmentIndex[] ArmorEnchantmentSlots => ArmorSlots;

        private static readonly int[] SkillByPieces = { 210, 240, 270, 300, 330, 360 };

        public static int SkillFor(int pieces) => SkillByPieces[Clamp(pieces)];

        public static int ChampionSkill(BasicCharacterObject troop)
        {
            Hero hero = Campaign.Current != null ? Hero.MainHero : null;
            if (hero == null) return -1;
            int pieces = GetPieces(hero);
            if (troop != null && troop.StringId != TroopFor(pieces)) return -1;
            return SkillFor(pieces);
        }

        public static bool IsCombatSkill(SkillObject skill)
        {
            return skill != null && (skill == DefaultSkills.OneHanded || skill == DefaultSkills.TwoHanded
                || skill == DefaultSkills.Polearm || skill == DefaultSkills.Bow || skill == DefaultSkills.Crossbow
                || skill == DefaultSkills.Throwing || skill == DefaultSkills.Athletics || skill == DefaultSkills.Riding);
        }

        public static int PerkHitPoints(BasicCharacterObject troop)
        {
            if (troop == null || ChampionTierOf(troop) < 0) return 0;
            float hp = 0f;
            foreach (var perk in new[] { DefaultPerks.Athletics.WellBuilt, DefaultPerks.OneHanded.Trainer,
                                         DefaultPerks.TwoHanded.ThickHides, DefaultPerks.OneHanded.UnwaveringDefense })
            {
                if (HasPerk(troop, perk)) hp += perk.PrimaryBonus;
            }
            var mighty = DefaultPerks.Athletics.MightyBlow;
            if (HasPerk(troop, mighty))
            {
                int athletics = ChampionSkill(troop);
                if (athletics < 0) athletics = troop.GetSkillValue(DefaultSkills.Athletics);
                hp += mighty.SecondaryBonus * Math.Max(0, athletics - 250);
            }
            return (int)hp;
        }

        public static bool HasPerk(BasicCharacterObject troop, TaleWorlds.CampaignSystem.CharacterDevelopment.PerkObject perk)
        {
            if (perk == null || troop == null || ChampionTierOf(troop) < 0 || !IsCombatSkill(perk.Skill)) return false;
            int skill = ChampionSkill(troop);
            if (skill < 0) skill = troop.GetSkillValue(perk.Skill);
            return perk.RequiredSkillValue <= skill;
        }

        private static readonly string[] ChampionTroops =
            { "sotor_skeleton_champion", "sotor_grave_champion", "sotor_dread_champion", "sotor_undead_champion" };

        public const float MagicalShare = 0.5f;
        private static readonly float[] MagicalAmpByTier = { 0.20f, 0.30f, 0.50f, 0.75f };

        public static float MagicalAmpFor(Agent agent) => MagicalAmpFor(agent?.Character);

        public static float MagicalAmpFor(BasicCharacterObject troop)
        {
            int tier = troop == null ? -1 : ChampionTierOf(troop);
            return tier < 0 ? 0f : MagicalAmpByTier[tier];
        }

        private const string ChaosWarriorKey =
            "<BodyProperties version=\"4\" age=\"25\" weight=\"0.2077\" build=\"0.9454\" key=\"0000E800004400001E4008CF4230A04B7543223FEEF0031097452024303565C501AD26130A77596845CCBADB4CBCBABC0000000000000016000000000B5C0006\" />";
        private const float MarauderOverHumanScale = 1.27f / 1.07f;
        private static float _championScale;
        private static bool _championScaleKnown;

        public static float ChampionScale()
        {
            if (_championScaleKnown) return _championScale;
            _championScaleKnown = true;
            float scale = 0f;
            try
            {
                if (BodyProperties.FromString(ChaosWarriorKey, out BodyProperties chaos))
                {
                    float human = TaleWorlds.MountAndBlade.MBBodyProperties.GetScaleFromKey(TaleWorlds.Core.FaceGen.GetRaceOrDefault("human"), 0, chaos);
                    scale = human * MarauderOverHumanScale;
                    SotorLog.Info($"Champion scale: {scale:0.000} (a chaos warrior's face on a human is {human:0.000}, x1.27/1.07).");
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Champion scale lookup failed ({ex.GetType().Name}): {ex.Message}");
            }

            _championScale = scale >= 1f && scale <= 1.6f ? scale : 0f;
            return _championScale;
        }

        private static readonly float[] ScaleShareByTier = { 0.88f, 0.92f, 0.96f, 1f };

        public static float ChampionScaleFor(BasicCharacterObject troop)
        {
            int tier = ChampionTierOf(troop);
            float full = ChampionScale();
            if (tier < 0 || full <= 0f) return 0f;
            return full * ScaleShareByTier[tier];
        }

        private static int Clamp(int pieces) => pieces < 0 ? 0 : (pieces > SotorArcaneConduitHelper.MythicPieces ? SotorArcaneConduitHelper.MythicPieces : pieces);

        public static bool Crumbles(int pieces) => DrainPerSecondFor(pieces) > 0;

        public static string TroopFor(int pieces) => TroopByPieces[Clamp(pieces)];

        public static float WindsShareFor(int pieces) => WindsShareByPieces[Clamp(pieces)];

        public static int DrainPerSecondFor(int pieces) => DrainPerSecondByPieces[Clamp(pieces)];

        public static int CooldownFor(int pieces) => CooldownByPieces[Clamp(pieces)];

        public static int MaxHealthFor(Agent caster, int pieces)
        {
            return BaseHealth + TierHealthByPieces[Clamp(pieces)] + (int)(HealthPerSpellcraftPoint * SpellcraftOf(caster));
        }

        public static int ShownHealthFor(Hero hero, int pieces)
        {
            var skill = SotorSkills.Spellcraft;
            int spellcraft = (hero != null && skill != null) ? hero.GetSkillValue(skill) : 0;
            var troop = MBObjectManager.Instance?.GetObject<BasicCharacterObject>(TroopFor(pieces));
            return BaseHealth + TierHealthByPieces[Clamp(pieces)] + (int)(HealthPerSpellcraftPoint * spellcraft) + PerkHitPoints(troop);
        }

        private static int SpellcraftOf(Agent caster)
        {
            if (caster != null && SotorRogueNecromancer.IsCaster(caster.Character)) return SotorRogueNecromancer.Spellcraft;
            Hero hero = caster.GetHero();
            var skill = SotorSkills.Spellcraft;
            return (hero != null && skill != null) ? hero.GetSkillValue(skill) : 0;
        }

        public static float WindsPerKill(Agent caster, int pieces)
        {
            Hero hero = caster.GetHero();
            float maxWinds = hero != null
                ? hero.GetExtendedInfo()?.MaxWindsOfMagic ?? SotorSpellcraftHelper.GetMaxWinds(hero)
                : (caster != null && SotorRogueNecromancer.Is(caster.Character) ? SotorRogueNecromancer.MaxWinds : 100f);
            return Math.Max(MinWindsPerKill, maxWinds * WindsShareFor(pieces));
        }

        public static string GetSpellbookLabel(SpellCastingLevel stagedLevel) => GetSpellbookLabel(null, stagedLevel);

        public static string GetSpellbookLabel(Hero hero, SpellCastingLevel stagedLevel)
        {
            int pieces = SotorArcaneConduitHelper.StagedPieces(hero, stagedLevel);
            var troop = MBObjectManager.Instance?.GetObject<BasicCharacterObject>(TroopFor(pieces));
            var label = SotorText.GetObject("sotor_sb_lbl_champion");
            label.SetTextVariable("TROOP", troop?.Name?.ToString() ?? TroopFor(pieces));
            return label.ToString();
        }

        public static string GetSpellbookValue(SpellCastingLevel stagedLevel) => GetSpellbookValue(null, stagedLevel);

        public static string GetSpellbookValue(Hero hero, SpellCastingLevel stagedLevel)
        {
            int pieces = SotorArcaneConduitHelper.StagedPieces(hero, stagedLevel);
            var winds = SotorText.GetObject("sotor_sb_val_champion_winds");
            winds.SetTextVariable("PCT", (int)Math.Round(WindsShareFor(pieces) * 100f));
            var drain = SotorText.GetObject(Crumbles(pieces) ? "sotor_sb_val_champion_drain" : "sotor_sb_val_champion_nodrain");
            drain.SetTextVariable("HP", DrainPerSecondFor(pieces));
            var cooldown = SotorText.GetObject("sotor_sb_val_champion_cd");
            cooldown.SetTextVariable("SEC", CooldownFor(pieces));
            return string.Join(" · ", Keep(winds.ToString()), Keep(drain.ToString()), Keep(cooldown.ToString()));
        }

        private static string Keep(string part) => part.Replace(' ', ' ');
    }
}
