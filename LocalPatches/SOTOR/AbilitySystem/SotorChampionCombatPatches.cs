using System;
using System.Reflection;
using HarmonyLib;
using SandBox.GameComponents;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;
using Helpers;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.CharacterDevelopment;

namespace SOTOR.AbilitySystem
{

    [HarmonyPatchCategory(SotorPatchCategories.MissionOnly)]
    [HarmonyPatch(typeof(Agent), nameof(Agent.EquipItemsFromSpawnEquipment))]
    public static class SotorChampionScalePatch
    {
        private static readonly MethodInfo SetInitialAgentScale = AccessTools.Method(typeof(Agent), "SetInitialAgentScale");
        private static bool _logged, _wraithLogged;

        public static void Postfix(Agent __instance)
        {
            try
            {
                if (SetInitialAgentScale == null || !__instance.IsHuman) return;
                bool champion = SotorNecromanticChampionHelper.IsChampion(__instance);
                float scale = champion ? SotorNecromanticChampionHelper.ChampionScaleFor(__instance.Character)
                                       : SotorMythicHooks.AgentSize(__instance);
                if (scale <= 0f) return;
                float before = __instance.AgentScale;
                SetInitialAgentScale.Invoke(__instance, new object[] { scale });
                if (champion ? !_logged : !_wraithLogged)
                {
                    if (champion) _logged = true;
                    else _wraithLogged = true;
                    SotorLog.Info($"{(champion ? "Champion" : "The Gravemoot's Wraith")} size: the engine had him at {before:0.000}, set {scale:0.000}, now reads {__instance.AgentScale:0.000}.");
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Champion scale failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(SandboxAgentStatCalculateModel), nameof(SandboxAgentStatCalculateModel.GetEffectiveSkill))]
    public static class SotorChampionSkillPatch
    {
        public static void Postfix(ref int __result, Agent agent, SkillObject skill)
        {
            try
            {
                if (!SotorNecromanticChampionHelper.IsCombatSkill(skill) || !SotorNecromanticChampionHelper.IsChampion(agent)) return;
                int ladder = SotorNecromanticChampionHelper.ChampionSkill(agent.Character);
                if (ladder > __result) __result = ladder;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Champion skill failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(CharacterObject), nameof(CharacterObject.GetPerkValue))]
    public static class SotorChampionPerkValuePatch
    {
        public static void Postfix(ref bool __result, CharacterObject __instance, PerkObject perk)
        {
            if (!__result && !__instance.IsHero && SotorNecromanticChampionHelper.HasPerk(__instance, perk)) __result = true;
        }
    }

    [HarmonyPatch(typeof(PerkHelper), nameof(PerkHelper.AddPerkBonusForCharacter))]
    public static class SotorChampionPerkBonusPatch
    {
        public static void Prefix(ref ExplainedNumber bonuses, out float __state)
        {
            __state = bonuses.ResultNumber;
        }

#if BL13 || BL14
        public static void Postfix(PerkObject perk, CharacterObject character, bool isPrimaryBonus, ref ExplainedNumber bonuses,
            bool shouldApplyNavalMultiplier, float __state)
        {
            try
            {
                if (character == null || character.IsHero || bonuses.ResultNumber != __state) return;
                if (!SotorNecromanticChampionHelper.HasPerk(character, perk)) return;
                float naval = shouldApplyNavalMultiplier ? 0.5f : 1f;
                if (isPrimaryBonus && perk.PrimaryRole == PartyRole.Personal)
                    SotorChampionPerkMath.AddToStat(ref bonuses, perk.PrimaryIncrementType, perk.PrimaryBonus * naval, perk);
                else if (!isPrimaryBonus && perk.SecondaryRole == PartyRole.Personal)
                    SotorChampionPerkMath.AddToStat(ref bonuses, perk.SecondaryIncrementType, perk.SecondaryBonus * naval, perk);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Champion perk bonus failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
#else

        public static void Postfix(PerkObject perk, CharacterObject character, bool isPrimaryBonus, ref ExplainedNumber bonuses,
            BattleEnvironment battleEnvironment, float __state)
        {
            try
            {
                if (character == null || character.IsHero || bonuses.ResultNumber != __state) return;
                if (!SotorNecromanticChampionHelper.HasPerk(character, perk)) return;
                if (!PerkHelper.TryGetPerkEffectBonus(perk, isPrimaryBonus, out float bonus, battleEnvironment)) return;
                if (isPrimaryBonus && perk.PrimaryRole == PartyRole.Personal)
                    SotorChampionPerkMath.AddToStat(ref bonuses, perk.PrimaryIncrementType, bonus, perk);
                else if (!isPrimaryBonus && perk.SecondaryRole == PartyRole.Personal)
                    SotorChampionPerkMath.AddToStat(ref bonuses, perk.SecondaryIncrementType, bonus, perk);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Champion perk bonus failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
#endif
    }

    [HarmonyPatch(typeof(PerkHelper), nameof(PerkHelper.AddEpicPerkBonusForCharacter))]
    public static class SotorChampionEpicPerkBonusPatch
    {
        public static void Prefix(ref ExplainedNumber bonuses, out float __state)
        {
            __state = bonuses.ResultNumber;
        }

#if !(BL13 || BL14)

        public static void Postfix(PerkObject perk, CharacterObject character, SkillObject skillType, bool isPrimaryBonus,
            ref ExplainedNumber bonuses, int skillRequired, int effectiveSkill, BattleEnvironment battleEnvironment, float __state)
        {
            try
            {
                if (character == null || character.IsHero || bonuses.ResultNumber != __state) return;
                if (!SotorNecromanticChampionHelper.HasPerk(character, perk)) return;
                int skill = SotorNecromanticChampionHelper.ChampionSkill(character);
                if (skill < 0) skill = effectiveSkill >= 0 ? effectiveSkill : character.GetSkillValue(skillType);
                if (skill <= skillRequired) return;
                if (!PerkHelper.TryGetPerkEffectBonus(perk, isPrimaryBonus, out float bonus, battleEnvironment)) return;
                SotorChampionPerkMath.AddToStat(ref bonuses, isPrimaryBonus ? perk.PrimaryIncrementType : perk.SecondaryIncrementType,
                    bonus * (skill - skillRequired), perk);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Champion epic perk bonus failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
#else
        public static void Postfix(PerkObject perk, CharacterObject character, SkillObject skillType, bool applyPrimaryBonus,
            ref ExplainedNumber bonuses, int skillRequired, bool shouldApplyNavalMultiplier, float __state)
        {
            try
            {
                if (character == null || character.IsHero || bonuses.ResultNumber != __state) return;
                if (!SotorNecromanticChampionHelper.HasPerk(character, perk)) return;
                int skill = SotorNecromanticChampionHelper.ChampionSkill(character);
                if (skill < 0) skill = character.GetSkillValue(skillType);
                if (skill <= skillRequired) return;
                float naval = shouldApplyNavalMultiplier ? 0.5f : 1f;
                if (applyPrimaryBonus)
                    SotorChampionPerkMath.AddToStat(ref bonuses, perk.PrimaryIncrementType, perk.PrimaryBonus * (skill - skillRequired) * naval, perk);
                else
                    SotorChampionPerkMath.AddToStat(ref bonuses, perk.SecondaryIncrementType, perk.SecondaryBonus * (skill - skillRequired) * naval, perk);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Champion epic perk bonus failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
#endif
    }

    internal static class SotorChampionPerkMath
    {
        public static void AddToStat(ref ExplainedNumber stat, EffectIncrementType type, float number, PerkObject perk)
        {
            if (type == EffectIncrementType.Add) stat.Add(number, perk.Name);
            else if (type == EffectIncrementType.AddFactor) stat.AddFactor(number, perk.Name);
        }
    }

    [HarmonyPatch(typeof(SandboxAgentStatCalculateModel), nameof(SandboxAgentStatCalculateModel.UpdateAgentStats))]
    public static class SotorChampionAggressionPatch
    {
        public static void Postfix(Agent agent, AgentDrivenProperties agentDrivenProperties)
        {
            try
            {

                if (agentDrivenProperties == null || !(SotorNecromanticChampionHelper.NeverBlocks(agent) || SotorMythicHooks.IsTroll(agent))) return;
                agentDrivenProperties.AIBlockOnDecideAbility = 0f;
                agentDrivenProperties.AIParryOnDecideAbility = 0f;
                agentDrivenProperties.AIParryOnAttackAbility = 0f;
                agentDrivenProperties.AIParryOnAttackingContinueAbility = 0f;
                agentDrivenProperties.AIDecideOnAttackChance = 0f;
                agentDrivenProperties.AiDefendWithShieldDecisionChanceValue = 0f;
                agentDrivenProperties.AIAttackOnDecideChance = 1f;
                agentDrivenProperties.AIAttackOnParryChance = 1f;
                agentDrivenProperties.AISetNoAttackTimerAfterBeingHitAbility = 1f;
                agentDrivenProperties.AISetNoAttackTimerAfterBeingParriedAbility = 1f;
                agentDrivenProperties.AiDecideOnAttackWhenReceiveHitTiming = 0f;
                agentDrivenProperties.AiDecideOnAttackContinueAction = 0f;
                agentDrivenProperties.AIHoldingReadyMaxDuration = 0f;

                if (SotorMythicHooks.IsTroll(agent))
                {
                    agentDrivenProperties.SwingSpeedMultiplier *= SotorMythicHooks.TrollAttackSpeed;
                    agentDrivenProperties.ThrustOrRangedReadySpeedMultiplier *= SotorMythicHooks.TrollAttackSpeed;
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Champion aggression failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(SandboxAgentApplyDamageModel), nameof(SandboxAgentApplyDamageModel.DecideAgentShrugOffBlow))]
    public static class SotorChampionUnstoppablePatch
    {
        public static void Postfix(ref bool __result, Agent victimAgent)
        {
            if (!__result && (SotorNecromanticChampionHelper.IsChampion(victimAgent) || SotorMythicHooks.IsTroll(victimAgent))) __result = true;
        }
    }

    [HarmonyPatch(typeof(SandboxAgentApplyDamageModel), nameof(SandboxAgentApplyDamageModel.CalculateRemainingMomentum))]
    public static class SotorChampionSlicePatch
    {
        public static void Postfix(ref float __result, float originalMomentum, in Blow b, Agent attacker,
            in AttackCollisionData collisionData, in MissionWeapon attackerWeapon)
        {
            try
            {
                if (!SotorNecromanticChampionHelper.IsChampion(attacker)) return;
                if (collisionData.IsMissile || collisionData.AttackBlockedWithShield) return;
                float want = originalMomentum * 0.3f;
                if (b.InflictedDamage > 0 && !collisionData.CollidedWithShieldOnBack && collisionData.IsColliderAgent
                    && !collisionData.IsHorseCharge && b.StrikeType != StrikeType.Thrust && !attackerWeapon.IsEmpty
                    && SotorNecromanticChampionHelper.IsTwoHandedWeapon(attackerWeapon.CurrentUsageItem)
                    && !MissionCombatMechanicsHelper.HitWithAnotherBone(in collisionData, attacker, in attackerWeapon))
                {
                    float cleave = originalMomentum * (1f - b.AbsorbedByArmor / (float)b.InflictedDamage) * 0.5f;
                    if (cleave >= 0.25f && cleave > want) want = cleave;
                }
                if (__result < want) __result = want;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Champion slice failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(SandboxAgentApplyDamageModel), nameof(SandboxAgentApplyDamageModel.CanWeaponKnockDown))]
    public static class SotorChampionKnockDownPatch
    {
        public static void Postfix(ref bool __result, Agent attackerAgent, Agent victimAgent, WeaponComponentData attackerWeapon,
            in Blow blow, in AttackCollisionData collisionData)
        {
            try
            {
                if (__result || victimAgent == null || !SotorNecromanticChampionHelper.IsChampion(attackerAgent)) return;
                if (!SotorNecromanticChampionHelper.IsTwoHandedWeapon(attackerWeapon)) return;
                int part = (int)collisionData.VictimHitBodyPart;
                bool where = (part >= 0 && part <= 6) || (!victimAgent.HasMount && collisionData.VictimHitBodyPart == BoneBodyPartType.Legs);
                if (!where) return;
                if (attackerWeapon.IsPolearm && blow.StrikeType == StrikeType.Thrust)
                {
                    __result = true;
                }
                else if (attackerWeapon.IsMeleeWeapon && blow.StrikeType == StrikeType.Swing)
                {
                    __result = MissionCombatMechanicsHelper.DecideSweetSpotCollision(in collisionData);
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Champion knockdown failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(SandboxAgentApplyDamageModel), nameof(SandboxAgentApplyDamageModel.ApplyDamageAmplifications))]
    public static class SotorChampionShieldBreakerPatch
    {
        public static void Postfix(ref float __result, in AttackInformation attackInformation, in AttackCollisionData collisionData,
            float baseDamage)
        {
            try
            {
                if (!collisionData.AttackBlockedWithShield && !collisionData.CollidedWithShieldOnBack) return;
                var attacker = attackInformation.AttackerAgent;
                if (attacker == null || !SotorNecromanticChampionHelper.IsChampion(attacker)) return;
                var weapon = attackInformation.AttackerWeapon.CurrentUsageItem;
                if (weapon == null || !weapon.IsMeleeWeapon || !SotorNecromanticChampionHelper.IsTwoHandedWeapon(weapon)
                    || weapon.RelevantSkill == DefaultSkills.TwoHanded) return;
                float bonus = 0f;
                foreach (var perk in new[] { DefaultPerks.TwoHanded.WoodChopper, DefaultPerks.TwoHanded.ShieldBreaker })
                {
                    if (SotorNecromanticChampionHelper.HasPerk(attacker.Character, perk)) bonus += perk.PrimaryBonus;
                }
                if (bonus > 0f) __result += baseDamage * bonus;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Champion shield breaking failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(SandboxAgentApplyDamageModel), nameof(SandboxAgentApplyDamageModel.DecideCrushedThrough))]
    public static class SotorChampionMonsterAttackPatch
    {
        private const float CrushEnergy = 58f;

        public static void Postfix(ref bool __result, Agent attackerAgent, float totalAttackEnergy, Agent.UsageDirection attackDirection,
            StrikeType strikeType, WeaponComponentData defendItem, bool isPassiveUsage)
        {
            try
            {
                if (__result || !(SotorNecromanticChampionHelper.IsChampion(attackerAgent) || SotorMythicHooks.IsTroll(attackerAgent))) return;
                if (defendItem == null || !defendItem.IsShield)
                {
                    __result = true;
                    return;
                }
                if (isPassiveUsage || strikeType != StrikeType.Swing || attackDirection != Agent.UsageDirection.AttackUp) return;
                var wielded = attackerAgent.WieldedWeapon;
                if (wielded.IsEmpty || wielded.CurrentUsageItem == null) return;
                __result = totalAttackEnergy > CrushEnergy * 1.2f;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Champion crush-through failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
