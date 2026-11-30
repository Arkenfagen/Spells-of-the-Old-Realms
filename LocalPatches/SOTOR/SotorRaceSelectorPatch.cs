using System;
using HarmonyLib;
using TaleWorlds.Core.ViewModelCollection.Selector;
using TaleWorlds.MountAndBlade.ViewModelCollection.FaceGenerator;

namespace SOTOR
{

    internal static class SotorRaces
    {
        internal const string Prefix = "sotor_";

        internal static bool IsOurs(string raceName) =>
            raceName != null && raceName.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase);

        internal static int PlayableCount(string[] names)
        {
            int n = 0;
            if (names == null) return 0;
            foreach (string s in names) if (!IsOurs(s)) n++;
            return n;
        }
    }

    [HarmonyPatch(typeof(FaceGenVM), nameof(FaceGenVM.SetFaceGenerationParams))]
    public static class SotorRaceRowPatch
    {
        private static readonly AccessTools.FieldRef<FaceGenVM, bool> Debug = AccessTools.FieldRefAccess<FaceGenVM, bool>("_showDebugValues");

        public static void Postfix(FaceGenVM __instance)
        {
            try
            {
                if (__instance == null || !__instance.CanChangeRace || Debug(__instance)) return;
                string[] names = TaleWorlds.Core.FaceGen.GetRaceNames();
                if (SotorRaces.PlayableCount(names) <= 1) __instance.CanChangeRace = false;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Race row: could not hide our races ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }

    [HarmonyPatch(typeof(FaceGenVM), nameof(FaceGenVM.Refresh))]
    public static class SotorRaceListPatch
    {
        private static readonly AccessTools.FieldRef<FaceGenVM, bool> Debug = AccessTools.FieldRefAccess<FaceGenVM, bool>("_showDebugValues");

        public static void Postfix(FaceGenVM __instance)
        {
            try
            {
                if (__instance == null || Debug(__instance)) return;
                SelectorVM<SelectorItemVM> selector = __instance.RaceSelector;
                if (selector?.ItemList == null) return;
                string[] names = TaleWorlds.Core.FaceGen.GetRaceNames();
                if (names == null) return;
                for (int i = 0; i < selector.ItemList.Count && i < names.Length; i++)
                    if (SotorRaces.IsOurs(names[i]) && i != selector.SelectedIndex)
                        selector.ItemList[i].CanBeSelected = false;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Race list: could not grey out our races ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
