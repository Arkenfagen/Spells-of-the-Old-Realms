using System.Linq;
using TaleWorlds.CampaignSystem;
using H = SOTOR.AbilitySystem.Missions.SotorVampireHouse;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorVampireHouseDialogs
    {

        private const int P = 620;

        private static readonly bool Drones = true;

        public static void Add(CampaignGameStarter s)
        {
            string line = Drones ? "sotor_vp2_servant_drone" : "sotor_house_servant_hush";
            s.AddDialogLine("sotor_house_servant_hush", "start", "close_window", SotorText.Get(line),
                () => H.IsServant(Campaign.Current?.ConversationManager?.ConversationAgents?.FirstOrDefault()), null, P);
        }
    }
}
