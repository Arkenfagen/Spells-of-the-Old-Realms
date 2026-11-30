using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem
{

    internal static class SotorUndead
    {
        public const string RotOthersCultureId = "whitewalker";

        public static bool IsUndead(BasicCharacterObject character)
        {
            string culture = character?.Culture?.StringId;
            return culture == SkeletonUpkeep.SkeletonCultureId || culture == RotOthersCultureId
                   || SotorMythicHooks.IsUndeadLord((character as TaleWorlds.CampaignSystem.CharacterObject)?.HeroObject)
                   || SotorMythicHooks.IsUndeadCreature(character);
        }

        public static bool IsUndeadAgent(Agent agent) => agent != null && IsUndead(agent.Character);
    }
}
