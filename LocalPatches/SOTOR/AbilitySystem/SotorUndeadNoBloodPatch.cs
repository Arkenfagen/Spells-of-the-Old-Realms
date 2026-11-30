using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem
{

    internal static class SotorNoBlood
    {
        public static bool DoesNotBleed(Agent victim)
        {
            if (victim == null || !victim.IsHuman) return false;
            BasicCharacterObject character = victim.Character;
            if (character == null) return false;
            if (character.Culture?.StringId == SkeletonUpkeep.SkeletonCultureId) return true;
            if (SotorRogueNecromancer.IsLich(character)) return true;

            if (SotorMythicHooks.HasSkeletonRace(victim)) return true;
            Hero hero = (character as CharacterObject)?.HeroObject;
            return hero != null && (SotorMythicHooks.IsUndeadLord(hero) || SotorMythicHooks.IsLich(hero));
        }

        public static void Clear(ref HitParticleResultData data)
        {
            data.StartHitParticleIndex = -1;
            data.ContinueHitParticleIndex = -1;
            data.EndHitParticleIndex = -1;
        }
    }

    [HarmonyPatchCategory(SotorPatchCategories.MissionOnly)]
    [HarmonyPatch(typeof(DefaultDamageParticleModel), nameof(DefaultDamageParticleModel.GetMeleeAttackBloodParticles))]
    public static class SotorNoBloodMeleePatch
    {
        public static void Postfix(Agent victim, ref HitParticleResultData particleResultData)
        {
            try
            {
                if (SotorNoBlood.DoesNotBleed(victim)) SotorNoBlood.Clear(ref particleResultData);
            }
            catch
            {

            }
        }
    }

    [HarmonyPatchCategory(SotorPatchCategories.MissionOnly)]
    [HarmonyPatch(typeof(DefaultDamageParticleModel), nameof(DefaultDamageParticleModel.GetMeleeAttackSweatParticles))]
    public static class SotorNoBloodSweatPatch
    {
        public static void Postfix(Agent victim, ref HitParticleResultData particleResultData)
        {
            try
            {
                if (SotorNoBlood.DoesNotBleed(victim)) SotorNoBlood.Clear(ref particleResultData);
            }
            catch
            {

            }
        }
    }

    [HarmonyPatchCategory(SotorPatchCategories.MissionOnly)]
    [HarmonyPatch(typeof(DefaultDamageParticleModel), nameof(DefaultDamageParticleModel.GetMissileAttackParticle))]
    public static class SotorNoBloodMissilePatch
    {
        public static void Postfix(Agent victim, ref int __result)
        {
            try
            {
                if (SotorNoBlood.DoesNotBleed(victim)) __result = -1;
            }
            catch
            {

            }
        }
    }
}
