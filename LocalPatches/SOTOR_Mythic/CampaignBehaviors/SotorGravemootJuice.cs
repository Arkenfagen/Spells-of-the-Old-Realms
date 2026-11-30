using System;
using System.Collections.Generic;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Inventory;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.ObjectSystem;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorGravemootJuice
    {
        public const string ItemId = "sotor_gravemoot_juice";

        private static ItemObject Item => MBObjectManager.Instance.GetObject<ItemObject>(ItemId);

        public const int Price = 100;

        public const int StockPerVisit = 5;

        public static bool SoldOut => AbilitySystem.Missions.SotorGravemootMarket.JuiceSold >= StockPerVisit;

        public static bool LastTryEmpty { get; private set; }

        public static bool CanBuy(out TextObject explanation)
        {
            if (SoldOut)
            {
                explanation = TextObject.GetEmpty();
                return true;
            }
            MBTextManager.SetTextVariable("SOTOR_JUICE_PRICE", Price);
            MBTextManager.SetTextVariable("GOLD_ICON", "{=!}<img src=\"General\\Icons\\Coin@2x\" extend=\"6\">");
            if (Item == null || Hero.MainHero == null || Hero.MainHero.Gold < Price)
            {
                explanation = SotorText.GetObject("sotor_rumour_too_poor");
                return false;
            }
            explanation = SotorText.GetObject("sotor_gm_juice_price");
            return true;
        }

        public static void Buy()
        {
            LastTryEmpty = SoldOut;
            if (LastTryEmpty)
            {
                SotorLog.Info($"Gravemoot juice: none left ({StockPerVisit} sold this visit).");
                return;
            }
            ItemObject juice = Item;
            var roster = MobileParty.MainParty?.ItemRoster;
            if (juice == null || roster == null || Hero.MainHero == null || Hero.MainHero.Gold < Price)
            {
                SotorLog.Warn($"Gravemoot juice: not sold ({(juice == null ? "the item did not load" : "no gold or no party")}).");
                return;
            }
            GiveGoldAction.ApplyBetweenCharacters(Hero.MainHero, null, Price, false);
            roster.AddToCounts(juice, 1);
            Chat("sotor_gm_juice_bought", null);
            AbilitySystem.Missions.SotorGravemootMarket.JuiceSold++;
            SotorLog.Info($"Gravemoot juice: a cup bought for {Price} ({AbilitySystem.Missions.SotorGravemootMarket.JuiceSold}/{StockPerVisit} this visit); "
                          + $"{roster.GetItemNumber(juice)} in the party's inventory.");
        }

        private static void Chat(string lineId, string whoId)
        {
            try
            {
                TextObject line = SotorText.GetObject(lineId);
                CharacterObject who = whoId == null ? null : MBObjectManager.Instance.GetObject<CharacterObject>(whoId);
                line.SetTextVariable("NAME", who?.Name ?? TextObject.GetEmpty());
                InformationManager.DisplayMessage(new InformationMessage(line.ToString()));
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot juice: the chat line {lineId} failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static bool Carrying()
        {
            ItemObject juice = Item;
            return juice != null && MobileParty.MainParty?.ItemRoster != null && MobileParty.MainParty.ItemRoster.GetItemNumber(juice) > 0;
        }

        public static void HandOver(string to, string toId)
        {
            ItemObject juice = Item;
            var roster = MobileParty.MainParty?.ItemRoster;
            if (juice == null || roster == null || roster.GetItemNumber(juice) <= 0) return;
            roster.AddToCounts(juice, -1);
            Chat("sotor_gm_juice_given", toId);
            SotorLog.Info($"Gravemoot juice: a cup handed to {to}; {roster.GetItemNumber(juice)} left.");
        }

        public static void Gift(string from, string fromId)
        {
            ItemObject juice = Item;
            var roster = MobileParty.MainParty?.ItemRoster;
            if (juice == null || roster == null) return;
            roster.AddToCounts(juice, 1);
            Chat("sotor_gm_juice_received", fromId);
            SotorLog.Info($"Gravemoot juice: a cup from {from}; {roster.GetItemNumber(juice)} in the party's inventory.");
        }

        public static void InstallUseHook()
        {
            var isUsable = Items.SotorInventoryUse.IsUsable;
            var use = Items.SotorInventoryUse.Use;
            Items.SotorInventoryUse.IsUsable = id =>
            {
                try
                {
                    if (IsJuice(id) && IsPlainInventoryOpen()) return true;
                }
                catch
                {

                }
                return isUsable != null && isUsable(id);
            };
            Items.SotorInventoryUse.Use = id =>
            {
                if (IsJuice(id))
                {
                    Drink();
                    return;
                }
                use?.Invoke(id);
            };

            Items.SotorInventoryUse.HintFor = id => IsJuice(id) ? SotorText.Rendered("sotor_gm_juice_hint") : null;
        }

        private static bool IsJuice(string id) => id != null && id.StartsWith(ItemId, StringComparison.Ordinal);

        private static InventoryLogic OpenInventory()
        {
            return (TaleWorlds.Core.GameStateManager.Current?.ActiveState as TaleWorlds.CampaignSystem.GameState.InventoryState)?.InventoryLogic;
        }

        private static bool IsPlainInventoryOpen()
        {
            return TaleWorlds.Core.GameStateManager.Current?.ActiveState is TaleWorlds.CampaignSystem.GameState.InventoryState state
                   && state.InventoryMode == Helpers.InventoryScreenHelper.InventoryMode.Default;
        }

        private static void Drink()
        {
            Hero me = Hero.MainHero;
            ItemObject juice = Item;
            var roster = MobileParty.MainParty?.ItemRoster;
            if (me == null || juice == null || roster == null || roster.GetItemNumber(juice) <= 0) return;

            TaleWorlds.MountAndBlade.Agent body = TaleWorlds.MountAndBlade.Mission.Current?.MainAgent;
            if (body != null && (!body.IsActive() || body.Character != me.CharacterObject)) body = null;
            bool bodyHurt = body != null && body.Health < body.HealthLimit;
            if (me.HitPoints >= me.MaxHitPoints && !bodyHurt)
            {
                InformationManager.DisplayMessage(new InformationMessage(SotorText.Rendered("sotor_gm_juice_unhurt")));
                return;
            }
            int was = me.HitPoints;
            float bodyWas = body?.Health ?? 0f;
            TakeOne(roster, juice);
            me.HitPoints = me.MaxHitPoints;
            if (body != null) body.Health = body.HealthLimit;
            InformationManager.DisplayMessage(new InformationMessage(SotorText.Rendered("sotor_gm_juice_drunk"), Colors.Green));
            SotorLog.Info($"Gravemoot juice: drunk; hit points {was} -> {me.HitPoints}" + (body != null ? $", in the scene {bodyWas:0} -> {body.Health:0}." : "."));
        }

        private static void TakeOne(ItemRoster roster, ItemObject juice)
        {
            var element = new EquipmentElement(juice);
            bool last = roster.GetItemNumber(juice) == 1;
            int index = roster.AddToCounts(element, -1);
            InventoryLogic logic = OpenInventory();
            if (logic == null) return;
            try
            {
                var results = new List<TransferCommandResult>();
                if (last) results.Add(new TransferCommandResult(InventoryLogic.InventorySide.PlayerInventory, new ItemRosterElement(element, 0), -1, 0, EquipmentIndex.None, null));
                else
                {
                    ItemRosterElement left = roster.GetElementCopyAtIndex(index);
                    results.Add(new TransferCommandResult(InventoryLogic.InventorySide.PlayerInventory, left, -1, left.Amount, EquipmentIndex.None, null));
                }
                HarmonyLib.AccessTools.Method(typeof(InventoryLogic), "SetCurrentStateAsInitial").Invoke(logic, null);
                HarmonyLib.AccessTools.Method(typeof(InventoryLogic), "OnAfterTransfer").Invoke(logic, new object[] { results });
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Gravemoot juice: the inventory screen was not told ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }
}
