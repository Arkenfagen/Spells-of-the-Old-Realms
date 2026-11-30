using System;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.CampaignBehaviors;

namespace SOTOR.CampaignBehaviors
{

    public sealed class SotorRowanGuard : CampaignBehaviorBase
    {

        public const string KRowanMortal = "bp_rowan_mortal";

        private static bool _patched;

        public override void RegisterEvents()
        {
            CampaignEvents.CanHeroDieEvent.AddNonSerializedListener(this, CanHeroDie);
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, _ => { Patch(); Lock(); });
            CampaignEvents.DailyTickEvent.AddNonSerializedListener(this, Lock);
        }

        public override void SyncData(IDataStore dataStore)
        {
        }

        private static bool IsRowan(Hero hero)
        {
            if (hero == null) return false;
            string id = SotorHunterHideout.RowanHeroId;
            return !string.IsNullOrEmpty(id) && hero.StringId == id;
        }

        internal static bool Shielded(Hero hero, KillCharacterAction.KillCharacterActionDetail? detail)
        {
            try
            {

                if (SotorServantCompanion.Shielded(hero)) return true;
                if (!IsRowan(hero) || !SotorBloodPath.OnPath || SotorBloodPath.Flag(KRowanMortal)) return false;
                int fate = SotorHunterHideout.RowanFate;
                if (fate == SotorBloodPath.RowanJoined) return true;
                if (fate != 0) return false;

                return detail != KillCharacterAction.KillCharacterActionDetail.Executed
                       && detail != KillCharacterAction.KillCharacterActionDetail.ExecutionAfterMapEvent;
            }
            catch
            {
                return false;
            }
        }

        private void CanHeroDie(Hero hero, KillCharacterAction.KillCharacterActionDetail detail, ref bool result)
        {
            if (result && Shielded(hero, detail)) result = false;
        }

        private static void Lock()
        {
            try
            {
                Hero h = SotorHunterHideout.RowanAnyState;
                if (h?.CharacterObject == null) return;
                bool shield = h.IsAlive && SotorHunterHideout.RowanFate == SotorBloodPath.RowanJoined && Shielded(h, null);
                if (h.CharacterObject.IsNotTransferableInPartyScreen != shield) h.CharacterObject.SetTransferableInPartyScreen(!shield);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Rowan guard: the party-screen lock failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static void OnJoined() => Lock();

        private static void Patch()
        {
            if (_patched) return;
            _patched = true;
            var harmony = SubModule.HarmonyInstance;
            if (harmony == null) return;
            Hook(harmony, typeof(KillCharacterAction), "ApplyInternal", nameof(ApplyInternalPrefix), null);
            Hook(harmony, typeof(CompanionRolesCampaignBehavior), "companion_fire_condition", null, nameof(NotForRowanPostfix));
            Hook(harmony, typeof(CompanionRolesCampaignBehavior), "turn_companion_to_lord_on_condition", null, nameof(NotForRowanPostfix));
        }

        private static void Hook(Harmony harmony, Type type, string method, string prefix, string postfix)
        {
            try
            {
                MethodInfo original = AccessTools.Method(type, method);
                if (original == null)
                {
                    SotorLog.Warn($"Rowan guard: {type.Name}.{method} not found - that guard is off.");
                    return;
                }
                harmony.Patch(original,
                    prefix: prefix == null ? null : new HarmonyMethod(typeof(SotorRowanGuard), prefix),
                    postfix: postfix == null ? null : new HarmonyMethod(typeof(SotorRowanGuard), postfix));
                SotorLog.Info($"Rowan guard: hooked {type.Name}.{method}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Rowan guard: could not hook {type.Name}.{method} ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static bool ApplyInternalPrefix(Hero victim, KillCharacterAction.KillCharacterActionDetail actionDetail)
        {
            try
            {
                if (!Shielded(victim, actionDetail)) return true;
                SotorLog.Info($"Rowan guard: {victim.Name} kept alive and in your company ({actionDetail}).");
                return false;
            }
            catch
            {
                return true;
            }
        }

        private static void NotForRowanPostfix(ref bool __result)
        {
            try
            {
                if (__result && Shielded(Hero.OneToOneConversationHero, null)) __result = false;
            }
            catch
            {

            }
        }
    }
}
