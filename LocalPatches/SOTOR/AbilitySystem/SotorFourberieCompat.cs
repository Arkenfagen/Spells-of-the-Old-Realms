using System;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;

namespace SOTOR.AbilitySystem
{

    public static class SotorFourberieCompat
    {
        private const string BehaviorTypeName = "Fourberie.FourberieBehavior";
        private const string HelperTypeName = "Fourberie.VanillaHelperFourb";

        private static bool _tried;
        private static FieldInfo _crimeBasePartyField;

        public static void Ensure()
        {
            if (_tried) return;
            _tried = true;
            var harmony = SubModule.HarmonyInstance;
            if (harmony == null) return;

            Type behavior = AccessTools.TypeByName(BehaviorTypeName);
            if (behavior == null)
            {
                SotorLog.Info("Fourberie compat: Fourberie not loaded - nothing to do.");
                return;
            }
            _crimeBasePartyField = AccessTools.Field(behavior, "_crimeBaseParty");
            if (_crimeBasePartyField == null)
            {
                SotorLog.Warn("Fourberie compat: _crimeBaseParty not found (Fourberie changed?) - hideout skeletons cost wages and food as living men.");
                return;
            }
            Hook(harmony, behavior, "Ladswage", nameof(LadsWagePostfix), "hideout skeletons draw no wages");
            Hook(harmony, AccessTools.TypeByName(HelperTypeName), "CrimeBasePartyFoodChange", nameof(FoodEstimatePostfix),
                 "hideout food estimate leaves skeletons out");
            HookPickpocket(harmony);
        }

        private const string FourbControllerTypeName = "Fourberie.FourbMissionController";
        private static FieldInfo _agentLootField;

        internal static bool InOurMission
        {
            get
            {
                try
                {
                    string name = TaleWorlds.MountAndBlade.MissionState.Current?.MissionName;
                    return name != null && name.StartsWith("Sotor", StringComparison.Ordinal);
                }
                catch { return false; }
            }
        }

        private static void HookPickpocket(Harmony harmony)
        {
            try
            {
                Type controller = AccessTools.TypeByName(FourbControllerTypeName);
                if (controller == null)
                {
                    SotorLog.Warn("Fourberie compat: FourbMissionController not found (Fourberie changed?); its pickpocket is not barred in our missions.");
                    return;
                }
                _agentLootField = AccessTools.Field(controller, "_agentLoot");
                MethodInfo focus = AccessTools.Method(controller, "GetFocusableObjectInteractionInfoTexts");
                MethodInfo tick = AccessTools.Method(controller, "OnMissionTick");
                if (focus != null)
                    harmony.Patch(focus, postfix: new HarmonyMethod(typeof(SotorFourberieCompat).GetMethod(nameof(PickpocketFocusPostfix), BindingFlags.Static | BindingFlags.NonPublic)));
                if (tick != null && _agentLootField != null)
                    harmony.Patch(tick, prefix: new HarmonyMethod(typeof(SotorFourberieCompat).GetMethod(nameof(PickpocketTickPrefix), BindingFlags.Static | BindingFlags.NonPublic)));
                SotorLog.Info($"Fourberie compat: no pickpocketing in our missions (prompt {(focus != null ? "hidden" : "NOT found")}, target {(tick != null && _agentLootField != null ? "cleared each tick" : "NOT cleared")}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Fourberie compat: the pickpocket bar failed ({ex.GetType().Name}): {ex.Message}.");
            }
        }

        private static void PickpocketFocusPostfix(object __instance, ref TaleWorlds.MountAndBlade.FocusableObjectInformation focusableObjectInformation)
        {
            try
            {
                if (!InOurMission) return;
                focusableObjectInformation.IsActive = false;
                _agentLootField?.SetValue(__instance, null);
            }
            catch
            {

            }
        }

        private static void PickpocketTickPrefix(object __instance)
        {
            try
            {
                if (InOurMission) _agentLootField?.SetValue(__instance, null);
            }
            catch
            {

            }
        }

        private static void Hook(Harmony harmony, Type type, string method, string postfix, string what)
        {
            try
            {
                MethodInfo target = type != null ? AccessTools.Method(type, method) : null;
                if (target == null)
                {
                    SotorLog.Warn($"Fourberie compat: {method} not found (Fourberie changed?) - Fourberie's own number stands.");
                    return;
                }
                harmony.Patch(target, postfix: new HarmonyMethod(typeof(SotorFourberieCompat)
                    .GetMethod(postfix, BindingFlags.Static | BindingFlags.NonPublic)));
                SotorLog.Info($"Fourberie compat: {what}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Fourberie compat: {method} hook failed ({ex.GetType().Name}): {ex.Message}.");
            }
        }

        private static MobileParty CrimeBase => _crimeBasePartyField?.GetValue(null) as MobileParty;

        private static void LadsWagePostfix(ref int __result)
        {
            try
            {
                if (__result <= 0) return;
                var roster = CrimeBase?.MemberRoster;
                if (roster == null) return;
                int skeletonWage = 0;
                for (int i = 0; i < roster.Count; i++)
                {
                    var e = roster.GetElementCopyAtIndex(i);
                    if (SkeletonUpkeep.IsSkeletonChar(e.Character)) skeletonWage += e.Character.TroopWage * e.Number;
                }
                if (skeletonWage > 0) __result = Math.Max(0, __result - skeletonWage);
            }
            catch
            {

            }
        }

        private static void FoodEstimatePostfix(ref float __result)
        {
            try
            {
                if (__result <= 0f) return;
                var roster = CrimeBase?.MemberRoster;
                if (roster == null) return;
                int skeletons = 0;
                for (int i = 0; i < roster.Count; i++)
                {
                    var e = roster.GetElementCopyAtIndex(i);
                    if (SkeletonUpkeep.EatsNothing(e.Character)) skeletons += e.Number;
                }
                if (skeletons <= 0) return;
                int perFood = Campaign.Current?.Models?.MobilePartyFoodConsumptionModel?.NumberOfMenOnMapToEatOneFood ?? 20;
                if (perFood <= 0) perFood = 20;
                __result = Math.Max(0f, __result - (float)skeletons / perFood);
            }
            catch
            {

            }
        }
    }
}
