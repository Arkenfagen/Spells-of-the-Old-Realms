using System;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.Engine;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem
{

    public static class SotorDismembermentPlusCompat
    {
        private const string ValidatorTypeName = "DismembermentPlus.Validators.DismembermentValidator";

        private static bool _tried;
        private static bool _active;
        private static PropertyInfo _victimProperty;

        public static bool ApplyIfPresent()
        {
            if (_tried) return _active;
            _tried = true;

            try
            {
                Type validator = AccessTools.TypeByName(ValidatorTypeName);
                if (validator == null)
                {
                    SotorLog.Info("Dismemberment Plus compat: Dismemberment Plus not loaded - nothing to do.");
                    return false;
                }

                var harmony = SubModule.HarmonyInstance;
                if (harmony == null)
                {
                    SotorLog.Warn("Dismemberment Plus compat: no Harmony instance - not applied; skeletons keep DP's human limbs.");
                    return false;
                }

                MethodInfo target = AccessTools.Method(validator, "IsValidDismemberment");
                ParameterInfo[] parameters = target?.GetParameters();
                _victimProperty = parameters != null && parameters.Length == 1
                    ? AccessTools.Property(parameters[0].ParameterType, "Victim")
                    : null;
                if (target == null || _victimProperty == null)
                {
                    SotorLog.Warn("Dismemberment Plus compat: IsValidDismemberment / Victim not found (DP changed?) - "
                                  + "skeletons keep DP's human limbs.");
                    return false;
                }

                harmony.Patch(target, postfix: new HarmonyMethod(typeof(SotorDismembermentPlusCompat)
                    .GetMethod(nameof(IsValidDismembermentPostfix), BindingFlags.Static | BindingFlags.NonPublic)));
                _active = true;
                SotorLog.Info("Dismemberment Plus compat: cut skeletons break into bones instead of human limbs.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Dismemberment Plus compat failed ({ex.GetType().Name}): {ex.Message}. Skeletons keep DP's human limbs.");
            }
            return _active;
        }

        private static void IsValidDismembermentPostfix(object[] __args, ref bool __result)
        {
            if (!__result) return;
            try
            {
                if (__args == null || __args.Length < 1 || __args[0] == null) return;
                var victim = _victimProperty.GetValue(__args[0]) as Agent;

                if (!SkeletonVoice.IsSkeleton(victim) && !SotorMythicHooks.IsUndeadLordAgent(victim)
                    && !SotorMythicHooks.HasSkeletonRace(victim)) return;
                __result = false;
                SotorSpellGoreMissionLogic.QueueMeleeShatter(victim);
            }
            catch
            {

            }
        }
    }
}
