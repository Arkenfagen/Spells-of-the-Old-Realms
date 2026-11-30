using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Helpers;
using SOTOR.AbilitySystem.Missions;
using TaleWorlds.CampaignSystem;
using TaleWorlds.CampaignSystem.Actions;
using TaleWorlds.CampaignSystem.Encounters;
using TaleWorlds.CampaignSystem.GameMenus;
using TaleWorlds.CampaignSystem.MapEvents;
using TaleWorlds.CampaignSystem.Party;
using TaleWorlds.CampaignSystem.Party.PartyComponents;
using TaleWorlds.CampaignSystem.Roster;
using TaleWorlds.CampaignSystem.Settlements;
using TaleWorlds.Core;
using TaleWorlds.Library;
using TaleWorlds.Localization;
using TaleWorlds.ObjectSystem;

namespace SOTOR.CampaignBehaviors
{

    public static class SotorBloodKeepAttackPatch
    {
        private static bool _hooked;

        public static void Ensure()
        {
            if (_hooked) return;
            try
            {
                var harmony = SubModule.HarmonyInstance;
                if (harmony == null) return;
                MethodInfo target = AccessTools.Method(typeof(MenuHelper), "EncounterAttackConsequence");
                if (target == null)
                {
                    SotorLog.Warn("Blood Keep: MenuHelper.EncounterAttackConsequence not found; a second assault would be a field battle.");
                    return;
                }
                harmony.Patch(target, prefix: new HarmonyMethod(typeof(SotorBloodKeepAttackPatch).GetMethod(nameof(Prefix), BindingFlags.Static | BindingFlags.NonPublic)));
                _hooked = true;
                SotorLog.Info("Blood Keep: hooked MenuHelper.EncounterAttackConsequence (the assault's next attack is the siege again).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: the attack hook failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static bool Prefix()
        {
            try
            {
                MapEvent battle = PlayerEncounter.Battle;
                if (battle == null || SotorBloodKeep.B?.IsAssault(battle) != true) return true;
                SotorLog.Info("Blood Keep: the assault goes on; the siege again.");
                return SotorBloodKeepSiege.Open() == null;
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: the next assault could not open the siege ({ex.GetType().Name}): {ex.Message}");
                return true;
            }
        }
    }

    public static class SotorBloodKeep
    {
        public const string ClanId = "sotor_silver_hammer";
        public const string MenuId = "sotor_bk_menu", WaitMenuId = "sotor_bk_wait", WaitDarkMenuId = "sotor_bk_wait_dark_menu";

        internal static SotorBloodKeepBehavior B => Campaign.Current?.GetCampaignBehavior<SotorBloodKeepBehavior>();

        public static void Mark() => B?.Mark();

        public static Settlement Keep => B?.KeepSettlement;

        public static bool IsBloodKeep(Settlement s) => s != null && B != null && !string.IsNullOrEmpty(B.KeepId) && s.StringId == B.KeepId;

        public static bool HalderBeaten => B?.Beaten == true;

        public static bool IsOurs(Settlement s) => IsBloodKeep(s) && HalderBeaten;

        public static bool CeremonyOver => B?.CeremonyOver == true;

        public static bool IsDusk
        {
            get
            {
                float h = CampaignTime.Now.CurrentHourInDay;
                return h >= 17f && h < 22.5f;
            }
        }

        public const string Smith = "smith", Merchant = "merchant", Steward = "steward";

        public static Hero Notable(string role) => B?.NotableHero(role);

        public static Hero RowanHero
        {
            get
            {
                try
                {
                    Type t = typeof(SotorBloodKeep).Assembly.GetType("SOTOR.CampaignBehaviors.SotorHunterHideout");
                    if (t == null) return null;
                    PropertyInfo p = t.GetProperty("RowanHero", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    if (p != null) return p.GetValue(null) as Hero;
                    FieldInfo f = t.GetField("RowanHero", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                    return f?.GetValue(null) as Hero;
                }
                catch
                {
                    return null;
                }
            }
        }

        public static bool RowanJoined => SotorBloodPath.Get(SotorBloodPath.KRowanFate) == SotorBloodPath.RowanJoined;

        public static bool HalderTurned => SotorBloodPath.Flag(SotorBloodPath.KHalderTurned);

        public static void OnHalderBeaten() => B?.OnHalderBeaten();

        public static void OnHalderWon() => B?.OnHalderLost();

        public static void EndCeremony() => B?.SetCeremonyOver();

        internal static readonly (EquipmentIndex Slot, string Id)[] KnightSet =
        {
            (EquipmentIndex.Head, "sotor_vc_head_helm_blood_knight_001"),
            (EquipmentIndex.Body, "sotor_vc_body_armor_blood_knight_001"),
            (EquipmentIndex.Cape, "sotor_vc_shoulder_pauldron_blood_knight_001"),
            (EquipmentIndex.Gloves, "sotor_vc_arm_gauntlet_blood_knight_001"),

            (EquipmentIndex.Leg, "sotor_vc_leg_boots_red_duke"),
        };

        public static void GiveKnightArmor()
        {
            try
            {
                ItemRoster baggage = MobileParty.MainParty?.ItemRoster;
                if (baggage == null) return;
                int given = 0;
                foreach (var (slot, id) in KnightSet)
                {
                    ItemObject item = MBObjectManager.Instance.GetObject<ItemObject>(id);
                    if (item == null)
                    {
                        SotorLog.Warn($"Blood Keep: the knighting's {id} is missing; that piece is not given.");
                        continue;
                    }
                    baggage.AddToCounts(item, 1);
                    given++;
                }
                InformationManager.DisplayMessage(new InformationMessage(SotorText.Rendered("sotor_vp2_bk_armor_given"), Colors.Magenta));
                SotorLog.Info($"Blood Keep: the knighting's armor given ({given} piece(s) to the baggage; your equipment untouched).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: the knighting's armor failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static readonly string[] ArmoryStock =
        {
            "sotor_vc_head_helm_blood_knight_001", "sotor_vc_head_helm_blood_knight_002", "sotor_vc_body_armor_blood_knight_001",
            "sotor_vc_shoulder_pauldron_blood_knight_001", "sotor_vc_shoulder_pauldron_blood_knight_002", "sotor_vc_arm_gauntlet_blood_knight_001",
            "sotor_vc_leg_boots_red_duke",
            "sotor_vc_head_helm_dh_templar_001", "sotor_vc_body_breastplate_dh_templar_001", "sotor_vc_shoulder_pauldron_dh_templar_001",
            "sotor_vc_arm_gauntlet_dh_templar_001", "sotor_vc_leg_boots_vc_dh_templar_001",
            "sotor_vc_weapon_sword_vampire_001", "sotor_vc_weapon_sword_vampire_002", "sotor_vc_weapon_sword_vampire_003",
            "sotor_vc_weapon_sword_vampire_004", "sotor_vc_weapon_sword_vampire_006", "sotor_vc_weapon_sword_vampire_009",
            "sotor_vc_weapon_thaxe_vampire_001", "sotor_vc_weapon_thaxe_vampire_002", "sotor_vc_weapon_thmace_vampire_001",
            "sotor_vc_weapon_thsword_vampire_001", "sotor_vc_weapon_shield_vampire_006", "sotor_vc_weapon_shield_vampire_008",
            "sotor_vc_weapon_shield_vampire_009", "sotor_vc_weapon_shield_vampire_010", "sotor_vc_mount_nightmare_001",

            "sotor_vc_head_helm_blood_dragon_knight_001", "sotor_vc_body_armor_blood_dragon_knight_001",
            "sotor_vc_shoulder_pauldron_blood_dragon_knight_001", "sotor_vc_arm_gauntlet_blood_dragon_knight_001",
            "sotor_vc_leg_boots_blood_dragon_knight_001",
            "sotor_countess_hair_helm", "sotor_vc_body_armor_vampire_lord_001", "sotor_vc_shoulder_pauldron_vampire_lord_001",
            "sotor_vc_arm_gauntlet_vampire_lord_001", "sotor_vc_leg_boots_vampire_lord_001",
        };

        public static void OpenArmory()
        {
            try
            {
                Settlement s = Settlement.CurrentSettlement;
                if (s?.SettlementComponent == null)
                {
                    SotorLog.Warn("Blood Keep: the armory needs the keep's settlement; not opened.");
                    return;
                }
                var roster = new ItemRoster();
                foreach (string id in ArmoryStock)
                {
                    ItemObject item = MBObjectManager.Instance.GetObject<ItemObject>(id);
                    if (item != null) roster.AddToCounts(item, 2);
                }
                B?.TopUpPurse(s.SettlementComponent);
                InventoryScreenHelper.OpenScreenAsTrade(roster, s.SettlementComponent, InventoryScreenHelper.InventoryCategoryType.None,
                    RefreshPartyAgents);
                SotorLog.Info($"Blood Keep: the armory opened ({roster.Count} kind(s)).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: the armory failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        public static void OpenMerchant() => B?.OpenMerchant();

        internal const int KeepPurse = 50000;

        internal static void RefreshPartyAgents()
        {
            try
            {
                TaleWorlds.MountAndBlade.Mission m = TaleWorlds.MountAndBlade.Mission.Current;
                if (m == null) return;
                foreach (TaleWorlds.MountAndBlade.Agent a in m.Agents)
                {
                    if (!(a.Character is CharacterObject c) || !a.IsHuman || !c.IsHero || c.HeroObject?.PartyBelongedTo != MobileParty.MainParty) continue;
                    bool civilian = m.DoesMissionRequireCivilianEquipment || a.SpawnEquipment?.IsCivilian == true;
                    a.UpdateSpawnEquipmentAndRefreshVisuals(civilian ? c.FirstCivilianEquipment : c.FirstBattleEquipment);
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: refreshing the party's looks after a trade failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal const int MerchantJuiceMin = 3, MerchantJuiceMax = 7;
        internal const int MerchantMeatMin = 40, MerchantMeatMax = 60;

        internal static bool IsKindred(CharacterObject c) =>
            c != null && !c.IsHero && c.StringId != null && (c.StringId.StartsWith("sotor_vampire_", StringComparison.Ordinal)
                                                             || c.StringId.StartsWith("sotor_blood_", StringComparison.Ordinal));

        private static Action _pendingOpen;
        private static int _pendingTries;

        internal static void OpenAfterThisMission(Action open)
        {
            _pendingOpen = open;
            _pendingTries = 0;
            SotorNextFrame.Run(TryOpenPending);
        }

        private static void TryOpenPending()
        {
            Action open = _pendingOpen;
            if (open == null) return;
            bool ready = TaleWorlds.MountAndBlade.Mission.Current == null && Campaign.Current?.CurrentMenuContext != null
                         && Game.Current?.GameStateManager?.ActiveState is TaleWorlds.CampaignSystem.GameState.MapState;
            if (!ready)
            {
                if (++_pendingTries < 1200) SotorNextFrame.Run(TryOpenPending);
                else
                {
                    _pendingOpen = null;
                    SotorLog.Warn("Blood Keep: the next visit never found the menu; enter the keep again from its menu.");
                }
                return;
            }
            _pendingOpen = null;
            try
            {
                open();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: the next visit failed to open ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }

    public static class SotorBloodKeepConsole
    {
        [TaleWorlds.Library.CommandLineFunctionality.CommandLineArgumentFunction("blood_keep", "sotor")]
        public static string Run(List<string> args)
        {
            if (!TaleWorlds.CampaignSystem.CampaignCheats.CheckCheatUsage(ref TaleWorlds.CampaignSystem.CampaignCheats.ErrorType))
                return TaleWorlds.CampaignSystem.CampaignCheats.ErrorType;
            var b = SotorBloodKeep.B;
            if (b == null) return "Load a campaign first.";
            string cmd = args != null && args.Count > 0 ? args[0].ToLowerInvariant() : "status";
            switch (cmd)
            {
                case "mark":
                    if (SotorBloodPath.Step < SotorBloodPath.Reconvened) SotorBloodPath.SetStep(SotorBloodPath.Reconvened);
                    b.Mark();
                    return "Marked: " + (b.KeepSettlement?.Name?.ToString() ?? "nothing (see the log)");
                case "siege_won":
                    SotorBloodPath.SetStep(SotorBloodPath.SiegeWon);
                    return "Step " + SotorBloodPath.Step + ": the siege counts as won.";
                case "beaten":
                    b.OnHalderBeaten();
                    return "The Arch Lector counts as beaten; the keep is the player's. Step " + SotorBloodPath.Step + ".";
                case "step":
                    if (args.Count > 1 && int.TryParse(args[1], out int step))
                    {
                        SotorBloodPath.Set(SotorBloodPath.KStep, step);
                        return "Step set to " + step + ".";
                    }
                    return "Usage: sotor.blood_keep step <number>";
                case "fight":
                    SotorBloodKeepMission.Open(SotorBloodKeepMission.Visit.Fight);
                    return "The Arch Lector's fight.";

                case "royal":
                    SotorBloodPath.SetFlag(SotorBloodPath.KRoyalDone, !SotorBloodPath.Flag(SotorBloodPath.KRoyalDone));
                    return "Royal stage done: " + SotorBloodPath.Flag(SotorBloodPath.KRoyalDone) + " (Avatar of Death).";
                case "grandmaster":
                    SotorBloodPath.SetFlag(SotorBloodPath.KGrandMaster, !SotorBloodPath.Flag(SotorBloodPath.KGrandMaster));
                    return "Grand Master: " + SotorBloodPath.Flag(SotorBloodPath.KGrandMaster) + " (Doom Rider, two power slots).";
                case "enter":
                    SotorBloodKeepMission.Visit v = SotorBloodKeepMission.EntryVisit();
                    if (args.Count > 1 && Enum.TryParse(args[1], true, out SotorBloodKeepMission.Visit forced)) v = forced;
                    SotorBloodKeepMission.Open(v);
                    return "The keep, the " + v + " visit.";
                default:
                    return $"Blood Keep: {(b.KeepSettlement?.Name?.ToString() ?? "not marked")} ({b.KeepId ?? "-"}), step {SotorBloodPath.Step}, "
                           + $"beaten {b.Beaten}, evening over {b.CeremonyOver}, hunters {b.Host?.MemberRoster.TotalManCount ?? 0}, "
                           + $"tradesmen bits {SotorBloodPath.Get(SotorBloodPath.KNotables)}. Commands: status, mark, siege_won, beaten, step N, fight, enter [Arrival|Walk|Knighting], royal, grandmaster.";
            }
        }
    }

    public class SotorBloodKeepBehavior : CampaignBehaviorBase
    {

        private string _keepId;
        private string _originalCulture;
        private string _hostId;
        private string _garrison;
        private string _lent;
        private string _elderHostId;
        private string _notables;
        private string _poachTried;
        private bool _beaten;
        private bool _ceremonyOver;
        private bool _siegeOn;
        private string _merchantStock;
        private int _merchantWeek = -1;
        private ItemRoster _merchantRoster;

        internal string KeepId => _keepId;
        internal bool Beaten => _beaten;
        internal bool CeremonyOver => _ceremonyOver;

        internal Settlement KeepSettlement => string.IsNullOrEmpty(_keepId) ? null : Settlement.Find(_keepId);

        private static Clan HunterClan => Clan.All.FirstOrDefault(c => c.StringId == SotorBloodKeep.ClanId);

        public override void RegisterEvents()
        {
            CampaignEvents.OnSessionLaunchedEvent.AddNonSerializedListener(this, OnSessionLaunched);
            CampaignEvents.HourlyTickEvent.AddNonSerializedListener(this, Hourly);

            CampaignEvents.TickEvent.AddNonSerializedListener(this, dt => SotorBloodKeepMapModel.Tick(string.IsNullOrEmpty(_keepId) ? null : KeepSettlement));
            CampaignEvents.DailyTickEvent.AddNonSerializedListener(this, Daily);

            CampaignEvents.OnSettlementLeftEvent.AddNonSerializedListener(this, (party, settlement) =>
            {
                if (party == MobileParty.MainParty) SendServantsAway("you left " + settlement?.StringId);
            });
            CampaignEvents.WeeklyTickEvent.AddNonSerializedListener(this, Weekly);
            CampaignEvents.GameMenuOpened.AddNonSerializedListener(this, OnGameMenuOpened);
            CampaignEvents.OnPlayerBattleEndEvent.AddNonSerializedListener(this, OnPlayerBattleEnd);

            CampaignEvents.OnHideoutDeactivatedEvent.AddNonSerializedListener(this, h =>
            {
                if (h != null && SotorBloodKeep.IsBloodKeep(h)) KeepShown();
            });
        }

        public override void SyncData(IDataStore dataStore)
        {
            dataStore.SyncData("sotor_bk_keep", ref _keepId);
            dataStore.SyncData("sotor_bk_culture", ref _originalCulture);
            dataStore.SyncData("sotor_bk_host", ref _hostId);
            dataStore.SyncData("sotor_bk_garrison", ref _garrison);
            dataStore.SyncData("sotor_bk_lent", ref _lent);
            dataStore.SyncData("sotor_bk_elder_host", ref _elderHostId);
            dataStore.SyncData("sotor_bk_notables", ref _notables);
            dataStore.SyncData("sotor_bk_poach_tried", ref _poachTried);
            dataStore.SyncData("sotor_bk_beaten", ref _beaten);
            dataStore.SyncData("sotor_bk_ceremony_over", ref _ceremonyOver);
            if (dataStore.IsSaving && _merchantRoster != null) _merchantStock = WriteStock(_merchantRoster);
            dataStore.SyncData("sotor_bk_merchant_stock", ref _merchantStock);
            dataStore.SyncData("sotor_bk_merchant_week", ref _merchantWeek);
            dataStore.SyncData("sotor_bk_purse_week", ref _purseWeek);
            dataStore.SyncData("sotor_bk_stock_version", ref _stockVersion);
            if (dataStore.IsLoading) _merchantRoster = null;
        }

        private int _purseWeek = -1;

        private const int StockVersion = 3;
        private int _stockVersion;

        internal void TopUpPurse(SettlementComponent purse)
        {
            if (purse == null) return;
            int week = (int)CampaignTime.Now.ToWeeks;
            if (week == _purseWeek) return;
            _purseWeek = week;
            if (purse.Gold < SotorBloodKeep.KeepPurse) purse.ChangeGold(SotorBloodKeep.KeepPurse - purse.Gold);
            SotorLog.Info($"Blood Keep: the keep's purse topped up for week {week} ({purse.Gold} gold).");
        }

        internal void OpenMerchant()
        {
            try
            {
                Settlement s = Settlement.CurrentSettlement ?? KeepSettlement;
                if (s?.SettlementComponent == null)
                {
                    SotorLog.Warn("Blood Keep: the merchant needs the keep's settlement; his wares not opened.");
                    return;
                }
                int week = (int)CampaignTime.Now.ToWeeks;
                if (_merchantRoster == null) _merchantRoster = ReadStock(_merchantStock);
                if (week != _merchantWeek || string.IsNullOrEmpty(_merchantStock) && _merchantRoster.Count == 0 || _stockVersion < StockVersion)
                {
                    _stockVersion = StockVersion;
                    _merchantRoster = Restock(out string from);
                    _merchantWeek = week;
                    _merchantStock = WriteStock(_merchantRoster);
                    SotorLog.Info($"Blood Keep: the merchant restocked for week {week} ({_merchantRoster.Count} kind(s), the goods from {from}).");
                }
                ItemRoster roster = _merchantRoster;
                TopUpPurse(s.SettlementComponent);
                InventoryScreenHelper.OpenScreenAsTrade(roster, s.SettlementComponent, InventoryScreenHelper.InventoryCategoryType.None,
                    () =>
                    {
                        _merchantStock = WriteStock(roster);
                        SotorBloodKeep.RefreshPartyAgents();
                    });
                SotorLog.Info($"Blood Keep: the merchant's wares opened ({roster.Count} kind(s)).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: the merchant's wares failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private ItemRoster Restock(out string from)
        {
            var roster = new ItemRoster();
            Settlement keep = KeepSettlement;
            Settlement town = null;
            try
            {
                Vec2 at = keep != null ? keep.GetPosition2D : Vec2.Zero;
                town = Settlement.All.Where(t => t != null && t.IsTown && t.ItemRoster != null)
                    .OrderBy(t => keep == null ? 0f : t.GetPosition2D.DistanceSquared(at)).FirstOrDefault();
            }
            catch { }
            int goods = 0;
            if (town != null)
            {
                foreach (ItemRosterElement e in town.ItemRoster)
                {
                    ItemObject item = e.EquipmentElement.Item;
                    if (item == null || e.Amount <= 0 || !IsGeneralGood(item)) continue;
                    int cap = item.IsAnimal ? 4 : 30;
                    roster.AddToCounts(item, Math.Max(1, Math.Min(cap, (e.Amount + 1) / 2)));
                    goods++;
                }
            }
            from = town != null ? town.Name?.ToString() : "nowhere";
            if (goods == 0)
            {

                from = "the item list";
                foreach (ItemObject item in MBObjectManager.Instance.GetObjectTypeList<ItemObject>())
                {
                    if (item == null || item.NotMerchandise || !IsGeneralGood(item) || item.IsAnimal || MBRandom.RandomFloat > 0.6f) continue;
                    int n = MBMath.ClampInt((int)(1000f / Math.Max(1, item.Value)), 2, 25);
                    roster.AddToCounts(item, n);
                }
            }

            if (SOTOR.SotorSettings.EnableEnchantShopMaterials)
            {
                try
                {
                    var entries = SOTOR.Items.SotorEnchantingIngredients.AllTypes
                        .Where(t => t != SOTOR.Items.SotorIngredientType.DragonBlood)
                        .Select(t => new SOTOR.Items.SotorEnchantStock.IngredientEntry
                        {
                            Type = t, Rarity = SOTOR.Items.SotorEnchantStock.RarityOf(t), LoreUse = 0, IsLoreStaple = false,
                        }).ToList();
                    var counts = SOTOR.Items.SotorEnchantStock.IngredientStockFor("sotor_bk_victualler_" + MBRandom.RandomInt(int.MaxValue),
                        KeepId ?? "keep", (int)CampaignTime.Now.ToWeeks, SOTOR.Items.SotorBookShelf.MidProsperity, entries);
                    foreach (var pair in counts)
                    {
                        if (pair.Key == SOTOR.Items.SotorIngredientType.DragonBlood) continue;
                        ItemObject item = SOTOR.Items.SotorEnchantingIngredients.GetItem(pair.Key);
                        if (item != null && pair.Value > 0) roster.AddToCounts(item, pair.Value);
                    }
                }
                catch (Exception ex) { SotorLog.Warn($"Blood Keep: the victualler's enchanting supplies failed ({ex.GetType().Name}): {ex.Message}"); }
            }
            try
            {
                List<ItemObject> meats = MBObjectManager.Instance.GetObjectTypeList<ItemObject>()
                    .Where(i => i != null && !i.NotMerchandise && i.ItemCategory == DefaultItemCategories.Meat).ToList();
                if (meats.Count > 0)
                {
                    int total = MBRandom.RandomInt(SotorBloodKeep.MerchantMeatMin, SotorBloodKeep.MerchantMeatMax + 1);
                    roster.AddToCounts(meats[MBRandom.RandomInt(meats.Count)], total);
                }
                else SotorLog.Warn("Blood Keep: no meat goods in the game for the victualler.");
            }
            catch (Exception ex) { SotorLog.Warn($"Blood Keep: the victualler's meat failed ({ex.GetType().Name}): {ex.Message}"); }
            ItemObject juice = MBObjectManager.Instance.GetObject<ItemObject>(SotorGravemootJuice.ItemId);
            if (juice != null) roster.AddToCounts(juice, MBRandom.RandomInt(SotorBloodKeep.MerchantJuiceMin, SotorBloodKeep.MerchantJuiceMax + 1));
            else SotorLog.Warn("Blood Keep: no juice item (" + SotorGravemootJuice.ItemId + ") for the merchant.");
            return roster;
        }

        private static bool IsGeneralGood(ItemObject item) =>
            item.ItemCategory != null && (item.IsTradeGood || item.IsFood || item.IsAnimal) && !item.HasWeaponComponent && !item.HasArmorComponent;

        private static string WriteStock(ItemRoster roster)
        {
            var parts = new List<string>();
            foreach (ItemRosterElement e in roster)
            {
                ItemObject item = e.EquipmentElement.Item;
                if (item == null || e.Amount <= 0) continue;
                string mod = e.EquipmentElement.ItemModifier?.StringId;
                parts.Add(item.StringId + (string.IsNullOrEmpty(mod) ? "" : "|" + mod) + ":" + e.Amount);
            }
            return string.Join(";", parts);
        }

        private static ItemRoster ReadStock(string text)
        {
            var roster = new ItemRoster();
            if (string.IsNullOrEmpty(text)) return roster;
            foreach (string part in text.Split(';'))
            {
                int colon = part.LastIndexOf(':');
                if (colon <= 0 || !int.TryParse(part.Substring(colon + 1), out int n) || n <= 0) continue;
                string[] idMod = part.Substring(0, colon).Split('|');
                ItemObject item = MBObjectManager.Instance.GetObject<ItemObject>(idMod[0]);
                if (item == null) continue;
                ItemModifier mod = idMod.Length > 1 ? MBObjectManager.Instance.GetObject<ItemModifier>(idMod[1]) : null;
                roster.AddToCounts(new EquipmentElement(item, mod), n);
            }
            return roster;
        }

        private void OnSessionLaunched(CampaignGameStarter starter)
        {
            AddMenus(starter);
            SotorBloodKeepAttackPatch.Ensure();

            SotorBloodKeepUpgradeLock.Ensure();
            SotorBloodKnightUpgrade.EnsureSurvival();
            try
            {
                Settlement s = KeepSettlement;
                if (s != null)
                {

                    ApplyCulture(s, "the session began");
                    KeepShown();
                }

                if (!string.IsNullOrEmpty(_lent)) ReturnLent("a session began with kindred still lent");
                RemoveElderHost("a session began with it still out");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: the session's setup failed ({ex.GetType().Name}): {ex.Message}");
            }

            SendServantsAway("the session began", turnOnly: true);

            SotorBloodPathDialogs.SignOffCountessPractice("the session began");
        }

        internal void Mark()
        {
            try
            {
                Settlement s = KeepSettlement;
                if (s == null)
                {
                    s = PickHideout();
                    if (s == null)
                    {
                        SotorLog.Warn("Blood Keep: no hideout could be made the Blood Keep (all taken, someone inside, or none at all).");
                        return;
                    }
                    Claim(s);
                }
                MobileParty host = EnsureHost(s, HostSize);
                KeepShown();
                SotorBloodPathFlow.Notice("sotor_vp2_bk_marked");
                SotorLog.Info($"Blood Keep: {s.Name} ({s.StringId}) is the Blood Keep, held by the Silver Hammer "
                              + $"({host?.MemberRoster.TotalManCount ?? 0} men).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: marking failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private const float MinDistance = 40f, BandMin = 60f, BandMax = 240f, TargetDistance = 120f;

        private const float WeddingFrom = 22f, WeddingUntil = 5f;

        private Settlement PickHideout()
        {
            var main = MobileParty.MainParty;
            if (main == null) return null;
            var candidates = new List<(Settlement s, float d, bool empty)>();
            foreach (Hideout h in Hideout.All)
            {
                Settlement s = h?.Settlement;
                if (s == null || !CanTake(s, out bool occupied)) continue;
                float d = s.Position.Distance(main.Position);
                candidates.Add((s, d, !occupied));
            }
            if (candidates.Count == 0) return null;
            IEnumerable<(Settlement s, float d, bool empty)> pool = candidates.Where(c => c.empty).ToList();
            if (!pool.Any()) pool = candidates;
            var band = pool.Where(c => c.d >= BandMin && c.d <= BandMax).ToList();
            if (band.Count > 0) return band.OrderBy(c => Math.Abs(c.d - TargetDistance)).First().s;
            var far = pool.Where(c => c.d >= MinDistance).OrderBy(c => c.d).ToList();
            if (far.Count > 0) return far.First().s;
            return pool.OrderByDescending(c => c.d).First().s;
        }

        private static bool CanTake(Settlement s, out bool occupied)
        {
            occupied = false;
            if (s == null || !s.IsHideout || s.Hideout == null) return false;
            if (SotorMythicMenus.IsSanctum(s) || SotorRestlessCryptBehavior.IsCrypt(s) || IsFourberieBase(s) || IsHunterHideout(s)) return false;
            if (MobileParty.MainParty?.CurrentSettlement == s) return false;
            foreach (MobileParty p in s.Parties)
            {
                if (p == MobileParty.MainParty || p.IsCurrentlyUsedByAQuest) return false;
                if (p.ActualClan?.StringId == SotorBloodKeep.ClanId) return false;
                if (p.IsBandit || p.IsBanditBossParty) occupied = true;
                else return false;
            }
            return true;
        }

        private static bool IsHunterHideout(Settlement s)
        {
            try
            {
                Type t = typeof(SotorBloodKeepBehavior).Assembly.GetType("SOTOR.CampaignBehaviors.SotorHunterHideout");
                const BindingFlags any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
                MethodInfo m = t?.GetMethod("IsHunterHideout", any, null, new[] { typeof(Settlement) }, null)
                               ?? t?.GetMethod("IsHeld", any, null, new[] { typeof(Settlement) }, null);
                return m != null && m.Invoke(null, new object[] { s }) is bool b && b;
            }
            catch
            {
                return false;
            }
        }

        private static FieldInfo _crimeBaseField;
        private static bool _crimeBaseLooked;

        private static bool IsFourberieBase(Settlement s)
        {
            try
            {
                if (!_crimeBaseLooked)
                {
                    _crimeBaseLooked = true;
                    Type t = AccessTools.TypeByName("Fourberie.FourberieBehavior");
                    _crimeBaseField = t?.GetField("_crimeBase", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                }
                return _crimeBaseField != null && ReferenceEquals(_crimeBaseField.GetValue(null), s);
            }
            catch
            {
                return true;
            }
        }

        private void Claim(Settlement s)
        {

            foreach (MobileParty p in s.Parties.ToList())
            {
                if (p != null && p.IsActive && (p.IsBandit || p.IsBanditBossParty) && p.MapEvent == null)
                {
                    SotorLog.Info($"Blood Keep: {p.Name} driven out of {s.Name}.");
                    DestroyPartyAction.Apply(null, p);
                }
            }
            _keepId = s.StringId;
            _originalCulture = s.Culture?.StringId;
            ApplyCulture(s, "marked");
        }

        internal const string VampireCultureId = "sotor_vampires";

        private void ApplyCulture(Settlement s, string why)
        {
            if (s == null) return;
            string id = _beaten ? VampireCultureId : SotorHunterHideout.HunterCultureId;
            CultureObject c = MBObjectManager.Instance.GetObject<CultureObject>(id)
                              ?? MBObjectManager.Instance.GetObject<CultureObject>("neutral_culture");
            if (c == null || s.Culture == c) return;
            s.Culture = c;
            try { s.Party?.SetVisualAsDirty(); } catch { }
            SotorLog.Info($"Blood Keep: its culture is {c.StringId} ({why}).");
        }

        private const int HostSize = 1200;

        private static readonly (string Id, float Share)[] HostMix =
        {
            ("sotor_wh_inquisitor", 0.005f),
            ("sotor_wh_zealot", 0.175f), ("sotor_wh_templar", 0.14f), ("sotor_wh_warrior_priest", 0.10f),
            ("sotor_wh_flagellant", 0.10f), ("sotor_wh_prophet", 0.05f),
            ("sotor_wh_retinue", 0.13f), ("sotor_wh_retinue_hunter", 0.17f), ("sotor_wh_retinue_headhunter", 0.13f),
        };

        internal MobileParty Host
        {
            get
            {
                if (string.IsNullOrEmpty(_hostId)) return null;
                MobileParty p = MobileParty.All.FirstOrDefault(x => x != null && x.StringId == _hostId);
                return p != null && p.IsActive ? p : null;
            }
        }

        private MobileParty EnsureHost(Settlement s, int men)
        {
            Clan clan = HunterClan;
            if (s?.Hideout == null || clan == null)
            {
                SotorLog.Warn($"Blood Keep: no hunters made ({(clan == null ? "the clan " + SotorBloodKeep.ClanId + " is missing" : "no hideout")}).");
                return null;
            }
            MobileParty p = Host;
            if (p == null)
            {
                p = BanditPartyComponent.CreateBanditParty(clan.StringId + "_bk", clan, s.Hideout, false, clan.DefaultPartyTemplate, s.GatePosition);
                if (p == null) return null;
                p.MemberRoster.Clear();
                p.ActualClan = clan;
                p.Aggressiveness = 0f;
                _hostId = p.StringId;
                EnterSettlementAction.ApplyForParty(p, s);
                p.Ai.DisableAi();
            }
            int have = p.MemberRoster.TotalManCount;
            if (have < men)
            {
                int add = men - have;
                int given = 0;
                for (int i = 0; i < HostMix.Length; i++)
                {
                    CharacterObject troop = MBObjectManager.Instance.GetObject<CharacterObject>(HostMix[i].Id);
                    if (troop == null) continue;
                    int n = i == HostMix.Length - 1 ? add - given : (int)Math.Round(add * HostMix[i].Share);
                    if (n <= 0) continue;
                    p.MemberRoster.AddToCounts(troop, n);
                    given += n;
                }
                p.Party.SetVisualAsDirty();
            }
            return p;
        }

        internal void TrackKeepNow() => KeepShown();

        private void KeepShown()
        {
            try
            {
                Settlement s = KeepSettlement;
                if (s?.Hideout == null) return;
                if (!SotorGameCompat.IsHideoutSpotted(s)) SotorGameCompat.SpotHideout(s);
                if (!s.IsVisible) s.IsVisible = true;
                TextObject name = SotorText.GetObject("sotor_vp2_bk_name");
                if (s.Party != null && (TextObject.IsNullOrEmpty(s.Party.CustomName) || s.Party.CustomName.Value != name.Value))
                {
                    s.Party.SetCustomName(name);
                    s.Party.SetVisualAsDirty();
                }

                var tracker = Campaign.Current?.VisualTrackerManager;
                if (tracker != null)
                {

                    bool pending = (!_beaten && !SotorBloodPath.AtLeast(SotorBloodPath.SiegeWon))
                                   || (SotorBloodEnd.CountessNightOpen && SotorBloodPath.Flag(SotorBloodEnd.KBriefed));
                    if (pending && !tracker.CheckTracked(s)) tracker.RegisterObject(s);
                    else if (!pending && tracker.CheckTracked(s)) tracker.RemoveTrackedObject(s);
                }
            }
            catch
            {

            }
        }

        private bool _puppetsChecked;

        private void Hourly()
        {

            SendServantsAway("the hour turned");

            try { SotorBloodEnd.RetryOutsideTalk(); } catch (Exception ex) { SotorLog.Warn($"Blood Keep: the talk outside the city's retry failed ({ex.GetType().Name}): {ex.Message}"); }

            if (!_puppetsChecked) { _puppetsChecked = true; SotorBloodEnd.KeepPuppets(); }

            try { SotorBloodEnd.WitchingHourNotice(); } catch (Exception ex) { SotorLog.Warn($"Blood Keep: the witching hour's notice failed ({ex.GetType().Name}): {ex.Message}"); }
            try { SotorBloodEnd.StoryDeaths(); } catch (Exception ex) { SotorLog.Warn($"Blood Keep: the story's deaths failed ({ex.GetType().Name}): {ex.Message}"); }
            if (SotorBloodKeep.RowanJoined)
            {
                SOTOR.AbilitySystem.Missions.SotorBloodKeepMission.HelmToRowan();
                SOTOR.AbilitySystem.Missions.SotorBloodKeepMission.KnightToRowan();
            }

            try { SotorBloodEnd.MarryTheBride(); } catch (Exception ex) { SotorLog.Warn($"Blood Keep: the vows' retry failed ({ex.GetType().Name}): {ex.Message}"); }

            if (!string.IsNullOrEmpty(_elderHostId) && MobileParty.MainParty?.MapEvent == null) RemoveElderHost("left over after the assault");

            if (MobileParty.MainParty?.MapEvent == null) KeepLastHunters();
            if (string.IsNullOrEmpty(_keepId))
            {

                if (SotorBloodPath.AtLeast(SotorBloodPath.Reconvened) && !_beaten && !SotorBloodPath.AtLeast(SotorBloodPath.SiegeWon)) Mark();
                return;
            }
            KeepShown();
            LetPlayerGo();
            try
            {
                MobileParty host = Host;
                Settlement s = KeepSettlement;
                if (host == null || s == null) return;
                if (_beaten || SotorBloodPath.AtLeast(SotorBloodPath.SiegeWon))
                {

                    if (host.MapEvent == null && !IsPlayerHeldBy(host)) DestroyPartyAction.Apply(null, host);
                    return;
                }

                HuntersBackInside();
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: the hourly check failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void HuntersBackInside()
        {
            try
            {
                MobileParty host = Host;
                Settlement s = KeepSettlement;
                if (host == null || s == null || !host.IsActive || _beaten || SotorBloodPath.AtLeast(SotorBloodPath.SiegeWon)) return;
                if (host.CurrentSettlement == null && host.MapEvent == null && !IsPlayerHeldBy(host))
                {
                    EnterSettlementAction.ApplyForParty(host, s);
                    host.Ai.DisableAi();
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: the hunters could not go back inside ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void LetPlayerGo()
        {
            try
            {
                Hero me = Hero.MainHero;
                if (me == null || !me.IsPrisoner) return;
                MobileParty captor = me.PartyBelongedToAsPrisoner?.MobileParty;
                if (captor == null || captor.ActualClan?.StringId != SotorBloodKeep.ClanId) return;
                if (captor != Host && captor.HomeSettlement?.StringId != _keepId) return;
                EndCaptivityAction.ApplyByPeace(me, null);
                SotorLog.Info("Blood Keep: the keep's hunters took you; you were let go.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: letting the player go failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static bool IsPlayerHeldBy(MobileParty p) =>
            Hero.MainHero != null && Hero.MainHero.IsPrisoner && p.PrisonRoster != null && p.PrisonRoster.Contains(CharacterObject.PlayerCharacter);

        private void OnGameMenuOpened(MenuCallbackArgs args)
        {
            try
            {
                string id = args?.MenuContext?.GameMenu?.StringId;
                if (id == "hideout_place" && SotorBloodKeep.IsBloodKeep(Settlement.CurrentSettlement))
                {

                    SotorNextFrame.Run(() =>
                    {
                        try
                        {
                            if (Campaign.Current?.CurrentMenuContext?.GameMenu?.StringId == "hideout_place"
                                && SotorBloodKeep.IsBloodKeep(Settlement.CurrentSettlement))
                                GameMenu.SwitchToMenu(SotorBloodKeep.MenuId);
                        }
                        catch (Exception ex)
                        {
                            SotorLog.Warn($"Blood Keep: the keep's menu did not open ({ex.GetType().Name}): {ex.Message}");
                        }
                    });
                }
            }
            catch
            {

            }
        }

        private static bool Here => SotorBloodKeep.IsBloodKeep(Settlement.CurrentSettlement);

        private void AddMenus(CampaignGameStarter starter)
        {
            starter.AddGameMenu(SotorBloodKeep.MenuId, "{SOTOR_BK_MENU_TEXT}", args =>
            {
                string text = _beaten ? "sotor_vp2_bk_menu_ours"
                    : SotorBloodPath.AtLeast(SotorBloodPath.SiegeWon) ? "sotor_vp2_bk_menu_siege_won" : "sotor_vp2_bk_menu_held";
                TextObject body = SotorText.GetObject(text);

                if (text == "sotor_vp2_bk_menu_held")
                {
                    var both = new TextObject("{=!}{BODY}\n \n{CLAN}");
                    both.SetTextVariable("BODY", body);
                    both.SetTextVariable("CLAN", SotorText.GetObject("sotor_vp2_bk_menu_clan"));
                    body = both;
                }
                MBTextManager.SetTextVariable("SOTOR_BK_MENU_TEXT", body, false);
            }, GameMenu.MenuOverlayType.None);

            starter.AddGameMenuOption(SotorBloodKeep.MenuId, "sotor_bk_attack", SotorText.Rendered("sotor_vp2_bk_opt_attack"),
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.HostileAction;
                    if (!Here || _beaten || SotorBloodPath.AtLeast(SotorBloodPath.SiegeWon) || HunterClan == null) return false;
                    bool wounded = Hero.MainHero?.IsWounded == true;
                    return MenuHelper.SetOptionProperties(args, !wounded, wounded, SotorText.GetObject("sotor_vp2_bk_too_wounded"));
                },
                args => StartSiege(),
                false, 0, false);

            starter.AddGameMenuOption(SotorBloodKeep.MenuId, "sotor_bk_halder", SotorText.Rendered("sotor_vp2_bk_opt_halder"),
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.Mission;
                    if (!Here || _beaten || !SotorBloodPath.AtLeast(SotorBloodPath.SiegeWon)) return false;
                    bool wounded = Hero.MainHero?.IsWounded == true;
                    return MenuHelper.SetOptionProperties(args, !wounded, wounded, SotorText.GetObject("sotor_vp2_bk_too_wounded"));
                },

                args => SotorBloodKeepMission.PickCrew(args),
                false, 1, false);

            foreach (string menu in new[] { "town", "castle" })
                starter.AddGameMenuOption(menu, "sotor_rw_attend_" + menu, SotorText.Rendered("sotor_vp2_rw_opt_attend"),
                    args =>
                    {
                        args.optionLeaveType = GameMenuOption.LeaveType.Mission;
                        if (!SotorBloodPath.OnPath || SotorBloodPath.Step != SotorBloodPath.PlanHeard) return false;

                        if (SotorBloodPath.Flag(SotorBloodEnd.KExiled) || SotorBloodPath.Flag(SotorBloodEnd.KAgainstElder)) return false;

                        Settlement here = Settlement.CurrentSettlement;
                        if (here == null || !SotorRedWedding.MayHostAt(here)) return false;
                        Hero bride = SotorBloodPath.Bride();
                        if (bride != null && bride.IsPrisoner)
                        {
                            SotorRoyalCourtship.SetBrideNames(bride);
                            return MenuHelper.SetOptionProperties(args, false, true, SotorText.GetObject("sotor_vp2_rw_bride_captive"));
                        }

                        float hour = CampaignTime.Now.CurrentHourInDay;
                        if (hour < WeddingFrom && hour >= WeddingUntil)
                            return MenuHelper.SetOptionProperties(args, false, true, SotorText.GetObject("sotor_vp2_rw_wait_night"));
                        bool wounded = Hero.MainHero?.IsWounded == true;
                        return MenuHelper.SetOptionProperties(args, !wounded, wounded, SotorText.GetObject("sotor_vp2_bk_too_wounded"));
                    },
                    args => SotorRedWedding.Open(SotorRedWedding.FixSeatAt(Settlement.CurrentSettlement)),
                    false, 2, false);

            foreach (string menu in new[] { "town", "castle" })
                starter.AddGameMenuOption(menu, "sotor_massacre_retry_" + menu, SotorText.Rendered("sotor_vp2_bk_opt_massacre"),
                    args =>
                    {
                        args.optionLeaveType = GameMenuOption.LeaveType.HostileAction;
                        if (!SotorBloodEnd.MassacreOpen) return false;
                        Settlement here = Settlement.CurrentSettlement;
                        if (here == null || here != SotorTownMassacre.Seat()) return false;
                        bool wounded = Hero.MainHero?.IsWounded == true;
                        return MenuHelper.SetOptionProperties(args, !wounded, wounded, SotorText.GetObject("sotor_vp2_bk_too_wounded"));
                    },
                    args => SotorTownMassacre.Open(),
                    false, 2, false);

            starter.AddGameMenuOption(SotorBloodKeep.MenuId, "sotor_bk_night", SotorText.Rendered("sotor_vp2_bk_opt_night"),
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.Mission;
                    if (!Here || !SotorBloodEnd.CountessNightOpen) return false;

                    if (AbilitySystem.Missions.SotorPrisonBreak.Needed)
                        return MenuHelper.SetOptionProperties(args, false, true, SotorText.GetObject("sotor_vp2_bk_free_spouse_first"));
                    bool wounded = Hero.MainHero?.IsWounded == true;
                    bool day = Campaign.Current != null && !Campaign.Current.IsNight;
                    if (day) return MenuHelper.SetOptionProperties(args, false, true, SotorText.GetObject("sotor_vp2_bk_after_dark"));
                    return MenuHelper.SetOptionProperties(args, !wounded, wounded, SotorText.GetObject("sotor_vp2_bk_too_wounded"));
                },
                args => SotorTownStealth.Open(),
                false, 1, false);

            starter.AddGameMenuOption("town", "sotor_pb_retry", SotorText.Rendered("sotor_vp2_pb_opt_menu"),
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.Mission;

                    if (!AbilitySystem.Missions.SotorPrisonBreak.Needed) return false;
                    if (Settlement.CurrentSettlement == null || Settlement.CurrentSettlement != SotorTownMassacre.Seat()) return false;
                    bool wounded = Hero.MainHero?.IsWounded == true;
                    return MenuHelper.SetOptionProperties(args, !wounded, wounded, SotorText.GetObject("sotor_vp2_bk_too_wounded"));
                },
                args => AbilitySystem.Missions.SotorPrisonBreak.Open(),
                false, 1, false);

            starter.AddGameMenuOption(SotorBloodKeep.MenuId, "sotor_bk_defend", SotorText.Rendered("sotor_vp2_bk_opt_enter"),
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.Mission;
                    if (!Here || !_beaten || !SotorBloodEnd.ReturnsOpen) return false;
                    bool wounded = Hero.MainHero?.IsWounded == true;
                    return MenuHelper.SetOptionProperties(args, !wounded, wounded, SotorText.GetObject("sotor_vp2_bk_too_wounded"));
                },
                args =>
                {

                    if (SotorBloodPath.Flag(AbilitySystem.Missions.SotorKeepRoad.KRoadDone)) SotorCountessReturns.Open(true);
                    else AbilitySystem.Missions.SotorKeepRoad.Open();
                },
                false, 1, false);

            starter.AddGameMenuOption(SotorBloodKeep.MenuId, "sotor_bk_massacre", SotorText.Rendered("sotor_vp2_bk_opt_massacre"),
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.HostileAction;

                    if (!Here || !SotorBloodEnd.MassacreOpen || SotorTownMassacre.Seat() != null) return false;
                    bool wounded = Hero.MainHero?.IsWounded == true;
                    return MenuHelper.SetOptionProperties(args, !wounded, wounded, SotorText.GetObject("sotor_vp2_bk_too_wounded"));
                },
                args => SotorTownMassacre.Open(),
                false, 1, false);

            starter.AddGameMenuOption(SotorBloodKeep.MenuId, "sotor_bk_enter", SotorText.Rendered("sotor_vp2_bk_opt_enter"),
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.Mission;
                    return Here && _beaten && !SotorBloodEnd.CountessNightOpen && !SotorBloodEnd.ReturnsOpen;
                },
                args => SotorBloodKeepMission.Open(SotorBloodKeepMission.EntryVisit()),
                false, 2, false);

            starter.AddGameMenuOption(SotorBloodKeep.MenuId, "sotor_bk_wait", SotorText.Rendered("sotor_myth_opt_sanctum_wait"),
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.Wait;
                    return Here && _beaten && !SotorBloodEnd.CountessNightOpen && !SotorBloodEnd.ReturnsOpen;
                },
                args => GameMenu.SwitchToMenu(SotorBloodKeep.WaitMenuId),
                false, 3, false);

            starter.AddGameMenuOption(SotorBloodKeep.MenuId, "sotor_bk_wait_dark", SotorText.Rendered("sotor_vp2_bk_opt_wait_dark"),
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.Wait;
                    return Here && SotorBloodEnd.CountessNightOpen && Campaign.Current != null && !Campaign.Current.IsNight;
                },
                args => GameMenu.SwitchToMenu(SotorBloodKeep.WaitDarkMenuId),
                false, 3, false);

            starter.AddGameMenuOption(SotorBloodKeep.MenuId, "sotor_bk_armory", SotorText.Rendered("sotor_vp2_bk_opt_armory"),
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.Trade;
                    return Here && _beaten && RoleFilled(SotorBloodKeep.Smith) && !SotorBloodEnd.ReturnsOpen;
                },
                args => SotorBloodKeep.OpenArmory(),
                false, 4, false);
            starter.AddGameMenuOption(SotorBloodKeep.MenuId, "sotor_bk_merchant", SotorText.Rendered("sotor_vp2_bk_opt_merchant"),
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.Trade;
                    return Here && _beaten && RoleFilled(SotorBloodKeep.Merchant) && !SotorBloodEnd.ReturnsOpen;
                },
                args => SotorBloodKeep.OpenMerchant(),
                false, 4, false);

            starter.AddGameMenuOption(SotorBloodKeep.MenuId, "sotor_bk_garrison", SotorText.Rendered("sotor_vp2_bk_opt_garrison"),
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.ManageGarrison;
                    return Here && _beaten && !SotorBloodEnd.ReturnsOpen;
                },
                args => OpenGarrison(),
                false, 5, false);

            starter.AddGameMenuOption(SotorBloodKeep.MenuId, "sotor_bk_leave", SotorText.Rendered("sotor_vp2_bk_opt_leave"),
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.Leave;
                    return true;
                },
                args => PlayerEncounter.Finish(true),
                true, 9, false);

            starter.AddWaitGameMenu(SotorBloodKeep.WaitMenuId, SotorText.Rendered("sotor_vp2_bk_waiting_here"),
                args =>
                {
                    if (PlayerEncounter.Current != null) PlayerEncounter.Current.IsPlayerWaiting = true;
                    MobileParty.MainParty.SetMoveModeHold();
                },
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.Wait;
                    return true;
                },
                null,
                (args, dt) =>
                {
                    string state = Campaign.Current.Models.EncounterGameMenuModel.GetGenericStateMenu();
                    if (string.IsNullOrEmpty(state) || state == SotorBloodKeep.WaitMenuId || state == SotorBloodKeep.MenuId || state == "hideout_place") return;
                    if (PlayerEncounter.Current != null) PlayerEncounter.Current.IsPlayerWaiting = false;
                    GameMenu.SwitchToMenu(state);
                },
                GameMenu.MenuAndOptionType.WaitMenuHideProgressAndHoursOption);
            starter.AddWaitGameMenu(SotorBloodKeep.WaitDarkMenuId, SotorText.Rendered("sotor_vp2_bk_waiting_dark"),
                args =>
                {
                    if (PlayerEncounter.Current != null) PlayerEncounter.Current.IsPlayerWaiting = true;
                    MobileParty.MainParty.SetMoveModeHold();
                },
                args =>
                {
                    args.optionLeaveType = GameMenuOption.LeaveType.Wait;
                    return true;
                },
                null,
                (args, dt) =>
                {
                    if (Campaign.Current == null || !Campaign.Current.IsNight) return;
                    if (PlayerEncounter.Current != null) PlayerEncounter.Current.IsPlayerWaiting = false;
                    GameMenu.SwitchToMenu(SotorBloodKeep.MenuId);
                },
                GameMenu.MenuAndOptionType.WaitMenuHideProgressAndHoursOption);
            starter.AddGameMenuOption(SotorBloodKeep.WaitDarkMenuId, "sotor_bk_stop_wait_dark", SotorText.Rendered("sotor_vp2_bk_opt_stop_wait"),
                args => { args.optionLeaveType = GameMenuOption.LeaveType.Leave; return true; },
                args =>
                {
                    if (PlayerEncounter.Current != null) PlayerEncounter.Current.IsPlayerWaiting = false;
                    GameMenu.SwitchToMenu(SotorBloodKeep.MenuId);
                },
                true, -1, false);
            starter.AddGameMenuOption(SotorBloodKeep.WaitMenuId, "sotor_bk_stop_wait", SotorText.Rendered("sotor_vp2_bk_opt_stop_wait"),
                args => { args.optionLeaveType = GameMenuOption.LeaveType.Leave; return true; },
                args =>
                {
                    if (PlayerEncounter.Current != null) PlayerEncounter.Current.IsPlayerWaiting = false;
                    GameMenu.SwitchToMenu(SotorBloodKeep.MenuId);
                },
                true, -1, false);
        }

        private static readonly (string Id, int Count)[] ElderHost =
        {
            ("sotor_blood_dragon_elite", 10), ("sotor_blood_exemplar", 10),
            ("sotor_blood_dragon", 20), ("sotor_blood_dragon_knight", 20),
            ("sotor_vampire_bloodsworn", 30), ("sotor_vampire_spawn", 30),
            ("sotor_grave_guard_warrior", 40), ("sotor_grave_guard_spearman", 40), ("sotor_grave_guard_archer", 40),

            ("sotor_skeleton_swordsman", 15), ("sotor_skeleton_spearman", 15), ("sotor_skeleton_guard", 10),
            ("sotor_skeleton_archer", 15), ("sotor_skeleton_champion", 5),
        };

        private void StartSiege()
        {
            try
            {
                Settlement s = Settlement.CurrentSettlement;
                if (!SotorBloodKeep.IsBloodKeep(s)) return;
                int ours = MobileParty.MainParty.Army != null ? (int)MobileParty.MainParty.Army.TotalManCount : MobileParty.MainParty.MemberRoster.TotalManCount;
                MobileParty host = EnsureHost(s, HostSize);
                if (host == null) return;
                if (host.CurrentSettlement != null) LeaveSettlementAction.ApplyForParty(host);
                host.Ai.DisableAi();
                _siegeOn = true;
                PlayerEncounter.RestartPlayerEncounter(host.Party, PartyBase.MainParty, true);
                if (PlayerEncounter.Battle == null)
                {
                    PlayerEncounter.StartBattle();
                    PlayerEncounter.Update();
                }
                MobileParty elder = MakeElderHost(s);
                int clan = JoinClanParties(s);
                SotorLog.Info($"Blood Keep: the assault: {ours} of yours, {clan} of your clan's other parties and {elder?.MemberRoster.TotalManCount ?? 0} "
                              + $"of the Elder's against {host.MemberRoster.TotalManCount} hunters.");
                SotorBloodKeepSiege.Open();
            }
            catch (Exception ex)
            {
                _siegeOn = false;
                RemoveElderHost("the assault failed to start");
                SotorLog.Error($"Blood Keep: the assault failed to start ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal MobileParty ElderHostParty => string.IsNullOrEmpty(_elderHostId) ? null
            : MobileParty.All.FirstOrDefault(x => x != null && x.StringId == _elderHostId && x.IsActive);

        internal bool IsAssault(MapEvent battle)
        {
            if (!_siegeOn || battle == null) return false;
            MobileParty host = Host;
            return host != null && battle.InvolvedParties.Any(p => p == host.Party);
        }

        private MobileParty MakeElderHost(Settlement s)
        {
            MapEvent battle = PlayerEncounter.Battle;
            if (battle == null || s == null) return null;
            RemoveElderHost("a new assault");
            TroopRoster roster = TroopRoster.CreateDummyTroopRoster();
            foreach (var (id, count) in ElderHost)
            {
                CharacterObject troop = MBObjectManager.Instance.GetObject<CharacterObject>(id);
                if (troop != null) roster.AddToCounts(troop, count);
                else SotorLog.Warn($"Blood Keep: the Elder's host has no troop {id}.");
            }
            if (roster.TotalManCount == 0) return null;

            MobileParty p = CustomPartyComponent.CreateCustomPartyWithTroopRoster(s.GatePosition, 1f, s, SotorText.GetObject("sotor_vp2_bk_elder_host"),
                Clan.PlayerClan, roster, TroopRoster.CreateDummyTroopRoster(), Hero.MainHero);
            if (p == null) return null;
            _elderHostId = p.StringId;
            p.Ai.DisableAi();
            p.Party.MapEventSide = battle.GetMapEventSide(battle.PlayerSide);
            SotorBloodPathFlow.Notice("sotor_vp2_bk_host_joins");
            SotorLog.Info($"Blood Keep: the Elder's host ({p.StringId}, {roster.TotalManCount} men) joins your side of the battle.");
            return p;
        }

        private static int JoinClanParties(Settlement s)
        {
            MapEvent battle = PlayerEncounter.Battle;
            if (battle == null || s == null || Clan.PlayerClan == null) return 0;
            MapEventSide side = battle.GetMapEventSide(battle.PlayerSide);
            Army ours = MobileParty.MainParty.Army;
            int men = 0;
            var joined = new List<string>();
            var skipped = new List<string>();
            foreach (var component in Clan.PlayerClan.WarPartyComponents.ToList())
            {
                MobileParty p = component?.MobileParty;
                try
                {
                    if (p == null || p == MobileParty.MainParty || p.Party == null) continue;

                    string why = !p.IsActive ? "not active" : p.IsDisbanding ? "disbanding"
                        : p.AttachedTo != null && p.Army != null && p.Army == ours ? null
                        : p.MapEvent != null ? "in another battle"
                        : p.SiegeEvent != null ? "besieging" : p.CurrentSettlement?.SiegeEvent != null ? "in a besieged fief"
                        : p.LeaderHero == null ? "no leader" : p.LeaderHero.IsPrisoner ? "its leader a prisoner"
                        : p.IsCurrentlyUsedByAQuest ? "used by a quest"
                        : p.IsCurrentlyAtSea ? "at sea"
                        : p.MemberRoster.TotalHealthyCount == 0 ? "no one fit to fight"
                        : !battle.CanPartyJoinBattle(p.Party, battle.PlayerSide) ? "native's CanPartyJoinBattle said no"
                        : "";
                    if (why == null) { joined.Add($"{p.Name} (with your army)"); continue; }
                    if (why.Length > 0) { skipped.Add($"{p.Name}: {why}"); continue; }
                    if (p.Army != null && p.Army != ours)
                    {

                        if (p.Army.LeaderParty == p) DisbandArmyAction.ApplyByUnknownReason(p.Army);
                        else p.Army = null;
                    }
                    if (p.CurrentSettlement != null) LeaveSettlementAction.ApplyForParty(p);
                    p.Position = s.GatePosition;
                    p.Party.MapEventSide = side;
                    men += p.MemberRoster.TotalManCount;
                    joined.Add($"{p.Name} ({p.MemberRoster.TotalManCount})");
                }
                catch (Exception ex)
                {
                    SotorLog.Warn($"Blood Keep: {p?.Name} could not join the assault ({ex.GetType().Name}): {ex.Message}");
                }
            }
            SotorLog.Info($"Blood Keep: your clan's war parties ({Clan.PlayerClan.WarPartyComponents.Count}, yours included): "
                          + $"joined {(joined.Count > 0 ? string.Join(", ", joined) : "none")}; "
                          + $"stayed {(skipped.Count > 0 ? string.Join("; ", skipped) : "none")}.");
            return men;
        }

        internal void Release(string why)
        {
            if (string.IsNullOrEmpty(_keepId)) return;
            string id = _keepId;
            try
            {
                Settlement s = KeepSettlement;
                if (s != null)
                {
                    var tracker = Campaign.Current?.VisualTrackerManager;
                    if (tracker != null && tracker.CheckTracked(s)) tracker.RemoveTrackedObject(s);
                    if (s.Party != null && !TextObject.IsNullOrEmpty(s.Party.CustomName))
                    {
                        s.Party.SetCustomName(null);
                        s.Party.SetVisualAsDirty();
                    }
                    CultureObject was = string.IsNullOrEmpty(_originalCulture) ? null : MBObjectManager.Instance.GetObject<CultureObject>(_originalCulture);
                    if (was != null) s.Culture = was;
                }
                MobileParty host = Host;
                if (host != null && host.MapEvent == null) DestroyPartyAction.Apply(null, host);
                RemoveElderHost("the keep is a hideout again");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: the release of {id} failed in part ({ex.GetType().Name}): {ex.Message}");
            }
            _keepId = null; _originalCulture = null; _hostId = null; _garrison = null; _lent = null; _elderHostId = null;
            _notables = null; _poachTried = null; _beaten = false; _ceremonyOver = false; _siegeOn = false;
            _merchantStock = null; _merchantWeek = -1; _merchantRoster = null;
            SotorLog.Info($"Blood Keep: {id} is a hideout again ({why}).");
        }

        private void RemoveElderHost(string why)
        {
            if (string.IsNullOrEmpty(_elderHostId)) return;
            string id = _elderHostId;
            _elderHostId = null;
            try
            {
                MobileParty p = MobileParty.All.FirstOrDefault(x => x != null && x.StringId == id);
                if (p == null || !p.IsActive) return;
                int left = p.MemberRoster.TotalManCount;
                if (p.MapEvent != null) p.Party.MapEventSide = null;
                DestroyPartyAction.Apply(null, p);
                SotorLog.Info($"Blood Keep: the Elder's host goes home ({why}), {left} men left.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: the Elder's host could not be removed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void ReturnLent(string why)
        {
            if (string.IsNullOrEmpty(_lent)) return;
            var roster = MobileParty.MainParty?.MemberRoster;
            var back = new List<string>();
            if (roster != null)
            {
                foreach (string part in _lent.Split(';'))
                {
                    string[] f = part.Split(':');
                    if (f.Length < 2 || !int.TryParse(f[1], out int n) || n <= 0) continue;
                    CharacterObject troop = MBObjectManager.Instance.GetObject<CharacterObject>(f[0]);
                    if (troop == null) continue;
                    int index = roster.FindIndexOfTroop(troop);
                    if (index < 0) continue;
                    TroopRosterElement e = roster.GetElementCopyAtIndex(index);
                    int k = Math.Min(n, e.Number);
                    if (k <= 0) continue;
                    int healthy = e.Number - e.WoundedNumber;
                    int wounded = Math.Max(0, k - healthy);
                    roster.AddToCounts(troop, -k, false, -wounded);
                    back.Add($"{k}x {f[0]}");
                }
            }
            _lent = null;
            SotorLog.Info($"Blood Keep: the Elder's kindred return ({why}): {(back.Count > 0 ? string.Join(", ", back) : "none left")}.");
        }

        private void OnPlayerBattleEnd(MapEvent mapEvent)
        {
            if (!_siegeOn || mapEvent == null) return;
            _siegeOn = false;
            try
            {
                bool won = mapEvent.WinningSide != BattleSideEnum.None && mapEvent.WinningSide == mapEvent.PlayerSide;
                ReturnLent(won ? "the town is taken" : "the assault failed");

                SotorNextFrame.Run(() => RemoveElderHost(won ? "the town is taken" : "the assault failed"));
                if (won)
                {
                    SotorBloodPath.SetStep(SotorBloodPath.SiegeWon);
                    SotorBloodPathFlow.Notice("sotor_vp2_bk_siege_won");
                    SotorLog.Info("Blood Keep: the siege is WON; the Arch Lector waits in the keep.");

                    SotorNextFrame.Run(KeepLastHunters);
                }
                else
                {
                    SotorBloodPathFlow.Notice("sotor_vp2_bk_siege_lost");
                    SotorLog.Info($"Blood Keep: the siege is LOST ({mapEvent.WinningSide}); the hunters hold the keep.");
                    SotorNextFrame.Run(LetPlayerGo);

                    SotorNextFrame.Run(HuntersBackInside);
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: the siege's end failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal const int LastHunters = 32;

        private void KeepLastHunters()
        {
            try
            {
                if (_beaten || !SotorBloodPath.AtLeast(SotorBloodPath.SiegeWon) || Host != null) return;
                Settlement s = KeepSettlement;
                if (s?.Hideout == null) return;
                MobileParty p = EnsureHost(s, LastHunters);
                if (p != null)
                {
                    p.Ai.DisableAi();
                    SotorLog.Info($"Blood Keep: the Arch Lector's last {p.MemberRoster.TotalManCount} hunters hold the keep under their banner.");
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: the last hunters could not be placed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        internal void OnHalderBeaten()
        {
            if (_beaten) return;
            _beaten = true;
            SotorBloodPath.SetStep(SotorBloodPath.SiegeWon);
            try
            {
                MobileParty host = Host;
                if (host != null && host.MapEvent == null) DestroyPartyAction.Apply(null, host);
            }
            catch { }

            var g = ReadGarrison();
            AddTo(g, "sotor_vampire_spawn", 12);
            AddTo(g, "sotor_vampire_bloodsworn", 4);
            WriteGarrison(g);

            ApplyCulture(KeepSettlement, "the Arch Lector beaten");
            KeepShown();
            SotorBloodPathFlow.Notice("sotor_vp2_bk_ours");
            SotorLog.Info($"Blood Keep: the Arch Lector beaten{(SotorBloodKeep.HalderTurned ? " and turned" : ", executed")}; the keep is the player's base.");
        }

        internal void OnHalderLost()
        {
            SotorBloodPath.Add(SotorBloodPath.KHalderLost, 1);
            try
            {
                Hero me = Hero.MainHero;
                if (me != null) me.HitPoints = Math.Max(1, me.MaxHitPoints / 10);
            }
            catch { }
            SotorBloodPathFlow.Notice("sotor_vp2_bk_halder_lost");
            SotorLog.Info($"Blood Keep: the player lost to the Arch Lector ({SotorBloodPath.Get(SotorBloodPath.KHalderLost)} time(s)).");
        }

        internal void SetCeremonyOver()
        {
            _ceremonyOver = true;
            SotorLog.Info("Blood Keep: the knighting's evening is over.");
        }

        public const int GatherCount = 6, XpPerDay = 13;

        public const int XpPerDayElder = 20;
        public static bool ElderDrills => SotorBloodPath.AtLeast(SotorBloodPath.Ascended) && SotorBloodPath.Get(SotorBloodPath.KElderEnd) == 3;
        private const string GatherTroop = "sotor_vampire_spawn";

        private sealed class Kind
        {
            public int Count, Xp;
        }

        private Dictionary<string, Kind> ReadGarrison()
        {
            var d = new Dictionary<string, Kind>();
            if (string.IsNullOrEmpty(_garrison)) return d;
            foreach (string part in _garrison.Split(';'))
            {
                string[] f = part.Split(':');
                if (f.Length < 2 || !int.TryParse(f[1], out int n) || n <= 0) continue;
                int xp = f.Length > 2 && int.TryParse(f[2], out int x) ? x : 0;
                d[f[0]] = new Kind { Count = n, Xp = Math.Max(0, xp) };
            }
            return d;
        }

        private void WriteGarrison(Dictionary<string, Kind> d)
        {
            _garrison = string.Join(";", d.Where(kv => kv.Value.Count > 0).Select(kv => $"{kv.Key}:{kv.Value.Count}:{kv.Value.Xp}"));
        }

        private static void AddTo(Dictionary<string, Kind> d, string id, int n)
        {
            if (!d.TryGetValue(id, out Kind k)) d[id] = k = new Kind();
            k.Count += n;
        }

        private static int Total(Dictionary<string, Kind> d) => d.Values.Sum(k => k.Count);

        internal List<CharacterObject> GuardTroops(int most)
        {
            var list = new List<CharacterObject>();
            foreach (var kv in ReadGarrison().OrderByDescending(kv => MBObjectManager.Instance.GetObject<CharacterObject>(kv.Key)?.Level ?? 0))
            {
                CharacterObject troop = MBObjectManager.Instance.GetObject<CharacterObject>(kv.Key);
                if (troop == null) continue;
                for (int i = 0; i < kv.Value.Count && list.Count < most; i++) list.Add(troop);
                if (list.Count >= most) break;
            }
            return list;
        }

        private void Weekly()
        {
            if (!_beaten) return;
            try
            {
                var g = ReadGarrison();
                int n = GatherCount;
                AddTo(g, GatherTroop, n);
                WriteGarrison(g);
                SotorLog.Info($"Blood Keep: {n} newblood gather at the keep ({Total(g)} there now).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: the weekly gathering failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private void Daily()
        {
            if (!_beaten) return;
            try
            {
                PartyBase party = MobileParty.MainParty?.Party;
                Hero me = Hero.MainHero;
                if (party == null || me == null) return;
                var g = ReadGarrison();
                if (g.Count == 0) return;
                var risen = new List<string>();
                int xpPerDay = ElderDrills ? XpPerDayElder : XpPerDay;
                foreach (string id in g.Keys.ToList())
                {
                    Kind k = g[id];
                    CharacterObject troop = MBObjectManager.Instance.GetObject<CharacterObject>(id);
                    if (troop == null || k.Count <= 0 || troop.UpgradeTargets == null || troop.UpgradeTargets.Length == 0) continue;
                    k.Xp += xpPerDay * k.Count;
                    var ready = new List<int>();
                    for (int i = 0; i < troop.UpgradeTargets.Length; i++)
                        if (troop.UpgradeTargets[i] != null && CanUpgrade(troop, i, k, party, me) > 0) ready.Add(i);
                    if (ready.Count == 0) continue;
                    int pick = ready[MBRandom.RandomInt(ready.Count)];
                    int n = CanUpgrade(troop, pick, k, party, me);
                    CharacterObject to = troop.UpgradeTargets[pick];
                    int xpCost = troop.GetUpgradeXpCost(party, pick);
                    k.Count -= n;
                    k.Xp = k.Count > 0 ? Math.Max(0, k.Xp - n * xpCost) : 0;
                    AddTo(g, to.StringId, n);
                    risen.Add($"{n}x {id} -> {to.StringId}");
                }
                WriteGarrison(g);
                if (risen.Count > 0) SotorLog.Info($"Blood Keep: the keep's kindred grew stronger: {string.Join(", ", risen)}.");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: the daily training failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static int CanUpgrade(CharacterObject troop, int branch, Kind k, PartyBase party, Hero me)
        {
            int n = k.Count;
            int xpCost = troop.GetUpgradeXpCost(party, branch);
            if (xpCost > 0) n = Math.Min(n, k.Xp / xpCost);

            CharacterObject target = troop.UpgradeTargets != null && branch < troop.UpgradeTargets.Length ? troop.UpgradeTargets[branch] : null;
            if (target != null && SotorBloodKeepUpgradeLock.IsLocked(target)) return 0;
            return Math.Max(0, n);
        }

        private void OpenGarrison()
        {
            try
            {
                var party = MobileParty.MainParty;
                if (party == null || Game.Current?.GameStateManager == null) return;
                var stored = ReadGarrison();
                var kindred = TroopRoster.CreateDummyTroopRoster();
                foreach (var kv in stored)
                {
                    CharacterObject troop = MBObjectManager.Instance.GetObject<CharacterObject>(kv.Key);
                    if (troop == null || kv.Value.Count <= 0) continue;
                    kindred.AddToCounts(troop, kv.Value.Count, false, 0, kv.Value.Xp);
                }
                int had = kindred.TotalManCount;
                int before = party.MemberRoster.TotalManCount;
                var state = Game.Current.GameStateManager.CreateState<TaleWorlds.CampaignSystem.GameState.PartyState>();
                state.IsDonating = false;
                state.PartyScreenMode = PartyScreenHelper.PartyScreenMode.Normal;
                var logic = new PartyScreenLogic();
                var data = PartyScreenLogicInitializationData.CreateBasicInitDataWithMainParty(
                    kindred, TroopRoster.CreateDummyTroopRoster(),
                    PartyScreenLogic.TransferState.Transferable, PartyScreenLogic.TransferState.NotTransferable,
                    PartyScreenLogic.TransferState.NotTransferable,
                    (character, type, side, leftOwner) => type == PartyScreenLogic.TroopType.Member && SotorBloodKeep.IsKindred(character),
                    PartyScreenHelper.PartyScreenMode.Normal,
                    leftPartyName: SotorText.GetObject("sotor_vp2_bk_garrison_left"),
                    partyPresentationDoneButtonDelegate: (leftMembers, leftPrisoners, rightMembers, rightPrisoners, taken, released, isForced, leftParty, rightParty) =>
                    {
                        var kept = new Dictionary<string, Kind>();
                        for (int i = 0; i < leftMembers.Count; i++)
                        {
                            TroopRosterElement e = leftMembers.GetElementCopyAtIndex(i);
                            if (!SotorBloodKeep.IsKindred(e.Character) || e.Number <= 0) continue;
                            if (!kept.TryGetValue(e.Character.StringId, out Kind k)) kept[e.Character.StringId] = k = new Kind();
                            k.Count += e.Number;
                            k.Xp += Math.Max(0, leftMembers.GetElementXp(i));
                        }
                        WriteGarrison(kept);
                        SotorLog.Info($"Blood Keep: the keep's kindred mustered: {had} there before, {Total(kept)} now.");
                        return true;
                    },
                    partyPresentationDoneButtonConditionDelegate: (leftMembers, leftPrisoners, rightMembers, rightPrisoners, leftLimit, rightLimit) =>
                    {
                        int men = rightMembers.TotalManCount;
                        if (men > party.Party.PartySizeLimit && men > before)
                            return new Tuple<bool, TextObject>(false, GameTexts.FindText("str_recruit_party_size_limit"));

                        return new Tuple<bool, TextObject>(true, null);
                    },
                    isTroopUpgradesDisabled: true);
                logic.Initialize(data);
                state.PartyScreenLogic = logic;
                Game.Current.GameStateManager.PushState(state);
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: the muster screen failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private Dictionary<string, string> ReadPairs(string text)
        {
            var d = new Dictionary<string, string>();
            if (string.IsNullOrEmpty(text)) return d;
            foreach (string part in text.Split(';'))
            {
                int eq = part.IndexOf('=');
                if (eq > 0) d[part.Substring(0, eq)] = part.Substring(eq + 1);
            }
            return d;
        }

        private static string WritePairs(Dictionary<string, string> d) => string.Join(";", d.Select(kv => kv.Key + "=" + kv.Value));

        internal Hero NotableHero(string role)
        {
            if (!ReadPairs(_notables).TryGetValue(role, out string id) || string.IsNullOrEmpty(id)) return null;
            return Campaign.Current?.CampaignObjectManager?.Find<Hero>(id);
        }

        internal bool RoleFilled(string role) => ReadPairs(_notables).ContainsKey(role);

        internal bool IsPoached(Hero h) => h != null && ReadPairs(_notables).ContainsValue(h.StringId);

        internal void Poach(Hero h, string role)
        {
            if (h == null || string.IsNullOrEmpty(role)) return;
            var d = ReadPairs(_notables);
            d[role] = h.StringId;
            _notables = WritePairs(d);
            int bit = role == SotorBloodKeep.Smith ? 1 : role == SotorBloodKeep.Merchant ? 2 : 4;
            SotorBloodPath.Set(SotorBloodPath.KNotables, SotorBloodPath.Get(SotorBloodPath.KNotables) | bit);

            SotorMythicPathBehavior.Current?.RefreshQuest();
            try
            {
                TextObject moved = SotorText.GetObject("sotor_vp2_bk_poach_moved");
                moved.SetTextVariable("NAME", h.Name);
                MBInformationManager.AddQuickInformation(moved);
            }
            catch { }
            SotorLog.Info($"Blood Keep: {h.Name} ({h.StringId}) comes to the keep as its {role} (bits {SotorBloodPath.Get(SotorBloodPath.KNotables)}).");
        }

        public const float PoachCooldownHours = 24f * 7f;

        internal void PoachRefused(Hero h)
        {
            if (h == null) return;
            var d = ReadPairs(_poachTried);
            d[h.StringId] = ((int)SotorBloodPath.NowHours).ToString();
            _poachTried = WritePairs(d);
        }

        internal bool PoachCoolingDown(Hero h) => PoachDaysLeft(h) > 0;

        internal int PoachDaysLeft(Hero h)
        {
            if (h == null || !ReadPairs(_poachTried).TryGetValue(h.StringId, out string at) || !int.TryParse(at, out int hour)) return 0;
            float left = hour + PoachCooldownHours - SotorBloodPath.NowHours;
            return left <= 0f ? 0 : Math.Max(1, (int)Math.Ceiling(left / 24f));
        }

        internal string ConsoleHands(string arg)
        {
            var waits = ReadPairs(_poachTried);
            if (arg == "reset")
            {
                int n = waits.Count;
                _poachTried = "";
                return $"Cleared {n} refusal wait(s); anyone may be asked again.";
            }
            var parts = new List<string>();
            foreach (var kv in ReadPairs(_notables))
            {
                Hero h = Campaign.Current?.CampaignObjectManager?.Find<Hero>(kv.Value);
                parts.Add($"{kv.Key}={h?.Name?.ToString() ?? kv.Value} ({h?.HeroState})");
            }
            var waiting = new List<string>();
            foreach (var kv in waits)
            {
                Hero h = Campaign.Current?.CampaignObjectManager?.Find<Hero>(kv.Key);
                if (h != null && PoachCoolingDown(h))
                    waiting.Add($"{h.Name} ({(int)(int.Parse(kv.Value) + PoachCooldownHours - SotorBloodPath.NowHours)} h left)");
            }
            return $"Hired: {(parts.Count > 0 ? string.Join(", ", parts) : "none")}. Waiting after a refusal: "
                   + $"{(waiting.Count > 0 ? string.Join(", ", waiting) : "none")}. Step {SotorBloodPath.Step} (asking needs {SotorBloodPath.Furnishing}).";
        }

        internal void SendServantsAway(string why, bool turnOnly = false)
        {
            try
            {
                if (string.IsNullOrEmpty(_notables)) return;
                bool canLeave = !turnOnly && TaleWorlds.MountAndBlade.Mission.Current == null;
                foreach (string id in ReadPairs(_notables).Values.Distinct().ToList())
                {
                    Hero h = string.IsNullOrEmpty(id) ? null : Campaign.Current?.CampaignObjectManager?.Find<Hero>(id);
                    if (h == null || !h.IsAlive) continue;
                    bool inTown = h.HeroState != Hero.CharacterStates.Disabled || h.CurrentSettlement != null || h.StayingInSettlement != null;
                    if (inTown && !canLeave) continue;
                    if (inTown) TakeOutOfTown(h, why);
                    MakeServantVampire(h);
                }
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: sending the hired tradesmen away failed ({ex.GetType().Name}): {ex.Message}");
            }
        }

        private static void TakeOutOfTown(Hero h, string why)
        {
            Settlement town = h.CurrentSettlement ?? h.StayingInSettlement ?? h.HomeSettlement;
            try
            {
                h.Issue?.CompleteIssueWithCancel();
            }
            catch (Exception ex) { SotorLog.Warn($"Blood Keep: {h.Name}'s issue could not be cancelled ({ex.GetType().Name}): {ex.Message}"); }
            DisableHeroAction.Apply(h);
            int workshops = 0, caravans = 0, alleys = 0;
            try
            {
                foreach (var w in h.OwnedWorkshops.ToList())
                {
                    Hero to = Campaign.Current.Models.WorkshopModel.GetNotableOwnerForWorkshop(w);
                    if (to == null || to == h) continue;
                    ChangeOwnerOfWorkshopAction.ApplyByDeath(w, to);
                    workshops++;
                }
            }
            catch (Exception ex) { SotorLog.Warn($"Blood Keep: {h.Name}'s workshops were not handed on ({ex.GetType().Name}): {ex.Message}"); }
            try
            {
                Hero heir = town?.Notables?.FirstOrDefault(n => n != h && n.IsAlive && n.IsMerchant) ?? town?.Notables?.FirstOrDefault(n => n != h && n.IsAlive);
                foreach (CaravanPartyComponent c in h.OwnedCaravans.ToList())
                {
                    if (c?.MobileParty == null) continue;
                    if (heir != null) CaravanPartyComponent.TransferCaravanOwnership(c.MobileParty, heir, town);
                    else DestroyPartyAction.Apply(null, c.MobileParty);
                    caravans++;
                }
            }
            catch (Exception ex) { SotorLog.Warn($"Blood Keep: {h.Name}'s caravans were not handed on ({ex.GetType().Name}): {ex.Message}"); }
            try
            {
                foreach (Alley a in h.OwnedAlleys.ToList())
                {
                    a.SetOwner(null);
                    alleys++;
                }
            }
            catch (Exception ex) { SotorLog.Warn($"Blood Keep: {h.Name}'s alleys were not let go ({ex.GetType().Name}): {ex.Message}"); }
            SotorLog.Info($"Blood Keep: {h.Name} ({h.StringId}) left {town?.StringId ?? "his town"} for the keep ({why}): state {h.HeroState}, "
                          + $"{workshops} workshop(s), {caravans} caravan(s), {alleys} alley(s) handed on.");
        }

        private static void MakeServantVampire(Hero h)
        {
            try
            {
                if (h?.CharacterObject == null) return;
                int race = SotorMythicTransform.RaceIndex(SotorUndeadLordsBehavior.VampireRaceId);
                if (race <= 0 || h.CharacterObject.Race == race) return;
                h.CharacterObject.Race = race;
                SotorLog.Info($"Blood Keep: {h.Name} ({h.StringId}) is turned (race {race}).");
            }
            catch (Exception ex)
            {
                SotorLog.Warn($"Blood Keep: turning {h?.Name} failed ({ex.GetType().Name}): {ex.Message}");
            }
        }
    }

    public static class SotorBloodKeepHandsConsole
    {
        [CommandLineFunctionality.CommandLineArgumentFunction("bk_hands", "sotor")]
        public static string Hands(List<string> args)
        {
            if (!CampaignCheats.CheckCheatUsage(ref CampaignCheats.ErrorType)) return CampaignCheats.ErrorType;
            var b = SotorBloodKeep.B;
            if (b == null) return "Load a campaign first.";
            string arg = args != null && args.Count > 0 ? args[0].ToLowerInvariant() : "status";
            return b.ConsoleHands(arg);
        }
    }
}
