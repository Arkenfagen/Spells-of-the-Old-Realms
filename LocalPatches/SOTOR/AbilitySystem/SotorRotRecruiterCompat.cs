using System;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.ComponentInterfaces;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;

namespace SOTOR.AbilitySystem
{

    public static class SotorRotRecruiterCompat
    {
        private const string RecruiterTypeName = "ROT.CampaignBehaviors.ROTTroopRecruiter";
        private const string UpgradeModelTypeName = "ROT.Models.ROTTroopUpgradeModel";

        private static bool _applied;
        private static FieldInfo _previousModelField;

        public static void ApplyIfPresent()
        {
            if (_applied) return;
            _applied = true;

            try
            {
                Type recruiter = AccessTools.TypeByName(RecruiterTypeName);
                Type upgradeModel = AccessTools.TypeByName(UpgradeModelTypeName);
                if (recruiter == null && upgradeModel == null)
                {
                    SotorLog.Info("RoT recruiter compat: Realm of Thrones not loaded - nothing to do.");
                    return;
                }

                var harmony = SubModule.HarmonyInstance;
                if (harmony == null)
                {
                    SotorLog.Warn("RoT recruiter compat: no Harmony instance - not applied; RoT will swap undead for living troops.");
                    return;
                }

                PatchExchange(harmony, recruiter);
                PatchUpgradeChance(harmony, upgradeModel);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"RoT recruiter compat failed ({ex.GetType().Name}): {ex.Message}. RoT will swap undead for living troops.");
            }
        }

        private static void PatchExchange(Harmony harmony, Type recruiter)
        {
            try
            {
                MethodInfo target = recruiter != null ? AccessTools.Method(recruiter, "ExchangeClanTroops") : null;
                if (target == null)
                {
                    SotorLog.Warn("RoT recruiter compat: ROTTroopRecruiter.ExchangeClanTroops not found (RoT changed?) - "
                                  + "AI necromancers' undead will still be swapped for living troops.");
                    return;
                }
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(SotorRotRecruiterCompat)
                    .GetMethod(nameof(ExchangeClanTroopsPrefix), BindingFlags.Static | BindingFlags.NonPublic)));
                SotorLog.Info("RoT recruiter compat: undead are kept out of RoT's troop exchange.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"RoT recruiter compat: exchange patch failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void PatchUpgradeChance(Harmony harmony, Type upgradeModel)
        {
            try
            {
                MethodInfo target = upgradeModel != null ? AccessTools.Method(upgradeModel, "GetUpgradeChanceForTroopUpgrade") : null;
                _previousModelField = upgradeModel != null ? AccessTools.Field(upgradeModel, "_previousModel") : null;
                if (target == null || _previousModelField == null)
                {
                    SotorLog.Warn("RoT recruiter compat: ROTTroopUpgradeModel upgrade chance not found (RoT changed?) - "
                                  + "undead in AI parties will always take their first upgrade branch.");
                    return;
                }
                harmony.Patch(target, postfix: new HarmonyMethod(typeof(SotorRotRecruiterCompat)
                    .GetMethod(nameof(UpgradeChancePostfix), BindingFlags.Static | BindingFlags.NonPublic)));
                SotorLog.Info("RoT recruiter compat: undead pick their upgrade branch the native way.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"RoT recruiter compat: upgrade patch failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static bool ExchangeClanTroopsPrefix(object[] __args)
        {
            try
            {
                if (__args == null) return true;
                CharacterObject troop = null;
                Hero owner = null;
                Settlement settlement = null;
                foreach (var arg in __args)
                {
                    if (troop == null && arg is CharacterObject c) troop = c;
                    else if (owner == null && arg is Hero h) owner = h;
                    else if (settlement == null && arg is Settlement s) settlement = s;
                }

                if (!SkeletonUpkeep.IsSkeletonChar(troop) && !SotorRogueNecromancer.Is(troop)) return true;
                if (IsOthers(owner?.Clan) || IsOthers(settlement?.OwnerClan)) return true;
                return false;
            }
            catch
            {

            }
            return true;
        }

        private static bool IsOthers(Clan clan) => clan?.Culture?.StringId == SotorUndead.RotOthersCultureId;

        private static void UpgradeChancePostfix(object __instance, object[] __args, ref float __result)
        {
            try
            {
                if (__args == null || __args.Length < 3) return;
                var troop = __args[1] as CharacterObject;
                if (!SkeletonUpkeep.IsSkeletonChar(troop)) return;
                var party = __args[0] as PartyBase;
                if (party == null || !(__args[2] is int index)) return;
                if (_previousModelField?.GetValue(__instance) is PartyTroopUpgradeModel previous)
                {
                    __result = previous.GetUpgradeChanceForTroopUpgrade(party, troop, index);
                }
            }
            catch
            {

            }
        }
    }
}
