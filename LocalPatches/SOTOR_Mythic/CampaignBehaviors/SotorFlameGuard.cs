using System;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;

namespace SOTOR.CampaignBehaviors
{

    public sealed class SotorFlameGuard : CampaignBehaviorBase
    {
        private static bool _patched;

        public override void RegisterEvents()
        {
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, _ => { Patch(); Lock(); });
            CampaignEvents.HourlyTickEvent.AddNonSerializedListener(this, Lock);
            CampaignEvents.HeroPrisonerTaken.AddNonSerializedListener(this, (party, hero) => { if (IsHer(hero)) Lock(); });
        }

        public override void SyncData(IDataStore dataStore)
        {
        }

        private static bool IsHer(Hero hero) => hero != null && hero.StringId == SotorServantFlame.Id;

        private static bool Shielded(Hero hero) =>
            IsHer(hero) && hero.IsAlive && SotorServantFlame.Protected && !SotorServantFlame.Freed;

        private static void Lock()
        {
            try
            {
                Hero h = SotorServantFlame.Find();
                if (h?.CharacterObject == null) return;
                bool lockIt = Shielded(h) && h.IsPrisoner && h.PartyBelongedToAsPrisoner == PartyBase.MainParty;
                if (h.CharacterObject.IsNotTransferableInPartyScreen != lockIt)
                {
                    h.CharacterObject.SetTransferableInPartyScreen(!lockIt);
                    SotorLog.Info($"Flame guard: {h.Name} {(lockIt ? "locked in your prisoners on the party screen" : "movable on the party screen again")}.");
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Flame guard: the party-screen lock failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void Patch()
        {
            if (_patched) return;
            _patched = true;
            var harmony = SubModule.HarmonyInstance;
            if (harmony == null) return;
            Hook(harmony, AccessTools.TypeByName("Helpers.MobilePartyHelper"), "GetPlayerPrisonersPlayerCanSell", null, nameof(NotForSalePostfix));
            Hook(harmony, AccessTools.TypeByName("TaleWorlds.CampaignSystem.CampaignBehaviors.RansomOfferCampaignBehavior"), "ConsiderRansomPrisoner",
                nameof(NoRansomPrefix), null);
        }

        private static void Hook(Harmony harmony, Type type, string method, string prefix, string postfix)
        {
            try
            {
                MethodInfo original = type == null ? null : AccessTools.Method(type, method);
                if (original == null)
                {
                    SotorLog.Warn($"Flame guard: {type?.Name ?? "?"}.{method} not found - that guard is off.");
                    return;
                }
                harmony.Patch(original,
                    prefix: prefix == null ? null : new HarmonyMethod(typeof(SotorFlameGuard), prefix),
                    postfix: postfix == null ? null : new HarmonyMethod(typeof(SotorFlameGuard), postfix));
                SotorLog.Info($"Flame guard: hooked {type.Name}.{method}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Flame guard: could not hook {type?.Name ?? "?"}.{method} ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void NotForSalePostfix(TroopRoster __result)
        {
            try
            {
                if (__result == null) return;
                Hero h = SotorServantFlame.Find();
                if (!Shielded(h) || h.CharacterObject == null) return;
                int n = __result.GetTroopRoster().FindIndex(e => e.Character == h.CharacterObject);
                if (n < 0) return;
                __result.AddToCounts(h.CharacterObject, -1);
                SotorLog.Info($"Flame guard: {h.Name} kept out of the prisoners to sell.");
            }
            catch
            {

            }
        }

        private static bool NoRansomPrefix(Hero hero)
        {
            try
            {
                return !Shielded(hero);
            }
            catch
            {
                return true;
            }
        }
    }
}
