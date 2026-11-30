using System;
using System.Collections.Generic;
using System.Linq;
using SOTOR.AbilitySystem;
using SOTOR.Items;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Encounters;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.ObjectSystem;

namespace SOTOR.CampaignBehaviors
{

    public class SotorBarrowHoardBehavior : CampaignBehaviorBase
    {
        private const int PieceEvery = 50;
        private const int BasePieces = 1;
        private const float EpicChance = 1f / 3f;
        private const float LoreGearShare = 1f / 3f;

        private const int MinTier = 4;

        private MapEvent _raid;
        private string _barrowId;
        private int _dead;

        public override void RegisterEvents()
        {
            CampaignEvents.MapEventStarted.AddNonSerializedListener(this, OnMapEventStarted);
            CampaignEvents.OnPlayerBattleEndEvent.AddNonSerializedListener(this, OnPlayerBattleEnded);
        }

        public override void SyncData(IDataStore dataStore) { }

        private void OnMapEventStarted(MapEvent mapEvent, PartyBase attacker, PartyBase defender)
        {
            try
            {
                if (mapEvent == null || !mapEvent.IsPlayerMapEvent) return;
                Settlement s = mapEvent.MapEventSettlement ?? Settlement.CurrentSettlement;
                if (s == null || !s.IsHideout || !SotorRestlessCryptBehavior.IsCrypt(s))
                {
                    _raid = null;
                    return;
                }
                var enemy = mapEvent.GetMapEventSide(mapEvent.PlayerSide == BattleSideEnum.Attacker ? BattleSideEnum.Defender : BattleSideEnum.Attacker);
                int men = 0;
                if (enemy != null)
                {
                    foreach (var party in enemy.Parties)
                    {
                        men += party?.Party?.MemberRoster?.TotalManCount ?? 0;
                    }
                }
                _raid = mapEvent;
                _barrowId = s.StringId;
                _dead = men;
            }
            catch (Exception ex)
            {
                _raid = null;
                SotorLog.Warn($"Barrow hoard: raid snapshot failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void OnPlayerBattleEnded(MapEvent mapEvent)
        {
            try
            {
                if (_raid == null || mapEvent != _raid) return;
                if (!SotorSettings.EnableEnchanting || !SotorSettings.EnableMagicItemLoot) return;
                if (!mapEvent.HasWinner || mapEvent.PlayerSide != mapEvent.WinningSide) return;
                var roster = PlayerEncounter.Current?.RosterToReceiveLootItems ?? PartyBase.MainParty.ItemRoster;
                if (roster == null) return;

                var found = new List<string>();

                bool claim = SotorMythicHooks.IsSanctumClaimFight(mapEvent);
                int scale = claim ? (int)(_dead * SotorMythicHooks.SanctumClaimHoardShare) : _dead;
                int pieces = BasePieces + scale / PieceEvery;
                var gearPool = BaseGearPool();
                var lorePool = LoreGearPool();
                for (int i = 0; i < pieces; i++)
                {
                    bool lore = lorePool.Count > 0 && (gearPool.Count == 0 || MBRandom.RandomFloat < LoreGearShare);
                    int count = MBRandom.RandomFloat < EpicChance ? 3 : 2;
                    ItemObject piece;
                    if (lore)
                    {
                        var pick = lorePool[MBRandom.RandomInt(lorePool.Count)];
                        piece = Mint(pick.Key, count, pick.Value);
                    }
                    else
                    {
                        if (gearPool.Count == 0) break;
                        piece = Mint(gearPool[MBRandom.RandomInt(gearPool.Count)], count, null);
                    }
                    if (piece == null) continue;
                    roster.AddToCounts(piece, 1);
                    found.Add(piece.Name.ToString());
                }

                Give(roster, SotorIngredientType.AmberCrystal, 2 + scale / 35, found);
                Give(roster, SotorIngredientType.WarpstoneDust, 1 + scale / 50, found);
                Give(roster, SotorIngredientType.DragonBlood, scale >= 75 ? 1 : 0, found);

                SotorLog.Info($"Barrow hoard: the raid on {_barrowId} ({_dead} dead met{(claim ? $", the Sanctum's claim: paid as {scale}" : "")}) yields [{string.Join(", ", found)}].");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Barrow hoard failed ({ex.GetType().Name}): {ex.Message}");
            }
            finally
            {
                _raid = null;
            }
        }

        public static ItemObject MintRandomPiece(int traits = 0)
        {
            var gearPool = BaseGearPool();
            var lorePool = LoreGearPool();
            bool lore = lorePool.Count > 0 && (gearPool.Count == 0 || MBRandom.RandomFloat < LoreGearShare);
            int count = traits > 0 ? traits : (MBRandom.RandomFloat < EpicChance ? 3 : 2);
            if (lore)
            {
                var pick = lorePool[MBRandom.RandomInt(lorePool.Count)];
                return Mint(pick.Key, count, pick.Value);
            }
            if (gearPool.Count == 0) return null;
            return Mint(gearPool[MBRandom.RandomInt(gearPool.Count)], count, null);
        }

        private static List<ItemObject> BaseGearPool()
        {
            var enchanting = SotorEnchantingBehavior.Instance;
            var traits = SotorItemTraitManager.CraftableTraits;
            return MBObjectManager.Instance.GetObjectTypeList<ItemObject>()
                .Where(i => i != null && !i.NotMerchandise && !i.IsCraftedByPlayer
                            && (i.HasArmorComponent || i.HasWeaponComponent)
                            && i.ItemType != ItemObject.ItemTypeEnum.Banner
                            && i.ItemType != ItemObject.ItemTypeEnum.HorseHarness
                            && (int)i.Tier >= MinTier
                            && (enchanting == null || !enchanting.EnchantedItems.ContainsKey(i))
                            && traits.Any(t => t.IsValidForItem(i)))
                .ToList();
        }

        private static List<KeyValuePair<ItemObject, string>> LoreGearPool()
        {
            var traits = SotorItemTraitManager.CraftableTraits;
            var seen = new HashSet<string>();
            var pool = new List<KeyValuePair<ItemObject, string>>();
            foreach (string lore in SotorLores.AllShownLores)
            {
                foreach (string id in SotorWizardWardrobeBehavior.LoreGear(lore))
                {
                    if (!seen.Add(id)) continue;
                    var item = MBObjectManager.Instance.GetObject<ItemObject>(id);
                    if (item != null && traits.Any(t => t.IsValidForItem(item))) pool.Add(new KeyValuePair<ItemObject, string>(item, lore));
                }
            }
            return pool;
        }

        private static ItemObject Mint(ItemObject baseItem, int count, string lore)
        {
            var fitting = SotorItemTraitManager.CraftableTraits.Where(t => t.IsValidForItem(baseItem)).ToList();
            var picked = SotorTraitAffinity.PickSet(fitting, count, _ => MBRandom.RandomFloat, baseItem, lore);
            if (picked.Count == 0) return null;
            var piece = SotorEnchantmentHelper.CreateEnchantedItem(baseItem, picked);
            if (piece != null)
            {
                var described = picked.Select(id => id + " " + SotorTraitAffinity.Describe(SotorItemTraitManager.GetTrait(id)));
                SotorLog.Info($"Barrow hoard: '{piece.Name}' [{string.Join(", ", described)}] (value {piece.Value}).");
            }
            return piece;
        }

        private static void Give(ItemRoster roster, SotorIngredientType type, int amount, List<string> found)
        {
            if (amount <= 0) return;
            var item = SotorEnchantingIngredients.GetItem(type);
            if (item == null) return;
            roster.AddToCounts(item, amount);
            found.Add($"{amount}x {item.Name}");
        }
    }
}
