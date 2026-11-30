using System;
using HarmonyLib;
using SandBox.ViewModelCollection.Nameplate;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Core.ViewModelCollection.ImageIdentifiers;
using TaleWorlds.Core.ViewModelCollection.Information;
using TaleWorlds.Library;
using TaleWorlds.ObjectSystem;

namespace SOTOR.CampaignBehaviors
{

    [HarmonyPatch(typeof(SettlementNameplateVM), nameof(SettlementNameplateVM.RefreshRelationStatus))]
    public static class SotorSanctumNameplateRelationPatch
    {
        private static readonly AccessTools.FieldRef<SettlementNameplateVM, int> Relation =
            AccessTools.FieldRefAccess<SettlementNameplateVM, int>("_bindRelation");

        private static bool _warned;

        private static void Postfix(SettlementNameplateVM __instance)
        {
            try
            {
                if (__instance?.Settlement != null && __instance.Settlement.IsHideout && SotorMythicMenus.IsSanctum(__instance.Settlement))
                    Relation(__instance) = 1;
            }
            catch (Exception ex)
            {
                if (_warned) return;
                _warned = true;
                SotorLog.Warn($"Sanctum nameplate: the relation failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(SettlementNameplateVM), nameof(SettlementNameplateVM.RefreshDynamicProperties))]
    public static class SotorSanctumNameplateColorPatch
    {
        private static readonly AccessTools.FieldRef<SettlementNameplateVM, string> FactionColor =
            AccessTools.FieldRefAccess<SettlementNameplateVM, string>("_bindFactionColor");

        private static readonly AccessTools.FieldRef<SettlementNameplateVM, BannerImageIdentifierVM> BindBanner =
            AccessTools.FieldRefAccess<SettlementNameplateVM, BannerImageIdentifierVM>("_bindBanner");

        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SettlementNameplateVM, BannerImageIdentifierVM> _ours =
            new System.Runtime.CompilerServices.ConditionalWeakTable<SettlementNameplateVM, BannerImageIdentifierVM>();

        private static bool _warned;

        private static void Postfix(SettlementNameplateVM __instance)
        {
            try
            {
                if (__instance?.Settlement == null || !__instance.Settlement.IsHideout || !SotorMythicMenus.IsSanctum(__instance.Settlement)) return;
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
                SotorLog.Warn($"Sanctum nameplate: the colour failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }

#if !BL13

    [HarmonyPatch(typeof(SandBox.View.Map.MapScreen), "GetDecalColorForParty")]
    public static class SotorSanctumRingColorPatch
    {
        private const uint OwnFactionColor = 4284183827u;

        private static bool _warned;

        private static void Postfix(PartyBase targetParty, ref uint __result)
        {
            try
            {
                if (targetParty != null && targetParty.IsSettlement && targetParty.Settlement.IsHideout
                    && SotorMythicMenus.IsSanctum(targetParty.Settlement))
                    __result = OwnFactionColor;
            }
            catch (Exception ex)
            {
                if (_warned) return;
                _warned = true;
                SotorLog.Warn($"Sanctum ring: the colour failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
#endif

    public static class SotorSanctumTooltip
    {
        private const int OwnMode = 2;

        private static bool _installed, _warned;

        public static void Install()
        {
            if (_installed) return;
            try
            {
                if (!InformationManager.RegisteredTypes.TryGetValue(typeof(Settlement), out var registry)
                    || !(registry.OnRefreshData is Action<PropertyBasedTooltipVM, object[]> inner))
                {
                    SotorLog.Warn("Sanctum tooltip: no settlement tooltip of native's shape is registered; the Sanctum keeps native's rows.");
                    return;
                }
                InformationManager.RegisterTooltip<Settlement, PropertyBasedTooltipVM>((vm, args) =>
                {
                    inner(vm, args);
                    Fix(vm, args);
                }, registry.MovieName);
                _installed = true;
                SotorLog.Info("Sanctum tooltip: the settlement tooltip wrapped (the Hidden Sanctum shows as yours).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Sanctum tooltip: install failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void Fix(PropertyBasedTooltipVM vm, object[] args)
        {
            try
            {
                if (vm?.TooltipPropertyList == null || args == null || args.Length == 0) return;
                if (!(args[0] is Settlement s) || !s.IsHideout) return;

                bool sanctum = SotorMythicMenus.IsSanctum(s);
                bool keep = !sanctum && SotorBloodKeep.IsOurs(s);
                if (!sanctum && !keep) return;
                Clan mine = Clan.PlayerClan;
                if (mine == null) return;
                vm.Mode = OwnMode;
                string clanLabel = GameTexts.FindText("str_clan").ToString();
                string factionLabel = GameTexts.FindText("str_faction").ToString();
                string cultureLabel = GameTexts.FindText("str_culture").ToString();
                CultureObject dead = sanctum ? MBObjectManager.Instance?.GetObject<CultureObject>(AbilitySystem.SkeletonUpkeep.SkeletonCultureId) : null;
                IFaction faction = (keep ? (IFaction)SotorElderKingdom.Realm : null) ?? Hero.MainHero?.MapFaction ?? mine;
                foreach (TooltipProperty p in vm.TooltipPropertyList)
                {
                    if (p == null) continue;
                    if (p.DefinitionLabel == clanLabel) p.ValueLabel = mine.Name.ToString();
                    else if (p.DefinitionLabel == factionLabel) p.ValueLabel = faction.Name.ToString();
                    else if (p.DefinitionLabel == cultureLabel && dead != null) p.ValueLabel = dead.Name.ToString();
                }
            }
            catch (Exception ex)
            {
                if (_warned) return;
                _warned = true;
                SotorLog.Warn($"Sanctum tooltip: the rows failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
