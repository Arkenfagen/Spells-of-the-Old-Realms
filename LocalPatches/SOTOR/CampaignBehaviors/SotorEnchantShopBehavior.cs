using System;
using System.Collections.Generic;
using System.Linq;
using Helpers;
using SOTOR.AbilitySystem.Rivals;
using SOTOR.Items;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.GameMenus;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.ObjectSystem;

namespace SOTOR.CampaignBehaviors
{

    public class SotorEnchantShopBehavior : CampaignBehaviorBase
    {
        private Dictionary<string, int> _stock = new Dictionary<string, int>();
        private Dictionary<string, int> _stockWeek = new Dictionary<string, int>();

        private Dictionary<string, int> _consigned = new Dictionary<string, int>();

        private static bool _enchanterTradeOpen;

        public static SotorEnchantShopBehavior Instance =>
            Campaign.Current?.GetCampaignBehavior<SotorEnchantShopBehavior>();

        public override void RegisterEvents()
        {
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, OnSessionLaunched);
            CampaignEvents.PlayerInventoryExchangeEvent.AddNonSerializedListener(this, OnPlayerInventoryExchange);
        }

        public override void SyncData(IDataStore dataStore)
        {
            dataStore.SyncData("_sotorEnchantShopStock", ref _stock);
            dataStore.SyncData("_sotorEnchantShopWeek", ref _stockWeek);
            dataStore.SyncData("_sotorEnchantShopConsigned", ref _consigned);
            if (_stock == null) _stock = new Dictionary<string, int>();
            if (_stockWeek == null) _stockWeek = new Dictionary<string, int>();
            if (_consigned == null) _consigned = new Dictionary<string, int>();
        }

        public IEnumerable<string> ShelvedItemIds()
        {
            foreach (var pair in _stock)
            {
                if (pair.Value <= 0) continue;
                int bar = pair.Key.IndexOf('|');
                if (bar >= 0) yield return pair.Key.Substring(bar + 1);
            }
            foreach (var pair in _consigned)
            {
                if (pair.Value <= 0) continue;
                var parts = pair.Key.Split('|');
                if (parts.Length == 3) yield return parts[1];
            }
        }

        private static string ConsignKey(string settlementId, EquipmentElement element) =>
            settlementId + "|" + element.Item.StringId + "|" + (element.ItemModifier?.StringId ?? "");

        private static bool TryParseConsignKey(string key, out EquipmentElement element)
        {
            element = EquipmentElement.Invalid;
            var parts = key.Split('|');
            if (parts.Length != 3) return false;
            var item = MBObjectManager.Instance?.GetObject<ItemObject>(parts[1]);
            if (item == null) return false;
            ItemModifier modifier = string.IsNullOrEmpty(parts[2]) ? null : MBObjectManager.Instance.GetObject<ItemModifier>(parts[2]);
            element = new EquipmentElement(item, modifier);
            return true;
        }

        private void Consign(string settlementId, EquipmentElement element, int count)
        {
            if (element.Item == null || count <= 0) return;
            string key = ConsignKey(settlementId, element);
            _consigned[key] = (_consigned.TryGetValue(key, out int had) ? had : 0) + count;
        }

        private static bool IsEnchantedItem(ItemObject item)
        {
            var enchanting = SotorEnchantingBehavior.Instance;
            return item != null && enchanting != null && enchanting.EnchantedItems.ContainsKey(item);
        }

