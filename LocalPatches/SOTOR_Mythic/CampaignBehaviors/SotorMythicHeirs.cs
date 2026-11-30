using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.Core;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorMythicHeirs
    {
        private static bool _hooked;

        public static void Ensure()
        {
            if (_hooked) return;
            _hooked = true;
            try
            {
                var harmony = SubModule.HarmonyInstance;
                MethodInfo target = AccessTools.Method(typeof(Clan), nameof(Clan.GetHeirApparents));
                if (harmony == null || target == null) { SotorLog.Warn("Mythic heirs: no hook (no Harmony or no Clan.GetHeirApparents); an undead may inherit."); return; }
                harmony.Patch(target, postfix: new HarmonyMethod(typeof(SotorMythicHeirs).GetMethod(nameof(HeirsPostfix), BindingFlags.Static | BindingFlags.NonPublic)));
                SotorLog.Info("Mythic heirs: hooked Clan.GetHeirApparents (no undead heir).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic heirs: hook failed ({ex.GetType().Name}): {ex.Message}; an undead may inherit.");
            }
        }

        internal static bool IsUndeadMember(Hero h) =>
            h != null && h != Hero.MainHero && SotorMythicGifts.KindOf(h) != SotorMythicGifts.UndeadKind.None;

        private static void HeirsPostfix(Clan __instance, Dictionary<Hero, int> __result)
        {
            try
            {
                if (__result == null || __result.Count == 0 || __instance == null || __instance != Clan.PlayerClan) return;
                if (!SotorMythicPathBehavior.WalksAPath(Hero.MainHero)) return;
                foreach (Hero h in __result.Keys.Where(IsUndeadMember).ToList())
                {
                    __result.Remove(h);
                    SotorLog.Info($"Mythic heirs: {h.Name} ({SotorMythicGifts.KindOf(h)}) is no heir; the dead go to the Order.");
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Mythic heirs: the heir list could not be filtered ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static void TheDeadLeave(string why)
        {
            Clan clan = Clan.PlayerClan;
            if (clan == null) return;
            List<Hero> leaving = clan.Heroes.Where(h => h.IsAlive && IsUndeadMember(h)).ToList();
            if (leaving.Count == 0) return;
            List<Clan> homes = Clan.All.Where(c => c != null && c != clan && !c.IsEliminated && !c.IsBanditFaction && !c.IsMinorFaction
                                                   && !c.IsRebelClan && c.Kingdom != null && c.Leader != null && c.Leader.IsAlive).ToList();
            foreach (Hero h in leaving)
            {
                try
                {
                    var kind = SotorMythicGifts.KindOf(h);
                    if (homes.Count == 0)
                    {
                        if (h.GovernorOf != null) ChangeGovernorAction.RemoveGovernorOf(h);
                        DisableHeroAction.Apply(h);
                        h.Clan = null;
                        SotorLog.Info($"Mythic heirs: {h.Name} ({kind}) leaves for the Order, off the map (no clan to join; {why}).");
                        continue;
                    }
                    Clan home = homes[MBRandom.RandomInt(homes.Count)];
                    SotorBloodKissBehavior.MoveToClan(h, h.Clan, home, false);
                    if (h.HeroState == Hero.CharacterStates.Disabled && !h.IsPrisoner) MakeHeroFugitiveAction.Apply(h);
                    SotorLog.Info($"Mythic heirs: {h.Name} ({kind}) leaves your clan for {home.Name} ({home.StringId}, {home.Kingdom?.Name}); "
                                  + $"now of {h.Clan?.Name}, {h.HeroState} ({why}).");
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Mythic heirs: {h?.Name} could not leave ({ex.GetType().Name}): {ex.Message}");
                }
            }
        }
    }
}
