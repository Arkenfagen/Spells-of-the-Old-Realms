using System;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem
{

    [HarmonyPatchCategory(SotorPatchCategories.LateCompat)]
    [HarmonyPatch]
    public static class SotorChampionRotPlatePatch
    {
        private const string RotModel = "ROT.Models.ROTAgentStatCalculateModel";

        public static bool Prepare() => TargetMethod() != null;

        public static MethodBase TargetMethod()
        {
            var type = AccessTools.TypeByName(RotModel);
            return type == null ? null : AccessTools.Method(type, "UpdateAgentStats");
        }

        public static void Postfix(Agent agent, AgentDrivenProperties agentDrivenProperties)
        {
            try
            {
                if (agentDrivenProperties == null || !SotorNecromanticChampionHelper.IsChampion(agent)) return;
                float plate = (IsPlate(agent, EquipmentIndex.Cape) ? 0.2f : 0f)
                              + (IsPlate(agent, EquipmentIndex.Body) ? 0.5f : 0f)
                              + (IsPlate(agent, EquipmentIndex.Leg) ? 0.3f : 0f);
                if (plate <= 0f) return;
                bool hero = agent.Character != null && agent.Character.IsHero;
                float attack = 1f - plate * (1f - (hero ? 0.9f : 0.66f));
                float move = 1f - plate * 0.34f;
                if (attack > 0.01f)
                {
                    agentDrivenProperties.SwingSpeedMultiplier /= attack;
                    agentDrivenProperties.ThrustOrRangedReadySpeedMultiplier /= attack;
                }
                if (move > 0.01f)
                {
                    agentDrivenProperties.CombatMaxSpeedMultiplier /= move;
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Champion RoT plate exemption failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static bool IsPlate(Agent agent, EquipmentIndex index)
        {
            var item = agent?.SpawnEquipment?[index].Item;
            return item?.ArmorComponent != null && item.ArmorComponent.MaterialType == ArmorComponent.ArmorMaterialTypes.Plate;
        }
    }
}
