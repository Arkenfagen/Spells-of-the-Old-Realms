using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.GameComponents;
using TaleWorlds.CampaignSystem.Party;

namespace SOTOR.AbilitySystem
{

    public static class SotorSkeletonFreeUpgrades
    {
        private const string MethodName = "GetGoldCostForUpgrade";
        private static readonly HashSet<MethodInfo> _hooked = new HashSet<MethodInfo>();

        public static void Ensure()
        {
            try
            {
                var harmony = SubModule.HarmonyInstance;
                if (harmony == null) return;
                var postfix = new HarmonyMethod(typeof(SotorSkeletonFreeUpgrades)
                    .GetMethod(nameof(Postfix), BindingFlags.Static | BindingFlags.NonPublic));

                MethodInfo native = AccessTools.Method(typeof(DefaultPartyTroopUpgradeModel), MethodName);
                Hook(harmony, native, postfix, "native");

                var installed = Campaign.Current?.Models?.PartyTroopUpgradeModel;
                if (installed == null || native == null) return;
                Type[] paramTypes = native.GetParameters().Select(p => p.ParameterType).ToArray();
                MethodInfo target = installed.GetType().GetMethod(MethodName,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, paramTypes, null);
                if (target != null && target != native && !target.IsAbstract)
                {
                    Hook(harmony, target, postfix, installed.GetType().FullName);
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Skeleton free upgrades: hook failed ({ex.GetType().Name}): {ex.Message}. Skeleton upgrades cost gold.");
            }
        }

        private static void Hook(Harmony harmony, MethodInfo target, HarmonyMethod postfix, string what)
        {
            if (target == null)
            {
                SotorLog.Warn($"Skeleton free upgrades: {what} {MethodName} not found - not applied there.");
                return;
            }
            lock (_hooked)
            {
                if (!_hooked.Add(target)) return;
            }
            harmony.Patch(target, postfix: postfix);
            SotorLog.Info($"Skeleton free upgrades: hooked {target.DeclaringType?.FullName}.{MethodName} ({what}).");
        }

        private static void Postfix(object[] __args, ref ExplainedNumber __result)
        {
            try
            {
                if (__args == null || __args.Length < 2) return;
                if (!SkeletonUpkeep.IsSkeletonChar(__args[1] as CharacterObject)) return;
                var party = __args[0] as PartyBase;
                if (party == null || party == PartyBase.MainParty) return;
                __result = new ExplainedNumber(0f);
            }
            catch
            {

            }
        }

        private static ExplainedNumber SignatureCheck(DefaultPartyTroopUpgradeModel m, PartyBase p, CharacterObject c)
            => m.GetGoldCostForUpgrade(p, c, c);
    }
}
