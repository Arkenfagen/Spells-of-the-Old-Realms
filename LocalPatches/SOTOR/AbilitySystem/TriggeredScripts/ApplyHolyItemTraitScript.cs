using System.Collections.Generic;
using System.Linq;
using SOTOR.Items;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.TriggeredScripts
{

    public class ApplyHolyItemTraitScript : ITriggeredScript
    {
        public const string TraitId = "holy_weapon_30";

        private static bool _warnedMissing;

        public void OnTrigger(Vec3 position, Agent triggeredByAgent, IEnumerable<Agent> triggeredAgents, float duration, TriggeredEffectTemplate template, string originSpell)
        {
            var targets = triggeredAgents?.Where(a => a != null && a.IsActive() && a.IsHuman).ToList();
            if (targets == null || targets.Count == 0 || duration <= 0f)
            {
                return;
            }

            var trait = SotorItemTraitManager.GetTrait(TraitId);
            if (trait == null)
            {
                if (!_warnedMissing)
                {
                    _warnedMissing = true;
                    SotorLog.Warn($"ApplyHolyItemTraitScript: item trait '{TraitId}' is not loaded (sotor_itemtraits_mythic.xml); Vanquish blesses nothing.");
                }
                return;
            }

            int blessed = 0;
            foreach (var agent in targets)
            {
                var component = agent.GetComponent<SotorItemTraitAgentComponent>();
                var weapon = WeaponFor(agent);
                if (component == null || weapon == null)
                {
                    continue;
                }
                component.AddTraitToWeapon(weapon, trait, duration);
                blessed++;
            }

            SotorLog.Info($"Vanquish: {originSpell ?? "holy weapons"} by '{triggeredByAgent?.Name}' blessed {blessed} of {targets.Count} "
                          + $"weapon(s) with {TraitId} for {duration:0}s.");
        }

        private static ItemObject WeaponFor(Agent agent)
        {
            var wielded = agent.WieldedWeapon;
            if (!wielded.IsEmpty && wielded.Item != null && wielded.CurrentUsageItem != null && !wielded.CurrentUsageItem.IsShield)
            {
                return wielded.Item;
            }
            for (var slot = EquipmentIndex.WeaponItemBeginSlot; slot < EquipmentIndex.NumAllWeaponSlots; slot++)
            {
                var w = agent.Equipment[slot];
                if (!w.IsEmpty && w.Item != null && w.CurrentUsageItem != null
                    && w.CurrentUsageItem.IsMeleeWeapon && !w.CurrentUsageItem.IsShield)
                {
                    return w.Item;
                }
            }
            return null;
        }
    }
}
