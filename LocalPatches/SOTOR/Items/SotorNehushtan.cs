using System;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace SOTOR.Items
{

    public static class SotorNehushtan
    {
        public const string TraitId = "sotor_mythic_nehushtan";
        public const string NamtarTraitId = "sotor_mythic_namtar";
        public const string AncientStaffTraitId = "sotor_mythic_ancient_staff";

        private const string NehushtanId = "sotor_gravemoot_nehushtan";

        private const string NamtarId = "sotor_neb_namtar";

        private const string AncientStaffId = "sotor_ancient_lich_staff";
        public const float SpellDamage = 0.30f, HealPerWinds = 1f, MinHeal = 5f, NamtarSpellDamage = 0.25f, AncientStaffSpellDamage = 0.25f;
        private static bool _healLogged;

        public static bool MayCarryCasterStats(SotorItemTrait trait) =>
            trait?.ItemTraitStringId == TraitId || trait?.ItemTraitStringId == NamtarTraitId || trait?.ItemTraitStringId == AncientStaffTraitId;

        public static bool Carries(Agent agent) => Carries(agent, NehushtanId);

        private static bool Carries(Agent agent, string itemId)
        {
            if (agent == null || !agent.IsActive()) return false;
            try
            {
                for (var i = EquipmentIndex.WeaponItemBeginSlot; i < EquipmentIndex.NumAllWeaponSlots; i++)
                {
                    var item = agent.Equipment[i].Item;
                    if (item != null && item.StringId == itemId) return true;
                }
            }
            catch
            {

            }
            return false;
        }

        public static float SpellDamageBonus(Agent caster) =>
            (Carries(caster, NehushtanId) ? SpellDamage : 0f) + (Carries(caster, NamtarId) ? NamtarSpellDamage : 0f)
            + (Carries(caster, AncientStaffId) ? AncientStaffSpellDamage : 0f);

        public static void OnSpellCast(Agent caster, int windsCost)
        {
            if (windsCost <= 0 || !Carries(caster)) return;
            try
            {
                float before = caster.Health;
                caster.Health = Math.Min(caster.HealthLimit, before + Math.Max(MinHeal, windsCost * HealPerWinds));
                if (_healLogged) return;
                _healLogged = true;
                SotorLog.Info($"Nehushtan: Look Upon It and Live, {caster.Character?.StringId} healed {before:0} -> {caster.Health:0} for a {windsCost}-Winds spell.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Nehushtan: the heal failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