        private void OnSessionLaunched(CampaignGameStarter starter)
        {
            starter.AddGameMenuOption("sotor_enchanter", "sotor_enchanter_shop",
                SotorText.Rendered("sotor_enchanter_shop"),
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.Trade;
                    if (!ShopSellsAnything())
                    {
                        args.IsEnabled = false;
                        args.Tooltip = SotorText.GetObject("sotor_enchanter_shop_closed");
                    }
                    return true;
                },
                args => OpenShop(),
                false, 1, false);
        }

        private static bool ShopSellsAnything()
        {
            return true;
        }

        private static int CurrentWeek() => (int)CampaignTime.Now.ToWeeks;

        private static string Key(string settlementId, string itemId) => settlementId + "|" + itemId;

        private static List<SotorEnchantStock.IngredientEntry> IngredientEntriesFor(string rulingLore)
        {
            var use = new Dictionary<SotorIngredientType, int>();
            foreach (var type in SotorEnchantingIngredients.AllTypes) use[type] = 0;

            if (!string.IsNullOrEmpty(rulingLore))
            {
                foreach (var trait in SotorItemTraitManager.CraftableTraits)
                {
                    if (trait.RequiredLore != rulingLore) continue;
                    if (trait.IngredientItem == SotorIngredientType.Invalid) continue;
                    if (use.ContainsKey(trait.IngredientItem)) use[trait.IngredientItem]++;
                }
            }

            int best = 0;
            foreach (var pair in use) if (pair.Value > best) best = pair.Value;

            var entries = new List<SotorEnchantStock.IngredientEntry>();
            foreach (var type in SotorEnchantingIngredients.AllTypes)
            {
                entries.Add(new SotorEnchantStock.IngredientEntry
                {
                    Type = type,
                    Rarity = SotorEnchantStock.RarityOf(type),
                    LoreUse = use[type],
                    IsLoreStaple = best > 0 && use[type] == best,
                });
            }
            return entries;
        }

        private static string RulingLoreOf(Town town)
        {
            var clan = town?.OwnerClan;
            var trad = clan != null ? SotorRivalSeeder.DeriveClanTradition(clan) : Trad.None;
            return trad != Trad.None ? SotorTraditions.LoreIdFor(trad) : "";
        }

        private void EnsureStock(Town town)
        {
            if (town?.Settlement == null) return;
            string sid = town.Settlement.StringId;
            int week = CurrentWeek();
            if (_stockWeek.TryGetValue(sid, out int had) && had == week) return;

            foreach (var key in _stock.Keys.Where(k => k.StartsWith(sid + "|", StringComparison.Ordinal)).ToList())
            {
                _stock.Remove(key);
            }

            string seed = SotorRivalSeeder.WorldSeedText();
            string lore = RulingLoreOf(town);

            if (SotorSettings.EnableEnchantShopBooks)
            {
                foreach (var trait in SotorBlueprintBookBehavior.CurrentShelf(town))
                {
                    var book = SotorBlueprintBookBehavior.BookFor(trait.ItemTraitStringId);
                    if (book != null) _stock[Key(sid, book.StringId)] = 1;
                }

                var runeShelf = SotorRuneShelf.ShelfFor(seed, sid, week, town.Prosperity,
                    SotorRuneShelf.LinesFor(town), SotorRuneShelf.RosterEntries());
                foreach (var traitId in runeShelf)
                {
                    var book = SotorBlueprintBookBehavior.BookFor(traitId);
                    if (book != null) _stock[Key(sid, book.StringId)] = 1;
                }
                if (runeShelf.Count > 0)
                {
                    SotorLog.Info($"Rune shelf for {sid} (week {week}): [{string.Join(",", runeShelf)}]");
                }
            }

            if (SotorSettings.EnableEnchantShopMaterials)
            {
                var counts = SotorEnchantStock.IngredientStockFor(
                    seed, sid, week, town.Prosperity, IngredientEntriesFor(lore));
                foreach (var pair in counts)
                {
                    var item = SotorEnchantingIngredients.GetItem(pair.Key);
                    if (item != null) _stock[Key(sid, item.StringId)] = pair.Value;
                }
            }

            StockLoreGear(town, sid, week, seed, lore);

            if (SotorSettings.EnableMagicItemLoot)
            {
                int slots = SotorEnchantStock.GearSlots(town.Prosperity);
                for (int slot = 0; slot < slots; slot++)
                {
                    var plan = SotorEnchantStock.GearFor(seed, sid, week, slot, !string.IsNullOrEmpty(lore));
                    var piece = MintShopGear(town, lore, plan);
                    if (piece != null) _stock[Key(sid, piece.StringId)] = 1;
                }
            }

            _stockWeek[sid] = week;
            int lines = _stock.Count(k => k.Key.StartsWith(sid + "|", StringComparison.Ordinal));
            SotorLog.Info($"Enchanter stock rolled for {sid} (week {week}, lore '{lore}', "
                          + $"prosperity {town.Prosperity:F0}): {lines} line(s)");
        }

        private const float LoreGearEnchantChance = 0.30f;

        private static int LoreGearSlots(float prosperity)
        {
            if (prosperity >= SotorBookShelf.RichProsperity) return 3;
            if (prosperity >= SotorBookShelf.MidProsperity) return 2;
            return 1;
        }

        private void StockLoreGear(Town town, string sid, int week, string seed, string lore)
        {
            try
            {
                var gear = SotorWizardWardrobeBehavior.LoreGear(lore)
                    .Select(id => MBObjectManager.Instance.GetObject<ItemObject>(id))
                    .Where(i => i != null)
                    .OrderBy(i => i.StringId, StringComparer.Ordinal)
                    .ToList();
                if (gear.Count == 0) return;

                int slots = Math.Min(gear.Count, LoreGearSlots(town.Prosperity));
                int cap = SotorBookShelf.TierCap(town.Prosperity);
                var line = SotorItemTraitManager.CraftableTraits
                    .Where(t => t.RequiredLore == lore && t.LearnThreshold <= cap)
                    .OrderBy(t => t.ItemTraitStringId, StringComparer.Ordinal)
                    .ToList();
                string key = seed + "|loregear|" + sid + "|" + week;
                var picks = gear.OrderBy(i => SotorBookShelf.Roll(key + "|" + i.StringId)).Take(slots).ToList();
                var stocked = new List<string>();
                foreach (var baseItem in picks)
                {
                    ItemObject piece = baseItem;
                    if (SotorBookShelf.Roll(key + "|enchant|" + baseItem.StringId) < LoreGearEnchantChance)
                    {
                        var fitting = line.Where(t => t.IsValidForItem(baseItem)).ToList();
                        if (fitting.Count > 0)
                        {
                            var trait = fitting[SotorEnchantStock.PickIndex(key + "|trait|" + baseItem.StringId, fitting.Count)];
                            piece = SotorEnchantmentHelper.CreateEnchantedItem(baseItem, new List<string> { trait.ItemTraitStringId }) ?? baseItem;
                        }
                    }
                    _stock[Key(sid, piece.StringId)] = 1;
                    stocked.Add(piece.StringId);
                }
                SotorLog.Info($"Lore gear for {sid} (week {week}, lore '{lore}'): [{string.Join(",", stocked)}]");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Lore gear stock for {sid} failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static ItemObject MintShopGear(Town town, string lore, SotorEnchantStock.GearPlan plan)
        {
            try
            {
                var enchanting = SotorEnchantingBehavior.Instance;
                if (enchanting == null) return null;

                List<SotorItemTrait> traitPool;
                if (plan.LoreKind)
                {
                    int cap = SotorBookShelf.TierCap(town.Prosperity);
                    traitPool = SotorItemTraitManager.CraftableTraits
                        .Where(t => t.RequiredLore == lore && t.LearnThreshold <= cap).ToList();
                }
                else
                {
                    traitPool = SotorItemTraitManager.AllTraits
                        .Where(t => t.ItemTraitStringId.StartsWith("lesser_loot", StringComparison.Ordinal)).ToList();
                }
                if (traitPool.Count == 0) return null;

                bool Fits(SotorItemTrait t, ItemObject i) => plan.LoreKind ? t.IsValidForItem(i) : SotorItemTrait.IsValidFor(t, i.ItemType);

                int tierCap = SotorEnchantStock.GearTierCap(town.Prosperity);
                var candidates = MBObjectManager.Instance.GetObjectTypeList<ItemObject>()
                    .Where(i => i != null && !i.NotMerchandise && !i.IsCraftedByPlayer
                                && (i.HasArmorComponent || i.HasWeaponComponent)
                                && i.ItemType != ItemObject.ItemTypeEnum.Banner
                                && i.ItemType != ItemObject.ItemTypeEnum.HorseHarness
                                && (int)i.Tier <= tierCap
                                && !enchanting.EnchantedItems.ContainsKey(i)
                                && traitPool.Any(t => Fits(t, i)))
                    .ToList();
                var local = candidates.Where(i => ReferenceEquals(i.Culture, town.Culture)).ToList();
                var pool = (local.Count > 0 ? local : candidates).OrderBy(i => i.StringId, StringComparer.Ordinal).ToList();
                if (pool.Count == 0) return null;
                var baseItem = pool[SotorEnchantStock.PickIndex(plan.Key + "|base", pool.Count)];

                var fitting = traitPool.Where(t => Fits(t, baseItem))
                    .OrderBy(t => t.ItemTraitStringId, StringComparer.Ordinal).ToList();

                var picked = SotorTraitAffinity.PickSet(fitting, plan.TraitCount,
                    k => SotorBookShelf.Roll(plan.Key + "|trait|" + k), baseItem, plan.LoreKind ? lore : null);
                if (picked.Count == 0) return null;

                string name = null;
                if (!plan.LoreKind)
                {
                    var nameText = SotorText.GetObject("sotor_loot_item_name");
                    nameText.SetTextVariable("ITEM", baseItem.Name);
                    nameText.SetTextVariable("MODIFIER", SotorText.Rendered("sotor_loot_rarity_" + Math.Min(picked.Count, 3)));
                    name = nameText.ToString();
                }
                var piece = SotorEnchantmentHelper.CreateEnchantedItem(baseItem, picked, name);
                if (piece != null)
                {
                    SotorLog.Info($"Enchanter gear for {town.Settlement.StringId}: '{piece.Name}' [{string.Join(",", picked)}] "
                                  + $"({(plan.LoreKind ? "lore '" + lore + "'" : "lesser")}, value {piece.Value})");
                }
                return piece;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Enchanter gear roll failed: {ex.Message}");
                return null;
            }
        }

        private void OnPlayerInventoryExchange(List<(ItemRosterElement, int)> bought, List<(ItemRosterElement, int)> sold, bool isTrading)
        {
            if (_enchanterTradeOpen)
            {
                _enchanterTradeOpen = false;
                return;
            }
            try
            {
                if (!isTrading || sold == null || sold.Count == 0) return;
                if (!SotorSettings.EnableEnchanting || !ShopSellsAnything()) return;
                var town = Settlement.CurrentSettlement?.Town;
                var market = town?.Owner?.ItemRoster;
                if (market == null || town.Settlement == null) return;
                string sid = town.Settlement.StringId;

                foreach (var (element, _) in sold)
                {
                    var equipment = element.EquipmentElement;
                    if (element.Amount <= 0 || !IsEnchantedItem(equipment.Item)) continue;
                    int index = market.FindIndexOfElement(equipment);
                    if (index < 0) continue;
                    int moved = Math.Min(element.Amount, market.GetElementNumber(index));
                    if (moved <= 0) continue;
                    market.AddToCounts(equipment, -moved);
                    Consign(sid, equipment, moved);
                    SotorLog.Info($"Sold enchanted gear moved to the enchanter of {sid}: '{equipment.Item.Name}' x{moved}");
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Moving sold enchanted gear to the enchanter failed: {ex.Message}");
            }
        }

        private void OpenShop()
        {
            var town = Settlement.CurrentSettlement?.Town;
            if (town?.Settlement == null) return;
            EnsureStock(town);

            string sid = town.Settlement.StringId;
            var roster = new ItemRoster();

            var offered = new HashSet<string>(StringComparer.Ordinal);

            var rolledGear = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var pair in _stock.Where(k => k.Key.StartsWith(sid + "|", StringComparison.Ordinal)))
            {
                if (pair.Value <= 0) continue;
                var itemId = pair.Key.Substring(sid.Length + 1);

                if (SotorBlueprintBookBehavior.IsBookItemId(itemId) && !SotorSettings.EnableEnchantShopBooks) continue;
                if (SotorEnchantingIngredients.IsIngredientItemId(itemId) && !SotorSettings.EnableEnchantShopMaterials) continue;
                var item = MBObjectManager.Instance?.GetObject<ItemObject>(itemId);
                if (item == null) continue;
                if (IsEnchantedItem(item))
                {
                    if (!SotorSettings.EnableMagicItemLoot) continue;
                    rolledGear[itemId] = pair.Value;
                }
                roster.AddToCounts(item, pair.Value);
                offered.Add(itemId);
            }

            var offeredConsigned = new List<string>();
            foreach (var pair in _consigned.Where(k => k.Key.StartsWith(sid + "|", StringComparison.Ordinal)).ToList())
            {
                if (pair.Value <= 0 || !TryParseConsignKey(pair.Key, out var element)) continue;
                roster.AddToCounts(element, pair.Value);
                offeredConsigned.Add(pair.Key);
            }

            _enchanterTradeOpen = true;

            InventoryScreenHelper.OpenScreenAsTrade(roster, town,
                InventoryScreenHelper.InventoryCategoryType.None,
                () => WriteBack(sid, roster, offered, offeredConsigned, rolledGear));
        }

        private void WriteBack(string settlementId, ItemRoster roster, HashSet<string> offered,
            List<string> offeredConsigned, Dictionary<string, int> rolledGear)
        {
            try
            {

                foreach (var itemId in offered)
                {
                    _stock.Remove(Key(settlementId, itemId));
                }
                foreach (var key in offeredConsigned)
                {
                    _consigned.Remove(key);
                }
                foreach (var element in roster)
                {
                    var item = element.EquipmentElement.Item;
                    if (item == null || element.Amount <= 0) continue;
                    if (IsShopGood(item.StringId))
                    {
                        _stock[Key(settlementId, item.StringId)] = element.Amount;
                        continue;
                    }
                    if (!IsEnchantedItem(item)) continue;

                    int amount = element.Amount;
                    if (element.EquipmentElement.ItemModifier == null
                        && rolledGear.TryGetValue(item.StringId, out int rolled) && rolled > 0)
                    {
                        int back = Math.Min(rolled, amount);
                        _stock[Key(settlementId, item.StringId)] = back;
                        rolledGear[item.StringId] = rolled - back;
                        amount -= back;
                    }
                    Consign(settlementId, element.EquipmentElement, amount);
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Enchanter shop write-back failed: {ex.Message}");
            }
        }

        private static bool IsShopGood(string itemId)
        {
            return SotorBlueprintBookBehavior.IsBookItemId(itemId)
                   || SotorEnchantingIngredients.IsIngredientItemId(itemId)
                   || SotorWizardWardrobeBehavior.IsLoreGearId(itemId);
        }
    }
}
