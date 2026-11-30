using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.MapEvents;

namespace SOTOR.AbilitySystem
{

    public static class SotorFreedUndeadPatch
    {
        private const string MethodName = "LootDefeatedPartyPrisoners";
        private static bool _tried;

        public static void Ensure()
        {
            if (_tried) return;
            _tried = true;
            try
            {
                var harmony = SubModule.HarmonyInstance;
                if (harmony == null) return;
                MethodInfo target = AccessTools.Method(typeof(MapEvent), MethodName);
                if (target == null)
                {
                    SotorLog.Warn($"Freed undead: MapEvent.{MethodName} not found - freed skeleton prisoners can still join any winner.");
                    return;
                }
                harmony.Patch(target,
                    prefix: new HarmonyMethod(typeof(SotorFreedUndeadPatch).GetMethod(nameof(Prefix), BindingFlags.Static | BindingFlags.NonPublic)),
                    postfix: new HarmonyMethod(typeof(SotorFreedUndeadPatch).GetMethod(nameof(Postfix), BindingFlags.Static | BindingFlags.NonPublic)));
                SotorLog.Info("Freed undead: freed skeleton prisoners stay prisoners unless the winner has a necromancer.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Freed undead: hook failed ({ex.GetType().Name}): {ex.Message}.");
            }
        }

        private static void Prefix(object[] __args, out Dictionary<MapEventParty, Dictionary<CharacterObject, int>> __state)
        {
            __state = null;
            try
            {
                if (__args == null || __args.Length < 1 || !(__args[0] is IEnumerable<MapEventParty> winners)) return;
                foreach (var mep in winners)
                {
                    var party = mep?.Party;
                    if (party == null || SkeletonUpkeep.PartyHasNecromancer(party)) continue;
                    var members = mep.RosterToReceiveLootMembers;
                    if (members == null) continue;
                    var before = new Dictionary<CharacterObject, int>();
                    for (int i = 0; i < members.Count; i++)
                    {
                        var e = members.GetElementCopyAtIndex(i);
                        if (e.Character == null || e.Character.IsHero || e.Number <= 0 || !SkeletonUpkeep.IsNecromancerOnly(e.Character)) continue;
                        before[e.Character] = e.Number;
                    }
                    if (__state == null) __state = new Dictionary<MapEventParty, Dictionary<CharacterObject, int>>();
                    __state[mep] = before;
                }
            }
            catch
            {
                __state = null;
            }
        }

        private static void Postfix(object[] __args, Dictionary<MapEventParty, Dictionary<CharacterObject, int>> __state)
        {
            try
            {
                if (__state == null || __args == null || __args.Length < 1 || !(__args[0] is IEnumerable<MapEventParty> winners)) return;
                foreach (var mep in winners)
                {
                    var party = mep?.Party;
                    if (party == null || !__state.TryGetValue(mep, out var before)) continue;
                    var members = mep.RosterToReceiveLootMembers;
                    var prisoners = mep.RosterToReceiveLootPrisoners;
                    if (members == null || prisoners == null) continue;

                    int moved = 0;
                    for (int i = members.Count - 1; i >= 0; i--)
                    {
                        var e = members.GetElementCopyAtIndex(i);
                        if (e.Character == null || e.Character.IsHero || e.Number <= 0) continue;

                        if (!SkeletonUpkeep.IsNecromancerOnly(e.Character)) continue;
                        before.TryGetValue(e.Character, out int had);
                        int freed = e.Number - had;
                        if (freed <= 0) continue;

                        members.AddToCounts(e.Character, -freed);
                        prisoners.AddToCounts(e.Character, freed);
                        moved += freed;
                    }
                    if (moved > 0)
                    {
                        SotorLog.Info($"Freed undead: {moved} freed skeleton(s) stay prisoners of {party.Name} (no necromancer).");
                    }
                }
            }
            catch (Exception ex)
            {

                SotorLog.Warn($"Freed undead: postfix failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
