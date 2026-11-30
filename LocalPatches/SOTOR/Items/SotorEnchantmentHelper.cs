using System;
using System.Collections.Generic;
using HarmonyLib;
using TaleWorlds.Core;
using TaleWorlds.Localization;
using TaleWorlds.ObjectSystem;

namespace SOTOR.Items
{

    public static class SotorEnchantmentHelper
    {
        public static ItemObject CreateEnchantedItem(ItemObject original, List<string> traitIds,
            string newName = null, bool playerCrafted = false)
        {
            if (original == null || traitIds == null || traitIds.Count == 0) return null;

            int salt = MBRandom.RandomInt();
            string newId = original.StringId + salt;
            string name = newName;
            if (string.IsNullOrEmpty(name))
            {

                var t = SotorText.GetObject("sotor_enchanted_default_name");
                t.SetTextVariable("ITEM", original.Name);
                t.SetTextVariable("MODIFIER",
                    SotorText.Rendered("sotor_loot_rarity_" + Math.Min(traitIds.Count, 4)));
                name = t.ToString();
            }

            if (!playerCrafted)
            {
                var existing = CampaignBehaviors.SotorEnchantingBehavior.Instance?.FindReusableEnchantedItem(original, traitIds, name);
                if (existing != null)
                {
                    SotorLog.Debug($"Enchanted item reused: {existing.StringId} ({name}) traits=[{string.Join(",", traitIds)}]");
                    return existing;
                }
            }

            var item = CreateItemCopy(original, newId, name, playerCrafted, traitIds.Count);
            SotorExtendedItemManager.RegisterItemTraits(item.StringId, traitIds);
            CampaignBehaviors.SotorEnchantingBehavior.Instance?.RecordEnchantedItem(item, original, traitIds, playerCrafted);
            SotorLog.Info($"Enchanted item created: {item.StringId} ({name}) traits=[{string.Join(",", traitIds)}]");
            return item;
        }

        private static ItemObject CreateItemCopy(ItemObject copyFrom, string newId, string newName, bool playerCrafted, int enchantCount)
        {
            var item = new ItemObject();
            CopyItemProperties(item, copyFrom);
            item.StringId = newId;
            SetItemName(item, newName);
            item.Initialize();
            if (playerCrafted)
            {
                ItemObject.InitAsPlayerCraftedItem(ref item);
            }
            else
            {
                MarkNotMerchandise(item);
                ApplyEnchantedValue(item, copyFrom.Value, enchantCount);
            }
            item.DetermineItemCategoryForItem();
            MBObjectManager.Instance.RegisterObject(item);
            item.AfterInitialized();
            return item;
        }

        public static void SetItemName(ItemObject item, string name)
        {
            AccessTools.Property(typeof(ItemObject), "Name")?.SetValue(item, new TextObject(name));
        }

        public static void CopyItemProperties(ItemObject item, ItemObject other)
        {
            CopyProp(item, other, "Culture");
            CopyProp(item, other, "ItemComponent");
            CopyProp(item, other, "MultiMeshName");
            CopyProp(item, other, "HolsterMeshName");
            CopyProp(item, other, "HolsterWithWeaponMeshName");
            CopyProp(item, other, "ItemHolsters");
            CopyProp(item, other, "HolsterPositionShift");
            CopyProp(item, other, "FlyingMeshName");
            CopyProp(item, other, "BodyName");
            CopyProp(item, other, "SkeletonName");
            CopyProp(item, other, "StaticAnimationName");
            CopyProp(item, other, "HolsterBodyName");
            CopyProp(item, other, "CollisionBodyName");
            CopyProp(item, other, "RecalculateBody");
            CopyProp(item, other, "PrefabName");
            CopyProp(item, other, "Name");
            CopyProp(item, other, "ItemFlags");
            CopyProp(item, other, "Value");
            CopyProp(item, other, "Weight");
            CopyProp(item, other, "Difficulty");
            CopyProp(item, other, "ArmBandMeshName");
            CopyProp(item, other, "IsFood");
            CopyProp(item, other, "ScaleFactor");
            CopyProp(item, other, "WeaponDesign");

            CopyProp(item, other, "NotMerchandise");
            item.Type = other.Type;
        }

        public const float ValuePerEnchant = 0.5f;

        public static int EnchantedValue(int baseValue, int enchantCount)
        {
            if (baseValue <= 0 || enchantCount <= 0) return baseValue;
            return (int)Math.Round(baseValue * (1f + ValuePerEnchant * enchantCount), MidpointRounding.AwayFromZero);
        }

        public static void ApplyEnchantedValue(ItemObject item, int baseValue, int enchantCount)
        {
            if (item == null) return;
            var prop = AccessTools.Property(typeof(ItemObject), "Value");
            if (prop == null) return;
            try
            {
                prop.SetValue(item, EnchantedValue(baseValue, enchantCount));
            }
            catch (Exception ex)
            {
                if (_warnedProps.Add("Value(throw)"))
                    SotorLog.Warn($"Could not raise enchanted item value ({ex.GetType().Name}); enchanted items keep the plain price");
            }
        }

        public static void MarkNotMerchandise(ItemObject item)
        {
            if (item == null || item.NotMerchandise) return;
            var prop = AccessTools.Property(typeof(ItemObject), "NotMerchandise");
            if (prop == null)
            {
                if (_warnedProps.Add("NotMerchandise(set)"))
                    SotorLog.Warn("ItemObject.NotMerchandise not found on this game version; generated enchanted items stay merchandise");
                return;
            }
            try
            {
                prop.SetValue(item, true);
            }
            catch (Exception ex)
            {
                if (_warnedProps.Add("NotMerchandise(throw)"))
                    SotorLog.Warn($"Could not mark enchanted items as not merchandise ({ex.GetType().Name}); workshops may copy them");
            }
        }

        private static readonly HashSet<string> _warnedProps = new HashSet<string>();

        private static void CopyProp(ItemObject item, ItemObject other, string propName)
        {
            var prop = AccessTools.Property(typeof(ItemObject), propName);
            if (prop == null)
            {
                if (_warnedProps.Add(propName))
                    SotorLog.Warn($"ItemObject property '{propName}' not found on this game version; skipped in item copy");
                return;
            }
            prop.SetValue(item, prop.GetValue(other));
        }

        public static bool SameTraitSet(IList<string> a, IList<string> b)
        {
            var left = new List<string>(a ?? new List<string>());
            var right = new List<string>(b ?? new List<string>());
            if (left.Count != right.Count) return false;
            left.Sort(StringComparer.Ordinal);
            right.Sort(StringComparer.Ordinal);
            for (int i = 0; i < left.Count; i++)
            {
                if (!string.Equals(left[i], right[i], StringComparison.Ordinal)) return false;
            }
            return true;
        }

        public static string ResolveRootOriginalId(string id, Func<string, string> parentOf)
        {
            for (int depth = 0; depth < 8 && id != null; depth++)
            {
                string parent = parentOf(id);
                if (parent == null || parent == id) break;
                id = parent;
            }
            return id;
        }
    }
}
