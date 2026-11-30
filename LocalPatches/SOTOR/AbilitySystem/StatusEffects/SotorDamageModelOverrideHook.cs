using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using SandBox.GameComponents;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem.StatusEffects
{

    public static class SotorDamageModelOverrideHook
    {
        private const string MethodName = nameof(SandboxAgentApplyDamageModel.ApplyGeneralDamageModifiers);

        private static readonly HashSet<Type> _checked = new HashSet<Type>();

        public static void EnsureForCurrentModel()
        {
            try
            {
                var model = MissionGameModels.Current?.AgentApplyDamageModel;
                if (model == null) return;
                var type = model.GetType();
                lock (_checked)
                {
                    if (!_checked.Add(type)) return;
                }
                string result = HookIfOverridden(SubModule.HarmonyInstance, type);
                if (result != null) SotorLog.Info("Damage model hook: " + result);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Damage model hook failed ({ex.GetType().Name}): {ex.Message}. "
                              + "If another mod replaced the damage model, SOTOR's wards and resistances are off.");
            }
        }

        public static string HookIfOverridden(Harmony harmony, Type modelType)
        {
            if (harmony == null) return "no Harmony instance - not applied.";
            if (modelType == null) return null;

            MethodInfo baseMethod = AccessTools.Method(typeof(SandboxAgentApplyDamageModel), MethodName);
            if (baseMethod == null) return $"base {MethodName} not found - not applied.";
            Type[] paramTypes = baseMethod.GetParameters().Select(p => p.ParameterType).ToArray();

            MethodInfo target = modelType.GetMethod(MethodName,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, paramTypes, null);
            if (target == null) return $"{modelType.FullName} has no {MethodName} - not applied.";
            if (target.DeclaringType == typeof(SandboxAgentApplyDamageModel)) return null;
            if (target.IsAbstract) return $"{target.DeclaringType?.FullName}.{MethodName} is abstract - not applied.";

            var info = Harmony.GetPatchInfo(target);
            if (info != null && info.Postfixes.Any(p => p.owner == harmony.Id))
            {
                return $"{target.DeclaringType?.FullName}.{MethodName} already hooked.";
            }

            const BindingFlags S = BindingFlags.Static | BindingFlags.Public;
            harmony.Patch(target,
                prefix: new HarmonyMethod(typeof(StatusEffectDamagePatch).GetMethod(nameof(StatusEffectDamagePatch.Prefix), S)),
                postfix: new HarmonyMethod(typeof(StatusEffectDamagePatch).GetMethod(nameof(StatusEffectDamagePatch.Postfix), S)),
                finalizer: new HarmonyMethod(typeof(StatusEffectDamagePatch).GetMethod(nameof(StatusEffectDamagePatch.Finalizer), S)));
            return $"installed model {modelType.FullName} overrides {MethodName} in {target.DeclaringType?.FullName} "
                   + "(another mod replaced the damage model) - SOTOR's wards, resistances and damage boosts hooked there too.";
        }
    }
}
