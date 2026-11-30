using System;
using System.Reflection;
using HarmonyLib;
using SOTOR.AbilitySystem;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.Library;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorUnclaimedDead
    {
        public const int RisePercent = 25;
        public const int MaxPerBattle = 100;
        private const double OfferLifeHours = 2.0;

        private static CharacterObject _troop;
        private static int _offered;
        private static CampaignVec2 _where;
        private static double _notedAt;
        private static bool _tried;
        private static FieldInfo _modeField;

        public static void NoteOffered(CharacterObject troop, int count, CampaignVec2 where)
        {
            if (troop == null || count <= 0) return;
            if (_troop == troop && _offered > 0 && CampaignTime.Now.ToHours - _notedAt <= OfferLifeHours)
            {
                _offered += count;
            }
            else
            {
                _troop = troop;
                _offered = count;
            }
            _where = where;
            _notedAt = CampaignTime.Now.ToHours;
        }

        public static void Ensure()
        {
            if (_tried) return;
            _tried = true;
            try
            {
                var harmony = SubModule.HarmonyInstance;
                if (harmony == null) return;
                MethodInfo target = AccessTools.Method(typeof(PartyScreenLogic), "OnPartyScreenClosed");
                _modeField = AccessTools.Field(typeof(PartyScreenLogic), "_partyScreenMode");
                if (target == null || _modeField == null)
                {
                    SotorLog.Warn("Unclaimed dead: PartyScreenLogic.OnPartyScreenClosed or its mode not found - the dead you leave stay dead.");
                    return;
                }
                harmony.Patch(target, postfix: new HarmonyMethod(typeof(SotorUnclaimedDead).GetMethod(nameof(Postfix),
                    BindingFlags.Static | BindingFlags.NonPublic)));
                SotorLog.Info($"Unclaimed dead: {RisePercent}% of the raised dead you leave on the field rise on their own.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Unclaimed dead: hook failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void Postfix(PartyScreenLogic __instance)
        {
            try
            {
                if (_troop == null || _offered <= 0) return;
                if (CampaignTime.Now.ToHours - _notedAt > OfferLifeHours)
                {
                    Clear();
                    return;
                }
                if (_modeField.GetValue(__instance)?.ToString() != "Loot") return;
                TroopRoster left = __instance.MemberRosters != null && __instance.MemberRosters.Length > 0 ? __instance.MemberRosters[0] : null;
                int leftCount = 0;
                if (left != null)
                {
                    int idx = left.FindIndexOfTroop(_troop);
                    if (idx >= 0) leftCount = left.GetElementNumber(idx);
                }
                int offered = _offered;
                CharacterObject troop = _troop;
                CampaignVec2 where = _where;
                Clear();

                int declined = Math.Min(offered, leftCount);
                if (declined <= 0) return;
                int rise = Math.Min(MaxPerBattle, declined * RisePercent / 100);
                SotorLog.Info($"Unclaimed dead: you took {offered - declined} of {offered} raised; {declined} left on the field, "
                              + $"{rise} rise on their own.");
                if (rise <= 0) return;
                if (!SotorSettings.EnableSkeletonArmies || !SotorSettings.EnableRestlessDead) return;
                if (MobileParty.MainParty != null && MobileParty.MainParty.IsCurrentlyAtSea) return;
                var behaviour = SotorRestlessDeadBehavior.Current;
                if (behaviour == null) return;
                var dead = TroopRoster.CreateDummyTroopRoster();
                dead.AddToCounts(troop, rise);
                behaviour.LeaveTheDead(where, dead, "the field you left", "left behind on");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Unclaimed dead: failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void Clear()
        {
            _troop = null;
            _offered = 0;
        }
    }
}
