using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.GameComponents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Core;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorBloodKnightUpgrade
    {
        public const string CategoryId = "sotor_dragon_blood";

        public const float DeathChanceFactor = 0.5f;

        public static void RegisterCategory(Game game)
        {
            try
            {
                var om = game?.ObjectManager;
                if (om == null || om.GetObject<ItemCategory>(CategoryId) != null) return;
                ItemCategory category = om.RegisterPresumedObject(new ItemCategory(CategoryId));
                category.InitializeObject(isTradeGood: false);
                SotorLog.Info($"Blood Knight upgrade: item category {CategoryId} registered ({game.GameType?.GetType().Name}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Knight upgrade: the item category could not be registered ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private const string MethodName = "GetSurvivalChance";
        private static readonly HashSet<MethodInfo> _hooked = new HashSet<MethodInfo>();

        public static void EnsureSurvival()
        {
            try
            {
                var harmony = SubModule.HarmonyInstance;
                if (harmony == null) return;
                const BindingFlags Own = BindingFlags.Static | BindingFlags.NonPublic;
                var prefix = new HarmonyMethod(typeof(SotorBloodKnightUpgrade).GetMethod(nameof(SurvivalPrefix), Own));
                var finalizer = new HarmonyMethod(typeof(SotorBloodKnightUpgrade).GetMethod(nameof(SurvivalFinalizer), Own));

                MethodInfo native = AccessTools.Method(typeof(DefaultPartyHealingModel), MethodName);
                Hook(harmony, native, prefix, finalizer, "native");

                var installed = Campaign.Current?.Models?.PartyHealingModel;
                if (installed == null || native == null) return;
                Type[] paramTypes = native.GetParameters().Select(p => p.ParameterType).ToArray();
                MethodInfo target = installed.GetType().GetMethod(MethodName,
                    BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, paramTypes, null);
                if (target != null && target != native && !target.IsAbstract) Hook(harmony, target, prefix, finalizer, installed.GetType().FullName);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Knight survival: hook failed ({ex.GetType().Name}): {ex.Message}. They die as often as any troop.");
            }
        }

        private static void Hook(Harmony harmony, MethodInfo target, HarmonyMethod prefix, HarmonyMethod finalizer, string what)
        {
            if (target == null)
            {
                SotorLog.Warn($"Blood Knight survival: {what} {MethodName} not found - not applied there.");
                return;
            }
            lock (_hooked)
            {
                if (!_hooked.Add(target)) return;
            }
            harmony.Patch(target, prefix: prefix, finalizer: finalizer);
            SotorLog.Info($"Blood Knight survival: hooked {target.DeclaringType?.FullName}.{MethodName} ({what}).");
        }

        [ThreadStatic] private static int _depth;

        private static void SurvivalPrefix() => _depth++;

        private static Exception SurvivalFinalizer(Exception __exception, object[] __args, ref float __result)
        {
            _depth = Math.Max(0, _depth - 1);
            if (__exception != null || _depth > 0) return __exception;
            try
            {
                if (__result >= 1f || __args == null || __args.Length < 2) return null;
                if (!(__args[1] is CharacterObject troop) || troop.IsHero) return null;
                if (SotorMythicGifts.VampireTroopRank(troop) < 3) return null;
                __result = 1f - (1f - __result) * DeathChanceFactor;
            }
            catch
            {

            }
            return null;
        }

        private static float SignatureCheck(DefaultPartyHealingModel m, PartyBase p, CharacterObject c)
            => m.GetSurvivalChance(p, c, DamageTypes.Cut, false, null);
    }
}
