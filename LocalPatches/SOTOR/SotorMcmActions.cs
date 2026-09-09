using System;
using TaleWorlds.CampaignSystem;
using TaleWorlds.Library;

namespace SOTOR
{

    internal static class SotorMcmActions
    {

        private static string DialogTitle => SotorText.Rendered("sotor_mcm_dialog_title", "Rival Wizards");

        public static void ShowWorldReport()
        {
            try
            {

                var ui = SotorMcmPending.Instance;
                string report = ui != null
                    ? AbilitySystem.Rivals.SotorWorldPreview.Predict(
                        ui.EnableRivalCasters, ui.RivalCasterLordShare, ui.RivalCasterWandererShare,
                        ui.RivalMemberOnlyLoreClanChance, ui.RivalMinClanTierForCaster,
                        ui.RivalIncludeRulers, ui.RivalIncludeMinorFactions, ui.RivalWorldSeed,
                        ui.RivalLoreSource?.SelectedIndex == 1)
                    : AbilitySystem.Rivals.SotorWorldPreview.Predict(
                        SotorSettings.EnableRivalCasters, SotorSettings.RivalCasterLordShare,
                        SotorSettings.RivalCasterWandererShare, SotorSettings.RivalMemberOnlyLoreClanChance,
                        SotorSettings.RivalMinClanTierForCaster, SotorSettings.RivalIncludeRulers,
                        SotorSettings.RivalIncludeMinorFactions, SotorSettings.RivalWorldSeed,
                        SotorSettings.RivalLoreByCulture);

                SotorLog.Info($"MCM: world preview requested (live={ui != null}).\n" + report);

                ShowDialog(report, SotorText.Rendered("sotor_mcm_preview_title", "World Preview"));
            }
            catch (Exception ex)
            {
                SotorLog.Error($"MCM: World report failed: {ex.GetType().Name}: {ex.Message}");
                ShowDialog(SotorText.Rendered("sotor_mcm_report_failed",
                    "Could not read the campaign. See the SOTOR log for details."));
            }
        }

        public static void ResetRivalOptions()
        {
            try
            {
                var target = SotorMcmPending.Instance;
                if (target == null)
                {
                    ShowDialog(SotorText.Rendered("sotor_mcm_defaults_failed",
                        "Could not restore the defaults. See the SOTOR log for details."));
                    return;
                }

                target.ResetRivalToDefaults();
                ShowDialog(SotorText.Rendered("sotor_mcm_defaults_done"));
            }
            catch (Exception ex)
            {
                SotorLog.Error($"MCM: Defaults failed: {ex.GetType().Name}: {ex.Message}");
                ShowDialog(SotorText.Rendered("sotor_mcm_defaults_failed",
                    "Could not restore the defaults. See the SOTOR log for details."));
            }
        }

        public static void CleanMagicItems()
        {
            try
            {

                var behavior = Campaign.Current != null ? CampaignBehaviors.SotorEnchantingBehavior.Instance : null;
                if (behavior == null)
                {
                    ShowDialog(SotorText.Rendered("sotor_mcm_no_campaign",
                        "No campaign is loaded. Start or load a game first."), CleanTitle);
                    return;
                }

                var preview = behavior.SweepUnownedClones(dryRun: true);
                if (preview.Removed <= 0)
                {
                    var none = SotorText.GetObject("sotor_mcm_clean_none");
                    none.SetTextVariable("LIVE", preview.Live);
                    none.SetTextVariable("KEPT", preview.KeptCrafted);
                    ShowDialog(none.ToString(), CleanTitle);
                    return;
                }

                var ask = SotorText.GetObject("sotor_mcm_clean_confirm");
                ask.SetTextVariable("COUNT", preview.Removed);
                ask.SetTextVariable("KEPT", preview.KeptCrafted);
                ask.SetTextVariable("LIVE", preview.Live);

                InformationManager.ShowInquiry(new InquiryData(
                    CleanTitle, ask.ToString(),
                    isAffirmativeOptionShown: true, isNegativeOptionShown: true,
                    affirmativeText: SotorText.Rendered("sotor_mcm_clean_yes"),
                    negativeText: SotorText.Rendered("sotor_mcm_clean_no"),
                    affirmativeAction: () => ApplyClean(behavior),
                    negativeAction: null));
            }
            catch (Exception ex)
            {
                SotorLog.Error($"MCM: Clean magic items failed: {ex.GetType().Name}: {ex.Message}");
                ShowDialog(SotorText.Rendered("sotor_mcm_clean_failed",
                    "Could not clean up the magic items. See the SOTOR log for details."), CleanTitle);
            }
        }

        private static void ApplyClean(CampaignBehaviors.SotorEnchantingBehavior behavior)
        {
            try
            {
                var done = behavior.SweepUnownedClones(dryRun: false);
                var msg = SotorText.GetObject("sotor_mcm_clean_done");
                msg.SetTextVariable("COUNT", done.Removed);
                msg.SetTextVariable("KEPT", done.KeptCrafted);
                msg.SetTextVariable("LIVE", done.Live);
                ShowDialog(msg.ToString(), CleanTitle);
            }
            catch (Exception ex)
            {
                SotorLog.Error($"MCM: Clean magic items apply failed: {ex.GetType().Name}: {ex.Message}");
                ShowDialog(SotorText.Rendered("sotor_mcm_clean_failed",
                    "Could not clean up the magic items. See the SOTOR log for details."), CleanTitle);
            }
        }

        private static string CleanTitle => SotorText.Rendered("sotor_mcm_clean_title", "Magic Items");

        private static void ShowDialog(string body, string title = null)
        {
            InformationManager.ShowInquiry(new InquiryData(
                title ?? DialogTitle, body ?? string.Empty,
                isAffirmativeOptionShown: true, isNegativeOptionShown: false,
                affirmativeText: SotorText.Rendered("sotor_mcm_dialog_ok", "OK"), negativeText: null,
                affirmativeAction: null, negativeAction: null));
        }
    }
}
