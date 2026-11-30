using System;
using SOTOR.AbilitySystem.StatusEffects;
using SOTOR.Extensions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem
{

    public static class SotorMythicPowers
    {
        public const string BlastOfAgonyId = SotorPowers.BlastOfAgony;
        public const string MistFormId = SotorPowers.MistForm;

        public const string RedFuryId = SotorPowers.RedFury;

        public static readonly string[] WheelPowers = { BlastOfAgonyId, MistFormId, RedFuryId };

        public const string AgonyEffectId = "apply_blastofagony";

        public const float AgonyWindsShare = 0.025f;
        public const float AgonyRadiusPerSpellcraft = 0.01f;

        public const string MistEffectId = "apply_mistwalk";
        public const string MistSmokeStatusId = "mistwalk_base";
        public const string MistHealStatusId = "sotor_mistform_heal";
        public const string MistWindsStatusId = "sotor_mistform_winds";
        public static readonly string[] MistStatusIds = { MistSmokeStatusId, MistHealStatusId, MistWindsStatusId };

        public const float MistDurationPerAthletics = 0.03f;
        public const float MistFlightSpeed = 10f;
        public const float MistMinGroundDistance = 2f;
        public const float MistLiftOnEnter = 3f;
        public const float MistCameraAddedDistance = 200f;

        public static bool IsMythicPower(string abilityId) => abilityId == BlastOfAgonyId || abilityId == MistFormId || abilityId == RedFuryId;

        public static int StepsFor(Hero hero)
        {
            if (hero == null) return 0;
            if (SotorPowers.IsMythic(hero)) return 5;
            return SotorArcaneConduitHelper.CastingLevelToPieces(SotorSpellcraftHelper.GetCastingLevel(hero));
        }

        public static int StepsFor(Hero hero, int stagedPieces) => hero != null && SotorPowers.IsMythic(hero) ? 5 : stagedPieces;

        public const int AgonyCooldown = 60;

        public static bool AgonyHomes(int steps) => steps >= 3;
        public static bool AgonyRaisesHost(int steps) => steps >= 4;

        public static bool AgonyCastsTwice(int steps) => steps >= 5;
        public static bool AgonyMedicineRadius(int steps) => steps >= 3;

        public static int AgonyDamageFor(int steps) => (int)Math.Round(80f * (steps >= 3 ? 1.25f : 1f) * (steps >= 5 ? 1.15f : 1f));

        public static int AgonyCooldownFor(int steps) => steps >= 4 ? (int)Math.Round(AgonyCooldown * 0.75f) : AgonyCooldown;

        public static float AgonyWindsShareFor(int steps) => steps >= 5 ? 0.04f : AgonyWindsShare;

        public static float AgonyRadiusFor(Hero hero, int steps)
        {
            int points = SkillOf(hero, SotorSkills.Spellcraft) + SkillOf(hero, DefaultSkills.Roguery)
                         + (AgonyMedicineRadius(steps) ? SkillOf(hero, DefaultSkills.Medicine) : 0);
            return AgonyBaseRadius + AgonyRadiusPerSpellcraft * points;
        }

        public static float AgonyBaseRadius => TriggeredEffectManager.GetTemplate(AgonyEffectId)?.Radius ?? 3f;

        public static float AgonyBaseDamage => TriggeredEffectManager.GetTemplate(AgonyEffectId)?.DamageAmount ?? 80;

        public static float AgonyRadiusBonusFor(Agent caster)
        {
            Hero hero = caster?.GetHero();
            return Math.Max(0f, AgonyRadiusFor(hero, StepsFor(hero)) - AgonyBaseRadius);
        }

        public static float AgonyDamageFactorFor(Agent caster)
        {
            float baseDamage = AgonyBaseDamage;
            return baseDamage > 0f ? AgonyDamageFor(StepsFor(caster?.GetHero())) / baseDamage : 1f;
        }

        public static SeekerParameters AgonySeekerFor(Agent caster)
        {
            if (!AgonyHomes(StepsFor(caster?.GetHero()))) return null;
            return new SeekerParameters { Proportional = 0.5f, Derivative = 0f, DisableDistance = 2f };
        }

        private static Mission _secondCastMission;
        private static readonly System.Collections.Generic.HashSet<int> _secondCastUsed = new System.Collections.Generic.HashSet<int>();

        public static bool TakeSecondCast(Agent caster)
        {
            if (caster == null || Mission.Current == null || !AgonyCastsTwice(StepsFor(caster.GetHero()))) return false;

            if (_secondCastMission != Mission.Current)
            {
                _secondCastMission = Mission.Current;
                _secondCastUsed.Clear();
            }
            return _secondCastUsed.Add(caster.Index);
        }

        public const string AgonyHostEffectId = "summon_agony_spirit_host";

        public static string GetSpellbookValue(Hero hero, SpellCastingLevel stagedLevel)
        {
            int steps = StepsFor(hero, SotorArcaneConduitHelper.StagedPieces(hero, stagedLevel));
            var damage = SotorText.GetObject("sotor_sb_val_agony_dmg");
            damage.SetTextVariable("DMG", AgonyDamageFor(steps));
            var radius = SotorText.GetObject("sotor_sb_val_agony_radius");
            radius.SetTextVariable("M", AgonyRadiusFor(hero, steps).ToString("0.#"));
            var cooldown = SotorText.GetObject("sotor_sb_val_agony_cd");
            cooldown.SetTextVariable("SEC", AgonyCooldownFor(steps));
            return string.Join(" · ", Keep(damage.ToString()), Keep(radius.ToString()), Keep(cooldown.ToString()));
        }

        private static string Keep(string part) => part.Replace(' ', ' ');

        private static readonly float[] MistDurationBySteps = { 4f, 6f, 9f, 11f, 14f, 16f };

        public static float MistDurationFor(int steps) => MistDurationBySteps[steps < 0 ? 0 : (steps > 5 ? 5 : steps)];

        public static int MistStepsFor(Hero hero)
        {
            if (hero == null) return 0;
            int athletics = hero.GetSkillValue(DefaultSkills.Athletics);
            return Math.Max(1, Math.Min(5, 1 + athletics / 100));
        }

        public static float MistDurationFor(Hero hero) => MistDurationFor(MistStepsFor(hero));

        public static float MistDurationFor(Agent caster) => MistDurationFor(caster?.GetHero());

        public static int MistHealthFor(int steps) => 2 + steps;

        public static int MistWindsFor(int steps) => 1 + steps / 2;

        public static int MistCooldownFor(int steps) => 55 - 5 * steps;

        public static int CooldownFor(string abilityId, Hero hero)
        {
            int steps = StepsFor(hero);
            if (abilityId == BlastOfAgonyId) return AgonyCooldownFor(steps);
            if (abilityId == MistFormId) return MistCooldownFor(MistStepsFor(hero));
            return -1;
        }

        private static int SkillOf(Hero hero, SkillObject skill)
        {
            if (hero == null || skill == null) return 0;
            try
            {
                return Math.Max(0, hero.GetSkillValue(skill));
            }
            catch
            {
                return 0;
            }
        }
    }
}
