using System.Collections.Generic;
using SOTOR.Extensions;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem
{

    public class SotorBlastOfAgonyScript : MissileScript
    {
        protected override void HandleCollision(Vec3 position, Vec3 normal)
        {
            try
            {

                if (CasterAgent != null && ((Agent.Main != null && CasterAgent == Agent.Main) || SotorRogueNecromancer.IsVisitingLich(CasterAgent.Character)
                                            || SotorPowers.IsMythic(CasterAgent.GetHero())))
                {
                    var hero = CasterAgent.GetHero();
                    var info = hero?.GetExtendedInfo();

                    if (info != null) hero.AddWindsOfMagic(info.MaxWindsOfMagic * SotorMythicPowers.AgonyWindsShareFor(SotorMythicPowers.StepsFor(hero)));
                }
            }
            catch (System.Exception ex)
            {
                SotorLog.Warn($"Blast of Agony: the Winds back failed ({ex.GetType().Name}): {ex.Message}");
            }

            if (position.IsValid && position.IsNonZero)
                SotorLog.Debug($"Blast of Agony by '{CasterAgent?.Name}' struck at {position} "
                              + $"({(CasterAgent != null ? CasterAgent.Position.Distance(position) : -1f):0.0} m from him).");
            base.HandleCollision(position, normal);
        }

        protected override List<TriggeredEffect> GetEffectsToTrigger()
        {
            var effects = base.GetEffectsToTrigger();

            float bonus = SotorMythicPowers.AgonyRadiusBonusFor(CasterAgent);
            float damage = SotorMythicPowers.AgonyDamageFactorFor(CasterAgent);
            foreach (var effect in effects)
            {
                if (effect != null)
                {
                    effect.RadiusBonus = bonus;
                    effect.DamageFactor = damage;
                }
            }

            if (SotorMythicPowers.AgonyRaisesHost(SotorMythicPowers.StepsFor(CasterAgent?.GetHero())))
            {
                var host = TriggeredEffectManager.GetTemplate(SotorMythicPowers.AgonyHostEffectId);
                if (host != null) effects.Add(new TriggeredEffect(host) { OwnerSpellName = effects.Count > 0 ? effects[0]?.OwnerSpellName : null });
            }
            return effects;
        }
    }
}
