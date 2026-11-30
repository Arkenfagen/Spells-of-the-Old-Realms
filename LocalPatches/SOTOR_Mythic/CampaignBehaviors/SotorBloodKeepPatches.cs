using System;
using HarmonyLib;
using SandBox.ViewModelCollection.Nameplate;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.Core.ViewModelCollection.ImageIdentifiers;
using TaleWorlds.Library;

namespace SOTOR.CampaignBehaviors
{

    [HarmonyPatch(typeof(SettlementNameplateVM), nameof(SettlementNameplateVM.RefreshRelationStatus))]
    public static class SotorBloodKeepNameplateRelationPatch
    {
        private static readonly AccessTools.FieldRef<SettlementNameplateVM, int> Relation =
            AccessTools.FieldRefAccess<SettlementNameplateVM, int>("_bindRelation");

        private static bool _warned;

        internal static int RelationFor(TaleWorlds.CampaignSystem.Settlements.Settlement s) =>
            s == null || !s.IsHideout || !SotorBloodKeep.IsBloodKeep(s) ? -1 : SotorBloodKeep.IsOurs(s) ? 1 : 2;

        private static void Postfix(SettlementNameplateVM __instance)
        {
            try
            {
                int r = RelationFor(__instance?.Settlement);
                if (r >= 0) Relation(__instance) = r;
            }
            catch (Exception ex)
            {
                if (_warned) return;
                _warned = true;
                SotorLog.Warn($"Blood Keep nameplate: the relation failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(SettlementNameplateVM), nameof(SettlementNameplateVM.RefreshDynamicProperties))]
    public static class SotorBloodKeepNameplateColorPatch
    {
        private static readonly AccessTools.FieldRef<SettlementNameplateVM, string> FactionColor =
            AccessTools.FieldRefAccess<SettlementNameplateVM, string>("_bindFactionColor");

        private static readonly AccessTools.FieldRef<SettlementNameplateVM, BannerImageIdentifierVM> BindBanner =
            AccessTools.FieldRefAccess<SettlementNameplateVM, BannerImageIdentifierVM>("_bindBanner");

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SettlementNameplateVM, BannerImageIdentifierVM> _ours =
            new System.Runtime.CompilerServices.ConditionalWeakTable<SettlementNameplateVM, BannerImageIdentifierVM>();

        private static bool _warned;

        private static readonly AccessTools.FieldRef<SettlementNameplateVM, int> Relation =
            AccessTools.FieldRefAccess<SettlementNameplateVM, int>("_bindRelation");

        private static void Postfix(SettlementNameplateVM __instance)
        {
            try
            {

                int r = SotorBloodKeepNameplateRelationPatch.RelationFor(__instance?.Settlement);
                if (r >= 0 && Relation(__instance) != r) Relation(__instance) = r;
                if (__instance?.Settlement == null || !__instance.Settlement.IsHideout || !SotorBloodKeep.IsOurs(__instance.Settlement)) return;
                Clan mine = Clan.PlayerClan;
                if (mine == null) return;
                string colour = "#" + Color.UIntToColorString(mine.Color);
                if (FactionColor(__instance) != colour) FactionColor(__instance) = colour;
                if (mine.Banner != null)
                {
                    if (!_ours.TryGetValue(__instance, out BannerImageIdentifierVM banner))
                    {
                        banner = new BannerImageIdentifierVM(mine.Banner, true);
                        _ours.Add(__instance, banner);
                    }
                    if (BindBanner(__instance) != banner) BindBanner(__instance) = banner;
                }
            }
            catch (Exception ex)
            {
                if (_warned) return;
                _warned = true;
                SotorLog.Warn($"Blood Keep nameplate: the colour failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }

#if !BL13
    [HarmonyPatch(typeof(SandBox.View.Map.MapScreen), "GetDecalColorForParty")]
    public static class SotorBloodKeepRingColorPatch
    {
        private const uint OwnFactionColor = 4284183827u;

        private static bool _warned;

        private static void Postfix(PartyBase targetParty, ref uint __result)
        {
            try
            {
                if (targetParty != null && targetParty.IsSettlement && targetParty.Settlement.IsHideout
                    && SotorBloodKeep.IsOurs(targetParty.Settlement))
                    __result = OwnFactionColor;
            }
            catch (Exception ex)
            {
                if (_warned) return;
                _warned = true;
                SotorLog.Warn($"Blood Keep ring: the colour failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
#endif
}
