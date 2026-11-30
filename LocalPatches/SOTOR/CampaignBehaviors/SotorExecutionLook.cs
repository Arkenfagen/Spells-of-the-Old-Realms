using System;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.SceneInformationPopupTypes;
using TaleWorlds.Core;

namespace SOTOR.CampaignBehaviors
{

    public sealed class SotorExecutionLook : CampaignBehaviorBase
    {
        private static bool _patched;
        private static FieldInfo _useExecutioner;

        public override void RegisterEvents()
        {
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, _ => Patch());
        }

        public override void SyncData(IDataStore dataStore) { }

        private static void Patch()
        {
            if (_patched) return;
            _patched = true;
            try
            {
                Harmony harmony = SubModule.HarmonyInstance;
                MethodInfo original = AccessTools.Method(typeof(HeroExecutionSceneNotificationData), "GetSceneNotificationCharacters");
                if (harmony == null || original == null)
                {
                    SotorLog.Warn("Execution look: native's execution characters not found - executions keep native's executioner clothes.");
                    return;
                }
                _useExecutioner = AccessTools.Field(typeof(HeroExecutionSceneNotificationData), "_useExecutioner");
                harmony.Patch(original, prefix: new HarmonyMethod(typeof(SotorExecutionLook), nameof(OwnArmorPrefix)));
                SotorLog.Info("Execution look: executions show the executioner in his own armor.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Execution look: the patch failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static bool OwnArmorPrefix(HeroExecutionSceneNotificationData __instance, ref SceneNotificationData.SceneNotificationCharacter[] __result)
        {
            try
            {
                if (_useExecutioner != null && _useExecutioner.GetValue(__instance) is bool headsman && headsman) return true;
                SceneNotificationData.SceneNotificationCharacter[] own = Characters(__instance.Victim, __instance.Executer);
                if (own == null) return true;
                __result = own;
                return false;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Execution look: own armor failed ({ex.GetType().Name}): {ex.Message}; native's look.");
                return true;
            }
        }

        public static SceneNotificationData.SceneNotificationCharacter[] Characters(Hero victim, Hero executer)
        {
            if (victim == null || executer == null) return null;
            return new[]
            {
                CampaignSceneNotificationHelper.CreateNotificationCharacterFromHero(victim, VictimGear(victim)),
                CampaignSceneNotificationHelper.CreateNotificationCharacterFromHero(executer, ExecutionerGear(executer)),
            };
        }

        public static Equipment ExecutionerGear(Hero executer)
        {
            Equipment gear = (executer.BattleEquipment ?? new Equipment()).Clone(true);
            for (EquipmentIndex i = EquipmentIndex.WeaponItemBeginSlot; i <= EquipmentIndex.ExtraWeaponSlot; i++)
                gear.AddEquipmentToSlotWithoutAgent(i, default(EquipmentElement));
            gear.AddEquipmentToSlotWithoutAgent(EquipmentIndex.Horse, default(EquipmentElement));
            gear.AddEquipmentToSlotWithoutAgent(EquipmentIndex.HorseHarness, default(EquipmentElement));
            ItemObject axe = TaleWorlds.ObjectSystem.MBObjectManager.Instance.GetObject<ItemObject>("execution_axe");
            if (axe != null) gear.AddEquipmentToSlotWithoutAgent(EquipmentIndex.WeaponItemBeginSlot, new EquipmentElement(axe));
            return gear;
        }

        public static Equipment VictimGear(Hero victim)
        {
            Equipment gear = (victim.BattleEquipment ?? new Equipment()).Clone(true);
            for (EquipmentIndex i = EquipmentIndex.WeaponItemBeginSlot; i <= EquipmentIndex.ExtraWeaponSlot; i++)
                gear.AddEquipmentToSlotWithoutAgent(i, default(EquipmentElement));
            gear.AddEquipmentToSlotWithoutAgent(EquipmentIndex.NumAllWeaponSlots, default(EquipmentElement));
            return gear;
        }
    }
}
