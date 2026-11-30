using System;
using System.Collections.Generic;
using System.Linq;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.GameMenus;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.CampaignSystem.Settlements.Locations;
using TaleWorlds.Core;
using TaleWorlds.Localization;
using SOTOR.AbilitySystem.Missions;

namespace SOTOR.CampaignBehaviors
{

    public class SotorKeepInfiltrationBehavior : CampaignBehaviorBase
    {

        internal static bool Launching;

        public override void RegisterEvents()
        {
            CampaignEvents.OnAfterSessionLaunchedEvent.AddNonSerializedListener(this, OnAfterSessionLaunched);
            CampaignEvents.LocationCharactersAreReadyToSpawnEvent.AddNonSerializedListener(this, OnLocationCharactersReady);
            CampaignEvents.HourlyTickEvent.AddNonSerializedListener(this, SotorRoyalCourtship.MarkHit);

            CampaignEvents.HourlyTickEvent.AddNonSerializedListener(this, SotorRoyalCourtship.CheckWeddingStage);

            CampaignEvents.HourlyTickEvent.AddNonSerializedListener(this, SotorRoyalCourtship.ClearCrownVoteHourly);

            CampaignEvents.HeroKilledEvent.AddNonSerializedListener(this, (victim, killer, detail, notify) => SotorRoyalCourtship.OnHeroKilled(victim));
        }

        public override void SyncData(IDataStore dataStore)
        {
        }

        private void OnAfterSessionLaunched(CampaignGameStarter starter)
        {
            SotorRoyalCourtship.MarkHit();
            SotorRoyalCourtship.LogMarriageTerms("on load");

            starter.AddPlayerLine("sotor_rc_final_terms", "hero_main_options", "hero_courtship_final_barter",
                "{=jd4qUGEA}I wish to discuss the final terms of my marriage with {COURTSHIP_PARTNER}.", SotorRoyalCourtship.TermsOnCondition, null, 100);
            foreach (string menu in new[] { "sotor_graveyard", "town" })
            {
                bool graveyard = menu == "sotor_graveyard";

                starter.AddGameMenuOption(menu, "sotor_ki_enter_" + menu, SotorText.Get("sotor_vp2_ki_opt_enter"),
                    args =>
                    {
                        if (graveyard != SotorSettings.EnableSkeletonArmies) return false;
                        if (!SotorKeepInfiltration.CanOpen()) return false;
                        SotorRoyalCourtship.SetNames();
                        args.optionLeaveType = GameMenuOption.LeaveType.Mission;

                        if (!IsNight())
                        {
                            args.IsEnabled = false;
                            args.Tooltip = SotorText.GetObject("sotor_vp2_ki_night");
                        }
                        return true;
                    },
                    args =>
                    {

                        SotorKeepInfiltration.FlameNight = false;
                        try { SotorKeepApproach.Open(); }
                        catch (Exception ex) { SotorLog.Warn($"Keep infiltration: failed to open ({ex.GetType().Name}): {ex.Message}"); }
                    },
                    false, graveyard ? -1 : 4, false);
            }
        }

        internal static bool IsNight()
        {
            int hour = (int)CampaignTime.Now.CurrentHourInDay;
            return hour < 4 || hour >= CampaignTime.SunSet;
        }

        internal static bool KeptOut(Hero h) =>
            h != null && ((!SotorKeepInfiltration.FlameNight && SotorRoyalCourtship.KeptOutOfTheKeep(h))
                          || (h != Hero.MainHero && h.Clan != null && h.Clan == Clan.PlayerClan));

        private void OnLocationCharactersReady(Dictionary<string, int> availableSpawnPoints)
        {
            if (!Launching) return;
            try
            {
                Location center = LocationComplex.Current?.GetLocationWithId("center");
                if (center != null) PrepareStreets(center, SotorKeepInfiltration.NightTarget);
                Location hall = LocationComplex.Current?.GetLocationWithId("lordshall");
                if (hall != null) PrepareHall(hall, SotorKeepInfiltration.NightTarget);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Keep infiltration: the hall's people were not prepared ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal static void PrepareStreets(Location center, Hero target)
        {
            if (center == null) return;
            int removed = 0;
            foreach (LocationCharacter lc in center.GetCharacterList().ToList())
            {
                Hero h = lc?.Character?.HeroObject;
                if (h == null || h == target || !KeptOut(h)) continue;
                center.RemoveCharacter(h);
                removed++;
            }
            if (removed > 0) SotorLog.Info($"Keep infiltration: the streets readied ({removed} kept out).");
            PrepareHall(LocationComplex.Current?.GetLocationWithId("lordshall"), target);
        }

        internal static void PrepareHall(Location hall, Hero target)
        {
            if (hall == null) return;
            int removed = 0;
            foreach (LocationCharacter lc in hall.GetCharacterList().ToList())
            {
                Hero h = lc?.Character?.HeroObject;
                if (h == null || h == target || !KeptOut(h)) continue;
                hall.RemoveCharacter(h);
                removed++;
            }
            bool moved = false;
            if (target != null && !hall.ContainsCharacter(target))
            {
                LocationComplex complex = LocationComplex.Current;
                Location from = complex?.GetLocationOfCharacter(target);
                LocationCharacter lc = complex?.GetLocationCharacterOfHero(target);
                if (from != null && lc != null && from != hall)
                {
                    complex.ChangeLocation(lc, from, hall);
                    moved = true;
                }
            }
            if (removed > 0 || moved)
                SotorLog.Info($"Keep infiltration: the hall readied ({removed} kept out{(moved ? $", {target?.Name} brought in" : "")}).");
        }
    }
}
