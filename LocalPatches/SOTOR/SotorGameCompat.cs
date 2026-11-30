using TaleWorlds.CampaignSystem.Settlements;

namespace SOTOR
{

    public static class SotorGameCompat
    {

        public static bool IsHideoutSpotted(Settlement s)
        {
            if (s?.Hideout == null) return false;
#if BL13 || BL14
            return s.Hideout.IsSpotted;
#else
            return s.IsVisible;
#endif
        }

        public static void SpotHideout(Settlement s)
        {
            if (s?.Hideout == null) return;
#if BL13 || BL14
            s.Hideout.IsSpotted = true;
#endif
            s.IsVisible = true;
        }
    }
}
