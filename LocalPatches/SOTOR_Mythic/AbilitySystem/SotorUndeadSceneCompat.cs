using System.Reflection;
using HarmonyLib;
using SOTOR.CampaignBehaviors;
using TaleWorlds.CampaignSystem;

namespace SOTOR.AbilitySystem
{

    [HarmonyPatchCategory(SotorPatchCategories.LateCompat)]
    [HarmonyPatch]
    public static class SotorUndeadDramalordFertilityPatch
    {
        private const string DramalordHeroExtensions = "Dramalord.Extensions.HeroExtensions";

        public static bool Prepare() => TargetMethod() != null;

        public static MethodBase TargetMethod()
        {
            var type = AccessTools.TypeByName(DramalordHeroExtensions);
            return type == null ? null : AccessTools.Method(type, "IsFertile", new[] { typeof(Hero) });
        }

        public static void Postfix(Hero hero, ref bool __result)
        {
            if (__result && SotorUndeadLordsBehavior.IsUndead(hero)) __result = false;
        }
    }
}
