using System;
using HarmonyLib;
using SandBox.ViewModelCollection;
using TaleWorlds.Localization;

namespace SOTOR.CampaignBehaviors
{

    [HarmonyPatch(typeof(SandBoxUIHelper), nameof(SandBoxUIHelper.GetRecruitNotificationText))]
    public static class SotorGraveyardRecruitTextPatch
    {
        public static bool ActiveForGraveyardRaise;

        private static TextObject _troopName;

        public static IDisposable Scope() => new ScopedActivation(null);

        public static IDisposable Scope(TextObject troopName) => new ScopedActivation(troopName);

        public static void Postfix(int recruitmentAmount, ref string __result)
        {
            try
            {
                if (!ActiveForGraveyardRaise) return;
                TextObject text;
                if (_troopName != null)
                {
                    text = SotorText.GetObject("sotor_rite_recruit_count");
                    text.SetTextVariable("TROOP", _troopName);
                }
                else
                {
                    text = SotorText.GetObject("sotor_graveyard_recruit_count", "+{COUNT} Skeleton{?PLURAL}s{?}{\\?}");
                    text.SetTextVariable("PLURAL", recruitmentAmount > 1 ? 1 : 0);
                }
                text.SetTextVariable("COUNT", recruitmentAmount);
                __result = text.ToString();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"SotorGraveyardRecruitTextPatch.Postfix failed: {ex.Message}");
            }
        }

        private sealed class ScopedActivation : IDisposable
        {
            public ScopedActivation(TextObject troopName)
            {
                _troopName = troopName;
                ActiveForGraveyardRaise = true;
            }

            public void Dispose()
            {
                ActiveForGraveyardRaise = false;
                _troopName = null;
            }
        }
    }
}
