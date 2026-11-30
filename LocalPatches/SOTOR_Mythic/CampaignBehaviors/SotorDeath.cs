using System;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;

namespace SOTOR.CampaignBehaviors
{

    internal static class SotorDeath
    {

        internal static bool Murder(Hero victim, Hero killer, bool notify, string where)
        {
            if (victim == null) return false;
            if (!victim.IsAlive) return true;
            try { KillCharacterAction.ApplyByMurder(victim, killer, notify); }
            catch (Exception ex) { SotorLog.Warn($"{where}: {victim.Name}'s murder failed ({ex.GetType().Name}): {ex.Message}"); }
            if (!victim.IsAlive) return true;
            var party = victim.PartyBelongedTo;
            bool inBattle = party?.MapEvent != null || party?.SiegeEvent != null;
            if (inBattle && victim.DeathMark != KillCharacterAction.KillCharacterActionDetail.None)
            {
                SotorLog.Info($"{where}: {victim.Name}'s party is in a {(party.MapEvent != null ? "battle" : "siege")}; 1.5 marks him "
                              + $"({victim.DeathMark}) and he dies when it ends.");
                return false;
            }
            try
            {
                if (victim.DeathMark == KillCharacterAction.KillCharacterActionDetail.None)
                    victim.AddDeathMark(killer, KillCharacterAction.KillCharacterActionDetail.Murdered);
#if BL13 || BL14
                KillCharacterAction.ApplyByMurder(victim, killer, notify);
#else
                KillCharacterAction.ApplyByDeathMarkForced(victim, notify);
#endif
                SotorLog.Info($"{where}: {victim.Name}'s death was refused (a CanHeroDie listener, another mod's?); forced: "
                              + $"{(victim.IsAlive ? "STILL ALIVE" : "dead")}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"{where}: {victim.Name}'s forced death failed ({ex.GetType().Name}): {ex.Message}");
            }
            return !victim.IsAlive;
        }
    }
}
