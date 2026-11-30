using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.Core;
using TaleWorlds.Core.ImageIdentifiers;
using TaleWorlds.Engine;
using TaleWorlds.Library;
using TaleWorlds.MountAndBlade.ViewModelCollection.Inquiries;
using TaleWorlds.ObjectSystem;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorPhylactery
    {
        public const int ItemsTarget = 10;
        public const int BloodTarget = 40;
        public const int DustTarget = 60;
        public const int GemsTarget = 60;
        public const int AmberTarget = 60;
        public const int WaterTarget = 60;

        public const string KItems = "phyl_items";
        public const string KBlood = "phyl_blood";
        public const string KDust = "phyl_dust";
        public const string KGems = "phyl_gems";
        public const string KAmber = "phyl_amber";
        public const string KWater = "phyl_water";

        public const string DragonBloodId = "sotor_tradegood_dragonblood";
        public const string WarpstoneDustId = "sotor_tradegood_warpstone_dust";
        public const string GemstoneId = "sotor_tradegood_gemstone";
        public const string AmberId = "sotor_tradegood_amber_crystal";
        public const string BlessedWaterId = "sotor_tradegood_blessed_water";
        public const string ArcaneScrollId = "sotor_tradegood_arcane_scroll";

        public static readonly (string key, string itemId, int target)[] Reagents =
        {
            (KBlood, DragonBloodId, BloodTarget),
            (KDust, WarpstoneDustId, DustTarget),
            (KGems, GemstoneId, GemsTarget),
            (KAmber, AmberId, AmberTarget),
            (KWater, BlessedWaterId, WaterTarget),
        };

        public static int Held(SotorMythicPathBehavior b, string key, string itemId) => (b?.Get(key) ?? 0) + CountInPacks(itemId);

        public static int ItemsFed(SotorMythicPathBehavior b) => b?.Get(KItems) ?? 0;

        public static bool CanHandOver(SotorMythicPathBehavior b)
        {
            if (b == null) return false;
            if (ItemsFed(b) < ItemsTarget) return false;
            foreach (var r in Reagents)
            {
                if (Held(b, r.key, r.itemId) < r.target) return false;
            }
            return true;
        }

        public static bool CanFeed(SotorMythicPathBehavior b)
        {
            var roster = MobileParty.MainParty?.ItemRoster;
            return b != null && b.PhylGathering && ItemsFed(b) < ItemsTarget && roster != null && EnchantedInPacks(roster).Any();
        }

        internal static MultiSelectionInquiryData FeedPicker { get; private set; }

        public static void Feed(SotorMythicPathBehavior b)
        {
            var roster = MobileParty.MainParty?.ItemRoster;
            if (roster == null || b == null) return;
            int owed = ItemsTarget - ItemsFed(b);
            if (owed <= 0) return;
            var elements = new List<InquiryElement>();
            foreach (var e in EnchantedInPacks(roster))
            {
                for (int i = 0; i < Math.Min(e.Amount, owed); i++)
                {
                    elements.Add(new InquiryElement(e.EquipmentElement, e.EquipmentElement.GetModifiedItemName().ToString(),
                        new ItemImageIdentifier(e.EquipmentElement.Item), true, ""));
                }
            }
            if (elements.Count == 0) return;
            int most = Math.Min(owed, elements.Count);
            var text = SotorText.GetObject("sotor_myth_phyl_items_text");
            text.SetTextVariable("COUNT", most);
            FeedPicker = new MultiSelectionInquiryData(
                SotorText.Rendered("sotor_myth_phyl_items_title"), text.ToString(), elements, true, 1, most,
                SotorText.Rendered("sotor_str_accept"), "",
                selected =>
                {
                    FeedPicker = null;
                    int n = 0;
                    foreach (var s in selected ?? new List<InquiryElement>())
                    {
                        if (!(s?.Identifier is EquipmentElement item) || item.Item == null) continue;
                        int index = roster.FindIndexOfElement(item);
                        if (index < 0 || roster.GetElementNumber(index) <= 0) continue;
                        roster.AddToCounts(item, -1);
                        n++;
                    }
                    if (n <= 0) return;
                    PlayFeedSound();
                    b.Add(KItems, n);

                    SotorLog.Info($"Phylactery: {n} enchanted item(s) fed, {ItemsFed(b)} of {ItemsTarget}.");
                    b.RefreshQuest();
                },
                _ => FeedPicker = null);
            MBInformationManager.ShowMultiSelectionInquiry(FeedPicker);
        }

        public const string FeedSound = "sotor_phylactery_feed";

        private static void PlayFeedSound() => SotorSound.Play2D(FeedSound, FeedSound + ".ogg");

        public static void HandOver(SotorMythicPathBehavior b, Action afterwards)
        {
            var roster = MobileParty.MainParty?.ItemRoster;
            if (roster == null || b == null) return;
            var given = new List<string>();
            foreach (var r in Reagents)
            {
                int owed = r.target - b.Get(r.key);
                if (owed <= 0) continue;
                int taken = TakeFromPacks(r.itemId, owed);
                b.Add(r.key, taken);
                var item = MBObjectManager.Instance.GetObject<ItemObject>(r.itemId);
                if (taken > 0) given.Add(taken + "x " + (item?.Name?.ToString() ?? r.itemId));
            }

            if (given.Count > 0) SotorLog.Info($"Phylactery: given {string.Join(", ", given)}.");
            Finish(b, afterwards);
        }

        private static void Finish(SotorMythicPathBehavior b, Action afterwards)
        {
            SotorLog.Info("Phylactery: complete.");
            afterwards?.Invoke();
            b.RefreshQuest();
        }

        public static void DebugFill(SotorMythicPathBehavior b)
        {
            b.SetFlag(KItems, false);
            b.Add(KItems, ItemsTarget);
            foreach (var r in Reagents)
            {
                b.SetFlag(r.key, false);
                b.Add(r.key, r.target);
            }
        }

        public static int CountInPacks(string itemId)
        {
            var roster = MobileParty.MainParty?.ItemRoster;
            if (roster == null) return 0;
            int n = 0;
            for (int i = 0; i < roster.Count; i++)
            {
                var e = roster.GetElementCopyAtIndex(i);
                if (e.EquipmentElement.Item?.StringId == itemId) n += e.Amount;
            }
            return n;
        }

        public static int TakeFromPacks(string itemId, int count)
        {
            var roster = MobileParty.MainParty?.ItemRoster;
            if (roster == null || count <= 0) return 0;
            int taken = 0;
            for (int i = roster.Count - 1; i >= 0 && taken < count; i--)
            {
                var e = roster.GetElementCopyAtIndex(i);
                if (e.EquipmentElement.Item?.StringId != itemId || e.Amount <= 0) continue;
                int take = Math.Min(count - taken, e.Amount);
                roster.AddToCounts(e.EquipmentElement, -take);
                taken += take;
            }
            return taken;
        }

        internal static IEnumerable<ItemRosterElement> EnchantedInPacks(ItemRoster roster)
        {
            var enchanting = SotorEnchantingBehavior.Instance;
            if (enchanting == null) yield break;
            for (int i = 0; i < roster.Count; i++)
            {
                var e = roster.GetElementCopyAtIndex(i);
                if (e.Amount > 0 && e.EquipmentElement.Item != null && enchanting.EnchantedItems.ContainsKey(e.EquipmentElement.Item)) yield return e;
            }
        }
    }

    [HarmonyPatch(typeof(MultiSelectionQueryPopUpVM), "OnInquiryElementSelected")]
    public static class SotorPhylacteryPickerPatch
    {
        private static readonly AccessTools.FieldRef<MultiSelectionQueryPopUpVM, MultiSelectionInquiryData> Data =
            AccessTools.FieldRefAccess<MultiSelectionQueryPopUpVM, MultiSelectionInquiryData>("_data");

        private static bool _warned;

        private static void Postfix(MultiSelectionQueryPopUpVM __instance)
        {
            try
            {
                var picker = SotorPhylactery.FeedPicker;
                if (picker == null || __instance?.InquiryElements == null || !ReferenceEquals(Data(__instance), picker)) return;
                int chosen = 0;
                foreach (var e in __instance.InquiryElements) if (e.IsSelected) chosen++;
                bool full = chosen >= __instance.MaxSelectableOptionCount;
                foreach (var e in __instance.InquiryElements)
                {
                    if (!e.IsSelected) e.IsEnabled = !full;
                }
            }
            catch (Exception ex)
            {
                if (_warned) return;
                _warned = true;
                SotorLog.Warn($"Phylactery picker: the grey-out failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
