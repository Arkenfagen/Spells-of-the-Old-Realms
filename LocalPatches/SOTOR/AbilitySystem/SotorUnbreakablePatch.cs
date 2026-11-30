using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.MountAndBlade;

namespace SOTOR.AbilitySystem
{

    [HarmonyPatchCategory(SotorPatchCategories.MissionOnly)]
    [HarmonyPatch(typeof(CommonAIComponent), nameof(CommonAIComponent.CanPanic))]
    public static class SotorUnbreakablePatch
    {

        public static void Postfix(Agent ___Agent, ref bool __result)
        {

            if (!__result) return;
            BasicCharacterObject who = ___Agent?.Character;
            if (SotorMythicHooks.IsVampireTroop(who) || SotorMythicHooks.IsUnbreakableHero(who) || SotorWitchHunters.IsUnbreakable(who)) __result = false;
        }
    }
}
