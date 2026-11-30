using System;
using System.Collections.Generic;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Encyclopedia;
using TaleWorlds.CampaignSystem.Encyclopedia.Pages;
using TaleWorlds.ObjectSystem;

namespace SOTOR.AbilitySystem
{

    [HarmonyPatch(typeof(DefaultEncyclopediaUnitPage), "GetCultureFilterItems")]
    public static class SotorUnitPageCulturePatch
    {
        private const string NecromancerTroopId = "sotor_rogue_necromancer";

        public static void Postfix(ref List<EncyclopediaFilterItem> __result)
        {
            try
            {
                var culture = MBObjectManager.Instance?.GetObject<CultureObject>(SkeletonVoice.SkeletonCultureId);
                if (culture?.Name == null || __result == null) return;
                string name = culture.Name.ToString();
                __result.RemoveAll(item => item?.Name != null && item.Name.ToString() == name);
                var entry = new EncyclopediaFilterItem(culture.Name,
                    o => o is CharacterObject c && (c.Culture == culture || c.StringId == NecromancerTroopId));
                int at = __result.FindIndex(item => item?.Name != null && string.Compare(item.Name.ToString(), name, StringComparison.CurrentCulture) > 0);
                if (at < 0) __result.Add(entry);
                else __result.Insert(at, entry);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Encyclopedia skeleton filter failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
